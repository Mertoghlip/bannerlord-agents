using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.ComponentInterfaces;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Siege;
using TaleWorlds.Core;
using TaleWorlds.ObjectSystem;

namespace BannerlordAgents
{
    /// <summary>
    /// How a camp of the agents' or the lieutenant's chooses its siege engines (0.20.0), set by besiege's engines settings and read on the game's
    /// thread by the drill. A camp with no rule here follows the default drill.
    /// </summary>
    internal sealed class DrillRule
    {
        /// <summary>0 the game's own strategy; 1 the siege drill; 2 rams and towers only.</summary>
        public int Mode = 1;
        /// <summary>With the drill: how many trebuchets to mass in reserve before they roll out together (1 to 4).</summary>
        public int Trebuchets = 4;
        /// <summary>With the drill and the human player defending in person: swap the trebuchets one by one for fire onagers once his engines are silenced.</summary>
        public bool Fire = true;
        /// <summary>By the last hour's picture this lord decides at his camp (Runner.Decider).</summary>
        public bool First;

        public static readonly DrillRule Default = new DrillRule();

        public bool Same(DrillRule o) => o != null && o.Mode == Mode && o.Trebuchets == Trebuchets && o.Fire == Fire && o.First == First;

        public override string ToString() => Mode == 0 ? "the game's own engines" : Mode == 2 ? "rams and towers only"
            : "the siege drill (" + Trebuchets + (Trebuchets == 1 ? " trebuchet" : " trebuchets") + " massed" + (Fire ? "" : ", no fire onagers against the player") + ")";
    }

    /// <summary>
    /// The siege drill (0.20.0, Nov 16; built from the entries besiege.engine-drill and besiege.fire-onagers since Dec 25, 2026). The best way to take walls: build trebuchets first, each held in
    /// reserve as it is finished (an engine in reserve can neither shoot nor be shot), then roll them out all together to overwhelm the defenders' engines; build a new trebuchet for each one that
    /// falls; then both siege towers and the ram; storm once the walls are down. Against the human player defending in person, whose siege battle is fought in a battle scene where fire onagers'
    /// bursts cut down the men massing at the breaches: four fire onagers go into reserve too before the trebuchets roll out, and once these have silenced his engines, one trebuchet at a time goes
    /// to reserve and a fire onager takes its spot, so at least three engines keep firing, until four fire onagers stand. Until Dec 25 the towers and the ram came first. Defenders against the player's own siege keep fire catapults in all four spots and build a new one for each that falls. Against
    /// computer camps the defenders keep the game's own choice, and every side the player leads is his.
    ///
    /// The game asks each side every frame what to do next (SiegeStrategyActionModel.GetLogicalActionForStrategy, which the game's own strategy
    /// lists answer; GameHooks.DrillPatch answers in their place). The drill decides afresh each time from what the side has, so a save and a load
    /// cannot confuse it; only "rolled out" is remembered (and worked out again after a load). It builds one engine at a time, as the game does, and
    /// never sends a half-built engine to reserve: the game would never finish it (a half-built engine brought back counts as being redeployed,
    /// which stops its building, and only finished engines redeploy) and the side would build nothing more; one caught so is scrapped.
    /// </summary>
    internal static class SiegeDrill
    {
        public const string Trebuchet = "trebuchet", FireOnager = "fire_onager", FireCatapult = "fire_catapult", Tower = "siege_tower_level1", Ram = "ram";
        public const int Towers = 2, FireNeeded = 4;

        // ---------- the rules, by the party of each lord with a siege order who besieges (written by the tools' worker each hour, read on the game's thread) ----------

        private static readonly ConcurrentDictionary<string, DrillRule> Rules = new ConcurrentDictionary<string, DrillRule>(StringComparer.Ordinal);

