using System.Collections.Generic;

namespace RevMate.Core.Sortaments
{
    /// <summary>
    /// Проверенный план изменения одного сортамента. Строится до записи в модель.
    /// </summary>
    public sealed class SortamentChangePlan
    {
        public long SegmentId { get; set; }

        public string SegmentName { get; set; }

        public List<SortamentSize> OriginalSizes { get; set; } = new List<SortamentSize>();

        public List<SortamentSize> RequestedSizes { get; set; } = new List<SortamentSize>();

        public List<SortamentSizeChange> Changes { get; set; } = new List<SortamentSizeChange>();

        public int UsedPipeCount { get; set; }

        public int RoutingPreferenceRuleCount { get; set; }

        public bool HasChanges { get; set; }

        public bool RequiresReplacement { get; set; }

        public int AddedSizeCount { get; set; }

        public int UpdatedSizeCount { get; set; }

        public int RemovedSizeCount { get; set; }

        public string CatalogHash { get; set; }

        public List<SortamentWorksharingBlocker> Blockers { get; set; } = new List<SortamentWorksharingBlocker>();

        public List<string> Warnings { get; set; } = new List<string>();
    }

    public sealed class SortamentSizeChange
    {
        public string Operation { get; set; }

        public SortamentSize Size { get; set; }

        public SortamentSize PreviousSize { get; set; }
    }
}
