using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CertUi.Core;

namespace CertUi
{
    public partial class MainWindow : Window
    {
        private readonly AppConfig _config;
        private readonly string _configPath;
        private readonly ObservableCollection<ResultRow> _rows = new ObservableCollection<ResultRow>();
        private readonly ObservableCollection<string> _hostHistory = new ObservableCollection<string>();
        private readonly List<ProbeResult> _completed = new List<ProbeResult>();
        private readonly Dictionary<int, CheckBox> _portChecks = new Dictionary<int, CheckBox>();
        private readonly DispatcherTimer _autoTimer = new DispatcherTimer();
        private readonly DispatcherTimer _countdownTimer = new DispatcherTimer();
        private readonly DispatcherTimer _copyFeedbackTimer = new DispatcherTimer();
        private readonly Dictionary<string, DnsInfo> _dnsCache = new Dictionary<string, DnsInfo>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, string> _lastStatuses = new Dictionary<string, string>();
        private NotificationWindow _notificationWindow;
        private volatile bool _closed;
        private bool _checking;
        private bool _autoEnabled;
        private string _summaryText = "Готово";
        private DateTimeOffset? _nextAutoCheckAt;
        private string _dnsHost;
        private DnsInfo _dnsInfo;
        private int _dnsRequestVersion;

        public MainWindow()
        {
            InitializeComponent();
            _autoTimer.Tick += AutoTimer_Tick;
            _countdownTimer.Interval = TimeSpan.FromSeconds(1);
            _countdownTimer.Tick += CountdownTimer_Tick;
            _copyFeedbackTimer.Interval = TimeSpan.FromSeconds(2);
            _copyFeedbackTimer.Tick += (sender, args) =>
            {
                _copyFeedbackTimer.Stop();
                CopyFeedbackText.Text = "";
            };

            _configPath = ConfigStore.DefaultConfigPath();
            _config = ConfigStore.Load(_configPath);

            InitUiFromConfig();
        }

        private void SetSummary(string text)
        {
            _summaryText = text ?? "";
            UpdateStatusDisplay();
        }

        private void UpdateStatusDisplay()
        {
            TimeSpan? remaining = null;
            if (_autoEnabled && _nextAutoCheckAt.HasValue)
            {
                remaining = _nextAutoCheckAt.Value - DateTimeOffset.Now;
            }
            StatusText.Text = AutoCheckStatus.BuildStatusLine(_summaryText, _autoEnabled, remaining);
        }

        private void CountdownTimer_Tick(object sender, EventArgs e)
        {
            if (_closed)
            {
                _countdownTimer.Stop();
                return;
            }
            UpdateStatusDisplay();
        }

        private async void ShowDnsForHost(string host)
        {
            int version = ++_dnsRequestVersion;
            _dnsHost = host;
            if (string.IsNullOrEmpty(host))
            {
                _dnsInfo = null;
                UpdateDnsDisplay();
                return;
            }

            DnsInfo cached;
            if (_dnsCache.TryGetValue(host, out cached))
            {
                _dnsInfo = cached;
                UpdateDnsDisplay();
                return;
            }

            _dnsInfo = null;
            UpdateDnsDisplay();
            DnsInfo info;
            try
            {
                info = await Task.Run(() => DnsLookup.Lookup(host, TimeSpan.FromSeconds(3)));
            }
            catch (Exception ex)
            {
                info = new DnsInfo { Host = host, Error = ex.Message };
            }
            if (_closed || version != _dnsRequestVersion)
            {
                return;
            }
            _dnsCache[host] = info;
            _dnsInfo = info;
            UpdateDnsDisplay();
        }

        private void UpdateDnsDisplay()
        {
            IpStatusText.Inlines.Clear();
            MxStatusText.Inlines.Clear();
            if (string.IsNullOrEmpty(_dnsHost))
            {
                IpStatusText.Visibility = Visibility.Collapsed;
                MxStatusText.Visibility = Visibility.Collapsed;
                return;
            }
            IpStatusText.Visibility = Visibility.Visible;
            MxStatusText.Visibility = Visibility.Visible;
            IpStatusText.Inlines.Add(new Run("IP: "));
            MxStatusText.Inlines.Add(new Run("MX: "));

            if (_dnsInfo == null)
            {
                IpStatusText.Inlines.Add(new Run("…"));
                MxStatusText.Inlines.Add(new Run("…"));
                return;
            }

            if (_dnsInfo.Addresses.Count > 0)
            {
                IpStatusText.Inlines.Add(CreateCopyLink(
                    _dnsInfo.AddressDisplayShort,
                    _dnsInfo.AddressDisplay,
                    "IP",
                    "Нажмите, чтобы скопировать IP-адрес"));
            }
            else
            {
                IpStatusText.Inlines.Add(new Run("—"));
            }

            if (_dnsInfo.MxRecords.Count > 0)
            {
                MxStatusText.Inlines.Add(CreateCopyLink(
                    _dnsInfo.MxDisplayShort,
                    _dnsInfo.MxDisplay,
                    "MX",
                    "Нажмите, чтобы скопировать MX-запись"));
            }
            else
            {
                MxStatusText.Inlines.Add(new Run("—"));
            }
        }

