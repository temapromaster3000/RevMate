using System.Runtime.Serialization;

namespace RevMate.Mcp.Contracts
{
    /// <summary>
    /// Ответ моста в Revit. Результат передаётся JSON-строкой; при ошибке
    /// заполняются код и сообщение.
    /// </summary>
    [DataContract]
    public sealed class BridgeResponse
    {
        [DataMember]
        public int Protocol { get; set; }

        [DataMember]
        public string RequestId { get; set; }

        [DataMember]
        public bool Ok { get; set; }

        [DataMember]
        public string ResultJson { get; set; }

        [DataMember]
        public string ErrorCode { get; set; }

        [DataMember]
        public string ErrorMessage { get; set; }

        [DataMember]
        public long ElapsedMs { get; set; }
    }
}
