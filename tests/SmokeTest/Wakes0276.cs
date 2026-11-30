using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Module 0.27.6 (Nov 30, run 20261130-0840-C2: five lords sat on garrison orders in Imnagath and six rested in Framsburg, healed, their ranks at a quarter
        /// to a third, taking a handful of recruits in two and a half days): garrison calls back once its lord has sat inside idle_days with no siege and no battle,
        /// and again every as many days; rest calls back once, without ending, when its lord can march at full pace again (wounded at most a quarter, no slowdown
        /// after a battle), and its max_days still counts from the stay's start; a run upgraded at a load gets the new starting values (Runner FillInit).
        /// </summary>
        private static void Wakes0276Tests()
        {
            Action<int, Move> keptMove = Runner.MoveSink;
            Action<int, string> keptRelease = Runner.ReleaseSink;
            Runner.MoveSink = (id, m) => { };
            var released = new List<int>();
            Runner.ReleaseSink = (id, why) => released.Add(id);
            Runner.Reset();
            PartyRow Lord(string id, int men, int wounded) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = id, Faction = "orcs", Kind = "lord", Men = men, Wounded = wounded, SizeLimit = 300, Strength = men * 2, Speed = 5,
                FoodDays = 30, X = 100, Y = 100, InSettlement = "castle_orc", Doing = "Hold", Spottable = true, Gold = 5000
            };
            void Hour(double h, params PartyRow[] parties) { Diag.Hours = h; Brain.OnHour(ToolWorld(h, parties)); }
            int Calls(int id) => (int?)Outcomes.Export(id)?["CallBacks"] ?? -1;
            ToolInstance Run(int id) => Runner.All().FirstOrDefault(t => t.Id == id);

            // ---------- garrison: idle_days 4 ----------
            var keep = Lord("wk_keep", 120, 0);
            double h0 = 80000;
            Hour(h0, keep);
            Runner.Start(9980, new ToolOrder { Tool = "garrison", Lord = keep.Leader, LordName = keep.Name, Party = keep.Id, At = "castle_orc", Realm = "orcs" });
            double h = h0;
            int at95 = -1, at97 = -1, at193 = -1;
            while (h < h0 + 194)
            {
                h += 1;
                Hour(h, keep);
                if (Math.Abs(h - (h0 + 95)) < 0.5) at95 = Calls(9980);
                if (Math.Abs(h - (h0 + 97)) < 0.5) at97 = Calls(9980);
                if (Math.Abs(h - (h0 + 193)) < 0.5) at193 = Calls(9980);
            }
            bool stillInside = Run(9980)?.State == "inside";
            Check(at95 == 0 && at97 == 1 && at193 == 2 && stillInside,
                  "0.27.6: a garrison calls back once its lord has sat inside 4 days with no siege and no battle, and again 4 days later, and stays (" + at95 + ", " + at97 + ", " + at193 + ", " + stillInside + ")");
            // carried on from a save of the version before (no quiet_since) and upgraded at the load: it counts from the stay's start in the save
            JObject saved = Runner.Export(9980);
            JObject older = JObject.Parse(saved.ToString());
            JObject def = JObject.Parse((string)older["def"]["json"]);
            def["init"] = new JObject { ["reported"] = "false" };
            older["def"]["json"] = def.ToString(Newtonsoft.Json.Formatting.None);
            if (older["memory"] is JObject mem) mem.Remove("quiet_since");
            Runner.Ended(9980, "the game was loaded");
            Runner.UpgradeAtLoad.Add("garrison");
            string why = Runner.Resume(older, null);
            Runner.UpgradeAtLoad.Clear();
            h += 1;
            Hour(h, keep);
            ToolInstance up = Run(9980);
            object qs = null;
            // the save's stay began at its start, eight days before: counted from there, the upgraded garrison calls back in its first hour after the load
            bool filled = why == null && up != null && Calls(9980) == 1 && up.Memory.TryGetValue("quiet_since", out qs) && qs is double q && Math.Abs(q - h) < 0.01;
            Check(filled, "0.27.6: a garrison upgraded at a load counts from where its stay began in the save, so one inside 8 days calls back in its first hour after the load ("
                  + (why ?? "carried") + ", " + Calls(9980) + " call-back, quiet_since " + qs + " at hour " + h + ")");
            Runner.Ended(9980, "test over");

            // ---------- rest: once when he can march at full pace, max_days from the stay's start ----------
            var hurt = Lord("wk_rest", 100, 100);   // half his men wounded: slowed
            double r0 = 90000;
            Hour(r0, hurt);
            Runner.Start(9981, new ToolOrder { Tool = "rest", Lord = hurt.Leader, LordName = hurt.Name, Party = hurt.Id, At = "castle_orc", Realm = "orcs" });
            h = r0;
            for (int i = 0; i < 48; i++) Hour(++h, hurt);
            int beforeHealed = Calls(9981);
            hurt.Wounded = 20;   // 20 of 120: a sixth, no longer slowing him
            Hour(++h, hurt);
            int healed = Calls(9981);
            for (int i = 0; i < 40; i++) Hour(++h, hurt);
            int later = Calls(9981);
            bool resting = Run(9981)?.State == "rest";
            double toEnd = h;
            while (Run(9981) != null && !Run(9981).Finished && !released.Contains(9981) && toEnd < r0 + 200) Hour(++toEnd, hurt);
            bool endedOnTime = (Run(9981) == null || Run(9981).Finished || released.Contains(9981)) && toEnd <= r0 + 122;
            Check(beforeHealed == 0 && healed == 1 && later == 1 && resting && endedOnTime,
                  "0.27.6: a resting lord calls back once, without ending, when his wounded no longer slow him, and the rest still ends max_days after it began (" + beforeHealed + ", "
                  + healed + ", " + later + ", " + resting + ", ended " + (toEnd - r0) + " h after it began)");
            // healed already on arriving: the call-back comes in its first hour inside
            var fit = Lord("wk_fit", 90, 0);
            Hour(++h, fit);
            Runner.Start(9982, new ToolOrder { Tool = "rest", Lord = fit.Leader, LordName = fit.Name, Party = fit.Id, At = "castle_orc", Realm = "orcs" });
            Hour(++h, fit);
            Hour(++h, fit);
            Check(Calls(9982) == 1 && Run(9982)?.State == "rest", "0.27.6: a lord sent to rest who can already march at full pace is called back about it in his first hours inside (" + Calls(9982) + ")");
            Runner.Ended(9982, "test over");

            Runner.Reset();
            Runner.MoveSink = keptMove;
            Runner.ReleaseSink = keptRelease;
        }
    }
}
