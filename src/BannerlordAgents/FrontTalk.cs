using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Library;

namespace BannerlordAgents
{
    /// <summary>
    /// A front in my lieutenant's hands, in the game (Dec 30, unit front-talk, the lieutenant.task* entries, contract handed-over, part 3): the task's messages and answers in a folder of their own
    /// beside my own conversation with my lieutenant, its orders on their way to the game, what I do with its lords myself, its reports, the line and the card in the window, taking it back, and
    /// what of it belongs to a save. What stands on the card and which order it allows is FrontBook's and FrontRules'; what wakes it and how often is FrontWakes' and FrontClock's; what is said
    /// is FrontReports'. The game's thread, except where it says otherwise.
    /// </summary>
    internal static class FrontTalk
    {
        private const uint Voice = 0xFF9AD0C2u, Aside = 0xFF8FB3D9u, Wrong = 0xFFD98F8Fu;
        /// <summary>The task's folder in my lieutenant's channel.</summary>
        internal const string Folder = "front";
        /// <summary>The instructions of its conversation, in my lieutenant's folder: without them nobody would answer, so no task begins.</summary>
        internal const string Instructions = "warroom-front.md";
        /// <summary>How many of its orders are remembered with what became of them; and of its reports, how many go to my lieutenant with one message at most, and how many of them whole.</summary>
        private const int OrdersKept = 80, ToldAtMost = 40, ToldWhole = 3;
        /// <summary>For so many hours the task is told what became of an order; and so long a proposal of its waits for my yes, unless it makes it again.</summary>
        private const double OrdersTold = 72, AsksFor = 72;

        public static FrontBook Book { get; } = new FrontBook();
        public static FrontClock Clock { get; private set; } = new FrontClock();
        /// <summary>Real time, for the wait for an answer and the answers an hour; a check sets its own. The time it was at the start and what has run since: it doesn't jump when the laptop's clock is set anew.</summary>
        public static Func<DateTime> Real = () => Began + Running.Elapsed;
        private static readonly DateTime Began = DateTime.UtcNow;
        private static readonly System.Diagnostics.Stopwatch Running = System.Diagnostics.Stopwatch.StartNew();
        /// <summary>For the checks: takes an order in place of the game.</summary>
        internal static Action<AgentChannel.AgentOrder> GivenForTest;

        // ---------- its folder (any thread) ----------

        private static readonly object Gate = new object();
        private static RealmAgent _of, _front;
        /// <summary>A task runs or ran in this load: its folder is looked into.</summary>
        private static volatile bool _used;

        /// <summary>The task's own channel, in the folder front of my lieutenant's: the same agent, so that its orders are the lieutenant's in every other way.</summary>
        internal static Channel Channel
        {
            get
            {
                RealmAgent lt = Lieutenant.Agent ?? Agents.For(null);
                lock (Gate)
                {
                    if (_front != null && ReferenceEquals(_of, lt)) return _front.Channel;
                    _front?.Channel.Close();
                    AgentConfig c = lt.Config;
                    _front = new RealmAgent(new AgentConfig { Realm = c.Realm, Workspace = c.Workspace, ChannelDir = Path.Combine(c.ChannelDir, Folder), LogDir = c.LogDir, Mode = c.Mode, Lords = c.Lords, Kind = c.Kind, News = c.News, Wake = c.Wake }, lt.Chronicle);
                    _front.Channel.Reset(null);
                    _of = lt;
                    return _front.Channel;
                }
            }
        }

        /// <summary>What the look into the orders folders goes through beside the agents' own.</summary>
        internal static IEnumerable<Channel> Channels => _used ? new[] { Channel } : Enumerable.Empty<Channel>();
        internal static bool Owns(Channel c) { lock (Gate) return _front != null && ReferenceEquals(_front.Channel, c); }

        // ---------- the state of this load ----------

        /// <summary>One message to the task.</summary>
        private sealed class Look
        {
            public int N, Term;
            public string Kind;
            /// <summary>The news it brought; for one sent by a check, what waited then.</summary>
            public List<FrontNews> News;
            /// <summary>A report was due with it; its answer is taken; a second one was told of.</summary>
            public bool Due, Answered, Told;
        }

        /// <summary>Something said once and carried by every message until one that had it is answered (In: the first that had it; -1: none yet).</summary>
        private sealed class Said
        {
            public string Text;
            public int In = -1;
            /// <summary>Words of mine while a question of the task stood: they are taken as my answer to it.</summary>
            public bool Settles;
        }

        /// <summary>What I had given a lord by hand, or called him to, when he was last looked at: only what is new counts as an order of mine.</summary>
        private sealed class MyHand
        {
            public string Order;
            public bool Called;
        }

        private static readonly Dictionary<int, Look> Looks = new Dictionary<int, Look>();
        /// <summary>My words for the task it hasn't answered yet, and what it did and told that my lieutenant hasn't heard yet (lieutenant.task-told-to-other).</summary>
        private static readonly List<Said> Words = new List<Said>(), Told = new List<Said>();
        private static readonly List<FrontOrder> Given = new List<FrontOrder>();
        /// <summary>The lords whose last order came out of the task.</summary>
        private static readonly HashSet<string> OnItsOrder = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The lords who still have to go behind walls, or go free, after a task that is over (lieutenant.task-lords-after), and those of them who are being sent.</summary>
        private static readonly Dictionary<string, string> After = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> OnTheWayHome = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, MyHand> ByMyHand = new Dictionary<string, MyHand>(StringComparer.OrdinalIgnoreCase);
        /// <summary>My messages to my lieutenant: the last answer I had read when I wrote each, and whether I typed it.</summary>
        private static readonly Dictionary<int, KeyValuePair<int, bool>> Wrote = new Dictionary<int, KeyValuePair<int, bool>>();
        /// <summary>The message of mine whose answer put each lord of the card on it: an order of mine that answers later words takes him off, whatever else of the card has changed since.</summary>
        private static readonly Dictionary<string, int> Came = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        /// <summary>
        /// When I ordered each lord myself, in the numbers of my messages to my lieutenant: 12 for an order in the answer to message 12, 12.5 for one by hand after it. An answer to 12 or an older one
        /// knows nothing of the second, so it can't put him on the card. And whom I held by hand when each message went out, for a lord I ordered while he was on no card.
        /// </summary>
        private static readonly Dictionary<string, double> Taken = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<int, Dictionary<string, MyHand>> Hands = new Dictionary<int, Dictionary<string, MyHand>>();
        /// <summary>
        /// Whom the orders in my lieutenant's answer to words of mine move, from the moment that answer is taken: the message, and the hour. They wait for the clock like every order. Until then nobody is off
        /// the card for it, since a refused one takes nobody off; but a yes older than it gives him nothing (Agreed), and nobody sends him home (Awaited). Not kept over a save, nor are the orders.
        /// </summary>
        private static readonly Dictionary<string, KeyValuePair<int, double>> OnTheirWay = new Dictionary<string, KeyValuePair<int, double>>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The lords I have ordered who have stood on no card since: who marches in the army of one stays in it.</summary>
        private static readonly HashSet<string> MyLords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The order of the task each of its lords is on, with what is to come after it: as it went out, or the next one of it that has begun (NextFits). For a card that changes, over a save too.</summary>
        private static readonly Dictionary<string, FrontOrder> OnNow = new Dictionary<string, FrontOrder>(StringComparer.OrdinalIgnoreCase);
        /// <summary>What it has read of since its last report to me, for the report the game's side makes when it says nothing itself.</summary>
        private static readonly List<FrontNews> SinceReport = new List<FrontNews>();
        /// <summary>
        /// The message with whose answer the card that waits was shown last (-1: none), and how it stood with my own orders in that moment: whom I order from then until my yes, he isn't on it. The message
        /// alone doesn't say it: a late answer to an older one can show the card once more, with a lord on it whom I had ordered away before.
        /// </summary>
        private static int _cardAt = -1;
        private static Dictionary<string, MyHand> _cardHands = new Dictionary<string, MyHand>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, double> _cardTaken = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private static int _byHand;
        /// <summary>
        /// What stood in the window when each message of mine went out: which card waited (FrontBook.Showing), and the number of the task's last proposal. A yes or no counts only for what stood there: a late
        /// answer to an older message can show a card after I have written yes, and the messages' numbers don't say so.
        /// </summary>
        private static readonly Dictionary<int, KeyValuePair<int, int>> InTheWindow = new Dictionary<int, KeyValuePair<int, int>>();
        private static bool Stood(int n, FrontOrder proposal) => InTheWindow.TryGetValue(n, out KeyValuePair<int, int> was) && proposal.Number <= was.Value;
        /// <summary>
        /// The dangers the save had open: nobody has answered to them, so they wait on with their own words. What was told before the save FrontReading knows by the picture it kept (_reading).
        /// </summary>
        private static readonly List<FrontNews> FromSave = new List<FrontNews>();
        private static JObject _reading;
        private static FrontView _picture;
        // lines for the next report (a lord who left or was struck off)
        private static readonly List<string> ForReport = new List<string>();
        // the highest number of a message in each campaign of this session
        private static readonly Dictionary<string, int> Highest = new Dictionary<string, int>(StringComparer.Ordinal);
        // made when first needed: a field with the game's types in it can't be made where the game isn't there
        private static Dictionary<string, Hero> _heroes;

        private static bool _on, _cardOpen, _sure;
        /// <summary>A report was due with a message that has no answer yet: it is with every message that takes its place.</summary>
        private static bool _reportDue;
        /// <summary>I read in a report of an order that the game has refused since: a report is due with the next message.</summary>
        private static bool _reportOwed;
        /// <summary>Its first message isn't answered yet.</summary>
        private static bool _beginning;
        /// <summary>A save was loaded, and the front hasn't been read since: what is known of it is of the game that was left.</summary>
        private static bool _atLoad;
        private static double _loadedAt, _dueFor = double.NaN;
        private static DateTime _loadedReal, _sentReal;
        private static int _term, _next = -1, _load, _orderNo;
        /// <summary>The number of the task's last proposal: they count on as long as it runs.</summary>
        private static int _proposals;
        /// <summary>Proposals of gold, grain or another realm that this answer of my lieutenant's says yes to: they go its own way (HandedOn).</summary>
        private static readonly List<FrontOrder> OnTo = new List<FrontOrder>();
        /// <summary>Why it is asked without waiting for the clock: "begin", "words", "changed", or "load" (what was open at the save is asked again once an hour has run).</summary>
        private static string _ask;
        private static string _question, _lastSaid;
        /// <summary>When the button to take it back was clicked the first time.</summary>
        private static DateTime _sureAt;
        private static double _lastReport = double.NaN;
        private static FrontCard _followed;

        /// <summary>A load begins: what belonged to the game that is left goes with it.</summary>
        public static void Reset()
        {
            _load++;
            _used = false;
            lock (Gate) { _front?.Channel.Close(); _front = null; _of = null; }
            Book.Clear();
            Clock = new FrontClock();
            FrontReading.Follow(null);
            _on = _beginning = _atLoad = _reportDue = _reportOwed = _cardOpen = _sure = false;
            _term++;
            _next = -1;
            _ask = _question = _lastSaid = null;
            _lastReport = double.NaN;
            _followed = null;
            Looks.Clear();
            Words.Clear();
            Told.Clear();
            Given.Clear();
            OnItsOrder.Clear();
            After.Clear();
            OnTheWayHome.Clear();
            ByMyHand.Clear();
            Wrote.Clear();
            Came.Clear();
            Taken.Clear();
            OnTheirWay.Clear();
            Hands.Clear();
            InTheWindow.Clear();
            MyLords.Clear();
            OnNow.Clear();
            SinceReport.Clear();
            OnTo.Clear();
            _proposals = 0;
            _cardAt = -1;
            _cardHands.Clear();
            _cardTaken.Clear();
            ForReport.Clear();
            FromSave.Clear();
            _reading = null;
            _picture = null;
            _heroes = null;
        }

        private static double Now => Campaign.Current != null ? CampaignTime.Now.ToHours : 0;
        private static Kingdom Realm() => Lieutenant.Agent is RealmAgent a ? Bridge.SeatOf(a.Realm) : null;
        private static string Upper(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
        private static string TaskName => string.IsNullOrWhiteSpace(Book.Running?.Name) ? "The front" : Upper(Book.Running.Name.Trim());
        private static string Str(JToken t) => t is JValue v && v.Type != JTokenType.Null ? v.ToString(Text.Inv).Trim() : null;

        /// <summary>The book as it stands now: a task that has begun since, one that is over, or a card that has changed (the helper reads the front of the card as it is).</summary>
        private static void Follow()
        {
            FrontCard now = Book.Running;
            if (now != null && !_on)
            {
                _on = _used = _beginning = true;
                _reportDue = _reportOwed = false;
                _term++;
                Clock = new FrontClock();
                _question = _lastSaid = null;
                _lastReport = double.NaN;
                Words.Clear();
                Given.Clear();
                OnItsOrder.Clear();
                ByMyHand.Clear();
                ForReport.Clear();
                _proposals = 0;
                _dueFor = double.NaN;
                SinceReport.Clear();
                _ask = "begin";
                FrontReading.Follow(null);
                _followed = null;
            }
            else if (now == null && _on)
            {
                _on = _beginning = _cardOpen = _sure = false;
                _term++;
                _ask = _question = null;
                Words.Clear();
                Given.RemoveAll(o => o.State == FrontOrder.Asked);
                OnItsOrder.Clear();
                ByMyHand.Clear();
                Clock = new FrontClock();
            }
            if (now == null ? _followed == null : AsBefore(_followed, now)) return;
            foreach (string l in Came.Keys.Where(l => now == null || !FrontCard.In(now.Lords, l)).ToList()) Came.Remove(l);
            if (now != null) foreach (string l in now.Lords) if (!Came.ContainsKey(l)) Came[l] = now.Given;
            if (now == null) OnNow.Clear();
            if (now != null) foreach (string l in now.Lords) { MyLords.Remove(l); After.Remove(l); OnTheWayHome.Remove(l); }   // on a card again: the end of another task sends him nowhere
            FrontReading.Follow(now, _reading);
            _reading = null;
            _followed = now?.Copy();
        }

        /// <summary>The very same card, its hour and its message too. Asked in every frame, so it makes nothing new.</summary>
        private static bool AsBefore(FrontCard a, FrontCard b)
            => a != null && a.Since == b.Since && a.Given == b.Given && a.PullBack == b.PullBack && Alike(a.Lords, b.Lords) && Alike(a.Hold, b.Hold) && Alike(a.Take, b.Take) && Alike(a.Places, b.Places);

        private static bool Alike(List<string> x, List<string> y)
        {
            if (x.Count != y.Count) return false;
            for (int i = 0; i < x.Count; i++) if (!string.Equals(x[i], y[i], StringComparison.Ordinal)) return false;
            return true;
        }

        // ---------- the game as the card and its rules need it ----------

        private static T Try<T>(Func<T> ask, T otherwise)
        {
            try { return ask(); }
            catch (Exception e) { Diag.Swallowed("asking the game about a front", e); return otherwise; }
        }

        private static Hero HeroOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            _heroes = _heroes ?? new Dictionary<string, Hero>(StringComparer.Ordinal);   // an id written otherwise finds nobody, and that must not count for the right one
            if (_heroes.TryGetValue(id, out Hero h)) return h;
            return _heroes[id] = Try(() => Hero.Find(id), null);
        }

        /// <summary>The party he leads now; null for none.</summary>
        private static MobileParty PartyOf(string id) => HeroOf(id) is Hero h && h.PartyBelongedTo is MobileParty p && p.LeaderHero == h && p.IsActive ? p : null;

        internal static string NameOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return id;
            return Try(() => HeroOf(id) is Hero h ? Names.Hero(h) : Settlement.Find(id) is Settlement s ? Names.Settlement(s) : Orders.PartyById(id) is MobileParty p ? Names.Party(p) : id, id);
        }

