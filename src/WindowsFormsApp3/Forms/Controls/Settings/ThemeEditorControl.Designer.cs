using System.Drawing;
using System.Windows.Forms;

namespace WindowsFormsApp3.Forms.Controls.Settings
{
    partial class ThemeEditorControl
    {
        private System.ComponentModel.IContainer components = null;

        private Panel _canvas;
        private CleanCardPanel _cardToolbar;
        private TableLayoutPanel _splitContent;
        private CleanCardPanel _cardColors;
        private CleanCardPanel _cardPreviewWrap;

        // 主题选择
        private AntdUI.Label lblThemeSelect;
        private AntdUI.Select cmbThemes;
        private AntdUI.Button btnNewTheme;

        // 颜色组 - 背景色
        private AntdUI.Label lblBackgroundGroup;
        private AntdUI.Label lblBackground;
        private AntdUI.ColorPicker cpBackground;
        private AntdUI.Label lblSurface;
        private AntdUI.ColorPicker cpSurface;
        private AntdUI.Label lblSurfaceLight;
        private AntdUI.ColorPicker cpSurfaceLight;
        private AntdUI.Label lblInputBackground;
        private AntdUI.ColorPicker cpInputBackground;

        // 颜色组 - 文字色
        private AntdUI.Label lblTextGroup;
        private AntdUI.Label lblTextPrimary;
        private AntdUI.ColorPicker cpTextPrimary;
        private AntdUI.Label lblTextSecondary;
        private AntdUI.ColorPicker cpTextSecondary;

        // 颜色组 - 边框色
        private AntdUI.Label lblBorderGroup;
        private AntdUI.Label lblBorder;
        private AntdUI.ColorPicker cpBorder;

        // 颜色组 - 强调色
        private AntdUI.Label lblAccentGroup;
        private AntdUI.Label lblPrimary;
        private AntdUI.ColorPicker cpPrimary;
        private AntdUI.Label lblSuccess;
        private AntdUI.ColorPicker cpSuccess;
        private AntdUI.Label lblWarning;
        private AntdUI.ColorPicker cpWarning;
        private AntdUI.Label lblError;
        private AntdUI.ColorPicker cpError;
        private AntdUI.Label lblAccentColor1;
        private AntdUI.ColorPicker cpAccentColor1;
        private AntdUI.Label lblAccentColor2;
        private AntdUI.ColorPicker cpAccentColor2;
        private AntdUI.Label lblAccentColor3;
        private AntdUI.ColorPicker cpAccentColor3;
        private AntdUI.Label lblAccentColor4;
        private AntdUI.ColorPicker cpAccentColor4;

        // 颜色组 - 交互色
        private AntdUI.Label lblInteractionGroup;
        private AntdUI.Label lblBackActive;
        private AntdUI.ColorPicker cpBackActive;
        private AntdUI.Label lblBackHover;
        private AntdUI.ColorPicker cpBackHover;

        // 颜色组 - 滚动条
        private AntdUI.Label lblScrollBarGroup;
        private AntdUI.Label lblScrollBarMode;
        private AntdUI.Switch swScrollBarMode;
        private FlowLayoutPanel flowColors;

        // 颜色组 - 悬浮拖拽窗口
        private AntdUI.Label lblFloatingDropZoneGroup;
        private AntdUI.Label lblFloatingDropZoneWidth;
        private NumericUpDown numFloatingDropZoneWidth;
        private AntdUI.Label lblFloatingDropZoneHeight;
        private NumericUpDown numFloatingDropZoneHeight;
        private AntdUI.Label lblFloatingDropZoneBackColor;
        private AntdUI.ColorPicker cpFloatingDropZoneBackColor;
        private AntdUI.Label lblFloatingDropZoneBackColorDrag;
        private AntdUI.ColorPicker cpFloatingDropZoneBackColorDrag;
        private AntdUI.Label lblFloatingDropZoneOpacity;
        private AntdUI.Slider sliderFloatingDropZoneOpacity;
        private AntdUI.Label lblFloatingDropZoneOpacityValue;
        private AntdUI.Label lblFloatingDropZonePopcatEnabled;
        private AntdUI.Switch swFloatingDropZonePopcatEnabled;
        private Panel pnlIconThumbnails;
        private PictureBox picIconFull;
        private PictureBox picIconEmpty;

        private AntdUI.Button btnPreview;
        private AntdUI.Label lblPreviewText;
        private Panel pnlPreviewSurface;
        private AntdUI.Label lblPreviewTitle;
        private Panel pnlPreview;
        private Panel pnlColorConfig;
        private AntdUI.Button btnSave;
        private AntdUI.Button btnApply;
        private AntdUI.Button btnImport;
        private AntdUI.Button btnDelete;
        private AntdUI.Button btnReset;
        private AntdUI.Button btnExport;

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
            this._canvas = new Panel();
            this._cardToolbar = new CleanCardPanel();
            this._splitContent = new TableLayoutPanel();
            this._cardColors = new CleanCardPanel();
            this._cardPreviewWrap = new CleanCardPanel();

