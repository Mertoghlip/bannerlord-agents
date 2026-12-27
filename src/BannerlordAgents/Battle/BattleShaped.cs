using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Shape = TaleWorlds.MountAndBlade.ArrangementOrder.ArrangementOrderEnum;

namespace BannerlordAgents.Battle
{
    /// <summary>What the men at our places were told last to face, by an order of its own.</summary>
    internal enum ShapedTold { Nothing, Enemy, Way }

    /// <summary>A line for one formation, worked out but not given yet.</summary>
    internal sealed class ShapedPart
    {
        internal Formation F;
        internal ShapedAsk Ask;
        internal ShapedResult Plan;
        /// <summary>It is the line they stand along already, turned, in another spacing or for whoever is there now: a shooting place that is still one stays its man's.</summary>
        internal bool Same;
        /// <summary>Worked out before the castle, or the inner edge beside it, was looked through.</summary>
        internal bool Blind;
        /// <summary>What its men were told to face last, and the direction, if it was one.</summary>
        internal ShapedTold Told;
        internal Vec2 Faces = Vec2.Invalid;
    }

    /// <summary>A line that is worked out bit by bit, one formation after the other: what was asked of it, and how far it has got.</summary>
    internal sealed class ShapedSketch
    {
        internal readonly List<ShapedPart> Parts = new List<ShapedPart>();
        internal IList<Formation> Of;
        internal List<List<double[]>> Shares;
        internal List<ShapedPlace> Taken;
        internal List<double[]> Line;
        internal ShapedSide Side;        // which way they look, settled for all of it; null: one formation has it alone
        internal double[] Look, From;
        internal string Edge;
        internal int Next;
    }

    /// <summary>
    /// Shaped formation (contract battle-shaped): a formation stands along a line I drew, or an agent named, bends and all, and in a siege scatter gives each archer a place with a free
    /// shot. The places come from src/Common/Shaped*.cs, the game's men keep their files and ranks (ShapedHeld, ShapedDoors); this is the battle's own part: it gives the order, looks after
    /// the men, and reads the castle beside the game. Whatever fails ends it for this battle: every formation goes back to the game's own places, and the game's drag and scatter go on.
    /// </summary>
    internal sealed class BattleShaped : MissionLogic
    {
        /// <summary>Between two formations that share a line (m), as in the game's own drag.</summary>
        internal const double Gap = 1.5;
        /// <summary>The most time a frame that is spent on looking a castle through and on scatters (ms); while I draw, twice as much goes to the drawing.</summary>
        private const double FrameMost = 2;
        /// <summary>What drawing may take of a picture (ms), with everything of ours in it.</summary>
        internal const double DrawMost = 2 * FrameMost;
        /// <summary>So long an order of my own hand may hold up a picture (ms): with several formations the rest get their places in the next one.</summary>
        internal const double MyMost = 15;
        /// <summary>How often the men of a held formation are looked after (s of battle).</summary>
        private const float LookEvery = 0.5f;
        /// <summary>A line of one rank is stretched anew over those who are left once so many of its men are gone.</summary>
        private const double Thinned = 0.85;

        private readonly BattleOptions _opt;
        private readonly Stopwatch _clock = new Stopwatch();
        // the game's second thread looks at these two: only under the lock on the first
        private readonly HashSet<Formation> _asked = new HashSet<Formation>(ShapedDoors.Same.One), _stopped = new HashSet<Formation>(ShapedDoors.Same.One);
        private readonly Dictionary<Formation, float> _later = new Dictionary<Formation, float>(ShapedDoors.Same.One), _anew = new Dictionary<Formation, float>(ShapedDoors.Same.One), _looked = new Dictionary<Formation, float>(ShapedDoors.Same.One);
        private readonly HashSet<Formation> _heard = new HashSet<Formation>(ShapedDoors.Same.One), _due = new HashSet<Formation>(ShapedDoors.Same.One);
        private ShapedScene _scene;
        private ShapedView _view;
        private volatile ShapedCastle _read;
        private ShapedCastle _castle;
        private OrderController _orders;
        private bool _begun, _out, _giving;
        private volatile bool _reads;
        private double _castleMs, _worst, _ms, _beside, _screen, _seen;
        private int _frames;
        private readonly List<Step> _next = new List<Step>();
        private readonly List<Share> _shares = new List<Share>();
        private bool _full, _own;
        private object _march;

        private const string What = "shaped formation";

        /// <summary>This battle's; null when it is switched off, has failed, or no battle runs.</summary>
        internal static BattleShaped Now { get; private set; }

        private BattleShaped(BattleOptions o) { _opt = o; }

        /// <summary>The battle's parts are being put together: this joins every battle in which I can give orders.</summary>
        internal static void Attach(Mission mission)
        {
            Now = null;
            ShapedDoors.Clear();
            if (mission == null || mission.GetMissionBehavior<MissionCombatantsLogic>() == null) return;
            BattleOptions o = BattleOptions.Load();
            if (!o.Shaped && !o.Scatter || !ShapedDoors.Install()) return;
            var ours = new BattleShaped(o);
            mission.AddMissionBehavior(ours);
            if (o.Shaped && ShapedMenu.Install()) ours._view = ShapedView.Attach(mission, ours);
            if (o.Scatter) ShapedDoors.Scattered = ours.Scattered;
            ShapedMenu.Key();
            Now = ours;
        }

        // ---------------------------------------------------------------- the battle's frames

        public override void OnMissionTick(float dt)
        {
            if (_out) return;
            // what the screen's part of the drawing has taken since our last turn counts as well
            _seen = _screen;
            _screen = 0;
            try
            {
                if (ShapedDoors.Broke(out string what, out Exception why)) { Fail(what, why); return; }
                if (!_begun && !Begin()) return;
                _clock.Restart();
                _beside = 0;
                _full = Gave && !_own;   // by an agent's order since our last turn
                Gave = false;
                foreach (ShapedHeld h in ShapedDoors.All.ToList()) { After(h); if (_out) return; }
                Noted();
                if (_out) return;
                Shared();
                if (_out) return;
                Forget();
                Castle();
                ScatterOne();
                _own = Gave;
                double ms = _clock.Elapsed.TotalMilliseconds + _seen;
                _ms += ms; _frames++; _worst = Math.Max(_worst, ms);
                _draws.Now += _seen;
                foreach (Load l in new[] { _draws, _gives, _lays }) l.Picture();
            }
            catch (Exception e) { Fail("a frame of the battle", e); }
        }

        /// <summary>One kind of our work, for the log: its worst picture (ms), and in how many it took more than drawing may.</summary>
        private sealed class Load
        {
            private readonly string _name;
            private double _worst;
            private int _over;
            internal double Now;                       // in this picture so far
            internal Load(string name) { _name = name; }
            internal void Picture() { _worst = Math.Max(_worst, Now); if (Now > DrawMost) _over++; Now = 0; }
            public override string ToString() => _name + " " + N(_worst) + " ms (" + _over + ")";
        }
        private readonly Load _draws = new Load("drawing"), _gives = new Load("giving"), _lays = new Load("laying anew");
        private Load _load;

        /// <summary>Counts what this takes. A part of something larger counts there: the places that are given to a line laid anew belong to laying it anew.</summary>
        private T Timed<T>(Load l, Func<T> work)
        {
            if (_load != null) return work();
            _load = l;
            double from = _clock.Elapsed.TotalMilliseconds;
            try { return work(); }
            finally { l.Now += _clock.Elapsed.TotalMilliseconds - from; _load = null; }
        }

        /// <summary>This much of my drawing is done in the battle's own turn.</summary>
        internal void Drawn(Action work) => Timed(_draws, () => { work(); return true; });

        /// <summary>What all this has taken, for the log at the battle's end.</summary>
        private string Times() => N(_ms / _frames) + " ms a frame, " + N(_worst) + " at most, over " + _frames + " frames; the worst frame for " + _draws + ", " + _gives + ", " + _lays + ", in brackets how many took it more than " + N(DrawMost) + " ms";

        /// <summary>The screen's part has taken so long (ms).</summary>
        internal void Took(double ms) => _screen += ms;

        /// <summary>There is still time in this picture, of so much for all of ours together (ms).</summary>
        internal bool Time(double most) => _clock.Elapsed.TotalMilliseconds + _seen < most;

        /// <summary>Something else of ours waits for a turn: an agent's word, a share of a line, a scatter, or the castle that isn't looked through yet.</summary>
        internal bool Waits { get { lock (_asked) return _next.Exists(s => !s.Mine) || _shares.Count > 0 || _asked.Count > 0 || Reading; } }

        /// <summary>
        /// A formation has got its places in this frame. Sharing them out takes longest of all, so outside an order of my own hand it is one formation a frame at most, whoever gives them: an
        /// agent's orders wait for the next frame as well (battle-shaped.frame-time).
        /// </summary>
        internal bool Gave { get; set; }
        private bool Full => _full || Gave;

