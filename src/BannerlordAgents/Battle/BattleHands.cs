using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Newtonsoft.Json;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// Carries the agent's words out on its formations with the orders the game itself has (ontology areas battle-orders, battle-forming, battle-placing), and hands them back to
    /// the game's AI. Used only from OnMissionTick, when the soldiers' own update isn't running. Work waits in a queue and is done in small portions, so no frame grows long.
    /// </summary>
    internal sealed partial class BattleHands
    {
        /// <summary>Time in a frame for giving orders, and for moving men between formations (ms).</summary>
        private const double OrderMs = 1.0, FormMs = 5.0;
        /// <summary>How far from a named place where nobody can stand a good spot may lie (m).</summary>
        private const float Near = 15f;
        /// <summary>A go with a next order has arrived when its front stands this close to the place and hardly moves (m, m/s).</summary>
        private const float Arrived = 6f, Standing = 0.5f;

        /// <summary>What one of its formations is doing for the agent.</summary>
        private sealed class Held
        {
            /// <summary>Null: it holds its ground.</summary>
            public BattleOrder Order;
            public string Key;
            public MovementOrder.MovementOrderEnum Move;
            public WorldPosition At;
            public Formation Target;
            public Agent Whom;
            public int Renewed;
            /// <summary>Where the game holds the order's point after we gave it: somebody else's march shows by it.</summary>
            public Vec2 Ordered;
            /// <summary>What the game made of the movement right after we gave it: TAOM puts its own charge in place of the game's for my riders.</summary>
            public MovementOrder.MovementOrderEnum Took;
            /// <summary>A written order: its rules, and the game order it has given last.</summary>
            public BattleRunner Rules;
            public BattleOrder Now;
            public bool NowOver;
            /// <summary>The step's order is one of the game's ready ways: the AI stays on while it lasts.</summary>
            public bool NowReady;
            public int Slow;
            /// <summary>It is time to read its rules.</summary>
            public bool Due;
            /// <summary>What comes next, the next step's order or the one after this, while its ground is still looked for (Follows); null: nothing waits.</summary>
            public BattleOrder Coming;
            /// <summary>Why it has ended, while what comes after it still waits: until then the formation goes on with what it does. null: it hasn't.</summary>
            public string Ends;
            /// <summary>Steps of a written order whose order was refused, or whose place was moved: told once each, however often the step gives it.</summary>
            public readonly HashSet<string> Refused = new HashSet<string>(), Moved = new HashSet<string>(), Narrow = new HashSet<string>();
            /// <summary>One of the game's ready ways carries it out: the formation's AI stays on (sieges). Without an order: it goes on in the way the game had it in.</summary>
            public bool Ready;
            /// <summary>The thing it strikes, or goes along with; and of a named place its width and the way it looks.</summary>
            public GameEntity Entity;
            /// <summary>The machine it works: when it no longer does, the order is done.</summary>
            public UsableMachine Machine;
            /// <summary>What is done at that machine itself, after the movement.</summary>
            public Action Go;
            public double? Width;
            public Vec2 Dir;
            /// <summary>The line its men stand along, when the order gave one.</summary>
            public Drawn Drawn;
            /// <summary>When its line closes up into a shield wall (battle time); 0: not to happen; below 0: done.</summary>
            public float CloseAt;
            /// <summary>The width its front was given to fill the place (m); 0: none.</summary>
            public float Files;
            /// <summary>How many men have ground at that place; null where it isn't known.</summary>
            public int? Room;
            /// <summary>When its men at the place were counted last, and what came of it: a look at every man, so not in every frame.</summary>
            public float CountAt;
            public bool AtPlace;
            /// <summary>On my own side: what our own step sent its men to besides, to be called back from (BattleSiege.Helps).</summary>
            public List<UsableMachine> Joined;
            /// <summary>The game hasn't been given this order yet (Stays).</summary>
            public bool Anew;
            /// <summary>The castle's place it held when it was sent to work or told to stop: that stays its own, and it goes on holding it when the work is over.</summary>
            public Held Post;
            /// <summary>At least a handful of its men stood at the place at the last count.</summary>
            public bool Handful;
            /// <summary>Told to stop, it stands on along its line, whoever gave it that line (battle-shaped.ends).</summary>
            public bool Lined;
            /// <summary>Falling back, it has come to the field's edge and was halted there (StopAtTheEdge).</summary>
            public bool AtEdge;
            /// <summary>Men came into an empty formation by themselves, and the agent doesn't know of it yet: neither a wake nor a look of its own has shown it.</summary>
            public bool New;
        }

        private readonly Mission _mission;
        private readonly BattleField _field;
        private readonly Held[] _held = new Held[BattleSeat.Slots];
        private readonly Formation[] _wentTo = new Formation[BattleSeat.Slots];
        /// <summary>The men the agent moved out of each place: only they are sent on when the game puts them back there.</summary>
        private readonly HashSet<Agent>[] _sent = new HashSet<Agent>[BattleSeat.Slots];
        private readonly Queue<Func<Func<bool>, bool>> _todo = new Queue<Func<Func<bool>, bool>>();
        private readonly List<string> _told = new List<string>(), _things = new List<string>();
        private readonly Stopwatch _sw = new Stopwatch();

        /// <summary>Its formations are under its orders now.</summary>
        internal bool Leads { get; private set; }
        /// <summary>Called when an order, a place or a move of men was carried out: with the first one the agent leads.</summary>
        internal Action Carried = () => { };
        /// <summary>Formations it emptied itself: their end is no news for the desk.</summary>
        internal Action<string> Emptied = n => { };
        /// <summary>The castle's part; null in the field.</summary>
        internal BattleSiege Castle;
        internal bool MayForm = true;
        /// <summary>The field with arrows, shields and morale, for written orders that ask about them.</summary>
        internal Func<BattleMoment> Full;

        internal BattleHands(Mission mission, BattleField field) { _mission = mission; _field = field; }

        private Team Own => _field.Own;
        private Agent General => _field.Seat.General;

        /// <summary>What became of the last answer, a line each, for the next wake.</summary>
        internal List<string> TakeTold() { var l = new List<string>(_told); _told.Clear(); return l; }
        /// <summary>Something happened to an order: for the enemy's agent a cause to be woken; on my side it is told to me (kind) or only noted.</summary>
        private void Thing(string kind, string name, string line) { if (Book == null) _things.Add(line); else if (kind == null) Book.Note(line); else Book.Tell(kind, line, name); }
        /// <summary>Causes for a wake: orders that ended.</summary>
        internal List<string> TakeThings() { var l = new List<string>(_things); _things.Clear(); return l; }
        internal void Tell(string line) => _told.Add(line);
        internal bool Busy => _todo.Count > 0;

        // ---------------------------------------------------------------- an answer

        /// <summary>Men first, then the orders, in the answer's own order. now and ground: read afresh when their turn comes.</summary>
        internal void Take(BattleAnswer a, Func<BattleMoment> now, BattleGround ground)
        {
            foreach (string f in a.Faults) Tell("not understood: " + f);
            KeepWritten(a);
            foreach (BattleMove m in a.Men) Queue(m, now);
            foreach (BattleEngineOrder e in a.Engines)
            {
                BattleEngineOrder engine = e;
                _todo.Enqueue(_ => { string no = BattleCheck.Engine(engine, now(), ground) ?? (Castle == null ? "this is no siege" : Castle.Aim(engine)); Tell(engine.Said + ": " + (no == null ? "given" : no.Length == 0 ? "as before" : "not given, " + no)); return true; });
            }
            foreach (BattleOrder o in a.Orders)
            {
                BattleOrder order = o;
                Seek(order, now, ground);
                _todo.Enqueue(_ => { string no = Give(order, now(), ground); if (string.IsNullOrEmpty(no)) Carried(); Tell(order.Said + ": " + (no == null ? "given" : no.Length == 0 ? "as before" : "not given, " + no)); return true; });
            }
            // in how many answers a "retreat" was refused for the word, not how often
            _todo.Enqueue(_ => { if (_refusedForWord) Refused++; _refusedForWord = false; return true; });
            bool retreats = a.Orders.Any(o => BattleText.Same(o.Do, "retreat"));
            _todo.Enqueue(_ => { _answered = true; _sweep |= retreats; Answered(a); return true; });
        }

        /// <summary>In this frame the last order of an answer was given; and that answer sent somebody off the field, so whoever had come meanwhile is looked for once.</summary>
        private bool _answered, _sweep;

        /// <summary>The army is taken over: the game's AI lets go of each of its formations, which hold their ground until an order comes.</summary>
        internal void TakeOver()
        {
            if (Leads || Book != null) return;
            Leads = true;
            Castle?.TakeOver();
            for (int s = 0; s < 8; s++)
            {
                Formation f = _field.Of(s);
                if (f.CountOfUnits == 0) continue;
                // in a siege whoever has no order yet goes on in the way the game had him in: on a wall, holding the ground means more than standing still
                if (_held[s] == null && Castle != null && f.IsAIControlled && !BattleSiege.Leaving(f)) _held[s] = new Held { Ready = true, New = !_known[s] };
                else if (_held[s] == null) Hold(f);
                else if (f.IsAIControlled && !_held[s].Ready) f.SetControlledByAI(false);
            }
        }

        /// <summary>
        /// The fight has begun, and the game and other mods have just changed formations: whoever has no order of the agent's holds his ground, and each is taken in hand anew at
        /// the next look over them (Watch).
        /// </summary>
        internal void TakeAgain() { Leads = false; TakeOver(); }

        /// <summary>
        /// The way back, and the one part that must always work: every formation goes back to the game's AI, which plans for them at once. Each step stands alone, so that
        /// one that fails doesn't keep the others from being done. Gives what failed, null when nothing did.
        /// </summary>
        internal Exception Release()
        {
            if (Book != null) return LetAll(true);
            Exception first = null;
            bool any = Leads;
            Leads = false;
            _todo.Clear();
            bool forced = _mission.ForceTickOccasionally;
            Array.Clear(_wentTo, 0, _wentTo.Length);
            Array.Clear(_sent, 0, _sent.Length);
            for (int s = 0; s < 8; s++)
            {
                _held[s] = null;
                Formation f = null;
                Alone(() => f = _field.Of(s), ref first);
                if (f == null) continue;
                bool ours = false;
                Alone(() => ours = !f.IsAIControlled, ref first);
                if (!ours) continue;
                any = true;
                Alone(() => { if (f.CountOfUnits > 0) f.SetFiringOrder(FiringOrder.FiringOrderFireAtWill); }, ref first);
                Alone(() => { if (f.CountOfUnits > 0) f.SetRidingOrder(RidingOrder.RidingOrderFree); }, ref first);
                Alone(() => AiOn(f), ref first);
            }
            // the castle also when nobody leads any more: an engine that was aimed after the army had gone back would keep its aim
            bool castles = any;
            if (Castle != null) Alone(() => castles = any || Castle.Touched, ref first);
            if (castles && Castle != null) { Exception castle = null; Alone(() => castle = Castle.GiveBack(), ref first); first = first ?? castle; }
            else if (any) Alone(() => { if (Own.ActiveAgents.Count > 0) Own.ResetTactic(); }, ref first);
            Alone(() => { if (_mission.ForceTickOccasionally != forced) _mission.ForceTickOccasionally = forced; }, ref first);
            return first;
        }

        /// <summary>The one door through which the game's AI is switched on for a formation. On my own side it is shut: my men never go to it because of my lieutenant.</summary>
        private void AiOn(Formation f) { if (Book == null) f.SetControlledByAI(true); }

        /// <summary>A formation with men has its AI off although nobody leads.</summary>
        internal bool Orphans()
        {
            for (int s = 0; s < 8; s++) { Formation f = _field.Of(s); if (f.CountOfUnits > 0 && !f.IsAIControlled) return true; }
            return false;
        }

        private static void Alone(Action a, ref Exception first)
        {
            try { a(); }
            catch (Exception e) { first = first ?? e; }
        }

        // ---------------------------------------------------------------- each frame

        /// <summary>What waits is done as far as the frame's time goes. all: everything at once, under the loading picture.</summary>
        internal void Work(bool all)
        {
            if (_todo.Count == 0) return;
            _sw.Restart();
            _all = all;
            try
            {
                while (_todo.Count > 0)
                {
                    if (!all && (Placed || _sw.Elapsed.TotalMilliseconds > OrderMs)) return;
                    if (_todo.Peek()(() => all || _sw.Elapsed.TotalMilliseconds < FormMs)) _todo.Dequeue();
                    else if (!all) return;
                }
            }
            finally
            {
                _all = false;
                if (all && BattleShaped.Now is BattleShaped b) b.Gave = false;
            }
        }

        /// <summary>Everything at once, under the loading picture: then no frame is waited for.</summary>
        private bool _all;
        /// <summary>A formation has got its places along a line in this frame, or in a scatter: the next one gets them in the next.</summary>
        private static bool Placed => BattleShaped.Now?.Gave == true;

        /// <summary>
        /// Its formations are looked over: whom the game or another mod gave back to the AI is taken again with the order he has, an order that can't go on ends and its next one
        /// begins, men in a place that was empty become a new formation that holds its ground. look: it is time to read the rules of written orders.
        /// </summary>
        internal void Watch(Func<BattleMoment> now, BattleGround ground, bool look)
        {
            StopAtTheEdge();
            if (!Leads || Busy || Book != null) return;
            bool sweep = _sweep;
            _sweep = false;
            // all orders are read against the same field: each of the two looks at it is made once at most, and only when one is needed
            BattleMoment plain = null, men = null;
            Func<BattleMoment> read = now, full = Full;
            now = () => men ?? plain ?? (plain = read());
            Func<BattleMoment> withMen = full == null ? now : () => men ?? (men = full());
            for (int s = 0; s < 8; s++)
            {
                Formation f = _field.Of(s);
                Held h = _held[s];
                if (f.CountOfUnits == 0)
                {
                    _known[s] = false;
                    if (h == null) continue;
                    _held[s] = null;
                    _field.Gone(s);
                    continue;
                }
                if (h == null)
                {
                    Formation to = _wentTo[s];
                    if (to != null && to.CountOfUnits > 0) Return(f, to, _sent[s]);
                    if (f.CountOfUnits == 0) continue;
                    string came = "men came into an empty formation: " + _field.Names.Own(s, BattleField.Kind(f)) + ", " + f.CountOfUnits + " so far; ";
                    // one formation that stood would call the retreat of the whole army off (battle-retreat.late-comers)
                    if (Retreat.Stands || sweep && OthersRun(s)) { SendOff(f); _things.Add(came + WithTheOthers); continue; }
                    Hold(f);
                    _held[s].New = true;
                    _things.Add(came + "it has no order and holds its ground where they arrive");
                    continue;
                }
                // they came while the orders for the others were still being given: the agent couldn't name them
                if (h.New && sweep && OthersRun(s)) { SendOff(f); _things.Add(_field.Names.Own(s, BattleField.Kind(f)) + ", the formation of men who had just come: " + WithTheOthers); continue; }
                if (!Turn(f, h, now, withMen, ground, look) || h.Drawn?.Waits == true) continue;
                bool ai = f.IsAIControlled;
                bool moved = h.Move == MovementOrder.MovementOrderEnum.Move && h.Renewed < 20 && f.OrderPosition.Distance(h.Ordered) > 3f;
                if (!ai && !moved && f.GetReadonlyMovementOrderReference().OrderEnum == h.Move) continue;
                if (++h.Renewed == 20) Log.Line("the battle agent: " + _field.Names.Own(s, BattleField.Kind(f)) + " was taken from it 20 times (its AI switched on, or its order changed)");
                f.SetControlledByAI(false);
                Apply(f, h);
            }
        }

        // ---------------------------------------------------------------- the retreat of the whole army

        /// <summary>The retreat of the agent's whole army (ontology area battle-retreat). My lieutenant's never counts as one.</summary>
        internal readonly BattleFullRetreat Retreat = new BattleFullRetreat();

        /// <summary>Is its whole army on a retreat by its orders? Looked at in each frame, after orders were given and its formations looked over.</summary>
        internal void LookAtRetreat()
        {
            if (Book != null) return;
            int men = 0, run = 0, one = 0;
            for (int s = 0; s < 8; s++)
            {
                if (_field.Of(s).CountOfUnits == 0) continue;
                men++;
                if (Runs(s)) { run++; one = s; }
            }
            bool stood = Retreat.Stands;
            // the game asks whether a whole army retreats only when a formation is given that order or another one. Where it became one because the last that stood has fallen, it is asked by
            // giving a formation that runs the same order again, which changes nothing else
            if (Retreat.Look(men, run, _mission.CurrentTime, _field.ToCome()) && !stood && run > 0)
            {
                _field.Of(one).SetMovementOrder(MovementOrder.MovementOrderRetreat);
                // nobody ordered it: the agent has to know, for it may want its reserve (battle-retreat.last-fallen)
                if (!_answered && !Busy) _things.Add("every formation you have left is on a retreat: no new men come until one of them gets another order");
            }
            _answered = false;
        }

        private const string WithTheOthers = "your whole army retreats, and they go with it";

        /// <summary>This formation is on a retreat by the agent's order.</summary>
        private bool Runs(int s) => _held[s] is Held h && !h.Ready && !h.NowReady && h.Move == MovementOrder.MovementOrderEnum.Retreat && !_field.Of(s).IsAIControlled && Runs(_field.Of(s));

        /// <summary>All other formations with men are on a retreat by the agent's order, those apart of which it doesn't know yet (battle-retreat.late-comers).</summary>
        private bool OthersRun(int but)
        {
            bool any = false;
            for (int s = 0; s < 8; s++)
            {
                if (s == but || _field.Of(s).CountOfUnits == 0) continue;
                if (Runs(s)) any = true;
                else if (_held[s]?.New != true) return false;
            }
            return any;
        }

        private readonly bool[] _known = new bool[BattleSeat.Slots];
        /// <summary>A wake went out, or the agent looked at the field: it knows of all its formations now. name: it looked at this one alone.</summary>
        internal void AllTold(string name = null)
        {
            for (int s = 0; s < 8; s++)
            {
                if (_field.Of(s).CountOfUnits == 0 || (name != null && _field.By(name) != _field.Of(s))) continue;
                _known[s] = true;
                if (_held[s] != null) _held[s].New = false;
            }
        }

        private static bool Runs(Formation f) => f.GetReadonlyMovementOrderReference().OrderEnum == MovementOrder.MovementOrderEnum.Retreat;

        /// <summary>The agent's own retreat for a formation it hasn't given one itself.</summary>
        private void SendOff(Formation f)
        {
            f.SetControlledByAI(false);
            Apply(f, _held[f.Index] = Sent(f));
        }

        private Held Sent(Formation f)
        {
            var o = new BattleOrder { Formation = _field.Names.Own(f.Index, BattleField.Kind(f)), Do = "retreat" };
            return new Held { Order = o, Key = Key(o), Move = MovementOrder.MovementOrderEnum.Retreat };
        }

        /// <summary>
        /// Nobody gives orders any more while its whole army runs: what still waited is dropped, and each formation keeps the retreat it has and nothing else, also where a written order gave
        /// it, whose rules would go on to another step (battle-retreat.stands-alone, led-off).
        /// </summary>
        internal void LetRun()
        {
            _todo.Clear();
            _sweep = false;
            for (int s = 0; s < 8; s++) if (_field.Of(s).CountOfUnits > 0 && Runs(s)) _held[s] = Sent(_field.Of(s));
        }

        /// <summary>
        /// Its whole army still runs, and the battle is decided or the agent is out: each of its formations stays on the retreat, whatever the game or another mod does to it, also one that men
        /// have just come into (battle-retreat.led-off, stands-alone). One that fails doesn't keep the others from it.
        /// </summary>
        internal void KeepRetreating()
        {
            Exception first = null;
            for (int s = 0; s < 8; s++)
            {
                Formation f = _field.Of(s);
                if (f.CountOfUnits > 0 && !Runs(s)) Alone(() => SendOff(f), ref first);
            }
            if (first != null) throw new InvalidOperationException("a formation couldn't be kept on the retreat: " + first.Message, first);
        }

        /// <summary>One held formation's turn: its order ends, its rules are read, its line closes up. False: nothing more is to be looked at for it this time.</summary>
        private bool Turn(Formation f, Held h, Func<BattleMoment> now, Func<BattleMoment> withMen, BattleGround ground, bool look)
        {
            if (h.Ends != null) { End(f, h, h.Ends, now, ground); return false; }
            if (h.Ready)
            {
                string done = look && h.Order != null ? Done(f, h) : null;
                if (done != null) End(f, h, done, now, ground);
                else if (!f.IsAIControlled) AiOn(f);
                return false;
            }
            if (h.Rules != null)
            {
                if (!h.NowReady && !h.NowOver && h.Now.Do != "go" && h.Now.Do != "shape" && Over(f, h) != null) Stand(f, h);
                // its rules may give a line: after one that was given in this frame they are read in the next
                h.Due |= look;
                // while the order of its next step waits for its ground they aren't read: it would be given twice, or lost
                if (h.Coming is BattleOrder step) { if (Follows(step)) { h.Coming = null; Step(f, h, step, now(), ground); } }
                else if (h.Due && !Placed) { h.Due = false; Run(f, h, h.Rules.LooksAtMen ? withMen() : now(), ground); }
                if (_held[f.Index] != h) return false;
                if (h.NowReady) { if (!f.IsAIControlled) AiOn(f); return false; }
            }
            else
            {
                string over = Over(f, h);
                if (over != null) { End(f, h, over, now, ground); return false; }
            }
            if (h.CloseAt > 0 && _mission.CurrentTime >= h.CloseAt)
            {
                h.CloseAt = -1;
                f.SetArrangementOrder(ArrangementOrder.ArrangementOrderShieldWall);
                if (h.Width.HasValue) Width(f, h, true);
            }
            // as men fall the game can draw a front together by two men for good: one that has to be as wide as its place is given its width again
            if (look && h.CloseAt <= 0 && h.Width.HasValue && (h.Now ?? h.Order)?.Fit == true && h.Files > 0 && f.Arrangement.FlankWidth < h.Files - 0.5f * (f.UnitDiameter + f.Interval)) Width(f, h, false);
            return true;
        }

        /// <summary>The two of the game's ready ways that have an end: a side is taken back, and archers at a post have nothing left to shoot.</summary>
        private string Done(Formation f, Held h)
            => h.Order.Do == "take back" && Castle.Retaken(h.Order.Side) ? "the side is yours again" : h.Order.Do == "shoot from" && !BattleSiege.Shooters(f) ? "nobody in it has anything left to shoot" : null;

        /// <summary>Why this order can't go on or is done; null while it stands.</summary>
        private string Over(Formation f, Held h)
        {
            BattleOrder o = h.Now ?? h.Order;
            if (o == null) return null;
            if (h.Target != null && h.Target.CountOfUnits == 0) return o.Target + " is gone";
            switch (o.Do)
            {
                case "follow":
                    return !_field.Lives(h.Whom) || h.Whom.IsRunningAway ? o.Whom + (BattleText.Same(o.Whom, "general") ? " has fallen or left the field" : " has lost its captain") : null;
                case "charge" when Castle != null && Castle.ChargeOpensGates(f):
                    return "too few of theirs are inside, and on a charge the men would open your own gates";
                case "fall back":
                    return h.AtEdge ? AtTheEdge : null;
                case "strike":
                    // the game itself ends it only then; any other change is somebody else's
                    return h.Entity?.GetFirstScriptOfType<UsableMachine>()?.IsDestroyed != false ? o.Thing + " is destroyed or gone" : null;
                case "work" when h.Machine != null && BattleSiege.Done(h.Machine) is string done:
                    return o.Thing + " " + done;
                case "work" when h.Machine is CastleGate gate && !gate.IsUsedByFormation(f):
                    return o.Thing + " is " + (gate.IsDestroyed ? "destroyed" : gate.IsGateOpen ? "open" : "shut") + " now";
                case "work" when h.Machine != null && !h.Machine.IsUsedByFormation(f):
                    return "it no longer works at " + o.Thing + (h.Machine.IsDestroyed ? ", which is destroyed" : "");
                case "leave" when o.Then != null:
                    return "it has left " + o.Thing;
                case "work" when h.Move == MovementOrder.MovementOrderEnum.FollowEntity && f.GetReadonlyMovementOrderReference().OrderEnum != MovementOrder.MovementOrderEnum.FollowEntity:
                    // the game itself ends it only when a tower arrives, for it sends the men up then, or when a machine is wrecked; any other change is somebody else's
                    return h.Machine == null || h.Machine.IsDestroyed || h.Machine.IsDeactivated ? o.Thing + " is gone" : h.Machine is SiegeTower tower && tower.HasArrivedAtTarget ? o.Thing + " has arrived" : null;
                case "charge":
                    return h.Target == null && f.GetReadonlyMovementOrderReference().OrderEnum == MovementOrder.MovementOrderEnum.Stop ? "no enemy is left on the field" : null;
                case "go":
                case "shape":
                    return (h.Now != null || o.Then != null) && AtPlace(f, h) ? "it has arrived" : null;
                default: return null;
            }
        }

        /// <summary>
        /// Its front stands at the place and has come to rest. In a castle that may never be, because men without ground crowd elsewhere and draw the front away: there it has also arrived
        /// when most of its men stand at the place, or as many as have ground there (battle-talk.arrived).
        /// </summary>
        private bool AtPlace(Formation f, Held h)
        {
            if (h.Drawn != null && BattleShaped.On(f) is ShapedHeld line) return BattleShaped.Reached(line);
            bool front = f.CurrentPosition.Distance(h.At.AsVec2) <= Arrived && f.CachedCurrentVelocity.Length < Standing;
            if (Castle == null || (front && (h.Now ?? h.Order)?.At?.Name == null)) return front;
            float now = _mission.CurrentTime;
            if (now >= h.CountAt || now < h.CountAt - 1f)
            {
                h.CountAt = now + 0.5f;
                int there = _field.There(f, Ordered(f.Index));
                h.AtPlace = BattleBlocks.Arrived(there, f.CountOfUnits, h.Room);
                h.Handful = there >= Few(f);
            }
            // a front that rests below a wall, where men queue for the ladder, lies close to the place on the flat, and nobody is there
            return h.AtPlace || (front && h.Handful);
        }

        /// <summary>So many of its men at a place are enough to hold it for the others.</summary>
        private static int Few(Formation f) => Math.Min(BattleGathering.Fewest, f.CountOfUnits);

        /// <summary>Where a formation's order sends it; null when it names no place.</summary>
        internal BattleOrdered Ordered(int slot) => Ordered(slot, _held[slot]);

        private BattleOrdered Ordered(int slot, Held h)
        {
            BattleOrder o = h?.Now ?? h?.Order;
            if (o == null) return null;
            if (h.Ready || h.NowReady)
            {
                if (o.Do == "shoot from") return Castle?.Where(o.At?.Name);
                // holding a side the game's way: the men wait behind it and step up when it is threatened, so what counts is where the game sends them at the moment
                Formation f = _field.Of(slot);
                return o.Do != "hold side" || f.GetReadonlyMovementOrderReference().OrderEnum != MovementOrder.MovementOrderEnum.Move ? null : new BattleOrdered { At = f.OrderGroundPosition, Dir = f.Direction };
            }
            if ((o.Do != "go" && o.Do != "shoot from" && o.Do != "hold side" && o.Do != "shape") || !h.At.IsValid) return null;
            return new BattleOrdered { At = h.At.GetGroundVec3(), Dir = o.Face == null ? h.Dir : Vec2.Zero, Room = h.Room };
        }

        /// <summary>
        /// The named place of a castle its order sends it to, once a handful of its men stand there: who stays, stays there. Its own middle would be the wrong place, because most of
        /// a storm still queues outside when the first ones have won the wall. Men at work, or told to stop, still hold the place from which they were sent (Post). In the middle of
        /// the fight for a side, when a charge names no place, it is that side's own. Null: no such place, and it stays where it stands.
        /// </summary>
        private Held Stays(Formation f, Held h)
        {
            BattleOrder o = h?.Now ?? h?.Order;
            if ((h == null || !h.Ready && !h.NowReady) && Line(f, h) is Drawn d)
            {
                // the line stands on as if I had drawn it (battle-shaped, section 7), also when it was given once or its men have been told to stop along it before
                BattleOrder l = d.Order;
                var line = new BattleOrder { Formation = l.Formation, Do = "shape", Along = l.Along, Edge = l.Edge, Face = l.Face, Width = l.Width, Shape = l.Shape, Ride = l.Ride, Shoot = l.Shoot };
                var stays = new Held { Order = line, Key = Key(line), Move = MovementOrder.MovementOrderEnum.Move, Drawn = d };
                Stands(f, stays, BattleShaped.On(f));
                return stays;
            }
            if (Castle == null || o == null || h.Ready || h.NowReady || f.CountOfUnits == 0) return null;
            int few = Few(f);
            if (!h.NowOver && h.Move == MovementOrder.MovementOrderEnum.Move && o.Do == "go" && o.At?.Name != null && _field.There(f, Ordered(f.Index, h)) >= few)
            {
                // the same march without what was to follow it
                var same = new BattleOrder { Formation = o.Formation, Do = "go", At = o.At, Face = o.Face, Width = o.Width, Fit = o.Fit, Shape = o.Shape, Ride = o.Ride, Shoot = o.Shoot };
                return new Held { Order = same, Key = Key(same), Move = h.Move, At = h.At, Dir = h.Dir, Width = h.Width, Files = h.Files, Room = h.Room, CloseAt = h.CloseAt, Ordered = h.Ordered, Took = h.Took };
            }
            if (h.Post is Held p && _field.There(f, Ordered(f.Index, p)) >= few) return new Held { Order = p.Order, Key = p.Key, Move = p.Move, At = p.At, Dir = p.Dir, Width = p.Width, Room = p.Room, Anew = true };
            string side = h.Order?.Do == "rules" ? h.Order.Side : null;
            if (side == null || Castle.Up(f, side) < few || !(Castle.Stand(Castle.PlaceOf(side)) is BattleStand s)) return null;
            var go = new BattleOrder { Formation = h.Order.Formation, Do = "go", At = new BattleSpot { Name = Castle.PlaceOf(side) } };
            return new Held { Order = go, Key = Key(go), Move = MovementOrder.MovementOrderEnum.Move, At = s.At, Dir = s.Dir, Room = s.Room, Anew = true };
        }

        /// <summary>
        /// Its order has ended, and the next one begins. That one's ground is looked for first, a part in each frame: until it is known the formation goes on with what it does, and nothing is said yet
        /// (battle-shaped.way-in-steps).
        /// </summary>
        private void End(Formation f, Held h, string why, Func<BattleMoment> now, BattleGround ground)
        {
            string name = _field.Names.Own(f.Index, BattleField.Kind(f)), line = h.Order.Said + " ended: " + why;
            BattleOrder next = h.Order.Then;
            // no way in is left: what was to follow a storm can't
            bool stuck = BattleSiegeOrders.Ours(h.Order.Rules) != null && BattleSiegeOrders.NoWay(why);
            if (stuck) next = null;
            if (next != null)
            {
                next.Formation = name;
                if (h.Ends == null) { h.Ends = why; h.Coming = First(next, now, ground); }
                if (!Follows(h.Coming)) return;
            }
            MyTold said = Ended(f, h, why, now);
            // a place that its men hold is kept, whatever ended the order. Only a storm without a way in stands where it is
            Held stays = BattleSiegeOrders.NoWay(why) ? null : Stays(f, h);
            string no = null, stands = stays == null ? "it holds its ground" : stays.Drawn != null ? "it stays along its line" : "it stays at " + stays.Order.At.Name;
            if (next != null) no = Give(next, now(), ground);
            if (next == null || !string.IsNullOrEmpty(no)) { Leaves(f, h.Machine, null); if (stays == null) Hold(f); else { _held[f.Index] = stays; if (stays.Anew) Apply(f, stays); } }
            if (said != null)
            {
                // one end is told once: in the words about the place, with what comes next
                Book.Note(line);
                Book.Tell(said.Kind, said.Text + (stuck && h.Order.Then != null ? " Its next order isn't given." : next == null ? "" : string.IsNullOrEmpty(no) ? " Now: " + next.Words + "." : " Its next order wasn't given (" + next.Words + "): " + no + "."), said.Formation);
                return;
            }
            Thing(why == "it has arrived" ? null : "broken", name, line + (next == null ? "; " + stands + (stuck && h.Order.Then != null ? ", and its next order isn't given" : "") : string.IsNullOrEmpty(no) ? "; now: " + next.Said : "; its next order wasn't given (" + next.Said + "): " + no + "; " + stands));
        }

        internal bool Holds(int slot) => _held[slot] != null;

        /// <summary>What its order is to work at; null when it isn't one to work.</summary>
        internal UsableMachine WorksAt(Formation f)
            => f.Team == Own && _field.Seat.Has(f.Index) && _held[f.Index] is Held h && (h.Now ?? h.Order)?.Do == "work" ? h.Machine : null;

        /// <summary>What a formation is doing for the agent, in words.</summary>
        internal string Doing(int slot)
        {
            Held h = _held[slot];
            if (h == null) return Leads ? null : "the game's AI leads it";
            return h.Order == null && h.Ready ? "goes on as the game's AI had it, until you give it an order" : h.Order == null ? "holds its ground" : h.Rules == null ? h.Order.Words : h.Order.Words + " (step " + h.Rules.Step + ": " + h.Now.Words + ")";
        }

        // ---------------------------------------------------------------- one order

        /// <summary>Null: given. "": the formation is doing just that already. Else why it can't be given, in words for the agent.</summary>
        internal string Give(BattleOrder o, BattleMoment now, BattleGround ground)
        {
            string no = BattleCheck.Order(o, now, ground);
            if (no != null) return no;
            Formation f = _field.By(o.Formation);
            if (f == null || f.CountOfUnits == 0) return "there is no formation called \"" + o.Formation + "\" with men in it";
            if (BattleRetreat.Not(o, NoRetreat) is string end) return Refuse(end);
            bool cut = BattleRetreat.Cut(o, NoRetreat);
            if (cut) Refuse(NoRetreat);
            string key = Key(o);
            Held was = _held[f.Index];
            // also when the rest is what it does already: else it would go on counting on the retreat
            if (cut) Tell(o.Said + ": the \"retreat\" that was to follow is left out, " + NoRetreat);
            if (was != null && was.Key == key)
            {
                // the one order that counts when it is given again unchanged: scattered men look anew where the enemy stands now
                if (o.Face == null || !BattleText.Same(o.Face.Word, "enemy") || !BattleShaped.Scatters(f)) return "";
                BattleShaped.Now.Faces(f, null);
                return null;
            }
            // the line it stands along already, with another word to shooting, riding or facing: its men aren't laid out anew for that
            if (o.Do == "shape" && Again(o, f, was, key, now, out no)) return no;
            // on my own side the ways to storm, hold and take back are steps of our own, made of the game's ordinary orders
            if (Castle != null && Book != null && BattleSiegeOrders.Instead(o) is BattleOrder steps) return Start(steps, f, key, now, ground);
            if (Castle != null)
            {
                string s = Castle.Ready(o, f);
                if (s != null && s.Length > 0) return s;
                if (s != null)
                {
                    _held[f.Index] = new Held { Order = o, Key = key, Ready = true };
                    if (!_toldGameChooses && (o.Shape != null || o.Width.HasValue || o.Fit || o.Face != null || o.Shoot == false || o.Ride != null))
                    {
                        _toldGameChooses = true;
                        Tell(o.Said + ": the game itself chooses shape, width, facing and shooting in this way of fighting");
                    }
                    if (o.Then != null && o.Do != "take back" && o.Do != "shoot from") Tell(o.Said + ": this order has no end of its own, so the next one after it won't come");
                    return null;
                }
            }
            if (o.Do == "rules") return Start(o, f, key, now, ground);
            var h = new Held { Order = o, Key = key };
            no = Ways(o, f, h);
            if (no != null) return no;
            if (f.IsAIControlled) f.SetControlledByAI(false);
            Over(f, was, h);
            _held[f.Index] = h;
            Apply(f, h);
            if (o.Do == "shape" && h.Drawn == null) return Back(f, was);
            Join(f, h);
            Going(f, h, o, now);
            return null;
        }

        /// <summary>Why the agent's army has no "retreat" in this battle (battle-retreat.none-there); null when it may retreat. My lieutenant's men always may.</summary>
        private string NoRetreat => Book != null ? null : ByBattle ?? AtAllCosts;
        private string ByBattle => Castle != null ? BattleRetreat.Not(BattleKinds.Storm, Castle.Storms ? "attacker" : "defender", true) : BattleRetreat.Not(About?.Kind, About?.Side, false, About?.OpenRetreat == true);

        /// <summary>BattleWord.NoRetreat once the fight has begun under a word that says "at all costs"; else null. Where the battle allows no retreat its own reason goes before it.</summary>
        internal string AtAllCosts;
        /// <summary>In how many answers a "retreat" was refused for that word.</summary>
        internal int Refused { get; private set; }
        private bool _refusedForWord;
        /// <summary>Gives the reason back, and notes when it is the word's.</summary>
        private string Refuse(string why) { _refusedForWord |= AtAllCosts != null && why.EndsWith(AtAllCosts, StringComparison.Ordinal); return why; }

        /// <summary>It stays: at the castle's place it holds, else where it stands. was: what it did until now.</summary>
        private void Rest(Formation f, Held h, Held was)
        {
            h.Post = Stays(f, was);
            h.At = h.Post?.At ?? Here(f);
            h.Dir = h.Post?.Dir ?? Vec2.Zero;
        }

        /// <summary>It has been said in this battle that the game chooses shape, width and facing in its ready ways.</summary>
        private bool _toldGameChooses;

        /// <summary>What an order comes to in the game: its movement, place, target and man. Null, or why it can't be given.</summary>
        private string Ways(BattleOrder o, Formation f, Held h)
        {
            h.AtEdge = false;
            switch (o.Do)
            {
                case "hold side":
                    // nothing threatens that side: the men go to its place and stand there
                    string place = Castle?.PlaceOf(o.Side);
                    if (place == null) return "the castle has no place to hold on the " + o.Side;
                    string gone = Spot(new BattleSpot { Name = place }, f, h);
                    if (gone != null) return gone;
                    h.Move = MovementOrder.MovementOrderEnum.Move;
                    break;
                case "go":
                case "shoot from":
                    string where = Spot(o.At, f, h);
                    if (where != null) return where;
                    if (h.Room < f.CountOfUnits) Tell(_field.Name(f) + ": there is ground for about " + h.Room + " men at " + o.At + ", it has " + f.CountOfUnits + "; the others crowd near it");
                    h.Move = MovementOrder.MovementOrderEnum.Move;
                    if (o.Do == "shoot from") { o.Shape = o.Shape ?? "scattered"; o.Shoot = true; }
                    break;
                case "shape":
                    string along = Shaped(o, f, h);
                    if (along != null) return along;
                    h.Move = MovementOrder.MovementOrderEnum.Move;
                    break;
                case "strike":
                    if (Castle == null) return "there is nothing here to strike";
                    h.Entity = Castle.ToStrike(o.Thing, out string cant);
                    if (h.Entity == null) return cant ?? o.Thing + " can't be struck";
                    h.Move = MovementOrder.MovementOrderEnum.AttackEntity;
                    break;
                case "work":
                case "leave":
                    if (Castle == null) return "there is nothing here to work at";
                    string no = Castle.Work(o, f, out h.Entity, out h.Machine, out h.Go);
                    if (no != null) return no;
                    h.Move = h.Entity != null ? MovementOrder.MovementOrderEnum.FollowEntity : MovementOrder.MovementOrderEnum.Move;
                    // whoever holds a place stays there while some of his men work. With a ram or a tower all go along and give it up (battle-siege.goes-along)
                    if (h.Entity == null) Rest(f, h, _held[f.Index]);
                    break;
                case "charge" when Castle != null && Castle.ChargeOpensGates(f): return "too few of theirs are inside, and on a charge your men would open your own gates";
                case "stop": h.Move = MovementOrder.MovementOrderEnum.Move; Halt(o, f, h); break;
                case "charge": h.Move = MovementOrder.MovementOrderEnum.Charge; break;
                case "advance": h.Move = MovementOrder.MovementOrderEnum.Advance; break;
                case "fall back": h.Move = MovementOrder.MovementOrderEnum.FallBack; break;
                case "retreat" when NoRetreat != null: return NoRetreat;
                case "retreat": h.Move = MovementOrder.MovementOrderEnum.Retreat; break;
                case "follow":
                    h.Whom = BattleText.Same(o.Whom, "general") ? General : _field.By(o.Whom)?.Captain;
                    if (!_field.Lives(h.Whom)) return BattleText.Same(o.Whom, "general") ? "the general is not on the field" : o.Whom + " has no captain to follow";
                    if (h.Whom.Formation == f) return "a formation can't follow a man of its own";
                    h.Move = MovementOrder.MovementOrderEnum.Follow;
                    break;
                default: return "\"" + o.Do + "\" is not possible here";
            }
            if (o.Target != null && (h.Target = _field.TheirsBy(o.Target)) == null) return "there is no formation of theirs called \"" + o.Target + "\"";
            if (h.Move == MovementOrder.MovementOrderEnum.FallBack && NearTheEdge(f, h.Target)) return NoWayBack;
            return null;
        }

        // ---------------------------------------------------------------- written orders

        /// <summary>The agent's own written orders by name; mine are looked up after them.</summary>
        internal readonly Dictionary<string, BattleWritten> Shelf = new Dictionary<string, BattleWritten>(StringComparer.OrdinalIgnoreCase);
        /// <summary>A look at one written order may take so long (ms), and be too slow at so many looks running before it is stopped.</summary>
        private const double RuleMs = 1.0;
        private const int SlowLooks = 3;

        /// <summary>The written orders an answer brings, once: it may have been weighed before it is carried out (Would).</summary>
        internal void KeepWritten(BattleAnswer a)
        {
            foreach (KeyValuePair<string, string> w in a.Write) Keep(w.Key, w.Value);
            a.Write.Clear();
        }

        /// <summary>A written order of the agent's own, new or changed: checked as a whole before it can ever run.</summary>
        internal void Keep(string name, string definition, bool quiet = false)
        {
            BattleWritten w = BattleWritten.Read(definition, out List<string> faults, name);
            if (Book != null) faults.AddRange(BattleWritten.NotOnMySide(w));
            if (w != null && BattleWritten.Ours(name) != null) faults.Add("one of the orders that are always there has that name");
            if (faults.Count > 0) { Tell("the written order \"" + name + "\" was refused: " + string.Join("; ", faults)); return; }
            Shelf[w.Name] = w;
            string end = BattleRetreat.Not(w, NoRetreat);
            if (!quiet) Tell("the written order \"" + w.Name + "\" " + (end == null ? "can be used" : "is kept for other battles and can't be used in this one: " + end));
        }

        private string Start(BattleOrder o, Formation f, string key, BattleMoment now, BattleGround ground)
        {
            if (!Shelf.TryGetValue(o.Rules.Trim(), out BattleWritten def)) def = BattleWritten.Ours(o.Rules);
            if (BattleRetreat.Not(def, NoRetreat) is string end) return Refuse(end);
            BattleRunner r = BattleRunner.Start(def, o, now, out string refused, ground, Castle?.Storms);
            if (r == null) return refused;
            BattleRun first = r.Look(now, false);
            if (first.Ended != null) return "it ended at once: " + first.Ended;
            var h = new Held { Order = o, Key = key, Rules = r };
            string no = Inner(f, h, first.Give ?? new BattleOrder { Formation = o.Formation, Do = "stop" }, now, ground);
            if (no != null) return no;
            Over(f, _held[f.Index], h);
            _held[f.Index] = h;
            Join(f, h);   // once more: the order before it may have had the same machine, and has just called its men off
            Going(f, h, ForSide(o) ? o : h.Now, now);
            return null;
        }

        private void Run(Formation f, Held h, BattleMoment now, BattleGround ground)
        {
            bool done = !h.NowReady && (h.NowOver || Over(f, h) != null);
            var sw = Stopwatch.StartNew();
            BattleRun run = h.Rules.Look(now, done);
            // only the reading of the rules counts: what the game needs for a new order, which any change of step brings, is not theirs
            double took = sw.Elapsed.TotalMilliseconds;
            // whatever its men have left meanwhile is ours no more: when I send them there myself, they aren't called back from it
            h.Joined?.RemoveAll(m => !m.IsUsedByFormation(f));
            // a ladder that comes to the wall only now, a gate that opens only now
            if (h.Now?.Help == true && Castle != null) (h.Joined ?? (h.Joined = new List<UsableMachine>())).AddRange(Castle.Helps(f, h.Now.At?.Name));
            foreach (string c in run.Calls) Thing("asked", h.Order.Formation, h.Order.Formation + " calls: " + c);
            if (run.Ended != null) { End(f, h, run.Ended, () => now, ground); return; }
            if (run.Give != null) { if (Follows(run.Give)) Step(f, h, run.Give, now, ground); else h.Coming = run.Give; }
            h.Slow = took > RuleMs ? h.Slow + 1 : 0;
            if (h.Slow >= SlowLooks) End(f, h, "its rules took too much of the game's time", () => now, ground);
        }

        /// <summary>The order of its rules' step is given. When it can't be done the formation stands where it is until the rules go on.</summary>
        private void Step(Formation f, Held h, BattleOrder o, BattleMoment now, BattleGround ground)
        {
            string no = Inner(f, h, o, now, ground);
            if (no == null) return;
            h.Rules.Refused();   // a way that isn't there yet can be there at the next try
            if (h.Refused.Add(h.Rules.Step)) Tell(h.Order.Said + ", step " + h.Rules.Step + ": " + o.Words + " can't be done, " + no);
            Stand(f, h);
        }

        /// <summary>A step's order for the game. One that asks for what the formation is doing already isn't given again.</summary>
        private string Inner(Formation f, Held h, BattleOrder o, BattleMoment now, BattleGround ground)
        {
            string no = BattleCheck.Order(o, now, ground);
            if (no != null) return no;
            if (Castle != null)
            {
                string s = Castle.Ready(o, f);
                if (s != null && s.Length > 0) return s;
                if (s != null) { h.Now = o; h.NowReady = true; h.NowOver = false; h.Target = null; h.Whom = null; return null; }
            }
            // the same line once more: its men stand along it, or are on their way
            if (o.Do == "shape" && h.Now?.Do == "shape" && !h.NowOver && h.Drawn?.Key == LineKey(o) && BattleShaped.On(f) != null) { h.Now = h.Drawn.Order = o; Look(f, null, o.Ride, o.Shoot, null, null); return null; }
            var n = new Held();
            int told = _told.Count;
            no = Ways(o, f, n);
            if (_told.Count > told && !h.Moved.Add(h.Rules.Step)) _told.RemoveRange(told, _told.Count - told);
            if (no != null) return no;
            // what the step before had sent its men to besides is over with it, unless this one asks for the same
            if (h.Joined != null && !o.Help) { BattleSiege.CallBack(f, h.Joined); h.Joined = null; }
            bool same = h.Now != null && !h.NowReady && h.Now.Do == o.Do && h.Entity == n.Entity && ReferenceEquals(h.Machine, n.Machine) && h.Move == n.Move && h.Target == n.Target && h.Whom == n.Whom && o.Shape == null && o.Face == null && o.Width == null && o.Ride == null && o.Shoot == null;
            if (same && (n.Move != MovementOrder.MovementOrderEnum.Move || o.Do == "stop" || h.At.AsVec2.Distance(n.At.AsVec2) < 3f)) { h.Now.Help = o.Help; h.Go = n.Go; Join(f, h); return null; }
            Leaves(f, h.Machine, n.Machine);
            h.Go = n.Go;
            h.Post = n.Post;
            h.Now = o; h.NowOver = false; h.NowReady = false; h.Move = n.Move; h.At = n.At; h.Target = n.Target; h.Whom = n.Whom; h.Entity = n.Entity; h.Machine = n.Machine; h.Width = n.Width; h.Dir = n.Dir; h.CloseAt = 0; h.Files = 0; h.Room = n.Room; h.CountAt = 0; h.AtPlace = false; h.Drawn = n.Drawn; h.Lined = n.Lined;
            if (_held[f.Index] == h) Going(f, h, o, now);
            if (f.IsAIControlled) f.SetControlledByAI(false);
            Apply(f, h);
            if (o.Do == "shape" && h.Drawn == null) return NoLine;
            Join(f, h);
            return null;
        }

        /// <summary>Its men go to the machine its order names, and to what a step that holds a side does besides. Always last: a charge that ends with the new movement takes them off gates and ladders.</summary>
        private void Join(Formation f, Held h)
        {
            h.Go?.Invoke();
            if (h.Now?.Help == true && Castle != null) (h.Joined ?? (h.Joined = new List<UsableMachine>())).AddRange(Castle.Helps(f, h.Now.At?.Name));
        }

        /// <summary>Within a written order: what it did can't go on, and it stands where it is until the order's rules go on.</summary>
        private void Stand(Formation f, Held h)
        {
            Leaves(f, h.Machine, null);
            Rest(f, h, h);
            h.Lined = h.Post?.Drawn != null;   // nobody told it to stop: on its way to a line it goes on
            h.Go = null;
            h.Now = new BattleOrder { Formation = h.Order.Formation, Do = "stop" };
            h.NowOver = true; h.NowReady = false; h.Move = MovementOrder.MovementOrderEnum.Move; h.Target = null; h.Whom = null; h.Entity = null; h.Machine = null; h.Width = null; h.CloseAt = 0; h.Files = 0; h.Room = null; h.Drawn = null;
            Apply(f, h);
        }

        private static string Key(BattleOrder o)
        {
            var c = new Dictionary<string, object> { ["o"] = o };
            string s = JsonConvert.SerializeObject(c);
            return o.Why == null ? s : s.Replace(JsonConvert.SerializeObject(o.Why), "null");
        }

        /// <summary>The game's own calls for an order: shape, horses, shooting, width and facing first, the movement next, the target last (every movement order clears it).</summary>
        private void Apply(Formation f, Held h)
        {
            BattleOrder o = h.Now ?? h.Order;
            // told to stop while it stands along a line: it stays along it
            bool lined = o?.Do == "stop" && h.Lined && BattleShaped.On(f) != null;
            if (o?.Do == "shape" && h.Drawn != null || lined)
            {
                if (!lined) Give(f, h);
                else
                {
                    // what the order says besides holds along the line too (battle-shaped.other-words)
                    Look(f, null, o.Ride, o.Shoot, null, null);
                    if (o.Face != null) BattleShaped.Now.Faces(f, Facing(o.Face));
                }
                h.Ordered = f.OrderPosition;
                h.Took = f.GetReadonlyMovementOrderReference().OrderEnum;
                return;
            }
            // on the way to a line, or with another shape, the line is over: also when they stop so near to its middle that the game would take it for the same march
            if (o?.Do == "stop" && !h.Lined) BattleShaped.On(f)?.End();
            if (o != null && o.Fit && h.Width.HasValue) Fit(f, h, o);
            else if (o != null) Look(f, o.Shape, o.Ride, o.Shoot, o.Width, o.Face);
            if (o != null && o.Face == null && h.Dir.Length > 0.5f) f.SetFacingOrder(FacingOrder.FacingOrderLookAtDirection(h.Dir));
            // scattered men told to stop on their way to their places stop where they are (battle-shaped.scatter-stops). A step that can't go on isn't told so
            bool halts = o?.Do == "stop" && !h.NowOver && h.Post == null && o.Shape == null && o.Face == null && BattleShaped.Middle(f) == null;
            switch (h.Move)
            {
                case MovementOrder.MovementOrderEnum.Move: f.SetMovementOrder(MovementOrder.MovementOrderMove(h.At)); break;
                case MovementOrder.MovementOrderEnum.Charge: f.SetMovementOrder(MovementOrder.MovementOrderCharge); break;
                case MovementOrder.MovementOrderEnum.Advance: f.SetMovementOrder(MovementOrder.MovementOrderAdvance); break;
                case MovementOrder.MovementOrderEnum.FallBack: f.SetMovementOrder(MovementOrder.MovementOrderFallBack); break;
                case MovementOrder.MovementOrderEnum.Retreat: f.SetMovementOrder(MovementOrder.MovementOrderRetreat); break;
                // without the thing itself the game would fail on its own thread: then the formation stays where it is
                case MovementOrder.MovementOrderEnum.AttackEntity when h.Entity == null:
                case MovementOrder.MovementOrderEnum.FollowEntity when h.Entity == null: h.Move = MovementOrder.MovementOrderEnum.Move; h.At = Here(f); f.SetMovementOrder(MovementOrder.MovementOrderMove(h.At)); break;
                case MovementOrder.MovementOrderEnum.AttackEntity: f.SetMovementOrder(MovementOrder.MovementOrderAttackEntity(h.Entity, h.Entity.GetFirstScriptOfType<CastleGate>() == null)); break;
                case MovementOrder.MovementOrderEnum.FollowEntity: f.SetMovementOrder(MovementOrder.MovementOrderFollowEntity(h.Entity)); break;
                case MovementOrder.MovementOrderEnum.Follow: f.SetMovementOrder(MovementOrder.MovementOrderFollow(h.Whom)); break;
            }
            if (h.Target != null) f.SetTargetFormation(h.Target);
            if (halts) BattleShaped.Now?.Stops(f);
            h.Ordered = f.OrderPosition;
            h.Took = f.GetReadonlyMovementOrderReference().OrderEnum;
        }

        /// <summary>
        /// As wide as the place: as many files as have ground under them, so that no gap is left at the sides. In a shield wall the men with shields no longer find their way to the
        /// front, so it forms up as a line first and closes up a few seconds later (Watch). A formation can't be narrower than the root of its men; then the agent is told.
        /// </summary>
        private void Fit(Formation f, Held h, BattleOrder o)
        {
            bool close = o.Shape == "shield wall" || (o.Shape == null && f.ArrangementOrder.OrderEnum == ArrangementOrder.ArrangementOrderEnum.ShieldWall);
            if (h.CloseAt < 0) close = false;   // has closed up already
            Look(f, close ? "line" : o.Shape, o.Ride, o.Shoot, null, o.Face);
            Width(f, h, !close);
            if (!close) return;
            h.CloseAt = _mission.CurrentTime + Math.Max(3f, Math.Min(8f, 0.5f * (float)Math.Sqrt(f.CountOfUnits)));
        }

        /// <summary>say: tell the agent when the formation has too many men for it; as a line on its way to a shield wall it doesn't matter yet.</summary>
        private void Width(Formation f, Held h, bool say)
        {
            int told = _told.Count;
            h.Files = Width(f, h.Width.Value, say);
            // once for each step, however often it is given again
            if (_told.Count > told && !h.Narrow.Add(h.Rules?.Step ?? "")) _told.RemoveRange(told, _told.Count - told);
        }

        private float Width(Formation f, double ground, bool say)
        {
            float man = f.UnitDiameter, step = man + f.Interval;
            int files = (int)Math.Floor(ground / step) + 1, least = Math.Max(1, (int)Math.Sqrt(f.CountOfUnitsWithoutDetachedOnes));
            float width = (files - 1) * step + man + 0.02f;
            // where the ground itself is counted, its own line has said how many find room
            if (say && files < least && !(_held[f.Index]?.Room != null)) Tell(_field.Names.Own(f.Index, BattleField.Kind(f)) + " can't be drawn as narrow as that place: " + ((files + 1) * (files + 1) - 1) + " men could, it has " + f.CountOfUnits);
            width = Math.Max(width, f.MinimumWidth);
            f.SetFormOrder(FormOrder.FormOrderCustom(width));
            return files < least ? 0 : width;   // too many men for it: the game's own width stands, and nothing is given again
        }

        private void Look(Formation f, string shape, string ride, bool? shoot, double? width, BattleFacing face)
        {
            if (shape != null) f.SetArrangementOrder(Shape(shape));
            if (ride != null) f.SetRidingOrder(ride == "mount" ? RidingOrder.RidingOrderMount : ride == "dismount" ? RidingOrder.RidingOrderDismount : RidingOrder.RidingOrderFree);
            if (shoot.HasValue) f.SetFiringOrder(shoot.Value ? FiringOrder.FiringOrderFireAtWill : FiringOrder.FiringOrderHoldYourFire);
            if (width.HasValue && f.ArrangementOrder.OrderEnum != ArrangementOrder.ArrangementOrderEnum.Square) f.SetFormOrder(FormOrder.FormOrderCustom(Between((float)width.Value, f.MinimumWidth, f.MaximumWidth)));
            if (face != null)
            {
                if (BattleText.Same(face.Word, "enemy")) f.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                else f.SetFacingOrder(FacingOrder.FacingOrderLookAtDirection(Direction(face)));
            }
            // scattered men on a castle's walls take their places by it (battle-shaped.face-enemy); scatter without it goes by the view alone
            if (f.ArrangementOrder.OrderEnum != ArrangementOrder.ArrangementOrderEnum.Scatter || BattleShaped.Now == null) return;
            if (face != null) BattleShaped.Now.Faces(f, Facing(face));
            else if (shape != null) BattleShaped.Now.ByView(f);
        }

        private static float Between(float v, float min, float max) => max < min ? min : Math.Max(min, Math.Min(max, v));

        /// <summary>The direction said; null: the enemy.</summary>
        private Vec2? Facing(BattleFacing face) => BattleText.Same(face.Word, "enemy") ? (Vec2?)null : Direction(face);

        private Vec2 Direction(BattleFacing face) => _field.TurnToMap(face.Dir ?? (BattleText.Same(face.Word, "back") ? new[] { -1.0, 0 } : new[] { 1.0, 0 }));

        internal static ArrangementOrder Shape(string s)
        {
            switch (s)
            {
                case "shield wall": return ArrangementOrder.ArrangementOrderShieldWall;
                case "loose": return ArrangementOrder.ArrangementOrderLoose;
                case "circle": return ArrangementOrder.ArrangementOrderCircle;
                case "square": return ArrangementOrder.ArrangementOrderSquare;
                case "wedge": return ArrangementOrder.ArrangementOrderSkein;
                case "column": return ArrangementOrder.ArrangementOrderColumn;
                case "scattered": return ArrangementOrder.ArrangementOrderScatter;
                default: return ArrangementOrder.ArrangementOrderLine;
            }
        }

        /// <summary>
        /// No order: it stays in its ranks where it is. Given to the game as a march to where it stands, because the game's own stop leaves an older place in force that a later
        /// change of shape or width would send it to.
        /// </summary>
        private void Hold(Formation f)
        {
            if (f.IsAIControlled) f.SetControlledByAI(false);
            var h = new Held { Move = MovementOrder.MovementOrderEnum.Move };
            Still(f, h);
            _held[f.Index] = h;
            Apply(f, h);
        }

        /// <summary>Where it stands. On a narrow wall the middle of its front may lie beside the walk: there a named place close by is taken, at its own height.</summary>
        private void Still(Formation f, Held h)
        {
            h.At = Here(f);
            if (Castle == null || Firm(f, h.At)) return;
            BattleStand s = Castle.Inside(f) ? Castle.Nearest(f, Near) : null;
            if (s != null) { h.At = s.At; h.Dir = s.Dir; } else h.At = f.CachedMedianPosition;
        }

        /// <summary>Men can stand there, on the level on which the formation stands.</summary>
        private bool Firm(Formation f, WorldPosition p) => _mission.IsOrderPositionAvailable(in p, Own) && Math.Abs(p.GetGroundZ() - f.CachedMedianPosition.GetGroundZ()) < 1.5f;

        private static WorldPosition Here(Formation f)
        {
            // men scattered along a castle's walls stand about the point of their order; their mean can lie in the yard
            if (BattleShaped.Middle(f) is WorldPosition m) return m;
            WorldPosition p = f.CachedMedianPosition;
            p.SetVec2(f.CurrentPosition);
            return p;
        }

        // ---------------------------------------------------------------- places

        /// <summary>The spots the agent has asked for, by name.</summary>
        internal Func<string, BattleStand> Spots;

        /// <summary>A place by its name: one of the castle's, or a spot.</summary>
        private BattleStand StandAt(string name) => Castle != null ? Castle.Stand(name) : Spots?.Invoke(name);

        /// <summary>Null and the point, or why it can't be had. A spot where nobody can stand is moved to a good one close by, and the agent is told.</summary>
        private string Spot(BattleSpot at, Formation f, Held h)
        {
            Vec2 v;
            if (at.Point != null) v = _field.ToMap(at.Point);
            else if (at.Where != null) v = Beside(at, f);
            else
            {
                BattleStand s = StandAt(at.Name);
                if (s == null) return "there is no place called \"" + at.Name + "\" here";
                h.At = s.At; h.Dir = s.Dir; h.Width = s.Width; h.Room = s.Room;
                if (_mission.IsOrderPositionAvailable(in s.At, Own)) return Way(f, s.At) ? null : "there is no way to " + at.Name + " for it as things stand";
                // nobody can stand at the very spot: the nearest good one on the same level is taken
                for (float r = 3f; r <= Near; r += 3f)
                    for (int i = 0; i < 12; i++)
                    {
                        double a = i * Math.PI / 6;
                        WorldPosition q = s.At;
                        q.SetVec2(s.At.AsVec2 + new Vec2(r * (float)Math.Cos(a), r * (float)Math.Sin(a)));
                        if (!_mission.IsOrderPositionAvailable(in q, Own) || Math.Abs(q.GetGroundZ() - s.At.GetGroundZ()) > 1.5f || !Way(f, q)) continue;
                        h.At = q;
                        Tell("nobody can stand at " + at.Name + " itself: a spot " + (int)r + " m from it is taken");
                        return null;
                    }
                return "nobody can stand at " + at.Name + " or near it";
            }
            // a place that goes by a formation lies on that one's height, also when a rule has worked the point out
            Formation level = at.Of != null ? _field.By(at.Of) ?? _field.TheirsBy(at.Of) ?? f : f;
            bool good = Good(level, v, out h.At);
            // metres of its own inside the castle: the ground there, never a wall
            bool metres = Inside(at, v, h.At) || (Castle != null && at.Point != null && at.Of == null && !good && Castle.InsideCastle(Ground(v)));
            if (metres && !Castle.OnTheGround(f, v, out h.At))
            {
                string taken = NearGround(at, f, v, out h.At);
                if (taken == null) return "nobody can stand on the ground at " + at + " or near it; a place on a wall is named, not given in metres";
                Tell(taken);
                return null;
            }
            if (metres) return Way(f, h.At) ? null : "there is no way to " + at + " for it as things stand";
            if (good && Way(f, h.At)) return null;
            int ways = 0;
            for (float r = 5f; r <= Near; r += 5f)
                for (int i = 0; i < 12; i++)
                {
                    double a = i * Math.PI / 6;
                    var w = new Vec2(v.x + r * (float)Math.Cos(a), v.y + r * (float)Math.Sin(a));
                    if (!Good(level, w, out h.At) || Inside(at, w, h.At) || ways++ >= 12 || !Way(f, h.At)) continue;
                    Tell(_field.Names.Own(f.Index, BattleField.Kind(f)) + " can't stand at " + at + " or can't get there: " + BattleText.At(_field.FromMap(w)) + " is taken instead");
                    return null;
                }
            return "nobody can stand at " + at + " or within " + Near + " m of it, or there is no way there";
        }

        /// <summary>Metres inside a castle where only a wall is: the nearest ground close by, in words for whoever gave them. Null: there is none (battle-siege.metres-inside).</summary>
        private string NearGround(BattleSpot at, Formation f, Vec2 v, out WorldPosition p)
        {
            LookNear(at, f, v, () => true, out NearBy n);
            p = n.At;
            return n.Taken;
        }

        /// <summary>The ground found near metres on a wall, or how far the search for it has got: up to sixty spots, and each asks the game for a way on foot.</summary>
        private sealed class NearBy
        {
            public int Next;
            public bool Known;
            public float Till;
            public WorldPosition At = WorldPosition.Invalid;
            public string Taken;
        }
        private readonly Dictionary<string, NearBy> _nearBy = new Dictionary<string, NearBy>();
        /// <summary>So long it counts (s): an order comes to its turn in a later frame, and a question about a line is asked again in each until its castle is looked through.</summary>
        private const float NearKept = 5f;

        /// <summary>Looks on where it stopped, at one spot at least and as long as there is time. True: it is known what there is.</summary>
        private bool LookNear(BattleSpot at, Formation f, Vec2 v, Func<bool> time, out NearBy n)
        {
            string key = f.Index + "|" + at;
            if (!_nearBy.TryGetValue(key, out n) || n.Known && _mission.CurrentTime > n.Till) _nearBy[key] = n = new NearBy();
            while (!n.Known)
            {
                float r = 3f * (1 + n.Next / 12);
                double a = n.Next++ % 12 * Math.PI / 6;
                if (r > Near) { n.Known = true; n.At = WorldPosition.Invalid; }
                else
                {
                    var w = new Vec2(v.x + r * (float)Math.Cos(a), v.y + r * (float)Math.Sin(a));
                    if (_mission.IsPositionInsideBoundaries(w) && Castle.OnTheGround(f, w, out n.At) && Way(f, n.At))
                    {
                        n.Known = true;
                        n.Taken = _field.Name(f) + " can't stand on the ground at " + at + ": " + BattleText.At(_field.FromMap(w)) + " is taken instead";
                    }
                }
                if (n.Known) n.Till = _mission.CurrentTime + NearKept;
                else if (!time()) return false;
            }
            return true;
        }

        /// <summary>
        /// Before an order's own turn: what it needs to know of the ground is looked for, a part in each frame, so that its turn takes no longer than any other's; of a written order what its first step
        /// needs. An error isn't told here: the order itself runs into it.
        /// </summary>
        private void Seek(BattleOrder o, Func<BattleMoment> now, BattleGround ground)
        {
            if (Castle == null && BattleShaped.Now?.Stations == null) return;
            BattleOrder first = null;
            bool read = false;
            _todo.Enqueue(_ =>
            {
                if (!read)
                {
                    read = true;
                    try { first = First(o, now, ground); }
                    catch (Exception e) { Diag.Swallowed("the first step of a written order", e); }
                }
                return Known(first, Soon);
            });
        }

        /// <summary>What an order begins with: a written one with its first step's order, as its rules would give it now. Null: nothing can be said.</summary>
        private BattleOrder First(BattleOrder o, Func<BattleMoment> now, BattleGround ground)
        {
            if (Castle != null && Book != null) o = BattleSiegeOrders.Instead(o) ?? o;
            if (o.Do != "rules") return o;
            BattleWritten def = Written(o.Rules);
            if (def == null) return null;
            BattleMoment then = now();
            return BattleRunner.Start(def, o, then, out string _, ground, Castle?.Storms)?.Look(then, false).Give;
        }

        /// <summary>There is time left in this frame to look something up for an order that waits (ms).</summary>
        private bool Soon() => _all || _sw.Elapsed.TotalMilliseconds < 2 * OrderMs;

        /// <summary>What an order needs of the ground is known: the ground near metres on a wall, and its line's ways along the walls. Else it is looked for on, as long as there is time.</summary>
        private bool Known(BattleOrder o, Func<bool> time)
        {
            if (o == null) return true;
            foreach (BattleSpot s in (o.Along ?? new List<BattleSpot>()).Concat(new[] { o.At })) if (s?.Point != null && s.Of == null && !Sought(o, s, time)) return false;
            return Paved(o, time);
        }

        /// <summary>How long it has taken in this frame to look things up for orders that come after others, for all formations together; and which frame that is.</summary>
        private readonly Stopwatch _after = new Stopwatch();
        private float _afterAt = -1;

        /// <summary>
        /// What comes next can be given in this frame: its ground is known, and when it is a line nobody else has got his places yet. It isn't looked for in the queue of orders: while something waits there
        /// nobody's order is looked after.
        /// </summary>
        private bool Follows(BattleOrder o)
        {
            if (o == null) return true;
            if (o.Do == "shape" && Placed) return false;
            // what needs no ground worked out, a charge above all, doesn't wait for another formation's search (battle-orders.when-it-ends)
            if ((o.Along == null || o.Along.Count == 0) && (o.At?.Point == null || o.At.Of != null)) return true;
            if (_afterAt != _mission.CurrentTime) { _afterAt = _mission.CurrentTime; _after.Reset(); }
            if (_after.Elapsed.TotalMilliseconds > OrderMs) return false;
            _after.Start();
            try { return Known(o, () => _after.Elapsed.TotalMilliseconds < OrderMs); }
            finally { _after.Stop(); }
        }

        /// <summary>True: there is nothing to look for here, or it is found, or there is nothing. An error isn't told here: the order itself runs into it when its turn comes.</summary>
        private bool Sought(BattleOrder o, BattleSpot at, Func<bool> time)
        {
            try
            {
                Formation f = Castle == null || at?.Point == null || at.Of != null ? null : _field.By(o.Formation);
                if (f == null || f.CountOfUnits == 0) return true;
                Vec2 v = _field.ToMap(at.Point);
                if (!_mission.IsPositionInsideBoundaries(v)) return true;
                Good(f, v, out WorldPosition w);
                return !Inside(at, v, w) || Castle.OnTheGround(f, v, out w) || LookNear(at, f, v, time, out NearBy _);
            }
            catch (Exception e) { Diag.Swallowed("the ground near metres inside the castle", e); return true; }
        }

        private bool Inside(BattleSpot at, Vec2 v, WorldPosition p) => Castle != null && at.Point != null && at.Of == null && (Castle.InsideCastle(Ground(v)) || Castle.InsideCastle(p));

        /// <summary>There is a way on foot from where the formation stands; the game asks the same of its own orders.</summary>
        private bool Way(Formation f, WorldPosition p) => _mission.Scene.DoesPathExistBetweenPositions(p, f.CachedMedianPosition);

        private bool Good(Formation f, Vec2 v, out WorldPosition p)
        {
            p = f.CachedMedianPosition;
            if (!_mission.IsPositionInsideBoundaries(v)) return false;   // before the engine is asked about ground far off the map
            p.SetVec2(v);
            return _mission.IsOrderPositionAvailable(in p, Own);
        }

        private WorldPosition Ground(Vec2 v) => new WorldPosition(_mission.Scene, UIntPtr.Zero, new Vec3(v.x, v.y, _mission.Scene.GetTerrainHeight(v)), false);

        /// <summary>A place beside a formation, as it stands now: By metres lie between the two blocks. Its sides are its own, as its men see them.</summary>
        private Vec2 Beside(BattleSpot at, Formation f)
        {
            Formation of = _field.By(at.Of) ?? _field.TheirsBy(at.Of);
            // set down in the same answer, its men only jump to their new places a moment later: what counts is where it was sent
            Held h = of.Team == Own && _field.Seat.Has(of.Index) ? _held[of.Index] : null;
            Vec2 front = _mission.IsTeleportingAgents && h != null && h.Move == MovementOrder.MovementOrderEnum.Move && h.At.IsValid ? h.At.AsVec2 : of.CurrentPosition;
            Vec2 dir = of.Direction, right = dir.RightVec();
            float by = (float)at.By;
            // beside itself: it moves by so many metres
            if (of == f) return at.Where == "ahead of" ? front + dir * by : at.Where == "behind" ? front - dir * by : at.Where == "left of" ? front - right * by : front + right * by;
            switch (at.Where)
            {
                case "ahead of": return front + dir * (by + f.Depth);
                case "behind": return front - dir * (of.Depth + by);
                case "left of": return front - right * (of.Width / 2 + by + f.Width / 2);
                default: return front + right * (of.Width / 2 + by + f.Width / 2);
            }
        }

        // ---------------------------------------------------------------- setting down before the fight

        /// <summary>
        /// While the loading picture is up and the game still sets men down at once: a formation gets its place, facing, width and shape. All its ranks must fit into the army's
        /// zone on ground men can stand on; else the nearest place where they do is taken, and the agent is told.
        /// </summary>
        /// <returns>True: it stands somewhere new.</returns>
        internal bool SetDown(BattlePlacing p, BattleMoment now)
        {
            string no = BattleCheck.Placing(p, now);
            Formation f = no == null ? _field.By(p.Formation) : null;
            if (no == null && f == null) no = "there is no formation called \"" + p.Formation + "\"";
            BattleStand stand = no == null && p.At.Name != null ? StandAt(p.At.Name) : null;
            if (no == null && p.At.Name != null && stand == null) no = "there is no place called \"" + p.At.Name + "\" here";
            // a spot on an open field: all the ranks must fit there, as at any other point
            BattleStand spot = Castle == null ? stand : null;
            if (spot != null) stand = null;
            if (no == null && stand != null && !_mission.IsOrderPositionAvailable(in stand.At, Own)) no = "nobody can stand at " + p.At.Name;
            if (no == null && stand != null && !InZone(stand.At.AsVec2)) no = p.At.Name + " lies outside your zone";
            // metres of its own inside the castle: the ground there, never a wall. It is set down there as at a named place
            if (no == null && p.At.Point != null && Castle != null && Castle.InsideCastle(Ground(_field.ToMap(p.At.Point))))
            {
                if (Castle.OnTheGround(f, _field.ToMap(p.At.Point), out WorldPosition ground)) stand = new BattleStand { Kind = "ground", At = ground };
                else no = "nobody can stand on the ground there; a place on a wall is named, not given in metres";
                if (stand != null && !InZone(stand.At.AsVec2)) no = p.At + " lies outside your zone";
            }
            if (no != null) { Tell(p.Said + ": not done, " + no); return false; }
            // the game's AI lets go of it only when it is really set down: one for which there is no room goes on as it was, in the siege's plan too
            ArrangementOrder shape = f.ArrangementOrder;
            FormOrder form = f.FormOrder;
            Look(f, p.Shape, null, null, p.Width, null);
            if (stand != null)
            {
                if (f.IsAIControlled) f.SetControlledByAI(false);
                Vec2 looks = p.Face != null && !BattleText.Same(p.Face.Word, "enemy") ? Direction(p.Face) : stand.Dir.Length > 0.5f ? stand.Dir : f.Direction;
                if (p.Fit && stand.Width.HasValue) Width(f, stand.Width.Value, true);
                Set(f, stand.At, looks);
                _held[f.Index] = new Held { Move = MovementOrder.MovementOrderEnum.Move, At = stand.At };
                SetDownHere(f);
                Carried();
                Tell(p.Said);
                return true;
            }
            if (spot != null && p.Fit && spot.Width.HasValue) Width(f, spot.Width.Value, true);
            Vec2 dir = p.Face == null ? spot != null && spot.Dir.Length > 0.5f ? spot.Dir : f.Direction : BattleText.Same(p.Face.Word, "enemy") ? _field.TurnToMap(new[] { 1.0, 0 }) : Direction(p.Face);
            Vec2 want = spot != null ? spot.At.AsVec2 : p.At.Point != null ? _field.ToMap(p.At.Point) : Beside(p.At, f);
            if (!Room(f, want, dir, out WorldPosition at, out Vec2 got))
            {
                if (p.Shape != null) f.SetArrangementOrder(shape);
                if (p.Width.HasValue || (p.Fit && spot?.Width != null)) f.SetFormOrder(form);
                Tell(p.Said + ": not done, there is no room for it there or anywhere within 150 m; it stays as it was");
                return false;
            }
            if (f.IsAIControlled) f.SetControlledByAI(false);
            Set(f, at, dir);
            _held[f.Index] = new Held { Order = null, Move = MovementOrder.MovementOrderEnum.Move, At = at };
            SetDownHere(f);
            Carried();
            float moved = got.Distance(want);
            Tell(moved < 1f ? p.Said : p.Said + ": it didn't fit there and stands at " + BattleText.At(_field.FromMap(got)));
            return true;
        }

        private void Set(Formation f, WorldPosition at, Vec2 dir)
        {
            f.SetFacingOrder(FacingOrder.FacingOrderLookAtDirection(dir));
            f.SetMovementOrder(MovementOrder.MovementOrderMove(at));
            f.SetPositioning(at, dir, f.ArrangementOrder.GetUnitSpacing());
            f.ApplyActionOnEachUnitViaBackupList(a => a.ForceUpdateCachedAndFormationValues(true, false));
            f.SetHasPendingUnitPositions(false);
        }

        private bool Room(Formation f, Vec2 want, Vec2 dir, out WorldPosition at, out Vec2 got)
        {
            float w = f.Width, d = f.Depth;
            got = want;
            if (Fits(f, want, dir, w, d, out at)) return true;
            for (float r = 5f; r <= 150f; r += r < 50f ? 5f : 10f)
                for (int i = 0; i < 16; i++)
                {
                    double a = i * Math.PI / 8;
                    got = new Vec2(want.x + r * (float)Math.Cos(a), want.y + r * (float)Math.Sin(a));
                    if (Fits(f, got, dir, w, d, out at)) return true;
                }
            return false;
        }

        /// <summary>The front's middle and ends and the last rank's lie in the zone, on ground men can stand on.</summary>
        private bool Fits(Formation f, Vec2 front, Vec2 dir, float w, float d, out WorldPosition at)
        {
            if (!Open(f, front, out at)) return false;
            Vec2 right = dir.RightVec();
            foreach (float back in new[] { 0f, d })
                foreach (float side in new[] { -w / 2, 0f, w / 2 })
                    if ((back > 0 || side != 0) && !Open(f, front - dir * back + right * side, out _)) return false;
            return true;
        }

        private bool Open(Formation f, Vec2 v, out WorldPosition p)
        {
            return Good(f, v, out p) && InZone(v);
        }

        private bool InZone(Vec2 v)
        {
            IMissionDeploymentPlan plan = _mission.DeploymentPlan;
            return plan == null || !plan.HasDeploymentBoundaries(Own) || plan.IsPositionInsideDeploymentBoundaries(Own, in v);
        }

        // ---------------------------------------------------------------- men from one formation to another

        /// <summary>stopped: asked before each portion; why the move is given up, null while it goes on.</summary>
        private void Queue(BattleMove m, Func<BattleMoment> now, Func<string> stopped = null)
        {
            List<Agent> men = null;
            Formation from = null, to = null;
            int next = 0, gone = 0;
            bool fresh = false, ai = false;
            string toName = m.To;
            Func<Func<bool>, bool> go = time =>
            {
                _went = gone;
                if (stopped?.Invoke() is string end)
                {
                    if (gone > 0) { Own.TriggerOnFormationsChanged(from); Own.TriggerOnFormationsChanged(to); }
                    Tell(m.Said + ": " + (gone == 0 ? "not done, " : "not done to the end, only " + gone + " men went: ") + end);
                    return true;
                }
                if (men == null)
                {
                    string no = !MayForm ? "forming is switched off" : BattleCheck.Move(m, now(), Free());
                    from = no == null ? _field.By(m.From) : null;
                    if (no == null && from == null) no = "there is no formation called \"" + m.From + "\"";
                    if (no != null) { Tell(m.Said + ": not done, " + no); return true; }
                    to = _field.By(m.To);
                    fresh = to == null || to.CountOfUnits == 0;
                    men = Choose(from, m);
                    ai = from.IsAIControlled;
                    if (men.Count == 0) { Tell(m.Said + ": not done, none of its men is of that kind"); return true; }
                    if (fresh)
                    {
                        int slot = FirstFree();
                        if (slot < 0) { Tell(m.Said + ": not done, all eight places for formations are taken"); return true; }
                        if (!_field.Names.Call(slot, m.To)) { Tell(m.Said + ": not done, the name \"" + m.To + "\" was used before in this battle"); return true; }
                        to = _field.Of(slot);
                        _wentTo[slot] = null;
                        _sent[slot] = null;
                    }
                }
                from.OnMassUnitTransferStart();
                to.OnMassUnitTransferStart();
                try
                {
                    while (next < men.Count && (time() || next == 0))
                    {
                        Agent a = men[next++];
                        if (!_field.Lives(a) || a.Formation != from || a.IsRunningAway) continue;
                        a.Formation = to;
                        if (a.Formation != to) continue;   // another mod may refuse (Bodyguards keeps its guards)
                        _went = ++gone;
                        _field.Moved(a, from, to);
                        (_sent[from.Index] ?? (_sent[from.Index] = new HashSet<Agent>())).Add(a);
                        if (gone == 1 && fresh) Begin(to, from);
                    }
                }
                finally
                {
                    try { from.OnMassUnitTransferEnd(); }
                    finally { to.OnMassUnitTransferEnd(); }
                }
                if (next < men.Count) return false;
                Own.TriggerOnFormationsChanged(from);
                Own.TriggerOnFormationsChanged(to);
                if (fresh && to.CountOfUnits > 0) Hold(to);
                if (from.CountOfUnits == 0)
                {
                    // the game switches the AI on for a formation that loses its last man: the next men in it would be led by it
                    if (Book != null && !ai && from.IsAIControlled) from.SetControlledByAI(false);
                    Emptied(m.From);
                    _wentTo[from.Index] = to;
                    _held[from.Index] = null;
                    _field.Gone(from.Index);
                }
                if (gone > 0) Carried();
                Tell(m.Said + ": " + (m.Men.HasValue && gone < m.Men.Value ? "only " + gone + " men went" : gone + " men went") + ", " + toName + " has " + to.CountOfUnits + " now");
                return true;
            };
            _todo.Enqueue(time => Moves(m, go, time, () => { if (_went > 0) { Own.TriggerOnFormationsChanged(from); Own.TriggerOnFormationsChanged(to); if (fresh && to.CountOfUnits > 0) Hold(to); } }));
        }

        /// <summary>A new formation starts out standing among the men it was made of, under the agent's hand, with their shape and facing.</summary>
        private void Begin(Formation to, Formation from)
        {
            to.SetControlledByAI(false);
            // on my side, in another lord's army: without me as its owner I couldn't choose the new formation. (Setting nobody would switch the game's AI on)
            if (Book != null && from.PlayerOwner != null) to.PlayerOwner = from.PlayerOwner;
            to.SetArrangementOrder(from.ArrangementOrder);
            to.SetFiringOrder(from.FiringOrder);
            to.SetRidingOrder(from.RidingOrder);
            to.SetFacingOrder(FacingOrder.FacingOrderLookAtDirection(from.Direction));
            WorldPosition here = Here(from);
            to.SetMovementOrder(MovementOrder.MovementOrderMove(here));
            to.SetPositioning(here, from.Direction, from.ArrangementOrder.GetUnitSpacing());
        }

        private int Free() { int n = 0; for (int s = 0; s < 8; s++) if (_field.Of(s).CountOfUnits == 0) n++; return n; }
        private int FirstFree() { for (int s = 0; s < 8; s++) if (_field.Of(s).CountOfUnits == 0) return s; return -1; }

        private List<Agent> Choose(Formation from, BattleMove m)
        {
            var men = new List<Agent>();
            from.ApplyActionOnEachUnit(a => men.Add(a));
            return BattleForming.Choose(men, a =>
            {
                BattleField.Kit k = BattleField.Has(a);
                return new BattleMan
                {
                    Shield = k.Shield, Spear = k.Spear, Javelins = k.Javelins > 0, Bow = k.Bow && k.Arrows > 0, Mounted = a.HasMount, Stays = a == from.Captain || a == General || a == Own.GeneralAgent,
                    Tier = a.Character?.GetBattleTier() ?? 0, Rank = ((IFormationUnit)a).FormationRankIndex
                };
            }, m);
        }

        /// <summary>Men the game puts back into a formation the agent has emptied (warg and elephant riders) go on to where its men went.</summary>
        private void Return(Formation f, Formation to, HashSet<Agent> sent)
        {
            var men = new List<Agent>();
            if (sent != null) f.ApplyActionOnEachUnit(a => { if (sent.Contains(a)) men.Add(a); });
            if (men.Count == 0) return;
            f.OnMassUnitTransferStart();
            to.OnMassUnitTransferStart();
            try { foreach (Agent a in men) if (a.IsActive() && !a.IsRunningAway) a.Formation = to; }
            finally { try { f.OnMassUnitTransferEnd(); } finally { to.OnMassUnitTransferEnd(); } }
            Own.TriggerOnFormationsChanged(f);
            Own.TriggerOnFormationsChanged(to);
        }
    }
}
