using System.Drawing;
using System.Windows.Forms;

namespace WindowsFormsApp3.Forms.Controls.Settings
{
    partial class SettingsPathControl
    {
        private System.ComponentModel.IContainer components = null;

        private Panel _canvas;
        private CleanCardPanel _cardPaths;
        private DataGridView dgvExportPaths;
        private AntdUI.Button btnAdd;
        private AntdUI.Button btnDelete;
        private AntdUI.Button btnMoveUp;
        private AntdUI.Button btnMoveDown;
        private AntdUI.Label lblStatus;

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
            this._cardPaths = new CleanCardPanel();
            this.dgvExportPaths = new DataGridView();
            this.btnAdd = new AntdUI.Button();
            this.btnDelete = new AntdUI.Button();
            this.btnMoveUp = new AntdUI.Button();
            this.btnMoveDown = new AntdUI.Button();
            this.lblStatus = new AntdUI.Label();

            ((System.ComponentModel.ISupportInitialize)(this.dgvExportPaths)).BeginInit();
            this.SuspendLayout();

            this.Tag = "theme_background";
            this.BackColor = Color.FromArgb(243, 245, 248);
            this.Name = "SettingsPathControl";
            this.Size = new Size(1000, 520);

            this._canvas.Dock = DockStyle.Fill;
            this._canvas.Padding = new Padding(18, 14, 18, 16);
            this._canvas.Tag = "theme_background";
            this._canvas.BackColor = Color.FromArgb(243, 245, 248);

            this._cardPaths.Dock = DockStyle.Fill;
            this._cardPaths.Padding = new Padding(16, 12, 16, 12);
            this._cardPaths.CornerRadius = 10;

            // 顶部标题与操作栏
            var headerPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 44,
                Tag = "theme_transparent",
                BackColor = Color.Transparent
            };

            var lblTitle = new AntdUI.Label
            {
                Text = "导出路径列表",
                Font = new Font("微软雅黑", 10F, FontStyle.Bold),
                Dock = DockStyle.Left,
                Width = 110,
                TextAlign = ContentAlignment.MiddleLeft
            };

            this.lblStatus.Name = "lblStatus";
            this.lblStatus.Text = "路径状态...";
            this.lblStatus.Font = new Font("微软雅黑", 8.5F);
            this.lblStatus.Tag = "custom_muted";
            this.lblStatus.ForeColor = Color.FromArgb(100, 116, 139);
            this.lblStatus.Dock = DockStyle.Fill;
            this.lblStatus.TextAlign = ContentAlignment.MiddleLeft;

            var flowActions = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                Width = 380,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Tag = "theme_transparent",
                BackColor = Color.Transparent,
                Padding = new Padding(0, 4, 0, 0)
            };

            this.btnDelete.Name = "btnDelete";
            this.btnDelete.Size = new Size(88, 32);
            this.btnDelete.Text = "删除选中";
            this.btnDelete.Type = AntdUI.TTypeMini.Error;
            this.btnDelete.Radius = 6;
            this.btnDelete.Margin = new Padding(0);
            this.btnDelete.Click += new System.EventHandler(this.BtnDelete_Click);

            this.btnMoveDown.Name = "btnMoveDown";
            this.btnMoveDown.Size = new Size(72, 32);
            this.btnMoveDown.Text = "↓ 下移";
            this.btnMoveDown.Radius = 6;
            this.btnMoveDown.Margin = new Padding(0, 0, 6, 0);
            this.btnMoveDown.Click += new System.EventHandler(this.BtnMoveDown_Click);

            this.btnMoveUp.Name = "btnMoveUp";
            this.btnMoveUp.Size = new Size(72, 32);
            this.btnMoveUp.Text = "↑ 上移";
            this.btnMoveUp.Radius = 6;
            this.btnMoveUp.Margin = new Padding(0, 0, 6, 0);
            this.btnMoveUp.Click += new System.EventHandler(this.BtnMoveUp_Click);

            this.btnAdd.Name = "btnAdd";
            this.btnAdd.Size = new Size(92, 32);
            this.btnAdd.Text = "+ 添加路径";
            this.btnAdd.Type = AntdUI.TTypeMini.Primary;
            this.btnAdd.Radius = 6;
            this.btnAdd.Margin = new Padding(0, 0, 6, 0);
            this.btnAdd.Click += new System.EventHandler(this.BtnAdd_Click);

            flowActions.Controls.Add(this.btnDelete);
            flowActions.Controls.Add(this.btnMoveDown);
            flowActions.Controls.Add(this.btnMoveUp);
            flowActions.Controls.Add(this.btnAdd);

            headerPanel.Controls.Add(this.lblStatus);
            headerPanel.Controls.Add(flowActions);
            headerPanel.Controls.Add(lblTitle);

            // 自适应铺满表格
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

            this.dgvExportPaths.AllowUserToAddRows = false;
            this.dgvExportPaths.BackgroundColor = Color.White;
            this.dgvExportPaths.BorderStyle = BorderStyle.None;
            this.dgvExportPaths.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            this.dgvExportPaths.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            this.dgvExportPaths.ColumnHeadersDefaultCellStyle = headerStyle;
            this.dgvExportPaths.ColumnHeadersHeight = 36;
            this.dgvExportPaths.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            this.dgvExportPaths.Dock = DockStyle.Fill;
            this.dgvExportPaths.EnableHeadersVisualStyles = false;
            this.dgvExportPaths.GridColor = Color.FromArgb(238, 242, 246);
            this.dgvExportPaths.MultiSelect = true;
            this.dgvExportPaths.Name = "dgvExportPaths";
            this.dgvExportPaths.RowHeadersVisible = false;
            this.dgvExportPaths.RowTemplate.Height = 34;
            this.dgvExportPaths.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            this.dgvExportPaths.Font = new Font("微软雅黑", 9F);
            this.dgvExportPaths.DefaultCellStyle.Padding = new Padding(8, 0, 8, 0);
            this.dgvExportPaths.DefaultCellStyle.SelectionBackColor = Color.FromArgb(239, 246, 255);
            this.dgvExportPaths.DefaultCellStyle.SelectionForeColor = Color.FromArgb(15, 23, 42);
            this.dgvExportPaths.CellValueChanged += new DataGridViewCellEventHandler(this.DgvExportPaths_CellValueChanged);
            this.dgvExportPaths.CurrentCellDirtyStateChanged += new System.EventHandler(this.DgvExportPaths_CurrentCellDirtyStateChanged);

            gridWrap.Controls.Add(this.dgvExportPaths);

            this._cardPaths.Controls.Add(gridWrap);
            this._cardPaths.Controls.Add(headerPanel);
            this._canvas.Controls.Add(this._cardPaths);
            this.Controls.Add(this._canvas);

            ((System.ComponentModel.ISupportInitialize)(this.dgvExportPaths)).EndInit();
            this.ResumeLayout(false);
        }
    }
}
