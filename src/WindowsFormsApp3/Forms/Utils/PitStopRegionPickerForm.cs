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
        private Rectangle _body;
        private Rectangle _instructions;

        public RectangleF Body => Normalize(_body);
        public RectangleF Instructions => Normalize(_instructions);

        public PitStopRegionPickerForm(Image page, RectangleF body, RectangleF instructions)
        {
            Text = "核对铭牌正文与更改说明";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(680, 700);
            MinimumSize = new Size(440, 460);

            _preview = new PictureBox { Dock = DockStyle.Fill, Image = page, SizeMode = PictureBoxSizeMode.Zoom,
                Cursor = Cursors.Cross, BackColor = Color.WhiteSmoke };
            _instruction.Dock = DockStyle.Top;
            _instruction.Height = 36;
            var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 38 };
            var reset = new AntdUI.Button { Text = "重新框选", Width = 100, Height = 34 };
            var accept = new AntdUI.Button { Text = "确认两个区域", Width = 125, Height = 34 };
            var cancel = new AntdUI.Button { Text = "取消", Width = 80, Height = 34, DialogResult = DialogResult.Cancel };
            CancelButton = cancel;
            actions.Controls.AddRange(new Control[] { reset, accept, cancel });
            Controls.AddRange(new Control[] { _preview, actions, _instruction });

            Shown += (_, _) =>
            {
                _body = Denormalize(body);
                _instructions = Denormalize(instructions);
                SuggestNext();
                _preview.Invalidate();
            };
            reset.Click += (_, _) =>
            {
                _body = _instructions = Rectangle.Empty;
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
                if (!_instructions.IsEmpty)
                    _body = _instructions = Rectangle.Empty;
                _anchor = e.Location;
                _preview.Capture = true;
            };
            _preview.MouseMove += (_, e) =>
            {
                if (!_anchor.HasValue)
                    return;
                _selection = Selection(_anchor.Value, e.Location);
                _preview.Invalidate();
            };
            _preview.MouseUp += (_, e) =>
            {
                if (!_anchor.HasValue)
                    return;
                var selected = Selection(_anchor.Value, e.Location);
                _anchor = null;
                _preview.Capture = false;
                _selection = Rectangle.Empty;
                if (selected.Width >= 6 && selected.Height >= 6)
                {
                    if (_body.IsEmpty)
                        _body = selected;
                    else
                        _instructions = selected;
                }
                SuggestNext();
                _preview.Invalidate();
            };
            _preview.Paint += (_, e) =>
            {
                Draw(e.Graphics, _body, Color.RoyalBlue);
                Draw(e.Graphics, _instructions, Color.DarkOrange);
                Draw(e.Graphics, _selection, Color.DimGray);
            };
            ResizeBegin += (_, _) => { _body = _instructions = Rectangle.Empty; SuggestNext(); };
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
