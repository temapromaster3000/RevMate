using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using RevMate.Core.Sortaments;

namespace RevMate.Revit.Modules.Sortaments.ViewModels
{
    /// <summary>
    /// Строка таблицы размеров. DN — ключ, наружный диаметр и стенка — редактируемые.
    /// Текстовые свойства нужны, чтобы принимать и точку, и запятую как разделитель.
    /// </summary>
    public sealed class SizeRowViewModel : INotifyPropertyChanged
    {
        private const double Tolerance = 0.0005;

        private double _originalOuterDiameter;
        private double _originalWallThickness;
        private string _originalOuterText;
        private string _originalWallText;
        private string _outerDiameterText;
        private string _wallThicknessText;
        private string _innerDiameterText;
        private string _errorMessage;
        private bool _hasError;
        private bool _isNew;
        private int _usedPipeCount;

        public SizeRowViewModel(SortamentSize size)
        {
            NominalDiameter = size.NominalDiameter;
            _outerDiameterText = Format(size.OuterDiameter);
            _wallThicknessText = Format(size.WallThickness);
            _originalOuterDiameter = size.OuterDiameter;
            _originalWallThickness = size.WallThickness;
            _originalOuterText = _outerDiameterText;
            _originalWallText = _wallThicknessText;
            _isNew = !size.IsExisting;
            _usedPipeCount = size.UsedPipeCount;
            UsedInSizeLists = size.UsedInSizeLists;
            UsedInSizing = size.UsedInSizing;
            UpdateComputed();
        }

        public double NominalDiameter { get; }

        public string NominalDiameterText
        {
            get { return Format(NominalDiameter); }
        }

        public string OuterDiameterText
        {
            get { return _outerDiameterText; }
            set
            {
                if (_outerDiameterText == value)
                {
                    return;
                }

                _outerDiameterText = value;
                OnPropertyChanged();
                UpdateComputed();
            }
        }

        public string WallThicknessText
        {
            get { return _wallThicknessText; }
            set
            {
                if (_wallThicknessText == value)
                {
                    return;
                }

                _wallThicknessText = value;
                OnPropertyChanged();
                UpdateComputed();
            }
        }

        public string InnerDiameterText
        {
            get { return _innerDiameterText; }
            private set
            {
                if (_innerDiameterText == value)
                {
                    return;
                }

                _innerDiameterText = value;
                OnPropertyChanged();
            }
        }

        public bool HasError
        {
            get { return _hasError; }
            private set
            {
                if (_hasError == value)
                {
                    return;
                }

                _hasError = value;
                OnPropertyChanged();
            }
        }

        public string ErrorMessage
        {
            get { return _errorMessage; }
            private set
            {
                if (_errorMessage == value)
                {
                    return;
                }

                _errorMessage = value;
                OnPropertyChanged();
            }
        }

