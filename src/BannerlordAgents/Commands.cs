using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;

namespace BannerlordAgents
{
    /// <summary>
    /// Console commands (open the console with Alt + ~). Every one starts with "agents.". Each command typed is logged
    /// with the first line of its answer, so the logs show what was asked of the mod and when.
    /// </summary>
    public static class Commands
    {
        private const int Wait = 5000;

        /// <summary>Runs a command, logs it, and turns a failure into an answer instead of a silent nothing.</summary>
        private static string Cmd(string name, List<string> args, Func<string> body)
        {
            string typed = "agents." + name + (args != null && args.Count > 0 ? " " + string.Join(" ", args) : "");
            string answer;
            try { answer = body() ?? ""; }
            catch (Exception e)
            {
                Diag.Error("console command " + name, e);
                answer = "That command failed: " + e.GetType().Name + ": " + e.Message + ". It is in the log.";
            }
            string first = answer.Split('\n')[0];
            Diag.Event("command", typed, new { answer = first.Length > 200 ? first.Substring(0, 200) : first });
            Log.Line("you typed: " + typed + "  ->  " + (first.Length > 160 ? first.Substring(0, 160) + "..." : first));
            return answer;
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("help", "agents")]
        public static string Help(List<string> args) => Cmd("help", args, () =>
            "Bannerlord Agents commands:\n" +
            "  agents.status                    what the module is doing, and where its files are\n" +
            "  agents.run [check|note <text>|stop]  the test run (docs/RUNS.md): where it stands; who commands what now; a note of yours; end it early\n" +
            "  agents.run playerless [go] [name]  for a run an agent plays without you: shows the wanderer it would make you; go does it (gold, food, your lords released)\n" +
            "  agents.health                    alarms so far and the state right now (the logs' own view)\n" +
            "  agents.annex <realm> <into> [go]  fold one realm's clans, lords and lands into another (a test's setup; without go it only shows what it would move)\n" +
            "  agents.view                      the watched realm's report as of now (and the file it is in)\n" +
            "  agents.pokes [n]                 the watched realm's last pokes\n" +
            "  agents.chronicle [n]             the last lines of the watched realm's chronicle, its memory of the war\n" +
            "  agents.recruits                  why the watched realm's parties do or do not refill: gold, wages, volunteers, recruits today\n" +
            "  agents.vision_check              our sight rule against the game's own, for your party\n" +
            "  agents.map [again]               the walking map the dashboard draws and the agent asks the way on; again: copy it anew\n" +
            "  agents.record [on|off|show [n]]  the recorder of your own decisions\n" +
            "  agents.perf [on|off]             performance summary; on/off for the once-a-second log\n" +
            "  agents.bridge on|off             all of the bridge's work, for the before/after comparison\n" +
            "  agents.watch <realm>             choose the realm under watch\n" +
            "  agents.notify on|off             on-screen messages for pokes and hand orders\n" +
            "  agents.order <lord> <order> <place or lord> [setting=value] [lords=a,b]  the agent's orders and tools, by hand\n" +
            "  agents.tools [name]              every order and tool the agent can give, with its settings\n" +
            "  agents.vassal <lord> <verb> <target> an order for one of your own lords, recorded as your decision\n" +
            "  agents.rebalance [apply]         the fairer test save: the old orc fortresses (Western Moria too) back to the orcs, their lords freed (shows first)\n" +
            "  agents.orders, agents.release <lord>|all\n" +
            "  agents.agent [off|shadow|live [lords]|dir <folder>]  the agent channel (the agent chat's orders)\n" +
            "  agents.detail [full|everyday]    how much the logs record\n" +
            "  agents.hooks [witness|reasons] [on|off]  the two hooks into the game's code (who moved a lord; the AI's reasons)\n" +
            "  agents.alarms [on|off]           serious alarms on screen\n" +
            "  agents.blackbox                  write the black box now (the last 1,000 things the mod saw and did)\n" +
            "  agents.probe                     run the freeze probe once, to check it works");

