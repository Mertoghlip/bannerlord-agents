using System;
using System.Collections.Generic;
using System.Linq;

namespace BannerlordAgents.Tools
{
    /// <summary>
    /// The world as one realm knows it, for its tools: built from the hourly copy and the realm's own sight, never from
    /// the game itself, so a tool sees exactly what the agent could see (the fog rule). Enemies are hostile lords and
    /// armies in view; one seen earlier is known from where it was last seen. Game-free, worker thread.
    /// </summary>
    internal sealed class World
    {
        public readonly Snapshot S;
        public readonly string Realm;
        public readonly double Hours;
        private readonly Dictionary<string, Sighting> _sees;
        private readonly Dictionary<string, ViewParty> _lastSeen;
        private readonly HashSet<string> _hostile, _allies;
        private readonly List<PartyRow> _enemies, _bandits;

        /// <summary>An enemy army out of sight is still counted as a threat where it was last seen, for this many hours.</summary>
        public const double RecentHours = 6;

        /// <summary>Map units a party covers in an hour when its speed is unknown.</summary>
        public const float DefaultSpeed = 4f;

        public World(Snapshot s, string realm, Dictionary<string, Sighting> sees, Dictionary<string, ViewParty> lastSeen)
        {
            S = s;
            Realm = realm;
            Hours = s.Hours;
            _sees = sees ?? new Dictionary<string, Sighting>();
            _lastSeen = lastSeen ?? new Dictionary<string, ViewParty>();
            _hostile = realm == s.Watched ? s.HostileToWatched : realm == s.PlayerFaction ? s.HostileToPlayer : new HashSet<string>();
            _allies = s.Factions.TryGetValue(realm ?? "", out FactionRow fr) ? new HashSet<string>(fr.Allies) : new HashSet<string>();
            _enemies = new List<PartyRow>();
            _bandits = new List<PartyRow>();
            foreach (KeyValuePair<string, Sighting> kv in _sees)
            {
                if (!s.PartyById.TryGetValue(kv.Key, out PartyRow r) || r.Attached) continue;
                // a lord shut inside a besieged castle or town (0.19) cannot come out but to sally against the camp: no threat in the field, no joiner of a fight
                // there, no target (harassers posted round your camp counted the lords inside as a danger)
                if (r.InSettlement != null && s.SettlementById.TryGetValue(r.InSettlement, out SettlementRow shut) && shut.BesiegedBy != null && IsFort(shut)) continue;
                if (r.Kind == "lord" && _hostile.Contains(r.Faction ?? "")) _enemies.Add(r);
                else if (r.Kind == "bandit") _bandits.Add(r);
            }
        }

        /// <summary>The hostile lords and armies in view (not those shut inside a besieged castle or town), as the rules count them.</summary>
        public IReadOnlyList<PartyRow> Enemies => _enemies;

        // ---------- bandit hideouts (module 0.33.0) ----------

        /// <summary>
        /// The bandit hideouts the realm knows to hold bands (Brain's memory: seen with bands inside within ForgetHours, and not seen empty since), each as a party
        /// of kind "hideout" that never moves: at its gate, the bands inside it as its men and strength (as seen now when in sight, else as last seen). A guard's
        /// strike on one marches to the gate and attacks it there (the game's own hideout battle, every band inside on its side).
        /// </summary>
        private readonly Dictionary<string, PartyRow> _hideouts = new Dictionary<string, PartyRow>(StringComparer.Ordinal);

        /// <summary>Sets the hideouts the realm knows (Runner.WorldFor, from Brain's memory of the realm).</summary>
        public World KnownHideouts(Dictionary<string, KeyValuePair<double, HideoutRow>> known)
        {
            _hideouts.Clear();
            if (known == null) return this;
            foreach (KeyValuePair<string, KeyValuePair<double, HideoutRow>> kv in known)
            {
                HideoutRow h = kv.Value.Value;
                if (h == null) continue;
                if (S.WatchedHideouts != null && S.WatchedHideouts.ContainsKey(h.Id) && S.HideoutById.TryGetValue(h.Id, out HideoutRow now)) h = now;
                if (h.Bands <= 0) continue;
                _hideouts[h.Id] = new PartyRow { Id = h.Id, Name = h.Name, Kind = "hideout", Faction = h.Faction, X = h.X, Y = h.Y, Men = h.Men, Strength = h.Strength, ArmyParties = h.Bands };
            }
            return this;
        }

        /// <summary>A bandit hideout the realm knows to hold bands, or null.</summary>
        public PartyRow Hideout(string id) => id != null && _hideouts.TryGetValue(id, out PartyRow h) ? h : null;

        /// <summary>The bandit hideouts the realm knows to hold bands within r of a place, nearest first.</summary>
        public List<PartyRow> HideoutsNear(string place, double r)
        {
            if (_hideouts.Count == 0 || !Where(place, out float px, out float py)) return new List<PartyRow>();
            return _hideouts.Values.Where(h => Math.Sqrt((h.X - px) * (h.X - px) + (h.Y - py) * (h.Y - py)) <= r)
                                   .OrderBy(h => (h.X - px) * (h.X - px) + (h.Y - py) * (h.Y - py)).ToList();
        }

        public PartyRow Party(string id) => id == null ? null : S.PartyById.TryGetValue(id, out PartyRow r) ? r : _hideouts.TryGetValue(id, out PartyRow h) ? h : null;
        public SettlementRow Holding(string id) => id != null && S.SettlementById.TryGetValue(id, out SettlementRow h) ? h : null;

        public bool Own(PartyRow r) => r != null && r.Faction == Realm;
        /// <summary>In view: its own, or seen this hour; a known bandit hideout counts as in view (it never moves, and the realm knows what it held).</summary>
        public bool Visible(PartyRow r) => r != null && (Own(r) || _sees.ContainsKey(r.Id) || (r.Kind == "hideout" && _hideouts.ContainsKey(r.Id)));
        public bool HostileFaction(string f) => f != null && _hostile.Contains(f);
        public bool Ally(string f) => f != null && _allies.Contains(f);

        public static bool IsFort(SettlementRow h) => h != null && (h.Kind == "town" || h.Kind == "castle");

        /// <summary>A party's fighting strength: its whole army's when it leads one.</summary>
        public static double StrengthOf(PartyRow r) => r == null ? 0 : r.ArmyStrength > 0 ? r.ArmyStrength : r.Strength;
        /// <summary>Its men by troop power, the army's for an army's leader (module 0.27.3; beside StrengthOf).</summary>
        public static float[] SpreadOf(PartyRow r) => r == null ? null : r.ArmyStrength > 0 ? r.ArmySpread : r.Spread;
        public static int MenOf(PartyRow r) => r == null ? 0 : r.ArmyMen > 0 ? r.ArmyMen : r.Men;

        /// <summary>Where something is: a holding, a party in view or of ours, or where an enemy was last seen.</summary>
        public bool Where(string id, out float x, out float y)
        {
            x = y = 0;
            if (id == null) return false;
            if (Spots.TryParse(id, out x, out y)) return true;
            SettlementRow h = Holding(id);
            if (h != null) { x = h.X; y = h.Y; return true; }
            PartyRow r = Party(id);
            if (r != null && Visible(r)) { x = r.X; y = r.Y; return true; }
            if (_lastSeen.TryGetValue(id, out ViewParty v)) { x = v.X; y = v.Y; return true; }
            return false;
        }

        public double Distance(string a, string b)
        {
            if (!Where(a, out float ax, out float ay) || !Where(b, out float bx, out float by)) return double.NaN;
            return Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
        }

        /// <summary>
        /// How near something is to a place (0.12.1): to a holding, the nearer of its centre and its gate, since a lord sent
        /// close to it stands by its gate. On a mountain castle the gate is over 3 from the centre (Caradhras 3.3, Sirannon 3.4,
        /// Nanduhirion 3.5): in run 20261025-1524-C2 three sieges stood 4.3 to 4.7 from Caradhras' gate, 6.8 and 7.8 from its
        /// centre, for up to 15 days, waiting for "within 6" of the centre.
        /// </summary>
        public double Near(string a, string place)
        {
            double d = Distance(a, place);
            SettlementRow h = Holding(place);
            if (h == null || (h.Gx == 0 && h.Gy == 0) || !Where(a, out float ax, out float ay)) return d;
            double g = Math.Sqrt((ax - h.Gx) * (ax - h.Gx) + (ay - h.Gy) * (ay - h.Gy));
            return double.IsNaN(d) ? g : Math.Min(d, g);
        }

        /// <summary>
        /// The distance by road between two things the realm knows of, as the game reckons a march (Roads): holdings by the
        /// game's own table, a party through the entrance of the ground it stands on (an enemy seen earlier, through where it
        /// was seen). NaN when the game's table lacks the way, or for a spot (no entrance known).
        /// </summary>
        public double RoadDistance(string a, string b)
        {
            if (!Locate(a, out float ax, out float ay, out string ea, out SettlementRow ha) || !Locate(b, out float bx, out float by, out string eb, out SettlementRow hb)) return double.NaN;
            if (ha != null && hb != null) return S.Roads != null && S.Roads.TryGet(ha.Id, hb.Id, out float d) ? d : double.NaN;
            if (hb != null) return Roads.To(S, ax, ay, ea, null, hb);
            if (ha != null) return Roads.To(S, bx, by, eb, null, ha);
            return Roads.Between(S, ax, ay, ea, bx, by, eb);
        }

        /// <summary>
        /// As the crow flies between the very points RoadDistance measures (a holding at its gate), for the two side by side (Dec 7, KNOWN-FAULTS 31: Distance takes a holding's
        /// middle, so "6.2 (2.0 by road)"). NaN when either is unknown.
        /// </summary>
        public double CrowDistance(string a, string b)
        {
            if (!Locate(a, out float ax, out float ay, out _, out _) || !Locate(b, out float bx, out float by, out _, out _)) return double.NaN;
            return Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
        }

        /// <summary>What a party is doing, as the realm knows it: in view (or its own) now, else as last seen; null if never seen.</summary>
        public string DoingOf(string id)
        {
            PartyRow r = Lead(Party(id));
            if (r != null && Visible(r)) return Views.Doing(S, r);
            return id != null && _lastSeen.TryGetValue(r?.Id ?? id, out ViewParty v) ? v.Doing : null;
        }

        /// <summary>The holding a party is heading for (going to, besieging, raiding...), as the realm knows it; null for none.</summary>
        public string TowardOf(string id)
        {
            PartyRow r = Lead(Party(id));
            if (r != null && Visible(r)) return Views.Toward(r);
            return id != null && _lastSeen.TryGetValue(r?.Id ?? id, out ViewParty v) ? v.Toward : null;
        }

        /// <summary>Where a party is, in words, with the realm's nearest holding: "12 (14 by road) from Caradhras; 63 (260 by road) from your Western Moria".</summary>
        public string WhereOf(string id)
        {
            PartyRow r = Lead(Party(id));
            ViewParty v = null;
            if (r != null && Visible(r)) v = Views.Party(S, r, null, "enemy", S.Settlements.Where(h => h.Faction == Realm).ToList(), Realm);
            else if (id != null) _lastSeen.TryGetValue(r?.Id ?? id, out v);
            if (v == null) return "where not known";
            string near = v.Near == null ? "in the wilds" : v.NearDistance < 1f ? "at " + v.Near : Roads.Both(v.NearDistance, v.NearRoad) + " from " + v.Near;
            return near + (v.NearestHolding != null && v.NearestHolding != v.Near ? "; " + Roads.Both(v.HoldingDistance, v.HoldingRoad) + " from your " + v.NearestHolding : "");
        }

        /// <summary>Where something is and the entrance its road distances count from (a holding: itself, at its gate).</summary>
        internal bool Locate(string id, out float x, out float y, out string entrance, out SettlementRow holding)
        {
            x = y = 0;
            entrance = null;
            holding = Holding(id);
            if (holding != null) { x = holding.Gx != 0 || holding.Gy != 0 ? holding.Gx : holding.X; y = holding.Gx != 0 || holding.Gy != 0 ? holding.Gy : holding.Y; entrance = holding.Id; return true; }
            if (id == null || Spots.TryParse(id, out x, out y)) return id != null;
            PartyRow r = Party(id);
            if (r != null && Visible(r)) { x = r.X; y = r.Y; entrance = r.InSettlement ?? r.Entrance; return true; }
            if (_lastSeen.TryGetValue(id, out ViewParty v)) { x = v.X; y = v.Y; entrance = v.Entrance; return true; }
            return false;
        }

        /// <summary>The game's speed number for a party (its base: open ground, by day), as its tooltip shows it there.</summary>
        public static float Speed(PartyRow r) => r != null && r.Speed > 0.2f ? r.Speed : DefaultSpeed;

        /// <summary>
        /// Map units the party covers in an hour over a whole day on open ground, night counted, by the game's own rules
        /// (GamePace: its speed sum, / 1.2): for marches known only by their length (0.7.3; before, distance over the speed
        /// number, some 20% too quick).
        /// </summary>
        public double PerHour(PartyRow r)
        {
            float u = Forecast.DayPerHour(S, r);
            return u > 0.05f ? u : Speed(r) * Common.GamePace.UnitsPerSpeedHour;
        }

        public bool InView(string id)
        {
            PartyRow r = Party(id);
            return r != null && Visible(r);
        }

        public double SeenAgo(string id)
        {
            if (InView(id)) return 0;
            return id != null && _lastSeen.TryGetValue(id, out ViewParty v) ? Hours - v.SeenHours : 9999;
        }

        /// <summary>A party no longer on the map: beaten, captured or broken up. A party merely out of sight is not gone.</summary>
        public bool Gone(string id)
        {
            if (id == null) return true;
            if (Holding(id) != null) return false;
            return Party(id) == null;
        }

        /// <summary>A party marching inside an army stands for its army: its leader's party.</summary>
        public PartyRow Lead(PartyRow r) => r != null && r.Attached && r.ArmyLeader != null && S.PartyById.TryGetValue(r.ArmyLeader, out PartyRow l) ? l : r;

        /// <summary>The strength the realm knows of (the whole army's, for a party in one): in view or ours now, else as last seen; none if never seen.</summary>
        public double? KnownStrength(string id)
        {
            PartyRow r = Lead(Party(id));
            if (r != null && Visible(r)) return StrengthOf(r);
            // Dec 7 (KNOWN-FAULTS 51): out of sight, its own sighting only, never the army the live party has joined since
            if (id != null && _lastSeen.TryGetValue(id, out ViewParty v)) return v.Strength;
            return null;
        }

        /// <summary>Its parties' traits as the realm knows them (module 0.27.4: its own lords' perks as they are, others' its typical lord's), the army's for a party in one.</summary>
        public List<float[]> KnownForces(string id)
        {
            PartyRow r = Lead(Party(id));
            if (r != null && Visible(r)) return Forecast.Seen(S, Realm, r);
            if (id != null && _lastSeen.TryGetValue(id, out ViewParty v)) return v.Traits;   // KNOWN-FAULTS 51: as KnownStrength
            return null;
        }

        /// <summary>The realm's sight of a battle's parties (module 0.27.4), for a battle's run ahead.</summary>
        public Func<IEnumerable<ForceRow>, List<float[]>> Seer() => Forecast.Seer(S, Realm);

        /// <summary>Its men by troop power as the realm knows them (module 0.27.3; beside KnownStrength): the army's for a party in one.</summary>
        public float[] KnownSpread(string id)
        {
            PartyRow r = Lead(Party(id));
            if (r != null && Visible(r)) return SpreadOf(r);
            if (id != null && _lastSeen.TryGetValue(id, out ViewParty v)) return v.Spread;   // KNOWN-FAULTS 51: as KnownStrength
            return null;
        }

        public int? KnownMen(string id)
        {
            PartyRow r = Party(id);
            if (r != null && Visible(r)) return MenOf(r);
            if (id != null && _lastSeen.TryGetValue(id, out ViewParty v)) return v.ArmyMen > 0 ? v.ArmyMen : v.Men;
            return null;
        }

        /// <summary>Hostile lords and armies in view within r of a place, nearest first.</summary>
        public List<PartyRow> EnemiesNear(string place, double r, string except = null)
        {
            var list = new List<PartyRow>();
            if (!Where(place, out float px, out float py)) return list;
            foreach (PartyRow e in _enemies)
            {
                if (e.Id == except) continue;
                double d = Math.Sqrt((e.X - px) * (e.X - px) + (e.Y - py) * (e.Y - py));
                if (d <= r) list.Add(e);
            }
            return list.OrderBy(e => (e.X - px) * (e.X - px) + (e.Y - py) * (e.Y - py)).ToList();
        }

        /// <summary>Everything in view within r of a place that could attack a lord: hostile lords and armies, and bandits. Nearest first.</summary>
        public List<PartyRow> ThreatsInView(string place, double r)
        {
            List<PartyRow> list = EnemiesNear(place, r);
            if (!Where(place, out float px, out float py)) return list;
            foreach (PartyRow b in _bandits)
                if (Math.Sqrt((b.X - px) * (b.X - px) + (b.Y - py) * (b.Y - py)) <= r) list.Add(b);
            return list.OrderBy(e => (e.X - px) * (e.X - px) + (e.Y - py) * (e.Y - py)).ToList();
        }

        /// <summary>
        /// The strength that threatens a place, as the realm can judge it: hostile lords, armies and bandits in view within r,
        /// and hostile lords and armies seen there within the last RecentHours, at the place they were last seen (an army
        /// that walked out of sight an hour ago has not gone away). A party known gone is not counted.
        /// </summary>
        public double ThreatStrength(string place, double r, string except = null) => Threat(place, r, except != null ? new HashSet<string> { except } : null, true, 0);

        /// <summary>The same, leaving out a whole group already counted (a danger counted as a group).</summary>
        public double ThreatStrength(string place, double r, ICollection<string> except) => Threat(place, r, except, true, 0);

        /// <summary>The same, and every enemy lord and army in view that could reach the place within joinHours (a tool's join_hours, 0.12.3).</summary>
        public double ThreatStrength(string place, double r, double joinHours) => Threat(place, r, null, true, joinHours);

        /// <summary>The same without bandits: hostile lords and armies only, the forces that make a lord needed where it is.</summary>
        public double EnemyThreat(string place, double r) => Threat(place, r, null, false, 0);

        /// <summary>
        /// Since 0.12.3 the threat a tool's rules weigh counts, beside the parties within r, every enemy lord and army in view that
        /// could reach the place within the tool's join_hours (Joiners), wherever it stands: in run 20261025-1609-C2 eleven lords
        /// marching to join Thrurg stood 27 to 29 from Torech Emel, outside Alenon's area, and counted for nothing.
        /// </summary>
        private double Threat(string place, double r, ICollection<string> except, bool bandits, double joinHours)
        {
            if (!Where(place, out float px, out float py)) return 0;
            // 0.25.5: the enemy lords' fight and the bandits' fight are weighed apart and the larger stands (WorseFight); never their sum
            List<PartyRow> near = EnemiesNear(place, r);
            var counted = new HashSet<string>(near.Select(e => e.Id));
            // an enemy the realm's ruler is attacking in person with the stronger force is his fight, not a threat (0.13.11)
            HashSet<string> hunted = RulerHunts();
            if (hunted.Count > 0) except = except == null ? hunted : new HashSet<string>(except.Concat(hunted));
            double banditFight = bandits ? BanditFight(BanditsNear(px, py, r), px, py, b => except != null && except.Contains(b.Id)).Sum(StrengthOf) : 0;
            double sum = near.Where(e => except == null || !except.Contains(e.Id)).Sum(StrengthOf);
            if (joinHours > 0)
                foreach (PartyRow m in Joiners(px, py, joinHours))
                    if (counted.Add(m.Id) && (except == null || !except.Contains(m.Id))) sum += StrengthOf(m);
            foreach (KeyValuePair<string, ViewParty> kv in _lastSeen)
            {
                ViewParty v = kv.Value;
                if ((except != null && except.Contains(kv.Key)) || counted.Contains(kv.Key) || v.Relation != "enemy" || Hours - v.SeenHours > RecentHours || InView(kv.Key) || Gone(kv.Key)) continue;
                if (Math.Sqrt((v.X - px) * (v.X - px) + (v.Y - py) * (v.Y - py)) <= r) sum += v.Strength;
            }
            return Math.Max(sum, banditFight);
        }

