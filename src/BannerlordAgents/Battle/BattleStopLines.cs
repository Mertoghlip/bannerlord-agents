using System;
using System.Collections.Generic;
using BannerlordAgents.Common;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.View.Screens;
using TaleWorlds.ScreenSystem;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// The lines about agents that have stopped, kept until my screen can show them: not under the loading picture, where nobody reads them, but in the first frame after it; and on the map
    /// when the battle is over before that. Only on the game's own thread.
    /// </summary>
    internal static class BattleStopLines
    {
        private sealed class One { public bool Mine, Led; public BattleStop Stop; public string More; }
        private static readonly List<One> Waiting = new List<One>();
        private static Mission _of;
        private static string _told, _why;

        /// <summary>more: said after it in the same line. Which of the two comes first gives the reason, the other then says "the same".</summary>
        internal static void Add(bool mine, BattleStop stop, bool led, string more = null)
        {
            if (stop == null) return;
            if (_of != Mission.Current) { _of = Mission.Current; _told = _why = null; }
            Waiting.Add(new One { Mine = mine, Stop = stop, Led = led, More = more });
        }

        /// <summary>Each frame of the game, in a battle or not.</summary>
        internal static void Look()
        {
            if (Waiting.Count == 0) return;
            try
            {
                if (LoadingWindow.IsLoadingWindowActive || !(Mission.Current != null ? ScreenManager.TopScreen is MissionScreen : LieutenantWindow.OnMap())) return;
                var now = new List<One>(Waiting);
                Waiting.Clear();
                foreach (One o in now)
                {
                    string text = BattleStops.Words(o.Mine, o.Stop, o.Led, o.Stop.Kind == "failed" && o.Stop.Why != _why ? null : _told) + (o.More == null ? "" : " " + o.More);
                    _told = o.Stop.Kind;
                    _why = o.Stop.Why;
                    Log.Line("told: " + text);
                    if (!o.Mine || !LieutenantBattle.StopLine(text)) Ui.Say(text, Colors.Yellow);
                }
            }
            catch (Exception e) { Waiting.Clear(); Diag.Swallowed("saying that an agent has stopped", e); }
        }
    }
}
