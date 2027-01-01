using System;
using System.Collections.Generic;
using System.Linq;

namespace BannerlordAgents.Battle
{
    /// <summary>What may be carried out of one answer of my lieutenant's, and what not.</summary>
    internal sealed class MyPart
    {
        public readonly List<BattleOrder> Orders = new List<BattleOrder>();
        public readonly List<BattleMove> Men = new List<BattleMove>();
        public readonly List<BattlePlacing> Place = new List<BattlePlacing>();
        /// <summary>Of Orders: those that were a place and came after the fight had begun, so that the men march there (battle-lieutenant.place-late).</summary>
        public readonly HashSet<BattleOrder> Late = new HashSet<BattleOrder>();
        /// <summary>What engines of mine shall aim at (sieges).</summary>
        public readonly List<BattleEngineOrder> Engines = new List<BattleEngineOrder>();
        public readonly List<BattleTell> Tell = new List<BattleTell>();
        /// <summary>Written orders, new or changed.</summary>
        public readonly List<KeyValuePair<string, string>> Write = new List<KeyValuePair<string, string>>();
        /// <summary>A line for each part that isn't carried out, in words for me.</summary>
        public readonly List<string> Refused = new List<string>();
        /// <summary>By formation: what Stands is asked with when an order's turn comes.</summary>
        public readonly Dictionary<string, int> Tickets = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        /// <summary>These are ordered once and are mine again right after: my guards, and what is given back in the same answer.</summary>
        public readonly HashSet<string> Once = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Formations that are the lieutenant's no more by this answer.</summary>
        public readonly List<string> Back = new List<string>();
    }

    /// <summary>
    /// Whose men they are, on my own side of a battle (contract battle-lieutenant, section 9). All my formations are mine until I give one away, by a word of mine or by an order that
    /// names it; my own hand ends at once whatever my lieutenant had for that formation; and only what comes out of this book is ever carried out. No game types.
    /// </summary>
    /// <summary>What it was at which our own code failed: a formation's order, an engine's, or a move of men from one formation to another.</summary>
    internal enum Broken { Order, Engine, Move }

    internal sealed class BattleMyMen
    {
        private readonly MyLevel _level;
        private readonly HashSet<string> _mine = Names(), _given = Names();
        /// <summary>When my hand last ordered a formation (the battle's own time); and the ticket under which orders for a formation wait, as long as nothing has made them void.</summary>
        private readonly Dictionary<string, double> _hand = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _tickets = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private int _lastTicket;
        /// <summary>Tickets of orders that are given once, each by itself: the formation isn't the lieutenant's, so a later one doesn't replace them.</summary>
        private readonly Dictionary<int, string> _once = new Dictionary<int, string>();
        private readonly List<string> _since = new List<string>();
        private readonly List<MyTold> _told = new List<MyTold>();
        private string _guards;
        private bool _decided;
        private double _stopped = double.NegativeInfinity;
        /// <summary>The fight has begun: nobody is set down any more, a place becomes a march.</summary>
        internal bool Fight;

        internal BattleMyMen(MyLevel level) { _level = level; }

        private static HashSet<string> Names() => new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static string N(string name) => name?.Trim() ?? "";
        private bool Guards(string name) => _guards != null && BattleText.Same(name, _guards);

        /// <summary>The names of the formations it has been given.</summary>
        internal List<string> Given => _given.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        internal bool Has(string name) => _given.Contains(N(name));
        /// <summary>What became of its orders, for its next message; empties itself.</summary>
        internal List<string> Since() { var l = new List<string>(_since); _since.Clear(); return l; }
        /// <summary>What is to be told to me; empties itself.</summary>
        internal List<MyTold> Told() { var l = new List<MyTold>(_told); _told.Clear(); return l; }
        internal void Note(string line) => _since.Add(line);
        internal void Tell(string kind, string text, string formation = null) { _told.Add(new MyTold { Kind = kind, Text = text, Formation = formation }); if (kind != "asked") _since.Add(text); }

