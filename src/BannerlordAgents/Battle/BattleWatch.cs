using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.Battle
{
    /// <summary>What I want to be told of: a condition as in a written order, and what is said when it comes true.</summary>
    internal sealed class BattleTell
    {
        public Expr When;
        public string Text, Say;
        /// <summary>The names of formations that stand in quotation marks, by the word that stands for each in When.</summary>
        internal Dictionary<string, string> Named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// What I want to be told of in a battle (contract battle-lieutenant, section 6): conditions in the language of written orders, but about the whole field and not from one formation's
    /// place. Code reads them at each look and says each once, when it comes true. No game types.
    /// </summary>
    internal sealed class BattleWatch
    {
        internal const int Most = 12, Longest = 400;
        /// <summary>The language has no text in quotation marks, and "their cavalry" is two words: a name in quotation marks, single or double, is read here.</summary>
        private static readonly Regex Quoted = new Regex("\"([^\"]*)\"|'([^']*)'");
        private static readonly HashSet<string> Names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "battle_seconds", "seconds", "enemies", "general_there", "infantry", "archers", "cavalry", "horse_archers" };
        private static readonly Dictionary<string, int> Functions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["men"] = 1, ["losses"] = 1, ["had"] = 1, ["fallen"] = 1, ["fled"] = 1, ["arrows"] = 1, ["morale"] = 1, ["running"] = 1, ["speed"] = 1, ["ahead"] = 1, ["beside"] = 1, ["kind"] = 1, ["gone"] = 1,
            ["in_contact"] = 1, ["distance"] = 2, ["coming"] = 2, ["nearest"] = 1, ["min"] = 2, ["max"] = 2, ["abs"] = 1
        };
        private static readonly string[] AboutMen = { "arrows", "morale", "running" };

        private readonly List<KeyValuePair<BattleTell, double>> _open = new List<KeyValuePair<BattleTell, double>>();
        /// <summary>One of them asks about arrows, morale or flight, which takes a look at every man.</summary>
        internal bool LooksAtMen { get; private set; }
        internal int Count => _open.Count;

        /// <summary>Null when it can't be read; fault says why, in words for me.</summary>
        internal static BattleTell Read(JToken t, out string fault)
        {
            fault = null;
            if (!(t is JObject o)) { fault = "a line of \"tell\" is no object"; return null; }
            string when = Text(o, "when"), say = Text(o, "say");
            if (when == null || say == null) { fault = "\"tell\" needs \"when\" and \"say\""; return null; }
            if (when.Length > Longest) { fault = "a condition of \"tell\" may have " + Longest + " characters"; return null; }
            var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Expr e;
            try { e = Expr.Parse(Quoted.Replace(when, m => { string w = "_name" + named.Count; named[w] = (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).Trim(); return w; })); }
            catch (Exception x) { fault = "tell \"" + when + "\" can't be read: " + x.Message; return null; }
            string bad = null;
            e.Walk(n => { if (!Names.Contains(n) && !BattleSiegeSides.Words.Contains(n) && !named.ContainsKey(n)) bad = bad ?? "there is nothing called \"" + n + "\""; },
                (f, n) => { if (!Functions.TryGetValue(f, out int want) && !BattleSiegeSides.Functions.TryGetValue(f, out want)) bad = bad ?? "there is no function called \"" + f + "\""; else if (want != n) bad = bad ?? f + " takes " + want; });
            if (bad != null) { fault = "tell \"" + when + "\": " + bad; return null; }
            return new BattleTell { When = e, Text = when, Say = say, Named = named };
        }

        private static string Text(JObject o, string name) => o.TryGetValue(name, StringComparison.OrdinalIgnoreCase, out JToken t) && t.Type == JTokenType.String && ((string)t).Trim().Length > 0 ? ((string)t).Trim() : null;

        /// <summary>at: the battle's time when it was asked for. The same condition again takes the older one's place; of too many the oldest goes.</summary>
        internal void Add(BattleTell t, double at)
        {
            if (t?.When == null) return;
            _open.RemoveAll(o => BattleText.Same(o.Key.Text, t.Text));
            if (_open.Count >= Most) _open.RemoveAt(0);
            _open.Add(new KeyValuePair<BattleTell, double>(t, at));
            Reckon();
        }

        internal void Clear() { _open.Clear(); LooksAtMen = false; }

        private void Reckon()
        {
            bool men = false;
            foreach (KeyValuePair<BattleTell, double> o in _open) o.Key.When.Walk(n => { }, (f, n) => men |= AboutMen.Contains(f, StringComparer.OrdinalIgnoreCase));
            LooksAtMen = men;
        }

        /// <summary>What has come true, each once. One that can't be worked out now - a formation isn't there yet, a number isn't known - simply isn't true.</summary>
        internal List<string> Look(BattleMoment now)
        {
            var said = new List<string>();
            foreach (KeyValuePair<BattleTell, double> o in _open.ToList())
            {
                bool yes;
                try { yes = Expr.Truthy(o.Key.When.Eval(new Scope(now, o.Value, o.Key.Named))); }
                catch (Exception) { yes = false; }
                if (!yes) continue;
                said.Add(o.Key.Say);
                _open.Remove(o);
            }
            if (said.Count > 0) Reckon();
            return said;
        }

        private sealed class Scope : IScope
        {
            private readonly BattleMoment _now;
            private readonly double _at;
            private readonly Dictionary<string, string> _named;
            internal Scope(BattleMoment now, double at, Dictionary<string, string> named) { _now = now; _at = at; _named = named; }

            private BattleFormation By(object name)
            {
                BattleFormation f = name is string s ? _now.OwnBy(s) ?? _now.TheirsBy(s) : null;
                return BattleMoment.Gone(f) ? null : f;
            }

            public object Get(string name)
            {
                if (_named.TryGetValue(name, out string n)) return n;
                if (BattleSiegeSides.Get(name, _now, null, null, out object castle)) return castle;
                switch (name.ToLowerInvariant())
                {
                    case "battle_seconds": return _now.T;
                    case "seconds": return _now.T - _at;
                    case "enemies": return (double)_now.Theirs.Count(f => !BattleMoment.Gone(f));
                    case "general_there": return _now.General != null;
                    case "horse_archers": return "horse archers";
                    case "infantry": case "archers": case "cavalry": return name.ToLowerInvariant();
                    default: return null;
                }
            }

            public object Call(string fn, object[] a)
            {
                fn = fn.ToLowerInvariant();
                if (BattleSiegeSides.Call(fn, a, _now, out object castle)) return castle;
                if (fn == "min" || fn == "max" || fn == "abs")
                {
                    double x = Expr.Number(a[0]), y = a.Length > 1 ? Expr.Number(a[1]) : 0;
                    return double.IsNaN(x) || double.IsNaN(y) ? (object)null : fn == "abs" ? Math.Abs(x) : fn == "min" ? Math.Min(x, y) : Math.Max(x, y);
                }
                BattleFormation f = By(a[0]);
                if (fn == "gone") return f == null && _now.NotRead(a[0]) ? (object)null : f == null;
                if (f == null) return null;
                switch (fn)
                {
                    case "men": return Known(f.Men);
                    case "losses": return Known(f.Losses);
                    case "had": return Known(f.Had);
                    case "fallen": return Known(f.Fallen);
                    case "fled": return Known(f.Fled);
                    case "arrows": return Known(f.Arrows);
                    case "morale": return Known(f.Morale);
                    case "running": return Known(f.Running);
                    case "speed": return Known(f.Speed);
                    case "ahead": return f.At?[0];
                    case "beside": return f.At?[1];
                    case "kind": return f.Kind;
                    case "in_contact": return f.Contact != null && f.Contact.Count > 0;
                    case "nearest": return f.At == null ? null : _now.Theirs.Where(t => !BattleMoment.Gone(t) && t.At != null).OrderBy(t => BattlePlaces.Gap(f, t)).FirstOrDefault()?.Name;
                }
                BattleFormation g = By(a[1]);
                if (g == null || f.At == null || g.At == null) return null;
                if (fn == "distance") return BattlePlaces.Gap(f, g);
                if (fn != "coming" || Known(f.Speed) == null) return null;
                if (f.Heading == null) return 0.0;
                double[] m = BattlePlaces.Middle(g), x0 = BattlePlaces.Middle(f);
                double dx = m[0] - x0[0], dy = m[1] - x0[1], l = Math.Sqrt(dx * dx + dy * dy);
                return l < 1e-6 ? 0.0 : f.Speed.Value * (f.Heading[0] * dx + f.Heading[1] * dy) / l;
            }

            private static object Known(double? v) => v.HasValue && v.Value >= 0 ? v : null;
        }
    }
}
