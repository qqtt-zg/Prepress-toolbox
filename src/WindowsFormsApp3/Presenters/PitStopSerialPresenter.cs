using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Ookii.Dialogs.WinForms;
using WindowsFormsApp3.Forms.Utils;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Services;
using WindowsFormsApp3.Utils;
using PdfFileStamp = System.ValueTuple<long, long, ulong, uint>;

namespace WindowsFormsApp3.Presenters
{
    internal sealed class PitStopSerialPresenter : IDisposable
    {
        private static readonly string[] InstructionAnchors = { "更改内容", "修改内容", "铭牌尺寸", "贴纸尺寸",
            "条码尺寸", "流水号编辑", "流水号由", "编辑内容" };
        private readonly PitStopSerialFloatingForm _view;
        private readonly Action<PitStopSerialOptions> _saveOptions;
        private readonly Func<bool> _isPaused;
        private readonly AcrobatActiveFileResolver _resolver = new AcrobatActiveFileResolver();
        private readonly PitStopBackupService _backupService;
        private readonly Action<string> _openDroppedFile;
        private readonly Func<string, AcrobatDocActionResult> _saveInAcrobat;
        private readonly Func<string, string, AcrobatDocActionResult> _saveCopyInAcrobat;
        private readonly Func<string, CancellationToken, Task<AcrobatDocActionResult>> _closeInAcrobat;
        private readonly Func<string, CancellationToken, Task<AcrobatDocActionResult>> _closeDiscardInAcrobat;
        private readonly Func<string, CancellationToken, Task<AcrobatDocActionResult>> _closeDiscardNoWaitInAcrobat;
        private readonly Func<string> _getMonitorDirectory;
        private readonly Func<AcrobatActiveDocState, IntPtr[], AcrobatLinkedDocState> _checkLinkedDocumentState;
        private readonly bool _hasCustomLinkCloseCheck;
        private readonly Func<string, string, string, SizeF?, int?, (bool Applied, SizeF? Target, int? TargetPages)> _showFinishedSizeAlert;
        private readonly System.Windows.Forms.Timer _linkWatchTimer;
        private CancellationTokenSource _work;
        private string _path;
        private PitStopPdfPageText _page;
        private (long Length, long WriteTime, ulong FileId, uint Volume) _fileVersion;
        private SizeF? _targetSize;
        private bool _manualSizeTarget;
        private (long Codes, int Copies)? _detectedPagePlan;
        private (string First, string Last)? _detectedSerialBounds;
        private int? _manualTargetPages;
        private int _savedPdfPages;
        private bool _pageCountCheckedAfterRead;
        private PitStopFinishedPageSize _savedPageSize;
        private PitStopSerialBoundsCheckResult _savedSerialBounds;
        private PdfFileStamp _savedSizeVersion;
        private PdfFileStamp? _pendingSizeVersion;
        private bool _savedSizeReadFailed;
        private string _originalBackupPath;
        private string _lastAlertedFinishedSignature;
        private bool _finishedSizeAlertOpen;
        private bool _restoreBackupInProgress;
        private PitStopFinishedSizeForm _activeFinishedSizeAlert;
        private bool _crossCheckManuallyConfirmed;
        private bool _sourceCrossCheckClean;
        private string _lastAlertedCrossCheckSignature;
        private bool _crossCheckAlertOpen;
        private PitStopCrossCheckAlertForm _activeCrossCheckAlert;
        private Task _sizeRefreshTask = Task.CompletedTask;
        private AcrobatActiveDocState _link;
        private IntPtr[] _trackedDocViewHandles = Array.Empty<IntPtr>();
        private RectangleF _body;
        private RectangleF _instructions;
        private PitStopSerialExtractResult _serial;
        private PitStopBodySerialCheckResult _bodySerialCheck;
        private PitStopPoResult _po;
        private PitStopSerialCounter _confirmedCounter;
        private bool _isManuallyReleased;
        private int? _lastOrderQuantity;
        private PitStopExcelSerialWorkbook _excelWorkbook;
        private PitStopExcelSerialRow _matchedExcelRow;
        private string _canvasPlaceholderCode;
        private PitStopSerialStyleInfo _productStyle;
        private string _customOutputPrefix;
        private bool? _jobPrefixOverride;
        private bool _jobDefaultPrefix;
        private int _startPage = 1;
        private bool _mappingConfirmed;

        /// <summary>供单元测试替换「按首码确认放行」弹窗。</summary>
        internal Func<PitStopQuickReleaseRequest, PitStopSerialCounter> QuickReleasePrompt { get; set; }
        /// <summary>供单元测试拦截「保存并移动未完成」强提醒通知（title, message）。</summary>
        internal Action<string, string> TransferAlertHandler { get; set; }
        /// <summary>供单元测试拦截固定信息待核对/冲突弹窗并返回处理动作。</summary>
        internal Func<PitStopCrossCheckAlertContext, PitStopCrossCheckAlertOutcome> CrossCheckAlertPrompt { get; set; }
        /// <summary>供单元测试等待放行后的自动标色后台任务完成。</summary>
        internal Task PendingPostReleaseRecolorTask { get; private set; } = Task.CompletedTask;
        private bool _captureInProgress;
        private bool _pasteInProgress;
        private bool _autoFillInProgress;
        private CancellationTokenSource _automaticFillWork;
        private IntPtr _confirmedPreflightDialog;
        private string _ocrSerial;
        private string _ocrBody;
        private string _ocrInstructions;
        private string _sourceOriginalPath;
        private string _taggedWorkCopyPath;
        private FileSystemWatcher _workCopyWatcher;
        private PdfFileStamp? _workCopyLastSyncedVersion;
        private bool _sendToMonitorInProgress;
        private bool _pendingAutoDuplicateOnSend;
        private bool _syncingWorkCopyToSource;
        private bool _watchExternalFileClose;
        private bool _observedExternalFileOpen;
        private int _externalFileUnlockedTicks;
        private DateTime _externalFileWatchStartedUtc;
        private DateTime _externalFileWatchReadyUtc;
        private bool _checkingExternalClose;
        private bool _checkingLinkedState;
        private bool _pausedOnOtherAcrobatTab;
        private string _cachedOpenCheckPath;
        private bool? _cachedOpenCheckResult;
        private DateTime _cachedOpenCheckUtc;
        private const string OtherTabPausedMessage = "当前已切到其他 PDF，切回原稿可继续操作（或点「读当前页」切换）";
        private bool _workCopySyncedAtLeastOnce;
        private bool _firstCodeColorBusy;
        private bool _firstCodeTagged;
        private bool? _firstCodeTaggedWithPrefix;
        private string _firstCodeTaggedText;
        private PdfFileStamp? _firstCodeTaggedFileVersion;
        private bool _disposed;

        /// <summary>供单元测试替换外部程序（如 Acrobat）文件锁检测逻辑。</summary>
        internal Func<string, bool> IsExternalFileLocked { get; set; }

        /// <summary>供单元测试替换 MyAcroPlugin 实时快照检测逻辑。</summary>
        internal Func<string, ExternalDocumentBridgeCheck> CheckExternalBridgeState { get; set; }

        /// <summary>供单元测试替换 Win32 文档视图窗口检测逻辑。</summary>
        internal Func<string, bool> HasExternalDocumentView { get; set; }

        /// <summary>供单元测试替换 Acrobat COM 后台标签页打开状态查询（true=仍在打开，false=已关闭，null=不可用）。</summary>
        internal Func<string, bool?> IsDocumentOpenInAcrobatProbe { get; set; }

        /// <summary>供单元测试替换当前 UTC 时钟，验证宽限期与静默期逻辑。</summary>
        internal Func<DateTime> UtcNowProvider { get; set; }

        public PitStopSerialPresenter(PitStopSerialFloatingForm view, Action<PitStopSerialOptions> saveOptions,
            Func<bool> isPaused = null, Func<AcrobatActiveDocState, IntPtr[], AcrobatLinkedDocState> checkLinkedDocumentState = null,
            Func<string, string, string, SizeF?, int?, (bool Applied, SizeF? Target, int? TargetPages)> showFinishedSizeAlert = null,
            PitStopBackupService backupService = null,
            Action<string> openDroppedFile = null,
            Func<string, AcrobatDocActionResult> saveInAcrobat = null,
            Func<string, CancellationToken, Task<AcrobatDocActionResult>> closeInAcrobat = null,
            Func<string> getMonitorDirectory = null,
            Func<string, string, AcrobatDocActionResult> saveCopyInAcrobat = null)
        {
            _view = view;
            _saveOptions = saveOptions;
            _isPaused = isPaused ?? (() => false);
            _backupService = backupService ?? new PitStopBackupService(() => Options.BackupDirectory);
            _openDroppedFile = openDroppedFile ?? PitStopAcrobatMonitorTransferService.OpenInAcrobatOrDefault;
            _saveInAcrobat = saveInAcrobat ?? PitStopAcrobatMonitorTransferService.SaveIfOpenInAcrobat;
            _saveCopyInAcrobat = saveCopyInAcrobat ?? (saveInAcrobat != null
                ? new Func<string, string, AcrobatDocActionResult>((src, dst) =>
                {
                    var res = _saveInAcrobat(src);
                    if (!res.Success)
                        return res;
                    if (File.Exists(src))
                    {
                        string dir = Path.GetDirectoryName(dst);
                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                            Directory.CreateDirectory(dir);
                        File.Copy(src, dst, overwrite: true);
                    }
                    return res;
                })
                : PitStopAcrobatMonitorTransferService.SaveCopyIfOpenInAcrobat);
            _closeInAcrobat = closeInAcrobat ?? PitStopAcrobatMonitorTransferService.CloseInAcrobatAndWaitUnlockAsync;
            _closeDiscardInAcrobat = closeInAcrobat ??
                ((path, token) => PitStopAcrobatMonitorTransferService.CloseInAcrobatAndWaitUnlockAsync(
                    path, token, discardUnsavedChanges: true));
            _closeDiscardNoWaitInAcrobat = closeInAcrobat ??
                ((path, token) => PitStopAcrobatMonitorTransferService.CloseInAcrobatAndWaitUnlockAsync(
                    path, token, discardUnsavedChanges: true, waitUnlock: false));
            _getMonitorDirectory = getMonitorDirectory ?? (() => AppSettings.LastInputDir);
            _hasCustomLinkCloseCheck = checkLinkedDocumentState != null;
            _checkLinkedDocumentState = checkLinkedDocumentState ??
                ((linked, views) => _resolver.CheckLinkedDocumentState(linked, views, ProbeDocumentStillOpenInAcrobat));
            _showFinishedSizeAlert = showFinishedSizeAlert;
            _linkWatchTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _linkWatchTimer.Tick += (_, _) => OnWatchTimerTick();
            _view.Command += Dispatch;
            _view.FileDropped += OpenDropped;
            _view.PositionChanged += SavePosition;
            _view.DockStateChanged += SaveDockState;
            _view.VisibleChanged += ViewVisibilityChanged;
            _view.UpdateSendToMonitorState(Options.SendToMonitorCopy, _getMonitorDirectory());
            SyncAutoDuplicateView();
            SyncFirstCodeColorView();
        }

        private async Task ReadActiveAsync(CancellationToken token)
        {
            _view.Display(null, "正在确认 Acrobat 文档与页码…", "", 0, 0);
            var state = await _resolver.RequestAsync(token);
            token.ThrowIfCancellationRequested();
            if (state?.CanReadSavedPage == true)
            {
                await ReadPdfAsync(state.NormalizedFilePath, state.PageNumber, state, token);
                if (Options.AutoTagFirstCodeColor && CanRecolorCurrentFirstCode())
                {
                    await RecolorFirstCodeAsync(isAuto: true, reopenInAcrobatIfWasOpen: true, token);
                }
                if (PitStopSerialParserService.CanAutoCopy(Options.AutoCopy,
                    _ocrSerial == null && !_page.IsPopplerFallback && _fileVersion.FileId != 0, _mappingConfirmed,
                    Options.ActionVerified, _confirmedCounter != null))
                    await CopyAsync(PitStopHelperCommand.CopyTemplate, token, requireFreshLink: true);
                return;
            }

            ClearDocument();
            token.ThrowIfCancellationRequested();
            string message = state?.NeedsSave == true
                ? "Acrobat 有未保存修改或上次保存失败。请保存后重读。"
                : "无法确认当前页。请先切到 Acrobat 的目标页再读取，或拖入 PDF。";
            _view.Display(null, message, "", 0, 0);
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            _view.Command -= Dispatch;
            _view.FileDropped -= OpenDropped;
            _view.PositionChanged -= SavePosition;
            _view.DockStateChanged -= SaveDockState;
            _view.VisibleChanged -= ViewVisibilityChanged;
            _linkWatchTimer.Stop();
            _linkWatchTimer.Dispose();
            StopWorkCopyWatcher();
            CloseActiveFinishedSizeAlert();
            CloseActiveCrossCheckAlert();
            CleanupOriginalBackup();
            CleanupTaggedWorkCopy();
            _automaticFillWork?.Cancel();
            _work?.Cancel();
            _work?.Dispose();
        }

        internal string CurrentBackupPath => _originalBackupPath;
        internal string CurrentWorkingCopyPath => _taggedWorkCopyPath;
        internal string CurrentSourceOriginalPath => _sourceOriginalPath;
        internal PitStopExcelSerialWorkbook CurrentExcelWorkbook => _excelWorkbook;
        internal PitStopExcelSerialRow CurrentMatchedExcelRow => _matchedExcelRow;
        private string CurrentExcelLookupPath =>
            !string.IsNullOrWhiteSpace(_sourceOriginalPath) ? _sourceOriginalPath : _path;
        private bool IsUsingTaggedWorkCopy =>
            !string.IsNullOrEmpty(_taggedWorkCopyPath) &&
            !string.IsNullOrEmpty(_sourceOriginalPath) &&
            string.Equals(_path, _taggedWorkCopyPath, StringComparison.OrdinalIgnoreCase);
        internal PitStopSerialBoundsCheckResult LastSerialBoundsCheck => _savedSerialBounds;

