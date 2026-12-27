using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using System.Runtime.Serialization;
using BannerlordAgents.Battle;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Shape = TaleWorlds.MountAndBlade.ArrangementOrder.ArrangementOrderEnum;
using March = TaleWorlds.MountAndBlade.MovementOrder.MovementOrderEnum;

namespace ShapedBench
{
    /// <summary>
    /// The battle's own part of the shaped formation (BattleShaped, BattleHandsShape) with made-up men on made-up ground: the orders go in as the game's menu or an agent gives them, and what is
    /// looked at is who stands where afterwards. The game's formation and its files are the real ones; only what needs the running engine is answered here. What is private in the module is
    /// reached by its name, so that the same checks can be run on older code.
    /// </summary>
    internal static class MendChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static void All()
        {
            Answers();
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
            Say("an error in the shaped part", Errors);
            Say("the castle looked through later", Later);
        }

        private static void Say(string what, Action check)
        {
            try { check(); }
            catch (Exception e)
            {
                Exception x = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
                Check.That(what + ": runs to its end", false, x.GetType().Name + ": " + x.Message + " " + (x.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim());
            }
        }

        // ---------------------------------------------------------------- own ground (1)

        private static void OwnGround()
        {
            BattleShaped b = Begin();
            Formation f = Group(100, Shape.Line);
            var ring = new List<double[]>();
            for (int i = 0; i <= 40; i++) { double a = Math.PI * i / 40; ring.Add(new[] { 12 * Math.Cos(a), 12 * Math.Sin(a), 0 }); }
            Give(b, Work(b, f, ring, Shape.ShieldWall, new[] { 0.0, -1 }), Shape.ShieldWall, false);
            ToPlaces(f);
            int front = BattleShaped.On(f).Front;
            Enemies(Enumerable.Range(0, 7).Select(i => Round(10.5, 70 + 6 * i)));
            Order(b, f, OrderType.LookAtEnemy);
            Frame(b);
            ShapedHeld h = BattleShaped.On(f);
            Check.That("a ring in contact, told to face the enemy: it doesn't open where he pushes", h != null && h.Front >= front - 1 && h.Plan.Held < 0.5, h == null ? "the line is gone" : h.Front + " of " + front + " at the front, " + h.Plan.Held.ToString("0.0") + " m left to him");
            Enemies(Enumerable.Range(0, 31).Select(i => Round(10.5, 6 * i)));
            Order(b, f, OrderType.LookAtEnemy);
            Frame(b); Frame(b);
            Check.That("with enemies along all of it the ring still stands", BattleShaped.On(f) != null);
            List<ShapedPart> other = Work(b, f, BattleShaped.On(f)?.Ask.Line ?? ring, Shape.Line, new[] { 0.0, -1 });
            Check.That("in the other spacing its ground stays its own", other[0].Plan.Why == null && other[0].Plan.Held < 0.5, other[0].Plan.Why ?? other[0].Plan.Held.ToString("0.0") + " m left to him");
            h = BattleShaped.On(f);
            _ground = (x, y) => false;
            Order(b, f, OrderType.LookAtEnemy);
            Frame(b); Frame(b);
            Check.That("when it can't be turned the old line stands, and its men look where they looked", h != null && ReferenceEquals(BattleShaped.On(f), h) && f.FacingOrder.OrderEnum == FacingOrder.FacingOrderEnum.LookAtDirection && h.Stands());
            _ground = (x, y) => true;
        }

        // ---------------------------------------------------------------- who keeps his place, and who aims with care (5, 6)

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
            BattleShaped b = Begin();
            Formation f = Group(50, Shape.Line);
            foreach (Agent a in Men(f)) Archers.Add(a);
            List<ShapedPlace> all = Walk();
            Give(b, OnTheWall(f, all), Shape.Line, false);
            ToPlaces(f);
            Dictionary<Agent, int> had = Men(f).ToDictionary(a => a, a => all[BattleShaped.On(f).At(a)].Station);
            foreach (Agent a in Men(f).Where((a, i) => i == 5 || i == 17 || i == 33).ToList()) Fall(f, a);
            // three have fallen, the three places with the least view with them, and the game has turned the formation already when the order reaches us
            List<ShapedPlace> fresh = all.OrderByDescending(p => p.View).ThenBy(p => p.Station).Take(47).OrderBy(p => p.Along).ToList();
            Set(f, "FacingOrder", FacingOrder.FacingOrderLookAtEnemy);
            Give(b, OnTheWall(f, fresh), Shape.Line, true);
            ShapedHeld h = BattleShaped.On(f);
            int moved = Men(f).Count(a => h.At(a) < 0 || fresh[h.At(a)].Station != had[a]);
            Check.That("a line on a wall, three fallen, told to face the same side: nearly everybody keeps his place", moved <= 6, moved + " of " + f.CountOfUnits + " go to another place");
        }

        private static void Careful()
        {
            BattleShaped b = Begin();
            Formation f = Group(50, Shape.Line);
            foreach (Agent a in Men(f)) Archers.Add(a);
            Give(b, OnTheWall(f, Walk()), Shape.Line, false);
            Check.That("whoever has a shooting place aims with care", Care.Count == 50, Care.Count);
            Give(b, Work(b, f, Straight(40), Shape.Line, new[] { 0.0, 1 }), Shape.Line, false);
            Check.That("after a new line on the ground nobody does any more", Care.Count == 0, Care.Count + " still do");
        }