        private static double[] At(Vec2 v) => new double[] { v.x, v.y };
        /// <summary>A place by its id, or by its name as the game's own door reads it.</summary>
        private static Settlement PlaceOf(string words) => Settlement.Find(words) ?? Orders.SettlementFor(words, out _);
        private static bool Is(string a, string b) => a != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// The id of a place or a lord however it was written: by its id, a lord also by his party's, by the name I read, or by a part of that as the game's door takes it. Null when there is none, or
        /// when two have that name.
        /// </summary>
        internal static string IdOf(string word)
        {
            string w = FrontCard.Clean(word), plain = Text.Plain(w);
            if (w.Length == 0) return null;
            if (HeroOf(w) is Hero hero) return hero.StringId;
            if (Settlement.Find(w) is Settlement place) return place.IsHideout ? null : place.StringId;
            if (Orders.PartyById(w) is MobileParty party) return party.LeaderHero?.StringId;
            IEnumerable<Hero> lords = MobileParty.AllLordParties.Select(p => p?.LeaderHero).Concat(Realm()?.Clans.SelectMany(c => c.Heroes).Where(h => h != null && h.IsLord && h.IsAlive) ?? Enumerable.Empty<Hero>()).Where(h => h != null);
            List<string> named = Settlement.All.Where(s => s != null && !s.IsHideout && Text.Plain(Names.Settlement(s)) == plain).Select(s => s.StringId)
                                               .Concat(lords.Where(h => Text.Plain(Names.Hero(h)) == plain).Select(h => h.StringId)).Distinct().Take(2).ToList();
            if (named.Count > 0) return named.Count == 1 ? named[0] : null;
            if (plain.Length < 4) return null;   // a short word is a part of too many names
            string at = Orders.SettlementFor(w, out _)?.StringId, lord = Orders.PartyFor(w, out _)?.LeaderHero?.StringId;
            return at != null && lord != null ? null : at ?? lord;
        }

        /// <summary>The lords of the army he leads or marches in, its leader first; null when he is in none.</summary>
        private static string[] ArmyOf(string lord) => PartyOf(lord)?.Army is Army a
            ? new[] { a.LeaderParty }.Concat(a.Parties.Where(p => p != a.LeaderParty)).Select(p => p?.LeaderHero?.StringId).Where(id => id != null).ToArray() : null;

        /// <summary>
        /// The place a lord guards; null for none. An order of the task that still waits for the clock counts as carried out, so that three orders, each allowed by itself, don't empty a place
        /// (lieutenant.task-keeps-places). but: the order that is looked at itself.
        /// </summary>
        private static string GuardOf(string lord, FrontOrder but = null)
        {
            for (int i = Given.Count - 1; i >= 0; i--)
            {
                FrontOrder w = Given[i];
                if (w.State != FrontOrder.Waits || w == but || w.Order == null) continue;
                string verb = (LieutenantWords.VerbOf(w.Order) ?? "").ToLowerInvariant();
                if (Is(w.Lord, lord) && verb != "adjust")
                {
                    string at = FrontCard.Clean(Str(w.Order["at"] ?? w.Order["place"] ?? w.Order["target"]));
                    return Guard(verb) && Stays(w.Order["then"], at) ? at : null;
                }
                if ((verb == "gather" || verb == "add") && FrontCard.In(FrontCard.Listed(w.Order["lords"]), lord)) return null;
            }
            return GuardsNow(lord);
        }

        /// <summary>The place a lord guards by the order the game has him on, whatever still waits for the clock; null for none.</summary>
        private static string GuardsNow(string lord)
        {
            Orders.HandOrder o = PartyOf(lord) is MobileParty p ? Orders.HeldBy(p) : null;
            return o != null && Guard(o.Tool) && o.Stops != null && o.Stops.Length > 0 ? o.Stops[0]?.StringId : null;
        }

        private static bool Guard(string verb) => verb == "defend" || verb == "garrison";

        /// <summary>Does what comes after a guard order keep him at the same place? An order whose next one leads away guards nothing for long.</summary>
        private static bool Stays(JToken then, string at)
        {
            if (then is JArray a) then = a.FirstOrDefault();
            if (!(then is JObject o)) return true;
            string next = FrontCard.Clean(Str(o["at"] ?? o["place"] ?? o["target"]));
            string verb = (LieutenantWords.VerbOf(o) ?? "").ToLowerInvariant();
            return (Is(next, at) ? Guard(verb) || verb == "goto" || verb == "rest" || verb == "sell" : next.Length == 0 && Guard(verb)) && Stays(o["then"], at);
        }

        /// <summary>What the card, the book and the rules must know of the game now (contract handed-over, 1).</summary>
        /// <param name="but">An order that waits and is looked at itself: it doesn't count as carried out.</param>
        internal static FrontWorld GameNow(FrontOrder but = null)
        {
            Kingdom realm = Realm();
            Snapshot v = Lieutenant.Agent?.Latest;
            FrontCard card = Book.Running;
            bool Known(MobileParty p) => p.MapFaction == realm || v?.WatchedSees == null || v.WatchedSees.ContainsKey(p.StringId);
            Book.Name = NameOf;
            var w = new FrontWorld
            {
                Player = Hero.MainHero?.StringId,
                IsLord = id => HeroOf(id) is Hero h && Try(() => h.IsAlive && h.MapFaction == realm && (PartyOf(id) != null || h.IsLord), true),
                LeadsNow = id => PartyOf(id) != null,
                IsPlace = id => Try(() => PlaceOf(id) is Settlement s && !s.IsHideout, false),
                Ours = id => Try(() => PlaceOf(id) is Settlement s && s.MapFaction == realm, false),
                PlaceAt = id => Try(() => PlaceOf(id) is Settlement s ? At(s.GetPosition2D) : null, null),
                LordAt = id => Try(() => PartyOf(id) is MobileParty p ? At(p.GetPosition2D) : null, null),
                // an enemy nobody of ours sees is nowhere: what the task isn't told, the refusal of its order doesn't tell it either
                PartyAt = id => Try(() => Orders.PartyFor(id, out _) is MobileParty p && Known(p) ? At(p.GetPosition2D) : null, null),
                Name = NameOf,
                Id = word => Try(() => IdOf(word), null),
                ArmyOf = id => Try(() => ArmyOf(id), null),
                HostNear = id => FrontReading.Latest?.Places.Any(p => p.HostNear && Is(p.Id, id)) == true,
                Guarding = id => card == null ? 0 : card.Lords.Count(l => Is(Try(() => GuardOf(l, but), null), id)),
                GuardOf = id => Try(() => GuardOf(id, but), null),
                // one that isn't besieged; when none is free the rules let him go to any of ours, and say so beside the order (Note)
                NearestOurs = at => Try(() => Settlement.All.Where(s => s.IsFortification && s.MapFaction == realm && !s.IsUnderSiege).OrderBy(s => s.GetPosition2D.DistanceSquared(new Vec2((float)at[0], (float)at[1]))).FirstOrDefault()?.StringId, null),
                OwnOrder = name => Try(() => LieutenantWords.Own(realm?.StringId, null)(name), null),
                Influence = o => Try(() => Orders.MyInfluence(realm, o), double.NaN)
            };
            // whoever is of my clan and leads a party, a companion of mine too, who stands in no list of its heroes
            foreach (string id in Try(() => (Clan.PlayerClan?.Heroes ?? Enumerable.Empty<Hero>()).Concat(MobileParty.AllLordParties.Select(p => p?.LeaderHero)).Where(h => h != null && h.Clan == Clan.PlayerClan).Select(h => h.StringId).ToList(), new List<string>()))
                w.ClanLords.Add(id);
            return w;
        }

        // ---------- my lieutenant's answer to me: "task" ----------

        /// <summary>A message of mine to my lieutenant goes out: the last answer I had read by then, and whether I typed the words.</summary>
        internal static void Sends(int n, int read, bool typed)
        {
            Follow();
            Wrote[n] = new KeyValuePair<int, bool>(read, typed);
            InTheWindow[n] = new KeyValuePair<int, int>(Book.Showing, _on ? _proposals : 0);
            if (Realm() == null) return;
            Hands[n] = HandsNow();
            if (Hands.Count > 40) foreach (int old in Hands.Keys.OrderBy(k => k).Take(20).ToList()) Hands.Remove(old);
        }

        /// <summary>Whom of the realm I hold by hand now, and how.</summary>
        private static Dictionary<string, MyHand> HandsNow()
        {
            var now = new Dictionary<string, MyHand>(StringComparer.OrdinalIgnoreCase);
            Kingdom realm = Realm();
            if (realm != null) foreach (Hero h in MobileParty.AllLordParties.Where(p => p?.LeaderHero != null && p.MapFaction == realm).Select(p => p.LeaderHero).ToList())
                if (Try(() => HandOn(h), null) is MyHand hand && (hand.Called || hand.Order != null)) now[h.StringId] = hand;
            return now;
        }

