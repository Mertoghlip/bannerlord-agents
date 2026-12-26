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
        /// The settings of my lieutenant in battle.txt (ontology/contracts/battle-lieutenant.md, sections 1, 4 and 9): how much of it runs in which battle, and that the enemy's agent and my lieutenant don't lean on each
        /// other's switches. Written from the entries and the contract alone; each check begins with the id of the entry it tests, or with "contract".
        /// </summary>
        private static void BattleSideUnitTests()
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                foreach (string culture in new[] { "de-DE", "tr-TR" })
                {
                    CultureInfo.CurrentCulture = new CultureInfo(culture);
                    var bench = new BattleSideBench();
                    foreach (Action part in new Action[] { bench.OffAtFirst, bench.Levels, bench.InSieges, bench.WrittenWrong, bench.Apart, bench.PaceAndAge, bench.Keys, bench.WrittenAndRead })
                    {
                        try { part(); }
                        catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
                    }
                }
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        private sealed class BattleSideBench
        {
            private static readonly BattleKind[] Kinds = { BattleKind.Field, BattleKind.Storm, BattleKind.Ambush, BattleKind.Hideout, BattleKind.Sea, BattleKind.LordsHall };
            private static BattleOptions Read(params string[] lines) => BattleOptions.Read(lines);
            private static bool Fine(BattleOptions o) => string.IsNullOrWhiteSpace(o.Problem);
            private static string N(double d) => d.ToString("R", CultureInfo.InvariantCulture);
            private static string All(BattleOptions o) => o.Lieutenant + ", pace " + N(o.Pace) + ", old " + N(o.Old) + ", keys " + string.Join(" ", o.Keys ?? new string[0]) + (Fine(o) ? "" : "; " + o.Problem);
            private static bool Usual(BattleOptions o) => o.Lieutenant == MyLevel.Off && o.Pace == 0.25 && o.Old == 60 && o.Keys != null && o.Keys.SequenceEqual(new[] { "B", "P", "M", "C" });

            public void OffAtFirst()
            {
                foreach (var (what, o) in new[] { ("a new one", new BattleOptions()), ("one read from an empty file", Read()), ("one read from no lines at all", BattleOptions.Read(null)), ("a file that switches on the enemy's agent, its trial and sieges", Read("battle_agent = on", "battle_trial = on", "battle_sieges = on")) })
                    Check(Usual(o) && Fine(o) && Kinds.All(k => o.LevelIn(k) == MyLevel.Off), "battle-lieutenant.steps: it ships as off: " + what + " lets nothing of it run in any battle (" + All(o) + ")");
            }

            public void Levels()
            {
                foreach (var (word, level) in new[] { ("off", MyLevel.Off), ("marks", MyLevel.Marks), ("talk", MyLevel.Talk), ("orders", MyLevel.Orders) })
                    foreach (string line in new[] { "battle_lieutenant = " + word, "battle_lieutenant=" + word, "  Battle_Lieutenant =  " + word.ToUpperInvariant() + "  " })
                    {
                        BattleOptions o = Read(line);
                        Check(Fine(o) && o.Lieutenant == level && o.LevelIn(BattleKind.Field) == level && o.LevelIn(BattleKind.Storm) == level, (level == MyLevel.Orders ? "battle-my-sieges.switch" : "battle-lieutenant.steps") + ": [" + line + "]: " + level + " in the field, and the same in a siege unless its own setting says less (" + All(o) + "; " + o.LevelIn(BattleKind.Field) + ", " + o.LevelIn(BattleKind.Storm) + ")");
                        Check(new[] { BattleKind.Ambush, BattleKind.Hideout, BattleKind.Sea, BattleKind.LordsHall, (BattleKind)99, (BattleKind)(-1) }.All(k => o.LevelIn(k) == MyLevel.Off), "contract, settings: [" + line + "]: in an ambush, a hideout, at sea, in the lords' hall and in a battle of a kind nobody has heard of nothing of it runs");
                    }
                Check(MyLevel.Off < MyLevel.Marks && MyLevel.Marks < MyLevel.Talk && MyLevel.Talk < MyLevel.Orders && default(MyLevel) == MyLevel.Off, "battle-lieutenant.steps: each level holds what stands before it, and unsaid it is off");
            }

            /// <summary>How far it goes in a siege is set apart, and it never goes further there than in the field.</summary>
            public void InSieges()
            {
                var words = new[] { ("off", MyLevel.Off), ("marks", MyLevel.Marks), ("talk", MyLevel.Talk), ("orders", MyLevel.Orders) };
                foreach (var (word, level) in words)
                    foreach (var (siege, its) in words)
                    {
                        BattleOptions o = Read("battle_lieutenant = " + word, "battle_lieutenant_sieges = " + siege), turned = Read("battle_lieutenant_sieges = " + siege, "battle_lieutenant = " + word);
                        MyLevel lower = level < its ? level : its;
                        Check(Fine(o) && o.LevelIn(BattleKind.Storm) == lower && turned.LevelIn(BattleKind.Storm) == lower && o.LevelIn(BattleKind.Field) == level && o.LevelIn(BattleKind.LordsHall) == MyLevel.Off, "battle-my-sieges.switch: " + word + " in the field and " + siege + " in sieges: there the lower of the two, " + lower + ", whichever line comes first (" + o.LevelIn(BattleKind.Storm) + ", field " + o.LevelIn(BattleKind.Field) + ")");
                        BattleOptions back = Read(o.Written().Replace("\r\n", "\n").Split('\n'));
                        Check(back.LevelIn(BattleKind.Storm) == lower && back.LevelIn(BattleKind.Field) == level && Fine(back), "contract, settings: and so it is read back from what is written into the file (" + word + ", " + siege + ")");
                    }
                foreach (string odd in new[] { "on", "yes", "talk, orders", "3", "command" })
                {
                    BattleOptions o = Read("battle_lieutenant = orders", "battle_lieutenant_sieges = " + odd);
                    Check(!Fine(o) && o.LevelIn(BattleKind.Field) == MyLevel.Orders, "contract, settings: [battle_lieutenant_sieges = " + odd + "] is none of its words, and it is said (" + o.LevelIn(BattleKind.Storm) + " in a siege; " + All(o) + ")");
                }
            }

            public void WrittenWrong()
            {
                foreach (string odd in new[] { "on", "yes", "order", "command", "3", "true", "", "orders please", "talk, orders", "-1" })
                {
                    BattleOptions o = Read("battle_lieutenant = " + odd);
                    Check(o.Lieutenant == MyLevel.Off && (!Fine(o) || odd == ""), "battle-lieutenant.steps: [battle_lieutenant = " + odd + "] is none of its words: it stays off, and it is said (" + All(o) + ")");
                }
            }

            /// <summary>Either runs without the other.</summary>
            public void Apart()
            {
                foreach (string agent in new[] { "off", "on" })
                    foreach (string mine in new[] { "off", "marks", "talk", "orders" })
                    {
                        BattleOptions both = Read("battle_agent = " + agent, "battle_lieutenant = " + mine), without = Read("battle_agent = " + agent), alone = Read("battle_lieutenant = " + mine);
                        Check(Kinds.All(k => both.StaysOut(k) == null == (without.StaysOut(k) == null)) && Kinds.All(k => both.LevelIn(k) == alone.LevelIn(k)) && both.Agent == without.Agent && both.Trial == without.Trial && both.Orders == without.Orders,
                              "battle-lieutenant.apart: the enemy's agent " + agent + ", my lieutenant " + mine + ": each joins the battles it would join alone");
                    }
                BattleOptions o = Read("battle_lieutenant = orders", "battle_orders = off", "battle_place = off", "battle_sieges = on", "battle_any_enemy = on");
                Check(o.LevelIn(BattleKind.Field) == MyLevel.Orders && Kinds.All(k => o.StaysOut(k) != null), "battle-lieutenant.apart: no switch of mine brings the enemy's agent into a battle (" + All(o) + ")");
                foreach (string agents in new[] { "off", "on" })
                {
                    o = Read("battle_lieutenant = orders", "battle_lieutenant_sieges = talk", "battle_agent = on", "battle_sieges = " + agents);
                    Check(o.LevelIn(BattleKind.Storm) == MyLevel.Talk, "battle-my-sieges.switch: nor does the switch for the agent's sieges (" + agents + ") change how far my lieutenant goes there (" + o.LevelIn(BattleKind.Storm) + ")");
                }
            }

            public void PaceAndAge()
            {
                foreach (var (line, pace, old, fine) in new[]
                {
                    ("battle_lieutenant_pace = 0.5", 0.5, 60.0, true), ("battle_lieutenant_pace = 1", 1.0, 60.0, true), ("battle_lieutenant_pace = 0.1", 0.1, 60.0, true), ("battle_lieutenant_pace = 0.09", 0.25, 60.0, false), ("battle_lieutenant_pace = 0", 0.25, 60.0, false), ("battle_lieutenant_pace = -1", 0.25, 60.0, false),
                    ("battle_lieutenant_pace = 1.01", 0.25, 60.0, false), ("battle_lieutenant_pace = slow", 0.25, 60.0, false), ("battle_lieutenant_pace = NaN", 0.25, 60.0, false), ("battle_lieutenant_old = 10", 0.25, 10.0, true), ("battle_lieutenant_old = 600", 0.25, 600.0, true), ("battle_lieutenant_old = 9", 0.25, 60.0, false),
                    ("battle_lieutenant_old = 601", 0.25, 60.0, false), ("battle_lieutenant_old = never", 0.25, 60.0, false), ("battle_lieutenant_old = 32.5", 0.25, 32.5, true)
                })
                {
                    BattleOptions o = Read("battle_lieutenant = talk", line);
                    bool within = o.Pace >= 0.1 && o.Pace <= 1 && o.Old >= 10 && o.Old <= 600 && (line.Contains("pace") ? o.Old == old : o.Pace == pace);
                    Check((fine ? o.Pace == pace && o.Old == old && Fine(o) : within) && o.Lieutenant == MyLevel.Talk, (line.Contains("pace") ? "battle-lieutenant.pace" : "battle-lieutenant.answer-old") + ": [" + line + "]" + (fine ? " is taken" : " is out of its limits, and the setting stays within them") + " (" + All(o) + ")");
                }
            }

            public void Keys()
            {
                foreach (var (line, keys) in new[] { ("B, P, M, C", "B P M C"), ("G, J, U, K", "G J U K"), ("g,j,u,k", "G J U K"), ("C, M, P, B", "C M P B") })
                {
                    BattleOptions o = Read("battle_lieutenant_keys = " + line);
                    Check(o.Keys != null && string.Join(" ", o.Keys).ToUpperInvariant() == keys && Fine(o), "contract, settings: [battle_lieutenant_keys = " + line + "] gives the four keys (" + All(o) + ")");
                }
                foreach (string line in new[] { "B, P, M", "B, P, M, B", "B, P, M, C, D", "", "B P M C D E", ", , ,", "B, P, , C", "b, B, M, C" })
                {
                    BattleOptions o = Read("battle_lieutenant_keys = " + line);
                    Check(o.Keys != null && o.Keys.SequenceEqual(new[] { "B", "P", "M", "C" }) && (line == "" || !Fine(o)), "contract, settings: [battle_lieutenant_keys = " + line + "] isn't four different keys: all four stay as usual, and it is said (" + All(o) + ")");
                }
            }

            public void WrittenAndRead()
            {
                var o = new BattleOptions { Lieutenant = MyLevel.Talk, Pace = 0.4, Old = 95.5, Keys = new[] { "G", "J", "U", "K" }, Agent = true, LeastGap = 12.5 };
                BattleOptions back = Read(o.Written().Replace("\r\n", "\n").Split('\n'));
                Check(back.Lieutenant == MyLevel.Talk && back.Pace == 0.4 && back.Old == 95.5 && string.Join(" ", back.Keys) == "G J U K" && back.Agent && back.LeastGap == 12.5 && Fine(back), "contract, settings: what is written into the file is read back as it was (" + All(back) + ")");
                back = Read(new BattleOptions().Written().Replace("\r\n", "\n").Split('\n'));
                Check(Usual(back) && Fine(back), "battle-lieutenant.steps: and the file as it ships reads as off (" + All(back) + ")");
            }
        }
    }
}
