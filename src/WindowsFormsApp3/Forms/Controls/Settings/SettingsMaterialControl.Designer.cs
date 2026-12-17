using System.Drawing;
using System.Windows.Forms;

namespace WindowsFormsApp3.Forms.Controls.Settings
{
    partial class SettingsMaterialControl
    {
        private System.ComponentModel.IContainer components = null;

        private Panel _scrollCanvas;
        private TableLayoutPanel _mainLayout;
        private Panel _rightColumnPanel;

        // 左主卡：材料库管理
        private CleanCardPanel _cardMaterials;
        private AntdUI.Label _lblMaterialSummary;
        private AntdUI.Button _btnDedupeMaterials;
        private AntdUI.Button _btnToggleBatch;
        private AntdUI.Input _txtNewMaterial;
        private AntdUI.Button _btnAddMaterial;
        private AntdUI.Select _cmbAddPosition;
        private AntdUI.Input _txtSearchMaterial;
        private AntdUI.Button _btnToggleRawText;

        private CleanCardPanel _pnlBatchImport;
        private AntdUI.Input _txtBatchMaterials;
        private AntdUI.Button _btnBatchAppend;
        private AntdUI.Button _btnBatchReplace;
        private AntdUI.Button _btnBatchClose;

        private Panel _pnlRawTextPreview;
        private AntdUI.Label _lblRawTextValue;

        private AntdUI.Label _lblDragGuide;
        private CleanCardPanel _simSelectWindow;
        private AntdUI.Label _lblTop15Count;
        private AntdUI.Button _btnDragModeSwap;
        private AntdUI.Button _btnDragModeInsert;
        private TableLayoutPanel _mat4x4Table;
        private CleanCardPanel _moreDrawerPanel;
        private AntdUI.Label _lblMoreCount;
        private FlowLayoutPanel _moreMaterialsFlow;

        // 右侧卡1：出血值预设
        private CleanCardPanel _cardBleed;
        private AntdUI.Label _lblBleedCount;
        private FlowLayoutPanel _bleedChipsFlow;
        private AntdUI.Input _txtNewBleed;
        private AntdUI.Button _btnAddBleed;

        // 右侧卡2：形状代号与半径规则
        private CleanCardPanel _cardShapes;
        private Label lblShapeZero;
        private AntdUI.Input txtShapeZero;
        private Label lblShapeRound;
        private AntdUI.Input txtShapeRound;
        private Label lblShapeEllipse;
        private AntdUI.Input txtShapeEllipse;
        private Label lblShapeCircle;
        private AntdUI.Input txtShapeCircle;
        private AntdUI.Checkbox chkHideRadius;
        private AntdUI.Label _lblHideRadiusHint;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            this.components = new System.ComponentModel.Container();
            this._scrollCanvas = new Panel();
            this._mainLayout = new TableLayoutPanel();
            this._rightColumnPanel = new Panel();

            this._cardMaterials = new CleanCardPanel();
            this._lblMaterialSummary = new AntdUI.Label();
            this._btnDedupeMaterials = new AntdUI.Button();
            this._btnToggleBatch = new AntdUI.Button();
            this._txtNewMaterial = new AntdUI.Input();
            this._btnAddMaterial = new AntdUI.Button();
            this._cmbAddPosition = new AntdUI.Select();
            this._txtSearchMaterial = new AntdUI.Input();
            this._btnToggleRawText = new AntdUI.Button();

            this._pnlBatchImport = new CleanCardPanel();
            this._txtBatchMaterials = new AntdUI.Input();
            this._btnBatchAppend = new AntdUI.Button();
            this._btnBatchReplace = new AntdUI.Button();
            this._btnBatchClose = new AntdUI.Button();

            this._pnlRawTextPreview = new Panel();
            this._lblRawTextValue = new AntdUI.Label();

            this._lblDragGuide = new AntdUI.Label();
            this._simSelectWindow = new CleanCardPanel();
            this._lblTop15Count = new AntdUI.Label();
            this._btnDragModeSwap = new AntdUI.Button();
            this._btnDragModeInsert = new AntdUI.Button();
            this._mat4x4Table = new TableLayoutPanel();
            this._moreDrawerPanel = new CleanCardPanel();
            this._lblMoreCount = new AntdUI.Label();
            this._moreMaterialsFlow = new FlowLayoutPanel();

