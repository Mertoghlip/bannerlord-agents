using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Common;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.ComponentInterfaces;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Siege;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace BannerlordAgents
{
    /// <summary>
    /// The copy the bridge takes on the game's own thread, once per in-game hour. Only plain numbers and names
    /// leave this class; everything heavier happens on the worker (Brain).
    /// </summary>
    internal static class Capture
    {
        private static readonly string[] Behaviours = Enum.GetNames(typeof(AiBehavior));

        /// <summary>
        /// Dec 16 (module 0.31.2): the player has switched into a lord of his own clan (the player switch mod) in a game he plays: he is
        /// still the human player, in that lord's party. Never in the playerless runs (the C arms), whose stand-in is a wanderer anyway.
        /// </summary>
        private static bool PlaysClanLord()
        {
            Hero h = Hero.MainHero;
            string arm = Run.Current?.Arm;
            return h != null && Clan.PlayerClan != null && h.Clan == Clan.PlayerClan && h.IsLord && !(arm != null && arm.StartsWith("C", StringComparison.Ordinal));
        }

        public static Snapshot Take(Kingdom watched, bool withVision) => Take(watched != null ? new List<Kingdom> { watched } : new List<Kingdom>(), withVision);

        /// <summary>The hour for every watched realm (since 0.8): one copy of the world, each realm's own part in Snapshot.Seats, the first's also in the fields.</summary>
        public static Snapshot Take(List<Kingdom> seats, bool withVision)
        {
            long t0 = Perf.Now();
            Kingdom watched = seats.Count > 0 ? seats[0] : null;
            var seatIds = new HashSet<IFaction>(seats);
            Campaign c = Campaign.Current;
            IFaction player = Clan.PlayerClan?.MapFaction;
            var snap = new Snapshot
            {
                Campaign = c.UniqueGameId ?? "unknown",
                Hours = CampaignTime.Now.ToHours,
                Night = c.IsNight,
                Date = DateText(),
                PlayerFaction = player?.StringId,
                PlayerParty = MobileParty.MainParty?.StringId,
                // the playerless switch (C runs): the stand-in is a companion of the player's clan, never its leader (0.24.1, Nov 24: the kingdom's agent read
                // "You, Marzuk ibn-Zayak, are the human player" and took its own ruler Aragorn for one, leaving his army unordered)
                HumanPlays = Hero.MainHero == null || Clan.PlayerClan?.Leader == null || Clan.PlayerClan.Leader == Hero.MainHero || PlaysClanLord(),
                Watched = watched?.StringId,
                Wall = DateTime.UtcNow.Ticks,
                LoadId = Bridge.LoadId,
                LoadedAt = Bridge.LoadedAt,
                MapCrc = MapExport.Crc,
                // the run and whether you rule your realm yourself (0.13: the record's tags, and your realm's hourly report in runs of yours)
                Run = RunTags.Id,
                Arm = RunTags.Arm,
                YouRule = Recorder.YouRuleNow
            };
            snap.RecordHourly = snap.YouRule && snap.Run != null && Settings.Record;
            var factions = new Dictionary<string, IFaction>();

            foreach (Kingdom k in Kingdom.All)
            {
                if (k == null || k.IsEliminated) continue;
                var row = new FactionRow { Id = k.StringId, Name = Names.Faction(k), Ruler = Names.Hero(k.Leader), Color = k.Color, Color2 = k.Color2, Lords = k.AliveLords.Count };
                foreach (Kingdom o in Kingdom.All)
                    if (o != null && o != k && !o.IsEliminated && k.IsAtWarWith(o)) row.AtWar.Add(o.StringId);
                foreach (Kingdom a in k.AlliedKingdoms)
                    if (a != null) row.Allies.Add(a.StringId);
                snap.Factions[k.StringId] = row;
                factions[k.StringId] = k;
            }
            // each realm an agent serves: its diplomacy as its ruler's screens show it (0.13, Diplomacy)
            foreach (Kingdom k in seats)
            {
                if (k == null || k.IsEliminated) continue;
                try { snap.Diplomacy[k.StringId] = Diplomacy.Capture(k); }
                catch (Exception e) { Diag.Swallowed("copying a realm's diplomacy", e); }
            }
            long t1 = Perf.Now();
            var allies = new HashSet<Kingdom>();
            if (watched != null) foreach (Kingdom a in watched.AlliedKingdoms) if (a != null) allies.Add(a);

            var besieged = new List<Settlement>();
            var hideouts = new List<Settlement>();
            foreach (Settlement s in Settlement.All)
            {
                if (s == null) continue;
                if (s.IsHideout) { hideouts.Add(s); continue; }
                IFaction f = s.MapFaction;
                if (s.SiegeEvent != null) besieged.Add(s);
                var r = new SettlementRow
                {
                    Id = s.StringId,
                    Name = Names.Settlement(s),
                    Kind = s.IsTown ? "town" : s.IsCastle ? "castle" : s.IsVillage ? "village" : "other",
                    Faction = f?.StringId,
                    X = Text.R1(s.Position.X),
                    Y = Text.R1(s.Position.Y),
                    Gx = Text.R1(s.GatePosition.X),
                    Gy = Text.R1(s.GatePosition.Y),
                    Militia = (int)s.Militia
                };
                if (s.SiegeEvent != null)
                {
                    var camp = s.SiegeEvent.BesiegerCamp;
                    r.Besieger = camp?.LeaderParty?.StringId;
                    r.BesiegedBy = camp?.MapFaction?.StringId;
                }
                if (s.Town != null)
                {
                    PartyBase g = s.Town.GarrisonParty?.Party;
                    r.Garrison = g?.NumberOfHealthyMembers ?? 0;
                    // the game keeps these estimates until the party changes; only the watched realm's tools weigh them, for its
                    // own and its allies' castles and towns (whether a place would hold an assault)
                    // since 0.7.4 for every castle and town (the game keeps these estimates; the view shows an enemy's only where the realm's eyes reach),
                    // for storms run ahead by the "battle odds" question
                    if (g != null) { r.GarrisonStrength = (float)Math.Round(g.EstimatedStrength); r.GarrisonSpread = SpreadOf(g); r.GarrisonTraits = TraitsOf(s.Town.GarrisonParty); }
                    MobileParty militia = s.MilitiaPartyComponent?.MobileParty;
                    if (militia != null && militia.IsActive) { r.MilitiaStrength = (float)Math.Round(militia.Party.EstimatedStrength); r.MilitiaSpread = SpreadOf(militia.Party); r.MilitiaTraits = TraitsOf(militia); }
                    r.WallLevel = s.Town.GetWallLevel();
                    // its food (0.13.19): the store, its most, and what it eats a day under siege (the food model's two eaters)
                    SettlementFoodModel food = Campaign.Current.Models.SettlementFoodModel;
                    r.Food = (float)Math.Round(s.Town.FoodStocks, 1);
                    r.FoodCap = s.Town.FoodStocksUpperLimit();
                    r.FoodPerDay = (float)Math.Round(s.Town.Prosperity / Math.Max(1, food.NumberOfProsperityToEatOneFood)
                                                     + (g?.NumberOfAllMembers ?? 0) / (float)Math.Max(1, food.NumberOfMenOnGarrisonToEatOneFood), 1);
                    // its owning clan (0.13.21, for garrison_floor)
                    r.OwnerClan = s.OwnerClan?.StringId;
                    r.OwnerClanName = s.OwnerClan?.Name?.ToString();
                }
                // 0.25.0 (items 1 and 20): the food its market has for sale, the game's own stored count (a field read, no allocation)
                if ((s.IsTown || s.IsVillage) && s.ItemRoster != null) r.MarketFood = s.ItemRoster.TotalFood;
                if (s.Village != null)
                {
                    r.VillageState = s.Village.VillageState.ToString();
                    r.HitPoints = s.SettlementHitPoints;   // a raid loots the village when this runs out (RaidEventComponent)
                    r.Bound = s.Village.Bound?.StringId;
                }
                snap.Settlements.Add(r);
                snap.SettlementById[r.Id] = r;
                if (f != null && !factions.ContainsKey(f.StringId)) factions[f.StringId] = f;
            }
            long t2 = Perf.Now();

            var live = new List<MobileParty>(4096);
            foreach (MobileParty p in MobileParty.All)
            {
                if (p == null || !p.IsActive) continue;
                PartyRow r = Row(p, p.MapFaction != null && seatIds.Contains(p.MapFaction));
                live.Add(p);
                snap.Parties.Add(r);
                snap.PartyById[r.Id] = r;
                IFaction f = p.MapFaction;
                if (f != null && !factions.ContainsKey(f.StringId)) factions[f.StringId] = f;
            }
            long t2a = Perf.Now();
            Hideouts(snap, hideouts);
            MarchRules(snap);
            Sieges(snap, besieged);
            long t2b = Perf.Now();
            Battles(snap);
            long t3 = Perf.Now();

            foreach (Kingdom k in seats) snap.Seats.Add(new SeatSight { Realm = k.StringId });
            foreach (KeyValuePair<string, IFaction> kv in factions)
            {
                snap.FactionNames[kv.Key] = Names.Faction(kv.Value);
                snap.FactionColors[kv.Key] = kv.Value.Color;
                for (int i = 0; i < seats.Count; i++)
                    if (kv.Value != seats[i] && FactionManager.IsAtWarAgainstFaction(kv.Value, seats[i])) snap.Seats[i].Hostile.Add(kv.Key);
                if (player != null && kv.Value != player && FactionManager.IsAtWarAgainstFaction(kv.Value, player)) snap.HostileToPlayer.Add(kv.Key);
            }

            for (int i = 0; i < seats.Count; i++) Realm(seats[i], snap.Seats[i], snap);
            snap.Roads = RoadsFor(seats.Cast<IFaction>().ToList(), player);
            long t4 = Perf.Now();
            if (withVision)
                for (int i = 0; i < seats.Count; i++)
                {
                    // the sight rule writes into a copy's fields; each realm's goes into its own part
                    Snapshot into = snap.For(snap.Seats[i]);
                    Vision.FactionSees(seats[i], live, into);
                    snap.Seats[i].Sees = into.WatchedSees;
                    snap.Seats[i].Inspected = into.InspectedByWatched;
                    snap.Seats[i].Vision = into.Vision;
                    snap.Seats[i].Hideouts = into.WatchedHideouts;
                }
            if (snap.Seats.Count > 0)
            {
                SeatSight first = snap.Seats[0];
                snap.WatchedSees = first.Sees;
                snap.InspectedByWatched = first.Inspected;
                snap.HostileToWatched = first.Hostile;
                snap.Captives = first.Captives;
                snap.Clans = first.Clans;
                snap.Unled = first.Unled;
                snap.Vision = first.Vision;
                snap.WatchedHideouts = first.Hideouts;
            }
            long t5 = Perf.Now();

            // Names only where someone may read them: lords, the watched realms' and the player's own parties, and anything seen.
            for (int i = 0; i < live.Count; i++)
            {
                PartyRow r = snap.Parties[i];
                if (r.Kind == "lord" || r.SeenByPlayer || r.Faction == snap.PlayerFaction || snap.Seats.Any(x => x.Realm == r.Faction || (x.Sees != null && x.Sees.ContainsKey(r.Id))))
                    r.Name = Names.Party(live[i]);
            }
            long t6 = Perf.Now();
            // kingdoms, settlements, parties (the rows, then the march rules and sieges, then the battles: split in 0.7.4), the realm, sight, names
            snap.PartsMs = new[] { Ms(t0, t1), Ms(t1, t2), Ms(t2, t3), Ms(t3, t4), Ms(t4, t5), Ms(t5, t6), Ms(t2, t2a), Ms(t2a, t2b), Ms(t2b, t3) };
            return snap;
        }

        private static double Ms(long a, long b) => (b - a) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

        // ---------- the game's road distances (0.7.1) ----------

        private static RoadBook _roads;
        private const int Neighbours = 12;

        /// <summary>A new campaign: the road table is copied again at its first hour.</summary>
        public static void ResetRoads() => _roads = null;

        /// <summary>
        /// The game's own road distances (its navigation cache, filled for every pair of holdings when the campaign starts or
        /// read from the map pack's file, so these are lookups, not searches): each holding of the watched realm and of the
        /// player's to every holding, and each holding to its 12 nearest. The first copy is made at load; a holding a realm
        /// gains later gets its row in the next hour's copy. A new book replaces the old, so the worker's copy never changes.
        /// </summary>
        public static RoadBook RoadsFor(IFaction watched, IFaction player) => RoadsFor(watched != null ? new List<IFaction> { watched } : new List<IFaction>(), player);

        /// <summary>The same, for every watched realm (since 0.8).</summary>
        public static RoadBook RoadsFor(List<IFaction> watched, IFaction player)
        {
            try
            {
                MapDistanceModel model = Campaign.Current.Models.MapDistanceModel;
                List<Settlement> all = Settlement.All.Where(x => x != null && !x.IsHideout).ToList();
                var need = new List<Settlement>();
                foreach (Settlement s in all)
                    if ((s.MapFaction != null && watched.Contains(s.MapFaction)) || (player != null && s.MapFaction == player))
                        if (_roads == null || !_roads.HasRow(s.StringId)) need.Add(s);
                if (_roads != null && need.Count == 0) return _roads;
                var book = new RoadBook();
                if (_roads != null)
                    foreach (KeyValuePair<string, Dictionary<string, float>> row in _roads.Rows)
                        foreach (KeyValuePair<string, float> kv in row.Value) book.Set(row.Key, kv.Key, kv.Value);
                else
                    foreach (Settlement a in all)
                        foreach (Settlement b in all.Where(x => x != a).OrderBy(x => x.Position.DistanceSquared(a.Position)).Take(Neighbours))
                            book.Set(a.StringId, b.StringId, Road(model, a, b));
                foreach (Settlement a in need)
                    foreach (Settlement b in all)
                        if (b != a) book.Set(a.StringId, b.StringId, Road(model, a, b));
                Diag.Event("roads", "copied", new { rows = book.Rows.Count, pairs = book.Pairs, new_rows = need.Count });
                return _roads = book;
            }
            catch (Exception e)
            {
                Diag.Swallowed("copying the game's road distances", e);
                return _roads;
            }
        }

        private static float Road(MapDistanceModel model, Settlement a, Settlement b)
        {
            float d = model.GetDistance(a, b, false, false, MobileParty.NavigationType.Default);
            return d >= 0 && d < 1e7f ? Text.R1(d) : float.NaN;
        }

        /// <summary>The holding whose gate the game counts a party's road distances from (the ground it stands on decides).</summary>
        private static string Entrance(MobileParty p)
        {
            try
            {
                PathFaceRecord face = p.CurrentNavigationFace;
                if (!face.IsValid()) return null;
                return Campaign.Current.Models.MapDistanceModel.GetClosestEntranceToFace(face, MobileParty.NavigationType.Default).Item1?.StringId;
            }
            catch (Exception e) { Diag.Swallowed("the game's closest entrance for a party", e); return null; }
        }

        /// <summary>
        /// The watched realm's own records: its lords held prisoner (where, by whom, since when), its clans' influence and
        /// the ruler's clan's gold, and the game's range for calling lords into an army.
        /// </summary>
        private static void Realm(Kingdom watched, SeatSight seat, Snapshot snap)
        {
            snap.CallRange = Campaign.Current.Models.ArmyManagementCalculationModel.MaximumDistanceToCallToArmy;
            foreach (Hero h in watched.AliveLords)
            {
                if (h != null && !h.IsPrisoner && !h.IsChild && h != Hero.MainHero && (h.PartyBelongedTo == null || h.PartyBelongedTo.LeaderHero != h))
                {
                    // Dec 7 (KNOWN-FAULTS 67): a lord of the realm with no party of his own (lately freed, on the run, or in a holding): his look-up says so
                    seat.Unled.Add(new UnledRow
                    {
                        Hero = h.StringId, Name = Names.Hero(h), Holding = h.CurrentSettlement?.StringId,
                        With = h.PartyBelongedTo?.LeaderHero != null ? Names.Hero(h.PartyBelongedTo.LeaderHero) : null,
                        State = h.HeroState == Hero.CharacterStates.Released ? "freed" : h.HeroState == Hero.CharacterStates.Fugitive ? "fugitive" : null
                    });
                    continue;
                }
                if (h == null || !h.IsPrisoner) continue;
                var c = new CaptiveRow { Hero = h.StringId, Name = Names.Hero(h) };
                PartyBase at = h.PartyBelongedToAsPrisoner;
                if (at?.Settlement != null)
                {
                    c.Holding = at.Settlement.StringId;
                    c.Faction = at.Settlement.MapFaction?.StringId;
                    c.X = Text.R1(at.Settlement.Position.X);
                    c.Y = Text.R1(at.Settlement.Position.Y);
                }
                else if (at?.MobileParty != null)
                {
                    MobileParty p = at.MobileParty;
                    // a prisoner inside a holding with the party holding them is in that holding
                    c.Holding = p.CurrentSettlement?.StringId;
                    c.Party = p.StringId;
                    c.PartyLord = p.LeaderHero?.StringId;
                    c.Faction = p.MapFaction?.StringId;
                    c.X = Text.R1(p.Position.X);
                    c.Y = Text.R1(p.Position.Y);
                }
                double since = h.CaptivityStartTime.ToHours;
                if (since > 0 && since <= snap.Hours + 1) c.Since = since;
                seat.Captives.Add(c);
            }
            foreach (Clan cl in watched.Clans)
            {
                if (cl == null || cl.IsEliminated) continue;
                bool ruler = cl == watched.RulingClan;
                // every clan's gold (its leader's) and its day's change by the game's reckoning: the realm's own purses (0.9.4)
                seat.Clans.Add(new ClanRow
                {
                    Id = cl.StringId, Name = Names.Faction(cl), Leader = cl.Leader?.StringId, Influence = (float)Math.Round(cl.Influence),
                    Gold = cl.Leader != null ? cl.Gold : -1, Daily = Purse.DailyOf(cl), Ruler = ruler,
                    RecruitFloor = cl.Leader != null ? (int)Math.Ceiling(Helpers.HeroHelper.StartRecruitingMoneyLimitForClanLeader(cl.Leader)) : 0
                });
            }
        }

        /// <summary>One party as plain numbers. For the watched realm's own lords (own) a few more, which its tools need.</summary>
        public static PartyRow Row(MobileParty p, bool own)
        {
            var r = new PartyRow { Id = p.StringId, X = Text.R1(p.Position.X), Y = Text.R1(p.Position.Y) };
            r.Faction = p.MapFaction?.StringId;
            PartyBase party = p.Party;
            r.Men = party.NumberOfHealthyMembers;
            r.Wounded = party.NumberOfWoundedTotalMembers;
            r.Kind = p.IsLordParty ? "lord" : p.IsCaravan ? "caravan" : p.IsVillager ? "villager" : p.IsBandit ? "bandit"
                   : p.IsGarrison ? "garrison" : p.IsMilitia ? "militia" : "other";
            // the game recomputes a party's strength whenever its roster changes, so only ask where a report needs it
            if (p.IsLordParty || p.IsBandit)
            {
                r.Strength = (float)Math.Round(party.EstimatedStrength);
                r.Spread = SpreadOf(party);
                r.Traits = TraitsOf(p);
            }
            // Dec 7 (KNOWN-FAULTS 15: the realm's lists showed the enemy's caravans, villagers and patrols at "strength 0"): their strength too, the game's own estimate,
            // which it keeps until the party's roster changes (PartyBase.EstimatedStrength checks the roster's version), so a read costs next to nothing on the game's thread
            else if (r.Kind == "caravan" || r.Kind == "villager" || r.Kind == "other") r.Strength = (float)Math.Round(party.EstimatedStrength);
            if (p.IsLordParty) r.Speed = Text.R1(p.LastCalculatedBaseSpeed);   // the speed the game last worked out: a field, not a new sum
            Hero leader = p.LeaderHero;
            if (own && p.IsLordParty)
            {
                r.SizeLimit = party.PartySizeLimit;
                r.FoodDays = p.GetNumDaysForFoodToLast();
                r.FoodItems = p.TotalFoodAtInventory;
                r.FoodEats = Math.Max(0f, -p.FoodChange);
                r.Grain = GrainGifts.Has(p);
                r.GrainComing = GrainGifts.ComingTo(p.LeaderHero);
                r.Clan = leader?.Clan?.StringId;
                if (leader != null) Purse.Fill(r, p);
            }
            r.Leader = leader?.StringId;
            Settlement inside = p.CurrentSettlement;
            r.InSettlement = inside?.StringId;
            r.Entrance = inside != null ? inside.StringId : Entrance(p);
            Army army = p.Army;
            if (army != null)
            {
                r.ArmyLeader = army.LeaderParty?.StringId;
                if (army.LeaderParty == p)
                {
                    r.ArmyMen = army.TotalHealthyMembers;
                    r.ArmyParties = army.Parties.Count;
                    r.ArmyStrength = (float)Math.Round(army.EstimatedStrength);
                    r.ArmyCohesion = (float)Math.Round(army.Cohesion, 1);
                    r.ArmyCohesionPerDay = (float)Math.Round(army.DailyCohesionChange, 2);
                    r.ArmySpread = ArmySpreadOf(army);
                    r.ArmyForces = army.Parties.Where(m => m?.Party != null).Select(TraitsOf).Where(t => t != null).ToList();
                }
                else r.Attached = p.AttachedTo != null;
            }
            int b = (int)p.DefaultBehavior;
            r.Doing = b >= 0 && b < Behaviours.Length ? Behaviours[b] : "?";
            r.TargetSettlement = p.TargetSettlement?.StringId;
            r.TargetParty = p.TargetParty?.StringId;
            r.Besieging = p.BesiegedSettlement?.StringId;
            MapEvent me = p.MapEvent;
            r.InBattle = me != null;
            if (me != null && me.IsRaid) r.Raiding = me.MapEventSettlement?.StringId;
            r.SeenByPlayer = p.IsVisible && !p.IsMainParty;
            r.Spottable = inside == null || leader?.ClanBanner != null
                          || (me != null && me.IsSiegeAssault && party.Side == BattleSideEnum.Attacker);
            // the way and the speed's parts: lords always (their arrival times, 0.7.3), caravans for the dashboard
            if (p.IsLordParty || Settings.Dashboard) Way(p, r, inside == null && me == null && !r.Attached);
            if (p.IsLordParty && !r.Attached) Pace(p, r, leader);
            if (p.IsLordParty)
            {
                r.Morale = (float)Math.Round(p.Morale, 1);
                if (leader != null) { r.Tactics = leader.GetSkillValue(DefaultSkills.Tactics); r.Captain = (float)Math.Round(leader.PowerModifier, 3); }
                // the battle facts (0.19): fields only, no new sums (the slowdown's end, the game's aggressiveness, the last battle's end kept at MapEventEnded)
                if (p.IsDisorganized) r.DisorganizedUntil = Math.Round(p.DisorganizedUntilTime.ToHours, 2);
                r.Aggressiveness = (float)Math.Round(p.Aggressiveness, 3);
                BattleEnds.Fill(r);
                if (RetreatRest.Of(p.StringId, CampaignTime.Now.ToHours) is RetreatRest.Row rest) { r.RestsTill = rest.Until; r.RestsPoke = rest.Poke; }   // an army that has retreated from me
            }
            return r;
        }

        // ---------- the march's parts (0.7.3, GamePace) ----------

        // the game's own cache of a party's base speed: the very sum it moves the party with (MobileParty.CalculateSpeedForPartyUnified)
        private static readonly AccessTools.FieldRef<MobileParty, ExplainedNumber> BaseSpeedField = Field<ExplainedNumber>("_lastCalculatedBaseSpeedExplained");

        /// <summary>
        /// A lord's march, as the parts of the game's speed sum (GamePace): the base number and the base factors from the game's
        /// cache (no new sum: an army's leader's cache pools its parties), the ground under it, its people as TAOM finds it (the
        /// lord's culture, else its realm's, else its owner's: CultureFeatAdapter.ResolvePartyCulture), its scout's ground and
        /// hour perks, the share on foot (Forest Kin needs three quarters), and snowfall where it stands.
        /// </summary>
        private static void Pace(MobileParty p, PartyRow r, Hero leader)
        {
            try
            {
                // the game keeps its cached sum up only while a party moves (MobileParty.CalculateSpeedForPartyUnified, from its Speed): a party in a holding,
                // a siege or a battle, or standing still, gets its sum worked out afresh by the game's own formula (0.21.0, docs/PLAN-ways.md: a lord who
                // recruited 300 footmen in a town still had the speed he walked in with)
                bool still = p.CurrentSettlement != null || p.MapEvent != null || p.BesiegerCamp != null || !p.IsMoving;
                if (still)
                {
                    ExplainedNumber e = Campaign.Current.Models.PartySpeedCalculatingModel.CalculateBaseSpeed(p);
                    r.SpeedBase = (float)Math.Round(e.BaseNumber, 4);
                    r.SpeedFactors = (float)Math.Round(e.SumOfFactors, 4);
                    r.SpeedFresh = true;
                }
                else if (BaseSpeedField != null)
                {
                    ExplainedNumber e = BaseSpeedField(p);
                    r.SpeedBase = (float)Math.Round(e.BaseNumber, 4);
                    r.SpeedFactors = (float)Math.Round(e.SumOfFactors, 4);
                }
                if (FinalSpeedField != null) r.FinalSpeed = (float)Math.Round(FinalSpeedField(p), 4);
                r.Culture = (leader?.Culture ?? p.MapFaction?.Culture ?? p.Owner?.Culture)?.StringId;
                // the scout's ground and hour perks belong to the party wherever it is (0.21.0: a party in a holding marches out with them); the ground
                // under it and the weather matter only on the march (0.7.4: a cost trim; the weather call carries TAOM's own prefix)
                Hero scout = p.EffectiveScout;
                if (scout != null)
                {
                    int perks = 0;
                    if (scout.GetPerkValue(DefaultPerks.Scouting.ForestKin)) perks |= GamePace.PerkForestKin;
                    if (scout.GetPerkValue(DefaultPerks.Scouting.Pathfinder)) perks |= GamePace.PerkPathfinder;
                    if (scout.GetPerkValue(DefaultPerks.Scouting.DesertBorn)) perks |= GamePace.PerkDesertBorn;
                    if (scout.GetPerkValue(DefaultPerks.Scouting.NightRunner)) perks |= GamePace.PerkNightRunner;
                    if (scout.GetPerkValue(DefaultPerks.Scouting.DayTraveler)) perks |= GamePace.PerkDayTraveler;
                    r.ScoutPerks = perks;
                    if ((perks & GamePace.PerkForestKin) != 0)
                    {
                        int all = p.MemberRoster.TotalManCount;
                        r.FootShare = all > 0 ? (float)Math.Round((float)p.Party.NumberOfMenWithoutHorse / all, 3) : 1f;
                    }
                }
                if (r.InSettlement != null) return;
                PathFaceRecord face = p.CurrentNavigationFace;
                if (face.IsValid()) r.Terrain = (int)Campaign.Current.MapSceneWrapper.GetFaceTerrainType(face);
                MapWeatherModel.WeatherEvent w = Campaign.Current.Models.MapWeatherModel.GetWeatherEventInPosition(p.Position.ToVec2());
                r.Snowing = w == MapWeatherModel.WeatherEvent.Snowy || w == MapWeatherModel.WeatherEvent.Blizzard;
            }
            catch (Exception e) { Diag.Swallowed("a lord's speed parts", e); }
        }

        private static string _rulesFor;
        private static Dictionary<string, float[]> _cultureSpeeds;
        private static Dictionary<string, string> _cultureNames;
        private static string _speedModel;
        private static PerkValues _perkValues;

        /// <summary>A new campaign: the marching rules are read again.</summary>
        public static void ResetRules() => _rulesFor = null;

        /// <summary>
        /// The marching rules in force, read once a load: the speed model's name; each people's march bonuses (TAOM's feats as the
        /// game holds them: a feat whose id ends in _forest_speed, _snow_speed, _desert_speed, _plain_speed, _swamp_speed,
        /// _steppe_speed or _night_speed, with its own EffectBonus), only when the model in force is TAOM's, which is what adds
        /// them; and the scout perks' values.
        /// </summary>
        private static void MarchRules(Snapshot snap)
        {
            string key = snap.Campaign + "|" + Bridge.LoadId;
            if (_rulesFor != key)
            {
                _rulesFor = key;
                _speedModel = Campaign.Current.Models.PartySpeedCalculatingModel?.GetType().FullName;
                _cultureSpeeds = null;
                try
                {
                    if (_speedModel != null && _speedModel.IndexOf("Taom", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        var table = new Dictionary<string, float[]>();
                        var names = new Dictionary<string, string>();
                        foreach (CultureObject c in TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObjectTypeList<CultureObject>())
                        {
                            if (c == null) continue;
                            float[] f = null;
                            foreach (FeatObject feat in c.GetCulturalFeats())
                            {
                                int kind = FeatKind(feat?.StringId);
                                if (kind <= 0) continue;
                                if (f == null) f = new float[GamePace.Kinds];
                                f[kind] += feat.EffectBonus;
                            }
                            if (f != null) { table[c.StringId] = f; names[c.StringId] = c.Name?.ToString() ?? c.StringId; }
                        }
                        _cultureSpeeds = table;
                        _cultureNames = names;
                    }
                    _perkValues = new PerkValues
                    {
                        ForestKin = DefaultPerks.Scouting.ForestKin.PrimaryBonus, Pathfinder = DefaultPerks.Scouting.Pathfinder.PrimaryBonus,
                        DesertBorn = DefaultPerks.Scouting.DesertBorn.PrimaryBonus, NightRunner = DefaultPerks.Scouting.NightRunner.PrimaryBonus,
                        DayTraveler = DefaultPerks.Scouting.DayTraveler.PrimaryBonus
                    };
                    Diag.Event("march", "rules", new { model = _speedModel, peoples = _cultureSpeeds?.Count ?? 0, bonuses = _cultureSpeeds?.ToDictionary(kv => kv.Key, kv => string.Join(" ", kv.Value.Select(v => v.ToString("0.##")))) });
                }
                catch (Exception e) { Diag.Swallowed("reading the marching rules in force", e); }
            }
            snap.SpeedModel = _speedModel;
            snap.CultureSpeeds = _cultureSpeeds;
            snap.CultureNames = _cultureNames;
            snap.PerkValues = _perkValues;
        }

        private static int FeatKind(string id)
        {
            if (id == null) return 0;
            if (id.EndsWith("_forest_speed", StringComparison.Ordinal)) return GamePace.KindForest;
            if (id.EndsWith("_snow_speed", StringComparison.Ordinal)) return GamePace.KindSnow;
            if (id.EndsWith("_desert_speed", StringComparison.Ordinal)) return GamePace.KindDesert;
            if (id.EndsWith("_plain_speed", StringComparison.Ordinal)) return GamePace.KindPlain;
            if (id.EndsWith("_swamp_speed", StringComparison.Ordinal)) return GamePace.KindSwamp;
            if (id.EndsWith("_steppe_speed", StringComparison.Ordinal)) return GamePace.KindSteppe;
            if (id.EndsWith("_night_speed", StringComparison.Ordinal)) return GamePace.KindNight;
            return 0;
        }

        // ---------- sieges and battles (0.7.3, Forecast) ----------

        private static readonly SiegeEngineType[] Buildable = { DefaultSiegeEngineTypes.Ram, DefaultSiegeEngineTypes.SiegeTower, DefaultSiegeEngineTypes.Ballista, DefaultSiegeEngineTypes.Onager, DefaultSiegeEngineTypes.Trebuchet,
                                                                   DefaultSiegeEngineTypes.FireOnager, DefaultSiegeEngineTypes.FireBallista };
        // the defenders' throwing engines, and the besiegers', whose numbers the siege clock runs (0.20.0)
        private static readonly SiegeEngineType[] DefenderKinds = { DefaultSiegeEngineTypes.Catapult, DefaultSiegeEngineTypes.FireCatapult, DefaultSiegeEngineTypes.Ballista, DefaultSiegeEngineTypes.FireBallista };
        private static readonly SiegeEngineType[] AttackerRanged = { DefaultSiegeEngineTypes.Trebuchet, DefaultSiegeEngineTypes.Onager, DefaultSiegeEngineTypes.FireOnager, DefaultSiegeEngineTypes.Ballista, DefaultSiegeEngineTypes.FireBallista };

        /// <summary>
        /// Every siege on the map as the game runs it: the camp's preparations and engines, each engine type's building rate by
        /// the model in force (GetConstructionProgressPerHour: the camp's men, its engineer, the pack's mods), the numbers of
        /// the game's storm test (StartingAssaultOnBesiegedSettlementIsLogical: the defenders inside it counts, the besiegers,
        /// the walls' worth now, the engines built, the most advanced unfinished one), and the place's food.
        /// </summary>
        /// <summary>A hideout's name in words, worked out once per hideout: the game names many alike ("Hideout"), so with the nearest town, castle or village.</summary>
        private static readonly Dictionary<string, string> HideoutNames = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>
        /// Every bandit hideout and the bands inside it this hour (module 0.33.0): the bands' rows are already copied (every active party is), so this only adds them
        /// up by the hideout they sit in. An empty hideout is copied too, with no bands, so a realm that looks at it knows it is clear.
        /// </summary>
        private static void Hideouts(Snapshot snap, List<Settlement> hideouts)
        {
            foreach (Settlement s in hideouts)
            {
                if (!HideoutNames.TryGetValue(s.StringId, out string name))
                {
                    Settlement near = null;
                    float best = float.MaxValue;
                    foreach (Settlement o in Settlement.All)
                    {
                        if (o == null || o.IsHideout || !(o.IsTown || o.IsCastle || o.IsVillage)) continue;
                        float d = o.Position.DistanceSquared(s.Position);
                        if (d < best) { best = d; near = o; }
                    }
                    string own = Names.Settlement(s);
                    if (string.IsNullOrEmpty(own)) own = "bandit hideout";
                    if (own.IndexOf("hideout", StringComparison.OrdinalIgnoreCase) < 0 && own.IndexOf("camp", StringComparison.OrdinalIgnoreCase) < 0) own += " (a bandit hideout)";
                    name = near != null ? "the " + own + " near " + Names.Settlement(near) : "the " + own;
                    if (name.StartsWith("the the ", StringComparison.OrdinalIgnoreCase)) name = name.Substring(4);
                    HideoutNames[s.StringId] = name;
                }
                var row = new HideoutRow
                {
                    Id = s.StringId,
                    Name = name,
                    X = Text.R1(s.GatePosition.X != 0 || s.GatePosition.Y != 0 ? s.GatePosition.X : s.Position.X),
                    Y = Text.R1(s.GatePosition.X != 0 || s.GatePosition.Y != 0 ? s.GatePosition.Y : s.Position.Y)
                };
                foreach (MobileParty p in s.Parties)
                {
                    if (p == null || !p.IsActive || !(p.IsBandit || p.IsBanditBossParty) || !snap.PartyById.TryGetValue(p.StringId, out PartyRow b)) continue;
                    row.Bands++;
                    row.Men += b.Men;
                    row.Strength += b.Strength > 0 ? b.Strength : (float)Math.Round(p.Party.EstimatedStrength);
                    if (row.Faction == null) row.Faction = b.Faction;
                }
                snap.Hideouts.Add(row);
                snap.HideoutById[row.Id] = row;
            }
        }

        private static void Sieges(Snapshot snap, List<Settlement> besieged)
        {
            if (besieged.Count == 0) return;
            SiegeEventModel sm = Campaign.Current.Models.SiegeEventModel;
            CombatSimulationModel cm = Campaign.Current.Models.CombatSimulationModel;
            foreach (Settlement s in besieged)
            {
                try
                {
                    SiegeEvent ev = s.SiegeEvent;
                    BesiegerCamp camp = ev?.BesiegerCamp;
                    if (camp == null || s.Town == null) continue;
                    var g = new SiegeRow
                    {
                        Settlement = s.StringId, Besieger = camp.LeaderParty?.StringId, BesiegerFaction = camp.MapFaction?.StringId,
                        Strategy = camp.SiegeStrategy?.StringId, StartHours = Math.Round(ev.SiegeStartTime.ToHours, 2), WallLevel = s.Town.GetWallLevel()
                    };
                    SiegeEvent.SiegeEnginesContainer engines = camp.SiegeEngines;
                    if (engines != null)
                    {
                        g.Prep = (float)Math.Round(engines.SiegePreparations?.Progress ?? 0f, 4);
                        g.PrepRate = sm.GetConstructionProgressPerHour(DefaultSiegeEngineTypes.Preparations, ev, camp);
                        CopyEngines(engines, g.Engines);
                    }
                    foreach (SiegeEngineType t in Buildable) g.Rates[t.StringId] = (float)Math.Round(sm.GetConstructionProgressPerHour(t, ev, camp), 5);
                    MBReadOnlyList<float> walls = s.SettlementWallSectionHitPointsRatioList;
                    if (walls != null && walls.Count > 0) { g.WallShare = (float)Math.Round(walls.Average(), 3); g.WallsDown = s.SettlementTotalWallHitPoints < 1e-5f; }
                    g.Advantage = (float)Math.Round(cm.GetSettlementAdvantage(s), 4);
                    g.Built = cm.GetNumberOfEquipmentsBuilt(s);
                    g.MaxProgress = (float)Math.Round(cm.GetMaximumSiegeEquipmentProgress(s), 4);
                    // the storm test's defenders: the parties inside it counts (lords not shy of a fight, the militia, the garrison)
                    bool playerInside = MobileParty.MainParty?.CurrentSettlement == s;
                    float d = 0, a = 0;
                    int dMen = 0, aMen = 0;
                    double aMorale = 0;
                    // module 0.27.3: each side's men by troop power, party by party
                    var dParts = new List<(float[], double, double)>();
                    var aParts = new List<(float[], double, double)>();
                    foreach (PartyBase x in s.GetInvolvedPartiesForEventType())
                        if (x.IsMobile && x.MobileParty.CurrentSettlement == s && (x.MobileParty.Aggressiveness > 0.01f || x.MobileParty.IsMilitia || x.MobileParty.IsGarrison))
                        {
                            float xs = (playerInside ? 0.5f : 1f) * x.CalculateCurrentStrength();
                            d += xs;
                            dMen += x.NumberOfHealthyMembers;
                            dParts.Add((SpreadOf(x), x.NumberOfHealthyMembers, xs));
                            g.DefenderForces.Add(new ForceRow { Party = x.MobileParty.StringId, Faction = x.MapFaction?.StringId, T = TraitsOf(x.MobileParty) });
                        }
                    foreach (PartyBase x in camp.GetInvolvedPartiesForEventType())
                    {
                        float xs = x.CalculateCurrentStrength();
                        a += xs;
                        aMen += x.NumberOfHealthyMembers;
                        if (x.IsMobile) aMorale += x.MobileParty.Morale * x.NumberOfHealthyMembers;
                        aParts.Add((SpreadOf(x), x.NumberOfHealthyMembers, xs));
                        if (x.IsMobile) g.AttackerForces.Add(new ForceRow { Party = x.MobileParty.StringId, Faction = x.MapFaction?.StringId, T = TraitsOf(x.MobileParty) });
                    }
                    g.DefenderSpread = TroopSpread.Combine(dParts);
                    g.AttackerSpread = TroopSpread.Combine(aParts);
                    g.AttackerMen = aMen;
                    g.DefenderMen = dMen;
                    g.AttackerMorale = aMen > 0 ? (float)Math.Round(aMorale / aMen, 1) : 50f;
                    g.Defenders = (float)Math.Round(d, 1);
                    g.Attackers = (float)Math.Round(a, 1);
                    g.PlayerInside = playerInside;
                    PartyBase garrison = s.Town.GarrisonParty?.Party;
                    if (garrison != null)
                    {
                        g.GarrisonPower = (float)Math.Round((playerInside ? 0.5f : 1f) * garrison.CalculateCurrentStrength(), 1);
                        g.GarrisonRegulars = garrison.MemberRoster.TotalRegulars;
                        g.GarrisonWounded = garrison.MemberRoster.TotalWoundedRegulars;
                    }
                    g.Food = (float)Math.Round(s.Town.FoodStocks, 1);
                    g.FoodChange = (float)Math.Round(s.Town.FoodChange, 2);
                    g.FoodCap = s.Town.FoodStocksUpperLimit();
                    g.Starving = s.Town.FoodStocks <= 0;
                    // the lords' food inside, which the place draws on once its own runs out (0.19.5)
                    if (Settings.SiegeFood) { SiegeFood.Inside(s, out float lordsFood, out float lordsEat); g.LordsFood = lordsFood; g.LordsEat = lordsEat; }
                    Army army = camp.LeaderParty?.Army;
                    if (army != null) { g.Cohesion = (float)Math.Round(army.Cohesion, 2); g.CohesionPerDay = (float)Math.Round(army.DailyCohesionChange, 2); }
                    g.Storming = s.Party?.MapEvent != null && s.Party.MapEvent.IsSiegeAssault;
                    // 0.31.3: any battle at the siege, the camp's leader's too (a relief's attack on the camp need not take in the place's party)
                    MapEvent atCamp = s.Party?.MapEvent ?? camp.LeaderParty?.MapEvent;
                    g.CampBattle = atCamp == null ? null : atCamp.IsSiegeAssault ? "storm" : atCamp.IsSallyOut ? "sally" : "outside";
                    // 0.20.0: the wall stretches, the defenders' engines, every throwing engine's numbers, and how the camp chooses its engines (SiegeDrill)
                    if (walls != null) foreach (float w in walls) g.WallSections.Add((float)Math.Round(w, 4));
                    g.WallSectionHp = (float)Math.Round(s.MaxHitPointsOfOneWallSection);
                    try
                    {
                        CopyEngines(s.SiegeEngines, g.DefEngines);
                        g.DefStrategy = s.SiegeStrategy?.StringId;
                        foreach (SiegeEngineType t in DefenderKinds) g.DefRates[t.StringId] = (float)Math.Round(sm.GetConstructionProgressPerHour(t, ev, s), 5);
                        foreach (SiegeEngineType t in AttackerRanged) g.Stats["a:" + t.StringId] = EngineStats(sm, ev, s, t, BattleSideEnum.Attacker);
                        foreach (SiegeEngineType t in DefenderKinds) g.Stats["d:" + t.StringId] = EngineStats(sm, ev, s, t, BattleSideEnum.Defender);
                    }
                    catch (Exception e) { Diag.Swallowed("copying a siege's engines", e); }
                    MobileParty lead = camp.LeaderParty;
                    DrillRule rule = SiegeDrill.For(lead?.StringId);
                    g.Drill = !Settings.SiegeDrill || !GameHooks.DrillInstalled ? "off" : lead == MobileParty.MainParty || camp.SiegeStrategy == DefaultSiegeStrategies.Custom ? "player"
                              : rule.Mode == 0 ? "game" : rule.Mode == 2 ? "rams" : "drill";
                    g.DrillTrebuchets = rule.Trebuchets;
                    g.DrillFire = rule.Fire;
                    g.RolledOut = SiegeDrillGame.IsRolledOut(ev);
                    g.PlayerCamp = SiegeDrillGame.PlayerBesieges(ev);
                    snap.Sieges.Add(g);
                }
                catch (Exception e) { Diag.Swallowed("copying a siege's clock", e); }
            }
        }

        /// <summary>A side's engines: in their spots (with the spot) and in reserve.</summary>
        private static void CopyEngines(SiegeEvent.SiegeEnginesContainer engines, List<EngineRow> into)
        {
            if (engines == null) return;
            for (int i = 0; i < engines.DeployedMeleeSiegeEngines.Length; i++)
            {
                SiegeEvent.SiegeEngineConstructionProgress e = engines.DeployedMeleeSiegeEngines[i];
                if (e?.SiegeEngine != null) into.Add(new EngineRow { Type = e.SiegeEngine.StringId, Progress = (float)Math.Round(e.Progress, 4), Hitpoints = (float)Math.Round(e.Hitpoints), Slot = i, Redeploy = (float)Math.Round(e.RedeploymentProgress, 3) });
            }
            for (int i = 0; i < engines.DeployedRangedSiegeEngines.Length; i++)
            {
                SiegeEvent.SiegeEngineConstructionProgress e = engines.DeployedRangedSiegeEngines[i];
                if (e?.SiegeEngine != null) into.Add(new EngineRow { Type = e.SiegeEngine.StringId, Progress = (float)Math.Round(e.Progress, 4), Hitpoints = (float)Math.Round(e.Hitpoints), Slot = i, Ranged = true, Redeploy = (float)Math.Round(e.RedeploymentProgress, 3) });
            }
            foreach (SiegeEvent.SiegeEngineConstructionProgress e in engines.ReservedSiegeEngines)
                if (e?.SiegeEngine != null) into.Add(new EngineRow { Type = e.SiegeEngine.StringId, Progress = (float)Math.Round(e.Progress, 4), Hitpoints = (float)Math.Round(e.Hitpoints), Reserve = true, Ranged = e.SiegeEngine.IsRanged, Redeploy = 0f });
        }

        /// <summary>One throwing engine's numbers by the model in force (perks counted): damage to a wall and to an engine, chances to hit each, hit points, minutes between shots.</summary>
        private static float[] EngineStats(SiegeEventModel sm, SiegeEvent ev, Settlement s, SiegeEngineType t, BattleSideEnum side)
        {
            return new[]
            {
                (float)Math.Round(sm.GetSiegeEngineDamage(ev, side, t, SiegeBombardTargets.Wall), 1),
                (float)Math.Round(sm.GetSiegeEngineDamage(ev, side, t, SiegeBombardTargets.RangedEngines), 1),
                (float)Math.Round(sm.GetSiegeEngineHitChance(t, side, SiegeBombardTargets.Wall, s.Town), 3),
                (float)Math.Round(sm.GetSiegeEngineHitChance(t, side, SiegeBombardTargets.RangedEngines, s.Town), 3),
                (float)Math.Round(sm.GetSiegeEngineHitPoints(ev, t, side), 1),
                sm.GetRangedSiegeEngineReloadTime(ev, side, t)
            };
        }

        /// <summary>
        /// Every battle with a lord or a holding in it: its kind, place and start, and each side's healthy men, losses, mean troop
        /// power by the model in force (MilitaryPowerModel.GetTroopPower, with the side's leader's modifier and the battle's
        /// context), battle advantage (GetBattleAdvantage) and morale weighted by men.
        /// </summary>
        private static void Battles(Snapshot snap)
        {
            MBReadOnlyList<MapEvent> all = Campaign.Current.MapEventManager?.MapEvents;
            if (all == null) return;
            CombatSimulationModel cm = Campaign.Current.Models.CombatSimulationModel;
            // a troop's power for a side and a battle's context, asked of the model once an hour (0.7.4: a cost trim; parties share troop types)
            var power = new Dictionary<(CharacterObject, BattleSideEnum, int, float), float>();
            foreach (MapEvent me in all)
            {
                try
                {
                    if (me == null || me.IsFinalized) continue;
                    bool lords = me.InvolvedParties.Any(x => x.IsMobile && x.MobileParty.IsLordParty);
                    Settlement at = me.MapEventSettlement;
                    if (!lords && (at == null || !at.IsFortification)) continue;
                    var b = new BattleRow
                    {
                        Kind = me.IsSiegeAssault ? "siege" : me.IsSallyOut ? "sally" : me.IsSiegeOutside ? "siege_outside" : me.IsRaid ? "raid" : me.IsFieldBattle ? "field" : me.EventType.ToString().ToLowerInvariant(),
                        Settlement = at?.StringId, Town = at != null && at.IsTown, X = Text.R1(me.Position.X), Y = Text.R1(me.Position.Y),
                        StartHours = Math.Round(me.BattleStartTime.ToHours, 2), Retreating = me.RetreatingSide == BattleSideEnum.None ? null : me.RetreatingSide.ToString().ToLowerInvariant()
                    };
                    b.Key = (me.AttackerSide.LeaderParty?.Id ?? "?") + "@" + b.StartHours.ToString("0.00", Text.Inv);
                    if (at != null && at.IsFortification) b.SettlementAdvantage = (float)Math.Round(cm.GetSettlementAdvantage(at), 4);
                    cm.GetBattleAdvantage(me, out ExplainedNumber defAdv, out ExplainedNumber attAdv);
                    Side(me, me.AttackerSide, BattleSideEnum.Attacker, b.Attackers, attAdv.ResultNumber, power);
                    Side(me, me.DefenderSide, BattleSideEnum.Defender, b.Defenders, defAdv.ResultNumber, power);
                    snap.Battles.Add(b);
                }
                catch (Exception e) { Diag.Swallowed("copying a battle's clock", e); }
            }
        }

        private static void Side(MapEvent me, MapEventSide side, BattleSideEnum which, BattleSideRow row, float advantage, Dictionary<(CharacterObject, BattleSideEnum, int, float), float> cache)
        {
            MilitaryPowerModel pm = Campaign.Current.Models.MilitaryPowerModel;
            PartyBase leader = side.LeaderParty;
            row.Leader = leader?.MobileParty?.StringId ?? leader?.Settlement?.StringId;
            row.Faction = side.MapFaction?.StringId;
            row.SettlementLed = leader != null && !leader.IsMobile;
            row.Advantage = (float)Math.Round(advantage, 4);
            row.Casualties = side.TroopCasualties;
            row.StartHealthy = side.HealthyTroopCountAtMapEventStart;
            float modifier = leader?.LeaderHero != null ? pm.GetPowerModifierOfHero(leader.LeaderHero) : 0f;
            double power = 0, moraleSum = 0;
            int healthy = 0, wounded = 0, moraleMen = 0;
            var spread = new List<KeyValuePair<float, double>>();
            foreach (MapEventParty mp in side.Parties)
            {
                PartyBase pb = mp.Party;
                if (pb == null) continue;
                if (pb.IsMobile)
                {
                    row.Parties.Add(pb.MobileParty.StringId);
                    row.Forces.Add(new ForceRow { Party = pb.MobileParty.StringId, Faction = pb.MapFaction?.StringId, T = TraitsOf(pb.MobileParty) });
                }
                int partyHealthy = 0;
                foreach (TroopRosterElement el in pb.MemberRoster.GetTroopRoster())
                {
                    int n = el.Number - el.WoundedNumber;
                    if (n <= 0 || el.Character == null) continue;
                    var key = (el.Character, which, (int)me.SimulationContext, modifier);
                    if (!cache.TryGetValue(key, out float tp)) cache[key] = tp = pm.GetTroopPower(el.Character, which, me.SimulationContext, modifier);
                    power += n * tp;
                    spread.Add(new KeyValuePair<float, double>(tp, n));
                    partyHealthy += n;
                    wounded += el.WoundedNumber;
                }
                healthy += partyHealthy;
                if (pb.IsMobile && partyHealthy > 0) { moraleSum += pb.MobileParty.Morale * partyHealthy; moraleMen += partyHealthy; }
            }
            row.Healthy = healthy;
            row.Wounded = wounded;
            row.Power = healthy > 0 ? (float)Math.Round(power / healthy, 4) : 1f;
            row.Spread = TroopSpread.Pack(spread);
            row.Morale = moraleMen > 0 ? (float)Math.Round(moraleSum / moraleMen, 1) : 50f;
        }

        // ---------- each party's men by troop power (module 0.27.3, Common.TroopSpread) ----------

        // a rank's power (the game's GetDefaultTroopPower: tier, mounted, hero), and each party's spread kept until its roster changes (TroopRoster.VersionNo);
        // both belong to one campaign session (game thread only)
        private static readonly Dictionary<CharacterObject, float> RankPower = new Dictionary<CharacterObject, float>();
        private static readonly Dictionary<PartyBase, KeyValuePair<int, float[]>> PartySpreads = new Dictionary<PartyBase, KeyValuePair<int, float[]>>();
        private static readonly List<KeyValuePair<float, double>> SpreadWork = new List<KeyValuePair<float, double>>();
        private static Campaign _spreadsOf;

        /// <summary>
        /// A party's healthy men by troop power. A troop's power in battle is its rank's (GetDefaultTroopPower) times one factor for the whole party (its leader's
        /// captain bonus, the battle's ground: DefaultMilitaryPowerModel.GetTroopPower), so the rank's power gives the spread's shape. Null for no healthy men.
        /// </summary>
        internal static float[] SpreadOf(PartyBase pb)
        {
            TroopRoster ros = pb?.MemberRoster;
            if (ros == null) return null;
            if (!ReferenceEquals(_spreadsOf, Campaign.Current)) { RankPower.Clear(); PartySpreads.Clear(); _spreadsOf = Campaign.Current; }
            int ver = ros.VersionNo;
            if (PartySpreads.TryGetValue(pb, out KeyValuePair<int, float[]> kept) && kept.Key == ver) return kept.Value;
            MilitaryPowerModel pm = Campaign.Current.Models.MilitaryPowerModel;
            SpreadWork.Clear();
            for (int i = 0; i < ros.Count; i++)
            {
                CharacterObject c = ros.GetCharacterAtIndex(i);
                if (c == null) continue;
                int n = ros.GetElementNumber(i) - ros.GetElementWoundedNumber(i);
                if (n <= 0) continue;
                float p;
                if (c.IsHero) p = pm.GetDefaultTroopPower(c);
                else if (!RankPower.TryGetValue(c, out p)) RankPower[c] = p = pm.GetDefaultTroopPower(c);
                SpreadWork.Add(new KeyValuePair<float, double>(p, n));
            }
            float[] spread = TroopSpread.Pack(SpreadWork);
            if (PartySpreads.Count > 4000) PartySpreads.Clear();
            PartySpreads[pb] = new KeyValuePair<int, float[]>(ver, spread);
            return spread;
        }

        // ---------- each party's traits for the commanders' perks on each blow (module 0.27.4, Common.ForceTraits) ----------

        private sealed class KeptTraits
        {
            public int Version, Day;
            public Hero Leader;
            public bool LeadsArmy;
            public float[] Base;
        }

        // the slow part of a party's traits (its men's shares, its perks), kept until its roster, its leader, its army or the day changes; one campaign session (game thread only)
        private static readonly Dictionary<MobileParty, KeptTraits> PartyTraits = new Dictionary<MobileParty, KeptTraits>();
        private static Campaign _traitsOf;
        private static (int I, PerkObject P, bool Second)[] _blowPerks;

        // the perks on a blow the game counts for a party (CalculateSimulationDamagePerkEffects): a party has one when MobileParty.HasPerk says so for the role the
        // bonus uses (the leader's for most, any hero in it for Besieged), its value the perk's own
        private static (int I, PerkObject P, bool Second)[] BlowPerks() => _blowPerks ?? (_blowPerks = new[]
        {
            (ForceTraits.Coach, DefaultPerks.Tactics.Coaching, false), (ForceTraits.Encircle, DefaultPerks.Tactics.Encirclement, false),
            (ForceTraits.Outnumbered, DefaultPerks.Tactics.Counteroffensive, true), (ForceTraits.FieldDefence, DefaultPerks.Tactics.Counteroffensive, false),
            (ForceTraits.Open, DefaultPerks.Tactics.DecisiveBattle, false), (ForceTraits.Forest, DefaultPerks.Tactics.ExtendedSkirmish, false),
            (ForceTraits.Tight, DefaultPerks.Tactics.TightFormations, false), (ForceTraits.Loose, DefaultPerks.Tactics.LooseFormations, false),
            (ForceTraits.Elite, DefaultPerks.Tactics.EliteReserves, false), (ForceTraits.LawKeeper, DefaultPerks.Tactics.LawKeeper, false),
            (ForceTraits.Storm, DefaultPerks.Tactics.Besieged, false), (ForceTraits.Vanguard, DefaultPerks.Scouting.Vanguard, false),
            (ForceTraits.VanguardSally, DefaultPerks.Scouting.Vanguard, true), (ForceTraits.Rearguard, DefaultPerks.Scouting.Rearguard, true)
        });

        /// <summary>
        /// A party's traits now: its healthy men and the ground under it fresh each hour, its men's shares (infantry, mounted, ranged, tier 3 and up) and its perks'
        /// bonuses on a blow kept until its roster, leader, army or day changes; for an army's leader with a leader hero, Tactical Mastery's epic bonus (its Tactics
        /// above the epic floor). Null for no party.
        /// </summary>
        internal static float[] TraitsOf(MobileParty p)
        {
            if (p?.Party == null || p.MemberRoster == null) return null;
            try
            {
                if (!ReferenceEquals(_traitsOf, Campaign.Current)) { PartyTraits.Clear(); _traitsOf = Campaign.Current; }
                TroopRoster ros = p.MemberRoster;
                Hero leader = p.LeaderHero;
                bool leads = p.Army != null && p.Army.LeaderParty == p;
                int day = (int)(CampaignTime.Now.ToHours / 24);
                if (!PartyTraits.TryGetValue(p, out KeptTraits k) || k.Version != ros.VersionNo || k.Leader != leader || k.LeadsArmy != leads || k.Day != day)
                {
                    var f = new float[ForceTraits.Length];
                    int all = 0, inf = 0, mnt = 0, rng = 0, vet = 0;
                    for (int i = 0; i < ros.Count; i++)
                    {
                        CharacterObject c = ros.GetCharacterAtIndex(i);
                        if (c == null) continue;
                        int n = ros.GetElementNumber(i) - ros.GetElementWoundedNumber(i);
                        if (n <= 0) continue;
                        all += n;
                        if (c.IsInfantry) inf += n;
                        if (c.IsMounted) mnt += n;
                        if (c.IsRanged) rng += n;
                        if (c.Tier >= 3) vet += n;
                    }
                    if (all > 0)
                    {
                        f[ForceTraits.Infantry] = (float)Math.Round((double)inf / all, 3);
                        f[ForceTraits.Mounted] = (float)Math.Round((double)mnt / all, 3);
                        f[ForceTraits.Ranged] = (float)Math.Round((double)rng / all, 3);
                        f[ForceTraits.Veterans] = (float)Math.Round((double)vet / all, 3);
                    }
                    f[ForceTraits.Bandit] = p.IsBandit ? 1 : 0;
                    bool any = false;
                    foreach (var (i, perk, second) in BlowPerks())
                        if (perk != null && p.HasPerk(perk, second)) { f[i] = second ? perk.SecondaryBonus : perk.PrimaryBonus; any = true; }
                    PerkObject mastery = DefaultPerks.Tactics.TacticalMastery;
                    if (leads && leader != null && mastery != null && leader.GetPerkValue(mastery))
                    {
                        int skill = leader.GetSkillValue(DefaultSkills.Tactics), floor = Campaign.Current.Models.CharacterDevelopmentModel.MinSkillRequiredForEpicPerkBonus;
                        if (skill > floor) { f[ForceTraits.Mastery] = mastery.PrimaryBonus * (skill - floor); any = true; }
                    }
                    f[ForceTraits.Led] = leader != null || any ? 1 : 0;
                    k = new KeptTraits { Version = ros.VersionNo, Day = day, Leader = leader, LeadsArmy = leads, Base = f };
                    if (PartyTraits.Count > 4000) PartyTraits.Clear();
                    PartyTraits[p] = k;
                }
                var t = (float[])k.Base.Clone();
                t[ForceTraits.Men] = p.Party.NumberOfHealthyMembers;
                PathFaceRecord face = p.CurrentNavigationFace;
                if (face.IsValid())
                {
                    TerrainType tt = Campaign.Current.MapSceneWrapper.GetFaceTerrainType(face);
                    t[ForceTraits.Ground] = tt == TerrainType.Plain || tt == TerrainType.Steppe || tt == TerrainType.Desert ? ForceTraits.GroundOpen
                                          : tt == TerrainType.Forest || tt == TerrainType.Snow ? ForceTraits.GroundForest : ForceTraits.GroundOther;
                }
                return t;
            }
            catch (Exception e) { Diag.Swallowed("a party's battle traits", e); return null; }
        }

        /// <summary>An army's healthy men by troop power: each of its parties' spread at its own men and strength.</summary>
        private static float[] ArmySpreadOf(Army army)
        {
            var parts = new List<(float[], double, double)>();
            foreach (MobileParty m in army.Parties)
                if (m?.Party != null) parts.Add((SpreadOf(m.Party), m.Party.NumberOfHealthyMembers, m.Party.EstimatedStrength));
            return TroopSpread.Combine(parts);
        }

        // the game keeps whether a party is walking its planned way, and its speed with the ground counted, in fields of its own
        private static readonly AccessTools.FieldRef<MobileParty, bool> PathModeField = Field<bool>("_pathMode");
        private static readonly AccessTools.FieldRef<MobileParty, float> FinalSpeedField = Field<float>("_lastCalculatedSpeed");
        /// <summary>The whole of the game's planned way (a NavigationPath holds 128 corners), so a march's arrival is reckoned to its end.</summary>
        public const int MostRoutePoints = 128;

        private static AccessTools.FieldRef<MobileParty, T> Field<T>(string name)
        {
            try { return AccessTools.FieldRefAccess<MobileParty, T>(name); }
            catch (Exception e) { Diag.Swallowed("finding MobileParty." + name, e); return null; }
        }

        /// <summary>Both of the game's fields the dashboard reads were found (the self-check).</summary>
        public static string WayFieldsProblem => PathModeField == null || FinalSpeedField == null
            ? "MobileParty." + (PathModeField == null ? "_pathMode" : "_lastCalculatedSpeed") + " was not found, so the dashboard shows no planned ways"
            : BaseSpeedField == null ? "MobileParty._lastCalculatedBaseSpeedExplained was not found, so march times use the speed number alone (0.7.3)" : null;

        /// <summary>
        /// Where a party walks to, and, for a lord or caravan on the march, the corners still ahead of the way the game planned
        /// for it (MobileParty.Path from PathBegin, which it walks corner by corner while _pathMode is on). Plain copies only.
        /// </summary>
        private static void Way(MobileParty p, PartyRow r, bool marching)
        {
            CampaignVec2 to = p.MoveTargetPoint;
            r.Tx = Text.R1(to.X);
            r.Ty = Text.R1(to.Y);
            if (p.IsLordParty && FinalSpeedField != null) r.FinalSpeed = (float)Math.Round(FinalSpeedField(p), 4);
            if (!marching || !(p.IsLordParty || p.IsCaravan)) return;
            float dx = to.X - p.Position.X, dy = to.Y - p.Position.Y;
            if (dx * dx + dy * dy < 0.25f) return;
            NavigationPath path = p.Path;
            int begin = p.PathBegin;
            bool walking = PathModeField != null ? PathModeField(p) : path != null && path.Size > begin;
            if (!walking || path == null || path.Size <= begin || path.PathPoints == null) { r.Straight = true; return; }
            int n = Math.Min(path.Size - begin, MostRoutePoints);
            var pts = new float[n * 2];
            for (int k = 0; k < n; k++)
            {
                Vec2 v = path.PathPoints[begin + k];
                pts[2 * k] = Text.R1(v.x);
                pts[2 * k + 1] = Text.R1(v.y);
            }
            r.Route = pts;
        }

        public static string DateText()
        {
            try { return CampaignTime.Now.ToString(); }
            catch (Exception e) { Diag.Swallowed("the game's date text", e); return ""; }
        }
    }
}
