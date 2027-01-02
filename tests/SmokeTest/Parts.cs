using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using BannerlordAgents;
using BannerlordAgents.Tools;

namespace SmokeTest
{
    /// <summary>
    /// The whole test in parts that can run side by side (Jan 2, 2027): each in a program of its own, from the same beginning (Program.Begin), in any order. Without arguments everything still runs in one
    /// go, in the order of this list. "--parts" lists them, "--part (name)" runs one, "--parts-check" makes sure of the list itself.
    /// </summary>
    internal static partial class Program
    {
        /// <summary>Where a part works: the folder of this run, the made-up campaign's records, and its agent's folder.</summary>
        private sealed class Ground
        {
            public string Root, Dir, AgentDir;
            /// <summary>From the part "lieutenant" on: his channel's folder, and an hour of the world in which he serves the player.</summary>
            public string Channel;
            public Func<double, Snapshot> Seated;
        }

        private sealed class Part
        {
            public readonly string Name;
            public readonly Action<Ground> Run;
            /// <summary>Parts whose story this one goes on from, by name: run before it, their own checks said only when one fails.</summary>
            public readonly string[] Needs;
            /// <summary>It measures time, so nothing else may run beside it. And: about how much memory it needs, in GB, when that is more than 2; 0 otherwise.</summary>
            public readonly bool Alone;
            public readonly int Big;
            /// <summary>Checks the run in one go doesn't have; it leaves this part out.</summary>
            public readonly bool More;
            /// <summary>Two parts with the same word never run side by side: they would fight over something outside their folders. Null: none.</summary>
            public readonly string Apart;
            /// <summary>How long it usually takes, for whoever hasn't measured it yet; 60 where nobody has, so that it begins early.</summary>
            public readonly int Seconds;
            /// <summary>Which piece of a long group this is, told by its name: "their-agent.2" is 2 (GroupPieces); 0: the whole group. And how many there are, by this list.</summary>
            public int Piece => int.TryParse(Name.Split('.').Last(), out int n) ? n : 0;
            public int Of => Piece == 0 ? 0 : Parts.Count(p => p.Name.StartsWith(Name.Split('.')[0] + ".", StringComparison.Ordinal));

            /// <summary>Runs it, with what it needs told.</summary>
            public void Go(Ground g)
            {
                GroupPieces.Set(Piece, Of);
                try { Run(g); }
                finally { GroupPieces.Set(0, 0); }
            }
            public string Marks => string.Join(",", new[] { Alone ? "alone" : null, More ? "more" : null, Big > 0 ? "big-" + Big : null, Apart == null ? null : "apart-" + Apart }.Where(x => x != null).DefaultIfEmpty("-"));

            public Part(string name, Action<Ground> run, string needs = null, bool alone = false, bool more = false, int big = 0, string apart = null, int seconds = 1)
            {
                Apart = apart;
                Name = name;
                Run = run;
                Needs = needs?.Split(' ') ?? new string[0];
                Alone = alone;
                Big = big;
                More = more;
                Seconds = seconds;
            }
        }

        private const string Beginning = "beginning";

        /// <summary>The groups before this one were written for the older guard order and danger rule (Begin); it and all after it run with those that ship.</summary>
        private const string Shipped = "defend";
        private static void AsShipped()
        {
            Library.SwapForTest("defend", null);
            Library.DangerHours.Default = 3;
        }

