using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.Battle
{
    internal sealed class BattleRun
    {
        /// <summary>To give now; null: go on as before.</summary>
        public BattleOrder Give;
        /// <summary>Why the whole order ended; null while it goes on.</summary>
        public string Ended;
        public List<string> Calls = new List<string>();
    }

    /// <summary>Runs one written order for one formation: at each look the rules of its step are read from the top against the field as it is then. No game types.</summary>
    internal sealed class BattleRunner
    {
        private readonly BattleWritten _def;
        private readonly BattleOrder _order;
        private readonly Dictionary<string, double> _settings = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, object> _kept = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<BattleRule> _true = new HashSet<BattleRule>();
        private readonly double _started;
        private readonly BattleSpot _place;
        /// <summary>Where the place lies in the army's own metres; for a named place, from the ground. Null when it isn't known.</summary>
        private readonly double[] _placeAt;
        private readonly double[] _whomAt;
        private BattleStep _step;
        private double _since, _givenAt = double.NaN, _thereSince = double.NaN;
        private bool _first = true, _over, _looked;
        private string _given;

        internal string Step => _step.Name;
        internal bool LooksAtMen => _def.LooksAtMen;

        private BattleRunner(BattleWritten def, BattleOrder order, BattleMoment now, BattleGround ground)
        {
            _def = def;
            _order = order;
            _started = _since = now.T;
            foreach (KeyValuePair<string, BattleSetting> s in def.Settings) _settings[s.Key] = s.Value.Value;
            if (order.Settings != null) foreach (KeyValuePair<string, double> s in order.Settings) _settings[s.Key] = s.Value;
            BattleFormation me = now.OwnBy(order.Formation);
            // the place is fixed as the order starts: beside a formation means beside where it stands then ("spot" is the same worked out anew each time)
            if (order.At?.Name != null)
            {
                _place = order.At;
                BattleThing thing = ground?.By(order.At.Name);
                if (thing != null) _placeAt = ground.FromMap(thing.X, thing.Y);
            }
            else
            {
                _placeAt = order.At?.Where != null ? Beside(order.At, now, me) : order.At?.Point ?? me?.At;
                // of a place that goes by a formation, or by where this one stood, the formation's name stays with it: its height is that one's
                _place = _placeAt == null ? null : new BattleSpot { Point = (double[])_placeAt.Clone(), Of = order.At?.Where != null ? order.At.Of : order.At?.Point == null ? order.Formation : order.At.Of };
            }
            _whomAt = order.Whom == null ? null : (double[])now.OwnBy(order.Whom)?.At?.Clone();
            _step = def.Steps[def.Start];
            var scope = new Scope(this, now, false);
            foreach (KeyValuePair<string, Expr> i in def.Init) _kept[i.Key] = Safe(i.Value, scope);
        }

        /// <summary>storms: whether the army storms a castle; null when that isn't known.</summary>
        internal static BattleRunner Start(BattleWritten def, BattleOrder order, BattleMoment now, out string refused, BattleGround ground = null, bool? storms = null)
        {
            refused = def == null ? null : BattleSiegeOrders.No(order, now, storms);
            if (refused != null) return null;
            if (def == null) refused = "there is no written order called \"" + order.Rules + "\"";
            else if (BattleMoment.Gone(now.OwnBy(order.Formation))) refused = "there is no formation called \"" + order.Formation + "\" with men in it";
            else
            {
                string missing = def.Needs.FirstOrDefault(n => n == "at" ? order.At == null : n == "target" ? order.Target == null : n == "side" ? order.Side == null : order.Whom == null);
                if (missing != null) refused = "\"" + def.Name + "\" needs \"" + missing + "\"";
                else if (order.Settings != null)
                    foreach (KeyValuePair<string, double> s in order.Settings)
                        if (!def.Settings.TryGetValue(s.Key, out BattleSetting d)) refused = refused ?? "\"" + def.Name + "\" has no setting called \"" + s.Key + "\"";
                        else if (!(s.Value >= d.Min && s.Value <= d.Max)) refused = refused ?? "the setting \"" + s.Key + "\" goes from " + Expr.Show(d.Min) + " to " + Expr.Show(d.Max) + ", not " + Expr.Show(s.Value);
            }
            return refused == null ? new BattleRunner(def, order, now, ground) : null;
        }

        /// <summary>The order it gave last couldn't be carried out: a step that gives its order again and again tries the same once more.</summary>
        internal void Refused() => _given = null;

        internal BattleRun Look(BattleMoment now, bool done)
        {
            var run = new BattleRun();
            if (_over) return run;
            try
            {
                if (BattleMoment.Gone(now.OwnBy(_order.Formation))) { _over = true; run.Ended = _order.Formation + " is gone"; return run; }
                if (done && double.IsNaN(_thereSince)) _thereSince = now.T;
                if (!_looked) { _looked = true; run.Give = Order(now, false); return run; }
                var scope = new Scope(this, now, done);
                foreach (BattleRule r in _step.Rules)
                {
                    if (!Expr.Truthy(Safe(r.If, scope))) { _true.Remove(r); continue; }
                    bool anew = _true.Add(r);
                    if (anew || r.GoOn != null || r.End != null)
                    {
                        foreach (KeyValuePair<string, Expr> k in r.Remember) _kept[k.Key] = Safe(k.Value, scope);
                        if (r.Call != null) run.Calls.Add(Template.Fill(r.Call, scope, Expr.Show));
                    }
                    if (r.End != null) { _over = true; run.Ended = Template.Fill(r.End, scope, Expr.Show); return run; }
                    if (r.GoOn != null)
                    {
                        _step = _def.Steps[r.GoOn];
                        _since = now.T;
                        _true.Clear();
                        _thereSince = double.NaN;
                        _given = null;
                        run.Give = Order(now, false);
                        return run;
                    }
                }
                if (_step.Again > 0 && now.T - _givenAt >= _step.Again) run.Give = Order(now, done);
            }
            catch (Exception e) { _over = true; run.Ended = "its rules couldn't be read: " + e.Message; }
            return run;
        }

        /// <summary>
        /// The step's order with its expressions worked out; null when it comes to the same as the one given last. The first one given also carries the shape, width, facing,
        /// shooting and riding the agent asked for. What aims at nobody or leads nowhere is never given: the formation holds its ground until the rules go on.
        /// </summary>
        private BattleOrder Order(BattleMoment now, bool done)
        {
            _givenAt = now.T;
            if (_step.Order == null) return null;
            var scope = new Scope(this, now, done);
            bool missing = false;
            var filled = (JObject)BattleWritten.Filled(_step.Order, (text, field) =>
            {
                JToken v = Json(Safe(Expr.Parse(text), scope));
                // without its place, target or man an order leads nowhere; a width or facing that can't be had is only left out
                if (v == null && field != "width" && field != "face" && field != "shoot" && field != "shape" && field != "ride") missing = true;
                return v;
            });
            BattleOrder o = missing ? null : BattleAnswers.One(filled, _order.Formation, null);
            if (o == null || (o.Target != null && BattleMoment.Gone(now.TheirsBy(o.Target))) || (o.At?.Where != null && BattleMoment.Gone(now.OwnBy(o.At.Of) ?? now.TheirsBy(o.At.Of))) || (o.Whom != null && !BattleText.Same(o.Whom, "general") && BattleMoment.Gone(now.OwnBy(o.Whom))))
                o = new BattleOrder { Formation = _order.Formation, Do = "stop" };
            if (_first)
            {
                o.Shape = o.Shape ?? _order.Shape; o.Face = o.Face ?? _order.Face; o.Ride = o.Ride ?? _order.Ride; o.Shoot = o.Shoot ?? _order.Shoot;
                if (o.Width == null && !o.Fit) { o.Width = _order.Width; o.Fit = _order.Fit; }
            }
            string same = Newtonsoft.Json.JsonConvert.SerializeObject(o);
            if (same == _given) return null;
            _given = same;
            _first = false;
            return o;
        }

        private static JToken Json(object v)
        {
            if (v is BattleSpot s) return s.Point != null ? (s.Of == null ? new JArray(s.Point[0], s.Point[1]) : new JArray(s.Point[0], s.Point[1], s.Of)) : s.Name != null ? (JToken)s.Name : new JObject { [s.Where] = s.Of, ["by"] = s.By };
            if (v is double d) return double.IsNaN(d) ? null : new JValue(d);
            if (v is bool b) return new JValue(b);
            return v is string t ? new JValue(t) : null;
        }

        private static double[] Beside(BattleSpot s, BattleMoment now, BattleFormation me)
        {
            BattleFormation f = now.OwnBy(s.Of) ?? now.TheirsBy(s.Of);
            return BattleMoment.Gone(f) || f.At == null ? null : BattlePlaces.Beside(s.Where, s.By, f, Math.Max(0, me?.Width ?? 0), Math.Max(0, me?.Depth ?? 0), ReferenceEquals(f, me));
        }

        private static object Safe(Expr e, IScope s)
        {
            try { return e?.Eval(s); }
            catch (Exception) { return null; }
        }

        // ---------------------------------------------------------------- what an expression can ask

        private sealed class Scope : IScope
        {
            private readonly BattleRunner _r;
            private readonly BattleMoment _now;
            private readonly BattleFormation _me;
            private readonly bool _done;

            internal Scope(BattleRunner r, BattleMoment now, bool done) { _r = r; _now = now; _done = done; _me = now.OwnBy(r._order.Formation); }

            public object Get(string name)
            {
                if (_r._settings.TryGetValue(name, out double set)) return set;
                if (BattleSiegeSides.Get(name, _now, _r._order, _me, out object castle)) return castle;
                switch (name.ToLowerInvariant())
                {
                    case "place": return _r._place;
                    case "spot": return Spot();
                    case "seconds_there": return double.IsNaN(_r._thereSince) ? (object)null : _now.T - _r._thereSince;
                    case "target": return _r._order.Target;
                    case "whom": return _r._order.Whom;
                    case "seconds": return _now.T - _r._started;
                    case "seconds_in_step": return _now.T - _r._since;
                    case "battle_seconds": return _now.T;
                    case "men": return Known(_me.Men);
                    case "had": return Known(_me.Had);
                    case "fallen": return Known(_me.Fallen);
                    case "fled": return Known(_me.Fled);
                    case "running": return Known(_me.Running);
                    case "morale": return Known(_me.Morale);
                    case "arrows": return Known(_me.Arrows);
                    case "shields": return Known(_me.Shields);
                    case "spears": return Known(_me.Spears);
                    case "javelins": return Known(_me.Javelins);
                    case "mounted": return Known(_me.Mounted);
                    case "width": return Known(_me.Width);
                    case "depth": return Known(_me.Depth);
                    case "speed": return Known(_me.Speed);
                    case "ahead": return _me.At?[0];
                    case "beside": return _me.At?[1];
                    case "from_place": { double[] p = _r._placeAt; return p == null || _me.At == null ? (object)null : BattleDesk.Distance(p, _me.At); }
                    case "nearest": return Nearest(null)?.Name;
                    case "nearest_distance": { BattleFormation n = Nearest(null); return n == null ? null : Gap(_me, n); }
                    case "in_contact": return _me.Contact != null && _me.Contact.Count > 0;
                    case "enemies": return (double)Theirs.Count(f => !BattleMoment.Gone(f));
                    case "general_there": return _now.General != null;
                    case "infantry": case "archers": case "cavalry": return name.ToLowerInvariant();
                    case "horse_archers": return "horse archers";
                    case "done": return _done;
                }
                return _r._kept.TryGetValue(name, out object v) ? v : null;
            }

            public object Call(string fn, object[] a)
            {
                if (BattleSiegeSides.Call(fn, a, _now, out object castle)) return castle;
                switch (fn.ToLowerInvariant())
                {
                    case "min": { double x = Expr.Number(a[0]), y = Expr.Number(a[1]); return double.IsNaN(x) || double.IsNaN(y) ? (object)null : Math.Min(x, y); }
                    case "max": { double x = Expr.Number(a[0]), y = Expr.Number(a[1]); return double.IsNaN(x) || double.IsNaN(y) ? (object)null : Math.Max(x, y); }
                    case "abs": { double x = Expr.Number(a[0]); return double.IsNaN(x) ? (object)null : Math.Abs(x); }
                    case "nearest_of": return a[0] is string kind ? Nearest(kind)?.Name : null;
                    case "not_behind":
                    {
                        double[] p = Point(a[0] as BattleSpot);
                        double line = Expr.Number(a[1]);
                        return p == null || double.IsNaN(line) ? null : new BattleSpot { Point = new[] { Math.Max(p[0], line), p[1] }, Of = (a[0] as BattleSpot)?.Of };
                    }
                }
                BattleFormation f = a[0] is string s ? _now.OwnBy(s) ?? _now.TheirsBy(s) : null;
                if (BattleMoment.Gone(f)) f = null;
                if (string.Equals(fn, "gone", StringComparison.OrdinalIgnoreCase)) return f == null && _now.NotRead(a[0]) ? (object)null : f == null;
                if (f == null) return null;
                switch (fn.ToLowerInvariant())
                {
                    case "men": return Known(f.Men);
                    case "losses": return Known(f.Losses);
                    case "speed": return Known(f.Speed);
                    case "ahead": return f.At?[0];
                    case "beside": return f.At?[1];
                    case "kind": return f.Kind;
                    case "distance": return Gap(_me, f);
                    case "coming":
                    {
                        if (f.At == null || _me.At == null || Known(f.Speed) == null) return null;
                        if (f.Heading == null) return 0.0;
                        double[] m = Middle(_me), x = Middle(f);
                        double dx = m[0] - x[0], dy = m[1] - x[1], l = Math.Sqrt(dx * dx + dy * dy);
                        return l < 1e-6 ? 0.0 : f.Speed.Value * (f.Heading[0] * dx + f.Heading[1] * dy) / l;
                    }
                    case "near":
                    {
                        double metres = Expr.Number(a[1]);
                        if (double.IsNaN(metres) || metres < 0 || _me.At == null || f.At == null) return null;
                        return new BattleSpot { Point = BattlePlaces.Near(f, _me.At, metres), Of = f.Name };
                    }
                }
                return null;
            }

            private IEnumerable<BattleFormation> Theirs => _now.Theirs ?? Enumerable.Empty<BattleFormation>();

            private BattleFormation Nearest(string kind)
                => _me.At == null ? null : Theirs.Where(f => !BattleMoment.Gone(f) && f.At != null && (kind == null || BattleText.Same(f.Kind, kind))).OrderBy(f => (double)Gap(_me, f)).FirstOrDefault();

            /// <summary>The order's place as it is now: beside a formation, beside where that one stands now; a point goes along with whom as far as that one has moved.</summary>
            private BattleSpot Spot()
            {
                BattleSpot at = _r._order.At;
                if (at?.Where != null) { double[] p = Beside(at, _now, _me); return p == null ? null : new BattleSpot { Point = p, Of = at.Of }; }
                double[] whom = _r._order.Whom == null ? null : _now.OwnBy(_r._order.Whom)?.At;
                if (at?.Point == null || whom == null || _r._whomAt == null) return _r._place;
                return new BattleSpot { Point = new[] { at.Point[0] + whom[0] - _r._whomAt[0], at.Point[1] + whom[1] - _r._whomAt[1] }, Of = _r._order.Whom };
            }

            private static double[] Point(BattleSpot s) => s?.Point;

            private static object Known(double? v) => v.HasValue && v.Value >= 0 ? v : null;
            private static double[] Middle(BattleFormation f) => BattlePlaces.Middle(f);
            private static object Gap(BattleFormation a, BattleFormation b) => a.At == null || b.At == null ? (object)null : BattlePlaces.Gap(a, b);
        }
    }

    /// <summary>Blocks on the field in the army's own metres. A formation's place is the middle of its front rank; the block reaches back from there.</summary>
    internal static class BattlePlaces
    {
        private static double[] Face(BattleFormation f) => f.Facing ?? new[] { 1.0, 0 };
        private static double Size(double? v) => Math.Max(0, v ?? 0);

        internal static double[] Middle(BattleFormation f)
        {
            if (f.Centre != null) return f.Centre;
            double[] d = Face(f);
            double back = Size(f.Depth) / 2;
            return new[] { f.At[0] - d[0] * back, f.At[1] - d[1] * back };
        }

        /// <summary>The block's width and depth: of the ground its men stand on, and where that isn't known of its ranks.</summary>
        private static double Wide(BattleFormation f) => f.Block != null ? f.Block[0] : Size(f.Width);
        private static double Deep(BattleFormation f) => f.Block != null ? f.Block[1] : Size(f.Depth);

        /// <summary>The ground between two blocks, edge to edge.</summary>
        internal static double Gap(BattleFormation a, BattleFormation b) => BattleDesk.Between(Middle(a), Face(a), Wide(a), Deep(a), Middle(b), Face(b), Wide(b), Deep(b));

        /// <summary>The point on the line from the block's middle towards that place which lies so many metres from the block itself.</summary>
        internal static double[] Near(BattleFormation of, double[] towards, double metres)
        {
            double[] m = Middle(of), d = Face(of);
            double dx = towards[0] - m[0], dy = towards[1] - m[1], l = Math.Sqrt(dx * dx + dy * dy);
            if (l < 1e-6) { dx = d[0]; dy = d[1]; l = 1; }
            dx /= l; dy /= l;
            double[] at(double t) => new[] { m[0] + dx * t, m[1] + dy * t };
            double far(double t) => BattleDesk.Between(at(t), new[] { 1.0, 0 }, 0, 0, m, d, Wide(of), Deep(of));
            // the distance grows steadily along the line, so halving finds the point
            double lo = 0, hi = metres + Wide(of) + Deep(of) + 1;
            for (int i = 0; i < 60; i++) { double t = (lo + hi) / 2; if (far(t) < metres) lo = t; else hi = t; }
            return at((lo + hi) / 2);
        }

        /// <summary>
        /// Where a block of this width and depth has the middle of its front when by metres lie between it and the formation. Sides are the formation's own; facing (ahead, beside): right of
        /// (1, 0) is (0, 1). self: it is the formation itself that goes there, and it moves by so many metres (battle-words.beside-itself).
        /// </summary>
        internal static double[] Beside(string where, double by, BattleFormation of, double width, double depth, bool self = false)
        {
            double[] d = Face(of);
            double rx = -d[1], ry = d[0], fw = 0, side = 0;
            if (self) { fw = where == "ahead of" ? by : where == "behind" ? -by : 0; side = where == "left of" ? -by : where == "right of" ? by : 0; }
            else switch (where)
            {
                case "ahead of": fw = by + depth; break;
                case "behind": fw = -(Size(of.Depth) + by); break;
                case "left of": side = -(Size(of.Width) / 2 + by + width / 2); break;
                default: side = Size(of.Width) / 2 + by + width / 2; break;
            }
            return new[] { of.At[0] + d[0] * fw + rx * side, of.At[1] + d[1] * fw + ry * side };
        }
    }
}
