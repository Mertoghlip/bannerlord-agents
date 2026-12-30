namespace BannerlordAgents
{
    /// <summary>The part of BattleReports that the battle room needs as well (contract battle-report, sections 2 and 6): also compiled into it, so that both cut a text alike.</summary>
    internal static partial class BattleReports
    {
        /// <summary>battle-report.words-most: how long each of the commander's two answers may be, in characters.</summary>
        internal const int WordsMost = 600;

        /// <summary>One line of it, and no longer than that: cut at the end of a word and marked (battle-report.words-cut). Null for nothing.</summary>
        internal static string Cut(string text)
        {
            text = text?.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Trim();
            if (string.IsNullOrEmpty(text)) return null;
            if (text.Length <= WordsMost) return text;
            int end = text.LastIndexOf(' ', WordsMost);
            if (end <= 0) end = char.IsHighSurrogate(text[WordsMost - 1]) ? WordsMost - 1 : WordsMost;   // one word without an end
            return text.Substring(0, end).TrimEnd() + " (cut here)";
        }
    }
}
