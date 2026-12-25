using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using BannerlordAgents;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit recorder-strikers (ontology/units.yaml): whose blow took each man off the field. Written from the unit's entries and its contract alone, without seeing the
        /// code; each check begins with the id of the entry it tests. The replay's half is tests/ontology/recorder_strikers_test.py. Which blow the game reports as whose needs a
        /// battle: recorder.horse-is-its-rider, and how a siege engine's shot is told from its crew's own weapons, are for a reader and the first recording.
        /// </summary>
        private static void RecorderStrikersTests(string root)
        {
            string[] sides = { "attacker", "defender" }, formations = { "t0f0", "t1f5", "t2f9", "t1fx" };
            var kind = new Regex("^(me|unknown|engines:attacker|engines:defender|t[0-9]+f([0-9]|x))$");
            var yesNo = new[] { false, true };

            // every way of asking gives one of the four kinds
            var odd = new List<string>();
            foreach (bool known in yesNo) foreach (bool me in yesNo) foreach (bool engine in yesNo) foreach (string side in sides) foreach (string f in formations.Concat(new[] { null, "" }))
            {
                string name = BattleStrikers.Name(known, me, engine, side, f);
                if (name == null || !kind.IsMatch(name)) odd.Add((known ? "known " : "") + (me ? "me " : "") + (engine ? "engine " : "") + side + " " + (f ?? "null") + " -> " + (name ?? "null"));
            }
            Check(odd.Count == 0, "recorder.striker: a striker is always a formation, myself, one side's engines or unknown (" + (odd.Count == 0 ? "every way of asking" : string.Join("; ", odd.Take(4))) + ")");
            Check(formations.All(f => sides.All(s => BattleStrikers.Name(true, false, false, s, f) == f)), "recorder.striker: a man of a formation strikes for that formation, one in no formation for his team's fx");
            Check(new[] { null, "" }.All(f => sides.All(s => BattleStrikers.Name(true, false, false, s, f) == "unknown")), "recorder.striker: a striker whose formation isn't told is unknown, never an empty name");
            var named = new List<string>();
            foreach (bool me in yesNo) foreach (bool engine in yesNo) foreach (string side in new[] { "attacker", "defender", null }) foreach (string f in new[] { "t1f0", null }) named.Add(BattleStrikers.Name(false, me, engine, side, f));
            Check(named.All(n => n == "unknown"), "game.striker-named: where the game names nobody the striker is unknown, whatever else is told (" + string.Join(", ", named.Distinct().Select(n => n ?? "null")) + ")");

            // a catapult's or ballista's men are its side's engines', mine too when I work it myself
            Check(sides.All(s => formations.Concat(new string[] { null }).All(f => BattleStrikers.Name(true, false, true, s, f) == "engines:" + s)), "recorder.engines-apart: an engine's shot counts as its side's engines, not as its crew's formation");
            Check(sides.All(s => formations.Concat(new string[] { null }).All(f => BattleStrikers.Name(true, true, true, s, f) == "engines:" + s)), "recorder.striker: an engine I work myself counts as the engines, not as me");
            Check(sides.All(s => formations.Concat(new string[] { null }).All(f => BattleStrikers.Name(true, true, false, s, f) == "me")), "recorder.me-apart: my own blow is mine, whatever formation I stand in");

            // the entry's example: I stand among my archers and shoot 40 while they shoot 60, in turns
            var count = new BattleStrikerCount();
            for (int i = 0; i < 100; i++) count.Fell("t1f0", BattleStrikers.Name(true, i % 5 < 2, false, "attacker", "t0f1"));
            Dictionary<string, int> by = count.Take("t1f0");
            Check(Same(by, ("me", 40), ("t0f1", 60)), "recorder.me-apart: my bow kills 40 while my archers kill 60: me 40, the archers 60 (" + Words(by) + ")");

            // every man has his striker, the unnamed too; each formation's are its own, and forgotten once taken
            count = new BattleStrikerCount();
            Check(count.Take("t0f0") == null, "recorder.loss-names-striker: a formation nobody fell in has no strikers");
            count.Fell("t0f0", "t1f0");
            count.Fell("t0f0", "unknown");
            count.Fell("t0f0", "engines:attacker");
            count.Fell("t0f0", "t1f0");
            count.Fell("t0f1", "t1f2");
            by = count.Take("t0f0");
            Check(Same(by, ("t1f0", 2), ("unknown", 1), ("engines:attacker", 1)), "recorder.loss-names-striker: each man is counted with his striker, one the game named nobody for as unknown (" + Words(by) + ")");
            Check(Same(count.Take("t0f1"), ("t1f2", 1)) && count.Take("t0f0") == null && count.Take("t0f1") == null, "recorder.loss-names-striker: taking one formation's leaves the others', and what was taken is not counted again");
            count.Fell("t0f0", "t1f3");
            Dictionary<string, int> next = count.Take("t0f0");
            Check(Same(next, ("t1f3", 1)) && Same(by, ("t1f0", 2), ("unknown", 1), ("engines:attacker", 1)), "recorder.loss-names-striker: the next frame starts from nothing and leaves the last one's numbers as they were (" + Words(next) + "; " + Words(by) + ")");

            // struck down by his own side, even by his own formation
            count = new BattleStrikerCount();
            count.Fell("t0f0", BattleStrikers.Name(true, false, false, "attacker", "t0f1"));
            count.Fell("t0f0", BattleStrikers.Name(true, false, false, "attacker", "t0f0"));
            count.Fell("t0f0", BattleStrikers.Name(true, true, false, "attacker", "t0f1"));
            count.Fell("t0f0", BattleStrikers.Name(true, false, true, "attacker", "t0f1"));
            by = count.Take("t0f0");
            Check(Same(by, ("t0f1", 1), ("t0f0", 1), ("me", 1), ("engines:attacker", 1)), "recorder.own-side-too: a man struck down by his own side is counted like any other (" + Words(by) + ")");

            // a long made-up battle: in every snapshot, and over the whole of it, the strikers add up to the men who fell
            var chance = new Random(20261223);
            string[] fallen = { "t0f0", "t0f1", "t1f0", "t1f2", "t1fx" }, strikers = { "t0f0", "t0f1", "t1f0", "t1fx", "me", "engines:attacker", "engines:defender", "unknown" };
            count = new BattleStrikerCount();
            var fell = fallen.ToDictionary(f => f, f => new Dictionary<string, int>());
            var whole = fallen.ToDictionary(f => f, f => new Dictionary<string, int>());
            var taken = fallen.ToDictionary(f => f, f => new Dictionary<string, int>());
            string wrong = null;
            for (int frame = 1; frame <= 400; frame++)
            {
                for (int i = chance.Next(12); i > 0; i--)
                {
                    string f = fallen[chance.Next(fallen.Length)], s = strikers[chance.Next(strikers.Length)];
                    count.Fell(f, s);
                    fell[f][s] = (fell[f].TryGetValue(s, out int a) ? a : 0) + 1;
                    whole[f][s] = (whole[f].TryGetValue(s, out int b) ? b : 0) + 1;
                }
                foreach (string f in fallen)
                {
                    if (chance.Next(4) == 0) continue;   // no row of this formation in this frame: its men wait for the next
                    Dictionary<string, int> got = count.Take(f);
                    if (!Same(got, fell[f].Select(x => (x.Key, x.Value)).ToArray()) && wrong == null) wrong = "frame " + frame + ", " + f + ": " + Words(got) + " for " + Words(fell[f]);
                    foreach (var x in got ?? new Dictionary<string, int>()) taken[f][x.Key] = (taken[f].TryGetValue(x.Key, out int c) ? c : 0) + x.Value;
                    fell[f].Clear();
                }
            }
            foreach (string f in fallen) foreach (var x in count.Take(f) ?? new Dictionary<string, int>()) taken[f][x.Key] = (taken[f].TryGetValue(x.Key, out int c) ? c : 0) + x.Value;
            Check(wrong == null, "recorder.sums-agree: in every snapshot each formation's losses by striker add up to its men who fell (" + (wrong ?? "400 frames") + ")");
            Check(fallen.All(f => Same(taken[f], whole[f].Select(x => (x.Key, x.Value)).ToArray())), "recorder.sums-agree: and so they do over the whole battle");

            // as the file has it: the header says that strikers are named; a row has `by` only where men fell
            string dir = Path.Combine(root, "battle-strikers");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            var header = new BattleHeader { Kind = "field", Scene = "scn_test", Hz = 2 };
            header.Teams.Add(new BattleTeamRow { Team = 0, Side = "attacker", Role = "player", Men = 100 });
            header.Teams.Add(new BattleTeamRow { Team = 1, Side = "defender", Role = "enemy", Men = 100 });
            string path = BattleLog.Start(dir, header, new DateTime(2026, 12, 23, 18, 0, 0));
            count = new BattleStrikerCount();
            count.Fell("t1f0", "me");
            count.Fell("t1f0", "engines:attacker");
            count.Fell("t1f0", "t0fx");
            count.Fell("t1f0", "t0fx");
            var fr = new BattleFrame { N = 1, T = 0.5 };
            fr.F.Add(new BattleFormationRow { Id = "t0f0", Team = 0, Slot = 0, Men = 95, Fled = 5, By = count.Take("t0f0") });
            fr.F.Add(new BattleFormationRow { Id = "t1f0", Team = 1, Slot = 0, Men = 94, Killed = 3, Wounded = 1, Fled = 2, By = count.Take("t1f0") });
            BattleLog.Add(fr);
            BattleLog.Finish(new BattleRecordEnd { T = 0.5, Frames = 1 });
            JObject[] lines = File.ReadAllLines(path).Select(JObject.Parse).ToArray();
            JToken ran = lines[1]["f"][0], hit = lines[1]["f"][1];
            Check((int)lines[0]["version"] >= 3, "recorder.old-recordings: a new recording's header is version 3 or later, so that it can be told from the older ones (" + lines[0]["version"] + ")");
            Check(hit["by"] is JObject o && o.Count == 3 && (int)o["me"] == 1 && (int)o["engines:attacker"] == 1 && (int)o["t0fx"] == 2, "recorder.loss-names-striker: the row in the file names each striker with his men (" + hit["by"]?.ToString(Newtonsoft.Json.Formatting.None) + ")");
            Check(((JObject)ran).Property("by") == null && (int)ran["fled"] == 5, "recorder.loss-names-striker: men who ran away have no striker, and a row without fallen men has no `by`");
            Check(hit["by"].Sum(x => (int)((JProperty)x).Value) == (int)hit["killed"] + (int)hit["wounded"], "recorder.sums-agree: and in the file they add up to its killed and knocked out");

            // what can be told of the recorder itself without a battle: which of the game's calls it makes, and its two time limits
            AppDomain own = AppDomain.CreateDomain("the battle recorder's calls", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (RecorderCallsBench)own.CreateInstanceAndUnwrap(typeof(RecorderCallsBench).Assembly.FullName, typeof(RecorderCallsBench).FullName);
                foreach (string line in bench.Run()) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }

        private static bool Same(Dictionary<string, int> got, params (string striker, int men)[] want)
        {
            if (want.Length == 0) return got == null;
            return got != null && got.Count == want.Length && want.All(w => got.TryGetValue(w.striker, out int n) && n == w.men);
        }

        private static string Words(Dictionary<string, int> by) => by == null ? "none" : string.Join(", ", by.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + " " + x.Value));
    }

    /// <summary>
    /// The battle recorder's own code, read as compiled (no battle, no game started), in a domain that has the game's DLLs. It reaches a part of three rules only: a reader checks the
    /// rest. Each line it returns is a check: "+" or "-", then its words.
    /// </summary>
    internal sealed class RecorderCallsBench : MarshalByRefObject
    {
        public string[] Run()
        {
            InstalledGame.Find();
            return Checks();
        }

        private static readonly Dictionary<short, OpCode> Codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (OpCode)f.GetValue(null)).ToDictionary(c => c.Value);
        private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        private static IEnumerable<MethodBase> Methods(Type t) => t.GetMethods(Declared).Cast<MethodBase>().Concat(t.GetConstructors(Declared)).Concat(t.GetNestedTypes(Declared).SelectMany(Methods));

        /// <summary>Everything a method calls (as tokens of its module) and every fraction written in it.</summary>
        private static void Read(MethodBase m, Action<int> calls, Action<double> number)
        {
            byte[] il;
            try { il = m.GetMethodBody()?.GetILAsByteArray(); } catch (Exception) { return; }   // no body to read
            for (int i = 0; il != null && i < il.Length;)
            {
                OpCode code = il[i] == 0xFE ? Codes[(short)(0xFE00 | il[i + 1])] : Codes[il[i]];
                i += code.Size;
                switch (code.OperandType)
                {
                    case OperandType.InlineNone: break;
                    case OperandType.ShortInlineBrTarget: case OperandType.ShortInlineI: case OperandType.ShortInlineVar: i += 1; break;
                    case OperandType.InlineVar: i += 2; break;
                    case OperandType.InlineI8: i += 8; break;
                    case OperandType.InlineR: number(BitConverter.ToDouble(il, i)); i += 8; break;
                    case OperandType.InlineSwitch: i += 4 + 4 * BitConverter.ToInt32(il, i); break;
                    case OperandType.InlineMethod: calls(BitConverter.ToInt32(il, i)); i += 4; break;
                    default: i += 4; break;
                }
            }
        }

        private static string Name(MethodBase m)
        {
            Type t = m.DeclaringType;
            return (t.IsGenericType ? t.GetGenericTypeDefinition() : t).FullName + "." + m.Name;
        }

        private static MethodBase Called(MethodBase by, int token)
        {
            try
            {
                return by.Module.ResolveMethod(token, by.DeclaringType.IsGenericType ? by.DeclaringType.GetGenericArguments() : null, by.IsGenericMethod ? by.GetGenericArguments() : null);
            }
            catch (Exception) { return null; }
        }

        private static string[] Checks()
        {
            var numbers = new HashSet<double>();
            var calls = new HashSet<string>();
            var ofTheGame = new Dictionary<string, MethodBase>();
            foreach (MethodBase m in Methods(typeof(BattleStrikers).Assembly.GetType("BannerlordAgents.BattleRecorder", true)))
                Read(m, token =>
                {
                    MethodBase c = Called(m, token);
                    if (c?.DeclaringType == null) return;
                    calls.Add(Name(c));
                    if (c.DeclaringType.Assembly.GetName().Name.StartsWith("TaleWorlds", StringComparison.Ordinal)) ofTheGame[Name(c)] = c;
                }, d => numbers.Add(d));

            // what the game's own battle code calls
            var byTheGame = new HashSet<string>();
            foreach (string name in new[] { "TaleWorlds.MountAndBlade", "SandBox" })
            {
                Type[] types;
                Assembly dll = Assembly.Load(name);
                try { types = dll.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
                var seen = new HashSet<int>();
                foreach (Type t in types) foreach (MethodBase m in t.GetMethods(Declared).Cast<MethodBase>().Concat(t.GetConstructors(Declared)))
                    Read(m, token =>
                    {
                        if (!seen.Add(token)) return;
                        MethodBase c = Called(m, token);
                        if (c?.DeclaringType != null) byTheGame.Add(Name(c));
                    }, d => { });
            }
            var lines = new List<string>();
            void Say(bool ok, string what) => lines.Add((ok ? "+" : "-") + what);

            // the campaign's own readings (the date, the place, what kind of battle it is) are no battle code's; the two of FormationAI are plain readings of a list, in the recorder since 0.34.0
            var known = new HashSet<string> { "TaleWorlds.MountAndBlade.FormationAI.get_BehaviorCount", "TaleWorlds.MountAndBlade.FormationAI.GetBehaviorAtIndex" };
            List<string> strange = ofTheGame.Where(c => c.Value.DeclaringType.Assembly.GetName().Name != "TaleWorlds.CampaignSystem" && !byTheGame.Contains(c.Key) && !known.Contains(c.Key)).Select(c => c.Key).OrderBy(c => c).ToList();
            Say(ofTheGame.Count > 40 && byTheGame.Count > 4000 && strange.Count == 0, "recorder.only-reads: every call it makes into the game is one the game's own battle code makes (" + (strange.Count == 0 ? ofTheGame.Count + " calls" : string.Join(", ", strange)) + ")");

            // it listens (to orders given, as a behaviour of the mission) and reads; none of its calls gives, moves, changes or strikes
            var acts = new Regex("^(set_|Set|Give|Issue|Order|Move|Teleport|Transfer|Split|Kill|Die|Make|Fade|Force|Change|Update|Apply|Add|Remove|Clear|Reset|Spawn|Create|Destroy|Disable|Enable|Start|Stop|End|Play|Retreat|Panic|Register|Handle|Tick)");
            List<string> acting = ofTheGame.Where(c => !c.Value.DeclaringType.Assembly.GetName().Name.StartsWith("TaleWorlds.Library", StringComparison.Ordinal) && acts.IsMatch(c.Value.Name) && c.Key != "TaleWorlds.MountAndBlade.Mission.AddMissionBehavior")
                .Select(c => c.Key).OrderBy(c => c).ToList();
            Say(acting.Count == 0, "recorder.only-reads: none of its calls into the game gives an order, moves a man or changes anything (" + (acting.Count == 0 ? "none" : string.Join(", ", acting)) + ")");

            Say(numbers.Contains(2.0) && numbers.Contains(0.5) && calls.Contains("BannerlordAgents.Diag.Alarm"), "recorder.keeps-its-time: it knows its two limits, 2 ms a snapshot and 0.5 ms in between, and raises alarms (its numbers: " + string.Join(", ", numbers.OrderBy(n => n)) + ")");
            Say(ofTheGame.ContainsKey("TaleWorlds.MountAndBlade.Agent.get_RiderAgent"), "recorder.horse-is-its-rider: it asks the game who rides the horse that struck");
            return lines.ToArray();
        }
    }
}
