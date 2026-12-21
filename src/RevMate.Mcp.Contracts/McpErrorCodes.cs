namespace RevMate.Mcp.Contracts
{
    /// <summary>
    /// Стабильные коды ошибок. Меняются только вместе с версией протокола.
    /// </summary>
    public static class McpErrorCodes
    {
        public const string NoDocument = "NO_DOCUMENT";
        public const string ReadOnlyDocument = "READ_ONLY_DOCUMENT";
        public const string WriteDisabled = "WRITE_DISABLED";
        public const string PreviewExpired = "PREVIEW_EXPIRED";
        public const string WorksharingBusy = "WORKSHARING_BUSY";
        public const string Timeout = "TIMEOUT";
        public const string ElementNotFound = "ELEMENT_NOT_FOUND";
        public const string InvalidArgument = "INVALID_ARGUMENT";
        public const string InvalidView = "INVALID_VIEW";
        public const string ElementNotVisible = "ELEMENT_NOT_VISIBLE";
        public const string ParameterNotFound = "PARAMETER_NOT_FOUND";
        public const string ParameterReadOnly = "PARAMETER_READ_ONLY";
        public const string InvalidParameterValue = "INVALID_PARAMETER_VALUE";
        public const string Internal = "INTERNAL_ERROR";
        public const string ProtocolMismatch = "PROTOCOL_MISMATCH";
        public const string BridgeUnavailable = "BRIDGE_UNAVAILABLE";
        public const string BridgeNotFound = "BRIDGE_NOT_FOUND";
        public const string Unauthorized = "UNAUTHORIZED";
        public const string Cancelled = "CANCELLED";
    }
}