        /// <summary>
        /// What is said in the screen's turn is only noted there and done in the battle's own next one: until then the game's second thread may be sorting the very men (battle-shaped.own-turn).
        /// what: said if it fails; f: whose men it is about, null for nobody's; mine: said by my own hand.
        /// </summary>
        internal void Next(string what, Action now, Formation f, bool mine = false)
        {
            if (_out) return;
            // what an agent said before about the same men doesn't come after my word
            if (mine && f != null) _next.RemoveAll(s => !s.Mine && s.F == f);
            _next.Add(new Step { What = what, Now = now, F = f, Mine = mine });
        }
        private sealed class Step { internal string What; internal Action Now; internal Formation F; internal bool Mine; }

        /// <summary>My own word is carried out in this very turn, as far as it doesn't hold up the picture. An agent's waits for a frame in which nobody else has got his places.</summary>
        private void Noted()
        {
            bool any = false;
            while (!_out && _next.Find(s => s.Mine) is Step n)
            {
                if (any && _clock.Elapsed.TotalMilliseconds > MyMost) return;
                any = true;
                Do(n);
            }
            while (!_out && _next.Count > 0 && !Full && (!any || _clock.Elapsed.TotalMilliseconds < FrameMost)) { any = true; Do(_next[0]); }
        }

        private void Do(Step n)
        {
            _next.Remove(n);
            try { n.Now(); }
            catch (Exception e) { Fail(n.What, e); }
        }

        /// <summary>A formation's new share of the line it stands along, because another one has joined it there.</summary>
        private sealed class Share { internal ShapedPart Part; internal Shape Shape; internal List<double[]> Line; internal Action Then; }

        /// <summary>That share is laid in one of the next frames, each formation in one of its own; the last word about it counts. then: once it is laid.</summary>
        internal void Later(ShapedPart p, Shape shape, Action then)
        {
            _shares.RemoveAll(s => s.Part.F == p.F);
            if (!_out && On(p.F) is ShapedHeld now) _shares.Add(new Share { Part = p, Shape = shape, Line = now.Ask.Line, Then = then });
        }

        private void Shared()
        {
            while (!_out && !Full && _shares.Count > 0)
            {
                Share s = _shares[0];
                _shares.RemoveAt(0);
                // another order has come meanwhile, or I have drawn another line
                if (!(On(s.Part.F) is ShapedHeld was) || !ReferenceEquals(was.Ask.Line, s.Line) || !was.Stands(false)) continue;
                Give(new List<ShapedPart> { s.Part }, s.Shape);
                if (ReferenceEquals(On(s.Part.F), was)) continue;
                s.Then();
                Retold(was);
                Relaid?.Invoke(s.Part.F);
            }
        }

        /// <summary>What the men of this line were told to face by an order of its own stands on the one that has taken its place.</summary>
        internal void Retold(ShapedHeld was) { if (was.Told != ShapedTold.Nothing) Faces(was.F, was.Told == ShapedTold.Way ? was.Faces : (Vec2?)null); }