        // ---------------------------------------------------------------- the field

        /// <summary>At each look: the formations I command, in another lord's army only those; and my bodyguards' formation, null when there is none.</summary>
        internal void Field(IEnumerable<string> mine, string guards)
        {
            _guards = string.IsNullOrWhiteSpace(guards) ? null : N(guards);
            _mine.Clear();
            foreach (string n in mine ?? Enumerable.Empty<string>()) if (N(n).Length > 0) _mine.Add(N(n));
            foreach (string n in _given.ToList()) if (!_mine.Contains(n) || Guards(n)) Lose(n);
        }

        /// <summary>I gave these an order myself; null: all of mine. Whatever it was, what the lieutenant had for them is over.</summary>
        internal void Hand(IEnumerable<string> names, double t)
        {
            foreach (string n in (names ?? _mine.Union(_given)).Select(N).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
            {
                _hand[n] = _hand.TryGetValue(n, out double was) ? Math.Max(was, t) : t;
                _ours.Remove(n);
                Void(n);
                if (_given.Remove(n)) Tell("hand", n + " is yours again: you ordered it yourself", n);
            }
        }

        /// <summary>The game or another mod changed an order it had given: I would rather lose the order than have two of them pull at my men.</summary>
        internal void Changed(string name, double t)
        {
            string n = N(name);
            Void(n);
            if (_given.Remove(n)) Tell("broken", n + " is yours again: something else changed its order", n);
        }

        /// <summary>Our own code failed at this order: only that one is over, and as after an order of my own no older word moves these men any more. A move of men leaves both its formations what they had. went: how many had gone over by then.</summary>
        internal void Failed(string name, string said, Broken what, double t, int went = 0)
        {
            bool formation = what == Broken.Order;
            string n = N(name), words = said.StartsWith(n + ": ", StringComparison.OrdinalIgnoreCase) ? said.Substring(n.Length + 2) : said;
            if (formation) { _hand[n] = _hand.TryGetValue(n, out double was) ? Math.Max(was, t) : t; _ours.Add(n); Lose(n); }
            Tell("broken", n + ": our own code failed at \"" + words + "\", so that order is over and " + (formation ? "the formation is yours" : what == Broken.Engine ? Fight ? "it chooses its own targets again" : "it stands as it is now" : went == 0 ? "both formations keep what they had" : went + (went == 1 ? " man had gone over by then and stays there" : " men had gone over by then and stay there") + "; both formations keep their orders") + ". The others go on.", what == Broken.Engine ? null : n);
        }

        internal void Gone(string name) => Lose(N(name));
        private void Lose(string n) { Void(n); _given.Remove(n); }

        private void Void(string n)
        {
            _tickets.Remove(n);
            foreach (int t in _once.Where(o => BattleText.Same(o.Value, n)).Select(o => o.Key).ToList()) _once.Remove(t);
        }

        /// <summary>Asked when an order's turn comes, and again while men are moved: nothing has come between. A ticket that was never given out stands for nobody.</summary>
        internal bool Stands(string name, int ticket)
            => !_decided && ((_tickets.TryGetValue(N(name), out int t) && t == ticket) || (_once.TryGetValue(ticket, out string n) && BattleText.Same(n, name)));

        /// <summary>An order that was to be given once has been given.</summary>
        internal void Done(string name, int ticket) { if (_once.TryGetValue(ticket, out string n) && BattleText.Same(n, name)) _once.Remove(ticket); }

        // ---------------------------------------------------------------- an answer

        /// <summary>wordsAt: the battle's time when the words it answers went out.</summary>
        internal MyPart Take(BattleAnswer a, double wordsAt, BattleMoment now)
        {
            var p = new MyPart();
            if (a == null) return p;
            foreach (string f in a.Faults) p.Refused.Add("not understood: " + f);
            if (_decided) { if (a.Leads || a.Take.Count + a.Write.Count + a.Tell.Count > 0) p.Refused.Add("the battle is decided: no more orders"); return p; }
            p.Tell.AddRange(a.Tell);
            if (_level < MyLevel.Orders)
            {
                foreach (string s in a.Take.Select(n => n + ": not taken").Concat(a.Men.Select(m => m.Said + ": not done")).Concat(a.Place.Select(x => x.Said + ": not done")).Concat(a.Orders.Select(o => o.Said + ": not given")).Concat(a.Engines.Select(e => e.Said + ": not given")).Concat(a.Write.Select(w => "the written order \"" + w.Key + "\": not kept")))
                    p.Refused.Add(s + ", orders are switched off (battle_lieutenant)");
                Back(a, p);
                return p;
            }
            p.Write.AddRange(a.Write);
            foreach (BattleEngineOrder e in a.Engines)
                if (_stopped >= wordsAt) p.Refused.Add(e.Said + ": not given, you stopped its orders since"); else p.Engines.Add(e);

            foreach (string n in a.Take.Select(N).Where(n => n.Length > 0))
            {
                if (BattleText.Same(n, "all")) { foreach (string m in _mine.Where(m => !Guards(m)).ToList()) if (!Later(m, wordsAt)) _given.Add(m); continue; }
                string no = Guards(n) ? "your guards are never taken over" : No(n, wordsAt);
                if (no != null) p.Refused.Add(n + ": not taken, " + no); else _given.Add(n);
            }
            var made = Names();   // formations that a move of men in this answer makes
            foreach (BattleMove m in a.Men)
            {
                string from = N(m.From), to = N(m.To);
                bool fresh = !_mine.Contains(to) && !Guards(to);
                string no = Guards(from) || Guards(to) ? "nobody is moved into your guards' formation or out of it" : made.Contains(from) ? null : No(from, wordsAt);
                if (no == null && fresh && !BattleMoment.Gone(now?.OwnBy(to))) no = Unknown(to);   // another lord's, in his army
                if (no == null && !fresh) no = No(to, wordsAt);
                if (no != null) { p.Refused.Add(m.Said + ": not done, " + no); continue; }
                if (fresh) made.Add(to);
                _given.Add(from); _given.Add(to);
                p.Men.Add(m);
                Ticketed(p, from); Ticketed(p, to);
            }
            foreach (BattlePlacing x in a.Place)
            {
                // an engine belongs to no formation: nobody's men are ordered by it
                if (x.Machine != null)
                {
                    string not = Fight ? "the siege has begun, and no engine is placed any more" : _stopped >= wordsAt ? "you stopped its orders since" : null;
                    if (not != null) p.Refused.Add(x.Said + ": not done, " + not); else p.Place.Add(x);
                    continue;
                }
                string n = N(x.Formation);
                // too late to set them down: they march there, as the answer's order for them or, when it has one of its own, not at all (battle-lieutenant.place-late, place-or-order)
                if (Fight)
                {
                    if (a.Orders.Any(o => BattleText.Same(N(o.Formation), n))) p.Refused.Add(x.Said + ": left out, the fight has begun, and the order for it in the same answer counts");
                    else p.Late.Add(new BattleOrder { Formation = x.Formation, Do = "go", At = x.At, Face = x.Face, Width = x.Width, Fit = x.Fit, Shape = x.Shape });
                    continue;
                }
                string no = Guards(n) ? a.Guards ? Since(n, wordsAt) : NoGuards : made.Contains(n) ? null : No(n, wordsAt);
                if (no != null) { p.Refused.Add(x.Said + ": not done, " + no); continue; }
                Give(p, n);
                p.Place.Add(x);
            }
            var back = new HashSet<string>(a.GiveBack.Select(N), StringComparer.OrdinalIgnoreCase);
            bool all = back.Remove("all");
            foreach (BattleOrder o in p.Late.Concat(a.Orders).ToList())
            {
                string n = N(o.Formation);
                bool guards = Guards(n), once = guards || all || back.Contains(n);
                string no = guards && !a.Guards ? NoGuards : guards ? Since(n, wordsAt) ?? (_mine.Contains(n) ? null : Unknown(n)) : made.Contains(n) ? null : No(n, wordsAt);
                // in a siege storm, hold side and take back are steps that go on by themselves, too
                if (no == null && once && (o.Do == "rules" || now?.Sides?.Count > 0 && BattleSiegeOrders.Instead(o) != null)) no = guards ? "your guards take no order that goes on by itself" : "an order that goes on by itself needs the formation, and it is given back";
                if (no != null) { p.Refused.Add(o.Said + ": not given, " + no); continue; }
                if (once && o.Then != null) { p.Refused.Add(n + ": the order after it is left out" + (guards ? ", your guards are ordered once" : ", the formation is given back")); o.Then = null; }
                if (once) Single(p, n); else Give(p, n);
                p.Orders.Add(o);
            }
            Back(a, p);
            return p;
        }

        /// <summary>Formations whose last order ended because our own code failed, and that I haven't ordered by hand since.</summary>
        private readonly HashSet<string> _ours = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private const string ByHand = "you ordered it yourself since", ByFault = "our own code failed at its last order since you said this", NoGuards = "your guards are only ordered when your words name them";
        private static string Unknown(string n) => "you command no formation called \"" + n + "\"";

        private bool Later(string n, double wordsAt) => _stopped >= wordsAt || (_hand.TryGetValue(n, out double t) && t >= wordsAt);
        private string Since(string n, double wordsAt) => _stopped >= wordsAt ? "you stopped its orders since" : Later(n, wordsAt) ? _ours.Contains(n) ? ByFault : ByHand : null;
        private string No(string n, double wordsAt) => !_mine.Contains(n) ? Unknown(n) : Guards(n) ? NoGuards : Since(n, wordsAt);

        private void Give(MyPart p, string n) { if (Guards(n)) { Single(p, n); return; } _given.Add(n); Ticketed(p, n); }

        /// <summary>Ordered once, under a ticket of its own.</summary>
        private void Single(MyPart p, string n)
        {
            if (p.Once.Add(n) || !p.Tickets.ContainsKey(n)) p.Tickets[n] = ++_lastTicket;
            _once[p.Tickets[n]] = n;
        }
        private void Ticketed(MyPart p, string n)
        {
            if (!_tickets.TryGetValue(n, out int t)) _tickets[n] = t = ++_lastTicket;
            p.Tickets[n] = t;
        }

        /// <summary>What is given back is mine from here on; an order for it in the same answer is still given, once.</summary>
        private void Back(BattleAnswer a, MyPart p)
        {
            foreach (string n in a.GiveBack.Select(N).Any(n => n == "all") ? _given.ToList() : a.GiveBack.Select(N).ToList())
            {
                if (_given.Remove(n)) p.Back.Add(n);
                Void(n);   // what still waits for it from earlier answers waits for nobody
                if (p.Once.Contains(n)) _once[p.Tickets[n]] = n;
            }
        }

        // ---------------------------------------------------------------- the ends

        /// <summary>By my word, my key or an error of ours, at t: everything it has is mine again, and words up to then move nobody any more, as if my hand had ordered every formation.</summary>
        internal void Stop(string why, double t)
        {
            _stopped = Math.Max(_stopped, t);
            int n = _given.Count;
            _tickets.Clear();
            _once.Clear();
            _given.Clear();
            Tell("stopped", "Your lieutenant's orders are over" + (why == null ? "" : " (" + why + ")") + (n == 0 ? "." : ": all your formations are yours, and keep what they were told last."));
        }

        /// <summary>The battle is decided: nothing is ordered any more.</summary>
        internal void Decided()
        {
            foreach (string g in _given.ToList()) Lose(g);
            _decided = true;
        }

        /// <summary>I have fallen, and the game has given my formations to its AI: these are taken back from it, and no other.</summary>
        internal List<string> Fell() => Given;
    }
}
