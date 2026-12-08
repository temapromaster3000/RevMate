using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using RevMate.Core.Sortaments;

namespace RevMate.Revit.Modules.Sortaments.ViewModels
{
    /// <summary>
    /// Один сортамент в левом списке и его редактируемая таблица размеров.
    /// </summary>
    public sealed class SortamentSegmentViewModel : INotifyPropertyChanged
    {
        private List<SortamentSize> _originalSizes;

        public SortamentSegmentViewModel(SortamentSegment segment)
        {
            Id = segment.Id;
            Name = segment.Name;
            MaterialName = segment.MaterialName;
            ScheduleName = segment.ScheduleName;
            UsedPipeCount = segment.UsedPipeCount;

            _originalSizes = segment.Sizes.Select(size => size.Clone()).ToList();
            Rows = new ObservableCollection<SizeRowViewModel>(
                segment.Sizes.Select(size => new SizeRowViewModel(size)));

            Rows.CollectionChanged += Rows_CollectionChanged;
            foreach (SizeRowViewModel row in Rows)
            {
                row.PropertyChanged += Row_PropertyChanged;
            }
        }

        public long Id { get; }

        public string Name { get; }

        public string MaterialName { get; }

        public string ScheduleName { get; }

        public string MaterialDisplay
        {
            get { return string.IsNullOrWhiteSpace(MaterialName) ? "не указан" : MaterialName; }
        }

        public string ScheduleDisplay
        {
            get { return string.IsNullOrWhiteSpace(ScheduleName) ? "не указан" : ScheduleName; }
        }

        public int UsedPipeCount { get; }

        public ObservableCollection<SizeRowViewModel> Rows { get; }

        public int SizeCount
        {
            get { return Rows.Count; }
        }

        public bool HasChanges
        {
            get
            {
                if (Rows.Count != _originalSizes.Count)
                {
                    return true;
                }

                return Rows.Any(row => row.IsDirty);
            }
        }

        public int ChangeCount
        {
            get
            {
                int count = Rows.Count(row => row.IsDirty);
                if (Rows.Count < _originalSizes.Count)
                {
                    count += _originalSizes.Count - Rows.Count;
                }

                return count;
            }
        }

        public int AffectedPipeCount
        {
            get
            {
                int count = Rows
                    .Where(row => row.IsDirty && !row.IsNew)
                    .Sum(row => row.UsedPipeCount);

                foreach (SortamentSize original in _originalSizes)
                {
                    bool stillExists = Rows.Any(row =>
                        Math.Abs(row.NominalDiameter - original.NominalDiameter) <= 0.000001);
                    if (!stillExists)
                    {
                        count += original.UsedPipeCount;
                    }
                }

                return count;
            }
        }

        public void AddRow(SizeRowViewModel row)
        {
            Rows.Add(row);
        }

        public void RemoveRow(SizeRowViewModel row)
        {
            Rows.Remove(row);
        }

        public void Reset()
        {
            foreach (SizeRowViewModel row in Rows)
            {
                row.PropertyChanged -= Row_PropertyChanged;
            }

            Rows.Clear();
            foreach (SortamentSize size in _originalSizes)
            {
                Rows.Add(new SizeRowViewModel(size));
            }

            RaiseDirtyChanged();
        }

        public bool Validate(out string error, out int rowIndex)
        {
            if (Rows.Count == 0)
            {
                error = "В сортаменте должен остаться хотя бы один размер.";
                rowIndex = -1;
                return false;
            }

            for (int i = 0; i < Rows.Count; i++)
            {
                if (!Rows[i].Validate())
                {
                    error = "DN " + Rows[i].NominalDiameterText + ": " +
                            (Rows[i].ErrorMessage ?? "некорректное значение.");
                    rowIndex = i;
                    return false;
                }
            }

            error = null;
            rowIndex = -1;
            return true;
        }

        public SortamentEdit ToEdit()
        {
            SortamentEdit edit = new SortamentEdit
            {
                SegmentId = Id,
                SegmentName = Name
            };

            foreach (SizeRowViewModel row in Rows)
            {
                SortamentSize size;
                string error;
                if (!row.TryCreateModel(out size, out error))
                {
                    throw new SortamentException(
                        "DN " + row.NominalDiameterText + ": " + error);
                }

                edit.Sizes.Add(size);
            }

            return edit;
        }

        public void MarkSaved()
        {
            _originalSizes = new List<SortamentSize>();
            foreach (SizeRowViewModel row in Rows)
            {
                SortamentSize size;
                string error;
                if (row.TryCreateModel(out size, out error))
                {
                    _originalSizes.Add(size);
                }

                row.MarkSaved();
            }

            RaiseDirtyChanged();
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void Rows_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.OldItems != null)
            {
                foreach (SizeRowViewModel row in e.OldItems)
                {
                    row.PropertyChanged -= Row_PropertyChanged;
                }
            }

            if (e.NewItems != null)
            {
                foreach (SizeRowViewModel row in e.NewItems)
                {
                    row.PropertyChanged += Row_PropertyChanged;
                }
            }

            RaiseDirtyChanged();
        }

        private void Row_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SizeRowViewModel.IsDirty) ||
                e.PropertyName == nameof(SizeRowViewModel.HasError))
            {
                RaiseDirtyChanged();
            }
        }

        private void RaiseDirtyChanged()
        {
            OnPropertyChanged(nameof(SizeCount));
            OnPropertyChanged(nameof(HasChanges));
            OnPropertyChanged(nameof(ChangeCount));
            OnPropertyChanged(nameof(AffectedPipeCount));
        }

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
