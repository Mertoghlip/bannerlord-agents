using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.Engine;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.View.MissionViews;
using TaleWorlds.MountAndBlade.View.Screens;

namespace BannerlordAgents.Battle
{
    /// <summary>One thing with a place on the screen: a spot's board, a refused place's line, or a dot of a sight line.</summary>
    internal sealed class BattleMarkVM : ViewModel
    {
        private float _x = Away, _y = Away, _size = 6f, _height = 30f, _width = 300f, _shade = 0.45f;
        private string _title = "", _body = "", _color = "#FFFFFFFF";
        internal const float Away = -10000f;

        // a change smaller than half a point isn't worth the layout it costs
        private bool Put(ref float field, float value, string name, float least = 0.5f)
        {
            if (Math.Abs(field - value) < least) return false;
            field = value;
            OnPropertyChangedWithValue(value, name);
            return true;
        }

        [DataSourceProperty] public float X { get => _x; set => Put(ref _x, value, "X"); }
        [DataSourceProperty] public float Y { get => _y; set => Put(ref _y, value, "Y"); }
        [DataSourceProperty] public float Size { get => _size; set => Put(ref _size, value, "Size"); }
        [DataSourceProperty] public float Height { get => _height; set => Put(ref _height, value, "Height"); }
        [DataSourceProperty] public float Width { get => _width; set => Put(ref _width, value, "Width"); }
        [DataSourceProperty] public float Shade { get => _shade; set => Put(ref _shade, value, "Shade", 0.01f); }
        [DataSourceProperty] public string Title { get => _title; set { if (_title != value) { _title = value; OnPropertyChangedWithValue(value, "Title"); } } }
        [DataSourceProperty] public string Body { get => _body; set { if (_body != value) { _body = value; OnPropertyChangedWithValue(value, "Body"); } } }
        [DataSourceProperty] public string Color { get => _color; set { if (_color != value) { _color = value; OnPropertyChangedWithValue(value, "Color"); } } }

        internal void Leave() { X = Away; Y = Away; }
    }

    internal sealed class BattleMarksVM : ViewModel
    {
        [DataSourceProperty] public MBBindingList<BattleMarkVM> Dots { get; } = new MBBindingList<BattleMarkVM>();
        [DataSourceProperty] public MBBindingList<BattleMarkVM> Refused { get; } = new MBBindingList<BattleMarkVM>();
        [DataSourceProperty] public MBBindingList<BattleMarkVM> Spots { get; } = new MBBindingList<BattleMarkVM>();
    }

    /// <summary>
    /// Draws what is marked (BattleMarkBook) over the field: flags with the game's own meshes, made and hidden the way it does it while I draw out a line for my men (OrderTroopPlacer,
    /// OrderFlag); boards and dots in a layer like that of its formation markers (MissionGauntletFormationMarker). It only shows: nothing here touches a formation, and with nothing
    /// marked there is no layer and no work.
    /// </summary>
    internal sealed class BattleMarksView : MissionView
    {
        private const int DotsALine = 12, ErrorsMost = 3;
        private const string Free = "#8CF078FF", Cut = "#FF5A46FF";

        private readonly BattleMarkBook _book;
        private readonly List<GameEntity> _small = new List<GameEntity>(), _big = new List<GameEntity>();
        private GauntletLayer _layer;
        private GauntletMovieIdentifier _movie;
        private BattleMarksVM _vm;
        private int _version, _errors;
        private bool _off;
        /// <summary>I am taking a photo: like the game's own markers, ours stay out of it.</summary>
        internal bool Photo { get; private set; }
        /// <summary>What a picture costs, for the log.</summary>
        private readonly System.Diagnostics.Stopwatch _time = new System.Diagnostics.Stopwatch();
        private double _ms, _worst;
        private int _pictures;

        private BattleMarksView(BattleMarkBook book) { _book = book; }

        /// <summary>Null when the battle has no screen of the usual kind.</summary>
        internal static BattleMarksView Attach(Mission mission, BattleMarkBook book)
        {
            if (!(MissionState.Current?.Handler is MissionScreen screen)) return null;
            var view = new BattleMarksView(book);
            mission.AddMissionBehavior(view);
            screen.RegisterView(view);
            return view;
        }

        /// <summary>The point of the ground I look at, or the one under the mouse when it shows; false when there is none.</summary>
        internal bool Point(out Vec3 at)
        {
            at = Vec3.Invalid;
            return MissionScreen?.SceneView != null && MissionScreen.GetProjectedMousePositionOnGround(out at, out _, BodyFlags.BodyOwnerFlora, true) && at.IsValid;
        }