        private static void WithoutRoom()
        {
            BattleShaped b = Begin();
            Formation f = Group(53, Shape.Line);
            foreach (Agent a in Men(f)) Archers.Add(a);
            Give(b, OnTheWall(f, Walk()), Shape.Line, false);   // three of them found no ground
            ShapedHeld was = BattleShaped.On(f);
            for (int i = 0; i < 12; i++) Frame(b, 0.6f);
            Check.That("a line isn't laid anew again and again for men who found no room", was != null && ReferenceEquals(BattleShaped.On(f), was));
        }

        // ---------------------------------------------------------------- what is an order of facing, and for how long (2, 3)

        /// <summary>Scattered at our places already, each man at a station of his own, a metre apart from x on.</summary>
        private static void Scatter(BattleShaped b, Formation f, double x = 0)
        {
            List<Agent> men = Men(f);
            var plan = new ShapedResult { Places = men.Select((a, i) => new ShapedPlace { X = x + i, Y = 0, Z = 0, Fy = 1, View = 0.1, Along = i, Floor = 1, Station = i }).ToList() };
            foreach (Agent a in men) Archers.Add(a);
            var h = new ShapedHeld(f, new ShapedAsk { Men = men.Count, Shooters = men.Count, From = new[] { x, 0, 0 } }, plan, Shape.Scatter, true, At);
            SetIf(h, "Enemy", f.FacingOrder.OrderEnum == FacingOrder.FacingOrderEnum.LookAtEnemy);
            Call(b, "Hear", h);
            Call(null, "Sit", h, men, men.Select((a, i) => i).ToArray());
            Set(f, "_orderPosition", Spot(x, 0));
        }

        private static void AlongAMarch()
        {
            BattleShaped b = Begin();
            Formation f = Group(20, Shape.Scatter);
            Set(f, "FacingOrder", FacingOrder.FacingOrderLookAtEnemy);
            Scatter(b, f);
            Enemies(new[] { new double[] { 0, 60 } });
            // a click: the game marches them and says "face the enemy" with it, both with one list of its own
            var list = new MBList<Formation> { f };
            Heard(b, f, OrderType.Move, list, Spot(1, 0));
            Heard(b, f, OrderType.LookAtEnemy, list);
            Frame(b);
            Check.That("a click-march that brings \"face the enemy\" along is no order to face him", Told(b).Count == 0);
            Order(b, f, OrderType.LookAtEnemy);
            Frame(b);
            Check.That("given by itself it is one, and \"face the enemy\" stays their ordinary facing", Told(b).Count == 1 && f.FacingOrder.OrderEnum == FacingOrder.FacingOrderEnum.LookAtEnemy);
            Order(b, f, OrderType.LookAtDirection, new Vec2(1, 0));
            Frame(b);
            f.SetMovementOrder(Marching(March.Charge));
            Frame(b);
            Check.That("told to face a direction and then sent off the wall, they face the enemy again as before", f.FacingOrder.OrderEnum == FacingOrder.FacingOrderEnum.LookAtEnemy && !BattleShaped.Scatters(f));
            // a line I dragged says itself which way it faces
            f = Group(20, Shape.Scatter);
            Set(f, "FacingOrder", FacingOrder.FacingOrderLookAtEnemy);
            Scatter(b, f);
            list = new MBList<Formation> { f };
            f.SetMovementOrder(MovementOrder.MovementOrderMove(Spot(40, 40)));
            Set(f, "FacingOrder", FacingOrder.FacingOrderLookAtDirection(new Vec2(-1, 0)));
            Heard(b, f, OrderType.Move, list, Spot(40, 40));
            Heard(b, f, OrderType.LookAtDirection, list, new Vec2(-1, 0));
            Heard(b, f, OrderType.FormCustom, list, 20f);
            for (int i = 0; i < 3; i++) Frame(b, 0.6f);
            Check.That("a line I dragged elsewhere keeps the direction I dragged", f.FacingOrder.OrderEnum == FacingOrder.FacingOrderEnum.LookAtDirection && Told(b).Count == 0);
        }

        private static void Holds()
        {
            foreach (string how in new[] { "a charge", "a march 10 m on", "all of them gone", "a march 1 m on" })
            {
                BattleShaped b = Begin();
                Formation f = Group(10, Shape.Scatter);   // scattered in the yard: none of our places
                f.SetMovementOrder(MovementOrder.MovementOrderMove(Spot(5, 5)));
                Order(b, f, OrderType.LookAtEnemy);
                Frame(b);
                int told = Told(b).Count;
                if (how == "a charge") f.SetMovementOrder(Marching(March.Charge));
                else if (how == "a march 10 m on") f.SetMovementOrder(MovementOrder.MovementOrderMove(Spot(15, 5)));
                else if (how == "a march 1 m on") f.SetMovementOrder(MovementOrder.MovementOrderMove(Spot(6, 5)));
                else foreach (Agent a in Men(f)) Fall(f, a);
                Frame(b);
                int stays = how == "a march 1 m on" ? 1 : 0;
                Check.That("told to face the enemy, then " + how + ": " + (stays == 1 ? "it still holds" : "it is forgotten"), told == 1 && Told(b).Count == stays, told + ", then " + Told(b).Count);
            }
        }

        // ---------------------------------------------------------------- stopped on the way (9)

