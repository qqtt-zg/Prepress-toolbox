using System.Drawing;
using System.Windows.Forms;

namespace WindowsFormsApp3.Forms.Utils
{
    internal enum PitStopOcrArea { Serial, Body, Instructions }

    internal sealed class PitStopOcrReviewForm : Form
    {
        private readonly AntdUI.Select _role = new AntdUI.Select();
        private readonly AntdUI.Input _text = new AntdUI.Input();
        public PitStopOcrArea Area => (PitStopOcrArea)_role.SelectedIndex;
        public string ReviewedText => _text.Text;

        public PitStopOcrReviewForm(Bitmap crop, string text, PitStopOcrArea? area, string document)
        {
            Text = "复核 OCR 裁片";
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            ClientSize = new Size(640, 415);
            MinimumSize = new Size(460, 320);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(12) };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            layout.Controls.Add(new AntdUI.Label
            {
                Dock = DockStyle.Fill,
                Text = string.IsNullOrEmpty(document) ? "请按裁片修改识别文字。优先核对 0/O、1/I。" :
                    "将结果归入 " + document + "，请核对 0/O、1/I 和区域归属。"
            });
            layout.Controls.Add(new PictureBox { Image = crop, Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.WhiteSmoke });
            _role.Items.Add("流水号");
            _role.Items.Add("铭牌正文 PO");
            _role.Items.Add("说明区 PO");
            _role.Dock = DockStyle.Fill;
            _role.SelectedIndex = (int)(area ?? PitStopOcrArea.Serial);
            _role.Enabled = !area.HasValue;
            layout.Controls.Add(_role);
            _text.Multiline = true;
            _text.Text = text;
            _text.Dock = DockStyle.Fill;
            layout.Controls.Add(_text);

            var errorLabel = new AntdUI.Label
            {
                Dock = DockStyle.Fill,
                ForeColor = Color.FromArgb(185, 28, 28),
                Text = ""
            };
            layout.Controls.Add(errorLabel);
            _text.TextChanged += (_, _) => errorLabel.Text = "";

            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill };
            var accept = new AntdUI.Button { Text = "确认识别结果", Width = 128, Height = 34, Type = AntdUI.TTypeMini.Primary };
            var cancel = new AntdUI.Button { Text = "取消", Width = 75, Height = 34, DialogResult = DialogResult.Cancel };
            accept.Click += (_, _) =>
            {
                if (_role.SelectedIndex < 0)
                {
                    errorLabel.Text = "请选择裁片归属区域。";
                    return;
                }
                if (string.IsNullOrWhiteSpace(_text.Text))
                {
                    errorLabel.Text = "识别内容不能为空，请补充核对后的文字。";
                    _text.Focus();
                    return;
                }
                DialogResult = DialogResult.OK;
            };
            actions.Controls.AddRange(new Control[] { accept, cancel });
            layout.Controls.Add(actions);
            CancelButton = cancel;
            Controls.Add(layout);
        }
    }
}
