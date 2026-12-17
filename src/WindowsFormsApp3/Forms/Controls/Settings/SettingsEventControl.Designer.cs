using System.Drawing;
using System.Windows.Forms;

namespace WindowsFormsApp3.Forms.Controls.Settings
{
    partial class SettingsEventControl
    {
        private System.ComponentModel.IContainer components = null;

        private Panel _canvas;
        private CleanCardPanel _cardEvent;

        // 主控件 - 保持原有字段名
        private WindowsFormsApp3.Controls.EventGroupsTreeView eventGroupsTreeView;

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
            this._cardEvent = new CleanCardPanel();
            this.eventGroupsTreeView = new WindowsFormsApp3.Controls.EventGroupsTreeView();
            this.SuspendLayout();

            this.Tag = "theme_background";
            this.BackColor = Color.FromArgb(243, 245, 248);
            this.AutoScaleMode = AutoScaleMode.Font;
            this.Name = "SettingsEventControl";
            this.Size = new Size(1000, 600);

            this._canvas.Dock = DockStyle.Fill;
            this._canvas.Padding = new Padding(16, 12, 16, 14);
            this._canvas.Tag = "theme_background";
            this._canvas.BackColor = Color.FromArgb(243, 245, 248);

            this._cardEvent.Dock = DockStyle.Fill;
            this._cardEvent.CornerRadius = 10;
            this._cardEvent.Padding = new Padding(16, 12, 16, 12);

            var header = new Panel
            {
                Dock = DockStyle.Top,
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
                Text = "事件分组与预设管理",
                Font = new Font("微软雅黑", 10F, FontStyle.Bold),
                Dock = DockStyle.Top,
                Height = 22
            };
            var lblHint = new AntdUI.Label
            {
                Text = "支持拖拽调整所属分组、右键标记 [保留] 锁定项，以及切换、保存预设方案",
                Font = new Font("微软雅黑", 8F),
                ForeColor = Color.FromArgb(100, 116, 139),
                Tag = "custom_muted",
                Dock = DockStyle.Fill
            };
            header.Controls.Add(lblHint);
            header.Controls.Add(lblTitle);

            var treeWrap = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(0, 8, 0, 0),
                Tag = "theme_transparent",
                BackColor = Color.Transparent
            };

            this.eventGroupsTreeView.BackColor = Color.White;
            this.eventGroupsTreeView.Dock = DockStyle.Fill;
            this.eventGroupsTreeView.Name = "eventGroupsTreeView";
            this.eventGroupsTreeView.TabIndex = 0;

            treeWrap.Controls.Add(this.eventGroupsTreeView);
            this._cardEvent.Controls.Add(treeWrap);
            this._cardEvent.Controls.Add(header);
            this._canvas.Controls.Add(this._cardEvent);
            this.Controls.Add(this._canvas);

            this.ResumeLayout(false);
        }
    }
}
