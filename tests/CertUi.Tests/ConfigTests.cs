using System;
using System.Collections.Generic;
using System.IO;
using CertUi.Core;
using Xunit;

namespace CertUi.Tests
{
    public class ConfigTests
    {
        [Fact]
        public void Load_MissingFile_ReturnsDefaults()
        {
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
            AppConfig cfg = ConfigStore.Load(path);
            Assert.Equal("", cfg.Hosts);
            Assert.Equal(new[] { 443, 465, 993, 995 }, cfg.SelectedPorts);
            Assert.Null(cfg.CustomPort);
            Assert.Equal(PortMode.Tls, cfg.CustomMode);
            Assert.Equal(1, cfg.Version);
            Assert.Empty(cfg.HostsHistory);
            Assert.False(cfg.AutoCheck);
            Assert.Equal(1, cfg.AutoIntervalMinutes);
        }

        [Fact]
        public void Normalize_AutoCheckFields_ClampsInterval()
        {
            AppConfig cfg = ConfigStore.Normalize(new Dictionary<string, object>
            {
                { "auto_check", true },
                { "auto_interval_minutes", 0L },
            });
            Assert.True(cfg.AutoCheck);
            Assert.Equal(1, cfg.AutoIntervalMinutes);

            cfg = ConfigStore.Normalize(new Dictionary<string, object>
            {
                { "auto_check", "yes" },
                { "auto_interval_minutes", 99L },
            });
            Assert.False(cfg.AutoCheck);
            Assert.Equal(60, cfg.AutoIntervalMinutes);

            cfg = ConfigStore.Normalize(new Dictionary<string, object>
            {
                { "auto_interval_minutes", "bad" },
            });
            Assert.Equal(1, cfg.AutoIntervalMinutes);

            cfg = ConfigStore.Normalize(new Dictionary<string, object>
            {
                { "auto_interval_minutes", 15L },
            });
            Assert.Equal(15, cfg.AutoIntervalMinutes);
        }

        [Fact]
        public void Normalize_HostsHistory_DedupesAndLimits()
        {
            var raw = new Dictionary<string, object>
            {
                {
                    "hosts_history",
                    new List<object>
                    {
                        " example.com ", "", 123, "EXAMPLE.com", "a.example", null,
                    }
                },
            };
            AppConfig cfg = ConfigStore.Normalize(raw);
            Assert.Equal(new[] { "example.com", "a.example" }, cfg.HostsHistory);

            var many = new List<object>();
            for (int i = 0; i < 25; i++)
            {
                many.Add("host" + i.ToString() + ".example");
            }
            var capped = ConfigStore.Normalize(new Dictionary<string, object> { { "hosts_history", many } });
            Assert.Equal(HostHistory.MaxItems, capped.HostsHistory.Count);
            Assert.Equal("host0.example", capped.HostsHistory[0]);
        }