        private async Task CaptureAsync(CancellationToken token)
        {
            _captureInProgress = true;
            try
            {
                if (!PitStopOfflineOcrService.IsInstalled)
                {
                    _view.ShowStatus("未安装离线 OCR 组件。");
                    return;
                }

                _view.Hide();
                await Task.Delay(80, token);
                using (Bitmap image = ScreenRegionCaptureForm.SelectRegion())
                {
                    _view.Show();
                    _view.EnsureTopMost();
                    if (image != null)
                        await ReviewOcrAsync(image, null, token);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (!token.IsCancellationRequested && !_disposed)
                {
                    _view.ShowStatus(error.Message);
                }
            }
            finally
            {
                _captureInProgress = false;
                // 无论正常完成、用户取消还是异常退出，都确保悬浮窗恢复显示，防止截屏被打断后彻底隐身。
                if (!_disposed && !_view.IsDisposed && !_view.Visible)
                {
                    _view.Show();
                    _view.EnsureTopMost();
                }
            }
        }

        private static PitStopSerialOptions Options => AppSettings.PitStopSerialOptions;
        private bool HasReviewedOcr => _ocrSerial != null || _ocrBody != null || _ocrInstructions != null;

        private async void Dispatch(PitStopHelperCommand command)
        {
            if (_disposed || _isPaused())
                return;

            // 同步轻量操作直接执行，不中断后台正在读取或核对的任务。
            if (command == PitStopHelperCommand.ToggleSerialPrefix)
            {
                if (!_captureInProgress && !_pasteInProgress)
                    ToggleSerialPrefix();
                return;
            }
            if (command == PitStopHelperCommand.ToggleSkipVerifySerialPrefix)
            {
                if (!_captureInProgress && !_pasteInProgress)
                    ToggleSkipVerifySerialPrefix();
                return;
            }
            if (command == PitStopHelperCommand.ConfirmJob)
            {
                if (!_captureInProgress && !_pasteInProgress)
                    ConfirmJob();
                return;
            }
            if (command == PitStopHelperCommand.QuickRelease)
            {
                if (!_captureInProgress && !_pasteInProgress)
                    QuickRelease();
                return;
            }
            if (command == PitStopHelperCommand.Settings)
            {
                if (!_captureInProgress && !_pasteInProgress)
                    EditOptions();
                return;
            }
            if (command == PitStopHelperCommand.SetTransferMove || command == PitStopHelperCommand.SetTransferCopy)
            {
                if (!_captureInProgress && !_pasteInProgress)
                    SetSendToMonitorMode(copyMode: command == PitStopHelperCommand.SetTransferCopy);
                return;
            }
            if (command == PitStopHelperCommand.ToggleAutoTagColor)
            {
                if (!_captureInProgress && !_pasteInProgress && !_firstCodeColorBusy)
                    ToggleAutoTagColor();
                return;
            }
            if (command == PitStopHelperCommand.ToggleAutoDuplicateCopies)
            {
                if (!_captureInProgress && !_pasteInProgress && !_sendToMonitorInProgress)
                    ToggleAutoDuplicateCopies();
                return;
            }
            if (command == PitStopHelperCommand.SetAutoDuplicatePatternContinuous ||
                command == PitStopHelperCommand.SetAutoDuplicatePatternAlternating)
            {
                if (!_captureInProgress && !_pasteInProgress && !_sendToMonitorInProgress)
                    SetAutoDuplicatePattern(alternatingCycle: command == PitStopHelperCommand.SetAutoDuplicatePatternAlternating);
                return;
            }
            if (command == PitStopHelperCommand.SelectExcelTable)
            {
                if (!_captureInProgress && !_pasteInProgress && !_sendToMonitorInProgress)
                    SelectExcelTable();
                return;
            }
            if (command == PitStopHelperCommand.ClearExcelTable)
            {
                if (!_captureInProgress && !_pasteInProgress && !_sendToMonitorInProgress)
                    ClearExcelTable();
                return;
            }
            if (command == PitStopHelperCommand.ResetExcelReadProgress)
            {
                if (!_captureInProgress && !_pasteInProgress && !_sendToMonitorInProgress)
                    ResetExcelReadProgress();
                return;
            }
            if (command == PitStopHelperCommand.SyncExcelReadProgress)
            {
                if (!_captureInProgress && !_pasteInProgress && !_sendToMonitorInProgress)
                    SyncExcelReadProgressNow();
                return;
            }

            // 截屏或填变量进行中屏蔽冲突操作，避免误点其他按钮强行掐断正在执行的操作。
            if (_captureInProgress || _pasteInProgress)
                return;

            var token = BeginWork();
            try
            {
                switch (command)
                {
                    case PitStopHelperCommand.ReadAcrobat:
                        await ReadActiveAsync(token);
                        break;
                    case PitStopHelperCommand.CaptureOcr:
                        await CaptureAsync(token);
                        break;
                    case PitStopHelperCommand.Open:
                        await PickFileAsync(token);
                        break;
                    case PitStopHelperCommand.PreviousPage:
                    case PitStopHelperCommand.NextPage:
                        if (_page != null)
                            await ReadPdfAsync(_path, _page.PageNumber +
                                (command == PitStopHelperCommand.PreviousPage ? -1 : 1), null, token);
                        break;
                    case PitStopHelperCommand.Regions:
                        await PickRegionsAsync(token);
                        break;
                    case PitStopHelperCommand.ConfirmJob:
                        ConfirmJob();
                        break;
                    case PitStopHelperCommand.Settings:
                        EditOptions();
                        break;
                    case PitStopHelperCommand.PasteFirst:
                        await PasteFirstAsync(token);
                        break;
                    case PitStopHelperCommand.ToggleSerialPrefix:
                        ToggleSerialPrefix();
                        break;
                    case PitStopHelperCommand.FinishedSize:
                        await ShowFinishedSizeAsync(token);
                        break;
                    case PitStopHelperCommand.SendToMonitor:
                        await SendToMonitorAsync(token);
                        break;
                    case PitStopHelperCommand.RecolorFirstCode:
                        await RecolorFirstCodeAsync(isAuto: false, reopenInAcrobatIfWasOpen: true, token);
                        break;
                    default:
                        await CopyAsync(command, token, requireFreshLink: false);
                        break;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) when (command == PitStopHelperCommand.Regions)
            {
                if (!token.IsCancellationRequested && !_disposed)
                {
                    LogHelper.Error("PitStop PO 框选失败。", ex);
                    _view.ShowStatus("无法框选 PO，可继续处理流水号。");
                }
            }
            catch (Exception ex) { ReportFailure(ex, token); }
        }

        private async void OpenDropped(string path) => await OpenDroppedAsync(path);

        internal async Task OpenDroppedAsync(string path)
        {
            if (PitStopExcelSerialLookupService.IsAnyExcelExtension(path))
            {
                LoadExcelWorkbook(path);
                return;
            }

            bool loaded = await OpenPathAsync(path, 1);
            if (loaded && !_disposed && !string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                // 若开启「自动标专色 (PitStop)」，先在备份区生成同名标色副本，原目录文件不动，再打开该标色副本。
                if (Options.AutoTagFirstCodeColor && CanRecolorCurrentFirstCode())
                {
                    var token = BeginWork();
                    try
                    {
                        await RecolorFirstCodeAsync(isAuto: true, reopenInAcrobatIfWasOpen: false, token);
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        return;
                    }
                }

                // 拖入文件读取（及自动标色）完成后，打开当前活动文件（开启标色时为备份区同名标色副本）。
                string pathToOpen = _path ?? path;
                if (!_disposed && !string.IsNullOrWhiteSpace(pathToOpen) && File.Exists(pathToOpen))
                {
                    _openDroppedFile(pathToOpen);
                    BeginWatchingExternalFileClose();
                }
            }
        }

        internal async Task<bool> OpenPathAsync(string path, int pageNumber, AcrobatActiveDocState link = null)
        {
            var token = BeginWork();
            try
            {
                await ReadPdfAsync(path, pageNumber, link, token);
                return true;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return false;
            }
            catch (Exception ex)
            {
                ReportFailure(ex, token);
                return false;
            }
        }

        private CancellationToken BeginWork()
        {
            _automaticFillWork?.Cancel();
            _work?.Cancel();
            _work?.Dispose();
            _work = new CancellationTokenSource();
            return _work.Token;
        }

        private void ViewVisibilityChanged(object sender, EventArgs args)
        {
            if (!_view.Visible)
            {
                _automaticFillWork?.Cancel();
                _confirmedPreflightDialog = IntPtr.Zero;
            }
            if (!_view.Visible && !_captureInProgress)
                _work?.Cancel();
            else if (_view.Visible)
                CheckLinkedDocumentStillOpen();
        }

        private void SavePosition(Point position)
        {
            AppSettings.UpdatePitStopSerialOptions(options =>
            {
                options.Left = position.X;
                options.Top = position.Y;
            });
        }

        private void SaveDockState(PitStopDockEdge edge, bool pinned)
        {
            AppSettings.UpdatePitStopSerialOptions(options =>
            {
                options.DockEdge = edge;
                options.DockPinned = pinned;
            });
        }

        private async Task PickFileAsync(CancellationToken token)
        {
            using (var dialog = new OpenFileDialog { Filter = "PDF 文件 (*.pdf)|*.pdf", CheckFileExists = true,
                Title = "请选择实际要核对的 PDF" })
            {
                if (dialog.ShowDialog(_view) == DialogResult.OK)
                    await ReadPdfAsync(dialog.FileName, 1, null, token);
                _view.EnsureTopMost();
            }
        }

        private async Task ReadPdfAsync(string path, int pageNumber, AcrobatActiveDocState link, CancellationToken token)
        {
            bool sameFile = string.Equals(_path, path, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrEmpty(_taggedWorkCopyPath) && string.Equals(_taggedWorkCopyPath, path, StringComparison.OrdinalIgnoreCase));
            bool samePage = sameFile && _page?.PageNumber == pageNumber;
            var oldVersion = _fileVersion;
            var existingSerialBounds = sameFile ? _detectedSerialBounds : null;
            bool checkSecondPageForCopies = sameFile && (_detectedPagePlan?.Copies ?? 1) > 1;
            _view.Display(Path.GetFileName(path), "正在读取指定页…", "", 0, 0, path: path);

            string newBackupPath = null;
            (PitStopPdfPageText Page, PdfFileStamp Version, PitStopSerialBoundsCheckResult SerialBounds) read;
            try
            {
                read = await Task.Run(async () =>
                {
                    var version = PitStopPdfFileIdentity.Read(path);
                    // 仅对首次读取的新稿件创建改前原稿备份，同文件重读时绝不覆盖原始备份。
                    if (!sameFile)
                        newBackupPath = _backupService.CreateBackup(path);

                    var page = PdfRegionTextExtractor.Read(path, pageNumber, token);
                    page = await PitStopPopplerTextReader.RecoverAsync(path, page, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();

                    PitStopSerialBoundsCheckResult serialBounds = null;
                    if (sameFile && oldVersion != version && existingSerialBounds.HasValue)
                    {
                        serialBounds = await PitStopSavedPdfVerifyService.VerifySerialBoundsAsync(
                            path, page.TotalPages, existingSerialBounds.Value.First, existingSerialBounds.Value.Last,
                            token, checkSecondPage: checkSecondPageForCopies)
                            .ConfigureAwait(false);
                    }

                    if (version != PitStopPdfFileIdentity.Read(path))
                        throw new IOException("PDF 在读取过程中已变更，请重读。");
                    return (Page: page, Version: version, SerialBounds: serialBounds);
                }, token);
                token.ThrowIfCancellationRequested();
                if (link != null && !_hasCustomLinkCloseCheck &&
                    (!SameLink(link, await _resolver.RequestAsync(token)) ||
                    read.Page.TotalPages != link.TotalPages))
                    throw new IOException("Acrobat 活动页、保存状态或磁盘页数已改变，请重读。");
            }
            catch
            {
                if (!string.IsNullOrEmpty(newBackupPath))
                    _backupService.DeleteBackup(newBackupPath);
                throw;
            }

            token.ThrowIfCancellationRequested();
            if (!sameFile)
            {
                CloseActiveFinishedSizeAlert();
                CloseActiveCrossCheckAlert();
                _crossCheckManuallyConfirmed = false;
                _sourceCrossCheckClean = false;
                _lastAlertedCrossCheckSignature = null;
                StopWorkCopyWatcher();
                CleanupOriginalBackup();
                CleanupTaggedWorkCopy();
                _sourceOriginalPath = path;
                _watchExternalFileClose = false;
                _observedExternalFileOpen = false;
                _externalFileUnlockedTicks = 0;
                _workCopySyncedAtLeastOnce = false;
                _firstCodeTagged = false;
                _firstCodeTaggedWithPrefix = null;
                _firstCodeTaggedText = null;
                _firstCodeTaggedFileVersion = null;
                _workCopyLastSyncedVersion = null;
                _originalBackupPath = newBackupPath;
                _customOutputPrefix = null;
                _jobPrefixOverride = null;
                _jobDefaultPrefix = Options.IncludeDetectedPrefix;
            }
            if (!samePage || oldVersion != read.Version)
                ResetConfirmations();
            _path = path;
            _page = read.Page;
            _fileVersion = read.Version;
            _sizeRefreshTask = Task.CompletedTask;
            if (!sameFile)
            {
                _detectedPagePlan = null;
                _detectedSerialBounds = null;
                _manualTargetPages = null;
                _pageCountCheckedAfterRead = false;
                _savedSerialBounds = null;
            }
            else if (oldVersion != read.Version)
            {
                _pageCountCheckedAfterRead = true;
                _savedSerialBounds = read.SerialBounds;
            }
            _savedPdfPages = _page.TotalPages;
            if (!samePage)
            {
                _targetSize = null;
                _manualSizeTarget = false;
            }
            _matchedExcelRow = null;
            bool shouldSyncExcelMarks = false;
            if (_excelWorkbook != null && _excelWorkbook.TryLookup(CurrentExcelLookupPath, out var excelRow))
            {
                _matchedExcelRow = excelRow;
                // 完成读取后登记该款（如 1/27）；读取同款计数不变；首次登记或存在待补写时同步回写 Excel
                bool newlyRegistered = _excelWorkbook.RegisterStyleRead(excelRow);
                shouldSyncExcelMarks = newlyRegistered || _excelWorkbook.HasPendingDiskSync;
            }
            else if (_excelWorkbook?.HasPendingDiskSync == true)
            {
                shouldSyncExcelMarks = true;
            }
            if (shouldSyncExcelMarks && _excelWorkbook != null)
            {
                var workbookToSync = _excelWorkbook;
                await Task.Run(() => PitStopExcelSerialLookupService.SyncReadMarksToFile(workbookToSync), token);
                token.ThrowIfCancellationRequested();
            }
            if (!_manualSizeTarget && _matchedExcelRow?.FinishedSize.HasValue == true)
            {
                _targetSize = _matchedExcelRow.FinishedSize.Value;
            }
            _targetSize ??= PitStopFinishedSizeService.FindExpectedSize(_page.Lines.Select(line => line.Text));
            _savedPageSize = _page.FinishedSize;
            _savedSizeVersion = read.Version;
            _pendingSizeVersion = null;
            _savedSizeReadFailed = false;
            if (!sameFile || oldVersion != read.Version)
                _lastAlertedFinishedSignature = null;
            _link = link;
            _trackedDocViewHandles = link != null
                ? _resolver.CaptureDocumentViewHandles(link.AcrobatPid, path)
                : Array.Empty<IntPtr>();
            _confirmedPreflightDialog = IntPtr.Zero;
            RefreshAnalysis();
            SyncExcelLookupView();
            _view.UpdateSendToMonitorState(Options.SendToMonitorCopy, _getMonitorDirectory());
            SyncAutoDuplicateView();
            SyncFirstCodeColorView();
            UpdateWatchTimerState();
        }

        private void SelectExcelTable()
        {
            string initialDir = Options.LastExcelLookupDirectory;
            if (string.IsNullOrWhiteSpace(initialDir) || !Directory.Exists(initialDir))
            {
                string currentDir = !string.IsNullOrWhiteSpace(CurrentExcelLookupPath)
                    ? Path.GetDirectoryName(CurrentExcelLookupPath)
                    : null;
                if (!string.IsNullOrWhiteSpace(currentDir) && Directory.Exists(currentDir))
                    initialDir = currentDir;
            }

            using (var dialog = new OpenFileDialog
            {
                Title = "选择 Excel 流水号对照表（含文件名列与计划跟踪号/流水号列）",
                Filter = "Excel 表格 (*.xlsx;*.xlsm)|*.xlsx;*.xlsm|所有文件 (*.*)|*.*",
                RestoreDirectory = true
            })
            {
                if (!string.IsNullOrWhiteSpace(initialDir) && Directory.Exists(initialDir))
                    dialog.InitialDirectory = initialDir;

                if (dialog.ShowDialog(_view) != DialogResult.OK)
                {
                    _view.EnsureTopMost();
                    return;
                }
                _view.EnsureTopMost();
                LoadExcelWorkbook(dialog.FileName);
            }
        }

        internal bool LoadExcelWorkbook(string filePath, bool preserveProgressIfSameFile = false)
        {
            var result = PitStopExcelSerialLookupService.LoadWorkbook(filePath, Options);
            if (!result.Success || result.Workbook == null)
            {
                _view.ShowStatus(result.ErrorMessage ?? "导入 Excel 表格失败。");
                return false;
            }

            var previous = _excelWorkbook;
            if (preserveProgressIfSameFile && previous != null &&
                string.Equals(previous.FilePath, result.Workbook.FilePath, StringComparison.OrdinalIgnoreCase))
            {
                result.Workbook.RestoreReadKeysFrom(previous);
            }

            _excelWorkbook = result.Workbook;
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                AppSettings.UpdatePitStopSerialOptions(o => o.LastExcelLookupDirectory = dir);
            }

            _matchedExcelRow = null;
            if (_page != null && !string.IsNullOrWhiteSpace(CurrentExcelLookupPath))
            {
                if (_excelWorkbook.TryLookup(CurrentExcelLookupPath, out var matchedRow))
                {
                    _matchedExcelRow = matchedRow;
                    bool newlyRegistered = _excelWorkbook.RegisterStyleRead(matchedRow);
                    if (newlyRegistered || _excelWorkbook.HasPendingDiskSync)
                        PitStopExcelSerialLookupService.SyncReadMarksToFile(_excelWorkbook);
                }
                if (!_manualSizeTarget)
                {
                    _targetSize = _matchedExcelRow?.FinishedSize
                        ?? PitStopFinishedSizeService.FindExpectedSize(_page.Lines.Select(line => line.Text));
                }
                _confirmedCounter = null;
                _isManuallyReleased = false;
                RefreshAnalysis();
                SyncExcelLookupView();
                SyncAutoDuplicateView();
                SyncFirstCodeColorView();
                return true;
            }

            SyncExcelLookupView();
            string restoreHint = _excelWorkbook.InitialRestoredReadCount > 0
                ? $"已从表格恢复进度 {_excelWorkbook.ProgressText}"
                : $"已读 {_excelWorkbook.ProgressText}";
            _view.ShowStatus($"已载入「{_excelWorkbook.FileName}」（共 {_excelWorkbook.TotalStyles} 款，{restoreHint}），请读取或拖入 PDF");
            return true;
        }

        internal void ClearExcelTable()
        {
            if (_excelWorkbook == null)
                return;

            string oldName = _excelWorkbook.FileName;
            _excelWorkbook = null;
            _matchedExcelRow = null;
            SyncExcelLookupView();

            if (_page != null)
            {
                if (!_manualSizeTarget)
                    _targetSize = PitStopFinishedSizeService.FindExpectedSize(_page.Lines.Select(line => line.Text));
                _confirmedCounter = null;
                _isManuallyReleased = false;
                RefreshAnalysis();
                SyncAutoDuplicateView();
                SyncFirstCodeColorView();
            }
            _view.ShowStatus($"已卸载「{oldName}」，恢复仅从 PDF 原文识别。");
        }

        internal void ResetExcelReadProgress()
        {
            if (_excelWorkbook == null)
                return;
            _excelWorkbook.ResetReadProgress();
            var sync = PitStopExcelSerialLookupService.SyncReadMarksToFile(_excelWorkbook);
            SyncExcelLookupView();
            _view.ShowStatus(sync.Success
                ? $"已重置「{_excelWorkbook.FileName}」已读款数（{_excelWorkbook.ProgressText}）并清空表格标记。"
                : $"已重置本次进度（{_excelWorkbook.ProgressText}），但{sync.ErrorMessage}");
        }

        internal void SyncExcelReadProgressNow()
        {
            if (_excelWorkbook == null)
                return;
            var sync = PitStopExcelSerialLookupService.SyncReadMarksToFile(_excelWorkbook);
            SyncExcelLookupView();
            _view.ShowStatus(sync.Success
                ? $"✓ 已将进度（{_excelWorkbook.ProgressText}）写入「{_excelWorkbook.FileName}」的「{_excelWorkbook.MatchedMarkColumn}」列。"
                : sync.ErrorMessage);
        }

        private void SyncExcelLookupView()
        {
            if (_disposed || _view.IsDisposed)
                return;
            if (_excelWorkbook == null)
            {
                _view.UpdateExcelLookupState(false, "", 0, 0, null);
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine($"对照表：{_excelWorkbook.FilePath}");
            sb.AppendLine($"工作表：{_excelWorkbook.SheetName} · 已读 {_excelWorkbook.ReadStyleCount}/{_excelWorkbook.TotalStyles} 款（同款重复读取不累加）");
            sb.Append($"匹配列：文件名「{_excelWorkbook.MatchedFileNameColumn}」 · 流水号「{_excelWorkbook.MatchedSerialColumn}」");
            if (!string.IsNullOrEmpty(_excelWorkbook.MatchedSpecColumn))
                sb.Append($" · 规格「{_excelWorkbook.MatchedSpecColumn}」");
            if (!string.IsNullOrEmpty(_excelWorkbook.MatchedQuantityColumn))
                sb.Append($" · 数量「{_excelWorkbook.MatchedQuantityColumn}」");
            if (_excelWorkbook.HasPendingDiskSync)
                sb.Append($"\n⚠ 待写入表格：{_excelWorkbook.LastDiskSyncError}");
            else if (!string.IsNullOrEmpty(_excelWorkbook.MatchedMarkColumn))
                sb.Append($"\n✓ 已自动同步至表格「{_excelWorkbook.MatchedMarkColumn}」列（重启重拖自动恢复进度）");
            else
                sb.Append("\n进度将在读取命中时自动写入表格「流水号进度」列（重启重拖自动恢复进度）");
            sb.Append("\n提示：直接拖入新 .xlsx 可切换表格；右键本条可手动写入、重置或卸载。");
            _view.UpdateExcelLookupState(true, _excelWorkbook.FileName, _excelWorkbook.ReadStyleCount, _excelWorkbook.TotalStyles, sb.ToString());
        }

        private PdfSplitService.PageCopyPattern CurrentAutoDuplicatePattern =>
            Options.AutoDuplicateAlternatingCycle
                ? PdfSplitService.PageCopyPattern.AlternatingCycle
                : PdfSplitService.PageCopyPattern.ContinuousRepeat;

        private void SyncAutoDuplicateView()
        {
            if (_disposed || _view.IsDisposed)
                return;
            _view.UpdateAutoDuplicateState(
                Options.AutoDuplicateMissingCopies,
                Options.AutoDuplicateAlternatingCycle);
        }

        private void ToggleAutoDuplicateCopies()
        {
            bool next = !Options.AutoDuplicateMissingCopies;
            AppSettings.UpdatePitStopSerialOptions(options => options.AutoDuplicateMissingCopies = next);
            SyncAutoDuplicateView();
            string patternText = Options.AutoDuplicateAlternatingCycle ? "123123 整套循环" : "1122 同号连出";
            _view.ShowStatus(next
                ? $"已开启自动补份（{patternText}）：保存并送监控若仅缺份数将免弹窗直接补齐"
                : "已关闭自动补份：缺份时将恢复弹窗确认");
        }

        private void SetAutoDuplicatePattern(bool alternatingCycle)
        {
            AppSettings.UpdatePitStopSerialOptions(options => options.AutoDuplicateAlternatingCycle = alternatingCycle);
            SyncAutoDuplicateView();
            string patternText = alternatingCycle ? "123123 整套循环" : "1122 同号连出";
            _view.ShowStatus($"自动补份页序已切换为：{patternText}");
        }

        private void ToggleAutoTagColor()
        {
            bool next = !Options.AutoTagFirstCodeColor;
            AppSettings.UpdatePitStopSerialOptions(options => options.AutoTagFirstCodeColor = next);
            SyncFirstCodeColorView();
            _view.ShowStatus(next
                ? "已开启：读取或拖入 PDF 后自动将正文首码标为专色 PitStop"
                : "已关闭自动标色，需要时可点右侧「标色」手动执行");
        }

        private string PureFirstCodeForColoring =>
            _confirmedCounter?.FirstCode ?? _serial?.CopyableFirstCode;

        private bool HasUnresolvedBodySerialMismatch =>
            _confirmedCounter == null && _bodySerialCheck?.HasMismatch == true;

        private string CurrentSerialWarning
        {
            get
            {
                string bodyWarning = HasUnresolvedBodySerialMismatch ? _bodySerialCheck.BuildWarningMessage() : null;
                string serialWarning = _serial?.Warning;
                if (!string.IsNullOrWhiteSpace(bodyWarning) && !string.IsNullOrWhiteSpace(serialWarning))
                    return $"{bodyWarning}；{serialWarning}";
                return !string.IsNullOrWhiteSpace(bodyWarning) ? bodyWarning : serialWarning;
            }
        }

        /// <summary>
        /// 当前存在待放行拦截原因或 PO 冲突提示时返回该高优告警文案，避免被自动标色成功提示顶掉。
        /// </summary>
        private string CurrentPriorityWarning
        {
            get
            {
                string serialWarning = CurrentSerialWarning;
                if (OutputCounter == null && !string.IsNullOrWhiteSpace(serialWarning))
                    return serialWarning;
                string crossCheckMismatch = SummarizeCrossChecks(_po).PriorityMismatchMessage;
                if (!string.IsNullOrEmpty(crossCheckMismatch))
                    return crossCheckMismatch;
                return null;
            }
        }

        private bool CanRecolorCurrentFirstCode() =>
            !_disposed && _page != null && !string.IsNullOrWhiteSpace(_path) &&
            !string.IsNullOrWhiteSpace(PureFirstCodeForColoring) &&
            !HasUnresolvedBodySerialMismatch;

        private void SyncFirstCodeColorView()
        {
            bool canTag = CanRecolorCurrentFirstCode();
            string summary = HasUnresolvedBodySerialMismatch
                ? "流水号存在歧义（正文实印与说明首码不一致），请先点右上角「确认放行」后再标色"
                : (_firstCodeTagged && !string.IsNullOrWhiteSpace(_firstCodeTaggedText)
                    ? $"已标色：正文「{_firstCodeTaggedText}」→ 专色 PitStop (C0 M88 Y0 K0)（点击可按当前前缀开关重新标色）"
                    : null);
            _view.UpdateFirstCodeColorState(Options.AutoTagFirstCodeColor, _firstCodeTagged, _firstCodeColorBusy, canTag, summary);
        }

        /// <summary>
        /// 将当前已读 PDF 成品正文区的首个码改色为固定专色 PitStop（备用显示色 C0 M88 Y0 K0），
        /// 输出到备份目录中的同名工作副本打开，彻底保护原目录原始文件不被提前改写；
        /// 若操作员在 Acrobat 中执行保存动作，助手会立刻将最新工作副本覆盖替换回原目录。
        /// </summary>
        internal async Task<bool> RecolorFirstCodeAsync(bool isAuto, bool reopenInAcrobatIfWasOpen, CancellationToken token = default)
        {
            if (_disposed || _firstCodeColorBusy)
                return false;

            string pureCode = PureFirstCodeForColoring;
            if (_page == null || string.IsNullOrWhiteSpace(_path) || string.IsNullOrWhiteSpace(pureCode))
            {
                if (!isAuto)
                    _view.ShowStatus("请先读取包含首码的 PDF 页面。");
                return false;
            }

            string currentPath = _path;
            string sourceOriginal = string.IsNullOrWhiteSpace(_sourceOriginalPath) ? currentPath : _sourceOriginalPath;
            int targetPageNumber = _page.PageNumber;
            if (!File.Exists(currentPath))
            {
                _view.ShowStatus("当前 PDF 文件已不存在，请重新读取。");
                return false;
            }

            string activePrefix = EffectiveOutputPrefix;
            bool includePrefix = !string.IsNullOrEmpty(activePrefix);
            bool alreadyOnWorkCopy = IsUsingTaggedWorkCopy;

            // 自动模式下若当前工作副本已按相同前缀状态标过色，直接跳过避免重复关闭重开 Acrobat
            if (isAuto && alreadyOnWorkCopy && _firstCodeTagged &&
                _firstCodeTaggedWithPrefix == includePrefix &&
                _firstCodeTaggedFileVersion.HasValue &&
                _firstCodeTaggedFileVersion.Value == _fileVersion)
            {
                return true;
            }

            _firstCodeColorBusy = true;
            _linkWatchTimer.Stop();
            StopWorkCopyWatcher();
            SyncFirstCodeColorView();

            bool wasOpenInAcrobat = false;
            bool closedAcrobat = false;
            string closedPath = currentPath;
            try
            {
                // 优化切换顺序：
                // - 首次从原目录切到备份工作副本（!alreadyOnWorkCopy）时，先在后台用共享只读流 + 增量更新生成好工作副本，
                //   确认成功后再瞬间关闭原标签页并 COM 秒开新副本；若原稿已转曲或标色未命中，完全不打扰/不重开 Acrobat。
                // - 已在工作副本上点「重标」（alreadyOnWorkCopy）时，需要先关闭工作副本释放写锁，再原地重标并重开。
                if (reopenInAcrobatIfWasOpen && alreadyOnWorkCopy)
                {
                    if (string.IsNullOrWhiteSpace(CurrentPriorityWarning))
                        _view.ShowStatus("正在重标专色 PitStop…");
                    var saveResult = await Task.Run(() => _saveInAcrobat(currentPath), token);
                    token.ThrowIfCancellationRequested();
                    wasOpenInAcrobat = saveResult.DocumentWasOpen;
                    if (!saveResult.Success)
                    {
                        _view.ShowStatus(saveResult.Message ?? "无法保存 Acrobat 文档，已取消首码标色。");
                        return false;
                    }

                    if (wasOpenInAcrobat)
                    {
                        var closeResult = await _closeInAcrobat(currentPath, token);
                        token.ThrowIfCancellationRequested();
                        if (!closeResult.Success)
                        {
                            _view.ShowStatus(closeResult.Message ?? "无法关闭 Acrobat 标签页，已取消首码标色。");
                            return false;
                        }
                        closedAcrobat = true;
                    }
                }

                // 2. 确保备份目录里有未标色的原始稿件备份，并确定本次要生成的同名标色工作副本路径
                var diskBefore = await Task.Run(() => PitStopPdfFileIdentity.Read(currentPath), token);
                token.ThrowIfCancellationRequested();

                string inputPathForRecolor = null;
                string workCopyPath = alreadyOnWorkCopy ? _taggedWorkCopyPath : null;
                await Task.Run(() =>
                {
                    if (string.IsNullOrEmpty(_originalBackupPath) || !File.Exists(_originalBackupPath))
                        _originalBackupPath = _backupService.CreateBackup(sourceOriginal);

                    if (string.IsNullOrEmpty(workCopyPath))
                        workCopyPath = _backupService.CreateTaggedWorkingCopyPath(sourceOriginal);

                    // 若在工作副本上切换前缀「重标」且操作员尚未在 Acrobat 中手工改存，优先基于纯净原稿备份重标，彻底清除上次残留
                    bool userHasManualEditOnWorkCopy =
                        alreadyOnWorkCopy &&
                        _firstCodeTaggedFileVersion.HasValue &&
                        diskBefore != _firstCodeTaggedFileVersion.Value;

                    inputPathForRecolor = userHasManualEditOnWorkCopy
                        ? workCopyPath
                        : (!string.IsNullOrEmpty(_originalBackupPath) && File.Exists(_originalBackupPath)
                            ? _originalBackupPath
                            : sourceOriginal);
                }, token);
                token.ThrowIfCancellationRequested();

                // 3. 将专色 PitStop 标色结果以增量模式快速写入备份目录的工作副本（原目录文件丝毫不动！）
                var body = _body;
                var instructions = _instructions;
                string fallbackCanvasCode = !string.IsNullOrWhiteSpace(_canvasPlaceholderCode)
                    ? _canvasPlaceholderCode
                    : (_confirmedCounter != null && _bodySerialCheck?.HasMismatch == true
                        ? _bodySerialCheck.BodyCode
                        : null);
                var result = await Task.Run(() => PitStopFirstCodeColorService.RecolorFirstCode(
                    inputPathForRecolor, targetPageNumber, pureCode, activePrefix, body, instructions,
                    InstructionAnchors, token, outputPath: workCopyPath, fallbackCanvasCode: fallbackCanvasCode), token);
                token.ThrowIfCancellationRequested();

                if (result.Status == PitStopFirstCodeColorStatus.Success)
                {
                    // 首次切工作副本且原文件正在 Acrobat 中打开：此时新副本已生成就绪，瞬间关旧开新
                    if (reopenInAcrobatIfWasOpen && !alreadyOnWorkCopy)
                    {
                        var saveResult = await Task.Run(() => _saveInAcrobat(currentPath), token);
                        token.ThrowIfCancellationRequested();
                        wasOpenInAcrobat = saveResult.DocumentWasOpen;
                        if (saveResult.Success && wasOpenInAcrobat)
                        {
                            var closeResult = await _closeInAcrobat(currentPath, token);
                            token.ThrowIfCancellationRequested();
                            if (closeResult.Success)
                                closedAcrobat = true;
                        }
                    }

                    _sourceOriginalPath = sourceOriginal;
                    _taggedWorkCopyPath = workCopyPath;
                    _path = workCopyPath;

                    var diskAfter = await Task.Run(() => PitStopPdfFileIdentity.Read(workCopyPath), token);
                    _fileVersion = diskAfter;
                    _savedSizeVersion = diskAfter;
                    _pendingSizeVersion = null;
                    _firstCodeTagged = true;
                    _firstCodeTaggedWithPrefix = result.IncludedPrefix;
                    _firstCodeTaggedText = result.MatchedText;
                    _firstCodeTaggedFileVersion = diskAfter;
                    _workCopyLastSyncedVersion = diskAfter;

                    // 4. 启动保存监听器：一旦操作员在 Acrobat 中执行保存动作，立刻将最新文件覆盖替换回原目录
                    StartWorkCopyWatcher(workCopyPath);

                    // 5. 若刚才关闭了 Acrobat 原文件/旧副本标签页，自动通过 COM 极速打开新的标色工作副本
                    if (closedAcrobat && !_disposed && File.Exists(workCopyPath))
                    {
                        _link = null;
                        _trackedDocViewHandles = Array.Empty<IntPtr>();
                        _openDroppedFile(workCopyPath);
                        BeginWatchingExternalFileClose();
                        closedAcrobat = false;
                    }
                }
                else
                {
                    if (!alreadyOnWorkCopy && !string.IsNullOrEmpty(workCopyPath))
                        _backupService.DeleteTaggedWorkingCopy(workCopyPath);
                    if (closedAcrobat && !_disposed && File.Exists(closedPath))
                    {
                        _link = null;
                        _trackedDocViewHandles = Array.Empty<IntPtr>();
                        _openDroppedFile(closedPath);
                        BeginWatchingExternalFileClose();
                        closedAcrobat = false;
                    }
                    if (alreadyOnWorkCopy && File.Exists(_taggedWorkCopyPath))
                        StartWorkCopyWatcher(_taggedWorkCopyPath);
                }

                // 若当前存在待放行拦截原因或 PO 冲突，保留该高优告警在状态栏完整可见，不被标色成功提示顶掉
                string priorityWarning = CurrentPriorityWarning;
                if (!string.IsNullOrWhiteSpace(priorityWarning) &&
                    (result.Status == PitStopFirstCodeColorStatus.Success || isAuto))
                {
                    _view.ShowStatus(priorityWarning);
                }
                else
                {
                    _view.ShowStatus(result.Message ?? (result.Status == PitStopFirstCodeColorStatus.Success
                        ? "✓ 已在备份区标专色 PitStop（原目录文件未动）"
                        : "未完成首码标色。"));
                }
                return result.Status == PitStopFirstCodeColorStatus.Success;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                if (closedAcrobat && !_disposed && File.Exists(closedPath))
                    _openDroppedFile(closedPath);
                return false;
            }
            catch (Exception ex)
            {
                LogHelper.Error("PitStop 首码标色流程异常。", ex);
                if (closedAcrobat && !_disposed && File.Exists(closedPath))
                    _openDroppedFile(closedPath);
                _view.ShowStatus($"首码标色失败：{ex.Message}");
                return false;
            }
            finally
            {
                _firstCodeColorBusy = false;
                if (!_disposed)
                {
                    SyncFirstCodeColorView();
                    UpdateWatchTimerState();
                }
            }
        }

        private void StartWorkCopyWatcher(string workCopyPath)
        {
            StopWorkCopyWatcher();
            if (_disposed || string.IsNullOrWhiteSpace(workCopyPath))
                return;

            string dir = Path.GetDirectoryName(workCopyPath);
            string file = Path.GetFileName(workCopyPath);
            if (string.IsNullOrWhiteSpace(dir) || string.IsNullOrWhiteSpace(file) || !Directory.Exists(dir))
                return;

            try
            {
                var watcher = new FileSystemWatcher(dir, file)
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName | NotifyFilters.CreationTime,
                    IncludeSubdirectories = false,
                    EnableRaisingEvents = true
                };
                FileSystemEventHandler onChanged = (_, _) => ScheduleWorkCopySaveSync();
                RenamedEventHandler onRenamed = (_, _) => ScheduleWorkCopySaveSync();
                watcher.Changed += onChanged;
                watcher.Created += onChanged;
                watcher.Renamed += onRenamed;
                _workCopyWatcher = watcher;
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"PitStop 工作副本保存监听启动失败（将由轮询兜底）：{ex.Message}");
            }
        }

        private void StopWorkCopyWatcher()
        {
            var watcher = _workCopyWatcher;
            _workCopyWatcher = null;
            if (watcher == null)
                return;
            try
            {
                watcher.EnableRaisingEvents = false;
                watcher.Dispose();
            }
            catch { }
        }

        private void ScheduleWorkCopySaveSync()
        {
            if (_disposed || _sendToMonitorInProgress || _restoreBackupInProgress || _firstCodeColorBusy || !IsUsingTaggedWorkCopy)
                return;

            try
            {
                if (_view != null && !_view.IsDisposed && _view.IsHandleCreated)
                {
                    _view.BeginInvoke(new Action(() => _ = TrySyncWorkingCopySaveToOriginalAsync(skipDebounce: false)));
                }
            }
            catch { }
        }

        /// <summary>
        /// 检测到操作员在 Acrobat 中对备份区标色工作副本执行了保存动作（Ctrl+S 或点击保存），
        /// 立即将最新保存的文件覆盖替换回原始目录。
        /// </summary>
        internal async Task<bool> TrySyncWorkingCopySaveToOriginalAsync(bool skipDebounce = false)
        {
            // 复制模式下坚持「原路径完全不改动」，即使在标色工作副本里手动按 Ctrl+S 也不回写覆盖原目录
            if (_disposed || _sendToMonitorInProgress || _restoreBackupInProgress || _firstCodeColorBusy || _syncingWorkCopyToSource || !IsUsingTaggedWorkCopy || Options.SendToMonitorCopy)
                return false;

            string workPath = _taggedWorkCopyPath;
            string sourcePath = _sourceOriginalPath;
            if (string.IsNullOrWhiteSpace(workPath) || string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(workPath))
                return false;

            PdfFileStamp current;
            try
            {
                current = await Task.Run(() => PitStopPdfFileIdentity.Read(workPath));
            }
            catch
            {
                return false;
            }

            if (_workCopyLastSyncedVersion.HasValue && current == _workCopyLastSyncedVersion.Value)
                return false;

            _syncingWorkCopyToSource = true;
            try
            {
                // 等待极短防抖窗口，确保 Acrobat 完整写完 PDF 再同步回原目录
                if (!skipDebounce)
                    await Task.Delay(120);

                if (_disposed || _sendToMonitorInProgress || _firstCodeColorBusy ||
                    !string.Equals(_taggedWorkCopyPath, workPath, StringComparison.OrdinalIgnoreCase) ||
                    !File.Exists(workPath))
                    return false;

                var syncResult = await Task.Run(() =>
                {
                    var stable = PitStopPdfFileIdentity.Read(workPath);
                    bool ok = PitStopBackupService.TryCopyFileOverwriteWithRetry(workPath, sourcePath, out string err);
                    return (Ok: ok, Error: err, Version: stable);
                });

                if (_disposed || _sendToMonitorInProgress)
                    return false;

                if (syncResult.Ok)
                {
                    _workCopyLastSyncedVersion = syncResult.Version;
                    _workCopySyncedAtLeastOnce = true;
                    _view.ShowStatus("✓ 检测到保存，已将最新文件覆盖替换回原目录");
                    return true;
                }

                LogHelper.Warn($"PitStop 工作副本同步回原目录失败（{sourcePath}）：{syncResult.Error}");
                _view.ShowStatus($"检测到保存，但同步回原目录失败：{syncResult.Error}");
                return false;
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"PitStop 工作副本同步回原目录异常：{ex.Message}");
                return false;
            }
            finally
            {
                _syncingWorkCopyToSource = false;
            }
        }

