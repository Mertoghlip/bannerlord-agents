using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>Whether an order out of a task may be given; if so, as it is given, with the card's limit in it.</summary>
    internal sealed class FrontVerdict
    {
        public bool Allowed;
        public string Why;
        /// <summary>The order with the card's limit in it and with ids for the names it used. It stands here for one that isn't allowed too, as it would be given on my yes.</summary>
        public JObject Order;
    }

    /// <summary>
    /// The lords whom the orders of one answer have sent away from their guard. The orders of an answer are judged one after the other, and the game may not have moved anybody yet: make a new one for
    /// each answer and hand it to Judge with every order of it. Judge notes in it what it allows. A lord whom the game no longer counts as a guard (FrontWorld.GuardOf) isn't counted twice.
    /// </summary>
    internal sealed class FrontSent
    {
        internal readonly HashSet<string> Lords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// What a task may do without asking me (unit front-card). An order is looked at whole, with all that is to come after it (then): the door gives those later ones without asking here again. Whatever
    /// these rules don't know isn't allowed. That costs me a proposal to read; the other way round it could cost me a front.
    /// </summary>
    internal static class FrontRules
    {
        /// <summary>The setting lieutenant.task-around (10 to 150), in map units: how far from a place of its card a task's area reaches.</summary>
        internal static double Around = 45;
        private const string PullBack = "pull_back", GiveUp = "give_up_odds";

        private static HashSet<string> Set(params string[] words) => new HashSet<string>(words, StringComparer.Ordinal);

        // the orders of the library that a task may give: moves, guards, attacks, a lord's own recruiting, food, selling, and an army under one of its lords
        private static readonly HashSet<string> Ours = Set("goto", "patrol", "follow", "hold", "leave", "watch", "shadow", "reserve", "screen", "defend", "garrison", "rest", "besiege", "relieve", "engage", "hunt",
                                                           "harass", "raid", "recruit", "supply", "sell", "gather", "join");
        // those about the army a lord leads or the numbers of the order he holds: they send him nowhere
        private static readonly HashSet<string> Still = Set("add", "release", "disband", "boost", "adjust");
        // their lords are ordered too, not only waited for
        private static readonly HashSet<string> Calls = Set("gather", "add");
        // a guard who gets one of these for the place he guards stays there
        private static readonly HashSet<string> Stays = Set("defend", "garrison", "goto", "rest", "sell", "gather", "relieve");
        // he goes inside: how one pulls back
        private static readonly HashSet<string> Inside = Set("goto", "garrison", "rest");

        // the orders that carry the card's limit (lieutenant.task-limit-in-orders), and the option each has for it (contract safer-orders). An attack has no pull_back but an option of its own for the
        // same: how many times his side the enemies may be before he gives it up. The door refuses an order with an option it doesn't have.
        private static readonly Dictionary<string, string> LimitIn = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["besiege"] = PullBack, ["relieve"] = PullBack, ["gather"] = PullBack, ["engage"] = GiveUp, ["hunt"] = "bigger_ratio", ["raid"] = "avoid_ratio", ["harass"] = "withdraw_at"
        };

        /// <summary>What no task may do (lieutenant.task-never), and an order that lets a lord go; null for any other.</summary>
        private static string Never(string verb, JObject o)
        {
            switch (verb)
            {
                case "gift": return "a task moves no gold";
                case "grain": return "a task moves no grain from one lord to another";
                case "wages": return "a task doesn't change what a lord may pay in wages";
                case "my_army": return "a task calls no lord into your army";
                case "projects": return "a task doesn't touch buildings";
                case "party_ai": return "a task changes nothing in Party AI Controls";
                case "release" when FrontCard.Listed(o["lords"]).Count > 0: return null;
                case "free":
                case "release": return "a task hands no lord back to the game's own AI";
                default: return verb.StartsWith("garrison_", StringComparison.Ordinal) ? "a task doesn't touch garrisons and their plans" : null;
            }
        }

        public static FrontVerdict Judge(JObject order, FrontCard card, FrontWorld w) => Judge(order, card, w, null);

        /// <summary>The same for one of several orders of an answer: sent holds whom those before it have sent away (FrontSent).</summary>
        public static FrontVerdict Judge(JObject order, FrontCard card, FrontWorld w, FrontSent sent)
        {
            if (order == null) return new FrontVerdict { Why = "there is no order to read" };
            if (card == null) return new FrontVerdict { Why = "no task runs", Order = (JObject)order.DeepClone() };
            var look = new Look(card, w ?? new FrontWorld(), sent);
            var v = new FrontVerdict { Order = (JObject)order.DeepClone() };
            look.Limits(v.Order);
            v.Why = look.Whole(v.Order);
            v.Allowed = v.Why == null;
            return v;
        }

        /// <summary>Is that spot in the area of the task (lieutenant.task-area)?</summary>
        public static bool InArea(FrontCard card, FrontWorld w, double[] at)
            => at != null && at.Length > 1 && All(card).Any(p => w.PlaceAt(p) is double[] c && c.Length > 1 && Apart(at, c) <= Around);

        private static IEnumerable<string> All(FrontCard card) => card.Hold.Concat(card.Take).Concat(card.Places);

        private static double Apart(double[] a, double[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));

        private static bool Same(string a, string b) => a != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static string Verb(JObject o) => (LieutenantWords.VerbOf(o) ?? "").Trim().ToLowerInvariant();

        /// <summary>Every order from this one on: its next ones to any depth, those in a list too, though the door leaves a list out.</summary>
        private static IEnumerable<JObject> Chain(JObject o)
        {
            var open = new Stack<JObject>();
            open.Push(o);
            while (open.Count > 0)
            {
                JObject at = open.Pop();
                yield return at;
                if (at["then"] is JObject next) open.Push(next);
                else if (at["then"] is JArray list) foreach (JObject x in list.OfType<JObject>()) open.Push(x);
            }
        }

        // ---------- an order's numbers: at its top, or under "settings"; the letters' case says nothing, and the top wins (AgentChannel.OrderFrom) ----------

        private static IEnumerable<JProperty> Written(JObject o, string name)
            => ((o["settings"] as JObject)?.Properties() ?? Enumerable.Empty<JProperty>()).Concat(o.Properties()).Where(p => Same(p.Name, name));

        private static double? Number(JObject o, string name) => Written(o, name).Select(p => FrontCard.Number(p.Value)).LastOrDefault(d => d != null);

        /// <summary>The number that counts from now on, where the one that counted stood; the others of that name go.</summary>
        private static void Put(JObject o, string name, double value)
        {
            List<JProperty> had = Written(o, name).ToList();
            foreach (JProperty p in had.Take(had.Count - 1)) p.Remove();
            if (had.Count == 0) o[name] = value; else had[had.Count - 1].Value = value;
        }

        /// <summary>One order looked at by one card.</summary>
        private sealed class Look
        {
            private readonly FrontCard _card;
            private readonly FrontWorld _w;
            private readonly FrontSent _sent;
            private readonly double _limit;
            // who is sent away from his guard by the order, and from where; and who gets one that keeps him there
            private readonly Dictionary<string, string> _leaves = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> _kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public Look(FrontCard card, FrontWorld w, FrontSent sent)
            {
                _card = card;
                _w = w;
                _sent = sent;
                _limit = card.PullBack > 0 && !double.IsInfinity(card.PullBack) ? card.PullBack : FrontCard.PullBackUsual;
            }

            private string Task => string.IsNullOrEmpty(_card.Name) ? "the task" : "\"" + _card.Name + "\"";

            // ---------- the limit (lieutenant.task-limit-in-orders) ----------

            /// <summary>The definition the door would carry the order out by: the very tool it names, ours, or one my lieutenant wrote; null for none.</summary>
            private ToolDef Definition(JObject o)
            {
                string verb = Verb(o);
                if (verb.Length == 0 || Still.Contains(verb) || Never(verb, o) != null) return null;
                ToolDef d = (o["tool_hash"] is JValue h && h.Type == JTokenType.String ? OwnLibrary.ByHash((string)h) : null) ?? (Ours.Contains(verb) ? Library.Get(verb) : _w.OwnOrder?.Invoke(verb));
                return d != null && d.Valid ? d : null;
            }

            private static bool Moves(ToolDef d, string verb) => d.States.Values.Any(s => s.Do?.Verb == verb);

            /// <summary>Does an order my lieutenant wrote itself besiege or attack? When it besieges or raids, or is aimed at an enemy and attacks. A guard who strikes at who comes near isn't an attack, as with ours.</summary>
            private static bool Attacks(ToolDef d) => Moves(d, "besiege") || Moves(d, "raid") || (d.Target == "enemy_lord" && Moves(d, "engage"));

            /// <summary>Under which option an order carries the limit; null when it needs none, or has none (one my lieutenant wrote).</summary>
            private static string Option(ToolDef d)
                => d == null ? null : !d.Own ? (LimitIn.TryGetValue(d.Name, out string o) ? o : null) : !Attacks(d) ? null : new[] { PullBack, GiveUp }.FirstOrDefault(d.Settings.ContainsKey);

            /// <summary>
            /// The card's limit in every order that carries one, next ones too. A stricter one stays. 0 means never there, so it is looser than any. A pull_back in an order that has another option for it is
            /// taken for that one. New numbers for an order under way (adjust) can't loosen it either; which order he holds isn't known here, so each of these options is looked at.
            /// </summary>
            public void Limits(JObject order)
            {
                foreach (JObject o in Chain(order))
                {
                    string option = Option(Definition(o));
                    if (option != null)
                    {
                        double? named = Stricter(Number(o, option), option == PullBack ? null : Number(o, PullBack));
                        if (option != PullBack) foreach (JProperty p in Written(o, PullBack).ToList()) p.Remove();
                        Put(o, option, Math.Min(named ?? _limit, _limit));
                    }
                    else if (Verb(o) == "adjust")
                        foreach (string name in LimitIn.Values.Distinct())
                            if (Written(o, name).Any()) Put(o, name, Math.Min(Stricter(Number(o, name), null) ?? _limit, _limit));
                }
            }

            private static double? Stricter(double? a, double? b) => !(a > 0) ? (b > 0 ? b : null) : !(b > 0) ? a : Math.Min(a.Value, b.Value);

            // ---------- may it be given? ----------

            /// <summary>Why the order isn't allowed; null when it is, and then whom it sends away is noted.</summary>
            public string Whole(JObject order)
            {
                string why = From(order, null, new List<string>(), null, false) ?? Guards();
                if (why != null || _sent == null) return why;
                _sent.Lords.ExceptWith(_kept);
                _sent.Lords.UnionWith(_leaves.Keys);
                return null;
            }

            /// <summary>An order and all after it. lord: whose the one before was; army: who marches with him since; from: where that one left him.</summary>
            private string From(JObject o, string lord, List<string> army, double[] from, bool next)
            {
                for (; o != null; next = true)
                {
                    string why = One(o, ref lord, army, ref from);
                    if (why != null) return next ? "what is to come next: " + why : why;
                    if (o["then"] is JArray list)
                        foreach (JObject x in list.OfType<JObject>())
                            if ((why = From(x, lord, army.ToList(), from, true)) != null) return why;
                    o = o["then"] as JObject;
                }
                return null;
            }

            private string One(JObject o, ref string lord, List<string> army, ref double[] from)
            {
                string verb = Verb(o);
                if (verb.Length == 0) return "it doesn't say what to do";
                if (Never(verb, o) is string never) return never;
                ToolDef d = Definition(o);
                if (d == null && !Still.Contains(verb)) return "a task has no order called \"" + verb.Replace('_', ' ') + "\"";

                // whom (lieutenant.task-whom)
                if (o["lord"] != null && o["lord"].Type != JTokenType.Null)
                {
                    List<string> one = Named(o["lord"]);
                    if (one.Count != 1) return "it names no lord";
                    string his = Lord(one[0], out string no);
                    if (no != null) return no;
                    if (!Same(his, lord)) army.Clear();
                    lord = his;
                    o["lord"] = his;
                }
                if (lord == null) return "it names no lord";
                if (!_w.LeadsNow(lord)) return _w.Called(lord) + " leads no party now";
                var with = new List<string>();
                foreach (string x in FrontCard.Listed(o["lords"]))
                {
                    string id = Lord(x, out string no);
                    if (no != null) return no;
                    with.Add(id);
                }
                if (with.Count > 0) o["lords"] = new JArray(with);

                // where to (lieutenant.task-where, lieutenant.task-sieges): "at" stands for "target" where an order takes the one and names only the other
                bool Empty(string field) => Named(o[field]).Count == 0;
                bool noAt = Empty("at") && Empty("place");
                string at = null;
                foreach (string key in new[] { "at", "place", "target" })
                {
                    List<string> words = Named(o[key]);
                    if (words.Count == 0) continue;
                    string kind = key == "target" ? d?.Target ?? (noAt ? d?.At : null) : d?.At ?? (Empty("target") ? d?.Target : null);
                    for (int i = 0; i < words.Count; i++)
                    {
                        string id = words[i], no = ToolDef.TargetKinds.Contains(kind) ? Whom(ref id, kind) : kind != null ? Place(ref id, Inside.Contains(verb) ? from ?? _w.LordAt(lord) : null) : Anything(ref id);
                        if (no != null) return no;
                        if (kind != null && !ToolDef.TargetKinds.Contains(kind)) at = at ?? id;
                        words[i] = id;
                    }
                    o[key] = words.Count == 1 ? (JToken)words[0] : new JArray(words);
                }
                List<string> places = FrontCard.Listed(o["places"]);
                for (int i = 0; i < places.Count; i++)
                {
                    string id = places[i], no = Place(ref id, null);
                    if (no != null) return no;
                    places[i] = id;
                }
                if (places.Count > 0) o["places"] = new JArray(places);
                if (Besieges(d, at) is string siege) return siege;
                if (verb == "raid" && Number(o, "reach_hours") > 0) return "after that village he would raid others within " + Number(o, "reach_hours").Value.ToString("0.#", Text.Inv) + " hours of march, inside the area or not";
                if (d != null && d.Own && Attacks(d) && Option(d) == null) return "\"" + d.Name + "\" attacks and has no limit for pulling back";

                // whom it takes from his guard
                IEnumerable<string> moved = (Still.Contains(verb) ? new List<string>() : army.Concat(new[] { lord })).Concat(Calls.Contains(verb) ? with : new List<string>());
                bool stays = d != null && (d.Own ? !Attacks(d) : Stays.Contains(verb));
                foreach (string m in moved.Distinct(StringComparer.OrdinalIgnoreCase).ToList())
                    if (_w.GuardOf(m) is string p && FrontCard.In(_card.Hold, p))
                        if (stays && Same(at, p)) _kept.Add(m); else _leaves[m] = p;
                if (Calls.Contains(verb)) army.AddRange(with);
                if (at != null) from = Spot(at) ?? _w.PlaceAt(at) ?? from;
                return null;
            }

            /// <summary>What a field holds that takes one name: a word with a comma in it is one word there. The door takes the first of a list, and all of it is looked at.</summary>
            private static List<string> Named(JToken t) => t is JValue v ? new[] { FrontCard.Clean(v.ToString(Text.Inv)) }.Where(x => x.Length > 0).ToList() : FrontCard.Listed(t);

            /// <summary>In a task only what its card says may be taken is besieged. One my lieutenant wrote has to besiege the place the order names, not one it finds by itself.</summary>
            private string Besieges(ToolDef d, string at)
            {
                if (d == null || !Moves(d, "besiege")) return null;
                if (d.States.Values.Any(s => s.Do?.Verb == "besiege" && s.Do.ArgText != "at")) return "\"" + d.Name + "\" finds by itself what it besieges";
                return at == null ? "it doesn't say which place to besiege" : FrontCard.In(_card.Take, at) ? null : "the card of " + Task + " doesn't say that " + _w.Called(at) + " may be taken";
            }

            /// <summary>lieutenant.task-keeps-places: would too few stay in a place the card holds, while a host stands near it?</summary>
            private string Guards()
            {
                foreach (string p in _leaves.Values.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (_card.Stay <= 0 || !_w.HostNear(p)) continue;
                    var gone = new HashSet<string>(_leaves.Where(k => Same(k.Value, p)).Select(k => k.Key), StringComparer.OrdinalIgnoreCase);
                    if (_sent != null) gone.UnionWith(_sent.Lords.Where(l => Same(_w.GuardOf(l), p)));
                    int left = Math.Max(0, _w.Guarding(p) - gone.Count);
                    if (left < _card.Stay)
                        return (left == 0 ? "no lord" : left == 1 ? "only one lord" : "only " + left + " lords") + " would be left to guard " + _w.Called(p) + ", with an enemy host within a day's march; the card says " + _card.Stay;
                }
                return null;
            }

            // ---------- whom and what the words of an order mean ----------

            /// <summary>The one of these ids that is meant: by itself or by the name I read. Null when none is, or two have that name.</summary>
            private string Meant(IEnumerable<string> ids, string word)
            {
                List<string> all = ids.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (all.FirstOrDefault(x => Same(x, word)) is string id) return id;
                string plain = Text.Plain(word);
                List<string> named = all.Where(x => Text.Plain(_w.Called(x)) == plain).ToList();
                return named.Count == 1 ? named[0] : null;
            }

            /// <summary>A lord on the card, by his id, his name or his party's id (the lord's with "_party" behind it).</summary>
            private string Lord(string word, out string no)
            {
                int party = word.IndexOf("_party", StringComparison.OrdinalIgnoreCase);
                string id = Meant(_card.Lords, word) ?? (party > 0 ? Meant(_card.Lords, word.Substring(0, party)) : null);
                if (Same(id ?? word, _w.Player) || (_w.Player != null && Text.Plain(word) == Text.Plain(_w.Called(_w.Player)))) no = "your own party takes no part in a task";
                else if (id == null) no = _w.Called(word) + " isn't on the card of " + Task;
                else if (!_card.ClanLords && _w.ClanLords != null && FrontCard.In(_w.ClanLords, id)) no = _w.Called(id) + " is of your own clan, and the card doesn't say that your clan's lords may be used";
                else no = null;
                return id;
            }

            private static double[] Spot(string word) => Spots.TryParse(word, out float x, out float y) ? new double[] { x, y } : null;

            /// <summary>A place or spot inside the area. from: where a lord stands who would go inside; the castle or town of ours nearest to there is allowed wherever it is.</summary>
            private string Place(ref string word, double[] from)
            {
                if (Spot(word) is double[] spot) return InArea(_card, _w, spot) ? null : "the spot " + word + Outside;
                if (Meant(All(_card), word) is string id) { word = id; return null; }
                double[] at = _w.PlaceAt(word);
                if (at == null && !_w.IsPlace(word)) return "nobody knows a place called " + word;
                if (InArea(_card, _w, at) || Refuge(word, at, from)) return null;
                return _w.Called(word) + Outside;
            }

            private string Outside => " lies outside the area of " + Task;

            private bool Refuge(string place, double[] at, double[] from)
            {
                if (from == null || !_w.Ours(place)) return false;
                if (_w.NearestOurs != null) return Same(_w.NearestOurs(from), place);
                // nobody says which is the nearest: then it has to be nearer than all of ours on the card, and a village has no walls
                List<string> ours = All(_card).Where(p => !IsVillage(p) && _w.Ours(p)).ToList();
                return at != null && !IsVillage(place) && ours.Count > 0 && ours.All(p => _w.PlaceAt(p) is double[] c && Apart(from, c) > Apart(from, at));
            }

            private static bool IsVillage(string id) => id.IndexOf("village", StringComparison.OrdinalIgnoreCase) >= 0;

            /// <summary>An enemy inside the area, or a lord on the card: with another he could be led anywhere.</summary>
            private string Whom(ref string word, string kind)
            {
                if (kind == "own_lord")
                {
                    string id = Lord(word, out string no);
                    if (no == null) word = id;
                    return no;
                }
                double[] at = _w.PartyAt(word) ?? _w.LordAt(word) ?? _w.PlaceAt(word);   // a bandits' hideout is a place that is attacked
                return at == null ? "nobody knows where " + _w.Called(word) + " is" : InArea(_card, _w, at) ? null : _w.Called(word) + " is outside the area of " + Task;
            }

            /// <summary>Something named where this order has no use for it: weighed as whatever it is.</summary>
            private string Anything(ref string word)
            {
                if (Spot(word) != null || Meant(All(_card), word) != null) return Place(ref word, null);
                string id = Lord(word, out string no);
                if (no == null) { word = id; return null; }
                if (id != null || Same(word, _w.Player)) return no;
                return _w.IsPlace(word) ? Place(ref word, null) : _w.IsLord(word) ? no : Whom(ref word, null);
            }
        }
    }
}
