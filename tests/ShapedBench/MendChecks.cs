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
    /// What a fresh reader found in the battle's own part of the shaped formation, in the made-up battle of OrderChecks: my orders go in through the game's own order menu (OrderController), an
    /// agent's by its words, and what is looked at is who stands where afterwards. What is private in the module is reached by its name, so that the same checks can be run on older code.
    /// </summary>
    internal static class MendChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static void All()
        {
            MadeBattle.Ready();
            Engine.On("IMBMission.IsPositionInsideBoundaries", a => _ground && ((Vec2)a[1]).Length < 1000);
            Engine.On("IMBMission.GetStraightPathToTarget", a => { var w = (WorldPosition)a[2]; w.SetVec2((Vec2)a[1]); return w; });   // the game asks this for a click and a drag
            Engine.On("IMBAgent.GetScriptedFlags", a => Flags.TryGetValue(a[0], out int f) ? f : 0);
            Engine.On("IMBAgent.SetScriptedFlags", a => { Flags[a[0]] = (int)a[1]; return null; });
            var h = new Harmony("mend.bench");
            void In(MethodBase m, string by) { if (m == null) throw new MissingMethodException(by); h.Patch(m, new HarmonyMethod(typeof(MendChecks).GetMethod(by, Any))); }
            In(typeof(ShapedLine).GetMethod("Plan", Any), nameof(Planning));
            In(typeof(BattleShaped).GetMethod("Hold", Any), nameof(Holding));
            In(typeof(ShapedCastle).GetMethod("Look", Any, null, new[] { typeof(int[]), typeof(int), typeof(IShapedGround) }, null), nameof(OneLook));
            In(typeof(Formation).GetMethod("OnUnitAddedOrRemoved", Any), nameof(Counting));
            In(typeof(Agent).GetMethod("ForceUpdateCachedAndFormationValues", Any), nameof(Learning));
            In(typeof(ShapedScene).GetMethod("Stand", Any), nameof(OnTheWalls));
            In(typeof(ShapedScene).GetMethod("Free", Any), nameof(OverTheWalls));
            try
            {
                Say("own ground", OwnGround);
                Say("the same line turned on a wall", Turned);
                Say("aiming with care", Careful);
                Say("men without a place", WithoutRoom);
                Say("facing sent with a march", AlongAMarch);
                Say("how long a facing holds", Holds);
                Say("stopped on the way", Stopped);
                Say("the battle's own turn", OwnTurn);
                Say("riders", Riders);
                Say("the key for facing", Key);
                Say("a scatter without archers", NobodyLeft);
                Say("the inner edge, bit by bit", Yard);
                Say("an agent's other words", OtherWords);
                Say("the same line for one who has it and one who hasn't", Joins);
                Say("a line others hold from end to end", AllTaken);
                Say("an error in the shaped part", Errors);
                Say("the castle looked through later", Later);
                Say("which edge of a wall, told before the castle is looked through", Edges);
                Say("my own stop along a line", StopsAlongIt);
                Say("a thin line", Thin);
                Say("archers and men with shields on the ground", InFront);
                Say("men who come back to a line", ComeBack);
                Say("one formation in a frame", OneAFrame);
                Say("my word at once", Quickly);
                Say("what an order of mine to five formations takes", Five);
            }
            finally { _ground = true; _planning = _holding = null; _walls = null; h.UnpatchAll("mend.bench"); MadeBattle.Over(); }
        }

        private static void Say(string what, Action check)
        {
            _ground = true;
            _slow = _quiet = _still = false;
            _walls = null;
            _trees = null;
            _planning = _holding = null;
            Flags.Clear();
            var t = Stopwatch.StartNew();
            try { check(); }
            catch (Exception e) { Check.That(what + ": runs to its end", false, OrderChecks.Told(e is TargetInvocationException && e.InnerException != null ? e.InnerException : e)); }
            if (t.Elapsed.TotalSeconds > 1) Console.WriteLine("        " + what + ": " + t.Elapsed.TotalSeconds.ToString("0.0") + " s");
        }

        // ---------------------------------------------------------------- own ground (1)

        private static void OwnGround()
        {
            var b = new MadeBattle();
            Formation f = Men(b, 7, 100, false);
            // a half ring round a breach at 0, 60, its men looking in
            double[] Round(double r, double degrees) => new[] { r * Math.Cos(degrees * Math.PI / 180), 60 + r * Math.Sin(degrees * Math.PI / 180), 0 };
            List<double[]> ring = Enumerable.Range(0, 41).Select(i => Round(12, 180.0 * i / 40)).ToList();
            Give(b, Work(b, f, ring, Shape.ShieldWall, new[] { 0.0, -1 }), Shape.ShieldWall, false);
            ToPlaces(f);
            int front = BattleShaped.On(f).Front;
            Enemies(b, Enumerable.Range(0, 7).Select(i => Round(10.5, 70 + 6 * i)));
            Check.That("for somebody else the enemy holds that piece of the ring", Work(b, b.Of(0), ring, Shape.ShieldWall, new[] { 0.0, -1 })[0].Plan.Held > 3);
            Menu(b, f).SetOrder(OrderType.LookAtEnemy);
            Frame(b);
            ShapedHeld h = BattleShaped.On(f);
            Check.That("a ring in contact, told to face the enemy: it doesn't open where he pushes", h != null && h.Front >= front - 1 && h.Plan.Held < 0.5, h == null ? "the line is gone" : h.Front + " of " + front + " at the front, " + h.Plan.Held.ToString("0.0") + " m left to him");
            Enemies(b, Enumerable.Range(0, 31).Select(i => Round(10.5, 6 * i)));
            Menu(b, f).SetOrder(OrderType.LookAtEnemy);
            Frame(b); Frame(b);
            Check.That("with enemies along all of it the ring still stands", BattleShaped.On(f) != null);
            ShapedPart other = Work(b, f, BattleShaped.On(f)?.Ask.Line ?? ring, Shape.Line, new[] { 0.0, -1 })[0];
            Check.That("in the other spacing its ground stays its own", other.Plan.Why == null && other.Plan.Held < 0.5, other.Plan.Why ?? other.Plan.Held.ToString("0.0") + " m left to him");
            h = BattleShaped.On(f);
            _ground = false;
            Menu(b, f).SetOrder(OrderType.LookAtEnemy);
            Frame(b); Frame(b);
            Check.That("when it can't be turned the old line stands, and its men look where they looked", h != null && ReferenceEquals(BattleShaped.On(f), h) && h.Stands());
        }

        // ---------------------------------------------------------------- who keeps his place, and who aims with care (5, 6)

        /// <summary>Forty shooting places on a walk of 52 m, ten on a tower's top over its middle.</summary>
        private static List<ShapedPlace> Walk()
        {
            var st = new List<ShapedPlace>();
            for (int i = 0; i < 40; i++) st.Add(new ShapedPlace { X = i * 1.3, Y = 0, Z = 0, Fy = -1, View = 0.1 + 0.001 * (i % 7), Along = i * 1.3, Floor = 1, Station = i });
            for (int i = 0; i < 10; i++) st.Add(new ShapedPlace { X = 20 + i, Y = -1, Z = 6, Fy = -1, View = 0.05, Along = 20 + i, Floor = 2, Station = 40 + i });
            st.Sort((a, b) => a.Along.CompareTo(b.Along));
            return st;
        }

        private static List<ShapedPart> OnTheWall(Formation f, List<ShapedPlace> places)
        {
            var ask = new ShapedAsk { Men = f.CountOfUnits, Shooters = f.CountOfUnits, Line = new List<double[]> { new double[] { 0, 0, 0 }, new double[] { 52, 0, 0 } }, Look = new[] { 0.0, -1 } };
            return new List<ShapedPart> { new ShapedPart { F = f, Ask = ask, Plan = new ShapedResult { Places = places, CanShoot = places.Count } } };
        }

        private static void Turned()
        {
            var b = new MadeBattle();
            Formation f = Men(b, 5, 50, true);
            List<ShapedPlace> all = Walk();
            Give(b, OnTheWall(f, all), Shape.Line, false);
            ToPlaces(f);
            Dictionary<Agent, int> had = Units(f).ToDictionary(a => a, a => all[BattleShaped.On(f).At(a)].Station);
            foreach (Agent a in Units(f).Where((a, i) => i == 5 || i == 17 || i == 33).ToList()) Fall(a);
            // three have fallen, the three places with the least view with them, and the game has turned the formation already when the order reaches us
            List<ShapedPlace> fresh = all.OrderByDescending(p => p.View).ThenBy(p => p.Station).Take(47).OrderBy(p => p.Along).ToList();
            f.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
            Give(b, OnTheWall(f, fresh), Shape.Line, true);
            ShapedHeld h = BattleShaped.On(f);
            int moved = Units(f).Count(a => h.At(a) < 0 || fresh[h.At(a)].Station != had[a]);
            Check.That("a line on a wall, three fallen, told to face the same side: nearly everybody keeps his place", f.CountOfUnits == 47 && moved <= 6, moved + " of " + f.CountOfUnits + " go to another place");
        }

        private static void Careful()
        {
            var b = new MadeBattle();
            Formation f = Men(b, 5, 50, true);
            Give(b, OnTheWall(f, Walk()), Shape.Line, false);
            Check.That("whoever has a shooting place aims with care", Care() == 50, Care());
            Give(b, Work(b, f, Straight(40), Shape.Line, new[] { 0.0, 1 }), Shape.Line, false);
            Check.That("after a new line on the ground nobody does any more", Care() == 0, Care() + " still do");
        }

        private static void WithoutRoom()
        {
            var b = new MadeBattle();
            Formation f = Men(b, 5, 53, true);
            Give(b, OnTheWall(f, Walk()), Shape.Line, false);   // three of them found no ground
            ShapedHeld was = BattleShaped.On(f);
            for (int i = 0; i < 6; i++) Frame(b, 0.6f);
            Check.That("a line isn't laid anew again and again for men who found no room", was != null && ReferenceEquals(BattleShaped.On(f), was));
        }

        // ---------------------------------------------------------------- what is an order of facing, and for how long (2, 3)

        /// <summary>Scattered round x, 0 at our places already, each man with a bow at a station of his own, a metre from the next.</summary>
        private static void Scatter(MadeBattle b, Formation f, double x = 0)
        {
            f.SetArrangementOrder(ArrangementOrder.ArrangementOrderScatter);
            f.SetMovementOrder(MovementOrder.MovementOrderMove(Spot(b, x, 0)));
            List<Agent> men = Units(f).Where(a => BattleField.Has(a).Bow).ToList();
            var plan = new ShapedResult { Places = men.Select((a, i) => new ShapedPlace { X = x + i, Y = 0, Z = 0, Fy = 1, View = 0.1, Along = i, Floor = 1, Station = i }).ToList() };
            var h = new ShapedHeld(f, new ShapedAsk { Men = f.CountOfUnits, Shooters = men.Count, From = new[] { x, 0, 0 } }, plan, Shape.Scatter, true, b.Shaped.At);
            Field(h, "Enemy")?.SetValue(h, f.FacingOrder.OrderEnum == FacingOrder.FacingOrderEnum.LookAtEnemy);
            Call(b, "Hear", h);
            Call(b, "Sit", h, men, men.Select((a, i) => i).ToArray());
        }

        private static void AlongAMarch()
        {
            var b = new MadeBattle();
            Formation f = b.Of(5);
            f.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
            Scatter(b, f);
            // a click close by: the game marches them there and says "face the enemy" with it
            WorldPosition near = Spot(b, 1, 0);
            Menu(b, f).SetOrderWithTwoPositions(OrderType.MoveToLineSegment, near, near);
            Frame(b);
            Check.That("a click-march that brings \"face the enemy\" along is no order to face him", Told(b).Count == 0 && f.OrderPosition.Distance(near.AsVec2) < 0.1f, Told(b).Count);
            Menu(b, f).SetOrder(OrderType.LookAtEnemy);
            Frame(b);
            Check.That("given by itself it is one, and \"face the enemy\" stays their ordinary facing", Told(b).Count == 1 && f.FacingOrder.OrderEnum == FacingOrder.FacingOrderEnum.LookAtEnemy);
            Direction(b, f, new Vec2(1, 0));
            Frame(b);
            bool east = f.FacingOrder.OrderEnum == FacingOrder.FacingOrderEnum.LookAtDirection;
            Menu(b, f).SetOrder(OrderType.Charge);
            Frame(b);
            Check.That("told to face a direction and then sent off the wall, they face the enemy again as before", east && f.FacingOrder.OrderEnum == FacingOrder.FacingOrderEnum.LookAtEnemy && !BattleShaped.Scatters(f));

            // a line I drag says itself which way it faces: to the south here
            f = b.Of(1);
            f.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
            Scatter(b, f);
            Menu(b, f).SetOrderWithTwoPositions(OrderType.MoveToLineSegment, Spot(b, 70, 40), Spot(b, 40, 40));
            for (int i = 0; i < 3; i++) Frame(b, 0.6f);
            Check.That("a line I drag elsewhere keeps the direction I dragged", f.FacingOrder.OrderEnum == FacingOrder.FacingOrderEnum.LookAtDirection && f.FacingOrder.GetDirection(f).y < -0.9f && Told(b).Count == 0, f.FacingOrder.OrderEnum + " " + f.FacingOrder.GetDirection(f));
        }

        private static void Holds()
        {
            var b = new MadeBattle();
            int slot = 0;
            foreach (string how in new[] { "a charge", "a march 10 m on", "all of them gone", "a march 1 m on" })
            {
                Formation f = b.Of(new[] { 0, 1, 4, 5 }[slot++]);   // scattered in the yard: at none of our places
                f.SetArrangementOrder(ArrangementOrder.ArrangementOrderScatter);
                f.SetMovementOrder(MovementOrder.MovementOrderMove(Spot(b, 5, 5)));
                Menu(b, f).SetOrder(OrderType.LookAtEnemy);
                Frame(b);
                bool told = Told(b).Contains(f);
                if (how == "a charge") Menu(b, f).SetOrder(OrderType.Charge);
                else if (how == "a march 10 m on") Menu(b, f).SetOrderWithPosition(OrderType.Move, Spot(b, 15, 5));
                else if (how == "a march 1 m on") Menu(b, f).SetOrderWithPosition(OrderType.Move, Spot(b, 6, 5));
                else foreach (Agent a in Units(f)) Fall(a);
                Frame(b);
                bool stays = how == "a march 1 m on";
                Check.That("told to face the enemy, then " + how + ": " + (stays ? "it still holds" : "it is forgotten"), told && Told(b).Contains(f) == stays, told + ", then " + Told(b).Contains(f));
            }
        }

        // ---------------------------------------------------------------- stopped on the way (9)

        private static void Stopped()
        {
            var b = new MadeBattle();
            Set(b.Shaped, "_reads", true);   // a castle's battle
            Formation f = b.Of(5);
            foreach (Agent a in Units(f)) Stand(a, 60, 0, 0);
            f.ForceCalculateCaches();
            Scatter(b, f);
            b.Say("{\"formation\": \"" + b.Name(5) + "\", \"do\": \"stop\"}");
            float to = f.OrderPosition.x;
            b.Frame(1);
            var asked = (IDictionary)Get(b.Shaped, "_later");
            var ours = (Func<Formation, bool>)Delegate.CreateDelegate(typeof(Func<Formation, bool>), b.Shaped, typeof(BattleShaped).GetMethod("Scattered", Any));
            Check.That("an agent's \"stop\" to scattered men on their way: they aren't scattered anew round where they stand", to > 50 && !BattleShaped.Scatters(f) && !asked.Contains(f) && ours(f), "sent to " + to.ToString("0") + (asked.Contains(f) ? ", places were looked for" : ""));
            b.Say("{\"formation\": \"" + b.Name(5) + "\", \"do\": \"go\", \"at\": [30, 30]}");
            Check.That("with the next order they are again", !ours(f));

            f = b.Of(1);
            Scatter(b, f);
            ToPlaces(f);
            Menu(b, f).SetOrder(OrderType.StandYourGround);
            b.Frame(1);
            Check.That("my own \"stop\" to scattered men at their places: they stay there", BattleShaped.Scatters(f));
            foreach (Agent a in Units(f)) Stand(a, 60, 0, 0);
            Menu(b, f).SetOrder(OrderType.StandYourGround);
            b.Frame(1);
            Check.That("and on their way there they stop", !BattleShaped.Scatters(f));
        }

        // ---------------------------------------------------------------- the battle's own turn (11)

        private static void OwnTurn()
        {
            var b = new MadeBattle();
            Formation f = b.Of(0);
            Give(b, Work(b, f, Straight(30), Shape.Line, new[] { 0.0, 1 }), Shape.Line, false);
            ShapedHeld was = BattleShaped.On(f);
            Direction(b, f, new Vec2(0, -1));
            Check.That("an order of facing touches nobody in the screen's turn", was != null && ReferenceEquals(BattleShaped.On(f), was));
            Frame(b);
            Check.That("and is carried out in the battle's next one", BattleShaped.On(f)?.Way.y < -0.9f, BattleShaped.On(f)?.Way.y);
            // an agent's word about the same men that is still waiting doesn't undo mine
            b.Shaped.Faces(f, new Vec2(0, -1));
            Direction(b, f, new Vec2(0, 1));
            for (int i = 0; i < 4; i++) Frame(b);
            Check.That("told by an agent to look one way and right after by me to look the other: my word counts", BattleShaped.On(f)?.Way.y > 0.9f, BattleShaped.On(f)?.Way.y);
            // the game asks for the places before we have heard of the order
            was = BattleShaped.On(f);
            f.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
            f.Arrangement.OnFormationFrameChanged(true);
            Check.That("asked for the places in between, the line hasn't ended", was != null && !was.Over);

            f = b.Of(5);
            Scatter(b, f);
            Set(ShapedDoors.Of(f), "Plan", null);   // whatever may be wrong with ours while the game gives an order
            string thrown = null;
            try { f.SetMovementOrder(MovementOrder.MovementOrderStop); }
            catch (Exception e) { thrown = OrderChecks.Told(e); }
            Check.That("an order to march never throws into the game", thrown == null, thrown);
        }

        // ---------------------------------------------------------------- riders (7)

        private static void Riders()
        {
            var b = new MadeBattle();
            Formation f = b.Of(2);
            List<ShapedPart> parts = Work(b, f, Straight(60), Shape.Line, new[] { 0.0, 1 }, true);
            f.SetRidingOrder(RidingOrder.RidingOrderDismount);
            Give(b, parts, Shape.Line, false);
            Check.That("a line that lets riders dismount is laid for men on foot", BattleShaped.On(f)?.Ask.Mounted == false);
            f.SetRidingOrder(RidingOrder.RidingOrderMount);
            Check.That("once they have mounted again the next line is laid for riders", Work(b, f, Straight(60), Shape.Line, new[] { 0.0, 1 })[0].Ask.Mounted);
        }

        // ---------------------------------------------------------------- the menu's key for facing (8)

        private static void Key()
        {
            MethodInfo install = typeof(ShapedMenu).GetMethod("Key", Any);
            if (install != null) Check.That("the menu's key for facing is found", (bool)install.Invoke(null, null));
            Type key = Assembly.Load("TaleWorlds.MountAndBlade.View").GetType("TaleWorlds.MountAndBlade.View.VisualOrders.Orders.ToggleOrders.ToggleFacingVisualOrder", true);
            object order = Activator.CreateInstance(key, "order_toggle_facing");
            // true: it offers a direction next; false: it offers the enemy
            bool Way(Formation x) => (bool)key.GetMethod("GetFormationHasOrder", Any).Invoke(order, new object[] { x });
            var b = new MadeBattle();
            Formation f = b.Of(0);
            f.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
            Check.That("for men who aren't at our places the key is the game's", Way(f));
            Give(b, Work(b, f, Straight(30), Shape.Line, new[] { 0.0, 1 }), Shape.Line, false);
            bool first = Way(f);
            Menu(b, f).SetOrder(OrderType.LookAtEnemy);
            bool at = Way(f);
            Frame(b);
            bool second = Way(f);
            Direction(b, f, new Vec2(0, 1));
            Frame(b);
            Check.That("a drawn line: the key offers the enemy, then a direction, then the enemy again", !first && at && second && !Way(f), first + " " + at + " " + second + " " + Way(f));
            f = b.Of(5);
            f.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
            Scatter(b, f);
            first = Way(f);
            Menu(b, f).SetOrder(OrderType.LookAtEnemy);
            Frame(b);
            Check.That("scattered men who were told nothing yet: first the enemy, then a direction", !first && Way(f), first + " " + Way(f));
        }

        // ---------------------------------------------------------------- nobody left, and the time of a frame (13)

        private static void NobodyLeft()
        {
            var b = new MadeBattle();
            Formation f = b.Of(5);
            int bows = f.CountOfUnits;
            for (int i = 0; i < 5; i++) b.Join(f, new Vec3(i, -8), new Vec3(0, 1), false, false, true);
            Scatter(b, f);
            int before = Care();
            foreach (Agent a in Units(f).Where(a => BattleField.Has(a).Bow).ToList()) a.Formation = b.Of(1);
            Frame(b, 1);
            Check.That("a scatter whose last archers have gone elsewhere: nobody aims with care for its places any more", before == bows && Care() == 0 && f.CountOfUnits == 5 && ShapedDoors.Of(f)?.Seated.Count == 0, before + " did, " + Care() + " do, " + ShapedDoors.Of(f)?.Seated.Count + " places are still given");
        }

        private static int _looks;
        private static bool _slow;
        private static bool OneLook() { if (!_slow) return true; _looks++; var t = Stopwatch.StartNew(); while (t.Elapsed.TotalMilliseconds < 1) { } return false; }

        private static void Yard()
        {
            var b = new MadeBattle();
            var castle = (ShapedCastle)FormatterServices.GetUninitializedObject(typeof(ShapedCastle));
            var beside = new Dictionary<long, List<int[]>>();
            foreach (string name in new[] { "_wanted", "_asked", "_looked" }) { FieldInfo x = typeof(ShapedCastle).GetField(name, Any); x.SetValue(castle, Activator.CreateInstance(x.FieldType)); }
            Set(castle, "_inside", beside);
            Set(castle, "_offered", Enumerable.Range(0, 100000).Select(i => new[] { i }).ToList());   // the rest of the castle is never through, so that nothing asks this one for more
            MethodInfo square = typeof(ShapedCastle).GetMethod("Key", Any, null, new[] { typeof(double), typeof(double) }, null);
            for (int i = 0; i < 20; i++) beside[(long)square.Invoke(castle, new object[] { 2.0 * i, 0.0 })] = Enumerable.Range(0, 4).Select(k => new[] { -i, k }).ToList();
            Set(b.Shaped, "_castle", castle);
            Formation f = b.Of(0);
            _slow = true;
            _looks = 0;
            List<ShapedPart> parts = Work(b, f, Straight(38), Shape.Line, new[] { 0.0, 1 });
            Check.That("a line beside an inner edge that isn't looked through yet: no more than 2 ms of it in this frame", _looks > 0 && _looks <= 4, _looks + " looks of 1 ms");
            Give(b, parts, Shape.Line, false);
            ShapedHeld was = BattleShaped.On(f);
            int frames = 0, most = 0;
            while (frames < 400 && ReferenceEquals(BattleShaped.On(f), was)) { _looks = 0; Frame(b); frames++; most = Math.Max(most, _looks); }
            Check.That("the rest comes in the frames that follow, and then the line is laid once more", most <= 4 && BattleShaped.On(f) != null && !ReferenceEquals(BattleShaped.On(f), was) && !BattleShaped.On(f).Blind, frames + " frames, " + most + " looks at most in one");
            was = BattleShaped.On(f);
            for (int i = 0; i < 10; i++) Frame(b, 1);
            Check.That("once, and not again and again", ReferenceEquals(BattleShaped.On(f), was));
        }

        // ---------------------------------------------------------------- an agent's order (4, 10, 12)

        private static string Line(MadeBattle b, int s, string with = "") => "{\"formation\": \"" + b.Name(s) + "\", \"do\": \"shape\", \"along\": [[60, -40], [60, 40]], \"shape\": \"line\"" + with + "}";
        private static string Stop(MadeBattle b, int s, string with) => "{\"formation\": \"" + b.Name(s) + "\", \"do\": \"stop\", " + with + "}";
        private static string Said(MadeBattle b, params string[] orders) { try { return string.Join(" | ", b.Say(orders)); } catch (Exception e) { return "it threw " + OrderChecks.Told(e); } }

        private static void OtherWords()
        {
            var b = new MadeBattle();
            Formation f = Men(b, 0, 60, false);   // enough to stand shoulder to shoulder along all of it
            b.Frame(0.02f);
            string said = Said(b, Line(b, 0));
            Check.That("an agent's line is given", said.EndsWith(": given") && BattleShaped.On(f) != null, said);
            ShapedHeld h = BattleShaped.On(f);
            if (h != null) ToPlaces(f);   // told to stop on their way there, the line would be over
            said = Said(b, Line(b, 0, ", \"shoot\": false"));
            Check.That("the same line with \"hold your fire\": they hold it, and nobody is laid out anew", said.EndsWith(": given") && f.FiringOrder.OrderEnum == FiringOrder.RangedWeaponUsageOrderEnum.HoldYourFire && ReferenceEquals(BattleShaped.On(f), h), said);
            said = Said(b, Line(b, 0, ", \"shoot\": false"));
            Check.That("word for word once more: as before", said.EndsWith(": as before"), said);
            b.Walk(f);   // on the way there the line would be over (battle-shaped.stop-on-the-way)
            said = Said(b, Stop(b, 0, "\"shoot\": true"));
            b.Frame(0.02f);
            Check.That("\"stop\" with \"shoot\" to men along a line: they shoot, and the line stands", f.FiringOrder.OrderEnum == FiringOrder.RangedWeaponUsageOrderEnum.FireAtWill && ReferenceEquals(BattleShaped.On(f), h), said);
            said = Said(b, Stop(b, 0, "\"ride\": \"dismount\""));
            b.Frame(0.02f);
            Check.That("a second \"stop\" with another word: they dismount, and the line still stands", f.RidingOrder.OrderEnum == RidingOrder.RidingOrderEnum.Dismount && ReferenceEquals(BattleShaped.On(f), h), said);
            Enemies(b, new double[0][], -200);
            said = Said(b, Stop(b, 0, "\"face\": \"enemy\""));
            b.Frame(0.02f); b.Frame(0.5f);
            Check.That("\"stop\" with \"face the enemy\": the line stays and turns to him, and the order is still held", BattleShaped.On(f)?.Way.y < -0.9f && b.Hands.Holds(0), said + ", way " + BattleShaped.On(f)?.Way.y);
            said = Said(b, Line(b, 0, ", \"face\": [1, 0]"));
            Check.That("the same line with another facing: it turns, and keeps its ground", said.EndsWith(": given") && BattleShaped.On(f)?.Way.y > 0.9f && ReferenceEquals(BattleShaped.On(f).Ask.Line, h.Ask.Line), said + ", way " + BattleShaped.On(f)?.Way.y);
            Enemies(b, Enumerable.Range(0, 60).Select(i => new[] { i * 1.4 - 42, 61.5, 0 }));
            said = Said(b, Line(b, 0, ", \"face\": [1, 0], \"width\": 20"));
            Check.That("with the enemy along all of it and another width it is laid all the same: that ground is its own", said.EndsWith(": given") && BattleShaped.On(f)?.Plan.Held < 0.5, said + ", " + BattleShaped.On(f)?.Plan.Held + " m left to him");
        }

        private static void Joins()
        {
            var b = new MadeBattle();
            Said(b, Line(b, 0));
            b.Frame(10);
            string said = Said(b, Line(b, 0, ", \"shoot\": false"), Line(b, 7));
            double[] Ends(int s) => BattleShaped.On(b.Of(s))?.Plan.Places.Where(p => p.Row == 0).Select(p => p.X).OrderBy(x => x).ToArray() ?? new double[0];
            double[] first = Ends(0), second = Ends(7);
            Check.That("one has the line already and gets another word, another one gets the same line in that answer: they share it side by side, the first on the left", first.Length > 0 && second.Length > 0 && first.Last() < second[0] && b.Of(0).FiringOrder.OrderEnum == FiringOrder.RangedWeaponUsageOrderEnum.HoldYourFire,
                said + (first.Length > 0 && second.Length > 0 ? ", from " + first[0].ToString("0") + " to " + first.Last().ToString("0") + " and from " + second[0].ToString("0") + " to " + second.Last().ToString("0") : ""));
        }

        private static void AllTaken()
        {
            var b = new MadeBattle();
            Men(b, 0, 60, false);
            Said(b, Line(b, 0));
            b.Frame(10);
            string said = Said(b, Line(b, 4, ", \"then\": {\"do\": \"charge\"}"));
            Check.That("a line on which others stand from end to end: an agent's order for it is refused in words", said.Contains(": not given, nobody can stand along that line") && !b.Hands.Holds(4), said);
            // by my own hand they may wait behind it, and have reached nothing
            Formation f = b.Of(4);
            Give(b, Work(b, f, BattleShaped.On(b.Of(0)).Ask.Line, Shape.Line, new[] { 0.0, 1 }), Shape.Line, false);
            ShapedHeld h = BattleShaped.On(f);
            Check.That("and where everybody only waits, nobody has reached the line", h != null && h.Plan.Places.All(p => p.Waits) && !BattleShaped.Reached(h), h?.Plan.Places.Count(p => !p.Waits) + " have a place");
        }

        private static Action _planning, _holding;
        private static void Planning() => _planning?.Invoke();
        private static void Holding() => _holding?.Invoke();

        private static void Errors()
        {
            void Broken() => throw new InvalidOperationException("made up");
            object Held(MadeBattle x, int s) => ((Array)Get(x.Hands, "_held")).GetValue(s);
            string Go(MadeBattle x, int s) => "{\"formation\": \"" + x.Name(s) + "\", \"do\": \"go\", \"at\": [30, " + (s * 20 - 40) + "]}";
            foreach (bool given in new[] { false, true })
            {
                var b = new MadeBattle();
                Said(b, Go(b, 0), Go(b, 1));
                object was = Held(b, 0), other = Held(b, 1);
                Vec2 to = b.Of(0).OrderPosition;
                if (given) _holding = Broken; else _planning = Broken;
                string said = Said(b, Line(b, 0));
                _planning = _holding = null;
                Check.That("an error while an agent's line is " + (given ? "given" : "worked out") + ": that order is refused, ours is over for the battle, and every other order stands",
                    said.Contains(": not given, ") && BattleShaped.Now == null && was != null && ReferenceEquals(Held(b, 0), was) && ReferenceEquals(Held(b, 1), other) && b.Of(0).OrderPosition.Distance(to) < 0.1f, said);
            }
        }

        private static void Later()
        {
            var b = new MadeBattle();
            Set(b.Shaped, "_reads", true);   // the castle is still being read
            Formation f = b.Of(MadeBattle.Guards);
            // my guards are ordered once: nobody holds the order afterwards
            string said = Said(b, "{\"formation\": \"" + b.Name(MadeBattle.Guards) + "\", \"do\": \"shape\", \"along\": \"" + MadeBattle.Ridge + "\", \"shape\": \"line\"}");
            float first = BattleShaped.On(f)?.Middle.AsVec2.y ?? 0;
            Direction(b, f, new Vec2(0, -1));
            b.Frame(0.02f);
            bool turned = BattleShaped.On(f)?.Way.y < -0.9f && !b.Hands.Holds(MadeBattle.Guards);
            // now the walls are known, and the ridge turns out to lie 20 m farther on
            b.Hands.Spots = n => new BattleStand { Kind = "place", At = Spot(b, 0, 90), Dir = new Vec2(0, 1), Width = 40 };
            Set(b.Shaped, "_reads", false);
            for (int i = 0; i < 10; i++) b.Frame(0.6f);
            ShapedHeld now = BattleShaped.On(f);
            Check.That("a line given once while the castle was being looked through finds its way by its names afterwards", now != null && Math.Abs(first - 70) < 1 && Math.Abs(now.Middle.AsVec2.y - 90) < 1, said + ", laid at " + first.ToString("0") + ", then at " + now?.Middle.AsVec2.y.ToString("0"));
            Check.That("and what its men were told to face meanwhile stands", turned && now?.Way.y < -0.9f, now?.Way.y);
        }

        // ---------------------------------------------------------------- on a real castle's wall (12)

        /// <summary>The walking ground of a map out of the game's own files; no wall hides anything.</summary>
        private static ShapedCastle _walls;
        /// <summary>Or level ground with something on it where nobody can stand; and how often it was asked about.</summary>
        private static Func<double, double, bool> _trees;
        private static int _asked;
        private static bool OnTheWalls(double __0, double __1, double __2, ref double __3, ref bool __result)
        {
            if (_trees != null) { _asked++; __3 = 0; __result = Math.Abs(__2) <= 1.2 && !_trees(__0, __1); return false; }
            if (_walls == null) return true;
            int i = _walls.Near(__0, __1, __2, 1.2);
            __3 = i < 0 ? __2 : _walls.Place(i)[2];
            __result = i >= 0;
            return false;
        }
        private static bool OverTheWalls(ref bool __result) { if (_walls == null) return true; __result = true; return false; }

        private static void Edges()
        {
            const string scene = "sturgia_castle_siege_001";
            string game = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(typeof(Mission).Assembly.Location)));
            string folder = new[] { "SandBox", "SandBoxCore" }.Select(m => System.IO.Path.Combine(game, "Modules", m, "SceneObj", scene)).FirstOrDefault(System.IO.Directory.Exists);
            if (folder == null) { Console.WriteLine("        " + scene + " isn't installed: passed over"); return; }
            ShapedCastle castle = _walls = ShapedCastle.Read(folder, "level_3 siege", new[] { 28, 71, 81, 91 }, out string fault);
            Check.That("the castle can be read", castle != null, fault);
            if (castle == null) return;
            castle.Work(new ShapedScene(null), () => true);
            // 15 m of a walk with an edge on both sides, along the outer one
            List<double[]> line = null;
            double x = 0, y = 0;
            foreach (ShapedCastle.Station s in castle.Stations)
            {
                List<double[]> edge = s.Inside ? null : castle.Outer(s.X, s.Y, s.Z);
                if (edge == null || edge.Count < 2) continue;
                edge = ShapedFiles.Trim(edge, 15, new[] { s.X, s.Y, s.Z });
                x = y = 0;
                bool both = true;
                foreach (double[] p in edge)
                {
                    both &= castle.Edge(p[0], p[1], p[2], false, out double ox, out double oy, out double far) && castle.Edge(p[0], p[1], p[2], true, out double ix, out double iy, out double near) && near > far + 1 && ix * ox + iy * oy < -0.8;
                    if (!both) break;
                    castle.Edge(p[0], p[1], p[2], true, out double jx, out double jy, out double _);
                    x += jx; y += jy;
                }
                double l = Math.Sqrt(x * x + y * y);
                if (!both || l < 0.8 * edge.Count) continue;
                x /= l; y /= l;
                line = edge;
                break;
            }
            Check.That("it has a walk with an edge over the field and one over the yard", line != null);
            if (line == null) return;
            foreach (bool told in new[] { false, true })
            {
                var b = new MadeBattle();
                Set(b.Shaped, "_reads", true);   // while I draw, the castle isn't looked through yet
                Formation f = Men(b, 5, 20, true);
                Give(b, Work(b, f, line, Shape.Line, new[] { -x, -y }), Shape.Line, false);
                bool stood = BattleShaped.On(f) != null;
                if (told) { Direction(b, f, new Vec2((float)x, (float)y)); Frame(b); }
                Set(b.Shaped, "_castle", castle);
                for (int i = 0; i < 20 && (i < 2 || BattleShaped.On(f)?.Blind != false); i++) Frame(b, 0.6f);
                ShapedHeld h = BattleShaped.On(f);
                int inward = h == null ? 0 : h.Plan.Places.Count(p => p.Station >= 0 && p.Fx * x + p.Fy * y > 0.3), outward = h == null ? 0 : h.Plan.Places.Count(p => p.Station >= 0 && p.Fx * x + p.Fy * y < -0.3);
                Check.That("a line along the outer edge, drawn while the castle is looked through" + (told ? ", its men then told to face the yard: afterwards they stand over the yard" : ": afterwards its men look out"),
                    stood && inward + outward > 0 && (told ? inward > outward : outward > inward), outward + " shooting places look out, " + inward + " into the yard");
            }
        }

        // ---------------------------------------------------------------- what the join had left

        private static void StopsAlongIt()
        {
            var b = new MadeBattle();
            foreach (bool there in new[] { true, false })
            {
                Formation f = b.Of(there ? 0 : 1);
                Give(b, Work(b, f, Straight(30).Select(p => new[] { p[0], there ? 0 : 40, 0 }).ToList(), Shape.Line, new[] { 0.0, 1 }), Shape.Line, false);
                if (there) ToPlaces(f); else foreach (Agent a in Units(f)) Stand(a, 0, -60, 0);
                Menu(b, f).SetOrder(OrderType.StandYourGround);
                f.Arrangement.OnFormationFrameChanged(true);   // the game may ask for the places before our turn
                Frame(b); Frame(b, 1);
                ShapedHeld h = BattleShaped.On(f);
                if (there) Check.That("my \"stop\" to men who stand along a line: it stands on", h != null && h.Stands(), f.GetReadonlyMovementOrderReference().OrderEnum);
                else Check.That("and on their way to it they stop, and it is over", h == null && f.GetReadonlyMovementOrderReference().OrderEnum == MovementOrder.MovementOrderEnum.Stop, f.GetReadonlyMovementOrderReference().OrderEnum);
            }
        }

        private static void Thin()
        {
            var b = new MadeBattle();
            string Of(int men, double across) { ShapedPart p = Work(b, Men(b, 6, men, false), Straight(across), Shape.Line, new[] { 0.0, 1 })[0]; return BattleShaped.Thin(p) ? "thin" : "not thin"; }
            // men stand 1.52 m apart in this spacing, so from 3.04 m on there is room for one more between two of them
            string two = Of(2, 2.4) + ", " + Of(2, 4), five = Of(5, 11) + ", " + Of(5, 13.5);
            Check.That("two men: thin as soon as a third would fit between them", two == "not thin, thin", two);
            Check.That("five men: the same, by the four gaps between them", five == "not thin, thin", five);
        }

        private static void InFront()
        {
            var b = new MadeBattle();
            Formation f = Men(b, 0, 26, false);
            for (int i = 0; i < 26; i++) b.Join(f, new Vec3(i % 10, -2 - i / 10), new Vec3(0, 1), true, false, false);   // the archers stand nearer to the line
            foreach (Shape shape in new[] { Shape.Line, Shape.ShieldWall })
            {
                Give(b, Work(b, f, Straight(shape == Shape.Line ? 40 : 20), shape, new[] { 0.0, 1 }), shape, false);
                ShapedHeld h = BattleShaped.On(f);
                int bows = Units(f).Count(a => BattleField.Has(a).Bow && h.At(a) >= 0 && h.Plan.Places[h.At(a)].Row == 0);
                Check.That("on the ground, " + (shape == Shape.Line ? "in line" : "in a shield wall") + ": men with shields stand in front, archers behind them", h.Front <= 27 && bows <= Math.Max(0, h.Front - 26), bows + " archers among the " + h.Front + " in front");
            }
        }

        private static void ComeBack()
        {
            var b = new MadeBattle();
            Formation f = b.Of(9);
            Give(b, Work(b, f, Straight(30), Shape.Line, new[] { 0.0, 1 }), Shape.Line, false);
            ShapedHeld was = BattleShaped.On(f);
            List<Agent> away = Units(f).Take(2).ToList();
            foreach (Agent a in away) f.DetachUnit(a, false);   // as at a pile of stones
            for (int i = 0; i < 6; i++) Frame(b, 0.6f);
            bool stood = ReferenceEquals(BattleShaped.On(f), was);
            foreach (Agent a in away) f.AttachUnit(a);
            for (int i = 0; i < 6; i++) Frame(b, 0.6f);
            Check.That("two of ten men throw stones for a while: the line isn't laid anew for the eight, nor again when they are back", stood && ReferenceEquals(BattleShaped.On(f), was), stood ? "laid anew when they were back" : "laid anew for the eight");
        }

        private static int _given;
        /// <summary>How many formations got their places in each frame, until nothing comes any more.</summary>
        private static List<int> Frames(MadeBattle b, int frames, float dt = 0.02f, bool ours = false)
        {
            var l = new List<int>();
            for (int i = 0; i < frames; i++) { _given = 0; if (ours) Frame(b, dt); else b.Frame(dt); l.Add(_given); }
            return l;
        }
        private static string Told(List<int> frames) => frames.Sum() + " times in " + (frames.FindLastIndex(n => n > 0) + 1) + " frames, at most " + frames.Max() + " in one";

        private static void OneAFrame()
        {
            _holding = () => _given++;
            int[] five = { 0, 1, 4, 5, 7 };
            var b = new MadeBattle();
            // an answer comes in while the battle runs: nothing of it is done at once
            void Take(params string[] orders) => b.Hands.TakeMine(b.Book.Take(BattleAnswers.Read("{\"orders\": [" + string.Join(", ", orders) + "]}", true), b.Mission.CurrentTime, b.Now()), b.Now, b.Ground);
            string Beside()
            {
                var ends = five.Select(s => BattleShaped.On(b.Of(s))?.Plan.Places.Where(p => p.Row == 0).Select(p => p.X).ToList()).ToList();
                if (ends.Any(e => e == null)) return "one stands along no line";
                for (int i = 0; i + 1 < five.Length; i++) if (ends[i].Max() >= ends[i + 1].Min()) return b.Name(five[i]) + " and " + b.Name(five[i + 1]) + " overlap";
                return null;
            }
            Take(five.Select(s => Line(b, s)).ToArray());
            List<int> frames = Frames(b, 16);
            Check.That("five formations get one line in one answer: one gets its places in each frame, and in the end they share it side by side", frames.Max() == 1 && Beside() == null, Told(frames) + (Beside() is string no ? "; " + no : ""));
            Check.That("each of the five orders is still held", five.All(b.Hands.Holds));
            for (int i = 0; i < 3; i++) b.Frame(1);
            Check.That("and stays so", five.All(b.Hands.Holds) && Beside() == null, Beside());

            // I fall, and the game's AI takes all of them for a moment
            foreach (int s in five) b.Of(s).SetControlledByAI(true);
            _given = 0;
            b.Hands.TakeBack(five.Select(b.Name));
            int at = _given;
            frames = Frames(b, 12);
            Check.That("taken back from the game's AI: one after the other gets its line again", at <= 1 && frames.Max() <= 1 && at + frames.Sum() == 5 && five.All(s => !b.Of(s).IsAIControlled) && Beside() == null, at + " at once, then " + Told(frames));

            b = new MadeBattle();
            Set(b.Shaped, "_reads", true);
            Take(five.Select(s => Line(b, s)).ToArray());
            Frames(b, 16);
            Set(b.Shaped, "_reads", false);
            frames = Frames(b, 120, 0.02f, true);
            Check.That("the castle is looked through afterwards: the five get their shares again, one in each frame, each once", frames.Max() == 1 && frames.Sum() == 5 && Beside() == null, Told(frames) + (Beside() is string bad ? "; " + bad : ""));
        }

        /// <summary>The men learn of their places as after any order of the game's; that part is the engine's, and the made-up one is far slower.</summary>
        private static bool _still;
        private static bool Learning() => !_still;

        private static void Quickly()
        {
            var b = new MadeBattle();
            int[] five = { 0, 1, 4, 5, 7 };
            for (int i = 0; i < five.Length; i++) { Formation f = b.Of(five[i]); int y = 20 * i; Give(b, Work(b, f, Straight(20).Select(p => new[] { p[0], y, 0.0 }).ToList(), Shape.Line, new[] { 0.0, 1 }), Shape.Line, false); }
            Enemies(b, new double[0][], -200);
            OrderController menu = b.Mission.PlayerTeam.PlayerOrderController;
            Menu(b, b.Of(five[0]));
            foreach (int s in five.Skip(1)) { foreach (Agent a in Units(b.Of(s))) Set(a, "_health", 100f); menu.SelectFormation(b.Of(s)); }
            menu.SetOrder(OrderType.LookAtEnemy);
            int frames = 0;
            while (frames < 20 && five.Any(s => !(BattleShaped.On(b.Of(s))?.Way.y < -0.9f))) { typeof(BattleShaped).GetProperty("Gave", Any)?.SetValue(b.Shaped, true); Frame(b); frames++; }   // in each frame somebody else has just got his places
            Check.That("five lines told to face the enemy by my hand, while an agent gives orders in every frame: all have turned within a tenth of a second", frames <= 6, frames + " frames");
        }

        private static void Five()
        {
            var b = new MadeBattle();
            int[] five = { 0, 1, 4, 5, 7 };
            foreach (int s in five) Men(b, s, 200, s == 1 || s == 5);
            MethodInfo m = typeof(BattleShaped).GetMethod("Work", Any);
            _still = true;
            var grounds = new Dictionary<string, Func<double, double, bool>>
            {
                ["open ground"] = (x, y) => false,
                ["a wood"] = (x, y) => { double u = x - 7 * Math.Floor(x / 7) - 3.5, v = y - 6 * Math.Floor(y / 6) - 3; return u * u + v * v <= 0.8; }   // the same as in OpenChecks
            };
            foreach (KeyValuePair<string, Func<double, double, bool>> g in grounds)
                foreach (bool arc in new[] { false, true })
                {
                    double plan = 0, give = 0;
                    for (int turn = 0; turn < 3; turn++)       // the first ones are compiled as they run
                    {
                        _trees = g.Value;
                        _asked = 0;
                        double r = 100 + turn;
                        object[] p = m.GetParameters().Select(q => q.HasDefaultValue ? q.DefaultValue : null).ToArray();
                        p[0] = five.Select(b.Of).ToList();
                        p[1] = Enumerable.Range(0, 61).Select(i => arc ? new[] { r * Math.Sin((i - 30) * Math.PI / 80), r * Math.Cos((i - 30) * Math.PI / 80), 0 } : new[] { i * 4.0 - 120, 60 + turn, 0 }).ToList();
                        p[2] = Shape.ShieldWall;
                        p[3] = new[] { 0.0, 1 };
                        var t = Stopwatch.StartNew();
                        var parts = (List<ShapedPart>)m.Invoke(b.Shaped, p);
                        plan = t.Elapsed.TotalMilliseconds;
                        t.Restart();
                        Give(b, parts, Shape.ShieldWall, false);
                        give = t.Elapsed.TotalMilliseconds;
                    }
                    Console.WriteLine("        an order of mine to five formations of 200 men along " + (arc ? "an arc of 235 m" : "240 m") + " on " + g.Key + ": worked out in " + plan.ToString("0.0") + " ms, " + _asked + " looks at the ground, given in " + give.ToString("0.0") + " ms");
                }
            _still = false;
            Check.That("all five stand along it", five.All(s => BattleShaped.On(b.Of(s)) != null));
        }

        // ---------------------------------------------------------------- orders and men

        private static bool _ground = true;
        private static readonly Dictionary<object, int> Flags = new Dictionary<object, int>();
        private static int Care() => Flags.Values.Count(f => (f & (int)Agent.AIScriptedFrameFlags.RangerCanMoveForClearTarget) != 0);

        /// <summary>My order menu, with this formation chosen.</summary>
        private static OrderController Menu(MadeBattle b, Formation f)
        {
            OrderController c = b.Mission.PlayerTeam.PlayerOrderController;
            foreach (Agent a in Units(f)) Set(a, "_health", 100f);
            c.ClearSelectedFormations();
            c.SelectFormation(f);
            if (!c.SelectedFormations.Contains(f)) throw new InvalidOperationException("the game's menu doesn't let me choose " + b.Name(f.Index));
            return c;
        }

        private static void Direction(MadeBattle b, Formation f, Vec2 way) { Vec2 to = f.OrderPosition + way * 50; Menu(b, f).SetOrderWithPosition(OrderType.LookAtDirection, Spot(b, to.x, to.y)); }

        private static List<Agent> Units(Formation f) => f.GetUnitsWithoutDetachedOnes().ToList();
        private static List<double[]> Straight(double l) => new List<double[]> { new double[] { 0, 0, 0 }, new[] { l, 0, 0.0 } };
        private static IDictionary Told(MadeBattle b) => (IDictionary)Get(b.Shaped, "_toward");
        private static WorldPosition Spot(MadeBattle b, double x, double y) => new WorldPosition(b.Mission.Scene, UIntPtr.Zero, new Vec3((float)x, (float)y), false);

        /// <summary>A formation of so many men.</summary>
        private static Formation Men(MadeBattle b, int slot, int men, bool bows)
        {
            Formation f = b.Of(slot);
            if (f.CountOfUnits >= men) return f;
            _quiet = true;
            while (f.CountOfUnits < men) b.Join(f, new Vec3(f.CountOfUnits % 10, -5 - f.CountOfUnits / 10), new Vec3(0, 1), bows, false, !bows);
            _quiet = false;
            f.OnUnitAddedOrRemoved();
            return f;
        }

        /// <summary>Many join at once: the game counts all of them anew for each who comes, here it does so once, at the end.</summary>
        private static bool _quiet;
        private static bool Counting() => !_quiet;

        /// <summary>A frame of ours alone, where no agent has anything to say.</summary>
        private static void Frame(MadeBattle b, float dt = 0.02f)
        {
            Set(b.Mission, "_cachedMissionTime", b.Mission.CurrentTime + dt);
            b.Shaped.OnMissionTick(dt);
        }

        /// <summary>The enemy's men stand here, and whoever is over far behind.</summary>
        private static void Enemies(MadeBattle b, IEnumerable<double[]> at, double others = 300)
        {
            Team t = b.Mission.DefenderTeam;
            List<double[]> to = at.ToList();
            while (t.ActiveAgents.Count < to.Count) b.Join(t.GetFormation(FormationClass.Infantry), new Vec3(0, 300), new Vec3(0, -1), false, false, true);
            for (int i = 0; i < t.ActiveAgents.Count; i++) if (i < to.Count) Stand(t.ActiveAgents[i], to[i][0], to[i][1], 0); else Stand(t.ActiveAgents[i], i, others, 0);
        }

        /// <summary>The game reads where a man is straight from the engine's memory.</summary>
        private static void Stand(Agent a, double x, double y, double z) => Marshal.StructureToPtr(new Vec3((float)x, (float)y, (float)z), new IntPtr((long)((UIntPtr)Get(a, "_positionPointer")).ToUInt64()), false);

        /// <summary>Everybody has walked to his place.</summary>
        private static void ToPlaces(Formation f)
        {
            ShapedHeld h = ShapedDoors.Of(f);
            foreach (Agent a in Units(f)) { int i = h.At(a); if (i >= 0) Stand(a, h.Plan.Places[i].X, h.Plan.Places[i].Y, h.Plan.Places[i].Z); }
        }

        private static void Fall(Agent a)
        {
            a.Formation = null;
            Marshal.WriteInt32(new IntPtr((long)((UIntPtr)Get(a, "_statePointer")).ToUInt64()), (int)AgentState.Killed);
        }

        // ---------------------------------------------------------------- by name

        private static List<ShapedPart> Work(MadeBattle b, Formation f, List<double[]> line, Shape shape, double[] look, bool dismount = false)
        {
            MethodInfo m = typeof(BattleShaped).GetMethod("Work", Any);
            object[] p = m.GetParameters().Select(x => x.HasDefaultValue ? x.DefaultValue : null).ToArray();
            p[0] = new List<Formation> { f }; p[1] = line; p[2] = shape; p[3] = look; p[p.Length - 1] = dismount ? f : null;
            return (List<ShapedPart>)m.Invoke(b.Shaped, p);
        }

        private static void Give(MadeBattle b, List<ShapedPart> parts, Shape shape, bool same)
        {
            foreach (ShapedPart x in parts) Field(x, "Same")?.SetValue(x, same);
            MethodInfo m = typeof(BattleShaped).GetMethod("Give", Any);
            m.Invoke(b.Shaped, m.GetParameters().Length == 3 ? new object[] { parts, shape, same } : new object[] { parts, shape });
        }

        private static FieldInfo Field(object o, string name)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType) if ((t.GetField(name, Any) ?? t.GetField("<" + name + ">k__BackingField", Any)) is FieldInfo f) return f;
            return null;
        }
        private static void Set(object o, string name, object value) => (Field(o, name) ?? throw new MissingFieldException(o.GetType().Name, name)).SetValue(o, value);
        private static object Get(object o, string name) => (Field(o, name) ?? throw new MissingFieldException(o.GetType().Name, name)).GetValue(o);
        private static void Call(MadeBattle b, string name, params object[] p)
            => typeof(BattleShaped).GetMethods(Any).First(m => m.Name == name && m.GetParameters().Length == p.Length && m.GetParameters().Zip(p, (x, v) => x.ParameterType.IsInstanceOfType(v)).All(good => good)).Invoke(b.Shaped, p);
    }
}
