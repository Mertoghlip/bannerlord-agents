using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using BannerlordAgents.Battle;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Shape = TaleWorlds.MountAndBlade.ArrangementOrder.ArrangementOrderEnum;

namespace ShapedBench
{
    /// <summary>
    /// Formations that stand along a line for a while, in the made-up battle of OrderChecks: a large one is laid anew although looking after it takes long, whoever has no place never goes to the
    /// middle of the front, and a march to elsewhere isn't missed. What is private in the module is reached by its name, so that the same checks can be run on older code.
    /// </summary>
    internal static class HeldChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static void All()
        {
            MadeBattle.Ready();
            var h = new Harmony("held.bench");
            h.Patch(typeof(ShapedSeats).GetMethod("Keep", Any), new HarmonyMethod(typeof(HeldChecks).GetMethod(nameof(Looked), Any)));
            h.Patch(typeof(ShapedScene).GetMethod("Stand", Any), new HarmonyMethod(typeof(HeldChecks).GetMethod(nameof(Ground), Any)));
            try
            {
                Say("a large formation", Large);
                Say("men without ground", NoGround);
                Say("men who join", Joined);
                Say("a march announced", Announced);
                Say("the enemy before the fight", Hidden);
            }
            finally { _slow = false; _ground = null; h.UnpatchAll("held.bench"); MadeBattle.Over(); }
        }

        private static void Say(string what, Action check)
        {
            _slow = false;
            _ground = null;
            try { check(); }
            catch (Exception e) { Check.That(what + ": runs to its end", false, OrderChecks.Told(e is TargetInvocationException && e.InnerException != null ? e.InnerException : e)); }
        }

        // ---------------------------------------------------------------- before the fight nothing is told of the enemy

        /// <summary>
        /// While men are being placed the game hides the other army from me when I attack, and the enemy's agent isn't told where mine stand. A question for a line that names one of its formations is
        /// refused by that name, also when nobody has looked at the question before; and nothing is said of what the enemy holds (battle-shaped.face-known).
        /// </summary>
        private static void Hidden()
        {
            foreach (bool theirs in new[] { false, true })
            {
                var b = new MadeBattle(theirs);
                string who = (theirs ? "the enemy's agent" : "my lieutenant") + ": ", enemy = b.Now().Theirs[0].Name, mine = b.Name(0);
                BattleLineTold Ask(string rest) => b.Hands.AskLine(BattleAnswers.Read("{\"orders\": [" + MadeBattle.Order(mine, rest) + "]}").Orders[0]);
                const string own = "\"along\": [[60, -40], [60, 40]]";
                string faces = own + ", \"face\": \"" + enemy + "\"", beside = "\"along\": [[60, -40], {\"behind\": \"" + enemy + "\", \"by\": 5}]";
                BattleLineTold open = Ask(faces), to = Ask(beside), plain = Ask(own);
                Check.That(who + "in the fight a line may face or go by one of their formations", open?.Why == null && to?.Why == null && plain?.HeldBy != null, (open?.Why ?? "faces it") + ", " + (to?.Why ?? "goes by it"));
                MadeBattle.Set(b.Mission, "IsDeploymentFinished", false);
                b.Mission.MissionBehaviors.Add((MissionBehavior)FormatterServices.GetUninitializedObject(typeof(BattleDeploymentMissionController)));
                BattleLineTold shut = Ask(faces), not = Ask(beside), still = Ask(own);
                Check.That(who + "before the fight that name is refused, in a facing and in a place", shut?.Why?.Contains(enemy) == true && not?.Why?.Contains(enemy) == true && not.Length == null, (shut?.Why ?? "numbers are told") + "; " + (not?.Why ?? "numbers are told"));
                Check.That(who + "and a line without such a name is told, but not what the enemy holds of it", still != null && still.Why == null && still.Places > 0 && still.HeldBy == null, still?.Why ?? "places " + still?.Places + ", held " + still?.HeldBy);
            }
        }

        // ---------------------------------------------------------------- a look at its men takes longer than a frame has

        private static bool _slow;
        private static int _looks;
        private static void Looked() { if (!_slow) return; _looks++; var t = Stopwatch.StartNew(); while (t.Elapsed.TotalMilliseconds < 3) { } }

        private static void Large()
        {
            var b = new MadeBattle();
            Formation f = Men(b, 5, 50, true);
            Give(b, OnAWall(f, 50));
            for (int i = 0; i < 3; i++) b.Join(f, new Vec3(i, -30), new Vec3(0, 1), true, false, false);
            ShapedHeld was = BattleShaped.On(f);
            _slow = true;
            _looks = 0;
            int frames = 0;
            while (frames < 100 && ReferenceEquals(BattleShaped.On(f), was)) { Frame(b, 0.02f); frames++; }
            _slow = false;
            Check.That("a formation so large that looking after it takes 3 ms: men who joined it have a place within a second", was != null && !ReferenceEquals(BattleShaped.On(f), was) && frames <= 50, frames + " frames");
            Check.That("and it isn't looked after in every frame meanwhile", _looks <= 3, _looks + " looks");
        }

