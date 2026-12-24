using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using RevMate.Core.SystemSchemes;
using RevMate.Revit.Infrastructure;
using RevMate.Revit.Modules.SystemSchemes.ViewModels;
using RevMate.Revit.Services;
using RevMate.Revit.UI;
using RevMate.Revit.UI.Controls;

namespace RevMate.Revit.Modules.SystemSchemes
{
    public partial class SystemSchemesWindow : RevMateWindow
    {
        private readonly SystemSchemesViewModel _viewModel;
        private readonly Action<long> _activateView;

        public SystemSchemesWindow(
            Document document,
            long? activeViewId,
            SystemSchemeService service,
            Action<long> activateView)
        {
            Theme.EnsureLoaded();
            InitializeComponent();

            _activateView = activateView;
            _viewModel = new SystemSchemesViewModel(document, service, activeViewId);
            DataContext = _viewModel;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadAsync();
        }

        private async Task LoadAsync()
        {
            _viewModel.SetBusy(true, "Загрузка инженерных систем...");
            await Dispatcher.Yield(DispatcherPriority.Background);

            try
            {
                _viewModel.Load();
            }
            catch (SystemSchemeException ex)
            {
                RevMateMessageDialog.ShowError(
                    this,
                    "Не удалось загрузить системы",
                    ex.Message);
            }
            catch (Exception ex)
            {
                Logger.Error("Схемы систем: ошибка загрузки: " + ex);
                RevMateMessageDialog.ShowError(
                    this,
                    "Не удалось загрузить системы",
                    ex.Message);
            }
            finally
            {
                _viewModel.SetBusy(false, null);
            }
        }

        private void SystemsGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            SystemSchemeSystemViewModel system = FindRowItem(e.OriginalSource as DependencyObject);
            if (system == null)
            {
                return;
            }

            if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
            {
                _viewModel.ToggleRangeSelection(system);
                e.Handled = true;
                return;
            }

            _viewModel.SetSelectionAnchor(system);
        }

        private static SystemSchemeSystemViewModel FindRowItem(DependencyObject source)
        {
            DependencyObject current = source;
            while (current != null)
            {
                DataGridRow row = current as DataGridRow;
                if (row != null)
                {
                    return row.Item as SystemSchemeSystemViewModel;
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

        private void SelectAll_Click(object sender, RoutedEventArgs e)
        {
            _viewModel.SelectAllVisible();
        }

        private void ClearSelection_Click(object sender, RoutedEventArgs e)
        {
            _viewModel.ClearSelection();
        }

        private void FindNetworks_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel.IsBusy)
            {
                return;
            }

            NetworkSuggestionsDialog dialog = new NetworkSuggestionsDialog(_viewModel.FindNetworks);
            dialog.Owner = this;
            if (dialog.ShowDialog() == true && dialog.SelectedSuggestions.Count > 0)
            {
                _viewModel.ApplyNetworkSuggestions(dialog.SelectedSuggestions);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private async void Create_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel.IsBusy)
            {
                return;
            }

            if (!_viewModel.TryValidate(out string validationError))
            {
                RevMateMessageDialog.ShowWarning(
                    this,
                    "Проверьте параметры",
                    validationError);
                return;
            }

            _viewModel.SetBusy(true, "Создание схем...");
            await Dispatcher.Yield(DispatcherPriority.Background);

            SystemSchemeReport report;
            try
            {
                SystemSchemeOptions options = _viewModel.BuildOptions();
                report = _viewModel.Create(options);
            }
            catch (SystemSchemeException ex)
            {
                _viewModel.SetBusy(false, null);
                RevMateMessageDialog.ShowError(
                    this,
                    "Не удалось создать схемы",
                    ex.Message);
                return;
            }
            catch (Exception ex)
            {
                _viewModel.SetBusy(false, null);
                Logger.Error("Схемы систем: ошибка создания: " + ex);
                RevMateMessageDialog.ShowError(
                    this,
                    "Не удалось создать схемы",
                    ex.Message);
                return;
            }

            try
            {
                _viewModel.Load();
            }
            catch (Exception ex)
            {
                Logger.Warn("Схемы систем: не удалось обновить данные после создания: " + ex);
            }

            bool openFirstView = _viewModel.OpenFirstView;
            _viewModel.SetBusy(false, null);

            ShowReport(report);

            if (openFirstView && report.FirstCreatedViewId > 0)
            {
                try
                {
                    _activateView?.Invoke(report.FirstCreatedViewId);
                }
                catch (Exception ex)
                {
                    Logger.Warn("Схемы систем: не удалось открыть созданный вид: " + ex);
                }
            }
        }

        private void ShowReport(SystemSchemeReport report)
        {
            List<string> lines = new List<string>();
            lines.Add("Создано схем: " + report.CreatedViewNames.Count);
            lines.Add("Создано фильтров: " + report.CreatedFilterCount);
            lines.Add("Обновлено элементов параметра: " + report.UpdatedElementCount);
            lines.Add(
                "Параметр «" + report.ParameterName + "»: " +
                (report.ParameterCreated ? "создан" : "уже был в проекте"));

            if (report.CreatedViewNames.Count > 0)
            {
                lines.Add("Созданы виды: " + FormatNames(report.CreatedViewNames));
            }

            if (report.SkippedViewNames.Count > 0)
            {
                lines.Add("Пропущены (вид уже существует): " + FormatNames(report.SkippedViewNames));
            }

            List<string> warnings = report.Warnings
                .Where(warning => !string.IsNullOrWhiteSpace(warning))
                .Distinct()
                .ToList();
            if (warnings.Count > 0)
            {
                lines.Add(string.Empty);
                lines.Add("Предупреждения:");
                foreach (string warning in warnings.Take(6))
                {
                    lines.Add("• " + warning);
                }
            }

            string title = report.CreatedViewNames.Count > 0
                ? "Схемы систем созданы"
                : "Новые схемы не созданы";
            string message = string.Join("\n", lines);

            if (warnings.Count > 0)
            {
                RevMateMessageDialog.ShowWarning(this, title, message);
            }
            else
            {
                RevMateMessageDialog.ShowInfo(this, title, message);
            }
        }

        private static string FormatNames(IList<string> names)
        {
            const int limit = 8;
            string result = string.Join(", ", names.Take(limit));
            if (names.Count > limit)
            {
                result += " и ещё " + (names.Count - limit);
            }

            return result;
        }
    }
}