            this.lblThemeSelect = new AntdUI.Label();
            this.cmbThemes = new AntdUI.Select();
            this.btnNewTheme = new AntdUI.Button();
            this.lblBackgroundGroup = new AntdUI.Label();
            this.lblBackground = new AntdUI.Label();
            this.cpBackground = new AntdUI.ColorPicker();
            this.lblSurface = new AntdUI.Label();
            this.cpSurface = new AntdUI.ColorPicker();
            this.lblSurfaceLight = new AntdUI.Label();
            this.cpSurfaceLight = new AntdUI.ColorPicker();
            this.lblInputBackground = new AntdUI.Label();
            this.cpInputBackground = new AntdUI.ColorPicker();
            this.lblTextGroup = new AntdUI.Label();
            this.lblTextPrimary = new AntdUI.Label();
            this.cpTextPrimary = new AntdUI.ColorPicker();
            this.lblTextSecondary = new AntdUI.Label();
            this.cpTextSecondary = new AntdUI.ColorPicker();
            this.lblBorderGroup = new AntdUI.Label();
            this.lblBorder = new AntdUI.Label();
            this.cpBorder = new AntdUI.ColorPicker();
            this.lblAccentGroup = new AntdUI.Label();
            this.lblPrimary = new AntdUI.Label();
            this.cpPrimary = new AntdUI.ColorPicker();
            this.lblSuccess = new AntdUI.Label();
            this.cpSuccess = new AntdUI.ColorPicker();
            this.lblWarning = new AntdUI.Label();
            this.cpWarning = new AntdUI.ColorPicker();
            this.lblError = new AntdUI.Label();
            this.cpError = new AntdUI.ColorPicker();
            this.lblAccentColor1 = new AntdUI.Label();
            this.cpAccentColor1 = new AntdUI.ColorPicker();
            this.lblAccentColor2 = new AntdUI.Label();
            this.cpAccentColor2 = new AntdUI.ColorPicker();
            this.lblAccentColor3 = new AntdUI.Label();
            this.cpAccentColor3 = new AntdUI.ColorPicker();
            this.lblAccentColor4 = new AntdUI.Label();
            this.cpAccentColor4 = new AntdUI.ColorPicker();
            this.lblInteractionGroup = new AntdUI.Label();
            this.lblBackActive = new AntdUI.Label();
            this.cpBackActive = new AntdUI.ColorPicker();
            this.lblBackHover = new AntdUI.Label();
            this.cpBackHover = new AntdUI.ColorPicker();
            this.lblScrollBarGroup = new AntdUI.Label();
            this.lblScrollBarMode = new AntdUI.Label();
            this.swScrollBarMode = new AntdUI.Switch();
            this.flowColors = new FlowLayoutPanel();
            this.lblFloatingDropZoneGroup = new AntdUI.Label();
            this.lblFloatingDropZoneWidth = new AntdUI.Label();
            this.numFloatingDropZoneWidth = new NumericUpDown();
            this.lblFloatingDropZoneHeight = new AntdUI.Label();
            this.numFloatingDropZoneHeight = new NumericUpDown();
            this.lblFloatingDropZoneBackColor = new AntdUI.Label();
            this.cpFloatingDropZoneBackColor = new AntdUI.ColorPicker();
            this.lblFloatingDropZoneBackColorDrag = new AntdUI.Label();
            this.cpFloatingDropZoneBackColorDrag = new AntdUI.ColorPicker();
            this.lblFloatingDropZoneOpacity = new AntdUI.Label();
            this.sliderFloatingDropZoneOpacity = new AntdUI.Slider();
            this.lblFloatingDropZoneOpacityValue = new AntdUI.Label();
            this.lblFloatingDropZonePopcatEnabled = new AntdUI.Label();
            this.swFloatingDropZonePopcatEnabled = new AntdUI.Switch();
            this.pnlIconThumbnails = new Panel();
            this.picIconFull = new PictureBox();
            this.picIconEmpty = new PictureBox();
            this.btnPreview = new AntdUI.Button();
            this.lblPreviewText = new AntdUI.Label();
            this.pnlPreviewSurface = new Panel();
            this.lblPreviewTitle = new AntdUI.Label();
            this.pnlPreview = new Panel();
            this.pnlColorConfig = new Panel();
            this.btnSave = new AntdUI.Button();
            this.btnApply = new AntdUI.Button();
            this.btnImport = new AntdUI.Button();
            this.btnDelete = new AntdUI.Button();
            this.btnReset = new AntdUI.Button();
            this.btnExport = new AntdUI.Button();