        [CommandLineFunctionality.CommandLineArgumentFunction("status", "agents")]
        public static string Status(List<string> args) => Cmd("status", args, () =>
        {
            var lines = new List<string> { "Bannerlord Agents " + SubModule.Version };
            if (Campaign.Current == null || !Bridge.Running) lines.Add("  no campaign loaded");
            else
            {
                double avg = Perf.Captures > 0 ? Perf.CaptureSumMs / Perf.Captures : 0;
                lines.Add("  bridge: " + (Settings.Bridge ? "on" : "OFF") + " (views, pokes, recorder and order checks)");
                lines.Add("  watching: " + Bridge.WatchedSummary());
                lines.Add("  recorder: " + (Settings.Record ? "on" : "OFF") + "; this session " + Recorder.Committed + " decisions from "
                          + Recorder.Clicks + " changes of course (" + Recorder.Corrections + " quick corrections merged); written " + Brain.DecisionsWritten);
                lines.Add("  vassal orders: " + PacReader.Status);
                lines.Add("  pokes this session: " + Brain.PokesWatched + " for the watched realm" + (Bridge.Seats.Count > 1 ? "s" : "") + ", " + Brain.PokesPlayer + " for you");
                lines.Add("  orders active (hand, agent and yours): " + Orders.Count);
                foreach (Channel ch in AgentChannel.All) lines.Add("  agent channel" + (ch.Realm != null ? " for " + ch.Realm : "") + ": folder " + ch.Dir + "; " + ch.StatusLine());
                lines.Add("  agent channel: " + AgentChannel.ModeText() + " This session, all realms: "
                          + AgentChannel.AnswerFiles + " answer files, " + AgentChannel.OrdersReceived + " orders (" + AgentChannel.Applied + " applied, "
                          + AgentChannel.Checked + " checked only, " + AgentChannel.Refused + " refused)");
                lines.Add("  hourly copy on the game's thread: last " + Perf.CaptureLastMs.ToString("0.00", Text.Inv) + " ms, average "
                          + avg.ToString("0.00", Text.Inv) + " ms, max " + Perf.CaptureMaxMs.ToString("0.00", Text.Inv) + " ms over " + Perf.Captures + " hours");
                lines.Add("  files: " + Paths.Data(Bridge.CampaignId));
            }
            double eff = Background.EfficientShare;
            lines.Add("  worker: " + Background.Placement + "; jobs " + Background.Ran + ", queued " + Background.Queued + ", dropped " + Background.Dropped
                      + ", failed " + Background.Failed + (double.IsNaN(eff) ? "" : "; ran on efficiency cores " + (eff * 100).ToString("0", Text.Inv) + "% of the time"));
            lines.Add("  logs: " + Settings.Detail + " detail; game hooks: " + GameHooks.Status + "; lords watched: " + LordWatch.Count);
            lines.Add("  this launch's log folder: " + (Diag.SessionDir ?? "(none)"));
            lines.Add("  processor: " + Cpu.Description);
            lines.Add("  log: " + Log.FilePath);
            return string.Join("\n", lines);
        });

        [CommandLineFunctionality.CommandLineArgumentFunction("run", "agents")]
        public static string RunCmd(List<string> args) => Cmd("run", args, () =>
        {
            string sub = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "";
            switch (sub)
            {
                case "": return Run.Status();
                case "check": return Run.CheckText();
                case "stop": return Run.Stop();
                case "playerless": return Playerless.Command(args);
                case "autorecruit": return PacLink.AutoRecruitText();
                case "note":
                    string text = string.Join(" ", args.Skip(1)).Trim();
                    return text.Length == 0 ? "Usage: agents.run note <what you want kept, with today's day of the run>" : Run.Note(text);
                default: return "Usage: agents.run [check|note <text>|stop|autorecruit|playerless [go] [wanderer]|playerless undo [go] ...]\n" + Playerless.Usage + "\n" + Playerless.UndoUsage;
            }
        });

