using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using RevMate.Core.Sortaments;
using RevMate.Revit.Infrastructure;
using RevMate.Revit.Modules.Sortaments.ViewModels;
using RevMate.Revit.Services;
using RevMate.Revit.UI;
using RevMate.Revit.UI.Controls;

namespace RevMate.Revit.Modules.Sortaments
{
    public partial class SortamentsWindow : RevMateWindow
    {
        private readonly SortamentsViewModel _viewModel;
        private bool _allowClose;
        private bool _closePromptPending;

        public SortamentsWindow(Document document, SortamentService service)
        {
            Theme.EnsureLoaded();
            InitializeComponent();

            _viewModel = new SortamentsViewModel(document, service);
            DataContext = _viewModel;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadAsync();
        }

        private async System.Threading.Tasks.Task LoadAsync()
        {
            _viewModel.SetBusy(true, "Загрузка сортаментов...");
            await Dispatcher.Yield(DispatcherPriority.Background);

            try
            {
                _viewModel.Load();
            }
            catch (SortamentException ex)
            {
                RevMateMessageDialog.ShowError(this, "Не удалось загрузить сортаменты", ex.Message);
            }
            catch (Exception ex)
            {
                Logger.Error("Сортаменты: ошибка загрузки: " + ex);
                RevMateMessageDialog.ShowError(
                    this,
                    "Не удалось загрузить сортаменты",
                    ex.Message);
            }
            finally
            {
                _viewModel.SetBusy(false, null);
            }
        }

        private void AddSize_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel.SelectedSegment == null || _viewModel.IsReadOnly)
            {
                return;
            }

            List<double> existing = _viewModel.SelectedSegment.Rows
                .Select(row => row.NominalDiameter)
                .ToList();

            AddSizeDialog dialog = new AddSizeDialog(existing)
            {
                Owner = this
            };

            if (dialog.ShowDialog() != true || dialog.Size == null)
            {
                return;
            }

            _viewModel.AddSize(dialog.Size);