        /// <summary>Every part, in the order of the run in one go.</summary>
        private static readonly Part[] Parts =
        {
            new Part(Beginning, g => { }),   // what every part starts from: its checks are said and counted here alone
            new Part("first-hours", g => FirstHours(g), seconds: 2),
            new Part("tools", g => ToolTests(g.Dir, g.AgentDir), needs: "first-hours", seconds: 8),
            new Part("dashboard", g => DashboardTests(g.Root, g.Dir), needs: "first-hours tools", seconds: 8),
            new Part("earlier-save", g => EarlierSave(g), needs: "first-hours tools", seconds: 7),
            new Part("two-realms", g => TwoRealmsTests(g.Root, g.AgentDir)),
            new Part("folder-agents", g => FolderAgentsTests(g.Root, g.AgentDir)),
            new Part("lieutenant", g => LieutenantTests(g), needs: "folder-agents"),
            new Part("lieutenant-load", g => LieutenantLoadTests(g.Channel), needs: "folder-agents lieutenant", seconds: 2),
            new Part("lieutenant-gold", g => LieutenantGoldTests(g.Channel), needs: "folder-agents lieutenant", seconds: 11),
            new Part("lieutenant-grain", g => LieutenantGrainChecks(g.Channel), needs: "folder-agents lieutenant", seconds: 3),
            new Part("lieutenant-wakes", g => LieutenantWakesTests(), needs: "folder-agents lieutenant"),
            new Part("front-wakes-game", g => FrontWakesChecks(), needs: "folder-agents lieutenant"),   // Dec 30: what wakes a front in my lieutenant's hands, when it looks, and how it is read
            new Part("lieutenant-battle-checks", g => LieutenantBattleChecks(), needs: "folder-agents lieutenant"),
            new Part("lieutenant-battle-game", g => LieutenantBattleGameChecks(), needs: "folder-agents lieutenant", seconds: 2),
            new Part("lieutenant-lines", g => LieutenantLinesTests(), needs: "folder-agents lieutenant"),   // Dec 26: a line my lieutenant gave, what became of men sent somewhere, and what in an order had no use
            new Part("building-gold", g => BuildingGoldTests(g.Channel), needs: "folder-agents lieutenant", seconds: 5),
            new Part("refused-sent-held", g => RefusedSentHeldChecks(g.Channel), needs: "folder-agents lieutenant", seconds: 16),
            new Part("garrison-who-orders", g => GarrisonWhoOrdersChecks(g.Channel), needs: "folder-agents lieutenant", seconds: 6),
            new Part("proposals-and-next", g => ProposalsAndNextChecks(g.Channel), needs: "folder-agents lieutenant", seconds: 7),
            new Part("lieutenant-news", g => LieutenantNewsChecks(g.Channel), needs: "folder-agents lieutenant", seconds: 4),   // Dec 30: what the game says of orders reaches my lieutenant whole, and me the grave kind
            new Part("rulers-own-order", g => RulersOwnOrderChecks(), needs: "folder-agents lieutenant", seconds: 2),   // Dec 25: what I do by hand with a lord my lieutenant orders (orders.rulers-waiting, orders.ruler-first)
            new Part("front-talk-game.1", g => FrontTalkChecks(g.Channel), needs: "folder-agents lieutenant", seconds: 23),   // Dec 30: a front in my lieutenant's hands in the game: its messages and answers, my own orders, its reports, the window, saves, taking it back
            new Part("front-talk-game.2", g => FrontTalkChecks(g.Channel), needs: "folder-agents lieutenant", seconds: 25),
            new Part("front-talk-game.3", g => FrontTalkChecks(g.Channel), needs: "folder-agents lieutenant", seconds: 23),
            new Part("front-card-game", g => FrontCardChecks(), needs: "folder-agents lieutenant"),   // Dec 30: a front handed to my lieutenant: its card, how it begins and ends, and which orders it allows
            new Part("catch-up-lieutenant", g => CatchUpLieutenantTests(g.Seated, g.Channel), needs: "folder-agents lieutenant"),
            new Part("save-history", g => SaveHistoryTests(g.AgentDir)),
            new Part("helper", g => HelperTests(g.Root, g.AgentDir)),
            new Part("record", g => RecordTests(g.Root, g.AgentDir), seconds: 2),
            new Part("language", g => LanguageTests(g.Root, g.AgentDir), seconds: 3),
            new Part("own-tool", g => OwnToolTests(g.Root, g.AgentDir), seconds: 5),
            new Part("diplomacy", g => DiplomacyTests(g.Root, g.AgentDir), seconds: 2),
            new Part("allies", g => AlliesTests(g.Root, g.AgentDir)),
            new Part("word-orders", g => WordOrdersTests(g.Root, g.AgentDir)),   // Jan 1, 2027: a word too long, and who is under orders against me
            new Part("news", g => NewsTests(g.Root)),
            new Part("wake", g => WakeTests(g.Root), seconds: 4),
            new Part("watch", g => WatchTests(g.Root), seconds: 2),
            new Part("defend", g => DefendTests(g.Root, g.AgentDir), seconds: 22),
            new Part("fixes-0250", g => Fixes0250Tests(g.Root), seconds: 5),
            new Part("engage-join-0251", g => EngageJoin0251Tests(), seconds: 2),
            new Part("fallen-join", g => FallenJoinTests()),
            new Part("catch-up-rule", g => CatchUpRuleTests()),
            new Part("garrisons-0320", g => Garrisons0320Tests()),
            new Part("garrisons-0321", g => Garrisons0321Tests()),
            new Part("garrisons-clear-zero", g => GarrisonsClearZeroTests()),
            new Part("new-holding", g => NewHoldingChecks()),   // Dec 25: a castle or town just come to my realm keeps its men until an order speaks of them (plans.new-holding)
            new Part("hideouts-0330", g => Hideouts0330Tests()),
            new Part("siege-order", g => SiegeOrderTests(), seconds: 5),
            new Part("siege-door", g => SiegeDoorTests(g.Root)),
            new Part("supply-ends", g => SupplyEndsTests()),   // Dec 24: how a supply order ends on the game's side (the entries supply.ends and supply.next)
            new Part("order-again", g => OrderAgainTests(), seconds: 2),   // Dec 24: back to the place an order left him standing at, and the same order given again
            new Part("recruit-days", g => RecruitDaysTests(), seconds: 4),   // Dec 24: the recruit order's longest time, its own rule in recruit.json
            new Part("camp-attacked", g => CampAttackedChecks()),   // Dec 30: a battle at a siege camp of ours, which has no place of its own when it is outside the walls
            new Part("within-reach", g => WithinReachChecks(), seconds: 2),   // Dec 30: who counts as within reach of a place, and what a load brings back of it
            new Part("save-exit", g => SaveExitTests(g.Root), alone: true, seconds: 7),
            new Part("battle-record-0340", g => BattleRecord0340Tests(g.Root)),
            new Part("battle-record-0341", g => BattleRecord0341Tests(g.Root)),
            new Part("pages-on-request-0300", g => PagesOnRequest0300Tests(g.Root)),
            new Part("chances", g => ChancesTests(g.Root)),
            new Part("recorder-strikers", g => RecorderStrikersTests(g.Root)),
            new Part("battle-wakes", g => BattleWakesUnitTests()),
            new Part("battle-talk-sieges", g => BattleTalkSiegesUnitTests()),
            new Part("battle-safety", g => BattleSafetyUnitTests(g.Root)),
            new Part("battle-forming", g => BattleFormingUnitTests()),
            new Part("battle-spots", g => BattleSpotsUnitTests()),
            new Part("battle-side", g => BattleSideUnitTests()),   // Dec 25: my lieutenant in a battle I fight: how much of it runs where
            new Part("battle-marks", g => BattleMarksUnitTests()),
            new Part("battle-my-side", g => BattleMySideUnitTests()),   // whose men they are, and my own hand
            new Part("lieutenant-battle", g => LieutenantBattleUnitTests(g.Root), seconds: 2),   // the talk, the box and the pace
            new Part("my-formations", g => MyFormationsUnitTests(g.Root), seconds: 4),   // the same on the game's own formations and order menu
            new Part("recorder-counts", g => RecorderCountsTests(g.Root)),
            new Part("recorder-ground", g => RecorderGroundTests(g.Root), seconds: 5),
            new Part("recorder-broken", g => RecorderBrokenTests(g.Root), more: true, big: 8, seconds: 60),
            new Part("battle-runner", g => BattleRunnerUnitTests()),
            new Part("battle-siege-orders", g => BattleSiegeOrdersUnitTests()),   // Dec 26: my lieutenant in sieges: a siege's signs and the orders made of them
            new Part("battle-mine-siege", g => BattleMineSiegeUnitTests()),   // and what I am told of men on their way there
            new Part("my-siege", g => MySiegeUnitTests(g.Root), seconds: 3),   // the same on a castle of the game's own parts: whose men and machines they are
            new Part("every-order", g => EveryOrderUnitTests(g.Root), seconds: 5),   // every formation, my guards among them, with every order it may get
            new Part("battle-first-battle", g => BattleFirstBattleUnitTests()),   // Dec 26: what my first battle against the agent changes
            new Part("their-agent.1", g => TheirAgentUnitTests(g.Root), seconds: 19),   // the enemy's agent on the game's own types, from its first message to the end
            new Part("their-agent.2", g => TheirAgentUnitTests(g.Root), seconds: 19),
            new Part("their-agent.3", g => TheirAgentUnitTests(g.Root), seconds: 28),
            new Part("battle-retreat-bench.1", g => BattleRetreatBenchTests(g.Root), seconds: 33),   // Dec 28: where the enemy's agent may retreat, and its whole army on a retreat, on the same bench
            new Part("battle-retreat-bench.2", g => BattleRetreatBenchTests(g.Root), seconds: 38),
            new Part("battle-retreat-bench.3", g => BattleRetreatBenchTests(g.Root), seconds: 31),
            new Part("battle-storm-bench.1", g => BattleStormBenchTests(g.Root), seconds: 27),   // Jan 2, 2027: a storm the enemy's agent serves in has no retreat, and nobody gives it up
            new Part("battle-storm-bench.2", g => BattleStormBenchTests(g.Root), seconds: 48),
            new Part("battle-storm-bench.3", g => BattleStormBenchTests(g.Root), seconds: 44),
            new Part("battle-storm-bench.4", g => BattleStormBenchTests(g.Root), seconds: 42),
            new Part("battle-idle-bench.1", g => BattleIdleBenchTests(g.Root), seconds: 53),   // Dec 30: the enemy's agent attacks me and stands idle, on the same bench
            new Part("battle-idle-bench.2", g => BattleIdleBenchTests(g.Root), seconds: 31),
            new Part("battle-idle-bench.3", g => BattleIdleBenchTests(g.Root), seconds: 21),
            new Part("battle-placing-bench", g => BattlePlacingBenchTests(g.Root), seconds: 30),   // Jan 1: places that can't be used, and crossings as places, for the enemy's agent and my lieutenant, on the same bench
            new Part("battle-stops", g => BattleStopsUnitTests(g.Root), seconds: 24),   // what I read when a limit ends an agent in a battle, and my own numbers for my formations
            new Part("battle-retreat", g => BattleRetreatUnitTests()),   // Dec 28: which battles the enemy's agent may retreat from, and a full retreat led to its end
            new Part("battle-saved", g => BattleSavedUnitTests()),   // Dec 30: what a retreat made in the open leaves of the army on the map
            new Part("battle-attack", g => BattleAttackUnitTests(), seconds: 2),   // Dec 30: as the attacker the enemy's agent attacks or retreats, and is asked for it when it stands idle
            new Part("dale", g => DaleUnitTests()),   // what the storm of Dale changed: engines that wait, a garrison that fights to the end
            new Part("battle-lines", g => BattleLinesUnitTests()),   // what I read of a line my lieutenant gave, and what in an order had no use
            new Part("simple-orders", g => SimpleOrdersTests(g.Root), seconds: 2),
            new Part("ten-orders", g => TenOrdersTests(g.Root), seconds: 3),
            new Part("relieve-order", g => RelieveOrderTests(g.Root)),
            new Part("relief-together.1", g => ReliefTogetherUnitTests(g.Root), seconds: 9),
            new Part("relief-together.2", g => ReliefTogetherUnitTests(g.Root), seconds: 26),
            new Part("order-any", g => OrderAnyTests(g.Root), seconds: 4),
            new Part("order-harass", g => OrderHarassTests(g.Root), seconds: 2),
            new Part("order-defend", g => OrderDefendTests(g.Root), seconds: 2),
            new Part("order-besiege", g => OrderBesiegeTests(g.Root), seconds: 3),
            new Part("zone", g => ZoneTests(g.Root)),
            new Part("left-at-load", g => LeftAtLoadTests(g.Root), seconds: 2),
            new Part("ways-closed-ground", g => WaysClosedGroundTests(g.Root), seconds: 2),   // Dec 28: a way that ends in water is answered at once, all others as before
            new Part("chronicle-load.1", g => ChronicleLoadTests(g.Root), seconds: 8),   // Dec 28: how the realms' histories are read after a load, while orders go on and reports wait
            new Part("chronicle-load.2", g => ChronicleLoadTests(g.Root), seconds: 19),
            new Part("chronicle-load.3", g => ChronicleLoadTests(g.Root), seconds: 22),
            new Part("chronicle-load.4", g => ChronicleLoadTests(g.Root), seconds: 34),
            new Part("chronicle-load.5", g => ChronicleLoadTests(g.Root), seconds: 24),
            new Part("chronicle-load.6", g => ChronicleLoadTests(g.Root), seconds: 17),
            new Part("grain-gift", g => GrainGiftTests(g.Root), seconds: 4),   // Dec 30: gifts of grain, on the way, turned round, over a save
            new Part("storm-held", g => StormHeldTests(g.Root), seconds: 16),   // Dec 30: what an agent is told of a siege of its own whose storm is held
            new Part("my-grain", g => MyGrainTests(g.Root), seconds: 8),   // Dec 30: grain from my own inventory, in three questions or by my lieutenant on my word
            new Part("inside-a-siege", g => InsideASiegeTests(g.Root)),   // Dec 30: an order given to a lord inside a besieged holding, and who may go out of it
            new Part("order-news", g => OrderNewsTests(g.Root), seconds: 13),   // Dec 30: the order news my lieutenant gets with each message, drawn together, and what I see of it
            new Part("safer-count", g => SaferCountTests(g.Root), seconds: 18),   // Dec 30: who could be at a place within a day, a limit held against them, and the enemy hosts
            new Part("safer-options", g => SaferOptionsTests(g.Root), seconds: 12),   // Dec 30: a limit for pulling back, the food for the way home, a relief that asks and an army that stands ready
            new Part("order-starts", g => OrderStartsTests(g.Root), seconds: 7),   // Dec 30: the numbers my lieutenant's orders start with where they name none
            new Part("orders-begun", g => OrdersBegunTests(g.Root), seconds: 14),   // Dec 30: an order, a gathering or a storm that hasn't begun, and a lord who can't come any more
            new Part("battle-word", g => BattleWordUnitTests()),   // Dec 30: a realm's agent gives its commander a word for battles against me
            new Part("order-times", g => OrderTimesTests()),   // Jan 1, 2027: how long the orders of an hour took, for the log
            new Part("storm-to-the-end", g => StormToTheEndTests()),   // Jan 2, 2027: a storm I defend in person is fought to the end
            new Part("battle-word-channel", g => BattleWordChannelTests(g.Root), seconds: 4),
            new Part("reports-of-jan1", g => ReportsOfJan1Tests(g.Root)),   // Jan 1: no wake report for my own realm in a game I play, names both realms know, and how long the orders take
            new Part("battle-word-orders", g => BattleWordOrdersTests(g.Root)),   // Jan 1: the answer to a word names the lords whose orders lead them at me
            new Part("battle-new-men", g => BattleNewMenTests(), seconds: 17),
            new Part("battle-report", g => BattleReportUnitTests(g.Root), seconds: 29),   // Dec 30: and learns from it why a battle went as it did
            new Part("retreat-rest.1", g => RetreatRestTests(g.Root), seconds: 20),   // Dec 30: an army that has retreated from me keeps away from me for a while
            new Part("retreat-rest.2", g => RetreatRestTests(g.Root), seconds: 28),
            new Part("retreat-rest.3", g => RetreatRestTests(g.Root), seconds: 12),
            new Part("front-wakes", g => FrontWakesUnitTests(g.Root), seconds: 2),   // Dec 30: what wakes a front I handed to my lieutenant, how many answers it may use, and the game slowing down for a danger
            new Part("front-card", g => FrontCardUnitTests(g.Root), seconds: 2),   // Dec 30: the card of a front handed to my lieutenant: how it begins, changes and ends, and which orders it lets through
            new Part("front-talk.1", g => FrontTalkUnitTests(g.Root), seconds: 25),   // Dec 30: a front I hand over to my lieutenant, in the game: my yes, its orders and mine, taking it back, its reports, saves
            new Part("front-talk.2", g => FrontTalkUnitTests(g.Root), seconds: 23),
            new Part("front-talk.3", g => FrontTalkUnitTests(g.Root), seconds: 19),
            new Part("front-talk.4", g => FrontTalkUnitTests(g.Root), seconds: 18),
            new Part("lieutenant-answers", g => LieutenantAnswersTests(g.Root), seconds: 11),   // after which answers my lieutenant goes on hearing me in a battle, and what I read when it is gone
            new Part("one-order-ends", g => OneOrderEndsUnitTests(g.Root), seconds: 6),   // our own code fails at one of my lieutenant's orders in a battle: only that one ends
            new Part("line-asked.1", g => LineAskedUnitTests(g.Root)),
            new Part("line-asked.2", g => LineAskedUnitTests(g.Root), seconds: 32),
            new Part("line-asked.3", g => LineAskedUnitTests(g.Root), seconds: 44),
            new Part("broken-answer", g => BrokenAnswerTests(g.Root), seconds: 29),
            new Part("broken-answer-lieutenant", g => BrokenLieutenantChecks(g.Root), seconds: 22),
            new Part("shaped-places", g => ShapedPlacesUnitTests(), seconds: 4),   // the places along a line I draw on open ground
            new Part("shaped-walls.1", g => ShapedWallsUnitTests(g.Root), big: 3, seconds: 40),   // Dec 27: the line I draw on a castle's wall, and its shooting stations
            new Part("shaped-walls.2", g => ShapedWallsUnitTests(g.Root), seconds: 100),
            new Part("shaped-scatter.1", g => ShapedScatterUnitTests(g.Root), seconds: 6),
            new Part("shaped-scatter.2", g => ShapedScatterUnitTests(g.Root), seconds: 55),
            new Part("shaped-scatter.3", g => ShapedScatterUnitTests(g.Root), seconds: 19),
            new Part("shaped-scatter.4", g => ShapedScatterUnitTests(g.Root), seconds: 38),
            new Part("shaped-men", g => ShapedMenUnitTests(g.Root), seconds: 2),   // the men of a shaped formation: who goes where, each his own place on a wall, the settings
            new Part("shaped-orders.1", g => ShapedOrdersUnitTests(g.Root), seconds: 18),   // a line along points or places, as both agents give it, on the game's own formations too
            new Part("shaped-orders.2", g => ShapedOrdersUnitTests(g.Root), seconds: 19),
            new Part("shaped-supply", g => ShapedSupplyUnitTests(g.Root)),   // stones and arrow barrels: who sets out, which formation throws, their switch
            new Part("supply-castle", g => SupplyCastleUnitTests(g.Root), seconds: 3),   // the same two on the game's own castle: an error ends only them, a garrison goes to no barrel, a pile somebody was ordered to stays his
            new Part("last-files", g => LastFiles(g), needs: "first-hours", seconds: 2),
            new Part("soonest", g => Soonest(), needs: "first-hours tools", seconds: 9),   // the last: in one go it speaks of all lists made in the run, alone of those of the tools
        };

