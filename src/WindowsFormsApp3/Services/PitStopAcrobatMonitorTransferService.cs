using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3.Services
{
    internal sealed class AcrobatDocActionResult
    {
        public bool Success { get; set; }
        public bool DocumentWasOpen { get; set; }
        public string Message { get; set; }
    }

    internal sealed class MonitorTransferResult
    {
        public bool Success { get; set; }
        public bool AlreadyInTargetDir { get; set; }
        public string TargetPath { get; set; }
        public string Message { get; set; }
    }

    /// <summary>
    /// 负责通过 Adobe Acrobat 官方 COM 接口（AcroExch）精确保存、关闭指定已读 PDF，
    /// 并以原子安全方式移动或复制到主软件监控路径（热文件夹）。
    /// </summary>
    internal static class PitStopAcrobatMonitorTransferService
    {
        private const short PdSaveFull = 1;
        private const int PdDocNeedsSaveFlag = 1;

        /// <summary>
        /// 通过 Acrobat COM 查找并保存指定路径的文档。
        /// 仅在 Acrobat 未运行或文件已关闭未占用时跳过保存；若文件仍在 Acrobat 中打开但自动保存失败，
        /// 会明确返回失败而不是静默跳过，避免后续核对误读到磁盘上的未保存原稿。
        /// </summary>
        public static AcrobatDocActionResult SaveIfOpenInAcrobat(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return new AcrobatDocActionResult { Success = false, Message = "未指定 PDF 路径。" };

            return RunOnStaThread(() => SaveIfOpenInAcrobatOnSta(filePath));
        }

        private static AcrobatDocActionResult SaveIfOpenInAcrobatOnSta(string filePath)
        {
            if (!IsAcrobatProcessRunning())
            {
                return new AcrobatDocActionResult
                {
                    Success = true,
                    DocumentWasOpen = false,
                    Message = "Acrobat 未运行，将直接处理磁盘文件。"
                };
            }

            object appObj = null;
            object avDocObj = null;
            object pdDocObj = null;
            try
            {
                appObj = TryAttachRunningAcrobatApp();
                if (appObj == null)
                {
                    LogHelper.Warn("检测到 Acrobat 正在运行，但无法连接 AcroExch.App COM 接口。");
                    if (IsFileWriteLocked(filePath))
                    {
                        return new AcrobatDocActionResult
                        {
                            Success = false,
                            DocumentWasOpen = true,
                            Message = "无法连接 Acrobat 自动保存（可能是管理员权限不一致），请先在 Acrobat 里按 Ctrl+S 保存后重试。"
                        };
                    }

                    return new AcrobatDocActionResult
                    {
                        Success = true,
                        DocumentWasOpen = false,
                        Message = "文件未被 Acrobat 占用，将直接核对磁盘版本。"
                    };
                }

                if (!TryFindOpenAvDoc(appObj, filePath, out avDocObj, out pdDocObj))
                {
                    if (IsFileWriteLocked(filePath))
                    {
                        LogHelper.Warn($"文件仍被占用，但未在 Acrobat 打开列表中匹配到标签页：{filePath}");
                        return new AcrobatDocActionResult
                        {
                            Success = false,
                            DocumentWasOpen = true,
                            Message = "未能定位 Acrobat 中对应的标签页，请先在 Acrobat 里按 Ctrl+S 保存后重试。"
                        };
                    }

                    return new AcrobatDocActionResult
                    {
                        Success = true,
                        DocumentWasOpen = false,
                        Message = "该文件当前未在 Acrobat 中打开。"
                    };
                }

                dynamic pdDoc = pdDocObj;
                if (!TryReadNeedsSave(pdDocObj, out bool needsSave) || needsSave)
                {
                    var beforeStamp = TryReadFileStamp(filePath);
                    bool saved = false;
                    try
                    {
                        saved = (bool)pdDoc.Save(PdSaveFull, filePath);
                    }
                    catch (Exception ex)
                    {
                        LogHelper.Warn($"Acrobat COM PDDoc.Save 异常，尝试菜单保存回退：{ex.Message}");
                    }

                    if (saved && TryReadNeedsSave(pdDocObj, out bool stillDirty) && stillDirty)
                    {
                        LogHelper.Warn("Acrobat COM PDDoc.Save 返回 true 但文档仍标记未保存，尝试菜单保存回退。");
                        saved = false;
                    }

                    if (!saved)
                    {
                        try
                        {
                            dynamic avDoc = avDocObj;
                            dynamic app = appObj;
                            avDoc.BringToFront();
                            bool menuOk = (bool)app.MenuItemExecute("Save");
                            if (menuOk)
                            {
                                saved = WaitForAcrobatSaveFlush(pdDocObj, filePath, beforeStamp, TimeSpan.FromSeconds(6));
                            }
                        }
                        catch (Exception ex)
                        {
                            LogHelper.Warn($"Acrobat 菜单保存回退异常：{ex.Message}");
                        }
                    }
                    else
                    {
                        WaitForFileReadable(filePath, TimeSpan.FromSeconds(2));
                    }

                    return new AcrobatDocActionResult
                    {
                        Success = saved,
                        DocumentWasOpen = true,
                        Message = saved
                            ? "已在 Acrobat 中保存文档。"
                            : "Acrobat 自动保存未完成，请先手动按 Ctrl+S 保存后重试。"
                    };
                }

                return new AcrobatDocActionResult
                {
                    Success = true,
                    DocumentWasOpen = true,
                    Message = "Acrobat 文档已处于最新保存状态。"
                };
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"调用 Acrobat COM 保存文档失败：{ex.Message}");
                return new AcrobatDocActionResult
                {
                    Success = false,
                    DocumentWasOpen = true,
                    Message = $"调用 Acrobat 保存失败：{ex.Message}"
                };
            }
            finally
            {
                ReleaseComQuietly(pdDocObj);
                ReleaseComQuietly(avDocObj);
                ReleaseComQuietly(appObj);
            }
        }

        /// <summary>
        /// 通过 Acrobat COM 精确关闭指定路径的文档标签页（不提示再次保存），并等待文件句柄释放。
        /// </summary>
        public static async Task<AcrobatDocActionResult> CloseInAcrobatAndWaitUnlockAsync(
            string filePath,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return new AcrobatDocActionResult { Success = false, Message = "未指定 PDF 路径。" };

            var closeStep = await Task.Run(() => RunOnStaThread(() => CloseInAcrobatOnSta(filePath)), cancellationToken)
                .ConfigureAwait(false);
            if (!closeStep.Success)
                return closeStep;

            // 等待 Acrobat 彻底释放文件锁（最多等待 3 秒）
            bool unlocked = await WaitForFileUnlockedAsync(filePath, TimeSpan.FromSeconds(3), cancellationToken)
                .ConfigureAwait(false);
            if (!unlocked)
            {
                return new AcrobatDocActionResult
                {
                    Success = false,
                    DocumentWasOpen = closeStep.DocumentWasOpen,
                    Message = "文件仍被 Acrobat 或其他程序占用，请确认标签页已关闭后重试。"
                };
            }

            return new AcrobatDocActionResult
            {
                Success = true,
                DocumentWasOpen = closeStep.DocumentWasOpen,
                Message = closeStep.DocumentWasOpen ? "已关闭 Acrobat 标签页。" : "文件未被占用。"
            };
        }

        private static AcrobatDocActionResult CloseInAcrobatOnSta(string filePath)
        {
            if (!IsAcrobatProcessRunning())
            {
                return new AcrobatDocActionResult { Success = true, DocumentWasOpen = false };
            }

            object appObj = null;
            object avDocObj = null;
            object pdDocObj = null;
            bool wasOpen = false;
            try
            {
                appObj = TryAttachRunningAcrobatApp();
                if (appObj != null && TryFindOpenAvDoc(appObj, filePath, out avDocObj, out pdDocObj))
                {
                    wasOpen = true;
                    // 先释放 PDDoc 引用，再调用 AVDoc.Close(1)（1=不弹保存提示，因前一步已保存完毕）
                    ReleaseComQuietly(pdDocObj);
                    pdDocObj = null;

                    dynamic avDoc = avDocObj;
                    bool closed = (bool)avDoc.Close(1);
                    ReleaseComQuietly(avDocObj);
                    avDocObj = null;
                    ReleaseComQuietly(appObj);
                    appObj = null;

                    if (!closed)
                    {
                        return new AcrobatDocActionResult
                        {
                            Success = false,
                            DocumentWasOpen = true,
                            Message = "未能自动关闭 Acrobat 中的标签页，请手动关闭后重试。"
                        };
                    }
                }
                return new AcrobatDocActionResult { Success = true, DocumentWasOpen = wasOpen };
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"调用 Acrobat COM 关闭文档失败：{ex.Message}");
                return new AcrobatDocActionResult
                {
                    Success = false,
                    DocumentWasOpen = wasOpen,
                    Message = $"关闭 Acrobat 标签页失败：{ex.Message}"
                };
            }
            finally
            {
                ReleaseComQuietly(pdDocObj);
                ReleaseComQuietly(avDocObj);
                ReleaseComQuietly(appObj);
            }
        }

        /// <summary>
        /// 以防半成品读取的原子方式将 PDF 移动或复制到监控目录。
        /// 目标目录存在同名文件时自动添加 _1/_2 后缀避免静默覆盖。
        /// </summary>
        public static MonitorTransferResult TransferToMonitorDirectory(string sourcePath, string monitorDirectory, bool copyMode)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            {
                return new MonitorTransferResult { Success = false, Message = "源 PDF 文件不存在或已被移走。" };
            }

            if (string.IsNullOrWhiteSpace(monitorDirectory))
            {
                return new MonitorTransferResult { Success = false, Message = "未设置监控路径，请先选择监控目录。" };
            }

            try
            {
                if (!Directory.Exists(monitorDirectory))
                {
                    Directory.CreateDirectory(monitorDirectory);
                }

                string normalizedSourceDir = NormalizeDir(Path.GetDirectoryName(sourcePath));
                string normalizedTargetDir = NormalizeDir(monitorDirectory);
                bool sameDirectory = string.Equals(normalizedSourceDir, normalizedTargetDir, StringComparison.OrdinalIgnoreCase);

                if (sameDirectory && !copyMode)
                {
                    return new MonitorTransferResult
                    {
                        Success = true,
                        AlreadyInTargetDir = true,
                        TargetPath = sourcePath,
                        Message = "文件已在监控路径中，已完成保存与关闭。"
                    };
                }

                string fileName = Path.GetFileName(sourcePath);
                string targetPath = GetUniqueTargetPath(monitorDirectory, fileName);

                if (copyMode)
                {
                    // 先复制到临时隐藏后缀，再原子改名为 .pdf，避免热文件夹监控在写入一半时抢读。
                    string stagingPath = Path.Combine(monitorDirectory, $".{Guid.NewGuid():N}.tmp");
                    try
                    {
                        File.Copy(sourcePath, stagingPath, overwrite: true);
                        File.Move(stagingPath, targetPath);
                    }
                    catch
                    {
                        TryDeleteQuietly(stagingPath);
                        throw;
                    }
                }
                else
                {
                    bool sameRoot = string.Equals(
                        Path.GetPathRoot(sourcePath),
                        Path.GetPathRoot(targetPath),
                        StringComparison.OrdinalIgnoreCase);

                    if (sameRoot)
                    {
                        File.Move(sourcePath, targetPath);
                    }
                    else
                    {
                        // 跨盘移动：先复制到目标目录临时文件 -> 原子改名 -> 再删源文件，断电也不丢稿。
                        string stagingPath = Path.Combine(monitorDirectory, $".{Guid.NewGuid():N}.tmp");
                        try
                        {
                            File.Copy(sourcePath, stagingPath, overwrite: true);
                            File.Move(stagingPath, targetPath);
                            File.Delete(sourcePath);
                        }
                        catch
                        {
                            TryDeleteQuietly(stagingPath);
                            throw;
                        }
                    }
                }

                return new MonitorTransferResult
                {
                    Success = true,
                    TargetPath = targetPath,
                    Message = copyMode
                        ? $"已复制到监控路径：{Path.GetFileName(targetPath)}"
                        : $"已移动到监控路径：{Path.GetFileName(targetPath)}"
                };
            }
            catch (Exception ex)
            {
                LogHelper.Error($"送入监控路径失败 ({sourcePath} -> {monitorDirectory}): {ex.Message}");
                return new MonitorTransferResult
                {
                    Success = false,
                    Message = $"送入监控路径失败：{ex.Message}"
                };
            }
        }

        /// <summary>
        /// 将 Acrobat JavaScript 返回的设备无关路径（如 /D/dir/file.pdf 或 //server/share/file.pdf）转换为标准 Windows 路径。
        /// </summary>
        internal static string NormalizeAcrobatJsPath(string jsPath)
        {
            if (string.IsNullOrWhiteSpace(jsPath))
                return null;

            string trimmed = jsPath.Trim();
            // 标准盘符格式：/D/folder/file.pdf -> D:\folder\file.pdf
            if (trimmed.Length >= 3 && trimmed[0] == '/' && char.IsLetter(trimmed[1]) && trimmed[2] == '/')
            {
                return $"{char.ToUpperInvariant(trimmed[1])}:\\{trimmed.Substring(3).Replace('/', '\\')}";
            }

            // UNC 网络共享格式：//server/share/file.pdf -> \\server\share\file.pdf
            if (trimmed.StartsWith("//", StringComparison.Ordinal))
            {
                return trimmed.Replace('/', '\\');
            }

            return trimmed.Replace('/', '\\');
        }

        internal static string GetUniqueTargetPath(string targetDirectory, string fileName)
        {
            string candidate = Path.Combine(targetDirectory, fileName);
            if (!File.Exists(candidate))
                return candidate;

            string nameWithoutExt = Path.GetFileNameWithoutExtension(fileName);
            string ext = Path.GetExtension(fileName);
            int seq = 1;
            do
            {
                candidate = Path.Combine(targetDirectory, $"{nameWithoutExt}_{seq}{ext}");
                seq++;
            } while (File.Exists(candidate));

            return candidate;
        }

        private static bool IsAcrobatProcessRunning()
        {
            Process[] processes = null;
            try
            {
                processes = Process.GetProcessesByName("Acrobat");
                return processes.Length > 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (processes != null)
                {
                    foreach (var proc in processes)
                    {
                        try { proc.Dispose(); } catch { }
                    }
                }
            }
        }

        /// <summary>
        /// 附着到当前正在运行的 Adobe Acrobat COM 实例。
        /// 64 位 Adobe Acrobat DC 默认不向 Windows ROT 注册 AcroExch.App，Marshal.GetActiveObject 会稳定失败；
        /// 需先确认 Acrobat 进程已运行，再通过 Activator.CreateInstance(ProgID) 附着到既有单例实例（不会误启动新进程）。
        /// </summary>
        private static object TryAttachRunningAcrobatApp()
        {
            if (!IsAcrobatProcessRunning())
                return null;

            try
            {
                return Marshal.GetActiveObject("AcroExch.App");
            }
            catch (COMException)
            {
                // Acrobat DC 常见：未在 ROT 注册，继续走 ProgID 附着既有单例
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"Marshal.GetActiveObject(AcroExch.App) 异常：{ex.Message}");
            }

            try
            {
                Type comType = Type.GetTypeFromProgID("AcroExch.App");
                if (comType == null)
                    return null;
                return Activator.CreateInstance(comType);
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"Activator.CreateInstance(AcroExch.App) 附着 Acrobat 失败：{ex.Message}");
                return null;
            }
        }

        /// <summary>确保 Acrobat OLE COM 调用在 STA 线程上执行，避免 MTA 线程池调用异常或卡死。</summary>
        private static T RunOnStaThread<T>(Func<T> action)
        {
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
                return action();

            T result = default;
            Exception captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    result = action();
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
            })
            {
                IsBackground = true,
                Name = "PitStopAcrobatComSta"
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            if (captured != null)
                throw new InvalidOperationException(captured.Message, captured);
            return result;
        }

        private static bool TryReadNeedsSave(object pdDocObj, out bool needsSave)
        {
            needsSave = true;
            if (pdDocObj == null)
                return false;
            try
            {
                dynamic pdDoc = pdDocObj;
                int flags = (int)pdDoc.GetFlags();
                needsSave = (flags & PdDocNeedsSaveFlag) != 0;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static (DateTime LastWriteUtc, long Length)? TryReadFileStamp(string path)
        {
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists)
                    return null;
                return (info.LastWriteTimeUtc, info.Length);
            }
            catch
            {
                return null;
            }
        }

        private static bool IsFileWriteLocked(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return false;
            try
            {
                using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    return false;
                }
            }
            catch (IOException)
            {
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return true;
            }
        }

        private static void WaitForFileReadable(string path, TimeSpan timeout)
        {
            DateTime deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow <= deadline)
            {
                try
                {
                    using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        return;
                    }
                }
                catch (IOException)
                {
                    Thread.Sleep(80);
                }
                catch (UnauthorizedAccessException)
                {
                    Thread.Sleep(80);
                }
            }
        }

        /// <summary>
        /// 等待 MenuItemExecute("Save") 异步落盘完成：
        /// 当 Acrobat 清除未保存标记且文件可读，或磁盘文件时间戳/大小变化并连续两次稳定时视为落盘完毕。
        /// </summary>
        private static bool WaitForAcrobatSaveFlush(
            object pdDocObj,
            string filePath,
            (DateTime LastWriteUtc, long Length)? beforeStamp,
            TimeSpan timeout)
        {
            DateTime deadline = DateTime.UtcNow + timeout;
            (DateTime LastWriteUtc, long Length)? lastChangedStamp = null;
            int stableHits = 0;

            while (DateTime.UtcNow <= deadline)
            {
                Thread.Sleep(120);

                if (TryReadNeedsSave(pdDocObj, out bool stillDirty) && !stillDirty)
                {
                    WaitForFileReadable(filePath, TimeSpan.FromSeconds(1));
                    return true;
                }

                var currentStamp = TryReadFileStamp(filePath);
                if (currentStamp.HasValue && beforeStamp.HasValue && currentStamp.Value != beforeStamp.Value)
                {
                    if (lastChangedStamp.HasValue && lastChangedStamp.Value == currentStamp.Value)
                    {
                        stableHits++;
                        if (stableHits >= 2)
                        {
                            WaitForFileReadable(filePath, TimeSpan.FromSeconds(1));
                            return true;
                        }
                    }
                    else
                    {
                        lastChangedStamp = currentStamp;
                        stableHits = 0;
                    }
                }
            }

            return TryReadNeedsSave(pdDocObj, out bool finalDirty) && !finalDirty;
        }

        private static bool TryFindOpenAvDoc(object appObj, string targetPath, out object matchedAvDoc, out object matchedPdDoc)
        {
            matchedAvDoc = null;
            matchedPdDoc = null;

            dynamic app = appObj;
            int count = 0;
            try
            {
                count = (int)app.GetNumAVDocs();
            }
            catch
            {
                return false;
            }

            string normalizedTarget = NormalizeFullPath(targetPath);
            string targetFileName = Path.GetFileName(targetPath);

            object fallbackAvDoc = null;
            object fallbackPdDoc = null;
            int fileNameMatches = 0;

            for (int i = 0; i < count; i++)
            {
                object avDocObj = null;
                object pdDocObj = null;
                object jsObj = null;
                try
                {
                    avDocObj = app.GetAVDoc(i);
                    if (avDocObj == null)
                        continue;

                    dynamic avDoc = avDocObj;
                    pdDocObj = avDoc.GetPDDoc();
                    if (pdDocObj == null)
                    {
                        ReleaseComQuietly(avDocObj);
                        continue;
                    }

                    dynamic pdDoc = pdDocObj;
                    string fullPath = null;
                    try
                    {
                        jsObj = pdDoc.GetJSObject();
                        if (jsObj != null)
                        {
                            string jsPath = Convert.ToString(((dynamic)jsObj).path);
                            fullPath = NormalizeFullPath(NormalizeAcrobatJsPath(jsPath));
                        }
                    }
                    catch
                    {
                        // 某些受保护文档可能无法读 JSObject，继续按文件名兜底匹配
                    }
                    finally
                    {
                        ReleaseComQuietly(jsObj);
                    }

                    if (!string.IsNullOrEmpty(fullPath) &&
                        string.Equals(fullPath, normalizedTarget, StringComparison.OrdinalIgnoreCase))
                    {
                        ReleaseComQuietly(fallbackPdDoc);
                        ReleaseComQuietly(fallbackAvDoc);
                        matchedAvDoc = avDocObj;
                        matchedPdDoc = pdDocObj;
                        return true;
                    }

                    string openName = null;
                    try { openName = Convert.ToString(pdDoc.GetFileName()); } catch { }
                    if (!string.IsNullOrEmpty(openName) &&
                        string.Equals(openName, targetFileName, StringComparison.OrdinalIgnoreCase))
                    {
                        fileNameMatches++;
                        if (fileNameMatches == 1)
                        {
                            fallbackAvDoc = avDocObj;
                            fallbackPdDoc = pdDocObj;
                            continue;
                        }
                    }

                    ReleaseComQuietly(pdDocObj);
                    ReleaseComQuietly(avDocObj);
                }
                catch
                {
                    ReleaseComQuietly(pdDocObj);
                    ReleaseComQuietly(avDocObj);
                }
            }

            // 仅当 Acrobat 中只有一个同名文件时使用文件名兜底，避免多个同名文件误关
            if (fileNameMatches == 1 && fallbackAvDoc != null && fallbackPdDoc != null)
            {
                matchedAvDoc = fallbackAvDoc;
                matchedPdDoc = fallbackPdDoc;
                return true;
            }

            ReleaseComQuietly(fallbackPdDoc);
            ReleaseComQuietly(fallbackAvDoc);
            return false;
        }

        private static async Task<bool> WaitForFileUnlockedAsync(string path, TimeSpan timeout, CancellationToken token)
        {
            if (!File.Exists(path))
                return false;

            DateTime deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow <= deadline)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        return true;
                    }
                }
                catch (IOException)
                {
                    await Task.Delay(120, token).ConfigureAwait(false);
                }
                catch (UnauthorizedAccessException)
                {
                    await Task.Delay(120, token).ConfigureAwait(false);
                }
            }
            return false;
        }

        private static string NormalizeFullPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;
            try
            {
                return Path.GetFullPath(path.Trim());
            }
            catch
            {
                return path.Trim();
            }
        }

        private static string NormalizeDir(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir))
                return string.Empty;
            return NormalizeFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static void TryDeleteQuietly(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    File.Delete(path);
            }
            catch { }
        }

        private static void ReleaseComQuietly(object comObj)
        {
            if (comObj == null)
                return;
            try
            {
                if (Marshal.IsComObject(comObj))
                    Marshal.ReleaseComObject(comObj);
            }
            catch { }
        }
    }
}
