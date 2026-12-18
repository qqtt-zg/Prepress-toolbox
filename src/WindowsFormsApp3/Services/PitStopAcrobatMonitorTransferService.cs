using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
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
        /// <summary>目标文件已安全送入监控目录，但删除临时源文件失败时的补充提示。</summary>
        public string SourceDeleteWarning { get; set; }
    }

    /// <summary>
    /// 负责通过 Adobe Acrobat 官方 COM 接口（AcroExch）精确保存、关闭指定已读 PDF，
    /// 并以原子安全方式移动或复制到主软件监控路径（热文件夹）。
    /// </summary>
    internal static class PitStopAcrobatMonitorTransferService
    {
        private const short PdSaveFull = 1;
        private const short PdSaveFullCopy = 3; // PDSaveFull (1) | PDSaveCopy (2)：另存副本，不修改原文件也不切换文档路径
        private const int PdDocNeedsSaveFlag = 1;

        /// <summary>
        /// 当 Adobe Acrobat 已在运行时，直接通过官方 COM（AcroExch.AVDoc.Open）在当前实例中秒开目标 PDF，
        /// 跳过 Windows ShellExecute 拉起临时进程转发造成的 2~5 秒卡顿；未运行或 COM 不可用时回退默认程序打开。
        /// </summary>
        public static void OpenInAcrobatOrDefault(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return;

            if (!IsAcrobatProcessRunning())
            {
                PitStopBackupService.OpenWithDefaultApp(filePath, out _);
                return;
            }

            // 放到后台 STA 线程发起 COM 打开，绝不阻塞工具箱/悬浮窗 UI 线程
            var thread = new Thread(() =>
            {
                if (!TryOpenInRunningAcrobatOnSta(filePath))
                {
                    PitStopBackupService.OpenWithDefaultApp(filePath, out _);
                }
            })
            {
                IsBackground = true,
                Name = "PitStopAcrobatComOpen"
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        private static bool TryOpenInRunningAcrobatOnSta(string filePath)
        {
            object appObj = null;
            object existingAvDoc = null;
            object existingPdDoc = null;
            object newAvDoc = null;
            try
            {
                appObj = TryAttachRunningAcrobatApp();
                if (appObj == null)
                    return false;

                dynamic app = appObj;
                if (TryFindOpenAvDoc(appObj, filePath, out existingAvDoc, out existingPdDoc, allowFileNameFallback: false, out _))
                {
                    try
                    {
                        app.Show();
                        ((dynamic)existingAvDoc).BringToFront();
                    }
                    catch { }
                    return true;
                }

                Type avDocType = Type.GetTypeFromProgID("AcroExch.AVDoc");
                if (avDocType == null)
                    return false;

                newAvDoc = Activator.CreateInstance(avDocType);
                if (newAvDoc == null)
                    return false;

                dynamic avDoc = newAvDoc;
                bool opened = (bool)avDoc.Open(filePath, "");
                if (opened)
                {
                    try
                    {
                        app.Show();
                        avDoc.BringToFront();
                    }
                    catch { }
                }
                return opened;
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"Acrobat COM 直接打开 PDF 失败，回退默认程序打开：{ex.Message}");
                return false;
            }
            finally
            {
                ReleaseComQuietly(existingPdDoc);
                ReleaseComQuietly(existingAvDoc);
                ReleaseComQuietly(newAvDoc);
                ReleaseComQuietly(appObj);
            }
        }

        /// <summary>
        /// 免抢锁查询指定 PDF 当前是否仍在 Acrobat 标签页中打开。
        /// 返回 true=仍在打开，false=Acrobat 已关闭该文档或进程未运行，null=COM 不可用（可回退文件锁检测）。
        /// </summary>
        public static bool? IsDocumentOpenInAcrobat(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return false;
            if (!IsAcrobatProcessRunning())
                return false;

            try
            {
                return RunOnStaThread<bool?>(() =>
                {
                    object appObj = null;
                    object avDocObj = null;
                    object pdDocObj = null;
                    try
                    {
                        appObj = TryAttachRunningAcrobatApp();
                        if (appObj == null)
                            return null;
                        if (TryFindOpenAvDoc(appObj, filePath, out avDocObj, out pdDocObj, allowFileNameFallback: false, out bool hasUnverifiedSameFileName))
                            return true;
                        return hasUnverifiedSameFileName ? (bool?)null : false;
                    }
                    catch
                    {
                        return null;
                    }
                    finally
                    {
                        ReleaseComQuietly(pdDocObj);
                        ReleaseComQuietly(avDocObj);
                        ReleaseComQuietly(appObj);
                    }
                }, timeoutMs: 1500, timedOutFallback: null);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 通过 Acrobat COM 查找并保存指定路径的文档。
        /// 仅在 Acrobat 未运行或文件已关闭未占用时跳过保存；若文件仍在 Acrobat 中打开但自动保存失败，
        /// 会明确返回失败而不是静默跳过，避免后续核对误读到磁盘上的未保存原稿。
        /// </summary>
        public static AcrobatDocActionResult SaveIfOpenInAcrobat(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return new AcrobatDocActionResult { Success = false, Message = "未指定 PDF 路径。" };

            return RunOnStaThreadWithDynamicTimeout(
                controller => SaveIfOpenInAcrobatOnSta(filePath, controller),
                initialTimeoutMs: 15000,
                buildTimedOutFallback: controller => new AcrobatDocActionResult
                {
                    Success = false,
                    DocumentWasOpen = true,
                    Message = controller.EnteredSavePhase
                        ? $"Acrobat 保存大文档超时（已等待 {controller.CurrentTimeoutSeconds} 秒" +
                          (controller.PageCount > 0 ? $"，约 {controller.PageCount} 页" : "") +
                          "），请等待 Acrobat 右下角保存进度结束后再重试。"
                        : "连接 Acrobat 超时（可能正有弹窗未关闭），请关闭 Acrobat 弹窗或手动 Ctrl+S 保存后重试。"
                });
        }

        private static AcrobatDocActionResult SaveIfOpenInAcrobatOnSta(string filePath, StaTimeoutController timeoutController)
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

                if (!TryFindOpenAvDoc(appObj, filePath, out avDocObj, out pdDocObj, allowFileNameFallback: false, out _, out string matchDiagnostics))
                {
                    if (IsFileWriteLocked(filePath))
                    {
                        LogHelper.Warn($"文件仍被占用，但未在 Acrobat 打开列表中匹配到标签页：{filePath}（{matchDiagnostics}）");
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
                    int pageCount = TryReadPageCount(pdDocObj);
                    int saveTimeoutMs = ComputeSaveTimeoutMs(pageCount);
                    timeoutController?.EnterSavePhase(pageCount, saveTimeoutMs);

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
                                int flushWaitSec = Math.Max(15, Math.Min(120, saveTimeoutMs / 2000));
                                saved = WaitForAcrobatSaveFlush(pdDocObj, filePath, beforeStamp, TimeSpan.FromSeconds(flushWaitSec));
                            }
                        }
                        catch (Exception ex)
                        {
                            LogHelper.Warn($"Acrobat 菜单保存回退异常：{ex.Message}");
                        }
                    }
                    else
                    {
                        WaitForFileReadable(filePath, TimeSpan.FromSeconds(5));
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
        /// 通过 Acrobat COM（PDSaveFull | PDSaveCopy）将当前在 Acrobat 中打开的文档（含未保存编辑）
        /// 直接无损导出副本到本机暂存路径，绝不改写原路径文件，大幅降低局域网共享读写耗时。
        /// 文档未在 Acrobat 中打开时返回 Success=true, DocumentWasOpen=false，由调用方读取磁盘原文件。
        /// </summary>
        public static AcrobatDocActionResult SaveCopyIfOpenInAcrobat(string filePath, string destinationCopyPath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || string.IsNullOrWhiteSpace(destinationCopyPath))
                return new AcrobatDocActionResult { Success = false, Message = "未指定 PDF 路径或导出目标路径。" };

            return RunOnStaThreadWithDynamicTimeout(
                controller => SaveCopyIfOpenInAcrobatOnSta(filePath, destinationCopyPath, controller),
                initialTimeoutMs: 15000,
                buildTimedOutFallback: controller => new AcrobatDocActionResult
                {
                    Success = false,
                    DocumentWasOpen = true,
                    Message = controller.EnteredSavePhase
                        ? $"Acrobat 导出大文档副本超时（已等待 {controller.CurrentTimeoutSeconds} 秒" +
                          (controller.PageCount > 0 ? $"，约 {controller.PageCount} 页" : "") +
                          "），请等待 Acrobat 写入结束后再重试。"
                        : "连接 Acrobat 导出副本超时（可能正有弹窗未关闭），请关闭 Acrobat 弹窗或手动保存后重试。"
                });
        }

        private static AcrobatDocActionResult SaveCopyIfOpenInAcrobatOnSta(string filePath, string destinationCopyPath, StaTimeoutController timeoutController)
        {
            if (!IsAcrobatProcessRunning())
            {
                return new AcrobatDocActionResult
                {
                    Success = true,
                    DocumentWasOpen = false,
                    Message = "Acrobat 未运行，将直接读取磁盘文件。"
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
                    LogHelper.Warn("检测到 Acrobat 正在运行，但无法连接 AcroExch.App COM 接口（导出副本）。");
                    if (IsFileWriteLocked(filePath))
                    {
                        return new AcrobatDocActionResult
                        {
                            Success = false,
                            DocumentWasOpen = true,
                            Message = "无法连接 Acrobat 导出副本（可能是管理员权限不一致），请先在 Acrobat 里手动保存后重试。"
                        };
                    }

                    return new AcrobatDocActionResult
                    {
                        Success = true,
                        DocumentWasOpen = false,
                        Message = "文件未被 Acrobat 占用，将直接读取磁盘版本。"
                    };
                }

                if (!TryFindOpenAvDoc(appObj, filePath, out avDocObj, out pdDocObj, allowFileNameFallback: false, out _, out string matchDiagnostics))
                {
                    if (IsFileWriteLocked(filePath))
                    {
                        LogHelper.Warn($"导出副本时文件仍被占用，但未在 Acrobat 打开列表中匹配到标签页：{filePath}（{matchDiagnostics}）");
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

                string destDir = Path.GetDirectoryName(destinationCopyPath);
                if (!string.IsNullOrEmpty(destDir) && !Directory.Exists(destDir))
                    Directory.CreateDirectory(destDir);

                dynamic pdDoc = pdDocObj;
                int pageCount = TryReadPageCount(pdDocObj);
                int saveTimeoutMs = ComputeSaveTimeoutMs(pageCount);
                timeoutController?.EnterSavePhase(pageCount, saveTimeoutMs);

                bool saved = (bool)pdDoc.Save(PdSaveFullCopy, destinationCopyPath);
                if (saved && File.Exists(destinationCopyPath))
                {
                    WaitForFileReadable(destinationCopyPath, TimeSpan.FromSeconds(5));
                    return new AcrobatDocActionResult
                    {
                        Success = true,
                        DocumentWasOpen = true,
                        Message = "已从 Acrobat 导出当前编辑副本。"
                    };
                }

                return new AcrobatDocActionResult
                {
                    Success = false,
                    DocumentWasOpen = true,
                    Message = "Acrobat 导出编辑副本未成功，请先在 Acrobat 中按 Ctrl+S 保存后重试。"
                };
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"调用 Acrobat COM 导出文档副本失败：{ex.Message}");
                return new AcrobatDocActionResult
                {
                    Success = false,
                    DocumentWasOpen = true,
                    Message = $"调用 Acrobat 导出副本失败：{ex.Message}"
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
        /// 通过 Acrobat COM 精确关闭指定路径的文档标签页并等待文件句柄释放。
        /// 默认启用未保存保护（若文档仍有未保存修改或无法确认保存状态，则拒绝静默强关）。
        /// </summary>
        public static Task<AcrobatDocActionResult> CloseInAcrobatAndWaitUnlockAsync(
            string filePath,
            CancellationToken cancellationToken = default) =>
            CloseInAcrobatAndWaitUnlockAsync(filePath, cancellationToken, discardUnsavedChanges: false);

        /// <summary>
        /// 通过 Acrobat COM 精确关闭指定路径的文档标签页并等待文件句柄释放。
        /// 仅在明确要放弃修改（如恢复原始备份）时将 <paramref name="discardUnsavedChanges"/> 设为 true。
        /// </summary>
        public static async Task<AcrobatDocActionResult> CloseInAcrobatAndWaitUnlockAsync(
            string filePath,
            CancellationToken cancellationToken,
            bool discardUnsavedChanges,
            bool waitUnlock = true)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return new AcrobatDocActionResult { Success = false, Message = "未指定 PDF 路径。" };

            var closeStep = await Task.Run(() => RunOnStaThread(() => CloseInAcrobatOnSta(filePath, discardUnsavedChanges), timeoutMs: 30000,
                    timedOutFallback: new AcrobatDocActionResult
                    {
                        Success = false,
                        DocumentWasOpen = true,
                        Message = "关闭 Acrobat 标签页超时（可能大文件正在释放内存或正有弹窗未关闭），请手动关闭后重试。"
                    }), cancellationToken)
                .ConfigureAwait(false);
            if (!closeStep.Success)
                return closeStep;

            if (!waitUnlock)
            {
                return new AcrobatDocActionResult
                {
                    Success = true,
                    DocumentWasOpen = closeStep.DocumentWasOpen,
                    Message = closeStep.DocumentWasOpen ? "已关闭 Acrobat 标签页。" : "文档未在 Acrobat 中打开。"
                };
            }

            // 等待 Acrobat 彻底释放文件锁（大文件关闭释放句柄较慢，最多等待 15 秒）
            bool unlocked = await WaitForFileUnlockedAsync(filePath, TimeSpan.FromSeconds(15), cancellationToken)
                .ConfigureAwait(false);
            if (!unlocked)
            {
                LogHelper.Warn($"关闭 Acrobat 标签页后文件在 15 秒内仍被占用：{filePath}");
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

        internal static bool ShouldBlockCloseForUnsavedState(
            bool discardUnsavedChanges,
            bool canReadNeedsSave,
            bool needsSave) =>
            !discardUnsavedChanges && (!canReadNeedsSave || needsSave);

        private static AcrobatDocActionResult CloseInAcrobatOnSta(string filePath, bool discardUnsavedChanges)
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
                if (appObj != null)
                {
                    if (TryFindOpenAvDoc(appObj, filePath, out avDocObj, out pdDocObj, allowFileNameFallback: false, out _, out string closeDiagnostics))
                    {
                        wasOpen = true;
                        // 非明确放弃修改的场景，关页前必须确认文档已保存，严禁通过 AVDoc.Close(1) 静默丢弃未保存改动。
                        bool canReadNeedsSave = TryReadNeedsSave(pdDocObj, out bool needsSave);
                        if (ShouldBlockCloseForUnsavedState(discardUnsavedChanges, canReadNeedsSave, needsSave))
                        {
                            return new AcrobatDocActionResult
                            {
                                Success = false,
                                DocumentWasOpen = true,
                                Message = "Acrobat 中的当前文档仍有未保存的修改（或无法确认保存状态），已停止自动关闭。请先在 Acrobat 中按 Ctrl+S 保存后重试。"
                            };
                        }

                        // 先释放 PDDoc 引用，再调用 AVDoc.Close(1)（已确认无需保存，或调用方明确允许放弃修改）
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
                    else if (IsFileWriteLocked(filePath))
                    {
                        LogHelper.Warn($"关闭前文件仍被占用，但未在 Acrobat 打开列表中匹配到标签页：{filePath}（{closeDiagnostics}）");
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
        public static MonitorTransferResult TransferToMonitorDirectory(
            string sourcePath,
            string monitorDirectory,
            bool copyMode,
            string targetFileNameOverride = null)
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

                if (sameDirectory && !copyMode && string.IsNullOrWhiteSpace(targetFileNameOverride))
                {
                    return new MonitorTransferResult
                    {
                        Success = true,
                        AlreadyInTargetDir = true,
                        TargetPath = sourcePath,
                        Message = "文件已在监控路径中，已完成保存与关闭。"
                    };
                }

                string fileName = string.IsNullOrWhiteSpace(targetFileNameOverride)
                    ? Path.GetFileName(sourcePath)
                    : Path.GetFileName(targetFileNameOverride);
                string targetPath = GetUniqueTargetPath(monitorDirectory, fileName);
                string sourceDeleteWarning = null;

                if (copyMode)
                {
                    // 先复制到临时隐藏后缀，再原子改名为 .pdf，避免热文件夹监控在写入一半时抢读。
                    string stagingPath = Path.Combine(monitorDirectory, $".{Guid.NewGuid():N}.tmp");
                    try
                    {
                        RetryIoAction(() => File.Copy(sourcePath, stagingPath, overwrite: true));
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
                        RetryIoAction(() => File.Move(sourcePath, targetPath));
                    }
                    else
                    {
                        // 跨盘移动：先复制到目标目录临时文件 -> 原子改名 -> 再删源文件，断电也不丢稿。
                        string stagingPath = Path.Combine(monitorDirectory, $".{Guid.NewGuid():N}.tmp");
                        try
                        {
                            RetryIoAction(() => File.Copy(sourcePath, stagingPath, overwrite: true));
                            File.Move(stagingPath, targetPath);
                        }
                        catch
                        {
                            TryDeleteQuietly(stagingPath);
                            throw;
                        }

                        // 目标文件已安全落盘到监控目录；删除临时源文件偶发被占用时短重试，避免误报“移动失败”导致重复送出。
                        try
                        {
                            RetryIoAction(() => File.Delete(sourcePath));
                        }
                        catch (Exception delEx)
                        {
                            sourceDeleteWarning = delEx.Message;
                            LogHelper.Warn($"文件已移入监控目录（{targetPath}），但删除源文件失败（{sourcePath}）：{delEx.Message}");
                        }
                    }
                }

                if (!File.Exists(targetPath))
                {
                    LogHelper.Error($"送入监控后未在目标目录检测到文件：{targetPath}");
                    return new MonitorTransferResult
                    {
                        Success = false,
                        Message = "执行完成后未在监控路径中检测到目标文件，请检查监控目录状态。"
                    };
                }

                LogHelper.Info($"PitStop 送入监控成功：{(copyMode ? "复制" : "移动")} {sourcePath} -> {targetPath}");
                return new MonitorTransferResult
                {
                    Success = true,
                    TargetPath = targetPath,
                    SourceDeleteWarning = sourceDeleteWarning,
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
        /// 将 Acrobat JavaScript 返回的设备无关路径（如 /D/dir/file.pdf、//server/share/file.pdf 或单斜杠 UNC /前台99/j/file.pdf）
        /// 转换为标准 Windows 路径。
        /// </summary>
        internal static string NormalizeAcrobatJsPath(string jsPath)
        {
            if (string.IsNullOrWhiteSpace(jsPath))
                return null;

            string trimmed = jsPath.Trim();
            // 标准盘符格式：/D/folder/file.pdf -> D:\folder\file.pdf（仅限 ASCII 盘符 A-Z，避免误伤单字中文主机名）
            if (trimmed.Length >= 3 && trimmed[0] == '/' && IsAsciiDriveLetter(trimmed[1]) && trimmed[2] == '/')
            {
                return $"{char.ToUpperInvariant(trimmed[1])}:\\{trimmed.Substring(3).Replace('/', '\\')}";
            }

            // UNC 网络共享格式：Acrobat 在 Windows 下对局域网路径可能返回 //server/share/...，
            // 也常按设备无关路径规范返回单斜杠 /前台99/j/... 或 /192.168.1.99/share/...；
            // 若直接 Replace('/', '\\') 会变成 \前台99\j\...，再经 Path.GetFullPath 错拼成 C:\前台99\j\... 导致无法匹配标签页。
            if (trimmed.StartsWith("//", StringComparison.Ordinal))
            {
                return trimmed.Replace('/', '\\');
            }

            if (trimmed.Length >= 3 && trimmed[0] == '/' && trimmed.IndexOf('/', 1) > 0)
            {
                return @"\\" + trimmed.Substring(1).Replace('/', '\\');
            }

            return trimmed.Replace('/', '\\');
        }

        private static bool IsAsciiDriveLetter(char ch) =>
            (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z');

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

        /// <summary>
        /// 按文档页数动态计算 Acrobat 保存/导出超时时间：小文档保底 60 秒，千页级大文档自动按页数加宽至最长 5 分钟（300 秒），
        /// 避免 3000+ 页大 PDF 正在正常写盘时被 12 秒短超时误判失败。
        /// </summary>
        internal static int ComputeSaveTimeoutMs(int pageCount)
        {
            if (pageCount <= 0)
                return 90000;
            long ms = 60000L + pageCount * 35L;
            if (ms < 60000L)
                return 60000;
            if (ms > 300000L)
                return 300000;
            return (int)ms;
        }

        internal sealed class StaTimeoutController
        {
            private readonly object _gate = new object();
            private DateTime _deadlineUtc;
            private int _timeoutMs;
            private bool _enteredSavePhase;
            private int _pageCount;

            public StaTimeoutController(int initialTimeoutMs)
            {
                _timeoutMs = Math.Max(100, initialTimeoutMs);
                _deadlineUtc = DateTime.UtcNow.AddMilliseconds(_timeoutMs);
            }

            public DateTime DeadlineUtc
            {
                get { lock (_gate) return _deadlineUtc; }
            }

            public bool EnteredSavePhase
            {
                get { lock (_gate) return _enteredSavePhase; }
            }

            public int PageCount
            {
                get { lock (_gate) return _pageCount; }
            }

            public int CurrentTimeoutSeconds
            {
                get { lock (_gate) return Math.Max(1, (int)Math.Round(_timeoutMs / 1000.0)); }
            }

            public void EnterSavePhase(int pageCount, int saveTimeoutMs)
            {
                lock (_gate)
                {
                    _enteredSavePhase = true;
                    _pageCount = Math.Max(0, pageCount);
                    _timeoutMs = Math.Max(100, saveTimeoutMs);
                    DateTime nextDeadline = DateTime.UtcNow.AddMilliseconds(_timeoutMs);
                    if (nextDeadline > _deadlineUtc)
                        _deadlineUtc = nextDeadline;
                }
            }
        }

        /// <summary>确保 Acrobat OLE COM 调用在 STA 线程上执行，并带超时保护，避免 Acrobat 弹窗或卡顿时永久挂死。</summary>
        private static T RunOnStaThread<T>(Func<T> action, int timeoutMs = 10000, T timedOutFallback = default) =>
            RunOnStaThreadWithDynamicTimeout(_ => action(), timeoutMs, _ => timedOutFallback);

        /// <summary>
        /// 两阶段动态超时 STA 执行器：
        /// 1. 连接/定位标签页阶段维持较短超时（如 15 秒），若 Acrobat 真有模态弹窗卡死可快速报错；
        /// 2. 一旦定位成功并进入大文件保存阶段，由 STA 线程调用 <see cref="StaTimeoutController.EnterSavePhase"/> 动态延长至分钟级超时。
        /// </summary>
        internal static T RunOnStaThreadWithDynamicTimeout<T>(
            Func<StaTimeoutController, T> action,
            int initialTimeoutMs,
            Func<StaTimeoutController, T> buildTimedOutFallback)
        {
            var controller = new StaTimeoutController(initialTimeoutMs);
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
                return action(controller);

            T result = default;
            Exception captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    result = action(controller);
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

            while (true)
            {
                TimeSpan remaining = controller.DeadlineUtc - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero)
                {
                    LogHelper.Warn($"Acrobat COM STA 调用超时（阶段={(controller.EnteredSavePhase ? "保存" : "连接")}，等待>{controller.CurrentTimeoutSeconds}s，页数={controller.PageCount}），已跳过本次等待避免阻塞。");
                    return buildTimedOutFallback(controller);
                }

                int sliceMs = (int)Math.Min(250, Math.Max(15, remaining.TotalMilliseconds));
                if (thread.Join(sliceMs))
                    break;
            }

            if (captured != null)
                throw new InvalidOperationException(captured.Message, captured);
            return result;
        }

        private static int TryReadPageCount(object pdDocObj)
        {
            if (pdDocObj == null)
                return 0;
            try
            {
                dynamic pdDoc = pdDocObj;
                int pages = (int)pdDoc.GetNumPages();
                return pages > 0 ? pages : 0;
            }
            catch
            {
                return 0;
            }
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

        /// <summary>
        /// 从已打开的 Acrobat 文档列表中定位与 <paramref name="targetPath"/> 匹配的文档索引。
        /// 只要已读出完整路径且与目标路径不一致（例如另一目录的同名稿），绝不进入文件名兜底匹配。
        /// </summary>
        internal static int SelectMatchingOpenDocumentIndex(
            IReadOnlyList<(string FullPath, string FileName)> openDocuments,
            string targetPath,
            bool allowFileNameFallback,
            out bool hasUnverifiedSameFileName)
        {
            hasUnverifiedSameFileName = false;
            if (openDocuments == null || openDocuments.Count == 0 || string.IsNullOrWhiteSpace(targetPath))
                return -1;

            string normalizedTarget = NormalizeFullPath(targetPath);
            string targetFileName = Path.GetFileName(targetPath);
            int fallbackIndex = -1;
            int unknownPathFileNameMatches = 0;

            for (int i = 0; i < openDocuments.Count; i++)
            {
                string docFullPath = NormalizeFullPath(openDocuments[i].FullPath);
                if (!string.IsNullOrEmpty(docFullPath))
                {
                    if (string.Equals(docFullPath, normalizedTarget, StringComparison.OrdinalIgnoreCase))
                        return i;

                    // 已明确知道该标签页属于另一个路径，绝不参与按文件名兜底匹配，防止误选别处同名稿。
                    continue;
                }

                string openName = openDocuments[i].FileName;
                if (!string.IsNullOrEmpty(openName) &&
                    !string.IsNullOrEmpty(targetFileName) &&
                    string.Equals(openName, targetFileName, StringComparison.OrdinalIgnoreCase))
                {
                    hasUnverifiedSameFileName = true;
                    unknownPathFileNameMatches++;
                    if (unknownPathFileNameMatches == 1)
                        fallbackIndex = i;
                }
            }

            if (allowFileNameFallback && unknownPathFileNameMatches == 1)
                return fallbackIndex;

            return -1;
        }

        /// <summary>
        /// 通过反射 IDispatch（BindingFlags.GetProperty）读取 Acrobat JSObject 的 path 属性。
        /// Adobe Acrobat 的 JSObject 无标准 ITypeInfo，在 C# 中直接用 ((dynamic)jsObj).path
        /// 会在 DLR ComBinder 中稳定抛出 ArgumentException (E_INVALIDARG)，必须通过 InvokeMember 读取。
        /// </summary>
        internal static string TryReadAcrobatJsPath(object jsObj, out string errorDetail)
        {
            errorDetail = null;
            if (jsObj == null)
                return null;

            try
            {
                object rawPath = jsObj.GetType().InvokeMember(
                    "path",
                    BindingFlags.GetProperty | BindingFlags.Public | BindingFlags.Instance,
                    binder: null,
                    target: jsObj,
                    args: null);
                return Convert.ToString(rawPath);
            }
            catch (Exception ex)
            {
                Exception inner = ex is TargetInvocationException tie && tie.InnerException != null
                    ? tie.InnerException
                    : ex;
                errorDetail = $"{inner.GetType().Name}: {inner.Message}";
                return null;
            }
        }

        private static bool TryFindOpenAvDoc(
            object appObj,
            string targetPath,
            out object matchedAvDoc,
            out object matchedPdDoc,
            bool allowFileNameFallback,
            out bool hasUnverifiedSameFileName) =>
            TryFindOpenAvDoc(appObj, targetPath, out matchedAvDoc, out matchedPdDoc,
                allowFileNameFallback, out hasUnverifiedSameFileName, out _);

        private static bool TryFindOpenAvDoc(
            object appObj,
            string targetPath,
            out object matchedAvDoc,
            out object matchedPdDoc,
            bool allowFileNameFallback,
            out bool hasUnverifiedSameFileName,
            out string diagnostics)
        {
            matchedAvDoc = null;
            matchedPdDoc = null;
            hasUnverifiedSameFileName = false;
            diagnostics = null;

            dynamic app = appObj;
            int count = 0;
            try
            {
                count = (int)app.GetNumAVDocs();
            }
            catch (Exception ex)
            {
                diagnostics = $"GetNumAVDocs 失败: {ex.GetType().Name}: {ex.Message}";
                return false;
            }

            var openDocInfos = new List<(string FullPath, string FileName)>(count);
            var diagItems = new List<string>(count);
            var openAvDocs = new List<object>(count);
            var openPdDocs = new List<object>(count);
            try
            {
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
                        string jsError = null;
                        try
                        {
                            jsObj = pdDoc.GetJSObject();
                            if (jsObj != null)
                            {
                                string jsPath = TryReadAcrobatJsPath(jsObj, out jsError);
                                fullPath = NormalizeFullPath(NormalizeAcrobatJsPath(jsPath));
                            }
                            else
                            {
                                jsError = "JSObject=null";
                            }
                        }
                        catch (Exception ex)
                        {
                            // 某些受保护文档可能无法读 JSObject，此时 fullPath 保持 null，交由调用方决定是否允许兜底
                            jsError = $"{ex.GetType().Name}: {ex.Message}";
                        }
                        finally
                        {
                            ReleaseComQuietly(jsObj);
                        }

                        string openName = null;
                        try { openName = Convert.ToString(pdDoc.GetFileName()); } catch { }

                        openDocInfos.Add((fullPath, openName));
                        diagItems.Add(string.IsNullOrEmpty(jsError)
                            ? $"[{i}] name={openName ?? "<null>"} path={fullPath ?? "<null>"}"
                            : $"[{i}] name={openName ?? "<null>"} path={fullPath ?? "<null>"} jsErr={jsError}");
                        openAvDocs.Add(avDocObj);
                        openPdDocs.Add(pdDocObj);
                    }
                    catch (Exception ex)
                    {
                        diagItems.Add($"[{i}] readErr={ex.GetType().Name}: {ex.Message}");
                        ReleaseComQuietly(pdDocObj);
                        ReleaseComQuietly(avDocObj);
                    }
                }

                int matchedIndex = SelectMatchingOpenDocumentIndex(
                    openDocInfos, targetPath, allowFileNameFallback, out hasUnverifiedSameFileName);
                if (matchedIndex >= 0)
                {
                    matchedAvDoc = openAvDocs[matchedIndex];
                    matchedPdDoc = openPdDocs[matchedIndex];
                    openAvDocs[matchedIndex] = null;
                    openPdDocs[matchedIndex] = null;
                    return true;
                }

                diagnostics = count == 0
                    ? "GetNumAVDocs=0"
                    : $"GetNumAVDocs={count}; {string.Join(" | ", diagItems)}";
                return false;
            }
            finally
            {
                for (int i = 0; i < openPdDocs.Count; i++)
                    ReleaseComQuietly(openPdDocs[i]);
                for (int i = 0; i < openAvDocs.Count; i++)
                    ReleaseComQuietly(openAvDocs[i]);
            }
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

        private static void RetryIoAction(Action action, int maxAttempts = 3, int delayMs = 200)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    action();
                    return;
                }
                catch (Exception ex) when (attempt < maxAttempts &&
                    (ex is IOException || ex is UnauthorizedAccessException))
                {
                    Thread.Sleep(delayMs);
                }
            }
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
