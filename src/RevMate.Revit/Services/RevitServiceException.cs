using System;

namespace RevMate.Revit.Services
{
    /// <summary>
    /// Ошибка сервиса с кодом из McpErrorCodes. Сервисы не знают про MCP-транспорт,
    /// но код ошибки стабилен для всех вызывающих.
    /// </summary>
    public sealed class RevitServiceException : Exception
    {
        public RevitServiceException(string code, string message)
            : base(message)
        {
            Code = code;
        }

        public string Code { get; }
    }
}
