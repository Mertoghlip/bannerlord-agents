using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.View.MissionViews;
using TaleWorlds.MountAndBlade.View.MissionViews.Order;
using TaleWorlds.MountAndBlade.View.Screens;
using Shape = TaleWorlds.MountAndBlade.ArrangementOrder.ArrangementOrderEnum;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// The line I draw (contract battle-shaped, section 6): it takes the point under the cursor each half metre and the way I look there, shows a flag for each man, arrows where they will
    /// look and a line of text, and gives the order when I let the button go. The right button, or leaving the menu's page, drops it.
    /// </summary>
    internal sealed class ShapedView : MissionView
    {
        /// <summary>A new point each half metre; a line shorter than this is a click; one arrow for so many metres of front.</summary>
        private const double Step = 0.5, Click = 1.5, ArrowEvery = 4;
        /// <summary>Working the places out may take this share of the time while I draw: what takes 7 ms is done anew after 70. Of it so much goes to the places that look into the yard (ms).</summary>
        private const double Share = 0.1, Yard = 3;
        private const string Drawing = "drawing a line";
        /// <summary>The ray the game's own drag sends into the field.</summary>
        private const BodyFlags UnderCursor = (BodyFlags)67188481;
        private const float Thick = 0.3f;

        private static ShapedView _now;

        private readonly BattleShaped _battle;
        private readonly List<double[]> _line = new List<double[]>();
        private readonly List<GameEntity> _flags = new List<GameEntity>(), _arrows = new List<GameEntity>();
        private readonly Stopwatch _since = new Stopwatch();
        private double _lookX, _lookY, _cost;
        private List<ShapedPart> _parts;
        private bool _drawing, _dropped, _mouse, _asked;
        /// <summary>I am drawing, or have dropped the drawing and still hold the button.</summary>
        internal static bool Busy => _now != null && (_now._drawing || _now._dropped);
        private GauntletLayer _layer;
        private GauntletMovieIdentifier _movie;
        private BattleMarksVM _vm;
        private static Action<OrderTroopPlacer> _hide;

        private ShapedView(BattleShaped battle) { _battle = battle; }

        internal static ShapedView Attach(Mission mission, BattleShaped battle)
        {
            _now = null;
            if (!(MissionState.Current?.Handler is MissionScreen screen)) return null;
            var view = new ShapedView(battle);
            mission.AddMissionBehavior(view);
            screen.RegisterView(view);
            return _now = view;
        }

        // ---------------------------------------------------------------- the drawing

        /// <summary>The game's drag, thirty times a second while the button is down and once when it is let go. True: it is ours.</summary>
        internal static bool Draw(OrderTroopPlacer placer, bool give)
        {
            ShapedView v = _now;
            if (v == null || v._battle != BattleShaped.Now) return false;
            bool open = ShapedMenu.Open;
            if (!open && !v._drawing && !v._dropped) return false;
            Hide(placer);
            if (!open || v._dropped)
            {
                // the page was left while I drew: nothing is given, and until the button is up the game's own drag doesn't take over either
                v.Drop();
                v._dropped = !give;
                return true;
            }
            v.Frame(give);
            return true;
        }

        private static void Hide(OrderTroopPlacer placer)
        {
            if (_hide == null) _hide = AccessTools.MethodDelegate<Action<OrderTroopPlacer>>(AccessTools.Method(typeof(OrderTroopPlacer), "HideOrderPositionEntities"));
            _hide(placer);
        }

        private void Frame(bool give)
        {
            if (!_drawing) Start();
            if (Point(out Vec3 at) && (_line.Count == 0 || Far(_line[_line.Count - 1], at) >= Step))
            {
                Vec3 look = MissionScreen.CombatCamera.Direction;
                double l = Math.Sqrt(look.x * look.x + look.y * look.y);
                // in long strides, as when I turn fast, each half metre counts, not each picture
                double weight = _line.Count == 0 ? 1 : Math.Max(1, Far(_line[_line.Count - 1], at) / Step);
                if (l > 1e-3) { _lookX += look.x / l * weight; _lookY += look.y / l * weight; }
                _line.Add(new double[] { at.x, at.y, at.z });
                _parts = null;
            }
            if (_line.Count == 0) { if (give) Drop(); return; }
            if (give) { Let(); return; }
            if (_asked || _parts != null || _since.IsRunning && _since.Elapsed.TotalMilliseconds < _cost / Share) return;
            _asked = true;
            _battle.Next(Drawing, Preview, null, true);
        }

        /// <summary>In the battle's own turn: the men are counted here, and in the screen's turn the game's second thread may be sorting them.</summary>
        private void Preview()
        {
            _asked = false;
            if (!_drawing || _line.Count == 0) return;
            var t = Stopwatch.StartNew();
            _parts = Work(_line, Chosen(), ShapedMenu.Shape, Look(), From());
            Show();
            _cost = t.Elapsed.TotalMilliseconds;
            _since.Restart();
        }

        private void Start()
        {
            _drawing = true;
            _mouse = MissionScreen.MouseVisible;
            _line.Clear();
            _parts = null;
            _lookX = _lookY = 0;
            _since.Reset();
        }

        private static double Far(double[] a, Vec3 b) => Math.Sqrt((a[0] - b.x) * (a[0] - b.x) + (a[1] - b.y) * (a[1] - b.y));

        /// <summary>What the game's own drag takes: the first solid thing or ground under the cursor, or under the middle of the screen while the mouse doesn't show.</summary>
        private bool Point(out Vec3 at)
        {
            at = Vec3.Invalid;
            // while I turn the camera with the right button the mouse is hidden, and the middle of the screen isn't where I draw
            if (_mouse && !MissionScreen.MouseVisible) return false;
            Vec2 on = MissionScreen.MouseVisible ? Input.GetMousePositionRanged() : new Vec2(0.5f, 0.5f);
            MissionScreen.ScreenPointToWorldRay(on, out Vec3 a, out Vec3 b);
            if (!Mission.Scene.RayCastForClosestEntityOrTerrain(a, b, out float far, out WeakGameEntity _, Thick, UnderCursor)) return false;
            Vec3 way = b - a;
            way.Normalize();
            at = a + way * far;
            return at.IsValid && !float.IsNaN(at.z);
        }

        private List<Formation> Chosen() => Mission.PlayerTeam.PlayerOrderController.SelectedFormations.ToList();

        /// <summary>The chosen formations in the order in which they stand along the line now, so that their ways don't cross.</summary>
        private static List<Formation> Mine(List<Formation> chosen, List<double[]> line)
        {
            var l = chosen.Where(f => f.CountOfUnitsWithoutDetachedOnes > 0).ToList();
            if (l.Count < 2) return l;
            double dx = line[line.Count - 1][0] - line[0][0], dy = line[line.Count - 1][1] - line[0][1];
            return l.OrderBy(f => { Vec2 p = f.CurrentPosition; return p.x * dx + p.y * dy; }).ToList();
        }

        private List<ShapedPart> Work(List<double[]> drawn, List<Formation> chosen, Shape shape, double[] look, double[] from)
        {
            List<double[]> line = Line(drawn, chosen, look, shape);
            return line == null ? new List<ShapedPart>() : _battle.Work(Mine(chosen, line), line, shape, look, from, null, Yard);
        }

        private double[] Look()
        {
            double l = Math.Sqrt(_lookX * _lookX + _lookY * _lookY);
            if (l > 1e-6) return new[] { _lookX / l, _lookY / l };
            Vec3 d = MissionScreen.CombatCamera.Direction;
            return new double[] { d.x, d.y };
        }

        /// <summary>The line as drawn. A click stands for a straight one there, square to my look and as wide as the chosen formations are now.</summary>
        private static List<double[]> Line(List<double[]> drawn, List<Formation> chosen, double[] look, Shape shape)
        {
            double length = 0;
            for (int i = 0; i + 1 < drawn.Count; i++) length += Math.Sqrt((drawn[i][0] - drawn[i + 1][0]) * (drawn[i][0] - drawn[i + 1][0]) + (drawn[i][1] - drawn[i + 1][1]) * (drawn[i][1] - drawn[i + 1][1]));
            if (length >= Click) return new List<double[]>(drawn);
            double wide = 0;
            foreach (Formation f in chosen.Where(f => f.CountOfUnitsWithoutDetachedOnes > 0))
            {
                ShapedAsk a = BattleShaped.Of(f, shape);
                wide += Math.Min(a.Men, Math.Max(Math.Sqrt(a.Men), f.Width / (f.Interval + f.UnitDiameter))) * a.Across + BattleShaped.Gap;
            }
            if (wide < Click) return null;
            double[] m = drawn[0];
            // half to the left of my look and half to the right; on uneven ground each part finds its own height from the one before it
            var l = new List<double[]>();
            for (int i = -10; i <= 10; i++) l.Add(new[] { m[0] - look[1] * -i / 20.0 * wide, m[1] + look[0] * -i / 20.0 * wide, m[2] });
            return l;
        }

        /// <summary>Where I stand; with the free camera the ground under it.</summary>
        private double[] From()
        {
            Vec3 c = MissionScreen.CombatCamera.Position;
            Agent me = Mission.MainAgent;
            if (me != null && me.IsActive() && (me.Position - c).LengthSquared < 400f) c = me.Position;
            return new double[] { c.x, c.y, c.z };
        }

        /// <summary>The button is up: the order goes out in the battle's next turn, with everything as it is at this moment.</summary>
        private void Let()
        {
            Shape shape = ShapedMenu.Shape;
            double[] look = Look(), from = From();
            var drawn = new List<double[]>(_line);
            List<Formation> chosen = Chosen();
            Drop();
            _battle.Next(Drawing, () => Give(Work(drawn, chosen, shape, look, from), shape), null, true);
        }

        private void Give(List<ShapedPart> parts, Shape shape)
        {
            foreach (ShapedPart p in parts.Where(p => p.Plan?.Why != null)) Ui.Say(p.F.FormationIndex.GetName() + " has no place along that line: " + p.Plan.Why + ".", Colors.Yellow);
            // one formation after the other: what would hold up this picture comes in the next
            foreach (ShapedPart p in parts.Where(p => p.Plan != null && p.Plan.Why == null)) { ShapedPart one = p; _battle.Next(Drawing, () => One(one, shape), p.F, true); }
        }

        private void One(ShapedPart p, Shape shape)
        {
            List<Formation> given = _battle.Give(new List<ShapedPart> { p }, shape);
            if (given.Count == 0) return;
            // my lieutenant learns of it as of any order of my hand (battle-shaped.by-hand)
            Mission.GetMissionBehavior<BattleMine>()?.Drawn(given);
            Log.Line("shaped formation: " + p.F.FormationIndex + " " + (shape == Shape.ShieldWall ? "shield wall" : "line") + " along " + Math.Round(p.Plan.Length) + " m: " + Says(p));
        }

        /// <summary>F1 or F2 while the chosen formations stand along a line already: the same line in the other spacing.</summary>
        internal static void Again(Shape shape)
        {
            ShapedView v = _now;
            if (v == null || v._battle != BattleShaped.Now) return;
            foreach (Formation f in v.Chosen())
                v._battle.Next("the other spacing", () =>
                {
                    ShapedHeld h = BattleShaped.On(f);
                    if (h == null || h.Shape == shape) return;
                    List<ShapedPart> parts = v._battle.Work(new List<Formation> { f }, h.Ask.Line, shape, h.Ask.Look, h.Ask.From, h.Ask.Edge);
                    foreach (ShapedPart p in parts) { p.Same = true; p.Told = h.Told; p.Faces = h.Faces; }
                    v.Give(parts, shape);
                }, f, true);
        }

        // ---------------------------------------------------------------- what is shown

        /// <summary>Whoever stands behind so many ranks neither fights nor steps up in time (battle-shaped.useful-ranks).</summary>
        private const int Useful = 7;

        /// <summary>"31 on the wall, 12 in the tower, 9 wait below"; in the open "120 in 2 ranks".</summary>
        internal static string Says(ShapedPart p)
        {
            ShapedResult r = p.Plan;
            if (r.Why != null) return r.Why;
            int ranks = r.Places.Where(q => !q.Waits).Select(q => q.Row).DefaultIfEmpty(0).Max() + 1, stand = Math.Min(p.Ask.Men, r.Places.Count(q => !q.Waits));
            var says = new List<string>();
            if (r.Places.Any(q => q.View > 0))
            {
                says.Add((r.CanShoot - r.OtherFloors) + " on the line with a free shot");
                if (r.OtherFloors > 0) says.Add(r.OtherFloors + " on other floors");
                if (stand > r.CanShoot) says.Add((stand - r.CanShoot) + " behind them");
            }
            else
            {
                says.Add(stand + (ranks == 1 ? " in one rank" : " in " + ranks + " ranks"));
                int deep = r.Places.Take(p.Ask.Men).Count(q => !q.Waits && q.Row >= Useful);
                if (deep > 0) says.Add(deep + " of them too far back to help");
            }
            if (BattleShaped.Thin(p)) says.Add("they stand far apart");
            if (r.Waiting > 0) says.Add(r.Waiting + " wait below");
            if (r.NoRoom > 0) says.Add(r.NoRoom + " find no room");
            if (r.Held >= 1) says.Add(Math.Round(r.Held) + " m held by the enemy");
            if (r.LeftOut >= 1) says.Add(Math.Round(r.LeftOut) + " m without ground");
            return string.Join(", ", says);
        }

        private void Show()
        {
            int flag = 0, arrow = 0;
            foreach (ShapedPart p in _parts)
            {
                double last = double.MinValue;
                int n = 0;
                foreach (ShapedPlace q in p.Plan.Places)
                {
                    if (n++ >= p.Ask.Men) break;
                    GameEntity e = At(_flags, flag++, "order_flag_small", q, 0f);
                    e.SetFactorColor(Colour(q));
                    if (q.Row != 0 || q.Waits || last != double.MinValue && q.Along - last < ArrowEvery && q.Along >= last) continue;
                    last = q.Along;
                    At(_arrows, arrow++, "order_arrow_a", q, 0.3f);
                }
            }
            for (int i = flag; i < _flags.Count; i++) _flags[i].SetVisibilityExcludeParents(false);
            for (int i = arrow; i < _arrows.Count; i++) _arrows[i].SetVisibilityExcludeParents(false);
            Open();
            Fill(_parts.Count == 0 ? null : string.Join("\n", _parts.Select(p => (_parts.Count > 1 ? p.F.FormationIndex.GetName() + ": " : "") + Says(p))), _parts.Count);
        }

        /// <summary>Green to amber by how much of the field a shooting place adds, blue on another floor, grey for whoever waits; white elsewhere.</summary>
        private static uint Colour(ShapedPlace q)
        {
            if (q.Waits) return 0xFF808080;
            if (q.View <= 0) return 0xFFFFFFFF;
            double v = Math.Min(1, q.View / 0.25);
            return 0xFF000000 | (uint)(230 - 150 * v) << 16 | (uint)(150 + 90 * v) << 8 | 60;
        }

        private GameEntity At(List<GameEntity> have, int i, string mesh, ShapedPlace q, float up)
        {
            if (i == have.Count)
            {
                GameEntity n = GameEntity.CreateEmpty(Mission.Scene, true, true, true);
                n.EntityFlags |= EntityFlags.NotAffectedBySeason;   // as the game does with its own order flags
                n.AddComponent(MetaMesh.GetCopy(mesh, true, false));
                have.Add(n);
            }
            Mat3 turn = Mat3.Identity;
            turn.RotateAboutUp(new Vec2((float)q.Fx, (float)q.Fy).RotationInRadians);
            var frame = new MatrixFrame(turn, new Vec3((float)q.X, (float)q.Y, (float)q.Z + up));
            have[i].SetFrame(ref frame, true);
            have[i].SetVisibilityExcludeParents(true);
            return have[i];
        }

        private void Open()
        {
            if (_layer != null) return;
            _vm = new BattleMarksVM();
            _layer = new GauntletLayer("BannerlordAgentsShaped", 11);
            _movie = _layer.LoadMovie("BattleMarks", _vm);
            MissionScreen.AddLayer(_layer);
        }

        private void Fill(string text, int lines)
        {
            if (text == null) { _vm.Spots.Clear(); return; }
            if (_vm.Spots.Count == 0) _vm.Spots.Add(new BattleMarkVM());
            BattleMarkVM b = _vm.Spots[0];
            float s = _layer.UIContext.InverseScale;
            b.Title = ShapedMenu.Shape == Shape.ShieldWall ? "Shield wall" : "Line";
            b.Body = text;
            b.Width = 460f;
            b.Height = 40f + 21f * Math.Max(1, lines);
            b.Shade = 0.6f;
            b.X = Screen.RealScreenResolutionWidth * s / 2f - b.Width / 2f;
            b.Y = Screen.RealScreenResolutionHeight * s * 0.62f;
        }

        // ---------------------------------------------------------------- it goes away

        private void Drop()
        {
            _drawing = false;
            _line.Clear();
            _parts = null;
            Close();
        }

        /// <summary>The flags and the text are taken away. Never throws.</summary>
        internal void Close()
        {
            foreach (GameEntity e in _flags.Concat(_arrows)) try { e.SetVisibilityExcludeParents(false); } catch (Exception x) { Diag.Swallowed("hiding a flag", x); }
            GauntletLayer layer = _layer;
            _layer = null;
            if (layer == null) return;
            try
            {
                MissionScreen?.RemoveLayer(layer);
                layer.ReleaseMovie(_movie);
                _vm.OnFinalize();
            }
            catch (Exception x) { Diag.Swallowed("taking the line's text away", x); }
        }

        public override void OnMissionScreenTick(float dt)
        {
            base.OnMissionScreenTick(dt);
            if (!_drawing && !_dropped) return;
            // the button is up, or the page was left: whatever was begun is over
            bool down = Input.IsKeyDown(InputKey.LeftMouseButton) || Input.IsKeyDown(InputKey.ControllerRTrigger);
            if (_drawing && !ShapedMenu.Open) { Drop(); _dropped = down; }
            if (!down && !Input.IsKeyReleased(InputKey.LeftMouseButton) && !Input.IsKeyReleased(InputKey.ControllerRTrigger)) { if (_drawing) Drop(); _dropped = false; }
        }

        public override void OnMissionScreenFinalize()
        {
            Close();
            if (_now == this) _now = null;
            base.OnMissionScreenFinalize();
        }
    }
}
