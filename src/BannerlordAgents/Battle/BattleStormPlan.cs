using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// In a storm the agent serves in, the game's own siege plan gives nothing up (battle-siege.nobody-gives-up). That plan (TacticBreachWalls) looks now and then whether its side's strength has
    /// sunk under a share of what it began with, by how many sides are open and how many men are in; then it sends everybody whose AI is on into a retreat, for good. The strength it began
    /// with is set to nothing here, so that no share of it is ever missed, just before each such look; a retreat it had already begun ends, and it plans anew. When the agent no longer serves
    /// (my key, other sides), the plan gets its number back. Everything else it decides by itself, and men who panic run as ever.
    ///
    /// The patch sits on the plan's own look (CheckAndChangeState), which is long and has loops, so that it can't have been folded into its caller. Nothing here throws into the game.
    /// </summary>
    internal static class BattleStormPlan
    {
        private const string Owner = "BannerlordAgents.battle.storm";
        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static bool _tried;
        /// <summary>null while it wasn't tried, "" when the game's plan is as I know it, else why not.</summary>
        internal static string Fault { get; private set; }

        private static FieldInfo _indicators, _start, _state;
        private static MethodInfo _lanes, _should;
        private static object _retreating, _unset;
        /// <summary>Of each plan that was changed: the strength it began with.</summary>
        private sealed class Was { public float Start; public bool Wished; }
        private static ConditionalWeakTable<object, Was> _was = new ConditionalWeakTable<object, Was>();

        /// <summary>Asked for the plan's side at each of its looks: does the agent serve in this storm, so that nobody gives it up?</summary>
        internal static Func<Team, bool> Served;
        /// <summary>The first time in a battle that a plan would have given the storm up.</summary>
        internal static Action Wished;

        internal static bool Install()
        {
            if (_tried) return Fault == "";
            _tried = true;
            try
            {
                Type plan = typeof(TacticBreachWalls);
                _indicators = plan.GetField("_indicators", All) ?? throw new MissingFieldException("its numbers");
                _start = _indicators.FieldType.GetField("StartingPowerRatio", All) ?? throw new MissingFieldException("the strength it began with");
                _state = plan.GetField("_tacticState", All) ?? throw new MissingFieldException("what it is doing");
                _retreating = Enum.Parse(_state.FieldType, "Retreating");
                _unset = Enum.Parse(_state.FieldType, "Unset");
                _lanes = plan.GetMethod("DetermineCurrentLanes", All);
                _should = plan.GetMethod("ShouldRetreat", All);
                MethodInfo look = plan.GetMethod("CheckAndChangeState", All) ?? throw new MissingMethodException("its look");
                new Harmony(Owner).Patch(look, new HarmonyMethod(typeof(BattleStormPlan).GetMethod(nameof(Before), BindingFlags.Static | BindingFlags.NonPublic)));
                Fault = "";
            }
            catch (Exception e)
            {
                Fault = e.Message;
                Diag.Error("the battle agent: the game's own siege plan is another than I know, so it may still give a storm up", e, true);
            }
            Diag.Event("battle", "the game's own siege plan", new { found = Fault == "", fault = Fault });
            return Fault == "";
        }

        private static void Before(TacticBreachWalls __instance)
        {
            try { Look(__instance, __instance.Team); }
            catch (Exception e) { Diag.Swallowed("the battle agent: keeping the game's siege plan from giving the storm up", e); }
        }

        private static void Look(TacticBreachWalls plan, Team team)
        {
            bool serves = Served?.Invoke(team) == true;
            object n = _indicators.GetValue(plan);
            if (!serves)
            {
                if (n != null && _was.TryGetValue(plan, out Was old)) { _start.SetValue(n, old.Start); _was.Remove(plan); }
                return;
            }
            if (_state.GetValue(plan).Equals(_retreating)) { _state.SetValue(plan, _unset); Wish(plan, n); }
            if (n == null) return;
            if (!_was.TryGetValue(plan, out Was was)) _was.Add(plan, was = new Was { Start = (float)_start.GetValue(n) });
            if (!was.Wished && Would(plan, n, was.Start, team)) Wish(plan, n);
            _start.SetValue(n, 0f);   // strength / 0 is above every share, and 0 / 0 is under none
        }

        /// <summary>Would it give up now, by its own reckoning? Only for the log, so a fault in asking means no.</summary>
        private static bool Would(TacticBreachWalls plan, object n, float start, Team team)
        {
            if (_lanes == null || _should == null) return false;
            try
            {
                int inside = 0;
                foreach (Formation f in team.FormationsIncludingEmpty) if (f.CountOfUnits > 0 && TeamAISiegeComponent.IsFormationInsideCastle(f, true)) inside++;
                object lanes = _lanes.Invoke(plan, null);
                _start.SetValue(n, start);
                return (bool)_should.Invoke(plan, new[] { lanes, inside });
            }
            catch (Exception) { return false; }
            finally { _start.SetValue(n, 0f); }
        }

        private static void Wish(TacticBreachWalls plan, object n)
        {
            if (_was.TryGetValue(plan, out Was was)) { if (was.Wished) return; was.Wished = true; }
            else if (n != null) _was.Add(plan, new Was { Start = (float)_start.GetValue(n), Wished = true });
            Wished?.Invoke();
        }
    }
}