        private static void Stopped()
        {
            BattleShaped b = Begin();
            Set(b, "_reads", true);   // a castle's battle
            Formation f = Group(20, Shape.Scatter);
            f.SetMovementOrder(MovementOrder.MovementOrderMove(Spot(0, 0)));
            foreach (Agent a in Men(f)) Stand(a, 60, 0, 0);
            Scatter(b, f);
            // an agent's "stop": the game has it as a march to where they are
            f.SetMovementOrder(MovementOrder.MovementOrderMove(Spot(60, 0)));
            if (typeof(BattleShaped).GetMethod("Stops", Any) != null) Call(b, "Stops", f);
            Frame(b, 1);
            var asked = (IDictionary)Get(b, "_later");
            var ours = (Func<Formation, bool>)Delegate.CreateDelegate(typeof(Func<Formation, bool>), b, typeof(BattleShaped).GetMethod("Scattered", Any));
            Check.That("an agent's \"stop\" to scattered men on their way: they aren't scattered anew round where they stand", !BattleShaped.Scatters(f) && !asked.Contains(f) && ours(f));
            f.SetMovementOrder(MovementOrder.MovementOrderMove(Spot(62, 0)));
            Check.That("with the next order they are again", !ours(f));

            f = Group(20, Shape.Scatter);
            f.SetMovementOrder(MovementOrder.MovementOrderMove(Spot(0, 0)));
            Scatter(b, f);
            ToPlaces(f);
            f.SetMovementOrder(Marching(March.Stop));
            Frame(b, 1);
            Check.That("my own \"stop\" to scattered men at their places: they stay there", BattleShaped.Scatters(f));
            f.SetMovementOrder(MovementOrder.MovementOrderMove(Spot(0, 0)));
            foreach (Agent a in Men(f)) Stand(a, 60, 0, 0);
            f.SetMovementOrder(Marching(March.Stop));
            Frame(b, 1);
            Check.That("and on their way there they stop", !BattleShaped.Scatters(f));
        }

        // ---------------------------------------------------------------- the battle's own turn (11)

        private static void OwnTurn()
        {
            BattleShaped b = Begin();
            Formation f = Group(40, Shape.Line);
            Give(b, Work(b, f, Straight(30), Shape.Line, new[] { 0.0, 1 }), Shape.Line, false);
            ShapedHeld was = BattleShaped.On(f);
            Order(b, f, OrderType.LookAtDirection, new Vec2(0, -1));
            Check.That("an order of facing touches nobody in the screen's turn", ReferenceEquals(BattleShaped.On(f), was));
            Frame(b);
            Check.That("and is carried out in the battle's next one", BattleShaped.On(f)?.Way.y < -0.9f, BattleShaped.On(f)?.Way.y);
            // the game asks for the places before we have heard of the order
            was = BattleShaped.On(f);
            Set(f, "FacingOrder", FacingOrder.FacingOrderLookAtEnemy);
            f.Arrangement.OnFormationFrameChanged(true);
            Check.That("asked for the places in between, the line hasn't ended", was != null && !was.Over);

            f = Group(20, Shape.Scatter);
            f.SetMovementOrder(MovementOrder.MovementOrderMove(Spot(0, 0)));
            Scatter(b, f);
            object files = Get(f, "_arrangement");
            Set(f, "_arrangement", null);   // whatever goes wrong while the game gives an order
            string thrown = null;
            try { f.SetMovementOrder(Marching(March.Stop)); }
            catch (Exception e) { thrown = (e.InnerException ?? e).GetType().Name; }
            Set(f, "_arrangement", files);
            Check.That("an order to march never throws into the game", thrown == null, thrown);
        }

        // ---------------------------------------------------------------- riders (7)

        private static void Riders()
        {
            BattleShaped b = Begin();
            Formation f = Group(30, Shape.Line);
            Set(f, "_overridenHasAnyMountedUnit", (bool?)true);
            Give(b, Work(b, f, Straight(60), Shape.Line, new[] { 0.0, 1 }, true), Shape.Line, false);
            Check.That("a line that lets riders dismount is laid for men on foot", BattleShaped.On(f)?.Ask.Mounted == false);
            Set(f, "RidingOrder", RidingOrder.RidingOrderMount);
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
            BattleShaped b = Begin();
            Formation f = Group(40, Shape.Line);
            Set(f, "FacingOrder", FacingOrder.FacingOrderLookAtEnemy);
            Check.That("for men who aren't at our places the key is the game's", Way(f));
            Give(b, Work(b, f, Straight(30), Shape.Line, new[] { 0.0, 1 }), Shape.Line, false);
            Enemies(new[] { new double[] { 15, 60 } });
            bool first = Way(f);
            Order(b, f, OrderType.LookAtEnemy);
            bool at = Way(f);
            Frame(b);
            bool second = Way(f);
            Order(b, f, OrderType.LookAtDirection, new Vec2(0, 1));
            Frame(b);
            Check.That("a drawn line: the key offers the enemy, then a direction, then the enemy again", !first && at && second && !Way(f), first + " " + at + " " + second + " " + Way(f));
            f = Group(20, Shape.Scatter);
            Set(f, "FacingOrder", FacingOrder.FacingOrderLookAtEnemy);
            Scatter(b, f);
            first = Way(f);
            Order(b, f, OrderType.LookAtEnemy);
            Frame(b);
            Check.That("scattered men who were told nothing yet: first the enemy, then a direction", !first && Way(f), first + " " + Way(f));
        }

        // ---------------------------------------------------------------- nobody left, and the time of a frame (13)

