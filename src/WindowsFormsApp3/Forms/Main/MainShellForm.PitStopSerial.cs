using System;
using System.Windows.Forms;
using WindowsFormsApp3.Forms.Utils;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3.Forms.Main
{
    public partial class MainShellForm
    {
        private PitStopFloatingHost _pitStopHost;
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
                var options = AppSettings.PitStopSerialOptions;
                options.Enabled = !options.Enabled;
                AppSettings.PitStopSerialOptions = options;
                if (options.Enabled)
                    ShowPitStopForm();
                else
                    _pitStopHost?.Hide();
                RefreshPitStopTray();
            };

            _pitStopShowItem.Click += (_, _) =>
            {
                if (_pitStopHost?.IsVisible == true)
                    _pitStopHost.Hide();
                else
                    ShowPitStopForm();
            };

            RefreshPitStopTray();
        }

        private void RefreshPitStopTraySafe()
        {
            if (IsDisposed || Disposing || !IsHandleCreated)
                return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action(RefreshPitStopTray)); }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException) { }
                return;
            }
            RefreshPitStopTray();
        }

        private void RefreshPitStopTray()
        {
            _pitStopEnabledItem.Checked = AppSettings.PitStopSerialOptions.Enabled;
            _pitStopShowItem.Enabled = _pitStopEnabledItem.Checked;
            _pitStopShowItem.Text = _pitStopHost?.IsVisible == true
                ? "隐藏 PitStop 流水号助手" : "显示 PitStop 流水号助手";
        }

        private void OpenPitStopHelper()
        {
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
            if (_pitStopHost == null)
            {
                _pitStopHost = new PitStopFloatingHost(ApplyPitStopOptions, RefreshPitStopTraySafe);
            }
            _pitStopHost.Show();
            RefreshPitStopTray();
        }

        private static void ApplyPitStopOptions(PitStopSerialOptions options)
        {
            AppSettings.PitStopSerialOptions = options;
            AppSettings.CommitChanges();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _pitStopHost?.Dispose();
            base.OnFormClosed(e);
        }
    }
}