            ((System.ComponentModel.ISupportInitialize)(this.picIconFull)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.picIconEmpty)).BeginInit();
            this.pnlPreview.SuspendLayout();
            this.SuspendLayout();

            this.Tag = "theme_background";
            this.BackColor = Color.FromArgb(243, 245, 248);
            this.Name = "ThemeEditorControl";
            this.Size = new Size(1000, 620);

            this._canvas.Dock = DockStyle.Fill;
            this._canvas.Padding = new Padding(16, 12, 16, 14);
            this._canvas.Tag = "theme_background";
            this._canvas.BackColor = Color.FromArgb(243, 245, 248);

            // ==================== 顶部操作工具条卡片 ====================
            this._cardToolbar.Dock = DockStyle.Top;
            this._cardToolbar.Height = 56;
            this._cardToolbar.CornerRadius = 10;
            this._cardToolbar.Padding = new Padding(14, 10, 14, 10);

            var flowLeft = new FlowLayoutPanel
            {
                Dock = DockStyle.Left,
                Width = 420,
                WrapContents = false,
                Tag = "theme_transparent",
                BackColor = Color.Transparent
            };

            this.lblThemeSelect.Name = "lblThemeSelect";
            this.lblThemeSelect.Text = "选择主题:";
            this.lblThemeSelect.Font = new Font("微软雅黑", 9.5F, FontStyle.Bold);
            this.lblThemeSelect.Size = new Size(76, 34);
            this.lblThemeSelect.TextAlign = ContentAlignment.MiddleLeft;
            this.lblThemeSelect.Margin = new Padding(0, 0, 4, 0);

            this.cmbThemes.Name = "cmbThemes";
            this.cmbThemes.Size = new Size(216, 34);
            this.cmbThemes.Radius = 6;
            this.cmbThemes.Margin = new Padding(0, 1, 8, 0);

            this.btnNewTheme.Name = "btnNewTheme";
            this.btnNewTheme.Text = "+ 新建主题";
            this.btnNewTheme.Type = AntdUI.TTypeMini.Primary;
            this.btnNewTheme.Size = new Size(96, 34);
            this.btnNewTheme.Radius = 6;
            this.btnNewTheme.Margin = new Padding(0, 1, 0, 0);
            this.btnNewTheme.Click += new System.EventHandler(this.btnNewTheme_Click);

            flowLeft.Controls.Add(this.lblThemeSelect);
            flowLeft.Controls.Add(this.cmbThemes);
            flowLeft.Controls.Add(this.btnNewTheme);

