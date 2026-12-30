using System;
using System.Windows;
using CertUi.Core;

namespace CertUi
{
    public partial class DetailWindow : Window
    {
        public DetailWindow(ProbeResult result)
        {
            InitializeComponent();
            Title = "Сертификат: " + result.Host + ":" + result.Port;
            DetailsBox.Text = DetailsFormatter.FormatDetails(result);
        }

        private void CopyButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(DetailsBox.Text ?? "");
            }
            catch (Exception)
            {
            }
        }
    }
}
