using System.Runtime.Serialization;

namespace RevMate.Revit.Services
{
    /// <summary>Сведения об активном документе.</summary>
    [DataContract]
    public sealed class DocumentInfo
    {
        [DataMember]
        public string Title { get; set; }

        [DataMember]
        public string PathName { get; set; }

        [DataMember]
        public bool IsReadOnly { get; set; }

        [DataMember]
        public bool IsWorkshared { get; set; }

        [DataMember]
        public bool IsModified { get; set; }

        [DataMember]
        public bool IsFamilyDocument { get; set; }
    }

    /// <summary>Краткие сведения о виде.</summary>
    [DataContract]
    public sealed class ViewInfo
    {
        [DataMember]
        public long Id { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public string ViewType { get; set; }

        [DataMember]
        public bool IsTemplate { get; set; }

        [DataMember]
        public int Scale { get; set; }
    }

    /// <summary>Краткие сведения о листе.</summary>
    [DataContract]
    public sealed class SheetInfo
    {
        [DataMember]
        public long Id { get; set; }

        [DataMember]
        public string Number { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public bool IsPlaceholder { get; set; }
    }

    /// <summary>Краткие сведения о спецификации.</summary>
    [DataContract]
    public sealed class ScheduleInfo
    {
        [DataMember]
        public long Id { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public string Category { get; set; }

        [DataMember]
        public bool IsTemplate { get; set; }
    }

    /// <summary>Уровень с отметкой в единицах проекта.</summary>
    [DataContract]
    public sealed class LevelInfo
    {
        [DataMember]
        public long Id { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public double Elevation { get; set; }

        [DataMember]
        public string ElevationText { get; set; }
    }

    /// <summary>Краткие сведения об элементе модели.</summary>
    [DataContract]
    public sealed class ElementInfo
    {
        [DataMember]
        public long Id { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public string Category { get; set; }

        [DataMember]
        public long CategoryId { get; set; }

        [DataMember]
        public string TypeName { get; set; }

        [DataMember]
        public string FamilyName { get; set; }

        [DataMember]
        public string LevelName { get; set; }

        [DataMember]
        public string OwnerViewName { get; set; }

        [DataMember]
        public bool IsElementType { get; set; }

        [DataMember]
        public bool IsPinned { get; set; }
    }

    /// <summary>Значение одного параметра элемента.</summary>
    [DataContract]
    public sealed class ParameterInfo
    {
        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public long Id { get; set; }

        [DataMember]
        public string StorageType { get; set; }

        [DataMember]
        public string Value { get; set; }

        [DataMember]
        public bool IsReadOnly { get; set; }

        [DataMember]
        public bool IsShared { get; set; }

        [DataMember]
        public bool IsBuiltIn { get; set; }
    }

    /// <summary>Результат выделения.</summary>
    [DataContract]
    public sealed class SelectionResult
    {
        [DataMember]
        public int Requested { get; set; }

        [DataMember]
        public int Selected { get; set; }
    }

    /// <summary>Результат зума.</summary>
    [DataContract]
    public sealed class ZoomResult
    {
        [DataMember]
        public int Requested { get; set; }

        [DataMember]
        public int Affected { get; set; }
    }

    /// <summary>Результат подсветки: выделение и зум без изменения модели.</summary>
    [DataContract]
    public sealed class HighlightResult
    {
        [DataMember]
        public int Requested { get; set; }

        [DataMember]
        public int Selected { get; set; }

        [DataMember]
        public bool Zoomed { get; set; }
    }
}