        /// <summary>Sets (or with null, clears) a party's rule; a null party clears every rule. The default drill is kept too: that he has a rule says that he has a siege order (Decider).</summary>
        public static void Set(string party, DrillRule r)
        {
            if (party == null) { Rules.Clear(); return; }
            if (r == null) { Rules.TryRemove(party, out _); return; }
            if (Rules.TryGetValue(party, out DrillRule old) && old.Same(r)) return;
            Rules[party] = r;
            Diag.Event("drill", "rule", new { party, rule = r.ToString() });
        }

        public static DrillRule For(string party) => party != null && Rules.TryGetValue(party, out DrillRule r) ? r : DrillRule.Default;

        public static bool Has(string party) => party != null && Rules.ContainsKey(party);
        public static int Count => Rules.Count;

        /// <summary>
        /// Whose rule holds at a camp: its leader's (besiege.leader-decides). When he has no siege order the default drill and the game's own storm test hold; only with Settings.StrongestDecides (a
        /// proposal, besiege.leaderless), of the lords in it who have one, the rule of the one the last hour's picture found (First), or of the strongest.
        /// </summary>
        public static string Decider(string leader, IEnumerable<string> camp, Func<string, double> strength)
        {
            if (leader == null || !Settings.StrongestDecides || Has(leader)) return leader;
            string best = null;
            double most = double.NegativeInfinity;
            foreach (string p in camp)
            {
                if (p == null || !Rules.TryGetValue(p, out DrillRule r)) continue;
                if (r.First) return p;
                double s = strength(p);
                if (best == null || s > most || (s == most && string.CompareOrdinal(p, best) < 0)) { best = p; most = s; }
            }
            return best ?? leader;
        }

        /// <summary>How many of a side's engines stand in their spots and work: what besiege.storm-engines counts. One in reserve can't be used in a storm, though the game's own count has it.</summary>
        public static int Standing(SideView v)
        {
            int n = v.ActiveRanged();
            foreach (Slot s in v.Melee) if (s.Active) n++;
            return n;
        }

        // ---------- the decision, on plain values (the game's hook and the siege clock both ask it) ----------

        internal struct Slot
        {
            public string Type;   // null: empty
            public bool Built, Redeploying;
            public bool Empty => Type == null;
            public bool Active => Type != null && Built && !Redeploying;
        }

        internal sealed class SideView
        {
            public Slot[] Melee = new Slot[3];
            public Slot[] Ranged = new Slot[4];
            /// <summary>The reserve, in the game's order: each engine's type and whether it is finished.</summary>
            public List<string> Reserve = new List<string>();
            public List<bool> ReserveBuilt = new List<bool>();
            public bool PrepDone = true;

            public void Clear(int melee)
            {
                if (Melee.Length != melee) Melee = new Slot[melee];
                for (int i = 0; i < Melee.Length; i++) Melee[i] = default(Slot);
                for (int i = 0; i < Ranged.Length; i++) Ranged[i] = default(Slot);
                Reserve.Clear();
                ReserveBuilt.Clear();
                PrepDone = true;
            }

            public int InSpots(string type) { int n = 0; foreach (Slot s in Ranged) if (s.Type == type) n++; return n; }
            public int ActiveIn(string type) { int n = 0; foreach (Slot s in Ranged) if (s.Type == type && s.Active) n++; return n; }
            public int ActiveRanged() { int n = 0; foreach (Slot s in Ranged) if (s.Active) n++; return n; }
            public int ReserveOf(string type) { int n = 0; for (int i = 0; i < Reserve.Count; i++) if (Reserve[i] == type && ReserveBuilt[i]) n++; return n; }
        }

        internal enum Kind { Hold, Build, Deploy, ToReserve, Scrap }

        internal struct Act
        {
            public Kind Kind;
            public string Type;
            public bool Ranged;
            public int Slot, Reserve;
            public static readonly Act Hold = new Act { Kind = Kind.Hold, Slot = -1, Reserve = -1 };
            public override string ToString() => Kind == Kind.Hold ? "hold" : Kind + " " + Type + (Kind == Kind.Deploy ? " from reserve " + Reserve : "") + " at " + (Ranged ? "ranged " : "melee ") + Slot;
        }