        /// <summary>A card stands in the window now, with the answer to message n: what I order from here on is later than it.</summary>
        private static void CardStands(int n)
        {
            _cardAt = n;
            _cardHands = HandsNow();
            _cardTaken = new Dictionary<string, double>(Taken, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>What a lord has from my own hand now: an order in Party AI Controls, or a call to an army.</summary>
        private static MyHand HandOn(Hero h) => new MyHand { Order = PacLink.ByHand(h), Called = h.PartyBelongedTo != null && Orders.CalledByRuler(h.PartyBelongedTo) };

        /// <summary>
        /// Were these words typed by me? Words from a file or a battle that no answer had come to when message n went out are answered with it, so an answer to it is one to them too: by the rule for my
        /// gold (GoldBook.OnlyProposes).
        /// </summary>
        private static bool Typed(int n, bool typed) => typed && !LieutenantGold.Book.OnlyProposes(n);

        /// <summary>Have I ordered this lord since message n went out, so that its answer can't know of that?</summary>
        private static bool MineSince(string lord, int n)
        {
            if (Taken.TryGetValue(lord, out double at) && at > n) return true;
            if (!(HeroOf(lord) is Hero h) || !Hands.TryGetValue(n, out Dictionary<string, MyHand> then)) return false;
            MyHand now = Try(() => HandOn(h), null);
            then.TryGetValue(lord, out MyHand was);
            return now != null && (now.Called && was?.Called != true || now.Order != null && now.Order != was?.Order);
        }

        /// <summary>A lord I have ordered since I wrote message n isn't put on the running card by the answer to it: he stays with my order, and I read so. before: who was on the card already.</summary>
        private static void StayMine(List<string> before, int n)
        {
            foreach (string l in Book.Running.Lords.Where(l => !FrontCard.In(before, l) && MineSince(l, n)).ToList())
                if (_on) TakeOff(l, "he stays with your own order, which is later than the words that put him on the card. A word of yours brings him back", n);
        }

        /// <summary>
        /// What its answer to message n says of a front (contract handed-over, 3). mine: I wrote that message; one that only its watches or the game's refusals called for can show a card, also one with
        /// a change of its own idea, which then waits for my yes (lieutenant.task-changed), and nothing else.
        /// </summary>
        internal static void FromAnswer(JToken task, int n, bool mine)
        {
            if (task == null || task.Type == JTokenType.Null) return;
            Follow();
            Wrote.TryGetValue(n, out KeyValuePair<int, bool> wrote);
            var t = task as JObject;
            string what = (Str(t?["do"]) ?? "").ToLowerInvariant();
            try
            {
                switch (what)
                {
                    case "card": Card(t["card"] as JObject, n, mine); break;
                    case "begin" when !mine: case "agree" when !mine: case "refuse" when !mine:
                        Fault("nothing of \"" + what + "\" was done, for no words of mine asked for that answer", n, false);
                        break;
                    case "begin": Begin(t["card"] as JObject, n, mine, mine && Typed(n, wrote.Value), wrote.Key, Str(t["lords"])); break;
                    case "change": Change(t["card"] as JObject, n, mine, mine && Typed(n, wrote.Value), Str(t["lords"])); break;
                    case "take_back":
                        if (Book.Running == null) Fault("no task runs that could be taken back", n, mine);
                        else if (!mine) Fault("it isn't taken back, for only my words or the button on its card do that", n, false);
                        else TakeBack(Str(t["lords"]));
                        break;
                    case "tell":
                        string words = Str(t["words"]);
                        if (Book.Running == null) Fault("no task runs that could be told anything", n, mine);
                        else if (string.IsNullOrEmpty(words)) Fault("the answer had no words for the task", n, mine);
                        else if (!mine) Fault("the task was told nothing, for these were no words of mine", n, false);
                        else Tell(words);
                        break;
                    case "agree": Answer(t["proposals"], n, mine && Typed(n, wrote.Value), true); break;
                    case "refuse": Answer(t["proposals"], n, mine && Typed(n, wrote.Value), false); break;
                    default: Fault(what.Length > 0 ? "nothing can be done with a task that is called \"" + what + "\", only card, begin, change, agree, refuse, take_back and tell" : "\"task\" can't be read: it is an object with \"do\"", n, mine); break;
                }
            }
            catch (Exception e)
            {
                Diag.Error("what the lieutenant's answer says of a front", e);
                Fault("what the answer said of it could not be done (" + e.Message.TrimEnd('.') + ")", n, false);
            }
            LieutenantWindow.Refresh();
        }

        /// <summary>What of it didn't go: I read it, and my lieutenant is told. wake: at once, to put it right (never after such a wake, or it would go round).</summary>
        private static void Fault(string what, int n, bool wake)
        {
            LieutenantWindow.Add("(The front: " + what.TrimEnd('.').Replace("only my words", "only your words").Replace("words of mine", "words of yours") + ".)", Wrong, true);
            what = OfMyRuler(what);
            Lieutenant.TellOfFront("Your ruler's front, in your answer to message #" + n + ": " + what.TrimEnd('.').Replace("only my words", "only your ruler's words").Replace("words of mine", "words of your ruler's") + ". Your ruler has read this.", wake);
            Diag.Event("front", "not done", new { chat = n, what });
        }

        private static void Card(JObject written, int n, bool mine)
        {
            FrontCard c = FrontCard.Read(written, GameNow(), out List<string> faults);
            if (faults.Count > 0) { Fault("its card can't stand yet, so it isn't shown: " + string.Join("; ", faults), n, mine); return; }
            Away(Book.Shown, n);
            Book.Show(c, n);   // the same card with one on it whom I had ordered away is another showing: my yes from before isn't one to it
            CardStands(n);
            ShowCard(c, "A front for your lieutenant's hands. It begins with your yes, and not before:", n, "shown");
        }

        /// <summary>The card in the window and in the save's conversation, as I read it. how: "shown" while it waits for my yes, "runs" for the one that holds.</summary>
        private static void ShowCard(FrontCard c, string head, int n, string how)
        {
            string text = string.Join("\n", c.Words(GameNow()));
            LieutenantWindow.Add(head + "\n" + text, Voice, true);
            Lieutenant.Keep("front_card", text, n, say: how);
        }

        private static void Begin(JObject written, int n, bool mine, bool typed, int read, string leave)
        {
            FrontWorld w = GameNow();
            FrontCard asked = null;
            if (written != null)
            {
                asked = FrontCard.Read(written, w, out List<string> faults);
                if (faults.Count > 0) { Fault("it hasn't begun, for its card can't stand: " + string.Join("; ", faults), n, mine); return; }
            }
            if (NoInstructions() is string none) { Fault("it hasn't begun: " + none, n, false); return; }
            if (_on) MyOwnOrders();
            bool ran = _on;
            List<string> had = Book.Running?.Lords ?? new List<string>();
            FrontCard shown = Book.Shown;
            bool seen = !InTheWindow.TryGetValue(n, out KeyValuePair<int, int> was) || was.Key == Book.Showing;   // the card that waits now stood there when I wrote
            // whom I ordered in the panel, or called to an army, since that card was shown: the book leaves him out of it
            if (typed && seen) Away(shown, n);
            Book.Name = NameOf;
            string no = Book.Begin(asked, n, typed, read, Now, seen);
            Follow();
            if (no != null)
            {
                Fault("it hasn't begun: " + no, n, false);
                if (Book.Shown != null && !Book.Shown.Same(shown)) { CardStands(n); ShowCard(Book.Shown, "Its card as it is now. It waits for your yes:", n, "shown"); }
                return;
            }
            foreach (string l in Book.News())   // who isn't in it for that reason
            {
                LieutenantWindow.Add("(" + TaskName + ": " + l + ".)", Aside, true);
                Told.Add(new Said { Text = Text.When(Now) + ", " + TaskName + ": " + OfMyRuler(l) + "." });
            }
            if (ran) { CardChanged(n, had, leave); return; }   // a yes to the changed card of the task that runs already
            FrontCard c = Book.Running;
            LieutenantWindow.Add("(" + TaskName + " is in your lieutenant's hands now: " + FrontReports.Count(c.Lords.Count, "lord") + ". Click its line above to see its card, or to take it back.)", Aside, true);
            Lieutenant.Keep("front_card", string.Join("\n", c.Words(w)), n, say: "runs");
            Told.Add(new Said { Text = Text.When(Now) + ", " + TaskName + " began with your ruler's yes in message #" + n + "." });
            Diag.Event("front", "begun", new { chat = n, card = c.ToJson().ToString(Newtonsoft.Json.Formatting.None) });
            MyOwnOrders();   // what its lords are on now by my hand was so before: it isn't a later word
            Frame();
        }

        /// <summary>
        /// The lords of the card that waits whom I have ordered since it was shown to me: my yes to it is the later word for the card, and my order the later one for him, so it begins without him until I
        /// say that he comes back (FrontBook). Not one who is on the running card: he stays there or has left it already. n: the message with my yes.
        /// </summary>
        private static List<string> OrderedSince(FrontCard shown, int n)
        {
            bool Since(string lord)
            {
                if (_cardAt < 0) return MineSince(lord, n);
                if (Taken.TryGetValue(lord, out double at) && at > _cardAt && !(_cardTaken.TryGetValue(lord, out double had) && had >= at)) return true;
                _cardHands.TryGetValue(lord, out MyHand was);
                return HeroOf(lord) is Hero h && Try(() => HandOn(h), null) is MyHand now && (now.Called && was?.Called != true || now.Order != null && now.Order != was?.Order);
            }
            return shown == null ? new List<string>() : shown.Lords.Where(l => !(_on && FrontCard.In(Book.Running.Lords, l)) && (Since(l) || LeaderOf(l) is string leader && Since(leader))).ToList();
        }

        /// <summary>They leave the card that waits: the book keeps that, over a save too, and tells me so when it begins without them.</summary>
        private static void Away(FrontCard shown, int n)
        {
            Book.Name = NameOf;
            foreach (string l in OrderedSince(shown, n)) Book.Leaves(l, "you ordered him yourself");
        }

        /// <summary>The same as my lieutenant reads it.</summary>
        private static string OfMyRuler(string text) => text.Replace("you ordered him", "your ruler ordered him").Replace("you have ordered", "your ruler has ordered").Replace("a word of yours", "a word of your ruler's");

        /// <summary>Why no task can begin: its conversation has no instructions. Null when it has.</summary>
        private static string NoInstructions()
        {
            AgentConfig c = Lieutenant.Agent?.Config;
            if (c == null || new[] { c.Workspace, c.ChannelDir }.Any(d => !string.IsNullOrEmpty(d) && File.Exists(Path.Combine(d, Instructions)))) return null;
            return "the instructions for a front's conversation are missing (" + Instructions + " in the lieutenant's folder; scripts\\setup-agent.ps1 puts it there)";
        }

        /// <param name="leave">What those do whom the change takes off the card: "guard" (also when it isn't said), "keep" their orders, or "free".</param>
        private static void Change(JObject fields, int n, bool mine, bool typed, string leave)
        {
            if (_on) MyOwnOrders();
            if (Book.Running == null && Book.Shown == null) { Fault("no task runs that could be changed", n, mine); return; }
            FrontCard before = Book.Running, shown = Book.Shown;
            List<string> had = before?.Lords ?? new List<string>();
            if (before == null) Away(shown, n);
            string no = Book.Change(fields, n, typed, GameNow());
            Follow();
            if (no != null)
            {
                bool waits = Book.Shown != null && (!Book.Shown.Same(shown) || Book.Running == null && typed);   // before it begins, words of mine put the card to me anew, also when nothing else of it changes
                if (waits) CardStands(n);
                Fault("its card isn't changed yet: " + no, n, mine && !waits);
                if (waits) ShowCard(Book.Shown, "Its card as it would be. It waits for your yes:", n, "shown");
            }
            else if (!ReferenceEquals(before, Book.Running))   // the same one: it said so already
            {
                StayMine(had, n);
                if (_on) CardChanged(n, had, leave);
            }
        }

        private static void CardChanged(int n, List<string> had, string leave)
        {
            ShowCard(Book.Running, "The changed card of " + TaskName + ". It holds from now on:", n, "runs");
            Told.Add(new Said { Text = Text.When(Now) + ", the card of " + TaskName + " was changed on your ruler's word in message #" + n + "." });
            MyOwnOrders();
            if (!_on) return;
            UnderWay();
            OffTheCard(had.Where(l => !FrontCard.In(Book.Running.Lords, l) && !MyLords.Contains(l)).ToList(), (leave ?? "").Trim().ToLowerInvariant());
            Pass("(The card has changed. It stands above as it is now.)");
            Frame();
        }

        /// <summary>
        /// The orders of its lords that run or wait are judged by the changed card. One that doesn't fit ends, and its lord goes on guard like every lord whose order is over (orders.goes-on-guard); a next
        /// one that doesn't fit won't begin (NextFits). What I agreed to goes on. I read which and why, and so does the task.
        /// </summary>
        private static void UnderWay()
        {
            FrontCard card = Book.Running;
            List<string> lines = new List<string>(), tighter = new List<string>();
            foreach (FrontOrder f in Given.Where(o => o.State == FrontOrder.Waits && !o.Agreed && o.Order != null && FrontCard.In(card.Lords, o.Lord)).ToList())
            {
                int fits = Fits(f.Order, f, out string why, out JObject misfit);
                if (misfit == null) continue;
                if (fits < 0)
                {
                    Drop(f, "the changed card doesn't allow it: " + why);
                    lines.Add(f.Words + " (" + why + "), which hadn't begun");
                    continue;
                }
                lines.Add(NoMore(f.Order, misfit, why));
                f.Order = WithNext(f.Order, fits);
                f.Words = LineOf(f.Order);
            }
            foreach (string l in card.Lords)
            {
                if (!OnNow.TryGetValue(l, out FrontOrder on) || on.Agreed || !(PartyOf(l) is MobileParty p) || !(Orders.HeldBy(p) is Orders.HandOrder held) || !Holds(held, on.Order)) continue;
                JObject first = WithNext(on.Order, 0);
                int fits = Fits(on.Order, null, out string no, out JObject misfit);
                if (fits < 0)
                {
                    string why = "the changed card of its task doesn't allow it, " + no;
                    int run = held.ToolId;
                    OnNow.Remove(l);
                    if (run > 0) Background.PostFirst("an order a front's changed card ends", () => Runner.MoveEnded(run, why, false)); else Orders.EndFor(p, why, "tool done");
                    lines.Add(LineOf(first) + " (" + no + ")");
                }
                else
                {
                    if (misfit != null)
                    {
                        // for good, from the first that doesn't fit: he goes on guard when his order is over, as if none had been named
                        lines.Add(NoMore(on.Order, misfit, no));
                        on.Order = WithNext(on.Order, fits);
                        Orders.CutNext(p, fits);
                    }
                    if (Tighter(l, on, p, held.ToolId) is string now) tighter.Add(now);
                }
            }
            if (lines.Count + tighter.Count == 0) return;
            string text = "by its changed card " + (lines.Count == 0 ? "" : (lines.Count == 1 ? "this ends" : "these end") + ": " + string.Join("; ", lines) + (tighter.Count > 0 ? "; and " : "")) + string.Join("; ", tighter) + ".";
            LieutenantWindow.Add("(" + TaskName + ": " + text + ")", Aside, true);
            Told.Add(new Said { Text = Text.When(Now) + ", " + TaskName + ": " + text });
            Clock.Add(new FrontNews { Hours = Now, Kind = "order", Text = Upper(text) });
        }

        // the numbers of an order that keep to the card's limit for pulling back (contract handed-over, 1)
        private static readonly string[] Limits = { "pull_back", "give_up_odds", "bigger_ratio", "withdraw_at", "avoid_ratio", "strike_below", "raid_below" };

        /// <summary>
        /// A stricter limit on the changed card reaches an order that goes on: the held run gets those numbers, as by an adjust, and what is to come after it carries them from now on, not only from its own
        /// hour. A looser one changes nothing, for the stricter number in an order stands. What I read of it; null when nothing changes.
        /// </summary>
        private static string Tighter(string lord, FrontOrder on, MobileParty p, int run)
        {
            JObject now = FrontRules.Judge(on.Order, Book.Running, GameNow()).Order;
            string first = "\"" + LineOf(WithNext(on.Order, 0)) + "\"";
            var parts = new List<string>();
            JObject was = on.Order, will = now;
            for (int i = 0; was != null && will != null; i++, was = First(was["then"]), will = First(will["then"]))
            {
                JObject had = Whole(was), has = Whole(will);
                var numbers = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                foreach (string name in Limits)
                    if (FrontCard.Number(has.GetValue(name, StringComparison.OrdinalIgnoreCase)) is double x && !(FrontCard.Number(had.GetValue(name, StringComparison.OrdinalIgnoreCase)) is double y && Math.Abs(x - y) < 1e-9)) numbers[name] = x;
                if (numbers.Count == 0) continue;
                string limit = " the card's limit of " + string.Join(" and ", numbers.Values.Distinct().Select(x => x.ToString("0.##", Text.Inv))) + " now";
                if (i == 0)
                {
                    parts.Add(first + " carries" + limit);
                    var a = new AgentChannel.AgentOrder { File = "front-card", Index = ++_orderNo, Received = DateTime.Now, Lord = lord, Do = "adjust", Realm = Realm()?.StringId, Front = true };
                    if (run > 0) Background.PostFirst("a front's stricter limit", () => Runner.Adjust(run, numbers, a));
                    continue;
                }
                JObject next = WithNext(will, 0);
                if (string.IsNullOrWhiteSpace(Str(next["lord"]))) next["lord"] = lord;
                parts.Add((parts.Count == 0 ? first + " goes on, and " : "") + "what comes after it, " + LineOf(next) + ", carries" + limit);
                Orders.NextNumbers(p, i, numbers);
            }
            if (parts.Count == 0) return null;
            on.Order = now;
            return string.Join(", and ", parts);
        }

        /// <summary>How far an order fits the running card: -1 when it doesn't itself, else how many of its next ones do. misfit: the first that doesn't, with why; null when all of it fits.</summary>
        private static int Fits(JObject order, FrontOrder but, out string why, out JObject misfit)
        {
            why = null;
            misfit = null;
            JObject next = order;
            for (int i = 0; next != null; i++, next = First(next["then"]))
            {
                FrontVerdict v = FrontRules.Judge(WithNext(order, i), Book.Running, GameNow(but));
                if (v.Allowed) continue;
                why = (v.Why ?? "").TrimEnd('.');
                misfit = WithNext(next, 0);
                if (string.IsNullOrWhiteSpace(Str(misfit["lord"]))) misfit["lord"] = order["lord"]?.DeepClone();
                return i - 1;
            }
            return int.MaxValue;
        }

        /// <summary>An order with only so many of its next ones.</summary>
        private static JObject WithNext(JObject order, int keep)
        {
            var o = (JObject)order.DeepClone();
            JObject last = o;
            for (int i = 0; i < keep && First(last["then"]) is JObject next; i++) last = next;
            last.Remove("then");
            return o;
        }

        private static string NoMore(JObject order, JObject misfit, string why) => "after \"" + LineOf(WithNext(order, 0)) + "\" this doesn't come any more: " + LineOf(misfit) + " (" + why + ")";

        /// <summary>Is the order the game has him on still that one, and not the guard he went on by himself?</summary>
        private static bool Holds(Orders.HandOrder held, JObject order)
        {
            string at = WhereTo(order);
            return Is(held.Tool, (LieutenantWords.VerbOf(order) ?? "").Trim()) && (at.Length == 0 || held.Stops == null || held.Stops.Length == 0 || Is(held.Stops[0]?.StringId, at));
        }

        /// <summary>The lords a change of the card has taken off it don't keep the task's orders, unless I said so: like those of a task that is over (lieutenant.task-lords-after).</summary>
        private static void OffTheCard(List<string> off, string how)
        {
            if (off.Count == 0) return;
            if (how != "keep" && how != "free") how = "guard";
            List<string> mine = off.Where(Awaited).ToList(), its = off.Where(l => !Awaited(l)).ToList();
            bool one = its.Count == 1;
            string text = its.Count == 0 ? "" : FrontReports.Named(its.Select(NameOf), its.Count) + (one ? " is" : " are") + " off its card. "
                          + (how == "keep" ? (one ? "He keeps the order he has." : "They keep the orders they have.") : how == "free" ? (one ? "He goes" : "They go") + " free: the game's own AI leads " + (one ? "him." : "them.") : FrontReports.TakingBack(Stand(its)));
            if (mine.Count > 0) text = (text + " " + FrontReports.Named(mine.Select(NameOf), mine.Count) + (mine.Count == 1 ? " is off its card and goes" : " are off its card and go") + " by your own order.").Trim();
            foreach (string l in off)
            {
                OnItsOrder.Remove(l);
                OnNow.Remove(l);
                ByMyHand.Remove(l);
                if (how != "keep") After[l] = how;
            }
            LieutenantWindow.Add("(" + TaskName + ": " + text + ")", Aside, true);
            Told.Add(new Said { Text = Text.When(Now) + ", " + TaskName + ": " + text });
        }

        /// <summary>
        /// May the next order of a lord begin, at the hour it would (Orders.StartNext)? One on the card by the card as it is then, with its limit in it, whatever order he is on, but not what I agreed to;
        /// one who isn't on it goes through. why: when it may not.
        /// </summary>
        internal static bool NextFits(string lord, JObject then, out string why)
        {
            why = null;
            Follow();
            bool his = _on && lord != null && FrontCard.In(Book.Running.Lords, lord), agreed = lord != null && OnNow.TryGetValue(lord, out FrontOrder on) && on.Agreed;
            if (then == null || !his && !agreed) return true;
            var next = (JObject)then.DeepClone();
            if (string.IsNullOrWhiteSpace(Str(next["lord"]))) next["lord"] = lord;
            if (!agreed)
            {
                var first = (JObject)next.DeepClone();
                first.Remove("then");
                FrontVerdict v = FrontRules.Judge(first, Book.Running, GameNow());
                if (!v.Allowed)
                {
                    OnNow.Remove(lord);
                    why = "the card of its task doesn't allow it: " + (v.Why ?? "").TrimEnd('.');
                    return false;
                }
                if (v.Order != null) foreach (JProperty p in v.Order.Properties()) if (p.Name != "lord") then[p.Name] = next[p.Name] = p.Value.DeepClone();
            }
            OnNow[lord] = new FrontOrder { Lord = lord, Order = next, Agreed = agreed, State = FrontOrder.Taken, Hours = Now };
            return true;
        }

        /// <summary>The game has taken an order of the task: this is what its lord is on now. A number of the order he holds, or lords added to his army, change nothing of that.</summary>
        private static void IsOnNow(FrontOrder f)
        {
            string verb = (LieutenantWords.VerbOf(f.Order) ?? "").Trim().ToLowerInvariant();
            if (verb != "adjust" && verb != "boost" && verb != "add" && verb != "release") OnNow[f.Lord] = f;
            else if (verb == "adjust" && OnNow.TryGetValue(f.Lord, out FrontOrder on) && on.Order != null)
            {
                // the new numbers of the order he holds: a limit it has made stricter by itself isn't loosened when the card changes (UnderWay)
                JObject numbers = Whole(f.Order), order = Whole((JObject)on.Order.DeepClone());
                foreach (JProperty p in numbers.Properties()) if (!LookedAt.Contains(p.Name) && FrontCard.Number(p.Value) is double x) { order.Property(p.Name, StringComparison.OrdinalIgnoreCase)?.Remove(); order[p.Name] = x; }
                on.Order = order;
            }
            OnItsOrder.Add(f.Lord);
        }

        /// <summary>Words of mine for the task: they go to it at once, and a question that stood in the window is answered.</summary>
        private static void Tell(string words)
        {
            bool settles = _question != null;
            _question = null;
            LieutenantWindow.Add("(Passed on to " + TaskName + ": \"" + words + "\")", Aside, false);
            Pass(words, settles);
            Frame();
        }

        private static void Pass(string words, bool settles = false)
        {
            Words.Add(new Said { Text = words, Settles = settles });
            if (_ask != "begin") _ask = "words";
        }

        // ---------- each frame ----------

        /// <summary>
        /// One frame on the game's thread: what I did with its lords myself, the news of the hours that have run, whether an answer is overdue, whether it is time to look, how fast the game goes
        /// meanwhile, and the lords who still go behind walls after a task that is over.
        /// </summary>
        public static void Frame()
        {
            if (Campaign.Current == null || !Bridge.Running || Background.HelperBehind) return;
            try
            {
                DateTime real = Real();
                Follow();
                if (_on && Lieutenant.Agent != null)
                {
                    MyOwnOrders();
                    Hear();
                    if (_on) Ask(real);
                }
                FrontPace.Frame(_on && Clock.DangerWaits(real), Clock.Danger);
                if (After.Count > 0) AfterTheTask();
            }
            catch (Exception e) { Diag.Error("the front in the lieutenant's hands", e); }
        }

        /// <summary>
        /// The news of the hours that have run since the last look at them. After a load a danger that was open at the save waits on with its own words, once an hour of the game that goes on has been
        /// read (lieutenant.task-with-the-save, lieutenant.news-none-lost).
        /// </summary>
        private static void Hear()
        {
            FrontView v = FrontReading.Latest;
            if (_atLoad && (v != null && !ReferenceEquals(v, _picture) || Now >= _loadedAt + 2 || (Real() - _loadedReal).TotalSeconds >= FrontClock.WaitsSeconds))   // read since the load; while the game stands still, when the answer awaited at the save would be overdue
            {
                _atLoad = false;
                _picture = null;
                foreach (FrontNews k in FromSave)
                {
                    if (!Stands(k, v)) k.Danger = false;   // over since: it is told, but nothing hurries
                    Clock.Add(k);
                }
                FromSave.Clear();
            }
            foreach (FrontNews n in FrontReading.News()) Clock.Add(n);
        }

        /// <summary>Does this danger still stand in that hour's picture? Not known without one: taken as yes.</summary>
        private static bool Stands(FrontNews n, FrontView v)
        {
            if (v == null) return true;
            if (n.Kind == "siege") return v.Places.Any(p => Is(p.Id, n.Place) && p.Besieged && !p.BesiegedByUs);
            double limit = Book.Running?.PullBack ?? FrontWakes.PullsBack;
            return v.Lords.Any(l => (Is(l.Id, n.Lord) || n.Place != null && Is(l.Besieging, n.Place)) && (n.Kind == "battle" ? l.InBattle : l.Near > 0 && l.Near >= limit * l.Strength));
        }

        /// <summary>Is it time to look? The clock says so, or something that doesn't wait for it: its beginning, my words, a change that came while an answer was on its way.</summary>
        private static void Ask(DateTime real)
        {
            if (_atLoad && _ask != "begin" && _ask != "words") return;   // until an hour has run the realm's picture is that of the game that was left
            if (Clock.Overdue(real)) Clock.Failed(real);   // the first time it is asked once more, the second time it is given up
            string why = null;
            if (_ask == "load") why = "again";
            else if (_ask == "changed")   // those kept for danger are for danger here too (lieutenant.task-used-up)
            {
                bool danger = Clock.DangerWaits(real);
                if (Clock.Left(real) > (danger ? 0 : FrontClock.KeptForDanger)) why = danger ? "danger" : "news";
            }
            else why = _ask;
            if (why != null) _ask = null; else why = Clock.Due(Now, real) ?? (ReportDue(real) ? Clock.Waiting.Any() ? "news" : "quiet" : null);
            if (Clock.GaveUp())
            {
                Log(TaskName + ": no answer came, though it was asked twice. Its lords go on by their orders, and it is asked again with its next news.");
                Diag.Event("front", "no answer", new { task = Book.Running.Name });
            }
            if (Clock.UsedUp(real)) Log(TaskName + ": the answers of this hour of real time are used up. Its lords go on by their orders until the hour is over.");
            if (why != null) Send(why, real);
        }

        /// <summary>The days of the card are over since its last report: it is asked for one then, once, and not only with its next look.</summary>
        private static bool ReportDue(DateTime real)
        {
            double last = LastReport();
            if (_reportDue || last == _dueFor || !FrontReports.Due(Book.Running.ReportDays, last, Now, Enumerable.Empty<FrontNews>()) || Clock.Left(real) <= FrontClock.KeptForDanger) return false;
            Look newest = Looks.Values.Where(l => l.Term == _term).OrderByDescending(l => l.N).FirstOrDefault();
            return newest == null || newest.Answered || (real - _sentReal).TotalSeconds >= FrontClock.WaitsSeconds;   // else the answer to the last one is still awaited
        }

        private static double LastReport() => double.IsNaN(_lastReport) ? Book.Running.Since : _lastReport;

        // ---------- a message to the task ----------

        /// <summary>A message with this number goes out in this game: its answer is then this game's, and no other.</summary>
        public static void Sent(int n) => Sent(n, "news", null);

        private static Look Sent(int n, string kind, List<FrontNews> news)
        {
            Follow();
            if (_next >= 0) _next = Math.Max(_next, n + 1);
            string campaign = Bridge.CampaignId ?? "";
            Highest[campaign] = Math.Max(Highest.TryGetValue(campaign, out int h) ? h : 0, n);
            if (Looks.TryGetValue(n, out Look had)) return had;
            return Looks[n] = new Look { N = n, Kind = kind, Term = _term, News = news ?? Clock.Waiting.ToList() };
        }

        /// <summary>The next number: from 1 on for each campaign, and never one that was used before, whatever save is loaded.</summary>
        private static int NextNumber()
        {
            string campaign = Bridge.CampaignId ?? "", file = Path.Combine(Paths.Data(Bridge.CampaignId), "lieutenant", "front.number");
            if (_next < 0)
            {
                int kept = 0;
                try { if (File.Exists(file)) int.TryParse(File.ReadAllText(file).Trim(), out kept); }
                catch (Exception e) { Diag.Swallowed("reading the number of a front's last message", e); }
                _next = Math.Max(kept, Highest.TryGetValue(campaign, out int h) ? h : 0) + 1;
            }
            int n = _next++;
            Background.Post("the number of a front's message", () => Files.Overwrite(file, n.ToString(Text.Inv)));
            return n;
        }

        private static void Send(string kind, DateTime real)
        {
            RealmAgent lt = Lieutenant.Agent;
            Kingdom realm = Realm();
            FrontCard card = Book.Running;
            if (lt == null || realm == null || card == null) return;
            double hours = Now;
            List<FrontNews> news = Clock.Take();
            Clock.Looked(hours, real);
            int n = NextNumber();
            Look look = Sent(n, kind, news);
            _sentReal = real;
            if (FrontReports.Due(card.ReportDays, LastReport(), hours, Enumerable.Empty<FrontNews>())) _dueFor = LastReport();
            look.Due = _reportDue = _reportDue || _reportOwed || FrontReports.Due(card.ReportDays, LastReport(), hours, news);
            _reportOwed = false;
            foreach (Said w in Words) if (w.In < 0) w.In = n;
            // the card as an answer writes it, with the hour it was handed over: another one of the same name is another task
            JObject written = card.ToJson();
            written["since"] = card.Since;
            Dictionary<string, string> names = card.Lords.Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(l => l, NameOf, StringComparer.OrdinalIgnoreCase);
            var chat = new
            {
                Number = n, Kind = kind, Date = Text.When(hours), Hours = hours, Campaign = Bridge.CampaignId, Realm = realm.StringId, RealmName = Names.Faction(realm), Ruler = Names.Hero(Hero.MainHero), LoadId = Bridge.LoadId,
                LoadedAt = double.IsNaN(Bridge.LoadedAt) ? (double?)null : Bridge.LoadedAt, SaveHistory = Brain.History?.ForAgent(), Run = RunTags.Id, Arm = RunTags.Arm,
                Card = written, CardWords = card.Words(GameNow()), News = news.Select(FrontReports.News).ToList(), Words = Words.Select(w => w.Text).ToList(), Orders = Became(),
                Proposals = Given.Where(o => o.State == FrontOrder.Asked).Select(o => new { o.Number, Text = o.Number + ": " + o.Words + Why(o) }).ToList(), Question = _question, ReportDue = look.Due, AnswersLeft = Clock.Left(real)
            };
            // what the game's side knows of them at once, for a message before the realm's first hour
            List<string> lords = card.Lords.Select(l => names[l] + " [" + l + "]: " + (PartyOf(l) is MobileParty p ? "leads a party. " + (Orders.HeldBy(p) is Orders.HandOrder o ? "Order: " + (o.ToolText ?? o.Tool ?? o.Verb) + "." : "No order of yours.") : "leads no party now.")).ToList();
            FrontView view = FrontReading.Latest;
            FrontCard copy = card.Copy();
            string logged = kind + (news.Count > 0 ? ": " + string.Join(" | ", news.Select(x => x.Text)) : "") + (Words.Count > 0 ? " (words: " + string.Join(" | ", Words.Select(w => w.Text)) + ")" : "");
            int load = _load;
            Background.Post("a look for the front in the lieutenant's hands", () =>
            {
                if (load != _load) return;   // another game was loaded: nobody waits for it
                try { Brain.LieutenantPapersNow(lt); }
                catch (Exception e) { Diag.Error("the realm's report for the front", e); }
                Channel ch = Channel;
                var area = new List<string>();
                Snapshot v = lt.Latest;
                if (v?.Watched != null && v.WatchedSees != null)
                    try
                    {
                        Tools.World w = Runner.WorldFor(v);
                        lords = FrontReports.Lords(w, copy.Lords, id => names.TryGetValue(id, out string name) ? name : id);
                        area = FrontReports.Area(w, copy, view, FrontRules.Around);
                    }
                    catch (Exception e) { Diag.Error("how the front stands, for the lieutenant", e); }
                CopyReport(lt.Channel.Dir, ch.Dir);
                JObject o = Json.Raw(Json.Line(chat));
                o["lords"] = new JArray(lords);
                o["area"] = new JArray(area);
                ch.EnsureWatcher();   // its answer is seen as it comes
                ch.WriteChat(n, o, logged);
            });
            Diag.Count("front:messages");
            Diag.Event("front", "asked", new { chat = n, kind, news = news.Count, danger = news.Any(x => x.Danger), words = Words.Count, report_due = look.Due });
        }

        private static string Why(FrontOrder o) => string.IsNullOrWhiteSpace(o.Why) ? "" : " (" + o.Why.Trim().TrimEnd('.') + ")";

        /// <summary>The realm's report of that hour beside its message (helper's thread): the one my lieutenant has, just written anew where a newer hour was there.</summary>
        private static void CopyReport(string from, string to)
        {
            try
            {
                string f = Path.Combine(from, "report.txt");
                if (!File.Exists(f)) return;
                using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs, System.Text.Encoding.UTF8)) Files.Overwrite(Path.Combine(to, "report.txt"), sr.ReadToEnd());
            }
            catch (Exception e) { Diag.Swallowed("the realm's report beside a front's message", e); }
        }

