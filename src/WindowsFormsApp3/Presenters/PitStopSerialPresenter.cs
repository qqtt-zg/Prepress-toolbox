using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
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
        private readonly Func<AcrobatActiveDocState, IntPtr[], AcrobatLinkedDocState> _checkLinkedDocumentState;
        private readonly bool _hasCustomLinkCloseCheck;
        private readonly System.Windows.Forms.Timer _linkWatchTimer;
        private CancellationTokenSource _work;
        private string _path;
        private string _candidatePath;
        private PitStopPdfPageText _page;
        private (long Length, long WriteTime, ulong FileId, uint Volume) _fileVersion;
        private SizeF? _targetSize;
        private bool _manualSizeTarget;
        private (long Codes, int Copies)? _detectedPagePlan;
        private int? _manualTargetPages;
        private int _savedPdfPages;
        private bool _pageCountCheckedAfterRead;
        private PitStopFinishedPageSize _savedPageSize;
        private PdfFileStamp _savedSizeVersion;
        private PdfFileStamp? _pendingSizeVersion;
        private bool _savedSizeReadFailed;
        private Task _sizeRefreshTask = Task.CompletedTask;
        private AcrobatActiveDocState _link;
        private IntPtr[] _trackedDocViewHandles = Array.Empty<IntPtr>();
        private RectangleF _body;
        private RectangleF _instructions;
        private PitStopSerialExtractResult _serial;
        private PitStopPoResult _po;
        private PitStopSerialCounter _confirmedCounter;
        private PitStopSerialStyleInfo _productStyle;
        private string _customOutputPrefix;
        private bool? _jobPrefixOverride;
        private bool _jobDefaultPrefix;
        private int _startPage = 1;
        private bool _mappingConfirmed;
        private bool _captureInProgress;
        private bool _pasteInProgress;
        private bool _autoFillInProgress;
        private CancellationTokenSource _automaticFillWork;
        private IntPtr _confirmedPreflightDialog;
        private string _ocrSerial;
        private string _ocrBody;
        private string _ocrInstructions;
        private bool _disposed;

        public PitStopSerialPresenter(PitStopSerialFloatingForm view, Action<PitStopSerialOptions> saveOptions,
            Func<bool> isPaused = null, Func<AcrobatActiveDocState, IntPtr[], AcrobatLinkedDocState> checkLinkedDocumentState = null)
        {
            _view = view;
            _saveOptions = saveOptions;
            _isPaused = isPaused ?? (() => false);
            _hasCustomLinkCloseCheck = checkLinkedDocumentState != null;
            _checkLinkedDocumentState = checkLinkedDocumentState ?? _resolver.CheckLinkedDocumentState;
            _linkWatchTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _linkWatchTimer.Tick += (_, _) => OnWatchTimerTick();
            _view.Command += Dispatch;
            _view.FileDropped += OpenDropped;
            _view.PositionChanged += SavePosition;
            _view.VisibleChanged += ViewVisibilityChanged;
        }

        private async Task ReadActiveAsync(CancellationToken token)
        {
            _view.Display(null, "正在确认 Acrobat 文档与页码…", "", 0, 0);
            var state = await _resolver.RequestAsync(token);
            token.ThrowIfCancellationRequested();
            if (state?.CanReadSavedPage == true)
            {
                await ReadPdfAsync(state.NormalizedFilePath, state.PageNumber, state, token);
                if (PitStopSerialParserService.CanAutoCopy(Options.AutoCopy,
                    _ocrSerial == null && !_page.IsPopplerFallback && _fileVersion.FileId != 0, _mappingConfirmed,
                    Options.ActionVerified, _confirmedCounter != null))
                    await CopyAsync(PitStopHelperCommand.CopyTemplate, token, requireFreshLink: true);
                return;
            }

            ClearDocument();
            _candidatePath = state?.NeedsSave == true ? null : await FindDirectoryCandidateAsync(token);
            token.ThrowIfCancellationRequested();
            string message = state?.NeedsSave == true ? "Acrobat 有未保存修改或上次保存失败。请保存后重读。" :
                _candidatePath == null ? "无法确认当前页。请先切到 Acrobat 的目标页再读取，或选择 PDF。" :
                "已找到同名候选。请选择 PDF 确认完整路径，再核对页码。";
            _view.Display(null, message, _candidatePath ?? "", 0, 0);
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            _view.Command -= Dispatch;
            _view.FileDropped -= OpenDropped;
            _view.PositionChanged -= SavePosition;
            _view.VisibleChanged -= ViewVisibilityChanged;
            _linkWatchTimer.Stop();
            _linkWatchTimer.Dispose();
            _automaticFillWork?.Cancel();
            _work?.Cancel();
            _work?.Dispose();
        }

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
                if (!token.IsCancellationRequested)
                {
                    _view.Show();
                    _view.ShowStatus(error.Message);
                }
            }
            finally { _captureInProgress = false; }
        }

        private static PitStopSerialOptions Options => AppSettings.PitStopSerialOptions;
        private bool HasReviewedOcr => _ocrSerial != null || _ocrBody != null || _ocrInstructions != null;

        private async void Dispatch(PitStopHelperCommand command)
        {
            if (_isPaused() || (_captureInProgress && command == PitStopHelperCommand.CaptureOcr) ||
                (_pasteInProgress && command == PitStopHelperCommand.PasteFirst))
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

        private async void OpenDropped(string path) => await OpenPathAsync(path, 1);

        internal async Task OpenPathAsync(string path, int pageNumber, AcrobatActiveDocState link = null)
        {
            var token = BeginWork();
            try { await ReadPdfAsync(path, pageNumber, link, token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { ReportFailure(ex, token); }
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
            var options = Options;
            options.Left = position.X;
            options.Top = position.Y;
            AppSettings.PitStopSerialOptions = options;
        }

        private async Task PickFileAsync(CancellationToken token)
        {
            using (var dialog = new OpenFileDialog { Filter = "PDF 文件 (*.pdf)|*.pdf", CheckFileExists = true,
                Title = "请选择实际要核对的 PDF" })
            {
                if (_candidatePath != null)
                {
                    dialog.InitialDirectory = Path.GetDirectoryName(_candidatePath);
                    dialog.FileName = _candidatePath;
                }
                if (dialog.ShowDialog(_view) == DialogResult.OK)
                    await ReadPdfAsync(dialog.FileName, 1, null, token);
                _view.EnsureTopMost();
            }
        }

        private async Task ReadPdfAsync(string path, int pageNumber, AcrobatActiveDocState link, CancellationToken token)
        {
            bool sameFile = string.Equals(_path, path, StringComparison.OrdinalIgnoreCase);
            bool samePage = sameFile && _page?.PageNumber == pageNumber;
            var oldVersion = _fileVersion;
            _view.Display(Path.GetFileName(path), "正在读取指定页…", "", 0, 0, path: path);
            var read = await Task.Run(async () =>
            {
                var version = PitStopPdfFileIdentity.Read(path);
                var page = PdfRegionTextExtractor.Read(path, pageNumber, token);
                page = await PitStopPopplerTextReader.RecoverAsync(path, page, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (version != PitStopPdfFileIdentity.Read(path))
                    throw new IOException("PDF 在读取过程中已变更，请重读。");
                return (Page: page, Version: version);
            }, token);
            token.ThrowIfCancellationRequested();
            if (link != null && !_hasCustomLinkCloseCheck &&
                (!SameLink(link, await _resolver.RequestAsync(token)) ||
                read.Page.TotalPages != link.TotalPages))
                throw new IOException("Acrobat 活动页、保存状态或磁盘页数已改变，请重读。");

            token.ThrowIfCancellationRequested();
            if (!sameFile)
            {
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
                _manualTargetPages = null;
                _pageCountCheckedAfterRead = false;
            }
            else if (oldVersion != read.Version)
            {
                _pageCountCheckedAfterRead = true;
            }
            _savedPdfPages = _page.TotalPages;
            if (!samePage)
            {
                _targetSize = null;
                _manualSizeTarget = false;
            }
            _targetSize ??= PitStopFinishedSizeService.FindExpectedSize(_page.Lines.Select(line => line.Text));
            _savedPageSize = _page.FinishedSize;
            _savedSizeVersion = read.Version;
            _pendingSizeVersion = null;
            _savedSizeReadFailed = false;
            _candidatePath = null;
            _link = link;
            _trackedDocViewHandles = link != null
                ? _resolver.CaptureDocumentViewHandles(link.AcrobatPid, path)
                : Array.Empty<IntPtr>();
            _confirmedPreflightDialog = IntPtr.Zero;
            RefreshAnalysis();
            UpdateWatchTimerState();
        }

        private void RefreshAnalysis()
        {
            var options = Options;
            string pageText = _ocrSerial ?? string.Join("\n", _page.Lines.Select(line => line.Text));
            int? quantityHint = null;
            if (!string.IsNullOrWhiteSpace(_path))
            {
                var quantity = BatchQuantityExtractionService.ExtractSingleQuantity(Path.GetFileName(_path),
                    BatchQuantityExtractionService.ParseUnits("张,个,PCS"));
                if (quantity.Status == QuantityExtractionStatus.UniqueMatch && int.TryParse(quantity.Quantity, out int expected))
                    quantityHint = expected;
            }
            _serial = PitStopSerialParserService.ParseSerial(pageText,
                options.TailWidth >= 3 && options.TailWidth <= 6 ? options.TailWidth : 4,
                options.SmartDiff, quantityHint, singleCodeReviewed: _ocrSerial != null);
            if (!_page.IsPopplerFallback)
            {
                _serial.DetectedPrefix = PitStopSerialParserService.FindProductSerialPrefix(_page.Lines,
                    _serial.CopyableFirstCode, _body, _instructions, InstructionAnchors) ?? _serial.DetectedPrefix;
            }

            bool regionsValid = !_body.IsEmpty && !_instructions.IsEmpty && !_body.IntersectsWith(_instructions) &&
                _page.Lines.All(line => DoesNotCut(_body, line.Bounds) && DoesNotCut(_instructions, line.Bounds));
            _po = PitStopSerialParserService.ComparePo(_ocrBody ?? RegionText(_body), _ocrInstructions ?? RegionText(_instructions),
                regionsValid);
            string poMessage = _po.Status switch
            {
                PitStopPoStatus.Consistent => "双区 PO 一致",
                PitStopPoStatus.Mismatch => "PO 不一致，请复核正文与更改说明",
                PitStopPoStatus.SingleSideOnly => "只读到一处 PO，请复核另一处",
                PitStopPoStatus.NotDetected => "已选区域未检出 PO",
                _ => "PO 待核对，可选框选"
            };
            string poDetails = $"正文 {string.Join(" / ", _po.BodyValues)}　说明 {string.Join(" / ", _po.InstructionValues)}";
            var counter = OutputCounter;
            // 生成并保存后，原来的更改说明可能已被裁掉。保留此稿已识别的目标页数。
            if (counter != null)
                _detectedPagePlan = (counter.Count, Math.Max(1, _serial.CopiesPerNumber));
            string statusMessage = counter == null && !string.IsNullOrWhiteSpace(_serial.Warning)
                ? _serial.Warning
                : poMessage;
            string preview = counter == null ? (_serial.Warning ?? "") :
                $"{counter.Count} 号 × {_serial.CopiesPerNumber} 份 · {counter.Width} 位 · Offset {counter.GetOffset(_startPage):+0;-0;0}\n" +
                counter.BuildTemplate(options.Variable, _startPage);
            string fileName = Path.GetFileName(_path);
            string source = (_link == null ? "磁盘指定" : "Acrobat 联动") +
                $" · 第 {_page.PageNumber}/{_page.TotalPages} 页 · {fileName}";
            if (HasReviewedOcr)
                source += " · 含人工确认的 OCR";
            if (_page.IsPopplerFallback)
                source += " · Poppler 回退，请复核画面";

            var productStyle = PitStopSerialParserService.FindProductSerialStyle(
                _page.Lines, _serial, _body, _instructions, InstructionAnchors);
            _productStyle = productStyle;

            _view.Display(new PitStopFloatingDisplayModel
            {
                SourceLabel = source,
                FileName = fileName,
                FullPath = _path,
                StatusMessage = statusMessage,
                DetailPreview = poDetails + "\n" + preview,
                PageNumber = _page.PageNumber,
                TotalPages = _page.TotalPages,
                PoStatus = _po.Status,
                HasDocument = true,
                CanCopyFirst = _serial.CopyableFirstCode != null,
                CanCopyTemplate = counter != null && !string.IsNullOrWhiteSpace(options.Variable),
                CanCopyPo = _po.InstructionValues.Count == 1,
                DetectedPrefix = DisplayPrefixText,
                ActiveOutputPrefix = EffectiveOutputPrefix,
                ShowPrefixToggle = HasPrefixOption && (_serial.CopyableFirstCode != null || counter != null),
                SerialPrefixEnabled = SerialPrefixEnabled,
                IsCustomPrefix = !string.IsNullOrEmpty(_customOutputPrefix),
                FirstCode = AddOutputPrefix(_serial.FirstCode),
                LastCode = AddOutputPrefix(_serial.LastCode),
                Counter = counter,
                CopiesPerNumber = _serial.CopiesPerNumber,
                StartPage = _startPage,
                ProductStyle = productStyle
            });
            UpdateFinishedSizeStatus();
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

        internal Task RecheckSavedSizeAsync(bool force = false)
        {
            if (_disposed || _page == null || (!_targetSize.HasValue && !TargetPageCount.HasValue && !force) ||
                !_sizeRefreshTask.IsCompleted)
                return _sizeRefreshTask;
            _sizeRefreshTask = ReadSavedSizeAsync(_page, _path, force);
            return _sizeRefreshTask;
        }

        private async Task ReadSavedSizeAsync(PitStopPdfPageText page, string path, bool force)
        {
            var previous = _savedSizeVersion;
            var pending = _pendingSizeVersion;
            try
            {
                var result = await Task.Run(() =>
                {
                    var version = PitStopPdfFileIdentity.Read(path);
                    if (!force && version == previous)
                        return (Version: version, Pages: (int?)null, Size: default(PitStopFinishedPageSize), Pending: false);
                    // Acrobat 可能先替换文件再写完。等同一版本连续出现，再一起读取总页数与目标页框。
                    if (!force && version != pending)
                        return (Version: version, Pages: (int?)null, Size: default(PitStopFinishedPageSize), Pending: true);

                    var saved = PitStopFinishedSizeService.ReadSavedDocument(path, page.PageNumber);
                    return PitStopPdfFileIdentity.Read(path) == version
                        ? (Version: version, Pages: (int?)saved.TotalPages, Size: saved.PageSize, Pending: false)
                        : (Version: version, Pages: (int?)null, Size: default(PitStopFinishedPageSize), Pending: true);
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
                    _pageCountCheckedAfterRead |= result.Version != _savedSizeVersion;
                    _savedSizeVersion = result.Version;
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
            string pageDetails = GetSavedPageCountDetails(out bool? pagesMatch);
            string sizeDetails = GetFinishedSizeDetails(out string label, out bool? matches);
            if (pagesMatch == false)
            {
                label = "页数不符";
                matches = false;
            }
            else if (pagesMatch == true && (!_targetSize.HasValue || matches == true))
            {
                label = _targetSize.HasValue ? "核对通过" : "页数一致";
                matches = true;
            }
            else if (TargetPageCount.HasValue && pagesMatch == null && matches != false)
            {
                label = matches == true || !_targetSize.HasValue ? "页数待核" : label;
                matches = null;
            }
            _view.ShowFinishedSize(label, pageDetails + "\n" + sizeDetails, matches);
        }

        private long? TargetPageCount => (long?)_manualTargetPages ?? _detectedPagePlan?.Codes;

        private string GetSavedPageCountDetails(out bool? matches)
        {
            matches = null;
            var target = TargetPageCount;
            var plan = _detectedPagePlan.GetValueOrDefault();
            long? repeatedTarget = !_manualTargetPages.HasValue && plan.Copies > 1
                ? plan.Codes * plan.Copies
                : (long?)null;
            string expected = target.HasValue
                ? repeatedTarget.HasValue
                    ? $"允许 {target} 或 {repeatedTarget} 页（{plan.Codes} 号 × {plan.Copies} 份）"
                    : $"预期 {target} 页（{(_manualTargetPages.HasValue ? "手动" : "流水号个数")}）"
                : "未设置目标页数";
            if (_savedSizeReadFailed || _pendingSizeVersion.HasValue)
                return $"页数  {expected} · 待读取保存版本";

            string detail = $"页数  {expected} · 已保存 {_savedPdfPages} 页";
            if (!target.HasValue)
                return detail;
            if (_savedPdfPages == target || _savedPdfPages == repeatedTarget)
            {
                matches = true;
                if (repeatedTarget.HasValue)
                    return detail + $" · 一致（每号 {(_savedPdfPages == target ? 1 : plan.Copies)} 页）";
                return detail + " · 一致";
            }
            if (!_pageCountCheckedAfterRead && !_manualTargetPages.HasValue)
                return detail + " · 生成并保存后复核";

            matches = false;
            if (repeatedTarget.HasValue)
                return detail + " · 不符合这两种页数";

            long difference = _savedPdfPages - target.Value;
            return detail + $" · {(difference < 0 ? "少" : "多")} {Math.Abs(difference)} 页";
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

        private string RegionText(RectangleF bounds) =>
            string.Join("\n", _page.Lines.Where(line => bounds.Contains(line.Bounds)).Select(line => line.Text));

        private static bool DoesNotCut(RectangleF area, RectangleF text) =>
            !area.IntersectsWith(text) || area.Contains(text);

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
                float anchor = _page.Lines.Where(line => InstructionAnchors.Any(keyword => line.Text.Contains(keyword)))
                    .Select(line => line.Bounds.Top).DefaultIfEmpty(0).Min();
                var body = _body.IsEmpty && anchor > 0.15f ? new RectangleF(0, 0, 1, anchor) : _body;
                var instructions = _instructions.IsEmpty && anchor > 0.15f
                    ? new RectangleF(0, anchor, 1, 1 - anchor) : _instructions;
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
                }
                _view.EnsureTopMost();
            }
            if (!await CheckDiskVersionAsync(token))
                return;
            RefreshAnalysis();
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
                        _mappingConfirmed = false;
                        break;
                    case PitStopOcrArea.Body: _ocrBody = review.ReviewedText; break;
                    case PitStopOcrArea.Instructions: _ocrInstructions = review.ReviewedText; break;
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
            int width = Options.TailWidth;
            _serial = PitStopSerialParserService.ParseSerial(_ocrSerial, width >= 3 && width <= 6 ? width : 4,
                Options.SmartDiff, singleCodeReviewed: _ocrSerial != null);
            _po = PitStopSerialParserService.ComparePo(_ocrBody, _ocrInstructions, false);
            var counter = OutputCounter;
            string details = counter == null ? _ocrSerial ?? _ocrBody ?? _ocrInstructions :
                counter.BuildTemplate(Options.Variable, _startPage);
            _view.Display(new PitStopFloatingDisplayModel
            {
                SourceLabel = "屏幕裁片 · 人工确认",
                FileName = "屏幕裁片 · 人工确认",
                StatusMessage = "可手动复制已核对结果。",
                DetailPreview = details,
                PageNumber = 0,
                TotalPages = 0,
                PoStatus = _po.Status,
                HasDocument = true,
                CanCopyFirst = _serial.CopyableFirstCode != null,
                CanCopyTemplate = counter != null && !string.IsNullOrWhiteSpace(Options.Variable),
                CanCopyPo = _po.InstructionValues.Count == 1,
                DetectedPrefix = DisplayPrefixText,
                ActiveOutputPrefix = EffectiveOutputPrefix,
                ShowPrefixToggle = HasPrefixOption && (_serial.CopyableFirstCode != null || counter != null),
                SerialPrefixEnabled = SerialPrefixEnabled,
                IsCustomPrefix = !string.IsNullOrEmpty(_customOutputPrefix),
                FirstCode = AddOutputPrefix(_serial.FirstCode),
                LastCode = AddOutputPrefix(_serial.LastCode),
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

        private void ConfirmJob()
        {
            if (_serial == null)
                return;
            var choices = (_serial.Selected == null ? _serial.Suggestions.Concat(_serial.Candidates)
                : new[] { _serial.Selected }.Concat(_serial.Suggestions).Concat(_serial.Candidates)).Distinct().ToArray();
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
            using (var form = new PitStopSerialSettingsForm(Options))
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
            _saveOptions(updated);
            if (countingChanged)
                _confirmedCounter = null;
            if (countingChanged || presetChanged)
                _mappingConfirmed = false;
            if (countingChanged || presetChanged || (previous.ActionVerified && !updated.ActionVerified))
                _confirmedPreflightDialog = IntPtr.Zero;

            if (countingChanged || presetChanged)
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
                    _jobPrefixOverride = false;
                return;
            }

            if (!string.IsNullOrEmpty(DetectedPrefix) &&
                string.Equals(value, DetectedPrefix, StringComparison.Ordinal))
            {
                _customOutputPrefix = null;
                _jobPrefixOverride = true;
                return;
            }

            _customOutputPrefix = value;
        }

        private void ToggleSerialPrefix()
        {
            if (_serial?.CopyableFirstCode == null && OutputCounter == null)
                return;

            if (!string.IsNullOrEmpty(_customOutputPrefix))
            {
                _customOutputPrefix = null;
                if (!string.IsNullOrEmpty(DetectedPrefix))
                    _jobPrefixOverride = false;
            }
            else if (!string.IsNullOrEmpty(DetectedPrefix))
            {
                _jobPrefixOverride = !IsDetectedPrefixActive;
            }
            else
            {
                return;
            }

            if (_page == null)
                RefreshScreenAnalysis();
            else
                RefreshAnalysis();
            _ = SyncConfirmedPreflightPrefixAsync();
        }

        private async Task PasteFirstAsync(CancellationToken token)
        {
            if (!EnsureLinkedDocumentOpen())
                return;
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
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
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
                    if (!token.IsCancellationRequested)
                        _view.ShowStatus("PitStop 响应超时，请检查输入框。");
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

        private string OutputTemplate => string.IsNullOrWhiteSpace(Options.Variable)
            ? null
            : OutputCounter?.BuildTemplate(Options.Variable, _startPage);

        private PitStopSerialCounter OutputCounter
        {
            get
            {
                var counter = _confirmedCounter ?? _serial?.Selected;
                string prefix = EffectiveOutputPrefix;
                if (counter == null || string.IsNullOrEmpty(prefix))
                    return counter;

                // 只给最终输出加前缀，保留识别到的号段、编号宽度和页码偏移。
                return new PitStopSerialCounter(prefix + counter.Prefix,
                    counter.Suffix, counter.Width, counter.Start, counter.End);
            }
        }

        private string AddOutputPrefix(string code) => string.IsNullOrEmpty(code) ? code : EffectiveOutputPrefix + code;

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

        private async Task<string> FindDirectoryCandidateAsync(CancellationToken token)
        {
            string folder = Options.WorkDirectory;
            if (string.IsNullOrWhiteSpace(folder))
                return null;

            var title = new StringBuilder(1024);
            PitStopFloatingNative.GetWindowText(PitStopFloatingNative.GetForegroundWindow(), title, title.Capacity);
            const string separator = " - Adobe Acrobat";
            string text = title.ToString();
            int index = text.LastIndexOf(separator, StringComparison.OrdinalIgnoreCase);
            if (index <= 0)
                return null;

            string titleName = text.Substring(0, index);
            string filename = titleName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? titleName : titleName + ".pdf";
            return await Task.Run(() =>
            {
                if (!Directory.Exists(folder))
                    return null;
                var matches = Directory.EnumerateFiles(folder, "*.pdf")
                    .Where(path => string.Equals(Path.GetFileName(path), filename, StringComparison.OrdinalIgnoreCase))
                    .Take(2).ToArray();
                return matches.Length == 1 ? matches[0] : null;
            }, token);
        }

        private PitStopSmartPreflightValues BuildSmartPreflightValues()
        {
            var counter = OutputCounter;
            string template = OutputTemplate;
            if (counter == null || string.IsNullOrWhiteSpace(template))
                return null;

            var productStyle = VerifiedProductSerialStyle(_productStyle, _serial?.FirstCode, _serial?.LastCode);
            string fontSizePt = productStyle?.FontSizePt.HasValue == true
                ? productStyle.FontSizePt.Value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)
                : null;
            return new PitStopSmartPreflightValues
            {
                TemplateText = template,
                FirstCode = OutputFirstCode ?? counter.FirstCode,
                LastCode = AddOutputPrefix(_serial?.LastCode) ?? counter.LastCode,
                PageCount = counter.Count,
                TotalPieces = counter.Count * Math.Max(1, _serial?.CopiesPerNumber ?? 1),
                Width = counter.Width,
                Offset = counter.GetOffset(_startPage),
                FontSizePt = fontSizePt,
                FontName = productStyle?.FontName
            };
        }

        internal static PitStopSerialStyleInfo VerifiedProductSerialStyle(PitStopSerialStyleInfo style, string firstCode,
            string lastCode) =>
            style?.IsFromProductArea == true && !style.IsOutlinedOrMissing && !string.IsNullOrWhiteSpace(style.MatchedText) &&
            (string.Equals(style.MatchedText, firstCode, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(style.MatchedText, lastCode, StringComparison.OrdinalIgnoreCase)) ? style : null;

        private void UpdateWatchTimerState()
        {
            if (_disposed)
                return;
            bool shouldWatch = _link != null ||
                (_page != null && (_targetSize.HasValue || TargetPageCount.HasValue));
            if (shouldWatch)
                _linkWatchTimer.Start();
            else
                _linkWatchTimer.Stop();
        }

        private void OnWatchTimerTick()
        {
            if (!EnsureLinkedDocumentOpen())
                return;
            if (_view.Visible && _view.CanCheckFinishedSize)
                _ = RecheckSavedSizeAsync();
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
            if (state == AcrobatLinkedDocState.Active)
                return true;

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
            _path = null;
            _page = null;
            _link = null;
            _trackedDocViewHandles = Array.Empty<IntPtr>();
            _confirmedPreflightDialog = IntPtr.Zero;
            _serial = null;
            _po = null;
            _productStyle = null;
            _targetSize = null;
            _detectedPagePlan = null;
            _manualTargetPages = null;
            _savedPdfPages = 0;
            _pageCountCheckedAfterRead = false;
            _savedPageSize = default;
            _sizeRefreshTask = Task.CompletedTask;
            _pendingSizeVersion = null;
            _savedSizeReadFailed = false;
            _customOutputPrefix = null;
            _jobPrefixOverride = null;
            _jobDefaultPrefix = false;
            ResetConfirmations();
        }

        private void ResetConfirmations()
        {
            _body = _instructions = RectangleF.Empty;
            _confirmedCounter = null;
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
