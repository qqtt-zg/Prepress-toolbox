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

        public PitStopSerialSettingsForm(PitStopSerialOptions options)
        {
            Text = "PitStop 流水号助手设置";
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(585, 415);

            var outer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
                Padding = new Padding(12), WrapContents = false, AutoScroll = true };
            _directory = AddInput(outer, "当天工作目录（用于预选；仍需确认 PDF）", options.WorkDirectory);
            _width = AddInput(outer, "末尾位数（3～6）", options.TailWidth.ToString());
            _variable = AddInput(outer, "PitStop 占位符（页码自动填参数）", options.Variable);
            _action = AddInput(outer, "目标动作", options.ActionName);
            _version = AddInput(outer, "PitStop 版本", options.PitStopVersion);
            _field = AddInput(outer, "目标字段", options.TargetField);
            _smartDiff = AddCheck(outer, "从起止号推导计数段", options.SmartDiff);
            _verified = AddCheck(outer, "已在目标版本的动作字段验证首、次、尾码", options.ActionVerified);
            _autoCopy = AddCheck(outer, "流水号、页序和动作已确认时自动复制", options.AutoCopy);
            var save = new AntdUI.Button { Text = "保存", Width = 100, Height = 36 };
            var cancel = new AntdUI.Button { Text = "取消", Width = 100, Height = 36, DialogResult = DialogResult.Cancel };
            var buttons = new FlowLayoutPanel { Width = 540, Height = 40 };
            buttons.Controls.AddRange(new Control[] { save, cancel });
            outer.Controls.Add(buttons);
            Controls.Add(outer);
            CancelButton = cancel;

            save.Click += (_, _) =>
            {
                if (!int.TryParse(_width.Text, out int width) || width < 3 || width > 6)
                {
                    _width.Focus();
                    return;
                }
                DialogResult = DialogResult.OK;
            };
        }

        public PitStopSerialOptions ReadOptions(PitStopSerialOptions previous)
        {
            bool sameAction = _action.Text == previous.ActionName && _version.Text == previous.PitStopVersion &&
                _field.Text == previous.TargetField && _variable.Text == previous.Variable;
            return new PitStopSerialOptions
            {
                Enabled = previous.Enabled,
                Left = previous.Left,
                Top = previous.Top,
                TailWidth = int.Parse(_width.Text),
                WorkDirectory = _directory.Text.Trim(),
                Variable = _variable.Text,
                ActionName = _action.Text,
                PitStopVersion = _version.Text,
                TargetField = _field.Text,
                ActionVerified = sameAction && _verified.Checked && !string.IsNullOrWhiteSpace(_action.Text) &&
                    !string.IsNullOrWhiteSpace(_version.Text) && !string.IsNullOrWhiteSpace(_field.Text) &&
                    !string.IsNullOrWhiteSpace(_variable.Text),
                AutoCopy = _autoCopy.Checked,
                SmartDiff = _smartDiff.Checked
            };
        }

        private static AntdUI.Input AddInput(Control container, string title, string value)
        {
            var row = new FlowLayoutPanel { Width = 540, Height = 43, WrapContents = false };
            row.Controls.Add(new AntdUI.Label { Text = title, Width = 245, Height = 34 });
            var input = new AntdUI.Input { Text = value ?? "", Width = 275, Height = 36 };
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