        // ---------------------------------------------------------------- whoever has no place

        /// <summary>Where the ground carries a man; null: the field's own.</summary>
        private static Func<double, double, bool> _ground;
        private static bool Ground(double __0, double __1, double __2, ref double __3, ref bool __result)
        {
            if (_ground == null) return true;
            __3 = 0;
            __result = Math.Abs(__2) <= 1.2 && _ground(__0, __1);
            return false;
        }

        private static string _differ;
        /// <summary>Everybody without a place, where the game would send him, by each of the doors at which it asks: they must say the same. Null: they don't, and _differ says how.</summary>
        private static Dictionary<Agent, Vec2> Sent(Formation f)
        {
            ShapedHeld h = BattleShaped.On(f);
            var to = new Dictionary<Agent, Vec2>();
            foreach (Agent a in Units(f).Where(a => h.At(a) < 0))
            {
                Vec2 flag = f.GetOrderPositionOfUnit(a).AsVec2;
                // the game has a frame only for a man who walks on land; the made-up ones are neither there nor in the water
                var mode = new IntPtr((long)((UIntPtr)Get(a, "_movementModePointer")).ToUInt64());
                byte was = Marshal.ReadByte(mode);
                Marshal.WriteByte(mode, (byte)AgentMovementMode.Land);
                bool has = a.GetBaseFormationFrame(out WorldPosition frame, out Vec2 way);
                Marshal.WriteByte(mode, was);
                Vec2 on = f.GetCurrentGlobalPositionOfUnit(a, true), stands = a.Position.AsVec2;
                if (!has || frame.AsVec2.Distance(flag) > 0.01f || !way.IsValid || on.Distance(stands) > 0.01f)
                {
                    _differ = "he stands at " + stands + ", his frame " + (has ? "" : "(none) ") + frame.AsVec2 + " looking " + way + ", his flag " + flag + ", on the march " + on;
                    return null;
                }
                to[a] = flag;
            }
            return to;
        }

        private static double Off(Formation f, Vec2 at) => BattleShaped.On(f).Plan.Places.Min(p => Math.Sqrt((p.X - at.x) * (p.X - at.x) + (p.Y - at.y) * (p.Y - at.y)));
        private static double Closest(ICollection<Vec2> at) => at.Count < 2 ? 99 : at.Select((a, i) => at.Skip(i + 1).Select(c => (double)a.Distance(c)).DefaultIfEmpty(99).Min()).Min();

        private static void NoGround()
        {
            var b = new MadeBattle();
            Formation f = Men(b, 0, 30, false);
            List<Agent> men = Units(f);
            for (int i = 0; i < men.Count; i++) Stand(men[i], i % 10, 30 - 2 * (i / 10));
            _ground = (x, y) => Math.Abs(y - 60) < 0.7 && x > -1 && x < 21;   // a dam: only the front finds room on it
            Give(b, Work(b, f, Line(20)));
            ShapedHeld h = BattleShaped.On(f);
            Check.That("on a narrow dam not everybody finds ground", h != null && h.Plan.Places.Count >= 10 && h.Plan.Places.Count < 30, h?.Plan.Places.Count + " places for 30");
            var row = new BattleFormation { Name = b.Name(0), Men = 30 };
            BattleShaped.Row(h, row, false);
            int none = h.Plan.NoRoom, has = 30 - none;
            string words = BattleLines.Words(row.Name, "along its line", BattleLineTold.Of(row));
            Check.That("the row says for how many there is no ground, and doesn't count them as waiting", none > 0 && row.NoRoom == none && row.Waiting == h.Plan.Waiting && row.Places == has - h.Plan.Waiting, "places " + row.Places + ", waiting " + row.Waiting + ", no ground " + row.NoRoom + " of " + none);
            Check.That("and so do the words I read", words.Contains((has - h.Plan.Waiting) + " of 30 men have a place") && words.Contains(none + " find no ground there"), words);
            Dictionary<Agent, Vec2> to = Sent(f);
            Check.That("whoever finds none: the game hears the same of him at each of its questions", to != null, _differ);
            if (to == null) return;
            Check.That("he stays where he stands, and never goes into the front", to.Count == 30 - h.Plan.Places.Count && to.All(a => a.Value.Distance(a.Key.Position.AsVec2) < 0.1f) && to.Values.All(v => Off(f, v) > 1), to.Count + " of them, the nearest " + to.Values.Min(v => Off(f, v)).ToString("0.0") + " m from the front");
            foreach (Agent a in to.Keys) Stand(a, a.Position.x + 1, a.Position.y);   // somebody has pushed them a step aside
            Frame(b, 1);
            Dictionary<Agent, Vec2> later = Sent(f);
            Check.That("his point is his from then on", later != null && to.All(a => later.TryGetValue(a.Key, out Vec2 v) && v.Distance(a.Value) < 0.01f));
            BattleShaped.There(h, out int of);
            Check.That("and he doesn't count as one who has a place", of == h.Plan.Places.Count(p => !p.Waits), of + " of " + h.Plan.Places.Count);

            // they stand on the dam itself, some of them in others' places, and there is no ground behind it; then there is
            b = new MadeBattle();
            f = Men(b, 0, 30, false);
            men = Units(f);
            for (int i = 0; i < men.Count; i++) Stand(men[i], i * 0.68, 60);
            Give(b, Work(b, f, Line(20)));
            Frame(b, 1);
            to = Sent(f);
            Dictionary<Agent, Vec2> way = to?.Where(a => Off(f, a.Value) < 0.6).ToDictionary(a => a.Key, a => a.Value);
            _ground = (x, y) => Math.Abs(y - 60) < 0.7 && x > -1 && x < 21 || y < 59.4 && y > 40;
            for (int i = 0; i < 12; i++) Frame(b, 1);
            later = Sent(f);
            Check.That("one who stands in another's place without ground behind him goes back as soon as there is some", way != null && way.Count > 0 && later != null && way.Keys.All(a => later.TryGetValue(a, out Vec2 v) && Off(f, v) > 0.6 && v.y < 59.5),
                way == null || later == null ? _differ : way.Count + " stood in the way; now " + string.Join(" ", way.Keys.Take(4).Select(a => later.TryGetValue(a, out Vec2 v) ? v.x.ToString("0.0") + "," + v.y.ToString("0.0") : "has a place")));
        }

