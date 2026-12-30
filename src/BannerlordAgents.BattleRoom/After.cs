using System.Text;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>
    /// The message of the session after a battle: how it ended, the agent's orders and what became of them, both sides' losses as it went, and who struck down whose men. It states what
    /// happened and gives no judgement.
    /// </summary>
    internal static class After
    {
        /// <summary>battles: all that had no session, oldest first. here: the one whose conversation this is. known: that conversation has been carried on, so its wakes stand in it.</summary>
        internal static string Compose(List<Battle> battles, Battle here, string memory, bool known)
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(memory)) sb.Append(memory.Trim()).Append("\n\n");
            sb.Append(battles.Count == 1 ? "THE BATTLE IS OVER. This is the session after it: look back at it.\n" : "THIS IS THE SESSION FOR " + battles.Count + " BATTLES THAT ARE OVER: look back at them.\n");
            foreach (Battle b in battles) One(sb, b, battles.Count > 1, !(known && b == here));
            List<string> reports = Reports.Of(battles);
            sb.Append("\nAsked: what you want to know in later battles. Each battle has a conversation of its own, and a new one begins with your written orders and your summary, and nothing else of this. Answer with one JSON object and nothing before or after it (nobody reads words outside it):\n")
              .Append("{").Append(Reports.Example(reports)).Append("\"notes\": \"what you write down about ").Append(battles.Count == 1 ? "this battle" : "these battles").Append("\", \"summary\": \"the new summary of all your notes; it replaces the old one\"}\n")
              .Append("The notes are kept but not shown to you again; the summary is. Left out, the old summary stays. Keep the summary under 6,000 characters.\n")
              .Append(reports.Count == 0 ? "" : Reports.Ask(reports) + "\n")
              .Append("The written orders in your folder are shown whole at the beginning of each battle, those you wrote in this battle included. To add, change or throw away one, put \"orders\" into the same object: [{\"name\": \"...\", \"definition\": {a written order}}, {\"name\": \"...\", \"drop\": true}].\n");
            return sb.ToString();
        }

        private static void One(StringBuilder sb, Battle b, bool several, bool whole)
        {
            JObject over = Js.ReadFile(b.OverPath, out _) ?? new JObject();
            if (several) sb.Append("\n=== BATTLE ").Append(b.Name).Append(" ===\n");
            if (whole) Page.About(sb, b, null, true);
            double t = Js.Num(over["t"]);
            string result = b.Ended(over);
            sb.Append("\nHOW IT ENDED\n").Append(result ?? "not known").Append(double.IsNaN(t) ? "" : ", " + Js.N(t) + " s into the battle").Append(".\n");
            if (Js.Str(over["retreat"]) is string ran && ran.Trim().Length > 0) sb.Append(ran.Trim()).Append('\n');
            if (Js.Str(over["saved"]) is string left && left.Trim().Length > 0) sb.Append(left.Trim()).Append('\n');

            // the orders and what became of them: what each answer said, and what the next wake reported of it
            sb.Append("\nYOUR ORDERS AND WHAT BECAME OF THEM\n");
            List<int> wakes = b.Wakes.Keys.ToList();
            bool any = false;
            for (int i = 0; i < wakes.Count; i++)
            {
                JObject w = b.Wakes[wakes[i]], a = Js.ReadFile(b.AnswerPath(wakes[i]), out _);
                if (Js.Str(w["kind"]) == "opening") continue;
                List<string> last = i + 1 < wakes.Count ? Js.Lines(b.Wakes[wakes[i + 1]]["last"]) : Js.Lines(over["last"]);
                string head = "Wake " + wakes[i] + (Js.Str(w["kind"]) == "field" ? ", before the fight" : ", " + Js.N(Js.Num(w["t"])) + " s") + " (" + string.Join("; ", Js.Lines(w["why"])) + ")";
                any = true;
                if ((a == null || !Js.Yes(a["ok"])) && Js.Rows(w["moment"]?["own"]).Any() == false && w["moment"] != null) { sb.Append("- ").Append(head).Append(": none of your formations was left, so nothing could be ordered.\n"); continue; }
                if (a == null || !Js.Yes(a["ok"])) { sb.Append("- ").Append(head).Append(": no answer of yours arrived (").Append(Js.Str(a?["why"]) ?? "not known why").Append(").\n"); continue; }
                sb.Append("- ").Append(head).Append(": ");
                if (last.Count > 0) sb.Append(string.Join("; ", last)).Append(".\n");
                else sb.Append(a["answer"] is JObject said && (said["orders"] ?? said["place"] ?? said["men"]) != null ? "you answered " + Short(said) + "; what became of it was not reported.\n" : "you gave no orders.\n");
            }
            if (!any) sb.Append("none\n");

            // the armies as the wakes saw them
            sb.Append("\nBOTH ARMIES AS IT WENT (men on the field in the ordinary formations, yours : theirs)\n");
            var line = new List<string>();
            foreach (int n in wakes) if (b.Wakes[n]["moment"] is JObject m) line.Add(Js.N(Js.Num(m["t"])) + " s " + Js.N(Men(m["own"])) + " : " + Js.N(Men(m["theirs"])));
            if (over["moment"] is JObject end) line.Add("at the end " + Js.N(Men(end["own"])) + " : " + Js.N(Men(end["theirs"])));
            sb.Append(line.Count == 0 ? "not known" : string.Join(", ", line)).Append('\n');

            Strikers(sb, b, Js.Str(over["recording"]));
        }

        private static double Men(JToken rows) => Js.Rows(rows).Select(r => Js.Had(r["men"])).Where(v => !double.IsNaN(v)).Sum();

        private static string Short(JObject answer)
        {
            var a = (JObject)answer.DeepClone();
            a.Remove("note"); a.Remove("wake");
            string s = Js.Text(a);
            return s.Length > 900 ? s.Substring(0, 900) + "..." : s;
        }

        // ---------- who struck down whose men, from the recording ----------

        private const string Others = "their leader, his guards and men in no formation";

        /// <summary>
        /// Both sides' losses by formation and by who struck, from the battle's recording. The leader of the other side is named together with his guards and those in no formation, so
        /// that nothing tells where he fought.
        /// </summary>
        internal static void Strikers(StringBuilder sb, Battle b, string recording)
        {
            sb.Append("\nLOSSES, AND WHO STRUCK THEM DOWN\n");
            if (string.IsNullOrWhiteSpace(recording) || !File.Exists(recording)) { sb.Append("Not known: this battle has no recording.\n"); return; }
            // names by army and slot, as the wakes had them; a slot used twice has both names
            var names = new Dictionary<string, List<string>>();
            foreach (JObject w in b.Wakes.Values)
                foreach (string side in new[] { "own", "theirs" })
                    foreach (JObject r in Js.Rows(w["moment"]?[side]))
                    {
                        string key = side + Js.Str(r["slot"]), name = Js.Str(r["name"]);
                        if (name == null) continue;
                        if (!names.TryGetValue(key, out List<string> l)) names[key] = l = new List<string>();
                        if (!l.Contains(name)) l.Add(name);
                    }
            var sides = new Dictionary<int, bool>();   // team -> mine
            string own = null;
            var down = new Dictionary<string, double>();   // victim -> fallen
            var fled = new Dictionary<string, double>();
            var by = new Dictionary<string, Dictionary<string, double>>();   // striker -> victim -> men
            bool strikers = false;
            string Who(int team, string slot)
            {
                bool mine = sides.GetValueOrDefault(team);
                if (names.TryGetValue((mine ? "own" : "theirs") + slot, out List<string> l) && slot.Length == 1 && slot[0] < '8') return string.Join(" or ", l);
                return mine ? "your general, his guard and men in no formation" : Others;
            }
            string Striker(string id)
            {
                if (id == "me") return Others;
                if (id.StartsWith("engines:", StringComparison.Ordinal)) return id.Substring(8) == own ? "your engines" : "their engines";
                if (id.Length >= 4 && id[0] == 't' && id.IndexOf('f') is int f && f > 1 && int.TryParse(id.AsSpan(1, f - 1), out int team)) return Who(team, id.Substring(f + 1));
                return "nobody known (falls and the like)";
            }
            try
            {
                using var fs = new FileStream(recording, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs);
                string text;
                while ((text = sr.ReadLine()) != null)
                {
                    bool frame = text.StartsWith("{\"k\":\"frame\"", StringComparison.Ordinal);
                    if (!frame && !text.StartsWith("{\"k\":\"header\"", StringComparison.Ordinal)) continue;
                    JObject o = Js.Parse(text);
                    if (o == null) continue;
                    if (!frame)
                    {
                        JObject me = Js.Rows(o["teams"]).FirstOrDefault(x => Js.Str(x["role"]) == "enemy");
                        own = Js.Str(me?["side"]);
                        foreach (JObject x in Js.Rows(o["teams"])) sides[(int)Js.Num(x["team"])] = Js.Str(x["side"]) == own;
                        strikers = Js.Num(o["version"]) >= 3;
                        continue;
                    }
                    foreach (JObject f in Js.Rows(o["f"]))
                    {
                        double lost = Z(f["killed"]) + Z(f["wounded"]), ran = Z(f["fled"]);
                        if (lost + ran <= 0) continue;
                        string id = Js.Str(f["id"]) ?? "";
                        int at = id.IndexOf('f');
                        string victim = Who((int)Z(f["team"]), at > 0 ? id.Substring(at + 1) : Js.Str(f["slot"]) ?? "x");
                        if (lost > 0) down[victim] = down.GetValueOrDefault(victim) + lost;
                        if (ran > 0) fled[victim] = fled.GetValueOrDefault(victim) + ran;
                        if (f["by"] is JObject s)
                            foreach (JProperty p in s.Properties())
                            {
                                string who = Striker(p.Name);
                                if (!by.TryGetValue(who, out Dictionary<string, double> v)) by[who] = v = new Dictionary<string, double>();
                                v[victim] = v.GetValueOrDefault(victim) + Z(p.Value);
                            }
                    }
                }
            }
            catch (IOException e) { sb.Append("Not known: the recording could not be read (").Append(e.Message).Append(").\n"); return; }
            if (own == null) { sb.Append("Not known: the recording names no enemy.\n"); return; }
            if (down.Count + fled.Count == 0) { sb.Append("Nobody fell.\n"); return; }
            sb.Append("Fallen, and fled from the field: ").Append(string.Join("; ", down.Keys.Union(fled.Keys).OrderByDescending(k => down.GetValueOrDefault(k)).Select(k => k + " " + Js.N(down.GetValueOrDefault(k)) + (fled.TryGetValue(k, out double r) ? " and " + Js.N(r) + " fled" : "")))).Append(".\n");
            if (!strikers || by.Count == 0) { sb.Append("Who struck them down is not known for this battle.\n"); return; }
            foreach (KeyValuePair<string, Dictionary<string, double>> s in by.OrderByDescending(s => s.Value.Values.Sum()))
                sb.Append("- struck down by ").Append(s.Key).Append(": ").Append(string.Join(", ", s.Value.OrderByDescending(v => v.Value).Select(v => v.Key + " " + Js.N(v.Value)))).Append('\n');
        }

        private static double Z(JToken t) { double v = Js.Num(t); return double.IsNaN(v) ? 0 : v; }
    }
}
