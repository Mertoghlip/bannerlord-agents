using System;
using System.Collections.Generic;
using System.Linq;
using Helpers;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Library;
using BannerlordAgents.Tools;

namespace BannerlordAgents
{
    /// <summary>
    /// Orders for lords, from three sources:
    /// - "agent": the agent's answer files (AgentChannel), for the watched realm's lords;
    /// - "hand": the console (agents.order), the same orders typed by hand, for testing;
    /// - "you": the player ordering their own vassals directly (agents.vassal), recorded as the player's decision.
    ///
    /// The agent's and the console's orders are moves and tools of the behavior language (docs/TOOLS.md): the lord is
    /// held here, and the tool runner on the worker (Tools.Runner) decides each move from the realm's own view; this
    /// side makes the moves, re-issues them when the game turns the lord away, and ends the hold when the lord is lost.
    /// Armies are formed, joined, left and broken up here, by the game's own rules and influence prices. Vassal orders
    /// keep the simple one-step verbs.
    ///
    /// A held lord is moved with the game's own commands, and the game's AI is told to stop making his decisions. That
    /// switch is SAVED with the game (MobilePartyAi.DoNotMakeNewDecisions is a saveable property), so just before every
    /// save, autosaves included, every held lord is handed back to the game, checked, and taken back right after: a save
    /// never holds a lord frozen by us. Orders live only in memory and are cleared whenever a campaign is loaded.
    ///
    /// Every order is traced start to finish (docs/LOGGING.md). Game's thread only.
    /// </summary>
    internal static class Orders
    {
        internal sealed class HandOrder
        {
            public int Id;
            public MobileParty Party;
            public Hero Lord;
            public Kingdom Realm;
            public string Source = "hand";
            public int Poke = -1;
            public string Verb;
            public Settlement Place;
            public MobileParty Target;
            /// <summary>For "toward": the point it marches to; for a patrol kept within Radius of its holding, the point it is walking to now.</summary>
            public float X, Y;
            /// <summary>A patrol's reach from its holding (the tool's radius); 0 leaves the patrol to the game, which ranges half a day's march out.</summary>
            public float Radius;
            /// <summary>A patrol's least distance from its holding's gate (0.19, a tool's standoff); 0 keeps it at a quarter of Radius.</summary>
            public float Radius0;
            public bool HasPoint;
            /// <summary>The move goes at its target to fight it, whatever its verb (Runner's Move.Fights): the closing in before an attack, or the ride to where he was last seen.</summary>
            public bool Fights;
            /// <summary>A tool order: its runner instance and its name (0 and null for a plain vassal order).</summary>
            public int ToolId;
            public string Tool;
            public string ToolText;
            /// <summary>The tool order's every part (ToolOrder.Signature), to keep it when the very same order comes again (0.12.0).</summary>
            public string Signature;
            /// <summary>One of our own orders: the fingerprint of the definition its run works by (Dec 24; null for an agent's own, whose version its signature holds).</summary>
            public string Definition;
            /// <summary>The tool order has a next order (then), so that the news of its end can say what became of it (0.14.2).</summary>
            public bool HasNext;
            public double Since;
            public double ArrivedAt = -1;
            public int Reissued;
            public bool Arrived;
            public float BestDistance = float.MaxValue;
            public double LastProgressAt;
            /// <summary>Where he last stood more than a unit from the place before, and when (the stuck check: he must also have stood still).</summary>
            public bool HasLastSpot;
            public float LastSpotX, LastSpotY;
            public double LastMovedAt;
            public bool StuckAlarmed, FightAlarmed;
            /// <summary>When the "order fought" alarm last fired for this order (Dec 7, KNOWN-FAULTS 8: at most once a day; never cleared by a new move).</summary>
            public double FightAlarmAt = double.NaN;
            /// <summary>A join order has seen its army (so an army missing later broke up, rather than not having formed yet).</summary>
            public bool JoinedSeen;
            public readonly List<double> ReissueTimes = new List<double>();
            /// <summary>A tool order's settings as given (0.13.19: garrison_floor for its recruiting stops, the supply order's days and keep_days); a default where one is not given.</summary>
            public Dictionary<string, double> Settings = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            /// <summary>The supply move's holding (0.13.19), while Place is the market he buys at on the way.</summary>
            public Settlement SupplyFor;
            /// <summary>The move is a step of a longer tool (0.17.4, Runner's Move.Step): a supply move that ends hands back to the tool's rules instead of ending the order.</summary>
            public bool Step;
            /// <summary>A guard of a group (defend with other lords): they take turns at the volunteers of their loop (Runner's take), so he doesn't sweep a stop on arriving (orders.volunteers).</summary>
            public bool Grouped;
            /// <summary>
            /// The holdings a tool order names (its at, then its places, 0.16): the hourly copy counts the volunteers he could take at each
            /// (Offers, the language's offers), so a loop can pass by a stop that has nothing for him.
            /// </summary>
            public Settlement[] Stops;

            public double Setting(string name, double otherwise) => Settings.TryGetValue(name, out double v) ? v : otherwise;
        }

        /// <summary>The order a party holds now, or null (the hourly copy, 0.16).</summary>
        internal static HandOrder HeldBy(MobileParty p)
        {
            for (int i = 0; i < Active.Count; i++) if (Active[i].Party == p) return Active[i];
            return null;
        }

        /// <summary>
        /// The next orders of the order a party holds are cut off for good but for the first so many (Dec 30: a front's card has changed, FrontTalk.UnderWay). When it is over its lord goes on guard, as if none
        /// had been named. The same order given once more, with its next ones, is another one then.
        /// </summary>
        internal static void CutNext(MobileParty p, int keep)
        {
            HandOrder o = HeldBy(p);
            if (o == null) return;
            o.Signature = null;
            if (keep <= 0)
            {
                o.HasNext = false;
                if (o.ToolText != null && new[] { ", then ", "; then " }.Select(x => o.ToolText.IndexOf(x, StringComparison.Ordinal)).Where(i => i > 0).DefaultIfEmpty(-1).Min() is int at && at > 0) o.ToolText = o.ToolText.Substring(0, at);
            }
            int run = o.ToolId;
            if (run > 0) Background.PostFirst("next orders cut off", () => Runner.CutNext(run, keep));
            Changed();
        }

        /// <summary>The order that comes as the step-th after the one a party holds goes by these numbers when its hour comes (Dec 30: the stricter limit of a front's changed card, FrontTalk.Tighter).</summary>
        internal static void NextNumbers(MobileParty p, int step, Dictionary<string, double> numbers)
        {
            HandOrder o = HeldBy(p);
            if (o == null || o.ToolId <= 0) return;
            int run = o.ToolId;
            o.Signature = null;   // given once more with the old ones it is another order
            Background.PostFirst("a next order's numbers", () => Runner.NextNumbers(run, step, numbers));
        }

        /// <summary>Whom the order to join an army takes him to; null when he holds none.</summary>
        internal static MobileParty Joins(MobileParty p) => HeldBy(p) is HandOrder o && (o.Tool == "join" || o.Verb == "join") ? o.Target : null;

        /// <summary>The lords with an order to join one of these parties.</summary>
        internal static List<string> Joining(ICollection<MobileParty> to) => Active.Where(o => Joins(o.Party) is MobileParty t && to.Contains(t) && o.Lord != null).Select(o => o.Lord.StringId).ToList();

        /// <summary>A tool order's at and places as the game's holdings, for the volunteers' count (0.16); spots and unknown ids left out.</summary>
        private static Settlement[] StopsOf(string at, IEnumerable<string> places)
        {
            var list = new List<Settlement>();
            foreach (string id in new[] { at }.Concat(places ?? Enumerable.Empty<string>()))
            {
                if (string.IsNullOrEmpty(id) || Spots.Is(id)) continue;
                Settlement s = Settlement.Find(id);
                if (s != null && !list.Contains(s)) list.Add(s);
            }
            return list.Count > 0 ? list.ToArray() : null;
        }

        private sealed class Released
        {
            public MobileParty Party;
            public Hero Lord;
            public double At;
            public int Checks;
        }

        /// <summary>The one-step verbs of vassal orders (agents.vassal).</summary>
        public static readonly string[] Verbs = { "goto", "garrison", "patrol", "defend", "engage", "besiege", "raid", "recruit", "hold" };

        /// <summary>Order words that are not tools: they act at once.</summary>
        private static readonly string[] Plain = { "free", "release", "adjust", "add", "disband", "boost", "wages" };

        public const string Usage =
            "Usage: agents.order <lord> <order> <place or lord> [setting=value ...] [lords=name,name]\n" +
            "  moves: goto, patrol, engage, follow, leave, recruit, hold, free\n" +
            "  tools: defend, garrison, besiege, raid, hunt, screen, rest, sell; armies: gather, relieve, add, release, disband, boost [cohesion=N]; adjust\n" +
            "  money: wages cap=<a day> | wages none | wages game\n" +
            "  examples: agents.order Throkmaw defend Caradhras radius=25\n" +
            "            agents.order Krumbash gather Methedras lords=Naglur,Vughza\n" +
            "  agents.tools lists every order with its settings. Names can be partial, accents optional, or ids.";

        private const string VassalUsage =
            "Usage: agents.vassal <your lord> <verb> <target>\n" +
            "  verbs: goto <place>, garrison <castle or town>, patrol <place>, defend <place>, engage <lord>, besiege <castle or town>,\n" +
            "         raid <village>, recruit <town, castle or village> (tours on from there), hold";

        private const double RecruitDays = 3;
        private const double StuckHours = 6;
        private static readonly List<HandOrder> Active = new List<HandOrder>();

        /// <summary>The orders held now, read only (0.16: the recruit tour passes by a stop another of the realm's lords is bound for). Game's thread.</summary>
        internal static IReadOnlyList<HandOrder> ActiveOrders => Active;
        /// <summary>The meeting place of an army being formed by an order, for the army's notice (the game fires it before the place is set).</summary>
        internal static Settlement FormingAt;
        /// <summary>Who gave that order (agent, you, hand), for a test run's record of the army (it read the leader's order, not yet in force: 0.11.4).</summary>
        internal static string FormingBy;
        private static readonly List<Released> AfterRelease = new List<Released>();
        private static readonly HashSet<MobileParty> Toggled = new HashSet<MobileParty>();
        private static readonly Dictionary<string, string> LastCulprit = new Dictionary<string, string>();
        private static readonly List<string> HandedBack = new List<string>();
        private static bool _handBackClean = true;
        private static int _nextId;

        public static int Count => Active.Count;

        public static void Reset()
        {
            Active.Clear();
            InArmies.Clear();
            WithRuler.Clear();
            KeepDue = false;
            Joined.Clear();
            LetGo.Clear();
            RetreatRest.Reset();
            _unnumbered = false;
            AfterRelease.Clear();
            Toggled.Clear();
            LastCulprit.Clear();
            HandedBack.Clear();
            RecruitTour.Reset();
            Offers.Reset();
            Tools.Threats.Reset();
            PlayerBattles.Reset();
            Supply.Reset();
            Mirror();
        }

        public static HashSet<MobileParty> HeldParties() => new HashSet<MobileParty>(Active.Where(o => o.Party != null).Select(o => o.Party));

        /// <summary>Does one of our orders hold this lord's party? (The money hooks ask on every settlement entered: no allocation.)</summary>
        public static bool Holds(MobileParty p)
        {
            for (int i = 0; i < Active.Count; i++) if (ReferenceEquals(Active[i].Party, p)) return true;
            return false;
        }

        /// <summary>Who gave the order holding this party (agent, you, hand), or null when none holds it (a test run's battles say who commanded).</summary>
        public static string SourceOf(MobileParty p)
        {
            for (int i = 0; i < Active.Count; i++) if (ReferenceEquals(Active[i].Party, p)) return Active[i].Source;
            return null;
        }

        /// <summary>For the lord watch: did we flip this party's switch since it last looked? (Consumes the mark.)</summary>
        public static bool TookSwitch(MobileParty p) => Toggled.Remove(p);

        /// <summary>The movement watcher named who changed an ordered lord's plan; kept for the next alarm about him.</summary>
        public static void Witnessed(string partyId, string who) => LastCulprit[partyId] = who;

        // ---------- the three doors ----------

        /// <summary>agents.order: the agent's orders, typed by hand for one of the watched realm's lords (always carried out).</summary>
        public static string Give(List<string> args)
        {
            if (Campaign.Current == null) return "Load a campaign first.";
            if (Bridge.Watched == null) return "No realm is under watch, so there is no one to order. Choose one with agents.watch.";
            if (args == null || args.Count < 2) return Usage;
            int vi = args.FindIndex(x => Library.Get(x) != null || Plain.Contains(x.ToLowerInvariant()));
            if (vi <= 0) return Usage;
            var a = new AgentChannel.AgentOrder { File = "console", Index = 1, Received = DateTime.Now, Lord = string.Join(" ", args.Take(vi)), Do = args[vi].ToLowerInvariant() };
            var target = new List<string>();
            foreach (string w in args.Skip(vi + 1))
            {
                int eq = w.IndexOf('=');
                if (eq > 0)
                {
                    string k = w.Substring(0, eq).Trim().ToLowerInvariant(), v = w.Substring(eq + 1).Trim();
                    if (k == "lords") a.Lords.AddRange(v.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0));
                    else if (double.TryParse(v, System.Globalization.NumberStyles.Float, Text.Inv, out double d)) a.Settings[k] = d;
                    else return "'" + w + "': a setting takes a number, for example radius=25.";
                }
                else target.Add(w);
            }
            a.Target = target.Count > 0 ? string.Join(" ", target) : null;
            // the watched realm the named lord serves (the first realm's if none of them has him: its refusal says so)
            Kingdom realm = Bridge.Seats.FirstOrDefault(k => FindLord(k, a.Lord, out _) != null) ?? Bridge.Watched;
            a.Realm = realm.StringId;
            string status = "refused";
            string reason = Issue(a, realm, "hand", true, ref status);
            if (status == "posted") return "Sent to the tool runner; the answer appears in the agent's receipts and the log.";
            return (status == "applied" ? "Order given: " : "Refused: ") + reason + (status == "applied" ? ".\nagents.orders shows how it goes; agents.release " + a.Lord + " ends it." : "");
        }

        /// <summary>agents.vassal: the player orders one of their own lords directly, with the one-step verbs.</summary>
        public static string GiveVassal(List<string> args)
        {
            if (Campaign.Current == null) return "Load a campaign first.";
            Kingdom realm = Clan.PlayerClan?.Kingdom;
            if (realm == null) return "You are not in a realm, so there are no vassals to order.";
            if (!Split(args, out string lordWords, out string verb, out string targetWords))
                return VassalUsage.Replace("agents.order", "agents.vassal");
            Hero lord = FindLord(realm, lordWords, out string error);
            if (lord == null) return Refusal("you", lordWords, verb, targetWords, error);
            if (lord == Hero.MainHero) return "That is you.";
            string pac = PacReader.OrderOf(lord);
            if (pac != null)
                return Refusal("you", lordWords, verb, targetWords, Names.Hero(lord) + " already holds an order from your dialogue (Party AI Controls: " + pac
                       + "). Release the lord there first (\"Act as you see fit\"), so the two do not fight each hour.");
            HandOrder o = Prepare(lord, verb, targetWords, realm, out error);
            if (o == null) return Refusal("you", lordWords, verb, targetWords, error);
            o.Source = "you";
            Start(o, lordWords + " " + verb + " " + targetWords);
            Recorder.OnOwnOrder(o.Lord, o.Verb, o.Place, o.Target, "You ordered " + Describe(o) + ".");
            return "Order given: " + Describe(o) + ". Recorded as your decision. Release the lord with agents.release " + FirstWord(Names.Hero(lord)) + ".";
        }

        /// <summary>
        /// One order from the agent's answer file (AgentChannel). Posts the receipt's status and reason; told (the lieutenant's, 0.10) hears them too, at once, and nextRefused each next order
        /// (then) refused in the same call, since the order before it counts as carried out all the same (Dec 25).
        /// </summary>
        public static void FromAgent(AgentChannel.AgentOrder a, Action<string, string> told = null, Action<string> nextRefused = null)
        {
            string status = "refused", reason;
            NextRefused.Clear();
            try
            {
                // an answer orders only the lords of the realm whose channel it came by
                Kingdom realm = a.Realm != null ? Bridge.SeatOf(a.Realm) : Bridge.Watched;
                // my lieutenant's alone start with my numbers where they name none (Dec 30, lieutenant.starts-whose), its next orders too, here where they come out of its answer
                // (another agent of my realm, as the one that rules it in a test run, gets none, and a next order comes in by another door)
                if (a.OfLieutenant && realm != null && Lieutenant.IsRealm(realm.StringId)) OrderStarts.Give(a);
                reason = realm == null ? (a.Realm != null ? a.Realm + " is no longer under watch" : "no realm is under watch") : Issue(a, realm, "agent", false, ref status);
                if (status == "applied" && reason != null && realm != null)
                {
                    // the game takes a move given in a battle, but the party moves only once the battle ends (0.7.4, Naglur in the storm of Hollin Gate)
                    MobileParty p = FindLord(realm, a.Lord, out _)?.PartyBelongedTo;
                    if (p != null && p.MapEvent != null) reason += " (" + Names.Party(p) + " is in a battle now: no order moves it until the battle ends)";
                }
            }
            catch (Exception e)
            {
                reason = "it could not be carried out (" + e.Message + ")";
                Diag.Error("carrying out an agent's order", e);
            }
            try
            {
                told?.Invoke(status, reason);
                if (nextRefused != null) NextRefused.ForEach(nextRefused);
            }
            catch (Exception e) { Diag.Error("telling the lieutenant what became of an order", e); }
            if (status == "posted") return;   // the tool runner writes this one's receipt
            double hours = CampaignTime.Now.ToHours;
            string s = status, r = reason;
            Background.Post("agent receipt", () => AgentChannel.Receipt(a, s, r, hours));
        }

        /// <summary>
        /// One order of the agent's (or typed by hand): checked against the game as it stands, then carried out, checked
        /// only (shadow mode), or refused. Sets status to applied, checked, refused, or posted (the runner answers).
        /// </summary>
        private static string Issue(AgentChannel.AgentOrder a, Kingdom realm, string source, bool forceLive, ref string status)
        {
            string said = IssueOne(a, realm, source, forceLive, ref status);
            string verb = (a.Do ?? "").Trim().ToLowerInvariant();
            if (a.Then == null || status != "applied" || !(DoneAtOnce.Contains(verb) || Garrisons.GarrisonOrders.IsVerb(a.Do))) return said;
            // done the moment it is given, so what comes after it comes now (Dec 25, ticket C3: until then its next order was dropped without a word)
            string next = ((string)a.Then["do"] ?? (string)a.Then["order"] ?? "").Trim();
            Hero lord = TakesNext(verb, a.Lords.Count > 0) ? FindLord(realm, a.Lord, out _) : null;
            if (lord == null)
            {
                NextRefused.Add("its next order, " + next + ", was not carried out: " + verb + " takes none");
                return said + " (its next order, " + next + ", is not carried out: " + verb + " takes none)";
            }
            string refused = null;
            int before = NextRefused.Count;
            StartNext(lord, realm, source, a.Poke, a.Then, null, why => refused = why);
            // one further down the chain, after a next one that was done at once too: its receipt is the next one's, so it is said here as well
            string further = string.Concat(NextRefused.Skip(before).Select(Further).ToList());
            if (refused != null) NextRefused.Add(ItsNext(next, refused));
            return said + (refused != null ? ". His next order, " + next + ", was refused: " + refused : ". His next order, " + next + ", starts now" + further);
        }

        /// <summary>How a next order refused at once is told, and how the receipt of an order further up the chain says it. The war room reads these words (LieutenantRoom.LastAnswer).</summary>
        internal static string ItsNext(string next, string why) => "its next order, " + next + ", was refused: " + why;
        internal static string Further(string itsNext) => ". Further on, his" + itsNext.Substring("its".Length);

        /// <summary>The orders that are done the moment they are given and hold nobody.</summary>
        internal static readonly HashSet<string> DoneAtOnce = new HashSet<string>(StringComparer.Ordinal) { "disband", "boost", "add", "release", "free", "wages", "my_army", "party_ai" };   // a gift, of gold or of grain, starts its next order itself

        /// <summary>Does such an order take a next one (then)? Any that holds its lord, a gift, and those about the army he leads (release: with lords named).</summary>
        internal static bool TakesNext(string verb, bool lords)
        {
            string v = (verb ?? "").Trim().ToLowerInvariant();
            return v == "disband" || v == "boost" || v == "add" || (v == "release" && lords) || !(v == "adjust" || DoneAtOnce.Contains(v) || Garrisons.GarrisonOrders.IsVerb(v));
        }

        /// <summary>The next orders refused in the same call as the order before them, for FromAgent's caller. Game's thread.</summary>
        private static readonly List<string> NextRefused = new List<string>();

        private static string IssueOne(AgentChannel.AgentOrder a, Kingdom realm, string source, bool forceLive, ref string status)
        {
            // the ruler's own army, formed or added to by the lieutenant (0.13.9): the order needs no lord of its own
            if (string.Equals((a.Do ?? "").Trim(), "my_army", StringComparison.OrdinalIgnoreCase)) return RulersArmy(a, realm, source, forceLive, ref status);
            // the realm's garrisons and the ruler's clan's buildings (0.32.0, Garrisons): orders that name a holding, only out of the ruler's lieutenant's own answer, never a next order (Dec 25)
            if (Garrisons.GarrisonOrders.IsVerb(a.Do)) return Garrisons.GarrisonOrders.NotGiven(a, realm) ?? Garrisons.GarrisonOrders.Issue(a, realm, ModeOf(realm) == "shadow", ModeOf(realm) == "live", ref status);
            if (string.IsNullOrWhiteSpace(a.Lord)) return "the order names no lord";
            // gold from one lord's purse to another's (0.18.3): the giver need not lead a party (a clan's leader in a holding still has his purse)
            // the human player's own gold only for an order his lieutenant's answer to his words handed in (Dec 24, LieutenantGold); the gift order itself takes none of it for anybody
            if (string.Equals((a.Do ?? "").Trim(), "gift", StringComparison.OrdinalIgnoreCase)) return LieutenantGold.Holds(a) ? LieutenantGold.Give(a, realm, ref status) : GiftOrder(a, realm, source, forceLive, ref status);
            // grain from one lord's inventory to another's (Dec 30): no order for the giver either, whatever he is doing
            if (GrainOrder.Is(a.Do)) return GrainOrder.Issue(a, realm, source, forceLive, ref status);
            Hero lord = FindLord(realm, a.Lord, out string error);
            if (lord == null) return error;
            // the two guards the vassal door always had (Oct 22): never the player, never a lord on a Party AI Controls order; the
            // ruler's lieutenant's orders replace a Party AI Controls order instead, and show there (0.11.1, PacLink)
            if (lord == Hero.MainHero) return Names.Hero(lord) + " takes no orders from an agent";
            bool lieutenant = source == "agent" && Lieutenant.IsRealm(realm.StringId);
            string pacOrder = lieutenant ? null : PacReader.OrderOf(lord);
            if (pacOrder != null)
                return Names.Hero(lord) + " already follows an order from his ruler's own dialogue (" + pacOrder + "); the two would fight each hour, so it stands until the ruler releases him there";
            string verb = (a.Do ?? "").Trim().ToLowerInvariant();
            if (verb == "party_ai")
            {
                if (!lieutenant) return "party_ai is only for the ruler's lieutenant";
                MobileParty lp = lord.PartyBelongedTo;
                if (lp == null || lp.LeaderHero != lord || !lp.IsActive) return Names.Hero(lord) + " is not leading a party right now.";
                bool sh = !forceLive && ModeOf(realm) == "shadow";
                if (!forceLive && !sh && !(ModeOf(realm) == "live" && ObeysAgent(lord))) return NotYours(lord);
                return PacLink.Apply(lord, lp, a.Raw, realm, sh, ref status);
            }
            // the agent of the realm decides (its agent.txt, since 0.9): its mode, and who obeys it
            string mode = ModeOf(realm);
            bool live = forceLive || (mode == "live" && ObeysAgent(lord));
            bool shadow = !forceLive && mode == "shadow";
            MobileParty party = lord.PartyBelongedTo;
            string name = Names.Hero(lord);

            if (verb == "free" || (verb == "release" && a.Lords.Count == 0))
            {
                HandOrder held = Active.FirstOrDefault(x => x.Lord == lord);
                if (shadow) { status = "checked"; return "valid: " + name + " would be left to the game's own AI (shadow mode: not carried out)"; }
                if (!live) return NotYours(lord);
                if (party != null)
                {
                    // let go by the agent itself, so not sent on guard when he is out of his army, or when his ruler's own order to him is over
                    InArmies.Remove(party);
                    WithRuler.Remove(party);
                    if (party.Army != null) LetGo[party] = party.Army;
                }
                if (held != null)
                {
                    End(held, "released by the " + (source == "hand" ? "console" : "agent"), "released");
                    Active.Remove(held);
                    Changed();
                }
                status = "applied";
                return name + " is led by the game's own AI again";
            }
            if (party == null || party.LeaderHero != lord || !party.IsActive) return name + " is not leading a party right now.";
            if (verb == "wages") return WagesOrder(lord, party, a, realm, shadow, live, ref status);
            bool armyVerb = verb == "adjust" || verb == "add" || verb == "release" || verb == "disband" || verb == "boost";
            // the ruler's lieutenant may order a lord marching in an army: he is taken out of it first, once his order has passed its
            // checks (0.13.8, Oct 29: lords that should be controlled by my lieutenant kept escaping to the game's AI); an agent
            // still orders the army's leader (release, disband)
            bool takeOut = lieutenant && !armyVerb && party.Army != null && party.Army.LeaderParty != party;
            if (takeOut && CalledSince(party, a) is string later) return name + later;
            if (!takeOut && party.AttachedTo != null && party.Army?.LeaderParty != party)
                return name + " marches in " + Names.Party(party.Army?.LeaderParty) + "'s army. Order the army's leader instead.";
            // 0.25.0 (item 16, run 20261125-2341-C2: Lashonek, Lek, Alvar and Svana took orders while marching to Gárjan's army, then joined it and drew 9 refusals):
            // a lord called to an army and still on his way to it is refused at once, with the reason; only the lieutenant takes him out of it first
            if (!takeOut && !armyVerb && party.Army != null && party.Army.LeaderParty != null && party.Army.LeaderParty != party)
                return CalledToArmy(name, party);

            if (verb == "adjust")
            {
                HandOrder held = Active.FirstOrDefault(x => x.Lord == lord && x.ToolId > 0);
                if (held == null) return name + " holds no tool to adjust; give an order instead";
                if (shadow) { status = "checked"; return "valid: " + name + "'s " + held.Tool + " would get new settings (shadow mode: not carried out)"; }
                if (!live) return NotYours(lord);
                int id = held.ToolId;
                var settings = new Dictionary<string, double>(a.Settings, StringComparer.OrdinalIgnoreCase);
                Background.PostFirst("tool adjust", () => Runner.Adjust(id, settings, a));
                status = "posted";
                return null;
            }
            if (verb == "add" || verb == "release" || verb == "disband") return ArmyChange(verb, lord, party, a, realm, source, shadow, live, ref status);
            if (verb == "boost") return BoostOrder(lord, party, a, shadow, live, ref status);

            // the tool its answer wrote, else ours, else one the realm's agent kept (0.13: a next order or the console names it)
            ToolDef def = a.Tool ?? Library.Get(verb) ?? OwnLibrary.Find(realm.StringId, verb);
            if (def == null)
            {
                List<string> own = OwnLibrary.Names(realm.StringId);
                return "'" + verb + "' is not an order. Orders: " + string.Join(", ", Library.All.Keys.OrderBy(k => k)) + ", " + string.Join(", ", Plain)
                       + (own.Count > 0 ? "; and your own: " + string.Join(", ", own) : "") + ".";
            }
            ToolOrder o = PrepareTool(lord, party, def, a, realm, out error, out List<string> notes);
            if (o == null) return error;
            // Dec 7 (KNOWN-FAULTS 36, 43): a join the game would turn down in its first hours is refused when given, with why
            if (def.Name == "join" && Library.Get("join") == def)
            {
                string noJoin = JoinRefusal(lord, party, o, a, realm);
                if (noJoin != null)
                {
                    Diag.Count("order:join refused up front");
                    return noJoin;
                }
            }
            // a recruiting order he cannot pay for is refused up front, with why (0.16; test A1: 47 of Dol Guldur's 64 recruit orders ended at the wage cap or the
            // gold floor, 29 lords again and again)
            string unpaid = RecruitRefusal(def, party);
            if (unpaid != null)
            {
                Diag.Count("order:recruiting refused up front");
                Diag.Event("order", "recruiting refused", new { source, poke = a.Poke, lord = lord.StringId, tool = def.Name, bar = Offers.Bar(party), wages = party.TotalWage, cap = party.HasLimitedWage() ? party.PaymentLimit : -1, gold = lord.Gold });
                return name + "'s " + def.Name + " order was not given: " + unpaid;
            }
            o.Source = source;
            string words = ((a.Lord ?? "") + " " + verb + " " + (a.At ?? a.Target ?? "")).Trim();
            o.Words = words;
            if (takeOut && live && !shadow) notes.Add(LeaveArmy(party));
            if (def.Name == "gather") return Gather(lord, party, def, o, a, realm, shadow, live, notes, ref status);
            string text = DescribeTool(def, o);
            if (shadow)
            {
                status = "checked";
                Diag.Event("order", "checked", new { source, poke = a.Poke, lord = lord.StringId, tool = def.Name, at = o.At, target = o.Target, lords = o.Lords, settings = o.Settings });
                return "valid: " + text + Notes(notes) + " (shadow mode: not carried out)";
            }
            if (!live) return NotYours(lord);
            return GiveTool(lord, party, def, o, a, realm, source, words, text, notes, ref status);
        }