        private static Act Build(string type, bool ranged, int slot) => new Act { Kind = Kind.Build, Type = type, Ranged = ranged, Slot = slot, Reserve = -1 };
        private static Act Deploy(string type, bool ranged, int reserve, int slot) => new Act { Kind = Kind.Deploy, Type = type, Ranged = ranged, Slot = slot, Reserve = reserve };
        private static Act ToReserve(string type, bool ranged, int slot) => new Act { Kind = Kind.ToReserve, Type = type, Ranged = ranged, Slot = slot, Reserve = -1 };
        private static Act Scrap(string type, bool ranged, int slot) => new Act { Kind = Kind.Scrap, Type = type, Ranged = ranged, Slot = slot, Reserve = -1 };

        private static int FreeSlot(Slot[] slots) { for (int i = 0; i < slots.Length; i++) if (slots[i].Empty) return i; return -1; }
        private static int ReserveIndex(SideView v, string type) { for (int i = 0; i < v.Reserve.Count; i++) if (v.Reserve[i] == type && v.ReserveBuilt[i]) return i; return -1; }

        /// <summary>The checks before any choice: a half-built engine caught as redeploying is scrapped; while one is being built, nothing new starts.</summary>
        private static bool Busy(SideView v, out Act a)
        {
            a = Act.Hold;
            for (int i = 0; i < v.Melee.Length; i++)
                if (!v.Melee[i].Empty && !v.Melee[i].Built && v.Melee[i].Redeploying) { a = Scrap(v.Melee[i].Type, false, i); return true; }
            for (int i = 0; i < v.Ranged.Length; i++)
                if (!v.Ranged[i].Empty && !v.Ranged[i].Built && v.Ranged[i].Redeploying) { a = Scrap(v.Ranged[i].Type, true, i); return true; }
            foreach (Slot s in v.Melee) if (!s.Empty && !s.Built) return true;
            foreach (Slot s in v.Ranged) if (!s.Empty && !s.Built) return true;
            return false;
        }

        /// <summary>The ram's spot among a camp's rams and towers (the towers take the others), as the game's own strategies leave them and the map draws them.</summary>
        public const int RamSpot = 0;

        internal static bool IsRam(string type) => type == Ram || type == "improved_ram";

        /// <summary>A ram outside its spot, or a tower in the ram's: a finished one to reserve (it comes back to its own spot), a half-built one scrapped.</summary>
        private static bool WrongSpot(SideView v, out Act a)
        {
            a = Act.Hold;
            for (int j = 0; j < v.Melee.Length; j++)
            {
                Slot s = v.Melee[j];
                if (s.Empty) continue;
                bool wrong = (IsRam(s.Type) && j != RamSpot) || (s.Type == Tower && j == RamSpot);
                if (!wrong) continue;
                a = s.Built ? ToReserve(s.Type, false, j) : Scrap(s.Type, false, j);
                return true;
            }
            return false;
        }

        /// <summary>Has the camp rolled its trebuchets out, as far as what it has shows (after a load, when nothing is remembered)?</summary>
        public static bool LooksRolledOut(SideView v, bool wallsTouched)
        {
            // while the camp fills its reserve, never more than the one engine being finished stands in a spot. Broken walls alone say nothing: they may be from an earlier siege
            int built = 0;
            foreach (Slot s in v.Ranged) if ((s.Type == Trebuchet || s.Type == FireOnager) && s.Built) built++;
            return built >= 2 || (wallsTouched && built >= 1 && v.ReserveOf(Trebuchet) == 0);
        }

