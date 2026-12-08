namespace RevMate.Core.Sortaments
{
    /// <summary>
    /// Один размер сортамента в единицах отображения документа.
    /// DN — ключ размера и не меняется при редактировании.
    /// </summary>
    public sealed class SortamentSize
    {
        public double NominalDiameter { get; set; }

        public double OuterDiameter { get; set; }

        public double WallThickness { get; set; }

        public double InnerDiameter
        {
            get { return OuterDiameter - 2.0 * WallThickness; }
        }

        public bool UsedInSizeLists { get; set; } = true;

        public bool UsedInSizing { get; set; } = true;

        public bool IsExisting { get; set; } = true;

        public int UsedPipeCount { get; set; }

        public bool IsUsedByPipes
        {
            get { return UsedPipeCount > 0; }
        }

        public SortamentSize Clone()
        {
            return new SortamentSize
            {
                NominalDiameter = NominalDiameter,
                OuterDiameter = OuterDiameter,
                WallThickness = WallThickness,
                UsedInSizeLists = UsedInSizeLists,
                UsedInSizing = UsedInSizing,
                IsExisting = IsExisting,
                UsedPipeCount = UsedPipeCount
            };
        }
    }
}