        private void CleanupTaggedWorkCopy()
        {
            string workCopy = _taggedWorkCopyPath;
            _taggedWorkCopyPath = null;
            _workCopyLastSyncedVersion = null;
            if (!string.IsNullOrEmpty(workCopy))
                _backupService.DeleteTaggedWorkingCopy(workCopy);
        }

        private void SetSendToMonitorMode(bool copyMode)
        {
            AppSettings.UpdatePitStopSerialOptions(options => options.SendToMonitorCopy = copyMode);
            _view.UpdateSendToMonitorState(copyMode, _getMonitorDirectory());
            _view.ShowStatus(copyMode ? "已切换为：保存关闭后复制到监控路径" : "已切换为：保存关闭后移动到监控路径");
        }

        /// <summary>
        /// 一键执行：Acrobat 保存已读 PDF -> 三项静默联核（异常拦截防送错稿）-> 关闭 Acrobat 标签页 -> 移动或复制到监控路径。
        /// </summary>
        internal async Task<bool> SendToMonitorAsync(CancellationToken token = default)
        {
            bool copyMode = Options.SendToMonitorCopy;
            string verb = copyMode ? "复制" : "移动";
            if (_disposed || _page == null || string.IsNullOrWhiteSpace(_path))
            {
                string msg = $"当前未关联任何已读 PDF，未执行{verb}。请先读取或拖入 PDF 后再点「保存并{verb}至监控」。";
                _view.ShowStatus("请先读取或拖入一个 PDF 文件。");
                NotifyTransferAlert($"文件未{verb}", msg);
                return false;
            }

            string currentPath = _path;
            string fileName = Path.GetFileName(currentPath);
            if (!File.Exists(currentPath))
            {
                _view.ShowStatus("当前已读 PDF 已不存在，请重新读取。");
                NotifyTransferAlert($"文件未{verb}",
                    $"当前已读 PDF 已不存在或已被移走，未执行{verb}：\n{currentPath}\n\n请重新读取文件后再操作。");
                return false;
            }

            string monitorDir = ResolveMonitorDirectory();
            if (string.IsNullOrWhiteSpace(monitorDir))
            {
                _view.ShowStatus("未选择监控路径，已取消送出。");
                LogHelper.Warn($"[PitStop 送入监控] 未选择监控路径，已取消{verb}：{currentPath}");
                return false;
            }

            if (NeedsCrossCheckAttention(out var rawCrossForSend))
            {
                CloseActiveCrossCheckAlert();
                _lastAlertedCrossCheckSignature = null;
                bool showed = TryNotifyCrossCheckPending(triggeredBySendToMonitor: true);
                if (!showed && rawCrossForSend.EffectiveStatus == PitStopPoStatus.Mismatch)
                {
                    NotifyTransferAlert($"文件未{verb}（{rawCrossForSend.BadgeText ?? "固定信息冲突"}）",
                        $"固定信息存在冲突，已拦截送入监控目录！\n\n文件：{fileName}\n详情：{rawCrossForSend.StatusMessage}\n\n请核对无误后再重新送出。");
                }
                _view.ShowStatus("固定信息尚未核对或存在冲突，已拦截送入监控！请先确认。");
                LogHelper.Warn($"[PitStop 送入监控] 固定信息「{rawCrossForSend.BadgeText ?? rawCrossForSend.StatusMessage}」未确认，已拦截{verb}：{currentPath}");
                return false;
            }

            bool usingWorkCopy = IsUsingTaggedWorkCopy;
            string sourceOriginalToDelete = !copyMode && usingWorkCopy ? _sourceOriginalPath : null;
            LogHelper.Info($"[PitStop 送入监控] 开始{verb}：{currentPath} -> {monitorDir}（工作副本={usingWorkCopy}，原稿={sourceOriginalToDelete ?? "无"}）");

            _sendToMonitorInProgress = true;
            _linkWatchTimer.Stop();
            StopWorkCopyWatcher();
            _view.UpdateSendToMonitorState(copyMode, monitorDir, busy: true);
            string copyStagingPath = null;
            try
            {
                string verifyTargetPath = currentPath;
                long expectedPagesHint = TargetPageCount ?? 0;
                if (copyMode)
                {
                    // 1A. 复制模式：直接通过 PDSaveFull|PDSaveCopy 将 Acrobat 编辑结果无损导出到本机 SSD 暂存文件，
                    //     原路径（如局域网共享目录）完全不改动，同时避免多次跨局域网读写造成十几秒延迟。
                    copyStagingPath = CreateLocalStagingPdfPath();
                    _view.ShowStatus(expectedPagesHint >= 500
                        ? $"正在从 Acrobat 导出大文档副本（约 {expectedPagesHint} 页，请稍候）…"
                        : "正在从 Acrobat 导出编辑副本…");
                    var exportResult = await Task.Run(() => _saveCopyInAcrobat(currentPath, copyStagingPath), token);
                    token.ThrowIfCancellationRequested();
                    if (!exportResult.Success)
                    {
                        string reason = exportResult.Message ?? "导出 Acrobat 文档副本失败。";
                        _view.ShowStatus(reason);
                        NotifyTransferAlert($"文件未{verb}（保存失败）",
                            $"Acrobat 自动导出副本未成功，文件尚未{verb}到监控目录！\n\n文件：{fileName}\n原因：{reason}\n\n请先在 Acrobat 中按 Ctrl+S 手动保存，再重新点击「保存并{verb}至监控」。");
                        UpdateWatchTimerState();
                        return false;
                    }

                    if (!File.Exists(copyStagingPath))
                    {
                        await Task.Run(() => File.Copy(currentPath, copyStagingPath, overwrite: true), token);
                    }
                    verifyTargetPath = copyStagingPath;
                }
                else
                {
                    // 1B. 移动模式：通过 Acrobat COM 保存当前已读文档
                    _view.ShowStatus(expectedPagesHint >= 500
                        ? $"正在保存 Acrobat 大文档（约 {expectedPagesHint} 页，请耐心等待）…"
                        : "正在保存 Acrobat 文档…");
                    var saveResult = await Task.Run(() => _saveInAcrobat(currentPath), token);
                    token.ThrowIfCancellationRequested();
                    if (!saveResult.Success)
                    {
                        string reason = saveResult.Message ?? "保存 Acrobat 文档失败。";
                        _view.ShowStatus(reason);
                        NotifyTransferAlert($"文件未{verb}（保存失败）",
                            $"Acrobat 自动保存未成功，文件尚未{verb}到监控目录！\n\n文件：{fileName}\n原因：{reason}\n\n请先在 Acrobat 中按 Ctrl+S 手动保存，再重新点击「保存并{verb}至监控」。");
                        UpdateWatchTimerState();
                        return false;
                    }
                }

                // 2. 落盘/导出后立即强制做一次单次打开三项联核（尺寸/页数/首尾码），异常则拦住不送入监控路径
                // 先等待后台轮询中的旧复核任务收尾，避免 RecheckSavedSizeAsync(force: true) 复用保存前的旧任务结果。
                _view.ShowStatus("正在核对已保存 PDF（尺寸/页数/首尾码）…");
                await _sizeRefreshTask;
                token.ThrowIfCancellationRequested();
                _pageCountCheckedAfterRead = true;
                // 用户显式点击送出时先关闭可能残留的旧弹窗并重置去重签名，确保最新核对不通过时必定弹出明显提醒
                CloseActiveFinishedSizeAlert();
                _lastAlertedFinishedSignature = null;
                _pendingAutoDuplicateOnSend = false;
                await RecheckSavedSizeAsync(force: true, overridePath: verifyTargetPath);
                token.ThrowIfCancellationRequested();

                // 2.5 已开启「一式多份缺份自动补份」且仅缺份数（尺寸与首尾码均正常）时，免弹窗直接在本机补齐并送入监控
                if (_pendingAutoDuplicateOnSend)
                {
                    _pendingAutoDuplicateOnSend = false;
                    var pattern = CurrentAutoDuplicatePattern;
                    var postAction = copyMode
                        ? PitStopDuplicatePostAction.CopyToMonitor
                        : PitStopDuplicatePostAction.MoveToMonitor;
                    string patternText = pattern == PdfSplitService.PageCopyPattern.ContinuousRepeat
                        ? "1122 同号连出"
                        : "123123 整套循环";
                    int targetCopies = Math.Max(2, _detectedPagePlan?.Copies ?? 2);
                    _view.ShowStatus($"检测到缺一式{targetCopies}份，正按「{patternText}」自动补齐并{verb}至监控…");
                    LogHelper.Info($"[PitStop 送入监控] 已开启自动补份，免弹窗按「{patternText}」补齐一式{targetCopies}份并{verb}：{currentPath}");

                    var dupResult = await DuplicateSavedPdfToCopiesAsync(
                        currentPath,
                        pattern,
                        postAction,
                        preResolvedMonitorDir: monitorDir,
                        preExportedSourcePath: copyMode ? copyStagingPath : null,
                        alreadySavedInAcrobat: true);
                    token.ThrowIfCancellationRequested();
                    if (!dupResult.Success)
                    {
                        string reason = dupResult.Message ?? $"自动补齐一式{targetCopies}份并{verb}失败。";
                        _view.ShowStatus(reason);
                        if (!_finishedSizeAlertOpen)
                        {
                            NotifyTransferAlert($"文件未{verb}（自动补份失败）",
                                $"未能自动补齐一式{targetCopies}份并{verb}到监控目录！\n\n文件：{fileName}\n原因：{reason}\n\n请核对文件后重试。");
                        }
                        UpdateWatchTimerState();
                        return false;
                    }
                    return true;
                }

                if (_view.LastFinishedSizeMatches == false)
                {
                    string label = string.IsNullOrWhiteSpace(_view.LastFinishedSizeLabel) ? "核对异常" : _view.LastFinishedSizeLabel;
                    _view.ShowStatus($"核对发现「{label}」，已拦截送入监控！请先确认。");
                    LogHelper.Warn($"[PitStop 送入监控] 三项核对发现「{label}」，已拦截{verb}：{currentPath}");
                    if (!_finishedSizeAlertOpen && _showFinishedSizeAlert == null)
                    {
                        NotifyTransferAlert($"文件未{verb}（{label}）",
                            $"三项核对发现「{label}」，已拦截送入监控目录！\n\n文件：{fileName}\n详情：{_view.LastFinishedSizeDescription}\n\n请核对无误后再重新送出。");
                    }
                    UpdateWatchTimerState();
                    return false;
                }

                // 3. 核对通过，关闭 Acrobat 中对应的标签页
                //    复制模式下已将完整编辑副本无损导出到本机暂存文件，直接丢弃未保存改动关闭标签页（不覆盖原路径且不等 SMB 锁释放）；
                //    移动模式下按常规已保存校验关闭并等待文件锁释放。
                _view.ShowStatus("核对通过，正在关闭 Acrobat 标签页…");
                var closeResult = copyMode
                    ? await _closeDiscardNoWaitInAcrobat(currentPath, token)
                    : await _closeInAcrobat(currentPath, token);
                token.ThrowIfCancellationRequested();
                if (!closeResult.Success)
                {
                    string reason = closeResult.Message ?? "未能关闭 Acrobat 标签页。";
                    _view.ShowStatus(reason);
                    NotifyTransferAlert($"文件未{verb}（关闭标签页失败）",
                        $"未能关闭 Acrobat 中的标签页或文件仍被占用，文件尚未{verb}到监控目录！\n\n文件：{fileName}\n原因：{reason}\n\n请手动关闭该 PDF 标签页后重试。");
                    UpdateWatchTimerState();
                    return false;
                }

                // 4. 原子送入监控路径（复制模式直接把本机暂存文件原子移入监控目录，保留原路径文件原封不动）
                _view.ShowStatus($"正在{verb}到监控路径…");
                var transferResult = await Task.Run(
                    () => copyMode
                        ? PitStopAcrobatMonitorTransferService.TransferToMonitorDirectory(
                            copyStagingPath, monitorDir, copyMode: false, targetFileNameOverride: fileName)
                        : PitStopAcrobatMonitorTransferService.TransferToMonitorDirectory(
                            currentPath, monitorDir, copyMode: false),
                    token);
                token.ThrowIfCancellationRequested();
                if (!transferResult.Success)
                {
                    string reason = transferResult.Message ?? $"{verb}到监控路径失败。";
                    _view.ShowStatus(reason);
                    NotifyTransferAlert($"文件未{verb}（送入监控失败）",
                        $"文件未能{verb}到监控目录！\n\n文件：{fileName}\n监控目录：{monitorDir}\n原因：{reason}\n\n请检查监控目录权限或文件占用后重试。");
                    UpdateWatchTimerState();
                    return false;
                }

                // 5. 送出成功：移动模式下同时删除原始目录中的原始文件，并清理备份目录的原始备份与标色工作副本
                string sourceDeleteError = null;
                if (!string.IsNullOrEmpty(sourceOriginalToDelete) && File.Exists(sourceOriginalToDelete))
                {
                    bool sameAsTarget = !string.IsNullOrWhiteSpace(transferResult.TargetPath) &&
                        string.Equals(Path.GetFullPath(sourceOriginalToDelete),
                            Path.GetFullPath(transferResult.TargetPath), StringComparison.OrdinalIgnoreCase);
                    if (!sameAsTarget)
                    {
                        sourceDeleteError = TryDeleteFileWithRetry(sourceOriginalToDelete);
                        if (!string.IsNullOrEmpty(sourceDeleteError))
                        {
                            LogHelper.Warn($"PitStop 送入监控后清理原目录原始文件失败（{sourceOriginalToDelete}）：{sourceDeleteError}");
                        }
                    }
                }

                string doneMsg = transferResult.AlreadyInTargetDir
                    ? $"✓ 已保存关闭（文件已在监控目录）：{Path.GetFileName(currentPath)}"
                    : !string.IsNullOrEmpty(sourceDeleteError)
                        ? $"⚠ 已送入监控，但原目录旧文件未删：{Path.GetFileName(transferResult.TargetPath)}"
                        : copyMode
                            ? $"✓ 已导出关闭并复制至监控（原文件未改动）：{Path.GetFileName(transferResult.TargetPath)}"
                            : $"✓ 已保存关闭并{verb}至监控：{Path.GetFileName(transferResult.TargetPath)}";

                ClearDocument();
                _view.Display(null, doneMsg, transferResult.TargetPath ?? "", 0, 0);
                _view.UpdateSendToMonitorState(copyMode, monitorDir, busy: false);

                if (!string.IsNullOrEmpty(sourceDeleteError))
                {
                    NotifyTransferAlert("已送入监控，但原目录旧文件未移走",
                        $"成品已成功送入监控目录：\n{transferResult.TargetPath}\n\n但原目录旧文件正被占用，未能自动移除：\n{sourceOriginalToDelete}\n原因：{sourceDeleteError}\n\n请勿重复送入，稍后手动删除原目录旧文件即可。");
                }
                else if (!copyMode && !string.IsNullOrEmpty(transferResult.SourceDeleteWarning) && !usingWorkCopy)
                {
                    NotifyTransferAlert("已送入监控，但原文件未移走",
                        $"成品已成功送入监控目录：\n{transferResult.TargetPath}\n\n但原路径旧文件未能自动删除：\n{currentPath}\n原因：{transferResult.SourceDeleteWarning}\n\n请勿重复送入，稍后手动清理原文件即可。");
                }

                return true;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                LogHelper.Warn($"[PitStop 送入监控] 操作被取消，文件未{verb}：{currentPath}");
                UpdateWatchTimerState();
                return false;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"PitStop 保存关闭并送入监控路径失败（{currentPath}）。", ex);
                _view.ShowStatus($"送入监控失败：{ex.Message}");
                NotifyTransferAlert($"文件未{verb}（发生异常）",
                    $"送入监控过程发生异常，文件可能尚未{verb}！\n\n文件：{fileName}\n原因：{ex.Message}\n\n请核对原目录与监控目录文件状态。");
                UpdateWatchTimerState();
                return false;
            }
            finally
            {
                TryDeleteQuietlyLocal(copyStagingPath);
                _pendingAutoDuplicateOnSend = false;
                _sendToMonitorInProgress = false;
                if (!_disposed && !_view.IsDisposed)
                {
                    if (IsUsingTaggedWorkCopy && File.Exists(_taggedWorkCopyPath))
                        StartWorkCopyWatcher(_taggedWorkCopyPath);
                    _view.UpdateSendToMonitorState(Options.SendToMonitorCopy, _getMonitorDirectory(), busy: false);
                }
            }
        }

        private static string CreateLocalStagingPdfPath()
        {
            string stageDir = Path.Combine(Path.GetTempPath(), "PrepressToolbox_Stage");
            Directory.CreateDirectory(stageDir);
            return Path.Combine(stageDir, $".pitstop_stage_{Guid.NewGuid():N}.pdf");
        }

        private static void TryDeleteQuietlyLocal(string path)
        {
            if (string.IsNullOrEmpty(path))
                return;
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch { }
        }