        private static void Joined()
        {
            var b = new MadeBattle();
            Formation f = Men(b, 0, 20, false);
            Give(b, Work(b, f, Line(20)));
            ToPlaces(f);
            Never(b, f);
            int spare = Math.Max(0, BattleShaped.On(f).Plan.Places.Count - f.CountOfUnits);   // a rank may have more places than men
            for (int i = 0; i < spare + 5; i++) b.Join(f, new Vec3(8 + i, 20), new Vec3(0, 1), false, false, true);
            Dictionary<Agent, Vec2> to = Sent(f);
            Check.That("some join a line that has no place for them yet: nobody goes into the front, also not before we have looked after them", to != null && to.Count >= 5 && to.Values.All(v => Off(f, v) > 1), to == null ? _differ : to.Count + " of them, " + (to.Count == 0 ? 0 : to.Values.Min(v => Off(f, v))).ToString("0.0") + " m from the nearest place");
            Frame(b, 1); Frame(b, 1);   // a few find their point in each look
            to = Sent(f);
            double last = BattleShaped.On(f).Plan.Places.Min(p => p.Y);
            Check.That("then they wait behind the last rank, each at a point of his own", to != null && to.Count >= 5 && to.Values.All(v => v.y < last - 1 && v.y > last - 6 && Off(f, v) > 1) && Closest(to.Values) > 1, to == null ? _differ : string.Join(", ", to.Values.Select(v => v.x.ToString("0.0") + " " + v.y.ToString("0.0"))) + "; the last rank at " + last.ToString("0.0"));
            Frame(b, 1);
            Dictionary<Agent, Vec2> later = Sent(f);
            Check.That("and keep it", to != null && later != null && to.All(a => later.TryGetValue(a.Key, out Vec2 v) && v.Distance(a.Value) < 0.01f));
            ((IDictionary)Get(b.Shaped, "_anew")).Remove(f);
            Frame(b, 1); Frame(b, 0.02f);
            ShapedHeld h = BattleShaped.On(f);
            Check.That("once the line is laid anew each of them has a place in it", Units(f).All(a => h.At(a) >= 0), Units(f).Count(a => h.At(a) < 0) + " without");

            // on a wall, where nobody waits below yet: he stays where he comes from, and the walk stays free
            f = Men(b, 5, 50, true);
            Give(b, OnAWall(f, 50));
            Never(b, f);
            for (int i = 0; i < 3; i++) b.Join(f, new Vec3(20 + i, -30), new Vec3(0, 1), true, false, false);
            Frame(b, 1);
            to = Sent(f);
            Check.That("on a wall whoever joins stays below meanwhile", to != null && to.Count == 3 && to.All(a => a.Value.Distance(a.Key.Position.AsVec2) < 0.1f), to == null ? _differ : to.Count + " of them, " + (to.Count == 0 ? 0 : to.Values.Min(v => Off(f, v))).ToString("0.0") + " m from the nearest place");
        }

