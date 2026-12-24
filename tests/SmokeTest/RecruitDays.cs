using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Dec 24 (the entries recruit.ends and recruit.max-days): the recruit order's longest time stands in its own file and is counted from the hour the order was given, a load
        /// in between included. Its other ends are the tour's own, on the game's side (RecruitTour).
        /// </summary>
        private static void RecruitDaysTests()
        {
            Action<int, Move> keptMove = Runner.MoveSink;
            Action<int, string> keptRelease = Runner.ReleaseSink;
            Action<int, JObject> keptThen = Runner.ThenSink;
            var moves = new List<KeyValuePair<int, Move>>();
            var released = new List<KeyValuePair<int, string>>();
            var then = new List<KeyValuePair<int, JObject>>();
            Runner.MoveSink = (id, m) => moves.Add(new KeyValuePair<int, Move>(id, m));
            Runner.ReleaseSink = (id, why) => released.Add(new KeyValuePair<int, string>(id, why));
            Runner.ThenSink = (id, next) => then.Add(new KeyValuePair<int, JObject>(id, next));
            Brain.Reset("smoketest-days", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", Path.Combine(Path.GetTempPath(), "BannerlordAgents-smoketest", "days_orcs"), "live", "all") }, null);
            Runner.Reset();
            var lord = new PartyRow
            {
                Id = "p_days", Leader = "lord_days", Name = "Ufthak", Faction = "orcs", Kind = "lord", Men = 63, SizeLimit = 100, Strength = 90, Speed = 4, FoodDays = 30, X = 112, Y = 100, Doing = "Hold",
                Spottable = true, Gold = 5000
            };
            void Hour(double h) { Diag.Hours = h; Brain.OnHour(ToolWorld(h, lord)); }
            string Told() { Files.FlushAll(); return ReadIf(Path.Combine(Brain.Dir, "notices.jsonl")); }
            double h0 = 185000;
            Hour(h0);
            Runner.Start(5100, new ToolOrder { Tool = "recruit", Lord = lord.Leader, LordName = lord.Name, Party = lord.Id, At = "castle_two", Realm = "orcs" });
            for (int i = 1; i <= 100; i++) Hour(h0 + i);
            JObject saved = Runner.Export(5100);
            Runner.Ended(5100, "the game was loaded");
            string why = saved == null ? "no record" : Runner.Resume(JObject.Parse(saved.ToString()), null);
            for (int i = 101; i <= 239; i++) Hour(h0 + i);
            bool going = released.Count == 0 && then.Count == 0 && !Told().Contains("Ufthak has recruited") && moves.All(m => m.Value.Verb == "tour" && m.Value.Place == "castle_two");
            Hour(h0 + 240);
            string told = Told();
            Check(why == null && going && released.Count == 0 && then.Count == 1 && then[0].Key == 5100 && (string)then[0].Value["do"] == "defend" && told.Contains("Ufthak has recruited for 10 days") && told.Contains("ranks at 63%"),
                  "recruit.max-days: a recruit order goes on for 10 days from the hour it was given, a load in between included, then ends as done and says so, with the ranks he reached, and he goes on guard ("
                  + (why ?? "carried") + ", " + going + ", " + string.Join("; ", then.Select(r => r.Value.ToString(Newtonsoft.Json.Formatting.None))) + ")");
            Runner.Reset();
            Runner.MoveSink = keptMove;
            Runner.ReleaseSink = keptRelease;
            Runner.ThenSink = keptThen;
        }
    }
}