        /// <summary>
        /// The order door's last step, every check passed: the order the lord already holds goes on, or a new run starts. Apart from Issue so that the smoke test can take it
        /// with the game's own types (SiegeDoor.cs).
        /// </summary>
        internal static string GiveTool(Hero lord, MobileParty party, ToolDef def, ToolOrder o, AgentChannel.AgentOrder a, Kingdom realm, string source, string words, string text, List<string> notes, ref string status)
        {
            string name = Names.Hero(lord);
            // the very same order again keeps the one already running (0.12.0, run 20261025-1417-C2: Beleg's attack was given four
            // times while the first waited to start, and each new copy started the wait over)
            string sig = o.Signature();
            // our siege order goes its own way below, the very same one too (Dec 23): one whose bar had lifted the siege "went on as it was", which was to stand in its refuge
            bool siege = def.Name == "besiege" && Library.Get(def.Name) == def;
            if (siege)
            {
                o.InCamp = OrderRules.StaysInCamp(siege, o.At, party.BesiegedSettlement?.StringId);
                o.CampAsOf = CampaignTime.Now.ToHours;
            }
            // an order that follows one that is over always starts, the very same one too
            HandOrder same = siege || a.Follows ? null : Active.FirstOrDefault(x => x.Party == party && x.ToolId > 0 && x.Signature == sig);
            // Dec 24: a run carried on from a save keeps the definition it was given with; given again once ours has changed, the order starts anew by the present one
            if (same != null && same.Definition != OrderRules.DefinitionOf(def))
            {
                Diag.Count("order:started anew by its newer definition");
                Diag.Event("order", "older definition", new { id = same.Id, source, poke = a.Poke, lord = lord.StringId, tool = def.Name });
                notes.Add("he held this very order by an older version of it, so it starts anew by the present one");
                same = null;
            }
            if (same != null)
            {
                int run = same.ToolId;
                // it is the answer to a later message now (Dec 30, battle-retreat.rest-new-order: by that an attack on me goes on after a retreat); a late answer's older number changes nothing
                int poke = same.Poke = Math.Max(same.Poke, o.Poke);
                Background.PostFirst("same order given again", () => Runner.SameAgain(run, poke));   // sends him back to the place he stood at, if he isn't there; the receipt says so
                status = "applied";
                a.ToolRun = same.ToolId;
                Diag.Count("order:kept as it was");
                Diag.Event("order", "kept", new { id = same.Id, source, poke = a.Poke, lord = lord.StringId, tool = def.Name });
                return name + " already holds this very order (" + same.ToolText + "): it goes on as it was, not started again, unless it was over";
            }
            // our siege order again for the place he already besieges or marches on, with new numbers, partners or next order (0.17.5, Nov 8, test A1:
            // Dol Guldur gave its siege orders again three times in forty minutes to change them, and each new order took the lords out of the camp,
            // ending a siege just begun): the siege goes on where it stands and takes the new order's numbers, partners and next order. Dec 23: one its withdraw bar had
            // lifted starts again (Runner.GivenAgain, which alone knows the run's step, and says in the receipt which of the two it was)
            if (siege)
            {
                HandOrder running = Active.FirstOrDefault(x => x.Party == party && x.ToolId > 0 && x.Tool == "besiege" && x.Stops != null && x.Stops.Length > 0 && x.Stops[0]?.StringId == o.At);
                if (running != null)
                {
                    bool verySame = running.Signature == sig;
                    foreach (SettingDef sd in def.Settings.Values)
                        running.Settings[sd.Name] = o.Settings.TryGetValue(sd.Name, out double sv) ? Math.Max(sd.Min, Math.Min(sd.Max, sv)) : sd.Default;
                    running.Signature = sig;
                    running.HasNext = o.Then != null;
                    running.ToolText = text;
                    running.Poke = verySame ? Math.Max(running.Poke, o.Poke) : o.Poke;   // the very same one, late, takes no older number
                    int tid = running.ToolId;
                    o.Id = tid;
                    a.ToolRun = tid;
                    Background.PostFirst("siege order given again", () => Runner.GivenAgain(tid, o));
                    Diag.Count("order:siege kept with the new order's numbers");
                    Note(running, "given again", text, new { words, lords = o.Lords, settings = o.Settings, then = o.Then?.ToString(Newtonsoft.Json.Formatting.None) }, quiet: true);
                    status = "applied";
                    return text + Notes(notes) + (verySame ? ". He already holds this very siege order: it goes on with its numbers as they stand, adjusted ones too, or starts again with this order's if its bar had lifted that siege"
                                                             : ". He already holds a siege order for this place: it takes these numbers, partners and next order, and starts again if its bar had lifted that siege");
                }
            }
            string shown = StartTool(lord, party, def, o, realm, words);
            a.ToolRun = o.Id;
            status = "applied";
            return text + Notes(notes) + shown;
        }

        private static string Notes(List<string> notes) => notes.Count > 0 ? " (" + string.Join("; ", notes) + ")" : "";

        /// <summary>The refusal for a lord called to another's army who has not joined it yet (0.25.0, item 16): who calls him, and the two ways out.</summary>
        internal static string CalledToArmy(string name, MobileParty party)
        {
            string leader = Names.Party(party.Army?.LeaderParty);
            return name + " is called to " + leader + "'s army and will join it: release him from it (release, with the army's leader) or order " + leader;
        }

        /// <summary>
        /// Why a join order is refused when given (Dec 7, KNOWN-FAULTS 36, 43; OrderRules.JoinRefusal), or null: the lord rules the realm or leads an army of his own, or
        /// the lord to join leads no army and no gather of the same answer forms one under him.
        /// </summary>
        private static string JoinRefusal(Hero lord, MobileParty party, ToolOrder o, AgentChannel.AgentOrder a, Kingdom realm)
        {
            MobileParty t = o.Target != null ? FindPartyById(o.Target) : null;
            if (t == null) return null;
            bool leads = t.Army != null && t.Army.LeaderParty == t;
            bool gather = false;
            if (!leads && t.LeaderHero != null && a.Siblings != null)
                foreach (AgentChannel.AgentOrder x in a.Siblings)
                    if (x != a && string.Equals((x.Do ?? "").Trim(), "gather", StringComparison.OrdinalIgnoreCase) && FindLord(realm, x.Lord, out _) == t.LeaderHero) { gather = true; break; }
            return OrderRules.JoinRefusal(Names.Hero(lord), lord == realm.Leader, party.Army != null && party.Army.LeaderParty == party, Names.Party(t), leads, gather);
        }

        /// <summary>Why a recruiting order (ToolDef.IsRecruiting) is refused up front: his wage cap, his gold or his clan's purse leaves him unable to pay for any recruit; null otherwise.</summary>
        private static string RecruitRefusal(ToolDef def, MobileParty party)
        {
            if (def == null || !def.IsRecruiting) return null;
            string bar = Offers.Bar(party);
            return bar == null ? null : Offers.BarWords(party, bar) + ".";
        }

        /// <summary>The mode of the agent playing that realm (off, shadow or live).</summary>
        internal static string ModeOf(IFaction realm) => Agents.Of(realm?.StringId)?.Config.Mode ?? Settings.Agent;
        /// <summary>Who obeys the agent playing that realm (all, or ids and names).</summary>
        private static string LordsOf(IFaction realm) => Agents.Of(realm?.StringId)?.Config.Lords ?? Settings.AgentLords;

        internal static bool ObeysAgent(Hero lord) => Obeys(LordsOf(lord.MapFaction), lord);

        /// <summary>Does this lord obey an agent whose agent.txt names these lords (all, or ids and names)?</summary>
        internal static bool Obeys(string lords, Hero lord)
        {
            string list = (lords ?? "all").Trim();
            if (list.Length == 0 || Text.Plain(list) == "all") return true;
            string name = Text.Plain(Names.Hero(lord));
            char[] separators = list.Contains(",") ? new[] { ',' } : new[] { ' ' };
            return list.Split(separators).Select(x => x.Trim()).Where(x => x.Length > 0)
                       .Any(x => string.Equals(x, lord.StringId, StringComparison.OrdinalIgnoreCase) || Text.Plain(x) == name);
        }

        internal static string NotYours(Hero lord)
            => Names.Hero(lord) + " does not take your orders in this test; only " + LordsOf(lord.MapFaction) + " do"
               + (ModeOf(lord.MapFaction) == "off" ? " (the agent channel is off)" : "");

        public static string Release(List<string> args)
        {
            if (Text.Plain(string.Join(" ", args ?? new List<string>()).Trim()) is string all && (all.Length == 0 || all == "all")) { InArmies.Clear(); WithRuler.Clear(); }
            if (Active.Count == 0) return "No lord holds an order from us.";
            string words = string.Join(" ", args ?? new List<string>()).Trim();
            List<HandOrder> chosen;
            if (words.Length == 0 || Text.Plain(words) == "all") chosen = Active.ToList();
            else
            {
                string q = Text.Plain(words);
                chosen = Active.Where(o => Text.Plain(Names.Hero(o.Lord)).Contains(q) || string.Equals(o.Lord.StringId, words, StringComparison.OrdinalIgnoreCase)).ToList();
                if (chosen.Count == 0) return "No ordered lord matches '" + words + "'. Ordered: " + string.Join(", ", Active.Select(o => Names.Hero(o.Lord))) + ".";
            }
            foreach (HandOrder o in chosen)
            {
                End(o, "released by you", "released by you");
                Active.Remove(o);
            }
            Changed();
            return "Released: " + string.Join(", ", chosen.Select(o => Names.Hero(o.Lord))) + ". The game's AI decides for them again.";
        }

        public static string List()
        {
            if (Active.Count == 0) return "No lord holds an order from us.";
            double now = CampaignTime.Now.ToHours;
            return string.Join("\n", Active.Select(o =>
                "- #" + o.Id + " [" + o.Source + "] " + (o.ToolId > 0 ? o.ToolText + "; now " : "") + Describe(o) + "; for " + Math.Round(now - o.Since, 1).ToString(Text.Inv) + " in-game hours"
                + (o.Arrived ? ", arrived" : DistanceText(o)) + "; turned back to the order " + o.Reissued + " times; now: " + Doing(o.Party)));
        }

        // ---------- tools: checked here, run by the worker, moved here ----------

        /// <summary>Checks a tool order's lord, places, lords and numbers against the game as it stands; ids only leave.</summary>
        private static ToolOrder PrepareTool(Hero lord, MobileParty party, ToolDef def, AgentChannel.AgentOrder a, Kingdom realm, out string error, out List<string> notes)
        {
            error = null;
            notes = new List<string>();
            // an agent's own tool goes with the order, the very version it was given with (0.13); ours is found by name
            var o = new ToolOrder { Tool = def.Name, Def = def.Own ? def : null, Lord = lord.StringId, LordName = Names.Hero(lord), Party = party.StringId, Why = a.Why, Then = a.Then, Poke = a.Poke, ByItself = a.ByItself };
            if (def.At != null)
            {
                string words = a.At ?? a.Target;
                if (string.IsNullOrWhiteSpace(words)) { error = def.Name + " needs \"at\": " + ToolDef.Plain(def.At) + "."; return null; }
                if (def.At == "spot_or_holding" && Spots.TryParse(words, out float sx, out float sy))
                {
                    // a spot: it must be ground a party can stand on (the game's own test), or next to it
                    string spot = WalkableSpot(sx, sy, out error);
                    if (spot == null) return null;
                    if (spot != Spots.Id(sx, sy)) notes.Add(Spots.Id(sx, sy) + " is not walkable ground, so the post is the nearest spot that is, " + spot);
                    o.At = spot;
                }
                else
                {
                    Settlement s = FindSettlement(words, out error);
                    if (s == null) return null;
                    error = CheckAt(def.At, s, realm);
                    if (error != null) return null;
                    o.At = s.StringId;
                }
            }
            if (def.Target != null)
            {
                string words = a.Target ?? a.At;
                if (string.IsNullOrWhiteSpace(words)) { error = def.Name + " needs \"target\": " + ToolDef.Plain(def.Target) + "."; return null; }
                MobileParty t = FindParty(words, out error);
                if (t == null) return null;
                if (def.Target == "enemy_lord" && !FactionManager.IsAtWarAgainstFaction(t.MapFaction, realm)) { error = Names.Party(t) + " is not at war with " + Names.Faction(realm) + "."; return null; }
                if (def.Target == "own_lord" && (t.MapFaction != realm || t == party)) { error = Names.Party(t) + " is not another lord of " + Names.Faction(realm) + "."; return null; }
                if (t.AttachedTo != null && t.Army?.LeaderParty != null)
                {
                    notes.Add(Names.Party(t) + " marches in " + Names.Party(t.Army.LeaderParty) + "'s army, so the order is for that army");
                    t = t.Army.LeaderParty;
                }
                o.Target = t.StringId;
            }
            if (def.Lords)
                foreach (string w in a.Lords)
                {
                    Hero h = FindLord(realm, w, out error);
                    if (h == null)
                    {
                        // 0.25.0 (item 27, run 20261125-2341-C2: Calathiel's follow-on guard order was refused because "Táli is a prisoner"): a partner who is a prisoner or leads
                        // no party is left out with a note, as gather does, and the order goes to the rest; a name that is no lord of the realm still refuses it
                        Hero gone = RealmHero(realm, w);
                        if (gone == null) return null;
                        error = null;
                        notes.Add(Names.Hero(gone) + " was left out of \"lords\": " + (gone.IsPrisoner ? "he is a prisoner" + HeldBy(gone) : "he leads no party now"));
                        continue;
                    }
                    MobileParty p = h.PartyBelongedTo;
                    if (p == null || p.LeaderHero != h) { notes.Add(Names.Hero(h) + " was left out of \"lords\": he leads no party now"); continue; }
                    // the lord himself in his own list (0.13.16): left out with a note, not the whole order refused (Nov 1: the orcs' council gave 13
                    // lords each a besiege of Sirannon naming all 13 to wait for, the lord himself among them, and all 13 were refused)
                    if (p == party) { notes.Add(Names.Hero(h) + " was left out of \"lords\": he is the lord being ordered"); continue; }
                    if (!o.Lords.Contains(p.StringId)) o.Lords.Add(p.StringId);
                }
            else if (a.Lords.Count > 0) notes.Add(def.Name + " takes no lords, so they were left out");
            // a tool's list of holdings (0.13), each of the kind it takes, in the order given
            if (def.Places != null && a.Places.Count == 0 && def.PlacesDefault == "at_and_villages" && o.At != null && Settlement.Find(o.At) is Settlement home)
            {
                // no places given (0.16, the standard defend): the holding itself, then its villages, each next the nearest from the last
                o.Places.Add(home.StringId);
                var left = home.IsFortification && home.BoundVillages != null
                    ? home.BoundVillages.Select(v => v?.Settlement).Where(v => v != null && CheckAt(def.Places, v, realm) == null).ToList()
                    : new List<Settlement>();
                Vec2 from = home.GatePosition.ToVec2();
                while (left.Count > 0)
                {
                    Settlement next = left.OrderBy(v => v.GatePosition.ToVec2().DistanceSquared(from)).First();
                    o.Places.Add(next.StringId);
                    left.Remove(next);
                    from = next.GatePosition.ToVec2();
                }
                notes.Add("no places were given, so the loop is " + string.Join(", ", o.Places.Select(id => Names.Settlement(Settlement.Find(id)))));
            }
            else if (def.Places != null && !(a.Places.Count == 0 && def.PlacesDefault == "none"))
            {
                if (a.Places.Count == 0) { error = def.Name + " needs \"places\": a list, each " + ToolDef.Plain(def.Places) + "."; return null; }
                foreach (string w in a.Places)
                {
                    Settlement s = FindSettlement(w, out error);
                    if (s == null) { error = "places: " + error; return null; }
                    error = CheckAt(def.Places, s, realm);
                    if (error != null) { error = "places: " + error; return null; }
                    if (!o.Places.Contains(s.StringId)) o.Places.Add(s.StringId);
                }
            }
            else if (def.Places == null && a.Places.Count > 0) notes.Add(def.Name + " takes no places, so they were left out");
            foreach (KeyValuePair<string, double> kv in a.Settings)
            {
                if (!def.Settings.TryGetValue(kv.Key, out SettingDef sd))
                {
                    error = def.Name + " has no setting '" + kv.Key + "'" + (def.Settings.Count > 0 ? "; it has " + string.Join(", ", def.Settings.Keys) : "") + ".";
                    return null;
                }
                double v = Math.Max(sd.Min, Math.Min(sd.Max, kv.Value));
                if (Math.Abs(v - kv.Value) > 1e-9) notes.Add(kv.Key + " kept to " + ToolDef.Num(v) + ", its range is " + ToolDef.Num(sd.Min) + " to " + ToolDef.Num(sd.Max));
                o.Settings[sd.Name] = v;
            }
            o.Starts.AddRange(a.Starts);
            if (a.Then != null)
            {
                string next = ((string)a.Then["do"] ?? "").Trim().ToLowerInvariant();
                bool own = OwnLibrary.ByHash((string)a.Then["tool_hash"]) != null || OwnLibrary.Find(realm.StringId, next) != null;
                if (Library.Get(next) == null && !own && next != "free" && next != "disband") { error = "the next order (then) is not an order: '" + next + "'."; return null; }
            }
            return o;
        }

        /// <summary>A spot's id when a party can stand there, else the nearest walkable spot within 4 units; null (and why) when there is none.</summary>
        private static string WalkableSpot(float x, float y, out string error)
        {
            error = null;
            var nav = MobileParty.NavigationType.Default;
            var at = new CampaignVec2(new Vec2(x, y), true);
            if (NavigationHelper.IsPositionValidForNavigationType(at, nav)) return Spots.Id(x, y);
            CampaignVec2 near = Campaign.Current.MapSceneWrapper.GetAccessiblePointNearPosition(in at, 4f);
            if (near.IsValid() && NavigationHelper.IsPositionValidForNavigationType(near, nav) && near.ToVec2().Distance(at.ToVec2()) <= 4.5f) return Spots.Id(near.X, near.Y);
            error = Spots.Id(x, y) + " is not ground a party can stand on (mountain, water or off the map), and nothing walkable is within 4 of it.";
            return null;
        }

        /// <summary>"4 west of Western Moria": a point on the map by its nearest holding (game's thread).</summary>
        private static string SpotText(float x, float y)
        {
            Settlement best = null;
            float bd = float.MaxValue;
            foreach (Settlement s in Settlement.All)
            {
                if (s == null || s.IsHideout) continue;
                float d = s.Position.ToVec2().Distance(new Vec2(x, y));
                if (d < bd) { bd = d; best = s; }
            }
            if (best == null) return Spots.Id(x, y);
            return bd < 1.5f ? "at " + Names.Settlement(best) : Math.Round(bd).ToString("0", Text.Inv) + " " + Spots.Compass(best.Position.X, best.Position.Y, x, y) + " of " + Names.Settlement(best);
        }

        /// <summary>Is this holding the kind the tool asks for, for this realm? Null when it is; else why not.</summary>
        private static string CheckAt(string kind, Settlement s, Kingdom realm)
        {
            bool own = s.MapFaction == realm;
            bool allied = !own && s.MapFaction is Kingdom k && realm.AlliedKingdoms.Contains(k);
            bool hostile = s.MapFaction != null && FactionManager.IsAtWarAgainstFaction(s.MapFaction, realm);
            string n = Names.Settlement(s);
            switch (kind)
            {
                case "own_fort": return own && s.IsFortification ? null : n + " is not one of " + Names.Faction(realm) + "'s castles or towns.";
                case "own_holding": return own ? null : n + " is not " + Names.Faction(realm) + "'s.";
                case "own_town_or_village": return own && (s.IsTown || s.IsVillage) ? null : n + " is not one of " + Names.Faction(realm) + "'s towns or villages.";
                case "friendly_town_or_village": return (own || allied) && (s.IsTown || s.IsVillage) ? null : n + " is not a town or village of " + Names.Faction(realm) + " or an ally.";
                case "friendly_fort": return (own || allied) && s.IsFortification ? null : n + " is not a castle or town of " + Names.Faction(realm) + " or an ally.";
                case "friendly_holding": return own || allied ? null : n + " is not " + Names.Faction(realm) + "'s or an ally's.";
                case "enemy_fort": return hostile && s.IsFortification ? null : n + " is not an enemy castle or town.";
                case "enemy_village": return hostile && s.IsVillage ? null : n + " is not an enemy village.";
                case "enemy_holding": return hostile ? null : n + " is not an enemy holding.";
                default: return null;
            }
        }

