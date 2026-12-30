using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>
    /// The task that runs and the card that waits for my yes (unit front-card). Running and Shown are for reading; a card changes only through what stands here. The tasks are kept as a list, in the
    /// save too, so that several at once need no new form (lieutenant.task-most).
    /// </summary>
    internal sealed class FrontBook
    {
        /// <summary>lieutenant.task-most. A check may set it.</summary>
        internal static int Most = 1;

        private sealed class Gone
        {
            public string Lord, Why;
            /// <summary>Struck off; off a card that only waited; and told of already, because he left the running task as well.</summary>
            public bool Struck, Waited, Told;
        }

        private readonly List<FrontCard> _running = new List<FrontCard>();
        private readonly List<Gone> _gone = new List<Gone>();
        // the message whose answer showed the card that waits, and whether that card is the running task's, changed
        private int _shownAt = -1;
        private bool _shownChanges;
        // whom I have ordered away since the card that waits was shown: my yes to it brings none of them back (lieutenant.task-never-over-mine)
        private readonly List<Gone> _away = new List<Gone>();
        private string _ended;

        public FrontCard Running => _running.FirstOrDefault();
        public FrontCard Shown { get; private set; }

        /// <summary>New each time a card is shown that differs from the one that waits: who notes it when words of mine go out can tell whether that card stood there then (Begin's seen).</summary>
        public int Showing { get; private set; }

        /// <summary>The names in the lines of News; whoever knows the game fills it. Until then the ids stand there.</summary>
        public Func<string, string> Name = id => id;

        /// <summary>
        /// A card I am shown with the answer to message chat. The same card shown again is one I could read since the first time, also without the lords I have ordered away in between; with one of them
        /// on it, only this one says that he belongs to it all the same.
        /// </summary>
        public void Show(FrontCard card, int chat) => Show(card, chat, false);

        private void Show(FrontCard card, int chat, bool changes)
        {
            if (card == null) { Unshow(); return; }
            // the card that waits is the one without them: shown so it is known to me, shown with one of them again it isn't
            bool same = Shown != null && card.Same(Rest());
            if (!same) Showing++;
            _shownAt = same && _shownAt >= 0 ? Math.Min(_shownAt, chat) : chat;
            _away.Clear();
            Shown = card.Copy();
            _shownChanges = changes;
        }

        private void Unshow()
        {
            Shown = null;
            _shownAt = -1;
            _shownChanges = false;
            _away.Clear();
        }

        /// <summary>The card that waits, without the lords I have ordered away since it was shown.</summary>
        private FrontCard Rest()
        {
            FrontCard c = Shown?.Copy();
            if (c != null) c.Lords = c.Lords.Where(l => !Away(l)).ToList();
            return c;
        }

        private bool Away(string lord) => _away.Any(g => string.Equals(g.Lord, lord, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// A task begins (lieutenant.task-begins): in an answer to words I typed when I could have read its card, and only as that card had it. Null when it has begun, else why not. asked: the card as the
        /// answer has it, null for the one shown; one that differs is shown and waits. A yes to a card that changes the running task changes it. A lord I ordered away after it was shown doesn't come with
        /// it, and I am told so (News). seen false: the card that waits now was shown only after I had written the words, as by a late answer to an older message, which the messages' numbers don't tell.
        /// </summary>
        public string Begin(FrontCard asked, int chat, bool typed, int read, double hours, bool seen = true)
        {
            bool other = asked != null && !asked.Same(Shown) && !asked.Same(Rest());
            if (_running.Count >= Most && (other || !_shownChanges))
                return "\"" + Running.Name + "\" runs, and no more than " + (Most == 1 ? "one task" : Most + " tasks") + " may run at a time: it has to end first";
            if (Shown == null && asked == null) return "no card was shown that it could begin with" + (_ended == null ? "" : ". " + _ended);
            if (other)
            {
                string had = Shown?.Name;
                Show(asked, chat);
                return had == null ? "its card wasn't shown before: it is now, and waits for a yes" : "its card isn't the one that was shown: it is shown now as it is, and waits for a yes";
            }
            if (!typed) return "a task begins only with a yes typed in the window; its card waits for that";
            if (!seen || chat <= _shownAt || read < _shownAt) return "these words were written before its card could be read; it waits for a yes";
            FrontCard c = Rest();
            if (c.Lords.Count == 0) return "you have ordered all its lords away since its card was shown, so nobody is left to work on it";
            _gone.AddRange(_away.Where(g => !g.Told && FrontCard.In(Shown.Lords, g.Lord)).Select(g => new Gone { Lord = g.Lord, Why = g.Why, Waited = true }));
            c.Given = chat;
            if (_shownChanges)
            {
                c.Since = Running.Since;
                _running[0] = c;
            }
            else
            {
                c.Since = hours;
                _running.Add(c);
            }
            Unshow();
            return null;
        }

        /// <summary>
        /// What changes on a card (lieutenant.task-changed): fields holds only that. By words I typed it holds at once; one my lieutenant thinks of itself is shown and waits for my yes (Begin). While no
        /// task runs, the card that waits is changed and shown anew. A change that can't stand changes nothing. Null when it holds, else why not.
        /// </summary>
        public string Change(JObject fields, int chat, bool typed, FrontWorld w)
        {
            FrontCard had = Running ?? Rest();
            if (had == null) return "no task runs that could be changed" + (_ended == null ? "" : ". " + _ended);
            FrontCard c = had.With(fields, w, out List<string> faults);
            if (faults.Count > 0) return string.Join("; ", faults);
            if (Running == null)
            {
                Show(c, chat);
                return "it hasn't begun yet: its changed card is shown and waits for a yes";
            }
            if (c.Same(Running)) return null;
            if (!typed)
            {
                Show(c, chat, true);
                return "the change wasn't asked for in typed words: the changed card is shown and waits for a yes";
            }
            c.Given = chat;
            _running[0] = c;
            if (_shownChanges) Unshow();   // made from the card as it was before
            return null;
        }

        /// <summary>The task is over, by its end or because I took it back. A change that waited for my yes goes with it; a card of another task stays.</summary>
        public void End(string why)
        {
            if (Running == null) return;
            _ended = "\"" + Running.Name + "\" has ended" + Because(why);
            _running.RemoveAt(0);
            if (_shownChanges) Unshow();
        }

        /// <summary>A lord I ordered myself leaves the task at once (lieutenant.task-mine-wins). He is on no card then, so no order of the task reaches him until I say so (lieutenant.task-never-over-mine).</summary>
        public void Leaves(string lord, string why) => Off(lord, why, false);

        /// <summary>A lord who has died or left my realm (lieutenant.task-lord-gone). One who is taken or has no party stays on the card, and nobody calls this for him.</summary>
        public void Struck(string lord, string why) => Off(lord, why, true);

        private void Off(string lord, string why, bool struck)
        {
            // new lists, never the old ones made shorter: whoever goes through the lords of a card may call this for each
            bool From(FrontCard c)
            {
                if (c == null || !FrontCard.In(c.Lords, lord)) return false;
                c.Lords = c.Lords.Where(l => !string.Equals(l, lord, StringComparison.OrdinalIgnoreCase)).ToList();
                return true;
            }
            bool was = false;
            foreach (FrontCard c in _running) was |= From(c);
            // one I only ordered away stands on the card that waits as I read it, and my yes to it leaves him out
            if (!struck && Shown != null && FrontCard.In(Shown.Lords, lord) && !Away(lord)) _away.Add(new Gone { Lord = lord, Why = why, Told = was });
            if (struck) was |= From(Shown);
            if (was) _gone.Add(new Gone { Lord = lord, Why = why, Struck = struck });
        }

        /// <summary>The lines on lords who left or were struck off since it was last asked, for the next report and for my lieutenant.</summary>
        public List<string> News()
        {
            string Called(string id) { string n = Name?.Invoke(id); return string.IsNullOrWhiteSpace(n) ? id : n; }
            List<string> lines = _gone.Select(g => Called(g.Lord) + (g.Struck ? " was struck off the card" : g.Waited ? " isn't in the task, for you ordered him away after its card was shown; a word of yours brings him back" : " has left the task") + Because(g.Why)).ToList();
            _gone.Clear();
            return lines;
        }

        private static string Because(string why) => string.IsNullOrWhiteSpace(why) ? "" : ": " + why.Trim();

        // ---------- with the save (lieutenant.task-with-the-save) ----------

        public JObject KeepForSave()
        {
            var o = new JObject { ["running"] = new JArray(_running.Select(c => new JObject { ["card"] = c.ToJson(), ["given"] = c.Given, ["since"] = c.Since })) };
            JArray Lords(List<Gone> all) => new JArray(all.Select(g => new JObject { ["lord"] = g.Lord, ["why"] = g.Why, ["struck"] = g.Struck, ["waited"] = g.Waited, ["told"] = g.Told }));
            if (Shown != null) o["shown"] = new JObject { ["card"] = Shown.ToJson(), ["chat"] = _shownAt, ["changes"] = _shownChanges, ["away"] = Lords(_away) };
            if (_gone.Count > 0) o["gone"] = Lords(_gone);
            if (_ended != null) o["ended"] = _ended;
            return o;
        }

        /// <summary>As that save had it. What is missing or strange in it is left out, and the rest is taken.</summary>
        public void AtLoad(JObject kept)
        {
            Clear();
            if (kept == null) return;
            string Word(JToken t) => t is JValue v && v.Type == JTokenType.String ? (string)v : null;
            bool Yes(JToken t) => t?.Type == JTokenType.Boolean && (bool)t;
            IEnumerable<JObject> Rows(JToken t) => (t as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>();
            IEnumerable<Gone> Lords(JToken t) => Rows(t).Where(g => Word(g["lord"]) != null).Select(g => new Gone { Lord = Word(g["lord"]), Why = Word(g["why"]), Struck = Yes(g["struck"]), Waited = Yes(g["waited"]), Told = Yes(g["told"]) });
            foreach (JObject row in Rows(kept["running"]).Take(Most))
            {
                FrontCard c = FrontCard.Kept(row["card"] as JObject);
                if (c == null) continue;
                c.Given = (int)(FrontCard.Number(row["given"]) ?? 0);
                c.Since = FrontCard.Number(row["since"]) ?? 0;
                _running.Add(c);
            }
            if (kept["shown"] is JObject shown && FrontCard.Kept(shown["card"] as JObject) is FrontCard waits && (Running != null || !Yes(shown["changes"])))
            {
                Shown = waits;
                Showing++;
                _shownAt = (int)(FrontCard.Number(shown["chat"]) ?? int.MaxValue);   // not known when it was shown: no words of mine are a yes to it until it is shown again
                _shownChanges = Yes(shown["changes"]);
                _away.AddRange(Lords(shown["away"]));
            }
            _gone.AddRange(Lords(kept["gone"]));
            _ended = Word(kept["ended"]);
        }

        public void Clear()
        {
            _running.Clear();
            _gone.Clear();
            _ended = null;
            Unshow();
        }
    }
}
