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
                    foreach (Action part in new Action[] { bench.OffAtFirst, bench.Levels, bench.WrittenWrong, bench.Apart, bench.PaceAndAge, bench.Keys, bench.WrittenAndRead })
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
                        MyLevel storm = level < MyLevel.Talk ? level : MyLevel.Talk;
                        Check(Fine(o) && o.Lieutenant == level && o.LevelIn(BattleKind.Field) == level && o.LevelIn(BattleKind.Storm) == storm, (level == MyLevel.Orders ? "battle-lieutenant.sieges-show" : "battle-lieutenant.steps") + ": [" + line + "]: " + level + " in the field, " + storm + " in a storm, where it orders nothing (" + All(o) + "; " + o.LevelIn(BattleKind.Field) + ", " + o.LevelIn(BattleKind.Storm) + ")");
                        Check(new[] { BattleKind.Ambush, BattleKind.Hideout, BattleKind.Sea, BattleKind.LordsHall, (BattleKind)99, (BattleKind)(-1) }.All(k => o.LevelIn(k) == MyLevel.Off), "contract, settings: [" + line + "]: in an ambush, a hideout, at sea, in the lords' hall and in a battle of a kind nobody has heard of nothing of it runs");
                    }
                Check(MyLevel.Off < MyLevel.Marks && MyLevel.Marks < MyLevel.Talk && MyLevel.Talk < MyLevel.Orders && default(MyLevel) == MyLevel.Off, "battle-lieutenant.steps: each level holds what stands before it, and unsaid it is off");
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
                Check(o.LevelIn(BattleKind.Field) == MyLevel.Orders && o.LevelIn(BattleKind.Storm) == MyLevel.Talk && Kinds.All(k => o.StaysOut(k) != null), "battle-lieutenant.sieges-show: no switch of the enemy's agent lets my lieutenant order in a storm, nor does mine bring that agent in (" + All(o) + ")");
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
