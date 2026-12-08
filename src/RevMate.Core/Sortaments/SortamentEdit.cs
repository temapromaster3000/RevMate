using System.Collections.Generic;

namespace RevMate.Core.Sortaments
{
    /// <summary>
    /// Предлагаемое состояние одного сортамента.
    /// </summary>
    public sealed class SortamentEdit
    {
        public long SegmentId { get; set; }

        public string SegmentName { get; set; }

        public List<SortamentSize> Sizes { get; set; } = new List<SortamentSize>();
    }
}
