using System;
using System.Collections.Generic;
using System.Linq;

namespace BannerlordAgents.Common
{
    /// <summary>One side of a battle run ahead: its healthy men, mean troop power, battle advantage and morale.</summary>
    public sealed class BattleSide
    {
        public double Men;
        public float Power = 1f, Advantage = 1f, Morale = 50f;
        /// <summary>Behind walls (a storm's defenders): while the battle is a storm their morale counts at least 30 (MapEventSide). Also led by the holding.</summary>
        public bool Walls;
        /// <summary>
        /// Led by a holding, walls or not (module 0.24.7 / war room 0.20.10): its men never rout or break (MapEvent: a side whose leader party is a settlement).
        /// A storm a relief joined stays led by the holding once it is a battle outside the walls (MapEvent.AddInvolvedParty does not change the side's leader),
        /// so the lords who came to relieve it fight under the holding: no leader's Tactics edge (Advantage 1), no captain's bonus to their strength.
        /// </summary>
        public bool LedByPlace;
        /// <summary>How hard its blows land against the rules' expectation, measured in a battle under way (1: as the rules expect; Forecast.Measured).</summary>
        public double Hit = 1;
        /// <summary>
        /// How hard its blows land once a storm has turned into a battle outside the walls (NaN: as Hit). Nov 30 (run 20261129-1125-C2, Caras Laerolin): rates
        /// measured in a storm (our blows 113-167% of the rules, theirs 70-95%) were kept for the battle outside the walls the relief would bring, a different battle
        /// by different rules, so every forecast through the storm said "you win"; a storm's measure now holds only while it stays a storm (1 after).
        /// </summary>
        public double HitOutside = double.NaN;
    }

    /// <summary>
    /// Whose joiners may hold back and strike together (Nov 30): the side the forecast is not for. Massing.Defenders: the defenders' joiners (a relief coming to a
    /// place the attackers storm or besiege), the run read for the attackers; Massing.Attackers the other way round.
    /// </summary>
    public enum Massing { None, Defenders, Attackers }

    /// <summary>
    /// With Massing (Nov 30): which way the other side's joiners come. Worse: the worse of the two for the side the forecast is for (the storm guard, the
    /// report's clocks, the order rules); Each: each the moment he arrives; Together: all holding back and joining together once the last of them is there
    /// (the agent's battle odds show every way, war room 0.23.1).
    /// </summary>
    public enum MassWay { Worse, Each, Together }

    /// <summary>Men who reach a battle under way and join a side, at an hour counted from the battle's start.</summary>
    public sealed class BattleJoiner
    {
        public bool Attackers;
        public double Men, At;
        public float Power;
        /// <summary>Their own morale, blended into their side's by men as they join (negative: their side's, module 0.24.7).</summary>
        public float Morale = -1f;
    }

    public sealed class BattleOutcome
    {
        /// <summary>Hours from the start to the end (NaN: not within the horizon).</summary>
        public double Hours = double.NaN;
        /// <summary>"attackers" or "defenders", and how: "all down", "rout" or "retreat".</summary>
        public string Winner, How;
        public double AttackerLossPerHour, DefenderLossPerHour;
        public int AttackersLeft, DefendersLeft;
        /// <summary>A storm a relief joined: the hour from the start at which it became a battle outside the walls (NaN: it never did).</summary>
        public double OutsideAt = double.NaN;
        /// <summary>The hours the run looked ahead (Hours NaN: it did not end within them).</summary>
        public double Horizon = 24 * 5;
        /// <summary>
        /// Run with Massing (Nov 30): Massed, the other side's joiners holding back and joining together at MassAt (the hour the last of them arrives) was the
        /// worse of the two ways and is this outcome; HeldBack, the joiners who did so in that way; MassMen and MassCount, their men and number; Other, the way not
        /// taken (each joining the moment he arrives when Massed, else together), for the words. MassAt NaN: no second way was run.
        /// </summary>
        public bool Massed;
        public double MassAt = double.NaN, MassMen;
        public int MassCount;
        public HashSet<BattleJoiner> HeldBack;
        public BattleOutcome Other;
        /// <summary>RunWays (war room 0.23.2): the hour each side's joiners held back joined together (NaN: that side's came as each arrived), and each held joiner's hour.</summary>
        public double MassAtAttackers = double.NaN, MassAtDefenders = double.NaN;
        public Dictionary<BattleJoiner, double> JoinTimes;
        /// <summary>The hour a joiner reached the battle in this outcome: the hour his side's held-back lords joined together, else his own.</summary>
        public double JoinedAt(BattleJoiner j)
        {
            if (JoinTimes != null && JoinTimes.TryGetValue(j, out double t)) return t;
            return Massed && HeldBack != null && HeldBack.Contains(j) ? MassAt : j.At;
        }
    }

