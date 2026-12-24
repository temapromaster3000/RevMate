using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RevMate.Core.SystemSchemes;
using RevMate.Revit.Infrastructure;
using RevMate.Revit.Modules.SystemSchemes.ViewModels;
using RevMate.Revit.UI;

namespace RevMate.Revit.Modules.SystemSchemes
{
    public partial class NetworkSuggestionsDialog : RevMateDialog
    {
        private readonly Func<SystemNetworkSearchOptions, IReadOnlyList<SystemNetworkSuggestion>> _search;
        private List<NetworkSuggestionItem> _items = new List<NetworkSuggestionItem>();
        private bool _loaded;

        public NetworkSuggestionsDialog(
            Func<SystemNetworkSearchOptions, IReadOnlyList<SystemNetworkSuggestion>> search)
        {
            Theme.EnsureLoaded();
            InitializeComponent();
            _search = search;
        }

        public List<SystemNetworkSuggestion> SelectedSuggestions { get; private set; } =
            new List<SystemNetworkSuggestion>();

        private void Dialog_Loaded(object sender, RoutedEventArgs e)
        {
            if (_loaded)
            {
                return;
            }

            _loaded = true;
            RunSearch();
        }

        private void RunSearch()
        {
            SystemNetworkSearchOptions options;
            if (!TryReadOptions(out options))
            {
                return;
            }

            IReadOnlyList<SystemNetworkSuggestion> suggestions;
            try
            {
                suggestions = _search != null
                    ? _search(options)
                    : new List<SystemNetworkSuggestion>();
            }
            catch (SystemSchemeException ex)
            {
                ShowToleranceError(ex.Message);
                return;
            }
            catch (Exception ex)
            {
                Logger.Error("Схемы систем: ошибка поиска сетей: " + ex);
                ShowToleranceError("Не удалось выполнить поиск: " + ex.Message);
                return;
            }

            ToleranceErrorText.Visibility = Visibility.Collapsed;
            _items = new List<NetworkSuggestionItem>();
            if (suggestions != null)
            {
                for (int i = 0; i < suggestions.Count; i++)
                {
                    _items.Add(new NetworkSuggestionItem(suggestions[i], i + 1));
                }
            }

            ResultsList.ItemsSource = null;
            ResultsList.ItemsSource = _items;

            bool hasItems = _items.Count > 0;
            ResultsList.Visibility = hasItems ? Visibility.Visible : Visibility.Collapsed;
            EmptyPanel.Visibility = hasItems ? Visibility.Collapsed : Visibility.Visible;
            SelectButton.IsEnabled = false;
            if (hasItems)
            {
                ResultsList.SelectedIndex = 0;
            }
        }

        private bool TryReadOptions(out SystemNetworkSearchOptions options)
        {
            options = new SystemNetworkSearchOptions();

            double gap;
            double offset;
            double angle;

            if (!TryParseNumber(MaxGapBox.Text, out gap) || gap < 0.0)
            {
                ShowToleranceError("Макс. зазор должен быть неотрицательным числом.");
                FocusField(MaxGapBox);
                return false;
            }

            if (!TryParseNumber(MaxOffsetBox.Text, out offset) || offset < 0.0)
            {
                ShowToleranceError("Макс. смещение должно быть неотрицательным числом.");
                FocusField(MaxOffsetBox);
                return false;
            }

            if (!TryParseNumber(MaxAngleBox.Text, out angle) || angle < 0.0 || angle >= 90.0)
            {
                ShowToleranceError("Макс. угол должен быть числом от 0 до 89,9°.");
                FocusField(MaxAngleBox);
                return false;
            }

            bool includeTwoPipe = IncludeTwoPipeBox.IsChecked == true;
            double twoPipeDistance = 0.0;
            if (includeTwoPipe &&
                (!TryParseNumber(MaxTwoPipeDistanceBox.Text, out twoPipeDistance) ||
                 twoPipeDistance < 0.0))
            {
                ShowToleranceError("Расстояние в паре должно быть неотрицательным числом.");
                FocusField(MaxTwoPipeDistanceBox);
                return false;
            }

            options.MaxGapMm = gap;
            options.MaxOffsetMm = offset;
            options.MaxAngleDegrees = angle;
            options.IncludeTwoPipe = includeTwoPipe;
            if (includeTwoPipe)
            {
                options.MaxTwoPipeDistanceMm = twoPipeDistance;
            }

            ToleranceErrorText.Visibility = Visibility.Collapsed;
            return true;
        }

        private static bool TryParseNumber(string text, out double value)
        {
            string normalized = (text ?? string.Empty).Trim().Replace(',', '.');
            return double.TryParse(
                       normalized,
                       NumberStyles.Float,
                       CultureInfo.InvariantCulture,
                       out value) &&
                   !double.IsNaN(value) &&
                   !double.IsInfinity(value);
        }

        private static void FocusField(TextBox field)
        {
            field.Focus();
            field.SelectAll();
        }

        private void ShowToleranceError(string message)
        {
            ToleranceErrorText.Text = message;
            ToleranceErrorText.Visibility = Visibility.Visible;
        }

        private void Recalculate_Click(object sender, RoutedEventArgs e)
        {
            RunSearch();
        }

        private void ResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            SelectButton.IsEnabled = ResultsList.SelectedItems.Count > 0;
        }

        private void ResultsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left)
            {
                return;
            }

            ListBoxItem item = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
            if (item == null)
            {
                return;
            }

            if (!ConfirmSelection())
            {
                return;
            }

            e.Handled = true;
        }

        private void Select_Click(object sender, RoutedEventArgs e)
        {
            ConfirmSelection();
        }

        private bool ConfirmSelection()
        {
            List<SystemNetworkSuggestion> selected = new List<SystemNetworkSuggestion>();
            foreach (object selectedItem in ResultsList.SelectedItems)
            {
                NetworkSuggestionItem item = selectedItem as NetworkSuggestionItem;
                if (item != null)
                {
                    selected.Add(item.Suggestion);
                }
            }

            if (selected.Count == 0)
            {
                return false;
            }

            SelectedSuggestions = selected;
            DialogResult = true;
            return true;
        }

        private static T FindAncestor<T>(DependencyObject source) where T : DependencyObject
        {
            DependencyObject current = source;
            while (current != null)
            {
                T match = current as T;
                if (match != null)
                {
                    return match;
                }

                if (current is Visual || current is System.Windows.Media.Media3D.Visual3D)
                {
                    current = VisualTreeHelper.GetParent(current);
                }
                else
                {
                    current = LogicalTreeHelper.GetParent(current);
                }
            }

            return null;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
