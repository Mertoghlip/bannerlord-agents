using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using System.Runtime.Serialization;
using BannerlordAgents;
using BannerlordAgents.Battle;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Whose men they are, on the game's own Team, Formation and OrderController (ontology/contracts/battle-lieutenant.md, sections 9 and 13): which formations my lieutenant's orders touch at all, my own orders through
        /// the game's order menu in the same frame, my bodyguards, a stop, my fall and the end. Every setter the game has for a formation is listened to. The engine is a stand-in that answers nothing; men stand where the
        /// check puts them. Written from the entries and the contract alone. In a domain of its own that finds the game's DLLs in the install (read only, no game started).
        /// </summary>
        private static void MyFormationsUnitTests(string root)
        {
            AppDomain own = AppDomain.CreateDomain("my own formations", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (MyFormationsUnit)own.CreateInstanceAndUnwrap(typeof(MyFormationsUnit).Assembly.FullName, typeof(MyFormationsUnit).FullName);
                foreach (string line in bench.Run(Path.Combine(root, "my-formations"))) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    internal sealed partial class MyFormationsUnit : MarshalByRefObject
    {
        private readonly List<string> _lines = new List<string>();
        public override object InitializeLifetimeService() => null;

        public string[] Run(string dir)
        {
            InstalledGame.Find();
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Go(dir);
            return _lines.ToArray();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void Go(string dir)
        {
            try { new Field(Check, dir).Run(); }
            catch (Exception e) { Check(false, "contract: my formations could be tried on the game's own types (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
        }
        private void Check(bool ok, string what) => _lines.Add((ok ? "+" : "-") + what);

        /// <summary>The engine: a flat field, 5 m high, on which men can stand and walk everywhere. Whatever else it is asked, it answers nothing.</summary>
        private sealed partial class NoEngine : RealProxy
        {
            public NoEngine(Type t) : base(t) { }
            public static Func<Vec2, bool> Zone;                                                       // where I may set my men down; null: everywhere
            public static bool NoRoom;                                                                 // nobody can stand anywhere
            public static bool NoPath;                                                                 // no way leads anywhere
            public static List<string> Asked;   // what it is asked, while somebody listens
            public static readonly Dictionary<UIntPtr, Vec2> Goes = new Dictionary<UIntPtr, Vec2>();   // who walks, and how fast over the field
            public override IMessage Invoke(IMessage msg)
            {
                var c = (IMethodCallMessage)msg;
                Type r = ((MethodInfo)c.MethodBase).ReturnType;
                object o = r.IsValueType && r != typeof(void) ? Activator.CreateInstance(r) : null;
                string name = c.MethodName;
                object[] args = c.Args;
                var ground = new TaleWorlds.Library.PathFaceRecord(1, 1, 1);
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] is TaleWorlds.Library.PathFaceRecord && ((MethodInfo)c.MethodBase).GetParameters()[i].ParameterType.IsByRef) args[i] = ground;
                    if (args[i] is TaleWorlds.Engine.WorldPosition w && name.StartsWith("WorldPosition"))
                    {
                        object at = w;
                        foreach (FieldInfo f in typeof(TaleWorlds.Engine.WorldPosition).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                            if (f.FieldType == typeof(UIntPtr) && f.Name.IndexOf("NavMesh", StringComparison.OrdinalIgnoreCase) >= 0) f.SetValue(at, new UIntPtr(7));
                            else if (f.FieldType == typeof(TaleWorlds.Engine.ZValidityState)) f.SetValue(at, TaleWorlds.Engine.ZValidityState.Valid);
                            else if (f.FieldType == typeof(Vec3) && f.Name.IndexOf("position", StringComparison.OrdinalIgnoreCase) >= 0) { Vec3 v = (Vec3)f.GetValue(at); v.z = 5; f.SetValue(at, v); }
                        args[i] = at;
                    }
                    if (args[i] is float && ((MethodInfo)c.MethodBase).GetParameters()[i].ParameterType.IsByRef && name.Contains("Height")) args[i] = 5f;
                }
                if (r == typeof(float) && name.Contains("Height") && !name.Contains("Water")) o = 5f;
                if (r == typeof(UIntPtr) && name.Contains("Navigation")) o = new UIntPtr(7);
                if (r == typeof(TaleWorlds.Library.PathFaceRecord)) o = ground;
                if (r == typeof(bool) && (name == "GetHeightAtPoint" || name.StartsWith("DoesPathExist") && !NoPath || name.Contains("PathDistance") || name.Contains("IsPositionInside") || name == "IsAnyFaceWithId")) o = true;
                if (r == typeof(bool) && name.Contains("IsPositionInside") && name.Contains("Deployment") && Zone != null) { Vec2[] p = args.Select(a => a is Vec2 v ? v : a is Vec3 v3 ? v3.AsVec2 : (Vec2?)null).Where(v => v != null).Select(v => v.Value).ToArray(); if (p.Length > 0) o = Zone(p[p.Length - 1]); }
                if (r == typeof(bool) && name == "HasDeploymentBoundaries" && Zone != null) o = true;
                if (NoRoom)
                {
                    if (r == typeof(UIntPtr) && name.Contains("Navigation")) o = UIntPtr.Zero;
                    if (r == typeof(TaleWorlds.Library.PathFaceRecord)) o = TaleWorlds.Library.PathFaceRecord.NullFaceRecord;
                    for (int i = 0; i < args.Length; i++)
                    {
                        if (args[i] is TaleWorlds.Library.PathFaceRecord) args[i] = TaleWorlds.Library.PathFaceRecord.NullFaceRecord;
                        if (args[i] is TaleWorlds.Engine.WorldPosition bad && name.StartsWith("WorldPosition")) { object at = bad; foreach (FieldInfo f in typeof(TaleWorlds.Engine.WorldPosition).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)) if (f.FieldType == typeof(UIntPtr) && f.Name.IndexOf("NavMesh", StringComparison.OrdinalIgnoreCase) >= 0) f.SetValue(at, UIntPtr.Zero); args[i] = at; }
                    }
                }
                if (r == typeof(Vec2) && name.StartsWith("GetLastPoint")) o = args.OfType<Vec2>().LastOrDefault();
                if (r == typeof(float) && name.StartsWith("GetTotal")) o = 100f;
                if (name == "IsEnemy") o = !args[1].Equals(args[2]);
                if (args.Length > 0 && args[0] is UIntPtr who && Goes.TryGetValue(who, out Vec2 v2) && v2.Length > 0)   // a man who walks: over the field as such, forward as seen by himself
                {
                    if (r == typeof(Vec3) && name.Contains("Velocity")) o = new Vec3(v2.x, v2.y);
                    if (r == typeof(Vec2) && name.Contains("Velocity")) o = new Vec2(0, v2.Length);
                    if (name == "GetRotationFrame") { MatrixFrame at = MatrixFrame.Identity; at.rotation.f = new Vec3(v2.x / v2.Length, v2.y / v2.Length); at.rotation.s = new Vec3(at.rotation.f.y, -at.rotation.f.x); args[1] = at; }
                }
                if (args.Length > 0 && args[0] is UIntPtr thing) OfThings(thing, name, args, ref o);
                if (Asked != null) { string line = name + " -> " + (o ?? "nothing"); if (!Asked.Contains(line)) Asked.Add(line); }
                return new ReturnMessage(o, args, args.Length, c.LogicalCallContext, c);
            }
        }

        private sealed partial class Field
        {
            private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            private readonly Action<bool, string> _check;
            private Mission _m;
            private Team _mine, _theirs;
            private bool _machines;                                                  // machines stand on this field: the game's own part for them runs along
            private bool _holds;                                                     // I hold a castle, they storm it
            private int _no = 1;
            private static readonly List<string> Calls = new List<string>();          // every setter of a formation that was called: "Infantry SetMovementOrder Charge"
            private static bool _quiet;                                              // my own hand and the check's own doings aren't written down

            public Field(Action<bool, string> check, string dir) { _check = check; _dir = dir; }
            private readonly string _dir;

            // ---------- the game, bare ----------

            private static T Bare<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
            private static FieldInfo Of(Type t, string name)
            {
                for (Type x = t; x != null; x = x.BaseType)
                {
                    FieldInfo f = x.GetField(name, All | BindingFlags.DeclaredOnly) ?? x.GetField("<" + name + ">k__BackingField", All | BindingFlags.DeclaredOnly);
                    if (f != null) return f;
                }
                throw new MissingFieldException(t.Name, name);
            }
            private static void Set(object o, string name, object v) => Of(o as Type ?? o.GetType(), name).SetValue(o is Type ? null : o, v);

            private static bool Skip() => false;
            private static bool Nothing(ref object __result) { __result = null; return false; }
            private static readonly HashSet<Agent> Beasts = new HashSet<Agent>();
            private static bool Human(Agent __instance, ref AgentFlag __result) { __result = Beasts.Contains(__instance) ? AgentFlag.Mountable : AgentFlag.IsHumanoid; return false; }
            private static Func<Vec3, bool> Reach;                                    // what the engines on this field can hit; null: the game's own reckoning
            private static bool Reaches(Vec3 __0, ref bool __result) { if (Reach == null) return true; __result = Reach(__0); return false; }
            private static bool ReachesHim(Agent __0, ref bool __result) { if (Reach == null) return true; __result = Reach(__0.Position); return false; }
            private static bool Raises(ref float __result) { if (Reach == null) return true; __result = 0.3f; return false; }
            private static readonly HashSet<MissionEquipment> Bows = new HashSet<MissionEquipment>();
            private static bool Shoots(MissionEquipment __instance, ref bool __result) { __result = Bows.Contains(__instance); return false; }
            private static bool Place(Agent __instance, ref TaleWorlds.Engine.WorldPosition __result) { __result = new TaleWorlds.Engine.WorldPosition(Mission.Current.Scene, new UIntPtr(7), __instance.Position, true); return false; }
            private static System.Collections.ArrayList Active;   // the modules the game says are switched on
            private static Type OfModules(string name) => Assembly.Load("TaleWorlds.ModuleManager").GetType("TaleWorlds.ModuleManager." + name, true);
            private static bool Modules(MethodBase __originalMethod, ref object __result)
            {
                var list = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(OfModules("ModuleInfo")));
                foreach (object o in Active ?? new System.Collections.ArrayList()) list.Add(o);
                Type wants = ((MethodInfo)__originalMethod).ReturnType;
                __result = wants.IsInstanceOfType(list) ? list : Activator.CreateInstance(wants, list);
                return false;
            }
            private static bool Counted(ref bool __result) { __result = false; return false; }
            private static void Moved(Formation __instance, MethodBase __originalMethod, object[] __args)
            {
                if (_quiet) return;
                if (_now != null && __instance.Team == _now._mine && !_now.May(__instance)) _now._touched.Add(__instance.FormationIndex + " " + __originalMethod.Name + " " + string.Join(" ", (__args ?? new object[0]).Select(a => a is MovementOrder m ? m.OrderEnum.ToString() : a?.ToString() ?? "null")));
                if (__originalMethod.Name == "SetControlledByAI" && true.Equals(__args[0]) && _now != null) _now._ai = NameOf(__instance) + (__instance.IsAIControlled ? " (already the AI's)" : "") + " by " + string.Join(" < ", new System.Diagnostics.StackTrace(1, false).GetFrames().Take(9).Select(f => f.GetMethod()?.DeclaringType?.Name + "." + f.GetMethod()?.Name));
                Calls.Add(NameOf(__instance) + " " + __originalMethod.Name + " " + string.Join(" ", (__args ?? new object[0]).Select(a => a is MovementOrder m ? m.OrderEnum.ToString() : a is Formation f ? NameOf(f) : a?.ToString() ?? "null"))
                    + (__instance.CountOfUnits == 0 ? " (nobody in it)" : ""));
            }
            private static void Joined(Agent __instance, Formation value) { if (!_quiet) Calls.Add((value == null ? "none" : NameOf(value)) + " takes a man of " + (__instance.Formation == null ? "none" : NameOf(__instance.Formation))); }
            private static string NameOf(Formation f) => (f.Team != null && f.Team == Mission.Current?.PlayerTeam ? "" : "their ") + f.FormationIndex;

            private static Field _now;
            private string _ai;
            private static bool _engine;
            private static void Engine()
            {
                if (_engine) return;
                _engine = true;
                foreach (FieldInfo f in typeof(Agent).Assembly.GetType("TaleWorlds.MountAndBlade.MBAPI").GetFields(All)) if (f.FieldType.IsInterface && f.GetValue(null) == null) f.SetValue(null, new NoEngine(f.FieldType).GetTransparentProxy());
                foreach (FieldInfo f in typeof(TaleWorlds.Engine.Scene).Assembly.GetType("TaleWorlds.Engine.EngineApplicationInterface").GetFields(All)) if (f.FieldType.IsInterface && f.GetValue(null) == null) f.SetValue(null, new NoEngine(f.FieldType).GetTransparentProxy());
                foreach (FieldInfo f in typeof(TaleWorlds.DotNet.NativeObject).Assembly.GetType("TaleWorlds.DotNet.LibraryApplicationInterface").GetFields(All)) if (f.FieldType.IsInterface && f.GetValue(null) == null) f.SetValue(null, new NoEngine(f.FieldType).GetTransparentProxy());
                var h = new Harmony("smoketest.my-formations");
                void Stub(MethodBase m, string with, bool after = false) { if (m == null) throw new MissingMethodException("nothing to stand in for: " + with); var p = new HarmonyMethod(typeof(Field).GetMethod(with, All)); h.Patch(m, prefix: p); }
                Stub(typeof(Agent).GetMethod("GetAgentFlags"), "Human");
                Stub(AccessTools.Method(typeof(Agent), "ForceUpdateCachedAndFormationValues"), "Skip");
                Stub(AccessTools.Method(typeof(Agent), "GetWorldPosition"), "Place");
                foreach (string s in new[] { "OnDeploymentStateChangedAux", "ToggleDeploymentPointVisibility", "ToggleWeaponVisibility" }) Stub(AccessTools.Method(typeof(DeploymentPoint), s), "Skip");   // what is seen of it
                Stub(AccessTools.Method(typeof(TeamAIComponent), "ResetTactic"), "Skip"); Stub(AccessTools.Method(typeof(TacticComponent), "SetDefaultBehaviorWeights"), "Skip");   // what the game's own AI thinks up is the game's business
                Stub(AccessTools.Method(typeof(RangedSiegeWeapon), "CanShootAtPoint"), "Reaches"); Stub(AccessTools.Method(typeof(RangedSiegeWeapon), "CanShootAtAgent"), "ReachesHim"); Stub(AccessTools.Method(typeof(RangedSiegeWeapon), "GetTargetReleaseAngle"), "Raises");
                Stub(AccessTools.Method(OfModules("ModuleHelper"), "GetActiveModules"), "Modules");
                Stub(AccessTools.Method(typeof(TaleWorlds.MountAndBlade.ComponentInterfaces.BattleBannerBearersModel), "GetFormationBanner"), "Nothing");
                Stub(typeof(MissionEquipment).GetMethod("ContainsNonConsumableRangedWeaponWithAmmo"), "Shoots");
                foreach (string s in new[] { "CacheMovementSpeedOfUnits", "CacheFormationIntegrityData" }) Stub(AccessTools.Method(typeof(Formation), s), "Skip");   // how fast and how tidy they are: the engine's business
                foreach (string s in new[] { "ContainsShield", "ContainsSpear", "ContainsThrownWeapon", "ContainsMeleeWeapon" }) Stub(typeof(MissionEquipment).GetMethod(s), "Counted");
                foreach (string s in new[] { "SetMovementOrder", "SetFacingOrder", "SetArrangementOrder", "SetFormOrder", "SetRidingOrder", "SetFiringOrder", "SetControlledByAI", "SetTargetFormation", "SetPositioning" }) Stub(AccessTools.Method(typeof(Formation), s), "Moved");
                Stub(AccessTools.PropertySetter(typeof(Agent), "Formation"), "Joined");
                var models = Bare<MissionGameModels>();
                Set(typeof(MissionGameModels), "Current", models);
                Set(models, "BattleBannerBearersModel", Bare<MultiplayerBattleBannerBearersModel>());
            }

            private Agent Man(Team team, FormationClass kind, float x, float y, bool hero = false)
            {
                var a = Bare<Agent>();
                foreach (FieldInfo f in typeof(Agent).GetFields(All))
                    if (f.FieldType == typeof(UIntPtr) && !f.IsStatic && f.Name.EndsWith("Pointer"))
                    {
                        IntPtr p = Marshal.AllocHGlobal(64);
                        for (int i = 0; i < 64; i += 8) Marshal.WriteInt64(p, i, 0);
                        f.SetValue(a, new UIntPtr((ulong)p.ToInt64()));
                    }
                Set(a, "_pointer", new UIntPtr(100000u + (uint)_no));   // by this the engine knows him
                Marshal.WriteInt32((IntPtr)(long)((UIntPtr)Of(typeof(Agent), "_statePointer").GetValue(a)).ToUInt64(), (int)AgentState.Active);
                var at = (IntPtr)(long)((UIntPtr)Of(typeof(Agent), "_positionPointer").GetValue(a)).ToUInt64();
                Marshal.Copy(new[] { x, y, 5f, 0f }, 0, at, 4);
                var c = Bare<CharacterObject>();
                if (hero) Set(c, "_heroObject", Bare<Hero>());
                Set(a, "_character", c); Set(a, "_name", Activator.CreateInstance(Of(typeof(Agent), "_name").FieldType, "man " + _no, null)); Set(a, "Index", _no); Set(a, "_creationIndex", _no++); Set(a, "Mission", _m); Set(a, "Team", team);
                Set(a, "_components", new MBList<AgentComponent>()); Set(a, "_health", 100f); Set(a, "HealthLimit", 100f); Set(a, "BaseHealthLimit", 100f); Set(a, "Monster", Bare<Monster>());
                var kit = new MissionEquipment();
                Set(a, "Equipment", kit);
                if (kind == FormationClass.Ranged) Bows.Add(kit);
                foreach (var (o, list) in new (object, string)[] { (_m, "_activeAgents"), (_m, "_allAgents"), (team, "_activeAgents"), (team, "_teamAgents") }) ((System.Collections.IList)Of(o.GetType(), list).GetValue(o)).Add(a);
                return a;
            }

            private Team Side(BattleSideEnum side)
            {
                var t = Bare<Team>();
                Set(t, "Mission", _m); Set(t, "Side", side);
                Set(t, "MBTeam", Activator.CreateInstance(Of(typeof(Team), "MBTeam").FieldType, All, null, new object[] { _m, side == BattleSideEnum.Attacker ? 0 : 1 }, null));
                typeof(Team).GetMethod("Initialize", All).Invoke(t, null);
                return t;
            }

            private void Fresh()
            {
                _quiet = true;
                _m = Bare<Mission>();
                Set(typeof(Mission), "_current", _m);
                foreach (FieldInfo f in typeof(Mission).GetFields(All)) if (!f.IsStatic && f.GetValue(_m) == null && f.FieldType.IsGenericType && f.FieldType.GetConstructor(Type.EmptyTypes) != null) f.SetValue(_m, Activator.CreateInstance(f.FieldType));
                foreach (string list in new[] { "_activeAgents", "_allAgents" }) { Type t = Of(typeof(Mission), list).FieldType; Set(_m, list, Activator.CreateInstance(t, All, null, new object[] { 256 }, null)); }
                var teams = Bare<Mission.TeamCollection>();
                Set(_m, "Teams", teams);
                foreach (string part in new[] { "InputManager", "_inputManager" })   // a keyboard on which nobody presses a key
                    try { Type t = Of(typeof(Mission), part).FieldType; Set(_m, part, t.IsInterface ? new NoEngine(t).GetTransparentProxy() : FormatterServices.GetUninitializedObject(t)); } catch (MissingFieldException) { }
                foreach (FieldInfo f in typeof(TaleWorlds.InputSystem.Input).GetFields(All)) if (f.IsStatic && f.FieldType.IsInterface && f.GetValue(null) == null) f.SetValue(null, new NoEngine(f.FieldType).GetTransparentProxy());
                var scene = Bare<TaleWorlds.Engine.Scene>();
                for (Type t = typeof(TaleWorlds.Engine.Scene); t != null; t = t.BaseType) foreach (FieldInfo f in t.GetFields(All | BindingFlags.DeclaredOnly)) if (!f.IsStatic && f.FieldType == typeof(UIntPtr)) f.SetValue(scene, new UIntPtr(1));
                GC.SuppressFinalize(scene);
                Set(_m, "Scene", scene);
                foreach (string part in new[] { "DeploymentPlan", "_deploymentPlan" })   // my zone: all of the field
                    try { Type t = Of(typeof(Mission), part).FieldType; if (t.IsInterface) Set(_m, part, new NoEngine(t).GetTransparentProxy()); } catch (MissingFieldException) { }
                Type edge = Of(typeof(Mission), "Boundaries").FieldType;
                ConstructorInfo make = edge.GetConstructors(All).OrderBy(x => x.GetParameters().Length).First();
                Set(_m, "Boundaries", make.Invoke(make.GetParameters().Select(x => x.ParameterType == typeof(Mission) ? (object)_m : null).ToArray()));
                Set(_m, "MissionTeamAIType", Mission.MissionTeamAITypeEnum.FieldBattle);
                Set(_m, "MissionTimeTracker", Activator.CreateInstance(Of(typeof(Mission), "MissionTimeTracker").FieldType, All, null, new object[0], null));
                _mine = Side(_holds ? BattleSideEnum.Defender : BattleSideEnum.Attacker); _theirs = Side(_holds ? BattleSideEnum.Attacker : BattleSideEnum.Defender);
                Set(teams, "_playerTeam", _mine);
                Set(teams, "_mission", _m); Set(teams, "Attacker", _holds ? _theirs : _mine); Set(teams, "Defender", _holds ? _mine : _theirs); Set(teams, "PlayerEnemy", _theirs);
                Set(teams, "_items", new[] { _mine, _theirs, null, null }); Set(teams, "_size", 2);
                Calls.Clear();
                _quiet = false;
            }

            // ---------- my army, my lieutenant and my hand ----------

            private BattleMine _lieutenant;
            private string _lieutenantFolder;
            private bool _roomThere;                                       // the battle room runs beside this battle
            private Agent _me;
            private readonly Dictionary<FormationClass, string> _name = new Dictionary<FormationClass, string>();
            private Exception _out;
            private readonly List<string> _touched = new List<string>();   // setters called on a formation of mine that it had neither now nor when this frame began
            private readonly HashSet<string> _had = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private Dictionary<int, string> _names = new Dictionary<int, string>();
            private readonly Dictionary<string, int> _letGo = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);   // just given back: for two frames he may still tell them to stand where they are, unless my hand comes first
            private string _once;                                          // my words named this one for a single order

            private Formation F(FormationClass k) => _mine.GetFormation(k);
            private string N(FormationClass k) => _names.TryGetValue((int)k, out string n) ? n : "?";
            private static string Q(string n) => "\"" + n + "\"";
            private bool May(Formation f) => _names.TryGetValue(f.Index, out string n) && (_had.Contains(n) || (_lieutenant?.Given ?? new List<string>()).Any(g => string.Equals(g, n, StringComparison.OrdinalIgnoreCase)) || n == _once);
            private void Quietly(Action a) { bool was = _quiet; _quiet = true; try { a(); } finally { _quiet = was; } }

            private void Army(bool fight = true, bool general = true, Action castle = null)
            {
                _now = null;
                Fresh();
                Quietly(() => Soldiers(general));
                if (castle != null) Quietly(castle);
                var o = new BattleOptions { Lieutenant = MyLevel.Orders };
                var about = castle != null ? new BattleAbout { Kind = "siege", Siege = true, Side = _mine.Side == BattleSideEnum.Attacker ? "attacker" : "defender", Realm = "Gondor" } : new BattleAbout { Kind = "field battle", Side = "attacker", Realm = "Gondor" };
                _lieutenantFolder = _roomThere ? Path.Combine(_dir, "b" + _no, "20261225-150000") : Path.Combine(_dir, "b" + _no);
                if (_roomThere) { _room = Path.GetDirectoryName(_lieutenantFolder); Directory.CreateDirectory(_lieutenantFolder); Alive(); }
                var channel = _roomThere ? new BattleChannel("20261225-150000", "", 15, Path.Combine(_dir, "b" + _no), "", x => BattleAnswers.Read(x, mine: true)) : new BattleChannel(_lieutenantFolder, "20261225-150000", 15, "", "", x => BattleAnswers.Read(x, mine: true));
                _lieutenant = new BattleMine(o, MyLevel.Orders, about, channel);
                Set(_lieutenant, "Mission", _m);
                Set(_m, "_missionMode", fight ? MissionMode.Battle : MissionMode.Deployment);
                Set(_m, "IsDeploymentFinished", fight);
                Calls.Clear(); _touched.Clear(); _had.Clear(); _letGo.Clear(); _out = null; _once = null; _names = new Dictionary<int, string>();
                Frames(10);
                if (_lieutenant.There) Quietly(() => { foreach (BattleFormation f in _lieutenant.Moment(true).Own) _names[f.Slot] = f.Name; });
                _now = this;
            }

            /// <summary>Both armies as they stand at the start: mine in five formations and I beside them, theirs in two.</summary>
            private void Soldiers(bool general)
            {
                foreach (var (kind, n, y) in new[] { (FormationClass.Infantry, 20, 0f), (FormationClass.Ranged, 12, 60f), (FormationClass.Cavalry, 10, 120f), (FormationClass.HeavyInfantry, 8, 180f), (FormationClass.Bodyguard, 5, 220f) })
                    for (int i = 0; i < n; i++) Man(_mine, kind, i, y).Formation = F(kind);
                for (int i = 0; i < 20; i++) Man(_theirs, FormationClass.Infantry, 200 + i, 0).Formation = _theirs.GetFormation(FormationClass.Infantry);
                for (int i = 0; i < 10; i++) Man(_theirs, FormationClass.Ranged, 220 + i, 30).Formation = _theirs.GetFormation(FormationClass.Ranged);
                TheOthers();
                _me = Man(_mine, FormationClass.Infantry, -10, 0, true);
                Set(_m, "_mainAgent", _me);
                Set(_mine, "IsPlayerGeneral", general);
                foreach (Formation f in _mine.FormationsIncludingSpecialAndEmpty) f.SetControlledByAI(false);
                foreach (string field in new[] { "_captain", "Captain" }) try { Set(F(I), field, _mine.ActiveAgents.First(a => a.Formation == F(I))); break; } catch (MissingFieldException) { }
            }

            private void Frames(int n = 1)
            {
                for (; n > 0; n--)
                {
                    Set(_m, "_cachedMissionTime", _m.CurrentTime + 0.1f);
                    _had.Clear();
                    foreach (string g in _lieutenant.Given ?? new List<string>()) _had.Add(g);
                    foreach (string g in _letGo.Keys.ToList()) { _had.Add(g); if (--_letGo[g] <= 0) _letGo.Remove(g); }
                    if (_machines) Quietly(Machines);
                    try { _lieutenant.OnMissionTick(0.1f); } catch (Exception e) { _out = _out ?? e; }
                }
            }

            private MySideTaken Give(string json, double before = 0) => LettingGo(() => _lieutenant.Take(BattleAnswers.Read(json.Replace('\'', '"'), mine: true), _lieutenant.T - before));
            private void StopNow(string why) => LettingGo(() => { _lieutenant.Stop(why); return 0; });
            private T LettingGo<T>(Func<T> what)
            {
                List<string> before = _lieutenant.Given ?? new List<string>();
                T r = what();
                foreach (string g in before) if (!(_lieutenant.Given ?? new List<string>()).Contains(g)) _letGo[g] = 2;
                return r;
            }
            private string Order(FormationClass k, string rest) => "{'formation': '" + N(k) + "', " + rest + "}";
            /// <summary>Where they stand now, as an answer names it.</summary>
            private string Here(FormationClass k) { double[] at = _lieutenant.Moment(true).Own.First(f => f.Slot == (int)k).At; return "[" + at[0].ToString(CultureInfo.InvariantCulture) + ", " + at[1].ToString(CultureInfo.InvariantCulture) + "]"; }
            /// <summary>Their infantry stands somewhere else now.</summary>
            private void TheirsTo(float x, float y) => Quietly(() =>
            {
                Formation f = _theirs.GetFormation(I);
                int i = 0;
                f.ApplyActionOnEachUnit(a => { Marshal.Copy(new[] { x + i++, y, 5f, 0f }, 0, (IntPtr)(long)((UIntPtr)Of(typeof(Agent), "_positionPointer").GetValue(a)).ToUInt64(), 4); });
                f.OnUnitAddedOrRemoved();
            });
            private string Orders(params string[] orders) => "{'say': 'yes', 'orders': [" + string.Join(", ", orders) + "]}";
            /// <summary>I give an order in the game's own order menu.</summary>
            private void Hand(OrderType what, params FormationClass[] who) => Quietly(() =>
            {
                foreach (FormationClass k in who) _letGo.Remove(N(k));
                OrderController c = _mine.PlayerOrderController;
                c.ClearSelectedFormations();
                foreach (FormationClass k in who) c.SelectFormation(F(k));
                c.SetOrder(what);
            });
            private static string Does(Formation f) => f.GetReadonlyMovementOrderReference().OrderEnum.ToString();
            private static List<string> On(FormationClass k) => Calls.Where(c => c.StartsWith(k + " ")).ToList();
            private string All0(IEnumerable<string> l) { string[] a = l.ToArray(); return a.Length == 0 ? "none" : string.Join(" | ", a.Take(6)) + (a.Length > 6 ? " and " + (a.Length - 6) + " more" : ""); }
            private string Has() => "has " + string.Join(", ", _lieutenant.Given) + (_out == null ? "" : "; threw " + _out.GetType().Name + ": " + _out.Message);
            private void Clean(string where) => _check(_touched.Count == 0 && _out == null && !Calls.Any(AiOn), "battle-lieutenant.whose-men: " + where + ": the game was asked to do nothing with any formation of mine it didn't have, and its AI was never switched on (touched: " + All0(_touched) + "; " + Has() + ")");

            /// <summary>The game itself does it for a formation whose last man has left; there is nobody to lead.</summary>
            private static bool AiOn(string call) => call.Contains("SetControlledByAI True") && !call.EndsWith("(nobody in it)");

            private static readonly FormationClass I = FormationClass.Infantry, R = FormationClass.Ranged, C = FormationClass.Cavalry, H = FormationClass.HeavyInfantry, G = FormationClass.Bodyguard;

            public void Run()
            {
                Set(typeof(Mission), "_current", Bare<Mission>());   // the game's orders ask it for the time as soon as they are first named
                Engine();
                new Harmony("smoketest.late-places").Patch(AccessTools.Method(typeof(BattleMyMen), "Told"), postfix: new HarmonyMethod(typeof(Field).GetMethod("HearsHere", All)));   // before anything asks for it: a method already in use can't be listened to any more
                AppDomain.CurrentDomain.FirstChanceException += (o, e) =>   // the lieutenant guards itself and only writes that something failed; where, is needed here
                {
                    if (_now2 || _seen.Count > 12) return;
                    _now2 = true;
                    try { string at = e.Exception.GetType().Name + ": " + e.Exception.Message + " " + string.Join(" < ", new System.Diagnostics.StackTrace(1, false).GetFrames().Take(7).Select(f => f.GetMethod()?.DeclaringType?.Name + "." + f.GetMethod()?.Name)); if (!_seen.Contains(at)) _seen.Add(at); } catch (Exception) { }
                    _now2 = false;
                };
                foreach (Action part in new Action[] { Stands, OneOrder, EachOrder, HandAfter, HandInTheSameFrame, HandToAll, HandBetweenThen, HandOnWritten, Stops, StopWhileTheyCharge, StopAndMyHand, Fall, SecondSoldier, TheEnd, OtherMods, TheGuards, Moves, HandInTheMiddle, MovedBackByHand, FilledAgain, FilledAgainAiMine, DiedOut, IntoANewOne, BeforeTheFight, PlaceInTheFight, KeptByName, GivenBack, LongPlay,
                    FullPaths, NumberGivenOn, TheirGeneral, TrueSpeed, WhereTheyStand, OnTheirWay, MovedOn, ByWhatTheyFell, ContactAndNearest, NoOldWords, WhatWasWritten })
                    try { part(); }
                    catch (Exception e) { _check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
                _now = null;
            }

            private bool _now2;
            private readonly List<string> _seen = new List<string>();

            // ---------- what my first battle against the agent showed (ontology/contracts/battle-first-battle.md) ----------

            private static void PutAt(Agent a, float x, float y, float z = 5) => Marshal.Copy(new[] { x, y, z, 0f }, 0, (IntPtr)(long)((UIntPtr)Of(typeof(Agent), "_positionPointer").GetValue(a)).ToUInt64(), 4);
            /// <summary>So he goes over the field, for whoever asks the engine: speed and the way he looks.</summary>
            private static void Walks(Agent a, float x, float y)
            {
                NoEngine.Goes[(UIntPtr)Of(typeof(Agent), "_pointer").GetValue(a)] = new Vec2(x, y);
                Marshal.Copy(new[] { new Vec2(x, y).RotationInRadians }, 0, (IntPtr)(long)((UIntPtr)Of(typeof(Agent), "_movementDirectionPointer").GetValue(a)).ToUInt64(), 1);
            }
            private static void StateOf(Agent a, AgentState s) => Marshal.WriteInt32((IntPtr)(long)((UIntPtr)Of(typeof(Agent), "_statePointer").GetValue(a)).ToUInt64(), (int)s);
            private List<Agent> MenOf(Formation f) => _mine.ActiveAgents.Concat(_theirs.ActiveAgents).Where(a => a.Formation == f).ToList();
            private BattleFormation Own(FormationClass k) => _lieutenant.Moment(true).Own.FirstOrDefault(f => f.Slot == (int)k);

            /// <summary>He falls, as the game does it: the battle's parts are told, then he leaves his formation and the field.</summary>
            private void Dies(Agent a, KillingBlow blow = default(KillingBlow), AgentState how = AgentState.Killed, Agent by = null) => Quietly(() =>
            {
                StateOf(a, how);
                try { _lieutenant.OnAgentRemoved(a, by, how, blow); } catch (Exception e) { _out = _out ?? e; }
                if (_m.MainAgent == a) Set(_m, "_mainAgent", null);
                foreach (var (o, list) in new (object, string)[] { (_m, "_activeAgents"), (a.Team, "_activeAgents") }) ((System.Collections.IList)Of(o.GetType(), list).GetValue(o)).Remove(a);
                a.Formation = null;
            });

            /// <summary>Every path in what goes to the battle room is a full one: the room runs in a folder of its own.</summary>
            private void FullPaths()
            {
                string was = Environment.CurrentDirectory, deep = Path.Combine(_dir, "game", "bin", "Win64");
                Directory.CreateDirectory(deep);
                try
                {
                    Environment.CurrentDirectory = deep;   // the game's own folder, from which its paths are meant
                    foreach (var (path, want) in new[] { ("..\\..\\Modules\\SandBoxCore\\SceneObj\\x", Path.Combine(_dir, "game", "Modules", "SandBoxCore", "SceneObj", "x")), ("../../Modules/x", Path.Combine(_dir, "game", "Modules", "x")), ("C:\\Windows", "C:\\Windows"), ("notes.md", Path.Combine(deep, "notes.md")) })
                    {
                        string full = BattleField.Full(path);
                        _check(full != null && string.Equals(full.Replace('/', '\\'), Path.GetFullPath(want), StringComparison.OrdinalIgnoreCase), "battle-safety.full-paths: " + path + " seen from the game's folder is " + want.Substring(Math.Max(0, want.Length - 40)) + " (" + full + ")");
                    }
                    _check(BattleField.Full(null) == null && BattleField.Full("") == null, "contract, paths: nothing is no path");
                    // the folder of a map, found as in the game: in the last active module that brings it, whose own folder the game names as seen from its program
                    Active = new System.Collections.ArrayList();
                    foreach (string mod in new[] { "First", "Second", "Third" })
                    {
                        Directory.CreateDirectory(Path.Combine(_dir, "game", "Modules", mod, "SceneObj", mod == "Third" ? "another" : "my_field"));
                        object info = FormatterServices.GetUninitializedObject(OfModules("ModuleInfo"));
                        Set(info, "FolderPath", "..\\..\\Modules\\" + mod);
                        Active.Add(info);
                    }
                    string folder = BattleField.SceneFolder("my_field"), there = Path.Combine(_dir, "game", "Modules", "Second", "SceneObj", "my_field");
                    _check(folder != null && string.Equals(folder.Replace('/', '\\'), Path.GetFullPath(there), StringComparison.OrdinalIgnoreCase), "battle-safety.full-paths: the game names its modules by the way from its program: a map's folder is told whole all the same (" + folder + ")");
                    Environment.CurrentDirectory = was;   // the battle room runs somewhere else
                    _check(folder != null && Directory.Exists(folder), "battle-safety.full-paths: and seen from another program's folder it is there too");
                    _check(BattleField.SceneFolder("nowhere") == null, "contract, paths: a map that no module brings has no folder");
                }
                finally { Environment.CurrentDirectory = was; }
            }
            private static void Walk(Newtonsoft.Json.Linq.JToken t, string where, Action<string, string> each)
            {
                if (t is Newtonsoft.Json.Linq.JObject o) foreach (var p in o.Properties()) Walk(p.Value, where + "." + p.Name, each);
                else if (t is Newtonsoft.Json.Linq.JArray a) foreach (var x in a) Walk(x, where + "[]", each);
                else if (t.Type == Newtonsoft.Json.Linq.JTokenType.String) each(where, (string)t);
            }

            /// <summary>And in all that the battles of these checks have written, whoever put it there.</summary>
            private void WhatWasWritten()
            {
                string[] files = Directory.GetFiles(_dir, "*.json", SearchOption.AllDirectories);
                var bad = new List<string>();
                var paths = new HashSet<string>();
                foreach (string f in files) { Newtonsoft.Json.Linq.JToken t; try { t = Newtonsoft.Json.Linq.JToken.Parse(File.ReadAllText(f)); } catch (Exception) { continue; } Walk(t, "", (where, text) => { if (!text.Contains("\\") && !text.Contains("../")) return; paths.Add(where); if (text.Length < 260 && !text.Contains("\n") && !Path.IsPathRooted(text)) bad.Add(where + " = " + text); }); }
                _check(files.Length > 0 && bad.Count == 0, "battle-safety.full-paths: in no file written by all these battles stands a path that isn't whole (" + files.Length + " files, paths in " + All0(paths) + "; not whole: " + All0(bad.Distinct()) + ")");
            }

            /// <summary>The engine gives a fallen man's number to a newcomer, and then answers for that one.</summary>
            private void NumberGivenOn()
            {
                Army();
                bool there = _lieutenant.Moment(true).General != null;
                Dies(_me);
                Frames(3);
                bool gone = _lieutenant.Moment(true).General == null;
                Quietly(() => { StateOf(_me, AgentState.Active); PutAt(_me, 77, 88); });   // the newcomer with his number
                Frames(20);
                BattleGeneral g = _lieutenant.Moment(true).General;
                _check(there && gone && g == null, "battle-safety.really-lives: the general has fallen, and a newcomer has his number: he isn't back on the field (" + (there ? "" : "never told; ") + (gone ? "" : "still told right after his fall; ") + (g == null ? "none" : g.Name + " at " + string.Join("/", g.At)) + ")");
                Army();
                Agent captain = MenOf(F(I)).First();
                string name = null;
                Quietly(() => { foreach (string field in new[] { "_captain", "Captain" }) try { Set(F(I), field, captain); break; } catch (MissingFieldException) { } });
                Frames(2);
                name = Own(I)?.Captain;
                Dies(captain);
                Quietly(() => StateOf(captain, AgentState.Active));
                Frames(3);
                _check(name != null && Own(I)?.Captain == null, "battle-talk.captain-falls: nor is a captain who fell, whoever has his number (" + (name ?? "never told") + ", then " + (Own(I)?.Captain ?? "none") + ")");
                int fallen = Own(I)?.Fallen ?? -1, men = Own(I)?.Men ?? -1;
                _check(fallen == 1 && men == 19, "battle-safety.really-lives: he counts as fallen, once (" + fallen + " fallen, " + men + " left)");
            }

            /// <summary>The same on the enemy's side, as his agent sees it: at Ashúrz its general fell at 424 seconds and stood in every message until 851.</summary>
            private void TheirGeneral()
            {
                Army();
                var seat = BattleSeat.Enemy(_m);
                var field = new BattleField(_m, seat);
                Agent general = null;
                Quietly(() =>
                {
                    general = Man(_theirs, FormationClass.General, 230, 10);
                    general.Formation = _theirs.GetFormation(FormationClass.General);
                    foreach (string f in new[] { "_generalAgent", "GeneralAgent" }) try { Set(_theirs, f, general); break; } catch (MissingFieldException) { }
                });
                field.SetFrame(false);
                bool there = field.Moment(true, true, null).General != null;
                Quietly(() =>
                {
                    StateOf(general, AgentState.Killed);
                    field.Removed(general, AgentState.Killed);
                    foreach (var (o, list) in new (object, string)[] { (_m, "_activeAgents"), (_theirs, "_activeAgents") }) ((System.Collections.IList)Of(o.GetType(), list).GetValue(o)).Remove(general);
                });
                bool gone = field.Moment(true, true, null).General == null;
                Quietly(() => { StateOf(general, AgentState.Active); PutAt(general, 400, 400); });   // a newcomer has his number
                BattleGeneral g = field.Moment(true, true, null).General;
                _check(there && gone && g == null, "battle-safety.really-lives: the enemy's general has fallen, and a newcomer has his number: his agent isn't told that he stands there again (" + (there ? "" : "never told; ") + (gone ? "" : "still told right after his fall; ") + (g == null ? "none" : (g.Name ?? "nameless") + " at " + string.Join("/", g.At ?? new double[0])) + ")");
            }

            /// <summary>At Ashúrz men on foot were told at 17 m a second whenever others joined them from afar.</summary>
            private void TrueSpeed()
            {
                Army();
                Frames(20);
                double? still = Own(R)?.Speed;
                Quietly(() => { for (int i = 0; i < 12; i++) Man(_mine, R, 300 + i, 60).Formation = F(R); });
                double most = 0;
                for (int i = 0; i < 30; i++) { Frames(1); most = Math.Max(most, Own(R)?.Speed ?? 0); }
                _check((still ?? 0) < 0.5 && most < 0.5, "battle-talk.true-speed: twelve stand still, and twelve more join them 300 m away: nobody has moved (" + (still ?? -1).ToString("0.0", CultureInfo.InvariantCulture) + ", then at most " + most.ToString("0.0", CultureInfo.InvariantCulture) + " m/s)");
                Army();
                Agent[] twelve = MenOf(F(R)).ToArray();
                float x = 0;
                foreach (Agent a in twelve) Walks(a, 2, 0);
                for (int i = 0; i < 60; i++) { x += 0.2f; Quietly(() => { for (int k = 0; k < twelve.Length; k++) PutAt(twelve[k], k + x, 60); F(R).OnUnitAddedOrRemoved(); }); Frames(1); }
                BattleFormation f = Own(R);
                _check(f?.Speed != null && f.Speed > 1.4 && f.Speed < 2.6, "battle-talk.true-speed: all twelve walk 2 m a second: that is told (" + (f?.Speed ?? -1).ToString("0.0", CultureInfo.InvariantCulture) + " m/s)");
                double[] way = f?.Heading == null ? null : _lieutenant.Frame.TurnToMap(f.Heading);
                _check(way != null && way[0] > 0.9 && Math.Abs(way[1]) < 0.3, "contract, a formation: and where they walk to: towards greater x on the map (" + (way == null ? "nothing" : string.Join("/", way.Select(v => v.ToString("0.0", CultureInfo.InvariantCulture)))) + ")");
                foreach (Agent a in twelve.Take(4)) Walks(a, 0, 9);   // four of them are chased off
                Frames(20);
                f = Own(R);
                _check(f?.Speed != null && f.Speed > 1.4 && f.Speed < 2.6, "contract, a formation: four of the twelve run at 9 m a second: the middle one of them still walks 2 (" + (f?.Speed ?? -1).ToString("0.0", CultureInfo.InvariantCulture) + " m/s)");
                foreach (Agent a in twelve) Walks(a, 0, 0);
                Frames(20);
                f = Own(R);
                _check(f?.Speed == null || f.Speed < 0.5, "battle-talk.true-speed: they stop: that is told too (" + (f?.Speed ?? 0).ToString("0.0", CultureInfo.InvariantCulture) + " m/s)");
            }

            /// <summary>The ground they stand on, not the ranks the game has planned.</summary>
            private void WhereTheyStand()
            {
                Army();
                Agent[] men = MenOf(F(I)).ToArray();   // twenty: a rank of ten, two deep, looking wherever they look
                Quietly(() => { for (int i = 0; i < men.Length; i++) PutAt(men[i], 500 + i % 10, 700 + i / 10); F(I).OnUnitAddedOrRemoved(); });
                Frames(20);
                BattleFormation f = Own(I);
                double[] centre = f?.Centre == null ? null : _lieutenant.Frame.ToMap(f.Centre);
                _check(centre != null && Math.Abs(centre[0] - 504.5) < 1.5 && Math.Abs(centre[1] - 700.5) < 1.5, "battle-words.block: its middle is where the men stand, 504.5 and 700.5 on the map (" + (centre == null ? "none" : string.Join("/", centre.Select(v => v.ToString("0.0", CultureInfo.InvariantCulture)))) + ")");
                _check(f?.Block != null && f.Block.Max() > 7 && f.Block.Max() < 13 && f.Block.Min() < 4, "battle-words.block: ten metres one way and two the other, whatever width is planned (" + (f?.Block == null ? "none" : string.Join(" x ", f.Block.Select(v => v.ToString("0.0", CultureInfo.InvariantCulture)))) + ", planned " + f?.Width + " x " + f?.Depth + ")");
                Quietly(() => { PutAt(men[0], 100, 100); F(I).OnUnitAddedOrRemoved(); });
                Frames(20);
                f = Own(I);
                _check(f?.Block != null && f.Block.Max() < 14, "battle-words.block: one of them has run off, 700 m away: he makes no block of 700 m (" + (f?.Block == null ? "none" : string.Join(" x ", f.Block.Select(v => v.ToString("0.0", CultureInfo.InvariantCulture)))) + ")");
            }

            /// <summary>How many stand where they were sent.</summary>
            private void OnTheirWay()
            {
                Army();
                BattleFormation none = Own(R);
                Give(Orders(Order(R, "'do': 'go', 'at': " + Here(R))));
                double[] place = _lieutenant.Frame.ToMap(none.At);
                Agent[] men = MenOf(F(R)).ToArray();
                void Stand(int elsewhere, float high = 5) => Quietly(() =>   // shoulder to shoulder along the front their ranks would have there
                {
                    double[] face = _lieutenant.Frame.TurnToMap(Own(R).Facing);
                    double wide = Math.Min(11, Own(R).Width ?? 11);
                    for (int i = 0; i < men.Length; i++) { double off = (i / 11.0 - 0.5) * wide; PutAt(men[i], i < elsewhere ? 300 + i : (float)(place[0] + face[1] * off - face[0] * 0.5), i < elsewhere ? 300 : (float)(place[1] - face[0] * off - face[1] * 0.5), high); }
                    F(R).OnUnitAddedOrRemoved();
                });
                Stand(0);
                Frames(20);
                BattleFormation all = Own(R);
                _check(none?.There == null && none?.Arrived == null, "contract, a formation: an order that names no place: nobody counts who stands there (" + none?.There + ")");
                _check(all?.There == 12 && all.Arrived == true, "battle-talk.arrived: twelve sent to where they stand: all twelve are there, and have arrived (" + all?.There + ", " + all?.Arrived + ", room " + all?.Room + ", " + all?.Width + " x " + all?.Depth + ")");
                foreach (var (away, arrived) in new[] { (3, true), (4, false), (12, false) })
                {
                    Stand(away);
                    Frames(20);
                    BattleFormation f = Own(R);
                    _check(f?.There == 12 - away && f.Arrived == arrived, "battle-talk.arrived-share: " + away + " of the twelve are elsewhere: " + (12 - away) + " are there, " + (arrived ? "still seven in ten" : "too few for having arrived") + " (" + f?.There + ", " + f?.Arrived + ")");
                }
                Stand(0, 40);
                Frames(20);
                _check(Own(R)?.There == 12, "battle-talk.there-within: in the field the height doesn't count (" + Own(R)?.There + ")");
                Give(Orders(Order(R, "'do': 'charge'")));
                Frames(20);
                _check(Own(R)?.There == null, "contract, a formation: on a charge they are sent to no place (" + Own(R)?.There + ")");
            }

            /// <summary>"Of the 618 men it has had 3 fell and 122 fled": the other 493 had been moved on.</summary>
            private void MovedOn()
            {
                Army();
                Give("{'say': 'five over', 'men': [{'from': '" + N(R) + "', 'to': '" + N(H) + "', 'men': 5}]}");
                Frames(30);
                BattleFormation from = Own(R), to = Own(H);
                _check(from?.MovedOn == 5 && (to?.MovedOn ?? 0) == 0 && from.Fallen == 0, "contract, a formation: five of the archers have gone to another formation: that is counted, and nobody has fallen (" + from?.MovedOn + ", " + to?.MovedOn + ", " + from?.Fallen + ")");
                foreach (Agent a in MenOf(F(R)).Take(4).ToList()) Dies(a);
                Frames(5);
                from = Own(R);
                _check(from?.MovedOn == 5 && from.Fallen == 4 && from.Men == 3 && from.Had == 12, "contract, a formation: then four fall: 12 it has had, 3 there, 4 fallen, 5 moved on, and nothing left over (" + from?.Had + " = " + from?.Men + " + " + from?.Fallen + " + " + from?.Fled + " + " + from?.MovedOn + ")");
                foreach (Agent a in MenOf(F(R)).ToList()) Dies(a);
                Frames(5);
                _lieutenant.Moment(true);
                string fate = Fate(N(R));
                _check(fate != null && fate.Contains("of the 12 men it has had 7 fell") && fate.Contains("5 had gone to other formations"), "battle-orders.gone: the last three fall as well: it is gone, and its fate names the seven who fell and the five who had gone elsewhere (" + fate + ")");
                Army();
                foreach (Agent a in MenOf(F(R)).ToList()) Dies(a);
                Frames(5);
                _lieutenant.Moment(true);
                fate = Fate(N(R));
                _check(fate != null && fate.Contains("12 fell") && !fate.Contains("other formations"), "contract, changes: nobody moved on: nothing is said of it (" + fate + ")");
            }
            private string Fate(string name)
            {
                object field = typeof(BattleMine).GetFields(All).Where(f => f.FieldType == typeof(BattleField)).Select(f => f.GetValue(_lieutenant)).FirstOrDefault();
                return field == null ? null : (string)typeof(BattleField).GetMethod("Fate", All).Invoke(field, new object[] { name });
            }

            private void ByWhatTheyFell()
            {
                Army();
                KillingBlow arrow = default(KillingBlow), sword = default(KillingBlow), fall = default(KillingBlow);
                arrow.IsMissile = true; arrow.IsValid = true; arrow.WeaponClass = (int)WeaponClass.Arrow; arrow.OwnerId = 5;
                sword.IsValid = true; sword.WeaponClass = (int)WeaponClass.OneHandedSword; sword.OwnerId = 5;
                fall.IsValid = true; fall.WeaponClass = (int)WeaponClass.Undefined; fall.OwnerId = -1; fall.OverrideKillInfo = Agent.KillInfo.Gravity;
                Agent[] men = MenOf(F(I)).ToArray();
                Agent foe = _theirs.ActiveAgents.First();
                arrow.OwnerId = sword.OwnerId = foe.Index;
                for (int i = 0; i < 9; i++) Dies(men[i], i < 5 ? arrow : i < 8 ? sword : fall, by: i < 8 ? foe : null);
                Frames(5);
                BattleFormation f = Own(I);
                BattleFelled w = f?.Felled;
                _check(w != null && w.Arrows + w.Engines + w.Hand + w.Other == 9 && f.Fallen == 9, "battle-talk.what-felled-them: nine fell, and by what adds up to nine (" + (w == null ? "nothing" : w.Arrows + " + " + w.Engines + " + " + w.Hand + " + " + w.Other) + "; fallen " + f?.Fallen + ")");
                _check(w != null && w.Arrows == 5 && w.Hand == 3 && w.Other == 1 && w.Engines == 0, "battle-talk.what-felled-them: five by arrows, three by weapons in the hand, one by a fall (" + (w == null ? "nothing" : w.Arrows + ", " + w.Hand + ", " + w.Other + ", engines " + w.Engines) + ")");
                BattleMoment m = _lieutenant.Moment(true);
                _check(m.Fallen == 9 && m.TheirFallen == 0, "battle-talk.the-score: nine of mine so far, none of theirs (" + m.Fallen + ", " + m.TheirFallen + ")");
            }

            /// <summary>"In contact" with one who stands 34 m away: two measures for one thing.</summary>
            private void ContactAndNearest()
            {
                Army();
                var r = new Random(11);
                var wrong = new List<string>();
                int touching = 0, apart = 0;
                for (int i = 0; i < 150 && wrong.Count < 3; i++)
                {
                    Vec2 at = F(R).CurrentPosition;
                    TheirsTo(at.x + r.Next(-70, 70), at.y + r.Next(-70, 70));
                    Frames(10);
                    foreach (BattleFormation f in _lieutenant.Moment(true).Own)
                    {
                        bool contact = f.Contact != null && f.Contact.Count > 0;
                        if (contact) touching++; else apart++;
                        if (f.Nearest == null || f.Gap == null) wrong.Add(f.Name + ": no nearest");
                        else if (contact != f.Gap <= 15) wrong.Add(f.Name + ": " + (contact ? "in contact with " + string.Join(", ", f.Contact) : "not in contact") + ", nearest " + f.Nearest + ", " + f.Gap.Value.ToString("0.0", CultureInfo.InvariantCulture) + " m");
                        else if (contact && !f.Contact.Contains(f.Nearest)) wrong.Add(f.Name + ": touches " + string.Join(", ", f.Contact) + ", but nearest is " + f.Nearest);
                    }
                }
                _check(wrong.Count == 0 && touching > 20 && apart > 100, "battle-words.contact: in contact is 15 m or less to the nearest, in a hundred and fifty places of theirs (" + touching + " in contact, " + apart + " not; " + All0(wrong) + ")");
            }

            /// <summary>What nobody is sure of isn't told.</summary>
            private void NoOldWords()
            {
                Army();
                string json = Newtonsoft.Json.JsonConvert.SerializeObject(_lieutenant.Moment(true));
                _check(json.IndexOf("clear", StringComparison.OrdinalIgnoreCase) < 0 && json.IndexOf("friendinway", StringComparison.OrdinalIgnoreCase) < 0 && json.IndexOf("friend_in_way", StringComparison.OrdinalIgnoreCase) < 0, "battle-talk.sure-numbers: a moment holds nothing of clear shots any more");
            }

            private void Stands()
            {
                Army();
                BattleMoment now = _lieutenant.There ? _lieutenant.Moment(true) : null;
                _check(_lieutenant.There && _lieutenant.Fight && !_lieutenant.Over && now != null && now.Own.Count == 5 && now.Theirs.Count == 2, "contract, on real formations: my five and their two formations stand there, and the fight has begun (there " + _lieutenant.There + ", fight " + _lieutenant.Fight + ", over " + _lieutenant.Over
                       + "; own " + (now == null ? "null" : string.Join(", ", now.Own.Select(f => f.Slot + " " + f.Name + " " + f.Men + " at " + (f.At == null ? "?" : string.Join("/", f.At)) + " " + f.Order)) + "; theirs " + string.Join(", ", now.Theirs.Select(f => f.Name + " " + f.Men))) + "; " + Has() + ")");
                if (_lieutenant.Over) foreach (string e in _seen) _check(false, "contract, on real formations: nothing fails inside (" + e + ")");
                Frames(600);
                _check(Calls.Count == 0 && _lieutenant.Given.Count == 0 && _out == null, "battle-lieutenant.does-what-i-say: a minute without a word of mine: not one call to any formation (" + All0(Calls) + "; " + Has() + ")");
            }

            private void OneOrder()
            {
                Army();
                MySideTaken t = Give(Orders(Order(R, "'do': 'charge'")));
                Frames(20);
                _check(t.Any && Does(F(R)).StartsWith("Charge") && _lieutenant.Given.SequenceEqual(new[] { N(R) }), "battle-lieutenant.at-once: my word sends the archers on a charge, and gives it these alone (" + Does(F(R)) + "; refused " + All0(t.Refused) + "; " + Has() + ")");
                Clean("one order for the archers");
                int calls = On(R).Count;
                Frames(300);
                _check(On(R).Count <= calls + 1 && Does(F(R)).StartsWith("Charge") && _lieutenant.Given.Count == 1, "battle-lieutenant.no-answer: half a minute later they still carry it out, and it is not given again and again (" + (On(R).Count - calls) + " more calls; " + Does(F(R)) + "; " + Has() + ")");
            }

            /// <summary>What the lieutenant ordered must not look to it like somebody else's order.</summary>
            private void EachOrder()
            {
                foreach (var (what, rest) in new[]
                {
                    ("a charge", "'do': 'charge'"), ("a charge at their infantry", "'do': 'charge', 'target': 'their infantry'"), ("an advance", "'do': 'advance', 'target': 'their infantry'"), ("falling back", "'do': 'fall back'"), ("stop", "'do': 'stop'"), ("a march", "'do': 'go', 'at': [40, 10]"),
                    ("a march with everything", "'do': 'go', 'at': [40, 10], 'face': 'enemy', 'width': 30, 'shape': 'shield wall', 'shoot': false, 'ride': 'dismount'"), ("following the infantry's captain", "'do': 'follow', 'whom': 'infantry'"), ("a march and then a charge", "'do': 'go', 'at': [5, 0], 'then': {'do': 'charge'}"),
                    ("a written order", "'do': 'rules', 'order': 'hold a place', 'at': [40, 10]")
                })
                {
                    Army();
                    if (what == "a march") NoEngine.Asked = new List<string>();
                    MySideTaken t = Give(Orders(Order(R, rest)));
                    Frames(300);
                    List<string> asked = NoEngine.Asked;
                    NoEngine.Asked = null;
                    List<string> since = _lieutenant.Since();
                    _check(t.Any && !since.Any(l => l.Contains("not given")), "battle-lieutenant.at-once: " + what + ": it is carried out (" + All0(since) + "; refused " + All0(t.Refused) + (asked == null ? "" : "; the engine was asked: " + string.Join(", ", asked)) + ")");
                    if (!t.Any) { _check(t.Refused.Count > 0, "contract, on real formations: " + what + " can't be given here, and it is said (" + All0(t.Refused) + ")"); continue; }
                    List<MyTold> told = Told();
                    _check(_lieutenant.Given.SequenceEqual(new[] { N(R) }) && _out == null, "battle-lieutenant.others-change: " + what + ": thirty seconds on, nobody else touched it, and it still has the archers (" + Does(F(R)) + "; told " + All0(told.Select(x => x.Kind + ": " + x.Text)) + "; since " + All0(since) + "; " + Has() + ")");
                    Clean(what);
                }
            }
            private List<MyTold> Told() => new List<MyTold>();

            private void HandAfter()
            {
                foreach (OrderType mine in new[] { OrderType.Charge, OrderType.StandYourGround, OrderType.FallBack, OrderType.Retreat, OrderType.HoldFire, OrderType.ArrangementLoose, OrderType.Dismount })
                {
                    Army();
                    Give(Orders(Order(R, "'do': 'advance', 'target': 'their infantry'"), Order(C, "'do': 'charge'")));
                    Frames(20);
                    bool had = _lieutenant.Given.Contains(N(R));
                    Hand(mine, R);
                    string does = Does(F(R));
                    Calls.Clear();
                    Frames(300);
                    _check(had && On(R).Count == 0 && Does(F(R)) == does && !_lieutenant.Given.Contains(N(R)), "battle-lieutenant.my-hand: I order the archers by hand (" + mine + "): from then on not one call from the lieutenant to them (" + (had ? "" : "it never had them; ") + All0(On(R)) + "; they do: " + Does(F(R)) + "; " + Has() + ")");
                    _check(_lieutenant.Given.Contains(N(C)) && Does(F(C)).StartsWith("Charge"), "battle-lieutenant.my-hand: the cavalry it keeps (" + mine + ": " + Does(F(C)) + "; " + Has() + ")");
                    Clean("my hand on the archers, " + mine);
                }
            }

            private void HandInTheSameFrame()
            {
                foreach (int after in new[] { 0, 1, 2 })
                {
                    Army();
                    double t0 = _lieutenant.T;
                    if (after == 2) { Hand(OrderType.StandYourGround, R); }
                    Give(Orders(Order(R, "'do': 'charge'"), Order(I, "'do': 'charge'")));   // words of this very moment
                    if (after == 1) Frames(1);
                    if (after < 2) Hand(OrderType.StandYourGround, R);
                    string does = Does(F(R));
                    Calls.Clear();
                    Frames(100);
                    _check(On(R).Count == 0 && Does(F(R)) == does && !_lieutenant.Given.Contains(N(R)), "battle-lieutenant.my-hand: " + (after == 0 ? "its order waits, and I am quicker in the same frame" : after == 1 ? "its order was given a frame ago" : "I ordered them in the very moment I spoke, before the answer") + ": they do what I ordered (" + does + " and still " + Does(F(R)) + "; " + All0(On(R)) + "; " + Has() + ")");
                    _check(Does(F(I)).StartsWith("Charge"), "battle-lieutenant.my-hand: the infantry's order of the same answer is carried out (" + Does(F(I)) + "; " + Has() + ")");
                    Clean("my hand in the same frame, " + after);
                }
            }

            private void HandToAll()
            {
                Army();
                Give("{'say': 'all', 'take': ['all']}");
                Give(Orders(Order(I, "'do': 'charge'"), Order(R, "'do': 'advance', 'target': 'their infantry'"), Order(C, "'do': 'charge'"), Order(H, "'do': 'fall back'")));
                Frames(20);
                int had = _lieutenant.Given.Count;
                Quietly(() => { _mine.PlayerOrderController.SelectAllFormations(); _mine.PlayerOrderController.SetOrder(OrderType.StandYourGround); });
                Calls.Clear();
                Frames(300);
                _check(had == 4 && Calls.Count == 0 && _lieutenant.Given.Count == 0, "battle-lieutenant.my-hand: one order by hand to all of them: it has none left and touches none (" + had + " before; " + All0(Calls) + "; " + Has() + ")");
            }

            private void HandBetweenThen()
            {
                foreach (bool hand in new[] { false, true })
                {
                    Army();
                    Give(Orders(Order(R, "'do': 'go', 'at': " + Here(R) + ", 'then': {'do': 'charge'}")));
                    Frames(1);
                    if (hand) Hand(OrderType.StandYourGround, R);
                    Calls.Clear();
                    Frames(600);
                    if (!hand) _check(Does(F(R)).StartsWith("Charge"), "contract, on real formations: they are where they were sent, and what was to come then comes (" + Does(F(R)) + "; since " + All0(_lieutenant.Since()) + "; " + Has() + ")");
                    else _check(On(R).Count == 0 && !Does(F(R)).StartsWith("Charge"), "battle-lieutenant.my-hand: after my hand it doesn't come any more (" + Does(F(R)) + "; " + All0(On(R)) + "; " + Has() + ")");
                }
            }

            /// <summary>"Hold a place": they go at an enemy who comes too close. With my hand in between they don't.</summary>
            private void HandOnWritten()
            {
                foreach (string end in new[] { "nothing", "my hand", "a stop", "give_back", "my hand on all" })
                {
                    Army();
                    MySideTaken t = Give(Orders(Order(R, "'do': 'rules', 'order': 'hold a place', 'at': " + Here(R))));
                    Frames(50);
                    bool runs = t.Any && Does(F(R)) == "Move" && _lieutenant.Given.Contains(N(R));
                    if (end == "my hand") Hand(OrderType.HoldFire, R); else if (end == "my hand on all") Quietly(() => { _mine.PlayerOrderController.SelectAllFormations(); _mine.PlayerOrderController.SetOrder(OrderType.HoldFire); });
                    else if (end == "a stop") StopNow("a key"); else if (end == "give_back") Give("{'say': 'yours', 'give_back': ['" + N(R) + "']}");
                    Frames(5);
                    string does = Does(F(R));
                    Calls.Clear();
                    Vec2 at = F(R).CurrentPosition;
                    TheirsTo(at.x + 15, at.y);
                    Frames(200);
                    if (end == "nothing") _check(runs && Does(F(R)).StartsWith("Charge") && _lieutenant.Given.Contains(N(R)), "battle-lieutenant.goes-on: a written order goes on by itself: they hold their place, and go at the enemy who comes within 15 m (" + (runs ? "" : "it never ran; ") + Does(F(R)) + "; since " + All0(_lieutenant.Since()) + "; refused " + All0(t.Refused) + "; " + Has() + ")");
                    else _check(runs && Calls.Count == 0 && Does(F(R)) == does && _lieutenant.Given.Count == 0, (end.StartsWith("my hand") ? "battle-lieutenant.my-hand" : end == "a stop" ? "battle-lieutenant.stop" : "battle-lieutenant.whose-men") + ": after " + end + " the same written order does nothing any more, however near the enemy comes (" + (runs ? "" : "it never ran; ") + does + " and still " + Does(F(R)) + "; " + All0(Calls) + "; " + Has() + ")");
                    if (end == "nothing") Clean("a written order that goes at the enemy");
                }
            }

            private void Stops()
            {
                Army();
                Give(Orders(Order(R, "'do': 'charge'"), Order(C, "'do': 'rules', 'order': 'hold a place', 'at': [0, -100]"), Order(I, "'do': 'go', 'at': [0, 0], 'then': {'do': 'charge'}")));
                Frames(20);
                string archers = Does(F(R));
                int had = _lieutenant.Given.Count;
                StopNow("I pressed the key");
                Frames(3);
                Calls.Clear();
                Frames(600);
                _check(had == 3 && _lieutenant.Given.Count == 0 && Calls.Count == 0 && Does(F(R)) == archers, "battle-lieutenant.stop: stopped, all are mine; the archers keep their last order, and a minute later nothing more has come (" + had + " before; " + All0(Calls) + "; archers " + Does(F(R)) + "; " + Has() + ")");
                Clean("a stop");
                Give(Orders(Order(R, "'do': 'fall back'")), 70);
                Frames(20);
                _check(Calls.Count == 0 && _lieutenant.Given.Count == 0, "battle-lieutenant.stop: an answer to words from before the stop moves nobody (" + All0(Calls) + "; " + Has() + ")");
            }

            /// <summary>Under a written order they have just gone at an enemy who came close. Stopped, or given back, they stand where they are; they don't run on.</summary>
            private void StopWhileTheyCharge()
            {
                foreach (string end in new[] { "a stop", "give_back" })
                {
                    Army();
                    Give(Orders(Order(R, "'do': 'rules', 'order': 'hold a place', 'at': " + Here(R)), Order(C, "'do': 'charge'")));
                    Frames(50);
                    Vec2 at = F(R).CurrentPosition;
                    TheirsTo(at.x + 15, at.y);
                    for (int i = 0; i < 200 && !Does(F(R)).StartsWith("Charge"); i++) Frames(1);
                    bool charged = Does(F(R)).StartsWith("Charge");
                    if (end == "a stop") StopNow("a key"); else Give("{'say': 'yours', 'give_back': ['" + N(R) + "', '" + N(C) + "']}");
                    Frames(10);
                    string does = Does(F(R));
                    Vec2 to = F(R).OrderPosition;
                    Calls.Clear();
                    Frames(200);
                    _check(charged && (does == "Move" || does == "Stop") && to.Distance(at) < 10 && Does(F(R)) == does && Calls.Count == 0, "battle-lieutenant.our-error: " + end + " while they go at an enemy under a written order: they stand where they are (" + (charged ? "" : "they never went at him; ") + does + ", " + to.Distance(at).ToString("0", CultureInfo.InvariantCulture) + " m from their place; " + All0(Calls) + "; " + Has() + ")");
                    _check(Does(F(C)).StartsWith("Charge"), "battle-lieutenant.our-error: and the cavalry, under a plain order, keeps the last one it had (" + Does(F(C)) + ")");
                    Clean(end + " while they go at an enemy");
                }
            }

            /// <summary>I stop him, or take them back, and order them myself in the same moment. His last word to them, to stand where they are, must not come after mine.</summary>
            private void StopAndMyHand()
            {
                foreach (string end in new[] { "a stop", "give_back", "a stop, and a frame later" })
                    foreach (bool written in new[] { true, false })
                    {
                        Army();
                        Give(Orders(Order(C, written ? "'do': 'rules', 'order': 'hold a place', 'at': " + Here(C) : "'do': 'go', 'at': " + Here(C))));
                        Frames(20);
                        bool had = _lieutenant.Given.Contains(N(C));
                        if (end == "give_back") Give("{'say': 'yours', 'give_back': ['" + N(C) + "']}"); else StopNow("a key");
                        if (end.EndsWith("later")) Frames(1);
                        Hand(OrderType.Charge, C);
                        Calls.Clear();
                        Frames(100);
                        _check(had && Does(F(C)).StartsWith("Charge") && On(C).Count == 0, "battle-lieutenant.my-hand: " + end + " and my order to charge in the same moment, " + (written ? "a written order before" : "a march before") + ": they charge (" + (had ? "" : "he never had them; ") + Does(F(C)) + "; " + All0(On(C)) + "; " + Has() + ")");
                    }
            }

            /// <summary>The game gives all of them to its own AI, in that moment.</summary>
            private void Falls(Agent who)
            {
                Quietly(() =>
                {
                    Set(_m, "_mainAgent", null);
                    foreach (Formation f in _mine.FormationsIncludingSpecialAndEmpty) Set(f, "IsAIControlled", true);
                });
                try { _lieutenant.OnAgentRemoved(who, null, AgentState.Killed, default(KillingBlow)); } catch (Exception e) { _out = _out ?? e; }
            }

            private void Fall()
            {
                Army();
                Give(Orders(Order(R, "'do': 'charge'"), Order(C, "'do': 'advance', 'target': 'their infantry'")));
                Frames(20);
                Calls.Clear();
                Falls(_me);
                Frames(2);
                _check(!F(R).IsAIControlled && !F(C).IsAIControlled && F(I).IsAIControlled && F(H).IsAIControlled && F(G).IsAIControlled, "battle-lieutenant.i-fall: just the two formations it has are taken back from the game's AI, in the next frame (AI has: " + string.Join(", ", new[] { I, R, C, H, G }.Where(k => F(k).IsAIControlled)) + "; " + Has() + ")");
                Frames(300);
                _check(_lieutenant.Given.Count == 2 && !F(R).IsAIControlled && Does(F(R)).StartsWith("Charge"), "battle-lieutenant.i-fall: and their orders stand (" + Does(F(R)) + ", " + Does(F(C)) + "; " + Has() + ")");
                Clean("my fall");
                Give(Orders(Order(I, "'do': 'charge'")));
                Frames(20);
                _check(!F(I).IsAIControlled && Does(F(I)).StartsWith("Charge") && F(H).IsAIControlled, "contract, whose men: I watch and write: a new word gives it the infantry too, and only that (" + Does(F(I)) + "; " + Has() + ")");
            }

            private void SecondSoldier()
            {
                Army();
                Give(Orders(Order(R, "'do': 'charge'")));
                Frames(10);
                Falls(_me);
                Frames(5);
                Agent next = null;
                Quietly(() => { next = Man(_mine, I, 3, 3); Set(_m, "_mainAgent", next); foreach (FormationClass k in new[] { I, R, C, H }) Set(F(k), "IsAIControlled", false); });
                Frames(20);
                bool kept = _lieutenant.Given.Contains(N(R));
                Falls(next);
                Frames(3);
                _check(kept && !F(R).IsAIControlled && F(I).IsAIControlled, "battle-lieutenant.i-fall: I go on in a second soldier, and he falls too: the archers are taken back again, no other (" + Has() + ")");
            }

            private void TheEnd()
            {
                foreach (string how in new[] { "decided", "left" })
                {
                    Army();
                    Give(Orders(Order(R, "'do': 'charge'"), Order(C, "'do': 'rules', 'order': 'hold a place', 'at': [0, -100]"), Order(I, "'do': 'go', 'at': [0, 0], 'then': {'do': 'charge'}")));
                    Frames(20);
                    Calls.Clear();
                    try { if (how == "decided") _lieutenant.OnMissionResultReady(null); else { foreach (string m in new[] { "OnEndMission", "OnMissionStateFinalized", "OnRemoveBehavior", "OnRemoveBehavior" }) typeof(BattleMine).GetMethod(m, All).Invoke(_lieutenant, null); } } catch (Exception e) { _out = _out ?? e; }
                    bool over = _lieutenant.Over;
                    if (how == "decided") Frames(300);
                    MySideTaken t = Give(Orders(Order(R, "'do': 'fall back'")));
                    if (how == "decided") Frames(20);
                    Hand(OrderType.Charge, R);
                    _check(over && Calls.Count == 0 && (how == "left" || _lieutenant.Given.Count == 0 && !t.Any) && _out == null, "battle-lieutenant.decided: the battle is " + how + ": no formation is touched any more, and no order comes through (over " + over + "; " + All0(Calls) + "; " + Has() + ")");
                }
            }

            private void OtherMods()
            {
                Army();
                Give(Orders(Order(R, "'do': 'charge'"), Order(C, "'do': 'charge'")));
                Frames(20);
                Quietly(() => F(R).SetMovementOrder(MovementOrder.MovementOrderRetreat));   // another mod, straight on the formation
                Calls.Clear();
                Frames(100);
                _check(On(R).Count == 0 && Does(F(R)) == "Retreat" && _lieutenant.Given.SequenceEqual(new[] { N(C) }), "battle-lieutenant.others-change: another mod changes the archers' order: it isn't fought over (" + Does(F(R)) + "; " + All0(On(R)) + "; " + Has() + ")");
                Quietly(() => F(C).SetControlledByAI(true));
                Calls.Clear();
                Frames(100);
                _check(On(C).Count == 0 && !_lieutenant.Given.Contains(N(C)), "battle-lieutenant.others-change: nor when something hands the cavalry to the game's AI while I am there (" + All0(On(C)) + "; " + Has() + ")");
            }

            private void TheGuards()
            {
                Army();
                string g = N(G);
                _check(g != "?" && _lieutenant.Moment(true).Own.Count == 5, "battle-lieutenant.guards: my bodyguards are one of my formations by name (" + g + ")");
                Calls.Clear();
                Give("{'say': 'all', 'take': ['all', '" + g + "'], 'men': [{'from': '" + g + "', 'to': '" + N(I) + "', 'men': 2}, {'from': '" + N(C) + "', 'to': '" + g + "', 'men': 2}], 'orders': [" + Order(G, "'do': 'charge'") + ", " + Order(I, "'do': 'charge'") + "]}");
                Frames(100);
                _check(On(G).Count == 0 && F(G).CountOfUnits == 5 && Does(F(I)).StartsWith("Charge"), "battle-lieutenant.guards: whatever the answer says, without my naming them nothing is done with them, and nobody joins or leaves (" + F(G).CountOfUnits + " of 5; " + All0(On(G)) + "; " + Has() + ")");
                StopNow("a key"); Frames(5);
                Falls(_me); Frames(20);
                _check(On(G).Count == 0 && F(G).IsAIControlled, "battle-lieutenant.guards: not at a stop, and not when I fall (" + All0(On(G)) + ")");
                Clean("my bodyguards");
                Army();
                _once = N(G);
                Give("{'say': 'the guards too', 'guards': true, 'orders': [" + Order(G, "'do': 'charge'") + "]}");
                Frames(20);
                int n = On(G).Count(c => c.Contains("SetMovementOrder"));
                _check(n == 1 && Does(F(G)).StartsWith("Charge") && !_lieutenant.Given.Contains(N(G)), "battle-lieutenant.guards: named, they get that one order, and are mine again (" + n + " orders; " + Does(F(G)) + "; " + Has() + ")");
                Calls.Clear();
                Frames(300);
                _check(On(G).Count == 0, "battle-lieutenant.guards: and nothing after it (" + All0(On(G)) + ")");
            }

            private void Moves()
            {
                Army();
                Give("{'say': 'five over', 'men': [{'from': '" + N(R) + "', 'to': '" + N(H) + "', 'men': 5}]}");
                Frames(50);
                _check(F(R).CountOfUnits == 7 && F(H).CountOfUnits == 13 && F(I).CountOfUnits == 20 && F(C).CountOfUnits == 10, "contract, whose men: five archers go over, and nobody else (" + F(R).CountOfUnits + " and " + F(H).CountOfUnits + ", infantry " + F(I).CountOfUnits + ", cavalry " + F(C).CountOfUnits + "; " + Has() + ")");
                Clean("a move of men");
                foreach (FormationClass mine in new[] { R, H })
                {
                    Army();
                    Give("{'say': 'all over', 'men': [{'from': '" + N(R) + "', 'to': '" + N(H) + "'}]}");
                    Hand(OrderType.StandYourGround, mine);
                    Calls.Clear();
                    Frames(50);
                    _check(F(R).CountOfUnits == 12 && F(H).CountOfUnits == 8 && !Calls.Any(c => c.StartsWith(mine + " ")), "battle-lieutenant.my-hand: I order " + mine + " by hand before the men go over: nobody goes (" + F(R).CountOfUnits + " and " + F(H).CountOfUnits + "; " + All0(Calls) + "; " + Has() + ")");
                }
            }

            /// <summary>Hundreds of men don't go over in one frame. My hand comes while they go.</summary>
            private void HandInTheMiddle()
            {
                foreach (FormationClass mine in new[] { R, H })
                {
                    Army();
                    Quietly(() => { F(R).OnMassUnitTransferStart(); for (int i = 0; i < 1500; i++) Man(_mine, R, i % 60, 60 + i / 60).Formation = F(R); F(R).OnMassUnitTransferEnd(); });
                    int all = F(R).CountOfUnits, had = F(H).CountOfUnits;
                    Give("{'say': 'all over', 'men': [{'from': '" + N(R) + "', 'to': '" + N(H) + "'}]}");
                    int frames = 0;
                    while (F(H).CountOfUnits == had && frames++ < 50) Frames(1);
                    int gone = F(H).CountOfUnits - had;
                    Hand(OrderType.StandYourGround, mine);
                    Calls.Clear();
                    Frames(200);
                    _check(gone > 0 && F(H).CountOfUnits - had == gone && F(R).CountOfUnits == all - gone && !Calls.Any(c => c.StartsWith(mine + " ")), "battle-lieutenant.my-hand: " + gone + " of " + all + " archers have gone over when I order " + mine + " by hand: " + (gone == all ? "all had gone in one go, so there was nothing left to stop" : "the others stay where they are") + " (now " + (F(H).CountOfUnits - had) + " over there, " + F(R).CountOfUnits + " here; " + All0(Calls) + "; " + Has() + ")");
                    Clean("my hand in the middle of a move, " + mine);
                }
            }

            private void MovedBackByHand()
            {
                Army();
                Give("{'say': 'all over', 'men': [{'from': '" + N(R) + "', 'to': '" + N(H) + "'}]}");
                Frames(50);
                int over = F(H).CountOfUnits;
                Quietly(() => { foreach (Agent a in _mine.ActiveAgents.Where(x => x.Formation == F(H)).Take(12).ToList()) a.Formation = F(R); });   // I transfer them back
                Hand(OrderType.StandYourGround, R);
                Hand(OrderType.StandYourGround, H);
                Calls.Clear();
                Frames(300);
                _check(over == 20 && F(R).CountOfUnits == 12 && Calls.Count == 0, "battle-lieutenant.my-hand: men I transfer back by hand stay where I put them (" + over + " had gone over; now " + F(R).CountOfUnits + " and " + F(H).CountOfUnits + "; " + All0(Calls) + ")");
            }

            /// <summary>The lieutenant puts all archers with the others on my word. The game then switches its AI on for the empty formation, and never off again. The next wave brings new archers.</summary>
            private void FilledAgain()
            {
                Army();
                Give("{'say': 'all over', 'men': [{'from': '" + N(R) + "', 'to': '" + N(H) + "'}]}");
                Frames(50);
                bool empty = F(R).CountOfUnits == 0, ai = F(R).IsAIControlled;
                Quietly(() => { for (int i = 0; i < 6; i++) Man(_mine, R, i, 60).Formation = F(R); });
                Frames(50);
                _check(empty && F(R).CountOfUnits == 6 && !F(R).IsAIControlled, "battle-lieutenant.no-ai (known, Dec 25: it waits for the version after my first test): he empties the archers' formation on my word, and the next wave fills it: the new men are mine, not the game's AI's (" + (empty ? "emptied" : "not emptied") + ", AI then " + (ai ? "on" : "off") + ", now " + (F(R).IsAIControlled ? "on" : "off") + "; " + Has() + ")");
            }

            /// <summary>I had handed the archers to the game's AI myself before I had them moved.</summary>
            private void FilledAgainAiMine()
            {
                Army();
                Hand(OrderType.AIControlOn, R);
                Frames(20);
                bool mine = F(R).IsAIControlled;
                Give("{'say': 'all over', 'men': [{'from': '" + N(R) + "', 'to': '" + N(H) + "'}]}");
                Frames(50);
                int left = F(R).CountOfUnits;
                Quietly(() => { for (int i = 0; i < 6; i++) Man(_mine, R, i, 60).Formation = F(R); });
                Frames(50);
                _check(mine && left == 0 && F(R).IsAIControlled, "battle-lieutenant.whose-men: archers I had handed to the game's AI myself before he moved them: the next wave is the AI's too, as I had it (" + (mine ? "" : "the AI never had them; ") + left + " left after the move, AI now " + (F(R).IsAIControlled ? "on" : "off") + "; " + Has() + ")");
            }

            /// <summary>All of them fall, and the next wave comes: with an order of the lieutenant's, given to him without one, and never his.</summary>
            private void DiedOut()
            {
                var ai = new List<bool>();
                foreach (string his in new[] { "never his", "his, without an order", "his, under an order" })
                {
                    Army();
                    if (his == "his, without an order") Give("{'say': 'yours', 'take': ['" + N(C) + "']}"); else if (his == "his, under an order") Give(Orders(Order(C, "'do': 'charge'")));
                    Frames(20);
                    Quietly(() => { foreach (Agent a in _mine.ActiveAgents.Where(x => x.Formation == F(C)).ToList()) { a.Formation = null; ((System.Collections.IList)Of(typeof(Team), "_activeAgents").GetValue(_mine)).Remove(a); } });
                    Frames(20);
                    Quietly(() => { for (int i = 0; i < 6; i++) Man(_mine, C, i, 120).Formation = F(C); });
                    Calls.Clear();
                    Frames(50);
                    ai.Add(F(C).IsAIControlled);
                    if (his == "never his") _check(On(C).Count == 0, "battle-lieutenant.whose-men: a formation he never had, wiped out and filled again, he leaves alone (" + All0(On(C)) + "; AI " + (F(C).IsAIControlled ? "on" : "off") + ")");
                    Clean("a formation that died out, " + his);
                }
                _check(ai.Distinct().Count() == 1, "battle-lieutenant.no-ai: a formation dies out by its losses, and the next wave fills it: with the lieutenant it is as without him (AI: never his " + (ai[0] ? "on" : "off") + ", his without an order " + (ai[1] ? "on" : "off") + ", his under an order " + (ai[2] ? "on" : "off") + ")");
            }

            private void IntoANewOne()
            {
                Army();
                Give("{'say': 'all over', 'men': [{'from': '" + N(R) + "', 'to': '" + N(H) + "'}]}");
                Frames(50);
                Give("{'say': 'a new wing', 'men': [{'from': '" + N(I) + "', 'to': 'left wing', 'men': 8}], 'orders': [{'formation': 'left wing', 'do': 'charge'}]}");
                Frames(50);
                Formation wing = _mine.FormationsIncludingEmpty.FirstOrDefault(f => f.CountOfUnits == 8 && f != F(H));
                _check(wing != null && !wing.IsAIControlled && Does(wing).StartsWith("Charge") && F(I).CountOfUnits == 12 && !F(I).IsAIControlled, "contract, whose men: eight men in a new formation, also when its place in the army was emptied before: mine to lead, and they do what I said (" + (wing == null ? "no such formation: " + string.Join("/", _mine.FormationsIncludingEmpty.Select(f => f.CountOfUnits)) : wing.FormationIndex + ", AI " + (wing.IsAIControlled ? "on" : "off") + ", " + Does(wing)) + "; " + Has() + "; since " + All0(_lieutenant.Since()) + ")");
            }

            private void BeforeTheFight()
            {
                Army(false);
                bool fight = _lieutenant.Fight;
                MySideTaken t = Give("{'say': 'there', 'place': [{'formation': '" + N(R) + "', 'at': [-5, 60], 'shape': 'loose'}]}");
                Frames(20);
                Clean("a place before the fight");
                _check(!fight && t.Any && (t.Any ? _lieutenant.Given.SequenceEqual(new[] { N(R) }) : t.Refused.Count > 0), "battle-lieutenant.my-places: before the fight my word sets the archers down, or it is said why not (refused " + All0(t.Refused) + "; " + Has() + ")");
                Quietly(() => { Set(_m, "_missionMode", MissionMode.Battle); Set(_m, "IsDeploymentFinished", true); });
                Calls.Clear();
                Frames(300);
                if (t.Any) _check(_lieutenant.Given.Contains(N(R)), "contract, on real formations: as the fight begins it keeps the formation it set down (" + Has() + ")");
                Clean("the beginning of the fight");
                Army(false);
                Give(Orders(Order(R, "'do': 'charge'")));
                Frames(20);
                bool waits = !Does(F(R)).StartsWith("Charge");
                Hand(OrderType.StandYourGround, R);
                Quietly(() => { Set(_m, "_missionMode", MissionMode.Battle); Set(_m, "IsDeploymentFinished", true); });
                Calls.Clear();
                Frames(300);
                _check(waits && On(R).Count == 0 && !Does(F(R)).StartsWith("Charge"), "battle-lieutenant.my-hand: an order that waits for the fight to begin is over when I order them by hand while I place my men (" + (waits ? "" : "it didn't wait; ") + Does(F(R)) + "; " + All0(On(R)) + "; " + Has() + ")");
            }

            /// <summary>Set down before the fight they stand there; in the fight they march there instead, and I am told so, once.</summary>
            private void PlaceInTheFight()
            {
                Army(false);
                Vec2 before = F(R).OrderPosition;
                MySideTaken t = Give("{'say': 'there', 'place': [{'formation': '" + N(R) + "', 'at': " + Here(I) + "}]}");
                Frames(5);
                Vec2 there = F(R).OrderPosition, infantry = F(I).CurrentPosition;
                _check(t.Any && there.Distance(before) > 5 && there.Distance(infantry) < 15, "battle-lieutenant.my-places: before the fight my word sets the archers down where I said (from " + before + " to " + there + ", said " + infantry + ")");
                _lieutenant.Since();
                Army();
                HeardHere.Clear();
                before = F(R).OrderPosition;
                t = Give("{'say': 'there', 'place': [{'formation': '" + N(R) + "', 'at': " + Here(I) + "}]}");
                Frames(50);
                there = F(R).OrderPosition; infantry = F(I).CurrentPosition;
                _check(t.Any && t.Refused.Count == 0 && Does(F(R)) == "Move" && there.Distance(before) > 5 && there.Distance(infantry) < 15 && _lieutenant.Given.Contains(N(R)), "battle-lieutenant.place-late: in the fight the archers march where my word wanted them set down (" + Does(F(R)) + " to " + there + ", said " + infantry + "; refused " + All0(t.Refused) + "; " + Has() + ")");
                string line = N(R) + ": the fight had begun, so they march there instead of being set down";
                List<MyTold> told = HeardHere.Where(x => x.Kind == "instead").ToList();
                _check(told.Count == 1 && told[0].Text.TrimEnd('.') == line && told[0].Formation == N(R), "battle-lieutenant.place-late: and I am told so, word for word and once (" + All0(HeardHere.Select(x => x.Kind + ": " + x.Text)) + ")");
                List<string> since = _lieutenant.Since();
                _check(since.Count(x => x.Contains(line)) == 1, "contract, whose men 7: my lieutenant hears it, too, with my next words (" + All0(since) + ")");
                Frames(50);
                _check(HeardHere.Count(x => x.Kind == "instead") == 1 && !_lieutenant.Since().Any(x => x.Contains("instead of being set down")), "contract, whose men 7: and not a second time");
                // a march that can't be given: the line of any such order, and not this one
                HeardHere.Clear();
                t = Give("{'say': 'there', 'place': [{'formation': '" + N(R) + "', 'at': 'spot 77'}]}");
                Frames(50);
                _check(t.Refused.Concat(HeardHere.Select(x => x.Text)).Any(x => x.Contains("spot 77")) && HeardHere.All(x => x.Kind != "instead"), "contract, whose men 7: to a spot nobody knows they can't march: it is said as of any order that couldn't be given, and the line on the march doesn't come (" + All0(t.Refused.Concat(HeardHere.Select(x => x.Kind + ": " + x.Text))) + ")");
            }
            private static readonly List<MyTold> HeardHere = new List<MyTold>();
            private static void HearsHere(List<MyTold> __result) { if (__result != null) HeardHere.AddRange(__result); }

            private void KeptByName()
            {
                Army();
                MySideTaken t = Give("{'say': 'remembered', 'keep': ['my anvil']}");
                _check(t.Refused.Any(x => x.Contains("my anvil")), "battle-lieutenant.own-shelf: it can't remember a written order nobody has written, and says so (" + All0(t.Refused) + ")");
                Give(Orders(Order(R, "'do': 'charge'")));
                Frames(5);
                List<string> since = _lieutenant.Since();
                _check(since.Any(x => x.Contains(N(R)) && x.Contains("charge") && !x.Contains("not given")), "battle-lieutenant.does-what-i-say: it hears afterwards that its order was given (" + All0(since) + ")");
            }

            private void GivenBack()
            {
                Army(false);
                Give(Orders(Order(R, "'do': 'charge'")));
                Frames(5);
                Give("{'say': 'yours', 'give_back': ['" + N(R) + "']}");
                Quietly(() => { Set(_m, "_missionMode", MissionMode.Battle); Set(_m, "IsDeploymentFinished", true); });
                Calls.Clear();
                Frames(100);
                _check(On(R).Count == 0 && !Does(F(R)).StartsWith("Charge") && _lieutenant.Given.Count == 0, "battle-lieutenant.whose-men: I want them back before the fight begins: the order that waited doesn't come (" + Does(F(R)) + "; " + All0(On(R)) + "; " + Has() + ")");
            }

            /// <summary>Sixty battles made up by chance: orders, moves, my hand, other mods, stops, my fall.</summary>
            private void LongPlay()
            {
                var wrong = new List<string>();
                int orders = 0, hands = 0;
                for (int seed = 1; seed <= 60 && wrong.Count < 5; seed++)
                {
                    var r = new Random(seed);
                    Army();
                    FormationClass[] all = { I, R, C, H };
                    bool alive = true;
                    string last = null;
                    string[] dos = { "'do': 'charge'", "'do': 'advance', 'target': 'their infantry'", "'do': 'fall back'", "'do': 'stop'", "'do': 'go', 'at': [20, 10], 'then': {'do': 'charge'}", "'do': 'rules', 'order': 'hold a place', 'at': [10, 0]" };
                    for (int step = 0; step < 40; step++)
                    {
                        FormationClass k = all[r.Next(4)], k2 = all[r.Next(4)];
                        switch (r.Next(8))
                        {
                            case 0: case 1: case 2: Give(Orders(Order(k, dos[r.Next(dos.Length)]), Order(k2, dos[r.Next(dos.Length)])), r.Next(3)); orders++; break;
                            case 3: Give("{'say': 'x', 'men': [{'from': '" + N(k) + "', 'to': '" + N(k2) + "', 'men': 3}]}"); last = "three men from " + N(k) + " to " + N(k2); break;
                            case 4: case 5: if (alive) { Hand(r.Next(2) == 0 ? OrderType.StandYourGround : OrderType.HoldFire, k); hands++; int was = On(k).Count; Frames(r.Next(3)); if (On(k).Count != was && !_lieutenant.Given.Contains(N(k))) wrong.Add("battle " + seed + ", step " + step + ": after my hand " + All0(On(k).Skip(was))); } break;
                            case 6: if (r.Next(3) == 0) StopNow("a key"); break;
                            default: if (alive && r.Next(10) == 0) { Falls(_me); alive = false; } break;
                        }
                        Frames(r.Next(12));
                        if (_out != null) { wrong.Add("battle " + seed + ", step " + step + ": " + _out); break; }
                        if (_touched.Count > 0) { wrong.Add("battle " + seed + ", step " + step + ": touched " + All0(_touched)); break; }
                        if (Calls.Any(AiOn) || all.Any(x => alive && F(x).CountOfUnits > 0 && F(x).IsAIControlled)) { wrong.Add("battle " + seed + ", step " + step + (alive ? "" : ", after my fall") + ": the AI was switched on: " + _ai + "; last answer: " + last + "; " + Has() + "; men " + string.Join("/", all.Select(x => F(x).CountOfUnits))); break; }
                        if (F(G).CountOfUnits != 5 || On(G).Count > 0) { wrong.Add("battle " + seed + ", step " + step + ": the guards " + F(G).CountOfUnits + " " + All0(On(G))); break; }
                    }
                }
                _check(wrong.Count == 0 && orders > 500 && hands > 200, "battle-lieutenant.whose-men: sixty battles made up by chance on real formations, " + orders + " answers and " + hands + " orders by hand: no formation is ever touched that it doesn't have, the AI never switched on, my bodyguards left alone (" + All0(wrong) + ")");
            }
        }
    }
}
