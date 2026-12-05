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
                ClientSize = new Size(640, 103 + Math.Min(364, Math.Max(120, 62 * ambiguous.Count))),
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
                Text = $"{ambiguous.Count} 款文件匹配到多个数量，点击按钮逐款选择。\n" +
                    (uniqueCount > 0 ? $"确认后也会填入 {uniqueCount} 款文件的唯一匹配数量。" : "默认保留每款文件的原数量。")
            };
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var rows = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1
            };
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var selectedMatches = new int[ambiguous.Count];
            using var toolTip = new ToolTip();
            for (int i = 0; i < ambiguous.Count; i++)
            {
                int rowIndex = i;
                var (item, result) = ambiguous[i];
                var file = new AntdUI.Label
                {
                    Dock = DockStyle.Top,
                    Height = 23,
                    Margin = new Padding(2, 4, 2, 0),
                    AutoEllipsis = true,
                    Text = $"{item.Index}. {item.FileName}"
                };
                toolTip.SetToolTip(file, item.FileName);
                var buttons = new FlowLayoutPanel
                {
                    Name = $"batchQuantityChoice{i}",
                    AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    Dock = DockStyle.Fill,
                    Margin = new Padding(0, 0, 0, 4),
                    WrapContents = true
                };
                AntdUI.Button selectedButton = null;
                AntdUI.Button AddChoice(string text, int choiceIndex)
                {
                    var button = new AntdUI.Button
                    {
                        Text = text,
                        Height = 28,
                        Width = Math.Min(580, Math.Max(68, TextRenderer.MeasureText(text, dialog.Font).Width + 22)),
                        Margin = new Padding(2, 1, 4, 2),
                        Radius = 4,
                        BorderWidth = 1,
                        Type = choiceIndex == 0 ? AntdUI.TTypeMini.Primary : AntdUI.TTypeMini.Default
                    };
                    button.Click += (s, e) =>
                    {
                        selectedButton.Type = AntdUI.TTypeMini.Default;
                        selectedButton = button;
                        selectedButton.Type = AntdUI.TTypeMini.Primary;
                        selectedMatches[rowIndex] = choiceIndex;
                    };
                    toolTip.SetToolTip(button, text);
                    buttons.Controls.Add(button);
                    return button;
                }

                selectedButton = AddChoice($"保留原数量（{item.Quantity}）", 0);
                for (int matchIndex = 0; matchIndex < result.MatchedTokens.Count; matchIndex++)
                {
                    AddChoice(result.MatchedTokens[matchIndex], matchIndex + 1);
                }
                rows.Controls.Add(file, 0, i * 2);
                rows.Controls.Add(buttons, 0, i * 2 + 1);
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

            // 按钮保留文件名里的单位，写回数量列时只取对应的数值。
            for (int i = 0; i < ambiguous.Count; i++)
            {
                int matchIndex = selectedMatches[i] - 1;
                if (matchIndex >= 0)
                {
                    choices[ambiguous[i].Item] = ambiguous[i].Result.MatchedValues[matchIndex];
                }
            }
            return true;
        }
    }
}
