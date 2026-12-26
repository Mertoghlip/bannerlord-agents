using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BannerlordAgents;
using BannerlordAgents.Battle;
using HarmonyLib;
using Newtonsoft.Json;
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
                foreach (string line in bench.RunShaped(Path.Combine(root, "shaped-orders"))) Console.WriteLine(line);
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
            public void RunShaped(List<string> to)
            {
                Set(typeof(Mission), "_current", TaleWorldsBare());
                Engine(); NoScripts(); Listen();
                var hm = new Harmony("smoketest.shaped-orders");
                foreach (Type t in new[] { typeof(BattleMine), typeof(BattleAgent) }) hm.Patch(AccessTools.DeclaredMethod(t, "OnMissionTick"), prefix: new HarmonyMethod(typeof(Field).GetMethod("Along0", All)));
                to.Add("install " + ShapedDoors.Install() + " " + ShapedDoors.Fault);
                foreach (string rest in new[] { "'along': [[40, -20], [40, 20]]", "'along': [[40, -20], [40, 20]], 'shape': 'shield wall', 'face': [1, 0]", "'along': [[40, -20], [60, 0], [40, 20]], 'width': 30, 'face': 'enemy', 'then': {'do': 'charge'}" })
                {
                    try
                    {
                        Army(); _seen.Clear(); Lines1(); Frames(3);
                        to.Add("frame " + JsonConvert.SerializeObject(_lieutenant.Frame) + " now " + (BattleShaped.Now == _shaped) + " lines " + _shaped.Lines + " reading " + _shaped.Reading + string.Join("; ", _seen));
                        MySideTaken t = Give(Orders(Order(I, "'do': 'shape', " + rest)));
                        Frames(30);
                        to.Add("LINE " + rest + " any " + t.Any + ", refused " + All0(t.Refused) + "; since " + All0(_lieutenant.Since()) + "; does " + Does(F(I)) + "; calls " + All0(On(I)) + "; " + Has() + "; seen " + string.Join(" || ", _seen.Where(x => !x.StartsWith("MissingField"))));
                        to.Add("   row " + JsonConvert.SerializeObject(Own(I), new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore }));
                        to.Add("   held " + Held1(F(I)));
                    }
                    catch (Exception e) { to.Add("threw " + e); }
                }
            }
            private static object TaleWorldsBare() => Bare<Mission>();
        }
    }
}
