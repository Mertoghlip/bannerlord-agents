using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.Tools
{
    /// <summary>
    /// One move for the game's thread: a verb and what it acts on (a holding, a party, or a point for toward). R: for
    /// patrol, how far from the holding the lord may roam (the tool's own radius setting); 0 leaves it to the game.
    /// </summary>
    internal struct Move
    {
        public string Verb, Place, Party;
        /// <summary>The party a step's attack or escort was sent at, when Party may be the leader of the army it marched in (Dec 24, Runner.WithWhom); null for any other move.</summary>
        public string Aim;
        public float X, Y, R;
        /// <summary>For a patrol kept within R (0.19, harass's stand-off): the least distance from the holding's gate it keeps; 0 leaves it at a quarter of R.</summary>
        public float R0;
        /// <summary>
        /// A step of a longer tool (0.17.4): its state has rules to leave it, so a move that ends on the game's side (supply) hands back to
        /// those rules (Runner.StepDone, which makes "arrived" true) instead of ending the tool, as it does for the supply order itself.
        /// </summary>
        public bool Step;
        /// <summary>It goes at its party to fight it, whatever its verb (Dec 30, Runner.Strikes): the game's side holds such a one back from me as it does an attack (Orders.GoesAtMe).</summary>
        public bool Fights;

        public bool Same(Move o) => Verb == o.Verb && Place == o.Place && Party == o.Party && Math.Abs(R - o.R) < 0.01f && Math.Abs(R0 - o.R0) < 0.01f
                                    && ((Verb != "toward" && Verb != "post" && Verb != "shadow") || (Math.Abs(X - o.X) < 1f && Math.Abs(Y - o.Y) < 1f));

        public override string ToString() => Verb + (Place != null ? " " + Place : "") + (Party != null ? " " + Party : "") + (Verb == "toward" || Verb == "post" || Verb == "shadow" ? " (" + X + ", " + Y + ")" : "")
                                             + (R > 0 ? " within " + R : "") + (R0 > 0 ? " from " + R0 : "");
    }

    /// <summary>A tool order as the game's thread checked it: ids only, so the worker can run it.</summary>
    internal sealed class ToolOrder
    {
        public string Tool, Lord, LordName, Party, At, Target, Why, Source = "agent", Words;
        /// <summary>The watched realm whose lord holds it (null: the first realm's; since 0.8).</summary>
        public string Realm;
        public readonly List<string> Lords = new List<string>();
        /// <summary>The holdings a tool that takes "places" works through, in the order given (0.13, docs/PLAN-0.13.md A2).</summary>
        public readonly List<string> Places = new List<string>();
        public readonly Dictionary<string, double> Settings = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        public JObject Then;
        public int Poke = -1;
        /// <summary>The options my starting values put in (Dec 30, OrderStarts): only orders out of my lieutenant's answers have any.</summary>
        public readonly List<string> Starts = new List<string>();
        /// <summary>
        /// The tool itself (0.13): ours from the library, or the agent's own (kept or one-off), the very version the order was given
        /// with, so an order keeps its version when the tool is changed later. Null: the library's tool by name.
        /// </summary>
        public ToolDef Def;
        /// <summary>The tool run's id, once the game's thread started it (the receipt names it).</summary>
        public int Id;
        /// <summary>A guard order its lord went on by himself when the one before ended (orders.goes-on-guard), and what that was, for whoever is shown it; null for an order given.</summary>
        public string ByItself;
        /// <summary>Our siege order for the very place its lord is camped at as it is given, by the game itself (OrderRules.StaysInCamp): he stays in the camp.</summary>
        public bool InCamp;
        /// <summary>The in-game hour at which the game was asked so (NaN: it was not). The realm's last hourly picture may be older and show otherwise (Runner.PictureBehind).</summary>
        public double CampAsOf = double.NaN;

        /// <summary>The order's every part (its tool, place, target, lords, settings and next order), to tell the same order given again (0.12.0).</summary>
        public string Signature()
        {
            string lords = string.Join(",", Lords.OrderBy(x => x, StringComparer.Ordinal));
            string settings = string.Join(",", Settings.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
                                                       .Select(kv => kv.Key.ToLowerInvariant() + "=" + kv.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
            // the places in their order, and the tool's own version (0.13: an agent's tool changed and given again is a new order)
            return string.Join("|", Tool, Def != null ? Def.Author + "/" + Def.VersionText : "", At ?? "", Target ?? "", lords, string.Join(",", Places), settings, Then?.ToString(Newtonsoft.Json.Formatting.None) ?? "");
        }
    }

    internal sealed class ToolInstance
    {
        public int Id;
        /// <summary>The agent whose lord holds it: the tool lives in its orders in force (RealmAgent.Tools, since 0.9).</summary>
        public RealmAgent Owner;
        public ToolOrder Order;
        public ToolDef Def;
        public readonly Dictionary<string, double> Settings = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, object> Memory = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        public string State;
        public double StateSince, Started;
        public bool Entered, Finished;
        /// <summary>A copy of a running order, made to ask what its rules would do (Scope.CopyOf): nothing it does is told, noted or counted.</summary>
        public bool Tried;
        /// <summary>The hour (its world's) in which the rules every order carries were last asked about its lord: help, shelter, food (Step).</summary>
        public double AskedAt = double.NaN;
        /// <summary>0.27.6: upgraded at a load to the library's version (Resume): its first hour gives any starting value the new version has and the save's memory lacks.</summary>
        public bool FillInit;
        /// <summary>A run upgraded at this load whose step the new version no longer has (Dec 24): it takes the first step anew at its next hour, with that step's own move.</summary>
        public bool StartOver;
        /// <summary>0.24.6: the lord was told to be held in a raid the game began (said once a raid).</summary>
        public bool RaidTold;
        /// <summary>
        /// Module 0.27.7 (the language's idle_at and idle_hours): the holding the lord has stayed inside, and since when with no siege of it and no battle of his
        /// (NaN: not inside one); kept every hour by the runner for every order, carried in the save's orders file.
        /// </summary>
        public string IdleAt;
        public double IdleSince = double.NaN;
        /// <summary>
        /// Dec 7 (KNOWN-FAULTS 1): the castle or town a guard or harasser last came out of after sheltering in it under his order's own rules, and when (NaN: none, or
        /// he has gone into shelter since). The lords who came out of the same holding within an hour of each other count together outside (Runner.OutWith). Not saved:
        /// after a load they count apart until they shelter and come out again.
        /// </summary>
        public string OutOf;
        public double OutAt = double.NaN;
        public Move Current, Pending;
        public bool HasCurrent, HasPending;
        /// <summary>The move in force was a step that the game's side has finished (0.17.4, StepDone): "arrived" is true until the next move.</summary>
        public bool MoveDone;
        /// <summary>The safety rule: where the lord shelters and from whom (Running: no refuge would hold, so it falls back outside); or where it buys food.</summary>
        public string Shelter, ShelterFrom, SupplyAt;
        /// <summary>The relief rule (0.13.15): the fight the lord rides to relieve (its battle's key) and the enemy party he strikes there.</summary>
        public string ReliefOf, ReliefTarget;
        public bool Running;
        public double AsideSince;
        public int Steps;
        public string LastStep;
        /// <summary>Where and since when the lord has stood still on his way (NaN: moving, or not on his way), and the stand already told.</summary>
        public float StillX, StillY;
        public double StillSince = double.NaN, StallTold = double.NaN;
        /// <summary>0.25.0 (item 2): the step toward a reachable point along the way tried once a stand (NaN: none going), and whether this stand has had it.</summary>
        public double DetourUntil = double.NaN;
        public bool DetourTried;
        public float DetourX, DetourY;
        /// <summary>0.25.0 (item 7): the danger range (hours, and the floor in map units) the lord had when he went into shelter, kept until he comes out.</summary>
        public double ShelterReach = double.NaN, ShelterFloor = double.NaN;
        /// <summary>0.25.0 (item 1): a food trip's best distance to its market and when it was last closer; the food the game's side bought at the gate (-1: not yet).</summary>
        public double SupplyBest = double.NaN, SupplyBestAt = double.NaN;
        public int FoodBought = -1;
        /// <summary>Dec 7 (KNOWN-FAULTS 44): the lord's food when the trip began (items carried and days; -1 not known), to judge the trip by his food, whoever bought it.</summary>
        public int FoodStartItems = -1, FoodStartDays = -1;
        /// <summary>0.25.0 (item 1): since when he has had no food, his men then, and whether his starving was told.</summary>
        public double HungrySince = double.NaN;
        /// <summary>The days of food he had when the agent was told that it runs low in his siege camp (-1: not told, or he has had more since).</summary>
        public int CampFoodTold = -1;
        public int HungryMen;
        public bool HungryTold;
        /// <summary>When the move now in force was given (0.13: a wait's hours count from it, and so does "arrived").</summary>
        public double MoveSince = double.NaN;
        /// <summary>The order's places as the language reads them (a list, 0.13), made once.</summary>
        public List<object> PlacesList, LordsList;
        /// <summary>An agent's own tool (0.13, docs/PLAN-0.13.md A5): its call-backs this in-game day, those held past the day's limit, and its hours in a row over the time limit.</summary>
        public long CallBackDay = long.MinValue;
        public int DayCallBacks, SlowHours;
        public double LastMs;
        /// <summary>An attack on the human player (0.17.3, CloseIn): the party it closes in on, the one it has struck, and since when its lord has been in position.</summary>
        public string CloseOn, Struck;
        public double CloseSince = double.NaN;
        /// <summary>His move at the player was held back when it was last looked at, since his army has retreated from him (Dec 30, Issue): it waits as Pending. Not saved: the first hour after a load sees it anew.</summary>
        public bool Rested;
        /// <summary>
        /// Dec 24: a run that ended with its lord standing at a place he was sent to (goto, gather's meeting place, harass's post): the move that took him there, and
        /// whether he is on his way back to it after a shelter or a food trip, or because the same order was given again.
        /// </summary>
        public Move Stand;
        public bool HasStand, GoingBack;
        /// <summary>The order has ended and handed its lord on: to his next order, to a guard order (OnGuard), or to the game (ReleaseSink). Nothing of it runs any more.</summary>
        public bool Left, OnGuard;
        /// <summary>The besieged place he sheltered in and came out of at its camp (Runner.AtTheCamp; null: none), and whether the siege his order leads was given up for the fight he rides to.</summary>
        public string Sally;
        public bool SiegeLeft;
        /// <summary>He holds because no holding was fit for him to guard when his order ended (Runner.GoOnGuard), or because the game refused that guard order.</summary>
        public bool Nowhere, GuardRefused;
        /// <summary>A guard put off is tried again from this hour on (NextRefused), without a word; NaN: at once (GuardDue).</summary>
        public double GuardFrom = double.NaN;
        /// <summary>A siege order's storm rule as it was last handed to the game (Dec 30), and why the storm guard last held the storm.</summary>
        public StormRule Storm;
        public string GuardWhy;
        /// <summary>His step's own move while a siege keeps him inside instead (Dec 30, StayInSiege); none when he makes it.</summary>
        public Move Kept;
        public bool HasKept;
        /// <summary>The sort of news, and the word for why, of the rule that ends the order now (Finish says it with where its lord goes).</summary>
        public string EndNews, EndReason;
        /// <summary>
        /// Whether his order has begun (Dec 30, orders.not-set-out): since when he should have set out (his order's hour, or the end of a step that let him wait), how far off what it names was then
        /// (NaN: not known) and where he stood, whether he has set out since, and the hour in which something last held him.
        /// </summary>
        public double BeginAt = double.NaN, BeginFrom = double.NaN, BeginHeld = double.NaN;
        public float BeginX = float.NaN, BeginY = float.NaN;
        public bool SetOut, BeginWaits;
        /// <summary>Whether the agent was told that it hasn't (once an order), whether somebody it waits for came or was on his way, and whether there is no way by land (looked up once).</summary>
        public bool BeginTold, SomeoneCame;
        public bool? NoWay;
        /// <summary>When a rule of his order last told the agent something, and whether one did in the hour in which something began to hold him (a guard's own rules for shelter tell of a siege, not of an enemy near).</summary>
        public double SaidAt = double.NaN;
        public bool HeldSaid;
        /// <summary>His order comes from a save made before Dec 30: nothing is told of whether it has begun (orders.older-version).</summary>
        public bool BeginOld;
        /// <summary>The siege of ours whose camp he left to ride to a fight, until he is back in it with no fight to ride to: he counts as gone from it (orders.help-from-camp).</summary>
        public string FromCamp;
        /// <summary>The order he was handed on to (Left), for a save made before the game's side has started it: it starts at his first hour after the load.</summary>
        public JObject Next;
        /// <summary>Its army has been told to break up in this game (Runner.BreaksUp). Not in a save: one made in that very hour may hold the army whole still.</summary>
        public bool Broke;
        /// <summary>He goes on guard at his next hour (GoOnGuard), with this said first: an order that ended where the realm's picture was not at hand.</summary>
        public string GuardDue;
        public readonly List<string> Held = new List<string>();
        /// <summary>
        /// The limit for pulling back as this hour's look found it (Dec 30, Runner.NoteLimit, for a relief and a gathering Runner.LimitLook; null: it doesn't count now), and for a siege for how many
        /// hourly looks running the higher of its two counts has met it, the last of them when, against which limit and within which hours.
        /// </summary>
        public PullBack Limit;
        public int LimitRun;
        public double LimitAt = double.NaN, LimitWas = double.NaN, LimitReach = double.NaN;
        /// <summary>Since when he stays in the camp for its storm although his limit is met (besiege.storms-instead; NaN: he doesn't).</summary>
        public double StormFrom = double.NaN;
    }

    /// <summary>A lord's limit for pulling back as his order's last hourly look found it (Dec 30, orders.limit-met).</summary>
    internal sealed class PullBack
    {
        /// <summary>The limit, and what is held against it now: the higher of the enemies within reach and the relief's odds, each as a share of our side.</summary>
        public double Limit, Share;
        /// <summary>For how many hourly looks running it has been met (0: it isn't).</summary>
        public int Hours;
        public World.Reach Reach;
        public string Place;
    }

    /// <summary>
    /// Runs every tool and move the agent (or the console) has given the watched realm's lords: once an in-game hour,
    /// after the hourly copy, each lord's rules are checked against the realm's own view (World) and its move changed
    /// when a rule fires. The moves are made on the game's thread (Orders.ToolMove); the call-backs become notices,
    /// so they reach the agent with the next poke. Three rules hold for every order, looked at each hour before its own, in this order (since Dec 25 by the ontology, unit order-any):
    /// - help (0.13.15): he rides to a fight of a lord of the realm's or an ally's that our side wins with those who can be there in time (ReliefPlans, Relief);
    /// - shelter: a held lord does not flee by himself (the game switches his quick reactions off), so when the danger to him is caution times our side by him, he goes into the
    ///   nearest castle or town and comes out when it has passed (Safety);
    /// - food: once his food would last less than the trip to the nearest market and a day and a half, he goes there to buy more (Supply).
    /// An order that is over starts the lord's next one or sends him on guard; he is never handed back to the game (Finish, GoOnGuard).
    /// Worker thread only (docs/TOOLS.md).
    /// </summary>
    internal static class Runner
    {
        // every tool by id, whoever holds it, for the game's messages about one (ended, adjusted); each agent keeps its own in RealmAgent.Tools
        private static readonly Dictionary<int, ToolInstance> ById = new Dictionary<int, ToolInstance>();
        private static int _lastId;

        // The game's thread, as the runner reaches it. The smoke test puts its own catchers here, so the runner can be
        // tried on a made-up world without the game.
        public static Action<int, Move> MoveSink = (id, m) => Background.ToMain.Enqueue(() => Orders.ToolMove(id, m));
        public static Action<int, string> ReleaseSink = (id, why) => Background.ToMain.Enqueue(() => Orders.ToolRelease(id, why));
        public static Action<int, JObject> ThenSink = (id, then) => Background.ToMain.Enqueue(() => Orders.ToolThen(id, then));
        /// <summary>A move that ended on the game's side (MoveEnded): its lord's next order starts; the hold is already over.</summary>
        public static Action<ToolOrder, JObject> NextSink = (o, then) => Background.ToMain.Enqueue(() => Orders.MoveThen(o.Lord, o.Realm, o.Source, o.Poke, then, o.ByItself));
        /// <summary>The army this run's lord leads breaks up now, before anything else that comes of his order (Dec 30, orders.goes-home): each of its lords goes on guard (Orders.OutOfArmies).</summary>
        public static Action<int> BreakSink = id => Background.ToMain.Enqueue(() => Orders.BreakArmy(id));
        /// <summary>The storm rules for the game's storm hook (StormGate is safe to write from the worker); a null party clears them all.</summary>
        public static Action<string, StormRule> StormSink = StormGate.Set;
        /// <summary>The engine rules for the siege drill (0.20.0, SiegeDrill, safe to write from the worker); a null party clears them all.</summary>
        public static Action<string, DrillRule> DrillSink = SiegeDrill.Set;

        public static int Count => ById.Count;

        /// <summary>Our tools whose carried runs take the library's current version at this load (0.17.4, set by Intervention before the runs resume).</summary>
        public static readonly HashSet<string> UpgradeAtLoad = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Did the last Resume give its run the library's version (UpgradeAtLoad)? Worker only (CarryOn counts them per realm).</summary>
        public static bool LastResumeUpgraded;

        /// <summary>
        /// The guards on an agent's own tool (0.13, docs/PLAN-0.13.md A5; to be confirmed in testing): at most CallBacksPerDay call-backs an
        /// in-game day (the rest are held and summed in one when the day is out); stopped when its own rules take over SlowMs of the helper's
        /// time an hour for SlowHoursToStop hours running. A tool changes state at most 3 times an hour (Rules), as ours do.
        /// Since 0.24.7 (Nov 25) only the tool's own part is timed: its starting values, its rules and the moves they choose (Step's own time),
        /// never the safety, relief, supply, stall and close-in rules and the move's issue that every order runs, ours as much as the agent's.
        /// Run 20261125-1457-C2: plain_engage, one state with the rule gone(target), was stopped at about 10 ms an hour, and a 30-lord muster at
        /// 40 to 80 ms, though their own rules are a few straight-line distances; the time was the built-in safety work around them.
        /// </summary>
        public const int CallBacksPerDay = 6, SlowHoursToStop = 3;
        public static double SlowMs = 5;

        public static void Reset()
        {
            if (ById.Count > 0) Diag.Event("tool", "cleared", new { count = ById.Count });
            ById.Clear();
            NamesSeen.Clear();
            LordsSeen.Clear();
            CloseTold.Clear();
            FoodFailed.Clear();
            ReceiptNotes.Clear();
            CampAttacks.Reset();
            Courses.Clear();
            CoursesNoted.Clear();
            EmptiedTold.Clear();
            Guards.Clear();
            Handed.Clear();
            Later.Clear();
            ShutIn.Clear();
            StormSink(null, null);
            DrillSink(null, null);
        }

        /// <summary>The names of the parties tools act on, kept for the call-back once a party is gone and the world no longer knows it.</summary>
        private static readonly Dictionary<string, string> NamesSeen = new Dictionary<string, string>();

        // 0.25.0 (item 29): the lord of each party tools act on, kept with its name, so a gone partner reads "Malthorn (prisoner)" and not the party's code
        private static readonly Dictionary<string, string> LordsSeen = new Dictionary<string, string>(StringComparer.Ordinal);

        private static void RememberName(string id, World w)
        {
            PartyRow r = id == null ? null : w.Party(id);
            if (r == null) return;
            string name = w.Name(id);
            if (name != id) NamesSeen[id] = name;
            if (r.Leader != null) LordsSeen[id] = r.Leader;
        }

        /// <summary>
        /// A party an order names, as the agent reads it (0.25.0, item 29; run 20261125-2341-C2: about 20 gone partners showed as the game's party codes, Malthorn's in 66
        /// reports, hiding that he was a prisoner): in the realm's view, its name and [the id orders use]; gone, the last name the realm knew with "(prisoner)" when its
        /// lord is held, else "(no party now)".
        /// </summary>
        internal static string PartyText(string id, World w)
        {
            if (id == null) return "none";
            if (w.Party(id) != null || w.Holding(id) != null) return w.Name(id) + " [" + w.Tag(id) + "]";
            string name = NamesSeen.TryGetValue(id, out string known) ? known : w.Name(id);
            string lord = LordsSeen.TryGetValue(id, out string l) ? l : null;
            bool held = lord != null && w.S.Captives != null && w.S.Captives.Any(c => c.Hero == lord);
            if (name == id && lord != null) name = w.S.Captives?.FirstOrDefault(c => c.Hero == lord)?.Name ?? name;
            if (name == id) return "a party no longer in your view (no party now)";
            return name + (held ? " (prisoner)" : " (no party now)");
        }

        /// <summary>A fresh id for a tool instance (game's thread, when it takes an order).</summary>
        public static int NewId() => System.Threading.Interlocked.Increment(ref _lastId);

        public static ToolInstance ForParty(string partyId) => ById.Values.FirstOrDefault(t => t.Order.Party == partyId);

        /// <summary>A harasser who was in our camp goes back to harassing when the siege is given up (harass.after-siege): his order doesn't end with it.</summary>
        private static bool HarassesOn(ToolInstance t) => t.Def.Author == "ours" && string.Equals(t.Def.Name, "harass", StringComparison.OrdinalIgnoreCase);

        /// <summary>An order in force that is our guard (defend) or harass order (0.25.5: lords inside one holding with these orders count each other).</summary>
        public static bool GuardOrHarass(ToolInstance t)
        {
            if (t == null || t.Finished) return false;
            string name = t.Def?.Name ?? t.Order?.Tool;
            return string.Equals(name, "defend", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "harass", StringComparison.OrdinalIgnoreCase);
        }

        public static List<ToolInstance> All() => ById.Values.ToList();

        // ---------- messages from the game's thread ----------

        /// <summary>The game's thread took a tool order (the lord is held): start it, with the latest view if there is one.</summary>
        public static void Start(int id, ToolOrder o)
        {
            // the very tool the order was given with (0.13: an agent's own, kept or one-off, at its version), else ours by name
            ToolDef def = o.Def ?? Library.Get(o.Tool);
            if (def == null) { Diag.Alarm("tool_unknown", "A tool order named a tool that does not exist: " + o.Tool + "."); return; }
            foreach (ToolInstance old in ById.Values.Where(t => t.Order.Party == o.Party && t.Id != id).ToList())
            {
                ById.Remove(old.Id);
                old.Owner?.Tools.Remove(old.Id);
                StormSink(old.Order.Party, null);
                DrillSink(old.Order.Party, null);
                Diag.Event("tool", "replaced", new { id = old.Id, by = id, lord = o.Lord, tool = old.Def.Name });
                Outcomes.End(old.Id, "replaced", "replaced by a new order", RowOf(old), Diag.Hours);
            }
            // the named realm's own agent (or the smoke test's stand-in), never the first one listed: a tool for a realm with no
            // agent would otherwise run on another realm's agent, its view and its call-backs (found Oct 22, planning the
            // lieutenant). An order naming no realm (a test's) keeps the first agent, as Agents.For says.
            RealmAgent owner = o.Realm == null ? Agents.For(null) : Agents.Serving(o.Realm);
            if (owner == null)
            {
                Diag.Alarm("tool_no_agent", "A " + def.Name + " order for " + o.Lord + " came for a realm no agent serves (" + o.Realm + "); the lord is let go.");
                ReleaseSink(id, "no agent serves that realm");
                return;
            }
            Handed.TryRemove(id, out _);   // an ended run started again under its id: nothing it was handed on to comes any more
            Guards.TryRemove(id, out _);
            var t = new ToolInstance { Id = id, Order = o, Def = def, Started = Diag.Hours, Owner = owner };
            foreach (SettingDef s in def.Settings.Values) t.Settings[s.Name] = o.Settings.TryGetValue(s.Name, out double v) ? Math.Max(s.Min, Math.Min(s.Max, v)) : s.Default;
            ById[id] = t;
            owner.Tools[id] = t;
            Diag.Count("tool:started");
            Diag.Count("tool started:" + def.Name);
            Diag.Event("tool", "started", new { id, tool = def.Name, version = def.VersionText, author = def.Author, lord = o.Lord, party = o.Party, at = o.At, target = o.Target, lords = o.Lords.ToList(), places = o.Places.ToList(), settings = new Dictionary<string, double>(t.Settings), then = o.Then?.ToString(Newtonsoft.Json.Formatting.None), poke = o.Poke, source = o.Source });
            Outcomes.Started(t, RowOf(t), Diag.Hours);
            // 0.24.6 (Nov 25): an order that switches the safety off says so (run 20261125-0020-C2: a lord sent with caution 0 was caught on the way).
            // Dec 7 (KNOWN-FAULTS 57: 451 such warnings in the facts run, 9 wakes with nothing else in them): said in the order's own receipt, not as news that wakes the agent
            bool cautionOff = def.Safety && (t.Settings.TryGetValue("caution", out double cz) || o.Settings.TryGetValue("caution", out cz)) && cz <= 0;
            if (cautionOff && def.OwnShelter) NoteForReceipt(id, (o.LordName ?? o.Lord) + "'s " + def.Name + " order has caution 0, so only its own bar for shelter counts: shelter_at " + ToolDef.Num(t.Settings.TryGetValue("shelter_at", out double own) ? own : 0) + " (caution counts when it is above 0 and lower than that)");
            else if (cautionOff) NoteForReceipt(id, (o.LordName ?? o.Lord) + "'s " + def.Name + " order has caution 0, so he never shelters, whatever comes near him (its usual value is 1.5; adjust changes it)");
            Snapshot s0 = owner.Latest ?? Brain.LatestFor(o.Realm);
            if (s0 != null && s0.Watched != null)
            {
                World w = WorldFor(s0, t);
                w.FirstLook = true;
                Step(t, w);
                if (OutOfSiege(t, w) is string leaves) NoteForReceipt(id, TakeReceiptNote(id) is string before ? before + ". " + leaves : leaves);
                if (LimitNow(t, w) is string within) NoteForReceipt(id, TakeReceiptNote(id) is string said ? said + ". " + within : within);
            }
        }

        /// <summary>
        /// A lord inside a besieged castle or town who waits for others at that very place (gather), or stays by a lord who is inside it too (follow, reserve, join), waits inside (Dec 30,
        /// orders.out-of-a-siege): the game takes a lord out of the gate for a move to a point near it, and for riding along with a party that stands in it. His step's own move is kept,
        /// and given as soon as the siege is over, or the lord he stays by goes out.
        /// </summary>
        private static void StayInSiege(ToolInstance t, PartyRow me, World w)
        {
            if (t.HasPending) t.HasKept = false;   // a move chosen this hour, whatever it was before
            else if (!t.HasKept && !t.HasCurrent) return;
            if (t.Finished || t.Shelter != null || t.SupplyAt != null || t.ReliefOf != null || t.GoingBack) return;
            Move m = t.HasPending ? t.Pending : t.HasKept ? t.Kept : t.Current;
            SettlementRow shut = Shut(me, w);
            bool stays = shut != null && (m.Verb == "near" ? m.Place == shut.Id : (m.Verb == "follow" || m.Verb == "shadow" || m.Verb == "join") && m.Party != null && w.Party(m.Party)?.InSettlement == shut.Id);
            if (stays)
            {
                t.Kept = m;
                t.HasKept = true;
                t.Pending = new Move { Verb = "enter", Place = shut.Id };
                t.HasPending = true;
            }
            else if (t.HasKept)
            {
                t.HasKept = false;
                t.Pending = m;
                t.HasPending = true;
            }
        }

        /// <summary>
        /// What an order's answer says of a lord whom it takes out of a besieged castle or town (Dec 30, orders.out-of-a-siege); null when it doesn't. The move he is given first decides: one
        /// to another place, or one carried out outside, as attacking, watching and patrolling are.
        /// </summary>
        private static string OutOfSiege(ToolInstance t, World w)
        {
            if (t.Finished || !(Shut(w.Party(t.Order.Party), w) is SettlementRow shut) || !MoveNow(t, out Move m) || m.Verb == null) return null;
            // one sent to relieve another place while our side is too weak for it waits inside (relieve.waits-in-place), and goes out later
            bool later = m.Verb == "hold" && t.Def.Name == "relieve" && t.Order.At != null && t.Order.At != shut.Id;
            if (!later && (m.Verb == "hold" || m.Verb == "wait")) return null;
            bool within = m.Place == shut.Id && (m.Verb == "enter" || m.Verb == "goto" || m.Verb == "near" || m.Verb == "supply" || m.Verb == "recruit" || m.Verb == "tour" || m.Verb == "sell" || m.Verb == "buy")
                          || (m.Verb == "follow" || m.Verb == "join") && w.Party(m.Party)?.InSettlement == shut.Id;
            if (within) return null;
            float camp = w.Siege(shut.Id)?.Attackers ?? 0;
            return (t.Order.LordName ?? t.Order.Lord) + " is inside " + (shut.Name ?? shut.Id) + ", which is besieged" + (camp > 0 ? " (the camp's strength is " + Text.N((int)Math.Round(camp)) + ")" : "")
                   + (later ? ": he waits inside, and goes out past the besiegers once " + (!w.Besieged(w.Holding(t.Order.At)) ? w.Name(t.Order.At) + " is besieged and " : "") + "our side is strong enough" : ": this order takes him out of it, " + (m.Verb == "engage" && w.Party(m.Party)?.Besieging == shut.Id ? "at the besiegers" : "past the besiegers"));
        }

        // what an order's start has to say in its own receipt (Dec 7, KNOWN-FAULTS 57), by tool run, until the receipt takes it (worker thread, as the receipt)
        private static readonly Dictionary<int, string> ReceiptNotes = new Dictionary<int, string>();

        private static void NoteForReceipt(int id, string text)
        {
            // an order given by hand has no receipt: its note is dropped with the oldest once a few are waiting
            if (ReceiptNotes.Count >= 64) ReceiptNotes.Clear();
            ReceiptNotes[id] = text;
            Diag.Event("tool", "receipt note", new { id, text });
        }

        /// <summary>
        /// A started order's note for its receipt (Dec 7, KNOWN-FAULTS 57), taken once: the receipt is written after the order's start on the helper's one thread (the
        /// start goes on the urgent lane), so the note is there by then. Null for none.
        /// </summary>
        public static string TakeReceiptNote(int toolRun)
        {
            if (toolRun <= 0 || !ReceiptNotes.TryGetValue(toolRun, out string text)) return null;
            ReceiptNotes.Remove(toolRun);
            return text;
        }

        // ---------- carried across a reload of the same save (0.13.5, CarryOn) ----------

        /// <summary>A tool run's id from an earlier session carried on now: new runs are numbered past it (any thread).</summary>
        public static void NoteUsedId(int id)
        {
            int seen;
            while ((seen = _lastId) < id && System.Threading.Interlocked.CompareExchange(ref _lastId, id, seen) != seen) { }
        }

        /// <summary>
        /// A tool run as it stands, for the save's carry-on file (CarryOn): its order, the very definition it runs, its settings, its state
        /// and remembered values, the move in force and the safety and food rules' places. Null when there is no such run.
        /// </summary>
        public static JObject Export(int id)
        {
            // an order that has ended and left its lord standing is kept too: he holds it, and what holds under any order holds for him after the load as before
            if (!ById.TryGetValue(id, out ToolInstance t) || (t.Left && t.Next == null) || t.Def?.Json == null || t.State == null) return null;
            ToolOrder o = t.Order;
            var settings = new JObject();
            foreach (var kv in o.Settings) settings[kv.Key] = kv.Value;
            var live = new JObject();
            foreach (var kv in t.Settings) live[kv.Key] = kv.Value;
            return new JObject
            {
                ["id"] = t.Id, ["owner"] = t.Owner?.Config?.ChannelDir, ["realm"] = t.Owner?.Realm ?? o.Realm,
                ["def"] = new JObject
                {
                    ["json"] = t.Def.Json, ["name"] = t.Def.Name, ["author"] = t.Def.Author, ["version"] = t.Def.Version, ["written_at"] = t.Def.WrittenAt, ["one_off"] = t.Def.OneOff,
                    ["hash"] = t.Def.Hash, ["given_with"] = o.Def != null
                },
                ["order"] = new JObject
                {
                    ["tool"] = o.Tool, ["lord"] = o.Lord, ["lord_name"] = o.LordName, ["party"] = o.Party, ["at"] = o.At, ["target"] = o.Target, ["why"] = o.Why, ["source"] = o.Source,
                    ["words"] = o.Words, ["by_itself"] = o.ByItself, ["realm"] = o.Realm, ["lords"] = new JArray(o.Lords), ["places"] = new JArray(o.Places), ["settings"] = settings, ["starts"] = new JArray(o.Starts), ["then"] = o.Then, ["poke"] = o.Poke
                },
                ["settings"] = live, ["memory"] = ToJson(new Dictionary<string, object>(t.Memory, StringComparer.OrdinalIgnoreCase)),
                ["finished"] = t.Finished, ["stand"] = t.HasStand ? MoveJson(t.Stand) : null, ["going_back"] = t.GoingBack, ["guard_due"] = t.GuardDue,
                ["next"] = t.Next, ["on_guard"] = t.OnGuard, ["nowhere"] = t.Nowhere, ["guard_refused"] = t.GuardRefused, ["guard_from"] = double.IsNaN(t.GuardFrom) ? null : (JToken)t.GuardFrom, ["from_camp"] = t.FromCamp,
                ["shelter_reach"] = Num(t.ShelterReach), ["shelter_floor"] = Num(t.ShelterFloor), ["supply_best"] = Num(t.SupplyBest), ["supply_best_at"] = Num(t.SupplyBestAt), ["food_bought"] = t.FoodBought,
                // an order from before these fields keeps none, so that it stays one after the next save too
                ["begin_told"] = t.BeginOld ? JValue.CreateNull() : new JValue(t.BeginTold), ["begin_from"] = Num(t.BeginFrom), ["begin_at"] = Num(t.BeginAt), ["begin_x"] = Num(t.BeginX), ["begin_y"] = Num(t.BeginY),
                ["begin_waits"] = t.BeginWaits, ["set_out"] = t.SetOut, ["someone_came"] = t.SomeoneCame, ["held_said"] = t.HeldSaid,
                ["hungry_since"] = Num(t.HungrySince), ["hungry_men"] = t.HungryMen, ["hungry_told"] = t.HungryTold, ["raid_told"] = t.RaidTold,
                ["detour_until"] = Num(t.DetourUntil), ["detour_tried"] = t.DetourTried, ["detour_x"] = t.DetourX, ["detour_y"] = t.DetourY,
                ["close_on"] = t.CloseOn, ["struck"] = t.Struck, ["close_since"] = Num(t.CloseSince),
                ["state"] = t.State, ["state_since"] = Num(t.StateSince), ["started"] = Num(t.Started), ["move_since"] = Num(t.MoveSince),
                ["current"] = t.HasCurrent ? MoveJson(t.Current) : null, ["pending"] = t.HasPending ? MoveJson(t.Pending) : null, ["kept"] = t.HasKept ? MoveJson(t.Kept) : null,
                ["shelter"] = t.Shelter, ["shelter_from"] = t.ShelterFrom, ["supply_at"] = t.SupplyAt, ["running"] = t.Running, ["aside_since"] = Num(t.AsideSince),
                ["fill_init"] = t.FillInit ? true : (bool?)null, ["relief_of"] = t.ReliefOf, ["relief_target"] = t.ReliefTarget, ["siege_left"] = t.SiegeLeft, ["sally"] = t.Sally,
                ["steps"] = t.Steps, ["last_step"] = t.LastStep, ["still_x"] = t.StillX, ["still_y"] = t.StillY, ["still_since"] = Num(t.StillSince), ["stall_told"] = Num(t.StallTold),
                ["call_back_day"] = t.CallBackDay, ["day_call_backs"] = t.DayCallBacks, ["slow_hours"] = t.SlowHours, ["held"] = new JArray(t.Held),
                ["idle_at"] = t.IdleAt, ["idle_since"] = Num(t.IdleSince),
                ["food_start_items"] = t.FoodStartItems, ["food_start_days"] = t.FoodStartDays, ["camp_food_told"] = t.CampFoodTold,
                ["limit"] = double.IsNaN(t.LimitAt) ? null : new JObject { ["looks"] = t.LimitRun, ["at"] = t.LimitAt, ["was"] = Num(t.LimitWas), ["within"] = Num(t.LimitReach), ["storm_from"] = Num(t.StormFrom) }
            };
        }

        /// <summary>
        /// A tool run carried on from the save just loaded (CarryOn): the game's thread already holds its lord again under the same id;
        /// here the tool takes up where it was, its move in force given again. Null when carried on, else why not (the caller lets
        /// the lord go).
        /// </summary>
        public static string Resume(JObject j, JObject record)
        {
            LastResumeUpgraded = false;
            int id = (int?)j?["id"] ?? 0;
            if (id <= 0 || !(j["def"] is JObject dj) || !(j["order"] is JObject oj)) return "its record is incomplete";
            string state = (string)j["state"];
            ToolDef def = ToolDef.FromJson((string)dj["json"] ?? "", (string)dj["name"], (string)dj["author"] ?? "ours");
            if (!def.Valid) return "its tool no longer reads (" + def.Problems[0] + ")";
            def.Version = (int?)dj["version"] ?? 1;
            def.WrittenAt = (int?)dj["written_at"] ?? -1;
            def.OneOff = (bool?)dj["one_off"] ?? false;
            def.Hash = (string)dj["hash"];
            // an intervention at this load (0.17.4, Intervention): a tool of ours named for it takes the library's version now, keeping its state,
            // settings and memory (the state when the new version has it, else its first)
            // Dec 7 (KNOWN-FAULTS 8): in_army no longer counts an army's own leader, so our gather carried from an older save (its "army broke up" rule read not in_army) takes the library's version
            bool armyWord = string.Equals(def.Name, "gather", StringComparison.OrdinalIgnoreCase) && (def.Json ?? "").Contains("not in_army");
            if ((UpgradeAtLoad.Contains(def.Name ?? "") || armyWord) && def.Author == "ours" && (bool?)dj["given_with"] != true
                && Library.Get(def.Name) is ToolDef now && now.Json != def.Json)
            {
                string kept = state != null && now.States.ContainsKey(state) ? state : now.Start;
                Diag.Event("tool", "upgraded at load", new { id, tool = def.Name, lord = (string)oj["lord"], state, kept });
                LastResumeUpgraded = true;
                def = now;
                state = kept;
            }
            if (state == null || !def.States.ContainsKey(state)) return "its state (" + (state ?? "none") + ") is not one of its tool's";
            var o = new ToolOrder
            {
                Tool = (string)oj["tool"], Lord = (string)oj["lord"], LordName = (string)oj["lord_name"], Party = (string)oj["party"], At = (string)oj["at"], Target = (string)oj["target"],
                Why = (string)oj["why"], Source = (string)oj["source"] ?? "agent", Words = (string)oj["words"], ByItself = (string)oj["by_itself"], Realm = (string)oj["realm"], Then = oj["then"] as JObject,
                Poke = (int?)oj["poke"] ?? -1, Id = id,
                // ours by name stay so (the order's fingerprint is as it was given); an agent's own keeps the version it was given with
                Def = (bool?)dj["given_with"] == true ? def : null
            };
            foreach (JToken x in oj["lords"] as JArray ?? new JArray()) o.Lords.Add((string)x);
            foreach (JToken x in oj["places"] as JArray ?? new JArray()) o.Places.Add((string)x);
            foreach (JToken x in oj["starts"] as JArray ?? new JArray()) o.Starts.Add((string)x);
            if (oj["settings"] is JObject os) foreach (JProperty p in os.Properties()) o.Settings[p.Name] = (double)p.Value;
            RealmAgent owner = o.Realm == null ? Agents.For(null) : Agents.Serving(o.Realm);
            if (owner == null) return "no agent serves the realm";
            var t = new ToolInstance
            {
                Id = id, Order = o, Def = def, Owner = owner, State = def.States[state].Name, Entered = true,
                StateSince = Dbl(j["state_since"]), Started = Dbl(j["started"]), MoveSince = Dbl(j["move_since"]),
                Shelter = (string)j["shelter"], ShelterFrom = (string)j["shelter_from"], SupplyAt = (string)j["supply_at"], Running = (bool?)j["running"] ?? false,
                ReliefOf = (string)j["relief_of"], ReliefTarget = (string)j["relief_target"], SiegeLeft = (bool?)j["siege_left"] ?? false, Sally = (string)j["sally"],
                AsideSince = Dbl(j["aside_since"]), Steps = (int?)j["steps"] ?? 0, LastStep = (string)j["last_step"],
                StillX = (float?)j["still_x"] ?? 0, StillY = (float?)j["still_y"] ?? 0, StillSince = Dbl(j["still_since"]), StallTold = Dbl(j["stall_told"]),
                CallBackDay = (long?)j["call_back_day"] ?? long.MinValue, DayCallBacks = (int?)j["day_call_backs"] ?? 0, SlowHours = (int?)j["slow_hours"] ?? 0,
                IdleAt = (string)j["idle_at"], IdleSince = Dbl(j["idle_since"]),
                FoodStartItems = (int?)j["food_start_items"] ?? -1, FoodStartDays = (int?)j["food_start_days"] ?? -1, CampFoodTold = (int?)j["camp_food_told"] ?? -1
            };
            foreach (SettingDef s in def.Settings.Values)
                t.Settings[s.Name] = j["settings"]?[s.Name] is JValue v && v.Type != JTokenType.Null ? (double)v : o.Settings.TryGetValue(s.Name, out double g) ? g : s.Default;
            if (FromJson(j["memory"]) is Dictionary<string, object> mem) foreach (var kv in mem) t.Memory[kv.Key] = kv.Value;
            t.FillInit = LastResumeUpgraded || (bool?)j["fill_init"] == true;
            t.Finished = (bool?)j["finished"] ?? false;
            t.GoingBack = (bool?)j["going_back"] ?? false;
            t.GuardDue = (string)j["guard_due"];
            t.Next = j["next"] as JObject;
            t.OnGuard = (bool?)j["on_guard"] ?? false;
            t.Nowhere = (bool?)j["nowhere"] ?? false;
            t.GuardRefused = (bool?)j["guard_refused"] ?? false;
            t.GuardFrom = (double?)j["guard_from"] ?? double.NaN;
            t.FromCamp = (string)j["from_camp"];
            t.ShelterReach = Dbl(j["shelter_reach"]);
            t.ShelterFloor = Dbl(j["shelter_floor"]);
            t.SupplyBest = Dbl(j["supply_best"]);
            t.SupplyBestAt = Dbl(j["supply_best_at"]);
            t.FoodBought = (int?)j["food_bought"] ?? -1;
            t.HeldSaid = (bool?)j["held_said"] ?? false;
            t.BeginOld = j["begin_told"]?.Type != JTokenType.Boolean;
            if (!t.BeginOld)
            {
                t.BeginTold = (bool)j["begin_told"];
                t.BeginFrom = Dbl(j["begin_from"]);
                t.BeginAt = Dbl(j["begin_at"]);
                if (double.IsNaN(t.BeginAt)) t.BeginAt = t.Started;
                t.BeginX = (float?)j["begin_x"] ?? float.NaN;
                t.BeginY = (float?)j["begin_y"] ?? float.NaN;
                t.BeginWaits = (bool?)j["begin_waits"] ?? false;
                t.SetOut = (bool?)j["set_out"] ?? false;
                t.SomeoneCame = (bool?)j["someone_came"] ?? false;
                t.BeginHeld = Diag.Hours;   // held until this load: he gets a moment to set out again
            }
            t.HungrySince = Dbl(j["hungry_since"]);
            t.HungryMen = (int?)j["hungry_men"] ?? 0;
            t.HungryTold = (bool?)j["hungry_told"] ?? false;
            t.RaidTold = (bool?)j["raid_told"] ?? false;
            t.DetourUntil = Dbl(j["detour_until"]);
            t.DetourTried = (bool?)j["detour_tried"] ?? false;
            t.DetourX = (float?)j["detour_x"] ?? 0;
            t.DetourY = (float?)j["detour_y"] ?? 0;
            t.CloseOn = (string)j["close_on"];
            t.Struck = (string)j["struck"];
            t.CloseSince = Dbl(j["close_since"]);
            if (j["limit"] is JObject lim)
            {
                t.LimitRun = (int?)lim["looks"] ?? 0;
                t.LimitAt = Dbl(lim["at"]);
                t.LimitWas = Dbl(lim["was"]);
                t.LimitReach = Dbl(lim["within"]);
                t.StormFrom = Dbl(lim["storm_from"]);
            }
            if (MoveOf(j["stand"]) is Move stand) { t.Stand = stand; t.HasStand = true; }
            // (one sheltering, buying food or riding to help keeps that move: afterwards he gets the first step's anyway)
            t.StartOver = LastResumeUpgraded && !t.Finished && !string.Equals((string)j["state"], t.State, StringComparison.OrdinalIgnoreCase) && t.Shelter == null && t.SupplyAt == null && t.ReliefOf == null;
            foreach (JToken x in j["held"] as JArray ?? new JArray()) t.Held.Add((string)x);
            foreach (ToolInstance old in ById.Values.Where(x => x.Order.Party == o.Party && x.Id != id).ToList())
            {
                ById.Remove(old.Id);
                old.Owner?.Tools.Remove(old.Id);
            }
            ById[id] = t;
            owner.Tools[id] = t;
            NoteUsedId(id);
            // the move in force at the save (or the one about to be given) is given again: the lord was only held until now
            if (!t.StartOver && MoveOf(j["kept"]) is Move his) { t.Kept = his; t.HasKept = true; }
            Move? m = t.StartOver ? null : MoveOf(j["pending"]) ?? MoveOf(j["current"]);
            if (m != null)
            {
                // marked a step as Issue marks it (0.17.5: on 0.17.4 a food run carried on from the save was given again unmarked, so it ended its
                // defend once more: Lothuial's brace at Lasgalor, Nov 8 20:50)
                Move mv = m.Value;
                mv.Step = IsStep(t);
                mv.Fights = Strikes(t, mv);
                t.Current = mv;
                t.HasCurrent = true;
                MoveSink(id, mv);
            }
            // a siege goes on by its order from the first moment (besiege.after-a-load): its engines as it says, and no storm before its first hour here has weighed one
            if (t.Settings.ContainsKey("engines")) DrillSink(o.Party, DrillRuleOf(t));
            if (t.Settings.ContainsKey("storm") && StormRuleOf(t) is StormRule waits)
            {
                waits.Hold = true;
                waits.HoldBy = "the load of the save";
                waits.HoldWhy = "a save was just loaded, and the order hasn't weighed a storm since";
                waits.HoldEnds = "it ends with the order's next hour, when it weighs one";
                HandStorm(t, waits);
            }
            Diag.Count("tool:carried on");
            Diag.Event("tool", "carried on", new { id, tool = def.Name, version = def.VersionText, author = def.Author, lord = o.Lord, party = o.Party, state = t.State, move = m?.ToString() });
            Outcomes.Resume(t, record, Diag.Hours);
            return null;
        }

        private static JToken Num(double d) => double.IsNaN(d) || double.IsInfinity(d) ? JValue.CreateNull() : new JValue(d);
        private static double Dbl(JToken t) => t is JValue v && v.Type != JTokenType.Null ? (double)v : double.NaN;

        private static JObject MoveJson(Move m) => new JObject { ["verb"] = m.Verb, ["place"] = m.Place, ["party"] = m.Party, ["x"] = m.X, ["y"] = m.Y, ["r"] = m.R, ["r0"] = m.R0, ["aim"] = m.Aim };

        private static Move? MoveOf(JToken t)
        {
            if (!(t is JObject o) || (string)o["verb"] == null) return null;
            return new Move { Verb = (string)o["verb"], Place = (string)o["place"], Party = (string)o["party"], X = (float?)o["x"] ?? 0, Y = (float?)o["y"] ?? 0, R = (float?)o["r"] ?? 0, R0 = (float?)o["r0"] ?? 0, Aim = (string)o["aim"] };
        }

        /// <summary>A remembered value as JSON (none, yes/no, a number, words, a list, a table) and back: a table is the only JSON object.</summary>
        internal static JToken ToJson(object v)
        {
            switch (v)
            {
                case null: return JValue.CreateNull();
                case bool b: return new JValue(b);
                case double d: return Num(d);
                case string s: return new JValue(s);
                case List<object> l: return new JArray(l.Select(ToJson));
                case Dictionary<string, object> table:
                    var o = new JObject();
                    foreach (var kv in table) o[kv.Key] = ToJson(kv.Value);
                    return o;
                default: return new JValue(Expr.Show(v));
            }
        }

        internal static object FromJson(JToken t)
        {
            switch (t?.Type)
            {
                case null:
                case JTokenType.Null: return null;
                case JTokenType.Boolean: return (bool)t;
                case JTokenType.Integer:
                case JTokenType.Float: return (double)t;
                case JTokenType.String: return (string)t;
                case JTokenType.Array: return ((JArray)t).Select(FromJson).ToList();
                case JTokenType.Object:
                    var table = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                    foreach (JProperty p in ((JObject)t).Properties()) table[p.Name] = FromJson(p.Value);
                    return table;
                default: return (string)t;
            }
        }

        /// <summary>The game's thread ended the hold (the lord was captured, released, replaced...): forget the tool.</summary>
        public static void Ended(int id, string why)
        {
            if (!ById.TryGetValue(id, out ToolInstance t)) return;
            t.Left = true;
            ById.Remove(id);
            t.Owner?.Tools.Remove(id);
            StormSink(t.Order.Party, null);
            DrillSink(t.Order.Party, null);
            Diag.Count("tool:ended");
            Diag.Event("tool", "ended", new { id, tool = t.Def.Name, lord = t.Order.Lord, why, state = t.State, steps = t.Steps, hours = Math.Round(Diag.Hours - t.Started, 1) });
            Outcomes.End(id, HowOf(why), why, RowOf(t), Diag.Hours);
        }

        /// <summary>Worker: a run's next orders after the first so many are cut off for good (Orders.CutNext).</summary>
        internal static void CutNext(int id, int keep)
        {
            if (!ById.TryGetValue(id, out ToolInstance t) || t.Order.Then == null) return;
            var then = (JObject)t.Order.Then.DeepClone();
            JObject last = then;
            for (int i = 1; i < keep && last["then"] is JObject next; i++) last = next;
            last.Remove("then");
            t.Order.Then = keep <= 0 ? null : then;
            Diag.Event("tool", "next cut off", new { id, tool = t.Def.Name, lord = t.Order.Lord, left = t.Order.Then?.ToString(Newtonsoft.Json.Formatting.None) });
        }

        /// <summary>Worker: the step-th next order of a run gets these numbers (Orders.NextNumbers), each where the one that counts stands: at its top, else among its settings (AgentChannel.OrderFrom).</summary>
        internal static void NextNumbers(int id, int step, Dictionary<string, double> numbers)
        {
            if (!ById.TryGetValue(id, out ToolInstance t) || t.Order.Then == null) return;
            var then = (JObject)t.Order.Then.DeepClone();
            JObject at = then;
            for (int i = 1; i < step && at != null; i++) at = at["then"] as JObject;
            if (at == null) return;
            foreach (KeyValuePair<string, double> kv in numbers)
            {
                JProperty top = at.Property(kv.Key, StringComparison.OrdinalIgnoreCase), set = (at["settings"] as JObject)?.Property(kv.Key, StringComparison.OrdinalIgnoreCase);
                if ((top ?? set) is JProperty there) there.Value = kv.Value; else at[kv.Key] = kv.Value;
            }
            t.Order.Then = then;
            Diag.Event("tool", "next one's numbers", new { id, tool = t.Def.Name, lord = t.Order.Lord, then = then.ToString(Newtonsoft.Json.Formatting.None) });
        }

        /// <summary>
        /// A move that ends on the game's side ended (0.14.2): supply and recruit have no rule of their own to finish by (Finish), so the game's
        /// thread says what came of them (Orders.Hourly). reached: it did what it was sent to do, and its next order (then) starts, as at
        /// Finish; otherwise that order, which assumed it worked, does not. Run A: 0 of 92 next orders of these two started, since only Finish started one.
        /// With no next order to start the game's side still holds the lord, and he goes on guard (Dec 25, orders.over).
        /// </summary>
        public static void MoveEnded(int id, string why, bool reached)
        {
            if (!ById.TryGetValue(id, out ToolInstance t)) return;
            ToolOrder o = t.Order;
            JObject then = o.Then;
            if (t.Left && !(reached && then != null)) return;   // handed on already this hour, and no next order of the agent's comes before that
            if (reached && then != null)
            {
                Diag.Event("tool", "then", new { id, tool = t.Def.Name, lord = o.Lord, next = then.ToString(Newtonsoft.Json.Formatting.None) });
                Outcomes.End(id, "done, next order", why, RowOf(t), Diag.Hours);
                Ended(id, why);
                NextSink(o, then);
                return;
            }
            Diag.Count("tool:ended");
            Diag.Event("tool", "ended", new { id, tool = t.Def.Name, lord = o.Lord, why, state = t.State, steps = t.Steps, hours = Math.Round(Diag.Hours - t.Started, 1) });
            Outcomes.End(id, reached ? HowOf(why) : "failed", why, RowOf(t), Diag.Hours);
            OnGuardNow(t, Ending(t, why) + SkippedNext(t, !reached));
        }

        /// <summary>The tool's lord's row in its realm's newest hour (null when gone).</summary>
        private static PartyRow RowOf(ToolInstance t)
        {
            Snapshot s = t?.Owner?.Latest ?? Brain.LatestFor(t?.Order.Realm);
            return s != null && t?.Order.Party != null && s.PartyById.TryGetValue(t.Order.Party, out PartyRow r) ? r : null;
        }

        /// <summary>How a tool run ended, in one word, from the game's reason (Orders.LordGone, End): for the outcome's record.</summary>
        internal static string HowOf(string why)
        {
            string w = (why ?? "").ToLowerInvariant();
            if (w.Contains("prisoner") || w.Contains("captured")) return "captured";
            if (w.Contains("died")) return "killed";
            if (w.Contains("replaced")) return "replaced";
            if (w.Contains("released by") || w.Contains("led by the game")) return "released";
            if (w.Contains("party is gone")) return "party gone";
            if (w.Contains("army")) return "joined an army";
            if (w.Contains("no longer in")) return "left the realm";
            if (w.Contains("could not be done") || w.Contains("refused")) return "failed";
            if (w.Contains("is done")) return "done";
            return "ended";
        }

        /// <summary>A siege order's setting about the storm: only a change of one answers the question about whole realms (besiege.asks-first); one of the relief to be told of, say, leaves it open.</summary>
        private static bool OfTheStorm(string setting) => setting != null && setting.StartsWith("storm", StringComparison.OrdinalIgnoreCase);

        /// <summary>adjust: new numbers for a lord's current tool, checked against its ranges; the state is kept.</summary>
        public static void Adjust(int id, Dictionary<string, double> settings, AgentChannel.AgentOrder a)
        {
            double hours = Diag.Hours;
            if (!ById.TryGetValue(id, out ToolInstance t)) { AgentChannel.Receipt(a, "refused", "that lord holds no tool to adjust any more", hours); return; }
            if (settings.Count == 0) { AgentChannel.Receipt(a, "refused", "adjust needs settings, for example {\"radius\": 25}. " + t.Def.Name + " has: " + SettingNames(t.Def), hours); return; }
            var notes = new List<string>();
            foreach (KeyValuePair<string, double> kv in settings)
            {
                if (!t.Def.Settings.TryGetValue(kv.Key, out SettingDef sd)) { AgentChannel.Receipt(a, "refused", t.Def.Name + " has no setting '" + kv.Key + "'; it has " + SettingNames(t.Def), hours); return; }
                double v = Math.Max(sd.Min, Math.Min(sd.Max, kv.Value));
                if (Math.Abs(v - kv.Value) > 1e-9) notes.Add(kv.Key + " kept to " + ToolDef.Num(v) + " (its range is " + ToolDef.Num(sd.Min) + " to " + ToolDef.Num(sd.Max) + ")");
                t.Settings[sd.Name] = v;
            }
            if (settings.Keys.Any(OfTheStorm)) t.Memory[ChangedKey] = hours;
            StormRuleNow(t);   // a siege's storm rule with its new numbers, not at the next hour's step
            // an army that gathered without a next order stands ready in an order that is done; hours given to it now count from when it had gathered (gather.stands-end), so it goes home by them
            if (t.Finished && !t.Left && Ours(t, "gather") && t.Order.Then == null && string.Equals(t.State, "ready", StringComparison.OrdinalIgnoreCase) && t.Def.States.ContainsKey("stand") && t.Settings.TryGetValue("stand_hours", out double stand) && stand > 0)
            {
                t.Finished = false;
                t.State = "stand";
            }
            Diag.Event("tool", "adjusted", new { id, tool = t.Def.Name, lord = t.Order.Lord, settings = new Dictionary<string, double>(t.Settings) });
            // a move that takes a number from the settings (a patrol's radius) is made again with the new one
            Snapshot s0 = t.Owner?.Latest ?? Brain.LatestFor(t.Order.Realm);
            if (s0 != null && s0.Watched != null && t.Entered && !t.Finished && t.Shelter == null && t.SupplyAt == null && t.ReliefOf == null && t.Sally == null && t.State != null && t.Def.States.TryGetValue(t.State, out StateDef cur) && cur.Do != null)
            {
                World w0 = WorldFor(s0);
                t.Pending = Resolve(t, cur.Do, new Scope(t, w0), w0);
                t.HasPending = true;
                Issue(t, w0);
            }
            AgentChannel.Receipt(a, "applied", t.Order.LordName + "'s " + t.Def.Name + " now has " + string.Join(", ", settings.Keys.Select(k => k + " " + ToolDef.Num(t.Settings[k])))
                                               + (notes.Count > 0 ? " (" + string.Join("; ", notes) + ")" : "") + GuardOffClock(t, settings, s0), hours);
        }

        /// <summary>
        /// The storm's clock when an adjust switches a siege's storm guard off (0.20.5): when the camp may storm, when a storm begun then would end, and who could
        /// come before; empty otherwise (another setting, the guard left on, no siege of the order's place yet).
        /// </summary>
        internal static string GuardOffClock(ToolInstance t, Dictionary<string, double> settings, Snapshot s)
        {
            if (s == null || t?.Order?.At == null || !settings.Keys.Any(k => string.Equals(k, "storm_guard", StringComparison.OrdinalIgnoreCase))) return "";
            if (!t.Settings.TryGetValue("storm_guard", out double g) || g > 0) return "";
            World w = WorldFor(s);
            w.TrustLastPace = t.Settings.TryGetValue("unseen_floor", out double uf) && uf <= 0;
            string clock = w.StormClock(t.Order.At);
            // the receipt adds the closing full stop
            return clock == null ? ". With the storm guard off, nothing holds a storm whoever could come: ask the odds before the camp may storm" : ". " + clock.TrimEnd('.', ' ');
        }

        /// <summary>
        /// The step a tool begins with: its own first, but our siege order's siege step for a lord who already stands in his camp there (Dec 23, ToolOrder.InCamp). Its
        /// first steps march close to the walls and wait there for partners, and either takes him out of the camp: the siege order given again to Dáin at Glad Thaw
        /// lifted the siege he had laid four hours before (run 20261217-0759-C2), and 9 more in the 12 series runs.
        /// </summary>
        private static string StartState(ToolInstance t) => t.Order.InCamp && OurSiege(t) && t.Def.States.ContainsKey("siege") ? "siege" : t.Def.Start;

        /// <summary>
        /// Is the realm's picture older than our siege order, and wrong about the lord's camp (Dec 23)? The picture is an hour old at most, or more when the helper is behind.
        /// Ordered again within the hour of a lift, a lord the game had already taken out of his camp still besieged in it: the order skipped its hold-off bar, besieged under the
        /// relief and lifted again two hours later (19 of the series runs' 249 siege orders repeated after a lift came within that hour). So the order's rules wait for the next
        /// picture, its first move given meanwhile; where the two agree they run at once, as every order's do.
        /// </summary>
        private static bool PictureBehind(ToolInstance t, PartyRow me, World w)
            => OurSiege(t) && !double.IsNaN(t.Order.CampAsOf) && w.Hours < t.Order.CampAsOf && (me.Besieging != null && me.Besieging == t.Order.At) != t.Order.InCamp;

        /// <summary>Our siege order (0.17.5; not an agent's own tool of that kind).</summary>
        private static bool OurSiege(ToolInstance t) => t.Def.Author == "ours" && string.Equals(t.Def.Name, "besiege", StringComparison.OrdinalIgnoreCase);

        /// <summary>Has our siege order lifted its siege by a bar of its own: on his way into the refuge, or stopped there?</summary>
        private static bool Lifted(ToolInstance t) => OurSiege(t) && (new[] { "withdraw", "elsewhere", "stranded", "out" }.Contains(t.State, StringComparer.OrdinalIgnoreCase));

        /// <summary>By which one, for a receipt: the limit for pulling back and the want of food are its own since Dec 30.</summary>
        private static string LiftedBy(ToolInstance t)
        {
            double by = t.Memory.TryGetValue("lifted_by", out object v) ? Expr.Number(v) : 0;
            return by == 1 ? "by its limit for pulling back" : by == 2 ? "for want of food" : "by its withdraw bar";
        }

        /// <summary>
        /// A siege order given again for the place the run already besieges or marches on (0.17.5, Orders.Issue): the run keeps its state and
        /// memory and takes the new order's numbers (the tool's defaults for those left out), partners, next order and words.
        /// Dec 23: a run whose withdraw bar had lifted the siege starts again from its beginning, under the same id. It was kept in its last step, so the order was "applied"
        /// and its lord stood in his refuge: 50 orders in 9 of the 12 series runs, nine lords for up to 142 hours. It never starts again but by such an order. What came of
        /// it goes into the order's receipt. The very same order again changes nothing of a run that goes on, the settings adjusted since included; any other order takes the
        /// adjusted settings it leaves out back to their defaults, and the receipt names each.
        /// </summary>
        public static void GivenAgain(int id, ToolOrder o)
        {
            string who = o.LordName ?? o.Lord;
            if (!ById.TryGetValue(id, out ToolInstance t))
            {
                NoteForReceipt(id, who + "'s siege order from before ended in the same moment, so this one was not carried out: give it again");
                Diag.Event("tool", "given again, but it had ended", new { id, tool = o.Tool, lord = o.Lord });
                return;
            }
            t.SiegeLeft = false;   // given up for a fight he rides to: this order takes it up again afterwards
            if (Lifted(t) || t.Finished)
            {
                string was = t.State;
                bool lifted = Lifted(t);
                string by = LiftedBy(t);
                var before = new Dictionary<string, double>(t.Settings, StringComparer.OrdinalIgnoreCase);
                // the order door leaves the realm to a run's start, and an order with none would run on the first agent listed
                o.Realm = o.Realm ?? t.Order.Realm;
                o.Id = id;
                Outcomes.End(id, "stopped", "it had lifted the siege; ordered again", RowOf(t), Diag.Hours);
                Diag.Count("tool:siege started again after its lift");
                Diag.Event("tool", "given again", new { id, tool = t.Def.Name, lord = o.Lord, state = was, started_again = true, in_camp = o.InCamp });
                Start(id, o);
                string more = TakeReceiptNote(id);
                NoteForReceipt(id, who + (lifted ? " had lifted that siege " + by : "'s siege order from before was over") + ", so the order starts again from its beginning" + NowDoing(id) + WentBack(before, id, o) + (more != null ? ". " + more : ""));
                return;
            }
            if (o.Signature() == t.Order.Signature())
            {
                t.Order.Poke = Math.Max(t.Order.Poke, o.Poke);   // as the game's side takes it (Orders.GiveTool)
                bool waited = t.Storm?.HoldBy?.Contains(AfterRetreat) == true;
                if (waited) StormRuleNow(t);   // and with it the storm may be free again (Dec 30, battle-retreat.rest-new-order)
                waited = waited && t.Storm?.HoldBy?.Contains(AfterRetreat) != true;
                List<string> adjusted = t.Def.Settings.Values.Where(sd => t.Settings.TryGetValue(sd.Name, out double now) && Math.Abs(now - Given(o, sd)) > 1e-9)
                                         .Select(sd => sd.Name + " " + ToolDef.Num(t.Settings[sd.Name])).ToList();
                Diag.Event("tool", "given again", new { id, tool = t.Def.Name, lord = t.Order.Lord, state = t.State, same = true, adjusted });
                NoteForReceipt(id, "that siege order goes on where it stands, not started over" + (adjusted.Count > 0 ? ", with what was adjusted since (" + string.Join(", ", adjusted) + ")" : "") + NowDoing(id) + (waited ? ". Its storm waits no longer for " + AfterRetreat : ""));
                return;
            }
            var had = new Dictionary<string, double>(t.Settings, StringComparer.OrdinalIgnoreCase);
            // Dec 30 (orders.older-version, lieutenant.old-sieges): a run from an older save has kept the rules it was given by. The new numbers go by today's, or a limit for pulling back
            // named now would count for nothing; its first hour gives it what the new rules remember beside what it remembers already
            // only where the order names (or starts with) an option its old rules don't have: every other goes on by the rules it was given by, as before
            if (Library.Get(t.Def.Name) is ToolDef today && today.Json != t.Def.Json && t.State != null && today.States.ContainsKey(t.State)
                && o.Settings.Keys.Any(k => !t.Def.Settings.ContainsKey(k) && today.Settings.ContainsKey(k)))
            {
                Diag.Event("tool", "given again by today's rules", new { id, tool = t.Def.Name, lord = t.Order.Lord, state = t.State });
                t.Def = today;
                t.FillInit = true;
                t.BeginOld = false;   // and by the new rules for what doesn't begin, from now on
                t.BeginAt = Diag.Hours;
            }
            t.Order.Settings.Clear();
            foreach (KeyValuePair<string, double> kv in o.Settings) t.Order.Settings[kv.Key] = kv.Value;
            t.Order.Starts.Clear();
            t.Order.Starts.AddRange(o.Starts);
            foreach (SettingDef sd in t.Def.Settings.Values)
                t.Settings[sd.Name] = o.Settings.TryGetValue(sd.Name, out double v) ? Math.Max(sd.Min, Math.Min(sd.Max, v)) : sd.Default;
            if (t.Settings.Any(kv => OfTheStorm(kv.Key) && (!had.TryGetValue(kv.Key, out double old) || Math.Abs(old - kv.Value) > 1e-9))) t.Memory[ChangedKey] = Diag.Hours;
            t.Order.Lords.Clear();
            t.Order.Lords.AddRange(o.Lords);
            t.LordsList = null;
            t.Order.Then = o.Then;
            t.Order.Words = o.Words;
            t.Order.Why = o.Why;
            t.Order.Poke = o.Poke;
            Diag.Event("tool", "given again", new { id, tool = t.Def.Name, lord = t.Order.Lord, state = t.State, lords = t.Order.Lords, settings = new Dictionary<string, double>(t.Settings) });
            string limit = (t.Owner?.Latest ?? Brain.LatestFor(t.Order.Realm)) is Snapshot s0 && s0.Watched != null ? LimitNow(t, WorldFor(s0, t)) : null;
            NoteForReceipt(id, "that siege order goes on where it stands, not started over" + NowDoing(id) + WentBack(had, id, o) + (limit != null ? ". " + limit : ""));
            StormRuleNow(t);
        }

        /// <summary>A setting as an order gives it: its number within the range, or the default where the order leaves it out.</summary>
        private static double Given(ToolOrder o, SettingDef sd) => o.Settings.TryGetValue(sd.Name, out double v) ? Math.Max(sd.Min, Math.Min(sd.Max, v)) : sd.Default;

        /// <summary>For a receipt: the settings the new order leaves out that were not at their defaults before it, so they went back; empty for none.</summary>
        private static string WentBack(Dictionary<string, double> before, int id, ToolOrder o)
        {
            if (!ById.TryGetValue(id, out ToolInstance t)) return "";
            List<string> back = t.Def.Settings.Values.Where(sd => !o.Settings.ContainsKey(sd.Name) && before.TryGetValue(sd.Name, out double b) && t.Settings.TryGetValue(sd.Name, out double now) && Math.Abs(b - now) > 1e-9)
                                 .Select(sd => sd.Name + " " + ToolDef.Num(t.Settings[sd.Name]) + " (it was " + ToolDef.Num(before[sd.Name]) + ")").ToList();
            return back.Count > 0 ? ". Left out of this order, so back at the default: " + string.Join(", ", back) : "";
        }

        /// <summary>": he is now marching on Fornost", for a receipt; empty with no hour of the realm's to read it from.</summary>
        private static string NowDoing(int id)
        {
            if (!ById.TryGetValue(id, out ToolInstance t)) return "";
            Snapshot s = t.Owner?.Latest ?? Brain.LatestFor(t.Order.Realm);
            if (s?.Watched == null) return "";
            World w = WorldFor(s);
            return ": he is now " + Doing(t, new Scope(t, w), w);
        }

        private static string SettingNames(ToolDef d) => string.Join(", ", d.Settings.Keys);

        // ---------- every in-game hour ----------

        /// <summary>An agent's hour (s is its realm's view): the tools its lords hold take their steps.</summary>
        public static void OnHour(Snapshot s, RealmAgent agent)
        {
            OrderTimes.Mark();
            if (agent != null && s.Watched != null && Later.Count > 0)
            {
                List<Action> due = Later.ToList();
                Later.Clear();   // one whose realm has no picture yet puts itself back
                foreach (Action run in due) run();
            }
            if (agent != null && s.Watched != null && ShutIn.Count > 0) OutOfSiege(WorldFor(s));
            if (agent != null && s.Watched != null)
            {
                try { CampAttacks.Hour(s, () => WorldFor(s)); }   // whatever orders its lords hold (Dec 30)
                catch (Exception e) { Diag.Error("word of an attack on a siege camp", e); }
            }
            if (agent == null || agent.Tools.Count == 0 || s.Watched == null) return;
            World w = WorldFor(s);
            // where the enemies the realm sees are (0.16): the recruit order's tour passes by stops under threat (RecruitTour, on the game's thread)
            if (agent.Tools.Values.Any(t => t.Def.Name == "recruit" && !t.Finished)) Threats.Publish(w);
            // 0.25.0 (item 7): where each enemy in view is heading, every hour, so an enemy marching on a holding counts only once it keeps to it
            NoteCourses(w);
            OrderTimes.Lap(OrderTimes.Before);
            foreach (ToolInstance t in agent.Tools.Values.ToList())
            {
                long began = Stopwatch.GetTimestamp();
                // 0.21.0: the order's own judgement of enemies seen more than a day ago (unseen_floor 0 trusts their last pace)
                w.TrustLastPace = t.Settings.TryGetValue("unseen_floor", out double uf) && uf <= 0;
                long own = 0;
                try { own = Step(t, w); }
                catch (Exception e)
                {
                    Diag.Count("tool:errors");
                    Diag.Error("running " + t.Def.Name + " for " + t.Order.LordName, e);
                }
                OrderTimes.Order(t.Def.Name, Stopwatch.GetTimestamp() - began);
                // 0.24.7: only the tool's own rules are timed (see SlowMs)
                if (t.Def.Own) Timed(t, w, own * 1000.0 / Stopwatch.Frequency);
            }
        }

        /// <summary>An agent's own tool's hour, timed (A5): its own rules over SlowMs for SlowHoursToStop hours running, it is stopped, the lord let go and the agent told why.</summary>
        private static void Timed(ToolInstance t, World w, double ms)
        {
            t.LastMs = ms;
            if (t.Finished) return;
            t.SlowHours = ms > SlowMs ? t.SlowHours + 1 : 0;
            if (t.SlowHours < SlowHoursToStop) return;
            Diag.Count("tool:own stopped, too slow");
            Diag.Alarm("tool_slow", t.Order.LordName + "'s " + t.Def.Name + " (" + t.Def.Author + "'s own tool) took over " + ToolDef.Num(SlowMs) + " ms an hour in its own rules for " + SlowHoursToStop
                                    + " hours running (" + ToolDef.Num(Math.Round(ms, 1)) + " ms the last), so it was stopped.");
            GoOnGuard(t, w, t.Order.LordName + "'s " + t.Def.Name + " took over " + ToolDef.Num(SlowMs) + " ms of the game's helper each hour in its own rules for " + SlowHoursToStop + " hours running ("
                    + ToolDef.Num(Math.Round(ms, 1)) + " ms the last), so it was stopped.");
        }

        /// <summary>The hour's orders are about to be worked out, and have been: how long they took, for the log (reports.orders-timed).</summary>
        internal static void TimesBegin() => OrderTimes.Begin(Scope.Shared);
        internal static object TimesTaken() => OrderTimes.Take(Scope.Shared);

        /// <summary>The orders in force of the agent whose realm's view this world is (none for a realm without an agent).</summary>
        private static IEnumerable<ToolInstance> InForceOf(World w) => Agents.Serving(w.Realm)?.Tools.Values ?? Enumerable.Empty<ToolInstance>();

        public static World WorldFor(Snapshot s) => new World(s, s.Watched, s.WatchedSees, Brain.Get(s.Watched).LastSeen).KnownHideouts(Brain.Get(s.Watched).Hideouts);

        /// <summary>The same as an order's hour weighs it: by its own unseen_floor.</summary>
        private static World WorldFor(Snapshot s, ToolInstance t)
        {
            World w = WorldFor(s);
            w.TrustLastPace = t.Settings.TryGetValue("unseen_floor", out double uf) && uf <= 0;
            return w;
        }

        /// <summary>A tool's hour. Returns the time (Stopwatch ticks) of the tool's own part: its starting values, its rules and the moves they choose (0.24.7).</summary>
        private static long Step(ToolInstance t, World w)
        {
            PartyRow me = w.Party(t.Order.Party);
            if (me != null && me.Attached && !t.Left) Begins(t, me, w);   // his order can't move him there, and until Dec 30 nobody was told
            // saved in the hour its army was to break up, before the game's side had done so: that comes first, or he would come back on guard with the whole army under him (it does nothing without one)
            if (!t.Broke && !t.Tried && t.Finished && (t.Next != null || t.GuardDue != null) && t.State != null && t.Def.States.TryGetValue(t.State, out StateDef over) && over.BreaksUp && me != null && !me.Attached)
            {
                t.Broke = true;
                BreakSink(t.Id);
            }
            if (me == null || me.Attached || t.Left) return 0;   // gone (the game's thread ends the order and tells us), marching in another's army, or handed on already
            if (t.GuardDue != null)
            {
                bool shut = Shut(me, w) != null;
                if (shut && t.GuardDue.Length == 0) { Issue(t, w); return 0; }   // told already: he stays inside until the siege is over (orders.over-in-siege)
                bool else_ = t.GuardDue.Length == 0 && (t.Shelter != null || t.SupplyAt != null || t.ReliefOf != null || t.Sally != null || me.InBattle);   // tried again once nothing else has him
                if (shut || !(w.Hours < t.GuardFrom || else_)) { GoOnGuard(t, w, t.GuardDue); return 0; }
            }
            if (t.FromCamp != null && t.ReliefOf == null && me.Besieging == t.FromCamp) t.FromCamp = null;   // one just sent still stands in it in this hour's picture
            if (t.Next != null) { HandOn(t, t.Next, t.OnGuard); return 0; }   // handed on just before a save, and loaded before it was carried out
            long own = 0, mark, shared;
            // 0.24.6 (Nov 25): held in a raid the game began, the order cannot move him until it ends: said once (run 20261125-0020-C2: Val stuck 37 hours, caught)
            if (me.Raiding == null) t.RaidTold = false;
            else if (!t.RaidTold && !(t.HasCurrent && t.Current.Verb == "raid") && w.Hours - t.Started >= 3)
            {
                t.RaidTold = true;
                Tell(t, (t.Order.LordName ?? t.Order.Lord) + " is held in a raid of " + (w.Holding(me.Raiding)?.Name ?? me.Raiding) + " that the game began: your order moves him only once the raid is over.", w);
            }
            // an agent's own tool's call-backs held past yesterday's limit, summed in one now the day is out (0.13, A5)
            if (t.Def.Own && t.Held.Count > 0 && (long)Math.Floor(w.Hours / 24) != t.CallBackDay) SumHeld(t, w);
            var scope = new Scope(t, w);
            RememberName(t.Order.Target, w);
            if (t.Memory.TryGetValue("target", out object mt)) RememberName(mt as string, w);
            for (int i = 0; i < t.Order.Lords.Count; i++) RememberName(t.Order.Lords[i], w);
            if (!t.Entered)
            {
                mark = Stopwatch.GetTimestamp();
                shared = Scope.Shared;
                foreach (var kv in t.Def.Init) t.Memory[kv.Key] = kv.Value.Eval(scope);
                string first = StartState(t);
                Enter(t, first, scope, w);
                // the game itself says his camp stands, so one beaten before the realm's next picture is still a siege broken, never one that did not begin
                if (first != t.Def.Start && t.Memory.ContainsKey("stood")) t.Memory["stood"] = 1.0;
                own += Stopwatch.GetTimestamp() - mark - (Scope.Shared - shared);
                Log(t, "start", first, null);
            }
            else if (t.FillInit)
            {
                // 0.27.6: a run upgraded at this load keeps the save's memory; a starting value its new version added is worked out now, as it would have been at its
                // start (hours_in_state counts from the state's entry in the save, so garrison's quiet_since and rest's rest_from start where the stay began)
                t.FillInit = false;
                foreach (var kv in t.Def.Init) if (!t.Memory.ContainsKey(kv.Key)) t.Memory[kv.Key] = kv.Value.Eval(scope);
                if (t.StartOver) Enter(t, t.State, scope, w);
                t.StartOver = false;
            }
            Idle(t, me, w);
            bool behind = PictureBehind(t, me, w);
            // a camp the game has and the picture does not show yet (Dec 23): nothing sends him out of it, as nothing does once the picture shows it (relief, safety and food all
            // leave a besieger be; his relief bars decide)
            bool camped = behind && t.Order.InCamp;
            NoteAside(t, w);
            NoteRested(t, w, scope);
            NoteSight(t, w);
            KnowsUnled(t, w);
            KnowsAsked(t, w);
            OrderTimes.Mark();
            LimitReady(t);
            NoteLimit(t, me, w, scope, behind);
            OrderTimes.Lap(OrderTimes.Limit);
            t.AskedAt = w.Hours;
            // the rules run in the hour a tool starts too, so a first step that decides at once (go in, or stop close) does;
            // riding to relieve a lord in a fight comes before both (0.13.15)
            bool free = !camped && !OrderTimes.Lap(OrderTimes.Help, Relief(t, me, w, scope)) && !OrderTimes.Lap(OrderTimes.Shelter, Safety(t, me, w, scope)) && !OrderTimes.Lap(OrderTimes.Food, Supply(t, me, w, scope)) && !behind;
            // a gathering is given up by its limit also while its leader shelters, from the very host that meets it perhaps, or is away to buy food: the lords it called march on meanwhile
            if (!free && !camped && !behind && !t.Finished && t.ReliefOf == null && Ours(t, "gather") && HasLimit(t, out double given) && given > 0) FireRules(t, scope, w, "broken_off");
            if (free && t.GoingBack) Back(t, me, w);
            if (free && !t.Finished)
            {
                OrderTimes.Mark();
                BackToRound(t, me, w, scope);
                mark = Stopwatch.GetTimestamp();
                shared = Scope.Shared;
                Rules(t, scope, w);
                // a shadow follows its target: its point is worked out again every hour (sent only when it moved)
                if (!t.Finished && t.Shelter == null && t.SupplyAt == null && t.Def.States.TryGetValue(t.State, out StateDef live) && live.Do?.Verb == "shadow")
                {
                    t.Pending = Resolve(t, live.Do, scope, w);
                    t.HasPending = true;
                }
                WithWhom(t, me, w);
                own += Stopwatch.GetTimestamp() - mark - (Scope.Shared - shared);
                SaidLate(t, w, scope);
                OrderTimes.Lap(OrderTimes.Rules);
                // an attack on the human player closes in and strikes together (0.17.3)
                if (!t.Finished && t.Shelter == null && t.SupplyAt == null && t.ReliefOf == null && t.Sally == null) CloseIn(t, me, w, scope);
                OrderTimes.Lap(OrderTimes.Closing);
            }
            // 0.25.0 (item 2): standing still is counted across the whole order, its shelters and food trips too, and a stand's detour taken up or ended
            if ((!t.Finished || t.GoingBack) && t.ReliefOf == null)
            {
                Detour(t, me, w, scope);
                Stalled(t, me, w, scope);
            }
            Begins(t, me, w);   // a lord who shelters, buys food or rides to help is asked about too
            StayInSiege(t, me, w);
            Issue(t, w);
            OrderTimes.Mark();
            if (t.Settings.ContainsKey("storm")) HandStorm(t, StormRuleOf(t, w));
            if (t.Settings.ContainsKey("engines")) DrillSink(t.Order.Party, DrillRuleOf(t));
            LimitLook(t, w, scope);
            StormBegins(t, w);
            OrderTimes.Lap(OrderTimes.Storm);
            return own;
        }

        /// <summary>
        /// A besieging tool's engine rule this hour (0.20.0): only while it besieges, from its engines settings (engines 1 the siege drill, 0 the game's
        /// own strategy, 2 rams and towers only; trebuchets to mass; fire onagers against the player). Null otherwise, which clears it.
        /// </summary>
        private static DrillRule DrillRuleOf(ToolInstance t)
        {
            if (!Besieges(t)) return null;
            double Num(string k, double dflt) => t.Settings.TryGetValue(k, out double v) ? v : dflt;
            return new DrillRule
            {
                Mode = (int)Math.Round(Num("engines", 1)),
                Trebuchets = Math.Max(1, Math.Min(4, (int)Math.Round(Num("trebuchets", 4)))),
                Fire = Num("fire", 1) > 0.5
            };
        }

        /// <summary>Does an order besiege now: its step's move is besiege, and nothing else has its lord?</summary>
        private static bool Besieges(ToolInstance t)
            => !t.Finished && t.Shelter == null && t.ReliefOf == null && t.State != null && t.Def.States.TryGetValue(t.State, out StateDef st) && st.Do?.Verb == "besiege";

        /// <summary>
        /// Whose order decides on the engines and the storm of our camp at a place: its leader's, and nobody else's (besiege.leader-decides). Null: nobody's, and the game's commander does: he has no
        /// siege order, the human player leads the camp, or none of this realm stands there.
        /// </summary>
        internal static string Decider(Snapshot s, string realm, string place) => OurCampLeader(s, realm, place) is string lead && SiegesAt(realm, place).Any(t => t.Order.Party == lead) ? lead : null;

        /// <summary>The leader of our camp at a place; null in one the human player leads, in an ally's, and where none stands.</summary>
        private static string OurCampLeader(Snapshot s, string realm, string place)
        {
            if (s == null || realm == null || place == null || !s.SettlementById.TryGetValue(place, out SettlementRow h) || h.Besieger == null || h.Besieger == s.PlayerParty) return null;
            return s.PartyById.TryGetValue(h.Besieger, out PartyRow lead) && lead.Faction == realm ? lead.Id : null;
        }

        /// <summary>The parties whose orders take them to a place, or to a party (Dec 30, orders.reach-ours): the lords of every order in force there, and those it names.</summary>
        internal static HashSet<string> BoundFor(World w, string place, string party)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (ToolInstance t in InForceOf(w))
            {
                // one on his way home, or who left the siege or rides to another fight for now, isn't coming
                if (t.Finished || Lifted(t) || t.SiegeLeft || t.ReliefOf != null || !(place != null && t.Order.At == place || party != null && (t.Order.Party == party || t.Order.Target == party))) continue;
                set.Add(t.Order.Party);
                // a lord it names who has got an order of his own elsewhere since isn't either; one whose own order takes him there comes in by that
                foreach (string lord in t.Order.Lords) if (!(ForParty(lord) is ToolInstance own) || own.Order.Target == t.Order.Party) set.Add(lord);
            }
            return set;
        }

        /// <summary>A realm's siege orders whose lords besiege a place now.</summary>
        private static IEnumerable<ToolInstance> SiegesAt(string realm, string place)
            => (Agents.Serving(realm)?.Tools.Values ?? Enumerable.Empty<ToolInstance>()).Where(t => t.Order.At == place && t.Settings.ContainsKey("storm") && Besieges(t));

        // ---------- the limit for pulling back (Dec 30, orders.limit-met, besiege.pull*) ----------

        /// <summary>
        /// A siege order's hourly look at its limit for pulling back, before its own rules are asked: the enemies within reach (World.WithinADay), and beside them the relief's odds as the older bar
        /// weighs them (besiege.pull-back-relief), the higher of the two at each look, in one run of looks. It counts only while his camp stands, by the measure the older bar goes by
        /// (besiege.not-too-early). What the rules go by stands in the order's memory: limit_near and limit_relief, the hours running once there are enough of them, and limit_storm while the camp is
        /// to storm instead. An order with no limit has nothing reckoned and nothing changed.
        /// </summary>
        private static void NoteLimit(ToolInstance t, PartyRow me, World w, Scope scope, bool behind)
        {
            if (!OurSiege(t) || !t.Settings.TryGetValue("pull_back", out double limit) || (!(limit > 0) && t.Limit == null && double.IsNaN(t.LimitAt))) return;
            string at = t.Order.At;
            bool counts = limit > 0 && !behind && at != null && me.Besieging == at && Besieges(t) && CampStands(t, w, scope);
            if (!counts)
            {
                t.Limit = null;
                t.LimitRun = 0;
                t.LimitAt = t.LimitWas = t.LimitReach = t.StormFrom = double.NaN;
            }
            else
            {
                double hours = t.Settings.TryGetValue("near_hours", out double named) ? named : Safer.ReachHours;
                World.Reach r = w.WithinADay(at, hours);
                double odds = Expr.Number(scope.Call("fight_odds", new object[] { at }));
                if (double.IsNaN(odds)) odds = 0;
                if (limit > t.LimitWas) t.LimitRun = 0;   // raised since: what met the lower one says nothing of it
                if (Math.Abs(hours - t.LimitReach) > 1e-9) t.LimitRun = 0;   // another reach: the hours counted with the old one don't count for it
                t.LimitReach = hours;
                bool fought = me.InBattle || w.CampBattle(at), mine = MyCamp(w.S, at);
                // the hours before a battle at the camp and in it don't count, nor those in which the human player led it: who is still there afterwards shows then
                if (fought || (!mine && Kept(t, LimitMineKey) > 0)) t.LimitRun = 0;
                t.Memory[LimitMineKey] = mine ? 1.0 : 0.0;
                int look = t.LimitAt == w.Hours ? 0 : 1;   // a second look at the same hour is none of its own
                double share = Math.Max(r.Share, odds);   // one run of looks for both counts, by the higher share of each
                if (!fought) t.LimitRun = share >= limit - 1e-9 ? Math.Max(1, t.LimitRun + look) : 0;
                t.LimitAt = w.Hours;
                t.LimitWas = limit;
                t.Limit = new PullBack { Limit = limit, Share = share, Hours = t.LimitRun, Reach = r, Place = at };
            }
            // which of the two meets it now names the reason
            int looks = t.LimitRun >= Safer.LimitHours ? t.LimitRun : 0, near = t.Limit != null && t.Limit.Reach.Share >= limit - 1e-9 ? looks : 0, relief = near > 0 ? 0 : looks;
            bool storms = near + relief > 0 && StormsInstead(w, at);
            if (!storms) t.StormFrom = double.NaN;
            else if (double.IsNaN(t.StormFrom)) t.StormFrom = w.Hours;
            t.Memory["limit_near"] = (double)near;
            t.Memory["limit_relief"] = (double)relief;
            t.Memory["limit_storm"] = storms && w.Hours < t.StormFrom + Safer.BeginHours - 1e-6 ? 1.0 : 0.0;
        }

        /// <summary>Has his camp stood for 2 hours, or does it hold half of our side there, as the older bar for withdrawing asks (besiege.not-too-early)? One first seen this hour stands since now.</summary>
        private static bool CampStands(ToolInstance t, World w, Scope scope)
        {
            double since = t.Memory.TryGetValue("camp_at", out object v) ? Expr.Number(v) : double.NaN;
            if (since >= 0 && w.Hours >= since + 2) return true;
            double camp = Expr.Number(scope.Call("camp_strength", new object[] { t.Order.At }));
            return camp * 2 >= Math.Max(camp, Expr.Number(scope.Call("mates_strength", new object[] { t.Order.At, 6.0 })));
        }

        /// <summary>
        /// Does our camp at a place storm rather than pull back (besiege.storms-instead)? The storm guard of its leader's order finds a storm safe this hour, that order's own rule for it is met, and
        /// it doesn't wait for the answer to the question about whole realms. With the guard switched off, or a leader without a siege order, nothing finds it safe.
        /// </summary>
        private static bool StormsInstead(World w, string place)
        {
            ToolInstance lead = ForParty(Decider(w.S, w.Realm, place));
            SiegeRow g = w.Siege(place);
            if (lead == null || g == null || !lead.Settings.TryGetValue("storm_guard", out double guard) || !(guard > 0) || !(StormRuleOf(lead) is StormRule rule)) return false;
            bool trust = w.TrustLastPace;
            World.StormCheckResult c;
            try
            {
                w.TrustLastPace = lead.Settings.TryGetValue("unseen_floor", out double floor) && floor <= 0;   // as his own hour weighs it
                c = w.StormCheck(place);
            }
            finally { w.TrustLastPace = trust; }
            if (c == null || !c.Won || !c.Clear(guard)) return false;   // a storm that would be lost with nobody coming is none to stay for
            if (lead.Settings.TryGetValue("storm_whole_realm", out double whole) && whole < 2 && ((whole <= 0 && c.WholeRealm) || c.Others.Count > 0)) return false;
            return RuleMet(rule, DrillRuleOf(lead), g, w);
        }

        /// <summary>
        /// Is a siege order's own rule for the storm met now, whatever holds the storm: what the game's side asks (StormGate.Decide), read from the hour's copy of the siege. Left to the game's
        /// commander it is met once he could choose to storm.
        /// </summary>
        private static bool RuleMet(StormRule r, DrillRule drill, SiegeRow g, World w) => RuleMet(r, drill, g, w, out _);

        /// <param name="waits">What it still waits for, in words, when it isn't met (besiege.storm-not-begun); null when it is.</param>
        private static bool RuleMet(StormRule r, DrillRule drill, SiegeRow g, World w, out string waits)
        {
            waits = null;
            double prep = w.PrepHours(g.Settlement);
            if (!(prep <= 0.05))   // no camp storms before its preparations are done
            {
                waits = "the camp's preparations aren't done" + (double.IsNaN(prep) ? "" : " for about " + Forecast.HoursText(prep) + " more (" + Text.When(w.Hours + prep) + ")") + ", and no camp storms before";
                return false;
            }
            if (r.Now) return true;
            bool Works(EngineRow e) => e?.Type != null && !e.Reserve && e.Progress >= 1f && e.Redeploy >= 1f;
            switch (r.Mode)
            {
                case 1:
                    int stand = g.Engines.Count(Works);
                    if (stand < r.Engines) { waits = stand + " of the " + r.Engines + " engines it asks for stand in place and work (storm_engines)"; return false; }
                    if (r.Ratio <= 0 || g.Defenders <= 0 || g.Attackers / g.Defenders >= r.Ratio) return true;
                    waits = "the besiegers are " + ToolDef.Num(Math.Round(g.Attackers / g.Defenders, 2)) + " times the defenders, and it asks for " + ToolDef.Num(Math.Round(r.Ratio, 2)) + " times (storm_ratio)";
                    return false;
                case 2:
                    waits = "it says that nobody storms (storm 2)";
                    return false;
                case 3:
                    bool met = SiegeDrill.Storms(drill, g.WallsDown || (g.WallSections.Count > 0 && g.WallSections.All(x => x <= 1e-4f)), g.PlayerInside, g.DefEngines.Count(e => Works(e) && SiegeDrill.IsRanged(e.Type)),
                                             g.Engines.Count(e => Works(e) && e.Type == SiegeDrill.FireOnager), g.Engines.Count(e => Works(e) && e.Type == SiegeDrill.Tower), g.Engines.Any(e => Works(e) && SiegeDrill.IsRam(e.Type)), out string stands);
                    waits = met ? null : stands;
                    return met;
                default: return false;   // left to the game's commander: the order has no rule of its own that could be met
            }
        }

        /// <summary>
        /// A lord's limit for pulling back, as his order's last hourly look found it; null when he holds no order with one that counts now: none was named, his camp doesn't stand yet, or the human
        /// player leads it, where nobody leaves by himself (besiege.my-camp); for a relief and a gathering, its step doesn't go by it any more (LimitLook). Nothing is reckoned here.
        /// </summary>
        public static PullBack PullBackOf(string party)
            => ForParty(party) is ToolInstance t && t.Limit != null && !t.Finished && (!OurSiege(t) || Besieges(t) && !MyCamp((t.Owner?.Latest ?? Brain.LatestFor(t.Order.Realm)), t.Limit.Place)) ? t.Limit : null;

        /// <summary>Does the human player lead the siege camp at a place?</summary>
        private static bool MyCamp(Snapshot s, string place)
            => s?.PlayerParty != null && place != null && s.SettlementById.TryGetValue(place, out SettlementRow h) && h.Besieger == s.PlayerParty;

        /// <summary>
        /// What the answer to a siege order with a limit for pulling back says of those within reach now (besiege.pulls-back); null without one. In enemy land somebody is nearly always within a day,
        /// so the limit keeps nobody from laying the siege: the agent reads here how near it is already.
        /// </summary>
        private static string LimitNow(ToolInstance t, World w)
        {
            if (!OurSiege(t) || t.Finished || t.Order.At == null || !t.Settings.TryGetValue("pull_back", out double limit) || !(limit > 0)) return null;
            double hours = t.Settings.TryGetValue("near_hours", out double n) ? n : Safer.ReachHours;
            World.Reach r = w.WithinADay(t.Order.At, hours);
            return "Within " + ToolDef.Num(hours) + " hours of march of " + w.Name(t.Order.At) + " now: " + w.ReachText(t.Order.At, hours)
                   + (r.Lords == 0 ? "" : r.Ours > 0 ? "; that is " + Math.Round(100 * r.Share) + "% of your side's " + Text.N((int)Math.Round(r.Ours)) + " (your lords there, and this siege's who could be there as soon)" : "; none of your side could be there as soon")
                   + (MyCamp(w.S, t.Order.At) ? ". The human player leads that camp: nobody leaves it by himself, and you are told once it has been " : ". He pulls back once it has been ") + Math.Round(100 * limit) + "% at " + ToolDef.Num(Safer.LimitHours) + " hourly looks running while his camp stands (pull_back " + ToolDef.Num(limit) + ")";
        }

        private const string UnledKey = "unled_told";
        private static bool ToldUnled(ToolInstance t) => t.Memory.TryGetValue(UnledKey, out object told) && Expr.Number(told) > 0;

        /// <summary>
        /// The agent is told once for the camp, not once by each order in it (besiege.unled-told): a siege order that stands there beside one that has told it knows it from then on, so nothing is said
        /// again when that one has left, when another lord leads for a while, or after a load.
        /// </summary>
        private static void KnowsUnled(ToolInstance t, World w)
        {
            if (t.Memory.ContainsKey(UnledKey) && !ToldUnled(t) && Besieges(t) && SiegesAt(w.Realm, t.Order.At).Any(o => o != t && ToldUnled(o))) t.Memory[UnledKey] = 1.0;
        }

        /// <summary>
        /// The lord whose order tells the agent, once, that the leader of our camp there has no siege order, so that no order of its decides on the engines and the storm (besiege.unled-told): the
        /// strongest who has one.
        /// </summary>
        internal static string Unled(Snapshot s, string realm, string place)
        {
            if (!(OurCampLeader(s, realm, place) is string lead)) return null;
            var orders = new HashSet<string>(SiegesAt(realm, place).Select(t => t.Order.Party));
            if (orders.Count == 0 || orders.Contains(lead)) return null;
            return s.Parties.Where(r => r.Kind == "lord" && !r.Attached && r.Besieging == place && r.Faction == realm && orders.Contains(r.Id)).OrderByDescending(World.StrengthOf).ThenBy(r => r.Id, StringComparer.Ordinal).FirstOrDefault()?.Id;
        }

        /// <summary>
        /// A besieging tool's storm rule this hour (0.7.4): only while it besieges (its state's move is besiege), from its storm
        /// settings, and storm at once when its relief bar has been met (storm_now). Null otherwise, which clears it.
        /// </summary>
        /// <summary>The storm rule of the besiege order a party holds now (null: none, or the game decides).</summary>
        public static StormRule StormRuleFor(string party)
        {
            ToolInstance t = ForParty(party);
            return t != null && t.Settings.ContainsKey("storm") ? StormRuleOf(t) : null;
        }

        /// <summary>Is the rule by which the order's own guard takes hold (it sets "held" in the step it is in) true now, whether or not this hour came to it?</summary>
        private static bool GuardRuleHolds(ToolInstance t, StateDef st, World w)
        {
            var scope = new Scope(t, w);
            foreach (TransitionDef tr in st.When)
            {
                if (tr.If == null || !string.Equals(tr.Go, st.Name, StringComparison.OrdinalIgnoreCase)) continue;
                int i = tr.Set.FindIndex(x => string.Equals(x.Key, "held", StringComparison.OrdinalIgnoreCase));
                if (i >= 0 && tr.SetAt[i] == null && Expr.Number(tr.Set[i].Value?.Eval(scope)) > 0 && Expr.Truthy(tr.If.Eval(scope))) return true;
            }
            return false;
        }

        /// <summary>A siege order's storm rule handed to the game now, not at the next hour's step: its numbers were just changed by a new order (Dec 23).</summary>
        private static void StormRuleNow(ToolInstance t)
        {
            Snapshot s = t.Owner?.Latest ?? Brain.LatestFor(t.Order.Realm);
            if (s?.Watched == null || !t.Entered || !t.Settings.ContainsKey("storm")) return;
            HandStorm(t, StormRuleOf(t, WorldFor(s, t)));
        }

        // ontology:begin storm-held
        /// <summary>A siege order's storm rule to the game, kept with the order, so that whatever tells of the siege says what the game goes by.</summary>
        private static void HandStorm(ToolInstance t, StormRule r)
        {
            t.Storm = r;
            StormSink(t.Order.Party, r);
        }

        /// <summary>
        /// The storm rule the game goes by for a party's siege order, with what holds the storm (Dec 30: the siege's line was made from the order's numbers alone, so it never knew of a
        /// hold); one that hasn't been handed over yet is weighed now. Null: he holds no siege order, or it doesn't besiege now.
        /// </summary>
        public static StormRule StormRuleGiven(string party, Snapshot s)
        {
            ToolInstance t = ForParty(party);
            return t == null || !t.Settings.ContainsKey("storm") || !Besieges(t) ? null : t.Storm ?? StormRuleOf(t, WorldFor(s, t));
        }

        /// <summary>The rule of the order that decides on the storm of our camp at a place, weighed on this hour's world, for an order's own words in the middle of its hour; null when none does.</summary>
        internal static StormRule StormRuleIn(World w, string place)
        {
            ToolInstance t = ForParty(Decider(w.S, w.Realm, place));
            return t == null ? null : StormRuleOf(t, w);
        }

        /// <summary>Why the storm guard holds a storm: who could come and when, how strong against the camp, and what they would do to it.</summary>
        private static string GuardReason(World.StormCheckResult c, World w, string place, double guard)
        {
            List<string> first = c.Comers.OrderByDescending(x => x.Strength).Take(3).Select(x => w.Name(x.Id) + " (strength " + Text.N((int)Math.Round(x.Strength)) + ") about " + Text.When(w.Hours + x.At)).ToList();
            float camp = w.Siege(place)?.Attackers ?? 0;
            return "enemy strength " + Text.N((int)Math.Round(c.ReliefStrength)) + " (" + c.ReliefCount + (c.ReliefCount == 1 ? " lord or army" : " lords and armies")
                   + (first.Count == 0 ? "" : c.ReliefCount > first.Count ? ", the strongest " + Text.List(first) : ", " + Text.List(first)) + ") could reach the camp" + (camp > 0 ? ", of strength " + Text.N((int)Math.Round(camp)) + "," : "")
                   + " within the " + Math.Round(c.Hours) + " hours a storm would last if nobody came, and, " + (c.Massed ? "holding back and striking together once the last of them is there" : "joining one by one as each arrives")
                   + " (the worse of the two), would " + (c.Won ? "leave the besiegers " + Math.Round(c.LeftShare * 100) + "% of their men, fewer than the " + Math.Round(guard * 100) + "% they must keep" : "turn it");
        }
        // ontology:end storm-held

        /// <summary>What holds a storm of the place the player is in, by a lord whose army has retreated from him.</summary>
        private const string AfterRetreat = "the rest after his army's retreat";

        private static StormRule StormRuleOf(ToolInstance t, World w = null)
        {
            if (!Besieges(t)) return null;
            StateDef st = t.Def.States[t.State];
            double Num(string k) => t.Settings.TryGetValue(k, out double v) ? v : 0;
            bool now = t.Memory.TryGetValue("storm_now", out object sn) && Expr.Truthy(sn) && Expr.Number(sn) > 0;
            var rule = new StormRule { Mode = (int)Math.Round(Num("storm")), Engines = (int)Math.Round(Num("storm_engines")), Ratio = (float)Num("storm_ratio"), Now = now };
            // the storm guard (0.19.1, Nov 13: storm only when no force that could reach the camp before the storm ends would turn it): the storm is held while a storm begun
            // now, with that relief joining the defenders as each arrives, would be lost or keep fewer than storm_guard of the besiegers' men.
            // 0.25.4 (Nov 27, run 20261126-1838-C2, day 168 at Dale): over a relief bar met too (storm_on_relief: it was left out until now, though the order says the guard
            // holds a storm whoever decides it); the camp stormed with about 23,000 of the enemy within reach, and they turned it. storm_guard 0 still switches it off.
            double guard = Num("storm_guard");
            if (guard > 0 && (now || rule.Mode != 2) && w != null && t.Order.At != null)
            {
                // 0.25.0 (item 21, run 20261125-2341-C2: the storm guard at Lasgalor flipped three times in 12 minutes, 4 wakes): an order whose own rules keep the guard's
                // hold ("held", our siege order, which keeps a hold or a clear for 2 hours unless a new force comes within reach) is held exactly while they hold it
                // Dec 25 (besiege.guard-goes-on): only the order that decides at the camp keeps it so; any other lord's is weighed anew each hour, so that a camp which gets a new leader
                // between two hours finds his rule held already (since the last three orders the rule for "held" is the deciding one's alone)
                bool kept = t.Def.Init.Exists(kv => string.Equals(kv.Key, "held", StringComparison.OrdinalIgnoreCase)) && Decider(w.S, w.Realm, t.Order.At) == t.Order.Party;
                bool hold = kept && t.Memory.TryGetValue("held", out object hv) && Expr.Number(hv) > 0;
                // Dec 23: an hour fires one remembering rule, so in the hour an earlier one did (a new order noting the camp it stands in, a relief bar met) the guard's own rule was not
                // reached and the storm went unguarded until the next: that rule is asked here, and holds this hour; it fires, and tells the agent, in the next
                if (kept && !hold) hold = GuardRuleHolds(t, st, w);
                World.StormCheckResult c = !kept || hold ? w.StormCheck(t.Order.At) : null;
                if (!kept) hold = c != null && !c.Clear(guard);
                else if (c != null && c.Clear(guard)) c = null;   // still held for its 2 hours, though this hour's weighing is clear
                if (hold)
                {
                    rule.Hold = true;
                    rule.HoldBy = "the storm guard";
                    if (c != null) t.GuardWhy = GuardReason(c, w, t.Order.At, guard);
                    rule.HoldWhy = c != null ? t.GuardWhy : "this hour's weighing finds a storm clear, but a decision of the guard stands for 2 hours; when it last held the storm, "
                                                            + (t.GuardWhy ?? "it had found a relief that could reach the camp and turn it");
                    rule.HoldEnds = c == null ? "it ends when those 2 hours are over, unless enemies come within reach who would turn a storm, or when the order's storm_guard is set to 0"
                                  : "it ends once a weighing (each hour, a decision stands 2 hours) finds that a storm would be won with at least " + Math.Round(guard * 100)
                                    + "% of the besiegers' men left, everybody counted who could still come in time, or when the order's storm_guard is set to 0";
                }
            }
            // module 0.27.2 (Nov 30): a storm long enough for the whole defending realm to come is held until the agent decides (storm_whole_realm 1 storms anyway);
            // an order begun before this version (no such setting) goes on as it was.
            // 0.31.3 (Dec 16, run 20261216-0808-C2, Erebor): and long enough for every lord of another realm that would fight beside the defenders (at war with the
            // besiegers, at peace with the place's realm) to come: held at 0 and 1, stormed at 2. Never while a battle is fought at the camp (nobody leaves it).
            double whole = Num("storm_whole_realm");
            if ((now || rule.Mode != 2) && w != null && t.Order.At != null && t.Settings.ContainsKey("storm_whole_realm") && whole < 2 && !w.CampBattle(t.Order.At))
            {
                World.StormCheckResult wc = w.StormCheck(t.Order.At);
                string realms = null;
                if (wc != null && whole <= 0 && wc.WholeRealm)
                {
                    realms = "a storm begun now would last about " + Math.Round(wc.Hours) + " hours if nobody came, long enough for every lord of " + wc.Realm + " to reach it, even from its farthest castle or town ("
                                   + wc.Farthest + ", about " + Math.Round(wc.RealmReach) + " hours off)"
                                   + (wc.Others.Count > 0 ? ", and of " + World.OthersText(wc) + ", whose lords would fight beside the defenders" : "")
                                   + ": the camp holds until you decide (storm_whole_realm " + (wc.Others.Count > 0 ? "2" : "1") + " storms anyway)";
                }
                else if (wc != null && wc.Others.Count > 0)
                {
                    realms = "a storm begun now would last about " + Math.Round(wc.Hours) + " hours if nobody came, long enough for every lord of " + World.OthersText(wc)
                                   + " to reach it, realms at war with you and at peace with " + wc.Realm + ", whose lords would fight beside the defenders: the camp holds until you decide (storm_whole_realm 2 storms anyway)";
                }
                if (realms != null)
                {
                    // beside the storm guard's hold, not in its place: two holds at once are both named (Dec 30, besiege.held-said)
                    const string by = "the question about whole realms", ends = "it also ends once a storm would no longer last that long";
                    rule.HoldBy = rule.Hold ? rule.HoldBy + " and " + by : by;
                    rule.HoldWhy = rule.Hold ? rule.HoldWhy + "; and " + realms : realms;
                    rule.HoldEnds = rule.Hold ? "the guard's hold: " + rule.HoldEnds + "; the question's: " + ends : ends;
                    rule.Hold = true;
                }
            }
            // the player is inside, and his army has retreated from him (Dec 30, battle-retreat.rest-no-storm): no storm meanwhile, though the camp stands and may go up
            if (w != null && Rests(t, w) && w.HeIsIn(t.Order.At))
            {
                string till = Text.When(w.Party(t.Order.Party).RestsTill), why = "his army has retreated from " + (Named(w, w.S.PlayerParty) ?? "an enemy") + ", and orders from before that against him rest until " + till, ends = "it ends then, or with a new order";
                rule.HoldBy = rule.Hold ? rule.HoldBy + " and " + AfterRetreat : AfterRetreat;
                rule.HoldWhy = rule.Hold ? rule.HoldWhy + "; and " + why : why;
                rule.HoldEnds = rule.Hold ? rule.HoldEnds + "; the rest: " + ends : ends;
                rule.Hold = true;
            }
            return rule;
        }

        /// <summary>
        /// Module 0.27.7 (Nov 30, run 20261130-0840-C2: four lords on a defend order of Framsburg, a castle with no village, sat inside it day after day sharing its few
        /// recruits; garrison's idle_days call-back of 0.27.6 did not reach them): how long the lord has stayed inside the one holding he is in, counted afresh when he
        /// goes into another, at a siege of it and at a battle of his. Every order, every hour; the language reads it as idle_at and idle_hours.
        /// </summary>
        private static void Idle(ToolInstance t, PartyRow me, World w)
        {
            string at = me.InSettlement;
            if (at == null) { t.IdleAt = null; t.IdleSince = double.NaN; return; }
            if (at != t.IdleAt || double.IsNaN(t.IdleSince) || me.InBattle || w.Besieged(w.Holding(at)))
            {
                t.IdleAt = at;
                t.IdleSince = w.Hours;
            }
        }

        // ---------- the ten orders (Dec 24): what an order remembers of itself beside its rules' own values ----------

        // under names no rule can write, so they go with the rest of its memory into a save, and into the copy an order is tried on
        private const string AsideKey = "(hours aside)", SeenKey = "(enemy last seen)", ChangedKey = "(changed)";

        /// <summary>The hours in which help, a shelter or a food trip kept him from his order (the language's hours_aside): those since the last look, when that one left him aside.</summary>
        private static void NoteAside(ToolInstance t, World w)
        {
            // and those in which his attack on the player rests after a retreat (Dec 30, battle-retreat.rest-after)
            if (t.Shelter == null && t.SupplyAt == null && t.ReliefOf == null && t.Sally == null && !t.Rested && !RestsNow(t, w, out _)) return;
            t.Memory[AsideKey] = AsideHours(t) + (double.IsNaN(t.AskedAt) ? 1 : Math.Max(0, w.Hours - t.AskedAt));   // the first look after a load: the hour since the save's
        }

        private static double AsideHours(ToolInstance t) => t.Memory.TryGetValue(AsideKey, out object v) && v is double d ? d : 0;

        /// <summary>
        /// Where and when the enemy this order names was last in sight while it ran, and what he was doing. The realm's own memory (Brain) keeps no sighting of a lord who marches in an army,
        /// only the army's, so once that army was out of sight he counted as last seen where he had stood alone, hours or days before; and it is empty after a load.
        /// </summary>
        private static void NoteSight(ToolInstance t, World w)
        {
            string id = t.Order.Target;
            if (id == null || t.Def.Target != "enemy_lord" || !w.InView(id)) return;
            PartyRow with = w.Lead(w.Party(id));
            t.Memory[SeenKey] = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
            {
                ["at"] = w.Hours, ["x"] = (double)with.X, ["y"] = (double)with.Y, ["doing"] = w.DoingOf(id), ["where"] = w.WhereOf(id)
            };
        }

        /// <summary>That sighting, when it is later than the realm's own of this party (and he isn't in sight now); else null.</summary>
        private static Dictionary<string, object> SeenLater(ToolInstance t, World w, string id)
            => id != null && id == t.Order.Target && t.Memory.TryGetValue(SeenKey, out object v) && v is Dictionary<string, object> seen && w.Hours - Expr.Number(seen["at"]) < w.SeenAgo(id) - 1e-6 ? seen : null;

        /// <summary>
        /// An attack or an escort goes on with whom its party marches now: with his army's leader while he is in one, with himself once it broke up. The move is given anew only when that
        /// party differs; one waiting for a storm to end stays waiting. Not out of the realm's sight, nor in a battle.
        /// </summary>
        private static void WithWhom(ToolInstance t, PartyRow me, World w)
        {
            if (t.Finished || me.InBattle || !MoveNow(t, out Move m) || m.Aim == null) return;
            string with = w.Lead(w.Party(m.Aim))?.Id;
            if (with == null || with == m.Party || with == me.Id || !w.InView(with)) return;
            t.Pending = new Move { Verb = m.Verb, Party = with, Aim = m.Aim };
            t.HasPending = true;
        }

        private static void Rules(ToolInstance t, Scope scope, World w)
        {
            // Dec 7 (KNOWN-FAULTS 1): a guard or harasser whose rules take him out of the castle or town he shelters in is noted, for the lords who come out with him
            string shelteredIn = GuardOrHarass(t) ? ShelteredIn(t, w) : null;
            FireRules(t, scope, w);
            if (GuardOrHarass(t)) NoteExit(t, shelteredIn, w);
        }

        /// <summary>The move he is about to be given (the one a rule chose this hour), else the one in force; false for none.</summary>
        private static bool MoveNow(ToolInstance t, out Move m)
        {
            m = t.HasPending ? t.Pending : t.Current;
            return t.HasPending || t.HasCurrent;
        }

        /// <summary>The same for whoever counts on him: with his attack on the player resting (RestsNow) he makes no move, he holds.</summary>
        private static bool MoveNow(ToolInstance t, World w, out Move m)
        {
            bool has = MoveNow(t, out m);
            if (RestsNow(t, w, out _)) m = new Move { Verb = "hold" };
            return has;
        }

        // ---------- an army that has retreated from the player keeps away from him for a while (Dec 30, contract retreat-rest) ----------

        /// <summary>Do this order's attacks on the player rest: his lord's army has retreated from him, the time isn't up, and the order answers no message sent since (RetreatRest, by the hour's copy)?</summary>
        private static bool Rests(ToolInstance t, World w)
        {
            PartyRow me = w.Party(t.Order.Party);
            if (me == null || !(me.RestsTill > w.Hours)) return false;
            // a copy made before the helper had put the message number in
            int last = me.RestsPoke == int.MaxValue && RetreatRest.Of(me.Id, w.Hours) is RetreatRest.Row now ? now.Poke : me.RestsPoke;
            return t.Order.Poke <= last;
        }

        /// <summary>Does it rest from this enemy: the player, or one attacked together with him (World.HisSide)?</summary>
        private static bool RestsFrom(ToolInstance t, World w, string enemy) => enemy != null && Rests(t, w) && w.HisSide().Contains(enemy);

        /// <summary>Would the move he is about to be given, or the one in force, lead him at the player while his order rests (his: that move)?</summary>
        private static bool RestsNow(ToolInstance t, World w, out Move his)
        {
            his = default;
            return Rests(t, w) && MoveNow(t, out his) && AtHim(t, his, w);
        }

        /// <summary>
        /// The lords of this realm whose orders lead them at the human player on this hour, for the answer to a word to their commander (battle-word.moves-nobody, named-lords): the order names him, or one
        /// of the army he rides in, and can attack, or its move now goes at one of them, at his siege, at the place he is in or the village he is at. Also while its lord is kept from it or rests. Of what
        /// the realm doesn't see nothing is given away. anew: lords who get another order just now, as the answer writes them. him: his name.
        /// </summary>
        internal static List<BattleWordOrder> AgainstHim(Snapshot s, ISet<string> anew, out string him)
        {
            World w = WorldFor(s);
            him = w.Name(s.PlayerParty);
            bool seen = w.InView(s.PlayerParty);
            var l = new List<BattleWordOrder>();
            foreach (ToolInstance t in InForceOf(w))
            {
                if (t.Finished || t.Left || Lifted(t) || t.Order.Lord == null || new[] { t.Order.Lord, t.Order.Party, t.Order.LordName }.Any(x => x != null && anew.Contains(x))) continue;
                bool names = t.Def.States.Values.Any(x => x.Do?.Verb == "engage") && w.IsHis(t.Order.Target);
                bool goes = MoveNow(t, out Move m) && (Strikes(t, m) && w.IsHis(m.Party)
                                                       || seen && (m.Verb == "defend" && w.HeBesieges(m.Place) || m.Verb == "besiege" && w.HeIsIn(m.Place) || m.Verb == "raid" && w.HeIsAt(m.Place)));
                if (!names && !goes) continue;
                l.Add(new BattleWordOrder { Lord = t.Order.Lord, Name = t.Order.LordName, Do = t.Def.Name, Until = Rests(t, w) ? w.Party(t.Order.Party).RestsTill : double.NaN });
            }
            return l;
        }

        private static bool AtHim(ToolInstance t, Move m, World w) => m.Verb == "defend" ? w.HeBesieges(m.Place) : m.Verb == "raid" ? w.HeIsAt(m.Place) : Strikes(t, m) && w.HisSide().Contains(m.Party);

        // until when his order's own step at the player was last held back, whether it was at the last look, and what a rule said of a step that rests (its state, and the words before they are filled in):
        // under names no rule can write, and into a save with the rest of its memory
        private const string RestedKey = "(rested until)", RestsKey = "(rests)", LateKey = "(said when the rest is over)";

        /// <summary>Would this state's own step lead him at the player while his order rests? A guard or harasser doesn't wait for him, he goes back to his round (BackToRound).</summary>
        private static bool StepRests(ToolInstance t, string state, World w, Scope scope)
            => Rests(t, w) && !GuardOrHarass(t) && state != null && t.Def.States.TryGetValue(state, out StateDef st) && st.Do != null && AtHim(t, Resolve(t, st.Do, scope, w, new List<string>()), w);

        /// <summary>
        /// The hours in which his order's own step at the player is held back count for no limit of the order that runs on hours, and those begin anew when the rest is over (battle-retreat.rest-after): its
        /// hours_running and hours_in_state count from there (HoursOf), and our attack's count of coming no closer begins as at its start. Its rules go on, so an enemy gone or peace ends it all the same.
        /// </summary>
        private static void NoteRested(ToolInstance t, World w, Scope scope)
        {
            // (a relief whose siege somebody else leads by now goes at that one, and weighs him first)
            bool other = Ours(t, "relieve") && w.Holding(t.Order.At) is SettlementRow at && w.Besieged(at) && at.Besieger != null && !w.HisSide().Contains(at.Besieger);
            if (!t.Finished && StepRests(t, t.State, w, scope) && !other)
            {
                t.Memory[RestedKey] = Math.Min(w.Party(t.Order.Party).RestsTill, w.Hours + 1);   // when it ends before the next look, that long
                t.Memory[RestsKey] = 1.0;
            }
            else if (t.Memory.Remove(RestsKey) || t.Rested) Anew(t, w, scope);   // Rested without a look in between: the game's side held him (Waits), and it is over already
        }

        /// <summary>
        /// The rest is over: he weighs the fight again before he moves, for his army is a beaten one now. Our relief weighs only before it sets out, so it begins at its first step again; our attack and our
        /// hunt weigh each hour, from this one on (HoursOf). A relief whose siege is over ends by its own rule.
        /// </summary>
        private static void Anew(ToolInstance t, World w, Scope scope)
        {
            bool relief = Ours(t, "relieve");
            if (t.Finished || !(relief ? t.Def.States[t.State].Do?.Verb == "engage" && w.Besieged(w.Holding(t.Order.At)) : Ours(t, "engage"))) return;
            foreach (KeyValuePair<string, Expr> kv in t.Def.Init) t.Memory[kv.Key] = kv.Value.Eval(scope);
            if (!relief) return;
            t.Memory.Remove(LateKey);   // it says anew what he does
            string from = t.State;
            bool aside = t.Shelter != null || t.SupplyAt != null || t.ReliefOf != null || t.Sally != null, had = t.HasPending;
            Move pending = t.Pending;
            Enter(t, t.Def.Start, scope, w);
            if (aside) { t.Pending = pending; t.HasPending = had; }   // what keeps him from his order goes on; afterwards he takes up this step (Resume)
            Log(t, from, t.State, "the rest after his army's retreat is over");
        }

        /// <summary>Since when the hours of a limit of his order count: since it was given or its step began, or since its own step at the player rested last.</summary>
        private static double CountsFrom(ToolInstance t, double since) => t.Memory.TryGetValue(RestedKey, out object v) && v is double until && until > since ? until : since;

        /// <summary>A rule had something to say of a step that rests after a retreat ("sets out now"): it is said once he does.</summary>
        private static void SaidLate(ToolInstance t, World w, Scope scope)
        {
            if (!t.Memory.TryGetValue(LateKey, out object v) || StepRests(t, t.State, w, scope)) return;
            t.Memory.Remove(LateKey);
            // not when his order has gone on to something else meanwhile
            if (!t.Finished && v is Dictionary<string, object> late && t.Def.States.TryGetValue(late["state"] as string ?? "", out StateDef then) && then.Do?.ToString() == t.Def.States[t.State].Do?.ToString()) Poke(t, Template.Fill(late["say"] as string, scope, x => Show(x, w)), w);
        }

        /// <summary>
        /// Does this move go at its party to fight it: an attack, the closing in before one (CloseIn), or an attacking order's ride to where he was last seen? A shadow that only trails him doesn't.
        /// </summary>
        private static bool Strikes(ToolInstance t, Move m)
            => m.Party != null && (m.Verb == "engage" || ((m.Verb == "toward" || m.Verb == "shadow") && t.CloseOn == m.Party) || (m.Verb == "toward" && t.Def.States.Values.Any(s => s.Do?.Verb == "engage")));

        /// <summary>The game's side has made him hold instead of the move at the player that is in force here (Orders.Rests): it waits here too, and is tried again each hour (Issue).</summary>
        public static void Waits(int id)
        {
            if (!ById.TryGetValue(id, out ToolInstance t) || !t.HasCurrent || !(t.Current.Verb == "defend" || t.Current.Verb == "raid" || Strikes(t, t.Current))) return;
            if (!t.HasPending) { t.Pending = t.Current; t.HasPending = true; }
            t.Current = new Move { Verb = "hold" };
            t.Rested = true;
        }

        /// <summary>
        /// A guard or harasser who was striking at the player when his army retreated from him is back on his round, as after an enemy he has lost from sight: by his order's own rule for that. Whom he
        /// leaves alone meanwhile stands in his order's own table (Scope.Left).
        /// </summary>
        private static void BackToRound(ToolInstance t, PartyRow me, World w, Scope scope)
        {
            if (!Rests(t, w) || !GuardOrHarass(t) || me.InBattle || !t.Def.States.TryGetValue(t.State, out StateDef st) || st.Do?.Verb != "engage" || !w.HisSide().Contains(Resolve(t, st.Do, scope, w).Party ?? "")) return;
            string from = t.State;
            TransitionDef back = st.When.FirstOrDefault(r => string.Equals(r.Go, t.Def.Start, StringComparison.OrdinalIgnoreCase));
            for (int i = 0; back != null && i < back.Set.Count; i++) Remember(t, back.Set[i].Key, back.SetAt[i], back.Set[i].Value, scope);
            Enter(t, t.Def.Start, scope, w);
            Log(t, from, t.State, "his army has retreated from the enemy he was striking");
        }

        /// <summary>
        /// The castle or town a lord is sheltering in under his order's own rules (Dec 7, KNOWN-FAULTS 1): he is inside it and his move is to go into it (defend's and
        /// harass's shelter); null otherwise. A lord sheltering under the safety rule (Shelter) comes out by that rule, not with his mates, so he is not counted.
        /// </summary>
        internal static string ShelteredIn(ToolInstance t, World w)
        {
            if (t == null || t.Finished || t.Shelter != null) return null;
            string h = w.Party(t.Order.Party)?.InSettlement;
            if (h == null || !World.IsFort(w.Holding(h))) return null;
            return MoveNow(t, out Move m) && m.Verb == "enter" && m.Place == h ? h : null;
        }

        /// <summary>After a guard's or harasser's rules (Dec 7, KNOWN-FAULTS 1): he came out of the holding he sheltered in (his move now goes anywhere but into a holding), or he shelters again.</summary>
        private static void NoteExit(ToolInstance t, string wasIn, World w)
        {
            if (MoveNow(t, out Move m) && m.Verb == "enter") { t.OutOf = null; t.OutAt = double.NaN; return; }
            if (wasIn == null || t.Finished) return;
            t.OutOf = wasIn;
            t.OutAt = w.Hours;
        }

        /// <summary>Lords who came out of one castle or town within this many hours of each other came out together (Dec 7, KNOWN-FAULTS 1).</summary>
        public const double OutTogetherHours = 1;

        /// <summary>
        /// The guards and harassers who came out with this lord (Dec 7, KNOWN-FAULTS 1): the lords holding a guard or harass order who came out of the castle or town he
        /// came out of within OutTogetherHours of him, neither of them sheltering since; null when none (or he did not come out of one). World.Friends counts them at his
        /// own place while they can reach him within join_hours, the same group his come-out counted (strength_out), so he is not sent back in alone an hour later.
        /// </summary>
        internal static HashSet<string> OutWith(string party, out string outOf)
        {
            outOf = null;
            ToolInstance t = ForParty(party);
            if (!GuardOrHarass(t) || t.OutOf == null || double.IsNaN(t.OutAt)) return null;
            outOf = t.OutOf;
            HashSet<string> set = null;
            foreach (ToolInstance o in ById.Values)
                if (o != t && o.OutOf == t.OutOf && !double.IsNaN(o.OutAt) && Math.Abs(o.OutAt - t.OutAt) <= OutTogetherHours + 1e-6 && GuardOrHarass(o) && o.Order.Party != null)
                    (set ?? (set = new HashSet<string>(StringComparer.Ordinal))).Add(o.Order.Party);
            return set;
        }

        private static void FireRules(ToolInstance t, Scope scope, World w, string only = null)
        {
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { t.State };
            for (int hop = 0; hop < 3 && !t.Finished; hop++)
            {
                StateDef st = t.Def.States[t.State];
                TransitionDef fired = null;
                foreach (TransitionDef tr in st.When)
                    if (tr.If != null && (only == null || tr.Go == only) && Expr.Truthy(tr.If.Eval(scope))) { fired = tr; break; }
                if (fired == null) return;
                for (int i = 0; i < fired.Set.Count; i++) Remember(t, fired.Set[i].Key, fired.SetAt[i], fired.Set[i].Value, scope);
                // what a rule says as it ends the order goes out with where its lord goes from there (Finish), in one message
                scope.Telling = true;
                string says = fired.Poke != null ? Template.Fill(fired.Poke, scope, v => Show(v, w)) : null;
                scope.Telling = false;
                if (says != null && !string.Equals(fired.Go, t.State, StringComparison.OrdinalIgnoreCase) && StepRests(t, fired.Go, w, scope))
                {
                    t.Memory[LateKey] = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) { ["state"] = t.Def.States[fired.Go].Name, ["say"] = fired.Poke };
                    says = null;
                }
                bool ends = t.Def.States.TryGetValue(fired.Go, out StateDef last) && last.End != null && !string.Equals(fired.Go, t.State, StringComparison.OrdinalIgnoreCase);
                if (says != null && !ends) Poke(t, says, w, fired.News, fired.Reason);
                if (says != null) t.SaidAt = w.Hours;
                t.EndNews = ends ? fired.News : null;
                t.EndReason = ends ? fired.Reason : null;
                string from = t.State;
                if (string.Equals(fired.Go, from, StringComparison.OrdinalIgnoreCase))
                {
                    // a rule that stays in its state only remembers something (and maybe calls back): once an hour
                    Log(t, from, from, fired.IfText);
                    return;
                }
                Enter(t, fired.Go, scope, w, ends ? says : null);
                Log(t, from, fired.Go, fired.IfText);
                if (!visited.Add(fired.Go)) return;
            }
        }

        /// <summary>
        /// A rule's set: a plain name, or a table's entry ("visited[stop]", 0.13), the table made when it is not one yet. A list between the brackets sets an entry
        /// for each of its items (Dec 24: screen and watch mark every army they tell of in one message).
        /// </summary>
        private static void Remember(ToolInstance t, string name, Expr at, Expr value, Scope scope)
        {
            object v = value?.Eval(scope);
            if (at == null) { t.Memory[name] = v; return; }
            object k = at.Eval(scope);
            foreach (string key in k is List<object> many ? many.Select(Expr.Key).ToList() : new List<string> { Expr.Key(k) })
            {
                if (key == null) { Diag.Count("tool:no key"); continue; }   // an entry for none is not kept
                if (!(t.Memory.TryGetValue(name, out object o) && o is Dictionary<string, object> table))
                    t.Memory[name] = table = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                table[key] = v;
            }
        }

        private static void Enter(ToolInstance t, string state, Scope scope, World w, string says = null)
        {
            StateDef left = t.Entered && t.State != null && t.Def.States.TryGetValue(t.State, out StateDef l) ? l : null;
            t.State = t.Def.States.ContainsKey(state) ? t.Def.States[state].Name : state;
            t.StateSince = w.Hours;
            t.MoveSince = w.Hours;   // a state's move begins when it is entered, even the same move again (a wait counts its hours anew)
            t.Entered = true;
            StateDef st = t.Def.States[t.State];
            if (st.End != null)
            {
                if (st.End == "hold") KeepStand(t, left, scope, w);
                Finish(t, st, scope, w, says);
                return;
            }
            // a state with no move only decides (0.13): the lord keeps the move he has (a tool's first state holds him); since 0.19 also the move a state entered
            // earlier in the same hour has just set, not yet given (harass's first hour: roam set the patrol, round decided, and the patrol became a hold)
            if (st.Do == null && (t.HasCurrent || t.HasPending)) return;
            t.Pending = Resolve(t, st.Do, scope, w);
            t.HasPending = true;
        }

        // ---------- standing where an order sent him (Dec 24) ----------

        /// <summary>Standing just outside a place he was ordered to leave: the spot itself is where he stands.</summary>
        private static Move OutsideHere(PartyRow me) => me == null ? default : new Move { Verb = "post", X = me.X, Y = me.Y };

        private static bool ToAPlace(string verb) => verb == "goto" || verb == "enter" || verb == "near" || verb == "post";

        /// <summary>An order ends with its lord standing: where the step just left had sent him, if it was a place, is where he stands from now on.</summary>
        private static void KeepStand(ToolInstance t, StateDef left, Scope scope, World w)
        {
            Move to = left?.Do?.Verb == "leave" ? OutsideHere(w.Party(t.Order.Party)) : left?.Do == null ? (MoveNow(t, out Move now) ? now : default) : ToAPlace(left.Do.Verb) ? Resolve(t, left.Do, scope, w) : default;
            t.HasStand = ToAPlace(to.Verb);
            t.Stand = to;
        }

        /// <summary>Is he at the place he stands at: inside it (a village: at it, since it lets him in and straight out), close to it, or on his post?</summary>
        private static bool AtStand(ToolInstance t, PartyRow me, World w)
        {
            if (t.Stand.Verb == "post") return Math.Sqrt((me.X - t.Stand.X) * (me.X - t.Stand.X) + (me.Y - t.Stand.Y) * (me.Y - t.Stand.Y)) <= 1.5;
            double near = w.Near(me.Id, t.Stand.Place);
            if (t.Stand.Verb == "near") return near <= StallNear;
            return me.InSettlement == t.Stand.Place || (!World.IsFort(w.Holding(t.Stand.Place)) && near <= 1);
        }

        /// <summary>
        /// Back to the place his order sent him to (the reader's find of Dec 24: after a shelter or a food trip he held wherever that left him). A place to be inside that
        /// is no longer the realm's or an ally's ends the order (my entry orders.place-lost): the agent is told and he goes on guard.
        /// </summary>
        private static void GoBack(ToolInstance t, World w)
        {
            SettlementRow h = w.Holding(t.Stand.Place);
            t.HasPending = false;
            if ((t.Stand.Verb == "goto" || t.Stand.Verb == "enter") && !(h != null && (h.Faction == w.Realm || w.Ally(h.Faction))))
            {
                t.HasStand = t.GoingBack = false;
                GoOnGuard(t, w, w.Name(t.Stand.Place) + " is no longer friendly, so " + t.Order.LordName + " does not go back there: his " + t.Def.Name + " order is over.");
                return;
            }
            t.GoingBack = true;
            t.Pending = t.Stand;
            t.HasPending = true;
        }

        /// <summary>An hour of the way back: there, he stands again; the place lost meanwhile, his order is over.</summary>
        private static void Back(ToolInstance t, PartyRow me, World w)
        {
            if (AtStand(t, me, w))
            {
                t.GoingBack = false;
                t.Pending = new Move { Verb = "hold" };
                t.HasPending = true;
                Log(t, "going back", t.State, "back at the place he was sent to");
                return;
            }
            SettlementRow h = w.Holding(t.Stand.Place);
            if ((t.Stand.Verb == "goto" || t.Stand.Verb == "enter") && !(h != null && (h.Faction == w.Realm || w.Ally(h.Faction)))) GoBack(t, w);
        }

        /// <summary>
        /// The very order its lord already holds, given again (Dec 24): when that order had ended with him standing at a place and he isn't there any more, nor on an
        /// errand he comes back from, he goes back there, and the receipt says so.
        /// </summary>
        /// <param name="poke">The message it answers now, when that is a later one than the order's own.</param>
        public static void SameAgain(int id, int poke = -1)
        {
            if (!ById.TryGetValue(id, out ToolInstance t)) return;
            t.Order.ByItself = null;   // a guard he went on by himself is the agent's order from now on
            if (poke > t.Order.Poke) NewerNow(t, poke);
            if ((t.Nowhere || t.GuardDue != null) && !t.Left)
            {
                // that order was over, and he only held for want of a holding to guard: it starts anew
                Diag.Event("tool", "same order again", new { id, tool = t.Def.Name, lord = t.Order.Lord, starts_anew = true });
                t.Order.Id = id;
                Start(id, t.Order);
                NoteForReceipt(id, "that order was over, so it starts again from its beginning");
                return;
            }
            // an order that is over, but for one that left him standing at a place, starts anew (Dec 25, ticket C8: it "went on as it was", which was to do nothing)
            if (t.Finished && !t.Left && t.GuardDue == null && (t.Def.Own || !t.HasStand) && t.Shelter == null && t.SupplyAt == null && t.ReliefOf == null)
            {
                Diag.Event("tool", "same order again", new { id, tool = t.Def.Name, lord = t.Order.Lord, starts_anew = true });
                t.Order.Id = id;
                Start(id, t.Order);
                NoteForReceipt(id, "that order was over, so it starts again from its beginning");
                return;
            }
            if (!t.Finished || !t.HasStand || t.GoingBack || t.Shelter != null || t.SupplyAt != null || t.ReliefOf != null) return;
            Snapshot s = t.Owner?.Latest ?? Brain.LatestFor(t.Order.Realm);
            if (s?.Watched == null) return;
            World w = WorldFor(s, t);
            PartyRow me = w.Party(t.Order.Party);
            if (me == null || me.Attached || AtStand(t, me, w)) return;
            t.HasCurrent = false;
            GoBack(t, w);
            Diag.Event("tool", "same order again", new { id, tool = t.Def.Name, lord = t.Order.Lord, place = t.Stand.Place, goes_back = t.GoingBack });
            if (!t.GoingBack) return;
            NoteForReceipt(id, t.Order.LordName + " is not at " + (t.Stand.Place != null ? w.Name(t.Stand.Place) : "his post") + " any more, so he goes back there");
            Issue(t, w);
        }

        /// <summary>
        /// The order answers a later message now. If its attack on the player rested after a retreat and no longer does by that, he goes at him at once, also out of a shelter from him
        /// (battle-retreat.rest-new-order).
        /// </summary>
        private static void NewerNow(ToolInstance t, int poke)
        {
            Snapshot s = t.Owner?.Latest ?? Brain.LatestFor(t.Order.Realm);
            PartyRow me = s?.Watched != null && t.Order.Party != null && s.PartyById.TryGetValue(t.Order.Party, out PartyRow r) ? r : null;
            World w = me != null && (t.Rested || me.RestsTill > s.Hours) ? WorldFor(s, t) : null;
            var scope = w == null ? null : new Scope(t, w);
            bool rested = w != null && (t.Rested || Rests(t, w)), step = rested && (t.Rested || StepRests(t, t.State, w, scope));
            t.Order.Poke = poke;
            if (!rested || Rests(t, w) || t.Finished || t.Left || me.Attached || !t.Entered) return;
            string him = Named(w, w.S.PlayerParty) ?? "the enemy his army retreated from";
            t.Memory.Remove(RestsKey);
            if (step) Anew(t, w, scope);
            t.Memory.Remove(LateKey);   // the receipt says it
            if (t.Shelter != null && t.ShelterFrom != null && w.HisSide().Contains(t.ShelterFrom)) { EndShelter(t); Resume(t, scope, w); }
            if (t.Shelter == null && t.SupplyAt == null && t.ReliefOf == null && t.Sally == null)
            {
                if (Ours(t, "relieve")) FireRules(t, scope, w);   // it weighs first, as one just given does
                if (!t.Finished) CloseIn(t, me, w, scope);
            }
            Issue(t, w);
            bool goes = !t.Finished && MoveNow(t, out Move now) && AtHim(t, now, w), relief = Ours(t, "relieve");
            if (goes || (relief && step) || GuardOrHarass(t))
                NoteForReceipt(t.Id, (t.Order.LordName ?? t.Order.Lord) + (goes ? " goes at " + him + " again now" : relief ? " weighs the fight anew, and doesn't set out yet" : " may strike at " + him + " again") + ": this order ends " + AfterRetreat + " for him");
        }

        /// <summary>
        /// A lord this many in-game hours standing still on his way to a place, still farther from it than StallNear, is stuck (0.25.0: 12, counted by where he stands
        /// alone; it was 6 hours counted from the order's last change of step); told again only after StallAgain more.
        /// </summary>
        public const double StallHours = 12, StallNear = 6, StallAgain = 24;
        /// <summary>The step toward a reachable point along the way, once a stand (0.25.0): about this many hours of his march along it, and at most this long.</summary>
        public const double DetourHours = 3, DetourLimit = 4;

        /// <summary>The place or point the lord's move in force takes him to, and how far from it he is now (NaN: his move goes nowhere, or he is where it stops him).</summary>
        private static double GoingTo(ToolInstance t, PartyRow me, World w, out string place, out bool toPlace)
        {
            place = null;
            toPlace = false;
            if (!t.HasCurrent) return double.NaN;
            string verb = t.Current.Verb;
            // 0.13: a stop to recruit or sell at is a place to get to as well; 0.25.0: a food trip's market too
            toPlace = verb == "near" || verb == "goto" || verb == "enter" || verb == "recruit" || verb == "sell" || verb == "buy" || verb == "supply";
            bool toSpot = verb == "post" || verb == "toward";
            if (!toPlace && !toSpot) return double.NaN;
            if (toPlace) { place = t.Current.Place; return w.Near(me.Id, place); }
            return Math.Sqrt((me.X - t.Current.X) * (me.X - t.Current.X) + (me.Y - t.Current.Y) * (me.Y - t.Current.Y));
        }

        /// <summary>
        /// Hours the lord holding an order has stood still on his way somewhere (0.25.0, item 2: his page says so instead of an arrival time), once that is at least
        /// StallHours; NaN otherwise. Worker.
        /// </summary>
        public static double StillHours(string party, double now)
        {
            if (party == null) return double.NaN;
            foreach (ToolInstance t in ById.Values)
                if (t.Order.Party == party && (!t.Finished || t.GoingBack) && !double.IsNaN(t.StillSince) && now - t.StillSince >= StallHours - 1e-6) return now - t.StillSince;
            return double.NaN;
        }

        /// <summary>
        /// A march that stopped short (0.12.1; 0.25.0, item 2). Run 20261125-2341-C2: Elbereth stood at one spot near Celebcharn for about 936 hours and Durin for about
        /// 1,534, while the add-on's own alarm fired 132 times into its logs and the agent's notice fired 5 times, since its count of standing still began again at
        /// every change of the order's step (the guard loop changes step every 6 to 7 hours) and was switched off on food trips and in shelter. Now standing still is
        /// counted by where he stands alone, across the whole order (its steps, food trips and shelters): only a move of more than a map unit begins it again, and so
        /// does being inside a holding, in a fight, at a siege or near where he is going. After StallHours still while more than StallNear from where his move takes
        /// him, the agent is told in one line (and again after every StallAgain more), and the order tries once a step toward a reachable point about DetourHours of
        /// his march along the game's own way there (Ways), before it takes up its own move again. The order is kept.
        /// </summary>
        private static void Stalled(ToolInstance t, PartyRow me, World w, Scope scope)
        {
            double d = GoingTo(t, me, w, out string place, out bool toPlace);
            bool settled = me.InBattle || me.InSettlement != null || me.Besieging != null || me.Raiding != null;
            // on the detour, or a detour just ended: no count meanwhile
            if (settled || double.IsNaN(d) || d <= (toPlace ? StallNear : 3) || !double.IsNaN(t.DetourUntil))
            {
                t.StillSince = double.NaN;
                if (double.IsNaN(t.DetourUntil)) t.DetourTried = false;
                return;
            }
            double dx = me.X - t.StillX, dy = me.Y - t.StillY;
            bool moved = dx * dx + dy * dy > 1;
            if (double.IsNaN(t.StillSince) || moved)
            {
                t.StillSince = w.Hours;
                t.StillX = me.X;
                t.StillY = me.Y;
                // a new stand only once he has moved: a count begun again after a detour that took him nowhere keeps what was told and tried
                if (moved) { t.StallTold = double.NaN; t.DetourTried = false; }
                return;
            }
            double still = w.Hours - t.StillSince;
            if (still < StallHours - 1e-6 || (!double.IsNaN(t.StallTold) && w.Hours - t.StallTold < StallAgain - 1e-6)) return;
            t.StallTold = w.Hours;
            string where = toPlace ? w.Name(place) : Spots.Describe(w.S, t.Current.X, t.Current.Y);
            // the game's own way there (the proven copy of its way-finder): none at all, or a reachable point a few hours along it to step to first
            float tx = t.Current.X, ty = t.Current.Y;
            if (toPlace && w.Holding(place) is SettlementRow ph) { tx = ph.Gx != 0 || ph.Gy != 0 ? ph.Gx : ph.X; ty = ph.Gx != 0 || ph.Gy != 0 ? ph.Gy : ph.Y; }
            List<float[]> way = Ways.Between(me.X, me.Y, tx, ty, out bool real);
            bool noWay = real && way == null;
            bool detour = false;
            if (!t.DetourTried && !noWay && real && way != null && way.Count >= 2)
            {
                t.DetourTried = true;
                double along = Math.Max(4, DetourHours * w.PerHour(me));
                if (PointAlong(way, along, out float px, out float py) && (px - me.X) * (px - me.X) + (py - me.Y) * (py - me.Y) > 4)
                {
                    detour = true;
                    t.DetourUntil = w.Hours + DetourLimit;
                    t.DetourX = px;
                    t.DetourY = py;
                    t.Pending = new Move { Verb = "toward", X = px, Y = py };
                    t.HasPending = true;
                }
            }
            Diag.Count("tool:stalled");
            Diag.Event("tool", "stalled", new { id = t.Id, tool = t.Def.Name, lord = t.Order.Lord, state = t.State, move = t.Current.ToString(), distance = Math.Round(d, 1), hours = Math.Round(still, 1), no_way = noWay, detour });
            Tell(t, t.Order.LordName + " has not moved for " + Math.Round(still) + " hours, " + Text.D((float)d) + " from " + where + "; "
                    + (noWay ? "he cannot reach " + where + " by land from where he stands, so he may be stuck." : "he may be stuck.")
                    + (detour ? " He first tries a step a few hours along the road there." : "") + " His order is kept.", w);
        }

        /// <summary>The point at this distance along a way (its first corner where it starts), or its end if it is shorter.</summary>
        internal static bool PointAlong(List<float[]> way, double along, out float x, out float y)
        {
            x = y = 0;
            if (way == null || way.Count < 2) return false;
            double left = along;
            for (int i = 1; i < way.Count; i++)
            {
                float ax = way[i - 1][0], ay = way[i - 1][1], bx = way[i][0], by = way[i][1];
                double seg = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
                if (seg >= left && seg > 1e-6)
                {
                    double k = left / seg;
                    x = (float)(ax + (bx - ax) * k);
                    y = (float)(ay + (by - ay) * k);
                    return true;
                }
                left -= seg;
            }
            x = way[way.Count - 1][0];
            y = way[way.Count - 1][1];
            return true;
        }

        /// <summary>
        /// The detour of a stand (0.25.0, item 2): over once he is at its point or its time is up, or when anything else gave him a new move meanwhile; then the move
        /// his order wants now is given again (the shelter's, the food trip's, or his state's).
        /// </summary>
        private static void Detour(ToolInstance t, PartyRow me, World w, Scope scope)
        {
            if (double.IsNaN(t.DetourUntil)) return;
            bool mine = t.HasCurrent && t.Current.Verb == "toward" && t.Current.Party == null && Math.Abs(t.Current.X - t.DetourX) < 0.5f && Math.Abs(t.Current.Y - t.DetourY) < 0.5f;
            bool pendingMine = t.HasPending && t.Pending.Verb == "toward" && t.Pending.Party == null && Math.Abs(t.Pending.X - t.DetourX) < 0.5f && Math.Abs(t.Pending.Y - t.DetourY) < 0.5f;
            if (t.HasPending && !pendingMine) { t.DetourUntil = double.NaN; return; }   // something else moved him: the detour is over
            if (pendingMine || !mine) return;
            double gap = Math.Sqrt((me.X - t.DetourX) * (me.X - t.DetourX) + (me.Y - t.DetourY) * (me.Y - t.DetourY));
            if (gap > 1.5 && w.Hours < t.DetourUntil) return;
            t.DetourUntil = double.NaN;
            t.StillSince = double.NaN;
            Log(t, "detour", t.State, gap <= 1.5 ? "reached the point along the way" : "the detour's time is up");
            if (t.Shelter != null && t.Shelter != Away) { t.Pending = new Move { Verb = t.Running ? "near" : "enter", Place = t.Shelter }; t.HasPending = true; }
            else if (t.SupplyAt != null) { t.Pending = new Move { Verb = "buy", Place = t.SupplyAt }; t.HasPending = true; }
            else Resume(t, scope, w);
        }

        // ontology:begin orders-begun
        // ---------- an order that doesn't begin, and a lord who can't come any more (Dec 30) ----------

        private static bool Ours(ToolInstance t, string tool) => t?.Def != null && t.Def.Author == "ours" && string.Equals(t.Def.Name, tool, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Every hour of every order in force, whatever keeps its lord from it: whether it has begun, and whether a lord it waits for can't come any more. In my own game a guard sat in Erebor for
        /// two days with an order to Dale, 14 lords waited 160 hours for one who was shut in, and nobody told my lieutenant. It only tells: no order does anything else for it.
        /// </summary>
        private static void Begins(ToolInstance t, PartyRow me, World w)
        {
            if (t.Tried || t.BeginOld || t.Finished || t.Left) return;
            NoteBegin(t, me, w);
            if (w.FirstLook) return;   // the others ordered in the same answer still hold what they held before
            LordsLost(t, w);
            if (t.BeginTold) return;
            string holds = NotBegun(t, w, out string reason, out bool told);
            if (holds == null)
            {
                if (!t.SomeoneCame && w.Hours - t.Started >= Safer.BeginHours - 1e-6 && WaitedFor(t, w, true).Count > 0 && NobodyComes(t, w, out _) == null) t.SomeoneCame = true;
                return;
            }
            if (told) return;   // he shelters, rides to help or stands still, and the agent has heard so already
            t.BeginTold = true;
            string lord = t.Order.LordName ?? t.Order.Lord, hours = Math.Round(w.Hours - (reason == "nobody_came" ? t.Started : t.BeginAt)) + " hours";
            string to = Named(t).FirstOrDefault();
            double far = to == null ? double.NaN : Gap(w, me.X, me.Y, to);
            Diag.Count("tool:not begun, " + reason);
            Diag.Event("tool", "not begun", new { id = t.Id, tool = t.Def.Name, lord = t.Order.Lord, state = t.State, reason, holds, from = Num(Math.Round(t.BeginFrom, 1)), distance = Num(Math.Round(far, 1)) });
            string text = reason == "nobody_came"
                ? "Nobody whom " + lord + " waits for" + (MeetsAt(t) is string meets ? " at " + w.Name(meets) : "") + " is there or on his way, " + hours + " after his order: " + holds + ". " + WaitsUntil(t, w, lord + " waits on")
                : lord + " has not set out on his " + t.Def.Name + " order" + (to != null ? " (" + Show(to, w) + ")" : "") + ", " + hours + (t.BeginAt > t.Started + 1 ? " after his waiting was over: " : " after it was given: ")
                  + (holds.Length > 0 ? holds : "nothing is known that holds him") + "." + (double.IsNaN(far) ? "" : " He is " + Text.D((float)far) + " from " + (w.Holding(to) != null || Spots.Is(to) ? "there" : "him") + (double.IsNaN(t.BeginFrom) ? "" : ", and was " + Text.D((float)t.BeginFrom) + " then") + ".");
            Tell(t, text + " His order goes on.", w, "not_begun", reason);
        }

        /// <summary>
        /// What holds an order that hasn't begun, in words; empty when nothing is known that does; null when it has begun, isn't due yet or is never meant (orders.not-set-out,
        /// gather.nobody-comes). Asked for a list or a page, nothing is told or noted.
        /// </summary>
        public static string NotBegun(ToolInstance t, World w) => NotBegun(t, w, out _, out _);

        private static string NotBegun(ToolInstance t, World w, out string reason, out bool told)
        {
            reason = null;
            told = false;
            PartyRow me = t == null || t.BeginOld || t.Finished || t.Left || double.IsNaN(t.BeginAt) ? null : w.Party(t.Order.Party);
            if (me == null) return null;
            bool stays = !t.SetOut && !LetsHimWait(t) && w.Hours - t.BeginAt >= Safer.BeginHours - 1e-6 && (Leaves(t) || Named(t).Count > 0);
            if (stays)
            {
                string holds = HeldBy(t, me, w, out reason, out told);
                if (holds != null) return holds;
                if (w.Hours - t.BeginHeld < 3) return null;   // let go an hour or two ago: his way has just begun
                if (w.Hours - CountsFrom(t, t.BeginAt) < Safer.BeginHours - 1e-6) return null;   // and one that rested after a retreat has all of these hours anew
                if (t.NoWay == null) t.NoWay = HasNoWay(t, me, w);
                told = !double.IsNaN(t.StallTold);
                if (t.NoWay == true) { reason = "no_way"; return "there is no way by land to it from where he stands"; }
            }
            if (w.Hours - t.Started >= Safer.BeginHours - 1e-6 && NobodyComes(t, w, out bool known) is string nobody) { reason = "nobody_came"; told = known; return nobody; }
            if (!stays) return null;
            reason = "unknown";
            return "";
        }

        /// <summary>
        /// Has he set out: is he at one of the things his order names, or nearer to it by Safer.BeginNearer than when he should have left? Behind a party that moves, on an errand that takes him
        /// elsewhere first (a tour, a market on the way) and on a road the game marches him there by, the way he has gone counts as well. Once he has, the order has begun for good.
        /// </summary>
        private static void NoteBegin(ToolInstance t, PartyRow me, World w)
        {
            NoteWaited(t, me, w);
            bool first = double.IsNaN(t.BeginAt), waits = LetsHimWait(t);
            List<string> names = Named(t);
            if (first || (!t.SetOut && (waits || t.BeginWaits)))
            {
                t.BeginAt = first && !double.IsNaN(t.Started) ? t.Started : w.Hours;
                t.BeginFrom = names.Count == 0 ? double.NaN : Gap(w, me.X, me.Y, names[0]);
                t.BeginX = me.X;
                t.BeginY = me.Y;
                t.NoWay = null;
            }
            t.BeginWaits = waits;
            if (t.SetOut || waits) return;
            if (float.IsNaN(t.BeginX) || float.IsNaN(t.BeginY)) { t.BeginX = me.X; t.BeginY = me.Y; }
            if (Leaves(t)) { t.SetOut = me.InSettlement == null; return; }
            bool held = HeldBy(t, me, w, out _, out _) != null;
            bool gone = !held && Math.Sqrt((me.X - t.BeginX) * (me.X - t.BeginX) + (me.Y - t.BeginY) * (me.Y - t.BeginY)) >= Safer.BeginNearer;
            string verb = MoveNow(t, out Move m) ? m.Verb : null;
            bool errand = verb == "tour" || verb == "supply" || verb == "recruit";
            for (int i = 0; i < names.Count && !t.SetOut; i++)
            {
                string x = names[i];
                double now = Gap(w, me.X, me.Y, x), was = i == 0 && !double.IsNaN(t.BeginFrom) ? t.BeginFrom : Gap(w, t.BeginX, t.BeginY, x);
                PartyRow p = w.Holding(x) == null ? w.Party(x) : null;
                bool marches = Forecast.Marching(me) && (Views.Toward(me) == x || (w.Locate(x, out float px, out float py, out _, out _) && (me.Tx != 0 || me.Ty != 0) && (me.Tx - px) * (me.Tx - px) + (me.Ty - py) * (me.Ty - py) <= 25f));
                t.SetOut = IsAt(t, me, w, x, now) || was - now >= Safer.BeginNearer - 1e-6 || (gone && (errand || marches || p != null || (w.Holding(x) == null && !Spots.Is(x))));
            }
            if (!held) return;
            // has his order said anything since it has kept him: a guard says which siege or whose march he shelters from an hour or two after he has turned in, and nothing of a mere danger near him
            t.HeldSaid = t.SaidAt == w.Hours || (w.Hours - t.BeginHeld < 3 && t.HeldSaid);
            // where a shelter, a market or a fight took him is no way behind his enemy
            t.BeginHeld = w.Hours;
            t.BeginX = me.X;
            t.BeginY = me.Y;
        }

        /// <summary>An order that is over once he is out of the holding he stands in: it names no place, and he has begun it when he is outside.</summary>
        private static bool Leaves(ToolInstance t) => Ours(t, "leave");

        /// <summary>
        /// What an order names, first what its lord goes to: its place, its lord or enemy, its stops. A relief that strikes goes at the camp's leader, and one that gathers or besieges at its place alone.
        /// </summary>
        private static List<string> Named(ToolInstance t)
        {
            var list = new List<string>();
            void Add(string x) { if (x != null && !list.Contains(x)) list.Add(x); }
            if (Ours(t, "relieve") && t.Memory.TryGetValue("target", out object foe)) Add(foe as string);
            Add(t.Order.At);
            Add(t.Order.Target);
            foreach (string x in t.Order.Places) Add(x);
            return list;
        }

        /// <summary>
        /// Does the step his order is in let him stay where he is (hold, wait): an order to stand, a relief until it is strong enough, a leader near the walls who waits for the others? Not a step that
        /// only decides which comes next and always goes on (goto's first), where a food trip or a shelter may have caught him.
        /// </summary>
        private static bool LetsHimWait(ToolInstance t)
        {
            if (t.State == null || !t.Def.States.TryGetValue(t.State, out StateDef st)) return false;
            if (!Ours(t, "relieve") && st.When.Exists(r => !string.Equals(r.Go, st.Name, StringComparison.OrdinalIgnoreCase) && string.Equals(r.IfText?.Trim(), "true", StringComparison.OrdinalIgnoreCase))) return false;
            string verb = st.Do?.Verb ?? (MoveNow(t, out Move m) ? m.Verb : null);
            return verb == null || verb == "hold" || verb == "wait" || verb == "recruit_here";
        }

        /// <summary>How far a point is from a holding (the nearer of its centre and its gate), a spot or a party as the realm knows it; NaN when it doesn't.</summary>
        private static double Gap(World w, float x, float y, string id)
        {
            if (!w.Where(id, out float ax, out float ay)) return double.NaN;
            double d = Math.Sqrt((ax - x) * (ax - x) + (ay - y) * (ay - y));
            SettlementRow h = w.Holding(id);
            return h == null || (h.Gx == 0 && h.Gy == 0) ? d : Math.Min(d, Math.Sqrt((h.Gx - x) * (h.Gx - x) + (h.Gy - y) * (h.Gy - y)));
        }

        /// <summary>Does he fight at the siege of this place now, in a storm, a sally or a battle outside the walls (which the game gives no place: World.AtSiegeOf)?</summary>
        private static bool FightsAt(PartyRow me, string place, World w) => me.InBattle && World.AtSiegeOf(w.S, w.BattleOf(me.Id), place);

        /// <summary>Is he at it: in it, besieging or raiding it, in a fight at its siege, within StallNear of it, on the ground his patrol keeps, or beside the party his order names (as near as a shadow or a reserve keeps)?</summary>
        private static bool IsAt(ToolInstance t, PartyRow me, World w, string x, double gap)
        {
            double Set(string name) => t.Settings.TryGetValue(name, out double v) ? v : 0;
            if (w.Holding(x) != null || Spots.Is(x))
            {
                if (me.InSettlement == x || me.Besieging == x || me.Raiding == x || FightsAt(me, x, w)) return true;
                // the ground he patrols or harasses counts as the place itself
                double ground = MoveNow(t, out Move m) && m.Verb == "patrol" && m.Place == x ? m.R : Ours(t, "patrol") || Ours(t, "harass") ? Set("radius") : 0;
                return gap <= Math.Max(ground, StallNear);
            }
            PartyRow p = w.Lead(w.Party(x));
            return (p != null && me.Attached && me.ArmyLeader == p.Id) || gap <= Math.Max(StallNear, Set("keep") + 3);
        }

        /// <summary>The name of a party or a holding for what the agent is told of now: an enemy only while somebody of the realm sees him (orders.sight); else null.</summary>
        private static string Named(World w, string id) => id != null && (w.Holding(id) != null || w.InView(id)) ? w.Name(id) : null;

        /// <summary>
        /// What holds a lord now, in words, the first that fits, with the word for it: a fight, a raid, a shelter, a siege around him, an army, a food trip, a ride to help; null when nothing does.
        /// told: the agent has heard of it already. t: his order (null: none of ours).
        /// </summary>
        private static string HeldBy(ToolInstance t, PartyRow me, World w, out string reason, out bool told)
        {
            told = t?.ReliefOf != null || t?.Sally != null;
            if (me.InBattle || t?.Sally != null)
            {
                reason = "fight";
                string foe = me.InBattle ? w.BattleFoeOf(me.Id) : w.Holding(t.Sally)?.Besieger;
                return "he is in a fight" + (Named(w, foe) is string enemy ? " with " + enemy : "");
            }
            if (me.Raiding != null && (t == null || !Named(t).Contains(me.Raiding)))
            {
                reason = "raid";
                told = t != null && t.RaidTold;
                return "he is held in a raid of " + w.Name(me.Raiding) + " that the game began, and can leave only once it is over";
            }
            // the rule for shelter tells when he goes; an order with rules of its own for it (a guard, a harasser) doesn't always
            string own = t != null && t.Shelter == null && t.Def.OwnShelter && MoveNow(t, out Move m) && m.Verb == "enter" && !Named(t).Contains(m.Place) ? m.Place : null;
            if (t?.Shelter != null || own != null)
            {
                reason = "shelter";
                told = own == null || t.HeldSaid;
                string from = own == null ? t.ShelterFrom : null;
                return (own ?? t.Shelter) == Away ? "he keeps out of reach of " + (Named(w, from) ?? "the enemy") + " in the open" : "he shelters in " + w.Name(own ?? t.Shelter) + " from " + (Named(w, from) ?? "enemies too strong for him");
            }
            if (Shut(me, w) is SettlementRow shut)
            {
                reason = "siege";
                return "he is shut in at " + w.Name(shut.Id) + " by a siege" + (Named(w, shut.Besieger) is string camp ? " (" + camp + "'s camp)" : "");
            }
            if (me.Attached || (me.ArmyLeader != null && me.ArmyLeader != me.Id))
            {
                reason = "army";
                return "he " + (me.Attached ? "marches in " : "is called to ") + w.Name(me.ArmyLeader) + "'s army";
            }
            if (t?.SupplyAt != null)
            {
                reason = "food";
                return "he is away to buy food at " + w.Name(t.SupplyAt) + (me.FoodDays >= 0 ? " (he has food for " + me.FoodDays + (me.FoodDays == 1 ? " day)" : " days)") : "");
            }
            if (t?.ReliefOf != null)
            {
                reason = "help";
                return "he rides to help in a fight" + (Named(w, t.ReliefTarget) is string at ? " against " + at : "");
            }
            if (t != null && RestsNow(t, w, out _))
            {
                reason = "rest";
                told = true;   // with the report of the battle (RetreatRest.Sentence)
                return "his army has retreated from " + (Named(w, w.S.PlayerParty) ?? "the enemy") + " and keeps away from him until " + Text.When(me.RestsTill);
            }
            if (t != null && MoveNow(t, out Move strike) && strike.Verb == "engage" && StormHolds(t, strike, w))
            {
                reason = "fight";
                told = true;   // StormJoinHeld says it once for the whole realm
                return "he holds back while " + (Named(w, strike.Party) ?? "the enemy") + " storms " + w.Name(w.Party(strike.Party)?.Besieging);
            }
            reason = null;
            return null;
        }

        /// <summary>Is there no way by land from him to what his order names, by the proven copy of the game's own way-finder? False while that isn't proven.</summary>
        private static bool HasNoWay(ToolInstance t, PartyRow me, World w)
        {
            string to = Named(t).FirstOrDefault();
            if (to == null || !w.Locate(to, out float x, out float y, out _, out _)) return false;
            return Ways.Between(me.X, me.Y, x, y, out bool real) == null && real;
        }

        // ---------- the lords an order names and waits for ----------

        // under names no rule can write, as an order's other memory of itself: party -> [name, how far he was from the meeting place], and party -> the hour the agent was told that he can't come
        private const string WaitedKey = "(lords waited for)", LostKey = "(lords lost)";

        /// <summary>Where the lords an order names meet: its place, else its first stop; null when it names neither (then beside its lord).</summary>
        private static string MeetsAt(ToolInstance t) => t.Order.At ?? t.Order.Places.FirstOrDefault();

        /// <summary>
        /// The lords an order waits for: all it names (a siege order given again may name others), but at our gathering not one whom the game couldn't call when it began (gather.left-out): the answer to
        /// the order named him, and nobody waits for him.
        /// </summary>
        private static void NoteWaited(ToolInstance t, PartyRow me, World w)
        {
            bool gathers = Ours(t, "gather");
            if (t.Order.Lords.Count == 0 || !(gathers || OurSiege(t) || t.Def.Own)) return;
            var table = t.Memory.TryGetValue(WaitedKey, out object v) ? v as Dictionary<string, object> : null;
            if (table != null && gathers) return;
            if (table != null) foreach (string gone in table.Keys.Where(x => !t.Order.Lords.Contains(x)).ToList()) table.Remove(gone);
            else table = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            string meets = MeetsAt(t);
            foreach (string id in t.Order.Lords)
            {
                PartyRow r = w.Party(id);
                if (id == me.Id || table.ContainsKey(id)) continue;
                if (gathers && (r == null || r.InBattle || r.Besieging != null || Shut(w.Lead(r) ?? r, w) != null || (r.ArmyLeader != null && r.ArmyLeader != me.Id))) continue;
                double far = r == null ? double.NaN : meets != null ? Gap(w, r.X, r.Y, meets) : w.Distance(id, me.Id);
                table[id] = new List<object> { NameOf(t, id, w), double.IsNaN(far) ? null : (object)far };
            }
            t.Memory[WaitedKey] = table;
        }

        /// <summary>A lord an order names, by his name, also once his party is gone and after a load.</summary>
        private static string NameOf(ToolInstance t, string id, World w)
        {
            string name = w.Name(id);
            if (name != id) return name;
            if (NamesSeen.TryGetValue(id, out string known)) return known;
            return t.Memory.TryGetValue(WaitedKey, out object v) && v is Dictionary<string, object> table && table.TryGetValue(id, out object kept) && (kept as List<object>)?.FirstOrDefault() is string his ? his : id;
        }

        /// <summary>
        /// The lords an order waits for now, those who are there already left out unless all are asked for: our gathering until it has formed, our siege until it besieges, and an order an agent wrote
        /// while its step doesn't send its lord at an enemy. None when it waits for nobody: the lords a guard or a harasser names ride with him.
        /// </summary>
        private static List<string> WaitedFor(ToolInstance t, World w, bool all = false)
        {
            var list = new List<string>();
            if (t.State == null || !t.Def.States.TryGetValue(t.State, out StateDef st) || st.End != null || !(t.Memory.TryGetValue(WaitedKey, out object v) && v is Dictionary<string, object> table)) return list;
            bool waits;
            if (Ours(t, "gather")) waits = string.Equals(st.Name, "wait", StringComparison.OrdinalIgnoreCase);
            else if (OurSiege(t))
                waits = (string.Equals(st.Name, "march", StringComparison.OrdinalIgnoreCase) || string.Equals(st.Name, "muster", StringComparison.OrdinalIgnoreCase))
                        && !(t.Memory.TryGetValue("mustered", out object m) && Expr.Number(m) > 0) && t.Settings.TryGetValue("wait_hours", out double hours) && hours > 0;
            else waits = t.Def.Own && !(st.Do?.Verb == "engage" || st.Do?.Verb == "besiege" || st.Do?.Verb == "raid");
            if (waits) list.AddRange(table.Keys.Where(id => !(table[id] is List<object> his && his.Count > 2) && (all || !IsThere(t, w.Party(id), w))));
            return list;
        }

        /// <summary>Is a lord whom an order waits for with its lord or at its place?</summary>
        private static bool IsThere(ToolInstance t, PartyRow r, World w)
        {
            if (r == null) return false;
            if (r.Attached && r.ArmyLeader == t.Order.Party) return true;
            // the lords of an order an agent wrote may gather anywhere it names, or beside its lord: a place under siege is often what it is about, not where they meet
            if (t.Def.Own && (w.Distance(r.Id, t.Order.Party) <= StallNear || Named(t).Any(x => r.InSettlement == x || w.Near(r.Id, x) <= StallNear))) return true;
            string meets = MeetsAt(t);
            return meets == null ? w.Distance(r.Id, t.Order.Party) <= StallNear : r.InSettlement == meets || r.Besieging == meets || FightsAt(r, meets, w) || w.Near(r.Id, meets) <= StallNear;
        }

        /// <summary>
        /// Why a lord can't come any more to where he is waited for (orders.cant-come), after his name; null when he still can: he is dead or taken, leads no party, is shut in by a siege somewhere
        /// else, or has an order (his own, or that of the army he is in) that takes him elsewhere. One told to stand, or led by the game, may still come. leader: the lord he would come to. called: his
        /// name as an order remembers it, for one whose party is gone since a load.
        /// </summary>
        private static string CantCome(World w, string party, string place, string leader, string called = null)
        {
            PartyRow r = w.Party(party);
            if (r == null)
            {
                string hero = LordsSeen.TryGetValue(party, out string l) ? l : null, name = NamesSeen.TryGetValue(party, out string n) ? n : called;
                if (w.S.Captives?.FirstOrDefault(c => hero != null ? c.Hero == hero : c.Name != null && c.Name == name) is CaptiveRow taken) return "was taken prisoner" + (taken.Holding != null ? " (held in " + w.Name(taken.Holding) + ")" : "");
                return w.S.Unled?.Any(u => u != null && (hero != null ? u.Hero == hero : u.Name != null && u.Name == name)) == true ? "leads no party now" : "is dead or taken, or leads no party any more";
            }
            if (r.Faction != w.Realm) return "is no longer a lord of your realm";
            PartyRow lead = w.Lead(r) ?? r;
            if (Shut(lead, w) is SettlementRow shut && shut.Id != place) return "is shut in at " + w.Name(shut.Id) + " by a siege";
            // called to the army he is waited for in: he comes, unless an order of his own since then takes him elsewhere
            if (r.ArmyLeader != null && r.ArmyLeader == leader) return r.Attached ? null : Elsewhere(ForParty(r.Id));
            if (r.ArmyLeader != null && r.ArmyLeader != r.Id)
            {
                ToolInstance army = ForParty(r.ArmyLeader);
                return army != null && LeadsTo(army, place, leader, w) ? null : (r.Attached ? "marches in " : "is called to ") + w.Name(r.ArmyLeader) + "'s army";
            }
            return Elsewhere(ForParty(r.Id));

            string Elsewhere(ToolInstance o)
            {
                if (o == null || o.Finished || o.Left || o.Def == null || Ours(o, "hold") || Ours(o, "leave") || LeadsTo(o, place, leader, w)) return null;
                string to = o.Order.At ?? o.Order.Target ?? o.Order.Places.FirstOrDefault();
                return "has another order now (" + o.Def.Name + (to != null ? " " + Show(to, w) : "") + ")";
            }
        }

        /// <summary>Does an order take its lord to this place, at the camp that besieges it, or to this lord, by itself, by the next one it carries, or by the order of the lord of ours it has him ride with?</summary>
        private static bool LeadsTo(ToolInstance o, string place, string leader, World w, int deep = 0)
        {
            bool To(string at, string target, IEnumerable<string> places)
            {
                if (place != null && (at == place || places.Contains(place))) return true;
                PartyRow p = target == null ? null : w.Lead(w.Party(target) ?? w.S.Parties.FirstOrDefault(r => r.Leader == target));
                if (p == null) return false;
                if (p.Id == leader || (place != null && p.Besieging == place)) return true;
                return deep < 3 && w.Own(p) && ForParty(p.Id) is ToolInstance his && his != o && !his.Finished && LeadsTo(his, place, leader, w, deep + 1);
            }
            string Id(JToken x) => AgentChannel.Str(x)?.Trim().Trim('[', ']');
            if (o.Order.Party == leader || To(o.Order.At, o.Order.Target, o.Order.Places)) return true;
            for (JObject n = o.Order.Then; n != null; n = n["then"] as JObject)
                if (To(Id(n["at"]), Id(n["target"]), (n["places"] as JArray)?.Select(Id) ?? Enumerable.Empty<string>())) return true;
            return false;
        }

        /// <summary>
        /// A lord an order still waits for can't come any more (orders.named-lost): the agent is told at once who, why and until when the others wait, once for all the orders that wait for him at one
        /// place. In Summer 1090 14 lords sat in Caras Laerolin until their 160 hours were over, because the fifteenth was shut in at Erebor.
        /// </summary>
        private static void LordsLost(ToolInstance t, World w)
        {
            if (Ours(t, "gather") && t.Memory.TryGetValue(WaitedKey, out object v) && v is Dictionary<string, object> table)
            {
                foreach (string id in table.Keys.ToList())
                    if (w.Party(id) is PartyRow r && r.Attached && r.ArmyLeader == t.Order.Party) { table.Remove(id); t.SomeoneCame = true; }   // he has joined: nobody waits for him any more
            }
            else if (t.Memory.TryGetValue(WaitedKey, out object named) && named is Dictionary<string, object> all)
                foreach (string lordId in all.Keys.ToList())   // one who has been there once isn't waited for any more, whatever becomes of him
                    if (all[lordId] is List<object> his && his.Count == 2 && IsThere(t, w.Party(lordId), w)) { his.Add(true); t.SomeoneCame = true; }
            List<string> waited = WaitedFor(t, w);
            if (waited.Count == 0) return;
            Dictionary<string, object> Lost(ToolInstance x) => x.Memory.TryGetValue(LostKey, out object l) ? l as Dictionary<string, object> : null;
            Dictionary<string, object> lost = Lost(t) ?? new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            string meets = MeetsAt(t);
            var said = new List<string>();
            foreach (string id in waited)
            {
                string why = CantCome(w, id, meets, t.Order.Party, NameOf(t, id, w));
                if (why == null) { lost.Remove(id); continue; }
                if (lost.ContainsKey(id)) continue;
                bool known = InForceOf(w).Any(o => o != t && !o.Finished && meets != null && MeetsAt(o) == meets && Lost(o)?.ContainsKey(id) == true);
                lost[id] = w.Hours;
                if (!known) said.Add(NameOf(t, id, w) + " " + why);
            }
            t.Memory[LostKey] = lost;
            if (said.Count == 0) return;
            string lord = t.Order.LordName ?? t.Order.Lord;
            int can = t.Order.Lords.Count(id => CantCome(w, id, meets, t.Order.Party) == null);
            Diag.Count("tool:lords lost", said.Count);
            Tell(t, (said.Count == 1 ? "One of the lords" : said.Count + " of the lords") + " whom " + lord + "'s " + t.Def.Name + " order waits for" + (meets != null ? " at " + w.Name(meets) : "") + " can't come any more: " + string.Join("; ", said)
                    + ". Of the " + t.Order.Lords.Count + " it names " + can + (can == 1 ? " is" : " are") + " there or can still come. " + WaitsUntil(t, w, "The others wait on"), w, "lord_lost");
        }

        /// <summary>
        /// Nobody an order waits for is there or on his way (gather.nobody-comes): each of them with what keeps him; null when somebody is, or it waits for nobody. known: the agent was told of every
        /// one of them that he can't come.
        /// </summary>
        private static string NobodyComes(ToolInstance t, World w, out bool known)
        {
            known = false;
            if (t.SomeoneCame) return null;
            // lords who hold the same order of an agent's own making name one another: one of them speaks
            if (t.Def.Own && InForceOf(w).Any(o => o.Id < t.Id && !o.Finished && o.Def.Name == t.Def.Name && MeetsAt(o) == MeetsAt(t) && o.Order.Lords.Contains(t.Order.Party))) return null;
            List<string> named = WaitedFor(t, w, true);
            if (named.Count == 0) return null;
            var each = new List<string>();
            foreach (string id in named)
            {
                if (KeptFrom(t, id, w) is string why) each.Add(NameOf(t, id, w) + " " + why);
                else return null;
            }
            known = t.Memory.TryGetValue(LostKey, out object v) && v is Dictionary<string, object> lost && named.All(lost.ContainsKey);
            return string.Join("; ", each);
        }

        /// <summary>What keeps a lord from where an order waits for him, after his name; null when he is there or on his way: he has come nearer since the order, the game marches him there, or his own order there is young.</summary>
        private static string KeptFrom(ToolInstance t, string id, World w)
        {
            PartyRow r = w.Party(id);
            if (IsThere(t, r, w)) return null;
            string meets = MeetsAt(t), leader = t.Order.Party;
            if (CantCome(w, id, meets, leader, NameOf(t, id, w)) is string cant) return cant;
            PartyRow lead = w.Lead(r) ?? r;
            ToolInstance o = ForParty(lead.Id);
            bool called = r.ArmyLeader == leader, bound = called || (o != null && !o.Finished && LeadsTo(o, meets, leader, w));
            string holds = HeldBy(o, lead, w, out string reason, out _);
            if (holds != null && !(called && reason == "army")) return holds.Substring(3);   // "he is in a fight": his name stands before it
            if (t.Def.Own && bound) return null;   // where he goes meanwhile is for that order's own steps
            double was = t.Memory.TryGetValue(WaitedKey, out object v) && v is Dictionary<string, object> table && table.TryGetValue(id, out object kept) && kept is List<object> his && his.Count > 1 ? Expr.Number(his[1]) : double.NaN;
            double now = meets != null ? Gap(w, lead.X, lead.Y, meets) : w.Distance(lead.Id, leader);
            if (was - now >= Safer.BeginNearer - 1e-6) return null;
            if (Forecast.Marching(lead) && ((meets != null && Views.Toward(lead) == meets) || lead.TargetParty == leader)) return null;
            if (bound && o != null && w.Hours - o.Started < Safer.BeginHours - 1e-6) return null;
            string far = double.IsNaN(now) ? "" : ", " + Text.D((float)now) + " away";
            return bound ? "has come no nearer, and nothing is known that holds him" + far : lead.Besieging != null ? "besieges " + w.Name(lead.Besieging) : "has no order that takes him there" + (Ours(o, "hold") ? " (his order is to hold where he is)" : "") + far;
        }

        /// <summary>
        /// Until when those who are there wait, as a sentence that begins with who: by our own orders' wait_hours, or by the hours an order an agent wrote asks about in the step it is in, the last of
        /// them; when it asks about none, that its rules say.
        /// </summary>
        private static string WaitsUntil(ToolInstance t, World w, string who)
        {
            StateDef st = t.Def.States[t.State];
            double until = double.NaN;
            if (Ours(t, "gather") || OurSiege(t))
            {
                double hours = t.Settings.TryGetValue("wait_hours", out double h) ? h : 0;
                if (OurSiege(t) && string.Equals(st.Name, "march", StringComparison.OrdinalIgnoreCase)) return who + " for " + ToolDef.Num(hours) + " hours at most once " + (t.Order.LordName ?? t.Order.Lord) + " is near it.";
                until = t.StateSince + hours;
            }
            else
            {
                var scope = new Scope(t, w);
                foreach (TransitionDef tr in st.When.Where(x => x.If != null && !string.Equals(x.Go, st.Name, StringComparison.OrdinalIgnoreCase)))
                    foreach (KeyValuePair<string, Expr> x in tr.If.Reached(Clocks))
                    {
                        double at = CountsFrom(t, string.Equals(x.Key, "hours_running", StringComparison.OrdinalIgnoreCase) ? t.Started : t.StateSince) + Expr.Number(x.Value.Eval(scope));
                        if (at > w.Hours && !(until > at)) until = at;
                    }
            }
            return who + (double.IsNaN(until) ? " as long as the order's own rules say." : " until " + Text.When(until) + " at the latest.");
        }

        private static readonly HashSet<string> Clocks = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "hours_in_state", "hours_running" };

        // ---------- the limit for pulling back of a relief and of a gathering (relieve.pull-back, gather.pull-back) ----------

        private const string LimitRunKey = "(limit, looks running)", LimitWasKey = "(limit, as looked at)", LimitAtKey = "(limit, hour)", LimitHoursKey = "(limit, within hours)", LimitMineKey = "(limit, in my camp)";

        private static double Kept(ToolInstance t, string key) => t.Memory.TryGetValue(key, out object v) && v is double d ? d : 0;

        private static bool HasLimit(ToolInstance t, out double limit)
        {
            limit = 0;
            return (Ours(t, "relieve") || Ours(t, "gather")) && t.Settings.TryGetValue("pull_back", out limit);
        }

        /// <summary>
        /// Before an order's rules are asked: whether the looks before this one were enough for its limit to be met with this one (limit_due), which the rules look at themselves. So a relief that is
        /// weighed with the others who would go (WouldGo) goes by the side it would have with them, and lords whom only the limit held one by one still set out together. A limit raised since counts anew.
        /// </summary>
        private static void LimitReady(ToolInstance t)
        {
            if (!HasLimit(t, out double limit) || (!(limit > 0) && Kept(t, LimitRunKey) == 0 && Kept(t, "limit_due") == 0)) return;
            if (!(limit > 0) || limit > Kept(t, LimitWasKey) + 1e-9) t.Memory[LimitRunKey] = 0.0;
            t.Memory["limit_due"] = limit > 0 && Kept(t, LimitRunKey) + 1 >= Safer.LimitHours - 1e-9 ? 1.0 : 0.0;
        }

        /// <summary>
        /// After them: this hour's look (orders.limit-met). The enemies within reach against our side as the order counts it: a relief as for its strike, a gathering those who are at the meeting place or
        /// could be there as soon. It counts only in a step whose rules go by it, a relief's only while there is a siege, and never while nobody of ours could be there to hold it against.
        /// </summary>
        private static void LimitLook(ToolInstance t, World w, Scope scope)
        {
            if (t.Tried || !HasLimit(t, out double limit)) return;
            if (!(limit > 0)) { t.Limit = null; return; }
            int look = Math.Abs(Kept(t, LimitAtKey) - w.Hours) < 1e-6 ? 0 : 1;   // a second look at the same hour is none of its own
            double hours = t.Settings.TryGetValue("near_hours", out double named) ? named : Safer.ReachHours;
            if (t.Memory.ContainsKey(LimitHoursKey) && Math.Abs(Kept(t, LimitHoursKey) - hours) > 1e-9) t.Memory[LimitRunKey] = 0.0;   // another reach counts anew
            t.Memory[LimitHoursKey] = hours;
            if (w.Party(t.Order.Party)?.InBattle == true) { t.Memory[LimitRunKey] = 0.0; return; }   // the hours before a battle and in it don't count
            string at = t.Order.At;
            t.Limit = null;
            double run = 0;
            if (at != null && !t.Finished && !t.Left && t.State != null && t.Def.States.TryGetValue(t.State, out StateDef st) && st.When.Exists(r => r.IfText != null && r.IfText.Contains("pull_back")))
            {
                World.Reach reach = w.WithinADay(at, hours);
                double ours = !Ours(t, "relieve") ? reach.Ours : w.Holding(at) is SettlementRow h && w.Besieged(h) && h.Besieger != null ? scope.SideAt(h.Besieger) : 0;
                if (ours > 0)
                {
                    if (reach.Strength / ours >= limit - 1e-9) run = Math.Max(1, Kept(t, LimitRunKey) + look);
                    t.Limit = new PullBack { Limit = limit, Share = reach.Strength / ours, Hours = (int)run, Reach = reach, Place = at };
                }
            }
            t.Memory[LimitRunKey] = run;
            t.Memory[LimitWasKey] = limit;
            t.Memory[LimitAtKey] = w.Hours;
            LimitReady(t);
        }

        /// <summary>
        /// An army whose order is given up or over breaks up, and each of its lords goes home (orders.goes-home): those who march in it once the game has let them out (Orders.OutOfArmies, which tells
        /// where), those still on their way to it now. What the message says of them.
        /// </summary>
        private static string BreaksUp(ToolInstance t, World w)
        {
            if (t.Tried) return "";
            // nobody takes an army from under the human player who marches in it: the order is over, the army stays with its leader (Orders.BreakArmy sees to the same)
            if (w.S.PlayerParty != null && w.Party(w.S.PlayerParty) is PartyRow human && human.ArmyLeader == t.Order.Party) return " The human player marches in this army, so it stays together under him.";
            List<string> with = w.S.Parties.Where(r => r.ArmyLeader == t.Order.Party && r.Id != t.Order.Party && r.Faction == w.Realm).Select(r => w.Name(r.Id)).ToList();
            List<string> where = new List<string>(), skipped = new List<string>();
            foreach (ToolInstance x in InForceOf(w).Where(x => x != t && !x.Finished && !x.Left && Ours(x, "join") && x.Order.Target == t.Order.Party).ToList())
            {
                string next = SkippedNext(x, true);
                GoOnGuard(x, w, null, where: where);
                if (!string.IsNullOrWhiteSpace(next)) skipped.Add((x.Order.LordName ?? x.Order.Lord) + "'s next order does not start");
            }
            t.Broke = true;
            BreakSink(t.Id);
            Diag.Event("tool", "army goes home", new { id = t.Id, lord = t.Order.Lord, with, coming = where });
            return (with.Count == 0 ? "" : " The army breaks up: " + Text.List(with) + (with.Count == 1 ? " goes" : " go") + " on guard too, each at the nearest holding of yours that will do (you are told where).") + (where.Count == 0 ? "" : " " + string.Join(", ", where) + ".")
                   + (skipped.Count == 0 ? "" : " " + string.Join("; ", skipped) + ".");
        }

        // ---------- a relief that asks (relieve.asks, relieve.out-of-reach) ----------

        /// <summary>Is this one of our relief orders that waits for the strength to break the siege of this place?</summary>
        private static bool AsksFor(ToolInstance o, string place) => Ours(o, "relieve") && !o.Finished && !o.Left && o.Order.At == place && string.Equals(o.State, "wait", StringComparison.OrdinalIgnoreCase) && o.Memory.ContainsKey("asked_at");

        /// <summary>
        /// One lord asks for all whose orders wait to break the same siege: each knows what another has asked, so that nothing is asked twice when that one is gone or another speaks. short_at is the
        /// hour in which the agent was told that all together fall short, or, below 0, in which they no longer did.
        /// </summary>
        private static void KnowsAsked(ToolInstance t, World w)
        {
            if (!AsksFor(t, t.Order.At)) return;
            foreach (ToolInstance o in InForceOf(w))
            {
                if (o == t || !AsksFor(o, t.Order.At)) continue;
                if (Kept(o, "asked_at") > Kept(t, "asked_at")) t.Memory["asked_at"] = Kept(o, "asked_at");
                if (Math.Abs(Kept(o, "short_at")) > Math.Abs(Kept(t, "short_at"))) t.Memory["short_at"] = Kept(o, "short_at");
            }
        }

        // ---------- a storm that doesn't begin (besiege.storm-allowed, besiege.storm-not-begun) ----------

        // since when the storm is allowed by the order's own rule (-1: that it hasn't begun was told), whether the agent was told so since the last storm, and the last change of its numbers dealt with
        private const string StormSinceKey = "(storm allowed)", StormToldKey = "(storm told)", StormSeenKey = "(storm change seen)";
        // until when the storm waited for the rest after a retreat (Dec 30, battle-retreat.rest-no-storm): the hours of a storm that doesn't begin count from there
        private const string StormRestedKey = "(storm rested until)";

        /// <summary>
        /// A storm that was allowed and isn't being fought Safer.BeginHours later is told of, with what holds it or what the order still waits for. Allowed: the rule of the order that decides is met and
        /// nothing holds the storm, or the agent has changed one of the order's numbers about it and leaves the camp free to storm. In my own game I let the camp at Nanduhirion storm; the guard held
        /// it for days, and I was told that it stormed. Once for each change, and once for each time the rule is met. What the order's own rules have told of a hold isn't repeated, but after a change it is.
        /// </summary>
        private static void StormBegins(ToolInstance t, World w)
        {
            string at = t.Order.At;
            if (t.Tried || t.BeginOld || at == null || !t.Settings.ContainsKey("storm")) return;
            SiegeRow g = Besieges(t) ? w.Siege(at) : null;
            if (g == null || t.Storm == null || w.Party(t.Order.Party)?.Besieging != at) { t.Memory.Remove(StormSinceKey); return; }
            double changed = Kept(t, ChangedKey);
            bool free = t.Storm.Mode != 2 || t.Storm.Now, change = free && changed > Kept(t, StormSeenKey);
            if (w.CampBattle(at) || w.Storming(at) || w.S.Battles.Any(b => World.AtSiegeOf(w.S, b, at)))
            {
                // the storm begins: said when the agent has let it, or was told that it hadn't
                if (w.Storming(at) && (change || Kept(t, StormToldKey) > 0) && Decider(w.S, w.Realm, at) == t.Order.Party)
                    Tell(t, "The storm of " + w.Name(at) + " has begun: it is being fought now.", w, "storm_begun");
                if (w.Storming(at)) { t.Memory[StormSeenKey] = changed; t.Memory[StormToldKey] = 0.0; t.Memory.Remove(StormSinceKey); }
                return;
            }
            // what keeps it from beginning is the rest, of which the agent was told with the report of the battle
            if (t.Storm.Hold && t.Storm.HoldBy?.Contains(AfterRetreat) == true) { t.Memory[StormRestedKey] = w.Hours; t.Memory.Remove(StormSinceKey); return; }
            string decides = Decider(w.S, w.Realm, at);
            bool mine = decides == t.Order.Party;
            string waits = null;
            // allowed by the rule from the hour it is met with nothing in its way; of what holds it the order's own rules have told, and once that is gone the hours count anew. Left to the game's
            // commander it has no rule of its own that could be met
            bool game = t.Storm.Mode == 0 && !t.Storm.Now, met = mine && RuleMet(t.Storm, DrillRuleOf(t), g, w, out waits);
            if (!met || game || t.Storm.Hold) t.Memory.Remove(StormSinceKey);
            else if (!t.Memory.ContainsKey(StormSinceKey)) t.Memory[StormSinceKey] = w.Hours;
            double since = change ? changed : Kept(t, StormSinceKey);
            if (!(since > 0) || w.Hours - Math.Max(since, Kept(t, StormRestedKey)) < Safer.BeginHours - 1e-6) return;
            string reason, why;
            if (!mine)
            {
                // only a change of numbers that decide nothing comes here; one of those lords says it for all, unless the leader's own order was changed with theirs and tells
                List<ToolInstance> all = SiegesAt(w.Realm, at).Where(o => o.Order.Party != decides && Kept(o, ChangedKey) > Kept(o, StormSeenKey)).ToList();
                ToolInstance leads = decides == null ? null : ForParty(decides);
                foreach (ToolInstance o in all) o.Memory[StormSeenKey] = Kept(o, ChangedKey);
                t.Memory[StormSeenKey] = changed;
                if (leads != null && Kept(leads, ChangedKey) >= changed - 1) return;
                string head = w.Holding(at)?.Besieger;
                reason = "leader";
                why = w.Name(head) + " leads the camp, and only the order of its leader decides on the storm; " + (head != null && head == w.S.PlayerParty ? "there it is his own word" : leads != null ? "his says: " + leads.Storm?.Words() : "he has no siege order, so the game's own commander does");
            }
            else if (t.Storm.Hold)
            {
                string by = t.Storm.HoldBy ?? "the storm guard";
                if (by.Contains("the load of the save")) return;
                reason = by.Contains("storm guard") ? "guard" : "realms";
                why = Forecast.HoldText(t.Storm);
            }
            else
            {
                reason = waits != null || game ? "rule" : null;   // null: nothing is known that holds it
                double fall = !met && t.Storm.Mode == 3 && !t.Storm.Now && w.PrepHours(at) <= 0.05 && w.WallsLeft(at) > 0 ? w.WallsDownIn(at) : 0;
                why = waits != null ? "the order still waits: " + waits + (double.IsNaN(fall) ? " (they won't be down within 10 days at this pace)" : fall > 0 ? " (both stretches down in about " + Forecast.HoursText(fall) + ")" : "")
                    : game ? "the order leaves it to the game's own commander (storm 0), and he hasn't begun it" : "its rule for the storm is met, and nothing is known that holds it";
            }
            t.Memory[StormSeenKey] = changed;
            t.Memory[StormToldKey] = 1.0;
            if (t.Memory.ContainsKey(StormSinceKey)) t.Memory[StormSinceKey] = -1.0;
            Diag.Count("tool:storm not begun, " + (reason ?? "nothing known"));
            Tell(t, "The storm of " + w.Name(at) + " has not begun, " + Math.Round(w.Hours - since) + " hours after " + (change ? "you changed the numbers for it in " + (t.Order.LordName ?? t.Order.Lord) + "'s order" : "his order's own rule for it was met") + ": " + why + ".", w, "storm_not_begun", reason);
        }

        // ontology:end orders-begun

        /// <summary>The move a state makes, worked out now: a holding, a party, or the point a party was last seen at. problems: a try's (it says, instead of counting).</summary>
        private static Move Resolve(ToolInstance t, ActionDef a, Scope scope, World w, List<string> problems = null)
        {
            if (a == null) return new Move { Verb = "hold" };
            ToolDef.Verbs.TryGetValue(a.Verb, out string kind);
            if (a.Verb == "recruit_here")
            {
                // where he stands (0.13): the holding he is in, or the village he stands at
                PartyRow me = w.Party(t.Order.Party);
                string here = me?.InSettlement ?? w.S.Settlements.Where(h => me != null && w.Near(me.Id, h.Id) <= 2).OrderBy(h => w.Near(me.Id, h.Id)).FirstOrDefault()?.Id;
                if (here == null) problems?.Add("recruit_here: he stands in no holding and at no village now, so he would hold where he is");
                return here != null ? new Move { Verb = "recruit", Place = here } : new Move { Verb = "hold" };
            }
            if (kind == "none") return new Move { Verb = a.Verb };
            object v = a.Arg?.Eval(scope);
            string id = v as string;
            if (kind == "number")
            {
                // wait N (0.13): he stays where he is for N hours (kept to 0 to 240)
                double n = Expr.Number(v);
                return new Move { Verb = "wait", R = double.IsNaN(n) ? 0f : (float)Math.Max(0, Math.Min(240, n)) };
            }
            if (kind == "holding")
            {
                if (w.Holding(id) != null)
                {
                    // a patrol keeps within the tool's own radius (defend's watch area, screen's), when it has one; else the game ranges it.
                    // Since 0.16 a tool's reach may be in hours of the lord's own march (reach_hours): that many hours at his pace
                    float r = 0f, r0 = 0f;
                    if (a.Verb == "patrol" && t.Settings.TryGetValue("radius", out double rr)) r = (float)rr;
                    else if (a.Verb == "patrol" && t.Settings.TryGetValue("reach_hours", out double rh) && w.Party(t.Order.Party) is PartyRow pr) r = (float)Math.Round(rh * w.PerHour(pr), 1);
                    // 0.19: and no nearer its gate than the tool's standoff, when it has one (harass keeps off the walls)
                    if (a.Verb == "patrol" && r > 0 && t.Settings.TryGetValue("standoff", out double so)) r0 = (float)Math.Min(so, r * 0.9);
                    return new Move { Verb = a.Verb, Place = id, R = r, R0 = r0 };
                }
            }
            else if (kind == "spot")
            {
                // a post: a spot on the map, or a holding's gate (standing outside, not going in)
                SettlementRow h = w.Holding(id);
                if (h != null) return new Move { Verb = "post", X = h.Gx != 0 || h.Gy != 0 ? h.Gx : h.X, Y = h.Gx != 0 || h.Gy != 0 ? h.Gy : h.Y };
                if (Spots.TryParse(id, out float sx, out float sy)) return new Move { Verb = "post", X = sx, Y = sy };
            }
            else if (a.Verb == "toward")
            {
                if (SeenLater(t, w, id) is Dictionary<string, object> seen) return new Move { Verb = "toward", Party = id, X = (float)Expr.Number(seen["x"]), Y = (float)Expr.Number(seen["y"]) };
                if (id != null && w.Where(id, out float x, out float y)) return new Move { Verb = "toward", Party = id, X = x, Y = y };
            }
            else if (a.Verb == "shadow")
            {
                if (id != null && (w.Party(id) != null || w.Where(id, out _, out _))) return Shadow(t, w, id);
            }
            else if (id != null && w.Party(id) != null) return new Move { Verb = a.Verb, Party = w.Lead(w.Party(id)).Id, Aim = a.Verb == "engage" || a.Verb == "follow" ? id : null };
            if (problems != null)
            {
                problems.Add(a + ": " + a.ArgText + " is " + (v == null ? "none" : "'" + Expr.Show(v) + "', which is no " + (kind == "holding" || kind == "spot" ? "holding" : "party") + " your realm knows") + " now, so he would hold where he is");
                return new Move { Verb = "hold" };
            }
            Diag.Count("tool:no target");
            Diag.Event("tool", "no target", new { id = t.Id, tool = t.Def.Name, state = t.State, @do = a.ToString(), value = Expr.Show(v) });
            return new Move { Verb = "hold" };
        }

        /// <summary>
        /// The shadow's move this hour (0.7.1): a point keep map units from its target, on its own side; nearer than that by two,
        /// it steps back to keep + 3; within two of keep, it stays where it is. The target out of sight: where it was last seen.
        /// Worked out again every hour, as the target moves.
        /// </summary>
        private static Move Shadow(ToolInstance t, World w, string id, double keepAt = double.NaN)
        {
            PartyRow me = w.Party(t.Order.Party);
            PartyRow target = w.Lead(w.Party(id));
            string tid = target?.Id ?? id;
            if (me == null || !w.Where(tid, out float tx, out float ty)) return new Move { Verb = "hold" };
            if (!w.InView(tid)) return new Move { Verb = "toward", Party = tid, X = tx, Y = ty };
            double keep = !double.IsNaN(keepAt) ? keepAt : t.Settings.TryGetValue("keep", out double k) ? k : 8;
            double dx = me.X - tx, dy = me.Y - ty, d = Math.Sqrt(dx * dx + dy * dy);
            if (d < 0.01) { dx = 1; dy = 0; d = 1; }
            // 0.19 (the reserve order): with the tool's away setting on, the station is on the side of the party away from the nearest enemy lord or army in view
            // near it (behind it), not on the shadower's own side; within 2 of that spot he stays where he is
            bool ours = w.Own(target);   // Dec 24 (reserve.station): beside a lord of ours, the nearest enemy however far, and no step back beyond keep
            if (double.IsNaN(keepAt) && t.Settings.TryGetValue("away", out double aw) && aw > 0)
            {
                PartyRow foe = w.EnemiesNear(tid, ours ? double.MaxValue : 3 * keep + 15).FirstOrDefault(e => e.Id != tid && w.Lead(e)?.Id != tid);
                if (foe != null)
                {
                    double ux = tx - foe.X, uy = ty - foe.Y, ul = Math.Sqrt(ux * ux + uy * uy);
                    if (ul < 0.01) { ux = dx; uy = dy; ul = d; }
                    double sx = tx + ux / ul * keep, sy = ty + uy / ul * keep;
                    if (Math.Sqrt((me.X - sx) * (me.X - sx) + (me.Y - sy) * (me.Y - sy)) <= 2) return new Move { Verb = "shadow", Party = tid, X = me.X, Y = me.Y, R = (float)keep };
                    return new Move { Verb = "shadow", Party = tid, X = (float)sx, Y = (float)sy, R = (float)keep };
                }
            }
            double at;
            if (d > keep + 2) at = keep;
            else if (d < keep - 2) at = ours ? keep : keep + 3;
            else return new Move { Verb = "shadow", Party = tid, X = me.X, Y = me.Y, R = (float)keep };
            return new Move { Verb = "shadow", Party = tid, X = (float)(tx + dx / d * at), Y = (float)(ty + dy / d * at), R = (float)keep };
        }

        // ontology:begin any-order
        // ---------- how an order ends (orders.over, orders.next-order, orders.goes-on-guard) ----------

        /// <summary>
        /// A state that ends the order. Carried out (free), its next order (then) starts, and without one its lord goes on guard. Failed or broken off (fail, stop), he goes on guard and the next
        /// order, which assumed it had worked, does not start. hold leaves him standing where he is, unless a next order starts. He is never handed back to the game. says: what the order itself
        /// tells the agent as it ends.
        /// </summary>
        private static void Finish(ToolInstance t, StateDef last, Scope scope, World w, string says)
        {
            string end = last.End;
            t.Finished = true;
            if (t.Settings.ContainsKey("storm")) HandStorm(t, null);
            if (t.Settings.ContainsKey("engines")) DrillSink(t.Order.Party, null);
            // the tool run's outcome is taken here, where the tool itself ends, not later when the lord's hold ends (0.13)
            Outcomes.End(t.Id, end == "fail" ? "failed" : end == "stop" ? "stopped" : t.Order.Then != null && end != "stop" ? "done, next order" : end == "hold" ? "done, holds" : "done",
                         "the tool reached its end (" + end + ")", w.Party(t.Order.Party), w.Hours);
            bool failed = end == "fail" || end == "stop";
            if (!failed && t.Order.Then != null)
            {
                if (says != null) Poke(t, says, w, t.EndNews, t.EndReason);
                Diag.Event("tool", "then", new { id = t.Id, tool = t.Def.Name, lord = t.Order.Lord, next = t.Order.Then.ToString(Newtonsoft.Json.Formatting.None) });
                HandOn(t, t.Order.Then, guard: false);
                return;
            }
            if (end == "hold")
            {
                if (says != null) Poke(t, says, w, t.EndNews, t.EndReason);
                t.Pending = new Move { Verb = "hold" };
                t.HasPending = true;
                return;
            }
            string what = says ?? t.Order.LordName + "'s " + t.Def.Name + " order " + (end == "free" ? "is over." : end == "stop" ? "was broken off." : "could not be carried out.");
            // a guard's or garrison lord's own holding, given up or lost, isn't the one he goes on guard at, whatever reach his order looks for an enemy marching on it with
            bool gaveUp = failed && t.Def.Author == "ours" && (string.Equals(t.Def.Name, "defend", StringComparison.OrdinalIgnoreCase) || string.Equals(t.Def.Name, "garrison", StringComparison.OrdinalIgnoreCase));
            if (last.BreaksUp) what += BreaksUp(t, w);
            GoOnGuard(t, w, what + SkippedNext(t, failed), given: gaveUp ? t.Order.At : null, at: last.GuardAt?.Eval(scope) as string);
        }

        /// <summary>" Its next order does not start.", noted in the log, when a failed or broken off order carries one; else nothing.</summary>
        private static string SkippedNext(ToolInstance t, bool failed)
        {
            if (!failed || t.Order.Then == null) return "";
            Diag.Event("tool", "then skipped", new { id = t.Id, tool = t.Def.Name, lord = t.Order.Lord, next = t.Order.Then.ToString(Newtonsoft.Json.Formatting.None) });
            return " Its next order does not start.";
        }

        /// <summary>
        /// He goes on guard (orders.goes-on-guard): a guard order at the holding the order names for it (at), if that will do, else at the nearest holding of ours that will (GuardPlace), started as
        /// a next order is. When none will, he holds where he is. The agent is told once, why his order ended (says) and where he goes. given: the holding he has just given up.
        /// </summary>
        /// <param name="where">When given, where he goes is added to it for a message about several lords, and nothing is told here.</param>
        private static void GoOnGuard(ToolInstance t, World w, string says, string given = null, string at = null, List<string> where = null)
        {
            t.Finished = true;
            if (t.Tried || t.Left) return;   // only asked what his hour would bring (Scope.Hour): he would leave his order; or handed on already this hour
            bool told = says != null && says.Length == 0;   // a guard put off, of which the agent knows
            t.GuardDue = null;
            t.GuardFrom = double.NaN;
            t.Sally = null;
            t.SiegeLeft = false;
            if (t.Settings.ContainsKey("storm")) HandStorm(t, null);
            if (t.Settings.ContainsKey("engines")) DrillSink(t.Order.Party, null);
            t.HasStand = t.GoingBack = false;
            t.Shelter = t.ShelterFrom = t.SupplyAt = t.ReliefOf = t.ReliefTarget = null;
            t.Running = false;
            string lord = t.Order.LordName ?? t.Order.Lord;
            PartyRow who = w.Party(t.Order.Party);
            if (Shut(who, w) is SettlementRow shut)
            {
                // out of a besieged place he would ride into the camp, and the defenders would lose him (orders.over-in-siege)
                string stays = lord + " stays inside " + w.Name(shut.Id) + " while it is besieged, and goes on guard once the siege is over";
                if (where != null) where.Add(stays);
                else if (!told) Tell(t, says + " " + stays + ".", w, t.EndNews, t.EndReason);
                t.GuardDue = "";
                t.Pending = new Move { Verb = "hold" };
                t.HasPending = true;
                return;
            }
            SettlementRow h = GuardPlace(who, w, given, at);
            Diag.Event("tool", "on guard", new { id = t.Id, tool = t.Def.Name, lord = t.Order.Lord, at = h?.Id, given });
            if (h == null)
            {
                t.Nowhere = true;
                t.GuardRefused = false;
                t.Pending = new Move { Verb = "hold" };
                t.HasPending = true;
                if (where != null) where.Add(lord + " holds where he is (no holding of yours is fit for him to guard now)");
                else if (told) Tell(t, lord + " cannot go on guard and holds where he is: no holding of yours is fit for him to guard now.", w);
                else Tell(t, says + " " + lord + " holds where he is: no holding of yours is fit for him to guard now (each is under siege, just given up by him, out of his reach, or would not hold against an enemy marching on it).", w, t.EndNews, t.EndReason);
                return;
            }
            if (where != null) where.Add(lord + " goes on guard at " + w.Name(h.Id) + " [" + h.Id + "]");
            else if (!told) Tell(t, says + " " + lord + " goes on guard at " + w.Name(h.Id) + " [" + h.Id + "] (a defend order with its usual numbers) until you give him another order.", w, t.EndNews, t.EndReason);
            HandOn(t, GuardOrder(h), guard: true);
        }

        /// <summary>
        /// The fight a siege was given up for is over for this lord, or he turns back from it (turns): he and every other lord of that camp for whom it is over in this hour go on guard, each where he will
        /// do, with one message for the siege, not one for each (orders.help-from-camp).
        /// </summary>
        private static void AfterSiege(ToolInstance t, World w, List<ReliefPlan> plans, string battle, string turns)
        {
            string place = t.Order.At;
            bool Fights(ToolInstance x) => w.Party(x.Order.Party)?.InBattle == true;   // his turn comes when his battle is over
            var all = new List<ToolInstance> { t };
            if (!t.Tried)
                all.AddRange(InForceOf(w).Where(x => x != t && !x.Tried && !x.Finished && x.SiegeLeft && x.ReliefOf == battle && x.Order.At == place && !Fights(x) && !plans.Any(p => p.Riders.ContainsKey(x.Id))));
            string over = "The siege of " + w.Name(place) + " was given up for ";
            if (all.Count == 1)
            {
                GoOnGuard(t, w, (turns != null ? turns + " " + over + "it." : "The fight for which the siege of " + w.Name(place) + " was given up is over for " + t.Order.LordName + ".") + SkippedNext(t, true));
                return;
            }
            var where = new List<string>();
            var skipped = new List<string>();
            foreach (ToolInstance x in all)
            {
                if (SkippedNext(x, true).Length > 0) skipped.Add(x.Order.LordName ?? x.Order.Lord);
                if (x != t) Log(x, "relieving", x.State, "the fight is over for him, with the others of his camp");
                GoOnGuard(x, w, null, where: where);
            }
            string names = string.Join(", ", all.Take(all.Count - 1).Select(x => x.Order.LordName ?? x.Order.Lord)) + " and " + (all[all.Count - 1].Order.LordName ?? all[all.Count - 1].Order.Lord);
            Tell(t, (turns != null ? turns + " " + over + "it, and the fight is over for " + names + "." : "The fight for which the siege of " + w.Name(place) + " was given up is over for " + names + ".")
                    + (skipped.Count > 0 ? " Of " + string.Join(", ", skipped) + " the next order does not start." : "") + " " + string.Join(", ", where) + ", until you give them other orders.", w);
        }

        /// <summary>The castle or town he is shut in by a siege; null when he is in none.</summary>
        private static SettlementRow Shut(PartyRow me, World w) => me?.InSettlement != null && w.Holding(me.InSettlement) is SettlementRow h && World.IsFort(h) && w.Besieged(h) ? h : null;

        /// <summary>Lords who gave way to an order of their ruler's own (Orders.GivesWay), which is over now (Orders.OutOfArmies): they go on guard.</summary>
        public static void RulersOver(List<ToolOrder> lords)
            => GuardAfter(lords, (lords.Count == 1 ? lords[0].LordName + " has" : string.Join(", ", lords.Select(l => l.LordName)) + " have") + " no order of the ruler's own left in Party AI Controls.", "when the ruler's own order to him was over");

        /// <summary>
        /// The next order was carried out and holds nobody (disband, Orders.ToolThen): the hold he is still under is that of the order before it, which is over, so he goes on guard.
        /// </summary>
        public static void NothingFollowed(int id, string did)
        {
            if (!ById.TryGetValue(id, out ToolInstance t) || !t.Left) return;
            t.Left = t.OnGuard = false;
            t.Next = null;
            OnGuardNow(t, (t.Order.LordName ?? t.Order.Lord) + "'s next order, " + did + ", is carried out.");
        }

        /// <summary>His order is over and another takes its place: the game's side starts it.</summary>
        private static void HandOn(ToolInstance t, JObject next, bool guard)
        {
            t.Left = true;
            t.OnGuard = guard;
            t.Next = next;
            if (guard) Guards[t.Id] = "when his " + t.Def.Name + " order ended";
            Handed[t.Id] = next;
            ThenSink(t.Id, next);
        }

        // the order each ended one was handed on to, until the game's side starts it or an order of the agent's to the same lord comes first (any thread)
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, JObject> Handed = new System.Collections.Concurrent.ConcurrentDictionary<int, JObject>();

        /// <summary>Is this still what the lord of that run goes on to, asked once by the game's side as it starts it? Not when the agent gave the ended order again in the meantime (GivenAgain).</summary>
        internal static bool TakeHanded(int id, JObject next) => Handed.TryRemove(id, out JObject kept) && ReferenceEquals(kept, next);

        private static JObject GuardOrder(SettlementRow h) => new JObject { ["do"] = "defend", ["at"] = h.Id };

        // the orders whose lords have just gone on guard, with what the agent is shown of it, until the game's side has started the guard order (any thread)
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, string> Guards = new System.Collections.Concurrent.ConcurrentDictionary<int, string>();

        /// <summary>Is the order that follows this one a guard order its lord went on by himself (null: no), taken once by the game's side as it starts it (Orders.ToolThen)?</summary>
        internal static string TakeGuard(int id) => Guards.TryRemove(id, out string after) ? after : null;

        /// <summary>
        /// Lords whom no order holds any more, though an order of ours led them till now: one whose next order the game refused (Orders.MoveThen), or those of an army that broke up
        /// (Orders.OutOfArmies). They go on guard, as an order that ends does (GoOnGuard), each where he will do; one for whom nothing will do holds where he is. One message for all of them.
        /// </summary>
        private static void GuardAfter(List<ToolOrder> lords, string says, string after)
        {
            if (lords.Count == 0) return;
            string realm = lords[0].Realm;
            Snapshot s = Agents.Serving(realm)?.Latest ?? Brain.LatestFor(realm);
            World w = s?.Watched != null ? WorldFor(s) : null;
            // no picture of the realm since the load: at its first hour (OnHour)
            if (w == null && Agents.Serving(realm) != null) { Later.Add(() => GuardAfter(lords, says, after)); return; }
            var where = new List<string>();
            foreach (ToolOrder o in lords)
            {
                PartyRow who = w?.Party(o.Party);
                SettlementRow shut = w == null ? null : Shut(who, w);
                if (shut != null)
                {
                    // the game leaves a lord in a besieged place there; once the siege is over he goes on guard like the others
                    where.Add(o.LordName + " stays inside " + w.Name(shut.Id) + " while it is besieged, and goes on guard once the siege is over");
                    ShutIn.Add(new KeyValuePair<ToolOrder, string>(o, after));
                    continue;
                }
                SettlementRow h = w == null ? null : GuardPlace(who, w, null, null);
                where.Add(o.LordName + (h != null ? " goes on guard at " + w.Name(h.Id) + " [" + h.Id + "]"
                                                  : " holds where he is" + (w != null ? " (no holding of yours is fit for him to guard now)" : "")));
                JObject next = h != null ? GuardOrder(h) : new JObject { ["do"] = "hold" };
                o.ByItself = after;
                NextSink(o, next);
            }
            if (says == null) return;   // known already: he stayed inside until the siege was over
            Brain.ToolNotice(says + " " + string.Join(", ", where) + ", until you give " + (lords.Count == 1 ? "him another order." : "them other orders."), lords[0].Party, Diag.Hours, null, realm);
        }

        // what waits for a realm's first hour after a load (helper's thread)
        private static readonly List<Action> Later = new List<Action>();

        // lords no order holds who wait inside a besieged place before they go on guard, with after what (helper's thread; a load forgets them, and the agent hears of them as lords without an order)
        private static readonly List<KeyValuePair<ToolOrder, string>> ShutIn = new List<KeyValuePair<ToolOrder, string>>();

        private static void OutOfSiege(World w)
        {
            foreach (KeyValuePair<ToolOrder, string> kv in ShutIn.Where(x => x.Key.Realm == w.Realm).ToList())
            {
                PartyRow r = w.Party(kv.Key.Party);
                if (r != null && ForParty(r.Id) == null && Shut(r, w) != null) { FreeLords.OnGuardNext(r.Id, w.Hours); continue; }
                ShutIn.Remove(kv);
                if (r != null && ForParty(r.Id) == null) GuardAfter(new List<ToolOrder> { kv.Key }, null, kv.Value);
            }
        }

        /// <summary>The next order of a lord whom no order holds any more was refused by the game (Orders.MoveThen; o: who he is, for which realm): he goes on guard instead, told with the reason.</summary>
        public static void NextRefused(ToolOrder o, string why) => GuardAfter(new List<ToolOrder> { o }, o.LordName + "'s next order was refused: " + (why ?? "").TrimEnd('.') + ".", "when his next order was refused");

        /// <summary>Lords who marched in an army an order of ours brought them into, and march in none now, by its leader's name (Orders.OutOfArmies).</summary>
        public static void OutOfArmy(string leader, List<ToolOrder> lords)
            => GuardAfter(lords, (lords.Count == 1 ? lords[0].LordName + " no longer marches in " : lords.Count + " lords no longer march in ") + leader + "'s army.", "when he was out of the army he marched in");

        /// <summary>
        /// Where a lord goes on guard: the holding asked for, else the one he reaches soonest at his own pace, of our own realm's that are not under siege, not the one he has just given up, and
        /// would hold with him inside against an enemy marching on it (a village never does). Null when none will do.
        /// </summary>
        private static SettlementRow GuardPlace(PartyRow me, World w, string given, string asked)
        {
            if (me == null) return null;
            double reach = w.PerHour(me) * 2 * GuardReach;
            bool Fit(SettlementRow h) => h != null && h.Faction == w.Realm && h.Id != given && !w.Besieged(h)
                                         && (!(MarchedOn(w, h.Id, reach) is string enemy) || w.HoldsAgainst(h, enemy, me.Id));
            if (asked != null && w.Holding(asked) is SettlementRow named && Fit(named)) return named;
            double Crow(SettlementRow h) => Math.Sqrt((h.X - me.X) * (h.X - me.X) + (h.Y - me.Y) * (h.Y - me.Y));
            double fastest = Math.Max(0.05, Common.MarchClock.FastestUnits(w.SeenOf(me), Common.MarchClock.BasisAt(w.SeenOf(me), w.Hours)));
            SettlementRow best = null;
            double soonest = double.PositiveInfinity;
            foreach (SettlementRow h in w.S.Settlements.Where(h => h.Faction == w.Realm).OrderBy(Crow))
            {
                if (Crow(h) / fastest > soonest + 0.5) break;   // not even straight at his fastest (half an hour for the gate standing nearer than the place)
                double to = me.InSettlement == h.Id ? 0 : w.HoursFor(me, h.Id);
                if (to < soonest && Fit(h)) { best = h; soonest = to; }
            }
            return best;
        }

        /// <summary>How many hours of his own march out a guard looks (guard.reach), as the guard order has it when nothing is given: an enemy marches on a place within twice that of it.</summary>
        internal static double GuardReach => OfGuards("reach_hours", 10);

        /// <summary>An option's usual value in our guard order (otherwise: when that order has none by the name).</summary>
        private static double OfGuards(string option, double otherwise) => Library.Get("defend") is ToolDef guard && guard.Settings.TryGetValue(option, out SettingDef s) ? s.Default : otherwise;

        /// <summary>What the agent is told of an order that ended on the game's side, with the game's reason, before where its lord goes.</summary>
        private static string Ending(ToolInstance t, string why) => (t.Order.LordName ?? t.Order.Lord) + "'s " + t.Def.Name + " order is over: " + (why ?? "").TrimEnd('.') + ".";

        /// <summary>He goes on guard now, or at his next hour when the realm's picture isn't at hand (no hour since a load).</summary>
        private static void OnGuardNow(ToolInstance t, string says)
        {
            Snapshot s = t.Owner?.Latest ?? Brain.LatestFor(t.Order.Realm);
            World w = s?.Watched != null ? WorldFor(s, t) : null;
            t.Finished = true;
            if (w?.Party(t.Order.Party) != null) GoOnGuard(t, w, says);
            else t.GuardDue = says;
        }

        /// <summary>
        /// The game refused the order an ended one led to (Orders.ToolThen): the next order its lord carried, and he goes on guard instead; or that guard order itself, and he holds where he is.
        /// </summary>
        public static void NextRefused(int id, string why)
        {
            if (!ById.TryGetValue(id, out ToolInstance t)) return;
            bool guard = t.OnGuard, again = guard && t.GuardRefused;
            t.Left = t.OnGuard = false;
            t.Next = null;
            t.Nowhere = t.GuardRefused = guard;
            string lord = t.Order.LordName ?? t.Order.Lord;
            if (!guard) { OnGuardNow(t, lord + "'s next order was refused: " + (why ?? "").TrimEnd('.') + "."); return; }
            Snapshot s = t.Owner?.Latest ?? Brain.LatestFor(t.Order.Realm);
            t.Pending = t.Current = new Move { Verb = "hold" };
            t.HasCurrent = true;
            MoveSink(id, t.Current);
            // what kept him from it (his holding fell that hour, or the player played him) passes: tried again without a word (orders.guard-again)
            t.GuardDue = "";
            t.GuardFrom = Diag.Hours + Library.GuardAgainHours;
            if (s?.Watched != null && !again) Tell(t, lord + " could not go on guard after all (" + (why ?? "").TrimEnd('.') + "), so he holds where he is for now, and tries again every " + ToolDef.Num(Library.GuardAgainHours) + " hours.", WorldFor(s, t));
        }

        /// <summary>
        /// An order of the save just loaded that can't be carried on (CarryOn): its lord, held again under its id, goes on guard at the realm's first hour, and the agent is told why. False when the
        /// record names no lord or no agent serves his realm (the caller lets him go).
        /// </summary>
        public static bool NotCarried(JObject j, string why)
        {
            int id = (int?)j?["id"] ?? 0;
            string realm = (string)j?["order"]?["realm"] ?? (string)j?["realm"], party = (string)j?["order"]?["party"], tool = (string)j?["def"]?["name"] ?? "order";
            RealmAgent owner = realm == null ? null : Agents.Serving(realm);
            if (id <= 0 || party == null || owner == null || ById.ContainsKey(id) || !(Library.Get("hold") is ToolDef hold)) return false;
            string lord = (string)j["order"]["lord"], name = (string)j["order"]["lord_name"] ?? lord;
            var t = new ToolInstance
            {
                Id = id, Owner = owner, Def = hold, State = hold.Start, Entered = true, Finished = true, Started = Diag.Hours, StateSince = Diag.Hours, MoveSince = Diag.Hours,
                Order = new ToolOrder { Tool = hold.Name, Lord = lord, LordName = name, Party = party, Realm = realm, Source = (string)j["order"]["source"] ?? "agent", Poke = (int?)j["order"]["poke"] ?? -1, Id = id },
                GuardDue = name + "'s " + tool + " order could not be carried on from the save: " + (why ?? "").TrimEnd('.') + "."
            };
            foreach (SettingDef s in hold.Settings.Values) t.Settings[s.Name] = s.Default;
            ById[id] = t;
            owner.Tools[id] = t;
            NoteUsedId(id);
            return true;
        }
        // ontology:end any-order

        private static void Issue(ToolInstance t, World w)
        {
            if (t.Rested && t.Left) { t.HasPending = t.Rested = false; return; }   // the order has just ended with an attack still waiting: nobody makes that one
            // his army has retreated from the player: a move at him rests, the one under way too, and waits as one at a storming camp does (Dec 30, battle-retreat.goes-away)
            t.Rested = RestsNow(t, w, out Move his);
            if (t.Rested) { t.Pending = his; t.HasPending = true; }
            if (!t.HasPending) return;
            t.HasPending = false;
            Move m = t.Pending;
            if (t.Rested || (m.Verb == "engage" && !UnderWay(t, m) && StormJoinHeld(t, m, w)))
            {
                // held while the storm is fought: the attack stays waiting and is tried again each hour, so it goes once the storm is over
                t.Pending = m;
                t.HasPending = true;
                m = new Move { Verb = "hold" };
            }
            if (UnderWay(t, m)) return;
            m.Step = IsStep(t);
            m.Fights = Strikes(t, m);
            t.Current = m;
            t.HasCurrent = true;
            t.MoveDone = false;
            t.MoveSince = w.Hours;
            MoveSink(t.Id, m);
        }

        /// <summary>Is this the very move he is making already? It is not given again, and no storm that began meanwhile holds him back from it.</summary>
        private static bool UnderWay(ToolInstance t, Move m) => t.HasCurrent && t.Current.Same(m) && !t.MoveDone;

        // a storm held back from, told once a place and storm for the realm (key: realm|place, value: the hour told)
        private static readonly Dictionary<string, double> StormJoinTold = new Dictionary<string, double>(StringComparer.Ordinal);

        /// <summary>
        /// A lord whose move would ride into a storm under way holds instead (0.25.7, Nov 28, run 20261127-1453-C2, day 160): the agent's own strike order sent
        /// 17 lords at Goksun's camp after his storm of Shúrdmúl had begun. Arriving, they joined the defenders, which turned the storm into a battle outside the
        /// walls led by the castle (MapEvent.AddInvolvedParty: SiegeOutside, the place's party leading their side: no leader's edge, none of the lords' own
        /// captain's bonus, the walls counting for nobody), and all 17 were taken, where the battle question had reckoned a strike before the storm a win and
        /// said a strike once it storms is another battle. True for the besiegers of a castle or town of the realm or an ally while their storm is fought and
        /// the lord is outside it and in no battle; never for relieve, which rides into a storm by its design and says so. The agent is told once a storm.
        /// </summary>
        private static bool StormJoinHeld(ToolInstance t, Move m, World w)
        {
            if (!StormHolds(t, m, w)) return false;
            PartyRow foe = w.Party(m.Party);
            string place = foe.Besieging;
            string key = (t.Owner?.Realm ?? w.Realm) + "|" + place;
            lock (StormJoinTold)
            {
                if (StormJoinTold.TryGetValue(key, out double told) && w.Hours - told < 24) return true;
                StormJoinTold[key] = w.Hours;
            }
            string name = Show(place, w), camp = Show(foe.Id, w);
            Tell(t, t.Order.LordName + " holds back from " + camp + "'s camp: it is storming " + name + " now, and a lord who rides in joins the defenders under the walls, "
                    + "which turns the storm into a battle outside the walls that " + name + " leads (no leader's edge, none of your lords' own captain's bonus, the walls counting for nobody), "
                    + "and nobody leaves it once in it. Every lord of yours whose order would ride in holds the same way while the storm lasts. battle_odds at " + name
                    + " reckons that battle; to send them in, give them relieve, which rides into a storm by its design.", w);
            Diag.Event("tool", "storm join held", new { id = t.Id, tool = t.Def?.Name, lord = t.Order.Lord, place, camp = foe.Id });
            return true;
        }

        /// <summary>The same, only asked, nobody told: would this move ride into a storm that its lord is held back from?</summary>
        private static bool StormHolds(ToolInstance t, Move m, World w)
        {
            if (string.Equals(t.Def?.Name, "relieve", StringComparison.OrdinalIgnoreCase)) return false;
            string place = w.Party(m.Party)?.Besieging;
            if (place == null || !w.Storming(place)) return false;
            SettlementRow h = w.Holding(place);
            if (h == null || !(h.Faction == w.Realm || w.Ally(h.Faction))) return false;
            PartyRow me = w.Party(t.Order.Party);
            return me != null && !me.InBattle && me.InSettlement != place;
        }

        /// <summary>Does the tool's state have rules to leave it (0.17.4)? Then its move is one step of the tool, not the whole of it.</summary>
        private static bool IsStep(ToolInstance t)
            => !t.Finished && t.State != null && t.Def.States.TryGetValue(t.State, out StateDef sd) && sd.When.Count > 0;

        /// <summary>
        /// The game's side finished a step's move (0.17.4, Orders.StepDone: a supply move within defend's feed or brace): the tool goes on,
        /// its rules reading "arrived" as true until its next move. Ignored when the tool has moved on meanwhile.
        /// </summary>
        public static void StepDone(int id, string why)
        {
            if (!ById.TryGetValue(id, out ToolInstance t)) return;
            if (!t.HasCurrent || t.Current.Verb != "supply") return;
            t.MoveDone = true;
            Diag.Event("tool", "step done", new { id, tool = t.Def.Name, lord = t.Order.Lord, state = t.State, why });
        }

        /// <summary>
        /// Has the lord got where his move takes him (0.13, the language's "arrived")? Into or at its holding (goto, enter, recruit, sell,
        /// tour: inside, or within 2 of it, as a lord stands at a village), close to it (near: within 6), at its point (post, toward,
        /// shadow: within 1.5), or, for wait, its hours passed. A patrol, a strike, a chase or a siege never arrives.
        /// </summary>
        private static bool Arrived(ToolInstance t, PartyRow me, World w)
        {
            // the state's own move: the one about to be given when a state was just entered, else the one in force
            if ((!t.HasCurrent && !t.HasPending) || me == null) return false;
            if (t.MoveDone && !t.HasPending) return true;   // a step the game's side finished (0.17.4)
            Move m = t.HasPending ? t.Pending : t.Current;
            switch (m.Verb)
            {
                case "goto":
                case "enter":
                case "recruit":
                case "sell":
                case "tour":
                case "buy":
                    return m.Place != null && (me.InSettlement == m.Place || w.Near(me.Id, m.Place) <= 2);
                case "near": return m.Place != null && w.Near(me.Id, m.Place) <= StallNear;
                case "post":
                case "toward":
                case "shadow": return Math.Sqrt((me.X - m.X) * (me.X - m.X) + (me.Y - m.Y) * (me.Y - m.Y)) <= 1.5;
                case "wait": return !double.IsNaN(t.MoveSince) && w.Hours - t.MoveSince >= m.R - 1e-6;
                case "hold":
                case "leave": return true;
                default: return false;
            }
        }

        // ---------- "check a tool"'s try (0.13) ----------

        /// <summary>
        /// The try (docs/PLAN-0.13.md A4): a tool on the realm's newest hour for one lord, moving no one and telling no one. Its start state's
        /// move, each of that state's rules with whether it would fire now (and its names that are none now), and for the first that would,
        /// what it remembers, its call-back and where it leads, as the runner goes in an hour (at most three changes of state). A move whose
        /// place or party comes out none, and anything that cannot be worked out, is said where it is. Only the try itself is recorded.
        /// </summary>
        public static string Try(ToolDef def, ToolOrder o, Snapshot s)
        {
            World w = WorldFor(s);
            if (w.Party(o.Party) == null) return "THE TRY: " + (o.LordName ?? o.Lord) + "'s party is not in your realm's newest hour, so the tool cannot be tried on him.";
            var t = new ToolInstance { Id = 0, Order = o, Def = def, Started = w.Hours, StateSince = w.Hours, MoveSince = w.Hours };
            foreach (SettingDef sd in def.Settings.Values) t.Settings[sd.Name] = o.Settings.TryGetValue(sd.Name, out double v) ? Math.Max(sd.Min, Math.Min(sd.Max, v)) : sd.Default;
            var scope = new Scope(t, w);
            var lines = new List<string> { "THE TRY: " + def.Name + " for " + o.LordName + " on your realm's newest hour (" + Text.When(w.Hours) + "); no one moves." };
            foreach (KeyValuePair<string, Expr> kv in def.Init)
            {
                try { t.Memory[kv.Key] = kv.Value.Eval(scope); }
                catch (Exception e) { lines.Add("- init " + kv.Key + ": cannot be worked out (" + e.Message + ")"); }
            }
            t.State = def.Start;
            // as the runner's hour goes (Enter, then Rules): the start state's move, then at most three changes of state, each new state's move
            // worked out as it is entered, stopping at a state already entered this hour
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { t.State };
            if (!Entered(t, def.States[t.State], scope, w, lines)) { lines.Add(SafetyNote); return string.Join("\n", lines); }
            for (int hop = 0; hop < 3; hop++)
            {
                StateDef st = def.States[t.State];
                TransitionDef fired = null;
                foreach (TransitionDef tr in st.When)
                {
                    string value;
                    bool yes = false;
                    try
                    {
                        yes = Expr.Truthy(tr.If.Eval(scope));
                        value = yes ? "true" : "false";
                    }
                    catch (Exception e) { value = "cannot be worked out (" + e.Message + ")"; }
                    var nones = new List<string>();
                    tr.If.Walk(n => { if (!nones.Contains(n) && scope.Get(n) == null) nones.Add(n); }, (f, n) => { });
                    lines.Add("  rule " + tr.Number + " (\"" + tr.IfText + "\"): " + value + (nones.Count > 0 ? "; none now: " + string.Join(", ", nones) : "") + (yes && fired == null ? ". It fires." : "."));
                    if (yes && fired == null) fired = tr;
                }
                if (fired == null) { lines.Add("- No rule fires now: he would make that move, and the rules are looked at again each hour."); break; }
                for (int i = 0; i < fired.Set.Count; i++)
                {
                    try { Remember(t, fired.Set[i].Key, fired.SetAt[i], fired.Set[i].Value, scope); }
                    catch (Exception e) { lines.Add("  ! " + fired.SetText[i] + ": cannot be worked out (" + e.Message + ")."); }
                }
                if (fired.SetText.Count > 0) lines.Add("- It remembers " + string.Join(", ", fired.SetText) + ".");
                if (fired.Poke != null) lines.Add("- It would call you back: \"" + Template.Fill(fired.Poke, scope, x => Show(x, w)) + "\"");
                if (string.Equals(fired.Go, t.State, StringComparison.OrdinalIgnoreCase)) { lines.Add("- It stays in " + t.State + " (a rule that stays only remembers, once an hour)."); break; }
                t.State = def.States[fired.Go].Name;
                t.StateSince = w.Hours;
                t.MoveSince = w.Hours;
                lines.Add("- Then to state " + t.State + ":");
                if (!Entered(t, def.States[t.State], scope, w, lines)) break;
                if (!visited.Add(t.State)) { lines.Add("- " + t.State + " was already entered this hour, so its rules wait for the next hour."); break; }
                if (hop == 2) lines.Add("- Its rules are looked at the next hour: a tool changes state at most 3 times an hour.");
            }
            lines.Add(SafetyNote);
            return string.Join("\n", lines);
        }

        private const string SafetyNote = "(The safety and food rules are not tried here: they hold for every order, yours included.)";

        // ---------- the agent's watches (0.18) ----------

        private static readonly ToolDef WatchDef = new ToolDef { Name = "watch", Author = "ours" };

        /// <summary>
        /// What a watch's conditions read (0.18, Watches): the realm's newest hour as a tool's rules read it, for the lord the watch names ("me", none when it names
        /// none), with its names as remembered values. Nothing moves and nobody is told. Worker.
        /// </summary>
        internal static IScope WatchScope(World w, string party, IEnumerable<KeyValuePair<string, string>> names)
        {
            var t = new ToolInstance { Id = 0, Order = new ToolOrder { Party = party, Realm = w.Realm, Tool = "watch", Source = "watch" }, Def = WatchDef, Started = w.Hours, StateSince = w.Hours, MoveSince = w.Hours };
            foreach (KeyValuePair<string, string> kv in names) t.Memory[kv.Key] = kv.Value;
            return new Scope(t, w);
        }

        /// <summary>A tool run's names and functions on a world, as its rules read them (the smoke test reads the group functions through it); null for no such run.</summary>
        internal static IScope ScopeOf(int id, World w) => ById.TryGetValue(id, out ToolInstance t) ? new Scope(t, w) : null;

        /// <summary>A watch's words with its {expressions} filled in, ids as names.</summary>
        internal static string WatchSay(string say, IScope scope, World w) => Template.Fill(say, scope, x => Show(x, w));

        /// <summary>A state entered in a try: its move worked out and said, with what comes out none; false when the state ends the tool.</summary>
        private static bool Entered(ToolInstance t, StateDef st, Scope scope, World w, List<string> lines)
        {
            if (st.End != null) { lines.Add("- State " + st.Name + " ends the tool (" + st.End + ")."); return false; }
            var problems = new List<string>();
            if (st.Do != null)
            {
                t.Pending = Resolve(t, st.Do, scope, w, problems);
                t.HasPending = true;
                lines.Add("- State " + st.Name + ": its move \"" + st.Do + "\" is " + Plain(t.Pending, w) + ".");
            }
            else lines.Add("- State " + st.Name + ": no move of its own, it only decides" + (t.HasPending ? " (he keeps " + Plain(t.Pending, w) + ")" : " (he holds where he is)") + ".");
            foreach (string p in problems) lines.Add("  ! " + p + ".");
            return true;
        }

        /// <summary>A move in words for the try: what it does and to what, names with their ids.</summary>
        private static string Plain(Move m, World w)
        {
            string place = m.Place != null ? " " + Show(m.Place, w) + " [" + m.Place + "]" : "";
            string party = m.Party != null ? " " + Show(m.Party, w) + " [" + m.Party + "]" : "";
            string point = m.Verb == "post" || m.Verb == "toward" || m.Verb == "shadow" ? " at " + Spots.Describe(w.S, m.X, m.Y) : "";
            string r = m.Verb == "wait" ? " " + ToolDef.Num(m.R) + " hours" : m.R > 0 ? " within " + ToolDef.Num(m.R) : "";
            return m.Verb + place + party + point + r;
        }

        // ---------- the three rules every order carries ----------

        // ontology:begin any-order
        // ---------- who rides to help (orders.helps, helps-enough, all-help, army-helps, attack-together, help-from-camp, helps-at-camps, one-fight, at-worst) ----------

        /// <summary>One of our lords who could be at a fight in time: his order, his party (an army by its leader), the hours until he is there, and the strength of the enemies he hides from in a
        /// shelter, beyond those the fight counts anyway (orders.at-worst).</summary>
        private sealed class Helper
        {
            public ToolInstance Order;
            public PartyRow Row;
            public double Hours, Hidden;
            public double Strength => World.StrengthOf(Row);
            /// <summary>With nothing pressing (orders.free-hands); one in a siege camp of ours is busy, whatever his order.</summary>
            public bool Free => Row.Besieging == null && FreeToRide(Order);
        }

        /// <summary>
        /// A fight our lords could ride to help in: where it is, our side in it without anyone sent, the enemies who could be in it (Foes: who they are), and the hours within which one sent now
        /// must be there. Sent: whom the rule sends (Send); Wins: whether our side with all who could be sent is the stronger; Emptied: the besieged places whose siege of ours is given up for it.
        /// </summary>
        private class Fray
        {
            public float X, Y;
            public double Ours, Theirs, By;
            public readonly HashSet<string> Foes = new HashSet<string>(StringComparer.Ordinal);
            public readonly List<Helper> Sent = new List<Helper>();
            public readonly List<string> Emptied = new List<string>();
            public bool Wins;
            public double With => Ours + Sent.Sum(h => h.Strength);
        }

        /// <summary>A battle fought now that our lords could ride to (0.13.15), worked out once for the realm's hour.</summary>
        private sealed class ReliefPlan : Fray
        {
            public BattleRow Battle;
            public bool Attackers;
            /// <summary>The strongest lord of ours or an ally's in it (named in the call-back), and the enemy party the riders strike: its side's leader, else its strongest.</summary>
            public PartyRow Friend;
            public string Enemy;
            /// <summary>Hours left by the battle clock (at most Library.MaxReliefHours).</summary>
            public double EndsIn;
            /// <summary>Our side fighting in it now, and the enemies who could join it within those hours (counted in Theirs).</summary>
            public double There;
            public List<PartyRow> Joiners;
            /// <summary>The lords already riding to it who can still get there; of them, those who ride on (Kept) and those their own bar turns back now (Back: tool ids).</summary>
            public readonly List<Helper> Riding = new List<Helper>(), Kept = new List<Helper>();
            public readonly HashSet<int> Back = new HashSet<int>();
            /// <summary>Everyone sent to it, those already riding too: his tool's id, and his hours to it. Of them, those with nothing pressing and the busy ones.</summary>
            public readonly Dictionary<int, double> Riders = new Dictionary<int, double>();
            public int Free, Busy;
            /// <summary>Would the lords in it on our side not win alone: under Library.ReliefWinBar times the enemy with its joiners (0.13.17)?</summary>
            public bool Needed => There < Library.ReliefWinBar * Theirs;
            /// <summary>Dec 7 (KNOWN-FAULTS 13): the hours left run ahead with the riders coming in (NaN: not run, or no rider; then EndsIn), at most Library.MaxReliefHours.</summary>
            public double EndsWith = double.NaN;
            /// <summary>What the riders are told the fight should last: with them when it was run so, else by the clock alone.</summary>
            public double Lasts => double.IsNaN(EndsWith) ? EndsIn : EndsWith;
        }

        /// <summary>One of our lords and the fights he could be at in time, the one he would reach first at the front, and the one of them he is asked at now (orders.one-fight).</summary>
        private sealed class Offer
        {
            public List<KeyValuePair<Fray, Helper>> Frays;
            public int Turn;
            public Fray At => Turn < Frays.Count ? Frays[Turn].Key : null;
            public Helper As => Frays[Turn].Value;
        }

        /// <summary>
        /// Each lord counts in one fight only (orders.one-fight): the one he would reach first of those he would really be sent to. He is asked there first; where he isn't needed he is free for
        /// the next, and a fight that can't be won with everyone who has come to it lets them go last, the least hopeful first, since others may still come free for it.
        /// </summary>
        private static void Share(List<Fray> frays, List<Offer> offers, Action<Fray, List<Helper>> weigh)
        {
            while (true)
            {
                bool moved = false;
                foreach (Fray f in frays)
                {
                    List<Offer> here = offers.Where(o => o.At == f).ToList();
                    weigh(f, here.Select(o => o.As).ToList());
                    if (!f.Wins) continue;
                    foreach (Offer o in here.Where(o => !f.Sent.Contains(o.As))) { o.Turn++; moved = true; }
                }
                if (moved) continue;
                Fray lost = frays.Where(f => !f.Wins && offers.Any(o => o.At == f)).OrderBy(f => (f.Ours + offers.Where(o => o.At == f).Sum(o => o.As.Strength)) / Math.Max(1, f.Theirs)).FirstOrDefault();
                if (lost == null) return;
                foreach (Offer o in offers.Where(o => o.At == lost).ToList()) o.Turn++;
            }
        }

        /// <summary>
        /// Whom the rule sends to a fight, of those who could be there in time. One bar for everybody: our side with all of them must be stronger than every enemy who could be in it, and for one who
        /// comes out of a shelter, than the enemies he hides from as well; when only that is missing he alone stays, and the others are weighed again without him. Then lords with nothing pressing
        /// go, the nearest first, until our side is Library.ReliefEnough times the enemy, and busy ones only while it is under Library.ReliefWinBar. Nobody sets out whom his own order would turn
        /// back at once (help_back_at). Nobody goes at all when our side with those who really go wouldn't be the stronger.
        /// </summary>
        private static void Send(World w, Fray f, List<Helper> could)
        {
            List<Helper> left = could.OrderBy(h => h.Hours).ThenBy(h => h.Row.Id, StringComparer.Ordinal).ToList();
            while (true)
            {
                f.Sent.Clear();
                f.Emptied.Clear();
                // anew each time, from all who are left: a camp's leader whom his own order turns back can't be sent, and then only a part of his camp may go, if that is enough
                // (orders.camp-leader-stays); and where one of that part turns back, another of the camp may go in his place
                List<Helper> asked = LessThanHalf(w, left);
                double all = f.Ours + asked.Sum(h => h.Strength);
                f.Wins = all > f.Theirs;
                if (!f.Wins) return;
                Helper stays = asked.Where(h => h.Hidden > 0 && all <= f.Theirs + h.Hidden).OrderByDescending(h => h.Hidden).FirstOrDefault();
                if (stays == null)
                {
                    Choose(w, f, asked);
                    if (f.With <= f.Theirs)
                    {
                        f.Sent.Clear();
                        f.Emptied.Clear();
                        f.Wins = false;
                        return;
                    }
                    double odds = f.Theirs / Math.Max(1, f.With);
                    stays = f.Sent.FirstOrDefault(h => TurnsBack(h.Order, odds));
                    if (stays == null) return;
                }
                left.Remove(stays);
            }
        }

        /// <summary>
        /// A siege camp whose leader isn't among those asked (the player's own, one led by a lord without an order of ours, or by one whose own order would turn him back) is never given up
        /// (orders.camp-leader-stays): of its lords only the nearest are asked, less than half of its strength, and they go only if our side is the stronger with them (Send).
        /// </summary>
        private static List<Helper> LessThanHalf(World w, List<Helper> asked)
        {
            // those who left the camp in the hours before count in it, and as gone from it
            foreach (string place in asked.Select(h => h.Row.Besieging).Where(x => x != null).Distinct().ToList())
            {
                string leader = CampLeader(w, place);
                if (asked.Any(h => h.Row.Id == leader)) continue;
                double take = GoneFrom(w, place, asked, out double camp), half = CampHalf * camp;
                asked = asked.Where(h => h.Row.Besieging != place || (take + h.Strength < half && (take += h.Strength) > 0)).ToList();
            }
            return asked;
        }

        /// <summary>
        /// Of lords whose side would win, who goes. Those in a siege camp of ours come after all others (orders.help-from-camp): as many as it takes to reach Library.ReliefWinBar times the enemy, or
        /// to be the stronger where that can't be reached, but not the camp's leader with his army, and less than half of each camp's strength. Only when that isn't enough whole camps go, the one with
        /// the nearest lord first.
        /// </summary>
        private static void Choose(World w, Fray f, List<Helper> asked)
        {
            double now = f.Ours, enough = Library.ReliefEnough * f.Theirs, bar = Library.ReliefWinBar * f.Theirs;
            void Go(Helper h) { f.Sent.Add(h); now += h.Strength; }
            foreach (Helper h in asked.Where(h => h.Free)) { if (now >= enough) break; Go(h); }
            foreach (Helper h in asked.Where(h => !h.Free && h.Row.Besieging == null)) { if (now >= bar) break; Go(h); }
            var camps = asked.Where(h => h.Row.Besieging != null).GroupBy(h => h.Row.Besieging).OrderBy(g => g.Min(h => h.Hours)).ToList();
            double most = now + camps.Sum(g => g.Sum(h => h.Strength));
            bool Done(double side) => most >= bar ? side >= bar : side > f.Theirs;
            // the lords who can go without a camp being given up, with the first so many camps gone whole
            List<Helper> Parts(int whole, out double side)
            {
                var some = new List<Helper>();
                side = now + camps.Take(whole).Sum(g => g.Sum(h => h.Strength));
                foreach (var camp in camps.Skip(whole))
                {
                    string leader = CampLeader(w, camp.Key);
                    double take = GoneFrom(w, camp.Key, asked, out double standing), half = CampHalf * standing;
                    foreach (Helper h in camp.Where(h => h.Row.Id != leader))
                    {
                        if (Done(side)) return some;
                        if (take + h.Strength >= half) continue;
                        some.Add(h);
                        take += h.Strength;
                        side += h.Strength;
                    }
                }
                return some;
            }
            if (Done(now)) return;
            camps = camps.OrderBy(g => g.Any(h => h.Row.Id == CampLeader(w, g.Key)) ? 0 : 1).ToList();   // one whose leader isn't asked never goes whole
            int able = camps.Count(g => g.Any(h => h.Row.Id == CampLeader(w, g.Key)));
            for (int whole = 0; whole <= able; whole++)
            {
                List<Helper> some = Parts(whole, out double side);
                if (!Done(side) && whole < able) continue;
                foreach (var camp in camps.Take(whole)) { foreach (Helper h in camp) Go(h); f.Emptied.Add(camp.Key); }
                foreach (Helper h in some) Go(h);
                return;
            }
        }

        /// <summary>
        /// The strength of our lords sent to a fight from this siege camp in the hours before, until they are back in it with no fight to ride to; the hour's picture may still show one in the camp who has
        /// just been sent. One asked now is back, whatever his last fight was. camp: the camp's whole strength, with them.
        /// </summary>
        private static double GoneFrom(World w, string place, List<Helper> asked, out double camp)
        {
            double gone = 0;
            camp = w.CampStrength(place);
            foreach (ToolInstance t in InForceOf(w).Where(t => t.FromCamp == place && !t.Left))
            {
                PartyRow r = w.Party(t.Order.Party);
                if (r == null || r.Attached) continue;
                if (r.Besieging != place) camp += World.StrengthOf(r);
                else if (t.ReliefOf == null || asked.Any(h => h.Order.Id == t.Id) || w.S.Battles == null || !w.S.Battles.Any(b => b.Key == t.ReliefOf)) continue;
                gone += World.StrengthOf(r);
            }
            return gone;
        }

        /// <summary>The share of a siege camp's strength at which its lords' riding to help gives the siege up (orders.help-from-camp).</summary>
        public const double CampHalf = 0.5;

        private static string CampLeader(World w, string place)
        {
            PartyRow p = w.Party(w.Holding(place)?.Besieger);
            return (w.Lead(p) ?? p)?.Id;
        }

        /// <summary>Would his order turn a lord who rides to help back at these odds (orders.help-back: its help_back_at, 0 never)?</summary>
        private static bool TurnsBack(ToolInstance t, double odds)
        {
            double bar = t.Settings.TryGetValue("help_back_at", out double b) ? b : Library.HelpBack.Default;
            return bar > 0 && odds > bar + 1e-9;
        }

        [ThreadStatic] private static World _reliefFor;
        [ThreadStatic] private static List<ReliefPlan> _reliefPlans;

        /// <summary>
        /// The battles our lords could ride to this hour, and who goes to which (0.13.15; since Dec 25 by the entries orders.*). A fight in the field, at a siege camp or over a raid, with a lord of ours
        /// or an ally's on one side and an enemy realm's or bandits on the other; its hours left by the battle clock (Forecast), run with the enemies who could join it coming in; our side, the
        /// parties in it and everyone who rides to it, against theirs, the parties in it and every enemy lord and army in view who could join it within those hours (for bandits, only their own
        /// kind's bands). One who already rides goes on while he can get there and his order doesn't turn him back; a new one needs time to spare. Once a world.
        /// </summary>
        private static List<ReliefPlan> ReliefPlans(World w)
        {
            if (ReferenceEquals(_reliefFor, w) && _reliefPlans != null) return _reliefPlans;
            _reliefFor = w;
            _reliefPlans = new List<ReliefPlan>();
            if (w.S.Battles == null || w.S.Battles.Count == 0) return _reliefPlans;
            List<ToolInstance> held = InForceOf(w).Where(x => !x.Left).ToList();
            if (held.Count == 0) return _reliefPlans;
            bool Friendly(BattleSideRow side) => side.Faction != null && (side.Faction == w.Realm || w.Ally(side.Faction));
            List<PartyRow> Rows(BattleSideRow side) => side.Parties.Select(id => w.S.PartyById.TryGetValue(id, out PartyRow r) ? r : null).Where(r => r != null).ToList();
            foreach (BattleRow b in w.S.Battles)
            {
                if (b.Kind != "field" && b.Kind != "siege_outside" && b.Kind != "raid") continue;   // not a storm or a sally behind walls
                // a fight of the human player's is fought on the spot, the clock standing still until it ends: nobody rides to it in time (0.17.3)
                if (w.S.PlayerParty != null && (b.Attackers.Parties.Contains(w.S.PlayerParty) || b.Defenders.Parties.Contains(w.S.PlayerParty))) continue;
                bool att = Friendly(b.Attackers), def = Friendly(b.Defenders);
                if (att == def) continue;
                BattleSideRow ours = att ? b.Attackers : b.Defenders, theirs = att ? b.Defenders : b.Attackers;
                if (!w.HostileFaction(theirs.Faction)) continue;
                List<PartyRow> ourRows = Rows(ours), theirRows = Rows(theirs);
                PartyRow friend = ourRows.Where(r => r.Kind == "lord" && (w.Own(r) || (w.Ally(r.Faction) && w.Visible(r)))).OrderByDescending(r => r.Strength).FirstOrDefault();
                string enemy = theirRows.Any(r => r.Id == theirs.Leader) ? theirs.Leader : theirRows.OrderByDescending(r => r.Strength).FirstOrDefault()?.Id;
                if (friend == null || enemy == null) continue;
                // a fight whose enemies nobody of ours sees can't be weighed (reserve.cant)
                if (!theirRows.Any(w.Visible)) continue;
                // its clock run first as it stands, then with the enemies who could join it within those hours coming in as they would arrive
                // (0.13.16): the enemy lords and armies in view, and bands of the enemy's own kind when it is one (World.BandsOf)
                double alone = EndsIn(b, w, att, null);
                if (alone < 0.5) continue;
                var inIt = new HashSet<string>(b.Attackers.Parties.Concat(b.Defenders.Parties));
                List<PartyRow> joiners = w.Joiners(b.X, b.Y, alone).Concat(w.BandsOf(theirs.Faction, b.X, b.Y, alone)).Where(e => !inIt.Contains(e.Id)).ToList();
                // no lord joins a band's fight (orders.bandit-fight)
                if (theirRows.Count > 0 && theirRows.All(r => r.Kind == "bandit")) joiners.RemoveAll(e => e.Kind != "bandit");
                double endsIn = joiners.Count == 0 ? alone
                    : Math.Min(alone, EndsIn(b, w, att, joiners.Select(e => Tuple.Create(!att, World.MenOf(e), w.Hours + w.HoursTo(e, b.X, b.Y))).ToList()));
                if (endsIn < 0.5) continue;
                // a side fighting there with everyone in it, a garrison or militia that came out too, as fight_odds counts it; outside it, a lord with his army
                var p = new ReliefPlan { Battle = b, Attackers = att, Friend = friend, Enemy = enemy, EndsIn = endsIn, Joiners = joiners, X = b.X, Y = b.Y, By = endsIn - Library.ReliefSpare(endsIn),
                                         There = Scope.SideNow(w, ours, true), Theirs = Scope.SideNow(w, theirs, true) + joiners.Sum(World.StrengthOf) };
                p.Foes.UnionWith(inIt);
                p.Foes.UnionWith(joiners.Select(e => e.Id));
                _reliefPlans.Add(p);
            }
            if (_reliefPlans.Count == 0) return _reliefPlans;
            var offers = new List<Offer>();
            foreach (ToolInstance x in held)
            {
                PartyRow r = w.Party(x.Order.Party);
                if (!CanHelp(x, r, w)) continue;
                var near = new List<KeyValuePair<Fray, Helper>>();
                foreach (ReliefPlan p in _reliefPlans)
                {
                    if (p.Foes.Contains(r.Id) || RestsFrom(x, w, p.Enemy) || !w.CanReachWithin(w.SeenOf(r), p.X, p.Y, p.EndsIn, out Common.MarchTime m)) continue;
                    var h = new Helper { Order = x, Row = r, Hours = m.Hours };
                    // 0.25.0 (item 24): a rider already sent keeps going while he can still get there before it ends; a new one needs time to spare
                    if (x.ReliefOf == p.Battle.Key) { p.Riding.Add(h); near = null; break; }
                    if (m.Hours > p.By) continue;
                    h.Hidden = HidesFrom(x, r, w, p);
                    near.Add(new KeyValuePair<Fray, Helper>(p, h));
                }
                if (near != null && near.Count > 0) offers.Add(new Offer { Frays = near.OrderBy(kv => kv.Value.Hours).ToList() });
            }
            Share(_reliefPlans.Cast<Fray>().ToList(), offers, (f, could) => SendToBattle(w, (ReliefPlan)f, could));
            foreach (ReliefPlan p in _reliefPlans)
                foreach (Helper h in p.Kept.Concat(p.Sent))
                {
                    p.Riders[h.Order.Id] = h.Hours;
                    if (h.Free) p.Free++; else p.Busy++;
                }
            return _reliefPlans;
        }

        /// <summary>
        /// Whom the rule sends to a battle fought now, beside those who ride to it already. A rider whose order's bar the odds have passed turns back, and the others are weighed without him. Then the
        /// fight is run ahead with every rider and every enemy joiner coming in at the hour he could arrive: no new rider goes to one our side would lose that way (KNOWN-FAULTS 38; Legolas rode
        /// out of Lasgalor on a side that 37 riders made over 0 to 10 hours, and Lorgath's host, there before most of them, took him), nor one who would come after it is over (13).
        /// </summary>
        private static void SendToBattle(World w, ReliefPlan p, List<Helper> could)
        {
            p.Kept.Clear();
            p.Kept.AddRange(p.Riding);
            p.Back.Clear();
            p.EndsWith = double.NaN;
            while (true)
            {
                p.Ours = p.There + p.Kept.Sum(h => h.Strength);
                Send(w, p, could);
                double odds = p.Theirs / Math.Max(1, p.With);
                List<Helper> back = p.Kept.Where(h => TurnsBack(h.Order, odds)).ToList();
                if (back.Count == 0) break;
                foreach (Helper h in back) { p.Kept.Remove(h); p.Back.Add(h.Order.Id); }
            }
            List<Helper> riders = p.Kept.Concat(p.Sent).ToList();
            if (riders.Count == 0) return;
            Forecast.BattleClock run = RidersRun(p.Battle, w, p.Attackers, p.Joiners, riders.Select(h => Tuple.Create(h.Order, h.Row, h.Hours)).ToList());
            if (run.Winner != null && (run.Winner == "attackers") != p.Attackers)
            {
                p.Sent.Clear();
                p.Emptied.Clear();
                p.Wins = false;
                return;
            }
            p.EndsWith = double.IsNaN(run.EndsAt) ? Library.MaxReliefHours : Math.Max(0, Math.Min(Library.MaxReliefHours, run.EndsAt - w.Hours));
            p.Sent.RemoveAll(h => h.Hours > p.EndsWith + 1e-6);
            p.Emptied.RemoveAll(c => !p.Sent.Any(h => h.Row.Besieging == c));
        }

        /// <summary>
        /// Can one of our lords be sent to help, whatever his order (orders.all-help)? Only a battle, a raid or a siege around him holds him back, or an order to stay no matter what. An army goes when
        /// its leader does, and one still gathering his lords stays (orders.army-helps). One who has set out to attack together with others isn't called away (orders.attack-together).
        /// </summary>
        private static bool CanHelp(ToolInstance t, PartyRow me, World w)
        {
            if (me == null || me.Kind != "lord" || me.Attached || me.InBattle || me.Raiding != null || t.Left || StaysWhatever(t)) return false;
            SettlementRow inside = w.Holding(me.InSettlement);
            if (inside != null && World.IsFort(inside) && w.Besieged(inside)) return false;
            if (!t.Finished && t.Def?.Author == "ours" && string.Equals(t.Def.Name, "gather", StringComparison.OrdinalIgnoreCase)) return false;
            if (me.ArmyLeader == me.Id && w.S.Parties.Any(r => r.ArmyLeader == me.Id && !r.Attached && r.Id != me.Id)) return false;
            return t.ReliefOf != null || !StrikesWithOthers(t, me, w);
        }

        /// <summary>An order to stay no matter what (orders.all-help): a garrison order with stay_inside 1. Neither help nor shelter nor food moves its lord.</summary>
        private static bool StaysWhatever(ToolInstance t) => t?.Def != null && !t.Finished && t.Def.Author == "ours" && string.Equals(t.Def.Name, "garrison", StringComparison.OrdinalIgnoreCase)
                                                             && t.Settings.TryGetValue("stay_inside", out double s) && s >= 1;

        /// <summary>
        /// A lord with nothing pressing (orders.free-hands): his order is to guard, patrol, hold, recruit or stand in reserve, one of the agent's own with "recruit" in its name, or one that has ended
        /// and left him standing. All others are busy.
        /// </summary>
        internal static bool FreeToRide(ToolInstance t)
        {
            string tool = (t?.Order?.Tool ?? "").Trim().ToLowerInvariant();
            return t?.Finished == true || tool == "defend" || tool == "patrol" || tool == "hold" || tool == "reserve" || tool.Contains("recruit");
        }

        /// <summary>What a lord's attack goes at, whoever of them it names: the besieged place for a siege camp, else the enemy party that leads (an army's leader).</summary>
        private static string GoesAt(World w, string party)
        {
            PartyRow f = w.Party(party);
            f = w.Lead(f) ?? f;
            return f?.Besieging ?? f?.Id ?? party;
        }

        /// <summary>Has he set out to attack together with others (orders.attack-together): his present move goes at an enemy, and so does another lord's, near enough in time that they count each other?</summary>
        private static bool StrikesWithOthers(ToolInstance t, PartyRow me, World w)
        {
            if (t.Finished || !MoveNow(t, w, out Move m) || m.Verb != "engage" || m.Party == null || w.Party(m.Party) == null) return false;
            string at = GoesAt(w, m.Party);
            double mine = double.NaN, window = w.Holding(at) != null ? Library.HoursBehind.Default : Library.JoinHours.Default;
            foreach (ToolInstance o in InForceOf(w))
            {
                if (o.Id == t.Id || o.Left || o.Finished || o.ReliefOf != null || !MoveNow(o, w, out Move n) || n.Verb != "engage" || n.Party == null || GoesAt(w, n.Party) != at) continue;
                PartyRow r = w.Party(o.Order.Party);
                if (r == null || r.Attached) continue;
                if (double.IsNaN(mine)) mine = w.HoursFor(me, m.Party);
                if (Math.Abs(w.HoursFor(r, m.Party) - mine) <= window + 1e-6) return true;
            }
            return false;
        }

        /// <summary>
        /// The strength of the enemies a sheltering lord hides from, beyond those the fight counts anyway (orders.at-worst): what could reach him, looked at as when he may come out (half as far ahead
        /// again). 0 for a lord in no shelter. Doctrine run day 43: Legolas was sheltering in Lasgalor from Lorgath and 5 more (22,322 against his 554) when he was sent to a fight.
        /// </summary>
        private static double HidesFrom(ToolInstance t, PartyRow me, World w, Fray f)
        {
            if (t.Shelter == null && ShelteredIn(t, w) == null) return 0;
            if (!ReferenceEquals(_hidesOf, w) || _hides == null) { _hidesOf = w; _hides = new Dictionary<int, List<PartyRow>>(); }
            if (!_hides.TryGetValue(t.Id, out List<PartyRow> from))
            {
                double reach = DangerHours(t, me, w, out double floor);
                if (!double.IsNaN(t.ShelterReach)) reach = t.ShelterReach;
                if (!double.IsNaN(t.ShelterFloor)) floor = t.ShelterFloor;
                _hides[t.Id] = from = w.DangerWithin(me.Id, reach * 1.5, floor * 1.5, JoinHoursOf(t), e => false);
            }
            return from.Where(e => !f.Foes.Contains(e.Id) && !f.Foes.Contains(w.Lead(e)?.Id ?? "")).Sum(World.StrengthOf);
        }

        // whom each sheltering lord hides from, looked up once for an hour's world
        [ThreadStatic] private static World _hidesOf;
        [ThreadStatic] private static Dictionary<int, List<PartyRow>> _hides;

        // ---------- our side in a fight in the open, and by a lord in danger (orders.our-side, guard.side, orders.one-fight) ----------

        /// <summary>An attack of ours under way in the open: the lords going at one enemy, with those who ride with them, and who would be sent to help them.</summary>
        private sealed class Attack : Fray
        {
            public readonly List<Helper> Goers = new List<Helper>();
        }

        /// <summary>
        /// Lords in danger as one fight: those whom the same enemies threaten and who could be beside each other in time stand in one place, so they count each other, and whoever is sent to one of
        /// them counts for all; so do those who go at one of these very enemies now and could be there in time. Members: each with those who ride with him.
        /// </summary>
        private sealed class Stand : Fray
        {
            public readonly List<Helper> Members = new List<Helper>(), Goers = new List<Helper>();
            /// <summary>Its lord goes at another enemy now, so he stands with nobody (his place is that attack).</summary>
            public bool Alone;
            /// <summary>Everyone who counts there, once they are together the stronger.</summary>
            public IEnumerable<Helper> All => Members.Concat(Goers).Concat(Sent);
        }

        /// <summary>
        /// Where our lords would ride to help beyond the battles fought now, each in one place only: at the attacks under way (by the enemy they go at), then beside the lords in danger (by their
        /// orders' ids), and who is left for an attack that is only weighed. Once a world.
        /// </summary>
        private sealed class Reserves
        {
            public readonly Dictionary<string, Attack> Attacks = new Dictionary<string, Attack>(StringComparer.Ordinal);
            public readonly Dictionary<int, Stand> Dangers = new Dictionary<int, Stand>();
            public List<KeyValuePair<ToolInstance, PartyRow>> Rest = new List<KeyValuePair<ToolInstance, PartyRow>>();
        }

        [ThreadStatic] private static World _reservesFor;
        [ThreadStatic] private static Reserves _reserves;

        private static Reserves ReservesOf(World w)
        {
            if (ReferenceEquals(_reservesFor, w) && _reserves != null) return _reserves;
            var all = new Reserves();
            List<ReliefPlan> plans = ReliefPlans(w);
            var sent = new HashSet<int>(plans.SelectMany(p => p.Riders.Keys));
            List<ToolInstance> held = InForceOf(w).Where(x => !x.Left).ToList();
            List<KeyValuePair<ToolInstance, PartyRow>> rows = held.Select(x => new KeyValuePair<ToolInstance, PartyRow>(x, w.Party(x.Order.Party))).Where(kv => kv.Value != null).ToList();
            foreach (KeyValuePair<ToolInstance, PartyRow> kv in rows)
            {
                PartyRow r = kv.Value;
                if (kv.Key.Finished || kv.Key.ReliefOf != null || r.Attached || r.InBattle || !MoveNow(kv.Key, w, out Move m) || m.Verb != "engage") continue;
                PartyRow foe = w.Party(m.Party);
                foe = w.Lead(foe) ?? foe;
                if (foe == null || w.InPerson(foe.Id) || AtFriendlySiege(w, foe) || OursAgainst(w, foe) != null) continue;
                if (!all.Attacks.TryGetValue(foe.Id, out Attack a)) all.Attacks[foe.Id] = a = new Attack();
                a.Goers.Add(new Helper { Order = kv.Key, Row = r, Hours = w.HoursFor(r, foe.Id) });
            }
            // a lord of ours whom the game itself leads at that enemy goes at him too: our ruler, my own party, a vassal without an order (guard.ruler)
            var ordered = new HashSet<string>(rows.Select(kv => kv.Value.Id), StringComparer.Ordinal);
            foreach (PartyRow r in w.S.Parties)
            {
                if (r.Kind != "lord" || !w.Own(r) || r.Attached || r.InBattle || r.Doing != "EngageParty" || r.TargetParty == null || ordered.Contains(r.Id)) continue;
                PartyRow foe = w.Party(r.TargetParty);
                foe = w.Lead(foe) ?? foe;
                if (foe == null || !(w.HostileFaction(foe.Faction) || foe.Kind == "bandit") || w.InPerson(foe.Id) || AtFriendlySiege(w, foe) || OursAgainst(w, foe) != null) continue;
                if (!all.Attacks.TryGetValue(foe.Id, out Attack a)) all.Attacks[foe.Id] = a = new Attack();
                a.Goers.Add(new Helper { Row = r, Hours = w.HoursFor(r, foe.Id) });
            }
            foreach (Attack a in all.Attacks.Values)
                foreach (Helper g in a.Goers.ToList())
                    foreach (KeyValuePair<ToolInstance, PartyRow> kv in rows)
                        if (!kv.Value.Attached && !a.Goers.Any(x => x.Row.Id == kv.Value.Id) && w.MarchesWith(kv.Value, g.Row)) a.Goers.Add(new Helper { Order = kv.Key, Row = kv.Value, Hours = Math.Max(g.Hours, w.HoursTo(kv.Value, g.Row.X, g.Row.Y)) });
            var busy = new HashSet<string>(all.Attacks.Values.SelectMany(a => a.Goers).Select(g => g.Row.Id), StringComparer.Ordinal);
            all.Rest = rows.Where(kv => !sent.Contains(kv.Key.Id) && !busy.Contains(kv.Value.Id) && CanHelp(kv.Key, kv.Value, w)).ToList();
            // known from here on: what follows asks for the danger to each lord, which asks for nobody's side
            _reservesFor = w;
            _reserves = all;
            foreach (KeyValuePair<string, Attack> kv in all.Attacks)
            {
                PartyRow foe = w.Party(kv.Key);
                double first = kv.Value.Goers.Min(g => g.Hours), side = kv.Value.Goers.Sum(g => g.Strength);
                InTheOpen(w, kv.Value, foe, Library.JoinHours.Default, first, side);
            }
            ShareRest(w, all, all.Attacks.Where(kv => w.Party(kv.Key)?.Besieging == null).Select(kv => (Fray)kv.Value).ToList());
            var stands = new List<Stand>();
            foreach (KeyValuePair<ToolInstance, PartyRow> kv in rows)
            {
                PartyRow r = kv.Value;
                double bar = DangerBar(kv.Key);
                if (bar <= 0 || sent.Contains(kv.Key.Id) || r.Kind != "lord" || r.Attached || r.InBattle || r.Raiding != null || r.Besieging != null || StaysWhatever(kv.Key)) continue;
                List<PartyRow> danger = DangerTo(kv.Key, r, w, 1);
                if (danger.Count == 0 || danger.Any(e => w.InPerson(e.Id))) continue;
                List<PartyRow> riders = Riders(w, r);
                double alone = World.StrengthOf(r) + riders.Sum(World.StrengthOf);
                if (danger.Sum(World.StrengthOf) < bar * Math.Max(1, alone)) continue;
                var s = new Stand();
                Beset(w, s, r, danger, alone);
                s.Members.Add(new Helper { Order = kv.Key, Row = r });
                s.Members.AddRange(riders.Select(x => new Helper { Order = ForParty(x.Id), Row = x }));
                // one who goes at another enemy now has his place there: he counts beside nobody else
                s.Alone = busy.Contains(r.Id);
                // the same enemies threaten another one he could stand beside in time, or who could stand beside him: one fight
                foreach (Stand o in stands.Where(o => !s.Alone && !o.Alone && o.Foes.Overlaps(s.Foes) && (o.Members.Any(m => Within(w, m.Row, s)) || Within(w, r, o))).ToList())
                {
                    stands.Remove(o);
                    foreach (Helper m in o.Members) if (!s.Members.Any(x => x.Row.Id == m.Row.Id)) s.Members.Add(m);
                    s.Foes.UnionWith(o.Foes);
                    s.By = Math.Max(s.By, o.By);
                }
                stands.Add(s);
            }
            foreach (Stand s in stands)
            {
                foreach (Helper g in all.Attacks.Where(kv => s.Foes.Contains(kv.Key)).SelectMany(kv => kv.Value.Goers.Concat(kv.Value.Sent)))
                    if (!s.All.Any(x => x.Row.Id == g.Row.Id) && Within(w, g.Row, s)) s.Goers.Add(g);
                s.Ours = s.Members.Concat(s.Goers).Sum(m => m.Strength);
                s.Theirs = s.Foes.Select(w.Party).Where(e => e != null).Sum(World.StrengthOf);
                foreach (Helper m in s.Members) if (m.Order != null) all.Dangers[m.Order.Id] = s;
            }
            var beset = new HashSet<string>(stands.SelectMany(s => s.Members).Select(m => m.Row.Id), StringComparer.Ordinal);
            all.Rest = all.Rest.Where(kv => !beset.Contains(kv.Value.Id)).ToList();
            ShareRest(w, all, stands.Cast<Fray>().ToList());
            return all;
        }

        private static bool Within(World w, PartyRow r, Fray f) => w.CanReachWithin(w.SeenOf(r), f.X, f.Y, f.By, out _);

        /// <summary>Those left over shared among these fights, and taken off the rest when they are sent.</summary>
        private static void ShareRest(World w, Reserves all, List<Fray> frays)
        {
            if (frays.Count == 0 || all.Rest.Count == 0) { foreach (Fray f in frays) Send(w, f, new List<Helper>()); return; }
            // a fight that all of them together could not win, even straight at their fastest, needs nobody's way looked up
            List<Fray> open = frays.Where(f => f.Ours + all.Rest.Where(kv => w.MightReach(w.SeenOf(kv.Value), f.X, f.Y, f.By)).Sum(kv => World.StrengthOf(kv.Value)) > f.Theirs).ToList();
            var offers = new List<Offer>();
            foreach (KeyValuePair<ToolInstance, PartyRow> kv in all.Rest)
            {
                var near = open.Select(f => new KeyValuePair<Fray, Helper>(f, HelperFor(w, kv, f))).Where(x => x.Value != null).OrderBy(x => x.Value.Hours).ToList();
                if (near.Count > 0) offers.Add(new Offer { Frays = near });
            }
            Share(frays, offers, (f, could) => Send(w, f, could));
            var gone = new HashSet<int>(frays.SelectMany(f => f.Sent).Select(h => h.Order.Id));
            all.Rest = all.Rest.Where(kv => !gone.Contains(kv.Key.Id)).ToList();
        }

        private static Helper HelperFor(World w, KeyValuePair<ToolInstance, PartyRow> kv, Fray f)
            => w.CanReachWithin(w.SeenOf(kv.Value), f.X, f.Y, f.By, out Common.MarchTime m) ? new Helper { Order = kv.Key, Row = kv.Value, Hours = m.Hours, Hidden = HidesFrom(kv.Key, kv.Value, w, f) } : null;

        /// <summary>
        /// Who would be sent to a fight that nobody is taken away for: one only weighed. Those left over, and those who stand or would come against the very enemy it is with (foe): that is one place.
        /// </summary>
        private static List<Helper> WouldBeSent(World w, Fray f, ICollection<string> counted, string foe = null)
        {
            Reserves all = ReservesOf(w);
            IEnumerable<KeyValuePair<ToolInstance, PartyRow>> could = all.Rest;
            if (foe != null)
                could = could.Concat(all.Dangers.Values.Distinct().Where(s => !s.Alone && s.Foes.Contains(foe)).SelectMany(s => s.Members.Concat(s.Sent)).Where(h => h.Order != null && CanHelp(h.Order, h.Row, w))
                                        .Select(h => new KeyValuePair<ToolInstance, PartyRow>(h.Order, h.Row)));
            Send(w, f, could.Where(kv => !counted.Contains(kv.Value.Id)).Select(kv => HelperFor(w, kv, f)).Where(h => h != null).ToList());
            return f.Sent;
        }

        /// <summary>Those who ride with a lord (orders.our-side): under our order to follow him or to join his army, or marching to it by the game's own call.</summary>
        private static List<PartyRow> Riders(World w, PartyRow me)
            => w.S.Parties.Where(r => r.Kind == "lord" && !r.Attached && r.Id != me.Id && w.Own(r) && !r.InBattle && w.MarchesWith(r, me)
                                      && ((r.InSettlement != null && r.InSettlement == me.InSettlement) || (r.InSettlement == null && w.CanReachWithin(w.SeenOf(r), me.X, me.Y, Library.JoinHours.Default, out _)))).ToList();

        /// <summary>A lord in danger as a fight where he stands: it begins when the first of the danger could be at him, and one sent to him must be there with time to spare before it should end.</summary>
        private static void Beset(World w, Fray f, PartyRow me, List<PartyRow> danger, double side)
        {
            double theirs = danger.Sum(World.StrengthOf), first = danger.Min(e => w.CanReachWithin(w.SeenOf(e), me.X, me.Y, 24, out Common.MarchTime m) ? m.Hours : 24), hours = Scope.BattleHours(theirs, side);
            f.X = me.X;
            f.Y = me.Y;
            f.Ours = side;
            f.Theirs = theirs;
            f.By = first + hours - Library.ReliefSpare(hours);
            f.Foes.UnionWith(danger.Select(e => e.Id));
        }

        /// <summary>An attack in the open as a fight: it begins when the first of ours is there (first), against the enemies who could be in it by its middle or its end, the worse.</summary>
        private static void InTheOpen(World w, Fray f, PartyRow foe, double join, double first, double side)
        {
            double hours = Scope.BattleHours(TheirSide(w, foe, join, first, first), side);
            f.X = foe.X;
            f.Y = foe.Y;
            f.Ours = side;
            f.Theirs = Math.Max(TheirSide(w, foe, join, first, first + hours / 2), TheirSide(w, foe, join, first, first + hours));
            f.By = first + hours - Library.ReliefSpare(hours);
            f.Foes.Add(foe.Id);
            if (foe.Kind != "bandit" && foe.Kind != "hideout") f.Foes.UnionWith(w.Company(foe.Id, join).Select(e => e.Id));
        }

        /// <summary>
        /// Their side in a fight in the open by an hour of it (orders.their-side): the enemy fought and every enemy lord or army who could reach him within join hours; close to the place he heads for,
        /// those due there by then instead, if they are stronger. A band's fight draws only the bands that could reach it while it lasts (orders.bandit-fight).
        /// </summary>
        private static double TheirSide(World w, PartyRow foe, double join, double begins, double by)
        {
            if (foe.Kind == "bandit" || foe.Kind == "hideout") return (w.KnownStrength(foe.Id) ?? World.StrengthOf(foe)) + w.BandsReaching(foe.Id, Math.Max(0, by - begins));
            string to = w.TowardOf(foe.Id);
            double due = to != null && w.Distance(foe.Id, to) <= 3 ? w.ReliefWithin(to, by, 5) : 0;
            return Math.Max(w.CompanyStrength(foe.Id, join), due);
        }

        /// <summary>Does this enemy besiege a place of ours or an ally's? A fight at a siege camp counts nobody beforehand who would only ride to help (orders.helps-at-camps).</summary>
        private static bool AtFriendlySiege(World w, PartyRow foe) => foe.Besieging != null && w.Holding(foe.Besieging) is SettlementRow s && (s.Faction == w.Realm || w.Ally(s.Faction));

        /// <summary>The battle in which our side or an ally's fights this enemy now (null: none).</summary>
        private static BattleRow OursAgainst(World w, PartyRow foe)
        {
            BattleRow b = w.BattleOf(foe.Id);
            bool? attacks = b == null ? null : World.SideIn(b, foe.Id) ?? World.SideIn(b, foe.ArmyLeader);
            if (attacks == null) return null;
            BattleSideRow us = attacks.Value ? b.Defenders : b.Attackers;
            return us.Faction != null && (us.Faction == w.Realm || w.Ally(us.Faction)) ? b : null;
        }

        /// <summary>
        /// Our side by a lord (guard.side): he, those who ride with him, the guards and harassers in the same shelter, and every other lord the rule for help would send him in time, against this
        /// danger; on a chase, our side in that fight. outside: as he would be out of the castle or town he is in.
        /// </summary>
        private static double SideBy(ToolInstance t, PartyRow me, World w, List<PartyRow> danger, List<PartyRow> with, bool outside = false)
        {
            // on a chase it is our side in that fight (guard.side)
            if (!outside && !t.Finished && t.ReliefOf == null && t.Sally == null && MoveNow(t, w, out Move m) && m.Verb == "engage" && w.Party(m.Party) is PartyRow prey && !w.InPerson(prey.Id)
                && (w.Lead(prey) ?? prey).Besieging == null) return new Scope(t, w).SideAt((w.Lead(prey) ?? prey).Id, with);
            // the lords of a camp of ours count beside one who stands in it; one still on his way there has them only as the rule for help would send them
            foreach (PartyRow r in w.Friends(me, me.X, me.Y, JoinHoursOf(t), me.Besieging, null, outside)) with.Add(r);
            // riding at a siege camp: those who go at the same camp and would be there within Library.HoursBehind of him
            if (!outside && !t.Finished && t.ReliefOf == null && MoveNow(t, w, out Move at) && at.Verb == "engage" && at.Party != null && w.Holding(GoesAt(w, at.Party)) is SettlementRow camp)
            {
                double mine = w.HoursFor(me, at.Party);
                foreach (ToolInstance o in InForceOf(w))
                    if (o.Id != t.Id && !o.Left && !o.Finished && o.ReliefOf == null && MoveNow(o, w, out Move n) && n.Verb == "engage" && n.Party != null && GoesAt(w, n.Party) == camp.Id && w.Party(o.Order.Party) is PartyRow r
                        && !r.Attached && !with.Any(x => x.Id == r.Id) && Math.Abs(w.HoursFor(r, at.Party) - mine) <= Library.HoursBehind.Default) with.Add(r);
            }
            double side = World.StrengthOf(me) + with.Sum(World.StrengthOf);
            if (danger == null || danger.Count == 0) return side;
            var counted = new HashSet<string>(with.Select(r => (w.Lead(r) ?? r).Id), StringComparer.Ordinal) { me.Id };
            IEnumerable<Helper> come;
            if (ReservesOf(w).Dangers.TryGetValue(t.Id, out Stand known)) come = known.Wins ? known.All : Enumerable.Empty<Helper>();
            else
            {
                var f = new Fray();
                Beset(w, f, me, danger, side);
                come = WouldBeSent(w, f, counted);
            }
            foreach (Helper h in come)
                if (counted.Add(h.Row.Id)) { with.Add(h.Row); side += h.Strength; }
            return side;
        }

        /// <summary>How many times our side by him the danger must be before a lord shelters: a guard's or harasser's shelter_at, else caution (0: never).</summary>
        private static double DangerBar(ToolInstance t)
            => GuardOrHarass(t) && t.Settings.TryGetValue("shelter_at", out double at) ? (t.Def.OwnShelter && t.Settings.TryGetValue("caution", out double own) && own > 0 ? Math.Min(at, own) : at) : t.Def.Safety && t.Settings.TryGetValue("caution", out double c) ? c : 0;

        /// <summary>
        /// The danger to a lord (guard.danger): the enemy lords and armies who could reach him before he is behind walls with those who could join them, or the strongest such band with those who could
        /// join it, whichever is worse, never their sum; the enemy his order has chosen to fight is left out (Chosen). ahead: how much farther ahead than usual he looks.
        /// </summary>
        private static List<PartyRow> DangerTo(ToolInstance t, PartyRow me, World w, double ahead)
        {
            double reach = DangerHours(t, me, w, out double floor);
            // a guard looks as far as his own order says (hs), each enemy at its own pace, and has no distance within which everything counts
            if (GuardOrHarass(t) && t.Memory.TryGetValue("hs", out object hs) && Expr.Number(hs) > 0) { reach = Expr.Number(hs); floor = 0; }
            return w.DangerWithin(me.Id, reach * ahead, floor * ahead, JoinHoursOf(t), Chosen(t, me, w, new Scope(t, w)));
        }

        /// <summary>
        /// The enemies whose danger to him is his order's own business (orders.target-danger): the one he goes at, or whom his order's step waits to strike (StepFoes), those who ride with that one, and
        /// everybody who counts on their side in that fight. They work through the order's own bar for turning back, never through the rule for shelter. The enemy a shadow trails counts only when it
        /// comes at him, or when another enemy could be at him so soon that the trailed one could join that fight (shadow.turns-on-him).
        /// </summary>
        private static Func<PartyRow, bool> Chosen(ToolInstance t, PartyRow me, World w, Scope scope)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            BattleRow ride = null;
            string camp = null;
            // the player, for one whose army has retreated from him, is no business of his order's meanwhile but a danger like any other enemy (Dec 30, battle-retreat.goes-away)
            bool trails = MoveNow(t, out Move m) && m.Verb == "shadow" && w.Party(m.Party) is PartyRow p && w.HostileFaction(p.Faction) && !RestsFrom(t, w, m.Party);
            foreach (string foe in StepFoes(t, scope, w))
            {
                if ((trails && foe == m.Party) || RestsFrom(t, w, foe)) continue;
                set.UnionWith(scope.InFight(foe));
                PartyRow f = w.Party(foe);
                f = w.Lead(f) ?? f;
                if (f == null) continue;
                camp = camp ?? f.Besieging;
                ride = ride ?? OursAgainst(w, f);
            }
            bool Spared(PartyRow e) => set.Contains(e.Id) || set.Contains(w.HeadOf(e)?.Id ?? "") || (camp != null && e.Besieging == camp)
                                       || (ride != null && (World.SideIn(ride, e.Id) != null || World.SideIn(ride, w.Lead(e)?.Id) != null));
            if (!trails) return Spared;
            string trailed = (w.HeadOf(w.Party(m.Party)) ?? w.Party(m.Party)).Id;
            bool Trailed(PartyRow e) => e.Id == m.Party || e.Id == trailed || w.HeadOf(e)?.Id == trailed;
            bool Comes(PartyRow e) => e.Doing == "EngageParty" && e.TargetParty == me.Id;
            double reach = DangerHours(t, me, w, out double floor);
            bool others = w.DangerWithin(me.Id, reach, floor, 0, e => Trailed(e) || Spared(e)).Count > 0;
            return e => Spared(e) || (Trailed(e) && !others && !Comes(e));
        }
        // ontology:end any-order

        /// <summary>
        /// A fight's hours left by its clock, at most Library.MaxReliefHours (also when it would not end within the clock's five days): as
        /// measured once it has run two rounds, else by the rules at middling morale; joiners (side, men, the hour each arrives) run in.
        /// </summary>
        private static double EndsIn(BattleRow b, World w, bool ownAttackers, List<Tuple<bool, int, double>> joiners) => Clock(b, w, ownAttackers, joiners, Library.MaxReliefHours);

        /// <summary>The battle clock's hours left, at most cap (also when it would not end within its five days); own: whose morale the realm sees (null: neither side's).</summary>
        private static double Clock(BattleRow b, World w, bool? own, List<Tuple<bool, int, double>> joiners, double cap)
        {
            double ends;
            // module 0.27.9: the battle alone is run once for the hour's view, whoever asks (World.BattleEnds)
            if (joiners != null || !w.BattleEnds.TryGetValue((b, own), out ends))
            {
                System.Threading.Interlocked.Increment(ref _clockRuns);
                // Dec 7 (KNOWN-FAULTS 13): by the rules, the realm's own side at the morale it sees, the other at the morale taken for its kind (Forecast.UnseenMoraleOf)
                Forecast.BattleClock c = Forecast.Measured(b, w.Hours, own, joiners, double.NaN, w.Seer())
                                         ?? Forecast.Battle(b, w.Hours, joiners, own == true ? (float?)null : Forecast.UnseenMoraleOf(b.Attackers), own == false ? (float?)null : Forecast.UnseenMoraleOf(b.Defenders), double.NaN,
                                                            own == true ? Common.Massing.Defenders : own == false ? Common.Massing.Attackers : Common.Massing.None, w.Seer());
                ends = c.EndsAt;
                if (joiners == null) w.BattleEnds[(b, own)] = ends;
            }
            return double.IsNaN(ends) ? cap : Math.Min(cap, ends - w.Hours);
        }

        /// <summary>
        /// The fight run ahead with these riders (Dec 7, KNOWN-FAULTS 38 and 13), by the relief rule's clock with every rider of ours and every enemy joiner coming in at
        /// the hour each could arrive (the enemy's the worse of two ways, as the clock takes them): who wins (none when it would not end within the clock's five days),
        /// and when it ends.
        /// </summary>
        private static Forecast.BattleClock RidersRun(BattleRow b, World w, bool ownAttackers, List<PartyRow> joiners, List<Tuple<ToolInstance, PartyRow, double>> riders)
        {
            var come = new List<Tuple<bool, int, double>>();
            foreach (PartyRow e in joiners) come.Add(Tuple.Create(!ownAttackers, World.MenOf(e), w.Hours + w.HoursTo(e, b.X, b.Y)));
            foreach (Tuple<ToolInstance, PartyRow, double> r in riders) come.Add(Tuple.Create(ownAttackers, World.MenOf(r.Item2), w.Hours + r.Item3));
            Forecast.BattleClock c = Forecast.Measured(b, w.Hours, ownAttackers, come, double.NaN, w.Seer())
                                     ?? Forecast.Battle(b, w.Hours, come, ownAttackers ? (float?)null : Forecast.UnseenMoraleOf(b.Attackers), ownAttackers ? Forecast.UnseenMoraleOf(b.Defenders) : (float?)null, double.NaN,
                                                        ownAttackers ? Common.Massing.Defenders : Common.Massing.Attackers, w.Seer());
            return c;
        }

        private static long _clockRuns;

        /// <summary>How many battle clocks the orders' rules have run (module 0.27.9: the smoke test checks the hour's cache).</summary>
        internal static long ClockRuns => System.Threading.Interlocked.Read(ref _clockRuns);

        /// <summary>The longest battle_hours_left says: the battle clock's own horizon, five days.</summary>
        public const double MostHoursLeft = 120;

        /// <summary>
        /// The hours a fight should still last (0.19, the language's battle_hours_left), by the relief rule's clock: as measured once it has run two rounds, else by
        /// the game's battle rules at middling morale; run again with the enemies of the realm in view (and bands of the enemy's own kind) who could join it within
        /// those hours coming in as each would arrive, the shorter used; at most MostHoursLeft. A raid whose defenders are down: the hours until the village is
        /// looted. A fight of the human player's: 0, since it is fought on the spot with the clock standing still, and nobody arrives later.
        /// </summary>
        /// <summary>
        /// A battle's hours left fought out alone, with no one joining (0.21.0: when a party in it could start a march, for the march clock; counting joiners
        /// there would ask the clock about them in turn).
        /// </summary>
        internal static double HoursLeftAlone(BattleRow b, World w)
        {
            if (b == null) return double.NaN;
            if (w.S.PlayerParty != null && (b.Attackers.Parties.Contains(w.S.PlayerParty) || b.Defenders.Parties.Contains(w.S.PlayerParty))) return 0;
            if (b.Kind == "raid" && b.Defenders.Healthy <= 0 && w.Holding(b.Settlement) is SettlementRow village)
            {
                double loot = Forecast.RaidHoursLeft(village, w.Hours, b.Attackers.Healthy, out _, out _);
                return double.IsNaN(loot) ? double.NaN : Math.Min(MostHoursLeft, loot);
            }
            bool Friendly(BattleSideRow side) => side.Faction != null && (side.Faction == w.Realm || w.Ally(side.Faction));
            bool att = Friendly(b.Attackers), def = Friendly(b.Defenders);
            return Clock(b, w, att == def ? (bool?)null : att, null, MostHoursLeft);
        }

        internal static double HoursLeft(BattleRow b, World w)
        {
            if (b == null) return double.NaN;
            // module 0.27.9: once for the hour's view, whichever order asks (World.BattleLeft)
            if (w.BattleLeft.TryGetValue(b, out double kept)) return kept;
            double left = HoursLeftWorked(b, w);
            w.BattleLeft[b] = left;
            return left;
        }

        private static double HoursLeftWorked(BattleRow b, World w)
        {
            if (w.S.PlayerParty != null && (b.Attackers.Parties.Contains(w.S.PlayerParty) || b.Defenders.Parties.Contains(w.S.PlayerParty))) return 0;
            if (b.Kind == "raid" && b.Defenders.Healthy <= 0 && w.Holding(b.Settlement) is SettlementRow village)
            {
                double loot = Forecast.RaidHoursLeft(village, w.Hours, b.Attackers.Healthy, out _, out _);
                return double.IsNaN(loot) ? double.NaN : Math.Min(MostHoursLeft, loot);
            }
            bool Friendly(BattleSideRow side) => side.Faction != null && (side.Faction == w.Realm || w.Ally(side.Faction));
            bool att = Friendly(b.Attackers), def = Friendly(b.Defenders);
            bool? own = att == def ? (bool?)null : att;
            double alone = Clock(b, w, own, null, MostHoursLeft);
            if (own == null || alone < 0.5) return alone;
            BattleSideRow theirs = own.Value ? b.Defenders : b.Attackers;
            if (!w.HostileFaction(theirs.Faction)) return alone;
            var inIt = new HashSet<string>(b.Attackers.Parties.Concat(b.Defenders.Parties));
            List<PartyRow> joiners = w.Joiners(b.X, b.Y, alone).Concat(w.BandsOf(theirs.Faction, b.X, b.Y, alone)).Where(e => !inIt.Contains(e.Id)).ToList();
            return joiners.Count == 0 ? alone : Math.Min(alone, Clock(b, w, own, joiners.Select(e => Tuple.Create(!own.Value, World.MenOf(e), w.Hours + w.HoursTo(e, b.X, b.Y))).ToList(), MostHoursLeft));
        }

        // ontology:begin any-order
        // the sieges of ours given up for a fight already told of: realm, place and battle (one message for a siege, not one for each of its lords)
        private static readonly HashSet<string> EmptiedTold = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// The rule for help (orders.helps): a lord whom it sends to a fight (ReliefPlans) rides there with all haste, striking the enemy side's leader, whatever his order and sheltering or not.
        /// In the fight, the game fights it and the order waits. Once the fight is over or out of his reach the order goes on; so it does when the odds pass his order's help_back_at, and the
        /// agent is told. When the whole siege camp he stood in went, that siege is given up, and he goes on guard afterwards (orders.help-from-camp).
        /// </summary>
        private static bool Relief(ToolInstance t, PartyRow me, World w, Scope scope)
        {
            if (t.ReliefOf != null && me.InBattle) return true;
            List<ReliefPlan> plans = ReliefPlans(w);
            ReliefPlan best = plans.FirstOrDefault(p => p.Riders.ContainsKey(t.Id));
            if (best == null)
            {
                if (t.ReliefOf == null)
                {
                    ReliefPlan left = me.Besieging == null || t.Finished || HarassesOn(t) ? null : plans.FirstOrDefault(p => p.Emptied.Contains(me.Besieging));
                    if (left == null) return false;
                    GoOnGuard(t, w, "The siege of " + w.Name(me.Besieging) + " is given up for the fight against " + w.Name(left.Enemy) + ", which " + (t.Order.LordName ?? t.Order.Lord) + " cannot reach in time." + SkippedNext(t, true));
                    return true;
                }
                string was = t.ReliefOf, foe = t.ReliefTarget;
                ReliefPlan fight = plans.FirstOrDefault(p => p.Battle.Key == was);
                bool over = w.S.Battles == null || !w.S.Battles.Any(b => b.Key == was), back = fight != null && fight.Back.Contains(t.Id);
                t.ReliefOf = t.ReliefTarget = null;
                Log(t, "relieving", t.State, over ? "the fight is over" : back ? "the odds are past his help_back_at" : "the fight is out of his reach, or no longer one to ride to");
                if (!t.Tried) Diag.Event("tool", "relief over", new { id = t.Id, lord = t.Order.Lord, battle = was, over, back });
                string turns = !back ? "" : t.Order.LordName + " turns back from helping " + w.Name(fight.Friend.Id) + " against " + w.Name(foe) + ": the enemies in it and those who could join it are now "
                                            + Math.Round(100 * fight.Theirs / Math.Max(1, fight.With)) + "% of your side there (" + Text.N((int)fight.Theirs) + " against " + Text.N((int)fight.With)
                                            + "), and his order turns him back above " + Math.Round(100 * (t.Settings.TryGetValue("help_back_at", out double hb) ? hb : Library.HelpBack.Default)) + "% (help_back_at).";
                if (t.SiegeLeft)
                {
                    AfterSiege(t, w, plans, was, back ? turns : null);
                    return true;
                }
                if (back) Poke(t, turns + " His order goes on.", w);
                Resume(t, scope, w);
                return false;
            }
            double hours = best.Riders[t.Id];
            bool first = t.ReliefOf != best.Battle.Key;
            t.Shelter = t.ShelterFrom = t.SupplyAt = t.Sally = null;
            t.Running = false;
            t.ShelterReach = t.ShelterFloor = t.SupplyBest = t.SupplyBestAt = double.NaN;
            t.FoodBought = t.FoodStartItems = t.FoodStartDays = -1;
            t.ReliefOf = best.Battle.Key;
            if (first || t.ReliefTarget != best.Enemy || !(t.HasCurrent && t.Current.Verb == "engage" && t.Current.Party == best.Enemy))
            {
                t.ReliefTarget = best.Enemy;
                t.Pending = new Move { Verb = "engage", Party = best.Enemy };
                t.HasPending = true;
            }
            if (me.Besieging != null) t.FromCamp = me.Besieging;
            if (!first) return true;
            string camp = me.Besieging != null && best.Emptied.Contains(me.Besieging) ? me.Besieging : null;
            if (camp != null && !HarassesOn(t)) t.SiegeLeft = true;   // and it stays given up when he is sent on to another fight
            if (t.Tried) return true;
            t.AsideSince = w.Hours;
            bool free = me.Besieging == null && FreeToRide(t);
            Diag.Count("tool:reliefs");
            Diag.Event("tool", "relief", new { id = t.Id, lord = t.Order.Lord, battle = best.Battle.Key, enemy = best.Enemy, hours = Math.Round(hours, 1), ends_in = Math.Round(best.EndsIn, 1), lasts = Math.Round(best.Lasts, 1),
                                               ours = Math.Round(best.With), theirs = Math.Round(best.Theirs), riders = best.Riders.Count, joiners = best.Joiners.Count,
                                               free = best.Free, busy = best.Busy, needed = best.Needed, free_to_ride = free, camp });
            string where = best.Battle.Settlement != null ? "at " + w.Name(best.Battle.Settlement) : FightPlace(Spots.Describe(w.S, best.Battle.X, best.Battle.Y));
            string sides = "your side there, with the " + best.Riders.Count + " of your lords riding to it, " + Text.N((int)best.With) + ", against " + Text.N((int)best.Theirs)
                           + (best.Joiners.Count > 0 ? " with the " + best.Joiners.Count + " enemy lords, armies or bands who could join it by then" : "");
            Log(t, t.State, "relieving", "a lord of ours fighting, and our side with every lord who can reach it before it ends outweighs the enemies there and those who could join it");
            if (camp != null)
            {
                if (EmptiedTold.Count > 200) EmptiedTold.Clear();
                if (!EmptiedTold.Add((w.Realm ?? "") + "|" + camp + "|" + best.Battle.Key)) return true;
                List<Helper> gone = best.Kept.Concat(best.Sent).Where(h => h.Row.Besieging == camp).ToList();
                Poke(t, "The siege of " + w.Name(camp) + " is given up: half of its camp or more is needed to help " + w.Name(best.Friend.Id) + ", fighting " + w.Name(best.Enemy) + " " + where + ", so all of it rides there: "
                        + string.Join(", ", gone.Select(h => w.Name(h.Row.Id))) + ", strength " + Text.N((int)gone.Sum(h => h.Strength)) + " (there in about " + Forecast.HoursText(hours) + "; the fight should last about "
                        + Forecast.HoursText(best.Lasts) + " more): " + sides + ". After the fight each of them goes on guard.", w);
                return true;
            }
            // why he goes (0.13.17): a lord with nothing pressing goes to a fight his side wins, to win it bigger; one from another order only to tip the balance
            // Dec 7 (KNOWN-FAULTS 13): the reason says the bar it is (ReliefWinBar times the enemy), not a forecast of the fight ("would not win alone" read as a loss)
            string bar = ToolDef.Num(Library.ReliefWinBar);
            string why = free
                ? (best.Needed ? "" : " Your lords in the fight are already at least " + bar + " times the enemy with those who could join it; he goes so they win it bigger, with fewer losses.")
                : " He leaves his order for it: your lords in the fight are under " + bar + " times the enemy with those who could join it" + (best.Busy > 1 ? ", and he is one of the " + best.Busy + " nearest lords sent from other orders to tip the balance" : "") + ".";
            Poke(t, t.Order.LordName + " rides with all haste to relieve " + w.Name(best.Friend.Id) + ", fighting " + w.Name(best.Enemy) + " " + where
                    + " (there in about " + Forecast.HoursText(hours) + "; the fight should last about " + Forecast.HoursText(best.Lasts) + " more" + (double.IsNaN(best.EndsWith) ? "" : " with the riders coming in") + "): "
                    + sides + "." + why + (me.Besieging != null ? " He comes back to the siege once the fight is over." : t.Finished ? " He comes back once the fight is over." : " The order resumes once the fight is over."), w);
            return true;
        }
        // ontology:end any-order

        // ---------- 0.25.0 (item 7): an enemy marching on a holding, counted only once it keeps to it ----------

        /// <summary>An enemy marching on a place counts once it has headed there this many hours running, and goes on counting this many hours after it stopped.</summary>
        public const double MarchOnHours = 2, MarchOffHours = 6;

        private sealed class Course
        {
            public string To;
            public double Since, Last;
            /// <summary>The last holding it marched on for MarchOnHours or more, and when it was last seen heading there (kept when it turns elsewhere).</summary>
            public string Marched;
            public double MarchedLast = double.NaN;
            /// <summary>Dec 24 (marched_anew): whether he counts for that holding only from his own siege of it, and since when he has headed for To without camping there (NaN: camped).</summary>
            public bool FromCamp;
            public double Fresh = double.NaN;
        }

        // what each realm has seen each enemy lord and army heading for, by realm and party, and the hour each realm's sightings were last noted (worker)
        private static readonly Dictionary<string, Course> Courses = new Dictionary<string, Course>(StringComparer.Ordinal);
        private static readonly Dictionary<string, double> CoursesNoted = new Dictionary<string, double>(StringComparer.Ordinal);

        /// <summary>
        /// Notes, once a realm's hour, where every enemy lord and army in its view is heading (World.TowardOf): a party seen heading for the same holding in hours
        /// next to each other keeps its course's start, else a new course begins.
        /// </summary>
        internal static void NoteCourses(World w)
        {
            string realm = w.Realm ?? "";
            if (CoursesNoted.TryGetValue(realm, out double noted) && Math.Abs(noted - w.Hours) < 1e-6) return;
            CoursesNoted[realm] = w.Hours;
            foreach (PartyRow e in w.Enemies)
            {
                string to = w.TowardOf(e.Id);
                if (to == null) continue;
                string key = realm + "|" + e.Id;
                if (Courses.TryGetValue(key, out Course c) && c.To == to && w.Hours - c.Last <= 1.5) c.Last = w.Hours;
                else Courses[key] = c = new Course { To = to, Since = w.Hours, Last = w.Hours, Marched = c?.Marched, MarchedLast = c?.MarchedLast ?? double.NaN, FromCamp = c?.FromCamp ?? false };
                bool camped = e.Besieging == to;
                if (camped) c.Fresh = double.NaN;
                else if (double.IsNaN(c.Fresh)) c.Fresh = w.Hours;
                if (c.Last - c.Since >= MarchOnHours - 1e-6) { c.Marched = c.To; c.MarchedLast = c.Last; c.FromCamp = camped || (c.FromCamp && c.Last - c.Fresh < MarchOnHours - 1e-6); }
            }
            if (Courses.Count > 5000)
                foreach (string k in Courses.Where(kv => w.Hours - kv.Value.Last > 24).Select(kv => kv.Key).ToList()) Courses.Remove(k);
        }

        /// <summary>
        /// The language's marched_on(h, r) (0.25.0, item 7; run 20261125-2341-C2: "An enemy marches on Baracharn ... rides in to fill its stores" fired 285 times on 64
        /// days, and Baracharn was besieged 7 times): of the enemy lords and armies within r of h that have been seen heading for h for MarchOnHours running, each counting on
        /// until MarchOffHours after it was last seen heading there, the strongest (since Dec 25, guard.marched-on: before, only the strongest army and the strongest lord near were looked
        /// at, so one busy elsewhere hid a weaker one who really came). Null when none.
        /// anew (marched_anew): without those who count there only from their own siege of h, under way or over, so a lord in garrison isn't driven out by the very enemy who has just lifted it.
        /// </summary>
        internal static string MarchedOn(World w, string h, double r, bool anew = false)
        {
            if (w.Holding(h) == null || double.IsNaN(r)) return null;
            NoteCourses(w);
            bool Marches(PartyRow e) => Courses.TryGetValue((w.Realm ?? "") + "|" + e.Id, out Course c) && c.Marched == h && w.Hours - c.MarchedLast <= MarchOffHours + 1e-6 && !(anew && c.FromCamp);
            return w.EnemiesNear(h, r).Where(Marches).OrderByDescending(World.StrengthOf).FirstOrDefault()?.Id;
        }

        // ---------- 0.17.3: an attack on the human player closes in and strikes together ----------

        /// <summary>
        /// How far from the human player's party the lords sent at him wait (map units: outside the ring of 3 a battle with him takes in), and the most
        /// hours a lord waits there once in position (Nov 8: they should close in and wait to strike together automatically). Within CloseKeep + 3 of him
        /// counts as in position.
        /// </summary>
        internal const double CloseKeep = 6, CloseHours = 4;

        // the realm and target each closing-in was last told of, so a dozen lords sent at him make one call-back, not twelve
        private static readonly Dictionary<string, double> CloseTold = new Dictionary<string, double>(StringComparer.Ordinal);

        /// <summary>The other lords of the realm holding our orders who are closing in on this target or striking it (0.17.3).</summary>
        private static List<KeyValuePair<ToolInstance, PartyRow>> PartnersAt(World w, ToolInstance t, string target)
        {
            var list = new List<KeyValuePair<ToolInstance, PartyRow>>();
            foreach (ToolInstance o in InForceOf(w))
            {
                if (o == t || o.Finished || o.Shelter != null || o.SupplyAt != null) continue;
                if (Rests(o, w) && !Rests(t, w)) continue;   // he keeps away from him, and this one doesn't
                bool aimed = o.CloseOn == target || o.Struck == target || (o.HasCurrent && o.Current.Verb == "engage" && o.Current.Party == target)
                             || (o.HasPending && o.Pending.Verb == "engage" && o.Pending.Party == target);
                if (!aimed) continue;
                PartyRow r = w.Party(o.Order.Party);
                if (r != null && !r.Attached) list.Add(new KeyValuePair<ToolInstance, PartyRow>(o, r));
            }
            return list;
        }

        private static bool InPosition(World w, PartyRow r, string target) { double d = w.Distance(r.Id, target); return !double.IsNaN(d) && d <= CloseKeep + 3; }

        private static bool CanClose(World w, PartyRow r, string target)
        {
            double d = w.Distance(r.Id, target);
            if (double.IsNaN(d)) return false;
            if (d <= CloseKeep + 3) return true;
            // 0.21.0: his march, by the clock, to the spot CloseKeep short of the target on the line between them
            if (!w.Locate(target, out float tx, out float ty, out _, out _)) return false;
            PartyRow lead = w.Lead(r) ?? r;
            double k = CloseKeep / d;
            float px = (float)(tx + (lead.X - tx) * k), py = (float)(ty + (lead.Y - ty) * k);
            Common.MarchTime m = w.MarchTo(w.SeenOf(r), px, py);
            return m.Reached && m.Hours <= CloseHours;
        }

        /// <summary>The strength of the lords sent at the human player who will strike with this one: in position, or able to be within CloseHours; those within the ring of him are counted with him already.</summary>
        internal static double PartnerStrength(World w, ToolInstance t, string target, PartyRow me)
        {
            double sum = 0;
            foreach (KeyValuePair<ToolInstance, PartyRow> p in PartnersAt(w, t, target))
            {
                double d = me != null ? w.Distance(me.Id, p.Value.Id) : double.NaN;
                if (!double.IsNaN(d) && d <= w.Ring) continue;
                if (CanClose(w, p.Value, target)) sum += World.StrengthOf(p.Value);
            }
            return sum;
        }

        /// <summary>
        /// An attack on the human player (0.17.3, Nov 8: Dol Guldur's lords attacked me in force, but only few of them could join the battle because they
        /// were not in the reinforcement radius in time; they should close in and wait to strike together automatically). His battles are fought on the
        /// spot, so lords who arrive one by one fight him one at a time. A state whose move attacks his party (or the army he leads) instead closes in to
        /// CloseKeep of him and waits there; it strikes once its lord is in position and the lords sent at him in position are four fifths of those who
        /// could be within CloseHours, or one of them in position strikes, or he comes within the ring, or CloseHours have passed in position. Once struck,
        /// it keeps striking. Any order's attack, ours or an agent's own.
        /// </summary>
        private static void CloseIn(ToolInstance t, PartyRow me, World w, Scope scope)
        {
            if (me.InBattle) return;
            if (!t.Def.States.TryGetValue(t.State, out StateDef st) || st.Do?.Verb != "engage") { t.CloseOn = t.Struck = null; return; }
            Move m = Resolve(t, st.Do, scope, w);
            if (m.Verb != "engage" || !w.InPerson(m.Party)) { if (t.CloseOn != null) { t.Pending = m; t.HasPending = true; } t.CloseOn = t.Struck = null; return; }
            if (RestsFrom(t, w, m.Party))
            {
                // his army has retreated from him: he doesn't close in either, and begins with that anew when the time is up
                t.CloseOn = t.Struck = null;
                t.CloseSince = double.NaN;
                t.Pending = m;
                t.HasPending = true;
                return;
            }
            string target = m.Party;
            if (t.Struck == target) { if (!(t.HasCurrent && t.Current.Same(m))) { t.Pending = m; t.HasPending = true; } return; }
            if (t.CloseOn != target) { t.CloseOn = target; t.CloseSince = double.NaN; }
            List<KeyValuePair<ToolInstance, PartyRow>> partners = PartnersAt(w, t, target);
            bool mineIn = InPosition(w, me, target);
            if (mineIn && double.IsNaN(t.CloseSince)) t.CloseSince = w.Hours;
            double total = World.StrengthOf(me), there = mineIn ? World.StrengthOf(me) : 0;
            bool anyStruck = false;
            foreach (KeyValuePair<ToolInstance, PartyRow> p in partners)
            {
                bool inPos = InPosition(w, p.Value, target);
                if (inPos || CanClose(w, p.Value, target)) total += World.StrengthOf(p.Value);
                if (inPos) there += World.StrengthOf(p.Value);
                if (inPos && p.Key.Struck == target) anyStruck = true;
            }
            double gap = w.Distance(me.Id, target);
            // never in the hour the order came (the other lords of the same answer hold theirs only from the next), unless he is upon us
            bool contact = !double.IsNaN(gap) && gap <= w.Ring + 0.5;
            bool ready = contact || (mineIn && w.Hours - t.Started >= 1 && (anyStruck || there >= 0.8 * total || w.Hours - t.CloseSince >= CloseHours));
            string key = (w.Realm ?? "") + "|" + target;
            string who = w.Name(target);
            if (ready)
            {
                t.Struck = target;
                t.Pending = m;
                t.HasPending = true;
                Log(t, t.State, t.State, "strikes the human player together");
                if (!CloseTold.TryGetValue(key + "|strike", out double toldS) || w.Hours - toldS > 12)
                {
                    CloseTold[key + "|strike"] = w.Hours;
                    int count = 1 + partners.Count(p => InPosition(w, p.Value, target));
                    Poke(t, t.Order.LordName + (count > 1 ? " and the " + (count - 1) + " other lords of yours in position" : "") + " strike " + who + " together: strength "
                            + Text.N((int)there) + " of the " + Text.N((int)total) + " sent at him that could be there within " + ToolDef.Num(CloseHours) + " hours. His battles are fought on the spot, "
                            + "so only those within " + ToolDef.Num(w.Ring) + " of a battle when it begins take part.", w);
                }
                return;
            }
            t.Pending = Shadow(t, w, target, CloseKeep);
            t.HasPending = true;
            if (!CloseTold.TryGetValue(key, out double told) || w.Hours - told > 12)
            {
                CloseTold[key] = w.Hours;
                Poke(t, "Your lords sent at " + who + " close in and wait about " + ToolDef.Num(CloseKeep) + " from him to strike together (" + (1 + partners.Count) + " of them, strength "
                        + Text.N((int)total) + " that could be there within " + ToolDef.Num(CloseHours) + " hours): his battles are fought on the spot, so only the lords within "
                        + ToolDef.Num(w.Ring) + " of a battle when it begins take part, and lords who arrive one by one would fight him one at a time.", w);
            }
        }

        /// <summary>
        /// A fight's place after "fighting X" (0.13.16): "the spot 2 north-west of Düglar-mauz" read "fighting Mirkwood Stalkers the spot 2
        /// north-west of Düglar-mauz"; now "2 north-west of Düglar-mauz", "at Brak-gash", or "at the spot p673_994".
        /// </summary>
        internal static string FightPlace(string spot)
        {
            const string head = "the spot ";
            if (spot == null || !spot.StartsWith(head, StringComparison.Ordinal)) return spot;
            string rest = spot.Substring(head.Length);
            if (rest.StartsWith("at ", StringComparison.Ordinal)) return rest;
            return rest.Length > 0 && char.IsDigit(rest[0]) ? rest : "at " + spot;
        }

        // ontology:begin any-order
        // ---------- shelter (orders.shelters, orders.shelter-where, guard.comes-out, orders.leaves-weak-place) ----------

        /// <summary>
        /// A lord inside a castle or town that wouldn't hold against an enemy marching on it, even with him, leaves it in time and goes on guard elsewhere (orders.leaves-weak-place): under any order
        /// but defend and garrison, which have their own rules, and one that says he stays (stay_inside 1), and also one left standing there by an order that has ended; not one who only shelters
        /// there. In time is the hour in which the enemy counts as marching on the place (MarchedOn).
        /// </summary>
        private static bool LeavesWeakPlace(ToolInstance t, PartyRow me, World w)
        {
            SettlementRow h = w.Holding(me.InSettlement);
            if (h == null || !World.IsFort(h) || w.Besieged(h) || me.InBattle || t.Shelter != null || t.SupplyAt != null || !StaysIn(t, h, w)) return false;
            // he holds because no holding was fit for him to guard: only once one is
            if (t.Nowhere && (t.GuardRefused || GuardPlace(me, w, h.Id, null) == null)) return false;
            if (!t.Finished && ((t.Def.Author == "ours" && (string.Equals(t.Def.Name, "defend", StringComparison.OrdinalIgnoreCase) || string.Equals(t.Def.Name, "garrison", StringComparison.OrdinalIgnoreCase)))
                                || (t.Settings.TryGetValue("stay_inside", out double stays) && stays >= 1)
                                // sheltering by a guard's or harasser's own rules; any other order, an agent's own too, goes into a place for its own ends (Dec 25)
                                || (GuardOrHarass(t) && ShelteredIn(t, w) != null))) return false;
            string enemy = MarchesOn(t, w, me, h, out bool holds);
            if (enemy == null || holds) return false;
            GoOnGuard(t, w, w.Name(enemy) + " marches on " + w.Name(h.Id) + ", which would not hold against his strength of " + Text.N((int)(w.KnownStrength(enemy) ?? 0)) + ", even with "
                            + (t.Order.LordName ?? t.Order.Lord) + " inside: " + (GuardPlace(me, w, h.Id, null) != null ? "he leaves it before a siege begins, and his " : "his ") + t.Def.Name + " order is over." + SkippedNext(t, true), given: h.Id);
            return true;
        }

        /// <summary>Does his order keep him in this castle or town: he stands there, or his move is to be in it? One given an order this hour hasn't had its rules asked yet, and one whose move leads
        /// elsewhere is on his way out.</summary>
        private static bool StaysIn(ToolInstance t, SettlementRow h, World w)
        {
            if (!t.Finished && w.Hours <= t.Started) return false;
            if (!MoveNow(t, w, out Move m) || m.Verb == null || m.Verb == "hold" || m.Verb == "wait") return true;
            return m.Place == h.Id && m.Verb != "patrol";   // near it too: he is inside it already
        }

        /// <summary>The enemy marching on a castle or town (guard.marched-on, by the reach of his own order when he guards, else a guard's usual one; null: none), and whether it would hold against
        /// him with this lord inside.</summary>
        private static string MarchesOn(ToolInstance t, World w, PartyRow me, SettlementRow h, out bool holds)
        {
            string enemy = MarchedOn(w, h.Id, w.PerHour(me) * 2 * (GuardOrHarass(t) && t.Settings.TryGetValue("reach_hours", out double own) ? own : GuardReach));
            holds = enemy == null || w.HoldsAgainst(h, enemy, me.Id);
            return enemy;
        }

        /// <summary>The odds at or under which he goes at a siege camp out of a shelter it besieges (guard.comes-out): his order's own strike_below, else a guard's usual one.</summary>
        private static double SallyBar(ToolInstance t) => t.Settings.TryGetValue("strike_below", out double b) ? b : OfGuards("strike_below", 0.75);

        /// <summary>
        /// He goes at the camp that besieges the place he sheltered in (guard.comes-out), until the siege is over or the odds are well past his bar, as a guard breaks off a strike. True while he does.
        /// </summary>
        private static bool AtTheCamp(ToolInstance t, World w, PartyRow me, Scope scope)
        {
            SettlementRow h = w.Holding(t.Sally);
            string foe = h != null && w.Besieged(h) ? h.Besieger : null;
            if (me.InBattle && foe != null) return true;
            if (foe != null && !RestsFrom(t, w, foe) && scope.OddsAt(foe) <= Math.Max(SallyBar(t), BreakOff))
            {
                if (t.HasCurrent && t.Current.Verb == "engage" && t.Current.Party == foe) return true;
                t.Pending = new Move { Verb = "engage", Party = foe };
                t.HasPending = true;
                return true;
            }
            t.Sally = null;
            Resume(t, scope, w);
            return false;
        }

        /// <summary>
        /// A lord whose order has its own rules for shelter, inside the place he sheltered in, and it is besieged: he comes out as soon as his bar lets him go at the camp (guard.comes-out). True when
        /// he does; everything else about his shelter is his order's own.
        /// </summary>
        private static bool OwnShelterBesieged(ToolInstance t, PartyRow me, World w, Scope scope)
        {
            SettlementRow haven = me.InBattle ? null : w.Holding(ShelteredIn(t, w));
            if (haven == null || haven.Id == t.Order.At || !w.Besieged(haven) || haven.Besieger == null || RestsFrom(t, w, haven.Besieger) || scope.OddsAt(haven.Besieger) > SallyBar(t)) return false;
            Log(t, t.State, "at the camp", "the odds at the camp are under his bar");
            t.Sally = haven.Id;
            t.Pending = new Move { Verb = "engage", Party = haven.Besieger };
            t.HasPending = true;
            return true;
        }

        /// <summary>The odds at which he breaks off, or his bar for striking if that is higher (guard.break-off).</summary>
        private const double BreakOff = 1;

        /// <summary>
        /// The rule for shelter (orders.shelters): when the danger to him (DangerTo) is caution times our side by him (SideBy), he goes into the nearest castle or town of ours or an ally's that would
        /// hold with him inside, else into the nearest; where he can reach none before the enemy, he keeps away in the open. A raid, a battle or a siege camp holds him where he is. He comes out as a
        /// guard does (guard.comes-out): after ComeOutHours, once the danger, looked at half as far ahead again, is under ComeOutShare of his bar for our side outside, and no enemy marches on the
        /// place; while it is besieged, as soon as the odds let him go at the camp. Then his order goes on.
        /// </summary>
        private static bool Safety(ToolInstance t, PartyRow me, World w, Scope scope)
        {
            if (StaysWhatever(t))
            {
                if (t.Shelter != null) { t.Shelter = t.ShelterFrom = null; t.Running = false; t.ShelterReach = t.ShelterFloor = double.NaN; Resume(t, scope, w); }
                return false;
            }
            if (t.Sally != null && AtTheCamp(t, w, me, scope)) return true;
            if (LeavesWeakPlace(t, me, w)) return true;
            // (its own rules for shelter run only while the order does: one that has ended, its lord holding for want of a holding to guard, shelters as under any order)
            if (t.Def.OwnShelter && !t.Finished && t.Shelter == null) return OwnShelterBesieged(t, me, w, scope);
            double caution = t.Def.Safety && t.Settings.TryGetValue("caution", out double c) ? c : 0;
            double reach = DangerHours(t, me, w, out double floor);
            Func<PartyRow, bool> spared = Chosen(t, me, w, scope);
            // the danger counted as a group (0.12.2): everything in view within reach of the lord and those who could join them, the worse of the lords' fight and the bandits' (World.DangerWithin);
            // the strongest of them stands for where it is and how fast it comes
            Danger Find(double hours, double near, double share = 1, bool outside = false)
            {
                List<PartyRow> g = w.DangerWithin(me.Id, hours, near, JoinHoursOf(t), spared);
                double sum = g.Sum(World.StrengthOf);
                // even alone he would be strong enough: nobody else needs to be counted
                if (g.Count == 0 || sum < share * caution * Math.Max(1, World.StrengthOf(me))) return null;
                // 0.17.3: when the human player's party is among them, a battle with him is fought on the spot, so only the lords of ours within the ring of
                // this one (3, the game's own) would fight beside him, not those who could come later
                bool inPerson = g.Any(x => w.InPerson(x.Id));
                var with = new List<PartyRow>();
                double side = inPerson ? w.RingSide(me) : SideBy(t, me, w, g, with, outside);
                if (sum < share * caution * Math.Max(1, side)) return null;
                string sideText = inPerson ? t.Order.LordName + "'s " + Text.N((int)World.StrengthOf(me)) + (side > World.StrengthOf(me) + 0.5 ? ", " + Text.N((int)side) + " with your lords within " + ToolDef.Num(w.Ring) + " of him (a battle with the human player is fought on the spot)" : " (a battle with the human player is fought on the spot, and none of your lords is within " + ToolDef.Num(w.Ring) + " of him)")
                                           : SideText(t, me, side, with);
                return new Danger { Lead = g.OrderByDescending(World.StrengthOf).First(), Strength = sum, Count = g.Count, Ids = new HashSet<string>(g.Select(x => x.Id)), Ours = sideText, Side = side };
            }
            // a guard's own holding: always the shelter with stay_inside 1; with 0 tried first, and kept only if it would hold
            SettlementRow own = w.Holding(t.Order.At);
            bool hasStay = t.Settings.TryGetValue("stay_inside", out double si);
            bool alwaysOwn = hasStay && si > 0 && World.IsFort(own) && !w.Besieged(own);
            string preferred = hasStay && World.IsFort(own) ? own.Id : null;
            SettlementRow inside = w.Holding(me.InSettlement);
            if (inside != null && !World.IsFort(inside)) inside = null;
            if (t.Shelter != null)
            {
                SettlementRow haven = w.Holding(t.Shelter);
                if (haven != null && inside?.Id == haven.Id && w.Besieged(haven))
                {
                    if (caution > 0 && haven.Besieger != null && !me.InBattle && !RestsFrom(t, w, haven.Besieger) && scope.OddsAt(haven.Besieger) <= SallyBar(t))
                    {
                        if (!t.Tried) Poke(t, t.Order.LordName + " comes out of " + w.Name(haven.Id) + " at the camp of " + w.Name(haven.Besieger) + " that besieges it: the enemies who could be in that fight by its middle or its end are "
                                                 + Math.Round(100 * scope.OddsAt(haven.Besieger)) + "% of your side's " + Text.N((int)scope.SideAt(haven.Besieger)) + " there. The order resumes once the siege is over.", w);
                        Log(t, "sheltering", "at the camp", "the odds at the camp are under his bar");
                        EndShelter(t);
                        t.Sally = haven.Id;
                        t.Pending = new Move { Verb = "engage", Party = haven.Besieger };
                        t.HasPending = true;
                    }
                    return true;
                }
                // 0.25.0 (item 7, run 20261125-2341-C2: 483 lords came out "the danger has passed" and went back in within 12 hours from a threat of about the same size):
                // the danger range he had when he went in is kept until he comes out; inside, the nearest castle is the one he is in, so the range shrank to 2 hours
                double keptReach = double.IsNaN(t.ShelterReach) ? reach : t.ShelterReach, keptFloor = double.IsNaN(t.ShelterFloor) ? floor : t.ShelterFloor;
                bool holds = true;
                string marched = haven == null ? null : MarchesOn(t, w, me, haven, out holds);
                bool comeOut = caution <= 0 ? w.Hours - t.AsideSince >= 2
                             : w.Hours - t.AsideSince >= ComeOutHours - 1e-6 && marched == null && Find(keptReach * 1.5, keptFloor * 1.5, ComeOutShare, outside: true) == null;
                if (comeOut)
                {
                    string was = t.Shelter;
                    EndShelter(t);
                    Log(t, "sheltering", t.State, "the danger passed");
                    Resume(t, scope, w);
                    if (!t.Tried) Diag.Event("tool", "resumed", new { id = t.Id, lord = t.Order.Lord, from = was });
                    return false;
                }
                if (me.InBattle) return true;
                Danger still = caution > 0 ? Find(keptReach * 1.5, keptFloor * 1.5) : null;
                if (inside == null)
                {
                    // still on the way, or keeping away: plan again from where the lord is now, against the danger as it is now, and take a refuge as soon as one is in reach (0.12.4: only a
                    // running lord planned again, so Haldir, Zlatka and Alvar, marching to a refuge chosen hours before, were caught on the way by parties that had come up since)
                    if (still != null) Shelter(t, me, w, still, alwaysOwn ? own : null, preferred, again: true);
                }
                else if (marched != null && !holds && !alwaysOwn)
                {
                    // his shelter wouldn't hold against an enemy marching on it: a better one, or he stays when there is none (orders.leaves-weak-place)
                    PartyRow e = w.Party(marched);
                    SettlementRow better = e == null ? null : w.ChooseRefuge(me.Id, preferred, World.HoldRadius, e, out bool sure, out _, nearest: true) is SettlementRow r && sure && r.Id != inside.Id ? r : null;
                    if (better != null)
                    {
                        t.Shelter = better.Id;
                        t.ShelterFrom = e.Id;
                        t.Running = false;
                        t.Pending = new Move { Verb = "enter", Place = better.Id };
                        t.HasPending = true;
                        Poke(t, t.Order.LordName + " changes his shelter from " + w.Name(inside.Id) + ", which would not hold against " + w.Name(e.Id) + " marching on it, to " + w.Name(better.Id) + ". The order resumes once the danger has passed.", w);
                        Log(t, "sheltering", "sheltering", "a better shelter");
                    }
                }
                return true;
            }
            if (caution <= 0 || me.InBattle || me.Raiding != null || me.Besieging != null) return false;
            if (inside != null && w.Besieged(inside)) return false;   // a siege holds him
            Danger danger = Find(reach, floor);
            if (danger == null) return false;
            // inside a castle or town that would hold he is in shelter already (or the order tells him to stay in its own holding); one whose defenders we can't see is never called weak
            if (inside != null && ((alwaysOwn && inside.Id == own.Id) || !w.SeesInside(inside) || w.Holds(inside, me.Id, danger.Strength + w.ThreatStrength(inside.Id, World.HoldRadius, danger.Ids)))) return false;
            // no place would hold and the nearest is the one his order keeps him in: he is there by his order, not for shelter, and leaves it in time when an enemy marches on it (orders.leaves-weak-place)
            if (inside != null && StaysIn(t, inside, w)
                && w.ChooseRefuge(me.Id, preferred, World.HoldRadius, danger.Lead, out _, out _, danger.Strength, danger.Ids, nearest: true)?.Id == inside.Id) return false;
            t.ShelterReach = reach;
            t.ShelterFloor = floor;
            return Shelter(t, me, w, danger, alwaysOwn ? own : null, preferred, again: false);
        }

        private static void EndShelter(ToolInstance t)
        {
            t.Shelter = t.ShelterFrom = null;
            t.ShelterReach = t.ShelterFloor = double.NaN;
            t.Running = false;
        }
        // ontology:end any-order

        /// <summary>The general safety rule's come-out (Dec 7, KNOWN-FAULTS 41): Library.ComeOutShare of the caution bar, Library.ComeOutHours since he went aside.</summary>
        public const double ComeOutShare = Library.ComeOutShare, ComeOutHours = Library.ComeOutHours;

        /// <summary>The shelter of a lord keeping away in the open, with no place to make for.</summary>
        private const string Away = "(away)";

        // the plain names each state's rules and move read (0.25.0), worked out once a state
        private static readonly Dictionary<StateDef, string[]> StepNames = new Dictionary<StateDef, string[]>();
        // and whom each state's rules weigh a fight with (Dec 25), as the rules have it: "fight_odds(besieger(at))" weighs the camp's leader, whom no plain name says
        private static readonly Dictionary<StateDef, List<Expr>> StepFights = new Dictionary<StateDef, List<Expr>>();
        [ThreadStatic] private static bool _lookingUp;
        private static readonly HashSet<string> Weighings = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "fight_odds", "fight_side", "side_strength" };

        /// <summary>
        /// The enemy parties the order's current step is waiting for or acting on (0.25.0, items 8 and 24): every plain name its rules and its move read whose value
        /// now is an enemy lord, army or band the realm knows of (a camp strike's "prey", a guard's "foe"), every enemy its rules weigh a fight with (a relief waiting for the odds at a siege
        /// camp, Dec 25), and its move's own party. Empty for a step that names none.
        /// </summary>
        private static HashSet<string> StepFoes(ToolInstance t, Scope scope, World w)
        {
            var foes = new HashSet<string>(StringComparer.Ordinal);
            if (t.HasCurrent && t.Current.Verb == "engage" && t.Current.Party != null) foes.Add(t.Current.Party);
            if (t.Finished || t.State == null || !t.Def.States.TryGetValue(t.State, out StateDef st)) return foes;
            if (!StepNames.TryGetValue(st, out string[] names))
            {
                var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (TransitionDef tr in st.When) tr.If?.Walk(n => found.Add(n), (f, n) => { });
                st.Do?.Arg?.Walk(n => found.Add(n), (f, n) => { });
                found.ExceptWith(new[] { "me", "at", "places", "lords", "now", "arrived" });
                StepNames[st] = names = found.ToArray();
                StepFights[st] = st.When.Where(tr => tr.If != null).SelectMany(tr => tr.If.GivenTo(Weighings)).ToList();
            }
            // whom they weigh is looked up without asking for the danger or our side on the way, which would ask for this again
            if (!_lookingUp)
            {
                _lookingUp = true;
                try
                {
                    foreach (Expr e in StepFights[st])
                        if (e.Eval(scope) is string weighed && w.Party(weighed) is PartyRow f && f.Id != t.Order.Party && (w.HostileFaction(f.Faction) || f.Kind == "bandit")) foes.Add(f.Id);
                }
                finally { _lookingUp = false; }
            }
            foreach (string n in names)
            {
                if (!(scope.Get(n) is string id)) continue;
                PartyRow p = w.Party(id);
                if (p != null && (w.HostileFaction(p.Faction) || p.Kind == "bandit")) foes.Add(p.Id);
            }
            return foes;
        }

        /// <summary>The siege an order's lord is in or making for: a besiege order's place (0.12.4).</summary>
        private static string CampOf(ToolInstance t) => t.Def.Name == "besiege" || (t.HasCurrent && t.Current.Verb == "besiege") ? (t.HasCurrent && t.Current.Verb == "besiege" ? t.Current.Place : t.Order.At) : null;

        /// <summary>What an order is aimed at: its place, its target, its current move's, and those named (0.12.4, World.Friends).</summary>
        private static HashSet<string> Objectives(ToolInstance t, params string[] more)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            void Add(string s) { if (!string.IsNullOrEmpty(s)) set.Add(s); }
            Add(t.Order.At);
            Add(t.Order.Target);
            if (t.HasCurrent) { Add(t.Current.Place); Add(t.Current.Party); }
            if (t.Memory.TryGetValue("target", out object mt)) Add(mt as string);
            foreach (string s in more) Add(s);
            return set;
        }

        /// <summary>Our side in words: the lord's own strength, and with his friends when any could join.</summary>
        private static string SideText(ToolInstance t, PartyRow me, double side, List<PartyRow> with) =>
            with.Count == 0 ? Text.N((int)World.StrengthOf(me))
                            : t.Order.LordName + "'s " + Text.N((int)World.StrengthOf(me)) + ", " + Text.N((int)side) + " with the " + with.Count + " of your lords who ride with him, share his shelter or would come to help him in time";

        /// <summary>The hours ahead an order's fights count the enemy lords and armies who could join them (its join_hours, 0.12.3).</summary>
        public static double JoinHoursOf(ToolInstance t) => t.Settings.TryGetValue("join_hours", out double h) ? h : Library.JoinHours.Default;

        /// <summary>A danger to a lord, counted as a group (0.12.2): its strongest party, and all of it together.</summary>
        private sealed class Danger
        {
            public PartyRow Lead;
            public double Strength;
            public int Count;
            public HashSet<string> Ids;
            /// <summary>Our side in words (SideText): "600" or "Imák's 1,800, 6,400 with the 4 of your lords who could join within 10 hours".</summary>
            public string Ours;
            public double Side;

            /// <summary>"Bolga and 11 more with it (strength 13,000 together" or "Bolga (strength 1,094"; the caller closes it.</summary>
            public string Say(World w) => w.Name(Lead.Id) + (Count > 1 ? " and " + (Count - 1) + " more with it (strength " + Text.N((int)Math.Round(Strength)) + " together"
                                                                         : " (strength " + Text.N((int)Math.Round(Strength)));
        }

        /// <summary>
        /// Where a lord runs when no castle or town can take him in before the danger (0.20.3, Nov 17: Vorgoth ran straight away from the strongest of
        /// twelve enemy parties around him, Nár 16 to his north-west, into Dáin and Iridi 5.5 and 10 to his south, and was caught within two hours):
        /// of 24 ways round him, out to far, the one on which the first enemy who could be at a point of his way before him gets there latest, each
        /// enemy at its own pace and every one counted; a way none can cut within far beats any that can be cut, and ties go to the way that keeps
        /// him farthest ahead of them. Game-free (the smoke test runs it).
        /// </summary>
        internal static (double X, double Y) EscapePoint(double mx, double my, double myPace, IList<(double X, double Y, double Pace)> foes, double far)
        {
            double pace = myPace > 0.05 ? myPace : 1;
            var times = foes.Select(f => (Func<double, double, double>)((px, py) => Math.Sqrt((f.X - px) * (f.X - px) + (f.Y - py) * (f.Y - py)) / (f.Pace > 0.05 ? f.Pace : 1))).ToList();
            return EscapePoint(mx, my, (px, py) => Math.Sqrt((px - mx) * (px - mx) + (py - my) * (py - my)) / pace, times, far);
        }

        /// <summary>The same with the hours to each point given by the caller (0.21.0: the march clock for him and for each enemy, the ground and the hour stretch by stretch).</summary>
        internal static (double X, double Y) EscapePoint(double mx, double my, Func<double, double, double> myHours, IList<Func<double, double, double>> foeHours, double far)
        {
            const int Ways = 24, Steps = 12;
            double bestCaught = double.NegativeInfinity, bestSlack = double.NegativeInfinity, bx = mx + far, by = my;
            for (int k = 0; k < Ways; k++)
            {
                double a = 2 * Math.PI * k / Ways, dx = Math.Cos(a), dy = Math.Sin(a);
                double caught = double.PositiveInfinity, slack = double.PositiveInfinity, reached = 0;
                for (int i = 1; i <= Steps; i++)
                {
                    double s = far * i / Steps, px = mx + dx * s, py = my + dy * s, mine = myHours(px, py), lead = double.PositiveInfinity;
                    // 0.21.6: a point he has no way to (water, closed ground) ends this direction where he last could go, as if caught there; until then
                    // "never" minus "never" read as never caught, the safest way of all
                    if (double.IsNaN(mine) || double.IsInfinity(mine)) { caught = reached; slack = 0; break; }
                    reached = mine;
                    foreach (Func<double, double, double> f in foeHours)
                        lead = Math.Min(lead, f(px, py) - mine);
                    slack = lead;
                    if (lead <= 0) { caught = mine; break; }
                }
                if (caught > bestCaught || (caught == bestCaught && slack > bestSlack))
                {
                    bestCaught = caught;
                    bestSlack = slack;
                    bx = mx + dx * far;
                    by = my + dy * far;
                }
            }
            return (bx, by);
        }

        /// <summary>
        /// The lord takes shelter from a danger (orders.shelter-where; World.ChooseRefuge): inside the nearest castle or town he can
        /// reach before it whose defenders, with him, would hold against the danger and every force near that place; if none would,
        /// inside the nearest he can reach; with none, he keeps away in the open. The agent is told which, and why.
        /// </summary>
        private static bool Shelter(ToolInstance t, PartyRow me, World w, Danger group, SettlementRow forced, string preferred, bool again)
        {
            PartyRow danger = group.Lead;
            bool holds = forced != null;
            SettlementRow fort = forced ?? w.ChooseRefuge(me.Id, preferred, World.HoldRadius, danger, out holds, out _, group.Strength, group.Ids, nearest: true);
            if (fort == null)
            {
                // nowhere it can reach before the danger: away from all of it, twice the danger radius, again each hour (0.20.3: the way on which the
                // first of the danger's parties to reach him gets there latest, EscapePoint; until then straight away from its strongest party alone)
                double far = Math.Max(12, 2 * (t.Settings.TryGetValue("danger_radius", out double dr) ? dr : Library.DangerRadius.Default));
                // 0.21.0: each by the march clock, him and every party of the danger
                double H(Common.MarchTime m) => m != null && m.Reached ? m.Hours : double.PositiveInfinity;
                var foes = new List<Func<double, double, double>>();
                foreach (string id in group.Ids ?? new HashSet<string>())
                {
                    PartyRow e = w.Party(id);
                    if (e == null) continue;
                    Common.ClockParty es = w.SeenOf(e);
                    foes.Add((px, py) => H(w.MarchTo(es, (float)px, (float)py)));
                }
                if (foes.Count == 0) { Common.ClockParty ds = w.SeenOf(danger); foes.Add((px, py) => H(w.MarchTo(ds, (float)px, (float)py))); }
                Common.ClockParty ms = w.SeenOf(me);
                (double ex, double ey) = EscapePoint(me.X, me.Y, (px, py) => H(w.MarchTo(ms, (float)px, (float)py)), foes, far);
                bool first = t.Shelter == null;
                t.Shelter = Away;
                t.ShelterFrom = danger.Id;
                t.Running = true;
                if (!again) t.AsideSince = w.Hours;
                t.Pending = new Move { Verb = "toward", X = (float)ex, Y = (float)ey };
                t.HasPending = true;
                if (first && !t.Tried)
                {
                    Diag.Count("tool:ran");
                    Poke(t, t.Order.LordName + " is falling back, away from " + group.Say(w) + " against " + (group.Ours ?? Text.N((int)group.Side))
                            + "): there is no castle or town of yours or an ally's he can reach before the enemy, so he keeps out of reach in the open. The order resumes once the danger has passed.", w);
                    Log(t, t.State, "running", "no refuge it could reach before the danger");
                }
                return true;
            }
            if (again && fort.Id == t.Shelter && !t.Running) return true;   // the same plan as last hour
            t.Shelter = fort.Id;
            t.ShelterFrom = danger.Id;
            t.Running = false;
            if (!again) t.AsideSince = w.Hours;
            t.Pending = new Move { Verb = "enter", Place = fort.Id };
            t.HasPending = true;
            if (t.Tried) return true;
            Diag.Count(holds ? "tool:sheltered" : "tool:sheltered where it would not hold");
            double opposing = group.Strength + w.ThreatStrength(fort.Id, World.HoldRadius, group.Ids);
            string defenders = "its defenders with " + t.Order.LordName + ", strength " + Text.N((int)w.DefenceStrength(fort, me.Id))
                  + " behind walls worth " + ToolDef.Num(Math.Round(World.WallFactor(fort), 1)) + " times that, would ";
            string why = t.Order.LordName + " is sheltering in " + w.Name(fort.Id) + " from " + group.Say(w) + " against " + (group.Ours ?? Text.N((int)group.Side)) + "): "
                         + (forced != null ? "his order keeps him inside." : holds ? defenders + "hold against " + Text.N((int)opposing) + "."
                            : "no castle or town he can reach before the enemy would hold against it, so he goes into the nearest, though " + defenders + "not hold against " + Text.N((int)opposing) + ".");
            Poke(t, why + " The order resumes once the danger has passed.", w);
            Log(t, t.State, "sheltering", "enemies that could reach it before it could get behind walls, with their hosts, stronger together than its caution allows");
            return true;
        }

        /// <summary>
        /// How near counts as near for the danger rule (0.16, from the lieutenant's guard loop: what could reach him before he could get behind walls): the hours
        /// he needs to the nearest castle or town he could shelter in, plus 2, at most danger_hours; floor (danger_radius) is the distance within which any hostile
        /// party counts whatever its pace. Since 0.21.0 an enemy counts by its own march to him (World.DangerWithin, the march clock); before, the hours were
        /// turned into a radius at his own pace (before 0.16 it was danger_radius alone, 8 map units by default, about two hours' march).
        /// </summary>
        internal static double DangerHours(ToolInstance t, PartyRow me, World w, out double floor)
        {
            floor = t.Settings.TryGetValue("danger_radius", out double r) ? r : Library.DangerRadius.Default;
            double most = t.Settings.TryGetValue("danger_hours", out double dh) ? dh : Library.DangerHours.Default;
            if (me == null || most <= 0) return 0;
            SettlementRow fort = w.NearestFort(me.Id);
            Common.MarchTime toFort = fort != null ? w.MarchTo(w.SeenOf(me), fort) : null;
            return toFort == null || !toFort.Reached ? most : Math.Min(most, toFort.Hours + 2);
        }

        /// <summary>The days of food under which a lord rides to buy more (0.16): the trip to the nearest market and a day and a half; it was 2 days, near a market or far.</summary>
        internal static double FoodNeed(PartyRow me, SettlementRow market, World w)
        {
            // 0.21.0: the trip by the march clock
            double hours = market != null ? w.HoursFor(me, market.Id) : double.NaN;
            return 1.5 + (double.IsNaN(hours) ? 0 : hours / 24);
        }

        /// <summary>A food trip with no step closer to its market for this many hours gives up (0.25.0, item 1; it was a fixed 24 hours, even while he was still closing in).</summary>
        public const double FoodGiveUpHours = Library.FoodGiveUpHours;
        /// <summary>A market a food trip failed at is left out of the choice for this many hours (0.25.0: it was forgotten at once, and picked again).</summary>
        public const double FoodFailedHours = 72;

        // the markets food trips failed at, by party and market, until when (worker)
        private static readonly Dictionary<string, double> FoodFailed = new Dictionary<string, double>(StringComparer.Ordinal);

        private static void FailedAt(string party, string market, double hours)
        {
            if (party == null || market == null) return;
            FoodFailed[party + "|" + market] = hours + FoodFailedHours;
            if (FoodFailed.Count > 2000)
                foreach (string k in FoodFailed.Where(kv => kv.Value < hours).Select(kv => kv.Key).ToList()) FoodFailed.Remove(k);
        }

        /// <summary>The markets a lord's food trips failed at within the last FoodFailedHours (null: none).</summary>
        private static HashSet<string> FailedFor(string party, double hours)
        {
            HashSet<string> set = null;
            string head = party + "|";
            foreach (KeyValuePair<string, double> kv in FoodFailed)
                if (kv.Value > hours && kv.Key.StartsWith(head, StringComparison.Ordinal)) (set ?? (set = new HashSet<string>(StringComparer.Ordinal))).Add(kv.Key.Substring(head.Length));
            return set;
        }

        /// <summary>
        /// Did the lord's food rise since his food trip began (Dec 7, KNOWN-FAULTS 44), whoever bought it: more food items carried than at the start, or more days of
        /// it. False when the start is not known (a trip carried on from an older build's save), so the trip is judged by what our buying got, as before.
        /// </summary>
        internal static bool FoodRose(ToolInstance t, PartyRow me)
        {
            if (me == null) return false;
            if (t.FoodStartItems >= 0 && me.FoodItems >= 0) return me.FoodItems > t.FoodStartItems;
            return t.FoodStartDays >= 0 && me.FoodDays > t.FoodStartDays;
        }

        /// <summary>
        /// The food rule (0.25.0, item 1; run 20261125-2341-C2: 243 food trips, none bought food, about 2,070 men starved away from three lords). When his food would
        /// not last the trip and a day and a half, he rides to the market he reaches soonest by road that has food for sale (World.FoodMarket: a town not besieged, a
        /// village not raided, of a realm not at war with his; never one with no way to it, nor one he failed at in the last three days), and buys at its gate as the
        /// game's lords buy food, keeping half his gold (the game's side, Orders "buy"). The trip ends once he has bought food, by the game's own buying or ours; it gives
        /// up only after FoodGiveUpHours with no step closer, and that market is left out for three days. A lord inside a castle may ride out to buy (a town feeds him
        /// by the game's own rule); a sheltering lord does not (the safety rule runs first), nor one whose order is to stay no matter what. One in a siege camp of ours
        /// doesn't leave it for food: the agent is told once that it runs low, and again only after he has had more (orders.camp-food).
        /// </summary>
        // ontology:begin any-order
        private static bool Supply(ToolInstance t, PartyRow me, World w, Scope scope)
        {
            Hungry(t, me, w);
            if (t.CampFoodTold >= 0 && me.FoodDays > t.CampFoodTold) t.CampFoodTold = -1;
            if (StaysWhatever(t))
            {
                if (t.SupplyAt == null) return false;
                t.SupplyAt = null;
                Resume(t, scope, w);
                return false;
            }
            if (t.SupplyAt != null)
            {
                SettlementRow market = w.Holding(t.SupplyAt);
                double d = w.Near(me.Id, t.SupplyAt);
                if (!double.IsNaN(d) && (double.IsNaN(t.SupplyBest) || d < t.SupplyBest - 0.5)) { t.SupplyBest = d; t.SupplyBestAt = w.Hours; }
                string end = null;
                bool failed = false;
                // Dec 7 (KNOWN-FAULTS 44; doctrine run day 19: "could buy no food at Bagmosh" with 15 days of food at the gate, 64 of 82 trips): the game buys food for
                // lords at villages and towns on its own, so the trip is judged by his food before and after, whoever bought it; a market is barred only when it did not rise
                bool rose = FoodRose(t, me);
                if (t.MoveDone && t.HasCurrent && t.Current.Verb == "buy")
                {
                    failed = t.FoodBought <= 0 && !rose;
                    end = t.FoodBought > 0 ? "bought " + t.FoodBought + " food at " + w.Name(t.SupplyAt) + " (" + me.FoodDays + " days)"
                        : rose ? "fed on the way to " + w.Name(t.SupplyAt) + " by the game's own buying (food for " + me.FoodDays + " days, from " + t.FoodStartDays + "); nothing more needed there"
                        : "could buy no food at " + w.Name(t.SupplyAt) + " (food for " + me.FoodDays + " days)";
                }
                else if (me.FoodDays >= 0 && me.FoodDays >= FoodNeed(me, null, w) + 2) end = "food bought (" + me.FoodDays + " days)";
                else if (market == null || !w.IsMarket(market)) { end = w.Name(t.SupplyAt) + " no longer sells food"; failed = !rose; }
                else if (!double.IsNaN(t.SupplyBestAt) && w.Hours - t.SupplyBestAt >= FoodGiveUpHours && !me.InBattle) { end = "no closer to " + w.Name(t.SupplyAt) + " in " + ToolDef.Num(FoodGiveUpHours) + " hours"; failed = !rose; }
                if (end == null) return true;
                if (!t.Tried)
                {
                    if (failed) FailedAt(t.Order.Party, t.SupplyAt, w.Hours);
                    Diag.Count(failed ? "tool:food runs failed" : "tool:food runs bought");
                }
                Log(t, "buying food", t.State, end);
                t.SupplyAt = null;
                t.SupplyBest = t.SupplyBestAt = double.NaN;
                t.FoodBought = -1;
                t.FoodStartItems = t.FoodStartDays = -1;
                Resume(t, scope, w);
                return false;
            }
            if (me.FoodDays < 0 || me.FoodDays >= 6 || me.InBattle || me.Raiding != null || (me.Besieging != null && t.CampFoodTold >= 0)) return false;
            // inside a town the game's own rule feeds him (it buys for any lord in a town or at a village each hour); inside a castle nothing does, so he may ride out, but not
            // out of a shelter his own order took him to, nor out of a siege
            SettlementRow inside = w.Holding(me.InSettlement);
            if (inside != null && (inside.Kind != "castle" || w.Besieged(inside) || ShelteredIn(t, w) != null)) return false;
            SettlementRow at = w.FoodMarket(me, FailedFor(t.Order.Party, w.Hours), out double hours);
            if (me.Besieging != null)
            {
                if (me.FoodDays >= 1.5 + (at == null || double.IsNaN(hours) ? 0 : hours / 24)) return false;
                t.CampFoodTold = me.FoodDays;
                if (!t.Tried) Tell(t, t.Order.LordName + "'s food runs low in the siege camp at " + w.Name(me.Besieging) + ": it lasts " + me.FoodDays + " more day" + (me.FoodDays == 1 ? "" : "s") + ". He does not leave the camp to buy more ("
                                      + (at != null ? "the nearest market with food is " + at.Name + ", " + Forecast.HoursText(hours) + " by road" : "no market with food for sale is within his reach by road") + ").", w);
                return false;
            }
            if (at == null || me.FoodDays >= 1.5 + (double.IsNaN(hours) ? 0 : hours / 24)) return false;
            t.SupplyAt = at.Id;
            t.AsideSince = w.Hours;
            t.SupplyBest = w.Near(me.Id, at.Id);
            t.SupplyBestAt = w.Hours;
            t.FoodBought = -1;
            t.FoodStartItems = me.FoodItems;
            t.FoodStartDays = me.FoodDays;
            t.Pending = new Move { Verb = "buy", Place = at.Id };
            t.HasPending = true;
            if (!t.Tried) Diag.Count("tool:food runs");
            Log(t, t.State, "buying food", me.FoodDays + " days of food left; " + at.Name + " sells food, about " + Forecast.HoursText(hours) + " away by road");
            return true;
        }
        // ontology:end any-order

        /// <summary>
        /// A lord with no food losing men (0.25.0, item 1: Durin, Balakhôr and Orophin starved for days and the agent was never told): said once an episode, with the
        /// men lost since his food ran out and the market he reaches soonest. Not while he fights, nor in the hour a battle of his ended.
        /// </summary>
        private static void Hungry(ToolInstance t, PartyRow me, World w)
        {
            if (me.FoodDays != 0) { t.HungrySince = double.NaN; t.HungryTold = false; return; }
            if (double.IsNaN(t.HungrySince)) { t.HungrySince = w.Hours; t.HungryMen = me.Men; return; }
            if (me.InBattle || (!double.IsNaN(me.LastBattleEnd) && me.LastBattleEnd >= w.Hours - 1.01)) { t.HungryMen = Math.Min(t.HungryMen, me.Men); return; }
            if (me.Men > t.HungryMen) t.HungryMen = me.Men;   // recruits came in
            int lost = t.HungryMen - me.Men;
            if (t.HungryTold || lost <= 0) return;
            t.HungryTold = true;
            if (t.Tried) return;
            SettlementRow m = w.FoodMarket(me, null, out double hours);
            Diag.Count("tool:starving told");
            Tell(t, t.Order.LordName + " has food for 0 days and lost " + Text.N(lost) + " men in " + Forecast.HoursText(Math.Max(1, w.Hours - t.HungrySince)) + "; "
                    + (m != null ? "the nearest market with food is " + m.Name + ", " + Forecast.HoursText(hours) + " by road." : "no market with food for sale is within his reach by road."), w);
        }

        /// <summary>
        /// A food trip's buying at the gate is done on the game's side (0.25.0, Orders "buy"): what he bought (0 when the market had nothing he could pay for or carry).
        /// The food rule ends the trip on its next hour.
        /// </summary>
        public static void FoodTrip(int id, int bought, string why)
        {
            if (!ById.TryGetValue(id, out ToolInstance t) || !t.HasCurrent || t.Current.Verb != "buy") return;
            t.MoveDone = true;
            t.FoodBought = bought;
            Diag.Event("tool", "food trip", new { id, tool = t.Def.Name, lord = t.Order.Lord, market = t.Current.Place, bought, why });
        }

        /// <summary>Back to the order after a detour: the state's own move again; if the tool had finished, back to the place it left him standing at (Dec 24), or holding where he is.</summary>
        private static void Resume(ToolInstance t, Scope scope, World w)
        {
            if (t.Finished && t.HasStand)
            {
                t.HasCurrent = false;
                GoBack(t, w);
                return;
            }
            StateDef st = t.Def.States[t.State];
            t.Pending = t.Finished || st.Do == null ? new Move { Verb = "hold" } : Resolve(t, st.Do, scope, w);
            t.HasPending = true;
            t.HasCurrent = false;
        }

        // ---------- what the agent hears ----------

        private static void Poke(ToolInstance t, string text, World w, string news = null, string reason = null)
        {
            if (t.Tried) return;
            // an agent's own tool calls back at most CallBacksPerDay times an in-game day; the rest are held, and summed when the day is out (0.13, A5)
            if (t.Def.Own)
            {
                long day = (long)Math.Floor(w.Hours / 24);
                if (day != t.CallBackDay)
                {
                    SumHeld(t, w);
                    t.CallBackDay = day;
                    t.DayCallBacks = 0;
                }
                if (++t.DayCallBacks > CallBacksPerDay)
                {
                    t.Held.Add(text);
                    Diag.Count("tool:call-backs held");
                    Outcomes.CallBack(t, "(held, past " + CallBacksPerDay + " today) " + text, w.Hours);
                    return;
                }
            }
            Tell(t, text, w, news, reason);
        }

        private static void Tell(ToolInstance t, string text, World w, string news = null, string reason = null)
        {
            if (t.Tried) return;
            // 0.25.0 (item 26): an hour count with no road behind it is never said (129 notices read "about none hours to reach it")
            if (text != null && text.IndexOf("none hours", StringComparison.Ordinal) >= 0) text = text.Replace("about none hours", "no road known").Replace("none hours", "no road known");
            Diag.Count("tool:call-backs");
            Brain.ToolNotice(text, t.Order.Party, w.Hours, t.Order.At, t.Owner?.Realm ?? t.Order.Realm ?? w.Realm, news, reason);
            (t.Owner?.Channel ?? AgentChannel.For(w.Realm)).Event("tool: " + text);
            Outcomes.CallBack(t, text, w.Hours);
        }

        /// <summary>The call-backs an agent's own tool held past a day's limit, in one, once that day is out (A5).</summary>
        private static void SumHeld(ToolInstance t, World w)
        {
            t.CallBackDay = (long)Math.Floor(w.Hours / 24);
            t.DayCallBacks = 0;
            if (t.Held.Count == 0) return;
            int n = t.Held.Count;
            string last = t.Held[n - 1];
            t.Held.Clear();
            Tell(t, t.Order.LordName + "'s " + t.Def.Name + " would have called you back " + n + " more time" + (n == 1 ? "" : "s") + " the day before, past the " + CallBacksPerDay
                    + " a day a tool of yours may call; they were held (each is in its record). The last of them: \"" + last.TrimEnd('.') + ".\"", w);
        }

        private static void Log(ToolInstance t, string from, string to, string why)
        {
            if (t.Tried) return;
            t.Steps++;
            t.LastStep = from + " -> " + to + (why != null ? " (" + why + ")" : "");
            Diag.Count("tool:steps");
            Diag.Event("tool", "step", new { id = t.Id, tool = t.Def.Name, lord = t.Order.Lord, from, to, why, move = t.HasPending ? t.Pending.ToString() : null });
            Outcomes.Step(t, from, to, why, Diag.Hours);
        }

        /// <summary>A value as the agent reads it: names for ids, whole numbers with separators.</summary>
        public static string Show(object v, World w)
        {
            if (v is List<object> list) return list.Count == 0 ? "none" : string.Join(", ", list.Select(x => Show(x, w)));
            if (v is string id)
            {
                string name = w.Name(id);
                // 0.25.0 (item 29): a party gone from the realm's view by the last name it knew, with whether its lord is held
                return name == id && NamesSeen.ContainsKey(id) ? PartyText(id, w) : name;
            }
            if (v is double d && !double.IsNaN(d)) return Math.Abs(d) >= 10 ? Text.N((int)Math.Round(d)) : Expr.Show(d);
            return Expr.Show(v);
        }

        /// <summary>The orders in force, for every poke: each lord's tool, where it stands, and its numbers if not the defaults.</summary>
        public static string InForce(World w)
        {
            List<ToolInstance> mine = InForceOf(w).ToList();
            if (mine.Count == 0) return "- None. Every lord is led by the game's own AI.";
            var sb = new StringBuilder();
            foreach (ToolInstance t in mine.OrderBy(x => x.Order.LordName)) sb.AppendLine("- " + Describe(t, w));
            return sb.ToString().TrimEnd();
        }

        /// <summary>Each ordered party's order in force, as the report words it (for the dashboard).</summary>
        public static Dictionary<string, string> ByParty(World w)
        {
            var d = new Dictionary<string, string>();
            foreach (ToolInstance t in InForceOf(w))
                if (t.Order.Party != null) d[t.Order.Party] = Describe(t, w);
            return d;
        }

        /// <summary>What an order's lord is doing now, in words: riding to relieve, sheltering or buying food (the rules every order carries), else what his order's step says.</summary>
        private static string Doing(ToolInstance t, Scope scope, World w)
        {
            StateDef st = t.State != null && t.Def.States.TryGetValue(t.State, out StateDef s) ? s : null;
            return t.ReliefOf != null ? "riding to relieve a fight against " + w.Name(t.ReliefTarget) + (t.SiegeLeft ? " (his siege is given up for it; afterwards he goes on guard)" : " (resumes once it is over)")
                 : t.Shelter != null ? (t.Shelter == Away ? "falling back, away from " + w.Name(t.ShelterFrom) : (t.Running ? "falling back toward " : "sheltering in ") + w.Name(t.Shelter) + " from " + w.Name(t.ShelterFrom)) + " (resumes once it has passed)"
                 : t.Sally != null ? "attacking the camp that besieges " + w.Name(t.Sally) + " out of his shelter there (resumes once the siege is over)"
                 : t.SupplyAt != null ? "buying food at " + w.Name(t.SupplyAt) + " (resumes after)"
                 : t.GoingBack ? "going back to " + (t.Stand.Place != null ? w.Name(t.Stand.Place) : "his post")
                 : RestsNow(t, w, out _) ? "holding where he is, away from " + (Named(w, w.S.PlayerParty) ?? "the enemy his army retreated from") + ", until " + Text.When(w.Party(t.Order.Party).RestsTill) + " (his army has retreated from him; then this order goes on)"
                 : st?.About != null ? Template.Fill(st.About, scope, v => Show(v, w)) : (t.State ?? "starting");
        }

        /// <summary>One order in force: who, what, what it is doing now and since when, its settings and what comes after.</summary>
        private static string Describe(ToolInstance t, World w)
        {
            var scope = new Scope(t, w);
            string doing = Doing(t, scope, w);
            var what = new StringBuilder(t.Def.Name);
            if (t.Order.At != null) what.Append(" " + w.Name(t.Order.At) + " [" + t.Order.At + "]");
            if (t.Order.Target != null) what.Append(" " + PartyText(t.Order.Target, w));
            if (t.Order.Lords.Count > 0) what.Append(" with " + string.Join(", ", t.Order.Lords.Select(p => PartyText(p, w))));
            // a number named for a limit, for food or for standing ready is said at its default too: a zero there is my word that he stays (Dec 30, OrderStarts)
            List<string> changed = t.Settings.Where(kv => t.Def.Settings.TryGetValue(kv.Key, out SettingDef sd) && (Math.Abs(sd.Default - kv.Value) > 1e-9 || OrderStarts.SaidAtDefault(t, kv.Key)))
                                             .Select(kv => kv.Key + " " + ToolDef.Num(kv.Value)).ToList();
            PartyRow me = w.Party(t.Order.Party);
            string army = me != null && me.ArmyLeader == me.Id
                ? "; leads an army of " + Text.N(World.MenOf(me)) + " men" + (scope.Get("army_coming") is double c && c > 0 ? " (" + c + " lords still coming)" : "")
                : "";
            return t.Order.LordName + " [" + t.Order.Lord + "]: " + what + (t.Order.ByItself != null ? " (not an order of yours: he " + (t.Def.Name == "hold" ? "holds" : "went on guard") + " by himself " + t.Order.ByItself + ")" : "") + ". Now " + doing + "; since " + Text.When(t.StateSince) + army
                   + (changed.Count > 0 ? "; settings " + string.Join(", ", changed) : "")
                   + (t.Order.Starts.Count > 0 ? " (" + OrderStarts.Said(t.Order.Starts, t.Order.Settings) + ")" : "")
                   + (t.Order.Then != null ? "; then " + ThenText(t.Order.Then, w) : "") + ".";
        }

        private static string ThenText(JObject then, World w)
        {
            string id = AgentChannel.Str(then["at"]) ?? AgentChannel.Str(then["target"]);
            // 0.25.0 (item 29): a party by its name, never its code alone
            string shown = id == null ? "" : w.Holding(id) != null ? " " + w.Name(id) + " [" + id + "]" : w.Party(id) != null || NamesSeen.ContainsKey(id) ? " " + PartyText(id, w) : " " + id;
            return ((string)then["do"] ?? "?") + shown + OrderStarts.SaidOf(then);
        }

        /// <summary>Every id the orders in force name, so the fog check knows the agent was shown them.</summary>
        public static IEnumerable<string> Ids(World w)
        {
            foreach (ToolInstance t in InForceOf(w))
            {
                yield return t.Order.Lord;
                if (t.Order.At != null) yield return t.Order.At;
                if (t.Order.Target != null) yield return w.Tag(t.Order.Target);
                foreach (string p in t.Order.Lords) yield return w.Tag(p);
                // the next orders it carries, as the agent wrote them (0.13.16: Dol Guldur's "Dramthak gather at Caradhras, then besiege
                // [castle_MM7]", Sirannon's id from its ally's joint plan, flagged every report from Nov 1, 16:32)
                for (JObject n = t.Order.Then; n != null; n = n["then"] as JObject)
                {
                    if (n["at"] is JValue at && at.Type == JTokenType.String) yield return (string)at;
                    if (n["target"] is JValue tg && tg.Type == JTokenType.String) yield return (string)tg;
                    if (n["lords"] is JArray ls) foreach (JToken l in ls) if (l.Type == JTokenType.String) yield return (string)l;
                }
            }
        }

        // ---------- what a tool's rules can read ----------

        private sealed class Scope : IScope
        {
            private readonly ToolInstance _t;
            private readonly World _w;

            public Scope(ToolInstance t, World w)
            {
                _t = t;
                _w = w;
            }

            private PartyRow Me => _w.Party(_t.Order.Party);

            /// <summary>The hours ahead a fight counts those who could join it: the order's join_hours (0.12.3).</summary>
            private double JoinHours => JoinHoursOf(_t);

            private string Id(object v) => v as string;
            private SettlementRow H(object v) => _w.Holding(v as string);

            /// <summary>What is worked out now is said to somebody, no rule goes by it: hours are the true ones then (HoursOf).</summary>
            public bool Telling;

            /// <summary>The hours since then, as a limit counts them: anew since his order's own step at the player rested last (CountsFrom), and none meanwhile.</summary>
            private double HoursOf(double since)
            {
                double from = Telling ? since : CountsFrom(_t, since);
                return from > since ? Math.Max(0, _w.Hours - from) : _w.Hours - since;
            }

            private double ArmyCount(bool comingOnly)
            {
                PartyRow me = Me;
                if (me == null || me.ArmyLeader != me.Id) return 0;
                int n = 0;
                foreach (PartyRow r in _w.S.Parties)
                    if (r.ArmyLeader == me.Id && (!comingOnly || (!r.Attached && r.Id != me.Id))) n++;
                return n;
            }

            public object Get(string name)
            {
                PartyRow me = Me;
                switch (name.ToLowerInvariant())
                {
                    case "me": return _t.Order.Party;
                    case "at": return _t.Order.At;
                    case "target": return _t.Memory.TryGetValue("target", out object m) ? m : _t.Order.Target;
                    case "strength": return World.StrengthOf(me);
                    case "men": return (double)World.MenOf(me);
                    case "ranks": return me != null && me.SizeLimit > 0 ? (double)me.Men / me.SizeLimit : 1.0;
                    case "wounded": return me != null && me.Men + me.Wounded > 0 ? (double)me.Wounded / (me.Men + me.Wounded) : 0.0;
                    case "food_days": return me != null && me.FoodDays >= 0 ? (double)me.FoodDays : (object)null;
                    // map units an hour over a day, night counted, by the game's marching rules (0.11.6: defend's early shelter)
                    case "pace": return me != null ? _w.PerHour(me) : (object)null;
                    case "hours_in_state": return HoursOf(_t.StateSince);
                    // after a rest it stands at 1 at least: the first hour is for the other lords of the same answer, and he weighs the fight again before he moves (Anew)
                    case "hours_running": return !Telling && CountsFrom(_t, _t.Started) > _t.Started && !_t.Memory.ContainsKey(RestsKey) ? Math.Max(1, HoursOf(_t.Started)) : HoursOf(_t.Started);
                    // Dec 7 (KNOWN-FAULTS 8, run 20261205-1200-C2: Alenon led an army of about 1,750 under a guard order for 16 days and never weighed an enemy):
                    // marching in another lord's army (or called into it, on his way); an army's own leader is not in_army (leads_army says he leads one)
                    case "in_army": return me?.ArmyLeader != null && me.ArmyLeader != me.Id;
                    case "leads_army": return me != null && me.ArmyLeader == me.Id;
                    case "army_lords": return ArmyCount(false);
                    case "army_coming": return ArmyCount(true);
                    case "army_complete": return me != null && me.ArmyLeader == me.Id && ArmyCount(true) == 0 && ArmyCount(false) > 1;
                    case "army_joining": return (double)ById.Values.Count(x => x.Def.Name == "join" && x.Order.Target == _t.Order.Party);
                    case "in_settlement": return me?.InSettlement != null;
                    // module 0.27.7: the holding he has stayed inside (none when not inside one), and the hours there with no siege of it and no battle of his
                    case "idle_at": return me?.InSettlement != null && me.InSettlement == _t.IdleAt ? _t.IdleAt : null;
                    case "idle_hours": return me?.InSettlement != null && me.InSettlement == _t.IdleAt && !double.IsNaN(_t.IdleSince) ? _w.Hours - _t.IdleSince : 0.0;
                    case "besieging": return me?.Besieging != null;
                    case "raiding": return me?.Raiding != null;
                    case "in_battle": return me != null && me.InBattle;
                    // 0.13: the order's lords and places as lists
                    case "lords": return _t.LordsList ?? (_t.LordsList = _t.Order.Lords.Cast<object>().ToList());
                    case "places": return _t.PlacesList ?? (_t.PlacesList = _t.Order.Places.Cast<object>().ToList());
                    case "now": return _w.Hours;
                    // 0.13: his money and his loot, the last stop's recruits and sale while this order ran, the move arrived, the day
                    case "gold": return me != null && me.Gold >= 0 ? (double)me.Gold : (object)null;
                    case "loot_value": return me != null ? (double)me.Loot : (object)null;
                    case "prisoners": return me != null ? (double)me.Prisoners : (object)null;
                    case "ransom": return me != null ? (double)me.Ransom : (object)null;
                    case "wage_cap_reached": return me != null && me.WageCap >= 0 && me.Wages >= me.WageCap;
                    case "ranks_full": return me != null && me.SizeLimit > 0 && me.Men >= me.SizeLimit;
                    case "recruited_last": return me != null && !double.IsNaN(me.RecruitedLastHours) && me.RecruitedLastHours >= _t.Started - 0.01 ? (double)me.RecruitedLast : 0.0;
                    case "sold_last": return me != null && !double.IsNaN(me.SaleHours) && me.SaleHours >= _t.Started - 0.01 ? (double)me.SaleGold : 0.0;
                    case "arrived": return Arrived(_t, me, _w);
                    case "clan_gold": { ClanRow c = me?.Clan != null ? _w.S.Clans?.FirstOrDefault(x => x.Id == me.Clan) : null; return c != null && c.Gold >= 0 ? (double)c.Gold : (object)null; }
                    case "hour_of_day": return Math.Floor(((_w.Hours % 24) + 24) % 24);
                    case "day": return Math.Floor(_w.Hours / 24);
                    // 0.16: nothing keeps him from paying for a recruit now (his wage cap, his gold, his clan's purse; Offers.Bar)
                    // the ten orders of Dec 24: whether his food is low by the measure every order's food rule goes by (Supply), and the order's next order in words, in full
                    case "food_low":
                        {
                            if (me == null || me.FoodDays < 0) return null;
                            _w.FoodMarket(me, FailedFor(_t.Order.Party, _w.Hours), out double hours);
                            return me.FoodDays < 1.5 + (double.IsNaN(hours) ? 0 : hours / 24);
                        }
                    case "next_order": return _t.Order.Then != null ? OrderInFull(_t.Order.Then) : null;
                    case "can_recruit": return me != null && me.Gold >= 0 ? me.RecruitBar == null : (object)null;
                    case "left": if (GuardOrHarass(_t) && Rests(_t, _w) && _t.Memory.TryGetValue("left", out object left) && left is Dictionary<string, object> alone) return Left(alone, me.RestsTill); break;
                }
                if (_t.Settings.TryGetValue(name, out double v)) return v;
                if (_t.Memory.TryGetValue(name, out object o)) return o;
                return null;
            }

            /// <summary>
            /// Whom a guard or harasser leaves alone (his order's table, each with its hour), the player and those attacked together with him among them until his army has kept away from him long enough
            /// (Dec 30, battle-retreat.goes-away). Not written into the table: a new number for the order, or a load of an earlier save, ends it at once.
            /// </summary>
            private Dictionary<string, object> Left(Dictionary<string, object> own, double till)
            {
                var table = new Dictionary<string, object>(own, StringComparer.OrdinalIgnoreCase);
                foreach (string id in _w.HisSide()) if (!(table.TryGetValue(id, out object until) && Expr.Number(until) > till)) table[id] = till;
                return table;
            }

            private static object OffersAt(PartyRow r, string place) => r?.Offers != null && place != null && r.Offers.TryGetValue(place, out int n) ? (double)n : (object)null;

            private bool Close(string a, string b, double r)
            {
                if (a == null || b == null || double.IsNaN(r)) return false;
                double d = _w.Distance(a, b);
                return !double.IsNaN(d) && d <= r;
            }

            /// <summary>A fight weighed (0.16, fight_hours and fight_odds): the hours to reach it, the battle's own hours, the enemy there by its middle and its end, and our side.</summary>
            internal sealed class Fight
            {
                public double Reach, Hours, Mid, End, Ours, Odds;
            }

            /// <summary>
            /// How long a battle between two strengths lasts, by the game's own pace of battle, in hours (the lieutenant's reckoning in its guard loop, test A1, Nov 6:
            /// rounds of strikes, each side's blows growing with its numbers more slowly past 1,600, a round every 40 minutes or so, at most a day).
            /// </summary>
            internal static double BattleHours(double enemy, double ours)
            {
                if (!(enemy > 0) || !(ours > 0)) return 1;
                double K(double x) => x < 1600 ? 20 * (400 + 3 * x) / (1200 + x) : 80 * (6400 + 3 * x) / (19200 + x);
                return 1 + 0.67 * Math.Min(24, Math.Min(0.44 * enemy / K(ours), 0.8 * ours / K(enemy)));
            }

            /// <summary>
            /// One weighing of a fight for every order (0.16, idea B, from the lieutenant's guard loop): for an enemy party, the march to it, the battle's
            /// own hours, and the enemy strength there by the middle and by the end of it: the party with everyone who could join it within join_hours, and,
            /// for the besiegers of a holding of ours or a party at the place it heads for, every enemy lord and army due there by then (5 near); bandits by
            /// their own strength. Against our side there: the side's strength, and for a siege of ours the defenders inside who would sally out. For a holding
            /// a camp of ours besieges, the relief that could reach the camp by the end of the battle it would bring, against our side in the siege.
            /// </summary>
            // Dec 7: each fight weighed once a step (fight_hours, fight_odds and fight_side ask the same weighing in one hour's rules)
            private readonly Dictionary<string, Fight> _fights = new Dictionary<string, Fight>(StringComparer.Ordinal);

            // Dec 7: a target picked once a step (a rule names its pick several times: the test, the area, passed and spurned, and the set)
            private Dictionary<string, object> _picks;

            private object Picked(string key, Func<object> pick)
            {
                if (_picks == null) _picks = new Dictionary<string, object>(StringComparer.Ordinal);
                if (_picks.TryGetValue(key, out object kept)) return kept;
                object v = pick();
                _picks[key] = v;
                return v;
            }

            /// <summary>The odds of a fight with this enemy (fight_odds), and our side in it (fight_side), for the rules every order carries; no such fight: never at any bar.</summary>
            internal double OddsAt(string foe) => Weigh(foe)?.Odds ?? double.PositiveInfinity;
            internal double SideAt(string foe, List<PartyRow> with = null)
            {
                if (with == null) return Weigh(foe)?.Ours ?? 0;
                return Me is PartyRow me && _w.Party(foe) is PartyRow f ? OpenFight(me, f, with).Ours : World.StrengthOf(Me);
            }

            private Fight Weigh(string foe)
            {
                if (foe == null) return null;
                // an order tried out at a siege of ours (WouldGo): the fight there is the one it is tried with
                if (_given != null && AtOurSiege(foe, out SettlementRow tried, out _) && tried.Id == _givenAt) return _given;
                if (_fights.TryGetValue(foe, out Fight kept)) return kept;
                Fight f = WeighNow(foe);
                _fights[foe] = f;
                return f;
            }

            private Fight WeighNow(string foe)
            {
                PartyRow me = Me;
                if (me == null || foe == null) return null;
                double Num(object o) { double n = Expr.Number(o); return double.IsNaN(n) ? 0 : n; }
                SettlementRow camp = _w.Holding(foe);
                if (camp != null)
                {
                    double near = _t.Settings.TryGetValue("relief_radius", out double rr) ? rr : 5;
                    // module 0.24.3: our side is the camp as it stands (camp_strength), not the lords still on their way; and the garrison and the lords inside
                    // come out to join the relief once they and it together are more than 1.5 times the camp (the game's sally beside a relief)
                    bool camped = _w.CampStrength(camp.Id) > 0;
                    double ours0 = camped ? Num(Call("camp_strength", new object[] { camp.Id })) : Num(Call("side_strength", new object[] { camp.Id }));
                    // 0.25.0 (item 3, run 20261125-2341-C2: on day 166 at Lasgalor only Val's 191 men had camped, and all 13 lords, 8,622 men, withdrew at "492% of your
                    // side's 8,622"): while the camp forms, our side is the larger of the lords camped and this siege's lords within 6 of it, the figure the order prints
                    if (camped) ours0 = Math.Max(ours0, Num(Call("mates_strength", new object[] { camp.Id, 6.0 })));
                    double sally = camped ? _w.SallyStrength(camp) : 0;
                    double With(double relief, double ours) => relief > 0 && relief + sally > World.SallyRatio * Math.Max(1, ours) ? relief + sally : relief;
                    List<World.Comer> coming = _w.ReliefComing(camp.Id, near);
                    double first = coming.Where(c => !double.IsNaN(c.Eta)).Select(c => c.Eta).DefaultIfEmpty(double.NaN).Min();
                    if (coming.Count == 0 || double.IsNaN(first)) return new Fight { Ours = ours0, Odds = 0, Hours = 0, Reach = double.NaN };
                    // 0.25.7 (Nov 28, run 20261127-1453-C2, day 153: at Shúrdmúl only Kisha's 1.2k had camped when Goksun's relief of 4.3k came, while the siege's
                    // 16 other lords, about 4.5k, were still on their way beyond 6, so the siege was lifted on Kisha alone): this siege's lords on their way count
                    // too once they can reach the camp by the middle, or the end, of the battle the relief would bring, the window its own joiners are counted in
                    double OursBy(double hrs) => camped ? ours0 + SiegeLordsComing(camp, hrs) : ours0;
                    double o0 = OursBy(first + 0.01);
                    double e0 = With(_w.ReliefWithin(camp.Id, first + 0.01, near), o0);
                    double hours = BattleHours(e0, o0);
                    double oMid = OursBy(first + hours / 2), oEnd = OursBy(first + hours);
                    double mid = With(_w.ReliefWithin(camp.Id, first + hours / 2, near), oMid), end = With(_w.ReliefWithin(camp.Id, first + hours, near), oEnd);
                    double odds = Math.Max(mid / Math.Max(1, oMid), end / Math.Max(1, oEnd));
                    // module 0.27.0 (Nov 30, run 20261129-1125-C2 at Caras Laerolin: 41 Dol Guldur lords gathered about 5 from the walls and struck together): the
                    // worse of two ways the relief may come, the battle the first of them would bring (above), or all of it holding back and striking together once
                    // the last of those within relief_radius or heading for it is there, against our side by then
                    double lastIn = coming.Where(c => !double.IsNaN(c.Eta) && !double.IsInfinity(c.Eta)).Select(c => c.Eta).DefaultIfEmpty(double.NaN).Max();
                    if (!double.IsNaN(lastIn) && lastIn > first + hours)
                    {
                        double oAll = OursBy(lastIn + 0.01), all = With(_w.ReliefWithin(camp.Id, lastIn + 0.01, near), oAll);
                        if (all / Math.Max(1, oAll) > odds) { odds = all / Math.Max(1, oAll); mid = end = all; oMid = oAll; }
                    }
                    return new Fight { Reach = first, Hours = hours, Mid = mid, End = end, Ours = oMid, Odds = odds };
                }
                // a siege of a castle or town of ours is weighed by the ontology's rules (relief-together)
                if (AtOurSiege(foe, out SettlementRow held, out PartyRow leader)) return WeighAtSiege(held, leader);
                PartyRow f = _w.Party(foe);
                if (f == null && !(_w.KnownStrength(foe) > 0)) return null;
                // the human player's battles are fought on the spot (0.17.3): his side is he (his army) and the enemies within the ring of him, ours the lords
                // within the ring of this one and those sent at him who close in to strike with him; nobody else arrives, however long it lasts
                if (_w.InPerson(foe))
                {
                    string lead = _w.Lead(f)?.Id ?? foe;
                    double theirs0 = _w.RingEnemy(foe), ours0 = _w.RingSide(me) + PartnerStrength(_w, _t, lead, me);
                    double pace0 = _w.PerHour(me), d0 = _w.Distance(me.Id, lead);
                    double hours0 = BattleHours(theirs0, ours0);
                    return new Fight { Reach = double.IsNaN(d0) || !(pace0 > 0) ? 0 : d0 / pace0, Hours = hours0, Mid = theirs0, End = theirs0, Ours = ours0, Odds = theirs0 / Math.Max(1, ours0) };
                }
                if (f != null && !AtFriendlySiege(_w, _w.Lead(f) ?? f)) return OpenFight(me, _w.Lead(f) ?? f);
                double pace = _w.PerHour(me), d = _w.Distance(me.Id, foe);
                double reach = double.IsNaN(d) || !(pace > 0) ? 0 : d / pace;
                // module 0.33.0: a bandit hideout is fought as a band is (World.KnownHideouts): every band inside it on its side, and the bands that could reach it
                bool bandit = f?.Kind == "bandit" || f?.Kind == "hideout";
                // the besiegers of a holding of ours (or an ally's), else a party at the place it heads for: the enemies due there count too
                SettlementRow sieged = f?.Besieging != null ? _w.Holding(f.Besieging) : null;
                bool relief = sieged != null && (sieged.Faction == _w.Realm || _w.Ally(sieged.Faction));
                string place = relief ? sieged.Id : null;
                if (place == null && Call("toward_of", new object[] { foe }) is string to && Num(Call("distance", new object[] { foe, to })) <= 3) place = to;
                double company = Num(Call("company", new object[] { foe }));
                double At(double t)
                {
                    // 0.25.5: a band's fight draws no enemy lord (bandits are at war with every realm), only other bands that reach it while it lasts (World.BandsReaching)
                    if (bandit) return Num(Call("strength_of", new object[] { foe })) + _w.BandsReaching(foe, Math.Max(0, t - reach));
                    double due = place == null ? 0 : _w.ReliefWithin(place, t, 5);
                    return relief ? Math.Max(company, Math.Max(_w.SiegeStrength(sieged) ?? 0, due)) : Math.Max(company, due);
                }
                double ours = Num(Call("side_strength", new object[] { foe }));
                if (relief) ours = Math.Max(ours, _w.ReliefStrength(sieged, World.StrengthOf(me), me.Id));
                // 0.25.2 (Nov 27, run 20261126-1838-C2, day 106: lords sent at Lorgath's army in one answer each broke off within two hours, at 415-746% of
                // himself; the agent wrote "engage weighs each lord ALONE" and took to "never break off, no caution"): the lords holding an order against the
                // same foe count if they can be at him by the time this lord is there and the join hours on top, the window the foe's own joiners are counted in
                // (to the battle's middle and end); before, only those within join_hours of him now counted
                double group = GroupAt(foe, f, reach + JoinHours);
                if (group > 0) ours = Math.Max(ours, World.StrengthOf(me) + group);
                // 0.25.1 (Nov 26, run 20261126-1838-C2, day 32): a foe already fighting our side or an ally's: the lord comes into that very battle, so our side is
                // the side fighting it now with him, and the foe's side is at least what fights for it now. Three small lords sent at Lorgath while 53 of ours fought
                // his siege camp broke off at "1,164% of your side's 1,596" (and 3,775% and 6,610%): the strike lords' orders named Dûglarshun, not Lorgath, so
                // the friends' count left them out. The same blind spot stopped the Imnagath relief in run 20261125-2341-C2.
                double theirsNow = 0;
                BattleRow fought = _w.BattleOf(foe);
                bool? foeAttacks = fought == null ? null : World.SideIn(fought, foe) ?? World.SideIn(fought, f?.ArmyLeader);
                if (foeAttacks != null)
                {
                    BattleSideRow usSide = foeAttacks.Value ? fought.Defenders : fought.Attackers, themSide = foeAttacks.Value ? fought.Attackers : fought.Defenders;
                    if (OursInBattle(usSide))
                    {
                        ours = Math.Max(ours, SideNow(usSide) + World.StrengthOf(me));
                        theirsNow = SideNow(themSide);
                    }
                }
                double e = Math.Max(At(reach), theirsNow), b = BattleHours(e, ours), m = Math.Max(At(reach + b / 2), theirsNow), last = Math.Max(At(reach + b), theirsNow);
                return new Fight { Reach = reach, Hours = b, Mid = m, End = last, Ours = ours, Odds = Math.Max(m, last) / Math.Max(1, ours) };
            }

            // ontology:begin any-order
            /// <summary>
            /// A fight in the open (orders.our-side, orders.their-side, orders.odds). Our side: he, those who ride with him, our lords going at the same enemy who are there before the fight should be
            /// over, and those the rule for help would send there in time (Reserves: each counts in one place only); in a battle fought already, those in it and those riding to it. Theirs: the enemy
            /// with everyone who could join him within join_hours, or due at the place he is close to, by the fight's middle and by its end, the worse.
            /// </summary>
            private Fight OpenFight(PartyRow me, PartyRow foe, List<PartyRow> with = null) => Built(() => InTheOpen(me, foe, with ?? new List<PartyRow>()));

            /// <summary>Work that every order's weighing needs is not an agent's own order's (SlowMs), whoever comes to it first.</summary>
            private static T Built<T>(Func<T> work)
            {
                long mark = Stopwatch.GetTimestamp(), before = Shared;
                try { return work(); }
                finally { Shared = before + Stopwatch.GetTimestamp() - mark; }   // what was added within is in it already
            }

            private Fight InTheOpen(PartyRow me, PartyRow foe, List<PartyRow> with)
            {
                double pace = _w.PerHour(me), d = _w.Distance(me.Id, foe.Id);
                double reach = double.IsNaN(d) || !(pace > 0) ? 0 : d / pace, ours = World.StrengthOf(me), theirsNow = 0;
                var counted = new HashSet<string>(StringComparer.Ordinal) { (_w.Lead(me) ?? me).Id };
                void Count(PartyRow r) { if (!counted.Add(r.Id)) return; with.Add(r); ours += World.StrengthOf(r); }
                foreach (PartyRow r in Riders(_w, me)) Count(r);
                Reserves help = ReservesOf(_w);
                if (OursAgainst(_w, foe) is BattleRow fought)
                {
                    bool attacks = (World.SideIn(fought, foe.Id) ?? World.SideIn(fought, foe.ArmyLeader)) == true;
                    // he comes into that very battle: our side is the side fighting it now, him and everyone who rides to it; the foe's is at least what fights for it now
                    BattleSideRow us = attacks ? fought.Defenders : fought.Attackers;
                    foreach (string id in us.Parties) counted.Add(id);
                    ours += SideNow(us);
                    theirsNow = SideNow(attacks ? fought.Attackers : fought.Defenders);
                    ReliefPlan plan = ReliefPlans(_w).FirstOrDefault(p => p.Battle.Key == fought.Key);
                    if (plan != null) foreach (Helper h in plan.Kept.Concat(plan.Sent)) Count(h.Row);
                }
                else
                {
                    help.Attacks.TryGetValue(foe.Id, out Attack under);
                    double lasts = BattleHours(TheirSide(_w, foe, JoinHours, reach, reach), ours + (under?.Goers.Where(g => !counted.Contains(g.Row.Id)).Sum(g => g.Strength) ?? 0));
                    if (under != null) foreach (Helper g in under.Goers) if (g.Hours <= reach + lasts) Count(g.Row);
                    if (under != null) foreach (Helper h in under.Sent) Count(h.Row);
                    else if (foe.Besieging == null)   // nobody counts beforehand at a siege camp, whoever's place it is (orders.helps-at-camps)
                    {
                        var fray = new Fray();
                        Runner.InTheOpen(_w, fray, foe, JoinHours, reach, ours);
                        foreach (Helper h in WouldBeSent(_w, fray, counted, foe.Id).ToList()) Count(h.Row);
                    }
                }
                double At(double t) => Math.Max(TheirSide(_w, foe, JoinHours, reach, t), theirsNow);
                double b = BattleHours(At(reach), ours), mid = At(reach + b / 2), end = At(reach + b);
                return new Fight { Reach = reach, Hours = b, Mid = mid, End = end, Ours = ours, Odds = Math.Max(mid, end) / Math.Max(1, ours) };
            }
            // ontology:end any-order

            // ontology:begin relief-together
            /// <summary>One of our lords who goes to a siege camp: his running order (none for one who fights there without one), his party (an army once, by its leader), the hours until he is
            /// there, his strength, the lord he rides with, when his order is to follow or join one, and until when he counts: one who fights there now, or rides to that fight by the rule that sends
            /// lords to one another's fights, only for those who are there before it should end. As: his order as this hour's help, shelter and food leave it (Ask).</summary>
            private sealed class Goer
            {
                public ToolInstance Order, As;
                public PartyRow Row;
                public string With;
                public double At = double.NaN, Until = double.PositiveInfinity;
                public bool There, Asked;
                public string Party => Row.Id;
                public double Strength => World.StrengthOf(Row);
            }

            /// <summary>
            /// A siege of a castle or town of ours, the same for every lord who weighs it: where the camp's leader stands, the camp, the enemies who could join its battle (Always: within
            /// Library.EnemyHours of it, whatever they do, or fighting there now; the others are heading for the place or within Library.CloseBy of it, and count once they can be there), and the
            /// battle fought there now.
            /// </summary>
            private sealed class Siege
            {
                public SettlementRow Place;
                public PartyRow Leader;
                public double Camp;
                public readonly List<(double At, double Strength, bool Always)> Comers = new List<(double, double, bool)>();
                /// <summary>A battle at the camp with our side in it: our lords in the field there (by their armies' leaders), our allies' there, and who has come out from inside.</summary>
                public readonly List<PartyRow> Fighting = new List<PartyRow>();
                public double Allies, FromInside;
                /// <summary>That battle, and the hours until it should be over (NaN: not reckoned yet).</summary>
                public BattleRow Fought;
                public double Ends = double.NaN;
                /// <summary>The enemies who count whatever the hour: the camp, and those who could join its battle.</summary>
                public readonly HashSet<string> Enemies = new HashSet<string>(StringComparer.Ordinal);
                /// <summary>The garrison and the lords inside, and what each of those lords is of it.</summary>
                public double Inside;
                public readonly Dictionary<string, double> InsideOf = new Dictionary<string, double>(StringComparer.Ordinal);
                /// <summary>Who goes to it in this hour (WhoGoes), once asked for, and every lord ordered to follow or join another, whoever that is.</summary>
                public List<Goer> Goers, Riders;

                /// <summary>Their side by an hour of the battle.</summary>
                public double By(double t) { double sum = Camp; foreach (var c in Comers) if (c.Always || c.At <= t) sum += c.Strength; return sum; }
                /// <summary>The enemies at the camp by an hour, whom the defenders are weighed against.</summary>
                public double There(double t) { double sum = Camp; foreach (var c in Comers) if (c.At <= t) sum += c.Strength; return sum; }
            }

            // each siege of ours read, and who goes to it worked out, once for an hour's world: every lord there asks every hour
            [ThreadStatic] private static World _siegesOf;
            [ThreadStatic] private static Dictionary<string, Siege> _sieges;
            // each lord's order as the rules every order carries will leave it this hour (Hour), asked once whoever counts him
            [ThreadStatic] private static Dictionary<int, ToolInstance> _hour;

            /// <summary>The time spent on what every lord at a siege shares, whoever asks for it first: never counted as an agent's own order's (SlowMs).</summary>
            [ThreadStatic] internal static long Shared;

            /// <summary>An order tried out: the fight at this place is the one given, and nobody else is asked in turn.</summary>
            private Fight _given;
            private string _givenAt;

            /// <summary>
            /// Is this one of the besiegers of a castle or town of ours? The place, and the camp's leader: whichever of them is named, the fight is one. Not a camp the human player leads: his
            /// battles are fought on the spot, and weighed as they always were.
            /// </summary>
            private bool AtOurSiege(string foe, out SettlementRow place, out PartyRow leader)
            {
                place = null;
                leader = null;
                PartyRow f = _w.Party(foe);
                if (f == null) return false;
                f = _w.Lead(f) ?? f;
                SettlementRow h = _w.Holding(f.Besieging);
                if (h == null || h.Faction != _w.Realm || !World.IsFort(h) || !_w.HostileFaction(f.Faction)) return false;
                PartyRow head = _w.Party(h.Besieger);
                head = _w.Lead(head) ?? head;
                if (head == null || head.Besieging != h.Id) head = f;
                if (_w.InPerson(head.Id)) return false;
                place = h;
                leader = head;
                return true;
            }

            /// <summary>Is it a party of this siege's camp?</summary>
            private bool Of(Siege s, string party) => party != null && AtOurSiege(party, out SettlementRow at, out _) && at.Id == s.Place.Id;

            /// <summary>The hours until a party is at the camp, ours and the enemy's by the same clock: each at his own pace on the way he would take; +inf when he cannot get there.</summary>
            private double HoursToCamp(Common.ClockParty sp, SettlementRow h, PartyRow leader)
            {
                Common.MarchTime m = sp == null ? null : _w.MarchTo(sp, h, leader.X, leader.Y);
                return m != null && m.Reached ? m.Hours : double.PositiveInfinity;
            }

            private Siege SiegeAt(SettlementRow h, PartyRow leader)
            {
                if (!ReferenceEquals(_siegesOf, _w) || _sieges == null)
                {
                    _siegesOf = _w;
                    _sieges = new Dictionary<string, Siege>(StringComparer.Ordinal);
                    _hour = new Dictionary<int, ToolInstance>();
                }
                if (_sieges.TryGetValue(h.Id, out Siege s)) return s;
                s = new Siege { Place = h, Leader = leader, Camp = _w.SiegeStrength(h) ?? World.StrengthOf(leader), Inside = _w.InsideStrength(h) ?? 0 };
                foreach (PartyRow r in _w.S.Parties)
                    if (r.InSettlement == h.Id) s.InsideOf[r.Id] = s.Inside - (_w.InsideStrength(h, r.Id) ?? 0);
                HashSet<string> seen = s.Enemies;
                Fighting(s);
                foreach (PartyRow e in _w.Enemies)
                {
                    if (e.Besieging == h.Id) { seen.Add(e.Id); continue; }
                    if (seen.Contains(e.Id) || !_w.CanReachWithin(_w.SeenOf(e), leader.X, leader.Y, Library.EnemyHours.Default, out _)) continue;
                    double at = HoursToCamp(_w.SeenOf(e), h, leader);
                    if (at <= Library.EnemyHours.Default && seen.Add(e.Id)) s.Comers.Add((at, World.StrengthOf(e), true));
                }
                foreach (World.Comer c in _w.ReliefComing(h.Id, Library.CloseBy.Default))
                    if (!seen.Contains(c.Id)) s.Comers.Add((HoursToCamp(_w.InView(c.Id) ? _w.SeenOf(_w.Party(c.Id)) : _w.SeenEarlier(c.Id), h, leader), c.Strength, false));
                return _sieges[h.Id] = s;
            }

            /// <summary>The battle fought at the camp now, if our side is in it: who is there on either side, each party by its own strength, an army once.</summary>
            private void Fighting(Siege s)
            {
                BattleRow b = _w.BattleOf(s.Leader.Id);
                bool? attacks = b == null ? null : World.SideIn(b, s.Leader.Id);
                if (attacks == null) return;
                BattleSideRow us = attacks.Value ? b.Defenders : b.Attackers, them = attacks.Value ? b.Attackers : b.Defenders;
                if (!OursInBattle(us)) return;
                s.Fought = b;
                foreach (string id in them.Parties)
                    if (_w.Party(id) is PartyRow e && !e.Attached && e.Besieging != s.Place.Id && s.Enemies.Add(e.Id)) s.Comers.Add((0, World.StrengthOf(e), true));
                // from inside: the lords of the place who are in it, and, when its garrison or militia is, the men no lord there leads
                bool walls = us.SettlementLed || us.Leader == s.Place.Id;
                int led = 0;
                foreach (string id in us.Parties)
                {
                    PartyRow r = _w.Party(id);
                    if (r == null) continue;
                    if (r.Kind != "lord") { walls |= r.Kind == "garrison" || r.Kind == "militia"; continue; }
                    led += r.Men;
                    if (r.Attached) continue;
                    if (r.InSettlement == s.Place.Id) s.FromInside += World.StrengthOf(r);
                    else if (r.Faction == _w.Realm) s.Fighting.Add(r);
                    else s.Allies += World.StrengthOf(r);
                }
                if (walls) s.FromInside += Math.Max(0, us.Healthy - led) * (double)us.Power;
            }

            /// <summary>
            /// The fight at a siege of ours for one lord with those who go: he counts those of them who would be there in time for each other. The battle is one for all who count each other,
            /// and so for a row of lords each in time for the next: it begins when the last of them is there, against the enemies there by its middle and by its end. The defenders inside come out
            /// when he, those he counts and they are over World.SallyRatio times the enemies at the camp when it begins (game.defenders-come-out).
            /// </summary>
            private Fight FightAt(Siege s, Goer one, List<Goer> battle)
            {
                double inside = s.Inside - (s.InsideOf.TryGetValue(one.Party, out double own) ? own : 0), all = 0, side = one.Strength, start = 0;
                foreach (Goer g in battle)
                {
                    double his = g.Strength;
                    all += his;
                    start = Math.Max(start, g.At);
                    if (g != one && InTime(one, g) && one.At <= g.Until) side += his;
                }
                // those who fight there now beside our lords: our allies' in the field, and those who have come out from inside
                bool now = s.Fought != null && (one.There || (one.At <= Library.HoursBehind.Default + 1e-6 && one.At <= s.Ends));
                double Side(double lords) => lords + (now ? s.Allies : 0) + Math.Max(lords + inside > World.SallyRatio * s.There(start) ? inside : 0, now ? s.FromInside : 0);
                double hours = BattleHours(s.By(start), Side(all)), mid = s.By(start + hours / 2), end = s.By(start + hours), ours = Side(side);
                return new Fight { Reach = one.At, Hours = hours, Mid = mid, End = end, Ours = ours, Odds = Math.Max(mid, end) / Math.Max(1, ours) };
            }

            /// <summary>Those who go, sorted into their battles: a lord is in one with every other he counts or who counts him, and so with those they count.</summary>
            private static List<List<Goer>> Battles(IEnumerable<Goer> going)
            {
                var battles = new List<List<Goer>>();
                List<Goer> left = going.OrderByDescending(g => g.At).ToList();
                while (left.Count > 0)
                {
                    var battle = new List<Goer> { left[left.Count - 1] };
                    left.RemoveAt(left.Count - 1);
                    for (int i = 0; i < battle.Count; i++)
                        for (int j = left.Count - 1; j >= 0 && left[j].At - battle[i].At <= Library.HoursBehind.Default + 1e-6; j--)
                            if (InTime(battle[i], left[j]) && (battle[i].At <= left[j].Until || left[j].At <= battle[i].Until)) { battle.Add(left[j]); left.RemoveAt(j); }
                    battles.Add(battle);
                }
                return battles;
            }

            /// <summary>Do two lords count each other, by when they would be at the camp?</summary>
            private static bool InTime(Goer a, Goer b) => Math.Abs(a.At - b.At) <= Library.HoursBehind.Default + 1e-6;

            /// <summary>Is he on his way to this camp to fight it: the move he is making goes at it?</summary>
            private bool OnHisWay(ToolInstance o, Siege s) => MoveNow(o, out Move m) && m.Verb == "engage" && Of(s, m.Party);

            /// <summary>Has one of the rules every order carries taken him elsewhere: a shelter, a food trip, a ride to another fight?</summary>
            private bool Held(ToolInstance o, Siege s) => o.Finished || o.Shelter != null || o.SupplyAt != null || (o.ReliefOf != null && !Of(s, o.ReliefTarget));

            /// <summary>
            /// Could this order bring its lord to the camp, by what it is for, with nothing else holding him (null: no)? It sends him there (its target, or the party his move goes at, is of the
            /// camp), it waits to break that siege (relieve there, or one an agent wrote), it guards the place, or it has him ride with another lord. Whether he goes is for his own odds to say
            /// (WouldGo), or for the lord's he rides with. Held: by a battle elsewhere, a raid, the safety rule's shelter, a food trip, a ride to another fight, or the walls of a besieged castle or
            /// town he is in; of this very place he is one of the defenders. One marching in an army counts with its leader. A lord with no order of ours does not come: the game may turn him round.
            /// </summary>
            private Goer Comes(ToolInstance o, Siege s)
            {
                if (o.Def == null || Held(o, s)) return null;
                bool ours = o.Def.Author == "ours";
                bool Is(string tool) => ours && string.Equals(o.Def.Name, tool, StringComparison.OrdinalIgnoreCase);
                bool rides = Is("follow") || Is("join");
                if (!rides && ours && !(o.Order.At == s.Place.Id && (Is("relieve") || Is("defend"))) && !Of(s, o.Order.Target) && !(MoveNow(o, out Move m) && Of(s, m.Party))) return null;
                PartyRow r = _w.Party(o.Order.Party);
                if (r == null || r.Faction != _w.Realm || r.Kind != "lord" || r.Attached || r.InBattle || r.Raiding != null) return null;
                if (r.InSettlement != null && _w.Besieged(_w.Holding(r.InSettlement))) return null;
                PartyRow with = rides ? _w.Party(o.Order.Target) : null;
                return rides && with == null ? null : new Goer { Order = o, As = o, Row = r, With = with == null ? null : (_w.Lead(with) ?? with).Id };
            }

            /// <summary>
            /// Who goes to the camp, the same answer for everyone who asks in this hour: all who could, less those whom the rules every order carries take elsewhere in this hour, and less, one
            /// after another, each whom his own order would not send with those left (Settle), and less the late, whom the others would wait for at home (InGoodTime). So nobody is counted who
            /// stays, and nobody sets out on the strength of one who does. One who sets out later in the hour, though the others did not count on him, changes nothing for those who were
            /// counted; only one of them who is held after all has it worked out anew.
            /// </summary>
            private List<Goer> WhoGoes(Siege s)
            {
                if (_given == null && s.Goers != null && s.Goers.All(g => g.There || !Held(g.Order, s))) return s.Goers;
                bool anew = s.Goers != null;
                if (s.Fought != null && double.IsNaN(s.Ends))
                {
                    // when the fight there should be over, with the riders on their way to it (the help rule's own reckoning), else by the battle's clock
                    double left = ReliefPlans(_w).FirstOrDefault(p => p.Battle.Key == s.Fought.Key)?.Lasts ?? HoursLeft(s.Fought, _w);
                    s.Ends = double.IsNaN(left) ? double.PositiveInfinity : left;
                }
                List<Goer> pool = s.Fighting.Select(r => new Goer { Row = r, At = 0, Until = s.Ends, There = true }).ToList();
                if (_given != null) return pool;
                var parties = new HashSet<string>(pool.Select(g => g.Party), StringComparer.Ordinal);
                List<Goer> could = ById.Values.Select(o => Comes(o, s)).Where(g => g != null && parties.Add(g.Party)).ToList();
                s.Riders = could.Where(g => g.With != null).ToList();
                // an order's first look, in the hour it is given: the others look again only at the next hour, so only those already on their way count beside him
                if (_w.FirstLook) could.RemoveAll(g => g.With == null && g.Order.Id != _t.Id && !OnHisWay(g.Order, s));
                // worked out anew within the hour: one who has taken his step already, and waits on where he was, looks again only at the next
                if (anew) could.RemoveAll(g => g.With == null && g.Order.Id != _t.Id && g.Order.AskedAt == _w.Hours && g.Order.StateSince < _w.Hours && !OnHisWay(g.Order, s));
                // one who rides to a fight by the help rule is asked first whether it still sends him, and until when
                could.RemoveAll(g => g.Order.ReliefOf != null && !Ask(g, s));
                // one whose order would not send him now at the best of odds (a guard who looks again only later, an agent's own order that attacks others) is left out before his way is
                // looked up, and so is who only rides with such
                could.RemoveAll(g => g.With == null && !WouldGo(g.As, new Fight { Hours = 1, Ours = 1e9, Odds = 1e-3 }, s));
                pool.AddRange(could);
                pool = pool.Where(g => LedBy(g, pool)).ToList();
                Time(s, pool);
                pool.RemoveAll(g => double.IsInfinity(g.At));
                List<Goer> going;
                while (true)
                {
                    // who rides with one who counts only until a fight should be over counts no longer than he
                    foreach (Goer g in pool)
                        for (Goer lead = g; lead?.With != null;)
                        {
                            lead = pool.FirstOrDefault(x => x.Party == lead.With);
                            if (lead == null || lead == g || lead.Until >= g.Until) break;
                            g.Until = lead.Until;
                        }
                    going = InGoodTime(s, pool);
                    // what this hour's help, shelter and food do with each of them: one taken elsewhere, or found to count only until a fight should be over, changes who goes
                    bool again = false;
                    foreach (Goer g in going.Where(g => !g.There && !g.Asked).ToList())
                    {
                        if (!Ask(g, s)) { pool.Remove(g); again = true; }
                        else again |= g.As != g.Order;
                    }
                    if (!again) break;
                }
                return s.Goers = going;
            }

            /// <summary>Of these lords, those who go: less, one after another, each whom his own order would not send with those left, the last to arrive first (the battle waits for him, and more
            /// enemies come meanwhile). One may have been taken off for enemies who come only while lords who stay after all would have fought or been waited for: so at the end each is asked again,
            /// the first to arrive first, with those who ride with him, and comes back when they and all who go would go together.</summary>
            private List<Goer> Settle(Siege s, List<Goer> lords)
            {
                List<Goer> going = lords.ToList();
                while (true)
                {
                    Goer stays = null;
                    foreach (List<Goer> battle in Battles(going))
                        foreach (Goer g in battle)
                            if ((stays == null || g.At > stays.At || (g.At == stays.At && string.CompareOrdinal(g.Party, stays.Party) < 0)) && !Goes(s, g, going, battle)) stays = g;
                    if (stays == null) break;
                    going.Remove(stays);
                }
                for (bool more = going.Count < lords.Count; more;)
                {
                    more = false;
                    foreach (Goer g in lords.Where(g => g.With == null && !going.Contains(g)).OrderBy(g => g.At).ThenBy(g => g.Party, StringComparer.Ordinal).ToList())
                    {
                        List<Goer> with = WithHis(g, going, lords);
                        List<List<Goer>> battles = Battles(with);
                        if (!Goes(s, g, with, battles.First(b => b.Contains(g))) || !battles.All(b => b.All(x => x == g || Goes(s, x, with, b)))) continue;
                        going = with;
                        more = true;
                    }
                }
                return going;
            }

            /// <summary>Does he go, with these who go and this battle of theirs? One who fights there now does, one who rides with another goes when that one does, and any other by his own order.</summary>
            private bool Goes(Siege s, Goer g, List<Goer> going, List<Goer> battle) => g.There || (g.With != null ? LedBy(g, going) : WouldGo(g.As, FightAt(s, g, battle), s));

            /// <summary>These who go, with this lord and those who ride with him.</summary>
            private static List<Goer> WithHis(Goer g, List<Goer> going, List<Goer> lords)
            {
                var with = new List<Goer>(going) { g };
                with.AddRange(lords.Where(r => !going.Contains(r) && Rides(r, g, lords)));
                return with;
            }

            /// <summary>
            /// Those who go, without the late (together.without-the-late). The battle waits for the last to arrive. When one who would stay home for that goes once nobody after some hour is waited
            /// for, because fewer enemies are in the battle or at the camp by then, whoever comes after that hour and in time to be counted is left out, all of them together, and so are those who
            /// ride with them. But not when one who would have gone then stays home, one of the late or another: a lord left out still goes by his own order when it sends him with those who go and
            /// those who ride with him (WeighAtSiege). The latest such hour is tried first.
            /// </summary>
            private List<Goer> InGoodTime(Siege s, List<Goer> lords)
            {
                var hours = new List<double>();   // they wait for nobody who comes after these
                List<Goer> left = lords, going = Settle(s, lords), would = going;   // would: all who go so far, a late one by his own reckoning too
                for (bool again = true; again;)
                {
                    again = false;
                    foreach (double by in left.Select(g => g.At).Distinct().OrderByDescending(t => t).ToList())
                    {
                        if (!s.Comers.Any(c => c.At > by && !double.IsInfinity(c.At)) || !left.Any(g => After(g.At, by)) || !left.Any(g => g.At <= by && !would.Contains(g))) continue;
                        // an hour whose own lords are left out now holds nobody up any more
                        List<double> then = hours.Where(t => !After(t, by)).Concat(new[] { by }).ToList();
                        List<Goer> without = lords.Where(g => !then.Any(t => After(g.At, t))).ToList();
                        without = without.Where(g => LedBy(g, without)).ToList();
                        // at the best, with all of them: does one who comes at that hour go, and one who would have stayed?
                        List<Goer> battle = Battles(without).FirstOrDefault(b => b.Any(g => g.At == by));
                        if (battle == null || !battle.Any(g => g.At == by && Goes(s, g, without, battle)) || !battle.Any(g => !would.Contains(g) && Goes(s, g, without, battle))) continue;
                        List<Goer> go = Settle(s, without);
                        battle = Battles(go).FirstOrDefault(b => b.Any(g => g.At == by));
                        if (battle == null || battle.All(would.Contains)) continue;
                        if (would.Any(g => g.With == null && !go.Contains(g) && !Goes(s, g, WithHis(g, go, lords), Battles(WithHis(g, go, lords)).First(b => b.Contains(g))))) continue;
                        // the same battle, begun when the last of the late is there: are there more enemies?
                        double last = Battles(left).First(b => b.Any(g => g.At == by)).Max(g => g.At), lasts = FightAt(s, battle[0], battle).Hours;
                        if (!(s.There(last) > s.There(by) || s.By(last + lasts) > s.By(by + lasts))) continue;
                        hours = then;
                        left = without;
                        going = go;
                        would = would.Union(go).ToList();
                        again = true;
                        break;
                    }
                }
                return going;
            }

            /// <summary>Is this hour after the other, and near enough that a lord who is there then would be counted by one who is there at the other?</summary>
            private static bool After(double t, double by) => t > by && t - by <= Library.HoursBehind.Default + 1e-6;

            /// <summary>The hours until each of them is at the camp, their ways found side by side.</summary>
            private void Time(Siege s, List<Goer> lords)
            {
                List<Goer> untimed = lords.Where(g => double.IsNaN(g.At)).ToList();
                _w.WarmWays(untimed.Select(g => new KeyValuePair<Common.ClockParty, float[]>(_w.SeenOf(g.Row), new[] { s.Leader.X, s.Leader.Y })));
                foreach (Goer g in untimed) g.At = HoursToCamp(_w.SeenOf(g.Row), s.Place, s.Leader);
            }

            /// <summary>Does the lord he rides with go (or the one that lord rides with in turn)? Lords who only ride with each other are led by nobody.</summary>
            private static bool LedBy(Goer rider, List<Goer> going)
            {
                Goer g = rider;
                for (int i = 0; i <= going.Count && g != null; i++)
                {
                    if (g.With == null) return true;
                    string with = g.With;
                    g = going.FirstOrDefault(x => x.Party == with);
                }
                return false;
            }

            /// <summary>Does he ride with that lord, or with one who does?</summary>
            private static bool Rides(Goer rider, Goer lead, List<Goer> lords)
            {
                Goer g = rider;
                for (int i = 0; i <= lords.Count && g?.With != null; i++)
                {
                    if (g.With == lead.Party) return true;
                    string with = g.With;
                    g = lords.FirstOrDefault(x => x.Party == with);
                }
                return false;
            }

            /// <summary>
            /// What the rules every order carries do with him in this very hour, before his own are asked (help, shelter, food): false when they take him elsewhere. A ride to the fight at this very
            /// camp brings him there, until it should be over; one whom the help rule lets go now is his own order's again, and that order is asked.
            /// </summary>
            private bool Ask(Goer g, Siege s)
            {
                g.Asked = true;
                ToolInstance t = Hour(g.Order, g.Row);
                if (t == null || Held(t, s)) return false;
                if (t.ReliefOf != null) g.Until = s.Fought != null && t.ReliefOf == s.Fought.Key ? s.Ends : 0;
                if (t.ReliefOf != null || g.Order.ReliefOf != null) g.As = t;
                return true;
            }

            /// <summary>
            /// An order as those rules will leave it this hour: asked of them on a copy, as its hour will ask them (Step), once whoever counts its lord; the order itself when they have been asked
            /// about it already. Null when they fail.
            /// </summary>
            private ToolInstance Hour(ToolInstance o, PartyRow r)
            {
                if (o.AskedAt == _w.Hours) return o;
                if (_hour.TryGetValue(o.Id, out ToolInstance kept)) return kept;
                bool trust = _w.TrustLastPace;
                ToolInstance t = CopyOf(o);
                t.Tried = true;
                try
                {
                    _w.TrustLastPace = t.Settings.TryGetValue("unseen_floor", out double floor) && floor <= 0;
                    var scope = new Scope(t, _w) { _given = new Fight(), _givenAt = _t.Order.At };
                    if (!Relief(t, r, _w, scope) && !Safety(t, r, _w, scope)) Supply(t, r, _w, scope);
                }
                catch (Exception e)
                {
                    Diag.Count("tool:errors in a try");
                    Diag.Error("trying what every order carries on " + o.Def.Name + " for " + o.Order.LordName, e);
                    t = null;
                }
                finally { _w.TrustLastPace = trust; }
                return _hour[o.Id] = t;
            }

            /// <summary>
            /// Would his own order send this lord at the camp in this hour, with the fight as given? Its own rules are run on a copy of the order, from the step it is in to the move they end at;
            /// nothing of the order itself changes. One of our orders that only breaks off by its odds, or that may still turn back on the way, is held to the odds at which it would.
            /// </summary>
            private bool WouldGo(ToolInstance o, Fight f, Siege s)
            {
                if (o.ReliefOf != null) return true;   // he rides to the fight at this very camp, by the rule that sends lords to one another's fights
                if (o.Def.Author == "ours")
                {
                    double Set(string name) => o.Settings.TryGetValue(name, out double v) ? v : double.PositiveInfinity;
                    bool on = OnHisWay(o, s);
                    if (f.Odds > Math.Min(on ? Math.Max(Set("strike_below"), BreakOff) : Set("strike_below"), Math.Min(Set("give_up_odds"), Set("bigger_ratio")))) return false;
                    if (!on && o.Settings.TryGetValue("strike_at", out double at) && f.Odds * at > 1) return false;
                }
                try { return Tried(o, f, s); }
                catch (Exception e)
                {
                    // an agent's own order whose rules fail is its own fault to be told (OnHour), never the asking lord's
                    Diag.Count("tool:errors in a try");
                    Diag.Error("trying " + o.Def.Name + " for " + o.Order.LordName, e);
                    return false;
                }
            }

            private bool Tried(ToolInstance o, Fight f, Siege s)
            {
                ToolInstance t = CopyOf(o);
                var scope = new Scope(t, _w) { _given = f, _givenAt = s.Place.Id };
                if (!t.Entered)
                {
                    // given this very hour: its first step, as it will begin
                    foreach (var kv in t.Def.Init) t.Memory[kv.Key] = kv.Value.Eval(scope);
                    t.State = StartState(t);
                    t.Started = t.StateSince = t.MoveSince = _w.Hours;
                    t.Entered = true;
                    if (!Moves(t, scope)) return false;
                }
                var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { t.State };
                while (t.Def.States.TryGetValue(t.State, out StateDef st))
                {
                    TransitionDef fired = st.When.FirstOrDefault(r => r.If != null && Expr.Truthy(r.If.Eval(scope)));
                    if (fired == null || string.Equals(fired.Go, t.State, StringComparison.OrdinalIgnoreCase)) break;
                    // to a step that sends him anywhere else: he does not go (and what that step remembers need not be worked out)
                    if (!t.Def.States.TryGetValue(fired.Go, out StateDef next) || next.End != null || (next.Do != null && next.Do.Verb != "engage")) return false;
                    for (int i = 0; i < fired.Set.Count; i++) Remember(t, fired.Set[i].Key, fired.SetAt[i], fired.Set[i].Value, scope);
                    t.State = next.Name;
                    t.StateSince = t.MoveSince = _w.Hours;
                    Moves(t, scope);
                    if (!visited.Add(t.State)) break;
                }
                // an attack about to be given while the camp storms the place is held back until the storm is over (StormHolds); one already under way rides on
                return MoveNow(t, _w, out Move m) && m.Verb == "engage" && Of(s, m.Party) && !(t.HasPending && !UnderWay(t, m) && StormHolds(t, m, _w));
            }

            /// <summary>The tried order takes its step's move, when the step has one; false when the step ends the order.</summary>
            private bool Moves(ToolInstance t, Scope scope)
            {
                if (!t.Def.States.TryGetValue(t.State, out StateDef st) || st.End != null) return false;
                if (st.Do == null) return true;
                t.Pending = Resolve(t, st.Do, scope, _w, new List<string>());
                t.HasPending = true;
                return true;
            }

            /// <summary>A copy of a running order to try its rules on: its step, moves, settings and memory (the tables in it too); the order's own words and rules are shared.</summary>
            private static ToolInstance CopyOf(ToolInstance o)
            {
                var t = new ToolInstance
                {
                    Id = o.Id, Owner = o.Owner, Order = o.Order, Def = o.Def, State = o.State, StateSince = o.StateSince, Started = o.Started, Entered = o.Entered, Finished = o.Finished,
                    IdleAt = o.IdleAt, IdleSince = o.IdleSince, Current = o.Current, Pending = o.Pending, HasCurrent = o.HasCurrent, HasPending = o.HasPending,
                    MoveDone = o.MoveDone, MoveSince = o.MoveSince, Shelter = o.Shelter, ShelterFrom = o.ShelterFrom, ShelterReach = o.ShelterReach, ShelterFloor = o.ShelterFloor,
                    Running = o.Running, AsideSince = o.AsideSince, SupplyAt = o.SupplyAt, SupplyBest = o.SupplyBest, SupplyBestAt = o.SupplyBestAt, FoodBought = o.FoodBought,
                    FoodStartItems = o.FoodStartItems, FoodStartDays = o.FoodStartDays, HungrySince = o.HungrySince, HungryMen = o.HungryMen, HungryTold = o.HungryTold, CampFoodTold = o.CampFoodTold,
                    ReliefOf = o.ReliefOf, ReliefTarget = o.ReliefTarget, CloseOn = o.CloseOn, Struck = o.Struck, CloseSince = o.CloseSince,
                    Left = o.Left, Sally = o.Sally, SiegeLeft = o.SiegeLeft, Stand = o.Stand, HasStand = o.HasStand, GoingBack = o.GoingBack, OutOf = o.OutOf, OutAt = o.OutAt
                };
                foreach (var kv in o.Settings) t.Settings[kv.Key] = kv.Value;
                foreach (var kv in o.Memory)
                    t.Memory[kv.Key] = kv.Value is Dictionary<string, object> table ? new Dictionary<string, object>(table, StringComparer.OrdinalIgnoreCase) : kv.Value;
                return t;
            }

            /// <summary>The fight at a siege of ours for this order's lord: with those who go to it, and those who ride with him, who go when he goes.</summary>
            private Fight WeighAtSiege(SettlementRow place, PartyRow leader)
            {
                PartyRow me = Me;
                long mark = Stopwatch.GetTimestamp();
                try
                {
                    Siege s = SiegeAt(place, leader);
                    List<Goer> going = WhoGoes(s);
                    Goer one = going.FirstOrDefault(g => g.Party == me.Id);
                    if (one == null)
                    {
                        one = new Goer { Order = _t, As = _t, Row = me, At = HoursToCamp(_w.SeenOf(me), place, leader) };
                        if (double.IsInfinity(one.At)) { double pace = _w.PerHour(me), d = _w.Distance(me.Id, leader.Id); one.At = double.IsNaN(d) || !(pace > 0) ? 0 : d / pace; }
                        going = new List<Goer>(going) { one };
                        if (_given == null && s.Riders != null)
                        {
                            // each who comes brings those who ride with him in turn
                            HashSet<string> with = new HashSet<string>(StringComparer.Ordinal) { me.Id }, asked = new HashSet<string>(StringComparer.Ordinal) { me.Id };
                            for (Goer g; (g = s.Riders.FirstOrDefault(r => with.Contains(r.With) && !asked.Contains(r.Party))) != null;)
                            {
                                asked.Add(g.Party);
                                bool goes = going.Any(x => x.Party == g.Party);
                                if (!goes && (Held(g.Order, s) || !Ask(g, s))) continue;
                                with.Add(g.Party);
                                if (goes) continue;
                                Time(s, new List<Goer> { g });
                                if (!double.IsInfinity(g.At)) going.Add(g);
                            }
                        }
                    }
                    return FightAt(s, one, Battles(going).First(b => b.Contains(one)));
                }
                finally
                {
                    if (_given == null) Shared += Stopwatch.GetTimestamp() - mark;
                }
            }
            // ontology:end relief-together

            // ontology:begin orders-begun
            /// <summary>
            /// The relief of one of our castles or towns (Dec 30, orders.can-bring): its siege camp as a strike weighs it (Camp; null at one the human player leads), the lords of ours who wait to break
            /// that siege, those who still come for it, wherever they stand, each army by its leader, and the one who speaks for all who wait.
            /// </summary>
            private sealed class ReliefForce
            {
                public SettlementRow Place;
                public PartyRow Leader;
                public Siege Camp;
                public readonly List<PartyRow> Waiting = new List<PartyRow>(), Coming = new List<PartyRow>();
                /// <summary>Null while some of ours fight at the camp or ride at it and could be there within a day: what they bring about is waited for before anything is asked.</summary>
                public ToolInstance Speaker;
                public string Line;
            }

            // worked out once for an hour's world, as each siege of ours is
            [ThreadStatic] private static World _forcesOf;
            [ThreadStatic] private static Dictionary<string, ReliefForce> _forces;

            /// <summary>The relief of a castle or town of our own; null for any other place.</summary>
            private ReliefForce ForceFor(SettlementRow h)
            {
                if (h == null || h.Faction != _w.Realm || !World.IsFort(h)) return null;
                if (!ReferenceEquals(_forcesOf, _w) || _forces == null) { _forcesOf = _w; _forces = new Dictionary<string, ReliefForce>(StringComparer.Ordinal); }
                if (_forces.TryGetValue(h.Id, out ReliefForce f)) return f;
                // kept before the orders are looked at: one an agent wrote is tried on the way, and may ask this very question
                _forces[h.Id] = f = new ReliefForce { Place = h, Leader = _w.Besieged(h) ? _w.Lead(_w.Party(h.Besieger)) : null };
                if (f.Leader != null && AtOurSiege(f.Leader.Id, out _, out PartyRow head)) { f.Leader = head; f.Camp = SiegeAt(h, head); }
                bool InCamp(string party) => party != null && _w.Lead(_w.Party(party))?.Besieging == h.Id;
                List<ToolInstance> orders = InForceOf(_w).Where(o => !o.Finished && !o.Left && o.Def != null).ToList();
                var counted = new HashSet<string>(StringComparer.Ordinal);
                void Add(string party, string to, string leader, bool waits)
                {
                    PartyRow r = _w.Party(party);
                    if (r == null || r.Kind != "lord" || CantCome(_w, party, to, leader) != null) return;
                    r = _w.Lead(r) ?? r;
                    if (counted.Add(r.Id)) (waits ? f.Waiting : f.Coming).Add(r);
                }
                foreach (ToolInstance o in orders.Where(o => Ours(o, "relieve") && o.Order.At == h.Id).OrderByDescending(o => AsksFor(o, h.Id))) Add(o.Order.Party, h.Id, null, AsksFor(o, h.Id));
                foreach (ToolInstance o in orders)
                {
                    bool strikes = InCamp(o.Order.Target) || (MoveNow(o, out Move m) && m.Verb == "engage" && InCamp(m.Party));
                    if (((Ours(o, "engage") || Ours(o, "hunt")) && InCamp(o.Order.Target)) || (o.Def.Own && (strikes || (f.Camp != null && o.Order.At == h.Id)) && (f.Camp == null || WouldGo(o, new Fight { Hours = 1, Ours = 1e9, Odds = 1e-3 }, f.Camp))))
                        Add(o.Order.Party, h.Id, null, !(MoveNow(o, out Move goes) && goes.Verb == "engage"));
                    if (!Ours(o, "gather") || !Relieves(o, h.Id, InCamp)) continue;
                    // one who gathers for it, with the lords he still waits for and those who have joined him
                    Add(o.Order.Party, h.Id, null, false);
                    IEnumerable<string> his = o.Memory.TryGetValue(WaitedKey, out object v) && v is Dictionary<string, object> table ? table.Keys : (IEnumerable<string>)o.Order.Lords;
                    foreach (string lord in his) Add(lord, o.Order.At, o.Order.Party, false);
                }
                // and who rides with one of them, or is on his way into his army
                for (bool more = true; more;)
                {
                    more = false;
                    foreach (ToolInstance o in orders.Where(o => Ours(o, "follow") || Ours(o, "join")))
                    {
                        string with = _w.Lead(_w.Party(o.Order.Target))?.Id;
                        if (with == null || !counted.Contains(with) || counted.Contains(_w.Lead(_w.Party(o.Order.Party))?.Id ?? "")) continue;
                        int before = counted.Count;
                        Add(o.Order.Party, h.Id, with, f.Waiting.Any(r => r.Id == with));
                        more |= counted.Count > before;
                    }
                }
                // a battle of ours at that siege already, whoever fights it, or lords of ours who ride at the camp
                if (_w.S.Battles.Any(b => World.AtSiegeOf(_w.S, b, h.Id) && b.Attackers.Parties.Concat(b.Defenders.Parties).Any(id => _w.Party(id) is PartyRow r && r.Kind == "lord" && _w.Own(r) && r.InSettlement != h.Id))) return f;
                if (orders.Any(o => o.Shelter == null && o.SupplyAt == null && MoveNow(o, out Move m) && m.Verb == "engage" && InCamp(m.Party) && _w.Party(o.Order.Party) is PartyRow rides && f.Leader != null && _w.CanReachWithin(_w.SeenOf(rides), f.Leader.X, f.Leader.Y, 24, out _))) return f;
                double Asks(ToolInstance o) => o.Settings.TryGetValue("ask_hours", out double hours) ? hours : 0;
                // of those whose own rules are asked now (none taken aside), the one who has waited longest, with one whom the agent wants to be asked by before the others
                f.Speaker = orders.Where(o => AsksFor(o, h.Id) && o.Shelter == null && o.SupplyAt == null && o.ReliefOf == null && o.Sally == null && _w.Party(o.Order.Party) is PartyRow r && !r.Attached)
                                  .OrderByDescending(o => Asks(o) > 0).ThenBy(o => o.StateSince).ThenByDescending(o => World.StrengthOf(_w.Party(o.Order.Party))).ThenBy(o => o.Order.Party, StringComparer.Ordinal).FirstOrDefault();
                return f;
            }

            /// <summary>Does an order lead, by a next one it carries, to breaking the siege of this place: relieve there, or an attack on its camp?</summary>
            private bool Relieves(ToolInstance o, string place, Func<string, bool> inCamp)
            {
                string Bare(JToken x) => AgentChannel.Str(x)?.Trim().Trim('[', ']');
                for (JObject n = o.Order.Then; n != null; n = n["then"] as JObject)
                {
                    string does = ((string)(n["do"] ?? n["order"]) ?? "").Trim(), target = Bare(n["target"]);
                    if (string.Equals(does, "relieve", StringComparison.OrdinalIgnoreCase) && (Bare(n["at"]) ?? Bare(n["place"])) == place) return true;
                    if (target != null && (string.Equals(does, "engage", StringComparison.OrdinalIgnoreCase) || string.Equals(does, "hunt", StringComparison.OrdinalIgnoreCase)) && inCamp(_w.Party(target)?.Id ?? _w.S.Parties.FirstOrDefault(r => r.Leader == target)?.Id)) return true;
                }
                return false;
            }

            /// <summary>
            /// These lords' side in a battle at that camp, with the defenders when they would come out beside them (game.defenders-come-out; inside: those who would, 0 when they stay in), and the
            /// enemy's (theirs) as a strike counts it (relieve.their-side), but for a battle that began now: whoever comes later finds more of them, never fewer.
            /// </summary>
            private double SideOf(ReliefForce f, IEnumerable<PartyRow> lords, out double theirs, out double inside)
            {
                List<PartyRow> all = lords.ToList();
                double sum = all.Sum(World.StrengthOf), there = f.Camp != null ? f.Camp.There(0) : f.Leader != null ? Math.Max(_w.SiegeStrength(f.Place) ?? 0, World.StrengthOf(f.Leader)) : 0;
                double within = f.Leader == null ? 0 : (f.Camp?.Inside ?? _w.InsideStrength(f.Place) ?? 0) - all.Where(r => r.InSettlement == f.Place.Id).Sum(World.StrengthOf);
                inside = within > 0 && sum + within > World.SallyRatio * there ? within : 0;
                double ours = sum + inside;
                if (f.Camp == null) theirs = f.Leader == null ? 0 : _w.RingEnemy(f.Leader.Id);
                else { double hours = BattleHours(f.Camp.By(0), ours); theirs = Math.Max(f.Camp.By(hours / 2), f.Camp.By(hours)); }
                return ours;
            }

            /// <summary>The relief in one line (relieve.asks): who waits, both sides, what is missing, the food inside, and who of ours and of theirs could still come, and by when. Made only when it is told.</summary>
            private string ReliefLine(ReliefForce f)
            {
                const int most = 4;
                string place = f.Place.Id, name = _w.Name(place);
                double Set(string option, double otherwise) => f.Speaker.Settings.TryGetValue(option, out double v) ? v : otherwise;
                double bar = Set("strike_at", 1), near = Set("near_hours", Safer.ReachHours);
                string N(double x) => Text.N((int)Math.Round(x));
                string Percent(double part, double of) => Math.Round(100 * part / Math.Max(1, of)) + "%";
                double HoursOf(PartyRow r) => f.Camp != null ? HoursToCamp(_w.SeenOf(r), f.Place, f.Leader) : _w.HoursFor(r, place);
                string By(double hours) => double.IsNaN(hours) || double.IsInfinity(hours) ? "no way by land known" : "there by " + Text.When(_w.Hours + hours);
                string Order(PartyRow r) => ForParty(r.Id) is ToolInstance o && !o.Finished ? o.Def.Name + ((o.Order.At ?? o.Order.Target) is string to ? " " + _w.Name(to) : "") : null;
                string Lord(PartyRow r, double hours, bool tag) => _w.Name(r.Id) + (tag ? " [" + _w.Tag(r.Id) + "]" : "") + " (strength " + N(World.StrengthOf(r)) + ", " + By(hours) + (Order(r) is string his ? "; " + his : "") + ")";

                List<PartyRow> waiting = f.Waiting.OrderByDescending(r => r.Id == f.Speaker.Order.Party).ThenByDescending(World.StrengthOf).ToList();
                double ours = SideOf(f, waiting, out double theirs, out double inside), within = f.Camp?.Inside ?? _w.InsideStrength(f.Place) ?? 0, camp = f.Camp?.Camp ?? _w.SiegeStrength(f.Place) ?? theirs;
                List<string> names = waiting.Take(6).Select(r => _w.Name(r.Id)).ToList();
                if (waiting.Count > 6) names.Add((waiting.Count - 6) + " more");
                var sb = new StringBuilder(Text.List(names) + (waiting.Count == 1 ? " waits" : " wait") + " to break the siege of " + name + ". Our side: " + N(ours)
                                           + (inside > 0 ? ", with the " + N(inside) + " inside who would come out beside " + (waiting.Count == 1 ? "him" : "them") : within > 0 ? " (the " + N(within) + " inside would not come out beside so few)" : "")
                                           + ". Theirs: " + N(theirs) + " (the camp " + N(camp) + "), " + Percent(theirs, ours) + " of ours. ");
                double missing = bar * theirs - ours;
                string limit = PullBackOf(f.Speaker.Order.Party) is PullBack held && held.Hours >= 1
                    ? "his limit for pulling back holds " + _w.Name(f.Speaker.Order.Party) + ": the enemies within " + ToolDef.Num(near) + " hours of march are " + Math.Round(100 * held.Share) + "% of our side (pull_back " + ToolDef.Num(held.Limit) + ")" : null;
                if (missing > 0.5) sb.Append("The order strikes once our side is " + ToolDef.Num(bar) + " times theirs: " + N(missing) + " is missing" + (limit != null ? ", and " + limit : "") + ".");
                else sb.Append(limit != null ? "Together that would be enough for the order (strike_at " + ToolDef.Num(bar) + "), but " + limit + "." : "Together that would be enough for the order (strike_at " + ToolDef.Num(bar) + "), but they can't all be there within " + ToolDef.Num(Library.HoursBehind.Default) + " hours of each other.");

                // who of ours still comes, and who could: the ways of all of them looked up side by side
                var ordered = new HashSet<string>(waiting.Concat(f.Coming).Select(r => r.Id), StringComparer.Ordinal);
                List<PartyRow> free = _w.S.Parties.Where(r => _w.Own(r) && r.Kind == "lord" && !r.Attached && r.Id != _w.S.PlayerParty && !ordered.Contains(r.Id) && !r.InBattle && Shut(r, _w) == null).ToList();
                if (_w.Locate(place, out float px, out float py, out _, out _))
                    _w.WarmWays(free.Concat(f.Coming).Select(r => new KeyValuePair<Common.ClockParty, float[]>(_w.SeenOf(r), f.Camp != null ? new[] { f.Leader.X, f.Leader.Y } : new[] { px, py })).ToList());
                List<KeyValuePair<PartyRow, double>> InTime(IEnumerable<PartyRow> lords) => lords.Select(r => new KeyValuePair<PartyRow, double>(r, HoursOf(r))).OrderBy(x => double.IsNaN(x.Value) ? double.PositiveInfinity : x.Value).ToList();
                string Listed(List<KeyValuePair<PartyRow, double>> lords, bool tags) => string.Join(", ", lords.Take(most).Select(x => Lord(x.Key, x.Value, tags))) + (lords.Count > most ? " and " + (lords.Count - most) + " more (strength " + N(lords.Skip(most).Sum(x => World.StrengthOf(x.Key))) + ")" : "");
                if (f.Coming.Count > 0)
                {
                    double all = SideOf(f, waiting.Concat(f.Coming), out double then, out _);
                    sb.Append(" Still to come by their orders: " + Listed(InTime(f.Coming), false) + "; with them our side would be " + N(all) + ", and theirs " + Percent(then, all) + " of it.");
                }
                else sb.Append(" Nobody else is ordered there.");
                List<KeyValuePair<PartyRow, double>> could = InTime(free).Where(x => x.Value <= 72).ToList();
                sb.Append(could.Count == 0 ? " No other lord of yours could be there within 3 days." : " Other lords of yours who could be there within 3 days: " + Listed(could, true) + ".");
                List<World.Comer> foes = _w.WithinADay(place, near).Who.Where(c => _w.Party(c.Id)?.Besieging != place).ToList();
                sb.Append(foes.Count == 0 ? " No other enemy in sight could be there within " + ToolDef.Num(near) + " hours."
                          : " Of theirs there could still come: " + string.Join(", ", foes.Take(most).Select(c => c.Name + " (strength " + N(c.Strength) + ", " + (double.IsInfinity(c.Eta) ? "on the way" : By(c.Eta)) + ")")) + (foes.Count > most ? " and " + (foes.Count - most) + " more (strength " + N(foes.Skip(most).Sum(c => c.Strength)) + ")" : "") + ".");
                double food = Expr.Number(Call("food_days_at", new object[] { place }));
                if (!double.IsNaN(food)) sb.Append(food >= 999 ? " The food inside does not run out." : " The food inside lasts " + ToolDef.Num(food) + " more day" + (food == 1 ? "." : "s."));
                return sb.ToString();
            }
            // ontology:end orders-begun

            /// <summary>
            /// The strength of the realm's other lords whose orders are aimed at this foe (its target, or the party their current move goes at) and who can be at
            /// him within so many hours (0.25.2): each army once, by its leader; not a lord sheltering, inside walls or in a fight of his own.
            /// </summary>
            /// <summary>
            /// The strength of this siege's lords still on their way to its camp (0.25.7): the lords holding the same order at the place and those it names,
            /// beyond 6 of it (those within 6 count already, in mates_strength), in no battle, who can reach its gate within the hours given at their own pace;
            /// an army once, by its leader.
            /// </summary>
            private double SiegeLordsComing(SettlementRow camp, double hours)
            {
                if (camp == null || double.IsNaN(hours)) return 0;
                float gx = camp.Gx != 0 || camp.Gy != 0 ? camp.Gx : camp.X, gy = camp.Gx != 0 || camp.Gy != 0 ? camp.Gy : camp.Y;
                double sum = 0;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                if (Me != null) seen.Add(Me.Id);
                foreach (PartyRow m in Mates())
                {
                    // Dec 7: within 6 as mates_strength measures it (Within), so no lord counts in both or in neither
                    if (m.InBattle || m.Besieging == camp.Id || Within(m.Id, camp.Id, 6)) continue;
                    PartyRow lead = m.Attached ? _w.Lead(m) : m;
                    if (lead == null || lead.InBattle || !seen.Add(lead.Id) || Within(lead.Id, camp.Id, 6)) continue;
                    if (!_w.CanReachWithin(_w.SeenOf(lead), gx, gy, hours, out _)) continue;
                    sum += World.StrengthOf(lead);
                }
                return sum;
            }

            /// <summary>A lord of his group this near him, free on their loop, rides beside him (Dec 7, KNOWN-FAULTS 6): the loop's lords leave a stop together and wait for one another at the next.</summary>
            private const double RidesWith = 6;

            /// <summary>The moves of a lord free on his order's loop or round (not sheltering, buying food, relieving or on a strike of his own), as needed() counts guards free to go, and harass's post.</summary>
            private static bool FreeOnLoop(string verb) => verb == "goto" || verb == "hold" || verb == "recruit" || verb == "patrol" || verb == "shadow" || verb == "post";

            /// <summary>Does this enemy party (its army) besiege a holding of ours or an ally's? Every guard of it rides to break such a siege, so its weighing keeps the order's place.</summary>
            private bool BesiegesOurs(PartyRow foe)
            {
                SettlementRow s = _w.Holding((_w.Lead(foe) ?? foe).Besieging ?? foe.Besieging);
                return s != null && (s.Faction == _w.Realm || _w.Ally(s.Faction));
            }

            /// <summary>
            /// Our side in a strike at an enemy party (Dec 7, KNOWN-FAULTS 6, run 20261205-1200-C2 day 164: "Silivren goes at Thrulza … 72% of your side" counted Táli and
            /// Ulf of his guard group, who had gone at other bands one and three hours before; he fought alone, 563 against 1,470, and lost his whole party): he, the lords
            /// of yours who could be there within join_hours and are aimed at that very enemy (striking it, their order or move on it), those marching with him (joining
            /// his army, following him), and the lords of his group riding his loop beside him (within RidesWith of him, or for an order that keeps its group within
            /// keep_hours, harass, within that many hours of his march, and free on it); not every lord holding an order for the same place. A siege of one of our holdings
            /// is weighed with the order's place (BesiegesOurs), since all its guards ride to break it.
            /// </summary>
            private double StrikeSide(PartyRow me, PartyRow foe, float sx, float sy, string camp)
            {
                var with = new List<PartyRow>();
                var aims = new HashSet<string>(StringComparer.Ordinal) { foe.Id, (_w.Lead(foe) ?? foe).Id };
                double sum = _w.SideStrength(me, sx, sy, JoinHours, camp, aims, with);
                var counted = new HashSet<string>(StringComparer.Ordinal) { (_w.Lead(me) ?? me).Id };
                foreach (PartyRow r in with) counted.Add((_w.Lead(r) ?? r).Id);
                double beside = _t.Settings.TryGetValue("keep_hours", out double kh) ? Math.Max(RidesWith, _w.PerHour(me) * kh) : RidesWith;
                foreach (PartyRow m in Mates())
                {
                    if (m.InBattle || !Close(me.Id, m.Id, beside)) continue;
                    ToolInstance o = ForParty(m.Id);
                    if (o == null || o.Finished || !o.HasCurrent || o.Shelter != null || o.SupplyAt != null || o.ReliefOf != null || !FreeOnLoop(o.Current.Verb)) continue;
                    PartyRow lead = _w.Lead(m) ?? m;
                    if (counted.Add(lead.Id)) sum += World.StrengthOf(lead);
                }
                return sum;
            }

            /// <summary>
            /// The enemies a fight with foe is weighed with (Dec 7, KNOWN-FAULTS 2): foe (its army), and the enemy lords and armies who could join it within join_hours
            /// (World.Company), or for a band the bands that could join its fight within World.BanditFightHours; the chase's own danger check leaves them out, since the
            /// strike's weighing already counted them and is weighed again as he chases.
            /// </summary>
            internal HashSet<string> InFight(string foe)
            {
                var set = new HashSet<string>(StringComparer.Ordinal);
                if (foe == null) return set;
                set.Add(foe);
                PartyRow f = _w.Party(foe), lead = _w.Lead(f);
                if (lead != null) set.Add(lead.Id);
                // at a siege of ours, those its weighing counts whatever the hour, not those within the order's own join_hours
                if (AtOurSiege(foe, out SettlementRow held, out PartyRow leader)) { set.UnionWith(SiegeAt(held, leader).Enemies); return set; }
                if (f != null && (f.Kind == "bandit" || f.Kind == "hideout"))
                {
                    foreach (PartyRow b in _w.BanditsNear(foe, 30))
                        if (_w.CanReachWithin(_w.SeenOf(b), f.X, f.Y, World.BanditFightHours, out _)) set.Add(b.Id);
                }
                else foreach (PartyRow c in _w.Company(foe, JoinHours)) set.Add(c.Id);
                return set;
            }

            /// <summary>
            /// Dec 7 (KNOWN-FAULTS 4): of enemies already sorted easiest first (within the straight line he rides in hours), the first he can reach within hours by the march
            /// clock and catch within them (World.CatchHours); so the march clock runs only for the easiest few, never for every enemy near.
            /// </summary>
            private object WithinReach(IEnumerable<PartyRow> sorted, double hours)
            {
                PartyRow me = Me;
                if (me == null || double.IsNaN(hours)) return null;
                foreach (PartyRow e in sorted)
                    if (_w.HoursFor(me, e.Id) <= hours && _w.CatchHours(me, e.Id) <= hours) return e.Id;
                return null;
            }

            /// <summary>
            /// (Since Dec 25 the lords in the field are those the rule for help would send him there against what could then reach him: SideBy, guard.side.)
            /// His side once out of the castle or town he is in (Dec 7, KNOWN-FAULTS 1, Gwígar, run 20261205-1200-C2: four guards inside counted each other, came out one by
            /// one, and each, counted alone outside, went back within an hour or two, 16 times in 124 hours): he, the lords of yours in the field who would count for him
            /// there (side_strength's count outside), the guards and harassers sheltering with him there, who come out with him (came_out_of), and those who came out of it
            /// within the last hour. Outside, side_strength(me) counts the very same lords while they can reach him within join_hours (World.Friends, OutWith).
            /// </summary>
            private double StrengthOut()
            {
                PartyRow me = Me;
                if (me == null) return 0.0;
                var with = new List<PartyRow>();
                double sum = Built(() => SideBy(_t, me, _w, DangerTo(_t, me, _w, 1.5), with, outside: true));
                string here = me.InSettlement;
                if (here == null || !World.IsFort(_w.Holding(here))) return sum;
                var counted = new HashSet<string>(StringComparer.Ordinal) { (_w.Lead(me) ?? me).Id };
                foreach (PartyRow r in with) counted.Add((_w.Lead(r) ?? r).Id);
                foreach (ToolInstance o in ById.Values)
                {
                    if (o.Id == _t.Id || !GuardOrHarass(o)) continue;
                    bool comes = ShelteredIn(o, _w) == here || (o.OutOf == here && !double.IsNaN(o.OutAt) && _w.Hours - o.OutAt <= OutTogetherHours + 1e-6);
                    PartyRow r = comes ? _w.Party(o.Order.Party) : null;
                    if (r == null || r.Faction != _w.Realm || r.InBattle) continue;
                    PartyRow lead = _w.Lead(r) ?? r;
                    if (counted.Add(lead.Id)) sum += World.StrengthOf(lead);
                }
                return sum;
            }

            /// <summary>A guard or harasser of yours who came out of h within the last hour (Dec 7, KNOWN-FAULTS 1): those sheltering there come out with him; none when none did.</summary>
            private object CameOutOf(string h)
            {
                if (h == null) return null;
                foreach (ToolInstance o in ById.Values)
                    if (o != _t && o.OutOf == h && !double.IsNaN(o.OutAt) && _w.Hours - o.OutAt <= OutTogetherHours + 1e-6 && GuardOrHarass(o) && _w.Party(o.Order.Party)?.Faction == _w.Realm)
                        return o.Order.Party;
                return null;
            }

            /// <summary>
            /// The hours a food trip of his to h would take (Dec 7, KNOWN-FAULTS 10: "Glad Thaw … is 171 hours from Alenon, who goes to feed it"; 73 hours later "done
            /// feeding" though he never got there): by way of the market feed_gain counts (World.FeedMarket: to it by the march clock, on from it as that choice reckons
            /// it), else straight to h by the march clock. NaN when no way is known.
            /// </summary>
            private double FeedHours(SettlementRow h)
            {
                PartyRow me = Me;
                if (me == null || h == null || h.Faction != _w.Realm) return double.NaN;
                double days = _t.Settings.TryGetValue("days", out double dd) ? dd : 10, keep = _t.Settings.TryGetValue("keep_days", out double kd) ? kd : 3;
                SettlementRow m = h.Food >= 0 ? _w.FeedMarket(me, h, days, keep, out _) : null;
                if (m == null) return _w.HoursFor(me, h.Id);
                double there = _w.HoursFor(me, m.Id), pace = Math.Max(0.05, _w.PerHour(me));
                return there + Math.Sqrt((m.X - h.X) * (m.X - h.X) + (m.Y - h.Y) * (m.Y - h.Y)) / pace;
            }

            /// <summary>Is a within r of b as the language's within() measures it: to a holding, the nearer of its centre and its gate (World.Near; Dec 7, KNOWN-FAULTS 39)?</summary>
            private bool Within(string a, string b, double r)
            {
                if (a == null || b == null || double.IsNaN(r)) return false;
                double d = _w.Near(a, b);
                return !double.IsNaN(d) && d <= r;
            }

            private double GroupAt(string foe, PartyRow f, double hours)
            {
                PartyRow me = Me;
                if (me == null || foe == null || double.IsNaN(hours)) return 0;
                float fx, fy;
                if (f != null) { fx = f.X; fy = f.Y; }
                else if (!_w.Where(foe, out fx, out fy)) return 0;
                string PartyOf(string id) => id == null ? null : _w.Party(id)?.Id ?? id;
                double sum = 0;
                var seen = new HashSet<string>(StringComparer.Ordinal) { me.Id };
                foreach (ToolInstance o in ById.Values)
                {
                    if (o.Id == _t.Id || o.Finished || !o.HasCurrent || o.Shelter != null) continue;
                    bool aimed = PartyOf(o.Order.Target) == foe || PartyOf(o.Current.Party) == foe
                                 || (o.Memory.TryGetValue("target", out object mt) && PartyOf(mt as string) == foe);
                    if (!aimed) continue;
                    PartyRow r = _w.Party(o.Order.Party);
                    if (r == null || r.Faction != _w.Realm || r.InSettlement != null || r.InBattle) continue;
                    PartyRow lead = r.Attached ? _w.Lead(r) : r;
                    if (lead == null || !seen.Add(lead.Id)) continue;
                    if (!_w.CanReachWithin(_w.SeenOf(lead), fx, fy, hours, out _)) continue;
                    sum += World.StrengthOf(lead);
                }
                return sum;
            }

            /// <summary>Is this side of a battle ours or an ally's (0.25.1): its realm, or one of its parties a lord of ours or an ally's.</summary>
            private bool OursInBattle(BattleSideRow side)
            {
                if (side == null) return false;
                if (side.Faction != null && (side.Faction == _w.Realm || _w.Ally(side.Faction))) return true;
                foreach (string p in side.Parties)
                {
                    PartyRow r = _w.Party(p);
                    if (r != null && (r.Faction == _w.Realm || _w.Ally(r.Faction))) return true;
                }
                return false;
            }

            /// <summary>
            /// What a side of a battle fights with now (0.25.1): its parties in the hourly copy (each army once, by its leader), or its healthy men at their
            /// mean troop power when that is more (a garrison or militia has no strength in the copy). rowsFirst (Dec 25, a fight our lords may ride to): the copy alone when it holds every strength on
            /// that side, all of them lords or bands.
            /// </summary>
            private double SideNow(BattleSideRow side) => SideNow(_w, side);

            internal static double SideNow(World w, BattleSideRow side, bool rowsFirst = false)
            {
                if (side == null) return 0;
                double sum = 0;
                bool all = side.Parties.Count > 0;
                foreach (string p in side.Parties)
                {
                    PartyRow r = w.Party(p);
                    all &= r != null && (r.Kind == "lord" || r.Kind == "bandit");
                    if (r != null && !r.Attached) sum += World.StrengthOf(r);
                }
                if (rowsFirst && all) return sum;
                return Math.Max(sum, side.Healthy * (double)side.Power);
            }

            /// <summary>
            /// Just enough men (0.16, idea C, from the lieutenant's guard loop of run A: the nearest guards, then the strongest, go at a raider until together
            /// they are twice its strength): whether this lord is needed against foe. The lords of the realm already striking it count, and so do those on the
            /// same order at the same holding who are nearer to it (or as near and stronger, or as strong with the lower id) and free to go (riding their loop,
            /// standing or recruiting there, not sheltering or buying food); he is needed while together they are under times the strength foe fights with.
            /// Since Dec 25 our side of a battle foe is already in counts among them.
            /// </summary>
            private bool Needed(string foe, double times)
            {
                PartyRow me = Me;
                if (me == null || foe == null || double.IsNaN(times)) return true;
                double mine = _w.Distance(me.Id, foe), my = World.StrengthOf(me);
                if (double.IsNaN(mine)) return true;
                double ahead = 0;
                BattleRow on = _w.BattleOf(foe);
                BattleSideRow ours = on == null ? null : World.SideIn(on, _w.Lead(_w.Party(foe))?.Id ?? foe) is bool attacks ? (attacks ? on.Defenders : on.Attackers) : null;
                if (ours != null && !OursInBattle(ours)) ours = null;
                if (ours != null) ahead += SideNow(_w, ours, true);
                foreach (ToolInstance o in ById.Values)
                {
                    if (o.Id == _t.Id || o.Finished || !o.HasCurrent) continue;
                    PartyRow r = _w.Party(o.Order.Party);
                    if (r == null || r.Faction != _w.Realm || r.Attached || ours?.Parties.Contains(r.Id) == true) continue;
                    bool striking = o.Current.Verb == "engage" && o.Current.Party == foe;
                    bool guard = !striking && o.Order.At != null && o.Order.At == _t.Order.At && o.Def.Name == _t.Def.Name && o.Shelter == null && o.SupplyAt == null
                                 && (o.Current.Verb == "goto" || o.Current.Verb == "hold" || o.Current.Verb == "recruit" || o.Current.Verb == "patrol" || o.Current.Verb == "shadow");
                    if (!striking && !guard) continue;
                    if (guard)
                    {
                        double d = _w.Distance(r.Id, foe), s = World.StrengthOf(r);
                        if (double.IsNaN(d) || d > mine + 0.01) continue;
                        if (Math.Abs(d - mine) <= 0.01 && (s < my || (s == my && string.CompareOrdinal(r.Id, me.Id) > 0))) continue;
                    }
                    ahead += World.StrengthOf(r);
                }
                double against = Math.Max(_w.CompanyStrength(foe, JoinHours), _w.KnownStrength(foe) ?? 0);
                return ahead < times * against;
            }


            public object Call(string fn, object[] a)
            {
                PartyRow me = Me;
                switch (fn.ToLowerInvariant())
                {
                    case "distance": return Nan(_w.Distance(Id(a[0]), Id(a[1])));
                    case "hours_to": { double h = _w.HoursFor(me, Id(a[0])); return double.IsNaN(h) ? null : (object)h; }
                    case "inside": return me != null && Id(a[0]) != null && me.InSettlement == Id(a[0]);
                    case "within": { double d = _w.Near(_t.Order.Party, Id(a[0])); return !double.IsNaN(d) && d <= Expr.Number(a[1]); }
                    case "besieged": return _w.Besieged(H(a[0]));
                    case "siege_strength": return _w.SiegeStrength(H(a[0]));
                    case "inside_strength": return _w.InsideStrength(H(a[0]), me?.Id);
                    // at a siege of ours, the very number fight_side has for its besieger (together.one-reckoning)
                    case "relief_strength":
                        {
                            SettlementRow h = H(a[0]);
                            Fight f = me != null && h?.Besieger != null && AtOurSiege(h.Besieger, out _, out PartyRow leader) ? Weigh(leader.Id) : null;
                            return f != null ? f.Ours : _w.ReliefStrength(h, World.StrengthOf(me), me?.Id);
                        }
                    case "besieger":
                        {
                            SettlementRow h = H(a[0]);
                            if (h?.Besieger == null) return null;
                            return h.Faction == _w.Realm || _w.InView(h.Besieger) ? h.Besieger : null;
                        }
                    // a castle's or town's food (0.13.20): the realm's own only (another's is not known), none for a village
                    case "food_at": { SettlementRow h = H(a[0]); return h != null && h.Faction == _w.Realm && h.Food >= 0 ? (object)(double)h.Food : null; }
                    case "food_days_at":
                        {
                            SettlementRow h = H(a[0]);
                            if (h == null || h.Faction != _w.Realm || h.Food < 0) return null;
                            // with the food its own lords inside carry, which a siege draws on once its store runs out (0.19.5)
                            SiegeFoodRules.OwnLordsInside(_w.S, _w.Realm, h.Id, out float lordsFood, out float lordsEat);
                            return h.FoodPerDay > 0 ? (object)Math.Round(Math.Min(999.0, SiegeFoodRules.Days(h.Food, h.FoodPerDay, lordsFood, lordsEat)), 1) : 999.0;
                        }
                    case "stores_days_at":
                        {
                            SettlementRow h = H(a[0]);
                            if (h == null || h.Faction != _w.Realm || h.Food < 0) return null;
                            return h.FoodPerDay > 0 ? (object)Math.Round(Math.Min(999.0, h.Food / h.FoodPerDay), 1) : 999.0;
                        }
                    case "food_full_days_at":
                        {
                            SettlementRow h = H(a[0]);
                            if (h == null || h.Faction != _w.Realm || h.Food < 0) return null;
                            return h.FoodPerDay > 0 ? (object)Math.Round(h.FoodCap / h.FoodPerDay, 1) : 999.0;
                        }
                    case "raided": return H(a[0])?.VillageState == "BeingRaided";
                    case "looted": return H(a[0])?.VillageState == "Looted";
                    case "ours": return H(a[0])?.Faction == _w.Realm;
                    case "hostile": return _w.HostileFaction(H(a[0])?.Faction);
                    case "friendly": { SettlementRow h = H(a[0]); return h != null && (h.Faction == _w.Realm || _w.Ally(h.Faction)); }
                    case "fort": return World.IsFort(H(a[0]));
                    case "enemies_near": return (double)_w.EnemiesNear(Id(a[0]), Expr.Number(a[1])).Count;
                    case "enemy_strength_near": return _w.EnemiesNear(Id(a[0]), Expr.Number(a[1])).Sum(World.StrengthOf);
                    case "threat_near": return _w.ThreatStrength(Id(a[0]), Expr.Number(a[1]), JoinHours);
                    case "enemy_threat_near": return _w.EnemyThreat(Id(a[0]), Expr.Number(a[1]));
                    case "forces_near": return _w.ForcesNear(Id(a[0]), Expr.Number(a[1])) is List<KeyValuePair<string, double>> forces ? (object)forces.Sum(f => f.Value) : null;
                    case "strongest_force_near": return _w.ForcesNear(Id(a[0]), Expr.Number(a[1]))?.OrderByDescending(f => f.Value).Select(f => f.Key).FirstOrDefault();
                    case "other_fort": return _w.OtherFort(Id(a[0]), _t.Order.Party)?.Id;
                    case "refuge": return _w.ChooseRefuge(_t.Order.Party, Id(a[0]), Expr.Number(a[1]), null, out _, out _)?.Id;
                    case "would_hold": { SettlementRow h = H(a[0]); return h != null && World.IsFort(h) && (Unseen(h) || _w.Holds(h, _t.Order.Party, _w.ThreatStrength(h.Id, Expr.Number(a[1])))); }
                    case "strongest_enemy_near": return _w.EnemiesNear(Id(a[0]), Expr.Number(a[1])).OrderByDescending(World.StrengthOf).FirstOrDefault()?.Id;
                    case "weakest_enemy_near": return _w.EnemiesNear(Id(a[0]), Expr.Number(a[1])).OrderBy(World.StrengthOf).FirstOrDefault()?.Id;
                    // a party with what it would be fought with: every enemy who could join a fight with it within join_hours (World.Company)
                    case "company": return _w.CompanyStrength(Id(a[0]), JoinHours);
                    case "easiest_enemy_near": return _w.EnemiesNear(Id(a[0]), Expr.Number(a[1])).OrderBy(e => _w.CompanyStrength(e.Id, JoinHours)).FirstOrDefault()?.Id;
                    // our side of a fight there (0.12.4, World.SideStrength): the lord and every lord of ours who could get there within
                    // join_hours, and, at a holding, every one camped in our siege of it
                    case "side_strength":
                        {
                            string id = Id(a[0]);
                            if (me == null || !_w.Where(id, out float sx, out float sy)) return World.StrengthOf(me);
                            SettlementRow sh = _w.Holding(id);
                            if (sh != null && (sh.Gx != 0 || sh.Gy != 0)) { sx = sh.Gx; sy = sh.Gy; }
                            string camp = sh != null && _w.HostileFaction(sh.Faction) ? sh.Id : me.Besieging;
                            // Dec 7 (KNOWN-FAULTS 6): at an enemy party (a strike), only the lords aimed at it, marching with him or riding his loop beside him
                            PartyRow foe = sh == null && id != me.Id ? _w.Party(id) : null;
                            // at the besiegers of a castle or town of ours, the one number for it too: defend tells the agent the larger of this and relief_strength
                            if (foe != null && AtOurSiege(id, out _, out PartyRow leader) && Weigh(leader.Id) is Fight there) return there.Ours;
                            bool enemy = foe != null && (_w.HostileFaction(foe.Faction) || foe.Kind == "bandit" || foe.Kind == "hideout");
                            // in the open, the side fight_odds weighs (orders.our-side); a fight with the human player as it was, on the spot
                            if (enemy && !BesiegesOurs(foe)) return _w.InPerson(id) ? StrikeSide(me, foe, sx, sy, camp) : Weigh(id)?.Ours ?? World.StrengthOf(me);
                            // by himself: against what could reach him (guard.side)
                            if (id == me.Id) return Built(() => SideBy(_t, me, _w, DangerTo(_t, me, _w, 1), new List<PartyRow>()));
                            return _w.SideStrength(me, sx, sy, JoinHours, camp, Objectives(_t, id == me.Id ? null : id));
                        }
                    // ---------- Dec 7: the guard order's faults 1, 2, 4, 10 and 47 (docs/KNOWN-FAULTS.md) ----------
                    // the threat by the march clock, each enemy at its own pace (47), and leaving out a fight already weighed (2)
                    case "threat_within": return _w.ThreatWithin(Id(a[0]), Expr.Number(a[1]), JoinHours);
                    case "threat_besides": return me == null ? 0.0 : _w.ThreatWithin(me.Id, Expr.Number(a[1]), JoinHours, InFight(Id(a[0])));
                    case "would_hold_within": { SettlementRow h = H(a[0]); return h != null && World.IsFort(h) && (Unseen(h) || _w.Holds(h, _t.Order.Party, _w.ThreatWithin(h.Id, Expr.Number(a[1]), JoinHours))); }
                    case "would_hold_against": return HoldsAgainst(H(a[0]), Id(a[1]));
                    // our side in a fight with p, as fight_odds weighs it (2: the side a strike was decided with)
                    case "fight_side": { Fight f = Weigh(Id(a[0])); return f == null ? null : (object)f.Ours; }
                    // reach and catch (4)
                    case "catch_hours": return Nan(_w.CatchHours(me, Id(a[0])));
                    case "easiest_enemy_within":
                        {
                            double hours = Expr.Number(a[0]);
                            return me == null ? null : Picked("e" + hours, () => WithinReach(_w.EnemiesNear(me.Id, _w.PerHour(me) * hours).OrderBy(e => _w.CompanyStrength(e.Id, JoinHours)), hours));
                        }
                    case "weakest_bandit_within":
                        {
                            double hours = Expr.Number(a[0]);
                            return me == null ? null : Picked("b" + hours, () => WithinReach(_w.BanditsNear(me.Id, _w.PerHour(me) * hours).OrderBy(World.StrengthOf), hours));
                        }
                    // module 0.33.0: the weakest bandit hideout the realm knows to hold bands (seen with them, World.KnownHideouts) that he can reach within hours of his march
                    case "weakest_hideout_within":
                        {
                            double hours = Expr.Number(a[0]);
                            return me == null ? null : Picked("h" + hours, () => WithinReach(_w.HideoutsNear(me.Id, _w.PerHour(me) * hours).OrderBy(World.StrengthOf), hours));
                        }
                    // Dec 25 (harass from the ontology): the enemy he would strike near a place, or of those coming to it; the village he would raid; his shelter by his order's own rule; his group
                    case "to_strike":
                    case "to_strike_coming":
                    case "band_to_strike":
                    case "hideout_to_strike": return ToStrike(fn.ToLowerInvariant(), Expr.Number(a[0]), a[1] is List<object> places ? places.OfType<string>().ToList() : new List<string> { Id(a[1]) }, Expr.Number(a[2]),
                                                              a[3] as Dictionary<string, object>, Expr.Number(a[4]), Expr.Number(a[5]));
                    case "too_strong": return _tooStrong.Cast<object>().ToList();
                    case "guard_shelter":
                        {
                            string h = Id(a[0]), except = Id(a[2]);
                            double hours = Expr.Number(a[1]);
                            if (me == null || double.IsNaN(hours)) return null;
                            return Picked("g" + h + " " + hours + " " + except, () =>
                            {
                                List<PartyRow> g = _w.DangerWithin(me.Id, hours, 0, JoinHours, e => false);
                                return _w.ChooseRefuge(me.Id, World.IsFort(H(h)) && !_w.Besieged(H(h)) ? h : null, World.HoldRadius, g.OrderByDescending(World.StrengthOf).FirstOrDefault(), out _, out _,
                                                       g.Count == 0 ? -1 : g.Sum(World.StrengthOf), g.Count == 0 ? null : new HashSet<string>(g.Select(x => x.Id)), nearest: true, except: except)?.Id;
                            });
                        }
                    case "guard_elsewhere": { string h = Id(a[0]); return me == null ? null : Picked("o" + h, () => GuardPlace(me, _w, h, null)?.Id); }
                    case "village_to_raid":
                        {
                            string h = Id(a[0]);
                            double r = Expr.Number(a[1]), share = Expr.Number(a[3]);
                            var left = a[2] as Dictionary<string, object>;
                            if (me == null || h == null || double.IsNaN(r) || double.IsNaN(share)) return null;
                            return Picked("v" + h + " " + r + " " + share + " " + AloneNow(left), () => _w.S.Settlements
                                .Where(v => v.Kind == "village" && _w.HostileFaction(v.Faction) && (v.VillageState == null || v.VillageState == "Normal") && Within(v.Id, h, r) && !LeftAlone(left, v.Id))
                                .OrderBy(v => Far(_w.Distance(me.Id, v.Id)))
                                .FirstOrDefault(v => _w.ReachWithin(v.Id, _w.HoursFor(me, v.Id) + Expr.Number(Call("raid_hours", new object[] { v.Id }))) <= Expr.Number(Call("side_strength", new object[] { v.Id })) * share)?.Id);
                        }
                    case "shelter_for":
                        {
                            double hours = Expr.Number(a[0]);
                            return me == null || double.IsNaN(hours) ? null : Picked("s" + hours, () => ShelterFrom(_w.DangerWithin(me.Id, hours, 0, JoinHours, e => false), null)?.Id);
                        }
                    case "shelter_from":
                        {
                            PartyRow e = _w.Party(Id(a[0]));
                            return me == null || e == null ? null : Picked("f" + e.Id, () => ShelterFrom(new List<PartyRow> { _w.Lead(e) ?? e }, me.InSettlement)?.Id);
                        }
                    case "behind_walls": { PartyRow p = _w.Party(Id(a[0])); return p != null && World.IsFort(_w.Holding((_w.Lead(p) ?? p).InSettlement)); }
                    case "mates_total":
                        {
                            var counted = new HashSet<string>(StringComparer.Ordinal);
                            return new[] { me }.Concat(Mates()).Where(r => r != null).Select(r => _w.Lead(r) ?? r).Where(r => counted.Add(r.Id)).Sum(World.StrengthOf);
                        }
                    case "nearest_mate_out":
                        {
                            string x = Id(a[0]);
                            double r = Expr.Number(a[1]);
                            if (me == null) return null;
                            return Mates().Where(m => Within(m.Id, x, r) && InTheField(m)).OrderBy(m => Far(_w.Distance(me.Id, m.Id))).FirstOrDefault()?.Id;
                        }
                    // coming out of shelter together (1)
                    case "strength_out": return StrengthOut();
                    case "came_out_of": return CameOutOf(Id(a[0]));
                    // a food trip's hours (10)
                    case "feed_hours": return Nan(FeedHours(H(a[0])));
                    // module 0.24.3: the lords camped in our (or an ally's) siege of h now; those still on their way are not counted, since a sally from the walls
                    // or a relief's attack comes against the camp as it stands (Nov 24, run 20261124-1400-C2: Girda's camp of 1,600 was weighed as 5,900 with the lords due)
                    case "camp_strength":
                        {
                            if (me == null) return 0.0;
                            double camped = _w.CampStrength(Id(a[0]));
                            return camped > 0 ? camped : World.StrengthOf(me);
                        }
                    case "nearest_enemy": return _w.EnemiesNear(Id(a[0]), Expr.Number(a[1])).FirstOrDefault()?.Id;
                    case "army_near": return _w.EnemiesNear(Id(a[0]), Expr.Number(a[1])).Where(e => e.ArmyMen > 0).OrderByDescending(World.StrengthOf).FirstOrDefault()?.Id;
                    // enemy lords and armies near a place or heading for it, counted together (0.7.2): their strength, and who they are
                    case "relief_coming": return _w.ReliefComing(Id(a[0]), Expr.Number(a[1])).Sum(c => c.Strength);
                    case "relief_count": return (double)_w.ReliefComing(Id(a[0]), Expr.Number(a[1])).Count;
                    case "relief_of": return _w.ReliefText(Id(a[0]), Expr.Number(a[1]));
                    // the relief due within so many hours (by the game's marching rules), the hours until a camp may storm, and that in words (0.7.4)
                    case "relief_within": return _w.ReliefWithin(Id(a[0]), Expr.Number(a[1]), Expr.Number(a[2]));
                    // Dec 30 (safer orders): the enemies who could be at a place or a party within so many hours, wherever they are now, and ours held against them
                    case "reach_strength": return _w.WithinADay(Id(a[0]), Expr.Number(a[1])).Strength;
                    case "reach_men": return (double)_w.WithinADay(Id(a[0]), Expr.Number(a[1])).Men;
                    case "reach_count": return (double)_w.WithinADay(Id(a[0]), Expr.Number(a[1])).Lords;
                    case "reach_side": return _w.WithinADay(Id(a[0]), Expr.Number(a[1])).Ours;
                    case "reach_text": return _w.ReachText(Id(a[0]), Expr.Number(a[1]));
                    // and the order's lords who can't come any more, what a relief can still bring, and its line for the agent (orders.cant-come, orders.can-bring, relieve.asks)
                    case "lords_can_come": return (double)_t.Order.Lords.Count(p => CantCome(_w, p, MeetsAt(_t), _t.Order.Party) == null);
                    case "lost_text":
                        {
                            List<string> lost = _t.Order.Lords.Select(p => new { p, why = CantCome(_w, p, MeetsAt(_t), _t.Order.Party, NameOf(_t, p, _w)) }).Where(x => x.why != null).Select(x => NameOf(_t, x.p, _w) + " " + x.why).ToList();
                            return lost.Count == 0 ? null : string.Join("; ", lost);
                        }
                    case "can_bring": { ReliefForce force = ForceFor(H(a[0])); return force == null ? null : (object)SideOf(force, force.Waiting.Concat(force.Coming), out _, out _); }
                    case "can_bring_odds":
                        {
                            ReliefForce force = ForceFor(H(a[0]));
                            if (force?.Leader == null) return null;
                            double ours = SideOf(force, force.Waiting.Concat(force.Coming), out double theirs, out _);
                            return theirs / Math.Max(1, ours);
                        }
                    case "relief_line": { ReliefForce force = ForceFor(H(a[0])); 
                            if (force == null) return null;
                            // an order an agent wrote for a lord who waits to break that siege says the line for him, where no relief order of ours speaks for all
                            if (force.Speaker == null && _t.Def.Own && force.Waiting.Any(r => r.Id == (_w.Lead(Me) ?? Me)?.Id)) { force.Speaker = _t; string own = ReliefLine(force); force.Speaker = null; return own; }
                            return force.Speaker?.Order.Party == _t.Order.Party ? force.Line ?? (force.Line = ReliefLine(force)) : null;
                        }
                    case "prep_hours": return Nan(_w.PrepHours(Id(a[0])));
                    case "storm_text": return _w.StormText(Id(a[0]));
                    // what a lord's last sale brought, if he made it while this order ran (0.9.4, the sell order's call-back)
                    case "sale_text":
                        {
                            PartyRow r = _w.Party(Id(a[0]));
                            if (r == null) return "nothing known";
                            return !double.IsNaN(r.SaleHours) && r.SaleHours >= _t.Started - 0.01 && r.SaleText != null ? r.SaleText : "he had nothing to sell there";
                        }
                    case "strength_of": return _w.KnownStrength(Id(a[0]));
                    case "men_of": { int? n = _w.KnownMen(Id(a[0])); return n.HasValue ? (object)(double)n.Value : null; }
                    case "in_view": return _w.InView(Id(a[0]));
                    case "seen_ago": return SeenLater(_t, _w, Id(a[0])) is Dictionary<string, object> seen ? _w.Hours - Expr.Number(seen["at"]) : _w.SeenAgo(Id(a[0]));
                    case "gone": return _w.Gone(Id(a[0])) || NoEnemyNow(Id(a[0]));
                    case "nearest_fort": return _w.NearestFort(_t.Order.Party)?.Id;
                    case "nearest_own_fort": return OwnFort()?.Id;
                    // Dec 30 (safer orders): how long his food lasts beyond the way there, and whether the human player leads the siege camp at a place
                    case "food_past_home": return Nan(FoodPastHome());
                    case "my_camp": return MyCamp(_w.S, H(a[0])?.Id ?? _w.Party(Id(a[0]))?.Besieging);
                    case "engines_fight": { bool? f = _w.EnginesFight(Id(a[0])); return f.HasValue ? (object)f.Value : null; }
                    case "hours_unchanged": return _w.Hours - (_t.Memory.TryGetValue(ChangedKey, out object at) && at is double when ? when : _t.Started);
                    case "nearest_supply": return _w.NearestSupply(_t.Order.Party)?.Id;
                    case "ruler_target": return _w.RulerTarget();
                    case "next_village": return _w.NextVillage(Id(a[0]), Expr.Number(a[1]))?.Id;
                    case "lords_count": return (double)_t.Order.Lords.Count(p => _w.Party(p) != null);
                    case "lords_arrived":
                        {
                            int n = 0;
                            foreach (string p in _t.Order.Lords)
                            {
                                PartyRow r = _w.Party(p);
                                if (r == null) continue;
                                if ((me != null && r.ArmyLeader == me.Id) || _w.Distance(p, _t.Order.Party) <= 8) n++;
                            }
                            return (double)n;
                        }
                    // what a party is doing, where it is heading and where it is, as the realm knows it (in view now, else as last seen)
                    case "doing_of": return SeenLater(_t, _w, Id(a[0]))?["doing"] ?? _w.DoingOf(Id(a[0]));
                    case "toward_of": return _w.TowardOf(Id(a[0]));
                    case "where_of": return SeenLater(_t, _w, Id(a[0]))?["where"] ?? _w.WhereOf(Id(a[0]));
                    case "min": return Nan(Math.Min(Expr.Number(a[0]), Expr.Number(a[1])));
                    case "max": return Nan(Math.Max(Expr.Number(a[0]), Expr.Number(a[1])));
                    case "pick": return Expr.Truthy(a[0]) ? a[1] : a[2];
                    case "round": return Nan(Math.Round(Expr.Number(a[0])));
                    // ---------- 0.13: lists, tables, time, bandits, towns ----------
                    case "count": return a[0] is List<object> cl ? (double)cl.Count : a[0] is Dictionary<string, object> ct ? (double)ct.Count : (object)null;
                    case "first": return a[0] is List<object> fl && fl.Count > 0 ? fl[0] : null;
                    case "last": return a[0] is List<object> ll && ll.Count > 0 ? ll[ll.Count - 1] : null;
                    case "item":
                        {
                            double n = Expr.Number(a[1]);
                            return a[0] is List<object> il && !double.IsNaN(n) && n >= 0 && n < il.Count ? il[(int)Math.Floor(n)] : null;
                        }
                    case "contains": return a[0] is List<object> hl && hl.Any(x => Same(x, a[1]));
                    case "next":
                        {
                            if (!(a[0] is List<object> nl) || nl.Count == 0) return null;
                            int i = nl.FindIndex(x => Same(x, a[1]));
                            return nl[i < 0 ? 0 : (i + 1) % nl.Count];
                        }
                    case "decides_siege": { string x = Id(a[0]); return me != null && x != null && Decider(_w.S, _w.Realm, x) == me.Id; }
                    case "siege_unled": { string x = Id(a[0]); return me != null && x != null && Unled(_w.S, _w.Realm, x) == me.Id; }
                    case "stops_on":
                        {
                            if (!(a[0] is List<object> sl) || sl.Count == 0) return 1d;
                            double at0 = Expr.Number(a[1]);
                            int from = double.IsNaN(at0) ? 0 : (int)at0;
                            for (int k = 1; k <= sl.Count; k++)
                            {
                                SettlementRow stop = H(sl[(((from + k) % sl.Count) + sl.Count) % sl.Count]);
                                if (stop != null && (stop.Faction == _w.Realm || _w.Ally(stop.Faction)) && !_w.Besieged(stop)) return (double)k;
                            }
                            return 1d;
                        }
                    case "nearest_of": return a[0] is List<object> ol ? ol.Where(x => x is string).OrderBy(x => Far(_w.Near(_t.Order.Party, (string)x))).FirstOrDefault(x => !double.IsNaN(_w.Near(_t.Order.Party, (string)x))) : null;
                    case "next_due":
                        {
                            // the nearest place of the list not done in the last so many hours (by the table's entries, set to now when done)
                            if (!(a[0] is List<object> dl)) return null;
                            Dictionary<string, object> done = a[1] as Dictionary<string, object>;
                            double hours = Expr.Number(a[2]);
                            if (double.IsNaN(hours)) return null;
                            return dl.Where(x => x is string).Where(x =>
                            {
                                if (done == null || !done.TryGetValue((string)x, out object when)) return true;
                                double h = Expr.Number(when);
                                return double.IsNaN(h) || _w.Hours - h >= hours - 1e-6;
                            }).OrderBy(x => Far(_w.Near(_t.Order.Party, (string)x))).FirstOrDefault();
                        }
                    // Dec 24, for orders that tell of every enemy and not only the strongest (screen, watch): the enemies near a place as lists, the ones not told of yet,
                    // the ones nobody has seen for so long, and a list of them in words
                    case "enemy_armies": return EnemiesFrom(Id(a[0]), Expr.Number(a[1]), true);
                    case "enemy_lords": return EnemiesFrom(Id(a[0]), Expr.Number(a[1]), false);
                    case "all_due":
                        {
                            if (!(a[0] is List<object> dl)) return null;
                            Dictionary<string, object> done = a[1] as Dictionary<string, object>;
                            double hours = Expr.Number(a[2]);   // none: only the items without an entry
                            return dl.Where(x => x is string).Where(x =>
                            {
                                double h = done != null && done.TryGetValue((string)x, out object when) ? Expr.Number(when) : double.NaN;
                                return double.IsNaN(h) || _w.Hours - h >= hours - 1e-6;
                            }).ToList();
                        }
                    case "out_of_sight":
                        {
                            double hours = Expr.Number(a[1]);
                            return double.IsNaN(hours) ? null : IdsOf(a[0])?.Where(x => _w.Gone(x) || _w.SeenAgo(x) >= hours - 1e-6).Select(x => (object)x).ToList();
                        }
                    case "sight_text": return SightText(a[0] is string one ? new List<string> { one } : IdsOf(a[0]), Id(a[1]));
                    case "hours_since": { double h = Expr.Number(a[0]); return double.IsNaN(h) ? null : (object)(_w.Hours - h); }
                    case "weakest_bandit_near": return _w.BanditsNear(Id(a[0]), Expr.Number(a[1])).OrderBy(World.StrengthOf).FirstOrDefault()?.Id;
                    case "bandits_near": return (double)_w.BanditsNear(Id(a[0]), Expr.Number(a[1])).Count;
                    case "nearest_town": return _w.NearestTown(_t.Order.Party, true)?.Id;
                    case "nearest_town_of_realm": return _w.NearestTown(_t.Order.Party, false)?.Id;
                    // ---------- 0.16: what a stop has for him, counted each hour for the holdings his order names (Offers.Fill) ----------
                    case "offers": return OffersAt(me, Id(a[0]));
                    case "offers_of":
                        {
                            PartyRow r = _w.Party(Id(a[0]));
                            return r != null && r.Faction == _w.Realm ? OffersAt(r, Id(a[1])) : null;
                        }
                    // ---------- 0.16: the lieutenant's orders' ways, made general rules (docs/TOOLS.md) ----------
                    case "fight_hours": { Fight f = Weigh(Id(a[0])); return f == null ? null : (object)f.Hours; }
                    case "fight_odds": { Fight f = Weigh(Id(a[0])); return f == null ? null : (object)f.Odds; }
                    case "needed": return Needed(Id(a[0]), Expr.Number(a[1]));
                    case "lords_near": { string x = Id(a[0]); double r = Expr.Number(a[1]); return (double)_t.Order.Lords.Count(p => _w.Party(p) != null && _w.Near(p, x) <= r); }
                    case "group_strength":
                        {
                            // 0.25.0 (item 8): each army once, by its leader, and no lord falling back, sheltering, inside walls or in another fight
                            string x = Id(a[0]);
                            double r = Expr.Number(a[1]);
                            var counted = new HashSet<string>(StringComparer.Ordinal);
                            double sum = 0;
                            if (me != null && Close(me.Id, x, r)) sum += GroupShare(me, x, counted);
                            foreach (string p in _t.Order.Lords) { PartyRow lr = _w.Party(p); if (lr != null && lr.Faction == _w.Realm && Close(p, x, r)) sum += GroupShare(lr, x, counted); }
                            return sum;
                        }
                    case "group_within":
                        {
                            // 0.25.0 (item 8): the same group counted by road: the lord and the order's lords (and this order's other lords at the same place) who can be at x within
                            // so many hours by the march clock, each army once
                            string x = Id(a[0]);
                            double hours = Expr.Number(a[1]);
                            if (me == null || x == null || double.IsNaN(hours) || !_w.Locate(x, out float gx, out float gy, out _, out _)) return 0.0;
                            var counted = new HashSet<string>(StringComparer.Ordinal);
                            double sum = 0;
                            foreach (PartyRow lr in new[] { me }.Concat(Mates()))
                            {
                                if (lr == null || !_w.CanReachWithin(_w.SeenOf(lr), gx, gy, hours, out _)) continue;
                                sum += GroupShare(lr, x, counted);
                            }
                            return sum;
                        }
                    case "group_offers":
                        {
                            string h = Id(a[0]);
                            double sum = 0;
                            bool known = false;
                            foreach (PartyRow r in new[] { me }.Concat(_t.Order.Lords.Select(_w.Party)))
                                if (r != null && r.Faction == _w.Realm && OffersAt(r, h) is double n) { sum += n; known = true; }
                            return known ? (object)sum : null;
                        }
                    case "marching_on":
                        {
                            string h = Id(a[0]);
                            if (_w.Holding(h) == null) return null;
                            return _w.EnemiesNear(h, Expr.Number(a[1])).Where(e => _w.TowardOf(e.Id) == h).OrderByDescending(World.StrengthOf).FirstOrDefault()?.Id;
                        }
                    case "marched_on": return MarchedOn(_w, Id(a[0]), Expr.Number(a[1]));
                    case "hours_aside": return AsideHours(_t);
                    case "marched_anew": return MarchedOn(_w, Id(a[0]), Expr.Number(a[1]), true);
                    case "feed_gain":
                        {
                            // 0.25.0 (item 20): the days of a holding's eating a food trip of his would add, his spare food and the best market's together (World.FeedMarket)
                            SettlementRow h = H(a[0]);
                            if (me == null || h == null || h.Faction != _w.Realm || h.Food < 0) return null;
                            double days = _t.Settings.TryGetValue("days", out double dd) ? dd : 10, keep = _t.Settings.TryGetValue("keep_days", out double kd) ? kd : 3;
                            _w.FeedMarket(me, h, days, keep, out double gain);
                            return Math.Round(gain, 2);
                        }
                    // ---------- 0.19: the battle facts, the game's quick reaction mirrored, a group on one order at one place, raids, a siege of yours ----------
                    case "in_person": return _w.InPerson(Id(a[0]));
                    case "in_battle_of": { bool? b = _w.InBattleOf(Id(a[0])); return b.HasValue ? (object)b.Value : null; }
                    case "battle_hours_left":
                        {
                            BattleRow b = _w.BattleOf(Id(a[0]));
                            double h = b == null ? double.NaN : HoursLeft(b, _w);
                            return double.IsNaN(h) ? null : (object)Math.Round(h, 1);
                        }
                    case "battle_foe_of": return _w.BattleFoeOf(Id(a[0]));
                    case "pace_of": { double? p = _w.PaceOf(Id(a[0])); return p.HasValue && !double.IsNaN(p.Value) ? (object)Math.Round(p.Value, 2) : null; }
                    case "joins_army": return _w.JoinsArmy(Id(a[0]));
                    case "disorganized_of": { double? d = _w.DisorganizedOf(Id(a[0])); return d.HasValue ? (object)d.Value : null; }
                    case "retreated": { bool? r = _w.Retreated(Id(a[0])); return r.HasValue ? (object)r.Value : null; }
                    case "would_attack": { World.Initiative q = _w.QuickReaction(Id(a[0]), Id(a[1])); return q == null ? null : (object)(q.Attack > 1); }
                    case "would_flee": { World.Initiative q = _w.QuickReaction(Id(a[0]), Id(a[1])); return q == null ? null : (object)(q.Avoid > 1 && q.Attack <= 1); }
                    case "mates": return Mates().Select(r => (object)r.Id).ToList();
                    case "nearest_mate":
                        {
                            string x = Id(a[0]);
                            double r = Expr.Number(a[1]);
                            if (me == null) return null;
                            return Mates().Where(m => Close(m.Id, x, r)).OrderBy(m => Far(_w.Distance(me.Id, m.Id))).FirstOrDefault()?.Id;
                        }
                    case "mates_strength":
                        {
                            string x = Id(a[0]);
                            double r = Expr.Number(a[1]);
                            var counted = new HashSet<string>(StringComparer.Ordinal);
                            // Dec 7 (KNOWN-FAULTS 39; doctrine run day 97: "against 0 of Aragorn's harassing group there", Aragorn 24.6 from Dale's centre, within 24 of its
                            // gate): measured as within() measures, to the nearer of a holding's centre and gate, so a lord within() counts here too
                            double sum = me != null && Within(me.Id, x, r) ? GroupShare(me, x, counted) : 0;
                            foreach (PartyRow m in Mates()) if (Within(m.Id, x, r)) sum += GroupShare(m, x, counted);
                            return sum;
                        }
                    case "could_reach": return _w.ReachWithin(Id(a[0]), Expr.Number(a[1]));
                    case "raid_hours":
                        {
                            // the game's raid (DefaultRaidModel.CalculateHitDamage): (the square root of the raiders + 5) / 900 of the village's health an hour, from full
                            // health (a village's health is seen only while it is raided), and an hour for its militia first; TAOM's peoples' gifts left out
                            SettlementRow v = H(a[0]);
                            if (v == null || v.Kind != "village" || v.VillageState == "Looted" || me == null) return null;
                            double health = v.VillageState == "BeingRaided" ? Math.Max(0, v.HitPoints) : 1;
                            double rate = (Math.Sqrt(Math.Max(0, World.MenOf(me))) + 5) / 900.0;
                            return Math.Round(health / rate + 1, 1);
                        }
                    case "our_siege": return _w.OurSiege(H(a[0]));
                    case "storm_need": { double? n = _w.StormNeed(Id(a[0])); return n.HasValue ? (object)Math.Round(n.Value) : null; }
                    case "storm_odds": { double? o = _w.StormOdds(Id(a[0])); return o.HasValue ? (object)Math.Round(o.Value, 3) : null; }
                    case "walls_left": { double? wl = _w.WallsLeft(Id(a[0])); return wl.HasValue ? (object)Math.Round(wl.Value, 3) : null; }
                    case "walls_down_in": return Nan(_w.WallsDownIn(Id(a[0])));
                    case "enemy_engines": { int? n = _w.EnemyEngines(Id(a[0])); return n.HasValue ? (object)(double)n.Value : null; }
                    case "storming": return _w.Storming(Id(a[0]));
                    case "camp_battle": return _w.CampBattle(Id(a[0]));
                    case "storm_others": { World.StormCheckResult c = _w.StormCheck(Id(a[0])); return World.OthersText(c); }
                    case "storm_hours": { World.StormCheckResult c = _w.StormCheck(Id(a[0])); return c != null ? (object)Math.Round(c.Hours, 1) : null; }
                    case "storm_whole": { World.StormCheckResult c = _w.StormCheck(Id(a[0])); return c != null ? (object)c.WholeRealm : null; }
                    case "storm_reach": { World.StormCheckResult c = _w.StormCheck(Id(a[0])); return c != null && !double.IsNaN(c.RealmReach) ? (object)Math.Round(c.RealmReach) : null; }
                    case "storm_realm": { World.StormCheckResult c = _w.StormCheck(Id(a[0])); return c?.Realm; }
                    case "storm_far": { World.StormCheckResult c = _w.StormCheck(Id(a[0])); return c?.Farthest; }
                    case "storm_relief": { World.StormCheckResult c = _w.StormCheck(Id(a[0])); return c != null ? (object)Math.Round(c.ReliefStrength) : null; }
                    case "storm_clear": { World.StormCheckResult c = _w.StormCheck(Id(a[0])); double keep = Expr.Number(a[1]); return c != null ? (object)c.Clear(double.IsNaN(keep) ? 0 : keep) : null; }
                    case "fall_back":
                        {
                            // where the safety rule would take him from the forces within r of him (and those who could join them within join_hours): the first castle or town of
                            // yours or an ally's he reaches before them whose defenders, with him, would hold it, else the nearest he reaches first that takes him farther from them
                            double r = Expr.Number(a[0]);
                            if (me == null || double.IsNaN(r)) return null;
                            List<PartyRow> g = _w.DangerAround(me.Id, r, JoinHours, e => false);
                            if (g.Count == 0) return _w.ChooseRefuge(me.Id, null, World.HoldRadius, null, out _, out _)?.Id;
                            PartyRow lead = g.OrderByDescending(World.StrengthOf).First();
                            return _w.ChooseRefuge(me.Id, null, World.HoldRadius, lead, out _, out _, g.Sum(World.StrengthOf), new HashSet<string>(g.Select(x => x.Id)))?.Id;
                        }
                }
                throw new InvalidOperationException("no function " + fn);
            }

            /// <summary>Our own nearest castle or town that isn't besieged: where he withdraws to.</summary>
            private SettlementRow OwnFort() => _w.NearestFort(_t.Order.Party, h => h.Faction == _w.Realm);

            /// <summary>
            /// The days of food he has left once he has marched to OwnFort (besiege.food-home): what he carries himself, for in a siege camp each lord's men eat only that, and the grain on its way that
            /// reaches him before it is gone (besiege.hungry-grain). NaN when his food isn't known, or there is no such place or no way to it.
            /// </summary>
            private double FoodPastHome()
            {
                PartyRow me = Me;
                if (me == null || (me.FoodDays < 0 && me.FoodItems < 0)) return double.NaN;
                double way = OwnFort() is SettlementRow home ? _w.HoursFor(me, home.Id) : double.NaN;
                if (double.IsNaN(way)) return double.NaN;
                // the game counts whole days; by the items and what is eaten the hours are known too. Where neither says what his men eat, the game's rule does: one item a day for 20 men
                double eats = me.FoodEats > 0 ? me.FoodEats : me.FoodItems > 0 && me.FoodDays > 0 ? (double)me.FoodItems / me.FoodDays : Math.Max(1, me.Men + me.Wounded) / 20.0;
                double days = me.FoodItems >= 0 && me.FoodEats > 0 ? me.FoodItems / me.FoodEats : Math.Max(0, me.FoodDays);
                foreach (GrainDue g in (me.GrainComing ?? new List<GrainDue>()).OrderBy(g => g.ArrivesAt))
                    if (g.ArrivesAt <= _w.Hours + days * 24 + 1e-6) days += g.Amount / eats;
                return days - way / 24;
            }

            /// <summary>Does his order's table leave this one alone for now (Dec 25): its entry for it is later than this hour?</summary>
            private bool LeftAlone(Dictionary<string, object> left, string id) => left != null && id != null && left.TryGetValue(id, out object until) && Expr.Number(until) > _w.Hours;

            /// <summary>Those a table leaves alone this hour, for the name a pick is kept under.</summary>
            private string AloneNow(Dictionary<string, object> left) => left == null ? "" : string.Join(" ", left.Keys.Where(k => LeftAlone(left, k)).OrderBy(k => k, StringComparer.Ordinal));

            /// <summary>
            /// The enemy to strike now (Dec 25: harass.strikes, guard.strikes, guard.next-weakest): of the lords and armies, the bands or the hideouts within r of one of these places that he can reach and
            /// catch within the hours, the weakest whom his bar lets him go at and for whom he is needed; lords and armies together with those who could join their fight. One he leaves alone, one inside
            /// walls, one others go at or one too strong doesn't hide the next, but only LooksAt of a kind are weighed in an hour. Looked up once a step for the same question and the same enemies left alone.
            /// </summary>
            private object ToStrike(string kind, double hours, List<string> places, double r, Dictionary<string, object> left, double odds, double enough)
            {
                PartyRow me = Me;
                places = places.Where(x => x != null).ToList();
                if (me == null || places.Count == 0 || double.IsNaN(hours) || double.IsNaN(r)) return null;
                return Picked(kind + " " + string.Join(",", places) + " " + r + " " + hours + " " + odds + " " + enough + " but " + AloneNow(left), () =>
                {
                    double far = _w.PerHour(me) * hours;
                    bool Fits(PartyRow e) => !LeftAlone(left, e.Id) && (kind == "hideout_to_strike" || !World.IsFort(_w.Holding(e.InSettlement)))
                                             && places.Any(x => Within(e.Id, x, r) || (kind == "to_strike_coming" && Within(e.Id, x, 2 * r) && _w.TowardOf(e.Id) == x));
                    IEnumerable<PartyRow> sorted = kind == "band_to_strike" ? _w.BanditsNear(me.Id, far).Where(Fits).OrderBy(World.StrengthOf)
                                                 : kind == "hideout_to_strike" ? _w.HideoutsNear(me.Id, far).Where(Fits).OrderBy(World.StrengthOf)
                                                 : _w.EnemiesNear(me.Id, far).Where(Fits).OrderBy(e => _w.CompanyStrength(e.Id, JoinHours));
                    int looked = 0;
                    foreach (PartyRow e in sorted)
                    {
                        if (!(_w.HoursFor(me, e.Id) <= hours && _w.CatchHours(me, e.Id) <= hours) || !Needed(e.Id, enough)) continue;
                        if (OddsAt(e.Id) <= odds) return e.Id;
                        _tooStrong.Add(e.Id);
                        if (++looked >= LooksAt) return null;
                    }
                    return null;
                });
            }

            /// <summary>How many enemies of a kind an order weighs in an hour when it looks for one to strike, the weakest first.</summary>
            private const int LooksAt = 4;
            private readonly HashSet<string> _tooStrong = new HashSet<string>(StringComparer.Ordinal);

            /// <summary>Where he shelters by his own order's rule (harass.shelters): the friendly castle or town he reaches first, and before these enemies, that would hold against them with him inside.</summary>
            private SettlementRow ShelterFrom(List<PartyRow> danger, string except)
            {
                PartyRow me = Me;
                if (me == null) return null;
                PartyRow lead = danger.OrderByDescending(World.StrengthOf).FirstOrDefault();
                SettlementRow h = lead == null ? _w.ChooseRefuge(me.Id, null, World.HoldRadius, null, out bool holds, out _, soonest: true, except: except)
                                               : _w.ChooseRefuge(me.Id, null, World.HoldRadius, lead, out holds, out _, danger.Sum(World.StrengthOf), new HashSet<string>(danger.Select(x => x.Id)), soonest: true, except: except);
                return holds ? h : null;
            }

            /// <summary>Is a lord of the group out in the open (Dec 25): neither inside walls nor on his way to a shelter?</summary>
            private bool InTheField(PartyRow r)
            {
                PartyRow lead = _w.Lead(r) ?? r;
                if (World.IsFort(_w.Holding(lead.InSettlement))) return false;
                ToolInstance o = ForParty(lead.Id);
                return o == null || o.Finished || (o.Shelter == null && !(MoveNow(o, out Move m) && m.Verb == "enter"));
            }

            /// <summary>
            /// The lord's group (0.19, the language's mates): the other lords of the realm holding the same order at the same place (its at, else its target), and
            /// the lords the order names; each once, never the lord himself, only those with a party now.
            /// </summary>
            private List<PartyRow> Mates()
            {
                var list = new List<PartyRow>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                if (Me != null) seen.Add(Me.Id);
                void Add(string party)
                {
                    PartyRow r = _w.Party(party);
                    if (r != null && r.Faction == _w.Realm && seen.Add(r.Id)) list.Add(r);
                }
                string at = _t.Order.At, target = _t.Order.Target;
                if (at != null || target != null)
                    foreach (ToolInstance o in ById.Values)
                    {
                        if (o.Id == _t.Id || o.Finished || o.Def == null || !string.Equals(o.Def.Name, _t.Def?.Name, StringComparison.OrdinalIgnoreCase)) continue;
                        if (at != null ? o.Order.At != at : o.Order.Target != target) continue;
                        Add(o.Order.Party);
                    }
                foreach (string p in _t.Order.Lords) Add(p);
                return list;
            }

            /// <summary>
            /// What one lord of a group adds to its count at x (0.25.0, item 8: the camp strike's count at Goblin Town put our side at 32,913-34,061 while the safety
            /// rule was pulling nine of those lords away): his army's strength once, by its leader, whoever of it holds the order (counted keeps the leaders already
            /// counted); nothing for a lord falling back or sheltering on his order, inside the walls of a castle or town, or fighting elsewhere than at x.
            /// </summary>
            private double GroupShare(PartyRow r, string x, HashSet<string> counted)
            {
                if (r == null) return 0;
                PartyRow lead = _w.Lead(r) ?? r;
                if (!counted.Add(lead.Id)) return 0;
                SettlementRow inside = _w.Holding(lead.InSettlement);
                // 0.25.5 (Nov 27, run 20261127-0430-C1): a guard or harass group inside a castle or town together counts itself, the asking lord too, when he holds a
                // guard or harass order inside the same holding and this lord holds one: harass's withdraw check, weighed while sheltering, counted neither the
                // mates inside nor the lord himself, so after 12 hours inside any enemy that could reach its place sent the group home
                bool together = inside != null && World.IsFort(inside) && Me != null && Me.InSettlement == lead.InSettlement && GuardOrHarass(_t) && GuardOrHarass(ForParty(lead.Id));
                if (inside != null && World.IsFort(inside) && !together) return 0;
                if (lead.InBattle && x != null)
                {
                    // 0.25.3 (Nov 27, run 20261126-1838-C2, day 125 at Lasgalor): a fight at the order's own place or with its target is never "elsewhere". The agent's
                    // camp strike weighs mates_strength(me, group_r), so x is the late lord himself, and the lords already fighting at the camp counted for nothing:
                    // "the group read 4,032 against 6,589 near the fort, and the stragglers held back while their mates fought on alone" (and Silivren at Dûglarshun)
                    BattleRow b = _w.BattleOf(lead.Id);
                    bool At(string place) => place != null && b != null
                                             && (b.Settlement == place || (_w.Where(place, out float bx, out float by) && (b.X - bx) * (b.X - bx) + (b.Y - by) * (b.Y - by) <= 9));
                    string target = _t.Order.Target == null ? null : _w.Party(_t.Order.Target)?.Id ?? _t.Order.Target;
                    bool here = At(x) || At(_t.Order.At) || (_t.HasCurrent && At(_t.Current.Place))
                                || (b != null && target != null && World.SideIn(b, target) != null)
                                || (b != null && _t.Order.At != null && _w.Holding(_t.Order.At)?.Besieger is string besieger && World.SideIn(b, besieger) != null);
                    if (!here) return 0;
                }
                if (!together)
                    foreach (ToolInstance o in ById.Values)
                        if (o.Order.Party == lead.Id && !o.Finished && o.Shelter != null) return 0;
                return World.StrengthOf(lead);
            }

            /// <summary>
            /// The enemy armies in view within r of a place (a holding at its gate, where a post stands and a patrol goes round), or the enemy lords there who are in no
            /// army, nearest first (Dec 24); none for a place not known or no r, so that no rule fires on it. Their names are kept, so one told of is still named once its
            /// party is gone.
            /// </summary>
            private List<object> EnemiesFrom(string place, double r, bool armies)
            {
                if (place == null || double.IsNaN(r) || !_w.Locate(place, out float px, out float py, out _, out _)) return null;
                double Off(PartyRow e) => Math.Sqrt((e.X - px) * (e.X - px) + (e.Y - py) * (e.Y - py));
                List<PartyRow> near = _w.Enemies.Where(e => e.ArmyMen > 0 == armies && Off(e) <= r).OrderBy(Off).ToList();
                foreach (PartyRow e in near) RememberName(e.Id, _w);
                return near.Select(e => (object)e.Id).ToList();
            }

            /// <summary>The ids in a list, or the keys of a table that have an entry; null for anything else.</summary>
            private static List<string> IdsOf(object v)
                => v is List<object> l ? l.OfType<string>().ToList() : v is Dictionary<string, object> t ? t.Where(kv => kv.Value != null).Select(kv => kv.Key).ToList() : null;

            /// <summary>
            /// Parties in words (Dec 24): each one in view as what it is to the realm, with its men, strength, distance from a place, what it does and where it is; each one
            /// out of view as last seen; each one whose party is gone as beaten or taken. None for no party at all.
            /// </summary>
            private string SightText(List<string> ids, string place)
            {
                if (ids == null) return null;
                ids = ids.Where(id => _w.Party(id) != null || NamesSeen.ContainsKey(id) || _w.Name(id) != id).Where(id => _w.Holding(id) == null && !Spots.Is(id)).ToList();
                if (ids.Count == 0) return null;
                return string.Join(". Also ", ids.Select(id =>
                {
                    string name = _w.Name(id), doing = _w.DoingOf(id);
                    if (name == id && NamesSeen.TryGetValue(id, out string known)) name = known;
                    string last = doing != null ? "; when last seen it was " + doing + ", " + _w.WhereOf(id) : "";
                    if (_w.Gone(id)) return name + " has been beaten or taken: its party is no longer on the map" + last;
                    if (!_w.InView(id)) return name + " has gone out of sight" + last + (doing != null ? ", " + Forecast.HoursText(_w.SeenAgo(id)) + " ago" : "");
                    double off = _w.CrowDistance(id, place), strength = _w.KnownStrength(id) ?? 0;
                    return What(_w.Party(id)) + ": " + name + ", " + Text.N(_w.KnownMen(id) ?? 0) + " men, strength " + Text.N((int)Math.Round(strength))
                           + (double.IsNaN(off) ? "" : ", " + Text.D((float)off) + " from there") + "; " + doing + "; " + _w.WhereOf(id);
                }));
            }

            /// <summary>An order as the agent wrote it (a next order), in words with nothing left out: what, where, at whom, with whom, its options, and what comes after it.</summary>
            private string OrderInFull(JObject o)
            {
                string Named(JToken id)
                {
                    string s = (id is JArray one ? (string)one.FirstOrDefault() : (string)id)?.Trim().Trim('[', ']');
                    if (string.IsNullOrEmpty(s)) return null;
                    PartyRow led = _w.Party(s) ?? _w.S.Parties.FirstOrDefault(r => r.Leader == s);
                    string name = led != null ? _w.Name(led.Id) : _w.Name(s);
                    return name == s ? s : name + " [" + s + "]";
                }
                string All(JToken list) => list is JArray l ? string.Join(", ", l.Select(Named).Where(x => x != null)) : string.Join(", ", (((string)list) ?? "").Split(',').Select(x => Named(x)).Where(x => x != null));
                var sb = new StringBuilder((string)(o["do"] ?? o["order"] ?? o["verb"]) ?? "?");
                if (Named(o["at"] ?? o["place"]) is string at) sb.Append(" ").Append(at);
                if (Named(o["target"]) is string target) sb.Append(" ").Append(target);
                if (o["lords"] != null && All(o["lords"]) is string lords && lords.Length > 0) sb.Append(" with ").Append(lords);
                if (o["places"] != null && All(o["places"]) is string places && places.Length > 0) sb.Append(", places ").Append(places);
                IEnumerable<JProperty> given = o.Properties().Where(p => p.Name != "poke");
                if (o["settings"] is JObject set) given = set.Properties().Concat(given);
                List<string> options = given.Where(p => p.Value.Type == JTokenType.Integer || p.Value.Type == JTokenType.Float).Select(p => p.Name + " " + ToolDef.Num((double)p.Value)).ToList();
                if (options.Count > 0) sb.Append(" (").Append(string.Join(", ", options)).Append(")");
                if (o["then"] is JObject next) sb.Append("; then ").Append(OrderInFull(next));
                return sb.ToString();
            }

            /// <summary>What a party in view is to the realm: "an enemy army", "one of your lords", "a band of bandits".</summary>
            private string What(PartyRow r)
            {
                if (r.Kind == "bandit") return "a band of bandits";
                if (r.Kind == "hideout") return "a bandit hideout";
                string what = r.ArmyMen > 0 ? "army" : r.Kind == "lord" ? "lord" : "party";
                return _w.Own(r) ? "your own " + what : _w.Ally(r.Faction) ? "an ally's " + what : _w.HostileFaction(r.Faction) ? "an enemy " + what : "a " + what + " of a realm you are not at war with";
            }

            /// <summary>Two values the same (ids without regard to case), as the language's == has it.</summary>
            private static bool Same(object x, object y)
            {
                if (x == null || y == null) return x == null && y == null;
                if (x is string sx && y is string sy) return string.Equals(sx, sy, StringComparison.OrdinalIgnoreCase);
                double a = Expr.Number(x), b = Expr.Number(y);
                return !double.IsNaN(a) && !double.IsNaN(b) ? Math.Abs(a - b) < 1e-9 : Equals(x, y);
            }

            /// <summary>
            /// Is it an enemy no longer, his realm being no longer at war with ours (Dec 24, the entry orders.gone; a hunter whose enemy made peace stood still for good)? The enemy the
            /// order was given for, whoever he is with now, or one of another realm its rules picked. Never a lord of ours or an ally's, nor bandits, who are at war with everyone. A watch may
            /// name a lord of a realm we never fought, and no rule tells which he is, so for a watch only who has left the map is gone, as before. Not asked in the hour an order is given:
            /// the order door has just seen the war in the game itself, and the realm's picture may be older than it.
            /// </summary>
            private bool NoEnemyNow(string id)
            {
                PartyRow r = _w.Party(id);
                if (r == null || r.Kind == "bandit" || r.Kind == "hideout" || _w.HostileFaction(r.Faction) || _w.FirstLook || ReferenceEquals(_t.Def, WatchDef)) return false;
                if (id == _t.Order.Target) return _t.Def.Target == "enemy_lord";
                return !_w.Own(r) && !_w.Ally(r.Faction) && !_t.Order.Lords.Contains(id);
            }

            /// <summary>
            /// An ally's castle or town he is in, or his order is for, whose defenders the realm can't see (Dec 25): it is never called weak, so he doesn't leave it for that. Any other such place he
            /// asks about as a shelter, and there it doesn't count as one that would hold (World.Holds).
            /// </summary>
            private bool Unseen(SettlementRow h) => _w.Ally(h.Faction) && !_w.SeesInside(h) && (h.Id == _t.Order.At || h.Id == Me?.InSettlement);

            /// <summary>
            /// Would the castle or town, with him inside, hold against this one enemy (Dec 25, my rule for a lord who leaves or gives a place up): p's own army, or, once p lies in a siege of it, the
            /// whole camp; nobody who only stands near counts, however strong. Never no without knowing: not for a place whose defenders the realm can't see, nor for an enemy it knows no strength of.
            /// </summary>
            private bool HoldsAgainst(SettlementRow h, string p) => _w.HoldsAgainst(h, p, _t.Order.Party);

            /// <summary>A distance to sort by, the unknown last.</summary>
            private static double Far(double d) => double.IsNaN(d) ? double.MaxValue : d;

            private static object Nan(double d) => double.IsNaN(d) ? null : (object)d;
        }
    }
}
