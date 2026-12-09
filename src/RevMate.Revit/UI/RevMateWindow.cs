using System.Windows;

namespace RevMate.Revit.UI
{
    /// <summary>
    /// Базовое окно RevMate: подключает общую тему и стиль окна.
    /// </summary>
    public class RevMateWindow : Window
    {
        public RevMateWindow()
        {
            Theme.AttachTo(this);
            Theme.EnsureLoaded();
            SetResourceReference(StyleProperty, "RevMate.Window");
        }
    }
}