        /// <summary>
        /// The besiegers' next step by the drill (rule mode 1, or 2 for rams and towers only). againstPlayer: the human player defends the place in
        /// person; enemyActive: the defenders' throwing engines in place and working. rollNow: the trebuchets are massed and roll out from now on.
        /// </summary>
        public static Act Attacker(SideView v, DrillRule r, bool againstPlayer, bool rolledOut, int enemyActive, out bool rollNow)
        {
            rollNow = false;
            r = r ?? DrillRule.Default;
            // each kind in its own spots: the game keeps a camp's ram in its first spot and its towers in the next two, and the map draws them only there
            // (SettlementVisual.AddSiegeIconComponents: a ram in any other spot breaks the drawing, Nov 16). One put elsewhere (by 0.20.0, which filled
            // the spots in building order) goes to reserve, to come back to its own spot; one half built there is scrapped
            if (WrongSpot(v, out Act fix)) return fix;
            if (Busy(v, out Act busy)) return busy;
            if (!v.PrepDone) return Act.Hold;
            // the throwing engines first (with rule mode 2 there are none), then every siege tower, then the ram
            if (r.Mode != 2 && Throwing(v, r, againstPlayer, rolledOut, enemyActive, out rollNow) is Act t) return t;
            int towers = 0;
            for (int j = 1; j < v.Melee.Length; j++) if (v.Melee[j].Type == Tower) towers++;
            bool ram = v.Melee.Length > RamSpot && IsRam(v.Melee[RamSpot].Type);
            if (towers < Towers)
            {
                int spot = -1;
                for (int j = 1; j < v.Melee.Length; j++) if (v.Melee[j].Empty) { spot = j; break; }
                if (spot >= 0)
                {
                    int ri = ReserveIndex(v, Tower);
                    return ri >= 0 ? Deploy(Tower, false, ri, spot) : Build(Tower, false, spot);
                }
            }
            if (!ram && v.Melee.Length > RamSpot && v.Melee[RamSpot].Empty)
            {
                int ri = ReserveIndex(v, Ram);
                if (ri < 0) ri = ReserveIndex(v, "improved_ram");
                return ri >= 0 ? Deploy(v.Reserve[ri], false, ri, RamSpot) : Build(Ram, false, RamSpot);
            }
            return Act.Hold;
        }

        /// <summary>The next step with the throwing engines; null when nothing is left to do with them now.</summary>
        private static Act? Throwing(SideView v, DrillRule r, bool againstPlayer, bool rolledOut, int enemyActive, out bool rollNow)
        {
            rollNow = false;
            bool fire = againstPlayer && r.Fire;
            int n = Math.Max(1, Math.Min(4, r.Trebuchets));
            int free = FreeSlot(v.Ranged);
            if (!rolledOut)
            {
                // massing: an engine of the drill finished in its spot goes straight to reserve, where nothing can reach it
                for (int i = 0; i < v.Ranged.Length; i++)
                    if ((v.Ranged[i].Type == Trebuchet || (fire && v.Ranged[i].Type == FireOnager)) && v.Ranged[i].Active) return ToReserve(v.Ranged[i].Type, true, i);
                bool massed = v.ReserveOf(Trebuchet) >= n;
                if (massed && (!fire || v.ReserveOf(FireOnager) >= FireNeeded)) { rollNow = true; rolledOut = true; }
                else
                {
                    if (free >= 0) return Build(massed ? FireOnager : Trebuchet, true, free);
                    // every spot held by some other engine (built before the drill took over): one makes room, to reserve
                    for (int i = 0; i < v.Ranged.Length; i++)
                        if (v.Ranged[i].Active) return ToReserve(v.Ranged[i].Type, true, i);
                    return Act.Hold;
                }
            }
            // rolled out. Against the player in person, once his engines are silenced (and from then on), the trebuchets give way to fire onagers
            bool swap = fire && (enemyActive == 0 || v.InSpots(FireOnager) > 0);
            if (swap)
            {
                int rf = ReserveIndex(v, FireOnager);
                if (rf >= 0 && free >= 0) return Deploy(FireOnager, true, rf, free);
                if (v.InSpots(FireOnager) >= FireNeeded) return null;
                if (free >= 0) return Build(FireOnager, true, free);
                // one engine at a time to reserve, so at least three keep firing: none while one that has come out of the reserve is still on its way to its spot (two hours)
                foreach (Slot s in v.Ranged) if (s.Built && s.Redeploying) return Act.Hold;
                for (int i = 0; i < v.Ranged.Length; i++)
                    if (v.Ranged[i].Type != FireOnager && v.Ranged[i].Active) return ToReserve(v.Ranged[i].Type, true, i);
                return Act.Hold;
            }
            int rt = ReserveIndex(v, Trebuchet);
            if (rt >= 0 && free >= 0) return Deploy(Trebuchet, true, rt, free);
            if (free >= 0 && v.InSpots(Trebuchet) < n) return Build(Trebuchet, true, free);
            // a spot left over (fewer trebuchets wanted than spots): any finished engine in reserve fills it
            if (free >= 0)
                for (int i = 0; i < v.Reserve.Count; i++)
                    if (v.ReserveBuilt[i] && IsRanged(v.Reserve[i]) && v.Reserve[i] != FireOnager) return Deploy(v.Reserve[i], true, i, free);
            // against the player in person the towers and the ram come only after the fire onagers' turn (besiege.fire-onagers)
            return fire ? Act.Hold : (Act?)null;
        }

