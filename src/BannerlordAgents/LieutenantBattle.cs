using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BannerlordAgents.Battle;
using TaleWorlds.CampaignSystem;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents
{
    /// <summary>
    /// My lieutenant in a battle I fight (Dec 25; docs/LIEUTENANT.md "In a battle", contract battle-lieutenant): the talk's side of it, which the tools call. One battle, one talk
    /// (LieutenantBattleTalk) with a conversation and a program of its own; what it leaves goes to the campaign's conversation when the battle is over: a report with my next words on
    /// the map, what I said about the war as words of mine, and how I like my battles fought, for the next one. It is all kept with the conversation of the save being played, so an
    /// earlier save takes the battle back with everything said in it.
    ///
    /// Whatever fails in here ends the talk of this battle and nothing else: the box is shut, the battle runs at full speed, the keys are mine, and the tools are told by the same error.
    /// </summary>
    internal static class LieutenantBattle
    {
        private static LieutenantBattleTalk _talk;
        private static IMySide _side;
        private static Mission _mission;
        private static string _about;
        /// <summary>My words about the war from the battles just over (where, what), until I am back on the map.</summary>
        private static readonly List<KeyValuePair<string, List<string>>> ForTheMap = new List<KeyValuePair<string, List<string>>>();

        // ---------------------------------------------------------------- what the tools call

        /// <summary>A lieutenant serves my realm in this game.</summary>
        internal static bool Wanted() => Lieutenant.Active;

        /// <summary>The battle begins to load.</summary>
        internal static void Opened(IMySide side)
        {
            Quit("another battle began", true);
            _stop = null;
            Guarded(() =>
            {
                LieutenantBattleKeys.Install();
                LieutenantBattleBox.Fresh();
                _side = side;
                _mission = Mission.Current;
                _about = string.Join(", ", new[] { side.About?.Kind, side.About?.Place, side.About?.Date }.Where(x => !string.IsNullOrWhiteSpace(x)).DefaultIfEmpty("the last one"));
                _talk = new LieutenantBattleTalk(side, Lieutenant.BeforeBattle(), Lieutenant.BattleSaid) { View = LieutenantBattleBox.View };
                _talk.Open();
            });
        }

        /// <summary>Each frame of the battle; dt by the clock on the wall. What touches the battle's men waits for this moment: the box's own frame comes while the game moves them.</summary>
        internal static void Tick(float dt)
        {
            if (_stop != null) { string why = _stopWhy; IMySide side = _stop; _stop = null; side.Stop(why); }
            if (_talk != null) Guarded(() => { LieutenantBattleBox.InBattle(); _talk.Tick(dt); });
        }

        /// <summary>The talk broke outside the tools' calls: its orders end with the battle's next frame.</summary>
        private static IMySide _stop;
        private static string _stopWhy;

        internal static void Told(MyTold what) { if (_talk != null) Guarded(() => _talk.Tell(what)); }

        /// <summary>The battle room makes no further call in this battle. What it had answered before that is read first and counts; the line for me waits until my screen can show it.</summary>
        internal static void Stopped(BattleStop stop)
        {
            if (_talk == null) return;
            string more = null;
            Guarded(() => more = _talk.Stops(stop.Why));
            BattleStopLines.Add(true, stop, false, more);
        }

        /// <summary>That line, in the box and in the game's chat as all others from the talk. False when there is no talk any more to show it.</summary>
        internal static bool StopLine(string text)
        {
            if (_talk == null || _talk.Over) return false;
            Guarded(() => _talk.StopLine(text));
            return true;
        }

        /// <summary>The battle is decided, or I have left it.</summary>
        internal static void Ended(string result, bool left) => End(result, left, null, true);

        /// <summary>While the box is open the tools read no key.</summary>
        internal static bool BoxOpen => LieutenantBattleBox.IsOpen;

        // ---------------------------------------------------------------- what the box asks

        /// <summary>I can talk to it now: in a battle that is neither decided nor left.</summary>
        internal static bool Talks => _talk != null && !_talk.Over;
        internal static double Pace => _side?.Pace ?? 1;
        internal static int Turn => _talk?.Turn ?? 0;
        internal static string Status => _talk?.Status ?? "";
        internal static List<LieutenantBattleTalk.Line> Recent => _talk?.Recent ?? new List<LieutenantBattleTalk.Line>();
        /// <summary>There is something to say to me that I haven't been told yet; and that itself, once.</summary>
        internal static bool HasNews => _talk?.Shown.Count > 0;
        /// <summary>The box is open: lines that have stood in it for so long count as read, and aren't said in the chat as well. now: the box's clock (s).</summary>
        internal static void Read(double now) => _talk?.Shown.RemoveAll(l => l.Drawn.HasValue && now - l.Drawn.Value >= LieutenantBattleBox.ReadAfter);
        /// <summary>These lines stand in the open box since now, if not before. One that newer lines have pushed out hasn't been read by that.</summary>
        internal static void Stand(List<LieutenantBattleTalk.Line> box, double now)
        {
            foreach (LieutenantBattleTalk.Line l in box) l.Drawn = l.Drawn ?? now;
            foreach (LieutenantBattleTalk.Line l in _talk?.Shown ?? new List<LieutenantBattleTalk.Line>()) if (!box.Contains(l)) l.Drawn = null;
        }
        internal static List<LieutenantBattleTalk.Line> TakeShown() => _talk?.TakeShown() ?? new List<LieutenantBattleTalk.Line>();

        /// <summary>What the box says under the line of text: its own keys, and those of the tools as my settings have them.</summary>
        internal static string Hint
        {
            get
            {
                string[] k = _side?.Keys;
                return "Enter sends. Esc closes and keeps what you have typed." + (k != null && k.Length >= 4
                    ? " With the box shut: Ctrl+" + k[0] + " spots, Ctrl+" + k[1] + " the point you look at, Ctrl+" + k[2] + " this was wrong, Ctrl+" + k[3] + " ends all its orders." : "")
                    + (ChatOff() ? " The game's options switch its chat off in battles, so what is said to you while the box is shut stands only in here." : "")
                    + (string.IsNullOrEmpty(LieutenantBattleKeys.Fault) ? "" : " Your other mods hear what you type here: it could not be kept from them.");
            }
        }

        private static bool ChatOff()
        {
            try { return !BannerlordConfig.EnableSingleplayerChatBox || BannerlordConfig.HideBattleUI; }
            catch (Exception e) { Diag.Swallowed("whether the game's chat is on", e); return false; }
        }

        internal static uint Colour(string kind) => kind == "me" ? 0xFFC8C8C8u : kind == "it" ? 0xFFE6C36Au : kind == "told" ? 0xFFEFA25Au : 0xFF8FB3D9u;

        /// <summary>I pressed Enter in the box. An error here ends the talk; the words are kept with the battle's report.</summary>
        internal static void Says(string words)
        {
            if (_talk == null) return;
            try { _talk.Says(words); }
            catch (Exception e)
            {
                Diag.Error("my words to the lieutenant in a battle", e);
                Broke("our own code failed");
            }
        }

        /// <summary>Something of ours failed outside the tools' calls: the talk of this battle ends, and its orders too, since the tools can't have seen it.</summary>
        internal static void Broke(string why)
        {
            if (_talk == null) return;
            _stop = _side;
            _stopWhy = why;
            bool ordered = _side?.Level == MyLevel.Orders;
            Quit(why);
            Say("Your lieutenant can't be talked to for the rest of this battle: " + why + ". What you wrote is kept." + (ordered ? YoursAgain : ""));
        }

        /// <summary>What goes with a line about a talk that has broken: with it all its orders end, and no talk is left to say that (battle-lieutenant.our-error-all).</summary>
        internal const string YoursAgain = " All your formations are yours, and keep what they were told last.";

        /// <summary>
        /// A line about my lieutenant when there is no talk any more to hold it: whole, for no box can show the rest. It goes the talk's own way into the game's chat; when that is what
        /// broke, or no battle is on the screen, as every other line of ours (battle-lieutenant.other-lines).
        /// </summary>
        internal static void Say(string text)
        {
            bool said = false;
            LieutenantBattleBox.Step("a line about the lieutenant", () =>
            {
                if (LieutenantBattleBox.Screen.Battle == null) return;
                LieutenantBattleBox.Screen.Say(LieutenantBattleTalk.InChat(new LieutenantBattleTalk.Line { Kind = "told", Text = text }, true), Colour("told"));
                said = true;
            });
            if (!said) Ui.Say(text, TaleWorlds.Library.Colors.Yellow);
        }

        /// <summary>Each frame of the game, in a battle or not: a talk whose battle is gone without a word is ended here, and my words about the war go out once I am back on the map.</summary>
        internal static void Look()
        {
            if (_talk != null && Mission.Current != _mission) Quit("the battle was left", true);
            if (ForTheMap.Count == 0 || Mission.Current != null || !LieutenantWindow.OnMap() || Lieutenant.AfterLoadWaiting) return;
            string words = string.Join("\n", ForTheMap.Select(b => "In the battle (" + b.Key + ") I wrote to you, and some of it is about the war: " + string.Join(" ", b.Value.Select(w => "\"" + w + "\""))));
            ForTheMap.Clear();
            Lieutenant.OnPlayerSays(words, inBattle: true);
        }

        // ---------------------------------------------------------------- the end

        /// <summary>broke: the talk ended before the battle did, and why.</summary>
        private static void End(string result, bool left, string broke = null, bool inBattle = false)
        {
            LieutenantBattleTalk talk = _talk;
            IMySide side = _side;
            _talk = null;   // from here on Enter is the game's again
            _side = null;
            _mission = null;
            LieutenantBattleBox.Close();
            if (talk == null) return;
            try
            {
                // what was told in its last moment, whole: Enter shows no rest any more. Whatever fails in it, the report below is made
                LieutenantBattleBox.Step("the battle's last lines", () => { if (LieutenantBattleBox.Screen.Battle != null) LieutenantBattleBox.Tell(talk.TakeShown(), true); });
                talk.Close();
                BattleMoment last = null;
                // not when the talk broke or the battle is gone: that is noticed between the battle's frames, and nobody may look at its men then
                if (inBattle) try { last = side.Moment(false); } catch (Exception e) { Diag.Swallowed("the field at a battle's end, for the lieutenant's report", e); }
                // what I had typed and not sent waits in the window on the map
                LieutenantWindow.KeepDraft(LieutenantBattleBox.Draft(true));
                Lieutenant.AfterBattle(talk.Report(broke != null ? "not known, for your talk with your ruler ended before the battle did: " + broke : ForIt(result), left, last), broke != null ? "(My lieutenant couldn't be talked to any more in the last battle: " + broke + ". What you said in it goes to it with your next words.)" : Short(result, left), talk.Notes);
                if (talk.War.Count > 0) ForTheMap.Add(new KeyValuePair<string, List<string>>(_about, talk.War));
                Diag.Event("lieutenant", "battle over", new { result, left, said = talk.Talked.Count, unanswered = talk.Talked.Count(t => t.Why != null), notes = talk.Notes.Count, war = talk.War.Count, wrong = talk.Wrongs, right = talk.Rights });
            }
            catch (Exception e) { Diag.Error("the lieutenant's report of a battle", e); }
        }

        private static string Short(string result, bool left) => "(The battle is over" + (string.IsNullOrWhiteSpace(result) ? left ? ": you left it" : "" : ": " + result.Trim().TrimEnd('.')) + ". What you said in it goes to your lieutenant with your next words.)";

        /// <summary>The tools say it to me ("you won"); the report is for the lieutenant.</summary>
        private static string ForIt(string result) => result == "you won" ? "our side won" : result == "they won" ? "the enemy won" : result == "they retreated" ? "the enemy retreated" : result;

        /// <summary>The talk ends without the tools' word; what was said is kept all the same. left: the battle is gone, else something of ours failed.</summary>
        private static void Quit(string why, bool left = false) { if (_talk != null) { Diag.Event("lieutenant", "battle talk ended", new { why }); End(null, left, left ? null : why); } }

        /// <summary>Another game is loaded: the battle that was fought in the last one is none of its own, and nothing of it is passed on.</summary>
        internal static void Reset()
        {
            _talk = null;
            _side = null;
            _stop = null;
            _mission = null;
            ForTheMap.Clear();
            LieutenantBattleBox.Reset();
        }

        private static void Guarded(Action act)
        {
            try { act(); }
            catch { Quit("our own code failed"); throw; }   // the tools end its orders and log it
        }
    }
}
