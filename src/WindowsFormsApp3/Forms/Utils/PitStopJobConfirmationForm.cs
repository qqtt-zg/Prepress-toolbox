using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using WindowsFormsApp3.Models;

namespace WindowsFormsApp3.Forms.Utils
{
    internal sealed class PitStopJobConfirmationForm : Form
    {
        private readonly AntdUI.Select _segments = new AntdUI.Select();
        private readonly AntdUI.Input _page = new AntdUI.Input();
        private readonly AntdUI.Input _outputPrefix = new AntdUI.Input();
        private readonly AntdUI.Checkbox _mapping = new AntdUI.Checkbox();
        private readonly IReadOnlyList<PitStopSerialCounter> _choices;

        public PitStopJobConfirmationForm(IReadOnlyList<PitStopSerialCounter> choices,
            PitStopSerialCounter current, int firstPage, bool mappingConfirmed, string outputPrefix,
            string detectedPrefix = null)
        {
            _choices = choices;
            Text = "确认当前稿件的流水号";
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            ClientSize = new Size(665, 305);
            MinimumSize = new Size(560, 290);
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
                WrapContents = false, AutoScroll = true, Padding = new Padding(12) };
            flow.Controls.Add(new AntdUI.Label { Text = "计数段 · 位数 · 首码 / 次码 / 尾码", Width = 620, Height = 22 });
            _segments.Width = 625;
            _segments.Height = 38;
            int selectedIndex = -1;
            for (int index = 0; index < _choices.Count; index++)
            {
                var item = _choices[index];
                _segments.Items.Add($"{item.Width} 位，{item.Count} 号  |  {item.FirstCode} / {item.SecondCode ?? "—"} / {item.LastCode}");
                if (current?.Prefix == item.Prefix && current.Suffix == item.Suffix &&
                    current.Width == item.Width && current.Start == item.Start && current.End == item.End)
                    selectedIndex = index;
            }
            _segments.SelectedIndex = selectedIndex;
            flow.Controls.Add(_segments);
            var row = new FlowLayoutPanel { Width = 630, Height = 38 };
            row.Controls.Add(new AntdUI.Label { Text = "首个参与编码页的页码变量值", Width = 235, Height = 30 });
            _page.Size = new Size(90, 33);
            _page.Text = firstPage.ToString();
            row.Controls.Add(_page);
            flow.Controls.Add(row);

            var prefixRow = new FlowLayoutPanel { Width = 630, Height = 38, WrapContents = false };
            prefixRow.Controls.Add(new AntdUI.Label { Text = "输出前缀（可选）", Width = 235, Height = 30 });
            _outputPrefix.Name = "PitStopOutputPrefix";
            _outputPrefix.Size = new Size(275, 33);
            _outputPrefix.PlaceholderText = "留空则只输出流水号";
            _outputPrefix.Text = outputPrefix;
            prefixRow.Controls.Add(_outputPrefix);
            string presetPrefix = string.IsNullOrEmpty(detectedPrefix) ? "S/N:" : detectedPrefix;
            string presetLabel = presetPrefix.Trim();
            if (presetLabel.Length > 10)
                presetLabel = presetLabel.Substring(0, 10) + "…";
            var serialPrefix = new AntdUI.Button
            {
                Name = "PitStopUseSerialPrefix",
                Text = "用 " + presetLabel,
                Width = 96,
                Height = 33
            };
            serialPrefix.Click += (_, _) => _outputPrefix.Text = presetPrefix;
            prefixRow.Controls.Add(serialPrefix);
            flow.Controls.Add(prefixRow);
            _mapping.Text = "已核对目标动作每页递增一个号码，打印份数另行处理";
            _mapping.Size = new Size(625, 29);
            _mapping.Checked = mappingConfirmed;
            flow.Controls.Add(_mapping);

            var errorLabel = new AntdUI.Label
            {
                Text = "",
                ForeColor = Color.FromArgb(185, 28, 28),
                Width = 625,
                Height = 20,
                Visible = false
            };
            flow.Controls.Add(errorLabel);

            var buttons = new FlowLayoutPanel { Width = 625, Height = 42 };
            var accept = new AntdUI.Button { Text = "确认", Width = 95, Height = 34, Type = AntdUI.TTypeMini.Primary };
            var cancel = new AntdUI.Button { Text = "取消", Width = 95, Height = 34, DialogResult = DialogResult.Cancel };
            buttons.Controls.AddRange(new Control[] { accept, cancel });
            flow.Controls.Add(buttons);
            Controls.Add(flow);
            AcceptButton = accept;
            CancelButton = cancel;

            _segments.SelectedIndexChanged += (_, _) => _mapping.Checked = false;
            _page.TextChanged += (_, _) =>
            {
                _mapping.Checked = false;
                errorLabel.Visible = false;
            };
            accept.Click += (_, _) =>
            {
                if (int.TryParse(_page.Text, out int page) && page > 0)
                {
                    DialogResult = DialogResult.OK;
                }
                else
                {
                    errorLabel.Text = "首个参与编码页的页码变量值须为大于 0 的整数。";
                    errorLabel.Visible = true;
                    _page.Focus();
                }
            };
        }

        public PitStopSerialCounter Counter =>
            _segments.SelectedIndex >= 0 ? _choices[_segments.SelectedIndex] : null;

        public int FirstPage => int.TryParse(_page.Text, out int page) && page > 0 ? page : 1;
        public bool MappingConfirmed => Counter != null && _mapping.Checked;
        public string OutputPrefix => _outputPrefix.Text;
    }
}
