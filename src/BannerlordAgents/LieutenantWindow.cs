using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.GauntletUI.BaseTypes;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.ScreenSystem;

namespace BannerlordAgents
{
    /// <summary>
    /// The lieutenant's window (0.10.1, Oct 23: a button works as a shortcut (say Enter) to go into the lieutenant
    /// pop-up automatically and chat with it through that pop-up rather than through the game's own log; it is easier to approve,
    /// disapprove, or comment on its proposals as well (there could be buttons for each)). On the campaign map, Enter opens it
    /// instead of the game's chat box, which keeps T (ChatHook, since 0.10.2). It holds the conversation (everything since the
    /// load, newest at the bottom; since 0.10.3 it scrolls: I should be able to scroll up and down to see the full answers
    /// of my lieutenant and the chat's history), the lieutenant's proposal waiting with Approve and Decline (its list scrolls too),
    /// a line to type in (Enter sends), Close (Esc), and a button that sends grain of mine by my own hand (Dec 30, GrainHand). The
    /// game stands still while it is open, and the clock cannot be started from the map meanwhile; it runs again as it ran when the
    /// window closes. While a front is in my lieutenant's hands its line stands above the conversation (Dec 30, FrontTalk): a click shows its card in the
    /// conversation's place, with the button to take it back. Its look is the game's own text pop-up's (LieutenantWindow.xml). Game's thread (the UI's), every frame.
    /// </summary>
    internal static class LieutenantWindow
    {
        private static GauntletLayer _layer;
        private static GauntletMovieIdentifier _movie;
        private static ScreenBase _screen;
        private static LieutenantVM _vm;
        private static CampaignTimeControlMode? _clockBefore;
        private static bool _openAsked, _closeAsked, _grainAsked, _paused;
        // the conversation's scrollbar (found once the window is up) and the frames left to hold it at the newest line
        private static ScrollbarWidget _scrollbar;
        private static int _seek, _toEnd;
        // the words' own scrollbar (0.16: the box grows to eight lines, then scrolls) and the frames left to hold it at their end while they grow
        private static ScrollbarWidget _inputBar;
        private static int _inputSeek, _inputToEnd, _inputLength;
        // a new line's height is known a frame or two after it is added, so the view is held at the end a few frames
        private const int SettleFrames = 8;

        // the conversation as it is shown, kept while the window is closed (this load only)
        private static readonly List<KeyValuePair<string, uint>> Lines = new List<KeyValuePair<string, uint>>();
        private const int MaxLines = 200;

        /// <summary>
        /// What the player had typed and not sent, kept while the window is closed (0.13.19, Nov 1: what I have written into the prompt
        /// menu should not be wiped when I close the lieutenant screen; sometimes I look at the map to name settlements as I write my prompts).
        /// Back in the box when it opens again; gone once sent.
        /// </summary>
        private static string _draft = "";

        public static bool IsOpen => _layer != null;

        /// <summary>What was typed in a battle's box and not sent when the battle ended (Dec 25): it waits in this window, under what already waits in it.</summary>
        internal static void KeepDraft(string words)
        {
            if (string.IsNullOrWhiteSpace(words)) return;
            _fromBattle = words.Trim();
            if (IsOpen) _vm.InputText = Joined(_vm.InputText, words); else _draft = Joined(_draft, words);
        }
        /// <summary>What a battle left in the draft: another game that is loaded has nothing of that battle.</summary>
        private static string _fromBattle;
        private static string Joined(string a, string b) => string.IsNullOrWhiteSpace(a) ? b.Trim() : a.TrimEnd() + " " + b.Trim();

        /// <summary>Enter was pressed on the campaign map (from the game's chat box's look at its keys, mid-frame): the window opens next frame.</summary>
        public static void AskOpen() => _openAsked = true;

        /// <summary>Close was clicked (inside the window's own event): it closes next frame, outside the window's handling.</summary>
        public static void AskClose() => _closeAsked = true;

        /// <summary>Send grain was clicked: the window closes in the same way, and in the same frame the first question comes, which holds the game still in the window's place.</summary>
        public static void AskGrain()
        {
            if (IsOpen) _closeAsked = _grainAsked = true; else GrainHand.Open();
        }

        public static void Reset()
        {
            if (IsOpen) Close();
            Lines.Clear();
            _openAsked = _grainAsked = false;
            if (_fromBattle != null && _draft.TrimEnd().EndsWith(_fromBattle, StringComparison.Ordinal)) _draft = _draft.TrimEnd().Substring(0, _draft.TrimEnd().Length - _fromBattle.Length).TrimEnd();
            _fromBattle = null;
        }

