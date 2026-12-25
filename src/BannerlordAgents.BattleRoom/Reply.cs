using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>Reads the one JSON object out of what the agent wrote: the whole text first, else the last {...} in it that can be read. An object that can't be read is never searched for a smaller one inside it: that would be one order of a plan, taken for the whole plan.</summary>
    internal static class Reply
    {
        public static JObject Read(string text, out string fault)
        {
            JObject whole = Js.Parse(Unfenced(text), out fault);
            if (whole != null) return whole;
            string first = fault;
            JObject last = null;
            string s = text ?? "";
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] != '{') continue;
                int end = Close(s, i);
                if (end < 0) { fault = first; return null; }   // broken off: whatever stands behind this brace belongs to it
                JObject o = Js.Parse(s.Substring(i, end - i + 1), out string why);
                if (o == null) first = why; else last = o;
                i = end;
            }
            fault = last == null ? (s.IndexOf('{') < 0 ? "it holds no JSON object" : first) : null;
            return last;
        }

        /// <summary>The text inside one code fence, when the whole answer is one.</summary>
        private static string Unfenced(string text)
        {
            string s = (text ?? "").Trim();
            if (!s.StartsWith("```", StringComparison.Ordinal) || !s.EndsWith("```", StringComparison.Ordinal) || s.Length < 7) return s;
            int nl = s.IndexOf('\n');
            return nl < 0 ? s : s.Substring(nl + 1, s.Length - nl - 4).Trim();
        }

        /// <summary>Where the brace at this place is closed, texts in quotes left aside; -1 when it never is.</summary>
        private static int Close(string s, int from)
        {
            int depth = 0;
            bool quoted = false;
            for (int i = from; i < s.Length; i++)
            {
                char c = s[i];
                if (quoted) { if (c == '\\') i++; else if (c == '"') quoted = false; continue; }
                if (c == '"') quoted = true;
                else if (c == '{') depth++;
                else if (c == '}' && --depth == 0) return i;
            }
            return -1;
        }
    }
}
