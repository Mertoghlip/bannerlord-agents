using System;
using System.Collections.Generic;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// The loaded field for the question for spots (BattleSpots.cs), and the spots that have a name. Only calls the game's own battle code makes, used only from OnMissionTick, as the
    /// recorder's sight has done in every recorded battle.
    /// </summary>
    internal sealed class BattleSpotScene : ISpotScene
    {
        private readonly Mission _mission;
        private readonly BattleField _field;
        private readonly Func<bool> _seen;
        private readonly Dictionary<string, BattleStand> _named = new Dictionary<string, BattleStand>(StringComparer.OrdinalIgnoreCase);
        private int _last;

        /// <summary>seen: the fight has begun. Before it, where my formations stand is nothing the agent may learn, not even by asking.</summary>
        internal BattleSpotScene(Mission mission, BattleField field, Func<bool> seen) { _mission = mission; _field = field; _seen = seen; }

        private Formation By(string name)
        {
            Formation f = _field.By(name);
            if (f == null && _seen()) f = _field.TheirsBy(name);
            return f == null || f.CountOfUnits == 0 ? null : f;
        }

        // ---------------------------------------------------------------- spots with names

        internal string NextName() => "spot " + ++_last;

        /// <summary>A spot that was told with a name can be used in orders for the rest of the battle.</summary>
        internal void Keep(SpotRow r, BattleGround ground)
        {
            if (r.Name == null || r.No != null || _named.ContainsKey(r.Name) || _field.By(r.Name) != null) return;
            _named[r.Name] = new BattleStand { Kind = "place", At = Of(r.At), Dir = r.Face == null ? Vec2.Zero : new Vec2((float)r.Face[0], (float)r.Face[1]), Width = r.Width };
            ground?.Spots.Add(new BattleThing { Name = r.Name, Kind = "place", X = Math.Round(r.At[0], 1), Y = Math.Round(r.At[1], 1), Z = Math.Round(r.At[2], 1), Width = r.Width, Facing = r.Face });
        }

        /// <summary>A crossing and each of its ends are places like a spot, from the start of the battle on (battle-picture.crossing-place). Without a facing the men look along it, from near to far.</summary>
        internal void Keep(BattleCrossing c, BattleGround ground)
        {
            foreach (KeyValuePair<string, double[]> p in c.Places())
            {
                if (_named.ContainsKey(p.Key) || _field.By(p.Key) != null) continue;
                double? wide = p.Key == c.Name ? c.Width : null;
                _named[p.Key] = new BattleStand { Kind = "place", At = Of(p.Value), Dir = c.Ahead == null ? Vec2.Zero : new Vec2((float)c.Ahead[0], (float)c.Ahead[1]), Width = wide };
                ground?.Spots.Add(new BattleThing { Name = p.Key, Kind = "place", X = Math.Round(p.Value[0], 1), Y = Math.Round(p.Value[1], 1), Z = Math.Round(p.Value[2], 1), Width = wide, Facing = c.Ahead });
            }
        }

        internal BattleStand Stand(string name) => name != null && _named.TryGetValue(name.Trim(), out BattleStand s) ? s : null;

        // ---------------------------------------------------------------- the field

        internal WorldPosition Of(double[] p) => new WorldPosition(_mission.Scene, UIntPtr.Zero, V(p), false);
        private static Vec3 V(double[] p) => new Vec3((float)p[0], (float)p[1], (float)p[2]);
        private static double[] P(Vec3 v) => new double[] { v.x, v.y, v.z };

        /// <summary>The bare ground at a point of the field; null off it, where the engine isn't asked.</summary>
        internal double[] OnGround(double x, double y)
        {
            var p = new Vec2((float)x, (float)y);
            return _mission.IsPositionInsideBoundaries(p) ? new[] { x, y, _mission.Scene.GetTerrainHeight(p) } : null;
        }

        /// <summary>A map's file and the loaded field can differ by some centimetres; another floor is another place.</summary>
        private const float SameFloor = 1.5f;

        public double[] Ground(double[] p)
        {
            WorldPosition w = Of(p);
            if (!_mission.IsPositionInsideBoundaries(w.AsVec2) || !_mission.IsOrderPositionAvailable(in w, _field.Own)) return null;
            Vec3 g = w.GetGroundVec3();
            return !(Math.Abs(g.z - (float)p[2]) <= SameFloor) ? null : P(g);   // written so that a height the game doesn't know (NaN) is no place either
        }

        public bool Reach(string formation, double[] to)
        {
            Formation f = _field.By(formation);
            if (f == null || f.CountOfUnits == 0) return false;
            _way.Restart();
            bool there = _mission.Scene.DoesPathExistBetweenPositions(Of(to), f.CachedMedianPosition);
            Count();
            return there;
        }

        public double Way(string formation, double[] to)
        {
            Formation f = _field.By(formation);
            if (f == null || f.CountOfUnits == 0) return -1;
            WorldPosition from = f.CachedMedianPosition, there = Of(to);
            _way.Restart();
            bool found = _mission.Scene.GetPathDistanceBetweenPositions(ref from, ref there, 0.1f, out float metres);
            Count();
            return found && metres >= 0f && !float.IsInfinity(metres) ? metres : -1;
        }

        // a search for a way is one call that can't be spread over frames: how long the longest took is told with the question
        private readonly System.Diagnostics.Stopwatch _way = new System.Diagnostics.Stopwatch();
        private int _ways;
        private double _waysMs, _longest;
        private void Count() { double ms = _way.Elapsed.TotalMilliseconds; _ways++; _waysMs += ms; _longest = Math.Max(_longest, ms); }

        /// <summary>The searches for a way since the last time this was asked, in words.</summary>
        internal string TakeWays()
        {
            string s = _ways + " searches for a way took " + _waysMs.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " ms, the longest " + _longest.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " ms";
            _ways = 0; _waysMs = _longest = 0;
            return s;
        }

        public List<SpotMan> Men(string formation, int most)
        {
            Formation f = By(formation);
            if (f == null) return null;
            var all = new List<Agent>();
            f.ApplyActionOnEachUnit(a => { if (a.IsActive() && !a.IsRunningAway) all.Add(a); });
            var men = new List<SpotMan>();
            int n = Math.Min(most, all.Count);
            for (int i = 0; i < n; i++)
            {
                Agent a = all[(int)((i + 0.5) * all.Count / n)];
                Vec3 feet = a.Position, eyes = a.GetEyeGlobalPosition();
                men.Add(new SpotMan { Feet = P(feet), Eyes = P(eyes), Breast = P(new Vec3(eyes.x, eyes.y, feet.z + (eyes.z - feet.z) * (float)SpotCheck.Breast)) });
            }
            return men;
        }

        /// <summary>The mean range of those who have a bow or crossbow and something left to shoot, as the game's own battle AI reads it; 60 men at most are asked.</summary>
        public double Range(string formation)
        {
            Formation f = By(formation);
            if (f == null) return 0;
            double sum = 0; int n = 0;
            f.ApplyActionOnEachUnit(a =>
            {
                if (n >= 60) return;
                BattleField.Kit k = BattleField.Has(a);
                if (!k.Bow || k.Arrows <= 0) return;
                sum += a.MissileRangeAdjusted; n++;
            });
            return n == 0 ? 0 : Math.Round(sum / n);
        }

        /// <summary>How high the eyes of its men stand, on foot or in the saddle; 0 when it can't be told.</summary>
        internal double Eyes(string formation)
        {
            Formation f = formation == null ? null : _field.By(formation);
            if (f == null) return 0;
            List<SpotMan> men = Men(formation, 5);
            if (men == null || men.Count == 0) return 0;
            men.Sort((a, b) => (a.Eyes[2] - a.Feet[2]).CompareTo(b.Eyes[2] - b.Feet[2]));
            double eye = men[men.Count / 2].Eyes[2] - men[men.Count / 2].Feet[2];
            return eye > 0.6 && eye < 5 ? eye : 0;
        }

        /// <summary>What the battle room needs to know of a formation that shall stand somewhere; null when there is none of that name.</summary>
        internal BattleSpotMen Whom(string formation)
        {
            Formation f = _field.By(formation);
            if (f == null || f.CountOfUnits == 0) return null;
            Vec3 at = f.CachedMedianPosition.GetGroundVec3();
            return new BattleSpotMen
            {
                Men = f.CountOfUnits, File = Math.Round(f.UnitDiameter + f.Interval, 2), Rank = Math.Round(f.UnitDiameter + f.Distance, 2), Range = Range(formation), Eye = Math.Round(Eyes(formation), 2),
                Pace = Math.Round(0.8 * f.QuerySystem.MovementSpeedMaximum, 2), Width = Math.Round(f.Width, 1), At = P(at)
            };
        }

        /// <summary>
        /// The call is the recorder's; the bodies it passes over are those an arrow passes over, by the game's own list for missiles (RangedSiegeWeapon.CanShootAtAgent). The game
        /// gives this call each of these flags itself: that list is the one of SpawnedItemEntity and the two kinds of barrier, which the usual sight passes over as well.
        /// </summary>
        public bool Free(double[] from, double[] to) => !_mission.Scene.RayCastForClosestEntityOrTerrain(V(from), V(to), out float _, 0.01f, BodyFlags.CommonCollisionExcludeFlagsForMissile);

        /// <summary>The same line for my eyes: how far it gets, by share of its length; 1 when nothing cuts it.</summary>
        internal double Gets(double[] from, double[] to)
        {
            Vec3 a = V(from), b = V(to);
            float all = a.Distance(b);
            return !_mission.Scene.RayCastForClosestEntityOrTerrain(a, b, out float far, 0.01f, BodyFlags.CommonCollisionExcludeFlagsForMissile) || float.IsNaN(far) || all < 0.1f ? 1 : Math.Max(0, Math.Min(0.999, far / all));
        }

        /// <summary>Ground, water and whether men can walk, with the survey's own calls (BattleGroundSurvey.Point). On a bridge the bridge counts, and no water.</summary>
        public double[] Look(double x, double y)
        {
            var p = new Vec2((float)x, (float)y);
            if (!_mission.IsPositionInsideBoundaries(p)) return null;
            Scene scene = _mission.Scene;
            float h = scene.GetTerrainHeight(p), top = h, hh = h;
            if (scene.GetHeightAtPoint(p, BodyFlags.CommonCollisionExcludeFlagsForCombat, ref hh) && hh > top) top = hh;
            float level = scene.GetWaterLevelAtPosition(p, true, true);
            double deep = level > h + 0.2f && level < h + 50f ? level - h : 0;
            if (top - h > 0.5f && (deep > 0 || !Walked(x, y, h)) && Walked(x, y, top)) return new[] { top, 0.0, 1.0 };
            return new[] { h, deep, Walked(x, y, h) ? 1.0 : 0.0 };
        }

        private bool Walked(double x, double y, float z)
        {
            var rec = PathFaceRecord.NullFaceRecord;
            _mission.Scene.GetNavMeshFaceIndex(ref rec, new Vec3((float)x, (float)y, z + 0.5f), false);
            return rec.IsValid();
        }
    }
}
