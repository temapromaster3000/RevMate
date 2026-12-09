using System.Windows;
using System.Windows.Media;
using RevMate.Revit.Infrastructure;
using RevMate.Revit.UI;

namespace RevMate.Revit.UI.Controls
{
    public partial class RevMateMessageDialog : RevMateDialog
    {
        public enum DialogKind
        {
            Info,
            Warning,
            Error,
            Question
        }

        public RevMateMessageDialog(
            string title,
            string message,
            DialogKind kind,
            string primaryText,
            string secondaryText)
        {
            Theme.EnsureLoaded();
            InitializeComponent();

            TitleText.Text = title;
            MessageText.Text = message;
            PrimaryButton.Content = primaryText;

            if (string.IsNullOrEmpty(secondaryText))
            {
                SecondaryButton.Visibility = Visibility.Collapsed;
            }
            else
            {
                SecondaryButton.Content = secondaryText;
            }

            ApplyKind(kind);
        }

        public static void ShowInfo(Window owner, string title, string message)
        {
            Show(owner, title, message, DialogKind.Info, "Понятно", null);
        }

        public static void ShowWarning(Window owner, string title, string message)
        {
            Show(owner, title, message, DialogKind.Warning, "Понятно", null);
        }

        public static void ShowError(Window owner, string title, string message)
        {
            Show(owner, title, message, DialogKind.Error, "Понятно", null);
        }

        public static bool Confirm(
            Window owner,
            string title,
            string message,
            string primaryText = "Продолжить",
            string secondaryText = "Отмена")
        {
            RevMateMessageDialog dialog = new RevMateMessageDialog(
                title,
                message,
                DialogKind.Question,
                primaryText,
                secondaryText);

            if (owner != null)
            {
                dialog.Owner = owner;
            }

            return dialog.ShowDialog() == true;
        }

        private static void Show(
            Window owner,
            string title,
            string message,
            DialogKind kind,
            string primaryText,
            string secondaryText)
        {
            RevMateMessageDialog dialog = new RevMateMessageDialog(
                title,
                message,
                kind,
                primaryText,
                secondaryText);

            if (owner != null)
            {
                dialog.Owner = owner;
            }

            dialog.ShowDialog();
        }

        private void ApplyKind(DialogKind kind)
        {
            switch (kind)
            {
                case DialogKind.Error:
                    IconText.Text = "!";
                    IconBorder.Background = FindBrush("RevMate.Brush.ErrorTint", Color.FromRgb(0xF3, 0xE3, 0xE0));
                    IconText.Foreground = FindBrush("RevMate.Brush.Error", Color.FromRgb(0xB4, 0x54, 0x4A));
                    break;
                case DialogKind.Warning:
                    IconText.Text = "!";
                    IconBorder.Background = FindBrush("RevMate.Brush.CardAlt", Color.FromRgb(0xEA, 0xE2, 0xD3));
                    IconText.Foreground = FindBrush("RevMate.Brush.Warning", Color.FromRgb(0xB9, 0x82, 0x3F));
                    break;
                case DialogKind.Question:
                    IconText.Text = "?";
                    break;
                default:
                    IconText.Text = "i";
                    break;
            }
        }

        private Brush FindBrush(string resourceKey, Color fallbackColor)
        {
            Brush brush = TryFindResource(resourceKey) as Brush;
            if (brush != null)
            {
                return brush;
            }

            Logger.Warn("Тема RevMate: ресурс " + resourceKey + " не найден, применён fallback-цвет.");
            SolidColorBrush fallback = new SolidColorBrush(fallbackColor);
            fallback.Freeze();
            return fallback;
        }

        private void PrimaryButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }

        private void SecondaryButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
