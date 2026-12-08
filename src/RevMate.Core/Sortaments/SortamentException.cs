using System;

namespace RevMate.Core.Sortaments
{
    /// <summary>
    /// Ошибка бизнес-логики сортаментов с сообщением для пользователя.
    /// </summary>
    public sealed class SortamentException : Exception
    {
        public SortamentException(string message)
            : base(message)
        {
        }

        public SortamentException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
