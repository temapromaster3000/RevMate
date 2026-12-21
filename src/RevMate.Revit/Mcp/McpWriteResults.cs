using System.Collections.Generic;
using System.Runtime.Serialization;

namespace RevMate.Revit.Mcp
{
    [DataContract]
    public sealed class McpParameterChangePreview
    {
        [DataMember]
        public long ParameterId { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public string StorageType { get; set; }

        [DataMember]
        public string OldValue { get; set; }

        [DataMember]
        public string NewValue { get; set; }
    }

    [DataContract]
    public sealed class McpSetParametersPreviewResult
    {
        [DataMember]
        public string PreviewId { get; set; }

        [DataMember]
        public long ExpiresUtcMs { get; set; }

        [DataMember]
        public long ElementId { get; set; }

        [DataMember]
        public string ElementName { get; set; }

        [DataMember]
        public List<McpParameterChangePreview> Changes { get; set; }

        [DataMember]
        public List<string> Warnings { get; set; }
    }

    [DataContract]
    public sealed class McpCreateSheetPreviewResult
    {
        [DataMember]
        public string PreviewId { get; set; }

        [DataMember]
        public long ExpiresUtcMs { get; set; }

        [DataMember]
        public string Number { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public long TitleBlockId { get; set; }

        [DataMember]
        public string TitleBlockName { get; set; }

        [DataMember]
        public List<string> Warnings { get; set; }
    }

    [DataContract]
    public sealed class McpPlaceViewPreviewResult
    {
        [DataMember]
        public string PreviewId { get; set; }

        [DataMember]
        public long ExpiresUtcMs { get; set; }

        [DataMember]
        public long ViewId { get; set; }

        [DataMember]
        public string ViewName { get; set; }

        [DataMember]
        public long SheetId { get; set; }

        [DataMember]
        public string SheetNumber { get; set; }

        [DataMember]
        public string SheetName { get; set; }

        [DataMember]
        public double X { get; set; }

        [DataMember]
        public double Y { get; set; }

        [DataMember]
        public string LengthUnit { get; set; }

        [DataMember]
        public List<string> Warnings { get; set; }
    }

    [DataContract]
    public sealed class McpCreateViewPreviewResult
    {
        [DataMember]
        public string PreviewId { get; set; }

        [DataMember]
        public long ExpiresUtcMs { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public long LevelId { get; set; }

        [DataMember]
        public string LevelName { get; set; }

        [DataMember]
        public long ViewFamilyTypeId { get; set; }

        [DataMember]
        public string ViewFamilyTypeName { get; set; }

        [DataMember]
        public List<string> Warnings { get; set; }
    }

    [DataContract]
    public sealed class McpCreateSchedulePreviewResult
    {
        [DataMember]
        public string PreviewId { get; set; }

        [DataMember]
        public long ExpiresUtcMs { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public long CategoryId { get; set; }

        [DataMember]
        public string CategoryName { get; set; }

        [DataMember]
        public List<string> Warnings { get; set; }
    }

    [DataContract]
    public sealed class McpApplyResult
    {
        [DataMember]
        public string PreviewId { get; set; }

        [DataMember]
        public string Operation { get; set; }

        [DataMember]
        public long ElementId { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public string Summary { get; set; }

        [DataMember]
        public List<McpParameterChangePreview> Changes { get; set; }

        [DataMember]
        public List<string> Warnings { get; set; }
    }
}
