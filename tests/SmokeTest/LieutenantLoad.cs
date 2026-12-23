using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using BannerlordAgents;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Dec 23: a save loaded while my lieutenant is still answering. Its answer belongs to the game that was left; until now the loaded game carried its orders out, and orders of an
        /// answer already read, waiting for the clock, came along too. The lieutenant's own code needs the game's types, which this test runs without, so these checks run in an
        /// application domain of their own that finds the game's DLLs in the install (read only, no game started) and leaves the rest of the test as it is.
        /// </summary>
        private static void LieutenantLoadTests(string channel)
        {
            AppDomain own = AppDomain.CreateDomain("lieutenant at a load", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (LieutenantLoadBench)own.CreateInstanceAndUnwrap(typeof(LieutenantLoadBench).Assembly.FullName, typeof(LieutenantLoadBench).FullName);
                foreach (string line in bench.Run(Path.Combine(channel, "load-test"))) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }

            // the words a save holds with no answer to them
            JObject Line(string kind, int n, string text) => new JObject { ["k"] = kind, ["n"] = n, ["t"] = text };
            var answered = new List<JObject> { Line("you", 322, "Garrison Mirkwood."), Line("lt", 322, "Done."), new JObject { ["k"] = "heard", ["t"] = "an order ended" } };
            var open = answered.Concat(new[] { Line("you", 323, "Strengthen Garjan's army."), Line("you", 324, "More lords freed, station them in mirkwood to recruit. On recruitment: simply have lords stay in the castles and towns their clans own.") }).ToList();
            var both = open.Concat(new[] { Line("lt", 324, "Done, both.") }).ToList();
            var second = open.Concat(new[] { Line("lt", 323, "Done, the first.") }).ToList();
            Check(LieutenantRules.Unanswered(answered).Count == 0 && LieutenantRules.Unanswered(open).Select(l => (int)l["n"]).SequenceEqual(new[] { 323, 324 }) && LieutenantRules.Unanswered(both).Count == 0
                  && LieutenantRules.Unanswered(second).Select(l => (int)l["n"]).SequenceEqual(new[] { 324 }) && LieutenantRules.Unanswered(new List<JObject>()).Count == 0,
                  "the words with no answer in a save's conversation: those after the last one answered");
            string mine = LieutenantRules.UnansweredForRuler(LieutenantRules.Unanswered(open)), its = LieutenantRules.UnansweredForLieutenant(LieutenantRules.Unanswered(open), 324, "TEST A");
            Check(mine.Contains("\"Strengthen Garjan's army.\" and \"More lords freed") && mine.Contains("...\"") && mine.Contains("Say it again if you still want it") && its.Contains("(TEST A) made before you had answered message #323")
                  && its.Contains("message #324") && !its.Contains("still answering") && LieutenantRules.UnansweredForRuler(new List<JObject>()) == null && LieutenantRules.UnansweredForLieutenant(new List<JObject>(), -1, null) == null,
                  "a save made before an answer says so to me and to the lieutenant, and one with every word answered says nothing");
        }
    }

    /// <summary>The lieutenant's answers against a load, in a domain that has the game's DLLs. Each line it returns is a check: "+" or "-", then its words.</summary>
    internal sealed class LieutenantLoadBench : MarshalByRefObject
    {
        /// <summary>The game's folders with DLLs, found as the build finds them: GamePath.props beside the solution, BANNERLORD_DIR, then Steam's usual folder.</summary>
        private static List<string> GameFolders()
        {
            string game = Environment.GetEnvironmentVariable("BANNERLORD_DIR");
            for (DirectoryInfo d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); d != null; d = d.Parent)
            {
                string props = Path.Combine(d.FullName, "GamePath.props");
                if (!File.Exists(props)) continue;
                game = System.Xml.Linq.XDocument.Load(props).Descendants("BannerlordDir").Select(x => x.Value).FirstOrDefault() ?? game;
                break;
            }
            if (string.IsNullOrWhiteSpace(game)) game = @"C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord";
            var folders = new List<string> { Path.Combine(game, "bin", "Win64_Shipping_Client") };
            foreach (string m in new[] { "Native", "SandBoxCore", "SandBox" }) folders.Add(Path.Combine(game, "Modules", m, "bin", "Win64_Shipping_Client"));
            return folders;
        }

        public string[] Run(string dir)
        {
            List<string> folders = GameFolders();
            AppDomain.CurrentDomain.AssemblyResolve += (o, e) =>
            {
                string file = folders.Select(f => Path.Combine(f, new AssemblyName(e.Name).Name + ".dll")).FirstOrDefault(File.Exists);
                return file != null ? Assembly.LoadFrom(file) : null;
            };
            return Checks(dir);
        }

        private static string[] Checks(string dir)
        {
            var lines = new List<string>();
            void Check(bool ok, string what) => lines.Add((ok ? "+" : "-") + what);
            Directory.CreateDirectory(dir);
            var given = new List<string>();
            Lieutenant.GivenForTest = o => given.Add(o.File);
            // the frames and ticks of a game whose clock runs
            void Settle() { for (int w = 0; w < 30; w++) { Background.DrainToUi(50); Background.DrainToMain(50); Thread.Sleep(10); } }
            void Answer(int n)
            {
                string f = Path.Combine(dir, "chat-" + n + ".json");
                File.WriteAllText(f, "{\"chat\": " + n + ", \"pending_chat\": -1, \"say\": \"Done.\", \"carry_out\": true, \"orders\": [{\"do\": \"garrison_defaults\", \"vassals\": \"front\"}]}");
                Lieutenant.ReadAnswer(f, "player_k", out _);
            }
            Lieutenant.Reset();
            Lieutenant.Sent(1);
            Answer(1);
            Settle();
            Check(given.SequenceEqual(new[] { "chat-1.json" }), "an answer to words said in this game is carried out (" + string.Join(", ", given) + ")");

            // words said, a save loaded, and only then the answer
            given.Clear();
            Lieutenant.Sent(2);
            Lieutenant.Reset();
            Lieutenant.Restore(null);
            string note = string.Join(" | ", Lieutenant.NotesForTest);
            Answer(2);
            Settle();
            Check(given.Count == 0, "an answer still being written when a save was loaded gives nothing in the loaded game (" + string.Join(", ", given) + ")");

            Check(note.Contains("while you were still answering message #2") && note.Contains("nothing in it is in force here"), "and the lieutenant is told so with my next words (" + note + ")");
            // words said in the loaded game are answered there, whatever comes late from the game that was left
            Lieutenant.Sent(3);
            Answer(2);
            Answer(3);
            Settle();
            Check(given.SequenceEqual(new[] { "chat-3.json" }), "after the load, only the answer to words said there is carried out (" + string.Join(", ", given) + ")");
            Lieutenant.Reset();
            Lieutenant.Restore(null);
            Check(Lieutenant.NotesForTest.Count == 0, "a load with nothing awaited tells nothing");

            // an answer read, its orders waiting for the clock, and then a save loaded
            given.Clear();
            Lieutenant.Reset();
            Lieutenant.Carry(new Lieutenant.Proposal { Chat = 3, Orders = JArray.Parse("[{\"do\": \"garrison_defaults\", \"vassals\": \"front\"}]") }, 3, "player_k");
            for (int w = 0; w < 200 && Background.ToMain.IsEmpty; w++) Thread.Sleep(10);
            bool waited = !Background.ToMain.IsEmpty && given.Count == 0;
            Lieutenant.Reset();
            Settle();
            Check(waited && given.Count == 0, "orders waiting for the clock when a save was loaded are not given in the loaded game (" + string.Join(", ", given) + ")");
            return lines.ToArray();
        }
    }
}
