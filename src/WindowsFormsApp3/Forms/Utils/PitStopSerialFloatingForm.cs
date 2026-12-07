using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using WindowsFormsApp3.Models;

namespace WindowsFormsApp3.Forms.Utils
{
    internal enum PitStopHelperCommand
    {
        ReadAcrobat, CaptureOcr, Open, PreviousPage, NextPage, Regions, ConfirmJob, QuickRelease, Settings, CopyFirst, CopyTemplate, CopyPo,
        PasteFirst, ToggleSerialPrefix, FinishedSize, SendToMonitor, SetTransferMove, SetTransferCopy
    }

    internal sealed class PitStopFloatingDisplayModel
    {
        public string SourceLabel { get; set; }
        public string FileName { get; set; }
        public string FullPath { get; set; }
        public string StatusMessage { get; set; }
        public string DetailPreview { get; set; }
        public int PageNumber { get; set; }
        public int TotalPages { get; set; }
        public PitStopPoStatus PoStatus { get; set; } = PitStopPoStatus.NeedsReview;
        public bool HidePoBadge { get; set; }
        public bool HasDocument { get; set; }
        public bool CanCopyFirst { get; set; }
        public bool CanCopyTemplate { get; set; }
        public bool CanCopyPo { get; set; }
        public bool CanQuickRelease { get; set; }
        public bool IsManuallyReleased { get; set; }
        public string DetectedPrefix { get; set; }
        public string ActiveOutputPrefix { get; set; }
        public bool ShowPrefixToggle { get; set; }
        public bool SerialPrefixEnabled { get; set; }
        public bool IsCustomPrefix { get; set; }
        public string FirstCode { get; set; }
        public string LastCode { get; set; }
        public PitStopSerialCounter Counter { get; set; }
        public int CopiesPerNumber { get; set; } = 1;
        public int StartPage { get; set; } = 1;
        public PitStopSerialStyleInfo ProductStyle { get; set; }
    }

    internal sealed class PitStopSerialFloatingForm : Form
    {
        private const int BaseWidth = 316;
        private const int DropShadowStyle = 0x00020000;

        private readonly Panel _headerPanel;
        private readonly Label _gripLabel;
        private readonly Label _pageTag;
        private readonly Label _source;
        private readonly Button _detailsButton;
        private readonly Button _hideButton;

        private readonly Panel _statusPanel;
        private readonly Label _poBadge;
        private readonly Label _status;

        private readonly SerialRangeCard _rangeCard;

        private readonly Panel _primaryRow;
        private readonly Button _readButton;
        private readonly Button _pasteFirst;
        private readonly Button _copyTemplate;
        private readonly Button _ocrButton;

        private readonly Panel _monitorRow;
        private readonly Button _sendToMonitorButton;
        private readonly Panel _transferModePanel;
        private readonly Button _modeMoveButton;
        private readonly Button _modeCopyButton;
        private bool _sendToMonitorCopy;
        private bool _sendToMonitorBusy;
        private string _monitorDirectoryHint;

        private readonly Panel _detailsPanel;
        private readonly Label _preview;
        private readonly Panel _reviewRow;
        private readonly Panel _extraRow;
        private readonly Button _previous;
        private readonly Button _next;
        private readonly Button _copyFirst;
        private readonly Button _copyPo;

        private readonly ToolTip _tips = new ToolTip { InitialDelay = 250, AutoPopDelay = 8000 };
        private readonly Font _uiFont;
        private readonly Font _uiBoldFont;
        private readonly Font _uiSmallFont;
        private readonly Font _uiSmallBoldFont;
        private readonly Font _monoFont;
        private readonly Font _monoBoldFont;

        private Point? _dragOrigin;
        private Control _dragSource;
        private bool _detailsExpanded;
        private PitStopPoStatus _poStatus = PitStopPoStatus.NeedsReview;
        private bool _hidePoBadge;
        private bool _hasDocument;
        private bool _hasPdfPage;
        private bool _isDragHovering;
        private readonly Timer _topMostWatchdog;

        public event Action<PitStopHelperCommand> Command;
        public event Action<string> FileDropped;
        public event Action<Point> PositionChanged;

