using System;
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

        /// <summary>
        /// 通过 Acrobat COM 查找并保存指定路径的文档。
        /// 若该文档当前未在 Acrobat 中打开（用户已自行保存关闭），也返回成功，不阻塞后续移交。
        /// </summary>
        public static AcrobatDocActionResult SaveIfOpenInAcrobat(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return new AcrobatDocActionResult { Success = false, Message = "未指定 PDF 路径。" };

            object appObj = null;
            object avDocObj = null;
            object pdDocObj = null;
            try
            {
                appObj = TryGetRunningAcrobatApp();
                if (appObj == null)
                {
                    return new AcrobatDocActionResult
                    {
                        Success = true,
                        DocumentWasOpen = false,
                        Message = "Acrobat 未运行，将直接处理磁盘文件。"
                    };
                }

                if (!TryFindOpenAvDoc(appObj, filePath, out avDocObj, out pdDocObj))
                {
                    return new AcrobatDocActionResult
                    {
                        Success = true,
                        DocumentWasOpen = false,
                        Message = "该文件当前未在 Acrobat 中打开。"
                    };
                }

                dynamic pdDoc = pdDocObj;
                bool saved = false;
                try
                {
                    saved = (bool)pdDoc.Save(PdSaveFull, filePath);
                }
                catch (Exception ex)
                {
                    LogHelper.Warn($"Acrobat COM PDDoc.Save 异常，尝试菜单保存回退：{ex.Message}");
                }

                if (!saved)
                {
                    try
                    {
                        dynamic avDoc = avDocObj;
                        dynamic app = appObj;
                        avDoc.BringToFront();
                        saved = (bool)app.MenuItemExecute("Save");
                    }
                    catch (Exception ex)
                    {
                        LogHelper.Warn($"Acrobat 菜单保存回退异常：{ex.Message}");
                    }
                }

                return new AcrobatDocActionResult
                {
                    Success = saved,
                    DocumentWasOpen = true,
                    Message = saved ? "已在 Acrobat 中保存文档。" : "Acrobat 保存失败，请先手动按 Ctrl+S 保存后重试。"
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

            object appObj = null;
            object avDocObj = null;
            object pdDocObj = null;
            bool wasOpen = false;
            try
            {
                appObj = TryGetRunningAcrobatApp();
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

            // 等待 Acrobat 彻底释放文件锁（最多等待 3 秒）
            bool unlocked = await WaitForFileUnlockedAsync(filePath, TimeSpan.FromSeconds(3), cancellationToken)
                .ConfigureAwait(false);
            if (!unlocked)
            {
                return new AcrobatDocActionResult
                {
                    Success = false,
                    DocumentWasOpen = wasOpen,
                    Message = "文件仍被 Acrobat 或其他程序占用，请确认标签页已关闭后重试。"
                };
            }

            return new AcrobatDocActionResult
            {
                Success = true,
                DocumentWasOpen = wasOpen,
                Message = wasOpen ? "已关闭 Acrobat 标签页。" : "文件未被占用。"
            };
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

        private static object TryGetRunningAcrobatApp()
        {
            try
            {
                return Marshal.GetActiveObject("AcroExch.App");
            }
            catch (COMException)
            {
                return null;
            }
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