        private bool Begin()
        {
            if (Mission.PlayerTeam == null || Mission.Scene == null) return false;
            _begun = true;
            if (Mission.IsNavalBattle) { Gone(); return false; }   // on decks nothing of this is known
            _orders = Mission.PlayerTeam.PlayerOrderController;
            if (_orders != null) _orders.OnOrderIssued += Heard;
            _scene = new ShapedScene(Mission);
            if (!Mission.IsSiegeBattle && !Mission.IsSallyOutBattle) return true;
            string folder = BattleField.SceneFolder(Mission.SceneName), levels = Mission.SceneLevels;
            if (folder == null) { Log.Line(What + ": no files of this castle are found, so its walls are ground like any other"); return true; }
            var joined = new List<int>();
            _reads = true;
            List<int> closed = BattleGroundSurvey.ShutGround(Mission.ActiveMissionObjects, joined).ToList();
            new Thread(() =>
            {
                string fault = null;
                var t = Stopwatch.StartNew();
                try { _read = ShapedCastle.Read(folder, levels, closed, out fault); }
                catch (Exception e) { fault = e.Message; }
                if (_read == null) _reads = false;   // nothing comes any more
                Log.Line(What + ": " + (fault != null ? "the castle's shooting places: " + fault : "the castle's ground was read in " + N(t.Elapsed.TotalSeconds) + " s, " + _read.Offered + " places to look out from"));
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "castle stations" }.Start();
            return true;
        }

        /// <summary>The sight lines of the castle's places, a little in each frame.</summary>
        private void Castle()
        {
            if (_castle == null) _castle = _read;
            if (_castle == null || _castle.Ready && _castle.Want(Nothing)) return;
            bool was = _castle.Ready;
            double from = _clock.Elapsed.TotalMilliseconds;
            _scene.For(Mission.PlayerTeam, false);
            if (_castle.Work(_scene, () => _clock.Elapsed.TotalMilliseconds < FrameMost) && !was) Log.Line(What + ": the castle has " + _castle.Stations.Count + " shooting places; " + _castle.Lines + " sight lines took " + N((_castleMs + _clock.Elapsed.TotalMilliseconds - from) / 1000) + " s of the battle's frames");
            _castleMs += _clock.Elapsed.TotalMilliseconds - from;
        }

        private static readonly List<double[]> Nothing = new List<double[]>();

        /// <summary>
        /// The places beside a line that look into the yard are only looked through once somebody draws there; for at most so long in this frame, however many lines ask (ms), the rest in the
        /// frames that follow. True: nothing beside it is left to look at.
        /// </summary>
        internal bool Beside(List<double[]> line, double most = FrameMost)
        {
            if (_castle == null || _castle.Want(line)) return true;
            most -= _beside;
            if (most <= 0) return false;
            var t = Stopwatch.StartNew();
            // what is seen from a place holds for the whole battle, so not only for the ground on which I may place my men now
            Team own = _scene.Whose;
            _scene.For(own ?? Mission.PlayerTeam, false);
            _castle.Work(_scene, () => t.Elapsed.TotalMilliseconds < most && !_castle.Want(Nothing));
            _beside += t.Elapsed.TotalMilliseconds;
            if (own != null) _scene.For(own);
            return _castle.Want(line);
        }

        /// <summary>The castle's shooting places, once all of them are looked through; null before that and where there is no castle.</summary>
        internal ShapedCastle Stations => _castle != null && _castle.Ready ? _castle : null;
        /// <summary>The castle is still being read or looked through.</summary>
        internal bool Reading => _reads && Stations == null;
        /// <summary>Lines can be drawn and given in this battle.</summary>
        internal bool Lines => _begun && !_out && _opt.Shaped;
        internal TaleWorlds.Engine.WorldPosition At(ShapedPlace p) => _scene.Of(p);

        protected override void OnEndMission()
        {
            base.OnEndMission();
            if (_frames > 0) Log.Line(What + ": " + Times());
            Gone();
        }

        private void Gone()
        {
            _out = true;
            foreach (Formation f in _heard) try { f.OnBeforeMovementOrderApplied -= Moved; } catch (Exception e) { Diag.Swallowed(What + ": letting go", e); }
            _heard.Clear();
            if (_orders != null) _orders.OnOrderIssued -= Heard;
            _orders = null;
            _next.Clear();
            _shares.Clear();
            Relaid = null;
            Sighted = null;
            ShapedDoors.Clear();
            if (Now == this) Now = null;
        }

        /// <summary>From here on the game has everything back, for this battle.</summary>
        internal void Fail(string what, Exception e)
        {
            if (_out) return;
            List<ShapedHeld> had = ShapedDoors.All.ToList();
            Gone();
            try { Diag.Error(What + ": " + what, e); } catch { }
            foreach (ShapedHeld h in had) try { Own(h); } catch (Exception x) { Diag.Swallowed(What + ": giving a formation its own places back", x); }
            try { _view?.Close(); } catch (Exception x) { Diag.Swallowed(What + ": closing its flags", x); }
            Ui.Say("Shaped formation stays out of this battle after an error (" + what + "). The game's own drag and scatter work as always.", Colors.Yellow);
        }

        private static string N(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);

        // ---------------------------------------------------------------- a line for one or more formations

        /// <summary>What a formation asks of a line in this spacing: its men, who of them shoots, and how far apart they stand.</summary>
        internal static ShapedAsk Of(Formation f, Shape shape, bool onFoot = false)
        {
            bool mounted = !onFoot && f.CalculateHasSignificantNumberOfMounted && f.RidingOrder.OrderEnum != RidingOrder.RidingOrderEnum.Dismount;
            int spacing = ArrangementOrder.GetUnitSpacingOf(shape), shoots = 0;
            float wide = Formation.GetDefaultUnitDiameter(mounted);
            foreach (Agent a in f.GetUnitsWithoutDetachedOnes()) if (Shoots(a)) shoots++;
            return new ShapedAsk
            {
                Men = f.CountOfUnitsWithoutDetachedOnes, Shooters = shoots, Mounted = mounted,
                Across = Formation.GetDefaultUnitInterval(mounted, spacing) + wide, Deep = Formation.GetDefaultUnitDistance(mounted, spacing) + wide
            };
        }

        private static bool Shoots(Agent a) { BattleField.Kit k = BattleField.Has(a); return k.Bow && k.Arrows > 0; }

        /// <summary>
        /// The places along a line, for the formations side by side in the order given, each as much of it as it has men. Nobody is moved. look: which way they shall look, null for towards
        /// the field; from: where I stand; edge: "inner" or "outer" on a wall, null for the nearer one. most: the time for the places beside it that look into the yard; what isn't done by then
        /// comes later (Blind). onFoot: this one dismounts with the same order; whoever has done so already is known by his riding order.
        /// </summary>
        internal List<ShapedPart> Work(IList<Formation> formations, List<double[]> line, Shape shape, double[] look, double[] from, string edge, double most = FrameMost, Formation onFoot = null)
        {
            return Timed(_gives, () =>
            {
                ShapedSketch s = Sketch(formations, line, shape, look, from, edge, most, onFoot);
                More(s);
                return s.Parts;
            });
        }

        /// <summary>The same, begun: who stands along it, and which piece of the line is whose. The places come with More.</summary>
        internal ShapedSketch Sketch(IList<Formation> formations, List<double[]> line, Shape shape, double[] look, double[] from, string edge, double most = FrameMost, Formation onFoot = null)
        {
            var s = new ShapedSketch { Of = formations, Line = line, Look = look, From = from, Edge = edge };
            if (_out || !_begun || formations.Count == 0 || line == null || line.Count < 2) return s;
            bool blind = !Beside(line, most) || Reading;
            foreach (Formation f in formations) s.Parts.Add(new ShapedPart { F = f, Ask = Of(f, shape, f == onFoot), Blind = blind });
            s.Parts.RemoveAll(p => p.Ask.Men == 0);
            s.Shares = s.Parts.Count == 1 ? new List<List<double[]>> { line } : ShapedFiles.Share(line, s.Parts.Select(p => p.Ask.Men * p.Ask.Across).ToList(), Gap);
            s.Taken = Taken(formations, true);
            return s;
        }

        /// <summary>Goes on with it, and says whether it is whole. known: the ground as it was asked before, with the time of this turn; null: all of it at once.</summary>
        internal bool More(ShapedSketch s, ShapedMemory known = null) => Timed(_gives, () => Goes(s, known));

        private bool Goes(ShapedSketch s, ShapedMemory known)
        {
            if (_out || s.Next >= s.Parts.Count) return true;
            if (s.Side == null || s.Side.Walls != (Stations != null)) s.Side = Settled(s);
            _scene.For(s.Of[0].Team);
            // the ground they stand on along a line stays theirs with the enemy on it: it mustn't open where he pushes
            _scene.Ours(s.Of.Select(On).Where(h => h != null).SelectMany(h => h.Plan.Places));
            try
            {
                for (; s.Next < s.Parts.Count; s.Next++)
                {
                    ShapedPart p = s.Parts[s.Next];
                    ShapedAsk a = p.Ask;
                    a.Line = s.Shares[s.Next]; a.Look = s.Look; a.From = s.From; a.Edge = s.Edge; a.Taken = s.Taken; a.Side = s.Side; a.Later = p.Blind || known != null;   // while I draw a plan is broken off once the picture's time is up, and a shooting place in the middle of being looked through would be lost for the whole battle
                    a.Stays = true;                    // an agent's line has been laid along its edge already
                    ShapedResult plan = a.Line == null ? new ShapedResult { Why = "its share of the line is too short" } : ShapedLine.Plan(a, known ?? (IShapedGround)_scene, Stations);
                    p.Plan = plan;
                    s.Taken.AddRange(plan.Places);
                }
            }
            catch (ShapedLate) { return false; }
            finally { _scene.Ours(null); }
            return true;
        }

        /// <summary>Men are still being placed: what counts as held is the ground outside the zone for it then, and nothing is said of the enemy (battle-shaped.face-known).</summary>
        internal static bool Placing => Now != null && BattleSeat.Placed(Now.Mission);

        /// <summary>The field, remembered from question to question: for as long as I draw one line.</summary>
        internal ShapedMemory Remembered() => new ShapedMemory(_scene);

        /// <summary>The places other formations of ours hold already. What the enemy has given his men is his: where they stand is seen (ShapedScene.Held). between: the ground between their men with them.</summary>
        private static List<ShapedPlace> Taken(ICollection<Formation> but, bool between)
        {
            Team own = but.First().Team;
            return ShapedDoors.All.Where(h => !h.Over && !but.Contains(h.F) && h.F.Team?.IsEnemyOf(own) != true).SelectMany(h => between ? h.Plan.Places.Concat(h.Between) : h.Plan.Places).ToList();
        }

        /// <summary>The order itself. Returns the formations that have it now; the others have no place along the line and keep what they had.</summary>
        internal List<Formation> Give(List<ShapedPart> parts, Shape shape) => Timed(_gives, () => Given(parts, shape));

        private List<Formation> Given(List<ShapedPart> parts, Shape shape)
        {
            var given = new List<Formation>();
            if (_out) return given;
            foreach (ShapedPart p in parts)
            {
                if (p.Plan == null || p.Plan.Why != null || p.Plan.Places.Count == 0) continue;
                if (p.F.IsAIControlled) p.F.SetControlledByAI(false);
                ShapedHeld before = ShapedDoors.Of(p.F);   // asked before the orders come, which end it
                _giving = Gave = true;
                try
                {
                    p.F.SetArrangementOrder(shape == Shape.ShieldWall ? ArrangementOrder.ArrangementOrderShieldWall : ArrangementOrder.ArrangementOrderLine);
                    var h = new ShapedHeld(p.F, p.Ask, p.Plan, shape, false, _scene.Of) { Blind = p.Blind, Told = p.Told, Faces = p.Faces };
                    p.F.SetMovementOrder(MovementOrder.MovementOrderMove(h.Middle));
                    p.F.SetFacingOrder(FacingOrder.FacingOrderLookAtDirection(h.Way));
                    Hold(h, before, p.Same);
                }
                finally { _giving = false; }
                Stand(p.F);
                given.Add(p.F);
            }
            return given;
        }

        /// <summary>From here on the game's questions about this formation's places come to us.</summary>
        /// <remarks>before: what they had until now; same: it is the same line, and on walls whoever has a place in it that is still one keeps it.</remarks>
        private void Hold(ShapedHeld h, ShapedHeld before, bool same)
        {
            Hear(h);
            h.F.SetPositioning(h.Middle, h.Way);   // before anybody gets his file: the game turns the files round when the front turns about
            h.F.SetFormOrder(FormOrder.FormOrderCustom(h.Width()));
            h.F.Arrangement.OnFormationFrameChanged(true);
            Who(h, before, same);
            Without(h, same ? before?.Apart : null, false);
        }

        private void Hear(Formation f) { if (_heard.Add(f)) f.OnBeforeMovementOrderApplied += Moved; }

        private void Hear(ShapedHeld h)
        {
            Hear(h.F);
            h.Shooters(new HashSet<int>(h.F.GetUnitsWithoutDetachedOnes().Where(Shoots).Select(a => a.Index)));
            ShapedDoors.Put(h);
            _looked[h.F] = Mission.CurrentTime;
            _due.Remove(h.F);
        }

        /// <summary>The men learn of their places at once, as after every order of the game's; before the fight they are set down there.</summary>
        private static void Stand(Formation f)
        {
            f.ApplyActionOnEachUnit(a => a.ForceUpdateCachedAndFormationValues(false, false));
            f.SetHasPendingUnitPositions(false);
        }

        /// <summary>
        /// Any order of movement ends ours: mine, an agent's, the game's. The game gives a march anew by itself when I choose a captain: one that leads to the same place changes nothing. A
        /// scatter stays as long as the formation is scattered near the same point. It can come from any thread and in the middle of the game's own giving of the order: only signs are set
        /// here, nobody is looked at, and no error goes out.
        /// </summary>
        private void Moved(Formation f, MovementOrder.MovementOrderEnum order)
        {
            if (_giving) return;
            try
            {
                lock (_asked) _stopped.Remove(f);
                if (!(ShapedDoors.Of(f) is ShapedHeld h)) return;
                h.Halted = order == MovementOrder.MovementOrderEnum.Stop;
                if (order == MovementOrder.MovementOrderEnum.Move) { if (!h.Scatter) h.Marched(); }
                else if (!h.Halted) h.End();
            }
            catch (Exception e) { ShapedDoors.Break("an order to march", e); }
        }

        /// <summary>
        /// An order from my menu. One of shape ends a line, also one for the shape it has already, which the game passes over; one of facing is noted for the battle's own turn. What the game
        /// says about facing along with a click that sends men somewhere is no word of mine, whether it is the enemy or a direction (battle-shaped.march-no-facing).
        /// </summary>
        private void Heard(OrderType type, MBReadOnlyList<Formation> formations, OrderController controller, params object[] p)
        {
            if (_out || formations == null) return;
            try
            {
                // a march and what belongs to it come with one and the same list, made for them; what I choose in the menu comes with the list of the chosen ones
                bool along = ReferenceEquals(formations, _march);
                if (!along) _march = type == OrderType.Move && !ReferenceEquals(formations, controller?.SelectedFormations) ? formations : null;
                if (along)
                {
                    foreach (Formation f in formations)
                        if (ShapedDoors.Of(f) is ShapedHeld h && h.Scatter)
                        {
                            if (type == OrderType.LookAtDirection) h.Sent = true;
                            else if (type == OrderType.FormCustom) h.Enemy = false;   // a line I dragged says itself which way it faces
                        }
                    return;
                }
                bool enemy = type == OrderType.LookAtEnemy;
                if (enemy || type == OrderType.LookAtDirection && p != null && p.Length > 0 && p[0] is TaleWorlds.Engine.WorldPosition)
                {
                    foreach (Formation f in formations)
                    {
                        Vec2? way = enemy ? (Vec2?)null : ShapedHeld.Looks(f);
                        // the game has turned the whole formation; a line keeps its front until its men are turned, each at his place, and also when that can't be
                        if (On(f) is ShapedHeld line && line.Stands(false)) f.SetFacingOrder(FacingOrder.FacingOrderLookAtDirection(line.Way));
                        Faces(f, way, true);
                    }
                    return;
                }
                if (type < OrderType.ArrangementLine || type > OrderType.ArrangementScatter) return;
                foreach (Formation f in formations)
                {
                    if (type == OrderType.ArrangementScatter) ByView(f, true);
                    if (ShapedDoors.Of(f) is ShapedHeld h && !h.Scatter) h.End();
                }
            }
            catch (Exception e) { ShapedDoors.Break("an order from the menu", e); }
        }

        /// <summary>The formation goes back to the game's own places.</summary>
        private void Let(ShapedHeld h)
        {
            h.End();
            ShapedDoors.Take(h.F);
            _looked.Remove(h.F);
            _due.Remove(h.F);
            if (_heard.Remove(h.F)) h.F.OnBeforeMovementOrderApplied -= Moved;
            Own(h);
        }

        private void Own(ShapedHeld h)
        {
            if (h.Borrowed) h.F.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
            Leave(h);
            if (h.F.CountOfUnits == 0) return;
            h.F.Arrangement.OnFormationFrameChanged(true);
            h.F.SetHasPendingUnitPositions(true);
        }

        // ---------------------------------------------------------------- who stands where

        /// <summary>My own character takes no place: I lead it, and the game keeps it in the last file.</summary>
        private static List<Agent> Men(ShapedHeld h) => h.F.GetUnitsWithoutDetachedOnes().Where(a => !((IFormationUnit)a).IsPlayerUnit).ToList();
        private static List<double[]> Where(List<Agent> men) => men.Select(a => { Vec3 p = a.Position; return new double[] { p.x, p.y, p.z }; }).ToList();

        /// <summary>The first sharing out (ShapedOrder.Who): on walls men with something to shoot come to the shooting places first, and nobody has to pass a man who stands already.</summary>
        /// <remarks>same: before is the same line, or a scatter round the same point: whoever has a place in it that is still one keeps it.</remarks>
        private static void Who(ShapedHeld h, ShapedHeld before, bool same)
        {
            List<Agent> men = Men(h);
            int[] had = null;
            if (same && h.ByMan && before != null && before.ByMan)
            {
                had = ShapedSeats.Carry(before.Plan.Places, h.Plan.Places, men.Select(before.At).ToList());
                if (h.Scatter) { for (int m = men.Count - 1; m >= 0; m--) if (had[m] < 0 && !h.Shoots(men[m])) men.RemoveAt(m); had = ShapedSeats.Carry(before.Plan.Places, h.Plan.Places, men.Select(before.At).ToList()); }
            }
            // whatever comes now: what they had until now is over
            if (before != null) Leave(before);
            if (men.Count == 0) return;
            if (had != null) { Sit(h, men, ShapedSeats.Keep(h.Plan.Places, Where(men), men.Select(h.Shoots).ToList(), had)); return; }
            if (h.ByMan)
            {
                int[] seat = ShapedOrder.Who(h.Plan.Places, Where(men), men.Select(h.Shoots).ToList(), Now?.Stations);
                if (h.Scatter) for (int m = 0; m < seat.Length; m++) if (!h.Shoots(men[m])) seat[m] = -1;   // the shooting places are for those who shoot; the others stand where the game has them
                Sit(h, men, seat);
                return;
            }
            if (!(h.F.Arrangement is LineFormation line)) return;
            // the game has filled its table from the middle outwards; only the places it has given out are shared out anew
            var slots = new List<Vec2i>();
            var places = new List<ShapedPlace>();
            men.RemoveAll(a => h.At(a) < 0);
            foreach (Agent a in men) { IFormationUnit u = a; slots.Add(new Vec2i(u.FormationFileIndex, u.FormationRankIndex)); places.Add(h.Plan.Places[h.At(a)]); }
            // on the ground whoever has nothing to shoot stands in front, archers behind them (battle-shaped.shields-in-front)
            int[] who = ShapedOrder.Who(places, Where(men), men.Select(h.Shoots).ToList());
            line.PostponeReconstructUnitsFromUnits2D = true;
            try
            {
                for (int m = 0; m < men.Count; m++) if (who[m] >= 0) Bring(line, h.F, men[m], slots[who[m]]);
                if (h.Shape == Shape.ShieldWall) Shields(h);
            }
            finally { line.PostponeReconstructUnitsFromUnits2D = false; }
        }

        private static void Sit(ShapedHeld h, List<Agent> men, int[] seat)
        {
            var now = new Dictionary<Agent, int>();
            for (int m = 0; m < men.Count; m++) if (seat[m] >= 0) now[men[m]] = seat[m];
            Aim(h, now);
            h.Seats(now);
            if (!h.Scatter) return;
            // whoever has none of ours stands in the game's own table; those who have one give him the places in it
            var without = new Queue<Agent>(h.F.GetUnitsWithoutDetachedOnes().Where(a => !now.ContainsKey(a) && ((IFormationUnit)a).FormationFileIndex < 0));
            foreach (Agent a in men)
            {
                if (without.Count == 0) return;
                if (now.ContainsKey(a) && ((IFormationUnit)a).FormationFileIndex >= 0) h.F.SwitchUnitLocations(a, without.Dequeue());
            }
        }

        // ---------------------------------------------------------------- whoever has no place along it

        /// <summary>
        /// Whoever has no place along the line gets a point of his own, once, and keeps it (battle-shaped.no-place-yet): one who has joined stands behind the last rank until the line is laid anew, and for
        /// whom there was no ground when it was laid stays where he stands. had: the points they have; joined: they came after the line was laid.
        /// </summary>
        private void Without(ShapedHeld h, Dictionary<Agent, TaleWorlds.Engine.WorldPosition> had, bool joined)
        {
            if (h.Scatter || h.Plan.Places.Count == 0) return;
            var now = new Dictionary<Agent, TaleWorlds.Engine.WorldPosition>();
            var fresh = new List<Agent>();
            // where there was no ground behind the last rank some may be free by now: whoever stands in somebody's place is asked for again every few seconds
            bool again = joined && Mission.CurrentTime > h.ShutTill;
            if (again) { h.Shut.Clear(); h.ShutTill = Mission.CurrentTime + 5; }
            foreach (Agent a in Men(h))
            {
                if (a.IsDetachedFromFormation || h.At(a) >= 0) continue;
                // a line laid anew may run where he stood until now
                if (had != null && had.TryGetValue(a, out TaleWorlds.Engine.WorldPosition at) && (joined && !again || !InTheWay(h, at.X, at.Y, at.GetNavMeshZ()))) now[a] = at;
                else fresh.Add(a);
            }
            if (fresh.Count == 0 && now.Count == h.Apart.Count) return;
            if (fresh.Count > 0) _scene.For(h.F.Team);
            int found = 0;
            foreach (Agent a in fresh)
            {
                Vec3 p = a.Position;
                bool stays = !InTheWay(h, p.x, p.y, p.z);
                if (!joined && stays) { now[a] = a.GetWorldPosition(); continue; }
                // the others a few in each look, and more while there is time; until his turn comes he stays where he is
                if (found++ >= 4 && _clock.Elapsed.TotalMilliseconds > FrameMost) continue;
                // on a wall whoever joins stays below meanwhile: the walk behind the last rank is kept free (battle-shaped.too-many)
                ShapedPlace near = Nearest(h.Last, p), free = stays && near.Floor != 0 ? null : Behind(h, near, now.Values);
                now[a] = free != null ? _scene.Of(free) : joined && had != null && had.TryGetValue(a, out TaleWorlds.Engine.WorldPosition was) ? was : a.GetWorldPosition();
            }
            h.Apart = now;
        }

        private static ShapedPlace Nearest(List<ShapedPlace> of, Vec3 p)
        {
            var at = new double[] { p.x, p.y, p.z };
            ShapedPlace near = of[0];
            foreach (ShapedPlace q in of) if (ShapedOrder.Far(q, at) < ShapedOrder.Far(near, at)) near = q;
            return near;
        }

        /// <summary>The nearest free ground behind this man of the last rank, three deep at most and never beyond something a man can't cross. Null: there is none, and it isn't looked for again.</summary>
        private ShapedPlace Behind(ShapedHeld h, ShapedPlace man, ICollection<TaleWorlds.Engine.WorldPosition> others)
        {
            if (h.Shut.Contains(man)) return null;
            const int sides = 9;
            double across = Math.Max(0.7, h.Ask.Across), deep = Math.Max(0.7, h.Ask.Deep), apart = Apart(h);
            var ends = new bool[sides];
            for (int back = 1; back <= 3; back++)
                for (int n = 0; n < sides; n++)
                {
                    if (ends[n]) continue;
                    double side = (n % 2 == 0 ? n / 2 : -(n + 1) / 2) * across, x = man.X - man.Fx * deep * back + man.Fy * side, y = man.Y - man.Fy * deep * back - man.Fx * side;
                    if (!_scene.Stand(x, y, man.Z, out double z)) { ends[n] = true; continue; }
                    if (InTheWay(h, x, y, z) || others.Any(w => (w.X - x) * (w.X - x) + (w.Y - y) * (w.Y - y) < apart * apart)) continue;
                    if (_scene.Held(x, y, z) || _castle != null && _castle.Stair(x, y, z)) continue;
                    return new ShapedPlace { X = x, Y = y, Z = z, Fx = man.Fx, Fy = man.Fy, Floor = man.Floor, Waits = true };
                }
            h.Shut.Add(man);
            return null;
        }

        /// <summary>So near to a place of the line, on its floor, that he would stand in its man's way.</summary>
        private static bool InTheWay(ShapedHeld h, double x, double y, double z) => h.Near(x, y, Apart(h), z);
        private static double Apart(ShapedHeld h) => 0.9 * Math.Max(0.7, Math.Min(h.Ask.Across, h.Ask.Deep));

        /// <summary>Nobody has a place of these any more, nor aims with care for one (battle-shaped.aims-with-care).</summary>
        private static void Leave(ShapedHeld h)
        {
            if (!h.ByMan) return;
            Aim(h, new Dictionary<Agent, int>());
            h.Seats(new Dictionary<Agent, int>());
        }

        /// <summary>
        /// The game tells whoever stands at one of its own marked spots to aim with more care: he may then step aside for a clear shot (StrategicArea.AddAgent, RemoveAgent). Our shooting
        /// places take the place of those spots, so whoever gets one is told the same, and whoever leaves it is told that it is over.
        /// </summary>
        private static void Aim(ShapedHeld h, Dictionary<Agent, int> now)
        {
            // who has fallen or fled is in no formation any more, and the game gives what it knew of him to the next man
            foreach (KeyValuePair<Agent, int> s in h.Seated) if (h.Plan.Places[s.Value].Station >= 0 && s.Key.Formation != null && s.Key.IsActive() && !(now.TryGetValue(s.Key, out int p) && h.Plan.Places[p].Station >= 0)) s.Key.SetPreciseRangedAimingEnabled(false);
            foreach (KeyValuePair<Agent, int> s in now) if (h.Plan.Places[s.Value].Station >= 0 && s.Key.IsActive() && !(h.Seated.TryGetValue(s.Key, out int p) && h.Plan.Places[p].Station >= 0)) s.Key.SetPreciseRangedAimingEnabled(true);
        }

        private static void Bring(LineFormation line, Formation f, Agent man, Vec2i to)
        {
            IFormationUnit u = man;
            if (u.FormationFileIndex < 0 || u.FormationFileIndex == to.Item1 && u.FormationRankIndex == to.Item2) return;
            if (line.GetUnit(to.Item1, to.Item2) is Agent there && there != man && !((IFormationUnit)there).IsPlayerUnit) f.SwitchUnitLocations(man, there);
        }

        /// <summary>A shield wall's first rank needs shields; the game itself sorts them there only in a wider spacing.</summary>
        private static void Shields(ShapedHeld h)
        {
            var bare = new List<Agent>();
            var with = new List<Agent>();
            foreach (Agent a in Men(h))
            {
                IFormationUnit u = a;
                if (u.FormationRankIndex == 0) { if (!a.HasShieldCached) bare.Add(a); }
                else if (u.FormationRankIndex > 0 && a.HasShieldCached) with.Add(a);
            }
            foreach (Agent b in bare)
            {
                if (with.Count == 0) return;
                int best = 0;
                IFormationUnit u = b;
                for (int i = 1; i < with.Count; i++) if (Off(with[i], u) < Off(with[best], u)) best = i;
                h.F.SwitchUnitLocations(b, with[best]);
                with.RemoveAt(best);
            }
        }

        private static int Off(Agent a, IFormationUnit u) { IFormationUnit v = a; return Math.Abs(v.FormationFileIndex - u.FormationFileIndex) * 4 + v.FormationRankIndex; }

        // ---------------------------------------------------------------- looking after them

        private void After(ShapedHeld h)
        {
            if (h.F.CountOfUnits == 0 || !h.Stands()) { if (h.Scatter) _toward.Remove(h.F); Let(h); return; }
            if (h.Halted)
            {
                // told to stop where they stand, scattered or along a line, they stay there; on the way there they stop, and it is over (battle-shaped.scatter-stops, stop-on-the-way)
                h.Halted = false;
                if (!Reached(h)) { if (h.Scatter) Halt(h.F); else Let(h); return; }
                if (!h.Scatter) Stays(h);
            }
            h.SameMarch();
            float now = Mission.CurrentTime;
            // whose line is to be laid anew, and was only put off, has been looked after already
            bool due = _due.Contains(h.F);
            if (!due)
            {
                if (_looked.TryGetValue(h.F, out float last) && now - last < LookEvery || _clock.Elapsed.TotalMilliseconds > FrameMost) return;
                _looked[h.F] = now;
                var shoots = new HashSet<int>();
                foreach (Agent a in h.F.GetUnitsWithoutDetachedOnes()) if (Shoots(a)) shoots.Add(a.Index);
                h.Shooters(shoots);
                if (h.Scatter && Farther(h)) { Let(h); lock (_asked) _asked.Add(h.F); return; }
                if (h.ByMan) Keep(h);
                Without(h, h.Apart, true);
                if (_anew.TryGetValue(h.F, out float again) && now < again) return;
                if (h.Scatter)
                {
                    // more archers than the places were looked for, and it wasn't the walls that ran out
                    if (shoots.Count > h.Ask.Shooters && h.Plan.Places.Count >= h.Ask.Shooters) { _anew[h.F] = now + 5; lock (_asked) _asked.Add(h.F); }
                    return;
                }
            }
            int men = h.F.CountOfUnitsWithoutDetachedOnes;
            // for whom there was no ground when it was laid, there is none now: only more men than it was laid for count (battle-shaped.no-room)
            bool more = men > Math.Max(h.Plan.Places.Count, h.Ask.Men), blind = h.Blind && !Reading && (_castle == null || _castle.Want(h.Ask.Line)), held = h.Plan.Held >= 2;
            // who throws stones or works at something meanwhile comes back: a line has thinned out only by those who are gone
            bool thin = !h.ByMan && h.Plan.Places.Count <= h.Front && h.F.CountOfUnits < Thinned * h.Plan.Places.Count;
            if (!more && !thin && !held && !blind || _shares.Exists(s => s.Part.F == h.F)) { _due.Remove(h.F); return; }
            // this frame is full: its turn comes in one of the next, in which it isn't looked after again and is laid even when others have used the time, one formation a frame
            if (Full || !due && _clock.Elapsed.TotalMilliseconds > FrameMost) { _due.Add(h.F); return; }
            _due.Remove(h.F);
            _anew[h.F] = now + (more || blind ? 2 : 4);
            // whoever gave it by names finds its way along the walls only now
            if (blind)
            {
                bool later = false;
                Sighted?.Invoke(h.F, () => later = true);
                if (later) { _due.Add(h.F); return; }
                if (!ReferenceEquals(On(h.F), h)) return;
            }
            Timed(_lays, () => { Anew(h, more || blind, thin); return true; });
        }

        /// <summary>
        /// Told to stop, a line that is reached stands on, and whoever isn't there yet still walks up. The game's own stop would hold everybody where he is at that moment, so the march to the
        /// line is given again in its place.
        /// </summary>
        private void Stays(ShapedHeld h)
        {
            _giving = true;
            try { h.F.SetMovementOrder(MovementOrder.MovementOrderMove(h.Middle)); }
            finally { _giving = false; }
            Stand(h.F);
        }

        /// <summary>Whoever falls is followed by one man, and whoever has no arrows left makes room (ShapedSeats): nobody else goes elsewhere.</summary>
        private void Keep(ShapedHeld h)
        {
            List<Agent> men = Men(h);
            if (h.Scatter) men.RemoveAll(a => !h.Shoots(a) && h.At(a) < 0);
            List<double[]> where = Where(men);
            List<bool> shoots = men.Select(h.Shoots).ToList();
            int[] had = men.Select(h.At).ToArray(), now = ShapedSeats.KeepOn(h.Gone, h.Plan.Places, where, shoots, had);
            bool changed = had.Length != h.Seated.Count;   // also when nobody is left of those who had one
            var given = new List<int>();
            for (int m = 0; m < now.Length; m++) if (now[m] != had[m]) { changed = true; if (now[m] >= 0) given.Add(now[m]); }
            // before somebody is sent there: the wall under a place can have been shot down since. Where one is gone, others can be: then all are asked, once
            if (given.Count > 0)
            {
                _scene.For(h.F.Team);
                if (Sunk(h, given))
                {
                    Sunk(h, Enumerable.Range(0, h.Plan.Places.Count));
                    now = ShapedSeats.KeepOn(h.Gone, h.Plan.Places, where, shoots, had);
                }
            }
            if (changed) Sit(h, men, now);
        }

        /// <summary>At one of these places at least nobody can stand any more. It is noted.</summary>
        private bool Sunk(ShapedHeld h, IEnumerable<int> places)
        {
            int before = h.Gone.Count;
            foreach (int i in places) { ShapedPlace p = h.Plan.Places[i]; if (!h.Gone.Contains(i) && !_scene.Stand(p.X, p.Y, p.Z, out double _)) h.Gone.Add(i); }
            return h.Gone.Count > before;
        }

        /// <summary>
        /// The same line for as many men as there are now. Ground this formation stands on counts as its own even with the enemy on it: the line mustn't open where he pushes. need: it has to
        /// be done now; else it is done only while no enemy is close, and only when it brings something.
        /// </summary>
        private void Anew(ShapedHeld h, bool need, bool thin)
        {
            _scene.For(h.F.Team);
            if (!need && (h.Plan.Places.Exists(p => _scene.Held(p.X, p.Y, p.Z)) || !thin && StillHeld(h) > h.Plan.Held - 2)) return;
            // told to face something before the castle was looked through: which edge that means is known only now (battle-shaped.castle-later)
            string edge = h.Ask.Edge ?? (h.Blind && h.Told != ShapedTold.Nothing ? Edge(h.Ask.Side?.Line ?? h.Ask.Line, h.Ask.Look) : null);   // by the whole line, so that all who share it look over the same one
            ShapedPart p = Work(new List<Formation> { h.F }, h.Ask.Line, h.Shape, h.Ask.Look, h.Ask.From, edge).FirstOrDefault();
            h.Blind = p?.Blind == true;
            if (p == null || p.Plan.Why != null || p.Plan.Places.Count == 0) return;   // no room any more: they stay as they are
            if (!need && !thin && p.Plan.Held > h.Plan.Held - 2) return;   // the enemy still stands on the same piece of it
            Lay(h, p, h.Told, h.Faces);
        }

        /// <summary>The line they stand along, laid once more: whoever has a shooting place in it that is still one keeps it, and whoever keeps account of the formation's order learns of it.</summary>
        private void Lay(ShapedHeld was, ShapedPart p, ShapedTold told, Vec2 faces)
        {
            p.Same = true;
            p.Told = told;
            p.Faces = faces;
            Give(new List<ShapedPart> { p }, was.Shape);
            if (On(was.F) is ShapedHeld on) on.WaitAt = was.WaitAt;
            Relaid?.Invoke(was.F);
        }

        /// <summary>So many metres of its line lie beside an enemy now.</summary>
        private double StillHeld(ShapedHeld h)
        {
            double held = 0;
            List<double[]> l = h.Ask.Line;
            for (int i = 0; i + 1 < l.Count; i++)
            {
                double way = Math.Sqrt((l[i][0] - l[i + 1][0]) * (l[i][0] - l[i + 1][0]) + (l[i][1] - l[i + 1][1]) * (l[i][1] - l[i + 1][1]));
                int steps = Math.Max(1, (int)Math.Ceiling(way));
                for (int k = 0; k < steps; k++)
                {
                    double t = (k + 0.5) / steps;
                    if (_scene.Held(l[i][0] + (l[i + 1][0] - l[i][0]) * t, l[i][1] + (l[i + 1][1] - l[i][1]) * t, l[i][2] + (l[i + 1][2] - l[i][2]) * t)) held += way / steps;
                }
            }
            return held;
        }

        /// <summary>A line was laid anew by itself: whoever keeps account of the formation's order learns where its middle is now.</summary>
        internal event Action<Formation> Relaid;
        /// <summary>A line given before the castle was looked through is laid once more now: whoever gave it by names does it, for only he knows them.</summary>
        internal event Action<Formation, Action> Sighted;

        // ---------------------------------------------------------------- told to face something

        /// <summary>What a scattered formation was told to face: the enemy as he stood at that moment, or a direction; and the point of its order at that moment, for which it holds.</summary>
        private sealed class Facing { internal ShapedToward What; internal Vec2 At; internal bool Enemy; }
        private readonly Dictionary<Formation, Facing> _toward = new Dictionary<Formation, Facing>(ShapedDoors.Same.One);

        /// <summary>
        /// "Face the enemy", or a direction, as an order by itself. A drawn line stays and its men turn to that side; on a wall it decides between the inner and the outer edge. Scattered men
        /// get their places anew by it, as much as by the view, once: nobody walks later because the enemy has shifted. way: null for the enemy. It is carried out in the battle's next turn.
        /// </summary>
        internal void Faces(Formation f, Vec2? way, bool mine = false)
        {
            if (_out || f == null) return;
            if (ShapedDoors.Of(f) is ShapedHeld h) { h.Told = way.HasValue ? ShapedTold.Way : ShapedTold.Enemy; h.Faces = way ?? Vec2.Invalid; }
            Next("an order of facing", () => Face(f, way), f, mine);
        }

        private void Face(Formation f, Vec2? way)
        {
            if (f.CountOfUnits == 0) return;
            if (On(f) is ShapedHeld line && line.Stands(false)) { Turn(line, way); return; }
            if (!_opt.Scatter || f.ArrangementOrder.OrderEnum != Shape.Scatter || !Rests(f)) return;
            _toward[f] = new Facing { What = way.HasValue ? new ShapedToward(null, new double[] { way.Value.x, way.Value.y }) : new ShapedToward(Foes(f.Team), null), At = f.OrderPosition, Enemy = !way.HasValue };
            Asks(f);
        }

        private void Asks(Formation f) { lock (_asked) { _stopped.Remove(f); _later.Remove(f); _asked.Add(f); } }

        /// <summary>
        /// What they were told to face holds for the point where they were told: any other order of movement or shape ends it, a point more than 3 m off, and an empty formation
        /// (battle-shaped.face-holds).
        /// </summary>
        private void Forget()
        {
            if (_toward.Count > 0) foreach (KeyValuePair<Formation, Facing> t in _toward.ToList()) if (!Holds(t.Key, t.Value.At)) _toward.Remove(t.Key);
            lock (_asked) if (_stopped.Count > 0) _stopped.RemoveWhere(f => f.CountOfUnits == 0);
        }

        private static bool Holds(Formation f, Vec2 at)
            => f.CountOfUnits > 0 && f.ArrangementOrder.OrderEnum == Shape.Scatter && f.OrderPosition.DistanceSquared(at) <= Elsewhere * Elsewhere
               && (f.GetReadonlyMovementOrderReference().OrderEnum == MovementOrder.MovementOrderEnum.Move || Rests(f) && ShapedDoors.Of(f) != null);   // told to stop at their places they stay there

        /// <summary>Scatter given anew: by the view alone.</summary>
        internal void ByView(Formation f, bool mine = false)
        {
            if (_out || f == null) return;
            if (ShapedDoors.Of(f) is ShapedHeld h && h.Scatter) h.Told = ShapedTold.Nothing;
            Next("an order to scatter", () =>
            {
                bool told = _toward.Remove(f) && ShapedDoors.Of(f)?.Scatter == true, stood;
                lock (_asked) stood = _stopped.Contains(f);
                if (told || stood) Asks(f);
            }, f, mine);
        }

        /// <summary>
        /// An agent's "stop" for scattered men who are still on their way. The game has it as a march to where they are, and round that point they would be scattered anew at once: they aren't
        /// until another order comes, as at my own "stop" (battle-shaped.scatter-stops).
        /// </summary>
        internal void Stops(Formation f)
        {
            if (_out || f == null || _castle == null && !_reads) return;
            Next("an order to stop", () => { if (f.CountOfUnits > 0 && f.ArrangementOrder.OrderEnum == Shape.Scatter && Rests(f)) Halt(f); }, f);
        }

        private void Halt(Formation f)
        {
            _toward.Remove(f);
            if (ShapedDoors.Of(f) is ShapedHeld h) Let(h);
            lock (_asked) { _asked.Remove(f); _stopped.Add(f); }
            Hear(f);
        }

        /// <summary>What a formation at our places was told last to face; null: it has none, and the game's own answer counts.</summary>
        internal static ShapedTold? Told(Formation f) => Now != null && ShapedDoors.Of(f) is ShapedHeld h && !h.Over ? h.Told : (ShapedTold?)null;

        private List<double[]> Foes(Team own)
        {
            var l = new List<double[]>();
            foreach (Team t in Mission.Teams)
                if (t != null && t.IsEnemyOf(own)) foreach (Agent a in t.ActiveAgents) if (a.IsHuman && !a.IsRunningAway) { Vec3 p = a.Position; l.Add(new double[] { p.x, p.y, p.z }); }
            return l;
        }

        /// <summary>The way to the enemy from here: the near ones count most. Null while nobody is on the field.</summary>
        private double[] Enemy(Team own, double[] from)
        {
            double x = 0, y = 0;
            foreach (double[] f in Foes(own)) { double dx = f[0] - from[0], dy = f[1] - from[1], d = Math.Max(4, dx * dx + dy * dy); x += dx / d; y += dy / d; }
            return x * x + y * y < 1e-12 ? null : new[] { x, y };
        }

        /// <summary>
        /// Which way they look is settled for a whole line before it is shared out (battle-shaped.look-mean). Whoever has his share already keeps it so when that is laid anew; told to look elsewhere, or once
        /// the castle's walls are known, it is settled by the whole line again. Null: the line is his alone.
        /// </summary>
        private ShapedSide Settled(ShapedSketch s)
        {
            ShapedAsk had = s.Parts.Count == 1 && On(s.Parts[0].F)?.Ask is ShapedAsk a && ReferenceEquals(a.Line, s.Line) ? a : null;
            if (s.Parts.Count == 1 && had?.Side == null) return null;
            if (had != null && had.Side.Walls == (Stations != null) && ReferenceEquals(had.Look, s.Look) && ReferenceEquals(had.From, s.From) && had.Edge == s.Edge) return had.Side;
            ShapedAsk one = s.Parts[0].Ask;
            return ShapedLine.Settle(new ShapedAsk { Line = had?.Side.Line ?? s.Line, Across = one.Across, Deep = one.Deep, Mounted = one.Mounted, Look = s.Look, From = s.From, Edge = s.Edge, Stays = true }, Stations);
        }

        private void Turn(ShapedHeld h, Vec2? way)
        {
            // whoever shares a line turns as the whole of it would: its middle counts, and whether it is a ring
            List<double[]> line = h.Ask.Side?.Line ?? h.Ask.Line;
            double[] mid = line[line.Count / 2], look = way.HasValue ? new double[] { way.Value.x, way.Value.y } : Enemy(h.F.Team, mid);
            if (look == null) return;
            Turn(h, look, way.HasValue ? h.Ask.From : Ring(h.F.Team, line), Edge(line, look), way.HasValue ? ShapedTold.Way : ShapedTold.Enemy);
        }

        /// <summary>The line stays, its men turn to that side. Null, or why that can't be: then it stands on as it was, and they look where they looked.</summary>
        internal string Turn(ShapedHeld h, double[] look, double[] from, string edge, ShapedTold told)
        {
            ShapedPart p = Work(new List<Formation> { h.F }, h.Ask.Line, h.Shape, look, from, edge).FirstOrDefault();
            if (p == null || p.Plan.Why != null || p.Plan.Places.Count == 0)
            {
                h.F.SetFacingOrder(FacingOrder.FacingOrderLookAtDirection(h.Way));
                return p?.Plan.Why ?? "nobody is there to stand";
            }
            Lay(h, p, told, told == ShapedTold.Way ? new Vec2((float)look[0], (float)look[1]).Normalized() : Vec2.Invalid);
            return null;
        }

        /// <summary>On a wall: the edge that looks to this side; null off the walls.</summary>
        internal string Edge(List<double[]> line, double[] look)
        {
            ShapedCastle castle = Stations;
            if (castle == null) return null;
            double lean = 0;
            int on = 0;
            foreach (double[] p in line)
            {
                if (castle.Floor(p[0], p[1], p[2]) == 0) continue;
                on++;
                if (castle.Edge(p[0], p[1], p[2], true, out double ix, out double iy, out double _)) lean += ix * look[0] + iy * look[1];
                if (castle.Edge(p[0], p[1], p[2], false, out double ox, out double oy, out double _)) lean -= ox * look[0] + oy * look[1];
            }
            return on == 0 ? null : lean > 0 ? "inner" : "outer";
        }

        /// <summary>For a ring that is nearly closed: a place inside it when the enemy stands outside, so that the men look out, and one outside when he is in it.</summary>
        private double[] Ring(Team own, List<double[]> line)
        {
            double x = line.Average(p => p[0]), y = line.Average(p => p[1]), wide = line.Max(p => Math.Sqrt((p[0] - x) * (p[0] - x) + (p[1] - y) * (p[1] - y)));
            int inside = 0, near = 0;
            foreach (double[] f in Foes(own))
            {
                double d = Math.Sqrt((f[0] - x) * (f[0] - x) + (f[1] - y) * (f[1] - y));
                if (d < 0.8 * wide) inside++;
                else if (d < wide + 40) near++;
            }
            return inside > near ? new[] { x + 10 * wide + 100, y, 0 } : new[] { x, y, 0 };
        }

        // ---------------------------------------------------------------- scatter in a siege

        /// <summary>The game asks for each scattered formation now and then, also from its second thread. True: it stands over the walls by our places.</summary>
        private bool Scattered(Formation f)
        {
            if (_out || f.CountOfUnits == 0) return false;
            lock (_asked) if (_stopped.Contains(f)) return true;   // where they were told to stop they stay, and don't go to the game's marked spots either
            if (Stations == null) return false;
            if (ShapedDoors.Of(f) is ShapedHeld h) return !h.Over;
            lock (_asked) if (!_later.TryGetValue(f, out float again) || Mission.CurrentTime >= again) _asked.Add(f);
            return false;   // until the places are worked out it stands as the game has it
        }

        /// <summary>One scattered formation a frame is given its places.</summary>
        private void ScatterOne()
        {
            if (Full || _clock.Elapsed.TotalMilliseconds > FrameMost) return;
            Formation f;
            lock (_asked)
            {
                if (_asked.Count == 0) return;
                f = _asked.First();
                _asked.Remove(f);
                _later[f] = Mission.CurrentTime + 5;   // where nothing is found it isn't looked for again at once
            }
            ShapedCastle castle = Stations;
            if (castle == null || f.CountOfUnits == 0 || f.ArrangementOrder.OrderEnum != Shape.Scatter || !f.OrderPositionIsValid || f.GetReadonlyMovementOrderReference().OrderEnum != MovementOrder.MovementOrderEnum.Move) return;
            ShapedAsk a = Of(f, Shape.Scatter);
            if (a.Shooters == 0 || a.Mounted) return;
            // who sees the enemy is told by a line to each of them, as many in each frame as there is time for: until all are asked everybody stays where he is
            _toward.TryGetValue(f, out Facing faces);
            bool Time() => _clock.Elapsed.TotalMilliseconds < FrameMost;
            if (faces != null && !faces.What.Look(_scene, Time)) { lock (_asked) _asked.Add(f); return; }
            _scene.For(f.Team);
            Vec3 at = f.CreateNewOrderWorldPosition(TaleWorlds.Engine.WorldPosition.WorldPositionEnforcedCache.NavMeshVec3).GetNavMeshVec3();
            if (!at.IsValid || float.IsNaN(at.z)) return;
            ShapedResult r = ShapedScatter.Plan(at.x, at.y, at.z, a.Men, a.Shooters, _opt.ScatterReach, _scene, castle, Taken(new[] { f }, false), faces?.What, Time);
            if (r.Why == ShapedScatter.Later) { lock (_asked) _asked.Add(f); return; }
            if (r.Why != null || r.Places.Count == 0) return;
            // the men the game has sent to its own marked spots come back into the ranks: those spots are among our places
            for (int i = f.Detachments.Count - 1; i >= 0; i--) if (f.Detachments[i] is StrategicArea s) f.LeaveDetachment(s);
            a.From = new double[] { at.x, at.y, at.z };
            ShapedHeld before = ShapedDoors.Of(f);
            var h = new ShapedHeld(f, a, r, Shape.Scatter, true, _scene.Of)
            {
                Told = faces == null ? ShapedTold.Nothing : faces.Enemy ? ShapedTold.Enemy : ShapedTold.Way, Faces = faces?.What.Way == null ? before?.Faces ?? Vec2.Invalid : new Vec2((float)faces.What.Way[0], (float)faces.What.Way[1]),
                Enemy = before?.Scatter == true ? before.Enemy : f.FacingOrder.OrderEnum == FacingOrder.FacingOrderEnum.LookAtEnemy, Sent = before?.Sent == true
            };
            Gave = true;
            Hear(h);
            f.Arrangement.OnFormationFrameChanged(true);
            Who(h, before, true);
            Stand(f);
        }

        /// <summary>It stands at a place of its order. One that follows me, charges or flees is no longer scattered over a wall.</summary>
        private static bool Rests(Formation f)
        {
            MovementOrder.MovementOrderEnum o = f.GetReadonlyMovementOrderReference().OrderEnum;
            return o == MovementOrder.MovementOrderEnum.Move || o == MovementOrder.MovementOrderEnum.Stop;
        }

        /// <summary>A point so far from the one before is another one (m).</summary>
        private const float Elsewhere = 3;

        /// <summary>Its order has taken it elsewhere since, or off its walls: the places are worked out anew.</summary>
        private static bool Farther(ShapedHeld h)
        {
            if (!Rests(h.F)) return true;
            Vec2 p = h.F.OrderPosition;
            double dx = p.x - h.Ask.From[0], dy = p.y - h.Ask.From[1];
            return dx * dx + dy * dy > Elsewhere * Elsewhere;
        }

        /// <summary>It stands scattered over a castle's walls by our places.</summary>
        internal static bool Scatters(Formation f) => Now != null && ShapedDoors.Of(f) is ShapedHeld h && h.Scatter && !h.Over;

        /// <summary>The point its scatter was ordered to, once its men have reached their places there; null: it isn't scattered by our places, or still on its way.</summary>
        internal static TaleWorlds.Engine.WorldPosition? Middle(Formation f)
        {
            if (!Scatters(f)) return null;
            ShapedHeld h = ShapedDoors.Of(f);
            if (Farther(h) || !Reached(h)) return null;
            return f.CreateNewOrderWorldPosition(TaleWorlds.Engine.WorldPosition.WorldPositionEnforcedCache.NavMeshVec3);
        }

        // ---------------------------------------------------------------- what is told of it

        /// <summary>So many of its places taken, and a line is reached (contract battle-shaped, section 7).</summary>
        private const double Enough = 0.7;

        /// <summary>Most of those who have a place there stand at it. Where everybody only waits nobody has reached anything (battle-shaped.reached).</summary>
        internal static bool Reached(ShapedHeld h) => Reached(There(h, out int of), of);
        private static bool Reached(int there, int of) => of > 0 && there >= Enough * of;

        /// <summary>For how many a line has room in this spacing, those on other floors with them, also when the formation has fewer. In the open: its front, as many ranks deep as its men make.</summary>
        internal int Room(ShapedPart p)
        {
            int has = p.Plan.Places.Count(q => !q.Waits);
            if (p.Plan.Waiting + p.Plan.NoRoom > 0) return has;
            // its own places are among those that were taken afterwards: they are free for it
            var own = new HashSet<ShapedPlace>(p.Plan.Places);
            List<ShapedPlace> others = p.Ask.Taken?.Where(q => !own.Contains(q)).ToList();
            bool walls = p.Plan.Places.Exists(q => q.Station >= 0);
            int men = p.Ask.Men + 300, shooters = p.Ask.Shooters + 300;
            if (!walls)
            {
                int front = p.Plan.Places.Count(q => q.Row == 0), ranks = p.Plan.Places.Max(q => q.Row) + 1;
                if (p.Ask.Men > front) return front * ranks;
                men = (int)(p.Plan.Stands / p.Ask.Across);
                shooters = Math.Min(men, p.Ask.Shooters);
                // where others stand along it as well, only what they leave is counted
                if (men <= has || others?.Exists(q => Beside(p, q)) != true) return Math.Max(has, men);
            }
            var many = new ShapedAsk { Line = p.Ask.Line, Look = p.Ask.Look, From = p.Ask.From, Edge = p.Ask.Edge, Stays = p.Ask.Stays, Later = p.Ask.Later, Across = p.Ask.Across, Deep = p.Ask.Deep, Mounted = p.Ask.Mounted, Taken = others, Side = p.Ask.Side, Men = men, Shooters = shooters };
            return Math.Max(has, ShapedLine.Plan(many, _scene, Stations).Places.Count(q => !q.Waits && (walls || q.Row == 0)));
        }

        /// <summary>This place lies on the line that was asked for.</summary>
        internal static bool Beside(ShapedPart p, ShapedPlace q)
        {
            if (p.Ask.Line == null || p.Ask.Line.Count < 2) return false;
            ShapedFiles.Metres(p.Ask.Line, q.X, q.Y, out double off);
            return off < 1;
        }

        /// <summary>Its men stand far apart: from one to the next it is more than twice the usual gap (battle-shaped.thin-from). They stand from end to end, so there is one gap less than men.</summary>
        internal static bool Thin(ShapedPart p)
        {
            int front = p.Plan.Places.Count(q => q.Row == 0 && !q.Waits);
            return front > 1 && !p.Plan.Places.Exists(q => q.Station >= 0) && p.Plan.Stands / (front - 1) > 2 * p.Ask.Across;
        }

        /// <summary>A formation's row while it stands along a line. fight: also how many have a free shot at this moment, by the game's own count (state three of its look at a man's target).</summary>
        internal static void Row(ShapedHeld h, BattleFormation b, bool fight)
        {
            BattleShaped now = Now;
            try { Rows(h, b, fight); }
            // an agent's look at its men mustn't cost it its orders (battle-shaped.fails)
            catch (Exception e) { if (now != null) now.Fail("counting a line's places", e); else Diag.Swallowed(What + ": counting a line's places", e); }
        }

        private static void Rows(ShapedHeld h, BattleFormation b, bool fight)
        {
            var p = new ShapedPart { F = h.F, Ask = h.Ask, Plan = h.Plan };
            if (h.Room == null && Now != null) { Now._scene.For(h.F.Team); h.Room = Now.Room(p); }
            b.There = There(h, out int of);
            b.Places = Math.Max(h.Room ?? of, of);
            b.Arrived = Reached(b.There.Value, of);
            b.CanShoot = Math.Min(h.Plan.CanShoot, h.ShootersNow);
            int without = 0;
            foreach (Agent a in h.F.GetUnitsWithoutDetachedOnes()) if (h.At(a) < 0 && !a.IsPlayerUnit) without++;
            b.NoRoom = Math.Min(h.Plan.NoRoom, without);   // whoever joined since waits for the line to be laid anew
            b.Waiting = Math.Max(0, h.F.CountOfUnitsWithoutDetachedOnes - of - b.NoRoom.Value);
            b.WaitAt = b.Waiting > 0 ? h.WaitAt ?? "behind" : null;
            b.OtherFloors = h.Plan.OtherFloors;
            b.Length = Math.Round(h.Plan.Length); b.HeldBy = Placing ? (double?)null : Math.Round(h.Plan.Held); b.LeftOut = Math.Round(h.Plan.LeftOut);
            b.Thin = Thin(p);
            if (!fight || h.Plan.CanShoot == 0 || !h.F.Team.Mission.IsDeploymentFinished) return;
            int free = 0;
            foreach (Agent a in h.F.GetUnitsWithoutDetachedOnes()) if (h.Shoots(a) && (int)a.GetLastTargetVisibilityState() == 3) free++;
            b.FreeShots = free;
        }

        /// <summary>What the drawn line of a formation is now; null when it has none.</summary>
        internal static ShapedHeld On(Formation f) => ShapedDoors.Of(f) is ShapedHeld h && !h.Over && !h.Scatter ? h : null;

        /// <summary>How many of a held formation's places at the front are taken: a man stands within 2 m of his own, on its floor. Those who wait don't count.</summary>
        internal static int There(ShapedHeld h, out int of)
        {
            of = 0;
            int there = 0;
            foreach (Agent a in h.F.GetUnitsWithoutDetachedOnes())
            {
                int i = h.At(a);
                if (i < 0 || h.Plan.Places[i].Waits) continue;
                of++;
                ShapedPlace p = h.Plan.Places[i];
                Vec3 at = a.Position;
                if ((p.X - at.x) * (p.X - at.x) + (p.Y - at.y) * (p.Y - at.y) <= 4 && Math.Abs(p.Z - at.z) <= 1.5) there++;
            }
            return there;
        }
    }
}