        /// <summary>
        /// The forces within r of a place themselves, each with its strength (Dec 24, the raid's own bar, forces_near and strongest_force_near), without those farther off who could join them: every
        /// enemy lord and army in view there, with those seen there in the last RecentHours, those the realm's ruler hunts too; or the strongest band of bandits there with the bands that could
        /// join its fight, whichever fight is the worse. Null for a place not known.
        /// </summary>
        public List<KeyValuePair<string, double>> ForcesNear(string place, double r)
        {
            if (double.IsNaN(r) || !Where(place, out float px, out float py)) return null;
            var lords = EnemiesNear(place, r).ToDictionary(e => e.Id, StrengthOf, StringComparer.Ordinal);
            foreach (KeyValuePair<string, ViewParty> kv in _lastSeen)
            {
                ViewParty v = kv.Value;
                if (lords.ContainsKey(kv.Key) || v.Relation != "enemy" || !HostileFaction(v.Faction) || Hours - v.SeenHours > RecentHours || InView(kv.Key) || Gone(kv.Key)) continue;
                if (Math.Sqrt((v.X - px) * (v.X - px) + (v.Y - py) * (v.Y - py)) <= r) lords[kv.Key] = v.Strength;
            }
            List<PartyRow> bands = BanditFight(BanditsNear(px, py, r), px, py, b => false);
            return bands.Sum(StrengthOf) > lords.Values.Sum() ? bands.Select(b => new KeyValuePair<string, double>(b.Id, StrengthOf(b))).ToList() : lords.ToList();
        }

        /// <summary>
        /// Dec 7 (KNOWN-FAULTS 47, doctrine run day 155: "Strength 38,799 could reach Aragorn within 9.59 hours" while Yurzal's host stood in its siege camp at Dale,
        /// 28.2 away, a day and more at its own pace): the threat a guard's rules weigh by the march clock, each enemy at its own pace, where threat_near counts a radius
        /// made of the guard's own pace. The worse of two fights that never join (WorseFight): the hostile lords and armies in view that could reach the place (a
        /// holding at its gate) within hours, and those seen in the last RecentHours from where they were seen, with, once any could, every hostile lord and army in
        /// view that could join a fight there within joinHours; or the bands of bandits in view that could reach it within hours, the strongest of them with the bands
        /// that could join its fight (BanditFight). The parties in except, and those the ruler hunts in person, are left out. Each march is tried first by the straight
        /// line at the party's fastest pace (CanReachWithin), so only those that pass cost the clock.
        /// </summary>
        public double ThreatWithin(string place, double hours, double joinHours, ICollection<string> except = null)
        {
            if (double.IsNaN(hours) || hours < 0 || !Locate(place, out float px, out float py, out _, out _)) return 0;
            HashSet<string> hunted = RulerHunts();
            bool Skip(PartyRow e) => (except != null && except.Contains(e.Id)) || hunted.Contains(e.Id);
            var counted = new HashSet<string>(StringComparer.Ordinal);
            double lords = 0;
            foreach (PartyRow e in _enemies)
                if (!Skip(e) && CanReachWithin(SeenOf(e), px, py, hours, out _) && counted.Add(e.Id)) lords += StrengthOf(e);
            foreach (KeyValuePair<string, ViewParty> kv in _lastSeen)
            {
                ViewParty v = kv.Value;
                if ((except != null && except.Contains(kv.Key)) || counted.Contains(kv.Key) || v.Relation != "enemy" || Hours - v.SeenHours > RecentHours || InView(kv.Key) || Gone(kv.Key)) continue;
                if (CanReachWithin(SeenOf(v, TrustLastPace), px, py, hours, out _) && counted.Add(kv.Key)) lords += v.Strength;
            }
            if (counted.Count > 0 && joinHours > 0)
                foreach (PartyRow m in Joiners(px, py, joinHours))
                    if (!Skip(m) && counted.Add(m.Id)) lords += StrengthOf(m);
            double bands = BanditFight(_bandits.Where(b => CanReachWithin(SeenOf(b), px, py, hours, out _)).ToList(), px, py, Skip).Sum(StrengthOf);
            return Math.Max(lords, bands);
        }

        // ---------- the bandits' fight (0.25.5) ----------

        /// <summary>
        /// How long a fight with a band of bandits lasts at most, for the bands that may join it (0.25.5, Nov 27, run 20261127-0430-C1). Read in the 1.4.8 source and
        /// measured: bandits are at war with every realm and with none of their own kind (DefaultDiplomacyModel.GetShallowDiplomaticStance; TAOM leaves it), and a party
        /// joins a side only when none there is at war with it and all on the other side are (MapEvent.CanPartyJoinBattle). So no realm's lord joins a band's fight
        /// (3 of 21,643 fights in five runs, through a gap when a lord attacks someone already fighting), no band joins a fight between lords, and other bands may
        /// join a band's fight: a band is at most 200 men, and in 6,266 fights against a lord the bands' side passed 300 in 2.3% (one band in 97.7%). A fight with
        /// one band is over within an hour or two, so the bands that could reach it within this many hours count with it, those farther off do not.
        /// The threat had added every band within reach to the enemy lords: guards sat inside for weeks at Caras Laerolin (about 49 bands, 8,600, no enemy lord
        /// within 50) and Mount Gundabad (about 35 bands round two hideouts).
        /// </summary>
        public const double BanditFightHours = 2;

        /// <summary>The bands of bandits in view within r of a point, nearest first.</summary>
        private List<PartyRow> BanditsNear(float px, float py, double r) =>
            _bandits.Where(b => Math.Sqrt((b.X - px) * (b.X - px) + (b.Y - py) * (b.Y - py)) <= r).OrderBy(b => (b.X - px) * (b.X - px) + (b.Y - py) * (b.Y - py)).ToList();

        /// <summary>
        /// The worst fight bandits could bring to a point (0.25.5): the strongest band among those near it, and every band in view that could reach the point within
        /// BanditFightHours (the bands that may join its fight), each once; skip left out. Empty with no band near.
        /// </summary>
        private List<PartyRow> BanditFight(IEnumerable<PartyRow> nearBands, float x, float y, Func<PartyRow, bool> skip)
        {
            var list = new List<PartyRow>();
            PartyRow strongest = nearBands.Where(b => !skip(b)).OrderByDescending(StrengthOf).FirstOrDefault();
            if (strongest == null) return list;
            var seen = new HashSet<string> { strongest.Id };
            list.Add(strongest);
            foreach (PartyRow b in _bandits)
                if (!seen.Contains(b.Id) && !skip(b) && CanReachWithin(SeenOf(b), x, y, BanditFightHours, out _) && seen.Add(b.Id)) list.Add(b);
            return list;
        }

        /// <summary>
        /// The strength of the other bands of bandits in view that could reach a band's place within hours (0.25.5): those that may join a fight with it while it
        /// lasts (a fight weighed against a band counts the band and these, never enemy lords). 0 for none, or no such band.
        /// </summary>
        public double BandsReaching(string band, double hours)
        {
            PartyRow b0 = Party(band);
            if (b0 == null || !(hours > 0)) return 0;
            double sum = 0;
            foreach (PartyRow b in _bandits)
                if (b.Id != b0.Id && CanReachWithin(SeenOf(b), b0.X, b0.Y, hours, out _)) sum += StrengthOf(b);
            return sum;
        }

        /// <summary>The worse of two fights that never join (0.25.5): the enemy lords' and the bandits'; the lords' when they are even.</summary>
        private static List<PartyRow> WorseFight(List<PartyRow> lords, List<PartyRow> bandits) => bandits.Sum(StrengthOf) > lords.Sum(StrengthOf) ? bandits : lords;

        /// <summary>
        /// The army a party marches with (0.12.2): the army it is in, or the one it is marching to join (Views.JoiningHead), else
        /// itself. A shadow spares the army it shadows and the lords marching to join it.
        /// </summary>
        public PartyRow HeadOf(PartyRow e) => e == null ? null : Views.JoiningHead(S, e) is PartyRow head ? Lead(head) : Lead(e);

        /// <summary>
        /// Hours a party in view needs to reach a point (0.21.0: by the march clock, its exact pace stretch by stretch for the ground and the hour, starting
        /// when its battle ends; until the copy of the game's way-finder the way is the straight line, the ground read along it). +inf when it cannot.
        /// </summary>
        public double HoursTo(PartyRow e, float x, float y)
        {
            Common.MarchTime m = MarchTo(SeenOf(e), x, y);
            return m.Reached ? m.Hours : double.PositiveInfinity;
        }

        // ---------- the march clock (0.21.0, docs/PLAN-ways.md) ----------

        /// <summary>A party in view as the clock knows it: where it (its army) stands, its exact pace (Forecast.PaceOf), its leader's own pace if it leads an army, and when its battle ends.</summary>
        public Common.ClockParty SeenOf(PartyRow e)
        {
            // once for the hour's view: the rules for help and shelter ask for the same lords and enemies again and again (Dec 25)
            if (e?.Id == null || !ReferenceEquals(Party(e.Id), e)) return Seen(e);
            if (!_seen.TryGetValue(e.Id, out Common.ClockParty kept)) _seen[e.Id] = kept = Seen(e);
            return kept;
        }

        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Common.ClockParty> _seen = new System.Collections.Concurrent.ConcurrentDictionary<string, Common.ClockParty>(StringComparer.Ordinal);

        private Common.ClockParty Seen(PartyRow e)
        {
            PartyRow lead = Lead(e) ?? e;
            var sp = new Common.ClockParty { Id = e.Id, X = lead.X, Y = lead.Y, SeenHours = Hours, InView = true, Pace = Forecast.PaceOf(S, lead) };
            if (sp.Pace != null && lead.ArmyMen > lead.Men) sp.AlonePace = Common.MarchClock.AlonePace(sp.Pace, lead.ArmyMen, lead.Men);
            if (lead.InBattle)
            {
                double left = Runner.HoursLeftAlone(BattleOf(lead.Id), this);
                if (!double.IsNaN(left)) sp.FreeAt = Hours + left;
            }
            return sp;
        }

        /// <summary>
        /// The order whose rules are being run trusts the last-seen pace of enemies seen more than a day ago (its unseen_floor 0, 0.21.0): set by the runner around
        /// each order's hour, so its caution, relief bars, storm guard and could_reach count them at that pace +10% rather than no slower than speed 2.8.
        /// </summary>
        public bool TrustLastPace;

        /// <summary>An order's first look, in the hour it is given (Runner.Start): the other orders look again only at the next hour.</summary>
        internal bool FirstLook;

        /// <summary>
        /// Module 0.27.9 (Nov 30, run 20261130-0840-C2: the battle outside Glad Thaw, 21 parties of ours against 44, was run again blow by blow for every party in it each time
        /// an order weighed the strength near a lord (SeenOf, through Joiners and Company), thousands of times an hour, so the helper's hourly order step took 20 to 113 s and the
        /// map held for it 70% of the time): each battle's clock alone (by battle, and whose morale the realm sees) and its hours left with the joiners in view, worked out
        /// once for this hour's view (Runner.Clock, Runner.HoursLeft). Neither depends on the order asking.
        /// </summary>
        internal readonly Dictionary<(BattleRow, bool?), double> BattleEnds = new Dictionary<(BattleRow, bool?), double>();
        internal readonly Dictionary<BattleRow, double> BattleLeft = new Dictionary<BattleRow, double>();

        /// <summary>A party seen earlier as the clock knows it: where and when it was seen, its pace then, and for an army its leader's own pace (trust: see TrustLastPace).</summary>
        public static Common.ClockParty SeenOf(ViewParty v, bool trust = false)
        {
            var sp = new Common.ClockParty { Id = v.Id, X = v.X, Y = v.Y, SeenHours = v.SeenHours, InView = false, Pace = v.March, Trust = trust };
            if (v.March != null && v.ArmyMen > v.Men) sp.AlonePace = Common.MarchClock.AlonePace(v.March, v.ArmyMen, v.Men);
            return sp;
        }

        /// <summary>An enemy out of sight as the clock knows it from where it was last seen, for every order alike (whatever its unseen_floor); null when it never was.</summary>
        internal Common.ClockParty SeenEarlier(string id) => id != null && _lastSeen.TryGetValue(id, out ViewParty v) ? SeenOf(v) : null;

        private readonly Dictionary<string, Common.MarchTime> _marches = new Dictionary<string, Common.MarchTime>(StringComparer.Ordinal);

