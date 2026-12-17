using System.Drawing;
using System.Windows.Forms;

namespace WindowsFormsApp3.Forms.Controls.Settings
{
    partial class SettingsGeneralControl
    {
        private System.ComponentModel.IContainer components = null;

        private Panel _scrollCanvas;
        private CleanCardPanel _cardFormat;
        private CleanCardPanel _cardWindow;
        private CleanCardPanel _cardJson;

        // UI Controls（保持原有字段名供业务逻辑直接读写）
        private AntdUI.Input txtSeparator;
        private AntdUI.Label lblSeparator;
        private AntdUI.Input txtUnit;
        private AntdUI.Label lblUnit;
        private AntdUI.Label lblOpacity;
        private AntdUI.Slider sliderOpacity;
        private AntdUI.Label lblHotkey;
        private AntdUI.Input txtHotkey;
        private AntdUI.Checkbox chkRenameNotification;
        private AntdUI.Label lblAutoSaveSeconds;
        private System.Windows.Forms.NumericUpDown numAutoSaveSeconds;
        private AntdUI.Checkbox chkEnableDailyJson;
        private AntdUI.Checkbox chkAlwaysOutputBothLayoutCounts;
        private AntdUI.Checkbox chkSwapWidthHeightForDisplay;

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
            this._scrollCanvas = new Panel();
            this._cardFormat = new CleanCardPanel();
            this._cardWindow = new CleanCardPanel();
            this._cardJson = new CleanCardPanel();

            this.txtSeparator = new AntdUI.Input();
            this.lblSeparator = new AntdUI.Label();
            this.txtUnit = new AntdUI.Input();
            this.lblUnit = new AntdUI.Label();
            this.lblOpacity = new AntdUI.Label();
            this.sliderOpacity = new AntdUI.Slider();
            this.lblHotkey = new AntdUI.Label();
            this.txtHotkey = new AntdUI.Input();
            this.chkRenameNotification = new AntdUI.Checkbox();
            this.lblAutoSaveSeconds = new AntdUI.Label();
            this.numAutoSaveSeconds = new NumericUpDown();
            this.chkEnableDailyJson = new AntdUI.Checkbox();
            this.chkAlwaysOutputBothLayoutCounts = new AntdUI.Checkbox();
            this.chkSwapWidthHeightForDisplay = new AntdUI.Checkbox();

            ((System.ComponentModel.ISupportInitialize)(this.numAutoSaveSeconds)).BeginInit();
            this.SuspendLayout();

            this.Tag = "theme_background";
            this.BackColor = Color.FromArgb(243, 245, 248);
            this.Name = "SettingsGeneralControl";
            this.Size = new Size(1000, 600);

            this._scrollCanvas.Dock = DockStyle.Fill;
            this._scrollCanvas.AutoScroll = true;
            this._scrollCanvas.Padding = new Padding(18, 14, 18, 18);
            this._scrollCanvas.Tag = "theme_background";
            this._scrollCanvas.BackColor = Color.FromArgb(243, 245, 248);

            // ==================== 卡片1：命名格式与尺寸显示 ====================
            this._cardFormat.Dock = DockStyle.Top;
            this._cardFormat.Height = 198;
            this._cardFormat.Padding = new Padding(18, 14, 18, 14);
            this._cardFormat.CornerRadius = 10;

            var lblFormatHeader = CreateCardHeader("命名格式与尺寸显示", "字段拼接分隔符、默认尺寸单位及宽高呈现习惯");
            lblFormatHeader.Dock = DockStyle.Top;