        public bool IsNew
        {
            get { return _isNew; }
            private set
            {
                if (_isNew == value)
                {
                    return;
                }

                _isNew = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsDirty));
            }
        }

        public bool IsDirty
        {
            get
            {
                if (IsNew)
                {
                    return true;
                }

                if (HasError)
                {
                    return true;
                }

                if (string.Equals(OuterDiameterText, _originalOuterText) &&
                    string.Equals(WallThicknessText, _originalWallText))
                {
                    return false;
                }

                double outer;
                double wall;
                if (!TryParse(OuterDiameterText, out outer) ||
                    !TryParse(WallThicknessText, out wall))
                {
                    return true;
                }

                return Math.Abs(outer - _originalOuterDiameter) > Tolerance ||
                       Math.Abs(wall - _originalWallThickness) > Tolerance;
            }
        }

        public int UsedPipeCount
        {
            get { return _usedPipeCount; }
            private set
            {
                if (_usedPipeCount == value)
                {
                    return;
                }

                _usedPipeCount = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsUsedByPipes));
            }
        }

        public bool IsUsedByPipes
        {
            get { return UsedPipeCount > 0; }
        }

        public bool UsedInSizeLists { get; set; }

        public bool UsedInSizing { get; set; }

        public bool Validate()
        {
            if (HasError)
            {
                return false;
            }

            double outer;
            double wall;
            if (!TryParse(OuterDiameterText, out outer))
            {
                SetError("Введите положительный наружный диаметр.");
                return false;
            }

            if (!TryParse(WallThicknessText, out wall))
            {
                SetError("Введите положительную толщину стенки.");
                return false;
            }

            if (outer - 2.0 * wall <= Tolerance)
            {
                SetError("Внутренний диаметр должен быть больше нуля.");
                return false;
            }

            return true;
        }

        public bool TryCreateModel(out SortamentSize size, out string error)
        {
            size = null;
            error = null;

            if (!Validate())
            {
                error = ErrorMessage ?? "Некорректное значение.";
                return false;
            }

            double outer;
            double wall;
            TryParse(OuterDiameterText, out outer);
            TryParse(WallThicknessText, out wall);

            if (!IsNew &&
                Math.Abs(outer - _originalOuterDiameter) <= Tolerance &&
                Math.Abs(wall - _originalWallThickness) <= Tolerance)
            {
                outer = _originalOuterDiameter;
                wall = _originalWallThickness;
            }

            size = new SortamentSize
            {
                NominalDiameter = NominalDiameter,
                OuterDiameter = outer,
                WallThickness = wall,
                UsedInSizeLists = UsedInSizeLists,
                UsedInSizing = UsedInSizing,
                IsExisting = !IsNew,
                UsedPipeCount = UsedPipeCount
            };

            return true;
        }

        public void MarkSaved()
        {
            double outer;
            double wall;
            if (TryParse(OuterDiameterText, out outer) &&
                TryParse(WallThicknessText, out wall))
            {
                _originalOuterDiameter = outer;
                _originalWallThickness = wall;
                _originalOuterText = OuterDiameterText;
                _originalWallText = WallThicknessText;
            }

            _isNew = false;
            OnPropertyChanged(nameof(IsNew));
            OnPropertyChanged(nameof(IsDirty));
        }

        public void Reset(SortamentSize size)
        {
            _originalOuterDiameter = size.OuterDiameter;
            _originalWallThickness = size.WallThickness;
            _originalOuterText = Format(size.OuterDiameter);
            _originalWallText = Format(size.WallThickness);
            _outerDiameterText = _originalOuterText;
            _wallThicknessText = _originalWallText;
            _usedPipeCount = size.UsedPipeCount;
            UsedInSizeLists = size.UsedInSizeLists;
            UsedInSizing = size.UsedInSizing;
            _isNew = false;

            OnPropertyChanged(nameof(OuterDiameterText));
            OnPropertyChanged(nameof(WallThicknessText));
            OnPropertyChanged(nameof(UsedPipeCount));
            OnPropertyChanged(nameof(IsUsedByPipes));
            OnPropertyChanged(nameof(IsNew));
            UpdateComputed();
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void UpdateComputed()
        {
            double outer;
            double wall;

            if (!TryParse(OuterDiameterText, out outer))
            {
                InnerDiameterText = "—";
                SetError("Введите положительный наружный диаметр.");
            }
            else if (!TryParse(WallThicknessText, out wall))
            {
                InnerDiameterText = "—";
                SetError("Введите положительную толщину стенки.");
            }
            else if (outer - 2.0 * wall <= Tolerance)
            {
                InnerDiameterText = Format(outer - 2.0 * wall);
                SetError("Внутренний диаметр должен быть больше нуля.");
            }
            else
            {
                InnerDiameterText = Format(outer - 2.0 * wall);
                SetError(null);
            }

            OnPropertyChanged(nameof(IsDirty));
        }

        private void SetError(string message)
        {
            ErrorMessage = message;
            HasError = !string.IsNullOrEmpty(message);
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

        private static string Format(double value)
        {
            return value.ToString("0.###", CultureInfo.CurrentCulture);
        }

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