        /// <summary>A line for each part: its name, its marks ("alone", "more", "big-(GB)", "apart-(word)", or "-"), its usual seconds, tabs between. Contract whole-test.</summary>
        private static int ListParts()
        {
            foreach (Part p in Parts) Console.WriteLine(p.Name + "\t" + p.Marks + "\t" + p.Seconds);
            return 0;
        }

        /// <summary>One part alone. The last line says how it went; without that line it broke off. 2: there is no such part.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int RunPart(string name, string root)
        {
            Part part = Parts.FirstOrDefault(p => p.Name == name);
            if (part == null) { Console.WriteLine("There is no part \"" + name + "\". --parts lists them."); return 2; }
            var clock = Stopwatch.StartNew();
            try
            {
                _before = name == Beginning ? null : "the beginning";
                Ground g = Begin(root);
                foreach (string need in part.Needs)
                {
                    _before = need;
                    Parts.First(p => p.Name == need).Go(g);
                }
                _before = null;
                if (Array.IndexOf(Parts, part) > Array.FindIndex(Parts, p => p.Name == Shipped)) AsShipped();
                part.Go(g);
                if (_passed + _failures == 0 && !part.More) Check(false, "a part checks something: " + name + " said nothing");
                if (Facts.SoonestDiffer > 0) Check(false, "a pruned soonest list isn't what ordering all lords or holdings gives (" + Facts.SoonestChecked + " checked, " + Facts.SoonestDiffer + " different)");
            }
            catch (Exception e) { _before = null; Check(false, "the part " + name + " broke off: " + e); }
            Console.WriteLine("-- most memory: " + Process.GetCurrentProcess().PeakPagedMemorySize64 / (1024 * 1024) + " MB");
            Console.WriteLine("PART " + name + ": " + _passed + " passed, " + _failures + " failed, " + Seconds(clock) + " s");
            return _failures == 0 ? 0 : 1;
        }

