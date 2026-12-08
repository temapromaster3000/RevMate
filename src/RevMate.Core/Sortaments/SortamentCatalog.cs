using System.Collections.Generic;

namespace RevMate.Core.Sortaments
{
    /// <summary>
    /// Снимок сортаментов открытого документа.
    /// </summary>
    public sealed class SortamentCatalog
    {
        public string DocumentTitle { get; set; }

        public string UnitName { get; set; }

        public bool IsReadOnly { get; set; }

        public bool IsWorkshared { get; set; }

        public List<SortamentSegment> Segments { get; } = new List<SortamentSegment>();
    }
}
