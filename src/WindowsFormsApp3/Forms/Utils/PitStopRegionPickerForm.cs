using System;
using System.Drawing;
using System.Windows.Forms;

namespace WindowsFormsApp3.Forms.Utils
{
    internal sealed class PitStopRegionPickerForm : Form
    {
        private readonly PictureBox _preview;
        private readonly AntdUI.Label _instruction = new AntdUI.Label();
        private Point? _anchor;
        private Rectangle _selection;
        // 始终以归一化坐标保存两框，移动窗口、缩放或最大化时不会丢失或偏移。
        private RectangleF _body;
        private RectangleF _instructions;

        public RectangleF Body => _body;
        public RectangleF Instructions => _instructions;

        public PitStopRegionPickerForm(Image page, RectangleF body, RectangleF instructions)
        {
            Text = "核对铭牌正文与更改说明";
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            var workArea = Screen.FromPoint(Cursor.Position).WorkingArea;
            int initialHeight = Math.Max(460, Math.Min(700, (int)(workArea.Height * 0.85)));
            int initialWidth = Math.Max(440, Math.Min(680, (int)(workArea.Width * 0.85)));
            ClientSize = new Size(initialWidth, initialHeight);
            MinimumSize = new Size(440, Math.Min(460, initialHeight));
            _body = body;
            _instructions = instructions;

            _preview = new PictureBox { Dock = DockStyle.Fill, Image = page, SizeMode = PictureBoxSizeMode.Zoom,
                Cursor = Cursors.Cross, BackColor = Color.WhiteSmoke };
            _instruction.Dock = DockStyle.Top;
            _instruction.Height = 36;
            var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(8, 4, 8, 4) };
            var reset = new AntdUI.Button { Text = "重新框选", Width = 100, Height = 34 };
            var accept = new AntdUI.Button { Text = "确认两个区域", Width = 125, Height = 34, Type = AntdUI.TTypeMini.Primary };
            var cancel = new AntdUI.Button { Text = "取消", Width = 80, Height = 34, DialogResult = DialogResult.Cancel };
            AcceptButton = accept;
            CancelButton = cancel;
            actions.Controls.AddRange(new Control[] { reset, accept, cancel });
            Controls.AddRange(new Control[] { _preview, actions, _instruction });

            Shown += (_, _) =>
            {
                ClampToWorkingArea();
                SuggestNext();
                _preview.Invalidate();
            };
            reset.Click += (_, _) =>
            {
                _body = _instructions = RectangleF.Empty;
                SuggestNext();
                _preview.Invalidate();
            };
            accept.Click += (_, _) =>
            {
                if (!_body.IsEmpty && !_instructions.IsEmpty && !_body.IntersectsWith(_instructions))
                    DialogResult = DialogResult.OK;
                else
                    _instruction.Text = "请框选两个互不重叠的区域。";
            };
            _preview.MouseDown += (_, e) =>
            {
                if (e.Button != MouseButtons.Left || !ImageBounds().Contains(e.Location))
                    return;
                _anchor = e.Location;
                _preview.Capture = true;
            };
            _preview.MouseMove += (_, e) =>
            {
                if (!_anchor.HasValue || (e.Button & MouseButtons.Left) == 0)
                    return;
                _selection = Selection(_anchor.Value, e.Location);
                _preview.Invalidate();
            };
            _preview.MouseCaptureChanged += (_, _) =>
            {
                if (_anchor.HasValue)
                {
                    _anchor = null;
                    _selection = Rectangle.Empty;
                    _preview.Invalidate();
                }
            };
            _preview.MouseUp += (_, e) =>
            {
                if (!_anchor.HasValue)
                    return;
                var selected = Selection(_anchor.Value, e.Location);
                _anchor = null;
                _preview.Capture = false;
                _selection = Rectangle.Empty;
                // 只有真正拖出有效矩形时才更新或开启新一轮框选，避免误单击清空两框。
                if (selected.Width >= 6 && selected.Height >= 6)
                {
                    RectangleF normalized = Normalize(selected);
                    if (!normalized.IsEmpty)
                    {
                        if (!_body.IsEmpty && !_instructions.IsEmpty)
                        {
                            _body = normalized;
                            _instructions = RectangleF.Empty;
                        }
                        else if (_body.IsEmpty)
                        {
                            _body = normalized;
                        }
                        else
                        {
                            _instructions = normalized;
                        }
                    }
                }
                SuggestNext();
                _preview.Invalidate();
            };
            _preview.Paint += (_, e) =>
            {
                Draw(e.Graphics, Denormalize(_body), Color.RoyalBlue);
                Draw(e.Graphics, Denormalize(_instructions), Color.DarkOrange);
                Draw(e.Graphics, _selection, Color.DimGray);
            };
            _preview.Resize += (_, _) => _preview.Invalidate();
        }

        private void ClampToWorkingArea()
        {
            var area = Screen.FromControl(this).WorkingArea;
            int x = Math.Max(area.Left, Math.Min(Left, area.Right - Width));
            int y = Math.Max(area.Top, Math.Min(Top, area.Bottom - Height));
            Location = new Point(x, y);
        }

        private void SuggestNext()
        {
            _instruction.Text = _body.IsEmpty ? "拖动框选铭牌正文（蓝框）。" :
                _instructions.IsEmpty ? "拖动框选同一产品的更改说明（橙框）。" :
                "蓝框为铭牌正文，橙框为更改说明。确认前请核对两框归属同一产品。";
        }

        private Rectangle ImageBounds()
        {
            var area = _preview.ClientSize;
            float scale = Math.Min(area.Width / (float)_preview.Image.Width, area.Height / (float)_preview.Image.Height);
            int width = (int)(_preview.Image.Width * scale);
            int height = (int)(_preview.Image.Height * scale);
            return new Rectangle((area.Width - width) / 2, (area.Height - height) / 2, width, height);
        }

        private Rectangle Selection(Point start, Point end) => Rectangle.Intersect(ImageBounds(),
            Rectangle.FromLTRB(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y),
                Math.Max(start.X, end.X), Math.Max(start.Y, end.Y)));

        private RectangleF Normalize(Rectangle value)
        {
            var box = ImageBounds();
            if (value.IsEmpty || box.Width == 0 || box.Height == 0)
                return RectangleF.Empty;
            return new RectangleF((value.Left - box.Left) / (float)box.Width, (value.Top - box.Top) / (float)box.Height,
                value.Width / (float)box.Width, value.Height / (float)box.Height);
        }

        private Rectangle Denormalize(RectangleF value)
        {
            var box = ImageBounds();
            return value.IsEmpty ? Rectangle.Empty : Rectangle.Round(new RectangleF(
                box.Left + value.X * box.Width, box.Top + value.Y * box.Height,
                value.Width * box.Width, value.Height * box.Height));
        }

        private static void Draw(Graphics graphics, Rectangle bounds, Color color)
        {
            if (bounds.IsEmpty)
                return;
            using (var pen = new Pen(color, 2))
                graphics.DrawRectangle(pen, bounds);
        }
    }
}
