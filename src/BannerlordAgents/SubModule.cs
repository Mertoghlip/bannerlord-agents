using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.ModuleManager;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents
{
    /// <summary>
    /// Entry point of the Bannerlord Agents module, the game side of the CS 329M project.
    ///
    /// This is its own module on purpose, separate from TFAOMFixes: its own DLL, settings and logs, and no shared
    /// code, so the project's build never gets mixed up with the personal fixes.
    ///
    /// Version 0.3 adds the strategists' flight recorder (docs/LOGGING.md): heartbeats and a watchdog, a folder of
    /// detailed logs per launch, alarms, the black box, the freeze probe, and the two game hooks. All the heavy work
    /// runs on background threads kept on the efficiency cores; the game's thread only copies numbers.
    /// Version 0.4 adds the tools (docs/TOOLS.md); 0.5 the watched realm's chronicle, its memory of the war (docs/MEMORY.md).
    /// </summary>
    public class SubModule : MBSubModuleBase
    {
        public static string Version => typeof(SubModule).Assembly.GetName().Version.ToString(3);
        private static bool _modulesLogged;
        /// <summary>The modules of this launch, in load order, with their versions (a test run's setup keeps them).</summary>
        public static System.Collections.Generic.List<string> Modules = new System.Collections.Generic.List<string>();

        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();
            Settings.Load();
            Cpu.Detect();
            string previous = Diag.StartLaunch();
            Background.Start();
            // 0.30.0: the helper's threads for ways worked out side by side (WayPool; settings.txt route_threads)
            WayPool.Ensure(Settings.RouteThreads);
            Watchdog.Start();
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Diag.OnUnhandled(e.ExceptionObject as Exception, e.IsTerminating);
            AppDomain.CurrentDomain.ProcessExit += (s, e) => Diag.EndLaunch("the game closed");
            Log.Line("Bannerlord Agents " + Version + " loaded. Processor: " + Cpu.Description + ". Settings: " + (Settings.AgentFolders.Count > 0 ? "agents " + string.Join("; ", Settings.AgentFolders) : "watch " + Settings.Watch + ", agent " + Settings.Agent)
                     + ", bridge " + (Settings.Bridge ? "on" : "off") + ", recorder " + (Settings.Record ? "on" : "off")
                     + ", performance log " + (Settings.Perf ? "on" : "off") + ", logs " + Settings.Detail + " detail" + ", way threads " + Settings.RouteThreads
                     + (Settings.Unknown.Count > 0 ? "; settings lines not understood: " + string.Join(" | ", Settings.Unknown) : ""));
            Log.Line("this launch's log folder: " + (Diag.SessionDir ?? "(none: the detailed logs are off)"));
            if (previous != null) Diag.Alarm("previous_launch_unclean", previous);
            Diag.Event("session", "loaded", new { version = Version, detail = Settings.Detail, agent = Settings.Agent });
            string dll = typeof(SubModule).Assembly.Location;
            Background.Post("build stamp", () => Log.Line("build: " + BuildStamp(dll)));
        }

        /// <summary>Which build actually runs: its file time and a short fingerprint, so a stale install cannot fool us.</summary>
        private static string BuildStamp(string dll)
        {
            try
            {
                var info = new FileInfo(dll);
                using (SHA256 sha = SHA256.Create())
                using (FileStream fs = File.OpenRead(dll))
                {
                    string hash = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").Substring(0, 16).ToLowerInvariant();
                    return Path.GetFileName(dll) + " " + Version + ", built " + info.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss") + ", " + info.Length + " bytes, sha256 " + hash + "...";
                }
            }
            catch (Exception e)
            {
                Diag.Swallowed("build stamp", e);
                return "(could not be read: " + e.Message + ")";
            }
        }

        protected override void OnBeforeInitialModuleScreenSetAsRoot()
        {
            base.OnBeforeInitialModuleScreenSetAsRoot();
            if (_modulesLogged) return;
            _modulesLogged = true;
            try
            {
                var mods = ModuleHelper.GetActiveModules().Select(m => m.Id + " " + m.Version).ToList();
                Modules = mods;
                Log.Line("modules loaded (" + mods.Count + ", in load order): " + string.Join(", ", mods));
                Diag.Event("session", "modules", new { modules = mods });
            }
            catch (Exception e) { Diag.Swallowed("listing the modules", e); }
        }

        /// <summary>Every frame in every state: the heartbeat, and on-screen messages.</summary>
        protected override void OnApplicationTick(float dt)
        {
            base.OnApplicationTick(dt);
            Watchdog.Frame();
            Run.Frame(dt);
            Background.DrainToUi();
            LieutenantWindow.Frame();
            MapExport.Frame();
            NavSetup.Frame();
            PlayerBattles.Frame();
            MemoryTidy.Frame();
            CarryOn.Frame();
            Autopilot.Frame();
            if (!_battleOff) Battle(null);
        }

        /// <summary>
        /// A battle's behaviours are being set up (0.34.0): the read-only battle recorder joins a campaign battle the player is in, only with
        /// battle_record = on (docs/BATTLE-DISCOVERY.md). Only the battle agent acts inside a battle, and only with battle.txt's battle_agent = on.
        /// </summary>
        public override void OnMissionBehaviorInitialize(Mission mission)
        {
            base.OnMissionBehaviorInitialize(mission);
            if (Settings.BattleRecord) BattleRecorder.Attach(mission);
            if (!_battleOff) Battle(mission);
            if (!_mineOff) Mine(mission);
            if (!_shapedOff) Shaped(mission);
            if (!_suppliesOff) Supplies(mission);
        }

        /// <summary>The line I draw for a formation, and the scatter that fills a castle's walls (battle.txt: battle_shaped, battle_scatter), behind a door of its own.</summary>
        private static void Shaped(Mission mission)
        {
            try { ShapedAttach(mission); }
            catch (Exception e)
            {
                _shapedOff = true;
                try { Diag.Error("shaped formation: off until the game is started again", e); } catch { }
            }
        }

        private static bool _shapedOff;
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void ShapedAttach(Mission mission) => BannerlordAgents.Battle.BattleShaped.Attach(mission);

        /// <summary>Stones and arrow barrels (battle.txt: battle_supplies), behind a door of their own: what goes wrong there takes nothing else out.</summary>
        private static void Supplies(Mission mission)
        {
            try { SuppliesAttach(mission); }
            catch (Exception e)
            {
                _suppliesOff = true;
                try { Diag.Error("stones and arrow barrels: off until the game is started again", e); } catch { }
            }
        }

        private static bool _suppliesOff;
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void SuppliesAttach(Mission mission) => BannerlordAgents.Battle.BattleSupplies.Attach(mission);

        /// <summary>My lieutenant's part in a battle, on my own side (battle.txt: battle_lieutenant), behind a door of its own like the battle agent's: neither can take the other out.</summary>
        private static void Mine(Mission mission)
        {
            try { MineAttach(mission); }
            catch (Exception e)
            {
                _mineOff = true;
                try { Diag.Error("my lieutenant in battles: off until the game is started again", e); } catch { }
            }
        }

        private static bool _mineOff;
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void MineAttach(Mission mission) => BannerlordAgents.Battle.BattleMine.Attach(mission);

        /// <summary>
        /// The battle agent (docs/BATTLE-AGENT.md), behind a door of its own: what goes wrong in there, a class that can't be loaded included, is logged once and
        /// closes the door for this launch, and the battle goes on under the game's AI. A mission: its behaviours are being set up; null: one more frame.
        /// </summary>
        private static void Battle(Mission mission)
        {
            try { if (mission != null) BattleAttach(mission); else BattleFrame(); }
            catch (Exception e)
            {
                _battleOff = true;
                try { Diag.Error("the battle agent: off until the game is started again", e); } catch { }
            }
        }

        private static bool _battleOff;
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void BattleAttach(Mission mission) => BannerlordAgents.Battle.BattleAgent.Attach(mission);
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void BattleFrame() => BannerlordAgents.Battle.BattleAgent.Frame();

        protected override void OnGameStart(Game game, IGameStarter gameStarterObject)
        {
            base.OnGameStart(game, gameStarterObject);
            try
            {
                if (game?.GameType is Campaign && gameStarterObject is CampaignGameStarter starter)
                {
                    starter.AddBehavior(new BridgeBehavior());
                    Log.Line("campaign starting: bridge added");
                }
            }
            catch (Exception e) { Diag.Error("adding the bridge to the campaign", e); }
        }

        public override void OnGameEnd(Game game)
        {
            base.OnGameEnd(game);
            try
            {
                if (game?.GameType is Campaign)
                {
                    Bridge.Stop();
                    Log.Line("campaign ended");
                }
            }
            catch (Exception e) { Diag.Swallowed("ending the campaign", e); }
        }

        protected override void OnSubModuleUnloaded()
        {
            // the helper's thread dies with the game: a save's files still in its queue are written first, a few seconds at most (Dec 23)
            CarryOn.HoldForWrites(null);
            Diag.EndLaunch("the game closed");
            base.OnSubModuleUnloaded();
        }
    }
}