        /// <summary>Holds the lord for a tool and hands the tool to the runner, which makes the first move.</summary>
        /// <summary>Starts a tool order; returns what Party AI Controls now shows for it, for the receipt (PacLink; "" for none).</summary>
        private static string StartTool(Hero lord, MobileParty party, ToolDef def, ToolOrder o, Kingdom realm, string words)
        {
            if (realm != null) o.Realm = realm.StringId;
            int id = Runner.NewId();
            o.Id = id;
            var h = new HandOrder
            {
                Id = ++_nextId, Party = party, Lord = lord, Realm = realm, Source = o.Source, Poke = o.Poke,
                // held until the run gives its first move, a moment later; a lord camped at the place our siege order names goes on besieging it, or the game takes him
                // out of his camp in between (OrderRules.StaysInCamp)
                Verb = o.InCamp ? "besiege" : "hold", Place = o.InCamp ? party.BesiegedSettlement : null,
                ToolId = id, Tool = def.Name, ToolText = DescribeTool(def, o), Since = CampaignTime.Now.ToHours, Signature = o.Signature(), HasNext = o.Then != null,
                Definition = OrderRules.DefinitionOf(def),
                Stops = StopsOf(o.At, o.Places), Grouped = def.Name == "defend" && o.Lords.Count > 0
            };
            // its settings as the runner keeps them (0.13.19): each given one within its range, the tool's default for the rest
            foreach (SettingDef sd in def.Settings.Values)
                h.Settings[sd.Name] = o.Settings.TryGetValue(sd.Name, out double sv) ? Math.Max(sd.Min, Math.Min(sd.Max, sv)) : sd.Default;
            object before = State(party, null);
            ReplaceHeld(party, h.Id);
            LordTours.Drop(party);   // off TFAOMFixes' recruiting trip: ours alone steers him now (0.11.3)
            Apply(h);
            Active.Add(h);
            AfterRelease.RemoveAll(r => r.Party == party);
            Changed();
            h.LastProgressAt = CampaignTime.Now.ToHours;
            Diag.Count("order:issued");
            Diag.Count("order source:" + h.Source);
            Note(h, "issued", h.ToolText, new { words, before, tool = def.Name, at = o.At, target = o.Target, lords = o.Lords, settings = o.Settings, then = o.Then?.ToString(Newtonsoft.Json.Formatting.None) });
            if (OnScreen(h)) Say("Order: " + h.ToolText + ".", Colors.Cyan);
            Background.PostFirst("tool start", () => Runner.Start(id, o));
            string shown = null;
            try { shown = PacLink.OnOrderStarted(h.Id, lord, party, h.Source, realm, def.Name, o.At, o.Target); }
            catch (Exception e) { Diag.Error("showing an order in Party AI Controls", e); }
            return shown ?? "";
        }

        // ---------- carried across a reload of the same save (0.13.5, CarryOn) ----------

        /// <summary>The tool orders held now, as plain rows for the save's carry-on file (CarryOn; game's thread).</summary>
        public static List<JObject> KeepForSave()
        {
            var list = new List<JObject>();
            foreach (HandOrder o in Active)
            {
                if (o.ToolId <= 0 || o.Party == null || o.Lord == null) continue;
                list.Add(new JObject
                {
                    ["tool_id"] = o.ToolId, ["party"] = o.Party.StringId, ["lord"] = o.Lord.StringId, ["realm"] = o.Realm?.StringId, ["source"] = o.Source, ["poke"] = o.Poke,
                    ["tool"] = o.Tool, ["text"] = o.ToolText, ["signature"] = o.Signature, ["since"] = o.Since, ["arrived"] = o.Arrived, ["arrived_at"] = o.ArrivedAt,
                    ["settings"] = JObject.FromObject(o.Settings), ["has_next"] = o.HasNext, ["tour"] = RecruitTour.Keep(o.Id), ["grouped"] = o.Grouped
                });
            }
            // and the lords in an army an order brought them into, who go on guard when it breaks up (OutOfArmies)
            foreach (KeyValuePair<MobileParty, Marching> kv in InArmies)
                if (kv.Key.Army != null)
                    list.Add(new JObject
                    {
                        ["marching"] = true, ["party"] = kv.Key.StringId, ["lord"] = kv.Value.Lord.StringId, ["leader"] = kv.Value.Leader.StringId, ["realm"] = kv.Value.Realm.StringId,
                        ["source"] = kv.Value.Source, ["poke"] = kv.Value.Poke, ["brought"] = kv.Value.Brought
                    });
            // and those who gave way to an order their ruler gave by hand, who go on guard once it is over
            foreach (KeyValuePair<MobileParty, Marching> kv in WithRuler)
                list.Add(new JObject { ["marching"] = true, ["to_ruler"] = true, ["party"] = kv.Key.StringId, ["lord"] = kv.Value.Lord.StringId, ["realm"] = kv.Value.Realm.StringId, ["source"] = kv.Value.Source, ["poke"] = kv.Value.Poke, ["raided"] = kv.Value.Raided, ["waits"] = kv.Value.Waits });
            return list;
        }

        /// <summary>
        /// A tool order carried on from the save just loaded (CarryOn, 0.13.5): checked as at its start (the lord alive, free, leading his
        /// party in the realm, obeying its agent, on no Party AI Controls order unless the lieutenant's, holding no other order), then
        /// held again under its old tool run's id; the runner takes the tool up where it was. Null when carried on, else why not, in
        /// the agent's words. at and target: the order's, for Party AI Controls' panel. definition: the fingerprint of the definition its run was given with, for ours.
        /// </summary>
        public static string Resume(JObject row, string lords, string at, string target, IEnumerable<string> places = null, string definition = null)
        {
            string id = (string)row["lord"];
            Hero lord = string.IsNullOrEmpty(id) ? null : Hero.Find(id);
            string who = lord != null ? Names.Hero(lord) : id ?? "a lord";
            if (lord == null || !lord.IsAlive) return who + " is no longer alive";
            if (lord.IsPrisoner) return who + " is a prisoner";
            Kingdom realm = Bridge.SeatOf((string)row["realm"]);
            if (realm == null || lord.MapFaction != realm) return who + " no longer serves the realm";
            if (lord == Hero.MainHero) return who + " takes no orders from an agent";
            MobileParty party = lord.PartyBelongedTo;
            if (party == null || party.LeaderHero != lord || !party.IsActive) return who + " is not leading a party";
            string source = (string)row["source"] ?? "agent";
            if (!(source == "agent" && Lieutenant.IsRealm(realm.StringId)))
            {
                string pac = PacReader.OrderOf(lord);
                if (pac != null) return who + " follows an order from his ruler's own dialogue (" + pac + ")";
            }
            if (!Obeys(lords, lord)) return who + " is not among the lords who obey you";
            if (Active.Any(x => x.Party == party)) return who + " holds another order already";
            int toolId = (int?)row["tool_id"] ?? 0;
            if (toolId <= 0) return who + "'s order has no tool run";
            double now = CampaignTime.Now.ToHours;
            Runner.NoteUsedId(toolId);
            var h = new HandOrder
            {
                Id = ++_nextId, Party = party, Lord = lord, Realm = realm, Source = source, Poke = (int?)row["poke"] ?? -1, Verb = "hold", ToolId = toolId,
                Tool = (string)row["tool"], ToolText = (string)row["text"], Signature = (string)row["signature"], Since = (double?)row["since"] ?? now,
                Arrived = (bool?)row["arrived"] ?? false, ArrivedAt = (double?)row["arrived_at"] ?? -1, HasNext = (bool?)row["has_next"] ?? false,
                Stops = StopsOf(at, places), Definition = definition, Grouped = (bool?)row["grouped"] ?? false
            };
            // its settings (0.13.19; a save of 0.13.18 or before has none: garrison_floor 0, the supply order's defaults)
            if (row["settings"] is JObject set)
                foreach (JProperty sp in set.Properties())
                    if (sp.Value.Type == JTokenType.Integer || sp.Value.Type == JTokenType.Float) h.Settings[sp.Name] = (double)sp.Value;
            RecruitTour.TakeUp(h.Id, row["tour"] as JObject);
            LordTours.Drop(party);   // off TFAOMFixes' recruiting trip, as at any order's start
            // 0.24.2: held with the game's AI off but left on the move the save had (the runner gives the tool's own move on the first hour). Until 0.24.1 he
            // was set to hold here, and the game's very next siege tick throws out any besieger not set to besiege (BesiegerCamp.CheckBesiegerPartiesAndMakeThemLeave):
            // every siege of ours broke at a load and began again from nothing (Nov 24, run 20261124-1037-C2: Hollin Gate reset at each memory restart from day 9).
            Witness.Ours = true;
            try
            {
                party.Ai.SetDoNotMakeNewDecisions(true);
                Toggled.Add(party);
            }
            finally { Witness.Ours = false; }
            Active.Add(h);
            AfterRelease.RemoveAll(r => r.Party == party);
            Changed();
            h.LastProgressAt = now;
            Diag.Count("order:carried on");
            Diag.Event("order", "carried on", new { id = h.Id, tool_run = toolId, lord = lord.StringId, tool = h.Tool, source, since = h.Since, text = h.ToolText });
            try { PacLink.OnOrderStarted(h.Id, lord, party, source, realm, h.Tool, at, target); }
            catch (Exception e) { Diag.Error("showing a carried-on order in Party AI Controls", e); }
            return null;
        }

        /// <summary>
        /// The ruler's own army (0.13.9, Oct 29: the lieutenant should be able to form an army for me, under my name (so for example if I ask it to get
        /// every lord stationed at Imnagath to join my army, it should be able to form an army for me and automatically have them join it)): "my_army" with
        /// "lords" (and "at", where it gathers, else the ruler's home). The player's party leads it: formed as the game's own army screen forms one when the
        /// ruler leads none (Kingdom.CreateArmy, a defending army), else added to; each lord named is called in at the game's price
        /// (CalculatePartyInfluenceCost), paid from the ruler's clan's influence as that screen charges it (the game charges nothing itself for a lord joining
        /// the player's army); a lord held by an order is let go so the game marches him to the ruler; one marching in another lord's army is taken out of it
        /// first (never that army's own leader); one too far to be called yet marches to join and is called once close enough. Only the lieutenant.
        /// </summary>
        private static string RulersArmy(AgentChannel.AgentOrder a, Kingdom realm, string source, bool forceLive, ref string status)
        {
            if (!forceLive && !(source == "agent" && Lieutenant.IsRealm(realm.StringId))) return "my_army is only for the ruler's lieutenant";
            string mode = ModeOf(realm);
            bool shadow = !forceLive && mode == "shadow", live = forceLive || mode == "live";
            MobileParty me = MobileParty.MainParty;
            Hero ruler = Hero.MainHero;
            if (me == null || ruler == null || !me.IsActive || ruler.IsPrisoner || me.LeaderHero != ruler) return "the ruler leads no party now";
            if (me.MapFaction != realm) return "the ruler's party is not of " + Names.Faction(realm);
            if (me.Army != null && me.Army.LeaderParty != me) return "the ruler marches in " + Names.Party(me.Army.LeaderParty) + "'s army, so cannot lead one";
            if (me.Army == null && !Campaign.Current.Models.ArmyManagementCalculationModel.CanPlayerCreateArmy(out TaleWorlds.Localization.TextObject cannot))
                return "the game does not let the ruler form an army now: " + cannot;
            if (a.Lords.Count == 0) return "my_army needs the lords to call, for example \"lords\": [\"lord_X\", \"lord_Y\"].";
            var ids = new List<string>();
            var stay = new List<string>();
            foreach (string w in a.Lords)
            {
                Hero h = FindLord(realm, w, out string error);
                if (h == null) return error;
                if (h == ruler) continue;
                MobileParty p = h.PartyBelongedTo;
                if (p == null || p.LeaderHero != h || !p.IsActive) return Names.Hero(h) + " is not leading a party right now.";
                if (!forceLive && !shadow && !ObeysAgent(h)) return NotYours(h);
                if (p.Army != me.Army && CalledSince(p, a) is string later) { stay.Add(Names.Hero(h) + later); continue; }
                if (!ids.Contains(p.StringId)) ids.Add(p.StringId);
            }
            List<MobileParty> members = Callable(me, ids, realm, out List<string> leftOut, out int cost, out List<MobileParty> far, fromOtherArmies: true);
            leftOut.AddRange(stay);
            if (members.Count == 0 && far.Count == 0) return "none of these lords can come: " + string.Join("; ", leftOut) + ".";
            var notes = new List<string>();
            if (leftOut.Count > 0) notes.Add("cannot come: " + string.Join("; ", leftOut));
            float influence = ruler.Clan?.Influence ?? 0;
            if (cost > influence) return "calling them costs " + cost + " influence, and your clan has " + (int)influence + ". Call fewer lords, or nearer ones.";
            int farCost = CostNow(me, far);
            if (far.Count > 0)
                notes.Add("too far to be called yet, so they march to join and are called once close enough (about " + farCost + " influence more, less as they come nearer): "
                          + string.Join(", ", far.Select(m => Names.Hero(m.LeaderHero))));
            Settlement place = !string.IsNullOrWhiteSpace(a.At) ? Settlement.Find(a.At.Trim().Trim('[', ']')) : null;
            bool forms = me.Army == null;
            string who = members.Count > 0 ? string.Join(", ", members.Select(m => Names.Hero(m.LeaderHero))) : "no lord at once";
            string text = (forms ? "Your army is formed; " : "Into your army: ") + who + " called for " + cost + " influence (your clan had " + (int)influence + ")";
            if (shadow) { status = "checked"; return "valid: " + text + Notes(notes) + " (shadow mode: not carried out)"; }
            if (!live) return "your lieutenant is not in command";
            if (forms)
            {
                // where it gathers: the holding named, else the ruler's home (as the game's army screen), else the realm's nearest castle or town
                Settlement gatherAt = place ?? ruler.HomeSettlement ?? Settlement.All.Where(s => s != null && s.MapFaction == realm && s.IsFortification)
                                                                                    .OrderBy(s => s.GetPosition2D.DistanceSquared(me.GetPosition2D)).FirstOrDefault();
                if (gatherAt == null) return "the realm has no castle or town to name as your army's gathering place";
                Witness.Ours = true;
                FormingAt = gatherAt;
                FormingBy = source;
                try { realm.CreateArmy(ruler, gatherAt, Army.ArmyTypes.Defender); }   // as the game's army screen does
                finally
                {
                    Witness.Ours = false;
                    FormingAt = null;
                    FormingBy = null;
                }
                if (me.Army == null) return "the game did not form your army (no reason given)";
            }
            Army army = me.Army;
            foreach (MobileParty m in members)
            {
                if (m.Army != null && m.Army != army) notes.Add(Names.Hero(m.LeaderHero) + " " + LeaveArmy(m));
                ReleaseHeld(m, "called to your army");
                Witness.Ours = true;
                try { m.Army = army; }   // the game marches him to you
                finally { Witness.Ours = false; }
                Marches(m, me, realm, source, a.Poke, brought: true);
            }
            // the game charges nothing for lords joining the player's army: its army screen charges the clan, and so does this
            if (cost > 0) ChangeClanInfluenceAction.Apply(ruler.Clan, -cost);
            Diag.Count("army:ruler's", members.Count);
            Diag.Event("army", forms ? "ruler's formed" : "ruler's added", new { members = members.Select(m => m.LeaderHero?.StringId).ToList(), far = far.Select(m => m.LeaderHero?.StringId).ToList(), cost, influence_before = (int)influence, place = place?.StringId });
            if (far.Count > 0) SendToJoin(far, me, new ToolOrder { Poke = a.Poke, Source = source }, realm);
            status = "applied";
            return text + Notes(notes);
        }

        /// <summary>A lord taken out of the army he marches in, for an order of the lieutenant's (0.13.8); says so for the receipt.</summary>
        private static string LeaveArmy(MobileParty party)
        {
            string from = Names.Party(party.Army?.LeaderParty);
            party.Army = null;   // as release does
            Diag.Count("army:left for an order");
            Diag.Event("order", "left an army", new { lord = party.LeaderHero?.StringId, army = from });
            return "taken out of " + from + "'s army first";
        }

        /// <summary>Whatever order the party held before ends here, quietly: the new one replaces it.</summary>
        private static void ReplaceHeld(MobileParty party, int byId)
        {
            foreach (HandOrder old in Active.Where(x => x.Party == party).ToList())
            {
                Active.Remove(old);
                RecruitTour.Forget(old.Id);
                Diag.Event("order", "replaced", new { id = old.Id, by = byId, lord = old.Lord?.StringId, tool = old.Tool });
                if (old.ToolId > 0)
                {
                    int tid = old.ToolId;
                    Background.PostFirst("tool replaced", () => Runner.Ended(tid, "replaced by a new order"));
                }
            }
        }

        /// <summary>The runner's next move for a tool's lord (from the worker).</summary>
        public static void ToolMove(int toolId, Move m)
        {
            HandOrder o = Active.FirstOrDefault(x => x.ToolId == toolId);
            if (o == null || o.Party == null || !o.Party.IsActive) return;   // the order ended meanwhile
            if (PacLink.LookAt(o.Party)) return;   // his ruler has given him an order by hand since: that isn't laid over
            o.Verb = m.Verb;
            o.Step = m.Step;
            o.Place = m.Place != null ? Settlement.Find(m.Place) : null;
            o.Target = m.Party != null ? FindPartyById(m.Party) : null;
            // module 0.33.0: a strike on a bandit hideout (the tools know a hideout as a party that never moves); the hideout is its place (HideoutStrike)
            if (o.Target == null && m.Party != null && o.Verb == "engage" && Settlement.Find(m.Party) is Settlement hs && hs.IsHideout) o.Place = hs;
            o.X = m.X;
            o.Y = m.Y;
            o.Radius = m.R;
            o.Radius0 = m.R0;
            o.HasPoint = false;
            o.Arrived = false;
            o.ArrivedAt = -1;
            o.ReissueTimes.Clear();
            o.StuckAlarmed = o.FightAlarmed = false;
            o.Fights = m.Fights;
            // an order from before his army's retreat doesn't lead him at me, neither in the retreat's own hour nor right after a load, before the runner has the hour's copy (Dec 30, RetreatRest)
            if (RetreatRest.Holds(o.Party.StringId, o.Poke, CampaignTime.Now.ToHours) && GoesAtMe(o)) Rests(o);
            // the supply move (0.13.19): its holding stays while Place becomes a market on the way; it starts by choosing
            if (o.Verb == "supply")
            {
                o.SupplyFor = o.Place;
                Supply.Started(o);
            }
            if (o.Verb == "tour") o.Place = RecruitTour.GoesOnAt(o, CampaignTime.Now.ToHours);
            if (!Possible(o)) o.Verb = "hold";
            if (o.Party != MobileParty.MainParty) Apply(o);   // Dec 16: kept for when the player switches away from him
            o.BestDistance = Distance(o) ?? float.MaxValue;
            o.LastProgressAt = CampaignTime.Now.ToHours;
            Diag.Event("order", "moved", new { id = o.Id, tool = o.Tool, lord = o.Lord?.StringId, move = m.ToString(), made = Describe(o), took = OnCourse(o) });
            Log.Line("order #" + o.Id + " [" + o.Source + "] " + o.Tool + ": " + Describe(o));
            // a lord already close enough joins at once, rather than at the next hour
            if (o.Verb == "join" && o.Party != MobileParty.MainParty && TryJoin(o))
            {
                Active.Remove(o);
                Changed();
            }
        }

        // ---------- an army that has retreated from me keeps away from me for a while (Dec 30, contract retreat-rest, battle-retreat.goes-away) ----------

        /// <summary>
        /// An army has retreated from me in the open: the lords' parties of its side that are left keep away from me for these hours, whatever becomes of their army or their orders, unless their realm's
        /// agent orders anew (RetreatRest). The game's own word for it serves those without an order of ours. My realm's parties are never taken in. Game's thread, once the game has ended the battle
        /// (it sends the retreating parties a short way off then), and before the agent is told of it. Nothing in it reaches the game as an error.
        /// </summary>
        internal static void RetreatMade(IEnumerable<MobileParty> parties, double hours)
        {
            try
            {
                if (parties == null || !(hours > 0)) return;
                double now = CampaignTime.Now.ToHours;
                List<MobileParty> lords = parties.Where(p => p != null && p.IsActive && p.IsLordParty && p != MobileParty.MainParty).Distinct().ToList();
                var realms = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (MobileParty p in lords) realms[p.StringId] = p.MapFaction?.StringId;
                // every order they hold counts as old until the helper, whose the message numbers are, has put the right one in; a realm without an agent has none
                RetreatRest.Made(realms.Keys.ToList(), id => realms[id], realm => Agents.Of(realm)?.Channel == null ? -1 : int.MaxValue, MobileParty.MainParty?.MapFaction?.StringId, now, hours);
                if (RetreatRest.Unnumbered(now).Count > 0) Background.PostFirst("message numbers after a retreat", () => NumberRests(now));
                lords.RemoveAll(p => RetreatRest.Of(p.StringId, now) == null);
                StopAtMe(lords, hours);
                // the game sends the retreating parties off as it ends the battle, perhaps only after this and over the hold just given: once the clock runs they are held once more
                if (lords.Count > 0) Background.ToMain.Enqueue(() => StopAtMe(lords, 0));
            }
            catch (Exception e) { Diag.Error("keeping an army that has retreated away from me", e); }
        }

        /// <summary>Those of these lords whose order would lead them at me hold where they are; the runner keeps the attack and tries it again each hour. hours: the game's own word too, 0 without.</summary>
        private static void StopAtMe(List<MobileParty> lords, double hours)
        {
            double now = CampaignTime.Now.ToHours;
            foreach (MobileParty p in lords)
            {
                try
                {
                    if (!p.IsActive || p == MobileParty.MainParty) continue;
                    if (hours > 0) p.Ai.SetDoNotAttackMainParty((int)Math.Ceiling(hours));
                    HandOrder o = HeldBy(p);
                    if (o == null || !RetreatRest.Holds(p.StringId, o.Poke, now)) continue;
                    if (GoesAtMe(o))
                    {
                        Rests(o);
                        Apply(o);
                        o.BestDistance = float.MaxValue;
                        o.LastProgressAt = now;
                    }
                    else if (hours <= 0 && o.Verb == "hold" && p.DefaultBehavior != AiBehavior.Hold) Apply(o);
                }
                catch (Exception e) { Diag.Error("holding a lord whose army has retreated", e); }
            }
        }

        /// <summary>This order's move at me rests: he holds instead, and the runner hears of it.</summary>
        private static void Rests(HandOrder o)
        {
            Diag.Count("order:rests after a retreat");
            Diag.Event("order", "rests after a retreat", new { id = o.Id, tool = o.Tool, lord = o.Lord?.StringId, poke = o.Poke, verb = o.Verb, target = o.Target?.StringId, place = o.Place?.StringId });
            o.Verb = "hold";
            o.Place = null;
            o.Target = null;
            o.Step = o.Fights = false;
            int run = o.ToolId;
            if (run > 0) Background.PostFirst("an attack rests", () => Runner.Waits(run));
        }

        /// <summary>Does this move lead him at me: at one of those WithMe, or to a place I besiege, to defend it?</summary>
        private static bool GoesAtMe(HandOrder o) => o.Verb == "defend" ? IBesiege(o.Place) : o.Verb == "raid" ? IAmAt(o.Place) : (o.Verb == "engage" || o.Fights) && WithMe(o.Target);

        /// <summary>I stand in this village or so near to it that I would be drawn into a fight there: raiding it would lead an army that has just retreated from me straight back at me.</summary>
        private static bool IAmAt(Settlement s)
            => s != null && MobileParty.MainParty is MobileParty me && (me.CurrentSettlement == s || me.Position.ToVec2().Distance(s.Position.ToVec2()) <= RetreatRest.Near);

        private static readonly System.Reflection.MethodInfo KeepsOff = typeof(MobilePartyAi).GetProperty(nameof(MobilePartyAi.DoNotAttackMainPartyUntil))?.GetSetMethod(true);

        /// <summary>
        /// A new order leads a lord at me whose army had retreated from me: the game's own word that he leaves me alone, given at the retreat, is taken back for him and all who march with him.
        /// While it stands a lord who has reached me only talks, and lets me go (HeroHelper.WillLordAttack). Without a retreat of his nothing is touched.
        /// </summary>
        private static void MayFightMe(HandOrder o)
        {
            double now = CampaignTime.Now.ToHours;
            if (RetreatRest.Of(o.Party.StringId, now) == null || RetreatRest.Holds(o.Party.StringId, o.Poke, now)) return;
            foreach (MobileParty p in new[] { o.Party }.Concat(o.Party.AttachedParties))
                if (p?.Ai != null && p.Ai.DoNotAttackMainPartyUntil.IsFuture) KeepsOff?.Invoke(p.Ai, new object[] { CampaignTime.Now });
        }

        /// <summary>My own party, and every party of an army I ride in (battle-retreat.rest-whom).</summary>
        private static bool Mine(MobileParty p) => p != null && MobileParty.MainParty is MobileParty me && (p == me || (me.Army != null && p.Army == me.Army));

        /// <summary>One who is attacked together with me: one of mine, one in the camp at a place I besiege myself, or one who fights on the side of one of mine now (the runner's World.HisSide).</summary>
        private static bool WithMe(MobileParty p)
            => p != null && (Mine(p) || IBesiege(p.BesiegedSettlement) || p.Party?.MapEventSide?.Parties.Any(x => Mine(x.Party?.MobileParty)) == true);

        /// <summary>Do I, or does one of my army, stand in the camp that besieges this place?</summary>
        private static bool IBesiege(Settlement s)
            => s != null && MobileParty.MainParty is MobileParty me && (me.BesiegedSettlement == s || me.Army?.Parties.Any(p => p.BesiegedSettlement == s) == true);

