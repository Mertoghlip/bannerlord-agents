using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>What the card, the book and the rules of a task must know of the game; filled by the game (FrontTalk) or by a check (contract handed-over, 1).</summary>
    internal sealed class FrontWorld
    {
        /// <summary>My own hero's id, and the ids of the lords of my clan.</summary>
        public string Player;
        public ISet<string> ClanLords = new HashSet<string>();
        public Func<string, bool> IsLord = _ => true, LeadsNow = _ => true, IsPlace = _ => true, Ours = _ => true;
        /// <summary>Where a place, a lord or a party is. Bandits have no id that Id knows: PartyAt is asked with the word as it was written then.</summary>
        public Func<string, double[]> PlaceAt = _ => null, LordAt = _ => null, PartyAt = _ => null;
        public Func<string, string> Name = id => id;
        /// <summary>The id of a place or lord however it was written; null when there is none, or two have that name. While nobody fills it, a word stands for itself.</summary>
        public Func<string, string> Id;
        /// <summary>The lords in the army that lord leads or marches in, by id, its leader first; null when he is in none. While nobody fills it, no army is disbanded.</summary>
        public Func<string, string[]> ArmyOf;
        /// <summary>
        /// An enemy host stands within a day's march of that place; how many of the task's lords guard it now; and which place that lord guards. Both count what was given just before in the same answer:
        /// a garrison order at a place is guarding it, a guard order whose next one leads away isn't.
        /// </summary>
        public Func<string, bool> HostNear = _ => false;
        public Func<string, int> Guarding = _ => 0;
        public Func<string, string> GuardOf = _ => null;
        /// <summary>
        /// The castle or town of ours nearest to that spot that isn't besieged: a lord who pulls back may go there wherever it is. Null when none is free: then any of ours will do. While nobody fills it,
        /// nobody knows which that is, and no order leads out of the area.
        /// </summary>
        public Func<double[], string> NearestOurs;
        /// <summary>
        /// What my own clan would pay in influence for that order (gather, add, join or boost, without its next ones): 0 for nothing, NaN when nobody can say. While nobody fills it, one under a lord of my
        /// clan counts as one that costs.
        /// </summary>
        public Func<JObject, double> Influence;
        /// <summary>An order my lieutenant wrote itself, by its name (LieutenantWords.Own); null when there is none. A task gives none of them; this only says so in the reason.</summary>
        public Func<string, ToolDef> OwnOrder = _ => null;

        /// <summary>The name I read; the id when nobody knows one.</summary>
        internal string Called(string id)
        {
            string n = id == null ? null : Name?.Invoke(id);
            return string.IsNullOrWhiteSpace(n) ? id ?? "?" : n;
        }

        internal string Called(IEnumerable<string> ids) => Text.List(ids.Select(Called).ToList());

        /// <summary>What Id says, or the word itself while nobody fills it; null for none.</summary>
        internal string IdOf(string word)
        {
            string id = string.IsNullOrWhiteSpace(word) ? null : Id == null ? word : Id(word);
            return string.IsNullOrWhiteSpace(id) ? null : id;
        }

        internal bool OfMyClan(string lord) => ClanLords != null && FrontCard.In(ClanLords, lord);
    }

    /// <summary>
    /// The card of a front or another piece of work I hand to my lieutenant (unit front-card, the lieutenant.task* entries). All I decide about a task stands on it. It is read in two ways: as an answer
    /// writes it (Read, With), where whatever can't stand is named, and out of a save (Kept), where what is missing or strange has the setting's value.
    /// </summary>
    internal sealed class FrontCard
    {
        /// <summary>lieutenant.task-pulls-back, lieutenant.task-stays-behind and lieutenant.task-report-days: what a card has that names no number, and what it may name. A check may set them.</summary>
        internal static double UsualPullBack = 0.75, PullBackLeast = 0.3, PullBackMost = 3, UsualReportDays = 3, ReportLeast = 1, ReportMost = 30;
        internal static int UsualStay = 3, StayLeast = 0, StayMost = 20;
        /// <summary>What ends a task whose card names no end.</summary>
        public const string EndsUsual = "when its goal is reached or you take it back";

        public string Name, Goal, EndsWhen = EndsUsual;
        public List<string> Hold = new List<string>(), Take = new List<string>(), Places = new List<string>(), Lords = new List<string>();
        public bool ClanLords;
        public double PullBack = UsualPullBack, ReportDays = UsualReportDays, Since;
        public int Stay = UsualStay, Given;

        private static readonly string[] Fields = { "name", "goal", "hold", "take", "places", "lords", "clan_lords", "pull_back", "stay", "report_days", "ends_when" };

        /// <summary>A card as an answer writes it. faults: what can't stand, each with the name it is about.</summary>
        public static FrontCard Read(JObject o, FrontWorld w, out List<string> faults)
        {
            faults = new List<string>();
            var c = new FrontCard();
            if (o == null) { faults.Add("there is no card to read"); return c; }
            c.Fill(o, faults);
            c.Weigh(w ?? new FrontWorld(), null, faults);
            return c;
        }

        /// <summary>
        /// This card with the fields that change; one that is null stays as it was, and an empty list empties it. Only what is new on it is weighed: a place that has been lost or a lord who was taken
        /// since it began is no reason to refuse that it reports more often.
        /// </summary>
        internal FrontCard With(JObject fields, FrontWorld w, out List<string> faults)
        {
            faults = new List<string>();
            FrontCard c = Copy();
            if (fields == null || !Fields.Any(f => Named(fields[f]))) { faults.Add("it names nothing to change on the card"); return c; }
            c.Fill(fields, faults);
            c.Weigh(w ?? new FrontWorld(), this, faults);
            return c;
        }

        /// <summary>A card out of a save; null when there is none.</summary>
        internal static FrontCard Kept(JObject o)
        {
            if (o == null) return null;
            var c = new FrontCard();
            c.Fill(o, new List<string>());
            return c;
        }

        internal FrontCard Copy()
        {
            var c = (FrontCard)MemberwiseClone();
            c.Hold = Hold.ToList();
            c.Take = Take.ToList();
            c.Places = Places.ToList();
            c.Lords = Lords.ToList();
            return c;
        }

        /// <summary>This card with the ids that world has for its places and lords; what it doesn't know stands as it is.</summary>
        internal FrontCard Known(FrontWorld w)
        {
            if (w?.Id == null) return this;
            List<string> Ids(List<string> had) => had.Select(x => w.IdOf(x) ?? x).ToList();
            FrontCard c = Copy();
            c.Hold = Ids(Hold);
            c.Take = Ids(Take);
            c.Places = Ids(Places);
            c.Lords = Ids(Lords);
            return c;
        }

        /// <summary>The card as an answer writes it. Which message gave it and since when it runs is the book's to keep (FrontBook).</summary>
        public JObject ToJson() => new JObject
        {
            ["name"] = Name, ["goal"] = Goal, ["hold"] = new JArray(Hold), ["take"] = new JArray(Take), ["places"] = new JArray(Places), ["lords"] = new JArray(Lords), ["clan_lords"] = ClanLords,
            ["pull_back"] = PullBack, ["stay"] = Stay, ["report_days"] = ReportDays, ["ends_when"] = EndsWhen
        };

        /// <summary>The lines I read before I say yes: everything the card decides, with names.</summary>
        public List<string> Words(FrontWorld w)
        {
            w = w ?? new FrontWorld();
            var lines = new List<string> { string.IsNullOrEmpty(Name) ? "A task without a name" : Name };
            if (!string.IsNullOrEmpty(Goal)) lines.Add("Goal: " + Goal);
            lines.Add("Holds: " + (Hold.Count == 0 ? "no place; in one that it comes to hold, " : w.Called(Hold) + "; ") + (Stay == 0 ? "no lord has to stay there" :
                "at least " + Stay + (Stay == 1 ? " lord stays" : " lords stay") + (Hold.Count > 1 ? " in each" : " there") + " while an enemy host is within a day's march"));
            lines.Add("May take: " + (Take.Count == 0 ? "no place, so it lays no siege" : w.Called(Take)));
            if (Places.Count > 0) lines.Add("Also belongs to it: " + w.Called(Places));
            lines.Add("Lords (" + Lords.Count + "): " + (Lords.Count == 0 ? "none" : Text.List(Lords.Select(l => w.Called(l) + (w.OfMyClan(l) ? " (of your own clan)" : "") + (w.LeadsNow(l) ? "" : " (leads no party now)")).ToList())));
            lines.Add("Lords of your own clan: " + (ClanLords ? "may be used" : Lords.Any(w.OfMyClan) ? "no others are used" : "not used"));
            lines.Add("An army pulls back when the enemies within a day's march reach " + (PullBack * 100).ToString("0.#", Text.Inv) + "% of its strength");
            lines.Add("Reports " + (ReportDays == 1 ? "every day" : "every " + ReportDays.ToString("0.##", Text.Inv) + " days") + ", and at once when something big happens");
            lines.Add("Ends: " + (string.IsNullOrEmpty(EndsWhen) ? EndsUsual : EndsWhen));
            return lines;
        }

        /// <summary>Does the other card say the same? The order of a list says nothing; when it was given and since when it runs isn't on a card.</summary>
        public bool Same(FrontCard other)
        {
            bool Texts(string a, string b) => string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.Ordinal);
            bool Lists(List<string> a, List<string> b) => new HashSet<string>(a, StringComparer.OrdinalIgnoreCase).SetEquals(b);
            bool Numbers(double a, double b) => Math.Abs(a - b) < 1e-9;
            return other != null && Texts(Name, other.Name) && Texts(Goal, other.Goal) && Texts(EndsWhen, other.EndsWhen) && Lists(Hold, other.Hold) && Lists(Take, other.Take)
                   && Lists(Places, other.Places) && Lists(Lords, other.Lords) && ClanLords == other.ClanLords && Numbers(PullBack, other.PullBack) && Numbers(ReportDays, other.ReportDays) && Stay == other.Stay;
        }

        // ---------- reading ----------

        internal static bool In(IEnumerable<string> ids, string id) => id != null && ids.Contains(id, StringComparer.OrdinalIgnoreCase);

        internal static string Clean(string s) => (s ?? "").Trim().Trim('[', ']').Trim();

        /// <summary>Does anything stand there? In a change, null says that a field stays as it was.</summary>
        private static bool Named(JToken t) => t != null && t.Type != JTokenType.Null;

        /// <summary>The words of a list as an answer may write it: a list, one word, or one string with commas. What is no word stands there as it was written, so that it isn't passed over.</summary>
        internal static List<string> Listed(JToken t)
        {
            var words = new List<string>();
            if (t is JArray a) foreach (JToken x in a) words.AddRange(x is JArray ? Listed(x) : new List<string> { x is JValue v ? Clean(v.ToString(Text.Inv)) : x.ToString(Newtonsoft.Json.Formatting.None) });
            else if (t is JValue one) words.AddRange(one.ToString(Text.Inv).Split(',').Select(Clean));
            else if (t != null) words.Add(t.ToString(Newtonsoft.Json.Formatting.None));
            return words.Where(x => x.Length > 0).ToList();
        }

        /// <summary>A number, in quotes too; null for anything else.</summary>
        internal static double? Number(JToken t)
        {
            if (t == null) return null;
            double d;
            if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) d = (double)t;
            else if (t.Type != JTokenType.String || !double.TryParse((string)t, System.Globalization.NumberStyles.Float, Text.Inv, out d)) return null;
            return double.IsNaN(d) || double.IsInfinity(d) ? (double?)null : d;
        }

        /// <summary>Takes over what is written. A value that can't be used is named, and what was there before stays.</summary>
        private void Fill(JObject o, List<string> faults)
        {
            string Said(string key, string had)
            {
                JToken t = o[key];
                if (!Named(t)) return had;
                if (t is JContainer) { faults.Add("\"" + key + "\": a sentence belongs there"); return had; }
                return ((JValue)t).ToString(Text.Inv).Trim();
            }
            List<string> Ids(string key, List<string> had) => !Named(o[key]) ? had : Listed(o[key]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            double Between(string key, double had, double least, double most, bool whole)
            {
                JToken t = o[key];
                if (!Named(t)) return had;
                double? d = Number(t);
                if (d >= least && d <= most && (!whole || d == Math.Floor(d.Value))) return d.Value;
                faults.Add("\"" + key + "\": " + (whole ? "a whole number" : "a number") + " from " + least.ToString(Text.Inv) + " to " + most.ToString(Text.Inv) + " belongs there, not " + t.ToString(Newtonsoft.Json.Formatting.None));
                return had;
            }

            Name = Said("name", Name);
            Goal = Said("goal", Goal);
            EndsWhen = Said("ends_when", EndsWhen);
            if (string.IsNullOrEmpty(EndsWhen)) EndsWhen = EndsUsual;
            Hold = Ids("hold", Hold);
            Take = Ids("take", Take);
            Places = Ids("places", Places);
            Sort();
            Lords = Ids("lords", Lords);
            PullBack = Between("pull_back", PullBack, PullBackLeast, PullBackMost, false);
            ReportDays = Between("report_days", ReportDays, ReportLeast, ReportMost, false);
            Stay = (int)Between("stay", Stay, StayLeast, StayMost, true);
            JToken clan = o["clan_lords"];
            if (!Named(clan)) return;
            string yes = clan is JValue c ? c.ToString(Text.Inv).Trim().ToLowerInvariant() : "";
            if (yes == "true" || yes == "yes" || yes == "1") ClanLords = true;
            else if (yes == "false" || yes == "no" || yes == "0") ClanLords = false;
            else faults.Add("\"clan_lords\": true or false belongs there");
        }

        /// <summary>Held or to be taken says more of a place than that it belongs to the task.</summary>
        private void Sort() => Places = Places.Where(p => !In(Hold, p) && !In(Take, p)).ToList();

        /// <summary>
        /// Every place and lord by the id the game has for it, however it was written; whoever watches a task compares ids letter by letter. One that has none stands as it was written, for Weigh to name.
        /// before: the card that this one changes; what stood on that is known, whatever has become of it.
        /// </summary>
        private void ToIds(FrontWorld w, FrontCard before)
        {
            List<string> Ids(List<string> words, IEnumerable<string> had)
                => words.Select(x => had?.FirstOrDefault(y => string.Equals(x, y, StringComparison.OrdinalIgnoreCase)) ?? w.IdOf(x) ?? x).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            List<string> places = before?.All.ToList();
            Hold = Ids(Hold, places);
            Take = Ids(Take, places);
            Places = Ids(Places, places);
            Lords = Ids(Lords, before?.Lords);
            Sort();
        }

        /// <summary>Every place on it.</summary>
        internal IEnumerable<string> All => Hold.Concat(Take).Concat(Places);

        /// <summary>What can't stand, by the game as it is; before: the card that this one changes, whose places and lords aren't weighed again.</summary>
        private void Weigh(FrontWorld w, FrontCard before, List<string> faults)
        {
            ToIds(w, before);
            if (string.IsNullOrEmpty(Name)) faults.Add("the card has no name");
            if (string.IsNullOrEmpty(Goal)) faults.Add("the card doesn't say what the goal is");
            if (Hold.Count + Take.Count + Places.Count == 0) faults.Add("the card names no place, so nobody could be sent anywhere");
            if (Lords.Count == 0) faults.Add("the card names no lord");
            bool Comes(string p, List<string> now, List<string> then) => In(now, p) && (then == null || !In(then, p));
            foreach (string p in All.Distinct(StringComparer.OrdinalIgnoreCase))
                if ((before == null || !In(before.All, p)) && (w.IdOf(p) == null || !w.IsPlace(p))) faults.Add(p + ": there is no such castle, town or village");
                else if (Comes(p, Hold, before?.Hold) && !w.Ours(p)) faults.Add(w.Called(p) + " isn't ours, so it can't be held");
                else if (Comes(p, Take, before?.Take) && w.Ours(p)) faults.Add(w.Called(p) + " is ours already, so it can't be taken");
            // a lord of my own clan is one I say yes to by name; clan_lords says only whether my lieutenant may think of others of them
            foreach (string l in Lords)
                if (before != null && In(before.Lords, l)) continue;
                else if (string.Equals(l, w.Player, StringComparison.OrdinalIgnoreCase)) faults.Add(w.Called(l) + ": your own party can't be on a card");
                else if (w.IdOf(l) == null || !w.IsLord(l)) faults.Add(l + ": your realm has no such lord who leads a party");
        }
    }
}
