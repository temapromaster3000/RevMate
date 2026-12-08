using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using RevMate.Core.Sortaments;
using RevMate.Revit.UI;

namespace RevMate.Revit.Modules.Sortaments
{
    public partial class AddSizeDialog : RevMateDialog
    {
        private readonly List<double> _existingDiameters;

        public AddSizeDialog(IEnumerable<double> existingDiameters)
        {
            Theme.EnsureLoaded();
            InitializeComponent();

            _existingDiameters = new List<double>(existingDiameters ?? new double[0]);
        }

        public SortamentSize Size { get; private set; }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            DnTextBox.Focus();
        }

        private void Input_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (InnerPreviewText == null)
            {
                return;
            }

            double outer;
            double wall;
            if (!TryParse(OuterDiameterTextBox?.Text, out outer) ||
                !TryParse(WallThicknessTextBox?.Text, out wall))
            {
                InnerPreviewText.Text = "—";
                return;
            }

            double inner = outer - 2.0 * wall;
            InnerPreviewText.Text = inner > 0.0
                ? inner.ToString("0.###", CultureInfo.CurrentCulture)
                : "—";
        }

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            double nominal;
            double outer;
            double wall;

            if (!TryParse(DnTextBox.Text, out nominal))
            {
                ShowError("Введите положительный DN.");
                return;
            }

            if (IsDuplicate(nominal))
            {
                ShowError("Такой DN уже есть в этом сортаменте.");
                return;
            }

            if (!TryParse(OuterDiameterTextBox.Text, out outer))
            {
                ShowError("Введите положительный наружный диаметр.");
                return;
            }

            if (!TryParse(WallThicknessTextBox.Text, out wall))
            {
                ShowError("Введите положительную толщину стенки.");
                return;
            }

            if (outer - 2.0 * wall <= 0.000001)
            {
                ShowError("Внутренний диаметр должен быть больше нуля.");
                return;
            }

            Size = new SortamentSize
            {
                NominalDiameter = nominal,
                OuterDiameter = outer,
                WallThickness = wall,
                IsExisting = false,
                UsedInSizeLists = UsedInSizeListsCheckBox.IsChecked == true,
                UsedInSizing = UsedInSizingCheckBox.IsChecked == true
            };

            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private bool IsDuplicate(double nominalDiameter)
        {
            foreach (double existing in _existingDiameters)
            {
                if (Math.Abs(existing - nominalDiameter) <= 0.000001)
                {
                    return true;
                }
            }

            return false;
        }

        private void ShowError(string message)
        {
            ErrorText.Text = message;
            ErrorText.Visibility = Visibility.Visible;
        }

        private static bool TryParse(string text, out double value)
        {
            value = 0.0;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            string normalized = text.Trim().Replace(',', '.');
            return double.TryParse(
                       normalized,
                       NumberStyles.Float,
                       CultureInfo.InvariantCulture,
                       out value) &&
                   !double.IsNaN(value) &&
                   !double.IsInfinity(value) &&
                   value > 0.0;
        }
    }
}