        private static void NobodyLeft()
        {
            BattleShaped b = Begin();
            Formation f = Group(8, Shape.Scatter), other = Group(1, Shape.Line);
            Scatter(b, f);
            foreach (Agent a in Men(f).Skip(3)) Archers.Remove(a);
            Call(null, "Sit", ShapedDoors.Of(f), Men(f), new[] { 0, 1, 2, -1, -1, -1, -1, -1 });
            foreach (Agent a in Men(f).Take(3).ToList()) { f.Arrangement.RemoveUnit(a); Set(a, "_formation", other); }
            Frame(b, 1);
            Check.That("a scatter whose last archers have gone elsewhere: nobody aims with care for its places any more", Care.Count == 0 && ShapedDoors.Of(f)?.Seated.Count == 0, Care.Count + " do, " + ShapedDoors.Of(f)?.Seated.Count + " places are still given");
        }

        private static int _looks;
        private static void Yard()
        {
            BattleShaped b = Begin();
            var castle = (ShapedCastle)FormatterServices.GetUninitializedObject(typeof(ShapedCastle));
            var beside = new Dictionary<long, List<int[]>>();
            foreach (string name in new[] { "_wanted", "_asked" }) { FieldInfo x = typeof(ShapedCastle).GetField(name, Any); x.SetValue(castle, Activator.CreateInstance(x.FieldType)); }
            Set(castle, "_inside", beside);
            Set(castle, "_offered", Enumerable.Range(0, 100000).Select(i => new[] { i }).ToList());   // the rest of the castle is never through, so that nothing asks this one for more
            MethodInfo square = typeof(ShapedCastle).GetMethod("Key", Any, null, new[] { typeof(double), typeof(double) }, null);
            for (int i = 0; i < 20; i++) beside[(long)square.Invoke(castle, new object[] { 2.0 * i, 0.0 })] = Enumerable.Range(0, 4).Select(k => new[] { -i, k }).ToList();
            Set(b, "_castle", castle);
            Formation f = Group(40, Shape.Line);
            _looks = 0;
            List<ShapedPart> parts = Work(b, f, Straight(38), Shape.Line, new[] { 0.0, 1 });
            Check.That("a line beside an inner edge that isn't looked through yet: no more than 2 ms of it in this frame", _looks > 0 && _looks <= 4, _looks + " looks of 1 ms");
            Give(b, parts, Shape.Line, false);
            ShapedHeld was = BattleShaped.On(f);
            int frames = 0, most = 0;
            while (frames < 400 && ReferenceEquals(BattleShaped.On(f), was)) { _looks = 0; Frame(b); frames++; most = Math.Max(most, _looks); }
            Check.That("the rest comes in the frames that follow, and then the line is laid once more", most <= 4 && BattleShaped.On(f) != null && !ReferenceEquals(BattleShaped.On(f), was) && !BattleShaped.On(f).Blind, frames + " frames, " + most + " looks at most in one");
            was = BattleShaped.On(f);
            for (int i = 0; i < 200; i++) Frame(b, 0.05f);
            Check.That("once, and not again and again", ReferenceEquals(BattleShaped.On(f), was));
        }

        // ---------------------------------------------------------------- an agent's order (4, 10, 12)

        private static BattleHands _hands;

        private static void Commander(Formation f)
        {
            var field = (BattleField)FormatterServices.GetUninitializedObject(typeof(BattleField));
            Set(field, "_seat", FormatterServices.GetUninitializedObject(typeof(BattleSeat)));
            Set(field, "Names", new BattleNames());
            _hands = new BattleHands(Mission.Current, field);
            _by = f;
            _lay = null;
            _laid = 0;
        }

        private static string Give(BattleOrder o)
        {
            o.Formation = "infantry 1";
            return (string)typeof(BattleHands).GetMethod("Give", Any, null, new[] { typeof(BattleOrder), typeof(BattleMoment), typeof(BattleGround) }, null).Invoke(_hands, new object[] { o, null, null });
        }

        /// <summary>The same, and an error that came out of it in words.</summary>
        private static string Tried(BattleOrder o) { try { return Give(o); } catch (Exception e) { return "it threw " + (e.InnerException ?? e).GetType().Name; } }

        private static BattleOrder Line(Action<BattleOrder> with = null)
        {
            var o = new BattleOrder { Do = "shape", Shape = "line", Along = new List<BattleSpot> { new BattleSpot { Name = "the ford" } } };
            with?.Invoke(o);
            return o;
        }