    /// <summary>
    /// A campaign-map battle as the game simulates it (read in the 1.4.8 code with TAOM's combat and power models for 0.7.3,
    /// docs/TOOLS.md "The game's clocks"), run ahead with the expected numbers. One file, built into the game module and the
    /// war room, so the report's clocks and the agent's "battle odds" question reckon a battle the same way.
    /// - Rounds: one an hour in a storm of the walls, two in any other battle (DefaultCombatSimulationModel).
    /// - Strikes a round (GetSimulationTicksForBattleRound): in a storm while the defenders are above 30 at a castle or 100 at
    ///   a town, the attackers 2 x round(1.5 + D^0.3), growing only with the defenders' number, the defenders 2 x round(0.5 +
    ///   max(1 + 0.7 x walls x D^0.3, (D+1)/(A+1))); with 10 defenders or fewer, min(3 x the other's men, 0.3 x its own), at
    ///   least 1; otherwise each side min(2 x the other's men, its own men^0.6).
    /// - Each strike knocks a man down with chance about 0.295 x (power ratio)^0.7 x advantage x (1 + 0.005 x (min(own morale
    ///   - 50, 0) - max(their morale - 50, 0))).
    /// - A side that loses a round (losses above 1.3 times the other's, above the other's plus one, and above 2% of its own
    ///   men) loses 3 morale; a side led by a party routs at 0; in a field battle, after 8 rounds a side at morale 20 or less
    ///   that lost the last 4 may retreat (chance 0.2 a round at middling valour), then is pursued 4 rounds without striking
    ///   back, and nothing is captured.
    /// - A storm that a party from outside joins on the defenders' side (a relief) becomes a battle outside the walls (MapEvent.AddInvolvedParty:
    ///   a siege assault joined by a defender not inside the settlement turns SiegeOutside; the combat model weighs the walls only for Siege):
    ///   from that hour two rounds an hour, each side's strikes by the field rule, the walls no longer counting for anyone, the garrison included;
    ///   the besiegers' storm penalty (-0.1 to their advantage, DefaultCombatSimulationModel.GetBattleAdvantage for Siege only) is gone and the
    ///   defenders' morale floor of 30 with it (MapEventSide, storms only); the side stays led by the holding, so it never breaks (module 0.24.7).
    /// - Only a field battle has retreats; a battle outside the walls has none (DefaultEncounterModel), and a side led by a holding never breaks.
    /// - Unseen morale (module 0.24.7, Nov 25): runs at 100, 85 and 70, 100 the headline. Run 20261125-1457-C2's two lost battles: Dol Guldur's
    ///   army sat at 100 all through both, and the old headline of 50 made every one of its blows land up to 25% harder in our reckoning than in the game.
    /// - The other side's joiners two ways (Nov 30, module 0.27.0 / war room 0.23.0; Massing): each joining the moment he arrives, and all of them holding back
    ///   and joining together at the hour the last of them arrives (of those who arrive before the battle would end without them); the worse for the side the
    ///   forecast is for is the answer. Run 20261129-1125-C2, day 190-199 at Caras Laerolin: every forecast had Dol Guldur's lords join the kingdom's storm one by
    ///   one from its first hour, which turned it into a battle outside the walls at once, a sure win for 15 lords; they waited about 5 from the walls for about
    ///   six days while the storm, walls up, wore the host down, then 41 lords struck together and took all 15.
    /// - How far ahead: a storm 30 days (StormHorizon; it was 5, and a storm with the walls up can run far longer: Caras Laerolin's ran 194 hours), any other battle 5.
    /// </summary>
    public static class GameBattle
    {
        /// <summary>How far a storm is run ahead (Nov 30: 5 days cut the storm guard's storm short; Caras Laerolin's storm ran 194 hours, its run alone about 300).</summary>
        public const double StormHorizon = 24 * 30;
        /// <summary>How far any other battle is run ahead.</summary>
        public const double BattleHorizon = 24 * 5;

        /// <summary>The run's horizon by the battle's kind: a storm 30 days, any other 5.</summary>
        public static double HorizonFor(string kind) => kind == "siege" ? StormHorizon : BattleHorizon;

