using System;
using System.Linq;
using System.Windows;
using RevMate.Revit.Infrastructure;

namespace RevMate.Revit.UI
{
    /// <summary>
    /// Подключает общий ResourceDictionary RevMate к приложению WPF.
    /// Вызывается один раз при старте плагина; повторные вызовы безопасны.
    /// </summary>
    internal static class Theme
    {
        private static readonly Uri ThemeUri =
            new Uri("pack://application:,,,/RevMate;component/UI/Styles/Theme.xaml", UriKind.Absolute);

        private static bool _loaded;

        public static void EnsureLoaded()
        {
            if (_loaded)
            {
                return;
            }

            Application application = Application.Current;
            if (application == null)
            {
                return;
            }

            try
            {
                bool alreadyLoaded = application.Resources.MergedDictionaries
                    .Any(dictionary => dictionary.Source != null && dictionary.Source == ThemeUri);

                if (!alreadyLoaded)
                {
                    application.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = ThemeUri
                    });
                }

                _loaded = true;
            }
            catch (Exception ex)
            {
                Logger.Error("Не удалось загрузить тему RevMate: " + ex);
            }
        }
    }
}
