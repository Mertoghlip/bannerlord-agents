using System;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.GauntletUI.BaseTypes;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.View.MissionViews;
using TaleWorlds.MountAndBlade.View.Screens;
using TaleWorlds.ScreenSystem;

namespace BannerlordAgents
{
    /// <summary>
    /// The game as my lieutenant's box in a battle sees it (LieutenantBattleBox): a layer above the battle's own ones that asks for the keyboard and never for the mouse. The game gives
    /// its keys to the one layer that has the focus; my character is told by the same switch the game's own chat box uses (IsChatOpen).
    /// </summary>
    internal sealed class LieutenantBattleScreen : ILieutenantBoxScreen
    {
        private const int Above = 4000, SettleFrames = 8;
        private GauntletLayer _layer, _lines;
        private GauntletMovieIdentifier _movie, _linesMovie;
        private ScreenBase _on, _linesOn;
        private MissionMainAgentController _me;
        private ScrollbarWidget _bar;
        private int _seek, _toEnd;

        private static MissionScreen Shown => ScreenManager.TopScreen as MissionScreen;

        public Mission Battle { get { MissionScreen ms = Shown; return ms == null || ms.IsPhotoModeEnabled || ms.SceneLayer == null || TaleWorlds.Engine.LoadingWindow.IsLoadingWindowActive ? null : Mission.Current; } }

        public bool EnterInBattle
        {
            get
            {
                MissionScreen ms = Shown;
                if (ms?.SceneLayer == null || ScreenManager.FocusedLayer != ms.SceneLayer) return false;
                InputContext keys = ms.SceneLayer.Input;
                return keys != null && (keys.IsKeyReleased(InputKey.Enter) || keys.IsKeyReleased(InputKey.NumpadEnter));
            }
        }

        /// <summary>While the box is open the one I was as it opened must stand: when I fall, my camera mod makes another soldier the main one in the same moment.</summary>
        public bool Standing { get { Agent me = Mission.Current?.MainAgent; return me != null && me.IsActive() && (_layer == null || _i == null || me == _i); } }
        private Agent _i;

        public void Show(LieutenantBattleVM box)
        {
            MissionScreen ms = Shown;
            _on = ms;
            _i = Mission.Current?.MainAgent;
            _bar = null;
            _seek = 10;
            _toEnd = SettleFrames;
            _layer = new GauntletLayer("BannerlordAgentsLieutenantInBattle", Above);
            _movie = _layer.LoadMovie("LieutenantBattleBox", box);
            _layer.Input.RegisterHotKeyCategory(HotKeyManager.GetCategory("GenericPanelGameKeyCategory"));
            _layer.IsFocusLayer = true;   // the keyboard only: no part of the mouse is asked for, so it goes on turning my view
            ms.AddLayer(_layer);
            ScreenManager.TrySetFocus(_layer);
            _me = Mission.Current?.GetMissionBehavior<MissionMainAgentController>();
        }

        public bool HasKeyboard => _layer != null && ScreenManager.FocusedLayer == _layer;
        public bool Esc => _layer != null && _layer.Input.IsHotKeyReleased("Exit");
        public bool Enter => _layer != null && _layer.Input.IsHotKeyReleased("Confirm");

        public void Still(bool on)
        {
            if (_me != null) _me.IsChatOpen = on;
            if (!on) _me = null;
        }

        /// <summary>From now on nobody tells the game that I have let go of "forward", and I would run on.</summary>
        public void LetGo()
        {
            Agent me = Mission.Current?.MainAgent;
            if (me == null || !me.IsActive() || !me.IsPlayerControlled) return;
            me.MovementInputVector = Vec2.Zero;
            me.MovementFlags &= Agent.MovementControlFlag.DefendMask;
        }

        public void Follow(bool grown)
        {
            if (grown) _toEnd = SettleFrames;
            if (_bar == null && _seek > 0) { _seek--; _bar = _layer.UIContext.Root.FindChild("InputScrollbar", true) as ScrollbarWidget; }
            if (_toEnd > 0) { _toEnd--; if (_bar != null) _bar.ValueFloat = _bar.MaxValue; }
        }

        public void Hide()
        {
            GauntletLayer layer = _layer;
            ScreenBase on = _on;
            GauntletMovieIdentifier movie = _movie;
            _layer = null;
            _i = null;
            _on = null;
            _movie = null;
            _bar = null;
            Away(layer, on, movie, true);
        }

        public void Say(LieutenantBattleSaidVM lines)
        {
            _linesOn = Shown;
            _lines = new GauntletLayer("BannerlordAgentsLieutenantSaid", Above - 10);
            _linesMovie = _lines.LoadMovie("LieutenantBattleLine", lines);
            _linesOn.AddLayer(_lines);
        }

        public bool SaidGone => _lines != null && ScreenManager.TopScreen != _linesOn;

        public void Unsay()
        {
            GauntletLayer layer = _lines;
            ScreenBase on = _linesOn;
            GauntletMovieIdentifier movie = _linesMovie;
            _lines = null;
            _linesOn = null;
            _linesMovie = null;
            Away(layer, on, movie, false);
        }

        private static void Away(GauntletLayer layer, ScreenBase on, GauntletMovieIdentifier movie, bool keyboard)
        {
            if (layer == null) return;
            if (keyboard) LieutenantBattleBox.Step("giving the keyboard back", () => { layer.IsFocusLayer = false; ScreenManager.TryLoseFocus(layer); });
            if (movie != null) LieutenantBattleBox.Step("letting its picture go", () => layer.ReleaseMovie(movie));
            LieutenantBattleBox.Step("taking its layer away", () => on?.RemoveLayer(layer));
        }

        /// <summary>The camera's, so a free camera counts as my eyes.</summary>
        public double[] View
        {
            get
            {
                MissionScreen ms = Shown;
                if (ms?.CombatCamera == null) return null;
                Vec3 at = ms.CombatCamera.Position, to = ms.CombatCamera.Direction;
                double l = Math.Sqrt(to.x * to.x + to.y * to.y);
                return l < 1e-3 ? null : new double[] { at.x, at.y, to.x / l, to.y / l };
            }
        }
    }
}