        /// <summary>
        /// Game's thread, from the storm's hook (StormGate): am I inside the place whose camp is led by a lord whose army has retreated from me, and does his order, if he has one, still rest? Then there
        /// is no storm; the camp stands (battle-retreat.rest-no-storm).
        /// </summary>
        internal static bool KeepsFromStorm(TaleWorlds.CampaignSystem.Siege.BesiegerCamp camp)
        {
            MobileParty leader = camp?.LeaderParty;
            if (leader == null || !(RetreatRest.Of(leader.StringId, CampaignTime.Now.ToHours) is RetreatRest.Row r) || (HeldBy(leader) is HandOrder o && o.Poke > r.Poke)) return false;
            Settlement s = camp.SiegeEvent?.BesiegedSettlement;
            return s != null && MobileParty.MainParty is MobileParty me && (me.CurrentSettlement == s || me.Army?.Parties.Any(p => p.CurrentSettlement == s) == true);
        }

        /// <summary>
        /// Game's thread: what the agent of a realm reads of its lords who retreated from me: until when its orders against me rest, and which storm waits as long; null when none do (RetreatRest.Sentence).
        /// After RetreatMade.
        /// </summary>
        internal static string RestSentence(string realm)
        {
            var storms = new List<string>();
            foreach (MobileParty p in (IEnumerable<MobileParty>)MobileParty.MainParty?.Army?.Parties ?? new[] { MobileParty.MainParty })
                if (p?.CurrentSettlement?.SiegeEvent?.BesiegerCamp is TaleWorlds.CampaignSystem.Siege.BesiegerCamp camp && camp.LeaderParty?.MapFaction?.StringId == realm && KeepsFromStorm(camp)) storms.Add(Names.Settlement(p.CurrentSettlement));
            return RetreatRest.Sentence(realm, Names.Hero(Hero.MainHero), CampaignTime.Now.ToHours, storms);
        }

        // said once a load that a realm's message number can't be had
        private static volatile bool _unnumbered;

        /// <summary>
        /// Worker: each realm whose army has just retreated gets the highest number a message to its agent has had, instead of int.MaxValue, by which every order counts as old. At once after the retreat,
        /// at each hour's look as long as one is missing, and after a load.
        /// </summary>
        internal static void NumberRests(double now)
        {
            foreach (string realm in RetreatRest.Unnumbered(now))
            {
                try { RetreatRest.Number(realm, Agents.Of(realm)?.Channel?.HighestPoke ?? -1); }
                catch (Exception e)
                {
                    if (_unnumbered) continue;
                    _unnumbered = true;
                    Log.Line("the number of the last message to the agent of " + realm + " can't be read (" + e.Message + "), so none of its orders leads the lords who retreated against the player yet; tried again every hour");
                }
            }
        }

        /// <summary>A tool finished and frees its lord (from the worker).</summary>
        public static void ToolRelease(int toolId, string why)
        {
            HandOrder o = Active.FirstOrDefault(x => x.ToolId == toolId);
            if (o == null) return;
            End(o, why, "tool done");
            Active.Remove(o);
            Changed();
        }

        /// <summary>A tool finished and its next order (then) starts for the same lord, checked against the game as it stands now.</summary>
        public static void ToolThen(int toolId, JObject then)
        {
            HandOrder o = Active.FirstOrDefault(x => x.ToolId == toolId);
            if (!Runner.TakeHanded(toolId, then) || o == null || o.Lord == null) return;
            string guard = Runner.TakeGuard(toolId);
            if (PacLink.LookAt(o.Party)) return;   // his ruler has given him an order by hand since, called him or let him go, as at a move (ToolMove)
            bool turnedDown = false;
            StartNext(o.Lord, o.Realm ?? Bridge.Watched, o.Source, o.Poke, then, guard, reason =>
            {
                turnedDown = true;
                // the next order no longer fits: he is held still, and the runner sends him on guard and tells the agent why (a guard order refused: he holds where he is)
                Diag.Count("order:next refused");
                Diag.Event("order", "next order refused", new { id = o.Id, lord = o.Lord?.StringId, reason, next = then.ToString(Newtonsoft.Json.Formatting.None) });
                Background.PostFirst("next order refused", () => Runner.NextRefused(toolId, reason));
            });
            // a next order that starts none of its own (disband) leaves him in the old one's hold: that order is over too, and he goes on guard (Dec 25: he was held for good, with nothing looking after him)
            string did = ((string)then["do"] ?? "").Trim();
            if (!turnedDown && Active.Contains(o) && o.ToolId == toolId) Background.PostFirst("nothing followed", () => Runner.NothingFollowed(toolId, did));
        }

        /// <summary>
        /// A supply or recruit order ended and its next order (then) starts for the same lord (0.14.2; Runner.MoveEnded). Its hold is already over, so
        /// there is none to replace: a lord who holds another order by now (an answer that came in meanwhile) keeps that one. Refused, he goes on guard (Runner.NextRefused);
        /// should the game refuse that guard order too, the agent hears it as news, since the lord is back with the game's own AI.
        /// </summary>
        public static void MoveThen(string lordId, string realmId, string source, int poke, JObject then, string byItself = null)
        {
            Hero lord = string.IsNullOrEmpty(lordId) ? null : Hero.Find(lordId);
            if (lord == null) return;
            if (Active.Any(x => x.Lord == lord))
            {
                Diag.Event("order", "next order passed over", new { lord = lordId, why = "the lord holds a newer order", next = then.ToString(Newtonsoft.Json.Formatting.None) });
                return;
            }
            Kingdom realm = Bridge.SeatOf(realmId) ?? Bridge.Watched;
            StartNext(lord, realm, source, poke, then, byItself, reason =>
            {
                string line = Names.Hero(lord) + "'s next order was refused: " + reason;
                Log.Line("order: " + line);
                Diag.Event("order", "next order refused", new { lord = lordId, reason, next = then.ToString(Newtonsoft.Json.Formatting.None) });
                if (byItself == null && realm != null && lord.PartyBelongedTo != null)
                {
                    var after = new ToolOrder { Lord = lordId, LordName = Names.Hero(lord), Party = lord.PartyBelongedTo.StringId, Realm = realm.StringId, Source = source, Poke = poke };
                    Background.PostFirst("next order refused", () => Runner.NextRefused(after, reason));
                    return;
                }
                if (realm != null && Bridge.IsSeat(realm)) Notices.Order(realm, "order_ended", line + ".", lord.PartyBelongedTo?.StringId);
            });
        }

        /// <summary>A next order (then), checked against the game as it stands now; what to do when it is refused, before the agent's receipt.</summary>
        private static void StartNext(Hero lord, Kingdom realm, string source, int poke, JObject then, string byItself, Action<string> refused)
        {
            // the agent's next order was named before the ruler gave this lord one by hand, or called him to an army: that is the later word, and it isn't laid over
            if ((byItself != null || CalledByRuler(lord.PartyBelongedTo) || (realm != null && RulersOrder(lord, realm) != null)) && GivesWay(lord, realm, source, poke, byItself)) return;
            // the next order of one out of a front in my lieutenant's hands is that front's too, and its card is asked again at this hour (Dec 30, lieutenant.task-changed)
            bool front = source == "agent" && FrontTalk.IsIts(lord.StringId);
            string no = null;
            bool fits = !front || byItself != null || FrontTalk.NextFits(lord.StringId, then, out no);
            var a = AgentChannel.OrderFrom(then, lord.StringId, poke, "then");
            a.ByItself = byItself;
            a.Follows = true;
            a.Realm = realm?.StringId;
            a.Front = front;
            string status = "refused";
            string reason;
            try { reason = !fits ? no : realm == null ? "no realm is under watch" : Issue(a, realm, source, true, ref status); }
            catch (Exception e) { reason = "it could not be carried out (" + e.Message + ")"; Diag.Error("starting a next order", e); }
            if (status != "applied" && status != "posted") refused(reason);
            double hours = CampaignTime.Now.ToHours;
            if (source == "agent" && status != "posted" && byItself == null)
            {
                string s = status, r = reason;
                Background.Post("agent receipt", () => AgentChannel.Receipt(a, s, r, hours));
            }
        }

        /// <summary>
        /// A guard order he goes on by himself never replaces an order his ruler gave him by hand, nor takes him out of an army or off the way to one (Dec 25, orders.ruler-first): then his hold ends, and
        /// what leads him leads him on. One in an army goes on guard once he is out of it (OutOfArmies). The agent, who was told of the guard, is told of this instead. byItself: null for the next order
        /// the agent named, which gives way to the ruler's own order or call alike.
        /// </summary>
        private static bool GivesWay(Hero lord, Kingdom realm, string source, int poke, string byItself)
        {
            MobileParty p = lord?.PartyBelongedTo;
            if (p == null || realm == null) return false;
            string ruler = RulersOrder(lord, realm);
            bool army = p.Army != null && p.Army.LeaderParty != p;
            if (ruler == null && !army) return false;
            if (army) Marches(p, p.Army.LeaderParty, realm, source, poke, brought: true);
            else ToRuler(p, lord, realm, source, poke);
            string why = army ? "he " + (p.AttachedTo != null ? "marches in " : "is on his way to ") + Names.Party(p.Army.LeaderParty) + "'s army" : "the ruler's own order in Party AI Controls leads him (" + ruler + ")";
            HandOrder held = Active.FirstOrDefault(x => x.Lord == lord);
            if (held != null)
            {
                End(held, why, "tool done");   // quiet: the agent is told below
                Active.Remove(held);
                Changed();
            }
            Diag.Count("order:guard gave way");
            Diag.Event("order", "guard gave way", new { lord = lord.StringId, army, ruler, after = byItself });
            if (Bridge.IsSeat(realm)) Notices.Order(realm, "order_ended", Names.Hero(lord) + (byItself != null ? " does not go on guard after all: " : "'s next order does not start: ") + why + ".", p.StringId);
            return true;
        }

        // ---------- a lord whom the ruler calls to an army himself (Dec 25, orders.ruler-first) ----------

        /// <summary>That a lord has joined an army without an order of ours: which, and the number of the ruler's newest message to the lieutenant then (Said).</summary>
        private sealed class Call
        {
            public Army Army;
            public int Said;
        }

        // the lords of the player's realm who have joined an army so in this load, while they are in it
        private static readonly Dictionary<MobileParty, Call> Joined = new Dictionary<MobileParty, Call>();

        /// <summary>The game's event: he is in an army now, or on his way to it. An order of ours that brings him there says so itself (Witness.Ours).</summary>
        public static void JoinedArmy(MobileParty p)
        {
            Stirred();
            if (p == null) return;
            if (Witness.Ours || p.Army == null || p == MobileParty.MainParty || p.MapFaction != Clan.PlayerClan?.MapFaction) Joined.Remove(p);
            else Joined[p] = new Call { Army = p.Army, Said = Lieutenant.LastSent };
        }

        public static void LeftArmy(MobileParty p) { if (p != null) Joined.Remove(p); }

        /// <summary>The ruler's own call that brought him into the army he is in: one the player leads (the game's army screen, or the talk), or one the ruler raised in the talk; null when it was no such call.</summary>
        private static Call CallOf(MobileParty p)
            => p?.Army != null && p.Army.LeaderParty != p && Joined.TryGetValue(p, out Call c) && c.Army == p.Army && PacLink.IsRulers(p.Army) ? c : null;

        public static bool CalledByRuler(MobileParty p) => CallOf(p) != null;

        /// <summary>
        /// The later word holds: an order of the lieutenant's that answers words the ruler wrote before he called this lord to an army doesn't take him out of it (what is said of it, after his name). One
        /// that answers later words does (null).
        /// </summary>
        private static string CalledSince(MobileParty p, AgentChannel.AgentOrder a)
            => CallOf(p) is Call c && OrderRules.ChatOf(a.Of ?? a.File) is int chat && chat >= 0 && chat <= c.Said
                ? " stays in " + Names.Party(p.Army.LeaderParty) + "'s army: the ruler called him to it after the words this order answers (message #" + chat + "), and the later word holds" : null;

        /// <summary>An order his ruler gave this lord by hand, in force in Party AI Controls now, in words; null for none. What only waits there, in his queue or as his backup order, counts for nothing (orders.rulers-waiting).</summary>
        private static string RulersOrder(Hero lord, Kingdom realm)
        {
            string given = Lieutenant.IsRealm(realm.StringId) ? PacLink.ByHand(lord) : PacReader.OrderOf(lord);
            return string.IsNullOrEmpty(given) ? null : given;   // an empty text is no order: it must never let a lord go
        }

        /// <summary>Can the current move still be made? If not, the lord holds and the tool decides next hour.</summary>
        private static bool Possible(HandOrder o)
        {
            Kingdom realm = o.Realm;
            switch (o.Verb)
            {
                case "engage":
                    if (HideoutStrike.IsTarget(o)) return HideoutStrike.HasBands(o.Place);
                    return o.Target != null && o.Target.IsActive && realm != null && FactionManager.IsAtWarAgainstFaction(o.Target.MapFaction, realm);
                case "follow":
                case "join": return o.Target != null && o.Target.IsActive && o.Target != o.Party;
                case "shadow": return o.Target != null && o.Target.IsActive;
                case "goto":
                case "enter":
                case "recruit":
                case "garrison":
                case "sell":
                case "buy":
                    return o.Place != null && (realm == null || o.Place.MapFaction == null || !FactionManager.IsAtWarAgainstFaction(o.Place.MapFaction, realm));
                case "tour": return true;   // a stop that fell or emptied: the tour picks the next one itself
                // the supply move (0.13.19): Supply.Step ends it, and says so, when its holding is lost or besieged. Dec 24: a holding lost while he sheltered or bought his own
                // food made the move given again a hold, so Step never saw it: he stood there and nobody was told
                case "supply": return (o.SupplyFor ?? o.Place) != null;
                case "wait": return true;
                case "besiege":
                case "raid":
                    return o.Place != null && realm != null && o.Place.MapFaction != null && FactionManager.IsAtWarAgainstFaction(o.Place.MapFaction, realm);
                case "near":
                case "patrol":
                case "defend":
                    return o.Place != null;
                default: return true;
            }
        }

        private static string DescribeTool(ToolDef def, ToolOrder o)
        {
            string lord = o.LordName;
            string at = o.At != null && !Spots.Is(o.At) ? Names.Settlement(Settlement.Find(o.At)) : null;
            string target = o.Target != null ? Names.Party(FindPartyById(o.Target)) : null;
            string with = o.Lords.Count > 0 ? string.Join(", ", o.Lords.Select(p => Names.Party(FindPartyById(p)))) : null;
            string text;
            switch (def.Name)
            {
                case "goto": text = lord + " goes to " + at; break;
                case "patrol": text = lord + " patrols around " + at; break;
                case "engage": text = lord + " attacks " + target; break;
                case "follow": text = lord + " follows " + target; break;
                case "leave": text = lord + " leaves the holding"; break;
                case "recruit": text = lord + " recruits from " + at + " onward, place by place, to 80% of the ranks and then the clan's own troop lines"; break;
                case "hold": text = lord + " holds position"; break;
                case "gather": text = lord + " gathers an army at " + at + " with " + with; break;
                case "join": text = lord + " marches to join " + target + "'s army"; break;
                case "watch": text = lord + " keeps watch " + (o.At != null && Spots.TryParse(o.At, out float wx, out float wy) ? SpotText(wx, wy) + " [" + o.At + "]" : "at " + at); break;
                case "shadow": text = lord + " shadows " + target; break;
                default:
                    text = lord + " " + def.Name + (at != null ? " " + at : "") + (target != null ? " " + target : "") + (with != null ? ", with " + with : ""); break;
            }
            List<string> set = o.Settings.Select(kv => kv.Key + " " + ToolDef.Num(kv.Value)).ToList();
            if (set.Count > 0) text += " (" + string.Join(", ", set) + (o.Starts.Count > 0 ? "; " + OrderStarts.Said(o.Starts, o.Settings) : "") + ")";
            if (o.Then != null) text += ", then " + ((string)o.Then["do"] ?? "?") + AgentChannel.Where(o.Then) + OrderStarts.SaidOf(o.Then);
            return text;
        }

        // ---------- armies ----------

        /// <summary>gather: forms an army under the lord at a meeting place, from named lords, at the game's influence price.</summary>
        private static string Gather(Hero lord, MobileParty lp, ToolDef def, ToolOrder o, AgentChannel.AgentOrder a, Kingdom realm, bool shadow, bool live,
                                     List<string> notes, ref string status)
        {
            string name = Names.Hero(lord);
            if (lp.Army != null) return name + " is already in an army" + (lp.Army.LeaderParty == lp ? " (and leads it: use add to call more lords)" : "") + ".";
            if (lord.Clan == null || lord.Clan.Kingdom != realm) return name + "'s clan is not a clan of " + Names.Faction(realm) + ".";
            if (lord.Clan.IsUnderMercenaryService) return name + "'s clan serves as mercenaries, and the game does not let mercenaries lead armies.";
            if (o.Lords.Count == 0) return "gather needs lords to call, for example \"lords\": [\"lord_X\", \"lord_Y\"].";
            List<MobileParty> members = Callable(lp, o.Lords, realm, out List<string> leftOut, out int cost, out List<MobileParty> far);
            if (members.Count == 0 && far.Count == 0) return "none of these lords can come: " + string.Join("; ", leftOut) + ".";
            if (leftOut.Count > 0) notes.Add("cannot come: " + string.Join("; ", leftOut));
            float influence = lord.Clan.Influence;
            if (cost > influence) return "calling " + members.Count + " lords costs " + cost + " influence, and " + name + "'s clan has " + (int)influence + ". Call fewer lords, or nearer ones.";
            int farCost = CostNow(lp, far);
            if (far.Count > 0)
                notes.Add("too far to be called yet, so they march to join and are called once close enough (about " + farCost + " influence more, less as they come nearer): "
                          + string.Join(", ", far.Select(m => Names.Hero(m.LeaderHero) + " (" + Text.N(m.Party.NumberOfHealthyMembers) + " men)")));
            if (cost + farCost > influence && far.Count > 0)
                notes.Add("the clan may not have the influence for all of them when they arrive (" + (int)influence + " now)");
            Settlement place = Settlement.Find(o.At);
            string who = members.Count > 0 ? string.Join(", ", members.Select(m => Names.Hero(m.LeaderHero))) : "no lord at once";
            int men = lp.Party.NumberOfHealthyMembers + members.Sum(m => m.Party.NumberOfHealthyMembers);
            int farMen = far.Sum(m => m.Party.NumberOfHealthyMembers);
            string text = name + " calls " + who + " to " + Names.Settlement(place) + " (" + (members.Count + 1) + " lords, " + Text.N(men) + " men now"
                          + (far.Count > 0 ? "; " + far.Count + " more lords, " + Text.N(farMen) + " men, march to join" : "") + ") for " + cost
                          + " influence; the clan has " + (int)influence;
            if (o.Starts.Count > 0) text += "; " + OrderStarts.Said(o.Starts, o.Settings);
            if (o.Then != null) text += "; then " + ((string)o.Then["do"] ?? "?") + AgentChannel.Where(o.Then) + OrderStarts.SaidOf(o.Then);
            if (shadow)
            {
                status = "checked";
                return "valid: " + text + Notes(notes) + " (shadow mode: not carried out)";
            }
            if (!live) return NotYours(lord);
            foreach (MobileParty m in members) ReleaseHeld(m, "called to " + name + "'s army");
            Army.ArmyTypes type = ArmyTypeFor(o.Then);
            Witness.Ours = true;
            FormingAt = place;
            FormingBy = o.Source;
            try { realm.CreateArmy(lord, place, type, new MBList<MobileParty>(members)); }
            finally
            {
                Witness.Ours = false;
                FormingAt = null;
                FormingBy = null;
            }
            Army army = lp.Army;
            if (army == null) return "the game did not form the army (no reason given)";
            army.AiBehaviorObject = place;   // meet where the agent said, not where the game would choose
            Diag.Count("army:formed");
            Diag.Event("army", "formed", new { leader = lord.StringId, place = place.StringId, members = members.Select(m => m.LeaderHero.StringId).ToList(),
                                                far = far.Select(m => m.LeaderHero?.StringId).ToList(), cost, far_cost_now = farCost, influence_before = (int)influence, type = type.ToString() });
            foreach (MobileParty m in members) Marches(m, lp, realm, o.Source, a.Poke, brought: true);
            string shown = StartTool(lord, lp, def, o, realm, o.Words);
            a.ToolRun = o.Id;
            SendToJoin(far, lp, o, realm);
            status = "applied";
            return text + Notes(notes) + shown;
        }

        /// <summary>add, release (with lords) and disband, for a lord who leads an army.</summary>
        /// <summary>
        /// The wages order (0.9.4: the caps should be the agent's call): the most a lord's party may pay in wages a day, which
        /// decides whether he may recruit: "cap" a number, or target "none" (no cap) or "game" (the game's own daily cap again).
        /// With lords, the same for those lords too. Kept until changed or the campaign is loaded again (Wages).
        /// </summary>
        private static string WagesOrder(Hero lord, MobileParty party, AgentChannel.AgentOrder a, Kingdom realm, bool shadow, bool live, ref string status)
        {
            string word = (a.Target ?? a.At ?? "").Trim().Trim('"').ToLowerInvariant();
            int? cap;
            if (a.Settings.TryGetValue("cap", out double c) && !double.IsNaN(c)) cap = (int)Math.Round(Math.Max(0, c));
            else if (word == "none" || word == "no cap" || word == "lift") cap = Wages.None;
            else if (word == "game" || word == "the game's") cap = null;
            else return "wages needs \"cap\" (the most his party may pay in wages a day), or \"target\": \"none\" (no cap) or \"game\" (the game's own cap again)";
            var parties = new List<MobileParty> { party };
            foreach (string w in a.Lords)
            {
                Hero h = FindLord(realm, w, out string error);
                if (h == null) return error;
                if (h == Hero.MainHero) return Names.Hero(h) + " takes no orders from an agent";
                MobileParty hp = h.PartyBelongedTo;
                if (hp == null || hp.LeaderHero != h || !hp.IsActive) return Names.Hero(h) + " is not leading a party right now.";
                if (!shadow && live && !ObeysAgent(h)) return NotYours(h);
                if (!parties.Contains(hp)) parties.Add(hp);
            }
            string what = cap == null ? "the game's own wage cap again" : cap.Value >= Wages.None ? "no wage cap" : "a wage cap of " + Text.N(cap.Value) + " a day";
            if (shadow) { status = "checked"; return "valid: " + string.Join(", ", parties.Select(p => Names.Hero(p.LeaderHero))) + " would get " + what + " (shadow mode: not carried out)"; }
            if (!live) return NotYours(lord);
            var said = parties.Select(p => Wages.Set(p, cap)).ToList();
            Diag.Event("order", "wages", new { lords = parties.Select(p => p.LeaderHero?.StringId).ToList(), cap, source = a.File, poke = a.Poke });
            status = "applied";
            return string.Join("; ", said);
        }

        /// <summary>
        /// The gift order (0.18.3; Nov 11: the player can move gold between the clans of his realm, so the agents may too): gold from one lord's own purse to another
        /// lord of the same realm. A clan's gold is its leader's purse, which tops the clan's lords up and sets their wage caps each day, so gold given to a poor clan's
        /// leader lets its lords recruit again; given to a lord himself, it pays his recruits now. The giver keeps at least "keep" (GiftKeep when none is given) and
        /// gives only what is above it. Never the player, on either side. A gift is no order for the giver: he keeps the order he holds, and its next order (then) is
        /// his, started as soon as the gift is made (Dec 7, KNOWN-FAULTS 42: the then was never read, on 30 of 30 gifts that had one in the doctrine run).
        /// </summary>
        private static string GiftOrder(AgentChannel.AgentOrder a, Kingdom realm, string source, bool forceLive, ref string status)
        {
            Hero giver = FindHero(realm, a.Lord, out string error);
            if (giver == null) return error;
            string to = (a.Target ?? a.At ?? "").Trim();
            if (to.Length == 0) return "gift needs \"target\": the lord of your realm who gets the gold (a clan's leader, to fill his clan's purse), and \"amount\"";
            Hero getter = FindHero(realm, to, out error);
            if (getter == null) return error;
            if (giver == Hero.MainHero || getter == Hero.MainHero) return "the gift order never takes from or gives to " + Names.Hero(Hero.MainHero) + ", the human player";
            if (getter == giver) return Names.Hero(giver) + " cannot give gold to himself";
            if (!a.Settings.TryGetValue("amount", out double want) || double.IsNaN(want) || want < 1) return "gift needs \"amount\": how many denars to give";
            double keep = a.Settings.TryGetValue("keep", out double k) && !double.IsNaN(k) ? Math.Max(0, k) : ToolDef.GiftKeep;
            int has = giver.Gold, amount = (int)Math.Floor(Math.Min(Math.Round(want), has - keep));
            if (amount < 1) return Names.Hero(giver) + " has " + Text.N(has) + ": keeping " + Text.N((int)keep) + ", he has nothing to give";
            string mode = ModeOf(realm);
            bool live = forceLive || (mode == "live" && ObeysAgent(giver));
            bool shadow = !forceLive && mode == "shadow";
            string Who(Hero h) => Names.Hero(h) + " [" + h.StringId + "]" + (h.Clan != null ? (h.Clan.Leader == h ? ", leader of " : ", of ") + h.Clan.Name : "");
            string text = Who(giver) + " gives " + Text.N(amount) + " to " + Who(getter) + (amount < Math.Round(want) ? " (all he can spare, keeping " + Text.N((int)keep) + ")" : "");
            if (shadow) { status = "checked"; return "valid: " + text + " (shadow mode: not carried out)"; }
            if (!live) return NotYours(giver);
            GiveGoldAction.ApplyBetweenCharacters(giver, getter, amount, true);
            Diag.Event("order", "gift", new { giver = giver.StringId, getter = getter.StringId, amount, wanted = Math.Round(want), keep, giver_gold = giver.Gold, getter_gold = getter.Gold, source = a.File, poke = a.Poke });
            Diag.Count("order:gift");
            status = "applied";
            // the receipt adds its own full stop (Nov 11: "reckoning.." in the first gifts' receipts)
            return text + ": " + Names.Hero(getter) + " now has " + Text.N(getter.Gold) + ", " + Names.Hero(giver) + " " + Text.N(giver.Gold)
                   + (getter.Clan != null && getter.Clan.Leader == getter ? ". A clan's gold is its leader's purse: the game tops his clan's lords up from it and sets their wage caps from it at its next daily reckoning" : "")
                   + GiftAfter(giver, a, realm, source, forceLive);
        }

