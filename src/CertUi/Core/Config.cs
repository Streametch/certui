using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace CertUi.Core
{
    public sealed class AppConfig
    {
        public int Version { get; set; } = 1;
        public string Hosts { get; set; } = "";
        public List<int> SelectedPorts { get; set; } = new List<int> { 443, 465, 993, 995 };
        public int? CustomPort { get; set; }
        public PortMode CustomMode { get; set; } = PortMode.Tls;
        public double? WindowWidth { get; set; }
        public double? WindowHeight { get; set; }
        public double? WindowLeft { get; set; }
        public double? WindowTop { get; set; }
        public bool WindowMaximized { get; set; }
        public List<string> HostsHistory { get; set; } = new List<string>();
        public bool AutoCheck { get; set; }
        public int AutoIntervalMinutes { get; set; } = AutoCheckInterval.DefaultMinutes;
    }

    public static class ConfigStore
    {
        public static AppConfig Defaults()
        {
            return new AppConfig();
        }

        public static AppConfig Normalize(IDictionary<string, object> raw)
        {
            var lookup = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            if (raw != null)
            {
                foreach (KeyValuePair<string, object> pair in raw)
                {
                    if (pair.Key != null)
                    {
                        lookup[pair.Key] = pair.Value;
                    }
                }
            }

            var cfg = new AppConfig { Version = 1 };

            object value;
            if (lookup.TryGetValue("hosts", out value) && value is string hostsText)
            {
                cfg.Hosts = hostsText;
            }
            else
            {
                cfg.Hosts = "";
            }

            if (lookup.TryGetValue("selected_ports", out value) && value is IEnumerable && !(value is string))
            {
                var ports = new List<int>();
                foreach (object item in (IEnumerable)value)
                {
                    int port;
                    if (TryGetPort(item, out port) && !ports.Contains(port))
                    {
                        ports.Add(port);
                    }
                }
                cfg.SelectedPorts = ports;
            }
            else
            {
                cfg.SelectedPorts = new List<int>(new AppConfig().SelectedPorts);
            }

            if (lookup.TryGetValue("custom_port", out value))
            {
                int port;
                cfg.CustomPort = TryGetPort(value, out port) ? (int?)port : null;
            }

            if (lookup.TryGetValue("custom_mode", out value) && value is string modeText)
            {
                PortMode mode;
                cfg.CustomMode = PortModes.TryParse(modeText, out mode) ? mode : PortMode.Tls;
            }
            else
            {
                cfg.CustomMode = PortMode.Tls;
            }

            cfg.WindowWidth = GetFiniteDouble(lookup, "window_width");
            cfg.WindowHeight = GetFiniteDouble(lookup, "window_height");
            cfg.WindowLeft = GetFiniteDouble(lookup, "window_left");
            cfg.WindowTop = GetFiniteDouble(lookup, "window_top");

            if (lookup.TryGetValue("window_maximized", out value) && value is bool maximized)
            {
                cfg.WindowMaximized = maximized;
            }

            if (lookup.TryGetValue("auto_check", out value) && value is bool autoCheck)
            {
                cfg.AutoCheck = autoCheck;
            }

            if (lookup.TryGetValue("auto_interval_minutes", out value))
            {
                int minutes;
                if (value is int)
                {
                    minutes = (int)value;
                    cfg.AutoIntervalMinutes = AutoCheckInterval.Clamp(minutes);
                }
                else if (value is long longValue)
                {
                    if (longValue >= int.MinValue && longValue <= int.MaxValue)
                    {
                        cfg.AutoIntervalMinutes = AutoCheckInterval.Clamp((int)longValue);
                    }
                    else
                    {
                        cfg.AutoIntervalMinutes = longValue > 0
                            ? AutoCheckInterval.MaxMinutes
                            : AutoCheckInterval.MinMinutes;
                    }
                }
                else if (value is double doubleValue
                    && !double.IsNaN(doubleValue)
                    && !double.IsInfinity(doubleValue))
                {
                    cfg.AutoIntervalMinutes = AutoCheckInterval.Clamp((int)Math.Floor(doubleValue));
                }
                else
                {
                    cfg.AutoIntervalMinutes = AutoCheckInterval.DefaultMinutes;
                }
            }

            if (lookup.TryGetValue("hosts_history", out value)
                && value is IEnumerable
                && !(value is string))
            {
                var entries = new List<string>();
                foreach (object item in (IEnumerable)value)
                {
                    string text = item as string;
                    if (text != null)
                    {
                        entries.Add(text);
                    }
                }
                cfg.HostsHistory = HostHistory.Normalize(entries);
            }
            else
            {
                cfg.HostsHistory = new List<string>();
            }

            return cfg;
        }

        public static AppConfig Load(string path = null)
        {
            string configPath = string.IsNullOrEmpty(path) ? DefaultConfigPath() : path;
            try
            {
                string text = File.ReadAllText(configPath, Encoding.UTF8);
                object parsed = Json.Parse(text);
                var dictionary = parsed as Dictionary<string, object>;
                if (dictionary == null)
                {
                    return Defaults();
                }
                return Normalize(dictionary);
            }
            catch (Exception)
            {
                return Defaults();
            }
        }

        public static void Save(AppConfig config, string path = null)
        {
            string configPath = string.IsNullOrEmpty(path) ? DefaultConfigPath() : path;
            AppConfig cfg = Normalize(ToRawDictionary(config));

            var output = new Dictionary<string, object>
            {
                { "version", 1 },
                { "hosts", cfg.Hosts ?? "" },
                { "hosts_history", cfg.HostsHistory ?? new List<string>() },
                { "selected_ports", cfg.SelectedPorts },
                { "custom_port", cfg.CustomPort.HasValue ? (object)cfg.CustomPort.Value : null },
                { "custom_mode", PortModes.ToKey(cfg.CustomMode) },
                { "window_width", cfg.WindowWidth.HasValue ? (object)cfg.WindowWidth.Value : null },
                { "window_height", cfg.WindowHeight.HasValue ? (object)cfg.WindowHeight.Value : null },
                { "window_left", cfg.WindowLeft.HasValue ? (object)cfg.WindowLeft.Value : null },
                { "window_top", cfg.WindowTop.HasValue ? (object)cfg.WindowTop.Value : null },
                { "window_maximized", cfg.WindowMaximized },
                { "auto_check", cfg.AutoCheck },
                { "auto_interval_minutes", cfg.AutoIntervalMinutes },
            };
            string json = Json.Serialize(output);

            string directory = Path.GetDirectoryName(Path.GetFullPath(configPath));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = configPath + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(tempPath, json, new UTF8Encoding(false));
                if (File.Exists(configPath))
                {
                    File.Replace(tempPath, configPath, null);
                }
                else
                {
                    File.Move(tempPath, configPath);
                }
            }
            catch (Exception)
            {
                try
                {
                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }
                }
                catch (Exception)
                {
                }
                throw;
            }
        }

        public static string DefaultConfigPath(string baseDir = null)
        {
            string dir = string.IsNullOrEmpty(baseDir) ? AppDomain.CurrentDomain.BaseDirectory : baseDir;
            try
            {
                string probe = Path.Combine(
                    dir,
                    ".certui-write-probe-" + Process.GetCurrentProcess().Id + "-" + Guid.NewGuid().ToString("N") + ".tmp");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return Path.Combine(dir, "config.json");
            }
            catch (Exception)
            {
                string appData = Environment.GetEnvironmentVariable("APPDATA");
                if (string.IsNullOrEmpty(appData))
                {
                    appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                }
                return Path.Combine(appData, "certui", "config.json");
            }
        }

        private static Dictionary<string, object> ToRawDictionary(AppConfig config)
        {
            var raw = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            if (config == null)
            {
                return raw;
            }
            raw["hosts"] = config.Hosts;
            raw["hosts_history"] = config.HostsHistory;
            raw["selected_ports"] = config.SelectedPorts;
            raw["custom_port"] = config.CustomPort;
            raw["custom_mode"] = PortModes.ToKey(config.CustomMode);
            raw["window_width"] = config.WindowWidth;
            raw["window_height"] = config.WindowHeight;
            raw["window_left"] = config.WindowLeft;
            raw["window_top"] = config.WindowTop;
            raw["window_maximized"] = config.WindowMaximized;
            raw["auto_check"] = config.AutoCheck;
            raw["auto_interval_minutes"] = config.AutoIntervalMinutes;
            return raw;
        }

        private static double? GetFiniteDouble(Dictionary<string, object> lookup, string key)
        {
            object value;
            if (!lookup.TryGetValue(key, out value) || value == null)
            {
                return null;
            }
            if (value is double d)
            {
                if (double.IsNaN(d) || double.IsInfinity(d))
                {
                    return null;
                }
                return d;
            }
            if (value is int i)
            {
                return i;
            }
            if (value is long l)
            {
                return l;
            }
            return null;
        }

        private static bool TryGetPort(object value, out int port)
        {
            port = 0;
            if (value is int i)
            {
                if (i >= 1 && i <= 65535)
                {
                    port = i;
                    return true;
                }
                return false;
            }
            if (value is long l)
            {
                if (l >= 1 && l <= 65535)
                {
                    port = (int)l;
                    return true;
                }
                return false;
            }
            if (value is double d)
            {
                if (!double.IsNaN(d) && !double.IsInfinity(d) && Math.Floor(d) == d && d >= 1 && d <= 65535)
                {
                    port = (int)d;
                    return true;
                }
            }
            return false;
        }
    }
}
