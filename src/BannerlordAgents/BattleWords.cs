using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using BannerlordAgents.Battle;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>
    /// Whom an id means for a realm. Null: nobody and nothing it knows, lords of other realms included. Kind: "lord" or "place"; Id: the lord's own id also for his party's, a spot as
    /// "p412_388"; X, Y: a place's.
    /// </summary>
    internal sealed class BattleWordWho { public string Id, Kind, Name; public double? X, Y; }

    /// <summary>A lord of the realm whose order leads him at me just now (battle-word.named-lords). Do: the order's name as the agent writes it. Until: when it rests after a retreat, the hour until which; else NaN.</summary>
    internal sealed class BattleWordOrder { public string Lord, Name, Do; public double Until = double.NaN; }

    /// <summary>
    /// The words a realm's agent has given the commander of its army for battles against me (ontology area battle-word; contract battle-word, sections 2, 3 and 7): taken out of its answers,
    /// refused whole when one has a fault, kept beside each save, and shown on a page. The helper changes them. What stands is a finished list that is only ever replaced, so the game's thread
    /// can read it as a battle opens without waiting for anybody. No game types, and nothing here throws.
    /// </summary>
    internal sealed class BattleWordBook
    {
        /// <summary>So many words one realm's agent can have in force, and so long a text may be (battle-word.most, longest).</summary>
        internal const int Most = 12, Longest = 1000;
        internal const string NoHourYet = "no hour of your realm has been copied yet, so its names cannot be checked";
        private const string Order = "Of several that fit a battle the one for its leading lord counts, then the one for its place, then the one for the realm";

        /// <summary>What became of one word. Status: "kept", "changed", "ended" or "refused". Kind and For: whom a kept or changed one is for, as it stands.</summary>
        internal sealed class Taken { public string Who, Status, Reason, Kind, For; }

        /// <summary>In the order in which they were given. Never changed, only replaced.</summary>
        private volatile BattleWord[] _words = new BattleWord[0];

        /// <summary>The words in force at that hour: a finished list of finished words, which any thread may read and nobody changes.</summary>
        internal IReadOnlyList<BattleWord> Standing(double hours) => _words.Where(w => !w.Over(hours)).ToArray();

        /// <summary>These words, and no others.</summary>
        internal BattleWordBook With(IEnumerable<BattleWord> words) { _words = words.ToArray(); return this; }

        // ---------- taking a word from an answer ----------

        /// <summary>
        /// hours: the campaign's hour now. load, campaign, poke: written beside the word. who: whom an id means; null right after a load, as long as no hour of the realm has been copied and so
        /// no name can be looked up: then only a word for the whole realm is taken.
        /// </summary>
        internal Taken Take(JToken word, double hours, string load, string campaign, int poke, Func<string, BattleWordWho> who)
        {
            try { return TakeOne(word, hours, load, campaign, poke, who); }
            catch (Exception e) { return new Taken { Who = "?", Status = "refused", Reason = "it could not be read (" + e.Message.TrimEnd('.') + ")" }; }
        }

        private Taken TakeOne(JToken word, double hours, string load, string campaign, int poke, Func<string, BattleWordWho> who)
        {
            if (!(word is JObject o)) return Refuse("?", "write each word as an object, for example {\"for\": \"realm\", \"say\": \"Take the bridge.\"}");
            JToken Part(string name) => o[name] is JToken t && t.Type != JTokenType.Null ? t : null;

            // whom it is for
            string written = TextOf(Part("for"))?.Trim(), id = written?.Trim('[', ']').Trim();
            if (string.IsNullOrEmpty(id)) id = null;
            bool realm = string.Equals(id, BattleWord.Realm, StringComparison.OrdinalIgnoreCase);
            BattleWordWho known = id == null || realm || who == null ? null : who(id);
            if (known != null && string.IsNullOrEmpty(known.Id)) known = null;
            string key = realm ? BattleWord.Realm : known?.Id ?? id, called = id == null ? "?" : realm ? BattleWord.Who(BattleWord.Realm, null, null) : known != null ? BattleWord.Who(known.Kind, known.Id, known.Name) : written;
            IReadOnlyList<BattleWord> now = Standing(hours);
            BattleWord old = key == null ? null : now.FirstOrDefault(w => Is(w.For, key));
            string missing = id == null ? "\"for\" is missing: write \"realm\", the id of a lord of yours, or the id of a castle, a town, a village or a spot [pX_Y]" : null;

            if (True(Part("end")) == true)
            {
                if (missing != null) return Refuse(called, missing);
                old = old ?? now.FirstOrDefault(w => Is(w.For, id));   // it stands under an id that somebody else has by now
                if (old == null) return Refuse(called, !realm && who == null ? NoHourYet : "no word of yours is in force for " + called);
                _words = now.Where(w => !ReferenceEquals(w, old)).ToArray();
                return new Taken { Who = called, Status = "ended", Reason = "ended, as you asked" };
            }

            // every fault is named, in this order
            var faults = new List<string>();
            if (missing != null) faults.Add(missing);
            else if (!realm && known == null) faults.Add(who == null ? NoHourYet : "\"for\": " + written + " is no lord of yours and no castle, town, village or spot your realm knows");

            JToken sayPart = Part("say"), menPart = Part("losses_men"), sharePart = Part("losses_percent"), costsPart = Part("at_all_costs"), untilPart = Part("until");
            string say = null, cut = null;
            bool wrong = false;   // one of the four that say something
            void Fault(string words) { faults.Add(words); wrong = true; }
            if (sayPart != null)
            {
                string text = TextOf(sayPart);
                if (text == null) Fault("\"say\" must be text");
                else
                {
                    say = Breaks.Replace(text, " ").Trim();
                    // one that is too long is cut, and both read where (battle-word.limits; until Jan 1, 2027 it was refused, and the commander had no word at all)
                    if (say.Length > Longest)
                    {
                        cut = ". \"say\" had " + Text.N(say.Length) + " characters, and " + Text.N(Longest) + " are the most: it was cut where \"" + CutMark.Trim() + "\" stands";
                        say = CutTo(say, Longest);
                    }
                    if (say.Length == 0) { say = null; sayPart = null; }
                }
            }
            double men = Number(menPart), share = Number(sharePart), until = Number(untilPart);
            if (menPart != null && !(men >= 1 && men <= int.MaxValue && men == Math.Floor(men))) Fault("\"losses_men\" must be a whole number, 1 or more");
            if (sharePart != null && !(share >= 1 && share <= 99)) Fault("\"losses_percent\" must be a number from 1 to 99");
            bool? costs = costsPart == null ? false : True(costsPart);
            if (costs == null) Fault("\"at_all_costs\" must be true or false");
            if (costs == true && (menPart != null || sharePart != null)) Fault("\"at_all_costs\" and losses don't go together: give one of them");
            if (untilPart != null && !(until > 0 && until < BattleWord.LastHour)) faults.Add("\"until\" must be a number of hours from now, above 0");
            if (!wrong && sayPart == null && menPart == null && sharePart == null && costs != true) faults.Add("it says nothing: give \"say\", \"losses_men\", \"losses_percent\" or \"at_all_costs\"");
            if (id != null && old == null && now.Count >= Most) faults.Add(Most + " words of yours are in force, and that is the most: end one first (\"end\": true)");
            if (faults.Count > 0) return Refuse(called, string.Join("; ", faults));

            var w = new BattleWord
            {
                For = key, Kind = realm ? BattleWord.Realm : known.Kind == BattleWord.Lord ? BattleWord.Lord : BattleWord.Place, Name = realm ? null : known.Name, X = known?.X, Y = known?.Y,
                Say = say, LossesMen = menPart == null ? (int?)null : (int)men, LossesPercent = sharePart == null ? (double?)null : share, AtAllCosts = costs == true,
                Until = untilPart == null ? (double?)null : hours + until, Hours = hours, Load = load, Campaign = campaign, Poke = poke
            };
            BattleWord[] stand = now.Where(x => !ReferenceEquals(x, old)).Concat(new[] { w }).ToArray();
            _words = stand;
            string reason = BattleWord.Stands(w) + cut;
            List<string> unknown = o.Properties().Where(p => p.Value.Type != JTokenType.Null && (!Parts.Contains(p.Name) || p.Name == "end" && True(p.Value) == null)).Select(p => "\"" + p.Name + "\"").ToList();
            if (unknown.Count > 0) reason += ". Nobody knows these parts, and they are left out: " + string.Join(", ", unknown);
            if (stand.Select(x => x.Kind).Distinct().Count() > 1) reason += ". " + Order;
            return new Taken { Who = called, Status = old != null ? "changed" : "kept", Reason = reason, Kind = w.Kind, For = w.For };
        }

        private const string CutMark = " (cut here)";

        /// <summary>The text cut at the last space at which it still fits with the mark behind it; without a space in the last half of that, right there.</summary>
        private static string CutTo(string text, int most)
        {
            int room = most - CutMark.Length, at = text.LastIndexOf(' ', room);
            if (at < room / 2) at = char.IsHighSurrogate(text[room - 1]) ? room - 1 : room;
            return text.Substring(0, at).TrimEnd() + CutMark;
        }

        /// <summary>
        /// For the answer to a word that was kept or changed (battle-word.moves-nobody): which lords of the realm are under orders against me just then, by their names; null for none. What is, and never what
        /// to do about it. him: my name.
        /// </summary>
        internal static string UnderOrders(string him, IEnumerable<BattleWordOrder> lords)
        {
            List<string> l = (lords ?? Enumerable.Empty<BattleWordOrder>()).Where(x => x?.Lord != null).OrderBy(x => x.Name ?? x.Lord, StringComparer.Ordinal).ThenBy(x => x.Lord, StringComparer.Ordinal)
                .Select(x => BattleWord.Who(BattleWord.Lord, x.Lord, x.Name) + " (" + x.Do + (double.IsNaN(x.Until) ? "" : ", resting until " + BattleWord.Date(x.Until)) + ")").ToList();
            return l.Count == 0 ? null : "A word moves nobody on the map. Under orders against " + him + " now: " + string.Join(", ", l);
        }

        private static readonly HashSet<string> Parts = new HashSet<string>(StringComparer.Ordinal) { "for", "say", "losses_men", "losses_percent", "at_all_costs", "until", "end" };
        /// <summary>A line break of any kind is one space: the receipts are read line by line.</summary>
        private static readonly Regex Breaks = new Regex("\r\n|[\r\n\u0085\u2028\u2029]", RegexOptions.Compiled);

        private static Taken Refuse(string who, string why) => new Taken { Who = who, Status = "refused", Reason = why };
        private static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>A text; null for anything else. One that looks like a time is a text too, whatever the reader made of it.</summary>
        private static string TextOf(JToken t) => t == null ? null : t.Type == JTokenType.String ? (string)t : t.Type == JTokenType.Date ? Convert.ToString(((JValue)t).Value, CultureInfo.InvariantCulture) : null;

        /// <summary>true or false, also in quotes; null for anything else.</summary>
        private static bool? True(JToken t)
        {
            if (t == null) return false;
            if (t.Type == JTokenType.Boolean) return (bool)t;
            string s = TextOf(t)?.Trim();
            return Is(s, "true") ? true : Is(s, "false") ? false : (bool?)null;
        }

        /// <summary>A number, also in quotes; else NaN.</summary>
        private static double Number(JToken t)
        {
            if (t == null) return double.NaN;
            if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) { try { return (double)t; } catch (Exception) { return double.NaN; } }
            return t.Type == JTokenType.String && double.TryParse(((string)t).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : double.NaN;
        }

        // ---------- kept with the save ----------

        /// <summary>The words in force at the save's hour, for its orders file; empty for none. Any thread.</summary>
        internal JArray Export(double hours)
        {
            var a = new JArray();
            foreach (BattleWord w in Standing(hours))
            {
                var o = new JObject { ["for"] = w.For, ["kind"] = w.Kind };
                if (w.Name != null) o["name"] = w.Name;
                if (w.X.HasValue) o["x"] = Whole(w.X.Value);
                if (w.Y.HasValue) o["y"] = Whole(w.Y.Value);
                if (w.Say != null) o["say"] = w.Say;
                if (w.LossesMen.HasValue) o["losses_men"] = w.LossesMen.Value;
                if (w.LossesPercent.HasValue) o["losses_percent"] = Whole(w.LossesPercent.Value);
                if (w.AtAllCosts) o["at_all_costs"] = true;
                if (w.Until.HasValue) o["until"] = w.Until.Value;
                o["hours"] = w.Hours;
                if (w.Load != null) o["load"] = w.Load;
                if (w.Campaign != null) o["campaign"] = w.Campaign;
                o["poke"] = w.Poke;
                a.Add(o);
            }
            return a;
        }

        private static JToken Whole(double v) => v == Math.Floor(v) && Math.Abs(v) < 1e15 ? new JValue((long)v) : new JValue(v);

        /// <summary>The words of a save that is loaded take the place of all others; null: none. One that can't be read, or was given in another campaign, is passed over.</summary>
        internal void Import(JArray kept, string campaign)
        {
            var l = new List<BattleWord>();
            foreach (JToken t in kept ?? new JArray())
            {
                BattleWord w = null;
                try { w = Read(t as JObject, campaign); }
                catch (Exception e) when (e is FormatException || e is InvalidCastException || e is OverflowException || e is ArgumentException) { }
                if (w == null) continue;
                l.RemoveAll(x => Is(x.For, w.For));
                if (l.Count < Most) l.Add(w);
            }
            _words = l.ToArray();
        }

        private static BattleWord Read(JObject o, string campaign)
        {
            JToken Part(string name) => o[name] is JToken t && t.Type != JTokenType.Null ? t : null;
            string id = TextOf(o == null ? null : Part("for")), kind = TextOf(o == null ? null : Part("kind")), of = TextOf(o == null ? null : Part("campaign"));
            if (string.IsNullOrWhiteSpace(id) || kind != BattleWord.Realm && kind != BattleWord.Lord && kind != BattleWord.Place || of != null && of != campaign) return null;
            double hours = Number(Part("hours")), men = Number(Part("losses_men")), share = Number(Part("losses_percent")), until = Number(Part("until")), x = Number(Part("x")), y = Number(Part("y")), poke = Number(Part("poke"));
            bool? costs = True(Part("at_all_costs"));
            string say = TextOf(Part("say"));
            // half a word can mean the opposite of the whole one: with one part that isn't readable all of it is passed over
            if (double.IsNaN(hours) || costs == null || Part("say") != null && string.IsNullOrWhiteSpace(say) || Part("losses_men") != null && !(men >= 1 && men <= int.MaxValue) || Part("losses_percent") != null && !(share >= 1 && share <= 99)
                || Part("until") != null && double.IsNaN(until) || costs == true && (Part("losses_men") != null || Part("losses_percent") != null)) return null;
            if (say == null && costs == false && Part("losses_men") == null && Part("losses_percent") == null) return null;
            return new BattleWord
            {
                For = kind == BattleWord.Realm ? BattleWord.Realm : id, Kind = kind, Name = kind == BattleWord.Realm ? null : TextOf(Part("name")), X = double.IsNaN(x) ? (double?)null : x, Y = double.IsNaN(y) ? (double?)null : y,
                Say = say, LossesMen = Part("losses_men") == null ? (int?)null : (int)men, LossesPercent = Part("losses_percent") == null ? (double?)null : share, AtAllCosts = costs == true,
                Until = Part("until") == null ? (double?)null : until, Hours = hours, Load = TextOf(Part("load")), Campaign = of ?? campaign, Poke = double.IsNaN(poke) ? -1 : (int)poke
            };
        }

        // ---------- the page ----------

        /// <summary>The page the game keeps of them for the realm's agent (battle-word.page); null when none stands.</summary>
        internal string Page(double hours)
        {
            IReadOnlyList<BattleWord> now = Standing(hours);
            if (now.Count == 0) return null;
            var sb = new StringBuilder("YOUR WORDS TO THE COMMANDER WHO LEADS YOUR ARMIES AGAINST THE HUMAN PLAYER (" + now.Count + " of " + Most + ")");
            foreach (BattleWord w in now.OrderBy(w => w.Kind == BattleWord.Lord ? 0 : w.Kind == BattleWord.Place ? 1 : 2).ThenBy(w => w.Hours))
                sb.Append("\n- ").Append(BattleWord.Who(w)).Append(": ").Append(BattleWord.Stands(w)).Append(". Given ").Append(BattleWord.Date(w.Hours)).Append('.');
            return sb.ToString();
        }
    }
}