        [Fact]
        public void Load_CorruptJson_ReturnsDefaults()
        {
            string dir = Path.Combine(Path.GetTempPath(), "certui-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "config.json");
                File.WriteAllText(path, "{not json");
                AppConfig cfg = ConfigStore.Load(path);
                Assert.Equal("", cfg.Hosts);
                Assert.Equal(new[] { 443, 465, 993, 995 }, cfg.SelectedPorts);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void Load_PythonFormat_IsCompatible()
        {
            string dir = Path.Combine(Path.GetTempPath(), "certui-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "config.json");
                File.WriteAllText(
                    path,
                    "{\"version\":1,\"hosts\":\"example.com\",\"selected_ports\":[443,993],"
                    + "\"custom_port\":8443,\"custom_mode\":\"smtp\",\"window_geometry\":\"base64==\"}");
                AppConfig cfg = ConfigStore.Load(path);
                Assert.Equal("example.com", cfg.Hosts);
                Assert.Equal(new[] { 443, 993 }, cfg.SelectedPorts);
                Assert.Equal(8443, cfg.CustomPort);
                Assert.Equal(PortMode.Smtp, cfg.CustomMode);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void Load_PascalCaseKeys_AreAccepted()
        {
            var raw = new Dictionary<string, object>
            {
                { "Hosts", "a.example" },
                { "Selected_Ports", new List<object> { 465L } },
                { "Custom_Port", null },
                { "Window_Maximized", true },
            };
            AppConfig cfg = ConfigStore.Normalize(raw);
            Assert.Equal("a.example", cfg.Hosts);
            Assert.Equal(new[] { 465 }, cfg.SelectedPorts);
            Assert.Null(cfg.CustomPort);
            Assert.True(cfg.WindowMaximized);
        }

        [Fact]
        public void Normalize_DropsInvalidValues()
        {
            var raw = new Dictionary<string, object>
            {
                { "hosts", 123 },
                { "selected_ports", new List<object> { 443L, "x", 70000L, -1L, 443L } },
                { "custom_port", "bad" },
                { "custom_mode", "ftp" },
                { "window_width", "bad" },
                { "window_height", double.NaN },
                { "window_maximized", "yes" },
            };
            AppConfig cfg = ConfigStore.Normalize(raw);
            Assert.Equal(1, cfg.Version);
            Assert.Equal("", cfg.Hosts);
            Assert.Equal(new[] { 443 }, cfg.SelectedPorts);
            Assert.Null(cfg.CustomPort);
            Assert.Equal(PortMode.Tls, cfg.CustomMode);
            Assert.Null(cfg.WindowWidth);
            Assert.Null(cfg.WindowHeight);
            Assert.False(cfg.WindowMaximized);
        }

        [Fact]
        public void SaveLoad_Roundtrip()
        {
            string dir = Path.Combine(Path.GetTempPath(), "certui-tests-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(dir, "sub", "config.json");
            try
            {
                var cfg = new AppConfig
                {
                    Hosts = "example.com",
                    SelectedPorts = new List<int> { 443, 993 },
                    CustomPort = 8443,
                    CustomMode = PortMode.Smtp,
                    WindowWidth = 1100,
                    WindowHeight = 600,
                    WindowLeft = 100,
                    WindowTop = 80,
                    WindowMaximized = true,
                    HostsHistory = new List<string> { "example.com, smtp.gmail.com", "mail.example.com" },
                    AutoCheck = true,
                    AutoIntervalMinutes = 15,
                };
                ConfigStore.Save(cfg, path);
                string text = File.ReadAllText(path);
                Assert.Contains("\"selected_ports\"", text);
                Assert.Contains("\"custom_mode\"", text);
                Assert.Contains("\"hosts_history\"", text);
                Assert.Contains("\"auto_check\"", text);
                Assert.Contains("\"auto_interval_minutes\"", text);
                Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path), "*.tmp*"));

                AppConfig loaded = ConfigStore.Load(path);
                Assert.Equal("example.com", loaded.Hosts);
                Assert.Equal(new[] { 443, 993 }, loaded.SelectedPorts);
                Assert.Equal(8443, loaded.CustomPort);
                Assert.Equal(PortMode.Smtp, loaded.CustomMode);
                Assert.Equal(
                    new[] { "example.com, smtp.gmail.com", "mail.example.com" },
                    loaded.HostsHistory);
                Assert.True(loaded.AutoCheck);
                Assert.Equal(15, loaded.AutoIntervalMinutes);
                Assert.Equal(1100, loaded.WindowWidth);
                Assert.Equal(600, loaded.WindowHeight);
                Assert.Equal(100, loaded.WindowLeft);
                Assert.Equal(80, loaded.WindowTop);
                Assert.True(loaded.WindowMaximized);
                Assert.Equal(1, loaded.Version);
            }
            finally
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                }
            }
        }

        [Fact]
        public void DefaultConfigPath_WritableDir_ReturnsConfigNextToExe()
        {
            string dir = Path.Combine(Path.GetTempPath(), "certui-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                Assert.Equal(Path.Combine(dir, "config.json"), ConfigStore.DefaultConfigPath(dir));
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void DefaultConfigPath_UnwritableBase_FallsBackToAppData()
        {
            string dir = Path.Combine(Path.GetTempPath(), "certui-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string fileAsDir = Path.Combine(dir, "not-a-dir");
            File.WriteAllText(fileAsDir, "x");
            string oldAppData = Environment.GetEnvironmentVariable("APPDATA");
            string fakeAppData = Path.Combine(dir, "appdata");
            Environment.SetEnvironmentVariable("APPDATA", fakeAppData);
            try
            {
                string result = ConfigStore.DefaultConfigPath(fileAsDir);
                Assert.Equal(Path.Combine(fakeAppData, "certui", "config.json"), result);
            }
            finally
            {
                Environment.SetEnvironmentVariable("APPDATA", oldAppData);
                Directory.Delete(dir, true);
            }
        }
    }
}
