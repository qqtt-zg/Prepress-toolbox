using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using WindowsFormsApp3.Services;

namespace WindowsFormsApp3.Forms.Utils
{
    internal sealed class PitStopFinishedSizeForm : Form
    {
        public SizeF? Target { get; private set; }
        public int? TargetPages { get; private set; }

        public PitStopFinishedSizeForm(string comparison, SizeF? expected, int? manualPages)
        {
            Text = "保存结果核对";
            ClientSize = new Size(470, 252);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;

            var summary = new AntdUI.Label { Text = comparison };
            summary.SetBounds(12, 10, 445, 112);
            var width = SizeInput("目标宽度（mm）", expected?.Width);
            var height = SizeInput("目标高度（mm）", expected?.Height);
            width.Name = "PitStopTargetWidth";
            height.Name = "PitStopTargetHeight";
            width.SetBounds(12, 130, 214, 34);
            height.SetBounds(240, 130, 217, 34);
            var pages = new AntdUI.Input
            {
                Name = "PitStopTargetPages",
                PlaceholderText = "目标页数，留空按号数和份数核对",
                Text = manualPages?.ToString(CultureInfo.InvariantCulture) ?? ""
            };
            pages.SetBounds(12, 170, 445, 34);
            var apply = new AntdUI.Button { Name = "PitStopApplySize", Text = "确认目标", Type = AntdUI.TTypeMini.Primary };
            var cancel = new AntdUI.Button { Text = "关闭", DialogResult = DialogResult.Cancel };
            apply.SetBounds(249, 211, 101, 33);
            cancel.SetBounds(357, 211, 100, 33);
            Controls.AddRange(new Control[] { summary, width, height, pages, apply, cancel });
            CancelButton = cancel;
            apply.Click += (_, _) =>
            {
                SizeF? target = null;
                if (!string.IsNullOrWhiteSpace(width.Text) || !string.IsNullOrWhiteSpace(height.Text))
                {
                    if (!PitStopFinishedSizeService.TryParseTarget(width.Text, height.Text, out SizeF size))
                    {
                        summary.Text = "请输入有效的宽度和高度（单位 mm）。";
                        width.Focus();
                        return;
                    }
                    target = size;
                }

                int? pageCount = null;
                if (!string.IsNullOrWhiteSpace(pages.Text))
                {
                    if (!int.TryParse(pages.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) || count <= 0)
                    {
                        summary.Text = "目标页数须为正整数，也可以留空按号数和份数核对。";
                        pages.Focus();
                        return;
                    }
                    pageCount = count;
                }

                Target = target;
                TargetPages = pageCount;
                DialogResult = DialogResult.OK;
            };
        }

        private static AntdUI.Input SizeInput(string placeholder, float? value) => new AntdUI.Input
        {
            PlaceholderText = placeholder,
            Text = value?.ToString("0.###", CultureInfo.InvariantCulture) ?? ""
        };
    }
}
