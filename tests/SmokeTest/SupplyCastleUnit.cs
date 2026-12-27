using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BannerlordAgents;
using BannerlordAgents.Battle;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Objects.Usables;
using TaleWorlds.MountAndBlade.Source.Missions.Handlers.Logic;
using Path = System.IO.Path;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Stones and arrow barrels on the game's own types, on the bench of my sieges: an error ends these two and nothing else, whose arrows the game fills up never goes to a barrel, a pile somebody was ordered to stays his,
        /// and who goes to a barrel is called back in time. Written from the entries and ontology/contracts/battle-shaped.md, sections 8 and 9, alone. That they really walk, throw and fill up only the game can show.
        /// </summary>
        private static void SupplyCastleUnitTests(string root) => SupplyCastleUnitTests(root, null);
        /// <summary>only: the parts to run, by name; null: all.</summary>
        private static void SupplyCastleUnitTests(string root, string only)
        {
            AppDomain own = AppDomain.CreateDomain("stones and barrels", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (MyFormationsUnit)own.CreateInstanceAndUnwrap(typeof(MyFormationsUnit).Assembly.FullName, typeof(MyFormationsUnit).FullName);
                foreach (string line in bench.RunSupplies(Path.Combine(root, "supplies"), only)) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    internal sealed partial class MyFormationsUnit
    {
        public string[] RunSupplies(string dir, string only)
        {
            InstalledGame.Find();
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            GoSupplies(dir, only);
            return _lines.ToArray();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void GoSupplies(string dir, string only)
        {
            try { new Field(Check, dir).RunSupplies(only); }
            catch (Exception e) { Check(false, "contract 8: stones and barrels could be tried on the game's own types (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
        }

        private sealed partial class Field
        {
            private const string SupplySwitch = "battle-shaped.supplies-switch", SupplyGarrison = "battle-shaped.barrels-garrison", SupplyBack = "battle-shaped.barrels-back", SupplyOrdered = "contract 8, a pile of an order";

            // ---------- what the engine does for men who go to a thing ----------

            private static readonly Dictionary<UIntPtr, Agent> SupplyMen = new Dictionary<UIntPtr, Agent>();     // by what the engine knows each man
            private static readonly Dictionary<UIntPtr, object> SupplyFlags = new Dictionary<UIntPtr, object>();   // it remembers that he is on his way to something
            private static readonly Dictionary<UIntPtr, List<Thing>> SupplyKids = new Dictionary<UIntPtr, List<Thing>>();   // what belongs to a thing, as the map puts it below that one
            /// <summary>What the bench's engine is asked besides: that memory, what belongs to a thing, and how long a way on foot is. On this field every way is straight.</summary>
            private static void SupplyEngine(UIntPtr __0, string __1, object[] __2, ref object __3)
            {
                if (__1 == "SetAIStateFlags") SupplyFlags[__0] = __2[1];
                else if (__1 == "GetChildCount") { if (SupplyKids.TryGetValue(__0, out List<Thing> all)) __3 = all.Count; }
                else if (__1 == "GetChildPointer") { if (SupplyKids.TryGetValue(__0, out List<Thing> all)) __3 = PointerOf(all[(int)__2[1]]); }
                else if (__1 == "GetChild") { if (SupplyKids.TryGetValue(__0, out List<Thing> all)) __3 = GameEntity.CreateFromWeakEntity(WeakOf(all[(int)__2[1]])); }
                else if (__1 == "GetFirstChildWithTagRecursive") { Thing one = SupplyKids.TryGetValue(__0, out List<Thing> all) ? all.FirstOrDefault(k => k.Tags.Contains((string)__2[1])) : null; if (one != null) __3 = PointerOf(one); }
                else if (__1 == "GetAIStateFlags") { if (SupplyFlags.TryGetValue(__0, out object f)) __3 = f; }
                else if (__1 == "GetPathDistanceToPoint") { if (SupplyMen.TryGetValue(__0, out Agent a)) __3 = a.Position.Distance(__2.OfType<Vec3>().First()); }
                else if (__1.StartsWith("GetPathDistanceBetween"))
                {
                    Vec2[] ends = __2.Select(x => x is WorldPosition p ? p.AsVec2 : x is Vec2 v ? v : (Vec2?)null).Where(v => v != null).Select(v => v.Value).ToArray();
                    int way = Array.FindLastIndex(__2, x => x is float);
                    if (ends.Length == 2 && way >= 0) { __2[way] = ends[0].Distance(ends[1]); __3 = true; }
                }
            }
            /// <summary>Attackers under the pile: the game looks them up in a map of who stands near whom, which the bench has not.</summary>
            private static bool SupplyBelow(VolumeBox __instance, ref bool __result) { __result = Mission.Current.Teams.Attacker.ActiveAgents.Any(a => __instance.IsPointIn(a.Position)); return false; }

            private static void ForSupplies()
            {
                var h = new Harmony("smoketest.supplies");
                HarmonyMethod Mine(string name) => new HarmonyMethod(typeof(Field).GetMethod(name, All));
                h.Patch(AccessTools.Method(typeof(BattleMyMen), "Told"), postfix: Mine("Hears"));
                h.Patch(AccessTools.Method(typeof(BattleAgent).Assembly.GetType("BannerlordAgents.Ui"), "Say"), prefix: Mine("Shown"));
                h.Patch(AccessTools.Method(typeof(NoEngine), "OfThings"), postfix: Mine("SupplyEngine"));
                h.Patch(AccessTools.Method(typeof(VolumeBox), "HasAgentsInAttackerSide"), prefix: Mine("SupplyBelow"));
                h.Patch(AccessTools.Method(typeof(Formation), "GetOrderPositionOfUnit"), prefix: Mine("SupplySent"));
                var sizes = (float[])typeof(ManagedParameters).GetFields(All).First(f => f.FieldType == typeof(float[])).GetValue(ManagedParameters.Instance);   // how broad a man and a horse are, for the lines
                sizes[(int)ManagedParametersEnum.BipedalRadius] = 0.38f; sizes[(int)ManagedParametersEnum.QuadrupedalRadius] = 0.76f;
                ShapedDoors.Install();
            }

            private static void SupplyTells(Agent a, string what, int v) => Marshal.WriteInt32((IntPtr)(long)((UIntPtr)Of(typeof(Agent), what).GetValue(a)).ToUInt64(), v);
            /// <summary>Everybody but me is led by the game's AI, with the part of it that goes to things.</summary>
            private void SupplySouls()
            {
                foreach (Agent a in _m.Agents)
                {
                    SupplyMen[(UIntPtr)Of(typeof(Agent), "_pointer").GetValue(a)] = a;
                    if (a != _me) SupplyTells(a, "_controllerTypePointer", (int)AgentControllerType.AI);
                    SupplyTells(a, "_movementModePointer", (int)AgentMovementMode.Land);   // he stands on land; who doesn't can't use anything
                    var part = Bare<HumanAIComponent>();
                    Set(part, "Agent", a); Set(part, "_behaviorValues", new HumanAIComponent.BehaviorValues[7]);
                    Set(a, "HumanAIComponent", part);
                }
            }

            private static ItemObject _supplyBow, _supplyQuiver;
            private static ItemObject SupplyItem(ItemObject.ItemTypeEnum type, WeaponClass kind, WeaponClass ammo, WeaponFlags flags, short most)
            {
                var item = Bare<ItemObject>(); var data = Bare<WeaponComponentData>(); var part = Bare<WeaponComponent>();
                foreach (var (name, v) in new (string, object)[] { ("WeaponClass", kind), ("AmmoClass", ammo), ("WeaponFlags", flags), ("MaxDataValue", most) }) try { Set(data, name, v); } catch (MissingFieldException) { }
                FieldInfo list = typeof(WeaponComponent).GetFields(All).First(f => f.FieldType.Name.Contains("List"));
                object l = Activator.CreateInstance(list.FieldType); ((IList)l).Add(data); list.SetValue(part, l);
                foreach (string name in new[] { "ItemComponent", "_itemComponent" }) try { Set(item, name, part); break; } catch (MissingFieldException) { }
                foreach (string name in new[] { "Type", "ItemType" }) try { Set(item, name, type); break; } catch (MissingFieldException) { }
                return item;
            }
            /// <summary>A bow, and so many arrows in his quiver.</summary>
            private static void SupplyArm(Agent a, short arrows)
            {
                if (_supplyBow == null)
                {
                    _supplyBow = SupplyItem(ItemObject.ItemTypeEnum.Bow, WeaponClass.Bow, WeaponClass.Arrow, WeaponFlags.RangedWeapon | WeaponFlags.HasString | WeaponFlags.NotUsableWithOneHand, 0);
                    _supplyQuiver = SupplyItem(ItemObject.ItemTypeEnum.Arrows, WeaponClass.Arrow, WeaponClass.Undefined, WeaponFlags.Consumable | WeaponFlags.AmmoSticksWhenShot, 24);
                }
                a.Equipment[EquipmentIndex.Weapon0] = new MissionWeapon(_supplyBow, null, null);
                a.Equipment[EquipmentIndex.Weapon1] = new MissionWeapon(_supplyQuiver, null, null, arrows);
                if (arrows > 0) Bows.Add(a.Equipment); else Bows.Remove(a.Equipment);
            }

            // ---------- the barrels, the pile, the part itself ----------

            private ArrowBarrel _supplyNear, _supplyFar;
            private BattleShaped _supplyShaped;                 // the part for lines; the game adds it to every battle
            private Exception _supplyOut;                       // what the part for stones and barrels let out into the game

            private static void SupplyPoint(StandingPointWithWeaponRequirement p)
            {
                FieldInfo who = Of(p.GetType(), "_validControllerType");
                who.SetValue(p, Enum.Parse(who.FieldType, "PlayerOrAI"));
                Set(p, "StandingPointSide", BattleSideEnum.None);
            }
            private ArrowBarrel SupplyBarrel(float x, float y, int places)
            {
                ArrowBarrel b = Machine<ArrowBarrel>(Put(x, y), 0);
                var ammo = new[] { WeaponClass.Arrow, WeaponClass.Bolt };
                Set(b, "_requiredWeaponClasses", ammo);
                Set(b, "_isVisible", true);   // the game sets it when it makes one; a bare one is hidden
                for (int i = 0; i < places; i++)
                {
                    var p = On<StandingPointWithWeaponRequirement>(Put(x + 0.6f * i, y - 0.8f));
                    SupplyPoint(p);
                    Set(p, "_requiredWeaponClasses", ammo);
                    b.StandingPoints.Add(p);
                }
                return b;
            }
            /// <summary>The bench's pile gets what the game gives each: two places to throw from, and the area under it, before the wall.</summary>
            private void SupplyPile()
            {
                Type point = typeof(StonePile).GetNestedType("ThrowingPoint", All), area = typeof(StonePile).GetNestedType("VolumeBoxTimerPair", All);
                IList points = (IList)Of(typeof(StonePile), "_throwingPoints").GetValue(_stones), areas = (IList)Of(typeof(StonePile), "_volumeBoxTimerPairs").GetValue(_stones);
                points.Clear(); areas.Clear(); _stones.StandingPoints.Clear();
                var timer = new TaleWorlds.Core.Timer(-3.5f, 0.5f, false);
                object below = Activator.CreateInstance(area);
                Thing box = Put(97, -76, "volumebox");
                var kids = new List<Thing> { box };
                SupplyKids[PointerOf(NoEngine.Things.Values.First(x => x.Scripts.Contains(_stones)))] = kids;
                Set(below, "VolumeBox", On<VolumeBox>(box)); Set(below, "Timer", timer);
                areas.Add(below);
                for (int i = 0; i < 2; i++)
                {
                    Thing at = Put(103, -77 + 2 * i, "throwing");
                    kids.Add(at);
                    var stand = On<StandingPointWithVolumeBox>(at);
                    SupplyPoint(stand);
                    stand.VolumeBoxTag = "volumebox";
                    _stones.StandingPoints.Add(stand);
                    object one = Activator.CreateInstance(point, true);
                    Set(one, "StandingPoint", stand); Set(one, "EnemyInRangeTimer", timer);
                    points.Add(one);
                }
            }
            private void SupplyUnder(bool there) => Quietly(() => { foreach (Agent a in _theirs.ActiveAgents.Take(3)) PutAt(a, there ? 97 : -30, -76); });
            /// <summary>They stand in rows of ten from here on.</summary>
            private void SupplyStand(FormationClass k, float x, float y) => Quietly(() => { int i = 0; foreach (Agent a in MenOf(F(k))) { PutAt(a, x + i % 10, y + i / 10); i++; } F(k).OnUnitAddedOrRemoved(); });

            /// <summary>
            /// A battle in which my archers stand 9 m from a barrel without an arrow, a second barrel 14 m from them if I ask for it; in my castle heavy infantry stands beside the stone pile. All stand where they are, by my own hand.
            /// filled: the sides whose arrows the game fills up. The part for stones and barrels is added as each battle gets it.
            /// </summary>
            private void SupplyBattle(bool castle, bool storming, BattleSideEnum[] filled = null, bool second = false)
            {
                Screen.Clear(); SupplyFlags.Clear(); SupplyMen.Clear(); SupplyKids.Clear(); ShapedDoors.Clear(); _supplyOut = null; _supplyShaped = null; _supplyNear = _supplyFar = null;
                if (castle) Siege(storming);
                else { _machines = false; NoEngine.Things.Clear(); NoEngine.Men.Clear(); NoEngine.Ground = null; Army(); Heard.Clear(); }
                _supplyShaped = (BattleShaped)Activator.CreateInstance(typeof(BattleShaped), All, null, new object[] { BattleOptions.Read(new[] { "battle_shaped = on", "battle_scatter = on" }) }, null);
                Set(_supplyShaped, "Mission", _m);
                ((IList)_m.MissionBehaviors).Add(_supplyShaped); ((IList)_m.MissionLogics).Add(_supplyShaped);
                Set(typeof(BattleShaped), "Now", _supplyShaped);
                Hand(OrderType.StandYourGround, I, R, C, H);
                for (int i = 0; i < 35; i++) { Frames(1); _supplyShaped.OnMissionTick(0.1f); }   // an order of my lieutenant's right after mine would count as older than mine, and the part for lines has to have seen a picture
                _lieutenant.Since();
                Quietly(() =>
                {
                    SupplySouls();
                    foreach (Agent a in MenOf(F(R))) SupplyArm(a, 0);
                    Vec3 at = MenOf(F(R))[0].Position;
                    _supplyNear = SupplyBarrel(at.x + 5, at.y + 9.8f, 2);
                    if (second) _supplyFar = SupplyBarrel(at.x + 5, at.y - 13.2f, 2);
                    if (castle && !storming) SupplyPile();
                    if (filled != null)
                    {
                        var fills = Bare<AmmoSupplyLogic>();
                        Set(fills, "_sideList", filled.ToList()); Set(fills, "Mission", _m);
                        ((IList)_m.MissionBehaviors).Add(fills); ((IList)_m.MissionLogics).Add(fills);
                    }
                });
                if (castle && !storming) SupplyStand(H, 106, -78);
                _seen.Clear();
                var both = Bare<MissionCombatantsLogic>();   // by this part of the game's a battle is told from a town or an arena
                Set(both, "Mission", _m);
                ((IList)_m.MissionBehaviors).Add(both); ((IList)_m.MissionLogics).Add(both);
                BattleSupplies.Attach(_m);
                BattleSupplies[] mine = ((IList)_m.MissionBehaviors).OfType<BattleSupplies>().ToArray();
                foreach (BattleSupplies s in mine) s.EarlyStart();   // the game starts whatever is added while a battle is made with this call, and with no other
                _supplyComes = mine.Length + " added, fault: " + (BattleSupplies.Fault ?? "not tried") + string.Concat(_seen.Where(x => !x.StartsWith("MissingField")).Take(2).Select(x => ", thrown inside: " + x));
                Calls.Clear(); _seen.Clear(); Screen.Clear();
            }

            /// <summary>Where a man has his place while his formation is sent somewhere: the game reckons it from the ground, which the bench has not, and answers with where he stands. Here it is the order's own point.</summary>
            private static bool SupplySent(Formation __instance, ref WorldPosition __result)
            {
                if (Does(__instance) != "Move" || ShapedDoors.Of(__instance) != null) return true;
                Vec2 to = __instance.GetReadonlyMovementOrderReference().GetPosition(__instance);
                if (!to.IsValid) return true;
                __result = new WorldPosition(Mission.Current.Scene, new UIntPtr(7), new Vec3(to.x, to.y, 5), true);
                return false;
            }
            /// <summary>How far from the pile the nearest and the farthest of its men have their places, as the game says it.</summary>
            private string SupplyFar(FormationClass k)
            {
                try { double[] d = MenOf(F(k)).Select(a => F(k).GetOrderPositionOfUnit(a).AsVec2).Select(v => Math.Sqrt((v.x - 104) * (v.x - 104) + (v.y + 76) * (v.y + 76))).OrderBy(x => x).ToArray(); return d.Length == 0 ? "no men" : "their places " + d[0].ToString("0", CultureInfo.InvariantCulture) + " to " + d.Last().ToString("0", CultureInfo.InvariantCulture) + " m from the pile"; }
                catch (Exception e) { return "their places can't be asked for (" + e.GetType().Name + ")"; }
            }

            private void SupplyFrames(int n, Action each = null)
            {
                for (; n > 0; n--)
                {
                    Frames(1);
                    try { _supplyShaped?.OnMissionTick(0.1f); } catch (Exception e) { _out = _out ?? e; }
                    try { BattleSupplies.Now?.OnMissionTick(0.1f); } catch (Exception e) { _supplyOut = _supplyOut ?? e; }
                    each?.Invoke();
                }
            }

            // ---------- what is seen of it ----------

            private string _supplyComes = "";   // what came of adding it to the battle
            private static List<KeyValuePair<Agent, ArrowBarrel>> SupplyAway() { var all = new List<KeyValuePair<Agent, ArrowBarrel>>(); if (BattleSupplies.Now?.Away != null) all.AddRange(BattleSupplies.Now.Away); return all; }
            private static List<KeyValuePair<Formation, StonePile>> SupplyThrowing() { var all = new List<KeyValuePair<Formation, StonePile>>(); if (BattleSupplies.Now?.Throwing != null) all.AddRange(BattleSupplies.Now.Throwing); return all; }
            /// <summary>Whom the game itself knows as on his way to a barrel or at it.</summary>
            private int SupplyAtBarrels() => new[] { _supplyNear, _supplyFar }.Where(b => b != null).Sum(b => b.StandingPoints.Count(p => p.HasUser || p.HasAIMovingTo));
            private string SupplyState()
            {
                BattleSupplies s = BattleSupplies.Now;
                string barrel(ArrowBarrel b) => b == null ? "no barrel" : b == _supplyNear ? "the near barrel" : b == _supplyFar ? "the far barrel" : "another barrel";
                string[] thrown = _seen.Where(x => !x.StartsWith("MissingField")).Take(2).ToArray();
                return (s == null ? "no part for stones and barrels (" + _supplyComes + ")" : s.Off ? "off" : "on") + "; away: " + All0(SupplyAway().Select(p => "a man of " + (p.Key?.Formation == null ? "none" : NameOf(p.Key.Formation)) + " to " + barrel(p.Value))) + "; throwing: " + All0(SupplyThrowing().Select(p => NameOf(p.Key)))
                     + (_machines ? "; at the pile: " + Crew(_stones) : "") + "; on my screen: " + All0(Screen) + (_supplyOut == null ? "" : "; let out into the game: " + _supplyOut.GetType().Name + ": " + _supplyOut.Message) + (thrown.Length == 0 ? "" : "; thrown inside: " + All0(thrown));
            }

            public void RunSupplies(string only)
            {
                Set(typeof(Mission), "_current", Bare<Mission>());
                Engine();
                NoScripts();
                Listen();
                ForSupplies();
                foreach (Action part in new Action[] { SupplyBoth, SupplyErrorAtOnce, SupplyErrorLater, SupplyErrorAndLines, SupplyNextBattle, SupplyWhoIsFilled, SupplyTheirsAlone, SupplyPileOfAnOrder, SupplyPileOrderedLater, SupplyTakesThemAlong, SupplyAllGo, SupplyMarchesPast, SupplyLongLine, SupplyTooLong, SupplyAnotherBarrel, SupplyNewOrder }.Where(p => only == null || only.Split(' ').Contains(p.Method.Name)))
                    try { part(); }
                    catch (Exception e) { _check(false, "contract 8: " + part.Method.Name + " ran to its end without an exception (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
                _now = null;
                ShapedDoors.Clear();
            }

            // ---------- 0: without an error both happen; without this the rest would say nothing ----------

            private void SupplyBoth()
            {
                SupplyBattle(true, false);
                SupplyUnder(true);
                SupplyFrames(30);
                List<KeyValuePair<Agent, ArrowBarrel>> away = SupplyAway();
                _check(away.Count == 1 && away[0].Key.Formation == F(R) && away[0].Value == _supplyNear, "battle-shaped.barrels: twelve archers stand 9 m from a barrel without an arrow, and the game fills up nobody: one of them sets out to it (" + SupplyState() + ")");
                _check(SupplyAtBarrels() == 1, "battle-shaped.barrels: the game itself knows him as on his way there (" + SupplyAtBarrels() + "; " + SupplyState() + ")");
                List<KeyValuePair<Formation, StonePile>> throwing = SupplyThrowing();
                _check(throwing.Count == 1 && throwing[0].Key == F(H) && throwing[0].Value == _stones && Works(_stones, H), "battle-shaped.stones: attackers stand under the pile, heavy infantry beside it: it is put to the pile (" + SupplyState() + ")");
                _check(BattleSupplies.Now?.Off == false && Screen.Count == 0 && _supplyOut == null, "contract 8: nobody is told of it, and nothing is wrong (" + SupplyState() + ")");
            }

            // ---------- 1: an error ends only stones and barrels ----------

            private static void SupplyBreaks() => BattleSupplies.Now.Trouble = () => throw new InvalidOperationException("made up for a check");

            private void SupplyErrorAtOnce()
            {
                SupplyBattle(true, false);
                SupplyUnder(true);
                SupplyBreaks();
                SupplyFrames(30);
                _check(BattleSupplies.Now?.Off == true, SupplySwitch + ": an error in the first look: stones and barrels are off for this battle (" + SupplyState() + ")");
                _check(_supplyOut == null, SupplySwitch + ": the error doesn't get out into the game (" + SupplyState() + ")");
                _check(Screen.Count == 1, SupplySwitch + ": one line on my screen says so (" + All0(Screen) + ")");
                int away = 0, threw = 0;
                SupplyFrames(400, () => { away = Math.Max(away, Math.Max(SupplyAway().Count, SupplyAtBarrels())); threw = Math.Max(threw, Math.Max(SupplyThrowing().Count, _stones.UserFormations.Count)); });
                _check(away == 0, SupplySwitch + ": in the forty seconds after it nobody is sent to a barrel (" + away + " at most; " + SupplyState() + ")");
                _check(threw == 0, SupplySwitch + ": nor is anybody put to the pile, though attackers stand under it (" + threw + " at most; " + SupplyState() + ")");
                _check(Screen.Count == 1, SupplySwitch + ": and it isn't said again (" + All0(Screen) + ")");
            }

            private void SupplyErrorLater()
            {
                SupplyBattle(true, false);
                Give(Orders(Order(I, "'do': 'go', 'at': 'left wall'"), Order(C, "'do': 'go', 'at': 'behind the left wall'")));
                SupplyUnder(true);
                SupplyFrames(30);
                bool both = SupplyAway().Count == 1 && SupplyThrowing().Count == 1, led = _lieutenant.Given.Contains(N(I)) && _lieutenant.Given.Contains(N(C)) && Does(F(I)) == "Move" && Does(F(C)) == "Move";
                string before = Does(F(I)) + ", " + Does(F(C)) + "; " + SupplyState();
                Calls.Clear();
                SupplyBreaks();
                SupplyFrames(30);
                _check(both && BattleSupplies.Now?.Off == true && Screen.Count == 1 && _supplyOut == null, SupplySwitch + ": an error while one is on his way to a barrel and others throw: off, and one line on my screen (before: " + before + "; after: " + SupplyState() + ")");
                _check(led && _lieutenant.Given.Contains(N(I)) && _lieutenant.Given.Contains(N(C)) && Does(F(I)) == "Move" && Does(F(C)) == "Move" && !On(I).Concat(On(C)).Any(c => c.Contains("SetMovementOrder") && !c.Contains("Move ") && !c.EndsWith("Move")),
                       SupplySwitch + ": my lieutenant's orders go on: the infantry's march to the wall and the riders' behind it stand, and nobody gives them another order (" + Does(F(I)) + ", " + Does(F(C)) + "; " + Has() + "; " + All0(On(I).Concat(On(C))) + ")");
                _check(Does(F(R)) == "Stop" && Does(F(H)) == "Stop" && !On(R).Concat(On(H)).Any(c => c.Contains("SetMovementOrder")), SupplySwitch + ": the archers and the heavy infantry stand where I told them to (" + Does(F(R)) + ", " + Does(F(H)) + "; " + All0(On(R).Concat(On(H))) + ")");
                _check(SupplyAway().Count == 0 && SupplyAtBarrels() == 0, SupplySwitch + ": it ends for him too who was on his way: he comes back, for nobody would call him back any more (" + SupplyAtBarrels() + " on their way; " + SupplyState() + ")");
                int away = 0;
                SupplyFrames(400, () => away = Math.Max(away, Math.Max(SupplyAway().Count, SupplyAtBarrels())));
                _check(away == 0, SupplySwitch + ": and in the forty seconds after it nobody else sets out (" + away + " at most; " + SupplyState() + ")");
                string word = Heard.Count == 0 ? "nothing" : Lines();
                Give(Orders(Order(I, "'do': 'go', 'at': 'behind the left wall'")));
                SupplyFrames(10);
                _check(On(I).Any(c => c.Contains("SetMovementOrder")) && Does(F(I)) == "Move", SupplySwitch + ": a new order after it is carried out as ever (" + All0(On(I)) + "; told " + word + ")");
            }

            /// <summary>In the open field: a line my lieutenant has given stands, and another can still be given.</summary>
            private void SupplyErrorAndLines()
            {
                SupplyBattle(false, true);
                Give(Orders(Order(I, "'do': 'shape', 'along': [[40, -20], [40, 20]]")));
                SupplyFrames(30);
                ShapedHeld line = ShapedDoors.Of(F(I));
                bool one = SupplyAway().Count == 1;
                SupplyBreaks();
                SupplyFrames(30);
                _check(one && BattleSupplies.Now?.Off == true && Screen.Count == 1, SupplySwitch + ": in the open field too: an archer was on his way to a barrel, then an error: off, and one line on my screen (" + (one ? "one was" : "nobody was") + "; " + SupplyState() + ")");
                _check(line != null && ShapedDoors.Of(F(I)) != null && ShapedDoors.Of(F(I)).Plan.Places.Count == line.Plan.Places.Count, SupplySwitch + ": the infantry's line stands as before (" + (line == null ? "it never stood" : ShapedDoors.Of(F(I)) == null ? "it is gone" : ShapedDoors.Of(F(I)).Plan.Places.Count + " places") + "; " + Has() + "; " + SupplyState() + ")");
                Give(Orders(Order(C, "'do': 'shape', 'along': [[60, 60], [60, 100]]")));
                SupplyFrames(15);
                _check(ShapedDoors.Of(F(C)) != null && ShapedDoors.Of(F(I)) != null, SupplySwitch + ": and the riders still get one after it (" + (ShapedDoors.Of(F(C)) == null ? "none" : "they do") + "; " + All0(_lieutenant.Since()) + "; " + SupplyState() + ")");
            }

            private void SupplyNextBattle()
            {
                SupplyBattle(true, false);
                SupplyUnder(true);
                SupplyBreaks();
                SupplyFrames(30);
                BattleSupplies old = BattleSupplies.Now;
                bool off = old?.Off == true;
                SupplyBattle(true, false);
                SupplyUnder(true);
                _check(off && BattleSupplies.Now != null && BattleSupplies.Now != old && !BattleSupplies.Now.Off, SupplySwitch + ": after a battle with an error the next one has it on again (" + (off ? "" : "it never went off; ") + (BattleSupplies.Now == old ? "still the old one; " : "") + SupplyState() + ")");
                SupplyFrames(30);
                _check(SupplyAway().Count == 1 && SupplyThrowing().Count == 1 && Screen.Count == 0, SupplySwitch + ": and in it one goes to the barrel and others throw, as ever (" + SupplyState() + ")");
            }

            // ---------- 2: whose arrows the game fills up ----------

            /// <summary>Everything else is alike, so what decides is only which sides the game fills up, not who holds the castle.</summary>
            private void SupplyWhoIsFilled()
            {
                foreach (bool storming in new[] { true, false })
                    foreach (BattleSideEnum[] filled in new[] { null, new[] { BattleSideEnum.Defender }, new[] { BattleSideEnum.Attacker }, new[] { BattleSideEnum.Attacker, BattleSideEnum.Defender }, new BattleSideEnum[0] })
                    {
                        SupplyBattle(true, storming, filled);
                        BattleSideEnum mine = storming ? BattleSideEnum.Attacker : BattleSideEnum.Defender;
                        bool goes = filled == null || !filled.Contains(mine);
                        int most = 0;
                        SupplyFrames(goes ? 40 : 200, () => most = Math.Max(most, Math.Max(SupplyAway().Count(p => p.Key.Team == _mine), SupplyAtBarrels())));
                        _check(goes ? most == 1 : most == 0, SupplyGarrison + ": I " + (storming ? "storm" : "hold") + " the castle, the game fills up " + (filled == null ? "nobody" : filled.Length == 0 ? "no side" : string.Join(" and ", filled.Select(s => "the " + s.ToString().ToLowerInvariant() + "s"))) + ": of my archers without arrows, a barrel 9 m away, "
                               + (goes ? "one goes" : "nobody goes in twenty seconds") + " (" + most + " at most; " + SupplyState() + ")");
                    }
                SupplyBattle(true, false, new[] { BattleSideEnum.Defender });
                SupplyUnder(true);
                SupplyFrames(30);
                _check(SupplyThrowing().Count == 1 && SupplyAway().Count == 0, "battle-shaped.stones: a garrison whose arrows the game fills up throws stones all the same (" + SupplyState() + ")");
            }

            /// <summary>The enemy's formations have it only while their agent leads; on this field nobody of ours leads them.</summary>
            private void SupplyTheirsAlone()
            {
                SupplyBattle(false, true);
                Quietly(() =>
                {
                    List<Agent> archers = MenOf(_theirs.GetFormation(R));
                    foreach (Agent a in archers) SupplyArm(a, 0);
                    _theirs.GetFormation(R).SetMovementOrder(MovementOrder.MovementOrderStop);
                    _supplyFar = SupplyBarrel(archers[0].Position.x + 5, archers[0].Position.y + 9.8f, 2);
                });
                int most = 0;
                SupplyFrames(100, () => most = Math.Max(most, SupplyAway().Count(p => p.Key.Team == _theirs)));
                _check(most == 0, "contract 8, everywhere and by itself: the enemy's archers stand without arrows beside a barrel, and no agent leads them: they are the game's, and nobody of ours sends them (" + most + " at most; " + SupplyState() + ")");
            }

            // ---------- 3: a pile somebody was ordered to ----------

            private string SupplyStones() => _lieutenant.Ground?.Things?.FirstOrDefault(t => t.Kind == "stones")?.Name ?? "stones";

            private void SupplyPileOfAnOrder()
            {
                foreach (string by in new[] { "my lieutenant's order", "my own click" })
                {
                    SupplyBattle(true, false);
                    SupplyStand(I, 112, -72);                   // 9 m from the pile; the heavy infantry stands nearer
                    SupplyFrames(20);
                    if (by == "my own click") Click(_stones, I); else Give(Orders(Order(I, "'do': 'work', 'thing': '" + SupplyStones() + "'")));
                    SupplyFrames(20);
                    bool at = Works(_stones, I), left = false, ours = false, others = false;
                    string before = SupplyState();
                    SupplyUnder(true);
                    SupplyFrames(350, () => { left |= !Works(_stones, I); ours |= SupplyThrowing().Count > 0; others |= Works(_stones, H); });
                    _check(at && !ours, SupplyOrdered + ": the infantry was put to the pile by " + by + ", then attackers come under it: the pile stands in nobody's Throwing, for 35 seconds (" + (at ? "" : "it never got there: " + before + "; ") + SupplyState() + ")");
                    _check(at && !left, SupplyOrdered + ": put there by " + by + ", the infantry stays at the pile (" + SupplyState() + ")");
                    _check(at && !others, SupplyOrdered + ": put there by " + by + ", nobody else is called to that pile, though heavy infantry stands nearer (" + SupplyState() + ")");
                    SupplyUnder(false);
                    left = false;
                    SupplyFrames(60, () => left |= !Works(_stones, I));
                    _check(at && !left, SupplyOrdered + ": put there by " + by + ", then nobody stands under it any more: ours doesn't take them away, that is the order's business (" + SupplyState() + ")");
                }
            }

            /// <summary>Others throw by themselves already when the order comes: from then on the pile is the order's.</summary>
            private void SupplyPileOrderedLater()
            {
                SupplyBattle(true, false);
                SupplyStand(I, 112, -72);
                SupplyUnder(true);
                SupplyFrames(30);
                bool threw = SupplyThrowing().Any(p => p.Key == F(H));
                Give(Orders(Order(I, "'do': 'work', 'thing': '" + SupplyStones() + "'")));
                SupplyFrames(30);
                bool at = Works(_stones, I), left = false;
                _check(threw && at && SupplyThrowing().Count == 0, SupplyOrdered + ": heavy infantry throws by itself, then my lieutenant orders the infantry to the pile: from then on it is that order's, and in nobody's Throwing (" + (threw ? "" : "nobody threw before; ") + SupplyState() + ")");
                SupplyFrames(100, () => left |= !Works(_stones, I));
                _check(at && !left, SupplyOrdered + ": and the infantry stays there (" + SupplyState() + ")");
            }

            // ---------- the formation goes, and its throwers with it ----------

            /// <summary>I tell them to follow me, in the game's own order menu.</summary>
            private void SupplyFollows(FormationClass k) => Quietly(() =>
            {
                OrderController c = _mine.PlayerOrderController;
                c.ClearSelectedFormations();
                c.SelectFormation(F(k));
                c.SetOrderWithAgent(OrderType.FollowMe, _me);
            });

            /// <summary>
            /// The heavy infantry throws; then it gets an order. The right wall is 4 m from the pile, the place behind it 21 m, the one behind the left wall 157 m; men may be sent from 25 m.
            /// Nobody walks on this bench, so its men still stand beside the pile afterwards: what counts is where it was told to go.
            /// </summary>
            private void SupplyTakesThemAlong()
            {
                foreach (var (what, along, order) in new (string, bool, Action)[]
                {
                    ("told to go behind the left wall, 157 m from the pile", true, () => Give(Orders(Order(H, "'do': 'go', 'at': 'behind the left wall'")))), ("sent on a charge", true, () => Hand(OrderType.Charge, H)),
                    ("told to follow me", true, () => SupplyFollows(H)), ("told to flee", true, () => Hand(OrderType.Retreat, H)),
                    ("told to go to the right wall, 4 m from the pile", false, () => Give(Orders(Order(H, "'do': 'go', 'at': 'right wall'")))), ("told to go behind the right wall, 21 m from the pile", false, () => Give(Orders(Order(H, "'do': 'go', 'at': 'behind the right wall'"))))
                })
                {
                    SupplyBattle(true, false);
                    SupplyUnder(true);
                    SupplyFrames(30);
                    bool threw = SupplyThrowing().Any(p => p.Key == F(H)) && Works(_stones, H);
                    string before = Does(F(H));
                    order();
                    SupplyFrames(15);
                    bool at = Works(_stones, H) || SupplyThrowing().Any(p => p.Key == F(H));
                    string say = (threw ? "" : "it never threw; ") + "before " + before + ", then " + Does(F(H)) + ", " + SupplyFar(H) + "; " + SupplyState();
                    if (along)
                    {
                        _check(threw && !at, "battle-shaped.stones-back: heavy infantry throws and is " + what + ": it takes its throwers along at once (" + say + ")");
                        bool again = false;
                        SupplyFrames(100, () => again |= Works(_stones, H) || SupplyThrowing().Any(p => p.Key == F(H)));
                        _check(threw && !again, "battle-shaped.stones-back: " + what + ", it isn't put to the pile again while that order stands, though attackers are still under it (" + SupplyState() + ")");
                    }
                    else _check(threw && at, "battle-shaped.stones-back: heavy infantry throws and is " + what + ", no farther than men may be sent from: they go on throwing (" + say + ")");
                }
            }

            /// <summary>Men of this formation whom the game knows as at the pile or on their way to it.</summary>
            private int SupplyAtPile(FormationClass k) => _stones.StandingPoints.Count(p => p.UserAgent?.Formation == F(k) || p.MovingAgent?.Formation == F(k));
            private string SupplyRanks(FormationClass k) => F(k).CountOfUnits + " men, " + F(k).CountOfDetachedUnits + " of them out of the ranks, " + SupplyAtPile(k) + " at the pile or on their way to it, " + SupplyFar(k);

            /// <summary>
            /// The heavy infantry throws; then it is sent 157 m away, and every one of its men goes. For half a minute nobody is sent back, also when a formation taken off a pile could be sent there again.
            /// Nobody walks on this bench: its men stay near the pile the whole time, with attackers under it.
            /// </summary>
            private void SupplyAllGo()
            {
                const string to = "battle-shaped.stones-back: a formation throws and is sent to a spot 157 m from the pile";
                SupplyBattle(true, false);
                SupplyUnder(true);
                int all = F(H).CountOfUnits, most = 0;
                SupplyFrames(30, () => most = Math.Max(most, Math.Max(SupplyAtPile(H), F(H).CountOfDetachedUnits)));
                bool threw = Works(_stones, H) && SupplyThrowing().Any(p => p.Key == F(H));
                _check(threw, "battle-shaped.stones: before the order it is put to the pile; without this the rest says nothing. Whom of its men the game sends there it settles itself, which this bench doesn't do (" + most + " at most; " + SupplyRanks(H) + "; " + SupplyState() + ")");
                Give(Orders(Order(H, "'do': 'go', 'at': 'behind the left wall'")));
                SupplyFrames(15);
                _check(threw && F(H).CountOfUnits == all && F(H).CountOfDetachedUnits == 0 && SupplyAtPile(H) == 0, to + ": all its men go, none is left at the pile (" + SupplyRanks(H) + "; " + SupplyState() + ")");
                int frame = 0, back = -1, men = 0;
                SupplyFrames(300, () =>
                {
                    frame++;
                    int now = Math.Max(SupplyAtPile(H), F(H).CountOfDetachedUnits);
                    men = Math.Max(men, now);
                    if (back < 0 && (now > 0 || Works(_stones, H) || SupplyThrowing().Any(p => p.Key == F(H)))) back = frame;
                });
                _check(threw && back < 0, to + ": in the thirty seconds after it nobody is sent back (" + (back < 0 ? "never" : "after " + (1.5 + back / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + " s, " + men + " men at most") + "; " + SupplyRanks(H) + "; " + SupplyState() + ")");
            }

            /// <summary>The heavy infantry is on its way to a place 157 m from the pile, and its way leads past the pile, under which attackers stand: from 43 m before it to 43 m behind it at 4 m a second.</summary>
            private void SupplyMarchesPast()
            {
                SupplyBattle(true, false);
                SupplyStand(H, 106, -120);
                Give(Orders(Order(H, "'do': 'go', 'at': 'behind the left wall'")));
                SupplyFrames(20);
                string told = Does(F(H)) + ", " + SupplyFar(H);
                SupplyUnder(true);
                int lost = 0, most = 0; float at = 0; bool put = false;
                for (float y = -120; y <= -34; y += 2)
                {
                    SupplyStand(H, 106, y);
                    SupplyFrames(5, () =>
                    {
                        int now = Math.Max(SupplyAtPile(H), F(H).CountOfDetachedUnits);
                        bool here = now > 0 || Works(_stones, H) || SupplyThrowing().Any(p => p.Key == F(H));
                        if (here) { if (!put) at = y; put = true; lost++; most = Math.Max(most, now); }
                    });
                }
                _check(!put, "battle-shaped.stones-back: a formation that only marches past a pile, on its way to a place 157 m from it, loses nobody to it, though attackers stand under it (" + (put ? "put to it first with its men " + Math.Abs(at + 77).ToString("0", CultureInfo.InvariantCulture) + " m " + (at < -77 ? "before" : "behind") + " it, for " + (lost / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + " s in all, " + most + " men at most" : "never put to it") + "; its order " + told + "; " + SupplyRanks(H) + "; " + SupplyState() + ")");

                // the same way, but told to stop beside the pile: then it stands there, and throws
                SupplyBattle(true, false);
                SupplyStand(H, 106, -120);
                SupplyUnder(true);
                SupplyStand(H, 106, -78);
                Hand(OrderType.StandYourGround, H);
                SupplyFrames(30);
                _check(Works(_stones, H) && SupplyThrowing().Any(p => p.Key == F(H)), "battle-shaped.stones: the same formation, come the same way and told to stop beside the pile, is put to it (" + SupplyRanks(H) + "; " + SupplyState() + ")");
            }

            /// <summary>A place on the map in the metres in which my lieutenant gives orders: ahead, beside.</summary>
            private string SupplySpot(double x, double y)
            {
                BattleFrameOfReference f = _lieutenant.Frame;
                string n(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
                return "[" + n((x - f.X) * f.Ax + (y - f.Y) * f.Ay) + ", " + n((x - f.X) * f.Ay - (y - f.Y) * f.Ax) + "]";
            }
            private static double SupplyFromPile(ShapedPlace p) => Math.Sqrt((p.X - 104) * (p.X - 104) + (p.Y + 76) * (p.Y + 76));

            /// <summary>The heavy infantry holds a line of 100 m along the wall. Near the pile is whose own place lies within 25 m of it; the middle of the line, the order's one point, doesn't count.</summary>
            private void SupplyLongLine()
            {
                const string id = "battle-shaped.stones-passing";
                foreach (var (what, from, to, stand, throws) in new[]
                {
                    ("a line of 100 m along the wall that begins beside the pile, its middle 41 m from it, everybody at his place", -86, 14, "", true),
                    ("a line of 100 m along the wall that begins 36 m from the pile, everybody at his place", -40, 60, "", false),
                    ("the same line, and the men still pass the pile on their way there", -40, 60, "pile", false),
                    ("a line that begins beside the pile, but the men are still 90 m away", -86, 14, "far", false)
                })
                {
                    SupplyBattle(true, false);
                    if (stand != "pile") SupplyStand(H, 106, 14);
                    MySideTaken took = Give(Orders(Order(H, "'do': 'shape', 'along': [" + SupplySpot(106, from) + ", " + SupplySpot(106, to) + "], 'shape': 'line'")));
                    string told = string.Join(" | ", took?.Refused ?? new List<string>());
                    SupplyFrames(12);
                    for (int i = 0; i < 60 && ShapedDoors.Of(F(H)) == null; i++) { told += string.Join(" | ", _lieutenant.Since()); SupplyFrames(1); }   // the ground near its ends may be looked for over several pictures
                    ShapedHeld line = ShapedDoors.Of(F(H));
                    if (line == null) { _check(false, id + ": " + what + ": the line stands at all (told: " + (told == "" ? "nothing" : told) + "; " + SupplyState() + ")"); continue; }
                    double[] off = MenOf(F(H)).Select(a => line.At(a)).Where(i => i >= 0).Select(i => SupplyFromPile(line.Plan.Places[i])).OrderBy(d => d).ToArray();
                    if (stand == "") Quietly(() => { foreach (Agent a in MenOf(F(H))) { int i = line.At(a); if (i >= 0) PutAt(a, (float)line.Plan.Places[i].X, (float)line.Plan.Places[i].Y); } F(H).OnUnitAddedOrRemoved(); });
                    string places = off.Length + " places from " + (off.Length == 0 ? "-" : off[0].ToString("0", CultureInfo.InvariantCulture) + " to " + off.Last().ToString("0", CultureInfo.InvariantCulture)) + " m off, " + off.Count(d => d <= 25) + " of them near it";
                    bool fits = from == -86 ? off.Count(d => d <= 25) >= 2 && off.Last() > 60 : off.Length > 0 && off[0] > 30;
                    SupplyUnder(true);
                    bool put = false;
                    SupplyFrames(throws ? 30 : 100, () => put |= SupplyThrowing().Any(p => p.Key == F(H)));
                    _check(fits && put == throws, id + ": " + what + ": " + (throws ? "those beside the pile throw" : "nobody is sent to it in ten seconds") + " (" + places + "; " + (put ? "put to it" : "not put to it") + "; " + SupplyRanks(H) + "; " + SupplyState() + ")");
                    if (throws) _check(put && SupplyAtPile(H) <= 2 && F(H).CountOfDetachedUnits <= 2, "battle-shaped.stones: as many as the pile has places, two; all others stay in the line (" + SupplyRanks(H) + ")");
                }
            }

            // ---------- back in time ----------

            /// <summary>On the bench nobody walks, so whoever sets out never arrives: after half a minute he is called back, and for twenty seconds nobody tries that barrel.</summary>
            private void SupplyTooLong()
            {
                SupplyBattle(false, true);
                int frame = 0, from = -1, back = -1, again = -1;
                SupplyFrames(580, () => { frame++; bool there = SupplyAway().Count > 0; if (from < 0) { if (there) from = frame; } else if (back < 0) { if (!there) back = frame; } else if (again < 0 && there) again = frame; });
                double on = (back - from) / 10.0, rest = (again - back) / 10.0;
                _check(from > 0 && from <= 15, "contract 8, looked at once a second: he sets out in the first second or so (" + (from / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + " s; " + SupplyState() + ")");
                _check(from > 0 && back > 0 && on >= 29 && on <= 31.5, "battle-shaped.barrels-longest: he doesn't get there, and is called back after 30 seconds (" + (back < 0 ? "never" : on.ToString("0.0", CultureInfo.InvariantCulture) + " s") + "; " + SupplyState() + ")");
                _check(back > 0 && again > 0 && rest >= 19 && rest <= 22, "battle-shaped.barrels-again: nobody of his formation tries that barrel for 20 seconds, then somebody does (" + (again < 0 ? "never again" : rest.ToString("0.0", CultureInfo.InvariantCulture) + " s") + "; " + SupplyState() + ")");
            }

            private void SupplyAnotherBarrel()
            {
                SupplyBattle(false, true, null, true);
                int frame = 0, back = -1, other = -1, same = -1; bool first = false;
                SupplyFrames(480, () =>
                {
                    frame++;
                    List<KeyValuePair<Agent, ArrowBarrel>> away = SupplyAway();
                    bool near = away.Any(p => p.Value == _supplyNear), far = away.Any(p => p.Value == _supplyFar);
                    if (back < 0) { if (near) first = true; else if (first) back = frame; }
                    if (back > 0) { if (far && other < 0) other = frame; if (near && same < 0) same = frame; }
                });
                _check(first && back > 0 && other > 0 && other - back <= 15, SupplyBack + ": called back from the near barrel, 9 m away, somebody goes to the other, 14 m away, at once, that is with the next look (" + (first ? "" : "nobody went to the near one first; ") + (back < 0 ? "never called back" : other < 0 ? "nobody went to the other" : ((other - back) / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + " s") + "; " + SupplyState() + ")");
                _check(back > 0 && (same < 0 || same - back >= 190), "battle-shaped.barrels-again: and nobody to the near one in the meantime (" + (same < 0 ? "nobody" : "after " + ((same - back) / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + " s") + "; " + SupplyState() + ")");
            }

            private void SupplyNewOrder()
            {
                SupplyBattle(false, true);
                SupplyFrames(30);
                bool one = SupplyAway().Count == 1;
                Hand(OrderType.Charge, R);
                SupplyFrames(15);
                _check(one && SupplyAway().Count == 0 && SupplyAtBarrels() == 0, SupplyBack + ": one is on his way to a barrel, then I send his formation on a charge: he is called back at once (" + (one ? "" : "nobody was on his way; ") + SupplyAtBarrels() + " on their way; " + Does(F(R)) + "; " + SupplyState() + ")");
                int most = 0;
                SupplyFrames(300, () => most = Math.Max(most, Math.Max(SupplyAway().Count, SupplyAtBarrels())));
                _check(one && most == 0, "battle-shaped.barrels: nobody goes to a barrel while his formation charges, for half a minute (" + most + " at most; " + Does(F(R)) + "; " + SupplyState() + ")");
                Hand(OrderType.StandYourGround, R);
                SupplyFrames(30);
                _check(one && SupplyAway().Count == 1, "battle-shaped.barrels: told to stand again they do (" + Does(F(R)) + "; " + SupplyState() + ")");
            }
        }
    }
}
