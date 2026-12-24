using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Data;
using Autodesk.Revit.DB;
using RevMate.Core.SystemSchemes;
using RevMate.Revit.Services;

namespace RevMate.Revit.Modules.SystemSchemes.ViewModels
{
    /// <summary>
    /// Состояние окна «Схемы систем».
    /// </summary>
    public sealed class SystemSchemesViewModel : INotifyPropertyChanged
    {
        private readonly Document _document;
        private readonly SystemSchemeService _service;
        private readonly long? _activeViewId;
        private string _searchText;
        private View3DInfo _selectedBaseView;
        private bool _isCombinedMode;
        private string _combinedName;
        private bool _isCombinedNameEdited;
        private bool _updatingCombinedName;
        private string _prefix = "Схема_";
        private bool _lockViews;
        private bool _openFirstView = true;
        private bool _isReadOnly;
        private bool _isBusy;
        private string _busyText;
        private string _parameterStatusText;
        private string _parameterBadgeText;
        private bool _isParameterConflict;
        private SystemSchemeSystemViewModel _selectionAnchor;
        private bool _applyingSelection;
        private bool _hideCreated;
        private readonly List<SystemNetworkSuggestion> _networkGroups =
            new List<SystemNetworkSuggestion>();
        private bool _isGroupedMode;

        public SystemSchemesViewModel(
            Document document,
            SystemSchemeService service,
            long? activeViewId)
        {
            _document = document ?? throw new ArgumentNullException(nameof(document));
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _activeViewId = activeViewId;

            SystemsView = CollectionViewSource.GetDefaultView(Systems);
            SystemsView.Filter = FilterSystem;
        }

        public ObservableCollection<SystemSchemeSystemViewModel> Systems { get; } =
            new ObservableCollection<SystemSchemeSystemViewModel>();

        public ICollectionView SystemsView { get; }

        public ObservableCollection<View3DInfo> BaseViews { get; } =
            new ObservableCollection<View3DInfo>();

        public string ParameterName
        {
            get { return SystemSchemeService.ParameterName; }
        }

        public string ParameterStatusText
        {
            get { return _parameterStatusText; }
            private set
            {
                if (_parameterStatusText == value)
                {
                    return;
                }

                _parameterStatusText = value;
                OnPropertyChanged();
            }
        }

        public string ParameterBadgeText
        {
            get { return _parameterBadgeText; }
            private set
            {
                if (_parameterBadgeText == value)
                {
                    return;
                }

                _parameterBadgeText = value;
                OnPropertyChanged();
            }
        }

