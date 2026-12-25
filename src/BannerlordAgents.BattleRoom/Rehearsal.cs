using System.Diagnostics;
using System.Globalization;
using System.Text;
using BannerlordAgents.WarRoom;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>
    /// A recorded battle played through the whole room (BattleRoom rehearse): the module's side is taken by the recording, which lays down the opening, the field, the fight and a wake
    /// every so many seconds, answers the agent's looks, and ends with the battle. The recorded battle goes its own way: nobody carries the answers out, and the wakes say so. The
    /// answers are made up unless real ones are asked for.
    /// </summary>
    internal static class Rehearsal
    {
        internal static int Run(string recording, string outDir, double every, double from, int most, string map, string levels, bool real)
        {
            string root = Path.Combine(Path.GetFullPath(outDir), "battle"), name = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture), dir = Path.Combine(root, name);
            Directory.CreateDirectory(dir);
            var game = new GameWatch { Look = () => (true, DateTime.UtcNow.AddHours(-1)) };
            var room = new Room(root, Settings.Load(root, Console.WriteLine), game, Console.WriteLine);
            Disk.Say = room.Say;
            if (!real) Claude.Fake = MadeUp;
            Recording first = Recording.Read(recording, 0);
            if (first.Fault != null) { Console.Error.WriteLine(first.Fault); return 1; }
            double now = 0;
            bool stop = false;
            var module = new Thread(() => { while (!Volatile.Read(ref stop)) { Looks(dir, recording, () => Volatile.Read(ref now), map); Thread.Sleep(50); } }) { IsBackground = true };
            module.Start();
            int n = 0, bad = 0;
            void Ask(JObject wake)
            {
                if (levels != null && wake["ground"] is JObject g) g["levels"] = levels;
                wake["n"] = ++n;
                wake["battle"] = name;
                if (n > 2) ((JArray)wake["last"]).Add("your orders are not carried out: this is a recorded battle, which goes its own way");
                Disk.Replace(Path.Combine(dir, "wake-" + n.ToString("000") + ".json"), wake.ToString(Formatting.None));
                string answer = Path.Combine(dir, "answer-" + n.ToString("000") + ".json");
                var sw = Stopwatch.StartNew();
                while (!File.Exists(answer) && sw.Elapsed.TotalMinutes < 5) { room.Beat(); room.Step(); Thread.Sleep(100); }
                if (!Js.Yes(Js.ReadFile(answer, out _)?["ok"])) bad++;
            }
            JObject field = first.Wake("field", map, true), about = (JObject)field["about"];
            Ask(new JObject { ["kind"] = "opening", ["t"] = 0, ["asks"] = "nothing", ["why"] = new JArray("a battle opens; the field is being loaded"), ["about"] = about.DeepClone() });
            Ask(field);
            for (double t = 1; n < most + 2 && room.Blocked == null; t = t <= 1 && from > 1 ? from : t + every)
            {
                Volatile.Write(ref now, t);
                Recording r = Recording.Read(recording, t);
                if (Js.Num(r.Frame["t"]) < t - 5) break;   // the recording ends before
                JObject w = r.Wake(t <= 1 ? "fight" : "event", map, false);
                w.Remove("about");
                if (!r.Siege) w.Remove("ground");
                Ask(w);
            }
            Recording end = Recording.Read(recording, double.MaxValue);
            Disk.Replace(Path.Combine(dir, "over.json"), new JObject { ["t"] = end.End?["t"], ["result"] = end.End?["result"], ["recording"] = Path.GetFullPath(recording), ["moment"] = end.Wake("event", null, false)["moment"] }.ToString(Formatting.None));
            var memory = new BattleMemory(Path.Combine(root, "memory", "test"));
            var wait = Stopwatch.StartNew();
            do { room.Step(); Thread.Sleep(100); } while ((room.Busy || room.Waits || wait.Elapsed.TotalSeconds < 2) && wait.Elapsed.TotalMinutes < 6);
            if (room.Blocked != null) Console.WriteLine("Stopped: " + room.Blocked);
            Volatile.Write(ref stop, true);
            module.Join();
            Console.WriteLine(n + " wakes, " + bad + " without an answer; the session " + (memory.Waiting.Count == 0 ? "was held" : "was not held") + ". All of it lies in " + dir);
            return bad == 0 && memory.Waiting.Count == 0 ? 0 : 1;
        }

        /// <summary>The module's answers to the agent's looks, from the recorded moment. A recording holds no single men.</summary>
        private static void Looks(string dir, string recording, Func<double> now, string map)
        {
            try
            {
                foreach (string q in Directory.GetFiles(dir, "look-*.json"))
                {
                    string answer = q.Substring(0, q.Length - 5) + ".out.json";
                    if (q.EndsWith(".out.json", StringComparison.OrdinalIgnoreCase) || File.Exists(answer)) continue;
                    Recording r = Recording.Read(recording, now());
                    Disk.Replace(answer, new JObject { ["id"] = Js.ReadFile(q, out _)?["id"], ["moment"] = r.Wake(now() < 1 ? "field" : "event", map, false)["moment"] }.ToString(Formatting.None));
                }
            }
            catch (Exception e) when (Disk.Refused(e)) { }
        }

        /// <summary>An answer with every part in it, written to try the form and nothing else.</summary>
        internal static CallResult MadeUp(string prompt, string session)
        {
            Thread.Sleep(200);
            string text;
            if (prompt.Contains("Asked: what you want to know")) text = "{\"notes\": \"made up\", \"summary\": \"A made-up summary.\", \"orders\": []}";
            else if (prompt.Contains(": a battle opens")) text = "{\"wake\": 1, \"note\": \"made up\"}";
            else
            {
                string row = prompt.Split('\n').SkipWhile(l => l != "YOUR FORMATIONS").Skip(2).FirstOrDefault() ?? "infantry |", one = row.Split('|')[0].Trim();
                text = new JObject
                {
                    ["men"] = new JArray(new JObject { ["from"] = one, ["to"] = "made up", ["men"] = 10 }),
                    ["place"] = prompt.Contains("Asked: the plan") ? new JArray(new JObject { ["formation"] = one, ["at"] = new JArray(-20, 0), ["face"] = "ahead", ["width"] = 40, ["shape"] = "line" }) : new JArray(),
                    ["orders"] = new JArray(new JObject { ["formation"] = one, ["do"] = "stop", ["why"] = "a made-up order" }, new JObject { ["formation"] = "made up", ["do"] = "rules", ["order"] = "stay by", ["at"] = new JObject { ["behind"] = one, ["by"] = 20 }, ["whom"] = one }),
                    ["note"] = "made up"
                }.ToString();
            }
            return new CallResult { Ok = true, Text = text, Seconds = 0.2, LastUuid = Guid.NewGuid().ToString() };
        }
    }
}
