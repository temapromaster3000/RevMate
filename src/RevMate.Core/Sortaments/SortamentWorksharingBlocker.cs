namespace RevMate.Core.Sortaments
{
    /// <summary>
    /// Элемент, который занят в файл-хранилище и мешает изменению сортамента.
    /// </summary>
    public sealed class SortamentWorksharingBlocker
    {
        public long ElementId { get; set; }

        public string Kind { get; set; }

        public string Name { get; set; }

        public string Owner { get; set; }

        public string Reason { get; set; }
    }
}