        // 0.32.0 (Garrisons): the garrison keeper as it stands, a holding's page, or the plans kept now
        [CommandLineFunctionality.CommandLineArgumentFunction("garrisons", "agents")]
        public static string GarrisonsCmd(List<string> args) => Cmd("garrisons", args, () =>
        {
            string head = "Garrison keeper: " + (Garrisons.GarrisonKeeper.Active ? "keeps the plans of " + Names.Faction(Garrisons.GarrisonKeeper.Realm) : "off (it runs while your lieutenant is live, Improved Garrisons is found and settings.txt's garrisons is on)")
                          + ". Improved Garrisons: " + Garrisons.IgLink.Why + ". Hooks: settings " + Garrisons.GarrisonHooks.SettingsInstalled + ", the game's take " + Garrisons.GarrisonHooks.TakeInstalled
                          + ", its leave " + Garrisons.GarrisonHooks.LeaveInstalled + ", TFAOMFixes' draw " + Garrisons.GarrisonHooks.FixesInstalled
                          + ". Vassals' holdings handed our settings: " + (Garrisons.GarrisonKeeper.PostfixWorks() is bool ok ? (ok ? "yes, checked" : "NO (the lookup does not return ours)") : "none to check") + ".\n";
            if (args != null && args.Count > 0 && args[0] == "keep")
            {
                List<string> did = Garrisons.GarrisonKeeper.Keep(null);
                Garrisons.GarrisonFacts.Publish();
                return head + "Kept now: " + (did.Count > 0 ? string.Join("; ", did) : "nothing to do") + ".";
            }
            if (!Garrisons.GarrisonKeeper.Active) return head;
            Garrisons.GarrisonFacts.Publish();
            if (args != null && args.Count > 0)
            {
                TaleWorlds.CampaignSystem.Settlements.Settlement s = TaleWorlds.CampaignSystem.Settlements.Settlement.Find(args[0]) ?? Orders.SettlementFor(string.Join(" ", args), out _);
                if (s == null) return head + "No holding '" + string.Join(" ", args) + "'.";
                return head + (Garrisons.GarrisonFacts.PageFor(Garrisons.GarrisonKeeper.Realm.StringId, s.StringId) ?? Garrisons.GarrisonFacts.LineFor(s));
            }
            return head + Garrisons.GarrisonFacts.SectionFor(Garrisons.GarrisonKeeper.Realm.StringId);
        });

        // Nov 24: the sieges and storms under way, for the storm-at-reload diagnosis (AiProbe)
        [CommandLineFunctionality.CommandLineArgumentFunction("storms", "agents")]
        public static string StormsCmd(List<string> args) => Cmd("storms", args, AiProbe.Storms);

        [CommandLineFunctionality.CommandLineArgumentFunction("health", "agents")]
        public static string Health(List<string> args) => Cmd("health", args, Diag.HealthText);

        [CommandLineFunctionality.CommandLineArgumentFunction("blackbox", "agents")]
        public static string BlackBox(List<string> args) => Cmd("blackbox", args, () =>
            Background.Ask(() => Diag.DumpBlackBox("you asked (agents.blackbox)"), Wait, out string path) && path != null
                ? "Black box written: " + path
                : "The black box could not be written (no log folder this launch, or the helper is busy).");

        [CommandLineFunctionality.CommandLineArgumentFunction("probe", "agents")]
        public static string ProbeCmd(List<string> args) => Cmd("probe", args, () =>
            "Freeze probe: " + Watchdog.RunProbe("you asked (agents.probe), to check it works") + "\nIt takes a few seconds; the file appears in this launch's log folder.");

        [CommandLineFunctionality.CommandLineArgumentFunction("detail", "agents")]
        public static string Detail(List<string> args) => Cmd("detail", args, () =>
        {
            if (args == null || args.Count == 0)
                return "The logs record " + Settings.Detail + " detail. agents.detail full | everyday (everyday leaves out the fast watch on ordered lords and the movement watcher).";
            Settings.Detail = Settings.DetailLevel(args[0]);
            Settings.Save();
            GameHooks.Apply();
            return "The logs now record " + Settings.Detail + " detail. Game hooks: " + GameHooks.Status;
        });

        [CommandLineFunctionality.CommandLineArgumentFunction("hooks", "agents")]
        public static string Hooks(List<string> args) => Cmd("hooks", args, () =>
        {
            string which = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "";
            string onOff = args != null && args.Count > 1 ? args[1] : (which == "on" || which == "off" ? which : "");
            if (onOff.Length == 0)
                return "Game hooks: " + GameHooks.Status + ". Movement watcher " + (Settings.Witness ? "on" : "off") + " (works in full detail only), AI reasons "
                       + (Settings.AiReasons ? "on" : "off") + ".\nUsage: agents.hooks on|off, or agents.hooks witness|reasons on|off";
            bool on = Settings.On(onOff, true);
            if (which == "witness" || which == "on" || which == "off") Settings.Witness = on;
            if (which == "reasons" || which == "on" || which == "off") Settings.AiReasons = on;
            Settings.Save();
            GameHooks.Apply();
            return "Movement watcher " + (Settings.Witness ? "on" : "off") + ", AI reasons " + (Settings.AiReasons ? "on" : "off") + ". Game hooks: " + GameHooks.Status
                   + (on ? "" : "\n(Hooks already attached stay attached until the game restarts, but they record nothing while off.)");
        });