        private static void OtherWords()
        {
            BattleShaped b = Begin();
            Formation f = Group(40, Shape.Line);
            Commander(f);
            Check.That("an agent's line is given", Give(Line()) == null && BattleShaped.On(f) != null);
            ShapedHeld h = BattleShaped.On(f);
            string no = Give(Line(o => o.Shoot = false));
            Check.That("the same line with \"hold your fire\": they hold it, and nobody is laid out anew", no == null && f.FiringOrder.OrderEnum == FiringOrder.RangedWeaponUsageOrderEnum.HoldYourFire && ReferenceEquals(BattleShaped.On(f), h), no);
            Check.That("word for word once more: as before", Give(Line(o => o.Shoot = false)) == "");
            ToPlaces(f);   // on the way there the line would be over (battle-shaped.stop-on-the-way)
            Give(new BattleOrder { Do = "stop", Shoot = true });
            Frame(b);
            Check.That("\"stop\" with \"shoot\" to men along a line: they shoot, and the line stands", f.FiringOrder.OrderEnum == FiringOrder.RangedWeaponUsageOrderEnum.FireAtWill && ReferenceEquals(BattleShaped.On(f), h));
            Give(new BattleOrder { Do = "stop", Ride = "dismount" });
            Frame(b);
            Check.That("a second \"stop\" with another word: they dismount, and the line still stands", f.RidingOrder.OrderEnum == RidingOrder.RidingOrderEnum.Dismount && ReferenceEquals(BattleShaped.On(f), h));
            Enemies(new[] { new double[] { 15, -60 } });
            Give(new BattleOrder { Do = "stop", Face = new BattleFacing { Word = "enemy" } });
            Frame(b);
            Check.That("\"stop\" with \"face the enemy\": the line stays and turns to him", BattleShaped.On(f)?.Way.y < -0.9f, BattleShaped.On(f)?.Way.y);
            no = Give(Line(o => o.Face = new BattleFacing { Dir = new[] { 0.0, 1 } }));
            Check.That("the same line with another facing: it turns, and keeps its ground", no == null && BattleShaped.On(f)?.Way.y > 0.9f && ReferenceEquals(BattleShaped.On(f).Ask.Line, h.Ask.Line), no ?? BattleShaped.On(f)?.Way.y.ToString());
            Enemies(Enumerable.Range(0, 60).Select(i => new[] { i * 0.7, 1.5 }));
            no = Give(Line(o => o.Width = 20));
            Check.That("with the enemy along all of it and another width it is laid all the same: that ground is its own", no == null && BattleShaped.On(f)?.Plan.Held < 0.5, no);
        }

        private static void Errors()
        {
            Begin();
            Formation f = Group(40, Shape.Line);
            Commander(f);
            _lay = (line, look) => throw new InvalidOperationException("made up");
            string no = Tried(Line());
            Check.That("an error while an agent's line is worked out: that order is refused, and ours is over for the battle", no != null && !no.StartsWith("it threw") && BattleShaped.Now == null, no);
            Begin();
            f = Group(40, Shape.Line);
            Commander(f);
            Give(new BattleOrder { Do = "stop", Shoot = true });
            object was = ((Array)Get(_hands, "_held")).GetValue(f.Index);
            int asked = 0;
            _of = p => asked++ < 2 ? At(p) : throw new InvalidOperationException("made up");   // the way there and the middle are known, then it breaks
            no = Tried(Line());
            _of = null;
            Check.That("an error while it is given: the same, and the formation keeps the order it had", no != null && !no.StartsWith("it threw") && BattleShaped.Now == null && was != null && ReferenceEquals(((Array)Get(_hands, "_held")).GetValue(f.Index), was), no);
        }

        private static void Later()
        {
            BattleShaped b = Begin();
            Set(b, "_reads", true);   // the castle is still being read
            Formation f = Group(40, Shape.Line);
            Commander(f);
            Give(Line());
            ((Array)Get(_hands, "_held")).SetValue(null, f.Index);   // given once: nobody holds it any more
            Order(b, f, OrderType.LookAtDirection, new Vec2(0, -1));
            Frame(b);
            bool turned = BattleShaped.On(f)?.Way.y < -0.9f;
            _lay = (line, look) => line.Insert(1, new double[] { 15, 6, 0 });   // now the walls are known: the way between the two places bends
            Set(b, "_reads", false);
            _laid = 0;
            for (int i = 0; i < 10; i++) Frame(b, 0.6f);
            ShapedHeld now = BattleShaped.On(f);
            Check.That("a line given once while the castle was being looked through finds its way along the walls afterwards", now != null && now.Ask.Line.Count == 3 && _laid == 1, now?.Ask.Line.Count + " points, worked out " + _laid + " times");
            Check.That("and what its men were told to face meanwhile stands", turned && now?.Ask.Look[1] < -0.9, now?.Ask.Look[1]);
        }

        // ---------------------------------------------------------------- a battle with nothing behind it

        private static readonly HashSet<Agent> Archers = new HashSet<Agent>(), Care = new HashSet<Agent>();
        private static List<double[]> _foes = new List<double[]>();
        private static Func<double, double, bool> _ground = (x, y) => true;
        private static Func<ShapedPlace, WorldPosition> _of;
        private static Formation _by;
        private static Action<List<double[]>, double[]> _lay;
        private static int _laid, _men;

        private static BattleShaped Begin()
        {
            ShapedDoors.Clear();
            Archers.Clear();
            Care.Clear();
            Enemies(null);
            Set(Mission.Current, "_cachedMissionTime", 100f);
            var b = (BattleShaped)Activator.CreateInstance(typeof(BattleShaped), Any, null, new object[] { new BattleOptions() }, null);
            Set(b, "Mission", Mission.Current);
            Set(b, "_begun", true);
            Set(b, "_scene", new ShapedScene(Mission.Current));
            typeof(BattleShaped).GetProperty("Now", Any).SetValue(null, b);
            return b;
        }

        private static void Frame(BattleShaped b, float dt = 0.02f)
        {
            Set(Mission.Current, "_cachedMissionTime", Mission.Current.CurrentTime + dt);
            b.OnMissionTick(dt);
        }

