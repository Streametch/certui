using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using CertUi.Core;

namespace CertUi
{
    public partial class NotificationWindow : Window
    {
        private readonly Window _ownerWindow;
        private readonly DispatcherTimer _dismissTimer = new DispatcherTimer();

        public NotificationWindow(IEnumerable<StatusChangeEntry> changes, Window owner)
        {
            InitializeComponent();
            _ownerWindow = owner;
            ChangesList.ItemsSource = changes;

            _dismissTimer.Interval = TimeSpan.FromSeconds(10);
            _dismissTimer.Tick += (sender, args) =>
            {
                _dismissTimer.Stop();
                Close();
            };
            _dismissTimer.Start();
            Closed += (sender, args) => _dismissTimer.Stop();
        }

        private void PositionWindow()
        {
            Rect area = SystemParameters.WorkArea;
            Left = area.Right - ActualWidth;
            Top = area.Bottom - ActualHeight;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            PositionWindow();
        }

        private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            PositionWindow();
        }

        private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            try
            {
                if (_ownerWindow != null)
                {
                    if (_ownerWindow.WindowState == WindowState.Minimized)
                    {
                        _ownerWindow.WindowState = WindowState.Normal;
                    }
                    _ownerWindow.Activate();
                }
            }
            catch (Exception)
            {
            }
            Close();
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
