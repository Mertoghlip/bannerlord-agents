using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BannerlordAgents;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Module 0.26.0 (Nov 28): the map's pace while the agents sleep (MapPace). In a run nobody plays, the map runs fast only while no agent is awake: from each hour's
        /// copy until its reports (and any poke) are out, while a poke waits, while a war room is at work, while an answer waits to be read and its orders go in, and from
        /// the hour a war room set for its next review or chronicle, the steady pace holds.
        /// </summary>
        private static void Pace0260Tests()
        {
            double N = double.NaN;
            int D(double posted = double.NaN, double decided = double.NaN, double published = double.NaN, bool reports = true, bool ordersIn = false, int writes = 0, int pokes = 0,
                  bool lost = false, bool busy = false, bool waiting = false, double due = double.NaN, double now = 100)
                => MapPace.Decide(posted, decided, published, reports, ordersIn, writes, pokes, lost, busy, waiting, due, now);

            // ---------- the reasons, in order ----------
            Check(D(10, 9, 9) == MapPace.HourReport && D(10, 10, 9) == MapPace.HourReport && D(10, 10, 9, reports: false) == MapPace.Asleep && D(10, 10, 10) == MapPace.Asleep
                  && D(10, N, N) == MapPace.HourReport,
                  "0.26.0: the newest hour holds the steady pace until its order rules and its reports (where a wake and its poke are decided) are through");
            Check(D(10, 10, 10, ordersIn: true) == MapPace.OrdersIn && D(10, 10, 10, writes: 1) == MapPace.Writing && D(10, 10, 10, pokes: 1) == MapPace.PokeOut
                  && D(10, 10, 10, busy: true) == MapPace.WarRoomAtWork && D(10, 10, 10, waiting: true) == MapPace.AnswerWaiting,
                  "0.26.0: orders going in, a write for a war room, a poke waiting, a war room at work and an answer waiting each hold the steady pace");
            Check(D(10, 10, 10, pokes: 1, lost: true) == MapPace.Asleep && D(10, 10, 10, pokes: 1, lost: true, busy: true) == MapPace.WarRoomAtWork,
                  "0.26.0: a poke no war room has taken up for two minutes (it is stopped) no longer holds it");
            Check(D(10, 10, 10, due: 100.5, now: 100) == MapPace.Asleep && D(10, 10, 10, due: 100.5, now: 100.5) == MapPace.HourDue && D(due: 0, now: 5) == MapPace.HourDue && D() == MapPace.Asleep,
                  "0.26.0: the hour a war room set for its next review or chronicle holds it from that hour on; with nothing else, the map may run fast");

            // ---------- the share of the game's pace ----------
            Check(MapPace.Share(MapPace.Asleep, 0.5, 4, 1f / 60) == 4 && MapPace.Share(MapPace.PokeOut, 0.5, 4, 1f / 60) == 0.5 && MapPace.Share(MapPace.Asleep, 0.5, 0.5, 1f / 60) == 0.5
                  && MapPace.Share(MapPace.Asleep, 1, 0, 1f / 60) == 1,
                  "0.26.0: asleep the map runs at map_speed_asleep, awake at map_speed; off (or no faster) it stays at map_speed");
            double hitch = MapPace.Share(MapPace.Asleep, 0.5, 4, 0.5f), longHitch = MapPace.Share(MapPace.Asleep, 0.5, 4, 3f);
            Check(Math.Abs(hitch * 0.5 * MapPace.HoursPerRealSecond - MapPace.MostHoursInAFrame) < 1e-6 && longHitch == 0.5,
                  "0.26.0: a long frame at the fast pace moves the map a quarter of an in-game hour at most, and never slower than the steady pace (" + Math.Round(hitch, 3) + ", " + longHitch + ")");

            // ---------- the war rooms' marks: only this load's live agents' ----------
            string dir = Path.Combine(Paths.Root, "pace_orcs");
            var cfg = AgentConfig.FromSettings("orcs", dir, "live", "all");
            cfg.Wake = "rule";
            var cfgDg = AgentConfig.FromSettings("dolguldur", Path.Combine(Paths.Root, "pace_dg"), "live", "all");
            var cfgOff = AgentConfig.FromSettings("gundabad", Path.Combine(Paths.Root, "pace_gb"), "off", "all");
            Brain.Reset("smoketest-pace", double.NaN, new List<AgentConfig> { cfg, cfgDg, cfgOff }, null);
            Check(MapPace.PokesOut == 0, "0.26.0: a load leaves no poke out");
            string busyDir = Path.Combine(Paths.Root, "autopilot", "busy"), dueDir = Path.Combine(Paths.Root, "autopilot", "due");
            foreach (string d in new[] { busyDir, dueDir }) { if (Directory.Exists(d)) Directory.Delete(d, true); Directory.CreateDirectory(d); }
            int me = System.Diagnostics.Process.GetCurrentProcess().Id, gone = 0x7FFFFF00;
            var stamp = new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);
            void Mark(string dir, string name, string json) { string f = Path.Combine(dir, name); File.WriteAllText(f, json); stamp = stamp.AddSeconds(1); File.SetLastWriteTimeUtc(f, stamp); }
            bool chronicler = Settings.ChroniclerAwake;
            try
            {
                Settings.ChroniclerAwake = true;
                MapPace.Look();
                Check(!MapPace.BusyNow && double.IsNaN(MapPace.DueNow) && !MapPace.AnswerWaitingNow, "0.26.0: with no marks, no war room is at work and no hour is due");
                Mark(busyDir, "orcs.json", "{\"pid\":" + me + ",\"since\":\"x\",\"kind\":\"chronicle\",\"kinds\":[\"chronicle\"]}");
                MapPace.Look();
                bool chronBusy = MapPace.BusyNow;
                Settings.ChroniclerAwake = false;
                MapPace.Look();
                bool chronLeft = !MapPace.BusyNow;
                Mark(busyDir, "orcs.json", "{\"pid\":" + me + ",\"since\":\"x\",\"kind\":\"chronicle\",\"kinds\":[\"wake\",\"chronicle\"]}");
                MapPace.Look();
                bool wakeBusy = MapPace.BusyNow;
                Check(chronBusy && chronLeft && wakeBusy, "0.26.0: the chronicler's busy mark counts unless chronicler_awake is off; a wake beside it always counts");
                Mark(busyDir, "orcs.json", "{\"pid\":" + gone + ",\"since\":\"x\",\"kind\":\"wake\"}");
                MapPace.Look();
                bool deadLeft = !MapPace.BusyNow;
                File.Delete(Path.Combine(busyDir, "orcs.json"));
                Mark(busyDir, "gundabad.json", "{\"pid\":" + me + ",\"since\":\"x\",\"kind\":\"review\"}");
                MapPace.Look();
                Check(deadLeft && !MapPace.BusyNow, "0.26.0: a busy mark left by a war room no longer running, or of a realm with no live agent in this run, counts for nothing");
                File.Delete(Path.Combine(busyDir, "gundabad.json"));

                Mark(dueDir, "orcs.json", "{\"pid\":" + me + ",\"realm\":\"orcs\",\"review\":120.5,\"chronicle\":110}");
                Mark(dueDir, "dolguldur.json", "{\"pid\":" + me + ",\"realm\":\"dolguldur\",\"review\":130,\"chronicle\":null}");
                Mark(dueDir, "khand.json", "{\"pid\":" + gone + ",\"realm\":\"khand\",\"review\":50,\"chronicle\":40}");
                Mark(dueDir, "gundabad.json", "{\"pid\":" + me + ",\"realm\":\"gundabad\",\"review\":20,\"chronicle\":10}");
                Settings.ChroniclerAwake = true;
                MapPace.Look();
                double withChron = MapPace.DueNow;
                Settings.ChroniclerAwake = false;
                MapPace.Look();
                double withoutChron = MapPace.DueNow;
                Check(withChron == 110 && withoutChron == 120.5,
                      "0.26.0: the earliest due hour of the live agents' running war rooms is kept, the chronicler's only while it counts, a stopped war room's or an agent's switched off never ("
                      + withChron + ", " + withoutChron + ")");
            }
            finally
            {
                Settings.ChroniclerAwake = chronicler;
                foreach (string d in new[] { busyDir, dueDir }) if (Directory.Exists(d)) Directory.Delete(d, true);
                MapPace.Look();
            }

            // ---------- a poke out, an answer waiting, the answer read ----------
            var bolg = new PartyRow { Id = "p_pbolg", Leader = "lord_pbolg", Name = "Bolg", Faction = "orcs", Kind = "lord", Men = 300, Strength = 500, Speed = 4.5f, FoodDays = 20, X = 104, Y = 100, Doing = "Hold", Spottable = true };
            Brain.OnHour(ToolWorld(91500, bolg));
            Channel ch = AgentChannel.For("orcs");
            Check(ch.AwaitingAnswer && MapPace.PokesOut == 1, "0.26.0: the first look's poke holds the steady pace (" + MapPace.PokesOut + " out)");
            string orders = Path.Combine(dir, "orders");
            Directory.CreateDirectory(orders);
            File.WriteAllText(Path.Combine(orders, "poke-" + ch.LastPoke + ".json"), "{\"poke\": " + ch.LastPoke + ", \"orders\": []}");
            MapPace.Look();
            bool waitingSeen = MapPace.AnswerWaitingNow;
            System.Threading.Thread.Sleep(350);   // a file younger than 300 ms counts as still being written
            AgentChannel.Scan();
            MapPace.Look();
            Check(waitingSeen && MapPace.PokesOut == 0 && !MapPace.AnswerWaitingNow,
                  "0.26.0: the answer file waiting in the orders folder holds it; once read, neither the poke nor the file does (" + waitingSeen + ", " + MapPace.PokesOut + ", " + MapPace.AnswerWaitingNow + ")");
            Brain.Reset("smoketest-pace-done", double.NaN, new List<AgentConfig>(), null);
            Forecast0270Tests();
            Spread0273Tests();
            Perks0274Tests();
        }
    }
}