        public bool IsParameterConflict
        {
            get { return _isParameterConflict; }
            private set
            {
                if (_isParameterConflict == value)
                {
                    return;
                }

                _isParameterConflict = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsNoParameterConflict));
                OnPropertyChanged(nameof(CanCreate));
            }
        }

        public bool IsNoParameterConflict
        {
            get { return !IsParameterConflict; }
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
                SystemsView.Refresh();
                RaiseListState();
            }
        }

        public bool HideCreated
        {
            get { return _hideCreated; }
            set
            {
                if (_hideCreated == value)
                {
                    return;
                }

                _hideCreated = value;
                OnPropertyChanged();

                if (_hideCreated)
                {
                    bool changed = false;
                    _applyingSelection = true;
                    try
                    {
                        foreach (SystemSchemeSystemViewModel system in Systems)
                        {
                            if (system.HasScheme && system.IsSelected)
                            {
                                system.IsSelected = false;
                                changed = true;
                            }
                        }
                    }
                    finally
                    {
                        _applyingSelection = false;
                    }

                    if (changed)
                    {
                        _selectionAnchor = null;
                        ClearNetworkGroups();
                        if (!_isCombinedNameEdited)
                        {
                            UpdateAutoCombinedName();
                        }

                        RaiseSystemState();
                    }
                }

                SystemsView.Refresh();
                RaiseListState();
            }
        }

        public View3DInfo SelectedBaseView
        {
            get { return _selectedBaseView; }
            set
            {
                if (ReferenceEquals(_selectedBaseView, value))
                {
                    return;
                }

                _selectedBaseView = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanCreate));
            }
        }

        public bool HasNetworkGroups
        {
            get { return _networkGroups.Count > 0; }
        }

        public bool IsSeparateMode
        {
            get { return !_isCombinedMode && !_isGroupedMode; }
            set
            {
                if (!value || (!_isCombinedMode && !_isGroupedMode))
                {
                    return;
                }

                if (_isCombinedMode)
                {
                    _isCombinedMode = false;
                    OnPropertyChanged(nameof(IsCombinedMode));
                }

                if (_isGroupedMode)
                {
                    _isGroupedMode = false;
                    OnPropertyChanged(nameof(IsGroupedMode));
                }

                OnPropertyChanged();
                OnPropertyChanged(nameof(SelectionSummary));
                OnPropertyChanged(nameof(CanCreate));
            }
        }

        public bool IsCombinedMode
        {
            get { return _isCombinedMode; }
            set
            {
                if (_isCombinedMode == value)
                {
                    return;
                }

                _isCombinedMode = value;
                if (value && _isGroupedMode)
                {
                    _isGroupedMode = false;
                    OnPropertyChanged(nameof(IsGroupedMode));
                }

                OnPropertyChanged();
                OnPropertyChanged(nameof(IsSeparateMode));
                OnPropertyChanged(nameof(SelectionSummary));
                OnPropertyChanged(nameof(CanCreate));
            }
        }

        public bool IsGroupedMode
        {
            get { return _isGroupedMode; }
            set
            {
                if (_isGroupedMode == value)
                {
                    return;
                }

                if (value && _networkGroups.Count == 0)
                {
                    OnPropertyChanged();
                    return;
                }

                _isGroupedMode = value;
                if (value && _isCombinedMode)
                {
                    _isCombinedMode = false;
                    OnPropertyChanged(nameof(IsCombinedMode));
                }

                OnPropertyChanged();
                OnPropertyChanged(nameof(IsSeparateMode));
                OnPropertyChanged(nameof(SelectionSummary));
                OnPropertyChanged(nameof(CanCreate));
            }
        }

        public string CombinedName
        {
            get { return _combinedName; }
            set
            {
                string normalized = value ?? string.Empty;
                if (_combinedName == normalized)
                {
                    return;
                }

                _combinedName = normalized;
                if (!_updatingCombinedName)
                {
                    _isCombinedNameEdited = true;
                }

                OnPropertyChanged();
                OnPropertyChanged(nameof(EffectiveCombinedName));
                OnPropertyChanged(nameof(SelectionSummary));
                OnPropertyChanged(nameof(CanCreate));
            }
        }

        public string EffectiveCombinedName
        {
            get
            {
                return string.IsNullOrWhiteSpace(_combinedName)
                    ? BuildAutoCombinedName()
                    : _combinedName.Trim();
            }
        }

        public string Prefix
        {
            get { return _prefix; }
            set
            {
                string normalized = value ?? string.Empty;
                if (_prefix == normalized)
                {
                    return;
                }

                _prefix = normalized;
                OnPropertyChanged();
                if (!_isCombinedNameEdited)
                {
                    UpdateAutoCombinedName();
                }

                OnPropertyChanged(nameof(SelectionSummary));
            }
        }

        public bool LockViews
        {
            get { return _lockViews; }
            set
            {
                if (_lockViews == value)
                {
                    return;
                }

                _lockViews = value;
                OnPropertyChanged();
            }
        }

        public bool OpenFirstView
        {
            get { return _openFirstView; }
            set
            {
                if (_openFirstView == value)
                {
                    return;
                }

                _openFirstView = value;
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
                OnPropertyChanged(nameof(CanCreate));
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
                OnPropertyChanged(nameof(CanCreate));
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

        public bool HasSystems
        {
            get { return Systems.Count > 0; }
        }

        public bool IsNoSystemsVisible
        {
            get { return Systems.Count == 0; }
        }

        public bool IsListEmptyVisible
        {
            get { return SystemsView.IsEmpty; }
        }

        public string EmptyTitle
        {
            get
            {
                return Systems.Count == 0
                    ? "В модели нет инженерных систем."
                    : "Нет систем для отображения.";
            }
        }

        public string EmptyHint
        {
            get
            {
                return Systems.Count == 0
                    ? "Создайте системы трубопроводов, воздуховодов или электрики в Revit."
                    : "Снимите фильтр «Скрыть созданные» или измените строку поиска.";
            }
        }

        public bool IsNoBaseViewsVisible
        {
            get { return BaseViews.Count == 0; }
        }

        public string SystemsBadgeText
        {
            get { return SystemsView.Cast<SystemSchemeSystemViewModel>().Count() + " шт."; }
        }

        public int SelectedSystemCount
        {
            get { return Systems.Count(system => system.IsSelected); }
        }

        public string SelectionSummary
        {
            get
            {
                int count = SelectedSystemCount;
                if (count == 0)
                {
                    return "Выберите инженерные системы для создания схем.";
                }

                if (IsGroupedMode)
                {
                    return "Выбрано систем: " + count + ". Будет создано схем: " +
                           _networkGroups.Count + " — по одной на каждую выбранную сеть.";
                }

                if (IsCombinedMode)
                {
                    return "Выбрано систем: " + count + ". Будет создана одна общая схема.";
                }

                return "Выбрано систем: " + count +
                       ". Будет создано схем: " + count + "; существующие имена пропускаются.";
            }
        }

        public bool CanCreate
        {
            get
            {
                if (IsReadOnly || IsBusy || IsParameterConflict || SelectedSystemCount == 0)
                {
                    return false;
                }

                if (IsGroupedMode)
                {
                    return _networkGroups.Count > 0;
                }

                return !IsCombinedMode || !string.IsNullOrWhiteSpace(EffectiveCombinedName);
            }
        }

        public void Load()
        {
            HashSet<long> selectedIds = new HashSet<long>(
                Systems.Where(system => system.IsSelected).Select(system => system.Id));
            long? previousBaseViewId = SelectedBaseView?.Id;
            _selectionAnchor = null;
            bool hadGroups = _networkGroups.Count > 0;
            _networkGroups.Clear();
            _isGroupedMode = false;
            if (hadGroups)
            {
                OnPropertyChanged(nameof(HasNetworkGroups));
                OnPropertyChanged(nameof(IsGroupedMode));
                OnPropertyChanged(nameof(IsCombinedMode));
                OnPropertyChanged(nameof(IsSeparateMode));
            }

            foreach (SystemSchemeSystemViewModel system in Systems)
            {
                system.PropertyChanged -= System_PropertyChanged;
            }

            Systems.Clear();
            foreach (MepSystemInfo info in _service.LoadSystems(_document))
            {
                SystemSchemeSystemViewModel viewModel = new SystemSchemeSystemViewModel(info);
                viewModel.IsSelected = selectedIds.Contains(info.Id) &&
                                       !(_hideCreated && info.HasScheme);
                viewModel.PropertyChanged += System_PropertyChanged;
                Systems.Add(viewModel);
            }

            SystemsView.Refresh();

            BaseViews.Clear();
            foreach (View3DInfo view in _service.LoadThreeDViews(_document))
            {
                BaseViews.Add(view);
            }

            View3DInfo baseView = null;
            if (previousBaseViewId.HasValue)
            {
                baseView = BaseViews.FirstOrDefault(view => view.Id == previousBaseViewId.Value);
            }

            if (baseView == null && _activeViewId.HasValue)
            {
                baseView = BaseViews.FirstOrDefault(view => view.Id == _activeViewId.Value);
            }

            SelectedBaseView = baseView ?? BaseViews.FirstOrDefault();

            IsReadOnly = _document.IsReadOnly;
            ParameterStatusInfo status = _service.GetParameterStatus(_document);
            ParameterStatusText = status.Message;
            IsParameterConflict = status.IsConflict;
            ParameterBadgeText = status.State == ParameterState.Exists
                ? "в проекте"
                : status.State == ParameterState.WillCreate
                    ? "авто"
                    : "конфликт";

            if (!_isCombinedNameEdited)
            {
                UpdateAutoCombinedName();
            }

            RaiseSystemState();
            RaiseListState();
            OnPropertyChanged(nameof(IsNoBaseViewsVisible));
        }

        public void SetBusy(bool isBusy, string text)
        {
            IsBusy = isBusy;
            BusyText = text;
        }

        public void SelectAllVisible()
        {
            ClearNetworkGroups();
            ApplySelection(SystemsView.Cast<SystemSchemeSystemViewModel>(), true);
            _selectionAnchor = null;
        }

        public void ClearSelection()
        {
            ClearNetworkGroups();
            ApplySelection(Systems, false);
            _selectionAnchor = null;
        }

        public void SetSelectionAnchor(SystemSchemeSystemViewModel system)
        {
            _selectionAnchor = system;
        }

        public void ToggleRangeSelection(SystemSchemeSystemViewModel target)
        {
            if (target == null)
            {
                return;
            }

            List<SystemSchemeSystemViewModel> visible = SystemsView
                .Cast<SystemSchemeSystemViewModel>()
                .ToList();
            int targetIndex = visible.IndexOf(target);
            if (targetIndex < 0)
            {
                return;
            }

            int anchorIndex = _selectionAnchor == null ? -1 : visible.IndexOf(_selectionAnchor);
            if (anchorIndex < 0)
            {
                anchorIndex = targetIndex;
                _selectionAnchor = target;
            }

            bool newState = !target.IsSelected;
            int from = Math.Min(anchorIndex, targetIndex);
            int to = Math.Max(anchorIndex, targetIndex);
            ClearNetworkGroups();
            ApplySelection(visible.GetRange(from, to - from + 1), newState);
        }

        private void ApplySelection(IEnumerable<SystemSchemeSystemViewModel> systems, bool isSelected)
        {
            _applyingSelection = true;
            try
            {
                foreach (SystemSchemeSystemViewModel system in systems)
                {
                    system.IsSelected = isSelected;
                }
            }
            finally
            {
                _applyingSelection = false;
            }

            if (!_isCombinedNameEdited)
            {
                UpdateAutoCombinedName();
            }

            RaiseSystemState();
        }

        public IReadOnlyList<SystemNetworkSuggestion> FindNetworks(SystemNetworkSearchOptions options)
        {
            return _service.FindContinuationNetworks(_document, options);
        }

        public void ApplyNetworkSuggestions(IReadOnlyList<SystemNetworkSuggestion> suggestions)
        {
            if (suggestions == null)
            {
                return;
            }

            List<SystemNetworkSuggestion> valid = suggestions
                .Where(item => item != null && item.SystemIds != null && item.SystemIds.Count > 0)
                .ToList();
            if (valid.Count == 0)
            {
                return;
            }

            HashSet<long> selectedIds = new HashSet<long>();
            foreach (SystemNetworkSuggestion suggestion in valid)
            {
                selectedIds.UnionWith(suggestion.SystemIds);
            }

            _selectionAnchor = null;
            if (!string.IsNullOrEmpty(_searchText))
            {
                SearchText = string.Empty;
            }

            _applyingSelection = true;
            try
            {
                foreach (SystemSchemeSystemViewModel system in Systems)
                {
                    system.IsSelected = selectedIds.Contains(system.Id) &&
                                        !(_hideCreated && system.HasScheme);
                }
            }
            finally
            {
                _applyingSelection = false;
            }

            _networkGroups.Clear();
            _networkGroups.AddRange(valid);
            _isCombinedNameEdited = false;

            if (valid.Count > 1)
            {
                _isCombinedMode = false;
                _isGroupedMode = true;
            }
            else
            {
                _isGroupedMode = false;
                _isCombinedMode = true;
                UpdateAutoCombinedName();
            }

            OnPropertyChanged(nameof(HasNetworkGroups));
            OnPropertyChanged(nameof(IsGroupedMode));
            OnPropertyChanged(nameof(IsCombinedMode));
            OnPropertyChanged(nameof(IsSeparateMode));
            RaiseSystemState();
        }

        private void ClearNetworkGroups()
        {
            if (_networkGroups.Count == 0)
            {
                return;
            }

            _networkGroups.Clear();
            bool changedMode = false;
            if (_isGroupedMode)
            {
                _isGroupedMode = false;
                _isCombinedMode = true;
                changedMode = true;
            }

            OnPropertyChanged(nameof(HasNetworkGroups));
            OnPropertyChanged(nameof(IsGroupedMode));
            if (changedMode)
            {
                OnPropertyChanged(nameof(IsCombinedMode));
                OnPropertyChanged(nameof(IsSeparateMode));
            }

            RaiseSystemState();
        }

        public bool TryValidate(out string error)
        {
            if (IsReadOnly)
            {
                error = "Документ открыт только для чтения.";
                return false;
            }

            if (IsParameterConflict)
            {
                error = ParameterStatusText;
                return false;
            }

            if (SelectedSystemCount == 0)
            {
                error = "Выберите хотя бы одну инженерную систему.";
                return false;
            }

            if (IsGroupedMode)
            {
                if (_networkGroups.Count == 0)
                {
                    error = "Не выбрано ни одной найденной сети.";
                    return false;
                }

                foreach (SystemNetworkSuggestion group in _networkGroups)
                {
                    if (string.IsNullOrWhiteSpace(BuildNetworkGroupName(group)))
                    {
                        error = "Не удалось определить имя схемы для одной из сетей.";
                        return false;
                    }
                }

                error = null;
                return true;
            }

            if (IsCombinedMode && string.IsNullOrWhiteSpace(EffectiveCombinedName))
            {
                error = "Укажите имя общей схемы.";
                return false;
            }

            error = null;
            return true;
        }

        public SystemSchemeOptions BuildOptions()
        {
            SystemSchemeOptions options = new SystemSchemeOptions
            {
                IsCombined = !IsGroupedMode && IsCombinedMode,
                CombinedName = !IsGroupedMode && IsCombinedMode ? EffectiveCombinedName : null,
                Prefix = Prefix,
                BaseViewId = SelectedBaseView?.Id ?? -1,
                LockViews = LockViews
            };

            if (IsGroupedMode)
            {
                foreach (SystemNetworkSuggestion group in _networkGroups)
                {
                    SystemSchemeGroupOptions groupOptions = new SystemSchemeGroupOptions
                    {
                        ViewName = BuildNetworkGroupName(group)
                    };
                    if (group.SystemIds != null)
                    {
                        groupOptions.SystemIds.AddRange(group.SystemIds);
                    }

                    options.Groups.Add(groupOptions);
                }
            }

            foreach (SystemSchemeSystemViewModel system in Systems.Where(item => item.IsSelected))
            {
                options.SelectedSystemIds.Add(system.Id);
            }

            return options;
        }

        public SystemSchemeReport Create(SystemSchemeOptions options)
        {
            return _service.CreateSchemes(_document, options);
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private bool FilterSystem(object item)
        {
            SystemSchemeSystemViewModel system = item as SystemSchemeSystemViewModel;
            if (system == null)
            {
                return false;
            }

            if (_hideCreated && system.HasScheme)
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(SearchText))
            {
                return true;
            }

            string search = SearchText.Trim();
            return Contains(system.Name, search) ||
                   Contains(system.TypeName, search) ||
                   Contains(system.Kind, search);
        }

        private static bool Contains(string value, string search)
        {
            return !string.IsNullOrEmpty(value) &&
                   value.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        private string BuildAutoCombinedName()
        {
            List<string> names = Systems
                .Where(system => system.IsSelected)
                .Select(system => system.Name)
                .ToList();
            if (names.Count == 0)
            {
                return string.Empty;
            }

            string prefix = (Prefix ?? string.Empty).Trim();
            return prefix + string.Join("+", names);
        }

        private string BuildNetworkGroupName(SystemNetworkSuggestion group)
        {
            if (group == null)
            {
                return string.Empty;
            }

            List<string> names = new List<string>();
            if (group.SystemNames != null)
            {
                foreach (string name in group.SystemNames)
                {
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        names.Add(name.Trim());
                    }
                }
            }

            if (names.Count == 0)
            {
                return string.Empty;
            }

            string prefix = (Prefix ?? string.Empty).Trim();
            return prefix + string.Join("+", names);
        }

        private void UpdateAutoCombinedName()
        {
            string autoName = BuildAutoCombinedName();
            if (string.Equals(_combinedName ?? string.Empty, autoName, StringComparison.Ordinal))
            {
                return;
            }

            _updatingCombinedName = true;
            try
            {
                CombinedName = autoName;
            }
            finally
            {
                _updatingCombinedName = false;
            }
        }

        private void System_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(SystemSchemeSystemViewModel.IsSelected))
            {
                return;
            }

            if (_applyingSelection)
            {
                return;
            }

            ClearNetworkGroups();
            _selectionAnchor = sender as SystemSchemeSystemViewModel ?? _selectionAnchor;
            if (!_isCombinedNameEdited)
            {
                UpdateAutoCombinedName();
            }

            RaiseSystemState();
        }

        private void RaiseSystemState()
        {
            OnPropertyChanged(nameof(SelectedSystemCount));
            OnPropertyChanged(nameof(SelectionSummary));
            OnPropertyChanged(nameof(CanCreate));
        }

        private void RaiseListState()
        {
            OnPropertyChanged(nameof(HasSystems));
            OnPropertyChanged(nameof(IsNoSystemsVisible));
            OnPropertyChanged(nameof(IsListEmptyVisible));
            OnPropertyChanged(nameof(EmptyTitle));
            OnPropertyChanged(nameof(EmptyHint));
            OnPropertyChanged(nameof(SystemsBadgeText));
        }

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