        /// <summary>
        /// A line of the conversation: into the window (open or not); when it is closed, into the game's message log too. With the
        /// window open, the view follows to the new line when it was at the end or the line is the player's (mine); a player
        /// scrolled back to read stays where they are.
        /// </summary>
        public static void Add(string text, uint argb, bool alsoLog, bool mine = false)
        {
            Lines.Add(new KeyValuePair<string, uint>(text, argb));
            if (Lines.Count > MaxLines) Lines.RemoveRange(0, Lines.Count - MaxLines);
            if (IsOpen)
            {
                if (mine || AtEnd()) _toEnd = SettleFrames;
                _vm.Append(text, argb, MaxLines);
            }
            else if (alsoLog)
            {
                try { InformationManager.DisplayMessage(new InformationMessage(text, Color.FromUint(argb))); }
                catch (Exception e) { Diag.Swallowed("a lieutenant's line in the message log", e); }
            }
        }

        /// <summary>The window's view of the lieutenant's waiting proposal and whether it is thinking, after any change.</summary>
        public static void Refresh()
        {
            if (IsOpen) _vm.Refresh();
        }

        /// <summary>Every frame (SubModule.OnApplicationTick): opens on request, closes when the map is gone, and Enter and Esc.</summary>
        public static void Frame()
        {
            BattleFrame();
            try
            {
                // the lieutenant's after-load work, on the map once its agent is set up (0.16: its talks in other saves, the words left for this load; a flag's check otherwise)
                if (Lieutenant.AfterLoadWaiting && OnMap()) Lieutenant.AfterLoad();
                // Dec 30: the front in its hands: is it time to look, what I did with its lords myself (with no such front, a few checks)
                if (OnMap()) FrontTalk.Frame();
                // an intervention by hand left for this load (0.17.4): its orders, a second after the first frame on the map
                if (Intervention.Waiting && OnMap()) Intervention.AfterLoad();
                if (_openAsked)
                {
                    _openAsked = false;
                    if (!IsOpen && OnMap() && Lieutenant.Active) Open();
                }
                if (!IsOpen) { _closeAsked = _grainAsked = false; return; }
                // every frame while open: nothing that allocates
                if (_closeAsked || !OnMap() || ScreenManager.TopScreen != _screen)
                {
                    bool grain = _grainAsked;
                    _closeAsked = _grainAsked = false;
                    Close();
                    if (grain && OnMap()) GrainHand.Open();
                    return;
                }
                if (_scrollbar == null && _seek > 0) { _seek--; _scrollbar = FindScrollbar(); }
                if (_toEnd > 0) { _toEnd--; if (_scrollbar != null) _scrollbar.ValueFloat = _scrollbar.MaxValue; }
                // the words typed: while they grow, the box keeps their end in view (no allocation: their length only)
                if (_inputBar == null && _inputSeek > 0) { _inputSeek--; _inputBar = FindBar("InputScrollbar"); }
                int typed = _vm.InputText?.Length ?? 0;
                if (typed > _inputLength) _inputToEnd = SettleFrames;
                _inputLength = typed;
                if (_inputToEnd > 0) { _inputToEnd--; if (_inputBar != null) _inputBar.ValueFloat = _inputBar.MaxValue; }
                if (_layer.Input.IsHotKeyReleased("Exit")) Close();
                else if (_layer.Input.IsHotKeyReleased("Confirm")) _vm.ExecuteSend();
            }
            catch (Exception e) { Diag.Error("the lieutenant's window", e); }
        }

        /// <summary>The same in a battle (Dec 25, LieutenantBattleBox), behind a door of its own: a class that can't be loaded there is told once and is no trouble here.</summary>
        private static void BattleFrame()
        {
            if (_battleOff) return;
            try { BattleBox(); }
            catch (Exception e) { _battleOff = true; Diag.Error("the lieutenant's box in battles: off until the game is started again", e); }
        }
        private static bool _battleOff;
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void BattleBox() => LieutenantBattleBox.Frame();

        /// <summary>For a check, which has no screens: whether the map counts as up (null: the game's own screens say it).</summary>
        internal static Func<bool> MapUp;
        internal static bool OnMap() => MapUp != null ? MapUp() : Campaign.Current != null && TaleWorlds.MountAndBlade.Mission.Current == null && ScreenManager.TopScreen?.GetType().Name == "MapScreen";

        /// <summary>The conversation's view is at its newest line (or all of it fits, the scrollbar hidden).</summary>
        private static bool AtEnd() => _scrollbar == null || !_scrollbar.IsVisible || _scrollbar.ValueFloat >= _scrollbar.MaxValue - 4f;

