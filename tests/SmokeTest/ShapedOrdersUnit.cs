using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BannerlordAgents;
using BannerlordAgents.Battle;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SmokeTest
{
    internal static partial class Program
    {
        private static void ShapedOrdersUnitTests(string root)
        {
            foreach (bool mine in new[] { false, true })
                foreach (string o in new[] {
                    "'along': ['left wall', 'gate']", "'along': 'left wall'", "'along': [10, 20]", "'along': [[10, 20]]", "'along': [[10, 20], [30, 20], 'spot 3']", "'along': ['a','b','c','d','e','f','g','h','i','j','k','l']", "'along': ['a','b','c','d','e','f','g','h','i','j','k','l','m']",
                    "'along': []", "", "'along': null", "'along': {'behind': 'infantry', 'by': 5}", "'along': [{'behind': 'infantry', 'by': 5}, [3, 4]]", "'along': ['left wall'], 'shape': 'shield wall'", "'along': ['left wall'], 'shape': 'wedge'", "'along': ['left wall'], 'shape': 5",
                    "'along': ['left wall'], 'width': 30", "'along': ['left wall'], 'width': 'fit'", "'along': ['left wall'], 'width': 'broad'", "'along': ['left wall'], 'edge': 'inner'", "'along': ['left wall'], 'edge': 'outer'", "'along': ['left wall'], 'edge': 'upper'", "'along': ['left wall'], 'edge': 5",
                    "'along': [[1,2],[3,4]], 'face': [3, 4]", "'along': [[1,2],[3,4]], 'face': 'enemy'", "'along': [[1,2],[3,4]], 'face': 'yard'", "'along': [[1,2],[3,4]], 'face': 'left'", "'along': [[1,2],[3,4]], 'face': 5", "'along': [[1,2],[3,4]], 'then': {'do': 'charge'}", "'along': [[1,2],[3,4]], 'at': [3,4]", "'along': [5, 'a']", "'along': [[1,2],[3]]", "'along': [null, [1,2]]" })
                {
                    BattleAnswer a = BattleAnswers.Read(("{'orders': [{'formation': 'infantry', 'do': 'shape'" + (o == "" ? "" : ", ") + o + "}]}").Replace('\'', '"'), mine: mine);
                    Console.WriteLine((mine ? "MINE " : "THEIRS ") + o + "\n     => " + (a.Orders.Count == 0 ? "none" : JsonConvert.SerializeObject(a.Orders[0], new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore })) + " | " + string.Join(" / ", a.Faults));
                }
            void Members(Type t)
            {
                Console.WriteLine("== " + t.Name);
                foreach (MemberInfo m in t.GetMembers(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Where(m => !(m is Type) && !m.Name.Contains("<"))) Console.WriteLine("   " + m.MemberType + " " + m);
            }
            foreach (Type t in new[] { typeof(BattleOrder), typeof(BattleFacing), typeof(BattleSpot), typeof(BattleLineTold) }) Members(t);
            AppDomain own = AppDomain.CreateDomain("shaped orders", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (MyFormationsUnit)own.CreateInstanceAndUnwrap(typeof(MyFormationsUnit).Assembly.FullName, typeof(MyFormationsUnit).FullName);
                foreach (string line in bench.RunShaped(System.IO.Path.Combine(root, "shaped-orders"))) Console.WriteLine(line);
            }
            finally { AppDomain.Unload(own); }
        }
    }

    internal sealed partial class MyFormationsUnit
    {
        public string[] RunShaped(string dir) { InstalledGame.Find(); CultureInfo.CurrentCulture = new CultureInfo("de-DE"); GoShaped(dir); return _lines.ToArray(); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void GoShaped(string dir)
        {
            try { new Field(Check, dir).RunShaped(_lines); }
            catch (Exception e) { Check(false, "contract: could be tried (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
        }
        private sealed partial class Field
        {
            private BattleShaped _shaped;
            private static void Along0(float dt) { if (_beat != null) { _beat._shaped?.OnMissionTick(dt); } }
            private static Field _beat;
            private void Lines1()
            {
                _shaped = (BattleShaped)Activator.CreateInstance(typeof(BattleShaped), All, null, new object[] { BattleOptions.Read(new[] { "battle_shaped = on" }) }, null);
                Set(_shaped, "Mission", _m);
                ((System.Collections.IList)_m.MissionBehaviors).Add(_shaped); ((System.Collections.IList)_m.MissionLogics).Add(_shaped);
                _beat = this; try { Set(typeof(BattleShaped), "Now", _shaped); } catch (Exception e) { _seen.Add("Now: " + e.Message); }
            }
            private static string Pts(IEnumerable<double[]> l) => l == null ? "null" : string.Join(" ", l.Select(p => "(" + string.Join("/", p.Select(v => v.ToString("0.#", CultureInfo.InvariantCulture))) + ")"));
            private static string Held1(Formation f)
            {
                ShapedHeld h = ShapedDoors.Of(f);
                if (h == null) return "no line";
                var p = h.Plan.Places;
                return "shape " + h.Shape + ", ask men " + h.Ask.Men + " shooters " + h.Ask.Shooters + " across " + h.Ask.Across + " deep " + h.Ask.Deep + " edge " + h.Ask.Edge + " look " + (h.Ask.Look == null ? "null" : string.Join("/", h.Ask.Look.Select(v => v.ToString("0.##")))) + " line " + Pts(h.Ask.Line) + " taken " + (h.Ask.Taken?.Count.ToString() ?? "null")
                    + "; plan " + p.Count + " places, rows " + string.Join(",", p.GroupBy(x => x.Row).Select(g => g.Count())) + ", first " + Pts(p.Take(3).Select(x => new[] { x.X, x.Y, x.Z, x.Fx, x.Fy })) + ", length " + h.Plan.Length + " out " + h.Plan.LeftOut + " held " + h.Plan.Held + " waiting " + h.Plan.Waiting + " why " + h.Plan.Why + "; front " + h.Front + " waitat " + h.WaitAt + " room " + h.Room;
            }
            private void Dump(List<string> to, string rest, FormationClass k)
            {
                to.Add("ORDER " + k + " " + rest + ": since " + All0(_lieutenant.Since()) + "; does " + Does(F(k)) + "; " + Has() + "; seen " + string.Join(" || ", _seen.Where(x => !x.StartsWith("MissingField"))));
                BattleFormation f = Own(k);
                to.Add("   row at " + Pts(new[] { f.At, f.Facing }) + " width " + f.Width + " depth " + f.Depth + " order " + f.Order + " shape " + f.Shape + " there " + f.There + " arrived " + f.Arrived + " nomore " + f.NoMore + " PLACES " + f.Places + " canshoot " + f.CanShoot + " waiting " + f.Waiting + " at " + f.WaitAt + " other " + f.OtherFloors + " length " + f.Length + " held " + f.HeldBy + " out " + f.LeftOut + " thin " + f.Thin + " free " + f.FreeShots + " room " + f.Room);
                to.Add("   held " + Held1(F(k)));
            }
            public void RunShaped(List<string> to)
            {
                Set(typeof(Mission), "_current", TaleWorldsBare());
                Engine(); NoScripts(); Listen();
                var hm = new Harmony("smoketest.shaped-orders");
                foreach (Type t in new[] { typeof(BattleMine), typeof(BattleAgent) }) hm.Patch(AccessTools.DeclaredMethod(t, "OnMissionTick"), prefix: new HarmonyMethod(typeof(Field).GetMethod("Along0", All)));
                to.Add("install " + ShapedDoors.Install() + " " + ShapedDoors.Fault);
                var mp = TaleWorlds.Core.ManagedParameters.Instance;
                foreach (FieldInfo f in mp.GetType().GetFields(All)) to.Add("param field " + f);
                foreach (FieldInfo f in mp.GetType().GetFields(All)) if (f.FieldType == typeof(float[])) { var v = (float[])f.GetValue(mp); to.Add("params " + v.Length); v[(int)TaleWorlds.Core.ManagedParametersEnum.BipedalRadius] = 0.38f; v[(int)TaleWorlds.Core.ManagedParametersEnum.QuadrupedalRadius] = 0.76f; }
                foreach (MethodInfo m in typeof(BattleShaped).GetMethods(All).Where(m => m.Name == "Work" || m.Name == "Give" || m.Name == "Faces" || m.Name == "Edge")) to.Add(m.Name + "(" + string.Join(", ", m.GetParameters().Select(x => x.ParameterType.Name + " " + x.Name + (x.IsOptional ? " = " + x.DefaultValue : ""))) + ")");
                var hh = new Harmony("smoketest.shaped-orders");
                void Try(string what, Action act) { to.Add("##### " + what); try { act(); } catch (Exception e) { to.Add("threw " + e); } }
                void Fresh1(Action more = null) { Hole = null; ShapedDoors.Clear(); Army(); _seen.Clear(); Lines1(); Quietly(() => more?.Invoke()); Frames(3); }
                Holes(hh, to);
                Try("arrows", () =>
                {
                    Fresh1(() => { foreach (Agent a in MenOf(F(R))) Bow(a, 24); });
                    Agent one = MenOf(F(R)).First();
                    Give(Orders(Order(R, "'do': 'shape', 'along': [[40, -20], [40, 20]]"))); Frames(30); Dump(to, "archers with arrows", R);
                    ShapedHeld h = ShapedDoors.Of(F(R)); to.Add("shoots " + h.Shoots(one) + " now " + h.ShootersNow + " free " + Own(R).FreeShots + " arrows " + Own(R).Arrows);
                });
                Try("hole", () =>
                {
                    Fresh1();
                    Hole = p => { double[] at = Off(p); return at[1] > -5 && at[1] < 5; };
                    Give(Orders(Order(I, "'do': 'shape', 'along': [[40, -20], [40, 20]]"))); Frames(30); Dump(to, "hole of 10 m", I);
                    Fresh1();
                    Hole = p => { double[] at = Off(p); return !(at[0] > 39.4 && at[0] < 40.6 && at[1] > -10 && at[1] < 10 || at[0] < 20); };
                    Give(Orders(Order(I, "'do': 'shape', 'along': [[40, -10], [40, 10]]"))); Frames(30); Dump(to, "ledge", I);
                    ShapedHeld h = ShapedDoors.Of(F(I));
                    if (h != null) { to.Add("waits " + string.Join(",", h.Plan.Places.Select(x => x.Waits ? "w" : "p")) + " seats " + string.Join(",", MenOf(F(I)).Select(m => h.At(m)))); int all; BattleShaped.There(h, out all); to.Add("all " + all); }
                    Hole = null;
                });
                Try("stop and face", () =>
                {
                    foreach (string next in new[] { "'do': 'stop', 'face': 'back'", "'do': 'stop', 'shape': 'line'", "'do': 'stop', 'shape': 'loose'" })
                    {
                        Fresh1(); Give(Orders(Order(I, "'do': 'shape', 'along': [[40, -20], [40, 20]]"))); Frames(30);
                        Give(Orders(Order(I, next))); Frames(30); Dump(to, "then " + next, I);
                    }
                });
                Try("places in the field", () =>
                {
                    foreach (string rest in new[] { "'along': ['north hill']", "'along': ['north hill'], 'width': 20", "'along': ['north hill', [40, 20]]", "'along': [[40, -20], [40, 20]], 'face': 'north hill'", "'along': ['spot 1', 'spot 2']", "'along': ['spot 1']" })
                    {
                        Fresh1();
                        _lieutenant.Ground.Things = _lieutenant.Ground.Things ?? new List<BattleThing>();
                        double[] at = _lieutenant.Frame.ToMap(new double[] { 20, -60 });
                        _lieutenant.Ground.Spots = new List<BattleThing> { new BattleThing { Name = "spot 1", Kind = "spot", X = at[0], Y = at[1], Z = 5, Width = 12 }, new BattleThing { Name = "spot 2", Kind = "spot", X = at[0], Y = at[1] + 30, Z = 5, Width = 12 } };
                        _lieutenant.Ground.Things.Add(new BattleThing { Name = "north hill", Kind = "place", X = at[0], Y = at[1], Z = 5 });
                        var hands = (BattleHands)typeof(BattleMine).GetFields(All).First(x => x.FieldType == typeof(BattleHands)).GetValue(_lieutenant);
                        to.Add("spots func " + (hands.Spots != null));
                        hands.Spots = n => n == "spot 1" || n == "spot 2" ? new BattleStand { At = new TaleWorlds.Engine.WorldPosition(_m.Scene, new UIntPtr(7), new Vec3((float)at[0], (float)at[1] + (n == "spot 1" ? 0 : 30), 5), true), Dir = new Vec2(1, 0), Width = 12, Kind = "spot" } : null;
                        MySideTaken t = Give(Orders(Order(I, "'do': 'shape', " + rest))); Frames(30); to.Add("any " + t.Any + " " + All0(t.Refused)); Dump(to, rest, I);
                    }
                });
                Try("metres inside", () =>
                {
                    foreach (bool none in new[] { false, true })
                    {
                        Hole = null; ShapedDoors.Clear(); Siege(false); _seen.Clear(); Lines1(); Frames(3);
                        string A(double x, double y) { double[] o = Off(new Vec2((float)x, (float)y)); return "[" + o[0].ToString("0.0", CultureInfo.InvariantCulture) + ", " + o[1].ToString("0.0", CultureInfo.InvariantCulture) + "]"; }
                        Hole = p => none ? p.x > 100 : p.x > 128 && p.x < 135;
                        string along = "[" + A(130, 20) + ", " + A(130, 50) + "]";
                        MySideTaken t = Give(Orders(Order(I, "'do': 'shape', 'along': " + along))); Frames(30); to.Add("any " + t.Any + " " + All0(t.Refused)); Dump(to, "blocked " + (none ? "all" : "strip") + " " + along, I);
                        Give(Orders(Order(R, "'do': 'go', 'at': " + A(130, 20)))); Frames(30); to.Add("a march there: " + All0(_lieutenant.Since()));
                    }
                    Hole = null;
                });
                Try("written", () =>
                {
                    Fresh1();
                    MySideTaken t = Give("{'say': 'x', 'write': [{'name': 'my line', 'definition': {'name': 'my line', 'start': 'a', 'steps': {'a': {'order': {'do': 'shape', 'along': [[40, -20], [40, 20]], 'shape': 'shield wall'}, 'rules': [{'if': 'done', 'go_on': 'b'}]}, 'b': {'order': {'do': 'charge'}, 'rules': [{'if': 'false', 'end': true}]}}}}], 'orders': [" + Order(I, "'do': 'rules', 'order': 'my line'") + "]}"); Frames(30);
                    to.Add("any " + t.Any + " " + All0(t.Refused)); Dump(to, "written", I);
                    ShapedHeld h = ShapedDoors.Of(F(I)); if (h == null) return;
                    Quietly(() => { int i = 0; foreach (Agent m in MenOf(F(I))) { if (i++ >= 14) break; int s0 = h.At(m); if (s0 >= 0) PutAt(m, (float)h.Plan.Places[s0].X, (float)h.Plan.Places[s0].Y); } });
                    Frames(40); Dump(to, "written, reached", I);
                });
                Try("arrows on", () => to.Add("end"));
            }
            private double[] Off(Vec2 p) { var f = _lieutenant.Frame; double x = p.x - f.X, y = p.y - f.Y; return new[] { x * f.Ax + y * f.Ay, x * f.Ay - y * f.Ax }; }
            private static Func<Vec2, bool> Hole;
            private static void Holed(TaleWorlds.Engine.WorldPosition __instance, ref UIntPtr __result) { if (Hole != null && Hole(__instance.AsVec2)) __result = UIntPtr.Zero; }
            private static void HoledFace3(ref PathFaceRecord __0, Vec3 __1) { if (Hole != null && Hole(__1.AsVec2)) __0 = PathFaceRecord.NullFaceRecord; }
            private static void HoledFace2(ref PathFaceRecord __0, Vec2 __1) { if (Hole != null && Hole(__1)) __0 = PathFaceRecord.NullFaceRecord; }
            private static void HoledMesh(object[] __args, ref UIntPtr __result) { if (Hole != null && __args.OfType<Vec3>().Any(v => Hole(v.AsVec2))) __result = UIntPtr.Zero; }
            private static void Holes(Harmony h, List<string> to)
            {
                foreach (MethodInfo m in typeof(TaleWorlds.Engine.WorldPosition).GetMethods(All).Where(m => m.ReturnType == typeof(UIntPtr) && m.Name.Contains("NavMesh"))) h.Patch(m, postfix: new HarmonyMethod(typeof(Field).GetMethod("Holed", All)));
                foreach (MethodInfo m in typeof(TaleWorlds.Engine.Scene).GetMethods(All).Where(m => m.Name.StartsWith("GetNavMeshFaceIndex") || m.Name.StartsWith("GetNavigationMeshForPosition")))
                {
                    ParameterInfo[] ps = m.GetParameters();
                    if (ps.Length < 2 || !ps[0].ParameterType.IsByRef || ps[0].ParameterType.GetElementType() != typeof(PathFaceRecord)) { to.Add("not patched " + m); continue; }
                    h.Patch(m, postfix: new HarmonyMethod(typeof(Field).GetMethod(ps[1].ParameterType == typeof(Vec2) ? "HoledFace2" : "HoledFace3", All))); to.Add("patched " + m);
                }
            }
            private static ItemObject _bow, _arrows;
            private static ItemObject Item(ItemObject.ItemTypeEnum type, WeaponClass kind, WeaponClass ammo, WeaponFlags flags, short most)
            {
                var item = Bare<ItemObject>(); var data = Bare<WeaponComponentData>();
                foreach (var (name, v) in new (string, object)[] { ("WeaponClass", kind), ("AmmoClass", ammo), ("WeaponFlags", flags), ("MaxDataValue", most) }) try { Set(data, name, v); } catch (MissingFieldException) { }
                var part = Bare<WeaponComponent>();
                FieldInfo list = typeof(WeaponComponent).GetFields(All).First(f => f.FieldType.Name.Contains("List"));
                object l = Activator.CreateInstance(list.FieldType); ((System.Collections.IList)l).Add(data); list.SetValue(part, l);
                foreach (string name in new[] { "ItemComponent", "_itemComponent" }) try { Set(item, name, part); break; } catch (MissingFieldException) { }
                foreach (string name in new[] { "Type", "ItemType" }) try { Set(item, name, type); break; } catch (MissingFieldException) { }
                return item;
            }
            private static void Bow(Agent a, short arrows)
            {
                if (_bow == null) { _bow = Item(ItemObject.ItemTypeEnum.Bow, WeaponClass.Bow, WeaponClass.Arrow, WeaponFlags.RangedWeapon | WeaponFlags.HasString | WeaponFlags.NotUsableWithOneHand, 0); _arrows = Item(ItemObject.ItemTypeEnum.Arrows, WeaponClass.Arrow, WeaponClass.Undefined, WeaponFlags.Consumable | WeaponFlags.AmmoSticksWhenShot, 24); }
                a.Equipment[EquipmentIndex.Weapon0] = new MissionWeapon(_bow, null, null);
                a.Equipment[EquipmentIndex.Weapon1] = new MissionWeapon(_arrows, null, null, arrows);
            }
            private static object TaleWorldsBare() => Bare<Mission>();
        }
    }
}
