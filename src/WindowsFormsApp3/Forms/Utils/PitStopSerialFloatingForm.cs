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
        PasteFirst, ToggleSerialPrefix, ToggleSkipVerifySerialPrefix, FinishedSize, SendToMonitor, SetTransferMove, SetTransferCopy, ToggleAutoTagColor, RecolorFirstCode,
        ToggleAutoDuplicateCopies, SetAutoDuplicatePatternContinuous, SetAutoDuplicatePatternAlternating,
        SelectExcelTable, ClearExcelTable, ResetExcelReadProgress, SyncExcelReadProgress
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
        public string PoBadgeText { get; set; }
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
        public bool SkipVerifySerialPrefix { get; set; }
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
        private const int BaseWidth = 292;
        private const int DropShadowStyle = 0x00020000;

        private readonly Panel _cardContainer;
        private readonly EdgeDockHandleControl _edgeHandle;
        private readonly Panel _headerPanel;
        private readonly Label _gripLabel;
        private readonly Label _pageTag;
        private readonly Label _source;
        private readonly Label _headerCountTag;
        private readonly CrispFlatButton _quickReleaseButton;
        private readonly CrispFlatButton _excelButton;
        private readonly PinToggleButton _pinButton;
        private readonly Button _detailsButton;
        private readonly Button _hideButton;

        private readonly Panel _statusPanel;
        private readonly Label _poBadge;
        private readonly Label _status;

        private readonly Panel _excelStrip;
        private readonly Label _excelNameLabel;
        private readonly Label _excelProgressTag;
        private readonly CrispFlatButton _excelChangeButton;
        private readonly CrispFlatButton _excelClearButton;
        private readonly ContextMenuStrip _excelStripMenu;
        private bool _excelLoaded;
        private string _excelFileName = "";
        private int _excelReadCount;
        private int _excelTotalStyles;
        private string _excelTooltipDetails = "";

        private readonly SerialRangeCard _rangeCard;

        private readonly Panel _autoTagRow;
        private readonly AutoTagCheckButton _autoTagToggle;
        private readonly CrispFlatButton _autoDuplicateButton;
        private readonly ContextMenuStrip _autoDuplicateMenu;
        private readonly ToolStripMenuItem _autoDuplicateContinuousItem;
        private readonly ToolStripMenuItem _autoDuplicateAlternatingItem;
        private readonly CrispFlatButton _recolorButton;
        private bool _autoTagColorEnabled = true;
        private bool _firstCodeTagged;
        private bool _firstCodeColorBusy;
        private bool _canRecolorFirstCode;
        private bool _autoDuplicateVisible;
        private bool _autoDuplicateEnabled;
        private bool _autoDuplicateAlternatingCycle;
        private int _currentCopiesPerNumber = 1;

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
        private bool _canQuickRelease;
        private bool _isManuallyReleased;
        private bool _pausedOnOtherTab;
        private bool _baseCanPasteFirst;
        private string _baseStatusText = "";
        private Color _baseStatusColor = Color.FromArgb(71, 84, 103);
        private bool _isDragHovering;
        private readonly Timer _topMostWatchdog;
        private readonly Timer _edgeDockTimer;
        private PitStopDockEdge _dockEdge = PitStopDockEdge.None;
        private bool _dockPinned;
        private bool _isEdgeCollapsed;
        private int _edgeLeaveTicks;
        private Size _expandedSize;
        private Point _expandedAnchor;

        public event Action<PitStopHelperCommand> Command;
        public event Action<string> FileDropped;
        public event Action<Point> PositionChanged;
        public event Action<PitStopDockEdge, bool> DockStateChanged;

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
            _headerCountTag = new Label
            {
                Name = "PitStopHeaderCount",
                Text = "",
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = _uiSmallBoldFont,
                Visible = false,
                Cursor = Cursors.SizeAll
            };
            _quickReleaseButton = new CrispFlatButton
            {
                Name = "PitStopQuickRelease",
                Text = "确认放行",
                Font = _uiSmallBoldFont,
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
            _quickReleaseButton.Click += (_, _) => Command?.Invoke(PitStopHelperCommand.QuickRelease);
            _tips.SetToolTip(_quickReleaseButton, "按首码确认放行：保留首码并输入放行数量，解锁「填变量」和「复制字段」");

            _excelButton = new CrispFlatButton
            {
                Name = "PitStopSelectExcel",
                Text = "表",
                Font = _uiSmallBoldFont,
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                Cursor = Cursors.Hand,
                TabStop = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            _excelButton.FlatAppearance.BorderSize = 1;
            _excelButton.Click += (_, _) => Command?.Invoke(PitStopHelperCommand.SelectExcelTable);

            _pinButton = new PinToggleButton(() => ToggleEdgePin())
            {
                Name = "PitStopPinDock"
            };
            _detailsButton = CreateGhostButton("PitStopDetails", "详情");
            _detailsButton.Click += (_, _) => ToggleDetails();
            _hideButton = CreateGhostButton("PitStopHide", "×");
            _hideButton.AccessibleName = "隐藏悬浮条";
            _hideButton.Click += (_, _) => Hide();

            _headerPanel.Controls.AddRange(new Control[]
            {
                _gripLabel, _pageTag, _source, _headerCountTag, _quickReleaseButton, _excelButton, _pinButton, _detailsButton, _hideButton
            });
            BindDrag(_headerPanel);
            BindDrag(_gripLabel);
            BindDrag(_pageTag);
            BindDrag(_source);
            BindDrag(_headerCountTag);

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

            // 2.5 方案 A：Excel 对照表状态条（未选表时完全隐藏、0 增高；选表后显示表名、已读款数如 1/27、换表与卸载）
            _excelStripMenu = new ContextMenuStrip();
            var excelMenuChange = new ToolStripMenuItem("更换 Excel 表格…");
            excelMenuChange.Click += (_, _) => Command?.Invoke(PitStopHelperCommand.SelectExcelTable);
            var excelMenuSync = new ToolStripMenuItem("立即写入标记到表格");
            excelMenuSync.Click += (_, _) => Command?.Invoke(PitStopHelperCommand.SyncExcelReadProgress);
            var excelMenuReset = new ToolStripMenuItem("重置已读款数（并清空表格标记）");
            excelMenuReset.Click += (_, _) => Command?.Invoke(PitStopHelperCommand.ResetExcelReadProgress);
            var excelMenuClear = new ToolStripMenuItem("卸载当前表格");
            excelMenuClear.Click += (_, _) => Command?.Invoke(PitStopHelperCommand.ClearExcelTable);
            _excelStripMenu.Items.AddRange(new ToolStripItem[] { excelMenuChange, excelMenuSync, excelMenuReset, new ToolStripSeparator(), excelMenuClear });

            _excelStrip = new Panel
            {
                Name = "PitStopExcelStrip",
                BackColor = Color.FromArgb(236, 253, 243),
                Visible = false,
                ContextMenuStrip = _excelStripMenu
            };
            _excelStrip.Paint += (s, e) =>
            {
                Color borderColor = (_excelTotalStyles > 0 && _excelReadCount >= _excelTotalStyles)
                    ? Color.FromArgb(34, 197, 94)
                    : Color.FromArgb(134, 239, 172);
                using (var pen = new Pen(borderColor))
                    e.Graphics.DrawRectangle(pen, 0, 0, _excelStrip.Width - 1, _excelStrip.Height - 1);
            };
            _excelNameLabel = new Label
            {
                Name = "PitStopExcelName",
                Text = "",
                AutoSize = false,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.FromArgb(21, 128, 61),
                BackColor = Color.Transparent,
                Font = _uiSmallBoldFont,
                ContextMenuStrip = _excelStripMenu
            };
            _excelProgressTag = new Label
            {
                Name = "PitStopExcelProgress",
                Text = "",
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = _uiSmallBoldFont,
                ContextMenuStrip = _excelStripMenu
            };
            _excelChangeButton = new CrispFlatButton
            {
                Name = "PitStopExcelChange",
                Text = "换表",
                Font = _uiSmallBoldFont,
                FlatStyle = FlatStyle.Flat,
                TabStop = false,
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false,
                BackColor = Color.White,
                ForeColor = Color.FromArgb(21, 128, 61),
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            _excelChangeButton.FlatAppearance.BorderSize = 1;
            _excelChangeButton.FlatAppearance.BorderColor = Color.FromArgb(134, 239, 172);
            _excelChangeButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(220, 252, 231);
            _excelChangeButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(187, 247, 208);
            _excelChangeButton.Click += (_, _) => Command?.Invoke(PitStopHelperCommand.SelectExcelTable);

            _excelClearButton = new CrispFlatButton
            {
                Name = "PitStopExcelClear",
                Text = "×",
                Font = _uiSmallBoldFont,
                FlatStyle = FlatStyle.Flat,
                TabStop = false,
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false,
                BackColor = Color.Transparent,
                ForeColor = Color.FromArgb(21, 128, 61),
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            _excelClearButton.FlatAppearance.BorderSize = 0;
            _excelClearButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(254, 226, 226);
            _excelClearButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(254, 202, 202);
            _excelClearButton.Click += (_, _) => Command?.Invoke(PitStopHelperCommand.ClearExcelTable);
            _tips.SetToolTip(_excelChangeButton, "更换 Excel 流水号对照表（也可直接将 .xlsx 拖入悬浮窗）");
            _tips.SetToolTip(_excelClearButton, "卸载当前 Excel 表格，恢复仅从 PDF 原文识别");
            _excelStrip.Controls.AddRange(new Control[] { _excelNameLabel, _excelProgressTag, _excelChangeButton, _excelClearButton });
            ApplyExcelLookupVisuals();

            // 3. 紧凑流水号范围 + 合并底栏（字样与前缀开关同一行，省高度不遮稿）
            _rangeCard = new SerialRangeCard(_uiSmallFont, _uiSmallBoldFont, _monoFont, _monoBoldFont, _tips,
                () => Command?.Invoke(PitStopHelperCommand.ToggleSerialPrefix),
                () => Command?.Invoke(PitStopHelperCommand.ToggleSkipVerifySerialPrefix))
            {
                Name = "PitStopSerialRange"
            };

            // 3.5 首码自动标色行（方案 C：左侧勾选开关 + 右侧手动标色/重标小按钮）
            _autoTagRow = new Panel { Name = "PitStopAutoTagRow", BackColor = Color.FromArgb(253, 242, 248) };
            _autoTagRow.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(251, 207, 232)))
                    e.Graphics.DrawRectangle(pen, 0, 0, _autoTagRow.Width - 1, _autoTagRow.Height - 1);
            };
            _autoTagToggle = new AutoTagCheckButton(_uiSmallBoldFont, () => Command?.Invoke(PitStopHelperCommand.ToggleAutoTagColor))
            {
                Name = "PitStopAutoTagToggle"
            };
            _tips.SetToolTip(_autoTagToggle, "开启后，每次「读当前页」或拖入 PDF 将自动把成品正文区首个码标为专色 PitStop（备用显示色 C0 M88 Y0 K0，不受文件 ICC 影响）");

            // 方案 C：检测到一式多份时，并入标色行右侧显示紧凑「自动补份:开/关」按钮（不增加额外行高，右键可切 1122/123123 页序）
            _autoDuplicateMenu = new ContextMenuStrip();
            _autoDuplicateContinuousItem = new ToolStripMenuItem("1122 同号连出（默认）");
            _autoDuplicateContinuousItem.Click += (_, _) => Command?.Invoke(PitStopHelperCommand.SetAutoDuplicatePatternContinuous);
            _autoDuplicateAlternatingItem = new ToolStripMenuItem("123123 整套循环");
            _autoDuplicateAlternatingItem.Click += (_, _) => Command?.Invoke(PitStopHelperCommand.SetAutoDuplicatePatternAlternating);
            _autoDuplicateMenu.Items.AddRange(new ToolStripItem[] { _autoDuplicateContinuousItem, _autoDuplicateAlternatingItem });

            _autoDuplicateButton = new CrispFlatButton
            {
                Name = "PitStopAutoDuplicateCopies",
                Text = "自动补份:关",
                Font = _uiSmallBoldFont,
                FlatStyle = FlatStyle.Flat,
                TabStop = false,
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                Visible = false,
                ContextMenuStrip = _autoDuplicateMenu
            };
            _autoDuplicateButton.FlatAppearance.BorderSize = 1;
            _autoDuplicateButton.Click += (_, _) => Command?.Invoke(PitStopHelperCommand.ToggleAutoDuplicateCopies);

            _recolorButton = new CrispFlatButton
            {
                Name = "PitStopRecolorFirstCode",
                Text = "标色",
                Font = _uiSmallBoldFont,
                FlatStyle = FlatStyle.Flat,
                TabStop = false,
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                Enabled = false
            };
            _recolorButton.FlatAppearance.BorderSize = 1;
            _recolorButton.Click += (_, _) => Command?.Invoke(PitStopHelperCommand.RecolorFirstCode);
            _autoTagRow.Controls.AddRange(new Control[] { _autoTagToggle, _autoDuplicateButton, _recolorButton });
            ApplyFirstCodeColorVisuals();
            ApplyAutoDuplicateVisuals();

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

            // 4.5 底部独立收尾行（保存并移至/复制至监控路径 + 右侧移动/复制切换胶囊；待读取时自动收起）
            _monitorRow = new Panel { BackColor = Color.White };
            _sendToMonitorButton = CreateActionButton("✓ 保存并移至监控", PitStopHelperCommand.SendToMonitor);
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
            _tips.SetToolTip(_modeCopyButton, "不改动原路径文件，直接导出当前编辑结果（缺份时一并补齐）到监控路径并关闭标签页");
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

            _cardContainer = new Panel
            {
                Name = "PitStopCardContainer",
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                AllowDrop = true
            };
            _cardContainer.Paint += (_, e) => PaintCardFrame(e.Graphics, _cardContainer.ClientSize);
            _cardContainer.Controls.AddRange(new Control[]
            {
                _headerPanel, _statusPanel, _excelStrip, _rangeCard, _autoTagRow, _primaryRow, _monitorRow, _detailsPanel
            });

            _edgeHandle = new EdgeDockHandleControl(
                () => _dockEdge,
                () => CurrentStatusDotColor(),
                () => HasEdgeAlertHighlight(),
                () =>
                {
                    if (_isEdgeCollapsed)
                        SetEdgeCollapsed(false);
                })
            {
                Name = "PitStopEdgeHandle",
                Dock = DockStyle.Fill,
                Visible = false,
                AllowDrop = true
            };

            Controls.AddRange(new Control[] { _cardContainer, _edgeHandle });

            BindFileDrop(this);
            BindFileDrop(_cardContainer);
            BindFileDrop(_edgeHandle);

            _topMostWatchdog = new Timer { Interval = 800 };
            _topMostWatchdog.Tick += (_, _) =>
            {
                if (Visible && IsHandleCreated && PitStopFloatingNative.IsWindowEnabled(Handle) && !IsNativeTopMost())
                {
                    EnsureTopMost();
                }
            };

            _edgeDockTimer = new Timer { Interval = 120 };
            _edgeDockTimer.Tick += (_, _) =>
            {
                if (Visible && _dockEdge != PitStopDockEdge.None)
                    EvaluateEdgeDock(Bounds.Contains(Cursor.Position));
            };

            UpdatePinButtonVisuals();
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
            UpdateEdgeTimerRunning();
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
            if (!_isEdgeCollapsed)
                PaintCardFrame(e.Graphics, ClientSize);
        }

        private void PaintCardFrame(Graphics g, Size size)
        {
            if (size.Width <= 1 || size.Height <= 1)
                return;
            int barWidth = ScalePx(3);
            Color accent = _canQuickRelease
                ? Color.FromArgb(217, 119, 6)
                : (_firstCodeTagged && _hasPdfPage && _poStatus != PitStopPoStatus.Mismatch
                    ? Color.FromArgb(224, 30, 132)
                    : GetAccentColor(_poStatus, _hasDocument, _hidePoBadge));
            using (var barBrush = new SolidBrush(accent))
                g.FillRectangle(barBrush, 0, 0, barWidth, size.Height);

            using (var borderPen = new Pen(_isDragHovering ? Color.FromArgb(22, 119, 255) : Color.FromArgb(192, 203, 216),
                _isDragHovering ? 2f : 1f))
                g.DrawRectangle(borderPen, 0, 0, size.Width - 1, size.Height - 1);
        }

        public void RestorePosition(PitStopSerialOptions options)
        {
            _dockEdge = options?.DockEdge ?? PitStopDockEdge.None;
            _dockPinned = options?.DockPinned ?? false;
            Point desired = new Point(options?.Left ?? Cursor.Position.X, options?.Top ?? Cursor.Position.Y);
            MoveInsideScreen(desired);
            _isEdgeCollapsed = _dockEdge != PitStopDockEdge.None && !ShouldKeepExpandedDueToState() &&
                (!Visible || !Bounds.Contains(Cursor.Position));
            ApplyDockedGeometry();
            UpdatePinButtonVisuals();
            UpdateEdgeTimerRunning();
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
            _currentCopiesPerNumber = model.HasDocument ? Math.Max(1, model.CopiesPerNumber) : 1;
            _autoDuplicateVisible = model.HasDocument && _currentCopiesPerNumber > 1;
            _canQuickRelease = model.HasDocument && model.CanQuickRelease && model.Counter == null;
            _isManuallyReleased = model.HasDocument && model.IsManuallyReleased && model.Counter != null;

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

            // 顶栏右侧：待放行时显示琥珀色「确认放行」；正常/已放行时显示精简号数胶囊
            if (_canQuickRelease)
            {
                _quickReleaseButton.Visible = true;
                _headerCountTag.Visible = false;
                _headerCountTag.Text = "";
            }
            else if (model.HasDocument && model.Counter != null)
            {
                _quickReleaseButton.Visible = false;
                string countText = _isManuallyReleased
                    ? $"{model.Counter.Count}号·已放行"
                    : (model.CopiesPerNumber > 1
                        ? $"{model.Counter.Count}号×{model.CopiesPerNumber}"
                        : $"{model.Counter.Count}号");
                _headerCountTag.Text = countText;
                _headerCountTag.BackColor = _isManuallyReleased
                    ? Color.FromArgb(236, 253, 243)
                    : Color.FromArgb(239, 246, 255);
                _headerCountTag.ForeColor = _isManuallyReleased
                    ? Color.FromArgb(21, 128, 61)
                    : Color.FromArgb(29, 78, 216);
                _headerCountTag.Visible = true;
                long offset = model.Counter.GetOffset(Math.Max(1, model.StartPage));
                string offsetStr = offset >= 0 ? "+" + offset.ToString(CultureInfo.InvariantCulture)
                    : offset.ToString(CultureInfo.InvariantCulture);
                _tips.SetToolTip(_headerCountTag,
                    $"{model.Counter.Count} 号 × {Math.Max(1, model.CopiesPerNumber)} 份 · {model.Counter.Width} 位 · Offset {offsetStr}");
            }
            else
            {
                _quickReleaseButton.Visible = false;
                _headerCountTag.Visible = false;
                _headerCountTag.Text = "";
            }

            ApplyStatusBadge(model.PoStatus, model.HasDocument, _hidePoBadge, model.PoBadgeText);
            _pausedOnOtherTab = false;
            _baseCanPasteFirst = model.CanCopyTemplate;
            _baseStatusColor = _canQuickRelease
                ? Color.FromArgb(180, 83, 9)
                : (_isManuallyReleased ? Color.FromArgb(21, 128, 61) : Color.FromArgb(71, 84, 103));
            _status.ForeColor = _baseStatusColor;
            ShowStatus(model.StatusMessage ?? "", relayout: false);

            _rangeCard.UpdateContent(model.FirstCode, model.LastCode, model.Counter,
                model.CopiesPerNumber, model.StartPage, model.ProductStyle, model.HasDocument,
                model.DetectedPrefix, model.ActiveOutputPrefix, model.ShowPrefixToggle, model.IsCustomPrefix,
                model.SkipVerifySerialPrefix);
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

            // 动态步骤聚焦：未读稿时「读当前页」为主蓝；读到可填稿件后「填变量」升为主蓝、「读当前页」退为浅蓝、「复制字段」清爽白底
            StylePrimaryWorkflowButtons(model.HasDocument, model.CanCopyTemplate);
            ApplyAutoDuplicateVisuals();
            ApplySendToMonitorVisuals();
            ApplyFirstCodeColorVisuals();

            Relayout();
            InvalidateVisuals();
            if (_dockEdge != PitStopDockEdge.None)
                EvaluateEdgeDock(Visible && Bounds.Contains(Cursor.Position));
        }

        internal void UpdateFirstCodeColorState(bool autoTagEnabled, bool isTagged, bool busy, bool canTag, string taggedSummary = null)
        {
            _autoTagColorEnabled = autoTagEnabled;
            _firstCodeTagged = isTagged;
            _firstCodeColorBusy = busy;
            _canRecolorFirstCode = canTag;
            ApplyFirstCodeColorVisuals(taggedSummary);
            InvalidateVisuals();
        }

        private void ApplyFirstCodeColorVisuals(string taggedSummary = null)
        {
            _autoTagToggle.IsChecked = _autoTagColorEnabled;
            _autoTagToggle.Enabled = !_firstCodeColorBusy;
            _autoTagToggle.Invalidate();

            bool canClick = _canRecolorFirstCode && !_firstCodeColorBusy;
            _recolorButton.Enabled = canClick;
            _recolorButton.Text = _firstCodeColorBusy ? "标色中" : (_firstCodeTagged ? "重标" : "标色");

            if (_firstCodeColorBusy)
            {
                _recolorButton.BackColor = Color.FromArgb(252, 231, 243);
                _recolorButton.ForeColor = Color.FromArgb(190, 24, 93);
                _recolorButton.FlatAppearance.BorderColor = Color.FromArgb(244, 114, 182);
            }
            else if (canClick && _firstCodeTagged)
            {
                _recolorButton.BackColor = Color.FromArgb(224, 30, 132);
                _recolorButton.ForeColor = Color.White;
                _recolorButton.FlatAppearance.BorderColor = Color.FromArgb(190, 24, 93);
                _recolorButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(190, 24, 93);
                _recolorButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(157, 23, 77);
            }
            else if (canClick)
            {
                _recolorButton.BackColor = Color.White;
                _recolorButton.ForeColor = Color.FromArgb(190, 24, 93);
                _recolorButton.FlatAppearance.BorderColor = Color.FromArgb(249, 168, 212);
                _recolorButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(252, 231, 243);
                _recolorButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(251, 207, 232);
            }
            else
            {
                _recolorButton.BackColor = Color.FromArgb(253, 242, 248);
                _recolorButton.ForeColor = Color.FromArgb(203, 175, 190);
                _recolorButton.FlatAppearance.BorderColor = Color.FromArgb(245, 224, 236);
            }

            string tip = !string.IsNullOrWhiteSpace(taggedSummary)
                ? taggedSummary
                : "直接将 PDF 成品正文区首个码改为专色 PitStop（C0 M88 Y0 K0，按前缀开关决定是否含前缀，不改说明区）";
            _tips.SetToolTip(_recolorButton, tip);
        }

        internal bool IsAutoDuplicateButtonVisible => _autoDuplicateVisible;

        internal bool IsAutoDuplicateEnabled => _autoDuplicateEnabled;

        internal bool IsExcelStripVisible => _excelLoaded;

        internal string ExcelProgressText => _excelProgressTag.Text;

        internal bool IsSkipVerifyPrefixActive => _rangeCard.SkipVerifySerialPrefix;

        internal void UpdateExcelLookupState(bool loaded, string fileName, int readCount, int totalStyles, string tooltipDetails = null)
        {
            _excelLoaded = loaded;
            _excelFileName = fileName ?? "";
            _excelReadCount = Math.Max(0, readCount);
            _excelTotalStyles = Math.Max(0, totalStyles);
            _excelTooltipDetails = tooltipDetails ?? "";
            ApplyExcelLookupVisuals();
            Relayout();
            InvalidateVisuals();
        }

        private void ApplyExcelLookupVisuals()
        {
            if (_excelLoaded)
            {
                bool allDone = _excelTotalStyles > 0 && _excelReadCount >= _excelTotalStyles;
                _excelButton.Text = "表";
                _excelButton.BackColor = Color.FromArgb(236, 253, 243);
                _excelButton.ForeColor = Color.FromArgb(21, 128, 61);
                _excelButton.FlatAppearance.BorderColor = Color.FromArgb(134, 239, 172);
                _excelButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(220, 252, 231);
                _excelButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(187, 247, 208);

                _excelNameLabel.Text = $"表: {_excelFileName}";
                _excelProgressTag.Text = allDone
                    ? $"✓ {_excelReadCount}/{_excelTotalStyles}"
                    : $"{_excelReadCount}/{_excelTotalStyles}";
                if (allDone)
                {
                    _excelProgressTag.BackColor = Color.FromArgb(22, 163, 74);
                    _excelProgressTag.ForeColor = Color.White;
                }
                else if (_excelReadCount > 0)
                {
                    _excelProgressTag.BackColor = Color.FromArgb(220, 252, 231);
                    _excelProgressTag.ForeColor = Color.FromArgb(21, 128, 61);
                }
                else
                {
                    _excelProgressTag.BackColor = Color.White;
                    _excelProgressTag.ForeColor = Color.FromArgb(21, 128, 61);
                }

                string tip = string.IsNullOrWhiteSpace(_excelTooltipDetails)
                    ? $"当前对照表：{_excelFileName}（已读 {_excelReadCount}/{_excelTotalStyles} 款，同款不重复计数；右键可重置计数）"
                    : _excelTooltipDetails;
                _tips.SetToolTip(_excelButton, tip);
                _tips.SetToolTip(_excelStrip, tip);
                _tips.SetToolTip(_excelNameLabel, tip);
                _tips.SetToolTip(_excelProgressTag, tip);
            }
            else
            {
                _excelButton.Text = "表";
                _excelButton.BackColor = Color.FromArgb(248, 250, 252);
                _excelButton.ForeColor = Color.FromArgb(71, 85, 105);
                _excelButton.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
                _excelButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(236, 253, 243);
                _excelButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(220, 252, 231);
                _excelNameLabel.Text = "";
                _excelProgressTag.Text = "";
                _tips.SetToolTip(_excelButton, "导入 Excel 流水号对照表（也可直接将 .xlsx 拖入悬浮窗）");
            }
            _excelStrip.Invalidate();
        }

        internal void UpdateAutoDuplicateState(bool enabled, bool alternatingCycle)
        {
            _autoDuplicateEnabled = enabled;
            _autoDuplicateAlternatingCycle = alternatingCycle;
            ApplyAutoDuplicateVisuals();
            ApplySendToMonitorVisuals();
            Relayout();
            InvalidateVisuals();
        }

        private void ApplyAutoDuplicateVisuals()
        {
            _autoDuplicateButton.Visible = _autoDuplicateVisible;
            _autoDuplicateButton.Enabled = !_sendToMonitorBusy;
            _autoDuplicateButton.Text = _autoDuplicateEnabled ? "自动补份:开" : "自动补份:关";
            _autoTagToggle.CompactLabel = _autoDuplicateVisible;
            _autoTagToggle.Invalidate();

            if (_autoDuplicateEnabled)
            {
                _autoDuplicateButton.BackColor = Color.FromArgb(79, 70, 229);
                _autoDuplicateButton.ForeColor = Color.White;
                _autoDuplicateButton.FlatAppearance.BorderColor = Color.FromArgb(67, 56, 202);
                _autoDuplicateButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(67, 56, 202);
                _autoDuplicateButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(55, 48, 163);
            }
            else
            {
                _autoDuplicateButton.BackColor = Color.White;
                _autoDuplicateButton.ForeColor = Color.FromArgb(71, 85, 105);
                _autoDuplicateButton.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
                _autoDuplicateButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(238, 242, 255);
                _autoDuplicateButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(224, 231, 255);
            }

            _autoDuplicateContinuousItem.Checked = !_autoDuplicateAlternatingCycle;
            _autoDuplicateAlternatingItem.Checked = _autoDuplicateAlternatingCycle;

            string patternDesc = _autoDuplicateAlternatingCycle ? "123123 整套循环" : "1122 同号连出";
            string stateDesc = _autoDuplicateEnabled ? "已开启" : "未开启";
            _tips.SetToolTip(_autoDuplicateButton,
                $"一式{_currentCopiesPerNumber}份自动补份（{stateDesc} · {patternDesc}）：\n" +
                $"开启后，点「保存并移至/复制至监控」若检测到文件仅缺份数（尺寸与首尾码均正常），\n" +
                $"将免弹窗直接按「{patternDesc}」复制补齐并送入监控目录。\n" +
                $"右键此按钮可切换 1122 / 123123 页序。");
        }

        internal void UpdateSendToMonitorState(bool copyMode, string monitorDirectory, bool busy = false)
        {
            _sendToMonitorCopy = copyMode;
            _monitorDirectoryHint = monitorDirectory;
            _sendToMonitorBusy = busy;
            ApplyAutoDuplicateVisuals();
            ApplySendToMonitorVisuals();
        }

        private void ApplySendToMonitorVisuals()
        {
            bool canSend = _hasPdfPage && !_sendToMonitorBusy;
            string verb = _sendToMonitorCopy ? "复制" : "移动";
            bool autoDupArmed = _autoDuplicateVisible && _autoDuplicateEnabled;
            _sendToMonitorButton.Text = _sendToMonitorBusy
                ? $"正在保存并{verb}…"
                : autoDupArmed
                    ? (_sendToMonitorCopy ? "✓ 保存·补份并复制监控" : "✓ 保存·补份并移至监控")
                    : (_sendToMonitorCopy ? "✓ 保存并复制至监控" : "✓ 保存并移至监控");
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
            string autoDupHint = autoDupArmed
                ? $"\n已开启缺份直补：若仅缺一式{_currentCopiesPerNumber}份，免弹窗直接补齐后送出。"
                : "";
            _tips.SetToolTip(_sendToMonitorButton,
                $"自动保存 Acrobat 文档 → 核对三项 → 关闭标签页 → {verb}到监控路径：\n{targetDesc}{autoDupHint}");
        }

        public void ShowStatus(string message) => ShowStatus(message, relayout: true);

        private void ShowStatus(string message, bool relayout)
        {
            if (!_pausedOnOtherTab)
                _baseStatusText = message ?? "";
            _status.Text = message ?? "";
            _tips.SetToolTip(_status, _status.Text);
            bool shouldShowPanel = !_hidePoBadge || !string.IsNullOrWhiteSpace(_status.Text);
            bool needsMultiLineRelayout = _canQuickRelease || _poStatus == PitStopPoStatus.Mismatch || _pausedOnOtherTab;
            if (relayout && (_statusPanel.Visible != shouldShowPanel || needsMultiLineRelayout))
                Relayout();
        }

        /// <summary>
        /// Acrobat 切到其他标签页但原稿仍在后台打开时：保留原稿全部信息，仅临时锁住「填变量」并醒目提示防串稿；
        /// 切回原稿后立即自动恢复。
        /// </summary>
        internal void SetOtherTabPaused(bool paused, string pauseMessage = null)
        {
            string targetMsg = pauseMessage ?? "当前已切到其他 PDF，切回原稿可继续操作（或点「读当前页」切换）";
            if (_pausedOnOtherTab == paused && (!paused || string.Equals(_status.Text, targetMsg, StringComparison.Ordinal)))
                return;

            _pausedOnOtherTab = paused;
            if (paused)
            {
                _pasteFirst.Enabled = false;
                StylePrimaryWorkflowButtons(_hasDocument, false);
                _status.ForeColor = Color.FromArgb(180, 83, 9);
                _status.Text = targetMsg;
                _tips.SetToolTip(_status, _status.Text);
            }
            else
            {
                _pasteFirst.Enabled = _baseCanPasteFirst;
                StylePrimaryWorkflowButtons(_hasDocument, _baseCanPasteFirst);
                _status.ForeColor = _baseStatusColor;
                _status.Text = _baseStatusText ?? "";
                _tips.SetToolTip(_status, _status.Text);
            }

            Relayout();
            Invalidate();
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
            InvalidateVisuals();
            if (_dockEdge != PitStopDockEdge.None)
                EvaluateEdgeDock(Visible && Bounds.Contains(Cursor.Position));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _topMostWatchdog.Stop();
                _topMostWatchdog.Dispose();
                _edgeDockTimer.Stop();
                _edgeDockTimer.Dispose();
                _tips.Dispose();
                _autoDuplicateMenu.Dispose();
                _excelStripMenu.Dispose();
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
            int padLeft = ScalePx(9);
            int padRight = ScalePx(7);
            int padTop = ScalePx(6);
            int padBottom = ScalePx(7);
            int gap = ScalePx(4);
            int contentWidth = width - padLeft - padRight;

            int y = padTop;

            // 1. 顶部栏（黄金版 1：左页码+文件名，右紧凑号数/确认放行+详情+×）
            int headerH = ScalePx(20);
            _headerPanel.SetBounds(padLeft, y, contentWidth, headerH);
            int gripW = ScalePx(12);
            int pageTagW = Math.Max(ScalePx(36), TextRenderer.MeasureText(_pageTag.Text ?? "", _uiSmallBoldFont,
                Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + ScalePx(10));
            int hideW = ScalePx(20);
            int pinW = ScalePx(20);
            int detailsW = Math.Max(ScalePx(34), TextRenderer.MeasureText(_detailsButton.Text ?? "详情", _uiSmallFont,
                Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + ScalePx(10));

            int rightEdge = contentWidth;
            _hideButton.SetBounds(rightEdge - hideW, 0, hideW, headerH);
            rightEdge -= hideW + ScalePx(1);
            _detailsButton.SetBounds(rightEdge - detailsW, 0, detailsW, headerH);
            rightEdge -= detailsW + ScalePx(2);
            _pinButton.SetBounds(rightEdge - pinW, 0, pinW, headerH);
            rightEdge -= pinW + ScalePx(2);
            int excelBtnW = ScalePx(22);
            int excelBtnH = ScalePx(17);
            _excelButton.SetBounds(rightEdge - excelBtnW, (headerH - excelBtnH) / 2, excelBtnW, excelBtnH);
            rightEdge -= excelBtnW + ScalePx(3);

            if (_quickReleaseButton.Visible)
            {
                int relW = Math.Max(ScalePx(56), TextRenderer.MeasureText(_quickReleaseButton.Text ?? "确认放行", _uiSmallBoldFont,
                    Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + ScalePx(12));
                int relH = ScalePx(18);
                _quickReleaseButton.SetBounds(rightEdge - relW, (headerH - relH) / 2, relW, relH);
                rightEdge -= relW + ScalePx(4);
            }
            else if (_headerCountTag.Visible && !string.IsNullOrEmpty(_headerCountTag.Text))
            {
                int cntW = Math.Max(ScalePx(34), TextRenderer.MeasureText(_headerCountTag.Text, _uiSmallBoldFont,
                    Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + ScalePx(10));
                int cntH = ScalePx(17);
                _headerCountTag.SetBounds(rightEdge - cntW, (headerH - cntH) / 2, cntW, cntH);
                rightEdge -= cntW + ScalePx(4);
            }

            int hx = 0;
            _gripLabel.SetBounds(hx, 0, gripW, headerH);
            hx += gripW + ScalePx(2);
            _pageTag.SetBounds(hx, ScalePx(1), pageTagW, headerH - ScalePx(2));
            hx += pageTagW + ScalePx(4);
            int srcW = Math.Max(ScalePx(36), rightEdge - hx);
            _source.SetBounds(hx, 0, srcW, headerH);
            y += headerH + gap;

            // 2. PO 胶囊 + 状态说明行（未检出 PO 且无状态文案时整行收起）
            bool showStatusRow = !_hidePoBadge || !string.IsNullOrWhiteSpace(_status.Text);
            _statusPanel.Visible = showStatusRow;
            if (showStatusRow)
            {
                bool expandWarningLines = _canQuickRelease || _poStatus == PitStopPoStatus.Mismatch || _pausedOnOtherTab;
                int badgeW = 0;
                if (!_hidePoBadge)
                {
                    int measuredBadge = TextRenderer.MeasureText(_poBadge.Text ?? "", _uiSmallBoldFont,
                        Size.Empty, TextFormatFlags.NoPadding).Width + ScalePx(10);
                    badgeW = Math.Max(ScalePx(50), Math.Min(ScalePx(84), measuredBadge));
                }

                int textAvailW = _hidePoBadge
                    ? contentWidth
                    : Math.Max(ScalePx(40), contentWidth - badgeW - ScalePx(5));
                int singleLineH = ScalePx(18);
                int statusH = singleLineH;
                if (expandWarningLines && !string.IsNullOrWhiteSpace(_status.Text))
                {
                    var measured = TextRenderer.MeasureText(_status.Text, _uiSmallFont,
                        new Size(textAvailW, ScalePx(54)),
                        TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
                    statusH = Math.Max(singleLineH, Math.Min(ScalePx(52), measured.Height + ScalePx(4)));
                }

                _status.AutoEllipsis = !expandWarningLines;
                _status.TextAlign = statusH > singleLineH ? ContentAlignment.TopLeft : ContentAlignment.MiddleLeft;
                _statusPanel.SetBounds(padLeft, y, contentWidth, statusH);
                if (_hidePoBadge)
                {
                    _poBadge.Visible = false;
                    _status.SetBounds(0, 0, contentWidth, statusH);
                }
                else
                {
                    _poBadge.Visible = true;
                    _poBadge.SetBounds(0, ScalePx(1), badgeW, singleLineH - ScalePx(2));
                    _status.SetBounds(badgeW + ScalePx(5), 0, textAvailW, statusH);
                }
                y += statusH + gap;
            }

            // 2.5 方案 A：Excel 对照表绿条（仅选表后显示，未选表时 0 增高）
            _excelStrip.Visible = _excelLoaded;
            if (_excelLoaded)
            {
                int stripH = ScalePx(23);
                int stripPad = ScalePx(3);
                int stripBtnH = Math.Max(ScalePx(16), stripH - ScalePx(5));
                int stripBtnY = (stripH - stripBtnH) / 2;
                _excelStrip.SetBounds(padLeft, y, contentWidth, stripH);

                int clearW = ScalePx(18);
                int changeW = Math.Max(ScalePx(34), MeasureButtonMinWidth(_excelChangeButton) - ScalePx(2));
                int progW = Math.Max(ScalePx(34), TextRenderer.MeasureText(_excelProgressTag.Text ?? "0/0",
                    _uiSmallBoldFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + ScalePx(10));

                int stripRight = contentWidth - stripPad;
                _excelClearButton.SetBounds(stripRight - clearW, stripBtnY, clearW, stripBtnH);
                stripRight -= clearW + ScalePx(2);
                _excelChangeButton.SetBounds(stripRight - changeW, stripBtnY, changeW, stripBtnH);
                stripRight -= changeW + ScalePx(4);
                _excelProgressTag.SetBounds(stripRight - progW, stripBtnY, progW, stripBtnH);
                stripRight -= progW + ScalePx(4);
                _excelNameLabel.SetBounds(stripPad + ScalePx(2), 1, Math.Max(ScalePx(40), stripRight - stripPad - ScalePx(2)), stripH - 2);
                y += stripH + gap;
            }

            // 3. 紧致流水号范围 + 合并底栏卡片（无多余标题行，字样与前缀合一行）
            if (_rangeCard.HasVisibleContent)
            {
                _rangeCard.Visible = true;
                int cardH = _rangeCard.MeasurePreferredHeight(contentWidth, ScalePx);
                _rangeCard.SetBounds(padLeft, y, contentWidth, cardH);
                _rangeCard.LayoutChildren();
                y += cardH + ScalePx(5);
            }
            else
            {
                _rangeCard.Visible = false;
            }

            // 3.5 首码自动标色行（方案 C：紧接卡片下方，22px 紧凑高度；一式多份时右侧并入「自动补份:开/关」按钮）
            int autoTagH = ScalePx(22);
            _autoTagRow.SetBounds(padLeft, y, contentWidth, autoTagH);
            int recolorBtnW = Math.Max(ScalePx(40), MeasureButtonMinWidth(_recolorButton) - ScalePx(2));
            int innerPad = ScalePx(3);
            int innerBtnH = Math.Max(ScalePx(16), autoTagH - ScalePx(4));
            int btnY = (autoTagH - innerBtnH) / 2;
            _recolorButton.SetBounds(contentWidth - recolorBtnW - innerPad, btnY, recolorBtnW, innerBtnH);
            int rightEdgeForToggle = _recolorButton.Left;
            if (_autoDuplicateButton.Visible)
            {
                int dupBtnW = Math.Max(ScalePx(66), MeasureButtonMinWidth(_autoDuplicateButton) - ScalePx(2));
                int dupLeft = Math.Max(ScalePx(86), _recolorButton.Left - innerPad - dupBtnW);
                _autoDuplicateButton.SetBounds(dupLeft, btnY, Math.Max(ScalePx(56), _recolorButton.Left - innerPad - dupLeft), innerBtnH);
                rightEdgeForToggle = _autoDuplicateButton.Left;
            }
            _autoTagToggle.SetBounds(innerPad, 1, Math.Max(ScalePx(76), rightEdgeForToggle - innerPad * 2), autoTagH - 2);
            y += autoTagH + ScalePx(4);

            // 4. 主操作按钮行（23px 高、4px 间距，按实测文字宽度保底，杜绝截字）
            int btnH = ScalePx(23);
            int btnGap = ScalePx(4);
            _primaryRow.SetBounds(padLeft, y, contentWidth, btnH);
            int ocrW = Math.Max(ScalePx(40), MeasureButtonMinWidth(_ocrButton));
            int readMin = MeasureButtonMinWidth(_readButton);
            int pasteMin = MeasureButtonMinWidth(_pasteFirst);
            int copyMin = MeasureButtonMinWidth(_copyTemplate);
            int availThree = contentWidth - ocrW - btnGap * 3;
            int extra = Math.Max(0, availThree - (readMin + pasteMin + copyMin));
            int readW = readMin + extra / 3;
            int pasteW = pasteMin + extra / 3;
            int copyW = availThree - readW - pasteW;
            int bx = 0;
            _readButton.SetBounds(bx, 0, readW, btnH);
            bx += readW + btnGap;
            _pasteFirst.SetBounds(bx, 0, pasteW, btnH);
            bx += pasteW + btnGap;
            _copyTemplate.SetBounds(bx, 0, copyW, btnH);
            bx += copyW + btnGap;
            _ocrButton.SetBounds(bx, 0, ocrW, btnH);
            y += btnH;

            // 4.5 底部监控收尾行：仅已读取 PDF 时显示，待读取态自动收起省高度
            bool showMonitorRow = _hasPdfPage;
            _monitorRow.Visible = showMonitorRow;
            if (showMonitorRow)
            {
                y += ScalePx(4);
                int sendH = ScalePx(24);
                int segPad = ScalePx(2);
                int modeOptW = Math.Max(ScalePx(34), Math.Max(MeasureButtonMinWidth(_modeMoveButton), MeasureButtonMinWidth(_modeCopyButton)) - ScalePx(2));
                int segW = modeOptW * 2 + segPad * 2 + ScalePx(2);
                _monitorRow.SetBounds(padLeft, y, contentWidth, sendH);
                _sendToMonitorButton.SetBounds(0, 0, Math.Max(ScalePx(110), contentWidth - segW - btnGap), sendH);
                _transferModePanel.SetBounds(contentWidth - segW, 0, segW, sendH);
                int innerH = Math.Max(ScalePx(16), sendH - segPad * 2);
                _modeMoveButton.SetBounds(segPad, segPad, modeOptW, innerH);
                _modeCopyButton.SetBounds(segPad + modeOptW + ScalePx(2), segPad, modeOptW, innerH);
                y += sendH;
            }

            // 5. 详情展开区（22px 小巧子按钮 + 精准无边距绘制，绝不切字）
            if (_detailsExpanded)
            {
                y += ScalePx(5);
                int dy = 0;
                int previewH = MeasurePreviewHeight(contentWidth);
                _preview.SetBounds(0, dy, contentWidth, previewH);
                dy += previewH + ScalePx(4);

                int subBtnH = ScalePx(22);
                _reviewRow.SetBounds(0, dy, contentWidth, subBtnH);
                int pageBtnW = Math.Max(ScalePx(38), Math.Max(MeasureButtonMinWidth(_previous), MeasureButtonMinWidth(_next)));
                var regionsBtn = (Button)_reviewRow.Controls[2];
                var confirmBtn = (Button)_reviewRow.Controls[3];
                int remainReview = contentWidth - pageBtnW * 2 - btnGap * 3;
                int confirmMinW = MeasureButtonMinWidth(confirmBtn);
                int regionsW = Math.Max(MeasureButtonMinWidth(regionsBtn), Math.Min(remainReview - confirmMinW, (int)(remainReview * 0.44)));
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
                int setW = Math.Max(ScalePx(44), MeasureButtonMinWidth(settingsBtn));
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

            _expandedSize = new Size(width, y + padBottom);
            MoveInsideScreen(_expandedAnchor == Point.Empty && Location != Point.Empty ? Location : _expandedAnchor);
            ApplyDockedGeometry();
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
            Size targetSize = _expandedSize.Width > 0 && _expandedSize.Height > 0 ? _expandedSize : ClientSize;
            var work = Screen.FromPoint(desired).WorkingArea;
            int clampedX = Math.Max(work.Left, Math.Min(desired.X, work.Right - targetSize.Width));
            int clampedY = Math.Max(work.Top, Math.Min(desired.Y, work.Bottom - targetSize.Height));
            _expandedAnchor = _dockEdge switch
            {
                PitStopDockEdge.Right => new Point(work.Right - targetSize.Width, clampedY),
                PitStopDockEdge.Left => new Point(work.Left, clampedY),
                PitStopDockEdge.Top => new Point(clampedX, work.Top),
                _ => new Point(clampedX, clampedY)
            };
        }

        private void ApplyStatusBadge(PitStopPoStatus status, bool hasDoc, bool hideBadge, string customBadgeText = null)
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
                    _poBadge.Text = string.IsNullOrWhiteSpace(customBadgeText) ? "PO 一致" : customBadgeText;
                    _poBadge.BackColor = Color.FromArgb(236, 253, 243);
                    _poBadge.ForeColor = Color.FromArgb(21, 128, 61);
                    break;
                case PitStopPoStatus.Mismatch:
                    _poBadge.Text = string.IsNullOrWhiteSpace(customBadgeText) ? "PO 冲突" : customBadgeText;
                    _poBadge.BackColor = Color.FromArgb(254, 242, 242);
                    _poBadge.ForeColor = Color.FromArgb(185, 28, 28);
                    break;
                case PitStopPoStatus.SingleSideOnly:
                    _poBadge.Text = string.IsNullOrWhiteSpace(customBadgeText) ? "单侧 PO" : customBadgeText;
                    _poBadge.BackColor = Color.FromArgb(255, 250, 235);
                    _poBadge.ForeColor = Color.FromArgb(180, 83, 9);
                    break;
                case PitStopPoStatus.NotDetected:
                    _poBadge.Text = string.IsNullOrWhiteSpace(customBadgeText) ? "未检出 PO" : customBadgeText;
                    _poBadge.BackColor = Color.FromArgb(242, 244, 247);
                    _poBadge.ForeColor = Color.FromArgb(51, 65, 85);
                    break;
                default:
                    _poBadge.Text = string.IsNullOrWhiteSpace(customBadgeText) ? "PO 待核对" : customBadgeText;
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

        private void StylePrimaryWorkflowButtons(bool hasDocument, bool canCopyTemplate)
        {
            // 1. 读当前页：待读取时实心蓝主按钮；已读稿后退为浅蓝，把视觉焦点让给「填变量」
            if (!hasDocument)
            {
                _readButton.Font = _uiSmallBoldFont;
                _readButton.BackColor = Color.FromArgb(22, 119, 255);
                _readButton.ForeColor = Color.White;
                _readButton.FlatAppearance.BorderColor = Color.FromArgb(22, 119, 255);
                _readButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(9, 88, 217);
                _readButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(0, 62, 179);
            }
            else
            {
                _readButton.Font = _uiSmallBoldFont;
                _readButton.BackColor = Color.FromArgb(239, 246, 255);
                _readButton.ForeColor = Color.FromArgb(29, 78, 216);
                _readButton.FlatAppearance.BorderColor = Color.FromArgb(191, 219, 254);
                _readButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(219, 234, 254);
                _readButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(191, 219, 254);
            }

            // 2. 填变量：就绪时升为主蓝焦点，未就绪时简洁灰白
            if (canCopyTemplate)
            {
                _pasteFirst.Font = _uiSmallBoldFont;
                _pasteFirst.BackColor = Color.FromArgb(22, 119, 255);
                _pasteFirst.ForeColor = Color.White;
                _pasteFirst.FlatAppearance.BorderColor = Color.FromArgb(22, 119, 255);
                _pasteFirst.FlatAppearance.MouseOverBackColor = Color.FromArgb(9, 88, 217);
                _pasteFirst.FlatAppearance.MouseDownBackColor = Color.FromArgb(0, 62, 179);
            }
            else
            {
                _pasteFirst.Font = _uiSmallFont;
                _pasteFirst.BackColor = Color.White;
                _pasteFirst.ForeColor = Color.FromArgb(24, 34, 48);
                _pasteFirst.FlatAppearance.BorderColor = Color.FromArgb(213, 220, 230);
                _pasteFirst.FlatAppearance.MouseOverBackColor = Color.FromArgb(241, 245, 249);
                _pasteFirst.FlatAppearance.MouseDownBackColor = Color.FromArgb(226, 232, 240);
            }

            // 3. 复制字段：保持清爽白底灰边，避免与底部的收尾绿按钮撞色
            _copyTemplate.Font = _uiSmallFont;
            _copyTemplate.BackColor = Color.White;
            _copyTemplate.ForeColor = Color.FromArgb(24, 34, 48);
            _copyTemplate.FlatAppearance.BorderColor = Color.FromArgb(213, 220, 230);
            _copyTemplate.FlatAppearance.MouseOverBackColor = Color.FromArgb(241, 245, 249);
            _copyTemplate.FlatAppearance.MouseDownBackColor = Color.FromArgb(226, 232, 240);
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

        private sealed class AutoTagCheckButton : Control
        {
            private readonly Action _onToggle;
            private bool _hovered;

            public AutoTagCheckButton(Font font, Action onToggle)
            {
                Font = font;
                _onToggle = onToggle;
                Cursor = Cursors.Hand;
                TabStop = false;
                BackColor = Color.FromArgb(253, 242, 248);
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            }

            public bool IsChecked { get; set; } = true;
            public bool CompactLabel { get; set; }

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

            protected override void OnClick(EventArgs e)
            {
                base.OnClick(e);
                if (Enabled)
                    _onToggle?.Invoke();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var bg = new SolidBrush(_hovered && Enabled ? Color.FromArgb(252, 231, 243) : BackColor))
                    g.FillRectangle(bg, ClientRectangle);

                int boxSize = Math.Max(11, Math.Min(13, Height - 8));
                int boxX = 3;
                int boxY = (Height - boxSize) / 2;
                var boxRect = new Rectangle(boxX, boxY, boxSize, boxSize);

                if (IsChecked)
                {
                    using (var fill = new SolidBrush(Color.FromArgb(224, 30, 132)))
                        g.FillRectangle(fill, boxRect);
                    using (var pen = new Pen(Color.White, 1.6f))
                    {
                        g.DrawLines(pen, new[]
                        {
                            new PointF(boxRect.Left + boxSize * 0.22f, boxRect.Top + boxSize * 0.52f),
                            new PointF(boxRect.Left + boxSize * 0.43f, boxRect.Top + boxSize * 0.74f),
                            new PointF(boxRect.Left + boxSize * 0.80f, boxRect.Top + boxSize * 0.28f)
                        });
                    }
                }
                else
                {
                    using (var fill = new SolidBrush(Color.White))
                        g.FillRectangle(fill, boxRect);
                    using (var border = new Pen(Color.FromArgb(244, 114, 182)))
                        g.DrawRectangle(border, boxRect);
                }

                var textRect = new Rectangle(boxRect.Right + 5, 0, Math.Max(10, Width - boxRect.Right - 6), Height);
                Color textColor = Enabled ? Color.FromArgb(157, 23, 77) : Color.FromArgb(180, 140, 160);
                string labelText = CompactLabel ? "自动标专色" : "自动标专色 (PitStop)";
                TextRenderer.DrawText(g, labelText, Font, textRect, textColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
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

            var currentLoc = Location;
            var work = Screen.FromPoint(currentLoc).WorkingArea;
            Size fullSize = _expandedSize.Width > 0 && _expandedSize.Height > 0 ? _expandedSize : Size;
            int snapThreshold = ScalePx(22);
            PitStopDockEdge nextEdge = PitStopDockEdge.None;
            if (!_isEdgeCollapsed)
            {
                if (work.Right - (currentLoc.X + fullSize.Width) <= snapThreshold)
                    nextEdge = PitStopDockEdge.Right;
                else if (currentLoc.X - work.Left <= snapThreshold)
                    nextEdge = PitStopDockEdge.Left;
                else if (currentLoc.Y - work.Top <= snapThreshold)
                    nextEdge = PitStopDockEdge.Top;
            }

            if (nextEdge != _dockEdge)
            {
                _dockEdge = nextEdge;
                if (_dockEdge == PitStopDockEdge.None)
                    _dockPinned = false;
            }
            MoveInsideScreen(currentLoc);
            ApplyDockedGeometry();
            UpdatePinButtonVisuals();
            UpdateEdgeTimerRunning();
            if (commitPosition)
            {
                PositionChanged?.Invoke(_expandedAnchor);
                DockStateChanged?.Invoke(_dockEdge, _dockPinned);
            }
        }

        private int ScalePx(int px96) => (int)Math.Round(px96 * DeviceDpi / 96.0);

        private static bool TryGetSupportedFile(DragEventArgs args, out string path)
        {
            path = null;
            if (!(args.Data?.GetData(DataFormats.FileDrop) is string[] files) || files.Length != 1)
                return false;
            string candidate = files[0];
            if (!candidate.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) &&
                !WindowsFormsApp3.Services.PitStopExcelSerialLookupService.IsAnyExcelExtension(candidate))
                return false;
            path = candidate;
            return true;
        }

        /// <summary>
        /// 黄金版 1 紧致范围卡片：去掉冗余标题行，直接展示起/止号段，底部单行合并「成品字样」与「紧凑前缀开关胶囊」。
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
            private readonly SkipVerifyPrefixToggleBar _skipVerifyPrefixBar;

            private string _firstCode;
            private string _lastCode;
            private PitStopSerialCounter _counter;
            private string _countTag;
            private PitStopSerialStyleInfo _styleInfo;
            private bool _hasDocument;
            private string _activeOutputPrefix = "";
            private bool _showPrefixToggle;
            private bool _skipVerifySerialPrefix;

            public SerialRangeCard(Font smallFont, Font smallBoldFont, Font monoFont, Font monoBoldFont,
                ToolTip tips, Action onTogglePrefix, Action onToggleSkipVerifyPrefix)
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
                _skipVerifyPrefixBar = new SkipVerifyPrefixToggleBar(smallFont, smallBoldFont, onToggleSkipVerifyPrefix)
                {
                    Name = "PitStopSkipVerifyPrefix",
                    Visible = false
                };
                Controls.AddRange(new Control[] { _prefixBar, _skipVerifyPrefixBar });
            }

            public bool SkipVerifySerialPrefix => _skipVerifySerialPrefix;

            public bool HasVisibleContent =>
                _hasDocument && (!string.IsNullOrWhiteSpace(_firstCode) || _counter != null || _styleInfo != null || _showPrefixToggle);

            public string TooltipText { get; private set; } = "";

            private string EffectiveFirst => _counter?.FirstCode ?? _firstCode ?? "";
            private string EffectiveLast => _counter?.LastCode ?? _lastCode ?? "";
            private bool HasMetaRow => HasStyleRow || _showPrefixToggle;

            public void UpdateContent(string firstCode, string lastCode, PitStopSerialCounter counter,
                int copiesPerNumber, int startPage, PitStopSerialStyleInfo styleInfo, bool hasDocument,
                string detectedPrefix, string activeOutputPrefix, bool showPrefixToggle, bool isCustomPrefix,
                bool skipVerifySerialPrefix = false)
            {
                _firstCode = firstCode;
                _lastCode = lastCode;
                _counter = counter;
                _styleInfo = styleInfo;
                _hasDocument = hasDocument;
                _activeOutputPrefix = activeOutputPrefix ?? "";
                _showPrefixToggle = hasDocument && showPrefixToggle && !string.IsNullOrEmpty(detectedPrefix);
                _skipVerifySerialPrefix = skipVerifySerialPrefix;

                if (_showPrefixToggle)
                {
                    bool enabled = !string.IsNullOrEmpty(_activeOutputPrefix);
                    _prefixBar.UpdateState(detectedPrefix, enabled, isCustomPrefix);
                    _prefixBar.Visible = true;
                    string modeLabel = isCustomPrefix ? "自定义输出前缀" : "原稿检出前缀";
                    string spaceHint = detectedPrefix.EndsWith(" ", StringComparison.Ordinal) ? "（末尾含空格）" : "";
                    _tips?.SetToolTip(_prefixBar,
                        $"{modeLabel}「{detectedPrefix}」{spaceHint}，点击切换是否在输出中附带（自动记住偏好）");

                    _skipVerifyPrefixBar.UpdateState(skipVerifySerialPrefix);
                    _skipVerifyPrefixBar.Visible = true;
                    _tips?.SetToolTip(_skipVerifyPrefixBar, skipVerifySerialPrefix
                        ? "已开启「免查前缀」：保存送监控核对首尾码时仅校验纯号码，不要求存在前缀（点击恢复检查）"
                        : "当前保存核对首尾码时会检查前缀；点击开启「免查前缀」（仅校验纯号码，自动记住偏好）");
                }
                else
                {
                    _prefixBar.UpdateState("", false, false);
                    _prefixBar.Visible = false;
                    _skipVerifyPrefixBar.UpdateState(false);
                    _skipVerifyPrefixBar.Visible = false;
                }

                if (counter != null)
                {
                    long offset = counter.GetOffset(Math.Max(1, startPage));
                    string offsetStr = offset >= 0 ? "+" + offset.ToString(CultureInfo.InvariantCulture)
                        : offset.ToString(CultureInfo.InvariantCulture);
                    _countTag = copiesPerNumber > 1
                        ? $"{counter.Count}号×{copiesPerNumber}份={counter.Count * copiesPerNumber} · {counter.Width}位"
                        : $"{counter.Count}号 · {counter.Width}位 · {offsetStr}";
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
                        string spacingTip = styleInfo.FormatCharSpacingPt();
                        string spacingPart = string.IsNullOrEmpty(spacingTip) ? "" : $" · 字距 {spacingTip}";
                        tip += $"\n{StyleTitle(styleInfo)}：{styleInfo.FontName ?? "未知字体"} {styleInfo.FormatSizePt() ?? ""}{spacingPart}";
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
                int h = scale(5); // top padding
                bool hasRange = !string.IsNullOrWhiteSpace(EffectiveFirst);
                if (hasRange)
                {
                    var lines = LayoutCodeLines(width - scale(7) * 2, scale(20));
                    h += CodeLineHeight(scale) * (lines.First.Count + (lines.Stacked ? lines.Last.Count : 0));
                    if (lines.Stacked)
                        h += scale(2);
                }
                if (HasMetaRow)
                {
                    if (hasRange)
                        h += scale(8); // 上间距 + 1px 细分隔线 + 下间距
                    h += scale(19);
                }
                h += scale(5); // bottom padding
                return Math.Max(scale(26), h);
            }

            public void LayoutChildren()
            {
                if (!_showPrefixToggle)
                {
                    _prefixBar.Visible = false;
                    _skipVerifyPrefixBar.Visible = false;
                    return;
                }

                int s(int px) => (int)Math.Round(px * DeviceDpi / 96.0);
                int padX = s(7);
                int innerW = Math.Max(s(80), Width - padX * 2);
                int y = s(5);
                bool hasRange = !string.IsNullOrWhiteSpace(EffectiveFirst);
                if (hasRange)
                {
                    int codeLineH = CodeLineHeight(s);
                    var lines = LayoutCodeLines(innerW, s(20));
                    y += codeLineH * (lines.First.Count + (lines.Stacked ? lines.Last.Count : 0));
                    if (lines.Stacked)
                        y += s(2);
                    y += s(8);
                }

                // 方案 A：前缀添加开关与「查前缀/免查前缀」小胶囊紧挨着并排在底栏右侧（0 增高）
                int pillH = s(18);
                int pillGap = s(3);
                int skipW = _skipVerifyPrefixBar.MeasurePreferredWidth(s);
                int rightGroupMax = HasStyleRow ? Math.Max(s(106), (int)(innerW * 0.64)) : innerW;
                skipW = Math.Min(skipW, Math.Max(s(46), rightGroupMax - s(48) - pillGap));
                int maxPrefixW = Math.Max(s(44), rightGroupMax - skipW - pillGap);
                int prefixW = Math.Min(maxPrefixW, _prefixBar.MeasurePreferredWidth(s));

                int skipLeft = Width - padX - skipW;
                int prefixLeft = skipLeft - pillGap - prefixW;
                _skipVerifyPrefixBar.SetBounds(skipLeft, y, skipW, pillH);
                _skipVerifyPrefixBar.Visible = true;
                _prefixBar.SetBounds(prefixLeft, y, prefixW, pillH);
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
                    int codeLineH = CodeLineHeight(s);
                    var lines = LayoutCodeLines(innerW, s(20));
                    if (lines.Stacked)
                    {
                        DrawCodeTag(g, "起", padX, y, codeLineH, s);
                        y = DrawCodeLines(g, lines.First, padX + s(20), y, codeLineH) + s(2);
                        DrawCodeTag(g, "止", padX, y, codeLineH, s);
                        y = DrawCodeLines(g, lines.Last, padX + s(20), y, codeLineH);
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

                if (HasMetaRow)
                {
                    if (hasRange)
                    {
                        y += s(4);
                        using (var linePen = new Pen(Color.FromArgb(226, 232, 240)))
                            g.DrawLine(linePen, padX, y, Width - padX, y);
                        y += s(4);
                    }

                    if (HasStyleRow)
                    {
                        int styleMaxW = _showPrefixToggle
                            ? Math.Max(s(60), _prefixBar.Left - padX - s(6))
                            : innerW;
                        DrawStyleRow(g, padX, y, styleMaxW, s);
                    }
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
                int rowH = s(18);
                int cx = x;
                int rightEdge = x + maxWidth;

                if (_styleInfo.HasStyle)
                {
                    string sizeText = _styleInfo.FormatSizePt();
                    int sizeChipW = 0;
                    if (!string.IsNullOrEmpty(sizeText))
                    {
                        sizeChipW = TextRenderer.MeasureText(sizeText, _smallBoldFont, Size.Empty, TextFormatFlags.NoPadding).Width + s(10);
                        sizeChipW = Math.Min(sizeChipW, Math.Max(0, rightEdge - cx));
                    }

                    string spacingRaw = _styleInfo.FormatCharSpacingPt();
                    string spacingChipText = null;
                    int spacingChipW = 0;
                    bool hasNonZeroSpacing = _styleInfo.CharSpacingPt.HasValue && Math.Abs(_styleInfo.CharSpacingPt.Value) >= 0.005f;
                    if (!string.IsNullOrEmpty(spacingRaw))
                    {
                        string fullLabel = "字距 " + spacingRaw;
                        string compactLabel = "距 " + spacingRaw.Replace(" ", "");
                        int fullW = TextRenderer.MeasureText(fullLabel, _smallBoldFont, Size.Empty, TextFormatFlags.NoPadding).Width + s(10);
                        int compactW = TextRenderer.MeasureText(compactLabel, _smallBoldFont, Size.Empty, TextFormatFlags.NoPadding).Width + s(8);
                        int reservedSize = sizeChipW > 0 ? sizeChipW + s(4) : 0;
                        if (rightEdge - cx - reservedSize - fullW - s(4) >= s(44))
                        {
                            spacingChipText = fullLabel;
                            spacingChipW = fullW;
                        }
                        else if (rightEdge - cx - reservedSize - compactW - s(4) >= s(26))
                        {
                            spacingChipText = compactLabel;
                            spacingChipW = compactW;
                        }
                    }

                    string fontText = string.IsNullOrWhiteSpace(_styleInfo.FontName) ? "未知字体" : _styleInfo.FontName;
                    // 优先预留字号与字距胶囊宽度，剩余宽度绘制字体名（超出省略，悬停展示完整信息）
                    int chipsTotalW = (sizeChipW > 0 ? sizeChipW + s(4) : 0) + (spacingChipW > 0 ? spacingChipW + s(4) : 0);
                    int availableForFont = rightEdge - cx - chipsTotalW;
                    if (availableForFont >= s(24))
                    {
                        int fontMeasureW = TextRenderer.MeasureText(fontText, _smallBoldFont, Size.Empty, TextFormatFlags.NoPadding).Width + s(2);
                        int fontDrawW = Math.Min(availableForFont, fontMeasureW);
                        TextRenderer.DrawText(g, fontText, _smallBoldFont,
                            new Rectangle(cx, y, fontDrawW, rowH),
                            Color.FromArgb(51, 65, 85),
                            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                        cx += fontDrawW + s(4);
                    }

                    if (sizeChipW > 0 && cx + sizeChipW <= rightEdge)
                    {
                        var sizeRect = new Rectangle(cx, y + s(1), sizeChipW, rowH - s(2));
                        using (var sb = new SolidBrush(Color.FromArgb(241, 245, 249)))
                        using (var sp = new Pen(Color.FromArgb(226, 232, 240)))
                        {
                            g.FillRectangle(sb, sizeRect);
                            g.DrawRectangle(sp, sizeRect);
                        }
                        TextRenderer.DrawText(g, sizeText, _smallBoldFont, sizeRect,
                            Color.FromArgb(51, 65, 85),
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        cx += sizeChipW + s(4);
                    }

                    if (spacingChipW > 0 && !string.IsNullOrEmpty(spacingChipText) && cx + spacingChipW <= rightEdge)
                    {
                        var spacingRect = new Rectangle(cx, y + s(1), spacingChipW, rowH - s(2));
                        Color fill = hasNonZeroSpacing ? Color.FromArgb(238, 242, 255) : Color.FromArgb(241, 245, 249);
                        Color border = hasNonZeroSpacing ? Color.FromArgb(199, 210, 254) : Color.FromArgb(226, 232, 240);
                        Color fore = hasNonZeroSpacing ? Color.FromArgb(67, 56, 202) : Color.FromArgb(100, 116, 139);
                        using (var sb = new SolidBrush(fill))
                        using (var sp = new Pen(border))
                        {
                            g.FillRectangle(sb, spacingRect);
                            g.DrawRectangle(sp, spacingRect);
                        }
                        TextRenderer.DrawText(g, spacingChipText, _smallBoldFont, spacingRect,
                            fore,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    }
                }
                else if (_styleInfo.IsOutlinedOrMissing)
                {
                    const string warn = "已转曲/未检出";
                    int warnW = Math.Min(maxWidth,
                        TextRenderer.MeasureText(warn, _smallFont, Size.Empty, TextFormatFlags.NoPadding).Width + s(10));
                    var warnRect = new Rectangle(cx, y + s(1), warnW, rowH - s(2));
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
                {
                    string spacing = styleInfo.FormatCharSpacingPt();
                    string spacingPart = string.IsNullOrEmpty(spacing) ? "" : $" · 字距 {spacing}";
                    return $"{StyleTitle(styleInfo)}：{styleInfo.FontName ?? "未知字体"} {styleInfo.FormatSizePt() ?? ""}{spacingPart}".Trim();
                }
                if (styleInfo.IsOutlinedOrMissing)
                    return "成品号已转曲或未检出";
                return "";
            }

            private static string StyleTitle(PitStopSerialStyleInfo styleInfo) =>
                styleInfo.IsFromProductArea ? "成品字样" : "来源待核对";
        }

        /// <summary>
        /// 黄金版 1 紧凑前缀切换胶囊：与成品字样并排显示在卡片底部同一行，点击一键切换是否附带前缀。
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

            private string PillDisplayText
            {
                get
                {
                    string shortPfx = _prefix.Trim();
                    if (shortPfx.Length > 10)
                        shortPfx = shortPfx.Substring(0, 10) + "…";
                    if (!_enabled)
                        return "无前缀";
                    return _isCustom ? $"自定 {shortPfx}" : $"前缀 {shortPfx}";
                }
            }

            public int MeasurePreferredWidth(Func<int, int> s)
            {
                Font font = _enabled ? _smallBoldFont : _smallFont;
                int textW = TextRenderer.MeasureText(PillDisplayText, font, Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
                return Math.Max(s(54), s(6) + s(5) + s(4) + textW + s(7));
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
                    ? (_hovered ? Color.FromArgb(220, 252, 231) : Color.FromArgb(236, 253, 243))
                    : (_hovered ? Color.FromArgb(241, 245, 249) : Color.White);
                Color borderColor = _enabled
                    ? (_hovered ? Color.FromArgb(74, 222, 128) : Color.FromArgb(134, 239, 172))
                    : (_hovered ? Color.FromArgb(148, 163, 184) : Color.FromArgb(203, 213, 225));

                using (var path = CreateRoundedRect(outer, s(3)))
                using (var bg = new SolidBrush(bgColor))
                using (var pen = new Pen(borderColor, 1f))
                {
                    g.FillPath(bg, path);
                    g.DrawPath(pen, path);
                }

                // 左侧状态圆点
                int dotSize = Math.Max(4, s(5));
                int dotX = s(6);
                int dotY = (Height - dotSize) / 2;
                using (var dotBrush = new SolidBrush(_enabled ? Color.FromArgb(22, 163, 74) : Color.FromArgb(203, 213, 225)))
                    g.FillEllipse(dotBrush, dotX, dotY, dotSize, dotSize);

                int textX = dotX + dotSize + s(4);
                var textRect = new Rectangle(textX, 0, Math.Max(8, Width - textX - s(4)), Height);
                Font font = _enabled ? _smallBoldFont : _smallFont;
                Color textColor = _enabled ? Color.FromArgb(21, 128, 61) : Color.FromArgb(100, 116, 139);
                TextRenderer.DrawText(g, PillDisplayText, font, textRect, textColor,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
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

        /// <summary>
        /// 方案 A 紧凑「免查前缀」胶囊开关：紧挨前缀开关并排显示，点击切换保存核对首尾码时是否跳过前缀检查。
        /// </summary>
        private sealed class SkipVerifyPrefixToggleBar : Control
        {
            private readonly Font _smallFont;
            private readonly Font _smallBoldFont;
            private readonly Action _onToggle;

            private bool _skipVerify;
            private bool _hovered;

            public SkipVerifyPrefixToggleBar(Font smallFont, Font smallBoldFont, Action onToggle)
            {
                _smallFont = smallFont;
                _smallBoldFont = smallBoldFont;
                _onToggle = onToggle;
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
                TabStop = false;
            }

            public void UpdateState(bool skipVerify)
            {
                _skipVerify = skipVerify;
                Text = _skipVerify ? "免查前缀" : "查前缀";
                Invalidate();
            }

            public int MeasurePreferredWidth(Func<int, int> s)
            {
                Font font = _skipVerify ? _smallBoldFont : _smallFont;
                string label = _skipVerify ? "免查前缀" : "查前缀";
                int textW = TextRenderer.MeasureText(label, font, Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
                return Math.Max(s(46), s(5) + s(5) + s(3) + textW + s(6));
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
                Color bgColor = _skipVerify
                    ? (_hovered ? Color.FromArgb(254, 243, 199) : Color.FromArgb(255, 251, 235))
                    : (_hovered ? Color.FromArgb(241, 245, 249) : Color.White);
                Color borderColor = _skipVerify
                    ? (_hovered ? Color.FromArgb(217, 119, 6) : Color.FromArgb(245, 158, 11))
                    : (_hovered ? Color.FromArgb(148, 163, 184) : Color.FromArgb(203, 213, 225));

                using (var path = CreateRoundedRect(outer, s(3)))
                using (var bg = new SolidBrush(bgColor))
                using (var pen = new Pen(borderColor, 1f))
                {
                    g.FillPath(bg, path);
                    g.DrawPath(pen, path);
                }

                int dotSize = Math.Max(4, s(5));
                int dotX = s(5);
                int dotY = (Height - dotSize) / 2;
                using (var dotBrush = new SolidBrush(_skipVerify ? Color.FromArgb(217, 119, 6) : Color.FromArgb(203, 213, 225)))
                    g.FillEllipse(dotBrush, dotX, dotY, dotSize, dotSize);

                int textX = dotX + dotSize + s(3);
                var textRect = new Rectangle(textX, 0, Math.Max(8, Width - textX - s(4)), Height);
                Font font = _skipVerify ? _smallBoldFont : _smallFont;
                Color textColor = _skipVerify ? Color.FromArgb(180, 83, 9) : Color.FromArgb(100, 116, 139);
                string label = _skipVerify ? "免查前缀" : "查前缀";
                TextRenderer.DrawText(g, label, font, textRect, textColor,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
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

        internal PitStopDockEdge DockEdge => _dockEdge;
        internal bool DockPinned => _dockPinned;
        internal bool IsEdgeCollapsed => _isEdgeCollapsed;

        internal void SetDockForTest(PitStopDockEdge edge, bool pinned = false)
        {
            _dockEdge = edge;
            _dockPinned = pinned;
            _isEdgeCollapsed = edge != PitStopDockEdge.None && !pinned && !ShouldKeepExpandedDueToState();
            MoveInsideScreen(_expandedAnchor);
            ApplyDockedGeometry();
            UpdatePinButtonVisuals();
            UpdateEdgeTimerRunning();
        }

        internal void EvaluateEdgeDock(bool cursorInside)
        {
            if (_dockEdge == PitStopDockEdge.None)
            {
                _edgeLeaveTicks = 0;
                if (_isEdgeCollapsed)
                    SetEdgeCollapsed(false);
                return;
            }

            if (cursorInside || _isDragHovering || _dragOrigin != null || ShouldKeepExpandedDueToState())
            {
                _edgeLeaveTicks = 0;
                if (_isEdgeCollapsed)
                    SetEdgeCollapsed(false);
                return;
            }

            if (!_isEdgeCollapsed)
            {
                _edgeLeaveTicks++;
                if (_edgeLeaveTicks >= 3)
                {
                    _edgeLeaveTicks = 0;
                    SetEdgeCollapsed(true);
                }
            }
        }

        private bool ShouldKeepExpandedDueToState() =>
            _dockPinned || _canQuickRelease || _poStatus == PitStopPoStatus.Mismatch ||
            _pausedOnOtherTab || LastFinishedSizeMatches == false;

        private bool HasEdgeAlertHighlight() =>
            _canQuickRelease || _poStatus == PitStopPoStatus.Mismatch ||
            _pausedOnOtherTab || LastFinishedSizeMatches == false;

        private Color CurrentStatusDotColor()
        {
            if (!_hasDocument)
                return Color.FromArgb(148, 163, 184);
            if (_poStatus == PitStopPoStatus.Mismatch || LastFinishedSizeMatches == false)
                return Color.FromArgb(220, 38, 38);
            if (_canQuickRelease || _pausedOnOtherTab ||
                _poStatus == PitStopPoStatus.NeedsReview || _poStatus == PitStopPoStatus.SingleSideOnly)
                return Color.FromArgb(217, 119, 6);
            if (_firstCodeTagged && _hasPdfPage)
                return Color.FromArgb(224, 30, 132);
            return Color.FromArgb(22, 163, 74);
        }

        private void SetEdgeCollapsed(bool collapsed)
        {
            if (_dockEdge == PitStopDockEdge.None)
                collapsed = false;
            if (_isEdgeCollapsed == collapsed)
                return;

            _isEdgeCollapsed = collapsed;
            _edgeLeaveTicks = 0;
            ApplyDockedGeometry();
            InvalidateVisuals();
        }

        private void ToggleEdgePin()
        {
            if (_dockEdge == PitStopDockEdge.None)
            {
                var work = Screen.FromControl(this).WorkingArea;
                int distRight = Math.Max(0, work.Right - Right);
                int distLeft = Math.Max(0, Left - work.Left);
                int distTop = Math.Max(0, Top - work.Top);
                _dockEdge = distTop < distRight && distTop < distLeft
                    ? PitStopDockEdge.Top
                    : (distLeft < distRight ? PitStopDockEdge.Left : PitStopDockEdge.Right);
                _dockPinned = false;
                MoveInsideScreen(Location);
            }
            else
            {
                _dockPinned = !_dockPinned;
            }

            _edgeLeaveTicks = 0;
            if (_dockPinned && _isEdgeCollapsed)
                _isEdgeCollapsed = false;
            ApplyDockedGeometry();
            UpdatePinButtonVisuals();
            UpdateEdgeTimerRunning();
            PositionChanged?.Invoke(_expandedAnchor);
            DockStateChanged?.Invoke(_dockEdge, _dockPinned);
        }

        private void UpdatePinButtonVisuals()
        {
            _pinButton.UpdateState(_dockEdge, _dockPinned);
            string tip = _dockEdge == PitStopDockEdge.None
                ? "吸附到屏幕边缘（移开缩成「助手」小耳朵，悬停滑出）"
                : (_dockPinned
                    ? "已钉住常驻展开：点击恢复移开自动缩回"
                    : "贴边自动收起已开启：点击钉住不缩回");
            _tips.SetToolTip(_pinButton, tip);
        }

        private void UpdateEdgeTimerRunning()
        {
            if (Visible && _dockEdge != PitStopDockEdge.None && !IsDisposed)
                _edgeDockTimer.Start();
            else
                _edgeDockTimer.Stop();
        }

        private Size GetEdgeHandleSize(PitStopDockEdge edge) =>
            edge == PitStopDockEdge.Top
                ? new Size(ScalePx(78), ScalePx(22))
                : new Size(ScalePx(24), ScalePx(68));

        private void ApplyDockedGeometry()
        {
            if (_expandedSize.Width <= 0 || _expandedSize.Height <= 0)
                return;

            var work = Screen.FromPoint(_expandedAnchor).WorkingArea;
            if (_isEdgeCollapsed && _dockEdge != PitStopDockEdge.None)
            {
                Size handleSize = GetEdgeHandleSize(_dockEdge);
                Point collapsedLoc;
                if (_dockEdge == PitStopDockEdge.Right)
                {
                    int cy = Math.Max(work.Top, Math.Min(_expandedAnchor.Y + ScalePx(16), work.Bottom - handleSize.Height));
                    collapsedLoc = new Point(work.Right - handleSize.Width, cy);
                }
                else if (_dockEdge == PitStopDockEdge.Left)
                {
                    int cy = Math.Max(work.Top, Math.Min(_expandedAnchor.Y + ScalePx(16), work.Bottom - handleSize.Height));
                    collapsedLoc = new Point(work.Left, cy);
                }
                else
                {
                    int cx = Math.Max(work.Left, Math.Min(_expandedAnchor.X + (_expandedSize.Width - handleSize.Width) / 2, work.Right - handleSize.Width));
                    collapsedLoc = new Point(cx, work.Top);
                }

                _cardContainer.Visible = false;
                _edgeHandle.Visible = true;
                ClientSize = handleSize;
                Location = collapsedLoc;
                _edgeHandle.Invalidate();
            }
            else
            {
                _edgeHandle.Visible = false;
                _cardContainer.Visible = true;
                ClientSize = _expandedSize;
                Location = _expandedAnchor;
            }
        }

        private void InvalidateVisuals()
        {
            Invalidate();
            _cardContainer?.Invalidate();
            _edgeHandle?.Invalidate();
        }

        private void BindFileDrop(Control target)
        {
            target.DragEnter += (_, e) =>
            {
                bool valid = TryGetSupportedFile(e, out string _);
                e.Effect = valid ? DragDropEffects.Copy : DragDropEffects.None;
                if (_isDragHovering != valid)
                {
                    _isDragHovering = valid;
                    if (valid && _isEdgeCollapsed)
                        SetEdgeCollapsed(false);
                    InvalidateVisuals();
                }
            };
            target.DragLeave += (_, _) =>
            {
                if (_isDragHovering)
                {
                    _isDragHovering = false;
                    InvalidateVisuals();
                }
            };
            target.DragDrop += (_, e) =>
            {
                if (_isDragHovering)
                {
                    _isDragHovering = false;
                    InvalidateVisuals();
                }
                if (TryGetSupportedFile(e, out var path))
                    FileDropped?.Invoke(path);
            };
        }

        /// <summary>
        /// 方案 1A 边缘拉手：贴边缩回后只露出 24×68（侧边）或 78×22（顶边）小耳朵，
        /// 固定显示端正汉字「助手」+ 状态小圆点，鼠标悬停或拖入 PDF 靠近即刻展开。
        /// </summary>
        private sealed class EdgeDockHandleControl : Control
        {
            private readonly Func<PitStopDockEdge> _getEdge;
            private readonly Func<Color> _getDotColor;
            private readonly Func<bool> _isAlert;
            private readonly Action _onHoverExpand;

            public EdgeDockHandleControl(Func<PitStopDockEdge> getEdge, Func<Color> getDotColor,
                Func<bool> isAlert, Action onHoverExpand)
            {
                _getEdge = getEdge;
                _getDotColor = getDotColor;
                _isAlert = isAlert;
                _onHoverExpand = onHoverExpand;
                Cursor = Cursors.Hand;
                TabStop = false;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                _onHoverExpand?.Invoke();
            }

            protected override void OnMouseHover(EventArgs e)
            {
                base.OnMouseHover(e);
                _onHoverExpand?.Invoke();
            }

            protected override void OnClick(EventArgs e)
            {
                base.OnClick(e);
                _onHoverExpand?.Invoke();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int s(int px) => (int)Math.Round(px * DeviceDpi / 96.0);

                PitStopDockEdge edge = _getEdge();
                Color dotColor = _getDotColor();
                bool alert = _isAlert();
                Color back = alert ? Color.FromArgb(254, 242, 242) : Color.White;
                Color border = alert ? Color.FromArgb(252, 165, 165) : Color.FromArgb(192, 203, 216);

                using (var bgBrush = new SolidBrush(back))
                    g.FillRectangle(bgBrush, ClientRectangle);

                int stripe = Math.Max(2, s(2));
                using (var stripeBrush = new SolidBrush(dotColor))
                {
                    if (edge == PitStopDockEdge.Right)
                        g.FillRectangle(stripeBrush, Width - stripe, 0, stripe, Height);
                    else if (edge == PitStopDockEdge.Left)
                        g.FillRectangle(stripeBrush, 0, 0, stripe, Height);
                    else
                        g.FillRectangle(stripeBrush, 0, 0, Width, stripe);
                }

                using (var pen = new Pen(border, 1f))
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);

                int dotSize = Math.Max(6, s(7));
                Color textColor = alert ? Color.FromArgb(185, 28, 28) : Color.FromArgb(30, 41, 59);
                using (var textFont = new Font("Microsoft YaHei UI", 8.0f, FontStyle.Bold))
                {
                    if (edge == PitStopDockEdge.Top)
                    {
                        int dotX = s(10);
                        int dotY = (Height - dotSize) / 2;
                        using (var dotBrush = new SolidBrush(dotColor))
                            g.FillEllipse(dotBrush, dotX, dotY, dotSize, dotSize);
                        var textRect = new Rectangle(dotX + dotSize + s(4), 0, Math.Max(10, Width - dotX - dotSize - s(8)), Height);
                        TextRenderer.DrawText(g, "助手", textFont, textRect, textColor,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    }
                    else
                    {
                        int dotX = (Width - dotSize) / 2;
                        int dotY = s(9);
                        using (var dotBrush = new SolidBrush(dotColor))
                            g.FillEllipse(dotBrush, dotX, dotY, dotSize, dotSize);
                        int topCharY = dotY + dotSize + s(6);
                        int charH = s(16);
                        var r1 = new Rectangle(0, topCharY, Width, charH);
                        var r2 = new Rectangle(0, topCharY + charH, Width, charH);
                        TextRenderer.DrawText(g, "助", textFont, r1, textColor,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                        TextRenderer.DrawText(g, "手", textFont, r2, textColor,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    }
                }
            }
        }

        private sealed class PinToggleButton : Control
        {
            private readonly Action _onClick;
            private PitStopDockEdge _edge = PitStopDockEdge.None;
            private bool _pinned;
            private bool _hovered;

            public PinToggleButton(Action onClick)
            {
                _onClick = onClick;
                Cursor = Cursors.Hand;
                TabStop = false;
                BackColor = Color.White;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            }

            public void UpdateState(PitStopDockEdge edge, bool pinned)
            {
                _edge = edge;
                _pinned = pinned;
                Invalidate();
            }

            protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnClick(EventArgs e) { base.OnClick(e); _onClick?.Invoke(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                bool activePin = _edge != PitStopDockEdge.None && _pinned;
                Color bg = activePin
                    ? Color.FromArgb(239, 246, 255)
                    : (_hovered ? Color.FromArgb(241, 245, 249) : Color.White);
                using (var bgBrush = new SolidBrush(bg))
                    g.FillRectangle(bgBrush, ClientRectangle);
                if (activePin)
                {
                    using (var border = new Pen(Color.FromArgb(147, 197, 253), 1f))
                        g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
                }

                // 矢量图钉图标：未钉住为斜向灰色线条，已钉住为竖直蓝色实心
                Color fg = activePin ? Color.FromArgb(29, 78, 216)
                    : (_edge != PitStopDockEdge.None ? Color.FromArgb(22, 119, 255) : Color.FromArgb(100, 116, 139));
                float cx = Width * 0.5f;
                float cy = Height * 0.5f;
                var saved = g.Save();
                g.TranslateTransform(cx, cy);
                if (!activePin)
                    g.RotateTransform(32f);

                using (var pen = new Pen(fg, 1.35f))
                using (var brush = new SolidBrush(fg))
                {
                    if (activePin)
                    {
                        g.FillRectangle(brush, -3.5f, -5.5f, 7f, 2f);
                        g.FillRectangle(brush, -2.5f, -3.5f, 5f, 4f);
                        g.FillRectangle(brush, -4.5f, 0.5f, 9f, 1.8f);
                    }
                    else
                    {
                        g.DrawLine(pen, -3f, -5.5f, 3f, -5.5f);
                        g.DrawLine(pen, -2f, -5.5f, -2.5f, 0.5f);
                        g.DrawLine(pen, 2f, -5.5f, 2.5f, 0.5f);
                        g.DrawLine(pen, -4.5f, 0.5f, 4.5f, 0.5f);
                    }
                    g.DrawLine(pen, 0f, 2f, 0f, 6.5f);
                }
                g.Restore(saved);
            }
        }
    }
}
