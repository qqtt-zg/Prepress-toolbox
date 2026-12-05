using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using WindowsFormsApp3.Forms.Panels;
using WindowsFormsApp3.Forms.Utils;
using WindowsFormsApp3.Presenters;
using WindowsFormsApp3.Services;
using WindowsFormsApp3.Utils;
using Xunit;

namespace WindowsFormsApp3.Tests.Services
{
    [Collection("AppSettingsSerial")]
    public class FloatingBatchDropTests
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool IsWindowEnabled(IntPtr window);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

        [WinFormsFact]
        public void ReopeningHiddenFloatingIconRestoresNativeTopMostAndSynchronizesTheMainButton()
        {
            string previousRoot = Environment.GetEnvironmentVariable("CODEX_APPDATA_ROOT");
            string root = Path.Combine(Path.GetTempPath(), "FloatingTopMost_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            Environment.SetEnvironmentVariable("CODEX_APPDATA_ROOT", root);
            AppSettings.ResetForTesting();
            AppSettings.Initialize(new FileLogger(Path.Combine(root, "logs")));
            AppSettings.EnableDailyJson = false;
            using var host = new Form
            {
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new System.Drawing.Point(-3000, -3000)
            };
            using var panel = new FileRenamePanel();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var floatingField = typeof(FileRenamePanel).GetField("_floatingDropZone", flags);
            const uint noMoveSizeOrActivation = 0x0013;
            bool IsNativeTopMost(FloatingDropZoneForm form) =>
                (FloatingDropZoneNative.GetWindowLong(form.Handle, FloatingDropZoneNative.GWL_EXSTYLE) &
                    FloatingDropZoneNative.WS_EX_TOPMOST) != 0;
            try
            {
                host.Controls.Add(panel);
                host.Show();
                var toggle = typeof(FileRenamePanel).GetMethod("ToggleFloatingDropZone", flags);
                var button = Assert.IsType<AntdUI.Button>(Assert.Single(panel.Controls.Find("_btnDropZone", true)));
                toggle.Invoke(panel, null);
                var floating = Assert.IsType<FloatingDropZoneForm>(floatingField.GetValue(panel));
                floating.Location = new System.Drawing.Point(-2500, -2500);
                Assert.True(IsNativeTopMost(floating));

                floating.Hide();
                var buttonAfterHide = button.Type;
                Assert.True(SetWindowPos(floating.Handle, new IntPtr(-2), 0, 0, 0, 0, noMoveSizeOrActivation));
                Assert.True(floating.TopMost);
                Assert.False(IsNativeTopMost(floating));

                toggle.Invoke(panel, null);
                Assert.True(floating.Visible);
                Assert.True(IsNativeTopMost(floating));
                Assert.Equal(AntdUI.TTypeMini.Default, buttonAfterHide);
                Assert.Equal(AntdUI.TTypeMini.Primary, button.Type);

                Assert.True(SetWindowPos(floating.Handle, new IntPtr(-2), 0, 0, 0, 0, noMoveSizeOrActivation));
                var deadline = DateTime.UtcNow.AddSeconds(2);
                while (!IsNativeTopMost(floating) && DateTime.UtcNow < deadline)
                {
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(10);
                }
                Assert.True(IsNativeTopMost(floating));

                toggle.Invoke(panel, null);
                Assert.False(floating.Visible);
                Assert.Equal(AntdUI.TTypeMini.Default, button.Type);
            }
            finally
            {
                (floatingField.GetValue(panel) as FloatingDropZoneForm)?.Dispose();
                if (typeof(FileRenamePanel).GetField("_presenter", flags).GetValue(panel) is FileRenamePanelPresenter presenter)
                {
                    var onExit = typeof(FileRenamePanelPresenter).GetMethod("OnApplicationExit", flags);
                    Application.ApplicationExit -= (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), presenter, onExit);
                }
                host.Close();
                AppSettings.ResetForTesting();
                Environment.SetEnvironmentVariable("CODEX_APPDATA_ROOT", previousRoot);
            }
        }

