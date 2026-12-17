using System.Drawing;
using System.Windows.Forms;

namespace WindowsFormsApp3.Forms.Controls.Settings
{
    partial class SettingsFontTextControl
    {
        private System.ComponentModel.IContainer components = null;

        private Panel _canvas;
        private TableLayoutPanel _splitLayout;
        private CleanCardPanel _cardFontPreview;
        private CleanCardPanel _pdfPreviewFrame;

        // 文字项管理控件（保持原有字段名）
        private CleanCardPanel grpTextSettings;
        private FlowLayoutPanel pnlTextItems;
        private AntdUI.Input txtComboPreview;

        // 字体选择控件（保持原有字段名）
        private AntdUI.Label lblFontFamily;
        private AntdUI.Select cmbFontFamily;
        private AntdUI.Button btnReloadFonts;
        private AntdUI.Input txtFontPreview;
        private AntdUI.Label lblPreviewHint;
        private PictureBox picPdfPreview;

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
            this._splitLayout = new TableLayoutPanel();
            this._cardFontPreview = new CleanCardPanel();
            this._pdfPreviewFrame = new CleanCardPanel();

            this.grpTextSettings = new CleanCardPanel();
            this.pnlTextItems = new FlowLayoutPanel();
            this.txtComboPreview = new AntdUI.Input();
            this.lblFontFamily = new AntdUI.Label();
            this.cmbFontFamily = new AntdUI.Select();
            this.btnReloadFonts = new AntdUI.Button();
            this.txtFontPreview = new AntdUI.Input();
            this.lblPreviewHint = new AntdUI.Label();
            this.picPdfPreview = new PictureBox();

