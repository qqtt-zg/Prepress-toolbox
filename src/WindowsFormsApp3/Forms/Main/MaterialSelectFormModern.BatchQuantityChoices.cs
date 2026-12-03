using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Services;

namespace WindowsFormsApp3
{
    public partial class MaterialSelectFormModern
    {
        private bool TryChooseBatchExtractedQuantities(
            IReadOnlyList<(BatchFileItem Item, QuantityExtractionResult Result)> ambiguous,
            int uniqueCount, Dictionary<BatchFileItem, string> choices)
        {
            using var dialog = new Form
            {
                Text = "选择提取数量",
                ClientSize = new Size(640, 103 + 35 * Math.Min(ambiguous.Count, 10)),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false,
                Padding = new Padding(12),
                BackColor = Color.White,
                Font = new Font("Microsoft YaHei UI", 9F)
            };
            var heading = new AntdUI.Label
            {
                Dock = DockStyle.Top,
                Height = 40,
                Text = $"{ambiguous.Count} 款文件匹配到多个数量，请逐款选择。\n" +
                    (uniqueCount > 0 ? $"确认后也会填入 {uniqueCount} 款文件的唯一匹配数量。" : "默认保留每款文件的原数量。")
            };
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var rows = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2
            };
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
            var selectors = new List<AntdUI.Select>(ambiguous.Count);
            using var fileNames = new ToolTip();
            for (int i = 0; i < ambiguous.Count; i++)
            {
                var (item, result) = ambiguous[i];
                var file = new AntdUI.Label
                {
                    Dock = DockStyle.Top,
                    Height = 31,
                    Margin = new Padding(2),
                    AutoEllipsis = true,
                    Text = $"{item.Index}. {item.FileName}"
                };
                fileNames.SetToolTip(file, item.FileName);
                var select = new AntdUI.Select
                {
                    Name = $"batchQuantityChoice{i}",
                    List = true,
                    WheelModifyEnabled = false,
                    Dock = DockStyle.Top,
                    Height = 31,
                    Margin = new Padding(2),
                    Radius = 4
                };
                select.Items.Add($"保留原数量（{item.Quantity}）");
                foreach (string token in result.MatchedTokens) select.Items.Add(token);
                select.SelectedIndex = 0;
                rows.Controls.Add(file, 0, i);
                rows.Controls.Add(select, 1, i);
                selectors.Add(select);
            }
            scroll.Controls.Add(rows);

            var footer = new Panel { Dock = DockStyle.Bottom, Height = 39 };
            var confirm = new AntdUI.Button
            {
                Text = "确认提取", Dock = DockStyle.Right, Width = 92,
                Type = AntdUI.TTypeMini.Primary, DialogResult = DialogResult.OK
            };
            var cancel = new AntdUI.Button
            {
                Text = "取消", Dock = DockStyle.Right, Width = 72, DialogResult = DialogResult.Cancel
            };
            footer.Controls.Add(cancel);
            footer.Controls.Add(confirm);
            dialog.AcceptButton = confirm;
            dialog.CancelButton = cancel;
            dialog.Controls.Add(scroll);
            dialog.Controls.Add(heading);
            dialog.Controls.Add(footer);
            if (dialog.ShowDialog(this) != DialogResult.OK) return false;

            // 下拉框保留文件名里的单位，写回数量列时只取对应的数值。
            for (int i = 0; i < ambiguous.Count; i++)
            {
                int matchIndex = selectors[i].SelectedIndex - 1;
                if (matchIndex >= 0)
                {
                    choices[ambiguous[i].Item] = ambiguous[i].Result.MatchedValues[matchIndex];
                }
            }
            return true;
        }
    }
}