        /// <summary>Every part in one go, in one program, as the whole test always was.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int RunAll(string root)
        {
            Ground g = Begin(root);
            foreach (Part p in Parts.Where(p => !p.More))
            {
                var clock = Stopwatch.StartNew();
                int passed = _passed, failed = _failures;
                p.Go(g);
                Console.WriteLine("-- part " + p.Name + ": " + (_passed - passed) + " passed, " + (_failures - failed) + " failed, " + Seconds(clock) + " s");
            }
            Console.WriteLine(_failures == 0 ? "\nALL CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            Console.WriteLine("files: " + root);
            return _failures == 0 ? 0 : 1;
        }

        /// <summary>With a point and one digit behind it, whatever this computer writes (contract whole-test).</summary>
        private static string Seconds(Stopwatch clock) => clock.Elapsed.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>
        /// Every pruned "soonest" list made so far was the one that ordering all of them gives (0.21.4), and enough of them were made for that to say something. A part alone says it of its own lists only
        /// when it isn't so (RunPart).
        /// </summary>
        private static void Soonest()
        {
            Check(Facts.SoonestChecked > 50 && Facts.SoonestDiffer == 0, "the pruned soonest lists pick the very lords and holdings ordering them all does (" + Facts.SoonestChecked + " checked, " + Facts.SoonestDiffer + " different)");
            Facts.CheckSoonest = false;
        }

        /// <summary>
        /// The list of parts itself: each name once and in the letters a folder can have, each need a part that stands before it. That every group of the run in one go is in exactly one part needs no
        /// check of its own: that run goes through this very list.
        /// </summary>
        private static int CheckParts()
        {
            Check(Parts.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == Parts.Length, "each part has a name of its own (" + Parts.Length + ")");
            foreach (Part p in Parts)
            {
                if (!p.Name.All(c => c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-' || c == '.')) Check(false, "a part's name has small letters, digits, - and . only: " + p.Name);
                if (p.Piece > 0 && !Enumerable.Range(1, p.Of).All(i => Parts.Any(x => x.Name == p.Name.Split('.')[0] + "." + i))) Check(false, "the pieces of a group are numbered from 1 on: " + p.Name);
                if (p.Piece == 0 && p.Name.Contains(".")) Check(false, "a point in a name stands before the number of a piece: " + p.Name);
                foreach (string n in p.Needs)
                    if (!Parts.TakeWhile(x => x != p).Any(x => x.Name == n)) Check(false, "what " + p.Name + " needs stands before it: " + n);
            }
            Console.WriteLine(_failures == 0 ? "\nALL CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }
    }
}