        /// <summary>
        /// Does a camp whose storm waits for the walls (storm 3) storm now (besiege.who-storms, besiege.quick-storm, besiege.fire-onagers)? Once both stretches are down; with the towers and the ram
        /// alone also once they are built, since nothing will bring the walls down; against the player in person, under the drill with its fire onagers, only once his engines are silenced and four of
        /// them stand. towers, ram: those built and in place. The storm hook and the siege's clock both ask it.
        /// </summary>
        public static bool Storms(DrillRule r, bool wallsDown, bool againstPlayer, int enemyActive, int fireInPlace, int towers, bool ram, out string why)
        {
            r = r ?? DrillRule.Default;
            if (r.Mode == 2 && !wallsDown)
            {
                bool ready = towers >= Towers && ram;
                why = ready ? "both towers and the ram are built" : towers + " of " + Towers + " towers" + (ram ? " and the ram" : ", no ram") + " built";
                return ready;
            }
            bool fire = r.Mode == 1 && r.Fire && againstPlayer;
            if (!wallsDown) { why = "the walls still stand"; return false; }
            if (fire && enemyActive > 0) { why = "the walls are down, but " + enemyActive + " of the player's engines still shoot"; return false; }
            if (fire && fireInPlace < FireNeeded) { why = "the walls are down, " + fireInPlace + " of " + FireNeeded + " fire onagers in place"; return false; }
            why = fire ? "the walls are down, the player's engines silenced, four fire onagers in place" : "the walls are down";
            return true;
        }

        /// <summary>The defenders' next step against the player's own siege: fire catapults in every spot, a new one for each that falls.</summary>
        public static Act Defender(SideView v)
        {
            if (Busy(v, out Act busy)) return busy;
            int free = FreeSlot(v.Ranged);
            if (free < 0) return Act.Hold;
            int rf = ReserveIndex(v, FireCatapult);
            return rf >= 0 ? Deploy(FireCatapult, true, rf, free) : Build(FireCatapult, true, free);
        }

        public static bool IsRanged(string type) => type != null && type != Ram && type != "improved_ram" && type != Tower && type != "siege_tower_level2" && type != "ladder";
    }

    /// <summary>
    /// The siege drill's side in the game (0.20.0): the hook's answer every frame, read from the siege's engines, and what it remembers. Kept apart from
    /// SiegeDrill, whose choices the siege clock and the tests run without the game.
    /// </summary>
    internal static class SiegeDrillGame
    {

        /// <summary>Rolled out, by siege (place and start); the game's thread only.</summary>
        private static readonly Dictionary<string, bool> RolledOut = new Dictionary<string, bool>(StringComparer.Ordinal);
        private static readonly SiegeDrill.SideView Scratch = new SiegeDrill.SideView();
        private static bool _failed;

