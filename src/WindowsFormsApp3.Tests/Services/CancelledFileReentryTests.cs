using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using WindowsFormsApp3.Forms.Panels;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Presenters;
using WindowsFormsApp3.Services;
using WindowsFormsApp3.Utils;
using Xunit;

namespace WindowsFormsApp3.Tests.Services
{
    [Collection("AppSettingsSerial")]
    public class CancelledFileReentryTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        private static async Task WaitUntil(Func<bool> condition, string description)
        {
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (!condition() && DateTime.UtcNow < deadline)
            {
                await Task.Delay(50);
            }
            Assert.True(condition(), description);
        }

        private static async Task CancelRows(MaterialSelectFormModern dialog, bool all)
        {
            var method = typeof(MaterialSelectFormModern).GetMethod("CancelSelectedBatchItemsAsync", Private);
            var completed = new TaskCompletionSource<bool>();
            dialog.BeginInvoke(new Action(async () =>
            {
                try
                {
                    await (Task)method.Invoke(dialog, new object[] { all });
                    completed.TrySetResult(true);
                }
                catch (Exception ex)
                {
                    completed.TrySetException(ex);
                }
            }));
            Func<Form> confirmation = () => Application.OpenForms.Cast<Form>()
                .FirstOrDefault(form => form.GetType().Name.Contains("LayeredFormModal") && form.Visible);
            await WaitUntil(() => confirmation() != null, "取消确认框应出现");
            confirmation().DialogResult = DialogResult.Yes;
            await completed.Task;
        }

        [WinFormsTheory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public async Task SamePathCanReturnAfterListCancellation(bool onlyRow, bool cancelFirstFile)
        {
            string root = Path.Combine(Path.GetTempPath(), "BatchReentry_" + Guid.NewGuid().ToString("N"));
            string watch = Directory.CreateDirectory(Path.Combine(root, "input")).FullName;
            string previousRoot = Environment.GetEnvironmentVariable("CODEX_APPDATA_ROOT");
            Environment.SetEnvironmentVariable("CODEX_APPDATA_ROOT", Path.Combine(root, "settings"));
            AppSettings.ResetForTesting();
            AppSettings.Initialize(new FileLogger(Path.Combine(root, "logs")));
            AppSettings.EnableDailyJson = false;
            AppSettings.MaterialFormPreviewExpanded = false;
            var locator = ServiceLocator.Instance;
            var originalMonitor = locator.GetFileMonitor();
            var monitor = new FileMonitor();
            locator.RegisterFileMonitor(monitor);
            using var data = new MaterialSelectionPreviewData();
            using var host = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Location = new Point(-3000, -3000) };
            using var panel = new FileRenamePanel();
            var activeField = typeof(FileRenamePanel).GetField("_activeMaterialDialog", Private);
            Func<MaterialSelectFormModern> active = () => (MaterialSelectFormModern)activeField.GetValue(panel);
            FileRenamePanelPresenter presenter = null;
            try
            {
                host.Controls.Add(panel);
                host.Show();
                presenter = (FileRenamePanelPresenter)typeof(FileRenamePanel).GetField("_presenter", Private).GetValue(panel);
                panel.InputDirectory = watch;
                panel.IsImmediateMode = true;
                presenter.StartMonitoring();

                string first = Path.Combine(watch, "A.pdf");
                string second = Path.Combine(watch, "B.pdf");
                File.Copy(data.FilePaths[0], first);
                await WaitUntil(() => active()?.Visible == true, "首次导入应打开材料选择框");
                var original = active();
                original.ToggleBatchFileListPanel(true);
                // 等首份 PDF 的异步预检和预览初始化结束，再测试成功移动后的即时回流。
                await WaitUntil(() => original.BatchFileItems.Any(item => item.FilePath == first && item.PageBoxSource.HasValue),
                    "首份 PDF 尚未完成页框检查");
                if (!onlyRow)
                {
                    File.Copy(data.FilePaths[1], second);
                    await WaitUntil(() => original.BatchFileItems.Any(item => item.FilePath == second), "B 应追加到列表");
                }

                string target = cancelFirstFile ? first : second;
                foreach (var grid in original.Controls.Find("pnlCardsContainer", true).Single()
                    .Controls.Cast<Control>().SelectMany(card => card.Controls.OfType<DataGridView>()))
                {
                    grid.ClearSelection();
                    foreach (DataGridViewRow row in grid.Rows)
                    {
                        if (((BatchFileItem)row.DataBoundItem).FilePath != target) continue;
                        grid.CurrentCell = row.Cells[0];
                        row.Selected = true;
                    }
                }
                await CancelRows(original, onlyRow);
                Assert.False(File.Exists(target));
                if (!onlyRow) Assert.Single(original.BatchFileItems);
                // 先换成三页新版，再将相同文件名移回；同时验证旧页数缓存已失效。
                string moved = Path.Combine(watch, CancelledFileService.CancelledFolderName, Path.GetFileName(target));
                Assert.True(File.Exists(moved));
                File.Copy(data.FilePaths[2], moved, true);
                File.Move(moved, target);
                await WaitUntil(() => active()?.Visible == true && active().BatchFileItems.Any(
                    item => item.FilePath == target && item.PageCount == 3), "同名 PDF 应重新入列并读取实际页数");
                var reopened = active();
                if (onlyRow) Assert.NotSame(original, reopened);
                else Assert.Same(original, reopened);
                Assert.Equal(onlyRow ? 1 : 2, reopened.BatchFileItems.Count);
                Assert.Single(reopened.BatchFileItems, item => item.FilePath == target);
                await CancelRows(reopened, true);
                var worker = typeof(FileRenamePanelPresenter).GetField("_isFileQueueWorkerRunning", Private);
                await WaitUntil(() => active() == null && !(bool)worker.GetValue(presenter), "取消全部后队列应排空");
            }
            finally
            {
                presenter?.StopMonitoring();
                var dialog = active();
                if (dialog != null && !dialog.IsDisposed) dialog.DialogResult = DialogResult.Cancel;
                monitor.Dispose();
                if (presenter != null)
                {
                    var onExit = typeof(FileRenamePanelPresenter).GetMethod("OnApplicationExit", Private);
                    Application.ApplicationExit -= (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), presenter, onExit);
                }
                locator.RegisterFileMonitor(originalMonitor);
                AppSettings.ResetForTesting();
                Environment.SetEnvironmentVariable("CODEX_APPDATA_ROOT", previousRoot);
            }
        }
    }
}

