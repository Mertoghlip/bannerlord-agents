using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BannerlordAgents.Common;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>
    /// The enemy hosts (Dec 30, the entries reports.host*): many enemy lords standing together, named in every agent's report with their strength, their growth and their way to us. Until now each
    /// lord had a line of his own: at Caradhras 40 lords gathered 40 map units from the siege of Nanduhirion for two weeks, and no line of any report said that they stood together.
    /// A realm's hosts come from what it sees itself (World.HostLords): no lord more than it sees today. Worker, game-free, like the World they are made from.
    /// </summary>
    internal static class Hosts
    {
        /// <summary>How near to the one lord the others of a host stand, in map units (reports.host-near).</summary>
        public static double Near = 10;
        /// <summary>From how many lords, and from what strength on, a group is a host (reports.host-lords, .host-strength).</summary>
        public static int Lords = 5;
        public static double Strength = 1500;
        /// <summary>Within how many hours of its march from anything of ours a host is named (reports.host-march), and how many are named at most (reports.hosts-most).</summary>
        public static double March = 48;
        public static int Most = 8;
        /// <summary>How many days back the report looks for a host's growth (reports.host-days), and how many hours lie between two notes of them (reports.host-sample).</summary>
        public static double Days = 2, Sample = 6;

        // the copy rounds places to a tenth of a map unit: a lord exactly Near away must not fall out by that
        private const double Rounding = 0.01;

        /// <summary>
        /// The hosts among the enemy lords a realm sees, the strongest first (reports.host): the lord with the most strength round him and all who stand near him, then the next out of those who
        /// are left. Of several with the same strength round them, he who has it nearest: the host then stands where most of it stands. On plain arrays, once an hour: my side has up to 250
        /// enemies in sight, and nothing here asks for a way.
        /// </summary>
        internal static List<Host> Find(World w)
        {
            var found = new List<Host>();
            List<HostLord> all = w.HostLords();
            int n = all.Count;
            if (n == 0) return found;
            var x = new double[n]; var y = new double[n]; var s = new double[n]; var sum = new double[n];
            var gone = new bool[n]; var tried = new bool[n];
            var near = new List<int>[n];
            for (int i = 0; i < n; i++) { x[i] = all[i].X; y[i] = all[i].Y; s[i] = all[i].Strength; near[i] = new List<int>(); }
            double reach2 = (Near + Rounding) * (Near + Rounding);
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    double dx = x[i] - x[j], dy = y[i] - y[j];
                    if (dx * dx + dy * dy <= reach2) { near[i].Add(j); sum[i] += s[j]; }
                }
            while (true)
            {
                double most = -1;
                for (int i = 0; i < n; i++) if (!gone[i] && !tried[i] && sum[i] > most) most = sum[i];
                if (most < Strength) break;   // nobody left has a host's strength round him
                int one = -1;
                double least = double.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    if (gone[i] || tried[i] || sum[i] < most - 1e-6 * most) continue;
                    double far = 0;
                    foreach (int j in near[i]) if (!gone[j]) far += s[j] * Math.Sqrt((x[i] - x[j]) * (x[i] - x[j]) + (y[i] - y[j]) * (y[i] - y[j]));
                    if (one < 0 || far < least - 1e-6 || (far <= least + 1e-6 && (s[i] > s[one] || (s[i] == s[one] && string.CompareOrdinal(all[i].Id, all[one].Id) < 0)))) { one = i; least = far; }
                }
                List<int> group = near[one].Where(j => !gone[j]).ToList();
                if (group.Sum(j => all[j].Count) < Lords) { tried[one] = true; continue; }   // too few with him: the next, whose group may take them in
                foreach (int j in group) gone[j] = true;
                foreach (int i in group.SelectMany(j => near[j]).Distinct())
                    if (!gone[i]) { sum[i] = 0; foreach (int j in near[i]) if (!gone[j]) sum[i] += s[j]; }
                var h = new Host(w, all[one], group.Select(j => all[j]));
                if (h.Strength >= Strength) found.Add(h);
            }
            return found.OrderByDescending(h => h.Strength).ThenBy(h => h.Lords[0], StringComparer.Ordinal).ToList();
        }

        /// <summary>The report's line for each host near enough to anything of ours, the strongest first, and one that counts the rest (reports.host-named). Empty when there is none.</summary>
        public static List<string> Lines(World w) => Told(w).Select(l => l.Text).ToList();

        /// <summary>The same, each with where the host stands, for the regions of the question book.</summary>
        internal static List<HostLine> Told(World w)
        {
            List<Host> close = w.Hosts().Where(h => h.Close).ToList();
            List<HostLine> lines = close.Take(Most).Select(h => new HostLine { Text = Line(w, h), X = h.X, Y = h.Y }).ToList();
            List<Host> rest = close.Skip(Most).ToList();
            if (rest.Count > 0)
                lines.Add(new HostLine
                {
                    Text = "And " + rest.Count + (rest.Count == 1 ? " more host, weaker than these: " : " more hosts, weaker than these: ") + rest.Sum(h => h.Count) + " lords with " + Text.N(rest.Sum(h => h.Men)) + " men, strength "
                           + N(rest.Sum(h => h.Strength)) + " in all.", X = rest[0].X, Y = rest[0].Y
                });
            return lines;
        }

        /// <summary>What the lines are, under the part's heading.</summary>
        public static string Note => "A host is " + Lords + " or more enemy lords within " + Num(Near) + " map units of one of them, together of strength " + N(Strength) + " or more. Named here is each one within "
                                     + Num(March) + " hours of its march of a holding or a lord of yours, the strongest first. An army counts with each of its lords; lords inside a castle or town count, lords who besiege a place don't. "
                                     + "One out of sight counts for " + Num(Safer.SeenHours) + " hours where he was last seen. The hours are at the pace of the host's strongest lord.";

        private static string N(double v) => Text.N((int)Math.Round(v));
        private static string Num(double v) => v.ToString("0.#", Text.Inv);

        // enemy places are named without their ids, as YOUR BORDERS does (the fog check knows only the ids of places the realm sees)
        private static string Line(World w, Host h)
        {
            Snapshot s = w.S;
            var sb = new StringBuilder();
            SettlementRow at = w.Holding(h.Place);
            if (at == null) sb.Append("In the wilds");
            else
            {
                float d = Roads.Crow(h.X, h.Y, at);
                sb.Append(h.Inside || d < 1f ? "At " + at.Name : Text.D(d) + " map units from " + at.Name).Append(" (").Append(at.Faction == w.Realm ? "your " + at.Kind : at.Kind + ", " + Views.FactionName(s, at.Faction)).Append(")");
            }
            sb.Append(": ").Append(h.Count).Append(" lords (").Append(string.Join(", ", h.Realms.Select(r => Views.FactionName(s, r) + (h.Realms.Count > 1 ? " " + h.LordsOf(r) : ""))))
              .Append(") with ").Append(Text.N(h.Men)).Append(" men, strength ").Append(N(h.Strength)).Append("; ").Append(h.Doing).Append(".");
            if (h.Unseen > 0)
                sb.Append(h.Unseen == h.Count ? " All of them are" : " " + h.Unseen + " of them " + (h.Unseen == 1 ? "is" : "are")).Append(" out of sight now, last seen up to ").Append(Forecast.HoursText(h.UnseenHours)).Append(" ago.");
            if (double.IsNaN(h.HoursBefore)) sb.Append(" How strong it was before isn't known.");
            else
            {
                string then = Forecast.HoursText(h.HoursBefore) + " before (" + Text.When(w.Hours - h.HoursBefore) + ")";
                if (h.StrengthBefore > 0) sb.Append(" ").Append(Upper(then)).Append(" it had strength ").Append(N(h.StrengthBefore)).Append(" with ").Append(h.LordsBefore).Append(" lords.");
                else sb.Append(" New: ").Append(then).Append(" your realm saw none of these lords in a host").Append(h.PlaceUnseen && at != null ? ", and had no sight of " + at.Name : "").Append(".");
            }
            Way(sb, "Your nearest castle or town: ", h.Fort, w);
            if (h.Holding != null && h.Holding.At.Kind == "village" && (h.Fort == null || !(h.Fort.Hours <= h.Holding.Hours))) Way(sb, "Sooner at your village: ", h.Holding, w);
            Way(sb, "Your nearest siege camp: ", h.Siege, w);
            if (h.Camp != null && h.Camp.Id != h.Siege?.Id) Way(sb, "Your nearest army: ", h.Camp, w);
            if (!h.NearHoldings && h.Man != null && h.Man.Id != h.Camp?.Id && h.Man.Id != h.Siege?.Id) Way(sb, "Your nearest lord: ", h.Man, w);
            return sb.ToString();
        }

        private static string Upper(string t) => char.ToUpperInvariant(t[0]) + t.Substring(1);

        private static void Way(StringBuilder sb, string head, Host.Goal g, World w)
        {
            if (g == null) return;
            string who = g.At != null ? g.At.Name + " [" + g.At.Id + "]"
                       : (g.Row.Besieging != null ? "at " + (w.Holding(g.Row.Besieging)?.Name ?? "a place not known") + ", leader: " : "") + (g.Row.Name ?? g.Id) + " [" + (g.Row.Leader ?? g.Id) + "]";
            sb.Append(" ").Append(head).Append(who).Append(", ").Append(Roads.Both(g.Crow, g.Road)).Append(double.IsNaN(g.Hours) ? ", with no way there over land" : g.Hours < 0.5 ? ", there already" : ", about " + Forecast.HoursText(g.Hours)).Append(".");
        }
    }

    /// <summary>A line of ENEMY HOSTS and where the host it is about stands.</summary>
    internal sealed class HostLine
    {
        public string Text;
        public float X, Y;
    }

    /// <summary>One enemy lord a realm knows of, or an army once, for the hosts (World.HostLords).</summary>
    internal sealed class HostLord
    {
        /// <summary>His party, and with an army those of the lords marching in it.</summary>
        public readonly List<string> Ids = new List<string>();
        /// <summary>How many lords: an army counts with each of its lords.</summary>
        public int Count = 1;
        public string Faction, Doing, Entrance;
        /// <summary>The place he is in, and whether he is shut in there by a siege.</summary>
        public string Inside;
        public bool Shut;
        public float X, Y;
        public int Men;
        public double Strength;
        /// <summary>Hours since he was last seen; 0 in sight.</summary>
        public double SeenAgo;
        /// <summary>How the march clock knows him (asked only for a host's strongest lord).</summary>
        public Func<ClockParty> Clock;
        public string Id => Ids[0];
    }

    /// <summary>
    /// One enemy host as a realm sees it this hour (reports.host). What needs a march (its hours to our places) is worked out when it is asked for, so the hourly look, which only counts, costs
    /// no way.
    /// </summary>
    internal sealed class Host
    {
        /// <summary>The same as long as it is the same host: the one that has most of its lords of the look before (HostBook).</summary>
        public int Id;
        /// <summary>The castle, town or village nearest to it, and where it stands: the place of the lord who has the most strength round him.</summary>
        public readonly string Place;
        public readonly float X, Y;
        /// <summary>The parties of its lords, those marching in its armies too where they are known; and how many lords it has (an army last seen a while ago is known by its leader and its number).</summary>
        public readonly List<string> Lords = new List<string>();
        public readonly int Count;
        /// <summary>The ids of its lords' realms, the one with the most strength in it first.</summary>
        public readonly List<string> Realms;
        public readonly int Men;
        public readonly double Strength;
        /// <summary>How strong it was, with how many lords, and how many hours ago that was (reports.host-grew): NaN when nothing is known from before; for a new host 0.</summary>
        public double StrengthBefore = double.NaN, HoursBefore = double.NaN;
        public int LordsBefore;
        /// <summary>For a new one: nobody of the realm had its place in sight then, so it may have stood there.</summary>
        public bool PlaceUnseen;
        /// <summary>How many of its lords are out of sight now, and how long ago the one longest out of sight was seen.</summary>
        public readonly int Unseen;
        public readonly double UnseenHours;
        /// <summary>The lord it is measured from stands in its place.</summary>
        public readonly bool Inside;

        private readonly World _w;
        private readonly List<HostLord> _lords;
        private readonly HostLord _one, _lead;

        internal Host(World w, HostLord one, IEnumerable<HostLord> lords)
        {
            _w = w;
            _one = one;
            _lords = lords.OrderByDescending(l => l.Strength).ThenBy(l => l.Id, StringComparer.Ordinal).ToList();
            foreach (HostLord l in _lords) Lords.AddRange(l.Ids);
            Count = _lords.Sum(l => l.Count);
            Men = _lords.Sum(l => l.Men);
            Strength = _lords.Sum(l => l.Strength);
            Realms = _lords.GroupBy(l => l.Faction).OrderByDescending(g => g.Sum(l => l.Strength)).Select(g => g.Key).ToList();
            Unseen = _lords.Where(l => l.SeenAgo > 0).Sum(l => l.Count);
            UnseenHours = _lords.Max(l => l.SeenAgo);
            X = one.X;
            Y = one.Y;
            // its strongest lord sets its pace; one shut in by a siege only when they all are
            _lead = _lords.FirstOrDefault(l => !l.Shut) ?? _lords[0];
            SettlementRow inside = w.Holding(one.Inside);
            Inside = IsPlace(inside);
            if (Inside) { Place = inside.Id; return; }
            float least = float.MaxValue;
            foreach (SettlementRow h in w.S.Settlements)
            {
                if (!IsPlace(h)) continue;
                float d = Math.Min(Roads.Crow(X, Y, h), Views.Dist(X, Y, h.X, h.Y));
                if (d < least) { least = d; Place = h.Id; }
            }
        }

        private static bool IsPlace(SettlementRow h) => h != null && (h.Kind == "castle" || h.Kind == "town" || h.Kind == "village");

        internal int LordsOf(string realm) => _lords.Where(l => l.Faction == realm).Sum(l => l.Count);

        private string _doing;
        /// <summary>What its lords do, in words: what most of its strength does first ("39 inside Caradhras, 1 going to Hollin Gate").</summary>
        public string Doing
        {
            get
            {
                if (_doing != null) return _doing;
                var by = _lords.GroupBy(l => (l.Doing ?? "doing unknown") + (l.Shut ? ", under siege there" : "")).Select(g => new { Text = g.Key, Lords = g.Sum(l => l.Count), Strength = g.Sum(l => l.Strength) })
                               .OrderByDescending(g => g.Strength).ThenBy(g => g.Text, StringComparer.Ordinal).ToList();
                if (by.Count == 1) return _doing = "all " + by[0].Text;
                const int most = 3;
                List<string> parts = by.Take(by.Count == most + 1 ? most + 1 : most).Select(g => g.Lords + " " + g.Text).ToList();
                if (by.Count > most + 1) parts.Add(by.Skip(most).Sum(g => g.Lords) + " with other aims");
                return _doing = string.Join(", ", parts);
            }
        }

        // ---------- how far it stands from what is ours (reports.host-far) ----------

        /// <summary>Something of ours it could march to: a holding, or a lord of ours; how far as the crow flies and by road, and the hours (NaN: no way there over land).</summary>
        internal sealed class Goal
        {
            public string Id;
            public SettlementRow At;
            public PartyRow Row;
            public float Crow, Road, X, Y;
            public double Hours = double.NaN;
        }

        /// <summary>The ways it is asked for in one question: to the nearest by road (as the crow flies where the road isn't known). The one it reaches first is among them but for odd ground.</summary>
        private const int WaysTried = 3;

        private bool _asked, _askedCamps, _askedMen;
        private Goal _fort, _holding, _siege, _camp, _man;

        /// <summary>Our castle or town it could reach first.</summary>
        internal Goal Fort { get { AskHoldings(); return _fort; } }
        /// <summary>Our castle, town or village it could reach first.</summary>
        internal Goal Holding { get { AskHoldings(); return _holding; } }
        /// <summary>Our nearest siege camp, by the lord of ours who leads it.</summary>
        internal Goal Siege { get { AskCamps(); return _siege; } }
        /// <summary>Our nearest siege camp or army.</summary>
        internal Goal Camp { get { AskCamps(); return _camp; } }
        /// <summary>Our nearest lord, me included where the realm is mine.</summary>
        internal Goal Man
        {
            get
            {
                if (!_askedMen) { _askedMen = true; _man = First(OurLords().Select(ToLord)); }
                return _man;
            }
        }

        /// <summary>Our castle, town or village it could reach first (its id; null when there is none), and the hours of its march there.</summary>
        public string OurPlace => Holding == null || double.IsNaN(Holding.Hours) ? null : Holding.Id;
        public double OurPlaceHours => Holding?.Hours ?? double.NaN;
        /// <summary>The party of the lord of ours who leads the nearest siege camp or army, and the hours to him; null and NaN for none.</summary>
        public string OurCamp => Camp == null || double.IsNaN(Camp.Hours) ? null : Camp.Id;
        public double OurCampHours => Camp?.Hours ?? double.NaN;

        internal bool NearHoldings => Holding != null && Holding.Hours <= Hosts.March;
        /// <summary>Near enough to be named: within Hosts.March hours of its march of a holding or a lord of ours (reports.host-named).</summary>
        internal bool Close => NearHoldings || (Man != null && Man.Hours <= Hosts.March);

        /// <summary>Could it be there within so many hours (World.HostNear)? Never one that is shut in by a siege with all its lords.</summary>
        internal bool CanBeAt(string place, double hours)
        {
            if (_lords.All(l => l.Shut && l.Inside != place)) return false;
            SettlementRow h = _w.Holding(place);
            PartyRow r = h == null ? _w.Lead(_w.Party(place)) : null;
            Goal g = h != null ? ToHolding(h) : r != null ? ToLord(r) : null;
            if (g == null || !_w.MightReach(Clock, g.X, g.Y, hours)) return false;
            March(g);
            return g.Hours <= hours;
        }

        private void AskHoldings()
        {
            if (_asked) return;
            _asked = true;
            List<Goal> own = _w.S.Settlements.Where(h => h.Faction == _w.Realm && IsPlace(h)).Select(ToHolding).ToList();
            _fort = First(own.Where(g => World.IsFort(g.At)));
            Goal village = First(own.Where(g => !World.IsFort(g.At)));
            _holding = village != null && (_fort == null || !(_fort.Hours <= village.Hours)) ? village : _fort;
        }

        private void AskCamps()
        {
            if (_askedCamps) return;
            _askedCamps = true;
            // a camp of lords who are in no army is one all the same; its leader as the place names him, else the strongest of ours in it (an ally may lead it)
            List<PartyRow> men = OurLords().ToList();
            _siege = First(men.Where(r => r.Besieging != null).GroupBy(r => r.Besieging).Select(g => ToLord(g.FirstOrDefault(r => r.Id == _w.Holding(g.Key)?.Besieger) ?? g.OrderByDescending(World.StrengthOf).First())));
            Goal army = First(men.Where(r => r.Besieging == null && (r.ArmyMen > 0 || r.ArmyLeader == r.Id)).Select(ToLord));
            _camp = army != null && (_siege == null || !(_siege.Hours <= army.Hours)) ? army : _siege;
        }

        private IEnumerable<PartyRow> OurLords() => _w.S.Parties.Where(r => r.Kind == "lord" && !r.Attached && _w.Own(r));

        private Goal ToHolding(SettlementRow h)
        {
            bool gate = h.Gx != 0 || h.Gy != 0;
            return new Goal { Id = h.Id, At = h, X = gate ? h.Gx : h.X, Y = gate ? h.Gy : h.Y, Crow = Roads.Crow(X, Y, h), Road = Roads.To(_w.S, X, Y, _one.Entrance, _one.Inside, h) };
        }

        private Goal ToLord(PartyRow r) => new Goal { Id = r.Id, Row = r, X = r.X, Y = r.Y, Crow = Views.Dist(X, Y, r.X, r.Y), Road = Roads.Between(_w.S, X, Y, _one.Inside ?? _one.Entrance, r.X, r.Y, r.InSettlement ?? r.Entrance) };

        private Goal First(IEnumerable<Goal> goals)
        {
            Goal first = null;
            foreach (Goal g in goals.OrderBy(g => float.IsNaN(g.Road) ? g.Crow : g.Road).Take(WaysTried))
            {
                March(g);
                if (first == null || (!double.IsNaN(g.Hours) && !(first.Hours <= g.Hours))) first = g;
            }
            return first;
        }

        private void March(Goal g)
        {
            MarchTime m = _w.MarchTo(Clock, g.X, g.Y);
            if (!Ways.Proven) m = MarchClock.ByRoad(Clock, m, g.Road, _w.Hours);
            g.Hours = m.Reached ? m.Hours : double.NaN;
        }

        private ClockParty _clock;
        /// <summary>Its march: the pace of its strongest lord (reports.host-far), from where the host stands.</summary>
        private ClockParty Clock
        {
            get
            {
                if (_clock != null) return _clock;
                ClockParty lead = _lead.Clock();
                bool there = Math.Abs(lead.X - X) + Math.Abs(lead.Y - Y) < 0.5f;
                return _clock = there ? lead : new ClockParty { Id = lead.Id + "|host", X = X, Y = Y, SeenHours = _w.Hours, InView = true, Pace = lead.Pace, AlonePace = lead.AlonePace, FreeAt = lead.FreeAt };
            }
        }
    }

    /// <summary>
    /// What each realm's agent knows of the hosts from before (Dec 30, reports.host-grew, .host-sample, .host-kept): the look of the hour before, so that a host keeps its number, and a note of
    /// them every few hours for the days the report looks back. Noted in the hourly look (Brain.Decide), not in the report, which leaves hours out when the clock runs fast. It belongs to the
    /// save: it goes into the save's orders file (CarryOn, the field hosts) and comes back at a load of it. Worker; a lock all the same, since a report shown on the console asks too.
    /// </summary>
    internal static class HostBook
    {
        private sealed class Kept
        {
            public int Id, Lords, Men;
            public string Place;
            public double Strength;
            public List<string> Ids = new List<string>();
        }

        private sealed class Look
        {
            public double Hours;
            public List<Kept> Hosts = new List<Kept>();
            /// <summary>The places of others the realm could look over then: of a host that is new, whether its place was in sight before. Null: not known.</summary>
            public HashSet<string> Sight;
        }

        private sealed class Book
        {
            public int Next = 1;
            public Look Last;
            public readonly List<Look> Notes = new List<Look>();
        }

        private static readonly Dictionary<string, Book> Books = new Dictionary<string, Book>(StringComparer.Ordinal);

        // the hourly pictures don't lie exactly an hour apart
        private const double Slack = 0.5;

        public static void Reset() { lock (Books) Books.Clear(); SightBook.Reset(); }

        /// <summary>This hour's hosts of a realm written down; once for each hourly picture.</summary>
        public static void Note(World w)
        {
            if (w?.Realm == null) return;
            List<Host> hosts = w.Hosts();
            SightBook.Note(w);   // and where each of its enemies was seen last
            var look = new Look { Hours = w.Hours };
            foreach (Host h in hosts) look.Hosts.Add(new Kept { Id = h.Id, Place = h.Place, Lords = h.Count, Men = h.Men, Strength = h.Strength, Ids = h.Lords.ToList() });
            if (w.Realm == w.S.Watched && w.S.InspectedByWatched != null) look.Sight = new HashSet<string>(w.S.InspectedByWatched.Where(id => w.Holding(id)?.Faction != w.Realm), StringComparer.Ordinal);
            lock (Books)
            {
                if (!Books.TryGetValue(w.Realm, out Book b)) Books[w.Realm] = b = new Book();
                b.Notes.RemoveAll(n => n.Hours > w.Hours + 1e-6 || w.Hours - n.Hours > Hosts.Days * 24 + Hosts.Sample + Slack);
                if (b.Notes.Count == 0 || w.Hours - b.Notes[b.Notes.Count - 1].Hours >= Hosts.Sample - Slack) b.Notes.Add(look);
                b.Last = look;
                foreach (Host h in hosts) b.Next = Math.Max(b.Next, h.Id + 1);
            }
        }

        /// <summary>
        /// A realm's hosts of this hour with their numbers and what is known of them from before. The number goes on with the host that has most of the lords of the look before, and at least half
        /// of the smaller of the two; a new one gets the next number, which only Note uses up. The host of the earlier hour is the one that had most of its present lords.
        /// </summary>
        internal static List<Host> Known(World w, List<Host> hosts)
        {
            lock (Books)
            {
                Book b = w.Realm != null && Books.TryGetValue(w.Realm, out Book kept) ? kept : null;
                if (b?.Last != null)
                {
                    var pairs = new List<(int Shared, Host Now, Kept Then)>();
                    foreach (Host h in hosts)
                        foreach (Kept k in b.Last.Hosts)
                        {
                            int shared = Shared(h, k);
                            if (shared > 0 && shared * 2 >= Math.Min(h.Lords.Count, k.Ids.Count)) pairs.Add((shared, h, k));
                        }
                    var taken = new HashSet<int>();
                    foreach ((int Shared, Host Now, Kept Then) p in pairs.OrderByDescending(p => p.Shared).ThenByDescending(p => p.Now.Strength))
                        if (p.Now.Id == 0 && taken.Add(p.Then.Id)) p.Now.Id = p.Then.Id;
                }
                int next = b?.Next ?? 1;
                foreach (Host h in hosts) if (h.Id == 0) h.Id = next++;
                Look then = b?.Notes.FirstOrDefault(n => n.Hours >= w.Hours - Hosts.Days * 24 - Slack && n.Hours < w.Hours - Slack);
                if (then == null) return hosts;
                foreach (Host h in hosts)
                {
                    Kept was = then.Hosts.Select(k => new { Kept = k, Shared = Shared(h, k) }).Where(k => k.Shared > 0).OrderByDescending(k => k.Shared).ThenByDescending(k => k.Kept.Strength).FirstOrDefault()?.Kept;
                    h.HoursBefore = w.Hours - then.Hours;
                    h.StrengthBefore = was?.Strength ?? 0;
                    h.LordsBefore = was?.Lords ?? 0;
                    h.PlaceUnseen = was == null && then.Sight != null && h.Place != null && w.Holding(h.Place)?.Faction != w.Realm && !then.Sight.Contains(h.Place);
                }
                return hosts;
            }
        }

        private static int Shared(Host h, Kept k)
        {
            int n = 0;
            foreach (string id in h.Lords) if (k.Ids.Contains(id)) n++;
            return n;
        }

        // ---------- with the save ----------

        /// <summary>What every realm's book holds, by realm, for a save's orders file.</summary>
        public static JObject KeepForSave()
        {
            JObject Out(Look l) => new JObject
            {
                ["hours"] = l.Hours, ["sight"] = l.Sight == null ? null : new JArray(l.Sight),
                ["hosts"] = new JArray(l.Hosts.Select(k => new JObject { ["id"] = k.Id, ["place"] = k.Place, ["count"] = k.Lords, ["men"] = k.Men, ["strength"] = k.Strength, ["lords"] = new JArray(k.Ids) }))
            };
            var o = new JObject();
            lock (Books)
                foreach (KeyValuePair<string, Book> kv in Books)
                    o[kv.Key] = new JObject { ["next"] = kv.Value.Next, ["last"] = kv.Value.Last == null ? null : Out(kv.Value.Last), ["notes"] = new JArray(kv.Value.Notes.Select(Out)) };
            return o;
        }

        /// <summary>At a load: what that save had, in place of what is here (null: nothing).</summary>
        public static void AtLoad(JObject kept)
        {
            Look In(JObject l)
            {
                var look = new Look { Hours = (double)l["hours"], Sight = l["sight"] is JArray seen ? new HashSet<string>(seen.Select(x => (string)x), StringComparer.Ordinal) : null };
                foreach (JObject k in (l["hosts"] as JArray ?? new JArray()).OfType<JObject>())
                    look.Hosts.Add(new Kept { Id = (int)k["id"], Place = (string)k["place"], Lords = (int?)k["count"] ?? 0, Men = (int?)k["men"] ?? 0, Strength = (double)k["strength"],
                                              Ids = (k["lords"] as JArray ?? new JArray()).Select(x => (string)x).ToList() });
                return look;
            }
            lock (Books)
            {
                Books.Clear();
                if (kept == null) return;
                foreach (JProperty p in kept.Properties())
                {
                    if (!(p.Value is JObject o)) continue;
                    try
                    {
                        var b = new Book { Next = Math.Max(1, (int?)o["next"] ?? 1), Last = o["last"] is JObject last ? In(last) : null };
                        foreach (JObject n in (o["notes"] as JArray ?? new JArray()).OfType<JObject>()) b.Notes.Add(In(n));
                        Books[p.Name] = b;
                    }
                    catch (Exception e) { Diag.Error("the enemy hosts written down at the save", e); }
                }
            }
        }
    }
}
