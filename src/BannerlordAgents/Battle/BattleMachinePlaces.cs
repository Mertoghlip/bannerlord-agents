using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BannerlordAgents.Common;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Missions;
using TaleWorlds.MountAndBlade.Missions.Handlers;
using TaleWorlds.MountAndBlade.ViewModelCollection.Order;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// Before a siege: which engine of mine stands at which of the places the game offers for them (contract battle-my-sieges, section 8). The same doors as my own menu uses, and the
    /// same limits; the game itself doesn't check them here, it breaks when an engine is set down that I don't have. Used only from OnMissionTick, while I place my men.
    /// </summary>
    internal sealed class BattleMachinePlaces
    {
        internal const string Kind = "engine place", Nothing = "none";

        private readonly Mission _mission;
        private readonly SiegeDeploymentHandler _handler;
        private readonly List<DeploymentPoint> _points = new List<DeploymentPoint>();

        internal BattleMachinePlaces(Mission mission)
        {
            _mission = mission;
            _handler = mission.GetMissionBehavior<SiegeDeploymentHandler>();
            if (_handler?.PlayerDeploymentPoints == null) return;
            // breached walls have a place as well, at which nothing can stand
            _points.AddRange(_handler.PlayerDeploymentPoints.Where(p => p != null && !p.IsDisabled && p.GetDeploymentPointType() != DeploymentPoint.DeploymentPointType.Breach && Fits(p).Any()));
        }

        /// <summary>I place my army myself, and still do.</summary>
        internal bool Open => _handler != null && _points.Count > 0 && _mission.Mode == TaleWorlds.Core.MissionMode.Deployment && _mission.PlayerTeam?.IsPlayerGeneral == true;

        /// <summary>The engine's name as the lieutenant knows it; null for what can't be set down.</summary>
        internal static string Word(Type t)
            => t == typeof(BatteringRam) ? "ram" : t == typeof(SiegeTower) ? "siege tower" : t == typeof(Trebuchet) ? "trebuchet" : t == typeof(FireBallista) ? "fire ballista" : t == typeof(Ballista) ? "ballista"
                : t == typeof(FireMangonel) ? "fire catapult" : t == typeof(Mangonel) ? "catapult" : null;

        private static Type Of(SynchedMissionObject w) => w == null ? null : MissionSiegeWeaponsController.GetWeaponType(w);
        private string Name(DeploymentPoint p) => Kind + " " + (_points.IndexOf(p) + 1);

        /// <summary>What this place takes, of the kinds I have at all.</summary>
        private IEnumerable<SiegeWeapon> Fits(DeploymentPoint p)
            => p.DeployableWeapons.OfType<SiegeWeapon>().Where(w => Word(Of(w)) != null && _handler.GetMaxDeployableWeaponCountOfPlayer(Of(w)) > 0);

        /// <summary>The places, for the table of things: what stands there, what else could, and how many of each are left.</summary>
        internal List<BattleThing> Things()
        {
            var l = new List<BattleThing>();
            if (!Open) return l;
            foreach (DeploymentPoint p in _points)
            {
                if (p.IsDisabled) continue;
                Vec3 at = p.GetDeploymentOrigin();
                // where a tower could stand, ladders go up when none does
                string empty = p.GetDeploymentPointType() == DeploymentPoint.DeploymentPointType.TowerLadder ? "empty: ladders are used on this side" : "empty";
                l.Add(new BattleThing
                {
                    Name = Name(p), Kind = Kind, Side = Fits(p).OfType<IPrimarySiegeWeapon>().Select(w => BattleSiege.Word(w.WeaponSide)).FirstOrDefault(), State = Word(Of(p.DeployedWeapon)) ?? empty,
                    Says = "takes " + string.Join(", ", Fits(p).Select(Of).Distinct().Select(t => Word(t) + " (" + Left(t) + " left)")), X = Math.Round(at.x, 1), Y = Math.Round(at.y, 1), Z = Math.Round(at.z, 1)
                });
            }
            return l;
        }

        private int Left(Type t) => Math.Max(0, _handler.GetDeployableWeaponCountOfPlayer(t));

        /// <summary>An engine to a place; what stood there goes. "none" only takes away. Null: done, "": it is so already, else why not.</summary>
        internal string Put(string machine, string place)
        {
            if (!Open) return "engines are placed only before the siege begins, and only when I lead the army";
            DeploymentPoint p = _points.FirstOrDefault(x => !x.IsDisabled && BattleText.Same(Name(x), place));
            if (p == null) return "there is no place for engines called \"" + place + "\"";
            if (BattleText.Same(machine, Nothing))
            {
                if (!p.IsDeployed) return "";
                p.Disband();
                Shown();
                return null;
            }
            if (BattleText.Same(Word(Of(p.DeployedWeapon)), machine)) return "";
            SiegeWeapon w = Fits(p).FirstOrDefault(x => BattleText.Same(Word(Of(x)), machine));
            if (w == null) return Name(p) + " takes only " + string.Join(", ", Fits(p).Select(x => Word(Of(x))).Distinct());
            if (Left(Of(w)) == 0)
                return "no " + Word(Of(w)) + " is left: " + string.Join(", ", _points.Where(x => Of(x.DeployedWeapon) == Of(w)).Select(Name)) + " has " + (_points.Count(x => Of(x.DeployedWeapon) == Of(w)) > 1 ? "them" : "it");
            if (p.IsDeployed) p.Disband();
            p.Deploy(w);
            Shown();
            return null;
        }

        /// <summary>
        /// The signs over the places on my screen are drawn anew, and the order menu's list of engines with them. The game does it only after a click in its own menu; until then its
        /// "auto deploy" would go by the old signs and undo what was placed here.
        /// </summary>
        private void Shown()
        {
            try
            {
                foreach (MissionBehavior b in _mission.MissionBehaviors)
                    for (Type t = b.GetType(); t != null && t != typeof(MissionBehavior); t = t.BaseType)
                        if (t.GetField("_dataSource", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)?.GetValue(b) is MissionOrderVM menu)
                        {
                            foreach (DeploymentSiegeMachineVM sign in menu.DeploymentController.DeploymentTargets) sign.RefreshWithDeployedWeapon();
                            foreach (OrderSiegeMachineVM engine in menu.DeploymentController.SiegeMachineList) engine.RefreshSiegeWeapon();
                            return;
                        }
            }
            catch (Exception e) { Diag.Swallowed("the signs over the places for engines", e); }
        }
    }
}
