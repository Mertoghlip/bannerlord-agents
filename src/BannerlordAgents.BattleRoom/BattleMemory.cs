using System.Text;
using BannerlordAgents.WarRoom;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>
    /// The agent's own folder for one campaign (contract battle-after): its orders, its notes, its summary of them, and which battles still wait for their session.
    /// Before each battle the folder is kept as it stands, so that an earlier save takes it back to where it stood then.
    /// </summary>
    internal sealed class BattleMemory
    {
        private readonly string _folder;

        internal BattleMemory(string folder) { _folder = folder; }

        internal string Folder => _folder;
        private string StatePath => Path.Combine(_folder, "state.json");
        private string OrdersDir => Path.Combine(_folder, "orders");
        private string NotesDir => Path.Combine(_folder, "notes");
        private string SummaryPath => Path.Combine(_folder, "summary.md");
        /// <summary>A step in this folder that Windows refuses (a virus scanner that looks at a file just written) is tried up to ten times 20 ms apart, and then a few times more over about a second.</summary>
        private static readonly int[] Again = Enumerable.Repeat(20, 9).Concat(new[] { 60, 120, 250, 500 }).ToArray();

        private string WasDir(string battle) => Path.Combine(_folder, "was", battle);

        /// <summary>What a new conversation begins with: every own order whole, and the summary. Never the notes. "" when there is nothing.</summary>
        internal string Opening()
        {
            var sb = new StringBuilder();
            string[] orders = Directory.Exists(OrdersDir) ? Directory.GetFiles(OrdersDir, "*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray() : Array.Empty<string>();
            foreach (string path in orders)
            {
                string text = Js.ReadText(path)?.Trim();
                if (string.IsNullOrEmpty(text)) continue;
                if (sb.Length == 0) sb.Append("YOUR OWN WRITTEN ORDERS\n");
                sb.Append(Path.GetFileNameWithoutExtension(path)).Append(":\n").Append(text).Append('\n');
            }
            string summary = Js.ReadText(SummaryPath)?.Trim();
            if (!string.IsNullOrEmpty(summary))
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append("YOUR SUMMARY OF YOUR NOTES FROM EARLIER BATTLES\n").Append(summary).Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>Battles without a session yet, oldest first.</summary>
        internal IReadOnlyList<string> Waiting => Js.Lines(State()["waiting"]);

        /// <summary>
        /// These battles don't stand in the save now played: the folder goes back to where it stood before the earliest of them, and all battles after that one are gone too. Names it
        /// doesn't know are passed over.
        /// </summary>
        internal void Undone(IEnumerable<string> battles)
        {
            var names = new HashSet<string>((battles ?? Enumerable.Empty<string>()).Where(b => b != null), StringComparer.OrdinalIgnoreCase);
            JObject state = State();
            List<JObject> all = Js.Rows(state["battles"]).ToList();
            int first = all.FindIndex(b => names.Contains(Js.Str(b["battle"]) ?? ""));
            if (first >= 0) Restore(state, all.Skip(first).ToList());
        }

        /// <summary>
        /// A battle opens at this hour of the campaign, in this load of a save. The folder is kept as it stands now, and only then the battle is written into the state; a second call for
        /// the same battle keeps the first copy.
        /// </summary>
        internal void BattleBegins(string battle, double hours, string load)
        {
            JObject state = State();
            if (Find(state, battle) != null) return;
            // a copy that lies there without the battle in the state was broken off or belongs to nothing: it is made anew
            Keep(battle);
            Into((JArray)state["battles"], new JObject { ["battle"] = battle, ["hours"] = double.IsFinite(hours) ? (JToken)hours : null, ["load"] = load, ["session"] = false }, b => Js.Str(b["battle"]));
            Save(state);
        }

        /// <summary>The battle is over and now waits for its session.</summary>
        internal void BattleOver(string battle)
        {
            JObject state = State();
            JObject b = Find(state, battle);
            if (b == null) Into((JArray)state["battles"], b = new JObject { ["battle"] = battle, ["hours"] = null, ["load"] = null, ["session"] = false }, x => Js.Str(x["battle"]));
            if (Js.Yes(b["session"]) || Js.Lines(state["waiting"]).Contains(battle)) return;
            Into((JArray)state["waiting"], battle, Js.Str);
            Save(state);
        }

        /// <summary>Put in by the battles' names, which are the times of their openings: the oldest stays first, whichever is told first.</summary>
        private static void Into(JArray list, JToken item, Func<JToken, string> name)
        {
            int at = list.Count;
            while (at > 0 && string.CompareOrdinal(name(list[at - 1]), name(item)) > 0) at--;
            list.Insert(at, item);
        }

        /// <summary>
        /// Written orders the agent made in a battle that is over are kept, by the same rules as a session's. During a battle nothing is written into the folder; the module holds what
        /// was written then.
        /// </summary>
        internal List<string> KeepOrders(IEnumerable<JObject> orders, Func<string, string> check) => orders.Select(o => One(o, check)).ToList();

        /// <summary>
        /// What the session's answer holds is written down, for those of the battles that wait. Gives one line for each order kept, changed, refused (with its faults) or thrown away.
        /// An empty answer counts: the battles no longer wait. No answer (null) changes nothing.
        /// </summary>
        internal List<string> SessionDone(IEnumerable<string> battles, JObject answer, Func<string, string> check)
        {
            var lines = new List<string>();
            JObject state = State();
            List<string> waiting = Js.Lines(state["waiting"]), of = (battles ?? Enumerable.Empty<string>()).Where(waiting.Contains).Distinct().ToList();
            if (answer == null || of.Count == 0) return lines;
            if (Written(answer["notes"]) is string notes) foreach (string battle in of) Put(Path.Combine(NotesDir, battle + ".md"), notes);
            if (Written(answer["summary"]) is string summary) Put(SummaryPath, summary);
            JToken orders = answer["orders"];
            if (orders is JObject single) orders = new JArray(single);
            if (orders is JArray list) foreach (JToken o in list) lines.Add(o is JObject one ? One(one, check) : "an entry of orders: refused: it is no order with a name and a definition");
            else if (orders != null && orders.Type != JTokenType.Null) lines.Add("orders: refused: this is no list of orders");
            foreach (string battle in of)
            {
                foreach (JToken w in ((JArray)state["waiting"]).Where(w => Js.Str(w) == battle).ToList()) w.Remove();
                if (Find(state, battle) is JObject b) b["session"] = true;
            }
            Save(state);
            return lines;
        }

        /// <summary>A text that says something, or null for anything else.</summary>
        private static string Written(JToken t) => t != null && t.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)t) ? (string)t : null;

        private string One(JObject o, Func<string, string> check)
        {
            string name = Written(o["name"])?.Trim();
            string fault = NameFault(name);
            if (fault != null) return "order " + (string.IsNullOrEmpty(name) ? "without a name" : "\"" + (name.Length > 60 ? name.Substring(0, 60) + "..." : name) + "\"") + ": refused: " + fault;
            string path = Path.Combine(OrdersDir, name + ".json");
            // the same name in other capitals is the same order
            string old = Directory.Exists(OrdersDir) ? Directory.GetFiles(OrdersDir, "*.json").FirstOrDefault(p => string.Equals(Path.GetFileNameWithoutExtension(p), name, StringComparison.OrdinalIgnoreCase)) : null;
            if (Js.Yes(o["drop"]))
            {
                if (old == null) return "order " + name + ": there is none of this name to throw away";
                Disk.Try(() => File.Delete(old), Again);
                return "order " + name + ": thrown away";
            }
            if (o["definition"] is not JObject d || d.Count == 0) return "order " + name + ": refused: it has no definition";
            string text = d.ToString(Formatting.Indented);
            try { fault = check?.Invoke(text); }
            catch (Exception e) { fault = "it could not be checked (" + e.Message + ")"; }
            if (!string.IsNullOrWhiteSpace(fault)) return "order " + name + ": refused: " + fault.Trim();
            Put(path, text);
            if (old != null && old != path && Directory.GetFiles(OrdersDir, "*.json").Contains(old)) Disk.Try(() => File.Move(old, path, true), Again);
            return "order " + name + (old != null ? ": changed" : ": kept");
        }

        private static string NameFault(string name)
        {
            if (string.IsNullOrEmpty(name)) return "it has no name";
            if (name.Length > 40) return "its name is longer than 40 characters";
            if (name.Any(c => !(char.IsLetterOrDigit(c) || c == ' ' || c == '-'))) return "a name may hold letters, digits, spaces and hyphens only";
            string n = name.ToUpperInvariant();
            if (n is "CON" or "PRN" or "AUX" or "NUL" || (n.Length == 4 && (n.StartsWith("COM", StringComparison.Ordinal) || n.StartsWith("LPT", StringComparison.Ordinal)) && char.IsDigit(n[3]))) return "Windows allows no file of this name";
            return null;
        }

        // ---------- the state, and the folder as it stood ----------

        private JObject State()
        {
            JObject s = null;
            if (File.Exists(StatePath))
            {
                s = Js.ReadFile(StatePath, out string fault);
                if (s == null) Disk.Say?.Invoke("The memory's state.json can't be read (" + fault + "); it starts anew, the orders and notes stay.");
            }
            s ??= new JObject();
            if (s["waiting"] is not JArray) s["waiting"] = new JArray();
            if (s["battles"] is not JArray) s["battles"] = new JArray();
            return s;
        }

        private void Save(JObject state) => Put(StatePath, state.ToString(Formatting.Indented));

        private static void Put(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            Disk.Replace(path, text, Again);
        }

        private static JObject Find(JObject state, string battle) => Js.Rows(state["battles"]).FirstOrDefault(b => Js.Str(b["battle"]) == battle);

        /// <summary>The folder as it stands, kept under was\(battle): written under another name first, so that a copy broken off is never taken for a whole one.</summary>
        private void Keep(string battle)
        {
            string to = WasDir(battle), part = to + ".part";
            if (Directory.Exists(part)) Disk.Try(() => Directory.Delete(part, true), Again);
            Directory.CreateDirectory(part);
            foreach (string file in Own(_folder))
            {
                string at = Path.Combine(part, Path.GetRelativePath(_folder, file));
                Directory.CreateDirectory(Path.GetDirectoryName(at));
                Disk.Try(() => File.Copy(file, at, true), Again);
            }
            if (Directory.Exists(to)) Disk.Try(() => Directory.Delete(to, true), Again);
            Disk.Try(() => Directory.Move(part, to), Again);
        }

        /// <summary>The folder as it stood before the first of these battles; without a copy of then only the battles themselves are struck out.</summary>
        private void Restore(JObject state, List<JObject> undone)
        {
            List<string> gone = undone.Select(b => Js.Str(b["battle"])).Where(b => b != null).ToList();
            string from = WasDir(gone[0]);
            if (Directory.Exists(from))
            {
                // the state goes last: broken off half way, the old state still names the undone battles, and it is all done again
                List<string> then = Own(from).Select(f => Path.GetRelativePath(from, f)).OrderBy(f => f == "state.json").ToList();
                foreach (string file in Own(_folder).Where(f => !then.Contains(Path.GetRelativePath(_folder, f), StringComparer.OrdinalIgnoreCase)).OrderBy(f => f == StatePath).ToList()) Disk.Try(() => File.Delete(file), Again);
                foreach (string rel in then)
                {
                    string at = Path.Combine(_folder, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(at));
                    Disk.Try(() => File.Copy(Path.Combine(from, rel), at, true), Again);
                }
            }
            else
            {
                foreach (JToken w in ((JArray)state["waiting"]).Where(w => gone.Contains(Js.Str(w))).ToList()) w.Remove();
                foreach (JObject b in undone) b.Remove();
                Save(state);
            }
            foreach (string b in gone) if (Directory.Exists(WasDir(b))) Disk.Keep("An undone battle's copy of the memory", () => Disk.Try(() => Directory.Delete(WasDir(b), true), Again));
        }

        /// <summary>The files that make up the memory: orders, notes, the summary and the state, but not the copies of earlier days.</summary>
        private static IEnumerable<string> Own(string folder)
        {
            var files = new List<string>();
            foreach (string sub in new[] { "orders", "notes" })
                if (Directory.Exists(Path.Combine(folder, sub))) files.AddRange(Directory.GetFiles(Path.Combine(folder, sub), "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".part", StringComparison.Ordinal)));
            foreach (string one in new[] { "summary.md", "state.json" }) if (File.Exists(Path.Combine(folder, one))) files.Add(Path.Combine(folder, one));
            return files;
        }
    }
}
