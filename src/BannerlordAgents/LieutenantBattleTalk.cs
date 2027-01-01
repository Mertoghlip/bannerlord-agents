using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using BannerlordAgents.Battle;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>A wake for my lieutenant's battle room: what every wake holds, and my words (contract battle-lieutenant, 6).</summary>
    internal sealed class LieutenantWake : BattleWake
    {
        /// <summary>opening: how the war stands, our last talk on the map, how I like my battles fought.</summary>
        public string War;
        /// <summary>words: my newest words, and those before them that got no answer yet.</summary>
        public string Said;
        public List<string> Earlier;
        public bool? Fight;
        public List<string> Given;
        public string Level;
        /// <summary>words: from where I look as I send them and which way, in the army's own metres: "the hill on the left" is left for my eyes.</summary>
        public double[] LookFrom, LookTo;
        /// <summary>words: what is marked on the field as I send them, a line each: "the second one" is one of these.</summary>
        public List<string> Marks;
    }

    /// <summary>
    /// The talk of one battle, without the game in it, so that the checks run it by themselves (the entries battle-lieutenant.does-what-i-say, at-once, where-shows, not-unasked and
    /// answer-old). My words go out the moment I send them. When I write again before the answer is there, the new words go out with the old ones beside them, and only the answer to both
    /// counts. An answer that comes too late by the battle's own time is shown and nothing of it is carried out. Whatever I wrote ends in an answer, or in a line that says none came.
    /// </summary>
    internal sealed class LieutenantBattleTalk
    {
        /// <summary>me; it (its words to me); told (what code tells me: refused, broken down, asked for); aside (small print, only in the box).</summary>
        internal sealed class Line
        {
            public string Kind, Text;
            /// <summary>It is said to me while the box is shut, too, in the game's own chat; else it only stands in the box.</summary>
            public bool Chat;
            /// <summary>When it first stood in the open box, by the box's clock (s); null: not yet.</summary>
            public double? Drawn;
        }

        /// <summary>Words of mine on their way.</summary>
        private sealed class Sent
        {
            public int N;
            public string Words;
            /// <summary>All messages of mine that went out for the first time with it, the newest last: each of them waits for an answer, not only that one.</summary>
            public List<Said> All = new List<Said>();
            /// <summary>What it was told with it for the first time of its orders. When no answer comes to it, or newer words overtake it, it has never read that, and is told again.</summary>
            public List<string> Last = new List<string>();
            /// <summary>The battle's time as I sent them, and the wall's.</summary>
            public double T, Wall;
            /// <summary>The battle's time of the oldest words that still wait with them: my hand has been newer than some of these words, when it moved since then.</summary>
            public double Oldest;
            /// <summary>The field as it was told it with them, and whether the fight had begun.</summary>
            public BattleMoment Field;
            public bool Fight;
        }

        /// <summary>One exchange, for the report.</summary>
        internal sealed class Said
        {
            public double T;
            public string Me, It, Why;
            public List<string> Given = new List<string>(), Refused = new List<string>();
        }

        /// <summary>After so many seconds without an answer the box says that it is still waiting; after so many it gives the answer up (the battle room itself gives up long before).</summary>
        internal const double StillWaiting = 20, GiveUp = 300;
        /// <summary>So many letters of a line go into the game's chat, which shows it for ten seconds; the rest is in the box (battle-lieutenant.chat-most).</summary>
        internal const int MostInChat = 240;
        private const int MostLines = 200, MostNote = 400;

        /// <summary>The parts of an answer that the tools carry out.</summary>
        private static readonly string[] Doing = { "take", "give_back", "men", "place", "orders", "write", "engines", "tell" };

        private readonly IMySide _side;
        private readonly Action<object> _kept;
        private readonly string _war;
        /// <summary>From where I look and which way, on the map: x, y, dx, dy; null when it isn't known.</summary>
        internal Func<double[]> View;
        private readonly List<Said> _unsent = new List<Said>();
        private readonly List<string> _last = new List<string>();
        private readonly List<Sent> _sent = new List<Sent>();
        /// <summary>The field as it stood in the last message it answered, and whether the fight had begun by then; null until it has answered one.</summary>
        private BattleMoment _read;
        private bool _readFight;
        private double _wall;
        private bool _stillTold, _closed;
        private string _dead;

        internal readonly List<Line> Lines = new List<Line>();
        internal readonly List<Said> Talked = new List<Said>();
        /// <summary>What it noted about how I like my battles fought, and my words about the war, for the campaign's conversation.</summary>
        internal readonly List<string> Notes = new List<string>(), War = new List<string>();
        /// <summary>What code told me in the fight, for the report.</summary>
        internal readonly List<string> Told = new List<string>();
        internal int Wrongs, Rights;
        /// <summary>Counts up with every change of the lines.</summary>
        internal int Turn { get; private set; }

        /// <summary>war: what the opening tells of the war. kept: gets a record of everything said, as it is said.</summary>
        internal LieutenantBattleTalk(IMySide side, string war, Action<object> kept = null)
        {
            _side = side;
            _war = war;
            _kept = kept;
        }

        /// <summary>The battle begins to load: its conversation begins too, so that my first words don't wait for it.</summary>
        internal void Open()
            => _side.Send(new LieutenantWake { Kind = "opening", Asks = "nothing", T = _side.T, Why = new List<string> { "a battle begins" }, About = _side.About, War = _war, Level = Level });

        private string Level => _side.Level == MyLevel.Orders ? "orders" : "talk";

        /// <summary>Words of mine have no answer yet.</summary>
        internal bool Waiting => _sent.Count + _unsent.Count > 0;

        /// <summary>What the box says under the lines.</summary>
        internal string Status
        {
            get
            {
                if (_closed) return "";
                if (_unsent.Count > 0) return _side.There ? "Your lieutenant is thinking..." : "Your words go out as soon as both armies stand on the field.";
                if (_sent.Count == 0) return "";
                double s = _wall - _sent[_sent.Count - 1].Wall;
                return s < StillWaiting ? "Your lieutenant is thinking..." : "Still waiting for your lieutenant, " + N(s) + " seconds now.";
            }
        }

        /// <summary>The last lines for the box: as many as fit in it, the newest always.</summary>
        internal List<Line> Recent
        {
            get
            {
                var l = new List<Line>();
                int rows = 0;
                for (int i = Lines.Count - 1; i >= 0; i--)
                {
                    int r = Lines[i].Text.Split('\n').Sum(x => 1 + x.Length / 62);
                    if (l.Count > 0 && rows + r > 12) break;
                    rows += r;
                    l.Insert(0, Lines[i]);
                }
                return l;
            }
        }

        /// <summary>What is to be said to me and hasn't been yet: into the game's chat while the box is shut. While it is open I read it there.</summary>
        internal readonly List<Line> Shown = new List<Line>();
        internal List<Line> TakeShown() { var l = new List<Line>(Shown); Shown.Clear(); return l; }

        /// <summary>
        /// A line as the game's chat gets it: one, short, and told apart from the game's own by how it begins (battle-lieutenant.in-the-chat). The marks "less than" and "greater than" would
        /// be read as orders to the text's look.
        /// </summary>
        internal static string InChat(Line l) => InChat(l, false);
        /// <remarks>whole: nothing is cut off, because no box can show the rest.</remarks>
        internal static string InChat(Line l, bool whole)
        {
            string s = Regex.Replace(l.Text ?? "", @"\s+", " ").Trim().Replace('<', '(').Replace('>', ')');
            if (s.IndexOf("lieutenant", 0, Math.Min(60, s.Length), StringComparison.OrdinalIgnoreCase) < 0) s = "Lieutenant: " + s;
            return whole || s.Length <= MostInChat ? s : s.Substring(0, MostInChat).TrimEnd() + "... (Enter shows the rest)";
        }

        private void Add(string kind, string text, bool screen)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) return;
            var line = new Line { Kind = kind, Text = text, Chat = screen };
            Lines.Add(line);
            if (Lines.Count > MostLines) Lines.RemoveRange(0, Lines.Count - MostLines);
            Turn++;
            if (screen) Shown.Add(line);
        }

        // ---------------------------------------------------------------- my words

        /// <summary>I pressed Enter. The words are kept before anything else is done with them, and go out with the battle's next frame.</summary>
        internal void Says(string words)
        {
            words = (words ?? "").Trim();
            if (words.Length == 0 || _closed || Over) return;
            _kept?.Invoke(new { t = _side.T, me = words });
            Add("me", "You: " + words, false);
            var said = new Said { T = _side.T, Me = words };
            Talked.Add(said);
            if (_dead != null) { None(new List<Said> { said }, _dead); return; }
            if (_side.Gone is string gone) { None(new List<Said> { said }, gone); return; }
            _unsent.Add(said);   // the battle's next frame sends them (Tick): the box's own comes while the game moves its men, and nobody may look at them then
        }

        private void Send()
        {
            if (_unsent.Count == 0 || !_side.There) return;
            // words of mine that have waited too long already would be carried out too late with these new ones: I am told, and only the newer ones go
            List<Sent> old = _sent.Where(s => _side.T - s.T > _side.Old).ToList();
            _sent.RemoveAll(old.Contains);
            NeverRead(old);
            None(old.SelectMany(s => s.All).ToList(), "none came in time");
            List<Sent> before = _sent.ToList();
            List<string> earlier = before.SelectMany(s => s.All).Concat(_unsent.Take(_unsent.Count - 1)).Select(s => s.Me).ToList();
            string words = _unsent[_unsent.Count - 1].Me;
            News();
            BattleMoment now = _side.Moment(true);
            bool fight = _side.Fight;
            var w = new LieutenantWake
            {
                Kind = "words", Asks = "answer", T = _side.T, Why = new List<string> { "I wrote to you" }, About = _side.About, Frame = _side.Frame, Ground = _side.Ground, Moment = now, Changes = Changed(now),
                Said = words, Earlier = earlier.Count > 0 ? earlier : null, Fight = fight, Given = _side.Given ?? new List<string>(), Marks = _side.Marks is List<string> m && m.Count > 0 ? new List<string>(m) : null, Level = Level, Last = before.SelectMany(s => s.Last).Concat(_last).ToList()
            };
            double[] v = null;
            try { v = View?.Invoke(); } catch (Exception e) { Diag.Swallowed("where I look, for the lieutenant", e); }
            if (v != null && v.Length == 4 && _side.Frame is BattleFrameOfReference f && v[2] * v[2] + v[3] * v[3] > 1e-6) { w.LookFrom = f.FromMap(v[0], v[1]); w.LookTo = f.TurnFromMap(v[2], v[3]); }
            int n = _side.Send(w);
            var sent = new Sent { N = n, Words = words, All = new List<Said>(_unsent), Last = new List<string>(_last), T = _side.T, Wall = _wall, Oldest = before.Select(s => s.T).DefaultIfEmpty(_side.T).Min(), Field = now, Fight = fight };
            _last.Clear();
            // what went along with the new words waits with them; the newest wake answers for all
            _unsent.Clear();
            _sent.Add(sent);
            _stillTold = false;
            Turn++;
        }

        /// <summary>
        /// What has changed on the field since the last message it answered, a line each (battle-lieutenant.told-changes). One that got no answer, or was overtaken by newer words of mine, it
        /// hasn't read, so the count goes back behind it.
        /// </summary>
        private List<string> Changed(BattleMoment now)
        {
            if (_read == null || now == null) return new List<string>();
            try
            {
                // while I place my men as the attacker the game hides the enemy from me: who is seen when the fight begins has stood there all the time (battle-lieutenant.hidden-not-new)
                List<BattleFormation> theirs = !_readFight && _read.Theirs.Count == 0 ? now.Theirs : _read.Theirs;
                return BattleDesk.Changes(Read(_read, now, theirs), Read(now, _read, now.Theirs), _side.About?.NewMen != null);
            }
            catch (Exception e) { Diag.Swallowed("what has changed on the field, for the lieutenant", e); return new List<string>(); }
        }

        /// <summary>A moment without those of my formations that couldn't be looked at in the other one: they are neither gone nor new.</summary>
        private static BattleMoment Read(BattleMoment m, BattleMoment other, List<BattleFormation> theirs)
            => new BattleMoment { T = m.T, Own = m.Own.Where(f => !other.NotRead(f.Name)).ToList(), Theirs = theirs, General = m.General, NewMenAt = m.NewMenAt, ToCome = m.ToCome };

        /// <summary>No answer came to these messages of mine, or none can come: all of them are named, for each may have been an order (battle-lieutenant.words-answered).</summary>
        private void None(List<Said> words, string why)
        {
            if (words.Count == 0) return;
            why = (why ?? "").Trim().TrimEnd('.');
            Unanswered(words, why);
            Add("told", "No answer to " + Named(words) + (why.Length > 0 ? ": " + why : "") + ". Your men keep the orders they have.", true);
        }

        /// <summary>"archers to the hill" and "no, to the wood"; shorter when there are many, so that the line keeps its end in the game's chat.</summary>
        private static string Named(List<Said> words) => string.Join(" and ", words.Select(w => "\"" + Short(w.Me, words.Count > 2 ? 30 : 60) + "\""));

        /// <summary>What has become of its orders since the last look, behind what is older: it always reads oldest first, else it takes an old state for the new one.</summary>
        private void News() => _last.AddRange(_side.Since() ?? new List<string>());

        private void Unanswered(List<Said> all, string why)
        {
            News();
            foreach (Said s in all)
            {
                s.Why = why.Length > 0 ? why : "no answer came";
                _last.Add("my words \"" + Short(s.Me, 200) + "\" got no answer from you, and nothing was done about them");
                _kept?.Invoke(new { t = _side.T, no_answer = s.Me, why });
            }
        }

        /// <summary>These messages are given up and wait no more: what stood in them of its orders goes with my next words, before all that is newer, also before what stands in those that still wait.</summary>
        private void NeverRead(List<Sent> given) => (_sent.Count > 0 ? _sent[0].Last : _last).InsertRange(0, given.SelectMany(s => s.Last));

        /// <summary>
        /// Its program makes no further call in this battle: whatever I write from now on is told so at once. An answer that had come before counts and is read first. Gives what is said of
        /// words that still waited, for the one line about the stop; null when none did.
        /// </summary>
        internal string Stops(string why)
        {
            why = (why ?? "").Trim().TrimEnd('.');
            _dead = "your lieutenant has stopped" + (why.Length > 0 ? " (" + why + ")" : "");
            if (_closed) return null;
            _stopping = true;
            try { if (!Over && !_side.Over) while (_side.Answer(out BattleReply r)) On(r); }
            finally { _stopping = false; }
            Told.Add(N(_side.T) + " s: you could answer no more in this battle" + (why.Length > 0 ? ": " + why : ""));
            if (_sent.Count + _unsent.Count == 0) return null;
            List<Said> waited = Waited();
            _sent.Clear();
            _unsent.Clear();
            Unanswered(waited, _dead);
            return "Your words " + Named(waited) + " got no answer.";
        }
        /// <summary>The one line about the stop is still to come: a refusal that lies there says nothing of its own.</summary>
        private bool _stopping;

        internal void StopLine(string text)
        {
            if (_closed) return;
            _kept?.Invoke(new { t = _side.T, told = "stop", text });
            Add("told", text, true);
        }

        // ---------------------------------------------------------------- each frame

        /// <summary>The battle is decided, or I have left it: from the first look at it that says so on, nothing is sent, taken or marked any more.</summary>
        internal bool Over { get; private set; }

        /// <summary>dt: seconds by the clock on the wall, whatever the battle's speed.</summary>
        internal void Tick(double dt)
        {
            if (_closed) return;
            if (!Over && _side.Over) Over = true;
            if (Over) return;
            _wall += Math.Max(0, dt);
            if (_unsent.Count > 0) Send();
            while (_side.Answer(out BattleReply r)) On(r);
            if (_sent.Count + _unsent.Count > 0 && _side.Gone is string gone) GiveAllUp(gone);
            if (_sent.Count > 0)
            {
                double s = _wall - _sent[_sent.Count - 1].Wall;
                if (s >= GiveUp) GiveAllUp("nothing came for " + N(GiveUp / 60) + " minutes");
                else if (s >= StillWaiting && !_stillTold) { _stillTold = true; Add("aside", "(Still waiting for your lieutenant's answer.)", true); }
            }
        }

        /// <summary>Every message of mine without an answer, oldest first.</summary>
        private List<Said> Waited() => _sent.SelectMany(s => s.All).Concat(_unsent).ToList();

        private void GiveAllUp(string why)
        {
            List<Said> words = Waited();
            List<Sent> given = _sent.ToList();
            _sent.Clear();
            _unsent.Clear();
            NeverRead(given);
            None(words, why);
        }

        private void On(BattleReply r)
        {
            Sent s = _sent.FirstOrDefault(x => x.N == r.N);
            if (s == null)
            {
                // the opening's: nothing was asked. That no answer can come in this battle I am told when I write, and at once when I have written already
                if (r.Ok || !r.Last) return;
                _dead = _dead ?? r.Why ?? "it can't answer in this battle";
                if (!_stopping && _sent.Count + _unsent.Count > 0) GiveAllUp(_dead);
                return;
            }
            bool newest = _unsent.Count == 0 && _sent[_sent.Count - 1] == s;   // words that wait for the battle's next frame are newer still
            if (!r.Ok)
            {
                if (r.Last) _dead = _dead ?? r.Why ?? "it can't answer any more in this battle";
                if (_stopping) return;
                if (newest || r.Last) GiveAllUp(r.Why);   // else overtaken by newer words of mine, which hold these too: their answer is still to come
                return;
            }
            // I have written again since: the newer words hold these too, and only their answer counts
            if (!newest) { _kept?.Invoke(new { t = _side.T, answer_to_older_words = r.N, answer = r.Raw }); return; }
            _sent.Clear();
            _read = s.Field;
            _readFight = s.Fight;
            Take(s, r);
        }

        // ---------------------------------------------------------------- its answer

        private void Take(Sent s, BattleReply r)
        {
            JObject a = Object(r.Raw);
            List<Said> of = Talked.Where(x => x.It == null && x.Why == null).ToList();
            Said mine = of.LastOrDefault() ?? new Said { T = s.T, Me = s.Words };
            string say = Text(a?["say"]);
            foreach (Said x in of) x.It = x == mine ? say ?? "" : "(answered with the next)";
            bool acts = r.Answer != null && (a == null || Doing.Any(k => a[k] is JToken t && t.Type != JTokenType.Null && !(t is JContainer c && c.Count == 0)));
            double age = _side.T - s.T;
            bool late = acts && age > _side.Old;
            MySideTaken taken = null;
            if (acts && !late) taken = _side.Take(r.Answer, s.Oldest);
            mine.Given = taken?.Given ?? new List<string>();
            mine.Refused = taken?.Refused ?? new List<string>();
            if (say != null) Add("it", "Lieutenant: " + say, true);
            if (late)
            {
                Add("told", "That took " + N(age) + " seconds of the battle, so nothing of it was carried out. Say it again if you still want it.", true);
                mine.Refused.Add("nothing was carried out: the answer came after " + N(age) + " s of battle");
                News();
                _last.Add("your last answer came " + N(age) + " s of battle after my words, and nothing of it was carried out");
            }
            // on my screen with my numbers; the report and the next message keep the names of the tables
            if (mine.Given.Count > 0) Add("aside", "(Given: " + LieutenantNumbers.In(string.Join("; ", mine.Given), _side.Groups) + ".)", say == null);
            if (taken != null && taken.Refused.Count > 0) Add("told", "Not done: " + LieutenantNumbers.In(string.Join("; ", taken.Refused.Select(x => x.TrimEnd('.'))), _side.Groups) + ".", true);
            if (say == null && mine.Given.Count + mine.Refused.Count == 0) Add("aside", "(Your lieutenant answered without a word to you.)", true);
            if (a != null)
            {
                if (a["mark"] is JToken mark && mark.Type != JTokenType.Null) Unknown(_side.Mark(Texts(mark)));
                if (a["wrong"] is JObject wrong) Wrong(wrong);
                foreach (string note in Texts(a["note"]).Select(x => Short(x, MostNote)).Where(x => !Notes.Contains(x)))
                {
                    Notes.Add(note);
                    Add("aside", "(Noted, how you like your battles fought: " + note + ")", false);
                }
                foreach (string war in Texts(a["war"])) About(war, s.Words);
            }
            _kept?.Invoke(new { t = _side.T, to = r.N, seconds = r.Seconds, say, given = mine.Given, refused = mine.Refused, late, answer = r.Raw });
        }

        private void Wrong(JObject o)
        {
            bool right = o["right"]?.Type == JTokenType.Boolean && (bool)o["right"];
            string name = _side.Wrong(Text(o["words"]), Text(o["spot"]), right);
            if (name == null) { Add("told", "That could not be kept as a note.", true); return; }
            if (right) Rights++; else Wrongs++;
            Add("aside", "(Kept as a note: " + name + ".)", false);
        }

        /// <summary>
        /// My words about the war, for the campaign's conversation. They count there as mine, so the whole message goes in which I wrote them, never the piece it has picked out: "don't send
        /// Boromir" must not arrive as "send Boromir". A piece that stands in none of my messages brings the one it has just answered.
        /// </summary>
        private void About(string war, string words)
        {
            string mine = Talked.LastOrDefault(x => Plain(x.Me).Contains(Plain(war)))?.Me ?? words;
            if (War.Contains(mine)) return;
            War.Add(mine);
            Add("aside", "(For after the battle: \"" + Short(mine, 200) + "\")", false);
        }

        /// <summary>I was to be shown something and see nothing of it: both of us are told which name it was (battle-lieutenant.crossing-marked, nothing-dropped).</summary>
        private void Unknown(List<string> names)
        {
            if (names == null || names.Count == 0) return;
            string not = string.Join(" and ", names.Select(n => "\"" + Short(n, 60) + "\""));
            Add("told", "Not marked: there is no place called " + not + " here.", true);
            News();
            _last.Add("not marked: there is no place called " + not + " here");
        }

        private static string Plain(string s) => Regex.Replace((s ?? "").ToLowerInvariant(), @"[\s""']+", " ").Trim().TrimEnd('.', '!', '?');

        // ---------------------------------------------------------------- what the tools tell me

        internal void Tell(MyTold t)
        {
            string text = (t?.Text ?? "").Trim();
            if (text.Length == 0 || _closed) return;   // also when the battle is over: that its orders ended is told at that moment
            _kept?.Invoke(new { t = _side.T, told = t.Kind, text });
            // my numbers beside the names; of what I asked to be told only the beginning is ours, the rest the lieutenant wrote itself
            string mine = t.Kind == "asked" ? LieutenantNumbers.AtTheStart(text, t.Formation, _side.Groups) : LieutenantNumbers.In(text, _side.Groups);
            // that I took a formation back by hand I know myself: it stands in the box, for whoever looks (not-unasked)
            if (t.Kind == "hand") { Add("aside", "(" + mine.TrimEnd('.') + ".)", false); return; }
            Add("told", t.Kind == "refused" ? "Not done: " + mine : mine, true);
            Told.Add(N(_side.T) + " s: " + (t.Kind == "refused" ? "not done: " : "") + text);
        }

        // ---------------------------------------------------------------- the end

        /// <summary>The battle is over: nothing more is sent, shown or taken. Words still without an answer stay without one.</summary>
        internal void Close()
        {
            _closed = true;
            foreach (Said s in Talked.Where(s => s.It == null && s.Why == null)) s.Why = "the battle ended first";
            _sent.Clear();
            _unsent.Clear();
        }

        internal const int MostTold = 12;

        /// <summary>
        /// The report to the campaign's conversation, made by code from what was said and done: who fought and how it ended, what I wanted and what came of it, what to remember. Null when I
        /// said nothing in the battle: then there is nothing it doesn't learn from the campaign itself.
        /// </summary>
        internal string Report(string result, bool left, BattleMoment last)
        {
            if (Talked.Count == 0) return null;
            var sb = new StringBuilder("Your ruler fought a battle and spoke with you in it. You don't remember it, because a battle has a conversation of its own; this is what it leaves you.\n");
            BattleAbout a = _side.About;
            var head = new[] { a?.Kind, a?.Place, a?.Date }.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            if (head.Count > 0) sb.Append("  Which: ").Append(string.Join(", ", head)).Append(a.Side != null ? "; we were the " + a.Side : "").Append(".\n");
            if (a != null && a.OwnMen + a.TheirMen > 0) sb.Append("  Men: ").Append(a.OwnMen).Append(" of ours, ").Append(a.TheirMen).Append(" of theirs").Append(a.TheirLords?.Count > 0 ? " (" + string.Join(", ", a.TheirLords.Take(6).Select(l => l.Name)) + ")" : "").Append(".\n");
            sb.Append("  How it ended: ").Append(string.IsNullOrWhiteSpace(result) ? left ? "your ruler left it before it was decided" : "not known" : result.Trim().TrimEnd('.') + (left && !result.Contains("left") ? " (your ruler left it)" : "")).Append('.');
            int fallen = last?.Own?.Sum(f => Math.Max(0, f.Fallen ?? 0)) ?? 0;
            if (fallen > 0) sb.Append(" Fallen of ours by the end: ").Append(fallen).Append('.');
            sb.Append("\n  What your ruler said in it, and what came of it:\n");
            if (Talked.Count > MostTold) sb.Append("  - (").Append(Talked.Count - MostTold).Append(" earlier messages left out)\n");
            foreach (Said s in Talked.Skip(Math.Max(0, Talked.Count - MostTold)))
            {
                sb.Append("  - \"").Append(Short(s.Me, 200)).Append("\": ");
                sb.Append(s.Why != null ? "no answer (" + Short(s.Why, 100) + ")" : string.IsNullOrWhiteSpace(s.It) ? "done without a word" : "you said \"" + Short(s.It, 200) + "\"");
                if (s.Refused.Count > 0) sb.Append("; not done: ").Append(Short(string.Join("; ", s.Refused), 200));
                sb.Append('\n');
            }
            if (Told.Count > 0) sb.Append("  What was told in it: ").Append(string.Join("; ", Told.Skip(Math.Max(0, Told.Count - 6)).Select(t => Short(t, 160)))).Append(".\n");
            if (Notes.Count > 0) sb.Append("  How your ruler likes battles fought, from what was said (it is kept for the next one): ").Append(string.Join("; ", Notes)).Append(".\n");
            if (War.Count > 0) sb.Append("  What your ruler said in it about the war comes to you as words of its own.\n");
            return sb.ToString().TrimEnd();
        }

        // ---------------------------------------------------------------- small things

        internal static string Short(string s, int most)
        {
            s = Regex.Replace(s ?? "", @"\s+", " ").Trim();
            return s.Length <= most ? s : s.Substring(0, most).TrimEnd() + "...";
        }

        private static string N(double v) => Math.Round(v).ToString("0", CultureInfo.InvariantCulture);

        private static JObject Object(string text)
        {
            try { return text == null ? null : Json.Raw(text); }
            catch (Newtonsoft.Json.JsonException) { return null; }
        }

        private static string Text(JToken t)
        {
            if (t is JArray l) { string all = string.Join("\n", Texts(l)); return all.Length > 0 ? all : null; }
            if (!(t is JValue v) || v.Value == null) return null;
            string s = Convert.ToString(v.Value, CultureInfo.InvariantCulture).Trim();
            return s.Length > 0 ? s : null;
        }

        private static List<string> Texts(JToken t)
            => (t is JArray l ? l.Where(x => x is JValue).Select(Text) : new[] { Text(t is JContainer ? null : t) }).Where(x => x != null).ToList();
    }
}
