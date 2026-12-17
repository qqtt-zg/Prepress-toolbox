using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WindowsFormsApp3.Forms.Controls
{
    /// <summary>
    /// 轻量圆角边框卡片容器（让 WinForms 面板具备清晰层次感并兼容浅/深色主题）
    /// </summary>
    internal class CleanCardPanel : Panel
    {
        public Color BorderColor { get; set; } = Color.FromArgb(226, 232, 240);
        public int CornerRadius { get; set; } = 8;
        public bool DashedBorder { get; set; }
        public bool KeepBorderColor { get; set; }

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
}