        private void NotifyTransferAlert(string title, string message)
        {
            LogHelper.Warn($"[PitStop 送入监控提醒] {title} | {message.Replace("\r", " ").Replace("\n", " ")}");
            if (TransferAlertHandler != null)
            {
                TransferAlertHandler(title, message);
                return;
            }
            if (_disposed || _view == null || _view.IsDisposed || !_view.Visible || !_view.IsHandleCreated)
                return;

            MessageBox.Show(_view, message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _view.EnsureTopMost();
        }

        private static string TryDeleteFileWithRetry(string path, int maxAttempts = 3, int delayMs = 200)
        {
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    if (!File.Exists(path))
                        return null;
                    File.Delete(path);
                    return null;
                }
                catch (Exception ex) when (attempt < maxAttempts &&
                    (ex is IOException || ex is UnauthorizedAccessException))
                {
                    Thread.Sleep(delayMs);
                }
                catch (Exception ex)
                {
                    return ex.Message;
                }
            }
            return null;
        }

        private string ResolveMonitorDirectory(IWin32Window owner = null)
        {
            string dir = _getMonitorDirectory()?.Trim();
            if (!string.IsNullOrWhiteSpace(dir))
                return dir;

            // 若主软件首页尚未配置过监控路径，现场弹出目录选择并同步保存到 AppSettings.LastInputDir
            using (var dialog = new VistaFolderBrowserDialog
            {
                Description = "请选择监控路径（用于接收处理完成的 PDF）",
                UseDescriptionForTitle = true
            })
            {
                string preferredDirPath = !string.IsNullOrWhiteSpace(_sourceOriginalPath) ? _sourceOriginalPath : _path;
                if (!string.IsNullOrWhiteSpace(preferredDirPath))
                {
                    dialog.SelectedPath = Path.GetDirectoryName(preferredDirPath);
                }
                if (dialog.ShowDialog(owner ?? _view) != DialogResult.OK || string.IsNullOrWhiteSpace(dialog.SelectedPath))
                {
                    _view.EnsureTopMost();
                    return null;
                }

                AppSettings.LastInputDir = dialog.SelectedPath;
                AppSettings.Save();
                _view.EnsureTopMost();
                return dialog.SelectedPath;
            }
        }

        private void RefreshAnalysis()
        {
            var options = Options;
            string pageText = _ocrSerial ?? string.Join("\n", _page.Lines.Select(line => line.Text));
            int? quantityHint = _matchedExcelRow?.Quantity;
            if (!quantityHint.HasValue && !string.IsNullOrWhiteSpace(_path))
            {
                var quantity = BatchQuantityExtractionService.ExtractSingleQuantity(Path.GetFileName(_path),
                    BatchQuantityExtractionService.ParseUnits("张,个,PCS"));
                if (quantity.Status == QuantityExtractionStatus.UniqueMatch && int.TryParse(quantity.Quantity, out int expected))
                    quantityHint = expected;
            }
            _lastOrderQuantity = quantityHint;
            int safeWidth = options.TailWidth >= 3 && options.TailWidth <= 6 ? options.TailWidth : 4;
            bool usedExcelSerial = false;
            if (_matchedExcelRow != null)
            {
                // 已命中 Excel 行：一律优先以 Excel 的「计划跟踪号」为准（空或非号段时明确提示不编流水号）
                if (!string.IsNullOrWhiteSpace(_matchedExcelRow.SerialRangeText))
                {
                    _serial = PitStopSerialParserService.ParseSerial(_matchedExcelRow.SerialRangeText, safeWidth,
                        options.SmartDiff, quantityHint, singleCodeReviewed: false);
                    if (_serial.Selected != null || !string.IsNullOrWhiteSpace(_serial.FirstCode))
                    {
                        usedExcelSerial = true;
                    }
                    else
                    {
                        _serial.Warning = $"Excel 第 {_matchedExcelRow.RowNumber} 行无流水号范围：{_matchedExcelRow.SerialRangeText}";
                    }
                }
                else
                {
                    string serialCol = string.IsNullOrWhiteSpace(_excelWorkbook?.MatchedSerialColumn)
                        ? "计划跟踪号"
                        : _excelWorkbook.MatchedSerialColumn;
                    _serial = new PitStopSerialExtractResult
                    {
                        CopiesPerNumber = 1,
                        Candidates = Array.Empty<PitStopSerialCounter>(),
                        Suggestions = Array.Empty<PitStopSerialCounter>(),
                        Warning = $"Excel 第 {_matchedExcelRow.RowNumber} 行「{serialCol}」为空（无需编流水号）"
                    };
                }
            }
            else
            {
                _serial = PitStopSerialParserService.ParseSerial(pageText, safeWidth,
                    options.SmartDiff, quantityHint, singleCodeReviewed: _ocrSerial != null);
            }
            _bodySerialCheck = _ocrSerial == null && _matchedExcelRow == null
                ? PitStopSerialParserService.AnalyzeBodyFirstCode(_page.Lines, _serial, _body, _instructions, InstructionAnchors)
                : null;
            // Excel 对照表 / 人工放行 / OCR 模式下，若模板 PDF 正文里仍是旧批号占位码（如 GEG21012BI8676V1 vs 新码 GEG21012CI2636V1），
            // 自动定位高置信同结构旧占位码，供自动标专色、识别正文前缀与字号使用。
            _canvasPlaceholderCode = null;
            if ((_matchedExcelRow != null || _confirmedCounter != null || _ocrSerial != null) &&
                _serial != null && !string.IsNullOrWhiteSpace(_serial.CopyableFirstCode))
            {
                string foundPlaceholder = PitStopSerialParserService.FindCanvasPlaceholderCode(
                    _page.Lines, _serial, _body, _instructions, InstructionAnchors);
                if (!string.IsNullOrWhiteSpace(foundPlaceholder) &&
                    !string.Equals(foundPlaceholder, _serial.CopyableFirstCode, StringComparison.OrdinalIgnoreCase))
                {
                    _canvasPlaceholderCode = foundPlaceholder;
                }
            }
            string productBodyPrefix = PitStopSerialParserService.FindProductSerialPrefix(_page.Lines,
                    _serial.CopyableFirstCode, _body, _instructions, InstructionAnchors,
                    allowWithoutSplit: _matchedExcelRow != null)
                ?? (!string.IsNullOrEmpty(_canvasPlaceholderCode)
                    ? PitStopSerialParserService.FindProductSerialPrefix(_page.Lines,
                        _canvasPlaceholderCode, _body, _instructions, InstructionAnchors,
                        allowWithoutSplit: true)
                    : null)
                ?? (_bodySerialCheck?.HasMismatch == true
                    ? PitStopSerialParserService.FindProductSerialPrefix(_page.Lines,
                        _bodySerialCheck.BodyCode, _body, _instructions, InstructionAnchors)
                    : null)
                ?? (_confirmedCounter != null
                    ? PitStopSerialParserService.FindProductSerialPrefix(_page.Lines,
                        _confirmedCounter.FirstCode, _body, _instructions, InstructionAnchors)
                    : null);
            if (!_page.IsPopplerFallback && !string.IsNullOrEmpty(productBodyPrefix))
                _serial.DetectedPrefix = productBodyPrefix;

            _po = PitStopSerialParserService.AnalyzePo(_page.Lines, _body, _instructions, InstructionAnchors,
                _ocrBody, _ocrInstructions);
            var rawCrossSummary = SummarizeCrossChecks(_po, confirmedManually: false);
            if (rawCrossSummary.HasAny && rawCrossSummary.EffectiveStatus == PitStopPoStatus.Consistent)
            {
                _sourceCrossCheckClean = true;
                CloseActiveCrossCheckAlert();
            }
            var crossSummary = SummarizeCrossChecks(_po, _crossCheckManuallyConfirmed);
            bool hasPo = crossSummary.HasAny;
            string poMessage = crossSummary.StatusMessage;
            string poDetails = crossSummary.DetailsText;
            var counter = OutputCounter;
            var releaseBases = BuildQuickReleaseOptions(safeWidth, out _);
            bool canQuickRelease = counter == null && !string.IsNullOrWhiteSpace(options.Variable) &&
                releaseBases.Count > 0;
            bool isManuallyReleased = _isManuallyReleased && _confirmedCounter != null && counter != null;
            string effectiveFirstCode = _confirmedCounter != null && counter != null
                ? counter.FirstCode
                : AddOutputPrefix(_serial.FirstCode);
            string effectiveLastCode = _confirmedCounter != null && counter != null
                ? counter.LastCode
                : AddOutputPrefix(_serial.LastCode);
            // 生成并保存后，原来的更改说明可能已被裁掉。保留此稿已识别的目标页数与预期首尾码。
            // 若原稿成品正文明确印有前缀（如 S/N:），即使“带前缀输出”开关关闭，成品核对仍需校验该前缀未被误删。
            if (counter != null)
            {
                string activePrefix = EffectiveOutputPrefix;
                _detectedPagePlan = (counter.Count, Math.Max(1, _serial.CopiesPerNumber));
                if (options.SkipVerifySerialPrefix)
                {
                    _detectedSerialBounds = (
                        StripVerifyPrefix(effectiveFirstCode ?? counter.FirstCode, activePrefix, productBodyPrefix),
                        StripVerifyPrefix(effectiveLastCode ?? counter.LastCode, activePrefix, productBodyPrefix));
                }
                else
                {
                    _detectedSerialBounds = (
                        EnsureVerifyPrefix(effectiveFirstCode ?? counter.FirstCode, activePrefix, productBodyPrefix),
                        EnsureVerifyPrefix(effectiveLastCode ?? counter.LastCode, activePrefix, productBodyPrefix));
                }
            }
            string activeSerialWarning = CurrentSerialWarning;
            string statusMessage = counter == null && !string.IsNullOrWhiteSpace(activeSerialWarning)
                ? activeSerialWarning
                : (usedExcelSerial && !hasPo && _matchedExcelRow != null && _excelWorkbook != null
                    ? $"Excel 第 {_matchedExcelRow.RowNumber} 行已匹配（{_excelWorkbook.ProgressText}）" +
                      (_matchedExcelRow.FinishedSize.HasValue ? $" · 尺寸 {PitStopFinishedSizeService.Format(_matchedExcelRow.FinishedSize.Value)}" : "") +
                      (_excelWorkbook.HasPendingDiskSync ? " · 表被占用待补写" : "")
                    : poMessage);
            string widthLabel = counter != null && counter.IsUnpadded ? "不补零" : $"{counter?.Width} 位";
            string preview = counter == null ? (activeSerialWarning ?? "") :
                $"{counter.Count} 号 × {_serial.CopiesPerNumber} 份 · {widthLabel} · Offset {counter.GetOffset(_startPage):+0;-0;0}\n" +
                counter.BuildTemplate(options.Variable, _startPage, AllowPageCountToken);
            string excelHeaderNote = null;
            if (_matchedExcelRow != null && _excelWorkbook != null)
            {
                excelHeaderNote = $"Excel：{_excelWorkbook.FileName} 第 {_matchedExcelRow.RowNumber} 行（已读 {_excelWorkbook.ProgressText}）\n" +
                    $"{_excelWorkbook.MatchedSerialColumn}：{(string.IsNullOrWhiteSpace(_matchedExcelRow.SerialRangeText) ? "（空）" : _matchedExcelRow.SerialRangeText)}";
                if (!string.IsNullOrWhiteSpace(_matchedExcelRow.SpecText))
                    excelHeaderNote += $"\n规格：{_matchedExcelRow.SpecText}";
            }
            else if (_excelWorkbook != null)
            {
                excelHeaderNote = $"Excel「{_excelWorkbook.FileName}」未找到此文件名，已回退 PDF 原文识别。";
            }
            string detailPreview = string.IsNullOrEmpty(poDetails) ? preview : poDetails + "\n" + preview;
            if (!string.IsNullOrEmpty(excelHeaderNote))
                detailPreview = excelHeaderNote + (string.IsNullOrEmpty(detailPreview) ? "" : "\n" + detailPreview);
            string fileName = Path.GetFileName(_path);
            string source = (_link == null ? "磁盘指定" : "Acrobat 联动") +
                $" · 第 {_page.PageNumber}/{_page.TotalPages} 页 · {fileName}";
            if (usedExcelSerial && _excelWorkbook != null)
                source += $" · Excel({_excelWorkbook.ProgressText})";
            if (HasReviewedOcr)
                source += " · 含人工确认的 OCR";
            if (_page.IsPopplerFallback)
                source += " · Poppler 回退，请复核画面";

            var productStyle = PitStopSerialParserService.FindProductSerialStyle(
                _page.Lines, _serial, _body, _instructions, InstructionAnchors,
                fallbackCanvasCode: _canvasPlaceholderCode,
                allowWithoutSplit: _matchedExcelRow != null);
            _productStyle = productStyle;

            _view.Display(new PitStopFloatingDisplayModel
            {
                SourceLabel = source,
                FileName = fileName,
                FullPath = _path,
                StatusMessage = statusMessage,
                DetailPreview = detailPreview,
                PageNumber = _page.PageNumber,
                TotalPages = _page.TotalPages,
                PoStatus = crossSummary.EffectiveStatus,
                PoBadgeText = crossSummary.BadgeText,
                HidePoBadge = !hasPo,
                HasDocument = true,
                CanCopyFirst = _serial.CopyableFirstCode != null,
                CanCopyTemplate = counter != null && !string.IsNullOrWhiteSpace(options.Variable),
                CanCopyPo = _po.InstructionValues.Count == 1,
                CanQuickRelease = canQuickRelease,
                IsManuallyReleased = isManuallyReleased,
                DetectedPrefix = DisplayPrefixText,
                ActiveOutputPrefix = EffectiveOutputPrefix,
                ShowPrefixToggle = HasPrefixOption && (_serial.CopyableFirstCode != null || counter != null || canQuickRelease),
                SerialPrefixEnabled = SerialPrefixEnabled,
                SkipVerifySerialPrefix = Options.SkipVerifySerialPrefix,
                IsCustomPrefix = !string.IsNullOrEmpty(_customOutputPrefix),
                FirstCode = effectiveFirstCode,
                LastCode = effectiveLastCode,
                Counter = counter,
                CopiesPerNumber = _serial.CopiesPerNumber,
                StartPage = _startPage,
                ProductStyle = productStyle
            });
            SyncFirstCodeColorView();
            UpdateFinishedSizeStatus();
            TryNotifyCrossCheckPending(triggeredBySendToMonitor: false);
        }

        private async Task ShowFinishedSizeAsync(CancellationToken token)
        {
            var page = _page;
            if (page == null)
                return;

            await _sizeRefreshTask;
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(_page, page))
                return;
            await RecheckSavedSizeAsync(force: true);
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(_page, page))
                return;

            string details = GetSavedPageCountDetails(out _) + "\n" + GetFinishedSizeDetails(out _, out _);
            using var form = new PitStopFinishedSizeForm(details, _targetSize, _manualTargetPages);
            if (form.ShowDialog(_view) == DialogResult.OK && ReferenceEquals(_page, page))
            {
                if (_targetSize != form.Target)
                {
                    _targetSize = form.Target;
                    _manualSizeTarget = _targetSize.HasValue;
                }
                _manualTargetPages = form.TargetPages;
                UpdateFinishedSizeStatus();
                UpdateWatchTimerState();
            }
            _view.EnsureTopMost();
        }

        private bool HasExpectedSerialBounds =>
            _detectedSerialBounds.HasValue &&
            (!string.IsNullOrWhiteSpace(_detectedSerialBounds.Value.First) ||
             !string.IsNullOrWhiteSpace(_detectedSerialBounds.Value.Last));

        internal Task RecheckSavedSizeAsync(bool force = false, string overridePath = null)
        {
            if (_disposed || _page == null || (!_targetSize.HasValue && !HasPageCountWatchTarget && !HasExpectedSerialBounds && !force) ||
                !_sizeRefreshTask.IsCompleted)
                return _sizeRefreshTask;
            string inspectPath = string.IsNullOrWhiteSpace(overridePath) ? _path : overridePath;
            _sizeRefreshTask = ReadSavedSizeAsync(_page, inspectPath, force, isStagingOverride: !string.IsNullOrWhiteSpace(overridePath));
            return _sizeRefreshTask;
        }

        private async Task ReadSavedSizeAsync(PitStopPdfPageText page, string path, bool force, bool isStagingOverride = false)
        {
            var previous = _savedSizeVersion;
            var pending = _pendingSizeVersion;
            var expectedBounds = _detectedSerialBounds;
            bool checkSecondPageForCopies = (_detectedPagePlan?.Copies ?? 1) > 1;
            bool checkedAfterRead = _pageCountCheckedAfterRead;
            try
            {
                var result = await Task.Run(async () =>
                {
                    var version = PitStopPdfFileIdentity.Read(path);
                    if (!force && version == previous)
                        return (Version: version, Pages: (int?)null, Size: default(PitStopFinishedPageSize),
                            SerialBounds: (PitStopSerialBoundsCheckResult)null, Pending: false);
                    // Acrobat 可能先替换文件再写完。等同一版本连续出现，再一起读取总页数、目标页框与首尾码。
                    if (!force && version != pending)
                        return (Version: version, Pages: (int?)null, Size: default(PitStopFinishedPageSize),
                            SerialBounds: (PitStopSerialBoundsCheckResult)null, Pending: true);

                    bool shouldVerifySerial = (checkedAfterRead || isStagingOverride || version != previous) && expectedBounds.HasValue;
                    var inspected = await PitStopSavedPdfVerifyService.InspectSavedDocumentAsync(
                        path,
                        page.PageNumber,
                        shouldVerifySerial,
                        expectedBounds?.First,
                        expectedBounds?.Last,
                        checkSecondPage: checkSecondPageForCopies)
                        .ConfigureAwait(false);

                    return PitStopPdfFileIdentity.Read(path) == version
                        ? (Version: version, Pages: (int?)inspected.TotalPages, Size: inspected.PageSize,
                            SerialBounds: inspected.SerialBounds, Pending: false)
                        : (Version: version, Pages: (int?)null, Size: default(PitStopFinishedPageSize),
                            SerialBounds: (PitStopSerialBoundsCheckResult)null, Pending: true);
                });
                if (_disposed || !ReferenceEquals(_page, page))
                    return;
                if (!result.Pages.HasValue && !result.Pending && !_pendingSizeVersion.HasValue && !_savedSizeReadFailed)
                    return;

                _savedSizeReadFailed = false;
                _pendingSizeVersion = result.Pending ? result.Version : (PdfFileStamp?)null;
                if (result.Pages.HasValue)
                {
                    _savedPdfPages = result.Pages.Value;
                    _savedPageSize = result.Size;
                    _savedSerialBounds = result.SerialBounds;
                    if (!isStagingOverride)
                    {
                        _pageCountCheckedAfterRead |= result.Version != _savedSizeVersion;
                        _savedSizeVersion = result.Version;
                    }
                    else
                    {
                        _pageCountCheckedAfterRead = true;
                    }
                }
                UpdateFinishedSizeStatus();
            }
            catch (Exception error)
            {
                if (_disposed || !ReferenceEquals(_page, page) || _savedSizeReadFailed)
                    return;
                _savedSizeReadFailed = true;
                LogHelper.Debug("PitStop 无法复核已保存 PDF：" + error.Message);
                UpdateFinishedSizeStatus();
            }
        }

        private void UpdateFinishedSizeStatus()
        {
            string pageDetails = GetSavedPageCountDetails(out bool? pagesMatch, out var pageDiagnosis);
            string sizeDetails = GetFinishedSizeDetails(out string sizeBadge, out bool? sizeMatch);
            string serialDetails = GetSavedSerialBoundsDetails(out string serialBadge, out bool? serialMatch);

            bool pageMismatch = pagesMatch == false;
            bool sizeMismatch = sizeMatch == false;
            bool serialMismatch = serialMatch == false;

            string label = sizeBadge;
            bool? matches = sizeMatch;

            var mismatchKinds = new List<string>();
            if (sizeMismatch) mismatchKinds.Add("尺寸");
            if (pageMismatch) mismatchKinds.Add("页数");
            if (serialMismatch) mismatchKinds.Add("首尾码");

            if (mismatchKinds.Count > 0)
            {
                label = mismatchKinds.Count == 1
                    ? (serialMismatch ? (serialBadge ?? "首尾码不符") : mismatchKinds[0] + "不符")
                    : string.Join("、", mismatchKinds) + "不符";
                matches = false;
            }
            else
            {
                bool allActivePassed =
                    (!_targetSize.HasValue || sizeMatch == true) &&
                    (!TargetPageCount.HasValue || pagesMatch == true) &&
                    (!HasExpectedSerialBounds || serialMatch == true);
                bool anyPassed = sizeMatch == true || pagesMatch == true || serialMatch == true;

                if (allActivePassed && anyPassed)
                {
                    int passedKinds = (sizeMatch == true ? 1 : 0) + (pagesMatch == true ? 1 : 0) + (serialMatch == true ? 1 : 0);
                    label = passedKinds == 1 && sizeMatch == true
                        ? sizeBadge
                        : (passedKinds == 1 && pagesMatch == true ? "页数一致" : "核对通过");
                    matches = true;
                }
                else if (TargetPageCount.HasValue && pagesMatch == null && sizeMatch != false && serialMatch != false)
                {
                    label = sizeMatch == true || !_targetSize.HasValue ? "页数待核" : sizeBadge;
                    matches = null;
                }
            }

            string fullDetails = pageDetails + "\n" + sizeDetails + "\n" + serialDetails;
            _view.ShowFinishedSize(label, fullDetails, matches);

            if (matches == true)
            {
                _lastAlertedFinishedSignature = null;
                // 尺寸、页数、首尾码全部核对通过（且为已保存版本）时，即时清理改前原稿备份，不占空间。
                // 若正在执行一键补份或备份还原流程，先由流程结束时统一收尾，避免中途提前关闭弹窗。
                if (_pageCountCheckedAfterRead && !_savedSizeReadFailed && !_pendingSizeVersion.HasValue)
                {
                    if (!_restoreBackupInProgress)
                        CloseActiveFinishedSizeAlert();
                    CleanupOriginalBackup();
                }
                return;
            }
            if (matches != false)
                return;

            // 送入监控且开启了「缺份自动补份」时，仅当 100% 确认为单纯缺少一式多份且尺寸、首尾码均无异常，
            // 跳过拦截弹窗，交由 SendToMonitorAsync 直接自动复制补齐并送出。
            if (ShouldAutoDuplicateOnSendToMonitor(
                _sendToMonitorInProgress,
                Options.AutoDuplicateMissingCopies,
                sizeMatch,
                pagesMatch,
                pageDiagnosis,
                serialMatch))
            {
                _pendingAutoDuplicateOnSend = true;
                return;
            }

            TryNotifyFinishedSizeMismatch(label, fullDetails,
                sizeBadge, sizeDetails, sizeMatch,
                pageDetails, pagesMatch, pageDiagnosis,
                serialBadge, serialDetails, serialMatch);
        }

        internal static bool ShouldAutoDuplicateOnSendToMonitor(
            bool sendToMonitorInProgress,
            bool autoDuplicateEnabled,
            bool? sizeMatch,
            bool? pagesMatch,
            PitStopPageCountDiagnosis pageDiagnosis,
            bool? serialMatch) =>
            sendToMonitorInProgress &&
            autoDuplicateEnabled &&
            pagesMatch == false &&
            pageDiagnosis.CanAutoDuplicate &&
            sizeMatch != false &&
            serialMatch != false;

        private string GetSavedSerialBoundsDetails(out string badge, out bool? matches)
        {
            badge = "首尾待核";
            matches = null;
            if (!HasExpectedSerialBounds)
            {
                badge = "未设首尾码";
                return "首尾码  未识别到明确首尾流水号";
            }

            string expectedFirst = _detectedSerialBounds.Value.First ?? "—";
            string expectedLast = _detectedSerialBounds.Value.Last ?? "—";
            if (_savedSizeReadFailed || _pendingSizeVersion.HasValue)
                return $"首尾码  预期 {expectedFirst} / {expectedLast} · 待读取保存版本";
            if (!_pageCountCheckedAfterRead || _savedSerialBounds == null)
                return $"首尾码  预期 {expectedFirst} / {expectedLast} · 生成并保存后复核";

            badge = _savedSerialBounds.Badge ?? (_savedSerialBounds.Matches == true ? "首尾一致" : "首尾不符");
            matches = _savedSerialBounds.Matches;
            return "首尾码  " + (_savedSerialBounds.Detail ?? "");
        }

        private void TryNotifyFinishedSizeMismatch(string label, string details,
            string sizeBadge, string sizeDetails, bool? sizeMatch,
            string pageDetails, bool? pagesMatch, PitStopPageCountDiagnosis pageDiagnosis,
            string serialBadge, string serialDetails, bool? serialMatch)
        {
            if (_disposed || _page == null || _finishedSizeAlertOpen || _captureInProgress || _pasteInProgress || _isPaused())
                return;

            string signature = $"{_path}|{_savedSizeVersion}|{label}|{details}";
            if (string.Equals(_lastAlertedFinishedSignature, signature, StringComparison.Ordinal))
                return;

            var page = _page;
            string currentPath = _path;
            _lastAlertedFinishedSignature = signature;
            string fileName = string.IsNullOrWhiteSpace(currentPath) ? "" : Path.GetFileName(currentPath);
            string title = $"PitStop 核对异常 - {label}";
            string banner = pagesMatch == false && !string.IsNullOrWhiteSpace(pageDiagnosis.BannerOverride) && sizeMatch != false
                ? pageDiagnosis.BannerOverride
                : $"检测到已保存 PDF {label}，请核对后再继续！";

            if (_showFinishedSizeAlert != null)
            {
                _finishedSizeAlertOpen = true;
                try
                {
                    var response = _showFinishedSizeAlert(title, banner, details, _targetSize, _manualTargetPages);
                    ApplyAlertTargetUpdate(page, response.Applied, response.Target, response.TargetPages);
                }
                finally
                {
                    _finishedSizeAlertOpen = false;
                }
                return;
            }

            // 仅在悬浮窗可见时弹出真实提醒窗，避免隐藏助手后在后台突然打扰用户。
            if (!_view.Visible || !_view.IsHandleCreated)
                return;

            string pageBadge = pagesMatch == true ? "页数一致"
                : pagesMatch == false ? (pageDiagnosis.Badge ?? "页数不符")
                : "页数待核";

            var defaultDupPostAction = _sendToMonitorInProgress
                ? (Options.SendToMonitorCopy ? PitStopDuplicatePostAction.CopyToMonitor : PitStopDuplicatePostAction.MoveToMonitor)
                : PitStopDuplicatePostAction.KeepLocal;

            var context = new PitStopVerificationAlertContext
            {
                Title = title,
                Banner = banner,
                FileName = fileName,
                ModifiedPdfPath = currentPath,
                BackupPdfPath = _originalBackupPath,
                CombinedSummary = details,
                ExpectedSize = _targetSize,
                ManualTargetPages = _manualTargetPages,
                CanAutoDuplicateCopies = pagesMatch == false && pageDiagnosis.CanAutoDuplicate,
                AutoDuplicateSourcePages = pageDiagnosis.SourcePages,
                AutoDuplicateCopies = pageDiagnosis.TargetCopies,
                AutoDuplicateFirstCodeSample = _detectedSerialBounds?.First,
                AutoDuplicateLastCodeSample = _detectedSerialBounds?.Last,
                DefaultAutoDuplicatePostAction = defaultDupPostAction,
                DuplicateToCopiesAsync = pagesMatch == false && pageDiagnosis.CanAutoDuplicate
                    ? (Func<PdfSplitService.PageCopyPattern, PitStopDuplicatePostAction, Task<(bool Success, string Message)>>)((pattern, postAction) =>
                        DuplicateSavedPdfToCopiesAsync(currentPath, pattern, postAction))
                    : null,
                CheckItems = new[]
                {
                    new PitStopCheckItemResult { Name = "成品尺寸", Badge = sizeBadge, Detail = sizeDetails, Matches = sizeMatch },
                    new PitStopCheckItemResult { Name = "文档页数", Badge = pageBadge, Detail = pageDetails, Matches = pagesMatch },
                    new PitStopCheckItemResult { Name = "首尾流水号", Badge = serialBadge, Detail = serialDetails, Matches = serialMatch }
                },
                RestoreBackup = () => RestoreFromOriginalBackup(currentPath),
                RestoreBackupAsync = () => RestoreFromOriginalBackupAsync(currentPath),
                OpenModified = () =>
                {
                    bool ok = PitStopBackupService.OpenWithDefaultApp(currentPath, out string err);
                    return (ok, err);
                },
                OpenBoth = () =>
                {
                    bool ok1 = PitStopBackupService.OpenWithDefaultApp(_originalBackupPath, out string err1);
                    bool ok2 = PitStopBackupService.OpenWithDefaultApp(currentPath, out string err2);
                    return (ok1 && ok2, err1 ?? err2);
                },
                ExportDisputeLog = note => ExportVerificationDisputeLog(
                    note, title, banner, details, sizeMatch, pagesMatch, serialMatch),
                OpenLogFolder = logPath =>
                {
                    bool ok = PitStopBackupService.OpenFolderAndSelectFile(logPath, out string err);
                    return (ok, err);
                }
            };

            // 使用非阻塞置顶提醒窗（方案 A），既能醒目预警又不会冻结悬浮窗操作，切换稿件时自动关闭。
            var alertForm = new PitStopFinishedSizeForm(context);
            _activeFinishedSizeAlert = alertForm;
            _finishedSizeAlertOpen = true;
            alertForm.FormClosed += (_, _) =>
            {
                if (ReferenceEquals(_activeFinishedSizeAlert, alertForm))
                    _activeFinishedSizeAlert = null;
                _finishedSizeAlertOpen = false;
                bool applied = alertForm.DialogResult == DialogResult.OK;
                bool handledByAction = alertForm.RestoredFromBackup || alertForm.DuplicatedToCopies;
                SizeF? updatedTarget = alertForm.Target;
                int? updatedPages = alertForm.TargetPages;
                alertForm.Dispose();
                if (!handledByAction)
                    ApplyAlertTargetUpdate(page, applied, updatedTarget, updatedPages);
                if (!_disposed && _view.Visible && !_view.IsDisposed)
                    _view.EnsureTopMost();
            };
            alertForm.Show(_view);
        }

        /// <summary>
        /// 号段已齐但仅生成每号 1 页（未按一式 N 份）时，复用 PdfSplitService.CopyPagesWithPattern
        /// 先自动保存并安全关闭 Acrobat 标签页、补齐份数落盘并复核，按用户选择保留原地或移动/复制到监控目录，随后清空助手。
        /// </summary>
        internal async Task<(bool Success, string Message)> DuplicateSavedPdfToCopiesAsync(
            string targetPath,
            PdfSplitService.PageCopyPattern pattern,
            PitStopDuplicatePostAction postAction = PitStopDuplicatePostAction.KeepLocal,
            string preResolvedMonitorDir = null,
            string preExportedSourcePath = null,
            bool alreadySavedInAcrobat = false)
        {
            if (_disposed || string.IsNullOrWhiteSpace(targetPath) || !File.Exists(targetPath))
                return (false, "目标 PDF 不存在，无法补成一式多份。");
            if (_restoreBackupInProgress)
                return (false, "正在处理文件，请稍候…");
            if (!_detectedPagePlan.HasValue || _detectedPagePlan.Value.Copies <= 1)
                return (false, "当前稿件非一式多份，无需补份。");

            long codes = _detectedPagePlan.Value.Codes;
            int copies = _detectedPagePlan.Value.Copies;
            long expectedTotal = codes * copies;
            if (codes <= 0 || codes > int.MaxValue)
                return (false, "号段页数无效，无法自动补份。");

            bool wantsTransfer = postAction == PitStopDuplicatePostAction.MoveToMonitor ||
                postAction == PitStopDuplicatePostAction.CopyToMonitor;
            bool copyToMonitor = postAction == PitStopDuplicatePostAction.CopyToMonitor;
            string transferVerb = copyToMonitor ? "复制" : "移动";
            string monitorDir = null;
            if (wantsTransfer)
            {
                monitorDir = !string.IsNullOrWhiteSpace(preResolvedMonitorDir)
                    ? preResolvedMonitorDir
                    : ResolveMonitorDirectory(_activeFinishedSizeAlert);
                if (string.IsNullOrWhiteSpace(monitorDir))
                    return (false, $"未选择监控路径，已取消补齐并{transferVerb}。");
            }

            bool usingWorkCopy = IsUsingTaggedWorkCopy;
            string sourceOriginalToDelete = !copyToMonitor && usingWorkCopy ? _sourceOriginalPath : null;
            bool syncSourceOriginal = !copyToMonitor && usingWorkCopy &&
                !string.IsNullOrWhiteSpace(_sourceOriginalPath) &&
                !string.Equals(_sourceOriginalPath, targetPath, StringComparison.OrdinalIgnoreCase);
            string targetFileName = Path.GetFileName(targetPath);

            _restoreBackupInProgress = true;
            _linkWatchTimer.Stop();
            StopWorkCopyWatcher();
            string ownedExportPath = null;
            string tempDupPath = null;
            try
            {
                string sourceForDuplicate = targetPath;
                AcrobatDocActionResult closeResult = null;

                if (copyToMonitor)
                {
                    // 复制模式快速无损通道：全程走本机 SSD 暂存文件，绝不覆盖原路径文件！
                    if (!string.IsNullOrWhiteSpace(preExportedSourcePath) && File.Exists(preExportedSourcePath))
                    {
                        sourceForDuplicate = preExportedSourcePath;
                    }
                    else
                    {
                        ownedExportPath = CreateLocalStagingPdfPath();
                        var exportResult = await Task.Run(() => _saveCopyInAcrobat(targetPath, ownedExportPath));
                        if (!exportResult.Success)
                        {
                            string reason = exportResult.Message ?? "Acrobat 导出副本未完成，请先手动按 Ctrl+S 保存后重试。";
                            if (!_disposed)
                                _view.ShowStatus(reason);
                            return (false, reason);
                        }
                        if (!File.Exists(ownedExportPath))
                        {
                            await Task.Run(() => File.Copy(targetPath, ownedExportPath, overwrite: true));
                        }
                        sourceForDuplicate = ownedExportPath;
                    }
                }
                else
                {
                    // 1. 保留原地或移动模式：先自动保存（若刚保存过则不重复）并安全关闭 Acrobat 标签页
                    if (!alreadySavedInAcrobat)
                    {
                        var saveResult = await Task.Run(() => _saveInAcrobat(targetPath));
                        if (!saveResult.Success)
                        {
                            string reason = saveResult.Message ?? "Acrobat 自动保存未完成，请先手动按 Ctrl+S 保存后重试。";
                            if (!_disposed)
                                _view.ShowStatus(reason);
                            return (false, reason);
                        }
                    }

                    closeResult = await _closeInAcrobat(targetPath, CancellationToken.None);
                    if (!closeResult.Success)
                    {
                        string reason = closeResult.Message ?? "未能关闭 Acrobat 中的标签页或文件仍被占用，请先手动关闭后重试。";
                        if (!_disposed)
                            _view.ShowStatus(reason);
                        return (false, reason);
                    }

                    if (syncSourceOriginal && File.Exists(_sourceOriginalPath))
                    {
                        var origSaveResult = await Task.Run(() => _saveInAcrobat(_sourceOriginalPath));
                        if (!origSaveResult.Success)
                        {
                            string reason = origSaveResult.Message ?? "原目录文件在 Acrobat 中未能自动保存，请先手动保存并关闭后重试。";
                            if (!_disposed)
                                _view.ShowStatus(reason);
                            return (false, reason);
                        }

                        var origCloseResult = await _closeInAcrobat(_sourceOriginalPath, CancellationToken.None);
                        if (!origCloseResult.Success)
                        {
                            string reason = origCloseResult.Message ?? "原目录文件仍被 Acrobat 或其他程序占用，请先手动关闭后重试。";
                            if (!_disposed)
                                _view.ShowStatus(reason);
                            return (false, reason);
                        }
                    }
                }

                // 2. 落盘前核对实际页数：若调用方刚复核确认单份页数且未变则跳过重复读盘，否则单次校验防重复翻倍
                bool alreadyDuplicated = false;
                if (!(alreadySavedInAcrobat && _savedPdfPages == codes))
                {
                    var currentDoc = await Task.Run(() => PitStopFinishedSizeService.ReadSavedDocument(sourceForDuplicate, 1));
                    alreadyDuplicated = wantsTransfer && currentDoc.TotalPages == expectedTotal;
                    if (!alreadyDuplicated && currentDoc.TotalPages != codes)
                    {
                        return (false, $"当前 PDF 实际为 {currentDoc.TotalPages} 页（非单份 {codes} 页），已取消自动补份。");
                    }
                }

                // 3. 复用项目内置 PdfSplitService.CopyPagesWithPattern 生成目标份数：
                //    送监控模式（无论复制还是移动）一律写入本机 SSD 暂存路径，彻底省去跨局域网写临时文件再读回覆盖的漫长耗时！
                string verifiedOutputPath = sourceForDuplicate;
                if (!alreadyDuplicated)
                {
                    tempDupPath = wantsTransfer
                        ? CreateLocalStagingPdfPath()
                        : Path.Combine(Path.GetDirectoryName(targetPath) ?? Path.GetTempPath(), $".pitstop_dup_{Guid.NewGuid():N}.pdf");

                    bool copied = await Task.Run(() => new PdfSplitService().CopyPagesWithPattern(
                        sourceForDuplicate, tempDupPath, 1, (int)codes, copies, pattern));
                    if (!copied || !File.Exists(tempDupPath))
                    {
                        return (false, "生成一式多份 PDF 失败，请检查磁盘空间或文件完整性。");
                    }

                    if (wantsTransfer)
                    {
                        verifiedOutputPath = tempDupPath;
                    }
                    else
                    {
                        // 仅「保留原地」模式需要写回原目录目标文件（并在标色工作副本模式下同步回原稿）
                        string replaceError = await Task.Run(() =>
                        {
                            if (!PitStopBackupService.TryCopyFileOverwriteWithRetry(tempDupPath, targetPath, out string err))
                                return err ?? "目标 PDF 仍被占用，无法写入。";
                            if (syncSourceOriginal &&
                                !PitStopBackupService.TryCopyFileOverwriteWithRetry(targetPath, _sourceOriginalPath, out string origErr))
                                return "工作副本已补齐，但原目录文件正被占用无法同步：" + origErr;
                            return null;
                        });
                        if (!string.IsNullOrEmpty(replaceError))
                        {
                            string message = closeResult != null && !closeResult.Success && !string.IsNullOrWhiteSpace(closeResult.Message)
                                ? $"{closeResult.Message}\n{replaceError}"
                                : replaceError;
                            return (false, message);
                        }
                        verifiedOutputPath = targetPath;
                    }
                }

                // 5. 对最终产物执行单次打开三项复核（送监控模式下走本机 SSD，仅需几十毫秒）
                if (!wantsTransfer && syncSourceOriginal)
                {
                    _workCopySyncedAtLeastOnce = true;
                    try { _workCopyLastSyncedVersion = PitStopPdfFileIdentity.Read(targetPath); }
                    catch { }
                }

                _pageCountCheckedAfterRead = true;
                _lastAlertedFinishedSignature = null;
                await _sizeRefreshTask;
                await RecheckSavedSizeAsync(force: true, overridePath: wantsTransfer ? verifiedOutputPath : null);

                string patternLabel = pattern == PdfSplitService.PageCopyPattern.ContinuousRepeat
                    ? "112233 同号连出"
                    : "123123 整套循环";

                if (_view.LastFinishedSizeMatches != true)
                {
                    string remainingLabel = string.IsNullOrWhiteSpace(_view.LastFinishedSizeLabel)
                        ? "其他核对项"
                        : _view.LastFinishedSizeLabel;
                    string blockedMsg = wantsTransfer
                        ? $"已按「{patternLabel}」补成 {expectedTotal} 页，但仍存在「{remainingLabel}」，未送入监控目录。"
                        : $"已按「{patternLabel}」补成 {expectedTotal} 页，但仍存在「{remainingLabel}」，请核对后再继续。";
                    if (!_disposed)
                        _view.ShowStatus(blockedMsg);
                    return (false, blockedMsg);
                }

                // 6A. 用户选择「补齐并移动/复制到监控」：核对通过后直接将本机已补齐成品原子移入监控目录
                if (wantsTransfer)
                {
                    if (copyToMonitor)
                    {
                        // 复制模式：全部核对通过后再直接关闭 Acrobat 标签页（丢弃未保存改动，保留原路径文件原封不动）
                        var discardClose = await _closeDiscardNoWaitInAcrobat(targetPath, CancellationToken.None);
                        if (!discardClose.Success)
                        {
                            string reason = discardClose.Message ?? "未能关闭 Acrobat 中的标签页，请手动关闭后重试。";
                            if (!_disposed)
                                _view.ShowStatus(reason);
                            return (false, reason);
                        }
                    }

                    var transferResult = await Task.Run(
                        () => PitStopAcrobatMonitorTransferService.TransferToMonitorDirectory(
                            verifiedOutputPath, monitorDir, copyMode: false, targetFileNameOverride: targetFileName));
                    if (!transferResult.Success)
                    {
                        string transferErr = $"已按「{patternLabel}」补成 {expectedTotal} 页，但{transferVerb}到监控路径失败：{transferResult.Message}";
                        if (!_disposed)
                            _view.ShowStatus(transferErr);
                        return (false, transferErr);
                    }

                    // 移动模式：成品已安全落盘到监控目录后，再删除原路径文件（及标色工作副本的原稿）
                    string sourceDeleteError = null;
                    string primarySourceDeleteWarning = null;
                    if (!copyToMonitor)
                    {
                        if (!string.Equals(Path.GetFullPath(targetPath),
                                Path.GetFullPath(transferResult.TargetPath), StringComparison.OrdinalIgnoreCase) &&
                            File.Exists(targetPath))
                        {
                            primarySourceDeleteWarning = TryDeleteFileWithRetry(targetPath);
                            if (!string.IsNullOrEmpty(primarySourceDeleteWarning))
                                LogHelper.Warn($"PitStop 补份送入监控后清理原文件失败（{targetPath}）：{primarySourceDeleteWarning}");
                        }

                        if (!string.IsNullOrEmpty(sourceOriginalToDelete) && File.Exists(sourceOriginalToDelete))
                        {
                            bool sameAsTarget = !string.IsNullOrWhiteSpace(transferResult.TargetPath) &&
                                string.Equals(Path.GetFullPath(sourceOriginalToDelete),
                                    Path.GetFullPath(transferResult.TargetPath), StringComparison.OrdinalIgnoreCase);
                            if (!sameAsTarget)
                            {
                                sourceDeleteError = TryDeleteFileWithRetry(sourceOriginalToDelete);
                                if (!string.IsNullOrEmpty(sourceDeleteError))
                                    LogHelper.Warn($"PitStop 补份送入监控后清理原目录原始文件失败（{sourceOriginalToDelete}）：{sourceDeleteError}");
                            }
                        }
                    }

                    string doneMsg = transferResult.AlreadyInTargetDir
                        ? $"✓ 已补成{expectedTotal}页并关闭（文件已在监控目录）：{Path.GetFileName(targetPath)}"
                        : !string.IsNullOrEmpty(sourceDeleteError)
                            ? $"⚠ 已补成{expectedTotal}页并送入监控，但原目录旧文件未删：{Path.GetFileName(transferResult.TargetPath)}"
                            : copyToMonitor
                                ? $"✓ 已补成{expectedTotal}页并复制至监控（原文件未改动）：{Path.GetFileName(transferResult.TargetPath)}"
                                : $"✓ 已补成{expectedTotal}页并{transferVerb}至监控：{Path.GetFileName(transferResult.TargetPath)}";

                    ClearDocument();
                    if (!_disposed && !_view.IsDisposed)
                    {
                        _view.Display(null, doneMsg, transferResult.TargetPath ?? "", 0, 0);
                        _view.UpdateSendToMonitorState(Options.SendToMonitorCopy, _getMonitorDirectory(), busy: false);
                    }

                    if (!string.IsNullOrEmpty(sourceDeleteError))
                    {
                        NotifyTransferAlert("已送入监控，但原目录旧文件未移走",
                            $"成品已补齐一式{copies}份并送入监控目录：\n{transferResult.TargetPath}\n\n但原目录旧文件正被占用，未能自动移除：\n{sourceOriginalToDelete}\n原因：{sourceDeleteError}\n\n请勿重复送入，稍后手动删除原目录旧文件即可。");
                    }
                    else if (!string.IsNullOrEmpty(primarySourceDeleteWarning) && !usingWorkCopy)
                    {
                        NotifyTransferAlert("已送入监控，但原文件未移走",
                            $"成品已补齐一式{copies}份并送入监控目录：\n{transferResult.TargetPath}\n\n但原路径旧文件未能自动删除：\n{targetPath}\n原因：{primarySourceDeleteWarning}\n\n请勿重复送入，稍后手动清理原文件即可。");
                    }

                    return (true, doneMsg);
                }

                // 6B. 用户选择「保留原地」：Acrobat 标签页已关闭，补齐落盘并核对通过后同步清空助手数据
                string finalLocalPath = syncSourceOriginal ? _sourceOriginalPath : targetPath;
                string keepMsg = $"✓ 已按「{patternLabel}」补成一式{copies}份（{expectedTotal} 页）并保留在原地，Acrobat 已关闭，旧数据已清空。";
                ClearDocument();
                if (!_disposed && !_view.IsDisposed)
                {
                    _view.Display(null, keepMsg, finalLocalPath ?? "", 0, 0);
                    _view.UpdateSendToMonitorState(Options.SendToMonitorCopy, _getMonitorDirectory(), busy: false);
                }
                return (true, keepMsg);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"PitStop 一键补成一式多份失败（{targetPath}）。", ex);
                return (false, "补成一式多份失败：" + ex.Message);
            }
            finally
            {
                TryDeleteQuietlyLocal(ownedExportPath);
                TryDeleteQuietlyLocal(tempDupPath);
                _restoreBackupInProgress = false;
                if (!_disposed && !_view.IsDisposed && _page != null)
                {
                    if (IsUsingTaggedWorkCopy && File.Exists(_taggedWorkCopyPath))
                        StartWorkCopyWatcher(_taggedWorkCopyPath);
                    UpdateWatchTimerState();
                }
            }
        }

        internal async Task<(bool Success, string Message)> RestoreFromOriginalBackupAsync(string targetPath)
        {
            if (_disposed || string.IsNullOrWhiteSpace(targetPath))
                return (false, "目标文件路径无效，无法执行替换。");
            if (_restoreBackupInProgress)
                return (false, "正在执行备份替换，请稍候…");

            _restoreBackupInProgress = true;
            _linkWatchTimer.Stop();
            StopWorkCopyWatcher();
            bool closedTargetInAcrobat = false;
            try
            {
                // 1. 先自动关闭 Acrobat 中已打开的当前标签页并等待文件锁释放（恢复原稿备份场景允许放弃未保存修改）
                var closeResult = await _closeDiscardInAcrobat(targetPath, CancellationToken.None);
                closedTargetInAcrobat = closeResult.Success && closeResult.DocumentWasOpen;

                bool syncSourceOriginal = IsUsingTaggedWorkCopy &&
                    !string.IsNullOrWhiteSpace(_sourceOriginalPath) &&
                    !string.Equals(_sourceOriginalPath, targetPath, StringComparison.OrdinalIgnoreCase);
                if (syncSourceOriginal && File.Exists(_sourceOriginalPath))
                {
                    await _closeDiscardInAcrobat(_sourceOriginalPath, CancellationToken.None);
                }

                // 2. 用改前原稿备份替换工作文件（标色工作副本模式下同步还原原目录原始文件）
                var restored = RestoreFromOriginalBackup(targetPath, syncSourceOriginal);
                if (!restored.Success)
                {
                    string message = !closeResult.Success && !string.IsNullOrWhiteSpace(closeResult.Message)
                        ? $"{closeResult.Message}\n{restored.Message}"
                        : restored.Message;
                    return (false, message);
                }

                // 3. 若此前由助手自动关闭了 Acrobat 标签页，替换后自动重新打开已还原的原稿，方便操作员直接重做
                if (!_disposed && closedTargetInAcrobat && File.Exists(targetPath))
                {
                    _link = null;
                    _trackedDocViewHandles = Array.Empty<IntPtr>();
                    _openDroppedFile(targetPath);
                    BeginWatchingExternalFileClose();
                }

                string okMessage = closedTargetInAcrobat
                    ? "已自动关闭原标签页、用原稿备份替换并重新打开。"
                    : restored.Message;
                if (!_disposed)
                    _view.ShowStatus(okMessage);
                return (true, okMessage);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"PitStop 自动关闭并恢复原稿备份失败（{targetPath}）。", ex);
                return (false, "恢复原稿备份失败：" + ex.Message);
            }
            finally
            {
                _restoreBackupInProgress = false;
                if (!_disposed && !_view.IsDisposed && _page != null)
                {
                    if (IsUsingTaggedWorkCopy && File.Exists(_taggedWorkCopyPath))
                        StartWorkCopyWatcher(_taggedWorkCopyPath);
                    UpdateWatchTimerState();
                }
            }
        }

        internal (bool Success, string Message) RestoreFromOriginalBackup(string targetPath) =>
            RestoreFromOriginalBackup(targetPath, syncSourceOriginal: false);

        private (bool Success, string Message) RestoreFromOriginalBackup(string targetPath, bool syncSourceOriginal)
        {
            if (!_backupService.TryRestoreBackup(_originalBackupPath, targetPath, out string error))
                return (false, error);

            if (syncSourceOriginal && !string.IsNullOrWhiteSpace(_sourceOriginalPath) &&
                !string.Equals(_sourceOriginalPath, targetPath, StringComparison.OrdinalIgnoreCase))
            {
                if (!_backupService.TryRestoreBackup(_originalBackupPath, _sourceOriginalPath, out string origError))
                {
                    LogHelper.Warn($"PitStop 备份恢复工作副本成功，但同步还原原目录原稿失败（{_sourceOriginalPath}）：{origError}");
                    return (false, "已还原工作副本，但原目录文件正被占用无法同步替换：" + origError);
                }
            }

            // 替换成功后立即同步最新文件指纹并重置保存复核标记，避免后台轮询把刚还原的原稿再次当成异常。
            try
            {
                var restoredStamp = PitStopPdfFileIdentity.Read(targetPath);
                _fileVersion = restoredStamp;
                _savedSizeVersion = restoredStamp;
                if (IsUsingTaggedWorkCopy && string.Equals(_taggedWorkCopyPath, targetPath, StringComparison.OrdinalIgnoreCase))
                {
                    _workCopyLastSyncedVersion = restoredStamp;
                    _firstCodeTagged = false;
                    _firstCodeTaggedWithPrefix = null;
                    _firstCodeTaggedText = null;
                    _firstCodeTaggedFileVersion = null;
                }
                _pendingSizeVersion = null;
                _savedSizeReadFailed = false;
                _pageCountCheckedAfterRead = false;
                _savedSerialBounds = null;
                _lastAlertedFinishedSignature = null;
                try
                {
                    var savedDoc = PitStopFinishedSizeService.ReadSavedDocument(targetPath, _page?.PageNumber ?? 1);
                    _savedPdfPages = savedDoc.TotalPages;
                    _savedPageSize = savedDoc.PageSize;
                }
                catch { }
            }
            catch (Exception ex)
            {
                LogHelper.Warn("PitStop 备份恢复后刷新文件指纹失败：" + ex.Message);
            }

            if (!_disposed)
            {
                SyncFirstCodeColorView();
                UpdateFinishedSizeStatus();
                _view.ShowStatus("已用改前原稿备份替换原文件。");
            }
            return (true, "已用改前原稿备份替换原文件。");
        }

        internal (bool Success, string LogPath, string Message) ExportVerificationDisputeLog(
            string userNote, string title, string banner, string combinedSummary,
            bool? sizeMatch, bool? pagesMatch, bool? serialMatch)
        {
            try
            {
                var plan = _detectedPagePlan.GetValueOrDefault();
                var report = new PitStopVerificationDisputeReport
                {
                    UserNote = userNote,
                    SourcePdfPath = _path,
                    BackupPdfPath = _originalBackupPath,
                    BackupExists = !string.IsNullOrEmpty(_originalBackupPath) && File.Exists(_originalBackupPath),
                    AlertTitle = title,
                    AlertBanner = banner,
                    TargetSizeMm = _targetSize.HasValue ? PitStopFinishedSizeService.Format(_targetSize.Value) : null,
                    IsManualSizeTarget = _manualSizeTarget,
                    SavedBoxName = _savedPageSize.Box,
                    SavedSizeMm = _savedPageSize.IsValid ? PitStopFinishedSizeService.Format(_savedPageSize.Millimeters) : null,
                    SizeMatches = sizeMatch,
                    ExpectedPages = TargetPageCount,
                    CopiesPerNumber = Math.Max(1, plan.Copies),
                    IsManualPageTarget = _manualTargetPages.HasValue,
                    SavedPages = _savedPdfPages,
                    PagesMatches = pagesMatch,
                    ExpectedFirstCode = _detectedSerialBounds?.First,
                    ExpectedLastCode = _detectedSerialBounds?.Last,
                    OutputPrefix = EffectiveOutputPrefix,
                    SerialBoundsMatches = serialMatch,
                    SerialBoundsStatus = _savedSerialBounds?.Badge,
                    SerialBoundsDetail = _savedSerialBounds?.Detail,
                    FirstPageFoundFirstCode = _savedSerialBounds?.FirstPageFoundFirst ?? false,
                    LastPageFoundLastCode = _savedSerialBounds?.LastPageFoundLast ?? false,
                    FirstPageContainsLastCode = _savedSerialBounds?.FirstPageContainsLast ?? false,
                    LastPageContainsFirstCode = _savedSerialBounds?.LastPageContainsFirst ?? false,
                    SerialBoundsLikelyOutlined = _savedSerialBounds?.IsLikelyOutlined ?? false,
                    SerialBoundsUsedPoppler = _savedSerialBounds?.UsedPopplerFallback ?? false,
                    FirstPageTextSample = _savedSerialBounds?.FirstPageTextSample ?? Array.Empty<string>(),
                    LastPageTextSample = _savedSerialBounds?.LastPageTextSample ?? Array.Empty<string>(),
                    CombinedSummary = combinedSummary
                };
                string logPath = _backupService.WriteDisputeLog(report);
                return (true, logPath, "已生成调试日志。");
            }
            catch (Exception ex)
            {
                LogHelper.Error("PitStop 导出核对异议调试日志失败。", ex);
                return (false, null, "生成调试日志失败：" + ex.Message);
            }
        }

        private void CleanupOriginalBackup()
        {
            string backup = _originalBackupPath;
            _originalBackupPath = null;
            if (!string.IsNullOrEmpty(backup))
                _backupService.DeleteBackup(backup);
        }

        private void ApplyAlertTargetUpdate(PitStopPdfPageText page, bool applied, SizeF? target, int? targetPages)
        {
            if (!applied || _disposed || !ReferenceEquals(_page, page))
                return;
            if (_targetSize != target)
            {
                _targetSize = target;
                _manualSizeTarget = _targetSize.HasValue;
            }
            _manualTargetPages = targetPages;
            _lastAlertedFinishedSignature = null;
            UpdateFinishedSizeStatus();
            UpdateWatchTimerState();
        }

        private void CloseActiveFinishedSizeAlert()
        {
            var alert = _activeFinishedSizeAlert;
            _activeFinishedSizeAlert = null;
            _finishedSizeAlertOpen = false;
            if (alert != null && !alert.IsDisposed)
            {
                try { alert.Close(); }
                catch { }
            }
        }

        private void CloseActiveCrossCheckAlert()
        {
            var alert = _activeCrossCheckAlert;
            _activeCrossCheckAlert = null;
            _crossCheckAlertOpen = false;
            if (alert != null && !alert.IsDisposed)
            {
                try { alert.Close(); }
                catch { }
            }
        }

        private static List<PitStopInfoFieldCheckResult> CollectCrossCheckItems(PitStopPoResult po)
        {
            var items = new List<PitStopInfoFieldCheckResult>();
            if (po == null)
                return items;
            // 仅当正文或说明区至少一侧检出值（或存在待区分/格式异常）时才纳入核对项；
            // 模板中空白未用的表头（如正文有空 Cust. Order No. 格且说明区未写 PO -> Status=NotDetected）不误报为待核对。
            if (po.HasDetectedPo && po.Status != PitStopPoStatus.NotDetected)
            {
                items.Add(new PitStopInfoFieldCheckResult
                {
                    FieldName = "PO",
                    Status = po.Status,
                    BodyValues = po.BodyValues ?? Array.Empty<string>(),
                    InstructionValues = po.InstructionValues ?? Array.Empty<string>(),
                    HasDetected = true,
                    IsAutoSplit = po.IsAutoSplit
                });
            }
            if (po.AdditionalChecks != null)
            {
                foreach (var check in po.AdditionalChecks)
                {
                    if (check?.HasDetected == true && check.Status != PitStopPoStatus.NotDetected)
                        items.Add(check);
                }
            }
            return items;
        }

        private bool NeedsCrossCheckAttention(out CrossCheckSummary rawSummary)
        {
            rawSummary = SummarizeCrossChecks(_po, confirmedManually: false);
            if (!rawSummary.HasAny || rawSummary.EffectiveStatus == PitStopPoStatus.Consistent || _crossCheckManuallyConfirmed)
                return false;

            // 原稿已两区核对一致后，生成多页成品并裁掉说明区引发的“单侧/待框选”不重复误报；但明确冲突始终拦截。
            bool croppedAfterVerified = _sourceCrossCheckClean && (_pageCountCheckedAfterRead || (_page != null && _page.TotalPages > 1));
            if (croppedAfterVerified && rawSummary.EffectiveStatus != PitStopPoStatus.Mismatch)
                return false;

            return true;
        }

        private bool TryNotifyCrossCheckPending(bool triggeredBySendToMonitor)
        {
            if (_disposed || _page == null || _crossCheckAlertOpen || _captureInProgress || _pasteInProgress || _isPaused())
                return false;
            if (!NeedsCrossCheckAttention(out var rawSummary))
                return false;

            string docKey = string.IsNullOrWhiteSpace(_sourceOriginalPath) ? _path : _sourceOriginalPath;
            string signature = $"{docKey}|{rawSummary.EffectiveStatus}|{rawSummary.DetailsText}";
            if (!triggeredBySendToMonitor && string.Equals(_lastAlertedCrossCheckSignature, signature, StringComparison.Ordinal))
                return false;
            if (CrossCheckAlertPrompt == null && (!_view.Visible || !_view.IsHandleCreated))
                return false;

            _lastAlertedCrossCheckSignature = signature;
            var items = CollectCrossCheckItems(_po);
            bool isMismatch = rawSummary.EffectiveStatus == PitStopPoStatus.Mismatch;
            bool hasAutoSplit = items.Any(i => i.IsAutoSplit);
            var context = new PitStopCrossCheckAlertContext
            {
                Title = isMismatch
                    ? "PitStop 固定信息核对提醒 - 存在冲突"
                    : (rawSummary.EffectiveStatus == PitStopPoStatus.SingleSideOnly
                        ? "PitStop 固定信息核对提醒 - 正文未读到文字"
                        : (hasAutoSplit
                            ? "PitStop 固定信息核对提醒 - 内容待人工确认"
                            : "PitStop 固定信息核对提醒 - 请框选确认区域")),
                Banner = isMismatch
                    ? $"检测到固定信息冲突（{rawSummary.StatusMessage}），请核对后再继续！"
                    : (rawSummary.EffectiveStatus == PitStopPoStatus.SingleSideOnly
                        ? "说明区检出固定信息，但正文未读到文字（可能已转曲或暂留空白），请目视或框选核对！"
                        : (hasAutoSplit
                            ? "已区分正文/说明两区，但部分字段内容需人工复核确认，请核对后再继续！"
                            : "原稿暂未识别出明确的「正文 / 说明」分界锚点，请点击「框选两区核对」或人工确认！")),
                FileName = Path.GetFileName(_path ?? ""),
                EffectiveStatus = rawSummary.EffectiveStatus,
                TriggeredBySendToMonitor = triggeredBySendToMonitor,
                Items = items
            };

            if (CrossCheckAlertPrompt != null)
            {
                _crossCheckAlertOpen = true;
                try
                {
                    var outcome = CrossCheckAlertPrompt(context);
                    ApplyCrossCheckAlertOutcome(outcome);
                }
                finally
                {
                    _crossCheckAlertOpen = false;
                }
                return true;
            }

            var alertForm = new PitStopCrossCheckAlertForm(context);
            _activeCrossCheckAlert = alertForm;
            _crossCheckAlertOpen = true;
            alertForm.FormClosed += (_, _) =>
            {
                if (ReferenceEquals(_activeCrossCheckAlert, alertForm))
                    _activeCrossCheckAlert = null;
                _crossCheckAlertOpen = false;
                var outcome = alertForm.Outcome;
                alertForm.Dispose();
                if (!_disposed && _page != null)
                {
                    ApplyCrossCheckAlertOutcome(outcome);
                    if (_view.Visible && !_view.IsDisposed)
                        _view.EnsureTopMost();
                }
            };
            alertForm.Show(_view);
            return true;
        }

        private void ApplyCrossCheckAlertOutcome(PitStopCrossCheckAlertOutcome outcome)
        {
            if (_disposed || _page == null)
                return;

            if (outcome == PitStopCrossCheckAlertOutcome.ConfirmedManually)
            {
                _crossCheckManuallyConfirmed = true;
                RefreshAnalysis();
            }
            else if (outcome == PitStopCrossCheckAlertOutcome.PickRegions)
            {
                Dispatch(PitStopHelperCommand.Regions);
            }
        }

        private long? TargetPageCount
        {
            get
            {
                if (_manualTargetPages.HasValue)
                    return _manualTargetPages.Value;
                if (_detectedPagePlan.HasValue)
                {
                    var plan = _detectedPagePlan.Value;
                    return plan.Codes * Math.Max(1, plan.Copies);
                }
                // 未识别到流水号范围（如直接打开已编码多页稿件）时，若文件名含订单张数且当前为多页 PDF，按文件名数量核对页数；
                // 单页静态稿件不触发误报。
                if (_lastOrderQuantity.HasValue && _lastOrderQuantity.Value > 1 && _savedPdfPages > 1)
                    return _lastOrderQuantity.Value;
                return null;
            }
        }

        private bool HasPageCountWatchTarget =>
            TargetPageCount.HasValue || (_lastOrderQuantity.HasValue && _lastOrderQuantity.Value > 1);

        internal enum PitStopPageMismatchKind
        {
            None,
            MissingCopiesOnly,
            MissingCodes,
            MissingCodesAndCopies,
            ExtraPages,
            GenericMismatch
        }

        internal readonly struct PitStopPageCountDiagnosis
        {
            public PitStopPageMismatchKind Kind { get; }
            public string Badge { get; }
            public string BannerOverride { get; }
            public string DetailNote { get; }
            public bool CanAutoDuplicate { get; }
            public long SourcePages { get; }
            public int TargetCopies { get; }

            public PitStopPageCountDiagnosis(PitStopPageMismatchKind kind, string badge, string bannerOverride,
                string detailNote, bool canAutoDuplicate = false, long sourcePages = 0, int targetCopies = 1)
            {
                Kind = kind;
                Badge = badge;
                BannerOverride = bannerOverride;
                DetailNote = detailNote;
                CanAutoDuplicate = canAutoDuplicate;
                SourcePages = sourcePages;
                TargetCopies = targetCopies;
            }
        }

        private string GetSavedPageCountDetails(out bool? matches) =>
            GetSavedPageCountDetails(out matches, out _);

        internal PitStopPageCountDiagnosis DiagnoseCurrentPageMismatch()
        {
            GetSavedPageCountDetails(out _, out var diagnosis);
            return diagnosis;
        }

        private string GetSavedPageCountDetails(out bool? matches, out PitStopPageCountDiagnosis diagnosis)
        {
            matches = null;
            diagnosis = default;
            var target = TargetPageCount;
            var plan = _detectedPagePlan;
            int copies = plan.HasValue ? Math.Max(1, plan.Value.Copies) : 1;
            string sourceNote = _manualTargetPages.HasValue
                ? "手动"
                : plan.HasValue
                    ? (copies > 1 ? $"{plan.Value.Codes} 号 × {copies} 份" : "流水号个数")
                    : "文件名数量";
            string expected = target.HasValue
                ? $"预期 {target} 页（{sourceNote}）"
                : "未设置目标页数";
            if (_savedSizeReadFailed || _pendingSizeVersion.HasValue)
                return $"页数  {expected} · 待读取保存版本";

            string detail = $"页数  {expected} · 已保存 {_savedPdfPages} 页";
            if (!target.HasValue)
                return detail;
            if (_savedPdfPages == target.Value)
            {
                matches = true;
                return detail + " · 一致";
            }
            if (!_pageCountCheckedAfterRead && !_manualTargetPages.HasValue)
                return detail + " · 生成并保存后复核";

            matches = false;
            long difference = _savedPdfPages - target.Value;
            string diffText = $"{(difference < 0 ? "少" : "多")} {Math.Abs(difference)} 页";
            diagnosis = ClassifyPageMismatch(target.Value, _savedPdfPages, _manualTargetPages.HasValue, plan, _savedSerialBounds);
            if (!string.IsNullOrWhiteSpace(diagnosis.DetailNote))
                return detail + $" · {diffText}\n{diagnosis.DetailNote}";
            return detail + $" · {diffText}";
        }

        internal static PitStopPageCountDiagnosis ClassifyPageMismatch(
            long targetPages,
            int savedPages,
            bool isManualTarget,
            (long Codes, int Copies)? plan,
            PitStopSerialBoundsCheckResult serialBounds)
        {
            if (savedPages > targetPages)
            {
                return new PitStopPageCountDiagnosis(
                    PitStopPageMismatchKind.ExtraPages,
                    "页数不符",
                    null,
                    null);
            }

            long missingPages = targetPages - savedPages;
            int copies = plan.HasValue ? Math.Max(1, plan.Value.Copies) : 1;
            bool hasReadableBounds = serialBounds != null && !serialBounds.IsLikelyOutlined;
            bool firstAndLastMatch = serialBounds?.Matches == true;
            bool secondRepeatsFirst = serialBounds?.CheckedSecondPage == true && serialBounds.SecondPageContainsFirst;
            bool secondDistinctFromFirst = serialBounds?.CheckedSecondPage == true && !serialBounds.SecondPageContainsFirst;

            if (!isManualTarget && plan.HasValue && copies > 1)
            {
                long codes = plan.Value.Codes;

                // 情况 A：实存页数恰好等于单份号数（例如 50 号×2 份，实存 50 页）
                if (savedPages == codes)
                {
                    // 仅当首尾码均一致且第 2 页不是首码重复页时，100% 确认为「号齐了，仅未按一式 N 份生成」
                    if (firstAndLastMatch && !secondRepeatsFirst)
                    {
                        string note = codes > 1
                            ? $"诊断：第 1/2 页不同号且首尾码均一致，当前仅每号 1 页，未按一式{copies}份生成（未少码）"
                            : $"诊断：首尾码一致，当前仅每号 1 页，未按一式{copies}份生成（未少码）";
                        return new PitStopPageCountDiagnosis(
                            PitStopPageMismatchKind.MissingCopiesOnly,
                            $"未按一式{copies}份",
                            $"检测到已保存 PDF 号码已齐全，但仅生成每号 1 页（未按一式{copies}份）！",
                            note,
                            canAutoDuplicate: true,
                            sourcePages: codes,
                            targetCopies: copies);
                    }

                    // 同样是 50 页，但第 1、2 页同为首码，或末页未到尾码 -> 是少码，绝不能误判成仅漏双份！
                    if (secondRepeatsFirst)
                    {
                        long missingCodes = savedPages % copies == 0 ? codes - (savedPages / copies) : 0;
                        string badge = missingCodes > 0 ? $"少码（缺{missingCodes}号）" : "少码";
                        string note = missingCodes > 0
                            ? $"诊断：第 1、2 页同为首码（已按一式{copies}份生成），但末页未到尾码，约少码 {missingCodes} 号"
                            : $"诊断：第 1、2 页同为首码（已按一式{copies}份生成），但末页未到预期尾码，存在少码";
                        return new PitStopPageCountDiagnosis(
                            PitStopPageMismatchKind.MissingCodes,
                            badge,
                            $"检测到已保存 PDF 已按一式{copies}份生成，但号码数量不足（少码）！",
                            note);
                    }

                    if (hasReadableBounds && !serialBounds.LastPageFoundLast)
                    {
                        return new PitStopPageCountDiagnosis(
                            PitStopPageMismatchKind.MissingCodes,
                            "少码",
                            "检测到已保存 PDF 存在少码/尾码未达预期，请核对后重做！",
                            "诊断：实际页数虽等于单份号数，但末页未检出预期尾码，疑似少码（非单纯漏做双份）");
                    }

                    // 文字转曲等无法核实首尾码的场景：保守提示，不开放盲目一键补双份
                    return new PitStopPageCountDiagnosis(
                        PitStopPageMismatchKind.GenericMismatch,
                        "页数不符",
                        null,
                        $"诊断：实存页数恰好为单份 {codes} 页，但未能核实首尾码文字，请人工确认是少码还是未按一式{copies}份生成");
                }

                // 情况 B：一式多份但实存页数不是单份号数（例如 96 页或 48 页）
                if (secondRepeatsFirst)
                {
                    long missingCodes = missingPages % copies == 0 ? missingPages / copies : 0;
                    string badge = missingCodes > 0 ? $"少码（缺{missingCodes}号）" : "少码";
                    string note = missingCodes > 0
                        ? $"诊断：第 1、2 页同为首码（已按一式{copies}份生成），比预期少 {missingCodes} 个号（{missingPages} 页）"
                        : $"诊断：第 1、2 页同为首码（已按一式{copies}份生成），但总页数少 {missingPages} 页（少码）";
                    return new PitStopPageCountDiagnosis(
                        PitStopPageMismatchKind.MissingCodes,
                        badge,
                        $"检测到已保存 PDF 已按一式{copies}份生成，但存在少码！",
                        note);
                }

                if (secondDistinctFromFirst && savedPages < codes)
                {
                    long missingCodes = codes - savedPages;
                    return new PitStopPageCountDiagnosis(
                        PitStopPageMismatchKind.MissingCodesAndCopies,
                        "少码且未双份",
                        $"检测到已保存 PDF 既少码又未按一式{copies}份生成，请核对后重做！",
                        $"诊断：第 1、2 页不同号且不足 {codes} 页，既少 {missingCodes} 个号，又未按一式{copies}份生成");
                }

                if (hasReadableBounds && !serialBounds.LastPageFoundLast)
                {
                    return new PitStopPageCountDiagnosis(
                        PitStopPageMismatchKind.MissingCodes,
                        "少码",
                        "检测到已保存 PDF 存在少码，请核对后再继续！",
                        $"诊断：末页未检出预期尾码，确认少码（少 {missingPages} 页）");
                }

                return new PitStopPageCountDiagnosis(
                    PitStopPageMismatchKind.GenericMismatch,
                    "页数不符",
                    null,
                    null);
            }

            // 情况 C：一式一份或文件名张数核对时页数偏少
            if (hasReadableBounds && !serialBounds.LastPageFoundLast)
            {
                return new PitStopPageCountDiagnosis(
                    PitStopPageMismatchKind.MissingCodes,
                    $"少码（少{missingPages}页）",
                    "检测到已保存 PDF 少码（页数不足），请核对后再继续！",
                    $"诊断：末页未检出预期尾码，确认少码（少 {missingPages} 页）");
            }

            return new PitStopPageCountDiagnosis(
                PitStopPageMismatchKind.GenericMismatch,
                "页数不符",
                null,
                null);
        }

        private string GetFinishedSizeDetails(out string label, out bool? matches)
        {
            label = "尺寸待核";
            matches = null;
            string target = _targetSize.HasValue
                ? $"目标（{(_manualSizeTarget ? "手动" : "原稿说明")}）{PitStopFinishedSizeService.Format(_targetSize.Value)}"
                : "未识别到唯一目标尺寸，可手动输入。";
            if (_savedSizeReadFailed)
                return target + "\n暂时无法读取已保存 PDF 或原页已不存在。";
            if (_pendingSizeVersion.HasValue)
                return target + "\n检测到磁盘版本变更，正在等待保存完成。";
            if (_page?.PageNumber > _savedPdfPages)
                return target + "\n原先核对的页面已不存在，无法复核尺寸。";
            if (!_savedPageSize.IsValid)
                return target + $"\n已保存的 {_savedPageSize.Box ?? "页面框"} 无效，无法核对。";

            string actual = $"已保存 {_savedPageSize.Box}  {PitStopFinishedSizeService.Format(_savedPageSize.Millimeters)}";
            if (!_targetSize.HasValue)
                return target + "\n" + actual;

            string allowed = "允许尺寸  " + PitStopFinishedSizeService.FormatAllowedSizes(_targetSize.Value);
            int? increase = PitStopFinishedSizeService.MatchAllowedIncrease(_targetSize.Value, _savedPageSize.Millimeters);
            if (!increase.HasValue && !_pageCountCheckedAfterRead && !_manualSizeTarget)
            {
                // 刚打开原稿尚未在 PitStop 中修改并保存前，不把未裁切原稿的 TrimBox/CropBox 误判为“已保存尺寸不符”。
                label = "尺寸待核";
                matches = null;
                return target + "\n" + allowed + "\n" + actual + "\n原稿尚未保存变更，修改并保存后自动复核。";
            }
            matches = increase.HasValue;
            if (!increase.HasValue && _savedPageSize.Box == "MediaBox")
            {
                matches = null;
                return target + "\n" + allowed + "\n" + actual + "\n未见独立成品框，当前页面尺寸不在允许范围。";
            }
            label = increase == 0 ? "尺寸一致" : increase.HasValue ? "出血合格" : "尺寸不符";
            string result = increase > 0 ? $"出血合格（宽高各增加 {increase} mm）" : label;
            return target + "\n" + allowed + "\n" + actual + "\n" + result + "（宽高误差各 ±0.1 mm）";
        }

        private async Task PickRegionsAsync(CancellationToken token)
        {
            if (_page == null || !await CheckDiskVersionAsync(token))
                return;
            string path = _path;
            int page = _page.PageNumber;
            using (Image preview = await Task.Run(() => RenderPreview(path, page), token))
            {
                token.ThrowIfCancellationRequested();
                if (!await CheckDiskVersionAsync(token))
                    return;
                var split = PitStopSerialParserService.ResolveProductRegionSplit(
                    _page.Lines.Select(line => (line.Text, line.Bounds)).ToList(), InstructionAnchors);
                RectangleF defaultBody = split.Mode switch
                {
                    PitStopSerialParserService.ProductSplitMode.LeftProductRightInstruction => new RectangleF(0, 0, split.Boundary, 1),
                    PitStopSerialParserService.ProductSplitMode.RightProductLeftInstruction => new RectangleF(split.Boundary, 0, 1 - split.Boundary, 1),
                    PitStopSerialParserService.ProductSplitMode.TopProductBottomInstruction => new RectangleF(0, 0, 1, split.Boundary),
                    _ => RectangleF.Empty
                };
                RectangleF defaultInstructions = split.Mode switch
                {
                    PitStopSerialParserService.ProductSplitMode.LeftProductRightInstruction => new RectangleF(split.Boundary, 0, 1 - split.Boundary, 1),
                    PitStopSerialParserService.ProductSplitMode.RightProductLeftInstruction => new RectangleF(0, 0, split.Boundary, 1),
                    PitStopSerialParserService.ProductSplitMode.TopProductBottomInstruction => new RectangleF(0, split.Boundary, 1, 1 - split.Boundary),
                    _ => RectangleF.Empty
                };
                var body = _body.IsEmpty ? defaultBody : _body;
                var instructions = _instructions.IsEmpty ? defaultInstructions : _instructions;
                using (var form = new PitStopRegionPickerForm(preview, body, instructions))
                {
                    if (form.ShowDialog(_view) != DialogResult.OK)
                    {
                        _view.EnsureTopMost();
                        return;
                    }
                    _body = form.Body;
                    _instructions = form.Instructions;
                    _ocrBody = _ocrInstructions = null;
                    _crossCheckManuallyConfirmed = false;
                    _sourceCrossCheckClean = false;
                    _lastAlertedCrossCheckSignature = null;
                }
                _view.EnsureTopMost();
            }
            if (!await CheckDiskVersionAsync(token))
                return;
            RefreshAnalysis();
            var regionSummary = SummarizeCrossChecks(_po);
            if (!regionSummary.HasAny)
                _view.ShowStatus("已选区域未检出 PO、生产日期或批号。");
            if (_po.Status == PitStopPoStatus.SingleSideOnly &&
                PitStopOfflineOcrService.IsInstalled && PitStopPdfCropRenderer.IsAvailable)
            {
                bool missingBody = _po.BodyValues.Count == 0;
                RectangleF area = missingBody ? _body : _instructions;
                _view.ShowStatus("正在渲染缺失 PO 的局部区域…");
                try
                {
                    using (Bitmap crop = await PitStopPdfCropRenderer.RenderAsync(_path, _page, area, token))
                    {
                        if (await CheckDiskVersionAsync(token))
                            await ReviewOcrAsync(crop, missingBody ? PitStopOcrArea.Body : PitStopOcrArea.Instructions, token);
                    }
                }
                catch (Exception error) when (!(error is OperationCanceledException))
                {
                    LogHelper.Error("PitStop 局部 PO 补识别失败。", error);
                    _view.ShowStatus("单侧 PO 仍缺失，请核对原稿。");
                }
            }
            // 若手动框选了明确的正文/说明两区且此前尚未自动标色，立即按框选区域补标专色 PitStop
            if (!_disposed && Options.AutoTagFirstCodeColor && !_firstCodeTagged && CanRecolorCurrentFirstCode())
            {
                await RecolorFirstCodeAsync(isAuto: true, reopenInAcrobatIfWasOpen: true, token);
            }
        }

        private async Task ReviewOcrAsync(Bitmap image, PitStopOcrArea? area, CancellationToken token)
        {
            _view.ShowStatus("正在离线识别裁片…");
            var values = await PitStopOfflineOcrService.ReadAsync(image, false, token);
            token.ThrowIfCancellationRequested();
            string document = _page == null ? null : $"{Path.GetFileName(_path)} · 第 {_page.PageNumber} 页";
            using (var review = new PitStopOcrReviewForm(image, string.Join("\n", values), area, document))
            {
                if (review.ShowDialog(_view) != DialogResult.OK)
                {
                    _view.EnsureTopMost();
                    return;
                }
                _view.EnsureTopMost();
                if (_page != null && !await CheckDiskVersionAsync(token))
                    return;
                switch (review.Area)
                {
                    case PitStopOcrArea.Serial:
                        if (_page == null)
                        {
                            _customOutputPrefix = null;
                            _jobPrefixOverride = null;
                            _jobDefaultPrefix = Options.IncludeDetectedPrefix;
                        }
                        _ocrSerial = review.ReviewedText;
                        _confirmedCounter = null;
                        _isManuallyReleased = false;
                        _mappingConfirmed = false;
                        break;
                    case PitStopOcrArea.Body:
                        _ocrBody = review.ReviewedText;
                        _crossCheckManuallyConfirmed = false;
                        _sourceCrossCheckClean = false;
                        _lastAlertedCrossCheckSignature = null;
                        break;
                    case PitStopOcrArea.Instructions:
                        _ocrInstructions = review.ReviewedText;
                        _crossCheckManuallyConfirmed = false;
                        _sourceCrossCheckClean = false;
                        _lastAlertedCrossCheckSignature = null;
                        break;
                }
            }

            if (_page != null)
                RefreshAnalysis();
            else
            {
                RefreshScreenAnalysis();
            }
        }

        private void RefreshScreenAnalysis()
        {
            int width = Options.TailWidth >= 3 && Options.TailWidth <= 6 ? Options.TailWidth : 4;
            _serial = PitStopSerialParserService.ParseSerial(_ocrSerial, width,
                Options.SmartDiff, singleCodeReviewed: _ocrSerial != null);
            _po = PitStopSerialParserService.ComparePo(_ocrBody, _ocrInstructions, false);
            var screenSummary = SummarizeCrossChecks(_po);
            var counter = OutputCounter;
            bool canQuickRelease = counter == null && !string.IsNullOrWhiteSpace(Options.Variable) &&
                PitStopSerialParserService.BuildReleaseBases(_serial, width).Count > 0;
            bool isManuallyReleased = _isManuallyReleased && _confirmedCounter != null && counter != null;
            string effectiveFirstCode = _confirmedCounter != null && counter != null
                ? counter.FirstCode
                : AddOutputPrefix(_serial.FirstCode);
            string effectiveLastCode = _confirmedCounter != null && counter != null
                ? counter.LastCode
                : AddOutputPrefix(_serial.LastCode);
            string details = counter == null ? _ocrSerial ?? _ocrBody ?? _ocrInstructions :
                counter.BuildTemplate(Options.Variable, _startPage, AllowPageCountToken);
            _view.Display(new PitStopFloatingDisplayModel
            {
                SourceLabel = "屏幕裁片 · 人工确认",
                FileName = "屏幕裁片 · 人工确认",
                StatusMessage = string.IsNullOrEmpty(screenSummary.PriorityMismatchMessage)
                    ? "可手动复制已核对结果。"
                    : screenSummary.PriorityMismatchMessage,
                DetailPreview = details,
                PageNumber = 0,
                TotalPages = 0,
                PoStatus = screenSummary.EffectiveStatus,
                PoBadgeText = screenSummary.BadgeText,
                HidePoBadge = !screenSummary.HasAny,
                HasDocument = true,
                CanCopyFirst = _serial.CopyableFirstCode != null,
                CanCopyTemplate = counter != null && !string.IsNullOrWhiteSpace(Options.Variable),
                CanCopyPo = _po.InstructionValues.Count == 1,
                CanQuickRelease = canQuickRelease,
                IsManuallyReleased = isManuallyReleased,
                DetectedPrefix = DisplayPrefixText,
                ActiveOutputPrefix = EffectiveOutputPrefix,
                ShowPrefixToggle = HasPrefixOption && (_serial.CopyableFirstCode != null || counter != null || canQuickRelease),
                SerialPrefixEnabled = SerialPrefixEnabled,
                SkipVerifySerialPrefix = Options.SkipVerifySerialPrefix,
                IsCustomPrefix = !string.IsNullOrEmpty(_customOutputPrefix),
                FirstCode = effectiveFirstCode,
                LastCode = effectiveLastCode,
                Counter = counter,
                CopiesPerNumber = _serial.CopiesPerNumber,
                StartPage = _startPage
            });
            UpdateWatchTimerState();
        }

        private static Image RenderPreview(string path, int page)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete))
            using (var document = PdfiumViewer.PdfDocument.Load(stream))
            {
                SizeF size = document.PageSizes[page - 1];
                float scale = 980f / Math.Max(size.Width, size.Height);
                return document.Render(page - 1, Math.Max(1, (int)(size.Width * scale)),
                    Math.Max(1, (int)(size.Height * scale)), PdfiumViewer.PdfRenderFlags.Annotations);
            }
        }

        private IReadOnlyList<PitStopSerialCounter> BuildQuickReleaseOptions(int safeWidth, out IReadOnlyList<string> labels)
        {
            labels = null;
            var rawBases = PitStopSerialParserService.BuildReleaseBases(_serial, safeWidth);
            if (_bodySerialCheck?.HasMismatch != true)
                return rawBases;

            var refCounter = _serial?.Selected ?? rawBases.FirstOrDefault();
            var bodyCounter = PitStopSerialParserService.BuildCounterFromBodyCode(
                _bodySerialCheck.BodyCode, refCounter, safeWidth);
            if (bodyCounter == null)
                return rawBases;

            var ordered = new List<PitStopSerialCounter>();
            var labelList = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            string outputPrefix = EffectiveOutputPrefix;

            void AddOption(PitStopSerialCounter item, string label)
            {
                if (item == null)
                    return;
                string key = $"{item.Prefix}\u0001{item.Suffix}\u0001{item.Width}\u0001{item.Start}";
                if (seen.Add(key))
                {
                    ordered.Add(item);
                    labelList.Add(label);
                }
            }

            string FormatHighlighted(PitStopSerialCounter item)
            {
                string num = item.IsUnpadded
                    ? item.Start.ToString(CultureInfo.InvariantCulture)
                    : item.Start.ToString(CultureInfo.InvariantCulture).PadLeft(item.Width, '0');
                return $"{outputPrefix}{item.Prefix}[{num}]{item.Suffix}";
            }

            if (refCounter != null)
            {
                AddOption(refCounter, $"说明区 · {refCounter.FirstCode.Length}位 · {FormatHighlighted(refCounter)}");
            }
            AddOption(bodyCounter, $"正文实印 · {bodyCounter.FirstCode.Length}位 · {FormatHighlighted(bodyCounter)}");
            foreach (var item in rawBases)
            {
                AddOption(item, $"说明区 · {item.Width}位变化 · {FormatHighlighted(item)}");
            }

            labels = labelList;
            return ordered;
        }

        private void QuickRelease()
        {
            if (_serial == null)
                return;

            bool wasBodySerialMismatch = HasUnresolvedBodySerialMismatch;
            int safeWidth = Options.TailWidth >= 3 && Options.TailWidth <= 6 ? Options.TailWidth : 4;
            var bases = BuildQuickReleaseOptions(safeWidth, out var baseLabels);
            if (bases.Count == 0)
                return;

            var request = new PitStopQuickReleaseRequest
            {
                Bases = bases,
                BaseLabels = baseLabels,
                ActiveOutputPrefix = EffectiveOutputPrefix,
                CopiesPerNumber = Math.Max(1, _serial.CopiesPerNumber),
                OrderQuantity = _lastOrderQuantity,
                Variable = Options.Variable,
                StartPage = _startPage,
                Reason = CurrentSerialWarning
            };

            PitStopSerialCounter released;
            if (QuickReleasePrompt != null)
            {
                released = QuickReleasePrompt(request);
            }
            else
            {
                using (var form = new PitStopQuickReleaseForm(request))
                {
                    released = form.ShowDialog(_view) == DialogResult.OK ? form.ReleasedCounter : null;
                    _view.EnsureTopMost();
                }
            }

            if (released == null)
                return;

            _confirmedCounter = released;
            _isManuallyReleased = true;
            _confirmedPreflightDialog = IntPtr.Zero;
            if (_page != null)
                RefreshAnalysis();
            else
                RefreshScreenAnalysis();

            string displayLast = OutputCounter?.LastCode ?? released.LastCode;
            _view.ShowStatus($"已按首码放行 {released.Count} 号（止码 {displayLast}）。");

            // 若因上下首码歧义暂缓了自动标色，确认放行后立刻补标画布上的正文占位码为专色 PitStop
            if (wasBodySerialMismatch && _page != null && Options.AutoTagFirstCodeColor &&
                !_firstCodeTagged && CanRecolorCurrentFirstCode())
            {
                PendingPostReleaseRecolorTask = RecolorAfterQuickReleaseAsync(released.Count, displayLast);
            }
        }

        private async Task RecolorAfterQuickReleaseAsync(long releasedCount, string displayLast)
        {
            var token = BeginWork();
            try
            {
                bool ok = await RecolorFirstCodeAsync(isAuto: true, reopenInAcrobatIfWasOpen: true, token);
                if (ok && !_disposed && string.IsNullOrWhiteSpace(CurrentPriorityWarning))
                {
                    string taggedText = _firstCodeTaggedText ?? PureFirstCodeForColoring;
                    _view.ShowStatus($"✓ 已放行 {releasedCount} 号（止码 {displayLast}），已将正文「{taggedText}」标为专色 {PitStopFirstCodeColorService.SpotColorName}");
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                LogHelper.Error("PitStop 放行后自动标色失败。", ex);
            }
        }

        private void ConfirmJob()
        {
            if (_serial == null)
                return;
            int safeWidth = Options.TailWidth >= 3 && Options.TailWidth <= 6 ? Options.TailWidth : 4;
            var seed = new List<PitStopSerialCounter>();
            if (_confirmedCounter != null)
                seed.Add(_confirmedCounter);
            if (_serial.Selected != null)
                seed.Add(_serial.Selected);
            if (_bodySerialCheck?.HasMismatch == true)
            {
                var bodyCounter = PitStopSerialParserService.BuildCounterFromBodyCode(
                    _bodySerialCheck.BodyCode, _serial.Selected, safeWidth);
                if (bodyCounter != null)
                    seed.Add(bodyCounter);
            }
            var choices = seed.Concat(_serial.Suggestions).Concat(_serial.Candidates).Distinct().ToArray();
            using (var form = new PitStopJobConfirmationForm(choices, _confirmedCounter ?? _serial.Selected,
                _startPage, _mappingConfirmed, EffectiveOutputPrefix, DetectedPrefix))
            {
                if (form.ShowDialog(_view) != DialogResult.OK)
                {
                    _view.EnsureTopMost();
                    return;
                }
                _view.EnsureTopMost();
                _confirmedCounter = form.Counter;
                _isManuallyReleased = _confirmedCounter != null && (_serial.Selected == null || _bodySerialCheck?.HasMismatch == true);
                _startPage = form.FirstPage;
                _mappingConfirmed = form.MappingConfirmed;
                _confirmedPreflightDialog = IntPtr.Zero;
                ApplyConfirmedPrefix(form.OutputPrefix);
                if (_page != null)
                    RefreshAnalysis();
                else
                    RefreshScreenAnalysis();
            }
        }

        private void EditOptions()
        {
            using (var form = new PitStopSerialSettingsForm(Options, _originalBackupPath, _taggedWorkCopyPath))
            {
                if (form.ShowDialog(_view) != DialogResult.OK)
                {
                    _view.EnsureTopMost();
                    return;
                }
                _view.EnsureTopMost();
                ApplyOptions(form.ReadOptions(Options));
                _view.ShowStatus("设置已更新。");
            }
        }

        internal void ApplyOptions(PitStopSerialOptions updated)
        {
            var previous = Options;
            bool countingChanged = previous.TailWidth != updated.TailWidth || previous.SmartDiff != updated.SmartDiff;
            bool presetChanged = !previous.HasSameActionPreset(updated);
            bool excelColumnsChanged =
                !string.Equals(previous.ExcelFileNameColumns ?? "", updated.ExcelFileNameColumns ?? "", StringComparison.Ordinal) ||
                !string.Equals(previous.ExcelSerialRangeColumns ?? "", updated.ExcelSerialRangeColumns ?? "", StringComparison.Ordinal) ||
                !string.Equals(previous.ExcelSpecColumns ?? "", updated.ExcelSpecColumns ?? "", StringComparison.Ordinal) ||
                !string.Equals(previous.ExcelQuantityColumns ?? "", updated.ExcelQuantityColumns ?? "", StringComparison.Ordinal);
            _saveOptions(updated);
            if (countingChanged)
            {
                _confirmedCounter = null;
                _isManuallyReleased = false;
            }
            if (countingChanged || presetChanged)
                _mappingConfirmed = false;
            if (countingChanged || presetChanged || (previous.ActionVerified && !updated.ActionVerified))
                _confirmedPreflightDialog = IntPtr.Zero;

            if (excelColumnsChanged && _excelWorkbook != null && File.Exists(_excelWorkbook.FilePath))
            {
                LoadExcelWorkbook(_excelWorkbook.FilePath, preserveProgressIfSameFile: true);
            }
            else if (countingChanged || presetChanged)
            {
                if (_page != null)
                    RefreshAnalysis();
                else if (HasReviewedOcr)
                    RefreshScreenAnalysis();
            }
            UpdateWatchTimerState();
        }

        private string DetectedPrefix => _serial?.DetectedPrefix;

        private bool IsDetectedPrefixActive =>
            !string.IsNullOrEmpty(DetectedPrefix) && (_jobPrefixOverride ?? _jobDefaultPrefix);

        private string EffectiveOutputPrefix =>
            !string.IsNullOrEmpty(_customOutputPrefix)
                ? _customOutputPrefix
                : (IsDetectedPrefixActive ? DetectedPrefix : "");

        private bool HasPrefixOption =>
            !string.IsNullOrEmpty(_customOutputPrefix) || !string.IsNullOrEmpty(DetectedPrefix);

        private string DisplayPrefixText =>
            !string.IsNullOrEmpty(_customOutputPrefix) ? _customOutputPrefix : (DetectedPrefix ?? "");

        private bool SerialPrefixEnabled => !string.IsNullOrEmpty(EffectiveOutputPrefix);

        private void ApplyConfirmedPrefix(string prefix)
        {
            string value = prefix ?? "";
            if (string.IsNullOrEmpty(value))
            {
                _customOutputPrefix = null;
                if (!string.IsNullOrEmpty(DetectedPrefix))
                {
                    _jobPrefixOverride = false;
                    _jobDefaultPrefix = false;
                    AppSettings.UpdatePitStopSerialOptions(options => options.IncludeDetectedPrefix = false);
                }
                return;
            }

            if (!string.IsNullOrEmpty(DetectedPrefix) &&
                string.Equals(value, DetectedPrefix, StringComparison.Ordinal))
            {
                _customOutputPrefix = null;
                _jobPrefixOverride = true;
                _jobDefaultPrefix = true;
                AppSettings.UpdatePitStopSerialOptions(options => options.IncludeDetectedPrefix = true);
                return;
            }

            _customOutputPrefix = value;
        }

        private void ToggleSkipVerifySerialPrefix()
        {
            bool next = !Options.SkipVerifySerialPrefix;
            AppSettings.UpdatePitStopSerialOptions(options => options.SkipVerifySerialPrefix = next);
            _lastAlertedFinishedSignature = null;
            if (_page != null)
                RefreshAnalysis();
            else if (HasReviewedOcr)
                RefreshScreenAnalysis();

            _view.ShowStatus(next
                ? "已开启「免查前缀」：保存核对首尾流水号时仅校验纯号码，不再检查前缀"
                : "已关闭「免查前缀」：保存核对首尾流水号时将恢复校验前缀");
        }

        private void ToggleSerialPrefix()
        {
            if (_serial?.CopyableFirstCode == null && OutputCounter == null)
                return;

            if (!string.IsNullOrEmpty(_customOutputPrefix))
            {
                _customOutputPrefix = null;
                if (!string.IsNullOrEmpty(DetectedPrefix))
                {
                    _jobPrefixOverride = false;
                    _jobDefaultPrefix = false;
                    AppSettings.UpdatePitStopSerialOptions(options => options.IncludeDetectedPrefix = false);
                }
            }
            else if (!string.IsNullOrEmpty(DetectedPrefix))
            {
                bool nextEnabled = !IsDetectedPrefixActive;
                _jobPrefixOverride = nextEnabled;
                _jobDefaultPrefix = nextEnabled;
                AppSettings.UpdatePitStopSerialOptions(options => options.IncludeDetectedPrefix = nextEnabled);
            }
            else
            {
                return;
            }

            if (_page == null)
                RefreshScreenAnalysis();
            else
                RefreshAnalysis();
            SyncFirstCodeColorView();
            if (_page != null && _firstCodeTagged && _firstCodeTaggedWithPrefix != SerialPrefixEnabled)
            {
                _view.ShowStatus(SerialPrefixEnabled
                    ? "前缀已开启，点「重标」可连同前缀一起标为专色 PitStop"
                    : "前缀已关闭，点「重标」可仅将首码标为专色 PitStop（保留前缀原色）");
            }
            _ = SyncConfirmedPreflightPrefixAsync();
        }

        private async Task PasteFirstAsync(CancellationToken token)
        {
            if (!EnsureLinkedDocumentOpen())
                return;
            if (_pausedOnOtherAcrobatTab)
            {
                _view.SetOtherTabPaused(true, OtherTabPausedMessage);
                return;
            }
            if (_autoFillInProgress)
            {
                _view.ShowStatus("正在结束上一次自动填写，请稍后再填变量。");
                return;
            }
            string code = OutputTemplate;
            if (string.IsNullOrWhiteSpace(code))
                return;

            // 优先检测是否打开了「Enfocus 智能预检」变量弹窗；有则按变量名一键全填，无则回退到原输入框粘贴字段。
            var source = _link;
            var smartValues = BuildSmartPreflightValues();
            IntPtr dialog = PitStopSmartPreflightFillService.TryFindActiveVariableDialog(source?.AcrobatPid);
            if (dialog != IntPtr.Zero && smartValues != null)
            {
                _pasteInProgress = true;
                try
                {
                    var verified = source == null ? null : await _resolver.RequestForEditorAsync(source, dialog, token);
                    if (source != null && !AcrobatActiveFileResolver.MatchesLinkedDocument(source, verified, requireSamePage: false))
                    {
                        _view.ShowStatus("无法核对智能预检弹窗所属稿件，请切回原 PDF 重新直读。");
                        return;
                    }
                    var fillResult = await Task.Run(
                        () => PitStopSmartPreflightFillService.FillDialog(dialog, smartValues,
                            () => source == null || _resolver.IsEditorContextCurrent(verified, dialog, requireSamePage: false),
                            token), token);
                    if (token.IsCancellationRequested)
                        return;

                    if (fillResult.Status == PitStopSmartPreflightFillStatus.Filled ||
                        fillResult.Status == PitStopSmartPreflightFillStatus.PartialFailed)
                    {
                        _confirmedPreflightDialog = source != null && fillResult.Status == PitStopSmartPreflightFillStatus.Filled
                            ? dialog : IntPtr.Zero;
                        string filledNames = string.Join("、", fillResult.FilledLabels);
                        _view.ShowStatus(fillResult.Status == PitStopSmartPreflightFillStatus.Filled
                            ? $"已填写智能预检：{filledNames}。"
                            : $"已填写：{filledNames}（部分未写入）。");
                        return;
                    }
                    if (fillResult.Status == PitStopSmartPreflightFillStatus.NoMatchingVariables)
                    {
                        _view.ShowStatus("智能预检弹窗中未找到匹配的变量名。");
                        return;
                    }
                    if (fillResult.Status != PitStopSmartPreflightFillStatus.NotVariableDialog)
                    {
                        _view.ShowStatus("智能预检输入位置已变化，请核对弹窗后重试。");
                        return;
                    }
                }
                finally
                {
                    _pasteInProgress = false;
                }
            }

            var target = PitStopFirstCodePasteService.CaptureFocus();
            if (target.Focus == IntPtr.Zero)
            {
                _view.ShowStatus("请先把光标放进 PitStop 输入框。");
                return;
            }

            _pasteInProgress = true;
            var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            bool disposeDeadlineInFinally = true;
            try
            {
                var verified = source == null ? null : await _resolver.RequestForEditorAsync(source, target.Foreground, token);
                if (source != null && !AcrobatActiveFileResolver.MatchesLinkedDocument(source, verified, requireSamePage: false))
                {
                    _view.ShowStatus("无法核对输入框所属稿件，请切回原 PDF 重新直读。");
                    return;
                }

                var operation = Task.Run(() => PitStopFirstCodePasteService.Paste(code, target, source,
                    () => _resolver.IsEditorContextCurrent(verified, target.Foreground, requireSamePage: false), deadline.Token));
                if (await Task.WhenAny(operation, Task.Delay(1000, token)) != operation)
                {
                    deadline.Cancel();
                    disposeDeadlineInFinally = false;
                    // 超时后不再死等阻塞的 Win32/UIA 调用，也避免后续结果覆盖超时提示；后台结束后释放令牌源。
                    _ = operation.ContinueWith(t =>
                    {
                        _ = t.Exception;
                        deadline.Dispose();
                    }, TaskScheduler.Default);
                    if (!token.IsCancellationRequested)
                        _view.ShowStatus("PitStop 响应超时，请检查输入框。");
                    return;
                }

                var result = await operation;
                if (token.IsCancellationRequested)
                    return;

                _view.ShowStatus(result switch
                {
                    PitStopPasteResult.Pasted => "字段已粘贴到 PitStop。",
                    PitStopPasteResult.NoEditor => "请先把光标放进 PitStop 输入框。",
                    PitStopPasteResult.TargetChanged => "输入位置已变化，请确认后再粘贴。",
                    PitStopPasteResult.SelectionUnavailable => "无法确认输入位置，可用「复制字段」。",
                    PitStopPasteResult.AccessDenied => "权限不一致导致无法写入，请统一以普通或管理员权限运行。",
                    _ => "无法确认粘贴结果，请检查输入框。"
                });
            }
            catch (OperationCanceledException) when (deadline.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (!token.IsCancellationRequested)
                {
                    LogHelper.Error("PitStop 首码粘贴失败。", error);
                    _view.ShowStatus("无法确认粘贴结果，请检查输入框。");
                }
            }
            finally
            {
                if (disposeDeadlineInFinally)
                    deadline.Dispose();
                _pasteInProgress = false;
            }
        }

        private async Task CopyAsync(PitStopHelperCommand command, CancellationToken token, bool requireFreshLink)
        {
            if (!EnsureLinkedDocumentOpen())
                return;
            if (_serial == null)
                return;

            string text = command == PitStopHelperCommand.CopyFirst ? OutputFirstCode :
                command == PitStopHelperCommand.CopyPo ? _po?.InstructionValues.SingleOrDefault() :
                OutputTemplate;
            if (string.IsNullOrWhiteSpace(text))
                return;

            for (int attempt = 0; attempt < 4; attempt++)
            {
                // 仅自动复制校验 Acrobat 实时状态与磁盘版本；操作员手动点击按钮时允许在删除标注/裁切成品/切换页面后直接复制已读结果。
                if (requireFreshLink)
                {
                    if (_page != null && !await CheckDiskVersionAsync(token))
                        return;
                    if (_link != null && !SameLink(_link, await _resolver.RequestAsync(token)))
                    {
                        ClearDocument();
                        _view.Display(null, "Acrobat 文档状态已改变，请重新直读。", "", 0, 0);
                        return;
                    }

                    if (_link != null && !await CheckDiskVersionAsync(token))
                        return;
                    token.ThrowIfCancellationRequested();
                    if (_isPaused() || (_link != null && !_resolver.IsStillForeground(_link)))
                    {
                        _view.ShowStatus("前台窗口已切换或工具箱正在确认操作，请关闭对话框并重新直读。");
                        return;
                    }
                }
                else
                {
                    token.ThrowIfCancellationRequested();
                }

                try
                {
                    Clipboard.SetDataObject(text, true, 0, 0);
                    _view.ShowStatus("已复制到剪贴板。");
                    return;
                }
                catch (ExternalException)
                {
                    if (attempt < 3)
                        await Task.Delay(40 * (attempt + 1), token);
                }
            }
            _view.ShowStatus("剪贴板暂被占用，内容未更新。");
        }

        private string OutputFirstCode => AddOutputPrefix(_serial?.CopyableFirstCode);

        private bool AllowPageCountToken => (_serial?.CopiesPerNumber ?? 1) <= 1;

        private string OutputTemplate => string.IsNullOrWhiteSpace(Options.Variable)
            ? null
            : OutputCounter?.BuildTemplate(Options.Variable, _startPage, AllowPageCountToken);

        private PitStopSerialCounter OutputCounter
        {
            get
            {
                var counter = _confirmedCounter ?? (HasUnresolvedBodySerialMismatch ? null : _serial?.Selected);
                string prefix = EffectiveOutputPrefix;
                if (counter == null || string.IsNullOrEmpty(prefix))
                    return counter;

                // 只给最终输出加前缀，保留识别到的号段、编号宽度、不补零标记和页码偏移。
                return new PitStopSerialCounter(prefix + counter.Prefix,
                    counter.Suffix, counter.Width, counter.Start, counter.End, counter.IsUnpadded);
            }
        }

        private string AddOutputPrefix(string code) => string.IsNullOrEmpty(code) ? code : EffectiveOutputPrefix + code;

        private sealed class CrossCheckSummary
        {
            public bool HasAny { get; set; }
            public PitStopPoStatus EffectiveStatus { get; set; } = PitStopPoStatus.NotDetected;
            public string BadgeText { get; set; }
            public string StatusMessage { get; set; } = "";
            public string PriorityMismatchMessage { get; set; }
            public string DetailsText { get; set; } = "";
        }

        private static string ShortFieldLabel(string fieldName) => fieldName switch
        {
            "生产日期" => "日期",
            _ => fieldName ?? ""
        };

        private static CrossCheckSummary SummarizeCrossChecks(PitStopPoResult po, bool confirmedManually = false)
        {
            var summary = new CrossCheckSummary();
            var items = CollectCrossCheckItems(po);
            if (items.Count == 0)
                return summary;

            summary.HasAny = true;
            var detailLines = new List<string>(items.Count);
            foreach (var item in items)
            {
                string bodyText = item.BodyValues.Count > 0 ? string.Join(" / ", item.BodyValues) : "未检出";
                string instText = item.InstructionValues.Count > 0 ? string.Join(" / ", item.InstructionValues) : "未检出";
                detailLines.Add(items.Count == 1 && item.FieldName == "PO"
                    ? $"正文 {string.Join(" / ", item.BodyValues)}　说明 {string.Join(" / ", item.InstructionValues)}"
                    : $"{item.FieldName}：正文 {bodyText}　说明 {instText}");
            }
            summary.DetailsText = string.Join("\n", detailLines);

            if (confirmedManually)
            {
                summary.EffectiveStatus = PitStopPoStatus.Consistent;
                summary.BadgeText = "已人工核对";
                var confirmedParts = items.Select(i =>
                {
                    string val = i.InstructionValues.Count > 0 ? i.InstructionValues[0]
                        : (i.BodyValues.Count > 0 ? i.BodyValues[0] : "已确认");
                    return $"{ShortFieldLabel(i.FieldName)} {val}";
                });
                summary.StatusMessage = "固定信息已人工确认放行（" + string.Join(" · ", confirmedParts) + "）";
                summary.PriorityMismatchMessage = null;
                return summary;
            }

            var mismatches = items.Where(i => i.Status == PitStopPoStatus.Mismatch).ToList();
            if (mismatches.Count > 0)
            {
                summary.EffectiveStatus = PitStopPoStatus.Mismatch;
                summary.BadgeText = mismatches.Count == 1 ? $"{ShortFieldLabel(mismatches[0].FieldName)} 冲突" : "多项冲突";
                string msg = string.Join("；", mismatches.Select(m =>
                    $"{m.FieldName}冲突：正文 {m.BodyValues[0]} ≠ 说明 {m.InstructionValues[0]}"));
                summary.StatusMessage = msg;
                summary.PriorityMismatchMessage = msg;
                return summary;
            }

            var reviews = items.Where(i => i.Status == PitStopPoStatus.NeedsReview).ToList();
            if (reviews.Count > 0)
            {
                summary.EffectiveStatus = PitStopPoStatus.NeedsReview;
                if (items.Count == 1 && items[0].FieldName == "PO")
                {
                    summary.BadgeText = null;
                    summary.StatusMessage = items[0].InstructionValues.Count == 1 && items[0].BodyValues.Count == 0
                        ? $"检出 PO：{items[0].InstructionValues[0]}，请点「框选 PO」核对"
                        : "检出 PO，请点「框选 PO」核对双区";
                }
                else
                {
                    summary.BadgeText = reviews.Count == 1 ? $"{ShortFieldLabel(reviews[0].FieldName)}待核对" : "信息待核对";
                    var first = reviews[0];
                    summary.StatusMessage = first.InstructionValues.Count == 1 && first.BodyValues.Count == 0
                        ? $"检出{first.FieldName}：{first.InstructionValues[0]}，请点「框选 PO」核对"
                        : $"检出{first.FieldName}，请点「框选 PO」核对双区";
                }
                return summary;
            }

            var singles = items.Where(i => i.Status == PitStopPoStatus.SingleSideOnly).ToList();
            if (singles.Count > 0)
            {
                summary.EffectiveStatus = PitStopPoStatus.SingleSideOnly;
                if (items.Count == 1 && items[0].FieldName == "PO")
                {
                    summary.BadgeText = null;
                    summary.StatusMessage = items[0].BodyValues.Count == 1
                        ? $"仅正文检出 PO：{items[0].BodyValues[0]}，请核对说明区"
                        : $"仅说明区检出 PO：{items[0].InstructionValues[0]}，请核对正文";
                }
                else
                {
                    summary.BadgeText = singles.Count == 1 ? $"单侧{ShortFieldLabel(singles[0].FieldName)}" : "部分单侧";
                    summary.StatusMessage = string.Join("；", singles.Select(s =>
                        s.BodyValues.Count == 1
                            ? $"仅正文检出{s.FieldName}：{s.BodyValues[0]}，请核对说明区"
                            : $"仅说明区检出{s.FieldName}：{s.InstructionValues[0]}，请核对正文"));
                }
                return summary;
            }

            summary.EffectiveStatus = PitStopPoStatus.Consistent;
            if (items.Count == 1)
            {
                string singleLabel = ShortFieldLabel(items[0].FieldName);
                summary.BadgeText = items[0].FieldName == "PO" ? null : $"{singleLabel}一致";
                summary.StatusMessage = $"{items[0].FieldName} 一致：{items[0].InstructionValues[0]}";
            }
            else
            {
                summary.BadgeText = $"{items.Count}项一致";
                summary.StatusMessage = "一致：" + string.Join(" · ", items.Select(i =>
                    $"{ShortFieldLabel(i.FieldName)} {i.InstructionValues[0]}"));
            }
            return summary;
        }

        private static string EnsureVerifyPrefix(string code, string activeOutputPrefix, string productBodyPrefix)
        {
            if (string.IsNullOrWhiteSpace(code) || !string.IsNullOrEmpty(activeOutputPrefix) || string.IsNullOrEmpty(productBodyPrefix))
                return code;

            string trimmedCode = code.Trim();
            string trimmedPrefix = productBodyPrefix.Trim();
            return trimmedCode.StartsWith(trimmedPrefix, StringComparison.OrdinalIgnoreCase)
                ? trimmedCode
                : productBodyPrefix + trimmedCode;
        }

        private static string StripVerifyPrefix(string code, string activeOutputPrefix, string productBodyPrefix)
        {
            if (string.IsNullOrWhiteSpace(code))
                return code;

            string trimmedCode = code.Trim();
            foreach (string rawPrefix in new[] { activeOutputPrefix, productBodyPrefix })
            {
                if (string.IsNullOrWhiteSpace(rawPrefix))
                    continue;
                string trimmedPrefix = rawPrefix.Trim();
                if (trimmedCode.Length > trimmedPrefix.Length &&
                    trimmedCode.StartsWith(trimmedPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    return trimmedCode.Substring(trimmedPrefix.Length).TrimStart();
                }
            }
            return trimmedCode;
        }

        private async Task<bool> CheckDiskVersionAsync(CancellationToken token)
        {
            string path = _path;
            var version = await Task.Run(() => PitStopPdfFileIdentity.Read(path), token);
            token.ThrowIfCancellationRequested();
            if (_fileVersion == version)
                return true;

            ClearDocument();
            _view.Display(null, "PDF 已经变更，请重新读取。", "", 0, 0);
            return false;
        }

        private static bool SameLink(AcrobatActiveDocState previous, AcrobatActiveDocState current) =>
            current?.CanReadSavedPage == true && current.SessionId == previous.SessionId &&
            current.WindowHandle == previous.WindowHandle && current.PageNumber == previous.PageNumber &&
            current.TotalPages == previous.TotalPages && current.Seq > previous.Seq &&
            string.Equals(current.NormalizedFilePath, previous.NormalizedFilePath, StringComparison.OrdinalIgnoreCase);

        internal PitStopSmartPreflightValues BuildSmartPreflightValues()
        {
            var counter = OutputCounter;
            string template = OutputTemplate;
            if (counter == null || string.IsNullOrWhiteSpace(template))
                return null;

            string placeholderCode = !string.IsNullOrWhiteSpace(_canvasPlaceholderCode)
                ? _canvasPlaceholderCode
                : (_confirmedCounter != null && _bodySerialCheck?.HasMismatch == true
                    ? _bodySerialCheck.BodyCode
                    : null);
            var productStyle = VerifiedProductSerialStyle(
                _productStyle, _serial?.FirstCode, _serial?.LastCode, counter.FirstCode, placeholderCode);
            string fontSizePt = productStyle?.FontSizePt.HasValue == true
                ? productStyle.FontSizePt.Value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
                : null;
            string finishedWidthMm = _targetSize.HasValue
                ? _targetSize.Value.Width.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
                : null;
            string finishedHeightMm = _targetSize.HasValue
                ? _targetSize.Value.Height.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
                : null;
            return new PitStopSmartPreflightValues
            {
                TemplateText = template,
                FirstCode = _confirmedCounter != null ? counter.FirstCode : (OutputFirstCode ?? counter.FirstCode),
                LastCode = _confirmedCounter != null ? counter.LastCode : (AddOutputPrefix(_serial?.LastCode) ?? counter.LastCode),
                PageCount = counter.Count,
                TotalPieces = counter.Count * Math.Max(1, _serial?.CopiesPerNumber ?? 1),
                Width = counter.Width,
                Offset = counter.GetOffset(_startPage),
                FontSizePt = fontSizePt,
                FontName = productStyle?.FontName,
                FinishedWidthMm = finishedWidthMm,
                FinishedHeightMm = finishedHeightMm
            };
        }

        internal static PitStopSerialStyleInfo VerifiedProductSerialStyle(PitStopSerialStyleInfo style, string firstCode,
            string lastCode, string activeFirstCode = null, string placeholderCanvasCode = null)
        {
            if (style?.IsFromProductArea != true || style.IsOutlinedOrMissing || string.IsNullOrWhiteSpace(style.MatchedText))
                return null;

            string matched = style.MatchedText.Trim();
            foreach (string candidate in new[] { firstCode, lastCode, activeFirstCode, placeholderCanvasCode })
            {
                if (string.IsNullOrWhiteSpace(candidate))
                    continue;
                string clean = candidate.Trim();
                if (string.Equals(matched, clean, StringComparison.OrdinalIgnoreCase) ||
                    matched.IndexOf(clean, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    clean.IndexOf(matched, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return style;
                }
            }
            return null;
        }

        private void UpdateWatchTimerState()
        {
            if (_disposed)
                return;
            bool shouldWatch = _link != null ||
                IsUsingTaggedWorkCopy ||
                _watchExternalFileClose ||
                (_page != null && (_targetSize.HasValue || HasPageCountWatchTarget || HasExpectedSerialBounds));
            if (shouldWatch)
                _linkWatchTimer.Start();
            else
                _linkWatchTimer.Stop();
        }

        private DateTime NowUtc => (UtcNowProvider ?? (() => DateTime.UtcNow))();

        private void BeginWatchingExternalFileClose()
        {
            if (_disposed)
                return;
            DateTime now = NowUtc;
            _watchExternalFileClose = true;
            _observedExternalFileOpen = false;
            _externalFileUnlockedTicks = 0;
            _externalFileWatchStartedUtc = now;
            // 前 2 秒不抢磁盘文件写锁、不做磁盘复核，避免拖慢大文件打开；
            // 但零抢锁的 MyAcroPlugin.api 实时快照立即开始观察，确保秒关也能抓到打开/关闭。
            _externalFileWatchReadyUtc = now.AddSeconds(2.0);
            UpdateWatchTimerState();
        }

        private bool? ProbeDocumentStillOpenInAcrobat(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return false;

            if (IsDocumentOpenInAcrobatProbe != null)
                return IsDocumentOpenInAcrobatProbe(path);

            // 单元测试注入了自定义检测但未注入 COM 探针时，避免误连宿主机真实 Acrobat 进程
            if (_hasCustomLinkCloseCheck || CheckExternalBridgeState != null ||
                IsExternalFileLocked != null || HasExternalDocumentView != null)
                return null;

            DateTime now = NowUtc;
            if (string.Equals(_cachedOpenCheckPath, path, StringComparison.OrdinalIgnoreCase) &&
                now - _cachedOpenCheckUtc < TimeSpan.FromSeconds(2.0))
            {
                return _cachedOpenCheckResult;
            }

            bool? open = PitStopAcrobatMonitorTransferService.IsDocumentOpenInAcrobat(path);
            _cachedOpenCheckPath = path;
            _cachedOpenCheckResult = open;
            _cachedOpenCheckUtc = now;
            return open;
        }

        private void ApplyOtherTabPaused(bool paused)
        {
            if (_disposed || _view.IsDisposed)
                return;
            _pausedOnOtherAcrobatTab = paused;
            _view.SetOtherTabPaused(paused, OtherTabPausedMessage);
        }

        private (bool? IsOpen, bool OnOtherTab) EvaluateExternalDocumentOpen(string path, bool allowFileLockCheck)
        {
            // 测试若仅注入了 IsExternalFileLocked 且未注入桥接/视图检测，沿用直接文件锁判定以兼容旧测试。
            if (IsExternalFileLocked != null && CheckExternalBridgeState == null && HasExternalDocumentView == null && IsDocumentOpenInAcrobatProbe == null)
                return (IsExternalFileLocked(path), false);

            var bridgeChecker = CheckExternalBridgeState ?? _resolver.CheckExternalDocumentState;
            var viewChecker = HasExternalDocumentView ?? _resolver.HasAnyAcrobatDocumentView;
            var lockChecker = IsExternalFileLocked ?? DefaultIsFileLockedByAnotherProcess;

            var bridge = bridgeChecker(path);
            switch (bridge.State)
            {
                case ExternalDocumentBridgeState.OpenActive:
                    return (true, false);

                case ExternalDocumentBridgeState.NoActiveDoc:
                    // 只要文件本身仍被 Acrobat 独占锁定，说明文档绝未关闭（避免快照延迟或弹窗瞬间误清当前稿）
                    if (allowFileLockCheck && lockChecker(path))
                        return (true, false);
                    // 插件明确回报 Acrobat 中已无任何打开文档：若刚打开尚在 2 秒启动期内且还没见过它打开，暂不误判；
                    // 一旦曾经观察到打开，或已超过启动期且无文件锁，立即判定已关闭。
                    return ((!_observedExternalFileOpen && !allowFileLockCheck) ? (bool?)null : false, false);

                case ExternalDocumentBridgeState.OtherDocActive:
                    string targetName = Path.GetFileName(path);
                    string activeName = string.IsNullOrWhiteSpace(bridge.ActiveFilePath)
                        ? null
                        : Path.GetFileName(bridge.ActiveFilePath);
                    bool sameNameAsActive = !string.IsNullOrEmpty(targetName) &&
                        string.Equals(targetName, activeName, StringComparison.OrdinalIgnoreCase);

                    if (!allowFileLockCheck)
                    {
                        if (!_observedExternalFileOpen || sameNameAsActive)
                            return (null, false);
                        // 2 秒静默期内已见过工作副本打开、且当前已切到不同名 PDF：先查 COM / 视图窗口确认是否仍在后台开着
                        bool? comOpenEarly = ProbeDocumentStillOpenInAcrobat(path);
                        if (comOpenEarly.HasValue)
                            return (comOpenEarly.Value, comOpenEarly.Value);
                        bool viewOpenEarly = viewChecker(path);
                        return (viewOpenEarly, viewOpenEarly);
                    }

                    // Acrobat 切到了另一份不同的 PDF：
                    // 1) 若工作副本本身仍被独占锁定，说明还在后台标签页开着 -> 保留信息并切走暂挂防串稿；
                    // 2) 通过 Acrobat COM 打开列表精准确认原文件是否仍在后台标签页（兼容小文件不加锁及新版 Acrobat UI）；
                    // 3) 若 COM 不可用，同名时无锁即视为已关，不同名时回退查视图窗口。
                    if (lockChecker(path))
                        return (true, true);
                    bool? comOpen = ProbeDocumentStillOpenInAcrobat(path);
                    if (comOpen.HasValue)
                        return (comOpen.Value, comOpen.Value);
                    if (sameNameAsActive)
                        return (false, false);
                    bool viewOpen = viewChecker(path);
                    return (viewOpen, viewOpen);

                case ExternalDocumentBridgeState.NoAcrobatProcess:
                    if (!allowFileLockCheck)
                        return (_observedExternalFileOpen ? (bool?)false : null, false);
                    return (lockChecker(path), false);

                default:
                    // 未安装 MyAcroPlugin.api 时的无 COM 回退：先查 Win32 视图窗口，静默期后再查文件写锁。
                    if (viewChecker(path))
                        return (true, false);
                    if (!allowFileLockCheck)
                        return (null, false);
                    return (lockChecker(path), false);
            }
        }

        private static bool DefaultIsFileLockedByAnotherProcess(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return false;
            try
            {
                using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    return false;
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

        /// <summary>
        /// 同步检测外部打开文件是否仍在 Acrobat 中打开（供单元测试直接驱动）。
        /// </summary>
        internal bool CheckExternalFileStillOpen()
        {
            if (_disposed || _link != null || !_watchExternalFileClose || string.IsNullOrWhiteSpace(_path) ||
                _captureInProgress || _pasteInProgress || _firstCodeColorBusy || _sendToMonitorInProgress || _syncingWorkCopyToSource)
                return true;

            DateTime now = NowUtc;
            bool allowFileLockCheck = IsExternalFileLocked != null || now >= _externalFileWatchReadyUtc;
            bool pastGracePeriod = now >= _externalFileWatchStartedUtc.AddSeconds(6.0);
            var check = EvaluateExternalDocumentOpen(_path, allowFileLockCheck);
            return ApplyExternalOpenCheckResult(check.IsOpen, check.OnOtherTab, pastGracePeriod);
        }

        private async Task<bool> CheckExternalFileStillOpenAsync()
        {
            if (_disposed || _link != null || !_watchExternalFileClose || string.IsNullOrWhiteSpace(_path) ||
                _checkingExternalClose || _captureInProgress || _pasteInProgress || _firstCodeColorBusy ||
                _sendToMonitorInProgress || _syncingWorkCopyToSource)
                return true;

            DateTime now = NowUtc;
            bool allowFileLockCheck = now >= _externalFileWatchReadyUtc;
            bool pastGracePeriod = now >= _externalFileWatchStartedUtc.AddSeconds(6.0);
            string pathToCheck = _path;
            _checkingExternalClose = true;
            try
            {
                var check = await Task.Run(() => EvaluateExternalDocumentOpen(pathToCheck, allowFileLockCheck));
                if (_disposed || !string.Equals(_path, pathToCheck, StringComparison.OrdinalIgnoreCase))
                    return true;
                return ApplyExternalOpenCheckResult(check.IsOpen, check.OnOtherTab, pastGracePeriod);
            }
            finally
            {
                _checkingExternalClose = false;
            }
        }

        private bool ApplyExternalOpenCheckResult(bool? isOpen, bool onOtherTab, bool pastGracePeriod)
        {
            if (!isOpen.HasValue)
                return true;

            if (isOpen.Value)
            {
                _observedExternalFileOpen = true;
                _externalFileUnlockedTicks = 0;
                ApplyOtherTabPaused(onOtherTab);
                return true;
            }

            // 尚未观察到文件打开过时，在 6 秒宽限期内继续等待 Acrobat 加载；
            // 超过宽限期仍确认未打开（例如用户在打开后瞬间关闭），不再永久死等。
            if (!_observedExternalFileOpen && !pastGracePeriod)
                return true;

            _externalFileUnlockedTicks++;
            // 连续两次（约 1 秒）确认文件已关闭，避免 Acrobat Ctrl+S 写盘瞬间短暂释放句柄造成误判
            if (_externalFileUnlockedTicks < 2)
                return true;

            // 核对异常弹窗打开或正在执行备份恢复时，不能因用户在 Acrobat 中关闭文件而自动清空文档、关闭弹窗或删掉原稿备份！
            if (_finishedSizeAlertOpen || _restoreBackupInProgress)
            {
                _activeFinishedSizeAlert?.NotifySourceDocumentClosedInViewer();
                return true;
            }

            bool hadSynced = _workCopySyncedAtLeastOnce;
            ClearDocument();
            string msg = hadSynced
                ? "当前 PDF 已关闭（已保存修改已同步回原目录），旧数据已清空。"
                : "当前 PDF 已关闭，旧数据已清空。请切到新稿再读。";
            _view.Display(null, msg, "", 0, 0);
            return false;
        }

        private async void OnWatchTimerTick()
        {
            if (_disposed || _firstCodeColorBusy || _sendToMonitorInProgress || _restoreBackupInProgress)
                return;
            if (!await EnsureLinkedDocumentOpenAsync())
                return;

            bool inOpenQuietWindow = _watchExternalFileClose && NowUtc < _externalFileWatchReadyUtc;
            if (!inOpenQuietWindow && IsUsingTaggedWorkCopy)
                await TrySyncWorkingCopySaveToOriginalAsync(skipDebounce: true);
            if (_disposed || _firstCodeColorBusy || _sendToMonitorInProgress || _restoreBackupInProgress)
                return;
            if (!await CheckExternalFileStillOpenAsync())
                return;
            if (inOpenQuietWindow)
                return;
            if (_view.CanCheckFinishedSize)
            {
                _ = RecheckSavedSizeAsync();
                if (_view.LastFinishedSizeMatches == false && !_finishedSizeAlertOpen)
                    UpdateFinishedSizeStatus();
            }
            if (_confirmedPreflightDialog != IntPtr.Zero &&
                PitStopSmartPreflightFillService.TryFindActiveVariableDialog(_link?.AcrobatPid) != _confirmedPreflightDialog)
                _confirmedPreflightDialog = IntPtr.Zero;
        }

        private async Task SyncConfirmedPreflightPrefixAsync()
        {
            if (_confirmedPreflightDialog == IntPtr.Zero || _disposed || !_view.Visible || _isPaused() || _captureInProgress || _pasteInProgress ||
                _autoFillInProgress || _hasCustomLinkCloseCheck ||
                !PitStopSerialParserService.CanAutoCopy(Options.AutoFillPreflight,
                    _link != null && _page?.IsPopplerFallback == false && _ocrSerial == null && _fileVersion.FileId != 0,
                    _mappingConfirmed, Options.ActionVerified, _confirmedCounter != null))
                return;

            var current = BuildSmartPreflightValues();
            if (current == null)
                return;
            var values = new PitStopSmartPreflightValues
            {
                TemplateText = current.TemplateText,
                FirstCode = current.FirstCode,
                LastCode = current.LastCode
            };

            var source = _link;
            IntPtr dialog = PitStopSmartPreflightFillService.TryFindActiveVariableDialog(source.AcrobatPid);
            if (dialog != _confirmedPreflightDialog)
            {
                _confirmedPreflightDialog = IntPtr.Zero;
                return;
            }

            _autoFillInProgress = true;
            var path = _path;
            var version = _fileVersion;
            using var cancellation = new CancellationTokenSource();
            _automaticFillWork = cancellation;
            var token = cancellation.Token;
            try
            {
                var verified = await _resolver.RequestForEditorAsync(source, dialog, token);
                if (verified?.CanReadSavedPage != true ||
                    !AcrobatActiveFileResolver.MatchesLinkedDocument(source, verified, requireSamePage: true))
                    return;

                var result = await Task.Run(() =>
                {
                    if (version != PitStopPdfFileIdentity.Read(path))
                        return null;
                    return PitStopSmartPreflightFillService.FillDialog(dialog, values,
                        () => _resolver.IsEditorContextCurrent(verified, dialog, requireSamePage: true), token);
                }, token);
                if (_disposed || token.IsCancellationRequested || result == null)
                    return;

                if (result.Status == PitStopSmartPreflightFillStatus.Filled)
                {
                    _view.ShowStatus($"已自动填写智能预检：{string.Join("、", result.FilledLabels)}。");
                }
                else if (result.Status == PitStopSmartPreflightFillStatus.PartialFailed && result.FilledLabels.Count > 0)
                {
                    _view.ShowStatus($"已自动填写：{string.Join("、", result.FilledLabels)}（部分未写入）。");
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                LogHelper.Warn($"自动填写 PitStop 智能预检弹窗失败: {ex.Message}");
            }
            finally
            {
                _automaticFillWork = null;
                _autoFillInProgress = false;
            }
        }

        internal bool CheckLinkedDocumentStillOpen() => EnsureLinkedDocumentOpen();

        private bool EnsureLinkedDocumentOpen()
        {
            if (_disposed || _link == null || _captureInProgress || _pasteInProgress)
                return true;

            var state = _checkLinkedDocumentState(_link, _trackedDocViewHandles);
            return ApplyLinkedDocumentState(state);
        }

        private async Task<bool> EnsureLinkedDocumentOpenAsync()
        {
            if (_disposed || _link == null || _checkingLinkedState || _captureInProgress || _pasteInProgress)
                return true;

            var linked = _link;
            var views = _trackedDocViewHandles;
            _checkingLinkedState = true;
            try
            {
                var state = await Task.Run(() => _checkLinkedDocumentState(linked, views));
                if (_disposed || !ReferenceEquals(_link, linked))
                    return true;
                return ApplyLinkedDocumentState(state);
            }
            finally
            {
                _checkingLinkedState = false;
            }
        }

        private bool ApplyLinkedDocumentState(AcrobatLinkedDocState state)
        {
            if (state == AcrobatLinkedDocState.Active)
            {
                ApplyOtherTabPaused(false);
                return true;
            }

            if (state == AcrobatLinkedDocState.BackgroundTab)
            {
                ApplyOtherTabPaused(true);
                return true;
            }

            // 核对异常弹窗打开或正在执行备份恢复时，用户在 Acrobat 中关闭当前标签页（甚至自动切到其他标签页）绝不能把异常弹窗和原稿备份一起清掉
            if (_finishedSizeAlertOpen || _restoreBackupInProgress)
            {
                _activeFinishedSizeAlert?.NotifySourceDocumentClosedInViewer();
                return true;
            }

            ClearDocument();
            string message = state == AcrobatLinkedDocState.SwitchedOrSavedAs
                ? "已切换或另存为其他 PDF，旧数据已清空。请重新读取。"
                : "当前 PDF 已关闭，旧数据已清空。请切到新稿再读。";
            _view.Display(null, message, "", 0, 0);
            return false;
        }

        private void ClearDocument()
        {
            _automaticFillWork?.Cancel();
            _linkWatchTimer.Stop();
            StopWorkCopyWatcher();
            _path = null;
            _sourceOriginalPath = null;
            _watchExternalFileClose = false;
            _observedExternalFileOpen = false;
            _externalFileUnlockedTicks = 0;
            _pausedOnOtherAcrobatTab = false;
            _cachedOpenCheckPath = null;
            _cachedOpenCheckResult = null;
            _workCopySyncedAtLeastOnce = false;
            _page = null;
            _link = null;
            _trackedDocViewHandles = Array.Empty<IntPtr>();
            _confirmedPreflightDialog = IntPtr.Zero;
            _matchedExcelRow = null;
            _canvasPlaceholderCode = null;
            _serial = null;
            _bodySerialCheck = null;
            _po = null;
            _productStyle = null;
            _targetSize = null;
            _detectedPagePlan = null;
            _detectedSerialBounds = null;
            _manualTargetPages = null;
            _savedPdfPages = 0;
            _pageCountCheckedAfterRead = false;
            _savedPageSize = default;
            _savedSerialBounds = null;
            _sizeRefreshTask = Task.CompletedTask;
            _pendingSizeVersion = null;
            _savedSizeReadFailed = false;
            _lastAlertedFinishedSignature = null;
            _lastAlertedCrossCheckSignature = null;
            _crossCheckManuallyConfirmed = false;
            _sourceCrossCheckClean = false;
            CloseActiveFinishedSizeAlert();
            CloseActiveCrossCheckAlert();
            CleanupOriginalBackup();
            CleanupTaggedWorkCopy();
            _firstCodeTagged = false;
            _firstCodeTaggedWithPrefix = null;
            _firstCodeTaggedText = null;
            _firstCodeTaggedFileVersion = null;
            _customOutputPrefix = null;
            _jobPrefixOverride = null;
            _jobDefaultPrefix = false;
            ResetConfirmations();
            if (!_disposed)
                SyncFirstCodeColorView();
        }

        private void ResetConfirmations()
        {
            _body = _instructions = RectangleF.Empty;
            _bodySerialCheck = null;
            _confirmedCounter = null;
            _isManuallyReleased = false;
            _lastOrderQuantity = null;
            _mappingConfirmed = false;
            _ocrSerial = _ocrBody = _ocrInstructions = null;
            _startPage = 1;
        }

        private void ReportFailure(Exception error, CancellationToken token)
        {
            if (token.IsCancellationRequested || _disposed)
                return;
            ClearDocument();
            LogHelper.Error("PitStop 流水号助手处理失败。", error);
            string msg = error is IOException || error is ArgumentException
                ? error.Message
                : error is UnauthorizedAccessException
                    ? "无权读取该 PDF（若为网络共享路径，请确认共享访问权限且工具箱未以管理员身份运行）。"
                    : "无法处理这份 PDF。请确认文件未加密、未损坏，并重新选择。";
            _view.Display(null, msg, "", 0, 0);
        }
    }
}