            this._cardBleed = new CleanCardPanel();
            this._lblBleedCount = new AntdUI.Label();
            this._bleedChipsFlow = new FlowLayoutPanel();
            this._txtNewBleed = new AntdUI.Input();
            this._btnAddBleed = new AntdUI.Button();

            this._cardShapes = new CleanCardPanel();
            this.lblShapeZero = new Label();
            this.txtShapeZero = new AntdUI.Input();
            this.lblShapeRound = new Label();
            this.txtShapeRound = new AntdUI.Input();
            this.lblShapeEllipse = new Label();
            this.txtShapeEllipse = new AntdUI.Input();
            this.lblShapeCircle = new Label();
            this.txtShapeCircle = new AntdUI.Input();
            this.chkHideRadius = new AntdUI.Checkbox();
            this._lblHideRadiusHint = new AntdUI.Label();

            this.SuspendLayout();

            this.Tag = "theme_background";
            this.BackColor = Color.FromArgb(243, 245, 248);
            this.Name = "SettingsMaterialControl";
            this.Size = new Size(1040, 620);

            this._scrollCanvas.Dock = DockStyle.Fill;
            this._scrollCanvas.AutoScroll = true;
            this._scrollCanvas.Padding = new Padding(16, 12, 16, 16);
            this._scrollCanvas.Tag = "theme_background";
            this._scrollCanvas.BackColor = Color.FromArgb(243, 245, 248);

