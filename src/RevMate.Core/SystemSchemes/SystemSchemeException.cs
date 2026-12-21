using System;

namespace RevMate.Core.SystemSchemes
{
    /// <summary>
    /// Ошибка бизнес-логики модуля «Схемы систем» с сообщением для пользователя.
    /// </summary>
    public sealed class SystemSchemeException : Exception
    {
        public SystemSchemeException(string message)
            : base(message)
        {
        }

        public SystemSchemeException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