            SizeRowViewModel added = _viewModel.SelectedSegment?.Rows.LastOrDefault();
            if (added != null)
            {
                SizesDataGrid.SelectedItem = added;
                SizesDataGrid.ScrollIntoView(added);
            }
        }

        private void DeleteSize_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel.SelectedSegment == null || _viewModel.IsReadOnly)
            {
                return;
            }

            List<SizeRowViewModel> selected = SizesDataGrid.SelectedItems
                .Cast<SizeRowViewModel>()
                .ToList();

            if (selected.Count == 0)
            {
                RevMateMessageDialog.ShowInfo(
                    this,
                    "Удаление размера",
                    "Выберите одну или несколько строк таблицы.");
                return;
            }

            if (selected.Any(row => row.IsUsedByPipes))
            {
                RevMateMessageDialog.ShowError(
                    this,
                    "Нельзя удалить размер",
                    "Один или несколько выбранных DN используются трубами в модели. " +
                    "Их можно изменить, но нельзя удалить.");
                return;
            }

            if (selected.Count >= _viewModel.SelectedSegment.Rows.Count)
            {
                RevMateMessageDialog.ShowError(
                    this,
                    "Нельзя удалить все размеры",
                    "В сортаменте должен остаться хотя бы один размер.");
                return;
            }

            string message = selected.Count == 1
                ? "Удалить размер DN " + selected[0].NominalDiameterText + "?"
                : "Удалить выбранные размеры: " + selected.Count + "?";

            if (!RevMateMessageDialog.Confirm(
                    this,
                    "Удалить размеры",
                    message + " Изменение применится только после нажатия «Применить».",
                    "Удалить",
                    "Отмена"))
            {
                return;
            }

            _viewModel.DeleteRows(selected);
        }

        private void SizesDataGrid_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            // Выделение не меняет данные; обработчик оставлен для будущих действий над строкой.
        }

        private async void Apply_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel.IsBusy || !_viewModel.HasChanges)
            {
                return;
            }

            if (!_viewModel.TryValidateAll(
                    out string error,
                    out SortamentSegmentViewModel invalidSegment,
                    out int invalidRowIndex))
            {
                if (invalidSegment != null)
                {
                    _viewModel.SelectedSegment = invalidSegment;
                    if (invalidRowIndex >= 0 && invalidRowIndex < invalidSegment.Rows.Count)
                    {
                        SizeRowViewModel row = invalidSegment.Rows[invalidRowIndex];
                        SizesDataGrid.SelectedItem = row;
                        SizesDataGrid.ScrollIntoView(row);
                    }
                }

                RevMateMessageDialog.ShowWarning(
                    this,
                    "Проверьте значения",
                    error ?? "В таблице есть некорректные значения.");
                return;
            }

            _viewModel.SetBusy(true, "Проверка изменений...");
            await Dispatcher.Yield(DispatcherPriority.Background);

            IReadOnlyList<SortamentChangePlan> plans;
            try
            {
                plans = _viewModel.PreviewAll();
            }
            catch (SortamentException ex)
            {
                _viewModel.SetBusy(false, null);
                RevMateMessageDialog.ShowError(
                    this,
                    "Применение невозможно",
                    ex.Message);
                return;
            }
            catch (Exception ex)
            {
                _viewModel.SetBusy(false, null);
                Logger.Error("Сортаменты: ошибка проверки: " + ex);
                RevMateMessageDialog.ShowError(
                    this,
                    "Не удалось проверить изменения",
                    ex.Message);
                return;
            }

            _viewModel.SetBusy(false, null);

            List<SortamentChangePlan> changedPlans = plans
                .Where(plan => plan.HasChanges)
                .ToList();

            if (changedPlans.Count == 0)
            {
                RevMateMessageDialog.ShowInfo(
                    this,
                    "Сортаменты",
                    "Изменений не обнаружено.");
                return;
            }

            int sizeChanges = changedPlans.Sum(plan =>
                plan.AddedSizeCount + plan.UpdatedSizeCount + plan.RemovedSizeCount);
            List<string> warnings = changedPlans
                .SelectMany(plan => plan.Warnings)
                .Distinct()
                .ToList();

            string message =
                "Сегментов: " + changedPlans.Count + "\n" +
                "Размеров: " + sizeChanges + "\n" +
                "Затронуто труб: " + _viewModel.AffectedPipeCount + "\n\n" +
                "Будет создана замена PipeSegment с переносом труб. " +
                "Отменить изменение можно одним Ctrl+Z.";

            if (warnings.Count > 0)
            {
                message += "\n\nПредупреждения:\n" +
                           string.Join("\n", warnings.Take(5));
            }

            if (!RevMateMessageDialog.Confirm(
                    this,
                    "Применить изменения?",
                    message,
                    "Применить",
                    "Отмена"))
            {
                return;
            }

            _viewModel.SetBusy(true, "Применение изменений...");
            await Dispatcher.Yield(DispatcherPriority.Background);

            try
            {
                SortamentApplyResult result = _viewModel.Apply();
                _viewModel.SetBusy(false, null);
                ShowApplyResult(result);
            }
            catch (SortamentException ex)
            {
                _viewModel.SetBusy(false, null);
                RevMateMessageDialog.ShowError(
                    this,
                    "Не удалось применить изменения",
                    ex.Message);
            }
            catch (Exception ex)
            {
                _viewModel.SetBusy(false, null);
                Logger.Error("Сортаменты: ошибка применения: " + ex);
                RevMateMessageDialog.ShowError(
                    this,
                    "Не удалось применить изменения",
                    ex.Message);
            }
        }

        private void ShowApplyResult(SortamentApplyResult result)
        {
            if (result == null || result.ProcessedSegmentCount == 0)
            {
                RevMateMessageDialog.ShowInfo(
                    this,
                    "Сортаменты",
                    "Изменений не обнаружено.");
                return;
            }

            string message =
                "Сегментов обработано: " + result.ProcessedSegmentCount + "\n" +
                "Размеров изменено: " + result.UpdatedSizeCount + "\n" +
                "Добавлено размеров: " + result.AddedSizeCount + "\n" +
                "Удалено размеров: " + result.RemovedSizeCount + "\n" +
                "Перенесено труб: " + result.MigratedPipeCount + "\n\n" +
                "Изменения можно отменить одним Ctrl+Z.";

            if (result.Warnings.Count > 0)
            {
                message += "\n\nПредупреждения:\n" +
                           string.Join("\n", result.Warnings.Distinct().Take(5));
            }

            RevMateMessageDialog.ShowInfo(this, "Сортаменты обновлены", message);
        }

        private void Reset_Click(object sender, RoutedEventArgs e)
        {
            if (!_viewModel.HasChanges)
            {
                return;
            }

            if (!RevMateMessageDialog.Confirm(
                    this,
                    "Сбросить изменения?",
                    "Все несохранённые правки будут потеряны.",
                    "Сбросить",
                    "Отмена"))
            {
                return;
            }

            _viewModel.ResetAll();
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (_allowClose || !_viewModel.HasChanges)
            {
                return;
            }

            e.Cancel = true;

            if (_closePromptPending)
            {
                return;
            }

            _closePromptPending = true;
            Dispatcher.BeginInvoke(
                DispatcherPriority.Background,
                new Action(ShowCloseConfirmation));
        }

        private void ShowCloseConfirmation()
        {
            try
            {
                bool close = RevMateMessageDialog.Confirm(
                    this,
                    "Есть несохранённые изменения",
                    "Закрыть окно без применения изменений?",
                    "Закрыть",
                    "Остаться");

                if (close)
                {
                    _allowClose = true;
                    Close();
                }
            }
            finally
            {
                _closePromptPending = false;
            }
        }
    }
}
