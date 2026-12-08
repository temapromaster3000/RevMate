using System;
using System.Diagnostics;
using System.Windows;
using Autodesk.Revit.UI;
using RevMate.Core.Common;
using RevMate.Revit.Infrastructure;
using RevMate.Revit.UI;

namespace RevMate.Revit.Settings
{
    public partial class SettingsWindow : RevMateWindow
    {
        private const string RepositoryUrl = "https://github.com/temapromaster3000/RevMate";
        private const string IssuesUrl = "https://github.com/temapromaster3000/RevMate/issues";
        private const string ReleasesUrl = "https://github.com/temapromaster3000/RevMate/releases";

        private readonly UIApplication _uiApplication;

        public SettingsWindow(UIApplication uiApplication)
        {
            Theme.EnsureLoaded();
            InitializeComponent();

            _uiApplication = uiApplication;

            string version = PluginConstants.Version;
            HeaderVersionText.Text = version;
            VersionText.Text = version;
            RevitVersionRun.Text = uiApplication?.Application?.VersionNumber ?? "—";
        }

        private void OpenRepository_Click(object sender, RoutedEventArgs e)
        {
            OpenUrl(RepositoryUrl);
        }

        private void OpenIssues_Click(object sender, RoutedEventArgs e)
        {
            OpenUrl(IssuesUrl);
        }

        private void OpenReleases_Click(object sender, RoutedEventArgs e)
        {
            OpenUrl(ReleasesUrl);
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private static void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Logger.Warn("Не удалось открыть ссылку " + url + ": " + ex.Message);
            }
        }
    }
}
