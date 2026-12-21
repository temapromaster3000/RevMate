using System.Collections.Generic;
using System.Runtime.Serialization;

namespace RevMate.Mcp.Contracts
{
    /// <summary>Аргументы get_selection.</summary>
    [DataContract]
    public sealed class GetSelectionArgs
    {
        [DataMember]
        public int? Limit { get; set; }
    }

    /// <summary>Аргументы list_levels.</summary>
    [DataContract]
    public sealed class ListLevelsArgs
    {
        [DataMember]
        public int? Limit { get; set; }
    }

    /// <summary>Аргументы list_views.</summary>
    [DataContract]
    public sealed class ListViewsArgs
    {
        [DataMember]
        public string NameContains { get; set; }

        [DataMember]
        public string ViewType { get; set; }

        [DataMember]
        public bool? IncludeTemplates { get; set; }

        [DataMember]
        public int? Limit { get; set; }
    }

    /// <summary>Аргументы list_sheets.</summary>
    [DataContract]
    public sealed class ListSheetsArgs
    {
        [DataMember]
        public string NameContains { get; set; }

        [DataMember]
        public int? Limit { get; set; }
    }

    /// <summary>Аргументы list_schedules.</summary>
    [DataContract]
    public sealed class ListSchedulesArgs
    {
        [DataMember]
        public string NameContains { get; set; }

        [DataMember]
        public int? Limit { get; set; }
    }

    /// <summary>Аргументы get_element.</summary>
    [DataContract]
    public sealed class GetElementArgs
    {
        [DataMember]
        public int ElementId { get; set; }
    }

    /// <summary>Аргументы get_parameters.</summary>
    [DataContract]
    public sealed class GetParametersArgs
    {
        [DataMember]
        public int ElementId { get; set; }

        [DataMember]
        public int? Limit { get; set; }
    }

    /// <summary>Аргументы select_elements.</summary>
    [DataContract]
    public sealed class SelectElementsArgs
    {
        [DataMember]
        public List<int> ElementIds { get; set; }
    }

    /// <summary>Аргументы zoom_to_elements.</summary>
    [DataContract]
    public sealed class ZoomToElementsArgs
    {
        [DataMember]
        public List<int> ElementIds { get; set; }
    }

    /// <summary>Аргументы highlight_elements.</summary>
    [DataContract]
    public sealed class HighlightElementsArgs
    {
        [DataMember]
        public List<int> ElementIds { get; set; }
    }

    /// <summary>Аргументы activate_view.</summary>
    [DataContract]
    public sealed class ActivateViewArgs
    {
        [DataMember]
        public int ViewId { get; set; }
    }

    /// <summary>Одно изменение параметра в preview_set_parameters.</summary>
    [DataContract]
    public sealed class ParameterChangeArgs
    {
        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public int? ParameterId { get; set; }

        [DataMember]
        public string Value { get; set; }
    }

    /// <summary>Аргументы preview_set_parameters.</summary>
    [DataContract]
    public sealed class PreviewSetParametersArgs
    {
        [DataMember]
        public int ElementId { get; set; }

        [DataMember]
        public List<ParameterChangeArgs> Changes { get; set; }
    }

    /// <summary>Аргументы apply_*: ссылка на preview.</summary>
    [DataContract]
    public sealed class PreviewRefArgs
    {
        [DataMember]
        public string PreviewId { get; set; }
    }

    /// <summary>Аргументы preview_create_sheet.</summary>
    [DataContract]
    public sealed class PreviewCreateSheetArgs
    {
        [DataMember]
        public string Number { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public int? TitleBlockId { get; set; }
    }

    /// <summary>Аргументы preview_place_view.</summary>
    [DataContract]
    public sealed class PreviewPlaceViewArgs
    {
        [DataMember]
        public int ViewId { get; set; }

        [DataMember]
        public int SheetId { get; set; }

        [DataMember]
        public double X { get; set; }

        [DataMember]
        public double Y { get; set; }
    }

    /// <summary>Аргументы preview_create_view.</summary>
    [DataContract]
    public sealed class PreviewCreateViewArgs
    {
        [DataMember]
        public int LevelId { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public int? ViewFamilyTypeId { get; set; }
    }

    /// <summary>Аргументы preview_create_schedule.</summary>
    [DataContract]
    public sealed class PreviewCreateScheduleArgs
    {
        [DataMember]
        public int CategoryId { get; set; }

        [DataMember]
        public string Name { get; set; }
    }
}
