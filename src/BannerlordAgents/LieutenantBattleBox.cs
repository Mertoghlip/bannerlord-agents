using System;
using BannerlordAgents.Battle;
using System.Collections.Generic;
using System.Diagnostics;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents
{
    /// <summary>What the box needs of the game: a battle to stand in, the keyboard, and me. The game's own is LieutenantBattleScreen; the checks bring one of their own.</summary>
    internal interface ILieutenantBoxScreen
    {
        /// <summary>The battle on the screen now; null when there is none, or a photo of it is being taken.</summary>
        Mission Battle { get; }
        /// <summary>Enter was let go in the battle itself, with no other window at the keyboard.</summary>
        bool EnterInBattle { get; }
        /// <summary>I stand on the field.</summary>
        bool Standing { get; }
        /// <summary>Shows the box and asks for the keyboard.</summary>
        void Show(LieutenantBattleVM box);
        /// <summary>By the game's own word the keyboard is the box's.</summary>
        bool HasKeyboard { get; }
        /// <summary>In the box: Esc, or Enter, was let go.</summary>
        bool Esc { get; }
        bool Enter { get; }
        /// <summary>My character no longer listens to the keys (true), or does again.</summary>
        void Still(bool on);
        /// <summary>The keys held as the box opens are let go; a shield that is up stays up.</summary>
        void LetGo();
        /// <summary>The box is taken away and the keyboard given back. Goes through all its steps, whatever fails.</summary>
        void Hide();
        /// <summary>Each frame while the box is open: the line of text stays in view while it grows.</summary>
        void Follow(bool grown);
        /// <summary>A line for the game's own chat at the lower left.</summary>
        void Say(string line, uint colour);
        /// <summary>From where I look and which way, on the map: x, y, and a direction of length 1; null when it isn't known.</summary>
        double[] View { get; }
    }

    /// <summary>
    /// The box in which I talk to my lieutenant in a battle (Dec 25; the entries battle-lieutenant.while-i-write and pace-goes-back). Enter opens it at the left upper edge of the screen:
    /// the last lines of our talk, and a line to type in. While it is open the battle runs at a part of its speed (BattlePace) and the keys are the box's alone (LieutenantBattleKeys);
    /// the mouse still turns my view. Enter sends and closes, Esc closes and keeps what I have typed. Only Enter opens it: while it is shut, what is said to me goes into the game's own chat.
    ///
    /// Everything it takes from me it gives back however it ends: Close goes through all its steps whatever goes wrong in one of them, and it is called when the battle or its screen is
    /// gone, when I fall, when another window takes the keyboard, when I have typed nothing for three minutes, and when anything in here fails. Its frame comes from the game itself, not
    /// from the battle (LieutenantWindow.Frame), and the keys are the box's only as long as that frame keeps coming (HasKeys).
    /// </summary>
    internal static class LieutenantBattleBox
    {
        /// <summary>The game as the box sees it. For the checks another can stand here.</summary>
        internal static ILieutenantBoxScreen Screen = new LieutenantBattleScreen();

        private static LieutenantBattleVM _vm;
        private static Mission _mission;
        private static bool _open, _openAsked, _stood;
        /// <summary>The box was shut since the last frame: the very key that shut it may still be seen as let go, by the battle or by the game's chat box, and means nothing to either.</summary>
        private static bool _justShut;
        private static string _draft = "", _typed = "";
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        /// <summary>The clock on the wall (s). For the checks another can stand here.</summary>
        internal static Func<double> Now = () => Clock.Elapsed.TotalSeconds;
        private static double _typedAt, _frameAt = double.NegativeInfinity;
        private static int _seen = -1;

        /// <summary>After so long without a letter typed the box closes itself (s, by the clock on the wall); what is typed is kept.</summary>
        internal const double LeftAlone = 180;
        /// <summary>The keys are the box's only while its frames come: so long after the last one they are everybody's again (s).</summary>
        internal const double Alive = 1;
        /// <summary>So long a line must have stood in the open box to count as read (s; battle-lieutenant.read-after).</summary>
        internal const double ReadAfter = 1;
        /// <summary>So many failures in one battle end its talk; until then only the box is shut.</summary>
        internal const int MostFaults = 3;
        private static int _faults;
        /// <summary>A battle's talk begins.</summary>
        internal static void Fresh() => _faults = 0;

        internal static bool IsOpen => _open;
        /// <summary>The keyboard is the box's: it is open, its frames keep coming, and the game says so too.</summary>
        internal static bool HasKeys => _open && Now() - _frameAt < Alive && Screen.HasKeyboard;

        /// <summary>The box's data while it is open: what I type is its InputText.</summary>
        internal static LieutenantBattleVM Data => _vm;

        /// <summary>What is typed and not sent; taken away with take.</summary>
        internal static string Draft(bool take)
        {
            string d = _open ? _vm?.InputText ?? "" : _draft;
            if (take) { _draft = ""; if (_vm != null) _vm.InputText = ""; }
            return d.Trim();
        }

        /// <summary>
        /// Enter in a battle, asked before the game's chat box looks at it: true when it is my lieutenant's, and the chat box stays as it is. The game's chat box keeps T.
        /// </summary>
        internal static bool TakesEnter(bool chatOpen)
        {
            if (_open || (_justShut && !chatOpen)) return true;
            if (chatOpen || !LieutenantBattle.Talks || Screen.Battle == null || !Screen.EnterInBattle) return false;
            _openAsked = true;
            return true;
        }

        internal static double[] View() => Screen.View;

        /// <summary>The battle's own frame: the keys I held as the box opened are let go now, when my character may be touched.</summary>
        internal static void InBattle()
        {
            if (!_letGo) return;
            _letGo = false;
            if (_open) Step("letting go of the keys I held", () => Screen.LetGo());   // I may run on a little: no reason to end anything
        }
        private static bool _letGo;

        /// <summary>Every frame of the game, in a battle or not. Nothing in here costs anything while no battle talks.</summary>
        internal static void Frame()
        {
            try
            {
                _frameAt = Now();
                _justShut = false;
                BattleStopLines.Look();
                LieutenantBattle.Look();
                if (!LieutenantBattle.Talks)
                {
                    _openAsked = false;
                    if (_open) Close();
                }
                else
                {
                    if (_open) Write();
                    else if (_openAsked || (Screen.Battle != null && Screen.EnterInBattle)) Open();   // its keys are looked at from the next frame on
                    _openAsked = false;
                    if (!_open && LieutenantBattle.HasNews && Screen.Battle != null) Tell(LieutenantBattle.TakeShown());
                }
            }
            catch (Exception e)
            {
                Diag.Error("the lieutenant's box in the battle", e);
                Close();
                if (++_faults >= MostFaults) LieutenantBattle.Broke("the box failed " + _faults + " times");
            }
            finally { BattlePace.Guard(); }
        }

        private static void Open()
        {
            Mission battle = Screen.Battle;
            if (battle == null) return;
            _mission = battle;
            _stood = Screen.Standing;
            _vm = new LieutenantBattleVM { InputText = _draft };
            Put();
            _seen = LieutenantBattle.Turn;
            _typed = _draft;
            _typedAt = Now();
            _open = true;   // before anything is taken: whatever fails from here on, Close gives it back
            Screen.Show(_vm);
            if (!Screen.HasKeyboard) { Close(); return; }   // a window above it keeps the keyboard
            Screen.Still(true);
            _letGo = true;
            BattlePace.On(_mission, LieutenantBattle.Pace);
            Diag.Count("lieutenant:box in a battle opened");
        }

        /// <summary>The last lines of the talk into the box. Those that didn't fit, or stood there too shortly to be read, still go into the chat once it is shut.</summary>
        private static void Put()
        {
            List<LieutenantBattleTalk.Line> now = LieutenantBattle.Recent;
            _vm.Show(now);
            foreach (LieutenantBattleTalk.Line l in now) l.Drawn = l.Drawn ?? Now();
        }

        /// <summary>One frame of the open box.</summary>
        private static void Write()
        {
            // the battle is gone, or I have fallen; or another window has the keyboard, and neither Enter nor Esc would reach the box any more
            if (Screen.Battle != _mission || (_stood && !Screen.Standing) || !Screen.HasKeyboard) { Close(); return; }
            Screen.Still(true);
            string text = _vm.InputText ?? "";
            bool typed = text != _typed;
            Screen.Follow(typed && text.Length > _typed.Length);
            if (typed)
            {
                _typed = text;
                _typedAt = Now();
                BattlePace.On(_mission, LieutenantBattle.Pace);
            }
            else if (Now() - _typedAt > LeftAlone) { Close(); return; }
            if (LieutenantBattle.Turn != _seen) { _seen = LieutenantBattle.Turn; Put(); }
            if (LieutenantBattle.HasNews) LieutenantBattle.Read(Now());
            _vm.StatusText = LieutenantBattle.Status;
            if (Screen.Esc) { Close(); return; }
            if (!Screen.Enter) return;
            string words = text.Trim();
            _vm.InputText = "";
            Close();   // first the battle runs again and the keys are mine, then the words go
            if (words.Length > 0) LieutenantBattle.Says(words);
        }

        /// <summary>Shut, whatever state it is in: the pace first, then the keys, then what is seen. Never throws.</summary>
        internal static void Close()
        {
            if (!_open && _vm == null) return;
            _open = false;   // from here on the keys are everybody's (HasKeys)
            _justShut = true;
            BattlePace.Off();
            Step("giving the keys back", () => Screen.Still(false));
            if (_vm != null) _draft = _vm.InputText ?? "";
            Step("taking the box away", () => Screen.Hide());
            Step("the box's words", () => _vm?.OnFinalize());
            _vm = null;
            _mission = null;
        }

        internal static void Step(string what, Action act)
        {
            try { act(); }
            catch (Exception e) { try { Diag.Swallowed("the lieutenant's box in the battle, " + what, e); } catch { } }
        }

        // ---------------------------------------------------------------- what is said to me while it is shut

        /// <summary>
        /// Into the game's own chat at the lower left, a line each (Dec 26, my word: a black area of ours "takes up too much of the screen for just notifications"). Until a battle is on the
        /// screen they wait. Nothing that is said to me opens the box, and what stood in the open box isn't said again.
        /// </summary>
        internal static void Tell(List<LieutenantBattleTalk.Line> lines, bool whole = false)
        {
            foreach (LieutenantBattleTalk.Line l in lines) { LieutenantBattleTalk.Line line = l; Step("a line for the game's chat", () => Screen.Say(LieutenantBattleTalk.InChat(line, whole), LieutenantBattle.Colour(line.Kind))); }
        }

        /// <summary>Another game is loaded: nothing of the last one stays, what was typed neither.</summary>
        internal static void Reset()
        {
            Close();
            _openAsked = false;
            _draft = "";
        }
    }

    /// <summary>The box's data (LieutenantBattleBox.xml).</summary>
    internal sealed class LieutenantBattleVM : ViewModel
    {
        private MBBindingList<LieutenantLineVM> _lines = new MBBindingList<LieutenantLineVM>();
        private string _inputText = "", _statusText = "";

        [DataSourceProperty] public string HintText => LieutenantBattle.Hint;

        [DataSourceProperty]
        public MBBindingList<LieutenantLineVM> Lines
        {
            get => _lines;
            set { if (value != _lines) { _lines = value; OnPropertyChangedWithValue(value, "Lines"); } }
        }

        [DataSourceProperty]
        public string InputText
        {
            get => _inputText;
            set { if (value != _inputText) { _inputText = value ?? ""; OnPropertyChangedWithValue(_inputText, "InputText"); } }
        }

        [DataSourceProperty]
        public string StatusText
        {
            get => _statusText;
            set { if (value != _statusText) { _statusText = value ?? ""; OnPropertyChangedWithValue(_statusText, "StatusText"); } }
        }

        public void Show(IEnumerable<LieutenantBattleTalk.Line> lines) => Fill(_lines, lines);

        /// <summary>The marks "less than" and "greater than" would be read as orders to the text's look.</summary>
        internal static void Fill(MBBindingList<LieutenantLineVM> list, IEnumerable<LieutenantBattleTalk.Line> lines)
        {
            list.Clear();
            foreach (LieutenantBattleTalk.Line l in lines) list.Add(new LieutenantLineVM(l.Text.Replace('<', '(').Replace('>', ')'), Color.FromUint(LieutenantBattle.Colour(l.Kind))));
        }
    }

}
