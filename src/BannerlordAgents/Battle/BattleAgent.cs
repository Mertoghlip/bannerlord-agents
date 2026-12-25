using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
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
        private sealed class Early { public MissionState State; public BattleOptions Options; public BattleChannel Channel; public BattleAbout About; public readonly Stopwatch Since = Stopwatch.StartNew(); }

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
        private readonly Stopwatch _sinceOpened, _sinceField = new Stopwatch();
        private BattleField _field;
        private BattleHands _hands;
        private BattleDesk _desk;
        private BattleGround _ground;
        private BattleSiege _castle;
        private string _groundSent;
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
            _current = agent;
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
            BattleAbout about = About(me, out RealmAgent realm);
            if (realm == null && !o.AnyEnemy && !o.Trial) { Log.Line("the battle agent stays out of this battle: " + (about.Realm ?? "the enemy") + " has no agent (battle_any_enemy = off)"); return null; }
            var e = new Early { State = state, Options = o, About = about };
            if (o.Trial) return e;
            e.Channel = new BattleChannel(DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture), o.Room, o.RoomFresh);
            Send(e.Channel, new BattleWake { N = 1, Battle = e.Channel.Battle, Kind = "opening", Asks = "nothing", About = about, Why = { "a battle opens; the field is being loaded" } });
            return e;
        }

        /// <summary>By the campaign's word, as a battle opens. The mission itself doesn't know yet what kind it is while its parts are put together: it is told a moment later.</summary>
        private static BattleKind KindOf(MapEvent me, Mission mission)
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
            _sinceOpened = e.Since;
            _lead = new BattleLead(_opt.WaitSeconds, HoldMost, MenMost, ErrorsMost, LostMost);
        }

        // ---------------------------------------------------------------- the way back

        /// <summary>
        /// The army goes back to the game's AI, and the loading picture is let go of. Works from any state, also a half-built one, and never throws. Whether the agent may lead
        /// again after its next answer is for BattleLead to say.
        /// </summary>
        private void GiveBack(bool led, string more = null)
        {
            Quietly("letting the battle run on", LetGo);
            Quietly("handing the army back", () =>
            {
                Exception e = _hands?.Release();
                if (e != null) Diag.Error("the battle agent: a step of handing the army back", e, true);
            });
            Quietly("saying that the army is back", () =>
            {
                string why = _lead.Why + (more == null ? "" : " (" + more + ")") + (_lead.Out ? "; it stays out of this battle" : "");
                Log.Line("the battle agent: the enemy's army " + (led ? "is back under" : "stays under") + " the game's AI: " + why);
                Record("given back", why);
                if (led || _lead.Out) Ui.Say("The enemy army " + (led ? "is back under" : "stays under") + " the game's AI: " + why, Colors.Yellow);
            });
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

        public override void OnMissionTick(float dt)
        {
            // by the clock on the wall: in fast forward the battle's own time runs ahead of the pictures
            _dt = _sinceFrame.IsRunning ? (float)Math.Min(0.25, _sinceFrame.Elapsed.TotalSeconds) : 0f;
            _sinceFrame.Restart();
            Guard("a frame of the battle", Tick);
        }


        private void Tick()
        {
            if (Input.IsKeyPressed(InputKey.Delete) && (Input.IsKeyDown(InputKey.LeftControl) || Input.IsKeyDown(InputKey.RightControl))) { GiveBack(_lead.MyKey()); return; }
            if (_failedElsewhere != null) { string what = _failedElsewhere; _failedElsewhere = null; GiveBack(_lead.Error(what)); return; }
            if (_field != null && Mission.PlayerEnemyTeam != _field.Own) { GiveBack(_lead.Back("the sides were switched", true)); return; }
            if (_lead.Decided) return;
            Replies();
            switch (_stage)
            {
                case Stage.Opening: if (Settled()) Field(); break;
                case Stage.Field:
                case Stage.Ready:
                    if (_planWake < 0 && _trial == null && !Mission.IsDeploymentFinished) Ask();
                    if (_settleLeft > 0 && --_settleLeft == 0) { _stage = Stage.Ready; LetGo(); }
                    if (_paused && _sinceField.Elapsed.TotalSeconds > _opt.WaitSeconds + 5) LetGo();
                    if (Mission.IsDeploymentFinished && Mission.Mode != MissionMode.Deployment && !_paused) Begin();
                    break;
                case Stage.Fight: Fight(); break;
            }
            Asks();
        }

        /// <summary>Both armies are set down and have stood there for a moment, so that places can be read.</summary>
        private bool Settled()
        {
            if (_field == null) _field = new BattleField(Mission);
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
                Quietly("the walls that are breached", () => _ground.Closed = _castle.Closed(_ground.Joined = new List<int>()));
                _castle.Search(_ground.Folder, _ground.Levels, _ground.Closed);
                _ground.Things = _castle.Things();
            }
            _spots = new BattleSpotScene(Mission, _field, () => _stage == Stage.Fight);
            if (_castle != null) _castle.Spots = _spots.Stand;
            _hands = new BattleHands(Mission, _field) { MayForm = _opt.Form, Castle = _castle, Spots = _spots.Stand };
            _desk = new BattleDesk(_opt.LeastGap, _opt.QuietMost, _opt.Silence, _opt.LostShare);
            _hands.Emptied = _desk.Emptied;
            _hands.Carried = Carried;
            _hands.Full = () => _field.Moment(true, _stage == Stage.Fight, null);
            Quietly("the agent's own orders", Shelf);
            Quietly("the kind of ground", () => { if (Mission.HasValidTerrainType) _about.Terrain = Mission.TerrainType.ToString().ToLowerInvariant(); });
            _about.Siege = siege;
            // in a siege the trial tries places too: their names are found while the picture is up, and it takes them as they come
            if (_opt.Trial) _trial = new BattleTrial(_field, _hands, _spots, _ground, _castle);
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
            Send(_channel, new BattleWake
            {
                N = _planWake, Battle = _channel.Battle, Kind = "field", T = _shown.T, Asks = "plan", About = _about, Frame = _field.Frame, Ground = _ground, Moment = _shown,
                Why = { "the field is loaded and both armies stand on it" + (Placing ? "; the loading waits for your places and your plan" : "; the fight begins with your answer or before it") }
            });
        }

        /// <summary>The written orders the agent keeps from earlier battles of this campaign (contract battle-after).</summary>
        private void Shelf()
        {
            string dir = Path.Combine(BattleOptions.Folder, "memory", _about.Campaign ?? "test", "orders");
            if (_trial != null || !Directory.Exists(dir)) return;
            foreach (string file in Directory.GetFiles(dir, "*.json")) _hands.Keep(Path.GetFileNameWithoutExtension(file), File.ReadAllText(file), true);
        }

        /// <summary>The first plan is there. While the picture is up the men are set down; an answer that comes later sets nobody down, and its places are marches when the fight begins.</summary>
        private void Plan(BattleAnswer a)
        {
            _plan = a;
            NoPlaces(a);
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
            Marches(_plan);
            _hands.Take(_plan, Now, _ground);
            _plan = null;
        }

        /// <summary>
        /// Nobody leads for the agent, and why: on the screen and in the log, so that a battle without it never looks like one with it. again: also when the reason was told before.
        /// </summary>
        private void Idle(bool again)
        {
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
            _hands.TakeOver();
            Record("leads", null);
            if (_trial == null) Ui.Say("The agent commands the enemy army.", Colors.Yellow);   // the trial says itself what it does
        }

        /// <summary>Places that came too late to set men down become marches, for the formations that got no order in the same answer. With placing switched off they are left out.</summary>
        private void Marches(BattleAnswer a)
        {
            NoPlaces(a);
            foreach (BattlePlacing p in a.Place)
                if (!a.Orders.Any(o => BattleText.Same(o.Formation, p.Formation)))
                    a.Orders.Add(new BattleOrder { Formation = p.Formation, Do = "go", At = p.At, Face = p.Face, Width = p.Width, Fit = p.Fit, Shape = p.Shape });
        }

        private void NoPlaces(BattleAnswer a)
        {
            if (_opt.Place || a.Place.Count == 0) return;
            _hands?.Tell("placing is switched off: your places were left out");
            a.Place = new List<BattlePlacing>();
        }

        private BattleMoment Now() => _field.Moment(false, _stage == Stage.Fight, null);

        private void Fight()
        {
            _hands.Work(false);
            _trial?.Frame(_dt);
            double t = Mission.CurrentTime;
            bool look = t >= _nextLook;
            if (_hands.Leads) _hands.Watch(Now, _ground, look);
            if (!look) return;
            _nextLook = t + _opt.LookEvery;
            if (_trial != null) { _trial.Look(t); return; }
            if (_channel.RoomGone) { if (_lead.Leads) GiveBack(_lead.RoomGone(), _channel.Dead); else Idle(false); }
            // nobody commands and a formation still has its AI off: that must never be, whatever led to it, and whether or not the program is there
            if (!_lead.Leads && !_hands.Busy && _hands.Orphans()) GiveBack(_lead.Back("a formation was left without a commander", false));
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
            if (_castle != null) { things.AddRange(_castle.Causes()); _castle.Found(); _ground.Things = _castle.Things(); }
            List<string> why = _desk.Look(now, things);
            if (why == null) return;
            for (int i = 0; i < why.Count; i++) if (why[i].EndsWith(" is gone", StringComparison.Ordinal)) why[i] += _field.Fate(why[i].Substring(0, why[i].Length - 8));
            now = _field.Moment(true, true, _hands.Doing);
            _fightWake = ++_n;
            var w = new BattleWake
            {
                N = _fightWake, Battle = _channel.Battle, Kind = _shown == null || _shown.Theirs.All(f => f.At == null) ? "fight" : "event", T = now.T, Asks = "orders", Frame = _field.Frame, Moment = now,
                Why = why, Last = _hands.TakeTold(), Changes = BattleDesk.Changes(_shown, now)
            };
            if (_anew) { w.Kind = "fight"; w.About = _about; w.Ground = Copy(_ground); w.Changes.Clear(); _anew = false; }
            if (_castle != null)
            {
                string stands = States(_ground);
                if (stands != _groundSent) w.Ground = Copy(_ground);
                _groundSent = stands;
            }
            _shown = now;
            Send(_channel, w);
            _desk.Sent(t);
            Record("wake " + w.N, string.Join("; ", why));
            if (w.Last.Count > 0) Record("what became of the last answer", string.Join("; ", w.Last));
        }

        /// <summary>The castle as it stands now, in one line: sent again when it has changed.</summary>
        private static string States(BattleGround g) => string.Join("|", g.Things.Select(t => t.Name + ":" + t.State + ":" + t.Crew + ":" + (t.Hp.HasValue ? (int)(t.Hp.Value * 10) : -1)));
        private static BattleGround Copy(BattleGround g) => new BattleGround { Scene = g.Scene, Folder = g.Folder, Levels = g.Levels, Points = g.Points, Closed = g.Closed, Joined = g.Joined, Edge = g.Edge, Zone = g.Zone, Siege = g.Siege, X = g.X, Y = g.Y, Ax = g.Ax, Ay = g.Ay, Things = g.Things };

        // ---------------------------------------------------------------- what comes from the battle room

        private void Replies()
        {
            if (_channel == null) return;
            while (_channel.Take(out BattleReply r))
            {
                bool ok = r.Ok && r.Answer != null;
                Record("answer " + r.N, ok ? string.Join("; ", r.Answer.Men.Select(m => m.Said).Concat(r.Answer.Place.Select(p => p.Said)).Concat(r.Answer.Orders.Select(o => o.Said)).Concat(r.Answer.Faults.Select(f => "not understood: " + f))) : "none: " + r.Why);
                _noAnswer = !ok ? r.Why ?? "no answer came" : r.Answer.Leads ? null : r.Answer.Faults.Count > 0 ? "nothing in its answer could be read (" + r.Answer.Faults[0] + ")" : "it has given no order yet";
                if (!ok && r.Last) { GiveBack(_lead.Back("no further answer comes in this battle, " + r.Why, true)); return; }
                if (r.N == _planWake && _stage < Stage.Fight)
                {
                    if (!ok) _hands.Tell("your last answer didn't arrive: " + r.Why);
                    Plan(ok ? r.Answer : new BattleAnswer());
                    continue;
                }
                if (r.N == _fightWake) _desk.Answered(Mission.CurrentTime);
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
                Marches(r.Answer);
                _hands.Take(r.Answer, Now, _ground);
            }
        }

        /// <summary>The agent asks to see the field, or one of its formations man by man, while it writes.</summary>
        private void Asks()
        {
            if (_channel == null || _hands == null) return;
            if (_check != null)
            {
                if (!Late(_checkAt)) { Check(); return; }
                _check = null; _checkTold = null;   // the game stood still meanwhile, and nobody waits for it any more
            }
            BattleAsk a;
            do if (!_channel.Take(out a)) return; while (Late(a.At));
            if (_stage == Stage.Fight) _desk.Asked(Mission.CurrentTime);
            if (a.Spots != null)
            {
                try { Question(a); }
                catch (Exception e) { _check = null; Trouble(e); Told(); }
                return;
            }
            BattleMoment m = _field.Moment(true, _stage == Stage.Fight, _hands.Doing);
            _channel.Send(a, m, a.What == "formation" ? _field.ManByMan(_field.By(a.Name)) : null);
        }

        // ---------------------------------------------------------------- the question for spots

        /// <summary>The share of a frame that sight lines may take while the battle is seen, and under the loading picture (ms).</summary>
        internal const double SightMs = 1.0, SightMsLoading = 5.0;
        /// <summary>Where the game runs slower than 40 pictures a second a millisecond in each would take too long: then a twenty-fifth of the picture's time, up to what the loading allows.</summary>
        internal static double Share(float dt) => Math.Min(SightMsLoading, Math.Max(SightMs, 40.0 * dt));
        private float _dt;
        private readonly Stopwatch _sinceFrame = new Stopwatch();
        private BattleSpotScene _spots;
        private SpotCheck _check;
        private BattleSpotsTold _checkTold;
        private readonly Stopwatch _checkTime = new Stopwatch();

        private DateTime _checkAt;
        /// <summary>The battle room waits six seconds at most for an answer.</summary>
        private static bool Late(DateTime at) => (DateTime.UtcNow - at).TotalSeconds > 6;

        private void Trouble(Exception e)
        {
            Diag.Swallowed("the battle agent: a question for spots", e);
            _checkTold.Spots = null;
            _checkTold.Why = "the game could not look at it (" + e.Message + ")";
        }

        /// <summary>The formations are told as they are now; the places named with the question are looked at in the next frames (Check).</summary>
        private void Question(BattleAsk a)
        {
            _spots.TakeWays();   // what a dropped question had counted
            _checkTold = new BattleSpotsTold { Id = a.Id };
            _checkAt = a.At;
            _checkTold.Moment = _field.Moment(true, _stage == Stage.Fight, _hands.Doing);
            double eye = 0;
            if (a.Spots.For != null)
            {
                _checkTold.For = _spots.Whom(a.Spots.For);
                if (_checkTold.For == null) { _checkTold.Why = "there is no formation called \"" + a.Spots.For + "\" with men in it"; Told(); return; }
                eye = _checkTold.For.Eye;
            }
            else if (a.Spots.From != null) _checkTold.From = _spots.Whom(a.Spots.From);
            _check = new SpotCheck(a.Spots, _spots, eye, _spots.NextName);
        }

        /// <summary>A frame's share of the open question. An error in it is the question's alone: the army is not given back for it.</summary>
        private void Check()
        {
            try
            {
                double most = _pictureGone ? Share(_dt) : SightMsLoading;
                _checkTime.Restart();
                bool done = _check.Step(() => _checkTime.Elapsed.TotalMilliseconds < most);
                _checkTold.Ms += _checkTime.Elapsed.TotalMilliseconds;
                _checkTold.Frames++;
                if (!done) return;
                foreach (SpotRow r in _check.Rows) { if (_castle != null && r.No == null && r.At != null) r.Inside = _castle.InsideCastle(_spots.Of(r.At)); _spots.Keep(r, _ground); }
                _checkTold.Spots = _check.Rows; _checkTold.Reach = _check.Reach; _checkTold.Lines = _check.Lines; _checkTold.Why = _check.Why;
            }
            catch (Exception e) { Trouble(e); }
            _check = null;
            Told();
        }

        private void Told()
        {
            BattleSpotsTold t = _checkTold;
            _checkTold = null;
            t.Ms = Math.Round(t.Ms, 2);
            _channel.Send(t);
            if (t.Spots == null || t.Spots.Count == 0) return;
            string line = t.Spots.Count + " places looked at with " + t.Lines + " sight lines, " + t.Ms.ToString(CultureInfo.InvariantCulture) + " ms in " + t.Frames + " frames; " + _spots.TakeWays();
            Log.Line("the battle agent: a question for spots: " + line);
            Record("spots", line);
        }

        // ---------------------------------------------------------------- the end

        public override void OnAgentRemoved(Agent affected, Agent affector, AgentState state, KillingBlow blow) => Hear("a man's end", () => _field?.Removed(affected, state));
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

        /// <summary>The battle is decided: the agent no longer leads, and the game does with the men what it likes.</summary>
        public override void OnMissionResultReady(MissionResult r)
        {
            Quietly("the battle's result", () => _result = r == null ? null : r.PlayerVictory ? "they won" : r.PlayerDefeated ? "you won" : r.EnemyRetreated ? "you retreated" : r.BattleState.ToString());
            Guard("the battle's end", Decided);
        }

        private void Decided()
        {
            if (_lead.Decided) return;
            bool led = _lead.Decide();
            if (_hands == null) return;
            _trial?.Decided();
            Exception e = led || _hands.Orphans() ? _hands.Release() : null;
            if (e != null) Diag.Error("the battle agent: a step of handing the army back at the end", e, true);
        }

        protected override void OnEndMission() => Finish();
        public override void OnMissionStateFinalized() => Finish();
        public override void OnRemoveBehavior() { Finish(); base.OnRemoveBehavior(); }

        private const string LeftLoading = "it was left while it was loading";

        private void Finish()
        {
            if (_finished) return;
            Quietly("letting go at the end", LetGo);
            BattleMoment last = null;
            Quietly("the last look", () => last = _field?.Frame == null || Mission == null ? _shown : _field.Moment(false, true, null));
            _finished = true;
            Quietly("the end's word", () =>
            {
                if (_channel == null) return;
                if (_stage == Stage.Opening) _channel.Send(new BattleOver { Result = LeftLoading });
                else _channel.Send(new BattleOver { T = Math.Round((double)(Mission?.CurrentTime ?? 0), 1), Result = _result ?? "it was left before it was decided", Recording = BattleLog.File ?? _recording, Moment = last });
                _channel.Close();
            });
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

        /// <summary>What the campaign knows of the battle as it opens. realm: the agent of the realm whose lord leads the enemy; null when there is none.</summary>
        private static BattleAbout About(MapEvent me, out RealmAgent realm)
        {
            BattleSideEnum mine = me.PlayerSide, his = mine == BattleSideEnum.Attacker ? BattleSideEnum.Defender : BattleSideEnum.Attacker;
            IFaction faction = me.GetMapEventSide(his)?.LeaderParty?.MapFaction;
            realm = faction is Kingdom k ? Agents.Of(k.StringId) : null;
            if (realm != null && (!realm.On || realm.Config.IsLieutenant)) realm = null;
            var a = new BattleAbout
            {
                Kind = me.IsSiegeAssault ? "storm of a castle or town" : me.IsSiegeAmbush ? "ambush from inside a besieged place" : me.IsSallyOut ? "sally from a besieged place" : me.IsSiegeOutside ? "battle at a siege camp" : me.IsRaid ? "battle at a village" : "field battle",
                Side = his == BattleSideEnum.Attacker ? "attacker" : "defender",
                Realm = faction?.Name?.ToString(),
                Place = me.MapEventSettlement?.Name?.ToString(),
                Date = Text.When(CampaignTime.Now.ToHours),
                Hours = CampaignTime.Now.ToHours,
                Campaign = Bridge.CampaignId,
                Load = Bridge.LoadId,
                Siege = me.IsSiegeAssault || me.IsSiegeAmbush,
                OwnMen = me.GetNumberOfInvolvedMen(his),
                TheirMen = me.GetNumberOfInvolvedMen(mine)
            };
            foreach (MapEventParty p in me.PartiesOnSide(his)) a.Lords.Add(new BattleLord { Name = Leader(p), Men = p.HealthyManCountAtStart });
            foreach (MapEventParty p in me.PartiesOnSide(mine)) a.TheirLords.Add(new BattleLord { Name = Leader(p), Men = p.HealthyManCountAtStart });
            if (realm != null)
            {
                RealmAgent r = realm;
                Quietly("the orders of the enemy's lords", () =>
                {
                    foreach (MapEventParty p in me.PartiesOnSide(his))
                    {
                        string order = p.Party?.MobileParty == null ? null : Orders.ToolOf(p.Party.MobileParty);
                        if (order != null) (a.TheirOrders ?? (a.TheirOrders = new List<string>())).Add(Leader(p) + ": " + order);
                    }
                });
                Quietly("the realm's plan", () =>
                {
                    string plan = r.Config.Workspace == null ? null : Path.Combine(r.Config.Workspace, "memory", Bridge.CampaignId, "notes.md");
                    if (plan != null && File.Exists(plan)) a.PlanFile = plan;
                });
            }
            Quietly("the battles that were undone", () => a.Undone = Undone(a.Campaign));
            return a;
        }

        private static string Leader(MapEventParty p) => p.Party?.LeaderHero?.Name?.ToString() ?? p.Party?.Name?.ToString() ?? "?";

        /// <summary>Battles in the agent's memory that don't stand in the history of the save now played: they were undone by a load.</summary>
        private static List<string> Undone(string campaign)
        {
            var l = new List<string>();
            string state = Path.Combine(BattleOptions.Folder, "memory", campaign, "state.json");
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
