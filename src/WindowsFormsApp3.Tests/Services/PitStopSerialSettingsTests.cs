using System;
using System.IO;
using Newtonsoft.Json.Linq;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Services;
using WindowsFormsApp3.Utils;
using Xunit;

namespace WindowsFormsApp3.Tests.Services
{
    [Collection("AppSettingsSerial")]
    public class PitStopSerialSettingsTests
    {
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

                service.PitStopSerialOptions = new PitStopSerialOptions
                {
                    Enabled = true,
                    AutoCopy = false,
                    Left = -1170,
                    Top = 135,
                    WorkDirectory = @"\\车间\印前"
                };
                service.CommitChanges();
                service.Dispose();
                service = new ApplicationSettingsService(logger);

                Assert.True(service.PitStopSerialOptions.Enabled);
                Assert.False(service.PitStopSerialOptions.AutoCopy);
                Assert.Equal(-1170, service.PitStopSerialOptions.Left);
                Assert.Equal(135, service.PitStopSerialOptions.Top);
                Assert.Equal(@"\\车间\印前", service.PitStopSerialOptions.WorkDirectory);
                Assert.Equal(178, service.MaterialFormX);
                Assert.Equal(479, service.MaterialFormY);
            }
            finally
            {
                service?.Dispose();
                Environment.SetEnvironmentVariable("CODEX_APPDATA_ROOT", originalRoot);
            }
        }
    }
}
