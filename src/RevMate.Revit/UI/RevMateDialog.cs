using System.Windows;

namespace RevMate.Revit.UI
{
    /// <summary>
    /// Базовый модальный диалог RevMate: без кнопки на панели задач,
    /// фиксированный размер и центрирование относительно владельца.
    /// </summary>
    public class RevMateDialog : RevMateWindow
    {
        public RevMateDialog()
        {
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
    }
}