        private static List<Agent> Men(Formation f) => f.Arrangement.GetAllUnits().Select(u => (Agent)u).ToList();
        private static double[] Round(double r, double degrees) => new[] { r * Math.Cos(degrees * Math.PI / 180), r * Math.Sin(degrees * Math.PI / 180) };
        private static List<double[]> Straight(double l) => new List<double[]> { new double[] { 0, 0, 0 }, new[] { l, 0, 0.0 } };
        private static void Enemies(IEnumerable<double[]> at) => _foes = at?.ToList() ?? new List<double[]>();
        private static IDictionary Told(BattleShaped b) => (IDictionary)Get(b, "_toward");
        private static WorldPosition Spot(double x, double y) => At(new ShapedPlace { X = x, Y = y });

        private static Formation Group(int men, Shape shape)
        {
            var f = (Formation)FormatterServices.GetUninitializedObject(typeof(Formation));
            Set(f, "_overridenHasAnyMountedUnit", (bool?)false);
            Set(f, "_detachedUnits", new MBList<Agent>());
            Set(f, "_looseDetachedUnits", new MBList<Agent>());
            Set(f, "OrderPositionLock", new object());
            Set(f, "UnitSpacing", ArrangementOrder.GetUnitSpacingOf(shape));
            object a = FormatterServices.GetUninitializedObject(typeof(ArrangementOrder));
            typeof(ArrangementOrder).GetField("OrderEnum", Any).SetValue(a, shape);
            Set(f, "ArrangementOrder", a);
            Set(f, "_movementOrder", Marching(March.Move));
            Set(f, "FacingOrder", FacingOrder.FacingOrderLookAtDirection(new Vec2(0, 1)));
            Set(f, "_orderPosition", Spot(0, 0));
            Set(f, "Direction", new Vec2(0, 1));
            var l = new LineFormation(f, true);
            Set(f, "_arrangement", l);
            for (int i = 0; i < men; i++)
            {
                Agent m = Man(f);
                Stand(m, i % 10, -5 - i / 10, 0);
                l.AddUnit(m);
            }
            return f;
        }

        private static MovementOrder Marching(March m)
        {
            object o = FormatterServices.GetUninitializedObject(typeof(MovementOrder));
            typeof(MovementOrder).GetField("OrderEnum", Any).SetValue(o, m);
            return (MovementOrder)o;
        }

        private static Agent Man(Formation f)
        {
            var a = (Agent)FormatterServices.GetUninitializedObject(typeof(Agent));
            GC.SuppressFinalize(a);
            Set(a, "_creationIndex", ++_men);
            Set(a, "Index", _men);
            Set(a, "_positionPointer", Memory(16));
            Set(a, "_statePointer", Memory(4, (int)AgentState.Active));
            Set(a, "_formation", f);
            IFormationUnit u = a;
            u.FormationFileIndex = u.FormationRankIndex = -1;
            return a;
        }

        /// <summary>The game keeps where a man is and whether he lives in memory of its own: here is some.</summary>
        private static UIntPtr Memory(int size, int first = 0) { IntPtr p = Marshal.AllocHGlobal(size); Marshal.WriteInt32(p, first); return new UIntPtr((ulong)p.ToInt64()); }

        private static void Stand(Agent a, double x, double y, double z) => Marshal.StructureToPtr(new Vec3((float)x, (float)y, (float)z), new IntPtr((long)((UIntPtr)Get(a, "_positionPointer")).ToUInt64()), false);

        /// <summary>Everybody has walked to his place.</summary>
        private static void ToPlaces(Formation f)
        {
            ShapedHeld h = ShapedDoors.Of(f);
            foreach (Agent a in Men(f)) { int i = h.At(a); if (i >= 0) Stand(a, h.Plan.Places[i].X, h.Plan.Places[i].Y, h.Plan.Places[i].Z); }
        }

        private static void Fall(Formation f, Agent a) { f.Arrangement.RemoveUnit(a); Set(a, "_formation", null); Set(a, "_statePointer", Memory(4, (int)AgentState.Killed)); }

        // the orders as the game gives them: first the formation has them, then we hear of it

        private static readonly OrderController Menu = (OrderController)FormatterServices.GetUninitializedObject(typeof(OrderController));

        private static void Heard(BattleShaped b, Formation f, OrderType type, MBReadOnlyList<Formation> list, params object[] p)
        {
            Set(Menu, "_selectedFormations", new MBList<Formation> { f });
            Call(b, "Heard", type, list ?? Menu.SelectedFormations, Menu, p);
        }

        private static void Order(BattleShaped b, Formation f, OrderType type, Vec2? way = null)
        {
            Set(f, "FacingOrder", way.HasValue ? FacingOrder.FacingOrderLookAtDirection(way.Value) : FacingOrder.FacingOrderLookAtEnemy);
            Heard(b, f, type, null, way.HasValue ? new object[] { Spot(way.Value.x * 50, way.Value.y * 50) } : new object[0]);
        }

        private static List<ShapedPart> Work(BattleShaped b, Formation f, List<double[]> line, Shape shape, double[] look, bool dismount = false)
        {
            MethodInfo m = typeof(BattleShaped).GetMethod("Work", Any);
            object[] p = m.GetParameters().Select(x => x.HasDefaultValue ? x.DefaultValue : null).ToArray();
            p[0] = new List<Formation> { f }; p[1] = line; p[2] = shape; p[3] = look; p[p.Length - 1] = dismount ? f : null;
            var parts = (List<ShapedPart>)m.Invoke(b, p);
            if (dismount) Set(f, "RidingOrder", RidingOrder.RidingOrderDismount);
            return parts;
        }

