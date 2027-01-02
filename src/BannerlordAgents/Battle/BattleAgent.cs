using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Source.Missions.Handlers;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// The battle agent in the game (docs/BATTLE-AGENT.md): in a battle I fight, an agent commands the enemy's ordinary formations. It is woken as the battle opens, is shown the
    /// field once both armies stand there, places its men while the loading picture waits, and is woken again in the fight. The agent itself is a program beside the game (the
    /// battle room); this part shows it the field and carries its words out.
    ///
    /// The first rule here: the battle goes on whatever happens. Until the first answer the enemy fights under the game's AI as always. Every way out of here - an error, no room,
    /// no answer, my key, the battle decided - goes through GiveBack, which returns the army to that AI. Nothing here waits for a file or a program on the game's thread.
    /// </summary>
    internal sealed class BattleAgent : MissionLogic
    {
        private enum Stage { Opening, Field, Ready, Fight, Over }

        /// <summary>What was begun as the battle's loading began, before the battle itself has any parts (Frame), for Attach to take up.</summary>
        private sealed class Early { public MissionState State; public BattleOptions Options; public BattleChannel Channel; public BattleAbout About; public BattleWordSeen Word; public BattleReportMap.Go Go; public readonly Stopwatch Since = Stopwatch.StartNew(); }

        /// <summary>After so many errors in our code the agent is out for the battle.</summary>
        private const int ErrorsMost = 3;
        /// <summary>After so many answers in a row that never came or say nothing readable, the agent counts as silent.</summary>
        private const int LostMost = 2;
        /// <summary>The game checks for a loading that is stuck after 12 minutes: whatever the settings say, the picture goes before that (s, since the battle opened; a first load alone took up to 315). And how long the armies may take to come onto the field.</summary>
        private const double HoldMost = 600, MenMost = 20;

        private static MissionState _seen;
        private static BattleAgent _current;
        private static Early _early;

        private readonly BattleOptions _opt;
        private readonly BattleChannel _channel;
        private readonly BattleAbout _about;
        private readonly BattleLead _lead;
        // the word of the realm's agent for this battle (ontology area battle-word)
        private readonly BattleWordSeen _word;
        /// <summary>What this battle keeps of the word for the report to the realm's agent. It is whole when Finish has run; see there.</summary>
        internal BattleSaid Said { get; } = new BattleSaid();
        /// <summary>That the losses in the word are reached, as long as no wake has said so.</summary>
        private string _lossesReached;
        private readonly Stopwatch _sinceOpened, _sinceField = new Stopwatch();
        private BattleField _field;
        private BattleHands _hands;
        private BattleDesk _desk;
        // as the attacker (ontology area battle-attack); null when nothing is asked of it
        private BattleIdle _idle;
        private BattleAsking _asking;
        /// <summary>A cause that hasn't gone out yet, and the wake that carried the last one.</summary>
        private string _question;
        private int _questionWake = -1;
        /// <summary>The game's AI leads because it neither attacked nor retreated: only an answer that does makes it lead again.</summary>
        private bool _stoodIdle;
        private BattleGround _ground;
        private BattleSiege _castle;
        private BattleSpotScene _spots;
        private BattleAsker _asker;
        private BattleMoment _shown;
        private BattleAnswer _plan;
        private BattleTrial _trial;
        private Stage _stage = Stage.Opening;
        private DeploymentMissionController _deployment;
        private bool _finished, _hold, _pictureGone, _paused, _anew;
        private string _failedElsewhere;
        /// <summary>Why the last answer brought nothing; and the reasons already told why nobody leads.</summary>
        private string _noAnswer;
        private readonly HashSet<string> _toldIdle = new HashSet<string>();
        /// <summary>To be said once the battle can be seen: that the agent stays out of it, and why.</summary>
        private static string _outLine;
        private double _askedFor, _askedAt;
        private int _n = 1, _settled, _settleLeft, _planWake = -1, _fightWake = -1;
        private double _nextLook;
        private string _result, _recording;

        /// <summary>The enemy's agent serves in this battle: what concerns the field is then said once, by it.</summary>
        internal static bool Here => _current != null && !_current._lead.Out;

        /// <summary>For stones and arrow barrels (BattleSupplies): the agent leads this formation now; and what its order is to work at, null for nothing.</summary>
        internal bool Has(Formation f) => !_finished && _lead.Leads && _field != null && f.Team == _field.Own;
        internal UsableMachine WorksAt(Formation f) => _hands?.WorksAt(f);

        private static Mission _toldIn;
        private static string _told;
        /// <summary>What concerns the field and both battle rooms find is said once in a battle, by whoever finds it first.</summary>
        internal static bool Untold(string trouble)
        {
            if (_toldIn == Mission.Current && _told == trouble) return false;
            _toldIn = Mission.Current;
            _told = trouble;
            return true;
        }

        // ---------------------------------------------------------------- the two doors from SubModule

        /// <summary>Every frame of the game. All it does: when a battle I fight begins to load, the agent is told, so that it can read and think while the game loads.</summary>
        internal static void Frame()
        {
            MissionState state = MissionState.Current;
            if (_current != null) _current.Guardian();
            if (_outLine != null && state?.CurrentMission != null && state.CurrentMission.CurrentTime > 1f) { string line = _outLine; _outLine = null; Ui.Say(line, Colors.Yellow); }
            if (ReferenceEquals(state, _seen)) return;
            _seen = state;
            _current = null;
            BattleAsker.Forget();
            _outLine = null;
            if (_early != null)
            {
                BattleChannel unused = _early.Channel;
                _early = null;
                unused?.Send(new BattleOver { Result = LeftLoading });
                unused?.Close();
            }
            if (state == null || state.CurrentMission == null || Campaign.Current == null || MapEvent.PlayerMapEvent == null) return;
            try { _early = Open(state); }
            catch (Exception e) { Diag.Error("the battle agent: a battle opens", e); }
        }

        /// <summary>The battle's parts are being put together: ours joins when this is a battle for it.</summary>
        internal static void Attach(Mission mission)
        {
            if (mission == null || Campaign.Current == null || MapEvent.PlayerMapEvent == null) return;
            Early e = _early != null && ReferenceEquals(_early.State, MissionState.Current) ? _early : null;
            _early = null;
            try { Join(mission, e ?? Open(MissionState.Current)); }
            catch (Exception x) { Diag.Error("the battle agent: joining a battle", x); }
        }

        private static void Join(Mission mission, Early e)
        {
            if (e == null) return;
            var agent = new BattleAgent(e);
            mission.AddMissionBehavior(agent);
            Serves(agent);
            agent._hold = e.Options.Wait && BattleHold.Attach(mission, agent);
            Diag.Event("battle", "battle agent attached", new { scene = mission.SceneName, battle = e.Channel?.Battle, hold = agent._hold, trial = e.Options.Trial });
        }

        /// <summary>Is this a battle for it, and is it switched on? Then the settings, what is known of the battle, and the way to the battle room with the first wake in it.</summary>
        private static Early Open(MissionState state)
        {
            MapEvent me = MapEvent.PlayerMapEvent;
            // a talk before the battle and other scenes also open while I'm in an encounter: only a battle brings the part that puts armies on the field
            Mission mission = state?.CurrentMission;
            if (mission?.GetMissionBehavior<DefaultBattleMissionAgentSpawnLogic>() == null) return null;
            BattleOptions o = BattleOptions.Load();
            if (!o.Agent) return null;
            string no = o.StaysOut(KindOf(me, mission));
            if (no != null) { Log.Line("the battle agent stays out of this battle: " + no); _outLine = "The battle agent stays out of this battle: " + no; return null; }
            if (o.Problem != null) Log.Line(o.Problem);
            BattleAbout about = About(me, false, out RealmAgent realm);
            if (o.Attack && BattleAttack.Attacker(about.Kind, about.Side, about.Siege)) about.Attack = o.AttackNumbers();
            if (realm == null && !o.AnyEnemy && !o.Trial) { Log.Line("the battle agent stays out of this battle: " + (about.Realm ?? "the enemy") + " has no agent (battle_any_enemy = off)"); return null; }
            var e = new Early { State = state, Options = o, About = about };
            if (o.Trial) return e;
            e.Channel = new BattleChannel(DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture), o.Room, o.RoomFresh, BattleSeat.FolderOf(false), BattleSeat.StartOf(false));
            if (realm != null) Quietly("the word of the enemy's realm", () => e.Word = new BattleWordSeen(realm.Realm, about, me.Position.X, me.Position.Y));
            if (realm != null) Quietly("what its realm's agent is to be told", () => e.Go = BattleReportMap.Opens(me, about, realm.Realm, e.Channel.Battle));
            Send(e.Channel, new BattleWake { N = 1, Battle = e.Channel.Battle, Kind = "opening", Asks = "nothing", About = about, Why = { "a battle opens; the field is being loaded" }, Word = e.Word?.First() });
            return e;
        }

        /// <summary>By the campaign's word, as a battle opens. The mission itself doesn't know yet what kind it is while its parts are put together: it is told a moment later.</summary>
        internal static BattleKind KindOf(MapEvent me, Mission mission)
            => me.IsHideoutBattle ? BattleKind.Hideout : me.IsNavalMapEvent ? BattleKind.Sea : mission?.GetMissionBehavior<LordsHallFightMissionController>() != null ? BattleKind.LordsHall
                : me.IsSiegeAmbush ? BattleKind.Ambush : me.IsSiegeAssault ? BattleKind.Storm : BattleKind.Field;

        /// <summary>By the mission's own word, once the armies stand there.</summary>
        private static BattleKind KindOf(Mission mission)
            => mission.IsNavalBattle ? BattleKind.Sea : mission.IsSallyOutBattle ? BattleKind.Ambush : mission.IsSiegeBattle ? BattleKind.Storm : BattleKind.Field;

        private BattleAgent(Early e)
        {
            _opt = e.Options;
            _channel = e.Channel;
            _about = e.About;
            _word = e.Word;
            Said.Word = _word?.Now;
            Said.MayRetreat = BattleNoRetreat == null;
            _go = e.Go;
            _sinceOpened = e.Since;
            _lead = new BattleLead(_opt.WaitSeconds, HoldMost, MenMost, ErrorsMost, LostMost);
        }

        // ---------------------------------------------------------------- the way back

        /// <summary>
        /// The army goes back to the game's AI, and the loading picture is let go of. Works from any state, also a half-built one, and never throws. Whether the agent may lead
        /// again after its next answer is for BattleLead to say.
        /// </summary>
        private BattleStop _stop;
        /// <summary>always: also out of a retreat of its whole army, which otherwise goes on by itself (battle-retreat.stands-alone): my key, or other sides. Then it no longer serves here.</summary>
        private void GiveBack(bool led, string more = null, bool always = false)
        {
            if (always) _outOfBattle = true;
            if (!always && Retreats) { RunsOn(led, more); return; }
            Quietly("the recording's name", () => _recording = _recording ?? BattleLog.File);   // once it is out it doesn't look again, and at the end the recorder may have closed it
            Quietly("letting the battle run on", LetGo);
            // after a retreat that went on without it the army comes from its hands all the same
            bool held = led || _hands?.Leads == true;
            if (held) Quietly("from when on the game's AI leads", () => _aiFrom = Mission.CurrentTime);
            Quietly("handing the army back", () =>
            {
                Exception e = _hands?.Release();
                if (e != null) Diag.Error("the battle agent: a step of handing the army back", e, true);
                if (always) _hands?.Retreat.End();
                LookAtRetreat();
            });
            Quietly("saying that the army is back", () =>
            {
                string why = _lead.Why + (more == null ? "" : " (" + more + ")") + (_lead.Out ? "; it stays out of this battle" : "");
                Log.Line("the battle agent: the enemy's army " + (held ? "is back under" : "stays under") + " the game's AI: " + why);
                Record("given back", why);
                if (_stop != null) { BattleStopLines.Add(false, _stop, led); _stop = null; }
                else if (held || _lead.Out) Ui.Say("The enemy army " + (held ? "is back under" : "stays under") + " the game's AI: " + why, Colors.Yellow);
            });
        }

        // ---------------------------------------------------------------- a battle is given up by nobody (battle-siege.nobody-gives-up, battle-retreat.nobody-leads-off, next-men-go-on)

        /// <summary>This is the agent of the battle that begins. The game's own plans and its look at the end ask about it from now on.</summary>
        internal static void Serves(BattleAgent agent)
        {
            _current = agent;
            if (!agent.ToTheEnd) return;
            bool storm = BattleStormPlan.Install(), open = BattleOpenPlan.Install(), men = BattleNextMen.Install();
            if (storm) { BattleStormPlan.Served = ServesSide; BattleStormPlan.Wished = WouldGiveUp; }
            if (open) BattleOpenPlan.Served = ServesSide;
            if (men) { BattleNextMen.Begin(); BattleNextMen.StillToCome = StillToCome; BattleNextMen.Waits = WaitsForThem; }
            Log.Line("the battle agent: this battle is fought to the end, there is no retreat in it"
                + (storm && open && men ? ", and the game's own AI doesn't lead its army off either" : "; but the game's own AI may still give it up: " + string.Join("; ", new[] { BattleStormPlan.Fault, BattleOpenPlan.Fault, BattleNextMen.Fault }.Where(x => x != ""))));
        }

        /// <summary>I took the agent out, or the sides were switched: from then on the game's own plan may do what it likes.</summary>
        private bool _outOfBattle;
        /// <summary>The side it serves, from the first time it was asked: when I change sides, my old army isn't held in its stead.</summary>
        private BattleSideEnum? _side;
        private bool ToTheEnd => _about != null && BattleNoRetreat != null;

        /// <summary>Asked by the game's own plans for their side: does the agent serve here? From the opening of the battle to its end, whoever leads, also when the agent is out by an error.</summary>
        private static bool ServesSide(Team team)
            => _current is BattleAgent a && !a._finished && !a._outOfBattle && a.ToTheEnd && team != null && team.Mission == a.Mission && !team.IsPlayerTeam && !team.IsPlayerAlly && team.Side == (a._side ?? (a._side = team.Side));

        /// <summary>The agent is out for good, and its frame does nothing any more: my key still gives the battle back to the game.</summary>
        private void OutOfBattle()
        {
            _outOfBattle = true;
            Log.Line("the battle agent: my key: from now on the game's own AI may give this battle up");
            Ui.Say("The game decides again whether the enemy gives this battle up.", Colors.Yellow);
        }

        private static void WouldGiveUp()
        {
            if (!(_current is BattleAgent a)) return;
            Log.Line("the battle agent: the game's own siege plan would give the storm up now (" + BattleText.N(a.Mission?.CurrentTime ?? 0) + " s); it goes on, a storm is fought to the end");
            a.Record("a storm is fought to the end", "the game's own siege plan would have given it up");
        }

        /// <summary>Asked by the game's look whether the battle is over: the men of its side still to come, in a battle the agent serves in.</summary>
        private static int StillToCome() => _current is BattleAgent a && ServesSide(a.Mission?.PlayerEnemyTeam) ? a._field?.ToCome() ?? 0 : 0;

        private static void WaitsForThem(bool waits, int come)
        {
            // nobody of theirs is to be seen by then, and who leaves the field now surrenders
            if (waits) Quietly("saying that the battle waits", () => Ui.Say("More of the enemy's men are still on their way: the battle isn't over yet.", Colors.Yellow));
            Log.Line("the battle agent: nobody of its army stands on the field (" + BattleText.N(_current?.Mission?.CurrentTime ?? 0) + " s), " + come + " men are still to come: " + (waits ? "the battle waits for them" : "nobody came or left for " + BattleText.N(BattleNextMen.Longest) + " s, so the game may end it"));
        }

        /// <summary>Its whole army is on a retreat by its orders.</summary>
        private bool Retreats => _hands != null && _hands.Retreat.Stands;

        /// <summary>
        /// The agent no longer leads, but its whole army is on a retreat: that goes on without it. The game's AI would turn the men round, and with their first other order the game
        /// would send the reserve in again.
        /// </summary>
        private void RunsOn(bool led, string more)
        {
            Quietly("dropping what waited", () => _hands.LetRun());
            Quietly("saying that its army runs on", () =>
            {
                string why = _lead.Why + (more == null ? "" : " (" + more + ")") + (_lead.Out ? "; it stays out of this battle" : "");
                Log.Line("the battle agent: it no longer leads: " + why + ". The enemy's whole army goes on with its retreat");
                Record("runs on", why);
                const string on = "Its whole army goes on with its retreat.";
                // a limit or the sign-in: what I can do about it stands in the usual line, only that here the game's AI leads nobody
                if (_stop != null) Ui.Say(BattleStops.Words(false, _stop, false, null).Replace("The game's AI leads the enemy's army.", on), Colors.Yellow);
                else if (led || _lead.Out) Ui.Say("The enemy's agent no longer leads: " + why + ". " + on, Colors.Yellow);
                _stop = null;
            });
        }

        // what the log has said of the retreat, and of new men who were kept out
        private bool _wasRetreat, _retreatOver;
        private bool _keptOut;

        /// <summary>Is its whole army on a retreat by now? What changed is said in the log and the recording, and on my screen while the battle is open.</summary>
        private void LookAtRetreat()
        {
            if (_hands == null) return;
            _hands.LookAtRetreat();
            BattleFullRetreat r = _hands.Retreat;
            if (r.Stands == _wasRetreat) return;
            _wasRetreat = r.Stands;
            Note(r.Stands ? "the enemy's whole army retreats (" + BattleText.N(r.Since) + " s); " + (r.ToCome < 0 ? "its men still to come stay out" : r.ToCome + " of its men are still to come and stay out")
                : "its retreat was called off (" + BattleText.N(Mission.CurrentTime) + " s): " + (Mission.MissionEnded ? "the battle is decided, so no new men come" : "new men come again"));
            // on my screen only what I can see for myself: nothing of men still to come, nor why (battle-retreat.on-my-screen)
            if (_result == null && !Mission.MissionEnded) Ui.Say(r.Stands ? RetreatsNow : RetreatsNoMore, Colors.Yellow);
        }

        internal const string RetreatsNow = "The enemy's whole army retreats.", RetreatsNoMore = "The enemy's army no longer retreats.";

        private void Note(string line)
        {
            Log.Line("the battle agent: " + line);
            Record("full retreat", line);
        }

        /// <summary>The agent is out of this battle, but its whole army still runs: that is looked after all the same, and my key still ends it (battle-retreat.stands-alone).</summary>
        private void RunsAlone()
        {
            if (MyKey) { GiveBack(_lead.MyKey(), null, true); return; }
            if (!_field.Seat.Stands) { GiveBack(_lead.Back("the sides were switched", true), null, true); return; }
            RetreatOn();
        }

        private static bool MyKey => Input.IsKeyPressed(InputKey.Delete) && (Input.IsKeyDown(InputKey.LeftControl) || Input.IsKeyDown(InputKey.RightControl));

        /// <summary>The battle is decided, and its army runs on until the last of its men is off the field (battle-retreat.led-off).</summary>
        private void RetreatOn()
        {
            float t = Mission.CurrentTime;
            if (_retreatOver || !Retreats || t < _nextLook) return;
            _nextLook = t + _opt.LookEvery;
            _hands.KeepRetreating();
            LookAtRetreat();
            if (_field.Left() == 0) RetreatEnds(0);
        }

        private void RetreatEnds(int left)
        {
            if (_retreatOver || !Retreats) return;
            _retreatOver = true;
            BattleFullRetreat r = _hands.Retreat;
            Note("the full retreat is at its end (" + BattleText.N(Mission.CurrentTime) + " s): " + r.Off + " men got off the field, " + r.Fell + " fell, " + left + " still on it, " + (r.ToCome < 0 ? "not known how many" : r.ToCome.ToString(CultureInfo.InvariantCulture)) + " never came in");
        }

        private DefaultBattleMissionAgentSpawnLogic _newMen;
        /// <summary>
        /// Once a battle is decided nobody of the enemy's comes in any more, whoever leads him by then (battle-retreat.nobody-after). The game stops the new men itself, once. But where it
        /// had stopped them before, for a retreat, it would start them again with the next other order: that it did so is taken from its memory here.
        /// </summary>
        private void NobodyAgain()
        {
            _newMen = Mission.GetMissionBehavior<DefaultBattleMissionAgentSpawnLogic>();
            var once = Mission.GetMissionBehavior<BattleReinforcementsSpawnController>();
            if (once != null && typeof(BattleReinforcementsSpawnController).GetField("_sideReinforcementSuspended", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(once) is bool[] forRetreat)
                forRetreat[(int)Mission.PlayerEnemyTeam.Side] = false;
        }

        /// <summary>And whatever else switches them on again: in the next frame they are switched off by the call the game uses itself.</summary>
        private void NobodyAfter()
        {
            if (_newMen == null || _finished) return;
            try
            {
                BattleSideEnum side = Mission.PlayerEnemyTeam.Side;
                if (!_newMen.IsSideSpawnEnabled(side)) return;
                _newMen.StopSpawner(side);
                if (_keptOut) return;
                _keptOut = true;
                Note("after the result the game wanted to bring new men of the enemy's side in again (" + BattleText.N(Mission.CurrentTime) + " s); they were kept out");
            }
            catch (Exception e) { _newMen = null; Diag.Error("the battle agent: keeping new men out after the result", e); }
        }

        /// <summary>The loading picture may go and the battle's time runs: whatever held them is let go of.</summary>
        private void LetGo()
        {
            _pictureGone = true;
            if (!_paused) return;
            _paused = false;
            if (MissionState.Current != null) MissionState.Current.Paused = false;
        }

        /// <summary>
        /// The last guard of the loading picture, from outside the battle: it leans neither on the picture's own question nor on the battle's ticks. A hold that is well past its limit
        /// is ended here, whatever keeps the others from doing it.
        /// </summary>
        private void Guardian()
        {
            if (_pictureGone || !_hold || _finished || !_sinceField.IsRunning || _sinceField.Elapsed.TotalSeconds < _opt.WaitSeconds + 15) return;
            Quietly("ending a hold that lasted too long", () => Log.Line("the battle agent: the loading picture was still held " + BattleText.N(_sinceField.Elapsed.TotalSeconds) + " s after the armies stood there; it goes now"));
            Quietly("letting go", LetGo);
            Quietly("taking the picture away", () => { if (TaleWorlds.Engine.LoadingWindow.IsLoadingWindowActive) TaleWorlds.Engine.LoadingWindow.DisableGlobalLoadingWindow(); });
        }

        /// <summary>
        /// An error while the picture is held. The game asks there before it has waited for the soldiers' own update, so nothing of the army may be touched: the picture goes, and
        /// the army goes back in the battle's next frame.
        /// </summary>
        internal void FailedHolding(Exception e)
        {
            Quietly("noting an error", () => Diag.Error("the battle agent: holding the loading picture", e));
            Quietly("letting go", LetGo);
            _failedElsewhere = "holding the loading picture";
        }

        /// <summary>An error in our code: the army goes back at once. After a few of them the agent is out for this battle.</summary>
        internal void Failed(string what, Exception e)
        {
            Quietly("noting an error", () => Diag.Error("the battle agent: " + what, e));
            GiveBack(_lead.Error(what));
        }

        private static void Quietly(string what, Action a)
        {
            try { a(); }
            catch (Exception e) { try { Diag.Swallowed("the battle agent: " + what, e); } catch { } }
        }

        /// <summary>Everything the game calls here goes through this.</summary>
        private void Guard(string what, Action a)
        {
            if (_lead.Out || _finished) return;
            try { a(); }
            catch (Exception e) { Failed(what, e); }
        }

        // ---------------------------------------------------------------- the loading picture

        /// <summary>Asked by the picture's part in every frame before the battle is shown: does it stay up? say: the line under it.</summary>
        internal bool HoldsPicture(out string say)
        {
            say = null;
            if (_finished || !_hold || _pictureGone) return false;
            // until the armies stand there, a second at most counts for each question: the one frame in which the men are set on the field took 95 s once
            double now = _sinceOpened.Elapsed.TotalSeconds;
            _askedFor += _askedAt == 0 ? 0 : Math.Min(1, now - _askedAt);
            _askedAt = now;
            bool there = _stage != Stage.Opening;
            double waited = there ? _sinceField.Elapsed.TotalSeconds : _askedFor;
            if (_lead.KeepLoading(there, waited, _sinceOpened.Elapsed.TotalSeconds, _stage != Stage.Opening && _stage != Stage.Field, _channel != null && _channel.RoomGone, there && Input.IsKeyReleased(InputKey.Space)))
            {
                if (there) say = "The enemy commander is thinking: " + (int)waited + " s. Space ends the wait.";
                return true;
            }
            Record("wait over", _lead.WaitOver + ", after " + BattleText.N(waited) + " s");
            // the first line I see of it: that it is on, and whether the plan is there
            if (_trial == null && _lead.Takes) Quietly("saying how the wait ended", () => { if (_lead.Leads || (_plan != null && _plan.Asks)) Ui.Say("The enemy commander has made its plan.", Colors.Yellow); else Idle(false); });
            LetGo();
            return false;
        }

        // ---------------------------------------------------------------- the battle's frames

        private float _dt;
        private readonly Stopwatch _sinceFrame = new Stopwatch();

        public override void OnMissionTick(float dt)
        {
            // by the clock on the wall: in fast forward the battle's own time runs ahead of the pictures
            _dt = _sinceFrame.IsRunning ? (float)Math.Min(0.25, _sinceFrame.Elapsed.TotalSeconds) : 0f;
            _sinceFrame.Restart();
            CountLosses();   // before the look, so that its cause goes out with it; and also when the agent is out by then, for the report
            Guard("a frame of the battle", Tick);
            if (_lead.Out && !_finished && Retreats) Quietly("leading the retreat on", RunsAlone);
            if (_lead.Out && !_finished && ToTheEnd && !_outOfBattle && MyKey) Quietly("my key in a battle the agent is out of", OutOfBattle);
            NobodyAfter();
        }


        private void Tick()
        {
            if (MyKey) { GiveBack(_lead.MyKey(), null, true); return; }
            if (_failedElsewhere != null) { string what = _failedElsewhere; _failedElsewhere = null; GiveBack(_lead.Error(what)); return; }
            if (_field != null && !_field.Seat.Stands) { GiveBack(_lead.Back("the sides were switched", true), null, true); return; }
            if (_lead.Decided) { RetreatOn(); return; }
            _field?.NewFrame();
            if (_failedToAttack) { _failedToAttack = false; GiveBack(_lead.Back(Neither, false)); }
            if (_spots != null && _channel != null && _channel.Take(out List<BattleCrossing> crossings)) foreach (BattleCrossing c in crossings) _spots.Keep(c, _ground);
            // before the answers: orders that are taken back in the same moment are given to nobody
            if (_channel?.TakeStopped() is BattleStop stop) { foreach (BattleReply last in _channel.CameWith) { Against(last); Heard(last); } _stop = stop; GiveBack(_lead.Back("no further answer comes in this battle, " + stop.Why, true)); return; }
            Replies();
            if (_channel != null && _channel.TakeTrouble() is string trouble) { Log.Line("the battle agent: " + trouble); if (Untold(trouble)) Ui.Say(trouble, Colors.Yellow); }
            switch (_stage)
            {
                case Stage.Opening: if (Settled()) Field(); break;
                case Stage.Field:
                case Stage.Ready:
                    // where I place nobody the game has ended the placing already: there the question waits for the castle's places as long as the battle's time stands still
                    if (_planWake < 0 && _trial == null && (_paused || !Mission.IsDeploymentFinished)) Ask();
                    if (_settleLeft > 0 && --_settleLeft == 0) { _stage = Stage.Ready; LetGo(); }
                    if (_paused && _sinceField.Elapsed.TotalSeconds > _opt.WaitSeconds + 5) LetGo();
                    if (Mission.IsDeploymentFinished && Mission.Mode != MissionMode.Deployment && !_paused) Begin();
                    break;
                case Stage.Fight: Fight(); break;
            }
            _asker?.Frame(_dt);
        }

        /// <summary>Both armies are set down and have stood there for a moment, so that places can be read.</summary>
        private bool Settled()
        {
            if (_field == null) _field = new BattleField(Mission, BattleSeat.Enemy(Mission));
            if (!_field.BothThere) return false;
            if (_deployment == null) _deployment = Mission.GetMissionBehavior<DeploymentMissionController>();
            if (_deployment != null && !_deployment.TeamSetupOver && !Mission.IsDeploymentFinished) return false;
            if (++_settled < 3) return false;
            _field.Refresh();
            return true;
        }

        private bool Placing => Mission.Mode == MissionMode.Deployment && !Mission.IsDeploymentFinished;

        /// <summary>The field is there: the agent is shown it and asked for its places and its plan. The game's AI has already set its men down, and leads until the answer.</summary>
        private void Field()
        {
            _stage = Stage.Field;
            _sinceField.Start();
            // asked once more, now that the battle itself knows what it is: nothing of the castle's part may run where it is switched off
            string no = _opt.StaysOut(KindOf(Mission));
            if (no != null) { GiveBack(_lead.Back(no, true)); return; }
            bool siege = Mission.IsSiegeBattle;
            _field.SetFrame(siege);
            _ground = _field.Ground();
            if (siege)
            {
                _castle = new BattleSiege(Mission, _field, _opt.Engines);
                if (!_castle.Usable) { GiveBack(_lead.Back("this siege lacks parts the agent needs", true)); return; }
                _field.Where = f => _castle.Inside(f) ? "inside" : "outside";
                _field.OnWall = _castle.OnWall;
                _field.Sides = _castle.Tell;
                _ground.GateSide = _castle.GateSide;
                Quietly("the walls that are breached", () => _ground.Closed = _castle.Closed(_ground.Joined = new List<int>()));
                _castle.Search(_ground.Folder, _ground.Levels, _ground.Closed);
                _ground.Things = _castle.Things();
            }
            _spots = new BattleSpotScene(Mission, _field, () => _stage == Stage.Fight);
            if (_castle != null) _castle.Spots = _spots.Stand;
            _hands = new BattleHands(Mission, _field) { MayForm = _opt.Form, Castle = _castle, Spots = _spots.Stand, About = _about };
            _field.Ordered = _hands.Ordered;
            _desk = new BattleDesk(_opt.LeastGap, _opt.QuietMost, _opt.Silence, _opt.LostShare, _opt.ArmyShare, (int)Math.Round(_opt.LeastLost));
            _hands.Emptied = _desk.Emptied;
            if (_about.Attack is BattleAttackNumbers asked && _trial == null && !_opt.Trial)
            {
                _idle = new BattleIdle(asked.IdleAfter, asked.IdleLosses / 100);
                _hands.Answered = Weigh;   // what may be asked of it is only known as the fight begins (Begin)
            }
            _hands.Carried = Carried;
            _hands.Full = () => _field.Moment(true, _stage == Stage.Fight, null);
            if (_channel != null)
                _asker = new BattleAsker(_field.Seat, _channel, _field, _spots, _ground, _castle)
                {
                    Line = _hands.AskLine, Moment = () => _field.Moment(true, _stage == Stage.Fight, _hands.Doing), Seen = () => _pictureGone, Record = line => Record("spots", line),
                    Asked = () => { if (_stage == Stage.Fight) _desk.Asked(Mission.CurrentTime); }
                };
            Quietly("the agent's own orders", Shelf);
            Quietly("the kind of ground", () => { if (Mission.HasValidTerrainType) _about.Terrain = Mission.TerrainType.ToString().ToLowerInvariant(); });
            _about.Siege = siege;
            // in a siege the trial tries places too: their names are found while the picture is up, and it takes them as they come
            if (_opt.Trial) _trial = new BattleTrial(_field, _hands, _spots, _ground, _castle);
            // no picture of a small fight waits for a plan: the agent is asked all the same, and leads as soon as it answers
            if (_hold && _trial == null && _field.Army < _opt.WaitLeast) { Log.Line("the battle agent: the loading doesn't wait, its army has " + _field.Army + " men (battle_wait_least = " + _opt.WaitLeast + ")"); _hold = false; }
            // where I place nobody the fight would begin under the picture: either its time stands still, or nothing waits
            if (!Placing)
            {
                if (_hold && _opt.WaitUnplaced && !_pictureGone && MissionState.Current != null) { MissionState.Current.Paused = true; _paused = true; }
                else _hold = false;
            }
            // without a picture that waits, men set down now would jump before my eyes: places become marches
            if (!_hold) _pictureGone = true;
            if (_trial != null) { Plan(_trial.Plan(_field.Moment(false, false, null), Placing && !_pictureGone && _opt.Place)); return; }
            Ask();
        }

        /// <summary>The castle's places are searched for beside the game; the first question waits for their names a few seconds at most.</summary>
        private const double PlacesMost = 7;

        /// <summary>The agent is asked for its plan.</summary>
        private void Ask()
        {
            if (_castle != null)
            {
                if (!_castle.Found() && _sinceField.Elapsed.TotalSeconds < PlacesMost) return;
                _ground.Things = _castle.Things();
            }
            _shown = _field.Moment(true, false, _hands.Doing);
            _planWake = ++_n;
            _setsDown = _opt.Place && Placing && _hold;
            LookForWord();
            Send(_channel, new BattleWake
            {
                N = _planWake, Battle = _channel.Battle, Kind = "field", T = _shown.T, Asks = "plan", About = _about, Frame = _field.Frame, Ground = _ground, Moment = _shown, SetsDown = _setsDown ? (bool?)null : false,
                Why = { "the field is loaded and both armies stand on it; " + (_setsDown ? "the loading waits for your places and your plan" : "nobody is set down in this battle, and " + (_hold ? "the fight begins once you have answered" : "nothing waits for your answer")) }, Word = _word?.New()
            });
            _hands.AllTold();
            if (_channel != null) _channel.Showed = name => _hands.AllTold(name);
        }

        /// <summary>The written orders the agent keeps from earlier battles of this campaign (contract battle-after).</summary>
        private void Shelf()
        {
            string dir = Path.Combine(BattleSeat.FolderOf(false), "memory", _about.Campaign ?? "test", "orders");
            if (_trial != null || !Directory.Exists(dir)) return;
            foreach (string file in Directory.GetFiles(dir, "*.json")) _hands.Keep(Path.GetFileNameWithoutExtension(file), File.ReadAllText(file), true);
        }

        /// <summary>The first plan is there. While the picture is up the men are set down; an answer that comes later sets nobody down, and its places are marches when the fight begins.</summary>
        private void Plan(BattleAnswer a)
        {
            _plan = a;
            Tell(NoPlaces(a));
            if (_stage != Stage.Field) return;
            if (a.Leads && _opt.Place && Placing && !_pictureGone)
            {
                foreach (string f in a.Faults) _hands.Tell("not understood: " + f);
                a.Faults.Clear();
                _hands.Take(new BattleAnswer { Men = a.Men }, Now, _ground);
                _hands.Work(true);
                a.Men = new List<BattleMove>();
                foreach (BattlePlacing p in a.Place) _hands.SetDown(p, _field.Moment(false, false, null));
                a.Place = new List<BattlePlacing>();
            }
            _settleLeft = 4;   // the men stand in their new places a frame or two later: only then the picture goes
        }

        /// <summary>The fight begins. The game and other mods have just changed their formations, so all of them are taken in hand anew, and the plan's first orders are given.</summary>
        private void Begin()
        {
            _stage = Stage.Fight;
            LetGo();
            _nextLook = 0;
            _recording = BattleLog.File;   // at the battle's end the recorder may already have closed it
            Quietly("the word as the fight begins", WordHolds);
            if (_idle != null && _about.Attack is BattleAttackNumbers asked) _asking = new BattleAsking(MayRetreat, asked.WaitMost, asked.WaitsMost);
            if (!_opt.Orders) { GiveBack(_lead.Back("battle_orders is off, the agent only places", true)); return; }
            if (_lead.Leads) _hands.TakeAgain();
            else if (_trial == null && (_plan == null || !_plan.Leads)) Idle(true);
            if (_plan == null)
            {
                // the plan is still being thought about: it counts as the open wake, and is carried out as orders when it comes
                if (_channel != null && _planWake >= 0) { _fightWake = _planWake; _desk.Sent(Mission.CurrentTime); }
                else _anew = true;
                return;
            }
            Tell(Marches(_plan));
            _hands.Take(_plan, Now, _ground);
            _plan = null;
        }

        /// <summary>
        /// Nobody leads for the agent, and why: on the screen and in the log, so that a battle without it never looks like one with it. again: also when the reason was told before.
        /// </summary>
        private void Idle(bool again)
        {
            if (Retreats) return;   // its army runs on by itself, and the game's AI leads nobody
            string why = _channel?.Dead ?? _noAnswer ?? (_channel != null && _channel.RoomGone ? "its program gives no sign of life" : "it is still thinking");
            if (!_toldIdle.Add(why) && !again) return;
            string line = "The game's AI leads the enemy army until the agent answers: " + why;
            Log.Line("the battle agent: " + line);
            if (again || _toldIdle.Count <= 4) Ui.Say(line, Colors.Yellow);
        }

        /// <summary>The first order, place or move of men was carried out: from now on every one of its formations is under the agent's hand.</summary>
        private void Carried()
        {
            if (_lead.Leads || !_lead.Takes) return;
            _lead.Carried();
            _aiFrom = null;
            _hands.TakeOver();
            Record("leads", null);
            if (_trial == null) Ui.Say("The agent commands the enemy army.", Colors.Yellow);   // the trial says itself what it does
        }

        /// <summary>Men could be set down in answer to the wake that showed the field.</summary>
        private bool _setsDown;

        /// <summary>
        /// Places that set nobody down become marches, for the formations that got no order in the same answer: for the others the order counts (battle-placing.order-first). With placing switched
        /// off they are left out. Gives what the agent is to be told of each (battle-placing.unused-told), once it is certain that the answer is carried out.
        /// </summary>
        private List<string> Marches(BattleAnswer a)
        {
            List<string> told = NoPlaces(a);
            string why = _setsDown ? "the fight had begun" : "nobody is set down in this battle";
            foreach (BattlePlacing p in a.Place)
            {
                bool ordered = a.Orders.Any(o => BattleText.Same(o.Formation, p.Formation));
                if (!ordered) a.Orders.Add(new BattleOrder { Formation = p.Formation, Do = "go", At = p.At, Face = p.Face, Width = p.Width, Fit = p.Fit, Shape = p.Shape });
                told.Add(NotSetDown(p, why + (ordered ? "; its order counts" : "; it marches there instead")));
            }
            a.Place = new List<BattlePlacing>();
            return told;
        }

        private static string NotSetDown(BattlePlacing p, string why) => (p.Formation ?? p.Machine) + ": not set down at " + p.At + ", " + why;

        private List<string> NoPlaces(BattleAnswer a)
        {
            var told = new List<string>();
            if (_opt.Place || a.Place.Count == 0) return told;
            told.AddRange(a.Place.Select(p => NotSetDown(p, "placing is switched off")));
            a.Place = new List<BattlePlacing>();
            return told;
        }

        /// <summary>
        /// May this answer be carried out? Its places are weighed as the marches they become, like any order to go there; by itself that is no attack. What became of them is told only when that is
        /// certain: nobody reads that men march somewhere and, in the same message, that nothing was carried out.
        /// </summary>
        private bool Heeded(BattleAnswer a)
        {
            List<BattlePlacing> places = a.Place;
            List<string> became = Marches(a);
            bool goes = !_stoodIdle || LeadsAgain(a);
            Tell(goes ? became : places.Select(p => NotSetDown(p, "nothing of that answer was carried out")).ToList());
            return goes;
        }

        private void Tell(List<string> lines) { foreach (string l in lines) _hands?.Tell(l); }

        private BattleMoment Now() => _field.Moment(false, _stage == Stage.Fight, null);

        private void Fight()
        {
            _hands.Work(false);
            _trial?.Frame(_dt);
            double t = Mission.CurrentTime;
            bool look = t >= _nextLook;
            if (_hands.Leads) _hands.Watch(Now, _ground, look);
            LookAtRetreat();
            if (!look) return;
            _nextLook = t + _opt.LookEvery;
            if (_trial != null) { _trial.Look(t); return; }
            if (_channel.RoomGone) { if (_lead.Leads) GiveBack(_lead.RoomGone(), _channel.Dead); else Idle(false); }
            // nobody commands and a formation still has its AI off: that must never be, whatever led to it, and whether or not the program is there
            if (!_lead.Leads && !_hands.Busy && !Retreats && _hands.Orphans()) GiveBack(_lead.Back("a formation was left without a commander", false));
            if (!_channel.RoomAlive)
            {
                // nobody is there to be woken: when the program is back it is told of the whole battle anew
                if (!_anew) { _anew = true; _desk.Answered(t); }
                return;
            }
            if (_hands.Busy) return;
            BattleMoment now = _field.Moment(false, true, _hands.Doing);
            if (_lead.Leads && _desk.Silent(t)) GiveBack(_lead.Silent(), "no answer for " + BattleText.N(_opt.Silence) + " seconds");
            List<string> things = _hands.TakeThings();
            Question(t, now, things);
            if (_lossesReached != null) things.Add(_lossesReached);
            if (_castle != null) { things.AddRange(_castle.Causes()); foreach (string on in _castle.TakeGoesOn()) _hands.Tell(on); _castle.Found(); _ground.Things = _castle.Things(); }
            List<string> why = _desk.Look(now, things);
            if (why == null) return;
            for (int i = 0; i < why.Count; i++) if (why[i].EndsWith(" is gone", StringComparison.Ordinal)) why[i] += _field.Fate(why[i].Substring(0, why[i].Length - 8));
            now = _field.Moment(true, true, _hands.Doing);
            _fightWake = ++_n;
            var w = new BattleWake
            {
                N = _fightWake, Battle = _channel.Battle, Kind = _shown == null || _shown.Theirs.All(f => f.At == null) ? "fight" : "event", T = now.T, Asks = "orders", Frame = _field.Frame, Moment = now,
                Why = why, Last = _hands.TakeTold(), Changes = BattleDesk.Changes(_shown, now, _about.NewMen != null)
            };
            if (_anew) { w.Kind = "fight"; w.About = _about; w.Ground = Copy(_ground); w.Changes.Clear(); _anew = false; }
            // a castle's things change with almost every wake: they go along each time, with what its engines could hit now
            if (_castle != null)
            {
                Quietly("what its engines could hit", () => _castle.Hits(_ground.Things, now));
                w.Ground = Copy(_ground);
            }
            if (_stoodIdle) w.Last.Insert(0, StoodIdle);
            if (_question != null && why.Contains(_question)) { _questionWake = w.N; _question = null; }
            w.Word = _word?.New();
            if (_lossesReached != null && why.Contains(_lossesReached)) _lossesReached = null; else w.WordPassed = Said?.Count?.Passed();
            _shown = now;
            Send(_channel, w);
            _desk.Sent(t);
            _hands.AllTold();
            Record("wake " + w.N, string.Join("; ", why));
            if (w.Last.Count > 0) Record("what became of the last answer", string.Join("; ", w.Last));
        }

        internal static BattleGround Copy(BattleGround g) => new BattleGround { GateSide = g.GateSide, Scene = g.Scene, Folder = g.Folder, Levels = g.Levels, Points = g.Points, Closed = g.Closed, Joined = g.Joined, Edge = g.Edge, Zone = g.Zone, Siege = g.Siege, X = g.X, Y = g.Y, Ax = g.Ax, Ay = g.Ay, Things = g.Things };

        // ---------------------------------------------------------------- what comes from the battle room

        private void Replies()
        {
            if (_channel == null) return;
            while (_channel.Take(out BattleReply r))
            {
                Heard(r);
                bool ok = r.Ok && r.Answer != null;
                Record("answer " + r.N, ok ? string.Join("; ", r.Answer.Men.Select(m => m.Said).Concat(r.Answer.Place.Select(p => p.Said)).Concat(r.Answer.Orders.Select(o => o.Said)).Concat(r.Answer.Faults.Select(f => "not understood: " + f))) : "none: " + r.Why);
                _noAnswer = !ok ? r.Why ?? "no answer came" : r.Answer.Leads ? null : r.Answer.Faults.Count > 0 ? "nothing in its answer could be read (" + r.Answer.Faults[0] + ")" : "it has given no order yet";
                Against(r);
                if (!ok && r.Last) { GiveBack(_lead.Back("no further answer comes in this battle, " + r.Why, true)); return; }
                if (r.N == _planWake && _stage < Stage.Fight)
                {
                    if (!ok) _hands.Tell("your last answer didn't arrive: " + r.Why);
                    Plan(ok ? r.Answer : new BattleAnswer());
                    continue;
                }
                if (r.N == _fightWake) _desk.Answered(Mission.CurrentTime);
                if (!ok && r.N == _questionWake) { _questionWake = -1; _asking?.Unheard(); }
                // one lost answer changes nothing; at the second in a row nobody is there who could command
                bool lost = !ok || (r.Answer.Faults.Count > 0 && !r.Answer.Leads && r.Answer.Write.Count + r.Answer.Engines.Count == 0);
                if (!lost) _lead.Heard();
                else
                {
                    if (_lead.Lost(ok ? r.Answer.Faults[0] : r.Why)) GiveBack(true);
                    else if (!_lead.Leads && _lead.Takes) Idle(false);
                }
                if (!ok) { _hands?.Tell("your last answer didn't arrive: " + r.Why); continue; }
                if (!_lead.Takes || _hands == null) continue;
                if (!Heeded(r.Answer)) continue;
                r.Answer.Wake = r.N;
                _hands.Take(r.Answer, Now, _ground);
            }
        }

        // ---------------------------------------------------------------- the word of its realm's agent

        /// <summary>
        /// The word that counts for this battle, as far as it is known: looked for as the battle opens, when the field is there, and when the fight begins, and never again after that
        /// (battle-word.holds). Nothing is read from a file for it, and nothing waits. Only for a realm whose agent is switched on.
        /// </summary>
        private sealed class BattleWordSeen
        {
            private readonly string _realm;
            private readonly BattleAbout _about;
            private readonly double _x, _y;
            private bool May => BattleRetreat.Not(_about.Kind, _about.Side, _about.Siege, _about.OpenRetreat) == null;
            /// <summary>The one that counted at the last look, and the one the commander's last wake with a word told it of.</summary>
            internal BattleWord Now { get; private set; }
            private BattleWord _told;

            internal BattleWordSeen(string realm, BattleAbout about, double x, double y)
            {
                _realm = realm; _about = about; _x = x; _y = y;
                Look();
            }

            internal BattleWord Look() => Now = BattleWord.Counts(BattleWordWay.Standing(_realm, _about.Hours), _about.Hours, _about.LeaderId, _about.PlaceId, _x, _y);
            /// <summary>For the battle's first wake.</summary>
            internal List<string> First() { _told = Now; return BattleWord.Told(Now, May, _about.Names); }
            /// <summary>For a later one: null when it would read the same again.</summary>
            internal List<string> New() { List<string> l = BattleWord.Changed(_told, Now, May, _about.Names); _told = Now; return l; }
        }

        /// <summary>The wake for the plan goes out: has the realm's agent changed its word while the field was loading?</summary>
        private void LookForWord()
        {
            if (_word != null) Quietly("the word of the enemy's realm", () => Said.Word = _word.Look());
        }

        /// <summary>The fight begins: the word that stands now holds to the end, and its losses are counted from here on.</summary>
        private void WordHolds()
        {
            if (_channel == null) return;
            LookForWord();
            BattleWord w = Said.Word;
            Said.MayRetreat = BattleNoRetreat == null;
            _hands.AtAllCosts = w?.AtAllCosts == true ? BattleWord.NoRetreat : null;
            Said.Count = new BattleWordCount(w, Said.MayRetreat, _field.SideAll());
            if (_word != null) Log.Line("the battle agent: " + (w == null ? "no word holds" : "the word that holds is " + BattleWord.Stands(w)));
        }

        /// <summary>Why it goes against the word: of a battle the last one counts, whatever else that answer holds.</summary>
        private void Against(BattleReply r) { if (r.Ok && r.Answer?.AgainstWord != null && Said != null) Said.Against = r.Answer.AgainstWord; }

        private double _nextCount;
        /// <summary>Who is lost so far, looked at as often as the field is, whoever leads, and until I leave the field: men still fall and run after the result, and the report tells the end.</summary>
        private void CountLosses()
        {
            if (_finished || Said?.Count == null || Mission.CurrentTime < _nextCount) return;
            _nextCount = Mission.CurrentTime + _opt.LookEvery;
            Quietly("the losses in the word", TakeLosses);
        }

        private void TakeLosses()
        {
            BattleWordCount c = Said.Count;
            if (!(c.Look(_field.SideFell, _field.SideRanOff, Mission.CurrentTime) is string reached)) return;
            _lossesReached = reached;
            c.WasAsked = _result == null && (_lead.Leads || Retreats);
            Log.Line("the battle agent: " + reached + " (" + BattleText.N(c.Since) + " s)");
            Record("the losses in its realm's word", reached);
        }

        // ---------------------------------------------------------------- as the attacker

        private string StoodIdle => MayRetreat ? "the game's own AI leads your army, because you neither attacked nor retreated; an answer that attacks or retreats makes you lead again"
            : "the game's own AI leads your army, because you didn't attack; an answer that attacks makes you lead again";
        private bool MayRetreat => NoRetreat() == null;

        /// <summary>At each look: does it stand idle, and is there something to ask? The cause goes out with the next wake, but not once it has attacked meanwhile (battle-attack.asked).</summary>
        private void Question(double t, BattleMoment now, List<string> things)
        {
            if (_idle == null) return;
            bool quiet = !_lead.Leads || Retreats;
            List<BattleActing> l = _hands.Acting(now, false);
            int Sum(Func<BattleActing, bool> which) => l.Where(which).Sum(f => f.Men);
            // while it doesn't lead, its clock stays at nothing: when it leads again the idling begins anew
            BattleStanding stand = _idle.Look(t, _lead.Leads ? Sum(f => true) : 0, Sum(f => f.Attacks), Sum(f => f.Marches), Sum(f => f.Retreats), _about.TheirMen, _field.TheirLost);
            string ask = _asking.Look(t, stand, quiet, _idle.For);
            if (ask != null)
            {
                _question = ask;
                Attacker("it stood " + BattleText.N(_idle.For) + " s without an attack (" + BattleText.N(t) + " s); it is asked: " + ask);
            }
            if (!_asking.Stands) _question = null;
            else if (_question != null && stand == BattleStanding.Idle && _desk.Free(t)) things.Add(_question);
        }

        /// <summary>The last order of an answer has been given: what has it come to?</summary>
        private void Weigh(BattleAnswer a)
        {
            if (_asking == null || _stage != Stage.Fight) return;
            bool asked = a.Wake == _questionWake && a.Wake >= 0;
            if (asked) _questionWake = -1;
            double t = Mission.CurrentTime;
            BattleAsked now = _asking.Answered(t, BattleAttack.Of(_hands.Acting(Now(), true)), a.Waits, asked);
            if (_asking.Told != null) _hands.Tell(_asking.Told);
            switch (now)
            {
                case BattleAsked.Acts when asked: Attacker((MayRetreat ? "it attacks or retreats (" : "it attacks (") + BattleText.N(t) + " s)"); break;
                case BattleAsked.Marches: Attacker("it only marches nearer, which counts as a wait (" + _asking.Waited + " of " + _about.Attack.WaitsMost + ")"); break;
                case BattleAsked.Waits: Attacker("it waits " + BattleText.N(Math.Min(a.Waits.Seconds, _about.Attack.WaitMost)) + " s for \"" + a.Waits.For + "\" (" + _asking.Waited + " of " + _about.Attack.WaitsMost + ")"); break;
                case BattleAsked.ToldAgain: Attacker(Neither + "; it is asked once more in " + BattleText.N(_about.Attack.AsksAgain) + " s"); break;
                case BattleAsked.HandOver:
                    _stoodIdle = true;
                    Attacker(Neither + " a second time: the game's AI takes the army over (" + BattleText.N(t) + " s)");
                    _failedToAttack = true;
                    break;
            }
        }

        /// <summary>To be handed over in the battle's next frame, not in the middle of carrying out its answer.</summary>
        private bool _failedToAttack;
        /// <summary>For the recording and my screen: by the battle itself, not by its realm's word, which I'm not to read out of it.</summary>
        private string Neither => BattleNoRetreat == null ? "it neither attacked nor retreated" : "it didn't attack";

        /// <summary>The game's AI leads because it stood idle: may this answer be carried out? Weighed before anything of it is done.</summary>
        private bool LeadsAgain(BattleAnswer a)
        {
            // one without any order leaves its men in contact where they are, and that is no attack of its own
            _hands.KeepWritten(a);   // one of its orders may go by what it writes itself
            BattleActs acts = a.Leads ? BattleAttack.Of(_hands.Would(a, Now, _ground)) : BattleActs.Neither;
            if (acts == BattleActs.Attacks || acts == BattleActs.Retreats) { _stoodIdle = false; Attacker((MayRetreat ? "it attacks or retreats, and leads again (" : "it attacks, and leads again (") + BattleText.N(Mission.CurrentTime) + " s)"); return true; }
            _hands.Tell("the game's own AI leads your army until an answer attacks" + (MayRetreat ? " or retreats; this one did neither" : "; this one didn't") + ", and nothing of it was carried out");
            return false;
        }

        private void Attacker(string line)
        {
            Log.Line("the battle agent: as the attacker " + line);
            Record("as the attacker", line);
        }

        // ---------------------------------------------------------------- the end

        public override void OnAgentRemoved(Agent affected, Agent affector, AgentState state, KillingBlow blow)
        {
            // counted also when the agent is out by then
            if (Retreats && !_finished) Quietly("counting who got off the field", () => { if (affected != null && affected.IsHuman && _field.Counts(affected)) _hands.Retreat.Gone(state == AgentState.Killed || state == AgentState.Unconscious); });
            if (_lead.Out && !_finished && _go != null && _field == null) Quietly("counting the fallen", () => _field = new BattleField(Mission, BattleSeat.Enemy(Mission)));
            if (!_finished) Quietly("counting who is lost", () => _field?.Lost(affected, state));
            Hear("a man's end", () => _field?.Removed(affected, state, blow.IsMissile, affector != null && affector != affected));
            // and so are the fallen of both sides, for the report to its realm's agent
            if (_lead.Out && !_finished && _go != null) Quietly("counting the fallen", () => _field?.Removed(affected, state));
        }
        public override void OnScoreHit(Agent affected, Agent affector, WeaponComponentData weapon, bool blocked, bool engine, in Blow blow, in AttackCollisionData hit, float hp, float distance, float difficulty)
        {
            if (!blocked && affector != null && affector != affected && _field != null && !_finished) _field.Hit(affected, engine);
        }
        public override void OnAgentFleeing(Agent affected) => Hear("a man's flight", () => _field?.Flees(affected));

        /// <summary>What the game tells in the middle of its own work: an error there touches no formation, the army goes back in the battle's next frame.</summary>
        private void Hear(string what, Action a)
        {
            if (_lead.Out || _finished) return;
            try { a(); }
            catch (Exception e)
            {
                Quietly("noting an error", () => Diag.Error("the battle agent: " + what, e));
                _failedElsewhere = what;
            }
        }

        /// <summary>The battle is decided: the agent no longer leads, and the game does with the men what it likes. Only a retreat of its whole army it leads to its end.</summary>
        public override void OnMissionResultReady(MissionResult r)
        {
            Quietly("the battle's result", () => _result = BattleEnd.Said(r, false, (_field?.Own?.Side ?? Mission?.PlayerEnemyTeam?.Side) == BattleSideEnum.Attacker));
            Guard("the battle's end", Decided);
            Quietly("the retreat's word", () =>
            {
                // also when the agent was out by then
                if (!Retreats) return;
                _hands.Retreat.Declare(Mission.CurrentTime, r?.PlayerDefeated == true);
                Note("the battle is decided during the full retreat (" + BattleText.N(Mission.CurrentTime) + " s): it is led to its end, and " + (_hands.Retreat.ToCome < 0 ? "its" : _hands.Retreat.ToCome.ToString(CultureInfo.InvariantCulture)) + " men still to come stay out");
            });
            Quietly("that no new men come any more", NobodyAgain);
        }

        private void Decided()
        {
            if (_lead.Decided) return;
            LookAtRetreat();
            bool led = _lead.Decide(Retreats);
            if (_hands == null) return;
            _trial?.Decided();
            if (Retreats)
            {
                _hands.LetRun();
                return;
            }
            Exception e = led || _hands.Orphans() ? _hands.Release() : null;
            if (e != null) Diag.Error("the battle agent: a step of handing the army back at the end", e, true);
        }

        protected override void OnEndMission() => Finish();
        public override void OnMissionStateFinalized() => Finish();
        public override void OnRemoveBehavior() { Finish(); base.OnRemoveBehavior(); }

        private const string LeftLoading = "it was left while it was loading";

        /// <summary>Why the agent may not retreat in this battle, by the battle itself or by its realm's word; null where it may.</summary>
        private string NoRetreat() => BattleNoRetreat ?? _hands?.AtAllCosts;
        /// <summary>The same by the battle alone, whatever its realm's word says.</summary>
        private string BattleNoRetreat => BattleRetreat.Not(_about.Kind, _about.Side, _about.Siege, _about.OpenRetreat);

        private void Finish()
        {
            if (_finished) return;
            Quietly("letting go at the end", LetGo);
            BattleSiege.Walls = null;
            BattleMoment last = null;
            Quietly("the last look", () => last = _field?.Frame == null || Mission == null ? _shown : _field.Moment(false, true, null));
            // the last three of what the report needs (Said): the others stand since the fight began
            Quietly("what the battle keeps of the word", () =>
            {
                if (Said == null) return;
                if (Said.Count != null) TakeLosses();
                Said.Refused = _hands?.Refused ?? 0;
                Said.Retreat = Retreats ? _hands.Retreat.Since : (double?)null;
            });
            string retreat = null;
            Quietly("the retreat's end", () => { if (!Retreats) return; int left = _field.Left(); RetreatEnds(left); retreat = _hands.Retreat.Told(left); });
            // the game's own part has already said of every man still running how he ran: it was put into the battle before ours
            string saved = null;
            Quietly("the retreat on the map", () => saved = BattleRetreatMap.End(_channel?.Battle, BattleNoRetreat, _about.Siege, _hands?.Retreat, Mission?.MissionResult, _opt.RetreatRest));
            _finished = true;
            // one that was out before the armies stood there saw nothing of the battle, but fought it was
            bool loading = false;
            Quietly("whether it was fought", () => loading = _stage == Stage.Opening && !(_lead.Out && (_result != null || Mission?.IsDeploymentFinished == true)));
            if (!loading) Quietly("what its realm's agent is told", Tell);
            Quietly("the end's word", () =>
            {
                if (_channel == null) return;
                if (loading) _channel.Send(new BattleOver { Result = LeftLoading });
                else _channel.Send(new BattleOver { T = Math.Round((double)(Mission?.CurrentTime ?? 0), 1), Result = _result ?? BattleEnd.Left, Recording = BattleLog.File ?? _recording, Retreat = retreat, Saved = saved, Moment = last });
                _channel.Close();
            });
        }

        // ---------------------------------------------------------------- for its realm's agent

        /// <summary>What becomes the report to its realm's agent on the map (contract battle-report); null where that realm has none.</summary>
        private readonly BattleReportMap.Go _go;
        /// <summary>An answer that asked for the plan or for orders came and could be read.</summary>
        private bool _heard;
        /// <summary>From when on (s) the game's own AI leads; null while the agent does, and while its army runs on by itself.</summary>
        private double? _aiFrom = 0;

        private void Heard(BattleReply r) => _heard |= r.Ok && r.Answer != null && (r.Answer.Leads || r.Answer.Faults.Count == 0 || r.Answer.Write.Count + r.Answer.Engines.Count > 0);

        /// <summary>What became of the word of its realm's agent, for the report; null when none counted.</summary>
        private string WordSaid() => Said is BattleSaid s ? BattleWord.Became(s.Word, s.MayRetreat, s.Count, s.Refused, s.Retreat, BattleReports.Cut(s.Against)) : null;

        /// <summary>I leave the field: what the battle knows is noted, and the report itself is made when the battle has ended on the map.</summary>
        private void Tell()
        {
            if (_go == null) return;
            BattleReport r = _go.Report;
            while (_channel != null && _channel.Take(out BattleReply late)) Heard(late);   // one that came after the agent was out
            if (_field != null) { r.Fallen = _field.Fallen; r.RanOff = _field.SideRanOff; r.TheirFallen = _field.TheirFallen; r.NeverCame = _field.ToCome(); }
            r.LeftByPlayer = _result == null;
            r.Answered = _heard;
            r.AiFrom = _heard ? _aiFrom : null;
            Quietly("what became of the word", () => r.Word = WordSaid());
            _go.Retreated = Retreats && _hands.Retreat.Declared && Mission?.MissionResult?.PlayerVictory == true;
            BattleReportMap.Left(_go);
        }

        // ---------------------------------------------------------------- small things

        private static void Send(BattleChannel c, BattleWake w) { if (c != null) { c.Send(w); } }

        /// <summary>A line in the battle's recording, when there is one.</summary>
        private void Record(string what, string text)
        {
            if (!Settings.BattleRecord) return;
            var e = new BattleEvent { What = "agent", T = Math.Round((double)(Mission?.CurrentTime ?? 0f), 2), Path = what, Text = text };
            Background.Post("the battle agent's line", () => BattleLog.Add(e));
        }

        /// <summary>
        /// What the campaign knows of the battle as it opens, told from one side: mine, or the one I fight. realm: the agent of the realm whose lord leads the enemy; null when there is
        /// none, and always on my own side.
        /// </summary>
        internal static BattleAbout About(MapEvent me, bool my, out RealmAgent realm)
        {
            BattleSideEnum his = BattleSeat.SideOf(me, my), mine = his == BattleSideEnum.Attacker ? BattleSideEnum.Defender : BattleSideEnum.Attacker;
            IFaction faction = me.GetMapEventSide(his)?.LeaderParty?.MapFaction;
            realm = !my && faction is Kingdom k ? Agents.Of(k.StringId) : null;
            if (realm != null && (!realm.On || realm.Config.IsLieutenant)) realm = null;
            var a = new BattleAbout
            {
                Kind = me.IsSiegeAssault ? BattleKinds.Storm : me.IsSiegeAmbush ? BattleKinds.Ambush : me.IsSallyOut ? BattleKinds.Sally : me.IsSiegeOutside ? BattleKinds.Camp : me.IsRaid ? BattleKinds.Village : BattleKinds.Field,
                Side = his == BattleSideEnum.Attacker ? "attacker" : "defender",
                Realm = faction?.Name?.ToString(),
                Place = me.MapEventSettlement?.Name?.ToString(),
                Date = Text.When(CampaignTime.Now.ToHours),
                Hours = CampaignTime.Now.ToHours,
                Campaign = Bridge.CampaignId,
                Load = Bridge.LoadId,
                Siege = me.IsSiegeAssault || me.IsSiegeAmbush,
                OwnMen = me.GetNumberOfInvolvedMen(his),
                TheirMen = me.GetNumberOfInvolvedMen(mine),
                NewMen = BattleNewMen.Way(me.IsSiegeAssault)
            };
            if (!my) Quietly("whom and what the realm's agent writes of", () => Called(a, me, me.GetMapEventSide(his)?.LeaderParty?.LeaderHero));
            foreach (MapEventParty p in me.PartiesOnSide(his)) a.Lords.Add(new BattleLord { Name = Leader(p), Men = p.HealthyManCountAtStart });
            foreach (MapEventParty p in me.PartiesOnSide(mine)) a.TheirLords.Add(new BattleLord { Name = Leader(p), Men = p.HealthyManCountAtStart });
            if (realm != null)
            {
                a.RealmAgent = true;
                RealmAgent r = realm;
                Quietly("the orders of the enemy's lords", () =>
                {
                    foreach (MapEventParty p in me.PartiesOnSide(his))
                    {
                        string order = p.Party?.MobileParty == null ? null : Orders.ToolOf(p.Party.MobileParty);
                        if (order != null) (a.TheirOrders ?? (a.TheirOrders = new List<string>())).Add(Leader(p) + ": " + order);
                    }
                });
                // only where it lies: the battle room reads it, beside the game
                Quietly("the realm's plan", () => { if (r.Config.Workspace != null) a.PlanFolder = BattleField.Full(Path.Combine(r.Config.Workspace, "memory", Bridge.CampaignId)); });
            }
            Quietly("the battles that were undone", () => a.Undone = Undone(BattleSeat.FolderOf(my), a.Campaign));
            return a;
        }

        /// <summary>
        /// Who leads the side, where the battle is, and the names of what the realm's agent writes by its id (battle-talk.ids-named): places, living lords, and the spots around this battle,
        /// which have no name of their own.
        /// </summary>
        private static void Called(BattleAbout a, MapEvent me, Hero leader)
        {
            a.Leader = leader == null ? null : Names.Hero(leader);
            a.LeaderId = leader?.StringId;
            a.PlaceId = me.MapEventSettlement?.StringId;
            var names = new Dictionary<string, string>();
            foreach (Settlement s in Settlement.All) if (s != null && (s.IsTown || s.IsCastle || s.IsVillage)) names[s.StringId] = Names.Settlement(s);
            foreach (Hero h in Hero.AllAliveHeroes) if (h != null && h.IsLord) names[h.StringId] = Names.Hero(h);
            float x = me.Position.X, y = me.Position.Y;
            const double near = BattleWord.Near;
            for (int px = (int)Math.Ceiling(x - near); px <= x + near; px++)
                for (int py = (int)Math.Ceiling(y - near); py <= y + near; py++)
                    if (px >= 0 && py >= 0 && (px - x) * (px - x) + (py - y) * (py - y) <= near * near) names[Tools.Spots.Id(px, py)] = "the place of this battle";
            a.Names = names;
        }

        private static string Leader(MapEventParty p) => p.Party?.LeaderHero?.Name?.ToString() ?? p.Party?.Name?.ToString() ?? "?";

        /// <summary>Battles in the agent's memory that don't stand in the history of the save now played: they were undone by a load.</summary>
        private static List<string> Undone(string folder, string campaign)
        {
            var l = new List<string>();
            string state = Path.Combine(folder, "memory", campaign, "state.json");
            if (Bridge.History == null || !File.Exists(state)) return l;
            foreach (JToken b in JObject.Parse(File.ReadAllText(state))["battles"] as JArray ?? new JArray())
            {
                string name = (string)b["battle"];
                if (name == null || !DateTime.TryParseExact(name, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime wall)) continue;
                if (!Bridge.History.HoldsLine((string)b["load"], (double?)b["hours"] ?? double.NaN, wall.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))) l.Add(name);
            }
            return l;
        }
    }
}
