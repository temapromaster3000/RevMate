using System.Windows;
using System.Windows.Media;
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
                    IconBorder.Background = (Brush)FindResource("RevMate.Brush.ErrorTint");
                    IconText.Foreground = (Brush)FindResource("RevMate.Brush.Error");
                    break;
                case DialogKind.Warning:
                    IconText.Text = "!";
                    IconBorder.Background = (Brush)FindResource("RevMate.Brush.CardAlt");
                    IconText.Foreground = (Brush)FindResource("RevMate.Brush.Warning");
                    break;
                case DialogKind.Question:
                    IconText.Text = "?";
                    break;
                default:
                    IconText.Text = "i";
                    break;
            }
        }

        private void PrimaryButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }

        private void SecondaryButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
