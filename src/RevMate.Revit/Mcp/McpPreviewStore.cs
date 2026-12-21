using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using RevMate.Mcp.Contracts;
using RevMate.Revit.Services;

namespace RevMate.Revit.Mcp
{
    /// <summary>
    /// Одноразовые preview-планы: живут в памяти процесса Revit, имеют TTL и
    /// привязаны к конкретному объекту документа.
    /// </summary>
    internal sealed class McpPreviewStore
    {
        private const int TtlMinutes = 10;
        private const int MaxEntries = 32;

        private readonly Dictionary<string, Entry> _entries =
            new Dictionary<string, Entry>(StringComparer.Ordinal);

        public string Add(Document document, string operation, object plan, out long expiresUtcMs)
        {
            Prune();

            while (_entries.Count >= MaxEntries)
            {
                string oldestKey = null;
                DateTime oldest = DateTime.MaxValue;
                foreach (KeyValuePair<string, Entry> pair in _entries)
                {
                    if (pair.Value.ExpiresUtc < oldest)
                    {
                        oldest = pair.Value.ExpiresUtc;
                        oldestKey = pair.Key;
                    }
                }

                if (oldestKey == null)
                {
                    break;
                }

                _entries.Remove(oldestKey);
            }

            string id = Guid.NewGuid().ToString("N");
            DateTime expires = DateTime.UtcNow.AddMinutes(TtlMinutes);
            _entries[id] = new Entry
            {
                Document = document,
                Operation = operation,
                Plan = plan,
                ExpiresUtc = expires
            };

            expiresUtcMs = new DateTimeOffset(expires).ToUnixTimeMilliseconds();
            return id;
        }

        public object Take(string previewId, Document document, string expectedOperation)
        {
            if (string.IsNullOrWhiteSpace(previewId))
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "Не указан previewId.");
            }

            Entry entry;
            if (!_entries.TryGetValue(previewId, out entry))
            {
                throw new RevitServiceException(
                    McpErrorCodes.PreviewExpired,
                    "previewId не найден или уже использован. Вызовите preview_* заново.");
            }

            _entries.Remove(previewId);

            if (DateTime.UtcNow > entry.ExpiresUtc)
            {
                throw new RevitServiceException(
                    McpErrorCodes.PreviewExpired,
                    "Срок preview истёк. Вызовите preview_* заново.");
            }

            if (!entry.Document.Equals(document))
            {
                throw new RevitServiceException(
                    McpErrorCodes.PreviewExpired,
                    "Активный документ изменился после preview. Вызовите preview_* заново.");
            }

            if (!string.Equals(entry.Operation, expectedOperation, StringComparison.Ordinal))
            {
                throw new RevitServiceException(
                    McpErrorCodes.PreviewExpired,
                    "previewId относится к другой операции. Вызовите нужный preview_* заново.");
            }

            return entry.Plan;
        }

        public void Clear()
        {
            _entries.Clear();
        }

        private void Prune()
        {
            DateTime now = DateTime.UtcNow;
            List<string> expired = null;

            foreach (KeyValuePair<string, Entry> pair in _entries)
            {
                if (pair.Value.ExpiresUtc < now)
                {
                    if (expired == null)
                    {
                        expired = new List<string>();
                    }

                    expired.Add(pair.Key);
                }
            }

            if (expired == null)
            {
                return;
            }

            foreach (string key in expired)
            {
                _entries.Remove(key);
            }
        }

        private sealed class Entry
        {
            public Document Document { get; set; }
            public string Operation { get; set; }
            public object Plan { get; set; }
            public DateTime ExpiresUtc { get; set; }
        }
    }
}
