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
        /// <summary>Its men by troop power (TroopSpread; null: all at Power). Only its shape counts: a run scales it to Men and Power.</summary>
        public float[] Spread;
        /// <summary>Its parties, each as ForceTraits (module 0.27.4: the commanders' perks on each blow); null: none known (no perks counted).</summary>
        public List<float[]> Forces;
    }

    /// <summary>
    /// A party's traits for the commanders' perks on each blow (module 0.27.4 / war room 0.23.4, Nov 30; DefaultCombatSimulationModel.CalculateSimulationDamagePerkEffects,
    /// 1.4.8, kept by TAOM's TaomCombatSimulationModel). When both parties are mobile (a garrison and a militia are), a blow's damage takes, as factors beside the
    /// morale's, the perks of the striking man's own party and of the struck man's: Coaching always; Encirclement against a smaller party, Counter Offensive's
    /// second bonus against a bigger one and its first defending a field battle; Decisive Battle on plains, steppe and desert, Extended Skirmish in forest and
    /// snow (the ground under the striking party); Tight Formations for infantry on mounted men; Law Keeper on bandits; Besieged for the besiegers in a storm;
    /// Vanguard as the attackers, its second bonus in a sally; Rearguard's second bonus defending a siege camp or a sally; the army leader's own party's Tactical
    /// Mastery (epic, by Tactics above the epic floor); and from the struck party, Loose Formations on its infantry hit by ranged men and Elite Reserves on its
    /// men of tier 3 and up. A garrison or a militia has no leader and no hero in it, so none. Goblin Town's storm (run 20261129-2032-C2): the kingdom's blows on the
    /// garrison landed 23% above the rules, the garrison's on the kingdom within 6%. A force is a flat array of Length: the party's healthy men, whether a lord
    /// leads it, its men's shares, its ground and whether it is a band of bandits, then each perk's bonus (the game's own value; 0 without the perk).
    /// </summary>
    public static class ForceTraits
    {
        public const int Men = 0, Led = 1, Infantry = 2, Mounted = 3, Ranged = 4, Veterans = 5, Ground = 6, Bandit = 7,
                         Coach = 8, Encircle = 9, Outnumbered = 10, FieldDefence = 11, Open = 12, Forest = 13, Tight = 14, Loose = 15, Elite = 16,
                         LawKeeper = 17, Storm = 18, Vanguard = 19, VanguardSally = 20, Rearguard = 21, Mastery = 22, Length = 23;
        public const int FirstPerk = Coach, LastPerk = Mastery;
        /// <summary>The ground under a party: 1 plains, steppe or desert (Decisive Battle), 2 forest or snow (Extended Skirmish), 0 any other.</summary>
        public const int GroundOther = 0, GroundOpen = 1, GroundForest = 2;

        /// <summary>A force of these men and nothing else known (no perks, no shares).</summary>
        public static float[] Blank(double men) { var f = new float[Length]; f[Men] = (float)men; return f; }

        private static float At(float[] f, int i) => f != null && i < f.Length ? f[i] : 0f;

        /// <summary>The perks' factor on a blow by a man of force s on a man of force t (sAttacks: s is on the attacking side), in a battle of this kind.</summary>
        public static double Bonus(float[] s, float[] t, bool sAttacks, string kind) => Bonus(s, t, sAttacks, KindOf(kind));

        // module 0.27.9: the battle's kind read once a Factor, not compared as text for every pair of parties (the helper spent most of a 65-party battle's run there)
        private const int KindOther = 0, KindField = 1, KindSiege = 2, KindSally = 3, KindSiegeOutside = 4;

        private static int KindOf(string kind) => kind == "field" ? KindField : kind == "siege" ? KindSiege : kind == "sally" ? KindSally : kind == "siege_outside" ? KindSiegeOutside : KindOther;

        private static double Bonus(float[] s, float[] t, bool sAttacks, int kind)
        {
            double b = 0;
            if (At(s, Led) > 0)
            {
                b += At(s, Coach);
                double ns = At(s, Men), nt = At(t, Men);
                if (ns > nt) b += At(s, Encircle);
                if (ns < nt) b += At(s, Outnumbered);
                if (kind == KindField && !sAttacks) b += At(s, FieldDefence);
                int g = (int)At(s, Ground);
                if (g == GroundOpen) b += At(s, Open);
                else if (g == GroundForest) b += At(s, Forest);
                b += At(s, Tight) * At(s, Infantry) * At(t, Mounted);
                if (At(t, Bandit) > 0 && At(s, Bandit) <= 0) b += At(s, LawKeeper);
                if (kind == KindSiege && sAttacks) b += At(s, Storm);
                if (sAttacks) b += At(s, Vanguard);
                if (kind == KindSally && sAttacks) b += At(s, VanguardSally);
                if ((kind == KindSiegeOutside || kind == KindSally) && !sAttacks) b += At(s, Rearguard);
                b += At(s, Mastery);
            }
            if (At(t, Led) > 0)
            {
                b += At(t, Loose) * At(t, Infantry) * At(s, Ranged);
                b += At(t, Elite) * At(t, Veterans);
            }
            return b;
        }

        /// <summary>The perks' factor on a blow of one side on the other, averaged over every pair of their parties by men (0 when either has none known).</summary>
        public static double Factor(List<float[]> strikers, bool strikersAttack, List<float[]> struck, string kind)
        {
            if (strikers == null || struck == null || strikers.Count == 0 || struck.Count == 0) return 0;
            int k = KindOf(kind);
            double ws = 0, wt = 0, sum = 0;
            foreach (float[] t in struck) wt += Math.Max(0, At(t, Men));
            if (wt <= 0) return 0;
            foreach (float[] s in strikers)
            {
                double ns = Math.Max(0, At(s, Men));
                if (ns <= 0) continue;
                ws += ns;
                double row = 0;
                foreach (float[] t in struck)
                {
                    double nt = Math.Max(0, At(t, Men));
                    if (nt > 0) row += nt * Bonus(s, t, strikersAttack, k);
                }
                sum += ns * row;
            }
            return ws > 0 ? sum / (ws * wt) : 0;
        }

        /// <summary>The perks of a realm's typical lord: each perk's bonus averaged over these led forces (the realm's own lords); null when none.</summary>
        public static float[] Typical(IEnumerable<float[]> own)
        {
            var sum = new double[Length];
            int n = 0;
            foreach (float[] f in own ?? Enumerable.Empty<float[]>())
            {
                if (At(f, Led) <= 0) continue;
                n++;
                for (int i = FirstPerk; i <= LastPerk; i++) sum[i] += At(f, i);
            }
            if (n == 0) return null;
            var t = new float[Length];
            t[Led] = 1;
            for (int i = FirstPerk; i <= LastPerk; i++) t[i] = (float)Math.Round(sum[i] / n, 4);
            return t;
        }

        /// <summary>A party as a realm that cannot see its lord's perks takes it: its men, shares and ground as they are, a led party's perks those of the realm's typical lord, a leaderless one's none.</summary>
        public static float[] Unseen(float[] f, float[] typical)
        {
            if (f == null) return null;
            var c = new float[Length];
            Array.Copy(f, c, Math.Min(f.Length, Length));
            for (int i = FirstPerk; i <= LastPerk; i++) c[i] = At(f, Led) > 0 ? At(typical, i) : 0f;
            return c;
        }

        /// <summary>The forces of several parties as one list (a party with none known counts as a blank force of its men).</summary>
        public static List<float[]> Join(IEnumerable<(List<float[]> Forces, double Men)> parts)
        {
            var all = new List<float[]>();
            foreach (var p in parts ?? Enumerable.Empty<(List<float[]>, double)>())
            {
                if (p.Forces != null && p.Forces.Count > 0) all.AddRange(p.Forces.Where(f => f != null));
                else if (p.Men > 0) all.Add(Blank(p.Men));
            }
            return all;
        }

        /// <summary>Whether any force has a perk or a share known (none: the old rule exactly).</summary>
        public static bool Any(List<float[]> forces) => forces != null && forces.Any(f => f != null && At(f, Led) + At(f, Infantry) + At(f, Mounted) + At(f, Ranged) + At(f, Veterans) > 0);
    }

    /// <summary>
    /// A side's men by troop power (module 0.27.3 / war room 0.23.3, Nov 30). The game strikes with one random man of a side at one random man of the other,
    /// each blow by that pair's own powers (MapEvent.SimulateSingleTroopHit, MapEventSide.SelectRandomSimulationTroop, 1.4.8), so a side mixing raw recruits
    /// and veterans takes more knocks than its mean power says (a weak man goes down far more easily than a strong one holds) and deals somewhat fewer; and its
    /// weak men fall first. Goblin Town's storm (run 20261129-2032-C2, day 13): our blows knocked down 23% more defenders than the rules at the mean power
    /// expected, at the defenders' own morale; theirs on our more even host matched within 6%. A spread is a flat list of pairs, troop power then healthy men,
    /// weakest first, at most MaxGroups pairs. A troop's power is its rank's (DefaultMilitaryPowerModel.GetDefaultTroopPower: tier, mounted, hero) times one
    /// factor for its whole party (its leader's captain bonus, the battle's ground), so only the spread's shape counts: a run scales it to the side's own men
    /// and mean power.
    /// </summary>
    public static class TroopSpread
    {
        /// <summary>The most power groups a spread or a side in a run keeps (the closest powers merge, by men).</summary>
        public const int MaxGroups = 8;

        public sealed class Group
        {
            public double Power, Men, P07;
            public Group(double power, double men) { Power = power; Men = men; P07 = Math.Pow(Math.Max(1e-6, power), 0.7); }
        }

        /// <summary>A spread from troop powers and men (any order, repeats allowed): summed by power, the closest powers merged down to MaxGroups. Null when no man has power.</summary>
        public static float[] Pack(IEnumerable<KeyValuePair<float, double>> troops)
        {
            var g = new List<Group>();
            foreach (KeyValuePair<float, double> t in troops ?? Enumerable.Empty<KeyValuePair<float, double>>())
            {
                if (!(t.Key > 0) || !(t.Value > 0)) continue;
                Group same = null;
                foreach (Group x in g) if (Math.Abs(x.Power - t.Key) < 1e-4) { same = x; break; }
                if (same != null) same.Men += t.Value; else g.Add(new Group(t.Key, t.Value));
            }
            if (g.Count == 0) return null;
            Merge(g, MaxGroups);
            return ToArray(g);
        }

        /// <summary>The flat pairs of groups, weakest first (power to 4 places, men to 1).</summary>
        public static float[] ToArray(List<Group> g)
        {
            var a = new float[g.Count * 2];
            int i = 0;
            foreach (Group x in g.OrderBy(x => x.Power))
            {
                a[i++] = (float)Math.Round(x.Power, 4);
                a[i++] = (float)Math.Round(x.Men, 1);
            }
            return a;
        }

        /// <summary>A spread as groups scaled to these men and this mean power (one group at it when the spread is missing or empty).</summary>
        public static List<Group> Groups(float[] spread, double men, double power)
        {
            var g = new List<Group>();
            if (!(men > 0)) return g;
            double p = power;
            double sm = 0, sp = 0;
            if (spread != null && p > 0)
                for (int i = 0; i + 1 < spread.Length; i += 2)
                    if (spread[i] > 0 && spread[i + 1] > 0) { sm += spread[i + 1]; sp += spread[i] * (double)spread[i + 1]; }
            if (sm <= 0 || sp <= 0) { g.Add(new Group(p, men)); return g; }
            double kp = p / (sp / sm), km = men / sm;
            for (int i = 0; i + 1 < spread.Length; i += 2)
                if (spread[i] > 0 && spread[i + 1] > 0) g.Add(new Group(spread[i] * kp, spread[i + 1] * km));
            return g;
        }

        /// <summary>
        /// Several forces as one spread: each force's spread scaled to its own men and strength (a force with none counts at its mean power), then packed.
        /// Null when no force has men.
        /// </summary>
        public static float[] Combine(IEnumerable<(float[] Spread, double Men, double Strength)> forces)
        {
            var all = new List<Group>();
            foreach (var f in forces ?? Enumerable.Empty<(float[], double, double)>())
                if (f.Men > 0 && f.Strength > 0) all.AddRange(Groups(f.Spread, f.Men, f.Strength / f.Men));
            if (all.Count == 0) return null;
            return Pack(all.Select(x => new KeyValuePair<float, double>((float)x.Power, x.Men)));
        }

        /// <summary>Merges the two groups of closest power (by their ratio) until at most max are left; a merged group keeps their men and their strength.</summary>
        public static void Merge(List<Group> g, int max)
        {
            g.Sort((a, b) => a.Power.CompareTo(b.Power));
            while (g.Count > Math.Max(1, max))
            {
                int best = 0;
                double bd = double.MaxValue;
                for (int i = 0; i + 1 < g.Count; i++)
                {
                    double d = g[i + 1].Power / Math.Max(1e-6, g[i].Power);
                    if (d < bd) { bd = d; best = i; }
                }
                Group a = g[best], b = g[best + 1];
                double men = a.Men + b.Men;
                g[best] = new Group(men > 0 ? (a.Power * a.Men + b.Power * b.Men) / men : a.Power, men);
                g.RemoveAt(best + 1);
            }
        }

        /// <summary>The men in groups, and their mean power.</summary>
        public static double MenOf(List<Group> g) { double n = 0; foreach (Group x in g) n += x.Men; return n; }

        public static double MeanPower(List<Group> g, double fallback)
        {
            double n = 0, s = 0;
            foreach (Group x in g) { n += x.Men; s += x.Men * x.Power; }
            return n > 0 ? s / n : fallback;
        }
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
        /// <summary>Their men by troop power (TroopSpread; null: all at Power), joining their side's as they come.</summary>
        public float[] Spread;
        /// <summary>Their parties as ForceTraits (module 0.27.4; null: none known, a blank force of their men).</summary>
        public List<float[]> Forces;

        /// <summary>The same joiner coming at another hour.</summary>
        public BattleJoiner Arriving(double at) => new BattleJoiner { Attackers = Attackers, Men = Men, At = at, Power = Power, Morale = Morale, Spread = Spread, Forces = Forces };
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
    /// - Each blow pairs a random man of one side with a random man of the other (module 0.27.3, TroopSpread): a side's men are kept by troop power, each
    ///   group struck by its share of the blows at its own hit chance against each group of strikers, so a mixed side's weak men fall first. It was the two
    ///   mean powers.
    /// - Each blow takes the commanders' perks (module 0.27.4, ForceTraits): the striking party's and the struck party's, as factors beside the morale's, averaged
    ///   over every pair of the two sides' parties by men and reckoned again as parties join and when a storm turns into a battle outside the walls.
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

        /// <summary>A blow's chance to knock a man down; perks: the commanders' perks' factor on it (module 0.27.4, ForceTraits), added to the morale's as the game adds its factors.</summary>
        public static double HitChance(float strikerPower, float targetPower, float advantage, double strikerMorale, double targetMorale, double perks = 0)
        {
            double ratio = targetPower > 0 ? strikerPower / targetPower : 1;
            double morale = 1 + 0.005 * (Math.Min(strikerMorale - 50, 0) - Math.Max(targetMorale - 50, 0)) + perks;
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
                lumped.Add(heldSet.Contains(j) ? j.Arriving(mAt) : j);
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
            var list = all.Select(j => times.TryGetValue(j, out double t) ? j.Arriving(t) : j).ToList();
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
            // module 0.27.3: each side's men by troop power (TroopSpread), struck pair by pair as the game picks them
            List<TroopSpread.Group> gA = TroopSpread.Groups(attackers.Spread, A, pA), gD = TroopSpread.Groups(defenders.Spread, D, pD);
            var kA = new double[TroopSpread.MaxGroups * 3];
            var kD = new double[TroopSpread.MaxGroups * 3];
            // module 0.27.4: each side's parties for the commanders' perks on each blow (ForceTraits), the factor each way reckoned again as parties join
            List<BattleJoiner> js0 = joiners ?? new List<BattleJoiner>();
            bool perks = ForceTraits.Any(attackers.Forces) || ForceTraits.Any(defenders.Forces) || js0.Any(j => ForceTraits.Any(j.Forces));
            List<float[]> fA = perks ? ForceTraits.Join(new[] { (attackers.Forces, A) }) : null, fD = perks ? ForceTraits.Join(new[] { (defenders.Forces, D) }) : null;
            string fight = kind;
            double perkA = perks ? ForceTraits.Factor(fA, true, fD, fight) : 0, perkD = perks ? ForceTraits.Factor(fD, false, fA, fight) : 0;
            bool reckon = false;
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
                        storm = false; perHour = 2; o.OutsideAt = t; advA += 0.1f; fight = "siege_outside"; reckon = perks;
                        if (!double.IsNaN(attackers.HitOutside)) hitA = attackers.HitOutside;
                        if (!double.IsNaN(defenders.HitOutside)) hitD = defenders.HitOutside;
                    }
                    float jp = j.Power > 0 ? j.Power : j.Attackers ? (float)pA : (float)pD;
                    if (!(j.Men > 0)) continue;
                    List<TroopSpread.Group> side = j.Attackers ? gA : gD;
                    side.AddRange(TroopSpread.Groups(j.Spread, j.Men, jp));
                    if (side.Count > TroopSpread.MaxGroups) TroopSpread.Merge(side, TroopSpread.MaxGroups);
                    if (j.Attackers)
                    {
                        if (j.Morale >= 0 && A + j.Men > 0) mA = (mA * A + j.Morale * j.Men) / (A + j.Men);
                        A += j.Men; pA = TroopSpread.MeanPower(gA, pA);
                    }
                    else
                    {
                        if (j.Morale >= 0 && D + j.Men > 0) mD = (mD * D + j.Morale * j.Men) / (D + j.Men);
                        D += j.Men; pD = TroopSpread.MeanPower(gD, pD);
                    }
                    if (perks) { (j.Attackers ? fA : fD).AddRange(ForceTraits.Join(new[] { (j.Forces, j.Men) })); reckon = true; }
                }
                if (reckon) { perkA = ForceTraits.Factor(fA, true, fD, fight); perkD = ForceTraits.Factor(fD, false, fA, fight); reckon = false; }
                StrikesPerRound(storm, town, walls, A, D, out double sA, out double sD);
                if (retreating == "attackers") sA = 0;
                if (retreating == "defenders") sD = 0;
                // the defenders' morale floor of 30 holds only behind the walls, while the battle is a storm (module 0.24.7)
                double mDeff = defenders.Walls && storm ? Math.Max(30, mD) : mD;
                double lossD = Struck(gA, A, gD, D, sA, advA, mA, mDeff, hitA, kD, perkA);
                double lossA = Struck(gD, D, gA, A, sD, defenders.Advantage, mDeff, mA, hitD, kA, perkD);
                if (first) { o.AttackerLossPerHour = lossA * perHour; o.DefenderLossPerHour = lossD * perHour; first = false; }
                bool aLost = lossA > 1.3 * lossD && lossA > lossD + 1 && lossA > 0.02 * A;
                bool dLost = lossD > 1.3 * lossA && lossD > lossA + 1 && lossD > 0.02 * D;
                // the game counts each side's lost rounds in a row (a round only one side can lose)
                if (aLost) { mA -= retreating == "attackers" ? 1 : 3; lostA++; } else lostA = 0;
                if (dLost) { mD -= retreating == "defenders" ? 1 : 3; lostD++; } else lostD = 0;
                A -= lossA;
                D -= lossD;
                Fall(gA, kA);
                Fall(gD, kD);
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

        /// <summary>
        /// The men a side's blows knock down in a round (module 0.27.3): each of the blows pairs a random man of the striking side with a random man of the struck
        /// side (as the game picks them), each pair by its own powers (HitChance); into gets each struck group's share. With one group a side it is the old rule
        /// exactly: blows x the hit chance at the two mean powers, at most the struck side's men.
        /// </summary>
        private static double Struck(List<TroopSpread.Group> strikers, double sMen, List<TroopSpread.Group> struck, double tMen, double blows, float advantage,
                                     double sMorale, double tMorale, double hit, double[] into, double perks = 0)
        {
            for (int i = 0; i < struck.Count && i < into.Length; i++) into[i] = 0;
            if (!(blows > 0) || !(tMen > 0) || !(sMen > 0) || strikers.Count == 0 || struck.Count == 0) return 0;
            if (strikers.Count == 1 && struck.Count == 1)
            {
                double one = Math.Min(tMen, blows * Math.Min(1, HitChance((float)strikers[0].Power, (float)struck[0].Power, advantage, sMorale, tMorale, perks) * hit));
                into[0] = one;
                return one;
            }
            double morale = 1 + 0.005 * (Math.Min(sMorale - 50, 0) - Math.Max(tMorale - 50, 0)) + perks;
            double b = 0.295 * Math.Max(0.1, advantage) * morale;
            double total = 0;
            for (int t = 0; t < struck.Count; t++)
            {
                TroopSpread.Group g = struck[t];
                if (!(g.Men > 0)) continue;
                double k = 0;
                foreach (TroopSpread.Group s in strikers)
                    if (s.Men > 0) k += s.Men / sMen * Math.Min(1, Math.Max(0, Math.Min(1, b * s.P07 / g.P07)) * hit);
                // the blows that land on this group: its share of the side's men, each knocking with chance k; never more than its men
                double lost = g.Men * Math.Min(1, blows * k / tMen);
                into[t] = lost;
                total += lost;
            }
            return total;
        }

        /// <summary>Takes each group's fallen men off (Struck's shares).</summary>
        private static void Fall(List<TroopSpread.Group> g, double[] lost)
        {
            for (int i = 0; i < g.Count && i < lost.Length; i++) g[i].Men = Math.Max(0, g[i].Men - lost[i]);
        }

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

        public static BattleSide Copy(BattleSide s) => new BattleSide { Men = s.Men, Power = s.Power, Advantage = s.Advantage, Morale = s.Morale, Walls = s.Walls, LedByPlace = s.LedByPlace, Hit = s.Hit, HitOutside = s.HitOutside, Spread = s.Spread, Forces = s.Forces };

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