        private static ScrollbarWidget FindScrollbar()
        {
            try { return _layer.UIContext.Root.FindChild("LinesScrollbar", true) as ScrollbarWidget; }
            catch (Exception e) { Diag.Swallowed("the lieutenant's window's scrollbar", e); _seek = 0; return null; }
        }

        private static ScrollbarWidget FindBar(string id)
        {
            try { return _layer.UIContext.Root.FindChild(id, true) as ScrollbarWidget; }
            catch (Exception e) { Diag.Swallowed("the lieutenant's window's " + id, e); _inputSeek = 0; return null; }
        }

        private static void Open()
        {
            _vm = new LieutenantVM();
            _vm.Show(Lines);
            _vm.InputText = _draft;
            _screen = ScreenManager.TopScreen;
            _layer = new GauntletLayer("BannerlordAgentsLieutenant", 4000);
            _movie = _layer.LoadMovie("LieutenantWindow", _vm);
            _layer.Input.RegisterHotKeyCategory(HotKeyManager.GetCategory("GenericPanelGameKeyCategory"));
            _layer.InputRestrictions.SetInputRestrictions();
            _layer.IsFocusLayer = true;
            _screen.AddLayer(_layer);
            ScreenManager.TrySetFocus(_layer);
            // opens at the newest line, and with the words kept from before at their end
            _seek = 10;
            _scrollbar = FindScrollbar();
            _toEnd = SettleFrames;
            _inputSeek = 10;
            _inputBar = FindBar("InputScrollbar");
            _inputLength = 0;
            _inputToEnd = SettleFrames;
            // the game stands still while the window is open (popups pause the game until closed; lieutenant_pause)
            _clockBefore = null;
            if (Settings.LieutenantPause)
            {
                Campaign c = Campaign.Current;
                _clockBefore = c.TimeControlMode != CampaignTimeControlMode.Stop ? c.TimeControlMode : (CampaignTimeControlMode?)null;
                c.TimeControlMode = CampaignTimeControlMode.Stop;
                c.SetTimeControlModeLock(true);
                _paused = true;
            }
            Diag.Count("lieutenant:window opened");
        }

        public static void Close()
        {
            // the words typed and not sent wait for the window's next opening
            if (_vm != null) _draft = _vm.InputText ?? "";
            try
            {
                _layer.InputRestrictions.ResetInputRestrictions();
                _layer.IsFocusLayer = false;
                ScreenManager.TryLoseFocus(_layer);
                _screen?.RemoveLayer(_layer);
                _layer.ReleaseMovie(_movie);
            }
            catch (Exception e) { Diag.Swallowed("closing the lieutenant's window", e); }
            _layer = null;
            _movie = null;
            _screen = null;
            _scrollbar = null;
            _seek = _toEnd = 0;
            _inputBar = null;
            _inputSeek = _inputToEnd = _inputLength = 0;
            _vm?.OnFinalize();
            _vm = null;
            try
            {
                Campaign c = Campaign.Current;
                if (c != null && _paused)
                {
                    c.SetTimeControlModeLock(false);
                    if (_clockBefore != null && c.TimeControlMode == CampaignTimeControlMode.Stop) c.TimeControlMode = _clockBefore.Value;
                }
            }
            catch (Exception e) { Diag.Swallowed("starting the clock after the lieutenant's window", e); }
            _clockBefore = null;
            _paused = false;
            FrontTalk.CloseCard();
        }
    }

    /// <summary>The window's data (LieutenantWindow.xml binds to these).</summary>
    internal sealed class LieutenantVM : ViewModel
    {
        private MBBindingList<LieutenantLineVM> _lines = new MBBindingList<LieutenantLineVM>();
        private string _inputText = "", _proposalText = "", _thinkingText = "";
        private bool _hasProposal, _isThinking, _hasFront, _frontCardShown;
        private string _frontText = "", _frontCardText = "", _takeBackText = "";

        [DataSourceProperty] public string TitleText => "Your lieutenant";
        [DataSourceProperty] public string SendText => "Send";
        [DataSourceProperty] public string CloseText => "Close";
        [DataSourceProperty] public string GrainText => "Send grain";
        [DataSourceProperty] public string ApproveText => "Approve";
        [DataSourceProperty] public string DeclineText => "Decline";
        [DataSourceProperty] public string HintText => "Type to your lieutenant, as much as you like, and press Enter. Scroll for earlier lines. Esc closes, and keeps what you have typed for when you open it again. The game is paused while this is open.";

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
        public bool HasProposal
        {
            get => _hasProposal;
            set { if (value != _hasProposal) { _hasProposal = value; OnPropertyChangedWithValue(value, "HasProposal"); } }
        }

