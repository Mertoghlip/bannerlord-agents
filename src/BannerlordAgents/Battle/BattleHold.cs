using System;
using System.Reflection;
using TaleWorlds.Engine;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.View.MissionViews;
using TaleWorlds.MountAndBlade.View.Screens;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// Keeps the loading picture up while the enemy's commander thinks. Before the game takes the picture away it asks every part of the battle's screen, frame after frame,
    /// whether it is ready (MissionScreen, IsReady): this part says no until the agent's men are placed, never longer than the set limit, and yes on any error.
    /// </summary>
    internal sealed class BattleHold : MissionView
    {
        private readonly BattleAgent _agent;
        private bool _done, _textFailed;
        private string _said;

        private BattleHold(BattleAgent agent) { _agent = agent; }

        /// <summary>False when the battle has no screen of the usual kind: then nothing waits.</summary>
        internal static bool Attach(Mission mission, BattleAgent agent)
        {
            if (!(MissionState.Current?.Handler is MissionScreen screen)) return false;
            var hold = new BattleHold(agent);
            mission.AddMissionBehavior(hold);
            screen.RegisterView(hold);
            return true;
        }

        public override bool IsReady()
        {
            if (_done) return true;
            try
            {
                if (!_agent.HoldsPicture(out string say)) _done = true;
                Say(_done ? "" : say);
            }
            catch (Exception e)
            {
                _done = true;
                _agent.Failed("holding the loading picture", e);
            }
            return _done;
        }

        /// <summary>The line under the loading picture: the window's own field for text, which is empty in my campaign.</summary>
        private void Say(string text)
        {
            if (_textFailed || text == null || text == _said) return;
            try
            {
                object manager = LoadingWindow.LoadingWindowManager;
                object vm = manager?.GetType().GetField("_loadingWindowViewModel", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(manager);
                PropertyInfo p = vm?.GetType().GetProperty("DescriptionText");
                if (p == null) { _textFailed = true; Log.Line("the battle agent: the loading picture has no place for text"); return; }
                p.SetValue(vm, text);
                _said = text;
            }
            catch (Exception e) { _textFailed = true; Diag.Swallowed("the battle agent's line on the loading picture", e); }
        }
    }
}
