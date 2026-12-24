using System.Collections.Generic;
using System.Globalization;
using RevMate.Core.SystemSchemes;

namespace RevMate.Revit.Modules.SystemSchemes.ViewModels
{
    /// <summary>
    /// Строка списка найденных сетей в диалоге поиска.
    /// </summary>
    public sealed class NetworkSuggestionItem
    {
        public NetworkSuggestionItem(SystemNetworkSuggestion suggestion, int index)
        {
            Suggestion = suggestion;
            int count = suggestion.SystemIds != null ? suggestion.SystemIds.Count : 0;
            Title = (suggestion.IsTwoPipe ? "Двухтрубная сеть " : "Сеть ") +
                    index.ToString(CultureInfo.InvariantCulture) + " — " +
                    count.ToString(CultureInfo.InvariantCulture) + " " + FormatSystemCount(count);
            NamesText = suggestion.SystemNames != null
                ? string.Join(", ", suggestion.SystemNames)
                : string.Empty;
            DetailsText = BuildDetails(suggestion);
        }

        public SystemNetworkSuggestion Suggestion { get; private set; }

        public string Title { get; private set; }

        public string NamesText { get; private set; }

        public string DetailsText { get; private set; }

        private static string BuildDetails(SystemNetworkSuggestion suggestion)
        {
            List<string> parts = new List<string>();
            if (suggestion.GapLinkCount > 0)
            {
                string gapPart = "зазор: " +
                                 suggestion.GapLinkCount.ToString(CultureInfo.InvariantCulture);
                if (suggestion.MaxGapMm > 0.05)
                {
                    gapPart += ", макс. " +
                               suggestion.MaxGapMm.ToString("0.#", CultureInfo.CurrentCulture) +
                               " мм";
                }

                parts.Add(gapPart);
            }

            if (suggestion.ConnectedLinkCount > 0)
            {
                parts.Add("соединено: " +
                          suggestion.ConnectedLinkCount.ToString(CultureInfo.InvariantCulture));
            }

            string details = string.Empty;
            if (suggestion.LinkCount > 0 || parts.Count > 0)
            {
                details = "Связей: " + suggestion.LinkCount.ToString(CultureInfo.InvariantCulture);
                if (parts.Count > 0)
                {
                    details += " (" + string.Join("; ", parts) + ")";
                }
            }

            if (suggestion.IsTwoPipe)
            {
                details = details.Length > 0
                    ? "Двухтрубная; " + details
                    : "Две линии (подача и обратка)";
            }

            return details;
        }

        private static string FormatSystemCount(int count)
        {
            int mod10 = count % 10;
            int mod100 = count % 100;
            if (mod10 == 1 && mod100 != 11)
            {
                return "система";
            }

            if (mod10 >= 2 && mod10 <= 4 && (mod100 < 12 || mod100 > 14))
            {
                return "системы";
            }

            return "систем";
        }
    }
}
