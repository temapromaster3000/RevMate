using System.Collections.Generic;

namespace RevMate.Core.Sortaments
{
    /// <summary>
    /// Результат замены одного сортамента.
    /// </summary>
    public sealed class SortamentResult
    {
        public long OriginalSegmentId { get; set; }

        public long FinalSegmentId { get; set; }

        public string OriginalSegmentName { get; set; }

        public string FinalSegmentName { get; set; }

        public int AddedSizeCount { get; set; }

        public int UpdatedSizeCount { get; set; }

        public int RemovedSizeCount { get; set; }

        public int MigratedPipeCount { get; set; }

        public int UpdatedRoutingPreferenceCount { get; set; }

        public bool UsedReplacement { get; set; }

        public bool OldSegmentDeleted { get; set; }

        public List<string> Details { get; set; } = new List<string>();

        public List<string> Warnings { get; set; } = new List<string>();
    }

    public sealed class SortamentApplyResult
    {
        public List<SortamentResult> Segments { get; set; } = new List<SortamentResult>();

        public int ProcessedSegmentCount { get; set; }

        public int AddedSizeCount { get; set; }

        public int UpdatedSizeCount { get; set; }

        public int RemovedSizeCount { get; set; }

        public int MigratedPipeCount { get; set; }

        public int UpdatedRoutingPreferenceCount { get; set; }

        public List<string> Details { get; set; } = new List<string>();

        public List<string> Warnings { get; set; } = new List<string>();
    }
}
