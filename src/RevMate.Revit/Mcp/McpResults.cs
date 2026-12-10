using System.Collections.Generic;
using System.Runtime.Serialization;
using RevMate.Revit.Services;

namespace RevMate.Revit.Mcp
{
    /// <summary>Ответ инструмента status.</summary>
    [DataContract]
    public sealed class McpStatusResult
    {
        [DataMember]
        public bool Connected { get; set; }

        [DataMember]
        public int Protocol { get; set; }

        [DataMember]
        public string PluginVersion { get; set; }

        [DataMember]
        public string RevitVersion { get; set; }

        [DataMember]
        public string RevitBuild { get; set; }

        [DataMember]
        public string UserName { get; set; }

        [DataMember]
        public string PipeName { get; set; }

        [DataMember]
        public long StartedUtcMs { get; set; }

        [DataMember]
        public bool WriteEnabled { get; set; }

        [DataMember]
        public string LengthUnit { get; set; }

        [DataMember]
        public DocumentInfo Document { get; set; }

        [DataMember]
        public ViewInfo ActiveView { get; set; }
    }

    [DataContract]
    public sealed class McpViewListResult
    {
        [DataMember]
        public int Total { get; set; }

        [DataMember]
        public int Returned { get; set; }

        [DataMember]
        public bool Truncated { get; set; }

        [DataMember]
        public List<ViewInfo> Items { get; set; }
    }

    [DataContract]
    public sealed class McpSheetListResult
    {
        [DataMember]
        public int Total { get; set; }

        [DataMember]
        public int Returned { get; set; }

        [DataMember]
        public bool Truncated { get; set; }

        [DataMember]
        public List<SheetInfo> Items { get; set; }
    }

    [DataContract]
    public sealed class McpScheduleListResult
    {
        [DataMember]
        public int Total { get; set; }

        [DataMember]
        public int Returned { get; set; }

        [DataMember]
        public bool Truncated { get; set; }

        [DataMember]
        public List<ScheduleInfo> Items { get; set; }
    }

    [DataContract]
    public sealed class McpLevelListResult
    {
        [DataMember]
        public string LengthUnit { get; set; }

        [DataMember]
        public int Total { get; set; }

        [DataMember]
        public int Returned { get; set; }

        [DataMember]
        public bool Truncated { get; set; }

        [DataMember]
        public List<LevelInfo> Items { get; set; }
    }

    [DataContract]
    public sealed class McpSelectionResult
    {
        [DataMember]
        public int Total { get; set; }

        [DataMember]
        public int Returned { get; set; }

        [DataMember]
        public bool Truncated { get; set; }

        [DataMember]
        public List<ElementInfo> Items { get; set; }
    }

    [DataContract]
    public sealed class McpElementResult
    {
        [DataMember]
        public ElementInfo Element { get; set; }

        [DataMember]
        public int ParameterCount { get; set; }
    }

    [DataContract]
    public sealed class McpParameterListResult
    {
        [DataMember]
        public long ElementId { get; set; }

        [DataMember]
        public int Total { get; set; }

        [DataMember]
        public int Returned { get; set; }

        [DataMember]
        public bool Truncated { get; set; }

        [DataMember]
        public List<ParameterInfo> Parameters { get; set; }
    }
}
