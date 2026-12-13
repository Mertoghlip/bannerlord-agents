using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using BannerlordAgents.Common;
using BannerlordAgents.Routes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// War room 0.25.0 (docs/MAPS.md): the maps on the made-up map (a river with one bridge, a mountain wall with one pass). A lone lord across the river from an enemy
        /// army is in danger and named on the danger page; every picture's sides are whole multiples of 28; the decision names the enemy that could come; the shelf gets its
        /// maps, their contents page and the danger page; the instructions' "## Maps" says only what is on.
        /// </summary>
        private static void MapsTests(string root)
        {
            WalkMap m = Samples.SmallMap();
            m.Places.Add(new Place { Id = "village_v", Name = "Vale", Kind = "village", X = 30, Y = 20, Gx = 30, Gy = 20 });   // 0.25.3: a village to march to
            m.Dir = Path.Combine(root, "maps-map");
            Directory.CreateDirectory(m.Dir);
            MapShelf.TestMap = m;
            try
            {
                string view = "{\"realm\":\"new_kingdom\",\"realm_name\":\"Arnor\",\"date\":\"Spring 1, 1090, 10:00\",\"hours\":1000,\"map\":\"test\","
                    + "\"own\":[{\"id\":\"pa\",\"lord\":\"lord_a\",\"name\":\"Aldo\",\"x\":20,\"y\":30,\"men\":120,\"army_men\":0,\"strength\":250,\"doing\":\"inside Aldburg\",\"pace\":3.4},"
                    + "{\"id\":\"pb\",\"lord\":\"lord_b\",\"name\":\"Bera\",\"x\":60,\"y\":20,\"men\":110,\"army_men\":0,\"strength\":200,\"doing\":\"patrolling\",\"pace\":3.4},"
                    + "{\"id\":\"pk\",\"lord\":\"lord_k\",\"name\":\"Kisha\",\"x\":12,\"y\":55,\"men\":300,\"army_men\":2000,\"strength\":4000,\"doing\":\"waiting\",\"pace\":2.5}],"
                    + "\"seen\":[{\"id\":\"e1\",\"lord\":\"lord_e1\",\"name\":\"Urzok\",\"relation\":\"enemy\",\"kind\":\"lord\",\"faction\":\"dolguldur\",\"faction_name\":\"Dol Guldur\",\"x\":66,\"y\":22,\"men\":800,\"army_men\":2000,\"strength\":4000,\"doing\":\"marching\",\"pace\":3.0},"
                    + "{\"id\":\"e2\",\"lord\":\"lord_e2\",\"name\":\"Mogdar\",\"relation\":\"enemy\",\"kind\":\"lord\",\"faction\":\"dolguldur\",\"faction_name\":\"Dol Guldur\",\"x\":70,\"y\":18,\"men\":500,\"strength\":900,\"doing\":\"raiding\",\"pace\":3.4}],"
                    + "\"last_seen\":[{\"id\":\"e3\",\"lord\":\"lord_e3\",\"name\":\"Grok\",\"relation\":\"enemy\",\"kind\":\"lord\",\"faction\":\"dolguldur\",\"faction_name\":\"Dol Guldur\",\"x\":85,\"y\":12,\"seen_hours\":990,\"men\":400,\"strength\":700,\"pace\":3.0}],"
                    + "\"holdings\":[{\"id\":\"town_a\",\"faction\":\"new_kingdom\",\"garrison\":300},{\"id\":\"castle_e\",\"faction\":\"new_kingdom\",\"garrison\":120}],"
                    + "\"frontier\":[{\"id\":\"town_b\",\"faction\":\"dolguldur\",\"garrison\":500}],"
                    + "\"owners\":{\"town_a\":\"Arnor\",\"castle_e\":\"Arnor\",\"town_b\":\"Dol Guldur\",\"castle_d\":\"Dol Guldur\"},"
                    + "\"trails\":[{\"name\":\"Urzok\",\"points\":[{\"x\":75,\"y\":25,\"hours\":990},{\"x\":66,\"y\":22,\"hours\":1000}]}]}";
                var json = (JsonObject)JsonNode.Parse(view);
                MapFacts f = MapShelf.Facts(json, root, null);
                Check(f != null && f.View.Own.Count == 3 && f.View.Enemies.Count == 3, "maps: the view's own lords and the enemies it knows are read (" + f?.View.Own.Count + ", " + f?.View.Enemies.Count + ")");
                Check(f?.View.Enemies.First(e => e.Id == "e3").Age == 10, "maps: an enemy last seen ten hours ago is ten hours old");
                Check(f?.View.Own.First(o => o.Id == "pa").Inside == "town_a", "maps: a lord inside a holding is placed in it");
                MapDanger bera = f.Danger.First(d => d.Lord.Id == "pb");
                Check(bera.Level == "high", "maps: a lone lord across the river from an enemy army is in danger within a day (" + bera.Level + ", enemy " + bera.T24 + " / help " + bera.H24 + ")");
                Check(f.Danger.First(d => d.Lord.Id == "pk").Threats.All(t => t.hours > 0), "maps: an army behind the mountain wall is not there already");
                Check(f.DangerPage().Contains("Bera [lord_b]"), "maps: the danger page names the lord in danger");
                // a run's hours on open plain: the distance at the game's day-averaged pace
                var reach = new MapReach(m);
                Pace p = Pace.FromSpeed(3.6f);
                reach.Run(20, 20, p, 48);
                double h = reach.HoursTo(40, 20), want = 20 / GamePace.DayAverage(p, Ground.Plain);
                Check(Math.Abs(h - want) / want < 0.08, "maps: twenty map units of plain take the day-averaged pace's hours (" + h.ToString("0.0") + " against " + want.ToString("0.0") + ")");
                // the pictures
                MapMaker.Drawn ov = MapMaker.Overview(f);
                Check(ov != null && ov.Width % 28 == 0 && ov.Height % 28 == 0 && ov.Png.Length > 1000 && ov.Png[1] == (byte)'P', "maps: the overview is a PNG whose sides are whole multiples of 28 (" + ov?.Width + "x" + ov?.Height + ")");
                var fronts = MapMaker.Fronts(f);
                Check(fronts.Count >= 1, "maps: a front is found where enemies can reach the realm's lords");
                MapMaker.Drawn fr = MapMaker.Front(f, fronts[0]);
                Check(fr.Width % 28 == 0 && fr.Height % 28 == 0, "maps: a front's sides are whole multiples of 28");
                MapPlace target = f.View.Places.First(q => q.Id == "castle_d");
                MapDecision dec = MapDecision.Work(f, new Finder(m), f.View.Own.First(o => o.Id == "pk"), target, "besiege", null);
                MapMaker.Drawn dd = MapMaker.Decision(f, dec);
                Check(dec.Enemies.Any(e => e.who.Name == "Urzok") && dd.Words.Contains("Urzok"), "maps: the decision names the enemy army that could be at the holding");
                Check(!double.IsNaN(dec.Hours), "maps: the decision finds the lord's way to the holding");
                MapPlace vale = f.View.PlaceOf("[VILLAGE_V]");
                MapDecision toVale = vale == null ? null : MapDecision.Work(f, new Finder(m), f.View.Own.First(o => o.Id == "pk"), vale, "march", null);
                Check(vale != null && vale.Kind == "village" && toVale != null && !double.IsNaN(toVale.Hours) && MapMaker.Decision(f, toVale).Png.Length > 1000,
                      "maps: a march map may end at a village (0.25.3), its id in brackets or any case");
                // the shelf
                string files = Path.Combine(root, "maps-shelf", "files");
                Directory.CreateDirectory(files);
                var c = new Config { MapsPages = true, DangerPage = true };
                string said = new MapShelf().Write(files, view, c, root, null);
                Check(File.Exists(Path.Combine(files, "maps", "realm.png")) && File.Exists(Path.Combine(files, "maps", "maps.md")) && File.Exists(Path.Combine(files, "danger.md")),
                      "maps: the shelf gets its maps, their contents page and the danger page (" + said + ")");
                Check(!Directory.GetFiles(Path.Combine(files, "maps"), "*.tmp").Any(), "maps: no half-written picture is left where the agent reads");
                var blank = new Config { MapsPages = true, MapsPlacebo = "blank" };
                string saidBlank = new MapShelf().Write(Path.Combine(root, "maps-shelf", "blank"), view, blank, root, null);
                Check(saidBlank != null && saidBlank.Contains("placebo"), "maps: the placebo draws the ground and ways alone");
                // the instructions say only what is on
                var off = new Room(new Config { AgentDir = Path.Combine(root, "maps-agent") }, Path.Combine(root, "maps-logs"));
                Check(off.MapsSection(true) == null, "maps: no map is on, so the instructions say nothing about maps");
                var on = new Room(new Config { AgentDir = Path.Combine(root, "maps-agent"), MapTool = true, DecisionMaps = true }, Path.Combine(root, "maps-logs"));
                string sec = on.MapsSection(false);
                Check(sec != null && !sec.Contains("show_map") && sec.Contains("before any of the answer's orders go out"), "maps: without the way-finding tools the map question is not promised; the decision maps are told");
                Check(on.MapsSection(true).Contains("show_map"), "maps: with them, the map question is told");
                // 0.25.2: a decision given after a first step (a muster, then a relief) is caught, once for all its lords; a plain one too; a defend is none
                var orders = (JsonArray)JsonNode.Parse("[{\"lord\":\"lord_a\",\"do\":\"muster_at\",\"at\":\"village_x\",\"then\":{\"do\":\"relieve\",\"at\":\"castle_e\"}},"
                    + "{\"lord\":\"lord_b\",\"do\":\"muster_at\",\"at\":\"village_x\",\"then\":{\"do\":\"relieve\",\"at\":\"castle_e\"}},"
                    + "{\"lord\":\"lord_k\",\"do\":\"besiege\",\"at\":\"castle_d\"},{\"lord\":\"lord_c\",\"do\":\"defend\",\"at\":\"town_a\"}]");
                var picks = Room.DecisionPicks(orders);
                Check(picks.Count == 2 && picks[0].Verb == "relieve" && picks[0].At == "castle_e" && picks[0].Lords.Count == 2 && picks[0].After && picks[0].FirstAt == "village_x",
                      "maps: a muster followed by a relief is one decision, with both its lords (" + string.Join("; ", picks.Select(x => x.Verb + " " + x.At + " " + string.Join(",", x.Lords) + (x.After ? " after " + x.FirstDo : ""))) + ")");
                Check(picks.Count == 2 && picks[1].Verb == "besiege" && !picks[1].After, "maps: a siege given at once is a decision; a defend is none");
            }
            finally { MapShelf.TestMap = null; }
        }
    }
}
