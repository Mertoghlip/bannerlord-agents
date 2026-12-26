using System;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents.Battle
{
    /// <summary>What an engine shall aim at. Made whole and never changed: the aiming step reads it beside the game's thread.</summary>
    internal sealed class BattleAim
    {
        public Formation Men;
        public ITargetable Thing;
        public Vec3? Spot;
        /// <summary>Of a place it shall shoot at: whether anybody is there. Null for everything else.</summary>
        public BattleSpotWait Wait;
        public bool Hold;
        /// <summary>It names something to aim at; else it only holds its fire.</summary>
        internal bool Aims => Men != null || Thing != null || Spot.HasValue;
        /// <summary>In words, as the agent named it.</summary>
        public string Said;

        /// <summary>The same order: the same target or, within a pace, the same place, shooting or not.</summary>
        internal bool Same(BattleAim o) => o != null && Hold == o.Hold && ReferenceEquals(Men, o.Men) && ReferenceEquals(Thing, o.Thing) && Spot.HasValue == o.Spot.HasValue && (!Spot.HasValue || Spot.Value.Distance(o.Spot.Value) < 1f);
    }

    /// <summary>
    /// The aiming of a catapult, trebuchet or ballista that got an order from the enemy's agent, or on my side from my lieutenant. Without an order it is the game's own. With one it aims at the middle of a formation, at a gate or an
    /// engine, or at a point, at about the game's own pace, under the game's own rules of what can be hit. At a point it shoots only while somebody of theirs is near it. After a while without a possible shot it goes back to the game's choice,
    /// and the agent is told. The game asks it only while one of its own men works the engine: one that I work myself is mine.
    /// </summary>
    internal sealed class BattleEngineAi : RangedSiegeWeaponAi
    {
        /// <summary>Seconds without a possible shot after which an order is given up.</summary>
        private const float GiveUp = 10f;

        private volatile BattleAim _aim;
        private volatile string _why = "", _gaveUp;
        private Vec3 _spot;
        private bool _can;
        private float _look, _idle, _steady, _last = -1f, _without;

        internal BattleEngineAi(RangedSiegeWeapon w) : base(w) { InitializeThreatSeeker(); }

        internal BattleAim Aim => _aim;
        /// <summary>
        /// Shots at what it was told, since the last order: one is counted when the engine leaves its rest after it was asked to shoot. The game's own count of the stones left falls
        /// earlier or later, when a man picks one up or loads it.
        /// </summary>
        internal int Shots => _shots;
        private volatile int _shots;
        private bool _asked;
        /// <summary>"" while it can shoot at what it was told, else what stands in the way.</summary>
        internal string Why => _why;
        /// <summary>Told once: why an order was given up.</summary>
        internal string TakeGaveUp() { string g = _gaveUp; _gaveUp = null; return g; }
        internal void Order(BattleAim aim) { _shots = 0; _asked = false; _why = ""; _without = 0; _look = 0; _aim = aim; }

        protected override void UpdateAim(RangedSiegeWeapon w, float dt)
        {
            BattleAim a = _aim;
            if (a == null) { base.UpdateAim(w, dt); return; }
            try
            {
                float now = Mission.Current.CurrentTime;
                if (dt <= 0f || now == _last) return;   // time stands still, or a second formation works the same engine
                _last = now;
                Work(w, a, now, dt);
            }
            catch (Exception e) { _aim = null; _gaveUp = a.Said + ": " + e.Message; }
        }

        private void Work(RangedSiegeWeapon w, BattleAim a, float now, float dt)
        {
            if (_asked && w.State != RangedSiegeWeapon.WeaponState.Idle) { _asked = false; _shots++; }
            if (w.State != RangedSiegeWeapon.WeaponState.Idle || w.UserCountNotInStruckAction == 0) { _idle = _steady = 0f; return; }
            _idle += dt;
            if (now >= _look) { _look = now + 0.5f; _can = Look(w, a); }
            if (!_can)
            {
                _steady = 0f;
                _without += dt;
                if (_without > GiveUp && a.Aims) { _aim = null; _gaveUp = a.Said + ": " + _why; FindNextTarget(); }
                return;
            }
            _without = 0;
            _steady = w.AimAtTarget(_spot) ? _steady + dt : 0f;
            if (!a.Hold && a.Wait?.Waits != true && _idle > (w is Ballista ? 1.2f : 2.5f) && _steady > 0.2f) { w.AiRequestsShoot(); _asked = true; }
        }

        private bool Look(RangedSiegeWeapon w, BattleAim a)
        {
            bool free = true;
            if (a.Men != null)
            {
                if (a.Men.CountOfUnits == 0) { _why = "it is gone"; return false; }
                Agent man = a.Men.GetMedianAgent(false, false, a.Men.CachedAveragePosition);
                if (man == null || !man.IsActive()) { _why = "nobody of it could be aimed at"; return false; }
                _spot = man.CollisionCapsuleCenter;
                Vec2 v = a.Men.CachedCurrentVelocity;
                _spot += w.GetEstimatedTargetMovementVector(_spot, new Vec3(v.x, v.y, 0f));
                free = w.CanShootAtAgent(man);
            }
            else if (a.Thing != null)
            {
                if (a.Thing is UsableMachine m && (m.IsDestroyed || m.IsDeactivated)) { _why = "it is destroyed or out of use"; return false; }
                var t = new Threat { TargetableObject = a.Thing };
                _spot = w.GetEstimatedTargetGlobalPoint(t);
                free = w.CanShootAtThreat(t);
            }
            else if (a.Spot.HasValue) _spot = a.Spot.Value;
            else { _why = "it holds its fire"; return false; }
            if (w.GetTargetReleaseAngle(_spot) > (float)Math.PI / 2f) { _why = "it is out of range"; return false; }
            if (!free) { _why = "something stands in the way"; return false; }
            if (!w.CanShootAtPoint(_spot)) { _why = "it lies outside its arc, or its own men or machines are in the way"; return false; }
            _why = "";
            return true;
        }
    }
}
