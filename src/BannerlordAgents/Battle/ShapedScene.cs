using System;
using System.Collections.Generic;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// The loaded field, for the places of a drawn line and of a scatter (contract battle-shaped, section 1): whether a man can stand somewhere, whether anything solid lies between two
    /// points, and whether the enemy holds the ground. Only calls the game's own battle code makes, used only in the battle's own turn.
    /// </summary>
    internal sealed class ShapedScene : IShapedGround
    {
        /// <summary>How far below or above a height ground still counts as its floor, how near an enemy holds a place, and on how much another height (m).</summary>
        private const double Floor = 1.2, Near = 3, High = 2;

        private readonly Mission _mission;
        private readonly Dictionary<long, List<Vec3>> _foes = new Dictionary<long, List<Vec3>>();
        private Team _own;
        private bool _placing;
        private readonly Dictionary<long, List<ShapedPlace>> _ours = new Dictionary<long, List<ShapedPlace>>();
        internal Team Whose => _own;

        internal ShapedScene(Mission mission) { _mission = mission; }

        /// <summary>For whom places are looked for from now on, and where his enemies stand at this moment.</summary>
        /// <remarks>zone: false for looking a castle through, which holds for the whole battle and not only for the ground on which I may place my men.</remarks>
        internal ShapedScene For(Team own, bool zone = true)
        {
            _own = own;
            _placing = zone && _mission.Mode == MissionMode.Deployment && _mission.DeploymentPlan != null && _mission.DeploymentPlan.HasDeploymentBoundaries(own);
            _foes.Clear();
            if (_placing || !zone) return this;   // while men are still being placed nobody holds anything
            foreach (Team t in _mission.Teams)
            {
                if (t == null || !t.IsEnemyOf(own)) continue;
                foreach (Agent a in t.ActiveAgents)
                {
                    if (!a.IsHuman || a.IsRunningAway) continue;
                    Vec3 p = a.Position;
                    long key = Key(p.x, p.y);
                    if (!_foes.TryGetValue(key, out List<Vec3> l)) _foes[key] = l = new List<Vec3>();
                    l.Add(p);
                }
            }
            return this;
        }

        /// <summary>Places formations stand on already: with the enemy close to them they are still their own (battle-shaped.own-ground). null: none from now on.</summary>
        internal void Ours(IEnumerable<ShapedPlace> places)
        {
            _ours.Clear();
            if (places == null) return;
            foreach (ShapedPlace p in places)
            {
                long key = Key(p.X, p.Y);
                if (!_ours.TryGetValue(key, out List<ShapedPlace> l)) _ours[key] = l = new List<ShapedPlace>();
                l.Add(p);
            }
        }

        private static long Key(double x, double y) => ((long)Math.Floor(x / Near) << 32) ^ (uint)(int)Math.Floor(y / Near);

        public bool Stand(double x, double y, double near, out double z)
        {
            z = near;
            if (double.IsNaN(x) || double.IsNaN(y) || double.IsNaN(near)) return false;
            var p = new Vec2((float)x, (float)y);
            if (_placing && !_mission.DeploymentPlan.IsPositionInsideDeploymentBoundaries(_own, in p)) return false;
            var w = new WorldPosition(_mission.Scene, UIntPtr.Zero, new Vec3(p, (float)near), false);
            if (!_mission.IsOrderPositionAvailable(in w, _own)) return false;   // no walking ground, or off the field
            float h = w.GetNavMeshZ();
            if (!(Math.Abs(h - near) <= Floor)) return false;                   // written so that a height the game doesn't know is no ground either
            var face = PathFaceRecord.NullFaceRecord;
            _mission.Scene.GetNavMeshFaceIndex(ref face, new Vec3(p, h + 0.3f), true);
            if (!face.IsValid()) return false;                                  // ground that is shut: under a breach's rubble, over a wall that stands
            z = h;
            return true;
        }

        public bool Free(double ax, double ay, double az, double bx, double by, double bz)
            => !_mission.Scene.RayCastForClosestEntityOrTerrain(Over(ax, ay, az), Over(bx, by, bz), out float _, 0.01f, BodyFlags.CommonCollisionExcludeFlagsForMissile);

        /// <summary>
        /// Here and there the walking ground lies half a metre to a metre under the earth on which the men stand: a point meant at a man's knee or breast would lie in the earth, and nothing would be free
        /// from there. Such a point is taken as high over the earth as a man's middle.
        /// </summary>
        private Vec3 Over(double x, double y, double z)
        {
            float earth = _mission.Scene.GetTerrainHeight(new Vec2((float)x, (float)y));
            return new Vec3((float)x, (float)y, earth > z - 0.3 && earth < z + 1 ? earth + 0.8f : (float)z);
        }

        public bool Held(double x, double y, double z)
        {
            if (_placing) return !_mission.DeploymentPlan.IsPositionInsideDeploymentBoundaries(_own, new Vec2((float)x, (float)y));   // a shooting place outside my zone isn't mine yet
            if (_foes.Count == 0) return false;
            for (int u = -1; u <= 1; u++)
                for (int v = -1; v <= 1; v++)
                    if (_foes.TryGetValue(Key(x + u * Near, y + v * Near), out List<Vec3> l))
                        foreach (Vec3 f in l)
                            if ((f.x - x) * (f.x - x) + (f.y - y) * (f.y - y) <= Near * Near && Math.Abs(f.z - z) <= High) return !Mine(x, y, z);
            return false;
        }

        private bool Mine(double x, double y, double z)
        {
            if (_ours.Count == 0) return false;
            for (int u = -1; u <= 1; u++)
                for (int v = -1; v <= 1; v++)
                    if (_ours.TryGetValue(Key(x + u * Near, y + v * Near), out List<ShapedPlace> l))
                        foreach (ShapedPlace p in l) if ((p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y) < 2.25 && Math.Abs(p.Z - z) < High) return true;
            return false;
        }

        /// <summary>A place as the game keeps one, on its own floor.</summary>
        internal WorldPosition Of(ShapedPlace p)
        {
            var w = new WorldPosition(_mission.Scene, UIntPtr.Zero, new Vec3((float)p.X, (float)p.Y, (float)p.Z), false);
            w.GetNavMesh();   // looked up once here, and not by every man in every frame
            return w;
        }
    }
}
