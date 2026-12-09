using System;
using System.Linq;
using System.Windows;
using RevMate.Revit.Infrastructure;

namespace RevMate.Revit.UI
{
    /// <summary>
    /// Подключает общий ResourceDictionary RevMate к приложению WPF и к отдельным окнам.
    /// </summary>
    internal static class Theme
    {
        private static readonly Uri ThemeUri =
            new Uri("pack://application:,,,/RevMate;component/UI/Styles/Theme.xaml", UriKind.Absolute);

        private static bool _applicationLoaded;
        private static bool _applicationMissingLogged;

        /// <summary>
        /// Добавляет тему в ресурсы приложения, если WPF-приложение существует.
        /// В Revit <see cref="Application.Current"/> обычно null, поэтому окна подключают тему сами
        /// через <see cref="AttachTo"/>.
        /// </summary>
        public static void EnsureLoaded()
        {
            if (_applicationLoaded)
            {
                return;
            }

            Application application = Application.Current;
            if (application == null)
            {
                if (!_applicationMissingLogged)
                {
                    _applicationMissingLogged = true;
                    Logger.Warn(
                        "Application.Current == null: тема RevMate подключается к ресурсам окон, " +
                        "а не к ресурсам приложения.");
                }

                return;
            }

            try
            {
                if (!HasTheme(application.Resources))
                {
                    application.Resources.MergedDictionaries.Add(CreateDictionary());
                }

                _applicationLoaded = true;
            }
            catch (Exception ex)
            {
                Logger.Error("Не удалось загрузить тему RevMate: " + ex);
            }
        }

        /// <summary>
        /// Добавляет тему в ресурсы окна. Нужно, когда WPF работает без Application
        /// (Revit-аддины): иначе StaticResource в XAML окна не находит ключи темы.
        /// </summary>
        public static void AttachTo(FrameworkElement target)
        {
            if (target == null)
            {
                return;
            }

            try
            {
                if (!HasTheme(target.Resources))
                {
                    target.Resources.MergedDictionaries.Add(CreateDictionary());
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Не удалось подключить тему RevMate к окну: " + ex);
            }
        }

        private static bool HasTheme(ResourceDictionary resources)
        {
            return resources != null &&
                   resources.MergedDictionaries.Any(
                       dictionary => dictionary.Source != null && dictionary.Source == ThemeUri);
        }

        private static ResourceDictionary CreateDictionary()
        {
            return new ResourceDictionary
            {
                Source = ThemeUri
            };
        }
    }
}