        private static void Give(BattleShaped b, List<ShapedPart> parts, Shape shape, bool same)
        {
            foreach (ShapedPart x in parts) SetIf(x, "Same", same);
            MethodInfo m = typeof(BattleShaped).GetMethod("Give", Any);
            m.Invoke(b, m.GetParameters().Length == 3 ? new object[] { parts, shape, same } : new object[] { parts, shape });
        }

        // ---------------------------------------------------------------- what the running engine would say

        private static void Answers()
        {
            foreach (FieldInfo x in typeof(Mission).Assembly.GetType("TaleWorlds.MountAndBlade.MBAPI", true).GetFields(Any)) if (x.IsStatic && x.FieldType.IsInterface && x.GetValue(null) == null) x.SetValue(null, new Silent(x.FieldType).GetTransparentProxy());
            var h = new Harmony("shaped.bench.mends");
            void In(MethodBase m, string by, int first = Priority.Normal) { if (m == null) throw new MissingMethodException("what " + by + " answers"); h.Patch(m, new HarmonyMethod(typeof(MendChecks).GetMethod(by, Any)) { priority = first }); }
            In(typeof(ShapedScene).GetMethod("Stand", Any), nameof(CanStand));
            In(typeof(ShapedScene).GetMethod("Free", Any), nameof(Yes));
            In(typeof(ShapedScene).GetMethod("For", Any), nameof(ForWhom));
            In(typeof(ShapedScene).GetMethod("Of", Any), nameof(PlaceOf));
            In(typeof(BattleShaped).GetMethod("Foes", Any), nameof(AllFoes));
            In(typeof(BattleShaped).GetMethod("Ring", Any), nameof(InTheRing));
            In(typeof(BattleField).GetMethod("Has", Any), nameof(HasOnHim));
            In(typeof(Agent).GetMethod("SetPreciseRangedAimingEnabled", Any), nameof(AimsWithCare));
            foreach (string s in new[] { "ForceUpdateCachedAndFormationValues", "SetFiringOrder", "SetRidingOrder" }) In(typeof(Agent).GetMethod(s, Any), nameof(Nothing));
            In(typeof(Agent).GetProperty("IsPlayerUnit", Any).GetGetMethod(), nameof(No));
            In(typeof(Agent).GetProperty("HasShieldCached", Any).GetGetMethod(), nameof(No));
            In(typeof(Formation).GetMethod("SetMovementOrder", Any), nameof(Marches));
            In(typeof(Formation).GetMethod("SetArrangementOrder", Any), nameof(Shapes));
            In(typeof(Formation).GetMethod("SetPositioning", Any), nameof(Placed));
            In(typeof(Formation).GetMethod("SetFormOrder", Any), nameof(AsWide));
            In(typeof(Formation).GetMethod("Arrangement_OnShapeChanged", Any), nameof(Nothing));
            In(typeof(Formation).GetProperty("CurrentPosition", Any).GetGetMethod(), nameof(Somewhere));
            In(typeof(Formation).GetProperty("OrderGroundPosition", Any).GetGetMethod(), nameof(OnTheGround));
            In(typeof(MovementOrder).GetMethod("GetPosition", Any), nameof(LeadsTo));
            InterfaceMapping map = typeof(Formation).GetInterfaceMap(typeof(IFormation));
            In(map.TargetMethods[Array.FindIndex(map.InterfaceMethods, m => m.Name == nameof(IFormation.BatchUnitPositions))], nameof(Table), Priority.Last);   // the game's own table, where ours doesn't answer
            In(typeof(BattleCheck).GetMethod("Order", Any), nameof(Fine));
            In(typeof(BattleField).GetMethod("By", Any), nameof(ByName));
            In(typeof(BattleHands).GetMethod("Lay", Any), nameof(Laid));
            In(typeof(BattleHands).GetMethods(Any).First(m => m.Name == "Way" && m.ReturnType == typeof(bool)), nameof(Yes));
            In(typeof(ShapedCastle).GetMethod("Look", Any, null, new[] { typeof(int[]), typeof(int), typeof(IShapedGround) }, null), nameof(OneLook));
        }

        /// <summary>One of the ways into the engine: it says nothing to every question.</summary>
        private sealed class Silent : RealProxy
        {
            internal Silent(Type way) : base(way) { }
            public override IMessage Invoke(IMessage m)
            {
                var call = (IMethodCallMessage)m;
                var method = (MethodInfo)call.MethodBase;
                ParameterInfo[] p = method.GetParameters();
                object[] back = call.Args;
                for (int i = 0; i < p.Length; i++) if (back[i] == null && p[i].ParameterType.IsByRef) back[i] = Empty(p[i].ParameterType.GetElementType());
                return new ReturnMessage(Empty(method.ReturnType), back, back.Length, call.LogicalCallContext, call);
            }
            private static object Empty(Type t) => t != typeof(void) && t.IsValueType ? Activator.CreateInstance(t) : null;
        }

