using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using BannerlordAgents;
using BannerlordAgents.Battle;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Missions;
using TaleWorlds.MountAndBlade.Missions.Handlers;
using Path = System.IO.Path;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit my-side-in-sieges on the game's own types (ontology/contracts/battle-my-sieges.md, sections 4 to 6): a small castle of the game's own gate, walls, ram, tower, ladder and engines, whose men and machines they are,
        /// and what goes back when I take a formation again. Same bench as my formations in the field. Written from the entries and the contract alone.
        /// </summary>
        private static void MySiegeUnitTests(string root)
        {
            AppDomain own = AppDomain.CreateDomain("my own siege", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (MyFormationsUnit)own.CreateInstanceAndUnwrap(typeof(MyFormationsUnit).Assembly.FullName, typeof(MyFormationsUnit).FullName);
                foreach (string line in bench.RunSiege(Path.Combine(root, "my-siege"))) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    internal sealed partial class MyFormationsUnit
    {
        public string[] RunSiege(string dir)
        {
            InstalledGame.Find();
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            GoSiege(dir);
            return _lines.ToArray();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void GoSiege(string dir)
        {
            try { new Field(Check, dir).RunSiege(); }
            catch (Exception e) { Check(false, "contract: a siege could be tried on the game's own types (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
        }

        /// <summary>A thing in the scene, as the engine knows it: where it stands, its tags, and the scripts on it.</summary>
        private sealed class Thing
        {
            public Vec3 At;
            public Vec2 Looks = new Vec2(1, 0);
            public bool Seen = true;
            public readonly HashSet<string> Tags = new HashSet<string>();
            public readonly List<ScriptComponentBehavior> Scripts = new List<ScriptComponentBehavior>();
            public MatrixFrame Frame { get { MatrixFrame f = MatrixFrame.Identity; f.origin = At; f.rotation.f = new Vec3(Looks.x, Looks.y); f.rotation.s = new Vec3(Looks.y, -Looks.x); return f; } }
        }

        private sealed partial class NoEngine
        {
            public static readonly Dictionary<UIntPtr, Thing> Things = new Dictionary<UIntPtr, Thing>();
            public static readonly Dictionary<UIntPtr, Agent> Men = new Dictionary<UIntPtr, Agent>();
            public static Func<Vec3, int> Ground = null;          // the number of the ground a man stands on: 1 is inside a castle

            private static void OfThings(UIntPtr who, string name, object[] args, ref object o)
            {
                if (Things.TryGetValue(who, out Thing t))
                {
                    if (name == "GetGlobalFrame" || name == "GetLocalFrame" || name == "GetGlobalFrameImpreciseForFixedTick") args[1] = t.Frame;
                    else if (name == "HasTag") o = t.Tags.Contains((string)args[1]);
                    else if (name == "GetTags") o = string.Join(" ", t.Tags);
                    else if (name == "IsVisibleIncludeParents") o = t.Seen;
                    else if (name == "GetScriptComponentCount") o = t.Scripts.Count;
                    else if (name == "GetScriptComponentAtIndex") o = t.Scripts[(int)args[1]];
                    else if (name == "GetScriptComponent") o = t.Scripts.FirstOrDefault();
                    else if (name == "GetGlobalScale") o = new Vec3(1, 1, 1);
                    else if (name == "GetScene") o = Mission.Current.Scene;
                    else if (name == "GetScenePointer") o = new UIntPtr(1);
                }
                else if (Men.TryGetValue(who, out Agent a) && (name == "GetCurrentNavigationFaceId" || name.EndsWith("NavigationFaceId"))) o = Ground?.Invoke(a.Position) ?? 0;
                if (o == null && name == "GetTags") o = "";
            }
        }

        private sealed partial class Field
        {
            // ---------- the castle ----------

            private ulong _things;
            private CastleGate _outer, _inner;
            private WallSegment _leftWall, _rightWall;
            private BatteringRam _ram;
            private SiegeTower _tower;
            private SiegeLadder _ladder;
            private Ballista _ballista;
            private StonePile _stones;

            private static void Fill(object o)
            {
                for (Type t = o.GetType(); t != null && t != typeof(object); t = t.BaseType)
                    foreach (FieldInfo f in t.GetFields(All | BindingFlags.DeclaredOnly))
                        if (!f.IsStatic && f.GetValue(o) == null && f.FieldType.IsGenericType && !f.FieldType.IsInterface && !f.FieldType.IsAbstract && f.FieldType.GetConstructor(Type.EmptyTypes) != null) f.SetValue(o, Activator.CreateInstance(f.FieldType));
            }

            private T On<T>(Thing t) where T : ScriptComponentBehavior
            {
                T s = Bare<T>();
                GC.SuppressFinalize(s);
                Fill(s);
                Of(typeof(ScriptComponentBehavior), "_gameEntity").SetValue(s, WeakOf(t));
                t.Scripts.Add(s);
                if (s is MissionObject o)
                {
                    foreach (string list in new[] { "_missionObjects", "_activeMissionObjects" }) ((System.Collections.IList)Of(typeof(Mission), list).GetValue(_m)).Add(o);
                }
                return s;
            }
            private static WeakGameEntity WeakOf(Thing t) => (WeakGameEntity)Activator.CreateInstance(typeof(WeakGameEntity), All, null, new object[] { PointerOf(t) }, null);
            private static UIntPtr PointerOf(Thing t) => NoEngine.Things.First(x => x.Value == t).Key;
            private Thing Put(float x, float y, params string[] tags)
            {
                var t = new Thing { At = new Vec3(x, y, 5) };
                foreach (string s in tags) t.Tags.Add(s);
                NoEngine.Things[new UIntPtr(5000000u + ++_things)] = t;
                return t;
            }
            private WorldFrame FrameAt(float x, float y, Vec2 looks) => new WorldFrame(new Thing { Looks = looks }.Frame.rotation, new WorldPosition(_m.Scene, new UIntPtr(7), new Vec3(x, y, 5), true));
            private TacticalPosition Marked(float x, float y, Vec2 looks, float width)
            {
                TacticalPosition p = On<TacticalPosition>(Put(x, y));
                Set(p, "_position", new WorldPosition(_m.Scene, new UIntPtr(7), new Vec3(x, y, 5), true)); Set(p, "_direction", looks); Set(p, "_width", width);
                return p;
            }
            private T Machine<T>(Thing t, int crew) where T : UsableMachine
            {
                T m = On<T>(t);
                for (int i = 0; i < crew; i++) { StandingPoint p = On<StandingPoint>(Put(t.At.x - 1, t.At.y - 1 + i)); m.StandingPoints.Add(p); }
                var hp = On<DestructableComponent>(t);
                Set(hp, "MaxHitPoint", 1000f); Set(hp, "_hitPoint", 1000f);
                Set(m, "DestructionComponent", hp);
                if (m is SiegeWeapon) Set(m, "ForcedUse", true);
                foreach (string near in new[] { "IsDisabledForAttackerAIDueToEnemyInRange", "IsDisabledForDefenderAIDueToEnemyInRange" }) Set(m, near, new QueryData<bool>(() => false, 1f));   // no enemy so near that they would leave it
                return m;
            }

            /// <summary>Walls along x = 100, the stormers come from smaller x. Left of them the tower, the gate with the ram in the middle, the ladder on the right.</summary>
            private void Castle(bool storming)
            {
                NoEngine.Things.Clear(); NoEngine.Men.Clear();
                NoEngine.Ground = p => p.x >= 99 ? 1 : 0;
                if (!storming) { foreach (Agent a in _mine.ActiveAgents) PutAt(a, a.Position.x + 150, a.Position.y); foreach (Agent a in _theirs.ActiveAgents) PutAt(a, a.Position.x - 230, a.Position.y); foreach (Formation f in _mine.FormationsIncludingSpecialAndEmpty.Concat(_theirs.FormationsIncludingSpecialAndEmpty)) if (f.CountOfUnits > 0) f.OnUnitAddedOrRemoved(); }
                Set(_m, "MissionTeamAIType", Mission.MissionTeamAITypeEnum.Siege);
                var into = new Vec2(-1, 0);
                CastleGate Gate(float x, string tag)
                {
                    CastleGate g = Machine<CastleGate>(Put(x, 0, tag), 2);
                    Set(g, "State", CastleGate.GateState.Closed); Set(g, "DefenseSide", FormationAI.BehaviorSide.Middle); Set(g, "SideTag", "middle");
                    Set(g, "_middleFrame", FrameAt(x + 2, 0, into)); Set(g, "_defenseWaitFrame", FrameAt(x + 12, 0, into));
                    Set(g, "MiddlePosition", Marked(x + 2, 0, into, 6)); Set(g, "WaitPosition", Marked(x + 12, 0, into, 10));
                    return g;
                }
                WallSegment Wall(float y, FormationAI.BehaviorSide side)
                {
                    WallSegment w = On<WallSegment>(Put(100, y));
                    Set(w, "DefenseSide", side); Set(w, "SideTag", side.ToString().ToLowerInvariant());
                    Set(w, "MiddleFrame", FrameAt(102, y, into)); Set(w, "DefenseWaitFrame", FrameAt(125, y, into)); Set(w, "AttackerWaitFrame", FrameAt(60, y, -into));
                    Set(w, "MiddlePosition", Marked(102, y, into, 12)); Set(w, "WaitPosition", Marked(125, y, into, 15));
                    return w;
                }
                _outer = Gate(100, "outer_gate"); _inner = Gate(110, "inner_gate");
                _leftWall = Wall(80, FormationAI.BehaviorSide.Left); _rightWall = Wall(-80, FormationAI.BehaviorSide.Right);
                _ram = Machine<BatteringRam>(Put(50, 0), 4);
                Set(_ram, "_weaponSide", FormationAI.BehaviorSide.Middle); Set(_ram, "_gate", _outer); Set(_ram, "_sideTag", "middle");
                _tower = Machine<SiegeTower>(Put(50, 80), 4);
                Set(_tower, "WeaponSide", FormationAI.BehaviorSide.Left); Set(_tower, "_targetWallSegment", _leftWall); Set(_tower, "_sideTag", "left"); Set(_tower, "_state", SiegeTower.GateState.Closed);
                foreach (SiegeWeapon w in new SiegeWeapon[] { _ram, _tower })
                {
                    var waits = (List<GameEntity>)Of(w.GetType(), "WaitStandingPoints").GetValue(w);
                    Vec3 at = w.GameEntity.GlobalPosition;
                    waits.Add(GameEntity.CreateFromWeakEntity(WeakOf(Put(at.x - 6, at.y)))); waits.Add(GameEntity.CreateFromWeakEntity(WeakOf(Put(92, at.y))));
                    Set(w, "ActiveWaitStandingPoint", waits[0]);
                    var go = Bare<SiegeWeaponMovementComponent>(); Fill(go); Set(w, "MovementComponent", go); object way = FormatterServices.GetUninitializedObject(Of(go.GetType(), "_pathTracker").FieldType), path = Bare<TaleWorlds.Engine.Path>(); GC.SuppressFinalize(path); Set(way, "_path", path); Set(go, "_pathTracker", way); }   // a road of a hundred metres, none of it gone yet
                _ladder = Machine<SiegeLadder>(Put(95, -80), 4);
                Set(_ladder, "WeaponSide", FormationAI.BehaviorSide.Right); Set(_ladder, "_targetWallSegment", _rightWall); Set(_ladder, "_sideTag", "right"); Set(_ladder, "_state", SiegeLadder.LadderState.OnLand);
                _ballista = Machine<Ballista>(Put(storming ? 20 : 140, 30), 2);
                _stones = Machine<StonePile>(Put(104, -76), 2);
                Set(_stones, "AmmoCount", 20);
                Set(_ballista, "PilotStandingPoint", _ballista.StandingPoints[0]); Set(_ballista, "DefaultSide", _mine.Side);
                var weapons = new List<SiegeWeapon> { _ram, _tower, _ladder, _ballista };
                foreach (Team team in new[] { _m.Teams.Attacker, _m.Teams.Defender })
                {
                    TeamAISiegeComponent ai = team == _m.Teams.Attacker ? Bare<TeamAISiegeAttacker>() : (TeamAISiegeComponent)Bare<TeamAISiegeDefender>();
                    Fill(ai);
                    Set(ai, "Mission", _m); Set(ai, "Team", team);
                    Set(ai, "WallSegments", new List<WallSegment> { _leftWall, _rightWall }); Set(ai, "CastleGates", new List<CastleGate> { _outer, _inner }); Set(ai, "SceneSiegeWeapons", weapons.ToList()); Set(ai, "SiegeTowers", new List<SiegeTower> { _tower });
                    Set(ai, "Ram", _ram); Set(ai, "OuterGate", _outer); Set(ai, "InnerGate", _inner); Set(ai, "PrimarySiegeWeapons", new List<IPrimarySiegeWeapon> { _ladder, _ram, _tower });
                    ((System.Collections.IList)Of(ai.GetType(), "_ladders").GetValue(ai)).Add(_ladder);
                    Set(team, "TeamAI", ai);
                }
                var lanes = new List<SiegeLane>();
                Set(typeof(TeamAISiegeComponent), "SiegeLanes", lanes);
                foreach (var (side, points, machines) in new (FormationAI.BehaviorSide, ICastleKeyPosition[], IPrimarySiegeWeapon[])[] { (FormationAI.BehaviorSide.Left, new ICastleKeyPosition[] { _leftWall }, new IPrimarySiegeWeapon[] { _tower }), (FormationAI.BehaviorSide.Middle, new ICastleKeyPosition[] { _outer, _inner }, new IPrimarySiegeWeapon[] { _ram }), (FormationAI.BehaviorSide.Right, new ICastleKeyPosition[] { _rightWall }, new IPrimarySiegeWeapon[] { _ladder }) })
                {
                    var lane = new SiegeLane(side, null);
                    lane.SetPrimarySiegeWeapons(machines.ToList()); lane.SetDefensePoints(points.ToList());
                    lane.RefreshLane();
                    Set(lane, "HasGate", side == FormationAI.BehaviorSide.Middle);
                    lanes.Add(lane);
                }
                foreach (SiegeWeapon w in weapons) { object known = w.Ai; }   // the game's part for each machine is there from the start
                _machines = true;
                foreach (Agent a in _m.Agents) NoEngine.Men[(UIntPtr)Of(typeof(Agent), "_pointer").GetValue(a)] = a;
            }

            private void Siege(bool storming = true, bool fight = true)
            {
                _holds = !storming;
                try { Army(fight, true, () => Castle(storming)); } finally { _holds = false; }
                Heard.Clear();
            }

            /// <summary>Each frame the game looks after the machines of each formation: men leave one that is wrecked or whose work is done.</summary>
            private void Machines()
            {
                MethodInfo tick = typeof(Formation).GetMethod("TickDetachments", All);
                foreach (Formation f in _mine.FormationsIncludingSpecialAndEmpty) if (f.CountOfUnits > 0) tick.Invoke(f, new object[] { 0.1f });
            }

            /// <summary>The game makes a list of all its scripts when it starts; here it is empty.</summary>
            private static void NoScripts()
            {
                Type managed = typeof(TaleWorlds.DotNet.NativeObject).Assembly.GetType("TaleWorlds.DotNet.Managed");   // the game's list of its scripts: none
                FieldInfo types = managed.GetFields(All).First(f => f.Name.Contains("ModuleTypes") || f.Name == "_moduleTypes");
                if (types.GetValue(null) == null) types.SetValue(null, Activator.CreateInstance(typeof(Dictionary<string, Type>)));
            }

            /// <summary>Our code guards itself and only writes that something failed; where, is kept here.</summary>
            private void Listen()
            {
                AppDomain.CurrentDomain.FirstChanceException += (o, e) =>
                {
                    if (_now2 || _seen.Count > 30) return;
                    _now2 = true;
                    try { string at = e.Exception.GetType().Name + ": " + e.Exception.Message + " " + string.Join(" < ", new System.Diagnostics.StackTrace(1, false).GetFrames().Take(9).Select(f => f.GetMethod()?.DeclaringType?.Name + "." + f.GetMethod()?.Name)); if (!_seen.Contains(at)) _seen.Add(at); } catch (Exception) { }
                    _now2 = false;
                };
            }

            public void RunSiege()
            {
                Set(typeof(Mission), "_current", Bare<Mission>());
                Engine();
                new Harmony("smoketest.my-siege").Patch(AccessTools.Method(typeof(BattleMyMen), "Told"), postfix: new HarmonyMethod(typeof(Field).GetMethod("Hears", All)));
                NoScripts();
                Listen();
                foreach (Action part in new Action[] { StandsInASiege, ToTheRam, TheRamIsGone, AfterTheRam, LeaveIt, StormWithTheTower, Engines, AtTheLadder, OursAgain, HandedBackOnce, MyClickOnTheGate, StepAfterStep, NoPathYet, ChargeFromInside, EnginePlaces, MyClickOnAMachine, TheWallIsWon, StopOnTheWall, ArrivedByMen, KeepsItsPlace, WorksFromItsPlace, QueueBelow, FightForASide, OthersEngines, StormInAStep, NothingToWatch, WhereASideIsHeld, WhatLeadsThere, TwoSidesOnePlace, AnEngineWaits, TheSameAimAgain, ShootFromAPost, SetDownBeforeTheSiege, MyHandOnTheWay, HitsOnMySide, WhatIWantToBeToldOf, HowItEndsForMe, InOrStillOutside, OursAtAnOpenBreach, EveryPlaceIsTold, NothingDropped })
                    try { part(); }
                    catch (Exception e) { _check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
                _now = null;
            }

            // ---------- what is asked of it ----------

            private static readonly List<MyTold> Heard = new List<MyTold>();   // every line that was for my eyes
            private static void Hears(List<MyTold> __result) { if (__result != null) Heard.AddRange(__result); }
            private string Lines() => Heard.Count == 0 ? "nothing" : string.Join(" / ", Heard.Select(t => t.Kind + ": " + t.Text));
            private string Crew(UsableMachine m) => m.UserFormations.Count == 0 ? "nobody" : string.Join(", ", m.UserFormations.Select(f => f.FormationIndex.ToString()));
            private bool Works(UsableMachine m, FormationClass k) => m.IsUsedByFormation(F(k));
            private SiegeWeapon[] MyMachines => _mine.Side == BattleSideEnum.Attacker ? new SiegeWeapon[] { _ram, _tower, _ballista } : new SiegeWeapon[] { _ballista };
            /// <summary>The game itself sends a formation of mine to a machine, as it does when the machine calls.</summary>
            private void Called(FormationClass k, UsableMachine m) => Quietly(() => F(k).JoinDetachment(m));
            private string State(UsableMachine m) => "at it " + Crew(m) + (m is SiegeWeapon w ? ", calls " + w.ForcedUse : "") + "; " + Has() + "; told " + Lines();
            /// <summary>It stands at the wall, and those who go with it have a new place to follow, which for a tower's crew is a charge: the game's own part does that. Its ramp comes down later.</summary>
            private void Arrives(SiegeWeapon t) => Quietly(() =>
            {
                object go = t is SiegeTower a ? a.MovementComponent : ((BatteringRam)t).MovementComponent;
                Set(Of(go.GetType(), "_pathTracker").GetValue(go), "TotalDistanceTraveled", 100f);
                Set(t, "_hasArrivedAtTarget", true);
                var waits = (List<GameEntity>)Of(t.GetType(), "WaitStandingPoints").GetValue(t);
                Set(t, "ActiveWaitStandingPoint", waits[1]);
                t.Ai.Tick(null, null, _mine, 0.1f);
            });
            private void RampDown(SiegeTower t) => Quietly(() => { Set(t, "_state", SiegeTower.GateState.Open); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });
            private string Aims() { _lieutenant.Moment(true); Frames(50); return _lieutenant.Ground?.Things?.FirstOrDefault(t => t.Name == "ballista")?.State ?? "not told"; }
            private string AimsNow() => _ballista.Ai.GetType().Name + ", " + (_lieutenant.Ground?.Things?.FirstOrDefault(t => t.Name == "ballista")?.State ?? "not told");
            private string Aims1() => _lieutenant.Ground?.Things?.FirstOrDefault(t => t.Name == "ballista")?.State ?? "not told";

            private void StandsInASiege()
            {
                Siege();
                BattleMoment m = _lieutenant.There ? _lieutenant.Moment(true) : null;
                _check(_lieutenant.Level == MyLevel.Orders && m?.Sides != null && string.Join(",", m.Sides.Select(s => s.Name)) == "left,middle,right", "contract, the sides: on the game's own castle: left, middle and right (" + (m?.Sides == null ? "none" : string.Join(", ", m.Sides.Select(s => s.Name))) + "; there " + _lieutenant.There + "; " + _out + ")");
                if (m?.Sides == null) return;
                BattleCastleSide left = m.Sides[0], middle = m.Sides[1], right = m.Sides[2];
                _check(middle.HasGate && !left.HasGate && !right.HasGate && middle.Gate == "outer gate" && middle.Machine == "ram" && left.Machine == "left tower" && right.Ladder != null && left.Ladder == null && right.Machine == null, "contract, the sides: the tower on the left, the shut gate and the ram in the middle, the ladder on the right (" + left.Machine + "; " + middle.Gate + ", " + middle.Machine + "; " + right.Ladder + ")");
                _check(!m.Sides.Any(s => s.Open || s.Threatened || s.Arrived || s.Lost || s.Breach), "contract, the sides: everything is shut and far off, so none is open, threatened or lost");
                _check(Math.Abs((left.Width ?? 0) - 12) < 0.1 && left.Place == "left wall" && left.Behind == "behind the left wall", "contract, the sides: the left one is held at the left wall, twelve metres wide, and men can wait behind it (" + left.Place + ", " + left.Width + ", " + left.Behind + ")");
                double[] foot = right.Foot == null ? null : _lieutenant.Frame.ToMap(right.Foot);
                double off = foot == null ? -1 : Math.Sqrt((foot[0] - 95) * (foot[0] - 95) + (foot[1] + 80) * (foot[1] + 80));
                _check(off >= 0 && off < 20 && foot[0] < 100, "contract, the sides: the ladder's foot is on the stormers' side and less than 20 m from the ladder (" + (foot == null ? "none" : N0(off) + " m, at " + N0(foot[0]) + "/" + N0(foot[1])) + ")");
                _check(m.Works != null && new[] { "outer gate", "inner gate", "ram", "left tower", right.Ladder, "ballista" }.All(w => m.Works.TryGetValue(w, out bool ok) && ok), "contract, the sides: whether each gate, machine and engine still works, by its name (" + (m.Works == null ? "none" : string.Join(", ", m.Works.Select(w => w.Key + " " + w.Value))) + ")");
                // men at a place, counted by us
                Quietly(() => { int i = 0; foreach (Agent a in MenOf(F(I))) PutAt(a, 101 + i % 4, 75 + i++ / 2); });
                Quietly(() => { int i = 0; foreach (Agent a in _theirs.ActiveAgents.Take(9)) PutAt(a, 103, 78 + i++); });
                Frames(20);
                left = _lieutenant.Moment(true).Sides[0];
                _check(left.Stormers == 20 && left.Defenders == 9, "contract, the sides: twenty of mine and nine of theirs stand at the left wall (" + left.Stormers + ", " + left.Defenders + ")");
                Quietly(() => { int i = 0; foreach (Agent a in MenOf(F(I)).Take(12)) PutAt(a, 101 + i % 4, 75 + i++ / 2, 11); });
                Frames(20);
                left = _lieutenant.Moment(true).Sides[0];
                _check(left.Stormers == 8, "battle-my-sieges.counted-by-height: twelve of them are six metres higher or lower: they aren't at that place (" + left.Stormers + ")");
                // what changes in the castle is seen
                Quietly(() => { Set(_leftWall, "IsBreachedWall", true); Set(_outer, "State", CastleGate.GateState.Open); Set(_ram.DestructionComponent, "_hitPoint", 0f); Set(_ladder, "_state", SiegeLadder.LadderState.OnWall); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });
                Frames(50);
                m = _lieutenant.Moment(true);
                left = m.Sides[0]; middle = m.Sides[1]; right = m.Sides[2];
                _check(left.Breach && left.Open && left.Threatened && !middle.Open && middle.Gate == "inner gate" && middle.Machine == null && right.Threatened, "contract, the sides: the left wall is breached: open; the outer gate is open and the inner one shut: that one is next, the side isn't open; the ram is destroyed: no machine there; a ladder stands on the right: threatened (left " + left.Breach + " " + left.Open + "; middle " + middle.Open + " " + middle.Gate + " " + middle.Machine + "; right " + right.Threatened + ")");
                _check(m.Works.TryGetValue("ram", out bool ram) && !ram && m.Works["outer gate"], "contract, the sides: works: the ram no longer, the gate still (" + string.Join(", ", m.Works.Select(w => w.Key + " " + w.Value)) + ")");
                string StateOfThing(string name) => _lieutenant.Ground?.Things?.FirstOrDefault(t => t.Name == name)?.State ?? "not told";
                _check(StateOfThing("left wall") == "breached" && StateOfThing("outer gate") == "open" && StateOfThing("ram") == "destroyed" && StateOfThing(right.Ladder ?? "right ladder") == "standing", "battle-siege: what the talk reads of the castle's things is how they are now: the wall breached, the gate open, the ram destroyed, the ladder standing (" + string.Join(", ", new[] { "left wall", "outer gate", "ram", "right ladder" }.Select(n => n + " " + StateOfThing(n))) + ")");
                foreach (string s in _seen.Where(x => !x.StartsWith("MissingField"))) _check(false, "contract: nothing is thrown inside while the castle is looked at: " + s);
            }
            private static string N0(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

            // ---------- men and machines ----------

            /// <summary>A formation is sent to the ram; what the machine calls by itself is the game's business, unless I say so.</summary>
            private void ToTheRam()
            {
                foreach (bool alone in new[] { false, true })
                {
                    Siege();
                    Heard.Clear();
                    Called(C, _ram);
                    MySideTaken t = Give(Orders(Order(I, "'do': 'work', 'thing': 'ram'" + (alone ? ", 'alone': true" : ""))));
                    Frames(20);
                    _check(t.Any && Works(_ram, I) && _lieutenant.Given.SequenceEqual(new[] { N(I) }), "battle-my-sieges.no-foreign-crews: the infantry is sent to the ram, and to that I have given it (" + State(_ram) + "; refused " + All0(t.Refused) + ")");
                    _check(Works(_ram, C), "battle-my-sieges.no-foreign-crews: the riders whom the ram had called stay there: they were never given to it (" + State(_ram) + ")");
                    _check(Does(F(I)) == "FollowEntity", "battle-siege.goes-along: they go along with the ram, all of them (" + Does(F(I)) + ")");
                    _check(_ram.ForcedUse == !alone && _tower.ForcedUse && _ballista.ForcedUse, "battle-my-sieges.no-foreign-crews: " + (alone ? "I said who shall work it: it calls nobody else, the other machines do" : "it goes on calling others: I haven't said who shall work it") + " (ram " + _ram.ForcedUse + ", tower " + _tower.ForcedUse + ")");
                    if (alone) _check(t.Given.Any(l => l.Contains("infantry") && l.Contains("ram")) , "contract, men and machines: the line about it (" + All0(t.Given) + ")");
                    Clean("to the ram" + (alone ? " alone" : ""));
                }
            }

            /// <summary>The ram is beaten to pieces while they push it: the order is over, and I am told.</summary>
            private void TheRamIsGone()
            {
                Siege();
                Give(Orders(Order(I, "'do': 'work', 'thing': 'ram', 'then': {'do': 'go', 'at': [0, 0]}")));
                Frames(20);
                string with = Does(F(I));
                Quietly(() => Set(_ram.DestructionComponent, "_hitPoint", 0f));
                Frames(40);
                List<string> since = _lieutenant.Since();
                _check(with == "FollowEntity" && Does(F(I)) == "Move" && since.Any(l => l.Contains("work ram") && l.Contains("ended")), "battle-orders.gone: the ram they push is destroyed: that order is over, and the next one comes (" + with + ", then " + Does(F(I)) + "; since " + All0(since) + "; " + Lines() + ")");
                Siege();
                Give(Orders(Order(I, "'do': 'work', 'thing': 'ram'")));
                Frames(20);
                Quietly(() => Set(_ram.DestructionComponent, "_hitPoint", 0f));
                Frames(40);
                since = _lieutenant.Since();
                _check(Does(F(I)) != "FollowEntity" && since.Concat(Heard.Select(l => l.Text)).Any(l => l.Contains("ram") && (l.Contains("ended") || l.Contains("destroyed"))), "battle-orders.gone: with nothing to come after it, they hold their ground instead of following a wreck, and I read of it (" + Does(F(I)) + "; since " + All0(since) + "; " + Lines() + ")");
            }

            /// <summary>What ends the order for a machine, and what is left of it then.</summary>
            private void AfterTheRam()
            {
                foreach (string end in new[] { "my hand", "another order", "the same again", "given back", "stop", "the battle is decided", "the formation is gone" })
                {
                    Siege();
                    Heard.Clear();
                    Give(Orders(Order(I, "'do': 'work', 'thing': 'ram', 'alone': true")));
                    Frames(20);
                    bool there = Works(_ram, I) && !_ram.ForcedUse;
                    if (end == "my hand") Hand(OrderType.StandYourGround, I);
                    else if (end == "another order") Give(Orders(Order(I, "'do': 'go', 'at': [0, 0]")));
                    else if (end == "the same again") Give(Orders(Order(I, "'do': 'work', 'thing': 'ram', 'alone': true")));
                    else if (end == "given back") Give("{'say': 'yes', 'give_back': ['" + N(I) + "']}");
                    else if (end == "stop") StopNow("I said stop");
                    else if (end == "the battle is decided") _lieutenant.OnMissionResultReady(null);
                    else foreach (Agent a in MenOf(F(I)).ToList()) Dies(a);
                    Frames(20);
                    bool again = end == "the same again";
                    _check(there && _ram.ForcedUse == !again, "battle-my-sieges.calling-goes-back: at the ram alone, then " + end + ": it " + (again ? "still calls nobody else" : "calls its crew by itself again") + " (" + (there ? "" : "they weren't there alone; ") + State(_ram) + ")");
                    if (end != "another order" && end != "the formation is gone") _check(Works(_ram, I), "battle-my-sieges.crew-when-mine: " + end + ": its men stay at the ram (" + State(_ram) + ")");
                    if (end != "the battle is decided") Clean("the ram, then " + end);
                }
            }

            private void LeaveIt()
            {
                Siege();
                Called(C, _ram);
                Give(Orders(Order(I, "'do': 'work', 'thing': 'ram'")));
                Frames(20);
                bool both = Works(_ram, I) && Works(_ram, C);
                MySideTaken t = Give(Orders(Order(I, "'do': 'leave', 'thing': 'ram'")));
                Frames(20);
                _check(both && !Works(_ram, I) && Works(_ram, C), "contract, men and machines: the infantry is to leave the ram: it does, and the riders, who were never given, stay (" + State(_ram) + "; refused " + All0(t.Refused) + ")");
                Clean("leaving the ram");
                // it is an order about the machine: nobody is called there until I say so
                bool calls = _ram.ForcedUse;
                Hand(OrderType.StandYourGround, I); Frames(10);
                bool hand = _ram.ForcedUse;
                Give(Orders(Order(I, "'do': 'go', 'at': [0, 0]"))); Frames(10);
                bool next = _ram.ForcedUse;
                _check(!calls && !hand && !next, "contract, men and machines: after \"leave\" the ram calls nobody, whatever becomes of the infantry: not my hand and not its next order changes that (" + calls + ", " + hand + ", " + next + "; the tower " + _tower.ForcedUse + ")");
                Give(Orders(Order(H, "'do': 'work', 'thing': 'ram'"))); Frames(10);
                bool work = _ram.ForcedUse && Works(_ram, H);
                Give(Orders(Order(H, "'do': 'leave', 'thing': 'ram'"))); Frames(10);
                bool again = _ram.ForcedUse;
                StopNow("I said stop"); Frames(10);
                _check(work && !again && _ram.ForcedUse, "contract, men and machines: a \"work\" at it lets it call again, and so does stop (after work " + work + ", after leave " + again + ", after stop " + _ram.ForcedUse + ")");
            }

            /// <summary>The five orders on the game's own castle: only ordinary orders, the game's AI never on, its plan as it was.</summary>
            private void StormWithTheTower()
            {
                Siege();
                Heard.Clear();
                Quietly(() => { F(H).SetControlledByAI(true); });   // these I have handed to the game's AI myself
                var ai = _mine.TeamAI;
                Give(Orders(Order(I, "'do': 'storm', 'side': 'left'")));
                Frames(30);
                _check(Works(_tower, I) && !F(I).IsAIControlled && _lieutenant.Given.Contains(N(I)), "battle-my-sieges.storm: told to storm by the left, they go with its tower, and not by the game's AI (" + State(_tower) + "; does " + Does(F(I)) + ")");
                _check(F(H).IsAIControlled && _mine.TeamAI == ai, "battle-my-sieges.plan-untouched: the formation I handed to the game's AI stays with it");
                string with = Does(F(I));
                // it arrives; the game gives those who went with it a charge
                Arrives(_tower);
                string game = Does(F(I));
                Frames(10);
                _check(with == "FollowEntity" && game == "Charge" && _lieutenant.Given.Contains(N(I)), "battle-my-sieges.steps-over-game: the tower has arrived and the game itself gave them a charge: that is nobody else's order, they stay the lieutenant's (they did " + with + ", then " + game + ", now " + Does(F(I)) + "; " + State(_tower) + ")");
                Calls.Clear();
                RampDown(_tower);
                bool open = TeamAISiegeComponent.SiegeLanes[0].IsOpen;
                Frames(20);
                _check(open && On(I).Any(c => c.Contains("SetMovementOrder")) && !F(I).IsAIControlled, "battle-my-sieges.storm-in: and the storm goes on: the ramp is down, up to the left wall (" + (open ? "" : "the side isn't open; ") + All0(On(I)) + "; does " + Does(F(I)) + "; " + State(_tower) + ")");
                Clean("storming with the tower");
                // the same change without any reason of the siege is somebody else's
                Siege();
                Heard.Clear();
                Give(Orders(Order(I, "'do': 'storm', 'side': 'left'")));
                Frames(30);
                Quietly(() => F(I).SetMovementOrder(MovementOrder.MovementOrderCharge));
                Frames(20);
                _check(!_lieutenant.Given.Contains(N(I)) && Heard.Any(l => l.Formation == N(I) || l.Text.Contains(N(I))), "contract, whose change it was: the tower is still on its way when somebody gives them a charge: that is another's order, they are mine again, and I am told (does " + Does(F(I)) + "; " + State(_tower) + ")");
            }

            /// <summary>I send a formation to a machine myself, in the game's own order menu, by a click on it.</summary>
            private void Click(IOrderable thing, FormationClass who) => Quietly(() =>
            {
                _letGo.Remove(N(who));
                OrderController c = _mine.PlayerOrderController;
                c.ClearSelectedFormations();
                c.SelectFormation(F(who));
                c.SetOrderWithOrderableObject(thing);
            });

            private void MyClickOnAMachine()
            {
                Siege();
                Give(Orders(Order(I, "'do': 'work', 'thing': 'ram'"))); Frames(10);
                Give(Orders(Order(I, "'do': 'leave', 'thing': 'ram'"))); Frames(10);
                bool silent = !_ram.ForcedUse;
                Click(_ram, C);
                Frames(20);
                _check(silent && _ram.ForcedUse && Does(F(C)) == "FollowEntity", "contract, men and machines: after \"leave\" I send my riders to the ram myself: they follow it, as the game does after such a click, and it calls its crew again (they do " + Does(F(C)) + "; " + (silent ? "" : "it had never stopped; ") + State(_ram) + ")");
                Siege();
                Give(Orders(Order(I, "'do': 'work', 'thing': 'ram', 'alone': true"))); Frames(10);
                Click(_ram, I); Frames(20);
                _check(!_lieutenant.Given.Contains(N(I)) && Works(_ram, I) && _ram.ForcedUse, "battle-lieutenant.my-hand: I send the infantry to the same ram by hand: it is mine again, stays at the ram, and the ram calls again (" + State(_ram) + ")");
                Clean("my click on a machine");
            }

            private void ToTheWall(FormationClass k, int many, float y = 80) => Quietly(() => { int i = 0; foreach (Agent a in MenOf(F(k)).Take(many)) { PutAt(a, 102 + i / 10, y - 5 + i % 10); i++; } F(k).OnUnitAddedOrRemoved(); });
            private double From(FormationClass k, float x, float y) => F(k).OrderPosition.Distance(new Vec2(x, y));

            /// <summary>The left wall is breached and nobody of theirs is there: they go up, it is won, I am told, and they keep it.</summary>
            private void TheWallIsWon()
            {
                foreach (bool then in new[] { false, true })
                {
                    Siege();
                    Quietly(() => { Set(_leftWall, "IsBreachedWall", true); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });
                    Give(Orders(Order(I, "'do': 'storm', 'side': 'left'" + (then ? ", 'then': {'do': 'go', 'at': 'behind the left wall'}" : ""))));
                    Frames(20);
                    double goes = From(I, 102, 80);
                    ToTheWall(I, 20);
                    Frames(30);
                    bool early = Heard.Any(l => l.Text.Contains("holds"));
                    Frames(60);
                    string[] won = Heard.Where(l => l.Text.Contains("holds the left wall")).Select(l => l.Kind + ": " + l.Text).ToArray();
                    _check(goes < 3 && !early && won.Length == 1 && won[0].StartsWith("arrived: infantry holds the left wall: 20 men, nobody fell on the way."), "battle-my-sieges.told-of-orders: they go up through the breach, nobody of theirs is there, and after five seconds I am told once that they hold it (sent " + N0(goes) + " m beside it; " + Lines() + ")");
                    if (!then) _check(From(I, 102, 80) < 3 && !F(I).IsAIControlled && _lieutenant.Given.Contains(N(I)), "battle-my-sieges.storm-won: and there they stay (" + Does(F(I)) + ", " + N0(From(I, 102, 80)) + " m from it)");
                    else _check(From(I, 125, 80) < 3, "battle-orders.then: then what I said comes: behind the wall (" + Does(F(I)) + ", " + N0(From(I, 125, 80)) + " m from there; " + Lines() + ")");
                    Clean("a wall won" + (then ? ", and then further" : ""));
                }
            }

            /// <summary>I say stop while they stand on the wall: they keep it. While too few are up there they stand where they are.</summary>
            private void StopOnTheWall()
            {
                foreach (var (up, keeps) in new[] { (20, true), (6, true), (3, false) })
                {
                    Siege();
                    Quietly(() => { Set(_leftWall, "IsBreachedWall", true); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });
                    Give(Orders(Order(I, "'do': 'storm', 'side': 'left'")));
                    Frames(10);
                    ToTheWall(I, up);
                    Frames(20);
                    StopNow("I said stop");
                    Frames(20);
                    double off = From(I, 102, 80);
                    _check(keeps ? off < 3 : off > 10 || Does(F(I)) == "Stop", "contract, the orders: " + up + " of twenty stand on the wall when I say stop: " + (keeps ? "the formation stays with that place" : "too few, it stands where it is") + " (" + Does(F(I)) + ", " + N0(off) + " m from it; has " + All0(_lieutenant.Given) + ")");
                }
            }

            /// <summary>In a castle they have arrived when enough of them stand at the place, not when the formation's middle is somewhere near.</summary>
            private void ArrivedByMen()
            {
                Siege();
                Quietly(() => { Set(_leftWall, "IsBreachedWall", true); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });
                Give(Orders(Order(I, "'do': 'go', 'at': 'left wall', 'then': {'do': 'go', 'at': 'behind the left wall'}")));
                Frames(10);
                ToTheWall(I, 4);
                Frames(40);
                double few = From(I, 102, 80);
                int? there = Own(I)?.There;
                ToTheWall(I, 20);
                Frames(20);
                _check(few < 3 && there == 4 && From(I, 125, 80) < 3, "battle-talk.arrived: four of twenty stand on the wall: not there yet; all twenty: arrived, and the next order comes (" + N0(few) + " m, " + there + " there; then " + N0(From(I, 125, 80)) + " m from behind the wall; " + Lines() + ")");
                _check(Heard.Count(l => l.Kind == "arrived" && l.Text.Contains("at the left wall")) == 1, "battle-my-sieges.told-of-orders: and I am told once that they are up there, before they go on (" + Lines() + "; since " + All0(_lieutenant.Since()) + ")");
                Clean("arriving on a wall");
                // the same with nothing to come after it
                Siege();
                Quietly(() => { Set(_leftWall, "IsBreachedWall", true); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });
                Give(Orders(Order(I, "'do': 'go', 'at': 'left wall'")));
                Frames(10);
                ToTheWall(I, 20);
                Frames(60);
                _check(Heard.Count(l => l.Kind == "arrived" && l.Text.StartsWith("infantry: at the left wall, 20 men")) == 1 && Heard.Count == 1, "battle-my-sieges.told-of-orders: a march to the wall and nothing after it: told once that all twenty are there, and nothing besides (" + Lines() + ")");
            }

            private void Breached() => Quietly(() => { Set(_leftWall, "IsBreachedWall", true); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });

            /// <summary>Five of them stand on the wall: it is theirs, whatever ends the order. With fewer they stand where they are. Only with a ram or a tower they all go along, and give the wall up.</summary>
            private void KeepsItsPlace()
            {
                foreach (string end in new[] { "its next order can't be given", "then it is to stop", "a stop of its own", "it works the ram", "it works the ram until that is destroyed", "it works the tower", "it works the tower until that is destroyed", "no way" })
                    foreach (int up in new[] { 7, 3 })
                    {
                        if (up == 3 && end != "a stop of its own" && end != "no way") continue;
                        Siege();
                        Breached();
                        string then = end == "its next order can't be given" ? ", 'then': {'do': 'charge', 'target': 'their archers'}" : end == "then it is to stop" ? ", 'then': {'do': 'stop'}" : "";
                        Give(Orders(Order(I, end == "no way" ? "'do': 'storm', 'side': 'left'" : "'do': 'go', 'at': 'left wall'" + then)));
                        Frames(10);
                        if (end == "its next order can't be given") foreach (Agent a in MenOf(_theirs.GetFormation(R)).ToList()) Dies(a);
                        ToTheWall(I, up == 7 && then != "" ? 20 : up);
                        Frames(20);
                        if (end == "a stop of its own") Give(Orders(Order(I, "'do': 'stop'")));
                        if (end.StartsWith("it works")) Give(Orders(Order(I, "'do': 'work', 'thing': '" + (end.Contains("tower") ? "left tower" : "ram") + "'")));
                        bool at = !end.StartsWith("it works");
                        SiegeWeapon it = end.Contains("tower") ? (SiegeWeapon)_tower : _ram;
                        if (!at) { Frames(20); at = Works(it, I); }
                        if (end.EndsWith("until that is destroyed")) Quietly(() => Set(it.DestructionComponent, "_hitPoint", 0f));
                        if (end == "no way") { Quietly(() => { Set(_leftWall, "IsBreachedWall", false); Set(_tower.DestructionComponent, "_hitPoint", 0f); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); int i = 0; foreach (Agent a in MenOf(F(I))) PutAt(a, 60 + i++, 80); F(I).OnUnitAddedOrRemoved(); }); }
                        Frames(40);
                        double off = From(I, 102, 80);
                        bool keeps = up >= 5 && end != "no way";
                        if (end.StartsWith("it works"))
                        {
                            bool over = end.EndsWith("until that is destroyed");
                            _check(at && !F(I).IsAIControlled && (over ? off > 10 && Does(F(I)) != "FollowEntity" : Does(F(I)) == "FollowEntity"), "battle-siege.goes-along: seven or more stand on the left wall, then " + end + ": " + (over ? "it holds where it stands, it doesn't go back to the wall" : "all of it goes along with the machine") + " (" + (at ? "" : "none of them came to the machine; ") + Does(F(I)) + ", " + N0(off) + " m from the wall; since " + All0(_lieutenant.Since()) + "; " + Lines() + ")");
                            Clean("on the wall, then " + end);
                            continue;
                        }
                        _check(keeps ? off < 3 && Does(F(I)) == "Move" && !F(I).IsAIControlled : off > 10 || Does(F(I)) == "Stop", "battle-siege.keeps-its-place: " + (up >= 5 ? "seven or more" : "three") + " stand on the left wall, then " + end + ": " + (keeps ? "the formation keeps the wall" : "it stands where it is") + " (" + Does(F(I)) + ", " + N0(off) + " m from it; since " + All0(_lieutenant.Since()) + "; " + Lines() + ")");
                        Clean("on the wall, then " + end);
                    }
            }

            /// <summary>I hold the right wall. Some of them throw stones or shut a gate; the others stay where they are.</summary>
            private void WorksFromItsPlace()
            {
                foreach (string thing in new[] { "stones", "gate" })
                {
                    Siege(storming: false);
                    Give(Orders(Order(I, "'do': 'go', 'at': 'right wall'")));
                    Frames(10);
                    ToTheWall(I, 20, -80);
                    Frames(20);
                    string name = thing == "stones" ? _lieutenant.Ground.Things.FirstOrDefault(t => t.Kind == "stones")?.Name : "inner gate";
                    UsableMachine it = thing == "stones" ? _stones : (UsableMachine)_inner;
                    if (thing == "gate") Quietly(() => Set(_inner, "State", CastleGate.GateState.Open));
                    Give(Orders(Order(I, "'do': 'work', 'thing': '" + name + "'")));
                    Frames(20);
                    _check(name != null && Works(it, I) && Does(F(I)) == "Move" && From(I, 102, -80) < 3, "battle-siege.keeps-its-place: they hold the right wall and are told to work " + name + ": some do, the formation keeps the wall (at it " + Crew(it) + "; " + Does(F(I)) + ", " + N0(From(I, 102, -80)) + " m from it; since " + All0(_lieutenant.Since()) + ")");
                    Give(Orders(Order(I, "'do': 'leave', 'thing': '" + name + "'")));
                    Frames(20);
                    _check(!Works(it, I) && Does(F(I)) == "Move" && From(I, 102, -80) < 3, "battle-siege.keeps-its-place: they are to leave " + name + " again: they do, and keep the wall (at it " + Crew(it) + "; " + Does(F(I)) + ", " + N0(From(I, 102, -80)) + " m from it; since " + All0(_lieutenant.Since()) + ")");
                    Clean("working " + thing + " from the wall");
                }
            }

            /// <summary>They queue at the foot of the wall, right below the place: nobody has arrived.</summary>
            private void QueueBelow()
            {
                Siege();
                Breached();
                Give(Orders(Order(I, "'do': 'go', 'at': 'left wall', 'then': {'do': 'go', 'at': 'behind the left wall'}")));
                Frames(10);
                Quietly(() => { int i = 0; foreach (Agent a in MenOf(F(I))) { PutAt(a, 98 + i / 10, 75 + i % 10, -6); i++; } F(I).OnUnitAddedOrRemoved(); });
                Frames(60);
                _check(From(I, 102, 80) < 3 && !Heard.Any(l => l.Kind == "arrived"), "battle-siege.queue-is-not-there: all twenty stand eleven metres below the place: they haven't arrived, and what was to come then doesn't come (" + N0(From(I, 102, 80)) + " m; " + Lines() + "; since " + All0(_lieutenant.Since()) + ")");
            }

            /// <summary>They are fighting for the side, by a charge that names no place, when I say stop.</summary>
            private void FightForASide()
            {
                foreach (int up in new[] { 8, 3 })
                {
                    Siege();
                    Breached();
                    Quietly(() => { int i = 0; foreach (Agent a in _theirs.ActiveAgents.Take(14)) PutAt(a, 104 + i / 7, 77 + i++ % 7); });
                    Give(Orders(Order(I, "'do': 'storm', 'side': 'left'")));
                    Frames(10);
                    ToTheWall(I, up);
                    Frames(30);
                    string fights = Does(F(I));
                    StopNow("I said stop");
                    Frames(20);
                    double off = From(I, 102, 80);
                    _check(fights.StartsWith("Charge") && (up >= 5 ? off < 3 && Does(F(I)) == "Move" : Does(F(I)) != "Charge" && off > 3), "contract, the fight for a side: " + up + " of them are up and charge, and I say stop: " + (up >= 5 ? "they keep the side's place" : "too few hold it, they stand where they are") + " (" + fights + ", then " + Does(F(I)) + ", " + N0(off) + " m from it)");
                }
            }

            /// <summary>Another lord's men on my side.</summary>
            private Agent Ally()
            {
                Agent a = null;
                Quietly(() =>
                {
                    Team ally = Side(_mine.Side);
                    Set(_m.Teams, "PlayerAlly", ally);
                    Set(_m.Teams, "_items", new[] { _mine, _theirs, ally, null }); Set(_m.Teams, "_size", 3);
                    a = Man(ally, FormationClass.Infantry, 20, 31);
                    a.Formation = ally.GetFormation(FormationClass.Infantry);
                });
                return a;
            }
            private void Aims(Agent who) => Quietly(() => Set(_ballista.StandingPoints[0], "_userAgent", who));

            private void OthersEngines()
            {
                const string aim = "{'say': 'yes', 'engines': [{'engine': 'ballista', 'aim': 'their infantry'}]}";
                Siege();
                Aims(Ally());
                MySideTaken t = Give(aim); Frames(10);
                _check(!t.Any && t.Refused.Any(l => l.Contains("men who aren't yours work ballista")) && !Aims().Contains("their infantry"), "battle-my-sieges.others-engines: an allied lord's men work the ballista: it isn't mine to aim (" + All0(t.Refused) + "; " + Aims() + ")");
                Siege();
                Quietly(() => Set(_ballista.StandingPoints[0], "_userAgent", MenOf(F(R)).First()));
                t = Give(aim); Frames(10);
                bool mine = Aims().Contains("their infantry");
                Heard.Clear();
                Aims(Ally());
                Frames(30);
                _check(t.Any && mine && !Aims().Contains("their infantry") && Heard.Count(l => l.Kind == "broken" && l.Text.Contains("ballista chooses for itself again: men who aren't yours work ballista now")) == 1, "battle-my-sieges.others-engines: my archers work it and it aims as I said; then others take it over: it chooses for itself again, and I am told once (" + (mine ? "" : "it never aimed; ") + Aims() + "; " + Lines() + ")");
                // I fight in another lord's army
                foreach (bool crewed in new[] { false, true })
                {
                    Army(true, false, () => { Castle(true); Set(_mine, "IsPlayerSergeant", true); Set(F(R), "_playerOwner", _me); });   // of all these only the archers are mine to command
                    Heard.Clear();
                    if (crewed) Quietly(() => Set(_ballista.StandingPoints[0], "_userAgent", MenOf(F(R)).First()));
                    t = Give(aim); Frames(10);
                    _check(crewed ? t.Any && Aims().Contains("their infantry") : !t.Any && t.Refused.Any(l => l.Contains("none of your men work ballista, and in another lord's army only what they work is yours")), "battle-my-sieges.others-engines: in another lord's army, a ballista that " + (crewed ? "my own archers work is mine to aim" : "nobody works isn't mine") + " (" + All0(t.Given) + "; refused " + All0(t.Refused) + ")");
                }
                // machines
                foreach (var (what, order, allowed) in new[] { ("leave", "'do': 'leave', 'thing': 'ram'", false), ("work, alone", "'do': 'work', 'thing': 'ram', 'alone': true", false), ("work", "'do': 'work', 'thing': 'ram'", true) })
                {
                    Siege();
                    Agent ally = Ally();
                    Quietly(() => { ally.Formation.JoinDetachment(_ram); Set(_ram.StandingPoints[1], "_userAgent", ally); });
                    t = Give(Orders(Order(I, order)));
                    Frames(20);
                    IEnumerable<string> no = t.Refused.Concat(Heard.Select(l => l.Text)).Concat(_lieutenant.Since());
                    _check(allowed ? Works(_ram, I) : !Works(_ram, I) && _ram.ForcedUse && no.Any(l => l.Contains("men who aren't yours work ram")), "battle-my-sieges.others-engines: an allied lord's men are at the ram: \"" + what + "\" is " + (allowed ? "allowed" : "refused, with the reason") + " (" + State(_ram) + "; " + All0(no) + ")");
                }
            }

            /// <summary>In a written order of my lieutenant's a step can't be one of the game's ready ways.</summary>
            private void StormInAStep()
            {
                foreach (string step in new[] { "storm", "hold side", "take back" })
                {
                    Siege();
                    MySideTaken t = Give("{'say': 'yes', 'write': [{'name': 'my own', 'definition': {'name': 'my own', 'start': 'a', 'steps': {'a': {'order': {'do': '" + step + "', 'side': 'left'}, 'rules': [{'if': 'seconds_in_step > 5', 'end': true}]}}}}], 'orders': [{'formation': '" + N(I) + "', 'do': 'rules', 'order': 'my own'}]}");
                    Frames(20);
                    IEnumerable<string> no = t.Refused.Concat(Heard.Select(l => l.Text)).Concat(_lieutenant.Since());
                    _check(!F(I).IsAIControlled && no.Any(l => l.Contains("\"" + step + "\" can't stand in a written order")) && !Works(_tower, I), "contract, written orders on my side: a step that says \"" + step + "\": the whole of it is refused, with the reason (" + All0(no) + "; does " + Does(F(I)) + ")");
                    Clean("a written order with " + step);
                }
            }

            /// <summary>An order that names no place ends what is watched.</summary>
            private void NothingToWatch()
            {
                Siege();
                Breached();
                Give(Orders(Order(I, "'do': 'go', 'at': 'left wall'")));
                Frames(10);
                Give(Orders(Order(I, "'do': 'charge'")));
                Frames(10);
                ToTheWall(I, 20);
                Frames(30);
                _check(!Heard.Any(l => l.Kind == "arrived" || l.Kind == "stuck"), "contract, arrivals: sent to the wall, then told to charge: that they come past it is no arrival (" + Lines() + ")");
            }

            private WallSegment _farWall;
            /// <summary>As at Dale: the left tower leads to a wall for which the map marks no side, 57 m from the one it marks as the left one.</summary>
            private void FarWall()
            {
                var into = new Vec2(-1, 0);
                _farWall = On<WallSegment>(Put(100, 137));
                Set(_farWall, "DefenseSide", FormationAI.BehaviorSide.BehaviorSideNotSet); Set(_farWall, "SideTag", "");
                Set(_farWall, "MiddleFrame", FrameAt(102, 137, into)); Set(_farWall, "DefenseWaitFrame", FrameAt(125, 137, into)); Set(_farWall, "AttackerWaitFrame", FrameAt(60, 137, -into));
                Set(_farWall, "MiddlePosition", Marked(102, 137, into, 10)); Set(_farWall, "WaitPosition", Marked(125, 137, into, 15));
                Set(_tower, "_targetWallSegment", _farWall);
                foreach (Team team in new[] { _m.Teams.Attacker, _m.Teams.Defender })
                {
                    Set(team.TeamAI, "WallSegments", new List<WallSegment> { _leftWall, _rightWall, _farWall });
                }
                foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) if (l.LaneSide == FormationAI.BehaviorSide.Left) { l.SetDefensePoints(new List<ICastleKeyPosition> { _leftWall }); l.RefreshLane(); }
            }
            private void Dale(bool storming = true) { _holds = !storming; try { Army(true, true, () => { Castle(storming); FarWall(); }); } finally { _holds = false; } Heard.Clear(); Frames(20); }
            private BattleThing ThingNow(string name) => _lieutenant.Ground?.Things?.FirstOrDefault(t => t.Name == name);

            private void WhereASideIsHeld()
            {
                Dale();
                BattleCastleSide[] s = _lieutenant.Moment(true).Sides.ToArray();
                BattleThing marked = ThingNow("left wall"), far = ThingNow("left wall 2");
                _check(marked != null && far != null && far.Side == "left" && Math.Abs(far.Y - 137) < 2 && Math.Abs(marked.Y - 80) < 2, "battle-siege.led-wall-named: the wall the left tower leads to has no side in the map: it is the left wall 2 (" + string.Join(", ", _lieutenant.Ground.Things.Where(t => t.Kind == "wall").Select(t => t.Name + " " + t.Side + " at " + N0(t.Y))) + ")");
                _check(far?.LedBy == "the left tower" && marked?.LedBy == null && ThingNow("right wall")?.LedBy == "the right ladders", "battle-siege.led-wall-named: what leads to each wall: the left tower to the far one, nothing to the marked one, the right ladders to the right one (" + far?.LedBy + "; " + marked?.LedBy + "; " + ThingNow("right wall")?.LedBy + ")");
                _check(ThingNow("behind the left wall 2") != null, "contract, a side's place: the map marks a place to wait behind it, so that has a name, too");
                _check(s[0].Place == "left wall 2" && s[1].Place == "outer gate" && s[2].Place == "right wall", "battle-siege.side-place: the left side is held where its tower gets in, the middle at the gate, the right at its ladder's wall (" + string.Join(", ", s.Select(x => x.Name + ": " + x.Place)) + ")");
                // who stands there counts there, not at the marked wall
                ToTheWall(I, 20, 137);
                Frames(20);
                int there = _lieutenant.Moment(true).Sides[0].Stormers;
                ToTheWall(I, 20, 80);
                Frames(20);
                int marked1 = _lieutenant.Moment(true).Sides[0].Stormers;
                _check(there == 20 && marked1 == 0, "battle-siege.side-place: twenty of mine at the far wall count for the left side, at the marked wall they don't (" + there + ", " + marked1 + ")");
                // a tower that isn't there any more: still the wall it led to
                Quietly(() => Set(_tower.DestructionComponent, "_hitPoint", 0f));
                Frames(20);
                _check(_lieutenant.Moment(true).Sides[0].Place == "left wall 2", "contract, a side's place: the tower is destroyed, and nothing else leads to the left side: still the wall it led to (" + _lieutenant.Moment(true).Sides[0].Place + ")");
                // a breach comes first
                Quietly(() => { Set(_leftWall, "IsBreachedWall", true); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });
                Frames(20);
                _check(_lieutenant.Moment(true).Sides[0].Place == "left wall", "contract, a side's place: the marked left wall is breached: that is where they get in now (" + _lieutenant.Moment(true).Sides[0].Place + ")");
                // a tower that was never set up leads nowhere
                _holds = false;
                Army(true, true, () => { Castle(true); FarWall(); NoEngine.Things[PointerOf(_tower)].Seen = false; Set(_tower, "IsDisabled", true); });
                Frames(20);
                _check(_lieutenant.Moment(true).Sides[0].Place == "left wall" && ThingNow("left wall 2") != null, "contract, a side's place: the left tower was never set up: the marked wall it is, and the other one keeps its name (" + _lieutenant.Moment(true).Sides[0].Place + "; " + string.Join(", ", _lieutenant.Ground.Things.Where(t => t.Kind == "wall").Select(t => t.Name)) + ")");
                // the storm itself
                Dale();
                Give(Orders(Order(I, "'do': 'storm', 'side': 'left'")));
                Frames(30);
                Arrives(_tower); Frames(10);
                RampDown(_tower);
                Quietly(() => { foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) if (l.LaneSide == FormationAI.BehaviorSide.Left) Set(l, "IsOpen", true); });
                Frames(20);
                _check(From(I, 102, 137) < 3, "battle-siege.side-place: a storm by the left goes up where the tower stands, not to the marked wall (" + Does(F(I)) + ", " + N0(From(I, 102, 137)) + " m from the far wall, " + N0(From(I, 102, 80)) + " m from the marked one; " + Lines() + ")");
                ToTheWall(I, 20, 137);
                Frames(100);
                _check(Heard.Any(l => l.Text.Contains("holds left wall 2") || l.Text.Contains("holds the left wall 2")), "battle-siege.side-place: and it is won there (" + Lines() + ")");
                Clean("a storm where the tower gets in");
            }
            private static UIntPtr PointerOf(ScriptComponentBehavior s) => s.GameEntity.Pointer;

            private void WhatLeadsThere()
            {
                Dale();
                _check(ThingNow("outer gate")?.LedBy == "the ram", "contract, what leads there: the ram, at the outer gate (" + ThingNow("outer gate")?.LedBy + ")");
                Quietly(() => Set(_tower, "IsDisabled", true));      // the stormers chose something else: the game has switched it off for good
                Frames(20);
                _check(ThingNow("left wall 2") != null && ThingNow("left wall 2").LedBy == null, "contract, what leads there: the left tower is switched off for good: nothing leads to that wall any more (" + ThingNow("left wall 2")?.LedBy + ")");
                // a ladder that stands far from the wall's mark
                foreach (var (y, far) in new[] { (-105f, false), (-150f, true) })
                {
                    Army(true, true, () => { Castle(true); NoEngine.Things[PointerOf(_ladder)].At = new Vec3(95, y, 5); });
                    Frames(20);
                    BattleThing w = ThingNow("right wall");
                    double off = Math.Sqrt(7 * 7 + (y + 80) * (y + 80));
                    string led = w?.LedBy ?? "nothing";
                    System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(led, @"(\d+) m from this mark, at \[(-?\d+), (-?\d+)\]");
                    double[] at = m.Success ? _lieutenant.Frame.ToMap(new[] { double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) }) : null;
                    _check(far ? led.StartsWith("the right ladders, which stand ") && m.Success && Math.Abs(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) - off) < 6 && Math.Abs(at[1] - y) < 12 : led == "the right ladders", "battle-siege.far-mark-told: the right ladder stands " + N0(off) + " m from the wall's mark: " + (far ? "that is said, with the metres and the place" : "near enough, nothing is said of it") + " (" + led + (at == null ? "" : "; on the map " + N0(at[0]) + "/" + N0(at[1])) + ")");
                    _check(_lieutenant.Moment(true).Sides[2].Place == "right wall", "battle-siege.far-mark-told: the side's place stays at the mark (" + _lieutenant.Moment(true).Sides[2].Place + ")");
                }
            }

            /// <summary>As at a town of Mordor: the left tower leads to the wall the map marks as the right one.</summary>
            private void TwoSidesOnePlace()
            {
                _holds = true;
                try { Army(true, true, () => { Castle(false); Set(_tower, "_targetWallSegment", _rightWall); Set(_ladder, "_state", SiegeLadder.LadderState.OnWall); }); } finally { _holds = false; }
                Heard.Clear();
                Frames(20);
                List<BattleCastleSide> s = _lieutenant.Moment(true).Sides;
                _check(s[0].Place == "right wall" && s[2].Place == "right wall", "battle-siege.side-place: the left tower leads to the wall marked right: both sides are held there (" + string.Join(", ", s.Select(x => x.Name + ": " + x.Place)) + ")");
                Quietly(() => { foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) if (l.LaneSide == FormationAI.BehaviorSide.Left) Set(l, "IsOpen", true); });
                Give(Orders(Order(I, "'do': 'hold side', 'side': 'left'")));
                Frames(20);
                ToTheWall(I, 20, -80);
                Frames(60);
                _check(Works(_ladder, I), "contract, two sides with one place: they hold the left side there, and push off the right side's ladder, too (" + Hands() + "; does " + Does(F(I)) + "; since " + All0(_lieutenant.Since()) + ")");
                Clean("two sides with one place");
            }

            private void TheSameAimAgain()
            {
                Reach = p => true;
                try
                {
                    Siege();
                    Quietly(() => { Set(_ballista, "CurrentAmmo", 20); Set(_ballista, "StartingAmmoCount", 20); });
                    Aims(MenOf(F(R)).First());
                    double[] at = _lieutenant.Frame.FromMap(150, 0);
                    string Aim(double more, bool hold = false) => "{'say': 'yes', 'engines': [{'engine': 'ballista', 'aim': [" + N0(at[0] + more) + ", " + N0(at[1]) + "]" + (hold ? ", 'hold': true" : "") + "}]}";
                    Give(Aim(0)); Frames(30);
                    int told = Heard.Count(l => l.Text.Contains("waits with its shots"));
                    _lieutenant.Since();
                    MySideTaken t = Give(Aim(0.6)); Frames(30);
                    List<string> since = _lieutenant.Since();
                    _check(told == 1 && t.Given.Concat(since).Any(l => l.Contains("as before")) && Heard.Count(l => l.Text.Contains("waits with its shots")) == 1, "contract, the same aim again: a place 60 cm beside it: as before, and I am not told a second time that it waits (" + All0(t.Given) + "; since " + All0(since) + "; " + Lines() + ")");
                    t = Give(Aim(12)); Frames(30);
                    since = _lieutenant.Since();
                    _check(!t.Given.Concat(since).Any(l => l.Contains("as before")) && Heard.Count(l => l.Text.Contains("waits with its shots")) == 2, "contract, the same aim again: twelve metres beside it is another aim, told of anew (" + All0(t.Given) + "; " + Lines() + ")");
                    t = Give(Aim(12, true)); Frames(10);
                    since = _lieutenant.Since();
                    _check(!t.Given.Concat(since).Any(l => l.Contains("as before")) && EngineLine().Contains("without shooting"), "contract, the same aim again: with \"hold\" it is another order (" + All0(t.Given) + "; " + EngineLine() + ")");
                }
                finally { Reach = null; }
            }

            private string EngineLine() { Frames(1); return ThingNow("ballista")?.State ?? "not told"; }
            private void AnEngineWaits()
            {
                Reach = p => true;
                try
                {
                    Siege();
                    Quietly(() => { Set(_ballista, "CurrentAmmo", 20); Set(_ballista, "StartingAmmoCount", 20); });
                    Aims(MenOf(F(R)).First());
                    double[] at = _lieutenant.Frame.FromMap(150, 0);
                    string place = "[" + N0(at[0]) + ", " + N0(at[1]) + "]";
                    Give("{'say': 'yes', 'engines': [{'engine': 'ballista', 'aim': " + place + "}]}");
                    Frames(30);
                    string line = EngineLine();
                    _check(line.Contains("aims at") && line.Contains("waits: nobody is there"), "battle-siege.empty-spot: the ballista is to shoot at bare ground: its line says that it waits (" + line + ")");
                    _check(Heard.Count(l => l.Kind == "broken" && l.Text.Contains("waits with its shots: nobody of the enemy's is within 10 m of it")) == 1, "battle-siege.empty-told: and I am told, once (" + Lines() + ")");
                    // one of theirs comes near: nine metres off, but far below; then beside it
                    Agent him = _theirs.ActiveAgents.First();
                    Quietly(() => PutAt(him, 155, 0, 30)); Frames(20);
                    bool high = EngineLine().Contains("waits");
                    Quietly(() => PutAt(him, 159, 0)); Frames(20);
                    string goes = EngineLine();
                    _check(high && !goes.Contains("waits"), "battle-siege.spot-near: one of theirs stands 25 m above it: it still waits; nine metres beside it: it shoots (" + (high ? "" : "too early; ") + goes + ")");
                    _check(Heard.Count(l => l.Text.Contains("shoots now: some of the enemy's men are there")) == 1, "battle-siege.empty-told: and I am told that it goes on (" + Lines() + ")");
                    Quietly(() => PutAt(him, 162, 0)); Frames(20);
                    bool again = EngineLine().Contains("waits");
                    Quietly(() => PutAt(him, 155, 0)); Frames(20);
                    _check(again && Heard.Count(l => l.Text.Contains("waits with its shots")) == 1 && Heard.Count(l => l.Text.Contains("shoots now")) == 1, "battle-siege.empty-told: he goes and comes back: the line follows, but I am not told a second time (" + Lines() + ")");
                    // my own men are none of theirs
                    Siege();
                    Quietly(() => { Set(_ballista, "CurrentAmmo", 20); Set(_ballista, "StartingAmmoCount", 20); int i = 0; foreach (Agent a in MenOf(F(I))) PutAt(a, 150 + i++ % 5, 0); foreach (Agent a in _theirs.ActiveAgents) PutAt(a, 230, 0); });
                    Aims(MenOf(F(R)).First());
                    Give("{'say': 'yes', 'engines': [{'engine': 'ballista', 'aim': " + place + "}]}");
                    Frames(30);
                    _check(EngineLine().Contains("waits"), "battle-siege.empty-spot: only my own men stand there: it waits (" + EngineLine() + ")");
                    // a wall is a place, a gate is none
                    foreach (var (thing, waits) in new[] { ("left wall", true), ("outer gate", false) })
                    {
                        Siege();
                        Quietly(() => { Set(_ballista, "CurrentAmmo", 20); Set(_ballista, "StartingAmmoCount", 20); foreach (Agent a in _theirs.ActiveAgents) PutAt(a, 230, -60); });
                        Aims(MenOf(F(R)).First());
                        Give("{'say': 'yes', 'engines': [{'engine': 'ballista', 'aim': '" + thing + "'}]}");
                        Frames(30);
                        string l1 = EngineLine();
                        _check(l1.Contains("aims at") && l1.Contains("waits: nobody") == waits, "battle-siege.empty-spot: it aims at the " + thing + ", and nobody is near: " + (waits ? "a wall is a place, it waits" : "a gate is none, it shoots") + " (" + l1 + "; " + Lines() + ")");
                    }
                    // with "hold" nothing changes
                    Siege();
                    Aims(MenOf(F(R)).First());
                    Give("{'say': 'yes', 'engines': [{'engine': 'ballista', 'aim': " + place + ", 'hold': true}]}");
                    Frames(30);
                    _check(!Heard.Any(l => l.Text.Contains("waits with its shots")) && !EngineLine().Contains("nobody is there"), "contract, an engine that waits: it is to hold its fire anyway: no word of nobody being there (" + EngineLine() + "; " + Lines() + ")");
                }
                finally { Reach = null; }
            }

            /// <summary>While I place my men before a siege: on my word, inside my zone, and with nothing changed when it can't be done.</summary>
            private void SetDownBeforeTheSiege()
            {
                Siege(fight: false);
                NoEngine.Zone = p => p.x < 70;
                try
                {
                    Calls.Clear();
                    MySideTaken t = Give("{'say': 'there', 'place': [{'formation': '" + N(I) + "', 'at': 'behind the left wall', 'shape': 'loose', 'width': 8}]}");
                    Frames(10);
                    IEnumerable<string> no = t.Refused.Concat(Heard.Select(l => l.Text)).Concat(_lieutenant.Since());
                    _check(no.Any(l => l.Contains("lies outside your zone")) && !On(I).Any(c => c.Contains("SetMovementOrder") || c.Contains("SetArrangementOrder") || c.Contains("SetFormOrder")), "battle-my-sieges.before: behind the left wall lies outside my zone: not done, I read why, and nothing of the formation is changed (" + All0(no) + "; " + All0(On(I)) + ")");
                    Calls.Clear();
                    t = Give("{'say': 'there', 'place': [{'formation': '" + N(I) + "', 'at': [10, 0], 'shape': 'loose', 'width': 8}]}");
                    Frames(10);
                    _check(t.Any && On(I).Any(c => c.Contains("SetArrangementOrder")) && On(I).Any(c => c.Contains("SetFormOrder")) && !F(I).IsAIControlled, "battle-my-sieges.before: inside it they are set down, in the shape and the width I said (" + All0(On(I)) + "; refused " + All0(t.Refused) + ")");
                    // nowhere is there room for them
                    Siege(fight: false);
                    Calls.Clear();
                    Vec2 stood = F(I).OrderPosition;
                    string Looks() => F(I).ArrangementOrder.OrderEnum + ", " + F(I).FormOrder.OrderEnum + ", " + N0(F(I).Width) + " m wide, " + Does(F(I)) + ", " + (F(I).IsAIControlled ? "the AI's" : "mine");
                    string looked = Looks();
                    NoEngine.NoRoom = true;
                    t = Give("{'say': 'there', 'place': [{'formation': '" + N(I) + "', 'at': [10, 0], 'shape': 'loose', 'width': 8}]}");
                    Frames(10);
                    NoEngine.NoRoom = false;
                    no = t.Refused.Concat(Heard.Select(l => l.Text)).Concat(_lieutenant.Since());
                    _check(no.Any(l => l.EndsWith("; it stays as it was")) && Looks() == looked && F(I).OrderPosition.Distance(stood) < 0.1f, "contract, a placing without room: nothing of the formation is changed, and it is said so (" + All0(no) + "; before " + looked + "; after " + Looks() + ")");
                    Clean("placing before a siege");
                }
                finally { NoEngine.Zone = null; NoEngine.NoRoom = false; }
            }

            /// <summary>I take them back while they are on their way to the wall: that they get there is no news of the lieutenant's any more.</summary>
            private void MyHandOnTheWay()
            {
                foreach (string end in new[] { "my hand", "given back", "stop", "somebody else's order" })
                {
                    Siege();
                    Breached();
                    Give(Orders(Order(I, "'do': 'go', 'at': 'left wall'")));
                    Frames(20);
                    if (end == "my hand") Hand(OrderType.StandYourGround, I); else if (end == "given back") Give("{'say': 'yes', 'give_back': ['" + N(I) + "']}"); else if (end == "stop") StopNow("I said stop"); else Quietly(() => F(I).SetMovementOrder(MovementOrder.MovementOrderCharge));
                    Frames(20);
                    Heard.Clear();
                    ToTheWall(I, 20);
                    Frames(60);
                    _check(!Heard.Any(l => l.Kind == "arrived" || l.Kind == "partly" || l.Kind == "stuck"), "contract, arrivals: on their way to the wall, then " + end + ": nobody counts who gets there any more (" + Lines() + ")");
                }
            }

            private void HitsOnMySide()
            {
                Siege();
                Agent foe = _theirs.ActiveAgents.First();
                Agent[] men = MenOf(F(I)).ToArray();
                KillingBlow arrow = default(KillingBlow);
                arrow.IsMissile = true; arrow.IsValid = true; arrow.WeaponClass = (int)WeaponClass.Boulder; arrow.OwnerId = foe.Index;
                for (int i = 0; i < 4; i++)
                {
                    if (i < 3) Quietly(() => { var blow = default(Blow); var hit = default(AttackCollisionData); _lieutenant.OnScoreHit(men[i], foe, null, false, true, in blow, in hit, 10, 0, 0); });
                    Dies(men[i], arrow, by: foe);
                }
                Frames(5);
                BattleMoment m = _lieutenant.Moment(true);
                BattleFelled f = m.Own.First(x => x.Slot == 0).Felled;
                _check(f != null && f.Engines == 3 && f.Arrows == 1 && m.ToEngines == 3 && m.Fallen == 4, "battle-talk.what-felled-them: on my own side: three of mine fell to engines, one to an arrow (" + (f == null ? "nothing" : f.Engines + ", " + f.Arrows) + "; of all " + m.ToEngines + " of " + m.Fallen + ")");
                _check(_lieutenant.Ground?.GateSide == "middle", "contract, a castle: on which side the gate is, for my lieutenant too (" + _lieutenant.Ground?.GateSide + ")");
                Reach = p => p.x == 0 && p.y == 0 || p.x > 150 && p.y < 20;   // where a man's middle is, only the engine knows: it says 0/0
                try
                {
                    Aims(MenOf(F(R)).First());
                    Quietly(() => { Set(_ballista, "CurrentAmmo", 20); Set(_ballista, "StartingAmmoCount", 20); });
                    Frames(20);
                    BattleThing b = ThingNow("ballista");
                    _check(b?.CanHit != null && b.CanHit.Contains("their infantry") && !b.CanHit.Contains("their archers"), "contract, an engine: what mine could hit now: their infantry, not their archers (" + (b?.CanHit == null ? "nothing" : string.Join(", ", b.CanHit)) + "; pilot " + (_ballista.PilotAgent != null) + "; seen " + string.Join(" || ", _seen.Where(x => !x.StartsWith("MissingField")).Take(4)) + ")");
                }
                finally { Reach = null; }
            }

            private void WhatIWantToBeToldOf()
            {
                Siege();
                Give("{'say': 'I will', 'tell': [{'when': 'men(\\\"infantry\\\") <= 17', 'say': 'three of yours have fallen'}, {'when': 'open(left)', 'say': 'the left side is open'}]}");
                Frames(20);
                bool early = Heard.Any(l => l.Kind == "asked");
                foreach (Agent a in MenOf(F(I)).Take(3).ToList()) Dies(a);
                Frames(20);
                int first = Heard.Count(l => l.Kind == "asked" && l.Text.Contains("three of yours have fallen"));
                bool other = Heard.Any(l => l.Text.Contains("the left side is open"));
                Breached();
                Frames(40);
                _check(!early && first == 1 && !other && Heard.Count(l => l.Text.Contains("three of yours have fallen")) == 1 && Heard.Count(l => l.Kind == "asked" && l.Text.Contains("the left side is open")) == 1, "battle-lieutenant.not-unasked: what I wanted to be told of, each when it comes true, and once (" + (early ? "too early; " : "") + Lines() + ")");
            }

            private void HowItEndsForMe()
            {
                foreach (var (won, words) in new[] { (true, "you won"), (false, "they won") })
                {
                    _roomThere = true;
                    try { Siege(); } finally { _roomThere = false; }
                    Frames(20);
                    _lieutenant.OnMissionResultReady(won ? MissionResult.CreateSuccessful(_m) : MissionResult.CreateDefeated(_m));
                    Frames(5);
                    typeof(BattleMine).GetMethod("OnEndMission", All).Invoke(_lieutenant, null);
                    string over = Path.Combine(_lieutenantFolder, "over.json");
                    for (int i = 0; i < 300 && !File.Exists(over); i++) System.Threading.Thread.Sleep(10);
                    string said = File.Exists(over) ? (string)Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(over))["result"] : "no over.json";
                    _check(said == words, "contract, the end: to my lieutenant \"you\" is me: I " + (won ? "win" : "lose") + ": \"" + words + "\" (" + said + ")");
                }
            }

            /// <summary>Which stormers are in, and which still stand before the wall.</summary>
            private void InOrStillOutside()
            {
                Siege(storming: false);
                Agent[] they = _theirs.ActiveAgents.Take(12).ToArray();
                Quietly(() => { for (int i = 0; i < 12; i++) PutAt(they[i], i < 4 ? 98 : i < 9 ? 100 : 104, 75 + i); });   // the place is at 102: four metres before it, two before it, two behind it
                Frames(20);
                BattleCastleSide s = _lieutenant.Moment(true).Sides[0];
                _check(s.Stormers == 12 && s.StormersIn == 8, "battle-my-sieges.still-outside: twelve stormers at the left wall, four of them more than three metres before it: eight are in (" + s.Stormers + ", " + s.StormersIn + ")");
                NoEngine.Ground = p => p.x >= 95 ? 1 : 0;       // here the castle's own ground reaches further out
                Frames(20);
                s = _lieutenant.Moment(true).Sides[0];
                _check(s.StormersIn == 12, "battle-my-sieges.still-outside: the same men on ground that is the castle's: all of them are in (" + s.StormersIn + ")");
            }

            private void OursAtAnOpenBreach()
            {
                foreach (var (outside, ours) in new[] { (5, true), (6, false) })
                {
                    Siege(storming: false);
                    Breached();
                    Agent[] they = _theirs.ActiveAgents.Take(12).ToArray();
                    Quietly(() => { for (int i = 0; i < 12; i++) PutAt(they[i], 103, 75 + i); });
                    Give(Orders(Order(I, "'do': 'take back', 'side': 'left'")));
                    Frames(20);
                    ToTheWall(I, 20);
                    Frames(260);
                    bool on = _lieutenant.Given.Contains(N(I)) && !Heard.Any(l => l.Text.Contains("holds"));
                    Quietly(() => { for (int i = 0; i < 12; i++) PutAt(they[i], i < outside ? 96 : -30, 75 + i); });
                    Frames(100);
                    _check(on && Heard.Any(l => l.Text.Contains("infantry holds the left wall: 20 men")) == ours, "battle-my-sieges.clear-place: the breach is open and " + outside + " stormers still stand before it, nobody is in: " + (ours ? "the side is ours again" : "too many, it isn't yet") + " (" + (on ? "" : "over too early; ") + Lines() + ")");
                    Clean("a breach with some before it");
                }
            }

            /// <summary>Metres, beside a formation, and my guards, who are ordered only once.</summary>
            private void EveryPlaceIsTold()
            {
                Siege(storming: false);
                double[] at = _lieutenant.Frame.FromMap(140, 20);
                Give(Orders(Order(I, "'do': 'go', 'at': [" + N0(at[0]) + ", " + N0(at[1]) + "]")));
                Frames(20);
                Vec2 to = F(I).OrderPosition;
                Quietly(() => { int i = 0; foreach (Agent a in MenOf(F(I))) PutAt(a, to.x, to.y - 5 + 0.5f * i++); F(I).OnUnitAddedOrRemoved(); });
                Frames(40);
                _check(Heard.Count(l => l.Kind == "arrived" && l.Text == "infantry: at the place it was sent to, 20 men, nobody fell on the way.") == 1, "battle-my-sieges.every-place: sent to metres: I am told when they are there (" + Lines() + ")");
                Siege(storming: false);
                Give(Orders(Order(I, "'do': 'go', 'at': {'behind': '" + N(R) + "', 'by': 10}")));
                Frames(20);
                to = F(I).OrderPosition;
                Quietly(() => { int i = 0; foreach (Agent a in MenOf(F(I))) PutAt(a, to.x, to.y - 5 + 0.5f * i++); F(I).OnUnitAddedOrRemoved(); });
                Frames(40);
                _check(Heard.Count(l => l.Kind == "arrived" && l.Text.StartsWith("infantry: at its place 10 m behind " + N(R) + ", 20 men, nobody fell on the way")) == 1, "battle-my-sieges.every-place: sent behind my archers (" + Lines() + ")");
                Siege(storming: false);
                MySideTaken t = Give("{'say': 'yes', 'guards': true, 'orders': [{'formation': '" + N(G) + "', 'do': 'go', 'at': 'left wall'}]}");
                Frames(20);
                bool mine = !_lieutenant.Given.Contains(N(G));
                ToTheWall(G, 5);
                Frames(40);
                _check(t.Any && mine && Heard.Count(l => l.Kind == "arrived" && l.Text == N(G) + ": at the left wall, 5 men, nobody fell on the way.") == 1, "battle-my-sieges.once-told: my guards were ordered once and are mine again: when they get there I am told all the same (" + Lines() + "; refused " + All0(t.Refused) + "; " + Has() + ")");
            }

            private void NothingDropped()
            {
                Siege();
                MySideTaken t = Give(Orders(Order(I, "'do': 'go', 'at': [10, 0], 'side': 'left', 'speed': 'fast'")));
                Frames(20);
                List<string> all = t.Refused.Concat(Heard.Select(l => l.Text)).ToList();
                _check(all.Any(l => l == "infantry: \"side\" (left) means nothing for \"go\", and is left out") && all.Any(l => l.Contains("infantry: an order has no part called \"speed\"")), "battle-lieutenant.nothing-dropped: a side and a speed in a march: both are named to me (" + All0(all) + ")");
                _check(Does(F(I)) == "Move" && _lieutenant.Given.Contains(N(I)), "battle-lieutenant.nothing-dropped: and the march is carried out (" + Does(F(I)) + ")");
                Siege();
                t = Give(Orders(Order(I, "'do': 'storm', 'side': 'left', 'shape': 'wedge', 'width': 20")));
                Frames(20);
                all = t.Refused.Concat(Heard.Select(l => l.Text)).ToList();
                _check(all.Any(l => l.Contains("\"shape\" (wedge), \"width\" (20 m) mean nothing for \"storm\", and are left out")) && Works(_tower, I), "battle-lieutenant.nothing-dropped: a wedge for a storm: named, and the storm begins (" + All0(all) + "; " + State(_tower) + ")");
                Clean("an order with something left over");
            }

            /// <summary>Archers at a marked post, on my side: a step of ours or not, the game's AI is never switched on for them.</summary>
            private void ShootFromAPost()
            {
                Siege(storming: false);
                string post = _lieutenant.Ground.Things.FirstOrDefault(t => t.Kind == "post")?.Name ?? "right wall";
                MySideTaken t1 = Give(Orders(Order(R, "'do': 'shoot from', 'at': '" + post + "'")));
                Frames(40);
                _check(!F(R).IsAIControlled && !Calls.Any(AiOn), "battle-lieutenant.no-ai: my archers are to shoot from " + post + ": the game's AI isn't switched on for them (" + All0(t1.Given) + "; refused " + All0(t1.Refused) + "; does " + Does(F(R)) + "; since " + All0(_lieutenant.Since()) + ")");
                Clean("shooting from a post");
            }

            // ---------- behind the walls ----------

            private bool Helps(FormationClass k) => Works(_ladder, k) || Works(_stones, k) || Works(_outer, k) || Works(_inner, k);
            private string Hands() => "ladder " + Crew(_ladder) + ", stones " + Crew(_stones) + ", gates " + Crew(_outer) + " and " + Crew(_inner) + ", ballista " + Crew(_ballista);

            /// <summary>A ladder stands on the right; the infantry holds that side, stands at the wall and pushes and throws. Whatever ends its order calls these men back into their ranks.</summary>
            private void AtTheLadder()
            {
                foreach (string end in new[] { "my hand", "another order", "given back", "stop", "the battle is decided", "all of them fall" })
                {
                    Siege(storming: false);
                    Quietly(() => { Set(_ladder, "_state", SiegeLadder.LadderState.OnWall); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });
                    Called(C, _stones);
                    MySideTaken t = Give(Orders(Order(I, "'do': 'hold side', 'side': 'right'")));
                    Frames(20);
                    int n = 0;
                    Quietly(() => { foreach (Agent a in MenOf(F(I))) PutAt(a, 102 + n / 10, -85 + n++ % 10); F(I).OnUnitAddedOrRemoved(); });
                    Frames(60);
                    bool there = Helps(I);
                    string before = Hands();
                    if (end == "my hand") _check(t.Any && there && !F(I).IsAIControlled, "battle-my-sieges.hold: the infantry holds the right side, where a ladder stands: at the wall it pushes, throws or shuts what is there (" + before + "; does " + Does(F(I)) + "; refused " + All0(t.Refused) + "; " + Has() + "; told " + Lines() + ")");
                    if (end == "my hand") Hand(OrderType.StandYourGround, I);
                    else if (end == "another order") Give(Orders(Order(I, "'do': 'go', 'at': 'behind the right wall'")));
                    else if (end == "given back") Give("{'say': 'yes', 'give_back': ['" + N(I) + "']}");
                    else if (end == "stop") StopNow("I said stop");
                    else if (end == "all of them fall") foreach (Agent a in MenOf(F(I)).ToList()) Dies(a);
                    else _lieutenant.OnMissionResultReady(null);
                    Frames(20);
                    _check(there && !Helps(I) && Works(_stones, C), "battle-my-sieges.crew-when-mine: at the ladder and the stones, then " + end + ": the infantry's men are back in their ranks, those of the riders, whom the game sent, stay (before: " + before + "; after: " + Hands() + ")");
                    if (end != "the battle is decided") Clean("holding a side, then " + end);
                }
            }

            /// <summary>The side is taken back, and with that the order is over by itself: those who pushed and threw go back into their ranks.</summary>
            private void OursAgain()
            {
                Siege(storming: false);
                Agent[] up = _theirs.ActiveAgents.Take(8).ToArray();
                Quietly(() =>
                {
                    Set(_ladder, "_state", SiegeLadder.LadderState.OnWall); Set(TeamAISiegeComponent.SiegeLanes[2], "IsOpen", true);
                    for (int i = 0; i < up.Length; i++) PutAt(up[i], 103, -84 + i);
                });
                Give(Orders(Order(I, "'do': 'take back', 'side': 'right'")));
                Frames(20);
                ToTheWall(I, 20, -80);
                Frames(260);
                bool there = Helps(I);
                string before = Hands();
                Quietly(() => { foreach (Agent a in up) PutAt(a, -30, 0); });
                Frames(100);
                List<string> since = _lieutenant.Since();
                _check(there && !Helps(I) && since.Concat(Heard.Select(l => l.Text)).Any(l => l.Contains("right")), "battle-my-sieges.crew-when-mine: the right side is ours again and the order is over by itself: nobody is left at the ladder or the stones (before: " + before + "; after: " + Hands() + "; since " + All0(since) + "; " + Lines() + ")");
                Clean("a side taken back");
            }

            /// <summary>What goes back after my hand goes back once. If I send them there myself later, they stay.</summary>
            private void HandedBackOnce()
            {
                Siege(storming: false);
                Quietly(() => { Set(_ladder, "_state", SiegeLadder.LadderState.OnWall); });
                Give(Orders(Order(I, "'do': 'hold side', 'side': 'right'")));
                Frames(20);
                ToTheWall(I, 20, -80);
                Frames(60);
                bool there = Helps(I);
                Hand(OrderType.StandYourGround, I); Frames(20);
                bool back = !Helps(I);
                Click(_stones, I); Frames(10);
                bool mine = Works(_stones, I);
                Give(Orders(Order(C, "'do': 'go', 'at': 'behind the left wall'"))); Frames(10);
                Hand(OrderType.StandYourGround, C); Frames(20);
                _check(there && back && mine && Works(_stones, I), "battle-my-sieges.crew-when-mine: I took the infantry back and then sent it to the stones myself; when my hand takes the riders, the infantry stays there (" + (there ? "" : "they never helped; ") + (back ? "" : "they didn't go back; ") + (mine ? "" : "my click didn't send them; ") + Hands() + ")");
            }

            /// <summary>My lieutenant's men shut the gate and went back into their ranks. Then I send them to it myself: they aren't called back from there.</summary>
            private void MyClickOnTheGate()
            {
                Siege(storming: false);
                Quietly(() => { Set(_inner, "State", CastleGate.GateState.Open); Set(_outer, "State", CastleGate.GateState.Open); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });
                Give(Orders(Order(I, "'do': 'hold side', 'side': 'middle'")));
                Frames(20);
                Quietly(() => { int i = 0; foreach (Agent a in MenOf(F(I))) { PutAt(a, 102 + i / 10, -5 + i % 10); i++; } F(I).OnUnitAddedOrRemoved(); });
                Frames(60);
                bool there = Works(_outer, I) || Works(_inner, I);
                Quietly(() => { foreach (CastleGate g in new[] { _outer, _inner }) { Set(g, "State", CastleGate.GateState.Closed); if (Works(g, I)) F(I).LeaveDetachment(g); ((CastleGateAI)g.Ai).ResetInitialGateState(g.State); }   // as the gate itself does once nobody is at it
                    foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });
                Frames(20);
                bool left = !Works(_outer, I) && !Works(_inner, I);
                Click(_outer, I);
                bool sent = Works(_outer, I);
                var by = new List<string>();
                for (int i = 0; i < 30; i++) { bool was = Works(_outer, I); Quietly(Machines); if (was && !Works(_outer, I)) by.Add("the game took them off after " + i + " frames"); was = Works(_outer, I); Frames(1); if (was && !Works(_outer, I)) by.Add("our frame took them off after " + i); }
                _check(there && left && sent && Works(_outer, I) && !_lieutenant.Given.Contains(N(I)), "battle-my-sieges.crew-when-mine: they had shut the gates and left them; I send them to the outer one myself, and they stay there (" + (there ? "" : "they never shut them; ") + (left ? "" : "they never left; ") + (sent ? "" : "my click didn't send them; ") + All0(by) + "; " + Hands() + "; " + Has() + ")");
            }

            /// <summary>In a written order one step ends what the step before had at a machine, and keeps a wall that is held.</summary>
            private void StepAfterStep()
            {
                foreach (bool can in new[] { true, false })
                {
                    string next = can ? "{'do': 'go', 'at': [0, 0]}" : "{'do': 'work', 'thing': 'left tower'}";   // which is a wreck: the game's part refuses that step
                    Siege();
                    if (!can) Quietly(() => Set(_tower.DestructionComponent, "_hitPoint", 0f));
                    Written("{'do': 'work', 'thing': 'ram', 'alone': true}", next);
                    Frames(10);
                    bool alone = Works(_ram, I) && !_ram.ForcedUse;
                    Frames(60);
                    _check(alone && _ram.ForcedUse && _lieutenant.Given.Contains(N(I)), "battle-my-sieges.calling-goes-back: a written order works the ram alone, and then goes on to a step that " + (can ? "marches off" : "can't be done") + ": the ram calls again (" + (alone ? "" : "they weren't at it alone; ") + State(_ram) + ")");
                    Clean("step after step");
                    Siege();
                    Breached();
                    if (!can) Quietly(() => Set(_tower.DestructionComponent, "_hitPoint", 0f));
                    if (can)
                    {
                        Written("{'do': 'go', 'at': 'left wall'}", "{'do': 'work', 'thing': 'left tower'}");
                        Frames(10);
                        ToTheWall(I, 7);
                        Frames(60);
                        _check(Works(_tower, I) && Does(F(I)) == "FollowEntity", "battle-siege.goes-along: seven stand on the left wall, and the written order goes on to work the tower: all of it goes along (" + Does(F(I)) + "; " + State(_tower) + ")");
                        Siege();
                        Breached();
                    }
                    Written("{'do': 'go', 'at': 'left wall'}", can ? "{'do': 'stop'}" : next);
                    Frames(10);
                    ToTheWall(I, 7);
                    Frames(60);
                    _check(Does(F(I)) == "Move" && From(I, 102, 80) < 3 && _lieutenant.Given.Contains(N(I)), "battle-siege.keeps-its-place: seven stand on the left wall, and the written order goes on to a step that " + (can ? "says stop" : "can't be done") + ": the formation keeps the wall (" + Does(F(I)) + ", " + N0(From(I, 102, 80)) + " m from it; " + Lines() + ")");
                }
            }
            private void Written(string first, string second) => Give("{'say': 'yes', 'write': [{'name': 'two steps', 'definition': {'name': 'two steps', 'start': 'a', 'steps': {'a': {'order': " + first + ", 'rules': [{'if': 'seconds_in_step > 3', 'go_on': 'b'}]}, 'b': {'order': " + second + ", 'rules': [{'if': 'seconds_in_step > 200', 'end': true}]}}}}], 'orders': [{'formation': '" + N(I) + "', 'do': 'rules', 'order': 'two steps'}]}");

            /// <summary>No way leads to the ladder's foot yet. A few seconds later there is one, and they go.</summary>
            private void NoPathYet()
            {
                Siege();
                NoEngine.NoPath = true;
                try
                {
                    Give(Orders(Order(I, "'do': 'storm', 'side': 'right'")));
                    Frames(30);
                    double before = From(I, 95, -80);
                    NoEngine.NoPath = false;
                    Frames(100);
                    _check(before > 20 && From(I, 95, -80) < 20 && _lieutenant.Given.Contains(N(I)), "contract, the orders: no way leads to the ladder at first, and then there is one: they are sent there after all (" + N0(before) + " m beside it, then " + N0(From(I, 95, -80)) + "; since " + All0(_lieutenant.Since()) + "; " + Lines() + ")");
                }
                finally { NoEngine.NoPath = false; }
            }

            /// <summary>Defenders told to charge open their own gates, as long as nothing else leads out.</summary>
            private void ChargeFromInside()
            {
                Siege(storming: false);
                MySideTaken t = Give(Orders(Order(I, "'do': 'charge'")));
                Frames(20);
                _check(!Does(F(I)).StartsWith("Charge") && (t.Refused.Concat(Heard.Select(h => h.Text))).Any(l => l.Contains("gate")), "battle-my-sieges.gates-asked: every gate is shut and I say charge: my men would open them themselves, so it isn't given, and I am told why (does " + Does(F(I)) + "; refused " + All0(t.Refused) + "; told " + Lines() + ")");
                Clean("a charge from inside");
                Siege(storming: false);
                Quietly(() => { Set(_leftWall, "IsBreachedWall", true); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });
                Frames(10);
                t = Give(Orders(Order(I, "'do': 'charge'")));
                Frames(20);
                _check(t.Any && Does(F(I)).StartsWith("Charge"), "battle-my-sieges.gates-asked: a wall is breached, so nobody has to open a gate: the charge is given (does " + Does(F(I)) + "; refused " + All0(t.Refused) + "; told " + Lines() + ")");
            }

            // ---------- before the siege ----------

            /// <summary>What the army has brought along: so many of each engine.</summary>
            private sealed class Store : System.Runtime.Remoting.Proxies.RealProxy
            {
                public readonly Dictionary<Type, int> Has = new Dictionary<Type, int>();
                public Store() : base(typeof(IMissionSiegeWeaponsController)) { }
                public override System.Runtime.Remoting.Messaging.IMessage Invoke(System.Runtime.Remoting.Messaging.IMessage msg)
                {
                    var c = (System.Runtime.Remoting.Messaging.IMethodCallMessage)msg;
                    object o = c.MethodName == "GetMaxDeployableWeaponCount" ? (Has.TryGetValue((Type)c.Args[0], out int n) ? n : 0) : (object)null;
                    return new System.Runtime.Remoting.Messaging.ReturnMessage(o, null, 0, c.LogicalCallContext, c);
                }
            }
            private readonly List<DeploymentPoint> _points = new List<DeploymentPoint>();
            private void PointsFor()
            {
                _points.Clear();
                DeploymentPoint Point(float x, float y, DeploymentPoint.DeploymentPointType type, params SynchedMissionObject[] fits)
                {
                    DeploymentPoint p = On<DeploymentPoint>(Put(x, y));
                    Set(p, "Side", _mine.Side); Set(p, "_deploymentPointType", type);
                    var weapons = (System.Collections.IList)Of(typeof(DeploymentPoint), "_weapons").GetValue(p);
                    foreach (SynchedMissionObject w in fits) weapons.Add(w);
                    Set(p, "DeploymentTargetPosition", new Vec3(100, y, 5));
                    _points.Add(p);
                    return p;
                }
                Mangonel Catapult(float x, float y) { Mangonel m = Machine<Mangonel>(Put(x, y), 2); Set(m, "DefaultSide", _mine.Side); return m; }
                Ballista second = Machine<Ballista>(Put(20, -40), 2);
                Set(second, "DefaultSide", _mine.Side);
                Point(50, 0, DeploymentPoint.DeploymentPointType.BatteringRam, _ram);
                Point(50, 80, DeploymentPoint.DeploymentPointType.TowerLadder, _tower);
                Point(20, 30, DeploymentPoint.DeploymentPointType.Ranged, _ballista, Catapult(20, 30));
                Point(20, -40, DeploymentPoint.DeploymentPointType.Ranged, second, Catapult(20, -40));
                var store = new Store();
                store.Has[typeof(BatteringRam)] = 1; store.Has[typeof(SiegeTower)] = 1; store.Has[typeof(Ballista)] = 1; store.Has[typeof(Mangonel)] = 1;
                var places = Bare<SiegeDeploymentHandler>();
                Set(places, "Mission", _m); Set(places, "IsPlayerAttacker", _mine.Side == BattleSideEnum.Attacker);
                foreach (string side in new[] { "_attackerSiegeWeaponsController", "_defenderSiegeWeaponsController" }) Set(places, side, store.GetTransparentProxy());
                Set(places, "AllDeploymentPoints", _points.ToList()); Set(places, "PlayerDeploymentPoints", _points.ToList());
                ((System.Collections.IList)_m.MissionBehaviors).Add(places);
            }
            private List<BattleThing> Offered() => (_lieutenant.Ground?.Things ?? new List<BattleThing>()).Where(t => t.Kind == "engine place").ToList();
            private string OfferedNow() => string.Join("; ", Offered().Select(t => t.Name + " " + t.Side + ": " + t.State + ", " + t.Says));
            private BattleThing At(float x, float y) => Offered().FirstOrDefault(t => Math.Abs(t.X - x) < 1 && Math.Abs(t.Y - y) < 1);
            private MySideTaken PutEngine(string machine, string place) { MySideTaken t = Give("{'say': 'yes', 'place': [{'machine': '" + machine + "', 'at': '" + place + "'}]}"); Frames(10); return t; }

            /// <summary>While I place my men my lieutenant sets engines up on my word, at the places the game offers and out of what the army has.</summary>
            private void EnginePlaces()
            {
                _holds = false;
                Army(false, true, () => { Castle(true); PointsFor(); });
                Heard.Clear();
                Frames(20);
                BattleThing ram = At(50, 0), tower = At(50, 80), a = At(20, 30), b = At(20, -40);
                _check(Offered().Count == 4 && ram != null && tower != null && a != null && b != null && Offered().All(t => t.Name.StartsWith("engine place ")) && Offered().Select(t => t.Name).Distinct().Count() == 4, "contract, before the siege: the four places the game offers for engines are named (" + OfferedNow() + "; there " + _lieutenant.There + ", fight " + _lieutenant.Fight + "; " + _out + ")");
                if (ram == null || tower == null || a == null || b == null) return;
                _check(ram.Side == "middle" && tower.Side == "left" && a.Side == null && b.Side == null && a.State == "empty" && (a.Says ?? "").Contains("ballista") && a.Says.Contains("catapult") && (ram.Says ?? "").Contains("ram"), "contract, before the siege: a side only for the ram and the tower; what stands there, and what fits (" + OfferedNow() + ")");
                MySideTaken t = PutEngine("ballista", a.Name);
                _check(t.Any && _points[2].DeployedWeapon is Ballista && At(20, 30)?.State == "ballista", "battle-my-sieges.engines-before: a ballista at the third place: it stands there, and the place says so (" + _points[2].DeployedWeapon?.GetType().Name + "; " + OfferedNow() + "; refused " + All0(t.Refused) + ")");
                t = PutEngine("ballista", b.Name);
                _check(t.Given.Count == 0 && t.Refused.Count == 1 && _points[3].DeployedWeapon == null && t.Refused.Any(l => l.Contains(a.Name)), "contract, before the siege: a second one, and the army has only one: refused, with where that one stands (" + All0(t.Refused) + ")");
                _check(!t.Any, "contract, what is taken: nothing of that answer was given, so nothing is said to have been (Any)");
                t = PutEngine("catapult", ram.Name);
                _check(t.Given.Count == 0 && t.Refused.Count == 1 && _points[0].DeployedWeapon == null && t.Refused.Any(l => l.Contains("ram")), "contract, before the siege: a catapult where the ram goes: refused, with what fits there (" + All0(t.Refused) + ")");
                var steps = new List<string>();
                _points[2].OnDeployOrDisband += p => steps.Add(p.DeployedWeapon?.GetType().Name ?? "nothing");
                t = PutEngine("catapult", a.Name);
                _check(t.Any && _points[2].DeployedWeapon is Mangonel && steps.SequenceEqual(new[] { "nothing", "Mangonel" }), "contract, before the siege: a catapult in the ballista's stead, which is taken down first: it stands there now (" + string.Join(", ", steps) + "; " + _points[2].DeployedWeapon?.GetType().Name + "; refused " + All0(t.Refused) + ")");
                t = PutEngine("ballista", b.Name);
                _check(t.Any && _points[3].DeployedWeapon is Ballista, "contract, before the siege: the ballista went back to those left, so it can stand at the other place (" + _points[3].DeployedWeapon?.GetType().Name + "; refused " + All0(t.Refused) + ")");
                t = PutEngine("ballista", b.Name);
                _check(t.Refused.Count == 0 && _points[3].DeployedWeapon is Ballista, "contract, before the siege: the same once more: nothing is refused, it stands there already (" + All0(t.Given) + ")");
                t = PutEngine("none", b.Name);
                _check(_points[3].DeployedWeapon == null && (At(20, -40)?.State ?? "").StartsWith("empty"), "contract, before the siege: \"none\" takes away what stands there (" + _points[3].DeployedWeapon?.GetType().Name + "; " + OfferedNow() + ")");
                foreach (var (machine, place) in new[] { ("ballista", "engine place 9"), ("ballista", "left wall"), ("dragon", a.Name) })
                {
                    t = PutEngine(machine, place);
                    _check(t.Given.Count == 0 && t.Refused.Count == 1 && _points[2].DeployedWeapon is Mangonel, "contract, before the siege: " + machine + " at " + place + ": refused, and what stands stays (" + All0(t.Refused) + ")");
                }
                Set(_m, "_missionMode", MissionMode.Battle); Set(_m, "IsDeploymentFinished", true);
                Frames(20);
                t = PutEngine("ram", ram.Name);
                _check(t.Given.Count == 0 && t.Refused.Count == 1 && _points[0].DeployedWeapon == null && Offered().Count == 0, "contract, before the siege: the siege has begun: no engine is set up any more, and no place is offered (" + All0(t.Refused) + "; " + OfferedNow() + ")");
                Clean("placing engines");
                // in another lord's army it isn't mine to say
                Army(false, false, () => { Castle(true); PointsFor(); });
                Frames(20);
                t = PutEngine("ballista", "engine place 3");
                _check(t.Given.Count == 0 && t.Refused.Count == 1 && _points.All(p => p.DeployedWeapon == null), "contract, before the siege: in another lord's army no engine is set up on my word (" + All0(t.Refused) + ")");
            }

            // ---------- the engine ----------

            private void Engines()
            {
                Siege();
                Heard.Clear();
                MySideTaken t = Give("{'say': 'yes', 'engines': [{'engine': 'ballista', 'aim': 'their infantry'}]}");
                Frames(10);
                _check(t.Any && Aims().Contains("their infantry"), "battle-my-sieges.engines: on my word the ballista shoots at their infantry (" + AimsNow() + "; " + Aims() + "; " + AimsNow() + "; given " + All0(t.Given) + "; refused " + All0(t.Refused) + "; " + Has() + ")");
                foreach (string end in new[] { "free", "stop", "the battle is decided" })
                {
                    Siege();
                    string game = Aims();
                    Give("{'say': 'yes', 'engines': [{'engine': 'ballista', 'aim': 'their infantry'}]}");
                    Frames(10);
                    bool ours = Aims() != game && Aims().Contains("their infantry");
                    if (end == "free") Give("{'say': 'yes', 'engines': [{'engine': 'ballista', 'free': true}]}"); else if (end == "stop") StopNow("I said stop"); else _lieutenant.OnMissionResultReady(null);
                    Frames(10);
                    _check(ours && (end == "the battle is decided" || Aims() == game) && _ballista.ForcedUse, "contract, men and machines: the engine's order ends with " + end + ": the game aims it again (" + (ours ? "" : "it was never ours; ") + game + ", then " + Aims() + ")");
                }
                // I work it myself
                Siege();
                Quietly(() => { Set(_ballista.PilotStandingPoint, "_userAgent", _me); Marshal.WriteInt32((IntPtr)(long)((UIntPtr)Of(typeof(Agent), "_controllerTypePointer").GetValue(_me)).ToUInt64(), (int)AgentControllerType.Player); });
                string was = Aims();
                t = Give("{'say': 'yes', 'engines': [{'engine': 'ballista', 'aim': 'their infantry'}]}");
                Frames(10);
                _check(_ballista.PilotAgent == _me && !Aims().Contains("their infantry"), "battle-my-sieges.engines: the engine I work myself is mine alone: nothing of ours aims it (pilot " + (_ballista.PilotAgent == _me ? "me" : "not me") + "; " + was + ", then " + Aims() + "; refused " + All0(t.Refused) + ")");
            }

        }
    }
}
