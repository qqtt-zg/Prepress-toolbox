using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WindowsFormsApp3.Forms.Panels
{
    /// <summary>
    /// 轻量圆角边框卡片容器（让 WinForms 面板具备清晰层次感并兼容浅/深色主题）
    /// </summary>
    internal class CleanCardPanel : Panel
    {
        public Color BorderColor { get; set; } = Color.FromArgb(226, 232, 240);
        public int CornerRadius { get; set; } = 8;
        public bool DashedBorder { get; set; }

        public CleanCardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = BuildRoundPath(rect, CornerRadius))
            using (var pen = new Pen(BorderColor, DashedBorder ? 1.5f : 1f))
            {
                if (DashedBorder)
                    pen.DashStyle = DashStyle.Dash;
                e.Graphics.DrawPath(pen, path);
            }
        }

        private static GraphicsPath BuildRoundPath(Rectangle rect, int radius)
        {
            var path = new GraphicsPath();
            int d = Math.Max(2, radius * 2);
            if (rect.Width < d || rect.Height < d)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    partial class PdfSplitPanel
    {
        /// <summary>
        /// 必需的设计器变量。
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// 清理所有正在使用的资源。
        /// </summary>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region 组件设计器生成的代码

        private void InitializeComponent()
        {
            this._modeHeaderPanel = new System.Windows.Forms.Panel();
            this._modeSegmentWrap = new CleanCardPanel();
            this._modeButtonFlow = new System.Windows.Forms.FlowLayoutPanel();
            this._btnModeMerge = new AntdUI.Button();
            this._btnModeSplit = new AntdUI.Button();
            this._lblTopHint = new AntdUI.Label();
            this._headerDivider = new System.Windows.Forms.Panel();

            // ==================== 合并视图控件 ====================
            this._mergePagePanel = new System.Windows.Forms.Panel();

            this._mergeResultBanner = new CleanCardPanel();
            this._lblMergeResultInfo = new AntdUI.Label();
            this._mergeResultActionsFlow = new System.Windows.Forms.FlowLayoutPanel();
            this._btnOpenMergedFile = new AntdUI.Button();
            this._btnOpenMergedFolder = new AntdUI.Button();
            this._btnGoToSplitAfterMerge = new AntdUI.Button();

            this._mergeMainCard = new CleanCardPanel();
            this._mergeToolbarPanel = new System.Windows.Forms.Panel();
            this._mergeToolbarFlow = new System.Windows.Forms.FlowLayoutPanel();
            this._btnAddMergePdfs = new AntdUI.Button();
            this._btnDetectFinishedSize = new AntdUI.Button();
            this._btnSortByFinishedSize = new AntdUI.Button();
            this._btnSortByName = new AntdUI.Button();
            this._btnMoveUpMerge = new AntdUI.Button();
            this._btnMoveDownMerge = new AntdUI.Button();
            this._btnRemoveMerge = new AntdUI.Button();
            this._btnClearMerge = new AntdUI.Button();
            this._lblMergeStats = new AntdUI.Label();
            this._mergeToolbarDivider = new System.Windows.Forms.Panel();

            this._mergeGridContainer = new System.Windows.Forms.Panel();
            this._dgvMerge = new Krypton.Toolkit.KryptonDataGridView();
            this._mergeEmptyCard = new CleanCardPanel();
            this._lblMergeEmptyHint = new AntdUI.Label();
            this.ColumnMergeIndex = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.ColumnMergeFileName = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.ColumnMergePageSize = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.ColumnMergeFinishedSize = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.ColumnMergePageCount = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.ColumnMergeRange = new System.Windows.Forms.DataGridViewTextBoxColumn();

            this._mergeOutputDivider = new System.Windows.Forms.Panel();
            this._mergeGroupPreviewPanel = new System.Windows.Forms.Panel();
            this._lblMergeGroupPreview = new AntdUI.Label();
            this._mergeOutputPanel = new System.Windows.Forms.TableLayoutPanel();
            this._mergeModeSwitchWrap = new CleanCardPanel();
            this._mergeModeSwitchFlow = new System.Windows.Forms.FlowLayoutPanel();
            this._btnMergeModeSingle = new AntdUI.Button();
            this._btnMergeModeBySize = new AntdUI.Button();
            this._lblMergeFileNameTitle = new AntdUI.Label();
            this._txtMergeOutputName = new AntdUI.Input();
            this._lblMergeDirTitle = new AntdUI.Label();
            this._txtMergeOutputDir = new AntdUI.Input();
            this._btnChangeMergeDir = new AntdUI.Button();

            this._mergeBottomCard = new CleanCardPanel();
            this._mergeBottomPanel = new System.Windows.Forms.TableLayoutPanel();
            this._btnExecuteMerge = new AntdUI.Button();
            this._btnCancelMerge = new AntdUI.Button();
            this._mergeProgressBar = new AntdUI.Progress();
            this._lblMergeStatus = new AntdUI.Label();

            // ==================== 拆分视图控件 ====================
            this._splitPagePanel = new System.Windows.Forms.Panel();
            this._splitTopContainer = new System.Windows.Forms.Panel();

            this._splitSourceCard = new CleanCardPanel();
            this._splitSourcePanel = new System.Windows.Forms.TableLayoutPanel();
            this._lblPdf = new AntdUI.Label();
            this._txtPdfPath = new AntdUI.Input();
            this._btnBrowsePdf = new AntdUI.Button();
            this._lblSourcePageCount = new AntdUI.Label();
            this._lblAutoMatched = new AntdUI.Label();

            this._splitRenameCard = new CleanCardPanel();
            this._splitRenamePanel = new System.Windows.Forms.FlowLayoutPanel();
            this._lblRenameTitle = new AntdUI.Label();
            this._lblPrefix = new AntdUI.Label();
            this._txtPrefix = new AntdUI.Input();
            this._lblSuffix = new AntdUI.Label();
            this._txtSuffix = new AntdUI.Input();
            this._lblFind = new AntdUI.Label();
            this._txtFindText = new AntdUI.Input();
            this._lblReplaceArrow = new AntdUI.Label();
            this._txtReplaceText = new AntdUI.Input();
            this._btnPresetOrig = new AntdUI.Button();
            this._btnPresetPrefix = new AntdUI.Button();
            this._btnPresetSuffix = new AntdUI.Button();
            this._btnPresetImpose = new AntdUI.Button();
            this._btnToggleSequence = new AntdUI.Button();

            this._splitSequenceBar = new CleanCardPanel();
            this._splitSequenceFlow = new System.Windows.Forms.FlowLayoutPanel();
            this._lblSeqTitle = new AntdUI.Label();
            this._lblSeqPos = new AntdUI.Label();
            this._btnSeqPosBefore = new AntdUI.Button();
            this._btnSeqPosAfter = new AntdUI.Button();
            this._lblSeqStart = new AntdUI.Label();
            this._txtSeqStart = new AntdUI.Input();
            this._lblSeqPad = new AntdUI.Label();
            this._btnSeqPad1 = new AntdUI.Button();
            this._btnSeqPad2 = new AntdUI.Button();
            this._btnSeqPad3 = new AntdUI.Button();
            this._lblSeqSep = new AntdUI.Label();
            this._btnSeqSepUnder = new AntdUI.Button();
            this._btnSeqSepDash = new AntdUI.Button();
            this._btnSeqSepSpace = new AntdUI.Button();
            this._btnSeqSepNone = new AntdUI.Button();
            this._lblSeqExample = new AntdUI.Label();

            this._splitGridCard = new CleanCardPanel();
            this._toolbarRow = new System.Windows.Forms.FlowLayoutPanel();
            this._splitToolbarDivider = new System.Windows.Forms.Panel();
            this._btnPaste = new AntdUI.Button();
            this._btnBrowseExcel = new AntdUI.Button();
            this._btnAddRow = new AntdUI.Button();
            this._btnDeleteRow = new AntdUI.Button();
            this._btnClearTable = new AntdUI.Button();
            this._lblTableHint = new AntdUI.Label();

            this._dgvPreview = new Krypton.Toolkit.KryptonDataGridView();
            this.ColumnIndex = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.ColumnOriginalName = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.ColumnFileName = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.ColumnPageCount = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.ColumnStartPage = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.ColumnEndPage = new System.Windows.Forms.DataGridViewTextBoxColumn();

            this._splitBottomCard = new CleanCardPanel();
            this._bottomPanel = new System.Windows.Forms.TableLayoutPanel();
            this._lblSplitOutMode = new AntdUI.Label();
            this._cmbSplitOutputMode = new AntdUI.Select();
            this._btnExecuteSplit = new AntdUI.Button();
            this._btnCancel = new AntdUI.Button();
            this._progressBar = new AntdUI.Progress();
            this._lblStatus = new AntdUI.Label();

            this._modeHeaderPanel.SuspendLayout();
            this._modeSegmentWrap.SuspendLayout();
            this._modeButtonFlow.SuspendLayout();
            this._mergePagePanel.SuspendLayout();
            this._mergeResultBanner.SuspendLayout();
            this._mergeResultActionsFlow.SuspendLayout();
            this._mergeMainCard.SuspendLayout();
            this._mergeToolbarPanel.SuspendLayout();
            this._mergeToolbarFlow.SuspendLayout();
            this._mergeGridContainer.SuspendLayout();
            this._mergeEmptyCard.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this._dgvMerge)).BeginInit();
            this._mergeOutputPanel.SuspendLayout();
            this._mergeBottomCard.SuspendLayout();
            this._mergeBottomPanel.SuspendLayout();
            this._splitPagePanel.SuspendLayout();
            this._splitTopContainer.SuspendLayout();
            this._splitSourceCard.SuspendLayout();
            this._splitSourcePanel.SuspendLayout();
            this._splitRenameCard.SuspendLayout();
            this._splitRenamePanel.SuspendLayout();
            this._splitSequenceBar.SuspendLayout();
            this._splitSequenceFlow.SuspendLayout();
            this._splitGridCard.SuspendLayout();
            this._toolbarRow.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this._dgvPreview)).BeginInit();
            this._splitBottomCard.SuspendLayout();
            this._bottomPanel.SuspendLayout();
            this.SuspendLayout();

            Color canvasBg = Color.FromArgb(244, 246, 250);
            Color subtleBg = Color.FromArgb(248, 250, 252);
            Color dividerColor = Color.FromArgb(229, 233, 240);
            Color mutedText = Color.FromArgb(100, 116, 139);

            // =================================================================
            // 1. 顶部栏（浅灰胶囊分段切换 + 底部分割线）
            // =================================================================
            this._modeHeaderPanel.Dock = DockStyle.Top;
            this._modeHeaderPanel.Height = 56;
            this._modeHeaderPanel.BackColor = Color.White;
            this._modeHeaderPanel.Padding = new Padding(16, 9, 16, 9);
            this._modeHeaderPanel.Controls.Add(this._lblTopHint);
            this._modeHeaderPanel.Controls.Add(this._modeSegmentWrap);

            this._headerDivider.Dock = DockStyle.Top;
            this._headerDivider.Height = 1;
            this._headerDivider.BackColor = dividerColor;

            this._modeSegmentWrap.Dock = DockStyle.Left;
            this._modeSegmentWrap.Width = 270;
            this._modeSegmentWrap.BackColor = Color.FromArgb(241, 245, 249);
            this._modeSegmentWrap.BorderColor = Color.FromArgb(226, 232, 240);
            this._modeSegmentWrap.CornerRadius = 8;
            this._modeSegmentWrap.Padding = new Padding(3);
            this._modeSegmentWrap.Controls.Add(this._modeButtonFlow);

            this._modeButtonFlow.Dock = DockStyle.Fill;
            this._modeButtonFlow.WrapContents = false;
            this._modeButtonFlow.BackColor = Color.Transparent;
            this._modeButtonFlow.Controls.Add(this._btnModeMerge);
            this._modeButtonFlow.Controls.Add(this._btnModeSplit);

            this._btnModeMerge.Name = "_btnModeMerge";
            this._btnModeMerge.Text = "1. 合并 PDF";
            this._btnModeMerge.IconSvg = "MergeCellsOutlined";
            this._btnModeMerge.Size = new Size(128, 30);
            this._btnModeMerge.Margin = new Padding(0, 0, 4, 0);
            this._btnModeMerge.Type = AntdUI.TTypeMini.Primary;
            this._btnModeMerge.BorderWidth = 0f;
            this._btnModeMerge.Radius = 6;
            this._btnModeMerge.Font = new Font("微软雅黑", 9.25F, FontStyle.Bold);
            this._btnModeMerge.Click += new EventHandler(this.BtnModeMerge_Click);

            this._btnModeSplit.Name = "_btnModeSplit";
            this._btnModeSplit.Text = "2. 拆分 PDF";
            this._btnModeSplit.IconSvg = "ScissorOutlined";
            this._btnModeSplit.Size = new Size(128, 30);
            this._btnModeSplit.Margin = new Padding(0);
            this._btnModeSplit.Type = AntdUI.TTypeMini.Default;
            this._btnModeSplit.BorderWidth = 0f;
            this._btnModeSplit.Radius = 6;
            this._btnModeSplit.Font = new Font("微软雅黑", 9.25F, FontStyle.Bold);
            this._btnModeSplit.Click += new EventHandler(this.BtnModeSplit_Click);

            this._lblTopHint.Name = "_lblTopHint";
            this._lblTopHint.Dock = DockStyle.Fill;
            this._lblTopHint.Text = "支持直接将 PDF 拖入窗口";
            this._lblTopHint.ForeColor = mutedText;
            this._lblTopHint.TextAlign = ContentAlignment.MiddleRight;
            this._lblTopHint.Font = new Font("微软雅黑", 9F);

            // =================================================================
            // 2. 合并 PDF 视图（浅灰画布 + 白色卡片分层）
            // =================================================================
            this._mergePagePanel.Dock = DockStyle.Fill;
            this._mergePagePanel.BackColor = canvasBg;
            this._mergePagePanel.Padding = new Padding(14, 12, 14, 12);
            this._mergePagePanel.Controls.Add(this._mergeMainCard);
            this._mergePagePanel.Controls.Add(CreateVerticalGap(10, DockStyle.Top));
            this._mergePagePanel.Controls.Add(this._mergeResultBanner);
            this._mergePagePanel.Controls.Add(CreateVerticalGap(10, DockStyle.Bottom));
            this._mergePagePanel.Controls.Add(this._mergeBottomCard);

            // 2.1 合并完成轻量提示卡片（默认隐藏）
            this._mergeResultBanner.Dock = DockStyle.Top;
            this._mergeResultBanner.Height = 48;
            this._mergeResultBanner.Visible = false;
            this._mergeResultBanner.BackColor = Color.FromArgb(236, 253, 245);
            this._mergeResultBanner.BorderColor = Color.FromArgb(167, 243, 208);
            this._mergeResultBanner.CornerRadius = 8;
            this._mergeResultBanner.Padding = new Padding(14, 8, 12, 8);
            this._mergeResultBanner.Controls.Add(this._lblMergeResultInfo);
            this._mergeResultBanner.Controls.Add(this._mergeResultActionsFlow);

            this._mergeResultActionsFlow.Dock = DockStyle.Right;
            this._mergeResultActionsFlow.AutoSize = true;
            this._mergeResultActionsFlow.WrapContents = false;
            this._mergeResultActionsFlow.BackColor = Color.Transparent;
            this._mergeResultActionsFlow.Controls.Add(this._btnOpenMergedFile);
            this._mergeResultActionsFlow.Controls.Add(this._btnOpenMergedFolder);
            this._mergeResultActionsFlow.Controls.Add(this._btnGoToSplitAfterMerge);

            StyleSecondaryButton(this._btnOpenMergedFile, "打开文件", "ExportOutlined", 92, 30);
            this._btnOpenMergedFile.Margin = new Padding(0, 1, 6, 0);
            this._btnOpenMergedFile.Click += new EventHandler(this.BtnOpenMergedFile_Click);

            StyleSecondaryButton(this._btnOpenMergedFolder, "所在文件夹", "FolderOpenOutlined", 104, 30);
            this._btnOpenMergedFolder.Margin = new Padding(0, 1, 6, 0);
            this._btnOpenMergedFolder.Click += new EventHandler(this.BtnOpenMergedFolder_Click);

            this._btnGoToSplitAfterMerge.Name = "_btnGoToSplitAfterMerge";
            this._btnGoToSplitAfterMerge.Text = "去拆分 →";
            this._btnGoToSplitAfterMerge.Type = AntdUI.TTypeMini.Success;
            this._btnGoToSplitAfterMerge.Radius = 6;
            this._btnGoToSplitAfterMerge.Size = new Size(88, 30);
            this._btnGoToSplitAfterMerge.Margin = new Padding(0, 1, 0, 0);
            this._btnGoToSplitAfterMerge.Click += new EventHandler(this.BtnGoToSplitAfterMerge_Click);

            this._lblMergeResultInfo.Name = "_lblMergeResultInfo";
            this._lblMergeResultInfo.Dock = DockStyle.Fill;
            this._lblMergeResultInfo.ForeColor = Color.FromArgb(4, 120, 87);
            this._lblMergeResultInfo.Font = new Font("微软雅黑", 9F, FontStyle.Bold);
            this._lblMergeResultInfo.TextAlign = ContentAlignment.MiddleLeft;
            this._lblMergeResultInfo.Text = "合并完成";

            // 2.2 合并核心主卡片（工具栏 + 表格 + 合并输出条）
            this._mergeMainCard.Dock = DockStyle.Fill;
            this._mergeMainCard.BackColor = Color.White;
            this._mergeMainCard.BorderColor = Color.FromArgb(226, 232, 240);
            this._mergeMainCard.CornerRadius = 8;
            this._mergeMainCard.Padding = new Padding(1);
            this._mergeMainCard.Controls.Add(this._mergeGridContainer);
            this._mergeMainCard.Controls.Add(this._mergeToolbarDivider);
            this._mergeMainCard.Controls.Add(this._mergeToolbarPanel);
            this._mergeMainCard.Controls.Add(this._mergeOutputDivider);
            this._mergeMainCard.Controls.Add(this._mergeOutputPanel);
            this._mergeMainCard.Controls.Add(this._mergeGroupPreviewPanel);

            this._mergeToolbarPanel.Dock = DockStyle.Top;
            this._mergeToolbarPanel.Height = 48;
            this._mergeToolbarPanel.BackColor = Color.White;
            this._mergeToolbarPanel.Padding = new Padding(12, 8, 12, 8);
            this._mergeToolbarPanel.Controls.Add(this._lblMergeStats);
            this._mergeToolbarPanel.Controls.Add(this._mergeToolbarFlow);

            this._mergeToolbarDivider.Dock = DockStyle.Top;
            this._mergeToolbarDivider.Height = 1;
            this._mergeToolbarDivider.BackColor = dividerColor;

            this._mergeToolbarFlow.Dock = DockStyle.Left;
            this._mergeToolbarFlow.AutoSize = true;
            this._mergeToolbarFlow.WrapContents = false;
            this._mergeToolbarFlow.BackColor = Color.Transparent;
            this._mergeToolbarFlow.Controls.Add(this._btnAddMergePdfs);
            this._mergeToolbarFlow.Controls.Add(this._btnDetectFinishedSize);
            this._mergeToolbarFlow.Controls.Add(this._btnSortByFinishedSize);
            this._mergeToolbarFlow.Controls.Add(this._btnSortByName);
            this._mergeToolbarFlow.Controls.Add(this._btnMoveUpMerge);
            this._mergeToolbarFlow.Controls.Add(this._btnMoveDownMerge);
            this._mergeToolbarFlow.Controls.Add(this._btnRemoveMerge);
            this._mergeToolbarFlow.Controls.Add(this._btnClearMerge);

            StyleSoftPrimaryButton(this._btnAddMergePdfs, "添加 PDF", "PlusOutlined", 98, 30);
            this._btnAddMergePdfs.Margin = new Padding(0, 0, 6, 0);
            this._btnAddMergePdfs.Click += new EventHandler(this.BtnAddMergePdfs_Click);

            StyleSecondaryButton(this._btnDetectFinishedSize, "识别成品尺寸", "ScanOutlined", 118, 30);
            this._btnDetectFinishedSize.Name = "_btnDetectFinishedSize";
            this._btnDetectFinishedSize.Margin = new Padding(0, 0, 6, 0);
            this._btnDetectFinishedSize.Click += new EventHandler(this.BtnDetectFinishedSize_Click);

            // 按成品尺寸排序按钮：初始隐藏，点击「识别成品尺寸」后显示
            StyleSecondaryButton(this._btnSortByFinishedSize, "按成品尺寸排序", "SortAscendingOutlined", 136, 30);
            this._btnSortByFinishedSize.Margin = new Padding(0, 0, 6, 0);
            this._btnSortByFinishedSize.Visible = false;
            this._btnSortByFinishedSize.Click += new EventHandler(this.BtnSortByFinishedSize_Click);

            StyleSecondaryButton(this._btnSortByName, "按名称", null, 68, 30);
            this._btnSortByName.Margin = new Padding(0, 0, 6, 0);
            this._btnSortByName.Click += new EventHandler(this.BtnSortByName_Click);

            StyleSecondaryButton(this._btnMoveUpMerge, "↑", null, 34, 30);
            this._btnMoveUpMerge.Margin = new Padding(0, 0, 4, 0);
            this._btnMoveUpMerge.Click += new EventHandler(this.BtnMoveUpMerge_Click);

            StyleSecondaryButton(this._btnMoveDownMerge, "↓", null, 34, 30);
            this._btnMoveDownMerge.Margin = new Padding(0, 0, 6, 0);
            this._btnMoveDownMerge.Click += new EventHandler(this.BtnMoveDownMerge_Click);

            StyleSecondaryButton(this._btnRemoveMerge, "移除", null, 58, 30);
            this._btnRemoveMerge.Margin = new Padding(0, 0, 4, 0);
            this._btnRemoveMerge.Click += new EventHandler(this.BtnRemoveMerge_Click);

            StyleSecondaryButton(this._btnClearMerge, "清空", null, 58, 30);
            this._btnClearMerge.Name = "_btnClearMerge";
            this._btnClearMerge.Margin = new Padding(0);
            this._btnClearMerge.Click += new EventHandler(this.BtnClearMerge_Click);

            this._lblMergeStats.Name = "_lblMergeStats";
            this._lblMergeStats.Dock = DockStyle.Fill;
            this._lblMergeStats.TextAlign = ContentAlignment.MiddleRight;
            this._lblMergeStats.ForeColor = mutedText;
            this._lblMergeStats.Font = new Font("微软雅黑", 8.75F);
            this._lblMergeStats.Text = "0 个文件 · 共 0 页";

            // 合并表格容器
            this._mergeGridContainer.Dock = DockStyle.Fill;
            this._mergeGridContainer.BackColor = Color.White;
            this._mergeGridContainer.Controls.Add(this._mergeEmptyCard);
            this._mergeGridContainer.Controls.Add(this._dgvMerge);

            this._mergeEmptyCard.Dock = DockStyle.Fill;
            this._mergeEmptyCard.BackColor = Color.FromArgb(248, 251, 255);
            this._mergeEmptyCard.BorderColor = Color.FromArgb(147, 197, 253);
            this._mergeEmptyCard.DashedBorder = true;
            this._mergeEmptyCard.CornerRadius = 10;
            this._mergeEmptyCard.Padding = new Padding(24);
            this._mergeEmptyCard.Controls.Add(this._lblMergeEmptyHint);

            this._lblMergeEmptyHint.Name = "_lblMergeEmptyHint";
            this._lblMergeEmptyHint.Dock = DockStyle.Fill;
            this._lblMergeEmptyHint.TextAlign = ContentAlignment.MiddleCenter;
            this._lblMergeEmptyHint.ForeColor = Color.FromArgb(71, 85, 105);
            this._lblMergeEmptyHint.Font = new Font("微软雅黑", 10F);
            this._lblMergeEmptyHint.Text = "将需要一起用 PitStop 处理的多个 PDF 拖到这里，或点击上方「添加 PDF」\r\n\r\n合并时会自动记住原文件名和页数；如需按内容成品尺寸排序归类，可点击「识别成品尺寸」";

            ConfigureGridStyle(this._dgvMerge);
            this._dgvMerge.Name = "_dgvMerge";
            this._dgvMerge.ReadOnly = false;
            this._dgvMerge.EditMode = DataGridViewEditMode.EditProgrammatically;
            this._dgvMerge.Dock = DockStyle.Fill;
            this._dgvMerge.Columns.AddRange(new DataGridViewColumn[]
            {
                this.ColumnMergeIndex,
                this.ColumnMergeFileName,
                this.ColumnMergePageSize,
                this.ColumnMergeFinishedSize,
                this.ColumnMergePageCount,
                this.ColumnMergeRange
            });

            this.ColumnMergeIndex.Name = "ColumnMergeIndex";
            this.ColumnMergeIndex.HeaderText = "顺序 ↺";
            this.ColumnMergeIndex.ToolTipText = "点击恢复初始添加顺序";
            this.ColumnMergeIndex.ReadOnly = true;
            this.ColumnMergeIndex.Width = 60;
            this.ColumnMergeIndex.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            this.ColumnMergeIndex.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            this.ColumnMergeIndex.SortMode = DataGridViewColumnSortMode.Programmatic;

            this.ColumnMergeFileName.Name = "ColumnMergeFileName";
            this.ColumnMergeFileName.HeaderText = "原文件名（支持直接拖入追加） ⇅";
            this.ColumnMergeFileName.ReadOnly = true;
            this.ColumnMergeFileName.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            this.ColumnMergeFileName.SortMode = DataGridViewColumnSortMode.Programmatic;
            this.ColumnMergeFileName.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            this.ColumnMergeFileName.DefaultCellStyle.Padding = new Padding(12, 0, 8, 0);
            this.ColumnMergeFileName.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleLeft;
            this.ColumnMergeFileName.HeaderCell.Style.Padding = new Padding(12, 0, 0, 0);

            this.ColumnMergePageSize.Name = "ColumnMergePageSize";
            this.ColumnMergePageSize.HeaderText = "页面尺寸 ⇅";
            this.ColumnMergePageSize.ReadOnly = true;
            this.ColumnMergePageSize.Width = 126;
            this.ColumnMergePageSize.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            this.ColumnMergePageSize.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            this.ColumnMergePageSize.SortMode = DataGridViewColumnSortMode.Programmatic;

            // 成品尺寸列默认隐藏，只有点击「识别成品尺寸」后才显示；支持点击下拉选已识别尺寸或双击手填
            this.ColumnMergeFinishedSize.Name = "ColumnMergeFinishedSize";
            this.ColumnMergeFinishedSize.HeaderText = "成品尺寸 (内容) ⇅";
            this.ColumnMergeFinishedSize.ReadOnly = false;
            this.ColumnMergeFinishedSize.Width = 152;
            this.ColumnMergeFinishedSize.Visible = false;
            this.ColumnMergeFinishedSize.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            this.ColumnMergeFinishedSize.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            this.ColumnMergeFinishedSize.SortMode = DataGridViewColumnSortMode.Programmatic;

            this.ColumnMergePageCount.Name = "ColumnMergePageCount";
            this.ColumnMergePageCount.HeaderText = "页数 ⇅";
            this.ColumnMergePageCount.ReadOnly = true;
            this.ColumnMergePageCount.Width = 76;
            this.ColumnMergePageCount.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            this.ColumnMergePageCount.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            this.ColumnMergePageCount.SortMode = DataGridViewColumnSortMode.Programmatic;

            this.ColumnMergeRange.Name = "ColumnMergeRange";
            this.ColumnMergeRange.HeaderText = "合并后页码 ⇅";
            this.ColumnMergeRange.ToolTipText = "点击整体倒序";
            this.ColumnMergeRange.ReadOnly = true;
            this.ColumnMergeRange.Width = 110;
            this.ColumnMergeRange.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            this.ColumnMergeRange.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            this.ColumnMergeRange.SortMode = DataGridViewColumnSortMode.Programmatic;

            // 合并输出条（嵌入主卡片底部，微灰底区分）
            this._mergeOutputDivider.Dock = DockStyle.Bottom;
            this._mergeOutputDivider.Height = 1;
            this._mergeOutputDivider.BackColor = dividerColor;

            this._mergeOutputPanel.Dock = DockStyle.Bottom;
            this._mergeOutputPanel.Height = 46;
            this._mergeOutputPanel.BackColor = subtleBg;
            this._mergeOutputPanel.Padding = new Padding(12, 7, 12, 7);
            this._mergeOutputPanel.ColumnCount = 6;
            this._mergeOutputPanel.RowCount = 1;
            this._mergeOutputPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            this._mergeOutputPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92F));
            this._mergeOutputPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 212F));
            this._mergeOutputPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 62F));
            this._mergeOutputPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            this._mergeOutputPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 74F));
            this._mergeOutputPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            this._mergeOutputPanel.Controls.Add(this._mergeModeSwitchWrap, 0, 0);
            this._mergeOutputPanel.Controls.Add(this._lblMergeFileNameTitle, 1, 0);
            this._mergeOutputPanel.Controls.Add(this._txtMergeOutputName, 2, 0);
            this._mergeOutputPanel.Controls.Add(this._lblMergeDirTitle, 3, 0);
            this._mergeOutputPanel.Controls.Add(this._txtMergeOutputDir, 4, 0);
            this._mergeOutputPanel.Controls.Add(this._btnChangeMergeDir, 5, 0);

            this._mergeModeSwitchWrap.Name = "_mergeModeSwitchWrap";
            this._mergeModeSwitchWrap.Visible = false;
            this._mergeModeSwitchWrap.BackColor = Color.White;
            this._mergeModeSwitchWrap.BorderColor = Color.FromArgb(203, 213, 225);
            this._mergeModeSwitchWrap.CornerRadius = 6;
            this._mergeModeSwitchWrap.Padding = new Padding(2);
            this._mergeModeSwitchWrap.Size = new Size(214, 30);
            this._mergeModeSwitchWrap.Margin = new Padding(0, 1, 12, 1);
            this._mergeModeSwitchWrap.Controls.Add(this._mergeModeSwitchFlow);

            this._mergeModeSwitchFlow.Dock = DockStyle.Fill;
            this._mergeModeSwitchFlow.WrapContents = false;
            this._mergeModeSwitchFlow.BackColor = Color.Transparent;
            this._mergeModeSwitchFlow.Controls.Add(this._btnMergeModeSingle);
            this._mergeModeSwitchFlow.Controls.Add(this._btnMergeModeBySize);

            this._btnMergeModeSingle.Name = "_btnMergeModeSingle";
            this._btnMergeModeSingle.Text = "合为一个 PDF";
            this._btnMergeModeSingle.Radius = 5;
            this._btnMergeModeSingle.Size = new Size(92, 24);
            this._btnMergeModeSingle.Font = new Font("微软雅黑", 8.25F, FontStyle.Bold);
            this._btnMergeModeSingle.Margin = new Padding(0, 0, 2, 0);
            this._btnMergeModeSingle.Click += new EventHandler(this.BtnMergeModeSingle_Click);

            this._btnMergeModeBySize.Name = "_btnMergeModeBySize";
            this._btnMergeModeBySize.Text = "按成品尺寸分别合并";
            this._btnMergeModeBySize.Radius = 5;
            this._btnMergeModeBySize.Size = new Size(116, 24);
            this._btnMergeModeBySize.Font = new Font("微软雅黑", 8.25F, FontStyle.Bold);
            this._btnMergeModeBySize.Margin = new Padding(0);
            this._btnMergeModeBySize.Click += new EventHandler(this.BtnMergeModeBySize_Click);

            this._mergeGroupPreviewPanel.Name = "_mergeGroupPreviewPanel";
            this._mergeGroupPreviewPanel.Dock = DockStyle.Bottom;
            this._mergeGroupPreviewPanel.Height = 32;
            this._mergeGroupPreviewPanel.Visible = false;
            this._mergeGroupPreviewPanel.BackColor = Color.FromArgb(245, 243, 255);
            this._mergeGroupPreviewPanel.Padding = new Padding(12, 4, 12, 6);
            this._mergeGroupPreviewPanel.Controls.Add(this._lblMergeGroupPreview);

            this._lblMergeGroupPreview.Name = "_lblMergeGroupPreview";
            this._lblMergeGroupPreview.Dock = DockStyle.Fill;
            this._lblMergeGroupPreview.ForeColor = Color.FromArgb(91, 33, 182);
            this._lblMergeGroupPreview.Font = new Font("微软雅黑", 8.25F);
            this._lblMergeGroupPreview.TextAlign = ContentAlignment.MiddleLeft;
            this._lblMergeGroupPreview.AutoEllipsis = true;

            this._lblMergeFileNameTitle.Text = "合并文件名";
            this._lblMergeFileNameTitle.Dock = DockStyle.Fill;
            this._lblMergeFileNameTitle.ForeColor = Color.FromArgb(51, 65, 85);
            this._lblMergeFileNameTitle.TextAlign = ContentAlignment.MiddleLeft;

            this._txtMergeOutputName.Name = "_txtMergeOutputName";
            this._txtMergeOutputName.Dock = DockStyle.Fill;
            this._txtMergeOutputName.PlaceholderText = "例如：合批待处理.pdf";
            this._txtMergeOutputName.Radius = 6;
            this._txtMergeOutputName.Margin = new Padding(0, 1, 14, 1);

            this._lblMergeDirTitle.Text = "保存到";
            this._lblMergeDirTitle.Dock = DockStyle.Fill;
            this._lblMergeDirTitle.ForeColor = Color.FromArgb(51, 65, 85);
            this._lblMergeDirTitle.TextAlign = ContentAlignment.MiddleRight;

            this._txtMergeOutputDir.Name = "_txtMergeOutputDir";
            this._txtMergeOutputDir.Dock = DockStyle.Fill;
            this._txtMergeOutputDir.ReadOnly = true;
            this._txtMergeOutputDir.Radius = 6;
            this._txtMergeOutputDir.PlaceholderText = "默认保存到第一个源 PDF 所在目录";
            this._txtMergeOutputDir.Margin = new Padding(8, 1, 8, 1);

            StyleSecondaryButton(this._btnChangeMergeDir, "更改", null, 68, 30);
            this._btnChangeMergeDir.Dock = DockStyle.Fill;
            this._btnChangeMergeDir.Margin = new Padding(0, 1, 0, 1);
            this._btnChangeMergeDir.Click += new EventHandler(this.BtnChangeMergeDir_Click);

            // 2.3 合并底部操作卡片
            this._mergeBottomCard.Dock = DockStyle.Bottom;
            this._mergeBottomCard.Height = 56;
            this._mergeBottomCard.BackColor = Color.White;
            this._mergeBottomCard.BorderColor = Color.FromArgb(226, 232, 240);
            this._mergeBottomCard.CornerRadius = 8;
            this._mergeBottomCard.Padding = new Padding(12, 9, 12, 9);
            this._mergeBottomCard.Controls.Add(this._mergeBottomPanel);

            this._mergeBottomPanel.Dock = DockStyle.Fill;
            this._mergeBottomPanel.ColumnCount = 4;
            this._mergeBottomPanel.RowCount = 1;
            this._mergeBottomPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            this._mergeBottomPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76F));
            this._mergeBottomPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180F));
            this._mergeBottomPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            this._mergeBottomPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            this._mergeBottomPanel.Controls.Add(this._btnExecuteMerge, 0, 0);
            this._mergeBottomPanel.Controls.Add(this._btnCancelMerge, 1, 0);
            this._mergeBottomPanel.Controls.Add(this._mergeProgressBar, 2, 0);
            this._mergeBottomPanel.Controls.Add(this._lblMergeStatus, 3, 0);

            this._btnExecuteMerge.Name = "_btnExecuteMerge";
            this._btnExecuteMerge.Text = "合并为一个 PDF";
            this._btnExecuteMerge.IconSvg = "MergeCellsOutlined";
            this._btnExecuteMerge.Type = AntdUI.TTypeMini.Primary;
            this._btnExecuteMerge.Radius = 6;
            this._btnExecuteMerge.Font = new Font("微软雅黑", 9.25F, FontStyle.Bold);
            this._btnExecuteMerge.Size = new Size(162, 34);
            this._btnExecuteMerge.Dock = DockStyle.Fill;
            this._btnExecuteMerge.Margin = new Padding(0, 1, 8, 1);
            this._btnExecuteMerge.Click += new EventHandler(this.BtnExecuteMerge_Click);

            StyleSecondaryButton(this._btnCancelMerge, "取消", null, 68, 30);
            this._btnCancelMerge.Enabled = false;
            this._btnCancelMerge.Dock = DockStyle.Fill;
            this._btnCancelMerge.Margin = new Padding(0, 1, 12, 1);
            this._btnCancelMerge.Click += new EventHandler(this.BtnCancelMerge_Click);

            this._mergeProgressBar.Name = "_mergeProgressBar";
            this._mergeProgressBar.Dock = DockStyle.Fill;
            this._mergeProgressBar.Margin = new Padding(0, 8, 12, 8);

            this._lblMergeStatus.Name = "_lblMergeStatus";
            this._lblMergeStatus.Dock = DockStyle.Fill;
            this._lblMergeStatus.ForeColor = mutedText;
            this._lblMergeStatus.TextAlign = ContentAlignment.MiddleLeft;
            this._lblMergeStatus.Text = "就绪 - 拖入多个 PDF 后一键合并，如需按成品尺寸归类可先点「识别成品尺寸」";

            // =================================================================
            // 3. 拆分 PDF 视图（浅灰画布 + 三层清晰卡片）
            // =================================================================
            this._splitPagePanel.Dock = DockStyle.Fill;
            this._splitPagePanel.BackColor = canvasBg;
            this._splitPagePanel.Padding = new Padding(14, 12, 14, 12);
            this._splitPagePanel.Visible = false;
            this._splitPagePanel.Controls.Add(this._splitGridCard);
            this._splitPagePanel.Controls.Add(CreateVerticalGap(10, DockStyle.Top));
            this._splitPagePanel.Controls.Add(this._splitTopContainer);
            this._splitPagePanel.Controls.Add(CreateVerticalGap(10, DockStyle.Bottom));
            this._splitPagePanel.Controls.Add(this._splitBottomCard);

            this._splitTopContainer.Dock = DockStyle.Top;
            this._splitTopContainer.Height = 108;
            this._splitTopContainer.BackColor = Color.Transparent;
            this._splitTopContainer.Controls.Add(this._splitRenameCard);
            this._splitTopContainer.Controls.Add(CreateVerticalGap(8, DockStyle.Top));
            this._splitTopContainer.Controls.Add(this._splitSourceCard);

            // 3.1 源 PDF 卡片（去掉冗余 PDF 文字图标，视觉简洁利落）
            this._splitSourceCard.Dock = DockStyle.Top;
            this._splitSourceCard.Height = 50;
            this._splitSourceCard.BackColor = Color.White;
            this._splitSourceCard.BorderColor = Color.FromArgb(226, 232, 240);
            this._splitSourceCard.CornerRadius = 8;
            this._splitSourceCard.Padding = new Padding(12, 8, 12, 8);
            this._splitSourceCard.Controls.Add(this._splitSourcePanel);

            this._splitSourcePanel.Dock = DockStyle.Fill;
            this._splitSourcePanel.ColumnCount = 5;
            this._splitSourcePanel.RowCount = 1;
            this._splitSourcePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 62F));
            this._splitSourcePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            this._splitSourcePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104F));
            this._splitSourcePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 114F));
            this._splitSourcePanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            this._splitSourcePanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            this._splitSourcePanel.Controls.Add(this._lblPdf, 0, 0);
            this._splitSourcePanel.Controls.Add(this._txtPdfPath, 1, 0);
            this._splitSourcePanel.Controls.Add(this._btnBrowsePdf, 2, 0);
            this._splitSourcePanel.Controls.Add(this._lblSourcePageCount, 3, 0);
            this._splitSourcePanel.Controls.Add(this._lblAutoMatched, 4, 0);

            this._lblPdf.Name = "_lblPdf";
            this._lblPdf.Text = "源 PDF";
            this._lblPdf.Font = new Font("微软雅黑", 9F, FontStyle.Bold);
            this._lblPdf.ForeColor = Color.FromArgb(30, 41, 59);
            this._lblPdf.Dock = DockStyle.Fill;
            this._lblPdf.TextAlign = ContentAlignment.MiddleLeft;

            this._txtPdfPath.Name = "_txtPdfPath";
            this._txtPdfPath.Dock = DockStyle.Fill;
            this._txtPdfPath.Radius = 6;
            this._txtPdfPath.PlaceholderText = "将 PitStop 处理完的大 PDF 拖到这里（之前合并的文件会自动载入原文件名清单）...";
            this._txtPdfPath.ReadOnly = true;
            this._txtPdfPath.Margin = new Padding(0, 1, 8, 1);

            StyleSoftPrimaryButton(this._btnBrowsePdf, "选择 PDF", "FolderOpenOutlined", 96, 30);
            this._btnBrowsePdf.Dock = DockStyle.Fill;
            this._btnBrowsePdf.Margin = new Padding(0, 1, 10, 1);
            this._btnBrowsePdf.Click += new EventHandler(this.BtnBrowsePdf_Click);

            this._lblSourcePageCount.Name = "_lblSourcePageCount";
            this._lblSourcePageCount.Text = "共 0 页";
            this._lblSourcePageCount.ForeColor = mutedText;
            this._lblSourcePageCount.Dock = DockStyle.Fill;
            this._lblSourcePageCount.TextAlign = ContentAlignment.MiddleLeft;

            this._lblAutoMatched.Name = "_lblAutoMatched";
            this._lblAutoMatched.Text = "✓ 已自动载入合并清单";
            this._lblAutoMatched.ForeColor = Color.FromArgb(4, 120, 87);
            this._lblAutoMatched.Font = new Font("微软雅黑", 9F, FontStyle.Bold);
            this._lblAutoMatched.AutoSize = true;
            this._lblAutoMatched.Dock = DockStyle.Fill;
            this._lblAutoMatched.TextAlign = ContentAlignment.MiddleLeft;
            this._lblAutoMatched.Visible = false;

            // 3.2 批量改名规则卡片（标签给足宽度杜绝叠字截断）
            this._splitRenameCard.Dock = DockStyle.Top;
            this._splitRenameCard.Height = 50;
            this._splitRenameCard.BackColor = Color.FromArgb(250, 252, 255);
            this._splitRenameCard.BorderColor = Color.FromArgb(219, 234, 254);
            this._splitRenameCard.CornerRadius = 8;
            this._splitRenameCard.Padding = new Padding(12, 9, 12, 9);
            this._splitRenameCard.Controls.Add(this._splitSequenceBar);
            this._splitRenameCard.Controls.Add(this._splitRenamePanel);

            this._splitRenamePanel.Dock = DockStyle.Top;
            this._splitRenamePanel.Height = 32;
            this._splitRenamePanel.WrapContents = false;
            this._splitRenamePanel.BackColor = Color.Transparent;
            this._splitRenamePanel.Controls.Add(this._lblRenameTitle);
            this._splitRenamePanel.Controls.Add(this._lblPrefix);
            this._splitRenamePanel.Controls.Add(this._txtPrefix);
            this._splitRenamePanel.Controls.Add(this._lblSuffix);
            this._splitRenamePanel.Controls.Add(this._txtSuffix);
            this._splitRenamePanel.Controls.Add(this._lblFind);
            this._splitRenamePanel.Controls.Add(this._txtFindText);
            this._splitRenamePanel.Controls.Add(this._lblReplaceArrow);
            this._splitRenamePanel.Controls.Add(this._txtReplaceText);
            this._splitRenamePanel.Controls.Add(this._btnPresetOrig);
            this._splitRenamePanel.Controls.Add(this._btnPresetPrefix);
            this._splitRenamePanel.Controls.Add(this._btnPresetSuffix);
            this._splitRenamePanel.Controls.Add(this._btnPresetImpose);
            this._splitRenamePanel.Controls.Add(this._btnToggleSequence);

            this._lblRenameTitle.Text = "改名规则";
            this._lblRenameTitle.Size = new Size(64, 30);
            this._lblRenameTitle.ForeColor = Color.FromArgb(30, 58, 138);
            this._lblRenameTitle.TextAlign = ContentAlignment.MiddleLeft;
            this._lblRenameTitle.Font = new Font("微软雅黑", 9F, FontStyle.Bold);
            this._lblRenameTitle.Margin = new Padding(0, 0, 4, 0);

            this._lblPrefix.Text = "前缀";
            this._lblPrefix.Size = new Size(46, 30);
            this._lblPrefix.TextMultiLine = false;
            this._lblPrefix.ForeColor = Color.FromArgb(71, 85, 105);
            this._lblPrefix.TextAlign = ContentAlignment.MiddleRight;
            this._lblPrefix.Margin = new Padding(0);

            this._txtPrefix.Name = "_txtPrefix";
            this._txtPrefix.Size = new Size(82, 30);
            this._txtPrefix.Radius = 6;
            this._txtPrefix.PlaceholderText = "留空=原名";
            this._txtPrefix.Margin = new Padding(4, 0, 6, 0);
            this._txtPrefix.TextChanged += new EventHandler(this.RenameRuleInput_TextChanged);

            this._lblSuffix.Text = "后缀";
            this._lblSuffix.Size = new Size(46, 30);
            this._lblSuffix.TextMultiLine = false;
            this._lblSuffix.ForeColor = Color.FromArgb(71, 85, 105);
            this._lblSuffix.TextAlign = ContentAlignment.MiddleRight;
            this._lblSuffix.Margin = new Padding(0);

            this._txtSuffix.Name = "_txtSuffix";
            this._txtSuffix.Size = new Size(82, 30);
            this._txtSuffix.Radius = 6;
            this._txtSuffix.PlaceholderText = "如 _OK";
            this._txtSuffix.Margin = new Padding(4, 0, 8, 0);
            this._txtSuffix.TextChanged += new EventHandler(this.RenameRuleInput_TextChanged);

            this._lblFind.Text = "替换";
            this._lblFind.Size = new Size(46, 30);
            this._lblFind.TextMultiLine = false;
            this._lblFind.ForeColor = Color.FromArgb(71, 85, 105);
            this._lblFind.TextAlign = ContentAlignment.MiddleRight;
            this._lblFind.Margin = new Padding(0);

            this._txtFindText.Name = "_txtFindText";
            this._txtFindText.Size = new Size(80, 30);
            this._txtFindText.Radius = 6;
            this._txtFindText.PlaceholderText = "原文字";
            this._txtFindText.Margin = new Padding(4, 0, 2, 0);
            this._txtFindText.TextChanged += new EventHandler(this.RenameRuleInput_TextChanged);

            this._lblReplaceArrow.Text = "→";
            this._lblReplaceArrow.Size = new Size(22, 30);
            this._lblReplaceArrow.ForeColor = mutedText;
            this._lblReplaceArrow.TextAlign = ContentAlignment.MiddleCenter;
            this._lblReplaceArrow.Margin = new Padding(0);

            this._txtReplaceText.Name = "_txtReplaceText";
            this._txtReplaceText.Size = new Size(84, 30);
            this._txtReplaceText.Radius = 6;
            this._txtReplaceText.PlaceholderText = "留空即删";
            this._txtReplaceText.Margin = new Padding(2, 0, 12, 0);
            this._txtReplaceText.TextChanged += new EventHandler(this.RenameRuleInput_TextChanged);

            this._btnPresetOrig.Name = "_btnPresetOrig";
            StyleChipButton(this._btnPresetOrig, "保留原名", 74);
            this._btnPresetOrig.Click += new EventHandler(this.BtnPresetOrig_Click);

            StyleChipButton(this._btnPresetPrefix, "已处理_", 66);
            this._btnPresetPrefix.Click += new EventHandler(this.BtnPresetPrefix_Click);

            StyleChipButton(this._btnPresetSuffix, "_OK", 50);
            this._btnPresetSuffix.Click += new EventHandler(this.BtnPresetSuffix_Click);

            StyleChipButton(this._btnPresetImpose, "_待拼版", 66);
            this._btnPresetImpose.Click += new EventHandler(this.BtnPresetImpose_Click);

            this._btnToggleSequence.Name = "_btnToggleSequence";
            StyleChipButton(this._btnToggleSequence, "# 加序号", 88);
            this._btnToggleSequence.Margin = new Padding(2, 1, 0, 0);
            this._btnToggleSequence.Click += new EventHandler(this.BtnToggleSequence_Click);

            // 3.2.1 加序号折叠设置条
            this._splitSequenceBar.Name = "_splitSequenceBar";
            this._splitSequenceBar.Dock = DockStyle.Bottom;
            this._splitSequenceBar.Height = 36;
            this._splitSequenceBar.BackColor = Color.FromArgb(239, 246, 255);
            this._splitSequenceBar.BorderColor = Color.FromArgb(147, 197, 253);
            this._splitSequenceBar.CornerRadius = 6;
            this._splitSequenceBar.DashedBorder = true;
            this._splitSequenceBar.Padding = new Padding(8, 3, 8, 3);
            this._splitSequenceBar.Visible = false;
            this._splitSequenceBar.Controls.Add(this._lblSeqExample);
            this._splitSequenceBar.Controls.Add(this._splitSequenceFlow);

            this._splitSequenceFlow.Name = "_splitSequenceFlow";
            this._splitSequenceFlow.Dock = DockStyle.Left;
            this._splitSequenceFlow.Width = 780;
            this._splitSequenceFlow.WrapContents = false;
            this._splitSequenceFlow.BackColor = Color.Transparent;
            this._splitSequenceFlow.Controls.Add(this._lblSeqTitle);
            this._splitSequenceFlow.Controls.Add(this._lblSeqPos);
            this._splitSequenceFlow.Controls.Add(this._btnSeqPosBefore);
            this._splitSequenceFlow.Controls.Add(this._btnSeqPosAfter);
            this._splitSequenceFlow.Controls.Add(this._lblSeqStart);
            this._splitSequenceFlow.Controls.Add(this._txtSeqStart);
            this._splitSequenceFlow.Controls.Add(this._lblSeqPad);
            this._splitSequenceFlow.Controls.Add(this._btnSeqPad1);
            this._splitSequenceFlow.Controls.Add(this._btnSeqPad2);
            this._splitSequenceFlow.Controls.Add(this._btnSeqPad3);
            this._splitSequenceFlow.Controls.Add(this._lblSeqSep);
            this._splitSequenceFlow.Controls.Add(this._btnSeqSepUnder);
            this._splitSequenceFlow.Controls.Add(this._btnSeqSepDash);
            this._splitSequenceFlow.Controls.Add(this._btnSeqSepSpace);
            this._splitSequenceFlow.Controls.Add(this._btnSeqSepNone);

            this._lblSeqTitle.Name = "_lblSeqTitle";
            this._lblSeqTitle.Text = "序号设置";
            this._lblSeqTitle.Size = new Size(56, 28);
            this._lblSeqTitle.ForeColor = Color.FromArgb(30, 58, 138);
            this._lblSeqTitle.Font = new Font("微软雅黑", 8.5F, FontStyle.Bold);
            this._lblSeqTitle.TextAlign = ContentAlignment.MiddleLeft;
            this._lblSeqTitle.Margin = new Padding(0, 1, 4, 0);

            this._lblSeqPos.Name = "_lblSeqPos";
            this._lblSeqPos.Text = "位置";
            this._lblSeqPos.Size = new Size(30, 28);
            this._lblSeqPos.ForeColor = Color.FromArgb(71, 85, 105);
            this._lblSeqPos.Font = new Font("微软雅黑", 8.25F);
            this._lblSeqPos.TextAlign = ContentAlignment.MiddleLeft;
            this._lblSeqPos.Margin = new Padding(0, 1, 3, 0);

            this._btnSeqPosBefore.Name = "_btnSeqPosBefore";
            StyleSmallOptionChip(this._btnSeqPosBefore, "原名前(前缀后)", 104);
            this._btnSeqPosBefore.Click += new EventHandler(this.BtnSeqPosBefore_Click);

            this._btnSeqPosAfter.Name = "_btnSeqPosAfter";
            StyleSmallOptionChip(this._btnSeqPosAfter, "原名后(后缀前)", 104);
            this._btnSeqPosAfter.Margin = new Padding(0, 2, 8, 0);
            this._btnSeqPosAfter.Click += new EventHandler(this.BtnSeqPosAfter_Click);

            this._lblSeqStart.Name = "_lblSeqStart";
            this._lblSeqStart.Text = "起始";
            this._lblSeqStart.Size = new Size(30, 28);
            this._lblSeqStart.ForeColor = Color.FromArgb(71, 85, 105);
            this._lblSeqStart.Font = new Font("微软雅黑", 8.25F);
            this._lblSeqStart.TextAlign = ContentAlignment.MiddleLeft;
            this._lblSeqStart.Margin = new Padding(0, 1, 3, 0);

            this._txtSeqStart.Name = "_txtSeqStart";
            this._txtSeqStart.Size = new Size(44, 26);
            this._txtSeqStart.Radius = 6;
            this._txtSeqStart.Text = "1";
            this._txtSeqStart.TextAlign = HorizontalAlignment.Center;
            this._txtSeqStart.Font = new Font("微软雅黑", 8.5F);
            this._txtSeqStart.Margin = new Padding(0, 2, 8, 0);
            this._txtSeqStart.TextChanged += new EventHandler(this.TxtSeqStart_TextChanged);

            this._lblSeqPad.Name = "_lblSeqPad";
            this._lblSeqPad.Text = "位数";
            this._lblSeqPad.Size = new Size(30, 28);
            this._lblSeqPad.ForeColor = Color.FromArgb(71, 85, 105);
            this._lblSeqPad.Font = new Font("微软雅黑", 8.25F);
            this._lblSeqPad.TextAlign = ContentAlignment.MiddleLeft;
            this._lblSeqPad.Margin = new Padding(0, 1, 3, 0);

            this._btnSeqPad1.Name = "_btnSeqPad1";
            StyleSmallOptionChip(this._btnSeqPad1, "1, 2", 38);
            this._btnSeqPad1.Click += new EventHandler(this.BtnSeqPad1_Click);

            this._btnSeqPad2.Name = "_btnSeqPad2";
            StyleSmallOptionChip(this._btnSeqPad2, "01, 02", 48);
            this._btnSeqPad2.Click += new EventHandler(this.BtnSeqPad2_Click);

            this._btnSeqPad3.Name = "_btnSeqPad3";
            StyleSmallOptionChip(this._btnSeqPad3, "001, 002", 60);
            this._btnSeqPad3.Margin = new Padding(0, 2, 8, 0);
            this._btnSeqPad3.Click += new EventHandler(this.BtnSeqPad3_Click);

            this._lblSeqSep.Name = "_lblSeqSep";
            this._lblSeqSep.Text = "分隔符";
            this._lblSeqSep.Size = new Size(42, 28);
            this._lblSeqSep.ForeColor = Color.FromArgb(71, 85, 105);
            this._lblSeqSep.Font = new Font("微软雅黑", 8.25F);
            this._lblSeqSep.TextAlign = ContentAlignment.MiddleLeft;
            this._lblSeqSep.Margin = new Padding(0, 1, 3, 0);

            this._btnSeqSepUnder.Name = "_btnSeqSepUnder";
            StyleSmallOptionChip(this._btnSeqSepUnder, "_", 28);
            this._btnSeqSepUnder.Click += new EventHandler(this.BtnSeqSepUnder_Click);

            this._btnSeqSepDash.Name = "_btnSeqSepDash";
            StyleSmallOptionChip(this._btnSeqSepDash, "-", 28);
            this._btnSeqSepDash.Click += new EventHandler(this.BtnSeqSepDash_Click);

            this._btnSeqSepSpace.Name = "_btnSeqSepSpace";
            StyleSmallOptionChip(this._btnSeqSepSpace, "空格", 38);
            this._btnSeqSepSpace.Click += new EventHandler(this.BtnSeqSepSpace_Click);

            this._btnSeqSepNone.Name = "_btnSeqSepNone";
            StyleSmallOptionChip(this._btnSeqSepNone, "无", 28);
            this._btnSeqSepNone.Margin = new Padding(0, 2, 6, 0);
            this._btnSeqSepNone.Click += new EventHandler(this.BtnSeqSepNone_Click);

            this._lblSeqExample.Name = "_lblSeqExample";
            this._lblSeqExample.Dock = DockStyle.Fill;
            this._lblSeqExample.TextMultiLine = false;
            this._lblSeqExample.AutoEllipsis = true;
            this._lblSeqExample.ForeColor = Color.FromArgb(29, 78, 216);
            this._lblSeqExample.Font = new Font("微软雅黑", 8.25F);
            this._lblSeqExample.TextAlign = ContentAlignment.MiddleRight;
            this._lblSeqExample.Text = "示例：01_原文件名.pdf";

            // 3.3 拆分清单表格卡片
            this._splitGridCard.Dock = DockStyle.Fill;
            this._splitGridCard.BackColor = Color.White;
            this._splitGridCard.BorderColor = Color.FromArgb(226, 232, 240);
            this._splitGridCard.CornerRadius = 8;
            this._splitGridCard.Padding = new Padding(1);
            this._splitGridCard.Controls.Add(this._dgvPreview);
            this._splitGridCard.Controls.Add(this._splitToolbarDivider);
            this._splitGridCard.Controls.Add(this._toolbarRow);

            this._toolbarRow.Dock = DockStyle.Top;
            this._toolbarRow.Height = 46;
            this._toolbarRow.WrapContents = false;
            this._toolbarRow.BackColor = Color.White;
            this._toolbarRow.Padding = new Padding(12, 7, 12, 7);
            this._toolbarRow.Controls.Add(this._btnPaste);
            this._toolbarRow.Controls.Add(this._btnBrowseExcel);
            this._toolbarRow.Controls.Add(this._btnAddRow);
            this._toolbarRow.Controls.Add(this._btnDeleteRow);
            this._toolbarRow.Controls.Add(this._btnClearTable);
            this._toolbarRow.Controls.Add(this._lblTableHint);

            this._splitToolbarDivider.Dock = DockStyle.Top;
            this._splitToolbarDivider.Height = 1;
            this._splitToolbarDivider.BackColor = dividerColor;

            StyleSecondaryButton(this._btnPaste, "粘贴清单 (Ctrl+V)", "SnippetsOutlined", 136, 30);
            this._btnPaste.Margin = new Padding(0, 0, 6, 0);
            this._btnPaste.Click += new EventHandler(this.BtnPaste_Click);

            StyleSecondaryButton(this._btnBrowseExcel, "导入 Excel", "FileExcelOutlined", 100, 30);
            this._btnBrowseExcel.Margin = new Padding(0, 0, 6, 0);
            this._btnBrowseExcel.Click += new EventHandler(this.BtnBrowseExcel_Click);

            StyleSecondaryButton(this._btnAddRow, "添加行", "PlusOutlined", 80, 30);
            this._btnAddRow.Margin = new Padding(0, 0, 6, 0);
            this._btnAddRow.Click += new EventHandler(this.BtnAddRow_Click);

            StyleSecondaryButton(this._btnDeleteRow, "删除选中行", "DeleteOutlined", 102, 30);
            this._btnDeleteRow.Margin = new Padding(0, 0, 6, 0);
            this._btnDeleteRow.Click += new EventHandler(this.BtnDeleteRow_Click);

            StyleSecondaryButton(this._btnClearTable, "清空", null, 58, 30);
            this._btnClearTable.Margin = new Padding(0, 0, 12, 0);
            this._btnClearTable.Click += new EventHandler(this.BtnClearTable_Click);

            this._lblTableHint.Name = "_lblTableHint";
            this._lblTableHint.ForeColor = mutedText;
            this._lblTableHint.Font = new Font("微软雅黑", 8.75F);
            this._lblTableHint.Size = new Size(260, 30);
            this._lblTableHint.TextAlign = ContentAlignment.MiddleLeft;
            this._lblTableHint.Text = "双击「拆出文件名」或「页数」可单改";

            ConfigureGridStyle(this._dgvPreview);
            this._dgvPreview.Name = "_dgvPreview";
            this._dgvPreview.ReadOnly = false;
            this._dgvPreview.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
            this._dgvPreview.Dock = DockStyle.Fill;
            this._dgvPreview.Columns.AddRange(new DataGridViewColumn[]
            {
                this.ColumnIndex,
                this.ColumnOriginalName,
                this.ColumnFileName,
                this.ColumnPageCount,
                this.ColumnStartPage,
                this.ColumnEndPage
            });

            this.ColumnIndex.Name = "ColumnIndex";
            this.ColumnIndex.HeaderText = "序号";
            this.ColumnIndex.ReadOnly = true;
            this.ColumnIndex.Width = 54;
            this.ColumnIndex.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            this.ColumnIndex.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;

            this.ColumnOriginalName.Name = "ColumnOriginalName";
            this.ColumnOriginalName.HeaderText = "原文件名";
            this.ColumnOriginalName.ReadOnly = true;
            this.ColumnOriginalName.Width = 250;
            this.ColumnOriginalName.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            this.ColumnOriginalName.DefaultCellStyle.Padding = new Padding(12, 0, 8, 0);
            this.ColumnOriginalName.DefaultCellStyle.ForeColor = Color.FromArgb(100, 116, 139);
            this.ColumnOriginalName.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleLeft;
            this.ColumnOriginalName.HeaderCell.Style.Padding = new Padding(12, 0, 0, 0);

            this.ColumnFileName.Name = "ColumnFileName";
            this.ColumnFileName.HeaderText = "拆出文件名（实时预览 · 双击单改）";
            this.ColumnFileName.ReadOnly = false;
            this.ColumnFileName.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            this.ColumnFileName.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            this.ColumnFileName.DefaultCellStyle.Padding = new Padding(12, 0, 8, 0);
            this.ColumnFileName.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleLeft;
            this.ColumnFileName.HeaderCell.Style.Padding = new Padding(12, 0, 0, 0);

            this.ColumnPageCount.Name = "ColumnPageCount";
            this.ColumnPageCount.HeaderText = "页数";
            this.ColumnPageCount.ReadOnly = false;
            this.ColumnPageCount.Width = 76;
            this.ColumnPageCount.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            this.ColumnPageCount.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;

            this.ColumnStartPage.Name = "ColumnStartPage";
            this.ColumnStartPage.HeaderText = "起始页";
            this.ColumnStartPage.ReadOnly = true;
            this.ColumnStartPage.Width = 76;
            this.ColumnStartPage.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            this.ColumnStartPage.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;

            this.ColumnEndPage.Name = "ColumnEndPage";
            this.ColumnEndPage.HeaderText = "结束页";
            this.ColumnEndPage.ReadOnly = true;
            this.ColumnEndPage.Width = 76;
            this.ColumnEndPage.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            this.ColumnEndPage.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;

            // 3.4 拆分底部操作卡片
            this._splitBottomCard.Dock = DockStyle.Bottom;
            this._splitBottomCard.Height = 56;
            this._splitBottomCard.BackColor = Color.White;
            this._splitBottomCard.BorderColor = Color.FromArgb(226, 232, 240);
            this._splitBottomCard.CornerRadius = 8;
            this._splitBottomCard.Padding = new Padding(12, 9, 12, 9);
            this._splitBottomCard.Controls.Add(this._bottomPanel);

            this._bottomPanel.Dock = DockStyle.Fill;
            this._bottomPanel.ColumnCount = 6;
            this._bottomPanel.RowCount = 1;
            this._bottomPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 52F));
            this._bottomPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 212F));
            this._bottomPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126F));
            this._bottomPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 74F));
            this._bottomPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150F));
            this._bottomPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            this._bottomPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            this._bottomPanel.Controls.Add(this._lblSplitOutMode, 0, 0);
            this._bottomPanel.Controls.Add(this._cmbSplitOutputMode, 1, 0);
            this._bottomPanel.Controls.Add(this._btnExecuteSplit, 2, 0);
            this._bottomPanel.Controls.Add(this._btnCancel, 3, 0);
            this._bottomPanel.Controls.Add(this._progressBar, 4, 0);
            this._bottomPanel.Controls.Add(this._lblStatus, 5, 0);

            this._lblSplitOutMode.Text = "输出";
            this._lblSplitOutMode.ForeColor = Color.FromArgb(51, 65, 85);
            this._lblSplitOutMode.Dock = DockStyle.Fill;
            this._lblSplitOutMode.TextAlign = ContentAlignment.MiddleLeft;

            this._cmbSplitOutputMode.Name = "_cmbSplitOutputMode";
            this._cmbSplitOutputMode.Dock = DockStyle.Fill;
            this._cmbSplitOutputMode.Radius = 6;
            this._cmbSplitOutputMode.Margin = new Padding(0, 1, 10, 1);

            this._btnExecuteSplit.Name = "_btnExecuteSplit";
            this._btnExecuteSplit.Text = "开始拆分";
            this._btnExecuteSplit.IconSvg = "CheckOutlined";
            this._btnExecuteSplit.Type = AntdUI.TTypeMini.Success;
            this._btnExecuteSplit.Radius = 6;
            this._btnExecuteSplit.Font = new Font("微软雅黑", 9.25F, FontStyle.Bold);
            this._btnExecuteSplit.Dock = DockStyle.Fill;
            this._btnExecuteSplit.Margin = new Padding(0, 1, 6, 1);
            this._btnExecuteSplit.Click += new EventHandler(this.BtnExecuteSplit_Click);

            StyleSecondaryButton(this._btnCancel, "取消", null, 68, 30);
            this._btnCancel.Enabled = false;
            this._btnCancel.Dock = DockStyle.Fill;
            this._btnCancel.Margin = new Padding(0, 1, 10, 1);
            this._btnCancel.Click += new EventHandler(this.BtnCancel_Click);

            this._progressBar.Name = "_progressBar";
            this._progressBar.Dock = DockStyle.Fill;
            this._progressBar.Margin = new Padding(0, 8, 10, 8);

            this._lblStatus.Name = "_lblStatus";
            this._lblStatus.ForeColor = mutedText;
            this._lblStatus.Dock = DockStyle.Fill;
            this._lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            this._lblStatus.Text = "就绪 - 拖入大 PDF 或按 Ctrl+V 粘贴拆分清单";

            // =================================================================
            // 4. 面板根装配
            // =================================================================
            this.BackColor = canvasBg;
            this.Font = new Font("微软雅黑", 9F);
            this.Controls.Add(this._mergePagePanel);
            this.Controls.Add(this._splitPagePanel);
            this.Controls.Add(this._headerDivider);
            this.Controls.Add(this._modeHeaderPanel);
            this.Name = "PdfSplitPanel";
            this.Size = new Size(1040, 620);

            this._modeHeaderPanel.ResumeLayout(false);
            this._modeSegmentWrap.ResumeLayout(false);
            this._modeButtonFlow.ResumeLayout(false);
            this._mergePagePanel.ResumeLayout(false);
            this._mergeResultBanner.ResumeLayout(false);
            this._mergeResultActionsFlow.ResumeLayout(false);
            this._mergeMainCard.ResumeLayout(false);
            this._mergeToolbarPanel.ResumeLayout(false);
            this._mergeToolbarFlow.ResumeLayout(false);
            this._mergeGridContainer.ResumeLayout(false);
            this._mergeEmptyCard.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this._dgvMerge)).EndInit();
            this._mergeOutputPanel.ResumeLayout(false);
            this._mergeBottomCard.ResumeLayout(false);
            this._mergeBottomPanel.ResumeLayout(false);
            this._splitPagePanel.ResumeLayout(false);
            this._splitTopContainer.ResumeLayout(false);
            this._splitSourceCard.ResumeLayout(false);
            this._splitSourcePanel.ResumeLayout(false);
            this._splitSourcePanel.PerformLayout();
            this._splitRenameCard.ResumeLayout(false);
            this._splitRenamePanel.ResumeLayout(false);
            this._splitSequenceBar.ResumeLayout(false);
            this._splitSequenceFlow.ResumeLayout(false);
            this._splitGridCard.ResumeLayout(false);
            this._toolbarRow.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this._dgvPreview)).EndInit();
            this._splitBottomCard.ResumeLayout(false);
            this._bottomPanel.ResumeLayout(false);
            this.ResumeLayout(false);
        }

        private static Panel CreateVerticalGap(int height, DockStyle dock)
        {
            return new Panel
            {
                Dock = dock,
                Height = height,
                BackColor = Color.Transparent
            };
        }

        private static void StyleSecondaryButton(AntdUI.Button btn, string text, string iconSvg, int width, int height)
        {
            btn.Text = text;
            if (!string.IsNullOrEmpty(iconSvg))
                btn.IconSvg = iconSvg;
            btn.Type = AntdUI.TTypeMini.Default;
            btn.BorderWidth = 1f;
            btn.DefaultBorderColor = Color.FromArgb(209, 217, 228);
            btn.Radius = 6;
            btn.Size = new Size(width, height);
            btn.Font = new Font("微软雅黑", 8.75F);
        }

        private static void StyleSoftPrimaryButton(AntdUI.Button btn, string text, string iconSvg, int width, int height)
        {
            btn.Text = text;
            if (!string.IsNullOrEmpty(iconSvg))
                btn.IconSvg = iconSvg;
            btn.Tag = "custom_style";
            btn.Type = AntdUI.TTypeMini.Default;
            btn.BorderWidth = 1f;
            btn.DefaultBack = Color.FromArgb(238, 245, 255);
            btn.DefaultBorderColor = Color.FromArgb(147, 197, 253);
            btn.ForeColor = Color.FromArgb(22, 119, 255);
            btn.Radius = 6;
            btn.Size = new Size(width, height);
            btn.Font = new Font("微软雅黑", 8.75F, FontStyle.Bold);
        }

        private static void StyleChipButton(AntdUI.Button btn, string text, int width)
        {
            btn.Text = text;
            btn.Tag = "custom_style";
            btn.Type = AntdUI.TTypeMini.Default;
            btn.BorderWidth = 1f;
            btn.DefaultBack = Color.White;
            btn.DefaultBorderColor = Color.FromArgb(203, 213, 225);
            btn.Radius = 14;
            btn.Size = new Size(width, 28);
            btn.Margin = new Padding(0, 1, 5, 0);
            btn.Font = new Font("微软雅黑", 8.5F);
        }

        private static void StyleSmallOptionChip(AntdUI.Button btn, string text, int width)
        {
            btn.Text = text;
            btn.Tag = "custom_style";
            btn.Type = AntdUI.TTypeMini.Default;
            btn.BorderWidth = 1f;
            btn.DefaultBack = Color.White;
            btn.DefaultBorderColor = Color.FromArgb(203, 213, 225);
            btn.ForeColor = Color.FromArgb(51, 65, 85);
            btn.Radius = 6;
            btn.Size = new Size(width, 26);
            btn.Margin = new Padding(0, 2, 3, 0);
            btn.Font = new Font("微软雅黑", 8.25F);
        }

        private void ConfigureGridStyle(Krypton.Toolkit.KryptonDataGridView grid)
        {
            grid.AllowUserToAddRows = false;
            grid.AllowUserToOrderColumns = false;
            grid.AllowUserToResizeRows = false;
            grid.BorderStyle = BorderStyle.None;
            grid.ColumnHeadersHeight = 36;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.Font = new Font("微软雅黑", 9F);
            grid.RowHeadersVisible = false;
            grid.RowTemplate.Height = 36;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.StateCommon.Background.Color1 = Color.White;
            grid.StateCommon.BackStyle = Krypton.Toolkit.PaletteBackStyle.GridBackgroundList;
            grid.StateCommon.DataCell.Border.Color1 = Color.FromArgb(241, 245, 249);
            grid.StateCommon.DataCell.Border.DrawBorders = Krypton.Toolkit.PaletteDrawBorders.Bottom;
            grid.StateCommon.DataCell.Content.TextH = Krypton.Toolkit.PaletteRelativeAlign.Inherit;
            grid.StateCommon.DataCell.Content.TextV = Krypton.Toolkit.PaletteRelativeAlign.Center;
            grid.StateCommon.HeaderColumn.Back.Color1 = Color.FromArgb(248, 250, 252);
            grid.StateCommon.HeaderColumn.Back.Color2 = Color.FromArgb(248, 250, 252);
            grid.StateCommon.HeaderColumn.Border.Color1 = Color.FromArgb(229, 233, 240);
            grid.StateCommon.HeaderColumn.Border.DrawBorders = Krypton.Toolkit.PaletteDrawBorders.Bottom;
            grid.StateCommon.HeaderColumn.Content.Color1 = Color.FromArgb(71, 85, 105);
            grid.StateCommon.HeaderColumn.Content.MultiLine = Krypton.Toolkit.InheritBool.False;
            grid.StateCommon.HeaderColumn.Content.TextH = Krypton.Toolkit.PaletteRelativeAlign.Inherit;
            grid.StateCommon.HeaderRow.Back.Color1 = Color.FromArgb(248, 250, 252);
            grid.StateCommon.HeaderRow.Back.Color2 = Color.FromArgb(248, 250, 252);
            grid.StateCommon.HeaderRow.Border.Color1 = Color.FromArgb(229, 233, 240);
            grid.StateCommon.HeaderRow.Border.DrawBorders = Krypton.Toolkit.PaletteDrawBorders.Bottom;
            grid.StateSelected.DataCell.Back.Color1 = Color.FromArgb(238, 246, 255);
            grid.StateSelected.DataCell.Back.Color2 = Color.FromArgb(238, 246, 255);
            grid.StateSelected.DataCell.Content.Color1 = Color.FromArgb(15, 23, 42);
        }

        #endregion

        // 顶部切换
        private Panel _modeHeaderPanel;
        private Panel _headerDivider;
        private CleanCardPanel _modeSegmentWrap;
        private FlowLayoutPanel _modeButtonFlow;
        private AntdUI.Button _btnModeMerge;
        private AntdUI.Button _btnModeSplit;
        private AntdUI.Label _lblTopHint;

        // 合并视图
        private Panel _mergePagePanel;
        private CleanCardPanel _mergeResultBanner;
        private AntdUI.Label _lblMergeResultInfo;
        private FlowLayoutPanel _mergeResultActionsFlow;
        private AntdUI.Button _btnOpenMergedFile;
        private AntdUI.Button _btnOpenMergedFolder;
        private AntdUI.Button _btnGoToSplitAfterMerge;

        private CleanCardPanel _mergeMainCard;
        private Panel _mergeToolbarPanel;
        private Panel _mergeToolbarDivider;
        private FlowLayoutPanel _mergeToolbarFlow;
        private AntdUI.Button _btnAddMergePdfs;
        private AntdUI.Button _btnDetectFinishedSize;
        private AntdUI.Button _btnSortByFinishedSize;
        private AntdUI.Button _btnSortByName;
        private AntdUI.Button _btnMoveUpMerge;
        private AntdUI.Button _btnMoveDownMerge;
        private AntdUI.Button _btnRemoveMerge;
        private AntdUI.Button _btnClearMerge;
        private AntdUI.Label _lblMergeStats;

        private Panel _mergeGridContainer;
        private Krypton.Toolkit.KryptonDataGridView _dgvMerge;
        private CleanCardPanel _mergeEmptyCard;
        private AntdUI.Label _lblMergeEmptyHint;
        private DataGridViewTextBoxColumn ColumnMergeIndex;
        private DataGridViewTextBoxColumn ColumnMergeFileName;
        private DataGridViewTextBoxColumn ColumnMergePageSize;
        private DataGridViewTextBoxColumn ColumnMergeFinishedSize;
        private DataGridViewTextBoxColumn ColumnMergePageCount;
        private DataGridViewTextBoxColumn ColumnMergeRange;

        private Panel _mergeOutputDivider;
        private Panel _mergeGroupPreviewPanel;
        private AntdUI.Label _lblMergeGroupPreview;
        private TableLayoutPanel _mergeOutputPanel;
        private CleanCardPanel _mergeModeSwitchWrap;
        private FlowLayoutPanel _mergeModeSwitchFlow;
        private AntdUI.Button _btnMergeModeSingle;
        private AntdUI.Button _btnMergeModeBySize;
        private AntdUI.Label _lblMergeFileNameTitle;
        private AntdUI.Input _txtMergeOutputName;
        private AntdUI.Label _lblMergeDirTitle;
        private AntdUI.Input _txtMergeOutputDir;
        private AntdUI.Button _btnChangeMergeDir;

        private CleanCardPanel _mergeBottomCard;
        private TableLayoutPanel _mergeBottomPanel;
        private AntdUI.Button _btnExecuteMerge;
        private AntdUI.Button _btnCancelMerge;
        private AntdUI.Progress _mergeProgressBar;
        private AntdUI.Label _lblMergeStatus;

        // 拆分视图
        private Panel _splitPagePanel;
        private Panel _splitTopContainer;
        private CleanCardPanel _splitSourceCard;
        private TableLayoutPanel _splitSourcePanel;
        private AntdUI.Label _lblPdf;
        private AntdUI.Input _txtPdfPath;
        private AntdUI.Button _btnBrowsePdf;
        private AntdUI.Label _lblSourcePageCount;
        private AntdUI.Label _lblAutoMatched;

        private CleanCardPanel _splitRenameCard;
        private FlowLayoutPanel _splitRenamePanel;
        private AntdUI.Label _lblRenameTitle;
        private AntdUI.Label _lblPrefix;
        private AntdUI.Input _txtPrefix;
        private AntdUI.Label _lblSuffix;
        private AntdUI.Input _txtSuffix;
        private AntdUI.Label _lblFind;
        private AntdUI.Input _txtFindText;
        private AntdUI.Label _lblReplaceArrow;
        private AntdUI.Input _txtReplaceText;
        private AntdUI.Button _btnPresetOrig;
        private AntdUI.Button _btnPresetPrefix;
        private AntdUI.Button _btnPresetSuffix;
        private AntdUI.Button _btnPresetImpose;
        private AntdUI.Button _btnToggleSequence;

        private CleanCardPanel _splitSequenceBar;
        private FlowLayoutPanel _splitSequenceFlow;
        private AntdUI.Label _lblSeqTitle;
        private AntdUI.Label _lblSeqPos;
        private AntdUI.Button _btnSeqPosBefore;
        private AntdUI.Button _btnSeqPosAfter;
        private AntdUI.Label _lblSeqStart;
        private AntdUI.Input _txtSeqStart;
        private AntdUI.Label _lblSeqPad;
        private AntdUI.Button _btnSeqPad1;
        private AntdUI.Button _btnSeqPad2;
        private AntdUI.Button _btnSeqPad3;
        private AntdUI.Label _lblSeqSep;
        private AntdUI.Button _btnSeqSepUnder;
        private AntdUI.Button _btnSeqSepDash;
        private AntdUI.Button _btnSeqSepSpace;
        private AntdUI.Button _btnSeqSepNone;
        private AntdUI.Label _lblSeqExample;

        private CleanCardPanel _splitGridCard;
        private FlowLayoutPanel _toolbarRow;
        private Panel _splitToolbarDivider;
        private AntdUI.Button _btnPaste;
        private AntdUI.Button _btnBrowseExcel;
        private AntdUI.Button _btnAddRow;
        private AntdUI.Button _btnDeleteRow;
        private AntdUI.Button _btnClearTable;
        private AntdUI.Label _lblTableHint;

        private Krypton.Toolkit.KryptonDataGridView _dgvPreview;
        private DataGridViewTextBoxColumn ColumnIndex;
        private DataGridViewTextBoxColumn ColumnOriginalName;
        private DataGridViewTextBoxColumn ColumnFileName;
        private DataGridViewTextBoxColumn ColumnPageCount;
        private DataGridViewTextBoxColumn ColumnStartPage;
        private DataGridViewTextBoxColumn ColumnEndPage;

        private CleanCardPanel _splitBottomCard;
        private TableLayoutPanel _bottomPanel;
        private AntdUI.Label _lblSplitOutMode;
        private AntdUI.Select _cmbSplitOutputMode;
        private AntdUI.Button _btnExecuteSplit;
        private AntdUI.Button _btnCancel;
        private AntdUI.Progress _progressBar;
        private AntdUI.Label _lblStatus;
    }
}