        public static string Key(SiegeEvent ev) => ev?.BesiegedSettlement?.StringId + "@" + (ev?.SiegeStartTime.ToHours ?? 0).ToString("0.###", Text.Inv);

        /// <summary>Remembered roll-out for a siege (false when not known), for the hourly copy.</summary>
        public static bool IsRolledOut(SiegeEvent ev) { string k = Key(ev); return k != null && RolledOut.TryGetValue(k, out bool r) && r; }

        public static void Fill(SiegeDrill.SideView v, SiegeEvent.SiegeEnginesContainer c, bool prepDone, int melee)
        {
            v.Clear(melee);
            v.PrepDone = prepDone;
            if (c == null) return;
            for (int i = 0; i < v.Melee.Length && i < c.DeployedMeleeSiegeEngines.Length; i++) v.Melee[i] = SlotOf(c.DeployedMeleeSiegeEngines[i]);
            for (int i = 0; i < v.Ranged.Length && i < c.DeployedRangedSiegeEngines.Length; i++) v.Ranged[i] = SlotOf(c.DeployedRangedSiegeEngines[i]);
            foreach (SiegeEvent.SiegeEngineConstructionProgress e in c.ReservedSiegeEngines)
            {
                v.Reserve.Add(e?.SiegeEngine?.StringId);
                v.ReserveBuilt.Add(e != null && e.IsConstructed);
            }
        }

        private static SiegeDrill.Slot SlotOf(SiegeEvent.SiegeEngineConstructionProgress e) => e?.SiegeEngine == null ? default(SiegeDrill.Slot)
            : new SiegeDrill.Slot { Type = e.SiegeEngine.StringId, Built = e.IsConstructed, Redeploying = e.IsBeingRedeployed };

        /// <summary>The working engines of one kind in place among a camp's rams and towers.</summary>
        public static int MeleeInPlace(SiegeEvent.SiegeEnginesContainer c, Func<string, bool> kind)
        {
            int n = 0;
            if (c?.DeployedMeleeSiegeEngines == null) return 0;
            foreach (SiegeEvent.SiegeEngineConstructionProgress e in c.DeployedMeleeSiegeEngines)
                if (e?.SiegeEngine != null && e.IsActive && kind(e.SiegeEngine.StringId)) n++;
            return n;
        }

        /// <summary>The working throwing engines in place of a side.</summary>
        public static int ActiveRanged(SiegeEvent.SiegeEnginesContainer c)
        {
            int n = 0;
            if (c?.DeployedRangedSiegeEngines == null) return 0;
            foreach (SiegeEvent.SiegeEngineConstructionProgress e in c.DeployedRangedSiegeEngines)
                if (e != null && e.IsActive && e.Hitpoints > 0f) n++;
            return n;
        }

        /// <summary>The party whose siege order decides at a camp (SiegeDrill.Decider): its leader; with Settings.StrongestDecides, where he has none and isn't the human player, the strongest of his own realm who has one. The game's thread.</summary>
        public static string Decider(BesiegerCamp camp)
        {
            MobileParty lead = camp?.LeaderParty;
            if (lead == null || lead == MobileParty.MainParty || !Settings.StrongestDecides || SiegeDrill.Count == 0 || SiegeDrill.Has(lead.StringId)) return lead?.StringId;
            // asked every frame, for the camps of realms without an agent too: nothing is made before a lord with a siege order is found
            Dictionary<string, MobileParty> there = null;
            foreach (PartyBase x in camp.GetInvolvedPartiesForEventType())
            {
                MobileParty p = x?.MobileParty;
                if (p == null || p.AttachedTo != null || p.MapFaction != lead.MapFaction || !SiegeDrill.Has(p.StringId)) continue;
                if (there == null) there = new Dictionary<string, MobileParty>(StringComparer.Ordinal);
                there[p.StringId] = p;
            }
            return there == null ? lead.StringId : SiegeDrill.Decider(lead.StringId, there.Keys, id => WithHis(there[id]));
        }