        /// <summary>What became of the orders it gave before: all of its last answer that had any, those that still wait, and the others of the last days.</summary>
        private static List<string> Became()
        {
            List<FrontOrder> all = Given.Where(o => o.State != FrontOrder.Asked).ToList();
            int last = all.Select(o => o.Chat).DefaultIfEmpty(-1).Max();
            List<FrontOrder> told = all.Where(o => o.Chat == last || o.State == FrontOrder.Waits || Now - o.Hours <= OrdersTold).ToList();
            return told.Skip(Math.Max(0, told.Count - ToldAtMost)).Select(o => FrontReports.Became(o, PartyOf(o.Lord) is MobileParty p ? Orders.HeldBy(p)?.ToolId ?? 0 : 0)).ToList();
        }

        // ---------- its answer ----------

        // answers that couldn't be read, by file: each is told of once (helper's thread)
        private static readonly HashSet<string> Broken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Helper's thread: one answer (front\orders\chat-N.json), handed to the game's thread. False when it can't be read, and why.</summary>
        public static bool ReadAnswer(string path, string realm, out string trouble)
        {
            trouble = null;
            JObject a;
            int n;
            try
            {
                string text;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs, System.Text.Encoding.UTF8)) text = sr.ReadToEnd();
                a = JObject.Parse(text);
                n = a["chat"] is JValue v && int.TryParse(v.ToString(Text.Inv), out int said) ? said : throw new FormatException("it doesn't say which message it answers");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { trouble = e.Message; return false; }
            catch (Exception e) when (e is Newtonsoft.Json.JsonException || e is FormatException || e is InvalidCastException || e is ArgumentException || e is OverflowException)
            {
                trouble = e.Message;
                // it is moved in whole, so what can't be read now can't be read later: the task is asked once more (lieutenant.task-no-answer)
                if (OrderRules.ChatOf(path) is int of && Broken.Add(path + " " + File.GetLastWriteTimeUtc(path).Ticks)) Background.ToUi.Enqueue(() => NoUse(of, "it can't be read"));
                return false;
            }
            Diag.Event("front", "answer file", new { file = Path.GetFileName(path), chat = n, orders = (a["orders"] as JArray)?.Count, proposed = (a["propose"] as JArray)?.Count });
            Background.ToUi.Enqueue(() => OnAnswer(a, n, realm));
            return true;
        }

        /// <summary>A newer message is on its way to the task.</summary>
        private static bool NewerOut(int n) => Looks.Values.Any(l => l.N > n && !l.Answered && l.Term == _term);

        /// <summary>An answer that holds nothing: as if none had come.</summary>
        private static void NoUse(int n, string why)
        {
            if (!Looks.TryGetValue(n, out Look look) || look.Answered || look.Term != _term) return;
            Diag.Event("front", "no use", new { chat = n, why });
            if (!NewerOut(n)) Clock.Failed(Real());
        }

        /// <summary>An answer nothing of which is taken: to a message of another load, to one that is answered, or of a task that is over. The task reads so in its receipts.</summary>
        private static void Leave(int n, string why)
        {
            string line = "file chat-" + n + ".json: NOT TAKEN. " + why + ", so nothing in it was carried out.";
            Background.Post("a front's answer that isn't taken", () => Channel.Event(line));
            Diag.Count("front:answers not taken");
            Diag.Event("front", "answer not taken", new { chat = n, why });
        }

        private static void OnAnswer(JObject a, int n, string realmId)
        {
            Follow();
            // the numbers begin at 1 in each campaign, and a load of an earlier save can bring one back: the file says whose it is
            string campaign = Str(a["campaign"]), of = Str(a["load_id"]);
            if (campaign != null && campaign != (Bridge.CampaignId ?? "")) { Leave(n, "It is of another campaign"); return; }
            if (of != null && of != (Bridge.LoadId ?? "")) { Leave(n, "It is from before the game was loaded again"); return; }
            if (!Looks.TryGetValue(n, out Look look)) { Leave(n, "It answers message #" + n + ", which this game has not sent (one from before a load belongs to the game that was left)"); return; }
            if (look.Answered)
            {
                if (!look.Told) Leave(n, "Message #" + n + " has been answered already");
                look.Told = true;
                return;
            }
            if (!_on || look.Term != _term)
            {
                look.Answered = look.Told = true;
                Leave(n, "The task it is of is over");
                return;
            }
            if (Looks.Values.Any(l => l.Term == _term && l.Answered && l.N > n))
            {
                look.Answered = look.Told = true;
                Leave(n, "A message written after #" + n + " has been answered already, and that answer knew more");
                return;
            }
            string failed = Str(a["failed"])?.ToLowerInvariant();
            if (failed == "true" || failed == "yes" || failed == "1") { NoUse(n, "it failed"); return; }
            look.Answered = true;
            _beginning = false;
            Clock.Settled(look.News);
            SinceReport.AddRange(look.News.Where(x => x.Kind != "quiet" && !SinceReport.Contains(x)));
            if (!NewerOut(n)) { Clock.Answered(); _reportDue = false; }   // else that one is still waited for
            Words.RemoveAll(w => w.In >= 0 && w.In <= n);
            MyOwnOrders();
            if (!_on) return;   // its last lord was mine by then
            Hear();
            string say = Str(a["say"]), detail = Str(a["detail"]), ask = Str(a["ask"]), ended = Str(a["ended"]);
            if (Is(ended, "false")) ended = null;
            // only the first line stands in the message log (lieutenant.task-report-where)
            if (say != null && say.IndexOf('\n') is int end && end >= 0)
            {
                detail = string.Join("\n", new[] { say.Substring(end + 1).Trim(), detail }.Where(x => !string.IsNullOrEmpty(x)));
                say = say.Substring(0, end).Trim();
            }
            bool over = !string.IsNullOrEmpty(ended);
            var fresh = new List<FrontOrder>();
            if (!over)
            {
                TakeOrders(a["orders"] as JArray ?? (a["orders"] is JObject one ? new JArray(one) : new JArray()), look, realmId, fresh);
                FrontWorld w = GameNow();
                int index = (a["orders"] as JArray)?.Count ?? 0;   // counted on after its orders, for the receipts
                foreach (JObject o in (a["propose"] as JArray ?? new JArray()).OfType<JObject>())
                {
                    // as it would be given on my yes: with the card's limit and with ids (lieutenant.task-limit-in-orders)
                    JObject given = FrontRules.Judge(o, Book.Running, w).Order ?? o;
                    Asks(new FrontOrder { Chat = n, Index = ++index, Lord = LordOf(given), Words = LineOf(given), Hours = Now, Order = given, Written = o }, Str(o["why"]), fresh);
                }
            }
            // what an answer asks isn't put to me anew when words of mine that it hasn't read settled a question: every answer says what is still open, so the one to those words says it again if it is
            if (Words.Any(w => w.Settles && (w.In < 0 || w.In > n))) ask = _question;
            bool asksNew = !string.IsNullOrEmpty(ask) && ask != _question;
            _question = string.IsNullOrEmpty(ask) ? null : ask;   // none any more: it has settled itself (lieutenant.task-needs-me)
            Forget();
            if (over) { Finish(ended, "guard", string.IsNullOrEmpty(say) ? "it is over: " + ended : say, detail); return; }
            bool yes = fresh.Any(o => o.State == FrontOrder.Asked);
            // a report that is due and isn't there is made here, out of the game's own news (lieutenant.task-reports)
            bool asksOnly = string.IsNullOrEmpty(say) && (asksNew || yes);
            if (asksOnly) say = asksNew ? "it asks you: " + ask : "it asks for your yes."; else if (string.IsNullOrEmpty(say) && look.Due) { say = FrontReports.Own(SinceReport, Leading(), Men()); detail = FrontReports.Rest(SinceReport); }
            if (!string.IsNullOrEmpty(say)) Reports(say, detail, fresh, asksNew ? ask : null, !asksOnly);
            else if (fresh.Count > 0) Did(FrontReports.With(fresh));
            LieutenantWindow.Refresh();
            Diag.Event("front", "answered", new { chat = n, say, orders = fresh.Count(o => o.State == FrontOrder.Waits), proposed = fresh.Count(o => o.State == FrontOrder.Asked), dropped = fresh.Count(o => o.State == FrontOrder.Dropped), ask });
        }

        private static string LineOf(JObject o) => Try(() => LieutenantWords.Line(o, LieutenantWords.Own(Lieutenant.Agent?.Realm, null)), o.ToString(Newtonsoft.Json.Formatting.None));

        /// <summary>The one of these lords a word names, by his id or by his name; null for none.</summary>
        private static string Meant(IEnumerable<string> lords, string word)
        {
            string w = FrontCard.Clean(word ?? "");
            if (w.Length == 0) return null;
            List<string> all = lords.ToList();
            return all.FirstOrDefault(l => Is(l, w)) ?? all.FirstOrDefault(l => Text.Plain(NameOf(l)) == Text.Plain(w));
        }

        private static string LordOf(JObject o) => Meant(Book.Running?.Lords ?? new List<string>(), Str(o?["lord"])) ?? FrontCard.Clean(Str(o?["lord"]) ?? "");

        /// <summary>
        /// The orders of an answer (lieutenant.task-alone): each by itself held back when its place or army has changed since the message was written, or when the card or the rules don't allow it (then
        /// it is a proposal to me); the others wait for the clock like every order.
        /// </summary>
        private static void TakeOrders(JArray orders, Look look, string realmId, List<FrontOrder> fresh)
        {
            if (orders.Count == 0) return;
            FrontWorld w = GameNow();
            FrontCard card = Book.Running;
            var sent = new FrontSent();
            List<FrontNews> since = Since(look);
            var go = new List<KeyValuePair<FrontOrder, AgentChannel.AgentOrder>>();
            void Add(FrontOrder f) { Given.Add(f); fresh.Add(f); }
            for (int i = 1; i <= orders.Count; i++)
            {
                var o = orders[i - 1] as JObject;
                var f = new FrontOrder { Chat = look.N, Index = i, Order = o, Written = o, Lord = LordOf(o), Words = o == null ? "an order that isn't written as one" : LineOf(o), Hours = Now };
                if (o == null) { Add(f); Refuse(f, "it isn't written as an order: each is an object of its own", true); continue; }
                if (since.FirstOrDefault(c => Touches(o, c)) is FrontNews changed) { Add(f); Changed(f, look, changed); continue; }
                FrontVerdict v = FrontRules.Judge(o, card, w, sent);
                f.Order = v.Order ?? o;   // with the card's limit and with ids; so it would be given on my yes too
                f.Words = LineOf(f.Order);
                if (!v.Allowed) { NotAllowed(f, v.Why, fresh); continue; }
                Note(f, v);
                Add(f);
                AgentChannel.AgentOrder order;
                try { order = ForDoor(f, realmId); }
                catch (Exception e) when (e is ArgumentException || e is FormatException || e is InvalidCastException || e is OverflowException) { Refuse(f, "it could not be read (" + e.Message.TrimEnd('.') + ")", true); continue; }
                f.Lord = LordOf(f.Order);
                go.Add(new KeyValuePair<FrontOrder, AgentChannel.AgentOrder>(f, order));
            }
            List<AgentChannel.AgentOrder> together = go.Select(x => x.Value).ToList();
            int term = _term;
            foreach (KeyValuePair<FrontOrder, AgentChannel.AgentOrder> x in go)
            {
                x.Value.Siblings = together;
                Background.ToMain.Enqueue(() => Give(x.Key, x.Value, look, term), x.Value);
            }
            Diag.Count("front:orders", go.Count);
        }

        /// <summary>What the rules say beside an order they allow: the task reads it with what became of the order, and I with this report or the next, once.</summary>
        private static void Note(FrontOrder f, FrontVerdict v)
        {
            if (string.IsNullOrWhiteSpace(v.Note) || v.Note == f.Note) return;
            f.Note = v.Note;
            if (!ForReport.Contains(v.Note)) ForReport.Add(v.Note);
        }

        /// <summary>The order as the game's door takes it, made of the verdict's own text (FrontVerdict.Order), its next ones too: with the card's limit and with ids. Never of what the answer wrote.</summary>
        /// <param name="yes">The message with my yes to it; null for an order that needed none.</param>
        private static AgentChannel.AgentOrder ForDoor(FrontOrder f, string realmId, int? yes = null)
        {
            JObject cut = LieutenantWords.Cut(f.Order, LieutenantWords.Own(realmId, null), out JToken next, out string never);
            AgentChannel.AgentOrder order = AgentChannel.OrderFrom(cut, null, -1, "chat-" + f.Chat + ".json");
            if (next != null) f.Why = "its next order, " + LieutenantWords.Called(next) + ", was left out: " + never;
            order.Index = f.Index;
            order.Realm = realmId;
            order.Front = true;
            // as old as my yes to it, or else as the words of mine that put its lords on the card: what I do with one of them afterwards is the later word (orders.later-word)
            order.Of = "chat-" + (yes ?? new[] { f.Lord }.Concat(FrontCard.Listed(f.Order["lords"])).Select(CameWith).Min()) + ".json";
            return order;
        }

        /// <summary>What has happened since a message was written: the news of later ones, and what waits for the next.</summary>
        private static List<FrontNews> Since(Look look) => Looks.Values.Where(l => l.N > look.N && l.Term == look.Term).SelectMany(l => l.News).Concat(Clock.Waiting).Where(n => !look.News.Contains(n)).Distinct().ToList();

        /// <summary>Is the order for a place that was besieged, won or lost, or for an army that was attacked or reached its limit (lieutenant.task-changed-meanwhile)? Not one whose fight is over, or who began it himself.</summary>
        private static bool Touches(JObject order, FrontNews n)
        {
            bool place = n.Kind == "siege" || n.Kind == "place", army = n.Kind == "battle" && n.Danger || n.Kind == "limit";
            if (!place && !army) return false;
            List<string> words = order.DescendantsAndSelf().OfType<JProperty>().Where(p => p.Name != "why" && p.Name != "do" && !(p.Value is JObject)).SelectMany(p => FrontCard.Listed(p.Value)).ToList();
            bool Named(string id) => id != null && words.Any(x => Is(x, id) || Text.Plain(x) == Text.Plain(NameOf(id)));
            if (place || n.Lord == null) return Named(n.Place);
            if (Named(n.Lord)) return true;
            Army of = PartyOf(n.Lord)?.Army;
            return of != null && Book.Running.Lords.Any(l => PartyOf(l)?.Army == of && Named(l));
        }

        /// <summary>Not given, for its place or army isn't as it was; the task is asked anew with what changed.</summary>
        private static void Changed(FrontOrder f, Look look, FrontNews what)
        {
            Drop(f, "after message #" + look.N + " was written: " + (what.Text ?? "").TrimEnd('.'));
            if (_ask == null && Clock.Waiting.Contains(what)) _ask = "changed";   // one that a newer message has told it already needs no other
        }

        private static void Drop(FrontOrder f, string why)
        {
            f.State = FrontOrder.Dropped;
            f.Why = why;
            Line(f, "NOT GIVEN. " + Upper(why));
        }

        private static void NotAllowed(FrontOrder f, string why, List<FrontOrder> fresh)
        {
            Line(f, "NOT GIVEN. " + Upper((why ?? "it isn't allowed").TrimEnd('.')) + ". It is a proposal to your ruler now");
            Asks(f, why, fresh);
        }

        /// <summary>
        /// Its turn has come and the clock runs. Until now the task may have been taken back, its lord may have become mine, its place may have fallen: it is looked at again as if it were
        /// written now.
        /// </summary>
        private static void Give(FrontOrder f, AgentChannel.AgentOrder order, Look look, int term)
        {
            if (f.State != FrontOrder.Waits) return;   // a changed card has ended it before its turn
            Follow();
            if (_on && term == _term) { MyOwnOrders(); Hear(); }
            if (!_on || term != _term) { Drop(f, "the task was over before its turn came"); return; }
            if (!FrontCard.In(Book.Running.Lords, f.Lord)) { Drop(f, NameOf(f.Lord) + " is off the card since"); return; }
            if (Since(look).FirstOrDefault(c => Touches(f.Order, c)) is FrontNews changed) { Changed(f, look, changed); return; }
            FrontVerdict v = FrontRules.Judge(f.Order, Book.Running, GameNow(f));
            if (!v.Allowed)
            {
                Given.Remove(f);
                var fresh = new List<FrontOrder>();
                NotAllowed(f, v.Why, fresh);
                if (fresh.Count > 0) Reports("it asks for your yes.", null, fresh, null, false);
                return;
            }
            f.Order = v.Order ?? f.Order;
            Note(f, v);
            ToTheDoor(f, order, null);
        }

        /// <summary>An order of the task goes to the game, made anew: the card may have changed since it was taken, and the limit in it now is the one that counts. yes: the message with my yes to it.</summary>
        private static void ToTheDoor(FrontOrder f, AgentChannel.AgentOrder order, int? yes)
        {
            AgentChannel.AgentOrder now;
            try { now = ForDoor(f, order.Realm, yes); }
            catch (Exception e) when (e is ArgumentException || e is FormatException || e is InvalidCastException || e is OverflowException) { Refuse(f, "it could not be read (" + e.Message.TrimEnd('.') + ")", true); return; }
            now.Received = order.Received;
            now.Siblings = order.Siblings;
            order = now;
            if (GivenForTest != null) { f.State = FrontOrder.Taken; IsOnNow(f); GivenForTest(order); return; }
            Orders.FromAgent(order, (status, reason) =>
            {
                if (status == "refused") { Refuse(f, reason, false); return; }
                f.State = FrontOrder.Taken;
                f.Run = order.ToolRun;
                if (status == "checked") f.Why = reason;
                IsOnNow(f);
            }, refused => Clock.Add(new FrontNews { Hours = Now, Kind = "order", Lord = f.Lord, Text = f.Words + ": " + refused.TrimEnd('.') + "." }));
        }

        /// <summary>The game won't have it. That is news for the task, which took it for given.</summary>
        private static void Refuse(FrontOrder f, string why, bool line)
        {
            f.State = FrontOrder.Refused;
            f.Why = why;
            if (line) Line(f, "REFUSED. " + Upper(why));   // the door writes a receipt of its own
            Clock.Add(new FrontNews { Hours = Now, Kind = "order", Lord = f.Lord, Text = "The game refused " + (f.Agreed ? "the order your ruler said yes to, " : "your order ") + "\"" + f.Words + "\": " + (why ?? "").TrimEnd('.') + "." });
            if (!f.Reported) return;
            // I read of it in a report as given, or said yes to it: now I read that it wasn't, and the next report is due (lieutenant.task-report-true)
            f.Reported = false;
            string text = TaskName + ": the game refused " + (f.Agreed ? "what you said yes to, " : "an order that the last report named, ") + f.Words + ": " + (why ?? "").TrimEnd('.') + ".";
            LieutenantWindow.Add("(" + text + ")", f.Agreed ? Wrong : Aside, f.Agreed);
            Lieutenant.Keep("front", "(" + text + ")", say: text);
            Told.Add(new Said { Text = Text.When(Now) + ", " + text });
            _reportOwed = true;
        }

        /// <summary>A line in the task's receipts for an order that never reached the game's door.</summary>
        private static void Line(FrontOrder f, string what)
        {
            string line = "chat-" + f.Chat + ".json order " + f.Index + " (" + f.Lord + " " + (LieutenantWords.VerbOf(f.Order) ?? "?") + "): " + what.TrimEnd('.') + ".";
            Background.Post("a front's order that isn't given", () => Channel.Event(line));
        }

        /// <summary>A proposal of the task: it waits for my yes in words. The very same one that waits already isn't told again.</summary>
        private static void Asks(FrontOrder f, string why, List<FrontOrder> fresh)
        {
            JToken Bare(JObject o) { var b = (JObject)o.DeepClone(); b.Remove("why"); return b; }
            f.State = FrontOrder.Asked;
            f.Why = why;
            // I have said yes to it, and it still waits for the clock
            if (Given.Any(o => o.Agreed && o.State == FrontOrder.Waits && SameOrder(f.Order, o.Order))) return;
            FrontOrder same = Given.FirstOrDefault(o => o.State == FrontOrder.Asked && o.Order != null && f.Order != null && JToken.DeepEquals(Bare(o.Order), Bare(f.Order)));
            if (same != null) { same.Why = why ?? same.Why; same.Hours = f.Hours; return; }
            // a newer one takes the place of the last for the same lord, when both say what he is to do; gifts, buildings and other realms have no lord of the card
            if (Moves(f.Order) && FrontCard.In(Book.Running?.Lords ?? new List<string>(), f.Lord)) Given.RemoveAll(o => o.State == FrontOrder.Asked && o.Chat != f.Chat && Is(o.Lord, f.Lord) && Moves(o.Order));
            f.Number = ++_proposals;
            Given.Add(f);
            fresh.Add(f);
        }

        /// <summary>The oldest orders and messages are let go, and a proposal I have let lie for days.</summary>
        private static void Forget()
        {
            Given.RemoveAll(o => o.State == FrontOrder.Asked && Now - o.Hours > AsksFor);
            int over = Given.Count - OrdersKept;
            if (over > 0) foreach (FrontOrder o in Given.Where(o => o.State != FrontOrder.Waits).OrderBy(o => o.State == FrontOrder.Asked).ThenBy(o => o.Hours).Take(over).ToList()) Given.Remove(o);
            if (Looks.Count > 400) foreach (int old in Looks.Keys.OrderBy(k => k).Take(200).ToList()) Looks.Remove(old);
        }

        /// <summary>Is the next order of this lord one of the task's (Orders.StartNext)? Then it is answered in the task's receipts.</summary>
        internal static bool IsIts(string lord) => _on && lord != null && OnItsOrder.Contains(lord);

        // ---------- what I read ----------

        private static int Leading() => Book.Running?.Lords.Count(l => PartyOf(l) != null) ?? 0;
        private static int Men() => Book.Running?.Lords.Sum(l => Try(() => PartyOf(l)?.MemberRoster?.TotalManCount ?? 0, 0)) ?? 0;

        /// <summary>A report: its first line in the game's message log, the whole of it in my lieutenant's window (lieutenant.task-report-where). The game doesn't stop for it.</summary>
        /// <param name="stands">It says how the front stands, so it goes into the window's line.</param>
        private static void Reports(string say, string detail, List<FrontOrder> fresh, string ask, bool stands = true)
        {
            string first = TaskName + ": " + say.Trim();
            List<string> facts = FrontReports.With(fresh);
            foreach (FrontOrder o in fresh.Where(o => o.State == FrontOrder.Waits).Take(FrontReports.MostNamed)) o.Reported = true;
            facts.AddRange(ForReport.Select(l => Upper(l.TrimEnd('.')) + "."));
            ForReport.Clear();
            if (ask != null && !say.Contains(ask)) facts.Add("It asks you: " + ask);
            LieutenantWindow.Add(first, Voice, false);
            if (!string.IsNullOrEmpty(detail)) LieutenantWindow.Add(detail, Voice, false);
            foreach (string l in facts) LieutenantWindow.Add("(" + l + ")", Aside, false);
            Shout(first, Voice);
            string whole = string.Join("\n", new[] { first, detail }.Concat(facts.Select(l => "(" + l + ")")).Where(x => !string.IsNullOrEmpty(x)));
            Lieutenant.Keep("front", whole, say: first);
            Told.Add(new Said { Text = Text.When(Now) + ", " + whole });
            _lastReport = Now;
            if (stands) { _lastSaid = say.Trim(); SinceReport.Clear(); }
            Diag.Count("front:reports");
        }

        /// <summary>What it did without a report: I needn't read it as it happens, but my lieutenant knows it when I ask.</summary>
        private static void Did(List<string> facts)
        {
            if (facts.Count > 0) Told.Add(new Said { Text = Text.When(Now) + ", " + TaskName + ": " + string.Join(" ", facts) + " (Your ruler had no report of it.)" });
        }

        /// <summary>A line of the game's side about the task: in the message log, in the window, and for my lieutenant.</summary>
        private static void Log(string text)
        {
            LieutenantWindow.Add("(" + text + ")", Wrong, false);
            Told.Add(new Said { Text = Text.When(Now) + ", " + text });
            Shout(text, Wrong);
        }

        private static void Shout(string text, uint colour)
        {
            try { InformationManager.DisplayMessage(new InformationMessage(text, Color.FromUint(colour))); }
            catch (Exception e) { Diag.Swallowed("a front's line in the message log", e); }
        }

        // ---------- my own orders to its lords (lieutenant.task-mine-wins) ----------

        /// <summary>I ordered this lord myself: he leaves the task at once and does what I said. how: in words, "you called him to your army".</summary>
        internal static void Mine(string lord, string how) => TakeOff(lord, how, Math.Max(Lieutenant.LastSent, _cardAt) + 0.5 + 0.001 * (_byHand = (_byHand + 1) % 400));   // each a little later than the last, to be told from one before a card was shown

        /// <param name="since">When I gave the order (Taken).</param>
        private static void TakeOff(string lord, string how, double since)
        {
            if (string.IsNullOrEmpty(lord)) return;
            Follow();
            // all who march in the army he leads are mine with him, but for one whom later words of mine put on the card
            List<string> all = new[] { lord }.Concat(WithHim(lord)).Where(l => Is(l, lord) || !(_on && FrontCard.In(Book.Running.Lords, l)) || since > CameWith(l)).ToList();
            foreach (string l in all)
            {
                Taken[l] = Taken.TryGetValue(l, out double had) ? Math.Max(had, since) : since;
                MyLords.Add(l);
                After.Remove(l);
                OnTheWayHome.Remove(l);
            }
            // off the card that waits too, when I ordered him after it was shown to me: then it begins without him (FrontBook)
            List<string> runs = all.Where(l => _on && FrontCard.In(Book.Running.Lords, l)).ToList(), waits = all.Where(l => Book.Shown != null && FrontCard.In(Book.Shown.Lords, l) && since > _cardAt).ToList();
            if (runs.Count + waits.Count == 0) return;
            Book.Name = NameOf;
            how = (how ?? "you ordered him yourself").Replace("the ruler ", "you ");   // PacLink says it of me as of another
            List<string> with = runs.Where(l => !Is(l, lord)).ToList();
            foreach (string l in runs.Union(waits, StringComparer.OrdinalIgnoreCase)) Book.Leaves(l, Is(l, lord) ? how : "he marches in the army of " + NameOf(lord) + ", whom you ordered");
            if (runs.Count == 0) return;
            foreach (string l in runs)
            {
                OnItsOrder.Remove(l);
                ByMyHand.Remove(l);
                OnNow.Remove(l);
            }
            Book.News();   // one line for all of them in place of the book's one for each
            string why = with.Count == runs.Count ? (with.Count == 1 ? "he marches" : "they march") + " in the army of " + NameOf(lord) + ", whom you ordered"
                       : how + (with.Count == 0 ? "" : ", and " + FrontReports.Named(with.Select(NameOf), with.Count) + (with.Count == 1 ? " marches in his army and goes" : " march in his army and go") + " with him");
            Gone(lord, new List<string> { FrontReports.Named(runs.Select(NameOf), runs.Count) + (runs.Count == 1 ? " has" : " have") + " left the task: " + why }, runs.Count);
        }

        /// <summary>Who goes with this lord: all in the army he leads, those who are still on their way to it too, and whoever has an order to join him or one of them. Nobody when he himself marches in another's.</summary>
        private static List<string> WithHim(string lord)
        {
            string[] army = Try(() => ArmyOf(lord), null) ?? new[] { lord };
            if (army.Length == 0 || !Is(army[0], lord)) return new List<string>();
            List<MobileParty> parties = army.Select(PartyOf).Where(p => p != null).ToList();
            return army.Skip(1).Concat(Try(() => Orders.Joining(parties), new List<string>())).Where(l => !Is(l, lord) && !Is(l, Hero.MainHero?.StringId)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>The leader of the army this lord marches in, or has an order to join; null when he leads his own or is in none.</summary>
        private static string LeaderOf(string lord)
        {
            // asked in every frame for every lord of the card: of the army only its leader
            MobileParty p = PartyOf(lord), leads = p?.Army?.LeaderParty;
            if (leads != null && leads != p) return leads.LeaderHero?.StringId;
            return p != null && Orders.Joins(p) is MobileParty to ? (to.Army?.LeaderParty ?? to).LeaderHero?.StringId : null;
        }

        /// <summary>
        /// An order of my lieutenant's answer to me was carried out: the lords it moves are mine now. Not one in an answer to the very words that put the lord on the card, or to older ones: the card
        /// is the later word then.
        /// </summary>
        /// <param name="given">False: the game refused it, so it takes nobody off, and isn't on its way any more.</param>
        internal static void MyOrder(AgentChannel.AgentOrder a, int chat, bool given = true)
        {
            Follow();
            if (a == null) return;
            string verb = (a.Do ?? "").Trim().ToLowerInvariant();
            foreach (string word in Moved(a))
            {
                string id = LordBy(word);
                if (id == null) continue;
                foreach (string l in new[] { id }.Concat(WithHim(id))) if (OnTheirWay.TryGetValue(l, out KeyValuePair<int, double> on) && on.Key <= chat) OnTheirWay.Remove(l);
                if (!given || _on && FrontCard.In(Book.Running.Lords, id) && chat <= CameWith(id)) continue;
                TakeOff(id, "you ordered him yourself (" + verb.Replace('_', ' ') + (string.IsNullOrWhiteSpace(a.At ?? a.Target) ? "" : " " + NameOf(FrontCard.Clean(a.At ?? a.Target))) + ")", chat);
            }
        }

        /// <summary>The lords an order of mine moves, as they are written in it: its own, those beside him, and those of its next ones.</summary>
        private static List<string> Moved(AgentChannel.AgentOrder a)
        {
            string verb = (a.Do ?? "").Trim().ToLowerInvariant();
            JObject whole = a.Raw ?? new JObject { ["do"] = a.Do };
            var moved = new List<string>();
            // gold, grain or a cap on his wages gives a lord nothing to do (Moves). Whom I name beside another ("lords") goes with him, so I have ordered him too
            if (Moves(whole) || verb == "adjust")
            {
                if (verb != "my_army" && !(verb == "release" && a.Lords.Count > 0)) moved.Add(a.Lord);
                moved.AddRange(a.Lords);
            }
            for (JObject then = First(whole["then"]); then != null; then = First(then["then"]))
                if (Moves(then)) { moved.Add(Str(then["lord"]) ?? a.Lord); moved.AddRange(FrontCard.Listed(then["lords"])); }
            return moved;
        }

        /// <summary>My lieutenant's answer to message n of mine is taken, and these are the orders it gives (null: none): whom they move, and who marches with him, is noted (OnTheirWay). Said again, the last counts.</summary>
        internal static void Coming(JArray orders, int n)
        {
            Follow();
            foreach (string l in OnTheirWay.Where(x => x.Value.Key == n).Select(x => x.Key).ToList()) OnTheirWay.Remove(l);
            foreach (JObject o in (orders ?? new JArray()).OfType<JObject>())
                foreach (string id in (Try(() => Moved(AgentChannel.OrderFrom((JObject)o.DeepClone(), null, -1, "chat-" + n + ".json")), null) ?? new List<string>()).Select(LordBy).Where(id => id != null))
                    foreach (string l in new[] { id }.Concat(WithHim(id)))
                        if (!(OnTheirWay.TryGetValue(l, out KeyValuePair<int, double> had) && had.Key > n)) OnTheirWay[l] = new KeyValuePair<int, double>(n, Now);
        }

        /// <summary>Is an order of mine to him on its way that is later than message n, and than the words that put him on the card?</summary>
        private static bool OrderedAfter(string lord, int n)
            => OnTheirWay.TryGetValue(lord, out KeyValuePair<int, double> at) && at.Key > n && !(_on && FrontCard.In(Book.Running.Lords, lord) && at.Key <= CameWith(lord));

        /// <summary>The same for now: he isn't sent home while it is on its way. The clock hands it on within the hour; one that never came to the game holds him no longer.</summary>
        private static bool Awaited(string lord) => OrderedAfter(lord, -1) && Now - OnTheirWay[lord].Value < 1;

        /// <summary>The lord an order of mine names, in part too, as the door takes it.</summary>
        private static string LordBy(string word)
        {
            Kingdom realm = Realm();
            return Meant((_on ? Book.Running.Lords : new List<string>()).Concat(After.Keys).ToList(), word) ?? (string.IsNullOrWhiteSpace(word) || realm == null ? null : Try(() => Orders.LordFor(realm, word)?.StringId, null));
        }

        /// <summary>
        /// My yes or no to what the task asked for, by the numbers of its proposals; without numbers, to all that wait (contract handed-over, 3). Only words I typed after a proposal was shown answer it. What
        /// I say yes to is given once, as it was shown, with the card's limit: the task's own order, also where it goes beyond the card. What I say no to is settled, and the task reads so.
        /// </summary>
        private static void Answer(JToken numbers, int n, bool typed, bool agree)
        {
            if (_on) MyOwnOrders();
            if (!_on) { Fault("no task runs that asks for anything", n, false); return; }
            string said = agree ? "yes" : "no";
            if (!typed) { Fault((agree ? "nothing it asked for is given: a yes" : "what it asked for still waits: a no") + " counts only in words of mine that were typed here", n, false); return; }
            List<FrontOrder> waits = Given.Where(o => o.State == FrontOrder.Asked && o.Order != null).OrderBy(o => o.Number).ToList(), yes = new List<FrontOrder>();
            var no = new List<string>();
            if (numbers == null || numbers.Type == JTokenType.Null)
            {
                yes = waits;
                if (yes.Count == 0) no.Add("nothing it asked for waits for a " + said);
            }
            else
            {
                List<string> named = FrontCard.Listed(numbers).Distinct().ToList();
                if (named.Count == 0) no.Add("the answer names no proposal");
                foreach (string word in named)
                {
                    bool number = int.TryParse(word, System.Globalization.NumberStyles.Integer, Text.Inv, out int k);
                    if (number && waits.FirstOrDefault(o => o.Number == k) is FrontOrder f) yes.Add(f);
                    else no.Add(number && k > 0 && k <= _proposals ? "proposal " + k + " is done with" : "there is no proposal " + word);
                }
            }
            foreach (FrontOrder f in yes.Where(o => !Stood(n, o)).ToList())
            {
                yes.Remove(f);
                no.Add("proposal " + f.Number + " was shown only after these words were written, so they are no " + (agree ? "yes" : "answer") + " to it");
            }
            if (!agree)
            {
                foreach (FrontOrder f in yes)
                {
                    f.State = FrontOrder.Declined;
                    f.Hours = Now;
                    Told.Add(new Said { Text = Text.When(Now) + ", your ruler said no to proposal " + f.Number + " of " + TaskName + ", " + f.Words + ", in message #" + n + "." });
                    LieutenantWindow.Add("(" + TaskName + " has your no to proposal " + f.Number + ": " + f.Words + ".)", Aside, false);
                }
                yes.Clear();
            }
            foreach (FrontOrder f in yes)
                if (NoOrderOfATask(f.Order)) { Handed(f, n); OnTo.Add(f); } else Yes(f, n);
            Diag.Event("front", said, new { chat = n, given = yes.Select(f => f.Number), not = no });
            if (no.Count > 0) Fault(string.Join("; ", no), n, false);
        }

        /// <summary>My yes in message n to a proposal the task may order: from here on it waits for the clock as its own order.</summary>
        private static void Yes(FrontOrder f, int n)
        {
            f.State = FrontOrder.Waits;
            f.Agreed = f.Reported = true;   // the game's no to it is told
            f.YesIn = n;
            f.Hours = Now;
            f.Why = null;
            string text = "yes to proposal " + f.Number + ": " + f.Words;
            LieutenantWindow.Add("(" + TaskName + " has your " + text + ".)", Aside, false);
            Told.Add(new Said { Text = Text.When(Now) + ", " + TaskName + " got your ruler's " + text + ", in message #" + n + "." });
            AgentChannel.AgentOrder order;
            try { order = ForDoor(f, Realm()?.StringId, n); }
            catch (Exception e) when (e is ArgumentException || e is FormatException || e is InvalidCastException || e is OverflowException) { Refuse(f, "it could not be read (" + e.Message.TrimEnd('.') + ")", true); return; }
            bool on = FrontCard.In(Book.Running.Lords, f.Lord);
            int term = _term;
            Background.ToMain.Enqueue(() => Agreed(f, order, term, n, on), order);
        }

        /// <summary>My yes to one that no task orders, whatever I say: it goes my lieutenant's own way.</summary>
        private static void Handed(FrontOrder f, int n)
        {
            f.State = FrontOrder.Handed;
            f.Agreed = true;
            f.YesIn = n;
            f.Hours = Now;
        }

        /// <summary>What I said yes to, when its turn has come and the clock runs. on: its lord was on the card then; if he isn't now, I have ordered him since.</summary>
        private static void Agreed(FrontOrder f, AgentChannel.AgentOrder order, int term, int n, bool on)
        {
            Follow();
            if (_on && term == _term) MyOwnOrders();
            if (!_on || term != _term) { Drop(f, "the task was over before its turn came"); return; }
            if (on && !FrontCard.In(Book.Running.Lords, f.Lord)) { Drop(f, NameOf(f.Lord) + " is off the card since"); return; }
            // my own order since my yes is the later word, also for one who is on no card
            if (new[] { f.Lord }.Concat(FrontCard.Listed(f.Order["lords"]).Select(l => Try(() => IdOf(l), null) ?? l)).FirstOrDefault(l => MineSince(l, n) || OrderedAfter(l, n)) is string mine)
            {
                Drop(f, "your ruler has ordered " + NameOf(mine) + " since that yes");
                return;
            }
            FrontVerdict v = FrontRules.Judge(f.Order, Book.Running, GameNow(f));
            f.Order = v.Order ?? f.Order;
            Note(f, v);
            ToTheDoor(f, order, n);
        }

        /// <summary>Is it something no task orders, whatever I say: my gold and grain, garrisons, buildings and wages, my own army and panel, dealings with another realm (lieutenant.task-never)?</summary>
        private static bool NoOrderOfATask(JObject o)
        {
            string verb = (LieutenantWords.VerbOf(o) ?? "").Trim().ToLowerInvariant();
            return IsAct(o) || verb == "gift" || verb == "grain" || verb == "wages" || verb == "my_army" || verb == "party_ai" || Garrisons.GarrisonOrders.IsVerb(verb);
        }

        /// <summary>Does the order give its lord something to do? Not gold, a cap on his wages or another number of the order he holds.</summary>
        private static bool Moves(JObject o)
        {
            if (o == null || IsAct(o)) return false;
            string verb = (LieutenantWords.VerbOf(o) ?? "").Trim().ToLowerInvariant();
            return verb == "party_ai" ? o["order"] != null || o["queue"] != null : verb != "gift" && verb != "grain" && verb != "wages" && verb != "boost" && verb != "adjust" && !Garrisons.GarrisonOrders.IsVerb(verb);
        }

        private static bool IsAct(JObject o) => o["act"] != null || DiploRules.Acts.Contains((LieutenantWords.VerbOf(o) ?? "").Trim().ToLowerInvariant());

        /// <summary>
        /// Such proposals, if this answer said yes to any: they go the way my lieutenant's own of that kind go, with the same limits, and never as an order of the task. What becomes of one is told in my
        /// conversation with it. False for none.
        /// </summary>
        internal static bool HandedOn(out JArray orders, out JArray acts)
        {
            orders = new JArray(OnTo.Where(f => !IsAct(f.Order)).Select(f => f.Order.DeepClone()));
            acts = new JArray(OnTo.Where(f => IsAct(f.Order)).Select(f => f.Order.DeepClone()));
            bool any = OnTo.Count > 0;
            OnTo.Clear();
            return any;
        }

        /// <summary>
        /// The orders of my lieutenant's answer to message n of mine, before they are given: one that is what the task asked my yes for (SameOrder) is that yes, so it goes out as the task's own order and is
        /// taken out of them. By the same rule as a yes by number: only in words I typed after the proposal was shown. One said yes to by its number in the same answer isn't given a second time.
        /// </summary>
        internal static JArray WithoutYes(JArray orders, int n)
        {
            Follow();
            if (!_on || orders == null || !(Wrote.TryGetValue(n, out KeyValuePair<int, bool> wrote) && Typed(n, wrote.Value))) return orders;
            var rest = new JArray();
            foreach (JToken t in orders)
            {
                FrontOrder f = t is JObject o ? Given.FirstOrDefault(x => x.Order != null && (x.State == FrontOrder.Asked && Stood(n, x) || x.Agreed && x.YesIn == n) && IsThat(o, x)) : null;
                bool own = f == null || NoOrderOfATask(f.Order);   // gold, grain or another realm goes with my lieutenant's own orders
                if (f != null && f.State == FrontOrder.Asked) { if (own) Handed(f, n); else Yes(f, n); }
                else if (f != null) own = false;   // by its number it goes out already
                if (own) rest.Add(t.DeepClone());
            }
            LieutenantWindow.Refresh();
            return rest;
        }

        /// <summary>Is that order the proposal: as it would go out, or as the task wrote it, before the card's limit was put into it?</summary>
        private static bool IsThat(JObject one, FrontOrder proposal)
        {
            if (SameOrder(one, proposal.Order)) return true;
            if (proposal.Written == null) return false;
            var written = (JObject)proposal.Written.DeepClone();
            if (!string.IsNullOrEmpty(proposal.Lord)) written["lord"] = proposal.Lord;
            return SameOrder(one, written);
        }

        /// <summary>
        /// Is an order, as it is written, the one that was proposed? Lord, verb, place, numbers, the lords beside him and what comes after it are all the same: "besiege it, but nobody storms" isn't the
        /// proposal to storm. next: one that comes after another, whose lord needn't stand there.
        /// </summary>
        private static bool SameOrder(JObject one, JObject asked, bool next = false)
        {
            if (one == null || asked == null || !Is((LieutenantWords.VerbOf(one) ?? "").Trim(), (LieutenantWords.VerbOf(asked) ?? "").Trim())) return false;
            string lord = FrontCard.Clean(Str(one["lord"])), his = FrontCard.Clean(Str(asked["lord"]));
            if (!(next && (lord.Length == 0 || his.Length == 0)) && !Is(lord, his) && !(lord.Length > 0 && his.Length > 0 && Is(Meant(new[] { his }, lord) ?? LordBy(lord), his))) return false;
            string Place(JObject o) => FrontCard.Clean(Str(o["at"] ?? o["place"]));
            string Target(JObject o) => FrontCard.Clean(Str(o["target"]));
            if (!SamePlace(WhereTo(one), WhereTo(asked)) || Place(one).Length > 0 && Target(one).Length > 0 && !SamePlace(Target(one), Target(asked))) return false;
            double? Number(JToken t) => t?.Type == JTokenType.Boolean ? (bool)t ? 1 : 0 : FrontCard.Number(t);
            HashSet<string> Names(JToken t) => new HashSet<string>(FrontCard.Listed(t).Select(x => Try(() => IdOf(x), null) ?? x), StringComparer.OrdinalIgnoreCase);
            JObject mine = Whole(one), had = Whole(asked);
            JToken In(JObject o, string name) => o.GetValue(name, StringComparison.OrdinalIgnoreCase) is JToken t && t.Type != JTokenType.Null ? t : null;
            // what my own starting values put in, nobody named: the proposal gets them too when it goes out (OrderStarts)
            List<string> put = (one[OrderStarts.Mark] as JArray)?.Select(x => (string)x).ToList() ?? new List<string>();
            foreach (string name in mine.Properties().Concat(had.Properties()).Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                JToken a = In(mine, name), b = In(had, name);
                if (LookedAt.Contains(name) || a == null && b == null || b == null && FrontCard.In(put, name)) continue;
                bool same = Is(name, "then") ? SameOrder(First(a), First(b), true)
                          : Is(name, "lords") || Is(name, "places") ? Names(a).SetEquals(Names(b))
                          : a == null || b == null ? false
                          : Number(a) is double x ? Number(b) is double y && Math.Abs(x - y) < 1e-9
                          : a is JValue ? b is JValue && SamePlace(FrontCard.Clean(Str(a)), FrontCard.Clean(Str(b))) : JToken.DeepEquals(a, b);
                if (!same) return false;
            }
            return true;
        }

        // what SameOrder looks at by itself, and what is only said of an order
        private static readonly HashSet<string> LookedAt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "do", "order", "verb", "lord", "at", "place", "target", "why", "poke", "tool_hash", OrderStarts.Mark };

        private static JObject First(JToken t) => (t is JArray a ? a.FirstOrDefault() : t) as JObject;

        /// <summary>An order with the numbers it has under "settings" beside the others.</summary>
        private static JObject Whole(JObject o)
        {
            if (!(o["settings"] is JObject set)) return o;
            var all = (JObject)o.DeepClone();
            all.Remove("settings");
            foreach (JProperty p in set.Properties()) if (all[p.Name] == null) all[p.Name] = p.Value.DeepClone();
            return all;
        }

        private static string WhereTo(JObject o) => FrontCard.Clean(Str(o?["at"] ?? o?["place"] ?? o?["target"]));
        private static bool SamePlace(string a, string b) => Is(a, b) || a.Length > 0 && b.Length > 0 && Try(() => IdOf(a), null) is string id && Is(id, Try(() => IdOf(b), null));

        /// <summary>The message of mine whose answer put him on the card.</summary>
        private static int CameWith(string lord) => Came.TryGetValue(lord ?? "", out int chat) ? chat : Book.Running?.Given ?? 0;

        /// <summary>
        /// A look at each lord of the card: one I have given an order by hand in Party AI Controls or called to an army since the last look leaves the task; one who has died or left my realm is
        /// struck off (lieutenant.task-lord-gone). What stood there when he came onto the card was before it, so it counts for nothing.
        /// </summary>
        private static void MyOwnOrders()
        {
            FrontCard card = Book.Running;
            Kingdom realm = Realm();
            if (card == null || realm == null) return;
            // whoever leads an army one of them marches in, too: my order to him takes them along. (A lord who goes leaves a new list behind, never this one shorter: FrontBook.)
            foreach (string id in card.Lords.Concat(card.Lords.Select(LeaderOf).Where(l => l != null && !Is(l, Hero.MainHero?.StringId) && !FrontCard.In(card.Lords, l))).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
            {
                Hero h = HeroOf(id);
                bool his = FrontCard.In(card.Lords, id);
                if (h == null || his && !FrontCard.In(Book.Running.Lords, id)) continue;
                try
                {
                    if (!h.IsAlive || h.MapFaction != realm)
                    {
                        if (!his) continue;
                        Book.Name = NameOf;
                        Book.Struck(id, h.IsAlive ? "he is no longer of our realm" : "he is dead");
                        OnItsOrder.Remove(id);
                        ByMyHand.Remove(id);
                        Gone(id);
                    }
                    else
                    {
                        MyHand now = HandOn(h);
                        string hand = now.Order;
                        bool called = now.Called;
                        if (!ByMyHand.TryGetValue(id, out MyHand was)) ByMyHand[id] = new MyHand { Order = hand, Called = called };
                        else if (called && !was.Called) Mine(id, "you called him to " + Names.Party(h.PartyBelongedTo.Army?.LeaderParty) + "'s army");
                        else if (hand != null && hand != was.Order) Mine(id, "you ordered him yourself in Party AI Controls (" + hand + ")");
                        else { was.Order = hand; was.Called = called; }
                    }
                }
                catch (Exception e) { Diag.Swallowed("looking for my own order to a lord of the front", e); }
                if (!_on) return;
            }
        }

        /// <summary>A lord is off the card, or several with him: I read it, the task is told and fills the gap, and the next report says so. With the last one the task ends.</summary>
        private static void Gone(string lord, List<string> lines = null, int count = 1)
        {
            foreach (string l in lines ?? Book.News())
            {
                LieutenantWindow.Add("(" + TaskName + ": " + l.TrimEnd('.') + ".)", Aside, true);
                ForReport.Add(l);
                Clock.Add(new FrontNews { Hours = Now, Kind = "lord", Lord = lord, Text = l.TrimEnd('.') + ". " + (count == 1 ? "He is" : "They are") + " on your card no more: fill the gap, or tell your ruler that you can't." });
            }
            Follow();
            if (_on && Book.Running.Lords.Count == 0) Finish("no lord is left on its card", "guard", "it is over, for no lord is left on its card.", null);
            LieutenantWindow.Refresh();
        }

        // ---------- the end of a task, and its lords afterwards ----------

        /// <summary>I take the task back, in words or by the button on its card (lieutenant.task-taken-back). lords: "guard" (they lift their sieges and go behind walls), "keep" their orders, or "free".</summary>
        public static void TakeBack(string lords)
        {
            Follow();
            if (!_on) return;
            string how = (lords ?? "").Trim().ToLowerInvariant();
            Finish("you took it back", how == "keep" || how == "free" ? how : "guard", null, null);
        }

        /// <summary>The lords the task has to send home: not one I have called to an army or ordered by hand, or whom an order of mine on its way moves.</summary>
        private static List<string> ToSendHome() => Book.Running.Lords.Where(l => !Awaited(l) && !(ByMyHand.TryGetValue(l, out MyHand m) && (m.Called || m.Order != null)) && !(PartyOf(l) is MobileParty p && IsMine(l, p))).ToList();

        private static List<FrontReports.Standing> Stand(IEnumerable<string> lords)
        {
            Kingdom realm = Realm();
            return lords.Select(l =>
            {
                MobileParty p = PartyOf(l);
                string guards = p == null ? null : Guards(l, p, realm);
                return new FrontReports.Standing
                {
                    Name = NameOf(l), NoParty = p == null, Fights = p?.MapEvent != null, Guards = guards == null ? null : NameOf(guards),
                    Besieges = Try(() => p?.BesiegedSettlement is Settlement s ? Names.Settlement(s) : null, null)
                };
            }).ToList();
        }

        /// <summary>The place of ours he guards already, by his order or shut in by a siege: there he stays. Null for none.</summary>
        private static string Guards(string lord, MobileParty p, Kingdom realm) => Try(() =>
        {
            if (p.CurrentSettlement is Settlement inside && inside.MapFaction == realm && inside.IsFortification && inside.IsUnderSiege) return inside.StringId;
            return GuardsNow(lord) is string at && Settlement.Find(at) is Settlement s && s.MapFaction == realm ? at : null;
        }, null);

        /// <summary>The task is over: its last report, its lords (how), and nothing of it is given from here on (lieutenant.task-ends, task-taken-back).</summary>
        private static void Finish(string why, string how, string say, string detail)
        {
            string name = TaskName;
            List<string> its = ToSendHome(), awaited = Book.Running.Lords.Where(Awaited).ToList();
            int all = Book.Running.Lords.Count;
            string after = all == 0 ? "" : how == "keep" ? " Its lords go on by the orders they have." : how == "free" ? " Its lords go free: the game's own AI leads them." : " " + FrontReports.TakingBack(Stand(its));
            if (!string.IsNullOrEmpty(say)) Reports(say, detail, new List<FrontOrder>(), null);
            Book.End(why);
            Follow();
            string text = name + " is over: " + why.TrimEnd('.') + "." + after;
            LieutenantWindow.Add("(" + text + ")", Aside, true);
            Lieutenant.Keep("front_ended", text, say: why);
            Told.Add(new Said { Text = Text.When(Now) + ", " + text });
            if (how != "keep") foreach (string l in its.Concat(awaited)) After[l] = how;   // whom my order moves, only if the game refuses it (AfterTheTask)
            Diag.Event("front", "over", new { name, why, how, lords = all });
            AfterTheTask();
            LieutenantWindow.Refresh();
        }

        /// <summary>
        /// The lords of a task that is over go behind walls, or go free (lieutenant.task-lords-after). One in a fight does so after it; one who guards a place of ours stays there; one I have ordered
        /// since is mine. It goes on over a save.
        /// </summary>
        private static void AfterTheTask()
        {
            Kingdom realm = Realm();
            if (After.Count == 0 || realm == null) return;
            List<KeyValuePair<string, string>> go = null;
            foreach (KeyValuePair<string, string> kv in After.ToList())
            {
                if (Awaited(kv.Key)) continue;
                MobileParty p = PartyOf(kv.Key);
                if (p == null || p.MapFaction != realm || IsMine(kv.Key, p) || (kv.Value == "guard" && p.MapEvent == null && Guards(kv.Key, p, realm) != null)) { After.Remove(kv.Key); OnTheWayHome.Remove(kv.Key); continue; }
                if (p.MapEvent == null && OnTheWayHome.Add(kv.Key)) (go = go ?? new List<KeyValuePair<string, string>>()).Add(new KeyValuePair<string, string>(kv.Key, p.StringId));
            }
            if (go == null) return;
            Snapshot v = Lieutenant.Agent?.Latest;
            int load = _load;
            Background.PostFirst("where the lords of a front go", () =>
            {
                var to = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (v?.Watched != null && v.WatchedSees != null)
                    try
                    {
                        Tools.World w = Runner.WorldFor(v);
                        foreach (KeyValuePair<string, string> x in go) if (w.Party(x.Value) is PartyRow me) to[x.Key] = Walls(w, me);
                    }
                    catch (Exception e) { Diag.Error("where the lords of a front go", e); }
                foreach (KeyValuePair<string, string> x in go) Background.ToMain.Enqueue(() => { if (load == _load) Home(x.Key, to.TryGetValue(x.Key, out string at), at); });
            });
        }

        /// <summary>Is he mine by now: with an order I gave him by hand, or in an army I called him to or lead myself? Then the end of a task sends him nowhere (lieutenant.task-mine-wins).</summary>
        private static bool IsMine(string lord, MobileParty p)
        {
            bool Held(string id) => HeroOf(id) is Hero h && Try(() => HandOn(h), null) is MyHand hand && (hand.Called || hand.Order != null);
            if (Held(lord)) return true;
            // or in the army of a lord who is mine, or on his way to it
            if (p.Army != null && p.Army.LeaderParty != p && p.Army.LeaderParty == MobileParty.MainParty) return true;
            return LeaderOf(lord) is string leader && (MyLords.Contains(leader) || Held(leader));
        }

        /// <summary>The castle or town of ours he reaches soonest that isn't besieged and would hold with him against the enemy who marches on it (helper's thread); null when none would.</summary>
        internal static string Walls(Tools.World w, PartyRow me)
        {
            double reach = w.PerHour(me) * 2 * Runner.GuardReach, soonest = double.PositiveInfinity;
            string best = null;
            foreach (SettlementRow h in w.S.Settlements.Where(h => h.Faction == w.Realm && Tools.World.IsFort(h) && !w.Besieged(h) && !(Runner.MarchedOn(w, h.Id, reach) is string enemy && !w.HoldsAgainst(h, enemy, me.Id)))
                                                       .OrderBy(h => (h.X - me.X) * (h.X - me.X) + (h.Y - me.Y) * (h.Y - me.Y)).Take(8))   // the ways are the dear part, and the nearest eight are enough
            {
                double hours = me.InSettlement == h.Id ? 0 : w.HoursFor(me, h.Id);
                if (!(hours < soonest)) continue;
                soonest = hours;
                best = h.Id;
            }
            return best;
        }

        /// <summary>looked: the realm's picture was at hand, and at is what it gave (null: no place would hold).</summary>
        private static void Home(string lord, bool looked, string at)
        {
            OnTheWayHome.Remove(lord);
            if (!After.TryGetValue(lord, out string how)) return;   // I have ordered him since
            Kingdom realm = Realm();
            MobileParty p = PartyOf(lord);
            if (p?.MapEvent != null) return;   // a fight has begun: after it
            After.Remove(lord);
            if (p == null || realm == null || IsMine(lord, p)) return;
            if (!looked && how == "guard")
                at = Try(() => Settlement.All.Where(s => s.IsFortification && s.MapFaction == realm && !s.IsUnderSiege).OrderBy(s => s.GetPosition2D.DistanceSquared(p.GetPosition2D)).FirstOrDefault()?.StringId, null);
            // when none would hold he stays where he is, as every lord whose order is over does (orders.goes-on-guard)
            var o = new JObject { ["lord"] = lord, ["do"] = how == "free" ? "free" : at != null ? "defend" : "hold" };
            if (how != "free" && at != null) o["at"] = at;
            AgentChannel.AgentOrder order = AgentChannel.OrderFrom(o, null, -1, "front-over");
            order.Index = ++_orderNo;
            order.Realm = realm.StringId;
            order.Front = true;
            if (GivenForTest != null) { GivenForTest(order); return; }
            Orders.FromAgent(order, (status, reason) =>
            {
                if (status != "refused") return;
                string text = NameOf(lord) + (how == "free" ? " could not be let go after the task: " : " can't go behind walls after the task: ") + (reason ?? "").TrimEnd('.') + ".";
                LieutenantWindow.Add("(" + text + ")", Wrong, true);
                Told.Add(new Said { Text = Text.When(Now) + ", " + text });
            });
        }

        // ---------- my lieutenant knows what the task does (lieutenant.task-told-to-other) ----------

        /// <summary>What message n to my lieutenant tells of the front: how it stands, its card, what waits for my yes, and all it did, reported and asked since the last message that was answered.</summary>
        internal static List<string> NotesFor(int n)
        {
            var notes = new List<string>();
            try
            {
                string line = Line();
                foreach (Said t in Told) if (t.In < 0) t.In = n;
                if (line != null)
                {
                    notes.Add("The front in your hands: " + line + " It has a conversation of its own, which gives its orders and reports; what your ruler says about it you pass on (\"task\": {\"do\": \"tell\", \"words\": \"...\"}). Its card: "
                              + Book.Running.ToJson().ToString(Newtonsoft.Json.Formatting.None));
                    foreach (FrontOrder o in Given.Where(o => o.State == FrontOrder.Asked))
                        notes.Add("proposal " + o.Number + ": " + o.Words + Why(o) + ". The front asks for your ruler's yes to it. When words your ruler typed since agree: \"task\": {\"do\": \"agree\", \"proposals\": [" + o.Number + "]}, or \"refuse\" when they say no. Its lord stays with the front."
                                  + " As it would be given: " + o.Order?.ToString(Newtonsoft.Json.Formatting.None));
                    if (_question != null) notes.Add("The front asks your ruler: " + _question + " When your ruler answers that, pass the words on.");
                }
                if (Book.Shown != null)
                    notes.Add("A card of a front waits for your ruler's yes: " + Book.Shown.ToJson().ToString(Newtonsoft.Json.Formatting.None) + ". When your ruler's words agree to it as it stands, answer with \"task\": {\"do\": \"begin\"}.");
                if (Told.Count == 0) return notes;
                List<Said> all = Told.Skip(Math.Max(0, Told.Count - ToldAtMost)).ToList();
                notes.Add("What the front did, reported and asked since your last answer, oldest first" + (Told.Count > all.Count ? " (" + (Told.Count - all.Count) + " older lines are left out; conversation.txt has its reports)" : "") + ": "
                          + string.Join(" | ", all.Select((t, i) => i < all.Count - ToldWhole ? FrontReports.Cut(t.Text, 240) : t.Text.Replace("\n", " "))));
            }
            catch (Exception e) { Diag.Error("telling the lieutenant of the front", e); }
            return notes;
        }

        /// <summary>The answer to message n is taken: what it was told of the front is told.</summary>
        internal static void Read(int n) => Told.RemoveAll(t => t.In >= 0 && t.In <= n);

        /// <summary>At a load, a line of the save's conversation that came after my lieutenant's last answer: it hasn't heard of it yet. What the orders file kept takes its place (AtLoad).</summary>
        internal static void NotHeard(string text, double hours) => Told.Add(new Said { Text = Text.When(hours) + ", " + text });

        // ---------- the window ----------

        /// <summary>The line in my lieutenant's window (lieutenant.task-seen); null: no task runs.</summary>
        public static string Line()
        {
            Follow();
            return _on ? FrontReports.Line(TaskName, _lastSaid, Book.Running.Lords.Count, Men(), _lastReport, _question) : null;
        }

        internal static bool CardOpen => _cardOpen && Book.Running != null;

        /// <summary>The button on the card has been clicked once.</summary>
        internal static bool Sure => _sure && CardOpen;

        /// <summary>A click on the line: its card in place of the conversation, or back.</summary>
        internal static void Click()
        {
            _cardOpen = !_cardOpen && Book.Running != null;
            _sure = false;
        }

        internal static void CloseCard() => _cardOpen = _sure = false;

        /// <summary>The card as the window shows it: its lines and what waits for me; after a first click of the button, before all else, what a second one does to the lords.</summary>
        internal static string CardText()
        {
            if (!CardOpen) return "";
            var lines = new List<string>();
            if (_sure) lines.Add(WhatHappens() + "\nClick once more to take it back. In words you can say instead that they keep their orders, or go free.\n");
            lines.AddRange(Book.Running.Words(GameNow()));
            if (_question != null) lines.Add("It asks you: " + _question);
            lines.AddRange(Given.Where(o => o.State == FrontOrder.Asked).Select(o => "It asks for your yes: proposal " + o.Number + ": " + o.Words + Why(o)));
            return string.Join("\n", lines);
        }

        /// <summary>What happens to its lords when I take it back by the button.</summary>
        internal static string WhatHappens() => Book.Running == null ? "" : "If you take " + TaskName + " back now: " + FrontReports.TakingBack(Stand(ToSendHome()));

        /// <summary>The button on the card. The first click says what happens to the lords, the second does it: no siege is lost by one click.</summary>
        internal static void ClickTakeBack()
        {
            if (Book.Running == null) return;
            if (!Sure) { _cardOpen = _sure = true; _sureAt = Real(); return; }
            if ((Real() - _sureAt).TotalSeconds < 0.5) return;   // a double click: nobody has read what happens to the lords in so short a time
            TakeBack("guard");
        }

        // ---------- with the save (lieutenant.task-with-the-save) ----------

        /// <summary>The task as this save has it, for the save's orders file (SaveMoment); null when there is nothing to keep.</summary>
        public static JObject KeepForSave()
        {
            Follow();
            // what I ordered by hand in this very frame is noted now: after the load it would look as if it had been so before
            if (_on) MyOwnOrders();
            if (Book.Shown != null) Away(Book.Shown, _cardAt);
            // news found in the last hour that no frame has taken yet counts as told in the picture, so it has to be among the news kept
            JObject reading = _on ? FrontReading.KeepForSave() : null;
            if (_on) Hear();
            if (Book.Running == null && Book.Shown == null && After.Count == 0 && Told.Count == 0) return null;
            var o = new JObject { ["book"] = Book.KeepForSave(), ["highest"] = Highest.TryGetValue(Bridge.CampaignId ?? "", out int h) ? h : 0 };
            if (After.Count > 0) o["after"] = JObject.FromObject(After);
            // what my lieutenant hasn't answered to yet: a report that came while it wrote stands before its answer in our conversation, so that alone doesn't show it (NotHeard)
            o["told"] = new JArray(Told.Select(t => t.Text));
            o["taken"] = JObject.FromObject(Taken);
            if (MyLords.Count > 0) o["mine"] = new JArray(MyLords);
            if (Book.Shown != null && _cardAt >= 0)
            {
                o["card_at"] = _cardAt;
                o["hands"] = JObject.FromObject(_cardHands.ToDictionary(x => x.Key, x => new JObject { ["order"] = x.Value.Order, ["called"] = x.Value.Called }));
                o["card_taken"] = JObject.FromObject(_cardTaken);
            }
            if (!_on) return o;
            o["came"] = JObject.FromObject(Came);
            // open is what came after its last answer: one that failed or was overtaken before it had its news told with a later one
            int newest = Looks.Values.Where(l => l.Term == _term && l.Answered).Select(l => l.N).DefaultIfEmpty(-1).Max();
            List<Look> open = Looks.Values.Where(l => l.Term == _term && !l.Answered && l.N > newest).ToList();
            o["said"] = _lastSaid;
            if (!double.IsNaN(_lastReport)) o["reported"] = _lastReport;
            o["question"] = _question;
            o["beginning"] = _beginning;
            o["report_owed"] = _reportOwed;
            o["open"] = open.Count > 0 || _ask != null;
            JObject Row(FrontNews n) => new JObject { ["hours"] = n.Hours, ["kind"] = n.Kind, ["text"] = n.Text, ["lord"] = n.Lord, ["place"] = n.Place, ["danger"] = n.Danger };
            // the news of a message nobody has answered yet is news again after a load; what it has answered isn't told a second time while it stands as it did (reading)
            List<FrontNews> news = open.SelectMany(l => l.News).Concat(Clock.Waiting).Concat(FromSave).Distinct().ToList();
            o["news"] = new JArray(news.Select(Row));
            o["reading"] = reading;
            o["proposals"] = _proposals;
            o["words"] = new JArray(Words.Select(w => w.Text));
            o["orders"] = new JArray(Given.Select(x => x.ToJson()));
            o["on_its_order"] = new JArray(OnItsOrder);
            o["on_now"] = new JObject(OnNow.Select(x => new JProperty(x.Key, x.Value.ToJson())));
            o["since_report"] = new JArray(SinceReport.Select(Row));
            o["for_report"] = new JArray(ForReport);
            return o;
        }

        /// <summary>How many orders of the task still waited for the clock in what was kept for a save (null: none was): that save doesn't hold them.</summary>
        internal static int WaitingIn(JObject kept) => (kept?["orders"] as JArray)?.Count(o => (string)o["state"] == FrontOrder.Waits) ?? 0;

        /// <summary>
        /// At a load, after Reset: the task as that save had it. Its orders in force are carried on with all others (CarryOn); one that still waited for the clock isn't in the save, and the task is
        /// told so. What was asked and not answered is asked again once the game has run an hour.
        /// </summary>
        public static void AtLoad(JObject kept)
        {
            try
            {
                if (kept == null)
                {
                    // the save's file is lost, but its conversation says that a front was in its hands
                    if (Lieutenant.FrontAtSave() is string lost)
                    {
                        string gone = "This save had " + lost + " in your lieutenant's hands, but its orders file is missing or of another hour. So it isn't in its hands now: hand it over again if you still want that.";
                        LieutenantWindow.Add("(" + gone + ")", Wrong, true);
                        Lieutenant.Keep("front_ended", gone, say: "its orders file is missing");   // so it is said once
                        Told.Add(new Said { Text = Text.When(Now) + ", " + gone });
                    }
                    return;
                }
                IEnumerable<JToken> List(string key) => kept[key] as JArray ?? new JArray();
                Book.Name = NameOf;
                Book.AtLoad(kept["book"] as JObject);
                string campaign = Bridge.CampaignId ?? "";
                Highest[campaign] = Math.Max(Highest.TryGetValue(campaign, out int h) ? h : 0, (int?)kept["highest"] ?? 0);
                _reading = kept["reading"] as JObject;
                Follow();
                _picture = FrontReading.Latest;
                if (kept["told"] is JArray told)
                {
                    Told.Clear();
                    Told.AddRange(told.Select(t => new Said { Text = (string)t }));
                }
                MyLords.UnionWith(List("mine").Select(t => (string)t));
                if (kept["taken"] is JObject taken) foreach (JProperty p in taken.Properties()) Taken[p.Name] = (double)p.Value;
                if (Book.Shown != null)
                {
                    _cardAt = (int?)kept["card_at"] ?? -1;
                    if (kept["card_taken"] is JObject had) _cardTaken = had.Properties().ToDictionary(p => p.Name, p => (double)p.Value, StringComparer.OrdinalIgnoreCase);
                    if (_cardAt >= 0 && kept["hands"] is JObject hands)
                        _cardHands = hands.Properties().ToDictionary(p => p.Name, p => new MyHand { Order = (string)p.Value["order"], Called = (bool?)p.Value["called"] ?? false }, StringComparer.OrdinalIgnoreCase);
                }
                if (kept["after"] is JObject after) foreach (JProperty p in after.Properties()) After[p.Name] = (string)p.Value;
                if (!_on) return;
                if (kept["came"] is JObject came) foreach (JProperty p in came.Properties()) if (Came.ContainsKey(p.Name)) Came[p.Name] = (int)p.Value;
                _beginning = (bool?)kept["beginning"] ?? false;
                _reportOwed = (bool?)kept["report_owed"] ?? false;
                _ask = (bool?)kept["open"] != true ? null : _beginning ? "begin" : "load";
                _lastSaid = (string)kept["said"];
                _lastReport = (double?)kept["reported"] ?? double.NaN;
                _question = (string)kept["question"];
                _atLoad = true;
                _loadedAt = Now;
                _loadedReal = Real();
                IEnumerable<FrontNews> News(string key) => List(key).OfType<JObject>().Select(n => new FrontNews { Hours = (double?)n["hours"] ?? Now, Kind = (string)n["kind"], Text = (string)n["text"], Lord = (string)n["lord"], Place = (string)n["place"], Danger = (bool?)n["danger"] ?? false });
                foreach (FrontNews n in News("news")) if (n.Danger) FromSave.Add(n); else Clock.Add(n);
                _proposals = (int?)kept["proposals"] ?? 0;
                Words.AddRange(List("words").Select(t => new Said { Text = (string)t }));
                var waited = new List<string>();
                foreach (FrontOrder f in List("orders").OfType<JObject>().Select(FrontOrder.Read))
                {
                    if (f.State == FrontOrder.Waits && f.Agreed)   // my yes to it isn't in this save either, so it is asked for as before
                    {
                        waited.Add(f.Words);
                        f.State = FrontOrder.Asked;
                        f.Agreed = false;
                    }
                    if (f.State == FrontOrder.Waits) { waited.Add(f.Words); f.State = FrontOrder.Dropped; f.Why = "it still waited for the game's clock when the game was saved, so it isn't in force in this game"; }
                    Given.Add(f);
                }
                // a save from before proposals had numbers
                _proposals = Math.Max(_proposals, Given.Select(o => o.Number).DefaultIfEmpty(0).Max());
                foreach (FrontOrder f in Given.Where(o => o.State == FrontOrder.Asked && o.Number <= 0)) f.Number = ++_proposals;
                OnItsOrder.UnionWith(List("on_its_order").Select(t => (string)t));
                if (kept["on_now"] is JObject onNow) foreach (JProperty p in onNow.Properties()) if (p.Value is JObject x && x["order"] is JObject) OnNow[p.Name] = FrontOrder.Read(x);
                SinceReport.AddRange(News("since_report"));
                ForReport.AddRange(List("for_report").Select(t => (string)t));
                LieutenantWindow.Add("(" + TaskName + " is in your lieutenant's hands, as in this save: " + FrontReports.Count(Book.Running.Lords.Count, "lord") + ".)", Aside, false);
                if (waited.Count > 0)
                {
                    _ask = _ask ?? "load";
                    string text = FrontReports.Count(waited.Count, "order") + " of " + TaskName + " still waited for the game's clock when this save was made, so " + (waited.Count == 1 ? "it isn't" : "they aren't") + " in force: "
                                  + FrontReports.Named(waited) + ". It is asked anew once the game has run an hour.";
                    LieutenantWindow.Add("(" + text + ")", Wrong, true);
                    Told.Add(new Said { Text = Text.When(Now) + ", " + text });
                }
                Diag.Event("front", "carried on", new { name = Book.Running.Name, lords = Book.Running.Lords.Count, ask = _ask, after = After.Count });
            }
            catch (Exception e) { Diag.Error("the front in the lieutenant's hands at a load", e); }
        }
    }
}
