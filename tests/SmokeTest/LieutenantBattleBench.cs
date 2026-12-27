using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BannerlordAgents;
using Newtonsoft.Json.Linq;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>Dec 25: what the box takes from me in a battle and gives back, on the game's own types: the battle's speed and the keys. In a domain of its own, as SiegeDoorTests.</summary>
        private static void LieutenantBattleGameChecks()
        {
            AppDomain own = AppDomain.CreateDomain("my lieutenant's box in a battle", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (LieutenantBattleBench)own.CreateInstanceAndUnwrap(typeof(LieutenantBattleBench).Assembly.FullName, typeof(LieutenantBattleBench).FullName);
                foreach (string line in bench.Run()) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    internal sealed class LieutenantBattleBench : MarshalByRefObject
    {
        public string[] Run()
        {
            InstalledGame.Find();
            var lines = new List<string>();
            void Check(bool ok, string what) => lines.Add((ok ? "+" : "-") + "in a battle: " + what);
            foreach (KeyValuePair<string, Action<Action<bool, string>>> part in new Dictionary<string, Action<Action<bool, string>>> { ["the pace"] = Pace, ["the keys"] = Keys, ["the box"] = Box })
                try { part.Value(Check); }
                catch (Exception e) { Check(false, part.Key + " could not be tried on the game's own types: " + e.ToString().Replace("\r\n", " | ")); }
            return lines.ToArray();
        }

        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        private static FieldInfo Field(Type t, string name) => t.GetField(name, All) ?? t.GetField("<" + name + ">k__BackingField", All) ?? throw new MissingFieldException(t.Name, name);

        private static Mission Battle()
        {
            var m = (Mission)FormatterServices.GetUninitializedObject(typeof(Mission));
            Field(typeof(Mission), "_timeSpeedRequests").SetValue(m, new List<Mission.TimeSpeedRequest>());
            return m;
        }

        private static string Wishes(Mission m) => string.Join(" ", ((List<Mission.TimeSpeedRequest>)Field(typeof(Mission), "_timeSpeedRequests").GetValue(m)).Select(r => (r.RequestID == BattlePace.Number ? "ours" : r.RequestID.ToString()) + ":" + r.RequestedTimeSpeed.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        private static void Pace(Action<bool, string> check)
        {
            FieldInfo now = Field(typeof(Mission), "_current");
            Mission m = Battle(), next = Battle();
            now.SetValue(null, m);
            bool open = true;
            BattlePace.StillOpen = () => open;
            BattlePace.Off();
            BattlePace.Guard();
            check(!BattlePace.Slowed && Wishes(m) == "", "taking back a slower pace that isn't there does nothing, where the game itself would fail");
            m.AddTimeSpeedRequest(new Mission.TimeSpeedRequest(0.25f, 864));   // my order menu is open too
            BattlePace.On(m, 0.25);
            BattlePace.On(m, 0.25);
            string on = Wishes(m);
            BattlePace.Guard();
            check(on == "864:0.25 ours:0.25" && Wishes(m) == on && BattlePace.Slowed, "while the box is open one wish of ours for a slower battle stands beside the game's own (" + on + ")");
            BattlePace.Off();
            check(Wishes(m) == "864:0.25" && !BattlePace.Slowed, "shut, ours is gone and the order menu's stands (" + Wishes(m) + ")");
            BattlePace.On(m, 0.25);
            open = false;
            BattlePace.Guard();
            check(Wishes(m) == "864:0.25", "a box that is gone without a word: the next frame of the game gives the speed back");
            open = true;
            BattlePace.On(m, 0.25);
            now.SetValue(null, next);
            BattlePace.Guard();
            check(Wishes(m) == "864:0.25" && !BattlePace.Slowed, "another battle, or none: given back");
            now.SetValue(null, m);
            BattlePace.On(m, 0.25);
            BattlePace.On(next, 0.5);
            check(Wishes(m) == "864:0.25" && Wishes(next) == "ours:0.5", "a new battle's box: the old battle's wish is taken back first");
            BattlePace.Off();
            BattlePace.StillOpen = () => throw new InvalidOperationException("the box failed");
            BattlePace.On(m, 0.25);
            BattlePace.Guard();
            check(Wishes(m) == "864:0.25", "an error where it asks for the box: given back");
            BattlePace.StillOpen = () => true;
            BattlePace.On(m, 0.25);
            var since = new System.Diagnostics.Stopwatch();
            FieldInfo elapsed = typeof(System.Diagnostics.Stopwatch).GetField("elapsed", All);
            elapsed.SetValue(since, (long)((BattlePace.Longest + 1) * System.Diagnostics.Stopwatch.Frequency));
            Field(typeof(BattlePace), "_since").SetValue(null, since);
            BattlePace.Guard();
            check(Wishes(m) == "864:0.25", "after " + BattlePace.Longest + " seconds without a word from the box: given back, whatever the box says");
            BattlePace.On(m, 1);
            check(Wishes(m) == "864:0.25", "a pace of 1 is full speed: nothing is asked for");
            BattlePace.On(m, 0.01);
            check(Wishes(m).EndsWith("ours:0.1"), "never slower than a tenth");
            // the list itself fails: nothing is thrown, and it is tried again
            object list = Field(typeof(Mission), "_timeSpeedRequests").GetValue(m);
            Field(typeof(Mission), "_timeSpeedRequests").SetValue(m, null);
            BattlePace.Off();
            bool held = BattlePace.Slowed;
            Field(typeof(Mission), "_timeSpeedRequests").SetValue(m, list);
            BattlePace.StillOpen = () => false;
            BattlePace.Guard();
            check(held && Wishes(m) == "864:0.25" && !BattlePace.Slowed, "giving it back fails once: no error comes out, and the next frame does it");
            now.SetValue(null, null);
        }

        /// <summary>A battle's screen that isn't one: what the box takes from it is counted here, and each step can be made to fail once.</summary>
        private sealed class MadeUpScreen : ILieutenantBoxScreen
        {
            public Mission M;
            public bool Pressed, Up = true, Board = true, EscNow, EnterNow, Quiet, Boxed;
            public readonly List<string> Said = new List<string>();
            public string Fails;
            public LieutenantBattleVM Vm;
            public int Let;
            private void May(string what) { if (Fails == what) { Fails = null; throw new InvalidOperationException(what + " failed"); } }
            public Mission Battle { get { May("Battle"); return M; } }
            public bool EnterInBattle => Pressed;
            public bool Standing { get { May("Standing"); return Up; } }
            public void Show(LieutenantBattleVM box) { Boxed = true; Vm = box; May("Show"); }
            public bool HasKeyboard => Boxed && Board;
            public bool Esc => EscNow;
            public bool Enter { get { May("Enter"); return EnterNow; } }
            public void Still(bool on) { if (on) { Quiet = true; May("Still"); } else { Quiet = false; May("Unstill"); } }
            public void LetGo() { Let++; May("LetGo"); }
            public void Hide() { Boxed = false; May("Hide"); }
            public void Follow(bool grown) => May("Follow");
            public void Say(string line, uint colour) { May("Say"); Said.Add(line); }
            public double[] View => null;
            /// <summary>Nothing of mine is held: no box, no slower battle, no keys.</summary>
            public bool Free => !Boxed && !Quiet && Wishes(M) == "" && !LieutenantBattle.BoxOpen && !LieutenantBattleBox.HasKeys && !BattlePace.Slowed;
        }

        private static void Box(Action<bool, string> check)
        {
            FieldInfo now = Field(typeof(Mission), "_current");
            Mission m = Battle();
            now.SetValue(null, m);
            BattlePace.StillOpen = () => LieutenantBattle.BoxOpen;
            double wall = 0;
            LieutenantBattleBox.Now = () => wall;
            var screen = new MadeUpScreen { M = m };
            LieutenantBattleBox.Screen = screen;
            var side = new Program.MadeUpSide { T = 3 };
            void Frame(double dt = 0.02) { wall += dt; LieutenantBattle.Tick((float)dt); LieutenantBattleBox.Frame(); }
            void Press() { screen.Pressed = true; Frame(); screen.Pressed = false; }
            Press();
            check(screen.Free && !LieutenantBattleBox.TakesEnter(false), "the box: without a battle to talk in, Enter is the game's");
            LieutenantBattle.Opened(side);
            check(LieutenantBattle.Talks && side.Wakes.Count == 1, "the box: the talk begins with the battle");
            screen.Pressed = true;
            check(!LieutenantBattleBox.TakesEnter(true) && LieutenantBattleBox.TakesEnter(false), "the box: Enter is my lieutenant's, but not while the game's chat box is open");
            Press();
            int letAtOnce = screen.Let;
            LieutenantBattle.Tick(0.02f);
            LieutenantBattle.Tick(0.02f);
            check(screen.Boxed && screen.Quiet && letAtOnce == 0 && screen.Let == 1 && Wishes(m) == "ours:0.25" && LieutenantBattleBox.HasKeys && LieutenantBattle.BoxOpen, "the box: Enter opens it; the battle slows, the keys are the box's, those I held are let go");
            screen.Vm.InputText = "archers to the hill";
            Frame();
            screen.EscNow = true;
            Frame();
            screen.EscNow = false;
            check(screen.Free && side.Wakes.Count == 1, "the box: Esc shuts it, nothing is sent, everything is mine again");
            Press();
            string kept = screen.Vm.InputText;
            screen.EnterNow = true;
            Frame();
            screen.EnterNow = false;
            bool shutFirst = screen.Free && side.Wakes.Count == 1;
            Frame();
            check(kept == "archers to the hill" && shutFirst && screen.Free && side.Wakes.Count == 2 && side.Wakes[1].Said == "archers to the hill", "the box: what I typed is there again, and Enter sends it and shuts the box");
            Press();
            bool empty = screen.Vm.InputText == "";
            screen.Vm.InputText = "   ";
            screen.EnterNow = true;
            Frame();
            screen.EnterNow = false;
            check(empty && screen.Free && side.Wakes.Count == 2, "the box: with nothing typed Enter only shuts it");
            // the same Enter, still seen as let go after the box is shut
            Press();
            screen.EnterNow = screen.Pressed = true;
            Frame();
            bool taken = LieutenantBattleBox.TakesEnter(false);
            screen.EnterNow = screen.Pressed = false;
            Frame();
            check(taken && screen.Free && !LieutenantBattleBox.TakesEnter(false), "the box: the Enter that shuts it neither opens it again nor the game's chat box");
            // the ways it ends without a word of mine
            string Ends(string how, Action act, Action back = null)
            {
                Press();
                if (!screen.Boxed || Wishes(m) != "ours:0.25") return how + ": it didn't open; ";
                screen.Vm.InputText = "half a sen";
                act();
                bool free = screen.Free;
                back?.Invoke();
                Press();
                string draft = screen.Vm?.InputText;
                screen.EscNow = true;
                Frame();
                screen.EscNow = false;
                return (free ? "" : how + ": something is still held; ") + (draft == "half a sen" ? "" : how + ": what I had typed is gone (" + draft + "); ") + (screen.Free ? "" : how + ": not free after the next box; ");
            }
            string bad = Ends("I fall", () => { screen.Up = false; Frame(); }) + Ends("open after my fall", () => { screen.EscNow = true; Frame(); screen.EscNow = false; }, () => screen.Up = true)
                + Ends("another window takes the keyboard", () => { screen.Board = false; Frame(); }, () => screen.Board = true) + Ends("three minutes without a letter", () => { Frame(); Frame(LieutenantBattleBox.LeftAlone + 1); })
                + Ends("the battle's screen is covered", () => { Mission was = screen.M; screen.M = null; Frame(); screen.M = was; });
            foreach (string step in new[] { "Follow", "Enter", "Standing", "Still", "Battle" }) { bad += Ends(step + " fails", () => { screen.Fails = step; Frame(); }); LieutenantBattleBox.Fresh(); }
            foreach (string step in new[] { "Unstill", "Hide" }) bad += Ends(step + " fails as it shuts", () => { screen.Fails = step; screen.EscNow = true; Frame(); screen.EscNow = false; });
            check(bad == "", "the box: however it ends, the pace, the keys and the keyboard are given back in that frame, and what I typed is kept (" + bad + ")");
            foreach (string step in new[] { "Show", "Still", "Standing" })
            {
                screen.Fails = step;
                Press();
                if (!screen.Free) bad += step + "; ";
                screen.Fails = null;
                LieutenantBattleBox.Fresh();
            }
            check(bad == "", "the box: a step that fails as it opens leaves nothing taken (" + bad + ")");
            screen.Fails = "LetGo";
            Press();
            Frame();
            bool goesOn = screen.Boxed && LieutenantBattle.Talks;
            screen.Fails = null;
            screen.EscNow = true;
            Frame();
            screen.EscNow = false;
            check(goesOn && screen.Free, "the box: when the keys I held can't be let go, the talk goes on all the same");
            // a frame that doesn't come
            Press();
            bool had = LieutenantBattleBox.HasKeys;
            wall += LieutenantBattleBox.Alive + 0.1;
            check(had && !LieutenantBattleBox.HasKeys, "the box: when its frames stop coming, the keys are everybody's within a second");
            screen.EscNow = true;
            Frame();
            screen.EscNow = false;
            // what is said while it is shut; that my words have waited longer than twenty seconds was said before
            bool longWait = screen.Said.SequenceEqual(new[] { "(Still waiting for your lieutenant's answer.)" });
            check(longWait, "the box: that an answer is still awaited is said in the chat, once (" + string.Join("|", screen.Said) + ")");
            screen.Said.Clear();
            side.Answers(2, "{\"wake\": 2, \"say\": \"Archers to the hill.\"}");
            Frame();
            bool there = screen.Said.SequenceEqual(new[] { "Lieutenant: Archers to the hill." }) && !screen.Boxed;
            Frame();
            Press();
            string recent = string.Join("|", screen.Vm.Lines.Select(l => l.Text));
            // told while it is open: it stands there, and not a second time in the chat
            LieutenantBattle.Told(new BannerlordAgents.Battle.MyTold { Kind = "broken", Text = "The archers were driven off the hill." });
            Frame();
            bool inBox = screen.Vm.Lines.Last().Text == "The archers were driven off the hill.";
            wall += LieutenantBattleBox.ReadAfter + 0.1;
            Frame();
            screen.EscNow = true;
            Frame();
            screen.EscNow = false;
            Frame();
            check(there && recent.StartsWith("You: archers to the hill|") && recent.EndsWith("|Lieutenant: Archers to the hill."), "the box: an answer goes into the game's chat while the box is shut, opens nothing, and stands in the box when I open it (" + recent + ")");
            check(inBox && screen.Said.Count == 1, "the box: what is said while it is open stands in it and not in the chat as well (" + string.Join("|", screen.Said) + ")");
            // it came in the very moment in which I shut the box: nobody can have read it there
            Press();
            LieutenantBattle.Told(new BannerlordAgents.Battle.MyTold { Kind = "broken", Text = "The archers are back." });
            screen.EscNow = true;
            Frame();
            screen.EscNow = false;
            Frame();
            check(screen.Said.Count == 2 && screen.Said.Last() == "Lieutenant: The archers are back.", "the box: a line that came as I shut it goes into the chat (" + string.Join("|", screen.Said) + ")");
            // newer lines push one out of the open box before anybody can have read it
            Press();
            LieutenantBattle.Told(new BannerlordAgents.Battle.MyTold { Kind = "broken", Text = "Pushed out." });
            Frame();
            for (int i = 0; i < 14; i++) LieutenantBattle.Told(new BannerlordAgents.Battle.MyTold { Kind = "broken", Text = "Newer " + i + "." });
            Frame();
            wall += LieutenantBattleBox.ReadAfter + 0.5;
            Frame();
            screen.EscNow = true;
            Frame();
            screen.EscNow = false;
            Frame();
            check(screen.Said.Contains("Lieutenant: Pushed out.") && !screen.Said.Contains("Lieutenant: Newer 13."), "the box: a line that newer ones have pushed out goes into the chat, one that stood there doesn't (" + string.Join("|", screen.Said) + ")");
            screen.Said.Clear(); screen.Said.Add("x"); screen.Said.Add("y");
            // while no battle is on the screen it waits; and one that can't be said ends nothing
            screen.M = null;
            LieutenantBattle.Told(new BannerlordAgents.Battle.MyTold { Kind = "broken", Text = "One." });
            Frame();
            bool waited = screen.Said.Count == 2;
            screen.M = m;
            screen.Fails = "Say";
            LieutenantBattle.Told(new BannerlordAgents.Battle.MyTold { Kind = "broken", Text = "Two." });
            Frame();
            check(waited && screen.Said.Last() == "Lieutenant: Two." && LieutenantBattle.Talks, "the box: a line waits until the battle is on the screen, and one that can't be said is lost for the chat alone (" + string.Join("|", screen.Said) + ")");
            // the battle ends with the box open, half a sentence in it and a long line that has just come
            Press();
            screen.Vm.InputText = "and the riders";
            string longest = "The archers " + new string('a', 300);
            LieutenantBattle.Told(new BannerlordAgents.Battle.MyTold { Kind = "broken", Text = longest });
            LieutenantBattle.Ended("won", false);
            check(screen.Said.Last() == "Lieutenant: " + longest, "the box: what is told as the battle ends stands in the chat whole, since Enter shows no rest any more (" + screen.Said.Last().Length + ")");
            check(screen.Free && !LieutenantBattle.Talks && LieutenantBattleBox.Draft(false) == "", "the box: the battle's end shuts it");
            Press();
            check(screen.Free, "the box: after the battle Enter is the game's again");
            string waits = (string)Field(typeof(LieutenantWindow), "_draft").GetValue(null);
            check(waits == "and the riders", "the box: what I had typed and not sent waits in the window on the map (" + waits + ")");
            // an error while the last lines are said: what I had typed isn't lost with them
            side = new Program.MadeUpSide();
            LieutenantBattle.Opened(side);
            Press();
            screen.Vm.InputText = "hold the wall";
            screen.EscNow = true;
            Frame();
            screen.EscNow = false;
            screen.Fails = "Battle";
            LieutenantBattle.Ended("won", false);
            waits = (string)Field(typeof(LieutenantWindow), "_draft").GetValue(null);
            check(screen.Fails == null && waits.EndsWith("hold the wall"), "the box: an error in the battle's last moment costs none of what I had typed (" + waits + ")");
            // errors of ours: three end the talk, and the tools are told
            side = new Program.MadeUpSide();
            LieutenantBattle.Opened(side);
            for (int i = 0; i < 3; i++) { screen.Fails = "Show"; Press(); }
            bool notYet = side.Stopped.Count == 0;
            LieutenantBattle.Tick(0.02f);
            LieutenantBattle.Tick(0.02f);
            check(screen.Free && !LieutenantBattle.Talks && notYet && side.Stopped.Count == 1, "the box: when it keeps failing, the talk of this battle ends, and its orders with the battle's next frame, once");
            check(screen.Said.Last().StartsWith("Your lieutenant can't be talked to for the rest of this battle: ") && screen.Said.Last().EndsWith("What you wrote is kept. All your formations are yours, and keep what they were told last."), "the box: and I read so in the same chat, whole, and that my men are mine (" + screen.Said.Last() + ")");
            // an error of ours in the tools' calls: out once, after everything is given back
            foreach (string call in new[] { "Opened", "Tick", "Told", "Says" })
            {
                side = new Program.MadeUpSide { Breaks = call == "Opened" ? "Send" : call == "Tick" ? "Answer" : "T" };
                bool threw = false;
                try
                {
                    LieutenantBattle.Opened(call == "Opened" ? side : new Program.MadeUpSide());
                    LieutenantBattle.Ended("x", false);
                    string breaks = side.Breaks;
                    side.Breaks = null;
                    LieutenantBattle.Opened(side);
                    Press();
                    side.Breaks = breaks;
                    if (call == "Tick") LieutenantBattle.Tick(0.02f);
                    if (call == "Told") LieutenantBattle.Told(new BannerlordAgents.Battle.MyTold { Kind = "asked", Text = "x" });
                    if (call == "Says") { LieutenantBattle.Says("x"); LieutenantBattle.Tick(0.02f); }
                }
                catch (InvalidOperationException) { threw = true; }
                if (threw != (call != "Says") || !screen.Free || LieutenantBattle.Talks || side.Stopped.Count != (call == "Says" ? 1 : 0)) bad += call + " (threw " + threw + ", free " + screen.Free + ", stopped " + side.Stopped.Count + "); ";
            }
            check(bad == "", "the box: an error of ours in a call of the tools comes out once, after everything is given back; one in my own words ends the orders itself (" + bad + ")");
            // a battle that is gone without a word
            side = new Program.MadeUpSide();
            LieutenantBattle.Opened(side);
            Press();
            now.SetValue(null, null);
            screen.M = null;
            Frame();
            screen.M = m;
            check(screen.Free && !LieutenantBattle.Talks, "the box: a battle that is gone without a word ends its talk");
            // a load out of the middle of a battle
            now.SetValue(null, m);
            LieutenantBattle.Opened(new Program.MadeUpSide());
            Press();
            screen.Vm.InputText = "x";
            LieutenantBattle.Reset();
            check(screen.Free && !LieutenantBattle.Talks && LieutenantBattleBox.Draft(false) == "", "the box: a load out of the middle of a battle leaves nothing of it");
            now.SetValue(null, null);
            LieutenantBattleBox.Screen = new MadeUpScreen();
        }

        /// <summary>Stands in for the engine's reader of the keyboard: these keys are down.</summary>
        private sealed class Board : IInputManager
        {
            public readonly HashSet<int> All = new HashSet<int>();
            float IInputManager.GetMousePositionX() => default;
            float IInputManager.GetMousePositionY() => default;
            float IInputManager.GetMouseScrollValue() => default;
            TaleWorlds.InputSystem.Input.ControllerTypes IInputManager.GetControllerType() => default;
            bool IInputManager.IsMouseActive() => default;
            bool IInputManager.IsControllerConnected() => default;
            bool IInputManager.IsAnyTouchActive() => default;
            void IInputManager.PressKey(InputKey key) { }
            void IInputManager.ClearKeys() { }
            int IInputManager.GetVirtualKeyCode(InputKey key) => default;
            void IInputManager.SetClipboardText(string text) { }
            string IInputManager.GetClipboardText() => default;
            float IInputManager.GetMouseMoveX() => default;
            float IInputManager.GetMouseMoveY() => default;
            float IInputManager.GetNormalizedMouseMoveX() => default;
            float IInputManager.GetNormalizedMouseMoveY() => default;
            float IInputManager.GetGyroX() => default;
            float IInputManager.GetGyroY() => default;
            float IInputManager.GetGyroZ() => default;
            float IInputManager.GetMouseSensitivity() => default;
            float IInputManager.GetMouseDeltaZ() => default;
            void IInputManager.UpdateKeyData(byte[] keyData) { }
            Vec2 IInputManager.GetKeyState(InputKey key) => default;
            bool IInputManager.IsKeyPressed(InputKey key) => All.Contains((int)key);
            bool IInputManager.IsKeyDown(InputKey key) => All.Contains((int)key);
            bool IInputManager.IsKeyDownImmediate(InputKey key) => All.Contains((int)key);
            bool IInputManager.IsKeyReleased(InputKey key) => All.Contains((int)key);
            Vec2 IInputManager.GetResolution() => default;
            Vec2 IInputManager.GetDesktopResolution() => default;
            void IInputManager.SetCursorPosition(int x, int y) { }
            void IInputManager.SetCursorFriction(float frictionValue) { }
            InputKey[] IInputManager.GetClickKeys() => default;
            void IInputManager.SetRumbleEffect(float[] lowFrequencyLevels, float[] lowFrequencyDurations, int numLowFrequencyElements, float[] highFrequencyLevels, float[] highFrequencyDurations, int numHighFrequencyElements) { }
            void IInputManager.SetTriggerFeedback(byte leftTriggerPosition, byte leftTriggerStrength, byte rightTriggerPosition, byte rightTriggerStrength) { }
            void IInputManager.SetTriggerWeaponEffect(byte leftStartPosition, byte leftEnd_position, byte leftStrength, byte rightStartPosition, byte rightEndPosition, byte rightStrength) { }
            void IInputManager.SetTriggerVibration(float[] leftTriggerAmplitudes, float[] leftTriggerFrequencies, float[] leftTriggerDurations, int numLeftTriggerElements, float[] rightTriggerAmplitudes, float[] rightTriggerFrequencies, float[] rightTriggerDurations, int numRightTriggerElements) { }
            void IInputManager.SetLightbarColor(float red, float green, float blue) { }
        }

        private static void Keys(Action<bool, string> check)
        {
            var board = new Board();
            Input.Initialize(board, null);
            foreach (InputKey k in new[] { InputKey.H, InputKey.L, InputKey.V, InputKey.E, InputKey.W, InputKey.F10, InputKey.End, InputKey.LeftShift, InputKey.Escape, InputKey.Enter, InputKey.NumpadEnter, InputKey.LeftMouseButton, InputKey.MiddleMouseButton }) board.All.Add((int)k);
            string Down() => string.Join(" ", board.All.Select(k => (InputKey)k).Where(k => Input.IsKeyDown(k) && Input.IsKeyPressed(k) && Input.IsKeyReleased(k) && Input.IsKeyDownImmediate(k)));
            string all = Down();
            bool shut = false;
            LieutenantBattleKeys.Shut = () => shut;
            LieutenantBattleKeys.Install(typeof(Board));
            check(LieutenantBattleKeys.Fault == "" && all.Split(' ').Length == 13 && Down() == all, "with the box shut every key is everybody's (" + LieutenantBattleKeys.Fault + ")");
            shut = true;
            check(Down() == "Escape Enter NumpadEnter LeftMouseButton MiddleMouseButton", "while I type, no letter reaches my other mods; Esc, Enter and the mouse do (" + Down() + ")");
            // the line of text reads them all: the game's own way, whatever it does with them
            string inText = null;
            var probe = new HarmonyLib.Harmony("smoke");
            Probe = () => inText = Down();
            Type text = typeof(TaleWorlds.GauntletUI.BaseTypes.EditableTextWidget);
            object line = FormatterServices.GetUninitializedObject(text);
            probe.Patch(text.GetMethod("HandleInput"), prefix: new HarmonyLib.HarmonyMethod(typeof(LieutenantBattleBench).GetMethod(nameof(ProbePrefix), All)) { priority = HarmonyLib.Priority.Last });
            text.GetMethod("HandleInput").Invoke(line, new object[] { new List<int>() });
            string after = Down();
            Probe = () => throw new InvalidOperationException("the text fails");
            try { text.GetMethod("HandleInput").Invoke(line, new object[] { new List<int>() }); } catch (TargetInvocationException) { }
            check(inText == all && after == "Escape Enter NumpadEnter LeftMouseButton MiddleMouseButton" && Down() == after, "the box's own line of text gets every key, and only while it reads them, also when it fails (" + inText + ")");
            LieutenantBattleKeys.Shut = () => throw new InvalidOperationException("the box failed");
            bool open = Down() == all;
            shut = false;
            LieutenantBattleKeys.Shut = () => shut;
            check(open && Down() == all, "shut again, or when asking for the box fails: every key is everybody's at once");
            check(!LieutenantBattleBox.HasKeys && !LieutenantBattle.BoxOpen && !LieutenantBattle.Talks, "with no box there the keys are nobody's but mine");
        }

        private static Action Probe;
        private static bool ProbePrefix() { Probe(); return false; }

        /// <summary>
        /// What a battle leaves for the map, on the bench of my lieutenant's gold, which has a realm and a clock: a report with my next words until they are answered, and what I like for
        /// the next battle, both with the save they were made in.
        /// </summary>
        internal static void OnTheMap(Action<bool, string> check, Action<int> answered)
        {
            Lieutenant.Reset();
            Lieutenant.Restore(null);
            Lieutenant.AfterBattle(null, "x", new List<string> { "y" });
            check(Lieutenant.NotesFor(900).Count == 0 && Lieutenant.Liked().Count == 0, "battles: one in which nothing was said leaves nothing");
            Lieutenant.BattleSaid(new { t = 12.5, me = "archers to the hill" });
            Lieutenant.AfterBattle("REPORT ONE", "(over)", new List<string> { "riders last", "archers high" });
            Lieutenant.AfterBattle("REPORT TWO", "(over)", new List<string> { "Riders last" });
            string first = string.Join("|", Lieutenant.NotesFor(901)), again = string.Join("|", Lieutenant.NotesFor(902));
            check(first == "REPORT ONE|REPORT TWO" && again == first, "battles: the reports go with my next words, and again until they are answered (" + first + " / " + again + ")");
            check(string.Join("|", Lieutenant.Liked()) == "archers high|Riders last", "battles: how I like them fought is kept for the next one, the newer of two the same (" + string.Join("|", Lieutenant.Liked()) + ")");
            string before = Lieutenant.BeforeBattle();
            check(before.Contains("HOW I LIKE MY BATTLES FOUGHT") && before.Contains("- archers high\n- Riders last") && !before.Contains("REPORT"), "battles: the next one's conversation is told so (" + before.Replace("\n", " / ") + ")");
            Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out _);
            string file = (string)typeof(Lieutenant).GetField("_chatFile", All).GetValue(null);
            double now = TaleWorlds.CampaignSystem.CampaignTime.Now.ToHours;
            History Save(double hours) => new History { Load = "later", Save = "S", Found = "marked", Before = new List<HistoryStep> { new HistoryStep { Load = "", Until = hours } } };
            string said = File.Exists(Path.Combine(Path.GetDirectoryName(file), "battles.jsonl")) ? Read(Path.Combine(Path.GetDirectoryName(file), "battles.jsonl")) : "(no file)";
            check(said.Contains("\"me\":\"archers to the hill\"") && said.Contains("\"t\":12.5"), "battles: everything said in one is written down (" + said.Trim() + ")");
            Lieutenant.Reset();
            Lieutenant.Restore(Save(now + 1));
            string back = string.Join("|", Lieutenant.NotesFor(903).Where(n => n.StartsWith("REPORT")));
            check(back.EndsWith("REPORT ONE|REPORT TWO") && Lieutenant.Liked().Contains("archers high"), "battles: a save made after them brings both back, the reports not yet read too (" + back + ")");
            Lieutenant.Reset();
            Lieutenant.Restore(Save(now - 1));
            check(Lieutenant.NotesFor(904).All(n => !n.StartsWith("REPORT")) && Lieutenant.Liked().Count == 0, "battles: a save from before them knows nothing of them");
            Lieutenant.AfterBattle("REPORT THREE", "(over)", new List<string>());
            Lieutenant.NotesFor(905);
            answered(905);
            check(!Lieutenant.NotesFor(906).Contains("REPORT THREE"), "battles: once an answer has come to a message that carried it, a report is not told again");
            Lieutenant.Reset();
        }

        private static string Read(string f) { using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var sr = new StreamReader(fs)) return sr.ReadToEnd(); }
    }
}