            var flowRight = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Tag = "theme_transparent",
                BackColor = Color.Transparent
            };

            StyleThemeActionButton(this.btnReset, "btnReset", "重置", AntdUI.TTypeMini.Default, 66);
            this.btnReset.Margin = new Padding(0, 1, 0, 0);
            this.btnReset.Click += new System.EventHandler(this.btnReset_Click);

            StyleThemeActionButton(this.btnImport, "btnImport", "导入", AntdUI.TTypeMini.Default, 66);
            this.btnImport.Click += new System.EventHandler(this.btnImport_Click);

            StyleThemeActionButton(this.btnExport, "btnExport", "导出", AntdUI.TTypeMini.Default, 66);
            this.btnExport.Click += new System.EventHandler(this.btnExport_Click);

            StyleThemeActionButton(this.btnDelete, "btnDelete", "删除", AntdUI.TTypeMini.Error, 66);
            this.btnDelete.Click += new System.EventHandler(this.btnDelete_Click);

            StyleThemeActionButton(this.btnApply, "btnApply", "应用", AntdUI.TTypeMini.Primary, 72);
            this.btnApply.Click += new System.EventHandler(this.btnApply_Click);

            StyleThemeActionButton(this.btnSave, "btnSave", "保存", AntdUI.TTypeMini.Success, 72);
            this.btnSave.Click += new System.EventHandler(this.btnSave_Click);

            flowRight.Controls.Add(this.btnReset);
            flowRight.Controls.Add(this.btnImport);
            flowRight.Controls.Add(this.btnExport);
            flowRight.Controls.Add(this.btnDelete);
            flowRight.Controls.Add(this.btnApply);
            flowRight.Controls.Add(this.btnSave);

            this._cardToolbar.Controls.Add(flowRight);
            this._cardToolbar.Controls.Add(flowLeft);

            // ==================== 主双栏区（左颜色配置 / 右实时预览） ====================
            var topGap = new Panel { Dock = DockStyle.Top, Height = 12, Tag = "theme_transparent", BackColor = Color.Transparent };

            this._splitContent.Dock = DockStyle.Fill;
            this._splitContent.ColumnCount = 2;
            this._splitContent.RowCount = 1;
            this._splitContent.Tag = "theme_transparent";
            this._splitContent.BackColor = Color.Transparent;
            this._splitContent.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55F));
            this._splitContent.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45F));
            this._splitContent.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            this._cardColors.Dock = DockStyle.Fill;
            this._cardColors.CornerRadius = 10;
            this._cardColors.Margin = new Padding(0, 0, 8, 0);
            this._cardColors.Padding = new Padding(12, 10, 12, 10);

            this.pnlColorConfig.Name = "pnlColorConfig";
            this.pnlColorConfig.AutoScroll = true;
            this.pnlColorConfig.Dock = DockStyle.Fill;
            this.pnlColorConfig.Padding = new Padding(8, 4, 12, 8);
            this.pnlColorConfig.Tag = "theme_transparent";
            this.pnlColorConfig.BackColor = Color.Transparent;
            this._cardColors.Controls.Add(this.pnlColorConfig);

            this._cardPreviewWrap.Dock = DockStyle.Fill;
            this._cardPreviewWrap.CornerRadius = 10;
            this._cardPreviewWrap.Margin = new Padding(8, 0, 0, 0);
            this._cardPreviewWrap.Padding = new Padding(14, 10, 14, 14);

            this.lblPreviewTitle.Name = "lblPreviewTitle";
            this.lblPreviewTitle.Text = "实时主题效果预览";
            this.lblPreviewTitle.Font = new Font("微软雅黑", 10F, FontStyle.Bold);
            this.lblPreviewTitle.Dock = DockStyle.Top;
            this.lblPreviewTitle.Height = 30;
            this.lblPreviewTitle.TextAlign = ContentAlignment.MiddleLeft;

            this.pnlPreview.Name = "pnlPreview";
            this.pnlPreview.BorderStyle = BorderStyle.None;
            this.pnlPreview.Dock = DockStyle.Fill;
            this.pnlPreview.Padding = new Padding(6);
            this.pnlPreview.Controls.Add(this.pnlPreviewSurface);
            this.pnlPreview.Controls.Add(this.lblPreviewText);
            this.pnlPreview.Controls.Add(this.btnPreview);

            this._cardPreviewWrap.Controls.Add(this.pnlPreview);
            this._cardPreviewWrap.Controls.Add(this.lblPreviewTitle);

            // 初始化 ColorPicker 默认值
            var defaultBlue = Color.FromArgb(22, 119, 255);
            this.cpBackground.Value = defaultBlue;
            this.cpSurface.Value = defaultBlue;
            this.cpSurfaceLight.Value = defaultBlue;
            this.cpInputBackground.Value = defaultBlue;
            this.cpTextPrimary.Value = defaultBlue;
            this.cpTextSecondary.Value = defaultBlue;
            this.cpBorder.Value = defaultBlue;
            this.cpPrimary.Value = defaultBlue;
            this.cpSuccess.Value = defaultBlue;
            this.cpWarning.Value = defaultBlue;
            this.cpError.Value = defaultBlue;
            this.cpAccentColor1.Value = defaultBlue;
            this.cpAccentColor2.Value = defaultBlue;
            this.cpAccentColor3.Value = defaultBlue;
            this.cpAccentColor4.Value = defaultBlue;
            this.cpBackActive.Value = defaultBlue;
            this.cpBackHover.Value = defaultBlue;
            this.cpFloatingDropZoneBackColor.Value = Color.FromArgb(70, 130, 180);
            this.cpFloatingDropZoneBackColorDrag.Value = Color.FromArgb(50, 100, 150);

            this._splitContent.Controls.Add(this._cardColors, 0, 0);
            this._splitContent.Controls.Add(this._cardPreviewWrap, 1, 0);

            this._canvas.Controls.Add(this._splitContent);
            this._canvas.Controls.Add(topGap);
            this._canvas.Controls.Add(this._cardToolbar);
            this.Controls.Add(this._canvas);

            this.pnlPreview.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.picIconFull)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.picIconEmpty)).EndInit();
            this.ResumeLayout(false);
        }

        private static void StyleThemeActionButton(AntdUI.Button btn, string name, string text, AntdUI.TTypeMini type, int width)
        {
            btn.Name = name;
            btn.Text = text;
            btn.Type = type;
            btn.Size = new Size(width, 32);
            btn.Radius = 6;
            btn.Font = new Font("微软雅黑", 8.75F);
            btn.Margin = new Padding(0, 1, 6, 0);
        }
    }
}