        /// <summary>A lord's strength with those who march in his army, as the hour's picture counts it (World.StrengthOf).</summary>
        private static double WithHis(MobileParty p)
        {
            double sum = p.Party.CalculateCurrentStrength();
            foreach (MobileParty a in p.AttachedParties) if (a?.Party != null) sum += a.Party.CalculateCurrentStrength();
            return sum;
        }

        /// <summary>The player is in the siege's camp (leading it or in an army that does): the defenders face his own storm.</summary>
        public static bool PlayerBesieges(SiegeEvent ev)
        {
            MobileParty me = MobileParty.MainParty;
            if (me == null || ev?.BesiegerCamp == null) return false;
            if (me.BesiegerCamp == ev.BesiegerCamp) return true;
            return me.Army?.LeaderParty != null && me.Army.LeaderParty.BesiegerCamp == ev.BesiegerCamp && me.AttachedTo != null;
        }

        /// <summary>The human player is inside the besieged place: he fights its storm in person.</summary>
        public static bool PlayerDefends(SiegeEvent ev) => ev?.BesiegedSettlement != null && MobileParty.MainParty?.CurrentSettlement == ev.BesiegedSettlement;

        public static bool WallsTouched(Settlement s)
        {
            var walls = s?.SettlementWallSectionHitPointsRatioList;
            if (walls == null) return false;
            foreach (float w in walls) if (w < 0.999f) return true;
            return false;
        }

        public static bool WallsDown(Settlement s) => s != null && s.SettlementTotalWallHitPoints < 1e-5f;

        /// <summary>
        /// The game's thread, every frame for every side of every siege (GameHooks.DrillPatch): true leaves the step to the game's own strategy;
        /// false answers it with the drill's.
        /// </summary>
        public static bool Decide(ISiegeEventSide side, ref SiegeStrategyActionModel.SiegeAction action, ref SiegeEngineType type, ref int slot, ref int reserve)
        {
            if (!Settings.SiegeDrill || _failed) return true;
            try
            {
                SiegeEvent ev = side?.SiegeEvent;
                Settlement place = ev?.BesiegedSettlement;
                if (place?.Town == null || side.SiegeEngines == null) return true;
                // a side the player leads is his own (the game holds it for his choices)
                if (side.SiegeStrategy == DefaultSiegeStrategies.Custom) return true;
                SiegeDrill.Act a;
                string who;
                if (side.BattleSide == BattleSideEnum.Attacker)
                {
                    var camp = side as BesiegerCamp;
                    MobileParty lead = camp?.LeaderParty;
                    if (lead == null || lead == MobileParty.MainParty) return true;
                    DrillRule r = SiegeDrill.For(Decider(camp));
                    if (r.Mode == 0) return true;
                    Fill(Scratch, side.SiegeEngines, camp.IsPreparationComplete, 3);
                    string key = Key(ev);
                    bool rolled = RolledOut.TryGetValue(key, out bool ro) ? ro : SiegeDrill.LooksRolledOut(Scratch, WallsTouched(place));
                    a = SiegeDrill.Attacker(Scratch, r, PlayerDefends(ev), rolled, ActiveRanged(place.SiegeEngines), out bool rollNow);
                    if (!RolledOut.ContainsKey(key) || (rollNow && !ro)) RolledOut[key] = rolled || rollNow;
                    if (rollNow && !rolled)
                    {
                        Diag.Event("drill", "roll out", new { place = place.StringId, camp = lead.StringId, trebuchets = Scratch.ReserveOf(SiegeDrill.Trebuchet) });
                        Log.Line("siege drill: " + Names.Party(lead) + "'s camp at " + Names.Settlement(place) + " rolls out " + Scratch.ReserveOf(SiegeDrill.Trebuchet) + " trebuchets together");
                    }
                    who = lead.StringId;
                }
                else
                {
                    // the defenders: against the player's own siege only (the game's own choice against computer camps)
                    if (!PlayerBesieges(ev)) return true;
                    Fill(Scratch, side.SiegeEngines, true, 0);
                    a = SiegeDrill.Defender(Scratch);
                    who = place.StringId;
                }
                if (!Apply(a, side, ref action, ref type, ref slot, ref reserve)) return true;
                if (a.Kind != SiegeDrill.Kind.Hold) Diag.Event("drill", a.Kind.ToString().ToLowerInvariant(), new { place = place.StringId, side = side.BattleSide.ToString().ToLowerInvariant(), who, engine = a.Type, slot = a.Slot });
                return false;
            }
            catch (Exception e)
            {
                // never again this session: the game's own strategy takes over
                _failed = true;
                Diag.Swallowed("the siege drill", e);
                Log.Line("siege drill: switched off for this session after an error (" + e.GetType().Name + ": " + e.Message + "); the game's own siege strategies decide");
                return true;
            }
        }

