using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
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
    /// My own side of a battle I fight, for my lieutenant (contract battle-lieutenant): the tools the enemy's agent has, turned round. At the first step it only shows: by a key, spots
    /// from which one of my formations sees the enemy are marked on the field, without Claude and without moving anybody.
    ///
    /// The first rule here: my men are mine. Nothing in this file gives an order, and whatever fails takes the marks away and leaves the battle as it is.
    /// </summary>
    internal sealed class BattleMine : MissionLogic
    {
        private const int ErrorsMost = 3;
        /// <summary>How often the sight lines of the spot I look at are looked up anew (s, by the clock on the wall): the enemy moves.</summary>
        private const double SightsEvery = 2;

        private readonly BattleOptions _opt;
        private readonly MyLevel _level;
        private readonly BattleChannel _channel;
        private readonly BattleAbout _about;
        private readonly BattleMarkBook _book = new BattleMarkBook();
        private readonly InputKey[] _keys;
        private readonly Stopwatch _sinceFrame = new Stopwatch(), _sinceSights = new Stopwatch();
        private BattleMarksView _view;
        private BattleField _field;
        private BattleGround _ground;
        private BattleSiege _castle;
        private BattleSpotScene _spots;
        private BattleAsker _asker;
        private DeploymentMissionController _deployment;
        private int _settled, _errors, _finds, _notes;
        private bool _there, _over, _out, _finished, _named;
        private string _find, _said, _result;
        private bool _add;
        private double _nextNames;
        private int _keysAt = -1;
        private readonly Stopwatch _sinceAsked = new Stopwatch();
        /// <summary>So long I wait for the battle room's answer to a question of my keys before I am told that none has come (s).</summary>
        private const double AnswerMost = 8;

        private const string Who = "my lieutenant in this battle";

        // ---------------------------------------------------------------- the door from SubModule

        /// <summary>The battle's parts are being put together: mine joins when it is switched on and this is a battle for it.</summary>
        internal static void Attach(Mission mission)
        {
            if (mission == null || Campaign.Current == null || MapEvent.PlayerMapEvent == null || mission.GetMissionBehavior<DefaultBattleMissionAgentSpawnLogic>() == null) return;
            BattleOptions o = BattleOptions.Load();
            if (o.Lieutenant == MyLevel.Off) return;
            MyLevel level = o.LevelIn(BattleAgent.KindOf(MapEvent.PlayerMapEvent, mission));
            if (level == MyLevel.Off) { Log.Line(Who + ": it stays out of a battle of this kind"); return; }
            var mine = new BattleMine(o, level);
            mission.AddMissionBehavior(mine);
            mine._view = BattleMarksView.Attach(mission, mine._book);
            Diag.Event("battle", "my side attached", new { scene = mission.SceneName, battle = mine._channel.Battle, level = level.ToString() });
        }

        private BattleMine(BattleOptions o, MyLevel level)
        {
            _opt = o;
            _level = level;
            if (o.Problem != null) Log.Line(o.Problem);
            _keys = Read(o.Keys) ?? Read(BattleOptions.UsualKeys);
            _about = BattleAgent.About(MapEvent.PlayerMapEvent, true, out _);
            _channel = new BattleChannel(DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture), o.Room, o.RoomFresh, BattleSeat.FolderOf(true), BattleSeat.StartOf(true), t => BattleAnswers.Read(t, true));
        }

        private static InputKey[] Read(string[] names)
        {
            var l = new List<InputKey>();
            foreach (string n in names) { if (!Enum.TryParse(n, true, out InputKey k) || !Enum.IsDefined(typeof(InputKey), k)) { Log.Line(Who + ": the game has no key called \"" + n + "\"; the usual four stand"); return null; } l.Add(k); }
            return l.ToArray();
        }

        // ---------------------------------------------------------------- when something fails

        private static void Quietly(string what, Action a)
        {
            try { a(); }
            catch (Exception e) { try { Diag.Swallowed(Who + ": " + what, e); } catch { } }
        }

        /// <summary>Everything the game calls here goes through this. After a few errors my side's part is out for this battle.</summary>
        private void Guard(string what, Action a)
        {
            if (_out || _finished) return;
            try { a(); }
            catch (Exception e)
            {
                Quietly("noting an error", () => Diag.Error(Who + ": " + what, e));
                Quietly("taking the marks away", _book.Clear);
                if (++_errors < ErrorsMost) return;
                _out = true;
                Quietly("saying so", () => Ui.Say("My lieutenant's part stays out of this battle after an error (" + what + ").", Colors.Yellow));
            }
        }

        // ---------------------------------------------------------------- the battle's frames

        public override void OnMissionTick(float dt)
        {
            float wall = _sinceFrame.IsRunning ? (float)Math.Min(0.25, _sinceFrame.Elapsed.TotalSeconds) : 0f;
            _sinceFrame.Restart();
            Guard("a frame of the battle", () => Tick(wall));
        }

        private void Tick(float dt)
        {
            if (!_there) { if (Settled()) There(); else return; }
            if (_field != null && !_field.Seat.Stands) { _out = true; _book.Clear(); Log.Line(Who + ": it is out, the sides were switched"); return; }
            Keys();
            if (_over) return;
            _asker.Frame(dt);
            Names();
            while (_channel.Found(out string id, out string text)) Found(id, text);
            if (_find != null && _sinceAsked.Elapsed.TotalSeconds > AnswerMost)
            {
                Ui.Say("No answer has come for " + _said + (_channel.RoomAlive ? "." : ": the battle room's program isn't there yet, or no more. Try once more in a moment."), Colors.Yellow);
                _find = null;
            }
            Sights();
        }

        /// <summary>Both armies are set down and have stood there for a moment, so that places can be read.</summary>
        private bool Settled()
        {
            if (_field == null) _field = new BattleField(Mission, BattleSeat.My(Mission));
            if (!_field.BothThere) return false;
            if (_deployment == null) _deployment = Mission.GetMissionBehavior<DeploymentMissionController>();
            if (_deployment != null && !_deployment.TeamSetupOver && !Mission.IsDeploymentFinished) return false;
            if (++_settled < 3) return false;
            _field.Refresh();
            return true;
        }

        private void There()
        {
            _there = true;
            bool siege = Mission.IsSiegeBattle;
            _field.SetFrame(siege);
            _ground = _field.Ground();
            _about.Siege = siege;
            Quietly("the kind of ground", () => { if (Mission.HasValidTerrainType) _about.Terrain = Mission.TerrainType.ToString().ToLowerInvariant(); });
            if (siege)
                Quietly("the castle's names", () =>
                {
                    var castle = new BattleSiege(Mission, _field, false);
                    if (!castle.Usable) return;
                    _field.Where = f => castle.Inside(f) ? "inside" : "outside";
                    _ground.Closed = castle.Closed(_ground.Joined = new List<int>());
                    castle.Search(_ground.Folder, _ground.Levels, _ground.Closed);
                    _ground.Things = castle.Things();
                    _castle = castle;
                });
            _spots = new BattleSpotScene(Mission, _field, () => !_field.Seat.Hidden);
            _asker = new BattleAsker(_field.Seat, _channel, _field, _spots, _ground, _castle) { Moment = () => _field.Moment(true, true, null), Looked = _book.Looked };
            Ui.Say("Ctrl+" + _keys[0] + " marks spots from which the formation you have chosen sees the enemy, Ctrl+" + _keys[1] + " looks at the point in front of you, Ctrl+" + _keys[2] + " notes that a tool was wrong.", Colors.Cyan);
        }

        /// <summary>The castle's places are searched for beside the game; they are there some seconds later.</summary>
        private void Names()
        {
            if (_castle == null || _named || Mission.CurrentTime < _nextNames) return;
            _nextNames = Mission.CurrentTime + 0.5;
            _named = _castle.Found();
            _ground.Things = _castle.Things();
        }

        // ---------------------------------------------------------------- the keys

        private void Keys()
        {
            // in fast forward the battle ticks several times for one picture, and each time the same key would count as pressed
            int picture = TaleWorlds.Engine.Utilities.EngineFrameNo;
            if (picture == _keysAt) return;
            _keysAt = picture;
            if (_view != null && _view.Photo) return;
            if (!Input.IsKeyDown(InputKey.LeftControl) && !Input.IsKeyDown(InputKey.RightControl)) return;
            if (Input.IsKeyPressed(_keys[2])) { Noted(Wrong(null, _book.Chosen?.Name, false)); return; }
            if (_over) return;
            if (Input.IsKeyPressed(_keys[0])) { if (_book.Shown.Count > 0) _book.Clear(); else Ask(null); }
            else if (Input.IsKeyPressed(_keys[1]))
            {
                if (_view != null && _view.Point(out Vec3 at)) Ask(at);
                else Ui.Say("There is no ground at the point you look at.", Colors.Yellow);
            }
        }

        /// <summary>A question for spots without Claude: for the formation I have chosen, against the enemy nearest to it. at: this one place instead of a search round the formation.</summary>
        private void Ask(Vec3? at)
        {
            if (_channel.RoomGone) { Ui.Say("No spots can be looked for: " + (_channel.Dead ?? "the battle room's program gives no sign of life") + ".", Colors.Yellow); return; }
            if (_field.Seat.Hidden) { Ui.Say("While you place your men as the attacker the game hides the enemy from you, so no spots can be measured against them. They can once the fight begins.", Colors.Yellow); return; }
            Formation f = Chosen();
            if (f == null) { Ui.Say("You have no formation with men in it.", Colors.Yellow); return; }
            BattleMoment m = _field.Moment(false, true, null);
            string mine = _field.Names.Own(f.Index, BattleField.Kind(f));
            BattleFormation me = m.OwnBy(mine), near = Nearest(m, me, null), bows = Nearest(m, me, "archers") ?? Nearest(m, me, "horse archers");
            if (me == null || near == null) { Ui.Say("No enemy formation stands on the field.", Colors.Yellow); return; }
            var q = new Dictionary<string, object> { ["see"] = near.Name, ["for"] = mine };
            if (bows != null) q["hidden_from"] = bows.Name;
            if (at.HasValue) q["at"] = "the point"; else q["around"] = mine;
            _find = "k" + ++_finds;
            _add = at.HasValue;
            _said = at.HasValue ? "the point you look at" : "spots for " + mine;
            _channel.Find(_find, new Dictionary<string, object>
            {
                ["id"] = _find, [at.HasValue ? "check" : "find"] = q, ["point"] = at.HasValue ? new[] { Math.Round(at.Value.x, 1), Math.Round(at.Value.y, 1), Math.Round(at.Value.z, 1) } : null,
                ["about"] = _about, ["frame"] = _field.Frame, ["ground"] = _ground, ["moment"] = m
            });
            _sinceAsked.Restart();
            Ui.Say("Looking at " + _said + ", against " + near.Name + ".", Colors.Cyan);
        }

        /// <summary>The first formation I have chosen; with none chosen my archers, else my largest.</summary>
        private Formation Chosen()
        {
            Formation f = Mission.PlayerTeam?.PlayerOrderController?.SelectedFormations?.FirstOrDefault(x => x != null && x.CountOfUnits > 0 && x.Team == _field.Own && x.Index < 8);
            if (f != null) return f;
            List<Formation> all = Enumerable.Range(0, 8).Select(_field.Of).Where(x => x.CountOfUnits > 0).ToList();
            return all.FirstOrDefault(x => BattleField.Kind(x) == "archers") ?? all.OrderByDescending(x => x.CountOfUnits).FirstOrDefault();
        }

        private static BattleFormation Nearest(BattleMoment m, BattleFormation me, string kind)
            => me?.At == null ? null : m.Theirs.Where(t => t.At != null && t.Men > 0 && (kind == null || t.Kind == kind)).OrderBy(t => BattlePlaces.Gap(me, t)).FirstOrDefault();

        /// <summary>The battle room is done with a question of mine: what the game saw meanwhile is marked, and when there is nothing to mark, the words say why.</summary>
        private void Found(string id, string text)
        {
            if (id != _find) return;   // I have asked anew, or was told that no answer came
            _find = null;
            if (!_book.ShowFound(id, _add)) { Ui.Say((text ?? "Nothing was found.").Split('\n')[0], Colors.Yellow); return; }
            int n = _book.Shown.Count(m => m.Spot);
            Ui.Say(_book.Last.Count == 0 ? (text ?? "").Split('\n')[0] : n + (n == 1 ? " spot is" : " spots are") + " marked. Ctrl+" + _keys[0] + " takes the marks away.", Colors.Cyan);
        }

        // ---------------------------------------------------------------- the sight lines of the spot I look at

        private void Sights()
        {
            MyMark m = _book.Chosen;
            if (m == null || m.Asked == null) { _book.SightsOf = null; return; }
            if (ReferenceEquals(m, _book.SightsOf) && _sinceSights.Elapsed.TotalSeconds < SightsEvery) return;
            _sinceSights.Restart();
            SpotAim aim = m.Asked.See.FirstOrDefault();
            if (aim == null) return;
            List<double[]> targets = aim.Name != null ? _spots.Men(aim.Name, m.Asked.Points)?.Select(t => t.Breast).ToList() : aim.Points.Select(p => Up(p, SpotCheck.PointBreast)).ToList();
            if (m.Eyes == null)
            {
                double eye = _spots.Eyes(m.Asked.For);
                m.Eyes = m.Stands.Select(p => _spots.Ground(p)).Where(p => p != null).Select(p => Up(p, eye > 0 ? eye : SpotCheck.PointEyes)).ToList();
            }
            List<double[]> eyes = m.Eyes.Count > 0 ? m.Eyes : _spots.Men(m.Name, 6)?.Select(x => x.Eyes).ToList();
            _book.Sights = targets == null || eyes == null || targets.Count == 0 || eyes.Count == 0 ? new List<MySight>() : BattleMarkBook.Between(eyes, targets, _spots.Gets);
            _book.SightsOf = m;
        }

        private static double[] Up(double[] p, double by) => new[] { p[0], p[1], p[2] + by };

        // ---------------------------------------------------------------- "this was wrong"

        /// <summary>The moment is kept with all that belongs to the last question; null when it couldn't be.</summary>
        internal string Wrong(string words, string spot, bool right)
        {
            try
            {
                string name = "note-" + (_notes + 1).ToString("000", CultureInfo.InvariantCulture);
                BattleMoment now = _field?.Frame == null ? null : _field.Moment(true, true, null);
                _channel.Keep(name + ".json", Json.Line(new
                {
                    At = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), T = Math.Round((double)Mission.CurrentTime, 1), Right = right, Words = words, Spot = spot,
                    Question = _book.Question, Answer = _book.Rows, Marks = _book.Shown, About = _about, Frame = _field?.Frame, Ground = _ground, Moment = now, Camera = _view?.Camera(), Recording = BattleLog.File
                }));
                _notes++;
                return name;
            }
            catch (Exception e) { Diag.Swallowed(Who + ": a note", e); return null; }
        }

        private void Noted(string name) => Ui.Say(name == null ? "The note could not be written." : "Noted as " + name + ": this was wrong. Tell the battle chat afterwards what it was.", name == null ? Colors.Yellow : Colors.Cyan);

        // ---------------------------------------------------------------- the end

        public override void OnAgentRemoved(Agent affected, Agent affector, AgentState state, KillingBlow blow) => Quietly("a man's end", () => { if (!_finished) _field?.Removed(affected, state); });
        public override void OnAgentFleeing(Agent affected) => Quietly("a man's flight", () => { if (!_finished) _field?.Flees(affected); });

        public override void OnMissionResultReady(MissionResult r)
        {
            Quietly("the battle's result", () => _result = r == null ? null : r.PlayerVictory ? "you won" : r.PlayerDefeated ? "they won" : r.EnemyRetreated ? "they retreated" : r.BattleState.ToString());
            _over = true;
            Quietly("taking the marks away", _book.Clear);
        }

        protected override void OnEndMission() => Finish();
        public override void OnMissionStateFinalized() => Finish();
        public override void OnRemoveBehavior() { Finish(); base.OnRemoveBehavior(); }

        private void Finish()
        {
            if (_finished) return;
            _finished = true;
            Quietly("taking the marks away", _book.Clear);
            Quietly("the end's word", () =>
            {
                _channel.Send(new BattleOver { T = Math.Round((double)(Mission?.CurrentTime ?? 0), 1), Result = !_there ? "it was left while it was loading" : _result ?? "it was left before it was decided", Recording = BattleLog.File });
                _channel.Close();
            });
        }
    }
}