        /// <summary>
        /// What becomes of the giver's orders after a gift of gold or grain (Dec 7, KNOWN-FAULTS 42), for its receipt: he keeps the order he holds, or its next order (then) starts for him now,
        /// checked as any order is (or refused, with why).
        /// </summary>
        internal static string GiftAfter(Hero giver, AgentChannel.AgentOrder a, Kingdom realm, string source, bool forceLive)
        {
            string name = Names.Hero(giver);
            if (a.Then == null)
            {
                HandOrder held = Active.FirstOrDefault(x => x.Lord == giver);
                return held != null ? ". " + name + " keeps his order (" + (held.ToolText ?? Describe(held)) + "): a gift changes no lord's order" : "";
            }
            AgentChannel.AgentOrder next = AgentChannel.OrderFrom(a.Then, giver.StringId, a.Poke, "then");
            next.Realm = realm.StringId;
            next.Of = a.Of ?? a.File;   // it answers the same words as the gift (CalledSince)
            string st = "refused", reason;
            try { reason = Issue(next, realm, source, forceLive, ref st); }
            catch (Exception e) { reason = "it could not be carried out (" + e.Message + ")"; Diag.Error("starting a gift's next order", e); }
            Diag.Count("order:gift then " + st);
            Diag.Event("order", "gift then", new { giver = giver.StringId, status = st, reason, next = a.Then.ToString(Newtonsoft.Json.Formatting.None) });
            if (st == "applied" || st == "checked") return ". Then, his next order: " + (reason ?? "").TrimEnd('.');
            if (st == "posted") return ". Then, his next order (" + ((string)a.Then["do"] ?? "?") + ") is answered in its own receipt";
            NextRefused.Add(ItsNext((string)a.Then["do"] ?? "?", (reason ?? "no reason given").TrimEnd('.')));
            return ". His next order (then) was not given: " + (reason ?? "refused").TrimEnd('.');
        }

        /// <summary>A lord of the realm by name or id for the gift order: one leading a party, else any living lord of its clans (a clan's leader in a holding, a prisoner).</summary>
        internal static Hero FindHero(Kingdom realm, string words, out string error)
        {
            Hero h = FindLord(realm, words, out error);
            if (h != null) return h;
            string w = (words ?? "").Trim().Trim('[', ']');
            Hero any = Hero.Find(w) ?? realm.Clans.SelectMany(c => c.Heroes).FirstOrDefault(x => x.IsAlive && string.Equals(Names.Hero(x), w, StringComparison.OrdinalIgnoreCase));
            if (any != null && any.IsAlive && any.MapFaction == realm) { error = null; return any; }
            return null;
        }

        /// <summary>
        /// The boost order (module 0.28.0, Nov 30: run 20261130-2001-C2's big armies broke up on cohesion every 8 to 10 days while they shadowed, waited and marched, when
        /// the game never spends influence on them): buys cohesion for the leader's army with his clan's influence, as a player can on the army screen
        /// (Army.BoostCohesionWithInfluence), at the price the game charges its own lords' armies (ArmyManagementCalculationModel.CalculateTotalInfluenceCost: each
        /// lord's call price, a quarter of it for an army not the player's, scaled by the points; lords of the leader's own clan cost nothing). cohesion: the points to
        /// buy, at most up to 100 (the default). Refused, with what his clan can afford, when it has too little.
        /// </summary>
        private static string BoostOrder(Hero lord, MobileParty lp, AgentChannel.AgentOrder a, bool shadow, bool live, ref string status)
        {
            string name = Names.Hero(lord);
            Army army = lp.Army;
            if (army == null || army.LeaderParty != lp) return name + " leads no army; use gather to form one.";
            int room = (int)Math.Floor(100f - army.Cohesion);
            if (room < 1) return name + "'s army is at full cohesion (" + (int)army.Cohesion + " of 100).";
            int want = room;
            if (a.Settings.TryGetValue("cohesion", out double asked) && !double.IsNaN(asked))
            {
                if (asked < 1) return "boost takes \"cohesion\": the points to buy, 1 to " + room + " (" + name + "'s army is at " + (int)army.Cohesion + " of 100).";
                want = Math.Min(room, (int)Math.Round(asked));
            }
            var model = Campaign.Current.Models.ArmyManagementCalculationModel;
            float influence = lord.Clan?.Influence ?? 0f;
            int cost = model.CalculateTotalInfluenceCost(army, want);
            if (cost > influence)
            {
                // the price grows with the points (rounded up), so start from the share his clan can pay and step down to what it truly can
                int can = (int)Math.Floor(want * influence / Math.Max(1, cost));
                while (can > 0 && model.CalculateTotalInfluenceCost(army, can) > influence) can--;
                return "buying " + want + " cohesion for " + name + "'s army costs " + cost + " influence, and his clan has " + (int)influence
                       + (can > 0 ? "; it can buy " + can + " (" + model.CalculateTotalInfluenceCost(army, can) + " influence)" : "") + ".";
            }
            if (shadow) { status = "checked"; return "valid: " + name + "'s army would buy " + want + " cohesion for " + cost + " influence (shadow mode: not carried out)"; }
            if (!live) return NotYours(lord);
            float before = army.Cohesion;
            army.BoostCohesionWithInfluence(want, cost);
            if (army.Cohesion <= before) return name + "'s clan could not pay the " + cost + " influence; nothing was bought.";
            Diag.Count("army:boosted");
            Diag.Event("order", "boost", new { lord = lord.StringId, cohesion = want, cost, before = Math.Round(before, 1), after = Math.Round(army.Cohesion, 1), influence_left = (int)(lord.Clan?.Influence ?? 0f), source = a.File, poke = a.Poke });
            status = "applied";
            return name + "'s army bought " + want + " cohesion for " + cost + " influence (his clan has " + (int)(lord.Clan?.Influence ?? 0f) + " left): "
                   + Views.CohesionText(army.Cohesion, army.DailyCohesionChange);
        }

        /// <summary>
        /// The army a run's lord leads breaks up, because its order was given up or is over (Dec 30, orders.goes-home; Runner.BreaksUp), before he goes on guard himself: its lords go on guard within
        /// the hour, as those of any army an order of ours led (OutOfArmies). Not one the ruler has called a lord to by hand meanwhile: that is the later word (orders.later-word).
        /// </summary>
        public static void BreakArmy(int toolId)
        {
            HandOrder o = Active.FirstOrDefault(x => x.ToolId == toolId);
            Army army = o?.Party?.Army;
            // not in the middle of its battle, where the game would take each lord out of it, nor from under me when I march in it
            if (army == null || army.LeaderParty != o.Party || o.Party == MobileParty.MainParty || o.Party.MapEvent != null || army.Parties.Contains(MobileParty.MainParty) || PacLink.LookAt(o.Party) || army.Parties.Any(m => m != null && CalledByRuler(m))) return;
            foreach (MobileParty m in army.Parties.Where(m => m != null && m != o.Party)) Marches(m, o.Party, o.Realm, o.Source, o.Poke);
            BreakUp(army);
        }

        private static void BreakUp(Army army)
        {
            try
            {
                Witness.Ours = true;
                DisbandArmyAction.ApplyByObjectiveFinished(army);
            }
            finally { Witness.Ours = false; }
            Diag.Count("army:disbanded");
        }

        private static string ArmyChange(string verb, Hero lord, MobileParty lp, AgentChannel.AgentOrder a, Kingdom realm, string source, bool shadow, bool live, ref string status)
        {
            string name = Names.Hero(lord);
            Army army = lp.Army;
            if (army == null || army.LeaderParty != lp) return name + " leads no army" + (verb == "add" ? "; use gather to form one" : "") + ".";
            if (verb == "disband")
            {
                if (shadow) { status = "checked"; return "valid: " + name + "'s army would break up (shadow mode: not carried out)"; }
                if (!live) return NotYours(lord);
                // an army the ruler has raised under him, or called a lord to, since the words this answers: that is the later word (orders.later-word)
                MobileParty called = army.Parties.FirstOrDefault(m => m != null && CalledSince(m, a) != null);
                if (called != null) return name + "'s army stays together: " + Names.Party(called) + CalledSince(called, a);
                // who is in it, named in the receipt (0.13.8): each goes on guard within the hour (OutOfArmies) unless given an order of his own
                foreach (MobileParty m in army.Parties.Where(m => m != null && m != lp)) Marches(m, lp, realm, source, a.Poke);
                List<string> inIt = army.Parties.Where(p => p != null && p != lp && p.LeaderHero != null).Select(p => Names.Hero(p.LeaderHero) + " [" + p.LeaderHero.StringId + "]").ToList();
                if (!Active.Any(x => x.Party == lp)) Marches(lp, lp, realm, source, a.Poke);
                BreakUp(army);
                status = "applied";
                return name + "'s army breaks up. " + (inIt.Count > 0 ? "Its lords (" + string.Join(", ", inIt) + ") go on guard, each at the nearest holding of yours fit for it, unless given an order of his own; " : "")
                       + name + " " + (Active.Any(x => x.Party == lp) ? "keeps the order he holds" : "goes on guard too, unless given one");
            }
            if (a.Lords.Count == 0) return verb + " needs lords, for example \"lords\": [\"lord_X\"].";
            var ids = new List<string>();
            foreach (string w in a.Lords)
            {
                Hero h = FindLord(realm, w, out string error);
                if (h == null) return error;
                MobileParty p = h.PartyBelongedTo;
                if (p == null || p.LeaderHero != h) return Names.Hero(h) + " is not leading a party right now.";
                ids.Add(p.StringId);
            }
            if (verb == "add")
            {
                List<MobileParty> members = Callable(lp, ids, realm, out List<string> leftOut, out int cost, out List<MobileParty> far);
                if (members.Count == 0 && far.Count == 0) return "none of these lords can come: " + string.Join("; ", leftOut) + ".";
                var notes = new List<string>();
                if (leftOut.Count > 0) notes.Add("cannot come: " + string.Join("; ", leftOut));
                int farCost = CostNow(lp, far);
                if (far.Count > 0)
                    notes.Add("too far to be called yet, so they march to join and are called once close enough (about " + farCost + " influence more, less as they come nearer): "
                              + string.Join(", ", far.Select(m => Names.Hero(m.LeaderHero))));
                float influence = lord.Clan?.Influence ?? 0;
                if (cost > influence) return "calling them costs " + cost + " influence, and " + name + "'s clan has " + (int)influence + ".";
                string who = members.Count > 0 ? string.Join(", ", members.Select(m => Names.Hero(m.LeaderHero))) : "no lord at once";
                if (shadow) { status = "checked"; return "valid: " + name + " would call " + who + " into the army for " + cost + " influence" + Notes(notes) + " (shadow mode: not carried out)"; }
                if (!live) return NotYours(lord);
                foreach (MobileParty m in members)
                {
                    ReleaseHeld(m, "called to " + name + "'s army");
                    try
                    {
                        Witness.Ours = true;   // our call, not the ruler's (JoinedArmy)
                        m.Army = army;   // the game charges the influence and marches them to the leader
                    }
                    finally { Witness.Ours = false; }
                    Marches(m, lp, realm, source, a.Poke, brought: true);
                }
                Diag.Count("army:added", members.Count);
                if (far.Count > 0) SendToJoin(far, lp, new ToolOrder { Poke = a.Poke, Source = source }, realm);
                status = "applied";
                return name + " calls " + who + " into the army for " + cost + " influence" + Notes(notes);
            }
            // release: lords leave the army and decide for themselves again
            var leaving = new List<MobileParty>();
            var stay = new List<string>();
            foreach (string id in ids)
            {
                MobileParty p = FindPartyById(id);
                if (p == null || p.Army != army || p == lp) return Names.Party(p) + " is not in " + name + "'s army.";
                if (CalledSince(p, a) is string later) stay.Add(Names.Hero(p.LeaderHero) + later);
                else leaving.Add(p);
            }
            string but = string.Join("; ", stay);
            if (leaving.Count == 0) return but;
            if (but.Length > 0) but = "; " + but;
            string gone = string.Join(", ", leaving.Select(m => Names.Hero(m.LeaderHero)));
            if (shadow) { status = "checked"; return "valid: " + gone + " would leave " + name + "'s army" + but + " (shadow mode: not carried out)"; }
            if (!live) return NotYours(lord);
            foreach (MobileParty p in leaving) { p.Army = null; InArmies.Remove(p); }   // let go by the agent itself, so not sent on guard
            Diag.Count("army:released", leaving.Count);
            status = "applied";
            return gone + " left " + name + "'s army" + but;
        }

        /// <summary>
        /// The lords who can be called to the leader's army, by the game's own rules, and the influence they cost. Lords
        /// only too far away to be called yet come back in far (they can march to join); the others are left out, each
        /// with why: one lord in a battle no longer stops the whole army (first live test, Oct 9).
        /// </summary>
        private static List<MobileParty> Callable(MobileParty leader, List<string> partyIds, Kingdom realm, out List<string> leftOut, out int cost, out List<MobileParty> far, bool fromOtherArmies = false)
        {
            leftOut = new List<string>();
            far = new List<MobileParty>();
            cost = 0;
            var members = new List<MobileParty>();
            float range = Campaign.Current.Models.ArmyManagementCalculationModel.MaximumDistanceToCallToArmy;
            foreach (string id in partyIds)
            {
                MobileParty m = FindPartyById(id);
                string why = CannotCall(leader, m, realm, range, out bool tooFar, fromOtherArmies);
                if (why != null)
                {
                    if (!tooFar) leftOut.Add(why);
                    else if (!far.Contains(m)) far.Add(m);
                    continue;
                }
                if (members.Contains(m)) continue;
                members.Add(m);
                cost += Campaign.Current.Models.ArmyManagementCalculationModel.CalculatePartyInfluenceCost(leader, m);
            }
            return members;
        }

        /// <summary>Why a lord cannot be called into the leader's army now, or null. tooFar: the only reason is distance, so the lord can march to join.</summary>
        private static string CannotCall(MobileParty leader, MobileParty m, Kingdom realm, float range, out bool tooFar, bool fromOtherArmies = false)
        {
            tooFar = false;
            if (m == null || !m.IsActive || m.LeaderHero == null) return "one of them is not leading a party";
            string n = Names.Hero(m.LeaderHero);
            if (m == leader) return n + " leads the army";
            if (m.MapFaction != realm) return n + " is not of " + Names.Faction(realm);
            if (m.Army != null && m.Army == leader.Army) return n + " is already in this army";
            // the ruler's army (0.13.9) may take a lord out of another lord's army, never that army's own leader
            if (m.Army != null && (!fromOtherArmies || m.Army.LeaderParty == m)) return n + (m.Army.LeaderParty == m ? " leads an army of his own: break it up first (disband)" : " is already in an army");
            if (m.LeaderHero == realm.Leader) return n + " rules the realm and cannot be called into another lord's army";
            if (m.MapEvent != null) return n + " is in a battle";
            if (m.CurrentSettlement?.SiegeEvent != null) return n + " is inside a besieged holding";
            if (m.BesiegedSettlement != null) return n + " is besieging " + Names.Settlement(m.BesiegedSettlement);
            if (m.IsDisbanding) return n + "'s party is breaking up";
            float d = DistanceHelper.GetDistanceBetweenMobilePartyToMobileParty(m, leader, m.NavigationCapability, out _);
            if (d > range)
            {
                tooFar = true;
                return n + " is too far away to be called yet (" + (int)d + ", the game allows " + (int)range + ")";
            }
            return null;
        }

        /// <summary>
        /// Lords too far away to be called into the leader's army yet: each gets a join order (the library's join tool),
        /// marching toward the army until it can be called. Returns their names; the influence is paid when each joins.
        /// </summary>
        private static List<string> SendToJoin(List<MobileParty> far, MobileParty leader, ToolOrder from, Kingdom realm)
        {
            var sent = new List<string>();
            ToolDef def = Library.Get("join");
            if (def == null) { Diag.Alarm("tool_unknown", "The join order is missing from the library, so lords too far away were not sent to join the army."); return sent; }
            foreach (MobileParty m in far)
            {
                Hero h = m?.LeaderHero;
                if (h == null || !m.IsActive) continue;
                var o = new ToolOrder
                {
                    Tool = def.Name, Lord = h.StringId, LordName = Names.Hero(h), Party = m.StringId, Target = leader.StringId, Poke = from.Poke, Source = from.Source,
                    Why = "too far to be called into " + Names.Hero(leader.LeaderHero) + "'s army yet"
                };
                o.Words = h.StringId + " join " + (leader.LeaderHero?.StringId ?? leader.StringId);
                StartTool(h, m, def, o, realm, o.Words);
                sent.Add(Names.Hero(h));
            }
            if (sent.Count > 0) Diag.Count("army:sent to join", sent.Count);
            return sent;
        }

        /// <summary>The influence the far lords would cost if called now; less once they are closer (the game prices distance).</summary>
        private static int CostNow(MobileParty leader, List<MobileParty> far)
            => far.Sum(m => Campaign.Current.Models.ArmyManagementCalculationModel.CalculatePartyInfluenceCost(leader, m));

        /// <summary>
        /// What the ruler's own clan would pay for an order that calls lords to an army (gather, add, join) or buys one cohesion (boost), at the game's prices now, for a front in the lieutenant's hands
        /// (Dec 30, lieutenant.task-never): those who are still too far to be called are counted too, since the same clan pays for them on arrival. 0 when another clan leads the army.
        /// </summary>
        internal static double MyInfluence(Kingdom realm, JObject o)
        {
            string verb = (LieutenantWords.VerbOf(o) ?? "").Trim().ToLowerInvariant();
            MobileParty Of(string word) => LordFor(realm, word)?.PartyBelongedTo;
            MobileParty his = Of((string)o["lord"]), leader = his;
            if (verb == "join")
            {
                MobileParty to = Of(FrontCard.Listed(o["target"]).FirstOrDefault());
                leader = to?.Army?.LeaderParty ?? to;
            }
            if (leader?.LeaderHero == null || leader.LeaderHero.Clan != Clan.PlayerClan) return 0;
            var model = Campaign.Current.Models.ArmyManagementCalculationModel;
            if (verb == "boost")
            {
                if (leader.Army == null || leader.Army.LeaderParty != leader) return 0;
                int room = (int)Math.Floor(100f - leader.Army.Cohesion);
                double want = FrontCard.Number(o["cohesion"] ?? (o["settings"] as JObject)?["cohesion"]) ?? room;
                return room < 1 ? 0 : model.CalculateTotalInfluenceCost(leader.Army, Math.Max(1, Math.Min(room, (int)Math.Round(want))));
            }
            IEnumerable<MobileParty> called = verb == "join" ? new[] { his } : FrontCard.Listed(o["lords"]).Select(Of);
            return called.Where(m => m != null && m != leader && (m.Army == null || m.Army != leader.Army)).Distinct().Sum(m => model.CalculatePartyInfluenceCost(leader, m));
        }

        /// <summary>
        /// A join order's lord, every hour and when its move is made: joins the target's army once the game would let it be
        /// called (paying the leader's clan's influence, like add), keeps marching while it is only too far or busy, and
        /// gives up for good when the army is gone or cannot pay. Returns true when the hold is over (the caller drops it); a lord who could not join is held still and goes on guard (EndMove).
        /// </summary>
        private static bool TryJoin(HandOrder o)
        {
            MobileParty p = o.Party, target = o.Target;
            Kingdom realm = o.Realm;
            if (p == null || !p.IsActive || realm == null) return false;
            Army army = target?.Army;
            if (p.Army != null && p.Army == army) { End(o, "joined " + Names.Party(army.LeaderParty) + "'s army", "joined an army"); Marches(p, army.LeaderParty, realm, o.Source, o.Poke, brought: true); return true; }
            if (target == null || !target.IsActive) return EndMove(o, "the army's leader is gone, so the lord could not join", "join failed", false);
            if (army == null || army.LeaderParty == null)
            {
                // the army may be forming in the same answer: a few hours' grace before it counts as gone
                if (CampaignTime.Now.ToHours - o.Since < 3) return false;
                return EndMove(o, Names.Party(target) + " leads no army" + (o.JoinedSeen ? " any more (it broke up)" : "") + ", so the lord could not join", "join failed", false);
            }
            o.JoinedSeen = true;
            MobileParty leader = army.LeaderParty;
            if (o.Target != leader) { o.Target = leader; Apply(o); }   // follow the army's leader, not a member of it
            float range = Campaign.Current.Models.ArmyManagementCalculationModel.MaximumDistanceToCallToArmy;
            string why = CannotCall(leader, p, realm, range, out bool tooFar);
            if (why != null)
            {
                if (tooFar || p.MapEvent != null || p.CurrentSettlement?.SiegeEvent != null) return false;   // still marching, or busy for now
                return EndMove(o, "it cannot join: " + why, "join failed", false);
            }
            int cost = Campaign.Current.Models.ArmyManagementCalculationModel.CalculatePartyInfluenceCost(leader, p);
            float influence = leader.LeaderHero?.Clan?.Influence ?? 0;
            if (cost > influence)
            {
                return EndMove(o, "joining costs " + cost + " influence and " + Names.Hero(leader.LeaderHero) + "'s clan has " + (int)influence + ", so the lord could not join", "join failed", false);
            }
            End(o, "joined " + Names.Party(leader) + "'s army for " + cost + " influence", "joined an army");
            Marches(p, leader, realm, o.Source, o.Poke, brought: true);
            Witness.Ours = true;
            try { p.Army = army; }   // the game charges the influence and marches the lord to the leader
            finally { Witness.Ours = false; }
            // the game charges nothing for a lord joining the player's army (Army.OnAddPartyInternal); its army screen charges the clan itself, and so does this (0.13.9)
            if (leader == MobileParty.MainParty && cost > 0) ChangeClanInfluenceAction.Apply(Clan.PlayerClan, -cost);
            Diag.Count("army:joined");
            Diag.Event("army", "joined", new { lord = o.Lord?.StringId, leader = leader.LeaderHero?.StringId, cost, influence_before = (int)influence });
            return true;
        }

        private static Army.ArmyTypes ArmyTypeFor(JObject then)
        {
            switch (((string)then?["do"] ?? "").ToLowerInvariant())
            {
                case "besiege": return Army.ArmyTypes.Besieger;
                case "raid": return Army.ArmyTypes.Raider;
                case "defend":
                case "relieve":
                case "garrison": return Army.ArmyTypes.Defender;
                default: return Army.ArmyTypes.Patrolling;
            }
        }

        // ---------- a lord whose army breaks up (Dec 25, orders.over: an order that is over never hands its lord back to the game) ----------

        private sealed class Marching
        {
            public Hero Lord;
            public MobileParty Leader;
            public string LeaderName;
            public Kingdom Realm;
            public string Source;
            public int Poke;
            /// <summary>An order brought him into it by name (a join, a gather, an add), whoever leads it.</summary>
            public bool Brought;
            /// <summary>For one who gave way to his ruler's own order: at the last look that was a raid, or he waited after one with the army the ruler raised (PacLink.Stands).</summary>
            public bool Raided, Waits;
        }

        /// <summary>
        /// The lords who march in an army without an order of their own because an order of ours brought them there: by a join, or called by a gather or an add, noted as they come, whoever leads it (me
        /// too). Every other lord in an army whose leader holds an order of ours counts as one as well (the game calls nobody into such an army), as long as he holds it. Taken off when the agent lets
        /// them go itself (release) or gives them an order.
        /// </summary>
        private static readonly Dictionary<MobileParty, Marching> InArmies = new Dictionary<MobileParty, Marching>();

        // lords who gave way to an order their ruler gave them by hand in Party AI Controls (orders.ruler-first): once it is over, he goes on guard (OutOfArmies). And those the agent let go while they marched in
        // an army whose leader it still orders: not taken down again as long as they are in it
        private static readonly Dictionary<MobileParty, Marching> WithRuler = new Dictionary<MobileParty, Marching>();
        private static readonly Dictionary<MobileParty, Army> LetGo = new Dictionary<MobileParty, Army>();

        private static void ToRuler(MobileParty p, Hero lord, Kingdom realm, string source, int poke)
        {
            if (p != null && lord != null && realm != null && p != MobileParty.MainParty) WithRuler[p] = new Marching { Lord = lord, Realm = realm, Source = source, Poke = poke, Raided = PacLink.Raids(lord) };
        }