        /// <summary>"5 days" or "30 days": a horizon in words.</summary>
        public static string HorizonWords(double horizon) => Math.Round(horizon / 24).ToString(System.Globalization.CultureInfo.InvariantCulture) + " days";

        public static void StrikesPerRound(bool storm, bool town, float walls, double attackers, double defenders, out double byAttackers, out double byDefenders)
        {
            double A = Math.Max(0, attackers), D = Math.Max(0, defenders);
            if (storm && D > (town ? 100 : 30))
            {
                byAttackers = 2 * Math.Round(1.5 + Math.Pow(D, 0.3), MidpointRounding.ToEven);
                byDefenders = 2 * Math.Round(0.5 + Math.Max(1 + 0.7 * walls * Math.Pow(D, 0.3), Math.Floor((D + 1) / (A + 1))), MidpointRounding.ToEven);
            }
            else if (D <= 10)
            {
                byDefenders = Math.Max(1, Math.Round(Math.Min(3 * A, 0.3 * D), MidpointRounding.ToEven));
                byAttackers = Math.Max(1, Math.Round(Math.Min(3 * D, 0.3 * A), MidpointRounding.ToEven));
            }
            else
            {
                byDefenders = Math.Round(Math.Min(2 * A, Math.Pow(D, 0.6)), MidpointRounding.ToEven);
                byAttackers = Math.Round(Math.Min(2 * D, Math.Pow(A, 0.6)), MidpointRounding.ToEven);
            }
        }

        public static double HitChance(float strikerPower, float targetPower, float advantage, double strikerMorale, double targetMorale)
        {
            double ratio = targetPower > 0 ? strikerPower / targetPower : 1;
            double morale = 1 + 0.005 * (Math.Min(strikerMorale - 50, 0) - Math.Max(targetMorale - 50, 0));
            return Math.Max(0, Math.Min(1, 0.295 * Math.Pow(ratio, 0.7) * Math.Max(0.1, advantage) * morale));
        }

        /// <summary>
        /// Runs a battle ahead round by round. kind: "siege" (a storm), "field", "sally", "siege_outside" or "raid". horizon NaN: HorizonFor(kind). mass (Nov 30):
        /// whose joiners may hold back and strike together; the worse of the two ways for the other side is returned (Massing).
        /// </summary>
        public static BattleOutcome Run(string kind, bool town, float walls, BattleSide attackers, BattleSide defenders, IEnumerable<BattleJoiner> joiners = null, double horizon = double.NaN,
                                        Massing mass = Massing.None, MassWay way = MassWay.Worse)
        {
            double hz = double.IsNaN(horizon) ? HorizonFor(kind) : horizon;
            List<BattleJoiner> all = joiners?.Where(j => j != null).ToList() ?? new List<BattleJoiner>();
            BattleOutcome each = RunOnce(kind, town, walls, attackers, defenders, all, hz);
            if (mass == Massing.None || way == MassWay.Each) return each;
            bool forAttackers = mass == Massing.Defenders;
            bool Holds(BattleJoiner j) => j.Attackers != forAttackers && j.Men > 0;
            var massing = all.Where(Holds).ToList();
            if (massing.Count < 2) return each;
            // who could hold back: those who arrive before the battle would end without them (or within the horizon); the rest come later on their own
            var others = all.Where(j => !Holds(j)).ToList();
            BattleOutcome without = RunOnce(kind, town, walls, attackers, defenders, others, hz);
            double end = double.IsNaN(without.Hours) ? hz : without.Hours;
            var held = massing.Where(j => j.At <= end + 1e-9).ToList();
            if (held.Count < 2) return each;
            double mAt = held.Max(j => j.At);
            if (held.All(j => Math.Abs(j.At - mAt) < 1e-9)) return each;
            var heldSet = new HashSet<BattleJoiner>(held);
            var lumped = new List<BattleJoiner>(others);
            foreach (BattleJoiner j in massing)
                lumped.Add(heldSet.Contains(j) ? new BattleJoiner { Attackers = j.Attackers, Men = j.Men, At = mAt, Power = j.Power, Morale = j.Morale } : j);
            BattleOutcome together = RunOnce(kind, town, walls, attackers, defenders, lumped, hz);
            bool worse = way == MassWay.Together || Worse(together, each, forAttackers);
            BattleOutcome pick = worse ? together : each;
            pick.Other = worse ? each : together;
            pick.Massed = worse;
            foreach (BattleOutcome o in new[] { each, together })
            {
                o.MassAt = mAt;
                o.MassMen = held.Sum(j => j.Men);
                o.MassCount = held.Count;
                o.HeldBack = heldSet;
            }
            return pick;
        }