        private static bool Apply(SiegeDrill.Act a, ISiegeEventSide side, ref SiegeStrategyActionModel.SiegeAction action, ref SiegeEngineType type, ref int slot, ref int reserve)
        {
            action = SiegeStrategyActionModel.SiegeAction.Hold;
            type = null;
            slot = -1;
            reserve = -1;
            if (a.Kind == SiegeDrill.Kind.Hold) return true;
            SiegeEngineType t = EngineType(a.Type);
            if (t == null) return false;
            switch (a.Kind)
            {
                case SiegeDrill.Kind.Build: action = SiegeStrategyActionModel.SiegeAction.ConstructNewSiegeEngine; break;
                case SiegeDrill.Kind.Deploy: action = SiegeStrategyActionModel.SiegeAction.DeploySiegeEngineFromReserve; break;
                case SiegeDrill.Kind.ToReserve: action = SiegeStrategyActionModel.SiegeAction.MoveSiegeEngineToReserve; break;
                case SiegeDrill.Kind.Scrap: action = SiegeStrategyActionModel.SiegeAction.RemoveDeployedSiegeEngine; break;
            }
            type = t;
            slot = a.Slot;
            reserve = a.Reserve;
            if (a.Kind == SiegeDrill.Kind.Deploy && (reserve < 0 || reserve >= side.SiegeEngines.ReservedSiegeEngines.Count)) return false;
            return true;
        }

        private static readonly Dictionary<string, SiegeEngineType> Types = new Dictionary<string, SiegeEngineType>(StringComparer.Ordinal);

        public static SiegeEngineType EngineType(string id)
        {
            if (id == null) return null;
            if (Types.TryGetValue(id, out SiegeEngineType t) && t != null) return t;
            switch (id)
            {
                case SiegeDrill.Trebuchet: t = DefaultSiegeEngineTypes.Trebuchet; break;
                case SiegeDrill.FireOnager: t = DefaultSiegeEngineTypes.FireOnager; break;
                case SiegeDrill.FireCatapult: t = DefaultSiegeEngineTypes.FireCatapult; break;
                case SiegeDrill.Tower: t = DefaultSiegeEngineTypes.SiegeTower; break;
                case SiegeDrill.Ram: t = DefaultSiegeEngineTypes.Ram; break;
                case "onager": t = DefaultSiegeEngineTypes.Onager; break;
                case "ballista": t = DefaultSiegeEngineTypes.Ballista; break;
                case "fire_ballista": t = DefaultSiegeEngineTypes.FireBallista; break;
                case "catapult": t = DefaultSiegeEngineTypes.Catapult; break;
                default: t = MBObjectManager.Instance?.GetObject<SiegeEngineType>(id); break;
            }
            Types[id] = t;
            return t;
        }

        /// <summary>A new campaign or load: what was remembered belongs to the old one.</summary>
        public static void Reset()
        {
            RolledOut.Clear();
            Types.Clear();
            _failed = false;
        }
    }
}
