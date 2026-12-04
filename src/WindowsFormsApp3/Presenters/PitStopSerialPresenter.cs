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
        private CancellationTokenSource _work;
        private string _path;
        private string _candidatePath;
        private PitStopPdfPageText _page;
        private (long Length, long WriteTime, ulong FileId, uint Volume) _fileVersion;
        private AcrobatActiveDocState _link;
        private RectangleF _body;
        private RectangleF _instructions;
        private PitStopSerialExtractResult _serial;
        private PitStopPoResult _po;
        private PitStopSerialCounter _confirmedCounter;
        private int _startPage = 1;
        private bool _mappingConfirmed;
        private bool _captureInProgress;
        private string _ocrSerial;
        private string _ocrBody;
        private string _ocrInstructions;
        private bool _disposed;

        public PitStopSerialPresenter(PitStopSerialFloatingForm view, Action<PitStopSerialOptions> saveOptions,
            Func<bool> isPaused = null)
        {
            _view = view;
            _saveOptions = saveOptions;
            _isPaused = isPaused ?? (() => false);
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
            if (_isPaused() || (_captureInProgress && command == PitStopHelperCommand.CaptureOcr))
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

        internal async Task OpenPathAsync(string path, int pageNumber)
        {
            var token = BeginWork();
            try { await ReadPdfAsync(path, pageNumber, null, token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { ReportFailure(ex, token); }
        }

        private CancellationToken BeginWork()
        {
            _work?.Cancel();
            _work?.Dispose();
            _work = new CancellationTokenSource();
            return _work.Token;
        }

        private void ViewVisibilityChanged(object sender, EventArgs args)
        {
            if (!_view.Visible && !_captureInProgress)
                _work?.Cancel();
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
            bool sameDocument = string.Equals(_path, path, StringComparison.OrdinalIgnoreCase) && _page?.PageNumber == pageNumber;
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
            if (link != null && (!SameLink(link, await _resolver.RequestAsync(token)) ||
                read.Page.TotalPages != link.TotalPages))
                throw new IOException("Acrobat 活动页、保存状态或磁盘页数已改变，请重读。");

            token.ThrowIfCancellationRequested();
            if (!sameDocument || oldVersion != read.Version)
                ResetConfirmations();
            _path = path;
            _page = read.Page;
            _fileVersion = read.Version;
            _candidatePath = null;
            _link = link;
            RefreshAnalysis();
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
                options.SmartDiff, quantityHint);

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
            var counter = _confirmedCounter ?? _serial.Selected;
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
                CanCopyFirst = _serial.FirstCode != null,
                CanCopyTemplate = counter != null && !string.IsNullOrWhiteSpace(options.Variable),
                CanCopyPo = _po.InstructionValues.Count == 1,
                FirstCode = _serial.FirstCode,
                LastCode = _serial.LastCode,
                Counter = counter,
                CopiesPerNumber = _serial.CopiesPerNumber,
                StartPage = _startPage,
                ProductStyle = productStyle
            });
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
                Options.SmartDiff);
            _po = PitStopSerialParserService.ComparePo(_ocrBody, _ocrInstructions, false);
            var counter = _confirmedCounter ?? _serial.Selected;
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
                CanCopyFirst = _serial.FirstCode != null,
                CanCopyTemplate = counter != null && !string.IsNullOrWhiteSpace(Options.Variable),
                CanCopyPo = _po.InstructionValues.Count == 1,
                FirstCode = _serial.FirstCode,
                LastCode = _serial.LastCode,
                Counter = counter,
                CopiesPerNumber = _serial.CopiesPerNumber,
                StartPage = _startPage
            });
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
                _startPage, _mappingConfirmed))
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
                _saveOptions(form.ReadOptions(Options));
                _confirmedCounter = null;
                _mappingConfirmed = false;
                if (_page != null)
                    RefreshAnalysis();
                _view.ShowStatus("设置已更新。");
            }
        }

        private async Task CopyAsync(PitStopHelperCommand command, CancellationToken token, bool requireFreshLink)
        {
            if (_serial == null)
                return;

            var counter = _confirmedCounter ?? _serial.Selected;
            string text = command == PitStopHelperCommand.CopyFirst ? _serial.FirstCode :
                command == PitStopHelperCommand.CopyPo ? _po?.InstructionValues.SingleOrDefault() :
                string.IsNullOrWhiteSpace(Options.Variable) ? null : counter?.BuildTemplate(Options.Variable, _startPage);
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

        private void ClearDocument()
        {
            _path = null;
            _page = null;
            _link = null;
            _serial = null;
            _po = null;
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