        [CommandLineFunctionality.CommandLineArgumentFunction("alarms", "agents")]
        public static string Alarms(List<string> args) => Cmd("alarms", args, () =>
        {
            if (args == null || args.Count == 0) return "Serious alarms on screen: " + (Settings.ScreenAlarms ? "on" : "off") + ". agents.health lists them all.";
            Settings.ScreenAlarms = Settings.On(args[0], Settings.ScreenAlarms);
            Settings.Save();
            return "Serious alarms on screen: " + (Settings.ScreenAlarms ? "on." : "off.");
        });

        [CommandLineFunctionality.CommandLineArgumentFunction("view", "agents")]
        public static string View(List<string> args) => Cmd("view", args, () =>
        {
            if (Campaign.Current == null || !Bridge.Running) return "Load a campaign first.";
            if (Bridge.Watched == null) return "No realm is under watch. Choose one with agents.watch.";
            // agents.view [realm]: the first watched realm's report, or the one named
            Kingdom which = args != null && args.Count > 0 ? Bridge.SeatOf(Bridge.Resolve(string.Join(" ", args))?.StringId) : Bridge.Watched;
            if (which == null) return "No watched realm matches '" + string.Join(" ", args) + "'. Watched: " + string.Join(", ", Bridge.Seats.Select(k => Names.Faction(k) + " (" + k.StringId + ")"));
            Snapshot snap = Capture.Take(Bridge.Seats, true);
            return Background.Ask(() => Brain.ReportNow(snap, which.StringId), Wait, out string result) ? result : "The worker did not answer within 5 seconds; try again.";
        });

        [CommandLineFunctionality.CommandLineArgumentFunction("map", "agents")]
        public static string Map(List<string> args) => Cmd("map", args, () =>
        {
            if (Campaign.Current == null || !Bridge.Running) return "Load a campaign first.";
            if (args != null && args.Count > 0 && args[0].Equals("again", StringComparison.OrdinalIgnoreCase))
            {
                MapExport.Start(true);
                return "Copying the walking map anew: " + MapExport.Progress + ". It goes on in small slices while you play (faster while paused).";
            }
            return "Walking map: " + MapExport.Progress + (MapExport.Folder != null ? "\nFolder: " + MapExport.Folder : "")
                   + "\nDashboard frames written this session: " + LiveMap.Frames + (LiveMap.Frames > 0 ? " (the last " + (LiveMap.LastBytes / 1024) + " KB in " + LiveMap.LastMs.ToString("0", Text.Inv) + " ms)" : "")
                   + "\nThe dashboard: run scripts\\dashboard.ps1, then open http://localhost:7329/";
        });

        /// <summary>The ways (docs/PLAN-ways.md): the walking mesh copied out of the engine, the copy of its way-finder and its proof; "again" copies the mesh anew, "proof N" runs the proof on N pairs.</summary>
        [CommandLineFunctionality.CommandLineArgumentFunction("ways", "agents")]
        public static string WaysCommand(List<string> args) => Cmd("ways", args, () =>
        {
            if (Campaign.Current == null || !Bridge.Running) return "Load a campaign first.";
            string dir = MapExport.Folder;
            if (dir == null || !MapExport.Ready) return "The walking map is not copied yet: " + MapExport.Progress;
            string first = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "";
            if (first == "again")
            {
                string r = NavMeshDump.Run(dir);
                Ways.Load(dir);
                return "Walking mesh: " + r + "\nWays: " + Ways.Status;
            }
            if (first == "proof")
            {
                int n = args.Count > 1 && int.TryParse(args[1], out int k) ? Math.Max(10, Math.Min(20000, k)) : 2000;
                return NavProof.Start(dir, n) + ". It runs in small slices on the campaign map; agents.ways shows how far it is.";
            }
            return "Walking mesh: " + NavSetup.DumpResult + "\nWays: " + Ways.Status + "\nProof: " + NavProof.Progress + "\nFolder: " + dir;
        });

