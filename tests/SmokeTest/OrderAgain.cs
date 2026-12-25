using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Library;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Dec 24, found by a second reader: a lord an order left standing at a place goes back there after a food trip or a shelter, and when the same order is given again
        /// (Runner.GoBack, SameAgain); and at the order door, the same order again keeps its run unless that works by an older definition of ours.
        /// </summary>
        private static void OrderAgainTests()
        {
            var moves = new List<KeyValuePair<int, Move>>();
            var released = new List<int>();
            Action<int, Move> keptMove = Runner.MoveSink;
            Action<int, string> keptRelease = Runner.ReleaseSink;
            Brain.Reset("smoketest-again", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", Path.Combine(Path.GetTempPath(), "BannerlordAgents-smoketest", "again_orcs"), "live", "all") }, null);
            Runner.Reset();
            Runner.MoveSink = (id, m) => moves.Add(new KeyValuePair<int, Move>(id, m));
            Runner.ReleaseSink = (id, why) => released.Add(id);
            var guards = new List<KeyValuePair<int, JObject>>();
            Action<int, JObject> keptThen = Runner.ThenSink;
            Runner.ThenSink = (id, then) => guards.Add(new KeyValuePair<int, JObject>(id, then));
            try
            {
                double h = 170000;
                string lost = null;
                PartyRow foe = null;
                var me = new PartyRow
                {
                    Id = "p_again", Leader = "lord_again", Name = "Lagduf", Faction = "orcs", Kind = "lord", Men = 300, SizeLimit = 400, Strength = 300, Speed = 5, FoodDays = 20, FoodItems = 200, FoodEats = 10,
                    X = 130, Y = 100, Doing = "Hold", Spottable = true, Gold = 3000
                };
                void Hour()
                {
                    Snapshot s = foe != null ? ToolWorld(++h, me, foe) : ToolWorld(++h, me);
                    s.SettlementById["village_orc"].MarketFood = 120;
                    if (lost != null) s.SettlementById[lost].Faction = "player_k";
                    Diag.Hours = h;
                    Brain.OnHour(s);
                }
                string Told() { Files.FlushAll(); return string.Join(" | ", ReadIf(Path.Combine(Brain.Dir, "notices.jsonl")).Split('\n').Where(l => l.Contains("Lagduf")).Select(l => (string)JObject.Parse(l)["text"])); }
                string Last() => moves.Count == 0 ? "none" : moves[moves.Count - 1].Value.ToString();
                int run = 27000;
                void Go(string at) { moves.Clear(); Runner.Start(++run, new ToolOrder { Tool = "goto", Lord = me.Leader, LordName = me.Name, Party = me.Id, At = at, Realm = "orcs" }); }
                void FoodTrip()
                {
                    me.FoodDays = 0;
                    Hour();
                    me.InSettlement = null;
                    me.X = 110; me.Y = 104;
                    Runner.FoodTrip(run, 100, "bought 100 food");
                    me.FoodDays = 20;
                    Hour();
                }

                Hour();
                Go("castle_two");
                me.X = 140; me.InSettlement = "castle_two";
                Hour();
                bool stood = Last() == "hold";
                FoodTrip();
                string back = Last();
                me.X = 140; me.Y = 100; me.InSettlement = "castle_two";
                Hour();
                Check(stood && back == "goto castle_two" && Last() == "hold" && !released.Contains(run), "a lord standing in the castle he was sent to goes back into it after a food trip, and stands there again (" + back + ", then " + Last() + ")");

                me.InSettlement = null;
                me.X = 120;
                Hour();
                moves.Clear();
                Runner.SameAgain(run);
                string note = Runner.TakeReceiptNote(run);
                Check(Last() == "goto castle_two" && note != null && note.Contains("Orc Keep"), "the same order given again sends back a lord who is no longer there, and its receipt says so (" + Last() + "; " + note + ")");
                me.X = 140; me.InSettlement = "castle_two";
                Hour();
                moves.Clear();
                Runner.SameAgain(run);
                Check(moves.Count == 0 && Runner.TakeReceiptNote(run) == null, "given again to one who stands there it changes nothing");

                lost = "castle_two";
                FoodTrip();
                Check(!released.Contains(run) && OnGuard(guards, run) && !OnGuard(guards, run, "castle_two") && !moves.Any(m => m.Value.Place == "castle_two") && Told().Contains("Orc Keep"), "a castle lost while he was away: he doesn't go back, he goes on guard elsewhere and the agent is told (" + Told() + ")");
                Runner.Ended(run, "test over");
                lost = null;

                me.X = 150; me.Y = 100; me.InSettlement = null;
                Hour();
                Go("castle_men");
                me.X = 165;
                Hour();
                FoodTrip();
                Check(Last() == "near castle_men", "one who stood close to an enemy's castle goes back close to it (" + Last() + ")");
                Runner.Ended(run, "test over");

                // a shelter from an army beside the castle he stood near, and back once it has gone
                me.X = 130; me.Y = 100;
                Hour();
                Go("village_orc");
                me.X = 110; me.Y = 104;
                Hour();
                foe = new PartyRow { Id = "p_host", Leader = "lord_host", Name = "Eomer", Faction = "player_k", Kind = "lord", Men = 900, Strength = 1100, Speed = 4, X = 116, Y = 104, Doing = "Hold", Spottable = true };
                Hour();
                bool sheltered = moves.Any(m => m.Value.Verb == "enter" && m.Value.Place == "castle_orc");
                me.X = 100; me.Y = 100; me.InSettlement = "castle_orc";
                foe = null;
                for (int i = 0; i < 8; i++) Hour();
                Check(sheltered && Last() == "goto village_orc", "after a shelter he goes back to the village he stood at (" + sheltered + ", " + Last() + ")");
                Runner.Ended(run, "test over");
            }
            finally
            {
                Runner.Reset();
                Runner.MoveSink = keptMove;
                Runner.ReleaseSink = keptRelease;
                Runner.ThenSink = keptThen;
            }

            AppDomain own = AppDomain.CreateDomain("the same order again at the order door", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (OrderAgainBench)own.CreateInstanceAndUnwrap(typeof(OrderAgainBench).Assembly.FullName, typeof(OrderAgainBench).FullName);
                foreach (string line in bench.Run()) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    /// <summary>The order door on the game's own types (as SiegeDoorBench, in a domain that finds the installed game's DLLs): the same order given twice to one lord.</summary>
    internal sealed class OrderAgainBench : MarshalByRefObject
    {
        public string[] Run()
        {
            InstalledGame.Find();
            return Checks();
        }

        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private static T Bare<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));

        private static void Put(object o, string name, object value, Type from = null)
        {
            for (Type t = from ?? o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, All) ?? t.GetField("<" + name + ">k__BackingField", All);
                if (f == null) continue;
                f.SetValue(f.IsStatic ? null : o, value);
                return;
            }
            throw new MissingFieldException((from ?? o.GetType()).Name, name);
        }

        private static string[] Checks()
        {
            var lines = new List<string>();
            void Check(bool ok, string what) => lines.Add((ok ? "+" : "-") + "the same order again: " + what);
            try { Door(Check); }
            catch (Exception e) { Check(false, "the order door could not be tried on the game's own types: " + e.ToString().Replace("\r\n", " | ")); }
            return lines.ToArray();
        }

        private static void Door(Action<bool, string> check)
        {
            var campaign = Bare<Campaign>();
            object time = FormatterServices.GetUninitializedObject(typeof(Campaign).Assembly.GetType("TaleWorlds.CampaignSystem.MapTimeTracker"));
            Put(null, "TimeTicksPerHour", 1000L, typeof(CampaignTime));
            Put(time, "_numTicks", typeof(CampaignTime).GetField("_numTicks", All).GetValue(CampaignTime.Hours(112000)));
            Put(campaign, "MapTimeTracker", time);
            var objects = Bare<CampaignObjectManager>();
            Put(objects, "_mobileParties", new MBList<MobileParty>());
            Put(objects, "_lordParties", new MBList<MobileParty>());
            Put(campaign, "CampaignObjectManager", objects);
            Put(null, "Current", campaign, typeof(Campaign));
            var p = Bare<MobileParty>();
            p.StringId = "p_again";
            var ai = Bare<MobilePartyAi>();
            Put(ai, "_mobileParty", p);
            Put(p, "Ai", ai);
            Put(p, "_attachedParties", new MBList<MobileParty>());
            var party = Bare<PartyBase>();
            Put(party, "MobileParty", p);
            Put(party, "MemberRoster", Bare<TaleWorlds.CampaignSystem.Roster.TroopRoster>());
            Put(p, "Party", party);
            var lord = Bare<Hero>();
            lord.StringId = "lord_again";
            string Give(out AgentChannel.AgentOrder a)
            {
                var o = new ToolOrder { Tool = "hold", Lord = lord.StringId, LordName = lord.StringId, Party = p.StringId };
                a = new AgentChannel.AgentOrder { Lord = lord.StringId, Do = "hold" };
                string status = "refused";
                string said = Orders.GiveTool(lord, p, Library.Get("hold"), o, a, null, "agent", "hold", "lord_again hold", new List<string>(), ref status);
                return status + ": " + said;
            }
            Give(out AgentChannel.AgentOrder first);
            string same = Give(out AgentChannel.AgentOrder second);
            check(first.ToolRun > 0 && second.ToolRun == first.ToolRun && same.Contains("already holds this very order"), "it goes on as it runs (" + same + ")");
            // the run was carried on from a save made before the definition changed
            var active = (IList)typeof(Orders).GetField("Active", All).GetValue(null);
            foreach (Orders.HandOrder held in active) held.Definition = OrderRules.DefinitionOf("ours", "{ \"tool\": \"hold\", \"about\": \"as it was\" }");
            string anew = Give(out AgentChannel.AgentOrder third);
            string kept = Give(out AgentChannel.AgentOrder fourth);
            check(third.ToolRun != first.ToolRun && anew.StartsWith("applied", StringComparison.Ordinal) && anew.Contains("older version") && active.Count == 1 && fourth.ToolRun == third.ToolRun && !kept.Contains("older version"),
                  "a run that works by an older definition of ours is replaced by the present one, once (" + anew + " | " + kept + ")");
            check(OrderRules.DefinitionOf("ours", "a\r\nb") == OrderRules.DefinitionOf("ours", "a\nb") && OrderRules.DefinitionOf("orcs", "a") == null, "a definition's line ends don't make it another, and an agent's own tool goes by its version");
        }
    }
}