        [DataSourceProperty]
        public string ProposalText
        {
            get => _proposalText;
            set { if (value != _proposalText) { _proposalText = value ?? ""; OnPropertyChangedWithValue(_proposalText, "ProposalText"); } }
        }

        [DataSourceProperty]
        public bool IsThinking
        {
            get => _isThinking;
            set { if (value != _isThinking) { _isThinking = value; OnPropertyChangedWithValue(value, "IsThinking"); } }
        }

        [DataSourceProperty]
        public string ThinkingText
        {
            get => _thinkingText;
            set { if (value != _thinkingText) { _thinkingText = value ?? ""; OnPropertyChangedWithValue(_thinkingText, "ThinkingText"); } }
        }

        // ---------- the front in my lieutenant's hands (Dec 30, lieutenant.task-seen) ----------

        [DataSourceProperty] public string FrontBackText => "Back to the talk";

        [DataSourceProperty]
        public bool HasFront
        {
            get => _hasFront;
            set { if (value != _hasFront) { _hasFront = value; OnPropertyChangedWithValue(value, "HasFront"); } }
        }

        /// <summary>The line of the running front; a click opens its card.</summary>
        [DataSourceProperty]
        public string FrontText
        {
            get => _frontText;
            set { if (value != _frontText) { _frontText = value ?? ""; OnPropertyChangedWithValue(_frontText, "FrontText"); } }
        }

        /// <summary>Its card stands in the conversation's place.</summary>
        [DataSourceProperty]
        public bool FrontCardShown
        {
            get => _frontCardShown;
            set { if (value != _frontCardShown) { _frontCardShown = value; OnPropertyChangedWithValue(value, "FrontCardShown"); } }
        }

        [DataSourceProperty]
        public string FrontCardText
        {
            get => _frontCardText;
            set { if (value != _frontCardText) { _frontCardText = value ?? ""; OnPropertyChangedWithValue(_frontCardText, "FrontCardText"); } }
        }

        /// <summary>The button on the card: after the first click it says so, and the card says above all else what happens to the lords.</summary>
        [DataSourceProperty]
        public string TakeBackText
        {
            get => _takeBackText;
            set { if (value != _takeBackText) { _takeBackText = value ?? ""; OnPropertyChangedWithValue(_takeBackText, "TakeBackText"); } }
        }

        public void ExecuteFront() { FrontTalk.Click(); Refresh(); }
        public void ExecuteTakeBack() { FrontTalk.ClickTakeBack(); Refresh(); }

        /// <summary>The whole conversation kept, when the window opens (newest at the bottom; the view scrolls).</summary>
        public void Show(List<KeyValuePair<string, uint>> lines)
        {
            var list = new MBBindingList<LieutenantLineVM>();
            foreach (KeyValuePair<string, uint> l in lines) list.Add(new LieutenantLineVM(l.Key, Color.FromUint(l.Value)));
            Lines = list;
            Refresh();
        }

        /// <summary>One new line while the window is open, the oldest let go past max.</summary>
        public void Append(string text, uint argb, int max)
        {
            _lines.Add(new LieutenantLineVM(text, Color.FromUint(argb)));
            while (_lines.Count > max) _lines.RemoveAt(0);
        }

        public void Refresh()
        {
            ProposalText = Lieutenant.ProposalWords();
            HasProposal = ProposalText.Length > 0;
            IsThinking = Lieutenant.Thinking;
            ThinkingText = IsThinking ? "Your lieutenant is thinking..." : "";
            string front = FrontTalk.Line();
            FrontText = front ?? "";
            HasFront = front != null;
            FrontCardText = FrontTalk.CardText();
            FrontCardShown = FrontTalk.CardOpen;
            TakeBackText = FrontTalk.Sure ? "Yes, take it back" : "Take it back";
        }

        public void ExecuteSend()
        {
            string text = (InputText ?? "").Trim();
            if (text.Length == 0) return;
            InputText = "";
            Lieutenant.OnPlayerSays(text);
        }

        public void ExecuteApprove() => Lieutenant.Approve();
        public void ExecuteDecline() => Lieutenant.Decline();
        public void ExecuteClose() => LieutenantWindow.AskClose();
        /// <summary>I send grain of mine by my own hand.</summary>
        public void ExecuteGrain() => LieutenantWindow.AskGrain();
    }

    internal sealed class LieutenantLineVM : ViewModel
    {
        private readonly string _text;
        private readonly Color _color;

        public LieutenantLineVM(string text, Color color)
        {
            _text = text;
            _color = color;
        }

        [DataSourceProperty] public string Text => _text;
        [DataSourceProperty] public Color Color => _color;
    }
}
