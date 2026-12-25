using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// The trial in a siege (battle_trial and battle_sieges both on): a list of its own for the garrison when I storm, and one for the stormers when I hold the walls. It tries what only
    /// a castle has: places with a name and a height of their own, a passage closed by a shield wall, spots on walls, aimed engines, and the game's ready ways to hold and to storm.
    /// </summary>
    internal sealed partial class BattleTrial
    {
        private bool _named;

        private BattleAnswer PlanSiege(BattleMoment m, bool placing)
        {
            BattleFormation big = m.Own.Where(f => f.Kind == "infantry").OrderByDescending(f => f.Men).FirstOrDefault() ?? m.Own.OrderByDescending(f => f.Men).FirstOrDefault();
            if (big == null) return new BattleAnswer();
            _foot = big.Name;
            _bow = m.Own.Where(f => f.Kind == "archers" && f.Name != _foot).OrderByDescending(f => f.Men).FirstOrDefault()?.Name ?? _foot;
            _was = Foot.CurrentPosition;
            Say("the enemy " + (_castle.Storms ? "storms" : "holds the walls") + ". Its " + _foot + ", " + big.Men + " men" + (_bow == _foot ? "" : ", and its " + _bow) + " get a fixed list of orders. After each a line says whether the men did it.");
            string f = Q(_foot), b = Q(_bow);
            if (_castle.Storms) return PlanStorm(f, b, placing);

            Add(6, "close a passage with a shield wall as wide as it is", () => Passage() is BattleThing p ? "{\"orders\":[{\"formation\":" + f + ",\"do\":\"go\",\"at\":" + Q((_passage = p).Name) + ",\"shape\":\"shield wall\",\"width\":\"fit\"}]}" : null, 50,
                () => Seen(To(Foot, _passage) < 8 && Foot.ArrangementOrder.OrderEnum == ArrangementOrder.ArrangementOrderEnum.ShieldWall, "its front stands " + M(To(Foot, _passage)) + " from \"" + _passage.Name + "\", which is " + M((float)(_passage.Width ?? 0)) + " wide; it is " + M(Foot.Width) + " wide and " + M(Foot.Depth) + " deep, in a " + BattleField.Shape(Foot.ArrangementOrder.OrderEnum)));
            Add(52, Asking, (string)null, 56, Spotted);
            Add(57, _bow + " to the best of these spots", () => Spot(b), 100, AtSpot);
            Add(102, "aim an engine", () => Engine(null), 127, Aims);
            Add(129, "hold the gate's side in the game's own way", "{\"orders\":[{\"formation\":" + f + ",\"do\":\"hold side\",\"side\":\"gate\"}]}", 144,
                () => { BattleThing gate = Named("outer gate"); return Seen(Foot.IsAIControlled && Way(Foot) == "DefendCastleKeyPosition" || !Foot.IsAIControlled && To(Foot, gate) < 25, "it is under " + (Foot.IsAIControlled ? "the game's way \"" + Way(Foot) + "\"" : "an order to go there") + ", " + M(To(Foot, gate)) + " from the outer gate"); });
            Add(146, null, (string)null, 153, Back);
            _placedAs = "set down in the yard";
            _placedWell = () => { BattleThing yard = Named("yard"); return yard == null ? Seen(false, "this castle's yard isn't marked") : Seen(To(Foot, yard) < 25, "its front stands " + M(To(Foot, yard)) + " from the yard's mark"); };
            bool marked = _ground.By("yard") != null;
            if (placing && !marked) { _placed = false; Say("this castle's yard isn't marked, so nobody is set down there"); }
            return BattleAnswers.Read("{" + (placing && marked ? "\"place\":[{\"formation\":" + f + ",\"at\":\"yard\"}]," : "") + "\"orders\":[{\"formation\":" + f + ",\"do\":\"stop\"}]}");
        }

        private BattleAnswer PlanStorm(string f, string b, bool placing)
        {
            Add(6, "stand in a shield wall", "{\"orders\":[{\"formation\":" + f + ",\"do\":\"stop\",\"shape\":\"shield wall\"}]}", 14,
                () => Seen(Foot.ArrangementOrder.OrderEnum == ArrangementOrder.ArrangementOrderEnum.ShieldWall, "a " + BattleField.Shape(Foot.ArrangementOrder.OrderEnum) + " " + M(Foot.Width) + " wide and " + M(Foot.Depth) + " deep"));
            Add(16, Asking, (string)null, 20, Spotted);
            Add(21, _bow + " to the best of these spots", () => Spot(b), 60, AtSpot);
            Add(62, "aim an engine at the gate", () => Engine("outer gate"), 87, Aims);
            Add(89, "storm by the gate in the game's own way", "{\"orders\":[{\"formation\":" + f + ",\"do\":\"storm\",\"side\":\"gate\"}]}", 119,
                () => Seen(Foot.IsAIControlled && (Way(Foot) == "AssaultWalls" || Way(Foot) == "UseSiegeMachines" || Way(Foot) == "WaitForLadders"), "it is under " + (Foot.IsAIControlled ? "the game's way \"" + Way(Foot) + "\"" : "another order") + " and went " + M(Moved())));
            Add(121, null, (string)null, 128, Back);
            _placedAs = "set down 10 m further back";
            _placedWell = () => Seen(Moved() > 4 && Moved() < 30, "it stands " + M(Moved()) + " from where the game had put it");
            double[] at = _field.FromMap(_was);
            return BattleAnswers.Read("{" + (placing ? "\"place\":[{\"formation\":" + f + ",\"at\":[" + BattleText.N(at[0] - 10) + "," + BattleText.N(at[1]) + "],\"face\":\"ahead\"}]," : "") + "\"orders\":[{\"formation\":" + f + ",\"do\":\"stop\"}]}");
        }

        private static string Q(string s) => Newtonsoft.Json.JsonConvert.ToString(s);
        private BattleThing Named(string name) => _castle.Things().FirstOrDefault(t => BattleText.Same(t.Name, name));
        private static string Way(Formation f) => (f.AI?.ActiveBehavior?.GetType().Name ?? "nothing").Replace("Behavior", "");
        private static float To(Formation f, BattleThing t) => f == null || t == null ? 999 : f.CurrentPosition.Distance(new Vec2((float)t.X, (float)t.Y));

        // ---------------------------------------------------------------- the passage

        private BattleThing _passage;

        /// <summary>A passage whose width is known: at the inner gate, else at the outer, else the one nearest to the gate.</summary>
        private BattleThing Passage()
        {
            List<BattleThing> l = _ground.Things.Where(t => t.Kind == "place" && t.PlugMen > 0 && t.Width > 0).ToList();
            BattleThing gate = Named("outer gate");
            BattleThing p = l.FirstOrDefault(t => t.Name.IndexOf("inner gate", StringComparison.OrdinalIgnoreCase) >= 0) ?? l.FirstOrDefault(t => t.Name.IndexOf("gate", StringComparison.OrdinalIgnoreCase) >= 0 && t.Name.StartsWith("passage", StringComparison.OrdinalIgnoreCase))
                ?? (gate == null ? l.FirstOrDefault() : l.OrderBy(t => (t.X - gate.X) * (t.X - gate.X) + (t.Y - gate.Y) * (t.Y - gate.Y)).FirstOrDefault());
            if (p == null) _leftOut = _named ? "no passage of this castle was found" : "the castle's places aren't found yet";
            return p;
        }

        // ---------------------------------------------------------------- spots in a castle

        /// <summary>
        /// The garrison's question: from which of the castle's named places can its archers see the ground that its infantry holds? 24 at most, the nearest first; the men stand along the
        /// place, on its own height. The agent itself looks over the whole ground, in the map's files; the trial has no battle room to do that.
        /// </summary>
        private void AskCastle()
        {
            if (Bow == null || Foot == null) { _trouble = (Bow == null ? _bow : _foot) + " is gone"; return; }
            Vec2 mid = Foot.CurrentPosition;
            _question = new SpotQuestion { For = _bow, See = { new SpotAim { Name = _foot } } };
            foreach (BattleThing t in _ground.Things.Where(t => (t.Kind == "place" || t.Kind == "post") && t.Name != _passage?.Name).OrderBy(t => mid.DistanceSquared(new Vec2((float)t.X, (float)t.Y))).Take(24))
            {
                double dx = mid.x - t.X, dy = mid.y - t.Y, l = Math.Max(1, Math.Sqrt(dx * dx + dy * dy)), wide = Math.Min(30, t.Width ?? 6), fx = dx / l, fy = dy / l;
                // a place that looks somewhere, such as a stretch of wall, has room along its own line: the men stand there and look to that side on which the target lies
                if (t.Facing != null && Math.Abs(t.Facing[0] * fx + t.Facing[1] * fy) > 0.3) { double to = t.Facing[0] * fx + t.Facing[1] * fy > 0 ? 1 : -1; fx = to * t.Facing[0]; fy = to * t.Facing[1]; }
                double rx = fy, ry = -fx;
                _question.Try.Add(new SpotTry { At = new[] { t.X, t.Y, t.Z }, Face = new[] { fx, fy }, Width = wide, Stands = new[] { -0.35, 0, 0.35 }.Select(s => new[] { t.X + rx * s * wide, t.Y + ry * s * wide, t.Z }).ToList() });
            }
            if (_question.Try.Count == 0) { _trouble = _named ? "this castle has no named place to look from" : "the castle's places aren't found yet"; return; }
            _check = new SpotCheck(_question, _spots, _spots.Eyes(_bow), _spots.NextName);
        }

        private string Spot(string b)
        {
            if (_best != null && Bow != null) return "{\"orders\":[{\"formation\":" + b + ",\"do\":\"go\",\"at\":\"" + Best + "\"}]}";
            _leftOut = _best == null ? "no spot was found" : _bow + " is gone";
            return null;
        }

        private KeyValuePair<bool, string> AtSpot()
        {
            if (Bow == null) return Seen(false, _bow + " is gone");
            float up = Bow.CachedMedianPosition.GetGroundZ() - (float)_best.At[2];
            return Seen(ToBest() < 10 && Math.Abs(up) < 2, "it stands " + M(ToBest()) + " from the spot, " + M(Math.Abs(up)) + (up < 0 ? " below" : " above") + " its height");
        }

        // ---------------------------------------------------------------- engines

        private string _engine;
        private int _shots;

        /// <summary>at: null for my nearest formation.</summary>
        private string Engine(string at)
        {
            BattleThing e = _castle.Things().FirstOrDefault(t => t.Kind == "engine" && t.Shots > 0 && !t.Name.StartsWith("their", StringComparison.OrdinalIgnoreCase) && (t.State == null || !t.State.StartsWith("destroyed", StringComparison.Ordinal) && !t.State.StartsWith("out of use", StringComparison.Ordinal)));
            if (e == null) { _leftOut = "the enemy has no engine that works"; return null; }
            if (at == null)
            {
                BattleMoment m = _field.Moment(false, true, null);
                at = m.Theirs.Where(f => f.Map != null).OrderBy(f => (f.Map[0] - e.X) * (f.Map[0] - e.X) + (f.Map[1] - e.Y) * (f.Map[1] - e.Y)).FirstOrDefault()?.Name;
                if (at == null) { _leftOut = "none of your formations is there to be aimed at"; return null; }
            }
            _engine = e.Name;
            _shots = e.Shots ?? 0;
            _ground.Things = _castle.Things();
            return "{\"engines\":[{\"engine\":" + Q(e.Name) + ",\"aim\":" + Q(at) + "}]}";
        }

        private KeyValuePair<bool, string> Aims()
        {
            BattleThing e = Named(_engine);
            string state = e?.State ?? "it chooses for itself", gave = _castle.TakeGaveUp(_engine);
            int fired = Math.Max(0, _shots - (e?.Shots ?? _shots));
            // only a shot shows that it does what it was told: without a crew it would keep its order just as well
            return Seen(state.StartsWith("aims at", StringComparison.Ordinal) && state.IndexOf('(') < 0 && fired > 0, _engine + ": " + state + (gave == null ? "" : ", it gave its order up (" + gave + ")") + (e?.Crew == null ? ", no crew at it" : ", worked by " + e.Crew)
                + "; " + (fired == 0 ? "no shot" : fired + (fired == 1 ? " shot" : " shots")) + " since the order, " + (e?.Shots ?? 0) + " left");
        }
    }
}
