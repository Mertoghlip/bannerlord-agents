using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// "SmokeTest --front &lt;frames folder[;frames folder...]&gt; [--ways &lt;map crc&gt;] [--place &lt;id&gt;] [--hold id,id] [--lords n] [--kept]" (Dec 30): what reading a front in my lieutenant's
        /// hands costs in each hour, on the pictures the dashboard kept, and in which of them its danger would have rung. Of a picture only what my realm saw is taken: every party out of its
        /// sight is put in as a blank row, so that the size stays that of the game and nothing hidden gets in. The card has the lords who besieged the place most often, filled up with the nearest.
        /// Each hour starts with no ways kept (the dearest case) unless --kept says so. On the helper's own cores and rank for urgent work.
        /// </summary>
        private static int FrontReadingTime(string[] args)
        {
            string Arg(string name, string or) { int i = Array.IndexOf(args, name); return i > 0 && i + 1 < args.Length ? args[i + 1] : or; }
            string root = Path.Combine(Path.GetTempPath(), "BannerlordAgents-front"), crc = Arg("--ways", null), dir = null;
            if (crc != null)
            {
                string src = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BannerlordAgents", "map", crc);
                dir = Path.Combine(root, "map", crc);
                Directory.CreateDirectory(dir);
                foreach (string f in new[] { "meta.json", "ground.bin", "navmesh.bin", "navcopy-proof.json" })
                    if (File.Exists(Path.Combine(src, f)) && !File.Exists(Path.Combine(dir, f))) File.Copy(Path.Combine(src, f), Path.Combine(dir, f));
            }
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            var t = new System.Threading.Thread(() => FrontReadingRun(args[1].Split(';'), dir, Arg("--place", "town_MM3"), Arg("--hold", "castle_MM7,town_R1").Split(','), int.Parse(Arg("--lords", "35")), args.Contains("--kept")), 64 * 1024 * 1024);
            t.Start();
            t.Join();
            return 0;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void FrontReadingRun(string[] folders, string waysDir, string place, string[] hold, int lords, bool keepWays)
        {
            Cpu.Detect();
            Console.WriteLine("placement: " + Cpu.Description + "; " + Cpu.MakeCurrentThreadBackground());
            Cpu.SetCurrentThreadUrgent(true);
            if (waysDir != null) Ways.Load(waysDir);
            Console.WriteLine("ways: " + Ways.Status);
            var hours = folders.SelectMany(f => Directory.GetFiles(f, "h*.json.gz").OrderBy(x => x, StringComparer.Ordinal)).Select(FrontPicture).Where(h => h != null).ToList();
            Console.WriteLine(hours.Count + " pictures; parties in the middle " + Middle(hours.Select(h => (double)h.S.Parties.Count)) + ", in sight " + Middle(hours.Select(h => (double)h.S.WatchedSees.Count)) + ", enemy lords and armies in sight "
                              + Middle(hours.Select(h => (double)new World(h.S, h.S.Watched, h.S.WatchedSees, h.Seen).Enemies.Count)) + ", places " + hours[0].S.Settlements.Count);
            // the card: who besieged the place most often, then the nearest
            SettlementRow at = hours[0].S.SettlementById[place];
            var often = hours.SelectMany(h => h.S.Parties.Where(p => p.Besieging == place && p.Leader != null && p.Faction == h.S.Watched).Select(p => p.Leader)).GroupBy(x => x).OrderByDescending(g => g.Count()).Select(g => g.Key);
            Snapshot mid = hours[hours.Count / 2].S;
            var nearest = mid.Parties.Where(p => p.Kind == "lord" && p.Faction == mid.Watched && p.Leader != null && p.Id != mid.PlayerParty).OrderBy(p => (p.X - at.X) * (p.X - at.X) + (p.Y - at.Y) * (p.Y - at.Y)).Select(p => p.Leader);
            var card = new FrontCard { Name = "Nanduhirion", Take = { place }, Hold = hold.ToList(), Lords = often.Concat(nearest).Distinct().Take(lords).ToList(), PullBack = FrontWakes.PullsBack };
            Console.WriteLine("card: takes " + at.Name + ", holds " + string.Join(", ", hold.Select(h => mid.SettlementById[h].Name)) + ", " + card.Lords.Count + " lords");

            double Ms(long a, long b) => (b - a) * 1000.0 / Stopwatch.Frequency;
            var all = new List<double>(); var world = new List<double>(); var view = new List<double>(); var of = new List<double>(); var ways = new List<double>(); var waysMs = new List<double>();
            for (int pass = 0; pass < 3; pass++)
            {
                FrontView before = null;
                foreach (FrontHourOf h in hours)
                {
                    if (!keepWays) Ways.ForgetWays();
                    long asked = Ways.Worked;
                    double wms = Ways.WorkedMs;
                    long t0 = Stopwatch.GetTimestamp();
                    var w = new World(h.S, h.S.Watched, h.S.WatchedSees, h.Seen);
                    long t1 = Stopwatch.GetTimestamp();
                    FrontView now = FrontReading.View(w, card, before);
                    long t2 = Stopwatch.GetTimestamp();
                    double viewMs = Ms(t1, t2);
                    // the pictures lie hours apart: a limit reached in two of them that follow one another is taken as reached in the hours between
                    int gap = before == null ? 1 : (int)Math.Max(1, Math.Round(now.Hours - before.Hours));
                    foreach (FrontView.Lord l in now.Lords.Where(l => l.Reached >= 2)) l.Reached += gap - 1;
                    t2 = Stopwatch.GetTimestamp();
                    List<FrontNews> news = FrontWakes.Of(now, before, null, card);
                    long t3 = Stopwatch.GetTimestamp();
                    if (pass > 0)
                    {
                        world.Add(Ms(t0, t1)); view.Add(viewMs); of.Add(Ms(t2, t3)); all.Add(Ms(t0, t1) + viewMs + Ms(t2, t3)); ways.Add(Ways.Worked - asked); waysMs.Add(Ways.WorkedMs - wms);
                    }
                    else
                    {
                        FrontView.Lord c = now.Lords.FirstOrDefault(l => l.Besieging == place);
                        World.Reach r = c == null ? null : w.WithinADay(place);
                        Console.WriteLine(Calendar.When(now.Hours) + " (h" + Math.Floor(now.Hours) + ", " + gap + " later): " + now.Lords.Count(l => l.Besieging == place) + " camped, " + now.Lords.Count(l => l.Inside != null) + " inside walls, " + now.Lords.Count(l => !l.Leads) + " gone"
                                          + (c == null ? "" : "; camp " + Math.Round(c.Strength) + ", side " + Math.Round(c.Side) + ", within a day " + r.Lords + " lords, " + r.Men + " men, strength " + Math.Round(r.Strength) + " = " + r.Share.ToString("0.00") + ", hours running " + c.Reached)
                                          + "; hosts " + string.Join(", ", now.Hosts.Select(x => "#" + x.Id + " " + x.PlaceName + " " + x.Lords.Count + " lords " + Math.Round(x.Strength))));
                        foreach (FrontNews n in news) Console.WriteLine("    " + (n.Danger ? "DANGER " : "") + n.Kind + ": " + n.Text);
                    }
                    before = now;
                }
            }
            void Line(string what, List<double> x) => Console.WriteLine(what + ": middle " + Middle(x).ToString("0.00") + ", nine of ten under " + x.OrderBy(v => v).ElementAt((int)(x.Count * 0.9)).ToString("0.00") + ", worst " + x.Max().ToString("0.00"));
            Console.WriteLine(all.Count + " hours, ms each");
            Line("all", all); Line("the realm's picture made ready", world); Line("the view", view); Line("what is new", of); Line("ways looked for", ways); Line("ms spent on ways", waysMs);
        }

        private static double Middle(IEnumerable<double> x) { List<double> s = x.OrderBy(v => v).ToList(); return s.Count == 0 ? double.NaN : s[s.Count / 2]; }

        private sealed class FrontHourOf
        {
            public Snapshot S;
            public Dictionary<string, ViewParty> Seen;
        }

        /// <summary>One of the dashboard's pictures as my realm had it; null for one that holds only what my own party saw (its light rounds write such).</summary>
        private static FrontHourOf FrontPicture(string file)
        {
            JObject d;
            using (var fs = File.OpenRead(file))
            using (var gz = new GZipStream(fs, CompressionMode.Decompress))
            using (var r = new JsonTextReader(new StreamReader(gz)) { DateParseHandling = DateParseHandling.None }) d = JObject.Load(r);
            const string us = "new_kingdom";
            JObject realm = d["realms"]?[us] as JObject;
            if (realm == null) return null;
            // what is left out of a picture is the type's own nothing, not the field's first value
            var read = JsonSerializer.Create(new JsonSerializerSettings { ContractResolver = new DefaultContractResolver { NamingStrategy = new SnakeCaseNamingStrategy() }, ObjectCreationHandling = ObjectCreationHandling.Replace });
            var sight = new HashSet<string>((realm["in_sight"] as JArray ?? new JArray()).Select(x => (string)x));
            var s = new Snapshot
            {
                Campaign = (string)d["campaign"], LoadId = (string)d["load_id"], Hours = (double)d["hours"], Date = (string)d["date"], Night = (bool?)d["night"] ?? false, PlayerFaction = us, PlayerParty = (string)d["player_party"], Watched = us,
                MapCrc = (string)d["map"], SpeedModel = (string)d["speed_model"], CultureSpeeds = d["culture_speeds"]?.ToObject<Dictionary<string, float[]>>(read), CultureNames = d["culture_names"]?.ToObject<Dictionary<string, string>>(read)
            };
            foreach (JObject f in d["factions"].OfType<JObject>())
            {
                string id = (string)f["id"];
                s.FactionNames[id] = (string)f["name"];
                if ((bool?)f["kingdom"] == true) s.Factions[id] = new FactionRow { Id = id, Name = (string)f["name"], AtWar = f["at_war"]?.ToObject<List<string>>() ?? new List<string>(), Allies = f["allies"]?.ToObject<List<string>>() ?? new List<string>() };
            }
            foreach (string e in s.Factions[us].AtWar) s.HostileToWatched.Add(e);
            int blank = 0;
            foreach (JObject p in d["parties"].OfType<JObject>())
            {
                string id = (string)p["id"], faction = (string)p["faction"];
                if (faction == us && sight.Contains(id)) return null;
                if (faction != us && !sight.Contains(id)) { s.Parties.Add(new PartyRow { Id = "blank_" + blank++, Kind = "other", Faction = "none" }); continue; }
                PartyRow r = p.ToObject<PartyRow>(read);
                if (p["food_days"] == null) r.FoodDays = 0;
                s.Parties.Add(r);
            }
            foreach (PartyRow r in s.Parties) s.PartyById[r.Id] = r;
            s.Settlements = d["settlements"].Select(x => x.ToObject<SettlementRow>(read)).ToList();
            foreach (SettlementRow h in s.Settlements) s.SettlementById[h.Id] = h;
            s.WatchedSees = sight.ToDictionary(x => x, x => new Sighting { Party = x });
            bool Mine(string id) => id != null && s.PartyById.TryGetValue(id, out PartyRow r) && r.Faction == us;
            foreach (JObject g in (d["sieges"] as JArray ?? new JArray()).OfType<JObject>())
                if ((string)g["besieger_faction"] == us || s.SettlementById.TryGetValue((string)g["settlement"] ?? "", out SettlementRow h) && h.Faction == us) s.Sieges.Add(g.ToObject<SiegeRow>(read));
            foreach (JObject b in (d["battles"] as JArray ?? new JArray()).OfType<JObject>())
            {
                BattleRow row = b.ToObject<BattleRow>(read);
                if (row.Attackers.Parties.Concat(row.Defenders.Parties).Any(Mine)) s.Battles.Add(row);
            }
            var seen = new Dictionary<string, ViewParty>();
            foreach (JObject v in (realm["view"]?["last_seen"] as JArray ?? new JArray()).Concat(realm["remembered"] as JArray ?? new JArray()).OfType<JObject>())
            {
                ViewParty p = v.ToObject<ViewParty>(read);
                if (p.Id != null && !sight.Contains(p.Id)) seen[p.Id] = p;
            }
            return new FrontHourOf { S = s, Seen = seen };
        }
    }
}