            // 主容器：宽屏左62%/右38%双栏，窄屏(<900px)自动改为上下单栏
            this._mainLayout.Name = "_mainLayout";
            this._mainLayout.Dock = DockStyle.Top;
            this._mainLayout.AutoSize = true;
            this._mainLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            this._mainLayout.ColumnCount = 2;
            this._mainLayout.RowCount = 1;
            this._mainLayout.Tag = "theme_transparent";
            this._mainLayout.BackColor = Color.Transparent;
            this._mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 63F));
            this._mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 37F));
            this._mainLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // ==================== 左卡：材料库管理（1:1 模拟 4×4 材料选择框） ====================
            this._cardMaterials.Name = "_cardMaterials";
            this._cardMaterials.Dock = DockStyle.Top;
            this._cardMaterials.AutoSize = true;
            this._cardMaterials.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            this._cardMaterials.CornerRadius = 10;
            this._cardMaterials.BorderColor = Color.FromArgb(219, 234, 254);
            this._cardMaterials.BackColor = Color.FromArgb(250, 252, 255);
            this._cardMaterials.Padding = new Padding(14, 12, 14, 14);
            this._cardMaterials.Margin = new Padding(0, 0, 10, 12);

            // 头部：标题 + 统计 + 去重/批量导入
            var matHeadPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 36,
                Tag = "theme_transparent",
                BackColor = Color.Transparent
            };

            var lblMatTitle = new AntdUI.Label
            {
                Text = "材料库管理",
                Font = new Font("微软雅黑", 10F, FontStyle.Bold),
                Dock = DockStyle.Left,
                Width = 86,
                TextAlign = ContentAlignment.MiddleLeft
            };

            this._lblMaterialSummary.Name = "_lblMaterialSummary";
            this._lblMaterialSummary.Text = "共 0 种 · 前 15 进 4×4 按钮";
            this._lblMaterialSummary.Font = new Font("微软雅黑", 8.25F);
            this._lblMaterialSummary.ForeColor = Color.FromArgb(22, 119, 255);
            this._lblMaterialSummary.Tag = "custom_style";
            this._lblMaterialSummary.Dock = DockStyle.Fill;
            this._lblMaterialSummary.TextAlign = ContentAlignment.MiddleLeft;

            var flowMatHeadBtns = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                Width = 178,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Tag = "theme_transparent",
                BackColor = Color.Transparent,
                Padding = new Padding(0, 3, 0, 0)
            };

            this._btnToggleBatch.Name = "_btnToggleBatch";
            this._btnToggleBatch.Text = "批量导入";
            this._btnToggleBatch.Size = new Size(88, 28);
            this._btnToggleBatch.Radius = 6;
            this._btnToggleBatch.Font = new Font("微软雅黑", 8.5F);
            this._btnToggleBatch.Margin = new Padding(0);
            this._btnToggleBatch.Click += new System.EventHandler(this.BtnToggleBatch_Click);

            this._btnDedupeMaterials.Name = "_btnDedupeMaterials";
            this._btnDedupeMaterials.Text = "去重";
            this._btnDedupeMaterials.Size = new Size(64, 28);
            this._btnDedupeMaterials.Radius = 6;
            this._btnDedupeMaterials.Font = new Font("微软雅黑", 8.5F);
            this._btnDedupeMaterials.Margin = new Padding(0, 0, 6, 0);
            this._btnDedupeMaterials.Click += new System.EventHandler(this.BtnDedupeMaterials_Click);

            flowMatHeadBtns.Controls.Add(this._btnToggleBatch);
            flowMatHeadBtns.Controls.Add(this._btnDedupeMaterials);

            matHeadPanel.Controls.Add(this._lblMaterialSummary);
            matHeadPanel.Controls.Add(flowMatHeadBtns);
            matHeadPanel.Controls.Add(lblMatTitle);

            // 工具栏：新增 + 添加位置 + 搜索 + 查看逗号串
            var matToolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                Tag = "theme_transparent",
                BackColor = Color.Transparent,
                Padding = new Padding(0, 6, 0, 6)
            };

            this._txtNewMaterial.Name = "_txtNewMaterial";
            this._txtNewMaterial.PlaceholderText = "输入材料名回车添加...";
            this._txtNewMaterial.Size = new Size(165, 30);
            this._txtNewMaterial.Radius = 6;
            this._txtNewMaterial.Margin = new Padding(0, 2, 5, 2);
            this._txtNewMaterial.KeyDown += new KeyEventHandler(this.TxtNewMaterial_KeyDown);

            this._btnAddMaterial.Name = "_btnAddMaterial";
            this._btnAddMaterial.Text = "+ 添加";
            this._btnAddMaterial.Type = AntdUI.TTypeMini.Primary;
            this._btnAddMaterial.Size = new Size(68, 30);
            this._btnAddMaterial.Radius = 6;
            this._btnAddMaterial.Margin = new Padding(0, 2, 5, 2);
            this._btnAddMaterial.Click += new System.EventHandler(this.BtnAddMaterial_Click);

            this._cmbAddPosition.Name = "_cmbAddPosition";
            this._cmbAddPosition.Size = new Size(108, 30);
            this._cmbAddPosition.Radius = 6;
            this._cmbAddPosition.Margin = new Padding(0, 2, 10, 2);
            this._cmbAddPosition.Items.AddRange(new object[] { "加到末尾", "置顶第1格" });
            this._cmbAddPosition.SelectedIndex = 0;

            this._txtSearchMaterial.Name = "_txtSearchMaterial";
            this._txtSearchMaterial.PlaceholderText = "搜索高亮材料...";
            this._txtSearchMaterial.Size = new Size(134, 30);
            this._txtSearchMaterial.Radius = 6;
            this._txtSearchMaterial.Margin = new Padding(0, 2, 5, 2);
            this._txtSearchMaterial.TextChanged += new System.EventHandler(this.TxtSearchMaterial_TextChanged);

            this._btnToggleRawText.Name = "_btnToggleRawText";
            this._btnToggleRawText.Text = "查看逗号串";
            this._btnToggleRawText.Size = new Size(88, 30);
            this._btnToggleRawText.Radius = 6;
            this._btnToggleRawText.Font = new Font("微软雅黑", 8.25F);
            this._btnToggleRawText.Margin = new Padding(0, 2, 0, 2);
            this._btnToggleRawText.Click += new System.EventHandler(this.BtnToggleRawText_Click);

            matToolbar.Controls.Add(this._txtNewMaterial);
            matToolbar.Controls.Add(this._btnAddMaterial);
            matToolbar.Controls.Add(this._cmbAddPosition);
            matToolbar.Controls.Add(this._txtSearchMaterial);
            matToolbar.Controls.Add(this._btnToggleRawText);

            // 可折叠：批量导入面板
            this._pnlBatchImport.Name = "_pnlBatchImport";
            this._pnlBatchImport.Dock = DockStyle.Top;
            this._pnlBatchImport.Height = 114;
            this._pnlBatchImport.CornerRadius = 6;
            this._pnlBatchImport.Padding = new Padding(10, 8, 10, 8);
            this._pnlBatchImport.Margin = new Padding(0, 0, 0, 8);
            this._pnlBatchImport.Visible = false;

            this._txtBatchMaterials.Name = "_txtBatchMaterials";
            this._txtBatchMaterials.Multiline = true;
            this._txtBatchMaterials.PlaceholderText = "粘贴多个材料名（支持逗号、竖线或每行一个）";
            this._txtBatchMaterials.Dock = DockStyle.Fill;
            this._txtBatchMaterials.Radius = 6;

            var flowBatchBtns = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 34,
                FlowDirection = FlowDirection.RightToLeft,
                Tag = "theme_transparent",
                BackColor = Color.Transparent,
                Padding = new Padding(0, 6, 0, 0)
            };

            this._btnBatchReplace.Name = "_btnBatchReplace";
            this._btnBatchReplace.Text = "覆盖替换";
            this._btnBatchReplace.Type = AntdUI.TTypeMini.Primary;
            this._btnBatchReplace.Size = new Size(82, 26);
            this._btnBatchReplace.Radius = 5;
            this._btnBatchReplace.Click += new System.EventHandler(this.BtnBatchReplace_Click);

            this._btnBatchAppend.Name = "_btnBatchAppend";
            this._btnBatchAppend.Text = "追加并去重";
            this._btnBatchAppend.Size = new Size(92, 26);
            this._btnBatchAppend.Radius = 5;
            this._btnBatchAppend.Margin = new Padding(0, 0, 6, 0);
            this._btnBatchAppend.Click += new System.EventHandler(this.BtnBatchAppend_Click);

            this._btnBatchClose.Name = "_btnBatchClose";
            this._btnBatchClose.Text = "收起";
            this._btnBatchClose.Size = new Size(60, 26);
            this._btnBatchClose.Radius = 5;
            this._btnBatchClose.Margin = new Padding(0, 0, 6, 0);
            this._btnBatchClose.Click += new System.EventHandler(this.BtnToggleBatch_Click);

            flowBatchBtns.Controls.Add(this._btnBatchReplace);
            flowBatchBtns.Controls.Add(this._btnBatchAppend);
            flowBatchBtns.Controls.Add(this._btnBatchClose);

            this._pnlBatchImport.Controls.Add(this._txtBatchMaterials);
            this._pnlBatchImport.Controls.Add(flowBatchBtns);

            // 可折叠：底层保存字串预览
            this._pnlRawTextPreview.Name = "_pnlRawTextPreview";
            this._pnlRawTextPreview.Dock = DockStyle.Top;
            this._pnlRawTextPreview.AutoSize = true;
            this._pnlRawTextPreview.BackColor = Color.FromArgb(248, 250, 252);
            this._pnlRawTextPreview.Padding = new Padding(8, 6, 8, 6);
            this._pnlRawTextPreview.Visible = false;

            this._lblRawTextValue.Name = "_lblRawTextValue";
            this._lblRawTextValue.Dock = DockStyle.Fill;
            this._lblRawTextValue.TextMultiLine = true;
            this._lblRawTextValue.AutoSize = true;
            this._lblRawTextValue.Font = new Font("微软雅黑", 8F);
            this._lblRawTextValue.ForeColor = Color.FromArgb(29, 78, 216);
            this._lblRawTextValue.Tag = "custom_style";
            this._pnlRawTextPreview.Controls.Add(this._lblRawTextValue);

            // 拖动反馈指引条
            this._lblDragGuide.Name = "_lblDragGuide";
            this._lblDragGuide.Dock = DockStyle.Top;
            this._lblDragGuide.Height = 28;
            this._lblDragGuide.Font = new Font("微软雅黑", 8.25F);
            this._lblDragGuide.ForeColor = Color.FromArgb(71, 85, 105);
            this._lblDragGuide.Tag = "custom_muted";
            this._lblDragGuide.TextAlign = ContentAlignment.MiddleLeft;
            this._lblDragGuide.Text = "按住下面 4×4 格子或下拉标签拖动即可换位，双击名称改名，点 × 移除";

            // 1:1 模拟材料选择框容器
            this._simSelectWindow.Name = "_simSelectWindow";
            this._simSelectWindow.Dock = DockStyle.Top;
            this._simSelectWindow.AutoSize = true;
            this._simSelectWindow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            this._simSelectWindow.CornerRadius = 8;
            this._simSelectWindow.BackColor = Color.FromArgb(248, 250, 252);
            this._simSelectWindow.BorderColor = Color.FromArgb(203, 213, 225);
            this._simSelectWindow.Padding = new Padding(10, 8, 10, 10);

            var simHeader = new Panel
            {
                Dock = DockStyle.Top,
                Height = 30,
                Tag = "theme_transparent",
                BackColor = Color.Transparent
            };

            var lblSimTitle = new AntdUI.Label
            {
                Text = "模拟「材料选择窗」4×4 按钮布局",
                Font = new Font("微软雅黑", 8.75F, FontStyle.Bold),
                ForeColor = Color.FromArgb(30, 58, 138),
                Tag = "custom_style",
                Dock = DockStyle.Left,
                Width = 220,
                TextAlign = ContentAlignment.MiddleLeft
            };

            this._lblTop15Count.Name = "_lblTop15Count";
            this._lblTop15Count.Text = "15 / 15";
            this._lblTop15Count.Font = new Font("微软雅黑", 8F, FontStyle.Bold);
            this._lblTop15Count.ForeColor = Color.FromArgb(22, 119, 255);
            this._lblTop15Count.Tag = "custom_style";
            this._lblTop15Count.Dock = DockStyle.Fill;
            this._lblTop15Count.TextAlign = ContentAlignment.MiddleLeft;

            var flowDragMode = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                Width = 178,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Tag = "theme_transparent",
                BackColor = Color.Transparent
            };

            this._btnDragModeInsert.Name = "_btnDragModeInsert";
            this._btnDragModeInsert.Text = "↳ 插入顺延";
            this._btnDragModeInsert.Size = new Size(84, 26);
            this._btnDragModeInsert.Radius = 6;
            this._btnDragModeInsert.Font = new Font("微软雅黑", 8F);
            this._btnDragModeInsert.Tag = "custom_style";
            this._btnDragModeInsert.Margin = new Padding(0);
            this._btnDragModeInsert.Click += new System.EventHandler(this.BtnDragModeInsert_Click);

            this._btnDragModeSwap.Name = "_btnDragModeSwap";
            this._btnDragModeSwap.Text = "⇄ 两格互换";
            this._btnDragModeSwap.Size = new Size(84, 26);
            this._btnDragModeSwap.Radius = 6;
            this._btnDragModeSwap.Font = new Font("微软雅黑", 8F, FontStyle.Bold);
            this._btnDragModeSwap.Tag = "custom_style";
            this._btnDragModeSwap.Margin = new Padding(0, 0, 4, 0);
            this._btnDragModeSwap.Click += new System.EventHandler(this.BtnDragModeSwap_Click);

            flowDragMode.Controls.Add(this._btnDragModeInsert);
            flowDragMode.Controls.Add(this._btnDragModeSwap);

            simHeader.Controls.Add(this._lblTop15Count);
            simHeader.Controls.Add(flowDragMode);
            simHeader.Controls.Add(lblSimTitle);

            // 4×4 按钮方格
            this._mat4x4Table.Name = "_mat4x4Table";
            this._mat4x4Table.Dock = DockStyle.Top;
            this._mat4x4Table.Height = 176;
            this._mat4x4Table.ColumnCount = 4;
            this._mat4x4Table.RowCount = 4;
            this._mat4x4Table.Padding = new Padding(2);
            this._mat4x4Table.Tag = "theme_transparent";
            this._mat4x4Table.BackColor = Color.Transparent;
            for (int c = 0; c < 4; c++)
            {
                this._mat4x4Table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
                this._mat4x4Table.RowStyles.Add(new RowStyle(SizeType.Percent, 25F));
            }

            // 更多材料下拉清单抽屉（高度随芯片行数自动精确计算，杜绝换行裁剪）
            this._moreDrawerPanel.Name = "_moreDrawerPanel";
            this._moreDrawerPanel.Dock = DockStyle.Top;
            this._moreDrawerPanel.Height = 96;
            this._moreDrawerPanel.CornerRadius = 6;
            this._moreDrawerPanel.DashedBorder = true;
            this._moreDrawerPanel.BorderColor = Color.FromArgb(203, 213, 225);
            this._moreDrawerPanel.Padding = new Padding(8, 6, 8, 8);
            this._moreDrawerPanel.Margin = new Padding(0, 8, 0, 0);

            var moreHead = new Panel
            {
                Dock = DockStyle.Top,
                Height = 24,
                Tag = "theme_transparent",
                BackColor = Color.Transparent
            };

            this._lblMoreCount.Name = "_lblMoreCount";
            this._lblMoreCount.Text = "▾ 「更多材料」下拉清单（第 16 位起）";
            this._lblMoreCount.Font = new Font("微软雅黑", 8.25F, FontStyle.Bold);
            this._lblMoreCount.Dock = DockStyle.Left;
            this._lblMoreCount.Width = 260;

            var lblMoreHint = new AntdUI.Label
            {
                Text = "可直接拖进上方 4×4 格或点「↑15」",
                Font = new Font("微软雅黑", 8F),
                ForeColor = Color.FromArgb(100, 116, 139),
                Tag = "custom_muted",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight
            };
            moreHead.Controls.Add(lblMoreHint);
            moreHead.Controls.Add(this._lblMoreCount);

            this._moreMaterialsFlow.Name = "_moreMaterialsFlow";
            this._moreMaterialsFlow.Dock = DockStyle.Top;
            this._moreMaterialsFlow.Height = 46;
            this._moreMaterialsFlow.WrapContents = true;
            this._moreMaterialsFlow.Tag = "theme_transparent";
            this._moreMaterialsFlow.BackColor = Color.Transparent;
            this._moreMaterialsFlow.Padding = new Padding(0, 4, 0, 0);

            this._moreDrawerPanel.Controls.Add(this._moreMaterialsFlow);
            this._moreDrawerPanel.Controls.Add(moreHead);

            var gapSim = new Panel { Dock = DockStyle.Top, Height = 8, Tag = "theme_transparent", BackColor = Color.Transparent };
            this._simSelectWindow.Controls.Add(this._moreDrawerPanel);
            this._simSelectWindow.Controls.Add(gapSim);
            this._simSelectWindow.Controls.Add(this._mat4x4Table);
            this._simSelectWindow.Controls.Add(simHeader);

            this._cardMaterials.Controls.Add(this._simSelectWindow);
            this._cardMaterials.Controls.Add(this._lblDragGuide);
            this._cardMaterials.Controls.Add(this._pnlRawTextPreview);
            this._cardMaterials.Controls.Add(this._pnlBatchImport);
            this._cardMaterials.Controls.Add(matToolbar);
            this._cardMaterials.Controls.Add(matHeadPanel);

            // ==================== 右栏：出血值 + 形状代号 ====================
            this._rightColumnPanel.Dock = DockStyle.Top;
            this._rightColumnPanel.AutoSize = true;
            this._rightColumnPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            this._rightColumnPanel.Tag = "theme_transparent";
            this._rightColumnPanel.BackColor = Color.Transparent;

            // 右卡1：出血值预设
            this._cardBleed.Name = "_cardBleed";
            this._cardBleed.Dock = DockStyle.Top;
            this._cardBleed.AutoSize = true;
            this._cardBleed.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            this._cardBleed.CornerRadius = 10;
            this._cardBleed.Padding = new Padding(14, 12, 14, 12);

            var bleedHead = new Panel { Dock = DockStyle.Top, Height = 28, Tag = "theme_transparent", BackColor = Color.Transparent };
            var lblBleedTitle = new AntdUI.Label
            {
                Text = "出血值预设 (mm)",
                Font = new Font("微软雅黑", 9.5F, FontStyle.Bold),
                Dock = DockStyle.Left,
                Width = 130
            };
            this._lblBleedCount.Name = "_lblBleedCount";
            this._lblBleedCount.Text = "3 项";
            this._lblBleedCount.Font = new Font("微软雅黑", 8.25F);
            this._lblBleedCount.Tag = "custom_muted";
            this._lblBleedCount.ForeColor = Color.FromArgb(100, 116, 139);
            this._lblBleedCount.Dock = DockStyle.Fill;
            this._lblBleedCount.TextAlign = ContentAlignment.MiddleRight;
            bleedHead.Controls.Add(this._lblBleedCount);
            bleedHead.Controls.Add(lblBleedTitle);

            this._bleedChipsFlow.Name = "_bleedChipsFlow";
            this._bleedChipsFlow.Dock = DockStyle.Top;
            this._bleedChipsFlow.AutoSize = true;
            this._bleedChipsFlow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            this._bleedChipsFlow.WrapContents = true;
            this._bleedChipsFlow.Tag = "theme_transparent";
            this._bleedChipsFlow.BackColor = Color.Transparent;
            this._bleedChipsFlow.Padding = new Padding(0, 6, 0, 8);

            var bleedAddRow = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 34,
                ColumnCount = 2,
                RowCount = 1,
                Tag = "theme_transparent",
                BackColor = Color.Transparent
            };
            bleedAddRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            bleedAddRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80F));

            this._txtNewBleed.Name = "_txtNewBleed";
            this._txtNewBleed.PlaceholderText = "输入数值如 2 或 1.5";
            this._txtNewBleed.Radius = 6;
            this._txtNewBleed.Dock = DockStyle.Fill;
            this._txtNewBleed.Margin = new Padding(0, 2, 6, 2);
            this._txtNewBleed.KeyDown += new KeyEventHandler(this.TxtNewBleed_KeyDown);

            this._btnAddBleed.Name = "_btnAddBleed";
            this._btnAddBleed.Text = "+ 添加";
            this._btnAddBleed.Type = AntdUI.TTypeMini.Default;
            this._btnAddBleed.Radius = 6;
            this._btnAddBleed.Dock = DockStyle.Fill;
            this._btnAddBleed.Margin = new Padding(0, 2, 0, 2);
            this._btnAddBleed.Click += new System.EventHandler(this.BtnAddBleed_Click);

            bleedAddRow.Controls.Add(this._txtNewBleed, 0, 0);
            bleedAddRow.Controls.Add(this._btnAddBleed, 1, 0);

            this._cardBleed.Controls.Add(bleedAddRow);
            this._cardBleed.Controls.Add(this._bleedChipsFlow);
            this._cardBleed.Controls.Add(bleedHead);

            // 右卡2：形状代号与半径规则
            this._cardShapes.Name = "_cardShapes";
            this._cardShapes.Dock = DockStyle.Top;
            this._cardShapes.Height = 236;
            this._cardShapes.CornerRadius = 10;
            this._cardShapes.Padding = new Padding(14, 12, 14, 12);

            var lblShapesTitle = new AntdUI.Label
            {
                Text = "形状代号与半径规则",
                Font = new Font("微软雅黑", 9.5F, FontStyle.Bold),
                Dock = DockStyle.Top,
                Height = 28
            };

            var tlpShapes = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 124,
                ColumnCount = 2,
                RowCount = 4,
                Tag = "theme_transparent",
                BackColor = Color.Transparent,
                Padding = new Padding(0, 2, 0, 4)
            };
            tlpShapes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            tlpShapes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            tlpShapes.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            tlpShapes.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            tlpShapes.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            tlpShapes.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));

            this.lblShapeZero.Name = "lblShapeZero";
            this.lblShapeZero.Text = "直角 (Z)";
            this.lblShapeZero.Font = new Font("微软雅黑", 8.5F);
            this.lblShapeZero.ForeColor = Color.FromArgb(51, 65, 85);
            this.lblShapeZero.AutoSize = false;
            this.lblShapeZero.TextAlign = ContentAlignment.BottomLeft;
            this.lblShapeZero.Dock = DockStyle.Fill;
            this.lblShapeZero.Margin = new Padding(0, 0, 8, 2);

            this.lblShapeRound.Name = "lblShapeRound";
            this.lblShapeRound.Text = "圆角 (R)";
            this.lblShapeRound.Font = new Font("微软雅黑", 8.5F);
            this.lblShapeRound.ForeColor = Color.FromArgb(51, 65, 85);
            this.lblShapeRound.AutoSize = false;
            this.lblShapeRound.TextAlign = ContentAlignment.BottomLeft;
            this.lblShapeRound.Dock = DockStyle.Fill;
            this.lblShapeRound.Margin = new Padding(8, 0, 0, 2);

            this.txtShapeZero.Name = "txtShapeZero";
            this.txtShapeZero.Radius = 6;
            this.txtShapeZero.Dock = DockStyle.Fill;
            this.txtShapeZero.Margin = new Padding(0, 2, 8, 2);

            this.txtShapeRound.Name = "txtShapeRound";
            this.txtShapeRound.Radius = 6;
            this.txtShapeRound.Dock = DockStyle.Fill;
            this.txtShapeRound.Margin = new Padding(8, 2, 0, 2);

            this.lblShapeEllipse.Name = "lblShapeEllipse";
            this.lblShapeEllipse.Text = "异形 (Y)";
            this.lblShapeEllipse.Font = new Font("微软雅黑", 8.5F);
            this.lblShapeEllipse.ForeColor = Color.FromArgb(51, 65, 85);
            this.lblShapeEllipse.AutoSize = false;
            this.lblShapeEllipse.TextAlign = ContentAlignment.BottomLeft;
            this.lblShapeEllipse.Dock = DockStyle.Fill;
            this.lblShapeEllipse.Margin = new Padding(0, 0, 8, 2);

            this.lblShapeCircle.Name = "lblShapeCircle";
            this.lblShapeCircle.Text = "圆形 (C)";
            this.lblShapeCircle.Font = new Font("微软雅黑", 8.5F);
            this.lblShapeCircle.ForeColor = Color.FromArgb(51, 65, 85);
            this.lblShapeCircle.AutoSize = false;
            this.lblShapeCircle.TextAlign = ContentAlignment.BottomLeft;
            this.lblShapeCircle.Dock = DockStyle.Fill;
            this.lblShapeCircle.Margin = new Padding(8, 0, 0, 2);

            this.txtShapeEllipse.Name = "txtShapeEllipse";
            this.txtShapeEllipse.Radius = 6;
            this.txtShapeEllipse.Dock = DockStyle.Fill;
            this.txtShapeEllipse.Margin = new Padding(0, 2, 8, 2);

            this.txtShapeCircle.Name = "txtShapeCircle";
            this.txtShapeCircle.Radius = 6;
            this.txtShapeCircle.Dock = DockStyle.Fill;
            this.txtShapeCircle.Margin = new Padding(8, 2, 0, 2);

            tlpShapes.Controls.Add(this.lblShapeZero, 0, 0);
            tlpShapes.Controls.Add(this.lblShapeRound, 1, 0);
            tlpShapes.Controls.Add(this.txtShapeZero, 0, 1);
            tlpShapes.Controls.Add(this.txtShapeRound, 1, 1);
            tlpShapes.Controls.Add(this.lblShapeEllipse, 0, 2);
            tlpShapes.Controls.Add(this.lblShapeCircle, 1, 2);
            tlpShapes.Controls.Add(this.txtShapeEllipse, 0, 3);
            tlpShapes.Controls.Add(this.txtShapeCircle, 1, 3);

            var pnlHideRadiusWrap = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(0, 8, 0, 0),
                Tag = "theme_transparent",
                BackColor = Color.Transparent
            };
            pnlHideRadiusWrap.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(238, 242, 246), 1))
                {
                    e.Graphics.DrawLine(pen, 0, 4, pnlHideRadiusWrap.Width, 4);
                }
            };

            this.chkHideRadius.Name = "chkHideRadius";
            this.chkHideRadius.Text = "隐藏半径数值(R)";
            this.chkHideRadius.Font = new Font("微软雅黑", 9F);
            this.chkHideRadius.AutoCheck = true;
            this.chkHideRadius.Dock = DockStyle.Top;
            this.chkHideRadius.Height = 28;

            this._lblHideRadiusHint.Text = "勾选后圆角只显示形状代号，不拼接具体半径数字";
            this._lblHideRadiusHint.Font = new Font("微软雅黑", 8F);
            this._lblHideRadiusHint.ForeColor = Color.FromArgb(100, 116, 139);
            this._lblHideRadiusHint.Tag = "custom_muted";
            this._lblHideRadiusHint.Dock = DockStyle.Fill;

            pnlHideRadiusWrap.Controls.Add(this._lblHideRadiusHint);
            pnlHideRadiusWrap.Controls.Add(this.chkHideRadius);

            this._cardShapes.Controls.Add(pnlHideRadiusWrap);
            this._cardShapes.Controls.Add(tlpShapes);
            this._cardShapes.Controls.Add(lblShapesTitle);

            var rightGap = new Panel { Dock = DockStyle.Top, Height = 12, Tag = "theme_transparent", BackColor = Color.Transparent };
            this._rightColumnPanel.Controls.Add(this._cardShapes);
            this._rightColumnPanel.Controls.Add(rightGap);
            this._rightColumnPanel.Controls.Add(this._cardBleed);

            this._mainLayout.Controls.Add(this._cardMaterials, 0, 0);
            this._mainLayout.Controls.Add(this._rightColumnPanel, 1, 0);

            this._scrollCanvas.Controls.Add(this._mainLayout);
            this.Controls.Add(this._scrollCanvas);

            this.ResumeLayout(false);
        }
    }
}
