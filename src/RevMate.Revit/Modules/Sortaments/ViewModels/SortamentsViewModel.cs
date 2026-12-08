using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Data;
using Autodesk.Revit.DB;
using RevMate.Core.Sortaments;
using RevMate.Revit.Services;

namespace RevMate.Revit.Modules.Sortaments.ViewModels
{
    /// <summary>
    /// Состояние окна «Сортаменты труб»: список сегментов, таблица и применение.
    /// </summary>
    public sealed class SortamentsViewModel : INotifyPropertyChanged
    {
        private readonly Document _document;
        private readonly SortamentService _service;
        private ForgeTypeId _unitId;
        private SortamentSegmentViewModel _selectedSegment;
        private string _searchText;
        private string _unitName;
        private string _documentTitle;
        private bool _isReadOnly;
        private bool _isWorkshared;
        private bool _isBusy;
        private string _busyText;

        public SortamentsViewModel(Document document, SortamentService service)
        {
            _document = document ?? throw new ArgumentNullException(nameof(document));
            _service = service ?? throw new ArgumentNullException(nameof(service));

            SegmentsView = CollectionViewSource.GetDefaultView(Segments);
            SegmentsView.Filter = FilterSegment;

            Segments.CollectionChanged += Segments_CollectionChanged;
        }

        public ObservableCollection<SortamentSegmentViewModel> Segments { get; } =
            new ObservableCollection<SortamentSegmentViewModel>();

        public ICollectionView SegmentsView { get; }

        public SortamentSegmentViewModel SelectedSegment
        {
            get { return _selectedSegment; }
            set
            {
                if (ReferenceEquals(_selectedSegment, value))
                {
                    return;
                }

                _selectedSegment = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(Rows));
                OnPropertyChanged(nameof(HasRows));
                OnPropertyChanged(nameof(EmptyStateText));
                OnPropertyChanged(nameof(IsEmptyStateVisible));
                OnPropertyChanged(nameof(CanEdit));
            }
        }

        public ObservableCollection<SizeRowViewModel> Rows
        {
            get { return SelectedSegment?.Rows; }
        }

        public string SearchText
        {
            get { return _searchText; }
            set
            {
                if (_searchText == value)
                {
                    return;
                }

                _searchText = value;
                OnPropertyChanged();
                SegmentsView.Refresh();
            }
        }

        public string UnitName
        {
            get { return _unitName; }
            private set
            {
                if (_unitName == value)
                {
                    return;
                }

                _unitName = value;
                OnPropertyChanged();
            }
        }

        public string DocumentTitle
        {
            get { return _documentTitle; }
            private set
            {
                if (_documentTitle == value)
                {
                    return;
                }

                _documentTitle = value;
                OnPropertyChanged();
            }
        }

