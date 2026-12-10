using System.Runtime.Serialization;

namespace RevMate.Mcp.Contracts
{
    /// <summary>
    /// Файл обнаружения моста: %LOCALAPPDATA%\RevMate\Mcp\bridges\bridge-&lt;pid&gt;.json.
    /// Содержит токен текущей сессии, поэтому каталог доступен только текущему пользователю.
    /// </summary>
    [DataContract]
    public sealed class BridgeDiscoveryFile
    {
        [DataMember]
        public int Protocol { get; set; }

        [DataMember]
        public int Pid { get; set; }

        [DataMember]
        public string PipeName { get; set; }

        [DataMember]
        public string Token { get; set; }

        [DataMember]
        public string PluginVersion { get; set; }

        [DataMember]
        public string RevitVersion { get; set; }

        [DataMember]
        public string UserName { get; set; }

        [DataMember]
        public string DocumentTitle { get; set; }

        [DataMember]
        public string DocumentPath { get; set; }

        [DataMember]
        public bool WriteEnabled { get; set; }

        /// <summary>
        /// Время запуска моста в Unix-миллисекундах (UTC). Целое число вместо DateTime,
        /// чтобы формат не зависел от сериализатора.
        /// </summary>
        [DataMember]
        public long StartedUtcMs { get; set; }
    }
}
