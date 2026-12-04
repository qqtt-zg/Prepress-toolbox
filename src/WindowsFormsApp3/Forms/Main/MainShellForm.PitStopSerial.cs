using System.Linq;
using System.Windows.Forms;
using WindowsFormsApp3.Forms.Utils;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Presenters;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3.Forms.Main
{
    public partial class MainShellForm
    {
        private PitStopSerialFloatingForm _pitStopForm;
        private PitStopSerialPresenter _pitStopPresenter;
        private ToolStripMenuItem _pitStopEnabledItem;
        private ToolStripMenuItem _pitStopShowItem;

        private void InitializePitStopTray()
        {
            _pitStopEnabledItem = new ToolStripMenuItem("启用 PitStop 流水号助手");
            _pitStopShowItem = new ToolStripMenuItem("显示 PitStop 流水号助手");
            trayMenu.Items.Insert(1, _pitStopShowItem);
            trayMenu.Items.Insert(2, _pitStopEnabledItem);

            _pitStopEnabledItem.Click += (_, _) =>
            {
                if (HasToolboxModal())
                    return;

                var options = AppSettings.PitStopSerialOptions;
                options.Enabled = !options.Enabled;
                AppSettings.PitStopSerialOptions = options;
                if (options.Enabled)
                    ShowPitStopForm();
                else
                    _pitStopForm?.Hide();
                RefreshPitStopTray();
            };

            _pitStopShowItem.Click += (_, _) =>
            {
                if (HasToolboxModal())
                    return;
                if (_pitStopForm?.Visible == true)
                    _pitStopForm.Hide();
                else
                    ShowPitStopForm();
            };

            RefreshPitStopTray();
        }

        private void RefreshPitStopTray()
        {
            _pitStopEnabledItem.Checked = AppSettings.PitStopSerialOptions.Enabled;
            _pitStopShowItem.Enabled = _pitStopEnabledItem.Checked;
            _pitStopShowItem.Text = _pitStopForm?.Visible == true
                ? "隐藏 PitStop 流水号助手" : "显示 PitStop 流水号助手";
        }

        private void OpenPitStopHelper()
        {
            if (HasToolboxModal())
                return;

            var options = AppSettings.PitStopSerialOptions;
            if (!options.Enabled)
            {
                options.Enabled = true;
                AppSettings.PitStopSerialOptions = options;
            }
            ShowPitStopForm();
        }

        private void ShowPitStopForm()
        {
            if (_pitStopForm == null)
            {
                _pitStopForm = new PitStopSerialFloatingForm();
                _pitStopForm.RestorePosition(AppSettings.PitStopSerialOptions);
                _pitStopPresenter = new PitStopSerialPresenter(_pitStopForm, ApplyPitStopOptions, HasToolboxModal);
                _pitStopForm.VisibleChanged += (_, _) => RefreshPitStopTray();
            }
            _pitStopForm.Show();
            _pitStopForm.KeepInteractiveDuringModal(true);
        }

        private static void ApplyPitStopOptions(PitStopSerialOptions options)
        {
            AppSettings.PitStopSerialOptions = options;
            AppSettings.CommitChanges();
        }

        // 材料选择窗口常驻使用，不阻塞流水号悬浮助手；仅当其它模态弹窗（如设置/确认框）打开时暂停。
        internal static bool IsBlockingToolboxModalForm(Form form) =>
            form != null && form.Visible && form.Modal && !(form is MaterialSelectFormModern);

        private static bool HasToolboxModal() => Application.OpenForms.Cast<Form>().Any(IsBlockingToolboxModalForm);

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _pitStopPresenter?.Dispose();
            _pitStopForm?.Dispose();
            base.OnFormClosed(e);
        }
    }
}
