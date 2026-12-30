using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit safer-count: which enemies could be at a place within a day, when a limit held against them is met, and the enemy hosts of the report. Written from the entries
        /// orders.reach-*, .within-reach, .limit-*, reports.host*, wakes.pulled-back, .asked, .not-begun and the contract safer-orders alone, before anything of it was built; each check
        /// begins with the entry it tests. All worlds are made up here. A few hundred of them come by chance from a fixed seed and are held against a count of my own (CountOf, HostsOf),
        /// worked out from the entries. What the questions of the language that were there before answer is held against marks of what they answered before (OldQuestions).
        /// A text is looked through for its names and numbers only, never for its words, and an hour or a day in it may be rounded either way.
        /// </summary>
        private static void SaferCountTests(string root) => new SaferCounts(root).Run();

        /// <summary>"SmokeTest --safer-count [words]": these checks alone; with words, only the parts whose name holds one of them (each part's name and time is printed after it).</summary>
        private static int SaferCountAlone(string[] args)
        {
            string root = Path.Combine(Path.GetTempPath(), "BannerlordAgents-smoketest-safer-count");
            try { Directory.Delete(root, true); } catch { /* first run */ }
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            return SaferCountAloneRun(root, args.Skip(1).ToArray());   // a separate method, so nothing of the module is touched before the folder is set
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int SaferCountAloneRun(string root, string[] only)
        {
            Check(Paths.Root == root, "the test writes to its own folder, never the game's (" + Paths.Root + ")");
            Diag.StartLaunch();
            Settings.Notify = false;
            Settings.Agent = "shadow";
            Settings.AgentDir = Path.Combine(root, "agent");
            Live.CampaignRunning = true;
            new SaferCounts(root) { Only = only }.Run();
            Console.WriteLine(_failures == 0 ? "\nALL OF THESE CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }

        /// <summary>The unit's names in the contract, looked up as they stand there, so that this file also builds where they don't exist yet: a check that needs one then fails and names it.</summary>
        internal static class SaferNames
        {
            private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy;

            public static Type Of(string name) => typeof(World).Assembly.GetType("BannerlordAgents." + name) ?? typeof(World).Assembly.GetType("BannerlordAgents.Tools." + name) ?? throw new MissingMemberException("there is no " + name);

            /// <summary>A property or field of an object, or of a type; missing: said by an exception.</summary>
            public static object Get(object on, string name)
            {
                if (on is string s) on = Of(s);
                Type t = on as Type ?? on.GetType();
                PropertyInfo p = t.GetProperty(name, All);
                if (p != null) return p.GetValue(on is Type ? null : on, null);
                FieldInfo f = t.GetField(name, All);
                if (f != null) return f.GetValue(on is Type ? null : on);
                throw new MissingMemberException("there is no " + t.Name + "." + name);
            }

            /// <summary>The book of where each enemy out of sight was last seen, where there is one yet.</summary>
            public static void Sights(string what, params object[] with) { if (typeof(World).Assembly.GetType("BannerlordAgents.SightBook") != null) Call("SightBook", what, with); }

            public static bool Has(object on, string name) => (on as Type ?? on.GetType()) is Type t && (t.GetProperty(name, All) != null || t.GetField(name, All) != null);
            public static double Num(object on, string name) { object v = Get(on, name); return v == null ? double.NaN : Convert.ToDouble(v, CultureInfo.InvariantCulture); }
            public static string Str(object on, string name) => Get(on, name) as string;
            public static List<string> Strings(object on, string name) => ((IEnumerable)Get(on, name)).Cast<string>().ToList();

            public static void Set(object on, string name, object value)
            {
                PropertyInfo p = on.GetType().GetProperty(name, All);
                if (p != null) { p.SetValue(on, value, null); return; }
                (on.GetType().GetField(name, All) ?? throw new MissingMemberException("there is no " + on.GetType().Name + "." + name)).SetValue(on, value);
            }

            /// <summary>Calls a method by its name; values it may leave out are left out.</summary>
            public static object Call(object on, string name, params object[] args)
            {
                if (on is string s) on = Of(s);
                Type t = on as Type ?? on.GetType();
                bool Fits(ParameterInfo[] p)
                {
                    if (p.Length < args.Length || p.Skip(args.Length).Any(x => !x.IsOptional)) return false;
                    for (int i = 0; i < args.Length; i++)
                        if (args[i] == null ? p[i].ParameterType.IsValueType && Nullable.GetUnderlyingType(p[i].ParameterType) == null : !p[i].ParameterType.IsInstanceOfType(args[i])) return false;
                    return true;
                }
                MethodInfo m = t.GetMethods(All).Where(x => x.Name == name && Fits(x.GetParameters())).OrderBy(x => x.GetParameters().Length).FirstOrDefault()
                               ?? throw new MissingMethodException("there is no " + t.Name + "." + name + "(" + string.Join(", ", args.Select(a => a?.GetType().Name ?? "null")) + ")");
                object[] all = m.GetParameters().Select((p, i) => i < args.Length ? args[i] : p.DefaultValue).ToArray();
                try { return m.Invoke(m.IsStatic || on is Type ? null : on, all); }
                catch (TargetInvocationException e) { throw new InvalidOperationException(t.Name + "." + name + " failed: " + e.InnerException, e.InnerException); }
            }
        }

        // ---------- what the unit answers, as the contract names it ----------

        /// <summary>One comer of a World.Reach.</summary>
        private sealed class SaferComer { public string Id, Name, Doing; public double Strength, Eta, SeenAgo; }

        /// <summary>World.WithinADay's answer.</summary>
        private sealed class SaferReach
        {
            public int Lords, Men, DefenderMen;
            public double Strength, Ours, Share, Defenders;
            public List<SaferComer> Who;

            public static SaferReach From(object r)
            {
                if (r == null) return null;
                return new SaferReach
                {
                    Lords = (int)SaferNames.Num(r, "Lords"), Men = (int)SaferNames.Num(r, "Men"), Strength = SaferNames.Num(r, "Strength"), Ours = SaferNames.Num(r, "Ours"), Share = SaferNames.Num(r, "Share"),
                    Defenders = SaferNames.Num(r, "Defenders"), DefenderMen = (int)SaferNames.Num(r, "DefenderMen"),
                    Who = ((IEnumerable)SaferNames.Get(r, "Who")).Cast<object>().Select(c => new SaferComer
                    {
                        Id = SaferNames.Str(c, "Id"), Name = SaferNames.Str(c, "Name"), Doing = SaferNames.Str(c, "Doing"), Strength = SaferNames.Num(c, "Strength"), Eta = SaferNames.Num(c, "Eta"),
                        SeenAgo = SaferNames.Num(c, "SeenAgo")
                    }).ToList()
                };
            }

            public static SaferReach Of(World w, object place, double? hours = null) => From(hours == null ? SaferNames.Call(w, "WithinADay", place) : SaferNames.Call(w, "WithinADay", place, hours.Value));

            public override string ToString() => Lords + " lords, " + Men + " men, strength " + N(Strength) + ": " + (Who.Count == 0 ? "nobody" : string.Join(", ", Who.Select(c => c.Name + " " + N(c.Strength) + " in " + N(c.Eta) + " h"
                                                 + (c.SeenAgo > 0 ? " seen " + N(c.SeenAgo) + " h ago" : "")))) + "; ours " + N(Ours) + ", share " + N(Share) + (Defenders > 0 ? "; defenders " + N(Defenders) + ", " + DefenderMen + " men" : "");
            private static string N(double d) => d.ToString("0.##", CultureInfo.InvariantCulture);
        }

        /// <summary>Runner.PullBackOf's answer.</summary>
        private sealed class SaferPull
        {
            public double Limit, Share;
            public int Hours;
            public SaferReach Reach;
            public string Place;

            public static SaferPull Of(string party)
            {
                object p = SaferNames.Call(typeof(Runner), "PullBackOf", party);
                return p == null ? null : new SaferPull
                {
                    Limit = SaferNames.Num(p, "Limit"), Share = SaferNames.Num(p, "Share"), Hours = (int)SaferNames.Num(p, "Hours"), Reach = SaferReach.From(SaferNames.Get(p, "Reach")), Place = SaferNames.Str(p, "Place")
                };
            }

            public override string ToString() => Hours + " looks, a share of " + Share.ToString("0.###", CultureInfo.InvariantCulture) + " against " + Limit.ToString("0.###", CultureInfo.InvariantCulture);
        }

        /// <summary>One host of World.Hosts.</summary>
        private sealed class SaferHost
        {
            public int Id, Men;
            public string Place, Doing, OurPlace, OurCamp;
            public double X, Y, Strength, Before, HoursBefore, OurPlaceHours, OurCampHours;
            public List<string> Lords, Realms;

            public static SaferHost From(object h) => h == null ? null : new SaferHost
            {
                Id = (int)SaferNames.Num(h, "Id"), Men = (int)SaferNames.Num(h, "Men"), Place = SaferNames.Str(h, "Place"), Doing = SaferNames.Str(h, "Doing"), OurPlace = SaferNames.Str(h, "OurPlace"), OurCamp = SaferNames.Str(h, "OurCamp"),
                X = SaferNames.Num(h, "X"), Y = SaferNames.Num(h, "Y"), Strength = SaferNames.Num(h, "Strength"), Before = SaferNames.Num(h, "StrengthBefore"), HoursBefore = SaferNames.Num(h, "HoursBefore"),
                OurPlaceHours = SaferNames.Num(h, "OurPlaceHours"), OurCampHours = SaferNames.Num(h, "OurCampHours"), Lords = SaferNames.Strings(h, "Lords"), Realms = SaferNames.Strings(h, "Realms")
            };

            public static List<SaferHost> Of(World w) => ((IEnumerable)SaferNames.Call(w, "Hosts")).Cast<object>().Select(From).ToList();
            public string Set => string.Join(" ", Lords.OrderBy(x => x, StringComparer.Ordinal));
            public override string ToString() => "#" + Id + ": " + Lords.Count + " lords, strength " + Strength.ToString("0.#", CultureInfo.InvariantCulture) + (double.IsNaN(HoursBefore) ? ", nothing known before" : ", "
                                                 + Before.ToString("0.#", CultureInfo.InvariantCulture) + " " + HoursBefore.ToString("0.#", CultureInfo.InvariantCulture) + " h before");
        }

        // ---------- a made-up land ----------

        /// <summary>
        /// The land these checks play in, as one realm knows it: who stands where, who sees whom, and what the realm still knows of those it saw. Mine are the orcs: Gundabad and Goblin Town in the west,
        /// Orcholm north of them. At war with them: the Kingdom, with Dale 200 east of Gundabad and Fornost far north of Dale; and the Elves, at war with the Kingdom too, with Caras Galadhon far east.
        /// Dol Guldur is my ally, the Dwarves are at peace with me. A lord of speed 4 covers 3.3 units an hour, a little less at night.
        /// </summary>
        private sealed class SaferLand
        {
            public const float DaleX = 1200, DaleY = 1000, HomeX = 1000, HomeY = 1000;
            public double Hour;
            public string Realm = "orcs";
            public readonly List<PartyRow> Parties = new List<PartyRow>();
            /// <summary>Those nobody of the realm sees.</summary>
            public readonly HashSet<string> Hidden = new HashSet<string>();
            /// <summary>Those the realm saw, as it last saw them.</summary>
            public readonly Dictionary<string, ViewParty> Seen = new Dictionary<string, ViewParty>();
            /// <summary>The besieged places, each with the party that leads the camp.</summary>
            public readonly Dictionary<string, string> Camps = new Dictionary<string, string>();
            /// <summary>What stands inside a place beside its lords: the garrison's and the militia's strength and men.</summary>
            public readonly Dictionary<string, (double Garrison, int GarrisonMen, double Militia, int MilitiaMen)> Inside = new Dictionary<string, (double, int, double, int)>();
            public readonly List<BattleRow> Battles = new List<BattleRow>();
            private readonly List<SettlementRow> _more = new List<SettlementRow>();
            public Action<Snapshot> Also;

            public SaferLand(double hour) { Hour = hour; }

            private static readonly MethodInfo Cloned = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
            public static PartyRow Copy(PartyRow p) => (PartyRow)Cloned.Invoke(p, null);

            public static readonly string[] Names = { "Halbarad", "Faramir", "Imrahil", "Elladan", "Elrohir", "Erkenbrand", "Theoden", "Hirluin", "Forlong", "Angbor", "Duinhir", "Golasgil", "Dervorin", "Hurin", "Denethor", "Beregond",
                                                      "Gamling", "Hama", "Grimbold", "Elfhelm", "Eomer", "Damrod", "Mablung", "Anborn", "Ingold", "Iorlas", "Targon", "Bergil", "Duilin", "Derufin", "Ragnor", "Ecthelion" };

            public PartyRow Put(string id, string name, string faction, double strength, double x = DaleX, double y = DaleY)
            {
                var p = new PartyRow
                {
                    Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = faction, Kind = "lord", Men = (int)Math.Round(strength * 0.7), SizeLimit = 5000, Strength = (float)strength, Speed = 4, FoodDays = 30, Gold = 5000,
                    X = (float)x, Y = (float)y, Doing = "Hold", Spottable = true, Morale = 80
                };
                Parties.Add(p);
                return p;
            }

            public PartyRow Ours(string id, string name, double strength, double x = DaleX - 1, double y = DaleY) => Put(id, name, "orcs", strength, x, y);
            public PartyRow Enemy(string id, string name, double strength, double x = DaleX, double y = DaleY, string faction = "player_k") => Put(id, name, faction, strength, x, y);

            /// <summary>So many further lords march in his army; its strength is all of theirs, as the game reckons it for the leader.</summary>
            public List<PartyRow> Army(PartyRow leader, params double[] members)
            {
                var made = new List<PartyRow>();
                for (int i = 0; i < members.Length; i++)
                {
                    PartyRow m = Put(leader.Id.Substring(2) + "_m" + i, leader.Name + "'s man " + (i + 1), leader.Faction, members[i], leader.X, leader.Y);
                    m.Attached = true;
                    m.ArmyLeader = leader.Id;
                    m.InSettlement = leader.InSettlement;
                    m.Speed = leader.Speed;
                    made.Add(m);
                }
                leader.ArmyLeader = leader.Id;
                leader.ArmyParties = members.Length + 1;
                leader.ArmyMen = leader.Men + made.Sum(m => m.Men);
                leader.ArmyStrength = leader.Strength + made.Sum(m => m.Strength);
                return made;
            }

            public SettlementRow Fort(string id, string name, string faction, double x, double y, string kind = "castle")
            {
                var h = new SettlementRow { Id = id, Name = name, Kind = kind, Faction = faction, X = (float)x, Y = (float)y, Garrison = 200, Militia = 50, WallLevel = 1, VillageState = kind == "village" ? "Normal" : null };
                _more.Add(h);
                return h;
            }

            /// <summary>That lord's camp stands before the place from now on, the others in it.</summary>
            public void Camp(string place, PartyRow leader, params PartyRow[] others)
            {
                Camps[place] = leader.Id;
                foreach (PartyRow p in others.Concat(new[] { leader })) { p.Besieging = p.TargetSettlement = place; p.Doing = "BesiegeSettlement"; }
            }

            public void NoCamp(string place)
            {
                Camps.Remove(place);
                foreach (PartyRow p in Parties.Where(p => p.Besieging == place)) { p.Besieging = p.TargetSettlement = null; p.Doing = "Hold"; }
            }

            /// <summary>He marches to that place.</summary>
            public PartyRow Heads(PartyRow p, string place, string how = "GoToSettlement")
            {
                SettlementRow h = Shot().SettlementById[place];
                p.Doing = how;
                p.TargetSettlement = place;
                p.Tx = h.Gx != 0 ? h.Gx : h.X;
                p.Ty = h.Gy != 0 ? h.Gy : h.Y;
                p.Straight = true;
                return p;
            }

            /// <summary>A battle in the open between the two, where the first stands.</summary>
            public void Fight(PartyRow a, PartyRow b) => Fight("field", new[] { a }, new[] { b });

            /// <summary>A battle where the first attacker stands. One a relief fights with a siege camp is of the kind siege_outside, and the picture names no place for it.</summary>
            public void Fight(string kind, PartyRow[] attack, PartyRow[] defend)
            {
                BattleSideRow Side(PartyRow[] side)
                {
                    var s = new BattleSideRow { Leader = side[0].Id, Faction = side[0].Faction, Healthy = side.Sum(p => p.Men), StartHealthy = side.Sum(p => p.Men), Morale = 60 };
                    foreach (PartyRow p in side) { p.InBattle = true; s.Parties.Add(p.Id); }
                    return s;
                }
                Battles.Add(new BattleRow
                {
                    Key = attack[0].Id + "@" + (Hour - 1).ToString("0.00", CultureInfo.InvariantCulture), Kind = kind, X = attack[0].X, Y = attack[0].Y, StartHours = Hour - 1, Attackers = Side(attack), Defenders = Side(defend)
                });
            }

            public void Peace() { foreach (PartyRow p in Parties) p.InBattle = false; Battles.Clear(); }

            public Snapshot Shot(string realm = null)
            {
                realm = realm ?? Realm;
                var s = new Snapshot { Campaign = "smoketest-safer-count", Hours = Hour, Date = BannerlordAgents.Text.When(Hour), PlayerFaction = "player_k", PlayerParty = "main_party", Watched = realm };
                void Kingdom(string id, string name, string ruler, string[] war, params string[] allies)
                {
                    var f = new FactionRow { Id = id, Name = name, Ruler = ruler };
                    f.AtWar.AddRange(war);
                    f.Allies.AddRange(allies);
                    s.Factions[id] = f;
                    s.FactionNames[id] = name;
                }
                Kingdom("orcs", "Misty Mountain Orcs", "Azog", new[] { "player_k", "elves" }, "dg");
                Kingdom("dg", "Dol Guldur", "Khamul", new[] { "player_k", "elves" }, "orcs");
                Kingdom("player_k", "Kingdom of Arnor and Gondor", "Aragorn", new[] { "orcs", "dg", "elves", "dwarves" });
                Kingdom("elves", "Elves of Lorien", "Celeborn", new[] { "orcs", "dg", "player_k" });
                Kingdom("dwarves", "Dwarves of the Iron Hills", "Dain", new[] { "player_k" });
                foreach (string f in s.Factions[realm].AtWar) s.HostileToWatched.Add(f);
                foreach (string f in s.Factions["player_k"].AtWar) s.HostileToPlayer.Add(f);
                void Hold(string id, string name, string kind, string faction, float x, float y) => Add(s, new SettlementRow
                {
                    Id = id, Name = name, Kind = kind, Faction = faction, X = x, Y = y, Garrison = kind == "village" ? 0 : 300, GarrisonStrength = kind != "village" && (faction == "orcs" || faction == "dg") ? 400 : 0, Militia = 50, WallLevel = 1,
                    VillageState = kind == "village" ? "Normal" : null
                });
                Hold("castle_home", "Gundabad", "castle", "orcs", HomeX, HomeY);
                Hold("town_home", "Goblin Town", "town", "orcs", 940, 1000);
                Hold("village_home", "Orcholm", "village", "orcs", 960, 1080);
                Hold("castle_dale", "Dale", "castle", "player_k", DaleX, DaleY);
                Hold("castle_north", "Fornost", "castle", "player_k", 1200, 1500);
                Hold("village_north", "Bree", "village", "player_k", 1230, 1480);
                Hold("castle_elf", "Caras Galadhon", "castle", "elves", 1700, 1000);
                Hold("castle_dwarf", "Erebor", "castle", "dwarves", 1200, 400);
                Hold("castle_dg", "Amon Lanc", "castle", "dg", 500, 1000);
                foreach (SettlementRow h in _more) { s.Settlements.RemoveAll(x => x.Id == h.Id); Add(s, h); h.BesiegedBy = h.Besieger = null; }
                foreach (PartyRow p in Parties) Add(s, Copy(p));
                foreach (KeyValuePair<string, (double Garrison, int GarrisonMen, double Militia, int MilitiaMen)> i in Inside)
                {
                    SettlementRow h = s.SettlementById[i.Key];
                    h.GarrisonStrength = (float)i.Value.Garrison;
                    h.Garrison = i.Value.GarrisonMen;
                    h.MilitiaStrength = (float)i.Value.Militia;
                    h.Militia = i.Value.MilitiaMen;
                }
                foreach (KeyValuePair<string, string> c in Camps)
                {
                    SettlementRow h = s.SettlementById[c.Key];
                    PartyRow leader = Parties.FirstOrDefault(p => p.Id == c.Value);
                    h.BesiegedBy = leader?.Faction ?? "player_k";
                    h.Besieger = leader?.Id;
                    Inside.TryGetValue(c.Key, out (double Garrison, int GarrisonMen, double Militia, int MilitiaMen) i);
                    List<PartyRow> lords = s.Parties.Where(p => p.InSettlement == c.Key && p.Kind == "lord").ToList(), camp = s.Parties.Where(p => p.Besieging == c.Key).ToList();
                    s.Sieges.Add(new SiegeRow
                    {
                        Settlement = c.Key, Besieger = h.Besieger, BesiegerFaction = h.BesiegedBy, StartHours = Hour - 10, Prep = 0, PrepRate = 0.002f, WallLevel = 1, Advantage = 1, AttackerMorale = 80, WallSections = new List<float> { 1, 1 },
                        WallSectionHp = 1000, GarrisonPower = (float)i.Garrison, Defenders = (float)(i.Garrison + i.Militia + lords.Sum(p => p.Strength)), DefenderMen = i.GarrisonMen + i.MilitiaMen + lords.Sum(p => p.Men),
                        Attackers = camp.Sum(p => p.Strength), AttackerMen = camp.Sum(p => p.Men),
                        CampBattle = Battles.Any(b => b.Kind == "siege_outside" && Math.Abs(b.X - h.X) + Math.Abs(b.Y - h.Y) <= 8) ? "outside" : null
                    });
                }
                s.Battles.AddRange(Battles);
                s.WatchedSees = new Dictionary<string, Sighting>();
                foreach (PartyRow p in s.Parties)
                    if (p.Faction != realm && !Hidden.Contains(p.Id)) s.WatchedSees[p.Id] = new Sighting { Party = p.Id, By = "Bolg", Distance = 10f };
                s.InspectedByWatched = new HashSet<string>(s.Settlements.Where(h => h.Faction == realm || Camps.ContainsKey(h.Id)).Select(h => h.Id));
                Also?.Invoke(s);
                return s;
            }

            /// <summary>The land as the realm knows it this hour.</summary>
            public World Look() { Snapshot s = Shot(); return new World(s, Realm, s.WatchedSees, new Dictionary<string, ViewParty>(Seen)); }

            /// <summary>The realm keeps in mind whom it sees, as it does every hour, and so many hours go by.</summary>
            public void Pass(double hours = 1)
            {
                Snapshot s = Shot();
                foreach (KeyValuePair<string, Sighting> kv in s.WatchedSees)
                    if (s.PartyById[kv.Key] is PartyRow p && !p.Attached) Seen[p.Id] = Views.Party(s, p, kv.Value, s.HostileToWatched.Contains(p.Faction) ? "enemy" : "neutral", null, Realm);
                // the book of those out of sight, as the game writes it every hour
                SaferNames.Sights("Note", new World(s, Realm, s.WatchedSees, new Dictionary<string, ViewParty>(Seen)));
                Hour += hours;
                foreach (string id in Seen.Where(x => Hour - x.Value.SeenHours > 72).Select(x => x.Key).ToList()) Seen.Remove(id);
            }

            /// <summary>How many hours he needs from where he stands to that point, by the clock every order goes by, if he set out now.</summary>
            public double HoursTo(PartyRow p, double x, double y)
            {
                PartyRow bare = Copy(p);
                bare.InSettlement = bare.Besieging = bare.Raiding = null;
                bare.InBattle = bare.Attached = false;
                bare.Tx = bare.Ty = 0;   // straight there, whatever way he is on
                var s = new Snapshot { Hours = Hour, Watched = Realm };
                Add(s, bare);
                return new World(s, Realm, new Dictionary<string, Sighting> { [bare.Id] = new Sighting { Party = bare.Id } }, null).HoursTo(bare, (float)x, (float)y);
            }

            /// <summary>Puts him so far from a point that he needs that many hours to it, in that direction (0: east, 90: north).</summary>
            public PartyRow Off(PartyRow p, double hours, double angle = 0, double x = DaleX, double y = DaleY)
            {
                double near = 0, far = 8 * hours * Math.Max(1, p.Speed / 4) + 1, a = angle * Math.PI / 180;
                for (int i = 0; i < 24; i++)
                {
                    double d = (near + far) / 2;
                    p.X = (float)(x + d * Math.Cos(a));
                    p.Y = (float)(y + d * Math.Sin(a));
                    if (HoursTo(p, x, y) < hours) near = d; else far = d;
                }
                foreach (PartyRow m in Parties.Where(m => m.Attached && m.ArmyLeader == p.Id)) { m.X = p.X; m.Y = p.Y; }
                return p;
            }
        }

        private sealed class SaferCounts
        {
            private const string Dale = "castle_dale", Home = "castle_home";
            private readonly string _root;
            private double _hour = 480000;   // the first hour of a day
            private int _id = 61000;
            private readonly List<KeyValuePair<int, Move>> _moves = new List<KeyValuePair<int, Move>>();
            /// <summary>The orders lords were handed on to when theirs were over: their next one, or a guard.</summary>
            private readonly List<KeyValuePair<int, JObject>> _thens = new List<KeyValuePair<int, JObject>>();
            /// <summary>Only the parts whose name holds one of these words; none: all.</summary>
            public string[] Only = new string[0];

            public SaferCounts(string root) { _root = Path.Combine(root, "safer-count"); }

            public void Run()
            {
                var move = Runner.MoveSink;
                var release = Runner.ReleaseSink;
                var then = Runner.ThenSink;
                var storm = Runner.StormSink;
                var drill = Runner.DrillSink;
                double danger = Library.DangerHours.Default;
                bool notify = Settings.Notify;
                Library.DangerHours.Default = 3;   // as the orders run in the game
                Settings.Notify = false;
                Runner.MoveSink = (id, m) => _moves.Add(new KeyValuePair<int, Move>(id, m));
                Runner.ReleaseSink = (id, why) => { };
                Runner.ThenSink = (id, next) => _thens.Add(new KeyValuePair<int, JObject>(id, next));
                Runner.StormSink = (party, r) => { };
                Runner.DrillSink = (party, r) => { };
                try
                {
                    Load();
                    Part("names and numbers", NamesAndNumbers);
                    Part("who counts", WhoCounts);
                    Part("the hour it is over", TheHourItIsOver);
                    Part("a battle at a camp", BattleAtACamp);
                    Part("armies", Armies);
                    Part("how far", HowFar);
                    Part("how far, by the hour", HowFarByTheHour);
                    Part("seen earlier", SeenEarlier);
                    Part("never seen", NeverSeen);
                    Part("last seen in an army", LastSeenInAnArmy);
                    Part("sightings, a save", SightingsSaved);
                    Part("defenders", Defenders);
                    Part("our side", OurSide);
                    Part("nobody of ours", NobodyOfOurs);
                    Part("reach by chance", ReachByChance);
                    Part("limit", LimitMet);
                    Part("limit, a gap", LimitGap);
                    Part("limit, jumping hours", LimitJumps);
                    Part("limit, both counts", LimitBothCounts);
                    Part("limit, a load", LimitLoaded);
                    Part("limit, which orders", LimitWhichOrders);
                    Part("limit, near_hours", LimitNearHours);
                    Part("hosts", HostsWho);
                    Part("hosts, how many and how strong", HostsLimits);
                    Part("hosts by chance", HostsByChance);
                    Part("hosts, how far", HostsHowFar);
                    Part("hosts, near a place", HostsNearPlace);
                    Part("hosts, the same", HostsTheSame);
                    Part("hosts, growth", HostsGrowth);
                    Part("hosts, new", HostsNew);
                    Part("hosts, the book", HostsBook);
                    Part("hosts, the save's file", HostsSaveFile);
                    Part("hosts, lines", HostsLines);
                    Part("hosts, which are named", HostsNamed);
                    Part("hosts, whose", HostsWhose);
                    Part("hosts, the report", HostsReport);
                    Part("wakes", Wakes);
                    Part("language", Language);
                    Part("old news", OldNews);
                    Part("old questions", OldQuestions);
                    Part("old orders", OldOrders);
                }
                finally
                {
                    Runner.Reset();
                    try { SaferNames.Call("HostBook", "Reset"); } catch (MissingMemberException) { /* not there yet */ }
                    Brain.Reset("safer-count-none", double.NaN, new List<AgentConfig> { Config("orcs") }, null);
                    Runner.MoveSink = move;
                    Runner.ReleaseSink = release;
                    Runner.ThenSink = then;
                    Runner.StormSink = storm;
                    Runner.DrillSink = drill;
                    Library.DangerHours.Default = danger;
                    Settings.Notify = notify;
                }
            }

            private void Part(string name, Action a)
            {
                if (Only.Length > 0 && !Only.Any(name.Contains)) return;
                var clock = Stopwatch.StartNew();
                try { a(); }
                catch (Exception e) { Check(false, "contract, " + name + ": ended early: " + (e is MissingMemberException ? e.Message : e.ToString())); }
                Console.WriteLine("  (" + name + ": " + clock.ElapsedMilliseconds + " ms)");
            }

            private AgentConfig Config(string realm, string wake = null)
            {
                AgentConfig c = AgentConfig.FromSettings(realm, Path.Combine(_root, realm, "warroom"), "live", "all");
                if (wake != null) c.Wake = wake;
                return c;
            }

            /// <summary>A freshly loaded game with an agent for the orcs and one for Dol Guldur.</summary>
            private void Load(string wake = null)
            {
                LoadGame(wake);
                SaferNames.Sights("Reset");
            }

            /// <summary>What the game does at every load before it brings back what the save had, and no more than that.</summary>
            private void LoadGame(string wake = null) => Brain.Reset("smoketest-safer-count", double.NaN, new List<AgentConfig> { Config("orcs", wake), Config("dg", wake) }, null);

            /// <summary>Midnight of a day long after everything that was.</summary>
            private double NextDay() => _hour += 24 * 20;

            private SaferLand Land(double at = 6)
            {
                SaferNames.Sights("Reset");   // another land: nothing of the one before was seen in it
                return new SaferLand(NextDay() + at);
            }

            private static string N(double d) => double.IsNaN(d) ? "none" : d.ToString("#,0.##", CultureInfo.InvariantCulture);
            private static bool Near(double a, double b, double give = 0.51) => Math.Abs(a - b) <= give;

            /// <summary>The numbers of a text, thousands with or without a comma.</summary>
            private static List<double> Numbers(string text) =>
                Regex.Matches(text ?? "", @"(?<![\w.])\d{1,3}(,\d{3})+(\.\d+)?|(?<![\w.])\d+(\.\d+)?").Cast<Match>().Select(m => double.Parse(m.Value.Replace(",", ""), CultureInfo.InvariantCulture)).ToList();
            private static bool Has(string text, double number, double give = 1) => Numbers(text).Any(n => Math.Abs(n - number) <= give);
            /// <summary>Is that lord named, by his name or by an id of his?</summary>
            private static bool Tells(string text, PartyRow p) => Names(text, p.Name) || Names(text, p.Leader) || Names(text, p.Id);
            private static int Where(string text, PartyRow p) => new[] { p.Name, p.Leader, p.Id }.Select(n => (text ?? "").IndexOf(n, StringComparison.OrdinalIgnoreCase)).Where(i => i >= 0).DefaultIfEmpty(int.MaxValue).Min();
            private static bool Names(string text, params string[] names) => names.All(n => (text ?? "").IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0);
            /// <summary>So many hours, in hours or in days, rounded either way; or the hour itself as a date.</summary>
            private static bool Ago(string text, double hours, double now) =>
                Has(text, hours, 1.01) || hours >= 20 && Has(text, hours / 24, 1.01) || Names(text, Regex.Replace(BannerlordAgents.Text.When(now - hours), @", \d+, \d+:00$", ""));

            // ---------- names and numbers ----------

            private void NamesAndNumbers()
            {
                void Value(string entry, string type, string name, double value)
                {
                    double found = SaferNames.Num(type, name);
                    Check(Near(found, value, 1e-9), entry + ": " + type + "." + name + " is " + N(value) + " (" + N(found) + ")");
                }
                Value("orders.reach-seen", "Safer", "SeenHours", 24);
                Value("orders.limit-hours", "Safer", "LimitHours", 3);
                Value("reports.host-near", "Hosts", "Near", 10);
                Value("reports.host-lords", "Hosts", "Lords", 5);
                Value("reports.host-strength", "Hosts", "Strength", 1500);
                Value("reports.host-march", "Hosts", "March", 48);
                Value("reports.hosts-most", "Hosts", "Most", 8);
                Value("reports.host-days", "Hosts", "Days", 2);
                Value("reports.host-sample", "Hosts", "Sample", 6);
                foreach (string fn in new[] { "reach_strength", "reach_men", "reach_count", "reach_side", "reach_text" })
                {
                    bool known = ToolDef.Functions.TryGetValue(fn, out int takes);
                    Check(known && takes == 2, "contract, What an order can ask: " + fn + " takes a place or a party and the hours (" + (known ? takes + " values" : "not known") + ")");
                    Check(ToolDef.FunctionWords.TryGetValue(fn, out string words) && words.Contains(fn), "contract, What an order can ask: ToolDef.cs has a line that says what " + fn + " gives (" + (words ?? "no line") + ")");
                    Check(Docs().Contains(fn), "contract, What an order can ask: docs/TOOLS.md has " + fn);
                }
                foreach (string tool in new[] { "besiege", "relieve", "gather" })
                {
                    SettingDef s = null;
                    Library.Get(tool)?.Settings.TryGetValue("near_hours", out s);
                    Check(s != null && s.Default == 24 && s.Min == 0 && s.Max == 72, "orders.reach-march: " + tool + " has the option near_hours, 24 hours, from 0 to 72 (" + (s == null ? "none" : N(s.Default) + ", " + N(s.Min) + " to " + N(s.Max)) + ")");
                }
            }

            /// <summary>docs/TOOLS.md of the tree this was built from ("" when there is none above it).</summary>
            private static string Docs()
            {
                for (DirectoryInfo d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); d != null; d = d.Parent)
                    if (File.Exists(Path.Combine(d.FullName, "docs", "TOOLS.md"))) return File.ReadAllText(Path.Combine(d.FullName, "docs", "TOOLS.md"));
                return "";
            }

            // ---------- who counts ----------

            /// <summary>Is it exactly these, each a lord by himself?</summary>
            private static bool Just(SaferReach r, params PartyRow[] who) =>
                r.Lords == who.Length && r.Men == who.Sum(p => p.Men) && Near(r.Strength, who.Sum(p => (double)p.Strength), 1) && r.Who.Select(c => c.Id).OrderBy(x => x).SequenceEqual(who.Select(p => p.Id).OrderBy(x => x));

            private static SaferReach Reach(SaferLand l, string place = Dale, double? hours = null) => SaferReach.Of(l.Look(), place, hours);

            /// <summary>Grishnakh's camp before Dale; Halbarad with 300 eight hours west of it, who always counts; and Faramir with 700 ten hours north of it, whose turn it is.</summary>
            private SaferLand Dale_(out PartyRow steady, out PartyRow he, double hours = 10, bool camp = true, double at = 6)
            {
                SaferLand l = Land(at);
                PartyRow me = l.Ours("me", "Grishnakh", 1000);
                if (camp) l.Camp(Dale, me); else l.Parties.Remove(me);
                steady = l.Off(l.Enemy("steady", "Halbarad", 300), 8, 180);
                he = l.Off(l.Enemy("he", "Faramir", 700), hours, 90);
                return l;
            }

            private void WhoCounts()
            {
                void Case(string entry, bool counts, string what, Action<SaferLand, PartyRow> so)
                {
                    SaferLand l = Dale_(out PartyRow steady, out PartyRow he);
                    so(l, he);
                    SaferReach r = Reach(l);
                    Check(counts ? Just(r, steady, he) : Just(r, steady), entry + ": " + what + (counts ? " counts" : " doesn't count") + " (" + r + ")");
                }
                void At(SaferLand l, PartyRow p, string name, string faction, string kind = "castle") { l.Fort("at_him", name, faction, p.X, p.Y, kind); p.InSettlement = "at_him"; }

                Case("orders.within-reach", true, "an enemy lord in sight ten hours away", (l, p) => { });
                Case("orders.reach-who", true, "one of the Elves, at war with us and with Dale's realm too,", (l, p) => p.Faction = "elves");
                Case("orders.reach-who", true, "one inside his own castle", (l, p) => At(l, p, "Rhudaur", "player_k"));
                Case("orders.reach-who", true, "one inside his own town", (l, p) => At(l, p, "Rhudaur", "player_k", "town"));
                Case("orders.reach-who", true, "one of the Elves inside a castle of theirs", (l, p) => { p.Faction = "elves"; At(l, p, "Rhudaur", "elves"); });
                Case("orders.reach-who", true, "one in a village of his", (l, p) => At(l, p, "Staddle", "player_k", "village"));
                Case("orders.within-reach", true, "one who marches somewhere else", (l, p) => l.Heads(p, "castle_north"));
                Case("orders.within-reach", true, "one on patrol", (l, p) => p.Doing = "PatrolAroundPoint");
                Case("orders.within-reach", true, "one on his way to Dale", (l, p) => l.Heads(p, Dale));

                Case("orders.reach-who", true, "one who raids a village, which the game holds for a battle,", (l, p) =>
                {
                    l.Fort("raided", "Staddle", "dwarves", p.X, p.Y, "village").VillageState = "BeingRaided";
                    p.Raiding = p.TargetSettlement = "raided";
                    p.Doing = "RaidSettlement";
                    l.Fight("raid", new[] { p }, new[] { l.Put("foe", "the villagers of Staddle", "dwarves", 40, p.X, p.Y) });
                });
                Case("orders.reach-who", false, "one who besieges another place", (l, p) => { l.Fort("other", "Rhudaur", "dwarves", p.X, p.Y); l.Camp("other", p); });
                Case("orders.reach-who", false, "one of ours besieged by him elsewhere: he", (l, p) => { l.Fort("other", "Rhudaur", "orcs", p.X, p.Y); l.Camp("other", p); });
                Case("orders.reach-who", false, "one shut in by a siege of the Elves", (l, p) =>
                {
                    At(l, p, "Rhudaur", "player_k");
                    l.Camp("at_him", l.Enemy("sieger", "Haldir", 500, p.X, p.Y, "elves"));
                });
                Case("orders.reach-who", false, "one shut in by a siege of my ally's", (l, p) =>
                {
                    At(l, p, "Rhudaur", "player_k");
                    l.Camp("at_him", l.Enemy("sieger", "Khamul", 500, p.X, p.Y, "dg"));
                });
                Case("orders.reach-who", false, "one who fights elsewhere", (l, p) => l.Fight(p, l.Enemy("foe", "Thorin", 500, p.X, p.Y, "dwarves")));
                Case("orders.reach-who", false, "one at peace with us", (l, p) => p.Faction = "dwarves");
                Case("orders.reach-who", false, "a lord of my ally's", (l, p) => p.Faction = "dg");
                foreach (string kind in new[] { "bandit", "garrison", "militia", "caravan", "villager", "other" })
                    Case("orders.reach-who", false, "a party of the kind " + kind, (l, p) => { p.Kind = kind; if (kind == "garrison" || kind == "militia") At(l, p, "Rhudaur", "player_k"); if (kind == "bandit") p.Faction = "looters"; });

                // for a relief: the besiegers of the very place are there already
                SaferLand own = Land();
                PartyRow a = own.Enemy("a", "Elladan", 600, SaferLand.HomeX + 1, SaferLand.HomeY), b = own.Enemy("b", "Elrohir", 393, SaferLand.HomeX - 1, SaferLand.HomeY);
                own.Camp(Home, a, b);
                PartyRow c = own.Off(own.Enemy("c", "Faramir", 700), 10, 45, SaferLand.HomeX, SaferLand.HomeY);
                SaferReach at = Reach(own, Home);
                Check(Just(at, a, b, c), "orders.reach-who: those who besiege the very place aren't at another one: both count, with a third ten hours away (" + at + ")");
                own.Enemy("in", "Hurin", 555, SaferLand.HomeX, SaferLand.HomeY);
                own.Hidden.Add("p_in");
                at = Reach(own, Home);
                Check(Just(at, a, b, c), "orders.within-reach: and one nobody of us sees there doesn't (" + at + ")");
                // everything of each comer
                SaferLand two = Dale_(out PartyRow s1, out PartyRow s2);
                two.Heads(s2, "castle_north");
                SaferReach r2 = Reach(two);
                SaferComer x1 = r2.Who.FirstOrDefault(w => w.Id == s1.Id), x2 = r2.Who.FirstOrDefault(w => w.Id == s2.Id);
                Check(x1 != null && x2 != null && r2.Who[0] == x1 && Names(x1.Name, "Halbarad") && Names(x2.Name, "Faramir") && Near(x1.Strength, 300) && Near(x2.Strength, 700) && x1.SeenAgo == 0 && x2.SeenAgo == 0,
                      "contract Counting: each comer with his name, his strength and that he is seen now, the nearest in hours first (" + r2 + ")");
                Check(x2 != null && (Names(x2.Doing, "Fornost") || Names(x2.Doing, "castle_north")), "contract Counting: and with what he does: he marches to Fornost (" + x2?.Doing + ")");
            }

            private void TheHourItIsOver()
            {
                void Case(string what, Action<SaferLand, PartyRow> begins, Action<SaferLand, PartyRow> ends)
                {
                    foreach (bool near in new[] { true, false })
                    {
                        SaferLand l = Dale_(out PartyRow steady, out PartyRow he);
                        begins(l, he);
                        SaferReach during = Reach(l);
                        l.Pass();
                        SaferReach later = Reach(l);
                        l.Pass();
                        ends(l, he);
                        if (!near) { he.InSettlement = null; l.Off(he, 40, 90); }
                        SaferReach over = Reach(l);
                        Check(Just(during, steady) && Just(later, steady) && (near ? Just(over, steady, he) : Just(over, steady)), "orders.reach-who: " + what + ": from the hour it is over he counts wherever he then stands: "
                              + (near ? "ten hours away he does" : "forty hours away he doesn't") + " (" + during + " / " + later + " / " + over + ")");
                    }
                }
                Case("he besieges another place", (l, p) => { l.Fort("other", "Rhudaur", "dwarves", p.X, p.Y); l.Camp("other", p); }, (l, p) => l.NoCamp("other"));
                Case("he is shut in by a siege", (l, p) =>
                {
                    l.Fort("at_him", "Rhudaur", "player_k", p.X, p.Y);
                    p.InSettlement = "at_him";
                    l.Camp("at_him", l.Put("sieger", "Khamul", "dg", 500, p.X, p.Y));
                }, (l, p) => l.NoCamp("at_him"));
                Case("he fights elsewhere", (l, p) => l.Fight(p, l.Enemy("foe", "Thorin", 500, p.X, p.Y, "dwarves")), (l, p) => l.Peace());
            }

            /// <summary>
            /// What a relief fights with a siege camp outside the walls: the hourly picture names no place for such a battle (kind siege_outside), so only where it stands and who is in it tells whether it is here or
            /// elsewhere.
            /// </summary>
            private void BattleAtACamp()
            {
                PartyRow Me(SaferLand l) => l.Parties.First(p => p.Id == "p_me");
                void Stands(PartyRow p, PartyRow by) { p.X = by.X + 0.5f; p.Y = by.Y; }

                // at Dale, which we besiege: two enemies strike our camp, two of ours are in it
                foreach (bool defending in new[] { false, true })
                {
                    SaferLand l = Dale_(out PartyRow steady, out PartyRow he);
                    PartyRow me = Me(l), other = l.Ours("other", "Radbug", 611, SaferLand.DaleX + 1, SaferLand.DaleY + 1), second = l.Enemy("second", "Imrahil", 444);
                    l.Camp(Dale, me, other);
                    Stands(he, me);
                    Stands(second, me);
                    if (defending) l.Fight("siege_outside", new[] { me, other }, new[] { he, second }); else l.Fight("siege_outside", new[] { he, second }, new[] { me, other });
                    SaferReach r = Reach(l);
                    Check(Just(r, steady, he, second), "orders.reach-who: Faramir and Imrahil fight our camp before Dale" + (defending ? ", which struck first" : "") + ": they fight here, not elsewhere, and count, though the picture names no place for the battle (" + r + ")");
                    Check(Near(r.Ours, 1611, 1) && Near(r.Share, 1444 / 1611.0, 0.01), "orders.reach-ours: and the lords of our camp who are in that battle are our side all the same, 1,611 (" + r + ")");
                    l.Pass();
                    l.Peace();
                    r = Reach(l);
                    Check(Just(r, steady, he, second) && Near(r.Ours, 1611, 1), "orders.reach-who: and in the hour after it is over nothing has changed (" + r + ")");
                }
                // one of our two is in it, the other isn't; an enemy army is
                {
                    SaferLand l = Dale_(out PartyRow steady, out PartyRow he);
                    PartyRow me = Me(l);
                    l.Camp(Dale, me, l.Ours("other", "Radbug", 611, SaferLand.DaleX + 1, SaferLand.DaleY + 1));
                    Stands(he, me);
                    foreach (PartyRow m in l.Army(he, 411, 389)) m.InBattle = true;
                    l.Fight("siege_outside", new[] { he }, new[] { me });
                    SaferReach r = Reach(l);
                    Check(r.Lords == 4 && Near(r.Strength, 1800, 1) && Near(r.Ours, 1611, 1), "orders.reach-who: an army of three fights at our camp: all three count, and both lords of ours, the one in the battle and the one beside it (" + r + ")");
                }

                // before another place: one of theirs which another lord of ours besieges, ten hours from Dale; and one of ours which the enemy himself besieges
                void Elsewhere(string what, Action<SaferLand, PartyRow> so)
                {
                    SaferLand l = Dale_(out PartyRow steady, out PartyRow he);
                    so(l, he);
                    SaferReach during = Reach(l), there = Reach(l, "other");
                    Check(Just(during, steady), "orders.reach-who: " + what + ": he fights elsewhere and doesn't count at Dale (" + during + ")");
                    Check(there.Who.Any(c => c.Id == he.Id), "orders.reach-who: " + what + ": there he does (" + there + ")");
                    l.Pass();
                    l.Peace();
                    l.NoCamp("other");
                    SaferReach after = Reach(l);
                    Check(Just(after, steady, he), "orders.reach-who: " + what + ": from the hour it is over he counts at Dale too (" + after + ")");
                }
                Elsewhere("Faramir strikes another camp of ours, before Rhudaur, ten hours away", (l, p) =>
                {
                    l.Fort("other", "Rhudaur", "player_k", p.X, p.Y);
                    PartyRow snaga = l.Ours("snaga", "Snaga", 500, p.X, p.Y);
                    l.Camp("other", snaga);
                    l.Fight("siege_outside", new[] { p }, new[] { snaga });
                });
                Elsewhere("Faramir besieges Mount Gram, ours, ten hours away, and a relief of ours strikes his camp", (l, p) =>
                {
                    l.Fort("other", "Mount Gram", "orcs", p.X, p.Y);
                    l.Camp("other", p);
                    l.Fight("siege_outside", new[] { l.Ours("snaga", "Snaga", 500, p.X, p.Y) }, new[] { p });
                });

                // the place is ours, besieged, and our relief strikes the camp: the besiegers and their helper fight here, and so does the relief
                {
                    SaferLand l = Land();
                    PartyRow sieger = l.Enemy("sieger", "Elladan", 900, SaferLand.HomeX + 1, SaferLand.HomeY), helper = l.Enemy("helper", "Elrohir", 300, SaferLand.HomeX + 1, SaferLand.HomeY), relief = l.Ours("relief", "Grishnakh", 800, SaferLand.HomeX + 1.5, SaferLand.HomeY);
                    l.Camp(Home, sieger);
                    l.Fight("siege_outside", new[] { relief }, new[] { sieger, helper });
                    SaferReach r = Reach(l, Home);
                    Check(Just(r, sieger, helper) && Near(r.Ours, 800, 1), "orders.reach-who: our relief fights the camp before Gundabad: the besiegers and their helper count, and the relief is our side (" + r + ")");
                }

                // how near is here: six map units
                foreach (bool here in new[] { true, false })
                {
                    SaferLand l = Dale_(out PartyRow steady, out PartyRow he);
                    he.X = SaferLand.DaleX;
                    he.Y = SaferLand.DaleY + (here ? 5 : 8);
                    l.Fight("field", new[] { he }, new[] { l.Ours("snaga", "Snaga", 500, he.X, he.Y) });
                    SaferReach r = Reach(l);
                    Check(here ? Just(r, steady, he) : Just(r, steady), "orders.reach-who: a battle " + (here ? "5 from Dale is fought here: he counts" : "8 from Dale is fought elsewhere: he doesn't") + " (" + r + ")");
                }

                // the limit goes on being counted in such a battle, and he leaves only when it is over
                {
                    int id = Camped(out SaferLand l, out PartyRow me, 1000, ("pull_back", 0.75));
                    PartyRow foe = l.Enemy("he", "Faramir", 1500, me.X + 0.5, me.Y);
                    l.Fight("siege_outside", new[] { foe }, new[] { me });
                    Hours(l, 4);
                    SaferPull p = SaferPull.Of(me.Id);
                    bool on = Besieges(id);
                    l.Peace();
                    Hours(l, 3);
                    Check(on && p != null && Near(p.Reach.Strength, 1500, 1) && Near(p.Reach.Ours, 1000, 1), "besiege.pulls-back: a relief of 1,500 fights our camp for four hours: it is within reach all the while, and nobody leaves the battle (" + Show(p) + "; " + p?.Reach + (on ? "" : "; he left") + ")");
                    Check(!Besieges(id), "besiege.pulls-back: and once it is over he lifts the siege (" + Last(id).Verb + ")");
                }
            }

            private void Armies()
            {
                SaferLand l = Dale_(out PartyRow steady, out PartyRow he);
                List<PartyRow> with = l.Army(he, 411, 389);
                SaferReach r = Reach(l);
                SaferComer army = r.Who.FirstOrDefault(c => c.Id == he.Id);
                bool Whole(SaferReach x) => x.Lords == 4 && x.Men == steady.Men + he.ArmyMen && Near(x.Strength, 1800, 1) && x.Who.Count == 2 && x.Who.Any(c => c.Id == he.Id && Near(c.Strength, 1500, 1)) && x.Who.Any(c => c.Id == steady.Id);
                Check(Whole(r), "contract Counting: an army of three lords is one comer, by its leader and with its whole strength of 1,500, and three of the four lords (" + r + ")");
                l.Parties.Reverse();
                Check(Whole(Reach(l)), "contract Counting: in whatever order they stand in the picture (" + Reach(l) + ")");
                foreach (PartyRow m in with) l.Hidden.Add(m.Id);
                Check(Whole(Reach(l)), "contract Counting: and when only its leader's sighting is written down (" + Reach(l) + ")");

                // the army is held elsewhere, and its men with it
                void Held(string what, Action<SaferLand, PartyRow, List<PartyRow>> so)
                {
                    SaferLand k = Dale_(out PartyRow s, out PartyRow p);
                    List<PartyRow> men = k.Army(p, 411, 389);
                    so(k, p, men);
                    SaferReach x = Reach(k);
                    Check(Just(x, s), "orders.reach-who: an army that " + what + ": none of its three lords counts (" + x + ")");
                }
                Held("besieges another place", (k, p, men) => { k.Fort("other", "Rhudaur", "dwarves", p.X, p.Y); k.Camp("other", p, men.ToArray()); });
                Held("besieges another place, its men only marching with it,", (k, p, men) => { k.Fort("other", "Rhudaur", "dwarves", p.X, p.Y); k.Camp("other", p); });
                Held("fights elsewhere", (k, p, men) => k.Fight(p, k.Enemy("foe", "Thorin", 500, p.X, p.Y, "dwarves")));
                Held("nobody of us sees", (k, p, men) => { k.Hidden.Add(p.Id); foreach (PartyRow m in men) k.Hidden.Add(m.Id); });
                Held("stands 40 hours away", (k, p, men) => k.Off(p, 40, 90));

                // one called to the army still rides to it: he counts by himself, and not again in the army's number
                SaferLand called = Dale_(out steady, out he);
                with = called.Army(he, 411);
                he.ArmyParties = 3;   // the game's number of the army's parties has him in it already; its strength and men don't
                PartyRow rides = called.Off(called.Enemy("rides", "Imrahil", 389), 12, 0);
                rides.ArmyLeader = he.Id;
                rides.Doing = "EscortParty";
                rides.TargetParty = he.Id;
                r = Reach(called);
                Check(r.Lords == 4 && Near(r.Strength, 1800, 1) && r.Who.Count == 3 && r.Who.Any(c => c.Id == rides.Id && Near(c.Strength, 389, 1)), "orders.reach-who: a lord called to an army and still riding to it counts once: he, the two of the army and Halbarad are four (" + r + ")");

                // inside a castle of its own; and seen five hours ago
                SaferLand inside = Dale_(out steady, out he);
                inside.Fort("at_him", "Rhudaur", "player_k", he.X, he.Y);
                he.InSettlement = "at_him";
                inside.Army(he, 411, 389);
                Check(Whole(Reach(inside)), "orders.reach-who: an army inside its own castle counts with all its lords (" + Reach(inside) + ")");
                SaferLand earlier = Dale_(out steady, out he);
                with = earlier.Army(he, 411, 389);
                earlier.Pass(5);
                foreach (PartyRow p in with.Concat(new[] { he })) { earlier.Hidden.Add(p.Id); p.X = p.Y = 100; }
                Check(Whole(Reach(earlier)), "orders.reach-seen: an army last seen five hours ago counts with all its lords (" + Reach(earlier) + ")");
                // a lord seen alone five hours ago marches in an army in sight now: he isn't there twice
                SaferLand joined = Dale_(out steady, out he);
                PartyRow late = joined.Off(joined.Enemy("late", "Imrahil", 411), 12, 0);
                joined.Pass(5);
                joined.Parties.Remove(late);
                List<PartyRow> men2 = joined.Army(he, 411, 389);
                joined.Parties.Remove(men2[0]);
                men2[0] = SaferLand.Copy(men2[0]);
                men2[0].Id = late.Id;
                joined.Parties.Add(men2[0]);
                Check(Whole(Reach(joined)), "contract Counting: a lord seen by himself five hours ago marches in the army in sight now: he counts once (" + Reach(joined) + ")");
            }

            // ---------- how far, and how long ago ----------

            private void HowFar()
            {
                void Case(string entry, double away, double? hours, bool counts, string what, Action<SaferLand, PartyRow> so = null)
                {
                    SaferLand l = Dale_(out PartyRow steady, out PartyRow he, away);
                    l.Parties.Remove(steady);
                    so?.Invoke(l, he);
                    SaferReach r = Reach(l, Dale, hours);
                    Check(counts ? Just(r, he) : Just(r), entry + ": " + what + (counts ? " counts" : " doesn't count") + " (" + r + ")");
                }
                Case("orders.reach-march", 22, null, true, "without hours named, one who needs 22");
                Case("orders.reach-march", 26, null, false, "without hours named, one who needs 26");
                Case("orders.reach-march", 22, 24, true, "within 24 hours, one who needs 22");
                Case("orders.reach-march", 26, 24, false, "within 24 hours, one who needs 26");
                Case("orders.reach-march", 10, 12, true, "within 12 hours, one who needs 10");
                Case("orders.reach-march", 14, 12, false, "within 12 hours, one who needs 14");
                Case("orders.reach-march", 68, 72, true, "within 72 hours, one who needs 68");
                Case("orders.reach-march", 76, 72, false, "within 72 hours, one who needs 76");
                Case("orders.reach-march", 3, 0, false, "with no hours at all, one who stands three hours away");
                Case("orders.reach-march", 3, 0, true, "with no hours at all, one who stands at Dale's gate, where he needs none,", (l, p) => { p.X = SaferLand.DaleX; p.Y = SaferLand.DaleY; });
                Case("orders.within-reach", 60, 0, true, "one 60 hours away who chases Grishnakh in the camp before Dale", (l, p) => { p.Doing = "EngageParty"; p.TargetParty = "p_me"; });
                Case("orders.within-reach", 60, 24, false, "one 60 hours away who chases a lord of ours elsewhere", (l, p) =>
                {
                    l.Ours("else", "Snaga", 100, SaferLand.HomeX, SaferLand.HomeY);
                    p.Doing = "EngageParty";
                    p.TargetParty = "p_else";
                });
                Case("orders.reach-march", 3, 0, true, "with no hours at all, one three hours away on his way to Dale", (l, p) => l.Heads(p, Dale));
                Case("orders.reach-march", 70, 0, true, "with no hours at all, one 70 hours away on his way to Dale", (l, p) => l.Heads(p, Dale));
                Case("orders.within-reach", 60, 24, true, "one 60 hours away on his way to Dale", (l, p) => l.Heads(p, Dale));
                Case("orders.within-reach", 60, 24, true, "one of the Elves 60 hours away who marches to besiege Dale", (l, p) => { p.Faction = "elves"; l.Heads(p, Dale, "BesiegeSettlement"); });
                Case("orders.within-reach", 60, 24, true, "one 60 hours away who marches to defend Dale", (l, p) => l.Heads(p, Dale, "DefendSettlement"));
                Case("orders.within-reach", 60, 24, false, "one 60 hours away on his way to Fornost", (l, p) => l.Heads(p, "castle_north"));
                Case("orders.within-reach", 60, 24, false, "one 60 hours away who stands still", null);
                {
                    // the besiegers of a place of ours, asked for with no hours: they are there
                    SaferLand own = Land();
                    PartyRow sieger = own.Enemy("sieger", "Elladan", 900, SaferLand.HomeX, SaferLand.HomeY);
                    own.Camp(Home, sieger);
                    SaferReach there = Reach(own, Home, 0);
                    Check(Just(there, sieger), "orders.reach-march: with no hours at all the camp at the gate of Gundabad counts (" + there + ")");
                }

                // each at his own pace
                SaferLand pace = Dale_(out PartyRow slow, out PartyRow quick);
                slow.Speed = 1.5f;
                quick.Speed = 5;
                slow.X = SaferLand.DaleX - 40;
                quick.X = SaferLand.DaleX + 40;
                slow.Y = quick.Y = SaferLand.DaleY;
                SaferReach r2 = Reach(pace);
                Check(Just(r2, quick), "orders.within-reach: two stand 40 from Dale: he of speed 5 is within reach, he of speed 1.5 isn't (" + r2 + ")");
                // to the gate, not to the middle
                foreach (bool toward in new[] { true, false })
                {
                    SaferLand g = Land();
                    g.Also = s => { s.SettlementById[Dale].Gx = SaferLand.DaleX + 8; s.SettlementById[Dale].Gy = SaferLand.DaleY; };
                    PartyRow p = g.Enemy("he", "Faramir", 700);
                    p.Speed = 2;
                    p.X = SaferLand.DaleX + (toward ? 48 : -40);
                    double gate = g.HoursTo(p, SaferLand.DaleX + 8, SaferLand.DaleY), middle = g.HoursTo(p, SaferLand.DaleX, SaferLand.DaleY);
                    SaferReach r = Reach(g, Dale, 72);
                    Check(r.Who.Count == 1 && Near(r.Who[0].Eta, gate, 0.4), "orders.within-reach: he is timed to Dale's gate, 8 from its middle: " + N(gate) + " hours, not the " + N(middle) + " to the middle (" + r + ")");
                    r = Reach(g, Dale, toward ? gate + 1.5 : middle + 1.5);
                    Check(r.Lords == (toward ? 1 : 0), "orders.within-reach: and by those hours he is within reach or isn't (" + r + ")");
                }
                // or to our nearest lord there
                SaferLand near = Dale_(out PartyRow gone, out PartyRow foe);
                near.Parties.Remove(gone);
                foe.Speed = 2;
                foe.X = SaferLand.DaleX;
                foe.Y = SaferLand.DaleY + 45;
                PartyRow second = near.Ours("second", "Radbug", 500, SaferLand.DaleX, SaferLand.DaleY + 5);
                near.Camp(Dale, near.Parties.First(p => p.Id == "p_me"), second);
                PartyRow far = near.Ours("far", "Snaga", 500, SaferLand.DaleX, SaferLand.DaleY + 35);   // nearer to him, but not at Dale
                double toUs = near.HoursTo(foe, second.X, second.Y), toGate = near.HoursTo(foe, SaferLand.DaleX, SaferLand.DaleY);
                SaferReach w2 = Reach(near, Dale, 72);
                Check(w2.Who.Count == 1 && Near(w2.Who[0].Eta, toUs, 0.4), "orders.within-reach: he is timed to our nearest lord there where that is less far than the gate: " + N(toUs) + " hours, not the " + N(toGate) + " to the gate nor the "
                      + N(near.HoursTo(foe, far.X, far.Y)) + " to a lord of ours who isn't there (" + w2 + ")");
                w2 = Reach(near, Dale, toUs + 1.3);
                Check(w2.Lords == 1 && toGate > toUs + 2.5, "orders.within-reach: and so he is within reach in " + N(toUs + 1.3) + " hours (" + w2 + ")");
                // how near is there: six map units
                foreach (bool there in new[] { true, false })
                {
                    SaferLand six = Dale_(out PartyRow out_, out PartyRow walks, camp: false);
                    six.Parties.Remove(out_);
                    walks.Speed = 1.5f;
                    walks.X = SaferLand.DaleX;
                    walks.Y = SaferLand.DaleY + 45;
                    six.Ours("stands", "Radbug", 500, SaferLand.DaleX, SaferLand.DaleY + (there ? 5 : 7.5));
                    SaferReach at = Reach(six, Dale, 72);
                    double due = six.HoursTo(walks, SaferLand.DaleX, SaferLand.DaleY + (there ? 5 : 0));
                    Check(Near(at.Ours, there ? 500 : 0, 1) && at.Who.Count == 1 && Near(at.Who[0].Eta, due, 0.5), "orders.reach-ours: a lord of ours without an order " + (there ? "5 from the gate is there: he is our side, and the enemy is timed to him" : "7.5 from the gate isn't there: nobody is our side, and the enemy is timed to the gate")
                          + ", " + N(due) + " hours (" + at + ")");
                }
                // a party in the place's stead: the hours to where it stands
                SaferLand party = Dale_(out PartyRow w, out PartyRow n);
                PartyRow mine = party.Ours("mine", "Radbug", 500, SaferLand.DaleX - 150, SaferLand.DaleY - 90);
                party.Off(w, 6, 200, mine.X, mine.Y);
                party.Off(n, 30, 100, mine.X, mine.Y);
                World look = party.Look();
                SaferReach byRow = SaferReach.Of(look, look.Party(mine.Id)), byId = SaferReach.Of(look, mine.Id);
                Check(Just(byRow, w) && Just(byId, w) && Near(byRow.Who[0].Eta, party.HoursTo(w, mine.X, mine.Y), 0.4) && Just(SaferReach.Of(look, look.Party(mine.Id), 34), w, n),
                      "contract Counting: for a lord of ours in a place's stead, those who could be where he stands, by his row or by his id (" + byRow + " / " + byId + ")");
            }

            private void HowFarByTheHour()
            {
                // at every hour of the day, on every side, slow and quick: the hours every order reckons by, and the nearest first
                var rnd = new Random(11);
                int wrong = 0, order = 0;
                string first = null;
                for (int k = 0; k < 48; k++)
                {
                    SaferLand l = Land(k % 24);
                    l.Camp(Dale, l.Ours("me", "Grishnakh", 1000, SaferLand.DaleX, SaferLand.DaleY));
                    var due = new Dictionary<string, double>();
                    for (int i = 0; i < 5; i++)
                    {
                        PartyRow p = l.Enemy("e" + i, SaferLand.Names[i], 300 + 10 * i);
                        p.Speed = (float)(2 + 4 * rnd.NextDouble());
                        l.Off(p, 1 + 45 * rnd.NextDouble(), 360 * rnd.NextDouble());
                        due[p.Id] = l.HoursTo(p, SaferLand.DaleX, SaferLand.DaleY);
                    }
                    SaferReach r = Reach(l, Dale, 72);
                    bool ok = r.Who.Count == 5 && r.Who.All(c => Near(c.Eta, due[c.Id], 0.4));
                    if (!ok) { wrong++; first = first ?? "at " + k % 24 + " o'clock: " + r + " against " + string.Join(", ", due.Values.Select(N)); }
                    for (int i = 1; i < r.Who.Count; i++) if (r.Who[i].Eta < r.Who[i - 1].Eta - 1e-6) { order++; break; }
                }
                Check(wrong == 0, "orders.within-reach: 240 lords at every hour of the day, each at his own pace: the hours are those by which every order reckons a march (" + wrong + " of 48 worlds wrong" + (first == null ? "" : ": " + first) + ")");
                Check(order == 0, "contract Counting: the nearest in hours always stands first (" + order + " of 48 worlds wrong)");
            }

            private void SeenEarlier()
            {
                // he was seen, and hasn't been since: where he stands now nobody knows
                SaferReach After(double ago, double away, Action<SaferLand, PartyRow> now, out SaferLand l, out PartyRow steady, out PartyRow he, Action<SaferLand, PartyRow> then = null, double? hours = null)
                {
                    l = Dale_(out steady, out he, away);
                    then?.Invoke(l, he);
                    l.Pass(ago);
                    he = l.Parties.First(p => p.Id == "p_he");
                    l.Hidden.Add(he.Id);
                    now?.Invoke(l, he);
                    return Reach(l, Dale, hours);
                }
                foreach (double ago in new[] { 1.0, 5, 12, 23 })
                {
                    float then = 0;
                    SaferReach r = After(ago, 10, (l, p) => { then = p.Y; p.X = p.Y = 100; p.Strength = 9000; p.Men = 6000; }, out SaferLand land, out PartyRow steady, out PartyRow he);
                    SaferComer c = r.Who.FirstOrDefault(x => x.Id == he.Id);
                    Check(r.Lords == 2 && Near(r.Strength, 1000, 1) && r.Men == 210 + 490 && c != null && Near(c.SeenAgo, ago, 0.01) && Near(c.Strength, 700, 1),
                          "orders.reach-seen: last seen " + N(ago) + " hours ago ten hours from Dale he counts, as strong as he was then (" + r + ")");
                    land.Off(he, 10, 90);
                    he.Y = then;   // where he was seen: from there, by the clock of this hour
                    double due = land.HoursTo(he, SaferLand.DaleX, SaferLand.DaleY);
                    Check(c != null && c.Eta >= due / 1.12 && c.Eta <= due + 0.5, "orders.reach-seen: and as if he hadn't moved since, " + N(due) + " hours away, not nearer by the time gone by (" + r + ")");
                }
                {
                    SaferReach r = After(24, 10, null, out _, out _, out _);
                    Check(r.Lords == 2, "orders.reach-seen: last seen exactly 24 hours ago he still counts (" + r + ")");
                }
                foreach (double ago in new[] { 25.0, 30, 60 })
                {
                    SaferReach r = After(ago, 10, null, out _, out PartyRow steady, out _);
                    Check(Just(r, steady), "orders.reach-seen: last seen " + N(ago) + " hours ago ten hours from Dale he doesn't count any more (" + r + ")");
                }
                {
                    SaferReach r = After(20, 32, null, out _, out PartyRow steady, out _);
                    Check(Just(r, steady), "orders.reach-seen: seen 20 hours ago 32 hours away: he could be close by now, but he counts as if he still stood there, out of reach (" + r + ")");
                    r = After(5, 40, (l, p) => l.Off(p, 2, 90), out _, out steady, out _);
                    Check(Just(r, steady), "orders.reach-seen: seen five hours ago 40 hours away, he stands two hours from Dale and nobody knows: he doesn't count (" + r + ")");
                    r = After(5, 10, (l, p) => l.Off(p, 60, 90), out _, out _, out _);
                    Check(r.Lords == 2, "orders.reach-seen: seen five hours ago ten hours away, he is far off by now and nobody knows: he counts (" + r + ")");
                    r = After(5, 60, null, out _, out _, out _, (l, p) => l.Heads(p, Dale));
                    Check(r.Lords == 2, "orders.reach-seen: seen five hours ago 60 hours away on his way to Dale: he still counts (" + r + ")");
                    r = After(10, 20, null, out _, out steady, out _, null, 12);
                    Check(Just(r, steady), "orders.reach-seen: seen ten hours ago 20 hours away, asked for 12 hours: he doesn't count (" + r + ")");
                }
                // peace since; seen again since
                SaferLand peace = Dale_(out PartyRow st, out PartyRow h);
                h.Faction = "elves";
                peace.Pass(5);
                peace.Hidden.Add(h.Id);
                SaferReach before = Reach(peace);
                peace.Also = s => { s.HostileToWatched.Remove("elves"); s.Factions["orcs"].AtWar.Remove("elves"); s.Factions["elves"].AtWar.Remove("orcs"); };
                SaferReach after = Reach(peace);
                Check(before.Lords == 2 && Just(after, st), "orders.reach-who: one of the Elves last seen five hours ago counts until they make peace with us, and then no more (" + before + " / " + after + ")");
                SaferLand again = Dale_(out st, out h);
                again.Pass(5);
                again.Off(h, 15, 0);
                SaferReach twice = Reach(again);
                Check(Just(twice, st, h) && Near(twice.Who.First(c => c.Id == h.Id).Eta, 15, 0.5) && twice.Who.All(c => c.SeenAgo == 0), "orders.reach-seen: one in sight counts where he stands now, once, whatever was seen of him before (" + twice + ")");

                // last seen besieging, fighting or shut in, and out of sight since: he stays where he was, and held there, whatever has become of it
                foreach (var (what, begins, ends) in new (string, Action<SaferLand, PartyRow>, Action<SaferLand>)[]
                {
                    ("besieging another place", (l, p) => { l.Fort("other", "Rhudaur", "dwarves", p.X, p.Y); l.Camp("other", p); }, l => l.NoCamp("other")),
                    ("fighting elsewhere", (l, p) => l.Fight(p, l.Enemy("foe", "Thorin", 500, p.X, p.Y, "dwarves")), l => l.Peace()),
                    ("shut in by a siege", (l, p) =>
                    {
                        l.Fort("other", "Rhudaur", "player_k", p.X, p.Y);
                        p.InSettlement = "other";
                        l.Camp("other", l.Put("sieger", "Khamul", "dg", 500, p.X, p.Y));
                    }, l => l.NoCamp("other"))
                })
                {
                    Load();
                    SaferLand held = Dale_(out PartyRow first, out PartyRow him);
                    begins(held, him);
                    Decide(held);
                    held.Hour++;
                    Decide(held);
                    held.Hidden.Add(him.Id);
                    var found = new List<SaferReach>();
                    for (int i = 1; i <= 6; i++)
                    {
                        if (i == 4) ends(held);
                        held.Hour++;
                        Decide(held);
                        found.Add(SaferReach.Of(Runner.WorldFor(Brain.Latest), Dale));
                    }
                    Check(found.All(x => Just(x, first)), "orders.reach-seen: last seen " + what + " and out of sight since: he doesn't count, not when it goes on nor when it is over and nobody has seen him again (" + string.Join(" / ", found.Select(x => x.Lords)) + ")");
                }

                // the memory of the realm itself, hour by hour, as the game keeps it
                Load();
                SaferLand game = Dale_(out st, out h);
                Decide(game);
                game.Hour++;
                Decide(game);
                game.Hidden.Add(h.Id);
                string counted = "";
                for (int i = 1; i <= 26; i++)
                {
                    game.Hour++;
                    Decide(game);
                    SaferReach r = SaferReach.Of(Runner.WorldFor(Brain.Latest), Dale);
                    counted += r.Who.Any(c => c.Id == h.Id) ? "1" : "0";
                }
                Check(counted == new string('1', 24) + "00", "orders.reach-seen: by the realm's own memory, out of sight for 1 to 26 hours, he counts for 24 (" + counted + ")");
            }

            /// <summary>Whom my side last saw in an army is with it, until it sees him without it; whom it saw alone is alone, until it sees him in one. What they did unseen it doesn't know.</summary>
            private void LastSeenInAnArmy()
            {
                void Hide(SaferLand l, params PartyRow[] who) { foreach (PartyRow p in who) l.Hidden.Add(p.Id); }
                void Leaves(PartyRow p) { p.Attached = false; p.ArmyLeader = null; }
                bool Is(SaferReach r, int lords, double strength, params PartyRow[] who) => r.Lords == lords && Near(r.Strength, strength, 1) && r.Who.Select(c => c.Id).OrderBy(x => x).SequenceEqual(who.Select(p => p.Id).OrderBy(x => x));
                void Shrinks(PartyRow leader, PartyRow by) { leader.ArmyParties--; leader.ArmyMen -= by.Men; leader.ArmyStrength -= by.Strength; }

                SaferLand l = Dale_(out PartyRow steady, out PartyRow he);
                List<PartyRow> men = l.Army(he, 411, 389);
                l.Pass(3);
                Hide(l, men.Concat(new[] { he }).ToArray());
                Leaves(men[0]);
                Shrinks(he, men[0]);
                l.Off(men[0], 60, 200);
                SaferReach r = Reach(l);
                Check(Is(r, 4, 1800, steady, he), "orders.reach-seen: an army of three out of sight for three hours; one of them has left it since and nobody saw it: he counts with it (" + r + ")");
                // seen by himself, 12 hours off on the other side
                l.Hidden.Remove(men[0].Id);
                l.Off(men[0], 12, 200);
                r = Reach(l);
                Check(Is(r, 4, 1800, steady, he, men[0]) && Near(r.Who.First(c => c.Id == he.Id).Strength, 1089, 1), "orders.reach-seen: now he is seen without it: he counts where he is, and no longer with it (" + r + ")");
                l.Pass(2);
                Hide(l, men[0]);
                r = Reach(l);
                Check(Is(r, 4, 1800, steady, he, men[0]) && Near(r.Who.First(c => c.Id == he.Id).Strength, 1089, 1), "orders.reach-seen: and when he is out of sight again it stays so: once, where he was seen alone (" + r + ")");

                // alone first, then in an army, then out of sight with it
                l = Dale_(out steady, out he);
                PartyRow joins = l.Off(l.Enemy("joins", "Imrahil", 411), 12, 200);
                l.Pass(3);
                joins.Attached = true;
                joins.ArmyLeader = he.ArmyLeader = he.Id;
                joins.X = he.X;
                joins.Y = he.Y;
                he.ArmyParties = 2;
                he.ArmyMen = he.Men + joins.Men;
                he.ArmyStrength = he.Strength + joins.Strength;
                l.Pass(3);
                Hide(l, he, joins);
                r = Reach(l);
                Check(Is(r, 3, 1411, steady, he), "orders.reach-seen: a lord seen alone, then in an army, and both out of sight since: he counts with it and nowhere else (" + r + ")");

                // alone, and joined unseen
                l = Dale_(out steady, out he);
                joins = l.Off(l.Enemy("joins", "Imrahil", 411), 12, 200);
                l.Pass(3);
                Hide(l, he, joins);
                joins.Attached = true;
                joins.ArmyLeader = he.ArmyLeader = he.Id;
                joins.X = he.X;
                joins.Y = he.Y;
                he.ArmyParties = 2;
                he.ArmyMen = he.Men + joins.Men;
                he.ArmyStrength = he.Strength + joins.Strength;
                r = Reach(l);
                Check(Is(r, 3, 1411, steady, he, joins) && Near(r.Who.First(c => c.Id == he.Id).Strength, 700, 1), "orders.reach-seen: two lords seen each by himself, who have become an army since, and nobody saw it: each still counts where he was seen (" + r + ")");

                // the hosts by the same
                l = Land();
                PartyRow lead = l.Enemy("a", "Theoden", 500, 1300, 1200);
                List<PartyRow> with = l.Army(lead, 400, 300, 200, 250);
                l.Pass(4);
                Hide(l, with.Concat(new[] { lead }).ToArray());
                foreach (PartyRow p in with.Take(2)) { Leaves(p); Shrinks(lead, p); p.X += 300; }
                List<SaferHost> h = Hosts(l);
                Check(Are(h, with.Concat(new[] { lead }).ToList()), "reports.host: an army of five out of sight for four hours, two of whom have left it unseen: it is a host with each of the five (" + Say(h) + ")");
                l.Hidden.Remove(with[0].Id);
                h = Hosts(l);
                Check(h.Count == 0, "reports.host: one of them is seen elsewhere: the four left are none (" + Say(h) + ")");
            }

            /// <summary>orders.sightings-kept: where each enemy out of sight was last seen goes with the save, for the enemies within reach and the hosts, and for nothing else.</summary>
            private void SightingsSaved()
            {
                SaferNames.Of("SightBook");
                CultureInfo culture = System.Threading.Thread.CurrentThread.CurrentCulture;
                foreach (string language in new[] { "", "tr-TR", "de-DE" })
                {
                    Load();
                    NoBook();
                    SaferLand l = Dale_(out PartyRow steady, out PartyRow he, at: 6.5);   // an hour with a fraction, as the game's are
                    he.Strength = 700.5f;
                    he.Speed = 5.5f;   // by his own pace, which goes with the save
                    he.ArmyLeader = he.Id;
                    List<PartyRow> men = l.Army(he, 411, 389);
                    PartyRow bound = l.Heads(l.Off(l.Enemy("bound", "Imrahil", 444), 50, 0), Dale), old = l.Off(l.Enemy("old", "Denethor", 555), 9, 200), siege = l.Off(l.Enemy("siege", "Erkenbrand", 666), 12, 120), far = l.Off(l.Enemy("far", "Hirluin", 222), 30, 45);
                    l.Fort("other", "Rhudaur", "dwarves", siege.X, siege.Y);
                    l.Camp("other", siege);
                    List<PartyRow> host = Ring(l, "h", 6, 400, SaferLand.DaleX + 60, SaferLand.DaleY - 70, 2);
                    Decide(l);
                    l.Hidden.Add(old.Id);
                    Hours(l, 3);
                    foreach (PartyRow p in l.Parties.Where(p => p != steady && p.Faction != "orcs")) l.Hidden.Add(p.Id);
                    he.X = he.Y = bound.X = bound.Y = 100;   // wherever they are by now
                    Is(he, 5000);
                    Hours(l, 21);   // he was seen 21 hours ago now, and Denethor 24
                    World Now() => Runner.WorldFor(Brain.Latest);
                    string All(World w) => string.Join(" | ", new double[] { 0, 9, 24, 72 }.Select(x => SaferReach.Of(w, Dale, x).ToString())) + " || " + string.Join(" | ", SaferHost.Of(w).Select(x => x + " " + x.Set + " " + x.Place + " " + x.Doing + " " + x.Men + " " + N(x.OurPlaceHours))) + " || " + string.Join(" / ", Lines(w));
                    World then = Now();
                    string before = All(then);
                    bool sound = SaferReach.Of(then, Dale).Who.Any(c => c.Id == he.Id && Near(c.SeenAgo, 21, 0.001)) && SaferReach.Of(then, Dale).Who.Any(c => c.Id == old.Id && Near(c.SeenAgo, 24, 0.001)) && SaferHost.Of(then).Count == 1 && !SaferReach.Of(then, Dale).Who.Any(c => c.Id == siege.Id);
                    string sights, hosts;
                    try
                    {
                        if (language.Length > 0) System.Threading.Thread.CurrentThread.CurrentCulture = new CultureInfo(language);
                        sights = Kept("SightBook");
                        hosts = Kept("HostBook");
                        LoadGame();
                        Bring("SightBook", sights);
                        Bring("HostBook", hosts);
                    }
                    finally { System.Threading.Thread.CurrentThread.CurrentCulture = culture; }
                    World loaded = l.Look();
                    string of = language.Length == 0 ? "" : " under the Windows language " + language;
                    var blank = new World(loaded.S, "orcs", loaded.S.WatchedSees, new Dictionary<string, ViewParty>());
                    string after = All(blank);
                    Check(sound && before == after, "orders.sightings-kept: saved and loaded" + of + ": every number and every line of those within reach and of the hosts is what it was before" + (before == after ? sound ? "" : " (the land isn't as this check needs it: " + before + ")" : " (before: " + before + " ---- after: " + after + ")"));
                    if (language.Length > 0) continue;

                    // the hours go on
                    Hours(l, 1);
                    SaferReach r = SaferReach.Of(Now(), Dale);
                    Check(r.Who.Any(c => c.Id == he.Id && Near(c.SeenAgo, 22, 0.01)) && !r.Who.Any(c => c.Id == old.Id), "orders.sightings-kept: an hour after the load he was seen 22 hours ago, and Denethor, 25 hours ago, counts no more (" + r + ")");
                    Hours(l, 2);
                    r = SaferReach.Of(Now(), Dale);
                    Hours(l, 1);
                    SaferReach later = SaferReach.Of(Now(), Dale);
                    Check(r.Who.Any(c => c.Id == he.Id) && Just(later, steady), "orders.sightings-kept: he counts until 24 hours are over, load or no load, and then no more (" + r + " / " + later + ")");
                    // one too old isn't kept: whoever is out of sight for longer than he counts
                    string kept = Kept("SightBook");
                    Check(kept != null && !kept.Contains(old.Id) && !kept.Contains(he.Id), "orders.sightings-kept: one who counts no more isn't in the save (" + (kept ?? "nothing") + ")");
                    // for nothing else
                    Load();
                    NoBook();
                    Bring("SightBook", sights);
                    l.Hour -= 4;
                    Hours(l, 1);
                    int id = Give(l, l.Parties.First(p => p.Id == "p_me"), "besiege", Dale);
                    double reach = Expr.Number(Asked(id, Now(), "reach_strength(at, 24)")), could = Expr.Number(Asked(id, Now(), "could_reach(at, 24)")), coming = Expr.Number(Asked(id, Now(), "relief_coming(at, 60)"));
                    Check(reach > 1700 && Near(could, 300, 1) && Near(coming, 300, 1) && !Brain.Get("orcs").LastSeen.ContainsKey(he.Id), "orders.sightings-kept: the older questions and lists begin after a load with what is in sight, as before: could_reach " + N(could) + ", relief_coming " + N(coming) + ", while reach_strength is " + N(reach));

                    // another game's save, and one without any
                    foreach (string other in new[] { "{\"orcs\": []}", null, "{}", "{\"orcs\": 5}", "{\"orcs\": [7, null, {}]}" })
                    {
                        Bring("SightBook", sights);
                        l.Hour--;
                        Hours(l, 1);
                        bool known = SaferReach.Of(Now(), Dale).Lords > 1;   // the game that is left knows of some out of sight
                        LoadGame();
                        Bring("SightBook", other);
                        r = SaferReach.Of(new World(loaded.S, "orcs", loaded.S.WatchedSees, new Dictionary<string, ViewParty>()), Dale);
                        Check(known && Just(r, steady), "orders.sightings-kept: a save " + (other == null ? "from before, without the book," : "with " + other + " for it") + " brings nothing, and nothing of the game that was left (" + r + ")");
                    }
                }
                System.Threading.Thread.CurrentThread.CurrentCulture = culture;

                // each realm its own: Faramir seen by mine, Halbarad by Dol Guldur
                {
                    Load();
                    SaferLand mine = Dale_(out PartyRow steady, out PartyRow he, camp: false), its = new SaferLand(mine.Hour) { Realm = "dg" };
                    its.Parties.AddRange(mine.Parties);
                    mine.Hidden.Add(steady.Id);
                    its.Hidden.Add(he.Id);
                    mine.Pass(5);
                    its.Pass(5);
                    mine.Hidden.Add(he.Id);
                    its.Hidden.Add(steady.Id);
                    mine.Seen.Clear();
                    its.Seen.Clear();
                    string kept = Kept("SightBook");
                    foreach (bool load in new[] { false, true })
                    {
                        if (load) { Load(); Bring("SightBook", kept); }
                        SaferReach m = Reach(mine), d = Reach(its);
                        Check(Just(m, he) && Just(d, steady), "orders.sightings-kept: each realm has its own: mine knows of Faramir, Dol Guldur of Halbarad" + (load ? ", after a load too" : "") + " (" + m + " / " + d + ")");
                    }
                }

                // a limit met for two looks by one who was seen once goes on after a load
                {
                    int id = Camped(out SaferLand l, out PartyRow me, 2000, ("pull_back", 0.75));
                    PartyRow foe = Comes(l, 2400);
                    Hours(l, 1);
                    l.Hidden.Add(foe.Id);
                    Hours(l, 1);
                    SaferPull p = SaferPull.Of(me.Id);
                    bool on = Besieges(id), kept = Again(id);
                    Hours(l, 1);
                    Check(on && kept && p?.Hours == 2 && !Besieges(id), "orders.sightings-kept: a limit met for two looks, the enemy out of sight since the first: saved and loaded, the third look meets it, and he lifts the siege (" + Show(p) + (kept ? "" : ", not carried on") + ")");
                }
                // a host out of sight isn't new after a load
                {
                    Load();
                    NoBook();
                    SaferLand l = Land();
                    List<PartyRow> g = Ring(l, "a", 6, 500, 1100, 1000);
                    l.Ours("me", "Grishnakh", 100, 1100, 1040);
                    Decide(l);
                    Hours(l, 8);
                    foreach (PartyRow p in g) l.Hidden.Add(p.Id);
                    Hours(l, 5);
                    SaferHost was = SaferHost.Of(Runner.WorldFor(Brain.Latest)).SingleOrDefault();
                    string sights = Kept("SightBook"), hosts = Kept("HostBook");
                    LoadGame();
                    Bring("SightBook", sights);
                    Bring("HostBook", hosts);
                    Hours(l, 1);
                    SaferHost now = SaferHost.Of(Runner.WorldFor(Brain.Latest)).SingleOrDefault();
                    Check(was != null && now != null && now.Id == was.Id && now.Set == was.Set && Near(now.Before, 3000, 1) && Near(now.HoursBefore, 14, 0.01), "orders.sightings-kept: a host out of sight for five hours is the same one after a load, not new and not gone (" + was + " / " + now + ")");
                }
            }

            private void NeverSeen()
            {
                SaferLand l = Dale_(out PartyRow steady, out PartyRow he);
                he.Name = "Aragorn";
                he.Strength = 7123;
                he.Men = 4567;
                l.Hidden.Add(he.Id);
                Load();
                Decide(l);
                int id = Give(l, l.Parties.First(p => p.Id == "p_me"), "besiege", Dale);
                World w = l.Look();
                SaferReach r = SaferReach.Of(w, Dale, 72);
                Check(Just(r, steady), "orders.within-reach: one nobody of us ever saw, ten hours from Dale, is in no number (" + r + ")");
                string text = Asked(id, w, "reach_text(at, 72)") as string;
                Check(!Tells(text, he) && !Has(text, 7123, 30) && !Has(text, 7423, 30) && Tells(text, steady), "orders.within-reach: nor in any text (" + text + ")");
                // seen by another realm of the watched ones, not by this one
                foreach (string realm in new[] { "orcs", "dg" })
                {
                    SaferLand two = Dale_(out steady, out he, camp: false);
                    two.Realm = realm;
                    two.Hidden.Add(realm == "orcs" ? he.Id : steady.Id);
                    SaferReach own = Reach(two);
                    Check(Just(own, realm == "orcs" ? steady : he), "orders.sight: my realm sees Halbarad and Dol Guldur sees Faramir: " + (realm == "orcs" ? "my" : "its") + " count knows only the one it sees itself (" + own + ")");
                }
            }

            // ---------- the defenders, and our side ----------

            private void Defenders()
            {
                SaferLand l = Dale_(out PartyRow steady, out PartyRow lord);
                l.Inside[Dale] = (400, 300, 100, 80);
                lord.X = SaferLand.DaleX;
                lord.Y = SaferLand.DaleY;
                lord.InSettlement = Dale;
                lord.Name = "Hurin";
                SaferReach r = Reach(l);
                Check(Just(r, steady), "orders.reach-defenders: the garrison, the militia and Hurin inside Dale, which we besiege, aren't among the enemies within reach (" + r + ")");
                Check(Near(r.Defenders, 1200, 6) && Near(r.DefenderMen, 300 + 80 + 490, 3), "orders.reach-defenders: they stand beside them, 1,200 strong and 870 men (" + r + ")");
                Load();
                Decide(l);
                int id = Give(l, l.Parties.First(p => p.Id == "p_me"), "besiege", Dale);
                string text = Asked(id, l.Look(), "reach_text(at, 24)") as string;
                Check(Tells(text, steady) && Has(text, 1200, 6) && Has(text, 300, 1) && !Has(text, 1500, 6), "orders.reach-defenders: the text names both, each with a strength of its own, and never the two together (" + text + ")");
                SaferLand none = Dale_(out steady, out _, camp: false);
                none.Parties.RemoveAll(p => p.Id == "p_he");
                none.Inside[Dale] = (400, 300, 100, 80);
                r = Reach(none);
                Check(r.Defenders == 0 && r.DefenderMen == 0 && Just(r, steady), "contract Counting: where nobody of ours besieges there are no defenders to name (" + r + ")");
                SaferLand ally = Dale_(out steady, out _, camp: false);
                ally.Parties.RemoveAll(p => p.Id == "p_he");
                ally.Inside[Dale] = (400, 300, 100, 80);
                ally.Camp(Dale, ally.Put("ally", "Khamul", "dg", 900, SaferLand.DaleX, SaferLand.DaleY));
                r = Reach(ally);
                Check(r.Defenders == 0 && r.DefenderMen == 0 && Just(r, steady), "contract Counting: nor where only an ally does (" + r + ")");
                SaferLand open = Dale_(out steady, out lord, camp: false);
                lord.X = SaferLand.DaleX;
                lord.Y = SaferLand.DaleY;
                lord.InSettlement = Dale;
                r = Reach(open);
                Check(Just(r, steady, lord), "orders.reach-who: before anybody besieges Dale a lord inside it counts, as inside any castle of his own (" + r + ")");
            }

            private void Decide(SaferLand l)
            {
                Diag.Hours = l.Hour;
                Brain.Decide(l.Shot());
            }

            /// <summary>So many hours go by as in the game: what the realm keeps in mind of them is the game's own doing.</summary>
            private void Hours(SaferLand l, int n, Action each = null) { for (; n > 0; n--) { l.Hour++; each?.Invoke(); Decide(l); } }

            private int Give(SaferLand l, PartyRow lord, string tool, string at, params (string Name, double Value)[] settings) => Give(l, lord, tool, at, null, settings);

            private int Give(SaferLand l, PartyRow lord, string tool, string at, string[] lords, params (string Name, double Value)[] settings)
            {
                var o = new ToolOrder { Tool = tool, Lord = lord.Leader, LordName = lord.Name, Party = lord.Id, At = at, Realm = "orcs" };
                if (lords != null) o.Lords.AddRange(lords);
                foreach ((string name, double value) in settings) o.Settings[name] = value;
                if (tool == "besiege" && !o.Settings.ContainsKey("relief_ratio")) o.Settings["relief_ratio"] = 5;   // the relief itself is told of in other checks
                Diag.Hours = l.Hour;
                Runner.Start(++_id, o);
                return _id;
            }

            /// <summary>What a question of the language gives for that order on that world.</summary>
            private static object Asked(int id, World w, string question) => Expr.Parse(question).Eval(Runner.ScopeOf(id, w) ?? throw new InvalidOperationException("the order " + id + " is gone"));

            private void OurSide()
            {
                void Case(string what, double ours, double hours, Action<SaferLand, PartyRow> so)
                {
                    Load();
                    SaferLand l = Dale_(out PartyRow steady, out PartyRow he);
                    PartyRow other = l.Ours("other", "Radbug", 611);
                    l.Off(other, 10, 200);
                    Decide(l);
                    Give(l, l.Parties.First(p => p.Id == "p_me"), "besiege", Dale);
                    so(l, other);
                    SaferReach r = Reach(l, Dale, hours);
                    Check(Near(r.Ours, ours, 1), "orders.reach-ours: " + what + ": our side is " + N(ours) + " (" + r + ")");
                    Check(Near(r.Share, r.Strength / ours, 0.005), "contract Counting: and the share is their strength over it (" + r + ")");
                }
                Case("Grishnakh in the camp, and Radbug ten hours away without an order", 1000, 24, (l, p) => { });
                Case("Radbug stands in the camp too, without an order", 1611, 24, (l, p) => { p.X = SaferLand.DaleX; p.Y = SaferLand.DaleY + 1; l.Camp(Dale, l.Parties.First(x => x.Id == "p_me"), p); });
                Case("Radbug's order is this siege, and he is ten hours away", 1611, 24, (l, p) => Give(l, p, "besiege", Dale));
                Case("the same, asked for 6 hours", 1000, 6, (l, p) => Give(l, p, "besiege", Dale));
                Case("Radbug's order is this siege, but he is 30 hours away", 1000, 24, (l, p) => { l.Off(p, 30, 200); Give(l, p, "besiege", Dale); });
                Case("the same, asked for 72 hours", 1611, 72, (l, p) => { l.Off(p, 30, 200); Give(l, p, "besiege", Dale); });
                Case("Radbug, ten hours away, has the order to besiege Fornost", 1000, 24, (l, p) => Give(l, p, "besiege", "castle_north"));
                Case("Radbug's order is this siege, but he fights a battle elsewhere", 1000, 24, (l, p) => { Give(l, p, "besiege", Dale); l.Fight(p, l.Put("foe", "Dain", "elves", 400, p.X, p.Y)); });
                Case("Radbug's order is this siege, but he is shut in by one elsewhere", 1000, 24, (l, p) =>
                {
                    Give(l, p, "besiege", Dale);
                    l.Fort("at_him", "Mount Gram", "orcs", p.X, p.Y);
                    p.InSettlement = "at_him";
                    l.Camp("at_him", l.Put("sieger", "Haldir", "elves", 500, p.X, p.Y));
                });
                Case("Radbug's order to besiege Dale is over", 1000, 24, (l, p) => Runner.Ended(Give(l, p, "besiege", Dale), "test over"));
                Case("Radbug's order is this siege, but he lifted it and is on his way home, six hours off", 1000, 24, (l, p) =>
                {
                    int run = Give(l, p, "besiege", Dale);
                    ToolInstance t = Runner.All().First(x => x.Id == run);
                    l.Off(p, 6, 200);
                    t.State = "withdraw";
                });
                Case("Radbug's order is this siege, but he left the camp to help in another fight, six hours off", 1000, 24, (l, p) =>
                {
                    int run = Give(l, p, "besiege", Dale);
                    ToolInstance t = Runner.All().First(x => x.Id == run);
                    l.Off(p, 6, 200);
                    t.ReliefOf = "another fight";
                    t.FromCamp = Dale;
                });
                Case("Grishnakh leads an army of 1,911 in the camp", 1911, 24, (l, p) =>
                {
                    PartyRow me = l.Parties.First(x => x.Id == "p_me");
                    l.Parties.Remove(p);
                    foreach (PartyRow m in l.Army(me, 500, 411)) { m.Besieging = m.TargetSettlement = Dale; m.Doing = "BesiegeSettlement"; }
                });

                // a gathering: its leader and those named
                foreach (var (away, hours, ours) in new[] { (10.0, 24.0, 1611.0), (30.0, 24.0, 1000.0), (30.0, 72.0, 1611.0), (0.0, 24.0, 1611.0) })
                {
                    Load();
                    SaferLand l = Gathering(out PartyRow me, out PartyRow named, away);
                    PartyRow stranger = l.Off(l.Ours("stranger", "Snaga", 333), 6, 300, SaferLand.HomeX, SaferLand.HomeY);
                    Decide(l);
                    Give(l, me, "gather", Home, new[] { named.Id });
                    SaferReach r = Reach(l, Home, hours);
                    Check(Near(r.Ours, ours, 1), "orders.reach-ours: a gathering's side is its leader's 1,000 and the 611 of the lord it names, " + (away > 0 ? N(away) + " hours away" : "who stands there") + ", asked for " + N(hours)
                          + " hours, and not the 333 of one passing by: " + N(ours) + " (" + r + ")");
                }
            }

            /// <summary>Grishnakh leads an army at Gundabad for which Radbug, so many hours away, is still to come.</summary>
            private SaferLand Gathering(out PartyRow me, out PartyRow named, double away)
            {
                SaferLand l = Land();
                me = l.Ours("me", "Grishnakh", 1000, SaferLand.HomeX, SaferLand.HomeY);
                me.ArmyLeader = me.Id;
                named = l.Ours("named", "Radbug", 611, SaferLand.HomeX + 1, SaferLand.HomeY);
                named.ArmyLeader = me.Id;
                if (away > 0) l.Off(named, away, 200, SaferLand.HomeX, SaferLand.HomeY);
                return l;
            }

            private void NobodyOfOurs()
            {
                SaferLand l = Dale_(out PartyRow steady, out PartyRow he, camp: false);
                SaferReach r = Reach(l);
                Check(Just(r, steady, he) && r.Ours == 0 && !double.IsNaN(r.Share) && r.Share >= 10, "contract Counting: with nobody of ours at Dale or bound for it the share is a number no limit is above, not nothing over nothing (" + r + ")");
                l.Parties.Clear();
                r = Reach(l);
                Check(r.Lords == 0 && r.Men == 0 && r.Strength == 0 && r.Who.Count == 0 && r.Ours == 0 && !double.IsNaN(r.Share) && r.Share < 0.01, "contract Counting: with nobody there on either side everything is nothing, and the share no hole (" + r + ")");
                l = Dale_(out steady, out he);
                l.Parties.Remove(steady);
                l.Parties.Remove(he);
                r = Reach(l);
                Check(r.Lords == 0 && r.Share == 0 && Near(r.Ours, 1000), "contract Counting: with our camp and no enemy the share is 0 (" + r + ")");
                World w = l.Look();
                SaferReach none = SaferReach.Of(w, "castle_nowhere");
                Check(none == null || none.Lords == 0 && none.Who.Count == 0, "contract Counting: a place that doesn't exist is within nobody's reach, and nothing breaks (" + none + ")");
            }

            // ---------- by chance, against a count of my own ----------

            /// <summary>What a lord of a world made by chance is to the count, by the entries.</summary>
            private sealed class Counted { public PartyRow Row; public int Lords = 1; public bool Never, Bound, Here; public double Hours, Other, Gate; public string What; }

            private void ReachByChance()
            {
                var rnd = new Random(1912);
                int worlds = 0, wrong = 0, close = 0, within = 0, all = 0;
                var said = new List<string>();
                while (worlds < 400)
                {
                    SaferLand l = Land(rnd.Next(24));
                    double limit = new double[] { 0, 6, 12, 24, 24, 24, 48, 72 }[rnd.Next(8)];
                    var camp = new List<PartyRow>();
                    if (rnd.Next(10) < 7)
                    {
                        for (int i = 0, n = 1 + rnd.Next(3); i < n; i++) camp.Add(l.Ours("o" + i, "Orc " + i, 200 + rnd.Next(900), SaferLand.DaleX - 4 + 8 * rnd.NextDouble(), SaferLand.DaleY - 4 + 8 * rnd.NextDouble()));
                        l.Camp(Dale, camp[0], camp.Skip(1).ToArray());
                    }
                    // those seen earlier first, so that their hour is over when the others take their places
                    var made = new List<Counted>();
                    int next = 0;
                    PartyRow New(double speed) { PartyRow p = l.Enemy("e" + next, SaferLand.Names[next % SaferLand.Names.Length] + (next >= SaferLand.Names.Length ? " II" : ""), 100 + rnd.Next(1900)); next++; p.Speed = (float)speed; if (rnd.Next(3) == 0) p.Faction = "elves"; return p; }
                    Counted Place(PartyRow p, string what)
                    {
                        double d = (1 + 85 * rnd.NextDouble()) * p.Speed / 1.25, a = 2 * Math.PI * rnd.NextDouble();
                        p.X = (float)(SaferLand.DaleX + d * Math.Cos(a));
                        p.Y = (float)(SaferLand.DaleY + d * Math.Sin(a));
                        var c = new Counted { Row = p, What = what };
                        made.Add(c);
                        return c;
                    }
                    foreach (int ago in new[] { 25 + rnd.Next(40), 1 + rnd.Next(22) })
                    {
                        // all of one batch are seen now, and never again
                        var batch = new List<Counted>();
                        for (int i = 0, n = rnd.Next(4); i < n; i++)
                        {
                            PartyRow p = New(3 + 3 * rnd.NextDouble());
                            Counted c = Place(p, "seen " + ago + " h ago");
                            if (rnd.Next(4) == 0) { l.Heads(p, Dale); c.Bound = true; }
                            if (rnd.Next(4) == 0) { l.Army(p, 100 + rnd.Next(500), 100 + rnd.Next(500)); c.Lords = 3; }
                            c.Never = ago > 24;
                            batch.Add(c);
                        }
                        double now = l.Hour;
                        l.Hour = now - ago;
                        l.Pass(0);
                        l.Hour = now;
                        foreach (Counted c in batch) { l.Hidden.Add(c.Row.Id); foreach (PartyRow m in l.Parties.Where(m => m.ArmyLeader == c.Row.Id)) l.Hidden.Add(m.Id); }
                    }
                    for (int i = 0, n = rnd.Next(13); i < n; i++)
                    {
                        PartyRow p = New(2.5 + 4 * rnd.NextDouble());
                        Counted c = Place(p, "in the open");
                        if (rnd.Next(5) == 0) { l.Army(p, 100 + rnd.Next(500), 100 + rnd.Next(500), 100 + rnd.Next(500)); c.Lords = 4; c.What = "an army"; }
                        void Fort(string faction, string kind = "castle") { l.Fort("f" + i, "Fort " + i, faction, p.X, p.Y, kind); }
                        void In() { p.InSettlement = "f" + i; foreach (PartyRow m in l.Parties.Where(m => m.ArmyLeader == p.Id)) m.InSettlement = "f" + i; }
                        switch (rnd.Next(16))
                        {
                            case 0: Fort(p.Faction); In(); c.What += ", inside his castle"; break;
                            case 1: Fort(p.Faction, "village"); In(); c.What += ", in a village"; break;
                            case 2: l.Heads(p, Dale); c.Bound = true; c.What += ", bound for Dale"; break;
                            case 3: l.Heads(p, Dale, "BesiegeSettlement"); c.Bound = true; c.What += ", to besiege Dale"; break;
                            case 4: l.Heads(p, "castle_north"); c.What += ", bound for Fornost"; break;
                            case 5: p.Doing = "PatrolAroundPoint"; break;
                            case 6: Fort("dwarves"); l.Camp("f" + i, p, l.Parties.Where(m => m.ArmyLeader == p.Id && m != p).ToArray()); c.Never = true; c.What += ", besieging elsewhere"; break;
                            case 7: Fort(p.Faction); In(); l.Camp("f" + i, l.Put("s" + i, "Dwarf " + i, "dwarves", 700, p.X, p.Y)); c.Never = true; c.What += ", shut in"; break;
                            case 8: l.Fight(rnd.Next(2) == 0 ? "field" : "siege_outside", new[] { p }, new[] { l.Put("s" + i, "Dwarf " + i, "dwarves", 700, p.X, p.Y) }); c.Never = true; c.What += ", fighting elsewhere"; break;
                            case 9: p.Faction = "dwarves"; c.Never = true; c.What += ", at peace"; break;
                            case 10: if (c.Lords > 1) break; p.Kind = new[] { "bandit", "caravan", "villager", "other" }[rnd.Next(4)]; c.Never = true; c.What += ", no lord"; break;
                            case 12:
                                if (camp.Count == 0 || camp[0].InBattle) break;
                                p.X = camp[0].X + 0.5f;
                                p.Y = camp[0].Y;
                                foreach (PartyRow m in l.Parties.Where(m => m.ArmyLeader == p.Id)) { m.X = p.X; m.Y = p.Y; }
                                l.Fight("siege_outside", new[] { p }, new[] { camp[0] });
                                c.Here = true;
                                c.What += ", fighting our camp";
                                break;
                            case 11: l.Hidden.Add(p.Id); foreach (PartyRow m in l.Parties.Where(m => m.ArmyLeader == p.Id)) l.Hidden.Add(m.Id); c.Never = true; c.What += ", never seen"; break;
                        }
                        foreach (PartyRow m in l.Parties.Where(m => m.ArmyLeader == p.Id)) m.Faction = p.Faction;
                    }
                    // too near the limit to be sure of: another world
                    // "to the gate or to our nearest lord there": the nearer of the two; or to the nearest lord wherever there is one: the hours may be either's
                    foreach (Counted c in made)
                    {
                        double gate = l.HoursTo(c.Row, SaferLand.DaleX, SaferLand.DaleY);
                        c.Other = camp.Count == 0 ? gate : camp.Min(o => l.HoursTo(c.Row, o.X, o.Y));
                        c.Hours = Math.Min(gate, c.Other);
                        c.Gate = gate;
                    }
                    bool Close(Counted c, double h) => h > limit - 1.3 && h < (l.Hidden.Contains(c.Row.Id) ? 1.12 : 1) * (limit + 1.3);
                    // (one who fights at the camp is there already, but when he is free of the battle is another matter: his hours aren't held, and he is left to the wider limits)
                    if (made.Any(c => c.Here && limit < 24)) { close++; continue; }
                    // a battle within six of the place would be fought here
                    if (made.Any(c => c.What.EndsWith("fighting elsewhere") && Math.Abs(c.Row.X - SaferLand.DaleX) + Math.Abs(c.Row.Y - SaferLand.DaleY) < 10)) { close++; continue; }
                    if (made.Any(c => !c.Never && !c.Bound && (Close(c, c.Hours) || Close(c, c.Other) || c.Hours <= limit != c.Other <= limit))) { close++; continue; }
                    worlds++;
                    List<Counted> due = CountOf(made, limit);
                    SaferReach r = Reach(l, Dale, limit);
                    int lords = due.Sum(c => c.Lords), men = due.Sum(c => BannerlordAgents.Tools.World.MenOf(c.Row));
                    double strength = due.Sum(c => BannerlordAgents.Tools.World.StrengthOf(c.Row));
                    bool hours = r.Who.All(w => due.FirstOrDefault(c => c.Row.Id == w.Id) is Counted c && (c.Here || w.Eta >= c.Hours / (l.Hidden.Contains(w.Id) ? 1.13 : 1) - 0.4
                                                 && w.Eta <= (c.Bound ? Math.Max(c.Gate, c.Other) : c.Other) + 0.4));   // one on his way goes to the gate, or to our lord there

                    bool sorted = r.Who.Zip(r.Who.Skip(1), (a, b) => a.Eta <= b.Eta + 1e-6).All(x => x);
                    within += due.Count;
                    all += made.Count;
                    if (r.Lords == lords && r.Men == men && Near(r.Strength, strength, 1.5) && r.Who.Count == due.Count && hours && sorted) continue;
                    wrong++;
                    if (said.Count < 3) said.Add("within " + N(limit) + " h, a camp of " + camp.Count + ": " + string.Join(", ", made.Select(c => c.Row.Name + " (" + c.What + ", " + N(BannerlordAgents.Tools.World.StrengthOf(c.Row)) + ", " + N(c.Hours) + " h)")) + " -> I count " + lords
                                                 + " lords, " + men + " men, " + N(strength) + "; found " + r + (hours ? "" : "; wrong hours") + (sorted ? "" : "; out of order"));
                }
                Check(wrong == 0, "orders.within-reach, .reach-who, .reach-seen: 400 worlds by chance (" + within + " of " + all + " lords and armies within reach): lords, men, strength and hours as I count them (" + wrong + " wrong"
                      + (said.Count == 0 ? "" : ": " + string.Join(" || ", said)) + ")");
                Check(close < 4000, "the worlds too close to a limit to be sure of were left out (" + close + ")");
            }

            /// <summary>orders.within-reach, .reach-who and .reach-seen in one line: those who may count at all, on their way there or near enough.</summary>
            private static List<Counted> CountOf(List<Counted> all, double hours) => all.Where(c => !c.Never && (c.Bound || c.Hours <= hours)).ToList();

            // ---------- a limit held against them ----------

            private Move Last(int id) => _moves.LastOrDefault(m => m.Key == id).Value;
            private static bool Goes(int id) => Runner.All().Any(t => t.Id == id && !t.Finished);
            private bool Besieges(int id) => Goes(id) && Last(id).Verb == "besiege" && Last(id).Place == Dale;
            private static string Show(SaferPull p) => p == null ? "none" : p.ToString();
            private static (string, double)[] S(params (string, double)[] settings) => settings;

            /// <summary>Grishnakh, so strong, was told to besiege Dale and set out for the walls; our camp has stood four hours under him, and no enemy is about.</summary>
            private int Camped(out SaferLand l, out PartyRow me, double strength, params (string Name, double Value)[] settings)
            {
                Load();
                l = Land();
                l.Inside[Dale] = (10, 7, 0, 0);
                me = l.Ours("me", "Grishnakh", strength, SaferLand.DaleX - 4, SaferLand.DaleY);
                Decide(l);
                int id = Give(l, me, "besiege", Dale, settings);
                for (int i = 0; i < 4 && !Besieges(id); i++) Hours(l, 1);
                l.Camp(Dale, me);
                me.X = SaferLand.DaleX - 2;
                Hours(l, 4);
                return id;
            }

            /// <summary>An enemy stands so many hours from Dale from now on.</summary>
            private static PartyRow Comes(SaferLand l, double strength, double hours = 10, string id = "he", string name = "Faramir", double angle = 90) => l.Off(l.Enemy(id, name, strength), hours, angle);

            private static void Is(PartyRow p, double strength) { p.Strength = (float)strength; p.Men = (int)Math.Round(strength * 0.7); }

            private static List<Notice> Told(string news) => Brain.Get("orcs").Pending.Where(n => SaferNames.Str(n, "News") == news).ToList();

            private void LimitMet()
            {
                foreach (var (their, what, enemies) in new[] { (1800.0, "just over it", 1), (1500.0, "exactly at it", 1), (1700.0, "over it only together", 2) })
                {
                    int id = Camped(out SaferLand l, out PartyRow me, 2000, ("pull_back", 0.75));
                    SaferPull p0 = SaferPull.Of(me.Id);
                    for (int i = 0; i < enemies; i++) Comes(l, their / enemies, 10, "he" + i, SaferLand.Names[i], 90 * i);
                    var seen = new List<string>();
                    var looks = new List<SaferPull>();
                    for (int i = 1; i <= 3; i++)
                    {
                        Hours(l, 1);
                        looks.Add(SaferPull.Of(me.Id));
                        seen.Add(Show(looks.Last()) + (Besieges(id) ? ", he besieges" : ", he lifts it"));
                        if (i < 3 && !Besieges(id)) break;
                    }
                    string all = string.Join(" / ", seen);
                    if (their == 1800) Check(p0 != null && p0.Hours == 0 && Near(p0.Limit, 0.75, 1e-6) && Near(p0.Share, 0, 0.02) && p0.Place == Dale, "contract Counting: PullBackOf before any enemy is about: the limit 0.75, Dale, no look met (" + Show(p0) + ")");
                    Check(seen.Count == 3 && looks[0]?.Hours == 1 && looks[1]?.Hours == 2 && Near(looks[0].Share, their / 2000, 0.01) && looks[0].Reach.Lords == enemies,
                          "orders.limit-met: a limit of 0.75, the enemies within reach " + what + " (" + N(their / 2000) + "): one look, then two running (" + all + ")");
                    Check(seen.Count == 3 && seen[1].EndsWith("besieges") && !Besieges(id), "orders.limit-hours: he besieges on for two looks and lifts the siege at the third (" + all + ")");
                    if (their != 1800) continue;
                    List<Notice> told = Told("pulled_back");
                    Hours(l, 1);
                    SaferPull after = SaferPull.Of(me.Id);
                    Check(after == null, "contract Counting: once he has lifted it he holds no order with a limit that counts now (" + Show(after) + ")");
                    Check(told.Count == 1 && told[0].Party == me.Id && told[0].Place == Dale && SaferNames.Str(told[0], "Reason") == "near",
                          "contract Messages: that he pulls back for the enemies within reach is told once, as pulled_back, near, with our lord and Dale (" + string.Join(" / ", told.Select(t => t.Text + " [" + SaferNames.Str(t, "Reason") + ", " + t.Party + ", " + t.Place + "]")) + ")");
                }
                // just under, for half a day
                {
                    int id = Camped(out SaferLand l, out PartyRow me, 2000, ("pull_back", 0.75));
                    Comes(l, 1340);
                    bool ever = false;
                    for (int i = 0; i < 12; i++) { Hours(l, 1); ever |= !Besieges(id) || SaferPull.Of(me.Id)?.Hours != 0; }
                    Check(!ever, "orders.limit-met: a limit of 0.75 and a share of 0.67 for twelve hours: it is never met (" + Show(SaferPull.Of(me.Id)) + ")");
                }
                // off, by the option or by not naming it
                foreach (bool named in new[] { true, false })
                {
                    int id = Camped(out SaferLand l, out PartyRow me, 1000, named ? S(("pull_back", 0)) : S());
                    Comes(l, 9000);
                    Hours(l, 8);
                    Check(Besieges(id) && SaferPull.Of(me.Id) == null, "besiege.pull-back: " + (named ? "with pull_back 0" : "with no pull_back named") + " there is no limit: nine times our strength within reach for eight hours, and he besieges on (" + Show(SaferPull.Of(me.Id)) + ")");
                }
            }

            private void LimitGap()
            {
                // 1: over the limit in that hour, 0: under it
                foreach (var (hours, lifts) in new[] { ("110111", true), ("101010110", false), ("0110111", true), ("1101100111", true) })
                {
                    int id = Camped(out SaferLand l, out PartyRow me, 2000, ("pull_back", 0.75));
                    PartyRow foe = Comes(l, 100);
                    string counted = "", due = "";
                    int run = 0;
                    bool early = false;
                    for (int i = 0; i < hours.Length; i++)
                    {
                        Is(foe, hours[i] == '1' ? 2400 : 900);
                        Hours(l, 1);
                        run = hours[i] == '1' ? run + 1 : 0;
                        if (run == 3) break;
                        due += run;
                        counted += SaferPull.Of(me.Id)?.Hours.ToString() ?? "-";
                        early |= !Besieges(id);
                    }
                    Check(counted == due && !early, "orders.limit-met: over it, under it, hour by hour (" + hours + "): an hour under it starts the count anew: " + due + " (" + counted + (early ? ", lifted too early" : "") + ")");
                    Check(Besieges(id) != lifts, "orders.limit-met: and with " + (lifts ? "three hours running at the end he lifts the siege" : "never three hours running he besieges on") + " (" + hours + ")");
                }
            }

            private void LimitJumps()
            {
                int id = Camped(out SaferLand l, out PartyRow me, 2000, ("pull_back", 0.75));
                Comes(l, 2400);
                Hours(l, 1);
                for (int i = 0; i < 4; i++) Decide(l);
                SaferPull same = SaferPull.Of(me.Id);
                bool on = Besieges(id);
                Hours(l, 1);
                Decide(l);
                on &= Besieges(id);
                Hours(l, 1);
                Check(on && same?.Hours == 1 && !Besieges(id), "orders.limit-met: the same hour looked at five times is one look: he lifts the siege at the third hour, not before (" + Show(same) + (on ? "" : ", lifted too early") + ")");

                id = Camped(out l, out me, 2000, ("pull_back", 0.75));
                Comes(l, 2400);
                Hours(l, 1);
                l.Pass(8);
                Decide(l);
                SaferPull jumped = SaferPull.Of(me.Id);
                on = Besieges(id);
                Hours(l, 3);
                Check(on && jumped != null && jumped.Hours >= 1 && jumped.Hours <= 2 && !Besieges(id), "orders.limit-met: over it at one look, and at the next one eight hours later: that is two looks at the most, not nine hours; three looks more and he lifts it (" + Show(jumped)
                      + (on ? "" : ", lifted too early") + ")");
            }

            private void LimitBothCounts()
            {
                // a relief of 700 heading for Dale, and 900 in it who would come out beside it: 700 within reach, but odds of more than 1.2 by the older count
                int id = Camped(out SaferLand l, out PartyRow me, 1000, ("pull_back", 1.2));
                l.Inside[Dale] = (900, 630, 0, 0);
                Hours(l, 4);
                bool quiet = Besieges(id) && SaferPull.Of(me.Id)?.Hours == 0;
                l.Heads(Comes(l, 700, 9), Dale);
                var looks = new List<SaferPull>();
                double odds = 0;
                bool on = true;
                for (int i = 0; i < 2; i++)
                {
                    Hours(l, 1);
                    looks.Add(SaferPull.Of(me.Id));
                    odds = Expr.Number(Asked(id, Runner.WorldFor(Brain.Latest), "fight_odds(at)"));
                    on &= Besieges(id);
                }
                string said = "by the older count " + N(odds) + ", within reach " + N(looks[1]?.Reach?.Share ?? double.NaN) + "; " + string.Join(" / ", looks.Select(Show));
                Check(odds >= 1.35 && looks[1]?.Reach != null && looks[1].Reach.Share < 1.05, "a relief whose odds are over 1.2 and whose strength within reach isn't, for the next checks (" + said + ")");
                Check(quiet && looks[0]?.Hours == 1 && looks[1]?.Hours == 2 && Near(looks[1].Share, odds, 0.03), "contract Counting: PullBackOf's share is the higher of the two counts, and its looks are counted by it (" + said + ")");
                Hours(l, 1);
                List<Notice> told = Told("pulled_back");
                Check(on && !Besieges(id), "besiege.pull-back-relief: at the third look he lifts the siege for the relief's odds, though those within reach are too few (" + said + ")");
                Check(told.Count == 1 && SaferNames.Str(told[0], "Reason") == "relief", "contract Messages: and it is told as pulled_back for the relief (" + string.Join(" / ", told.Select(t => SaferNames.Str(t, "Reason") + ": " + t.Text)) + ")");

                // by turns: one look by those within reach, one by the relief's odds, one by those within reach again
                id = Camped(out l, out me, 1000, ("pull_back", 1.2));
                l.Inside[Dale] = (900, 630, 0, 0);
                PartyRow stands = Comes(l, 1500, 10), comes = Comes(l, 700, 9, "relief", "Imrahil", 0);
                var turns = new List<string>();
                on = true;
                for (int i = 0; i < 3; i++)
                {
                    on &= Besieges(id);
                    bool first = i % 2 == 0;   // the other one is far off meanwhile, in sight all the time
                    l.Off(stands, first ? 10 : 50, 90);
                    l.Off(comes, first ? 50 : 9, 0);
                    if (first) { comes.Doing = "Hold"; comes.TargetSettlement = null; } else l.Heads(comes, Dale);
                    Hours(l, 1);
                    turns.Add(Show(SaferPull.Of(me.Id)));
                }
                Check(on && !Besieges(id), "orders.limit-met: one look by those within reach, the next by the relief's odds, the third by those within reach again: three looks running by the higher share of each, and he lifts the siege (" + string.Join(" / ", turns) + (on ? "" : ", lifted too early") + ")");

                // the other way round: he stands still a third of a day off, so the older count knows nothing of him
                id = Camped(out l, out me, 1000, ("pull_back", 1.2));
                Comes(l, 1500, 10);
                Hours(l, 2);
                SaferPull p = SaferPull.Of(me.Id);
                odds = Expr.Number(Asked(id, Runner.WorldFor(Brain.Latest), "fight_odds(at)"));
                on = Besieges(id);
                Hours(l, 1);
                Check(on && !(odds > 0.1) && p?.Hours == 2 && Near(p.Share, 1.5, 0.02) && !Besieges(id), "besiege.pull-back-relief: whichever count gets there first: 1.5 within reach and nothing by the older one lifts it as well (by the older one " + N(odds) + "; " + Show(p) + ")");
            }

            private static string Kept(string book) => (SaferNames.Call(book, "KeepForSave") as JObject)?.ToString();
            private static void Bring(string book, string kept) => SaferNames.Call(book, "AtLoad", kept == null ? null : JObject.Parse(kept));

            /// <summary>The game is saved, left and loaded again with that order in force.</summary>
            private bool Again(int id, Action<JObject> changed = null)
            {
                JObject saved = Runner.Export(id);
                if (saved == null) return false;
                saved = JObject.Parse(saved.ToString());
                changed?.Invoke(saved);
                string sights = Kept("SightBook"), hosts = Kept("HostBook");
                LoadGame();
                Bring("SightBook", sights);
                Bring("HostBook", hosts);
                return Runner.Resume(saved, null) == null && Goes(id);
            }

            private void LimitLoaded()
            {
                foreach (int before in new[] { 1, 2 }) foreach (int loads in new[] { 1, 2 })
                {
                    int id = Camped(out SaferLand l, out PartyRow me, 2000, ("pull_back", 0.75));
                    Comes(l, 2400);
                    Hours(l, before);
                    bool kept = true;
                    for (int i = 0; i < loads; i++) kept &= Again(id);
                    SaferPull p = null;
                    bool on = true;
                    for (int i = before + 1; i < 3; i++) { Hours(l, 1); p = SaferPull.Of(me.Id); on &= Besieges(id) && p?.Hours == i; }
                    Hours(l, 1);
                    Check(kept && on && !Besieges(id), "orders.limit-met: saved and loaded " + (loads == 1 ? "" : "twice ") + "after " + before + " of the three looks: the others go on from there, and he lifts the siege at the third (" + (kept ? "" : "not carried on; ") + Show(p)
                          + (Besieges(id) ? ", still besieging" : "") + ")");
                }
                {
                    int id = Camped(out SaferLand l, out PartyRow me, 2000, ("pull_back", 0.75));
                    PartyRow foe = Comes(l, 2400);
                    Hours(l, 2);
                    bool kept = Again(id);
                    Is(foe, 900);
                    Hours(l, 1);
                    int at0 = SaferPull.Of(me.Id)?.Hours ?? -1;
                    Is(foe, 2400);
                    Hours(l, 2);
                    bool on = Besieges(id);
                    Hours(l, 1);
                    Check(kept && at0 == 0 && on && !Besieges(id), "orders.limit-met: loaded after two looks, and the first hour after the load is under the limit: the count starts anew (" + at0 + (on ? "" : ", lifted too early") + ")");
                    // an order in a save from before: it knows neither option
                    id = Camped(out l, out me, 1000, ("pull_back", 0.75));
                    kept = Again(id, j =>
                    {
                        // the order as the older module wrote it, cut down to what a siege needs: a save keeps the definition it was given with
                        j["def"]["json"] = "{\"tool\":\"besiege\",\"kind\":\"tool\",\"about\":\"x\",\"at\":\"enemy_fort\",\"lords\":true,\"settings\":{\"withdraw_on_relief\":[0,0,10,\"x\"]},\"init\":{\"camp_at\":\"-1\"},\"start\":\"siege\",\"states\":{\"siege\":{\"about\":\"x\",\"do\":\"besiege at\","
                                           + "\"when\":[{\"if\":\"ours(at)\",\"go\":\"over\"},{\"if\":\"besieging and camp_at < 0\",\"go\":\"siege\",\"set\":{\"camp_at\":\"now\"}}]},\"over\":{\"about\":\"x\",\"end\":\"free\"}}}";
                        j["state"] = "siege";
                        foreach (string part in new[] { "settings", "order.settings", "memory" })
                            if (j.SelectToken(part) is JObject o) foreach (JProperty x in o.Properties().Where(x => x.Name.StartsWith("pull_") || x.Name == "near_hours" || x.Name == "food_home").ToList()) x.Remove();
                    });
                    Comes(l, 9000);
                    Hours(l, 6);
                    Check(kept && Besieges(id) && SaferPull.Of(me.Id) == null, "besiege.pull-back: a siege order in a save from before, without the option, has no limit (" + Show(SaferPull.Of(me.Id)) + ")");
                }
            }

            private void LimitWhichOrders()
            {
                Load();
                SaferLand l = Dale_(out PartyRow steady, out PartyRow he);
                PartyRow me = l.Parties.First(p => p.Id == "p_me");
                Is(he, 9000);
                Decide(l);
                Check(SaferPull.Of(me.Id) == null && SaferPull.Of("p_nobody") == null, "contract Counting: a lord without an order has no limit, nor has one who doesn't exist");
                int hold = Give(l, me, "hold", null);
                Hours(l, 4);
                Check(SaferPull.Of(me.Id) == null, "contract Counting: nor has one with an order that knows none (" + Goes(hold) + ")");

                // on his way, and while his camp doesn't stand, the limit keeps him from nothing
                Load();
                l = Land();
                l.Inside[Dale] = (10, 7, 0, 0);
                me = l.Off(l.Ours("me", "Grishnakh", 1000), 9, 180);
                Comes(l, 5000, 14, angle: 0);
                Decide(l);
                int id = Give(l, me, "besiege", Dale, ("pull_back", 0.75));
                bool marches = true, none = true;
                for (int i = 0; i < 8; i++)
                {
                    marches &= Goes(id) && Last(id).Verb != "enter";
                    SaferPull p = SaferPull.Of(me.Id);
                    none &= p == null || p.Hours == 0;
                    me.X += 3.6f;
                    Hours(l, 1);
                }
                me.X = SaferLand.DaleX - 3;
                for (int i = 0; i < 4 && !Besieges(id); i++) Hours(l, 1);
                bool lays = Besieges(id);
                Check(marches && lays, "besiege.pulls-back: five times our strength within reach all the while: it never keeps him from laying the siege (" + (marches ? "" : "turned aside on the way; ") + Last(id).Verb + ")");
                Check(none, "contract Counting: and while he is on his way no limit counts");
                l.Camp(Dale, me);
                Hours(l, 1);
                bool still = Besieges(id);
                Hours(l, 1);
                still &= Besieges(id);
                for (int i = 0; i < 4 && Besieges(id); i++) Hours(l, 1);
                Check(still && !Besieges(id), "besiege.pulls-back: once his camp stands it takes three looks, and then he lifts it (" + (still ? "" : "lifted before the third; ") + (Besieges(id) ? "still besieging" : "lifted") + ")");

                // two lords of one camp, each by his own limit
                id = Camped(out l, out me, 1000, ("pull_back", 0.75));
                PartyRow other = l.Ours("other", "Radbug", 1000, SaferLand.DaleX - 2, SaferLand.DaleY + 1);
                l.Camp(Dale, me, other);
                Decide(l);
                int second = Give(l, other, "besiege", Dale, ("pull_back", 3));
                Hours(l, 3);
                Comes(l, 2400);
                Hours(l, 2);
                SaferPull a = SaferPull.Of(me.Id), b = SaferPull.Of(other.Id);
                Check(a != null && b != null && Near(a.Limit, 0.75, 1e-6) && Near(b.Limit, 3, 1e-6) && a.Hours == 2 && b.Hours == 0 && Near(a.Share, 1.2, 0.02) && Near(b.Share, 1.2, 0.02),
                      "contract Counting: two lords of one camp see the same share, each against his own limit (" + Show(a) + " / " + Show(b) + ")");
                Hours(l, 1);
                Check(!Besieges(id) && Goes(second) && Last(second).Verb != "enter", "besiege.pulls-back: the one whose limit is met leaves, the other stays (" + Last(id).Verb + ", " + Last(second).Verb + ")");

                // a gathering
                Load();
                l = Gathering(out me, out PartyRow named, 20);
                Decide(l);
                id = Give(l, me, "gather", Home, new[] { named.Id }, ("pull_back", 0.75));
                Runner.All().First(x => x.Id == id).Order.Then = JObject.Parse("{\"do\":\"goto\",\"at\":\"town_home\"}");
                Hours(l, 3);
                SaferPull before = SaferPull.Of(me.Id);
                PartyRow foe = l.Off(l.Enemy("he", "Faramir", 2000), 10, 90, SaferLand.HomeX, SaferLand.HomeY);
                Hours(l, 1);
                SaferPull g1 = SaferPull.Of(me.Id);
                Hours(l, 1);
                SaferPull g2 = SaferPull.Of(me.Id);
                bool goesOn = Goes(id);
                Hours(l, 1);
                List<Notice> off = Told("gather_broken_off");
                Check(before != null && before.Hours == 0 && g1?.Hours == 1 && g2?.Hours == 2 && g1.Place == Home && Near(g1.Share, 2000 / 1611.0, 0.02) && goesOn && !Goes(id),
                      "orders.limit-met: a gathering's limit is held against its meeting place the same way: it is broken off at the third look (" + Show(before) + " / " + Show(g1) + " / " + Show(g2) + (goesOn ? "" : ", too early") + (Goes(id) ? ", goes on" : "") + ")");
                Hours(l, 1);
                List<string> went = _thens.Where(x => x.Key == id).Select(x => (string)x.Value["do"] + " " + (string)x.Value["at"]).ToList();
                Check(went.Count == 1 && went[0].StartsWith("defend "), "orders.goes-home: broken off, its leader goes on guard at a holding of ours, and the next order he carried doesn't start (" + string.Join(", ", went) + ")");
                Check(off.Count == 1 && off[0].Party == me.Id && off[0].Place == Home, "contract Messages: and it is told as gather_broken_off (" + off.Count + ")");

                // while none of a gathering could be at its meeting place within the hours, its limit waits
                Load();
                l = Gathering(out me, out named, 40);
                l.Off(me, 34, 180, SaferLand.HomeX, SaferLand.HomeY);
                l.Off(l.Enemy("he", "Faramir", 1500), 10, 90, SaferLand.HomeX, SaferLand.HomeY);
                Decide(l);
                id = Give(l, me, "gather", Home, new[] { named.Id }, ("pull_back", 0.75));
                bool waits = true;
                for (int i = 0; i < 6; i++) { Hours(l, 1); SaferPull p = SaferPull.Of(me.Id); waits &= Goes(id) && (p == null || p.Hours == 0); }
                l.Off(me, 18, 180, SaferLand.HomeX, SaferLand.HomeY);
                Hours(l, 1);
                SaferPull w1 = SaferPull.Of(me.Id);
                Hours(l, 1);
                bool goes = Goes(id);
                Hours(l, 1);
                Check(waits, "orders.limit-met: a gathering whose leader is 34 hours from its meeting place and whose lord is 40, with an enemy ten hours from it: its limit waits, neither counted nor met, for six hours" + (Goes(id) || goes ? "" : " (over)"));
                Check(w1?.Hours == 1 && goes && !Goes(id), "orders.limit-met: and from the hour in which its leader could be there it is counted from the first look on, and broken off at the third (" + Show(w1) + ")");

                // a relief that is too weak: its limit is only what it would be held back by, so the looks go on being counted
                Load();
                l = Land();
                PartyRow sieger = l.Enemy("sieger", "Elladan", 1013, SaferLand.HomeX + 1, SaferLand.HomeY);
                l.Camp(Home, sieger);
                me = l.Off(l.Ours("me", "Grishnakh", 413), 6, 90, SaferLand.HomeX, SaferLand.HomeY);
                Decide(l);
                id = Give(l, me, "relieve", Home, ("pull_back", 1));
                string looks = "";
                SaferPull r = null;
                for (int i = 0; i < 5; i++) { Hours(l, 1); r = SaferPull.Of(me.Id); looks += (r?.Hours ?? -1) + " "; }
                int[] run = looks.Trim().Split(' ').Select(int.Parse).ToArray();
                Check(r != null && r.Place == Home && Near(r.Reach.Strength, 1013, 1) && r.Reach.Who.Count == 1 && run[0] >= 1 && run.Zip(run.Skip(1), (x, y) => y == x + 1).All(x => x) && Goes(id),
                      "relieve.pull-back: for a relief those within reach are the siege camp too, and look after look is counted while it waits (" + looks + "; " + r?.Reach + ")");
            }

            private void LimitNearHours()
            {
                foreach (var (near, away, bound, counts) in new[] { (0.0, 6.0, false, false), (0.0, 60.0, true, true), (12.0, 10.0, false, true), (12.0, 14.5, false, false), (24.0, 60.0, false, false), (72.0, 60.0, false, true), (-1.0, 22.0, false, true), (-1.0, 26.5, false, false) })
                {
                    int id = Camped(out SaferLand l, out PartyRow me, 1000, near < 0 ? S(("pull_back", 0.75)) : S(("pull_back", 0.75), ("near_hours", near)));
                    PartyRow foe = Comes(l, 1500, away);
                    foe.Doing = "PatrolAroundPoint";
                    if (bound) l.Heads(foe, Dale);
                    Hours(l, 1);
                    SaferPull p = SaferPull.Of(me.Id);
                    // the older count takes in whoever heads for the place, so only what is within reach is looked at here
                    Check(p != null && (p.Reach.Lords == 1) == counts && (bound || p.Hours == (counts ? 1 : 0)), "orders.reach-march: " + (near < 0 ? "without near_hours" : "with near_hours " + N(near)) + ", an enemy " + N(away) + " hours away" + (bound ? " on his way here" : "")
                          + (counts ? " counts" : " doesn't count") + " for the limit (" + Show(p) + "; " + p?.Reach + ")");
                }
            }

            // ---------- hosts ----------

            /// <summary>So many lords, each so strong, on a ring round a point.</summary>
            private static List<PartyRow> Ring(SaferLand l, string id, int n, double each, double x, double y, double radius = 0, string faction = "player_k")
            {
                var made = new List<PartyRow>();
                for (int i = 0; i < n; i++)
                    made.Add(l.Put(id + i, SaferLand.Names[(id[0] * 7 + i) % SaferLand.Names.Length] + " of " + id.ToUpperInvariant(), faction, each, x + radius * Math.Cos(2 * Math.PI * i / n), y + radius * Math.Sin(2 * Math.PI * i / n)));
                return made;
            }

            private static void Note(SaferLand l) => SaferNames.Call("HostBook", "Note", l.Look());
            private static List<SaferHost> Hosts(SaferLand l) => SaferHost.Of(l.Look());
            private static List<string> Lines(World w) => ((IEnumerable)SaferNames.Call("Hosts", "Lines", w)).Cast<string>().ToList();
            private static string Ids(IEnumerable<PartyRow> p) => string.Join(" ", p.Select(x => x.Id).OrderBy(x => x, StringComparer.Ordinal));
            private static string Say(IEnumerable<SaferHost> h) => h.Any() ? string.Join(" | ", h.Select(x => x.ToString() + " (" + x.Set + ")")) : "no host";

            /// <summary>Exactly these groups, the strongest first, each with its lords, men and strength.</summary>
            private static bool Are(List<SaferHost> hosts, params List<PartyRow>[] groups) =>
                hosts.Count == groups.Length && hosts.Zip(groups, (h, g) => h.Set == Ids(g) && Near(h.Strength, g.Sum(p => (double)p.Strength), 1) && h.Men == g.Sum(p => p.Men)).All(x => x);

            private void HostsWho()
            {
                void Case(string entry, string what, Func<SaferLand, List<PartyRow>[]> so)
                {
                    SaferLand l = Land();
                    List<PartyRow>[] due = so(l);
                    List<SaferHost> h = Hosts(l);
                    Check(Are(h, due), entry + ": " + what + (due.Length == 0 ? ": no host" : due.Length == 1 ? ": one host of " + due[0].Count : ": " + due.Length + " hosts, the strongest first") + " (" + Say(h) + ")");
                    l.Parties.Reverse();
                    List<SaferHost> turned = Hosts(l);
                    if (!Are(turned, due)) Check(false, entry + ": " + what + ": in whatever order they stand in the picture (" + Say(turned) + ")");
                }
                List<PartyRow>[] G(params List<PartyRow>[] g) => g;

                Case("reports.host", "five lords of 400 on a ring of 4", l => G(Ring(l, "a", 5, 400, 1300, 1200, 4)));
                Case("reports.host-near", "four lords 9 from a fifth", l => G(Ring(l, "a", 1, 400, 1300, 1200).Concat(Ring(l, "b", 4, 400, 1300, 1200, 9)).ToList()));
                Case("reports.host-near", "four lords 11 from a fifth, 15 from each other", l => { Ring(l, "a", 1, 900, 1300, 1200); Ring(l, "b", 4, 900, 1300, 1200, 11); return G(); });
                Case("reports.host-near", "five on a ring of 9 with nobody in the middle: each has only himself within 10", l => { Ring(l, "a", 5, 900, 1300, 1200, 9); return G(); });
                Case("reports.host", "three of the Kingdom and three Elves", l => G(Ring(l, "a", 3, 400, 1300, 1200, 3).Concat(Ring(l, "b", 3, 300, 1300, 1200, 2, "elves")).ToList()));
                Case("reports.host", "six lords inside Fornost", l => { List<PartyRow> g = Ring(l, "a", 6, 400, 1200, 1500); foreach (PartyRow p in g) p.InSettlement = "castle_north"; return G(g); });
                Case("reports.host", "six lords last seen five hours ago besieging Erebor", l =>
                {
                    List<PartyRow> g = Ring(l, "a", 6, 400, 1200, 401, 1);
                    l.Camp("castle_dwarf", g[0], g.Skip(1).ToArray());
                    l.Pass(5);
                    foreach (PartyRow p in g) l.Hidden.Add(p.Id);
                    return G();
                });
                Case("reports.host", "seven lords who besiege Erebor", l => { List<PartyRow> g = Ring(l, "a", 7, 400, 1200, 401, 1); l.Camp("castle_dwarf", g[0], g.Skip(1).ToArray()); return G(); });
                Case("reports.host", "an army of seven that besieges Erebor", l => { PartyRow p = l.Enemy("a", "Theoden", 500, 1200, 401); l.Army(p, 400, 400, 400, 400, 400, 400); l.Camp("castle_dwarf", p); return G(); });
                Case("reports.host", "five lords beside a siege camp of three", l =>
                {
                    List<PartyRow> camp = Ring(l, "c", 3, 700, 1200, 401, 1);
                    l.Camp("castle_dwarf", camp[0], camp.Skip(1).ToArray());
                    return G(Ring(l, "a", 5, 400, 1204, 401, 2));
                });
                Case("reports.host", "an army of five, with each of its lords", l => { PartyRow p = l.Enemy("a", "Theoden", 500, 1300, 1200); return G(l.Army(p, 400, 300, 200, 250).Concat(new[] { p }).ToList()); });
                Case("reports.host", "an army of three and two lords beside it", l =>
                {
                    PartyRow p = l.Enemy("a", "Theoden", 700, 1300, 1200);
                    return G(l.Army(p, 400, 300).Concat(new[] { p }).Concat(Ring(l, "b", 2, 350, 1300, 1200, 5)).ToList());
                });
                Case("reports.host", "four lords, and a fifth nobody of us sees", l => { Ring(l, "a", 4, 900, 1300, 1200, 3); l.Hidden.Add(l.Enemy("x", "Aragorn", 900, 1300, 1200).Id); return G(); });
                Case("reports.host", "five lords, and a sixth nobody of us sees", l => { l.Hidden.Add(l.Enemy("x", "Aragorn", 900, 1300, 1200).Id); return G(Ring(l, "a", 5, 500, 1300, 1200, 3)); });
                Case("reports.host", "four lords and three of the Dwarves, at peace with us", l => { Ring(l, "a", 4, 900, 1300, 1200, 3); Ring(l, "b", 3, 900, 1300, 1200, 3, "dwarves"); return G(); });
                Case("reports.host", "six lords of my ally's", l => { Ring(l, "a", 6, 900, 1300, 1200, 3, "dg"); return G(); });
                Case("reports.host", "four lords with bandits, caravans, villagers and garrisons", l =>
                {
                    Ring(l, "a", 4, 900, 1300, 1200, 3);
                    string[] kinds = { "bandit", "caravan", "villager", "garrison", "militia", "other" };
                    foreach (string k in kinds) l.Enemy(k, "the " + k, 500, 1300, 1200).Kind = k;
                    return G();
                });
                // columns 8 apart, three lords in each: round the third column stand the last three, 5,100 strong, round the second the first three, 3,600
                List<PartyRow> Columns(SaferLand l, int first) =>
                    new[] { (3, 0, 500.0), (3, 1, 400.0), (3, 2, 800.0) }.SelectMany(c => Ring(l, "c" + c.Item2, c.Item1, c.Item3, 1300 + 8 * (c.Item2 + 1), 1200, 0.5)).ToList();
                Case("reports.host", "four columns of lords, each within reach of the next: he with the most strength round him makes the host, and the three left over are too few", l => { Ring(l, "z", 3, 300, 1300, 1200, 0.5); return G(Columns(l, 0)); });
                Case("reports.host", "the same with six in the first column: the next host is made out of those who are left", l => { List<PartyRow> z = Ring(l, "z", 6, 320, 1300, 1200, 0.5); return G(Columns(l, 0), z); });
                // seen earlier: where they were last seen, as long as for the enemies within reach
                foreach (var (ago, stands) in new[] { (5.0, true), (23.0, true), (25.0, false) })
                    Case(stands ? "reports.host" : "orders.reach-seen", "six lords last seen together " + N(ago) + " hours ago, scattered since", l =>
                    {
                        List<PartyRow> g = Ring(l, "a", 6, 400, 1300, 1200, 4);
                        l.Pass(ago);
                        foreach (PartyRow p in g) { l.Hidden.Add(p.Id); p.X += 60 * g.IndexOf(p); }
                        return stands ? G(g) : G();
                    });
                Case("reports.host", "five lords, two of them in a battle", l =>
                {
                    List<PartyRow> g = Ring(l, "a", 5, 400, 1300, 1200, 3);
                    l.Fight("field", new[] { g[1], g[2] }, new[] { l.Put("foe", "Thorin", "dwarves", 500, 1300, 1200) });
                    return G(g);
                });
                Case("reports.host", "six lords shut in by a siege of the Dwarves", l =>
                {
                    List<PartyRow> g = Ring(l, "a", 6, 400, 1200, 1500);
                    foreach (PartyRow p in g) p.InSettlement = "castle_north";
                    l.Camp("castle_north", l.Put("foe", "Thorin", "dwarves", 500, 1200, 1500));
                    return G(g);
                });
                Case("reports.host", "four lords, 8,000 strong together, who are none, and five weaker ones elsewhere, who are one", l => { Ring(l, "z", 4, 2000, 1300, 1200, 3); return G(Ring(l, "a", 5, 400, 1400, 1200, 3)); });
                Case("reports.host", "four in sight and one last seen among them ten hours ago", l =>
                {
                    List<PartyRow> g = Ring(l, "a", 5, 400, 1300, 1200, 4);
                    l.Pass(10);
                    l.Hidden.Add(g[2].Id);
                    g[2].X = 100;
                    return G(g);
                });

                // what the host says of itself
                SaferLand s = Land();
                List<PartyRow> men = Ring(s, "a", 3, 700, 1204, 1494, 2), elves = Ring(s, "b", 2, 450, 1204, 1494, 1, "elves");
                foreach (PartyRow p in men.Concat(elves)) s.Heads(p, "castle_elf");
                SaferHost host = Hosts(s).SingleOrDefault();
                Check(host != null && host.Realms.OrderBy(x => x).SequenceEqual(new[] { "elves", "player_k" }), "contract Counting: the host names both realms its lords are of (" + (host == null ? "no host" : string.Join(", ", host.Realms)) + ")");
                Check(host?.Place == "castle_north" && Math.Sqrt((host.X - 1204) * (host.X - 1204) + (host.Y - 1494) * (host.Y - 1494)) <= 3, "contract Counting: and the place nearest to it, Fornost, and where it stands (" + host?.Place + ", " + N(host?.X ?? 0) + ", " + N(host?.Y ?? 0) + ")");
                Check(Names(host?.Doing, "Caras Galadhon") || Names(host?.Doing, "castle_elf"), "contract Counting: and what it does: all march to Caras Galadhon (" + host?.Doing + ")");
                foreach (PartyRow p in s.Parties) { p.X += 28; p.Y -= 12; }
                host = Hosts(s).SingleOrDefault();
                Check(host?.Place == "village_north", "contract Counting: a village may be the nearest place, as Bree is now (" + host?.Place + ")");
            }

            private void HostsLimits()
            {
                foreach (var (n, each, extra, stands, what) in new[]
                {
                    (5, 300.0, 0.0, true, "five lords, 1,500 strong together, exactly at both limits"), (4, 300.0, 299.0, false, "five lords, 1,499 strong together"), (4, 2000.0, 0.0, false, "four lords, 8,000 strong together"),
                    (5, 2000.0, 0.0, true, "five lords, 10,000 strong together"), (20, 70.0, 0.0, false, "twenty lords, 1,400 strong together"), (20, 80.0, 0.0, true, "twenty lords, 1,600 strong together")
                })
                {
                    SaferLand l = Land();
                    List<PartyRow> g = Ring(l, "a", n, each, 1300, 1200, 3);
                    if (extra > 0) g.Add(l.Enemy("x", "Ecthelion", extra, 1300, 1200));
                    List<SaferHost> h = Hosts(l);
                    Check(stands ? Are(h, g) : h.Count == 0, (n == 4 && extra == 0 ? "reports.host-lords" : "reports.host-strength") + ": " + what + (stands ? " are a host" : " are none") + " (" + Say(h) + ")");
                }
            }

            /// <summary>
            /// The hosts of a world by my own count, from reports.host: of all lords one might be, round whom stand enough lords strong enough, he with the most strength round him is taken with all of them, then the
            /// next out of those who are left.
            /// </summary>
            private static List<List<PartyRow>> HostsOf(List<PartyRow> lords)
            {
                var left = lords.ToList();
                var made = new List<List<PartyRow>>();
                while (true)
                {
                    var rounds = left.Select(c => new { Of = c, All = left.Where(p => (p.X - c.X) * (p.X - c.X) + (p.Y - c.Y) * (p.Y - c.Y) <= 100).ToList() })
                                     .Select(x => new { x.Of, x.All, Sum = x.All.Sum(p => (double)p.Strength) }).Where(x => x.All.Count >= 5 && x.Sum >= 1500).ToList();
                    if (rounds.Count == 0) break;
                    var best = rounds.OrderByDescending(x => x.Sum).First();
                    made.Add(best.All);
                    foreach (PartyRow p in best.All) left.Remove(p);
                }
                return made.OrderByDescending(g => g.Sum(p => (double)p.Strength)).ToList();
            }

            private void HostsByChance()
            {
                var rnd = new Random(77);
                int worlds = 0, open = 0, wrong = 0, hosts = 0;
                var said = new List<string>();
                while (worlds < 300 && open < 6000)
                {
                    SaferLand l = Land();
                    var may = new List<PartyRow>();
                    int next = 0;
                    var gone = new List<PartyRow>();
                    for (int c = 0, n = 2 + rnd.Next(7); c < n; c++)
                    {
                        double cx = 1300 + 260 * rnd.NextDouble(), cy = 1100 + 260 * rnd.NextDouble(), wide = 3 + 13 * rnd.NextDouble();
                        for (int i = 0, m = 1 + rnd.Next(10); i < m; i++)
                        {
                            double a = 2 * Math.PI * rnd.NextDouble(), d = wide * Math.Sqrt(rnd.NextDouble());
                            PartyRow p = l.Enemy("h" + next, SaferLand.Names[next % SaferLand.Names.Length] + " " + next, 60 + rnd.Next(700), cx + d * Math.Cos(a), cy + d * Math.Sin(a), rnd.Next(3) == 0 ? "elves" : "player_k");
                            next++;
                            int kind = rnd.Next(16);
                            if (kind == 0) { p.Faction = "dwarves"; continue; }
                            if (kind == 1) { l.Hidden.Add(p.Id); gone.Add(p); continue; }
                            if (kind == 2) { l.Fort("f" + next, "Fort " + next, "dwarves", p.X, p.Y); l.Camp("f" + next, p); continue; }
                            if (kind == 3) { l.Fort("f" + next, "Fort " + next, p.Faction, p.X, p.Y); p.InSettlement = "f" + next; }
                            if (kind == 7) l.Fight(p, l.Put("w" + next, "Dwarf " + next, "dwarves", 300, p.X, p.Y));
                            if (kind == 8) { l.Fort("f" + next, "Fort " + next, p.Faction, p.X, p.Y); p.InSettlement = "f" + next; l.Camp("f" + next, l.Put("w" + next, "Dwarf " + next, "dwarves", 300, p.X, p.Y)); }
                            may.Add(p);
                            if (kind == 4 || kind == 5) may.AddRange(l.Army(p, 100 + rnd.Next(500), 100 + rnd.Next(500)));
                            if (kind == 6) gone.Add(p);
                        }
                    }
                    // some were seen earlier, as many hours ago as still count, and stand elsewhere by now
                    l.Pass(1 + rnd.Next(22));
                    List<PartyRow> stood = may.Select(SaferLand.Copy).ToList();
                    foreach (PartyRow p in gone.Where(p => !l.Hidden.Contains(p.Id))) { l.Hidden.Add(p.Id); p.X += 40; }
                    // on the edge of a distance or of the strength: another world
                    bool edge = false;
                    for (int i = 0; i < stood.Count && !edge; i++)
                        for (int j = i + 1; j < stood.Count && !edge; j++) { double d = Math.Sqrt((stood[i].X - stood[j].X) * (stood[i].X - stood[j].X) + (stood[i].Y - stood[j].Y) * (stood[i].Y - stood[j].Y)); edge = d > 9.9 && d < 10.1; }
                    List<List<PartyRow>> due = HostsOf(stood);
                    string Show_(List<List<PartyRow>> g) => string.Join(" | ", g.Select(x => N(x.Sum(p => (double)p.Strength)) + ": " + Ids(x)));
                    for (int i = 1; i < due.Count; i++) edge |= due[i - 1].Sum(p => p.Strength) - due[i].Sum(p => p.Strength) < 1;
                    foreach (PartyRow c in stood) { double sum = stood.Where(p => (p.X - c.X) * (p.X - c.X) + (p.Y - c.Y) * (p.Y - c.Y) <= 100).Sum(p => (double)p.Strength); edge |= Math.Abs(sum - 1500) < 3; }
                    if (edge) { open++; continue; }
                    worlds++;
                    hosts += due.Count;
                    List<SaferHost> h = Hosts(l);
                    if (Are(h, due.ToArray())) continue;
                    wrong++;
                    if (said.Count < 2) said.Add("due " + Show_(due) + "; found " + string.Join(" | ", h.Select(x => N(x.Strength) + ": " + x.Set)));
                }
                Check(worlds == 300, "the worlds where a distance or a strength is too close to its limit were left out, and 300 others found (" + worlds + " kept, " + open + " left out)");
                Check(wrong == 0, "reports.host: 300 worlds by chance with " + hosts + " hosts: who is in each, how strong, and which first, as I count them (" + wrong + " wrong" + (said.Count == 0 ? "" : ": " + string.Join(" || ", said)) + ")");
            }

            private void HostsHowFar()
            {
                // the strongest of the six is slow, the others quick: the host's hours are his
                SaferLand l = Land();
                List<PartyRow> g = Ring(l, "a", 5, 400, 1200, 900);
                foreach (PartyRow p in g) p.Speed = 6;
                PartyRow strongest = l.Enemy("s", "Theoden", 900, 1200, 900);
                strongest.Speed = 2.5f;
                PartyRow me = l.Ours("me", "Grishnakh", 1000, SaferLand.DaleX, SaferLand.DaleY);
                l.Camp(Dale, me);
                SaferHost h = Hosts(l).SingleOrDefault();
                double home = l.HoursTo(strongest, SaferLand.HomeX, SaferLand.HomeY), camp = l.HoursTo(strongest, me.X, me.Y);
                Check(h?.OurPlace == Home && Near(h.OurPlaceHours, home, 1), "reports.host-far: the host's strongest lord is slow, and its hours to Gundabad, the first place of ours it could reach, are his: " + N(home) + " (" + h?.OurPlace + ", " + N(h?.OurPlaceHours ?? 0) + ")");
                Check(h?.OurCamp == me.Id && Near(h.OurCampHours, camp, 1), "contract Counting: our nearest siege camp is Grishnakh's before Dale, " + N(camp) + " hours (" + h?.OurCamp + ", " + N(h?.OurCampHours ?? 0) + ")");
                // two camps: the nearer one; and an ally's isn't ours
                PartyRow second = l.Ours("second", "Radbug", 500, 1200, 850);
                l.Fort("mid", "Tharbad", "player_k", 1200, 849);
                l.Camp("mid", second);
                l.Camp("castle_dwarf", l.Put("ally", "Khamul", "dg", 500, 1200, 401));
                h = Hosts(l).SingleOrDefault();
                Check(h?.OurCamp == second.Id, "contract Counting: of two camps of ours the nearer one is named (" + h?.OurCamp + ")");
                l.NoCamp(Dale);
                l.NoCamp("mid");
                l.Fort("nearest", "Esgaroth", "player_k", 1200, 901);
                l.Camp("nearest", l.Parties.First(p => p.Id == "p_ally"));
                h = Hosts(l).SingleOrDefault();
                Check(h != null && h.OurCamp == null && double.IsNaN(h.OurCampHours), "contract Counting: with no camp and no army of ours there is none, though lords of ours are about and an ally besieges next to it (" + h?.OurCamp + ", " + N(h?.OurCampHours ?? 0) + ")");
                l.Army(second, 300, 300);
                h = Hosts(l).SingleOrDefault();
                Check(h?.OurCamp == second.Id && Near(h.OurCampHours, l.HoursTo(strongest, second.X, second.Y), 1), "contract Counting: an army of ours counts there as well (" + h?.OurCamp + ", " + N(h?.OurCampHours ?? 0) + ")");
                // the first place it could reach is the nearest in hours: here Goblin Town
                foreach (PartyRow p in g.Concat(new[] { strongest })) { p.X = 900; p.Y = 940; }
                h = Hosts(l).SingleOrDefault();
                Check(h?.OurPlace == "town_home" && Near(h.OurPlaceHours, l.HoursTo(strongest, 940, 1000), 1), "reports.host-far: from the west Goblin Town is the first (" + h?.OurPlace + ", " + N(h?.OurPlaceHours ?? 0) + ")");
            }

            private void HostsNearPlace()
            {
                SaferLand l = Land();
                List<PartyRow> near = Ring(l, "a", 6, 400, 0, 0), far = Ring(l, "b", 6, 900, 0, 0);
                foreach (PartyRow p in near) l.Off(p, 30, 60, SaferLand.HomeX, SaferLand.HomeY);
                foreach (PartyRow p in far) l.Off(p, 60, 20, SaferLand.HomeX, SaferLand.HomeY);
                SaferHost Near_(double hours) => SaferHost.From(SaferNames.Call(l.Look(), "HostNear", Home, hours));
                SaferHost none = Near_(20), one = Near_(48), both = Near_(72);
                Check(none == null, "contract Counting: no host could be at Gundabad within 20 hours (" + none + ")");
                Check(one?.Set == Ids(near), "contract Counting: within 48 hours the one that is 30 away, though another is stronger (" + one + ")");
                Check(both?.Set == Ids(far), "contract Counting: within 72 hours both could, and the stronger one is given (" + both + ")");
                l.Parties.RemoveAll(p => far.Contains(p) || near.IndexOf(p) >= 4);
                Check(Near_(72) == null, "contract Counting: four lords near it are no host");
            }

            private void HostsTheSame()
            {
                Load();
                SaferNames.Call("HostBook", "Reset");
                SaferLand l = Land(0);
                List<PartyRow> a = Ring(l, "a", 6, 500, 1300, 1200), b = Ring(l, "b", 6, 400, 1500, 1200);
                void Goes_(IEnumerable<PartyRow> g, double x, double y) { foreach (PartyRow p in g) { p.X = (float)x; p.Y = (float)y; } }
                List<SaferHost> Hour() { l.Pass(); Note(l); return Hosts(l); }
                int Of(List<SaferHost> h, PartyRow with) => h.FirstOrDefault(x => x.Lords.Contains(with.Id))?.Id ?? -1;
                Note(l);
                List<SaferHost> now = Hosts(l);
                int ia = Of(now, a[0]), ib = Of(now, b[0]);
                Check(now.Count == 2 && ia != ib, "contract Counting: two hosts have two numbers (" + Say(now) + ")");
                bool same = true;
                for (int i = 1; i <= 10; i++) { Goes_(a, 1300 + 8 * i, 1200); Goes_(b, 1500, 1200 - 8 * i); now = Hour(); same &= Of(now, a[0]) == ia && Of(now, b[0]) == ib; }
                Check(same, "contract Counting: ten hours on the march, and each host keeps its number (" + Say(now) + ")");
                Is(b[0], 3000);
                now = Hour();
                Check(Of(now, a[0]) == ia && Of(now, b[0]) == ib && now[0].Id == ib, "contract Counting: one grows stronger than the other: they change places, not numbers (" + Say(now) + ")");
                // they change places on the map in one hour: the lords make the host, not where it stands
                float ax = a[0].X, ay = a[0].Y;
                Goes_(a, b[0].X, b[0].Y);
                Goes_(b, ax, ay);
                now = Hour();
                Check(Of(now, a[0]) == ia && Of(now, b[0]) == ib, "contract Counting: each stands where the other stood: the numbers go with the lords (" + Say(now) + ")");
                // two of six leave, two new ones come
                Goes_(a.Take(2), 2500, 1700);
                List<PartyRow> fresh = Ring(l, "n", 2, 500, a[2].X, a[2].Y);
                now = Hour();
                Check(now.Count == 2 && Of(now, a[2]) == ia && Of(now, fresh[0]) == ia, "contract Counting: two of its six lords leave and two others come: it is the same host (" + Say(now) + ")");
                // it splits: seven stay, five go
                foreach (PartyRow p in fresh.Concat(a)) { p.X = 1700; p.Y = 1300; }
                a.AddRange(fresh);
                a.AddRange(Ring(l, "m", 4, 500, 1700, 1300));
                now = Hour();
                bool whole = now.Count == 2 && Of(now, a[2]) == ia && now.First(h => h.Id == ia).Lords.Count == 12;
                List<PartyRow> stay = a.Take(7).ToList(), go = a.Skip(7).ToList();
                Goes_(go, 1700, 1400);
                now = Hour();
                int split = Of(now, go[0]);
                Check(whole && now.Count == 3 && Of(now, stay[0]) == ia && split != ia && split != ib && split != -1, "contract Counting: twelve lords split into seven and five: the seven are the host they were, the five a new one (" + Say(now) + ")");
                // the two larger ones become one
                Goes_(b, stay[0].X, stay[0].Y);
                now = Hour();
                int one = Of(now, b[0]);
                Check(now.Count == 2 && one == Of(now, stay[0]) && (one == ia || one == ib) && Of(now, go[0]) == split, "contract Counting: two hosts become one: it goes on under the number of one of them, and the third keeps its own (" + Say(now) + ")");
                now = Hour();
                Check(Of(now, b[0]) == one, "contract Counting: and keeps it the hour after (" + Say(now) + ")");
                // it dissolves and comes back
                for (int i = 0; i < stay.Count; i++) stay[i].X += 30 * (i + 1);
                for (int i = 0; i < b.Count; i++) b[i].Y -= 30 * (i + 1);
                now = Hour();
                bool gone = now.Count == 1 && now[0].Id == split;
                now = Hour();
                Goes_(stay.Concat(b), 1700, 1300);
                now = Hour();
                Check(gone && now.Count == 2 && now.Select(h => h.Id).Distinct().Count() == 2 && Of(now, go[0]) == split, "contract Counting: a host that dissolved and came back has a number no other has (" + Say(now) + ")");
                // all at once, by chance: numbers never doubled
                var rnd = new Random(5);
                bool twice = false;
                for (int i = 0; i < 60; i++)
                {
                    foreach (PartyRow p in l.Parties) if (rnd.Next(3) == 0) { int c = rnd.Next(4); p.X = 1300 + 100 * c; p.Y = 1200; }
                    now = Hour();
                    twice |= now.Select(h => h.Id).Distinct().Count() != now.Count;
                }
                Check(!twice, "contract Counting: lords go to and fro between four hosts for 60 hours: no two hosts ever have one number");
            }

            // ---------- how a host has grown, and the book it is kept in ----------

            private static void NoBook() => SaferNames.Call("HostBook", "Reset");
            private static JObject KeptBook() => SaferNames.Call("HostBook", "KeepForSave") as JObject;
            private static void LoadBook(JObject kept) => SaferNames.Call("HostBook", "AtLoad", kept);

            /// <summary>Six lords stand together, and every hour of the land each of them is one stronger: 1,800 at the land's first hour, then 6 more an hour.</summary>
            private static double Growing(SaferLand l, List<PartyRow> g, double from, double each = 300)
            {
                foreach (PartyRow p in g) Is(p, each + l.Hour - from);
                return g.Count * (each + l.Hour - from);
            }

            private void HostsGrowth()
            {
                Load();
                NoBook();
                SaferLand l = Land(0);
                double first = l.Hour;
                List<PartyRow> g = Ring(l, "a", 6, 300, 1300, 1200, 2);
                string wrong = null, sampled = null;
                bool unknown = false;
                for (int h = 0; h <= 110; h++)
                {
                    Growing(l, g, first);
                    Note(l);
                    SaferHost x = Hosts(l).SingleOrDefault();
                    if (h == 0) unknown = x != null && double.IsNaN(x.Before) && double.IsNaN(x.HoursBefore);
                    else if (x == null || !(x.HoursBefore > 0) || x.HoursBefore > 48.01 || x.HoursBefore < Math.Min(h, 42) - 0.01 || !Near(x.Before, 6 * (300 + h - x.HoursBefore), 1)) wrong = wrong ?? "after " + h + " hours: " + (x?.ToString() ?? "no host");
                    else if (Math.Abs((h - x.HoursBefore) % 6) > 0.01) sampled = sampled ?? "after " + h + " hours it goes back to hour " + N(h - x.HoursBefore);
                    l.Hour++;
                }
                Check(unknown, "contract Counting: in the first hour nothing from before is known: neither the strength nor the hours");
                Check(wrong == null, "reports.host-grew: hour by hour for 110 hours: how strong it was two days before, or at the earliest hour since then that is written down, with that hour" + (wrong == null ? "" : " (" + wrong + ")"));
                Check(sampled == null, "reports.host-sample: the hosts are written down every 6 hours, from the first on" + (sampled == null ? "" : " (" + sampled + ")"));

                // two become one, and one becomes two
                NoBook();
                l = Land(0);
                List<PartyRow> big = Ring(l, "a", 7, 500, 1300, 1200), small = Ring(l, "b", 5, 800, 1500, 1200);
                for (int h = 0; h < 60; h++) { Note(l); l.Hour++; }
                foreach (PartyRow p in small) p.X = 1300;
                Note(l);
                SaferHost both = Hosts(l).SingleOrDefault();
                Check(both != null && Near(both.Strength, 7500, 1) && Near(both.Before, 3500, 1) && both.HoursBefore >= 42 && both.HoursBefore <= 48, "reports.host-grew: two hosts became one of twelve lords: the host of that hour is the one that had most of them, 3,500 strong, though the other was stronger (" + both + ")");
                foreach (PartyRow p in small) p.Strength = 720;
                for (int h = 0; h < 60; h++) { l.Hour++; Note(l); }
                foreach (PartyRow p in small) p.X = 1500;
                l.Hour++;
                Note(l);
                List<SaferHost> two = Hosts(l);
                Check(two.Count == 2 && two.All(h => Near(h.Before, 7100, 1) && h.HoursBefore >= 42), "reports.host-grew: one became two: the host of that hour is for both the one they were, 7,100 strong (" + Say(two) + ")");
            }

            private void HostsNew()
            {
                Load();
                NoBook();
                SaferLand l = Land(0);
                List<PartyRow> g = Ring(l, "a", 6, 300, 1300, 1200);
                l.Ours("me", "Grishnakh", 100, 1300, 1150);   // a lord of ours near it, so that it is named
                double first = l.Hour;
                void Apart(bool yes) { for (int i = 0; i < g.Count; i++) g[i].X = yes ? 1300 + 40 * i : 1300; }
                void On(int hours) { for (int i = 0; i < hours; i++) { Growing(l, g, first); Note(l); l.Hour++; } Growing(l, g, first); Note(l); }
                Apart(true);
                On(10);
                Apart(false);
                Growing(l, g, first);
                Note(l);
                SaferHost h = Hosts(l).SingleOrDefault();
                Check(h != null && h.Before == 0 && h.HoursBefore >= 4 && h.HoursBefore <= 10, "reports.host-grew: six lords come together in the tenth hour: none of them stood in a host before, so it is new (" + h + ")");
                string line = Lines(l.Look()).FirstOrDefault() ?? "";
                Check(!Regex.IsMatch(line, "NaN|Infinity|∞") && Has(line, h?.Strength ?? -1), "reports.host-grew: and its line gives how strong it is, with nothing that is no number (" + line + ")");
                On(40);
                h = Hosts(l).SingleOrDefault();
                Check(h != null && h.Before == 0 && h.HoursBefore >= 42 && h.HoursBefore <= 48, "reports.host-grew: forty hours later it is still new against two days before (" + h + ")");
                On(12);
                h = Hosts(l).SingleOrDefault();
                Check(h != null && h.Before > 0 && Near(h.Before, 6 * (300 + l.Hour - first - h.HoursBefore), 1), "reports.host-grew: and twelve hours after that it isn't any more (" + h + ")");
                // one of its lords is enough
                NoBook();
                l = Land(0);
                List<PartyRow> old = Ring(l, "a", 6, 500, 1300, 1200);
                g = Ring(l, "b", 5, 400, 1500, 1200);
                Apart(true);
                foreach (PartyRow p in g) p.Y = 1600;
                first = l.Hour;
                for (int i = 0; i < 50; i++) { Note(l); l.Hour++; }
                foreach (PartyRow p in g) { p.X = 1500; p.Y = 1200; }
                old[0].X = 1500;
                Note(l);
                h = Hosts(l).FirstOrDefault(x => x.Lords.Contains(g[0].Id));
                Check(h != null && h.Lords.Count == 6 && Near(h.Before, 3000, 1), "reports.host-grew: five lords who stood in no host, and one who did: it isn't new, and is held against the host he was in (" + h + ")");
                // there two days before, scattered in between, together again
                NoBook();
                l = Land(0);
                g = Ring(l, "a", 6, 300, 1300, 1200);
                first = l.Hour;
                On(8);
                Apart(true);
                On(30);
                Apart(false);
                On(12);
                h = Hosts(l).SingleOrDefault();
                Check(h != null && h.Before > 0 && Near(h.Before, 6 * (300 + l.Hour - first - h.HoursBefore), 1) && h.HoursBefore >= 42, "reports.host-grew: scattered for thirty hours, but it stood two days before: it is held against that hour, and isn't new (" + h + ")");
            }

            private void HostsBook()
            {
                Load();
                NoBook();
                SaferLand l = Land(0);
                double first = l.Hour;
                List<PartyRow> g = Ring(l, "a", 6, 300, 1300, 1200);
                void On(int hours, double each) { for (int i = 0; i < hours; i++) { l.Hour++; Growing(l, g, first, each); Note(l); } }
                Growing(l, g, first);
                Note(l);
                On(60, 300);
                string kept = KeptBook()?.ToString();
                double saved = l.Hour;
                On(20, 1300);   // another course of things after the save
                SaferHost before = Hosts(l).SingleOrDefault();
                Check(kept != null && KeptBook() is JObject later && JObject.Parse(kept) is JObject, "contract Counting: the book is kept as an object for the save");

                void Loaded(string book) { Load(); LoadBook(book == null ? null : JObject.Parse(book)); l.Hour = saved; }
                bool All(int hours, double each, out string wrong)
                {
                    wrong = null;
                    for (int i = 0; i < hours; i++)
                    {
                        On(1, each);
                        SaferHost x = Hosts(l).SingleOrDefault();
                        double then = l.Hour - (x?.HoursBefore ?? 0), due = 6 * ((then <= saved ? 300 : each) + then - first);
                        if (x == null || !(x.HoursBefore >= 42) || x.HoursBefore > 48.01 || !Near(x.Before, due, 1)) wrong = wrong ?? N(l.Hour - saved) + " hours after the load: " + x + ", due " + N(due);
                    }
                    return wrong == null;
                }
                Loaded(kept);
                Check(All(70, 700, out string odd), "reports.host-kept: saved after 60 hours, played on for 20, then loaded: for 70 hours each strength from before is the save's own or from after the load, nothing of the 20 (" + (odd ?? "so it is") + ")");
                // its number too: two hosts there now, one of them new
                Load();
                NoBook();
                var two = new SaferLand(saved - 5);
                List<PartyRow> one = Ring(two, "a", 6, 400, 1300, 1200), more = Ring(two, "b", 6, 700, 1300, 1400);
                Note(two);
                two.Hour++;
                Note(two);
                int[] had = { Hosts(two).First(x => x.Lords.Contains(one[0].Id)).Id, Hosts(two).First(x => x.Lords.Contains(more[0].Id)).Id };
                string both = KeptBook()?.ToString();
                foreach (bool looked in new[] { false, true })
                {
                    Load();
                    NoBook();
                    LoadBook(JObject.Parse(both));
                    if (looked) { two.Hour++; Ring(two, "c", 6, 900, 1300, 1000); Note(two); }
                    List<SaferHost> now = Hosts(two);
                    int[] has = { now.First(x => x.Lords.Contains(one[0].Id)).Id, now.First(x => x.Lords.Contains(more[0].Id)).Id };
                    Check(has.SequenceEqual(had) && now.Select(x => x.Id).Distinct().Count() == now.Count, "contract Counting: a host keeps its number over a load" + (looked ? ", and one that comes the hour after gets a number of its own" : "") + " (" + string.Join(", ", had) + ", then "
                          + Say(now) + ")");
                }
                Loaded(kept);
                string again = KeptBook()?.ToString();
                Loaded(again);
                Check(All(30, 700, out odd), "reports.host-kept: loaded, saved at once and loaded again: the same (" + (odd ?? "so it is") + ")");
                // a save without a book, and one of another game
                Loaded(null);
                On(1, 700);
                SaferHost x0 = Hosts(l).SingleOrDefault();
                Check(x0 != null && double.IsNaN(x0.Before) && double.IsNaN(x0.HoursBefore), "reports.host-kept: a save from before, without a book: nothing is known, and nothing of the game that was left (" + x0 + ")");
                On(9, 700);
                x0 = Hosts(l).SingleOrDefault();
                Check(x0 != null && Near(x0.HoursBefore, 9, 0.01), "reports.host-grew: and from then on the first hour after the load is the earliest known (" + x0 + ")");
                Load();
                NoBook();
                var other = new SaferLand(saved - 30);
                Ring(other, "a", 6, 911, 1300, 1200);
                for (int i = 0; i < 30; i++) { Note(other); other.Hour++; }
                string theirs = KeptBook()?.ToString();
                Loaded(kept);
                Loaded(theirs);
                On(1, 700);
                x0 = Hosts(l).SingleOrDefault();
                Check(x0 != null && Near(x0.Before, 6 * 911, 1) && x0.HoursBefore >= 30 && x0.HoursBefore <= 32, "reports.host-kept: another game's save is loaded: its hosts from before count, not this one's (" + x0 + ")");
                // hours that go back, without a word of a load
                Load();
                NoBook();
                l.Hour = saved + 100;
                for (int i = 0; i < 20; i++) On(1, 900);
                l.Hour = saved - 200;
                On(1, 900);
                x0 = Hosts(l).SingleOrDefault();
                Check(x0 != null && !(x0.HoursBefore <= 0) && (double.IsNaN(x0.HoursBefore) || x0.HoursBefore <= 48), "reports.host-grew: the clock goes back 300 hours: what was written down later is no before (" + x0 + ")");
                foreach (string broken in new[] { "{}", "{\"orcs\": 5}", "{\"orcs\": [1, \"two\", null]}" })
                    try { Loaded(broken); On(1, 700); Check(Hosts(l).Count == 1, "reports.host-kept: a book that can't be understood (" + broken + ") breaks nothing"); }
                    catch (Exception e) { Check(false, "reports.host-kept: a book that can't be understood (" + broken + ") breaks nothing: " + e.Message); }
                // each realm keeps its own: Dol Guldur sees only five of the six, and has seen them for a day less
                Load();
                NoBook();
                SaferLand mine = Land(0), its = new SaferLand(mine.Hour) { Realm = "dg" };
                Ring(mine, "a", 6, 500, 1300, 1200);
                Ring(its, "a", 5, 500, 1300, 1200);
                for (int i = 0; i < 40; i++) { Note(mine); if (i >= 20) Note(its); if (i == 30) { Is(mine.Parties[0], 2500); Is(its.Parties[0], 1500); } if (i < 39) { mine.Hour++; its.Hour++; } }
                string split = KeptBook()?.ToString();
                foreach (bool load in new[] { false, true })
                {
                    if (load) { Load(); NoBook(); LoadBook(JObject.Parse(split)); mine.Hour++; its.Hour++; Note(mine); Note(its); }
                    SaferHost m = Hosts(mine).SingleOrDefault(), d = Hosts(its).SingleOrDefault();
                    double t = load ? 40 : 39;
                    Check(m != null && d != null && Near(m.Before, 3000, 1) && Near(m.HoursBefore, t, 0.01) && Near(d.Before, 2500, 1) && Near(d.HoursBefore, t - 20, 0.01),
                          "reports.host-whose: my realm and Dol Guldur each hold a host against what they saw of it themselves" + (load ? ", after a load too" : "") + " (" + m + " / " + d + ")");
                }
                // when sight changes, what was written down stays what was seen then
                Load();
                NoBook();
                SaferLand blind = Land(0);
                List<PartyRow> eight = Ring(blind, "a", 8, 400, 1300, 1200);
                foreach (PartyRow p in eight.Skip(5)) blind.Hidden.Add(p.Id);
                for (int i = 0; i < 24; i++) { Note(blind); blind.Hour++; }
                blind.Hidden.Clear();
                Note(blind);
                SaferHost seen = Hosts(blind).SingleOrDefault();
                Check(seen != null && Near(seen.Strength, 3200, 1) && Near(seen.Before, 2000, 1), "reports.host-grew: three more of its eight lords come into sight: it was as strong as what was seen of it then, 2,000 (" + seen + ")");
            }

            private void HostsSaveFile()
            {
                Load();
                NoBook();
                SaferLand l = Land(0);
                Ring(l, "a", 6, 700, 1300, 1200);
                for (int i = 0; i < 30; i++) { Note(l); l.Hour++; }
                string file = Path.Combine(_root, "safer_save.json");
                Directory.CreateDirectory(_root);
                CarryOn.Write(file, "safer save", l.Hour, "load", new List<JObject>(), new List<JObject>());
                Files.FlushAll();
                JObject saved = JObject.Parse(File.ReadAllText(file));
                Check(saved["hosts"] is JObject, "contract Counting: a save's orders file has the field hosts (" + (saved["hosts"]?.Type.ToString() ?? "none") + ")");
                Check(saved["sightings"] is JObject, "contract Counting: and the field sightings (" + (saved["sightings"]?.Type.ToString() ?? "none") + ")");
                Load();
                NoBook();
                LoadBook(saved["hosts"] as JObject);
                Note(l);
                SaferHost h = Hosts(l).SingleOrDefault();
                Check(h != null && Near(h.Before, 4200, 1) && Near(h.HoursBefore, 30, 0.01), "reports.host-kept: and what stands there brings the hosts from before back (" + h + ")");

                // the load itself, as the game does it: it names types of the game, so it runs where those are found
                AppDomain own = AppDomain.CreateDomain("safer count", null, AppDomain.CurrentDomain.SetupInformation);
                try
                {
                    var bench = (SaferCountLoad)own.CreateInstanceAndUnwrap(typeof(SaferCountLoad).Assembly.FullName, typeof(SaferCountLoad).FullName);
                    foreach (string line in bench.Go(Path.Combine(_root, "load"))) Check(line[0] == '+', line.Substring(1));
                }
                finally { AppDomain.Unload(own); }
            }

            /// <summary>In the domain that finds the game's own types: a save is written, another game played, and the save loaded.</summary>
            public static List<string> LoadBySave(string root)
            {
                var lines = new List<string>();
                Settings.Notify = false;
                Settings.Agent = "shadow";
                Settings.AgentDir = Path.Combine(root, "agent");
                Live.CampaignRunning = true;
                var me = new SaferCounts(root);
                Bridge.CampaignId = "smoketest-safer-load";
                Bridge.Configs = new List<AgentConfig> { me.Config("orcs"), me.Config("dg") };
                me.Load();
                NoBook();
                SaferLand l = me.Land(0);
                List<PartyRow> g = Ring(l, "a", 6, 700, 1300, 1200);
                for (int i = 0; i < 30; i++) { Note(l); l.Hour++; }
                PartyRow gone = l.Off(l.Enemy("gone", "Faramir", 700), 10, 90);
                l.Pass(5);
                l.Hidden.Add(gone.Id);
                l.Seen.Clear();
                double at = l.Hour;
                CarryOn.Write(CarryOn.FileFor(Paths.Data(Bridge.CampaignId), "SAFER"), "SAFER", at, "load", new List<JObject>(), new List<JObject>());
                CarryOn.Write(CarryOn.FileFor(Paths.Data(Bridge.CampaignId), "BARE"), "BARE", at, "load", new List<JObject>(), new List<JObject>());
                string bare = CarryOn.FileFor(Paths.Data(Bridge.CampaignId), "BARE");
                Files.FlushAll();
                JObject o = JObject.Parse(File.ReadAllText(bare));
                o.Remove("hosts");
                o.Remove("sightings");
                File.WriteAllText(bare, o.ToString());
                foreach (PartyRow p in g) Is(p, 900);
                for (int i = 0; i < 4; i++) { Note(l); l.Hour++; }
                foreach (var (save, due) in new[] { ("SAFER", 4200.0), ("BARE", double.NaN) })
                {
                    me.LoadGame();
                    CarryOn.AtLoad(save, at);
                    Background.Ask(() => true, 20000, out _);   // what the load left to the helper
                    l.Hour = at;
                    SaferReach r = Reach(l);
                    lines.Add((save == "SAFER" ? r.Lords == 1 && Near(r.Who[0].SeenAgo, 5, 0.01) : r.Lords == 0) ? "+orders.sightings-kept: " + (save == "SAFER" ? "the save is loaded as the game does it: Faramir, last seen five hours before it, is known again" : "a save that knows no sightings: nobody out of sight is known")
                              + " (" + r + ")" : "-orders.sightings-kept: loaded as the game does it, the save " + save + " has Faramir where he was last seen, or not, as it knew it (" + r + ")");
                    lines.Add((Brain.Get("orcs").LastSeen.Count == 0 ? "+" : "-") + "orders.sightings-kept: and what the older rules go by begins empty, as before (" + save + ": " + string.Join(", ", Brain.Get("orcs").LastSeen.Keys) + ")");
                    Note(l);
                    SaferHost h = Hosts(l).SingleOrDefault();
                    lines.Add((h != null && (double.IsNaN(due) ? double.IsNaN(h.Before) : Near(h.Before, due, 1) && Near(h.HoursBefore, 35, 0.01)) ? "+" : "-") + "reports.host-kept: "
                              + (save == "SAFER" ? "the save is loaded as the game does it: the hosts from before are back" : "a save whose file knows no hosts is loaded the same way: nothing from before is known, nor from the game that was left") + " (" + h + ")");
                }
                return lines;
            }

            // ---------- the part of the report ----------

            private void HostsLines()
            {
                Load();
                NoBook();
                SaferLand l = Land(0);
                PartyRow me = l.Ours("me", "Grishnakh", 1000, SaferLand.DaleX, SaferLand.DaleY);
                l.Camp(Dale, me);
                l.Fort("lake", "Esgaroth", "player_k", 1203, 898);
                List<PartyRow> g = Ring(l, "a", 4, 400, 1200, 900), e = Ring(l, "b", 3, 300, 1200, 900, 0, "elves");
                PartyRow secret = l.Enemy("x", "Aragorn", 8123, 1200, 900);
                l.Hidden.Add(secret.Id);
                foreach (PartyRow p in g.Concat(e)) l.Heads(p, "castle_elf");
                for (int i = 0; i < 48; i++) { Note(l); l.Hour++; }
                g.Add(l.Enemy("late", "Halbarad", 1111, 1200, 900));
                l.Heads(g.Last(), "castle_elf");
                Note(l);
                World w = l.Look();
                List<string> lines = Lines(w);
                SaferHost h = SaferHost.Of(w).SingleOrDefault();
                string line = lines.FirstOrDefault() ?? "";
                double home = l.HoursTo(g.Last(), SaferLand.HomeX, SaferLand.HomeY), camp = l.HoursTo(g.Last(), me.X, me.Y);
                Check(lines.Count == 1, "contract Counting: one host, one line (" + lines.Count + ")");
                void Fact(string entry, bool ok, string what) => Check(ok, entry + ": the host's line gives " + what + " (" + line + ")");
                Fact("reports.host-named", Names(line, "Esgaroth"), "the place nearest to it, Esgaroth");
                Fact("reports.host-named", Names(line, "Arnor and Gondor") && Names(line, "Lorien"), "its realms, both");
                Fact("reports.host-named", Has(line, 8, 0), "its lords, 8");
                Fact("reports.host-named", Has(line, h?.Men ?? -1, 0), "its men, " + h?.Men);
                Fact("reports.host-named", Has(line, 3611, 1), "its strength, 3,611");
                Fact("reports.host-named", Names(line, "Caras Galadhon"), "what it does: it marches to Caras Galadhon");
                Fact("reports.host-grew", Has(line, 2500, 1), "how strong it was two days before, 2,500");
                Fact("reports.host-grew", Ago(line, 48, l.Hour) || Ago(line, h?.HoursBefore ?? 48, l.Hour), "the hour of that, 48 hours ago");
                Fact("reports.host-far", (Names(line, "Dale") || Names(line, "Grishnakh")) && Has(line, 100, 2.5) && (Has(line, camp, 1.2) || Has(line, camp / 24, 0.3)), "our nearest siege camp, before Dale, 100 map units and " + N(camp) + " hours away");
                Fact("reports.host-far", Names(line, "Gundabad") && Has(line, 223.6, 3) && (Has(line, home, 1.2) || Has(line, home / 24, 0.3)), "our nearest castle or town, Gundabad, 224 map units and " + N(home) + " hours away");
                Fact("reports.host-whose", !Names(line, "Aragorn") && !Has(line, 8123, 5) && !Has(line, 8123 + 3611, 5), "nothing of the one nobody of us sees");
                Fact("reports.host-named", !Regex.IsMatch(line, "NaN|Infinity|∞"), "no number that is none");
                l.NoCamp(Dale);
                line = Lines(l.Look()).FirstOrDefault() ?? "";
                Fact("reports.host-far", Names(line, "Gundabad") && !Regex.IsMatch(line, "NaN|Infinity|∞"), "our nearest place, with no siege camp of ours anywhere");

                // none
                NoBook();
                l = Land(0);
                Ring(l, "a", 4, 900, 1200, 900);
                Note(l);
                Check(Lines(l.Look()).Count == 0, "contract Counting: without a host the part is empty");
            }

            private void HostsNamed()
            {
                // how near to anything of ours: 48 hours
                void Case(bool named, string what, Action<SaferLand, List<PartyRow>> so)
                {
                    Load();
                    NoBook();
                    SaferLand l = Land(0);
                    List<PartyRow> g = Ring(l, "a", 6, 400, 0, 0);
                    so(l, g);
                    Note(l);
                    World w = l.Look();
                    List<string> lines = Lines(w);
                    if (named) Check(lines.All(x => !Regex.IsMatch(x, "NaN|Infinity|∞")), "reports.host-grew: in the first hour, when nothing from before is known, the line has no number that is none (" + string.Join(" / ", lines) + ")");
                    Check(SaferHost.Of(w).Count == 1 && lines.Count == (named ? 1 : 0), "reports.host-march: " + what + (named ? " is named" : " isn't named, though it is there") + " (" + lines.Count + " lines: " + string.Join(" / ", lines) + ")");
                }
                void Off(SaferLand l, List<PartyRow> g, double hours, double angle, double x, double y) { foreach (PartyRow p in g) l.Off(p, hours, angle, x, y); }
                Case(true, "a host 44 hours from Gundabad", (l, g) => Off(l, g, 44, 0, SaferLand.HomeX, SaferLand.HomeY));
                Case(false, "a host 54 hours from Gundabad", (l, g) => Off(l, g, 54, 0, SaferLand.HomeX, SaferLand.HomeY));
                Case(true, "a host 44 hours from Orcholm, a village, and farther from the rest", (l, g) => Off(l, g, 44, 90, 960, 1080));
                Case(true, "a host 100 hours from every place of ours and 40 from a lord of ours", (l, g) => { Off(l, g, 100, 0, SaferLand.HomeX, SaferLand.HomeY); l.Off(l.Ours("me", "Grishnakh", 100), 40, 90, g[0].X, g[0].Y); });
                Case(false, "a host 100 hours from every place of ours and 55 from a lord of ours", (l, g) => { Off(l, g, 100, 0, SaferLand.HomeX, SaferLand.HomeY); l.Off(l.Ours("me", "Grishnakh", 100), 55, 90, g[0].X, g[0].Y); });
                Case(false, "a host close to an ally's castle and far from ours", (l, g) => Off(l, g, 10, 180, 500, 1000));
                Case(true, "a host whose strongest lord is quick, 70 hours away for the others", (l, g) => { Off(l, g, 70, 0, SaferLand.HomeX, SaferLand.HomeY); g[3].Speed = 8; Is(g[3], 700); });
                Case(false, "a host whose strongest lord is slow, 40 hours away for the others", (l, g) => { Off(l, g, 40, 0, SaferLand.HomeX, SaferLand.HomeY); g[3].Speed = 2; Is(g[3], 700); });

                // so many at most, the strongest first
                foreach (int n in new[] { 1, 8, 9, 12 })
                {
                    Load();
                    NoBook();
                    SaferLand l = Land(0);
                    var due = new List<double>();
                    for (int i = 0; i < n; i++)
                    {
                        double each = 400 + 100 * ((i * 5) % 13);
                        Ring(l, "" + (char)('a' + i), 5, each, SaferLand.HomeX + 60 + 25 * (i % 4), SaferLand.HomeY - 60 + 40 * (i / 4));
                        due.Add(5 * each);
                    }
                    due = due.OrderByDescending(x => x).ToList();
                    Note(l);
                    World w = l.Look();
                    List<string> lines = Lines(w);
                    int named = Math.Min(n, 8);
                    Check(lines.Count == named + (n > 8 ? 1 : 0), "reports.hosts-most: " + n + " hosts near us: " + (n > 8 ? "8 lines and one for the rest" : n + " lines") + " (" + lines.Count + ")");
                    Check(lines.Take(named).Select((x, i) => Has(x, due[i], 1)).All(x => x) && SaferHost.Of(w).Select(h => h.Strength).SequenceEqual(due), "reports.host-named: the strongest first: " + string.Join(", ", due.Select(N)) + " (" + string.Join(" / ", lines) + ")");
                    if (n > 8) Check(Has(lines.Last(), n - 8, 0), "reports.hosts-most: the last line counts the other " + (n - 8) + " (" + lines.Last() + ")");
                }
                // as strong as each other: always the same order
                Load();
                NoBook();
                SaferLand tie = Land(0);
                for (int i = 0; i < 6; i++) Ring(tie, "" + (char)('a' + i), 5, 500, SaferLand.HomeX + 60 + 25 * i, SaferLand.HomeY - 60);
                Note(tie);
                List<string> order = Hosts(tie).Select(x => x.Set).ToList();
                var rnd = new Random(3);
                bool same = order.Count == 6;
                for (int i = 0; i < 20; i++)
                {
                    List<PartyRow> mixed = tie.Parties.OrderBy(x => rnd.Next()).ToList();
                    tie.Parties.Clear();
                    tie.Parties.AddRange(mixed);
                    same &= Hosts(tie).Select(x => x.Set).SequenceEqual(order);
                }
                Check(same, "contract Counting: six hosts of one strength stand in the same order, however the picture lists their lords");
            }

            private void HostsWhose()
            {
                Load();
                NoBook();
                SaferLand mine = Land(0);
                List<PartyRow> a = Ring(mine, "a", 5, 811, 1100, 1000), b = Ring(mine, "b", 5, 622, 1100, 1100);
                var its = new SaferLand(mine.Hour) { Realm = "dg" };
                its.Parties.AddRange(mine.Parties);
                foreach (PartyRow p in b) mine.Hidden.Add(p.Id);
                foreach (PartyRow p in a) its.Hidden.Add(p.Id);
                its.Ours("near", "Snaga", 100, 1100, 1050).Faction = "dg";
                for (int i = 0; i < 3; i++) { Note(mine); Note(its); mine.Hour++; its.Hour++; }
                foreach (var (l, sees, not, whose) in new[] { (mine, a, b, "mine"), (its, b, a, "Dol Guldur") })
                {
                    World w = l.Look();
                    List<SaferHost> h = SaferHost.Of(w);
                    string all = string.Join(" / ", Lines(w));
                    Check(Are(h, sees), "reports.host-whose: two hosts are there and each realm sees one: " + whose + " knows only its own (" + Say(h) + ")");
                    Check(Has(all, sees.Sum(p => p.Strength), 1) && !Has(all, not.Sum(p => p.Strength), 1), "reports.host-whose: and reads only of that one (" + all + ")");
                }
                foreach (PartyRow p in a) mine.Hidden.Add(p.Id);
                NoBook();
                mine.Seen.Clear();
                Note(mine);
                Check(Hosts(mine).Count == 0 && Lines(mine.Look()).Count == 0, "reports.host-whose: of hosts nobody of a realm sees it reads nothing");
            }

            /// <summary>Everything written into a realm's channel, file by file.</summary>
            private Dictionary<string, string> Papers(string realm)
            {
                Files.FlushAll();
                string dir = Path.Combine(_root, realm, "warroom");
                return !Directory.Exists(dir) ? new Dictionary<string, string>() : Directory.GetFiles(dir, "*", SearchOption.AllDirectories).ToDictionary(f => f.Substring(dir.Length + 1), ReadIf);
            }

            private static int Lined(string file) { Files.FlushAll(); return ReadIf(Path.Combine(Brain.Dir, file)).Split('\n').Count(x => x.Trim().Length > 0); }

            private void HostsReport()
            {
                foreach (string news in new[] { "full", "theatre" })
                {
                    NoBook();
                    AgentConfig orcs = Config("orcs", "self"), dg = Config("dg", "self"), mine = Config("player_k");
                    orcs.News = dg.News = news;
                    mine.Kind = "lieutenant";
                    Brain.Reset("smoketest-safer-count-" + news, double.NaN, new List<AgentConfig> { orcs, dg, mine }, null);
                    SaferLand l = Land(0);
                    // 5 lords sixty from Gundabad, which only the orcs see; 5 near Amon Lanc, which only Dol Guldur sees; and 5 orcs near Dale, which my own realm sees
                    List<PartyRow> a = Ring(l, "a", 5, 811, 1110, 1000), b = Ring(l, "b", 5, 622, 610, 1000), c = Ring(l, "c", 5, 733, 1120, 1080, 0, "orcs");
                    Snapshot Seats()
                    {
                        l.Hidden.Clear();
                        foreach (PartyRow p in b) l.Hidden.Add(p.Id);
                        Snapshot s = l.Shot("orcs");
                        SeatSight Seat(string realm, List<PartyRow> sees)
                        {
                            var seat = new SeatSight { Realm = realm, Sees = sees.ToDictionary(p => p.Id, p => new Sighting { Party = p.Id, By = "a lord", Distance = 9 }), Inspected = new HashSet<string>() };
                            foreach (string f in s.Factions[realm].AtWar) seat.Hostile.Add(f);
                            return seat;
                        }
                        s.Seats = new List<SeatSight> { Seat("orcs", a), Seat("dg", b), Seat("player_k", c) };
                        return s;
                    }
                    void Hour() { Snapshot s = Seats(); Diag.Hours = l.Hour; Brain.OnHour(s); l.Hour++; }
                    List<PartyRow> late = a.ToList();
                    Hour();
                    Hour();
                    // the first look of every agent has gone out; what each of them reads now is asked for, as its war room does
                    foreach (string realm in new[] { "orcs", "dg" })
                    {
                        Brain.Briefing(Agents.Of(realm));
                        for (Action s = Writes.Next(); s != null; s = Writes.Next()) s();
                    }
                    foreach (var (realm, own, others) in new[] { ("orcs", a, b), ("dg", b, a) })
                    {
                        Snapshot view = Agents.Of(realm).Latest;
                        List<string> due = Lines(Runner.WorldFor(view));
                        Dictionary<string, string> papers = Papers(realm);
                        string plain = due.Count == 0 ? "?" : due[0].Trim().TrimStart('-').Trim();
                        string report = papers.TryGetValue("report.txt", out string r) ? r : "";
                        Check(due.Count == 1 && report.Contains("ENEMY HOSTS") && report.Contains(plain), "contract Counting (" + news + "): the report of " + realm + " has the part ENEMY HOSTS with its line (" + (report.Contains("ENEMY HOSTS") ? "there" : "no such part") + "; "
                              + string.Join(" / ", due) + ")");
                        double not = others.Sum(p => p.Strength);
                        List<string> leaks = papers.Where(f => Has(f.Value, not, 1)).Select(f => f.Key).ToList();
                        Check(leaks.Count == 0, "reports.host-whose (" + news + "): nothing " + realm + " is given tells of the host only another realm sees (" + string.Join(", ", leaks) + ")");
                        if (news == "full") Check(papers.TryGetValue("poke.txt", out string first) && first.Contains("ENEMY HOSTS") && Has(first, own.Sum(p => p.Strength), 1),
                                                  "contract Counting (full): and so has the first message of " + realm + ", with the host's strength, " + N(own.Sum(p => p.Strength)));
                        else Check(papers.Where(f => f.Key != "report.txt" && f.Key != "council.txt").Any(f => f.Value.Replace("\\\"", "\"").Contains(plain)),
                                   "contract Counting (theatre): and the line stands in a file " + realm + " reads instead (" + string.Join(", ", papers.Where(f => f.Value.Contains(plain)).Select(f => f.Key)) + ")");
                    }
                    {
                        List<string> due = Lines(Runner.WorldFor(Agents.Of("player_k").Latest));
                        string report = Papers("player_k").TryGetValue("report.txt", out string r) ? r : "";
                        string plain = due.Count == 0 ? "?" : due[0].Trim().TrimStart('-').Trim();
                        Check(due.Count == 1 && report.Contains("ENEMY HOSTS") && report.Contains(plain), "reports.host-whose (" + news + "): my lieutenant's hourly report has it too (" + string.Join(" / ", due) + ")");
                    }
                    // a host wakes nobody: it grows to three times its strength, another one comes into sight, one goes out of it
                    Hour();
                    int pokes = Lined("pokes_orcs.jsonl"), pokesDg = Lined("pokes_dg.jsonl"), wakes = Lined("wake_orcs.jsonl");
                    foreach (PartyRow p in a) Is(p, 2433);
                    for (int i = 0; i < 4; i++) Hour();
                    a.AddRange(Ring(l, "f", 6, 905, 1115, 1090));
                    for (int i = 0; i < 4; i++) Hour();
                    for (int i = 0; i < b.Count; i++) b[i].Y += 40 * i;   // they part, in sight
                    for (int i = 0; i < 4; i++) Hour();
                    Check(Hosts_("orcs") == 2 && Hosts_("dg") == 0, "two hosts for the orcs now and none for Dol Guldur, for the next check (" + Hosts_("orcs") + ", " + Hosts_("dg") + ")");
                    Check(Lined("pokes_orcs.jsonl") == pokes && Lined("pokes_dg.jsonl") == pokesDg, "reports.host-whose (" + news + "): a host that grows, one that comes and one that goes wake no agent that sets its own wakes (" + (Lined("pokes_orcs.jsonl") - pokes) + " and "
                          + (Lined("pokes_dg.jsonl") - pokesDg) + " messages in 12 hours)");
                    List<JObject> fresh = ReadIf(Path.Combine(Brain.Dir, "wake_orcs.jsonl")).Split('\n').Where(x => x.Trim().Length > 0).Skip(wakes).Select(JObject.Parse).Where(j => (string)j["lane"] == "now").ToList();
                    Check(fresh.Count == 0, "reports.host-whose (" + news + "): nor does any line of news in that time (" + string.Join(" / ", fresh.Select(j => (string)j["text"])) + ")");
                }
            }

            private static int Hosts_(string realm) => SaferHost.Of(Runner.WorldFor(Agents.Of(realm).Latest)).Count;

            // ---------- who is woken ----------

            private static Trigger News_(string news, string reason, string text, string kind = "tool", string party = "p_me")
            {
                var t = new Trigger { Hours = 1000, Kind = kind, Text = text, Party = party, Place = Dale };
                if (news != null) { SaferNames.Set(t, "News", news); if (reason != null && SaferNames.Has(t, "Reason")) SaferNames.Set(t, "Reason", reason); }
                return t;
            }

            /// <summary>Lines of today's orders of every sort the rules tell apart, and some of none.</summary>
            private static readonly string[] Said =
            {
                "Grishnakh did as he was told.", "Grishnakh has not moved for 9 hours.", "Grishnakh has food for 0 days and lost 40 men.", "Grishnakh is sheltering in Gundabad.", "Grishnakh is falling back.", "Grishnakh rides with all haste to relieve Radbug.",
                "Grishnakh sees an enemy army.", "Grishnakh gave up the chase.", "Gundabad would not hold against Faramir.", "A relief is coming to Dale: 3 enemy lords.", "Grishnakh lifts the siege of Dale by your bar.", "The siege of Dale is given up for the fight.",
                "Decide on the storm of Dale: it would last 40 hours.", "Grishnakh's army has formed at Gundabad.", "Grishnakh waited 48 hours at Gundabad.", "Gundabad is besieged by Faramir.", "Grishnakh is still too weak to strike.", "Food runs low in the camp.",
                "Grishnakh's food runs low in the camp at Dale.", "Grishnakh goes on guard at Gundabad.", "Radbug can't come any more: he was taken prisoner.", "Grishnakh's order hasn't begun: he is in a fight.", ""
            };

            private void Wakes()
            {
                void Lane(string entry, string news, string lane, params string[] reasons)
                {
                    foreach (string reason in reasons.DefaultIfEmpty(null))
                    {
                        var wrong = new List<string>();
                        var bare = new List<string>();
                        foreach (string text in Said)
                        {
                            Trigger t = News_(news, reason, text);
                            WakeRules.Sort(t);
                            if (t.Lane != lane) bare.Add(t.Lane + ": " + text);
                            WakeRules.SortSelf(t, null);
                            if (t.Lane != lane) wrong.Add(t.Lane + ": " + text);
                        }
                        string of = news + (reason == null ? "" : " (" + reason + ")");
                        Check(wrong.Count == 0, entry + ": " + of + " goes to the lane " + lane + ", whatever its words (" + (wrong.Count == 0 ? "so it does" : string.Join(" / ", wrong)) + ")");
                        Check(bare.Count == 0, entry + ": the same for an agent whose news goes by the rules alone (" + (bare.Count == 0 ? "so it does" : string.Join(" / ", bare)) + ")");
                        wrong.Clear();
                        foreach (string text in Said)
                        {
                            Trigger t = News_(news, reason, text);
                            WakeRules.Sort(t);
                            WakeRules.SortSelf(t, new HashSet<string> { "p_me" }, "orcs");
                            if (t.Lane != lane) wrong.Add(t.Lane + ": " + text);
                        }
                        Check(wrong.Count == 0, entry + ": and for news of a lord whom a watch of the agent's follows (" + (wrong.Count == 0 ? "so it does" : string.Join(" / ", wrong)) + ")");
                    }
                }
                Lane("wakes.pulled-back", "pulled_back", WakeRules.Now, "near", "relief");
                Lane("wakes.pulled-back", "gather_broken_off", WakeRules.Now, "near");
                Lane("wakes.asked", "relief_asks", WakeRules.Wait, "waited", "out_of_reach");
                Lane("wakes.asked", "lord_lost", WakeRules.Wait);
                Lane("wakes.asked", "went_home", WakeRules.Wait, "stood");
                Lane("wakes.asked", "hungry_home", WakeRules.Wait);
                Lane("wakes.not-begun", "not_begun", WakeRules.Digest, "fight", "raid", "shelter", "siege", "army", "food", "help", "no_way", "nobody_came", "unknown");
                Lane("wakes.not-begun", "storm_not_begun", WakeRules.Digest, "guard", "realms", "rule", "leader");
                Lane("contract Messages", "storm_begun", WakeRules.Digest);
                Check(WakeRules.Problems.Count == 0, "contract Messages: the wake rules read without a problem (" + string.Join("; ", WakeRules.Problems) + ")");

                // one real siege given up, from the order to the agent's wake
                NoBook();
                AgentConfig self = Config("orcs", "self");
                Brain.Reset("smoketest-safer-count-wakes", double.NaN, new List<AgentConfig> { self }, null);
                SaferLand l = Land();
                PartyRow me = l.Ours("me", "Grishnakh", 1000, SaferLand.DaleX - 2, SaferLand.DaleY);
                l.Inside[Dale] = (10, 7, 0, 0);
                l.Camp(Dale, me);
                void Hour() { Diag.Hours = l.Hour; Brain.OnHour(l.Shot()); l.Hour++; }
                Hour();
                int id = Give(l, me, "besiege", Dale, ("pull_back", 0.75));
                for (int i = 0; i < 14; i++) Hour();   // until its first message has gone unanswered long enough not to hold back another
                Comes(l, 2000);
                int before = Lined("pokes_orcs.jsonl");
                Hour();
                Hour();
                int still = Lined("pokes_orcs.jsonl");
                Hour();
                Files.FlushAll();
                List<JObject> lines = ReadIf(Path.Combine(Brain.Dir, "wake_orcs.jsonl")).Split('\n').Where(x => x.Trim().Length > 0).Select(JObject.Parse).Where(j => (string)j["type"] == "line" && (string)j["kind"] == "tool").ToList();
                List<JObject> now = lines.Where(j => (string)j["lane"] == "now").ToList();
                Check(!Besieges(id) && still == before && Lined("pokes_orcs.jsonl") > before && now.Count >= 1, "wakes.pulled-back: a real siege given up for the enemies within reach wakes the agent within the hour, and not before it is given up ("
                      + (Lined("pokes_orcs.jsonl") - before) + " messages; " + string.Join(" / ", lines.Select(j => j["lane"] + ": " + j["text"])) + ")");
            }

            /// <summary>News that carries no kind of its own goes where it went before.</summary>
            private void OldNews()
            {
                var said = new StringBuilder();
                foreach (string kind in new[] { "tool", "order_ended", "battle", "enemy_in_view", "watch", "captured", "order_arrived", "looted" })
                    foreach (string text in Said)
                    {
                        var t = new Trigger { Hours = 1000, Kind = kind, Text = text, Party = "p_me" };
                        WakeRules.Sort(t);
                        said.Append(kind).Append('|').Append(text).Append('|').Append(t.Sub).Append('|').Append(t.Lane).Append('|').Append(t.Rule);
                        WakeRules.SortSelf(t, null);
                        said.Append('|').Append(t.Lane).Append('|').Append(t.Rule).Append('\n');
                    }
                Marked("contract Messages", "lanes", "news without a kind goes where it went before", said.ToString());
            }

            // ---------- the language ----------

            private void Language()
            {
                Load();
                SaferLand l = Dale_(out PartyRow steady, out PartyRow he);
                l.Inside[Dale] = (400, 300, 100, 80);
                PartyRow me = l.Parties.First(p => p.Id == "p_me"), third = l.Off(l.Enemy("third", "Imrahil", 555), 40, 30), near = l.Off(l.Enemy("fourth", "Elrohir", 444), 12, 100, SaferLand.HomeX, SaferLand.HomeY);
                near.Faction = "elves";
                l.Army(near, 111, 112);
                Decide(l);
                int id = Give(l, me, "besiege", Dale);
                World w = l.Look();
                ToolInstance run = Runner.All().First(t => t.Id == id);
                run.Memory["home"] = Home;
                run.Memory["he"] = he.Id;
                foreach (var (x, place) in new[] { ("at", Dale), ("home", Home), ("me", me.Id), ("he", he.Id) })
                    foreach (double hours in new[] { 0.0, 9, 24, 72 })
                    {
                        SaferReach r = SaferReach.Of(w, place, hours);
                        string h = N(hours);
                        double A(string fn) => Expr.Number(Asked(id, w, fn + "(" + x + ", " + h + ")"));
                        double strength = A("reach_strength"), men = A("reach_men"), count = A("reach_count"), side = A("reach_side");
                        Check(Near(strength, r.Strength, 0.6) && Near(men, r.Men, 0.6) && Near(count, r.Lords, 0.01) && Near(side, r.Ours, 0.6), "contract, What an order can ask: reach_strength, _men, _count and _side of " + x + " within " + h + " hours are WithinADay's: "
                              + N(r.Strength) + ", " + r.Men + ", " + r.Lords + ", " + N(r.Ours) + " (" + N(strength) + ", " + N(men) + ", " + N(count) + ", " + N(side) + ")");
                    }
                Check(Just(SaferReach.Of(w, Dale, 9), steady) && Just(SaferReach.Of(w, Dale, 24), steady, he) && Just(SaferReach.Of(w, Dale, 72), steady, he, third) | SaferReach.Of(w, Dale, 72).Lords == 6 && SaferReach.Of(w, Home, 24).Lords == 3,
                      "orders.within-reach: and those are, at Dale, Halbarad within 9 hours, Faramir too within 24, and at Gundabad the army of three (" + SaferReach.Of(w, Dale, 72) + " / " + SaferReach.Of(w, Home, 24) + ")");
                string text = Asked(id, w, "reach_text(at, 24)") as string;
                Check(Tells(text, steady) && Tells(text, he) && Has(text, 8, 1) && Has(text, 10, 1) && !Tells(text, third) && Where(text, steady) < Where(text, he),
                      "contract, What an order can ask: reach_text names those within reach, the nearest first, with their hours, 8 and 10, and nobody else (" + text + ")");
                Check(Has(text, 500, 5), "contract, What an order can ask: and the defenders apart, 500 strong (" + text + ")");
                string far = Asked(id, w, "reach_text(at, 72)") as string;
                Check(Tells(far, third) && (Has(far, 40, 1.2) || Has(far, 1.7, 0.4)), "contract, What an order can ask: within 72 hours Imrahil is named as well (" + far + ")");
                foreach (string p in new[] { "steady", "he", "third", "fourth", "fourth_m0", "fourth_m1" }) l.Hidden.Add("p_" + p);
                l.Seen.Clear();
                string nobody = Asked(id, l.Look(), "reach_text(at, 24)") as string;
                Check(!Tells(nobody, steady) && !Tells(nobody, he) && !Regex.IsMatch(nobody ?? "", "NaN|Infinity|∞") && Expr.Number(Asked(id, l.Look(), "reach_strength(at, 24)")) == 0, "contract, What an order can ask: with nobody in sight it names nobody, and breaks nothing (" + nobody + ")");
                // in a tool an agent writes itself
                ToolDef own = ToolDef.FromJson("{\"tool\":\"look_out\",\"about\":\"x\",\"at\":\"own_fort\",\"start\":\"a\",\"states\":{\"a\":{\"about\":\"x\",\"do\":\"hold\",\"when\":[{\"if\":\"reach_strength(at, 24) > 2 * reach_side(at, 24) and reach_count(at, 24) >= 1\",\"go\":\"b\","
                                               + "\"poke\":\"{reach_text(at, 24)} {reach_men(at, 24)}\"}]},\"b\":{\"about\":\"x\",\"end\":\"free\"}}}", "look_out", "orcs");
                Check(own.Valid, "contract, What an order can ask: a tool an agent writes may ask all five (" + string.Join("; ", own.Problems) + ")");
            }

            // ---------- what was there before ----------

            /// <summary>
            /// Marks of what the old code gave, before any of this unit was built (made with SAFER_MARKS=1). A text whose mark differs is printed, or written to the folder that SAFER_DUMP names, so that two
            /// builds can be laid side by side.
            /// </summary>
            private static readonly Dictionary<string, string> Marks = new Dictionary<string, string>
            {
                ["could_reach({p}, 24)"] = "d03823ee9a5b40f9", ["could_reach({e}, 12)"] = "8a9fb20652792136", ["could_reach(me, 48)"] = "93d5797afba50152", ["relief_coming({p}, 15)"] = "a82bd73cd4dc32a9",
                ["relief_coming({p}, 40)"] = "184625c5ce51611f", ["relief_count({p}, 15)"] = "4e5d372d9b899de9", ["relief_of({p}, 15)"] = "1bf46fd17743d9eb",
                ["relief_within({p}, 24, 15)"] = "932fc4b42d762dbf", ["relief_within({p}, 72, 40)"] = "9312be126e8c9e17", ["relief_strength({p})"] = "d3b8541d84d7dc1b",
                ["enemies_near({p}, 40)"] = "2a32c4e2e19b84a9", ["enemy_strength_near({p}, 40)"] = "19088e0386e6a0a7", ["nearest_enemy({p}, 80)"] = "82eae638d02cd32f",
                ["strongest_enemy_near({p}, 80)"] = "e2e803226d7ca1ef", ["weakest_enemy_near({p}, 80)"] = "aa142a0265cd1821", ["easiest_enemy_near({p}, 60)"] = "d924ce40dc4601af",
                ["army_near({p}, 200)"] = "8891ccac0158e2f7", ["threat_near({p}, 40)"] = "12298003e0f5485d", ["enemy_threat_near({p}, 40)"] = "305d66418f8fbf69",
                ["threat_within({p}, 24)"] = "718111994fa0c397", ["threat_within(me, 12)"] = "3b265567c28b09ec", ["threat_besides({e}, 24)"] = "d95e058787407354",
                ["forces_near({p}, 40)"] = "12298003e0f5485d", ["strongest_force_near({p}, 40)"] = "24fbef58b2e00bc9", ["enemy_armies({p}, 150)"] = "a4ca53f81be4a313",
                ["enemy_lords({p}, 80)"] = "9949faa6b2e57ebb", ["marching_on({p}, 200)"] = "f0d27636a3f4568d", ["marched_on({p}, 200)"] = "f0d27636a3f4568d", ["marched_anew({p}, 200)"] = "8779efe084f84f71",
                ["company({e})"] = "3ef9525b6d5ad260", ["fight_side({e})"] = "09abd35b02d65217", ["fight_odds({e})"] = "157919d17c14f9ae", ["fight_odds({p})"] = "6aed42c54982a887",
                ["fight_hours({e})"] = "f5c5e37dc2a8ac1f", ["needed({e}, 1)"] = "4e7373524a2c8ddd", ["catch_hours({e})"] = "6112bf52abfd0c40", ["easiest_enemy_within(40)"] = "072d6eab7ec95b9b",
                ["strength_of({e})"] = "265058099d25c52a", ["men_of({e})"] = "58f863adc903a67e", ["in_view({e})"] = "0bacb6d6ade4df10", ["seen_ago({e})"] = "8203538844cd0600",
                ["gone({e})"] = "5f9a3ed896b27814", ["doing_of({e})"] = "24f795ebf00752ee", ["toward_of({e})"] = "f8646b735553edd4", ["where_of({e})"] = "3c0030ed9fe64d86",
                ["pace_of({e})"] = "eb0110077efab958", ["in_battle_of({e})"] = "3ccdbcb2555a54d0", ["joins_army({e})"] = "fdd44556f1799d1e", ["distance(me, {e})"] = "f638febfc8acf1e3",
                ["hours_to({e})"] = "7cf6157ed4d38b0c", ["hours_to({p})"] = "0f060be0ef8c26d1", ["within({p}, 10)"] = "8bc56ac6fa1930f6", ["side_strength({p})"] = "6a9332255b745419",
                ["side_strength(me)"] = "783fcea295c479f6", ["camp_strength({p})"] = "1cc3affd4706b1dc", ["siege_strength({p})"] = "bcdd0da724673865", ["inside_strength({p})"] = "03a477f371d86443",
                ["besieger({p})"] = "98b1b9c530d7473f", ["besieged({p})"] = "1b069199f4f64f17", ["our_siege({p})"] = "0c14cfc3cdb35d99", ["decides_siege({p})"] = "e09f6e8634a79e61",
                ["siege_unled({p})"] = "e9ff3f207d0bf0c3", ["camp_battle({p})"] = "e9ff3f207d0bf0c3", ["storm_hours({p})"] = "ba7e49c7135a9a41", ["storm_relief({p})"] = "d585e3ce5b82cec7",
                ["storm_clear({p}, 0.25)"] = "9104f8e150c75e99", ["storm_whole({p})"] = "7204da716e9d34c5", ["storm_reach({p})"] = "18b4b4edd6b613d9", ["storm_others({p})"] = "7d83be4aa2d2404f",
                ["storm_need({p})"] = "62fa3cdd96286cfd", ["storm_odds({p})"] = "4c387c2ab2e92ae5", ["would_hold({p}, 40)"] = "b5274c2d0e87980f", ["would_hold_within({p}, 24)"] = "17bf2a0f34bbbba2",
                ["would_hold_against({p}, {e})"] = "2befe41d2069ba8f", ["nearest_fort()"] = "1a028f9f3fad67f3", ["nearest_own_fort()"] = "1a028f9f3fad67f3", ["nearest_supply()"] = "5229ff8ee77c5aaf",
                ["guard_elsewhere({p})"] = "09ee4b79a78577f1", ["guard_shelter({p}, 12, 0)"] = "a39a25ffc4bfe893", ["shelter_for(24)"] = "61cce2405c87041f", ["shelter_from(24)"] = "e8d79eb9bdb4fe23",
                ["fall_back(40)"] = "ac50c2c1a620fa43", ["refuge({p}, 40)"] = "d20b564159167bc7", ["strength_out()"] = "783fcea295c479f6", ["lords_near({p}, 40)"] = "2b5f14a7289610a3",
                ["group_strength({p}, 40)"] = "f03dd4e9d2ac7781", ["group_within({p}, 40)"] = "315501fdf1b4cea8", ["mates()"] = "2e4063aa492c2f83", ["mates_strength({p}, 40)"] = "f03dd4e9d2ac7781",
                ["behind_walls({e})"] = "058dc08c77b05632", ["would_attack({e}, me)"] = "3e4a19fbe68b0179", ["would_flee(me, {e})"] = "d4c77f62cfa194f2", ["order besiege 1"] = "81363441ccd1e4a5",
                ["order besiege 2"] = "dc34fad7bf2af2a6", ["order besiege 3"] = "9b8dbcdeeeb7be4e", ["order besiege 4"] = "d06a3fb102740880", ["order besiege 5"] = "3500a75f50ddb52b",
                ["order besiege 6"] = "bb96d205389ba5bf", ["order besiege 7"] = "534dc26950e57a5f", ["order besiege 8"] = "ae5a41a4e0fcf31c", ["order relieve 1"] = "6648fff8c20b283b",
                ["order relieve 2"] = "c17e1615b8dffd21", ["order relieve 3"] = "c17e1615b8dffd21", ["order relieve 4"] = "c17e1615b8dffd21", ["order relieve 5"] = "ebe2fa20bd101176",
                ["order relieve 6"] = "c17e1615b8dffd21", ["order relieve 7"] = "6648fff8c20b283b", ["order relieve 8"] = "c17e1615b8dffd21", ["order gather 1"] = "c25cc4fedc433582",
                ["order gather 2"] = "e9c8db4a167cc33e", ["order gather 3"] = "b8aad76946888faa", ["order gather 4"] = "3a099d01bc349851", ["order gather 5"] = "a15e5246f3732c47",
                ["order gather 6"] = "3d2b1e53975dc97e", ["order gather 7"] = "18c40a95b118418c", ["order gather 8"] = "4a87962a05a0ba48", ["lanes"] = "b74beccbba1567ce"
            };

            private static string MarkOf(string text)
            {
                ulong h = 14695981039346656037;
                foreach (char c in text) { h ^= c; h = unchecked(h * 1099511628211); }
                return h.ToString("x16");
            }

            private void Marked(string entry, string name, string what, string text)
            {
                string mark = MarkOf(text), dump = Environment.GetEnvironmentVariable("SAFER_DUMP");
                if (!string.IsNullOrEmpty(dump)) { Directory.CreateDirectory(dump); File.WriteAllText(Path.Combine(dump, name + ".txt"), text); }
                if (Environment.GetEnvironmentVariable("SAFER_MARKS") == "1") { Console.WriteLine("MARK                [\"" + name + "\"] = \"" + mark + "\","); return; }
                Marks.TryGetValue(name, out string due);
                Check(mark == due, entry + ": " + what + (mark == due ? "" : " (mark " + mark + ", due " + (due ?? "none") + "; now: " + (text.Length > 1500 ? text.Substring(0, 1500) + "..." : text) + ")"));
            }

            private static string Shown(object v)
            {
                switch (v)
                {
                    case null: return "none";
                    case double d: return double.IsNaN(d) ? "nan" : d.ToString("0.###", CultureInfo.InvariantCulture);
                    case bool b: return b ? "true" : "false";
                    case List<object> l: return "[" + string.Join(", ", l.Select(Shown)) + "]";
                    case Dictionary<string, object> t: return "{" + string.Join(", ", t.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key + ": " + Shown(k.Value))) + "}";
                    default: return v.ToString();
                }
            }

            // the questions that were there before, those of the storm's words left out (another unit writes them anew); {p} stands for places, {e} for enemies
            private static readonly string[] Old =
            {
                "could_reach({p}, 24)", "could_reach({e}, 12)", "could_reach(me, 48)", "relief_coming({p}, 15)", "relief_coming({p}, 40)", "relief_count({p}, 15)", "relief_of({p}, 15)", "relief_within({p}, 24, 15)", "relief_within({p}, 72, 40)", "relief_strength({p})",
                "enemies_near({p}, 40)", "enemy_strength_near({p}, 40)", "nearest_enemy({p}, 80)", "strongest_enemy_near({p}, 80)", "weakest_enemy_near({p}, 80)", "easiest_enemy_near({p}, 60)", "army_near({p}, 200)", "threat_near({p}, 40)", "enemy_threat_near({p}, 40)",
                "threat_within({p}, 24)", "threat_within(me, 12)", "threat_besides({e}, 24)", "forces_near({p}, 40)", "strongest_force_near({p}, 40)", "enemy_armies({p}, 150)", "enemy_lords({p}, 80)", "marching_on({p}, 200)", "marched_on({p}, 200)", "marched_anew({p}, 200)",
                "company({e})", "fight_side({e})", "fight_odds({e})", "fight_odds({p})", "fight_hours({e})", "needed({e}, 1)", "catch_hours({e})", "easiest_enemy_within(40)", "strength_of({e})", "men_of({e})", "in_view({e})", "seen_ago({e})", "gone({e})", "doing_of({e})",
                "toward_of({e})", "where_of({e})", "pace_of({e})", "in_battle_of({e})", "joins_army({e})", "distance(me, {e})", "hours_to({e})", "hours_to({p})", "within({p}, 10)", "side_strength({p})", "side_strength(me)", "camp_strength({p})", "siege_strength({p})", "inside_strength({p})",
                "besieger({p})", "besieged({p})", "our_siege({p})", "decides_siege({p})", "siege_unled({p})", "camp_battle({p})", "storm_hours({p})", "storm_relief({p})", "storm_clear({p}, 0.25)", "storm_whole({p})", "storm_reach({p})", "storm_others({p})", "storm_need({p})", "storm_odds({p})",
                "would_hold({p}, 40)", "would_hold_within({p}, 24)", "would_hold_against({p}, {e})", "nearest_fort()", "nearest_own_fort()", "nearest_supply()", "guard_elsewhere({p})", "guard_shelter({p}, 12, 0)", "shelter_for(24)", "shelter_from(24)", "fall_back(40)", "refuge({p}, 40)",
                "strength_out()", "lords_near({p}, 40)", "group_strength({p}, 40)", "group_within({p}, 40)", "mates()", "mates_strength({p}, 40)", "behind_walls({e})", "would_attack({e}, me)", "would_flee(me, {e})"
            };

            private void OldQuestions()
            {
                var rnd = new Random(4242);
                var said = Old.ToDictionary(q => q, q => new StringBuilder());
                for (int k = 0; k < 36; k++)
                {
                    Load();
                    SaferLand l = Land(rnd.Next(24));
                    PartyRow me = l.Ours("me", "Grishnakh", 700 + rnd.Next(1500), SaferLand.DaleX - 2, SaferLand.DaleY), other = l.Ours("other", "Radbug", 400 + rnd.Next(900), SaferLand.HomeX + rnd.Next(60), SaferLand.HomeY + rnd.Next(60));
                    l.Ours("third", "Snaga", 300 + rnd.Next(900), SaferLand.DaleX - rnd.Next(40), SaferLand.DaleY - rnd.Next(40));
                    l.Inside[Dale] = (rnd.Next(800), rnd.Next(600), rnd.Next(100), rnd.Next(100));
                    if (k % 3 != 0) l.Camp(Dale, me);
                    var foes = new List<PartyRow>();
                    for (int i = 0, n = 3 + rnd.Next(8); i < n; i++)
                    {
                        bool west = rnd.Next(3) == 0;
                        PartyRow p = l.Enemy("e" + i, SaferLand.Names[i], 200 + rnd.Next(1500), (west ? SaferLand.HomeX : SaferLand.DaleX) + rnd.Next(-120, 120), (west ? SaferLand.HomeY : SaferLand.DaleY) + rnd.Next(-120, 120), rnd.Next(3) == 0 ? "elves" : "player_k");
                        p.Speed = 3 + rnd.Next(30) / 10f;
                        foes.Add(p);
                        switch (rnd.Next(9))
                        {
                            case 0: l.Heads(p, Dale, "DefendSettlement"); break;
                            case 1: l.Heads(p, Home, "BesiegeSettlement"); break;
                            case 2: l.Army(p, 200 + rnd.Next(400), 200 + rnd.Next(400)); break;
                            case 3: if (p.Faction == "player_k") { p.InSettlement = Dale; p.X = SaferLand.DaleX; p.Y = SaferLand.DaleY; } break;
                            case 4: l.Fight(p, l.Put("d" + i, "Dwarf " + i, "dwarves", 300 + rnd.Next(500), p.X, p.Y)); break;
                            case 5: p.Kind = "bandit"; p.Faction = "looters"; break;
                        }
                    }
                    if (k % 4 == 1) { PartyRow s = l.Enemy("sieger", "Denethor", 500 + rnd.Next(900), SaferLand.HomeX + 1, SaferLand.HomeY); l.Camp(Home, s); foes.Add(s); }
                    Decide(l);
                    int id = Give(l, me, "besiege", Dale), guard = Give(l, other, "defend", Home);
                    Hours(l, 2);
                    foreach (PartyRow p in foes.Where(p => rnd.Next(4) == 0).ToList()) { l.Hidden.Add(p.Id); p.X += 30; }
                    Hours(l, 1 + rnd.Next(30));
                    World w = Runner.WorldFor(Brain.Latest);
                    foreach (var (run, who) in new[] { (id, "me"), (guard, "guard") })
                    {
                        ToolInstance t = Runner.All().FirstOrDefault(x => x.Id == run);
                        if (t == null) continue;
                        foreach (string q in Old)
                        {
                            StringBuilder to = said[q];
                            foreach (string p in q.Contains("{p}") ? new[] { Dale, Home, "castle_north" } : new[] { "" })
                                foreach (string e in q.Contains("{e}") ? foes.Take(5).Select(f => f.Id).ToArray() : new[] { "" })
                                {
                                    t.Memory["pp"] = p;
                                    t.Memory["ee"] = e;
                                    string got;
                                    try { got = Shown(Expr.Parse(q.Replace("{p}", "pp").Replace("{e}", "ee")).Eval(Runner.ScopeOf(run, w))); }
                                    catch (Exception x) { got = x.GetType().Name; }
                                    to.Append(k).Append(' ').Append(who).Append(' ').Append(p).Append(' ').Append(e).Append(": ").Append(got).Append('\n');
                                }
                        }
                        t.Memory.Remove("pp");
                        t.Memory.Remove("ee");
                    }
                }
                foreach (string q in Old) Marked("contract, What an order can ask", q, q.Replace("{p}", "a place").Replace("{e}", "an enemy") + " gives exactly what it gave, in 36 worlds", said[q].ToString());
            }

            /// <summary>
            /// Sieges, reliefs and gatherings without any of the new options, walked through hour by hour among enemies who come and go: every move they gave, and how they ended. What they tell isn't held here (other
            /// units write those words anew).
            /// </summary>
            private void OldOrders()
            {
                var then = Runner.ThenSink;
                var ends = new StringBuilder();
                Runner.ThenSink = (id, next) => ends.Append(" then ").Append(next?["do"]).Append(' ').Append(next?["at"]);
                try
                {
                    var rnd = new Random(99);
                    foreach (string tool in new[] { "besiege", "relieve", "gather" })
                        for (int k = 0; k < 8; k++)
                        {
                            Load();
                            var told = new StringBuilder();
                            SaferLand l = Land(rnd.Next(24));
                            string at = tool == "besiege" ? Dale : Home;
                            (float X, float Y) p0 = tool == "besiege" ? (SaferLand.DaleX, SaferLand.DaleY) : (SaferLand.HomeX, SaferLand.HomeY);
                            PartyRow me = l.Ours("me", "Grishnakh", 600 + rnd.Next(1400), p0.X - (tool == "gather" ? 0 : 5 + rnd.Next(40)), p0.Y + (tool == "gather" ? 0 : rnd.Next(30)));
                            PartyRow other = l.Ours("other", "Radbug", 300 + rnd.Next(900), p0.X - 10 - rnd.Next(30), p0.Y - rnd.Next(30));
                            if (tool == "gather") { me.ArmyLeader = other.ArmyLeader = me.Id; }
                            l.Inside[Dale] = (rnd.Next(300), rnd.Next(200), 0, 0);
                            if (tool == "relieve") l.Camp(Home, l.Enemy("sieger", "Denethor", 500 + rnd.Next(1500), SaferLand.HomeX + 1, SaferLand.HomeY));
                            Decide(l);
                            var settings = new List<(string, double)>();
                            if (tool == "besiege" && k % 2 == 0) { settings.Add(("withdraw_on_relief", 0.5 + rnd.NextDouble())); settings.Add(("storm_guard", 0)); }
                            if (tool == "relieve" && k % 2 == 0) settings.Add(("strike_at", 0.5 + rnd.NextDouble() * 2));
                            if (tool != "besiege") settings.Add(("wait_hours", 20 + rnd.Next(20)));
                            _moves.Clear();
                            ends.Clear();
                            int first = Give(l, me, tool, at, new[] { other.Id }, settings.ToArray()), second = tool == "gather" ? -1 : Give(l, other, tool, at, settings.ToArray());
                            int read = 0;
                            for (int h = 0; h < 45; h++)
                            {
                                if (rnd.Next(5) == 0) { PartyRow e = l.Enemy("n" + h, SaferLand.Names[h % 32], 200 + rnd.Next(1200), p0.X + rnd.Next(-90, 90), p0.Y + rnd.Next(-90, 90)); if (rnd.Next(2) == 0) l.Heads(e, at); }
                                if (rnd.Next(9) == 0 && l.Parties.FirstOrDefault(p => p.Id.StartsWith("p_n")) is PartyRow off) l.Parties.Remove(off);
                                Walk(l, me, first);
                                if (second > 0) Walk(l, other, second);
                                foreach (PartyRow e in l.Parties.Where(p => p.Id.StartsWith("p_n") && p.Doing == "GoToSettlement")) Step(e, p0.X + 2, p0.Y + 2);
                                Hours(l, 1);
                                told.Append(h).Append(':');
                                for (; read < _moves.Count; read++) told.Append(' ').Append(_moves[read].Key == first ? "me" : "other").Append(' ').Append(_moves[read].Value.Verb).Append(' ').Append(_moves[read].Value.Party ?? _moves[read].Value.Place);
                                told.Append(Goes(first) ? "" : " me over").Append(second > 0 && !Goes(second) ? " other over" : "").Append(ends).Append('\n');
                                ends.Clear();
                            }
                            Marked("besiege.pull-back, relieve.pull-back, gather.pull-back", "order " + tool + " " + (k + 1), "a " + tool + " order without the new options gives the very moves it gave, for 45 hours", told.ToString());
                        }
                }
                finally { Runner.ThenSink = then; }
            }

            private static void Step(PartyRow p, double x, double y)
            {
                double dx = x - p.X, dy = y - p.Y, d = Math.Sqrt(dx * dx + dy * dy), go = Math.Min(d, 3.3);
                if (d < 0.01) return;
                p.X += (float)(dx / d * go);
                p.Y += (float)(dy / d * go);
            }

            /// <summary>He does this hour what his order last told him, as plainly as can be: rides, camps, goes in, strikes.</summary>
            private void Walk(SaferLand l, PartyRow p, int id)
            {
                Move m = Last(id);
                SettlementRow h = m.Place == null ? null : l.Shot().SettlementById[m.Place];
                if (m.Verb != "besiege" && p.Besieging != null)
                {
                    string place = p.Besieging;
                    p.Besieging = p.TargetSettlement = null;
                    p.Doing = "Hold";
                    if (l.Camps.TryGetValue(place, out string lead) && lead == p.Id) { l.Camps.Remove(place); if (l.Parties.FirstOrDefault(o => o.Besieging == place) is PartyRow next) l.Camps[place] = next.Id; }
                }
                if (m.Verb == "engage" && l.Parties.FirstOrDefault(o => o.Id == m.Party) is PartyRow foe) Step(p, foe.X, foe.Y);
                if (h == null) return;
                if (p.InSettlement != null && m.Verb != "enter") p.InSettlement = null;
                double d = Math.Sqrt((p.X - h.X) * (p.X - h.X) + (p.Y - h.Y) * (p.Y - h.Y));
                if (d > 2.5) { Step(p, h.X, h.Y); return; }
                if (m.Verb == "enter") p.InSettlement = m.Place;
                if (m.Verb == "besiege" && p.Besieging == null)
                {
                    p.Besieging = p.TargetSettlement = m.Place;
                    p.Doing = "BesiegeSettlement";
                    if (!l.Camps.ContainsKey(m.Place)) l.Camps[m.Place] = p.Id;
                }
            }
        }

        /// <summary>For the domain that finds the game's own types (SaferCountLoad).</summary>
        internal static List<string> SaferCountLoadLines(string root) => SaferCounts.LoadBySave(root);
    }

    /// <summary>The load of a save's hosts as the game does it (CarryOn.AtLoad), in a domain that has the game's DLLs. Each line it returns is a check: "+" or "-", then its words.</summary>
    internal sealed class SaferCountLoad : MarshalByRefObject
    {
        public string[] Go(string root)
        {
            InstalledGame.Find();
            try { return Program.SaferCountLoadLines(root).ToArray(); }
            catch (Exception e) { return new[] { "-reports.host-kept: a save could be loaded as the game does it: " + e.ToString().Replace("\r\n", " | ") }; }
        }
    }
}