        private Hyperlink CreateCopyLink(string text, string fullText, string kind, string tooltip)
        {
            var link = new Hyperlink(new Run(text))
            {
                ToolTip = tooltip + "\n" + fullText,
                Tag = new Tuple<string, string>(kind, fullText),
                // Внешне обычный текст: без синего цвета и подчёркивания,
                // но клик по-прежнему копирует значение в буфер.
                Foreground = Brushes.Black,
                TextDecorations = new TextDecorationCollection(),
                Cursor = Cursors.Hand,
            };
            link.Click += CopyDnsLink_Click;
            return link;
        }

        private void CopyDnsLink_Click(object sender, RoutedEventArgs e)
        {
            var link = sender as Hyperlink;
            if (link == null)
            {
                return;
            }
            var payload = link.Tag as Tuple<string, string>;
            if (payload == null)
            {
                return;
            }
            if (CopyTextToClipboard(payload.Item2))
            {
                CopyFeedbackText.Text = payload.Item1 + " скопирован";
                _copyFeedbackTimer.Stop();
                _copyFeedbackTimer.Start();
            }
        }

        private static bool CopyTextToClipboard(string text)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    Clipboard.SetText(text ?? "");
                    return true;
                }
                catch (Exception)
                {
                    Thread.Sleep(30);
                }
            }
            return false;
        }

        private void InitUiFromConfig()
        {
            _hostHistory.Clear();
            foreach (string entry in HostHistory.Normalize(_config.HostsHistory))
            {
                _hostHistory.Add(entry);
            }
            HostsBox.ItemsSource = _hostHistory;
            HostsBox.Text = _config.Hosts ?? "";

            foreach (PortSpec spec in Presets.Ports)
            {
                var checkBox = new CheckBox
                {
                    Content = spec.Port.ToString(CultureInfo.InvariantCulture),
                    ToolTip = PortModes.Label(spec.Mode),
                    Margin = new Thickness(0, 0, 10, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    IsChecked = _config.SelectedPorts.Contains(spec.Port),
                };
                _portChecks[spec.Port] = checkBox;
                PortsPanel.Children.Add(checkBox);
            }

            foreach (PortMode mode in new[] { PortMode.Tls, PortMode.Smtp, PortMode.Imap, PortMode.Pop3 })
            {
                CustomModeBox.Items.Add(new ComboBoxItem
                {
                    Content = PortModes.Label(mode),
                    Tag = mode,
                });
            }
            SelectCustomMode(_config.CustomMode);

            CustomEnabledBox.IsChecked = _config.CustomPort.HasValue;
            CustomPortBox.Text = (_config.CustomPort ?? 8443).ToString(CultureInfo.InvariantCulture);

            if (_config.WindowWidth.HasValue && _config.WindowHeight.HasValue
                && _config.WindowWidth.Value > 0 && _config.WindowHeight.Value > 0)
            {
                Width = _config.WindowWidth.Value;
                Height = _config.WindowHeight.Value;
            }
            if (_config.WindowLeft.HasValue && _config.WindowTop.HasValue)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = _config.WindowLeft.Value;
                Top = _config.WindowTop.Value;
            }
            if (_config.WindowMaximized)
            {
                WindowState = WindowState.Maximized;
            }

            _autoEnabled = _config.AutoCheck;
            AutoIntervalBox.Text = AutoCheckInterval
                .Clamp(_config.AutoIntervalMinutes)
                .ToString(CultureInfo.InvariantCulture);
            UpdateAutoToggleButton();

            ResultsGrid.ItemsSource = _rows;
        }

        private void UpdateAutoToggleButton()
        {
            if (_autoEnabled)
            {
                AutoToggleButton.Content = "■ Стоп";
                AutoToggleButton.ToolTip = "Остановить автоматическую проверку";
            }
            else
            {
                AutoToggleButton.Content = "▶ Запуск";
                AutoToggleButton.ToolTip = "Запустить автоматическую проверку";
            }
            AutoToggleButton.IsEnabled = !_checking || _autoEnabled;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (_autoEnabled && !_closed)
            {
                bool ok = await RunCheckAsync();
                if (!ok && !_closed && _autoEnabled)
                {
                    StopAutoCheckTimers();
                    _autoEnabled = false;
                    UpdateAutoToggleButton();
                }
            }
        }

        private void SelectCustomMode(PortMode mode)
        {
            foreach (object item in CustomModeBox.Items)
            {
                var comboItem = item as ComboBoxItem;
                if (comboItem != null && comboItem.Tag is PortMode && (PortMode)comboItem.Tag == mode)
                {
                    CustomModeBox.SelectedItem = comboItem;
                    return;
                }
            }
            if (CustomModeBox.Items.Count > 0)
            {
                CustomModeBox.SelectedIndex = 0;
            }
        }

        private PortMode GetSelectedCustomMode()
        {
            var item = CustomModeBox.SelectedItem as ComboBoxItem;
            if (item != null && item.Tag is PortMode)
            {
                return (PortMode)item.Tag;
            }
            return PortMode.Tls;
        }

        private List<int> GetSelectedPorts()
        {
            var result = new List<int>();
            foreach (KeyValuePair<int, CheckBox> pair in _portChecks)
            {
                if (pair.Value.IsChecked == true)
                {
                    result.Add(pair.Key);
                }
            }
            return result;
        }

        private void CustomPortBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !e.Text.All(char.IsDigit);
        }

        private async void HostsBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && !HostsBox.IsDropDownOpen)
            {
                e.Handled = true;
                await RunCheckAsync(true);
            }
        }

        private async void CheckButton_Click(object sender, RoutedEventArgs e)
        {
            await RunCheckAsync(true);
        }

        private async void AutoToggleButton_Click(object sender, RoutedEventArgs e)
        {
            if (_closed)
            {
                return;
            }
            if (_autoEnabled)
            {
                StopAutoCheck();
                return;
            }

            _autoEnabled = true;
            UpdateAutoToggleButton();
            NormalizeIntervalBox();

            if (_checking)
            {
                // Ручная проверка уже идёт — после неё автопроверка запустится сама.
                return;
            }

            bool ok = await RunCheckAsync();
            if (!ok && !_closed && _autoEnabled)
            {
                StopAutoCheckTimers();
                _autoEnabled = false;
                UpdateAutoToggleButton();
            }
        }

        private void StopAutoCheckTimers()
        {
            _autoTimer.Stop();
            _countdownTimer.Stop();
            _nextAutoCheckAt = null;
            UpdateStatusDisplay();
        }

        private void StopAutoCheck()
        {
            StopAutoCheckTimers();
            _autoEnabled = false;
            UpdateAutoToggleButton();
            UpdateStatusDisplay();
            if (!_closed)
            {
                SaveConfigSafe();
            }
        }

        private void AutoIntervalBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !e.Text.All(char.IsDigit);
        }

        private void AutoIntervalBox_LostFocus(object sender, RoutedEventArgs e)
        {
            NormalizeIntervalBox();
        }

        private int GetAutoInterval()
        {
            return AutoCheckInterval.ParseOrDefault(AutoIntervalBox.Text);
        }

        private void NormalizeIntervalBox()
        {
            AutoIntervalBox.Text = GetAutoInterval().ToString(CultureInfo.InvariantCulture);
        }

        private void ScheduleAutoTimer()
        {
            _autoTimer.Stop();
            int minutes = GetAutoInterval();
            _autoTimer.Interval = TimeSpan.FromMinutes(minutes);
            _nextAutoCheckAt = DateTimeOffset.Now.AddMinutes(minutes);
            _countdownTimer.Start();
            _autoTimer.Start();
            UpdateStatusDisplay();
        }

        private async void AutoTimer_Tick(object sender, EventArgs e)
        {
            StopAutoCheckTimers();
            if (_closed || !_autoEnabled)
            {
                return;
            }
            if (_checking)
            {
                ScheduleAutoTimer();
                return;
            }
            bool ok = await RunCheckAsync();
            if (!ok && !_closed && _autoEnabled)
            {
                StopAutoCheckTimers();
                _autoEnabled = false;
                UpdateAutoToggleButton();
            }
        }

        private async Task<bool> RunCheckAsync(bool selectHostsAfter = false)
        {
            if (_checking)
            {
                return false;
            }

            List<string> hosts = HostParser.ParseHosts(HostsBox.Text);

            int? customPort = null;
            bool customEnabled = CustomEnabledBox.IsChecked == true;
            if (customEnabled)
            {
                int parsed;
                if (!int.TryParse(
                    CustomPortBox.Text,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out parsed)
                    || parsed < 1 || parsed > 65535)
                {
                    MessageBox.Show(
                        this,
                        "Укажите корректный порт 1..65535.",
                        "certui",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return false;
                }
                customPort = parsed;
            }

            List<PortSpec> specs = HostParser.CollectPorts(
                GetSelectedPorts(),
                customEnabled,
                customPort,
                GetSelectedCustomMode());

            if (hosts.Count == 0)
            {
                MessageBox.Show(
                    this, "Введите хотя бы один домен.", "certui",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            if (specs.Count == 0)
            {
                MessageBox.Show(
                    this, "Выберите хотя бы один порт.", "certui",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            string hostsText = HostsBox.Text ?? "";
            HostHistory.Remember(_hostHistory, hostsText);
            // Обновление ObservableCollection может сбросить Text у редактируемого ComboBox —
            // возвращаем введённую строку на место.
            HostsBox.Text = hostsText;

            _checking = true;
            StopAutoCheckTimers();
            _dnsCache.Clear();
            _dnsHost = null;
            _dnsInfo = null;
            _dnsRequestVersion++;
            UpdateDnsDisplay();
            SetInputsEnabled(false);
            UpdateAutoToggleButton();
            ResultsGrid.CanUserSortColumns = false;

            ICollectionView view = CollectionViewSource.GetDefaultView(_rows);
            view.SortDescriptions.Clear();

            _rows.Clear();
            _completed.Clear();

            var items = new List<ResultRow>();
            foreach (string host in hosts)
            {
                foreach (PortSpec spec in specs)
                {
                    var row = new ResultRow(host, spec);
                    _rows.Add(row);
                    items.Add(row);
                }
            }
            SetSummary(Summary.Build(0, _rows.Count, _completed));

            var semaphore = new SemaphoreSlim(8);
            var tasks = new List<Task>();
            foreach (ResultRow row in items)
            {
                ResultRow captured = row;
                tasks.Add(Task.Run(() => ProbeRowAsync(captured, semaphore)));
            }

            try
            {
                await Task.WhenAll(tasks);
            }
            catch (Exception)
            {
            }

            if (_closed)
            {
                return false;
            }

            _checking = false;
            SetInputsEnabled(true);
            UpdateAutoToggleButton();
            if (selectHostsAfter)
            {
                SelectHostsText();
            }
            ResultsGrid.CanUserSortColumns = true;
            ApplyDefaultSort();

            DateTimeOffset finished = DateTimeOffset.Now;
            List<StatusChangeEntry> changes = StatusChangeTracker.Detect(_lastStatuses, _completed, finished);
            _lastStatuses = StatusChangeTracker.Snapshot(_completed);
            bool autoActive = _autoEnabled;
            if (autoActive && changes.Count > 0)
            {
                ShowNotification(changes);
            }

            SetSummary(Summary.Build(
                _completed.Count, _rows.Count, _completed, finished));
            ShowDnsForHost(hosts.Count > 0 ? hosts[0] : null);
            SaveConfigSafe();
            if (autoActive)
            {
                ScheduleAutoTimer();
            }
            else
            {
                StopAutoCheckTimers();
            }
            return true;
        }

        private void SelectHostsText()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_closed)
                {
                    return;
                }
                HostsBox.Focus();
                HostsBox.ApplyTemplate();
                var textBox = HostsBox.Template.FindName("PART_EditableTextBox", HostsBox) as TextBox;
                if (textBox != null)
                {
                    textBox.Focus();
                    textBox.SelectAll();
                }
            }), DispatcherPriority.Input);
        }

        private void ShowNotification(List<StatusChangeEntry> changes)
        {
            try
            {
                if (_notificationWindow != null)
                {
                    try { _notificationWindow.Close(); } catch (Exception) { }
                    _notificationWindow = null;
                }
                var window = new NotificationWindow(changes, this);
                window.Closed += (sender, args) =>
                {
                    if (ReferenceEquals(_notificationWindow, sender))
                    {
                        _notificationWindow = null;
                    }
                };
                _notificationWindow = window;
                window.Show();
            }
            catch (Exception)
            {
            }
        }

        private async Task ProbeRowAsync(ResultRow row, SemaphoreSlim semaphore)
        {
            await semaphore.WaitAsync().ConfigureAwait(false);
            try
            {
                if (_closed)
                {
                    return;
                }
                ProbeResult result = Probe.Run(
                    row.Host,
                    row.Port,
                    row.Mode,
                    TimeSpan.FromSeconds(Probe.DefaultTimeoutSeconds));
                ApplyResultOnUi(row, result);
            }
            catch (Exception ex)
            {
                ApplyResultOnUi(row, new ProbeResult
                {
                    Host = row.Host,
                    Port = row.Port,
                    Mode = row.Mode,
                    Status = CertStatus.Error,
                    Error = ex.Message,
                    CheckedAt = DateTimeOffset.UtcNow,
                });
            }
            finally
            {
                semaphore.Release();
            }
        }

        private void ApplyResultOnUi(ResultRow row, ProbeResult result)
        {
            if (_closed)
            {
                return;
            }
            try
            {
                Dispatcher.Invoke(new Action(() =>
                {
                    if (_closed)
                    {
                        return;
                    }
                    row.Apply(result);
                    _completed.Add(result);
                    SetSummary(Summary.Build(_completed.Count, _rows.Count, _completed));
                }));
            }
            catch (Exception)
            {
            }
        }

        private void SetInputsEnabled(bool enabled)
        {
            HostsBox.IsEnabled = enabled;
            PortsPanel.IsEnabled = enabled;
            CustomEnabledBox.IsEnabled = enabled;
            CustomPortBox.IsEnabled = enabled;
            CustomModeBox.IsEnabled = enabled;
            AutoIntervalBox.IsEnabled = enabled;
            CheckButton.IsEnabled = enabled;
        }

        private void ApplyDefaultSort()
        {
            ICollectionView view = CollectionViewSource.GetDefaultView(_rows);
            view.SortDescriptions.Clear();
            view.SortDescriptions.Add(new SortDescription("HostText", ListSortDirection.Ascending));
            view.SortDescriptions.Add(new SortDescription("Port", ListSortDirection.Ascending));
        }

        private void SaveConfigSafe()
        {
            try
            {
                var config = new AppConfig
                {
                    Hosts = HostsBox.Text ?? "",
                    SelectedPorts = GetSelectedPorts(),
                    CustomPort = CustomEnabledBox.IsChecked == true ? ParseCustomPortOrDefault() : (int?)null,
                    CustomMode = GetSelectedCustomMode(),
                    WindowMaximized = WindowState == WindowState.Maximized,
                    HostsHistory = _hostHistory.ToList(),
                    AutoCheck = _autoEnabled,
                    AutoIntervalMinutes = GetAutoInterval(),
                };

                Rect bounds = WindowState == WindowState.Maximized
                    ? RestoreBounds
                    : new Rect(Left, Top, Width, Height);
                config.WindowWidth = bounds.Width;
                config.WindowHeight = bounds.Height;
                config.WindowLeft = bounds.Left;
                config.WindowTop = bounds.Top;

                ConfigStore.Save(config, _configPath);
            }
            catch (Exception)
            {
            }
        }

        private int ParseCustomPortOrDefault()
        {
            int parsed;
            if (int.TryParse(
                CustomPortBox.Text,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out parsed)
                && parsed >= 1 && parsed <= 65535)
            {
                return parsed;
            }
            return 8443;
        }

        private void ResultsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            DependencyObject source = e.OriginalSource as DependencyObject;
            DataGridRow gridRow = FindAncestor<DataGridRow>(source);
            if (gridRow == null)
            {
                return;
            }
            OpenDetails(gridRow.Item as ResultRow);
        }

        private void ResultsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_closed || _checking)
            {
                return;
            }
            var row = ResultsGrid.SelectedItem as ResultRow;
            if (row != null && row.Result != null)
            {
                ShowDnsForHost(row.Host);
            }
        }

        private void ResultsGrid_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter || e.Key == Key.Return)
            {
                var row = ResultsGrid.SelectedItem as ResultRow;
                if (row != null && row.Result != null)
                {
                    e.Handled = true;
                    OpenDetails(row);
                }
            }
        }

        private void OpenDetails(ResultRow row)
        {
            if (row == null || row.Result == null)
            {
                return;
            }
            try
            {
                var dialog = new DetailWindow(row.Result) { Owner = this };
                dialog.ShowDialog();
            }
            catch (Exception)
            {
            }
        }

        private static T FindAncestor<T>(DependencyObject source) where T : DependencyObject
        {
            DependencyObject current = source;
            while (current != null)
            {
                T found = current as T;
                if (found != null)
                {
                    return found;
                }
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            _closed = true;
            _dnsRequestVersion++;
            _copyFeedbackTimer.Stop();
            _autoTimer.Stop();
            _countdownTimer.Stop();
            if (_notificationWindow != null)
            {
                try { _notificationWindow.Close(); } catch (Exception) { }
                _notificationWindow = null;
            }
            SaveConfigSafe();
        }
    }
}