        // ---------------------------------------------------------------- a march that is announced and not given yet

        private static void Announced()
        {
            var b = new MadeBattle();
            Formation f = b.Of(0);
            Give(b, Work(b, f, Line(20)));
            ShapedHeld h = BattleShaped.On(f);
            h.Marched();
            bool before = h.Stands(false);   // another thread asks for the places in between
            Set(f, "_movementOrder", MovementOrder.MovementOrderMove(Spot(b, 80, 80)));
            Check.That("a march elsewhere ends the line, also when somebody asked between its announcement and the order", before && !h.Stands(false));
            Set(f, "_movementOrder", MovementOrder.MovementOrderMove(h.Middle));
            Frame(b, 0.02f);
            Check.That("the same march given anew doesn't", h.Stands(false) && ReferenceEquals(BattleShaped.On(f), h));
        }

        // ---------------------------------------------------------------- men, lines and frames

        /// <summary>The line isn't laid anew in this check.</summary>
        private static void Never(MadeBattle b, Formation f) => ((IDictionary)Get(b.Shaped, "_anew"))[f] = 1e6f;

        private static void Frame(MadeBattle b, float dt)
        {
            Set(b.Mission, "_cachedMissionTime", b.Mission.CurrentTime + dt);
            b.Shaped.OnMissionTick(dt);
        }

        private static List<Agent> Units(Formation f) => f.GetUnitsWithoutDetachedOnes().ToList();
        private static WorldPosition Spot(MadeBattle b, double x, double y) => new WorldPosition(b.Mission.Scene, UIntPtr.Zero, new Vec3((float)x, (float)y), false);

        private static Formation Men(MadeBattle b, int slot, int men, bool bows)
        {
            Formation f = b.Of(slot);
            while (f.CountOfUnits < men) b.Join(f, new Vec3(f.CountOfUnits % 10, -5 - f.CountOfUnits / 10), new Vec3(0, 1), bows, false, !bows);
            return f;
        }

        private static void Stand(Agent a, double x, double y) => Marshal.StructureToPtr(new Vec3((float)x, (float)y), new IntPtr((long)((UIntPtr)Get(a, "_positionPointer")).ToUInt64()), false);

        private static void ToPlaces(Formation f)
        {
            ShapedHeld h = BattleShaped.On(f);
            foreach (Agent a in Units(f)) { int i = h.At(a); if (i >= 0) Stand(a, h.Plan.Places[i].X, h.Plan.Places[i].Y); }
        }

        private static List<double[]> Line(double l) => new List<double[]> { new double[] { 0, 60, 0 }, new[] { l, 60, 0.0 } };

        /// <summary>So many shooting places in one row on a walk, a man at each.</summary>
        private static List<ShapedPart> OnAWall(Formation f, int places)
        {
            var ask = new ShapedAsk { Men = f.CountOfUnits, Shooters = f.CountOfUnits, Across = 1.52, Deep = 1.56, Line = new List<double[]> { new double[] { 0, 0, 0 }, new[] { places * 1.3, 0, 0 } }, Look = new double[] { 0, 1 } };
            List<ShapedPlace> all = Enumerable.Range(0, places).Select(i => new ShapedPlace { X = i * 1.3, Y = 0, Z = 0, Fy = 1, View = 0.1, Along = i * 1.3, Floor = 1, Station = i }).ToList();
            return new List<ShapedPart> { new ShapedPart { F = f, Ask = ask, Plan = new ShapedResult { Places = all, CanShoot = places } } };
        }

        private static List<ShapedPart> Work(MadeBattle b, Formation f, List<double[]> line)
        {
            MethodInfo m = typeof(BattleShaped).GetMethod("Work", Any);
            object[] p = m.GetParameters().Select(x => x.HasDefaultValue ? x.DefaultValue : null).ToArray();
            p[0] = new List<Formation> { f }; p[1] = line; p[2] = Shape.Line; p[3] = new double[] { 0, 1 };
            return (List<ShapedPart>)m.Invoke(b.Shaped, p);
        }

        private static void Give(MadeBattle b, List<ShapedPart> parts)
        {
            MethodInfo m = typeof(BattleShaped).GetMethod("Give", Any);
            m.Invoke(b.Shaped, m.GetParameters().Length == 3 ? new object[] { parts, Shape.Line, false } : new object[] { parts, Shape.Line });
        }

        private static FieldInfo Field(object o, string name)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType) if ((t.GetField(name, Any) ?? t.GetField("<" + name + ">k__BackingField", Any)) is FieldInfo f) return f;
            throw new MissingFieldException(o.GetType().Name, name);
        }
        private static void Set(object o, string name, object value) => Field(o, name).SetValue(o, value);
        private static object Get(object o, string name) => Field(o, name).GetValue(o);
    }
}
