using System;
using System.Drawing;
using System.Windows.Forms;
using WindowsFormsApp3.Models;

namespace WindowsFormsApp3.Forms.Utils
{
    internal sealed class PitStopSerialSettingsForm : Form
    {
        private readonly AntdUI.Input _directory;
        private readonly AntdUI.Input _width;
        private readonly AntdUI.Input _variable;
        private readonly AntdUI.Input _action;
        private readonly AntdUI.Input _version;
        private readonly AntdUI.Input _field;
        private readonly AntdUI.Checkbox _smartDiff;
        private readonly AntdUI.Checkbox _verified;
        private readonly AntdUI.Checkbox _autoCopy;
        private readonly AntdUI.Checkbox _autoFillPreflight;
        private readonly AntdUI.Checkbox _includeDetectedPrefix;

        public PitStopSerialSettingsForm(PitStopSerialOptions options)
        {
            Text = "PitStop 流水号助手设置";
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(585, 270);
            MinimumSize = new Size(520, 220);

            var outer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
                Padding = new Padding(12), WrapContents = false, AutoScroll = true };
            var presetHeader = new FlowLayoutPanel { Width = 540, Height = 42, WrapContents = false };
            var presetSummary = new AntdUI.Label { Width = 382, Height = 34, AutoEllipsis = true };
            var editPreset = new AntdUI.Button { Name = "PitStopEditPreset", Text = "编辑动作预设", Width = 138, Height = 34 };
            presetHeader.Controls.AddRange(new Control[] { presetSummary, editPreset });
            outer.Controls.Add(presetHeader);

            var preset = CreateSection();
            _action = AddInput(preset, "动作名称", options.ActionName, "PitStopPresetAction");
            _version = AddInput(preset, "PitStop 版本", options.PitStopVersion, "PitStopPresetVersion");
            _field = AddInput(preset, "目标字段", options.TargetField, "PitStopPresetField");
            _variable = AddInput(preset, "页码占位符", options.Variable, "PitStopPresetVariable");
            _verified = AddCheck(preset, "已用此动作预设核对首、次、尾码", options.ActionVerified);
            _verified.Name = "PitStopPresetVerified";
            outer.Controls.Add(preset);

            _includeDetectedPrefix = AddCheck(outer, "新稿默认附带识别到的前缀", options.IncludeDetectedPrefix);
            _includeDetectedPrefix.Name = "PitStopDefaultPrefix";
            _autoCopy = AddCheck(outer, "核验号段、页序和动作后自动复制字段", options.AutoCopy);
            _autoFillPreflight = AddCheck(outer, "在本稿已填写的预检弹窗内同步前缀", options.AutoFillPreflight);

            var advancedButton = new AntdUI.Button { Name = "PitStopAdvancedSettings", Text = "高级设置", Width = 138, Height = 34 };
            outer.Controls.Add(advancedButton);
            var advanced = CreateSection();
            _directory = AddInput(advanced, "联动失败时预选 PDF 的目录", options.WorkDirectory, "PitStopWorkDirectory");
            _width = AddInput(advanced, "优先位数（3～6）", options.TailWidth.ToString(), "PitStopTailWidth");
            _smartDiff = AddCheck(advanced, "优先按起止号差异判断计数段（SmartDiff）", options.SmartDiff);
            outer.Controls.Add(advanced);

            var save = new AntdUI.Button { Text = "保存", Width = 100, Height = 36 };
            var cancel = new AntdUI.Button { Text = "取消", Width = 100, Height = 36, DialogResult = DialogResult.Cancel };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52,
                FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12, 4, 12, 4) };
            buttons.Controls.AddRange(new Control[] { cancel, save });
            Controls.AddRange(new Control[] { outer, buttons });
            CancelButton = cancel;

            void UpdatePresetSummary()
            {
                _verified.Enabled = HasCompletePreset;
                if (!_verified.Enabled && _verified.Checked)
                    _verified.Checked = false;
                string action = string.IsNullOrWhiteSpace(_action.Text) ? "未设置动作预设" : _action.Text.Trim();
                presetSummary.Text = _verified.Checked ? $"{action} · 已验证" : $"{action} · 待验证";
            }

            foreach (var input in new[] { _action, _version, _field, _variable })
            {
                input.TextChanged += (_, _) =>
                {
                    _verified.Checked = false;
                    UpdatePresetSummary();
                };
            }
            _verified.CheckedChanged += (_, _) => UpdatePresetSummary();
            UpdatePresetSummary();

            void ResizeSections()
            {
                int logicalHeight = 270 + (preset.Visible ? 228 : 0) + (advanced.Visible ? 130 : 0);
                int limit = Screen.FromControl(this).WorkingArea.Height - (Height - ClientSize.Height) - 12;
                ClientSize = new Size(ClientSize.Width, Math.Min((int)Math.Round(logicalHeight * DeviceDpi / 96.0), limit));
            }

            editPreset.Click += (_, _) =>
            {
                preset.Visible = !preset.Visible;
                editPreset.Text = preset.Visible ? "收起动作预设" : "编辑动作预设";
                ResizeSections();
            };
            advancedButton.Click += (_, _) =>
            {
                advanced.Visible = !advanced.Visible;
                advancedButton.Text = advanced.Visible ? "收起高级设置" : "高级设置";
                ResizeSections();
            };
            save.Click += (_, _) =>
            {
                if (!int.TryParse(_width.Text, out int width) || width < 3 || width > 6)
                {
                    advanced.Visible = true;
                    advancedButton.Text = "收起高级设置";
                    ResizeSections();
                    _width.Focus();
                    return;
                }
                DialogResult = DialogResult.OK;
            };
        }

        public PitStopSerialOptions ReadOptions(PitStopSerialOptions previous)
        {
            return new PitStopSerialOptions
            {
                Enabled = previous.Enabled,
                Left = previous.Left,
                Top = previous.Top,
                TailWidth = int.Parse(_width.Text),
                WorkDirectory = _directory.Text.Trim(),
                Variable = _variable.Text,
                ActionName = _action.Text.Trim(),
                PitStopVersion = _version.Text.Trim(),
                TargetField = _field.Text.Trim(),
                ActionVerified = _verified.Checked && HasCompletePreset,
                AutoCopy = _autoCopy.Checked,
                AutoFillPreflight = _autoFillPreflight.Checked,
                SmartDiff = _smartDiff.Checked,
                IncludeDetectedPrefix = _includeDetectedPrefix.Checked
            };
        }

        private bool HasCompletePreset => !string.IsNullOrWhiteSpace(_action.Text) &&
            !string.IsNullOrWhiteSpace(_version.Text) && !string.IsNullOrWhiteSpace(_field.Text) &&
            !string.IsNullOrWhiteSpace(_variable.Text);

        private static FlowLayoutPanel CreateSection() => new FlowLayoutPanel
        {
            Width = 540, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, Visible = false
        };

        private static AntdUI.Input AddInput(Control container, string title, string value, string name)
        {
            var row = new FlowLayoutPanel { Width = 540, Height = 43, WrapContents = false };
            row.Controls.Add(new AntdUI.Label { Text = title, Width = 245, Height = 34 });
            var input = new AntdUI.Input { Name = name, Text = value ?? "", Width = 275, Height = 36 };
            row.Controls.Add(input);
            container.Controls.Add(row);
            return input;
        }

        private static AntdUI.Checkbox AddCheck(Control container, string title, bool value)
        {
            var check = new AntdUI.Checkbox { Text = title, Checked = value, Width = 530, Height = 24 };
            container.Controls.Add(check);
            return check;
        }
    }
}