        [WinFormsFact]
        public void MaterialSelection_LeavesFloatingIconDraggableAndKeepsMainWindowModal()
        {
            string previousRoot = Environment.GetEnvironmentVariable("CODEX_APPDATA_ROOT");
            string root = Path.Combine(Path.GetTempPath(), "FloatingModality_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            Environment.SetEnvironmentVariable("CODEX_APPDATA_ROOT", root);
            AppSettings.ResetForTesting();
            AppSettings.Initialize(new FileLogger(Path.Combine(root, "logs")));
            AppSettings.EnableDailyJson = false;
            using var host = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Location = new System.Drawing.Point(-3000, -3000) };
            using var panel = new FileRenamePanel();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            try
            {
                host.Controls.Add(panel);
                host.Show();
                typeof(FileRenamePanel).GetMethod("ToggleFloatingDropZone", flags).Invoke(panel, null);
                var floating = Application.OpenForms.OfType<FloatingDropZoneForm>().Single();
                floating.Location = new System.Drawing.Point(-2500, -2500);
                host.Activate();
                Exception failure = null;
                bool verified = false;
                host.BeginInvoke(new Action(() =>
                {
                    var material = Application.OpenForms.OfType<MaterialSelectFormModern>().Single();
                    try
                    {
                        Assert.True(material.Modal);
                        Assert.False(IsWindowEnabled(host.Handle));
                        Assert.True(IsWindowEnabled(floating.Handle), "材料窗口打开时，悬浮图标被禁用了");
                        Assert.Equal((IntPtr)3, SendMessage(floating.Handle, 0x0021, material.Handle,
                            (IntPtr)((0x0201 << 16) | 1)));
                        var position = floating.Location;
                        SendMessage(floating.Handle, 0x0201, (IntPtr)1, (IntPtr)((16 << 16) | 16));
                        SendMessage(floating.Handle, 0x0200, (IntPtr)1, (IntPtr)((31 << 16) | 38));
                        SendMessage(floating.Handle, 0x0202, IntPtr.Zero, (IntPtr)((31 << 16) | 38));
                        Assert.Equal(position.X + 22, floating.Left);
                        Assert.Equal(position.Y + 15, floating.Top);

                        using var nested = new Form { ShowInTaskbar = false };
                        nested.Shown += (sender, args) =>
                        {
                            try { Assert.False(IsWindowEnabled(floating.Handle)); }
                            catch (Exception error) { failure = error; }
                            finally { nested.DialogResult = DialogResult.Cancel; }
                        };
                        nested.ShowDialog(material);
                        Assert.True(IsWindowEnabled(floating.Handle));
                        verified = true;
                    }
                    catch (Exception error) { failure = error; }
                    finally { material.DialogResult = DialogResult.Cancel; }
                }));
                panel.ShowMaterialSelectionDialog(new System.Collections.Generic.List<string> { "PET" }, "", "Job",
                    "90", "80", "0", false, null, null, 1, false, -1, out _);
                Assert.Null(failure);
                Assert.True(verified);
                Assert.True(IsWindowEnabled(host.Handle));
                Assert.True(IsWindowEnabled(floating.Handle));
            }
            finally
            {
                var floating = Application.OpenForms.OfType<FloatingDropZoneForm>().SingleOrDefault();
                floating?.Dispose();
                if (typeof(FileRenamePanel).GetField("_presenter", flags).GetValue(panel) is FileRenamePanelPresenter presenter)
                {
                    var onExit = typeof(FileRenamePanelPresenter).GetMethod("OnApplicationExit", flags);
                    Application.ApplicationExit -= (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), presenter, onExit);
                }
                AppSettings.ResetForTesting();
                Environment.SetEnvironmentVariable("CODEX_APPDATA_ROOT", previousRoot);
            }
        }


        [StaFact]
        public void AutomaticMode_CopiesWholeSelectionWhenOneFileIsOnAnotherDrive()
        {
            using var floating = new FloatingDropZoneForm((_, __) => { }, targetDirectory: @"C:\监控");
            var method = typeof(FloatingDropZoneForm).GetMethod("GetBatchDropEffect", BindingFlags.Instance | BindingFlags.NonPublic);
            var paths = new[] { @"C:\A.pdf", @"D:\B.pdf" };
            Assert.Equal(DragDropEffects.Copy, method.Invoke(floating, new object[]
            {
                paths, DragDropEffects.Copy | DragDropEffects.Move
            }));
            Assert.Equal(DragDropEffects.None, method.Invoke(floating, new object[] { paths, DragDropEffects.Move }));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ConfirmedOverwrite_ReplacesTargetAndNotifiesMonitor(bool move)
        {
            string root = Path.Combine(Path.GetTempPath(), "FloatingDropReplace_" + Guid.NewGuid().ToString("N"));
            string target = Directory.CreateDirectory(Path.Combine(root, "target")).FullName;
            string source = Path.Combine(root, "job.pdf");
            string destination = Path.Combine(target, "job.pdf");
            File.WriteAllText(source, "新版");
            File.WriteAllText(destination, "旧版");
            var monitor = new FileMonitor();
            try
            {
                var arrival = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                monitor.FileChanged += (sender, args) =>
                {
                    if (string.Equals(args.FilePath, destination, StringComparison.OrdinalIgnoreCase))
                        arrival.TrySetResult(true);
                };
                monitor.StartMonitoring(target);
                typeof(FileRenamePanel).GetMethod("TransferDroppedPdf", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { source, destination, move, true });

                Assert.Equal("新版", File.ReadAllText(destination));
                Assert.Equal(!move, File.Exists(source));
                Assert.Same(arrival.Task, await Task.WhenAny(arrival.Task, Task.Delay(5000)));
                Assert.Single(Directory.GetFiles(target));
            }
            finally
            {
                monitor.Dispose();
            }
        }

        [WinFormsTheory]
        [InlineData(DropOperationMode.ForceCopy, false)]
        [InlineData(DropOperationMode.ForceMove, true)]
        [InlineData(DropOperationMode.Default, true)]
        public async Task OneDrop_TransfersBothPdfsWithOneOperation(DropOperationMode mode, bool move)
        {
            string root = Path.Combine(Path.GetTempPath(), "FloatingBatchDrop_" + Guid.NewGuid().ToString("N"));
            string source = Directory.CreateDirectory(Path.Combine(root, "source")).FullName;
            string target = Directory.CreateDirectory(Path.Combine(root, "target")).FullName;
            string previousRoot = Environment.GetEnvironmentVariable("CODEX_APPDATA_ROOT");
            Environment.SetEnvironmentVariable("CODEX_APPDATA_ROOT", Path.Combine(root, "settings"));
            AppSettings.ResetForTesting();
            AppSettings.Initialize(new FileLogger(Path.Combine(root, "logs")));

            var monitor = new FileMonitor();
            try
            {
                using var pdfs = new MaterialSelectionPreviewData();
                string first = Path.Combine(source, "A.pdf");
                string second = Path.Combine(source, "B.PDF");
                string other = Path.Combine(source, "说明.txt");
                string alreadyInTarget = Path.Combine(target, "原有.pdf");
                File.Copy(pdfs.FilePaths[0], first);
                File.Copy(pdfs.FilePaths[1], second);
                File.Copy(pdfs.FilePaths[2], alreadyInTarget);
                File.WriteAllText(other, "说明");

                var arrived = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
                monitor.FileChanged += (sender, args) => arrived.TryAdd(args.FilePath, 0);
                monitor.StartMonitoring(target);
                using var panel = new FileRenamePanel();
                Task import = null;
                int callbacks = 0;
                using var floating = new FloatingDropZoneForm((files, effect) =>
                {
                    callbacks++;
                    Assert.Equal(move ? DragDropEffects.Move : DragDropEffects.Copy, effect);
                    Assert.Equal(new[] { first, second, alreadyInTarget }, files);
                    import = panel.ImportDroppedPdfsAsync(files, target, effect);
                }, () => mode, target);

                var data = new DataObject(DataFormats.FileDrop, new[] { other, first, second, first, alreadyInTarget });
                var args = new DragEventArgs(data, 0, 0, 0, DragDropEffects.Copy | DragDropEffects.Move, DragDropEffects.None);
                typeof(FloatingDropZoneForm).GetMethod("OnDragDrop", BindingFlags.Instance | BindingFlags.NonPublic,
                    null, new[] { typeof(object), typeof(DragEventArgs) }, null)
                    .Invoke(floating, new object[] { floating, args });
                Assert.Equal(1, callbacks);
                Assert.NotNull(import);
                await import;

                string[] expected = { Path.Combine(target, "A.pdf"), Path.Combine(target, "B.PDF") };
                foreach (string path in expected)
                {
                    using var doc = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfReader(path));
                    Assert.True(doc.GetNumberOfPages() > 0);
                }
                var deadline = DateTime.UtcNow.AddSeconds(5);
                while (!expected.All(arrived.ContainsKey) && DateTime.UtcNow < deadline)
                    await Task.Delay(50);
                Assert.All(expected, path => Assert.True(arrived.ContainsKey(path), "监控没有收到文件到达事件"));

                Assert.Equal(!move, File.Exists(first));
                Assert.Equal(!move, File.Exists(second));
                Assert.True(File.Exists(other));
                Assert.True(File.Exists(alreadyInTarget));
                Assert.Equal(3, Directory.GetFiles(target).Length);
            }
            finally
            {
                monitor.Dispose();
                AppSettings.ResetForTesting();
                Environment.SetEnvironmentVariable("CODEX_APPDATA_ROOT", previousRoot);
            }
        }
    }
}