        /// <summary>
        /// Each side's joiners their own way (war room 0.23.2, Nov 30): Each, each the moment he arrives; Together, every joiner of that side who arrives before the
        /// battle would end without them holds back and all join at the hour the last of them arrives (the other side's joiners counted at their own hours when that
        /// end is reckoned). The battle then runs on as they come, so its length follows their marches and their gathering.
        /// </summary>
        public static BattleOutcome RunWays(string kind, bool town, float walls, BattleSide attackers, BattleSide defenders, IEnumerable<BattleJoiner> joiners, double horizon,
                                            MassWay attackersWay, MassWay defendersWay)
        {
            double hz = double.IsNaN(horizon) ? HorizonFor(kind) : horizon;
            List<BattleJoiner> all = joiners?.Where(j => j != null).ToList() ?? new List<BattleJoiner>();
            var times = new Dictionary<BattleJoiner, double>();
            double atA = double.NaN, atD = double.NaN;
            foreach (bool side in new[] { true, false })
            {
                if ((side ? attackersWay : defendersWay) != MassWay.Together) continue;
                var mine = all.Where(j => j.Attackers == side && j.Men > 0).ToList();
                if (mine.Count < 2) continue;
                BattleOutcome without = RunOnce(kind, town, walls, attackers, defenders, all.Where(j => j.Attackers != side).ToList(), hz);
                double end = double.IsNaN(without.Hours) ? hz : without.Hours;
                var held = mine.Where(j => j.At <= end + 1e-9).ToList();
                if (held.Count < 2) continue;
                double t = held.Max(j => j.At);
                if (held.All(j => Math.Abs(j.At - t) < 1e-9)) continue;
                foreach (BattleJoiner j in held) times[j] = t;
                if (side) atA = t; else atD = t;
            }
            var list = all.Select(j => times.TryGetValue(j, out double t) ? new BattleJoiner { Attackers = j.Attackers, Men = j.Men, At = t, Power = j.Power, Morale = j.Morale } : j).ToList();
            BattleOutcome o = RunOnce(kind, town, walls, attackers, defenders, list, hz);
            o.JoinTimes = times;
            o.MassAtAttackers = atA;
            o.MassAtDefenders = atD;
            return o;
        }

        /// <summary>RunWays at the other side's unseen morale low, middling and high (as ByUnseenMorale).</summary>
        public static BattleOutcome[] ByUnseenMoraleWays(string kind, bool town, float walls, BattleSide attackers, BattleSide defenders, bool attackersUnseen, IEnumerable<BattleJoiner> joiners, double horizon,
                                                         MassWay attackersWay, MassWay defendersWay)
        {
            var list = joiners?.ToList();
            var runs = new BattleOutcome[3];
            for (int i = 0; i < 3; i++)
            {
                BattleSide a = Copy(attackers), d = Copy(defenders);
                if (attackersUnseen) a.Morale = UnseenMorale[i]; else d.Morale = UnseenMorale[i];
                runs[i] = RunWays(kind, town, walls, a, d, list, horizon, attackersWay, defendersWay);
            }
            return runs;
        }

        /// <summary>Is x worse than y for the attackers (forAttackers) or the defenders: a loss below an unfinished battle below a win; then fewer of the side's own men left; then more of the other side's.</summary>
        public static bool Worse(BattleOutcome x, BattleOutcome y, bool forAttackers)
        {
            int Rank(BattleOutcome o) => o.Winner == null ? 0 : (o.Winner == "attackers") == forAttackers ? 1 : -1;
            // war room 0.23.2: then the side's own men left (a loss keeping more of them is the better), then fewer of the other side's
            double Ours(BattleOutcome o) => forAttackers ? o.AttackersLeft : o.DefendersLeft;
            double Theirs(BattleOutcome o) => forAttackers ? o.DefendersLeft : o.AttackersLeft;
            int rx = Rank(x), ry = Rank(y);
            if (rx != ry) return rx < ry;
            if (Math.Abs(Ours(x) - Ours(y)) > 0.5) return Ours(x) < Ours(y);
            return Theirs(x) > Theirs(y) + 0.5;
        }

