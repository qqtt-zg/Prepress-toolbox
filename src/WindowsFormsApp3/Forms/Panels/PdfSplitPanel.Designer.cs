using System.Drawing;
using System.Windows.Forms;

namespace WindowsFormsApp3.Forms.Panels
{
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
            this._modeButtonFlow = new System.Windows.Forms.FlowLayoutPanel();
            this._btnModeMerge = new AntdUI.Button();
            this._btnModeSplit = new AntdUI.Button();
            this._lblTopHint = new AntdUI.Label();

            // 合并视图控件
            this._mergePagePanel = new System.Windows.Forms.Panel();
            this._mergeResultBanner = new System.Windows.Forms.Panel();
            this._lblMergeResultInfo = new AntdUI.Label();
            this._mergeResultActionsFlow = new System.Windows.Forms.FlowLayoutPanel();
            this._btnOpenMergedFile = new AntdUI.Button();
            this._btnOpenMergedFolder = new AntdUI.Button();
            this._btnGoToSplitAfterMerge = new AntdUI.Button();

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

            this._mergeGridContainer = new System.Windows.Forms.Panel();
            this._dgvMerge = new Krypton.Toolkit.KryptonDataGridView();
            this._lblMergeEmptyHint = new AntdUI.Label();
            this.ColumnMergeIndex = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.ColumnMergeFileName = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.ColumnMergePageSize = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.ColumnMergeFinishedSize = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.ColumnMergePageCount = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.ColumnMergeRange = new System.Windows.Forms.DataGridViewTextBoxColumn();

            this._mergeOutputPanel = new System.Windows.Forms.TableLayoutPanel();
            this._lblMergeFileNameTitle = new AntdUI.Label();
            this._txtMergeOutputName = new AntdUI.Input();
            this._lblMergeDirTitle = new AntdUI.Label();
            this._txtMergeOutputDir = new AntdUI.Input();
            this._btnChangeMergeDir = new AntdUI.Button();

            this._mergeBottomPanel = new System.Windows.Forms.TableLayoutPanel();
            this._btnExecuteMerge = new AntdUI.Button();
            this._btnCancelMerge = new AntdUI.Button();
            this._mergeProgressBar = new AntdUI.Progress();
            this._lblMergeStatus = new AntdUI.Label();

            // 拆分视图控件
            this._splitPagePanel = new System.Windows.Forms.Panel();
            this._splitTopContainer = new System.Windows.Forms.Panel();

            this._splitSourcePanel = new System.Windows.Forms.TableLayoutPanel();
            this._lblPdfIcon = new AntdUI.Label();
            this._lblPdf = new AntdUI.Label();
            this._txtPdfPath = new AntdUI.Input();
            this._btnBrowsePdf = new AntdUI.Button();
            this._lblSourcePageCount = new AntdUI.Label();
            this._lblAutoMatched = new AntdUI.Label();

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

            this._toolbarRow = new System.Windows.Forms.FlowLayoutPanel();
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

            this._bottomPanel = new System.Windows.Forms.TableLayoutPanel();
            this._lblSplitOutMode = new AntdUI.Label();
            this._cmbSplitOutputMode = new AntdUI.Select();
            this._btnExecuteSplit = new AntdUI.Button();
            this._btnCancel = new AntdUI.Button();
            this._progressBar = new AntdUI.Progress();
            this._lblStatus = new AntdUI.Label();

