using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BannerlordAgents.Battle;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit battle-retreat-map (ontology/contracts/battle-retreat.md, section 5) as far as it needs no game: when a retreat was made in the open, what it leaves of each party, and what the agent is told of it.
        /// Written from the entries and the contract alone; each check begins with the id of the entry it tests, or with "contract" and its section.
        /// </summary>
        private static void BattleSavedUnitTests()
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                var bench = new BattleSavedBench();
                foreach (Action part in new Action[] { bench.Made, bench.MadeInOrder, bench.OneParty, bench.LordsDown, bench.DeadLords, bench.EveryParty, bench.IsTold, bench.ToldOfTheDead, bench.ToldTogether, bench.ByChance })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract 5: " + part.Method.Name + " ended with " + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim()); }
                }
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        private sealed class BattleSavedBench
        {
            private const string InTheOpen = "this battle is fought to the end: there is no \"retreat\" here";
            private static string Q(string s) => s == null ? "nothing" : "\"" + s + "\"";

            // ---------- when it is made ----------

            private const string Storm = "a storm called off is the game's own", LeftBefore = "I left before it was decided", NotMine = "the battle wasn't won for me", NoneStood = "no full retreat stood";

            public void Made()
            {
                string got = BattleSaved.NotMade(null, false, true, true, true);
                Check(got == null, "battle-retreat.made: its whole army is on a retreat in the open, and the battle is declared won for me: the retreat is made (" + Q(got) + ")");
                got = BattleSaved.NotMade(null, false, true, false, false);
                Check(got == LeftBefore, "battle-retreat.left-before: I leave while its army runs, and nothing is declared: no retreat is made (" + Q(got) + ")");
                got = BattleSaved.NotMade(null, false, false, true, true);
                Check(got == NoneStood, "battle-retreat.made: they all panicked, or the game's AI drew them off, and I won: that is no retreat of the agent's (" + Q(got) + ")");
                got = BattleSaved.NotMade(null, false, true, true, false);
                Check(got == NotMine, "battle-retreat.made: mine broke while it ran, and the battle is declared won for it: no retreat (" + Q(got) + ")");
                got = BattleSaved.NotMade(null, true, true, true, true);
                Check(got == Storm, "battle-retreat.storm-saves: a storm called off stays the game's own business (" + Q(got) + ")");
                got = BattleSaved.NotMade(BattleRetreat.Not("sally from a besieged place", "attacker", false, true), false, true, true, true);
                Check(got == BattleRetreat.WithAGarrison, "battle-retreat.with-garrison: a garrison fought beside it: none is made, and the reason is that (" + Q(got) + ")");
                got = BattleSaved.NotMade(InTheOpen, false, true, true, true);
                Check(got == InTheOpen, "battle-retreat.open-to-the-death: it defended in the open: none is made, whatever its men did (" + Q(got) + ")");
            }

            /// <summary>All sixty-four cases: the first reason that holds, in the contract's order.</summary>
            public void MadeInOrder()
            {
                int wrong = 0, all = 0, made = 0; string first = null;
                foreach (string why in new[] { null, InTheOpen })
                    for (int k = 0; k < 16; k++)
                    {
                        bool storm = (k & 1) != 0, stood = (k & 2) != 0, declared = (k & 4) != 0, mine = (k & 8) != 0;
                        string want = storm ? Storm : why ?? (!declared ? LeftBefore : !mine ? NotMine : !stood ? NoneStood : null), got = BattleSaved.NotMade(why, storm, stood, declared, mine);
                        all++; if (got == null) made++;
                        if (got == want) continue;
                        wrong++; first = first ?? "storm " + storm + ", stood " + stood + ", declared " + declared + ", mine " + mine + ", why " + Q(why) + ": " + Q(got) + " and not " + Q(want);
                    }
                Check(wrong == 0 && made == 1, "contract 5, NotMade: of " + all + " cases one alone is a retreat that was made, and each other has the first reason that holds (" + wrong + " otherwise" + (first == null ? "" : ", first " + first) + "; made in " + made + ")");
            }

            // ---------- what is left of a party ----------

            private static SavedParty P(int fit, int down = 0, int before = 0, bool lord = true, bool lordDown = false, bool dead = false, bool takes = false, bool led = false, string name = "Rhia") =>
                new SavedParty { Name = name, Fit = fit, Down = down, HurtBefore = before, HasLord = lord, LordDown = lordDown, LordDead = dead, TakesOver = takes, LedArmy = led };
            private static string Say(SavedParty p) => "beaten " + BattleSaved.Beaten(p) + ", prisoners " + BattleSaved.Prisoners(p) + ", stay " + BattleSaved.Stay(p) + ", lord stays " + BattleSaved.LordStays(p) + ", breaks up " + BattleSaved.BreaksUp(p);

            private static void Is(string rule, string what, SavedParty p, bool beaten, int prisoners, int stay, bool? lordStays, bool breaksUp = false) =>
                Check(BattleSaved.Beaten(p) == beaten && BattleSaved.Prisoners(p) == prisoners && BattleSaved.Stay(p) == stay && (lordStays == null || BattleSaved.LordStays(p) == lordStays) && BattleSaved.BreaksUp(p) == breaksUp, rule + ": " + what + " (" + Say(p) + ")");

            public void OneParty()
            {
                Is("battle-retreat.saves", "300 ran on the order or never came in, nobody was hurt: all 300 stay with their lord", P(300), false, 0, 300, true);
                Is("battle-retreat.knocked-down", "of a party with 300 healthy ones 40 were knocked down in this battle: those 40 become prisoners, and 300 stay", P(300, 40), false, 40, 300, true);
                Is("battle-retreat.knocked-down", "25 more were hurt before this battle: they stay with their lord", P(300, 40, 25), false, 40, 325, true);
                Is("battle-retreat.lord-down", "nobody healthy is left, 40 lie on the field, and their lord with them: the party goes the way of the beaten", P(0, 40, 0, true, true), true, 40, 0, false);
                Is("battle-retreat.lord-down", "nobody healthy is left, and 25 were hurt before it: they are caught with the 40 of this battle", P(0, 40, 25, true, true), true, 65, 0, false);
                Is("contract 5", "a party without a lord, with 80 healthy men: they stay, and there is no lord to stay", P(80, 5, 3, false), false, 5, 83, false);
                Is("contract 5", "nobody is left of it at all, all fell: nothing to catch, nothing that stays", P(0, 0, 0, false), true, 0, 0, false);
            }

            public void LordsDown()
            {
                Is("battle-retreat.lord-down", "its lord was knocked down, and one healthy man is left: he stays with it, hurt", P(1, 40, 0, true, true), false, 40, 2, true);
                Is("battle-retreat.lord-down", "the same with 300 healthy ones and 25 hurt before: 325 and he", P(300, 40, 25, true, true), false, 40, 326, true);
                Is("battle-retreat.lord-down", "he alone is healthy, all his men lie on the field: he is a healthy man, so he gets away alone", P(1, 40), false, 40, 1, true);
                Is("battle-retreat.lord-down", "one man more or less decides it: without the last healthy one he is caught with the rest", P(0, 39, 1, true, true), true, 40, 0, false);
            }

            public void DeadLords()
            {
                Is("battle-retreat.lord-dead", "its lord died in the battle, and nobody there takes over: 300 healthy men and 25 hurt ones don't count as left, and only the 40 of this battle become prisoners", P(300, 40, 25, true, false, true), false, 40, 0, false, true);
                Is("battle-retreat.lord-dead", "he died, and another hero of the party takes over: 325 stay, and the dead lord is in no number", P(300, 40, 25, true, false, true, true), false, 40, 325, false);
                Is("battle-retreat.lord-dead", "he died, and nobody healthy is left: that party is beaten, it doesn't break up, and those hurt before are caught, too", P(0, 40, 25, true, false, true), true, 65, 0, false);
                Is("battle-retreat.lord-dead", "he died and was marked as knocked down as well: he stays with nobody and is counted nowhere", P(300, 40, 25, true, true, true, true), false, 40, 325, false);
                Is("battle-retreat.lord-dead", "he led the army and died: for his own men that changes nothing", P(300, 40, 25, dead: true, led: true), false, 40, 0, false, true);
                Is("battle-retreat.lord-dead", "he led the army and lives: nothing breaks up", P(300, 40, 25, led: true), false, 40, 325, true);
            }

            /// <summary>What must hold for every party there can be: nobody is counted twice, and nobody is lost from sight but where a party breaks up.</summary>
            public void EveryParty()
            {
                int all = 0; var wrong = new List<string>();
                foreach (int fit in new[] { 0, 1, 7, 300 })
                    foreach (int down in new[] { 0, 1, 40 })
                        foreach (int before in new[] { 0, 1, 25 })
                            for (int k = 0; k < 32; k++)
                            {
                                bool lord = (k & 1) != 0, lordDown = (k & 2) != 0, dead = (k & 4) != 0, takes = (k & 8) != 0, led = (k & 16) != 0;
                                if (!lord && (lordDown || dead || takes || led) || takes && !dead || dead && lordDown || lord && !lordDown && !dead && fit == 0) continue;   // there is no such party: a healthy lord is one healthy man
                                SavedParty p = P(fit, down, before, lord, lordDown, dead, takes, led);
                                bool beaten = fit == 0, up = dead && !takes && !beaten, stays = lord && !dead && !beaten;
                                int prisoners = down + (beaten ? before : 0), stay = beaten || up ? 0 : fit + before + (stays && lordDown ? 1 : 0);
                                all++;
                                if (BattleSaved.Beaten(p) != beaten || BattleSaved.BreaksUp(p) != up || BattleSaved.LordStays(p) != stays || BattleSaved.Prisoners(p) != prisoners || BattleSaved.Stay(p) != stay)
                                    wrong.Add("fit " + fit + ", down " + down + ", before " + before + (lord ? ", lord" : "") + (lordDown ? " down" : "") + (dead ? " dead" : "") + (takes ? ", taken over" : "") + ": " + Say(p));
                                else if (!up && BattleSaved.Stay(p) + BattleSaved.Prisoners(p) != fit + down + before + (stays && lordDown ? 1 : 0)) wrong.Add("somebody is missing or counted twice: " + Say(p));
                            }
                Check(wrong.Count == 0, "battle-retreat.saves: " + all + " kinds of party: who is healthy or was hurt before stays, who was knocked down is caught, and nobody is counted twice (" + wrong.Count + " otherwise" + (wrong.Count == 0 ? "" : ", first " + wrong[0]) + ")");
            }

            // ---------- what it is told ----------

            private static void Says(string rule, string what, string want, params SavedParty[] parties)
            {
                string got = BattleSaved.Told(parties);
                Check(got == want, rule + ": " + what + " (" + Q(got) + (got == want ? "" : ", and not " + Q(want)) + ")");
            }

            public void IsTold()
            {
                Says("battle-retreat.told-after", "two parties got away, nobody was hurt", "Your army is left on the map: 500 men in 2 parties.", P(300), P(200, name: "Sevin"));
                Says("battle-retreat.told-after", "one party alone", "Your army is left on the map: 300 men in 1 party.", P(300));
                Says("battle-retreat.told-after", "with who was knocked down, over all parties", "Your army is left on the map: 526 men in 2 parties. 51 of its men are prisoners.", P(300, 40, 25, true, true), P(200, 11, name: "Sevin"));
                Says("battle-retreat.told-after", "one prisoner", "Your army is left on the map: 300 men in 1 party. 1 of its men is a prisoner.", P(300, 1));
                Says("battle-retreat.told-after", "one party is beaten: its men who were hurt before count among the prisoners", "Your army is left on the map: 300 men in 1 party. 25 of its men are prisoners. Nothing is left of the party of Sevin.", P(300), P(0, 20, 5, true, true, name: "Sevin"));
                Says("battle-retreat.told-after", "two are beaten", "Your army is left on the map: 300 men in 1 party. 30 of its men are prisoners. Nothing is left of the parties of Rhia and Sevin.", P(300, name: "Temun"), P(0, 10, 0, true, true), P(0, 20, 0, true, true, name: "Sevin"));
                Says("battle-retreat.told-after", "nobody healthy is left anywhere", "Nothing is left of your army on the map. 30 of its men are prisoners. Nothing is left of the parties of Rhia and Sevin.", P(0, 10, 0, true, true), P(0, 20, 0, true, true, name: "Sevin"));
                string three = BattleSaved.Told(new[] { P(0, 1, 0, true, true), P(0, 1, 0, true, true, name: "Sevin"), P(0, 1, 0, true, true, name: "Temun") }) ?? "";
                Check(three.Contains("of the parties of ") && new[] { "Rhia", "Sevin", "Temun" }.All(n => three.IndexOf(n, StringComparison.Ordinal) == three.LastIndexOf(n, StringComparison.Ordinal) && three.Contains(n)), "battle-retreat.told-after: three are beaten: each is named, once (" + Q(three) + ")");
                string none = BattleSaved.Told(new SavedParty[0]);
                Check(none == "Nothing is left of your army on the map.", "contract 5, Told: no party at all (" + Q(none) + ")");
            }

            public void ToldOfTheDead()
            {
                Says("battle-retreat.lord-dead", "a party breaks up: it isn't counted as left, and is told apart", "Your army is left on the map: 300 men in 1 party. The party of Temun breaks up, for its lord is dead.", P(300), P(200, dead: true, name: "Temun"));
                Says("battle-retreat.lord-dead", "two of them", "Your army is left on the map: 300 men in 1 party. 7 of its men are prisoners. The parties of Temun and Grisha break up, for their lords are dead.", P(300), P(200, 7, 9, dead: true, name: "Temun"), P(100, dead: true, name: "Grisha"));
                Says("battle-retreat.lord-dead", "somebody else leads that party now: it counts as left", "Your army is left on the map: 500 men in 2 parties. Grasha is dead, and somebody else leads that party now.", P(300), P(200, dead: true, takes: true, name: "Grasha"));
                Says("battle-retreat.lord-dead", "the army's leader is dead, and his party breaks up: so does the army", "Your army is left on the map: 300 men in 1 party. The party of Temun breaks up, for its lord is dead. The army breaks up, for its leader is dead.", P(300), P(200, dead: true, led: true, name: "Temun"));
                Says("battle-retreat.lord-dead", "the same where somebody takes his party over", "Your army is left on the map: 500 men in 2 parties. Grasha is dead, and somebody else leads that party now. The army breaks up, for its leader is dead.", P(300), P(200, dead: true, takes: true, led: true, name: "Grasha"));
                Says("battle-retreat.lord-dead", "and where nothing is left of his party", "Your army is left on the map: 300 men in 1 party. 20 of its men are prisoners. Nothing is left of the party of Temun. The army breaks up, for its leader is dead.", P(300), P(0, 20, dead: true, led: true, name: "Temun"));
                Says("battle-retreat.lord-dead", "its leader lives, but nothing is left of his party: the army breaks up for that", "Your army is left on the map: 300 men in 1 party. 20 of its men are prisoners. Nothing is left of the party of Temun. The army breaks up, for nothing is left of its leader's party.", P(300), P(0, 20, lordDown: true, led: true, name: "Temun"));
                Says("battle-retreat.lord-dead", "the only party breaks up: nothing is left", "Nothing is left of your army on the map. The party of Temun breaks up, for its lord is dead.", P(200, dead: true, name: "Temun"));
                Says("battle-retreat.lord-dead", "its leader was knocked down, not killed: the army stays together", "Your army is left on the map: 301 men in 1 party.", P(300, lordDown: true, led: true));
            }

            /// <summary>All six sentences at once, in their order.</summary>
            public void ToldTogether() =>
                Says("contract 5, Told", "everything at once, in the contract's order",
                     "Your army is left on the map: 826 men in 3 parties. 70 of its men are prisoners. Nothing is left of the party of Sevin. The party of Temun breaks up, for its lord is dead. Grasha is dead, and somebody else leads that party now. The army breaks up, for its leader is dead.",
                     P(0, 20, 5, true, true, name: "Sevin"), P(400, 5, dead: true, name: "Temun", led: true), P(200, 0, dead: true, takes: true, name: "Grasha"), P(300, 40, 25, true, true), P(300, name: "Mora"));

            /// <summary>A thousand armies by chance: the numbers told are the sums of the parties, and every party that isn't simply left is named.</summary>
            public void ByChance()
            {
                var rnd = new Random(45); int wrong = 0; string first = null;
                for (int k = 0; k < 1000; k++)
                {
                    var army = new List<SavedParty>();
                    for (int i = 0, n = 2 + rnd.Next(24); i < n; i++)
                    {
                        int fit = rnd.Next(4) == 0 ? 0 : 2 + rnd.Next(900); bool dead = rnd.Next(8) == 0;
                        army.Add(P(fit, rnd.Next(3) == 0 ? 0 : 2 + rnd.Next(300), rnd.Next(2) == 0 ? 0 : rnd.Next(60), true, !dead && (fit == 0 || rnd.Next(3) == 0), dead, dead && rnd.Next(2) == 0, i == 0, "Lord" + (char)('A' + i) + "x"));
                    }
                    int stay = army.Sum(BattleSaved.Stay), left = army.Count(p => BattleSaved.Stay(p) > 0), prisoners = army.Sum(BattleSaved.Prisoners);
                    string told = BattleSaved.Told(army) ?? "";
                    string begin = left == 0 ? "Nothing is left of your army on the map." : "Your army is left on the map: " + stay.ToString(CultureInfo.InvariantCulture) + " men in " + left + (left == 1 ? " party." : " parties.");
                    bool right = told.StartsWith(begin, StringComparison.Ordinal) && told.Contains(prisoners + " of its men are prisoners.") == prisoners > 1
                                 && army.All(p => told.Contains(p.Name) == (p.Fit == 0 || p.LordDead)) && told.EndsWith("The army breaks up, for its leader is dead.", StringComparison.Ordinal) == army[0].LordDead
                                 && told.EndsWith("The army breaks up, for nothing is left of its leader's party.", StringComparison.Ordinal) == (army[0].Fit == 0 && !army[0].LordDead);
                    if (!right) { wrong++; first = first ?? Q(told) + " for " + stay + " in " + left + ", " + prisoners + " prisoners"; }
                }
                Check(wrong == 0, "battle-retreat.told-after: a thousand armies by chance: men, parties and prisoners are the sums, without marks between the thousands, and only parties that weren't simply left are named (" + wrong + " otherwise" + (first == null ? "" : ", first " + first) + ")");
            }
        }
    }
}