        private static BattleOutcome RunOnce(string kind, bool town, float walls, BattleSide attackers, BattleSide defenders, List<BattleJoiner> joiners, double horizon)
        {
            var o = new BattleOutcome { Horizon = horizon };
            bool storm = kind == "siege", field = kind == "field";
            double A = attackers.Men, D = defenders.Men, mA = attackers.Morale, mD = defenders.Morale;
            double pA = attackers.Power, pD = defenders.Power;
            double hitA = attackers.Hit, hitD = defenders.Hit;
            float advA = attackers.Advantage;
            bool held = defenders.Walls || defenders.LedByPlace;
            var pending = (joiners ?? Enumerable.Empty<BattleJoiner>()).OrderBy(j => j.At).ToList();
            int perHour = storm ? 1 : 2;
            int rounds = 0, lostA = 0, lostD = 0, retreat = 0, pursuit = 0;
            string retreating = null;
            double t = 0;
            bool first = true;
            while (t < horizon)
            {
                t += 1.0 / perHour;
                rounds++;
                while (pending.Count > 0 && pending[0].At <= t)
                {
                    BattleJoiner j = pending[0];
                    pending.RemoveAt(0);
                    // a relief joining a storm's defenders from outside turns it into a battle outside the walls (war room 0.20.4 / module 0.24.3);
                    // the storm's -0.1 to the besiegers' advantage goes with it (module 0.24.7: the game weighs it for Siege only)
                    // Nov 30: a rate measured in the storm holds only while it is one (HitOutside)
                    if (storm && !j.Attackers && j.Men > 0)
                    {
                        storm = false; perHour = 2; o.OutsideAt = t; advA += 0.1f;
                        if (!double.IsNaN(attackers.HitOutside)) hitA = attackers.HitOutside;
                        if (!double.IsNaN(defenders.HitOutside)) hitD = defenders.HitOutside;
                    }
                    float jp = j.Power > 0 ? j.Power : j.Attackers ? (float)pA : (float)pD;
                    if (j.Attackers)
                    {
                        if (j.Morale >= 0 && A + j.Men > 0) mA = (mA * A + j.Morale * j.Men) / (A + j.Men);
                        pA = A + j.Men > 0 ? (pA * A + jp * j.Men) / (A + j.Men) : pA; A += j.Men;
                    }
                    else
                    {
                        if (j.Morale >= 0 && D + j.Men > 0) mD = (mD * D + j.Morale * j.Men) / (D + j.Men);
                        pD = D + j.Men > 0 ? (pD * D + jp * j.Men) / (D + j.Men) : pD; D += j.Men;
                    }
                }
                StrikesPerRound(storm, town, walls, A, D, out double sA, out double sD);
                if (retreating == "attackers") sA = 0;
                if (retreating == "defenders") sD = 0;
                // the defenders' morale floor of 30 holds only behind the walls, while the battle is a storm (module 0.24.7)
                double mDeff = defenders.Walls && storm ? Math.Max(30, mD) : mD;
                double lossD = Math.Min(D, sA * Math.Min(1, HitChance((float)pA, (float)pD, advA, mA, mDeff) * hitA));
                double lossA = Math.Min(A, sD * Math.Min(1, HitChance((float)pD, (float)pA, defenders.Advantage, mDeff, mA) * hitD));
                if (first) { o.AttackerLossPerHour = lossA * perHour; o.DefenderLossPerHour = lossD * perHour; first = false; }
                bool aLost = lossA > 1.3 * lossD && lossA > lossD + 1 && lossA > 0.02 * A;
                bool dLost = lossD > 1.3 * lossA && lossD > lossA + 1 && lossD > 0.02 * D;
                // the game counts each side's lost rounds in a row (a round only one side can lose)
                if (aLost) { mA -= retreating == "attackers" ? 1 : 3; lostA++; } else lostA = 0;
                if (dLost) { mD -= retreating == "defenders" ? 1 : 3; lostD++; } else lostD = 0;
                A -= lossA;
                D -= lossD;
                if (A < 0.5) { End(o, t, "defenders", "all down"); break; }
                if (D < 0.5) { End(o, t, "attackers", "all down"); break; }
                if (mA <= 0) { End(o, t, "defenders", "rout"); break; }
                if (mD <= 0 && !held) { End(o, t, "attackers", "rout"); break; }
                if (field)
                {
                    if (retreating != null)
                    {
                        if (++pursuit >= 4) { End(o, t, retreating == "attackers" ? "defenders" : "attackers", "retreat"); break; }
                    }
                    else if (rounds > 8)
                    {
                        // the game's chance is 0.2 - 0.05 x valour a round; at middling valour a retreat comes about the fifth round it is open
                        if (mA <= 20 && lostA >= 4 && ++retreat >= 5) retreating = "attackers";
                        else if (!held && mD <= 20 && lostD >= 4 && ++retreat >= 5) retreating = "defenders";
                    }
                }
            }
            o.AttackersLeft = (int)Math.Round(Math.Max(0, A));
            o.DefendersLeft = (int)Math.Round(Math.Max(0, D));
            return o;
        }