            this.grpTextSettings.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.picPdfPreview)).BeginInit();
            this.SuspendLayout();

            this.Tag = "theme_background";
            this.BackColor = Color.FromArgb(243, 245, 248);
            this.Name = "SettingsFontTextControl";
            this.Size = new Size(1000, 600);

            this._canvas.Dock = DockStyle.Fill;
            this._canvas.Padding = new Padding(16, 12, 16, 14);
            this._canvas.Tag = "theme_background";
            this._canvas.BackColor = Color.FromArgb(243, 245, 248);

            this._splitLayout.Dock = DockStyle.Fill;
            this._splitLayout.ColumnCount = 2;
            this._splitLayout.RowCount = 1;
            this._splitLayout.Tag = "theme_transparent";
            this._splitLayout.BackColor = Color.Transparent;
            this._splitLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            this._splitLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            this._splitLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            // ==================== 左卡片：标识页字体与 PDF 实时渲染 ====================
            this._cardFontPreview.Dock = DockStyle.Fill;
            this._cardFontPreview.Margin = new Padding(0, 0, 8, 0);
            this._cardFontPreview.Padding = new Padding(16, 12, 16, 14);
            this._cardFontPreview.CornerRadius = 10;

            var lblLeftTitle = new AntdUI.Label
            {
                Text = "标识页字体与 PDF 渲染效果预览",
                Font = new Font("微软雅黑", 10F, FontStyle.Bold),
                Dock = DockStyle.Top,
                Height = 28
            };

            var tlpFontSelect = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 40,
                ColumnCount = 3,
                RowCount = 1,
                Tag = "theme_transparent",
                BackColor = Color.Transparent,
                Padding = new Padding(0, 4, 0, 4)
            };
            tlpFontSelect.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88F));
            tlpFontSelect.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tlpFontSelect.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96F));

            this.lblFontFamily.Name = "lblFontFamily";
            this.lblFontFamily.Text = "标识页字体:";
            this.lblFontFamily.Font = new Font("微软雅黑", 8.75F);
            this.lblFontFamily.Dock = DockStyle.Fill;
            this.lblFontFamily.TextAlign = ContentAlignment.MiddleLeft;

            this.cmbFontFamily.Name = "cmbFontFamily";
            this.cmbFontFamily.MaxCount = 24;
            this.cmbFontFamily.Radius = 6;
            this.cmbFontFamily.Dock = DockStyle.Fill;
            this.cmbFontFamily.Margin = new Padding(0, 0, 8, 0);
            this.cmbFontFamily.SelectedIndexChanged += new AntdUI.IntEventHandler(this.CmbFontFamily_SelectedIndexChanged);

            this.btnReloadFonts.Name = "btnReloadFonts";
            this.btnReloadFonts.Text = "重新加载";
            this.btnReloadFonts.Radius = 6;
            this.btnReloadFonts.Dock = DockStyle.Fill;
            this.btnReloadFonts.Click += new System.EventHandler(this.BtnReloadFonts_Click);

            tlpFontSelect.Controls.Add(this.lblFontFamily, 0, 0);
            tlpFontSelect.Controls.Add(this.cmbFontFamily, 1, 0);
            tlpFontSelect.Controls.Add(this.btnReloadFonts, 2, 0);

            this.lblPreviewHint.Name = "lblPreviewHint";
            this.lblPreviewHint.Text = "输入测试文本，下方实时显示实际 PDF 渲染效果：";
            this.lblPreviewHint.Font = new Font("微软雅黑", 8.25F);
            this.lblPreviewHint.Tag = "custom_muted";
            this.lblPreviewHint.ForeColor = Color.FromArgb(100, 116, 139);
            this.lblPreviewHint.Dock = DockStyle.Top;
            this.lblPreviewHint.Height = 26;

            this.txtFontPreview.Name = "txtFontPreview";
            this.txtFontPreview.Multiline = true;
            this.txtFontPreview.PlaceholderText = "在此输入测试文本...";
            this.txtFontPreview.Text = "字体预览: 中文测试 ABC 123";
            this.txtFontPreview.Radius = 6;
            this.txtFontPreview.Dock = DockStyle.Top;
            this.txtFontPreview.Height = 80;
            this.txtFontPreview.TextChanged += new System.EventHandler(this.TxtFontPreview_TextChanged);

            var previewGap = new Panel { Dock = DockStyle.Top, Height = 10, Tag = "theme_transparent", BackColor = Color.Transparent };

            this._pdfPreviewFrame.Dock = DockStyle.Fill;
            this._pdfPreviewFrame.CornerRadius = 8;
            this._pdfPreviewFrame.Padding = new Padding(8);

            this.picPdfPreview.Name = "picPdfPreview";
            this.picPdfPreview.BorderStyle = BorderStyle.None;
            this.picPdfPreview.Dock = DockStyle.Fill;
            this.picPdfPreview.SizeMode = PictureBoxSizeMode.Zoom;
            this.picPdfPreview.BackColor = Color.White;

            this._pdfPreviewFrame.Controls.Add(this.picPdfPreview);

            this._cardFontPreview.Controls.Add(this._pdfPreviewFrame);
            this._cardFontPreview.Controls.Add(previewGap);
            this._cardFontPreview.Controls.Add(this.txtFontPreview);
            this._cardFontPreview.Controls.Add(this.lblPreviewHint);
            this._cardFontPreview.Controls.Add(tlpFontSelect);
            this._cardFontPreview.Controls.Add(lblLeftTitle);

            // ==================== 右卡片：标识文字项勾选与拖拽排序 ====================
            this.grpTextSettings.Name = "grpTextSettings";
            this.grpTextSettings.Dock = DockStyle.Fill;
            this.grpTextSettings.Margin = new Padding(8, 0, 0, 0);
            this.grpTextSettings.Padding = new Padding(16, 12, 16, 14);
            this.grpTextSettings.CornerRadius = 10;

            var lblRightTitle = new AntdUI.Label
            {
                Text = "标识文字项勾选与排序（按住 ☰ 拖动调顺序）",
                Font = new Font("微软雅黑", 10F, FontStyle.Bold),
                Dock = DockStyle.Top,
                Height = 28
            };

            this.pnlTextItems.Name = "pnlTextItems";
            this.pnlTextItems.AllowDrop = true;
            this.pnlTextItems.AutoScroll = true;
            this.pnlTextItems.BorderStyle = BorderStyle.None;
            this.pnlTextItems.FlowDirection = FlowDirection.TopDown;
            this.pnlTextItems.WrapContents = false;
            this.pnlTextItems.Dock = DockStyle.Fill;
            this.pnlTextItems.Tag = "theme_transparent";
            this.pnlTextItems.BackColor = Color.Transparent;
            this.pnlTextItems.Padding = new Padding(0, 6, 0, 6);

            var comboWrap = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 114,
                Padding = new Padding(0, 8, 0, 0),
                Tag = "theme_transparent",
                BackColor = Color.Transparent
            };

            var lblComboTitle = new AntdUI.Label
            {
                Text = "组合输出实时预览:",
                Font = new Font("微软雅黑", 8.5F, FontStyle.Bold),
                Dock = DockStyle.Top,
                Height = 22
            };

            this.txtComboPreview.Name = "txtComboPreview";
            this.txtComboPreview.Multiline = true;
            this.txtComboPreview.ReadOnly = true;
            this.txtComboPreview.Radius = 6;
            this.txtComboPreview.Dock = DockStyle.Fill;

            comboWrap.Controls.Add(this.txtComboPreview);
            comboWrap.Controls.Add(lblComboTitle);

            this.grpTextSettings.Controls.Add(this.pnlTextItems);
            this.grpTextSettings.Controls.Add(comboWrap);
            this.grpTextSettings.Controls.Add(lblRightTitle);

            this._splitLayout.Controls.Add(this._cardFontPreview, 0, 0);
            this._splitLayout.Controls.Add(this.grpTextSettings, 1, 0);

            this._canvas.Controls.Add(this._splitLayout);
            this.Controls.Add(this._canvas);

            this.grpTextSettings.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.picPdfPreview)).EndInit();
            this.ResumeLayout(false);
        }
    }
}
