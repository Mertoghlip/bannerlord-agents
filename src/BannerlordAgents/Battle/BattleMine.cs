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
    /// from which one of my formations sees the enemy are marked on the field, without Claude and without moving anybody. At the next my lieutenant sees my side through it and answers
    /// me (IMySide; the talk's half is LieutenantBattle). At the last it carries out what I tell it to, through the book of whose men they are (BattleMyMen, BattleHandsMine).
    ///
    /// The first rule here: my men are mine. My own order always wins, at once; nothing moves without a word of mine; and whatever fails ends the talk and the lieutenant's orders,
    /// takes the marks away and leaves every formation with what it was told last.
    /// </summary>
    internal sealed class BattleMine : MissionLogic, IMySide
    {
        private const int ErrorsMost = 3;
        /// <summary>How often the sight lines of the spot I look at are looked up anew (s, by the clock on the wall): the enemy moves.</summary>
        private const double SightsEvery = 2;

        private readonly BattleOptions _opt;
        private MyLevel _level;
        private readonly BattleMyMen _men;
        private readonly BattleWatch _watch = new BattleWatch();
        /// <summary>The talk is on in this battle: it is told of each frame until it has been told of the end.</summary>
        private bool _talks;
        private Agent _me;
        /// <summary>Every body I have had in this battle: my camera mod lets me go on in another soldier's when I fall.</summary>
        private readonly HashSet<Agent> _bodies = new HashSet<Agent>();
        private int _n;
        private double _nextLook;
        private readonly BattleChannel _channel;
        private readonly BattleAbout _about;
        private readonly BattleMarkBook _book = new BattleMarkBook();
        private readonly InputKey[] _keys;
        private readonly Stopwatch _sinceFrame = new Stopwatch(), _sinceSights = new Stopwatch();
        private BattleMarksView _view;
        private BattleField _field;
        private BattleGround _ground;
        private BattleSiege _castle;
        /// <summary>Where my engines can stand, while I place my men before a siege.</summary>
        private BattleMachinePlaces _machines;
        private BattleSpotScene _spots;
        private BattleHands _hands;
        /// <summary>Orders that came while the men are still being placed: they are given when the fight begins.</summary>
        private readonly List<MyPart> _later = new List<MyPart>();
        private bool _fought, _fell, _hears, _ordered, _let;
        private string _failedElsewhere;
        /// <summary>The book was closed after an error at an answer; the battle's next frame gives the men back and counts it.</summary>
        private bool _shut;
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
            if (level >= MyLevel.Talk && !LieutenantBattle.Wanted()) { level = MyLevel.Marks; Log.Line(Who + ": no lieutenant serves in this game, so there are only the keys for spots"); }
            var mine = new BattleMine(o, level, BattleAgent.About(MapEvent.PlayerMapEvent, true, out _),
                new BattleChannel(DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture), o.Room, o.RoomFresh, BattleSeat.FolderOf(true), BattleSeat.StartOf(true), t => BattleAnswers.Read(t, true)));
            mission.AddMissionBehavior(mine);
            mine._view = BattleMarksView.Attach(mission, mine._book);
            if (level >= MyLevel.Talk) mine.Open();
            Diag.Event("battle", "my side attached", new { scene = mission.SceneName, battle = mine._channel.Battle, level = level.ToString() });
        }

        internal BattleMine(BattleOptions o, MyLevel level, BattleAbout about, BattleChannel channel)
        {
            _opt = o;
            _level = level;
            _men = new BattleMyMen(level);
            if (o.Problem != null) Log.Line(o.Problem);
            _keys = Read(o.Keys) ?? Read(BattleOptions.UsualKeys);
            _about = about;
            _channel = channel;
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
                Quietly("ending the lieutenant's orders", () => { if (!_shut) Stop("our own code failed"); LetGo(); });
                _shut = false;
                if (++_errors < ErrorsMost) return;
                _out = true;
                Quietly("ending the talk", () => TalkEnds(true));
                Quietly("saying so", () => LieutenantBattle.Say("Your lieutenant's part stays out of this battle after an error (" + what + ")." + (_level == MyLevel.Orders ? LieutenantBattle.YoursAgain : "")));
            }
        }


        /// <summary>
        /// Our own code failed while one order was carried out: only that order ends, and I am told which (battle-lieutenant.our-error). When it has failed too often in this battle, all of
        /// them end as after any other failure (battle-lieutenant.our-error-all): then this says no, and Guard has it.
        /// </summary>
        private bool Broke(string name, string said, Broken what, Exception e)
        {
            if (_errors + 1 >= ErrorsMost) return false;
            _errors++;
            Quietly("noting an error", () => Diag.Error(Who + ": the order \"" + said + "\"", e));
            Quietly("giving its formation back", () => _men.Failed(name, said, what, Mission.CurrentTime, what == Broken.Move ? _hands.Went : 0));
            return true;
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
            _field?.NewFrame();
            _seen = null;
            if (Mission.MainAgent != null) { _me = Mission.MainAgent; _bodies.Add(_me); }
            if (!_there) { if (Settled()) Stand(); else { Stopped(); if (_talks) Talk("a frame of the talk", () => LieutenantBattle.Tick(dt)); return; } }
            if (_field != null && !_field.Seat.Stands)
            {
                _out = true;
                _book.Clear();
                _men.Decided();
                _hands?.LetAll(false);   // whoever has these men now: not one of them is touched
                TalkEnds(true);
                Log.Line(Who + ": it is out, the sides were switched");
                return;
            }
            if (_channel.TakeTrouble() is string trouble) { Log.Line(Who + ": " + trouble); if (!BattleAgent.Here && BattleAgent.Untold(trouble)) Ui.Say(trouble, Colors.Yellow); }
            if (_spots != null && _channel.Take(out List<BattleCrossing> crossings))
            {
                foreach (BattleCrossing c in crossings) _spots.Keep(c, _ground);
                _book.Keep(crossings.SelectMany(BattleMarkBook.Of));
            }
            Pressed();
            if (_over) { TalkEnds(false); return; }
            if (_failedElsewhere != null) { string what = _failedElsewhere; _failedElsewhere = null; throw new InvalidOperationException("an error while " + what); }
            Orders();
            _asker.Frame(dt);
            Names();
            while (_channel.Found(out string id, out string text)) Found(id, text);
            if (_find != null && _sinceAsked.Elapsed.TotalSeconds > AnswerMost)
            {
                Ui.Say("No answer has come for " + _said + (_channel.RoomAlive ? "." : ": the battle room's program isn't there yet, or no more. Try once more in a moment."), Colors.Yellow);
                _find = null;
            }
            Sights();
            Look();
            Stopped();
            if (_talks) Talk("a frame of the talk", () => LieutenantBattle.Tick(dt));
        }

        /// <summary>No further answer comes in this battle: I am told without having to write to it (battle-safety.stop-told). Its men keep their orders; nothing of theirs is touched.</summary>
        private void Stopped()
        {
            if (!(_channel.TakeStopped() is BattleStop stop)) return;
            Log.Line(Who + ": it has stopped: " + stop.Why);
            while (_channel.Take(out BattleReply r)) _before.Enqueue(r);   // older ones first
            foreach (BattleReply r in _channel.CameWith) _before.Enqueue(r);
            if (_talks) Talk("saying that it has stopped", () => LieutenantBattle.Stopped(stop));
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

        private void Stand()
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
                    var castle = new BattleSiege(Mission, _field, _level >= MyLevel.Orders) { Given = f => _men.Has(_field.Name(f)), Commands = f => _field.Seat.Commands(f, _bodies), Guest = () => !_field.Own.IsPlayerGeneral };
                    if (!castle.Usable) return;
                    _field.Where = f => castle.Inside(f) ? "inside" : "outside";
                    _field.OnWall = castle.OnWall;
                    _field.Sides = castle.Tell;
                    _ground.GateSide = castle.GateSide;
                    _ground.Closed = castle.Closed(_ground.Joined = new List<int>());
                    castle.Search(_ground.Folder, _ground.Levels, _ground.Closed);
                    _ground.Things = castle.Things();
                    _castle = castle;
                    if (_level >= MyLevel.Orders) _machines = new BattleMachinePlaces(Mission);
                    _ground.Things = Things();
                });
            // nobody is asked while the battle loads: by this the battle room measures the crossings already now, and not when my first words come
            if (!siege) Quietly("handing over the field", () => _channel.Keep(BattleCrossings.Field, Json.Line(new { Frame = _field.Frame, Ground = _ground })));
            _spots = new BattleSpotScene(Mission, _field, () => !_field.Seat.Hidden);
            if (_castle != null) _castle.Spots = _spots.Stand;
            _asker = new BattleAsker(_field.Seat, _channel, _field, _spots, _ground, _castle) { Moment = () => Moment(true), Looked = _book.Looked, Lined = _book.Lined };
            if (_level >= MyLevel.Orders)
            {
                _hands = new BattleHands(Mission, _field) { Book = _men, Spots = _spots.Stand, Castle = _castle, Full = () => Seen(true), Broke = Broke };
                _field.Unreadable = _hands.Blame;
                _asker.Line = _hands.AskLine;
                if (_castle != null) _hands.Arrivals = new BattleArrivals();
                _field.Ordered = _hands.Ordered;
                Quietly("the orders I had it remember", Shelf);
                _field.Own.OnOrderIssued += Hand;
                _hears = true;
            }
            Ui.Say("Ctrl+" + _keys[0] + " marks spots from which the formation you have chosen sees the enemy, Ctrl+" + _keys[1] + " looks at the point in front of you, Ctrl+" + _keys[2] + " notes that a tool was wrong.", Colors.Cyan);
        }

        /// <summary>The castle's places are searched for beside the game; they are there some seconds later.</summary>
        private void Names()
        {
            if (_castle == null || _named || Mission.CurrentTime < _nextNames) return;
            _nextNames = Mission.CurrentTime + 0.5;
            _named = _castle.Found();
            _ground.Things = Things();
        }

        /// <summary>What stands and still works changes all the time, and a tower can be set down after the names were found: read anew at each look, and for each message.</summary>
        private void Fresh() { if (_castle != null) _ground.Things = Things(); }

        /// <summary>The castle's things, and before the siege the places for my engines.</summary>
        private List<BattleThing> Things()
        {
            List<BattleThing> l = _castle.Things();
            if (_machines != null) l.AddRange(_machines.Things());
            return l;
        }

        // ---------------------------------------------------------------- the keys

        private void Pressed()
        {
            // in fast forward the battle ticks several times for one picture, and each time the same key would count as pressed
            int picture = TaleWorlds.Engine.Utilities.EngineFrameNo;
            if (picture == _keysAt) return;
            _keysAt = picture;
            if (_view != null && _view.Photo) return;
            if (_talks && LieutenantBattle.BoxOpen) return;   // then every letter belongs to what I write
            if (!Input.IsKeyDown(InputKey.LeftControl) && !Input.IsKeyDown(InputKey.RightControl)) return;
            if (_level >= MyLevel.Talk && Input.IsKeyPressed(_keys[3]))
            {
                Stop("by your key");
                if (_level < MyLevel.Orders) Ui.Say("What you wanted to be told of is forgotten. At this step nobody is ordered by your lieutenant.", Colors.Cyan);
                return;
            }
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
            Fresh();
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
            _said = at.HasValue ? "the point you look at" : "spots for " + LieutenantNumbers.In(mine, Groups);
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

        // ---------------------------------------------------------------- the talk

        private void Open()
        {
            _talks = true;
            Talk("a battle opens", () => LieutenantBattle.Opened(this));
        }

        /// <summary>Every call to the talk goes through this: an error that comes out of it ends the talk and the lieutenant's orders, and nothing else.</summary>
        private void Talk(string what, Action a)
        {
            try { a(); }
            catch (Exception e)
            {
                _talks = false;
                Quietly("the battle's own speed", BattlePace.Off);
                Quietly("noting an error", () => Diag.Error(Who + ": the talk, " + what, e));
                Quietly("ending the lieutenant's orders", () => Stop("our own code failed"));
                Quietly("saying so", () => LieutenantBattle.Say("Your lieutenant can't be talked to for the rest of this battle: our own code failed." + (_level == MyLevel.Orders ? LieutenantBattle.YoursAgain : "")));
            }
        }

        /// <summary>Told once, whichever way it ends. left: I left it before it was decided.</summary>
        private void TalkEnds(bool left)
        {
            if (!_talks) return;
            _talks = false;
            Quietly("the talk's end", () => LieutenantBattle.Ended(_result ?? (_there ? BattleEnd.Left : "it was left while it was loading"), left));
            Quietly("the battle's own speed", BattlePace.Off);
        }

        /// <summary>Twice a second: who commands what, and what I wanted to be told of. What has happened to the lieutenant's orders goes on to me.</summary>
        private void Look()
        {
            if (_level < MyLevel.Talk) return;
            if (Due)
            {
                _nextLook = Mission.CurrentTime + _opt.LookEvery;
                WhoseMen();
                Fresh();
                if (_castle != null && _hands != null && Fight)
                {
                    foreach (string s in _castle.NobodyAlone()) _men.Note(s);
                    foreach (string s in _castle.GaveUp().Concat(_castle.OthersNow())) _men.Tell("broken", s);
                    foreach (string s in _castle.Waits(out List<string> goesOn).Concat(goesOn)) _men.Tell("broken", s);
                }
                if (_watch.Count > 0) foreach (string say in _watch.Look(Seen(_watch.LooksAtMen))) _men.Tell("asked", say);
            }
            foreach (MyTold told in _men.Told()) { MyTold x = told; if (_talks) Talk("telling me something", () => LieutenantBattle.Told(x)); }
        }

        /// <summary>It is time for a look; also when the battle's clock has begun anew.</summary>
        private bool Due => Mission.CurrentTime >= _nextLook || Mission.CurrentTime < _nextLook - 5;

        private BattleMoment _seen;
        private bool _seenMen;
        /// <summary>The field as it is in this frame, read once for all who look at it. men: with arrows, shields and morale.</summary>
        private BattleMoment Seen(bool men)
        {
            if (_seen == null || (men && !_seenMen)) { _seen = _field.Moment(men, true, null); _seenMen = men; }
            return _seen;
        }

        /// <summary>The formations I command go into the book, with my guards' among them.</summary>
        private void WhoseMen()
        {
            _ = Groups;   // looked at twice a second, so that one which is gone soon is remembered, too
            var mine = new List<string>();
            string guards = null;
            foreach (int s in _field.Seat.Places)
            {
                Formation f = _field.Of(s);
                try
                {
                    if (f.CountOfUnits == 0) { _field.Seat.Empty(f); continue; }
                    bool guard = _field.Seat.Guards(f);   // asked of each, so that it is remembered
                    if (!_field.Seat.Commands(f, _bodies)) continue;
                    string name = _field.Name(f);
                    mine.Add(name);
                    if (guards == null && guard) guards = name;
                }
                catch (Exception e) { if (_hands?.Blame(f, e) != true) throw; }
            }
            _men.Fight = Fight;
            _men.Field(_hands == null ? mine : mine.Concat(_hands.Making), guards);
        }

        // ---------------------------------------------------------------- my side, as the talk sees it (IMySide)

        public MyLevel Level => _level;
        public double Pace => _opt.Pace;
        public double Old => _opt.Old;
        public bool There => _there;
        public bool Fight => _there && Mission.IsDeploymentFinished && Mission.Mode != MissionMode.Deployment;
        public bool Over => _over || _finished || _out;
        public double T => Math.Round((double)(Mission?.CurrentTime ?? 0), 1);
        public BattleAbout About => _about;
        public BattleFrameOfReference Frame => _there ? _field.Frame : null;
        /// <summary>For a message: with the castle's things as they are now and what my engines could hit, in a copy of its own, because the message is written a little later.</summary>
        public BattleGround Ground
        {
            get
            {
                if (!_there) return null;
                if (_castle == null) return _ground;
                Fresh();
                BattleGround g = BattleAgent.Copy(_ground);
                Quietly("what my engines could hit", () => _castle.Hits(g.Things, Seen(false)));
                return g;
            }
        }
        public List<string> Given => _men.Given;
        private readonly Dictionary<string, int> _groups = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The order menu goes by a formation's place in the army, counted from one. A name is never given twice in a battle, so one that has gone keeps its number here.</summary>
        public IReadOnlyDictionary<string, int> Groups
        {
            get
            {
                if (_there && _field != null) for (int s = 0; s < 8; s++) if (_field.Names.Has(s) is string name) _groups[name] = s + 1;
                return _groups;
            }
        }
        public List<string> Since() => _men.Since();
        public string[] Keys => _keys.Select(k => k.ToString()).ToArray();
        public string Gone => _channel.RoomGone ? _channel.Dead ?? "its program gives no sign of life" : null;
        /// <summary>What came with a stop is read before it: a last answer still counts (battle-safety.last-answer).</summary>
        public bool Answer(out BattleReply r) { if (_before.Count == 0) return _channel.Take(out r); r = _before.Dequeue(); return true; }
        private readonly Queue<BattleReply> _before = new Queue<BattleReply>();
        public List<string> Mark(List<string> names) => _book.Show(names);
        public List<string> Marks => _there ? _book.Said(_field.Frame) : new List<string>();

        /// <summary>As my lieutenant sees it.</summary>
        public BattleMoment Moment(bool full)
        {
            BattleMoment m = _field.Moment(full, true, Doing);
            foreach (BattleFormation f in m.Own) f.By = _men.Has(f.Name) ? "you" : _field.Seat.Commands(_field.Of(f.Slot), _bodies) ? "me" : "another";
            return m;
        }

        public int Send(BattleWake w)
        {
            w.N = ++_n;
            w.Battle = _channel.Battle;
            _channel.Send(w);
            return w.N;
        }

        /// <summary>What a formation of mine is doing, by whoever's order.</summary>
        private string Doing(int slot)
        {
            if (_hands != null && _hands.Holds(slot)) return _hands.Doing(slot);
            Formation f = _field.Of(slot);
            string s;
            switch (f.GetReadonlyMovementOrderReference().OrderEnum)
            {
                case MovementOrder.MovementOrderEnum.Move: s = "go to " + BattleText.At(_field.FromMap(f.OrderPosition)); break;
                case MovementOrder.MovementOrderEnum.Charge: s = "charge"; break;
                case MovementOrder.MovementOrderEnum.ChargeToTarget: s = "charge" + (f.TargetFormation != null && _field.Seat.Sees(f.TargetFormation) ? " " + _field.Names.Theirs(f.TargetFormation.Team.TeamIndex, f.TargetFormation.Index, BattleField.Kind(f.TargetFormation)) : ""); break;
                case MovementOrder.MovementOrderEnum.Follow: s = "follow"; break;
                case MovementOrder.MovementOrderEnum.Advance: s = "advance"; break;
                case MovementOrder.MovementOrderEnum.FallBack: s = "fall back"; break;
                case MovementOrder.MovementOrderEnum.Retreat: s = "retreat"; break;
                case MovementOrder.MovementOrderEnum.Stop: s = "stop"; break;
                case MovementOrder.MovementOrderEnum.AttackEntity: s = "strike a thing"; break;
                case MovementOrder.MovementOrderEnum.FollowEntity: s = "work at a thing"; break;
                default: s = "no order"; break;
            }
            return s + (f.FiringOrder.OrderEnum == FiringOrder.RangedWeaponUsageOrderEnum.HoldYourFire ? ", not shooting" : "") + (f.IsAIControlled ? " (the game's AI leads it)" : "");
        }

        /// <summary>An answer of my lieutenant's. An error in here is this part's own: it never gets out into the talk, and what isn't given is said to be so.</summary>
        public MySideTaken Take(BattleAnswer a, double wordsAt)
        {
            var taken = new MySideTaken();
            if (_out || _shut) { taken.Refused.Add(_out ? "our own code has failed too often: no more orders are given in this battle" : "our own code has just failed: nothing of it is given"); return taken; }
            try { Take(a, wordsAt, taken); }
            catch (Exception e)
            {
                // the talk is in the middle of its own turn: the book is closed now, all else happens in the battle's next frame, where Guard counts it (Tick)
                Quietly("noting an error", () => Diag.Error(Who + ": taking an answer", e));
                Quietly("closing the book", () => Stop("our own code failed"));
                _shut = true;
                _failedElsewhere = "taking an answer";
                taken.Given.Clear();
                taken.Any = false;
                taken.Refused.Add("our own code failed at this answer: all its orders are over, and your formations are yours" + (_errors + 1 >= ErrorsMost ? "; no more orders are given in this battle" : ""));
            }
            return taken;
        }

        private MySideTaken Take(BattleAnswer a, double wordsAt, MySideTaken taken)
        {
            if (!_there) { taken.Refused.Add("the field is still loading: nothing can be ordered yet"); return taken; }
            WhoseMen();
            if (a == null) return taken;
            BattleMoment now = _field.Moment(false, true, null);
            MyPart p = _men.Take(a, wordsAt, now);
            foreach (BattleTell t in p.Tell) _watch.Add(t, Mission.CurrentTime);
            taken.Refused.AddRange(p.Refused);
            taken.Any = a.Take.Count > 0 && _men.Given.Count > 0;
            if (_hands == null) return taken;
            foreach (string n in p.Back) if (!p.Once.Contains(n)) _hands.Let(n, true);
            // what can be known now is said now; an order for a formation that the same answer makes is only looked at when its turn comes
            foreach (BattleOrder o in p.Orders.ToList())
            {
                if (p.Men.Any(m => BattleText.Same(m.To, o.Formation))) continue;
                string no = BattleCheck.Order(o, now, _ground);
                if (no == null) continue;
                p.Orders.Remove(o);
                taken.Refused.Add(o.Said + ": not given, " + no);
            }
            if (Fight && _castle != null)
                foreach (BattleEngineOrder e in p.Engines.ToList())
                    if (_castle.NotMine(e.Engine) is string others) { p.Engines.Remove(e); taken.Refused.Add(e.Said + ": not given, " + others); }
            int set = 0;
            foreach (BattlePlacing x in p.Place)
            {
                if (x.Machine != null)
                {
                    string cant = "our own code failed";
                    _hands.One(null, x.Machine, x.Said, () => cant = _machines == null ? "this is no siege with places for engines" : _machines.Put(x.Machine, x.At.Name));
                    if (string.IsNullOrEmpty(cant)) set++;
                    if (string.IsNullOrEmpty(cant)) taken.Given.Add(x.Said + (cant == null ? "" : BattleText.Same(x.Machine, BattleMachinePlaces.Nothing) ? " already" : ": it stands there already")); else taken.Refused.Add(x.Said + ": not done, " + cant);
                    _ground.Things = Things();
                    continue;
                }
                BattlePlacing place = x;
                _hands.One(x.Formation, x.Formation.Trim(), x.Said, () => { if (_hands.SetDown(place, now)) set++; });
                if (p.Once.Contains(x.Formation.Trim())) _hands.Let(x.Formation, false);
            }
            string when = Fight ? "" : ", when the fight begins";
            taken.Given.AddRange(p.Men.Select(m => m.Said + when).Concat(p.Orders.Select(o => o.Said + when)).Concat(p.Engines.Select(e => e.Said + when)));
            taken.Any |= p.Men.Count + p.Orders.Count + p.Engines.Count + set > 0;
            if (taken.Any) NotForComparing();
            foreach (string k in a.Keep)
                if (!_hands.Knows(k) && !p.Write.Any(w => BattleText.Same(w.Key, k))) taken.Refused.Add("\"" + k + "\" can't be remembered: no written order has that name");
            if (p.Men.Count + p.Orders.Count + p.Write.Count + p.Engines.Count == 0) return taken;
            if (Fight) _hands.TakeMine(p, Now, _ground);
            else
            {
                _later.Add(p);
                foreach (BattleMove m in p.Men) if (_field.By(m.To) == null) _hands.Making.Add(m.To.Trim());
            }
            return taken;
        }

        /// <summary>A battle in which the lieutenant gave an order says so in its recording, so that nobody counts it among the fights that measure the enemy's agent.</summary>
        private void NotForComparing()
        {
            if (_ordered) return;
            _ordered = true;
            Log.Line(Who + ": it gives orders in this battle, which therefore doesn't count for comparing the enemy's agent");
            if (!Settings.BattleRecord) return;
            var e = new BattleEvent { What = "note", T = T, Path = "lieutenant", Text = "my lieutenant gave orders in this battle: it doesn't count for comparing the enemy's agent" };
            Background.Post("the lieutenant's line in the recording", () => BattleLog.Add(e));
        }

        /// <summary>The written orders I had it remember in earlier battles of this campaign: a shelf of its own.</summary>
        private void Shelf()
        {
            string dir = System.IO.Path.Combine(BattleSeat.FolderOf(true), "memory", _about.Campaign ?? "test", "orders");
            if (!System.IO.Directory.Exists(dir)) return;
            foreach (string file in System.IO.Directory.GetFiles(dir, "*.json")) _hands.Keep(System.IO.Path.GetFileNameWithoutExtension(file), System.IO.File.ReadAllText(file), true);
        }

        /// <summary>The field for our own code: how orders are checked and carried out.</summary>
        private BattleMoment Now() => _field.Moment(false, true, null);

        /// <summary>For stones and arrow barrels (BattleSupplies): what the lieutenant's order for this formation is to work at; null for nothing.</summary>
        internal UsableMachine WorksAt(Formation f) => _hands?.WorksAt(f);

        /// <summary>One frame of the orders: what waits is given, the formations it has are looked over, and what became of it goes into the book.</summary>
        private void Orders()
        {
            if (_hands == null) return;
            _hands.GoBack();
            if (_let) LetGo();
            if (_fell) { _fell = false; _hands.TakeBack(_men.Fell()); }
            if (!Fight) { Told(); return; }
            if (!_fought)
            {
                _fought = true;
                WhoseMen();
                foreach (MyPart p in _later) _hands.TakeMine(p, Now, _ground);
                _later.Clear();
            }
            _hands.Work(false);
            bool look = Due;
            if (look && (_watch.LooksAtMen || _hands.LooksAtMen)) Seen(true);
            // before any rule changes an order: the men were counted at the places of the orders that stand now
            if (look && _castle != null) _hands.Arriving(Seen(false));
            if (look) _hands.Lines(Seen(false));
            _hands.WatchMine(() => Seen(false), _ground, look);
            Told();
        }

        /// <summary>After a stop, or an error of ours: nothing is held any more, and men under a written order stand where they are. Only in the battle's own turn.</summary>
        private void LetGo()
        {
            _let = false;
            Exception e = _hands?.LetAll(true);
            if (e != null) Diag.Error(Who + ": a step of giving my formations back", e, true);
        }

        private void Told()
        {
            foreach (string line in _hands.TakeTold()) if (BattleHands.Failed(line)) _men.Tell("refused", line); else _men.Note(line);
        }

        /// <summary>A line I drew (BattleShaped) is an order of my hand like any other.</summary>
        internal void Drawn(List<Formation> formations)
        {
            var l = new MBList<Formation>();
            foreach (Formation f in formations) l.Add(f);
            if (_hears) Hand(OrderType.Move, l, _field.Own.PlayerOrderController);
        }

        /// <summary>
        /// Every order given through a team's order menu comes by here at that moment, after the formations have it; the AI's own can come from another thread and are passed over. Mine
        /// ends whatever the lieutenant had for that formation. Nothing of the formation is touched here.
        /// </summary>
        private void Hand(OrderType type, MBReadOnlyList<Formation> formations, OrderController controller, params object[] p)
        {
            if (_finished || _hands == null || controller == null || controller != _field.Own.PlayerOrderController) return;
            try
            {
                List<Formation> l = (formations ?? new MBReadOnlyList<Formation>()).Concat((p ?? new object[0]).OfType<Formation>()).Where(f => f != null && f.Team == _field.Own && _field.Seat.Has(f.Index)).Distinct().ToList();
                if (l.Count == 0) return;
                UsableMachine at = (p ?? new object[0]).OfType<UsableMachine>().FirstOrDefault();
                if (at != null) _hands.Click(at);
                // for the garrison a click on a ladder is only a march to it: nobody is sent to push it off, and those who were go back into their ranks
                if (at is SiegeLadder && _field.Own.Side == BattleSideEnum.Defender) at = null;
                foreach (Formation f in l) _hands.Let(f.Index, false, at);
                List<string> names = l.Select(f => _field.Name(f)).ToList(), had = names.Where(_men.Has).ToList();
                _men.Hand(names, Mission.CurrentTime);
                if (type != OrderType.HoldFire) foreach (string n in had) { string stays = _hands.Stays(n); if (stays.Length > 0) _men.Tell("hand", n + ":" + stays, n); }
            }
            catch (Exception e)
            {
                Quietly("noting an error", () => Diag.Error(Who + ": an order of mine", e));
                _failedElsewhere = "hearing an order of mine";   // in the battle's next frame everything it has is mine again
            }
        }

        public void Stop(string why)
        {
            _watch.Clear();
            if (_level < MyLevel.Orders) return;
            _later.Clear();
            _men.Stop(why, Mission?.CurrentTime ?? 0);
            _let = true;   // the book is closed at once; the men are only touched in the battle's own turn, and this can come from outside it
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
        public string Wrong(string words, string spot, bool right)
        {
            try
            {
                string name = "note-" + (_notes + 1).ToString("000", CultureInfo.InvariantCulture);
                BattleMoment now = _field?.Frame == null ? null : _field.Moment(true, true, Doing);
                // the question of the spot it is about; without one the newest, also when nothing came of it
                MyMark about = _book.By(spot);
                bool newest = about == null || ReferenceEquals(about.Asked, _book.Newest);
                _channel.Keep(name + ".json", Json.Line(new
                {
                    At = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), T = Math.Round((double)Mission.CurrentTime, 1), Right = right, Words = words, Spot = spot,
                    Question = about?.Asked ?? _book.Newest, Answer = about?.Rows ?? _book.NewestRows, First = newest ? _book.First : null, FirstAnswer = newest ? _book.FirstRows : null, Marks = _book.Shown, About = _about, Frame = _field?.Frame, Ground = _ground, Moment = now, Camera = _view?.Camera(), Recording = BattleLog.File
                }));
                _notes++;
                return name;
            }
            catch (Exception e) { Diag.Swallowed(Who + ": a note", e); return null; }
        }

        private void Noted(string name) => Ui.Say(name == null ? "The note could not be written." : "Noted as " + name + ": this was wrong. Tell the battle chat afterwards what it was.", name == null ? Colors.Yellow : Colors.Cyan);

        // ---------------------------------------------------------------- the end

        public override void OnAgentRemoved(Agent affected, Agent affector, AgentState state, KillingBlow blow) => Quietly("a man's end", () =>
        {
            if (_finished) return;
            if (affected != null && affected == _me) _fell = true;   // the game now gives all my formations to its AI: in the battle's next frame the lieutenant's are taken back
            _field?.Removed(affected, state, blow.IsMissile, affector != null && affector != affected);
        });
        public override void OnScoreHit(Agent affected, Agent affector, WeaponComponentData weapon, bool blocked, bool engine, in Blow blow, in AttackCollisionData hit, float hp, float distance, float difficulty)
        {
            if (!blocked && affector != null && affector != affected && _field != null && !_finished) _field.Hit(affected, engine);
        }
        public override void OnAgentFleeing(Agent affected) => Quietly("a man's flight", () => { if (!_finished) _field?.Flees(affected); });

        public override void OnMissionResultReady(MissionResult r)
        {
            Quietly("the battle's result", () => _result = BattleEnd.Said(r, true, _field?.Own?.Side == BattleSideEnum.Attacker));
            _over = true;
            Quietly("taking the marks away", _book.Clear);
            Quietly("no more orders", () => { _men.Decided(); _watch.Clear(); _later.Clear(); _hands?.LetAll(false); });
        }

        protected override void OnEndMission() => Finish();
        public override void OnMissionStateFinalized() => Finish();
        public override void OnRemoveBehavior() { Finish(); base.OnRemoveBehavior(); }

        private void Finish()
        {
            if (_finished) return;
            Quietly("ending the talk", () => TalkEnds(!_over));
            _finished = true;
            BattleSiege.Walls = null;
            Quietly("hearing no more orders of mine", () => { if (_hears) { _hears = false; _field.Own.OnOrderIssued -= Hand; } });
            Quietly("the battle's own speed", BattlePace.Off);
            Quietly("taking the marks away", _book.Clear);
            Quietly("the end's word", () =>
            {
                _channel.Send(new BattleOver { T = Math.Round((double)(Mission?.CurrentTime ?? 0), 1), Result = !_there ? "it was left while it was loading" : _result ?? BattleEnd.Left, Recording = BattleLog.File });
                _channel.Close();
            });
        }
    }
}
