using System.Collections.Generic;

namespace RevMate.Core.Sortaments
{
    /// <summary>
    /// Каталог PipeSegment и его размеры.
    /// </summary>
    public sealed class SortamentSegment
    {
        public long Id { get; set; }

        public string Name { get; set; }

        public string MaterialName { get; set; }

        public string ScheduleName { get; set; }

        public int SizeCount { get; set; }

        public int UsedPipeCount { get; set; }

        public List<SortamentSize> Sizes { get; } = new List<SortamentSize>();
    }
}
