using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Objects.Usables;
using TaleWorlds.MountAndBlade.Source.Missions.Handlers.Logic;
using Shape = TaleWorlds.MountAndBlade.ArrangementOrder.ArrangementOrderEnum;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// Men near a stone pile throw while attackers stand under it, and archers without arrows fill up at a barrel near them (contract battle-shaped, section 8). By itself and without an
    /// order, for every formation that stands at its place: mine, my lieutenant's, and the enemy's while its agent leads. What the game's AI leads is left to the game.
    ///
    /// For stones a formation is put to the pile the way the game puts one to an engine whose AI is off; the pile then picks the men and lets them go. A barrel calls nobody and has no such
    /// way: there one man is sent as the game sends one to a quiver on the ground, and he stays in his formation. Whatever becomes of him, he is let go of after half a minute at the latest.
    /// Used only in the battle's own turn. An error ends stones and barrels for this battle, and nothing else.
    /// </summary>
    internal sealed class BattleSupplies : MissionLogic
    {
        /// <summary>What a frame may take (ms). A single question about a way on foot isn't cut short, so one a frame is asked even beyond it.</summary>
        private const double FrameMost = 0.2;
        /// <summary>Each pile and each formation is looked at so often (s of battle), and how long a look that needs several frames may go on.</summary>
        private const float Every = 1f, LookMost = 2f;
        /// <summary>After so long he comes back whether he has arrows or not (battle-shaped.barrels-longest), and for so long nobody of his formation tries the same barrel, or pile, again (battle-shaped.barrels-again; s).</summary>
        private const float AwayMost = 30f, Pause = 20f;
        /// <summary>Where the enemy stands is read anew so often (s), and a formation at whose pile nobody ever arrives is taken off after so long.</summary>
        private const float FoesEvery = 0.5f, ComeMost = 10f;
        /// <summary>From where a man found no way to a barrel, nobody who stands so near to that point asks again for a while (m, and on how much another height).</summary>
        private const float Beside = 3f, High = 1f;

        private const string What = "stones and arrow barrels", Owner = "BannerlordAgents.battle.supplies";

        /// <summary>What a formation was told last, as far as it shows whether a new order has come. The game gives the same march anew by itself, for instance when I choose a captain.</summary>
        private struct Told
        {
            private MovementOrder.MovementOrderEnum _move;
            private Shape _shape;
            private Vec2 _at;
            internal static Told Of(Formation f)
            {
                MovementOrder.MovementOrderEnum m = f.GetReadonlyMovementOrderReference().OrderEnum;
                return new Told { _move = m, _shape = f.ArrangementOrder.OrderEnum, _at = m == MovementOrder.MovementOrderEnum.Move ? f.OrderPosition : Vec2.Zero };
            }
            internal bool Same(Formation f) { Told o = Of(f); return _move == o._move && _shape == o._shape && _at.Distance(o._at) <= 0.5f; }
        }

        private sealed class Pile
        {
            internal StonePile It;
            internal Vec3 At;
            /// <summary>The areas under it, one for each place to throw from; two places can share one.</summary>
            internal readonly List<VolumeBox> Below = new List<VolumeBox>();
            /// <summary>The formation we have put to it; null while it is nobody's, or an order's.</summary>
            internal Formation By;
            internal Told Under;
            internal float Since;
            internal bool Came;
            internal int Quiet, Left;
            internal readonly Dictionary<Formation, float> Not = new Dictionary<Formation, float>(ShapedDoors.Same.One);
        }

        private sealed class Barrel
        {
            internal ArrowBarrel It;
            internal Vec3 At;
            /// <summary>The spots beside it where a man can stand and reach into it, and the same as the game keeps places; null until somebody asks.</summary>
            internal List<double[]> Spots;
            internal WorldPosition[] Ground;
            /// <summary>From where there was no way to it, and until when that counts.</summary>
            internal readonly List<KeyValuePair<float, Vec3>> NoWay = new List<KeyValuePair<float, Vec3>>();
            internal readonly Dictionary<Formation, float> Not = new Dictionary<Formation, float>(ShapedDoors.Same.One);
        }

        /// <summary>One man on his way to a barrel, or at it.</summary>
        private sealed class Trip
        {
            internal Agent Man;
            internal Formation F;
            internal Barrel Of;
            internal StandingPoint At;
            internal double[] Spot;
            internal Told Under;
            internal float Till, Look;
        }

        /// <summary>A formation's quivers being looked through, a part of its men in each frame.</summary>
        private sealed class Quivers
        {
            internal Formation F;
            internal Agent[] Men;
            internal SupplyMan[] Rows;
            internal int Next;
            internal bool Any;
            internal float Since;
            internal List<Barrel> Barrels;
            internal List<SupplyBarrel> Places;
            internal List<ShapedSupply.Pair> Pairs;
            /// <summary>For a man and a barrel, by their numbers: the way on foot and to which spot; and how many spots he has asked for already.</summary>
            internal readonly Dictionary<int, KeyValuePair<double, int>> Ways = new Dictionary<int, KeyValuePair<double, int>>();
            internal readonly Dictionary<int, int> Tried = new Dictionary<int, int>();
        }

        private readonly List<Pile> _piles = new List<Pile>();
        private readonly List<Barrel> _barrels = new List<Barrel>();
        private readonly List<Trip> _trips = new List<Trip>();
        private readonly Queue<object> _todo = new Queue<object>();
        /// <summary>Formations I have put to a machine myself, by the order menu: such a pile is that order's, and the formation is left alone.</summary>
        private readonly Dictionary<Formation, KeyValuePair<UsableMachine, Told>> _byHand = new Dictionary<Formation, KeyValuePair<UsableMachine, Told>>(ShapedDoors.Same.One);
        private readonly Dictionary<Team, KeyValuePair<float, SupplyFoes>> _foes = new Dictionary<Team, KeyValuePair<float, SupplyFoes>>();
        private readonly Dictionary<BattleSideEnum, bool> _served = new Dictionary<BattleSideEnum, bool>();
        private readonly Stopwatch _clock = new Stopwatch();
        private Quivers _look;
        private ShapedScene _ground;
        private AmmoSupplyLogic _supply;
        private BattleAgent _agent;
        private BattleMine _lieutenant;
        private BattleShaped _lines;
        private OrderController _orders;
        private bool _begun, _over, _open;
        private int _asked;
        private float _again;

        // for the line at the battle's end
        private readonly HashSet<int> _threw = new HashSet<int>();
        private int _calls, _stones, _sent, _filled, _empty, _frames;
        private float _firstStones, _firstArrows;
        private double _ms, _worst;

        /// <summary>This battle's; null when there is none.</summary>
        internal static BattleSupplies Now { get; private set; }
        /// <summary>An error has ended stones and barrels for this battle.</summary>
        internal bool Off { get; private set; }
        /// <summary>Who is at a barrel or on his way, and which.</summary>
        internal IList<KeyValuePair<Agent, ArrowBarrel>> Away => _trips.Select(t => new KeyValuePair<Agent, ArrowBarrel>(t.Man, t.Of.It)).ToList();
        /// <summary>The formations put to a pile by this, not by an order.</summary>
        internal IList<KeyValuePair<Formation, StonePile>> Throwing => _piles.Where(p => p.By != null).Select(p => new KeyValuePair<Formation, StonePile>(p.By, p.It)).ToList();
        /// <summary>For checks alone: called at the start of each look; what it throws is an error of ours.</summary>
        internal Action Trouble;

        internal static void Attach(Mission mission)
        {
            _bare = null;
            Now = null;
            if (mission == null || mission.GetMissionBehavior<MissionCombatantsLogic>() == null) return;
            if (!BattleOptions.Load().Supplies || !Install()) return;
            var ours = new BattleSupplies();
            mission.AddMissionBehavior(ours);
            Now = ours;
        }

        // ---------------------------------------------------------------- what is taken hold of in the game

        /// <summary>null while it wasn't tried, "" when all of it is found, else why not.</summary>
        internal static string Fault { get; private set; }

        /// <summary>A barrel that wasn't to be seen when the battle was loaded never serves anybody, and never lets go of whoever uses it.</summary>
        private static AccessTools.FieldRef<AmmoBarrelBase, bool> _shown;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Install()
        {
            if (Fault != null) return Fault == "";
            try
            {
                _shown = AccessTools.FieldRefAccess<AmmoBarrelBase, bool>("_isVisible") ?? throw new MissingFieldException("the game's arrow barrel is another than I know");
                MethodInfo shield = AccessTools.Method(typeof(ArrangementOrder), nameof(ArrangementOrder.GetShieldDirectionOfUnit)) ?? throw new MissingMethodException("the game no longer asks how a man in the ranks holds his shield");
                new Harmony(Owner).Patch(shield, postfix: new HarmonyMethod(typeof(BattleSupplies).GetMethod(nameof(ShieldPostfix), BindingFlags.Static | BindingFlags.NonPublic)));
                Fault = "";
            }
            catch (Exception e)
            {
                Fault = e.Message;
                Diag.Error(What + ": reaching into the game", e, true);
            }
            return Fault == "";
        }

        // who is on his way to a barrel or at it; other threads read it, so it is never changed once it is here
        private static volatile HashSet<Agent> _bare;

        /// <summary>
        /// The game tells a man in a shield wall to hold his shield up, and nobody can fill his quivers with it up: the barrel sends him away at once. Whoever is detached from his formation
        /// is told to hold none; the same goes for ours, who stays in it.
        /// </summary>
        private static void ShieldPostfix(Agent __1, ref Agent.UsageDirection __result)
        {
            HashSet<Agent> away = _bare;
            if (away != null && away.Contains(__1)) __result = Agent.UsageDirection.None;
        }

        private void Bare() => _bare = _trips.Count == 0 ? null : new HashSet<Agent>(_trips.Select(t => t.Man));

        // ---------------------------------------------------------------- the battle's frames

        public override void OnMissionTick(float dt)
        {
            if (_over) return;
            try
            {
                if (!_begun && !Begin()) return;
                if (Mission.MissionEnded) { _trips.Clear(); _look = null; Bare(); return; }   // the game itself has let go of everybody then
                if (!Mission.IsDeploymentFinished || Mission.Mode == MissionMode.Deployment) return;
                _clock.Restart();
                float now = Mission.CurrentTime;
                Under(now);
                Work(now);
                double ms = _clock.Elapsed.TotalMilliseconds;
                _ms += ms; _frames++; _worst = Math.Max(_worst, ms);
            }
            catch (Exception e) { Fail("a frame of the battle", e); }
        }

        private bool Begin()
        {
            if (Mission.PlayerTeam == null || Mission.Scene == null) return false;
            _begun = true;
            foreach (StonePile s in Mission.ActiveMissionObjects.FindAllWithType<StonePile>())
            {
                var p = new Pile { It = s, At = s.GameEntity.GlobalPosition, Left = s.AmmoCount };
                // the same areas as the pile itself goes by, found the same way
                MBList<VolumeBox> boxes = s.GameEntity.CollectScriptComponentsIncludingChildrenRecursive<VolumeBox>();
                foreach (StandingPointWithVolumeBox t in s.StandingPoints.OfType<StandingPointWithVolumeBox>().Where(q => q.GameEntity.HasTag("throwing")))
                    if (boxes.FirstOrDefault(b => b.GameEntity.HasTag(t.VolumeBoxTag)) is VolumeBox box && !p.Below.Contains(box)) p.Below.Add(box);
                if (p.Below.Count > 0) _piles.Add(p);
            }
            foreach (ArrowBarrel b in Mission.ActiveMissionObjects.FindAllWithType<ArrowBarrel>()) _barrels.Add(new Barrel { It = b, At = b.GameEntity.GlobalPosition });
            if (Mission.IsNavalBattle) { Gone(); return false; }
            _ground = new ShapedScene(Mission);
            _supply = Mission.GetMissionBehavior<AmmoSupplyLogic>();
            _agent = Mission.GetMissionBehavior<BattleAgent>();
            _lieutenant = Mission.GetMissionBehavior<BattleMine>();
            _lines = BattleShaped.Now;   // null when it is switched off; when it ends in an error it tells nothing more, and nothing here waits for it
            if (_lines != null) _lines.Relaid += Relaid;
            _orders = Mission.PlayerTeam.PlayerOrderController;
            if (_orders != null) _orders.OnOrderIssued += Heard;
            return true;
        }

        /// <summary>One pile or one formation at a time: each comes round once a second, and whoever needs more than one frame goes on in the next.</summary>
        private void Work(float now)
        {
            _asked = 0;
            if (_look != null) { Look(now); return; }
            if (_todo.Count == 0)
            {
                if (now < _again) return;
                _again = now + Every;
                Trouble?.Invoke();
                foreach (Pile p in _piles) _todo.Enqueue(p);
                if (_barrels.Count > 0)
                    foreach (Team t in Mission.Teams)
                        if (t != null && !(_served.TryGetValue(t.Side, out bool served) && served)) foreach (Formation f in t.FormationsIncludingSpecialAndEmpty) if (Stands(f)) _todo.Enqueue(f);
                return;
            }
            object next = _todo.Dequeue();
            if (next is Pile pile) Stones(pile, now);
            else Begin((Formation)next, now);
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            if (_begun && !_over && _piles.Count + _barrels.Count > 0) Tell();
            Gone();
            if (Now == this) Now = null;
        }

        private void Tell()
        {
            try
            {
                Log.Line(What + ": " + _piles.Count + " stone piles and " + _barrels.Count + " arrow barrels here; "
                    + (_calls == 0 ? "nobody was sent to a pile" : "sent to a pile " + _calls + " times, first after " + N(_firstStones) + " s, " + _threw.Count + " men threw " + _stones + " stones") + "; "
                    + (_sent == 0 ? "nobody was sent to a barrel" : _sent + " sent to a barrel, first after " + N(_firstArrows) + " s, " + _filled + " filled their quivers and " + _empty + " came back without") + "; "
                    + (_ms / Math.Max(1, _frames)).ToString("0.000", CultureInfo.InvariantCulture) + " ms a frame, " + _worst.ToString("0.00", CultureInfo.InvariantCulture) + " at most, over " + _frames + " frames");
            }
            catch (Exception e) { Diag.Swallowed(What + ": the battle's end", e); }
        }

        private static string N(float v) => v.ToString("0", CultureInfo.InvariantCulture);

        private void Gone()
        {
            _over = true;
            _look = null;
            _bare = null;
            _todo.Clear();
            if (_orders != null) _orders.OnOrderIssued -= Heard;
            if (_lines != null) _lines.Relaid -= Relaid;
            _orders = null;
            _lines = null;
        }

        /// <summary>Stones and barrels are over for this battle: everybody under way comes back, and nothing else is touched.</summary>
        private void Fail(string what, Exception e)
        {
            if (_over) return;
            Off = true;
            try { Diag.Error(What + ": " + what, e); } catch { }
            try { Gone(); } catch (Exception x) { Diag.Swallowed(What + ": letting go", x); }
            foreach (Trip t in _trips.ToList()) try { Release(t); } catch (Exception x) { Diag.Swallowed(What + ": calling a man back", x); }
            _trips.Clear();
            foreach (Pile p in _piles) try { Leave(p); } catch (Exception x) { Diag.Swallowed(What + ": calling men back from a pile", x); }
            Tell();
            Ui.Say("Men no longer go for stones and arrows by themselves in this battle, after an error (" + what + "). Everything else goes on as before.", Colors.Yellow);
        }

        // ---------------------------------------------------------------- whose formations, and how they stand

        /// <summary>One that stands at its place: its order is to go somewhere or to stop, and it isn't an order to work at something (battle-shaped.stones-who).</summary>
        private bool Stands(Formation f)
        {
            if (f == null || f.CountOfUnits == 0 || f.IsAIControlled) return false;
            MovementOrder.MovementOrderEnum o = f.GetReadonlyMovementOrderReference().OrderEnum;
            if (o != MovementOrder.MovementOrderEnum.Move && o != MovementOrder.MovementOrderEnum.Stop) return false;
            return (f.Team == Mission.PlayerTeam || _agent?.Has(f) == true) && WorksAt(f) == null;
        }

        /// <summary>What its order is to work at, whoever gave it; null: nothing.</summary>
        private UsableMachine WorksAt(Formation f)
        {
            if (f.Team != Mission.PlayerTeam) return _agent?.WorksAt(f);
            if (_byHand.TryGetValue(f, out KeyValuePair<UsableMachine, Told> m))
            {
                if (m.Key.IsUsedByFormation(f) && m.Value.Same(f)) return m.Key;
                _byHand.Remove(f);
            }
            return _lieutenant?.WorksAt(f);
        }

        /// <summary>The order menu sends men to a machine, or takes them off it, by the same click.</summary>
        private void Heard(OrderType type, MBReadOnlyList<Formation> formations, OrderController controller, params object[] p)
        {
            if (_over || type != OrderType.Use || formations == null || p == null || p.Length == 0 || !(p[0] is UsableMachine m)) return;
            try
            {
                foreach (Formation f in formations)
                    if (m.IsUsedByFormation(f)) _byHand[f] = new KeyValuePair<UsableMachine, Told>(m, Told.Of(f));
                    else _byHand.Remove(f);
            }
            catch (Exception e) { Fail("an order to use something", e); }
        }

        /// <summary>A drawn line was laid anew for the men who are left: that is no new order.</summary>
        private void Relaid(Formation f)
        {
            foreach (Trip t in _trips) if (t.F == f) t.Under = Told.Of(f);
            foreach (Pile p in _piles) if (p.By == f) p.Under = Told.Of(f);
            if (_byHand.TryGetValue(f, out KeyValuePair<UsableMachine, Told> m)) _byHand[f] = new KeyValuePair<UsableMachine, Told>(m.Key, Told.Of(f));
        }

        /// <summary>A man who can be sent somewhere: in the ranks, on foot, not at anything or on his way to it, not running away, and not I myself.</summary>
        private static bool Free(Agent a) => !a.IsPlayerUnit && a.MountAgent == null && !a.IsItemUseDisabled && a.CanBeAssignedForScriptedMovement();

        private static bool Paused(Dictionary<Formation, float> not, Formation f, float now) => not.TryGetValue(f, out float till) && now < till;

        private bool FoeNear(Team own, Vec3 p, float now)
        {
            if (!_foes.TryGetValue(own, out KeyValuePair<float, SupplyFoes> k) || now - k.Key >= FoesEvery)
            {
                var l = new SupplyFoes(ShapedSupply.EnemyNear);
                foreach (Team t in Mission.Teams)
                    if (t != null && t.IsEnemyOf(own)) foreach (Agent a in t.ActiveAgents) if (a.IsHuman && !a.IsRunningAway) { Vec3 q = a.Position; l.Add(q.x, q.y, q.z); }
                _foes[own] = k = new KeyValuePair<float, SupplyFoes>(now, l);
            }
            return k.Value.Near(p.x, p.y, p.z);
        }

        // ---------------------------------------------------------------- stones

        /// <summary>
        /// The pile's own call reaches only formations under the game's AI. For the others we do what it does: the nearest one is put to it, and it picks the men. It also lets them go when
        /// nobody is below any more or the stones are gone, but a formation without AI it can't take off itself: that is ours again.
        /// </summary>
        private void Stones(Pile p, float now)
        {
            StonePile s = p.It;
            bool busy = false;
            foreach (StandingPoint t in s.StandingPoints)
            {
                Agent a = t.UserAgent ?? t.MovingAgent;
                if (a == null) continue;
                busy = true;
                if (p.By != null && a.Formation == p.By) { p.Came = true; _threw.Add(a.Index); }
            }
            if (p.By != null) _stones += Math.Max(0, p.Left - s.AmmoCount);
            p.Left = s.AmmoCount;
            bool works = !s.IsDisabled && !s.IsDeactivated && s.GameEntity.IsVisibleIncludeParents(), below = works && p.Below.Any(b => b.HasAgentsInAttackerSide());
            if (p.By != null) Watch(p, below, busy, now);
            // whoever else is put to it is there by an order, or the pile has called him itself
            if (p.By != null || !below || busy || s.AmmoCount <= 0 || s.UserFormations.Count > 0 || Mission.IsMissionEnding || s.IsDisabledForBattleSideAI(s.Side)) return;
            var who = new List<Formation>();
            var men = new List<IList<SupplyMan>>();
            foreach (Team t in Mission.Teams)
            {
                if (t == null || t.Side != s.Side) continue;
                foreach (Formation f in t.FormationsIncludingEmpty)   // the same ones as the pile itself looks at
                {
                    if (!(f.IsAIControlled && f.CountOfUnits > 0) && !Stands(f) || Paused(p.Not, f, now)) continue;
                    who.Add(f);
                    men.Add(Men(f, p.At, s.MaxUserCount));
                }
            }
            int i = ShapedSupply.Stones(men, p.At.x, p.At.y, p.At.z, s.MaxUserCount);
            if (i < 0 || who[i].IsAIControlled) return;   // that one the pile calls itself, within a second
            p.By = who[i];
            p.Under = Told.Of(p.By);
            p.Since = now;
            p.Came = false;
            p.Quiet = 0;
            if (_calls++ == 0) _firstStones = now;
            p.By.StartUsingMachine(s, true);
        }

        /// <summary>
        /// The men of a formation who can be sent: all near the pile, and of the others only as many as it takes to know that there are enough. Of a formation that is told where to go by us or by
        /// me, a man's own place counts, too: the pile itself doesn't ask for that of those under the game's AI.
        /// </summary>
        private static List<SupplyMan> Men(Formation f, Vec3 at, int enough)
        {
            var l = new List<SupplyMan>();
            f.ApplyActionOnEachUnit(a =>
            {
                Vec3 p = a.Position;
                if (l.Count >= enough && p.Distance(at) > ShapedSupply.StonesNear || !Free(a)) return;
                l.Add(new SupplyMan { X = p.x, Y = p.y, Z = p.z, Leaves = !f.IsAIControlled && !(f.GetOrderPositionOfUnit(a).AsVec2.Distance(at.AsVec2) <= ShapedSupply.StonesNear) });
            });
            return l;
        }

        /// <summary>A formation we have put to a pile: does it stay there?</summary>
        private void Watch(Pile p, bool below, bool busy, float now)
        {
            Formation f = p.By;
            if (!p.It.IsUsedByFormation(f)) { p.By = null; p.Not[f] = now + Pause; return; }   // an enemy came close to the pile, or somebody took it off
            if (WorksAt(f) == p.It) { p.By = null; return; }                                    // by now it is there by an order, and stays
            p.Quiet = below ? 0 : p.Quiet + 1;
            bool never = !p.Came && now - p.Since > ComeMost;
            if (never) p.Not[f] = now + Pause;
            // nobody below: the pile lets its men go within a second, and only then the formation leaves, so that nobody goes away with a stone in his hands
            if (!Stands(f) || never || p.It.UserFormations.Count > 1 || p.Quiet > 0 && (!busy || p.Quiet > 1) || p.It.AmmoCount <= 0 && !busy
                || !p.Under.Same(f) && f.OrderPosition.Distance(p.At.AsVec2) > ShapedSupply.StonesNear) Leave(p);
            else p.Under = Told.Of(f);
        }

        private static void Leave(Pile p)
        {
            Formation f = p.By;
            p.By = null;
            if (f != null && p.It.IsUsedByFormation(f)) f.StopUsingMachine(p.It, true);
        }

        // ---------------------------------------------------------------- arrows: who sets out

        private static bool Usable(Barrel b) => !b.It.IsDisabled && !b.It.IsDeactivated && _shown(b.It) && b.It.GameEntity.IsVisibleIncludeParents();

        private static bool Open(StandingPoint s) => !s.HasUser && !s.HasAIMovingTo && !s.IsDeactivated && !s.IsDisabled;

        private void Begin(Formation f, float now)
        {
            if (!Stands(f)) return;
            var l = new Quivers { F = f, Since = now, Barrels = _barrels.Where(b => b.Spots?.Count != 0 && !Paused(b.Not, f, now) && Usable(b) && b.It.StandingPoints.Any(Open)).ToList() };
            if (l.Barrels.Count == 0) return;
            var men = new List<Agent>(f.CountOfUnits);
            f.ApplyActionOnEachUnit(men.Add);
            l.Men = men.ToArray();
            l.Rows = new SupplyMan[l.Men.Length];
            _look = l;
            Look(now);
        }

        private void Look(float now)
        {
            Quivers l = _look;
            if (!Stands(l.F)) { _look = null; return; }
            for (int first = l.Next; l.Next < l.Men.Length; l.Next++)
            {
                int done = l.Next - first;   // some in every frame, however much else there was to do in it
                if (done > 0 && done % 16 == 0 && _clock.Elapsed.TotalMilliseconds > FrameMost) return;
                l.Rows[l.Next] = Row(l, l.Men[l.Next], now);
                if (_look == null) return;   // the game fills up this side's arrows itself
            }
            if (!l.Any) { _look = null; return; }
            if (l.Places == null)
                l.Places = l.Barrels.Select(b => new SupplyBarrel { X = b.At.x, Y = b.At.y, Z = b.At.z, Free = b.It.StandingPoints.Count(Open), Enemy = FoeNear(l.F.Team, b.At, now) }).ToList();
            if (l.Pairs == null) l.Pairs = ShapedSupply.Pairs(l.Rows, l.Places);
            _open = false;
            List<int[]> go = ShapedSupply.Barrels(l.Rows, l.Places, _trips.Count(t => t.F == l.F), (m, b) => Way(l, m, b, now), l.Pairs, () => _open);
            if (_open) return;   // not all ways that count are known yet: the next frame goes on
            _look = null;
            foreach (int[] g in go) Send(l, l.Men[g[0]], l.Barrels[g[1]], l.Ways[Key(l, g[0], g[1])].Value, now);
        }

        /// <summary>A man as the choice wants to know him. Of those with arrows left, or without a bow, nothing else is asked: they are only counted.</summary>
        private SupplyMan Row(Quivers l, Agent a, float now)
        {
            var r = new SupplyMan();
            if (a == null) { r.Busy = true; return r; }
            BattleField.Kit k = BattleField.Has(a);
            r.Bow = k.Bow;
            r.Arrows = k.Arrows;
            if (!k.Bow) return r;
            if (_supply != null && !_served.ContainsKey(a.Team.Side))
            {
                if (_supply.IsAgentEligibleForAmmoSupply(a)) { _served[a.Team.Side] = true; _look = null; return r; }   // battle-shaped.barrels-garrison
                if (k.Arrows > 0 && a.IsAIControlled) _served[a.Team.Side] = false;
            }
            if (k.Arrows > 0) return r;
            r.Busy = !Free(a);
            if (r.Busy) return r;
            Vec3 p = a.Position;
            r.X = p.x; r.Y = p.y; r.Z = p.z;
            r.Enemy = FoeNear(l.F.Team, p, now);
            l.Any |= !r.Enemy;
            return r;
        }

        private static int Key(Quivers l, int m, int b) => m * l.Barrels.Count + b;

        /// <summary>This frame's time is used up, and something was found out in it: the look goes on in the next.</summary>
        private bool Late() => _open = _open || _asked > 0 && _clock.Elapsed.TotalMilliseconds > FrameMost;

        /// <summary>In a frame at least one question is asked, and more while there is time.</summary>
        private bool Time()
        {
            if (Late()) return false;
            _asked++;
            return true;
        }

        /// <summary>
        /// The way on foot from a man to the nearest spot beside a barrel that he can get to, by the question the game asks for its places at machines (StandingPoint.GetPathDistance). NaN:
        /// there is none, or it isn't known yet and the look is still open.
        /// </summary>
        private double Way(Quivers l, int m, int b, float now)
        {
            int key = Key(l, m, b);
            if (l.Ways.TryGetValue(key, out KeyValuePair<double, int> known)) return known.Key;
            if (now - l.Since > LookMost) return double.NaN;   // enough: whoever is known by now goes
            if (Late()) return double.NaN;                     // what comes before the first question costs time, too, and there can be a thousand of these in a frame
            Barrel of = l.Barrels[b];
            Agent a = l.Men[m];
            SupplyMan at = l.Rows[m];
            if (a == null || Place(of, a) == null || of.NoWay.Exists(n => now < n.Key && Math.Abs(n.Value.z - at.Z) <= High && n.Value.AsVec2.Distance(new Vec2((float)at.X, (float)at.Y)) <= Beside)) { _asked++; return None(l, key); }
            if (of.Spots == null)
            {
                if (!Time()) return double.NaN;
                _ground.For(l.F.Team, false);
                of.Spots = ShapedSupply.Spots(of.At.x, of.At.y, of.At.z, _ground);
                of.Ground = of.Spots.Select(q => _ground.Of(new ShapedPlace { X = q[0], Y = q[1], Z = q[2] })).ToArray();
            }
            List<int> asks = ShapedSupply.Asks(of.Spots, at.X, at.Y, at.Z);
            for (int k = l.Tried.TryGetValue(key, out int tried) ? tried : 0; k < asks.Count; k++)
            {
                if (!Time()) { l.Tried[key] = k; return double.NaN; }
                WorldPosition to = of.Ground[asks[k]], from = a.GetWorldPosition();
                if (!Mission.Scene.GetPathDistanceBetweenPositions(ref to, ref from, a.Monster.BodyCapsuleRadius, out float way)) continue;
                l.Ways[key] = new KeyValuePair<double, int>(way, asks[k]);
                return way;
            }
            of.NoWay.RemoveAll(n => now >= n.Key);
            if (asks.Count > 0) of.NoWay.Add(new KeyValuePair<float, Vec3>(now + Pause, new Vec3((float)at.X, (float)at.Y, (float)at.Z)));
            return None(l, key);
        }

        private static double None(Quivers l, int key) { l.Ways[key] = new KeyValuePair<double, int>(double.NaN, -1); return double.NaN; }

        /// <summary>A free place at this barrel that takes this man; null for none. A barrel takes nobody whose quivers aren't there, are full, or who sits on a horse.</summary>
        private static StandingPoint Place(Barrel b, Agent a) => b.It.StandingPoints.FirstOrDefault(s => Open(s) && !s.IsDisabledForAgent(a));

        /// <summary>
        /// He sets out as the game sends a man to a quiver on the ground (HumanAIComponent.RequestMoveToItem): without a detachment, so that he keeps his place in the line. That call leads him
        /// to the barrel's middle; so he is led to the spot beside it at once, his face to the barrel, as the game leads a man anew whose place at a machine has moved (UsableMachineAIBase).
        ///
        /// Whoever uses a place whose users are locked to it is pulled into its middle, here into the barrel. The barrel itself unlocks its places when the placing of men is over
        /// (AmmoBarrelBase.OnDeploymentFinished), but in my battles nobody tells it that. Unlocked, a man fills up from where he stands and is neither moved nor turned.
        /// </summary>
        private void Send(Quivers l, Agent a, Barrel b, int spot, float now)
        {
            if (a == null || spot < 0 || !a.IsActive() || a.Formation != l.F || !Free(a) || !(Place(b, a) is StandingPoint s)) return;
            if (_sent++ == 0) _firstArrows = now;
            _trips.Add(new Trip { Man = a, F = l.F, Of = b, At = s, Spot = b.Spots[spot], Under = Told.Of(l.F), Till = now + AwayMost });
            Bare();
            s.LockUserFrames = false;
            a.AIMoveToGameObjectEnable(s, null);
            WorldPosition to = b.Ground[spot];
            a.SetScriptedPositionAndDirection(ref to, (b.At.AsVec2 - to.AsVec2).RotationInRadians, false, Agent.AIScriptedFrameFlags.NoAttack);
        }

        // ---------------------------------------------------------------- arrows: on the way, at the barrel, and back

        private void Under(float now)
        {
            for (int i = _trips.Count - 1; i >= 0; i--)
            {
                Trip t = _trips[i];
                bool at = t.Man.CurrentlyUsedGameObject == t.At, goes = !at && t.Man.AIInterestedInGameObject(t.At);
                if ((at || goes) && !Ends(t, now)) { if (goes) Goes(t); continue; }
                _trips.RemoveAt(i);
                Bare();
                if (at || goes) Release(t);
                Back(t, now);
            }
        }

        /// <summary>What calls him back at once (battle-shaped.barrels-back), and what else leaves him nothing to do there.</summary>
        private bool Ends(Trip t, float now)
        {
            if (now >= t.Till || t.Man.Formation != t.F || !t.Man.IsAIControlled || t.Man.IsRunningAway || !Stands(t.F) || !t.Under.Same(t.F) || !Usable(t.Of)) return true;
            if (now < t.Look) return false;
            t.Look = now + FoesEvery;
            return FoeNear(t.F.Team, t.Man.Position, now);
        }

        /// <summary>
        /// Under way. The game slows down whoever walks away from his place in the ranks, to a third of his speed, and says so again twice a second: here he runs. Nobody but us tells him to
        /// use the barrel once he is there: for its machines the game asks for that in every frame (UsableMachineAIBase), but a barrel has nobody who would ask. While an arm is
        /// busy, with a shield or a blow, the barrel would send him away again, so that is waited for.
        /// </summary>
        private static void Goes(Trip t)
        {
            Agent a = t.Man;
            a.HumanAIComponent.AdjustSpeedLimit(a, -1f, false);
            Vec3 p = a.Position;
            if (!ShapedSupply.There(p.x, p.y, p.z, t.Spot, t.Of.At.x, t.Of.At.y) || a.IsPaused || t.At.HasUser || !a.CanUseObject(t.At)) return;
            if (a.GetCurrentAction(1) == ActionIndexCache.act_none) a.UseGameObject(t.At);
        }

        /// <summary>He is let go of, on his way or at the barrel. Of a man whom I steer myself by now the game clears only what he uses, not where he was going.</summary>
        private static void Release(Trip t)
        {
            Agent a = t.Man;
            if (a.IsAIControlled || a.CurrentlyUsedGameObject == t.At) { a.StopUsingGameObject(false); return; }
            a.AIMoveToGameObjectDisable();
            a.DisableScriptedMovement();
        }

        private void Back(Trip t, float now)
        {
            Agent a = t.Man;
            if (BattleField.Has(a).Arrows > 0) _filled++;
            else { _empty++; t.Of.Not[t.F] = now + Pause; }
            // being led there can wipe out that he is to aim with care at a shooting place (BattleShaped.Aim): whoever has one now is told again
            if (a.IsAIControlled && a.Formation == t.F && ShapedDoors.Of(t.F) is ShapedHeld h && !h.Over && h.ByMan)
            {
                int i = h.At(a);
                if (i >= 0 && h.Plan.Places[i].Station >= 0) a.SetPreciseRangedAimingEnabled(true);
            }
        }

        /// <summary>Who has fallen or left the field is asked nothing more: the game clears what he was at, and gives his number and memory to another.</summary>
        private void Lost(Agent a)
        {
            if (_over || !_begun || a == null) return;
            try
            {
                if (_trips.RemoveAll(t => t.Man == a) > 0) Bare();
                int i = _look == null ? -1 : Array.IndexOf(_look.Men, a);
                if (i < 0) return;
                _look.Men[i] = null;
                if (_look.Rows[i] != null) _look.Rows[i].Busy = true;
            }
            catch (Exception e) { Fail("a man's end", e); }
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow) { base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow); Lost(affectedAgent); }
        public override void OnAgentDeleted(Agent affectedAgent) { base.OnAgentDeleted(affectedAgent); Lost(affectedAgent); }
    }
}