        public PitStopSerialFloatingForm()
        {
            Name = nameof(PitStopSerialFloatingForm);
            Text = "PitStop 流水号助手";
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AllowDrop = true;
            DoubleBuffered = true;
            BackColor = Color.White;

            _uiFont = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            _uiBoldFont = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
            _uiSmallFont = new Font("Microsoft YaHei UI", 7.8f, FontStyle.Regular);
            _uiSmallBoldFont = new Font("Microsoft YaHei UI", 7.8f, FontStyle.Bold);
            _monoFont = new Font("Consolas", 8.5f, FontStyle.Regular);
            _monoBoldFont = new Font("Consolas", 9f, FontStyle.Bold);
            Font = _uiFont;

            // 1. 顶部标题栏（整条可拖动）
            _headerPanel = new Panel { BackColor = Color.White, Cursor = Cursors.SizeAll };
            _gripLabel = new Label
            {
                Text = "⋮⋮",
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Color.FromArgb(148, 163, 184),
                Font = _uiSmallBoldFont,
                Cursor = Cursors.SizeAll
            };
            _pageTag = new Label
            {
                Name = "PitStopPageTag",
                Text = "待读取",
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.FromArgb(239, 246, 255),
                ForeColor = Color.FromArgb(29, 78, 216),
                Font = _uiSmallBoldFont,
                Cursor = Cursors.SizeAll
            };
            _source = new Label
            {
                Name = "PitStopSource",
                Text = "PitStop 流水号助手",
                AutoSize = false,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.FromArgb(24, 34, 48),
                Font = _uiBoldFont,
                Cursor = Cursors.SizeAll
            };
            _detailsButton = CreateGhostButton("PitStopDetails", "详情");
            _detailsButton.Click += (_, _) => ToggleDetails();
            _hideButton = CreateGhostButton("PitStopHide", "×");
            _hideButton.AccessibleName = "隐藏悬浮条";
            _hideButton.Click += (_, _) => Hide();

            _headerPanel.Controls.AddRange(new Control[] { _gripLabel, _pageTag, _source, _detailsButton, _hideButton });
            BindDrag(_headerPanel);
            BindDrag(_gripLabel);
            BindDrag(_pageTag);
            BindDrag(_source);

            // 2. PO 状态胶囊 + 状态提示行
            _statusPanel = new Panel { BackColor = Color.White };
            _poBadge = new Label
            {
                Name = "PitStopPoBadge",
                Text = "待核对",
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = _uiSmallBoldFont
            };
            _status = new Label
            {
                Name = "PitStopStatus",
                AutoSize = false,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.FromArgb(71, 84, 103),
                Font = _uiSmallFont
            };
            _statusPanel.Controls.AddRange(new Control[] { _poBadge, _status });

            // 3. 完整流水号范围 + 按需原稿前缀开关条 + 成品字样卡片（绝不截断）
            _rangeCard = new SerialRangeCard(_uiSmallFont, _uiSmallBoldFont, _monoFont, _monoBoldFont, _tips,
                () => Command?.Invoke(PitStopHelperCommand.ToggleSerialPrefix),
                () => Command?.Invoke(PitStopHelperCommand.QuickRelease))
            {
                Name = "PitStopSerialRange"
            };

            // 4. 主操作按钮行（去掉「选PDF」改由拖入文件触发并自动打开，4 按钮更宽敞易点）
            _primaryRow = new Panel { BackColor = Color.White };
            _readButton = CreateActionButton("读当前页", PitStopHelperCommand.ReadAcrobat, primary: true);
            _tips.SetToolTip(_readButton, "读取 Acrobat 当前活动页");
            _pasteFirst = CreateActionButton("填变量", PitStopHelperCommand.PasteFirst);
            _tips.SetToolTip(_pasteFirst, "按变量名自动填写「Enfocus 智能预检」弹窗；未开弹窗时粘贴字段到当前输入框");
            _copyTemplate = CreateActionButton("复制字段", PitStopHelperCommand.CopyTemplate);
            _ocrButton = CreateActionButton("OCR", PitStopHelperCommand.CaptureOcr);
            _tips.SetToolTip(_ocrButton, "屏幕框选 OCR 识别（也可直接将 PDF 拖入悬浮窗读取并打开）");
            _primaryRow.Controls.AddRange(new Control[] { _readButton, _pasteFirst, _copyTemplate, _ocrButton });

            // 4.5 方案 A：底部独立收尾行（保存关闭并移动/复制到监控路径 + 右侧移动/复制切换胶囊）
            _monitorRow = new Panel { BackColor = Color.White };
            _sendToMonitorButton = CreateActionButton("保存关闭 → 移动至监控", PitStopHelperCommand.SendToMonitor);
            _sendToMonitorButton.Name = "PitStopSendToMonitor";
            _sendToMonitorButton.Font = _uiSmallBoldFont;
            _sendToMonitorButton.Enabled = false;

            _transferModePanel = new Panel { BackColor = Color.FromArgb(241, 245, 249) };
            _transferModePanel.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(213, 220, 230)))
                    e.Graphics.DrawRectangle(pen, 0, 0, _transferModePanel.Width - 1, _transferModePanel.Height - 1);
            };
            _modeMoveButton = CreateModeToggleButton("PitStopModeMove", "移动", PitStopHelperCommand.SetTransferMove);
            _modeCopyButton = CreateModeToggleButton("PitStopModeCopy", "复制", PitStopHelperCommand.SetTransferCopy);
            _tips.SetToolTip(_modeMoveButton, "保存并关闭后，将原文件移动到监控路径");
            _tips.SetToolTip(_modeCopyButton, "保存并关闭后，复制一份到监控路径（保留原目录文件）");
            _transferModePanel.Controls.AddRange(new Control[] { _modeMoveButton, _modeCopyButton });
            _monitorRow.Controls.AddRange(new Control[] { _sendToMonitorButton, _transferModePanel });
            ApplySendToMonitorVisuals();

            // 5. 展开「详情」区域
            _detailsPanel = new Panel { BackColor = Color.White, Visible = false };
            _preview = new Label
            {
                Name = "PitStopPreview",
                AutoSize = false,
                ForeColor = Color.FromArgb(51, 65, 85),
                BackColor = Color.FromArgb(248, 250, 252),
                Font = _monoFont,
                Padding = new Padding(6, 4, 6, 4)
            };
            _preview.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(226, 232, 240)))
                    e.Graphics.DrawRectangle(pen, 0, 0, _preview.Width - 1, _preview.Height - 1);
            };

            _reviewRow = new Panel { BackColor = Color.White };
            _previous = CreateActionButton("上页", PitStopHelperCommand.PreviousPage, compact: true);
            _next = CreateActionButton("下页", PitStopHelperCommand.NextPage, compact: true);
            var regions = CreateActionButton("框选 PO", PitStopHelperCommand.Regions, compact: true);
            var confirmJob = CreateActionButton("号段与页序", PitStopHelperCommand.ConfirmJob, compact: true);
            _reviewRow.Controls.AddRange(new Control[] { _previous, _next, regions, confirmJob });

            _extraRow = new Panel { BackColor = Color.White };
            _copyFirst = CreateActionButton("复制首码", PitStopHelperCommand.CopyFirst, compact: true);
            _copyPo = CreateActionButton("复制说明 PO", PitStopHelperCommand.CopyPo, compact: true);
            var settings = CreateActionButton("设置", PitStopHelperCommand.Settings, compact: true);
            _extraRow.Controls.AddRange(new Control[] { _copyFirst, _copyPo, settings });

            _detailsPanel.Controls.AddRange(new Control[] { _preview, _reviewRow, _extraRow });

            Controls.AddRange(new Control[] { _headerPanel, _statusPanel, _rangeCard, _primaryRow, _monitorRow, _detailsPanel });

            DragEnter += (sender, e) =>
            {
                bool valid = TryGetPdf(e, out _);
                e.Effect = valid ? DragDropEffects.Copy : DragDropEffects.None;
                if (_isDragHovering != valid)
                {
                    _isDragHovering = valid;
                    Invalidate();
                }
            };
            DragLeave += (_, _) =>
            {
                if (_isDragHovering)
                {
                    _isDragHovering = false;
                    Invalidate();
                }
            };
            DragDrop += (_, e) =>
            {
                if (_isDragHovering)
                {
                    _isDragHovering = false;
                    Invalidate();
                }
                if (TryGetPdf(e, out var path))
                    FileDropped?.Invoke(path);
            };

            _topMostWatchdog = new Timer { Interval = 800 };
            _topMostWatchdog.Tick += (_, _) =>
            {
                if (Visible && IsHandleCreated && PitStopFloatingNative.IsWindowEnabled(Handle) && !IsNativeTopMost())
                {
                    EnsureTopMost();
                }
            };

            Display(null, "点「读当前页」，或直接拖入 PDF。", "", 0, 0);
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                // 明确解除任何隐式父窗口挂靠，并原生写入 WS_EX_TOPMOST，确保独立悬浮且稳定置顶。
                parameters.Parent = IntPtr.Zero;
                parameters.ExStyle |= PitStopFloatingNative.TopMost | PitStopFloatingNative.NoActivate | PitStopFloatingNative.ToolWindow;
                parameters.ClassStyle |= DropShadowStyle;
                return parameters;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == PitStopFloatingNative.MouseActivate)
            {
                m.Result = (IntPtr)PitStopFloatingNative.MouseDoNotActivate;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            EnsureTopMost();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible)
            {
                EnsureTopMost();
                _topMostWatchdog.Start();
            }
            else
            {
                _topMostWatchdog.Stop();
            }
        }

        internal bool IsNativeTopMost() =>
            IsHandleCreated && (PitStopFloatingNative.GetWindowLongPtrCompat(Handle, PitStopFloatingNative.GwlExStyle).ToInt64() & PitStopFloatingNative.TopMost) != 0;

        /// <summary>
        /// 强制以不抢焦点方式将悬浮窗保持在原生 TopMost 层级最前，避免被 Acrobat 或重显操作盖住。
        /// </summary>
        internal void EnsureTopMost()
        {
            if (IsDisposed || Disposing || !IsHandleCreated)
                return;
            PitStopFloatingNative.SetWindowPos(
                Handle,
                PitStopFloatingNative.HwndTopMost,
                0, 0, 0, 0,
                PitStopFloatingNative.SwpNoMove | PitStopFloatingNative.SwpNoSize | PitStopFloatingNative.SwpNoActivate);
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            if (!IsDisposed && IsHandleCreated)
            {
                Relayout();
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            int barWidth = ScalePx(4);
            using (var barBrush = new SolidBrush(GetAccentColor(_poStatus, _hasDocument, _hidePoBadge)))
                g.FillRectangle(barBrush, 0, 0, barWidth, ClientSize.Height);

            using (var borderPen = new Pen(_isDragHovering ? Color.FromArgb(22, 119, 255) : Color.FromArgb(192, 203, 216),
                _isDragHovering ? 2f : 1f))
                g.DrawRectangle(borderPen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        public void RestorePosition(PitStopSerialOptions options)
        {
            Point desired = new Point(options.Left ?? Cursor.Position.X, options.Top ?? Cursor.Position.Y);
            MoveInsideScreen(desired);
        }

        public void Display(string source, string message, string preview, int page, int pageCount,
            bool first = false, bool template = false, bool po = false, string path = null,
            PitStopPoStatus poStatus = PitStopPoStatus.NeedsReview)
        {
            Display(new PitStopFloatingDisplayModel
            {
                SourceLabel = source,
                FileName = source,
                FullPath = path,
                StatusMessage = message,
                DetailPreview = preview,
                PageNumber = page,
                TotalPages = pageCount,
                PoStatus = poStatus,
                HasDocument = !string.IsNullOrWhiteSpace(source) || page > 0,
                CanCopyFirst = first,
                CanCopyTemplate = template,
                CanCopyPo = po
            });
        }

        public void Display(PitStopFloatingDisplayModel model)
        {
            if (model == null)
                return;

            _poStatus = model.PoStatus;
            _hidePoBadge = model.HasDocument && model.HidePoBadge;
            _hasDocument = model.HasDocument;

            string displayTitle = !string.IsNullOrWhiteSpace(model.FileName)
                ? model.FileName
                : (!string.IsNullOrWhiteSpace(model.SourceLabel) ? model.SourceLabel : "PitStop 流水号助手");
            _source.Text = displayTitle;
            string sourceTip = !string.IsNullOrWhiteSpace(model.FullPath)
                ? (string.IsNullOrWhiteSpace(model.SourceLabel) ? model.FullPath : model.SourceLabel + "\n" + model.FullPath)
                : (model.SourceLabel ?? displayTitle);
            _tips.SetToolTip(_source, sourceTip);

            if (model.PageNumber > 0 && model.TotalPages > 0)
            {
                _pageTag.Text = $"P{model.PageNumber}/{model.TotalPages}";
                _pageTag.BackColor = Color.FromArgb(239, 246, 255);
                _pageTag.ForeColor = Color.FromArgb(29, 78, 216);
                _tips.SetToolTip(_pageTag, $"第 {model.PageNumber}/{model.TotalPages} 页");
            }
            else if (model.HasDocument)
            {
                _pageTag.Text = "裁片";
                _pageTag.BackColor = Color.FromArgb(241, 245, 249);
                _pageTag.ForeColor = Color.FromArgb(51, 65, 85);
                _tips.SetToolTip(_pageTag, model.SourceLabel ?? "屏幕裁片");
            }
            else
            {
                _pageTag.Text = "待读取";
                _pageTag.BackColor = Color.FromArgb(241, 245, 249);
                _pageTag.ForeColor = Color.FromArgb(100, 116, 139);
                _tips.SetToolTip(_pageTag, "尚未读取页面");
            }

            ApplyStatusBadge(model.PoStatus, model.HasDocument, _hidePoBadge);
            ShowStatus(model.StatusMessage ?? "", relayout: false);

            _rangeCard.UpdateContent(model.FirstCode, model.LastCode, model.Counter,
                model.CopiesPerNumber, model.StartPage, model.ProductStyle, model.HasDocument,
                model.DetectedPrefix, model.ActiveOutputPrefix, model.ShowPrefixToggle, model.IsCustomPrefix,
                model.CanQuickRelease, model.IsManuallyReleased);
            _tips.SetToolTip(_rangeCard, _rangeCard.TooltipText);

            _preview.Text = model.DetailPreview ?? "";
            _tips.SetToolTip(_preview, _preview.Text);

            _previous.Enabled = model.PageNumber > 1;
            _next.Enabled = model.PageNumber > 0 && model.PageNumber < model.TotalPages;
            _copyFirst.Enabled = model.CanCopyFirst;
            _pasteFirst.Enabled = model.CanCopyTemplate;
            _copyTemplate.Enabled = model.CanCopyTemplate;
            _hasPdfPage = model.PageNumber > 0;
            if (!_hasPdfPage)
                ShowFinishedSize("核对", "读取 PDF 后静默核对页数和成品尺寸", null);
            _copyPo.Enabled = model.CanCopyPo;

            StyleCopyButton(_copyTemplate, model.CanCopyTemplate);
            StyleCopyButton(_pasteFirst, model.CanCopyTemplate);
            ApplySendToMonitorVisuals();

            Relayout();
            Invalidate();
        }

        internal void UpdateSendToMonitorState(bool copyMode, string monitorDirectory, bool busy = false)
        {
            _sendToMonitorCopy = copyMode;
            _monitorDirectoryHint = monitorDirectory;
            _sendToMonitorBusy = busy;
            ApplySendToMonitorVisuals();
        }

        private void ApplySendToMonitorVisuals()
        {
            bool canSend = _hasPdfPage && !_sendToMonitorBusy;
            string verb = _sendToMonitorCopy ? "复制" : "移动";
            _sendToMonitorButton.Text = _sendToMonitorBusy
                ? $"正在保存关闭并{verb}…"
                : $"保存关闭 → {verb}至监控";
            _sendToMonitorButton.Enabled = canSend;
            _modeMoveButton.Enabled = !_sendToMonitorBusy;
            _modeCopyButton.Enabled = !_sendToMonitorBusy;

            if (canSend)
            {
                _sendToMonitorButton.BackColor = Color.FromArgb(236, 253, 243);
                _sendToMonitorButton.ForeColor = Color.FromArgb(21, 128, 61);
                _sendToMonitorButton.FlatAppearance.BorderColor = Color.FromArgb(134, 239, 172);
                _sendToMonitorButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(220, 252, 231);
                _sendToMonitorButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(187, 247, 208);
            }
            else
            {
                _sendToMonitorButton.BackColor = Color.FromArgb(248, 250, 252);
                _sendToMonitorButton.ForeColor = Color.FromArgb(148, 163, 184);
                _sendToMonitorButton.FlatAppearance.BorderColor = Color.FromArgb(226, 232, 240);
                _sendToMonitorButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(248, 250, 252);
                _sendToMonitorButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(248, 250, 252);
            }

            StyleModeToggleButton(_modeMoveButton, !_sendToMonitorCopy);
            StyleModeToggleButton(_modeCopyButton, _sendToMonitorCopy);

            string targetDesc = string.IsNullOrWhiteSpace(_monitorDirectoryHint)
                ? "尚未设置（点击时将提示选择监控目录）"
                : _monitorDirectoryHint;
            _tips.SetToolTip(_sendToMonitorButton,
                $"自动保存 Acrobat 文档 → 核对三项 → 关闭标签页 → {verb}到监控路径：\n{targetDesc}");
        }

        public void ShowStatus(string message) => ShowStatus(message, relayout: true);

        private void ShowStatus(string message, bool relayout)
        {
            _status.Text = message ?? "";
            _tips.SetToolTip(_status, _status.Text);
            bool shouldShowPanel = !_hidePoBadge || !string.IsNullOrWhiteSpace(_status.Text);
            if (relayout && _statusPanel.Visible != shouldShowPanel)
                Relayout();
        }

        internal bool CanCheckFinishedSize => _hasPdfPage;
        internal string LastFinishedSizeLabel { get; private set; } = "核对";
        internal string LastFinishedSizeDescription { get; private set; } = "";
        internal bool? LastFinishedSizeMatches { get; private set; }

        internal void ShowFinishedSize(string label, string description, bool? matches)
        {
            // 尺寸与页数检测已改为后台静默执行（异常时由 Presenter 弹框提醒），此处仅保存最新核对摘要。
            LastFinishedSizeLabel = label ?? "";
            LastFinishedSizeDescription = description ?? "";
            LastFinishedSizeMatches = matches;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _topMostWatchdog.Stop();
                _topMostWatchdog.Dispose();
                _tips.Dispose();
                _uiFont.Dispose();
                _uiBoldFont.Dispose();
                _uiSmallFont.Dispose();
                _uiSmallBoldFont.Dispose();
                _monoFont.Dispose();
                _monoBoldFont.Dispose();
            }
            base.Dispose(disposing);
        }

        private void ToggleDetails()
        {
            _detailsExpanded = !_detailsExpanded;
            _detailsPanel.Visible = _detailsExpanded;
            _detailsButton.Text = _detailsExpanded ? "收起" : "详情";
            Relayout();
        }

        private void Relayout()
        {
            int width = ScalePx(BaseWidth);
            int padLeft = ScalePx(10);
            int padRight = ScalePx(8);
            int padTop = ScalePx(6);
            int padBottom = ScalePx(7);
            int gap = ScalePx(5);
            int contentWidth = width - padLeft - padRight;

            int y = padTop;

            // 1. 顶部栏（按实测文本宽度为「待读取」「详情」留足空间，杜绝切字）
            int headerH = ScalePx(22);
            _headerPanel.SetBounds(padLeft, y, contentWidth, headerH);
            int gripW = ScalePx(14);
            int pageTagW = Math.Max(ScalePx(40), TextRenderer.MeasureText(_pageTag.Text ?? "", _uiSmallBoldFont,
                Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + ScalePx(10));
            int hideW = ScalePx(22);
            int detailsW = Math.Max(ScalePx(36), TextRenderer.MeasureText(_detailsButton.Text ?? "详情", _uiSmallFont,
                Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + ScalePx(10));
            int hx = 0;
            _gripLabel.SetBounds(hx, 0, gripW, headerH);
            hx += gripW + ScalePx(2);
            _pageTag.SetBounds(hx, ScalePx(2), pageTagW, headerH - ScalePx(4));
            hx += pageTagW + ScalePx(5);
            int detailsX = contentWidth - hideW - detailsW - ScalePx(2);
            int srcW = Math.Max(ScalePx(50), detailsX - hx - ScalePx(4));
            _source.SetBounds(hx, 0, srcW, headerH);
            _detailsButton.SetBounds(detailsX, 0, detailsW, headerH);
            _hideButton.SetBounds(contentWidth - hideW, 0, hideW, headerH);
            y += headerH + gap;

            // 2. PO 胶囊 + 状态说明行（未检出 PO 时隐藏胶囊；若无其他状态文案则整行收起）
            bool showStatusRow = !_hidePoBadge || !string.IsNullOrWhiteSpace(_status.Text);
            _statusPanel.Visible = showStatusRow;
            if (showStatusRow)
            {
                int statusH = ScalePx(20);
                _statusPanel.SetBounds(padLeft, y, contentWidth, statusH);
                if (_hidePoBadge)
                {
                    _poBadge.Visible = false;
                    _status.SetBounds(0, 0, contentWidth, statusH);
                }
                else
                {
                    _poBadge.Visible = true;
                    int measuredBadge = TextRenderer.MeasureText(_poBadge.Text ?? "", _uiSmallBoldFont,
                        Size.Empty, TextFormatFlags.NoPadding).Width + ScalePx(12);
                    int badgeW = Math.Max(ScalePx(54), Math.Min(ScalePx(88), measuredBadge));
                    _poBadge.SetBounds(0, ScalePx(1), badgeW, statusH - ScalePx(2));
                    _status.SetBounds(badgeW + ScalePx(6), 0, Math.Max(ScalePx(40), contentWidth - badgeW - ScalePx(6)), statusH);
                }
                y += statusH + gap;
            }

            // 3. 完整流水号范围 + 成品字样卡片（按内容自适应高度，绝不截断）
            if (_rangeCard.HasVisibleContent)
            {
                _rangeCard.Visible = true;
                int cardH = _rangeCard.MeasurePreferredHeight(contentWidth, ScalePx);
                _rangeCard.SetBounds(padLeft, y, contentWidth, cardH);
                _rangeCard.LayoutChildren();
                y += cardH + gap;
            }
            else
            {
                _rangeCard.Visible = false;
            }

            // 4. 小巧精致主操作按钮行（24px 高、4px 间距，4 个核心按钮比例均衡）
            int btnH = ScalePx(24);
            int btnGap = ScalePx(4);
            _primaryRow.SetBounds(padLeft, y, contentWidth, btnH);
            int ocrW = Math.Max(ScalePx(46), MeasureButtonMinWidth(_ocrButton));
            int growW = (contentWidth - ocrW - btnGap * 3) / 3;
            int bx = 0;
            _readButton.SetBounds(bx, 0, growW, btnH);
            bx += growW + btnGap;
            _pasteFirst.SetBounds(bx, 0, growW, btnH);
            bx += growW + btnGap;
            _copyTemplate.SetBounds(bx, 0, contentWidth - bx - ocrW - btnGap, btnH);
            bx = _copyTemplate.Right + btnGap;
            _ocrButton.SetBounds(bx, 0, ocrW, btnH);
            y += btnH + ScalePx(5);

            // 4.5 方案 A 底部独立收尾行：保存关闭并送入监控 + 右侧「移动 | 复制」胶囊
            int sendH = ScalePx(26);
            int segPad = ScalePx(2);
            int modeOptW = Math.Max(ScalePx(34), Math.Max(MeasureButtonMinWidth(_modeMoveButton), MeasureButtonMinWidth(_modeCopyButton)) - ScalePx(2));
            int segW = modeOptW * 2 + segPad * 2 + ScalePx(2);
            _monitorRow.SetBounds(padLeft, y, contentWidth, sendH);
            _sendToMonitorButton.SetBounds(0, 0, Math.Max(ScalePx(120), contentWidth - segW - btnGap), sendH);
            _transferModePanel.SetBounds(contentWidth - segW, 0, segW, sendH);
            int innerH = Math.Max(ScalePx(18), sendH - segPad * 2);
            _modeMoveButton.SetBounds(segPad, segPad, modeOptW, innerH);
            _modeCopyButton.SetBounds(segPad + modeOptW + ScalePx(2), segPad, modeOptW, innerH);
            y += sendH;

            // 5. 详情展开区（23px 小巧子按钮 + 精准无边距绘制，绝不切字）
            if (_detailsExpanded)
            {
                y += ScalePx(6);
                int dy = 0;
                int previewH = MeasurePreviewHeight(contentWidth);
                _preview.SetBounds(0, dy, contentWidth, previewH);
                dy += previewH + ScalePx(5);

                int subBtnH = ScalePx(23);
                _reviewRow.SetBounds(0, dy, contentWidth, subBtnH);
                int pageBtnW = Math.Max(ScalePx(40), Math.Max(MeasureButtonMinWidth(_previous), MeasureButtonMinWidth(_next)));
                var regionsBtn = (Button)_reviewRow.Controls[2];
                var confirmBtn = (Button)_reviewRow.Controls[3];
                int remainReview = contentWidth - pageBtnW * 2 - btnGap * 3;
                int confirmMinW = MeasureButtonMinWidth(confirmBtn);
                int regionsW = Math.Max(MeasureButtonMinWidth(regionsBtn), Math.Min(remainReview - confirmMinW, (int)(remainReview * 0.45)));
                int rx = 0;
                _previous.SetBounds(rx, 0, pageBtnW, subBtnH);
                rx += pageBtnW + btnGap;
                _next.SetBounds(rx, 0, pageBtnW, subBtnH);
                rx += pageBtnW + btnGap;
                regionsBtn.SetBounds(rx, 0, regionsW, subBtnH);
                rx += regionsW + btnGap;
                confirmBtn.SetBounds(rx, 0, contentWidth - rx, subBtnH);
                dy += subBtnH + ScalePx(4);

                _extraRow.SetBounds(0, dy, contentWidth, subBtnH);
                var settingsBtn = (Button)_extraRow.Controls[2];
                int setW = Math.Max(ScalePx(48), MeasureButtonMinWidth(settingsBtn));
                int remainExtra = contentWidth - setW - btnGap * 2;
                int copyPoMinW = MeasureButtonMinWidth(_copyPo);
                int copyFirstW = Math.Max(MeasureButtonMinWidth(_copyFirst), Math.Min(remainExtra - copyPoMinW, (int)(remainExtra * 0.44)));
                int ex = 0;
                _copyFirst.SetBounds(ex, 0, copyFirstW, subBtnH);
                ex += copyFirstW + btnGap;
                _copyPo.SetBounds(ex, 0, contentWidth - ex - setW - btnGap, subBtnH);
                ex = _copyPo.Right + btnGap;
                settingsBtn.SetBounds(ex, 0, setW, subBtnH);
                dy += subBtnH;

                _detailsPanel.SetBounds(padLeft, y, contentWidth, dy);
                y += dy;
            }

            ClientSize = new Size(width, y + padBottom);
            MoveInsideScreen(Location);
            if (Visible && IsHandleCreated && PitStopFloatingNative.IsWindowEnabled(Handle))
                EnsureTopMost();
        }

        private int MeasureButtonMinWidth(Button button)
        {
            var measured = TextRenderer.MeasureText(button.Text ?? "", button.Font,
                Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            return measured.Width + ScalePx(12);
        }

        private int MeasurePreviewHeight(int contentWidth)
        {
            string text = string.IsNullOrWhiteSpace(_preview.Text) ? "暂无详情" : _preview.Text;
            var measured = TextRenderer.MeasureText(text, _monoFont,
                new Size(Math.Max(60, contentWidth - ScalePx(14)), 240),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            return Math.Max(ScalePx(44), Math.Min(ScalePx(110), measured.Height + ScalePx(12)));
        }

        private void MoveInsideScreen(Point desired)
        {
            var work = Screen.FromPoint(desired).WorkingArea;
            Location = new Point(
                Math.Max(work.Left, Math.Min(desired.X, work.Right - Width)),
                Math.Max(work.Top, Math.Min(desired.Y, work.Bottom - Height)));
        }

        private void ApplyStatusBadge(PitStopPoStatus status, bool hasDoc, bool hideBadge)
        {
            if (hideBadge)
            {
                _poBadge.Text = "";
                _poBadge.Visible = false;
                return;
            }
            _poBadge.Visible = true;
            if (!hasDoc)
            {
                _poBadge.Text = "就绪";
                _poBadge.BackColor = Color.FromArgb(241, 245, 249);
                _poBadge.ForeColor = Color.FromArgb(71, 84, 103);
                return;
            }

            switch (status)
            {
                case PitStopPoStatus.Consistent:
                    _poBadge.Text = "PO 一致";
                    _poBadge.BackColor = Color.FromArgb(236, 253, 243);
                    _poBadge.ForeColor = Color.FromArgb(21, 128, 61);
                    break;
                case PitStopPoStatus.Mismatch:
                    _poBadge.Text = "PO 冲突";
                    _poBadge.BackColor = Color.FromArgb(254, 242, 242);
                    _poBadge.ForeColor = Color.FromArgb(185, 28, 28);
                    break;
                case PitStopPoStatus.SingleSideOnly:
                    _poBadge.Text = "单侧 PO";
                    _poBadge.BackColor = Color.FromArgb(255, 250, 235);
                    _poBadge.ForeColor = Color.FromArgb(180, 83, 9);
                    break;
                case PitStopPoStatus.NotDetected:
                    _poBadge.Text = "未检出 PO";
                    _poBadge.BackColor = Color.FromArgb(242, 244, 247);
                    _poBadge.ForeColor = Color.FromArgb(51, 65, 85);
                    break;
                default:
                    _poBadge.Text = "PO 待核对";
                    _poBadge.BackColor = Color.FromArgb(255, 250, 235);
                    _poBadge.ForeColor = Color.FromArgb(180, 83, 9);
                    break;
            }
        }

        private static Color GetAccentColor(PitStopPoStatus status, bool hasDoc, bool hidePoBadge)
        {
            if (!hasDoc || hidePoBadge)
                return Color.FromArgb(59, 130, 246);
            switch (status)
            {
                case PitStopPoStatus.Consistent: return Color.FromArgb(22, 163, 74);
                case PitStopPoStatus.Mismatch: return Color.FromArgb(220, 38, 38);
                case PitStopPoStatus.NotDetected: return Color.FromArgb(100, 116, 139);
                default: return Color.FromArgb(217, 119, 6);
            }
        }

        private Button CreateActionButton(string text, PitStopHelperCommand command, bool primary = false, bool compact = false)
        {
            var button = new CrispFlatButton
            {
                Name = $"PitStop{command}",
                Text = text,
                FlatStyle = FlatStyle.Flat,
                Font = primary ? _uiSmallBoldFont : _uiSmallFont,
                UseVisualStyleBackColor = false,
                TabStop = false,
                Cursor = Cursors.Hand,
                Padding = Padding.Empty,
                Margin = Padding.Empty
            };
            button.FlatAppearance.BorderSize = 1;
            if (primary)
            {
                button.BackColor = Color.FromArgb(22, 119, 255);
                button.ForeColor = Color.White;
                button.FlatAppearance.BorderColor = Color.FromArgb(22, 119, 255);
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(9, 88, 217);
                button.FlatAppearance.MouseDownBackColor = Color.FromArgb(0, 62, 179);
            }
            else
            {
                button.BackColor = compact ? Color.FromArgb(250, 251, 253) : Color.White;
                button.ForeColor = Color.FromArgb(24, 34, 48);
                button.FlatAppearance.BorderColor = Color.FromArgb(213, 220, 230);
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(241, 245, 249);
                button.FlatAppearance.MouseDownBackColor = Color.FromArgb(226, 232, 240);
            }
            button.Click += (_, _) => Command?.Invoke(command);
            return button;
        }

        private static void StyleCopyButton(Button button, bool readyGreen)
        {
            if (readyGreen)
            {
                button.BackColor = Color.FromArgb(236, 253, 243);
                button.ForeColor = Color.FromArgb(21, 128, 61);
                button.FlatAppearance.BorderColor = Color.FromArgb(134, 239, 172);
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(220, 252, 231);
            }
            else
            {
                button.BackColor = Color.White;
                button.ForeColor = Color.FromArgb(24, 34, 48);
                button.FlatAppearance.BorderColor = Color.FromArgb(213, 220, 230);
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(241, 245, 249);
            }
        }

        private Button CreateModeToggleButton(string name, string text, PitStopHelperCommand command)
        {
            var button = new CrispFlatButton
            {
                Name = name,
                Text = text,
                FlatStyle = FlatStyle.Flat,
                Font = _uiSmallFont,
                UseVisualStyleBackColor = false,
                TabStop = false,
                Cursor = Cursors.Hand,
                Padding = Padding.Empty,
                Margin = Padding.Empty
            };
            button.FlatAppearance.BorderSize = 0;
            button.Click += (_, _) => Command?.Invoke(command);
            return button;
        }

        private void StyleModeToggleButton(Button button, bool active)
        {
            if (active)
            {
                button.Font = _uiSmallBoldFont;
                button.BackColor = Color.White;
                button.ForeColor = Color.FromArgb(21, 128, 61);
                button.FlatAppearance.BorderSize = 1;
                button.FlatAppearance.BorderColor = Color.FromArgb(187, 247, 208);
                button.FlatAppearance.MouseOverBackColor = Color.White;
            }
            else
            {
                button.Font = _uiSmallFont;
                button.BackColor = Color.FromArgb(241, 245, 249);
                button.ForeColor = Color.FromArgb(100, 116, 139);
                button.FlatAppearance.BorderSize = 0;
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(226, 232, 240);
            }
        }

        private Button CreateGhostButton(string name, string text)
        {
            var button = new CrispFlatButton
            {
                Name = name,
                Text = text,
                FlatStyle = FlatStyle.Flat,
                Font = _uiSmallFont,
                BackColor = Color.White,
                ForeColor = Color.FromArgb(71, 84, 103),
                UseVisualStyleBackColor = false,
                TabStop = false,
                Cursor = Cursors.Hand,
                Padding = Padding.Empty
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(241, 245, 249);
            button.FlatAppearance.MouseDownBackColor = Color.FromArgb(226, 232, 240);
            return button;
        }

        /// <summary>
        /// 消除 WinForms 原生 Button 默认内边距在小尺寸/高 DPI 下切掉汉字边缘的问题，确保所有按钮单行精准居中。
        /// </summary>
        private sealed class CrispFlatButton : Button
        {
            private bool _hovered;
            private bool _pressed;

            public CrispFlatButton()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            }

            protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnMouseDown(MouseEventArgs mevent)
            {
                if (mevent.Button == MouseButtons.Left) { _pressed = true; Invalidate(); }
                base.OnMouseDown(mevent);
            }
            protected override void OnMouseUp(MouseEventArgs mevent) { _pressed = false; Invalidate(); base.OnMouseUp(mevent); }

            protected override void OnPaint(PaintEventArgs pevent)
            {
                var g = pevent.Graphics;
                Color bg = BackColor;
                if (!Enabled)
                    bg = Color.FromArgb(248, 250, 252);
                else if (_pressed && FlatAppearance.MouseDownBackColor != Color.Empty)
                    bg = FlatAppearance.MouseDownBackColor;
                else if (_hovered && FlatAppearance.MouseOverBackColor != Color.Empty)
                    bg = FlatAppearance.MouseOverBackColor;

                using (var brush = new SolidBrush(bg))
                    g.FillRectangle(brush, ClientRectangle);

                if (FlatAppearance.BorderSize > 0)
                {
                    Color border = Enabled
                        ? (FlatAppearance.BorderColor != Color.Empty ? FlatAppearance.BorderColor : Color.FromArgb(213, 220, 230))
                        : Color.FromArgb(226, 232, 240);
                    using (var pen = new Pen(border, 1f))
                        g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                }

                Color fg = Enabled ? ForeColor : Color.FromArgb(148, 163, 184);
                TextRenderer.DrawText(g, Text ?? "", Font, ClientRectangle, fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }

        private void BindDrag(Control control)
        {
            control.MouseDown += (_, e) =>
            {
                if (e.Button != MouseButtons.Left)
                    return;
                EnsureTopMost();
                _dragOrigin = PointToClient(control.PointToScreen(e.Location));
                _dragSource = control;
                control.Capture = true;
            };
            control.MouseMove += (_, e) =>
            {
                if (_dragOrigin is Point origin && _dragSource == control)
                {
                    if ((e.Button & MouseButtons.Left) == 0)
                    {
                        FinishDrag(control, commitPosition: false);
                        return;
                    }
                    Point cursor = control.PointToScreen(e.Location);
                    Location = new Point(cursor.X - origin.X, cursor.Y - origin.Y);
                }
            };
            control.MouseCaptureChanged += (_, _) =>
            {
                if (_dragSource == control)
                    FinishDrag(control, commitPosition: false);
            };
            control.MouseUp += (_, _) =>
            {
                if (_dragOrigin == null || _dragSource != control)
                    return;
                FinishDrag(control, commitPosition: true);
            };
        }

        private void FinishDrag(Control control, bool commitPosition)
        {
            _dragOrigin = null;
            _dragSource = null;
            if (control.Capture)
                control.Capture = false;
            MoveInsideScreen(Location);
            if (commitPosition)
                PositionChanged?.Invoke(Location);
        }

        private int ScalePx(int px96) => (int)Math.Round(px96 * DeviceDpi / 96.0);

        private static bool TryGetPdf(DragEventArgs args, out string path)
        {
            path = null;
            if (!(args.Data?.GetData(DataFormats.FileDrop) is string[] files) || files.Length != 1 ||
                !files[0].EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                return false;
            path = files[0];
            return true;
        }

        /// <summary>
        /// 完整展示流水号起止范围（短号单行、长号起/止上下对齐并高亮前缀与变动位，绝不截断）、按需前缀开关条及成品字样信息。
        /// </summary>
        private sealed class SerialRangeCard : Control
        {
            private const string RangeArrow = " → ";
            private const TextFormatFlags CodeFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            private readonly Font _smallFont;
            private readonly Font _smallBoldFont;
            private readonly Font _monoFont;
            private readonly Font _monoBoldFont;
            private readonly ToolTip _tips;
            private readonly PrefixToggleBar _prefixBar;
            private readonly CrispFlatButton _quickReleaseButton;

            private string _firstCode;
            private string _lastCode;
            private PitStopSerialCounter _counter;
            private string _countTag;
            private PitStopSerialStyleInfo _styleInfo;
            private bool _hasDocument;
            private string _activeOutputPrefix = "";
            private bool _showPrefixToggle;
            private bool _canQuickRelease;
            private bool _isManuallyReleased;

            public SerialRangeCard(Font smallFont, Font smallBoldFont, Font monoFont, Font monoBoldFont,
                ToolTip tips, Action onTogglePrefix, Action onQuickRelease)
            {
                _smallFont = smallFont;
                _smallBoldFont = smallBoldFont;
                _monoFont = monoFont;
                _monoBoldFont = monoBoldFont;
                _tips = tips;
                DoubleBuffered = true;
                BackColor = Color.FromArgb(248, 250, 252);

                _prefixBar = new PrefixToggleBar(smallFont, smallBoldFont, monoBoldFont, onTogglePrefix)
                {
                    Name = "PitStopToggleSerialPrefix",
                    Visible = false
                };
                Controls.Add(_prefixBar);

                _quickReleaseButton = new CrispFlatButton
                {
                    Name = "PitStopQuickRelease",
                    Text = "确认放行",
                    Font = smallBoldFont,
                    FlatStyle = FlatStyle.Flat,
                    UseVisualStyleBackColor = false,
                    BackColor = Color.FromArgb(255, 251, 235),
                    ForeColor = Color.FromArgb(180, 83, 9),
                    Cursor = Cursors.Hand,
                    TabStop = false,
                    Visible = false
                };
                _quickReleaseButton.FlatAppearance.BorderSize = 1;
                _quickReleaseButton.FlatAppearance.BorderColor = Color.FromArgb(245, 158, 11);
                _quickReleaseButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(254, 243, 199);
                _quickReleaseButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(253, 230, 138);
                _quickReleaseButton.Click += (_, _) => onQuickRelease?.Invoke();
                _tips?.SetToolTip(_quickReleaseButton, "按首码确认放行：保留首码并输入放行数量，解锁「填变量」和「复制字段」");
                Controls.Add(_quickReleaseButton);
            }

            public bool HasVisibleContent =>
                _hasDocument && (!string.IsNullOrWhiteSpace(_firstCode) || _counter != null || _styleInfo != null || _showPrefixToggle);

            public string TooltipText { get; private set; } = "";

            private string EffectiveFirst => _counter?.FirstCode ?? _firstCode ?? "";
            private string EffectiveLast => _counter?.LastCode ?? _lastCode ?? "";

            public void UpdateContent(string firstCode, string lastCode, PitStopSerialCounter counter,
                int copiesPerNumber, int startPage, PitStopSerialStyleInfo styleInfo, bool hasDocument,
                string detectedPrefix, string activeOutputPrefix, bool showPrefixToggle, bool isCustomPrefix,
                bool canQuickRelease = false, bool isManuallyReleased = false)
            {
                _firstCode = firstCode;
                _lastCode = lastCode;
                _counter = counter;
                _styleInfo = styleInfo;
                _hasDocument = hasDocument;
                _activeOutputPrefix = activeOutputPrefix ?? "";
                _showPrefixToggle = hasDocument && showPrefixToggle && !string.IsNullOrEmpty(detectedPrefix);
                _canQuickRelease = hasDocument && canQuickRelease && counter == null;
                _isManuallyReleased = hasDocument && isManuallyReleased && counter != null;

                if (_showPrefixToggle)
                {
                    bool enabled = !string.IsNullOrEmpty(_activeOutputPrefix);
                    _prefixBar.UpdateState(detectedPrefix, enabled, isCustomPrefix);
                    _prefixBar.Visible = true;
                    string modeLabel = isCustomPrefix ? "自定义输出前缀" : "原稿检出前缀";
                    string spaceHint = detectedPrefix.EndsWith(" ", StringComparison.Ordinal) ? "（末尾含空格）" : "";
                    _tips?.SetToolTip(_prefixBar,
                        $"{modeLabel}「{detectedPrefix}」{spaceHint}，点击切换是否在输出中附带（自动记住偏好）");
                }
                else
                {
                    _prefixBar.UpdateState("", false, false);
                    _prefixBar.Visible = false;
                }

                if (counter != null)
                {
                    long offset = counter.GetOffset(Math.Max(1, startPage));
                    string offsetStr = offset >= 0 ? "+" + offset.ToString(CultureInfo.InvariantCulture)
                        : offset.ToString(CultureInfo.InvariantCulture);
                    if (_isManuallyReleased)
                    {
                        _countTag = copiesPerNumber > 1
                            ? $"{counter.Count}号×{copiesPerNumber}份 · 已放行"
                            : $"{counter.Count}号 · 已放行";
                    }
                    else
                    {
                        _countTag = copiesPerNumber > 1
                            ? $"{counter.Count}号×{copiesPerNumber}份={counter.Count * copiesPerNumber} · {counter.Width}位"
                            : $"{counter.Count}号 · {counter.Width}位 · {offsetStr}";
                    }
                }
                else
                {
                    _countTag = "";
                }

                string rangeText = string.IsNullOrWhiteSpace(EffectiveLast)
                    ? EffectiveFirst
                    : $"{EffectiveFirst} → {EffectiveLast}";
                string styleText = FormatStylePlainText(styleInfo);
                Text = string.IsNullOrWhiteSpace(styleText) ? rangeText : $"{rangeText} | {styleText}";

                string tip = string.IsNullOrWhiteSpace(rangeText) ? "未识别流水号范围" : "流水号范围：" + rangeText;
                if (!string.IsNullOrWhiteSpace(_countTag))
                    tip += "\n统计：" + _countTag;
                if (styleInfo != null)
                {
                    if (styleInfo.HasStyle)
                    {
                        tip += $"\n{StyleTitle(styleInfo)}：{styleInfo.FontName ?? "未知字体"} {styleInfo.FormatSizePt() ?? ""}";
                        if (!string.IsNullOrWhiteSpace(styleInfo.MatchedText))
                            tip += $"（样本：{styleInfo.MatchedText}）";
                    }
                    else if (styleInfo.IsOutlinedOrMissing)
                    {
                        tip += "\n成品字样：成品区未检出明文流水号（可能已转曲）";
                    }
                }
                TooltipText = tip;
                LayoutChildren();
                Invalidate();
            }

            public int MeasurePreferredHeight(int width, Func<int, int> scale)
            {
                int h = scale(6); // top padding
                bool hasRange = !string.IsNullOrWhiteSpace(EffectiveFirst);
                if (hasRange)
                {
                    h += _canQuickRelease ? scale(19) : scale(16); // header row ("流水号范围" + countTag / 确认放行)
                    h += scale(3);
                    var lines = LayoutCodeLines(width - scale(7) * 2, scale(22));
                    h += CodeLineHeight(scale) * (lines.First.Count + (lines.Stacked ? lines.Last.Count : 0));
                    if (lines.Stacked)
                        h += scale(2);
                }
                if (_showPrefixToggle)
                {
                    if (hasRange)
                        h += scale(5);
                    h += scale(24);
                }
                if (HasStyleRow)
                {
                    if (hasRange || _showPrefixToggle)
                        h += scale(5);
                    h += scale(19);
                }
                h += scale(6); // bottom padding
                return Math.Max(scale(32), h);
            }

            public void LayoutChildren()
            {
                int s(int px) => (int)Math.Round(px * DeviceDpi / 96.0);
                int padX = s(7);
                int innerW = Math.Max(s(80), Width - padX * 2);
                int y = s(5);
                bool hasRange = !string.IsNullOrWhiteSpace(EffectiveFirst);

                if (_canQuickRelease && hasRange)
                {
                    int textW = TextRenderer.MeasureText(_quickReleaseButton.Text ?? "确认放行", _smallBoldFont,
                        Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                    int btnW = Math.Max(s(58), textW + s(14));
                    int btnH = s(18);
                    _quickReleaseButton.SetBounds(Math.Max(padX, Width - padX - btnW), s(3), btnW, btnH);
                    _quickReleaseButton.Visible = true;
                }
                else
                {
                    _quickReleaseButton.Visible = false;
                }

                if (!_showPrefixToggle)
                {
                    _prefixBar.Visible = false;
                    return;
                }

                if (hasRange)
                {
                    y += (_canQuickRelease ? s(19) : s(16)) + s(3);
                    int codeLineH = CodeLineHeight(s);
                    var lines = LayoutCodeLines(innerW, s(22));
                    y += codeLineH * (lines.First.Count + (lines.Stacked ? lines.Last.Count : 0));
                    if (lines.Stacked)
                        y += s(2);
                    y += s(5);
                }
                _prefixBar.SetBounds(padX, y, innerW, s(24));
                _prefixBar.Visible = true;
            }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                LayoutChildren();
            }

            private bool HasStyleRow => _styleInfo != null && (_styleInfo.HasStyle || _styleInfo.IsOutlinedOrMissing);

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;

                int s(int px) => (int)Math.Round(px * DeviceDpi / 96.0);
                using (var bg = new SolidBrush(Color.FromArgb(248, 250, 252)))
                    g.FillRectangle(bg, ClientRectangle);
                using (var bd = new Pen(Color.FromArgb(226, 232, 240)))
                    g.DrawRectangle(bd, 0, 0, Width - 1, Height - 1);

                int padX = s(7);
                int y = s(5);
                int innerW = Width - padX * 2;
                bool hasRange = !string.IsNullOrWhiteSpace(EffectiveFirst);

                if (hasRange)
                {
                    // 顶部标签 + 计数胶囊
                    TextRenderer.DrawText(g, "流水号范围", _smallBoldFont, new Point(padX, y),
                        Color.FromArgb(100, 116, 139), TextFormatFlags.NoPadding);

                    if (!string.IsNullOrEmpty(_countTag))
                    {
                        var tagSize = TextRenderer.MeasureText(_countTag, _smallBoldFont, Size.Empty, TextFormatFlags.NoPadding);
                        int tagW = tagSize.Width + s(8);
                        int tagH = s(15);
                        var tagRect = new Rectangle(Width - padX - tagW, y - s(1), tagW, tagH);
                        Color bgColor = _isManuallyReleased ? Color.FromArgb(236, 253, 243) : Color.FromArgb(239, 246, 255);
                        Color bdColor = _isManuallyReleased ? Color.FromArgb(134, 239, 172) : Color.FromArgb(219, 234, 254);
                        Color fgColor = _isManuallyReleased ? Color.FromArgb(21, 128, 61) : Color.FromArgb(29, 78, 216);
                        using (var tb = new SolidBrush(bgColor))
                        using (var tp = new Pen(bdColor))
                        {
                            g.FillRectangle(tb, tagRect);
                            g.DrawRectangle(tp, tagRect);
                        }
                        TextRenderer.DrawText(g, _countTag, _smallBoldFont, tagRect,
                            fgColor,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    }

                    y += (_canQuickRelease ? s(19) : s(16)) + s(3);

                    int codeLineH = CodeLineHeight(s);
                    var lines = LayoutCodeLines(innerW, s(22));
                    if (lines.Stacked)
                    {
                        DrawCodeTag(g, "起", padX, y, codeLineH, s);
                        y = DrawCodeLines(g, lines.First, padX + s(22), y, codeLineH) + s(2);
                        DrawCodeTag(g, "止", padX, y, codeLineH, s);
                        y = DrawCodeLines(g, lines.Last, padX + s(22), y, codeLineH);
                    }
                    else if (lines.Last.Count == 0)
                    {
                        y = DrawCodeLines(g, lines.First, padX, y, codeLineH);
                    }
                    else
                    {
                        int x = DrawHighlightedCode(g, lines.First[0], 0, padX, y);
                        TextRenderer.DrawText(g, RangeArrow, _monoFont, new Point(x, y),
                            Color.FromArgb(148, 163, 184), CodeFlags);
                        DrawHighlightedCode(g, lines.Last[0], 0, x + ArrowWidth, y);
                        y += codeLineH;
                    }
                }

                if (_showPrefixToggle)
                {
                    if (hasRange)
                        y += s(5);
                    y += s(24);
                }

                if (HasStyleRow)
                {
                    if (hasRange || _showPrefixToggle)
                    {
                        y += s(3);
                        using (var dash = new Pen(Color.FromArgb(226, 232, 240)) { DashStyle = DashStyle.Dash })
                            g.DrawLine(dash, padX, y, Width - padX, y);
                        y += s(4);
                    }
                    DrawStyleRow(g, padX, y, innerW, s);
                }
            }

            private int CodeLineHeight(Func<int, int> scale) =>
                Math.Max(scale(16), TextRenderer.MeasureText("0", _monoBoldFont).Height + scale(1));

            private int CodeWidth(string value) =>
                TextRenderer.MeasureText(value, _monoBoldFont, Size.Empty, CodeFlags).Width;

            private int ArrowWidth => TextRenderer.MeasureText(RangeArrow, _monoFont, Size.Empty, CodeFlags).Width;

            private (IReadOnlyList<string> First, IReadOnlyList<string> Last, bool Stacked) LayoutCodeLines(
                int width, int labelWidth)
            {
                string first = EffectiveFirst;
                string last = EffectiveLast;
                if (string.IsNullOrWhiteSpace(last))
                    return (WrapCode(first, width), Array.Empty<string>(), false);

                bool stacked = first.Length + last.Length > 20 || CodeWidth(first) + ArrowWidth + CodeWidth(last) > width;
                return stacked
                    ? (WrapCode(first, width - labelWidth), WrapCode(last, width - labelWidth), true)
                    : (new[] { first }, new[] { last }, false);
            }

            private IReadOnlyList<string> WrapCode(string code, int width)
            {
                var lines = new List<string>();
                for (int start = 0; start < code.Length;)
                {
                    int low = 1;
                    int high = code.Length - start;
                    while (low < high)
                    {
                        int length = low + (high - low + 1) / 2;
                        if (CodeWidth(code.Substring(start, length)) <= width)
                            low = length;
                        else
                            high = length - 1;
                    }
                    lines.Add(code.Substring(start, low));
                    start += low;
                }
                return lines;
            }

            private void DrawCodeTag(Graphics g, string label, int x, int y, int lineH, Func<int, int> s)
            {
                int tagW = s(17);
                int tagH = s(14);
                var tagRect = new Rectangle(x, y + (lineH - tagH) / 2, tagW, tagH);
                using (var tb = new SolidBrush(Color.FromArgb(226, 232, 240)))
                    g.FillRectangle(tb, tagRect);
                TextRenderer.DrawText(g, label, _smallBoldFont, tagRect, Color.FromArgb(71, 85, 105),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            private int DrawCodeLines(Graphics g, IReadOnlyList<string> lines, int x, int y, int lineHeight)
            {
                int offset = 0;
                foreach (var line in lines)
                {
                    DrawHighlightedCode(g, line, offset, x, y);
                    offset += line.Length;
                    y += lineHeight;
                }
                return y;
            }

            private int DrawHighlightedCode(Graphics g, string line, int offset, int x, int y)
            {
                int activePrefixLen = _activeOutputPrefix?.Length ?? 0;
                int varStart = _counter != null ? (_counter.Prefix?.Length ?? 0) : -1;
                int varEnd = _counter != null ? varStart + _counter.Width : -1;

                // 计算当前行内需要分段绘制的切分点：附带前缀（绿底）与递增变动位（蓝底）互不重叠。
                int pfxStart = Math.Max(0, 0 - offset);
                int pfxEnd = Math.Min(line.Length, Math.Max(0, activePrefixLen - offset));
                int vStart = varStart >= 0 ? Math.Max(0, varStart - offset) : 0;
                int vEnd = varStart >= 0 ? Math.Min(line.Length, Math.Max(0, varEnd - offset)) : 0;

                int cursor = 0;
                if (pfxEnd > pfxStart)
                {
                    if (pfxStart > cursor)
                        x = DrawCodeSpan(g, line.Substring(cursor, pfxStart - cursor), x, y, SpanStyle.Normal);
                    x = DrawCodeSpan(g, line.Substring(pfxStart, pfxEnd - pfxStart), x, y, SpanStyle.Prefix);
                    cursor = pfxEnd;
                }
                if (vEnd > vStart && vStart >= cursor)
                {
                    if (vStart > cursor)
                        x = DrawCodeSpan(g, line.Substring(cursor, vStart - cursor), x, y, SpanStyle.Normal);
                    x = DrawCodeSpan(g, line.Substring(vStart, vEnd - vStart), x, y, SpanStyle.Variable);
                    cursor = vEnd;
                }
                if (cursor < line.Length)
                    x = DrawCodeSpan(g, line.Substring(cursor), x, y, SpanStyle.Normal);
                return x;
            }

            private enum SpanStyle { Normal, Prefix, Variable }

            private int DrawCodeSpan(Graphics g, string value, int x, int y, SpanStyle style)
            {
                if (value.Length == 0)
                    return x;
                var size = TextRenderer.MeasureText(value, _monoBoldFont, Size.Empty, CodeFlags);
                if (style == SpanStyle.Variable)
                {
                    using (var brush = new SolidBrush(Color.FromArgb(219, 234, 254)))
                        g.FillRectangle(brush, x, y, size.Width, size.Height);
                }
                else if (style == SpanStyle.Prefix)
                {
                    using (var brush = new SolidBrush(Color.FromArgb(220, 252, 231)))
                        g.FillRectangle(brush, x, y, size.Width, size.Height);
                }
                Color foreColor = style == SpanStyle.Variable
                    ? Color.FromArgb(29, 78, 216)
                    : style == SpanStyle.Prefix
                        ? Color.FromArgb(21, 128, 61)
                        : Color.FromArgb(15, 23, 42);
                TextRenderer.DrawText(g, value, _monoBoldFont, new Point(x, y), foreColor, CodeFlags);
                return x + size.Width;
            }

            private void DrawStyleRow(Graphics g, int x, int y, int maxWidth, Func<int, int> s)
            {
                string title = StyleTitle(_styleInfo);
                var titleSize = TextRenderer.MeasureText(title, _smallFont, Size.Empty, TextFormatFlags.NoPadding);
                int rowH = s(17);
                TextRenderer.DrawText(g, title, _smallFont, new Rectangle(x, y, titleSize.Width + s(2), rowH),
                    Color.FromArgb(100, 116, 139), TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                int cx = x + titleSize.Width + s(6);

                if (_styleInfo.HasStyle)
                {
                    int rightEdge = x + maxWidth;
                    string sizeText = _styleInfo.FormatSizePt();
                    int sizeChipW = 0;
                    if (!string.IsNullOrEmpty(sizeText))
                    {
                        sizeChipW = TextRenderer.MeasureText(sizeText, _monoBoldFont, Size.Empty, TextFormatFlags.NoPadding).Width + s(10);
                        sizeChipW = Math.Min(sizeChipW, Math.Max(0, rightEdge - cx));
                    }

                    string fontText = string.IsNullOrWhiteSpace(_styleInfo.FontName) ? "未知字体" : _styleInfo.FontName;
                    // 优先预留右侧 pt 字号标签的宽度，剩余宽度再给字体名框并允许省略号截断，防止字号被挤出边界。
                    int availableForFont = rightEdge - cx - (sizeChipW > 0 ? sizeChipW + s(5) : 0);
                    if (availableForFont >= s(24))
                    {
                        int fontMeasureW = TextRenderer.MeasureText(fontText, _monoFont, Size.Empty, TextFormatFlags.NoPadding).Width + s(10);
                        int fontChipW = Math.Min(availableForFont, fontMeasureW);
                        var fontRect = new Rectangle(cx, y, fontChipW, rowH);
                        using (var fb = new SolidBrush(Color.White))
                        using (var fp = new Pen(Color.FromArgb(213, 220, 230)))
                        {
                            g.FillRectangle(fb, fontRect);
                            g.DrawRectangle(fp, fontRect);
                        }
                        TextRenderer.DrawText(g, fontText, _monoFont,
                            new Rectangle(fontRect.X + s(4), fontRect.Y, Math.Max(8, fontRect.Width - s(8)), fontRect.Height),
                            Color.FromArgb(30, 41, 59),
                            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                        cx += fontChipW + s(5);
                    }

                    if (sizeChipW > 0 && cx + sizeChipW <= rightEdge)
                    {
                        var sizeRect = new Rectangle(cx, y, sizeChipW, rowH);
                        using (var sb = new SolidBrush(Color.FromArgb(245, 243, 255)))
                        using (var sp = new Pen(Color.FromArgb(221, 214, 254)))
                        {
                            g.FillRectangle(sb, sizeRect);
                            g.DrawRectangle(sp, sizeRect);
                        }
                        TextRenderer.DrawText(g, sizeText, _monoBoldFont, sizeRect,
                            Color.FromArgb(109, 40, 217),
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    }
                }
                else if (_styleInfo.IsOutlinedOrMissing)
                {
                    const string warn = "成品号已转曲或未检出";
                    int warnW = Math.Min(x + maxWidth - cx,
                        TextRenderer.MeasureText(warn, _smallFont, Size.Empty, TextFormatFlags.NoPadding).Width + s(10));
                    var warnRect = new Rectangle(cx, y, warnW, rowH);
                    using (var wb = new SolidBrush(Color.FromArgb(255, 251, 235)))
                    using (var wp = new Pen(Color.FromArgb(253, 230, 138)))
                    {
                        g.FillRectangle(wb, warnRect);
                        g.DrawRectangle(wp, warnRect);
                    }
                    TextRenderer.DrawText(g, warn, _smallFont, warnRect,
                        Color.FromArgb(146, 64, 14),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
            }

            private static string FormatStylePlainText(PitStopSerialStyleInfo styleInfo)
            {
                if (styleInfo == null)
                    return "";
                if (styleInfo.HasStyle)
                    return $"{StyleTitle(styleInfo)}：{styleInfo.FontName ?? "未知字体"} {styleInfo.FormatSizePt() ?? ""}".Trim();
                if (styleInfo.IsOutlinedOrMissing)
                    return "成品号已转曲或未检出";
                return "";
            }

            private static string StyleTitle(PitStopSerialStyleInfo styleInfo) =>
                styleInfo.IsFromProductArea ? "成品字样" : "来源待核对";
        }

        /// <summary>
        /// 方案 A：仅当识别到原稿前缀（或存在自定义前缀）时在范围卡片内呈现的前缀开关条。
        /// </summary>
        private sealed class PrefixToggleBar : Control
        {
            private readonly Font _smallFont;
            private readonly Font _smallBoldFont;
            private readonly Font _monoBoldFont;
            private readonly Action _onToggle;

            private string _prefix = "";
            private bool _enabled;
            private bool _isCustom;
            private bool _hovered;

            public PrefixToggleBar(Font smallFont, Font smallBoldFont, Font monoBoldFont, Action onToggle)
            {
                _smallFont = smallFont;
                _smallBoldFont = smallBoldFont;
                _monoBoldFont = monoBoldFont;
                _onToggle = onToggle;
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
                TabStop = false;
            }

            public void UpdateState(string prefix, bool enabled, bool isCustom)
            {
                _prefix = prefix ?? "";
                _enabled = enabled;
                _isCustom = isCustom;
                string label = _prefix.Trim();
                Text = string.IsNullOrEmpty(label) ? "" : $"{label} {(_enabled ? "已附带" : "不附带")}";
                Invalidate();
            }

            protected override void OnClick(EventArgs e)
            {
                base.OnClick(e);
                _onToggle?.Invoke();
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                _hovered = true;
                Invalidate();
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hovered = false;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int s(int px) => (int)Math.Round(px * DeviceDpi / 96.0);

                var outer = new Rectangle(0, 0, Width - 1, Height - 1);
                Color bgColor = _enabled
                    ? Color.FromArgb(240, 253, 244)
                    : (_hovered ? Color.FromArgb(252, 253, 255) : Color.White);
                Color borderColor = _enabled
                    ? (_hovered ? Color.FromArgb(74, 222, 128) : Color.FromArgb(134, 239, 172))
                    : (_hovered ? Color.FromArgb(148, 163, 184) : Color.FromArgb(226, 232, 240));

                using (var path = CreateRoundedRect(outer, s(4)))
                using (var bg = new SolidBrush(bgColor))
                using (var pen = new Pen(borderColor, 1f))
                {
                    g.FillPath(bg, path);
                    g.DrawPath(pen, path);
                }

                int padX = s(6);

                // 右侧：拨动开关 + 状态文字
                int trackW = s(28);
                int trackH = s(15);
                int trackX = Width - padX - trackW;
                int trackY = (Height - trackH) / 2;
                var trackRect = new Rectangle(trackX, trackY, trackW, trackH);
                using (var trackPath = CreateRoundedRect(trackRect, trackH / 2))
                using (var trackBrush = new SolidBrush(_enabled ? Color.FromArgb(22, 163, 74) : Color.FromArgb(203, 213, 225)))
                {
                    g.FillPath(trackBrush, trackPath);
                }

                int thumbMargin = s(2);
                int thumbSize = Math.Max(s(8), trackH - thumbMargin * 2);
                int thumbX = _enabled ? trackX + trackW - thumbMargin - thumbSize : trackX + thumbMargin;
                int thumbY = trackY + (trackH - thumbSize) / 2;
                var thumbRect = new Rectangle(thumbX, thumbY, thumbSize, thumbSize);
                using (var thumbBrush = new SolidBrush(Color.White))
                using (var thumbPen = new Pen(Color.FromArgb(36, 15, 23, 42), 1f))
                {
                    g.FillEllipse(thumbBrush, thumbRect);
                    g.DrawEllipse(thumbPen, thumbRect);
                }

                string stateText = _enabled ? "已附带" : "不附带";
                var stateSize = TextRenderer.MeasureText(stateText, _smallBoldFont, Size.Empty, TextFormatFlags.NoPadding);
                int stateX = trackX - s(5) - stateSize.Width;
                TextRenderer.DrawText(g, stateText, _smallBoldFont,
                    new Rectangle(stateX, 0, stateSize.Width + s(2), Height),
                    _enabled ? Color.FromArgb(21, 128, 61) : Color.FromArgb(100, 116, 139),
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                // 左侧：标签 + 前缀代码徽章
                string caption = _isCustom ? "自定义前缀" : "原稿前缀";
                Font captionFont = _enabled ? _smallBoldFont : _smallFont;
                var capSize = TextRenderer.MeasureText(caption, captionFont, Size.Empty, TextFormatFlags.NoPadding);
                int cx = padX;
                TextRenderer.DrawText(g, caption, captionFont,
                    new Rectangle(cx, 0, capSize.Width + s(2), Height),
                    _enabled ? Color.FromArgb(21, 128, 61) : Color.FromArgb(100, 116, 139),
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                cx += capSize.Width + s(6);

                string badgeText = _prefix.TrimEnd();
                if (badgeText.Length == 0)
                    badgeText = _prefix;
                int maxBadgeW = Math.Max(0, stateX - s(6) - cx);
                if (maxBadgeW >= s(22))
                {
                    int measuredW = TextRenderer.MeasureText(badgeText, _monoBoldFont, Size.Empty,
                        TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width + s(10);
                    int badgeW = Math.Min(maxBadgeW, measuredW);
                    int badgeH = s(16);
                    var badgeRect = new Rectangle(cx, (Height - badgeH) / 2, badgeW, badgeH);
                    using (var badgePath = CreateRoundedRect(badgeRect, s(3)))
                    using (var bb = new SolidBrush(_enabled ? Color.FromArgb(220, 252, 231) : Color.FromArgb(241, 245, 249)))
                    using (var bp = new Pen(_enabled ? Color.FromArgb(74, 222, 128) : Color.FromArgb(203, 213, 225)))
                    {
                        g.FillPath(bb, badgePath);
                        g.DrawPath(bp, badgePath);
                    }
                    TextRenderer.DrawText(g, badgeText, _monoBoldFont,
                        new Rectangle(badgeRect.X + s(3), badgeRect.Y, Math.Max(8, badgeRect.Width - s(6)), badgeRect.Height),
                        _enabled ? Color.FromArgb(22, 101, 52) : Color.FromArgb(51, 65, 85),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                }
            }

            private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
            {
                var path = new GraphicsPath();
                int d = Math.Max(2, Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height)));
                path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
                path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
                path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
                path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                return path;
            }
        }
    }
}
