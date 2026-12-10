using System.Runtime.Serialization;

namespace RevMate.Mcp.Contracts
{
    /// <summary>
    /// Запрос сервера к мосту в Revit по именованному каналу.
    /// </summary>
    [DataContract]
    public sealed class BridgeRequest
    {
        [DataMember]
        public int Protocol { get; set; }

        [DataMember]
        public string Token { get; set; }

        [DataMember]
        public string RequestId { get; set; }

        [DataMember]
        public string Tool { get; set; }

        /// <summary>
        /// Аргументы инструмента как JSON-строка. Строка, а не вложенный объект,
        /// чтобы обе стороны могли использовать свой сериализатор.
        /// </summary>
        [DataMember]
        public string ArgsJson { get; set; }

        [DataMember]
        public int TimeoutMs { get; set; }
    }
}