        /// <summary>
        /// His ruler has ordered him by hand, or let him go (PacLink.TakenBack): our order ends. When what he was ordered is over he goes on guard, like any lord whose order is over; one called to an
        /// army, once he is out of it (OutOfArmies). One let go is led by the game until he gets another order: that is the ruler's own word (orders.rulers-waiting).
        /// </summary>
        public static void ToHisRuler(MobileParty p, string why, bool letGo)
        {
            HandOrder o = Active.FirstOrDefault(x => x.Party == p);
            if (o == null) return;
            if (p.Army != null && p.Army.LeaderParty != p) Marches(p, p.Army.LeaderParty, o.Realm, o.Source, o.Poke, brought: true);
            else if (!letGo) ToRuler(p, o.Lord, o.Realm, o.Source, o.Poke);
            End(o, why, "taken back");
            Active.Remove(o);
            Changed();
            FrontTalk.Mine(o.Lord?.StringId, why);   // Dec 30: a lord of a front in my lieutenant's hands whom I order or let go myself leaves it
        }

        /// <summary>A talk with a lord is over: what the ruler told him holds from now on, not from the next hour.</summary>
        public static void AfterTalk()
        {
            PacLink.LookAtAll();
            foreach (KeyValuePair<MobileParty, Marching> kv in WithRuler.ToList())
            {
                bool raided = kv.Value.Raided, waits = kv.Value.Waits;
                if (HowHeStands(kv.Value, ref raided, ref waits) == PacRules.ByRuler.LetGo) WithRuler.Remove(kv.Key);
                else kv.Value.Raided |= raided;
            }
        }

        /// <summary>Does his ruler's own order go on, is it over, or was he let go (PacLink.Stands)? Another realm's lords are never let go so: that talk is the player's.</summary>
        private static PacRules.ByRuler HowHeStands(Marching m, ref bool raided, ref bool waits)
        {
            bool order = RulersOrder(m.Lord, m.Realm) != null;
            return Lieutenant.IsRealm(m.Realm.StringId) ? PacLink.Stands(m.Lord, order, ref raided, ref waits) : order ? PacRules.ByRuler.Order : PacRules.ByRuler.Over;
        }

        /// <summary>Is he still the realm's to order: alive, free, and leading this very party in it?</summary>
        private static bool StillLeads(MobileParty p, Marching m) => p.IsActive && p.LeaderHero == m.Lord && m.Lord.IsAlive && !m.Lord.IsPrisoner && p.MapFaction == m.Realm && p != MobileParty.MainParty;

        private static void Marches(MobileParty p, MobileParty leader, Kingdom realm, string source, int poke, bool brought = false)
        {
            if (p?.LeaderHero == null || leader == null || realm == null || p == MobileParty.MainParty) return;
            brought |= InArmies.TryGetValue(p, out Marching was) && was.Leader == leader && was.Brought;
            InArmies[p] = new Marching { Lord = p.LeaderHero, Leader = leader, LeaderName = Names.Party(leader), Realm = realm, Source = source, Poke = poke, Brought = brought };
        }

        /// <summary>
        /// Every in-game hour, after the orders' own look: a lord who marched in an army an order of ours brought him into, and marches in none now, goes on guard (Runner.OutOfArmy), whether the
        /// army broke up, its leader was taken, or the game dropped him. Not one who holds an order meanwhile, is a prisoner, or no longer leads his party in the realm.
        /// </summary>
        private static void OutOfArmies()
        {
            try
            {
                var held = new HashSet<MobileParty>(Active.Where(o => o.Party != null).Select(o => o.Party));
                var gone = new List<KeyValuePair<MobileParty, Marching>>();
                foreach (KeyValuePair<MobileParty, Marching> kv in InArmies.ToList())
                {
                    MobileParty p = kv.Key;
                    Marching m = kv.Value;
                    if (held.Contains(p)) { InArmies.Remove(p); continue; }   // the agent gave him an order: that is his now
                    if (p.IsActive && p.Army != null) continue;
                    InArmies.Remove(p);
                    // not one whom the ruler has given an order by hand meanwhile, nor one the agent doesn't command
                    if (!StillLeads(p, m) || !ObeysAgent(m.Lord)) continue;
                    if (RulersOrder(m.Lord, m.Realm) == null) gone.Add(kv);
                    else ToRuler(p, m.Lord, m.Realm, m.Source, m.Poke);
                }
                // the ruler's own order to him is over: nothing leads him there now, nor an army, nor an order of ours
                var alone = new List<ToolOrder>();
                foreach (KeyValuePair<MobileParty, Marching> kv in WithRuler.ToList())
                {
                    MobileParty p = kv.Key;
                    Marching m = kv.Value;
                    if (held.Contains(p) || !StillLeads(p, m) || !ObeysAgent(m.Lord)) { WithRuler.Remove(p); continue; }
                    if (p.Army != null && p.Army.LeaderParty != p)
                    {
                        WithRuler.Remove(p);
                        Marches(p, p.Army.LeaderParty, m.Realm, m.Source, m.Poke, brought: true);
                        continue;
                    }
                    // one who leads an army himself is no different: when his ruler's order is over he goes on guard with it (until Dec 25 he was dropped here, and the game's AI got him)
                    PacRules.ByRuler stands = HowHeStands(m, ref m.Raided, ref m.Waits);
                    if (stands == PacRules.ByRuler.Order || stands == PacRules.ByRuler.Raid || stands == PacRules.ByRuler.Waits) continue;
                    WithRuler.Remove(p);
                    if (stands == PacRules.ByRuler.LetGo) continue;   // "Act as you see fit": the game's, until he gets another order
                    alone.Add(new ToolOrder { Lord = m.Lord.StringId, LordName = Names.Hero(m.Lord), Party = p.StringId, Realm = m.Realm.StringId, Source = m.Source, Poke = m.Poke });
                }
                foreach (var realm in alone.GroupBy(o => o.Realm))
                {
                    List<ToolOrder> lords = realm.ToList();
                    Diag.Count("order:the ruler's own over, on guard", lords.Count);
                    foreach (ToolOrder l in lords) FreeLords.OnGuardNext(l.Party, CampaignTime.Now.ToHours);
                    Background.PostFirst("the ruler's own order over", () => Runner.RulersOver(lords));
                }
                foreach (KeyValuePair<MobileParty, Army> kv in LetGo.ToList()) if (kv.Key.Army != kv.Value) LetGo.Remove(kv.Key);
                foreach (HandOrder o in Active)
                {
                    Army army = o.ToolId > 0 ? o.Party?.Army : null;
                    if (army == null || army.LeaderParty != o.Party) continue;
                    foreach (MobileParty p in army.Parties) if (p != null && p != o.Party && !held.Contains(p) && !(LetGo.TryGetValue(p, out Army of) && of == army)) Marches(p, o.Party, o.Realm, o.Source, o.Poke);
                }
                // an army the game leads now, its leader freed by the agent: those no order of ours brought into it by name go on with him
                foreach (KeyValuePair<MobileParty, Marching> kv in InArmies.ToList())
                    if (!kv.Value.Brought && kv.Value.Leader != MobileParty.MainParty && !held.Contains(kv.Value.Leader)) InArmies.Remove(kv.Key);
                foreach (var army in gone.GroupBy(kv => new { kv.Value.LeaderName, kv.Value.Realm }))
                {
                    List<ToolOrder> lords = army.Select(kv => new ToolOrder { Lord = kv.Value.Lord.StringId, LordName = Names.Hero(kv.Value.Lord), Party = kv.Key.StringId, Realm = kv.Value.Realm.StringId, Source = kv.Value.Source, Poke = kv.Value.Poke }).ToList();
                    string of = army.Key.LeaderName;
                    Diag.Count("army:lords out of it, on guard", lords.Count);
                    Diag.Event("army", "lords out of it", new { leader = of, realm = army.Key.Realm.StringId, lords = lords.Select(l => l.Lord).ToList() });
                    foreach (ToolOrder l in lords) FreeLords.OnGuardNext(l.Party, CampaignTime.Now.ToHours);
                    Background.PostFirst("lords out of an army", () => Runner.OutOfArmy(of, lords));
                }
            }
            catch (Exception e) { Diag.Error("looking for lords out of an army", e); }
        }

        /// <summary>At a load (CarryOn): the lords who marched so at the save.</summary>
        internal static void TakeMarching(JObject row)
        {
            MobileParty p = PartyById((string)row["party"]), leader = PartyById((string)row["leader"]);
            Kingdom realm = Bridge.SeatOf((string)row["realm"]);
            if ((bool?)row["to_ruler"] == true)
            {
                if (p?.LeaderHero == null || p.LeaderHero.StringId != (string)row["lord"]) return;
                ToRuler(p, p.LeaderHero, realm, (string)row["source"] ?? "agent", (int?)row["poke"] ?? -1);
                if (!WithRuler.TryGetValue(p, out Marching m)) return;
                m.Raided |= (bool?)row["raided"] ?? false;
                m.Waits = (bool?)row["waits"] ?? false;
                return;
            }
            if (p?.Army == null || leader == null || p.Army.LeaderParty != leader || realm == null || p.LeaderHero?.StringId != (string)row["lord"]) return;
            Marches(p, leader, realm, (string)row["source"] ?? "agent", (int?)row["poke"] ?? -1, (bool?)row["brought"] ?? false);
        }

        /// <summary>A lord we hold who is called into an army: the hold ends, so the game can march him to it.</summary>
        private static void ReleaseHeld(MobileParty p, string why)
        {
            HandOrder held = Active.FirstOrDefault(x => x.Party == p);
            if (held == null) return;
            End(held, why, "called to an army");
            Active.Remove(held);
            Changed();
        }

        // ---------- plain orders: the one-step verbs (vassal orders) ----------

        private static bool Split(List<string> args, out string lordWords, out string verb, out string targetWords)
        {
            lordWords = verb = targetWords = null;
            if (args == null || args.Count < 2) return false;
            int vi = args.FindIndex(a => Verbs.Contains(a.ToLowerInvariant()));
            if (vi <= 0) return false;
            lordWords = string.Join(" ", args.Take(vi));
            verb = args[vi].ToLowerInvariant();
            targetWords = string.Join(" ", args.Skip(vi + 1)).Trim();
            return true;
        }

        /// <summary>Checks a lord, a verb and a target, and returns the order ready to start (or null and why not).</summary>
        private static HandOrder Prepare(Hero lord, string verb, string targetWords, Kingdom realm, out string error)
        {
            error = null;
            verb = (verb ?? "").Trim().ToLowerInvariant();
            if (!Verbs.Contains(verb)) { error = "'" + verb + "' is not an order. Orders: " + string.Join(", ", Verbs) + ", free."; return null; }
            MobileParty party = lord.PartyBelongedTo;
            if (party == null || party.LeaderHero != lord || !party.IsActive) { error = Names.Hero(lord) + " is not leading a party right now."; return null; }
            if (party.AttachedTo != null && party.Army?.LeaderParty != party)
            {
                error = Names.Hero(lord) + " marches in " + Names.Party(party.Army?.LeaderParty) + "'s army. Order the army's leader instead.";
                return null;
            }
            if (party.Army != null && party.Army.LeaderParty != null && party.Army.LeaderParty != party)
            {
                error = CalledToArmy(Names.Hero(lord), party) + ".";
                return null;
            }
            var o = new HandOrder { Party = party, Lord = lord, Realm = realm, Verb = verb, Since = CampaignTime.Now.ToHours };
            targetWords = (targetWords ?? "").Trim();
            if (verb == "hold") return o;
            if (targetWords.Length == 0) { error = "Which " + (verb == "engage" ? "lord" : "place") + "?\n" + VassalUsage; return null; }
            if (verb == "engage")
            {
                o.Target = FindParty(targetWords, out error);
                if (o.Target == null) return null;
                if (!FactionManager.IsAtWarAgainstFaction(o.Target.MapFaction, realm)) { error = Names.Party(o.Target) + " is not at war with " + Names.Faction(realm) + "."; return null; }
                return o;
            }
            o.Place = FindSettlement(targetWords, out error);
            if (o.Place == null) return null;
            error = Refused(verb, o.Place, realm);
            if (error == null && verb == "recruit") o.Verb = "tour";   // since 0.9.2 a recruit order tours from its place (RecruitTour)
            return error == null ? o : null;
        }

        private static void Start(HandOrder o, string words)
        {
            o.Id = ++_nextId;
            object before = State(o.Party, null);
            ReplaceHeld(o.Party, o.Id);
            LordTours.Drop(o.Party);
            Apply(o);
            bool took = OnCourse(o);
            Active.Add(o);
            AfterRelease.RemoveAll(r => r.Party == o.Party);
            Changed();
            try { PacLink.OnOrderStarted(o.Id, o.Lord, o.Party, o.Source, o.Realm, o.Verb, o.Place?.StringId, o.Target?.StringId); }   // not the lieutenant's: a mirror of its order left on him goes
            catch (Exception e) { Diag.Error("taking an order off Party AI Controls", e); }
            o.LastProgressAt = CampaignTime.Now.ToHours;
            o.BestDistance = Distance(o) ?? float.MaxValue;
            string text = Describe(o);
            Diag.Count("order:issued");
            Diag.Count("order source:" + o.Source);
            Note(o, "issued", text, new { words, before, after = State(o.Party, o), took });
            if (OnScreen(o)) Say("Order: " + text + ".", Colors.Cyan);
            if (!took)
            {
                Diag.Count("order:not taken");
                Diag.Alarm("order_not_taken", "The game did not take the order \"" + text + "\": right after it, " + Names.Hero(o.Lord) + " is " + Doing(o.Party) + ".",
                           false, new { id = o.Id });
            }
        }

        // ---------- every in-game hour ----------

        /// <summary>
        /// Dec 16 (module 0.31.2): the lords the player has just switched away from (the player switch mod, which fires the game's
        /// player-character-changed event), whose orders steer them again on the next frame, after the switch mod has handed the party back to its own AI.
        /// </summary>
        private static readonly List<MobileParty> SwitchedAway = new List<MobileParty>();
        public static bool SwitchDue => SwitchedAway.Count > 0;

        /// <summary>Game's thread, at the game's player-character-changed event: notes the lord the player left, if an order of ours holds him.</summary>
        public static void PlayerSwitched(Hero oldPlayer, Hero newPlayer)
        {
            MobileParty p = oldPlayer?.PartyBelongedTo;
            bool held = p != null && p.LeaderHero == oldPlayer && Active.Any(o => o.Party == p);
            if (held) SwitchedAway.Add(p);
            int waiting = Active.Count(o => o.Party != null && o.Party == newPlayer?.PartyBelongedTo);
            Diag.Event("order", "player switched", new { from = oldPlayer?.StringId, to = newPlayer?.StringId, left_held = held, now_waiting = waiting });
            if (waiting > 0) Log.Line("the player plays " + Names.Hero(newPlayer) + " now: his " + (waiting == 1 ? "order waits" : waiting + " orders wait") + " until the player switches away");
        }

        /// <summary>The frame after a switch: each order whose lord the player has just left steers him again at once (its move, his AI off).</summary>
        public static void ResumeSwitched()
        {
            List<MobileParty> left = SwitchedAway.ToList();
            SwitchedAway.Clear();
            foreach (MobileParty p in left)
                foreach (HandOrder o in Active.Where(x => x.Party == p).ToList())
                {
                    if (p == MobileParty.MainParty || !p.IsActive || p.MapEvent != null) continue;
                    // module 0.31.4 (Dec 16, my A game, 19:10:59): the move kept from before the switch may be gone with the battle the player just fought
                    // (Oryon's bridge guard was put back on "attacks Dûlmash's party", destroyed by him 25 s before; six seconds later the game's own
                    // speed reckoning for the map's name plates read that party's realm, null, and stopped on it): such a lord holds and his order decides
                    // at its next look, as the hourly look does for any move that can no longer be made
                    bool gone = !Possible(o);
                    if (gone) o.Verb = "hold";
                    Apply(o);
                    Diag.Event("order", "resumed after switch", new { id = o.Id, lord = o.Lord?.StringId, made = Describe(o), move_gone = gone });
                    Log.Line("order #" + o.Id + " [" + o.Source + "] goes on now the player has left " + Names.Hero(o.Lord) + ": " + Describe(o));
                }
        }

