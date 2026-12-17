using System;
using System.Drawing;
using System.Windows.Forms;
using WindowsFormsApp3.Presenters;
using WindowsFormsApp3.Services;

namespace WindowsFormsApp3.Forms.Controls.Settings
{
    public partial class SettingsImpositionControl : UserControl
    {
        public ImpositionParametersEditor Editor { get; }

        public SettingsImpositionControl()
        {
            InitializeComponent();
            Tag = "theme_background";
            BackColor = Color.FromArgb(243, 245, 248);

            var canvas = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16, 12, 16, 14),
                Tag = "theme_background",
                BackColor = Color.FromArgb(243, 245, 248)
            };

            var card = new CleanCardPanel
            {
                Dock = DockStyle.Fill,
                CornerRadius = 10,
                Padding = new Padding(10)
            };

            Editor = new ImpositionParametersEditor(new ImpositionEditorPresenter(new ImpositionService(),
                true, true, null)) { Dock = DockStyle.Fill };

            card.Controls.Add(Editor);
            canvas.Controls.Add(card);
            Controls.Add(canvas);
        }

        public void SaveSettings()
        {
            // 外层设置页统一处理保存失败，不把错误误报为保存成功。
            if (!Editor.TryApply(out string error)) throw new InvalidOperationException(error);
        }
    }
}