        [CommandLineFunctionality.CommandLineArgumentFunction("pokes", "agents")]
        public static string Pokes(List<string> args) => Cmd("pokes", args, () =>
        {
            int n = args != null && args.Count > 0 && int.TryParse(args[0], out int x) ? x : 10;
            return Background.Ask(() => Brain.ShowPokes(n), Wait, out string result) ? result : "The worker did not answer within 5 seconds.";
        });

        [CommandLineFunctionality.CommandLineArgumentFunction("chronicle", "agents")]
        public static string ChronicleLines(List<string> args) => Cmd("chronicle", args, () =>
        {
            // agents.chronicle [n] [realm]
            int n = args != null && args.Count > 0 && int.TryParse(args[0], out int x) ? x : 15;
            List<string> rest = (args ?? new List<string>()).Where(a => !int.TryParse(a, out _)).ToList();
            string realm = rest.Count > 0 ? Bridge.Resolve(string.Join(" ", rest))?.StringId : null;
            return Background.Ask(() => Chronicle.For(realm).Last(n), Wait, out string result) ? result : "The worker did not answer within 5 seconds.";
        });

        [CommandLineFunctionality.CommandLineArgumentFunction("recruits", "agents")]
        public static string Recruits(List<string> args) => Cmd("recruits", args, () =>
            Campaign.Current == null ? "Load a campaign first."
            : "Right now: " + Recruitment.Daily(true) + ".\nLast whole day: " + Recruitment.LastSummary
              + "\nEach day's numbers, lord by lord and place by place, are in recruitment.jsonl in this campaign's folder.");

        [CommandLineFunctionality.CommandLineArgumentFunction("vision_check", "agents")]
        public static string VisionCheck(List<string> args) => Cmd("vision_check", args, () => Campaign.Current == null ? "Load a campaign first." : Vision.CheckPlayer());

        [CommandLineFunctionality.CommandLineArgumentFunction("record", "agents")]
        public static string Record(List<string> args) => Cmd("record", args, () =>
        {
            string what = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "status";
            if (what == "on" || what == "off")
            {
                Settings.Record = what == "on";
                Settings.Save();
                return "Recorder " + (Settings.Record ? "on." : "off.");
            }
            if (what == "show")
            {
                int n = args.Count > 1 && int.TryParse(args[1], out int x) ? x : 10;
                return Background.Ask(() => Brain.ShowDecisions(n), Wait, out string result) ? result : "The worker did not answer within 5 seconds.";
            }
            return "Recorder " + (Settings.Record ? "on" : "OFF") + ". This session: " + Recorder.Committed + " decisions from " + Recorder.Clicks
                   + " changes of course; vassal orders: " + PacReader.Status + ". Files: " + System.IO.Path.Combine(Paths.Data(Bridge.CampaignId), "record");
        });

        [CommandLineFunctionality.CommandLineArgumentFunction("perf", "agents")]
        public static string PerfCmd(List<string> args) => Cmd("perf", args, () =>
        {
            if (args != null && args.Count > 0 && (args[0] == "on" || args[0] == "off"))
            {
                Settings.Perf = args[0] == "on";
                Settings.Save();
                return "Performance log " + args[0] + ".";
            }
            string summary = Background.Ask(PerfLog.Summary, Wait, out string s) ? s : "  (the worker did not answer)";
            double avg = Perf.Captures > 0 ? Perf.CaptureSumMs / Perf.Captures : 0;
            double eff = Background.EfficientShare;
            return "Performance, last 15 minutes of campaign map:\n" + summary + "\n"
                   + "  hourly copy: average " + avg.ToString("0.00", Text.Inv) + " ms, max " + Perf.CaptureMaxMs.ToString("0.00", Text.Inv) + " ms\n"
                   + "  worker on efficiency cores: " + (double.IsNaN(eff) ? "n/a" : (eff * 100).ToString("0", Text.Inv) + "%") + " (" + Background.Placement + ")\n"
                   + "  the full log is in " + System.IO.Path.Combine(Paths.Root, "perf");
        });

