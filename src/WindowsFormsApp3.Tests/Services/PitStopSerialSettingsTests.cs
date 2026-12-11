using System;
using System.IO;
using Newtonsoft.Json.Linq;
using WindowsFormsApp3.Forms.Utils;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Services;
using WindowsFormsApp3.Utils;
using Xunit;

namespace WindowsFormsApp3.Tests.Services
{
    [Collection("AppSettingsSerial")]
    public class PitStopSerialSettingsTests
    {
        [StaFact]
        public void ANewPresetCanBeVerifiedOnItsFirstSaveAndEditingItClearsVerification()
        {
            var previous = new PitStopSerialOptions();
            using var form = new PitStopSerialSettingsForm(previous);
            var name = Assert.Single(form.Controls.Find("PitStopPresetAction", true));
            var version = Assert.Single(form.Controls.Find("PitStopPresetVersion", true));
            var field = Assert.Single(form.Controls.Find("PitStopPresetField", true));
            var variable = Assert.Single(form.Controls.Find("PitStopPresetVariable", true));
            var verified = Assert.IsType<AntdUI.Checkbox>(Assert.Single(form.Controls.Find("PitStopPresetVerified", true)));
            var defaultPrefix = Assert.IsType<AntdUI.Checkbox>(Assert.Single(form.Controls.Find("PitStopDefaultPrefix", true)));

            Assert.False(verified.Enabled);
            name.Text = "添加对象";
            version.Text = "24.03";
            field.Text = "文本";
            Assert.True(verified.Enabled);
            verified.Checked = true;
            defaultPrefix.Checked = true;
            var saved = form.ReadOptions(previous);
            Assert.True(saved.ActionVerified);
            Assert.True(saved.IncludeDetectedPrefix);
            Assert.Equal("添加对象", saved.ActionName);

            variable.Text = "%pagenr%";
            Assert.False(form.ReadOptions(previous).ActionVerified);
            verified.Checked = true;
            Assert.True(form.ReadOptions(previous).ActionVerified);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void OldSettingsKeepTheirWindowPositionWhenSavingPitStopPreferences(bool explicitNull)
        {
            string originalRoot = Environment.GetEnvironmentVariable("CODEX_APPDATA_ROOT");
            string root = Path.Combine(Path.GetTempPath(), "PitStop-settings-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            Environment.SetEnvironmentVariable("CODEX_APPDATA_ROOT", root);
            ApplicationSettingsService service = null;
            try
            {
                string settingsPath = Path.Combine(root, "application_settings.json");
                var legacy = new JObject { ["MaterialFormX"] = 178, ["MaterialFormY"] = 479 };
                if (explicitNull)
                    legacy["PitStopSerialOptions"] = JValue.CreateNull();
                File.WriteAllText(settingsPath, legacy.ToString());

                var logger = new FileLogger(Path.Combine(root, "test.log"));
                service = new ApplicationSettingsService(logger);
                Assert.False(service.PitStopSerialOptions.Enabled);
                Assert.False(service.PitStopSerialOptions.AutoCopy);
                Assert.False(service.PitStopSerialOptions.AutoFillPreflight);

                service.PitStopSerialOptions = new PitStopSerialOptions
                {
                    Enabled = true,
                    AutoCopy = false,
                    AutoFillPreflight = true,
                    IncludeDetectedPrefix = true,
                    Left = -1170,
                    Top = 135,
                    BackupDirectory = @"\\车间\印前\备份"
                };
                service.CommitChanges();
                service.Dispose();
                service = new ApplicationSettingsService(logger);

                Assert.True(service.PitStopSerialOptions.Enabled);
                Assert.False(service.PitStopSerialOptions.AutoCopy);
                Assert.True(service.PitStopSerialOptions.AutoFillPreflight);
                Assert.True(service.PitStopSerialOptions.IncludeDetectedPrefix);
                Assert.Equal(-1170, service.PitStopSerialOptions.Left);
                Assert.Equal(135, service.PitStopSerialOptions.Top);
                Assert.Equal(@"\\车间\印前\备份", service.PitStopSerialOptions.BackupDirectory);
                Assert.Equal(178, service.MaterialFormX);
                Assert.Equal(479, service.MaterialFormY);
            }
            finally
            {
                service?.Dispose();
                Environment.SetEnvironmentVariable("CODEX_APPDATA_ROOT", originalRoot);
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            }
        }

        [Fact]
        public void AtomicUpdateIsolatesConcurrentClonesAndDisposeCommitsPendingChanges()
        {
            string originalRoot = Environment.GetEnvironmentVariable("CODEX_APPDATA_ROOT");
            string root = Path.Combine(Path.GetTempPath(), "PitStop-settings-dispose-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            Environment.SetEnvironmentVariable("CODEX_APPDATA_ROOT", root);
            ApplicationSettingsService service = null;
            try
            {
                var logger = new FileLogger(Path.Combine(root, "test.log"));
                service = new ApplicationSettingsService(logger);

                var snapshot = service.PitStopSerialOptions;
                snapshot.Left = 9999; // 修改外部副本不应直接污染内部存储
                Assert.Null(service.PitStopSerialOptions.Left);

                service.UpdatePitStopSerialOptions(o => { o.Enabled = true; o.Left = 320; o.Top = 180; });
                // 不手动 CommitChanges，直接 Dispose 必须能安全落盘且不因定时器已释放而异常
                service.Dispose();
                service = null;

                service = new ApplicationSettingsService(logger);
                Assert.True(service.PitStopSerialOptions.Enabled);
                Assert.Equal(320, service.PitStopSerialOptions.Left);
                Assert.Equal(180, service.PitStopSerialOptions.Top);
            }
            finally
            {
                service?.Dispose();
                Environment.SetEnvironmentVariable("CODEX_APPDATA_ROOT", originalRoot);
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            }
        }

        [StaFact]
        public void BackupDirectorySettingPreservesOtherOptionsAndCleansOnlyUnusedFiles()
        {
            string backupRoot = Path.Combine(Path.GetTempPath(), "PitStop-backup-setting-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(backupRoot);
            string activeBackup = Path.Combine(backupRoot, "[原稿备份]_active.pdf");
            string staleBackup = Path.Combine(backupRoot, "[原稿备份]_stale.pdf");
            string workSubDir = Path.Combine(backupRoot, "TaggedWork", "20261211090000_aaaaaa");
            Directory.CreateDirectory(workSubDir);
            string staleWorkCopy = Path.Combine(workSubDir, "old_job.pdf");
            File.WriteAllText(activeBackup, "active");
            File.WriteAllText(staleBackup, "stale");
            File.WriteAllText(staleWorkCopy, "stale-work");

            try
            {
                var previous = new PitStopSerialOptions
                {
                    Enabled = true,
                    DockEdge = PitStopDockEdge.Right,
                    DockPinned = true,
                    SendToMonitorCopy = true,
                    AutoTagFirstCodeColor = false,
                    BackupDirectory = backupRoot
                };

                using var form = new PitStopSerialSettingsForm(previous, activeBackup);
                Assert.Empty(form.Controls.Find("PitStopWorkDirectory", true));
                var backupInput = Assert.Single(form.Controls.Find("PitStopBackupDirectory", true));
                var statusLabel = Assert.Single(form.Controls.Find("PitStopBackupStatus", true));
                var cleanBtn = Assert.Single(form.Controls.Find("PitStopCleanBackupDirectory", true));

                Assert.Equal(backupRoot, backupInput.Text);
                Assert.Contains("3 个", statusLabel.Text);

                var onClick = typeof(System.Windows.Forms.Control).GetMethod(
                    "OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                onClick.Invoke(cleanBtn, new object[] { EventArgs.Empty });

                // 当前正在使用的原稿备份被保护跳过，其余冗余备份与 TaggedWork 子目录均被清理
                Assert.True(File.Exists(activeBackup));
                Assert.False(File.Exists(staleBackup));
                Assert.False(File.Exists(staleWorkCopy));
                Assert.False(Directory.Exists(workSubDir));
                Assert.Contains("1 个", statusLabel.Text);

                string nextDir = Path.Combine(backupRoot, "NextDir");
                backupInput.Text = nextDir;
                var saved = form.ReadOptions(previous);
                Assert.Equal(nextDir, saved.BackupDirectory);
                Assert.Equal(PitStopDockEdge.Right, saved.DockEdge);
                Assert.True(saved.DockPinned);
                Assert.True(saved.SendToMonitorCopy);
                Assert.False(saved.AutoTagFirstCodeColor);
            }
            finally
            {
                try { if (Directory.Exists(backupRoot)) Directory.Delete(backupRoot, true); } catch { }
            }
        }
    }
}
