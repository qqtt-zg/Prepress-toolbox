using System.Drawing;
using System.Windows.Forms;

namespace WindowsFormsApp3.Forms.Controls.Settings
{
    partial class SettingsRegexControl
    {
        private System.ComponentModel.IContainer components = null;

        private Panel _canvas;
        private CleanCardPanel _cardRules;
        private DataGridView dgvRegex;
        private AntdUI.Label lblName;
        private AntdUI.Input txtName;
        private AntdUI.Label lblPattern;
        private AntdUI.Input txtPattern;
        private AntdUI.Button btnAdd;
        private AntdUI.Button btnDelete;

        private CleanCardPanel grpTest;
        private AntdUI.Label lblTestInput;
        private AntdUI.Input txtTestInput;
        private AntdUI.Button btnTest;
        private AntdUI.Input txtTestResult;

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
            this._cardRules = new CleanCardPanel();
            this.dgvRegex = new DataGridView();
            this.lblName = new AntdUI.Label();
            this.txtName = new AntdUI.Input();
            this.lblPattern = new AntdUI.Label();
            this.txtPattern = new AntdUI.Input();
            this.btnAdd = new AntdUI.Button();
            this.btnDelete = new AntdUI.Button();
            this.grpTest = new CleanCardPanel();
            this.lblTestInput = new AntdUI.Label();
            this.txtTestInput = new AntdUI.Input();
            this.btnTest = new AntdUI.Button();
            this.txtTestResult = new AntdUI.Input();

            ((System.ComponentModel.ISupportInitialize)(this.dgvRegex)).BeginInit();
            this.grpTest.SuspendLayout();
            this.SuspendLayout();

            this.Tag = "theme_background";
            this.BackColor = Color.FromArgb(243, 245, 248);
            this.Name = "SettingsRegexControl";
            this.Size = new Size(1000, 560);

            this._canvas.Dock = DockStyle.Fill;
            this._canvas.Padding = new Padding(18, 14, 18, 16);
            this._canvas.Tag = "theme_background";
            this._canvas.BackColor = Color.FromArgb(243, 245, 248);

            // ==================== 卡片1：正则提取规则库 ====================
            this._cardRules.Dock = DockStyle.Fill;
            this._cardRules.Padding = new Padding(16, 12, 16, 12);
            this._cardRules.CornerRadius = 10;