        public static void Hourly()
        {
            double now = CampaignTime.Now.ToHours;
            bool changed = false;
            PacLink.LookAtAll();   // first: an order given again below would turn a lord from what his ruler has ordered by hand
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                HandOrder o = Active[i];
                string end, key;
                try { end = o.ToolId > 0 ? LordGone(o, out key) : EndReason(o, now, out key); }
                catch (Exception e)
                {
                    end = "it could not be checked (" + e.Message + ")";
                    key = "could not be checked";
                    Diag.Error("checking an order", e);
                }
                if (end != null)
                {
                    End(o, end, key);
                    Active.RemoveAt(i);
                    changed = true;
                    continue;
                }
                MobileParty p = o.Party;
                float? d = Distance(o);
                Diag.Event("order", "hour", new { id = o.Id, lord = o.Lord?.StringId, tool = o.Tool, verb = o.Verb, arrived = o.Arrived, reissued = o.Reissued, state = State(p, o) });
                if (p == MobileParty.MainParty)
                {
                    // Dec 16 (module 0.31.2): the player has switched into this lord (the player switch mod): his order waits, keeping its
                    // place and its clocks, and never steers the player's party; it goes on the frame after the player switches away (ResumeSwitched)
                    if (d.HasValue) StandClocks(o, d.Value, now);
                    continue;
                }
                if (o.Verb == "join" && TryJoin(o))
                {
                    Active.RemoveAt(i);
                    changed = true;
                    continue;
                }
                if (p.MapEvent != null || (p.BesiegedSettlement != null && o.Verb != "besiege"))
                {
                    // busy fighting; look again next hour. Dec 7 (KNOWN-FAULTS 27): the stuck check's clocks move on with him, so his first hour out of a long battle is no "stuck"
                    if (d.HasValue) StandClocks(o, d.Value, now);
                    continue;
                }
                if (o.Verb == "supply")
                {
                    // the supply order (0.13.19): buys at a market on the way when he carries too little, then hands the food over
                    string supplyEnd = Supply.Step(o, now, out string supplyKey, out bool movedOn);
                    if (supplyEnd != null && o.Step && o.ToolId > 0)
                    {
                        // a step of a longer tool (0.17.4: defend's feed and brace): the food run is over, the tool goes on by its own rules
                        StepDone(o, supplyEnd, supplyKey, now);
                        changed = true;
                        continue;
                    }
                    if (supplyEnd != null)
                    {
                        if (EndMove(o, supplyEnd, supplyKey, Supply.Reached(supplyKey))) Active.RemoveAt(i);
                        changed = true;
                        continue;
                    }
                    if (movedOn)
                    {
                        o.Arrived = false;
                        o.ArrivedAt = -1;
                        o.ReissueTimes.Clear();
                        o.StuckAlarmed = o.FightAlarmed = false;
                        Apply(o);
                        o.BestDistance = Distance(o) ?? float.MaxValue;
                        o.LastProgressAt = now;
                        Note(o, "next stop", Describe(o), quiet: true);
                        changed = true;
                        continue;
                    }
                }
                if (o.Verb == "buy" && o.ToolId > 0)
                {
                    // the food rule's trip (0.25.0, item 1): at the market's gate he buys, as the supply order does; a market that no longer sells food ends the trip
                    if (At(p, o.Place) || !Supply.SellsFood(p, o.Place))
                    {
                        int bought = At(p, o.Place) ? Supply.BuyOwn(p, o.Place) : 0;
                        FoodTripDone(o, bought, bought > 0 ? "bought " + bought + " food at " + Names.Settlement(o.Place) : At(p, o.Place) ? "bought no food at " + Names.Settlement(o.Place) : Names.Settlement(o.Place) + " no longer sells food", now);
                        changed = true;
                        continue;
                    }
                }
                if (o.Verb == "tour")
                {
                    // a recruit order (0.9.2): it takes what it may where it stands, ends when done, else rides on to the next place
                    string tourEnd = RecruitTour.Step(o, now, out string tourKey, out bool movedOn);
                    if (tourEnd != null)
                    {
                        // every end of a tour is a recruit order done as far as it can be: ranks full, nothing left, or no money for more
                        if (EndMove(o, tourEnd, tourKey, true)) Active.RemoveAt(i);
                        changed = true;
                        continue;
                    }
                    if (movedOn)
                    {
                        o.Arrived = false;
                        o.ArrivedAt = -1;
                        o.ReissueTimes.Clear();
                        o.StuckAlarmed = o.FightAlarmed = false;
                        Apply(o);
                        o.BestDistance = Distance(o) ?? float.MaxValue;
                        o.LastProgressAt = now;
                        Note(o, "next stop", Describe(o) + " (" + (100 * p.Party.NumberOfAllMembers / Math.Max(1, p.Party.PartySizeLimit)) + "% of its ranks)", quiet: true);
                        changed = true;
                        continue;
                    }
                }
                if (o.ToolId > 0 && !Possible(o))
                {
                    // the move cannot be made any more (its target is gone); the lord holds and the tool decides next hour
                    if (o.Verb != "hold") { o.Verb = "hold"; Apply(o); }
                    continue;
                }
                if ((o.Verb == "garrison" || o.Verb == "goto" || o.Verb == "recruit" || o.Verb == "enter" || o.Verb == "tour" || o.Verb == "sell" || o.Verb == "supply") && AtOrEdge(p, o.Place))
                {
                    if (o.Verb == "recruit") RecruitTour.SweepAt(o, now);   // a refill stop buys the same way as a tour (0.9.2)
                    if (!o.Arrived)
                    {
                        o.Arrived = true;
                        o.ArrivedAt = now;
                        Diag.Count("order:arrived");
                        if (o.ToolId > 0) Diag.Event("order", "arrived", new { id = o.Id, tool = o.Tool, lord = o.Lord?.StringId, place = o.Place?.StringId });
                        else
                        {
                            Note(o, "arrived", Names.Hero(o.Lord) + " reached " + Names.Settlement(o.Place), new { hours_taken = Math.Round(now - o.Since, 1) });
                            if (OnScreen(o)) Say(Names.Hero(o.Lord) + " reached " + Names.Settlement(o.Place) + ".", Colors.Cyan);
                        }
                    }
                    Hold(p);
                    continue;
                }
                if (o.Verb == "post" && p.Position.ToVec2().Distance(new Vec2(o.X, o.Y)) < 1.5f)
                {
                    // on its post: it stands there, watching
                    if (!o.Arrived)
                    {
                        o.Arrived = true;
                        o.ArrivedAt = now;
                        Diag.Count("order:arrived");
                        Diag.Event("order", "arrived", new { id = o.Id, tool = o.Tool, lord = o.Lord?.StringId, post = Spots.Id(o.X, o.Y) });
                    }
                    if (p.DefaultBehavior != AiBehavior.Hold) Hold(p);
                    continue;
                }
                if (o.Verb == "patrol" && o.Radius > 0f && o.HasPoint && p.Position.ToVec2().Distance(new Vec2(o.X, o.Y)) < 1.5f)
                {
                    // a patrol kept within its radius reached this point: on to the next
                    NextPatrolPoint(o, MobileParty.NavigationType.Default);
                    Apply(o);
                    continue;
                }
                Progress(o, d, now);
                bool onCourse = OnCourse(o);
                if (!onCourse && OrderRules.TakesArmyMove(o.Verb, p.Army != null && p.Army.LeaderParty == p))
                {
                    // Dec 7 (KNOWN-FAULTS 8): a lord who leads an army and holds takes the army's own move (the game's army logic gathers its parties round
                    // its leader); his order's rules still give him a new move when they call for one
                    Diag.Count("order:army's own move taken");
                    continue;
                }
                if (!onCourse)
                {
                    string was = Doing(p);
                    o.Reissued++;
                    Diag.Count("order:reissued");
                    o.ReissueTimes.Add(now);
                    o.ReissueTimes.RemoveAll(t => now - t > StuckHours);
                    Apply(o);
                    LastCulprit.TryGetValue(p.StringId, out string who);
                    Note(o, "reissued", "the game had " + Names.Hero(o.Lord) + " " + was + "; order given again (" + o.Reissued + ")" + (who != null ? "; last changed by " + who : ""),
                         new { was, who, took = OnCourse(o) }, quiet: o.ToolId > 0);
                    if (OrderRules.FightAlarmDue(o.ReissueTimes.Count, o.FightAlarmed, o.FightAlarmAt, now))
                    {
                        o.FightAlarmed = true;
                        o.FightAlarmAt = now;
                        Diag.Count("order:fought");
                        Diag.Alarm("order_fought", "Something keeps turning " + Names.Hero(o.Lord) + " from the order (\"" + Describe(o) + "\"): given again "
                                                   + o.ReissueTimes.Count + " times in " + StuckHours + " in-game hours" + (who != null ? "; last changed by " + who : "") + ".",
                                   false, new { id = o.Id });
                    }
                }
                else Hold(p);
            }
            CheckReleased(now);
            OutOfArmies();
            if (changed) Changed();
            try { PacLink.Hourly(); }
            catch (Exception e) { Diag.Error("the lieutenant's orders in Party AI Controls", e); }
        }

        private static void Hold(MobileParty p)
        {
            if (p == MobileParty.MainParty || p.Ai.DoNotMakeNewDecisions) return;
            p.Ai.SetDoNotMakeNewDecisions(true);
            Toggled.Add(p);
        }

        /// <summary>
        /// Game's thread, right after Party AI Controls' hourly look at a party switched the game's AI back on for it (it does
        /// so for any lord it does not manage that stands still with the AI off): if one of our orders holds that lord,
        /// switch it off again before the game's own hourly decision can change the lord's plan. Not marked as our switch,
        /// since to the lord watch nothing changed.
        /// </summary>
        public static void KeepHeld(MobileParty p)
        {
            if (p == null || p == MobileParty.MainParty || p.Ai.DoNotMakeNewDecisions || !Active.Any(o => o.Party == p)) return;
            p.Ai.SetDoNotMakeNewDecisions(true);
            Diag.Count("order:kept held against Party AI Controls");
        }

        /// <summary>Has one of those events come since the last tick after which Party AI Controls takes an order off by itself (Stirred)?</summary>
        public static bool KeepDue { get; private set; }

        /// <summary>
        /// A party is gone, a lord has joined an army or a holding has changed hands: Party AI Controls then takes the order it shows for a lord off, if it was about that, and switches the game's AI on for
        /// him, before or after we hear of the event. On the next tick our lords are looked at (KeepOurs), or the game would lead such a lord until the hour's look.
        /// </summary>
        public static void Stirred() { if (Active.Count > 0) KeepDue = true; }

        /// <summary>
        /// The lords our orders hold whom the game's AI has been switched on for, or who are in an army: his ruler's by now, if he has called him or given him an order by hand (PacLink.LookAt); else his
        /// AI goes off again, and he stays on the move he had.
        /// </summary>
        public static void KeepOurs()
        {
            KeepDue = false;
            foreach (HandOrder o in Active.ToList())
            {
                MobileParty p = o.Party;
                if (p == null || !p.IsActive || p == MobileParty.MainParty || (p.Ai.DoNotMakeNewDecisions && p.Army == null)) continue;
                if (!PacLink.LookAt(p)) KeepHeld(p);
            }
        }

        /// <summary>
        /// Is he getting closer? No progress for 6 in-game hours, away from his target and out of battle, is an alarm. Since 0.11.3
        /// (run C1: 451 of 470 such alarms were lords on the move) "no progress" also needs him to have stood still: roads bend
        /// (a quarter of the recruit trips' legs ran 1.4 times the straight line), so a lord walking the road round a hill is not
        /// stuck; and a besieger at his siege camp, or a lord standing near his place, has arrived.
        /// </summary>
        private static void Progress(HandOrder o, float? d, double now)
        {
            if (!d.HasValue || o.Arrived || o.Verb == "hold" || o.Verb == "wait" || o.Verb == "patrol" || o.Verb == "follow" || o.Verb == "join" || o.Verb == "shadow") return;
            MobileParty p = o.Party;
            if (o.Verb == "besiege" && p.BesiegedSettlement == o.Place) return;
            if (o.Verb == "near" && d.Value < 12f) return;
            Vec2 at = p.Position.ToVec2();
            // Dec 7 (KNOWN-FAULTS 27, 58): the clocks stand while he sits inside a holding under siege, or is bound into one (Thálfi at Felegoth, 1.5 minutes after
            // its siege began: no way in while it lasts); the battle hours are stood in the hourly loop
            bool insideBesieged = p.CurrentSettlement != null && p.CurrentSettlement.IsUnderSiege;
            bool boundIntoBesieged = o.Place != null && o.Place.IsUnderSiege && Enters(o.Verb);
            bool stand = OrderRules.ClocksStand(false, false, insideBesieged, boundIntoBesieged);
            if (stand) Diag.Count("order:stuck clock stood, siege");
            bool stuck = OrderRules.StuckHour(d.Value, at.x, at.y, stand, now, ref o.BestDistance, ref o.LastProgressAt,
                                              ref o.HasLastSpot, ref o.LastSpotX, ref o.LastSpotY, ref o.LastMovedAt, ref o.StuckAlarmed);
            if (stuck)
            {
                Diag.Count("order:stuck");
                Diag.Alarm("order_stuck", Names.Hero(o.Lord) + " has not got any closer to " + TargetName(o) + " for " + StuckHours + " in-game hours (" + Doing(o.Party) + ", "
                                          + Text.D(d.Value) + " away). The lord may be stuck on the map.", false, new { id = o.Id, distance = Math.Round(d.Value, 1) });
            }
        }

        /// <summary>The stuck check's clocks start again from this hour (Dec 7, KNOWN-FAULTS 27: the hours of a battle or a siege are no hours of getting nowhere).</summary>
        private static void StandClocks(HandOrder o, float d, double now)
        {
            Vec2 at = o.Party.Position.ToVec2();
            OrderRules.StuckHour(d, at.x, at.y, true, now, ref o.BestDistance, ref o.LastProgressAt, ref o.HasLastSpot, ref o.LastSpotX, ref o.LastSpotY, ref o.LastMovedAt, ref o.StuckAlarmed);
        }

        /// <summary>Does this move end inside its holding (the moves a siege of that holding keeps out)?</summary>
        private static bool Enters(string verb)
            => verb == "goto" || verb == "garrison" || verb == "enter" || verb == "recruit" || verb == "sell" || verb == "supply" || verb == "buy" || verb == "tour" || verb == "defend";

        /// <summary>
        /// At his holding, or for a village standing at its edge (Dec 7, KNOWN-FAULTS 45: a looted village cannot be entered, so the game leaves a lord standing 1 from its
        /// gate, and "goes to Rad-snar" was given again every hour; 169 of the doctrine run's 174 such re-gives were at looted villages).
        /// </summary>
        internal static bool AtOrEdge(MobileParty p, Settlement s)
            => At(p, s) || (s != null && p != null && p.MapEvent == null
                            && OrderRules.AtVillageEdge(s.IsVillage, p.CurrentSettlement != null, p.Position.ToVec2().Distance(s.GatePosition.ToVec2())));

        /// <summary>The first three in-game hours after a release: is he deciding for himself again?</summary>
        private static void CheckReleased(double now)
        {
            for (int i = AfterRelease.Count - 1; i >= 0; i--)
            {
                Released r = AfterRelease[i];
                MobileParty p = r.Party;
                r.Checks++;
                if (p == null || !p.IsActive || p.LeaderHero != r.Lord) { AfterRelease.RemoveAt(i); continue; }
                bool off = p.Ai.DoNotMakeNewDecisions;
                string pac = off ? PacReader.OrderOf(r.Lord) : null;
                // TFAOMFixes' recruiting trip takes a lord below half his ranks the hour after our order ends (0.11.3, LordTours)
                Settlement tour = off && pac == null ? LordTours.TargetOf(p) : null;
                Diag.Lord(Text.When(now) + "  " + Names.Hero(r.Lord) + " [" + r.Lord.StringId + "], " + Math.Round(now - r.At) + " h after release: " + Doing(p)
                          + (off ? (pac != null ? "; held by Party AI Controls (" + pac + ")" : tour != null ? "; on TFAOMFixes' recruiting trip (to " + Names.Settlement(tour) + ")"
                                                : "; the game's AI is STILL switched off for this lord") : "; deciding for themselves") + ".");
                Diag.Event("order", "after release", new { lord = r.Lord.StringId, hours = Math.Round(now - r.At, 1), doing = Doing(p), ai_off = off, held_by_pac = pac, recruiting_trip = tour?.StringId });
                if (off && pac == null && tour == null && !Active.Any(x => x.Party == p))
                {
                    Diag.Count("order:held after release");
                    Diag.Alarm("held_after_release", Names.Hero(r.Lord) + " was released " + Math.Round(now - r.At) + " in-game hours ago, but the game's AI is still switched off, "
                                                     + "so this lord will never decide anything alone. agents.release " + FirstWord(Names.Hero(r.Lord)) + " frees them again.", true,
                               new { lord = r.Lord.StringId });
                    AfterRelease.RemoveAt(i);
                    continue;
                }
                if (r.Checks >= 3) AfterRelease.RemoveAt(i);
            }
        }

        // ---------- saves and loads ----------

        public static void HandBackForSave()
        {
            HandedBack.Clear();
            _handBackClean = true;
            // the lieutenant's orders shown in Party AI Controls never reach a save either (PacLink)
            PacLink.StripForSave();
            foreach (HandOrder o in Active)
            {
                try
                {
                    if (o.Party == null || !o.Party.IsActive) continue;
                    o.Party.Ai.SetDoNotMakeNewDecisions(false);
                    Toggled.Add(o.Party);
                    HandedBack.Add(o.Lord?.StringId);
                    if (o.Party.Ai.DoNotMakeNewDecisions)
                    {
                        _handBackClean = false;
                        Diag.Alarm("save_unclean", Names.Hero(o.Lord) + " could not be handed back to the game before the save; this save may hold the lord with the game's AI switched off.", true);
                    }
                }
                catch (Exception e)
                {
                    _handBackClean = false;
                    Diag.Error("handing a lord back before a save", e);
                    Diag.Alarm("save_unclean", "A lord could not be handed back to the game before the save (" + e.Message + "); this save may hold that lord frozen.", true);
                }
            }
        }

        /// <summary>After a save: every lord we hold taken back. gone: the campaign ended with the save ("save and exit"), so there is no one to take back; hours: the save's own.</summary>
        public static void TakeBackAfterSave(bool saved, string name, bool gone, double? hours)
        {
            if (!gone) PacLink.RestoreAfterSave();
            int taken = 0;
            if (!gone) foreach (HandOrder o in Active)
            {
                try
                {
                    if (o.Party == null || !o.Party.IsActive) continue;
                    o.Party.Ai.SetDoNotMakeNewDecisions(true);
                    Toggled.Add(o.Party);
                    if (o.Party.Ai.DoNotMakeNewDecisions) taken++;
                }
                catch (Exception e) { Diag.Error("taking a lord back after a save", e); }
            }
            Diag.Count("save:count");
            Diag.Count("save:handed back", HandedBack.Count);
            if (!_handBackClean) Diag.Count("save:failures");
            var lords = HandedBack.ToList();
            bool clean = _handBackClean;
            Diag.Event("save", saved ? "saved" : "save failed", new { name, handed_back = lords, all_free_while_saving = clean, taken_back = taken, campaign_left = gone });
            if (lords.Count > 0)
            {
                Log.Line("save" + (saved ? "" : " (failed)") + " '" + name + "': " + lords.Count + " ordered lords were handed back to the game for the save"
                         + (clean ? ", each checked free," : ", NOT ALL FREE,") + (gone ? " and the campaign was left with it" : " and " + taken + " taken back after"));
                var rec = new { Type = "handback", Wall = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), Hours = hours, Save = name, Saved = saved, Lords = lords, Clean = clean };
                Background.Post("save record", () => Brain.WriteData("handbacks.jsonl", rec));
            }
            HandedBack.Clear();
        }

        /// <summary>
        /// At load: every party in the game whose AI is switched off, realm by realm (quests and Party AI Controls do
        /// this too, so the list says who), and a check of the lords we handed back at earlier saves.
        /// </summary>
        public static string FrozenAtLoad()
        {
            int total = 0;
            var byRealm = new Dictionary<string, int>();
            var lords = new List<string>();
            foreach (MobileParty p in MobileParty.All)
            {
                if (p == null || !p.IsActive || p.Ai == null || !p.Ai.DoNotMakeNewDecisions) continue;
                total++;
                string realm = p.MapFaction != null ? Names.Faction(p.MapFaction) : "no realm";
                byRealm.TryGetValue(realm, out int n);
                byRealm[realm] = n + 1;
                if (p.LeaderHero != null && lords.Count < 25) lords.Add(Names.Hero(p.LeaderHero) + " (" + realm + ")");
            }
            Diag.Count("load:checks");
            Diag.Count("load:held lords", lords.Count);
            Diag.Event("load", "switch sweep", new { parties = total, by_realm = byRealm, lords });
            string campaign = Bridge.CampaignId;
            Background.Post("load check", () =>
            {
                List<string> ids = Brain.ReadHandbackIds(campaign);
                if (ids.Count > 0) Background.ToMain.Enqueue(() => CheckPastHandbacks(ids));
            });
            return total + " parties in the game have the game's AI switched off in this save"
                   + (total > 0 ? " (" + string.Join(", ", byRealm.Select(kv => kv.Key + " " + kv.Value)) + ")" : "")
                   + (lords.Count > 0 ? "; lords among them: " + string.Join(", ", lords) : "") + ". No orders of ours are active yet (those written at the save are carried on next).";
        }

        private static void CheckPastHandbacks(List<string> ids)
        {
            var frozen = new List<string>();
            int found = 0;
            foreach (string id in ids)
            {
                Hero h = Hero.FindFirst(x => x.StringId == id);
                MobileParty p = h?.PartyBelongedTo;
                if (p == null || p.LeaderHero != h) continue;
                found++;
                // a lord an order of ours holds now (carried on from the save, 0.13.5) is held on purpose, not caught by the save
                if (p.Ai.DoNotMakeNewDecisions && PacReader.OrderOf(h) == null && !PacLink.Raids(h) && !Holds(p)) frozen.Add(Names.Hero(h));
            }
            Diag.Event("load", "past hand-backs checked", new { lords = ids.Count, leading_parties = found, still_frozen = frozen });
            if (frozen.Count == 0) Log.Line("load check: all " + found + " lords we handed back at earlier saves (and who still lead parties) are free.");
            else Diag.Alarm("load_frozen", "After loading, " + frozen.Count + " lords we once held have the game's AI switched off: " + string.Join(", ", frozen)
                                           + ". A save may have caught them. agents.release cannot free them (no order of ours); tell me.", true);
        }

        /// <summary>Once a day: lords whose AI is switched off by someone other than us.</summary>
        public static void DailySweep()
        {
            HashSet<MobileParty> ours = HeldParties();
            List<Kingdom> watched = Bridge.Seats.ToList();
            var other = new List<string>();
            var pac = new List<string>();
            var touring = new List<string>();
            foreach (MobileParty p in MobileParty.AllLordParties)
            {
                if (p == null || !p.IsActive || p.LeaderHero == null || ours.Contains(p) || !p.Ai.DoNotMakeNewDecisions) continue;
                if (PacReader.HoldsOrder(p.LeaderHero)) pac.Add(Names.Hero(p.LeaderHero));
                else if (OnRecruitingTour(p)) touring.Add(Names.Hero(p.LeaderHero) + " (" + Names.Faction(p.MapFaction) + ")");
                else other.Add(Names.Hero(p.LeaderHero) + " (" + Names.Faction(p.MapFaction) + ")");
            }
            Diag.Event("sweep", "daily", new { held_by_party_ai_controls = pac, on_tfaomfixes_recruiting_tour = touring, held_by_something_else = other });
            List<string> orcs = other.Where(x => watched.Any(k => x.EndsWith("(" + Names.Faction(k) + ")", StringComparison.Ordinal))).ToList();
            if (orcs.Count > 0)
                Diag.Alarm("held_by_other", "Something other than us has switched off the game's AI for " + orcs.Count + " lords of the watched realm: " + string.Join(", ", orcs) + ".");
        }

        // TFAOMFixes (my own mod) steers weak computer lords on recruiting tours with their AI off (Oct 22); asked by
        // name, as RecruitTour asks it for its offers, so those lords are not taken for something unknown holding them.
        private static System.Collections.IDictionary _tfaomTours;
        private static bool _toursLooked;

        private static bool OnRecruitingTour(MobileParty p)
        {
            if (!_toursLooked)
            {
                _toursLooked = true;
                Type t = HarmonyLib.AccessTools.TypeByName("TFAOMFixes.LordRecruiting");
                _tfaomTours = t != null ? HarmonyLib.AccessTools.Field(t, "_tours")?.GetValue(null) as System.Collections.IDictionary : null;
                Log.Line("daily sweep: TFAOMFixes' recruiting tours " + (_tfaomTours != null ? "found" : "not found (lords it steers count as held by something else)"));
            }
            return _tfaomTours != null && _tfaomTours.Contains(p);
        }

        // ---------- the move itself ----------

        private static void Apply(HandOrder o)
        {
            MobileParty p = o.Party;
            if (GoesAtMe(o)) MayFightMe(o);
            var nav = MobileParty.NavigationType.Default;
            Witness.Ours = true;
            try
            {
                // module 0.31.4: never steer a lord at a party that is gone (destroyed, or no realm left): the game reads its realm every frame
                // while he chases it (DefaultPartySpeedCalculatingModel.CalculateFinalSpeed, the Tracker perk) and stops on a null one
                if ((o.Verb == "engage" || o.Verb == "follow" || o.Verb == "join") && !HideoutStrike.IsTarget(o) && (o.Target == null || !o.Target.IsActive || o.Target.MapFaction == null))
                {
                    p.SetMoveModeHold();
                    p.Ai.SetDoNotMakeNewDecisions(true);
                    Toggled.Add(p);
                    Diag.Event("order", "target gone", new { id = o.Id, lord = o.Lord?.StringId, verb = o.Verb, target = o.Target?.StringId });
                    return;
                }
                switch (o.Verb)
                {
                    case "goto":
                    case "garrison":
                    case "enter":
                    case "recruit":
                    case "sell":
                    case "buy":
                    case "tour": SetPartyAiAction.GetActionForVisitingSettlement(p, o.Place, nav, false, false); break;
                    case "supply":
                        // a holding lost meanwhile: he rides no farther toward it, and Supply.Step ends the order at the hour's look (Dec 24)
                        if (Supply.Lost(o.Realm, o.SupplyFor ?? o.Place)) p.SetMoveModeHold();
                        else SetPartyAiAction.GetActionForVisitingSettlement(p, o.Place, nav, false, false);
                        break;
                    // wait (0.13): he stands where he is, inside the holding when he is in one
                    case "wait": if (p.CurrentSettlement == null) p.SetMoveModeHold(); break;
                    case "near":
                        // 2 to 5 from the gate: inside the tools' "within 6" with room to spare (0.12.1; it was 3 to 6, measured against the centre)
                        p.SetMoveGoToPoint(NavigationHelper.FindReachablePointAroundPosition(o.Place.GatePosition, nav, 5f, 2f), p.NavigationCapability);
                        break;
                    case "toward":
                        p.SetMoveGoToPoint(NavigationHelper.FindReachablePointAroundPosition(new CampaignVec2(new Vec2(o.X, o.Y), true), nav, 2f), p.NavigationCapability);
                        break;
                    case "post":
                    case "shadow":
                        // to a point (a watch's post; the shadow's place this hour), and standing there once arrived
                        var pt = new CampaignVec2(new Vec2(o.X, o.Y), true);
                        p.SetMoveGoToPoint(NavigationHelper.IsPositionValidForNavigationType(pt, nav) ? pt : NavigationHelper.FindReachablePointAroundPosition(pt, nav, 2f), p.NavigationCapability);
                        break;
                    case "leave":
                        if (p.CurrentSettlement != null) LeaveSettlementAction.ApplyForParty(p);
                        p.SetMoveModeHold();
                        break;
                    case "patrol":
                        if (o.Radius > 0f)
                        {
                            // our own patrol: from point to point within the tool's radius of the holding (the game's would range half a day's march out)
                            if (!o.HasPoint) NextPatrolPoint(o, nav);
                            p.SetMoveGoToPoint(new CampaignVec2(new Vec2(o.X, o.Y), true), p.NavigationCapability);
                        }
                        else SetPartyAiAction.GetActionForPatrollingAroundSettlement(p, o.Place, nav, false, false);
                        break;
                    case "defend": SetPartyAiAction.GetActionForDefendingSettlement(p, o.Place, nav, false, false); break;
                    case "engage":
                        if (HideoutStrike.IsTarget(o)) HideoutStrike.Apply(p, o.Place, nav, o.Id);
                        else SetPartyAiAction.GetActionForEngagingParty(p, o.Target, nav, false);
                        break;
                    case "follow": SetPartyAiAction.GetActionForEscortingParty(p, o.Target, nav, false, false); break;
                    case "join": SetPartyAiAction.GetActionForEscortingParty(p, o.Target?.Army?.LeaderParty ?? o.Target, nav, false, false); break;
                    case "besiege": SetPartyAiAction.GetActionForBesiegingSettlement(p, o.Place, nav, false); break;
                    case "raid": SetPartyAiAction.GetActionForRaidingSettlement(p, o.Place, nav, false, false); break;
                    case "hold": p.SetMoveModeHold(); break;
                }
                p.Ai.SetDoNotMakeNewDecisions(true);
                Toggled.Add(p);
                // a sell order (or a tool's sell move, 0.13) for a lord already inside its place: the game sells only on entering, so the sale is made now (0.9.4)
                if (((o.Tool == "sell" && o.Verb == "enter") || o.Verb == "sell") && o.Place != null && At(p, o.Place)) Purse.CashIn(p, o.Place);
            }
            finally { Witness.Ours = false; }
        }

        /// <summary>
        /// The next point of a patrol kept within its radius: a reachable spot between a quarter and three quarters of the
        /// radius from the holding's gate, so the lord stays inside the area its tool watches.
        /// </summary>
        private static void NextPatrolPoint(HandOrder o, MobileParty.NavigationType nav)
        {
            // between a quarter and three quarters of its radius from the gate, or (0.19) between its standoff and its radius
            CampaignVec2 pt = o.Radius0 > 0f
                ? NavigationHelper.FindReachablePointAroundPosition(o.Place.GatePosition, nav, o.Radius, Math.Min(o.Radius0, o.Radius * 0.9f))
                : NavigationHelper.FindReachablePointAroundPosition(o.Place.GatePosition, nav, o.Radius * 0.75f, o.Radius * 0.25f);
            o.X = pt.X;
            o.Y = pt.Y;
            o.HasPoint = true;
        }

        private static bool OnCourse(HandOrder o)
        {
            MobileParty p = o.Party;
            AiBehavior b = p.DefaultBehavior;
            switch (o.Verb)
            {
                case "goto":
                case "garrison":
                case "enter":
                case "recruit":
                case "sell":
                case "supply":
                case "buy":
                case "tour": return (b == AiBehavior.GoToSettlement && p.TargetSettlement == o.Place) || At(p, o.Place);
                case "wait": return p.CurrentSettlement != null || b == AiBehavior.Hold;
                // on the way to a spot close to the place (its target there), or standing close to it
                case "near": return o.Place != null && ((b == AiBehavior.GoToPoint && p.TargetPosition.Distance(o.Place.GatePosition) < 12f)
                                                        || ((b == AiBehavior.GoToPoint || b == AiBehavior.Hold) && p.Position.Distance(o.Place.GatePosition) < 12f));
                case "toward":
                case "post":
                case "shadow": return b == AiBehavior.GoToPoint || b == AiBehavior.Hold;
                case "leave": return p.CurrentSettlement == null;
                case "patrol": return o.Radius > 0f ? b == AiBehavior.GoToPoint || b == AiBehavior.Hold : b == AiBehavior.PatrolAroundPoint && p.TargetSettlement == o.Place;
                case "defend": return (b == AiBehavior.DefendSettlement && p.TargetSettlement == o.Place) || At(p, o.Place);
                case "engage": return HideoutStrike.IsTarget(o) ? HideoutStrike.OnCourse(p, o.Place) : b == AiBehavior.EngageParty && p.TargetParty == o.Target;
                case "follow": return b == AiBehavior.EscortParty && p.TargetParty == o.Target;
                case "join": return b == AiBehavior.EscortParty && (p.TargetParty == o.Target || p.TargetParty == o.Target?.Army?.LeaderParty);
                case "besiege": return p.BesiegedSettlement == o.Place || (b == AiBehavior.BesiegeSettlement && p.TargetSettlement == o.Place);
                case "raid": return (b == AiBehavior.RaidSettlement && p.TargetSettlement == o.Place) || (p.MapEvent != null && p.MapEvent.IsRaid);
                case "hold": return b == AiBehavior.Hold;
                default: return true;
            }
        }

        /// <summary>For a tool's lord: only the lord's own fate ends the order; the tool decides about its moves.</summary>
        private static string LordGone(HandOrder o, out string key)
        {
            key = null;
            Hero h = o.Lord;
            MobileParty p = o.Party;
            Kingdom realm = o.Realm;
            if (h == null || !h.IsAlive) { key = "died"; return "the lord died"; }
            if (h.IsPrisoner) { key = "captured"; return "the lord was taken prisoner"; }
            if (p == null || !p.IsActive || p.LeaderHero != h) { key = "party gone"; return "the lord's party is gone"; }
            if (realm == null || h.MapFaction != realm) { key = "left the realm"; return "the lord is no longer in " + Names.Faction(realm); }
            if (p.AttachedTo != null && p.Army?.LeaderParty != p) { key = "joined an army"; return "the lord joined another lord's army"; }
            return null;
        }

        private static string EndReason(HandOrder o, double now, out string key)
        {
            string gone = LordGone(o, out key);
            if (gone != null) return gone;
            Kingdom realm = o.Realm;
            MobileParty p = o.Party;
            switch (o.Verb)
            {
                case "garrison":
                case "defend":
                case "recruit":
                    if (o.Place.MapFaction != null && FactionManager.IsAtWarAgainstFaction(o.Place.MapFaction, realm))
                    {
                        key = "place fell";
                        return Names.Settlement(o.Place) + " fell to " + Names.Faction(o.Place.MapFaction);
                    }
                    if (o.Verb == "recruit")
                    {
                        PartyBase party = p.Party;
                        if (party.PartySizeLimit > 0 && party.NumberOfAllMembers >= party.PartySizeLimit * 0.98f) { key = "ranks full"; return "the ranks are full"; }
                        if (o.Place.IsUnderSiege || (o.Place.IsVillage && o.Place.Village.VillageState != Village.VillageStates.Normal))
                        {
                            key = "no recruits there";
                            return Names.Settlement(o.Place) + " can no longer give recruits";
                        }
                        if (o.ArrivedAt >= 0 && now - o.ArrivedAt >= RecruitDays * Calendar.HoursInDay)
                        {
                            key = "three days";
                            return "three days at " + Names.Settlement(o.Place) + ", ranks at " + (party.PartySizeLimit > 0 ? (100 * party.NumberOfAllMembers / party.PartySizeLimit) : 0) + "%";
                        }
                    }
                    break;
                case "besiege":
                case "raid":
                    if (o.Place.MapFaction == realm) { key = "taken"; return Names.Settlement(o.Place) + " was taken"; }
                    if (o.Place.MapFaction == null || !FactionManager.IsAtWarAgainstFaction(o.Place.MapFaction, realm))
                    {
                        key = "no longer an enemy";
                        return Names.Settlement(o.Place) + " is no longer an enemy holding";
                    }
                    if (o.Verb == "raid" && o.Place.Village != null && o.Place.Village.VillageState == Village.VillageStates.Looted)
                    {
                        key = "looted";
                        return Names.Settlement(o.Place) + " has been looted";
                    }
                    break;
                case "engage":
                    if (o.Target == null || !o.Target.IsActive) { key = "target gone"; return "the target is gone"; }
                    if (!FactionManager.IsAtWarAgainstFaction(o.Target.MapFaction, realm)) { key = "target no longer an enemy"; return "the target is no longer an enemy"; }
                    break;
            }
            return null;
        }

        /// <summary>A supply or recruit order ended here on the game's side: the news says what becomes of its next order, and the runner starts it when reached (0.14.2).</summary>
        /// <summary>
        /// A supply move that was one step of a longer tool is over (0.17.4). Test A1's second start, Nov 8: the standard defend's feed and brace
        /// ended the whole order when the food was handed over or the stores were full (5 of them in the first half day), since a supply move's end
        /// was taken for its tool's end, as it is for the supply order itself. Now the lord rides into the holding (or holds, where he no longer
        /// may), and the tool's rules read "arrived" and go on.
        /// </summary>
        private static void StepDone(HandOrder o, string why, string key, double now)
        {
            Supply.Forget(o.ToolId);
            Settlement h = o.SupplyFor;
            o.Verb = "enter";
            o.Place = h;
            o.Target = null;
            o.HasPoint = false;
            o.ReissueTimes.Clear();
            o.StuckAlarmed = o.FightAlarmed = false;
            if (h == null || !Possible(o)) { o.Verb = "hold"; o.Place = null; }
            o.Arrived = o.Verb == "hold" || (h != null && At(o.Party, h));
            o.ArrivedAt = o.Arrived ? now : -1;
            Apply(o);
            o.BestDistance = Distance(o) ?? float.MaxValue;
            o.LastProgressAt = now;
            Diag.Event("order", "step done", new { id = o.Id, tool = o.Tool, lord = o.Lord?.StringId, key, why, then = Describe(o) });
            Log.Line("order #" + o.Id + " [" + o.Source + "] " + o.Tool + ": food step over (" + why + "); " + Describe(o));
            int tid = o.ToolId;
            Background.PostFirst("tool step done", () => Runner.StepDone(tid, why));
        }

        /// <summary>
        /// A food trip's buying is over on the game's side (0.25.0, item 1): the lord holds where he stands and the runner hears what he bought; the food rule ends the
        /// trip on its next hour and his order takes up its own move again.
        /// </summary>
        private static void FoodTripDone(HandOrder o, int bought, string why, double now)
        {
            o.Verb = "hold";
            o.Place = null;
            o.Target = null;
            o.HasPoint = false;
            o.ReissueTimes.Clear();
            o.StuckAlarmed = o.FightAlarmed = false;
            o.Arrived = true;
            o.ArrivedAt = now;
            Apply(o);
            Diag.Event("order", "food trip done", new { id = o.Id, tool = o.Tool, lord = o.Lord?.StringId, bought, why });
            int tid = o.ToolId;
            Background.PostFirst("tool food trip", () => Runner.FoodTrip(tid, bought, why));
        }

        /// <summary>
        /// A move that ends here has ended. With a next order to start, its hold is over (true: the caller drops it). Without one the lord is never handed back to the game (Dec 25, orders.over):
        /// he is held where he stands (false), and the runner tells the agent and sends him on guard (Runner.MoveEnded, ToolThen).
        /// </summary>
        private static bool EndMove(HandOrder o, string why, string key, bool reached)
        {
            if (o.ToolId <= 0 || (reached && o.HasNext))
            {
                End(o, !o.HasNext ? why : why + (reached ? "; its next order starts" : ", so its next order does not start"), key, reached);
                return true;
            }
            RecruitTour.Forget(o.Id);
            o.Verb = "hold";
            if (o.Party != null && o.Party.IsActive && o.Party != MobileParty.MainParty) Apply(o);
            Diag.Count("order:ended, on guard next");
            Diag.Count("order end:" + (key ?? "other"));
            Note(o, "ended", why, new { key, hours_held = Math.Round(CampaignTime.Now.ToHours - o.Since, 1), state = State(o.Party, o) }, quiet: true);
            int tid = o.ToolId;
            Background.PostFirst("tool ended", () => Runner.MoveEnded(tid, why, reached));
            return false;
        }

        private static void End(HandOrder o, string why, string key, bool? reached = null)
        {
            bool stillOff = false, raids = false;
            try
            {
                if (o.Party != null && o.Party.IsActive)
                {
                    raids = PacLink.Raids(o.Lord);   // on a raid his ruler ordered in the talk, which keeps his AI off until it is over
                    o.Party.Ai.SetDoNotMakeNewDecisions(raids);
                    Toggled.Add(o.Party);
                    stillOff = !raids && o.Party.Ai.DoNotMakeNewDecisions;
                }
            }
            catch (Exception e) { Diag.Error("releasing a lord", e); stillOff = true; }
            RecruitTour.Forget(o.Id);
            Diag.Count("order:ended");
            Diag.Count("order end:" + (key ?? "other"));
            // a tool that finished has already called the agent back in its own words; a lord who joined an army as ordered,
            // or was called into one by the agent's own order, goes into the chronicle without waking the agent
            Note(o, "ended", why, new { key, hours_held = Math.Round(CampaignTime.Now.ToHours - o.Since, 1), state = State(o.Party, o) }, quiet: key == "tool done",
                 recordOnly: (key == "joined an army" && o.Verb == "join") || key == "called to an army");
            // the lieutenant's orders end in its own words, in the chat box (Lieutenant.Heard)
            if (!Lieutenant.IsRealm(o.Realm?.StringId) && OnScreen(o)) Say("Order for " + Names.Hero(o.Lord) + " ended: " + why + ".", Colors.Cyan);
            if (stillOff)
                Diag.Alarm("release_failed", Names.Hero(o.Lord) + "'s order ended, but the game's AI could not be switched back on for this lord.", true, new { id = o.Id });
            // a lord who left the realm is no longer ours to watch (0.11.3)
            if (o.Party != null && o.Party.IsActive && o.Lord != null && key != "left the realm" && !raids)
                AfterRelease.Add(new Released { Party = o.Party, Lord = o.Lord, At = CampaignTime.Now.ToHours });
            if (o.ToolId > 0)
            {
                int tid = o.ToolId;
                string w = why;
                if (reached.HasValue)
                {
                    bool r = reached.Value;
                    Background.PostFirst("tool ended", () => Runner.MoveEnded(tid, w, r));
                }
                else Background.PostFirst("tool ended", () => Runner.Ended(tid, w));
            }
            // the lieutenant's order comes off Party AI Controls' panel; only one handed back to the game goes on with his queue there (PacLink)
            try { PacLink.OnOrderEnded(o.Party, o.Id, key); }
            catch (Exception e) { Diag.Error("taking an order off Party AI Controls", e); }
        }

        /// <summary>Ends the order holding this party, if one does (PacLink: the ruler took the lord back in Party AI Controls; a party_ai order replaced it).</summary>
        public static bool EndFor(MobileParty p, string why, string key)
        {
            HandOrder o = Active.FirstOrDefault(x => x.Party == p);
            if (o == null) return false;
            End(o, why, key);
            Active.Remove(o);
            Changed();
            return true;
        }

        /// <summary>The tool an order holding this party runs, in words (the lieutenant's view of Party AI Controls), or null.</summary>
        internal static string ToolOf(MobileParty p) => Active.FirstOrDefault(x => x.Party == p) is HandOrder o ? (o.ToolText ?? Describe(o)) : null;

        /// <summary>
        /// Where a party is as the game's AI reckons it (0.11.3): the holding it is inside, or a village it stands at. A lord the
        /// game runs steps into a village and straight back out, left standing at it (EncounterManager.StartSettlementEncounter's
        /// last step), so "inside" alone never saw him arrive: in run C1, 1,606 of 1,771 orders given again were lords standing
        /// at their village, and recruit trips bought at 2 of 1,562 village stops. The game's own test is used.
        /// </summary>
        internal static Settlement Where(MobileParty p) => p == null ? null : Helpers.MobilePartyHelper.GetCurrentSettlementOfMobilePartyForAICalculation(p);

        internal static bool At(MobileParty p, Settlement s) => s != null && p != null && (p.CurrentSettlement == s || Where(p) == s);

        internal static Settlement SettlementFor(string words, out string error) => FindSettlement(words, out error);
        internal static Hero LordFor(Kingdom realm, string words) => FindLord(realm, words, out _);
        internal static MobileParty PartyFor(string words, out string error) => FindParty(words, out error);
        internal static MobileParty PartyById(string id) => FindPartyById(id);

        private static string Refused(string verb, Settlement s, Kingdom realm)
        {
            bool hostile = s.MapFaction != null && FactionManager.IsAtWarAgainstFaction(s.MapFaction, realm);
            bool friendly = s.MapFaction == realm || realm.AlliedKingdoms.Contains(s.MapFaction as Kingdom);
            switch (verb)
            {
                case "garrison":
                    if (!s.IsFortification) return Names.Settlement(s) + " is not a castle or town.";
                    if (!friendly) return Names.Settlement(s) + " is not " + Names.Faction(realm) + "'s or an ally's.";
                    break;
                case "recruit":
                    if (!s.IsTown && !s.IsCastle && !s.IsVillage) return Names.Settlement(s) + " is not a town, castle or village.";
                    if (hostile) return Names.Settlement(s) + " belongs to an enemy.";
                    if (s.IsUnderSiege || (s.IsVillage && s.Village.VillageState != Village.VillageStates.Normal)) return Names.Settlement(s) + " cannot give recruits right now.";
                    break;
                case "defend":
                    if (hostile) return Names.Settlement(s) + " belongs to an enemy; use besiege or raid.";
                    break;
                case "besiege":
                    if (!s.IsFortification) return Names.Settlement(s) + " is not a castle or town; use raid for villages.";
                    if (!hostile) return Names.Settlement(s) + " is not an enemy holding.";
                    break;
                case "raid":
                    if (!s.IsVillage) return Names.Settlement(s) + " is not a village.";
                    if (!hostile) return Names.Settlement(s) + " is not an enemy village.";
                    break;
            }
            return null;
        }

        /// <summary>An order refused at the door is traced too: the words, and why.</summary>
        private static string Refusal(string source, string lordWords, string verb, string targetWords, string why)
        {
            Diag.Count("order:refused at the door");
            Diag.Event("order", "refused", new { source, words = (lordWords + " " + verb + " " + targetWords).Trim(), why });
            return why;
        }

        // ---------- names and ids ----------

        private static Hero FindLord(Kingdom realm, string words, out string error)
        {
            List<Hero> lords = MobileParty.AllLordParties
                .Where(p => p != null && p.IsActive && p.LeaderHero != null && p.MapFaction == realm)
                .Select(p => p.LeaderHero).Distinct().ToList();
            Hero found = Pick(lords, words, h => Names.Hero(h), h => h.StringId, out List<Hero> pool);
            // some lords share a name (the orcs have two Dushgars), so the game's id is shown too and is accepted
            if (found == null && pool.Count <= 1)
            {
                // a lord the realm has but who leads no party (a prisoner, or in a holding): say so plainly; Dec 7 (KNOWN-FAULTS 67): by his name too, not only his id
                Hero h = RealmHero(realm, words) ?? Hero.Find((words ?? "").Trim().Trim('[', ']'));
                if (h != null && h.MapFaction == realm)
                {
                    error = Names.Hero(h) + (h.IsPrisoner ? " is a prisoner" + HeldBy(h) : " is not leading a party right now") + ".";
                    Diag.Event("order", "lord lookup", new { words, found = (string)null, candidates = 0, why = error });
                    return null;
                }
            }
            error = found != null ? null
                : pool.Count > 1 ? "'" + words + "' matches several lords: " + string.Join(", ", pool.Take(12).Select(h => Names.Hero(h) + " (" + h.StringId + ")"))
                                   + ". Use more of the name, or the id in brackets."
                : "No lord of " + Names.Faction(realm) + " leading a party matches '" + words + "'.";
            Diag.Event("order", "lord lookup", new { words, found = found?.StringId, candidates = pool.Count });
            return found;
        }

        /// <summary>Who or where holds a prisoner, for a refusal (Dec 7): " of Thrazak", " in Dale", or nothing.</summary>
        private static string HeldBy(Hero h)
        {
            PartyBase at = h?.PartyBelongedToAsPrisoner;
            if (at?.MobileParty != null) return " of " + Names.Party(at.MobileParty);
            if (at?.Settlement != null) return " in " + Names.Settlement(at.Settlement);
            return "";
        }

        /// <summary>A lord of the realm by id or exact name who leads no party now (a prisoner, or one in a holding), for an order's partners (0.25.0, item 27); null when none.</summary>
        private static Hero RealmHero(Kingdom realm, string words)
        {
            string w = (words ?? "").Trim().Trim('[', ']');
            if (w.Length == 0 || realm == null) return null;
            Hero h = Hero.Find(w);
            if (h != null && h.MapFaction == realm && h.IsLord && h.IsAlive) return h.PartyBelongedTo?.LeaderHero == h && !h.IsPrisoner ? null : h;
            string plain = Text.Plain(w);
            foreach (Clan c in realm.Clans)
                foreach (Hero x in c.Heroes)
                    if (x != null && x.IsLord && x.IsAlive && (x.IsPrisoner || x.PartyBelongedTo?.LeaderHero != x) && Text.Plain(Names.Hero(x)) == plain) return x;
            return null;
        }

        private static Settlement FindSettlement(string words, out string error)
        {
            List<Settlement> all = Settlement.All.Where(s => s != null && !s.IsHideout).ToList();
            Settlement found = Pick(all, words, s => Names.Settlement(s), s => s.StringId, out List<Settlement> pool);
            error = found != null ? null
                : pool.Count > 1 ? "'" + words + "' matches several places: " + string.Join(", ", pool.Take(12).Select(s => Names.Settlement(s) + " (" + s.StringId + ")")) + "."
                : "No place matches '" + words + "'.";
            return found;
        }

        /// <summary>A lord's party by its lord's name or id, or by the party's own id.</summary>
        private static MobileParty FindParty(string words, out string error)
        {
            string w = (words ?? "").Trim().Trim('[', ']');
            List<MobileParty> lords = MobileParty.AllLordParties.Where(p => p != null && p.IsActive && p.LeaderHero != null).ToList();
            MobileParty byHero = lords.FirstOrDefault(p => string.Equals(p.LeaderHero.StringId, w, StringComparison.OrdinalIgnoreCase));
            if (byHero != null) { error = null; return byHero; }
            MobileParty byId = FindPartyById(w);
            if (byId != null && byId.IsActive) { error = null; return byId; }
            MobileParty found = Pick(lords, w, p => Names.Party(p), p => p.StringId, out List<MobileParty> pool);
            if (found == null && pool.Count <= 1)
            {
                Hero h = Hero.Find(w);
                if (h != null && h.PartyBelongedTo?.LeaderHero != h)
                {
                    error = Names.Hero(h) + (h.IsPrisoner ? " is a prisoner" : h.IsDead ? " is dead" : " leads no party right now") + ", so there is no party to target.";
                    return null;
                }
            }
            error = found != null ? null
                : pool.Count > 1 ? "'" + words + "' matches several lords: " + string.Join(", ", pool.Take(12).Select(p => Names.Party(p) + " (" + p.LeaderHero.StringId + ")")) + "."
                : "No lord's party matches '" + words + "': the lord may have been beaten, captured, or left the map.";
            return found;
        }

        private static MobileParty FindPartyById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            try { return Campaign.Current.CampaignObjectManager.Find<MobileParty>(id); }
            catch (Exception e)
            {
                Diag.Swallowed("finding a party by id", e);
                return MobileParty.All.FirstOrDefault(p => p.StringId == id);
            }
        }

        /// <summary>Exact name or id first, then names starting with the words, then names containing them.</summary>
        private static T Pick<T>(List<T> items, string words, Func<T, string> name, Func<T, string> id, out List<T> pool) where T : class
        {
            string w = (words ?? "").Trim().Trim('[', ']');
            string q = Text.Plain(w);
            pool = items.Where(x => Text.Plain(name(x)) == q || string.Equals(id(x), w, StringComparison.OrdinalIgnoreCase)).ToList();
            if (pool.Count == 1) return pool[0];
            if (pool.Count == 0) pool = items.Where(x => Text.Plain(name(x)).StartsWith(q, StringComparison.Ordinal)).ToList();
            if (pool.Count == 1) return pool[0];
            if (pool.Count == 0) pool = items.Where(x => Text.Plain(name(x)).Contains(q)).ToList();
            return pool.Count == 1 ? pool[0] : null;
        }

        private static string Describe(HandOrder o)
        {
            string lord = Names.Hero(o.Lord);
            switch (o.Verb)
            {
                case "goto": return lord + " goes to " + Names.Settlement(o.Place);
                case "garrison":
                case "enter": return lord + " goes inside " + Names.Settlement(o.Place);
                case "near": return lord + " goes close to " + Names.Settlement(o.Place);
                // no party (0.13.12): a tool's lord falling back across open ground, to a point away from a danger
                case "toward":
                    if (o.Target != null) return lord + " marches to where " + Names.Party(o.Target) + " was last seen";
                    string spot = SpotText(o.X, o.Y);
                    return lord + " falls back across open ground, toward a point " + (spot.StartsWith("at ", StringComparison.Ordinal) ? "near " + spot.Substring(3) : spot);
                case "post": return lord + " keeps watch " + SpotText(o.X, o.Y);
                case "shadow": return lord + " shadows " + Names.Party(o.Target) + " from about " + Text.D(o.Radius);
                case "leave": return lord + " leaves the holding";
                case "patrol": return lord + " patrols around " + Names.Settlement(o.Place);
                case "defend": return lord + " defends " + Names.Settlement(o.Place);
                case "engage": return lord + " attacks " + (HideoutStrike.IsTarget(o) ? "the bandit hideout " + Names.Settlement(o.Place) : Names.Party(o.Target));
                case "follow": return lord + " follows " + Names.Party(o.Target);
                case "besiege": return lord + " besieges " + Names.Settlement(o.Place);
                case "raid": return lord + " raids " + Names.Settlement(o.Place);
                case "recruit": return lord + " fills the ranks at " + Names.Settlement(o.Place);
                case "tour": return lord + " recruits place by place, now bound for " + Names.Settlement(o.Place);
                case "supply":
                    return o.SupplyFor != null && o.Place != o.SupplyFor
                        ? lord + " rides to " + Names.Settlement(o.Place) + " to buy food for " + Names.Settlement(o.SupplyFor)
                        : lord + " brings food to " + Names.Settlement(o.Place);
                case "sell": return lord + " goes to sell his loot at " + Names.Settlement(o.Place);
                case "buy": return lord + " rides to buy food at " + Names.Settlement(o.Place);
                case "wait": return lord + " waits " + ToolDef.Num(o.Radius) + " hours where he is";
                default: return lord + " holds position";
            }
        }

        private static string TargetName(HandOrder o) => o.Place != null ? Names.Settlement(o.Place) : o.Target != null ? Names.Party(o.Target) : "the target";

        private static float? Distance(HandOrder o)
        {
            MobileParty p = o.Party;
            if (p == null || !p.IsActive) return null;
            if (o.Verb == "toward" || o.Verb == "post") return p.Position.ToVec2().Distance(new Vec2(o.X, o.Y));
            if (o.Verb == "shadow") return null;   // it keeps its distance; it is not trying to arrive
            if (o.Place != null) return p.Position.Distance(o.Place.Position);
            if (o.Target != null && o.Target.IsActive) return p.Position.Distance(o.Target.Position);
            return null;
        }

        private static string DistanceText(HandOrder o)
        {
            float? d = Distance(o);
            return d.HasValue ? ", " + Text.D(d.Value) + " from " + TargetName(o) : "";
        }

        private static string Doing(MobileParty p)
        {
            if (p == null) return "gone";
            string target = p.TargetSettlement != null ? " " + Names.Settlement(p.TargetSettlement) : p.TargetParty != null ? " " + Names.Party(p.TargetParty) : "";
            string inside = p.CurrentSettlement != null ? " (inside " + Names.Settlement(p.CurrentSettlement) + ")" : "";
            return p.DefaultBehavior + target + inside;
        }

        /// <summary>A lord's state as plain values, for the trace: where he is and what the game has him doing.</summary>
        private static object State(MobileParty p, HandOrder o)
        {
            if (p == null) return null;
            float? d = o != null ? Distance(o) : null;
            return new
            {
                x = Text.R1(p.Position.X), y = Text.R1(p.Position.Y), men = p.Party?.NumberOfHealthyMembers, doing = p.DefaultBehavior.ToString(),
                short_term = p.ShortTermBehavior.ToString(), target = p.TargetSettlement?.StringId ?? p.TargetParty?.StringId, inside = p.CurrentSettlement?.StringId,
                army = p.Army?.LeaderParty?.StringId, battle = p.MapEvent != null, ai_off = p.Ai?.DoNotMakeNewDecisions,
                distance = d.HasValue ? Math.Round(d.Value, 1) : (double?)null
            };
        }

        private static void Note(HandOrder o, string what, string text, object extra = null, bool quiet = false, bool recordOnly = false)
        {
            var rec = new
            {
                Type = "order", Event = what, Id = o.Id, o.Source, Poke = o.Poke >= 0 ? o.Poke : (int?)null, Hours = CampaignTime.Now.ToHours,
                Lord = o.Lord?.StringId, LordName = Names.Hero(o.Lord), Realm = o.Realm?.StringId, o.Verb, o.Tool, Place = o.Place?.StringId,
                Target = o.Target?.StringId, o.Reissued, Text = text, Run = RunTags.Id, ToolRun = o.ToolId > 0 ? o.ToolId : (int?)null
            };
            Background.Post("order record", () => Brain.WriteOrder(rec));
            Diag.Event("order", what, new { id = o.Id, source = o.Source, poke = o.Poke >= 0 ? o.Poke : (int?)null, lord = o.Lord?.StringId, verb = o.Verb, tool = o.Tool,
                                            place = o.Place?.StringId, target = o.Target?.StringId, text, extra });
            Log.Line("order #" + o.Id + " " + what + " [" + o.Source + "]: " + text);
            if (quiet) return;
            if (o.Source == "agent" && what != "issued")
            {
                // an ending that only goes into the record is no order news (Notice.RecordOnly), so my lieutenant has it from its receipts alone: under a word of its own, for "order ended" is left out there
                string line = (recordOnly && Lieutenant.IsRealm(o.Realm?.StringId) ? "order done" : "order " + what) + ": " + (what == "ended" ? Names.Hero(o.Lord) + "'s " + (o.Tool ?? "order") + " ended: " + text : text) + (what == "reissued" ? "" : ".");
                string realmId = o.Realm?.StringId;
                Background.Post("agent receipt", () => AgentChannel.Event(realmId, line));
            }
            // the watched realm hears when one of its orders finishes or fails, as a poke trigger
            if (o.Realm != null && Bridge.IsSeat(o.Realm) && (what == "arrived" || what == "ended"))
                Notices.Order(o.Realm, what == "arrived" ? "order_arrived" : "order_ended",
                              what == "arrived" ? text + " as ordered." : "The order \"" + (o.ToolText ?? Describe(o)) + "\" ended: " + text + ".", o.Party?.StringId, recordOnly);
        }

        /// <summary>Keeps the watchers in step with the orders held: the plain copy for the logs, the movement watcher and the lord watch.</summary>
        private static void Changed()
        {
            Live.OrdersHeld = Active.Count;
            Live.OrdersText = Active.Count == 0 ? "none" : string.Join("; ", Active.Select(o => "#" + o.Id + " [" + o.Source + "] " + (o.ToolText ?? Describe(o))));
            Witness.Watch(Active.Where(o => o.Party != null).Select(o => o.Party).Distinct().ToArray());
            LordWatch.Refresh();
        }

        private static void Mirror()
        {
            Live.OrdersHeld = 0;
            Live.OrdersText = "none";
            Witness.Watch(new MobileParty[0]);
        }

        private static void Say(string text, Color color)
        {
            if (Settings.Notify) Ui.Say(text, color);
        }

        /// <summary>
        /// Is this order's line for the game's message log? (0.13.7, Oct 29: the other agents' orders are removed from the logs that show
        /// up in-game; I only want to see the stuff from my lieutenant and the normal game logs and updates in-game, and the dashboard should
        /// stay the same.) Only your lieutenant's orders and your own (the console's, your vassal orders); the agents' orders are in the
        /// logs and on the dashboard, not on screen.
        /// </summary>
        private static bool OnScreen(HandOrder o) => Shown(o.Source, Lieutenant.IsRealm(o.Realm?.StringId));

        internal static bool Shown(string source, bool lieutenantsRealm) => lieutenantsRealm || source == "hand" || source == "you";

        private static string FirstWord(string s) => string.IsNullOrEmpty(s) ? "" : s.Split(' ')[0];
    }
}
