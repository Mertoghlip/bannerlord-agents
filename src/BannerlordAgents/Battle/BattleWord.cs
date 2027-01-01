using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// What a realm's agent tells the commander of its army for battles against me (ontology area battle-word, contract battle-word, sections 4 to 6): free text and, if it likes, losses at
    /// which to retreat, or "at all costs". Never changed once it is made, so any thread may read it. No game types, and nothing here throws.
    /// </summary>
    internal sealed class BattleWord
    {
        /// <summary>"realm" or an id; "realm", "lord" or "place"; its name, null for the realm.</summary>
        public string For, Kind, Name;
        /// <summary>Where a place lies on the map.</summary>
        public double? X, Y;
        /// <summary>Null: no text.</summary>
        public string Say;
        public int? LossesMen;
        /// <summary>Of all men of its side in the battle, those still to come included.</summary>
        public double? LossesPercent;
        public bool AtAllCosts;
        /// <summary>The campaign's hour at which its time is up; null: it stands until it is changed or ended.</summary>
        public double? Until;
        /// <summary>When it was given, in which load of which campaign, in the answer to which wake.</summary>
        public double Hours;
        public string Load, Campaign;
        public int Poke;

        internal const string Realm = "realm", Lord = "lord", Place = "place";
        /// <summary>So near to a place a battle may be fought and still count as one at it (battle-word.place-near, map units).</summary>
        internal const double Near = 6;
        internal const string NoRetreat = "your realm's word is to win here at all costs, so there is no \"retreat\"";

        internal bool Losses => LossesMen.HasValue || LossesPercent.HasValue;
        /// <summary>Its time is up at this hour.</summary>
        internal bool Over(double hours) => Until.HasValue && hours >= Until.Value;

        /// <summary>
        /// The one that counts for a battle; null: none. The one for the lord who leads the side, else the one for the place, else the one for the realm (battle-word.one-counts). lord: the id of
        /// the lord who leads the side, null for none. place: the id of the castle, town or village the battle is at, null in the open. x, y: where it is on the map.
        /// </summary>
        internal static BattleWord Counts(IEnumerable<BattleWord> words, double hours, string lord, string place, double x, double y)
        {
            List<BattleWord> now = (words ?? Enumerable.Empty<BattleWord>()).Where(w => w != null && !w.Over(hours)).ToList();
            BattleWord Of(string kind, string id) => string.IsNullOrEmpty(id) ? null : now.LastOrDefault(w => w.Kind == kind && Is(w.For, id));
            BattleWord found = Of(Lord, lord) ?? Of(Place, place);
            if (found != null) return found;
            double least = double.PositiveInfinity;
            foreach (BattleWord w in now)
            {
                if (w.Kind != Place || !w.X.HasValue || !w.Y.HasValue) continue;
                double dx = w.X.Value - x, dy = w.Y.Value - y, away = Math.Sqrt(dx * dx + dy * dy);
                // of two as near as each other the one given later
                if (away <= Near + 1e-6 && away <= least) { least = away; found = w; }
            }
            return found ?? now.LastOrDefault(w => w.Kind == Realm);
        }

        private static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>The commander would read the same of both, their dates aside. Two nulls are the same.</summary>
        internal static bool Same(BattleWord a, BattleWord b)
            => a == null || b == null ? a == null && b == null
                : Whom(a) == Whom(b) && (a.Say ?? "") == (b.Say ?? "") && a.AtAllCosts == b.AtAllCosts && Short(a, false) == Short(b, false);

        // ---------- what the commander reads ----------

        /// <summary>What the commander reads of the word that counts, a line each. mayRetreat: the battle itself allows a retreat; the word's own "at all costs" doesn't enter into it.</summary>
        internal static List<string> Told(BattleWord w, bool mayRetreat, IDictionary<string, string> names)
        {
            var l = new List<string>();
            if (w == null) { l.Add("Your realm's agent has given no word for this battle. " + Alone); return l; }
            string say = string.IsNullOrWhiteSpace(w.Say) ? null : BattlePlan.Named(w.Say.Trim(), names);
            l.Add("For " + Whom(w) + ", given " + Date(w.Hours) + (say == null ? "." : ": \"" + say + "\""));
            if (w.AtAllCosts) l.Add(mayRetreat ? "At all costs: in this battle you have no \"retreat\"." : "It says to win at all costs. That changes nothing: there is no \"retreat\" in this battle.");
            // no word brings one where the battle has none (battle-word.no-retreat-there): neither its losses nor its text
            else if (w.Losses && !mayRetreat) l.Add("It names losses at which to retreat (" + Short(w, false) + "), but in this battle there is no \"retreat\", so that doesn't hold.");
            else if (w.Losses)
            {
                string men = w.LossesMen.HasValue ? BattleText.N(w.LossesMen.Value) + " of your men" : null, share = w.LossesPercent.HasValue ? Percent(w.LossesPercent.Value) : null;
                l.Add("You are to retreat once " + (men == null ? share + " of all your men are lost." : share == null ? men + " are lost." : men + " or " + share + " of them all are lost, whichever comes first.")
                    + (share == null ? "" : " All your men are those on the field and those still to come.")
                    + " Lost are the fallen and those who panic and run off the field, not men who leave it on a \"retreat\". You are woken when it has come to that.");
            }
            if (!mayRetreat && !w.AtAllCosts && say != null) l.Add("There is no \"retreat\" in this battle: should the text tell you to draw off the field, that doesn't hold.");
            l.Add("It binds you like an order. If you go against it, say why in \"against_word\": your realm's agent reads that after the battle.");
            return l;
        }

        private const string Alone = "You go by your own judgement.";

        /// <summary>What it reads when the word changed while the field was loading; null when it would read the same.</summary>
        internal static List<string> Changed(BattleWord was, BattleWord now, bool mayRetreat, IDictionary<string, string> names)
        {
            if (Same(was, now)) return null;
            if (now == null) return new List<string> { "Your realm's agent has taken its word back while the field was loading. " + Alone };
            var l = new List<string> { "This changed while the field was loading, and is what holds now." };
            l.AddRange(Told(now, mayRetreat, names));
            return l;
        }

        private static string Whom(BattleWord w)
            => w.Kind == Lord ? "every army that " + (w.Name ?? w.For) + " leads" : w.Kind == Place ? "battles at or near " + (w.Name ?? w.For) : "the whole realm";

        // ---------- what its realm's agent reads ----------

        /// <summary>What stands, as its realm's agent reads it in the receipt, on its page and in the log, its parts joined: the text, losses or "at all costs", until when.</summary>
        internal static string Stands(BattleWord w)
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(w.Say)) parts.Add("\"" + w.Say.Trim() + "\"");
            if (w.AtAllCosts) parts.Add("at all costs, which changes nothing: no battle against him has a retreat");
            else if (w.Losses) parts.Add("retreat once " + Short(w, true) + (w.LossesMen.HasValue ? "" : " of the men") + " are lost, which doesn't hold: no battle against him has a retreat");
            parts.Add(w.Until.HasValue ? "until " + Date(w.Until.Value) : "until you change or end it");
            return string.Join("; ", parts);
        }

        /// <summary>Whom it is for, with the id.</summary>
        internal static string Who(BattleWord w) => Who(w.Kind, w.For, w.Name);
        internal static string Who(string kind, string id, string name) => kind == Realm ? "the whole realm" : string.IsNullOrWhiteSpace(name) || name == id ? id : name + " [" + id + "]";

        /// <summary>
        /// What became of it, for the report to its realm's agent (contract battle-report, section 3); null for no word. count: the reckoning at the end, null when the fight never began.
        /// refused: in how many of its answers a "retreat" was refused for the word. retreat: since when (s) its whole army was on a retreat by its orders that stood to the end, else null.
        /// against: its last "against_word", as it shall stand there.
        /// </summary>
        internal static string Became(BattleWord w, bool mayRetreat, BattleWordCount count, int refused, double? retreat, string against)
        {
            if (w == null) return null;
            string why = string.IsNullOrWhiteSpace(against) ? null : against.Trim();
            var l = new List<string> { "Your word for " + (w.Kind == Realm ? "the whole realm" : w.Name ?? w.For) + " counted in it" + (string.IsNullOrWhiteSpace(w.Say) ? "." : ": \"" + CutShort(w.Say.Trim()) + "\".") };
            if (w.AtAllCosts)
            {
                l.Add("It was to be won at all costs.");
                if (refused > 0) l.Add("Your commander asked for a retreat " + (refused == 1 ? "once" : Text.N(refused) + " times") + " and was refused.");
            }
            else if (w.Losses && count != null)
            {
                string named = "(" + Short(w, true) + ")";
                if (!mayRetreat) l.Add("It named losses at which to retreat " + named + ", but this battle allowed no retreat, so that didn't hold.");
                // a share of an army whose size nobody knew: whether it was reached isn't known either
                else if (count.At >= 0)
                {
                    l.Add(count.Reached ? "The losses it named " + named + " were reached after " + BattleText.N(count.Since) + " s, and " + Text.N(count.Lost) + " men were lost in the end."
                        : "The losses it named " + named + " weren't reached: " + Text.N(count.Lost) + " men were lost.");
                    if (retreat.HasValue) l.Add("Your commander's whole army retreated from " + BattleText.N(retreat.Value) + " s on.");
                    else if (count.Reached && count.WasAsked) l.Add("Your commander went on." + (why == null ? " It gave no reason." : ""));
                }
            }
            else if (!mayRetreat && !string.IsNullOrWhiteSpace(w.Say)) l.Add("This battle allowed no retreat.");
            if (why != null) l.Add("Why it went against your word: \"" + why + "\"");
            return string.Join(" ", l);
        }

        private const int SayMost = 200;
        private static string CutShort(string say)
        {
            if (say.Length <= SayMost) return say;
            int space = say.LastIndexOf(' ', SayMost);
            return say.Substring(0, space > 0 ? space : SayMost).TrimEnd() + "...";
        }

        // ---------- numbers and dates ----------

        /// <summary>The losses it names, short: "3000 men", "40 percent", "3000 men or 40 percent"; "" without any. commas: as its realm's agent reads numbers.</summary>
        internal static string Short(BattleWord w, bool commas)
        {
            string men = w.LossesMen.HasValue ? (commas ? Text.N(w.LossesMen.Value) : BattleText.N(w.LossesMen.Value)) + " men" : null, share = w.LossesPercent.HasValue ? Percent(w.LossesPercent.Value) : null;
            return men != null && share != null ? men + " or " + share : men ?? share ?? "";
        }

        private static string Percent(double p) => p.ToString("0.#", CultureInfo.InvariantCulture) + " percent";

        /// <summary>An hour of the campaign as a date; one the calendar can't take is no date.</summary>
        internal static string Date(double hours) => hours >= 0 && hours < LastHour ? Text.When(hours) : "at a time not known";
        /// <summary>More hours than any campaign has: beyond them nothing is reckoned.</summary>
        internal const double LastHour = 1e12;
    }

    /// <summary>
    /// The losses in the word that holds, counted (battle-word.losses, reached). Nothing but a cause for one wake and a line in each later one comes of it: no order, no refusal, no handing back.
    /// Nothing is counted without a word, without losses in it, and where the battle allows no retreat.
    /// </summary>
    internal sealed class BattleWordCount
    {
        private readonly BattleWord _word;
        private readonly int _all;

        /// <summary>all: the men of its side on the field and still to come as the fight begins (-1: not known).</summary>
        internal BattleWordCount(BattleWord w, bool mayRetreat, int all)
        {
            _word = w;
            _all = all;
            At = -1;
            if (w == null || !mayRetreat || w.AtAllCosts) return;
            // the share rounded up: at 40 percent of 11 men the fifth is the one
            int share = w.LossesPercent.HasValue && all >= 1 ? (int)Math.Ceiling(all * w.LossesPercent.Value / 100 - 1e-9) : -1;
            At = w.LossesMen.HasValue && share >= 0 ? Math.Min(w.LossesMen.Value, share) : w.LossesMen ?? share;
        }

        /// <summary>At how many lost men it is reached: the smaller of the number and the share; -1: nothing is counted.</summary>
        internal int At { get; }
        internal bool Reached { get; private set; }
        /// <summary>The battle's time (s) at which it was reached.</summary>
        internal double Since { get; private set; }
        /// <summary>The battle was still open then and the commander led, so that going on was its own doing (battle-report, section 3). False: nothing is said of what it did.</summary>
        internal bool WasAsked { get; set; } = true;
        /// <summary>At the last look; also where nothing is counted against a word.</summary>
        internal int Lost { get; private set; }

        /// <summary>
        /// At each look. fallen: men of its side who were killed or knocked down. ranOff: those who panicked and left the field. Either is -1 when not known. Gives the cause for a wake, once;
        /// else null.
        /// </summary>
        internal string Look(int fallen, int ranOff, double t)
        {
            if (fallen < 0 || ranOff < 0) return null;
            Lost = fallen + ranOff;
            if (At < 0 || Reached || Lost < At) return null;
            Reached = true;
            Since = t;
            return "the losses in your realm's word are reached: " + LostOfAll + ", and it named " + BattleWord.Short(_word, false);
        }

        /// <summary>For the wakes after that one; null as long as it isn't reached.</summary>
        internal string Passed() => Reached ? "The losses in your realm's word are passed since " + BattleText.N(Since) + " s; " + LostOfAll + " by now." : null;

        private string LostOfAll => BattleText.N(Lost) + " of your " + (_all >= 1 ? BattleText.N(_all) + " " : "") + "men are lost";
    }

    /// <summary>
    /// What a battle keeps of its word for the report to the realm's agent (contract battle-report): BattleAgent.Said. Whole once the battle's part has finished; the report's sentence on
    /// the word is BattleWord.Became over these six.
    /// </summary>
    internal sealed class BattleSaid
    {
        /// <summary>The word that holds: the newest one until the fight begins, then the one of that moment to the end. Null: none.</summary>
        public BattleWord Word;
        /// <summary>The battle itself allows a retreat, whatever the word says.</summary>
        public bool MayRetreat;
        /// <summary>The reckoning of its losses; null until the fight has begun. Its Lost counts also without a word.</summary>
        public BattleWordCount Count;
        /// <summary>In how many of its answers a "retreat" was refused because the word is "at all costs".</summary>
        public int Refused;
        /// <summary>Since when (s) its whole army was on a retreat by its orders that stood to the end; null when none did.</summary>
        public double? Retreat;
        /// <summary>Its last "against_word" in this battle, as it wrote it; null when it wrote none.</summary>
        public string Against;
    }
}