            var tlpRulesTop = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 44,
                ColumnCount = 7,
                RowCount = 1,
                Tag = "theme_transparent",
                BackColor = Color.Transparent
            };
            tlpRulesTop.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            tlpRulesTop.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 48F));
            tlpRulesTop.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            tlpRulesTop.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 60F));
            tlpRulesTop.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            tlpRulesTop.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 78F));
            tlpRulesTop.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 72F));

            var lblRulesTitle = new AntdUI.Label
            {
                Text = "正则提取规则库",
                Font = new Font("微软雅黑", 10F, FontStyle.Bold),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };

            this.lblName.Name = "lblName";
            this.lblName.Text = "名称:";
            this.lblName.Font = new Font("微软雅黑", 8.75F);
            this.lblName.Dock = DockStyle.Fill;
            this.lblName.TextAlign = ContentAlignment.MiddleRight;

            this.txtName.Name = "txtName";
            this.txtName.PlaceholderText = "规则名称";
            this.txtName.Radius = 6;
            this.txtName.Dock = DockStyle.Fill;
            this.txtName.Margin = new Padding(4, 5, 6, 5);

            this.lblPattern.Name = "lblPattern";
            this.lblPattern.Text = "表达式:";
            this.lblPattern.Font = new Font("微软雅黑", 8.75F);
            this.lblPattern.Dock = DockStyle.Fill;
            this.lblPattern.TextAlign = ContentAlignment.MiddleRight;

            this.txtPattern.Name = "txtPattern";
            this.txtPattern.PlaceholderText = "输入正则表达式（如 HYS\\d{6}）";
            this.txtPattern.Radius = 6;
            this.txtPattern.Dock = DockStyle.Fill;
            this.txtPattern.Margin = new Padding(4, 5, 8, 5);

            this.btnAdd.Name = "btnAdd";
            this.btnAdd.Text = "+ 添加";
            this.btnAdd.Type = AntdUI.TTypeMini.Primary;
            this.btnAdd.Radius = 6;
            this.btnAdd.Dock = DockStyle.Fill;
            this.btnAdd.Margin = new Padding(0, 5, 6, 5);
            this.btnAdd.Click += new System.EventHandler(this.BtnAdd_Click);

            this.btnDelete.Name = "btnDelete";
            this.btnDelete.Text = "删除";
            this.btnDelete.Type = AntdUI.TTypeMini.Error;
            this.btnDelete.Radius = 6;
            this.btnDelete.Dock = DockStyle.Fill;
            this.btnDelete.Margin = new Padding(0, 5, 0, 5);
            this.btnDelete.Click += new System.EventHandler(this.BtnDelete_Click);

            tlpRulesTop.Controls.Add(lblRulesTitle, 0, 0);
            tlpRulesTop.Controls.Add(this.lblName, 1, 0);
            tlpRulesTop.Controls.Add(this.txtName, 2, 0);
            tlpRulesTop.Controls.Add(this.lblPattern, 3, 0);
            tlpRulesTop.Controls.Add(this.txtPattern, 4, 0);
            tlpRulesTop.Controls.Add(this.btnAdd, 5, 0);
            tlpRulesTop.Controls.Add(this.btnDelete, 6, 0);

            var gridWrap = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(0, 8, 0, 0),
                Tag = "theme_transparent",
                BackColor = Color.Transparent
            };

            DataGridViewCellStyle headerStyle = new DataGridViewCellStyle
            {
                Alignment = DataGridViewContentAlignment.MiddleLeft,
                BackColor = Color.FromArgb(248, 250, 252),
                Font = new Font("微软雅黑", 9F, FontStyle.Bold),
                ForeColor = Color.FromArgb(71, 85, 105),
                Padding = new Padding(8, 0, 8, 0)
            };

            this.dgvRegex.AllowUserToAddRows = false;
            this.dgvRegex.BackgroundColor = Color.White;
            this.dgvRegex.BorderStyle = BorderStyle.None;
            this.dgvRegex.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            this.dgvRegex.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            this.dgvRegex.ColumnHeadersDefaultCellStyle = headerStyle;
            this.dgvRegex.ColumnHeadersHeight = 36;
            this.dgvRegex.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            this.dgvRegex.Dock = DockStyle.Fill;
            this.dgvRegex.EnableHeadersVisualStyles = false;
            this.dgvRegex.GridColor = Color.FromArgb(238, 242, 246);
            this.dgvRegex.MultiSelect = false;
            this.dgvRegex.Name = "dgvRegex";
            this.dgvRegex.ReadOnly = true;
            this.dgvRegex.RowHeadersVisible = false;
            this.dgvRegex.RowTemplate.Height = 32;
            this.dgvRegex.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            this.dgvRegex.Font = new Font("微软雅黑", 9F);
            this.dgvRegex.DefaultCellStyle.Padding = new Padding(8, 0, 8, 0);
            this.dgvRegex.DefaultCellStyle.SelectionBackColor = Color.FromArgb(239, 246, 255);
            this.dgvRegex.DefaultCellStyle.SelectionForeColor = Color.FromArgb(15, 23, 42);
            this.dgvRegex.SelectionChanged += new System.EventHandler(this.DgvRegex_SelectionChanged);

            gridWrap.Controls.Add(this.dgvRegex);
            this._cardRules.Controls.Add(gridWrap);
            this._cardRules.Controls.Add(tlpRulesTop);

            // ==================== 卡片2：实时测试验证区 ====================
            this.grpTest.Name = "grpTest";
            this.grpTest.Dock = DockStyle.Bottom;
            this.grpTest.Height = 132;
            this.grpTest.Padding = new Padding(16, 12, 16, 12);
            this.grpTest.CornerRadius = 10;
            this.grpTest.BorderColor = Color.FromArgb(219, 234, 254);
            this.grpTest.BackColor = Color.FromArgb(250, 252, 255);

            var lblTestHeader = new AntdUI.Label
            {
                Text = "实时测试验证区（选中上方某条规则或直接输入表达式，即刻验证提取结果）",
                Font = new Font("微软雅黑", 9.25F, FontStyle.Bold),
                Dock = DockStyle.Top,
                Height = 26
            };

            var tlpTest = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 2,
                Tag = "theme_transparent",
                BackColor = Color.Transparent,
                Padding = new Padding(0, 6, 0, 0)
            };
            tlpTest.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 78F));
            tlpTest.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tlpTest.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));
            tlpTest.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            tlpTest.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));

            this.lblTestInput.Name = "lblTestInput";
            this.lblTestInput.Text = "测试文本:";
            this.lblTestInput.Font = new Font("微软雅黑", 8.75F);
            this.lblTestInput.Dock = DockStyle.Fill;
            this.lblTestInput.TextAlign = ContentAlignment.MiddleLeft;

            this.txtTestInput.Name = "txtTestInput";
            this.txtTestInput.PlaceholderText = "输入要测试的字符串，例如：690 HYS000165 100张 YT-051";
            this.txtTestInput.Radius = 6;
            this.txtTestInput.Dock = DockStyle.Fill;
            this.txtTestInput.Margin = new Padding(4, 3, 8, 3);

            this.btnTest.Name = "btnTest";
            this.btnTest.Text = "运行测试";
            this.btnTest.Type = AntdUI.TTypeMini.Primary;
            this.btnTest.Radius = 6;
            this.btnTest.Dock = DockStyle.Fill;
            this.btnTest.Margin = new Padding(0, 3, 0, 3);
            this.btnTest.Click += new System.EventHandler(this.BtnTest_Click);

            var lblResultCaption = new AntdUI.Label
            {
                Text = "匹配结果:",
                Font = new Font("微软雅黑", 8.75F),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };

            this.txtTestResult.Name = "txtTestResult";
            this.txtTestResult.ReadOnly = true;
            this.txtTestResult.PlaceholderText = "匹配结果将显示在这里";
            this.txtTestResult.Radius = 6;
            this.txtTestResult.Dock = DockStyle.Fill;
            this.txtTestResult.Margin = new Padding(4, 3, 0, 3);

            tlpTest.Controls.Add(this.lblTestInput, 0, 0);
            tlpTest.Controls.Add(this.txtTestInput, 1, 0);
            tlpTest.Controls.Add(this.btnTest, 2, 0);
            tlpTest.Controls.Add(lblResultCaption, 0, 1);
            tlpTest.Controls.Add(this.txtTestResult, 1, 1);
            tlpTest.SetColumnSpan(this.txtTestResult, 2);

            this.grpTest.Controls.Add(tlpTest);
            this.grpTest.Controls.Add(lblTestHeader);

            var gap = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 12,
                Tag = "theme_transparent",
                BackColor = Color.Transparent
            };

            this._canvas.Controls.Add(this._cardRules);
            this._canvas.Controls.Add(gap);
            this._canvas.Controls.Add(this.grpTest);
            this.Controls.Add(this._canvas);

            ((System.ComponentModel.ISupportInitialize)(this.dgvRegex)).EndInit();
            this.grpTest.ResumeLayout(false);
            this.ResumeLayout(false);
        }
    }
}
