using System.ComponentModel;
using System.Runtime.CompilerServices;
using RevMate.Core.SystemSchemes;

namespace RevMate.Revit.Modules.SystemSchemes.ViewModels
{
    /// <summary>
    /// Строка списка инженерных систем.
    /// </summary>
    public sealed class SystemSchemeSystemViewModel : INotifyPropertyChanged
    {
        private bool _isSelected;

        public SystemSchemeSystemViewModel(MepSystemInfo info)
        {
            Id = info.Id;
            Name = info.Name;
            TypeName = info.TypeName;
            Kind = info.Kind;
            ElementCount = info.ElementCount;
            HasScheme = info.HasScheme;
        }

        public long Id { get; private set; }

        public string Name { get; private set; }

        public string TypeName { get; private set; }

        public string Kind { get; private set; }

        public int ElementCount { get; private set; }

        public bool HasScheme { get; private set; }

        public string TypeNameDisplay
        {
            get { return string.IsNullOrWhiteSpace(TypeName) ? "—" : TypeName; }
        }

        public bool IsSelected
        {
            get { return _isSelected; }
            set
            {
                if (_isSelected == value)
                {
                    return;
                }

                _isSelected = value;
                OnPropertyChanged();
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