        private static void End(BattleOutcome o, double t, string winner, string how) { o.Hours = t; o.Winner = winner; o.How = how; }

        /// <summary>The other side's unseen morale in the three runs (module 0.24.7): the headline (index 1) at full, then the hopeful cases.</summary>
        public static readonly float[] UnseenMorale = { 70f, 100f, 85f };

        /// <summary>
        /// The same battle at the other side's unseen morale (UnseenMorale: 100 the headline, run 1; 85 and 70 the hopeful cases, since 0.24.7;
        /// was 30, 50 and 70 with 50 the headline), for a side whose morale the realm cannot see: the headline run, and the hours of the three.
        /// </summary>
        public static BattleOutcome[] ByUnseenMorale(string kind, bool town, float walls, BattleSide attackers, BattleSide defenders, bool attackersUnseen, IEnumerable<BattleJoiner> joiners = null, double horizon = double.NaN,
                                                     Massing mass = Massing.None, MassWay way = MassWay.Worse)
        {
            var list = joiners?.ToList();
            var runs = new BattleOutcome[3];
            float[] m = UnseenMorale;
            for (int i = 0; i < 3; i++)
            {
                BattleSide a = Copy(attackers), d = Copy(defenders);
                if (attackersUnseen) a.Morale = m[i]; else d.Morale = m[i];
                runs[i] = Run(kind, town, walls, a, d, list, horizon, mass, way);
            }
            return runs;
        }

        public static BattleSide Copy(BattleSide s) => new BattleSide { Men = s.Men, Power = s.Power, Advantage = s.Advantage, Morale = s.Morale, Walls = s.Walls, LedByPlace = s.LedByPlace, Hit = s.Hit, HitOutside = s.HitOutside };

        /// <summary>
        /// The other side's joiners two ways in words (Nov 30), for a run with Massing that had them: which way was the worse and is the run's answer, and the other.
        /// Null when no second way was run. side: "the defenders" / "their side"; outcome: the other way's result in a few words.
        /// </summary>
        public static string MassedText(BattleOutcome o, Func<BattleOutcome, string> outcome)
        {
            if (o == null || double.IsNaN(o.MassAt) || o.Other == null) return null;
            string when = "about " + Math.Max(1, Math.Round(o.MassAt)).ToString(System.Globalization.CultureInfo.InvariantCulture) + " hours in";
            string lump = o.MassCount + " lords and armies, " + Math.Round(o.MassMen).ToString("#,0", System.Globalization.CultureInfo.InvariantCulture) + " men";
            return o.Massed
                ? "the worse of two ways their joiners may come: holding back and striking together once the last of them is there (" + when + ", " + lump + "); joining one by one as each arrives instead: " + outcome(o.Other)
                : "the worse of two ways their joiners may come: one by one as each arrives; holding back and striking together once the last of them is there (" + when + ", " + lump + ") instead: " + outcome(o.Other);
        }

        /// <summary>"about 45 hours (32 to 60 as their unseen morale is lower or full)"; "not within 5 days" (a storm 30) when it does not end. The headline is their morale at full (0.24.7).</summary>
        public static string HoursRange(BattleOutcome[] runs)
        {
            double mid = runs[1].Hours;
            string hz = HorizonWords(runs[1].Horizon);
            var ends = runs.Where(r => !double.IsNaN(r.Hours)).Select(r => r.Hours).ToList();
            string Fmt(double h) => h < 1.5 ? "an hour" : h < 72 ? Math.Round(h) + " hours" : Math.Round(h / 24, 1).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " days";
            if (double.IsNaN(mid)) return ends.Count == 0 ? "not within " + hz : "not within " + hz + " with their morale at full (" + Fmt(ends.Min()) + " if their morale is lower)";
            if (ends.Count < 3) return "about " + Fmt(mid) + " with their morale at full (longer than " + hz + " in some cases)";
            double lo = ends.Min(), hi = ends.Max();
            return Math.Abs(hi - lo) < 1.5 ? "about " + Fmt(mid) : "about " + Fmt(mid) + " (" + Fmt(lo) + " to " + Fmt(hi) + " as their unseen morale is lower or full)";
        }
    }
}