        /// <summary>Where I look from and which way, on the map: for a note.</summary>
        internal double[] Camera()
        {
            Camera c = MissionScreen?.CombatCamera;
            if (c == null) return null;
            Vec3 p = c.Position, d = c.Direction;
            return new double[] { p.x, p.y, p.z, d.x, d.y, d.z }.Select(v => Math.Round(v, 2)).ToArray();
        }

        public override void OnMissionScreenTick(float dt)
        {
            base.OnMissionScreenTick(dt);
            if (_off || Photo) return;
            try
            {
                if (_version != _book.Version) { _version = _book.Version; Rebuild(); }
                if (_layer == null) return;
                _time.Restart();
                Place();
                double ms = _time.Elapsed.TotalMilliseconds;
                _ms += ms; _worst = Math.Max(_worst, ms); _pictures++;
            }
            catch (Exception e)
            {
                Diag.Swallowed("the marks on the field", e);
                if (++_errors < ErrorsMost) return;
                _off = true;
                Gone();
            }
        }

        public override void OnPhotoModeActivated()
        {
            base.OnPhotoModeActivated();
            Photo = true;
            Try(() => { if (_layer != null) _layer.UIContext.ContextAlpha = 0f; });
            foreach (GameEntity e in _small.Concat(_big)) Try(() => e.SetVisibilityExcludeParents(false));
        }

        public override void OnPhotoModeDeactivated()
        {
            base.OnPhotoModeDeactivated();
            Photo = false;
            Try(() => { if (_layer != null) _layer.UIContext.ContextAlpha = 1f; });
            _version = -1;   // the flags stand up again with the next picture
        }

        public override void OnMissionScreenFinalize() { Gone(); base.OnMissionScreenFinalize(); }

        /// <summary>All marks go, whatever state they are in. Never throws.</summary>
        internal void Gone()
        {
            Try(Close);
            foreach (GameEntity e in _small.Concat(_big)) Try(() => e.SetVisibilityExcludeParents(false));
        }

        private static void Try(Action a) { try { a(); } catch (Exception e) { Diag.Swallowed("taking the marks away", e); } }

        // ---------------------------------------------------------------- what stands on the field

        private void Rebuild()
        {
            List<MyMark> spots = _book.Shown.Where(m => m.Spot).ToList(), refused = _book.Shown.Where(m => !m.Spot).ToList();
            List<double[]> flags = _book.Flags();
            Flags(_small, "order_flag_small", flags, null);
            // the arrow the game shows for a facing, not its order flag: a spot must not look like an order given
            Flags(_big, "order_arrow_a", spots.Select(m => m.At).ToList(), spots.Select(m => m.Face).ToList());
            if (_book.Shown.Count == 0) { Close(); return; }
            Open();
            Fill(_vm.Spots, spots.Count);
            Fill(_vm.Refused, refused.Count);
            for (int i = 0; i < spots.Count; i++)
            {
                _vm.Spots[i].Title = spots[i].Name;
                Board(_vm.Spots[i], spots[i], false);
            }
            for (int i = 0; i < refused.Count; i++) _vm.Refused[i].Title = "x  " + refused[i].No;
        }

        /// <summary>All the numbers stand at the spot I look at, and one line at each other, so that the boards don't cover one another.</summary>
        private static void Board(BattleMarkVM vm, MyMark m, bool whole)
        {
            vm.Body = whole ? string.Join("\n", m.Lines) : m.Short;
            vm.Height = 38f + 19f * (whole ? m.Lines.Count : 1);
            vm.Width = whole ? 300f : 210f;
            vm.Shade = whole ? 0.7f : 0.35f;
        }

        private void Flags(List<GameEntity> have, string mesh, List<double[]> at, List<double[]> face)
        {
            while (have.Count < at.Count)
            {
                GameEntity e = GameEntity.CreateEmpty(Mission.Scene, true, true, true);
                e.EntityFlags |= EntityFlags.NotAffectedBySeason;   // as the game does with its own order flags
                e.AddComponent(MetaMesh.GetCopy(mesh, true, false));
                e.SetVisibilityExcludeParents(false);
                have.Add(e);
            }
            for (int i = 0; i < have.Count; i++)
            {
                if (i < at.Count)
                {
                    Mat3 turn = Mat3.Identity;
                    if (face != null && face[i] != null) turn.RotateAboutUp(new Vec2((float)face[i][0], (float)face[i][1]).RotationInRadians);
                    var frame = new MatrixFrame(turn, V(at[i], face == null ? 0f : 0.3f));
                    have[i].SetFrame(ref frame, true);
                }
                have[i].SetVisibilityExcludeParents(i < at.Count);
            }
        }