        /// <summary>
        /// When a party could reach a point, by the march clock (kept for the hour): in view at its exact pace, seen earlier at its pace then +10% (and no slower
        /// than speed 2.8 after a day), forgotten after three days. The way: the one the game planned for it when it marches to that very point, else a straight
        /// line with the ground read along it, until the copy of the game's own way-finder takes its place (docs/PLAN-ways.md).
        /// </summary>
        private static string MarchKey(Common.ClockParty sp, float x, float y) =>
            (sp.Id ?? "?") + (sp.InView ? "|v|" : sp.Trust ? "|t|" : "|s|") + Math.Round(x, 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + Math.Round(y, 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>
        /// Module 0.30.0 (WayPool): the ways these marches will ask for, worked out side by side ahead of them (Ways.Prefetch), so the marches then asked one by one
        /// find them kept. Leaves out the marches already reckoned this hour and those on the way the game planned for the party (WayFor). Nothing an answer says
        /// changes; only how long it takes.
        /// </summary>
        public void WarmWays(IEnumerable<KeyValuePair<Common.ClockParty, float[]>> marches)
        {
            if (!Ways.Proven || WayPool.Threads == 0 || marches == null) return;
            var ends = new List<float[]>();
            foreach (KeyValuePair<Common.ClockParty, float[]> m in marches)
            {
                Common.ClockParty sp = m.Key;
                float[] to = m.Value;
                if (sp == null || to == null || to.Length < 2) continue;
                if (_marches.ContainsKey(MarchKey(sp, to[0], to[1])) || PlannedWayTo(sp, to[0], to[1])) continue;
                ends.Add(new[] { sp.X, sp.Y, to[0], to[1] });
            }
            Ways.Prefetch(ends);
        }

        public Common.MarchTime MarchTo(Common.ClockParty sp, float x, float y)
        {
            string key = MarchKey(sp, x, y);
            if (_marches.TryGetValue(key, out Common.MarchTime kept)) return kept;
            MapGround g = MapGround.For(S?.MapCrc);
            Common.MarchTime m = Common.MarchClock.Reach(sp, WayFor(sp, x, y), g != null ? (Func<float, float, int>)g.TerrainAt : null, Hours);
            _marches[key] = m;
            return m;
        }

        /// <summary>
        /// When a party could reach a holding (its gate, where parties arrive): on the straight line stretched to the game's road length where its table knows the
        /// way from where the party is or was seen (MarchClock.ByRoad), unless it marches there on the way the game planned for it.
        /// </summary>
        public Common.MarchTime MarchTo(Common.ClockParty sp, SettlementRow h)
        {
            if (h == null) return new Common.MarchTime();
            bool gate = h.Gx != 0 || h.Gy != 0;
            float x = gate ? h.Gx : h.X, y = gate ? h.Gy : h.Y;
            return MarchTo(sp, h, x, y);
        }

        /// <summary>The same to a point beside the holding: where the leader of a siege camp stands (a lord going there and an enemy joining its battle, by one clock).</summary>
        internal Common.MarchTime MarchTo(Common.ClockParty sp, SettlementRow h, float x, float y)
        {
            Common.MarchTime m = MarchTo(sp, x, y);
            if (sp.InView && sp.Id != null && Party(sp.Id) is PartyRow e && Lead(e) is PartyRow lead && Forecast.Marching(lead) && (lead.Tx - x) * (lead.Tx - x) + (lead.Ty - y) * (lead.Ty - y) <= 25f)
                return m;
            // the game's own way (the proven copy of its way-finder) needs no stretching; the straight line is stretched to the road
            if (Ways.Proven) return m;
            return Common.MarchClock.ByRoad(sp, m, sp.Id != null ? RoadDistance(sp.Id, h.Id) : double.NaN, Hours);
        }

        /// <summary>
        /// Hours a party (one of the realm's own, or one in view) needs to reach a holding, a party or a spot the realm knows of, by the march clock (0.21.0): to a
        /// holding at its gate, stretched to the game's road length where it is known; to a party where it stands or was last seen. NaN when either is unknown.
        /// </summary>
        public double HoursFor(PartyRow r, string to)
        {
            if (r == null || to == null) return double.NaN;
            Common.MarchTime m;
            SettlementRow h = Holding(to);
            if (h != null) m = MarchTo(SeenOf(r), h);
            else if (Locate(to, out float x, out float y, out _, out _)) m = MarchTo(SeenOf(r), x, y);
            else return double.NaN;
            return m.Reached ? m.Hours : double.NaN;
        }

        /// <summary>
        /// Dec 7 (KNOWN-FAULTS 4, run 20261205-1200-C2: 526 strikes ended "gave up the chase", and when the target was a lord it was faster than the guard in 81% of
        /// them): the hours a lord needs to catch a party in view, by the straight line at both paces over a day (PerHour), the party held to where it marches (the
        /// end of the way the game planned for it) and stopping there. A party standing, in a battle, besieging or inside a holding is where it is. NaN when it cannot
        /// be caught: it goes into a castle or town before he could reach it, or it is not in view. A lord on the march may turn or stop, so this is a reckoning, not a
        /// promise; the chase still gives up when it has not closed in for 6 hours.
        /// </summary>
        public double CatchHours(PartyRow me, string foe)
        {
            PartyRow f = Party(foe), lead = Lead(f);
            if (me == null || lead == null || !Visible(lead)) return double.NaN;
            double vg = PerHour(me);
            if (!(vg > 0.05)) return double.NaN;
            double rx = lead.X - me.X, ry = lead.Y - me.Y, d0 = Math.Sqrt(rx * rx + ry * ry);
            double ex = lead.Tx - lead.X, ey = lead.Ty - lead.Y, left = Math.Sqrt(ex * ex + ey * ey);
            double vt = PerHour(lead);
            // standing, patrolling about where it stands, fighting or camped: it is where it is
            if (!Forecast.Marching(lead) || (lead.Tx == 0 && lead.Ty == 0) || left < 0.5 || !(vt > 0.05)) return d0 / vg;
            double ux = ex / left, uy = ey / left, stop = left / vt;
            // the soonest hour t (before it stops) with vg t = |r + u vt t|: (vt² - vg²) t² + 2 vt (u·r) t + |r|² = 0
            double a = vt * vt - vg * vg, b = 2 * vt * (ux * rx + uy * ry), c = d0 * d0, t = double.NaN;
            if (Math.Abs(a) < 1e-9) { if (b < 0) t = -c / b; }
            else
            {
                double disc = b * b - 4 * a * c;
                if (disc >= 0)
                {
                    double s = Math.Sqrt(disc), t1 = (-b - s) / (2 * a), t2 = (-b + s) / (2 * a);
                    t = new[] { t1, t2 }.Where(x => x >= 0).DefaultIfEmpty(double.NaN).Min();
                }
            }
            if (!double.IsNaN(t) && t <= stop) return t;
            // not before it gets where it goes: there, unless that is behind walls
            SettlementRow into = Holding(TowardOf(lead.Id));
            if (IsFort(into) && (into.X - lead.Tx) * (into.X - lead.Tx) + (into.Y - lead.Ty) * (into.Y - lead.Ty) <= 25) return double.NaN;
            double toEnd = Math.Sqrt((lead.Tx - me.X) * (lead.Tx - me.X) + (lead.Ty - me.Y) * (lead.Ty - me.Y)) / vg;
            return Math.Max(stop, toEnd);
        }

        /// <summary>
        /// The door for ways (docs/PLAN-ways.md): the way the game planned for a party in view that marches to this very point (within 5 of its end); else the way the
        /// game itself would plan (the proven copy of its way-finder, Ways; null when it finds none); else, until that copy is proven, the straight line.
        /// </summary>
        private IList<float[]> WayFor(Common.ClockParty sp, float x, float y)
        {
            if (PlannedWayTo(sp, x, y)) return Forecast.WayOf(Lead(Party(sp.Id)));
            return Ways.Between(sp.X, sp.Y, x, y, out _);
        }

        /// <summary>A party in view marching to this very point (within 5 of its end): its way is the one the game planned for it (WayFor).</summary>
        private bool PlannedWayTo(Common.ClockParty sp, float x, float y) =>
            sp.InView && sp.Id != null && Party(sp.Id) is PartyRow e && Lead(e) is PartyRow lead && Forecast.Marching(lead) && (lead.Tx != 0 || lead.Ty != 0)
            && (lead.Tx - x) * (lead.Tx - x) + (lead.Ty - y) * (lead.Ty - y) <= 25f;

        /// <summary>
        /// Could the party reach a point within so many hours? Answered without marching when even its fastest pace on the straight line could not (most
        /// of a realm's enemies, for most questions), else by the clock.
        /// </summary>
        public bool CanReachWithin(Common.ClockParty sp, float x, float y, double hours, out Common.MarchTime m)
        {
            m = null;
            if (!MightReach(sp, x, y, hours)) return false;
            m = MarchTo(sp, x, y);
            return m.Reached && m.Hours <= hours;
        }

        /// <summary>Could it be there so soon even straight at its fastest pace? (CanReachWithin's first look, without finding a way.)</summary>
        public bool MightReach(Common.ClockParty sp, float x, float y, double hours)
        {
            if (hours < 0) return false;
            Common.PaceBasis basis = Common.MarchClock.BasisAt(sp, Hours);
            if (basis == Common.PaceBasis.Forgotten) return false;
            double head = sp.InView ? 0 : Math.Max(0, Hours - sp.SeenHours);
            if (!double.IsNaN(sp.FreeAt) && sp.FreeAt > Hours) head = -(sp.FreeAt - Hours);
            double d = Math.Sqrt((sp.X - x) * (sp.X - x) + (sp.Y - y) * (sp.Y - y));
            return !(d / Math.Max(0.05, Common.MarchClock.FastestUnits(sp, basis)) - head > hours + 0.01);
        }

        /// <summary>The road's length against the straight line, for a march too far to find its way every hour (ReachFar).</summary>
        public const double FarRoadFactor = 1.3;

        /// <summary>
        /// Could the party reach a point within so many hours, and when (Nov 30, for a storm run up to 30 days): within 5 days by the march clock (CanReachWithin);
        /// farther, by the straight line at its fastest pace and FarRoadFactor, without finding its way (m null), so a long storm does not cost a way for every
        /// enemy in view every hour. The estimate errs early, the safe side for the storm guard.
        /// </summary>
        public bool ReachFar(Common.ClockParty sp, float x, float y, double hours, out double at, out Common.MarchTime m)
        {
            at = double.NaN;
            if (hours <= Common.GameBattle.BattleHorizon + 0.01)
            {
                if (!CanReachWithin(sp, x, y, hours, out m)) return false;
                at = m.Hours;
                return true;
            }
            if (CanReachWithin(sp, x, y, Common.GameBattle.BattleHorizon, out m)) { at = m.Hours; return true; }
            if (m != null)
            {
                // marched by the clock but slower than 5 days, or with no way: its own hours stand
                if (!m.Reached || m.Hours > hours + 0.01) return false;
                at = m.Hours;
                return true;
            }
            Common.PaceBasis basis = Common.MarchClock.BasisAt(sp, Hours);
            if (basis == Common.PaceBasis.Forgotten) return false;
            double head = sp.InView ? 0 : Math.Max(0, Hours - sp.SeenHours);
            if (!double.IsNaN(sp.FreeAt) && sp.FreeAt > Hours) head = -(sp.FreeAt - Hours);
            double d = Math.Sqrt((sp.X - x) * (sp.X - x) + (sp.Y - y) * (sp.Y - y));
            double est = d * FarRoadFactor / Math.Max(0.05, Common.MarchClock.FastestUnits(sp, basis)) - head;
            if (est > hours + 0.01) return false;
            at = Math.Max(Common.GameBattle.BattleHorizon, est);
            return true;
        }

        /// <summary>
        /// Who could join a fight at a point (0.12.3: the agent decides which lords count, by an hours window, so a fight
        /// of 20 hours counts those who could get there within them): every hostile lord and army in view that could reach the
        /// point within so many hours at its own pace, nearest in hours first. Bandits are not counted: they do not join lords'
        /// battles.
        /// </summary>
        public List<PartyRow> Joiners(float x, float y, double hours)
        {
            if (hours <= 0) return new List<PartyRow>();
            var found = new List<KeyValuePair<PartyRow, double>>();
            foreach (PartyRow e in _enemies)
                if (CanReachWithin(SeenOf(e), x, y, hours, out Common.MarchTime m)) found.Add(new KeyValuePair<PartyRow, double>(e, m.Hours));
            return found.OrderBy(kv => kv.Value).Select(kv => kv.Key).ToList();
        }

        /// <summary>
        /// Bands of one bandit kind in view that could reach a point within so many hours, nearest first (0.13.16). Bandits join no lord's
        /// fight, but they do join one their own kind is fighting: Osven (139 men) was beating a band of Mirkwood Stalkers (118) on Winter 2
        /// when five more bands came in, 577 men by noon, and took him.
        /// </summary>
        public List<PartyRow> BandsOf(string faction, float x, float y, double hours)
        {
            if (hours <= 0 || faction == null) return new List<PartyRow>();
            return _bandits.Where(b => b.Faction == faction && HoursTo(b, x, y) <= hours).OrderBy(b => HoursTo(b, x, y)).ToList();
        }

        /// <summary>
        /// The force an enemy party would be fought with (0.12.3): itself and every other hostile lord and army in view that could
        /// reach where it stands within joinHours. Alenon struck Narsha (strength 1,751 against his 8,505) because she was the
        /// weakest lord near Torech Emel; a dozen lords marching to join Thrurg, about 17,000 together, were a few hours from her.
        /// </summary>
        public List<PartyRow> Company(string id, double joinHours)
        {
            var list = new List<PartyRow>();
            PartyRow e = Lead(Party(id));
            if (e == null || !Visible(e)) return list;
            list.Add(e);
            foreach (PartyRow m in Joiners(e.X, e.Y, joinHours)) if (m.Id != e.Id) list.Add(m);
            return list;
        }

        public double CompanyStrength(string id, double joinHours) => Company(id, joinHours).Sum(StrengthOf);

        /// <summary>
        /// Our side of a fight (0.12.4, run 20261025-1831-C2: Imák was going back and forth because he was scared of Khamûl's
        /// force, even though our lords' combined force was enough to take him; the strength calculator was not taking into
        /// account the strength of the other lords around him): five lords besieged Torech Emel, each under his own order, and
        /// each weighed Khamûl's relief (4,155) against himself alone (559 to 1,199). Counted with a lord, of the realm's lords and
        /// its allies' in view, out in the field: every one camped in the siege he is in or making for (besieging), wherever; and,
        /// within joinHours of the fight at their own pace, those marching to join him or his army, and those bound for the same
        /// place or target (objectives): besieging it, defending it, or holding one of the agent's orders aimed at it. Not every lord
        /// near him: a lord holding one of the agent's orders has the game's own choices switched off, so he joins no fight by himself.
        /// </summary>
        public List<PartyRow> Friends(PartyRow me, float x, float y, double joinHours, string besieging, ICollection<string> objectives, bool asOutside = false)
        {
            var list = new List<PartyRow>();
            // 0.25.5 (Nov 27, run 20261127-0430-C1): a lord holding a guard or harass order inside a castle or town counts the lords inside the same holding who hold a
            // guard or harass order (a group that went in together). Lords inside a holding counted for nobody, so a guard group of four, which went in when the threat
            // passed 1.2 times the four, could come out only once it fell below 72% of one of them: guards sat inside for weeks (125 stays of 5 days or more, the longest 50)
            // Dec 7 (KNOWN-FAULTS 1): asOutside counts his side as it would be out in the field (the come-out check, Runner's strength_out), never the lords inside
            bool inMates = !asOutside && me != null && me.InSettlement != null && Runner.GuardOrHarass(Runner.ForParty(me.Id));
            // Dec 7 (KNOWN-FAULTS 1, Gwígar, run 20261205-1200-C2: guards came out one by one, each counted alone outside, and went back within an hour or two): at his own
            // place, the guards and harassers who came out of the same castle or town with him (within an hour of him, neither sheltering since; Runner.OutWith) count while
            // they can reach him within joinHours, or are still leaving it
            string outOf = null;
            HashSet<string> outWith = me != null && (asOutside || me.InSettlement == null) && x == me.X && y == me.Y ? Runner.OutWith(me.Id, out outOf) : null;
            foreach (PartyRow r in S.Parties)
            {
                if (r.Kind != "lord" || r.Attached || (me != null && r.Id == me.Id) || !(Own(r) || (Ally(r.Faction) && Visible(r)))) continue;
                if (inMates && r.InSettlement == me.InSettlement && Runner.GuardOrHarass(Runner.ForParty(r.Id))) { list.Add(r); continue; }
                if (outWith != null && outWith.Contains(r.Id) && !r.InBattle
                    && (r.InSettlement == outOf || (r.InSettlement == null && joinHours > 0 && CanReachWithin(SeenOf(r), x, y, joinHours, out _)))) { list.Add(r); continue; }
                if (besieging != null && r.Besieging == besieging) { list.Add(r); continue; }
                // since 0.19 a lord camped in another siege counts only for a fight at that camp (within CampReach of the place's gate): besiegers make no quick
                // decisions and the relief rule never takes a lord from his camp, so he joins no fight in the field (harassers weighing a relief party some way off
                // their realm's camp counted the whole camp on their side)
                if (r.Besieging != null && !NearGate(x, y, r.Besieging, CampReach)) continue;
                // a lord marching with him (following him, by our order or the game's escort, or joining his army) counts in the field within
                // joinHours, and inside the very holding he is in, which he leaves with him (0.13.14, Oct 30: the logic for our orders
                // might still be discounting the strength of nearby lords/lords following other lords). Winter 1, 12:00: Alenon (1,137),
                // to guard Tinnulas, weighed 2,087 near it against himself alone (1,135) and sheltered in Gwígar; Oropherion (961) and Arien
                // (860), ordered to follow him, were inside Gwígar with him and not counted, 2,958 together. Tinnulas was looted by 163 men.
                if (me != null && MarchesWith(r, me))
                {
                    bool beside = r.InSettlement != null && r.InSettlement == me.InSettlement;
                    if (beside || (r.InSettlement == null && !(r.InBattle && HoursTo(r, x, y) > 1) && joinHours > 0 && CanReachWithin(SeenOf(r), x, y, joinHours, out _))) list.Add(r);
                    continue;
                }
                // 0.21.4: the straight line at his fastest pace first (CanReachWithin), the march clock only when that could bring him in time
                if (r.InSettlement != null || (r.InBattle && HoursTo(r, x, y) > 1) || joinHours <= 0 || !CanReachWithin(SeenOf(r), x, y, joinHours, out _)) continue;
                if (objectives == null || objectives.Count == 0) continue;
                // since 0.13.11 also a lord attacking the same target (Oct 29, when I was chasing Mauhur with 3,865 men: my realm's guards struck
                // beside me weighing only themselves)
                // since 0.19 the lord or party an order names itself counts too (the lord a reserve backs, the groupmate a harasser closes up with)
                bool bound = (r.Besieging != null && objectives.Contains(r.Besieging))
                             || objectives.Contains(r.Id)
                             || (r.Doing == "EngageParty" && r.TargetParty != null && objectives.Contains(r.TargetParty))
                             || ((r.Doing == "BesiegeSettlement" || r.Doing == "DefendSettlement") && r.TargetSettlement != null && objectives.Contains(r.TargetSettlement))
                             || (Runner.ForParty(r.Id) is ToolInstance ti && ((ti.Order.At != null && objectives.Contains(ti.Order.At)) || (ti.Order.Target != null && objectives.Contains(ti.Order.Target))));
                if (bound) list.Add(r);
            }
            return list;
        }

        /// <summary>How near a besieged place's gate a fight must be for the lords camped there to be in it (0.19): a relief striking the camp stands at it.</summary>
        public const double CampReach = 2.5;

        /// <summary>Is the point within r of the holding (its gate or its centre, whichever is nearer)?</summary>
        private bool NearGate(float x, float y, string holding, double r)
        {
            SettlementRow h = Holding(holding);
            if (h == null) return false;
            double c = Math.Sqrt((h.X - x) * (h.X - x) + (h.Y - y) * (h.Y - y));
            double g = h.Gx != 0 || h.Gy != 0 ? Math.Sqrt((h.Gx - x) * (h.Gx - x) + (h.Gy - y) * (h.Gy - y)) : c;
            return Math.Min(c, g) <= r;
        }

        /// <summary>Does r march with me (0.13.14): joining my army, escorting me in the game, or holding our order to follow me?</summary>
        public bool MarchesWith(PartyRow r, PartyRow me)
            => Views.JoiningHead(S, r)?.Id == me.Id
               || (Runner.ForParty(r.Id) is ToolInstance ti && string.Equals(ti.Order.Tool, "follow", StringComparison.OrdinalIgnoreCase) && ti.Order.Target == me.Id);

        /// <summary>
        /// The party the realm's ruler is attacking in person now, or null (0.13.11, Oct 29: I was chasing Mauhur, who had 700
        /// men, with my army of more than 4000, but allied lords around me were still not engaging him; they should be engaging him normally
        /// since they know I am around): the ruling clan's leader's own party, of this realm, set on attacking a party (EngageParty).
        /// </summary>
        public string RulerTarget()
        {
            string ruler = S.Clans?.FirstOrDefault(c => c.Ruler)?.Leader;
            if (ruler == null) return null;
            PartyRow r = S.Parties.FirstOrDefault(p => p.Kind == "lord" && p.Leader == ruler && Own(p) && !p.Attached);
            if (r == null || r.Doing != "EngageParty" || r.TargetParty == null) return null;
            PartyRow t = Party(r.TargetParty);
            return t != null && HostileFaction(t.Faction) ? t.Id : null;   // an enemy only
        }

        /// <summary>
        /// The ring of a battle the human player fights (0.17.3, Nov 8: battle times work differently when the player is fighting the battle; read in
        /// 1.4.8's DefaultEncounterModel.FindNonAttachedNpcPartiesWhoWillJoinPlayerEncounter): when one begins, the lords, patrols and bands within 3 of
        /// it join a side, those in armies come with their leader, and the clock stands still until it ends (3.75 while he is in a siege; a storm he
        /// leads or defends takes only the siege camp and those inside).
        /// </summary>
        public const double FieldRing = 3, SiegeRing = 3.75;

        /// <summary>
        /// That ring as it is now: the game's encounter joining radius, or while he is in a siege, at either side of the walls, one and a quarter times the radius in which defenders wait (Dec 25: until
        /// then every sum took 3, though the texts always told of 3.75).
        /// </summary>
        public double Ring
        {
            get
            {
                PartyRow p = S.HumanPlays && S.PlayerParty != null ? Party(S.PlayerParty) : null;
                if (p == null) return FieldRing;
                return p.Besieging != null || Lead(p)?.Besieging != null || Besieged(Holding(p.InSettlement)) ? SiegeRing : FieldRing;
            }
        }

        /// <summary>Is this the human player's own party, or an army he leads, or a lord marching in it (0.17.3)?</summary>
        public bool InPerson(string id)
        {
            string pp = S.HumanPlays ? S.PlayerParty : null;
            if (id == null || pp == null) return false;
            if (id == pp) return true;
            PartyRow r = Party(id);
            return r != null && (r.ArmyLeader == pp || Lead(r)?.Id == pp);
        }

        // ---------- the human player as an army that has retreated from him keeps away from him (Dec 30, contract retreat-rest) ----------

        private HashSet<string> _his, _hisSide;

        /// <summary>He himself: his own party, and every party of an army he rides in (battle-retreat.rest-whom). Empty when no human plays.</summary>
        private HashSet<string> His()
        {
            if (_his != null) return _his;
            _his = new HashSet<string>(StringComparer.Ordinal);
            string pp = S.HumanPlays ? S.PlayerParty : null;
            if (pp == null) return _his;
            _his.Add(pp);
            if (Party(pp)?.ArmyLeader is string army) foreach (PartyRow r in S.Parties) if (r.ArmyLeader == army) _his.Add(r.Id);
            return _his;
        }

        /// <summary>Is this party his own, or one of the army he rides in, where the realm sees him in it? Seeing the army alone isn't enough: whoever reads the answer would learn that he rides with it.</summary>
        public bool IsHis(string id) => id != null && His().Contains(id) && (id == S.PlayerParty || InView(S.PlayerParty));

        /// <summary>
        /// Whoever is attacked together with him: he himself (His), the whole camp at a place he besieges himself, one of his parties standing in it, and everybody on his side of a battle one of them is
        /// in. Worked out once for this hour's world, and only when an order rests.
        /// </summary>
        public HashSet<string> HisSide()
        {
            if (_hisSide != null) return _hisSide;
            HashSet<string> his = His(), side = new HashSet<string>(his, StringComparer.Ordinal), camps = new HashSet<string>(his.Select(id => Party(id)?.Besieging).Where(x => x != null), StringComparer.Ordinal);
            if (camps.Count > 0) foreach (PartyRow r in S.Parties) if (r.Besieging != null && camps.Contains(r.Besieging)) side.Add(r.Id);
            foreach (BattleRow b in S.Battles ?? new List<BattleRow>())
                foreach (BattleSideRow one in new[] { b.Attackers, b.Defenders })
                    if (one.Parties.Any(his.Contains)) side.UnionWith(one.Parties);
            return _hisSide = side;
        }

        /// <summary>Does he besiege this place himself?</summary>
        public bool HeBesieges(string place) => place != null && His().Any(id => Party(id)?.Besieging == place);

        /// <summary>Is he in this village, or so near to it that he would be drawn into a fight there?</summary>
        public bool HeIsAt(string place)
            => HeIsIn(place) || Holding(place) is SettlementRow s && His().Any(id => Party(id) is PartyRow h && Math.Sqrt((h.X - s.X) * (h.X - s.X) + (h.Y - s.Y) * (h.Y - s.Y)) <= RetreatRest.Near);

        /// <summary>Is he inside this place?</summary>
        public bool HeIsIn(string place) => place != null && His().Any(id => Party(id)?.InSettlement == place);

        /// <summary>Our side of a battle with the human player begun where this lord stands (0.17.3): he and the lords of ours and our allies' in view within the ring of him.</summary>
        public double RingSide(PartyRow me)
        {
            if (me == null) return 0;
            double sum = StrengthOf(me), ring = Ring;
            foreach (PartyRow r in S.Parties)
            {
                if (r.Kind != "lord" || r.Attached || r.Id == me.Id || r.InSettlement != null || r.InBattle || !(Own(r) || (Ally(r.Faction) && Visible(r)))) continue;
                double d = Distance(me.Id, r.Id);
                if (!double.IsNaN(d) && d <= ring) sum += StrengthOf(r);
            }
            return sum;
        }

        /// <summary>The human player's side of a battle with him begun now (0.17.3): his party (his army with it) and the enemy lords and bands in view within the ring of him.</summary>
        public double RingEnemy(string id)
        {
            PartyRow lead = Lead(Party(id));
            if (lead == null) return 0;
            double sum = StrengthOf(lead);
            foreach (PartyRow e in EnemiesNear(lead.Id, Ring))
                if (e.Id != lead.Id && !e.Attached) sum += StrengthOf(e);
            return sum;
        }

        /// <summary>A lord with our side of a fight: his own strength and every friend's (Friends) together.</summary>
        public double SideStrength(PartyRow me, float x, float y, double joinHours, string besieging, ICollection<string> objectives, List<PartyRow> with = null, bool asOutside = false)
        {
            double sum = StrengthOf(me);
            foreach (PartyRow f in Friends(me, x, y, joinHours, besieging, objectives, asOutside))
            {
                sum += StrengthOf(f);
                with?.Add(f);
            }
            return sum;
        }

        /// <summary>
        /// What threatens a lord where he stands (the safety rule): once anything hostile is within r of him, a fight may start
        /// where he is, so every hostile lord, army and band of bandits in view within r, and every hostile lord and army in view
        /// that could reach him within joinHours (Joiners), count together; spared parties (his own target) left out, though
        /// those who could join a fight with it count (0.12.2 counted a lord's host within 20; 0.12.3 counts anyone by the hours
        /// the order is given). Before 0.12.2 each was weighed alone, so a host split into a dozen parties was never a danger
        /// (Thalion and Girda in run 20261025-1524-C2, Alenon's army in 20261025-1609-C2).
        /// </summary>
        public List<PartyRow> DangerAround(string me, double r, double joinHours, Func<PartyRow, bool> spared)
        {
            var list = new List<PartyRow>();
            PartyRow lord = Party(me);
            if (lord == null) return list;
            // an enemy the realm's ruler is attacking in person with the stronger force is no danger to flee (0.13.11)
            HashSet<string> hunted = RulerHunts();
            bool Skip(PartyRow e) => e.Id == me || spared(e) || hunted.Contains(e.Id);
            // 0.25.5: the enemy lords' fight (those near and those who could join it) and the bandits' fight (BanditFight) never join: the worse stands
            List<PartyRow> lordsNear = EnemiesNear(me, r);
            var seen = new HashSet<string>();
            foreach (PartyRow e in lordsNear) if (!Skip(e) && seen.Add(e.Id)) list.Add(e);
            // those who could join a fight with any enemy lord near him count, a spared one's too (his own target: the army it marches to join is a danger)
            if (lordsNear.Any(e => e.Id != me))
                foreach (PartyRow m in Joiners(lord.X, lord.Y, joinHours))
                    if (!Skip(m) && seen.Add(m.Id)) list.Add(m);
            return WorseFight(list, BanditFight(BanditsNear(lord.X, lord.Y, r), lord.X, lord.Y, Skip));
        }

        /// <summary>
        /// What threatens a lord where he stands, by the march clock (0.21.0, the safety rule; docs/PLAN-ways.md): every hostile lord, army and band of
        /// bandits in view that could reach him within hours at its own pace (stretch by stretch for the ground and the hour), or stands within floor of him,
        /// and once any does, every hostile lord and army in view that could reach him within joinHours, together; spared parties left out. Before 0.21.0
        /// the reach was a radius made of his own pace (DangerAround), so a slow army near him counted and a fast band farther off did not.
        /// </summary>
        public List<PartyRow> DangerWithin(string me, double hours, double floor, double joinHours, Func<PartyRow, bool> spared)
        {
            var list = new List<PartyRow>();
            PartyRow lord = Party(me);
            if (lord == null) return list;
            bool Near(PartyRow e)
            {
                if (e.Id == me) return false;
                double d = Math.Sqrt((e.X - lord.X) * (e.X - lord.X) + (e.Y - lord.Y) * (e.Y - lord.Y));
                return d <= floor || (hours > 0 && CanReachWithin(SeenOf(e), lord.X, lord.Y, hours, out _));
            }
            double Sq(PartyRow e) => (e.X - lord.X) * (e.X - lord.X) + (e.Y - lord.Y) * (e.Y - lord.Y);
            HashSet<string> hunted = RulerHunts();
            bool Skip(PartyRow e) => e.Id == me || spared(e) || hunted.Contains(e.Id);
            // 0.25.5: the enemy lords' fight (those who could reach him and those who could join it) and the bandits' fight (BanditFight) never join: the worse stands
            var seen = new HashSet<string>();
            List<PartyRow> lordsNear = _enemies.Where(Near).OrderBy(Sq).ToList();
            foreach (PartyRow e in lordsNear)
                if (!Skip(e) && seen.Add(e.Id)) list.Add(e);
            // those who could join a fight with any enemy lord near him count; beside a spared one alone nobody does (Dec 25, orders.target-danger: they are that fight's own, weighed by his order)
            if (list.Count > 0)
                foreach (PartyRow m in Joiners(lord.X, lord.Y, joinHours))
                    if (!Skip(m) && seen.Add(m.Id)) list.Add(m);
            return WorseFight(list, BanditFight(_bandits.Where(Near).OrderBy(Sq).ToList(), lord.X, lord.Y, Skip));
        }

        /// <summary>
        /// The enemy the realm's ruler is attacking in person (RulerTarget) and every hostile lord and army that could join that fight within
        /// RulerHuntHours, when the ruler's force (his army, if he leads one) is the stronger; else none (0.13.11). Their threat is the ruler's fight:
        /// a guard nearby joins it rather than shelters or flees from it (Oct 29, when I was chasing Mauhur: my realm's guards turned back).
        /// </summary>
        public HashSet<string> RulerHunts() => _hunts ?? (_hunts = FindRulerHunts());

        // once per hour's world: the threat and danger counts ask for it many times an hour
        private HashSet<string> _hunts;

        private HashSet<string> FindRulerHunts()
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            string target = RulerTarget();
            if (target == null) return set;
            string ruler = S.Clans?.FirstOrDefault(c => c.Ruler)?.Leader;
            PartyRow rp = ruler == null ? null : S.Parties.FirstOrDefault(p => p.Kind == "lord" && p.Leader == ruler && Own(p) && !p.Attached);
            List<PartyRow> company = Company(target, RulerHuntHours);
            if (rp == null || company.Count == 0 || StrengthOf(rp) <= company.Sum(StrengthOf)) return set;
            foreach (PartyRow e in company) set.Add(e.Id);
            set.Add(target);
            return set;
        }

        /// <summary>The hours within which an enemy is counted as joining the ruler's fight (the default join_hours).</summary>
        public const double RulerHuntHours = 8;

        /// <summary>One enemy lord or army counted as coming to a place's relief.</summary>
        internal sealed class Comer
        {
            public string Id, Name, Doing;
            public double Strength, Distance, Road = double.NaN, SeenAgo;
            public bool Heading;
            /// <summary>Hours until it could get there by the march clock (0.21.0): along its planned way when it marches to the place, else the straight line with the ground read along it; +inf when it cannot.</summary>
            public double Eta = double.NaN;
            /// <summary>Its march by the clock: what the time rests on (seen now, seen earlier with the margin, or at the minimum).</summary>
            public Common.MarchTime March;
        }

        /// <summary>
        /// The enemy coming to a place's relief, as the realm can judge it: hostile lords and armies in view within r of it,
        /// or heading for it from anywhere (going to it, defending it, besieging it), and those seen so within the last three
        /// days, from where they were last seen, by the march clock (0.21.0). Each counted once, an army as a whole; nearest first. Lords are counted
        /// one by one, not only armies: the game sends a besieged holding's realm's lords to it one at a time (Oct 16,
        /// Hollin Gate: about 50 of Arnor's lords turned toward it within six hours of the siege, none in an army, so a
        /// relief alarm that waited for an army never rang). A party known gone is not counted.
        /// </summary>
        public List<Comer> ReliefComing(string place, double r)
        {
            var list = new List<Comer>();
            if (!Where(place, out float px, out float py)) return list;
            double Dist(float x, float y) => Math.Sqrt((x - px) * (x - px) + (y - py) * (y - py));
            // module 0.28.1 (Dec 5, run 20261130-0840-C2, day 200 at Caras Laerolin): a relief strikes a camp of ours where its lords stand, not at the walls. Sechen's
            // 26 lords came on from behind the camp, which stood 5.6 out from the gate across their way: they were 3 hours from the camp and 9.5 from the gate, so the
            // siege's lift bar (1 at 8 hours) never counted them, and the battle began, with the garrison sallying, the hour before it would have. So each comes in by
            // the earlier of its march to the gate and to the nearest lord of the camp.
            List<PartyRow> camp = CampLords(place);
            Common.MarchTime Sooner(Common.ClockParty sp, float fromX, float fromY, Common.MarchTime toPlace)
            {
                if (camp.Count == 0) return toPlace;
                PartyRow near = camp.OrderBy(c => (c.X - fromX) * (c.X - fromX) + (c.Y - fromY) * (c.Y - fromY)).First();
                Common.MarchTime toCamp = MarchTo(sp, near.X, near.Y);
                return toCamp.Reached && (!toPlace.Reached || toCamp.Hours < toPlace.Hours) ? toCamp : toPlace;
            }
            foreach (PartyRow e in _enemies)
            {
                if (e.InSettlement == place) continue;   // inside the place itself: part of its defence, which the storm test counts already
                double d = Dist(e.X, e.Y);
                bool heading = Views.Toward(e) == place;
                if (d > r && !heading) continue;
                var c = new Comer { Id = e.Id, Name = e.Name ?? e.Id, Doing = Views.Doing(S, e), Strength = StrengthOf(e), Distance = d, Heading = heading };
                // when it could get there (0.7.4: along its way only when that way ends at the place, since two lords walking to a waypoint 8.6 ahead were
                // counted "due in about 3 hours" at Hollin Gate, 96.5 away by road, and set off the withdrawal bar; 0.21.0: by the march clock, the ground and
                // the hour stretch by stretch)
                SettlementRow at = Holding(place);
                Common.ClockParty sp = SeenOf(e);
                c.March = Sooner(sp, e.X, e.Y, at != null ? MarchTo(sp, at) : MarchTo(sp, px, py));
                c.Eta = c.March.Reached ? c.March.Hours : double.PositiveInfinity;
                list.Add(c);
            }
            foreach (KeyValuePair<string, ViewParty> kv in _lastSeen)
            {
                ViewParty v = kv.Value;
                if (v.Relation != "enemy" || v.Kind != "lord" || InView(kv.Key) || Gone(kv.Key)) continue;
                PartyRow now = Party(kv.Key);
                if (now != null && now.Attached) continue;
                double d = Dist(v.X, v.Y);
                bool heading = v.Toward == place;
                if (d > r && !heading) continue;
                // seen earlier: from where it was then, at its pace then +10% (no slower than speed 2.8 after a day), the clock running since it was seen; not
                // counted after three days (0.21.0)
                SettlementRow at = Holding(place);
                Common.ClockParty sv = SeenOf(v, TrustLastPace);
                Common.MarchTime m = at != null ? MarchTo(sv, at) : MarchTo(sv, px, py);
                if (m.Basis == Common.PaceBasis.Forgotten) continue;
                m = Sooner(sv, v.X, v.Y, m);
                list.Add(new Comer { Id = kv.Key, Name = v.Name ?? kv.Key, Doing = v.Doing, Strength = v.Strength, Distance = d, Heading = heading, SeenAgo = Hours - v.SeenHours,
                                     March = m, Eta = m.Reached ? m.Hours : double.PositiveInfinity });
            }
            foreach (Comer c in list) c.Road = RoadDistance(c.Id, place);
            return list.OrderBy(c => double.IsNaN(c.Road) ? c.Distance : c.Road).ToList();
        }

        // ontology:begin safer-count
        /// <summary>The enemies within reach of a place or a party (Dec 30, orders.within-reach), and our side held against them (orders.reach-ours).</summary>
        public sealed class Reach
        {
            public int Lords, Men;
            public double Strength;
            /// <summary>The nearest in hours first; an army once.</summary>
            public readonly List<Comer> Who = new List<Comer>();
            public double Ours;
            /// <summary>Theirs as a share of ours (0 with nobody in reach; infinite with nobody of ours there).</summary>
            public double Share => Strength <= 0 ? 0 : Ours > 0 ? Strength / Ours : double.PositiveInfinity;
            /// <summary>The garrison, the militia and the lords inside a place we besiege, who are not among them.</summary>
            public double Defenders;
            public int DefenderMen;
        }

        private readonly Dictionary<string, Reach> _reach = new Dictionary<string, Reach>(StringComparer.Ordinal);

        public Reach WithinADay(PartyRow party, double hours = double.NaN) => WithinADay(party?.Id, hours);

        private Dictionary<string, int> _marching;

        /// <summary>How many lords a party in sight is: an army's leader with those who march with him. The game's own number of an army counts those it has called who aren't there yet as well, and each of them is counted where he is.</summary>
        private int LordsWith(PartyRow r)
        {
            if (_marching == null) _marching = S.Parties.Where(p => p.Attached && p.Kind == "lord" && p.ArmyLeader != null && p.ArmyLeader != p.Id).GroupBy(p => p.ArmyLeader).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
            return 1 + (_marching.TryGetValue(r.Id, out int with) ? with : 0);
        }

        /// <summary>
        /// Is a battle fought at the siege of a place: a storm or a sally, which name the place, or one outside the walls, which the game gives no place at all: there a lord who besieges it is
        /// among the fighters (at Nanduhirion the count of who could come fell to nobody the hour the relief struck).
        /// </summary>
        private bool FoughtAt(BattleRow b, SettlementRow at, float px, float py) => AtSiegeOf(S, b, at.Id) || (b != null && (b.X - px) * (b.X - px) + (b.Y - py) * (b.Y - py) <= Safer.There * Safer.There);

        internal static bool AtSiegeOf(Snapshot s, BattleRow b, string place)
            => b != null && place != null && (b.Settlement == place || b.Attackers.Parties.Concat(b.Defenders.Parties).Any(id => s.PartyById.TryGetValue(id, out PartyRow r) && r.Besieging == place));

        /// <summary>
        /// Everybody who could be at a place, or at a party, within so many hours (Safer.ReachHours when none are named): each at his own march by the clock, to the gate or to our nearest
        /// lord camped there, whichever is sooner, wherever he stands now; and those on their way there from farther off. ReliefComing sees only who is close by or heading there: at
        /// Nanduhirion 40 lords gathered 40 map units away for two weeks, and no limit ever counted one of them. One out of sight counts for Safer.SeenHours where he was last seen, as if he
        /// had stood still since: marched on at us he would have called off sieges that were won (Dale, Summer 1091). Once an hour for each question.
        /// </summary>
        public Reach WithinADay(string id, double hours = double.NaN)
        {
            if (double.IsNaN(hours)) hours = Safer.ReachHours;
            string key = (id ?? "") + "|" + hours.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (_reach.TryGetValue(key, out Reach kept)) return kept;
            var res = new Reach();
            _reach[key] = res;
            SettlementRow at = Holding(id);
            PartyRow who = at == null ? Party(id) : null;
            if (who != null) who = Lead(who) ?? who;
            if (at == null && who == null) return res;
            float px = at == null ? who.X : at.Gx != 0 || at.Gy != 0 ? at.Gx : at.X, py = at == null ? who.Y : at.Gx != 0 || at.Gy != 0 ? at.Gy : at.Y;
            // our lords there: those camped at it and those within Safer.There of it, for an enemy marches to them or to the gate, whichever is nearer
            List<PartyRow> camp = at == null ? new List<PartyRow>() : CampLords(at.Id);
            bool camped = camp.Any(Own);
            if (at != null)
                foreach (PartyRow r in S.Parties)
                    if (Own(r) && r.Kind == "lord" && !r.Attached && r.Besieging == null && r.InSettlement == null && (r.X - px) * (r.X - px) + (r.Y - py) * (r.Y - py) <= Safer.There * Safer.There) camp.Add(r);
            var ours = new HashSet<string>(camp.Where(Own).Select(r => r.Id), StringComparer.Ordinal);
            bool InTime(Common.ClockParty sp, float fromX, float fromY, bool heading, out double hrs)
            {
                hrs = double.PositiveInfinity;
                PartyRow near = camp.Count == 0 ? null : camp.OrderBy(c => (c.X - fromX) * (c.X - fromX) + (c.Y - fromY) * (c.Y - fromY)).First();
                if (heading || MightReach(sp, px, py, hours))
                {
                    Common.MarchTime m = at != null ? MarchTo(sp, at) : MarchTo(sp, px, py);
                    if (m.Reached) hrs = m.Hours;
                }
                if (near != null && (heading || MightReach(sp, near.X, near.Y, hours)))
                {
                    Common.MarchTime m = MarchTo(sp, near.X, near.Y);
                    if (m.Reached) hrs = Math.Min(hrs, m.Hours);
                }
                return heading || hrs <= hours + 0.01;   // who stands there already is there in no time at all
            }
            // the ways these marches ask for, side by side ahead of them: at a front a hundred enemies may stand within a day
            var ahead = new List<KeyValuePair<Common.ClockParty, float[]>>();
            void Ahead(Common.ClockParty sp, float fromX, float fromY)
            {
                if (MightReach(sp, px, py, hours)) ahead.Add(new KeyValuePair<Common.ClockParty, float[]>(sp, new[] { px, py }));
                PartyRow near = camp.Count == 0 ? null : camp.OrderBy(c => (c.X - fromX) * (c.X - fromX) + (c.Y - fromY) * (c.Y - fromY)).First();
                if (near != null && MightReach(sp, near.X, near.Y, hours)) ahead.Add(new KeyValuePair<Common.ClockParty, float[]>(sp, new[] { near.X, near.Y }));
            }
            foreach (PartyRow e in _enemies) if (e.Besieging == null) Ahead(SeenOf(e), e.X, e.Y);
            foreach (KeyValuePair<string, ViewParty> kv in SeenLately()) Ahead(Standing(kv.Value), kv.Value.X, kv.Value.Y);
            WarmWays(ahead);
            foreach (PartyRow e in _enemies)
            {
                if (at != null && e.InSettlement == at.Id && camped) continue;   // its defenders, named beside them
                bool here = at != null ? e.Besieging == at.Id : e.TargetParty == who.Id;
                if (e.Besieging != null && !here) continue;
                // who loots a village is in no fight he couldn't leave; every other battle elsewhere holds him
                bool fights = e.InBattle && BattleOf(e.Id) is BattleRow b && (at != null ? FoughtAt(b, at, px, py) : b.Attackers.Parties.Contains(who.Id) || b.Defenders.Parties.Contains(who.Id));
                if (e.InBattle && e.Raiding == null && !here && !fights) continue;
                bool heading = here || (at != null && (Views.Toward(e) == at.Id || (e.TargetParty != null && ours.Contains(e.TargetParty))));
                Common.ClockParty known = SeenOf(e);
                if (e.Raiding != null && !double.IsNaN(known.FreeAt)) known = new Common.ClockParty { Id = e.Id + "|loots", X = known.X, Y = known.Y, SeenHours = known.SeenHours, InView = true, Pace = known.Pace, AlonePace = known.AlonePace };   // he can leave his loot at any hour
                double hrs = 0;   // who fights at our camp, or with him, is there: the clock would let him start only once that battle is over
                if (!fights && !InTime(known, e.X, e.Y, heading, out hrs)) continue;
                heading |= fights;
                res.Who.Add(new Comer { Id = e.Id, Name = e.Name ?? e.Id, Doing = Views.Doing(S, e), Strength = StrengthOf(e), Eta = hrs, Heading = heading });
                res.Lords += LordsWith(e);
                res.Men += MenOf(e);
            }
            foreach (KeyValuePair<string, ViewParty> kv in SeenLately())
            {
                ViewParty v = kv.Value;
                bool heading = at != null && v.Toward == at.Id;
                // as those in sight (orders.reach-who): one last seen besieging or in a battle, one shut in by a siege, and one inside the place we besiege (its defenders) don't count
                if (v.Doing != null && (v.Doing.StartsWith("besieging ", StringComparison.Ordinal) || v.Doing.StartsWith("fighting", StringComparison.Ordinal))) continue;
                if (v.Shut) continue;
                if (v.Doing != null && v.Doing.StartsWith("inside ", StringComparison.Ordinal) && (Holding(v.Entrance) ?? S.Settlements.FirstOrDefault(h => v.Doing == "inside " + h.Name)) is SettlementRow place && ((place.Id == at?.Id && camped) || Besieged(place))) continue;
                if (!InTime(Standing(v), v.X, v.Y, heading, out double hrs)) continue;
                res.Who.Add(new Comer { Id = kv.Key, Name = v.Name ?? kv.Key, Doing = v.Doing, Strength = v.Strength, Eta = hrs, Heading = heading, SeenAgo = Hours - v.SeenHours });
                res.Lords += v.Lords;
                res.Men += v.ArmyMen > 0 ? v.ArmyMen : v.Men;
            }
            res.Who.Sort((a, b) => a.Eta.CompareTo(b.Eta));
            res.Strength = res.Who.Sum(c => c.Strength);
            res.Ours = OursAt(at, who, px, py, hours);
            if (at != null && Siege(at.Id) is SiegeRow g && g.BesiegerFaction == Realm)
            {
                // the garrison, the militia and the lords inside: what the game's storm test counts, and no fewer than are there (it counts half with the human player inside)
                double inside = Math.Max(0, at.GarrisonStrength) + Math.Max(0, at.MilitiaStrength);
                int men = Math.Max(0, at.Garrison) + Math.Max(0, at.Militia);
                foreach (PartyRow r in S.Parties) if (r.InSettlement == at.Id && r.Kind == "lord" && !r.Attached && !Own(r)) { inside += StrengthOf(r); men += MenOf(r); }
                res.Defenders = Math.Max(g.Defenders, inside);
                res.DefenderMen = Math.Max(g.DefenderMen, men);
            }
            return res;
        }

        /// <summary>Our lords at a place (or with a lord of ours), and those whose order takes them there who could be there within the hours; an army once (orders.reach-ours).</summary>
        private double OursAt(SettlementRow at, PartyRow who, float px, float py, double hours)
        {
            HashSet<string> bound = Runner.BoundFor(this, at?.Id, who?.Id);
            var counted = new HashSet<string>(StringComparer.Ordinal);
            double sum = 0;
            foreach (PartyRow r in S.Parties)
            {
                if (!Own(r) || r.Kind != "lord" || r.Attached || !counted.Add(r.Id)) continue;
                bool there = r.Id == who?.Id || (at != null && (r.Besieging == at.Id || r.InSettlement == at.Id)) || (r.X - px) * (r.X - px) + (r.Y - py) * (r.Y - py) <= Safer.There * Safer.There;
                if (!there)
                {
                    if (!bound.Contains(r.Id) || r.InBattle || r.Besieging != null || (r.InSettlement != null && Besieged(Holding(r.InSettlement)))) continue;
                    if (!CanReachWithin(SeenOf(r), px, py, hours, out _)) continue;
                }
                sum += StrengthOf(r);
            }
            return sum;
        }

        /// <summary>The enemy lords and armies nobody of ours sees now: those seen within Safer.SeenHours, at war with us today, by the realm's memory and what the last load brought back (SightBook).</summary>
        internal IEnumerable<KeyValuePair<string, ViewParty>> OutOfSight()
        {
            bool Counts(KeyValuePair<string, ViewParty> kv) => kv.Value.Kind == "lord" && (kv.Value.Faction == null ? kv.Value.Relation == "enemy" : HostileFaction(kv.Value.Faction)) && !InView(kv.Key) && !Gone(kv.Key)
                                                              && Hours - kv.Value.SeenHours <= Safer.SeenHours + 1e-6;
            return _lastSeen.Where(Counts).Concat(SightBook.Of(Realm).Where(kv => !_lastSeen.ContainsKey(kv.Key) && Hours - kv.Value.SeenHours > 0.5 && Counts(kv)));
        }

        /// <summary>The enemy lords and armies in sight now, as they would be remembered from this hour (SightBook), those shut in by a siege too.</summary>
        internal IEnumerable<KeyValuePair<string, ViewParty>> InSightNow()
        {
            foreach (string id in _sees.Keys)
                if (S.PartyById.TryGetValue(id, out PartyRow r) && !r.Attached && r.Kind == "lord" && HostileFaction(r.Faction))
                    yield return new KeyValuePair<string, ViewParty>(id, new ViewParty
                    {
                        Id = id, Lord = r.Leader, Name = r.Name ?? id, Faction = r.Faction, Relation = "enemy", Kind = "lord", Doing = Views.Doing(S, r), Toward = Views.Toward(r), Entrance = r.InSettlement ?? r.Entrance,
                        Men = r.Men, ArmyMen = r.ArmyMen, ArmyParties = r.ArmyParties, Strength = r.ArmyStrength > 0 ? r.ArmyStrength : r.Strength, X = r.X, Y = r.Y, SeenHours = Hours, March = Forecast.PaceOf(S, r),
                        With = Views.With(S, r), Shut = Views.ShutIn(S, r)
                    });
        }

        private List<KeyValuePair<string, ViewParty>> _seenLately;

        /// <summary>
        /// The same as they count where they were last seen (orders.reach-seen), each lord once, and by what the realm has seen alone: one who marched in an army when that was last seen counts with it,
        /// not where he stood before; one seen since without it counts no longer with it. That lords out of sight have formed an army or left one is nothing the realm knows.
        /// </summary>
        private List<KeyValuePair<string, ViewParty>> SeenLately()
        {
            if (_seenLately != null) return _seenLately;
            Dictionary<string, ViewParty> all = OutOfSight().ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
            string ArmyInSight(string id) => Party(id) is PartyRow r && r.Attached && r.ArmyLeader != null && r.ArmyLeader != id && InView(r.ArmyLeader) ? r.ArmyLeader : null;
            var within = new HashSet<string>(all.Where(kv => kv.Value.With != null).SelectMany(kv => kv.Value.With.Where(id => !(all.TryGetValue(id, out ViewParty own) && own.SeenHours > kv.Value.SeenHours))), StringComparer.Ordinal);
            var list = new List<KeyValuePair<string, ViewParty>>();
            foreach (KeyValuePair<string, ViewParty> kv in all)
            {
                if (within.Contains(kv.Key) || ArmyInSight(kv.Key) != null) continue;
                ViewParty v = kv.Value;
                if (v.With != null)
                {
                    int men = 0;
                    var gone = new List<string>();
                    float strength = 0;
                    foreach (string id in v.With)
                    {
                        // one of its lords who is in sight now, by himself or in another army, or was seen by himself since
                        if (Party(id) is PartyRow r && (ArmyInSight(id) != null || (InView(id) && !r.Attached))) { men += r.Men; strength += r.Strength; gone.Add(id); }
                        else if (all.TryGetValue(id, out ViewParty own) && own.SeenHours > v.SeenHours) { men += own.Men; strength += own.With == null ? own.Strength : 0; gone.Add(id); }
                    }
                    if (gone.Count > 0) v = v.Without(gone, men, strength);
                }
                list.Add(new KeyValuePair<string, ViewParty>(kv.Key, v));
            }
            return _seenLately = list;
        }

        /// <summary>One out of sight as the clock knows him where he was then, as if he stood there still; under a name of his own, so that the clock keeps the two reckonings apart.</summary>
        private Common.ClockParty Standing(ViewParty v)
        {
            Common.ClockParty then = SeenOf(v);
            return new Common.ClockParty { Id = v.Id + "|stands", X = v.X, Y = v.Y, SeenHours = Hours, InView = true, Pace = then.Pace, AlonePace = then.AlonePace };
        }

        /// <summary>The nearest of them in words: how many, how strong, and the first of them with their hours and what they do.</summary>
        public string ReachText(string id, double hours, int most = 4)
        {
            Reach r = WithinADay(id, hours);
            string defend = r.Defenders > 0 ? "; its defenders, apart from them, have strength " + Text.N((int)Math.Round(r.Defenders)) + " (" + Text.N(r.DefenderMen) + " men)" : "";
            if (r.Who.Count == 0) return "nobody" + defend;
            return r.Lords + (r.Lords == 1 ? " enemy lord" : " enemy lords") + " with " + Text.N(r.Men) + " men, strength " + Text.N((int)Math.Round(r.Strength)) + ", the nearest " + string.Join("; ", r.Who.Take(most).Select(c =>
                       c.Name + " (strength " + Text.N((int)Math.Round(c.Strength)) + ", " + (double.IsInfinity(c.Eta) ? "on the way" : "about " + Forecast.HoursText(c.Eta) + " away") + ", " + Stands(c.Id) + (c.Doing ?? "doing unknown")
                       + (c.SeenAgo > 0 ? ", seen " + Math.Round(c.SeenAgo) + " hours ago" : "") + ")")) + defend;
        }

        /// <summary>Where a party stands, or was last seen, by the holding nearest to it ("3 from Dale, "); nothing for one inside a holding, which its doing names.</summary>
        private string Stands(string id)
        {
            float x, y;
            if (Party(id) is PartyRow r && Visible(r)) { r = Lead(r) ?? r; if (r.InSettlement != null) return ""; x = r.X; y = r.Y; }
            else if (_lastSeen.TryGetValue(id, out ViewParty v)) { x = v.X; y = v.Y; }
            else return "";
            SettlementRow near = Views.NearestSettlement(S, x, y, out float d);
            return near == null ? "" : (d < 1f ? "at " : Math.Round(d) + " from ") + (near.Name ?? near.Id) + ", ";
        }

        private List<Host> _hosts;

        /// <summary>The enemy hosts this realm sees (Dec 30, reports.host; Hosts.cs), the strongest first, all there are, near us or far. Once for this hour's view.</summary>
        public List<Host> Hosts() => _hosts ?? (_hosts = HostBook.Known(this, BannerlordAgents.Hosts.Find(this)));

        /// <summary>The strongest enemy host that could be at a place of ours (or at a lord of ours) within so many hours, at the pace of its strongest lord; null for none.</summary>
        public Host HostNear(string place, double hours) => Hosts().FirstOrDefault(h => h.CanBeAt(place, hours));

        /// <summary>
        /// The enemy lords a host is made of: in sight or seen within Safer.SeenHours, at war with us, an army once with all its lords. Those inside a castle or town count, also where a siege shuts
        /// them in, whom the rules for the field leave out of Enemies; those who besiege a place don't.
        /// </summary>
        internal List<HostLord> HostLords()
        {
            var list = new List<HostLord>();
            var armies = new Dictionary<string, HostLord>(StringComparer.Ordinal);
            foreach (string id in _sees.Keys)
            {
                if (!S.PartyById.TryGetValue(id, out PartyRow r) || r.Attached || r.Kind != "lord" || !HostileFaction(r.Faction) || r.Besieging != null) continue;
                var l = new HostLord { Faction = r.Faction, Doing = Views.Doing(S, r), Entrance = r.Entrance, Inside = r.InSettlement, Shut = r.InSettlement != null && Besieged(Holding(r.InSettlement)),
                                       X = r.X, Y = r.Y, Men = MenOf(r), Strength = StrengthOf(r), Clock = () => SeenOf(r) };
                l.Ids.Add(r.Id);
                if (r.ArmyParties > 1 || r.ArmyLeader == r.Id) { armies[r.Id] = l; l.Count = Math.Max(1, r.ArmyParties); }
                list.Add(l);
            }
            // the lords marching in those armies; one who has been called and isn't there yet has a line of his own above, and the game counts him in the army's number all the same
            if (armies.Count > 0)
                foreach (PartyRow r in S.Parties)
                {
                    if (r.ArmyLeader == null || r.ArmyLeader == r.Id || !armies.TryGetValue(r.ArmyLeader, out HostLord army)) continue;
                    if (r.Attached) army.Ids.Add(r.Id); else army.Count--;
                }
            foreach (HostLord army in armies.Values) army.Count = Math.Max(army.Ids.Count, army.Count);
            foreach (KeyValuePair<string, ViewParty> kv in SeenLately())
            {
                ViewParty v = kv.Value;
                if (v.Doing != null && v.Doing.StartsWith("besieging ", StringComparison.Ordinal)) continue;
                SettlementRow at = v.Doing != null && v.Doing.StartsWith("inside ", StringComparison.Ordinal) ? Holding(v.Entrance) : null;
                var l = new HostLord { Faction = v.Faction, Doing = v.Doing, Entrance = v.Entrance, Inside = at?.Id, Shut = at?.BesiegedBy == Realm, X = v.X, Y = v.Y,
                                       Men = v.ArmyMen > 0 ? v.ArmyMen : v.Men, Strength = v.Strength, Count = v.Lords, SeenAgo = Math.Max(0, Hours - v.SeenHours), Clock = () => Standing(v) };
                l.Ids.Add(kv.Key);
                if (v.With != null) l.Ids.AddRange(v.With);
                list.Add(l);
            }
            return list;
        }
        // ontology:end safer-count

        /// <summary>The coming relief in words, nearest first: "Daeron, strength 855, 3.5 (4.3 by road) away, defending Hollin Gate; ... and 12 more (strength 4,100)".</summary>
        public string ReliefText(string place, double r, int most = 6)
        {
            List<Comer> list = ReliefComing(place, r);
            if (list.Count == 0) return "none in sight";
            // KNOWN-FAULTS 31: the straight line to the point the road is measured to (a holding's gate)
            double Crow(Comer c) { double d = CrowDistance(c.Id, place); return double.IsNaN(d) ? c.Distance : d; }
            IEnumerable<string> lines = list.Take(most).Select(c => c.Name + ", strength " + Text.N((int)Math.Round(c.Strength)) + ", "
                + Roads.Both((float)Crow(c), (float)c.Road) + " away" + (double.IsNaN(c.Eta) ? "" : double.IsInfinity(c.Eta) ? " (more than 30 days off at its pace)" : " (could be there in about " + Forecast.HoursText(c.Eta) + ")") + ", " + (c.Doing ?? "doing what is not known")
                // 0.21.0: one seen earlier says what its time rests on (its pace then +10%, or no slower than speed 2.8 after a day)
                + (c.SeenAgo > 0 && c.March != null ? " (" + Common.MarchClock.Basis(c.March) + ")" : c.SeenAgo > 0 ? " (seen " + Math.Round(c.SeenAgo) + " hours ago)" : ""));
            string text = string.Join("; ", lines);
            if (list.Count > most)
                text += "; and " + (list.Count - most) + " more (strength " + Text.N((int)Math.Round(list.Skip(most).Sum(c => c.Strength))) + ")";
            return text;
        }

        /// <summary>The strength of the relief (ReliefComing) due within so many hours.</summary>
        public double ReliefWithin(string place, double hours, double r) => ReliefComing(place, r).Where(c => !double.IsNaN(c.Eta) && c.Eta <= hours).Sum(c => c.Strength);

        /// <summary>The siege of a place as the hourly copy has it (a siege the realm can know of: its own holding, or by its own or an ally's lords, or the camp in sight), or null.</summary>
        public SiegeRow Siege(string place)
        {
            SiegeRow g = S.Sieges?.FirstOrDefault(x => x.Settlement == place);
            if (g == null) return null;
            SettlementRow h = Holding(place);
            return h?.Faction == Realm || g.BesiegerFaction == Realm || Ally(g.BesiegerFaction) || Ally(h?.Faction) || InView(g.Besieger) ? g : null;
        }

        /// <summary>Hours until the camp besieging a place has its preparations done (0: done), by the rate the model in force builds them; NaN if no siege known.</summary>
        public double PrepHours(string place)
        {
            SiegeRow g = Siege(place);
            if (g == null) return double.NaN;
            return g.Prep >= 1 ? 0 : g.PrepRate > 0 ? (1 - g.Prep) / g.PrepRate : double.NaN;
        }

        /// <summary>That something holds the storm of the realm's own camp at a place, by the rule of the order that decides there, weighed this hour (Dec 30, besiege.held-said); null when nothing does.</summary>
        private string HeldStorm(string place)
            => Runner.StormRuleIn(this, place) is StormRule r && r.Hold ? "The camp doesn't storm now: " + Forecast.HoldText(r) + "." : null;

        /// <summary>"The camp may storm now." or "The camp's preparations are done in about 12 hours (Summer 19, 16:00); it cannot storm before.", and of a storm that is held, that it is.</summary>
        public string StormText(string place)
        {
            double h = PrepHours(place);
            if (double.IsNaN(h)) return "No siege of it is known.";
            string fight = CampBattleText(Siege(place), "it");
            if (fight != null) return fight;
            string held = HeldStorm(place);
            return h <= 0.05 ? held ?? "The camp may storm now." : "The camp's preparations are done in about " + Forecast.HoursText(h) + " (" + Text.When(Hours + h) + "); it cannot storm before." + (held != null ? " " + held : "");
        }

        public bool Besieged(SettlementRow h) => h != null && h.BesiegedBy != null;

        // ---------- would a place hold? ----------

        /// <summary>How far around a place the forces threatening it are counted, in map units.</summary>
        public const double HoldRadius = 20;

        /// <summary>
        /// The farthest a refuge may be, in hours of the lord's own march (0.21.6): a castle or town farther than a day away is no shelter from a danger counted in
        /// hours (danger_hours, 3 by default). Until then the rule took the nearest place that would hold however far it was (run 20261117-2055-A: 27 of 133
        /// sheltering lords sent over 100 map units, up to 302).
        /// </summary>
        public const double RefugeHours = 24;

        /// <summary>
        /// What a castle's or town's walls are worth to its defenders, by the game's own test for whether besiegers should
        /// assault (BesiegerCamp.StartingAssaultOnBesiegedSettlementIsLogical, 1.4.8): they assault only when stronger than
        /// the defenders times the settlement's advantage to the power 0.8, the advantage being (4 + wall level) over the
        /// worth of their engines. Taken here with a ram and two towers built, the usual siege: 2.4 for walls of level 1,
        /// 2.8 for level 2, 3.2 for level 3.
        /// </summary>
        public static double WallFactor(SettlementRow h) => Math.Pow((4.0 + Math.Max(1, h?.WallLevel ?? 1)) / 1.65, 0.8);

        /// <summary>
        /// The strength that would hold a castle or town: its garrison and militia (known for the realm's own places, and an
        /// ally's in sight), the realm's lords inside it (and allies' inside a place in sight), the realm's lords holding an
        /// order to defend or garrison it within HoldRadius of it (they shelter there too), and the given party.
        /// </summary>
        public double DefenceStrength(SettlementRow h, string withParty)
        {
            if (!IsFort(h)) return 0;
            bool known = SeesInside(h);
            double sum = known ? h.GarrisonStrength + h.MilitiaStrength : 0;
            var counted = new HashSet<string>();
            foreach (PartyRow r in S.Parties)
            {
                if (r.Kind != "lord" || r.Attached || r.InSettlement != h.Id) continue;
                if (r.Faction != Realm && !(known && Ally(r.Faction))) continue;
                sum += StrengthOf(r);
                counted.Add(r.Id);
            }
            foreach (ToolInstance t in Runner.All())
            {
                if (t.Order.At != h.Id || (t.Def.Name != "defend" && t.Def.Name != "garrison")) continue;
                PartyRow r = Party(t.Order.Party);
                if (r == null || r.Attached || counted.Contains(r.Id)) continue;
                double d = Distance(r.Id, h.Id);
                if (double.IsNaN(d) || d > HoldRadius) continue;
                sum += StrengthOf(r);
                counted.Add(r.Id);
            }
            PartyRow me = Party(withParty);
            if (me != null && !me.Attached && !counted.Contains(me.Id)) sum += StrengthOf(me);
            return sum;
        }

        /// <summary>Does the realm see who is inside this castle or town and holds it: its own always, another's only where its eyes reach?</summary>
        public bool SeesInside(SettlementRow h) => h != null && (h.Faction == Realm || (S.InspectedByWatched != null && Realm == S.Watched && S.InspectedByWatched.Contains(h.Id)));

        /// <summary>
        /// Would the defenders, with this party among them, hold the place against this much strength? (The game's assault test.) Never for a place whose defenders the realm can't see (Dec 25): it
        /// is no shelter to count on. That it isn't weak either, for a lord who is in it, is for the asker to say (would_hold, would_hold_within, would_hold_against).
        /// </summary>
        public bool Holds(SettlementRow h, string withParty, double opposing) => IsFort(h) && SeesInside(h) && DefenceStrength(h, withParty) * WallFactor(h) >= opposing;

        /// <summary>
        /// Would the castle or town, with this party inside, hold against this one enemy (Dec 25, my rule for a lord who leaves or gives a place up): his own army, or, once he lies in a siege of it,
        /// the whole camp; nobody who only stands near counts. Never no without knowing: not for a place whose defenders the realm can't see, nor for an enemy it knows no strength of.
        /// </summary>
        public bool HoldsAgainst(SettlementRow h, string enemy, string withParty)
        {
            if (!IsFort(h)) return false;
            PartyRow lead = Lead(Party(enemy));
            double? against = lead?.Besieging == h.Id ? SiegeStrength(h) ?? StrengthOf(lead) : KnownStrength(enemy);
            return against == null || !SeesInside(h) || Holds(h, withParty, against.Value);
        }

        /// <summary>
        /// Where a lord goes when it must shelter:
        /// - first the preferred place (the holding an order guards), then the realm's and its allies' castles and towns not
        ///   under siege, nearest first, but only those the lord has a way to over land within RefugeHours of his own march and
        ///   reaches before the danger (0.21.6); the preferred one may be under siege when there is no danger party (defend
        ///   reinforcing its own walls);
        /// - the first whose defenders, with this lord, would hold it against what threatens it (the danger, if there is
        ///   one, and every force near that place: ThreatStrength) is the shelter: the lord goes inside (holds = true);
        /// - if none would hold, the lord runs: with a danger party, toward the nearest of those places that takes it
        ///   farther from the danger, stopping outside (running = true); without one (an order sheltering from the forces
        ///   near its holding), into the nearest other castle or town not under siege.
        /// Null when there is nowhere to go.
        /// nearest (Dec 25, orders.shelter-where): when none would hold, the nearest place he reaches before the danger instead, to go into all the same.
        /// soonest (Dec 25, harass.shelters): tried in the order he reaches them at his own pace, not by the straight distance; except: never this one.
        /// </summary>
        public SettlementRow ChooseRefuge(string me, string preferred, double radius, PartyRow danger, out bool holds, out bool running, double groupStrength = -1, ICollection<string> group = null, bool nearest = false,
                                          bool soonest = false, string except = null)
        {
            holds = running = false;
            if (!Where(me, out float mx, out float my)) return null;
            // a danger counted as a group (0.12.2): its whole strength, and none of its parties counted again near the refuge
            double dangerStrength = groupStrength >= 0 ? groupStrength : danger != null ? StrengthOf(danger) : 0;
            ICollection<string> counted = group ?? (danger != null ? new HashSet<string> { danger.Id } : null);
            double DistTo(SettlementRow h, float x, float y) => Math.Sqrt((h.X - x) * (h.X - x) + (h.Y - y) * (h.Y - y));
            // reached before the danger: the lord's hours to it no more than any of the danger's parties' (0.12.4: only the strongest was weighed, and Zlatka,
            // Alvar and Haldir, sheltering from a group, were caught on the way by another part of it; 0.21.0: each by the march clock, the ground and the hour
            // stretch by stretch, where it was the speed number over the straight distance)
            PartyRow mine = Party(me);
            Common.ClockParty mySeen = mine != null ? SeenOf(mine) : null;
            List<PartyRow> members = (group ?? new List<string>()).Select(Party).Where(p => p != null).ToList();
            if (danger != null && !members.Contains(danger)) members.Add(danger);
            double Eta(Common.MarchTime m) => m != null && m.Reached ? m.Hours : double.PositiveInfinity;
            // 0.21.6: a place he has no way to over land (the game's own walking map: the far west beyond the sea, Orthanc's closed ring) is never one he reaches
            // first, and none farther than a day's march (RefugeHours). Until then "no way for him" against "no way for them" read as "he gets there first", and
            // lords near Imnagath were sent to shelter at Orthanc Gate and Blue Craig, 400 to 565 map units away (Nov 20, runs 20261120-0212-A to -1102-A).
            double fastest = mySeen != null ? Math.Max(0.05, Common.MarchClock.FastestUnits(mySeen, Common.MarchClock.BasisAt(mySeen, Hours))) : 0;
            bool Reachable(SettlementRow h)
            {
                if (DistTo(h, mx, my) < 2) return true;
                if (mySeen == null) return members.Count == 0;
                if (DistTo(h, mx, my) / fastest > RefugeHours + 0.01) return false;   // not within a day even straight at his fastest
                double myHours = Eta(MarchTo(mySeen, h));
                if (double.IsInfinity(myHours) || double.IsNaN(myHours) || myHours > RefugeHours) return false;
                return members.All(d => myHours <= Eta(MarchTo(SeenOf(d), h)));
            }
            List<SettlementRow> places = S.Settlements
                .Where(h => IsFort(h) && h.Id != except && (h.Faction == Realm || Ally(h.Faction)) && (!Besieged(h) || (h.Id == preferred && danger == null)))
                .OrderBy(h => h.Id == preferred ? -1 : DistTo(h, mx, my)).ToList();
            if (soonest && mySeen != null)
                places = places.Where(h => DistTo(h, mx, my) < 2 || DistTo(h, mx, my) / fastest <= RefugeHours + 0.01)
                               .OrderBy(h => DistTo(h, mx, my) < 2 ? 0 : Eta(MarchTo(mySeen, h))).ToList();
            foreach (SettlementRow h in places)
            {
                if (!Reachable(h)) continue;
                double opposing = dangerStrength + ThreatStrength(h.Id, radius, counted);
                if (Holds(h, me, opposing)) { holds = true; return h; }
            }
            if (nearest) return places.Where(h => !Besieged(h) && Reachable(h)).OrderBy(h => DistTo(h, mx, my)).FirstOrDefault();
            if (danger != null)
            {
                // run: toward the nearest place it reaches first that takes it farther from the danger, but never the place
                // the danger is besieging or marching on
                string marchedOn = danger.Besieging ?? (danger.Doing == "BesiegeSettlement" || danger.Doing == "AssaultSettlement" ? danger.TargetSettlement : null);
                double fromDanger = Math.Sqrt((mx - danger.X) * (mx - danger.X) + (my - danger.Y) * (my - danger.Y));
                SettlementRow away = places.Where(h => !Besieged(h) && h.Id != marchedOn && Reachable(h) && DistTo(h, danger.X, danger.Y) > fromDanger + 1)
                                           .OrderBy(h => DistTo(h, mx, my)).FirstOrDefault();
                if (away != null) running = true;
                return away;
            }
            return places.Where(h => h.Id != preferred && !Besieged(h)).OrderBy(h => DistTo(h, mx, my)).FirstOrDefault();
        }

        /// <summary>
        /// The besiegers' strength, if the realm can know it: always for its own holdings (their lords are told), else
        /// only for besiegers in view. Every lord camped there counts.
        /// </summary>
        public double? SiegeStrength(SettlementRow h)
        {
            if (!Besieged(h)) return null;
            bool ours = h.Faction == Realm;
            double sum = 0;
            bool any = false;
            foreach (PartyRow r in S.Parties)
            {
                if (r.Besieging != h.Id || r.Attached || r.Kind != "lord") continue;
                if (!ours && !Visible(r)) continue;
                sum += StrengthOf(r);
                any = true;
            }
            return any ? sum : (double?)null;
        }

        /// <summary>
        /// The defenders inside one of the realm's own castles or towns who can sally out: the garrison and the lords of the
        /// realm and its allies sheltering there. Militia never sally (the game's rule). Null for anyone else's holding.
        /// </summary>
        public double? InsideStrength(SettlementRow h, string except = null)
        {
            if (h == null || h.Faction != Realm || !IsFort(h)) return null;
            double sum = h.GarrisonStrength;
            foreach (PartyRow r in S.Parties)
                if (r.InSettlement == h.Id && r.Kind == "lord" && !r.Attached && r.Id != except && (r.Faction == Realm || Ally(r.Faction))) sum += StrengthOf(r);
            return sum;
        }

        /// <summary>
        /// What a relief force of this strength would fight the besiegers of one of the realm's holdings with. The game's
        /// rule (SallyOutsCampaignBehavior, 1.4.8): once a relief force attacks the besiegers, the garrison and the lords
        /// inside join the battle when they and their own realm's forces there are more than 1.5 times the enemy's strength
        /// there; it checks again every hour of the battle. So: the relief's strength plus theirs when that holds, else the
        /// relief's alone.
        /// </summary>
        public double ReliefStrength(SettlementRow h, double relief, string reliefParty = null)
        {
            double? inside = InsideStrength(h, reliefParty);
            double? siege = SiegeStrength(h);
            if (inside == null || siege == null || inside.Value <= 0) return relief;
            return relief + inside.Value > SallyRatio * siege.Value ? relief + inside.Value : relief;
        }

        /// <summary>The game's bar for the defenders to sally out beside a relief force (SallyOutPowerRatioForHelpingReliefForce).</summary>
        public const double SallyRatio = 1.5;

        /// <summary>
        /// Module 0.24.3: the lords of the realm and its allies camped in a siege of the place now (not those still on their way): what a sally from the walls or a
        /// relief's attack comes against. 0 when none is camped there.
        /// </summary>
        public double CampStrength(string place)
        {
            double sum = 0;
            foreach (PartyRow r in CampLords(place)) sum += StrengthOf(r);
            return sum;
        }

        /// <summary>The lords of the realm and its allies camped in a siege of the place now (CampStrength's lords; module 0.28.1, where a relief meets the camp).</summary>
        public List<PartyRow> CampLords(string place)
        {
            var list = new List<PartyRow>();
            if (place == null) return list;
            foreach (PartyRow r in S.Parties)
                if (r.Kind == "lord" && !r.Attached && r.Besieging == place && (Own(r) || (Ally(r.Faction) && Visible(r)))) list.Add(r);
            return list;
        }

        /// <summary>
        /// Module 0.24.3: who could come out against a camp of ours at an enemy castle or town: its garrison as the realm sees it and the enemy lords the realm
        /// sees inside it (militia never sally). The game sends them out beside a relief once they and it are more than SallyRatio times the camp, and without
        /// one once they and the enemy lords near the camp are more than twice it (SallyOutsCampaignBehavior).
        /// </summary>
        public double SallyStrength(SettlementRow h)
        {
            if (h == null || !IsFort(h) || h.Faction == Realm || Ally(h.Faction)) return 0;
            double sum = Math.Max(0, h.GarrisonStrength);
            foreach (PartyRow r in S.Parties)
                if (r.InSettlement == h.Id && r.Kind == "lord" && !r.Attached && HostileFaction(r.Faction) && Visible(r)) sum += StrengthOf(r);
            return sum;
        }

        /// <summary>Nearest castle or town of the realm or an ally, not under siege, to a place.</summary>
        public SettlementRow NearestFort(string from, Func<SettlementRow, bool> extra = null)
        {
            if (!Where(from, out float px, out float py)) return null;
            SettlementRow best = null;
            double bd = double.MaxValue;
            foreach (SettlementRow h in S.Settlements)
            {
                if (!IsFort(h) || Besieged(h) || (h.Faction != Realm && !Ally(h.Faction))) continue;
                if (extra != null && !extra(h)) continue;
                double d = (h.X - px) * (h.X - px) + (h.Y - py) * (h.Y - py);
                if (d < bd) { bd = d; best = h; }
            }
            return best;
        }

        /// <summary>
        /// Nearest castle or town of the realm or an ally, not under siege, to a party, other than the given holding: a
        /// refuge outside the place the enemy is coming for, so a lord sheltering there cannot be trapped and taken with it.
        /// </summary>
        public SettlementRow OtherFort(string except, string from)
        {
            if (!Where(from, out float px, out float py)) return null;
            SettlementRow best = null;
            double bd = double.MaxValue;
            foreach (SettlementRow h in S.Settlements)
            {
                if (!IsFort(h) || Besieged(h) || h.Id == except || (h.Faction != Realm && !Ally(h.Faction))) continue;
                double d = (h.X - px) * (h.X - px) + (h.Y - py) * (h.Y - py);
                if (d < bd) { bd = d; best = h; }
            }
            return best;
        }

        /// <summary>Nearest town or village of the realm or an ally where food can be had: not besieged, raided or looted.</summary>
        public SettlementRow NearestSupply(string from)
        {
            if (!Where(from, out float px, out float py)) return null;
            SettlementRow best = null;
            double bd = double.MaxValue;
            foreach (SettlementRow h in S.Settlements)
            {
                if ((h.Kind != "town" && h.Kind != "village") || Besieged(h) || (h.Faction != Realm && !Ally(h.Faction))) continue;
                if (h.Kind == "village" && h.VillageState != null && h.VillageState != "Normal") continue;
                double d = (h.X - px) * (h.X - px) + (h.Y - py) * (h.Y - py);
                if (d < bd) { bd = d; best = h; }
            }
            return best;
        }

        /// <summary>
        /// A market a lord may buy food at now (0.25.0, item 1, as the supply order's own buying chooses one): a town not under siege, or a village not raided or
        /// looted, of a realm not at war with this one, whose market has food for sale.
        /// </summary>
        public bool IsMarket(SettlementRow h)
        {
            if (h == null || h.MarketFood <= 0 || HostileFaction(h.Faction)) return false;
            if (h.Kind == "town") return !Besieged(h);
            return h.Kind == "village" && (h.VillageState == null || h.VillageState == "Normal");
        }

        /// <summary>How many markets nearest in a straight line the food rules time by road at most (0.25.0): a road is never shorter than the straight line, so the rest rarely matter.</summary>
        public const int MarketsTimed = 12;

        /// <summary>
        /// The market a lord rides to for food (0.25.0, item 1, run 20261125-2341-C2: 243 trips to the nearest town or village in a straight line bought nothing; Angloss,
        /// picked 78 times, had none for sale or no road): of the markets (IsMarket) not in skip, the one he reaches soonest by the march clock along the game's own
        /// ways, skipping any he has no way to. hours: his march there (NaN with none). Only the MarketsTimed nearest in a straight line are timed, nearest first,
        /// stopping once even his fastest pace on the straight line could not beat the best found.
        /// </summary>
        public SettlementRow FoodMarket(PartyRow me, ICollection<string> skip, out double hours)
        {
            hours = double.NaN;
            if (me == null) return null;
            var near = new List<KeyValuePair<SettlementRow, double>>();
            foreach (SettlementRow h in S.Settlements)
            {
                if (!IsMarket(h) || (skip != null && skip.Contains(h.Id))) continue;
                float gx = h.Gx != 0 || h.Gy != 0 ? h.Gx : h.X, gy = h.Gx != 0 || h.Gy != 0 ? h.Gy : h.Y;
                near.Add(new KeyValuePair<SettlementRow, double>(h, Math.Sqrt((me.X - gx) * (me.X - gx) + (me.Y - gy) * (me.Y - gy))));
            }
            if (near.Count == 0) return null;
            near.Sort((a, b) => a.Value.CompareTo(b.Value));
            Common.ClockParty sp = SeenOf(me);
            double fast = Math.Max(0.05, Common.MarchClock.FastestUnits(sp, Common.MarchClock.BasisAt(sp, Hours)));
            SettlementRow best = null;
            double bestHours = double.PositiveInfinity;
            for (int i = 0; i < near.Count && i < MarketsTimed; i++)
            {
                if (near[i].Value / fast > bestHours) break;
                Common.MarchTime m = MarchTo(sp, near[i].Key);
                if (m == null || !m.Reached || double.IsNaN(m.Hours)) continue;
                if (m.Hours < bestHours) { bestHours = m.Hours; best = near[i].Key; }
            }
            if (best != null) hours = bestHours;
            return best;
        }

        /// <summary>
        /// The food a holding of the realm still needs to last days of siege at what it eats under siege, within its stores (0.25.0, item 20, the supply order's own
        /// reckoning); 0 for a village or another realm's.
        /// </summary>
        public static double FoodNeedOf(SettlementRow h, double days)
        {
            if (h == null || h.Food < 0 || !(h.FoodPerDay > 0)) return 0;
            return Math.Max(0, Math.Min(h.FoodCap, days * h.FoodPerDay) - h.Food);
        }

        /// <summary>
        /// The best market for a lord carrying food to a holding of the realm (0.25.0, item 20, run 20261125-2341-C2: Fanuidhol got 212 deliveries of a median 5 food
        /// from the market costing the least detour that had any food at all): the food each market can sell, up to what the holding still needs beyond the food the
        /// lord can spare (all he carries past keepDays of his own eating), for each extra hour the trip costs over riding straight there; a market that could add
        /// less than a day of the holding's eating is skipped. gainDays: the days of the holding's eating the trip would add, his spare food and the market's
        /// together (his spare food alone when no market is chosen). Null when no market is worth the ride (or none is needed).
        /// </summary>
        public SettlementRow FeedMarket(PartyRow me, SettlementRow h, double days, double keepDays, out double gainDays)
        {
            gainDays = 0;
            if (me == null || h == null || !(h.FoodPerDay > 0)) return null;
            double need = FoodNeedOf(h, days);
            double spare = me.FoodItems >= 0 ? Math.Max(0, me.FoodItems - Math.Ceiling(keepDays * Math.Max(0, me.FoodEats))) : 0;
            if (spare >= need) { gainDays = need / h.FoodPerDay; return null; }
            double want = need - spare, pace = Math.Max(0.05, PerHour(me));
            double direct = HoursFor(me, h.Id);
            if (double.IsNaN(direct)) direct = Math.Sqrt((me.X - h.X) * (me.X - h.X) + (me.Y - h.Y) * (me.Y - h.Y)) / pace;
            var near = new List<KeyValuePair<SettlementRow, double>>();
            foreach (SettlementRow m in S.Settlements)
            {
                if (m == h || !IsMarket(m) || Math.Min(m.MarketFood, want) < h.FoodPerDay) continue;
                near.Add(new KeyValuePair<SettlementRow, double>(m, Math.Sqrt((me.X - m.X) * (me.X - m.X) + (me.Y - m.Y) * (me.Y - m.Y))));
            }
            near.Sort((a, b) => a.Value.CompareTo(b.Value));
            SettlementRow best = null;
            double bestScore = 0, bestGain = 0;
            for (int i = 0; i < near.Count && i < MarketsTimed; i++)
            {
                SettlementRow m = near[i].Key;
                double there = HoursFor(me, m.Id);
                if (double.IsNaN(there)) continue;   // no way to it
                double onward = Math.Sqrt((m.X - h.X) * (m.X - h.X) + (m.Y - h.Y) * (m.Y - h.Y)) / pace;
                double gain = Math.Min(m.MarketFood, want), extra = Math.Max(1, there + onward - direct);
                double score = gain / extra;
                if (score > bestScore) { bestScore = score; best = m; bestGain = gain; }
            }
            gainDays = (spare + bestGain) / h.FoodPerDay;
            return best;
        }

        /// <summary>Bands of bandits in view within r of a place, nearest first (0.13: a tool can strike small bands and leave armies alone).</summary>
        public List<PartyRow> BanditsNear(string place, double r)
        {
            var list = new List<PartyRow>();
            if (!Where(place, out float px, out float py)) return list;
            foreach (PartyRow b in _bandits)
                if (Math.Sqrt((b.X - px) * (b.X - px) + (b.Y - py) * (b.Y - py)) <= r) list.Add(b);
            return list.OrderBy(b => (b.X - px) * (b.X - px) + (b.Y - py) * (b.Y - py)).ToList();
        }

        /// <summary>The nearest town of the realm (and of an ally's, when allies) not under siege, to a party or place (0.13: where loot sells).</summary>
        public SettlementRow NearestTown(string from, bool allies)
        {
            if (!Where(from, out float px, out float py)) return null;
            SettlementRow best = null;
            double bd = double.MaxValue;
            foreach (SettlementRow h in S.Settlements)
            {
                if (h.Kind != "town" || Besieged(h) || (h.Faction != Realm && !(allies && Ally(h.Faction)))) continue;
                double d = (h.X - px) * (h.X - px) + (h.Y - py) * (h.Y - py);
                if (d < bd) { bd = d; best = h; }
            }
            return best;
        }

        /// <summary>Nearest enemy village within r of a place that still has something to take.</summary>
        public SettlementRow NextVillage(string place, double r)
        {
            if (!Where(place, out float px, out float py)) return null;
            SettlementRow best = null;
            double bd = double.MaxValue;
            foreach (SettlementRow h in S.Settlements)
            {
                if (h.Kind != "village" || !HostileFaction(h.Faction)) continue;
                if (h.VillageState != null && h.VillageState != "Normal") continue;
                double d = Math.Sqrt((h.X - px) * (h.X - px) + (h.Y - py) * (h.Y - py));
                if (d <= r && d < bd) { bd = d; best = h; }
            }
            return best;
        }

        // ---------- the battle facts (0.19) ----------

        /// <summary>A party the realm can see now (its own, or another in view; a lord marching in an army is seen with his army), else null.</summary>
        private PartyRow Seen(string id)
        {
            PartyRow r = Party(id);
            return r != null && (Visible(r) || Visible(Lead(r))) ? r : null;
        }

        /// <summary>Is the party (or the army it marches in) in a fight now? Null when the realm cannot see it.</summary>
        public bool? InBattleOf(string id)
        {
            PartyRow r = Seen(id);
            if (r == null) return null;
            return r.InBattle || (Lead(r)?.InBattle ?? false);
        }

        /// <summary>The battle (the hourly copy's) a party seen now is in, itself or with the army it marches in; null when none.</summary>
        public BattleRow BattleOf(string id)
        {
            PartyRow r = Seen(id);
            if (r == null || S.Battles == null || InBattleOf(id) != true) return null;
            PartyRow lead = Lead(r);
            foreach (BattleRow b in S.Battles)
                if (SideIn(b, r.Id) != null || (lead != null && SideIn(b, lead.Id) != null)) return b;
            return null;
        }

        /// <summary>A party's side in a battle: true the attackers, false the defenders, null when it is not in it.</summary>
        public static bool? SideIn(BattleRow b, string id)
            => id == null || b == null ? (bool?)null : b.Attackers.Parties.Contains(id) ? true : b.Defenders.Parties.Contains(id) ? false : (bool?)null;

        /// <summary>
        /// The other side's leader in the fight a party seen now is in: its leading party, else its strongest lord, else its strongest party (a village leads a
        /// raid's defenders, and lords who strike the raiders join them), else the holding; for a storm's defenders or a sally from them, the holding itself;
        /// null when the party is in no fight.
        /// </summary>
        public string BattleFoeOf(string id)
        {
            BattleRow b = BattleOf(id);
            if (b == null) return null;
            PartyRow r = Party(id), lead = Lead(r);
            bool? att = SideIn(b, r.Id) ?? SideIn(b, lead?.Id);
            if (att == null) return null;
            BattleSideRow other = att.Value ? b.Defenders : b.Attackers;
            // behind walls (a storm's defenders, a sally from them): the holding itself, which no field attack reaches
            if (other.SettlementLed && (b.Kind == "siege" || b.Kind == "sally")) return b.Settlement ?? other.Leader;
            List<PartyRow> rows = other.Parties.Select(Party).Where(p => p != null).ToList();
            if (other.Leader != null && rows.Any(p => p.Id == other.Leader)) return other.Leader;
            PartyRow best = rows.Where(p => p.Kind == "lord").OrderByDescending(p => p.Strength).FirstOrDefault() ?? rows.OrderByDescending(p => p.Strength).FirstOrDefault();
            return best?.Id ?? b.Settlement ?? other.Leader;
        }

        /// <summary>Map units an hour over a day, night counted, by the game's marching rules: a party seen now (its army's, in one), else an enemy as last seen; null when never seen.</summary>
        public double? PaceOf(string id)
        {
            PartyRow r = Party(id), lead = Lead(r);
            if (r != null && (Visible(r) || Visible(lead))) return PerHour(lead ?? r);
            ViewParty v = null;
            if ((lead != null && _lastSeen.TryGetValue(lead.Id, out v)) || (id != null && _lastSeen.TryGetValue(id, out v)))
                return v.March != null ? Common.GamePace.DayAverage(v.March) : (double?)null;
            return null;
        }

        /// <summary>For a lord seen now marching to join an army (called into it, not yet with it), that army's leader when the realm sees him too; else null.</summary>
        public string JoinsArmy(string id)
        {
            PartyRow r = Seen(id);
            if (r == null) return null;
            PartyRow head = Lead(Views.JoiningHead(S, r));
            return head != null && head.ArmyLeader == head.Id && Visible(head) ? head.Id : null;
        }

        /// <summary>Hours left of a party's slowdown after a battle (0 when it is not slowed); null when the realm cannot see it.</summary>
        public double? DisorganizedOf(string id)
        {
            PartyRow r = Seen(id);
            if (r == null) return null;
            PartyRow x = r.Attached ? Lead(r) ?? r : r;
            return double.IsNaN(x.DisorganizedUntil) ? 0 : Math.Max(0, Math.Round(x.DisorganizedUntil - Hours, 2));
        }

        /// <summary>Did the last battle of a party seen now (since the campaign was loaded) end with its side retreating? Null when no battle of its is known.</summary>
        public bool? Retreated(string id)
        {
            PartyRow r = Seen(id);
            if (r == null || double.IsNaN(r.LastBattleEnd)) return null;
            return r.LastRetreated;
        }

        /// <summary>
        /// The strength that could reach a place within so many hours (0.19, harass's raids): every enemy lord and army in view that could march there in that time
        /// (Joiners), and those seen in the last three days, from where they were seen; all by the march clock (0.21.0). Bandits are left out: they do not come to a
        /// lord's fight.
        /// </summary>
        public double ReachWithin(string place, double hours)
        {
            if (double.IsNaN(hours) || !Where(place, out float px, out float py)) return 0;
            var counted = new HashSet<string>();
            double sum = 0;
            foreach (PartyRow e in Joiners(px, py, hours))
                if (counted.Add(e.Id)) sum += StrengthOf(e);
            foreach (KeyValuePair<string, ViewParty> kv in _lastSeen)
            {
                ViewParty v = kv.Value;
                if (v.Relation != "enemy" || v.Kind != "lord" || counted.Contains(kv.Key) || InView(kv.Key) || Gone(kv.Key)) continue;
                PartyRow now = Party(kv.Key);
                if (now != null && now.Attached) continue;
                if (CanReachWithin(SeenOf(v, TrustLastPace), px, py, hours, out _)) sum += v.Strength;
            }
            return sum;
        }

        /// <summary>Is a holding besieged by a camp of the realm's or an ally's (the siege's realm is public: the game announces it)?</summary>
        public bool OurSiege(SettlementRow h) => Besieged(h) && h.BesiegedBy != null && (h.BesiegedBy == Realm || Ally(h.BesiegedBy));

        /// <summary>
        /// The besiegers' strength the game's assault test asks for now (BesiegerCamp.StartingAssaultOnBesiegedSettlementIsLogical, 1.4.8): the defenders it counts
        /// times the place's advantage to the power 0.8, falling 0.02 an hour after the 4th day, a quarter higher each without a ram or a tower built. Only for a
        /// siege of the realm's or an ally's (its camp's numbers are known); null otherwise.
        /// </summary>
        public double? StormNeed(string place)
        {
            SettlementRow h = Holding(place);
            SiegeRow g = OurSiege(h) ? Siege(place) : null;
            if (g == null) return null;
            if (g.Defenders <= 0) return 0;
            bool ram = g.Engines.Any(e => e.Progress >= 1f && (e.Type == "ram" || e.Type == "improved_ram")), tower = g.Engines.Any(e => e.Progress >= 1f && e.Type == "siege_tower_level1");
            double hours = Hours - g.StartHours;
            double power = (0.8 - (hours > 96 ? (hours - 96) * 0.02 : 0)) * (ram ? 1 : 1.25) * (tower ? 1 : 1.25);
            return g.Defenders * Math.Pow(Math.Max(1e-3, g.Advantage), power);
        }

        /// <summary>The camp's strength (as the assault test counts it) over StormNeed: above 1 the game's commander may storm once the preparations are done; 99 when no defender is left.</summary>
        public double? StormOdds(string place)
        {
            double? need = StormNeed(place);
            if (need == null) return null;
            SiegeRow g = Siege(place);
            return need.Value <= 0 ? 99 : g.Attackers / need.Value;
        }

        // ---------- the walls and the engines (0.20.0) ----------

        /// <summary>A siege the realm can see into: at its own or an ally's holding, or by its own or an ally's camp.</summary>
        private SiegeRow SeenInto(string place)
        {
            SiegeRow g = Siege(place);
            if (g == null) return null;
            SettlementRow h = Holding(place);
            return h?.Faction == Realm || Ally(h?.Faction) || g.BesiegerFaction == Realm || Ally(g.BesiegerFaction) ? g : null;
        }

        private readonly Dictionary<string, Forecast.SiegeClock> _clocks = new Dictionary<string, Forecast.SiegeClock>(StringComparer.Ordinal);

        /// <summary>The siege's clock run ahead, engines and walls with it (once an hour per place).</summary>
        private Forecast.SiegeClock ClockOf(SiegeRow g)
        {
            if (_clocks.TryGetValue(g.Settlement, out Forecast.SiegeClock c)) return c;
            StormRule rule = g.BesiegerFaction == Realm ? Runner.StormRuleFor(Runner.Decider(S, Realm, g.Settlement) ?? g.Besieger) : null;
            c = Forecast.Siege(g, Hours, rule);
            _clocks[g.Settlement] = c;
            return c;
        }

        /// <summary>How much of a besieged place's walls still stands (0 to 1, both stretches together); null for a siege the realm cannot see into.</summary>
        public double? WallsLeft(string place)
        {
            SiegeRow g = SeenInto(place);
            if (g == null) return null;
            if (g.WallSections != null && g.WallSections.Count > 0) return g.WallSections.Average(w => (double)w);
            return g.WallsDown ? 0 : g.WallShare;
        }

        /// <summary>Hours until both wall stretches of a besieged place are down, run ahead with the engines as the siege drill or the game's strategy builds them (0: down now); NaN when not within 10 days or not a siege the realm can see into.</summary>
        public double WallsDownIn(string place)
        {
            SiegeRow g = SeenInto(place);
            if (g == null) return double.NaN;
            if (g.WallsDown) return 0;
            Forecast.SiegeClock c = ClockOf(g);
            return double.IsNaN(c.WallsDownAt) ? double.NaN : Math.Max(0, c.WallsDownAt - Hours);
        }

        /// <summary>The other side's working throwing engines at a siege: the defenders' at a siege of the realm's or an ally's, the besiegers' at a holding of its own or an ally's; null otherwise.</summary>
        public int? EnemyEngines(string place)
        {
            SiegeRow g = SeenInto(place);
            if (g == null) return null;
            bool ourCamp = g.BesiegerFaction == Realm || Ally(g.BesiegerFaction);
            List<EngineRow> rows = ourCamp ? g.DefEngines : g.Engines;
            return rows?.Count(e => e != null && !e.Reserve && e.Ranged && e.Progress >= 1f && e.Redeploy >= 1f && e.Hitpoints > 0) ?? 0;
        }

        /// <summary>
        /// Do the camp's throwing engines fight the human player's at a siege of ours he defends in person (Dec 25, besiege.engines-hold): the camp's have rolled out, and some of his still work? Null
        /// when the realm can't see into the siege.
        /// </summary>
        public bool? EnginesFight(string place)
        {
            SiegeRow g = SeenInto(place);
            if (g == null || !(g.BesiegerFaction == Realm || Ally(g.BesiegerFaction))) return null;
            return g.PlayerInside && (g.RolledOut || g.Engines.Count(e => e != null && !e.Reserve && e.Ranged && e.Progress >= 1f) >= 2) && EnemyEngines(place) > 0;
        }

        /// <summary>Is a storm of the place being fought now (a siege the realm can know of)?</summary>
        public bool Storming(string place) => Siege(place)?.Storming == true;

        /// <summary>
        /// Module 0.31.3 (Dec 16, run 20261216-0808-C2, day 172: Rhûn's army and Dol Guldur's lords joined the defenders of Erebor during our storm, which the game turns
        /// into a battle outside the walls; the storm guard then read the camp as in no fight, held "a storm begun now" and cleared it three hours before the loss):
        /// is any battle being fought at the siege of the place now, a storm, a relief's attack on the camp (or a storm a relief joined), or a sally?
        /// </summary>
        public bool CampBattle(string place) => Siege(place)?.CampBattle != null;

        /// <summary>The fight at a siege in words for the agent (null for none): "it" or the place's name as its subject.</summary>
        internal static string CampBattleText(SiegeRow g, string name)
        {
            if (g == null) return null;
            if (g.Storming || g.CampBattle == "storm") return "A storm of " + name + " is being fought now: nobody leaves it until it ends.";
            if (g.CampBattle == "sally") return "The defenders of " + name + " came out against the camp, and that battle is being fought now: nobody leaves it until it ends.";
            if (g.CampBattle != null) return "A battle outside the walls of " + name + " is being fought at the camp now (a relief struck the camp, or joined a storm, which the game turns into a battle outside the walls, where the walls count for nobody): nobody leaves it until it ends.";
            return null;
        }

        // ---------- the storm guard (0.19.1) ----------

        /// <summary>
        /// The slowest the storm guard takes a force that could relieve a siege to march when its own pace cannot be trusted (0.19.1, Nov 13): the game's speed 2.8, the mean
        /// speed of the game's mid- to high-strength lord parties (strength from the median, about 400, to the 95th percentile, about 2,500), measured over 313 hourly copies of
        /// this campaign (115,640 sightings of lord parties marching on their own: strength under 300 averaged 3.5, 300 to 600 3.0, 600 to 1,500 2.7, 1,500 to 2,500 2.45).
        /// Since 0.20.5 (Nov 17, run 20261117-2146-A: the guard counted Aragorn's army, marching at about 1 map unit an hour through forest, at speed 2.8, so Dol Guldur
        /// switched the guard off and its storm of Imnagath ran into his arrival) a force in view on the march is counted at its own pace over open ground, night counted
        /// (still faster than it goes through forest), and only one out of view, standing still or inside a holding at no slower than this. Since 0.21.0 (the
        /// march clock, docs/PLAN-ways.md) it is the minimum only for a party out of sight for more than a day (Common.MarchClock.FloorSpeed).
        /// </summary>
        public const float ReliefFloorSpeed = Common.MarchClock.FloorSpeed;

        /// <summary>A storm begun now at a siege of the realm's or an ally's, run ahead by the game's battle rules: alone, and with the relief that could reach the camp before it ends.</summary>
        internal sealed class StormCheckResult
        {
            /// <summary>Hours a storm begun now would last, alone (the run's horizon, 30 days since Nov 30, when it would not end within it; it was 5).</summary>
            public double Hours;
            /// <summary>The enemy lords and armies that could reach the camp within those hours, each at its own pace and never slower than ReliefFloorSpeed: their strength and number.</summary>
            public double ReliefStrength;
            public int ReliefCount;
            /// <summary>
            /// With that relief: whether the besiegers would still win, and the share of their men left then, by the worse of two ways it may come (Nov 30): each joining the
            /// defenders as he arrives, or all holding back and striking together once the last of them is there (Massed, at MassAt hours from the storm's start).
            /// </summary>
            public bool Won;
            public double LeftShare;
            public bool Massed;
            public double MassAt = double.NaN;
            /// <summary>
            /// Module 0.27.2 (Nov 30): the defending realm's farthest castle or town from the camp (by the straight line and FarRoadFactor at ReliefFloorSpeed), its
            /// hours, the realm's name, and WholeRealm: a storm begun now, if nobody came, would last long enough for every lord of the realm to reach it.
            /// </summary>
            public bool WholeRealm;
            public double RealmReach = double.NaN;
            public string Realm, Farthest;
            /// <summary>
            /// Module 0.31.3 (Dec 16, run 20261216-0808-C2: the kingdom stormed Erebor for ten days; Rhûn's army, never seen in that run, and Dol Guldur's lords joined
            /// the defenders and took all 31 lords): the other realms whose lords would fight beside the defenders (at war with the besiegers' realm and at peace with
            /// the place's: a party joins a battle on the side whose enemy it is at war with) and every lord of which could reach the camp before a storm begun then
            /// would end, by the same reckoning as RealmReach: each realm's name, its farthest castle or town and its hours.
            /// </summary>
            public readonly List<(string Realm, string Farthest, double Reach)> Others = new List<(string, string, double)>();
            /// <summary>Clear to storm: no relief could come in time, or with it the storm is still won keeping at least keep of the besiegers' men.</summary>
            public bool Clear(double keep) => ReliefCount == 0 || (Won && LeftShare >= keep - 1e-9);
            /// <summary>The relief one by one (the storm's clock, 0.20.5): its id, strength, hours from now to the camp, and its march by the clock (0.21.0: what that rests on).</summary>
            public readonly List<(string Id, double Strength, double At, Common.MarchTime March)> Comers = new List<(string, double, double, Common.MarchTime)>();
        }


        private readonly Dictionary<string, StormCheckResult> _stormChecks = new Dictionary<string, StormCheckResult>(StringComparer.Ordinal);

        /// <summary>The storm guard's reckoning for a siege of the realm's or an ally's at the place (once an hour, kept for the hour); null for no such siege.</summary>
        public StormCheckResult StormCheck(string place)
        {
            if (place == null) return null;
            string key = TrustLastPace ? place + "|t" : place;
            if (_stormChecks.TryGetValue(key, out StormCheckResult kept)) return kept;
            StormCheckResult res = StormCheckNow(place);
            _stormChecks[key] = res;
            return res;
        }

        private StormCheckResult StormCheckNow(string place) => StormReckon(place, 0);

        /// <summary>
        /// The storm's clock (0.20.5, told when an agent switches its storm guard off; Nov 17, run 20261117-2146-A: Dol Guldur switched the guard off at Imnagath
        /// trusting a 12-hour storm due to end long before Aragorn could come, while the camp could not storm for another day and the storm then ran past his arrival):
        /// when the camp may storm, how long a storm begun then should last and when it would end, the enemy lords and armies that could reach the camp before then and
        /// when, and whether, joining the defenders as each arrives, they would turn it. Null for no siege of the realm's or an ally's at the place.
        /// </summary>
        public string StormClock(string place)
        {
            SettlementRow h = Holding(place);
            SiegeRow g = OurSiege(h) ? Siege(place) : null;
            if (g == null) return null;
            string name = h.Name ?? place;
            string fight = CampBattleText(g, name);
            if (fight != null) return fight;
            double prep = PrepHours(place);
            bool prepKnown = !double.IsNaN(prep);
            double start = prepKnown ? Math.Max(0, prep) : 0;
            StormCheckResult c = StormReckon(place, start);
            if (c == null) return null;
            var sb = new System.Text.StringBuilder("The storm's clock at " + name + ": ");
            // Dec 30 (besiege.held-said): where something still holds it, that comes first, and what follows is said under its condition
            string held = Runner.StormRuleIn(this, place) is StormRule rule && rule.Hold ? Forecast.HoldText(rule) : null, ifNot = held == null ? "" : "were it not held, ", would = held == null ? "should" : "would";
            if (held != null) sb.Append(held).Append(". ");
            sb.Append(!prepKnown ? (held == null ? "when" : "When") + " the camp's preparations will be done is not known; " + ifNot + "counted from now, "
                      : held != null ? (start <= 0.05 ? "The camp's preparations are done; " : "The camp's preparations are done in about " + Forecast.HoursText(start) + " (" + Text.When(Hours + start) + "); ") + ifNot
                      : start <= 0.05 ? "the camp may storm now; " : "the camp may storm in about " + Forecast.HoursText(start) + " (" + Text.When(Hours + start) + "), once its preparations are done, not before; ");
            if (g.DefenderMen <= 0) return sb.Append(held != null ? "a storm begun then would meet nobody." : "nobody defends it.").ToString();
            bool endless = c.Hours >= Common.GameBattle.StormHorizon - 0.01;
            sb.Append(endless ? "a storm begun then would not end within " + Common.GameBattle.HorizonWords(Common.GameBattle.StormHorizon) + "."
                              : "a storm begun then, if nobody came, " + would + " last about " + Forecast.HoursText(c.Hours) + ", ending about " + Text.When(Hours + start + c.Hours) + ".");
            // 0.31.3: the realms whose every lord could come before it ends, the place's and those that would fight beside its defenders
            string realms = (c.WholeRealm ? "every lord of " + c.Realm + " (its farthest castle or town " + c.Farthest + ", about " + Math.Round(c.RealmReach) + " hours off)" : null);
            string others = OthersText(c);
            if (others != null) realms = (realms != null ? realms + ", and " : "") + "every lord of " + others + ", realms whose lords would fight beside its defenders";
            if (realms != null) sb.Append(" That is long enough for " + realms + " to reach it.");
            if (c.Comers.Count == 0) return sb.Append(" No enemy lord or army in view or seen in the last three days could reach the camp before then.").ToString();
            sb.Append(" Enemy lords and armies that could reach the camp before then: ");
            sb.Append(string.Join("; ", c.Comers.OrderBy(x => x.At).Take(6).Select(x => Name(x.Id) + " (strength " + Text.N((int)Math.Round(x.Strength)) + ") about " + Text.When(Hours + x.At)
                                                                                        + " (" + (x.March != null ? Common.MarchClock.Basis(x.March) : "far off: by the straight line at its fastest pace") + ")")));
            if (c.Comers.Count > 6) sb.Append("; and " + (c.Comers.Count - 6) + " more");
            sb.Append(". By the worse of the two ways they may come, " + (c.Massed ? "holding back and striking together once the last of them is there (about " + Forecast.HoursText(c.MassAt) + " into the storm)" : "joining the defenders one by one as each arrives")
                      + ", they would " + (c.Won ? "leave your besiegers about " + Math.Round(c.LeftShare * 100) + "% of their men" : "turn the storm")
                      + "; the first to join turns the storm into a battle outside the walls, where the walls no longer count for the defenders, but while they hold back the walls stand and the storm wears your men down.");
            return sb.ToString();
        }

        /// <summary>
        /// A storm of a siege of the realm's or an ally's begun in startIn hours (0 for now: the storm guard), run ahead by the game's battle rules: alone, and with every
        /// enemy lord and army that could reach the camp before it would end alone (those there by its start join at once), by the worse of two ways they may come
        /// (Nov 30, GameBattle's Massing): each joining the defenders as he arrives, or all holding back and striking together once the last of them is there. A storm
        /// alone is run up to 30 days (GameBattle.StormHorizon; 5 before, which cut Caras Laerolin's to 120 hours where it would have run about 300).
        /// </summary>
        internal StormCheckResult StormReckon(string place, double startIn)
        {
            SettlementRow h = Holding(place);
            SiegeRow g = OurSiege(h) ? Siege(place) : null;
            if (g == null || g.AttackerMen <= 0) return null;
            var res = new StormCheckResult { Won = true, LeftShare = 1 };
            if (g.DefenderMen <= 0) return res;
            bool town = h.Kind == "town";
            PartyRow lead = Party(g.Besieger);
            float tactics = lead != null ? lead.Tactics * 0.001f : 0f;
            Common.BattleSide Att() => new Common.BattleSide { Men = g.AttackerMen, Power = g.Attackers / Math.Max(1, g.AttackerMen), Advantage = 0.9f + tactics, Morale = g.AttackerMorale, Spread = g.AttackerSpread,
                                                                Forces = Forecast.Seen(S, Realm, g.AttackerForces) };
            Common.BattleSide Def() => new Common.BattleSide { Men = g.DefenderMen, Power = g.Defenders / Math.Max(1, g.DefenderMen), Advantage = 1f, Morale = 50, Walls = true, Spread = g.DefenderSpread,
                                                                Forces = Forecast.Seen(S, Realm, g.DefenderForces) };
            Common.BattleOutcome alone = Common.GameBattle.ByUnseenMorale("siege", town, g.Advantage, Att(), Def(), false)[1];
            res.Hours = double.IsNaN(alone.Hours) ? alone.Horizon : alone.Hours;
            res.Won = alone.Winner == "attackers";
            res.LeftShare = res.Won ? alone.AttackersLeft / (double)Math.Max(1, g.AttackerMen) : 0;
            if (!Where(place, out float px, out float py)) return res;
            // 0.27.2: how far the defending realm's farthest castle or town is; a storm that would last longer lets the whole realm come
            // 0.31.3: and every other realm's, for the realms whose lords would fight beside the defenders
            var far = new Dictionary<string, (double Hours, string Name)>(StringComparer.Ordinal);
            foreach (SettlementRow s in S.Settlements)
            {
                if (s == null || s.Faction == null || s.Id == place || (s.Kind != "castle" && s.Kind != "town")) continue;
                double hrs = Math.Sqrt((s.X - px) * (s.X - px) + (s.Y - py) * (s.Y - py)) * FarRoadFactor / ReliefFloorSpeed;
                if (!far.TryGetValue(s.Faction, out var f) || hrs > f.Hours) far[s.Faction] = (hrs, s.Name ?? s.Id);
            }
            res.Realm = h.Faction != null && S.Factions.TryGetValue(h.Faction, out FactionRow fr) ? fr.Name ?? h.Faction : h.Faction;
            double end0 = Math.Max(0, startIn) + res.Hours;
            if (h.Faction != null && far.TryGetValue(h.Faction, out var own)) { res.Farthest = own.Name; res.RealmReach = own.Hours; res.WholeRealm = end0 >= own.Hours; }
            foreach (KeyValuePair<string, (double Hours, string Name)> kv in far.OrderBy(x => x.Value.Hours))
            {
                if (kv.Key == h.Faction || kv.Key == g.BesiegerFaction || kv.Value.Hours > end0) continue;
                if (!FactionsAtWar(kv.Key, g.BesiegerFaction) || FactionsAtWar(kv.Key, h.Faction)) continue;
                string realmName = S.Factions.TryGetValue(kv.Key, out FactionRow of) ? of.Name ?? kv.Key : kv.Key;
                res.Others.Add((realmName, kv.Value.Name, kv.Value.Hours));
            }
            // the relief: every enemy lord and army in view, and those seen in the last three days from where they were seen, that could reach the camp before the
            // storm would end, by the march clock (0.21.0); lords inside the place are its defenders already, lords shut in another siege cannot come
            double end = Math.Max(0, startIn) + res.Hours;
            var relief = new List<Common.BattleJoiner>();
            var counted = new HashSet<string>(StringComparer.Ordinal);
            // Dec 7 (KNOWN-FAULTS 3; Imnagath, day 40: six lords worth 2,156 could reach the camp within the 92-hour storm, the gate only after it): each reliever by the
            // sooner of his march to the walls and to the nearest lord of the camp, as the lift rule times him (ReliefComing, module 0.28.1)
            List<PartyRow> camp = CampLords(place);
            bool Reach(Common.ClockParty sp, float fromX, float fromY, out double at, out Common.MarchTime m)
            {
                bool walls = ReachFar(sp, px, py, end, out at, out m);
                if (camp.Count == 0) return walls;
                PartyRow near = camp.OrderBy(c => (c.X - fromX) * (c.X - fromX) + (c.Y - fromY) * (c.Y - fromY)).First();
                if (!ReachFar(sp, near.X, near.Y, end, out double atCamp, out Common.MarchTime toCamp) || (walls && atCamp >= at)) return walls;
                at = atCamp;
                m = toCamp;
                return true;
            }
            foreach (PartyRow e in _enemies)
            {
                if (e.InSettlement == place || !counted.Add(e.Id)) continue;
                if (!Reach(SeenOf(e), e.X, e.Y, out double at, out Common.MarchTime m)) continue;
                int men = Math.Max(1, MenOf(e));
                relief.Add(new Common.BattleJoiner { Attackers = false, Men = men, At = Math.Max(0, at - startIn), Power = (float)(StrengthOf(e) / men), Spread = SpreadOf(e), Forces = Forecast.Seen(S, Realm, e) });
                res.ReliefStrength += StrengthOf(e);
                res.Comers.Add((e.Id, StrengthOf(e), at, m));
            }
            foreach (KeyValuePair<string, ViewParty> kv in _lastSeen)
            {
                ViewParty v = kv.Value;
                if (v.Relation != "enemy" || v.Kind != "lord" || counted.Contains(kv.Key) || InView(kv.Key) || Gone(kv.Key)) continue;
                PartyRow now = Party(kv.Key);
                if (now != null && now.Attached) continue;
                if (!Reach(SeenOf(v, TrustLastPace), v.X, v.Y, out double at, out Common.MarchTime m)) continue;
                counted.Add(kv.Key);
                int men = Math.Max(1, v.ArmyMen > 0 ? v.ArmyMen : v.Men);
                relief.Add(new Common.BattleJoiner { Attackers = false, Men = men, At = Math.Max(0, at - startIn), Power = v.Strength / men, Spread = v.Spread, Forces = v.Traits });
                res.ReliefStrength += v.Strength;
                res.Comers.Add((kv.Key, v.Strength, at, m));
            }
            res.ReliefCount = relief.Count;
            if (relief.Count == 0) return res;
            Common.BattleOutcome with = Common.GameBattle.ByUnseenMorale("siege", town, g.Advantage, Att(), Def(), false, relief, double.NaN, Common.Massing.Defenders)[1];
            res.Won = with.Winner == "attackers";
            res.LeftShare = res.Won ? with.AttackersLeft / (double)Math.Max(1, g.AttackerMen) : 0;
            res.Massed = with.Massed;
            res.MassAt = with.Massed ? with.MassAt : double.NaN;
            return res;
        }

        // ---------- the game's quick reaction, mirrored (0.19: would_attack, would_flee) ----------

        /// <summary>What the mirror found: the local advantage, the attack and flight scores (each acts above 1), and why it did not look at all.</summary>
        internal sealed class Initiative
        {
            public double Advantage = double.NaN, Attack, Avoid, Distance = double.NaN;
            public string Skip;
        }

        /// <summary>Are two factions at war, as far as the realm knows (its own wars, an ally's or another realm's from the diplomacy copy; bandits with everyone)?</summary>
        private bool AtWar(PartyRow a, PartyRow b)
        {
            if (a == null || b == null || a.Faction == null || b.Faction == null || a.Faction == b.Faction) return false;
            if (a.Kind == "bandit" || b.Kind == "bandit") return true;
            if (a.Faction == Realm) return HostileFaction(b.Faction);
            if (b.Faction == Realm) return HostileFaction(a.Faction);
            return (S.Factions.TryGetValue(a.Faction, out FactionRow fa) && fa.AtWar.Contains(b.Faction)) || (S.Factions.TryGetValue(b.Faction, out FactionRow fb) && fb.AtWar.Contains(a.Faction));
        }

        /// <summary>Are two realms at war, as far as the realm knows (its own wars, else the diplomacy copy)? 0.31.3, for the storm's whole-realm reckoning.</summary>
        private bool FactionsAtWar(string a, string b)
        {
            if (a == null || b == null || a == b) return false;
            if (a == Realm) return HostileFaction(b);
            if (b == Realm) return HostileFaction(a);
            return (S.Factions.TryGetValue(a, out FactionRow fa) && fa.AtWar.Contains(b)) || (S.Factions.TryGetValue(b, out FactionRow fb) && fb.AtWar.Contains(a));
        }

        /// <summary>
        /// The other realms of a storm's reckoning in words (0.31.3): "Rhûn (its farthest castle or town Eldby, about 120 hours off); Mordor (...)"; null for none.
        /// </summary>
        internal static string OthersText(StormCheckResult c)
        {
            if (c == null || c.Others.Count == 0) return null;
            return string.Join("; ", c.Others.Select(o => o.Realm + " (its farthest castle or town " + o.Farthest + ", about " + Math.Round(o.Reach) + " hours off)"));
        }

        private static double Aggr(PartyRow r) => r == null ? 0 : r.Aggressiveness >= 0 ? r.Aggressiveness : r.Kind == "lord" || r.Kind == "bandit" ? 0.9 : 0;
        private static double Dist(PartyRow a, PartyRow b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
        /// <summary>On the move (the game's IsMoving, as the copy has it): out of a fight, a siege and a holding, not holding still, and short of where it walks to when that is known.</summary>
        private static bool Moving(PartyRow r) => !r.InBattle && r.Besieging == null && r.InSettlement == null && r.Doing != "Hold"
                                                  && ((r.Tx == 0 && r.Ty == 0) || Math.Abs(r.Tx - r.X) + Math.Abs(r.Ty - r.Y) > 0.25f);

        /// <summary>
        /// The game's quick reaction of a party (e) toward another (l), as the realm can see them (DefaultMobilePartyAIModel.GetBestInitiativeBehavior and
        /// CalculateInitiativeScoresForEnemy, 1.4.8; TAOM leaves them as they are). Its local advantage: e's strength and that of its own realm's lords near l, against
        /// l's and its own realm's lords near l times 0.9; a lord counts in full within 3 of l, fading to nothing at 3 to 6 (the window narrows as e comes closer),
        /// and only within 9 of e; allies of either count for neither. Attack when the advantage is at least 1 and 1.06 x min(3, (1 + a) / 2) x the chase factor x
        /// aggressiveness is above 1: the chase factor is 100 within 2.5, 0 against a party on the move as fast or faster, else 18 hours over the hours to close
        /// the initiative distance when that is less; aggressiveness at least 1 against a party in a fight, x1.2 when its own realm fights there. Flight, when the
        /// attack is under 1 and the advantage under 1: 0.94 x (4 - distance / 2.52, or / 2.16 against a party fighting, besieging or chased) x min(3, 1 / a).
        /// An army's leader skips a lone lord it outweighs 2 to 1 unless its lords are still coming; a lord marching to join an army skips anything weaker than that
        /// army. Left out (the documented approximation): the patrol bonus, a third party attacking e, the village-raid bonus, port and sea cases, troop power in
        /// place of the game's strength sums, and the choice between several targets (each is weighed alone). Null when either is not seen.
        /// </summary>
        public Initiative QuickReaction(string deciderId, string targetId)
        {
            PartyRow e = Seen(deciderId), l = Seen(targetId);
            if (e == null || l == null || e.Id == l.Id) return null;
            var q = new Initiative();
            if (e.Attached) { q.Skip = "it marches inside an army, whose leader decides"; return q; }
            if (e.InBattle) { q.Skip = "it is in a fight"; return q; }
            if (e.Besieging != null) { q.Skip = "it is besieging, and besiegers make no quick decisions"; return q; }
            if (Own(e) && Runner.ForParty(e.Id) != null) { q.Skip = "your order holds him: the game's quick decisions are off for him"; return q; }
            if (e.InSettlement != null && Holding(e.InSettlement) is SettlementRow inside && Besieged(inside)) { q.Skip = "it is inside a besieged holding"; return q; }
            if (l.Attached) l = Lead(l) ?? l;
            if (!AtWar(e, l)) { q.Skip = "they are not at war"; return q; }
            // a target in a field battle is weighed through its side's leader (the game looks only at the leaders of a battle in the open)
            BattleRow lb = l.InBattle ? BattleOf(l.Id) : null;
            if (lb != null && lb.Settlement == null)
            {
                bool? side = SideIn(lb, l.Id);
                string leader = side == true ? lb.Attackers.Leader : side == false ? lb.Defenders.Leader : null;
                if (leader != null && leader != l.Id && Party(leader) is PartyRow lr) l = lr;
            }
            double d = Dist(e, l);
            q.Distance = d;
            if (d >= 9) { q.Skip = "it looks only 9 around itself"; return q; }
            // a lord marching to join an army passes by anything weaker than that army
            if (e.ArmyLeader != null && e.ArmyLeader != e.Id && Party(e.ArmyLeader) is PartyRow head && StrengthOf(l) < StrengthOf(head))
            {
                q.Skip = "it marches to join an army stronger than its target, and such a lord passes by anything weaker than that army";
                return q;
            }
            const double R = 3, Look = 9, Far = 6;
            double window = Math.Min(2, 1 + Math.Max(0, (d - 1) / ((R - 1) * 2)));
            double ours = StrengthOf(e) + 0.01, theirs = 0.01, theirsNear = 0, maxAggr = Aggr(e);
            SettlementRow lIn = Holding(l.InSettlement);
            if (l.Besieging != null) theirs += SiegeStrength(Holding(l.Besieging)) ?? StrengthOf(l);
            else if (lIn == null || !Besieged(lIn)) theirs += StrengthOf(l);
            foreach (PartyRow p in S.Parties)
            {
                if (p.Id == e.Id || p.Id == l.Id || p.Attached || (p.Kind != "lord" && p.Kind != "bandit") || !Visible(p)) continue;
                if (p.InBattle && (lb == null || SideIn(lb, p.Id) == null)) continue;   // in another fight
                if (p.InSettlement != null && Holding(p.InSettlement) is SettlementRow pin && Besieged(pin)) continue;
                if (p.Faction == e.Faction && p.Besieging != null) continue;
                if (p.Besieging != null && Holding(p.Besieging)?.Besieger != p.Id) continue;   // a camp counts through its leader
                if (Dist(p, e) > Look) continue;
                double toL = Dist(p, l);
                if (toL > Far) continue;
                bool aimsAtL = p.TargetParty == l.Id || (lb != null && SideIn(lb, p.Id) != null);
                bool full = (e.ArmyLeader != null && p.ArmyLeader == e.ArmyLeader) || (l.ArmyLeader != null && p.ArmyLeader == l.ArmyLeader)
                            || (l.Besieging != null && p.Besieging == l.Besieging) || ((d > R || toL > R) && aimsAtL);
                if (!full && toL >= R * window) continue;
                double b = full || toL < R ? 1 : 1 - (toL - R) / (R * (window - 1));
                b = Math.Max(0, Math.Min(1, b));
                double s = StrengthOf(p);
                if (p.Faction == l.Faction && (Aggr(p) > 0.01 || aimsAtL)) theirsNear += s * b;
                if (p.Faction == e.Faction && (Aggr(p) > 0.01 || (p.InSettlement != null && p.InSettlement == l.InSettlement)))
                {
                    ours += s * b;
                    maxAggr = Math.Max(maxAggr, Aggr(p));
                }
            }
            theirs += theirsNear * 0.9;
            double a = ours / theirs;
            q.Advantage = a;
            double toward = Math.Max(0.05, Math.Min(3, 0.5 * (1 + a)));
            double away = a < 1 ? Math.Max(0.05, Math.Min(3, 1 / a)) : 0.05;
            bool chasesIt = (e.Doing == "EngageParty" || e.Doing == "GoAroundParty") && e.TargetParty == l.Id;
            if (e.Morale != 0 && toward > away)
            {
                double reach = InitiativeReach(e, l, chasesIt);
                double chase = 1;
                bool armies = e.ArmyLeader == e.Id && l.ArmyLeader == l.Id;
                if (d < 2.5 || (armies && reach * 2 > d)) chase = 100;
                else if (Moving(l))
                {
                    double gap = Speed(e) - Speed(l);
                    if (gap > 0.01) { double hrs = reach / gap; if (hrs < 18) chase = 18 / hrs; }
                    else chase = 0;
                }
                if (Aggr(e) < 0.01) maxAggr = Aggr(e);
                bool sally = lb != null && lb.Kind == "sally";
                double aggr = l.InBattle && maxAggr > 0.1 ? Math.Max(1 + (sally ? 0.3 : 0), maxAggr) : maxAggr;
                double defend = e.Doing == "DefendSettlement" && e.TargetSettlement != null && (l.Besieging == e.TargetSettlement || (lb != null && lb.Settlement == e.TargetSettlement)) ? 1.1 : 1;
                bool ownThere = lb != null && SideIn(lb, l.Id) is bool ls && (ls ? lb.Defenders : lb.Attackers).Parties.Any(id => Party(id)?.Faction == e.Faction);
                q.Attack = 1.06 * defend * toward * chase * aggr * (ownThere ? 1.2 : 1);
            }
            if (lIn != null && !l.InBattle) q.Attack = 0;   // a party inside a holding cannot be attacked
            if (q.Attack < 1 && l.Morale != 0 && (Aggr(l) > 0.01))
            {
                double close = 3.6 * (lIn != null ? 0.4 : 0.7);
                if (l.InBattle || l.Besieging != null || chasesIt) close = 3.6 * 0.6;
                double near = d < close * 4 ? 4 - d / close : 1;
                q.Avoid = 0.9433963 * near * away;
            }
            bool waiting = e.ArmyLeader == e.Id && S.Parties.Any(p => p.ArmyLeader == e.Id && p.Id != e.Id && !p.Attached);
            bool withParties = S.Parties.Any(p => p.Attached && p.ArmyLeader == l.Id);
            if (a > 2 && e.ArmyLeader == e.Id && !withParties && !waiting && !(e.Doing == "GoAroundParty" && e.TargetParty == l.Id))
            {
                q.Attack = q.Avoid = 0;
                q.Skip = "an army on the march passes by a lone party it outweighs more than two to one";
            }
            return q;
        }

        /// <summary>The game's initiative distance for an attack (GetInitiativeDistanceForAttack): 3.6, x3.5 for a patrolling lord, smaller when the target is faster, larger against an army; 5.4 against a party fighting, besieging or chased.</summary>
        private static double InitiativeReach(PartyRow e, PartyRow l, bool chasesIt)
        {
            if (l.InBattle || l.Besieging != null || chasesIt) return 3.6 * 1.5;
            double k = Aggr(l) < 0.1 ? 0.7 : e.Doing == "PatrolAroundPoint" ? 3.5 : 1;
            double fe = e.FinalSpeed > 0.05f ? e.FinalSpeed : Speed(e), fl = l.FinalSpeed > 0.05f ? l.FinalSpeed : Speed(l);
            if (fe < fl * 1.1)
            {
                double b = Math.Max(0.5, (fe + 0.1) / (fl + 0.1)) / 1.1;
                k *= Math.Max(0.8, b) * Math.Max(0.8, b);
            }
            double reach = 3.6 * k;
            if (l.ArmyLeader == l.Id && l.ArmyParties > 1) reach *= Math.Pow(l.ArmyParties, 0.33);
            return reach;
        }

        /// <summary>A name for an id, as the agent reads it.</summary>
        public string Name(string id)
        {
            if (id == null) return "none";
            if (Spots.TryParse(id, out float sx, out float sy)) return Spots.Describe(S, sx, sy);
            SettlementRow h = Holding(id);
            if (h != null) return h.Name ?? id;
            PartyRow r = Party(id);
            // Dec 7 (KNOWN-FAULTS 51: "Salurian's Party" was taken over and renamed out of sight, and its page named the new leader): a party out of sight goes by its
            // sighting; the live party's name only for one in view or of the realm's own, or one it never saw (named in the news)
            bool seenEarlier = !Visible(r) && _lastSeen.ContainsKey(id);
            if (r != null && !seenEarlier && !string.IsNullOrEmpty(r.Name)) return r.Name;
            if (_lastSeen.TryGetValue(id, out ViewParty v) && !string.IsNullOrEmpty(v.Name)) return v.Name;
            return id;
        }

        /// <summary>The id the agent's orders use for a party: its lord's, when it has one (out of sight: its lord when last seen, KNOWN-FAULTS 51).</summary>
        public string Tag(string id)
        {
            PartyRow r = Party(id);
            if (id != null && !Visible(r) && _lastSeen.TryGetValue(id, out ViewParty v)) return v.Lord ?? id;
            if (r?.Leader != null) return r.Leader;
            return id;
        }
    }
}