            this._modeHeaderPanel.SuspendLayout();
            this._modeButtonFlow.SuspendLayout();
            this._mergePagePanel.SuspendLayout();
            this._mergeResultBanner.SuspendLayout();
            this._mergeResultActionsFlow.SuspendLayout();
            this._mergeToolbarPanel.SuspendLayout();
            this._mergeToolbarFlow.SuspendLayout();
            this._mergeGridContainer.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this._dgvMerge)).BeginInit();
            this._mergeOutputPanel.SuspendLayout();
            this._mergeBottomPanel.SuspendLayout();
            this._splitPagePanel.SuspendLayout();
            this._splitTopContainer.SuspendLayout();
            this._splitSourcePanel.SuspendLayout();
            this._splitRenamePanel.SuspendLayout();
            this._toolbarRow.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this._dgvPreview)).BeginInit();
            this._bottomPanel.SuspendLayout();
            this.SuspendLayout();

            // =================================================================
            // 1. 顶部模式切换栏（1 合并 PDF / 2 拆分 PDF）
            // =================================================================
            this._modeHeaderPanel.Dock = System.Windows.Forms.DockStyle.Top;
            this._modeHeaderPanel.Height = 52;
            this._modeHeaderPanel.Padding = new System.Windows.Forms.Padding(16, 8, 16, 8);
            this._modeHeaderPanel.BackColor = System.Drawing.Color.White;
            this._modeHeaderPanel.Controls.Add(this._lblTopHint);
            this._modeHeaderPanel.Controls.Add(this._modeButtonFlow);

            this._modeButtonFlow.Dock = System.Windows.Forms.DockStyle.Left;
            this._modeButtonFlow.AutoSize = true;
            this._modeButtonFlow.WrapContents = false;
            this._modeButtonFlow.FlowDirection = System.Windows.Forms.FlowDirection.LeftToRight;
            this._modeButtonFlow.Controls.Add(this._btnModeMerge);
            this._modeButtonFlow.Controls.Add(this._btnModeSplit);

            this._btnModeMerge.Name = "_btnModeMerge";
            this._btnModeMerge.Text = "1. 合并 PDF";
            this._btnModeMerge.IconSvg = "MergeCellsOutlined";
            this._btnModeMerge.Size = new System.Drawing.Size(134, 34);
            this._btnModeMerge.Margin = new System.Windows.Forms.Padding(0, 0, 8, 0);
            this._btnModeMerge.Type = AntdUI.TTypeMini.Primary;
            this._btnModeMerge.Font = new System.Drawing.Font("微软雅黑", 9.5F, System.Drawing.FontStyle.Bold);
            this._btnModeMerge.Click += new System.EventHandler(this.BtnModeMerge_Click);

            this._btnModeSplit.Name = "_btnModeSplit";
            this._btnModeSplit.Text = "2. 拆分 PDF";
            this._btnModeSplit.IconSvg = "ScissorOutlined";
            this._btnModeSplit.Size = new System.Drawing.Size(134, 34);
            this._btnModeSplit.Margin = new System.Windows.Forms.Padding(0, 0, 0, 0);
            this._btnModeSplit.Type = AntdUI.TTypeMini.Default;
            this._btnModeSplit.Font = new System.Drawing.Font("微软雅黑", 9.5F, System.Drawing.FontStyle.Bold);
            this._btnModeSplit.Click += new System.EventHandler(this.BtnModeSplit_Click);

            this._lblTopHint.Name = "_lblTopHint";
            this._lblTopHint.Dock = System.Windows.Forms.DockStyle.Fill;
            this._lblTopHint.Text = "支持直接将 PDF 拖入窗口";
            this._lblTopHint.ForeColor = System.Drawing.Color.FromArgb(107, 114, 128);
            this._lblTopHint.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            this._lblTopHint.Font = new System.Drawing.Font("微软雅黑", 9F);

            // =================================================================
            // 2. 合并 PDF 视图
            // =================================================================
            this._mergePagePanel.Dock = System.Windows.Forms.DockStyle.Fill;
            this._mergePagePanel.Padding = new System.Windows.Forms.Padding(14, 10, 14, 10);
            this._mergePagePanel.Controls.Add(this._mergeGridContainer);
            this._mergePagePanel.Controls.Add(this._mergeOutputPanel);
            this._mergePagePanel.Controls.Add(this._mergeToolbarPanel);
            this._mergePagePanel.Controls.Add(this._mergeResultBanner);
            this._mergePagePanel.Controls.Add(this._mergeBottomPanel);

            // 合并完成结果横幅（默认隐藏）
            this._mergeResultBanner.Dock = System.Windows.Forms.DockStyle.Top;
            this._mergeResultBanner.Height = 46;
            this._mergeResultBanner.Visible = false;
            this._mergeResultBanner.BackColor = System.Drawing.Color.FromArgb(236, 253, 245);
            this._mergeResultBanner.Padding = new System.Windows.Forms.Padding(12, 6, 10, 6);
            this._mergeResultBanner.Controls.Add(this._lblMergeResultInfo);
            this._mergeResultBanner.Controls.Add(this._mergeResultActionsFlow);

            this._mergeResultActionsFlow.Dock = System.Windows.Forms.DockStyle.Right;
            this._mergeResultActionsFlow.AutoSize = true;
            this._mergeResultActionsFlow.WrapContents = false;
            this._mergeResultActionsFlow.BackColor = System.Drawing.Color.Transparent;
            this._mergeResultActionsFlow.Controls.Add(this._btnOpenMergedFile);
            this._mergeResultActionsFlow.Controls.Add(this._btnOpenMergedFolder);
            this._mergeResultActionsFlow.Controls.Add(this._btnGoToSplitAfterMerge);

            this._btnOpenMergedFile.Name = "_btnOpenMergedFile";
            this._btnOpenMergedFile.Text = "打开文件";
            this._btnOpenMergedFile.IconSvg = "ExportOutlined";
            this._btnOpenMergedFile.Size = new System.Drawing.Size(92, 30);
            this._btnOpenMergedFile.Margin = new System.Windows.Forms.Padding(0, 2, 6, 0);
            this._btnOpenMergedFile.Click += new System.EventHandler(this.BtnOpenMergedFile_Click);

            this._btnOpenMergedFolder.Name = "_btnOpenMergedFolder";
            this._btnOpenMergedFolder.Text = "所在文件夹";
            this._btnOpenMergedFolder.IconSvg = "FolderOpenOutlined";
            this._btnOpenMergedFolder.Size = new System.Drawing.Size(104, 30);
            this._btnOpenMergedFolder.Margin = new System.Windows.Forms.Padding(0, 2, 6, 0);
            this._btnOpenMergedFolder.Click += new System.EventHandler(this.BtnOpenMergedFolder_Click);

            this._btnGoToSplitAfterMerge.Name = "_btnGoToSplitAfterMerge";
            this._btnGoToSplitAfterMerge.Text = "去拆分 →";
            this._btnGoToSplitAfterMerge.Type = AntdUI.TTypeMini.Primary;
            this._btnGoToSplitAfterMerge.Size = new System.Drawing.Size(92, 30);
            this._btnGoToSplitAfterMerge.Margin = new System.Windows.Forms.Padding(0, 2, 0, 0);
            this._btnGoToSplitAfterMerge.Click += new System.EventHandler(this.BtnGoToSplitAfterMerge_Click);

            this._lblMergeResultInfo.Name = "_lblMergeResultInfo";
            this._lblMergeResultInfo.Dock = System.Windows.Forms.DockStyle.Fill;
            this._lblMergeResultInfo.ForeColor = System.Drawing.Color.FromArgb(4, 120, 87);
            this._lblMergeResultInfo.Font = new System.Drawing.Font("微软雅黑", 9F, System.Drawing.FontStyle.Bold);
            this._lblMergeResultInfo.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            this._lblMergeResultInfo.Text = "合并完成";

            // 合并工具栏
            this._mergeToolbarPanel.Dock = System.Windows.Forms.DockStyle.Top;
            this._mergeToolbarPanel.Height = 44;
            this._mergeToolbarPanel.Padding = new System.Windows.Forms.Padding(0, 6, 0, 6);
            this._mergeToolbarPanel.Controls.Add(this._lblMergeStats);
            this._mergeToolbarPanel.Controls.Add(this._mergeToolbarFlow);

            this._mergeToolbarFlow.Dock = System.Windows.Forms.DockStyle.Left;
            this._mergeToolbarFlow.AutoSize = true;
            this._mergeToolbarFlow.WrapContents = false;
            this._mergeToolbarFlow.Controls.Add(this._btnAddMergePdfs);
            this._mergeToolbarFlow.Controls.Add(this._btnDetectFinishedSize);
            this._mergeToolbarFlow.Controls.Add(this._btnSortByFinishedSize);
            this._mergeToolbarFlow.Controls.Add(this._btnSortByName);
            this._mergeToolbarFlow.Controls.Add(this._btnMoveUpMerge);
            this._mergeToolbarFlow.Controls.Add(this._btnMoveDownMerge);
            this._mergeToolbarFlow.Controls.Add(this._btnRemoveMerge);
            this._mergeToolbarFlow.Controls.Add(this._btnClearMerge);

            this._btnAddMergePdfs.Name = "_btnAddMergePdfs";
            this._btnAddMergePdfs.Text = "添加 PDF";
            this._btnAddMergePdfs.IconSvg = "PlusOutlined";
            this._btnAddMergePdfs.Type = AntdUI.TTypeMini.Primary;
            this._btnAddMergePdfs.Size = new System.Drawing.Size(104, 30);
            this._btnAddMergePdfs.Margin = new System.Windows.Forms.Padding(0, 0, 6, 0);
            this._btnAddMergePdfs.Click += new System.EventHandler(this.BtnAddMergePdfs_Click);

            this._btnDetectFinishedSize.Name = "_btnDetectFinishedSize";
            this._btnDetectFinishedSize.Text = "识别成品尺寸";
            this._btnDetectFinishedSize.IconSvg = "ScanOutlined";
            this._btnDetectFinishedSize.Size = new System.Drawing.Size(124, 30);
            this._btnDetectFinishedSize.Margin = new System.Windows.Forms.Padding(0, 0, 6, 0);
            this._btnDetectFinishedSize.Click += new System.EventHandler(this.BtnDetectFinishedSize_Click);

            // 按成品尺寸排序按钮：初始隐藏，点击「识别成品尺寸」后显示
            this._btnSortByFinishedSize.Name = "_btnSortByFinishedSize";
            this._btnSortByFinishedSize.Text = "按成品尺寸排序";
            this._btnSortByFinishedSize.IconSvg = "SortAscendingOutlined";
            this._btnSortByFinishedSize.Size = new System.Drawing.Size(134, 30);
            this._btnSortByFinishedSize.Margin = new System.Windows.Forms.Padding(0, 0, 6, 0);
            this._btnSortByFinishedSize.Visible = false;
            this._btnSortByFinishedSize.Click += new System.EventHandler(this.BtnSortByFinishedSize_Click);

            this._btnSortByName.Name = "_btnSortByName";
            this._btnSortByName.Text = "按名称";
            this._btnSortByName.IconSvg = "OrderedListOutlined";
            this._btnSortByName.Size = new System.Drawing.Size(82, 30);
            this._btnSortByName.Margin = new System.Windows.Forms.Padding(0, 0, 6, 0);
            this._btnSortByName.Click += new System.EventHandler(this.BtnSortByName_Click);

            this._btnMoveUpMerge.Name = "_btnMoveUpMerge";
            this._btnMoveUpMerge.Text = "上移";
            this._btnMoveUpMerge.Size = new System.Drawing.Size(56, 30);
            this._btnMoveUpMerge.Margin = new System.Windows.Forms.Padding(0, 0, 4, 0);
            this._btnMoveUpMerge.Click += new System.EventHandler(this.BtnMoveUpMerge_Click);

            this._btnMoveDownMerge.Name = "_btnMoveDownMerge";
            this._btnMoveDownMerge.Text = "下移";
            this._btnMoveDownMerge.Size = new System.Drawing.Size(56, 30);
            this._btnMoveDownMerge.Margin = new System.Windows.Forms.Padding(0, 0, 6, 0);
            this._btnMoveDownMerge.Click += new System.EventHandler(this.BtnMoveDownMerge_Click);

            this._btnRemoveMerge.Name = "_btnRemoveMerge";
            this._btnRemoveMerge.Text = "移除";
            this._btnRemoveMerge.IconSvg = "DeleteOutlined";
            this._btnRemoveMerge.Size = new System.Drawing.Size(74, 30);
            this._btnRemoveMerge.Margin = new System.Windows.Forms.Padding(0, 0, 4, 0);
            this._btnRemoveMerge.Click += new System.EventHandler(this.BtnRemoveMerge_Click);

            this._btnClearMerge.Name = "_btnClearMerge";
            this._btnClearMerge.Text = "清空";
            this._btnClearMerge.Size = new System.Drawing.Size(60, 30);
            this._btnClearMerge.Margin = new System.Windows.Forms.Padding(0, 0, 0, 0);
            this._btnClearMerge.Click += new System.EventHandler(this.BtnClearMerge_Click);

            this._lblMergeStats.Name = "_lblMergeStats";
            this._lblMergeStats.Dock = System.Windows.Forms.DockStyle.Fill;
            this._lblMergeStats.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            this._lblMergeStats.ForeColor = System.Drawing.Color.FromArgb(100, 116, 139);
            this._lblMergeStats.Font = new System.Drawing.Font("微软雅黑", 9F);
            this._lblMergeStats.Text = "0 个文件 · 共 0 页";

            // 合并表格容器（包含空状态引导文字 + 表格）
            this._mergeGridContainer.Dock = System.Windows.Forms.DockStyle.Fill;
            this._mergeGridContainer.Controls.Add(this._lblMergeEmptyHint);
            this._mergeGridContainer.Controls.Add(this._dgvMerge);

            this._lblMergeEmptyHint.Name = "_lblMergeEmptyHint";
            this._lblMergeEmptyHint.Dock = System.Windows.Forms.DockStyle.Fill;
            this._lblMergeEmptyHint.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            this._lblMergeEmptyHint.ForeColor = System.Drawing.Color.FromArgb(120, 130, 145);
            this._lblMergeEmptyHint.Font = new System.Drawing.Font("微软雅黑", 10.5F);
            this._lblMergeEmptyHint.Text = "将需要一起用 PitStop 处理的多个 PDF 拖到这里，或点击上方「添加 PDF」\r\n合并时会自动记住每个文件的原文件名和页数，处理完回来即可一键拆回";

            ConfigureGridStyle(this._dgvMerge);
            this._dgvMerge.Name = "_dgvMerge";
            this._dgvMerge.ReadOnly = true;
            this._dgvMerge.Dock = System.Windows.Forms.DockStyle.Fill;
            this._dgvMerge.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[]
            {
                this.ColumnMergeIndex,
                this.ColumnMergeFileName,
                this.ColumnMergePageSize,
                this.ColumnMergeFinishedSize,
                this.ColumnMergePageCount,
                this.ColumnMergeRange
            });

            this.ColumnMergeIndex.Name = "ColumnMergeIndex";
            this.ColumnMergeIndex.HeaderText = "顺序";
            this.ColumnMergeIndex.ReadOnly = true;
            this.ColumnMergeIndex.Width = 56;
            this.ColumnMergeIndex.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;

            this.ColumnMergeFileName.Name = "ColumnMergeFileName";
            this.ColumnMergeFileName.HeaderText = "原文件名（支持直接拖入追加 PDF）";
            this.ColumnMergeFileName.ReadOnly = true;
            this.ColumnMergeFileName.AutoSizeMode = System.Windows.Forms.DataGridViewAutoSizeColumnMode.Fill;
            this.ColumnMergeFileName.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;

            this.ColumnMergePageSize.Name = "ColumnMergePageSize";
            this.ColumnMergePageSize.HeaderText = "页面尺寸";
            this.ColumnMergePageSize.ReadOnly = true;
            this.ColumnMergePageSize.Width = 122;
            this.ColumnMergePageSize.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;

            // 成品尺寸列默认隐藏，只有点击「识别成品尺寸」后才显示
            this.ColumnMergeFinishedSize.Name = "ColumnMergeFinishedSize";
            this.ColumnMergeFinishedSize.HeaderText = "成品尺寸 (内容) ⇅";
            this.ColumnMergeFinishedSize.ReadOnly = true;
            this.ColumnMergeFinishedSize.Width = 142;
            this.ColumnMergeFinishedSize.Visible = false;
            this.ColumnMergeFinishedSize.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.Programmatic;

            this.ColumnMergePageCount.Name = "ColumnMergePageCount";
            this.ColumnMergePageCount.HeaderText = "页数";
            this.ColumnMergePageCount.ReadOnly = true;
            this.ColumnMergePageCount.Width = 70;
            this.ColumnMergePageCount.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;

            this.ColumnMergeRange.Name = "ColumnMergeRange";
            this.ColumnMergeRange.HeaderText = "合并后页码";
            this.ColumnMergeRange.ReadOnly = true;
            this.ColumnMergeRange.Width = 108;
            this.ColumnMergeRange.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;

            // 合并输出设置条
            this._mergeOutputPanel.Dock = System.Windows.Forms.DockStyle.Bottom;
            this._mergeOutputPanel.Height = 42;
            this._mergeOutputPanel.Padding = new System.Windows.Forms.Padding(4, 6, 4, 4);
            this._mergeOutputPanel.ColumnCount = 5;
            this._mergeOutputPanel.RowCount = 1;
            this._mergeOutputPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 80F));
            this._mergeOutputPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 230F));
            this._mergeOutputPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 64F));
            this._mergeOutputPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this._mergeOutputPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 76F));
            this._mergeOutputPanel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this._mergeOutputPanel.Controls.Add(this._lblMergeFileNameTitle, 0, 0);
            this._mergeOutputPanel.Controls.Add(this._txtMergeOutputName, 1, 0);
            this._mergeOutputPanel.Controls.Add(this._lblMergeDirTitle, 2, 0);
            this._mergeOutputPanel.Controls.Add(this._txtMergeOutputDir, 3, 0);
            this._mergeOutputPanel.Controls.Add(this._btnChangeMergeDir, 4, 0);

            this._lblMergeFileNameTitle.Text = "合并文件名:";
            this._lblMergeFileNameTitle.Dock = System.Windows.Forms.DockStyle.Fill;
            this._lblMergeFileNameTitle.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;

            this._txtMergeOutputName.Name = "_txtMergeOutputName";
            this._txtMergeOutputName.Dock = System.Windows.Forms.DockStyle.Fill;
            this._txtMergeOutputName.PlaceholderText = "例如：合批待处理.pdf";
            this._txtMergeOutputName.Margin = new System.Windows.Forms.Padding(0, 1, 12, 1);

            this._lblMergeDirTitle.Text = "保存到:";
            this._lblMergeDirTitle.Dock = System.Windows.Forms.DockStyle.Fill;
            this._lblMergeDirTitle.TextAlign = System.Drawing.ContentAlignment.MiddleRight;

            this._txtMergeOutputDir.Name = "_txtMergeOutputDir";
            this._txtMergeOutputDir.Dock = System.Windows.Forms.DockStyle.Fill;
            this._txtMergeOutputDir.ReadOnly = true;
            this._txtMergeOutputDir.PlaceholderText = "默认保存到第一个源 PDF 所在目录";
            this._txtMergeOutputDir.Margin = new System.Windows.Forms.Padding(6, 1, 6, 1);

            this._btnChangeMergeDir.Name = "_btnChangeMergeDir";
            this._btnChangeMergeDir.Text = "更改";
            this._btnChangeMergeDir.Dock = System.Windows.Forms.DockStyle.Fill;
            this._btnChangeMergeDir.Margin = new System.Windows.Forms.Padding(0, 1, 0, 1);
            this._btnChangeMergeDir.Click += new System.EventHandler(this.BtnChangeMergeDir_Click);

            // 合并底部执行栏
            this._mergeBottomPanel.Dock = System.Windows.Forms.DockStyle.Bottom;
            this._mergeBottomPanel.Height = 52;
            this._mergeBottomPanel.Padding = new System.Windows.Forms.Padding(0, 8, 0, 4);
            this._mergeBottomPanel.ColumnCount = 4;
            this._mergeBottomPanel.RowCount = 1;
            this._mergeBottomPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 162F));
            this._mergeBottomPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 82F));
            this._mergeBottomPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 220F));
            this._mergeBottomPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this._mergeBottomPanel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this._mergeBottomPanel.Controls.Add(this._btnExecuteMerge, 0, 0);
            this._mergeBottomPanel.Controls.Add(this._btnCancelMerge, 1, 0);
            this._mergeBottomPanel.Controls.Add(this._mergeProgressBar, 2, 0);
            this._mergeBottomPanel.Controls.Add(this._lblMergeStatus, 3, 0);

            this._btnExecuteMerge.Name = "_btnExecuteMerge";
            this._btnExecuteMerge.Text = "合并为一个 PDF";
            this._btnExecuteMerge.IconSvg = "MergeCellsOutlined";
            this._btnExecuteMerge.Type = AntdUI.TTypeMini.Primary;
            this._btnExecuteMerge.Dock = System.Windows.Forms.DockStyle.Fill;
            this._btnExecuteMerge.Margin = new System.Windows.Forms.Padding(0, 2, 8, 2);
            this._btnExecuteMerge.Click += new System.EventHandler(this.BtnExecuteMerge_Click);

            this._btnCancelMerge.Name = "_btnCancelMerge";
            this._btnCancelMerge.Text = "取消";
            this._btnCancelMerge.Enabled = false;
            this._btnCancelMerge.Dock = System.Windows.Forms.DockStyle.Fill;
            this._btnCancelMerge.Margin = new System.Windows.Forms.Padding(0, 2, 10, 2);
            this._btnCancelMerge.Click += new System.EventHandler(this.BtnCancelMerge_Click);

            this._mergeProgressBar.Name = "_mergeProgressBar";
            this._mergeProgressBar.Dock = System.Windows.Forms.DockStyle.Fill;
            this._mergeProgressBar.Margin = new System.Windows.Forms.Padding(0, 8, 12, 8);

            this._lblMergeStatus.Name = "_lblMergeStatus";
            this._lblMergeStatus.Dock = System.Windows.Forms.DockStyle.Fill;
            this._lblMergeStatus.ForeColor = System.Drawing.Color.Gray;
            this._lblMergeStatus.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            this._lblMergeStatus.Text = "就绪 - 拖入多个 PDF 后一键合并，如需按成品尺寸归类请先点「识别成品尺寸」";

            // =================================================================
            // 3. 拆分 PDF 视图
            // =================================================================
            this._splitPagePanel.Dock = System.Windows.Forms.DockStyle.Fill;
            this._splitPagePanel.Padding = new System.Windows.Forms.Padding(14, 10, 14, 10);
            this._splitPagePanel.Visible = false;
            this._splitPagePanel.Controls.Add(this._dgvPreview);
            this._splitPagePanel.Controls.Add(this._splitTopContainer);
            this._splitPagePanel.Controls.Add(this._bottomPanel);

            this._splitTopContainer.Dock = System.Windows.Forms.DockStyle.Top;
            this._splitTopContainer.Height = 132;
            this._splitTopContainer.Controls.Add(this._toolbarRow);
            this._splitTopContainer.Controls.Add(this._splitRenamePanel);
            this._splitTopContainer.Controls.Add(this._splitSourcePanel);

            // 3.1 源 PDF 选择条
            this._splitSourcePanel.Dock = System.Windows.Forms.DockStyle.Top;
            this._splitSourcePanel.Height = 40;
            this._splitSourcePanel.Padding = new System.Windows.Forms.Padding(0, 2, 0, 4);
            this._splitSourcePanel.ColumnCount = 6;
            this._splitSourcePanel.RowCount = 1;
            this._splitSourcePanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 26F));
            this._splitSourcePanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 64F));
            this._splitSourcePanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this._splitSourcePanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 102F));
            this._splitSourcePanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 130F));
            this._splitSourcePanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.AutoSize));
            this._splitSourcePanel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this._splitSourcePanel.Controls.Add(this._lblPdfIcon, 0, 0);
            this._splitSourcePanel.Controls.Add(this._lblPdf, 1, 0);
            this._splitSourcePanel.Controls.Add(this._txtPdfPath, 2, 0);
            this._splitSourcePanel.Controls.Add(this._btnBrowsePdf, 3, 0);
            this._splitSourcePanel.Controls.Add(this._lblSourcePageCount, 4, 0);
            this._splitSourcePanel.Controls.Add(this._lblAutoMatched, 5, 0);

            this._lblPdfIcon.Name = "_lblPdfIcon";
            this._lblPdfIcon.Dock = System.Windows.Forms.DockStyle.Fill;
            this._lblPdfIcon.Text = "PDF";
            this._lblPdfIcon.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;

            this._lblPdf.Name = "_lblPdf";
            this._lblPdf.Text = "源 PDF：";
            this._lblPdf.Dock = System.Windows.Forms.DockStyle.Fill;
            this._lblPdf.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;

            this._txtPdfPath.Name = "_txtPdfPath";
            this._txtPdfPath.Dock = System.Windows.Forms.DockStyle.Fill;
            this._txtPdfPath.PlaceholderText = "将 PitStop 处理完的大 PDF 拖到此处（之前合并的文件会自动带出原文件名清单）...";
            this._txtPdfPath.ReadOnly = true;
            this._txtPdfPath.Margin = new System.Windows.Forms.Padding(0, 1, 6, 1);

            this._btnBrowsePdf.Name = "_btnBrowsePdf";
            this._btnBrowsePdf.Text = "选择 PDF";
            this._btnBrowsePdf.IconSvg = "FolderOpenOutlined";
            this._btnBrowsePdf.Type = AntdUI.TTypeMini.Primary;
            this._btnBrowsePdf.Dock = System.Windows.Forms.DockStyle.Fill;
            this._btnBrowsePdf.Margin = new System.Windows.Forms.Padding(0, 1, 8, 1);
            this._btnBrowsePdf.Click += new System.EventHandler(this.BtnBrowsePdf_Click);

            this._lblSourcePageCount.Name = "_lblSourcePageCount";
            this._lblSourcePageCount.Text = "源PDF共 0 页";
            this._lblSourcePageCount.ForeColor = System.Drawing.Color.Gray;
            this._lblSourcePageCount.Dock = System.Windows.Forms.DockStyle.Fill;
            this._lblSourcePageCount.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;

            this._lblAutoMatched.Name = "_lblAutoMatched";
            this._lblAutoMatched.Text = "✓ 已自动载入合并清单";
            this._lblAutoMatched.ForeColor = System.Drawing.Color.FromArgb(4, 120, 87);
            this._lblAutoMatched.Font = new System.Drawing.Font("微软雅黑", 9F, System.Drawing.FontStyle.Bold);
            this._lblAutoMatched.AutoSize = true;
            this._lblAutoMatched.Dock = System.Windows.Forms.DockStyle.Fill;
            this._lblAutoMatched.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            this._lblAutoMatched.Visible = false;

            // 3.2 批量重命名规则栏（留空 = 保留原文件名）
            this._splitRenamePanel.Dock = System.Windows.Forms.DockStyle.Top;
            this._splitRenamePanel.Height = 46;
            this._splitRenamePanel.WrapContents = false;
            this._splitRenamePanel.Padding = new System.Windows.Forms.Padding(0, 6, 0, 4);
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

            this._lblRenameTitle.Text = "改名规则：";
            this._lblRenameTitle.Size = new System.Drawing.Size(68, 30);
            this._lblRenameTitle.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            this._lblRenameTitle.Font = new System.Drawing.Font("微软雅黑", 9F, System.Drawing.FontStyle.Bold);

            this._lblPrefix.Text = "前缀";
            this._lblPrefix.Size = new System.Drawing.Size(34, 30);
            this._lblPrefix.TextAlign = System.Drawing.ContentAlignment.MiddleRight;

            this._txtPrefix.Name = "_txtPrefix";
            this._txtPrefix.Size = new System.Drawing.Size(88, 30);
            this._txtPrefix.PlaceholderText = "留空=原名";
            this._txtPrefix.Margin = new System.Windows.Forms.Padding(4, 0, 8, 0);
            this._txtPrefix.TextChanged += new System.EventHandler(this.RenameRuleInput_TextChanged);

            this._lblSuffix.Text = "后缀";
            this._lblSuffix.Size = new System.Drawing.Size(34, 30);
            this._lblSuffix.TextAlign = System.Drawing.ContentAlignment.MiddleRight;

            this._txtSuffix.Name = "_txtSuffix";
            this._txtSuffix.Size = new System.Drawing.Size(88, 30);
            this._txtSuffix.PlaceholderText = "例如 _OK";
            this._txtSuffix.Margin = new System.Windows.Forms.Padding(4, 0, 10, 0);
            this._txtSuffix.TextChanged += new System.EventHandler(this.RenameRuleInput_TextChanged);

            this._lblFind.Text = "替换";
            this._lblFind.Size = new System.Drawing.Size(34, 30);
            this._lblFind.TextAlign = System.Drawing.ContentAlignment.MiddleRight;

            this._txtFindText.Name = "_txtFindText";
            this._txtFindText.Size = new System.Drawing.Size(84, 30);
            this._txtFindText.PlaceholderText = "原文字";
            this._txtFindText.Margin = new System.Windows.Forms.Padding(4, 0, 2, 0);
            this._txtFindText.TextChanged += new System.EventHandler(this.RenameRuleInput_TextChanged);

            this._lblReplaceArrow.Text = "→";
            this._lblReplaceArrow.Size = new System.Drawing.Size(20, 30);
            this._lblReplaceArrow.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;

            this._txtReplaceText.Name = "_txtReplaceText";
            this._txtReplaceText.Size = new System.Drawing.Size(84, 30);
            this._txtReplaceText.PlaceholderText = "留空即删除";
            this._txtReplaceText.Margin = new System.Windows.Forms.Padding(2, 0, 12, 0);
            this._txtReplaceText.TextChanged += new System.EventHandler(this.RenameRuleInput_TextChanged);

            this._btnPresetOrig.Name = "_btnPresetOrig";
            this._btnPresetOrig.Text = "保留原名";
            this._btnPresetOrig.Size = new System.Drawing.Size(74, 28);
            this._btnPresetOrig.Margin = new System.Windows.Forms.Padding(0, 1, 4, 0);
            this._btnPresetOrig.Click += new System.EventHandler(this.BtnPresetOrig_Click);

            this._btnPresetPrefix.Name = "_btnPresetPrefix";
            this._btnPresetPrefix.Text = "已处理_";
            this._btnPresetPrefix.Size = new System.Drawing.Size(68, 28);
            this._btnPresetPrefix.Margin = new System.Windows.Forms.Padding(0, 1, 4, 0);
            this._btnPresetPrefix.Click += new System.EventHandler(this.BtnPresetPrefix_Click);

            this._btnPresetSuffix.Name = "_btnPresetSuffix";
            this._btnPresetSuffix.Text = "_OK";
            this._btnPresetSuffix.Size = new System.Drawing.Size(52, 28);
            this._btnPresetSuffix.Margin = new System.Windows.Forms.Padding(0, 1, 4, 0);
            this._btnPresetSuffix.Click += new System.EventHandler(this.BtnPresetSuffix_Click);

            this._btnPresetImpose.Name = "_btnPresetImpose";
            this._btnPresetImpose.Text = "_待拼版";
            this._btnPresetImpose.Size = new System.Drawing.Size(68, 28);
            this._btnPresetImpose.Margin = new System.Windows.Forms.Padding(0, 1, 0, 0);
            this._btnPresetImpose.Click += new System.EventHandler(this.BtnPresetImpose_Click);

            // 3.3 拆分表格工具栏
            this._toolbarRow.Dock = System.Windows.Forms.DockStyle.Bottom;
            this._toolbarRow.Height = 42;
            this._toolbarRow.WrapContents = false;
            this._toolbarRow.Padding = new System.Windows.Forms.Padding(0, 5, 0, 4);
            this._toolbarRow.Controls.Add(this._btnPaste);
            this._toolbarRow.Controls.Add(this._btnBrowseExcel);
            this._toolbarRow.Controls.Add(this._btnAddRow);
            this._toolbarRow.Controls.Add(this._btnDeleteRow);
            this._toolbarRow.Controls.Add(this._btnClearTable);
            this._toolbarRow.Controls.Add(this._lblTableHint);

            this._btnPaste.Name = "_btnPaste";
            this._btnPaste.Text = "粘贴清单 (Ctrl+V)";
            this._btnPaste.IconSvg = "SnippetsOutlined";
            this._btnPaste.Size = new System.Drawing.Size(134, 30);
            this._btnPaste.Margin = new System.Windows.Forms.Padding(0, 0, 6, 0);
            this._btnPaste.Click += new System.EventHandler(this.BtnPaste_Click);

            this._btnBrowseExcel.Name = "_btnBrowseExcel";
            this._btnBrowseExcel.Text = "导入 Excel";
            this._btnBrowseExcel.IconSvg = "FileExcelOutlined";
            this._btnBrowseExcel.Size = new System.Drawing.Size(100, 30);
            this._btnBrowseExcel.Margin = new System.Windows.Forms.Padding(0, 0, 6, 0);
            this._btnBrowseExcel.Click += new System.EventHandler(this.BtnBrowseExcel_Click);

            this._btnAddRow.Name = "_btnAddRow";
            this._btnAddRow.Text = "添加行";
            this._btnAddRow.IconSvg = "PlusOutlined";
            this._btnAddRow.Size = new System.Drawing.Size(80, 30);
            this._btnAddRow.Margin = new System.Windows.Forms.Padding(0, 0, 6, 0);
            this._btnAddRow.Click += new System.EventHandler(this.BtnAddRow_Click);

            this._btnDeleteRow.Name = "_btnDeleteRow";
            this._btnDeleteRow.Text = "删除选中行";
            this._btnDeleteRow.IconSvg = "DeleteOutlined";
            this._btnDeleteRow.Size = new System.Drawing.Size(102, 30);
            this._btnDeleteRow.Margin = new System.Windows.Forms.Padding(0, 0, 6, 0);
            this._btnDeleteRow.Click += new System.EventHandler(this.BtnDeleteRow_Click);

            this._btnClearTable.Name = "_btnClearTable";
            this._btnClearTable.Text = "清空";
            this._btnClearTable.IconSvg = "ClearOutlined";
            this._btnClearTable.Size = new System.Drawing.Size(72, 30);
            this._btnClearTable.Margin = new System.Windows.Forms.Padding(0, 0, 10, 0);
            this._btnClearTable.Click += new System.EventHandler(this.BtnClearTable_Click);

            this._lblTableHint.Name = "_lblTableHint";
            this._lblTableHint.ForeColor = System.Drawing.Color.Gray;
            this._lblTableHint.Size = new System.Drawing.Size(360, 30);
            this._lblTableHint.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            this._lblTableHint.Text = "双击「拆出文件名」或「页数」可单独微调，支持 Ctrl+V 粘贴 Excel";

            // 3.4 拆分预览表格
            ConfigureGridStyle(this._dgvPreview);
            this._dgvPreview.Name = "_dgvPreview";
            this._dgvPreview.ReadOnly = false;
            this._dgvPreview.EditMode = System.Windows.Forms.DataGridViewEditMode.EditOnKeystrokeOrF2;
            this._dgvPreview.Dock = System.Windows.Forms.DockStyle.Fill;
            this._dgvPreview.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[]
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

            this.ColumnOriginalName.Name = "ColumnOriginalName";
            this.ColumnOriginalName.HeaderText = "原文件名";
            this.ColumnOriginalName.ReadOnly = true;
            this.ColumnOriginalName.Width = 240;

            this.ColumnFileName.Name = "ColumnFileName";
            this.ColumnFileName.HeaderText = "拆出文件名 (实时预览 · 双击单改)";
            this.ColumnFileName.ReadOnly = false;
            this.ColumnFileName.AutoSizeMode = System.Windows.Forms.DataGridViewAutoSizeColumnMode.Fill;

            this.ColumnPageCount.Name = "ColumnPageCount";
            this.ColumnPageCount.HeaderText = "页数 (双击改)";
            this.ColumnPageCount.ReadOnly = false;
            this.ColumnPageCount.Width = 104;

            this.ColumnStartPage.Name = "ColumnStartPage";
            this.ColumnStartPage.HeaderText = "起始页";
            this.ColumnStartPage.ReadOnly = true;
            this.ColumnStartPage.Width = 82;

            this.ColumnEndPage.Name = "ColumnEndPage";
            this.ColumnEndPage.HeaderText = "结束页";
            this.ColumnEndPage.ReadOnly = true;
            this.ColumnEndPage.Width = 82;

            // 3.5 拆分底部执行栏
            this._bottomPanel.Dock = System.Windows.Forms.DockStyle.Bottom;
            this._bottomPanel.Height = 52;
            this._bottomPanel.Padding = new System.Windows.Forms.Padding(0, 8, 0, 4);
            this._bottomPanel.ColumnCount = 6;
            this._bottomPanel.RowCount = 1;
            this._bottomPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 54F));
            this._bottomPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 214F));
            this._bottomPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 118F));
            this._bottomPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 76F));
            this._bottomPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 180F));
            this._bottomPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this._bottomPanel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this._bottomPanel.Controls.Add(this._lblSplitOutMode, 0, 0);
            this._bottomPanel.Controls.Add(this._cmbSplitOutputMode, 1, 0);
            this._bottomPanel.Controls.Add(this._btnExecuteSplit, 2, 0);
            this._bottomPanel.Controls.Add(this._btnCancel, 3, 0);
            this._bottomPanel.Controls.Add(this._progressBar, 4, 0);
            this._bottomPanel.Controls.Add(this._lblStatus, 5, 0);

            this._lblSplitOutMode.Text = "输出：";
            this._lblSplitOutMode.Dock = System.Windows.Forms.DockStyle.Fill;
            this._lblSplitOutMode.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;

            this._cmbSplitOutputMode.Name = "_cmbSplitOutputMode";
            this._cmbSplitOutputMode.Dock = System.Windows.Forms.DockStyle.Fill;
            this._cmbSplitOutputMode.Margin = new System.Windows.Forms.Padding(0, 2, 10, 2);

            this._btnExecuteSplit.Name = "_btnExecuteSplit";
            this._btnExecuteSplit.Text = "开始拆分";
            this._btnExecuteSplit.IconSvg = "CheckOutlined";
            this._btnExecuteSplit.Type = AntdUI.TTypeMini.Success;
            this._btnExecuteSplit.Dock = System.Windows.Forms.DockStyle.Fill;
            this._btnExecuteSplit.Margin = new System.Windows.Forms.Padding(0, 2, 6, 2);
            this._btnExecuteSplit.Click += new System.EventHandler(this.BtnExecuteSplit_Click);

            this._btnCancel.Name = "_btnCancel";
            this._btnCancel.Text = "取消";
            this._btnCancel.Enabled = false;
            this._btnCancel.Dock = System.Windows.Forms.DockStyle.Fill;
            this._btnCancel.Margin = new System.Windows.Forms.Padding(0, 2, 10, 2);
            this._btnCancel.Click += new System.EventHandler(this.BtnCancel_Click);

            this._progressBar.Name = "_progressBar";
            this._progressBar.Dock = System.Windows.Forms.DockStyle.Fill;
            this._progressBar.Margin = new System.Windows.Forms.Padding(0, 8, 10, 8);

            this._lblStatus.Name = "_lblStatus";
            this._lblStatus.ForeColor = System.Drawing.Color.Gray;
            this._lblStatus.Dock = System.Windows.Forms.DockStyle.Fill;
            this._lblStatus.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            this._lblStatus.Text = "就绪 - 拖入大 PDF 或按 Ctrl+V 粘贴拆分清单";

            // =================================================================
            // 4. 面板根装配
            // =================================================================
            this.Controls.Add(this._mergePagePanel);
            this.Controls.Add(this._splitPagePanel);
            this.Controls.Add(this._modeHeaderPanel);
            this.Name = "PdfSplitPanel";
            this.Size = new System.Drawing.Size(1040, 620);

            this._modeHeaderPanel.ResumeLayout(false);
            this._modeHeaderPanel.PerformLayout();
            this._modeButtonFlow.ResumeLayout(false);
            this._mergePagePanel.ResumeLayout(false);
            this._mergeResultBanner.ResumeLayout(false);
            this._mergeResultActionsFlow.ResumeLayout(false);
            this._mergeToolbarPanel.ResumeLayout(false);
            this._mergeToolbarFlow.ResumeLayout(false);
            this._mergeGridContainer.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this._dgvMerge)).EndInit();
            this._mergeOutputPanel.ResumeLayout(false);
            this._mergeBottomPanel.ResumeLayout(false);
            this._splitPagePanel.ResumeLayout(false);
            this._splitTopContainer.ResumeLayout(false);
            this._splitSourcePanel.ResumeLayout(false);
            this._splitSourcePanel.PerformLayout();
            this._splitRenamePanel.ResumeLayout(false);
            this._toolbarRow.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this._dgvPreview)).EndInit();
            this._bottomPanel.ResumeLayout(false);
            this.ResumeLayout(false);
        }

        private void ConfigureGridStyle(Krypton.Toolkit.KryptonDataGridView grid)
        {
            grid.AllowUserToAddRows = false;
            grid.AllowUserToOrderColumns = false;
            grid.AllowUserToResizeRows = false;
            grid.BorderStyle = System.Windows.Forms.BorderStyle.None;
            grid.ColumnHeadersHeight = 36;
            grid.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.Font = new System.Drawing.Font("微软雅黑", 9F);
            grid.RowHeadersVisible = false;
            grid.RowTemplate.Height = 36;
            grid.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
            grid.StateCommon.Background.Color1 = System.Drawing.Color.White;
            grid.StateCommon.BackStyle = Krypton.Toolkit.PaletteBackStyle.GridBackgroundList;
            grid.StateCommon.DataCell.Border.Color1 = System.Drawing.Color.FromArgb(240, 240, 240);
            grid.StateCommon.DataCell.Border.DrawBorders = Krypton.Toolkit.PaletteDrawBorders.Bottom | Krypton.Toolkit.PaletteDrawBorders.Right;
            grid.StateCommon.DataCell.Content.TextH = Krypton.Toolkit.PaletteRelativeAlign.Center;
            grid.StateCommon.DataCell.Content.TextV = Krypton.Toolkit.PaletteRelativeAlign.Center;
            grid.StateCommon.HeaderColumn.Back.Color1 = System.Drawing.Color.FromArgb(248, 250, 252);
            grid.StateCommon.HeaderColumn.Back.Color2 = System.Drawing.Color.FromArgb(245, 247, 250);
            grid.StateCommon.HeaderColumn.Border.Color1 = System.Drawing.Color.FromArgb(230, 233, 239);
            grid.StateCommon.HeaderColumn.Border.DrawBorders = Krypton.Toolkit.PaletteDrawBorders.Bottom;
            grid.StateCommon.HeaderColumn.Content.Color1 = System.Drawing.Color.FromArgb(71, 85, 105);
            grid.StateCommon.HeaderColumn.Content.MultiLine = Krypton.Toolkit.InheritBool.False;
            grid.StateCommon.HeaderColumn.Content.TextH = Krypton.Toolkit.PaletteRelativeAlign.Center;
            grid.StateCommon.HeaderRow.Back.Color1 = System.Drawing.Color.FromArgb(248, 250, 252);
            grid.StateCommon.HeaderRow.Back.Color2 = System.Drawing.Color.FromArgb(245, 247, 250);
            grid.StateCommon.HeaderRow.Border.Color1 = System.Drawing.Color.FromArgb(230, 233, 239);
            grid.StateCommon.HeaderRow.Border.DrawBorders = Krypton.Toolkit.PaletteDrawBorders.Right;
            grid.StateSelected.DataCell.Back.Color1 = System.Drawing.Color.FromArgb(230, 244, 255);
            grid.StateSelected.DataCell.Back.Color2 = System.Drawing.Color.FromArgb(230, 244, 255);
            grid.StateSelected.DataCell.Content.Color1 = System.Drawing.Color.Black;
        }

        #endregion

        // 顶部切换
        private System.Windows.Forms.Panel _modeHeaderPanel;
        private System.Windows.Forms.FlowLayoutPanel _modeButtonFlow;
        private AntdUI.Button _btnModeMerge;
        private AntdUI.Button _btnModeSplit;
        private AntdUI.Label _lblTopHint;

        // 合并视图
        private System.Windows.Forms.Panel _mergePagePanel;
        private System.Windows.Forms.Panel _mergeResultBanner;
        private AntdUI.Label _lblMergeResultInfo;
        private System.Windows.Forms.FlowLayoutPanel _mergeResultActionsFlow;
        private AntdUI.Button _btnOpenMergedFile;
        private AntdUI.Button _btnOpenMergedFolder;
        private AntdUI.Button _btnGoToSplitAfterMerge;

        private System.Windows.Forms.Panel _mergeToolbarPanel;
        private System.Windows.Forms.FlowLayoutPanel _mergeToolbarFlow;
        private AntdUI.Button _btnAddMergePdfs;
        private AntdUI.Button _btnDetectFinishedSize;
        private AntdUI.Button _btnSortByFinishedSize;
        private AntdUI.Button _btnSortByName;
        private AntdUI.Button _btnMoveUpMerge;
        private AntdUI.Button _btnMoveDownMerge;
        private AntdUI.Button _btnRemoveMerge;
        private AntdUI.Button _btnClearMerge;
        private AntdUI.Label _lblMergeStats;

        private System.Windows.Forms.Panel _mergeGridContainer;
        private Krypton.Toolkit.KryptonDataGridView _dgvMerge;
        private AntdUI.Label _lblMergeEmptyHint;
        private DataGridViewTextBoxColumn ColumnMergeIndex;
        private DataGridViewTextBoxColumn ColumnMergeFileName;
        private DataGridViewTextBoxColumn ColumnMergePageSize;
        private DataGridViewTextBoxColumn ColumnMergeFinishedSize;
        private DataGridViewTextBoxColumn ColumnMergePageCount;
        private DataGridViewTextBoxColumn ColumnMergeRange;

        private System.Windows.Forms.TableLayoutPanel _mergeOutputPanel;
        private AntdUI.Label _lblMergeFileNameTitle;
        private AntdUI.Input _txtMergeOutputName;
        private AntdUI.Label _lblMergeDirTitle;
        private AntdUI.Input _txtMergeOutputDir;
        private AntdUI.Button _btnChangeMergeDir;

        private System.Windows.Forms.TableLayoutPanel _mergeBottomPanel;
        private AntdUI.Button _btnExecuteMerge;
        private AntdUI.Button _btnCancelMerge;
        private AntdUI.Progress _mergeProgressBar;
        private AntdUI.Label _lblMergeStatus;

        // 拆分视图
        private System.Windows.Forms.Panel _splitPagePanel;
        private System.Windows.Forms.Panel _splitTopContainer;
        private System.Windows.Forms.TableLayoutPanel _splitSourcePanel;
        private AntdUI.Label _lblPdfIcon;
        private AntdUI.Label _lblPdf;
        private AntdUI.Input _txtPdfPath;
        private AntdUI.Button _btnBrowsePdf;
        private AntdUI.Label _lblSourcePageCount;
        private AntdUI.Label _lblAutoMatched;

        private System.Windows.Forms.FlowLayoutPanel _splitRenamePanel;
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

        private System.Windows.Forms.FlowLayoutPanel _toolbarRow;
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

        private System.Windows.Forms.TableLayoutPanel _bottomPanel;
        private AntdUI.Label _lblSplitOutMode;
        private AntdUI.Select _cmbSplitOutputMode;
        private AntdUI.Button _btnExecuteSplit;
        private AntdUI.Button _btnCancel;
        private AntdUI.Progress _progressBar;
        private AntdUI.Label _lblStatus;
    }
}
