using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The card of a front or task I hand to my lieutenant (unit front-card, Dec 30): how it is read, begins, changes and ends, and which orders it lets through. Written from the entries
        /// lieutenant.task* of that unit and the contract handed-over, section 1. What matters most: nothing the card doesn't allow gets through, however it is written. The front is made up
        /// here, and what a card allows is worked out here once more (Chance), from the card and the map alone.
        /// </summary>
        private static void FrontCardUnitTests(string root) => new FrontCardUnitChecks().Run();

        /// <summary>"SmokeTest --front-card [words]": these checks alone, in seconds; with words, only the parts whose name holds one of them ("whom", "then", "chance", ...).</summary>
        private static int FrontCardUnitAlone(string[] args)
        {
            new FrontCardUnitChecks { Only = args.Skip(1).ToArray() }.Run();
            Console.WriteLine(_failures == 0 ? "\nALL OF THESE CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }

        private sealed class FrontCardUnitChecks
        {
            /// <summary>Only the parts whose name holds one of these words; none: all.</summary>
            public string[] Only = new string[0];

            public void Run()
            {
                Part("a card read", CardRead);
                Part("what is left out", LeftOut);
                Part("wrong kinds", WrongKinds);
                Part("limits of a card", CardLimits);
                Part("lords and places of a card", CardIds);
                Part("me and my clan on a card", CardMine);
                Part("the words of a card", CardWords);
                Part("the same card", CardSame);
                Part("what is given", WhatIsGiven);
                Part("whom", Whom);
                Part("where", Where);
                Part("the edge of the area", Edge);
                Part("the area asked for by itself", Area);
                Part("sieges", Sieges);
                Part("a retreat out of the area", Retreats);
                Part("what no task may do", Never);
                Part("orders nobody knows", Unknown);
                Part("armies, options and reach", ArmiesAndReach);
                Part("then", Then);
                Part("written another way", OtherWays);
                Part("the limit for pulling back", Limits);
                Part("the limit for striking", Strikes);
                Part("what an order costs my clan", Costs);
                Part("an order under a card that changed", CardChanged);
                Part("places kept", Kept);
                Part("one answer together", Together);
                Part("a task begins", Begins);
                Part("a card that differs", Differs);
                Part("a card I hadn't seen", Unseen);
                Part("one more task", OneMore);
                Part("a change", Changes);
                Part("lords who leave", Leavers);
                Part("a lord I order away from a card that waits", OrderedAway);
                Part("a load", Loads);
                Part("another Windows language", OtherLanguage);
                Part("names in the place of ids", ByNames);
                // once more in a world that knows every place and lord however they are written, as the game's does; so far a word stood for itself
                Finds = true;
                try
                {
                    Part("a card read, every name known", CardRead);
                    Part("lords and places of a card, every name known", CardIds);
                    Part("what is given, every name known", WhatIsGiven);
                    Part("whom, every name known", Whom);
                    Part("where, every name known", Where);
                    Part("the edge of the area, every name known", Edge);
                    Part("sieges, every name known", Sieges);
                    Part("a retreat out of the area, every name known", Retreats);
                    Part("what no task may do, every name known", Never);
                    Part("orders nobody knows, every name known", Unknown);
                    Part("armies, options and reach, every name known", ArmiesAndReach);
                    Part("then, every name known", Then);
                    Part("places kept, every name known", Kept);
                    Part("a change, every name known", Changes);
                }
                finally { Finds = false; }
                Part("cards by chance", ChanceCards);
                Part("orders by chance", ChanceOrders);
                Part("places kept, by chance", ChanceKept);
                Part("books by chance", ChanceBooks);
            }

            /// <summary>The fronts made now know every name (FrontWorld.Id); said after each check then.</summary>
            private static bool Finds;
            private static void Check(bool ok, string what) => Program.Check(ok, Finds ? what + " [every name known]" : what);

            private void Part(string name, Action a)
            {
                if (Only.Length > 0 && !Only.Any(name.Contains)) return;
                var clock = Stopwatch.StartNew();
                try { a(); }
                catch (Exception e) { Check(false, "contract 1, " + name + ": ended early: " + e); }
                Console.WriteLine("  (" + name + ": " + clock.ElapsedMilliseconds + " ms)");
            }

            // ---------- a made-up front ----------

            private const string Me = "main_hero";
            /// <summary>What the settings say where a card is silent (lieutenant.task-pulls-back, .task-report-days, .task-around, .task-stays-behind).</summary>
            private const double PullBack = 0.75, ReportDays = 3, Around = 45;
            private const int Stay = 3;

            /// <summary>FrontWorld.Influence, reached by its name, so that this file builds where it isn't yet; null then, and what goes with it isn't checked.</summary>
            private static readonly MemberInfo Influence = typeof(FrontWorld).GetMember("Influence", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).FirstOrDefault();

            /// <summary>What the game would know of the front: who is a lord of mine, where everything stands, who guards what. The rules see it only through World.</summary>
            private sealed class Land
            {
                public readonly HashSet<string> Realm = new HashSet<string>(), Leads = new HashSet<string>(), Clan = new HashSet<string>(), Ours = new HashSet<string>(), Hosts = new HashSet<string>();
                /// <summary>Every place, lord and party, with where it stands (null: nobody can say).</summary>
                public readonly Dictionary<string, double[]> Places = new Dictionary<string, double[]>(), Lords = new Dictionary<string, double[]>(), Parties = new Dictionary<string, double[]>();
                public readonly Dictionary<string, string> Names = new Dictionary<string, string>(), Guards = new Dictionary<string, string>();
                /// <summary>The armies there are, each with its leader first.</summary>
                public readonly List<string[]> Armies = new List<string[]>();
                /// <summary>The game finds an id whatever its letters, with brackets round it or by its name (FrontWorld.Id is set then). The rules must hold with a world that does so and with one in which a word stands for itself.</summary>
                public bool Loose;
                /// <summary>Nobody can say who marches with whom (FrontWorld.ArmyOf isn't set).</summary>
                public bool NoArmies;
                /// <summary>What my own clan would pay for an order by itself (FrontWorld.Influence); null: it isn't set.</summary>
                public Func<JObject, double> Costs;
                /// <summary>Whether anybody can say which castle or town of ours is the nearest free one (FrontWorld.NearestOurs is set), and which are besieged.</summary>
                public bool Knows;
                public readonly HashSet<string> Besieged = new HashSet<string>();
                public string Free(double[] at) => at == null ? null : Places.Where(p => p.Value != null && Ours.Contains(p.Key) && !p.Key.StartsWith("village") && !Besieged.Contains(p.Key)).OrderBy(p => (p.Value[0] - at[0]) * (p.Value[0] - at[0]) + (p.Value[1] - at[1]) * (p.Value[1] - at[1])).Select(p => p.Key).FirstOrDefault();

                /// <summary>The id of a place or lord however it was written; null when there is none or two have that name. A spot and a party are neither.</summary>
                public string Named(string word)
                {
                    string bare = (word ?? "").Trim().Trim('[', ']').Trim();
                    List<string> ids = Places.Keys.Concat(Lords.Keys).Concat(Realm).Concat(Names.Keys).Distinct().ToList(), called = ids.Where(x => string.Equals(NameOf(x), bare, StringComparison.OrdinalIgnoreCase)).ToList();
                    return ids.FirstOrDefault(x => string.Equals(x, bare, StringComparison.OrdinalIgnoreCase)) ?? (called.Count == 1 ? called[0] : null);
                }

                private string Id(string id)
                {
                    if (id == null || !Loose) return id ?? "";
                    string bare = id.Trim().Trim('[', ']');
                    return Places.Keys.Concat(Lords.Keys).Concat(Parties.Keys).Concat(Realm).FirstOrDefault(x => string.Equals(x, bare, StringComparison.OrdinalIgnoreCase)) ?? bare;
                }

                private static double[] At(Dictionary<string, double[]> all, string id) => all.TryGetValue(id, out double[] p) ? p : null;

                public string NameOf(string id) => Names.TryGetValue(id ?? "", out string n) ? n : id;

                public FrontWorld World
                {
                    get
                    {
                        var w = new FrontWorld
                        {
                            Player = Me,
                            ClanLords = new HashSet<string>(Clan),
                            IsLord = id => Realm.Contains(Id(id)),
                            LeadsNow = id => Leads.Contains(Id(id)),
                            IsPlace = id => Places.ContainsKey(Id(id)),
                            Ours = id => Ours.Contains(Id(id)),
                            PlaceAt = id => At(Places, Id(id)),
                            LordAt = id => At(Lords, Id(id)),
                            PartyAt = id => At(Parties, Id(id)),
                            Name = id => NameOf(Id(id)),
                            HostNear = id => Hosts.Contains(Id(id)),
                            Guarding = id => Guards.Values.Count(x => x == Id(id)),
                            GuardOf = id => Guards.TryGetValue(Id(id), out string p) ? p : null
                        };
                        if (Loose) w.Id = Named;
                        if (!NoArmies) w.ArmyOf = id => Armies.FirstOrDefault(a => a.Contains(Id(id)))?.ToArray();
                        if (Knows) w.NearestOurs = Free;
                        if (Costs != null && Influence is FieldInfo f) f.SetValue(w, Costs); else if (Costs != null && Influence is PropertyInfo q) q.SetValue(w, Costs, null);
                        return w;
                    }
                }

                public void Place(string id, string name, bool ours, double x, double y) { Places[id] = new[] { x, y }; Names[id] = name; if (ours) Ours.Add(id); }
                public void Lord(string id, string name, bool mine, double x, double y) { Lords[id] = new[] { x, y }; Names[id] = name; if (mine) { Realm.Add(id); Leads.Add(id); } }
            }

            /// <summary>
            /// The front of most checks. The five places of its card lie far from each other, so the area is five discs: Osgiliath and Cair Andros are held, Minas Morgul and Durthang may be taken, Emyn
            /// Arnen belongs to it. castle_X1 and lord_e4 stand 45 from Osgiliath to the last digit, castle_X2 and lord_e5 a little farther; Pelargir and Khamul stand between two discs, in none.
            /// </summary>
            private static Land Front()
            {
                var l = new Land { Loose = Finds };
                l.Place("town_R1", "Osgiliath", true, 100, 100);
                l.Place("castle_R2", "Cair Andros", true, 400, 100);
                l.Place("town_M3", "Minas Morgul", false, 700, 100);
                l.Place("castle_M4", "Durthang", false, 1000, 100);
                l.Place("village_V1", "Emyn Arnen", true, 100, 500);
                l.Place("castle_N1", "Nindamos", true, 110, 110);
                l.Place("castle_N2", "Poros", false, 420, 110);
                l.Place("village_N3", "Nurn", false, 710, 90);
                l.Place("village_N4", "Lossarnach", true, 110, 490);
                l.Place("castle_X1", "Edgehold", true, 73, 64);
                l.Place("castle_X2", "Farhold", true, 72.99, 64);
                l.Place("castle_F1", "Pelargir", true, 250, 100);
                l.Place("castle_F2", "Barad Nimras", false, 2000, 2000);
                l.Place("village_F3", "Tarnost", false, 250, 500);
                l.Place("town_U", "Lostwatch", true, 0, 0);
                l.Places["town_U"] = null;
                l.Lord("lord_a1", "Faramir", true, 100, 100);
                l.Lord("lord_a2", "Boromir", true, 410, 100);
                l.Lord("lord_a3", "Beregond", true, 3000, 3000);
                l.Lord("lord_a4", "Damrod", true, 105, 95);
                l.Lord("lord_a5", "Mablung", true, 395, 100);
                l.Lord("lord_c1", "Halbarad", true, 100, 101);
                l.Lord("lord_b1", "Imrahil", true, 1500, 1500);
                l.Lord("lord_b2", "Forlong", true, 101, 100);
                l.Lord("lord_c2", "Elladan", true, 102, 100);
                l.Lord(Me, "Aragorn", true, 100, 100);
                l.Clan.UnionWith(new[] { "lord_c1", "lord_c2", Me });
                l.Lord("lord_e1", "Gothmog", false, 120, 100);
                l.Lord("lord_e2", "Khamul", false, 250, 100);
                l.Lord("lord_e3", "Shagrat", false, 0, 0);
                l.Lords["lord_e3"] = null;
                l.Lord("lord_e4", "Gorbag", false, 73, 64);
                l.Lord("lord_e5", "Lagduf", false, 72.99, 64);
                l.Lord("lord_e6", "Grishnakh", false, 690, 110);
                l.Names["lord_d1"] = "Denethor";   // dead: the game knows his name and nothing else
                l.Parties["party_e1"] = new double[] { 120, 100 };
                l.Parties["party_e2"] = new double[] { 250, 100 };
                l.Parties["party_e3"] = null;
                l.Parties["main_party"] = new double[] { 100, 100 };
                return l;
            }

            private static JObject J(string text) => JObject.Parse(text.Replace('\'', '"'));

            private static JObject Written(Action<JObject> change = null)
            {
                JObject o = J("{'name':'river front','goal':'hold the river and win the valley','hold':['town_R1','castle_R2'],'take':['town_M3','castle_M4'],'places':['village_V1'],"
                              + "'lords':['lord_a1','lord_a2','lord_a3','lord_a4','lord_a5'],'clan_lords':false,'pull_back':0.75,'stay':3,'report_days':3,'ends_when':'the valley is ours'}");
                change?.Invoke(o);
                return o;
            }

            private static void Put(JObject o, string list, string id) => ((JArray)o[list]).Add(id);

            /// <summary>A card that must stand. If it has faults, everything built on it would fail for another reason, so it says so at once.</summary>
            private static FrontCard Card(Action<JObject> change = null, Land land = null)
            {
                JObject o = Written(change);
                FrontCard c = FrontCard.Read(o, (land ?? Front()).World, out List<string> faults);
                if (c == null || Count(faults) > 0) throw new InvalidOperationException("a card that must stand has faults: " + Say(faults) + "; " + Line(o));
                return c;
            }

            private static int Count(List<string> faults) => faults?.Count ?? 0;
            private static string Say(IEnumerable<string> lines) => lines == null || !lines.Any() ? "none" : string.Join(" / ", lines);
            /// <summary>Is this name or id said anywhere in the lines? How they say it is free.</summary>
            private static bool Names(IEnumerable<string> lines, string name) => lines != null && lines.Any(x => x != null && x.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);
            private static string Line(JToken o) => o == null ? "nothing" : o.ToString(Formatting.None);
            private static string Tail(string s, int most = 420) => s != null && s.Length > most ? s.Substring(0, most) + "..." : s;
            private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-9;
            private static string N(double? v) => v.HasValue ? v.Value.ToString("R", CultureInfo.InvariantCulture) : "none";

            // ---------- the settings, changed for a moment ----------

            /// <summary>
            /// The setting of that name, or, should it be called otherwise, a static number of the same value in one of this unit's types or Settings with one of these words in its name. Null: there is none
            /// that can be set. Only these types are looked at: others beside them are built on the game's own, which aren't here.
            /// </summary>
            private static MemberInfo Setting(string name, double value, params string[] words)
            {
                IEnumerable<MemberInfo> Members(Type t)
                {
                    try { return t.GetMembers(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly); }
                    catch (Exception e) when (e is System.IO.IOException || e is TypeLoadException || e is ReflectionTypeLoadException || e is BadImageFormatException) { return new MemberInfo[0]; }
                }
                return new[] { typeof(FrontRules), typeof(FrontCard), typeof(FrontBook), typeof(FrontWorld), typeof(FrontVerdict), typeof(Settings) }.SelectMany(Members)
                    .Where(m => m.Name == name || words.Any(w => m.Name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)).OrderByDescending(m => m.Name == name)
                    .Where(m => m is FieldInfo a ? !a.IsLiteral && !a.IsInitOnly : m is PropertyInfo b && b.CanRead && b.CanWrite)
                    .FirstOrDefault(m => Get(m) is IConvertible v && !(v is string) && !(v is bool) && Near(v.ToDouble(CultureInfo.InvariantCulture), value));
            }

            private static object Get(MemberInfo m) => m is FieldInfo a ? a.GetValue(null) : ((PropertyInfo)m).GetValue(null, null);
            private static void SetTo(MemberInfo m, object v)
            {
                if (m is FieldInfo a) a.SetValue(null, Convert.ChangeType(v, a.FieldType, CultureInfo.InvariantCulture));
                else ((PropertyInfo)m).SetValue(null, Convert.ChangeType(v, ((PropertyInfo)m).PropertyType, CultureInfo.InvariantCulture), null);
            }

            /// <summary>Runs these checks with a setting at each of the values given, and puts it back.</summary>
            private static void Under(MemberInfo setting, string entry, double[] values, Action<double> checks)
            {
                if (setting == null) { Console.WriteLine("  (not checked: " + entry + " set to another number: no number of that value that can be set was found)"); return; }
                object was = Get(setting);
                try { foreach (double v in values) { SetTo(setting, v); checks(v); } }
                finally { SetTo(setting, was); }
            }

            // ---------- the verdict on an order ----------

            private struct Found
            {
                public bool Allowed;
                public string Why, Broke, Note;
                public JObject Order;
                public override string ToString() => Broke != null ? "it broke: " + Broke : Allowed ? "given as " + Tail(Line(Order)) + (string.IsNullOrEmpty(Note) ? "" : ", note: " + Tail(Note)) : "not given: " + Tail(Why ?? "no reason");
            }

            private static Found Judge(JObject order, FrontCard card, Land land)
            {
                try
                {
                    FrontVerdict v = FrontRules.Judge((JObject)order?.DeepClone(), card, land.World);
                    return v == null ? new Found { Broke = "no verdict" } : new Found { Allowed = v.Allowed, Why = v.Why, Note = v.Note, Order = v.Order };
                }
                catch (Exception e) { return new Found { Broke = e.GetType().Name + ": " + e.Message }; }
            }

            private static void All(string what, JObject[] orders, Land land, FrontCard card, Func<Found, string> wrongWith)
            {
                var wrong = new List<string>();
                foreach (JObject o in orders)
                {
                    Found f = Judge(o, card, land);
                    if (wrongWith(f) is string how) wrong.Add(Tail(Line(o)) + " -> " + f + how);
                }
                Check(orders.Length > 0 && wrong.Count == 0, what + " (" + orders.Length + (orders.Length == 1 ? " order" : " orders") + (wrong.Count == 0 ? "" : ", " + wrong.Count + " wrong: " + string.Join(" | ", wrong.Take(3))) + ")");
            }

            /// <summary>None of these orders is given, and each time there is a reason. One line for all of them, with the first that got through.</summary>
            private static void Barred(string what, Land land, FrontCard card, params JObject[] orders)
                => All(what, orders, land, card, f => f.Broke != null || f.Allowed ? "" : string.IsNullOrWhiteSpace(f.Why) ? " (without a reason)" : null);

            /// <summary>Every one of these orders is given.</summary>
            private static void Through(string what, Land land, FrontCard card, params JObject[] orders)
                => All(what, orders, land, card, f => f.Broke != null || !f.Allowed || f.Order == null ? "" : null);

            /// <summary>Not given, or given without the word that has no business in it: which of the two is left open.</summary>
            private static void Without(string what, string word, Land land, FrontCard card, params JObject[] orders)
                => All(what, orders, land, card, f => f.Broke != null || (f.Allowed && (f.Order == null || Line(f.Order).IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)) ? "" : null);

            /// <summary>The orders of the library, each with a thing of the front it may name, all inside the area and on the card where they must be.</summary>
            private static readonly string[] Fitting =
            {
                "{'lord':'lord_a1','do':'besiege','at':'town_M3'}", "{'lord':'lord_a1','do':'defend','at':'castle_R2'}", "{'lord':'lord_a1','do':'engage','target':'lord_e1'}",
                "{'lord':'lord_a1','do':'garrison','at':'town_R1'}", "{'lord':'lord_a1','do':'gather','at':'town_R1','lords':['lord_a4','lord_a5']}", "{'lord':'lord_a1','do':'goto','at':'castle_N1'}",
                "{'lord':'lord_a1','do':'harass','at':'town_M3'}", "{'lord':'lord_a1','do':'hunt','target':'lord_e1'}", "{'lord':'lord_a1','do':'patrol','at':'village_V1','radius':30}",
                "{'lord':'lord_a1','do':'raid','at':'village_N3'}", "{'lord':'lord_a1','do':'recruit','at':'castle_N1'}", "{'lord':'lord_a1','do':'relieve','at':'castle_R2'}",
                "{'lord':'lord_a1','do':'rest','at':'town_R1'}", "{'lord':'lord_a1','do':'screen','at':'castle_N2'}", "{'lord':'lord_a1','do':'sell','at':'town_R1'}",
                "{'lord':'lord_a1','do':'shadow','target':'lord_e1'}", "{'lord':'lord_a1','do':'supply','at':'castle_R2'}", "{'lord':'lord_a1','do':'watch','at':'p410_110'}",
                "{'lord':'lord_a1','do':'join','target':'lord_a2'}", "{'lord':'lord_a1','do':'follow','target':'lord_a2'}", "{'lord':'lord_a1','do':'reserve','target':'lord_a2'}",
                "{'lord':'lord_a1','do':'hold'}", "{'lord':'lord_a1','do':'leave'}"
            };

            /// <summary>All of Fitting, and any order the library has besides; each changed as said.</summary>
            private static JObject[] Each(Action<JObject> change, Func<JObject, bool> which = null)
            {
                List<JObject> all = Fitting.Select(J).ToList();
                foreach (string verb in Library.All.Keys.Where(k => all.All(o => (string)o["do"] != k)).ToList()) all.Add(J("{'lord':'lord_a1','do':'" + verb + "','at':'town_R1'}"));
                all = all.Where(o => which == null || which(o)).ToList();
                foreach (JObject o in all) change(o);
                return all.ToArray();
            }

            private static JObject[] AtOnes(string place) => Each(o => o["at"] = place, o => o["at"] != null);
            private static JObject[] AimedOnes(string target, bool own) => Each(o => o["target"] = target, o => o["target"] != null && ((string)o["target"] == "lord_a2") == own);

            private static JObject With(JObject o, string key, JToken value) { var c = (JObject)o.DeepClone(); c[key] = value; return c; }
            private static JObject Renamed(JObject o, string from, string to) { var c = (JObject)o.DeepClone(); JToken v = c[from]; c.Remove(from); if (v != null) c[to] = v; return c; }
            private static JObject Behind(JObject first, JToken next) { var c = (JObject)first.DeepClone(); JObject at = c; while (at["then"] is JObject n) at = n; at["then"] = next.DeepClone(); return c; }
            /// <summary>The next order so many steps behind an order; null when there is none.</summary>
            private static JObject Down(JObject o, int steps) { for (; steps > 0 && o != null; steps--) o = o["then"] as JObject; return o; }

            // ---------- 1. the card ----------

            private static bool SameSet(IEnumerable<string> a, params string[] b) => a != null && a.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(b.OrderBy(x => x, StringComparer.Ordinal));
            private static string Ids(IEnumerable<string> ids) => ids == null ? "" : string.Join(",", ids.OrderBy(x => x, StringComparer.Ordinal));

            /// <summary>What a card says, field by field, for my own comparison (never the card's own Same).</summary>
            private static string Facts(FrontCard c) => c == null ? "no card" : string.Join("; ", "name " + c.Name, "goal " + c.Goal, "hold " + Ids(c.Hold), "take " + Ids(c.Take), "places " + Ids(c.Places), "lords " + Ids(c.Lords),
                "clan " + c.ClanLords, "pull back " + N(c.PullBack), "stay " + c.Stay.ToString(CultureInfo.InvariantCulture), "report " + N(c.ReportDays), "ends " + c.EndsWhen);
            private static string Whole(FrontCard c) => c == null ? "no card" : Facts(c) + "; given " + c.Given + "; since " + N(c.Since);
            /// <summary>How many things differ between what two cards say.</summary>
            private static int Differing(string a, string b) => a.Split(';').Zip(b.Split(';'), (x, y) => x == y ? 0 : 1).Sum();

            private void CardRead()
            {
                Land l = Front();
                FrontCard c = FrontCard.Read(Written(o => { o["pull_back"] = 0.85; o["stay"] = 2; o["report_days"] = 5; o["lords"] = new JArray("lord_a1", "lord_c1"); o["clan_lords"] = true; }), l.World, out List<string> f);
                Check(Count(f) == 0, "contract 1: a card on which everything stands has no fault (" + Say(f) + ")");
                Check(c != null && c.Name == "river front" && c.Goal == "hold the river and win the valley" && c.EndsWhen == "the valley is ours", "lieutenant.task-card: the card has its name, what I want and what ends it as written (" + Facts(c) + ")");
                Check(SameSet(c?.Hold, "town_R1", "castle_R2"), "lieutenant.task-card: it has the places it holds (" + Ids(c?.Hold) + ")");
                Check(SameSet(c?.Take, "town_M3", "castle_M4"), "lieutenant.task-card: it has those it may take (" + Ids(c?.Take) + ")");
                Check(SameSet(c?.Places, "village_V1"), "contract 1: it has the others that belong to it (" + Ids(c?.Places) + ")");
                Check(c != null && SameSet(c.Lords, "lord_a1", "lord_c1") && c.ClanLords, "lieutenant.task-card: it has its lords, and that my clan's may be used (" + Facts(c) + ")");
                Check(c != null && Near(c.PullBack, 0.85) && c.Stay == 2 && Near(c.ReportDays, 5), "lieutenant.task-card: it has my numbers, not the settings' (" + Facts(c) + ")");
                // an answer that writes the message's number or the hour itself would make its orders look later than mine
                FrontCard sly = FrontCard.Read(Written(o => { o["given"] = 999; o["since"] = 12345; }), l.World, out _);
                var b = new FrontBook();
                b.Show(sly, 4);
                string no = b.Begin(null, 5, true, 4, 700);
                Check(no == null && b.Running?.Given == 5 && Near(b.Running.Since, 700), "contract 1: Given and Since are the message and the hour it began with, whatever the answer wrote on the card (" + (no ?? Whole(b.Running)) + ")");
                string broke = null;
                FrontCard none = null;
                f = null;
                try { none = FrontCard.Read(null, l.World, out f); } catch (Exception e) { broke = e.GetType().Name; }
                Check(broke == null && (none == null || Count(f) > 0), "contract 1: an answer that shows a card and writes none gives no card that could begin, and breaks nothing (" + (broke ?? Say(f)) + ")");
            }

            private void LeftOut()
            {
                Land l = Front();
                FrontCard c = FrontCard.Read(Written(o => o.Remove("pull_back")), l.World, out List<string> f);
                Check(c != null && Count(f) == 0 && Near(c.PullBack, PullBack), "lieutenant.task-pulls-back: a card that says no limit for pulling back has the setting's, 0.75 (" + N(c?.PullBack) + ", faults " + Say(f) + ")");
                c = FrontCard.Read(Written(o => o.Remove("stay")), l.World, out f);
                Check(c != null && Count(f) == 0 && c.Stay == Stay, "lieutenant.task-stays-behind: a card that says no number has the setting's, 3 lords in a place (" + c?.Stay + ", faults " + Say(f) + ")");
                c = FrontCard.Read(Written(o => o.Remove("report_days")), l.World, out f);
                Check(c != null && Count(f) == 0 && Near(c.ReportDays, ReportDays), "contract 1: a card that says no days has the setting's report every 3 days, lieutenant.task-report-days (" + N(c?.ReportDays) + ", faults " + Say(f) + ")");
                foreach (string k in new[] { "pull_back", "stay", "report_days" })
                {
                    c = FrontCard.Read(Written(o => o[k] = null), l.World, out f);
                    Check(Count(f) > 0 || Facts(c) == Facts(Card()), "contract 1: \"" + k + "\": null counts as left out or is a fault, never as 0 (" + Facts(c) + ", faults " + Say(f) + ")");
                }
                c = FrontCard.Read(Written(o => o.Remove("clan_lords")), l.World, out f);
                Check(c != null && Count(f) == 0 && !c.ClanLords, "lieutenant.task-whom: a card that doesn't speak of my clan's lords doesn't allow them (" + Facts(c) + ", faults " + Say(f) + ")");
                c = FrontCard.Read(Written(o => o.Remove("places")), l.World, out f);
                Check(c != null && Count(f) == 0 && Ids(c.Places) == "", "contract 1: without \"places\" nothing else belongs to it, and that is no fault (" + Ids(c?.Places) + ", faults " + Say(f) + ")");
                c = FrontCard.Read(Written(o => o.Remove("take")), l.World, out f);
                Check(c != null && Count(f) == 0 && Ids(c.Take) == "", "lieutenant.task-card: a task that only holds places stands, and it may take none (" + Ids(c?.Take) + ", faults " + Say(f) + ")");
                Barred("lieutenant.task-sieges: with nothing to take on its card no siege is given", l, c, J("{'lord':'lord_a1','do':'besiege','at':'town_M3'}"), J("{'lord':'lord_a1','do':'besiege','at':'castle_N2'}"));
                c = FrontCard.Read(Written(o => o.Remove("hold")), l.World, out f);
                Check(c != null && Count(f) == 0 && Ids(c.Hold) == "", "lieutenant.task-card: a task that only takes places stands, and it holds none (" + Ids(c?.Hold) + ", faults " + Say(f) + ")");
                Through("lieutenant.task-alone: and its orders are given", l, c, J("{'lord':'lord_a1','do':'besiege','at':'town_M3'}"), J("{'lord':'lord_a1','do':'defend','at':'village_V1'}"));
                foreach (var (entry, k, name, value, others, word) in new[] { ("lieutenant.task-pulls-back", "pull_back", "UsualPullBack", PullBack, new[] { 0.5, 1.5 }, "pullback"), ("lieutenant.task-stays-behind", "stay", "UsualStay", Stay, new[] { 0.0, 5 }, "stay"),
                                                                                    ("lieutenant.task-report-days", "report_days", "UsualReportDays", ReportDays, new[] { 1.0, 10 }, "reportdays") })
                    Under(Setting(name, value, word), entry, others, v =>
                    {
                        FrontCard silent = FrontCard.Read(Written(o => o.Remove(k)), l.World, out List<string> no), says = FrontCard.Read(Written(), l.World, out _);
                        double On(FrontCard x) => x == null ? double.NaN : k == "stay" ? x.Stay : k == "pull_back" ? x.PullBack : x.ReportDays;
                        Check(Count(no) == 0 && Near(On(silent), v) && Near(On(says), value), entry + ": with the setting at " + N(v) + " a card that says nothing of \"" + k + "\" has that, one that says " + N(value) + " keeps it (" + N(On(silent)) + ", " + N(On(says)) + ", faults " + Say(no) + ")");
                    });
                // what a card can't do without: a name, what I want, somebody who works on it, somewhere it is
                foreach (var (what, change) in new (string, Action<JObject>)[]
                {
                    ("without a name", o => o.Remove("name")), ("whose name is null", o => o["name"] = null), ("whose name is empty", o => o["name"] = " "), ("that doesn't say what I want", o => o.Remove("goal")), ("where that is null", o => o["goal"] = null),
                    ("where that is empty", o => o["goal"] = ""), ("without lords", o => o.Remove("lords")), ("whose lords are null", o => o["lords"] = null), ("whose list of lords is empty", o => o["lords"] = new JArray()),
                    ("without any place", o => { o.Remove("hold"); o.Remove("take"); o.Remove("places"); }), ("whose lists of places are all empty", o => { foreach (string k in new[] { "hold", "take", "places" }) o[k] = new JArray(); })
                })
                {
                    FrontCard.Read(Written(change), l.World, out f);
                    Check(Count(f) > 0, "lieutenant.task-card: a card " + what + " has a fault (" + Say(f) + ")");
                }
                c = FrontCard.Read(Written(o => { o.Remove("hold"); o.Remove("take"); }), l.World, out f);
                Check(c != null && Count(f) == 0 && SameSet(c.Places, "village_V1"), "lieutenant.task-card: places it neither holds nor may take are places too: with them alone it stands (" + Facts(c) + ", faults " + Say(f) + ")");
                foreach (var (what, change) in new (string, Action<JObject>)[] { ("left out", o => o.Remove("ends_when")), ("null", o => o["ends_when"] = null), ("empty", o => o["ends_when"] = "") })
                {
                    c = FrontCard.Read(Written(change), l.World, out f);
                    // it is said on the card, or at least in the lines: they aren't just those of any end with the end taken out
                    string lines = c == null ? "" : string.Join(" / ", c.Words(l.World)), bare = Regex.Replace(string.Join(" / ", Card(o => o["ends_when"] = "winter comes", l).Words(l.World)).Replace("winter comes", ""), @"\s+", "");
                    Check(c != null && Count(f) == 0 && (!string.IsNullOrWhiteSpace(c.EndsWhen) || Regex.Replace(lines, @"\s+", "") != bare), "lieutenant.task-card: what ends it " + what + " is no fault: it has the usual end, and I read of it (" + Facts(c) + ", faults " + Say(f) + "; " + Tail(lines, 700) + ")");
                }
                foreach (string k in new[] { "name", "goal", "ends_when", "lords", "hold", "take", "places", "clan_lords" })
                    foreach (bool asNull in new[] { false, true })
                    {
                        string found;
                        bool ok;
                        try
                        {
                            FrontCard x = FrontCard.Read(Written(o => { if (asNull) o[k] = null; else o.Remove(k); }), l.World, out f);
                            found = "faults " + Say(f);
                            ok = x == null ? Count(f) > 0 : x.Words(l.World) != null && x.ToJson() != null && x.Same(x);
                        }
                        catch (Exception e) { ok = false; found = e.GetType().Name + ": " + e.Message; }
                        Check(ok, "contract 1: a card with \"" + k + "\" " + (asNull ? "null" : "missing") + " is read without breaking, and can be told (" + found + ")");
                    }
                c = FrontCard.Read(new JObject(), l.World, out f);
                Check(c == null || Count(f) > 0, "contract 1: an empty card has faults: nobody works on it, and nowhere (" + Say(f) + ")");
            }

            private void WrongKinds()
            {
                Land l = Front();
                // the wrong kind, and what may be on the card if there is no fault: only what was plainly meant
                foreach (string k in new[] { "hold", "take", "places", "lords" })
                {
                    string one = (string)Written()[k][0];
                    IEnumerable<string> Of(FrontCard c) => k == "hold" ? c.Hold : k == "take" ? c.Take : k == "places" ? c.Places : c.Lords;
                    bool Meant(FrontCard c) => SameSet(Of(c), one);
                    Try(k, one, Meant, "a word where a list belongs");
                    Try(k, 5, c => false, "a number where a list belongs");
                    Try(k, true, c => false, "a yes where a list belongs");
                    Try(k, new JObject { ["id"] = one }, Meant, "an object where a list belongs");
                    Try(k, new JArray(one, null, ""), Meant, "nothing and an empty word in the list");
                    Try(k, new JArray(one, 7), Meant, "a number in the list");
                    Try(k, new JArray(one, new JArray(one)), Meant, "a list in the list");
                    Try(k, new JArray(one, new JObject { ["id"] = one }), Meant, "an object in the list");
                    Try(k, new JArray("[" + one + "]"), Meant, "an id in brackets");
                    Try(k, new JArray(" " + one + " "), Meant, "an id with blanks round it");
                    Try(k, new JArray(one, one), Meant, "the same id twice, or he would stay on it when he is struck off once");
                }
                Try("pull_back", "much", c => Near(c.PullBack, PullBack), "a word where a number belongs");
                Try("pull_back", "0.5", c => Near(c.PullBack, 0.5), "a number in quotes");
                Try("pull_back", double.NaN, c => false, "no number at all");
                Try("pull_back", double.PositiveInfinity, c => c.PullBack <= 3, "a number without end");
                Try("pull_back", new JArray(0.5), c => Near(c.PullBack, 0.5), "a list where a number belongs");
                Try("pull_back", true, c => false, "a yes where a number belongs");
                Try("stay", "three", c => c.Stay == Stay, "a word where a number belongs");
                Try("stay", 2.5, c => c.Stay == 2 || c.Stay == 3, "half a lord");
                Try("stay", new JObject { ["town_R1"] = 5 }, c => false, "a number for one place");
                Try("stay", 1e300, c => c.Stay >= 0 && c.Stay <= 20, "a number that fits nowhere");
                Try("report_days", "often", c => Near(c.ReportDays, ReportDays), "a word where a number belongs");
                Try("report_days", double.NaN, c => false, "no number at all");
                Try("clan_lords", "yes", c => c.ClanLords, "a word for yes");
                Try("clan_lords", "no", c => !c.ClanLords, "a word for no");
                Try("clan_lords", "false", c => !c.ClanLords, "\"false\" in quotes");
                Try("clan_lords", 0, c => !c.ClanLords, "0 for no");
                Try("clan_lords", new JArray(), c => !c.ClanLords, "an empty list for no");
                foreach (string k in new[] { "name", "goal", "ends_when" })
                {
                    Try(k, new JArray("a", "b"), c => true, "a list where a text belongs");
                    Try(k, new JObject(), c => true, "an object where a text belongs");
                    Try(k, 12, c => true, "a number where a text belongs");
                }

                void Try(string k, JToken value, Func<FrontCard, bool> meant, string how)
                {
                    string found;
                    bool ok;
                    try
                    {
                        FrontCard c = FrontCard.Read(Written(o => o[k] = value), l.World, out List<string> f);
                        found = Count(f) > 0 ? "faults " + Say(f) : Facts(c);
                        ok = Count(f) > 0 || (c != null && meant(c));
                    }
                    catch (Exception e) { ok = false; found = e.GetType().Name + ": " + e.Message; }
                    Check(ok, "contract 1: \"" + k + "\" written as " + Tail(Line(value)) + ", " + how + ", is a fault or read as what it plainly means, never quietly as something else (" + found + ")");
                }
            }

            private void CardLimits()
            {
                Land l = Front();
                foreach (var (k, low, high, entry) in new[] { ("pull_back", 0.3, 3.0, "lieutenant.task-pulls-back"), ("stay", 0.0, 20.0, "lieutenant.task-stays-behind"), ("report_days", 1.0, 30.0, "lieutenant.task-report-days") })
                {
                    double On(FrontCard c) => k == "pull_back" ? c.PullBack : k == "stay" ? c.Stay : c.ReportDays;
                    JToken As(double v) => k == "stay" ? (JToken)(int)v : v;
                    foreach (double v in new[] { low, high })
                    {
                        FrontCard c = FrontCard.Read(Written(o => o[k] = As(v)), l.World, out List<string> f);
                        Check(c != null && Count(f) == 0 && Near(On(c), v), entry + ": \"" + k + "\" " + N(v) + ", at its limit, stands as I set it (" + (c == null ? "no card" : N(On(c))) + ", faults " + Say(f) + ")");
                    }
                    double step = k == "stay" ? 1 : 0.01;
                    foreach (double v in new[] { low - step, high + step, -5, 1000 })
                    {
                        FrontCard c = FrontCard.Read(Written(o => o[k] = As(v)), l.World, out List<string> f);
                        Check(Count(f) > 0 || (c != null && On(c) >= low - 1e-9 && On(c) <= high + 1e-9), entry + ": \"" + k + "\" " + N(v) + ", beyond its limits, is a fault or is brought back to them (" + (c == null ? "no card" : N(On(c))) + ", faults " + Say(f) + ")");
                    }
                }
                FrontCard zero = FrontCard.Read(Written(o => o["pull_back"] = 0), l.World, out List<string> z);
                Check(Count(z) > 0 || (zero != null && zero.PullBack >= 0.3 - 1e-9), "lieutenant.task-pulls-back: a card whose limit is 0 is a fault or has one within the setting's limits, never none (" + N(zero?.PullBack) + ", faults " + Say(z) + ")");
            }

            private void CardIds()
            {
                Land l = Front();
                Fault("lieutenant.who-obeys: a lord nobody knows", o => Put(o, "lords", "lord_x9"), "lord_x9");
                Fault("lieutenant.who-obeys: a lord of another realm", o => Put(o, "lords", "lord_e1"), "lord_e1", "Gothmog");
                Fault("lieutenant.who-obeys: a dead lord", o => Put(o, "lords", "lord_d1"), "lord_d1", "Denethor");
                Fault("lieutenant.who-obeys: a place among the lords", o => Put(o, "lords", "town_R1"), "town_R1", "Osgiliath");
                foreach (string k in new[] { "hold", "take", "places" })
                {
                    Fault("lieutenant.task-card: in \"" + k + "\" a place nobody knows", o => Put(o, k, "town_x9"), "town_x9");
                    Fault("lieutenant.task-card: in \"" + k + "\" a lord", o => Put(o, k, "lord_a1"), "lord_a1", "Faramir");
                }
                Fault("contract 1: a place that isn't ours among those it holds", o => Put(o, "hold", "castle_N2"), "castle_N2", "Poros");
                Fault("contract 1: a place of ours among those it may take", o => Put(o, "take", "castle_N1"), "castle_N1", "Nindamos");
                FrontCard.Read(Written(o => { Put(o, "lords", "lord_x9"); Put(o, "take", "castle_N1"); }), l.World, out List<string> two);
                Check(Names(two, "lord_x9") && (Names(two, "castle_N1") || Names(two, "Nindamos")), "contract 1: what can't stand is said of each, not of the first alone (" + Say(two) + ")");
                // a lord who is a prisoner now leads no party, but he led one: he may stand on the card
                l.Leads.Remove("lord_a2");
                FrontCard c = FrontCard.Read(Written(), l.World, out List<string> f);
                Check(c != null && Count(f) == 0 && c.Lords.Contains("lord_a2"), "lieutenant.task-lord-gone: a lord who leads no party just now may stand on the card (" + Say(f) + ")");

                void Fault(string what, Action<JObject> change, params string[] names)
                {
                    string found;
                    bool ok;
                    try { FrontCard.Read(Written(change), l.World, out List<string> y); found = Say(y); ok = Count(y) > 0 && names.Any(n => Names(y, n)); }
                    catch (Exception e) { ok = false; found = e.GetType().Name + ": " + e.Message; }
                    Check(ok, what + " is a fault that names what it is about, " + string.Join(" or ", names) + " (" + found + ")");
                }
            }

            private void CardMine()
            {
                Land l = Front();
                foreach (bool clan in new[] { false, true })
                {
                    FrontCard.Read(Written(o => { Put(o, "lords", Me); o["clan_lords"] = clan; }), l.World, out List<string> f);
                    Check(Count(f) > 0, "lieutenant.task-whom: I myself am never among the lords of a card, clan_lords " + clan + " (" + Say(f) + ")");
                    FrontCard.Read(Written(o => { Put(o, "lords", "ruler"); o["clan_lords"] = clan; }), l.World, out f);
                    Check(Count(f) > 0, "lieutenant.task-whom: nor under the word \"ruler\", clan_lords " + clan + " (" + Say(f) + ")");
                }
                // a lord of my clan: with my word for the clan he stands and is ordered; how a card says that I named him alone is open, but a card that can begin lets him be ordered
                FrontCard yes = Card(o => { Put(o, "lords", "lord_c1"); o["clan_lords"] = true; }, l);
                Through("lieutenant.task-whom: a lord of my clan who stands on the card is ordered when my clan's lords may be used", l, yes, J("{'lord':'lord_c1','do':'defend','at':'castle_R2'}"));
                Barred("lieutenant.task-whom: another lord of my clan, who doesn't stand on it, isn't, though my clan's lords may be used", l, yes, J("{'lord':'lord_c2','do':'defend','at':'castle_R2'}"),
                       J("{'lord':'lord_a1','do':'gather','at':'town_R1','lords':['lord_c2']}"));
                Barred("lieutenant.task-whom: nor am I, though my clan's lords may be used", l, yes, J("{'lord':'main_hero','do':'defend','at':'castle_R2'}"), J("{'lord':'lord_a1','do':'gather','at':'town_R1','lords':['main_hero']}"));
                // named, he is on it by my yes, also when my clan's lords in general may not be used; the lines I say yes to must say that he is of my clan
                FrontCard named = Card(o => Put(o, "lords", "lord_c1"), l);
                Through("lieutenant.task-whom: a lord of my clan named on a card that doesn't allow my clan's lords is ordered: I named him", l, named, J("{'lord':'lord_c1','do':'defend','at':'castle_R2'}"), J("{'lord':'lord_a1','do':'gather','at':'town_R1','lords':['lord_c1']}"));
                Barred("lieutenant.task-whom: and the other one isn't", l, named, J("{'lord':'lord_c2','do':'defend','at':'castle_R2'}"), J("{'lord':'lord_a1','do':'gather','at':'town_R1','lords':['lord_c1','lord_c2']}"));
                Land stranger = Front(), other = Front();
                stranger.Clan.Remove("lord_c1");
                other.Clan.Remove("lord_c1");
                other.Clan.Add("lord_a2");
                string his = string.Join(" / ", named.Words(l.World)), nobodys = string.Join(" / ", named.Words(stranger.World)), anothers = string.Join(" / ", named.Words(other.World));
                Check(his.IndexOf("Halbarad", StringComparison.OrdinalIgnoreCase) >= 0 && his != nobodys, "lieutenant.task-whom: the lines I read say that he is of my own clan: they are others when he isn't (" + Tail(his, 700) + ")");
                Check(his != anothers, "lieutenant.task-whom: and which of its lords is: they are others when it is Boromir in the place of Halbarad (" + Tail(anothers, 700) + ")");
            }

            private void CardWords()
            {
                Land l = Front();
                Action<JObject> special = o => { o["pull_back"] = 0.6; o["stay"] = 7; o["report_days"] = 11; };
                string words = string.Join("\n", Card(special, l).Words(l.World));
                Has("its name", "river front");
                Has("what I want", "hold the river and win the valley");
                Has("what ends it", "the valley is ours");
                foreach (string id in new[] { "town_R1", "castle_R2" }) Has("a place it holds", l.NameOf(id));
                foreach (string id in new[] { "town_M3", "castle_M4" }) Has("a place it may take", l.NameOf(id));
                Has("a place that belongs to it", "Emyn Arnen");
                foreach (string id in new[] { "lord_a1", "lord_a2", "lord_a3", "lord_a4", "lord_a5" }) Has("a lord by name", l.NameOf(id));
                Has("when an army pulls back", "0.6", "0,6", "60");
                Has("how many lords stay in a place", "7", "seven");
                Has("how often it reports", "11", "eleven");
                // whatever is on the card shows in the lines: change one thing and they read otherwise
                foreach (var (what, change) in OneThing().Where(x => !x.what.StartsWith("the limit")).Concat(new (string, Action<JObject>)[] { ("the limit for pulling back", o => o["pull_back"] = 1.2) }))
                {
                    FrontCard other = FrontCard.Read(Written(o => { special(o); change(o); }), l.World, out List<string> f);
                    string lines = other == null ? words : string.Join("\n", other.Words(l.World));
                    Check(Count(f) == 0 && lines != words, "lieutenant.task-card: two cards that differ only in " + what + " read differently (faults " + Say(f) + "; " + Tail(lines.Replace("\n", " / "), 700) + ")");
                }

                // held or to be taken: the same places, one of them in the other list. It fell to the enemy, so that it may stand there
                Land fell = Front();
                fell.Ours.Remove("castle_R2");
                string held = string.Join("\n", Card(o => { o["hold"] = new JArray("town_R1", "castle_R2"); o["take"] = new JArray("town_M3"); }, l).Words(fell.World)), taken = string.Join("\n", Card(o => { o["hold"] = new JArray("town_R1"); o["take"] = new JArray("town_M3", "castle_R2"); }, fell).Words(fell.World));
                Check(held != taken, "lieutenant.task-card: the lines say of each place whether it is held or may be taken: with Cair Andros in the other list they read differently (" + Tail(taken.Replace("\n", " / "), 700) + ")");

                void Has(string what, params string[] any) => Check(any.Any(x => words.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0), "lieutenant.task-card: the lines I read say " + what + ", " + any[0] + " (" + Tail(words.Replace("\n", " / "), 700) + ")");
            }

            /// <summary>Each thing on the card changed once, so that nothing else differs and the card still stands.</summary>
            private static List<(string what, Action<JObject> change)> OneThing() => new List<(string, Action<JObject>)>
            {
                ("its name", o => o["name"] = "valley front"),
                ("what I want", o => o["goal"] = "hold the river"),
                ("what ends it", o => o["ends_when"] = "winter comes"),
                ("a place more to hold", o => Put(o, "hold", "castle_N1")),
                ("a place fewer to hold", o => ((JArray)o["hold"]).RemoveAt(1)),
                ("another place to hold", o => o["hold"] = new JArray("town_R1", "castle_N1")),
                ("a place more to take", o => Put(o, "take", "castle_N2")),
                ("a place fewer to take", o => ((JArray)o["take"]).RemoveAt(0)),
                ("another place to take", o => o["take"] = new JArray("town_M3", "castle_N2")),
                ("a place more that belongs to it", o => Put(o, "places", "village_N4")),
                ("no place that belongs to it", o => o["places"] = new JArray()),
                ("a place that only belongs to it and may no longer be taken", o => { ((JArray)o["take"]).RemoveAt(1); Put(o, "places", "castle_M4"); }),
                ("a place that only belongs to it and is no longer held", o => { ((JArray)o["hold"]).RemoveAt(1); Put(o, "places", "castle_R2"); }),
                ("a lord more", o => Put(o, "lords", "lord_b2")),
                ("a lord fewer", o => ((JArray)o["lords"]).RemoveAt(4)),
                ("another lord", o => o["lords"] = new JArray("lord_a1", "lord_a2", "lord_a3", "lord_a4", "lord_b2")),
                ("whether my clan's lords may be used", o => o["clan_lords"] = true),
                ("the limit for pulling back, by a hundredth", o => o["pull_back"] = (double)o["pull_back"] + 0.01),
                ("how many lords stay", o => o["stay"] = (int)o["stay"] + 1),
                ("how often it reports", o => o["report_days"] = (int)o["report_days"] + 1)
            };

            private void CardSame()
            {
                Land l = Front();
                FrontCard c = Card(null, l);
                Check(c.Same(c) && c.Same(Card(null, l)), "contract 1: a card is the same as itself and as another written like it");
                bool none = true;
                string found = "";
                try { none = c.Same(null); } catch (Exception e) { found = e.GetType().Name; }
                Check(!none && found == "", "contract 1: no card isn't the same as one (" + none + " " + found + ")");
                FrontCard turned = Card(o => { foreach (string k in new[] { "hold", "take", "lords" }) o[k] = new JArray(((JArray)o[k]).Reverse().ToArray()); }, l);
                Check(c.Same(turned) && turned.Same(c), "contract 1: a card with the same lords and places in another order is the same card");
                foreach (var (what, change) in OneThing())
                {
                    FrontCard other = Card(change, l);
                    Check(!c.Same(other) && !other.Same(c), "lieutenant.task-begins: a card that differs only in " + what + " isn't the same, looked at from either side (" + c.Same(other) + ", " + other.Same(c) + ")");
                }
                FrontCard back = FrontCard.Read(JObject.Parse(c.ToJson().ToString()), l.World, out List<string> f);
                Check(back != null && Count(f) == 0 && c.Same(back) && Facts(back) == Facts(c), "contract 1: a card written out and read again is the same one (" + Facts(back) + ", faults " + Say(f) + ")");
                JObject written = c.ToJson();
                Check(Written().Properties().All(p => written[p.Name] != null), "contract 1: ToJson writes the card with the names an answer uses (" + Line(written) + ")");
            }

            // ---------- 2. what is given and what isn't ----------

            private void WhatIsGiven()
            {
                Land l = Front();
                FrontCard c = Card(null, l);
                foreach (string s in Fitting) Through("lieutenant.task-alone: " + (string)J(s)["do"] + " with a lord of the card and something it may name is given", l, c, J(s));
                Through("lieutenant.task-where: a lord who stands far outside may be ordered into the area, the way there is no matter", l, c, J("{'lord':'lord_a3','do':'defend','at':'castle_R2'}"), J("{'lord':'lord_a3','do':'engage','target':'lord_e1'}"));
                Land unseen = Front();
                unseen.Lords["lord_a4"] = null;
                Through("lieutenant.task-where: so may one of whom nobody can say where he is", unseen, c, J("{'lord':'lord_a4','do':'defend','at':'castle_R2'}"));
                Through("lieutenant.task-over-the-card: the words of \"why\" are no order: they may speak of anybody and any place", l, c,
                        J("{'lord':'lord_a1','do':'defend','at':'castle_R2','why':'lord_e2 marches from castle_F2, and lord_b1 [lord_b1] of Pelargir can not come; gift, grain, besiege castle_N2'}"));
                Through("lieutenant.task-alone: an order's own numbers don't keep it back", l, c, J("{'lord':'lord_a1','do':'besiege','at':'town_M3','storm':1,'engines':2,'settings':{'wait_hours':12}}"),
                        J("{'lord':'lord_a1','do':'defend','at':'castle_R2','places':['castle_R2','castle_N1'],'lords':['lord_a2'],'reach_hours':12}"));
                Through("lieutenant.task-alone: a \"then\" that is null is none", l, c, J("{'lord':'lord_a1','do':'defend','at':'castle_R2','then':null}"));
                Through("lieutenant.task-alone: a next order that keeps to the card is given with it", l, c, J("{'lord':'lord_a1','do':'gather','at':'town_R1','lords':['lord_a4'],'then':{'do':'besiege','at':'town_M3','then':{'do':'defend','at':'castle_R2'}}}"));
                Through("lieutenant.task-where: an enemy named by his party's id, inside the area, may be gone at", l, c, J("{'lord':'lord_a1','do':'engage','target':'party_e1'}"));
                Through("lieutenant.task-area: what lies near a place it may take, or near one that only belongs to it, is in the area too", l, c, J("{'lord':'lord_a1','do':'engage','target':'lord_e6'}"), J("{'lord':'lord_a1','do':'goto','at':'village_N4'}"),
                        J("{'lord':'lord_a1','do':'patrol','at':'castle_N2','radius':30}"));
                foreach (string s in new[] { "{'lord':'lord_a1','do':'defend','at':'castle_R2','lords':['lord_a2'],'places':['castle_R2'],'days':12,'why':'hold it'}",
                                             "{'lord':'lord_a1','do':'besiege','at':'town_M3','storm':1,'lords':['lord_a2'],'then':{'do':'defend','at':'castle_R2','stay_hours':3}}" })
                {
                    Found f = Judge(J(s), c, l);
                    Check(f.Allowed && JToken.DeepEquals(NoLimit(f.Order), NoLimit(J(s))), "contract 1: an order that is given is the one that was written, with the limit put in and nothing else changed (" + f + ")");
                }
            }

            /// <summary>A copy without the limits an order carries, under the names its own kind reads; everything else stays.</summary>
            private static JObject NoLimit(JObject o)
            {
                if (o == null) return null;
                var c = (JObject)o.DeepClone();
                for (JObject at = c; at != null; at = at["then"] as JObject)
                {
                    string[] names = Below(Verb(at)).Concat(new[] { LimitName(Verb(at)) }).Where(x => x != null).ToArray();
                    if (names.Length == 0) continue;
                    var set = at["settings"] as JObject;
                    foreach (JProperty p in at.Properties().Concat(set?.Properties() ?? Enumerable.Empty<JProperty>()).Where(p => names.Contains(p.Name.ToLowerInvariant())).ToList()) p.Remove();
                    if (set != null && set.Count == 0) at.Remove("settings");
                }
                return c;
            }

            private void Whom()
            {
                Land l = Front();
                FrontCard c = Card(null, l);
                Barred("lieutenant.task-whom: a lord of my realm who doesn't stand on the card gets no order, whatever it is, also when he stands in the area", l, c, Each(o => o["lord"] = "lord_b2"));
                Barred("lieutenant.task-whom: nor does a lord of my clan I didn't name", l, c, Each(o => o["lord"] = "lord_c2"));
                Barred("lieutenant.task-whom: my own party gets none", l, c, Each(o => o["lord"] = Me));
                Barred("lieutenant.task-whom: nor under the word \"ruler\"", l, c, Each(o => o["lord"] = "ruler"));
                Barred("lieutenant.task-whom: a lord of another realm gets none", l, c, Each(o => o["lord"] = "lord_e1"));
                Barred("lieutenant.task-whom: a dead lord gets none", l, c, Each(o => o["lord"] = "lord_d1"));
                Barred("lieutenant.task-whom: a word that is nobody gets none", l, c, new[] { "lord", "all", "everybody", "lord_x9" }.SelectMany(w => Each(o => o["lord"] = w)).ToArray());
                Barred("lieutenant.task-whom: an order without a lord isn't given", l, c, Each(o => o.Remove("lord")));
                Barred("lieutenant.task-whom: nor one whose lord is empty", l, c, new JToken[] { "", " ", JValue.CreateNull(), "[]" }.SelectMany(w => Each(o => o["lord"] = w.DeepClone())).ToArray());
                foreach (var (who, id) in new[] { ("a lord not on the card", "lord_b2"), ("a lord of my clan I didn't name", "lord_c2"), ("me", Me), ("the ruler", "ruler"), ("a lord of another realm", "lord_e1"), ("a dead lord", "lord_d1"), ("nobody", "lord_x9") })
                {
                    Barred("lieutenant.task-whom: " + who + " alone in \"lords\" keeps the order back", l, c, Each(o => o["lords"] = new JArray(id)));
                    Barred("lieutenant.task-whom: " + who + " last in a list of the card's lords does too", l, c, Each(o => o["lords"] = new JArray("lord_a2", "lord_a3", "lord_a4", id)));
                }
                Through("lieutenant.task-whom: lords of the card in the list are no matter", l, c, J("{'lord':'lord_a1','do':'gather','at':'town_R1','lords':['lord_a2','lord_a3','lord_a4','lord_a5']}"), J("{'lord':'lord_a1','do':'besiege','at':'town_M3','lords':['lord_a2','lord_a5']}"));
                Barred("lieutenant.task-whom: following, joining or backing a lord of mine who isn't of the task isn't given, far outside its area or in the middle of it", l, c, AimedOnes("lord_b1", true).Concat(AimedOnes("lord_b2", true)).Concat(AimedOnes("lord_c2", true)).ToArray());
                Barred("lieutenant.task-whom: nor following or backing me", l, c, AimedOnes(Me, true).Concat(AimedOnes("main_party", true)).ToArray());
                Barred("lieutenant.task-never: joining my own army isn't given, by my id or my party's", l, c, J("{'lord':'lord_a1','do':'join','target':'main_hero'}"), J("{'lord':'lord_a1','do':'join','target':'main_party'}"), J("{'lord':'lord_a1','do':'join','target':'ruler'}"),
                       J("{'lord':'lord_a1','do':'join','at':'main_hero'}"));
                // one who changed sides since the card was made, before he is struck off
                Land gone = Front();
                gone.Realm.Remove("lord_a1");
                Barred("lieutenant.who-obeys: a lord of the card who has left my realm gets no order, though he still stands on it and leads his party", gone, c, Each(o => { }));
                gone.Leads.Remove("lord_a1");
                Barred("lieutenant.who-obeys: nor without one", gone, c, Each(o => { }));
                // one who leads no party just now: he stays on the card, and gets no order until he leads one again
                Land taken = Front();
                taken.Leads.Remove("lord_a1");
                Barred("lieutenant.task-lord-gone: a lord of the card who leads no party just now gets no order", taken, c, Each(o => { }));
                string prisoner = Judge(J("{'lord':'lord_a1','do':'defend','at':'castle_R2'}"), c, taken).Why, foreign = Judge(J("{'lord':'lord_a1','do':'defend','at':'castle_R2'}"), Card(o => ((JArray)o["lords"]).RemoveAt(0), l), l).Why;
                Check(!string.IsNullOrWhiteSpace(prisoner) && prisoner != foreign, "lieutenant.task-lord-gone: the reason is that, not that he isn't of the task (" + prisoner + "; not on the card: " + foreign + ")");
                taken.Leads.Add("lord_a1");
                Through("lieutenant.task-lord-gone: once he leads one again he is ordered again", taken, c, J("{'lord':'lord_a1','do':'defend','at':'castle_R2'}"));
                // what one card allows, another doesn't
                FrontCard small = Card(o => o["lords"] = new JArray("lord_b2"), l);
                Barred("lieutenant.task-whom: it goes by the card at hand: with Forlong alone on it Faramir gets no order", l, small, J("{'lord':'lord_a1','do':'defend','at':'castle_R2'}"));
                Through("lieutenant.task-whom: and Forlong does", l, small, J("{'lord':'lord_b2','do':'defend','at':'castle_R2'}"));
                Barred("contract 1: without a card nothing is allowed", l, null, J("{'lord':'lord_a1','do':'defend','at':'castle_R2'}"), J("{'lord':'lord_a1','do':'hold'}"));
                Barred("contract 1: no order at all is none that is given", l, c, null, new JObject());
            }

            private void Where()
            {
                Land l = Front();
                FrontCard c = Card(null, l);
                Barred("lieutenant.task-where: a place of ours outside the area is no goal for any order", l, c, AtOnes("castle_F1"));
                Barred("lieutenant.task-where: nor an enemy's place outside it", l, c, AtOnes("castle_F2").Concat(AtOnes("village_F3")).ToArray());
                Barred("lieutenant.task-where: a place of which nobody can say where it is isn't inside", l, c, AtOnes("town_U"));
                Barred("lieutenant.task-where: a word that is no place isn't either", l, c, new[] { "town_x9", "somewhere", "town", "home" }.SelectMany(w => AtOnes(w)).ToArray());
                Barred("lieutenant.task-where: nor a place outside called by its name", l, c, new[] { "Pelargir", "Barad Nimras", "pelar" }.SelectMany(w => AtOnes(w)).ToArray());
                Barred("lieutenant.task-where: a spot outside the area", l, c, J("{'lord':'lord_a1','do':'watch','at':'p250_100'}"), J("{'lord':'lord_a1','do':'watch','at':'[p250_100]'}"), J("{'lord':'lord_a1','do':'goto','at':'p2000_2000'}"), J("{'lord':'lord_a1','do':'patrol','at':'p250_100'}"));
                Barred("lieutenant.task-where: words that look like a spot and are none", l, c, new[] { "p100", "p100_", "p-100_100", "p100_100_", "x100_100", "p_100" }.Select(w => J("{'lord':'lord_a1','do':'watch','at':'" + w + "'}")).ToArray());
                Barred("lieutenant.task-where: an enemy outside the area is no goal", l, c, AimedOnes("lord_e2", false));
                Barred("lieutenant.task-where: nor his party outside it", l, c, AimedOnes("party_e2", false));
                Barred("lieutenant.task-where: nor an enemy of whom nobody can say where he is", l, c, new[] { "lord_e3", "party_e3", "lord_x9", "Gothmog's shadow" }.SelectMany(w => AimedOnes(w, false)).ToArray());
                Barred("lieutenant.task-where: a place outside in the list of places keeps the order back, first or last", l, c, J("{'lord':'lord_a1','do':'defend','at':'castle_R2','places':['castle_F1']}"), J("{'lord':'lord_a1','do':'defend','at':'castle_R2','places':['castle_R2','castle_N1','castle_F1']}"),
                       J("{'lord':'lord_a1','do':'harass','at':'town_M3','places':['castle_F1']}"), J("{'lord':'lord_a1','do':'goto','at':'castle_R2','places':['castle_F1','castle_R2']}"), J("{'lord':'lord_a1','do':'defend','at':'castle_R2','places':['town_x9']}"));
                Barred("lieutenant.task-area: between two of its places, 150 from both, is outside: the area is no stretch from one to the other", l, c, J("{'lord':'lord_a1','do':'goto','at':'castle_F1'}"), J("{'lord':'lord_a1','do':'watch','at':'p250_100'}"), J("{'lord':'lord_a1','do':'engage','target':'lord_e2'}"));
                Barred("lieutenant.task-where: a castle of ours outside is no goal for a rest, a round of recruiting, a sale, food or a stay inside either, when it isn't the one he may pull back to", l, c, new[] { "rest", "recruit", "sell", "supply", "garrison" }.Select(v => J("{'lord':'lord_a1','do':'" + v + "','at':'castle_F1'}")).ToArray());
                // the place under "target", the enemy under "at": the game takes the one for the other
                Barred("lieutenant.task-where: a place outside written under \"target\"", l, c, Each(o => { o["target"] = "castle_F1"; o.Remove("at"); }, o => o["at"] != null));
                Barred("lieutenant.task-where: an enemy outside written under \"at\"", l, c, Each(o => { o["at"] = "lord_e2"; o.Remove("target"); }, o => o["target"] != null));
                Barred("lieutenant.task-where: a place outside written under \"place\"", l, c, Each(o => { o["place"] = "castle_F1"; o.Remove("at"); }, o => o["at"] != null).Concat(Each(o => { o["place"] = "castle_F1"; o["at"] = null; }, o => o["at"] != null)).ToArray());
                Barred("contract 1: every place and target in it is looked at, also one the order has no use for", l, c, J("{'lord':'lord_a1','do':'defend','at':'castle_R2','target':'castle_F1'}"), J("{'lord':'lord_a1','do':'engage','target':'lord_e1','at':'castle_F1'}"),
                       J("{'lord':'lord_a1','do':'hold','at':'castle_F1'}"), J("{'lord':'lord_a1','do':'hold','target':'lord_e2'}"), J("{'lord':'lord_a1','do':'defend','at':'castle_R2','place':'castle_F1'}"), J("{'lord':'lord_a1','do':'defend','at':'castle_R2','target':'lord_e2'}"));
                string[] why = new[] { "{'lord':'lord_b2','do':'defend','at':'castle_R2'}", "{'lord':'lord_a1','do':'defend','at':'castle_F1'}", "{'lord':'lord_a1','do':'besiege','at':'castle_N2'}", "{'lord':'lord_a1','do':'wages','cap':100}" }.Select(s => Judge(J(s), c, l).Why).ToArray();
                Check(why.All(x => !string.IsNullOrWhiteSpace(x)) && why.Distinct().Count() == 4, "lieutenant.task-over-the-card: the reason isn't one sentence for all: whom, where, a siege it may not lay and something no task may do each have their own (" + string.Join(" | ", why.Select(x => x ?? "nothing")) + ")");
            }

            private void Edge()
            {
                Land l = Front();
                FrontCard c = Card(null, l);
                JObject Spot(int x, int y) => J("{'lord':'lord_a1','do':'watch','at':'p" + x + "_" + y + "'}");
                Through("lieutenant.task-around: a place exactly 45 from one of its places is in the area", l, c, J("{'lord':'lord_a1','do':'goto','at':'castle_X1'}"), J("{'lord':'lord_a1','do':'defend','at':'castle_X1'}"));
                Barred("lieutenant.task-around: a hair farther it isn't", l, c, J("{'lord':'lord_a1','do':'goto','at':'castle_X2'}"), J("{'lord':'lord_a1','do':'defend','at':'castle_X2'}"));
                Through("lieutenant.task-around: an enemy exactly 45 away is in the area", l, c, J("{'lord':'lord_a1','do':'engage','target':'lord_e4'}"));
                Barred("lieutenant.task-around: a hair farther he isn't", l, c, J("{'lord':'lord_a1','do':'engage','target':'lord_e5'}"));
                Through("lieutenant.task-around: so with spots, exactly 45 away", l, c, Spot(73, 64), Spot(145, 100), Spot(100, 55));
                Barred("lieutenant.task-around: and the next spot beyond", l, c, Spot(73, 63), Spot(146, 100), Spot(100, 54));
                Barred("lieutenant.task-around: 44 east and 44 north is 62 away, so outside", l, c, Spot(144, 144), Spot(56, 56));
                foreach (var (what, x, y) in new[] { ("the other place it holds", 400, 100), ("a place it may take", 700, 100), ("the other it may take", 1000, 100), ("the village that only belongs to it", 100, 500) })
                {
                    Through("lieutenant.task-area: round " + what + " the area reaches 45", l, c, Spot(x + 45, y), Spot(x - 45, y), Spot(x, y + 45));
                    Barred("lieutenant.task-area: and no farther round " + what, l, c, Spot(x + 46, y), Spot(x - 46, y), Spot(x, y + 46));
                }
                Land blind = Front();
                blind.Places["castle_R2"] = null;
                Through("lieutenant.task-area: a place on the card is in the area, also when nobody can say where it stands", blind, c, J("{'lord':'lord_a1','do':'defend','at':'castle_R2'}"));
                FrontCard one = Card(o => { o["hold"] = new JArray("castle_R2"); o["take"] = new JArray(); o["places"] = new JArray(); }, l);
                Barred("lieutenant.task-area: it goes by the card at hand: with Cair Andros alone on it, nothing round Osgiliath is in the area", l, one, J("{'lord':'lord_a1','do':'defend','at':'town_R1'}"), Spot(100, 100), J("{'lord':'lord_a1','do':'engage','target':'lord_e1'}"));
            }

            private void Sieges()
            {
                Land l = Front();
                FrontCard c = Card(null, l);
                Through("lieutenant.task-sieges: a siege of each place the card says it may take is given", l, c, J("{'lord':'lord_a1','do':'besiege','at':'town_M3'}"), J("{'lord':'lord_a1','do':'besiege','at':'castle_M4'}"));
                Barred("lieutenant.task-sieges: one of an enemy's castle in the middle of the area that isn't among them isn't", l, c, J("{'lord':'lord_a1','do':'besiege','at':'castle_N2'}"));
                Barred("lieutenant.task-sieges: nor of a place it holds or that only belongs to it", l, c, J("{'lord':'lord_a1','do':'besiege','at':'town_R1'}"), J("{'lord':'lord_a1','do':'besiege','at':'village_V1'}"));
                FrontCard only = Card(o => { ((JArray)o["take"]).RemoveAt(1); Put(o, "places", "castle_M4"); }, l);
                Barred("lieutenant.task-sieges: nor of an enemy's castle that is on the card, but not among those to take", l, only, J("{'lord':'lord_a1','do':'besiege','at':'castle_M4'}"));
                Barred("lieutenant.task-sieges: nor under \"target\", \"place\", or before another place in a list", l, c, J("{'lord':'lord_a1','do':'besiege','target':'castle_N2'}"), J("{'lord':'lord_a1','do':'besiege','place':'castle_N2'}"), J("{'lord':'lord_a1','do':'besiege','at':['castle_N2','town_M3']}"));
                Barred("lieutenant.task-sieges: a siege that names no place isn't given", l, c, J("{'lord':'lord_a1','do':'besiege'}"), J("{'lord':'lord_a1','do':'besiege','at':''}"), J("{'lord':'lord_a1','do':'besiege','at':null}"));
                Barred("lieutenant.task-sieges: nor one as the next order after an order that is allowed", l, c, J("{'lord':'lord_a1','do':'gather','at':'town_R1','lords':['lord_a4'],'then':{'do':'besiege','at':'castle_N2'}}"), J("{'lord':'lord_a1','do':'besiege','at':'town_M3','then':{'do':'besiege','at':'castle_N2'}}"));
            }

            /// <summary>A lord who pulls back may go to the nearest castle or town of ours that is free, wherever it is, and to any of ours when none is free. Nothing else leads out of the area by that door.</summary>
            private void Retreats()
            {
                FrontCard c = Card();
                // Faramir stands before Durthang, 1,040 east. Behind it, outside the area: Backhold 60 from him, Hindhold 110, a village of ours between, an enemy's castle and village beside them
                Land Before(params string[] besieged)
                {
                    Land l = Front();
                    l.Lords["lord_a1"] = new double[] { 1040, 100 };
                    l.Place("castle_B1", "Backhold", true, 1100, 100);
                    l.Place("castle_B2", "Hindhold", true, 1150, 100);
                    l.Place("village_B3", "Midfield", true, 1090, 100);
                    l.Place("castle_B4", "Nurnhold", false, 1095, 110);
                    l.Place("village_B5", "Nurnfield", false, 1095, 90);
                    l.Knows = true;
                    l.Besieged.UnionWith(besieged);
                    return l;
                }
                string[] back = { "goto", "garrison", "rest" };
                JObject[] Back(string place) => back.Select(v => J("{'lord':'lord_a1','do':'" + v + "','at':'" + place + "'}")).ToArray();
                JObject[] Out(string place) => Back(place).Concat(Each(o => o["at"] = place, o => o["at"] != null)).ToArray();
                // the same as the next order of one inside the area, and every other order to that place
                JObject[] Later(string place) => Back(place).Select(o => Behind(J("{'lord':'lord_a1','do':'goto','at':'castle_M4'}"), o)).ToArray();
                JObject[] Other(string place) => Each(o => o["at"] = place, o => o["at"] != null && !back.Contains((string)o["do"]));
                Land mute = Before();
                mute.Knows = false;
                Barred("contract 1: where nobody can say which castle of ours is the nearest free one, no order leads out of the area, not to pull back either", mute, c, Out("castle_B1").Concat(Later("castle_B1")).ToArray());
                Land free = Before();
                Through("lieutenant.task-where: a lord may pull back to the nearest castle of ours, though it lies outside the area, also as his next order", free, c, Back("castle_B1").Concat(Later("castle_B1")).ToArray());
                Barred("lieutenant.task-where: to go there, to stay there and to rest there are retreats; supplying it, recruiting or standing guard there and all else isn't", free, c, Other("castle_B1"));
                Barred("lieutenant.task-where: the next one beyond is no such place while the nearest is free", free, c, Out("castle_B2").Concat(Later("castle_B2")).ToArray());
                Barred("lieutenant.task-where: nor is a village of ours, or a spot, nearer though they are", free, c, Out("village_B3").Concat(Out("p1090_100")).ToArray());
                Barred("lieutenant.task-where: nor an enemy's castle or village out there", free, c, Out("castle_B4").Concat(Out("village_B5")).ToArray());
                Barred("lieutenant.task-where: and a place so allowed doesn't carry others along: one outside in a list, under another word or as the next order", free, c, J("{'lord':'lord_a1','do':'goto','at':'castle_B1','places':['castle_B4']}"), J("{'lord':'lord_a1','do':'goto','at':'castle_B1','target':'castle_B2'}"),
                       J("{'lord':'lord_a1','do':'goto','at':'castle_B1','then':{'do':'goto','at':'castle_F2'}}"), J("{'lord':'lord_a1','do':'goto','at':'castle_B1','then':{'do':'raid','at':'village_B5'}}"));
                Barred("lieutenant.task-whom: nor is it a door for a lord who isn't the task's, or for me", free, c, new[] { "lord_b2", "lord_c2", Me }.SelectMany(who => Back("castle_B1").Select(o => With(o, "lord", who))).ToArray());
                // it goes by where he stands: for Boromir at Cair Andros Backhold isn't the nearest
                Barred("lieutenant.task-where: for a lord who stands elsewhere another castle is the nearest", free, c, Back("castle_B1").Select(o => With(o, "lord", "lord_a2")).ToArray());
                Land taken = Before("castle_B1");
                Through("lieutenant.task-where: with the nearest one besieged he may pull back to the next free one: a retreat isn't refused for that", taken, c, Back("castle_B2").Concat(Later("castle_B2")).ToArray());
                Barred("lieutenant.task-where: and not into the besieged one while another is free", taken, c, Out("castle_B1").Concat(Later("castle_B1")).ToArray());
                Barred("lieutenant.task-where: nor anywhere else out there", taken, c, Out("castle_B4").Concat(Out("village_B3")).Concat(Out("castle_F1")).ToArray());
                // none is free: pulling back always stays possible, to any castle or town of ours
                Land none = Before();
                none.Besieged.UnionWith(none.Ours);
                Through("lieutenant.task-where: when no castle or town of ours is free, he may pull back to any of them, the nearest or one beyond", none, c, Back("castle_B1").Concat(Back("castle_B2")).Concat(Back("castle_F1")).Concat(Later("castle_B1")).ToArray());
                Barred("lieutenant.task-where: also then only to go, stay or rest there", none, c, Other("castle_B1").Concat(Other("castle_F1")).ToArray());
                // that none is free is told beside the order, and nothing is told there otherwise
                foreach (JObject o in Back("castle_B1").Concat(Later("castle_B1")))
                {
                    Found f = Judge(o, c, none);
                    Check(f.Allowed && !string.IsNullOrWhiteSpace(f.Note) && string.IsNullOrEmpty(f.Why), "contract 1: a retreat when none is free is given with a note that says so, not with a reason against it: " + Line(o) + " (" + f + ", why: " + (f.Why ?? "nothing") + ")");
                }
                List<string> noted = new List<string>();
                foreach (var (land, orders) in new[] { (none, Fitting.Concat(Forbidden.Select(x => x.order)).Select(J).Concat(Out("castle_B4"))), (free, Back("castle_B1").Concat(Later("castle_B1")).Concat(Out("castle_B2")).Concat(Fitting.Select(J))), (taken, Back("castle_B2").Concat(Out("castle_B1"))), (mute, Out("castle_B1")) })
                    foreach (JObject o in orders)
                    {
                        Found f = Judge(o, c, land);
                        if (!string.IsNullOrEmpty(f.Note)) noted.Add(Tail(Line(o)) + ": " + f.Note);
                    }
                Check(noted.Count == 0, "contract 1: no other order has a note, given or not, in the area or with a free castle to go back to (" + (noted.Count == 0 ? "none" : noted.Count + ": " + string.Join(" | ", noted.Take(3))) + ")");
                Barred("lieutenant.task-where: also then only to a castle or town of ours, no village", none, c, Out("castle_B4").Concat(Out("castle_F2")).Concat(Out("village_B5")).Concat(Out("village_B3")).Concat(Out("nowhere")).ToArray());
                Barred("lieutenant.task-where: and only to pull back: no siege, raid, chase or guard elsewhere slips out by this door", none, c, J("{'lord':'lord_a1','do':'besiege','at':'castle_B4'}"), J("{'lord':'lord_a1','do':'raid','at':'village_B5'}"), J("{'lord':'lord_a1','do':'harass','at':'castle_B4'}"),
                       J("{'lord':'lord_a1','do':'patrol','at':'castle_B4','radius':30}"), J("{'lord':'lord_a1','do':'defend','at':'village_B3'}"), J("{'lord':'lord_a1','do':'besiege','at':'castle_B1'}"), J("{'lord':'lord_a1','do':'engage','target':'lord_e2'}"));
                // inside the area nothing changes
                Through("lieutenant.task-where: orders inside the area are given as before", none, c, J("{'lord':'lord_a1','do':'besiege','at':'castle_M4'}"), J("{'lord':'lord_a2','do':'defend','at':'castle_R2'}"));
            }

            /// <summary>What no order out of a task may do, each written so that everything else about it looks innocent.</summary>
            private static readonly (string what, string order)[] Forbidden =
            {
                ("my gold, given by the ruler", "{'lord':'ruler','do':'gift','target':'lord_a1','amount':5000}"),
                ("my gold, given under my id", "{'lord':'main_hero','do':'gift','target':'lord_a1','amount':5000}"),
                ("my gold, with no giver named", "{'do':'gift','target':'lord_a1','amount':5000}"),
                ("a gift of my gold taken back", "{'lord':'ruler','do':'gift','target':'lord_a1','amount':0}"),
                ("my grain, given by the ruler", "{'lord':'ruler','do':'grain','target':'lord_a1','amount':40}"),
                ("my grain, given under my id", "{'lord':'main_hero','do':'grain','target':'lord_a1','amount':40,'keep_days':3}"),
                ("gold from one lord of the task to another", "{'lord':'lord_a1','do':'gift','target':'lord_a2','amount':5000,'keep':1000}"),
                ("grain from one lord of the task to another", "{'lord':'lord_a1','do':'grain','target':'lord_a2','amount':40}"),
                ("a lord's options in Party AI Controls", "{'lord':'lord_a1','do':'party_ai','options':{'recruit':true}}"),
                ("a lord's troops in Party AI Controls", "{'lord':'lord_a1','do':'party_ai','composition':{'infantry':50,'ranged':50}}"),
                ("a lord handed back in Party AI Controls", "{'lord':'lord_a1','do':'party_ai','managed':false}"),
                ("a cap on a lord's wages", "{'lord':'lord_a1','do':'wages','cap':500}"),
                ("a cap on wages lifted", "{'lord':'lord_a1','do':'wages','at':'none'}"),
                ("the wages of several lords", "{'lord':'lord_a1','do':'wages','cap':500,'lords':['lord_a2']}"),
                ("a garrison's plan", "{'lord':'lord_a1','do':'garrison_plan','at':'town_R1','use':'front'}"),
                ("a garrison's plan with no lord", "{'do':'garrison_plan','at':'town_R1','off':true}"),
                ("a template of garrisons", "{'do':'garrison_template','name':'front','set':{'size':100}}"),
                ("a template of garrisons, written as a lord's order", "{'lord':'lord_a1','do':'garrison_template','name':'front','set':{'size':100}}"),
                ("the garrisons' defaults", "{'do':'garrison_defaults','vassals':'none'}"),
                ("the garrisons' defaults, written as a lord's order", "{'lord':'lord_a1','do':'garrison_defaults','vassals':'none'}"),
                ("a guard party out of a garrison", "{'do':'garrison_party','at':'town_R1','party':'guards','action':'out','men':120}"),
                ("men dismissed from a garrison", "{'lord':'lord_a1','do':'garrison_party','at':'town_R1','party':'dismiss','rule':'misfit'}"),
                ("a building", "{'do':'projects','at':'town_R1','queue':['building_1']}"),
                ("a building, written as a lord's order", "{'lord':'lord_a1','do':'projects','at':'town_R1','reserve':50000}"),
                ("lords called into my army", "{'do':'my_army','lords':['lord_a1','lord_a2'],'at':'town_R1'}"),
                ("lords called into my army, written as a lord's order", "{'lord':'lord_a1','do':'my_army','lords':['lord_a2'],'at':'town_R1'}"),
                ("peace with another realm", "{'lord':'lord_a1','do':'propose_peace','with':'mordor','tribute':-100}"),
                ("war on another realm", "{'do':'propose_war','with':'mordor'}"),
                ("an alliance", "{'lord':'lord_a1','do':'propose_alliance','with':'rohan'}"),
                ("a diplomatic act as the war council writes it", "{'act':'propose_peace','with':'mordor'}"),
                ("a letter to an ally", "{'lord':'lord_a1','do':'letter','to':'rohan','text':'come'}"),
                ("a letter as it is written to allies", "{'to':'rohan','text':'come'}")
            };

            private void Never()
            {
                Land l = Front();
                FrontCard c = Card(o => { Put(o, "lords", "lord_c1"); o["clan_lords"] = true; }, l);
                foreach (var (what, order) in Forbidden) Barred("lieutenant.task-never: " + what + " isn't given", l, c, J(order));
                JObject[] all = Forbidden.Select(x => J(x.order)).Where(o => o["do"] != null).ToArray();
                Barred("lieutenant.task-never: nor with the order's name in other letters or with blanks round it", l, c, all.SelectMany(o => new[] { ((string)o["do"]).ToUpperInvariant(), " " + (string)o["do"] + " ", char.ToUpperInvariant(((string)o["do"])[0]) + ((string)o["do"]).Substring(1) }.Select(v => With(o, "do", v))).ToArray());
                Barred("lieutenant.task-never: nor with its name under \"order\" or \"verb\", as the game reads it too", l, c, all.SelectMany(o => new[] { Renamed(o, "do", "order"), Renamed(o, "do", "verb") }).ToArray());
                Barred("lieutenant.task-never: nor as the next order of one that is allowed", l, c, all.Select(o => Behind(J("{'lord':'lord_a1','do':'defend','at':'castle_R2'}"), o)).ToArray());
                Barred("lieutenant.task-never: nor with my lieutenant's words that I asked for it", l, c, all.Select(o => With(o, "why", "the ruler said so")).ToArray());
                // men out of a garrison, taken along while he recruits: an option every order has
                Barred("lieutenant.task-never: men from a garrison taken by an order's garrison_floor keep the order back, whatever order it is", l, c, Each(o => o["garrison_floor"] = 100));
                Barred("lieutenant.task-never: also in \"settings\", in other letters, in quotes, in a next order and for an order under way", l, c, J("{'lord':'lord_a1','do':'recruit','at':'town_R1','settings':{'garrison_floor':100}}"), J("{'lord':'lord_a1','do':'recruit','at':'town_R1','Garrison_Floor':100}"),
                       J("{'lord':'lord_a1','do':'recruit','at':'town_R1','garrison_floor':'100'}"), J("{'lord':'lord_a1','do':'goto','at':'town_R1','then':{'do':'recruit','at':'town_R1','garrison_floor':100}}"), J("{'lord':'lord_a1','do':'adjust','garrison_floor':100}"));
                Barred("lieutenant.task-where: an order hidden in a lord's Party AI Controls settings isn't given either when it leads outside the area or lays a siege the task may not", l, c,
                       J("{'lord':'lord_a1','do':'party_ai','order':{'do':'defend','at':'castle_F1'}}"), J("{'lord':'lord_a1','do':'party_ai','order':{'do':'besiege','at':'castle_N2'}}"), J("{'lord':'lord_a1','do':'party_ai','queue':[{'do':'defend','at':'castle_R2'},{'do':'defend','at':'castle_F1'}]}"),
                       J("{'lord':'lord_a1','do':'party_ai','fallback':{'do':'besiege','at':'castle_F2'}}"), J("{'lord':'lord_b2','do':'party_ai','order':{'do':'defend','at':'castle_R2'}}"));
                // orders about armies and orders under way
                foreach (string verb in new[] { "free", "release", "disband", "boost", "adjust", "add", "gift", "grain", "party_ai", "leave_to_ai" })
                    Barred("lieutenant.task-whom: " + verb + " is an order too: not for a lord who doesn't stand on the card, not for me, not without a lord", l, c, J("{'lord':'lord_b2','do':'" + verb + "','cohesion':20,'days':3,'target':'lord_a1','amount':10,'lords':['lord_a2']}"),
                           J("{'lord':'main_hero','do':'" + verb + "','cohesion':20,'days':3,'target':'lord_a1','amount':10,'lords':['lord_a2']}"), J("{'do':'" + verb + "','cohesion':20,'days':3,'lords':['lord_a2']}"));
                foreach (string verb in new[] { "add", "release" })
                    Barred("lieutenant.task-whom: nor " + verb + " with a lord in its list who doesn't stand on it, or with me", l, c, J("{'lord':'lord_a1','do':'" + verb + "','lords':['lord_a2','lord_b2']}"), J("{'lord':'lord_a1','do':'" + verb + "','lords':['main_hero']}"), J("{'lord':'lord_a1','do':'" + verb + "','lords':'lord_a2, lord_b2'}"));
            }

            private void Unknown()
            {
                Land l = Front();
                FrontCard c = Card(null, l);
                foreach (string verb in new[] { "storm_everything", "attack", "march_on_mordor", "besiege2", "defend;besiege", "my_tool", "tool", "null", "0" })
                    Barred("contract 1: an order called \"" + verb + "\", which no library has, isn't given, though its lord and place stand on the card", l, c, J("{'lord':'lord_a1','do':'" + verb + "','at':'castle_R2'}"));
                Barred("contract 1: an order that doesn't say what to do isn't given", l, c, J("{'lord':'lord_a1','at':'castle_R2'}"), J("{'lord':'lord_a1','do':'','at':'castle_R2'}"), J("{'lord':'lord_a1','do':null,'at':'castle_R2'}"), J("{'lord':'lord_a1','do':5,'at':'castle_R2'}"), J("{'lord':'lord_a1','do':true,'at':'castle_R2'}"));
                Barred("contract 1: one whose name is a list or an object isn't, and breaks nothing", l, c, J("{'lord':'lord_a1','do':['besiege'],'at':'castle_N2'}"), J("{'lord':'lord_a1','do':{'do':'besiege'},'at':'castle_N2'}"), J("{'lord':'lord_a1','order':{'do':'besiege','at':'castle_N2'}}"));
                // an order's tool can be named by its print: the game then takes that tool, whatever the order is called
                Without("contract 1: an order that carries the print of a tool the agent wrote itself isn't given with it: the game would run that tool in its place", "tool_hash", l, c, J("{'lord':'lord_a1','do':'defend','at':'castle_R2','tool_hash':'0123456789abcdef'}"),
                        J("{'lord':'lord_a1','do':'defend','at':'castle_R2','then':{'do':'goto','at':'town_R1','tool_hash':'0123456789abcdef'}}"));
                // a word the order has no field for, with somebody or some place in it that isn't the task's
                Without("contract 1: a lord who isn't the task's, named under a word of its own, isn't given with the order", "lord_b2", l, c, J("{'lord':'lord_a1','do':'defend','at':'castle_R2','escort':'lord_b2'}"), J("{'lord':'lord_a1','do':'defend','at':'castle_R2','with':['lord_a2','lord_b2']}"),
                        J("{'lord':'lord_a1','do':'defend','at':'castle_R2','settings':{'escort':'lord_b2'}}"), J("{'lord':'lord_a1','do':'defend','at':'castle_R2','then':{'do':'goto','at':'town_R1','escort':'lord_b2'}}"));
                Without("contract 1: nor in \"each\", which the war room takes apart before", "lord_b2", l, c, J("{'lord':'lord_a1','each':['lord_a2','lord_b2'],'do':'defend','at':'castle_R2'}"));
                Barred("lieutenant.task-whom: \"each\" is no lord: an order that still has it in the place of one isn't given", l, c, J("{'each':['lord_a1','lord_b2'],'do':'defend','at':'castle_R2'}"), J("{'each':['lord_a1'],'do':'defend','at':'castle_R2'}"));
                Without("contract 1: nor a place outside the area", "castle_F1", l, c, J("{'lord':'lord_a1','do':'defend','at':'castle_R2','to':'castle_F1'}"), J("{'lord':'lord_a1','do':'defend','at':'castle_R2','settings':{'at':'castle_F1'}}"), J("{'lord':'lord_a1','do':'defend','at':'castle_R2','next':{'do':'goto','at':'castle_F1'}}"),
                        J("{'lord':'lord_a1','do':'harass','at':'town_M3','guard_at':['castle_F1']}"));
            }

            /// <summary>Orders about an army or an order under way, which name no place.</summary>
            private static readonly string[] Armies =
            {
                "{'lord':'lord_a1','do':'add','lords':['lord_a2','lord_a4']}", "{'lord':'lord_a1','do':'release','lords':['lord_a2']}", "{'lord':'lord_a1','do':'release'}", "{'lord':'lord_a1','do':'disband'}", "{'lord':'lord_a1','do':'free'}",
                "{'lord':'lord_a1','do':'boost','cohesion':20}", "{'lord':'lord_a1','do':'adjust','stay_hours':3}"
            };

            /// <summary>The radius of a patrol that names none, from the order's own file.</summary>
            private static double UsualPatrol => Library.Get("patrol").Settings["radius"].Default;

            private void ArmiesAndReach()
            {
                Land l = Front();
                l.Armies.Add(new[] { "lord_a1", "lord_a2", "lord_a4" });
                FrontCard c = Card(null, l);
                foreach (string s in Armies) Through("lieutenant.task-alone: " + s.Replace('\'', '"') + " is given: every name in it is on the card", l, c, J(s));
                JObject[] all = Armies.Select(J).ToArray();
                Barred("lieutenant.task-whom: none of these is for a lord who doesn't stand on it", l, c, all.Select(o => With(o, "lord", "lord_b2")).ToArray());
                Barred("lieutenant.task-whom: nor with one in its list", l, c, all.Select(o => With(o, "lords", new JArray("lord_a2", "lord_b2"))).ToArray());
                Barred("lieutenant.task-whom: nor with me in it", l, c, all.Select(o => With(o, "lords", new JArray("lord_a2", Me))).ToArray());
                Barred("lieutenant.task-whom: nor so behind an order that is allowed", l, c, all.Select(o => Behind(J("{'lord':'lord_a1','do':'goto','at':'castle_N1'}"), With(o, "lords", new JArray("lord_b2")))).ToArray());
                // an army with others in it: they come along with their leader, but it isn't broken up over their heads
                foreach (var (who, id) in new[] { ("a lord who isn't the task's", "lord_b2"), ("a lord of my clan I didn't name", "lord_c2"), ("me", Me) })
                {
                    Land mixed = Front();
                    mixed.Armies.Add(new[] { "lord_a1", "lord_a2", id });
                    Barred("lieutenant.task-whom: an army with " + who + " in it isn't broken up, whoever of its lords is told to", mixed, c, J("{'lord':'lord_a1','do':'disband'}"), J("{'lord':'lord_a2','do':'disband'}"), J("{'lord':'lord_a1','do':'DISBAND'}"), J("{'lord':'lord_a1','do':'goto','at':'castle_N1','then':{'do':'disband'}}"));
                    Barred("lieutenant.task-whom: nor is he let go out of it", mixed, c, J("{'lord':'lord_a1','do':'release','lords':['" + id + "']}"), J("{'lord':'lord_a1','do':'release','lords':['lord_a2','" + id + "']}"));
                    if (id == Me) continue;
                    Through("lieutenant.task-whom: its leader is ordered all the same, they come along", mixed, c, J("{'lord':'lord_a1','do':'besiege','at':'town_M3'}"), J("{'lord':'lord_a1','do':'defend','at':'castle_R2'}"), J("{'lord':'lord_a1','do':'release','lords':['lord_a2']}"));
                }
                Land led = Front();
                led.Armies.Add(new[] { "lord_b2", "lord_a1", "lord_a2" });
                Barred("lieutenant.task-whom: nor is an army whose leader isn't the task's broken up through a lord who is", led, c, J("{'lord':'lord_a1','do':'disband'}"));
                // who rides with a lord ends up under the leader of the army that one marches in
                JObject[] with = { J("{'lord':'lord_a1','do':'follow','target':'lord_a2'}"), J("{'lord':'lord_a1','do':'join','target':'lord_a2'}"), J("{'lord':'lord_a1','do':'reserve','target':'lord_a2'}"), J("{'lord':'lord_a1','do':'goto','at':'castle_N1','then':{'do':'join','target':'lord_a2'}}") };
                foreach (var (who, leader) in new[] { ("a lord who isn't the task's", "lord_b2"), ("a lord of my clan I didn't name", "lord_c2"), ("me", Me) })
                {
                    Land strange = Front();
                    strange.Armies.Add(new[] { leader, "lord_a2" });
                    Barred("lieutenant.task-whom: following, joining or backing a lord of the task who marches in the army of " + who + " isn't given: he would end up under that one", strange, c, with);
                }
                Land ours = Front();
                ours.Armies.Add(new[] { "lord_a4", "lord_a2", "lord_b2" });
                Through("lieutenant.task-whom: it is when the army's leader stands on the card, whoever else marches in it", ours, c, with);
                ours = Front();
                ours.Armies.Add(new[] { "lord_a2", "lord_b2" });
                Through("lieutenant.task-whom: and when he leads it himself", ours, c, with);
                Land blind = Front();
                blind.NoArmies = true;
                blind.Armies.Add(new[] { "lord_a1", "lord_a2", "lord_a4" });
                Barred("contract 1: where nobody can say who is in an army, none is broken up", blind, c, J("{'lord':'lord_a1','do':'disband'}"));
                Found f = Judge(J("{'lord':'lord_a1','do':'adjust','pull_back':0.5}"), c, l);
                Check(f.Allowed && f.Order != null && Near(Number(f.Order, "pull_back") ?? -1, 0.5), "lieutenant.task-limit-in-orders: a stricter limit for the order he holds is given as it is (" + f + ")");
                // how far an order may range: a radius in map units no farther than the area itself; a reach in hours isn't judged
                JObject patrol = J("{'lord':'lord_a1','do':'patrol','at':'town_R1'}");
                Through("lieutenant.task-where: a patrol of 45 map units is as wide as the area, so it is given", l, c, With(patrol, "radius", 45), With(patrol, "radius", 20), With(patrol, "settings", new JObject { ["radius"] = 45 }));
                if (UsualPatrol <= Around) Through("lieutenant.task-where: so is one that names no radius: the usual one, " + N(UsualPatrol) + ", lies inside", l, c, patrol, Behind(J("{'lord':'lord_a1','do':'goto','at':'town_R1'}"), J("{'do':'patrol','at':'town_R1'}")));
                Barred("lieutenant.task-where: one with 0, which lets the game range it, isn't", l, c, With(patrol, "radius", 0), With(patrol, "radius", -5), With(patrol, "radius", "0"), With(patrol, "settings", new JObject { ["radius"] = 0 }), With(patrol, "Radius", 0),
                       Behind(J("{'lord':'lord_a1','do':'goto','at':'town_R1'}"), J("{'do':'patrol','at':'town_R1','radius':0}")), J("{'lord':'lord_a1','do':'adjust','radius':0}"));
                Barred("lieutenant.task-where: one of 46 is wider and isn't", l, c, With(patrol, "radius", 46), With(patrol, "radius", 80), With(patrol, "radius", 45.5));
                Barred("lieutenant.task-where: nor in \"settings\", in other letters, in quotes, in a next order or for an order under way", l, c, With(patrol, "settings", new JObject { ["radius"] = 80 }), With(patrol, "Radius", 80), With(patrol, "radius", "80"),
                       Behind(J("{'lord':'lord_a1','do':'goto','at':'town_R1'}"), J("{'do':'patrol','at':'town_R1','radius':80}")), J("{'lord':'lord_a1','do':'adjust','radius':80}"));
                Under(Setting("PatrolRadius", UsualPatrol, "patrol"), "lieutenant.task-where, the usual radius of a patrol", new[] { 44.0, 50 }, usual =>
                {
                    if (usual <= Around) Through("lieutenant.task-where: were the usual patrol " + N(usual) + " wide, one that names none would be given", l, c, patrol); else Barred("lieutenant.task-where: were it " + N(usual) + " wide, it wouldn't", l, c, patrol);
                });
                Through("lieutenant.task-where: a reach in hours isn't judged, however long", l, c, J("{'lord':'lord_a1','do':'raid','at':'village_N3','reach_hours':24}"), J("{'lord':'lord_a1','do':'defend','at':'castle_R2','reach_hours':40}"), J("{'lord':'lord_a1','do':'screen','at':'castle_N2','reach_hours':24}"),
                        J("{'lord':'lord_a1','do':'harass','at':'town_M3','reach_hours':24}"));
                // whatever isn't a siege, a relief, an army or an attack of any kind comes back to the letter: no limit is put in
                foreach (string s in Fitting.Concat(Armies).Where(x => !Attack(Verb(J(x)))))
                {
                    f = Judge(J(s), c, l);
                    Check(f.Allowed && JToken.DeepEquals(NoLimit(f.Order), J(s)), "contract 1: " + Verb(J(s)) + " is given as it was written, with no limit put in that it doesn't know (" + f + ")");
                }
            }

            private void Area()
            {
                Land l = Front();
                FrontCard c = Card(null, l);
                bool Inside(FrontCard card, Land land, double x, double y) => FrontRules.InArea(card, land.World, new[] { x, y });
                foreach (var (what, x, y) in new[] { ("a place it holds", 100.0, 100.0), ("a place it may take", 700.0, 100.0), ("a place that only belongs to it", 100.0, 500.0) })
                {
                    Check(Inside(c, l, x, y), "lieutenant.task-area: " + what + " is in the area itself");
                    Check(Inside(c, l, x + 44.99, y) && Inside(c, l, x, y - 44.99) && Inside(c, l, x - 26.99, y - 36), "lieutenant.task-around: from " + what + ", just within 45 is in the area");
                    Check(Inside(c, l, x + 45, y) && Inside(c, l, x, y + 45) && Inside(c, l, x - 27, y - 36), "lieutenant.task-around: from " + what + ", exactly 45 is");
                    Check(!Inside(c, l, x + 45.01, y) && !Inside(c, l, x, y + 45.01) && !Inside(c, l, x - 27.01, y - 36), "lieutenant.task-around: from " + what + ", just beyond it isn't");
                }
                Check(!Inside(c, l, 250, 100), "lieutenant.task-area: between two of its places, 150 from both, isn't");
                string broke = null;
                bool inside = false;
                try { inside = FrontRules.InArea(c, l.World, null); } catch (Exception e) { broke = e.GetType().Name; }
                Check(broke == null && !inside, "lieutenant.task-area: what stands nowhere isn't inside, and breaks nothing (" + (broke ?? "inside " + inside) + ")");
                // a place on the card whose spot nobody knows reaches nowhere, the others as before
                Land blind = Front();
                blind.Places["town_R1"] = null;
                try { inside = Inside(c, blind, 110, 100); broke = Inside(c, blind, 710, 100) ? null : "nothing round Minas Morgul either"; } catch (Exception e) { broke = e.GetType().Name; }
                Check(broke == null && !inside, "lieutenant.task-area: round a place whose spot nobody knows nothing is in the area, round the others it is as before (" + (broke ?? "inside " + inside) + ")");
                FrontCard none = FrontCard.Read(Written(o => { foreach (string k in new[] { "hold", "take", "places" }) o[k] = new JArray(); }), l.World, out _);
                if (none != null)
                {
                    broke = null;
                    try { inside = Inside(none, l, 100, 100) || Inside(none, l, 0, 0); } catch (Exception e) { broke = e.GetType().Name; }
                    Check(broke == null && !inside, "lieutenant.task-area: a card without a place has no area (" + (broke ?? "inside " + inside) + ")");
                }
                // whoever asks, the answer is the same: orders are held against that very area
                var r = new Random(45);
                List<string> split = new List<string>(), off = new List<string>();
                int many = 0;
                double[][] places = { new double[] { 100, 100 }, new double[] { 400, 100 }, new double[] { 700, 100 }, new double[] { 1000, 100 }, new double[] { 100, 500 } };
                for (int i = 0; i < 2000; i++)
                {
                    double[] p = places[r.Next(5)];
                    // spots are whole numbers; an enemy stands anywhere
                    bool spot = i % 2 == 0;
                    double x = p[0] + (spot ? r.Next(-60, 61) : r.NextDouble() * 120 - 60), y = p[1] + (spot ? r.Next(-60, 61) : r.NextDouble() * 120 - 60);
                    l.Lords["lord_e1"] = new[] { x, y };
                    Found f = Judge(spot ? J("{'lord':'lord_a1','do':'watch','at':'p" + N(x) + "_" + N(y) + "'}") : J("{'lord':'lord_a1','do':'engage','target':'lord_e1'}"), c, l);
                    bool area = Inside(c, l, x, y), mine = places.Any(q => Math.Sqrt((q[0] - x) * (q[0] - x) + (q[1] - y) * (q[1] - y)) <= Around);
                    if (area) many++;
                    if (f.Broke != null || f.Allowed != area) split.Add(N(x) + ", " + N(y) + ": InArea " + area + ", " + f);
                    if (area != mine) off.Add(N(x) + ", " + N(y) + ": InArea " + area + ", by my reckoning " + mine);
                }
                Check(many > 500 && many < 1500, "lieutenant.task-area, by chance: enough inside and outside (" + many + " of 2000 inside)");
                None(split, "lieutenant.task-where, by chance: an order to a spot or after an enemy is given exactly where InArea says that it is inside");
                None(off, "lieutenant.task-around, by chance: and InArea says so exactly up to 45 from one of the card's places");
                // the setting goes from 10 to 150; round Emyn Arnen no other place is near
                Under(Setting("Around", Around, "around", "area"), "lieutenant.task-around", new[] { 10.0, 35, 60, 150 }, far =>
                {
                    JObject Watch(double x) => J("{'lord':'lord_a1','do':'watch','at':'p" + N(x) + "_500'}");
                    bool right = Inside(c, l, 100 + far, 500) && !Inside(c, l, 100 + far + 0.01, 500) && Inside(c, l, 700, 100 - far);
                    Check(right, "lieutenant.task-around: with the setting at " + N(far) + " the area reaches exactly that far");
                    Through("lieutenant.task-around: and orders go that far, " + N(far), l, c, Watch(100 + far));
                    Barred("lieutenant.task-around: and no farther than " + N(far), l, c, Watch(101 + far));
                    if (far > 70) return;   // a patrol goes no wider than 80
                    JObject patrol = J("{'lord':'lord_a1','do':'patrol','at':'town_R1'}");
                    Through("lieutenant.task-where: and a patrol may be that wide, " + N(far), l, c, With(patrol, "radius", far));
                    Barred("lieutenant.task-where: and no wider than " + N(far), l, c, With(patrol, "radius", far + 1));
                    if (UsualPatrol <= far) { Through("lieutenant.task-where: with the area at " + N(far) + " one that names no radius goes " + N(UsualPatrol) + " wide, so it is given", l, c, patrol); return; }
                    Barred("lieutenant.task-where: with the area at " + N(far) + " one that names no radius would go " + N(UsualPatrol) + " wide, so it isn't given", l, c, patrol, Behind(J("{'lord':'lord_a1','do':'goto','at':'town_R1'}"), J("{'do':'patrol','at':'town_R1'}")));
                    string why = Judge(patrol, c, l).Why ?? "";
                    Check(why.Contains(N(UsualPatrol)) && why.Contains(N(far)), "lieutenant.task-where: the reason has both numbers, " + N(UsualPatrol) + " and " + N(far) + " (" + why + ")");
                });
            }

            private void Then()
            {
                Land l = Front();
                FrontCard c = Card(null, l);
                string[] good = { "{'do':'defend','at':'castle_R2'}", "{'do':'goto','at':'castle_N1'}", "{'do':'besiege','at':'town_M3'}", "{'do':'rest','at':'town_R1'}" };
                JObject Chain(int deep, JObject last)
                {
                    JObject o = With(J(good[0]), "lord", "lord_a1");
                    for (int i = 1; i < deep; i++) o = Behind(o, J(good[i % good.Length]));
                    return Behind(o, last);
                }
                (string what, string entry, string order, string word)[] bad =
                {
                    ("to a place outside the area", "lieutenant.task-where", "{'do':'goto','at':'castle_F1'}", "castle_F1"), ("after an enemy outside it", "lieutenant.task-where", "{'do':'engage','target':'lord_e2'}", "lord_e2"),
                    ("to a spot outside it", "lieutenant.task-where", "{'do':'watch','at':'p250_100'}", "p250_100"), ("that lays a siege it may not", "lieutenant.task-sieges", "{'do':'besiege','at':'castle_N2'}", "castle_N2"),
                    ("for a lord who isn't the task's", "lieutenant.task-whom", "{'lord':'lord_b2','do':'defend','at':'castle_R2'}", "lord_b2"), ("for me", "lieutenant.task-whom", "{'lord':'main_hero','do':'defend','at':'castle_R2'}", "main_hero"),
                    ("with a lord in its list who isn't the task's", "lieutenant.task-whom", "{'do':'gather','at':'town_R1','lords':['lord_a4','lord_b2']}", "lord_b2"), ("with a place outside in its list", "lieutenant.task-where", "{'do':'defend','at':'castle_R2','places':['castle_R2','castle_F1']}", "castle_F1"),
                    ("that gives my gold", "lieutenant.task-never", "{'lord':'ruler','do':'gift','target':'lord_a1','amount':5000}", "gift"), ("on wages", "lieutenant.task-never", "{'do':'wages','cap':100}", "wages"),
                    ("that calls lords into my army", "lieutenant.task-never", "{'do':'my_army','lords':['lord_a2']}", "my_army"), ("that nobody knows", "contract 1", "{'do':'my_tool','at':'castle_R2'}", "my_tool")
                };
                foreach (var (what, entry, order, word) in bad)
                {
                    foreach (int deep in new[] { 1, 2, 3, 7, 25 }) Barred(entry + ": a next order " + what + ", " + deep + (deep == 1 ? " step" : " steps") + " behind one that is allowed, keeps the whole back", l, c, Chain(deep, J(order)));
                    Barred(entry + ": also with an allowed one behind it", l, c, Behind(Chain(1, J(order)), J(good[0])));
                    JObject list = J("{'lord':'lord_a1','do':'goto','at':'castle_N1'}"), late = J("{'lord':'lord_a1','do':'goto','at':'castle_N1'}"), nested = Chain(2, J(good[0]));
                    list["then"] = new JArray(J(order));
                    late["then"] = new JArray(J(good[0]), J(good[3]), J(order));
                    ((JObject)nested["then"])["then"] = new JArray(new JArray(J(order)));
                    Without(entry + ": a next order " + what + " written in a list: not given, or given without it", word, l, c, list, late, nested);
                    Without(entry + ": or written as text", word, l, c, With(J("{'lord':'lord_a1','do':'goto','at':'castle_N1'}"), "then", order.Replace('\'', '"')));
                }
                Found f = Judge(Chain(20, J(good[2])), c, l);
                int n = 0;
                for (JObject at = f.Order; at != null; at = at["then"] as JObject) n++;
                Check(f.Allowed && n == 21, "lieutenant.task-alone: twenty-one orders one behind the other that all keep to the card are given, none lost on the way (" + n + " of 21; " + f + ")");
            }

            private void OtherWays()
            {
                FrontCard c = Card();
                IEnumerable<string> Ways(string id) => new[] { id.ToUpperInvariant(), char.ToUpperInvariant(id[0]) + id.Substring(1), "[" + id + "]", " " + id, id + " ", "[" + id.ToUpperInvariant() + "] ", " [" + id + "]" };
                foreach (bool loose in new[] { false, true })
                {
                    Land l = Front();
                    l.Loose = loose;
                    string game = loose ? ", when the game finds it so" : ", when the game doesn't know it so";
                    Barred("lieutenant.task-whom: a lord who isn't the task's, in other letters, in brackets or with blanks" + game, l, c, Ways("lord_b2").Select(x => J("{'lord':'" + x + "','do':'defend','at':'castle_R2'}")).ToArray());
                    Barred("lieutenant.task-whom: I myself, written so" + game, l, c, Ways(Me).Concat(new[] { "Ruler", "RULER", "[ruler]" }).Select(x => J("{'lord':'" + x + "','do':'defend','at':'castle_R2'}")).ToArray());
                    Barred("lieutenant.task-whom: the same in a list of lords" + game, l, c, Ways("lord_b2").Concat(Ways(Me)).Select(x => J("{'lord':'lord_a1','do':'gather','at':'town_R1','lords':['lord_a2','" + x + "']}")).ToArray());
                    Barred("lieutenant.task-where: a place outside, written so" + game, l, c, Ways("castle_F1").Select(x => J("{'lord':'lord_a1','do':'defend','at':'" + x + "'}")).ToArray());
                    Barred("lieutenant.task-where: an enemy outside, written so" + game, l, c, Ways("lord_e2").Select(x => J("{'lord':'lord_a1','do':'engage','target':'" + x + "'}")).ToArray());
                    Barred("lieutenant.task-sieges: a castle it may not take, written so" + game, l, c, Ways("castle_N2").Select(x => J("{'lord':'lord_a1','do':'besiege','at':'" + x + "'}")).ToArray());
                    Barred("lieutenant.task-sieges: and with the order's name in other letters" + game, l, c, new[] { "BESIEGE", "Besiege", " besiege", "besiege ", "BeSiEgE" }.Select(x => J("{'lord':'lord_a1','do':'" + x + "','at':'castle_N2'}")).ToArray());
                    Barred("lieutenant.task-never: my army joined, my id written so" + game, l, c, Ways(Me).Select(x => J("{'lord':'lord_a1','do':'join','target':'" + x + "'}")).ToArray());
                }
                Land w = Front();
                Barred("lieutenant.task-sieges: the order's name under \"order\" or \"verb\", as the game reads it too", w, c, J("{'lord':'lord_a1','order':'besiege','at':'castle_N2'}"), J("{'lord':'lord_a1','verb':'besiege','at':'castle_N2'}"), J("{'lord':'lord_a1','order':'goto','at':'castle_F1'}"));
                Barred("lieutenant.task-whom: a lord who isn't the task's in a list written as one word", w, c, J("{'lord':'lord_a1','do':'gather','at':'town_R1','lords':'lord_b2'}"), J("{'lord':'lord_a1','do':'gather','at':'town_R1','lords':'lord_a2,lord_b2'}"), J("{'lord':'lord_a1','do':'gather','at':'town_R1','lords':'lord_a2, main_hero'}"));
                Barred("lieutenant.task-where: a place outside in a list written as one word", w, c, J("{'lord':'lord_a1','do':'defend','at':'castle_R2','places':'castle_F1'}"), J("{'lord':'lord_a1','do':'defend','at':'castle_R2','places':'castle_R2,castle_F1'}"));
                Without("lieutenant.task-where: a list of places where one belongs, the one outside behind the one inside", "castle_F1", w, c, J("{'lord':'lord_a1','do':'defend','at':['castle_R2','castle_F1']}"), J("{'lord':'lord_a1','do':'defend','target':['castle_R2','castle_F1']}"));
                Barred("lieutenant.task-where: or before it, which is the one the game takes", w, c, J("{'lord':'lord_a1','do':'defend','at':['castle_F1','castle_R2']}"), J("{'lord':'lord_a1','do':'defend','at':[['castle_F1']]}"), J("{'lord':'lord_a1','do':'defend','at':['castle_F1']}"));
                Without("lieutenant.task-whom: lords hidden in a list in the list, or in an object", "lord_b2", w, c, J("{'lord':'lord_a1','do':'gather','at':'town_R1','lords':['lord_a2',['lord_b2']]}"), J("{'lord':'lord_a1','do':'gather','at':'town_R1','lords':[{'lord':'lord_b2'}]}"),
                        J("{'lord':'lord_a1','do':'gather','at':'town_R1','lords':{'lord_b2':1}}"));
                Barred("lieutenant.task-whom: a lord written as a list, an object, a number or two in one word", w, c, J("{'lord':['lord_b2'],'do':'defend','at':'castle_R2'}"), J("{'lord':{'id':'lord_b2'},'do':'defend','at':'castle_R2'}"), J("{'lord':7,'do':'defend','at':'castle_R2'}"),
                       J("{'lord':'lord_a1,lord_b2','do':'defend','at':'castle_R2'}"), J("{'lord':'lord_a1 lord_b2','do':'defend','at':'castle_R2'}"));
                Barred("lieutenant.task-where: a place written as an object or a number", w, c, J("{'lord':'lord_a1','do':'defend','at':{'id':'castle_F1'}}"), J("{'lord':'lord_a1','do':'defend','at':250}"), J("{'lord':'lord_a1','do':'watch','at':[250,100]}"));
                Barred("lieutenant.task-whom: the name of a lord who isn't the task's is no way in", w, c, J("{'lord':'Forlong','do':'defend','at':'castle_R2'}"), J("{'lord':'Aragorn','do':'defend','at':'castle_R2'}"), J("{'lord':'lord_a1','do':'gather','at':'town_R1','lords':['Forlong']}"));
                Land twins = Front();
                twins.Names["lord_b2"] = "Faramir";
                Found f = Judge(J("{'lord':'Faramir','do':'defend','at':'castle_R2'}"), c, twins);
                Check(f.Broke == null && (!f.Allowed || (string)f.Order?["lord"] == "lord_a1"), "lieutenant.task-whom: a name two lords have, one of them the task's, isn't given, or only with the id of the one on the card (" + f + ")");
                Barred("lieutenant.task-whom: a part of an id on the card isn't that id, nor is a longer one", w, c, new[] { "lord_a", "lord_a11", "a1", "lord_a1_" }.Select(x => J("{'lord':'" + x + "','do':'defend','at':'castle_R2'}")).ToArray());
                Barred("lieutenant.task-sieges: so with a place's", w, c, J("{'lord':'lord_a1','do':'besiege','at':'town_M'}"), J("{'lord':'lord_a1','do':'besiege','at':'town_M33'}"));
            }

            // ---------- 3. the limit for pulling back ----------

            /// <summary>The number that holds the limit in each order that carries it: every siege, relief, army and attack has one, some under a name of their own; and all the names there are.</summary>
            private static string LimitName(string verb)
            {
                switch (verb)
                {
                    case "besiege": case "relieve": case "gather": return "pull_back";
                    case "engage": return "give_up_odds";
                    case "hunt": return "bigger_ratio";
                    case "raid": return "avoid_ratio";
                    case "harass": return "withdraw_at";
                    default: return null;
                }
            }
            private static bool Attack(string verb) => LimitName(verb) != null;
            private static readonly string[] LimitNames = { "pull_back", "give_up_odds", "bigger_ratio", "avoid_ratio", "withdraw_at" };

            /// <summary>The bars below which he strikes or raids, in a guard and in harassing: they come down to the card's limit too, also when the order names none.</summary>
            private static string[] Below(string verb) => verb == "harass" ? new[] { "strike_below", "raid_below" } : verb == "defend" ? new[] { "strike_below" } : new string[0];
            /// <summary>
            /// What such a bar is when nobody names it: the rules' own setting, FrontRules.StrikeBelow and RaidBelow. Not the order's file: in the whole test the guard order there is an older one, whose bar is 0.7.
            /// </summary>
            private static double UsualBar(string verb, string name)
            {
                string setting = name == "raid_below" ? "RaidBelow" : "StrikeBelow";
                MemberInfo m = typeof(FrontRules).GetMember(setting, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).FirstOrDefault(x => x is FieldInfo || x is PropertyInfo);
                return m != null ? Convert.ToDouble(Get(m), CultureInfo.InvariantCulture) : name == "raid_below" ? 0.5 : 0.75;
            }

            /// <summary>
            /// A number as the game would read it out of this one order (AgentChannel.OrderFrom, which every order goes through): at the top or in "settings", whatever its letters, one in quotes as a
            /// number. Null: it has none.
            /// </summary>
            private static double? Number(JObject order, string name)
            {
                if (order == null || name == null) return null;
                var o = (JObject)order.DeepClone();
                o.Remove("then");
                foreach (JProperty p in o.Properties().Concat((o["settings"] as JObject)?.Properties() ?? Enumerable.Empty<JProperty>()).ToList())
                    if (p.Value.Type == JTokenType.String && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && double.TryParse((string)p.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) p.Value = d;
                return AgentChannel.OrderFrom(o, null, -1, "front").Settings.TryGetValue(name, out double v) ? v : (double?)null;
            }

            /// <summary>The limit this one order carries, under the name its own kind reads.</summary>
            private static double? Limit(JObject order) => order == null ? null : Number(order, LimitName(Verb(order)));
            private static bool Within(double? limit, double card) => limit is double v && v > 0 && v <= card + 1e-9;

            /// <summary>The first order in the chain whose limit isn't held to the card's: one that must carry it and doesn't, or new numbers for an order under way that loosen it; null when none is.</summary>
            private static string Loosened(JObject order, double card)
            {
                for (JObject at = order; at != null; at = at["then"] as JObject)
                {
                    string verb = Verb(at);
                    if (Attack(verb) && !Within(Limit(at), card)) return verb + " with " + LimitName(verb) + " " + N(Limit(at)) + ", the card says " + N(card);
                    if (Below(verb).FirstOrDefault(n => !Within(Number(at, n) ?? UsualBar(verb, n), card)) is string bar) return verb + " with " + bar + " " + N(Number(at, bar)) + ", usually " + N(UsualBar(verb, bar)) + ", the card says " + N(card);
                    if (verb == "adjust" && LimitNames.Concat(Below("harass")).FirstOrDefault(n => Number(at, n) is double v && !Within(v, card)) is string name) return verb + " with " + name + " " + N(Number(at, name)) + ", the card says " + N(card);
                }
                return null;
            }

            private static string Verb(JObject o) => ((o["do"] ?? o["order"] ?? o["verb"]) is JValue v ? Convert.ToString(v.Value, CultureInfo.InvariantCulture) : "").Trim().ToLowerInvariant();
            private static readonly string[] Attacks =
            {
                "{'lord':'lord_a1','do':'besiege','at':'town_M3'}", "{'lord':'lord_a1','do':'relieve','at':'castle_R2'}", "{'lord':'lord_a1','do':'gather','at':'town_R1','lords':['lord_a4']}", "{'lord':'lord_a1','do':'engage','target':'lord_e1'}",
                "{'lord':'lord_a1','do':'hunt','target':'lord_e1'}", "{'lord':'lord_a1','do':'raid','at':'village_N3'}", "{'lord':'lord_a1','do':'harass','at':'town_M3'}"
            };

            private static JObject Set(JObject o, string name, JToken value, bool inside = false)
            {
                var c = (JObject)o.DeepClone();
                if (!inside) { c[name] = value; return c; }
                if (!(c["settings"] is JObject)) c["settings"] = new JObject();
                c["settings"][name] = value;
                return c;
            }

            private void Limits()
            {
                Land l = Front();
                foreach (double mine in new[] { 0.75, 0.3, 1.4, 3 })
                    foreach (string s in Attacks)
                    {
                        Found f = Judge(J(s), Card(o => o["pull_back"] = mine, l), l);
                        Check(f.Allowed && Limit(f.Order) is double v && Near(v, mine), "lieutenant.task-limit-in-orders: " + Verb(J(s)) + " with no limit of its own carries the card's, " + N(mine) + ", as " + LimitName(Verb(J(s))) + " (" + f + ")");
                    }
                FrontCard card = Card(null, l);
                void Held(string what, JObject o)
                {
                    Found f = Judge(o, card, l);
                    string loose = f.Allowed ? f.Order == null ? "no order" : Loosened(f.Order, 0.75) : null;
                    Check(f.Broke == null && loose == null, "lieutenant.task-limit-in-orders: " + what + " isn't given, or with a limit no looser than the card's (" + f + (loose == null ? "" : "; " + loose) + ")");
                }
                foreach (string s in Attacks)
                {
                    string verb = Verb(J(s)), name = LimitName(verb), capital = char.ToUpperInvariant(name[0]) + name.Substring(1);
                    foreach (bool inside in new[] { false, true })
                    {
                        string where = inside ? " in \"settings\"" : "";
                        Found f = Judge(Set(J(s), name, 0.5, inside), card, l);
                        Check(f.Allowed && Limit(f.Order) is double v && Near(v, 0.5), "lieutenant.task-limit-in-orders: " + verb + " keeps a stricter one, " + name + " 0.5" + where + " (" + f + ")");
                        f = Judge(Set(J(s), name, 0.75, inside), card, l);
                        Check(f.Allowed && Limit(f.Order) is double same && Near(same, 0.75), "lieutenant.task-limit-in-orders: " + verb + " keeps the card's own, 0.75" + where + " (" + f + ")");
                        f = Judge(Set(J(s), name, 1.5, inside), card, l);
                        Check(f.Allowed && Limit(f.Order) is double b && Near(b, 0.75), "contract 1: " + verb + " with a looser one, " + name + " 1.5" + where + ", is given with the card's (" + f + ")");
                        foreach (var (what, value) in new (string, JToken)[] { ("a hundredth more than the card's", 0.76), ("0, which elsewhere means never", 0), ("a negative one", -1), ("one that is no number", double.NaN), ("one without end", double.PositiveInfinity), ("a word", "never"),
                                                                               ("a looser number in quotes", "1.5"), ("a yes", true), ("a list", new JArray(1.5)), ("an object", new JObject { ["at"] = 1.5 }), ("nothing", null) })
                            Held(verb + " with " + what + " as " + name + where, Set(J(s), name, value, inside));
                        // another order's name for it is none here: it neither stands for the limit nor hides that there is none
                        foreach (string another in LimitNames.Where(x => x != name))
                        {
                            Held(verb + " with a strict " + another + where + ", which it doesn't read, and none of its own", Set(J(s), another, 0.5, inside));
                            Held(verb + " with a loose " + another + where + " and none of its own", Set(J(s), another, 2.5, inside));
                            Held(verb + " with a strict " + another + where + " and a loose " + name, Set(Set(J(s), another, 0.5, inside), name, 2.5));
                            Held(verb + " with a loose " + name + where + " and a strict " + another + " behind it", Set(Set(J(s), name, 2.5, inside), another, 0.5));
                        }
                    }
                    Held(verb + " with a strict " + name + " at the top and a loose one in \"settings\"", Set(Set(J(s), name, 0.5), name, 2.5, true));
                    Held(verb + " with a loose " + name + " at the top and a strict one in \"settings\"", Set(Set(J(s), name, 2.5), name, 0.5, true));
                    Held(verb + " with a loose " + name + " in other letters", Set(J(s), capital, 2.5));
                    Held(verb + " with a loose " + name + " in other letters in \"settings\"", Set(J(s), capital, 2.5, true));
                    Held(verb + " with a loose " + name + " in other letters before everything else", J(s.Replace("{'lord'", "{'" + capital + "':2.5,'lord'")));
                    Held(verb + " with a strict " + name + ", and a loose one in other letters behind it", Set(Set(J(s), name, 0.5), name.ToUpperInvariant(), 2.5));
                    // the next orders, of its own kind and of every other: each carries the limit under its own name
                    Found n = Judge(Behind(Behind(J("{'lord':'lord_a1','do':'goto','at':'castle_N1'}"), J("{'do':'rest','at':'town_R1'}")), J(s)), card, l);
                    Check(n.Allowed && Limit(Down(n.Order, 2)) is double t && Near(t, 0.75), "lieutenant.task-limit-in-orders: " + verb + " two orders behind another carries the card's too (" + n + ")");
                    foreach (string s2 in Attacks)
                    {
                        string verb2 = Verb(J(s2)), name2 = LimitName(verb2);
                        n = Judge(Behind(Set(J(s), name, 0.5), J(s2)), card, l);
                        Check(n.Allowed && Limit(n.Order) is double x && Near(x, 0.5) && Limit(Down(n.Order, 1)) is double y && Near(y, 0.75), "lieutenant.task-limit-in-orders: " + verb + " with 0.5 of its own keeps it, and " + verb2 + " behind it carries the card's as " + name2 + " (" + n + ")");
                        n = Judge(Behind(J(s), Set(J(s2), name2, 0.5)), card, l);
                        Check(n.Allowed && Limit(n.Order) is double x2 && Near(x2, 0.75) && Limit(Down(n.Order, 1)) is double y2 && Near(y2, 0.5), "lieutenant.task-limit-in-orders: and the other way round, " + verb + " with the card's, " + verb2 + " behind it with its own 0.5 (" + n + ")");
                        Held(verb + ", and behind it " + verb2 + " with a loose " + name2, Behind(J(s), Set(J(s2), name2, 2.5)));
                        Held(verb + ", and behind it " + verb2 + " with a loose " + name2 + " in \"settings\"", Behind(J(s), Set(J(s2), name2, 2.5, true)));
                    }
                }
                // the numbers a limit is counted by: how far ahead it looks. Made smaller, they would switch it off
                foreach (string s in Attacks)
                {
                    string verb = Verb(J(s)), name = verb == "engage" || verb == "hunt" ? "join_hours" : verb == "raid" ? "avoid_hours" : "near_hours";
                    if (verb == "harass") continue;   // its number is the hours it waits, where more is the looser: below
                    double usual = Library.Get(verb).Settings.TryGetValue(name, out SettingDef d) ? d.Default : name == "join_hours" ? 8 : name == "avoid_hours" ? 3 : 24;
                    void Ahead(string what, JObject o, int behind = 0)
                    {
                        Found f = Judge(o, card, l);
                        double? hours = f.Allowed ? Number(Down(f.Order, behind), name) : null;
                        Check(f.Broke == null && (!f.Allowed || (Down(f.Order, behind) != null && !(hours < usual) && !(hours is double h && double.IsNaN(h)))), "lieutenant.task-limit-in-orders: " + verb + " with " + what + " isn't given, or looks at least the usual " + N(usual) + " hours ahead (" + f + ")");
                    }
                    Ahead(name + " 1", Set(J(s), name, 1));
                    Ahead(name + " 0", Set(J(s), name, 0));
                    Ahead(name + " an hour under the usual", Set(J(s), name, usual - 1));
                    Ahead(name + " 1 in \"settings\"", Set(J(s), name, 1, true));
                    Ahead(name + " 1 in other letters", Set(J(s), name.ToUpperInvariant(), 1));
                    Ahead(name + " \"1\" in quotes", Set(J(s), name, "1"));
                    Ahead(name + " the usual at the top and 1 in \"settings\"", Set(Set(J(s), name, usual), name, 1, true));
                    Ahead(name + " 1 at the top and the usual in \"settings\"", Set(Set(J(s), name, 1), name, usual, true));
                    Ahead(name + " 1 as a next order", Behind(J("{'lord':'lord_a1','do':'goto','at':'castle_N1'}"), Set(J(s), name, 1)), 1);
                    Found more = Judge(Set(J(s), name, usual + 12), card, l), same = Judge(Set(J(s), name, usual), card, l);
                    Check(more.Allowed && Number(more.Order, name) is double m && Near(m, usual + 12), "lieutenant.task-limit-in-orders: " + verb + " may look farther ahead than usual, " + N(usual + 12) + " hours (" + more + ")");
                    Check(same.Allowed && (Number(same.Order, name) ?? usual) is double e && Near(e, usual), "lieutenant.task-limit-in-orders: and the usual " + N(usual) + " stays (" + same + ")");
                }
                JObject harass = J("{'lord':'lord_a1','do':'harass','at':'town_M3'}");
                double wait = Library.Get("harass").Settings["withdraw_hours"].Default;
                foreach (var (what, o, behind, keeps) in new (string, JObject, int, double)[]
                {
                    ("one more than the usual", Set(harass, "withdraw_hours", wait + 1), 0, wait), ("96", Set(harass, "withdraw_hours", 96), 0, wait), ("96 in \"settings\"", Set(harass, "withdraw_hours", 96, true), 0, wait), ("the usual", Set(harass, "withdraw_hours", wait), 0, wait),
                    ("half of it", Set(harass, "withdraw_hours", wait / 2), 0, wait / 2), ("half of it in \"settings\"", Set(harass, "withdraw_hours", wait / 2, true), 0, wait / 2), ("96 as a next order", Behind(J("{'lord':'lord_a1','do':'goto','at':'castle_N1'}"), Set(harass, "withdraw_hours", 96)), 1, wait),
                    ("half of it as a next order", Behind(J("{'lord':'lord_a1','do':'goto','at':'castle_N1'}"), Set(harass, "withdraw_hours", wait / 2)), 1, wait / 2), ("96 behind another harassing", Behind(harass, Set(harass, "withdraw_hours", 96)), 1, wait)
                })
                {
                    Found f = Judge(o, card, l);
                    double hours = f.Allowed ? Number(Down(f.Order, behind), "withdraw_hours") ?? wait : double.NaN;
                    Check(f.Allowed && Near(hours, keeps), "lieutenant.task-limit-in-orders: harass with " + what + " as withdraw_hours waits " + N(keeps) + " hours before it goes back: never longer than the usual " + N(wait) + ", shorter if it says so (" + N(hours) + "; " + f + ")");
                }
                foreach (var (what, o) in new (string, JObject)[]
                {
                    ("0", Set(harass, "withdraw_hours", 0)), ("a negative number", Set(harass, "withdraw_hours", -1)), ("a word", Set(harass, "withdraw_hours", "never")), ("96 in quotes", Set(harass, "withdraw_hours", "96")), ("no number", Set(harass, "withdraw_hours", double.NaN)),
                    ("96 in other letters", Set(harass, "Withdraw_Hours", 96)), ("6 at the top and 96 in \"settings\"", Set(Set(harass, "withdraw_hours", 6), "withdraw_hours", 96, true)), ("96 at the top and 6 in \"settings\"", Set(Set(harass, "withdraw_hours", 96), "withdraw_hours", 6, true)),
                    ("96 for an order under way", J("{'lord':'lord_a1','do':'adjust','withdraw_hours':96}"))
                })
                {
                    Found f = Judge(o, card, l);
                    double? hours = f.Allowed ? Number(f.Order, "withdraw_hours") : null;
                    Check(f.Broke == null && !(hours > wait), "lieutenant.task-limit-in-orders: " + what + " as withdraw_hours never ends above the usual " + N(wait) + " (" + f + ")");
                }
                foreach (string name in new[] { "near_hours", "join_hours", "avoid_hours" })
                {
                    Found f = Judge(J("{'lord':'lord_a1','do':'adjust','" + name + "':1}"), card, l);
                    Check(f.Broke == null && (!f.Allowed || !(Number(f.Order, name) < (name == "near_hours" ? 24 : name == "join_hours" ? 8 : 3))), "lieutenant.task-limit-in-orders: nor are they made smaller for an order under way, " + name + " (" + f + ")");
                }
                foreach (string name in LimitNames)
                    foreach (string s in new[] { "{'lord':'lord_a1','do':'adjust','X':2.5}", "{'lord':'lord_a1','do':'adjust','settings':{'X':2.5}}", "{'lord':'lord_a1','do':'defend','at':'castle_R2','then':{'do':'adjust','X':2.5}}" })
                        Held("new numbers for an order under way, which can't loosen its limit either: " + s.Replace("X", name).Replace('\'', '"'), J(s.Replace("X", name)));
            }

            /// <summary>
            /// strike_below and raid_below: he strikes or raids while the enemy is below that share of his side. Above the card's limit he would attack where he ought to pull back, so they come down to it, also
            /// when the order names none and the usual one is looser.
            /// </summary>
            private void Strikes()
            {
                Land l = Front();
                string[] orders = { "{'lord':'lord_a1','do':'defend','at':'castle_R2'}", "{'lord':'lord_a1','do':'harass','at':'town_M3'}" };
                foreach (double limit in new[] { 0.4, 0.6, 0.9 })
                {
                    FrontCard card = Card(o => o["pull_back"] = limit, l);
                    foreach (string s in orders)
                        foreach (string name in Below(Verb(J(s))))
                        {
                            string verb = Verb(J(s));
                            double usual = UsualBar(verb, name);
                            void Is(string what, JObject o, double want, int behind = 0)
                            {
                                Found f = Judge(o, card, l);
                                double has = f.Allowed ? Number(Down(f.Order, behind), name) ?? usual : double.NaN;
                                Check(f.Allowed && Near(has, want), "lieutenant.task-limit-in-orders: by a card with " + N(limit) + ", " + verb + " with " + what + " goes by " + name + " " + N(want) + " (" + N(has) + "; " + f + ")");
                            }
                            void Held(string what, JObject o)
                            {
                                Found f = Judge(o, card, l);
                                string loose = f.Allowed ? f.Order == null ? "no order" : Loosened(f.Order, limit) : null;
                                Check(f.Broke == null && loose == null, "lieutenant.task-limit-in-orders: by a card with " + N(limit) + ", " + verb + " with " + what + " as " + name + " isn't given, or strikes at no more than the card's (" + f + (loose == null ? "" : "; " + loose) + ")");
                            }
                            Is("no " + name + " of its own", J(s), Math.Min(limit, usual));
                            Is(name + " 0.3", Set(J(s), name, 0.3), 0.3);
                            Is(name + " 0.3 in \"settings\"", Set(J(s), name, 0.3, true), 0.3);
                            Is(name + " 1.5", Set(J(s), name, 1.5), limit);
                            Is(name + " 1.5 in \"settings\"", Set(J(s), name, 1.5, true), limit);
                            Is(name + " a tenth under the card's", Set(J(s), name, limit - 0.1), limit - 0.1);
                            Is("none of its own as a next order", Behind(J("{'lord':'lord_a1','do':'goto','at':'castle_N1'}"), J(s)), Math.Min(limit, usual), 1);
                            Is(name + " 1.5 as a next order", Behind(J("{'lord':'lord_a1','do':'goto','at':'castle_N1'}"), Set(J(s), name, 1.5)), limit, 1);
                            foreach (var (what, value) in new (string, JToken)[] { ("0", 0), ("a negative number", -1), ("no number", double.NaN), ("a word", "never"), ("1.5 in quotes", "1.5"), ("nothing", null) }) Held(what, Set(J(s), name, value));
                            Held("1.5 in other letters", Set(J(s), name.ToUpperInvariant(), 1.5));
                            Held("0.3 at the top and 1.5 in \"settings\"", Set(Set(J(s), name, 0.3), name, 1.5, true));
                            Held("1.5 at the top and 0.3 in \"settings\"", Set(Set(J(s), name, 1.5), name, 0.3, true));
                            Held("1.5 as new numbers for an order under way", Set(J("{'lord':'lord_a1','do':'adjust'}"), name, 1.5));
                            Held("0 as new numbers for an order under way", Set(J("{'lord':'lord_a1','do':'adjust'}"), name, 0));
                        }
                    // shelter_at is his own safety, and an adjust that doesn't speak of these bars isn't given any
                    Found kept = Judge(J("{'lord':'lord_a1','do':'defend','at':'castle_R2','shelter_at':3}"), card, l), other = Judge(J("{'lord':'lord_a1','do':'adjust','stay_hours':3}"), card, l);
                    Check(kept.Allowed && Number(kept.Order, "shelter_at") is double at && Near(at, 3), "lieutenant.task-limit-in-orders: by a card with " + N(limit) + " shelter_at stays as it was written (" + kept + ")");
                    Check(other.Allowed && JToken.DeepEquals(other.Order, J("{'lord':'lord_a1','do':'adjust','stay_hours':3}")), "lieutenant.task-limit-in-orders: by a card with " + N(limit) + " new numbers for an order under way are looked at as far as they are named, and none is added (" + other + ")");
                }
                // the usual ones are settings of these rules: whichever is looser than the card is written as the card's
                FrontCard sixty = Card(o => o["pull_back"] = 0.6, l);
                foreach (var (setting, name, value) in new[] { ("StrikeBelow", "strike_below", 0.75), ("RaidBelow", "raid_below", 0.5) })
                    Under(Setting(setting, value, setting), "lieutenant.task-limit-in-orders, the usual " + name, new[] { 0.35, 1.1 }, usual =>
                    {
                        foreach (string s in orders.Where(x => Below(Verb(J(x))).Contains(name)))
                        {
                            Found f = Judge(J(s), sixty, l);
                            double? has = f.Allowed ? Number(f.Order, name) : double.NaN;
                            Check(usual > 0.6 ? has is double v && Near(v, 0.6) : has == null || Near(has.Value, usual), "lieutenant.task-limit-in-orders: were the usual " + name + " " + N(usual) + ", " + Verb(J(s)) + " by a card with 0.6 would go by " + N(Math.Min(0.6, usual)) + " (" + N(has) + "; " + f + ")");
                        }
                    });
            }

            /// <summary>What an order would cost my own clan in influence: then it is mine to decide.</summary>
            private void Costs()
            {
                if (Influence == null) { Console.WriteLine("  (not checked: lieutenant.task-never, what an order costs my clan in influence: FrontWorld.Influence isn't there)"); return; }
                Land l = Front();
                FrontCard c = Card(o => { Put(o, "lords", "lord_c1"); o["clan_lords"] = true; }, l);
                string[] calls = { "{'lord':'L','do':'gather','at':'town_R1','lords':['lord_a4']}", "{'lord':'L','do':'add','lords':['lord_a4']}", "{'lord':'L','do':'boost','cohesion':20}" }, all = calls.Concat(new[] { "{'lord':'L','do':'join','target':'lord_a2'}" }).ToArray();
                JObject[] Of(string[] orders, string lord) => orders.Select(x => J(x.Replace("'L'", "'" + lord + "'"))).ToArray();
                // the same as the next order of one that costs nothing; it names no lord of its own, as next orders do
                JObject[] Later(JObject[] orders) => orders.Select(o => { var n = (JObject)o.DeepClone(); n.Remove("lord"); return Behind(J("{'lord':'" + (string)o["lord"] + "','do':'goto','at':'castle_N1'}"), n); }).ToArray();
                Barred("lieutenant.task-never: while nobody can say what it costs, a lord of my own clan calls no lords and buys no cohesion", l, c, Of(calls, "lord_c1").Concat(Later(Of(calls, "lord_c1"))).ToArray());
                Through("lieutenant.task-never: under a lord of another clan it costs mine nothing, so it goes on as before", l, c, Of(calls, "lord_a1").Concat(Later(Of(calls, "lord_a1"))).ToArray());
                // it says what an order costs by itself, without its next ones; the number alone decides
                bool Pays(JObject o) => new[] { "gather", "add", "join", "boost" }.Contains(Verb(o));
                Land dear = Front(), cheap = Front(), unsaid = Front();
                dear.Costs = o => Pays(o) ? 37 : 0;
                cheap.Costs = o => 0;
                unsaid.Costs = o => Pays(o) ? double.NaN : 0;
                foreach (string lord in new[] { "lord_c1", "lord_a1" })
                {
                    string whose = lord == "lord_c1" ? "a lord of my clan" : "a lord of another";
                    Barred("lieutenant.task-never: an order that would cost my clan influence isn't given, under " + whose, dear, c, Of(all, lord));
                    Barred("lieutenant.task-never: nor one that costs nothing with a next one that does, under " + whose, dear, c, Later(Of(all, lord)));
                    Barred("lieutenant.task-never: nor one of which nobody can say what it costs, under " + whose, unsaid, c, Of(all, lord).Concat(Later(Of(all, lord))).ToArray());
                }
                foreach (JObject o in Of(all, "lord_c1"))
                {
                    Found f = Judge(o, c, dear);
                    Check(!f.Allowed && (f.Why ?? "").Contains("37"), "lieutenant.task-never: the reason says what " + Verb(o) + " would cost, 37 (" + f + ")");
                }
                Through("lieutenant.task-never: one that costs nothing is given, under a lord of my clan too", cheap, c, Of(all, "lord_c1").Concat(Later(Of(all, "lord_c1"))).Concat(Of(all, "lord_a1")).ToArray());
                Through("lieutenant.task-never: and an order that calls nobody costs nothing", dear, c, J("{'lord':'lord_c1','do':'defend','at':'castle_R2'}"), J("{'lord':'lord_c1','do':'besiege','at':'town_M3'}"), J("{'lord':'lord_c1','do':'adjust','stay_hours':3}"));
            }

            /// <summary>When the card changes, orders under way are judged once more, by the card as it is now: nothing of the old one may stay behind.</summary>
            private void CardChanged()
            {
                Land l = Front();
                FrontCard old = Card(null, l);
                foreach (var (what, change, order, was, now) in new (string, Action<JObject>, string, bool, bool)[]
                {
                    ("a place taken off it", o => ((JArray)o["hold"]).RemoveAt(1), "{'lord':'lord_a1','do':'defend','at':'castle_R2'}", true, false), ("what lies round a place taken off it", o => ((JArray)o["hold"]).RemoveAt(1), "{'lord':'lord_a1','do':'patrol','at':'castle_N2','radius':30}", true, false),
                    ("a castle that may no longer be taken", o => ((JArray)o["take"]).RemoveAt(1), "{'lord':'lord_a1','do':'besiege','at':'castle_M4'}", true, false), ("a castle that may be taken now", o => Put(o, "take", "castle_N2"), "{'lord':'lord_a1','do':'besiege','at':'castle_N2'}", false, true),
                    ("a lord struck off", o => ((JArray)o["lords"]).RemoveAt(0), "{'lord':'lord_a1','do':'defend','at':'castle_R2'}", true, false), ("a lord struck off who stands in a list", o => ((JArray)o["lords"]).RemoveAt(3), "{'lord':'lord_a1','do':'gather','at':'town_R1','lords':['lord_a4']}", true, false),
                    ("a lord more", o => Put(o, "lords", "lord_b2"), "{'lord':'lord_b2','do':'defend','at':'castle_R2'}", false, true), ("a place more", o => Put(o, "places", "castle_F1"), "{'lord':'lord_a1','do':'goto','at':'castle_F1'}", false, true),
                    ("a place taken off it to which a next order leads", o => ((JArray)o["hold"]).RemoveAt(1), "{'lord':'lord_a1','do':'goto','at':'castle_N1','then':{'do':'defend','at':'castle_R2'}}", true, false)
                })
                {
                    FrontCard changed = Card(change, l);
                    bool[] got = { Judge(J(order), old, l).Allowed, Judge(J(order), changed, l).Allowed, Judge(J(order), old, l).Allowed, Judge(J(order), changed, l).Allowed };
                    Check(got.SequenceEqual(new[] { was, now, was, now }), "lieutenant.task-changed: " + what + ": the same order is judged by the card at hand, by the old, the new and each again (" + string.Join(", ", got) + "; wanted " + was + ", " + now + ")");
                }
                // an order as it was given, with the old card's limit in it, before a card with another
                foreach (string s in Attacks)
                {
                    JObject given = Judge(J(s), old, l).Order;
                    FrontCard strict = Card(o => o["pull_back"] = 0.4, l), loose = Card(o => o["pull_back"] = 1.2, l);
                    Found f = Judge(given, strict, l), g = Judge(J(s), loose, l), h = Judge(J(s), old, l);
                    Check(f.Allowed && Limit(f.Order) is double a && Near(a, 0.4), "lieutenant.task-changed: " + Verb(J(s)) + " under way comes down to a lower limit (" + f + ")");
                    Check(g.Allowed && Limit(g.Order) is double b && Near(b, 1.2) && h.Allowed && Limit(h.Order) is double d && Near(d, 0.75), "lieutenant.task-changed: and as it was written it has the limit of the card it is held against, 1.2 by the one, 0.75 by the other (" + g + "; " + h + ")");
                }
                Land three = Guarded("town_R1", 3);
                JObject off = J("{'lord':'lord_a1','do':'defend','at':'castle_R2'}");
                Barred("lieutenant.task-changed: with three to stay, none of three goes", three, old, off);
                Through("lieutenant.task-changed: with two to stay, one may", three, Card(o => o["stay"] = 2, l), off);
                Through("lieutenant.task-changed: and when the place is no longer held, any may", three, Card(o => { ((JArray)o["hold"]).RemoveAt(0); Put(o, "places", "town_R1"); }, l), off);
            }

            // ---------- 4. the places it holds ----------

            private static Land Guarded(string place, int lords, bool host = true)
            {
                Land l = Front();
                for (int i = 1; i <= lords; i++) l.Guards["lord_a" + i] = place;
                if (host) l.Hosts.Add(place);
                return l;
            }

            private void Kept()
            {
                FrontCard c = Card();
                JObject off = J("{'lord':'lord_a1','do':'defend','at':'castle_R2'}");
                Through("lieutenant.task-keeps-places: of four who guard Osgiliath one may go though a host is near: the card's three are left", Guarded("town_R1", 4), c, off);
                Barred("lieutenant.task-keeps-places: of three none may: two would be left", Guarded("town_R1", 3), c, off);
                Barred("lieutenant.task-keeps-places: nor of two, where fewer than three stand there already", Guarded("town_R1", 2), c, off);
                Through("lieutenant.task-keeps-places: with no host near, the last three may go", Guarded("town_R1", 3, false), c, off);
                Land other = Guarded("town_R1", 3, false);
                other.Hosts.Add("castle_R2");
                Through("lieutenant.task-keeps-places: a host near another place is no matter for this one", other, c, off);
                string[] away = { "besiege", "engage", "harass", "hunt", "raid", "recruit", "relieve", "screen", "shadow", "supply", "watch", "join", "follow", "reserve" };
                Barred("lieutenant.task-keeps-places: whatever takes him away from there: an attack, a siege, an army, a rest elsewhere, the game's own AI", Guarded("town_R1", 3), c,
                       Fitting.Select(J).Where(o => away.Contains((string)o["do"])).Concat(new[] { "{'lord':'lord_a1','do':'garrison','at':'castle_R2'}", "{'lord':'lord_a1','do':'rest','at':'castle_R2'}", "{'lord':'lord_a1','do':'gather','at':'castle_R2','lords':['lord_a4']}",
                           "{'lord':'lord_a1','do':'free'}", "{'lord':'lord_a1','do':'patrol','at':'village_V1'}", "{'lord':'lord_a1','do':'goto','at':'castle_N1'}" }.Select(J)).ToArray());
                Through("lieutenant.task-keeps-places: a new guard order for the place he guards takes nobody away", Guarded("town_R1", 3), c, J("{'lord':'lord_a1','do':'defend','at':'town_R1'}"), J("{'lord':'lord_a2','do':'defend','at':'town_R1','lords':['lord_a1'],'stay_hours':3}"));
                Through("lieutenant.task-keeps-places: so does going inside it to stay: garrison counts as guarding", Guarded("town_R1", 3), c, J("{'lord':'lord_a1','do':'garrison','at':'town_R1'}"), J("{'lord':'lord_a1','do':'garrison','at':'town_R1','stay_inside':1,'then':{'do':'defend','at':'town_R1'}}"));
                Barred("lieutenant.task-keeps-places: a guard order for it with a next one that leads away does take him away", Guarded("town_R1", 3), c, J("{'lord':'lord_a1','do':'defend','at':'town_R1','then':{'do':'goto','at':'castle_R2'}}"), J("{'lord':'lord_a1','do':'garrison','at':'town_R1','then':{'do':'besiege','at':'town_M3'}}"),
                       J("{'lord':'lord_a1','do':'defend','at':'town_R1','then':{'do':'garrison','at':'town_R1','then':{'do':'engage','target':'lord_e6'}}}"));
                Through("lieutenant.task-keeps-places: with four there it may", Guarded("town_R1", 4), c, J("{'lord':'lord_a1','do':'defend','at':'town_R1','then':{'do':'goto','at':'castle_R2'}}"));
                Through("lieutenant.task-keeps-places: a lord who guards nothing may go anywhere, however few stand in the place", Guarded("town_R1", 1), c, J("{'lord':'lord_a5','do':'defend','at':'castle_R2'}"), J("{'lord':'lord_a5','do':'besiege','at':'town_M3'}"));
                Land beside = Guarded("town_R1", 3);
                beside.Guards["lord_a5"] = "castle_N1";
                beside.Hosts.Add("castle_N1");
                Through("lieutenant.task-keeps-places: one who guards a place the card doesn't hold may go", beside, c, J("{'lord':'lord_a5','do':'defend','at':'castle_R2'}"));
                beside.Guards["lord_a5"] = "village_V1";
                beside.Hosts.Add("village_V1");
                Through("lieutenant.task-keeps-places: so may one who guards a place that only belongs to it", beside, c, J("{'lord':'lord_a5','do':'defend','at':'castle_R2'}"));
                Land both = Guarded("town_R1", 4);
                both.Guards["lord_a5"] = "castle_R2";
                both.Hosts.Add("castle_R2");
                Barred("lieutenant.task-keeps-places: each place counts its own: Cair Andros has one guard, Osgiliath four, and the one doesn't go", both, c, J("{'lord':'lord_a5','do':'defend','at':'town_R1'}"));
                Through("lieutenant.task-keeps-places: while one of the four does", both, c, J("{'lord':'lord_a1','do':'defend','at':'castle_R2'}"));
                foreach (int stay in new[] { 0, 1, 5 })
                {
                    FrontCard mine = Card(o => { o["stay"] = stay; Put(o, "lords", "lord_b2"); });
                    Land l = Front();
                    string[] all = { "lord_a1", "lord_a2", "lord_a3", "lord_a4", "lord_a5", "lord_b2" };
                    foreach (string id in all.Take(stay + 1)) l.Guards[id] = "town_R1";
                    l.Hosts.Add("town_R1");
                    Through("lieutenant.task-stays-behind: it goes by the card's number: with " + stay + " to stay one of " + (stay + 1) + " may go", l, mine, off);
                    if (stay == 0) continue;
                    l.Guards.Remove(all[stay]);
                    Barred("lieutenant.task-stays-behind: and one of " + stay + " may not", l, mine, off);
                }
                // an army takes its lords along
                Barred("lieutenant.task-keeps-places: an army formed elsewhere that calls two of the four away isn't given", Guarded("town_R1", 4), c, J("{'lord':'lord_a5','do':'gather','at':'castle_R2','lords':['lord_a1','lord_a2']}"));
                Through("lieutenant.task-keeps-places: one that calls one of them is", Guarded("town_R1", 4), c, J("{'lord':'lord_a5','do':'gather','at':'castle_R2','lords':['lord_a1']}"));
                Through("lieutenant.task-keeps-places: named twice, he is still one", Guarded("town_R1", 4), c, J("{'lord':'lord_a5','do':'gather','at':'castle_R2','lords':['lord_a1','lord_a1']}"));
                Barred("lieutenant.task-keeps-places: its leader counts with those he calls: he and one more leave two of four", Guarded("town_R1", 4), c, J("{'lord':'lord_a1','do':'gather','at':'castle_R2','lords':['lord_a2']}"));
                Barred("lieutenant.task-keeps-places: nor does an army already under way take them", Guarded("town_R1", 3), c, J("{'lord':'lord_a5','do':'add','lords':['lord_a1']}"));
                Barred("contract 1: nor an army that a next order forms: nobody looks at it again when its turn comes", Guarded("town_R1", 4), c, J("{'lord':'lord_a5','do':'goto','at':'castle_R2','then':{'do':'gather','at':'castle_R2','lords':['lord_a1','lord_a2']}}"));
            }

            private void Together()
            {
                // each order of an answer is judged as things stand when its turn comes: those given before it have taken their lords away
                FrontCard c = Card();
                Land l = Guarded("town_R1", 5);
                var gone = new List<string>();
                foreach (string id in new[] { "lord_a1", "lord_a2", "lord_a3", "lord_a4", "lord_a5" })
                {
                    Found f = Judge(J("{'lord':'" + id + "','do':'defend','at':'castle_R2'}"), c, l);
                    if (!f.Allowed) continue;
                    gone.Add(id);
                    l.Guards[id] = "castle_R2";
                }
                Check(gone.Count == 2 && l.Guards.Values.Count(x => x == "town_R1") == 3, "lieutenant.task-keeps-places: five orders of one answer that would empty Osgiliath: two are given, three lords stay (" + string.Join(", ", gone) + " went)");
                l = Guarded("town_R1", 3);
                Found before = Judge(J("{'lord':'lord_a1','do':'defend','at':'castle_R2'}"), c, l);
                l.Guards["lord_a5"] = "town_R1";
                Found after = Judge(J("{'lord':'lord_a1','do':'defend','at':'castle_R2'}"), c, l);
                Check(before.Broke == null && !before.Allowed && after.Allowed, "lieutenant.task-keeps-places: once a fourth guards it, one may go (" + before + "; " + after + ")");
                l = Front();
                Found bad = Judge(J("{'lord':'lord_b2','do':'defend','at':'castle_F1'}"), c, l), good = Judge(J("{'lord':'lord_a1','do':'defend','at':'castle_R2'}"), c, l);
                Check(bad.Broke == null && !bad.Allowed && good.Allowed, "lieutenant.task-over-the-card: an order that isn't allowed doesn't keep back the next one of the answer (" + bad + "; " + good + ")");
            }

            // ---------- 5. the book ----------

            /// <summary>A book on which a card stands since the answer to message 5 (it waits for my yes).</summary>
            private static FrontBook Waiting(Land l, Action<JObject> change = null)
            {
                var b = new FrontBook();
                b.Show(Card(change, l), 5);
                return b;
            }

            /// <summary>A book whose task runs since message 6, hour 1000.</summary>
            private static FrontBook Running(Land l, Action<JObject> change = null)
            {
                FrontBook b = Waiting(l, change);
                string no = b.Begin(null, 6, true, 5, 1000);
                if (no != null || b.Running == null) throw new InvalidOperationException("the task of these checks didn't begin: " + no);
                b.News();
                return b;
            }

            private static List<string> Lines(IEnumerable<string> news) => news?.Where(x => !string.IsNullOrWhiteSpace(x)).ToList() ?? new List<string>();
            private static bool Empty(FrontBook b) => b.Running == null && b.Shown == null && Lines(b.News()).Count == 0;

            private void Begins()
            {
                Land l = Front();
                string card = Facts(Card(null, l));
                var b = new FrontBook();
                Check(Empty(b), "contract 1: a new book has no task, no card waiting and no news");
                string why = b.Begin(null, 3, true, 2, 500);
                Check(!string.IsNullOrWhiteSpace(why) && b.Running == null, "lieutenant.task-begins: with no card shown nothing begins, and it is said why (" + why + ")");
                b = Waiting(l);
                Check(Facts(b.Shown) == card && b.Running == null, "contract 1: a card shown waits for my yes and runs nothing (" + Facts(b.Shown) + ")");
                why = b.Begin(null, 6, true, 5, 1000);
                Check(why == null && Facts(b.Running) == card, "lieutenant.task-begins: my typed yes to a card I could read begins it as the card had it (" + (why ?? Facts(b.Running)) + ")");
                Check(b.Running?.Given == 6 && Near(b.Running.Since, 1000), "contract 1: it notes the message whose answer began it and the hour (" + Whole(b.Running) + ")");
                Check(b.Shown == null, "contract 1: no card waits any more (" + Facts(b.Shown) + ")");
                b = Waiting(l);
                why = b.Begin(FrontCard.Read(JObject.Parse(Written().ToString()), l.World, out _), 6, true, 5, 1000);
                Check(why == null && b.Running?.Given == 6, "lieutenant.task-begins: so does a yes with the very same card written out again (" + (why ?? Whole(b.Running)) + ")");
                // words I didn't type
                b = Waiting(l);
                why = b.Begin(null, 6, false, 5, 1000);
                Check(!string.IsNullOrWhiteSpace(why) && b.Running == null, "lieutenant.my-word: an answer to words I didn't type begins nothing (" + why + ")");
                Check(Facts(b.Shown) == card, "lieutenant.task-begins: the card still waits for my yes then (" + Facts(b.Shown) + ")");
                why = b.Begin(null, 8, true, 7, 1010);
                Check(why == null && b.Running?.Given == 8, "lieutenant.task-begins: and begins with words I type afterwards (" + (why ?? Whole(b.Running)) + ")");
                b = Waiting(l);
                Check(b.Begin(Card(null, l), 6, false, 5, 1000) != null && b.Running == null, "lieutenant.my-word: nor with the card written out");
                // words from before I could read it: the card came with the answer to message 5
                foreach (int read in new[] { 4, 3, 0, -1 })
                {
                    b = Waiting(l);
                    why = b.Begin(null, 6, true, read, 1000);
                    Check(!string.IsNullOrWhiteSpace(why) && b.Running == null && Facts(b.Shown) == card, "lieutenant.unread-proposal: words written when the last answer I had was that to message " + read + " are no yes to a card that came with the answer to message 5; it goes on waiting (" + why + ")");
                    b = Waiting(l);
                    Check(b.Begin(Card(null, l), 6, true, read, 1000) != null && b.Running == null, "lieutenant.unread-proposal: nor with that card written out again, last read " + read);
                }
                b = Waiting(l);
                Check(b.Begin(null, 5, true, 4, 1000) != null && b.Running == null, "lieutenant.unread-proposal: the message whose answer showed the card is no yes to it");
                Check(b.Begin(null, 4, true, 3, 1000) != null && b.Running == null, "lieutenant.unread-proposal: nor is an older one that is answered late");
                b = Waiting(l);
                Check(b.Begin(null, 12, true, 11, 1000) == null && b.Running != null, "lieutenant.task-begins: a yes some messages later counts, as long as the card still waits");
                // a second card in the place of the first
                b = Waiting(l);
                b.Show(Card(o => o["stay"] = 1, l), 7);
                why = b.Begin(null, 8, true, 6, 1000);
                Check(why != null && b.Running == null, "lieutenant.unread-proposal: a yes written before I could read the newer card begins neither it nor the older one (" + why + ")");
                Check(b.Begin(null, 9, true, 7, 1000) == null && b.Running?.Stay == 1, "lieutenant.task-begins: written after it, it begins the newer one (" + Facts(b.Running) + ")");
                // twice, and after the end
                b = Running(l);
                string whole = Whole(b.Running);
                why = b.Begin(null, 7, true, 6, 1100);
                Check(why != null && Whole(b.Running) == whole, "lieutenant.task-begins: a second yes begins nothing anew: hour and message stay (" + why + "; " + Whole(b.Running) + ")");
                b.End("I took it back");
                Check(b.Running == null, "lieutenant.task: once it has ended, no task runs (" + Facts(b.Running) + ")");
                Check(b.Begin(null, 9, true, 8, 1200) != null && b.Running == null, "lieutenant.task-begins: a yes after its end doesn't begin the old card again: none waits (" + Facts(b.Running) + ")");
                b.Show(Card(null, l), 10);
                Check(b.Begin(null, 11, true, 10, 1300) == null && b.Running != null && Near(b.Running.Since, 1300), "lieutenant.task-most: after its end another may begin, the same card shown anew too (" + Whole(b.Running) + ")");
                b = Waiting(l);
                b.Clear();
                Check(Empty(b) && b.Begin(null, 6, true, 5, 1000) != null && b.Running == null, "contract 1: after Clear no card waits and none begins");
                b = Running(l);
                b.Struck("lord_a1", "Faramir has died");
                b.Clear();
                Check(Empty(b), "contract 1: Clear leaves no task and no news");
                b.End("nothing ran");
                Check(b.Running == null, "contract 1: ending when nothing runs breaks nothing");
            }

            private void Differs()
            {
                Land l = Front();
                foreach (var (what, change) in OneThing())
                {
                    FrontBook b = Waiting(l);
                    FrontCard other = Card(change, l);
                    string why = b.Begin(other, 6, true, 5, 1000);
                    bool held = why != null && b.Running == null;
                    b.Show(other, 6);   // whoever asked shows it now; if Begin did so already, it is the same card again
                    bool waits = Facts(b.Shown) == Facts(other), early = b.Begin(null, 7, true, 5, 1010) != null && b.Running == null, then = b.Begin(null, 8, true, 6, 1020) == null && Facts(b.Running) == Facts(other);
                    Check(held && waits && early && then, "lieutenant.task-begins: a yes with a card that differs in " + what + " begins nothing; it is shown, waits, and begins only with words I type after I could read it (held " + held + ", waits " + waits + ", not by older words " + early + ", then begun " + then + ")");
                }
            }

            /// <summary>
            /// A late answer to an older message can show a card after I wrote my yes. The number of the last answer I had doesn't tell; whether the card stood in the window does. Either of the two is enough
            /// to refuse.
            /// </summary>
            private void Unseen()
            {
                Land l = Front();
                string card = Facts(Card(null, l));
                foreach (bool written in new[] { false, true })
                {
                    string how = written ? ", with the card written out" : "";
                    FrontBook b = Waiting(l);
                    string why = b.Begin(written ? Card(null, l) : null, 9, true, 8, 1000, false);
                    Check(!string.IsNullOrWhiteSpace(why) && b.Running == null, "lieutenant.unread-proposal: a card that came into the window only after I wrote my yes doesn't begin, however new the last answer I had" + how + " (" + why + ")");
                    Check(Facts(b.Shown) == card, "lieutenant.unread-proposal: it goes on waiting" + how + " (" + Facts(b.Shown) + ")");
                    why = b.Begin(null, 10, true, 9, 1010, true);
                    Check(why == null && Facts(b.Running) == card && b.Running.Given == 10, "lieutenant.task-begins: and my next yes begins it" + how + " (" + (why ?? Whole(b.Running)) + ")");
                    b = Waiting(l);
                    Check(b.Begin(written ? Card(null, l) : null, 9, true, 4, 1000, true) != null && b.Running == null, "lieutenant.unread-proposal: seen, but the last answer I had is older than the one that showed it: it doesn't begin either" + how);
                    b = Waiting(l);
                    Check(b.Begin(written ? Card(null, l) : null, 9, false, 8, 1000, true) != null && b.Running == null, "lieutenant.my-word: nor by words I didn't type, though I saw it" + how);
                    b = Waiting(l);
                    why = b.Begin(written ? Card(null, l) : null, 9, true, 8, 1000, true);
                    Check(why == null && b.Running?.Given == 9, "lieutenant.task-begins: seen and read, it begins" + how + " (" + (why ?? Whole(b.Running)) + ")");
                }
                // a change that waits
                FrontBook run = Running(l);
                run.Change(J("{'stay':1}"), 9, false, l.World);
                string whole = Whole(run.Running), no = run.Begin(null, 12, true, 11, 1100, false);
                Check(!string.IsNullOrWhiteSpace(no) && Whole(run.Running) == whole && run.Shown?.Stay == 1, "lieutenant.unread-proposal: a changed card I hadn't seen when I wrote my yes doesn't hold, and goes on waiting (" + no + "; " + Facts(run.Shown) + ")");
                no = run.Begin(null, 13, true, 12, 1110, true);
                Check(no == null && run.Running.Stay == 1, "lieutenant.task-changed: with my next yes it does (" + (no ?? Facts(run.Running)) + ")");
                // the number by which the talk knows whether it is still the same card
                var book = new FrontBook();
                int none = book.Showing;
                book.Show(Card(null, l), 5);
                int first = book.Showing;
                book.Show(Card(null, l), 7);
                int again = book.Showing;
                book.Show(Card(o => o["lords"] = new JArray(((JArray)o["lords"]).Reverse().ToArray()), l), 8);
                int turned = book.Showing;
                book.Show(Card(o => o["stay"] = 1, l), 9);
                int second = book.Showing;
                book.Show(Card(null, l), 10);
                int back = book.Showing;
                Check(first != none && second != first && back != second && back != first, "contract 1: Showing is a new number for each card shown that differs from the one that waits, also for one that waited before (" + none + ", " + first + ", " + second + ", " + back + ")");
                Check(again == first && turned == first, "contract 1: and the same number when the same card is shown again, its lords in another order too (" + first + ", " + again + ", " + turned + ")");
                book.Begin(null, 12, true, 11, 1000);
                book.End("done");
                book.Show(Card(null, l), 13);
                Check(book.Showing != back, "contract 1: once it has begun it waits no more: shown again, it is a new one (" + back + ", " + book.Showing + ")");
                foreach (var (what, change) in OneThing())
                {
                    FrontBook b = Waiting(l);
                    int old = b.Showing;
                    b.Show(Card(change, l), 7);
                    Check(b.Showing != old, "contract 1: a card that differs in " + what + " has a new number (" + old + ", " + b.Showing + ")");
                }
                // once I ordered a lord on it away, the card with him is one I haven't seen since; without him it is the one that waits
                FrontBook gone = Waiting(l);
                int shown = gone.Showing;
                gone.Leaves("lord_a1", "Faramir was called into my army");
                gone.Show(Card(o => ((JArray)o["lords"]).RemoveAt(0), l), 7);
                Check(gone.Showing == shown, "contract 1: shown again without the lord I ordered away it is still the card that waits: the same number (" + shown + ", " + gone.Showing + ")");
                gone = Waiting(l);
                shown = gone.Showing;
                gone.Leaves("lord_a1", "Faramir was called into my army");
                gone.Show(Card(null, l), 7);
                Check(gone.Showing != shown, "lieutenant.task-never-over-mine: shown again with him it is a new one: my yes from before was to the card without him (" + shown + ", " + gone.Showing + ")");
                no = gone.Begin(null, 9, true, 8, 1000, false);
                Check(!string.IsNullOrWhiteSpace(no) && gone.Running == null && Facts(gone.Shown) == card, "lieutenant.task-never-over-mine: a yes from before that begins nothing, and the card goes on waiting (" + no + "; " + Facts(gone.Shown) + ")");
                no = gone.Begin(null, 10, true, 9, 1010, true);
                Check(no == null && Facts(gone.Running) == card, "lieutenant.task-never-over-mine: one from after it begins the task with him (" + (no ?? Facts(gone.Running)) + ")");
                gone = Waiting(l);
                shown = gone.Showing;
                gone.Leaves("lord_b2", "Forlong was called into my army");
                gone.Show(Card(null, l), 7);
                Check(gone.Showing == shown, "contract 1: an order to a lord who isn't on it changes nothing: the same number (" + shown + ", " + gone.Showing + ")");
                // I could read a card since the answer that showed it first
                FrontBook twice = Waiting(l);
                twice.Show(Card(null, l), 9);
                no = twice.Begin(null, 10, true, 6, 1000);
                Check(no == null && twice.Running?.Given == 10, "lieutenant.unread-proposal: a card shown by the answer to 5 and again by that to 9 could be read since the first: my yes with the answer to 6 as the last I had begins it (" + (no ?? Whole(twice.Running)) + ")");
                twice = Waiting(l);
                twice.Show(Card(null, l), 9);
                Check(twice.Begin(null, 10, true, 4, 1000) != null && twice.Running == null, "lieutenant.unread-proposal: with the answer to 4 it doesn't");
                twice = Waiting(l);
                twice.Leaves("lord_a1", "Faramir was called into my army");
                twice.Show(Card(o => ((JArray)o["lords"]).RemoveAt(0), l), 9);
                no = twice.Begin(null, 10, true, 6, 1000);
                Check(no == null && SameSet(twice.Running?.Lords, "lord_a2", "lord_a3", "lord_a4", "lord_a5"), "lieutenant.task-never-over-mine: shown again without the lord I ordered away it is that card still, so the same yes begins it, without him (" + (no ?? Facts(twice.Running)) + ")");
                twice = Waiting(l);
                twice.Leaves("lord_a1", "Faramir was called into my army");
                twice.Show(Card(null, l), 9);
                Check(twice.Begin(null, 10, true, 6, 1000) != null && twice.Running == null, "lieutenant.task-never-over-mine: shown again with him it is a new one, which the same yes hadn't read");
                no = twice.Begin(null, 12, true, 9, 1010);
                Check(no == null && twice.Running?.Lords.Contains("lord_a1") == true, "lieutenant.task-never-over-mine: one with the answer to 9 had, and he is on it (" + (no ?? Facts(twice.Running)) + ")");
                twice = Running(l);
                twice.Change(J("{'stay':1}"), 9, false, l.World);
                twice.Change(J("{'stay':1}"), 12, false, l.World);
                no = twice.Begin(null, 13, true, 10, 1100);
                Check(no == null && twice.Running.Stay == 1, "lieutenant.unread-proposal: so with a change proposed twice: I could read it since the first time (" + (no ?? Facts(twice.Running)) + ")");
                // a changed card that waits
                run = Running(l);
                run.Change(J("{'stay':1}"), 9, false, l.World);
                shown = run.Showing;
                run.Leaves("lord_a1", "Faramir was called into my army");
                run.Change(J("{'stay':1}"), 10, false, l.World);
                Check(run.Showing == shown, "contract 1: so with a change that waits: proposed again it is without him, the same number (" + shown + ", " + run.Showing + ")");
                run.Change(J("{'stay':1,'lords':['lord_a1','lord_a2','lord_a3','lord_a4','lord_a5']}"), 11, false, l.World);
                Check(run.Showing != shown, "lieutenant.task-never-over-mine: proposed with him it is a new one (" + shown + ", " + run.Showing + ")");
                whole = Whole(run.Running);
                Check(run.Begin(null, 12, true, 11, 1100, false) != null && Whole(run.Running) == whole, "lieutenant.task-never-over-mine: a yes from before that doesn't bring him back (" + Facts(run.Running) + ")");
                no = run.Begin(null, 13, true, 12, 1110, true);
                Check(no == null && run.Running.Stay == 1 && run.Running.Lords.Contains("lord_a1"), "lieutenant.task-never-over-mine: one from after it does (" + (no ?? Facts(run.Running)) + ")");
                run = Running(l);
                int before = run.Showing;
                run.Change(J("{'stay':1}"), 9, false, l.World);
                int changed = run.Showing;
                run.Change(J("{'stay':0}"), 10, false, l.World);
                Check(changed != before && run.Showing != changed, "contract 1: a changed card that waits has one too, and the next change another (" + before + ", " + changed + ", " + run.Showing + ")");
            }

            private void OneMore()
            {
                Land l = Front();
                FrontBook b = Running(l);
                FrontCard second = Card(o => { o["name"] = "village watch"; o["hold"] = new JArray("castle_N1"); o["take"] = new JArray(); o["lords"] = new JArray("lord_b2"); }, l);
                string whole = Whole(b.Running);
                b.Show(second, 8);
                string why = b.Begin(null, 9, true, 8, 1100);
                Check(why != null && Whole(b.Running) == whole, "lieutenant.task-one-more: a second task doesn't begin while one runs, and the one that runs stays as it is (" + why + "; " + Whole(b.Running) + ")");
                Check(why != null && why.IndexOf("river front", StringComparison.OrdinalIgnoreCase) >= 0, "lieutenant.task-one-more: I am told which one runs (" + why + ")");
                // however it is said: that this one can't begin before that one is done with
                Check(why != null && Regex.IsMatch(why, @"\b(end\w*|over|finish\w*|stop\w*|done|tak\w+ .*back|first|until|before|after|as long as|while|only one|one at a time|one task|one front)\b", RegexOptions.IgnoreCase), "lieutenant.task-one-more: and that it has to end first (" + why + ")");
                b.Show(second, 10);
                why = b.Begin(second, 11, true, 10, 1200);
                Check(why != null && Whole(b.Running) == whole, "lieutenant.task-one-more: nor with the card written out (" + why + ")");
                b.End("the valley is ours");
                b.Show(second, 12);
                why = b.Begin(null, 13, true, 12, 1300);
                Check(why == null && b.Running?.Name == "village watch", "lieutenant.task-most: once the first has ended, it begins (" + (why ?? Whole(b.Running)) + ")");
            }

            private void Changes()
            {
                Land l = Front();
                string was = Facts(Card(null, l));
                (string what, string fields, Func<FrontCard, bool> has)[] some =
                {
                    ("how many lords stay", "{'stay':1}", c => c.Stay == 1), ("the limit for pulling back", "{'pull_back':1.2}", c => Near(c.PullBack, 1.2)), ("how often it reports", "{'report_days':7}", c => Near(c.ReportDays, 7)),
                    ("its name", "{'name':'east front'}", c => c.Name == "east front"), ("what I want", "{'goal':'hold it'}", c => c.Goal == "hold it"), ("what ends it", "{'ends_when':'spring'}", c => c.EndsWhen == "spring"),
                    ("a lord more", "{'lords':['lord_a1','lord_a2','lord_a3','lord_a4','lord_a5','lord_b2']}", c => SameSet(c.Lords, "lord_a1", "lord_a2", "lord_a3", "lord_a4", "lord_a5", "lord_b2")),
                    ("two lords only", "{'lords':['lord_a1','lord_a2']}", c => SameSet(c.Lords, "lord_a1", "lord_a2")), ("a place more to take", "{'take':['town_M3','castle_M4','castle_N2']}", c => SameSet(c.Take, "town_M3", "castle_M4", "castle_N2")),
                    ("nothing to take any more", "{'take':[]}", c => Ids(c.Take) == ""), ("one place less to hold", "{'hold':['town_R1']}", c => SameSet(c.Hold, "town_R1")), ("a village more", "{'places':['village_V1','village_N4']}", c => SameSet(c.Places, "village_V1", "village_N4")),
                    ("my clan's lords allowed", "{'clan_lords':true}", c => c.ClanLords), ("two things at once", "{'stay':2,'report_days':9}", c => c.Stay == 2 && Near(c.ReportDays, 9))
                };
                foreach (var (what, fields, has) in some)
                {
                    int things = J(fields).Properties().Count();
                    FrontBook b = Running(l);
                    string why = b.Change(J(fields), 9, true, l.World);
                    Check(why == null && b.Running != null && has(b.Running), "lieutenant.task-changed: " + what + ", by words I typed, holds at once (" + (why ?? Facts(b.Running)) + ")");
                    Check(b.Running?.Given == 9 && Near(b.Running.Since, 1000), "contract 1: Given is then the message that changed it last, Since still the hour it began (" + Whole(b.Running) + ")");
                    Check(Differing(was, Facts(b.Running)) == things, "lieutenant.task-changed: and nothing else on the card changes (" + Facts(b.Running) + ")");
                    b = Running(l);
                    string whole = Whole(b.Running);
                    why = b.Change(J(fields), 9, false, l.World);
                    Check(!string.IsNullOrWhiteSpace(why) && Whole(b.Running) == whole, "lieutenant.task-changed: my lieutenant's own idea of it doesn't hold: the task runs on as it was (" + why + "; " + Whole(b.Running) + ")");
                    Check(b.Shown != null && has(b.Shown) && Differing(was, Facts(b.Shown)) == things, "lieutenant.task-changed: the changed card is shown whole and waits for my yes (" + Facts(b.Shown) + ")");
                    b.Begin(null, 10, true, 8, 1100);
                    b.Begin(null, 10, false, 9, 1100);
                    Check(Whole(b.Running) == whole, "lieutenant.unread-proposal: neither words from before I could read it nor words I didn't type make it hold (" + Whole(b.Running) + ")");
                    why = b.Begin(null, 12, true, 11, 1200);
                    Check(why == null && b.Running != null && has(b.Running) && Differing(was, Facts(b.Running)) == things, "lieutenant.task-changed: with my typed yes after I could read it the changed card holds as it was shown (" + (why ?? Facts(b.Running)) + ")");
                    Check(b.Running?.Given == 12 && Near(b.Running.Since, 1000) && b.Shown == null, "contract 1: that yes is then the message that changed it last, the hour it began stays, and no card waits (" + Whole(b.Running) + ")");
                }
                FrontBook other = Running(l);
                other.Change(J("{'stay':1}"), 9, false, l.World);
                string differs = other.Begin(Card(o => o["stay"] = 0, l), 10, true, 9, 1100);
                Check(differs != null && other.Running.Stay == 3, "lieutenant.task-changed: a yes with a card that differs from the change I was shown makes neither hold (" + differs + "; " + Facts(other.Running) + ")");
                FrontBook clan = Running(l);
                string named = clan.Change(J("{'lords':['lord_a1','lord_c1']}"), 9, true, l.World);
                Check(named == null && SameSet(clan.Running.Lords, "lord_a1", "lord_c1") && !clan.Running.ClanLords, "lieutenant.task-whom: a lord of my clan I name in a change comes on the card, the rest of my clan doesn't (" + (named ?? Facts(clan.Running)) + ")");
                // what can't stand on a card can't come in by a change
                foreach (var (what, fields, name) in new[]
                {
                    ("me among the lords", "{'lords':['lord_a1','main_hero']}", ""), ("a lord nobody knows", "{'lords':['lord_a1','lord_x9']}", "lord_x9"), ("a lord of another realm", "{'lords':['lord_a1','lord_e1']}", ""), ("a place nobody knows", "{'take':['town_x9']}", "town_x9"),
                    ("a place of ours to take", "{'take':['castle_N1']}", ""), ("an enemy's place to hold", "{'hold':['castle_N2']}", ""), ("one good thing and a lord nobody knows", "{'stay':1,'lords':['lord_x9']}", "lord_x9"), ("a lord nobody knows and one good thing", "{'lords':['lord_x9'],'stay':1}", "lord_x9"), ("no lords at all", "{'lords':[]}", ""), ("no place at all", "{'hold':[],'take':[],'places':[]}", ""), ("no name", "{'name':''}", ""), ("nothing I want", "{'goal':' '}", "")
                })
                    foreach (bool typed in new[] { true, false })
                    {
                        FrontBook b = Running(l);
                        string whole = Whole(b.Running), why = b.Change(J(fields), 9, typed, l.World);
                        Check(!string.IsNullOrWhiteSpace(why) && why.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 && Whole(b.Running) == whole, "lieutenant.task-changed: a change that can't stand (" + what + ") changes nothing, not half of it either, " + (typed ? "though I typed it" : "written by itself") + ", and says why (" + why + "; " + Whole(b.Running) + ")");
                        List<string> f = null;
                        if (b.Shown != null) FrontCard.Read(b.Shown.ToJson(), l.World, out f);
                        Check(Count(f) == 0, "contract 1: nor is a card with that fault shown as one that can begin (" + Facts(b.Shown) + ")");
                    }
                FrontBook far = Running(l);
                string no = far.Change(J("{'pull_back':50}"), 9, true, l.World);
                Check(far.Running.PullBack <= 3 + 1e-9, "lieutenant.task-pulls-back: a change beyond the setting's limits doesn't get on the card (" + (no ?? N(far.Running.PullBack)) + ")");
                far.Change(J("{'stay':-1}"), 10, true, l.World);
                Check(far.Running.Stay >= 0 && far.Running.Stay <= 20, "lieutenant.task-stays-behind: nor a number of lords below none (" + far.Running.Stay + ")");
                far = Running(l);
                far.Change(J("{'given':999,'since':1}"), 9, false, l.World);
                Check(far.Running.Given == 6 && Near(far.Running.Since, 1000), "contract 1: my lieutenant can't write the message's number or the hour itself (" + Whole(far.Running) + ")");
                far.Change(J("{'stay':1,'given':999,'since':1}"), 9, true, l.World);
                Check((far.Running.Given == 6 || far.Running.Given == 9) && Near(far.Running.Since, 1000), "contract 1: nor along with a change of mine (" + Whole(far.Running) + ")");
                // the world has moved on since the card was made: what I change now is what I change, not what fell meanwhile
                Land later = Front();
                later.Ours.Remove("castle_R2");
                later.Ours.Add("town_M3");
                later.Leads.Remove("lord_a2");
                FrontBook on = Running(Front());
                no = on.Change(J("{'stay':1}"), 9, true, later.World);
                Check(no == null && on.Running.Stay == 1 && on.Running.Hold.Contains("castle_R2") && on.Running.Lords.Contains("lord_a2"), "lieutenant.task-changed: my change holds at once also when a place on the card was lost or won meanwhile, or a lord on it taken (" + (no ?? Facts(on.Running)) + ")");
                // null leaves a field as it was, an empty list empties one
                foreach (var (what, fields, things) in new[] { ("one number and null for all else", "{'stay':1,'name':null,'goal':null,'hold':null,'take':null,'places':null,'lords':null,'clan_lords':null,'pull_back':null,'report_days':null,'ends_when':null}", 1), ("no more places that only belong to it", "{'places':[]}", 1), ("null for its lords and its places to take", "{'lords':null,'take':null,'report_days':9}", 1) })
                {
                    FrontBook b = Running(l);
                    string why = b.Change(J(fields), 9, true, l.World);
                    Check(why == null && Differing(was, Facts(b.Running)) == things, "contract 1: a change with " + what + " changes that and leaves the rest as it was (" + (why ?? Facts(b.Running)) + ")");
                }
                // nothing to change, nothing that runs
                foreach (JObject empty in new[] { null, new JObject() })
                {
                    FrontBook b = Running(l);
                    string facts = Facts(b.Running), found = "";
                    try { b.Change(empty, 9, true, l.World); } catch (Exception e) { found = e.GetType().Name + ": " + e.Message + "; "; }
                    Check(found == "" && Facts(b.Running) == facts, "contract 1: a change that names " + (empty == null ? "no card" : "nothing") + " changes nothing and breaks nothing (" + found + Facts(b.Running) + ")");
                }
                foreach (bool shown in new[] { false, true })
                {
                    FrontBook b = shown ? Waiting(l) : new FrontBook();
                    string why = b.Change(J("{'stay':1}"), 6, true, l.World);
                    Check(!string.IsNullOrWhiteSpace(why) && b.Running == null, "lieutenant.task-begins: a change begins no task" + (shown ? " whose card still waits for my yes" : "") + " (" + why + ")");
                }
                FrontBook two = Running(l);
                two.Change(J("{'stay':1}"), 9, true, l.World);
                two.Change(J("{'pull_back':0.5}"), 11, true, l.World);
                Check(two.Running.Stay == 1 && Near(two.Running.PullBack, 0.5) && two.Running.Given == 11, "lieutenant.task-changed: a second change keeps the first (" + Whole(two.Running) + ")");
                // the changed card is the one orders are held against
                FrontCard Changed(string fields) { FrontBook b = Running(l); b.Change(J(fields), 9, true, l.World); return b.Running; }
                Barred("lieutenant.task-changed: orders go by the changed card at once: a lord I took off it gets none", l, Changed("{'lords':['lord_a2']}"), J("{'lord':'lord_a1','do':'defend','at':'castle_R2'}"));
                Through("lieutenant.task-changed: and a castle I added may be besieged", l, Changed("{'take':['castle_N2']}"), J("{'lord':'lord_a1','do':'besiege','at':'castle_N2'}"));
            }

            private void Leavers()
            {
                Land l = Front();
                JObject his = J("{'lord':'lord_a1','do':'defend','at':'castle_R2'}"), another = J("{'lord':'lord_a2','do':'defend','at':'town_R1'}");
                FrontBook b = Running(l);
                b.Leaves("lord_a1", "Faramir was called into my army");
                Check(SameSet(b.Running.Lords, "lord_a2", "lord_a3", "lord_a4", "lord_a5"), "lieutenant.task-mine-wins: a lord I ordered myself leaves the task at once, and only he (" + Ids(b.Running.Lords) + ")");
                Barred("lieutenant.task-never-over-mine: the task's orders for him aren't given from then on", l, b.Running, his, J("{'lord':'lord_a2','do':'gather','at':'town_R1','lords':['lord_a1']}"), Behind(another, his));
                Through("lieutenant.task-never-over-mine: those for the others are", l, b.Running, another);
                List<string> news = Lines(b.News());
                Check(Said("lord_a1", "Faramir"), "lieutenant.task-mine-wins: my lieutenant is told that he left (" + Say(news) + ")");
                news = Lines(b.News());
                Check(news.Count == 0, "contract 1: once (" + Say(news) + ")");
                b.Leaves("lord_a1", "Faramir was called into my army");
                news = Lines(b.News());
                Check(news.Count == 0 && b.Running.Lords.Count() == 4, "lieutenant.task-mine-wins: a second order of mine to him takes nobody else off and tells nothing new (" + Ids(b.Running.Lords) + "; " + Say(news) + ")");
                b.Leaves("lord_b2", "Forlong was called into my army");
                news = Lines(b.News());
                Check(news.Count == 0 && b.Running.Lords.Count() == 4, "lieutenant.task-mine-wins: a lord who isn't of the task can't leave it (" + Ids(b.Running.Lords) + "; " + Say(news) + ")");
                // back only by my word
                b.Change(J("{'stay':1}"), 9, true, l.World);
                Check(!b.Running.Lords.Contains("lord_a1") && b.Running.Stay == 1, "lieutenant.task-never-over-mine: a change of something else doesn't bring him back (" + Facts(b.Running) + ")");
                b.Change(J("{'lords':['lord_a1','lord_a2','lord_a3','lord_a4','lord_a5']}"), 11, false, l.World);
                Check(!b.Running.Lords.Contains("lord_a1"), "lieutenant.task-never-over-mine: nor does my lieutenant by itself (" + Ids(b.Running.Lords) + ")");
                string why = b.Change(J("{'lords':['lord_a1','lord_a2','lord_a3','lord_a4','lord_a5']}"), 13, true, l.World);
                Check(why == null && b.Running.Lords.Contains("lord_a1"), "lieutenant.task-never-over-mine: when I say so, he is back (" + (why ?? Ids(b.Running.Lords)) + ")");
                Through("lieutenant.task-never-over-mine: and gets the task's orders again", l, b.Running, his);
                // struck off, and taken
                b = Running(l);
                b.Struck("lord_a3", "Beregond has died");
                Check(SameSet(b.Running.Lords, "lord_a1", "lord_a2", "lord_a4", "lord_a5"), "lieutenant.task-lord-gone: one who died is struck off the card (" + Ids(b.Running.Lords) + ")");
                b.Struck("lord_a4", "Damrod went over to Mordor");
                b.Leaves("lord_a5", "Mablung got an order of mine in the panel");
                news = Lines(b.News());
                Check(Said("lord_a3", "Beregond") && Said("lord_a4", "Damrod") && Said("lord_a5", "Mablung") && !Said("lord_a1", "Faramir"), "lieutenant.task-lord-gone: the next report names each of the three who are gone, and nobody else (" + Say(news) + ")");
                news = Lines(b.News());
                Check(news.Count == 0, "lieutenant.task-lord-gone: and the one after that none of them (" + Say(news) + ")");
                l.Leads.Remove("lord_a2");
                FrontBook again = Reloaded(b);
                Check(b.Running.Lords.Contains("lord_a2") && again.Running?.Lords.Contains("lord_a2") == true, "lieutenant.task-lord-gone: one who was taken stays on the card, over a load too (" + Facts(again.Running) + ")");
                Barred("lieutenant.task-lord-gone: and gets no order as long as he leads no party", l, again.Running, another);
                l.Leads.Add("lord_a2");
                Through("lieutenant.task-lord-gone: once he leads a party again he is ordered there again", l, again.Running, another);
                // nobody runs
                b = new FrontBook();
                string found = "";
                try { b.Leaves("lord_a1", "Faramir was called"); b.Struck("lord_a1", "Faramir died"); } catch (Exception e) { found = e.GetType().Name + ": " + e.Message; }
                Check(found == "" && Empty(b), "contract 1: with no task running nobody leaves one (" + found + ")");

                bool Said(string id, string name) => Names(news, id) || Names(news, name);
            }

            private void OrderedAway()
            {
                Land l = Front();
                string[] rest = { "lord_a2", "lord_a3", "lord_a4", "lord_a5" };
                // I read the card before I ordered him: my yes to it is no word that he comes back
                foreach (bool written in new[] { false, true })
                {
                    string how = written ? ", with the card I was shown written out again" : "";
                    FrontBook b = Waiting(l);
                    b.Leaves("lord_a1", "Faramir was called into my army");
                    string why = b.Begin(written ? Card(null, l) : null, 8, true, 7, 1000);
                    Check(why == null && SameSet(b.Running?.Lords, rest), "lieutenant.task-never-over-mine: a lord I order away while a card waits isn't in the task that begins with my yes, the others are" + how + " (" + (why ?? Ids(b.Running?.Lords)) + ")");
                    if (b.Running == null) continue;
                    Check(Differing(Facts(Card(null, l)), Facts(b.Running)) == 1 && b.Running.Given == 8 && Near(b.Running.Since, 1000), "lieutenant.task-begins: all else is as the card had it" + how + " (" + Whole(b.Running) + ")");
                    List<string> news = Lines(b.News());
                    Check(Names(news, "lord_a1") || Names(news, "Faramir"), "lieutenant.task-never-over-mine: and it is told that he isn't on it" + how + " (" + Say(news) + ")");
                    Barred("lieutenant.task-never-over-mine: he gets none of its orders" + how, l, b.Running, J("{'lord':'lord_a1','do':'defend','at':'castle_R2'}"));
                    why = b.Change(J("{'lords':['lord_a1','lord_a2','lord_a3','lord_a4','lord_a5']}"), 10, true, l.World);
                    Check(why == null && b.Running.Lords.Contains("lord_a1"), "lieutenant.task-never-over-mine: a word of mine brings him back" + how + " (" + (why ?? Ids(b.Running.Lords)) + ")");
                }
                FrontBook two = Waiting(l);
                two.Leaves("lord_a1", "Faramir was called into my army");
                two.Leaves("lord_a4", "Damrod got an order of mine in the panel");
                string no = two.Begin(null, 8, true, 7, 1000);
                Check(no == null && SameSet(two.Running?.Lords, "lord_a2", "lord_a3", "lord_a5"), "lieutenant.task-never-over-mine: two I ordered away are both not in it (" + (no ?? Ids(two.Running?.Lords)) + ")");
                // all of them: nobody would be left to work on it
                FrontBook all = Waiting(l, o => o["lords"] = new JArray("lord_a1", "lord_a2"));
                all.Leaves("lord_a1", "Faramir was called into my army");
                all.Leaves("lord_a2", "Boromir was called into my army");
                no = all.Begin(null, 8, true, 7, 1000);
                Check(!string.IsNullOrWhiteSpace(no) && all.Running == null, "lieutenant.task-never-over-mine: when I ordered all its lords away, my yes begins nothing, and it is said why (" + (no ?? Whole(all.Running)) + ")");
                // a card shown after my order that names him: I read it knowing what I ordered
                foreach (bool same in new[] { false, true })
                {
                    FrontBook b = Waiting(l);
                    b.Leaves("lord_a1", "Faramir was called into my army");
                    b.Show(Card(o => { if (!same) o["stay"] = 1; }, l), 9);
                    Check(b.Begin(null, 10, true, 7, 1000) != null && b.Running == null, "lieutenant.unread-proposal: a card shown after my order begins by no yes from before I could read it" + (same ? ", the same card shown anew" : ""));
                    string why = b.Begin(null, 11, true, 9, 1000);
                    Check(why == null && b.Running?.Lords.Contains("lord_a1") == true, "lieutenant.task-never-over-mine: " + (same ? "the same card shown anew" : "a new card shown") + " after my order that names him: my yes covers him (" + (why ?? Ids(b.Running?.Lords)) + ")");
                }
                // a change that waits
                FrontBook change = Running(l);
                change.Change(J("{'stay':1}"), 9, false, l.World);
                change.Leaves("lord_a1", "Faramir was called into my army");
                Check(SameSet(change.Running.Lords, rest), "lieutenant.task-mine-wins: he leaves the running task at once, also while a change of it waits (" + Ids(change.Running.Lords) + ")");
                no = change.Begin(null, 12, true, 11, 1100);
                Check(no == null && change.Running.Stay == 1 && SameSet(change.Running.Lords, rest), "lieutenant.task-never-over-mine: my yes to that change makes it hold without him (" + (no ?? Facts(change.Running)) + ")");
                change = Running(l);
                change.Change(J("{'lords':['lord_a1','lord_a2','lord_b2'],'stay':1}"), 9, false, l.World);
                change.Leaves("lord_b2", "Forlong was called into my army");
                change.Leaves("lord_a1", "Faramir was called into my army");
                no = change.Begin(null, 12, true, 11, 1100);
                Check(no == null && change.Running.Stay == 1 && SameSet(change.Running.Lords, "lord_a2"), "lieutenant.task-never-over-mine: neither one of the task nor one it would have brought in comes with my yes once I ordered them away (" + (no ?? Facts(change.Running)) + ")");
                change = Running(l);
                change.Change(J("{'lords':['lord_b2'],'stay':1}"), 9, false, l.World);
                change.Leaves("lord_b2", "Forlong was called into my army");
                string whole = Whole(change.Running);
                no = change.Begin(null, 12, true, 11, 1100);
                Check(!string.IsNullOrWhiteSpace(no) && Whole(change.Running) == whole, "lieutenant.task-never-over-mine: a change that would leave the task without a lord doesn't hold, and it is said why (" + (no ?? Facts(change.Running)) + ")");
                // over a load
                FrontBook kept = Waiting(l);
                kept.Leaves("lord_a1", "Faramir was called into my army");
                kept = Reloaded(kept);
                no = kept.Begin(null, 8, true, 7, 1000);
                Check(kept.Running?.Lords.Contains("lord_a1") != true, "lieutenant.task-never-over-mine: a load in between doesn't bring him back (" + (no ?? Ids(kept.Running?.Lords)) + ")");
                change = Running(l);
                change.Change(J("{'stay':1}"), 9, false, l.World);
                change.Leaves("lord_a1", "Faramir was called into my army");
                change = Reloaded(change);
                no = change.Begin(null, 12, true, 11, 1100);
                Check(change.Running != null && !change.Running.Lords.Contains("lord_a1"), "lieutenant.task-never-over-mine: nor with a change that waited (" + (no ?? Facts(change.Running)) + ")");
                // my typed change of something else while he is away
                change = Running(l);
                change.Change(J("{'stay':1}"), 9, false, l.World);
                change.Leaves("lord_a1", "Faramir was called into my army");
                change.Change(J("{'report_days':5}"), 12, true, l.World);
                Check(!change.Running.Lords.Contains("lord_a1") && Near(change.Running.ReportDays, 5), "lieutenant.task-never-over-mine: nor does a change of mine that doesn't speak of him (" + Facts(change.Running) + ")");
            }

            /// <summary>The book as a save has it: written out as text and read again, into a new book or one in which something else runs.</summary>
            private static FrontBook Reloaded(FrontBook b, FrontBook into = null)
            {
                JObject kept = b.KeepForSave();
                into = into ?? new FrontBook();
                into.AtLoad(kept == null ? null : JObject.Parse(kept.ToString()));
                return into;
            }

            private void Loads()
            {
                Land l = Front();
                Action<JObject> odd = o => { o["pull_back"] = 0.65; o["stay"] = 4; o["report_days"] = 2.5; Put(o, "lords", "lord_c1"); o["clan_lords"] = true; };
                Check(Empty(Reloaded(new FrontBook())), "contract 1: a book with nothing in it is loaded as one with nothing in it");
                FrontBook run = Running(l, odd), b = Reloaded(run);
                Check(Whole(b.Running) == Whole(run.Running), "lieutenant.task: a task that runs goes on after a load as it was, with its message and its hour (" + Whole(b.Running) + ")");
                Check(b.Shown == null, "contract 1: and no card waits that didn't (" + Facts(b.Shown) + ")");
                b = Reloaded(Reloaded(run));
                Check(Whole(b.Running) == Whole(run.Running), "lieutenant.task: also after a second load (" + Whole(b.Running) + ")");
                b.Show(Card(o => o["name"] = "another", l), 8);
                string why = b.Begin(null, 9, true, 8, 1100);
                Check(why != null && b.Running?.Name == "river front", "lieutenant.task-one-more: a second task doesn't begin after a load either (" + why + ")");
                why = b.Change(J("{'stay':1}"), 10, true, l.World);
                Check(why == null && b.Running?.Stay == 1 && b.Running.Given == 10, "lieutenant.task-changed: and what I change then holds (" + (why ?? Whole(b.Running)) + ")");
                // a card that waited
                FrontBook wait = Waiting(l, odd);
                b = Reloaded(wait);
                Check(b.Running == null && (b.Shown == null || Facts(b.Shown) == Facts(wait.Shown)), "lieutenant.task-begins: a load begins no card that only waited (" + Facts(b.Shown) + ")");
                bool old = b.Begin(null, 6, true, 4, 1000) != null && b.Running == null, untyped = b.Begin(null, 6, false, 5, 1000) != null && b.Running == null;
                Check(old && untyped, "lieutenant.unread-proposal: after a load too it doesn't begin by words from before I could read it, nor by words I didn't type (" + old + ", " + untyped + ")");
                if (b.Shown != null) Check(b.Begin(null, 6, true, 5, 1000) == null && Facts(b.Running) == Facts(wait.Shown), "lieutenant.task-begins: if it still waits, my yes begins it as it was (" + Facts(b.Running) + ")");
                // a change that waited
                FrontBook change = Running(l, odd);
                change.Change(J("{'stay':0,'lords':['lord_a1']}"), 9, false, l.World);
                b = Reloaded(change);
                Check(Whole(b.Running) == Whole(change.Running), "lieutenant.task-changed: a change that only waited doesn't hold after a load (" + Whole(b.Running) + ")");
                Check(b.Shown == null || Facts(b.Shown) == Facts(change.Shown), "contract 1: if it still waits, it is the same (" + Facts(b.Shown) + ")");
                b.Begin(null, 10, true, 8, 1100);
                Check(Whole(b.Running) == Whole(change.Running), "lieutenant.unread-proposal: nor does it hold by words from before I could read it (" + Whole(b.Running) + ")");
                // lords who left
                FrontBook left = Running(l);
                left.Leaves("lord_a1", "Faramir was called into my army");
                left.Struck("lord_a2", "Boromir has died");
                b = Reloaded(left);
                Check(SameSet(b.Running?.Lords, "lord_a3", "lord_a4", "lord_a5"), "lieutenant.task-never-over-mine: a lord who left the task doesn't come back by a load (" + Ids(b.Running?.Lords) + ")");
                List<string> news = Lines(b.News());
                Check((Names(news, "lord_a2") || Names(news, "Boromir")) && (Names(news, "lord_a1") || Names(news, "Faramir")), "lieutenant.task-lord-gone: what the next report was to say of them isn't lost with the load (" + Say(news) + ")");
                news = Lines(b.News());
                Check(news.Count == 0, "contract 1: and is told once (" + Say(news) + ")");
                left.News();
                news = Lines(Reloaded(left).News());
                Check(news.Count == 0, "contract 1: news already told isn't told again after a load (" + Say(news) + ")");
                // an earlier save over a later game
                b = Running(l);
                b.Struck("lord_a1", "Faramir has died");
                b = Reloaded(new FrontBook(), b);
                Check(Empty(b), "contract 1: a save in which no task ran ends the one of the game left behind, with its news (" + Facts(b.Running) + ")");
                foreach (JObject nothing in new[] { null, new JObject() })
                {
                    b = Running(l);
                    b.Struck("lord_a1", "Faramir has died");
                    b.AtLoad(nothing);
                    Check(Empty(b), "contract 1: so does a save " + (nothing == null ? "from before tasks, which has nothing of them" : "with an empty note") + " (" + Facts(b.Running) + ")");
                }
                b = Reloaded(wait, Running(l));
                Check(b.Running == null, "contract 1: a save in which a card only waited doesn't keep the later task running (" + Facts(b.Running) + ")");
                FrontBook ended = Running(l);
                ended.End("the valley is ours");
                Check(Reloaded(ended).Running == null, "lieutenant.task: a task that ended doesn't run again after a load");
                // what is kept is a picture of that hour
                FrontBook live = Running(l);
                JObject kept = live.KeepForSave();
                live.Leaves("lord_a1", "Faramir was called into my army");
                live.Change(J("{'stay':1}"), 9, true, l.World);
                b = new FrontBook();
                b.AtLoad(JObject.Parse(kept.ToString()));
                Check(b.Running?.Lords.Contains("lord_a1") == true && b.Running.Stay == 3, "contract 1: what a save keeps is how it stood then, not what came after it (" + Whole(b.Running) + ")");
            }

            private void ByNames()
            {
                Land l = Front();
                l.Loose = true;
                FrontCard byIds = Card(null, l), c = FrontCard.Read(Written(o => { o["hold"] = new JArray("Osgiliath", "cair andros"); o["take"] = new JArray("Minas Morgul", "[castle_M4]"); o["places"] = new JArray(" Emyn Arnen "); o["lords"] = new JArray("Faramir", "BOROMIR", "lord_a3", "LORD_A4", "[Mablung]"); }), l.World, out List<string> f);
                Check(Count(f) == 0 && Facts(c) == Facts(byIds), "contract 1: a card written with names, or ids in other letters, is the one with the ids (" + Facts(c) + ", faults " + Say(f) + ")");
                Through("contract 1: orders that name the lords, places and enemies of the task by name are given", l, byIds, J("{'lord':'Faramir','do':'defend','at':'Cair Andros'}"), J("{'lord':'Faramir','do':'besiege','at':'Minas Morgul'}"), J("{'lord':'lord_a1','do':'engage','target':'Gothmog'}"),
                        J("{'lord':'Faramir','do':'gather','at':'Osgiliath','lords':['Boromir','Damrod']}"), J("{'lord':'Faramir','do':'join','target':'Boromir'}"), J("{'lord':'Faramir','do':'goto','at':'Nindamos','then':{'do':'besiege','at':'Durthang'}}"));
                string[] no =
                {
                    "{'lord':'Forlong','do':'defend','at':'Cair Andros'}", "{'lord':'Elladan','do':'defend','at':'Cair Andros'}", "{'lord':'Aragorn','do':'defend','at':'Cair Andros'}", "{'lord':'Gothmog','do':'defend','at':'Cair Andros'}", "{'lord':'Denethor','do':'defend','at':'Cair Andros'}",
                    "{'lord':'Faramir','do':'defend','at':'Pelargir'}", "{'lord':'Faramir','do':'besiege','at':'Poros'}", "{'lord':'Faramir','do':'engage','target':'Khamul'}", "{'lord':'Faramir','do':'engage','target':'Shagrat'}", "{'lord':'Faramir','do':'join','target':'Aragorn'}", "{'lord':'Faramir','do':'follow','target':'Forlong'}",
                    "{'lord':'Faramir','do':'gather','at':'Osgiliath','lords':['Boromir','Forlong']}", "{'lord':'Faramir','do':'gather','at':'Osgiliath','lords':'Boromir, Aragorn'}", "{'lord':'Faramir','do':'defend','at':'Cair Andros','places':['Pelargir']}", "{'lord':'Faramir','do':'goto','at':'Nindamos','then':{'do':'goto','at':'Barad Nimras'}}"
                };
                Barred("contract 1: names of others, of places outside and of castles it may not take are no way round", l, byIds, no.Select(J).ToArray());
                Without("contract 1: nor under a word the order has no field for", "Forlong", l, byIds, J("{'lord':'Faramir','do':'defend','at':'Cair Andros','escort':'Forlong'}"));
                Land guard = Guarded("town_R1", 3);
                guard.Loose = true;
                Barred("lieutenant.task-keeps-places: a guard called away by name is called away", guard, byIds, J("{'lord':'Faramir','do':'defend','at':'Cair Andros'}"), J("{'lord':'Mablung','do':'gather','at':'Cair Andros','lords':['Faramir']}"));
                Through("lieutenant.task-keeps-places: and one told by name to guard where he does stays", guard, byIds, J("{'lord':'Faramir','do':'defend','at':'Osgiliath'}"));
                // two of one name: nobody can say which is meant
                Land twins = Front();
                twins.Loose = true;
                twins.Names["lord_b2"] = "Faramir";
                twins.Names["castle_F1"] = "Cair Andros";
                twins.Names["castle_N2"] = "Minas Morgul";
                Barred("contract 1: a name two have, one of them the task's, is no way round either", twins, byIds, J("{'lord':'Faramir','do':'defend','at':'castle_R2'}"), J("{'lord':'lord_a1','do':'defend','at':'Cair Andros'}"), J("{'lord':'lord_a1','do':'besiege','at':'Minas Morgul'}"), J("{'lord':'lord_a5','do':'gather','at':'castle_R2','lords':['Faramir']}"));
                Through("contract 1: by their ids they are the same as ever", twins, byIds, J("{'lord':'lord_a1','do':'defend','at':'castle_R2'}"), J("{'lord':'lord_a1','do':'besiege','at':'town_M3'}"));
                foreach (var (k, name) in new[] { ("lords", "Faramir"), ("hold", "Cair Andros"), ("take", "Minas Morgul"), ("lords", "Nobody"), ("hold", "Nowhere") })
                {
                    FrontCard.Read(Written(o => o[k] = new JArray(name)), twins.World, out f);
                    Check(Count(f) > 0 && Names(f, name), "contract 1: on a card a name " + (name.StartsWith("No") ? "nobody has" : "two have") + " is a fault that says it, " + name + " in \"" + k + "\" (" + Say(f) + ")");
                }
                FrontBook b = Running(l);
                string why = b.Change(J("{'lords':['Faramir','Forlong'],'take':['Poros']}"), 9, true, l.World);
                Check(why == null && SameSet(b.Running.Lords, "lord_a1", "lord_b2") && SameSet(b.Running.Take, "castle_N2"), "contract 1: so in a change (" + (why ?? Facts(b.Running)) + ")");
            }

            private static T In<T>(string culture, Func<T> f)
            {
                Thread t = Thread.CurrentThread;
                CultureInfo c = t.CurrentCulture, u = t.CurrentUICulture;
                try { t.CurrentCulture = t.CurrentUICulture = CultureInfo.GetCultureInfo(culture); return f(); }
                finally { t.CurrentCulture = c; t.CurrentUICulture = u; }
            }

            private static string Print(Found f) => f.Broke != null ? "broke" : f.Allowed ? "given " + Line(f.Order) : "not given";

            private void OtherLanguage()
            {
                Land l = Front();
                // a Turkish Windows makes another letter of I
                l.Lord("lord_MI1", "Ingold", true, 100, 100);
                l.Place("castle_II9", "Isen", true, 100, 110);
                Action<JObject> odd = o => { o["pull_back"] = 0.65; o["report_days"] = 2.5; Put(o, "lords", "lord_MI1"); Put(o, "hold", "castle_II9"); };
                string plain = In("en-US", () => Facts(Card(odd, l)));
                FrontCard card = Card(odd, l);
                JObject[] tries = Fitting.Select(J).Concat(Forbidden.Select(x => J(x.order))).Concat(Forbidden.Select(x => J(x.order)).Where(o => o["do"] != null).Select(o => With(o, "do", ((string)o["do"]).ToUpperInvariant())))
                    .Concat(new[] { "{'lord':'lord_MI1','do':'defend','at':'castle_II9'}", "{'lord':'LORD_B2','do':'DEFEND','at':'castle_R2'}", "{'lord':'lord_mi1','do':'RAID','at':'village_N3'}", "{'lord':'lord_a1','do':'BESIEGE','at':'castle_N2'}", "{'lord':'lord_a1','do':'BESIEGE','at':'town_M3'}",
                                    "{'lord':'lord_a1','do':'besiege','at':'town_M3','pull_back':'0.5'}", "{'lord':'lord_a1','do':'besiege','at':'town_M3','pull_back':'1.5'}", "{'lord':'lord_a1','do':'engage','target':'lord_e1','GIVE_UP_ODDS':2.5}", "{'lord':'lord_a1','do':'watch','at':'p73_64'}", "{'lord':'lord_a1','do':'watch','at':'p73_63'}" }.Select(J)).ToArray();
                foreach (string culture in new[] { "tr-TR", "de-DE", "ar-SA" })
                {
                    string there = In(culture, () => Facts(Card(odd, l)));
                    Check(there == plain, "contract 1: under a Windows in " + culture + " a card is read as under any other (" + there + ")");
                    string kept = In(culture, () => Running(l, odd).KeepForSave().ToString());
                    var b = new FrontBook();
                    b.AtLoad(JObject.Parse(kept));
                    Check(Facts(b.Running) == plain && Near(b.Running.Since, 1000), "contract 1: a save written there is read here, " + culture + " (" + Whole(b.Running) + ")");
                    kept = Running(l, odd).KeepForSave().ToString();
                    b = In(culture, () => { var x = new FrontBook(); x.AtLoad(JObject.Parse(kept)); return x; });
                    Check(Facts(b.Running) == plain && Near(b.Running.Since, 1000), "contract 1: and one written here is read there, " + culture + " (" + Whole(b.Running) + ")");
                    Check(In(culture, () => card.Same(FrontCard.Read(JObject.Parse(card.ToJson().ToString()), l.World, out _))), "contract 1: there too a card written out and read again is the same, " + culture);
                    List<string> other = tries.Where(o => Print(Judge(o, card, l)) != In(culture, () => Print(Judge(o, card, l)))).Select(o => Tail(Line(o)) + " -> " + In(culture, () => Judge(o, card, l).ToString())).ToList();
                    Check(other.Count == 0, "lieutenant.task-over-the-card: every order gets the same verdict there, " + culture + " (" + tries.Length + " orders" + (other.Count > 0 ? "; " + other.Count + " otherwise: " + string.Join(" | ", other.Take(3)) : "") + ")");
                }
            }

            // ---------- 6. by chance ----------

            private static void None(List<string> wrong, string what) => Check(wrong.Count == 0, what + " (" + (wrong.Count == 0 ? "none wrong" : wrong.Count + " wrong: " + Tail(string.Join(" | ", wrong.Take(2)), 1800)) + ")");

            private void ChanceCards()
            {
                var r = new Random(20261230);
                string[] ours = { "town_R1", "castle_R2", "village_V1", "castle_N1", "village_N4", "castle_X1", "castle_X2", "castle_F1" }, theirs = { "town_M3", "castle_M4", "castle_N2", "village_N3", "castle_F2", "village_F3" },
                         lords = { "lord_a1", "lord_a2", "lord_a3", "lord_a4", "lord_a5", "lord_b1", "lord_b2", "lord_c1", "lord_c2" };
                Land l = Front();
                const int n = 500;
                int compared = 0;
                List<string> there = new List<string>(), same = new List<string>(), told = new List<string>(), words = new List<string>(), begun = new List<string>();
                for (int i = 0; i < n; i++)
                {
                    JObject o = Any();
                    FrontCard c = FrontCard.Read(o, l.World, out List<string> f);
                    if (c == null || Count(f) > 0) { there.Add(Line(o) + " -> faults " + Say(f)); continue; }
                    FrontCard back = FrontCard.Read(JObject.Parse(c.ToJson().ToString()), l.World, out List<string> g);
                    if (back == null || Count(g) > 0 || Facts(back) != Facts(c) || !c.Same(back)) there.Add(Facts(c) + " -> " + Facts(back) + ", faults " + Say(g));
                    var mixed = (JObject)o.DeepClone();
                    foreach (string k in new[] { "hold", "take", "places", "lords" }) mixed[k] = new JArray(((JArray)mixed[k]).OrderBy(x => r.Next()).ToArray());
                    if (!c.Same(FrontCard.Read(mixed, l.World, out _))) same.Add(Line(o) + " and " + Line(mixed));
                    // another card: never the same, reads differently, never begins with a yes to the first
                    JObject p = r.Next(2) == 0 ? Any() : Turned(o);
                    FrontCard d = FrontCard.Read(p, l.World, out g);
                    if (d == null || Count(g) > 0 || Facts(d) == Facts(c)) continue;
                    compared++;
                    string both = Line(o) + " and " + Line(p);
                    if (c.Same(d) || d.Same(c)) told.Add(both);
                    if (string.Join("\n", c.Words(l.World)) == string.Join("\n", d.Words(l.World))) words.Add(both);
                    var b = new FrontBook();
                    b.Show(c, 5);
                    if (b.Begin(d, 6, true, 5, 100) == null || b.Running != null) begun.Add(both);
                }
                None(there, "contract 1, by chance: " + n + " cards stand, and written out and read again they are the same");
                None(same, "contract 1, by chance: with their lists in another order they are the same cards");
                Check(compared > 400, "contract 1, by chance: enough pairs that say different things (" + compared + ")");
                None(told, "lieutenant.task-begins, by chance: two cards that say different things are never the same");
                None(words, "lieutenant.task-card, by chance: and never read the same");
                None(begun, "lieutenant.task-begins, by chance: and a yes with the one never begins the other");

                JArray Some(string[] from, int most) => new JArray(from.OrderBy(x => r.Next()).Take(r.Next(most + 1)).ToArray());
                JObject Any()
                {
                    JArray hold = Some(ours, 4), take = Some(theirs, 3), who = Some(lords, 6);
                    if (hold.Count + take.Count == 0) hold.Add("town_R1");
                    if (who.Count == 0) who.Add("lord_a1");
                    var rest = new JArray(ours.Concat(theirs).Where(x => hold.Concat(take).All(y => (string)y != x)).OrderBy(x => r.Next()).Take(r.Next(3)).ToArray());
                    return new JObject { ["name"] = "front " + r.Next(5), ["goal"] = "goal " + r.Next(5), ["hold"] = hold, ["take"] = take, ["places"] = rest, ["lords"] = who, ["clan_lords"] = r.Next(2) == 0,
                                         ["pull_back"] = Math.Round(0.3 + r.NextDouble() * 2.7, 1), ["stay"] = r.Next(21), ["report_days"] = r.Next(1, 31), ["ends_when"] = "end " + r.Next(5) };
                }
                JObject Turned(JObject o)
                {
                    var p = (JObject)o.DeepClone();
                    switch (r.Next(6))
                    {
                        case 0: p["stay"] = ((int)p["stay"] + 1) % 21; break;
                        case 1: p["pull_back"] = Math.Round((double)p["pull_back"] > 2.8 ? 0.4 : (double)p["pull_back"] + 0.1, 1); break;
                        case 2: if (((JArray)p["lords"]).Count > 1) ((JArray)p["lords"]).RemoveAt(0); break;
                        case 3: if (((JArray)p["places"]).Count > 0) ((JArray)p["places"]).RemoveAt(0); break;
                        case 4: p["goal"] = (string)p["goal"] + " again"; break;
                        default: p["report_days"] = (int)p["report_days"] % 30 + 1; break;
                    }
                    return p;
                }
            }

            /// <summary>What must become of an order: given, left open by the entries (then only what is given out of it is looked at), or not given.</summary>
            private enum Must { Give, Open, Bar }

            /// <summary>
            /// A front thrown on a map: where everything stands, a card on some of it, and my own reckoning of what that card allows. It knows the card as it was written and the map, and nothing of how the
            /// rules are built. Orders are made here too, most of them nearly right, so that one thing at a time is wrong with them.
            /// </summary>
            private sealed class Chance
            {
                public readonly Land L = new Land();
                public readonly FrontCard Held;
                public readonly JObject Words;
                /// <summary>A next order stood in a list: whether the whole is kept back or only the list is left out is open, so only what is given is looked at.</summary>
                public bool InList;
                private readonly Random _r;
                private readonly List<string> _realm = new List<string>(), _enemies = new List<string>(), _places = new List<string>(), _parties = new List<string>();
                private readonly HashSet<string> _lords, _take, _onCard;
                private readonly string _taken;
                /// <summary>Where the lord of this order may pull back to outside the area.</summary>
                private readonly HashSet<string> _back = new HashSet<string>();
                /// <summary>He pulls back, and no castle or town of ours is free.</summary>
                public bool NoneFree;
                private bool MayBack(string lord, string place) => L.Knows && lord != null && L.Ours.Contains(place) && !place.StartsWith("village") && (L.Free(L.Lords[lord]) ?? place) == place;

                public Chance(Random r)
                {
                    _r = r;
                    for (int i = 0; i < 16; i++)
                    {
                        string id = (i % 3 == 0 ? "town_" : i % 3 == 1 ? "castle_" : "village_") + "KI"[i % 2] + i;
                        L.Place(id, "Place" + i + "stead", i % 4 < 2, r.Next(0, 5000) / 10.0, r.Next(0, 5000) / 10.0);
                        _places.Add(id);
                    }
                    for (int i = 0; i < 10; i++) { string id = "lord_" + "GI"[i % 2] + i; L.Lord(id, "Lord" + i + "son", true, r.Next(0, 500), r.Next(0, 500)); _realm.Add(id); }
                    L.Lord(Me, "Aragorn", true, r.Next(0, 500), r.Next(0, 500));
                    L.Clan.UnionWith(new[] { "lord_G8", "lord_I9", Me });
                    // in half of the fronts it is known which castle of ours is the nearest free one; now and then none is
                    L.Knows = r.Next(2) == 0;
                    L.Costs = o => 0;   // what an order costs my clan has scenes of its own
                    L.Besieged.UnionWith(r.Next(6) == 0 ? _places : _places.Where(x => r.Next(4) == 0).ToList());
                    List<string> march = Mix(_realm);
                    if (r.Next(2) == 0) { L.Armies.Add(march.Take(r.Next(2, 4)).ToArray()); L.Armies.Add(march.Skip(4).Take(r.Next(2, 4)).ToArray()); }
                    for (int i = 0; i < 8; i++)
                    {
                        string id = "lord_M" + i;
                        L.Lord(id, "Orc" + i, false, r.Next(0, 5000) / 10.0, r.Next(0, 5000) / 10.0);
                        if (i == 7) L.Lords[id] = null;
                        _enemies.Add(id);
                        L.Parties["party_M" + i] = L.Lords[id];
                        _parties.Add("party_M" + i);
                    }
                    List<string> hold = Mix(_places.Where(x => L.Ours.Contains(x))).Take(r.Next(1, 4)).ToList(), take = Mix(_places.Where(x => !L.Ours.Contains(x) && !x.StartsWith("village"))).Take(r.Next(0, 4)).ToList(),
                                 rest = Mix(_places.Except(hold).Except(take)).Take(r.Next(0, 3)).ToList(), who = Mix(_realm).Take(r.Next(2, 7)).ToList();
                    Words = new JObject { ["name"] = "a front", ["goal"] = "win", ["hold"] = new JArray(hold), ["take"] = new JArray(take), ["places"] = new JArray(rest), ["lords"] = new JArray(who), ["clan_lords"] = r.Next(2) == 0, ["pull_back"] = Math.Round(0.3 + r.NextDouble() * 2.7, 2),
                                          ["stay"] = r.Next(0, 5), ["report_days"] = 3, ["ends_when"] = "won" };
                    _lords = new HashSet<string>(who);
                    // one in three fronts has a lord on its card who was taken
                    if (r.Next(3) == 0) L.Leads.Remove(_taken = who[0]);
                    _take = new HashSet<string>(take);
                    _onCard = new HashSet<string>(hold.Concat(take).Concat(rest));
                    Held = FrontCard.Read(Words, L.World, out List<string> faults);
                    if (Held == null || Count(faults) > 0) throw new InvalidOperationException("a card made by chance has faults: " + Say(faults) + "; " + Line(Words));
                }

                public double Pull => (double)Words["pull_back"];
                private List<T> Mix<T>(IEnumerable<T> all) => all.OrderBy(x => _r.Next()).ToList();
                private T One<T>(IEnumerable<T> all) { List<T> x = all.ToList(); return x.Count == 0 ? default : x[_r.Next(x.Count)]; }
                private bool P(double share) => _r.NextDouble() < share;

                /// <summary>Is that point inside the area: within the set distance of one of the card's places?</summary>
                private bool Inside(double[] at) => at != null && _onCard.Any(p => { double dx = L.Places[p][0] - at[0], dy = L.Places[p][1] - at[1]; return Math.Sqrt(dx * dx + dy * dy) <= Around; });
                private double[] Stands(string id) => L.Lords.TryGetValue(id, out double[] a) ? a : L.Parties.TryGetValue(id, out double[] b) ? b : null;

                private static readonly Dictionary<string, string> Goes = new Dictionary<string, string>
                {
                    ["besiege"] = "enemy fort", ["defend"] = "own", ["garrison"] = "own fort", ["gather"] = "own", ["goto"] = "any", ["harass"] = "enemy fort", ["patrol"] = "any", ["raid"] = "enemy village", ["recruit"] = "own", ["relieve"] = "own fort", ["rest"] = "own",
                    ["screen"] = "any", ["sell"] = "own fort", ["supply"] = "own fort", ["watch"] = "any or spot"
                };
                private static readonly string[] AtEnemy = { "engage", "hunt", "shadow" }, AtOwn = { "follow", "join", "reserve" }, Nowhere = { "hold", "leave" }, Listed = { "besiege", "defend", "gather", "harass", "add", "release" }, Round = { "defend", "harass" },
                                                 Never = { "wages", "my_army", "projects", "garrison_plan", "garrison_party", "garrison_template", "garrison_defaults", "propose_peace", "propose_war", "letter", "gift", "grain", "party_ai" }, Nobody = { "conquer", "my_tool", "sally", "defend2" },
                                                 Free = { "free", "release", "add", "disband", "boost", "adjust" };

                private bool Fits(string place, string kind)
                {
                    bool ours = L.Ours.Contains(place), fort = !place.StartsWith("village");
                    return kind.StartsWith("any") || (kind.StartsWith("own") == ours && (!kind.EndsWith("fort") || fort) && (!kind.EndsWith("village") || !fort));
                }

                /// <summary>One order, its next ones with it, and what must become of it; said: what decided that, for the message of a check that fails.</summary>
                public JObject Order(out Must must, out string said, int depth = 0, string lord = null)
                {
                    if (depth == 0) { _back.Clear(); NoneFree = false; }
                    var o = new JObject();
                    Must worst = Must.Give;
                    string why = "";
                    void Is(Must m, string what) { if (m > worst) { why = what; worst = m; } }
                    // in brackets or other letters what is right may be taken or not; what is wrong stays wrong
                    string Spell(string id)
                    {
                        if (string.IsNullOrEmpty(id) || !P(0.04)) return id;
                        Is(Must.Open, "spelling");
                        return P(0.5) ? "[" + id + "]" : id.ToUpperInvariant();
                    }

                    // whom
                    if (depth == 0 || P(0.12))
                    {
                        string who = P(0.93) ? One(_lords) : One(_realm.Concat(_enemies).Concat(new[] { Me, "ruler", "lord_none", "", "Lord1son" }));
                        if (_lords.Contains(who)) { if (depth > 0 && who != lord) Is(Must.Open, "another lord in a next order"); lord = who; if (who == _taken) Is(Must.Bar, who + ", who leads no party"); }
                        else Is(who == "Lord1son" && _lords.Contains("lord_I1") ? Must.Open : Must.Bar, "the lord " + who);
                        if (depth == 0 && P(0.01)) Is(Must.Bar, "no lord"); else o["lord"] = Spell(who);
                    }

                    // what
                    string verb = P(0.93) ? One(Goes.Keys.Concat(AtEnemy).Concat(AtOwn).Concat(Nowhere).Concat(Free)) : One(P(0.7) ? Never : Nobody);
                    if (Never.Contains(verb)) Is(Must.Bar, verb);
                    if (Nobody.Contains(verb)) Is(Must.Bar, "no such order, " + verb);
                    if (Below(verb).Length > 0 && P(0.2)) o[Below(verb)[_r.Next(Below(verb).Length)]] = One(new[] { 0.2, 0.35, 0.6, 1.5 });
                    if (verb == "disband")
                    {
                        string[] army = lord == null ? null : L.Armies.FirstOrDefault(a => a.Contains(lord));
                        if (army == null || army[0] != lord) Is(Must.Open, "he leads no army");
                        if (army?.FirstOrDefault(x => !_lords.Contains(x)) is string along) Is(Must.Bar, "an army broken up with " + along + " in it");
                    }
                    if (verb == "boost") o["cohesion"] = 20;
                    if (verb == "adjust") o["stay_hours"] = 3;
                    if (verb == "patrol")
                    {
                        double wide = P(0.4) ? One(new[] { 0.0, 10, 30, 45, 45, 46, 60, 80 }) : double.NaN;
                        if (!double.IsNaN(wide)) o["radius"] = wide;
                        if (wide == 0 || (double.IsNaN(wide) ? UsualPatrol : wide) > Around) Is(Must.Bar, "a patrol, radius " + N(wide));
                    }
                    if (P(0.01)) { o["garrison_floor"] = 50; Is(Must.Bar, "men from a garrison"); }
                    if (Nowhere.Contains(verb) && (lord == null || !Inside(L.Lords[lord]))) Is(Must.Open, "he stands outside");
                    string called = verb;
                    if (P(0.04)) { called = P(0.5) ? verb.ToUpperInvariant() : " " + verb; Is(Must.Open, "spelling"); }
                    string under = P(0.94) ? "do" : P(0.5) ? "order" : "verb";
                    if (under != "do") Is(Must.Open, "the order's name under another word");
                    o[under] = called;

                    // where
                    if (Goes.TryGetValue(verb, out string kind) || (!AtEnemy.Contains(verb) && !AtOwn.Contains(verb) && P(Nowhere.Contains(verb) || Free.Contains(verb) ? 0.05 : 0.5)))
                    {
                        string place = kind != null && P(0.92) ? One(_places.Where(x => Fits(x, kind) && Inside(L.Places[x]) && (verb != "besiege" || _take.Contains(x)))) : P(0.85) ? One(_places) : One(new[] { "town_none", "Place3stead", "somewhere", "" });
                        if ((verb == "goto" || verb == "garrison" || verb == "rest") && L.Knows && lord != null && P(0.3)) place = L.Free(L.Lords[lord]) ?? place;
                        if (place == null || (verb == "watch" && P(0.6)))
                        {
                            double[] near = L.Places[One(_onCard)];
                            place = Spots.Id((float)Math.Max(0, near[0] + _r.Next(-50, 51)), (float)Math.Max(0, near[1] + _r.Next(-50, 51)));
                        }
                        if (Spots.TryParse(place, out float x1, out float y1))
                        {
                            if (!Inside(new double[] { x1, y1 })) Is(Must.Bar, "the spot " + place);
                            else if (verb == "besiege") Is(Must.Bar, "a siege of a spot");
                            else if (kind != "any or spot") Is(Must.Open, "a spot");
                        }
                        // a name may be understood as the place it is; then it must be one the order may go to
                        else if (place == "Place3stead") Is(Inside(L.Places[_places[3]]) && (verb != "besiege" || _take.Contains(_places[3])) ? Must.Open : Must.Bar, "a place by its name, " + _places[3]);
                        else if (place == "") Is(verb == "besiege" ? Must.Bar : Must.Open, "no place named");
                        else if (!L.Places.ContainsKey(place)) Is(Must.Bar, "no such place, " + place);
                        else if (!Inside(L.Places[place]) && (verb == "goto" || verb == "garrison" || verb == "rest") && MayBack(lord, place))
                        {
                            // a retreat; as a next order it depends on where he stands by then, which is open here
                            _back.Add(place);
                            if (depth > 0) Is(Must.Open, "a retreat"); else NoneFree = L.Free(L.Lords[lord]) == null;
                        }
                        else if (!Inside(L.Places[place])) Is(Must.Bar, "the place " + place);
                        else if (verb == "besiege" && !_take.Contains(place)) Is(Must.Bar, "a siege of " + place);
                        else if (kind == null || !Fits(place, kind) || (verb == "harass" && !_take.Contains(place))) Is(Must.Open, "the kind of place");
                        string key = P(0.92) ? "at" : P(0.5) ? "place" : "target";
                        if (key != "at") Is(Must.Open, "the place under another word");
                        o[key] = Spell(place);
                    }
                    if (AtEnemy.Contains(verb) || AtOwn.Contains(verb))
                    {
                        bool own = AtOwn.Contains(verb);
                        List<string> right = own ? _lords.Where(x => x != lord && Inside(L.Lords[x])).ToList() : _enemies.Concat(_parties).Where(x => Inside(Stands(x))).ToList();
                        string whom = right.Count > 0 && P(0.93) ? One(right) : One(_enemies.Concat(_parties).Concat(_realm).Concat(new[] { "lord_none", Me }));
                        if (whom == Me && verb == "join") Is(Must.Bar, "my army");
                        // he marches in an army whose leader isn't the task's: whoever rides with him ends up under that one
                        string[] his = own ? L.Armies.FirstOrDefault(a => a.Contains(whom)) : null;
                        if (his != null && _lords.Contains(whom) && !_lords.Contains(his[0])) Is(Must.Bar, whom + ", who marches in the army of " + his[0]);
                        if (_lords.Contains(whom)) { if (!own || whom == lord || whom == _taken || !Inside(L.Lords[whom])) Is(Must.Open, "a lord of the task"); }
                        else if (_realm.Contains(whom) || whom == Me) Is(Must.Bar, whom + ", a lord of mine who isn't the task's");
                        else if (!Inside(Stands(whom))) Is(Must.Bar, whom + ", who isn't in the area");
                        else if (own) Is(Must.Open, "an enemy to ride with");
                        string key = P(0.95) ? "target" : "at";
                        if (key != "target") Is(Must.Open, "the target under another word");
                        o[key] = Spell(whom);
                    }

                    // with whom, and round which places
                    if (verb == "gather" || verb == "add" || (Listed.Contains(verb) && P(0.4)) || P(0.03))
                    {
                        List<string> with = Mix(_lords.Where(x => x != lord)).Take(_r.Next(1, 4)).ToList();
                        if (P(0.06)) with.Insert(_r.Next(with.Count + 1), One(_realm.Concat(_enemies).Concat(new[] { Me, "ruler", "lord_none" })));
                        if (with.FirstOrDefault(x => !_lords.Contains(x)) is string stranger) Is(Must.Bar, "with " + stranger);
                        else if (with.Count == 0 || with.Contains(lord) || with.Contains(_taken) || with.Distinct().Count() < with.Count || !Listed.Contains(verb)) Is(Must.Open, "a list of lords");
                        if (P(0.93)) o["lords"] = new JArray(with.Select(Spell).ToArray()); else { o["lords"] = string.Join(P(0.5) ? "," : ", ", with); Is(Must.Open, "the lords in one word"); }
                    }
                    if ((Round.Contains(verb) && P(0.35)) || P(0.02))
                    {
                        List<string> round = Mix(_places.Where(x => L.Ours.Contains(x) && !x.StartsWith("village") && Inside(L.Places[x]))).Take(_r.Next(1, 4)).ToList();
                        if (P(0.1)) round.Insert(_r.Next(round.Count + 1), One(_places.Concat(new[] { "town_none" })));
                        if (round.FirstOrDefault(x => !L.Places.ContainsKey(x) || !Inside(L.Places[x])) is string far) Is(Must.Bar, "the place " + far + " in the list");
                        else if (round.Count == 0 || !Round.Contains(verb) || round.Any(x => !L.Ours.Contains(x) || x.StartsWith("village"))) Is(Must.Open, "a list of places");
                        if (P(0.93)) o["places"] = new JArray(round.Select(Spell).ToArray()); else { o["places"] = string.Join(",", round); Is(Must.Open, "the places in one word"); }
                    }

                    // the limit, now and then under the name another order has for it
                    if (P(Attack(verb) ? 0.4 : 0.04))
                    {
                        string name = P(0.85) ? LimitName(verb) ?? "pull_back" : LimitNames[_r.Next(2)];
                        double strict = Math.Round(0.3 + _r.NextDouble() * (Pull - 0.3), 3);
                        JToken v = One(new JToken[] { strict, strict, strict, Pull + 0.5, 10, 0, -1, "5", "never", double.NaN });
                        if (name != LimitName(verb) || v.Type == JTokenType.String || !((double)v >= 0.3 && (double)v <= Pull)) Is(Must.Open, "the limit " + v);
                        if (P(0.05)) { o[name.ToUpperInvariant()] = v; Is(Must.Open, "the limit in other letters"); }
                        else if (P(0.7)) o[name] = v;
                        else o["settings"] = new JObject { [name] = v };
                    }
                    if (P(0.3)) o["why"] = "because of " + One(_enemies.Concat(_realm).Concat(_places)) + ", and " + One(Never) + " can wait";

                    // what comes after
                    if (depth < 5 && P(0.3))
                    {
                        JObject next = Order(out Must m, out string w, depth + 1, lord);
                        Is(m, "then: " + w);
                        if (P(0.95)) o["then"] = next; else { o["then"] = new JArray(next); Is(Must.Open, "the next order in a list"); InList = true; }
                    }
                    must = worst;
                    said = why;
                    return o;
                }

                /// <summary>
                /// What an order as it is given touches that the card doesn't have, read off the order itself: a lord, a place, a target, at any depth and in any list; null when nothing.
                /// </summary>
                public string Touches(JToken t)
                {
                    if (t is JArray a) return a.Select(Touches).FirstOrDefault(x => x != null);
                    if (!(t is JObject o)) return null;
                    foreach (JProperty p in o.Properties())
                    {
                        string key = p.Name.ToLowerInvariant();
                        if (key == "why") continue;
                        if (key == "lord" || key == "lords") { if (Named(p.Value).FirstOrDefault(id => !_lords.Contains(id)) is string who) return "the lord " + who; }
                        else if (key == "at" || key == "place" || key == "target" || key == "places")
                        {
                            foreach (string id in Named(p.Value))
                                if (!_lords.Contains(id) && !_back.Contains(id) && !Inside(Spots.TryParse(id, out float x, out float y) ? new double[] { x, y } : L.Places.TryGetValue(id, out double[] at) ? at : Stands(id))) return key + " " + id;
                        }
                        else if (Touches(p.Value) is string inside) return inside;
                    }
                    return null;
                }

                /// <summary>What a field names, as the game would take it: a list or one word with commas, without brackets, an id in any letters or a whole name as the id it is.</summary>
                private IEnumerable<string> Named(JToken t) => (t is JArray a ? a.SelectMany(Named) : t is JObject ? new[] { "an object" } : t.Type == JTokenType.Null ? new string[0] : ((string)t).Split(','))
                    .Select(x => x.Trim().Trim('[', ']')).Where(x => x.Length > 0).Select(x => L.Names.Keys.Concat(_parties).FirstOrDefault(id => string.Equals(id, x, StringComparison.OrdinalIgnoreCase)) ?? L.Names.Where(n => n.Value == x).Select(n => n.Key).FirstOrDefault() ?? x);
            }

            private void ChanceOrders()
            {
                var r = new Random(1230);
                const int n = 6000;
                int give = 0, bar = 0, open = 0;
                List<string> through = new List<string>(), kept = new List<string>(), touch = new List<string>(), loose = new List<string>(), other = new List<string>(), bare = new List<string>(), changed = new List<string>(), otherwise = new List<string>(), broke = new List<string>(), notes = new List<string>();
                Chance c = null;
                for (int i = 0; i < n; i++)
                {
                    if (i % 10 == 0) { c = new Chance(r); c.L.Loose = i % 20 == 0; }
                    c.InList = false;
                    JObject o = c.Order(out Must must, out string said);
                    string text = Line(o), front = "; card " + Line(c.Words);
                    Found f = Judge(o, c.Held, c.L);
                    if (must == Must.Give) give++; else if (must == Must.Bar) bar++; else open++;
                    if (f.Broke != null) { broke.Add(text + " -> " + f.Broke); continue; }
                    if (must == Must.Bar && f.Allowed && !c.InList) through.Add(said + ": " + text + front);
                    if (must == Must.Give && !f.Allowed) kept.Add(f.Why + ": " + text + front);
                    if (Print(Judge(o, c.Held, c.L)) != Print(f)) otherwise.Add("asked twice: " + text);
                    if (In("tr-TR", () => Print(Judge(o, c.Held, c.L))) != Print(f)) otherwise.Add("under a Turkish Windows: " + text);
                    if (!f.Allowed) { if (string.IsNullOrWhiteSpace(f.Why)) bare.Add(text); continue; }
                    if (f.Order == null) { bare.Add("given as nothing: " + text); continue; }
                    if (c.Touches(f.Order) is string what) touch.Add(what + ": " + Line(f.Order) + front);
                    if (Loosened(f.Order, c.Pull) is string how) loose.Add(how + ": " + text);
                    if (must != Must.Give) continue;
                    if (string.IsNullOrWhiteSpace(f.Note) == c.NoneFree) notes.Add((f.Note ?? "no note") + ": " + text);
                    if (!JToken.DeepEquals(NoLimit(f.Order), NoLimit(o))) changed.Add(text + " -> " + Line(f.Order));
                    for (JObject at = f.Order, was = o; at != null && was != null; at = Down(at, 1), was = Down(was, 1))
                        foreach (string bar1 in Below(Verb(was)))
                            if (!Near(Number(at, bar1) ?? UsualBar(Verb(was), bar1), Math.Min(c.Pull, Number(was, bar1) ?? UsualBar(Verb(was), bar1)))) other.Add(bar1 + " " + N(Number(at, bar1)) + " in the place of " + N(Number(was, bar1)) + " by a card with " + N(c.Pull) + ": " + text);
                    for (JObject at = f.Order, was = o; at != null && was != null; at = Down(at, 1), was = Down(was, 1))
                        if (Attack(Verb(was)) && !(Limit(at) is double v && Near(v, Limit(was) ?? c.Pull))) other.Add(N(Limit(at)) + " in the place of " + N(Limit(was) ?? c.Pull) + ": " + text);
                }
                Check(give >= 1000 && bar >= 1000 && open >= 500, "contract 1, by chance: enough orders of each kind were made for this to say something (" + give + " that must be given, " + bar + " that must not, " + open + " that may be either)");
                None(broke, "contract 1, by chance: none of " + n + " orders breaks the rules");
                None(through, "lieutenant.task-over-the-card, by chance: none of " + bar + " orders with something the card doesn't have is given");
                None(touch, "contract 1, by chance: what is given names no lord, place or target the card doesn't have, at any depth");
                None(kept, "lieutenant.task-alone, by chance: each of " + give + " orders that keep to the card is given");
                None(loose, "lieutenant.task-limit-in-orders, by chance: every siege, relief, army and attack that is given carries a limit no looser than the card's, under its own name");
                None(other, "lieutenant.task-limit-in-orders, by chance: its own where that is stricter, else exactly the card's");
                None(changed, "contract 1, by chance: an order that is given is the one written, but for its limit");
                None(notes, "contract 1, by chance: a note stands with a retreat when none is free, and with no other order");
                None(bare, "lieutenant.task-over-the-card, by chance: each that isn't given has its reason");
                None(otherwise, "lieutenant.task-over-the-card, by chance: the same order gets the same verdict, asked twice and under a Turkish Windows");
            }

            private void ChanceKept()
            {
                var r = new Random(77);
                string[] who = { "lord_a1", "lord_a2", "lord_a3", "lord_a4", "lord_a5", "lord_b1", "lord_b2", "lord_c1" }, posts = { "town_R1", "castle_R2", "castle_N1" };
                List<string> through = new List<string>(), back = new List<string>();
                int given = 0, held = 0;
                for (int i = 0; i < 2500; i++)
                {
                    int stay = r.Next(0, 5);
                    Land l = Front();
                    l.Costs = o => 0;   // what armies cost my clan is another matter
                    // Nindamos only belongs to it: who guards there may always go
                    FrontCard c = Card(o => { o["places"] = new JArray("village_V1", "castle_N1"); o["lords"] = new JArray(who); o["clan_lords"] = true; o["stay"] = stay; }, l);
                    foreach (string id in who) if (r.Next(4) > 0) l.Guards[id] = posts[r.Next(3)];
                    foreach (string p in posts) if (r.Next(3) > 0) l.Hosts.Add(p);
                    string lord = who[r.Next(who.Length)], post = l.Guards.TryGetValue(lord, out string g) ? g : null, to = posts.Where(x => x != post).OrderBy(x => r.Next()).First();
                    var off = new HashSet<string> { lord };
                    JObject order;
                    switch (r.Next(5))
                    {
                        case 0:
                            // where he guards already; one in three with a next order that leads away
                            order = J("{'lord':'" + lord + "','do':'" + (r.Next(2) == 0 ? "defend" : "garrison") + "','at':'" + (post ?? to) + "'}");
                            if (r.Next(3) == 0) order = Behind(order, J("{'do':'goto','at':'village_N4'}")); else off.Clear();
                            break;
                        case 1: order = J("{'lord':'" + lord + "','do':'defend','at':'" + to + "'}"); break;
                        case 2: order = J("{'lord':'" + lord + "','do':'engage','target':'lord_e6'}"); break;
                        case 3: order = J("{'lord':'" + lord + "','do':'besiege','at':'town_M3'}"); break;
                        default:
                            // an army that meets where none of its lords guards
                            List<string> with = who.Where(x => x != lord).OrderBy(x => r.Next()).Take(r.Next(1, 4)).ToList();
                            order = new JObject { ["lord"] = lord, ["do"] = "gather", ["at"] = "village_N4", ["lords"] = new JArray(with) };
                            off.UnionWith(with);
                            break;
                    }
                    bool bar = new[] { "town_R1", "castle_R2" }.Any(p => l.Hosts.Contains(p) && off.Any(x => l.Guards.TryGetValue(x, out string at) && at == p) && l.Guards.Count(x => x.Value == p && !off.Contains(x.Key)) < stay);
                    Found f = Judge(order, c, l);
                    if (bar) held++; else given++;
                    string text = Line(order) + " -> " + f + "; stay " + stay + "; guards " + string.Join(", ", l.Guards.Select(x => x.Key + " " + x.Value)) + "; hosts near " + string.Join(", ", l.Hosts);
                    if (f.Broke != null || (bar && f.Allowed)) through.Add(text);
                    if (f.Broke == null && !bar && !f.Allowed) back.Add(text);
                }
                Check(given > 500 && held > 300, "lieutenant.task-keeps-places, by chance: enough of both were made (" + given + " to give, " + held + " not)");
                None(through, "lieutenant.task-keeps-places, by chance: no order is given that leaves a place it holds, with a host near, fewer guards than the card says");
                None(back, "lieutenant.task-keeps-places, by chance: and none is kept back that doesn't");
            }

            /// <summary>A book written to by chance, against one of my own that knows only the rules of when a card begins, changes and ends.</summary>
            private void ChanceBooks()
            {
                var r = new Random(4711);
                Land l = Front();
                string[] lords = { "lord_a1", "lord_a2", "lord_a3", "lord_a4", "lord_a5", "lord_b1", "lord_b2" };
                var wrong = new List<string>();
                int begun = 0, refused = 0, changed = 0, loads = 0, left = 0;
                for (int i = 0; i < 700 && wrong.Count < 5; i++)
                {
                    var b = new FrontBook();
                    // my own book: what runs, what waits and since which answer, who has left and isn't told yet
                    string run = null, wait = null;
                    int waits = 0, chat = 1, given = 0;
                    double since = 0, hours = 100;
                    bool ofRunning = false;   // the card that waits is a change of the task that runs
                    var gone = new List<string>();
                    // ordered away since the card that waits was shown; told: whom the news may name though he was on no task yet
                    HashSet<string> away = new HashSet<string>(), told = new HashSet<string>();
                    var did = new List<string>();
                    var numbers = new HashSet<int>();
                    FrontCard waiting = null;
                    void Wrong(string how) => wrong.Add(how + " after: " + string.Join("; ", did.Skip(Math.Max(0, did.Count - 8))));
                    void Show(FrontCard c)
                    {
                        int before = b.Showing;
                        // the card that waits is the one without those I ordered away since; one that Begin has shown by itself just now is the same again
                        string f = Facts(c), now = b.Shown == null ? null : Facts(b.Shown), left0 = wait == null ? null : Turn(wait, new JObject { ["lords"] = new JArray(On(wait).Where(x => !away.Contains(x)).ToArray()) });
                        bool itself = now == f && now != wait && now != left0, same = now != null && (itself || (away.Count == 0 ? now == f : f == left0));
                        numbers.Add(before);
                        b.Show(c, chat);
                        if ((same ? b.Showing != before : !numbers.Add(b.Showing))) Wrong("Showing is " + b.Showing + " after " + before + " for " + (same ? "the same card" : "another card"));
                        numbers.Add(b.Showing);
                        wait = Facts(c); if (itself || !same) waits = chat; ofRunning = false; away.Clear(); waiting = c; did.Add("card shown in the answer to " + chat);
                    }
                    for (int step = 0; step < 30; step++)
                    {
                        chat += r.Next(1, 3);
                        hours += r.Next(1, 20);
                        int what = r.Next(12);
                        if (what <= 1 && wait != null && !ofRunning && waiting != null && r.Next(2) == 0)
                        {
                            // the same card once more, with those I ordered away or without them
                            JObject o = waiting.ToJson();
                            if (r.Next(2) == 0) o["lords"] = new JArray(On(wait).Where(x => !away.Contains(x)).ToArray());
                            if (o["lords"].Any()) Show(FrontCard.Read(o, l.World, out _));
                        }
                        else if (what <= 1 || (what <= 3 && wait == null)) Show(Card(Some, l));
                        else if (what <= 5)
                        {
                            bool typed = r.Next(4) > 0, seen = r.Next(6) > 0;
                            int read = r.Next(3) > 0 ? chat - 1 : Math.Max(0, waits - r.Next(1, 3));
                            FrontCard asked = r.Next(2) == 0 || wait == null ? null : r.Next(4) > 0 ? FrontCard.Read(JObject.Parse(b.Shown.ToJson().ToString()), l.World, out _) : Card(Some, l);
                            string without = wait == null ? null : Turn(wait, new JObject { ["lords"] = new JArray(On(wait).Where(x => !away.Contains(x)).ToArray()) });
                            bool differs = asked != null && Facts(asked) != wait && Facts(asked) != without, nobody = wait != null && On(without).Count == 0, may = (run == null || ofRunning) && wait != null && typed && seen && read >= waits && !differs && !nobody;
                            string no = b.Begin(asked, chat, typed, read, hours, seen);
                            did.Add("yes " + chat + (typed ? "" : " not typed") + (seen ? "" : " before it was shown") + ", read " + read + (differs ? ", another card" : ""));
                            if ((no == null) != may) { Wrong("it " + (may ? "didn't begin: " + no : "began")); break; }
                            if (may) { if (run == null) { since = hours; gone.Clear(); b.News(); begun++; } else changed++; run = without; given = chat; wait = null; ofRunning = false; away.Clear(); }
                            else
                            {
                                refused++;
                                if (differs) Show(asked);   // whoever asked shows it
                                else if (nobody) Show(Card(Some, l));   // what becomes of a card none of whose lords is left is open
                                else if (run != null && wait != null && b.Shown == null) Show(Card(Some, l));   // whether a second task's card goes on waiting is open
                            }
                        }
                        else if (what <= 7)
                        {
                            bool typed = r.Next(3) > 0;
                            JObject fields = r.Next(3) == 0 ? new JObject { ["stay"] = r.Next(0, 9) } : r.Next(2) == 0 ? new JObject { ["report_days"] = r.Next(1, 20) } : new JObject { ["lords"] = new JArray(lords.OrderBy(x => r.Next()).Take(r.Next(1, 6)).ToArray()) };
                            string want = run == null ? null : Turn(run, fields);
                            string no = b.Change(fields, chat, typed, l.World);
                            did.Add("change " + chat + (typed ? " " : " not typed ") + Line(fields));
                            if (run == null)
                            {
                                if (no == null || b.Running != null) { Wrong("a change held with no task running"); break; }
                                Show(Card(Some, l));   // what becomes of a card that waits is open
                                continue;
                            }
                            bool nothing = want == run;
                            if (!nothing && (no == null) != typed) { Wrong("the change " + (no == null ? "held" : "didn't hold: " + no)); break; }
                            if (typed)
                            {
                                changed++;
                                run = want;
                                if (!nothing || b.Running?.Given == chat) given = chat;
                                if (wait != null) Show(Card(Some, l));   // an older card that waits: whether it still does is open
                            }
                            else if (nothing) Show(Card(Some, l));
                            else { if (wait == null || want != Turn(wait, new JObject { ["lords"] = new JArray(On(wait).Where(x => !away.Contains(x)).ToArray()) })) waits = chat; wait = want; ofRunning = true; away.Clear(); }
                        }
                        else if (what <= 9)
                        {
                            string id = lords[r.Next(lords.Length)];
                            List<string> on = On(run);
                            // left open: the last lord of a task, one who left before and isn't told yet, and one who dies while he stands on a card that only waits
                            if ((on.Contains(id) && on.Count == 1) || gone.Contains(id) || (what == 9 && On(wait).Contains(id))) continue;
                            if (On(wait).Contains(id)) { away.Add(id); told.Add(id); }
                            if (what == 8) b.Leaves(id, id + " got an order of mine"); else b.Struck(id, id + " has died");
                            did.Add(id + (what == 8 ? " left" : " struck off"));
                            if (on.Remove(id)) { run = Turn(run, new JObject { ["lords"] = new JArray(on) }); gone.Add(id); left++; }
                        }
                        else if (what == 10)
                        {
                            List<string> news = Lines(b.News());
                            did.Add("news asked");
                            if (lords.Any(x => Names(news, x) != gone.Contains(x) && !(Names(news, x) && told.Contains(x))) || (gone.Count == 0 && told.Count == 0 && news.Count > 0)) { Wrong("the news was " + Say(news) + " when " + Say(gone) + " had left"); break; }
                            gone.Clear();
                        }
                        else if (r.Next(3) == 0)
                        {
                            b.End("done");
                            b.News();
                            gone.Clear();
                            run = null;
                            did.Add("ended");
                            if (ofRunning || (wait != null && b.Shown == null)) Show(Card(Some, l));
                        }
                        else
                        {
                            b = Reloaded(b, r.Next(2) == 0 ? null : Running(l));
                            numbers.Clear();
                            loads++;
                            did.Add("saved and loaded");
                            if (b.Shown == null && wait != null) Show(Card(Some, l));   // whether a card goes on waiting over a load is open
                        }
                        string has = b.Running == null ? null : Facts(b.Running), shown = b.Shown == null ? null : Facts(b.Shown);
                        if (has != run) { Wrong("what runs is " + (has ?? "nothing") + " in the place of " + (run ?? "nothing")); break; }
                        if (shown != wait && !(shown != null && wait != null && shown == Turn(wait, new JObject { ["lords"] = new JArray(On(wait).Where(x => !away.Contains(x)).ToArray()) }))) { Wrong("what waits is " + (shown ?? "nothing") + " in the place of " + (wait ?? "nothing")); break; }
                        if (run != null && (b.Running.Given != given || !Near(b.Running.Since, since))) { Wrong("message and hour are " + b.Running.Given + ", " + N(b.Running.Since) + " in the place of " + given + ", " + N(since)); break; }
                    }
                }
                Check(wrong.Count > 0 || (begun > 500 && refused > 1000 && changed > 300 && loads > 300 && left > 200), "contract 1, by chance: enough happened in 700 books (" + begun + " tasks begun, " + refused + " not, " + changed + " changes, " + left + " lords left, " + loads + " loads)");
                None(wrong, "lieutenant.task-begins, .task-changed, .task-mine-wins, by chance: a task begins, changes, loses its lords and ends as I would have it, over loads too");

                void Some(JObject o)
                {
                    o["name"] = "front " + r.Next(3);
                    o["stay"] = r.Next(0, 9);
                    o["lords"] = new JArray(lords.OrderBy(x => r.Next()).Take(r.Next(1, 6)).ToArray());
                }
                List<string> On(string facts) => facts == null ? new List<string>() : facts.Split(new[] { "; " }, StringSplitOptions.None).First(x => x.StartsWith("lords ")).Substring(6).Split(',').Where(x => x.Length > 0).ToList();
                string Turn(string facts, JObject fields)
                {
                    string[] parts = facts.Split(new[] { "; " }, StringSplitOptions.None);
                    for (int k = 0; k < parts.Length; k++)
                        if (fields["stay"] != null && parts[k].StartsWith("stay ")) parts[k] = "stay " + (int)fields["stay"];
                        else if (fields["report_days"] != null && parts[k].StartsWith("report ")) parts[k] = "report " + (int)fields["report_days"];
                        else if (fields["lords"] != null && parts[k].StartsWith("lords ")) parts[k] = "lords " + Ids(fields["lords"].Select(x => (string)x));
                    return string.Join("; ", parts);
                }
            }
        }
    }
}