        public bool IsReadOnly
        {
            get { return _isReadOnly; }
            private set
            {
                if (_isReadOnly == value)
                {
                    return;
                }

                _isReadOnly = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanEdit));
                OnPropertyChanged(nameof(CanApply));
            }
        }

        public bool IsWorkshared
        {
            get { return _isWorkshared; }
            private set
            {
                if (_isWorkshared == value)
                {
                    return;
                }

                _isWorkshared = value;
                OnPropertyChanged();
            }
        }

        public bool IsBusy
        {
            get { return _isBusy; }
            private set
            {
                if (_isBusy == value)
                {
                    return;
                }

                _isBusy = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanEdit));
                OnPropertyChanged(nameof(CanRefresh));
                OnPropertyChanged(nameof(CanApply));
                OnPropertyChanged(nameof(CanReset));
            }
        }

        public string BusyText
        {
            get { return _busyText; }
            private set
            {
                if (_busyText == value)
                {
                    return;
                }

                _busyText = value;
                OnPropertyChanged();
            }
        }

        public bool HasSegments
        {
            get { return Segments.Count > 0; }
        }

        public bool HasRows
        {
            get { return SelectedSegment != null && SelectedSegment.Rows.Count > 0; }
        }

        public string EmptyStateText
        {
            get
            {
                if (!HasSegments)
                {
                    return "В модели нет сегментов труб.";
                }

                if (SelectedSegment == null)
                {
                    return "Выберите сортамент слева.";
                }

                if (SelectedSegment.Rows.Count == 0)
                {
                    return "В этом сортаменте нет размеров.";
                }

                return null;
            }
        }

        public bool IsEmptyStateVisible
        {
            get { return !string.IsNullOrEmpty(EmptyStateText); }
        }

        public bool HasChanges
        {
            get { return Segments.Any(segment => segment.HasChanges); }
        }

        public int TotalChangeCount
        {
            get { return Segments.Sum(segment => segment.ChangeCount); }
        }

        public int ChangedSegmentCount
        {
            get { return Segments.Count(segment => segment.HasChanges); }
        }

        public int AffectedPipeCount
        {
            get
            {
                return Segments
                    .Where(segment => segment.HasChanges)
                    .Sum(segment => segment.AffectedPipeCount);
            }
        }

        public string ChangeSummary
        {
            get
            {
                return TotalChangeCount == 0
                    ? "Нет изменений"
                    : "Изменено: " + TotalChangeCount;
            }
        }

        public bool CanEdit
        {
            get { return SelectedSegment != null && !IsReadOnly && !IsBusy; }
        }

        public bool CanRefresh
        {
            get { return !IsBusy; }
        }

        public bool CanApply
        {
            get { return HasChanges && !IsReadOnly && !IsBusy; }
        }

        public bool CanReset
        {
            get { return HasChanges && !IsBusy; }
        }

        public void Load()
        {
            _unitId = _service.GetPipeSizeUnitId(_document);
            SortamentCatalog catalog = _service.LoadCatalog(_document, _unitId);

            UnitName = string.IsNullOrWhiteSpace(catalog.UnitName)
                ? "единицы проекта"
                : catalog.UnitName;
            DocumentTitle = catalog.DocumentTitle;
            IsReadOnly = catalog.IsReadOnly;
            IsWorkshared = catalog.IsWorkshared;

            foreach (SortamentSegmentViewModel segment in Segments)
            {
                segment.PropertyChanged -= Segment_PropertyChanged;
            }

            Segments.Clear();
            foreach (SortamentSegment segment in catalog.Segments)
            {
                SortamentSegmentViewModel viewModel = new SortamentSegmentViewModel(segment);
                viewModel.PropertyChanged += Segment_PropertyChanged;
                Segments.Add(viewModel);
            }

            SelectedSegment = Segments.FirstOrDefault();
            SegmentsView.Refresh();
            RaiseDirtyState();
            OnPropertyChanged(nameof(HasSegments));
            OnPropertyChanged(nameof(HasRows));
            OnPropertyChanged(nameof(EmptyStateText));
            OnPropertyChanged(nameof(IsEmptyStateVisible));
        }

        public void ReloadAfterApply()
        {
            string selectedName = SelectedSegment?.Name;
            Load();

            if (!string.IsNullOrWhiteSpace(selectedName))
            {
                SelectedSegment = Segments.FirstOrDefault(segment =>
                                      string.Equals(
                                          segment.Name,
                                          selectedName,
                                          StringComparison.CurrentCultureIgnoreCase))
                                  ?? Segments.FirstOrDefault();
            }
        }

        public void AddSize(SortamentSize size)
        {
            if (SelectedSegment == null || IsReadOnly)
            {
                return;
            }

            size.IsExisting = false;
            size.UsedPipeCount = 0;
            SelectedSegment.AddRow(new SizeRowViewModel(size));
            RaiseDirtyState();
        }

        public void DeleteRows(IEnumerable<SizeRowViewModel> rows)
        {
            if (SelectedSegment == null || IsReadOnly || rows == null)
            {
                return;
            }

            foreach (SizeRowViewModel row in rows.ToList())
            {
                SelectedSegment.RemoveRow(row);
            }

            RaiseDirtyState();
        }

        public bool TryValidateAll(
            out string error,
            out SortamentSegmentViewModel invalidSegment,
            out int invalidRowIndex)
        {
            foreach (SortamentSegmentViewModel segment in Segments.Where(item => item.HasChanges))
            {
                if (!segment.Validate(out error, out invalidRowIndex))
                {
                    invalidSegment = segment;
                    return false;
                }
            }

            error = null;
            invalidSegment = null;
            invalidRowIndex = -1;
            return true;
        }

        public IReadOnlyList<SortamentChangePlan> PreviewAll()
        {
            List<SortamentEdit> edits = Segments
                .Where(segment => segment.HasChanges)
                .Select(segment => segment.ToEdit())
                .ToList();

            return _service.PreviewAll(_document, edits, _unitId);
        }

        public SortamentApplyResult Apply()
        {
            List<SortamentEdit> edits = Segments
                .Where(segment => segment.HasChanges)
                .Select(segment => segment.ToEdit())
                .ToList();

            if (edits.Count == 0)
            {
                return new SortamentApplyResult();
            }

            SortamentApplyResult result = _service.ApplyAll(_document, edits, _unitId);
            ReloadAfterApply();
            return result;
        }

        public void ResetAll()
        {
            foreach (SortamentSegmentViewModel segment in Segments)
            {
                segment.Reset();
            }

            RaiseDirtyState();
        }

        public void SetBusy(bool isBusy, string text)
        {
            IsBusy = isBusy;
            BusyText = text;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private bool FilterSegment(object item)
        {
            SortamentSegmentViewModel segment = item as SortamentSegmentViewModel;
            if (segment == null)
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(SearchText))
            {
                return true;
            }

            string search = SearchText.Trim();
            return Contains(segment.Name, search) ||
                   Contains(segment.MaterialName, search) ||
                   Contains(segment.ScheduleName, search);
        }

        private static bool Contains(string value, string search)
        {
            return !string.IsNullOrEmpty(value) &&
                   value.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        private void Segments_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            OnPropertyChanged(nameof(HasSegments));
            OnPropertyChanged(nameof(EmptyStateText));
            OnPropertyChanged(nameof(IsEmptyStateVisible));
        }

        private void Segment_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SortamentSegmentViewModel.HasChanges) ||
                e.PropertyName == nameof(SortamentSegmentViewModel.ChangeCount) ||
                e.PropertyName == nameof(SortamentSegmentViewModel.SizeCount))
            {
                RaiseDirtyState();
                OnPropertyChanged(nameof(HasRows));
                OnPropertyChanged(nameof(EmptyStateText));
                OnPropertyChanged(nameof(IsEmptyStateVisible));
            }
        }

        private void RaiseDirtyState()
        {
            OnPropertyChanged(nameof(HasChanges));
            OnPropertyChanged(nameof(TotalChangeCount));
            OnPropertyChanged(nameof(ChangedSegmentCount));
            OnPropertyChanged(nameof(AffectedPipeCount));
            OnPropertyChanged(nameof(ChangeSummary));
            OnPropertyChanged(nameof(CanApply));
            OnPropertyChanged(nameof(CanReset));
        }

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