        [CommandLineFunctionality.CommandLineArgumentFunction("bridge", "agents")]
        public static string BridgeCmd(List<string> args) => Cmd("bridge", args, () =>
        {
            if (args == null || args.Count == 0) return "The bridge is " + (Settings.Bridge ? "on" : "off") + ". Use agents.bridge on or agents.bridge off.";
            Settings.Bridge = Settings.On(args[0], Settings.Bridge);
            Settings.Save();
            return "Bridge " + (Settings.Bridge ? "on" : "off") + ". (Hand orders keep holding either way; release them with agents.release all.)";
        });

        [CommandLineFunctionality.CommandLineArgumentFunction("notify", "agents")]
        public static string Notify(List<string> args) => Cmd("notify", args, () =>
        {
            if (args == null || args.Count == 0) return "On-screen messages are " + (Settings.Notify ? "on" : "off") + ".";
            Settings.Notify = Settings.On(args[0], Settings.Notify);
            Settings.Save();
            return "On-screen messages " + (Settings.Notify ? "on." : "off.");
        });

        [CommandLineFunctionality.CommandLineArgumentFunction("watch", "agents")]
        public static string Watch(List<string> args) => Cmd("watch", args, () =>
        {
            // since 0.9 the realms watched are the agents' own (each folder's agent.txt)
            if (Settings.AgentFolders.Count > 0)
                return "Watching: " + (Bridge.Running ? Bridge.WatchedSummary() : string.Join(", ", Settings.AgentFolders))
                       + "\nEach agent is a folder with its agent.txt; the list is 'agents' in settings.txt. Add one with scripts\\setup-agent.ps1, with the game closed.";
            if (args == null || args.Count == 0) return "Watching: " + (Bridge.Running ? Bridge.WatchedSummary() : Settings.Watch);
            string want = string.Join(" ", args);
            if (Campaign.Current == null) { Settings.Watch = want; Settings.Save(); return "Will watch '" + want + "' once a campaign is loaded."; }
            // more than one realm (each with its own agent and channel) is set up at a load: saved now, in force at the next
            if (want.IndexOf(',') >= 0) { Settings.Watch = want; Settings.Save(); return "Saved: will watch " + want + " from the next time a campaign is loaded (each realm needs its channel folder: agent_dir for the first, agent_dir.<realm id> for the others)."; }
            Kingdom k = Bridge.Resolve(want);
            if (k == null) return "No realm matches '" + want + "'. Realms: " + string.Join(", ", Kingdom.All.Where(x => !x.IsEliminated).Select(x => Names.Faction(x)));
            if (Orders.Count > 0) Orders.Release(new List<string> { "all" });
            Bridge.Watched = k;
            Bridge.Seats = new List<Kingdom> { k };
            Settings.Watch = k.StringId;
            Settings.Save();
            LordWatch.Refresh();
            return "Now watching " + Bridge.WatchedSummary();
        });

        [CommandLineFunctionality.CommandLineArgumentFunction("order", "agents")]
        public static string Order(List<string> args) => Cmd("order", args, () => Orders.Give(args));

        [CommandLineFunctionality.CommandLineArgumentFunction("tools", "agents")]
        public static string ToolsCmd(List<string> args) => Cmd("tools", args, () =>
        {
            List<string> problems = Tools.Library.Problems();
            string head = problems.Count == 0 ? "The tool library: " + Tools.Library.All.Count + " orders, all checked.\n"
                                              : "The tool library has " + problems.Count + " problems: " + string.Join("; ", problems) + "\n";
            if (args != null && args.Count > 0)
            {
                Tools.ToolDef d = Tools.Library.Get(args[0]);
                return d == null ? "No order called '" + args[0] + "'. agents.tools lists them all." : head + d.Describe();
            }
            return head + Tools.Library.Text();
        });

        [CommandLineFunctionality.CommandLineArgumentFunction("vassal", "agents")]
        public static string Vassal(List<string> args) => Cmd("vassal", args, () => Orders.GiveVassal(args));

        [CommandLineFunctionality.CommandLineArgumentFunction("rebalance", "agents")]
        public static string Rebalance(List<string> args) => Cmd("rebalance", args, () => TestSetup.Rebalance(args));

