using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WindowsFormsApp3.Forms.Utils
{
    internal sealed class ScreenRegionCaptureForm : Form
    {
        private readonly Bitmap _screenImage;
        private Point? _start;
        private Rectangle _selection;

        private ScreenRegionCaptureForm(Rectangle area, Bitmap image)
        {
            _screenImage = image;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            Bounds = area;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            DoubleBuffered = true;
            Cursor = Cursors.Cross;

            MouseDown += (_, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    _start = e.Location;
                    Capture = true;
                }
            };
            MouseMove += (_, e) =>
            {
                if (_start.HasValue)
                {
                    _selection = Clamp(_start.Value, e.Location);
                    Invalidate();
                }
            };
            MouseUp += (_, e) =>
            {
                if (!_start.HasValue)
                    return;
                _selection = Clamp(_start.Value, e.Location);
                _start = null;
                Capture = false;
                if (_selection.Width >= 4 && _selection.Height >= 4)
                    DialogResult = DialogResult.OK;
            };
            KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                    DialogResult = DialogResult.Cancel;
            };
        }

        // 以热键触发时鼠标所在的屏幕为界，屏幕坐标与裁片始终来自同一张截图。
        public static Bitmap SelectRegion()
        {
            IntPtr prior = IntPtr.Zero;
            try
            {
                try { prior = SetThreadDpiAwarenessContext(new IntPtr(-4)); }
                catch (EntryPointNotFoundException) { }
                DwmFlush();
                var area = Screen.FromPoint(Cursor.Position).Bounds;
                using (var image = new Bitmap(area.Width, area.Height))
                {
                    using (var canvas = Graphics.FromImage(image))
                        canvas.CopyFromScreen(area.Location, Point.Empty, area.Size);

                    using (var window = new ScreenRegionCaptureForm(area, image))
                    {
                        if (window.ShowDialog() != DialogResult.OK)
                            return null;

                        return image.Clone(window._selection, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    }
                }
            }
            finally
            {
                if (prior != IntPtr.Zero)
                    SetThreadDpiAwarenessContext(prior);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.DrawImageUnscaled(_screenImage, 0, 0);
            using (var shade = new SolidBrush(Color.FromArgb(112, Color.Black)))
            using (var outline = new Pen(Color.DeepSkyBlue, 2))
            {
                e.Graphics.FillRectangle(shade, ClientRectangle);
                if (!_selection.IsEmpty)
                {
                    e.Graphics.DrawImage(_screenImage, _selection, _selection, GraphicsUnit.Pixel);
                    e.Graphics.DrawRectangle(outline, _selection);
                }
            }

            TextRenderer.DrawText(e.Graphics, "拖动框选识别区　Esc 取消", Font,
                new Point(16, 16), Color.White, Color.FromArgb(28, 42, 61));
        }

        private Rectangle Clamp(Point start, Point end) => Rectangle.Intersect(
            new Rectangle(Point.Empty, _screenImage.Size),
            Rectangle.FromLTRB(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y),
                Math.Max(start.X, end.X), Math.Max(start.Y, end.Y)));

        [DllImport("user32.dll")]
        private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

        [DllImport("dwmapi.dll")]
        private static extern int DwmFlush();
    }
}
