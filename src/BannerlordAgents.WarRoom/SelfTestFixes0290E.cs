using System.Diagnostics;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// Dec 7 (docs/KNOWN-FAULTS.md, the war room's share of group E's faults): entry 55, a war room started after the game that wrote the last wake has closed starts with
        /// the next wake (doctrine run day 78: started by hand during the restart, it opened on wake #21550, posted 8 s before the restart's save).
        /// </summary>
        private static void Fixes0290ETests(string root)
        {
            string agent = Path.Combine(root, "fix0290e"), channel = Path.Combine(agent, "warroom");
            try { Directory.Delete(agent, true); } catch (DirectoryNotFoundException) { }
            Directory.CreateDirectory(Path.Combine(channel, "orders", "done"));
            File.WriteAllText(Path.Combine(agent, "warroom-system.md"), "# War council\n\n## How you are asked\n\nWakes.\n\n## Rules\n\nOnly your lords.\n");
            var c = new Config { AgentDir = agent, Channel = "warroom", MemoryMode = "continuous" };
            var room = new Room(c, Path.Combine(root, "fix0290e-logs"));
            File.WriteAllText(Path.Combine(channel, "orders", "done", "poke-21549.json"), "{\"poke\": 21549, \"orders\": []}");
            File.WriteAllText(Path.Combine(channel, "pokes.log"), "#21549 | Autumn 1, 1088, 10:00 | news\n#21550 | Autumn 1, 1088, 11:00 | news\n");
            File.WriteAllText(Path.Combine(channel, "poke.txt"), "POKE #21550\n\nWHY YOU ARE ASKED NOW\n- news\n");
            string Meta(int pid) => "{\"number\":21550,\"hours\":1001,\"date\":\"Autumn 1, 1088, 11:00\",\"campaign\":\"c55\",\"realm\":\"new_kingdom\",\"load_id\":\"L1\"" + (pid != 0 ? ",\"pid\":" + pid : "") + "}";

            // the game that wrote it has gone: its process is no more
            File.WriteAllText(Path.Combine(channel, "poke.json"), Meta(int.MaxValue));
            int gone = room.LastAnsweredOnDiskForTest();
            // the game that wrote it still runs (this very process stands in for it), and a poke from an older bridge that names no process
            int ownPid;
            using (Process me = Process.GetCurrentProcess()) ownPid = me.Id;
            File.WriteAllText(Path.Combine(channel, "poke.json"), Meta(ownPid));
            int alive = room.LastAnsweredOnDiskForTest();
            File.WriteAllText(Path.Combine(channel, "poke.json"), Meta(0));
            int older = room.LastAnsweredOnDiskForTest();
            Check(gone == 21550 && alive == 21549 && older == 21549,
                  "entry 55: a fresh wake whose game has closed since is passed by at the war room's start (" + gone + "); one whose game still runs, or that names no process, is answered ("
                  + alive + ", " + older + ")");
            Check(Room.PokeSessionGone(new PokeMeta { Pid = int.MaxValue }, DateTime.Now) && !Room.PokeSessionGone(new PokeMeta { Pid = ownPid }, DateTime.Now)
                  && !Room.PokeSessionGone(new PokeMeta(), DateTime.Now),
                  "entry 55: a poke's game counts as gone only when its process is gone or started after the poke");
        }
    }
}