        private static bool CanStand(double x, double y, double near, out double z, ref bool __result) { z = 0; __result = Math.Abs(near) <= 1.2 && _ground(x, y); return false; }
        private static bool ForWhom(ShapedScene __instance, ref ShapedScene __result)
        {
            var by = (IDictionary)Get(__instance, "_foes");
            by.Clear();
            foreach (double[] f in _foes)
            {
                object key = typeof(ShapedScene).GetMethod("Key", Any).Invoke(null, new object[] { f[0], f[1] });
                if (!by.Contains(key)) by[key] = new List<Vec3>();
                ((List<Vec3>)by[key]).Add(new Vec3((float)f[0], (float)f[1], 0));
            }
            __result = __instance;
            return false;
        }
        private static bool PlaceOf(ShapedPlace p, ref WorldPosition __result) { __result = _of != null ? _of(p) : At(p); return false; }
        private static bool AllFoes(ref List<double[]> __result) { __result = _foes.ToList(); return false; }
        private static bool InTheRing(ref double[] __result) { __result = new double[] { 0, 0, 0 }; return false; }
        private static bool HasOnHim(Agent a, ref BattleField.Kit __result) { __result = new BattleField.Kit { Bow = Archers.Contains(a), Arrows = 10 }; return false; }
        private static bool AimsWithCare(Agent __instance, bool set) { if (set) Care.Add(__instance); else Care.Remove(__instance); return false; }
        private static bool Nothing() => false;
        private static bool No(ref bool __result) { __result = false; return false; }
        private static bool Yes(ref bool __result) { __result = true; return false; }
        private static bool Fine(ref string __result) { __result = null; return false; }
        private static bool ByName(ref Formation __result) { __result = _by; return false; }
        private static bool Somewhere(ref Vec2 __result) { __result = new Vec2(5, -5); return false; }
        private static bool OnTheGround(ref Vec3 __result) { __result = Vec3.Zero; return false; }
        private static bool OneLook() { _looks++; var t = Stopwatch.StartNew(); while (t.Elapsed.TotalMilliseconds < 1) { } return false; }

        private static bool Marches(Formation __instance, MovementOrder input)
        {
            ((Action<Formation, March>)Get(__instance, "OnBeforeMovementOrderApplied"))?.Invoke(__instance, input.OrderEnum);
            Set(__instance, "_movementOrder", input);
            if (input.OrderEnum != March.Move) return false;
            Set(__instance, "_orderPosition", Get(input, "_position"));
            __instance.Arrangement.OnFormationFrameChanged(false);   // another place: the game asks for everybody's at once
            return false;
        }
        private static bool Shapes(Formation __instance, ArrangementOrder order) { Set(__instance, "ArrangementOrder", order); Set(__instance, "UnitSpacing", ArrangementOrder.GetUnitSpacingOf(order.OrderEnum)); return false; }
        private static bool Placed(Formation __instance, WorldPosition? position, Vec2? direction) { if (position.HasValue) Set(__instance, "_orderPosition", position.Value); if (direction.HasValue) Set(__instance, "Direction", direction.Value); return false; }
        private static bool AsWide(Formation __instance, FormOrder order) { ((LineFormation)__instance.Arrangement).FlankWidth = order.CustomFlankWidth; return false; }
        private static bool LeadsTo(Formation f, ref Vec2 __result) { __result = f.OrderPosition; return false; }
        private static bool Table(MBList2D<int> __2, MBList2D<WorldPosition> __3, int __4, int __5, ref bool __result)
        {
            for (int f = 0; f < __4; f++) for (int r = 0; r < __5; r++) { __2[f, r] = 2; __3[f, r] = Spot(f, -100 - r); }
            __result = true;
            return false;
        }

        /// <summary>The names of an agent's order become a line: 30 m, looking north, or as a check has it.</summary>
        private static bool Laid(object[] __args, ref string __result)
        {
            object d = __args[3];
            var line = new List<double[]> { new double[] { 0, 0, 0 }, new double[] { 30, 0, 0 } };
            double[] look = { 0, 1 };
            _laid++;
            _lay?.Invoke(line, look);
            Set(d, "Line", line);
            Set(d, "Look", look);
            Set(d, "Shape", ((BattleOrder)__args[0]).Shape == "shield wall" ? Shape.ShieldWall : Shape.Line);
            __result = null;
            return false;
        }

        // ---------------------------------------------------------------- by name

        private static readonly ConstructorInfo Place = typeof(WorldPosition).GetConstructor(Any, null, new[] { typeof(UIntPtr), typeof(UIntPtr), typeof(Vec3), typeof(bool) }, null);
        /// <summary>A place of the game's without a field behind it.</summary>
        private static WorldPosition At(ShapedPlace p) => (WorldPosition)Place.Invoke(new object[] { UIntPtr.Zero, UIntPtr.Zero, new Vec3((float)p.X, (float)p.Y, (float)p.Z), true });

        private static FieldInfo Field(object o, string name)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType) if ((t.GetField(name, Any) ?? t.GetField("<" + name + ">k__BackingField", Any)) is FieldInfo f) return f;
            return null;
        }
        private static void Set(object o, string name, object value) => (Field(o, name) ?? throw new MissingFieldException(o.GetType().Name, name)).SetValue(o, value);
        private static void SetIf(object o, string name, object value) => Field(o, name)?.SetValue(o, value);
        private static object Get(object o, string name) => (Field(o, name) ?? throw new MissingFieldException(o.GetType().Name, name)).GetValue(o);
        private static object Call(BattleShaped b, string name, params object[] p)
            => typeof(BattleShaped).GetMethods(Any).First(m => m.Name == name && m.GetParameters().Length == p.Length && m.GetParameters().Zip(p, (x, v) => v == null || x.ParameterType.IsInstanceOfType(v)).All(good => good)).Invoke(b, p);
    }
}