        /// <summary>One realm folded into another (0.19.6, Annex): agents.annex gundabad dolguldur shows it, go carries it out.</summary>
        [CommandLineFunctionality.CommandLineArgumentFunction("annex", "agents")]
        public static string AnnexRealm(List<string> args) => Cmd("annex", args, () => Annex.Run(args));

        [CommandLineFunctionality.CommandLineArgumentFunction("agent", "agents")]
        public static string Agent(List<string> args) => Cmd("agent", args, () =>
        {
            // since 0.9 each agent is a folder with its own agent.txt (realm, mode, lords): agents.agent [realm] off|shadow|live [lords]
            if (Settings.AgentFolders.Count > 0)
            {
                List<RealmAgent> all = Agents.All;
                string Line(RealmAgent a) => "  " + (a.Realm ?? "?") + ": " + a.Channel.ModeText() + " Folder: " + a.Config.Workspace;
                if (args == null || args.Count == 0)
                    return "Agents (each folder's agent.txt; the list is 'agents' in settings.txt):\n" + string.Join("\n", all.Select(Line))
                           + "\n  usage: agents.agent [realm] off | shadow | live [lord, lord, ...]";
                List<string> rest = args.ToList();
                RealmAgent which = all.Count == 1 ? all[0] : null;
                Kingdom named = Campaign.Current != null ? Bridge.Resolve(rest[0]) : null;
                if (named != null && Agents.Of(named.StringId) != null) { which = Agents.Of(named.StringId); rest.RemoveAt(0); }
                if (which == null) return "Name the agent's realm first: " + string.Join(", ", all.Select(a => a.Realm)) + ".";
                string mode = rest.Count > 0 ? rest[0].ToLowerInvariant() : "";
                if (mode != "off" && mode != "shadow" && mode != "live") return "Usage: agents.agent [realm] off | shadow | live [lord, lord, ...]";
                which.Config.Mode = mode;
                if (mode == "live") which.Config.Lords = rest.Count > 1 ? string.Join(" ", rest.Skip(1)) : "all";
                try { which.Config.Save(); }
                catch (Exception e) { return "The mode changed for this session, but agent.txt could not be written: " + e.Message; }
                Log.Line("agent for " + which.Realm + " set: " + which.Config.Mode + ", lords " + which.Config.Lords);
                AgentChannel.RequestScan();
                return Line(which);
            }
            string what = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "";
            switch (what)
            {
                case "off":
                case "shadow":
                    Settings.Agent = what;
                    break;
                case "live":
                    Settings.Agent = "live";
                    Settings.AgentLords = args.Count > 1 ? string.Join(" ", args.Skip(1)) : "all";
                    break;
                case "dir":
                    if (args.Count < 2) return "Agent channel folder: " + Settings.AgentFolder;
                    Settings.AgentDir = string.Join(" ", args.Skip(1));
                    break;
                case "":
                    return "Agent channel: " + AgentChannel.ModeText() + "\n  folder: " + Settings.AgentFolder
                           + "\n  usage: agents.agent off | shadow | live [lord, lord, ...] | dir <folder>";
                default:
                    return "Usage: agents.agent off | shadow | live [lord, lord, ...] | dir <folder>";
            }
            Settings.Save();
            // the settings of 0.8 describe every agent of this load: they all take the change now (the folder is the first one's)
            foreach (RealmAgent a in Agents.All) { a.Config.Mode = Settings.Agent; a.Config.Lords = Settings.AgentLords; }
            if (what == "dir") Agents.For(null).Config.ChannelDir = Settings.AgentFolder;
            Log.Line("agent channel set: " + Settings.Agent + ", lords " + Settings.AgentLords + ", folder " + Settings.AgentFolder);
            AgentChannel.RequestScan();
            return "Agent channel: " + AgentChannel.ModeText() + "\n  folder: " + Settings.AgentFolder;
        });

        [CommandLineFunctionality.CommandLineArgumentFunction("orders", "agents")]
        public static string OrdersList(List<string> args) => Cmd("orders", args, Orders.List);

        [CommandLineFunctionality.CommandLineArgumentFunction("release", "agents")]
        public static string Release(List<string> args) => Cmd("release", args, () => Orders.Release(args));
    }
}