        private static void Fill(MBBindingList<BattleMarkVM> l, int n)
        {
            while (l.Count < n) l.Add(new BattleMarkVM());
            while (l.Count > n) l.RemoveAt(l.Count - 1);
        }

        private void Open()
        {
            if (_layer != null) return;
            _vm = new BattleMarksVM();
            _layer = new GauntletLayer("BannerlordAgentsMarks", 10);
            _movie = _layer.LoadMovie("BattleMarks", _vm);
            MissionScreen.AddLayer(_layer);
            _ms = _worst = 0; _pictures = 0;
        }

        private void Close()
        {
            if (_layer == null) return;
            GauntletLayer layer = _layer;
            _layer = null;
            _book.Chosen = null;
            try
            {
                MissionScreen?.RemoveLayer(layer);
                layer.ReleaseMovie(_movie);
            }
            finally
            {
                _vm.OnFinalize();
                if (_pictures > 0) Log.Line("the marks on the field took " + (_ms / _pictures).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " ms a picture, " + _worst.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " at most, over " + _pictures + " pictures");
            }
        }

        // ---------------------------------------------------------------- each picture

        private static Vec3 V(double[] p, float up = 0f) => new Vec3((float)p[0], (float)p[1], (float)p[2] + up);

        /// <summary>Where a point of the field lies on the screen, in the layer's own measure; false when it is behind me.</summary>
        private bool On(Vec3 at, out float x, out float y)
        {
            x = y = 0f;
            float w = 0f;
            MBWindowManager.WorldToScreen(MissionScreen.CombatCamera, at, ref x, ref y, ref w);
            if (float.IsNaN(x) || float.IsNaN(y) || float.IsNaN(w) || float.IsInfinity(x) || float.IsInfinity(y) || w < 0f) return false;
            float s = _layer.UIContext.InverseScale;
            x *= s; y *= s;
            return Math.Abs(x) < 20000f && Math.Abs(y) < 20000f;
        }

        private void Place()
        {
            float s = _layer.UIContext.InverseScale, midX = Screen.RealScreenResolutionWidth * s / 2f, midY = Screen.RealScreenResolutionHeight * s / 2f, best = float.MaxValue;
            MyMark chosen = null;
            int spot = 0, no = 0;
            foreach (MyMark m in _book.Shown)
            {
                BattleMarkVM vm = m.Spot ? _vm.Spots[spot++] : _vm.Refused[no++];
                if (!On(V(m.At, m.Spot ? 3f : 1f), out float x, out float y)) { vm.Leave(); continue; }
                vm.X = x - (m.Spot ? vm.Width / 2 : 120f);
                vm.Y = y - (m.Spot ? vm.Height : 24f);
                float far = (x - midX) * (x - midX) + (y - midY) * (y - midY);
                if (m.Spot && far < best) { best = far; chosen = m; }
            }
            _book.Chosen = chosen;
            spot = 0;
            foreach (MyMark m in _book.Shown) if (m.Spot) Board(_vm.Spots[spot++], m, m == chosen);
            int dot = 0;
            if (chosen != null && ReferenceEquals(_book.SightsOf, chosen))
                foreach (MySight l in _book.Sights)
                {
                    Vec3 a = V(l.From), b = V(l.Cut ?? l.To), step = (b - a) * (1f / DotsALine);
                    string color = l.Cut == null ? Free : Cut;
                    for (int i = 1; i <= DotsALine; i++) Dot(ref dot, a + step * i, color, i == DotsALine ? l.Cut == null ? 7f : 12f : 4f);
                }
            for (int i = dot; i < _vm.Dots.Count; i++) _vm.Dots[i].Leave();
        }

        private void Dot(ref int n, Vec3 at, string color, float size)
        {
            if (!On(at, out float x, out float y)) return;
            if (n == _vm.Dots.Count) _vm.Dots.Add(new BattleMarkVM());
            BattleMarkVM d = _vm.Dots[n++];
            d.Color = color; d.Size = size;
            d.X = x - size / 2; d.Y = y - size / 2;
        }
    }
}
