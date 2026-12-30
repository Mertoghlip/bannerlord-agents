using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>
    /// A battle that a realm's commander led against me, as the realm's agent on the campaign map is told of it (ontology/contracts/battle-report.md). A number of -1 is not known. It says
    /// nothing that the realm's lords couldn't know from having fought there, and never where I was on the field.
    /// </summary>
    internal sealed class BattleReport
    {
        /// <summary>Battle: the name of its folder. Load, Wall: as it opened.</summary>
        public string Battle, Campaign, Realm, Load, Wall;
        /// <summary>The campaign's hour as it opened, and that hour in words.</summary>
        public double Hours;
        public string Date;
        /// <summary>When its field was left, by the clock on the wall (ISO, UTC).</summary>
        public string EndedUtc;
        /// <summary>Where: "at Osgiliath [town_V2]", in the open "at the spot 4 west of Osgiliath [p412_388]". Kind: a word of BattleKinds. Leader: the lord who led, or the castle or town.</summary>
        public string Where, Kind, Side, Leader;
        /// <summary>Both sides as it opened.</summary>
        public int OwnMen = -1, TheirMen = -1;
        /// <summary>At its end: killed or knocked down; panicked and off the field; still to come; theirs killed or knocked down.</summary>
        public int Fallen = -1, RanOff = -1, NeverCame = -1, TheirFallen = -1;
        /// <summary>What it cost the commander's own realm on the map: men, and the names of its lords who are prisoners now.</summary>
        public int Lost = -1;
        public List<string> Taken = new List<string>();
        /// <summary>After a retreat in the open: until when orders rest (contract retreat-rest).</summary>
        public string Rests;
        public string Ended;
        /// <summary>I left the field before it was decided.</summary>
        public bool LeftByPlayer;
        /// <summary>At least one answer that asked for the plan or for orders came and could be read.</summary>
        public bool Answered;
        /// <summary>From when on (s) the game's own AI led to the end; null when the commander led at the end, and when it never answered.</summary>
        public double? AiFrom;
        /// <summary>What became of the word of its realm's agent.</summary>
        public string Word;
        /// <summary>The commander's own words.</summary>
        public string Why, Next;
    }

    /// <summary>How a battle ended, and what the realm's agent reads of it. No game types, nothing here throws.</summary>
    internal static partial class BattleReports
    {
        internal const string Lost = "lost", BrokenOff = "broken off", Won = "won", Undecided = "without a winner";
        /// <summary>battle-report.words-wait: how long the commander's words on a battle that wasn't won may lie before they wake the realm's agent, in hours of the map. The lane Wait's (WakeRules.WaitHours).</summary>
        internal const double WordsWait = 6;
        /// <summary>battle-report.page-most.</summary>
        internal const int PageMost = 10;
        private const int NamesMost = 20;

        /// <summary>
        /// The game's result on the map, seen from the commander's side (battle-report.ending). retreatMade: my victory was declared while its whole army was on a retreat by its orders, and
        /// it was carried out on the map.
        /// </summary>
        internal static string Ending(bool hasWinner, bool won, bool retreatMade) => won ? Won : retreatMade ? BrokenOff : hasWinner ? Lost : Undecided;

        internal static bool HasWords(BattleReport r) => r != null && (!string.IsNullOrWhiteSpace(r.Why) || !string.IsNullOrWhiteSpace(r.Next));

        /// <summary>The whole report, on one line.</summary>
        internal static string Text(BattleReport r)
        {
            if (r == null) return null;
            var s = new List<string>
            {
                "The battle " + At(r) + (string.IsNullOrEmpty(r.Kind) ? "" : " (" + r.Kind + ")") + ", which the human player fought in person: "
                    + (r.Ended == Won ? "you won" : r.Ended == BrokenOff ? "your commander broke it off and retreated" : r.Ended == Lost ? "you lost" : "it ended without a winner") + "."
            };
            if (!string.IsNullOrEmpty(r.Side))
                s.Add("You were the " + r.Side + (string.IsNullOrEmpty(r.Leader) ? "" : ", under " + r.Leader) + (r.OwnMen < 0 || r.TheirMen < 0 ? "" : ", with " + N(r.OwnMen) + " men against " + N(r.TheirMen)) + ".");
            string yours = Parts(r.Fallen < 0 ? null : N(r.Fallen) + " fell", r.RanOff < 0 ? null : N(r.RanOff) + " ran off in panic", r.NeverCame < 0 ? null : N(r.NeverCame) + " never came in");
            if (yours != null) s.Add("Yours: " + yours + ".");
            if (r.TheirFallen >= 0) s.Add("Theirs: " + N(r.TheirFallen) + " fell.");
            if (r.Lost >= 0) s.Add("It cost your realm " + N(r.Lost) + (r.Lost == 1 ? " man" : " men") + Prisoners(r.Taken) + ".");
            if (!string.IsNullOrWhiteSpace(r.Rests)) s.Add(r.Rests.Trim());
            if (r.LeftByPlayer) s.Add("He left the field before it was decided.");
            if (!r.Answered) s.Add("Your commander never answered in it: the game's own AI led your army.");
            else if (r.AiFrom is double from) s.Add("From " + N((int)Math.Round(from)) + " s into the battle on the game's own AI led your army.");
            if (!string.IsNullOrWhiteSpace(r.Word)) s.Add(r.Word.Trim());
            bool why = !string.IsNullOrWhiteSpace(r.Why), next = !string.IsNullOrWhiteSpace(r.Next);
            if (why) s.Add("Your commander says why: \"" + r.Why.Trim() + "\"" + (next ? " And what it would take next time: \"" + r.Next.Trim() + "\"" : ""));
            else if (next) s.Add("Your commander says what it would take next time: \"" + r.Next.Trim() + "\"");
            else if (r.Answered) s.Add("Your commander's own words on it come with a later message, if it writes any.");
            return string.Join(" ", s);
        }

        /// <summary>The commander's words alone, for a battle that was told before; null without words.</summary>
        internal static string Later(BattleReport r)
            => !HasWords(r) ? null : "Your commander on the battle " + At(r) + (string.IsNullOrEmpty(r.Ended) ? "" : " (" + r.Ended + ")") + "."
                + (string.IsNullOrWhiteSpace(r.Why) ? "" : " Why it went so: \"" + r.Why.Trim() + "\"") + (string.IsNullOrWhiteSpace(r.Next) ? "" : " What it would take next time: \"" + r.Next.Trim() + "\"");

        /// <summary>
        /// For the agent of another realm whose lords retreated in that army: no report, only until when its orders rest for them (battle-report.others-rest). Null when nothing rests.
        /// </summary>
        internal static string OthersRest(BattleReport r, string rests)
            => r == null || string.IsNullOrWhiteSpace(rests) ? null : "Lords of yours retreated with " + (string.IsNullOrEmpty(r.Leader) ? "an" : r.Leader + "'s") + " army from the human player " + At(r) + ". " + rests.Trim();

        private static readonly Regex Brackets = new Regex(@"\[([^\]\s]+)\]", RegexOptions.Compiled);
        /// <summary>The ids a text names in brackets.</summary>
        internal static IEnumerable<string> Ids(string text) => Brackets.Matches(text ?? "").Cast<Match>().Select(m => m.Groups[1].Value);
        /// <summary>The castle, town or village the battle was at; null in the open.</summary>
        internal static string PlaceOf(BattleReport r) => Ids(r?.Where).LastOrDefault(id => !Tools.Spots.Is(id));

        private static string At(BattleReport r) => string.Join(", ", new[] { r.Where, r.Date }.Where(x => !string.IsNullOrEmpty(x)));
        private static string N(int n) => BannerlordAgents.Text.N(n);
        private static string Parts(params string[] parts) { string s = string.Join(", ", parts.Where(p => p != null)); return s.Length == 0 ? null : s; }

        private static string Prisoners(List<string> taken)
        {
            if (taken == null || taken.Count == 0) return "";
            string names = taken.Count > NamesMost ? string.Join(", ", taken.Take(NamesMost)) + " and " + (taken.Count - NamesMost) + " more" : BannerlordAgents.Text.List(taken);
            return " and " + (taken.Count == 1 ? "1 lord, who is a prisoner now: " : taken.Count + " lords, who are prisoners now: ") + names;
        }
    }

    /// <summary>Whether what is told wakes the agent: not at all, at once, or within the hours that news may wait which isn't urgent.</summary>
    internal enum BattleWaking { No, Soon, Late }

    /// <summary>What one message brings of one battle. Part: "battle", "words", "both", or "rests" for the agent of another realm.</summary>
    internal sealed class BattleTelling { public string Battle, Part, Text, Realm; public BattleWaking Wakes; }

    /// <summary>
    /// The book of all reports of a campaign (contract battle-report, section 4): each battle, the commander's words on it and the moment each was told, a line each in one file that is only
    /// ever added to. Two moments are kept apart, for a save can lie between them: the battle stands when the history of the game now running holds its opening, and what was told of it counts
    /// as told only when that history holds the message. So a load undoes a battle that isn't in its save, and tells again what its agent heard only after it.
    ///
    /// Helper's thread. No game types, nothing here throws. A file that can't be read or written for a moment is tried again at the next call.
    /// </summary>
    internal sealed class BattleReportBook
    {
        /// <summary>A battle that stands, and what of it was told, or given out to be told.</summary>
        private sealed class Row { public BattleReport Report; public bool Battle, Words; }
        /// <summary>The line for the agent of another realm.</summary>
        private sealed class Rest { public string Battle, Realm, Text; public double Hours; public bool Told; }

        private const string PartBattle = "battle", PartWords = "words", PartBoth = "both", PartRests = "rests";
        /// <summary>How many battles without words are looked after.</summary>
        private const int MissingMost = 10;

        private readonly string _file, _campaign;
        private readonly History _history;
        private readonly List<Row> _rows = new List<Row>();
        private readonly List<Rest> _rests = new List<Rest>();
        private readonly List<string> _unwritten = new List<string>();
        private bool _read, _saidRead, _saidWrite;

        /// <summary>Reads the file. file null: nothing is kept. history: the history of the game now running.</summary>
        internal BattleReportBook(string file, string campaign, History history)
        {
            _file = file;
            _campaign = campaign;
            _history = history;
            Again();
        }

        /// <summary>The battles that stand in this history, oldest first, each with its words when they are known.</summary>
        internal IReadOnlyList<BattleReport> Held => _rows.Select(x => x.Report).ToList();

        /// <summary>It has ended on the map. A battle of that name that is there already changes nothing.</summary>
        internal void Over(BattleReport r)
        {
            Again();
            if (string.IsNullOrEmpty(r?.Battle) || !Mine(r.Campaign) || Find(r.Battle) != null) return;
            Put(new Row { Report = r });
            Add(PartBattle, r.Battle, From(r));
        }

        /// <summary>Lords of another realm retreated beside them: the line for its agent, kept with the battle's own moment and told again after a load as the battle is.</summary>
        internal void Rests(BattleReport r, string realm, string text)
        {
            Again();
            if (string.IsNullOrEmpty(r?.Battle) || string.IsNullOrEmpty(realm) || string.IsNullOrWhiteSpace(text) || !Mine(r.Campaign) || _rests.Any(x => x.Battle == r.Battle && x.Realm == realm)) return;
            Put(new Rest { Battle = r.Battle, Realm = realm, Text = text, Hours = r.Hours });
            Add(PartRests, r.Battle, When(new JObject { ["realm"] = realm, ["text"] = text }, r.Hours, r.Load, r.Wall));
        }

        /// <summary>The names of the newest ten that were answered in and have no words yet, oldest first.</summary>
        internal List<string> Missing
        {
            get
            {
                List<string> l = _rows.Where(x => x.Report.Answered && !BattleReports.HasWords(x.Report)).Select(x => x.Report.Battle).ToList();
                return l.Skip(Math.Max(0, l.Count - MissingMost)).ToList();
            }
        }

        /// <summary>The commander's words. Only for a battle it holds that has none yet; else nothing: so words on a battle that a load has undone are thrown away.</summary>
        internal void Words(string battle, string why, string next, double hours, string load, string wall)
        {
            Again();
            Row x = Find(battle);
            if (x == null || BattleReports.HasWords(x.Report)) return;
            why = string.IsNullOrWhiteSpace(why) ? null : why;
            next = string.IsNullOrWhiteSpace(next) ? null : next;
            if (why == null && next == null) return;
            x.Report.Why = why;
            x.Report.Next = next;
            Add(PartWords, battle, When(new JObject { ["why"] = why, ["next"] = next }, hours, load, wall));
        }

        /// <summary>
        /// What is due for this realm: a battle at once, with the commander's words if they are there; else its words when they come. Each part is given once, until a new book is opened.
        /// </summary>
        internal List<BattleTelling> Due(string realm)
        {
            Again();
            var l = new List<BattleTelling>();
            if (string.IsNullOrEmpty(realm)) return l;
            foreach (Row x in _rows.Where(x => x.Report.Realm == realm))
            {
                BattleReport r = x.Report;
                bool words = BattleReports.HasWords(r), first = !x.Battle;
                if (!first && (x.Words || !words)) continue;
                x.Battle = true;
                x.Words |= words;
                l.Add(new BattleTelling
                {
                    Battle = r.Battle, Realm = realm, Part = !first ? PartWords : words ? PartBoth : PartBattle, Text = first ? BattleReports.Text(r) : BattleReports.Later(r),
                    Wakes = r.Ended == BattleReports.Won ? BattleWaking.No : first ? BattleWaking.Soon : BattleWaking.Late
                });
            }
            foreach (Rest x in _rests.Where(x => x.Realm == realm && !x.Told))
            {
                x.Told = true;
                l.Add(new BattleTelling { Battle = x.Battle, Realm = realm, Part = PartRests, Text = x.Text });
            }
            return l;
        }

        /// <summary>The message that holds it has been written. Only from here on does it count as told, also after a load.</summary>
        internal void Told(BattleTelling t, int poke, double hours, string load, string wall)
        {
            Again();
            if (t?.Battle == null || t.Part == null) return;
            string realm = t.Part == PartRests ? t.Realm : null;
            if (!Mark(t.Battle, t.Part, realm)) return;
            Add("told", t.Battle, When(new JObject { ["part"] = t.Part, ["realm"] = realm, ["poke"] = poke }, hours, load, wall));
        }

        /// <summary>The page of the realm's agent: the reports whole, the newest battle first; null when it holds none of that realm.</summary>
        internal string Page(string realm)
        {
            List<BattleReport> l = _rows.Select(x => x.Report).Where(r => realm != null && r.Realm == realm).Reverse().ToList();
            if (l.Count == 0) return null;
            var sb = new StringBuilder("YOUR COMMANDER'S REPORTS ON BATTLES AGAINST THE HUMAN PLAYER (newest first)");
            foreach (BattleReport r in l.Take(BattleReports.PageMost)) sb.Append("\n- ").Append(BattleReports.Text(r));
            int left = l.Count - BattleReports.PageMost;
            if (left > 0) sb.Append("\n(").Append(BannerlordAgents.Text.N(left)).Append(left == 1 ? " older battle is" : " older battles are").Append(" left out here.)");
            return sb.ToString();
        }

        /// <summary>Every id that stands in brackets in what this realm's agent is told: it may know them (the fog check).</summary>
        internal IEnumerable<string> Ids(string realm)
            => _rows.Where(x => x.Report.Realm == realm).Select(x => BattleReports.Text(x.Report)).Concat(_rests.Where(x => x.Realm == realm).Select(x => x.Text)).SelectMany(BattleReports.Ids).Distinct();

        // ---------------------------------------------------------------- the rows

        private Row Find(string battle) => _rows.FirstOrDefault(x => x.Report.Battle == battle);

        /// <summary>By the campaign's hour, and in the same hour by the name, which is the time on the clock.</summary>
        private void Put(Row row)
        {
            int at = _rows.Count;
            while (at > 0 && Later(_rows[at - 1].Report.Hours, _rows[at - 1].Report.Battle, row.Report.Hours, row.Report.Battle)) at--;
            _rows.Insert(at, row);
        }

        private void Put(Rest row)
        {
            int at = _rests.Count;
            while (at > 0 && Later(_rests[at - 1].Hours, _rests[at - 1].Battle, row.Hours, row.Battle)) at--;
            _rests.Insert(at, row);
        }

        private static bool Later(double hours, string battle, double than, string other) => hours > than || (!(hours < than) && string.CompareOrdinal(battle, other) > 0);

        /// <summary>False when it holds no such battle or line.</summary>
        private bool Mark(string battle, string part, string realm)
        {
            if (part == PartRests)
            {
                Rest line = _rests.FirstOrDefault(x => x.Battle == battle && x.Realm == realm);
                if (line != null) line.Told = true;
                return line != null;
            }
            Row row = Find(battle);
            if (row == null || (part != PartBattle && part != PartWords && part != PartBoth)) return false;
            row.Battle |= part != PartWords;
            row.Words |= part != PartBattle;
            return true;
        }

        // ---------------------------------------------------------------- the file

        private bool Mine(string campaign) => campaign == null || _campaign == null || campaign == _campaign;
        private bool Stands(JObject o) => _history == null || _history.HoldsLine(Str(o["load"]), Num(o["hours"]), Str(o["wall"]));
        private static string Str(JToken t) => t != null && t.Type == JTokenType.String ? (string)t : null;
        private static double Num(JToken t) => t != null && (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) ? (double)t : double.NaN;

        /// <summary>What couldn't be read or written before is tried once more.</summary>
        private void Again()
        {
            if (!_read) Read();
            Write();
        }

        private void Read()
        {
            var lines = new List<JObject>();
            try
            {
                if (_file != null && File.Exists(_file))
                    using (var fs = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var sr = new StreamReader(fs, Encoding.UTF8))
                    {
                        string line;
                        while ((line = sr.ReadLine()) != null)
                        {
                            if (line.Trim().Length == 0) continue;
                            try { lines.Add(Json.Raw(line)); }
                            catch (JsonException) { Diag.Count("battle reports:unreadable lines"); }   // half a line, written as the game closed
                        }
                    }
                _read = true;
            }
            catch (Exception e)
            {
                if (!_saidRead) Diag.Swallowed("reading the battles' reports", e);
                _saidRead = true;
                return;
            }
            lines.RemoveAll(o => !Mine(Str(o["campaign"])) || string.IsNullOrEmpty(Str(o["battle"])));
            foreach (JObject o in lines) Try(() => Battle(o));
            foreach (JObject o in lines) Try(() => About(o));
        }

        /// <summary>One line that can't be made sense of is passed over.</summary>
        private static void Try(Action a)
        {
            try { a(); }
            catch (Exception) { Diag.Count("battle reports:unreadable lines"); }
        }

        private void Battle(JObject o)
        {
            string type = Str(o["type"]), name = Str(o["battle"]);
            if (type == PartBattle && Find(name) == null && Stands(o)) Put(new Row { Report = To(o) });
            if (type == PartRests && Str(o["realm"]) is string realm && Str(o["text"]) is string text && !_rests.Any(x => x.Battle == name && x.Realm == realm) && Stands(o))
                Put(new Rest { Battle = name, Realm = realm, Text = text, Hours = Num(o["hours"]) });
        }

        private void About(JObject o)
        {
            string type = Str(o["type"]), name = Str(o["battle"]);
            // words count whenever their battle stands, whatever their own moment was
            if (type == PartWords && Find(name) is Row x && !BattleReports.HasWords(x.Report)) { x.Report.Why = Str(o["why"]); x.Report.Next = Str(o["next"]); }
            // a telling counts only when this game's agent has read it
            if (type == "told" && Stands(o)) Mark(name, Str(o["part"]), Str(o["realm"]));
        }

        private static JObject From(BattleReport r)
        {
            JObject o = Json.Object(r);
            return When(o, r.Hours, r.Load, r.Wall);
        }

        private static BattleReport To(JObject o)
        {
            BattleReport r = Json.As<BattleReport>(o);
            if (r.Taken == null) r.Taken = new List<string>();
            return r;
        }

        private static JObject When(JObject o, double hours, string load, string wall)
        {
            o["hours"] = double.IsNaN(hours) || double.IsInfinity(hours) ? null : (JToken)hours;
            o["load"] = load;
            o["wall"] = wall;
            return o;
        }

        /// <summary>One line more. What is null is left out.</summary>
        private void Add(string type, string battle, JObject more)
        {
            var o = new JObject { ["type"] = type, ["battle"] = battle, ["campaign"] = Str(more["campaign"]) ?? _campaign };
            foreach (JProperty p in more.Properties()) if (o[p.Name] == null) o[p.Name] = p.Value;
            foreach (JProperty p in o.Properties().Where(p => p.Value is JValue v && v.Value == null).ToList()) p.Remove();   // a text that is null has the type of a text
            _unwritten.Add(o.ToString(Formatting.None));
            Write();
        }

        /// <summary>At once and through to the file, for a save can be loaded in the next moment. After half a line of a crash the next one begins on one of its own.</summary>
        private void Write()
        {
            if (_file == null) _unwritten.Clear();
            if (_unwritten.Count == 0) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file));
                using (var fs = new FileStream(_file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
                {
                    bool half = false;
                    if (fs.Length > 0) { fs.Seek(-1, SeekOrigin.End); half = fs.ReadByte() != '\n'; }
                    fs.Seek(0, SeekOrigin.End);
                    byte[] b = new UTF8Encoding(false).GetBytes((half ? "\n" : "") + string.Join("\n", _unwritten) + "\n");
                    fs.Write(b, 0, b.Length);
                }
                _unwritten.Clear();
            }
            catch (Exception e)
            {
                if (!_saidWrite) Diag.Swallowed("writing the battles' reports", e);
                _saidWrite = true;
            }
        }
    }
}
