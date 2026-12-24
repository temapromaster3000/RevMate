using System.Collections.Generic;

namespace RevMate.Core.SystemSchemes
{
    /// <summary>
    /// Допуски поиска систем, которые являются продолжением друг друга.
    /// </summary>
    public sealed class SystemNetworkSearchOptions
    {
        public SystemNetworkSearchOptions()
        {
            MaxGapMm = 100.0;
            MaxOffsetMm = 20.0;
            MaxAngleDegrees = 10.0;
            IncludeTwoPipe = false;
            MaxTwoPipeDistanceMm = 500.0;
        }

        public double MaxGapMm { get; set; }

        public double MaxOffsetMm { get; set; }

        public double MaxAngleDegrees { get; set; }

        public bool IncludeTwoPipe { get; set; }

        public double MaxTwoPipeDistanceMm { get; set; }
    }

    /// <summary>
    /// Система — участник поиска сетей.
    /// </summary>
    public sealed class SystemNetworkSystem
    {
        public SystemNetworkSystem()
        {
            ConnectedEquipmentIds = new List<long>();
        }

        public long Id { get; set; }

        public string Name { get; set; }

        public string SystemKey { get; set; }

        public string Kind { get; set; }

        public List<long> ConnectedEquipmentIds { get; set; }
    }

    /// <summary>
    /// Торцевой коннектор системы в миллиметрах и с единичным направлением наружу.
    /// </summary>
    public sealed class SystemContinuationEnd
    {
        public long SystemId { get; set; }

        public string SystemKey { get; set; }

        public string Domain { get; set; }

        public string Shape { get; set; }

        public double Size1 { get; set; }

        public double Size2 { get; set; }

        public double X { get; set; }

        public double Y { get; set; }

        public double Z { get; set; }

        public double DirectionX { get; set; }

        public double DirectionY { get; set; }

        public double DirectionZ { get; set; }
    }

    /// <summary>
    /// Найденная связь между двумя системами.
    /// </summary>
    public sealed class SystemContinuationMatch
    {
        public long FirstSystemId { get; set; }

        public long SecondSystemId { get; set; }

        public bool IsConnected { get; set; }

        public double GapMm { get; set; }

        public double OffsetMm { get; set; }
    }

    /// <summary>
    /// Предложенная сеть — группа систем, связанных продолжениями.
    /// </summary>
    public sealed class SystemNetworkSuggestion
    {
        public SystemNetworkSuggestion()
        {
            SystemIds = new List<long>();
            SystemNames = new List<string>();
        }

        public List<long> SystemIds { get; set; }

        public List<string> SystemNames { get; set; }

        public int GapLinkCount { get; set; }

        public int ConnectedLinkCount { get; set; }

        public double MaxGapMm { get; set; }

        public double MaxOffsetMm { get; set; }

        public bool IsTwoPipe { get; set; }

        public int LinkCount
        {
            get { return GapLinkCount + ConnectedLinkCount; }
        }
    }
}