            var tlpInputs = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 68,
                ColumnCount = 3,
                RowCount = 2,
                Tag = "theme_transparent",
                BackColor = Color.Transparent,
                Margin = new Padding(0, 8, 0, 8)
            };
            tlpInputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
            tlpInputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
            tlpInputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34F));
            tlpInputs.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            tlpInputs.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));

            this.lblSeparator.Text = "命名字段分隔符";
            this.lblSeparator.Font = new Font("微软雅黑", 8.75F, FontStyle.Bold);
            this.lblSeparator.Dock = DockStyle.Fill;
            this.lblSeparator.TextAlign = ContentAlignment.BottomLeft;

            this.lblUnit.Text = "默认尺寸单位";
            this.lblUnit.Font = new Font("微软雅黑", 8.75F, FontStyle.Bold);
            this.lblUnit.Dock = DockStyle.Fill;
            this.lblUnit.TextAlign = ContentAlignment.BottomLeft;
            this.lblUnit.Margin = new Padding(12, 0, 0, 0);

            this.lblHotkey.Text = "最小化快捷键";
            this.lblHotkey.Font = new Font("微软雅黑", 8.75F, FontStyle.Bold);
            this.lblHotkey.Dock = DockStyle.Fill;
            this.lblHotkey.TextAlign = ContentAlignment.BottomLeft;
            this.lblHotkey.Margin = new Padding(12, 0, 0, 0);

            this.txtSeparator.Name = "txtSeparator";
            this.txtSeparator.PlaceholderText = "例如 _";
            this.txtSeparator.Radius = 6;
            this.txtSeparator.Dock = DockStyle.Fill;
            this.txtSeparator.Margin = new Padding(0, 4, 12, 4);

            this.txtUnit.Name = "txtUnit";
            this.txtUnit.PlaceholderText = "mm";
            this.txtUnit.Radius = 6;
            this.txtUnit.Dock = DockStyle.Fill;
            this.txtUnit.Margin = new Padding(12, 4, 12, 4);

            this.txtHotkey.Name = "txtHotkey";
            this.txtHotkey.PlaceholderText = "例如 Ctrl+S";
            this.txtHotkey.Radius = 6;
            this.txtHotkey.Dock = DockStyle.Fill;
            this.txtHotkey.Margin = new Padding(12, 4, 0, 4);

            tlpInputs.Controls.Add(this.lblSeparator, 0, 0);
            tlpInputs.Controls.Add(this.lblUnit, 1, 0);
            tlpInputs.Controls.Add(this.lblHotkey, 2, 0);
            tlpInputs.Controls.Add(this.txtSeparator, 0, 1);
            tlpInputs.Controls.Add(this.txtUnit, 1, 1);
            tlpInputs.Controls.Add(this.txtHotkey, 2, 1);

            var tlpSwitches = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Tag = "theme_transparent",
                BackColor = Color.Transparent,
                Padding = new Padding(0, 8, 0, 0)
            };
            tlpSwitches.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            tlpSwitches.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));

            this.chkSwapWidthHeightForDisplay.Name = "chkSwapWidthHeightForDisplay";
            this.chkSwapWidthHeightForDisplay.Text = "尺寸显示时大数在前（宽×长）";
            this.chkSwapWidthHeightForDisplay.Font = new Font("微软雅黑", 9F);
            this.chkSwapWidthHeightForDisplay.Dock = DockStyle.Fill;

            this.chkAlwaysOutputBothLayoutCounts.Name = "chkAlwaysOutputBothLayoutCounts";
            this.chkAlwaysOutputBothLayoutCounts.Text = "同时输出排版模式布局数";
            this.chkAlwaysOutputBothLayoutCounts.Font = new Font("微软雅黑", 9F);
            this.chkAlwaysOutputBothLayoutCounts.Dock = DockStyle.Fill;

            tlpSwitches.Controls.Add(this.chkSwapWidthHeightForDisplay, 0, 0);
            tlpSwitches.Controls.Add(this.chkAlwaysOutputBothLayoutCounts, 1, 0);

            this._cardFormat.Controls.Add(tlpSwitches);
            this._cardFormat.Controls.Add(tlpInputs);
            this._cardFormat.Controls.Add(lblFormatHeader);

            // ==================== 底部双栏卡片（窗口交互 + 当日JSON） ====================
            var tlpBottom = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 192,
                ColumnCount = 2,
                RowCount = 1,
                Tag = "theme_transparent",
                BackColor = Color.Transparent,
                Margin = new Padding(0)
            };
            tlpBottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            tlpBottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));

            // 卡片2：窗口交互与通知
            this._cardWindow.Dock = DockStyle.Fill;
            this._cardWindow.Margin = new Padding(0, 0, 8, 0);
            this._cardWindow.Padding = new Padding(18, 14, 18, 14);
            this._cardWindow.CornerRadius = 10;

            var lblWinHeader = CreateCardHeader("窗口交互与通知", "主窗体透明度调节与批量重命名提醒");
            lblWinHeader.Dock = DockStyle.Top;

            var pnlWinBody = new Panel
            {
                Dock = DockStyle.Fill,
                Tag = "theme_transparent",
                BackColor = Color.Transparent,
                Padding = new Padding(0, 10, 0, 0)
            };

            this.lblOpacity.Name = "lblOpacity";
            this.lblOpacity.Text = "窗口透明度:";
            this.lblOpacity.Font = new Font("微软雅黑", 9F);
            this.lblOpacity.Dock = DockStyle.Top;
            this.lblOpacity.Height = 24;

            this.sliderOpacity.Name = "sliderOpacity";
            this.sliderOpacity.ShowValue = true;
            this.sliderOpacity.Value = 100;
            this.sliderOpacity.Dock = DockStyle.Top;
            this.sliderOpacity.Height = 36;

            this.chkRenameNotification.Name = "chkRenameNotification";
            this.chkRenameNotification.Text = "重命名完成后显示通知";
            this.chkRenameNotification.Font = new Font("微软雅黑", 9F);
            this.chkRenameNotification.Dock = DockStyle.Top;
            this.chkRenameNotification.Height = 36;

            pnlWinBody.Controls.Add(this.chkRenameNotification);
            pnlWinBody.Controls.Add(this.sliderOpacity);
            pnlWinBody.Controls.Add(this.lblOpacity);

            this._cardWindow.Controls.Add(pnlWinBody);
            this._cardWindow.Controls.Add(lblWinHeader);

            // 卡片3：当日 JSON 档案与自动保存
            this._cardJson.Dock = DockStyle.Fill;
            this._cardJson.Margin = new Padding(8, 0, 0, 0);
            this._cardJson.Padding = new Padding(18, 14, 18, 14);
            this._cardJson.CornerRadius = 10;

            var lblJsonHeader = CreateCardHeader("当日 JSON 档案与自动保存", "关闭自动创建时，下方定时保存将自动禁用");
            lblJsonHeader.Dock = DockStyle.Top;

            var pnlJsonBody = new Panel
            {
                Dock = DockStyle.Fill,
                Tag = "theme_transparent",
                BackColor = Color.Transparent,
                Padding = new Padding(0, 10, 0, 0)
            };

            this.chkEnableDailyJson.Name = "chkEnableDailyJson";
            this.chkEnableDailyJson.Text = "启用当日JSON自动创建/加载";
            this.chkEnableDailyJson.Font = new Font("微软雅黑", 9F);
            this.chkEnableDailyJson.Dock = DockStyle.Top;
            this.chkEnableDailyJson.Height = 36;

            var pnlAutoSaveRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 42,
                WrapContents = false,
                Tag = "theme_transparent",
                BackColor = Color.Transparent,
                Padding = new Padding(0, 8, 0, 0)
            };

            this.lblAutoSaveSeconds.Name = "lblAutoSaveSeconds";
            this.lblAutoSaveSeconds.Text = "自动保存频率(秒):";
            this.lblAutoSaveSeconds.Font = new Font("微软雅黑", 9F);
            this.lblAutoSaveSeconds.Size = new Size(130, 28);
            this.lblAutoSaveSeconds.TextAlign = ContentAlignment.MiddleLeft;

            this.numAutoSaveSeconds.Name = "numAutoSaveSeconds";
            this.numAutoSaveSeconds.Minimum = new decimal(new int[] { 10, 0, 0, 0 });
            this.numAutoSaveSeconds.Maximum = new decimal(new int[] { 3600, 0, 0, 0 });
            this.numAutoSaveSeconds.Value = new decimal(new int[] { 60, 0, 0, 0 });
            this.numAutoSaveSeconds.Size = new Size(100, 26);
            this.numAutoSaveSeconds.Font = new Font("微软雅黑", 9F);
            this.numAutoSaveSeconds.Margin = new Padding(6, 2, 0, 0);

            pnlAutoSaveRow.Controls.Add(this.lblAutoSaveSeconds);
            pnlAutoSaveRow.Controls.Add(this.numAutoSaveSeconds);

            pnlJsonBody.Controls.Add(pnlAutoSaveRow);
            pnlJsonBody.Controls.Add(this.chkEnableDailyJson);

            this._cardJson.Controls.Add(pnlJsonBody);
            this._cardJson.Controls.Add(lblJsonHeader);

            tlpBottom.Controls.Add(this._cardWindow, 0, 0);
            tlpBottom.Controls.Add(this._cardJson, 1, 0);

            var gap = new Panel
            {
                Dock = DockStyle.Top,
                Height = 14,
                Tag = "theme_transparent",
                BackColor = Color.Transparent
            };

            this._scrollCanvas.Controls.Add(tlpBottom);
            this._scrollCanvas.Controls.Add(gap);
            this._scrollCanvas.Controls.Add(this._cardFormat);
            this.Controls.Add(this._scrollCanvas);

            ((System.ComponentModel.ISupportInitialize)(this.numAutoSaveSeconds)).EndInit();
            this.ResumeLayout(false);
        }

        private static Panel CreateCardHeader(string title, string subtitle)
        {
            var header = new Panel
            {
                Height = 42,
                Tag = "theme_transparent",
                BackColor = Color.Transparent
            };
            header.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(238, 242, 246), 1))
                {
                    e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
                }
            };

            var lblTitle = new AntdUI.Label
            {
                Text = title,
                Font = new Font("微软雅黑", 10F, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 23, 42),
                Dock = DockStyle.Top,
                Height = 22
            };
            var lblSub = new AntdUI.Label
            {
                Text = subtitle,
                Font = new Font("微软雅黑", 8F),
                ForeColor = Color.FromArgb(100, 116, 139),
                Tag = "custom_muted",
                Dock = DockStyle.Fill
            };

            header.Controls.Add(lblSub);
            header.Controls.Add(lblTitle);
            return header;
        }
    }
}
