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

        [DataMember]
        public bool? Clear { get; set; }
    }

    /// <summary>Аргументы activate_view.</summary>
    [DataContract]
    public sealed class ActivateViewArgs
    {
        [DataMember]
        public int ViewId { get; set; }
    }
}
