using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BannerlordAgents.Common;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>
    /// The game's clocks, run ahead (0.7.3, Oct 17: the prediction of the marching speed of a
    /// force is based on the game's exact equations, so the AI has a good idea of where its own/enemies' armies will reach their
    /// waypoint, and the same goes for siege and battle timers so it can plan ahead). Game-free, worker thread, from
    /// the hourly copy only:
    /// - marching: each party's speed sum (GamePace) along the way the game planned for it, the ground under each stretch from
    ///   the walking map, the night as it comes;
    /// - sieges: the camp's preparations and engines at the rates the model in force builds them, the game's storm test rolled
    ///   about 3 times an hour (BesiegerCamp.StartingAssaultOnBesiegedSettlementIsLogical, MobilePartyAi), the four-day fall
    ///   of the bar, the place's food and the garrison's hunger;
    /// - battles: the game's rounds (one an hour in a storm, two in any other battle), its strikes per round and the chance
    ///   each knocks a man down, its rule for a lost round (morale -3) and a rout, with the expected numbers.
    /// The numbers and their sources are in docs/TOOLS.md ("The game's clocks").
    /// </summary>
    internal static class Forecast
    {
        // ---------- marching ----------

        /// <summary>The army's leader stands for a party marching in it.</summary>
        public static PartyRow Lead(Snapshot s, PartyRow r) => r != null && r.Attached && r.ArmyLeader != null && s.PartyById.TryGetValue(r.ArmyLeader, out PartyRow l) ? l : r;

        /// <summary>A people's march bonuses by ground kind and night (TAOM's feats as the game holds them), or null.</summary>
        public static float[] Feats(Snapshot s, string culture) => culture != null && s?.CultureSpeeds != null && s.CultureSpeeds.TryGetValue(culture, out float[] f) ? f : null;

        /// <summary>
        /// A party's march as the game reckons it: its speed sum's base and factors from the game's cache, its people's bonuses,
        /// its scout's perks, and what the named rules leave unexplained in its speed now (measured only while it marches in
        /// the open: in a holding or a battle the game's speed is not kept up). Null for a party with no speed copied.
        /// </summary>
        public static Pace PaceOf(Snapshot s, PartyRow r)
        {
            PartyRow lead = Lead(s, r);
            if (lead == null) return null;
            if (lead.SpeedBase <= 0)
                return lead.Speed > 0.05f ? new Pace { Base = lead.Speed, PerkValues = s?.PerkValues } : null;
            var p = new Pace
            {
                Base = lead.SpeedBase, Factors = lead.SpeedFactors, Perks = lead.ScoutPerks, FootShare = lead.FootShare,
                PerkValues = s?.PerkValues, Feats = Feats(s, lead.Culture)
            };
            if (Marching(lead) && lead.FinalSpeed > 0 && !lead.SpeedFresh)
            {
                float rest = GamePace.Residual(p, lead.FinalSpeed, lead.Terrain, s != null && s.Night, lead.Snowing);
                if (!float.IsNaN(rest) && Math.Abs(rest) <= 0.6f)
                {
                    p.Other = (float)Math.Round(rest, 3);
                    if (lead.Id != null) LastOther[lead.Id] = p.Other;
                }
            }
            // what was measured on its last march is carried on while it stands, since the part the rules do not name is constant for a party (0.21.0)
            else if (lead.Id != null && LastOther.TryGetValue(lead.Id, out float kept)) p.Other = kept;
            return p;
        }

        /// <summary>Each party's unexplained part of its speed as last measured on the march (0.21.0), carried on while it stands (a few hundred lords: a float each).</summary>
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, float> LastOther = new System.Collections.Concurrent.ConcurrentDictionary<string, float>(StringComparer.Ordinal);

        /// <summary>
        /// The hourly check of the marching rule: for every lord marching in the open, what the named rules leave unexplained in
        /// its speed now (GamePace.Residual), as samples for the session summary ("march:unexplained"), and how many lords it
        /// explains to within 0.02 of their own speed sum. On Oct 16's frames the typical lord carried about +0.19 the rules do
        /// not name (likely the scout's Uncanny Insight, which grows with scouting skill above 200), constant for each party, so
        /// it is measured and carried forward.
        /// </summary>
        public static void Calibrate(Snapshot s)
        {
            int marching = 0, explained = 0;
            foreach (PartyRow r in s.Parties)
            {
                if (r.Kind != "lord" || r.SpeedBase <= 0 || !Marching(r) || r.FinalSpeed <= 0) continue;
                var p = new Pace { Base = r.SpeedBase, Factors = r.SpeedFactors, Perks = r.ScoutPerks, FootShare = r.FootShare, PerkValues = s.PerkValues, Feats = Feats(s, r.Culture) };
                float rest = GamePace.Residual(p, r.FinalSpeed, r.Terrain, s.Night, r.Snowing);
                if (float.IsNaN(rest)) continue;
                marching++;
                if (Math.Abs(rest) <= 0.02f) explained++;
                Diag.Sample("march:unexplained", rest);
            }
            if (marching > 0) Diag.Count("march:lords checked", marching);
            if (explained > 0) Diag.Count("march:explained within 0.02", explained);
        }

        /// <summary>Walking on the map now: not in a holding, a battle or a siege camp.</summary>
        public static bool Marching(PartyRow r) => r != null && r.InSettlement == null && !r.InBattle && r.Besieging == null && !r.Attached;

        /// <summary>The way a party is walking: where it stands, the corners the game planned for it, and where it walks to.</summary>
        public static List<float[]> WayOf(PartyRow r)
        {
            var way = new List<float[]> { new[] { r.X, r.Y } };
            if (r.Route != null)
                for (int i = 0; i + 1 < r.Route.Length; i += 2) way.Add(new[] { r.Route[i], r.Route[i + 1] });
            float[] last = way[way.Count - 1];
            if ((r.Tx != 0 || r.Ty != 0) && Math.Abs(last[0] - r.Tx) + Math.Abs(last[1] - r.Ty) > 0.3f) way.Add(new[] { r.Tx, r.Ty });
            return way;
        }

        /// <summary>When a party gets where it is walking.</summary>
        internal sealed class Arrival
        {
            public double Hours, At, Length;
            public bool Reached;
            /// <summary>The holding it heads for, if one (else it walks to a point: a camp, a party it follows).</summary>
            public string To;
            /// <summary>Along the game's planned way (true), or by road at its pace (ToHolding, when the walk ends elsewhere).</summary>
            public bool Way = true;
        }

        /// <summary>
        /// When the party reaches where it is walking, along the game's own planned way at the game's own speed for each stretch's
        /// ground and hour. Null when it is not marching, has no destination, or no pace. A holding counts as reached at its gate
        /// (the game: within 0.05 for a town, 1 for a castle or village).
        /// </summary>
        public static Arrival ArrivalOf(Snapshot s, PartyRow r, double maxHours = 24 * 20)
        {
            PartyRow lead = Lead(s, r);
            if (!Marching(lead) || (lead.Tx == 0 && lead.Ty == 0)) return null;
            float dx = lead.Tx - lead.X, dy = lead.Ty - lead.Y;
            if (dx * dx + dy * dy < 0.5f) return null;
            Pace p = PaceOf(s, lead);
            if (p == null) return null;
            List<float[]> way = WayOf(lead);
            MapGround g = MapGround.For(s?.MapCrc);
            double hours = GamePace.March(way, g != null ? (Func<float, float, int>)g.TerrainAt : null, p, s?.Hours ?? 0, out double at, out bool reached, maxHours);
            if (double.IsNaN(hours)) return null;
            return new Arrival { Hours = hours, At = at, Reached = reached, Length = GamePace.Length(way), To = Views.Toward(lead) };
        }

        /// <summary>Does the party's walk end at the holding (its gate, or within 5 of it: the gate, a siege camp)?</summary>
        public static bool EndsAt(PartyRow lead, SettlementRow h)
        {
            if (lead == null || h == null || (lead.Tx == 0 && lead.Ty == 0)) return false;
            bool Near(float x, float y) => (lead.Tx - x) * (lead.Tx - x) + (lead.Ty - y) * (lead.Ty - y) <= 25f;
            return Near(h.X, h.Y) || ((h.Gx != 0 || h.Gy != 0) && Near(h.Gx, h.Gy));
        }

        /// <summary>
        /// When a party gets to a holding (0.7.4 after Hollin Gate, where two lords walking to a waypoint 8.6 ahead were counted
        /// as there in 3 hours, 96.5 away by road): along the game's planned way when that way ends at the holding; else, a
        /// party walking elsewhere first or standing still, by road (the game's table, else as the crow flies) at its pace over
        /// a day. Way says which. Null with no pace.
        /// </summary>
        public static Arrival ToHolding(Snapshot s, PartyRow r, SettlementRow h, double maxHours = 24 * 20)
        {
            PartyRow lead = Lead(s, r);
            if (lead == null || h == null) return null;
            if (lead.InSettlement == h.Id) return new Arrival { Hours = 0, At = s.Hours, Reached = true, To = h.Id, Way = true };
            if (Marching(lead) && EndsAt(lead, h))
            {
                Arrival a = ArrivalOf(s, r, maxHours);
                if (a != null) { a.Way = true; a.To = h.Id; return a; }
            }
            // 0.21.0, the march clock: its exact pace stretch by stretch for the ground and the hour along the straight line to the gate, stretched to the game's road
            // length where its table knows the way (until the copy of the game's way-finder, docs/PLAN-ways.md); it was the road at its pace over a day on open ground
            Pace p = PaceOf(s, lead);
            if (p == null || p.Base <= 0) return null;
            var sp = new ClockParty { Id = lead.Id, X = lead.X, Y = lead.Y, SeenHours = s.Hours, InView = true, Pace = p };
            bool gate = h.Gx != 0 || h.Gy != 0;
            MapGround g = MapGround.For(s.MapCrc);
            List<float[]> way = Ways.Between(sp.X, sp.Y, gate ? h.Gx : h.X, gate ? h.Gy : h.Y, out bool real);
            MarchTime m = MarchClock.Reach(sp, way, g != null ? (Func<float, float, int>)g.TerrainAt : null, s.Hours, maxHours);
            if (!real) m = MarchClock.ByRoad(sp, m, Roads.To(s, lead, h), s.Hours);
            if (double.IsNaN(m.Hours)) return null;
            return new Arrival { Hours = m.Hours, At = m.At, Reached = m.Reached, Length = m.Length, To = h.Id, Way = false };
        }

        /// <summary>
        /// A party in view to a point by the march clock (0.21.0): its exact pace stretch by stretch for the ground and the hour along the straight line (until the
        /// copy of the game's way-finder, docs/PLAN-ways.md). For the report's own reckonings, which have no World: the rules use World.MarchTo.
        /// </summary>
        public static MarchTime InViewTo(Snapshot s, PartyRow r, float x, float y, double maxHours = 24 * 30)
        {
            PartyRow lead = Lead(s, r);
            Pace p = lead != null ? PaceOf(s, lead) : null;
            if (p == null || p.Base <= 0) return new MarchTime();
            var cp = new ClockParty { Id = lead.Id, X = lead.X, Y = lead.Y, SeenHours = s.Hours, InView = true, Pace = p };
            MapGround g = MapGround.For(s.MapCrc);
            return MarchClock.Reach(cp, Ways.Between(cp.X, cp.Y, x, y, out _), g != null ? (Func<float, float, int>)g.TerrainAt : null, s.Hours, maxHours);
        }

        /// <summary>
        /// A party seen earlier to a holding by the march clock (0.21.0): from where it was seen, its pace then +10% (no slower than speed 2.8 after a day), the
        /// clock running since; stretched to the game's road length where its table knows the way. Basis Forgotten after three days.
        /// </summary>
        public static MarchTime SeenEarlierTo(Snapshot s, ViewParty p, SettlementRow h)
        {
            var cp = Tools.World.SeenOf(p);
            bool gate = h.Gx != 0 || h.Gy != 0;
            MapGround g = MapGround.For(s.MapCrc);
            MarchTime m = MarchClock.Reach(cp, Ways.Between(cp.X, cp.Y, gate ? h.Gx : h.X, gate ? h.Gy : h.Y, out bool real), g != null ? (Func<float, float, int>)g.TerrainAt : null, s.Hours);
            return real ? m : MarchClock.ByRoad(cp, m, Roads.To(s, p.X, p.Y, p.Entrance, null, h), s.Hours);
        }

        /// <summary>"there in about 14 hours (Summer 19, 14:00), 38 to go on its way", or "more than 20 days away".</summary>
        public static string ArrivalText(Arrival a)
        {
            if (a == null) return null;
            if (!a.Reached) return "more than " + Math.Round(a.Hours / 24) + " days away at its pace";
            string left = a.Length > 0.5 ? ", " + Text.D((float)a.Length) + (a.Way ? " to go on its way" : " to go by road") : "";
            return "there in about " + HoursText(a.Hours) + " (" + Text.When(a.At) + ")" + (a.Way ? "" : " by road at its pace") + left;
        }

        public static string HoursText(double h) => h < 1.5 ? "an hour" : h < 72 ? Math.Round(h) + " hours" : Math.Round(h / 24, 1).ToString("0.#", Text.Inv) + " days";

        /// <summary>Map units an hour over a day on open ground, night counted: for a march known only by its length (the road table).</summary>
        public static float DayPerHour(Snapshot s, PartyRow r)
        {
            Pace p = PaceOf(s, r);
            return p != null ? GamePace.DayAverage(p) : 0f;
        }

        // ---------- sieges ----------

        public const double RollsPerHour = 3.08;   // the camp leader's AI checks every 0.30 to 0.35 hours (MobilePartyAi, AiCheckInterval 0.25)
        private const double SiegeHorizon = 24 * 10, Step = 0.1;

        /// <summary>The engines each siege strategy builds, in the order the game builds them (DefaultSiegeStrategyActionModel).</summary>
        public static readonly Dictionary<string, string[]> BuildOrder = new Dictionary<string, string[]>
        {
            ["siege_strategy_prepare_assault"] = new[] { "ram", "siege_tower_level1", "siege_tower_level1", "ballista", "ballista", "onager", "onager" },
            ["siege_strategy_breach_walls"] = new[] { "ram", "siege_tower_level1", "onager", "onager", "onager", "onager" },
            ["siege_strategy_wear_out_defenders"] = new[] { "ram", "siege_tower_level1", "trebuchet", "trebuchet", "trebuchet", "trebuchet" }
        };

        internal sealed class SiegeClock
        {
            public double Now, PrepDoneAt = double.NaN, FirstChanceAt = double.NaN, MedianAt = double.NaN, FoodOutAt = double.NaN, GarrisonGoneAt = double.NaN, CohesionOutAt = double.NaN;
            public double Within24, Within48, Within72, Within240;
            public double RatioNow;
            public List<KeyValuePair<string, double>> Engines = new List<KeyValuePair<string, double>>();
            public bool NeverByStrength;
            /// <summary>The agent's storm rule the clock followed (null: the game's own commander), and the hour it would storm by that rule (NaN: not within 10 days).</summary>
            public StormRule Rule;
            public double RuleStormAt = double.NaN;
            /// <summary>The same rule while something holds the storm (Dec 30), the game's own commander's too; null while nothing does. RuleStormAt is then the hour the rule itself would be met.</summary>
            public StormRule Held;
            /// <summary>
            /// The engines and walls run ahead (0.20.0, SiegeRun): how the camp chooses its engines ("drill", "rams", "game", "player", "off"); against the player
            /// in person; when its massed trebuchets roll out, when the defenders' engines are first all silenced, when both wall stretches are down (and the
            /// walls' worth then), when four fire onagers stand.
            /// </summary>
            public string Mode;
            public bool FireCase;
            public double RolledOutAt = double.NaN, SilencedAt = double.NaN, WallsDownAt = double.NaN, SwapDoneAt = double.NaN;
            public double AdvDown = double.NaN;
        }

        public static bool CountsAsBuilt(string type) => type == "ram" || type == "improved_ram" || type == "siege_tower_level1" || type == "ballista" || type == "onager" || type == "trebuchet"
                                                    || type == "fire_ballista" || type == "fire_onager" || type == "fire_trebuchet";

        /// <summary>The walls' worth by the game's formula (GetSettlementAdvantage) for these built engines, before perks.</summary>
        public static double Advantage(int wallLevel, bool wallsDown, IEnumerable<string> built)
        {
            bool ram = false, improved = false;
            int towers = 0, ranged = 0, fire = 0;
            foreach (string t in built)
            {
                if (t == "ram" || t == "improved_ram") { ram = true; if (t == "improved_ram") improved = true; }
                else if (t == "siege_tower_level1") towers++;
                else if (t == "trebuchet" || t == "onager" || t == "ballista") ranged++;
                else if (t == "fire_onager" || t == "fire_ballista") fire++;
            }
            double walls = (4.0 + (Math.Max(1, wallLevel) - 1)) * (wallsDown ? 0.25 : 1.0);
            double engines = 1.0 + (ram || towers > 0 ? 0.25 : 0) + (improved ? 0.24 : ram ? 0.16 : 0) + (towers > 1 ? 0.24 : towers == 1 ? 0.16 : 0) + ranged * 0.08 + fire * 0.12;
            return (1.0 + walls) / engines;
        }

        /// <summary>
        /// (0.20.0: run by SiegeRun, with both sides' throwing engines and the wall stretches run ahead too, and the camp's engines chosen by the
        /// siege drill or the game's own strategy, whichever the game's hook applies.)
        /// The siege's clock, run ahead from this hour: the camp builds its preparations, then its strategy's engines one at a
        /// time at the rates the model in force gives; once ready, the camp's leader rolls the game's storm test about 3 times
        /// an hour (the chance grows with the besiegers' edge over the defenders times the walls' worth to a power that starts
        /// falling after 96 hours, and is near nothing while an engine is half built); the garrison's healthy men fall by a tenth
        /// of its men each day once the food is gone (militia do not eat; nobody surrenders). The besiegers' strength is held
        /// as it is now, and no relief is counted.
        /// </summary>
        public static SiegeClock Siege(SiegeRow g, double now, StormRule rule = null) => SiegeRun.Run(g, now, rule);

        /// <summary>The siege's clock in words, for the report: the camp's building, when a storm could come (by the agent's own rule when it set one), a storm begun now, the food.</summary>
        public static string SiegeText(Snapshot s, SiegeRow g, SiegeClock c, bool ours, string stormNow = null, bool known = true)
        {
            var sb = new StringBuilder();
            sb.Append(g.Prep >= 1 ? "preparations done" : double.IsNaN(c.PrepDoneAt) ? "preparations not done within 10 days" : "preparations done in about " + HoursText(c.PrepDoneAt - c.Now) + " (" + Text.When(c.PrepDoneAt) + ")");
            var built = g.Engines.Where(e => e.Progress >= 1f).GroupBy(e => EngineName(e.Type)).Select(x => x.Count() + " " + x.Key + (x.Count() > 1 ? "s" : "")).ToList();
            if (built.Count > 0) sb.Append("; built: " + string.Join(", ", built));
            if (c.Engines.Count > 0) sb.Append("; next: " + string.Join(", ", c.Engines.Take(3).Select(e => EngineName(e.Key) + " in about " + HoursText(e.Value - c.Now))));
            sb.Append(". ");
            if (!known)
            {
                // only the camp is in sight: the walls' defenders, the food and so the storm's timing are not (0.11.3)
                sb.Append("The besiegers' strength is " + Text.N((int)Math.Round(g.Attackers)) + "; who defends the walls, and their food, cannot be seen from here, so neither can when a storm comes.");
                if (!double.IsNaN(c.CohesionOutAt)) sb.Append(" The besieging army holds together about " + HoursText(c.CohesionOutAt - c.Now) + " more.");
                return sb.ToString();
            }
            sb.Append(WallsText(g, c)).Append(' ');
            // ontology:begin storm-held
            if (c.Held != null) sb.Append(HeldText(c));
            // ontology:end storm-held
            else if (c.Rule != null)
                sb.Append("Your storm rule: " + c.Rule.Words() + "; by it the camp storms " + (double.IsNaN(c.RuleStormAt) ? "not within 10 days" : c.RuleStormAt <= c.Now + 0.2 ? "now" : "about " + Text.When(c.RuleStormAt)));
            else if (c.Within240 <= 0)
                sb.Append(c.NeverByStrength ? "At this strength the besiegers would not storm within 10 days" : "No storm is likely within 10 days");
            else
            {
                sb.Append("A storm could come from " + (c.FirstChanceAt <= c.Now + 0.2 ? "now" : "about " + Text.When(c.FirstChanceAt)) + "; chance it comes within a day " + Pct(c.Within24)
                          + ", two days " + Pct(c.Within48) + ", three " + Pct(c.Within72));
                if (!double.IsNaN(c.MedianAt)) sb.Append("; by " + Text.When(c.MedianAt) + " more likely than not");
            }
            sb.Append(" (besiegers " + Text.N((int)Math.Round(g.Attackers)) + " against defenders " + Text.N((int)Math.Round(g.Defenders)) + " times the walls' worth " + g.Advantage.ToString("0.0", Text.Inv) + "). ");
            if (stormNow != null) sb.Append(stormNow).Append(' ');
            if (!double.IsNaN(c.FoodOutAt))
                sb.Append(c.FoodOutAt <= c.Now + 0.5 ? "The place has no food: a tenth of its garrison falls wounded each day"
                          : "Food lasts about " + HoursText(c.FoodOutAt - c.Now) + " (" + Text.When(c.FoodOutAt) + ")"
                            // 0.24.4: the lords inside feed the place once its store is gone (the siege food rule), so their food is in that count
                            + (g.LordsFood > 0 && Settings.SiegeFood ? ", counting the " + Text.N((int)g.LordsFood) + " food the lords inside carry, which feeds the place once its store is gone" : "")
                            + ", then a tenth of the garrison falls wounded each day");
            else sb.Append("Food holds");
            if (!double.IsNaN(c.CohesionOutAt)) sb.Append("; the besieging army holds together about " + HoursText(c.CohesionOutAt - c.Now) + " more");
            return sb.Append('.').ToString();
        }

        // ontology:begin storm-held
        /// <summary>
        /// A storm that is held (Dec 30, my own game at Nanduhirion: the guard held it for days while this line said "by it the camp storms now", and my lieutenant told me so): that it is
        /// held, by what and why, what would end it, and when the order's own rule would be met if it has one, but no hour for the storm. One sentence, since the war room's answers on a battle there
        /// repeat it as one, up to the bracket with the besiegers' strength (RouteTool.SiegeClockOf).
        /// </summary>
        private static string HeldText(SiegeClock c)
        {
            StormRule r = c.Held;
            string At(double hour) => hour <= c.Now + 0.2 ? "already" : "about " + Text.When(hour);
            // with storm 0 there is no rule of the order's own that could be met, and the game's commander is held like any other
            string met = c.Rule == null ? "" : double.IsNaN(c.RuleStormAt) ? "; the rule itself isn't met within 10 days" : "; the rule itself is met " + At(c.RuleStormAt);
            return "Your storm rule: " + r.Words() + "; but " + HoldText(r) + met;
        }

        /// <summary>By what a storm is held, why, and what would end it.</summary>
        internal static string HoldText(StormRule r)
            => "the storm is held now by " + (r.HoldBy ?? "the storm guard") + ", and none begins while it is: " + (r.HoldWhy ?? "a relief could turn it") + (r.HoldEnds != null ? "; " + r.HoldEnds : "");
        // ontology:end storm-held

        /// <summary>
        /// A storm begun now, run ahead by the game's battle rules (GameBattle: one round an hour, the attackers' blows growing only
        /// with the defenders' number, the walls' worth now), with the lords seen marching to it joining as they arrive: who
        /// would win, how, in how long, and with how many left. The besiegers' or the defenders' morale, when the realm cannot
        /// see it, is run low, middling and high.
        /// </summary>
        public static string StormNow(Snapshot s, SiegeRow g, bool attackersOurs, IList<Tuple<bool, int, double>> joiners, double advantage = double.NaN, string opening = "A storm begun now", string realm = null)
        {
            if (g == null || g.AttackerMen <= 0) return null;
            float adv = double.IsNaN(advantage) ? g.Advantage : (float)advantage;
            bool town = s.SettlementById.TryGetValue(g.Settlement, out SettlementRow h) && h.Kind == "town";
            // 0.24.7: an enemy camp's leader the realm cannot see gets the median edge of the realm's own lords (UnseenEdge), not none
            float tactics = attackersOurs && g.Besieger != null && s.PartyById.TryGetValue(g.Besieger, out PartyRow lead) ? lead.Tactics * 0.001f
                          : !attackersOurs && h != null ? UnseenEdge(s, h.Faction) - 1f : 0f;
            var att = new BattleSide { Men = g.AttackerMen, Power = g.Attackers / Math.Max(1, g.AttackerMen), Advantage = 0.9f + tactics, Morale = g.AttackerMorale, Spread = g.AttackerSpread, Forces = Seen(s, realm, g.AttackerForces) };
            var def = new BattleSide { Men = g.DefenderMen, Power = g.DefenderMen > 0 ? g.Defenders / g.DefenderMen : 1f, Advantage = 1f, Morale = 50, Walls = true, LedByPlace = true, Spread = g.DefenderSpread,
                                       Forces = Seen(s, realm, g.DefenderForces) };
            var js = (joiners ?? new List<Tuple<bool, int, double>>()).Select(j => new BattleJoiner { Attackers = j.Item1, Men = j.Item2, At = Math.Max(0, j.Item3 - s.Hours) }).ToList();
            if (g.DefenderMen <= 0) return opening + " would take it at once: nobody holds the walls.";
            // module 0.27.0 (Nov 30): the other side's joiners the worse of two ways (each as he arrives, or all together once the last is there)
            BattleOutcome[] runs = GameBattle.ByUnseenMorale("siege", town, adv, att, def, !attackersOurs, js, double.NaN, attackersOurs ? Massing.Defenders : Massing.Attackers);
            BattleOutcome o = runs[1];
            string coming = js.Count == 0 ? "" : ", counting the " + js.Count + (js.Count == 1 ? " lord" : " lords") + " seen marching to it (" + Text.N((int)js.Sum(j => j.Men)) + " men)"
                            + (o.Massed ? " holding back and joining together about " + Math.Max(1, Math.Round(o.MassAt)) + " hours in, the worse for " + (attackersOurs ? "the besiegers" : "the defenders") + " than one by one" : " as they arrive");
            // 0.24.3: a relief that joins the defenders turns the storm into a battle outside the walls
            if (!double.IsNaN(o.OutsideAt)) coming += "; the first relief to join the defenders, about " + Math.Max(1, Math.Round(o.OutsideAt)) + " hours in, turns the storm into a battle outside the walls (the walls no longer count, the garrison's too; two rounds an hour)";
            if (o.Winner == null) return opening + " would not end within " + GameBattle.HorizonWords(o.Horizon) + coming + ".";
            string how = o.Winner == "attackers"
                ? "the besiegers would take it with about " + Text.N(o.AttackersLeft) + " of their " + Text.N(g.AttackerMen) + " men left"
                : "the defenders would hold: the besiegers " + (o.How == "rout" ? "break" : "fall") + ", " + Text.N(o.DefendersLeft) + " defenders still standing";
            return opening + " would last " + GameBattle.HoursRange(runs) + ": " + how + coming + " (the attackers losing about " + Math.Round(o.AttackerLossPerHour)
                   + " men an hour at first, the defenders about " + Math.Round(o.DefenderLossPerHour) + ").";
        }

        /// <summary>
        /// The walls and both sides' throwing engines now, and how the camp's engines are chosen and what they should do, run ahead (0.20.0): for a
        /// siege the realm can see into.
        /// </summary>
        public static string WallsText(SiegeRow g, SiegeClock c)
        {
            var sb = new StringBuilder();
            List<float> w = g.WallSections ?? new List<float>();
            bool down = g.WallsDown || (w.Count > 0 && w.All(x => x <= 1e-4f));
            string level = "walls level " + Math.Max(1, g.WallLevel);
            if (down) sb.Append("The walls (" + level + ") are down, both stretches: they now count a quarter in a storm");
            else if (w.Count == 0 || w.All(x => x >= 0.999f)) sb.Append("The walls (" + level + "): both stretches whole");
            else sb.Append("The walls (" + level + "): one stretch " + Stretch(w[0]) + ", the other " + (w.Count > 1 ? Stretch(w[1]) : "?") + " (both must be down before they count less in a storm)");
            string mine = EngineList(g.Engines, true), theirs = EngineList(g.DefEngines, true);
            sb.Append("; the besiegers' throwing engines: " + (mine.Length > 0 ? mine : "none") + "; the defenders': " + (theirs.Length > 0 ? theirs : "none") + ". ");
            string WhenOr(double at, string never) => double.IsNaN(at) ? never : at <= c.Now + 0.2 ? "now" : "about " + Text.When(at);
            string wallsDown = down ? "" : double.IsNaN(c.WallsDownAt) ? "the walls not down within 10 days" : "the walls down " + WhenOr(c.WallsDownAt, "") + (double.IsNaN(c.AdvDown) ? "" : " (the walls' worth then " + c.AdvDown.ToString("0.0", Text.Inv) + ")");
            switch (c.Mode)
            {
                case "drill":
                {
                    int massed = g.Engines.Count(e => e.Reserve && e.Type == SiegeDrill.Trebuchet && e.Progress >= 1f);
                    if (!g.RolledOut && (double.IsNaN(c.RolledOutAt) || c.RolledOutAt > c.Now + 0.2))
                        sb.Append("The siege drill: trebuchets held in reserve until " + g.DrillTrebuchets + " are ready (" + massed + " now)" + (c.FireCase ? ", and four fire onagers" : "") + "; they roll out together " + WhenOr(c.RolledOutAt, "not within 10 days at this pace") + (c.FireCase ? "" : "; then both towers and the ram"));
                    else sb.Append("The siege drill: the trebuchets are out, a new one built for each that falls" + (c.FireCase ? "" : ", then both towers and the ram"));
                    if (!double.IsNaN(c.SilencedAt) && c.SilencedAt > c.Now + 0.2) sb.Append("; the defenders' engines all silenced about " + Text.When(c.SilencedAt));
                    if (wallsDown.Length > 0) sb.Append("; " + wallsDown);
                    if (c.FireCase) sb.Append("; against the player in person, once his engines are silenced the trebuchets give way one by one to fire onagers, four in place " + WhenOr(c.SwapDoneAt, "not within 10 days") + ", and then come both towers and the ram");
                    sb.Append('.');
                    break;
                }
                case "rams": sb.Append("The camp builds only its towers and ram: with no throwing engine the walls stay up."); break;
                case "player": sb.Append("The player leads this camp and chooses its engines" + (wallsDown.Length > 0 ? "; at their present fire, if he builds no more, " + wallsDown : "") + "."); break;
                case "off": sb.Append("The game's own strategy chooses the camp's engines (the drill is off)" + (wallsDown.Length > 0 ? "; " + wallsDown : "") + "."); break;
                default: sb.Append("The camp builds by the game's own strategy" + (wallsDown.Length > 0 ? "; " + wallsDown : "") + "."); break;
            }
            return sb.ToString();
        }

        private static string Stretch(float share) => share <= 1e-4f ? "down" : Math.Round(share * 100) + "% standing";

        /// <summary>A side's throwing engines in words: in place and working, coming back from the reserve, being built, in reserve.</summary>
        public static string EngineList(List<EngineRow> rows, bool rangedOnly)
        {
            if (rows == null) return "";
            var parts = new List<string>();
            IEnumerable<EngineRow> list = rows.Where(e => e?.Type != null && (!rangedOnly || SiegeDrill.IsRanged(e.Type))).ToList();
            string Count(IEnumerable<EngineRow> xs, string where)
            {
                var named = xs.GroupBy(e => EngineName(e.Type, true)).Select(x => x.Count() + " " + x.Key + (x.Count() > 1 ? "s" : "")).ToList();
                return named.Count == 0 ? null : string.Join(", ", named) + " " + where;
            }
            string inPlace = Count(list.Where(e => !e.Reserve && e.Progress >= 1f && e.Redeploy >= 1f), "in place");
            string back = Count(list.Where(e => !e.Reserve && e.Progress >= 1f && e.Redeploy < 1f), "coming out of reserve");
            string building = Count(list.Where(e => !e.Reserve && e.Progress < 1f), "being built");
            string reserve = Count(list.Where(e => e.Reserve && e.Progress >= 1f), "in reserve");
            foreach (string x in new[] { inPlace, back, building, reserve }) if (x != null) parts.Add(x);
            return string.Join("; ", parts);
        }

        private static string Pct(double p) => p >= 0.995 ? "almost certain" : p < 0.005 ? "almost none" : Math.Round(p * 100) + "%";

        /// <summary>An engine's name; with fire, the fire kinds by their own names (fire onager, fire catapult, fire ballista).</summary>
        public static string EngineName(string type, bool fire)
        {
            if (fire && type != null && type.StartsWith("fire_", StringComparison.Ordinal)) return "fire " + EngineName(type.Substring(5));
            return EngineName(type);
        }

        public static string EngineName(string type)
        {
            switch (type)
            {
                case "ram": case "improved_ram": return "ram";
                case "siege_tower_level1": case "siege_tower_level2": return "siege tower";
                case "ballista": case "fire_ballista": return "ballista";
                case "onager": case "fire_onager": return "onager";
                case "trebuchet": case "fire_trebuchet": return "trebuchet";
                case "catapult": case "fire_catapult": return "catapult";
                default: return type ?? "engine";
            }
        }

        // ---------- battles ----------

        internal sealed class BattleClock
        {
            public double Now, EndsAt = double.NaN;
            /// <summary>"attackers" or "defenders": the side left standing; how: "all down" or "rout".</summary>
            public string Winner, How;
            public double AttackerLossPerHour, DefenderLossPerHour;
            public int AttackersLeft, DefendersLeft;
            public bool Storm;
            /// <summary>Run ahead at the rates measured in the battle so far (Measured), over this many hours of it.</summary>
            public bool Measured;
            public double MeasuredHours;
            /// <summary>How hard each side's blows landed against the rules' expectation over the hours measured (1: as expected; module 0.24.7).</summary>
            public double HitAttackers = 1, HitDefenders = 1;
            /// <summary>Module 0.27.0: the hours looked ahead (EndsAt NaN: not within them); Massed, the other side's joiners holding back and joining together at MassAt (from now) was the worse way.</summary>
            public double Horizon = 24 * 5, MassAt = double.NaN;
            public bool Massed;
        }

        /// <summary>One hour of a battle under way, kept for the measure (module 0.24.7).</summary>
        private sealed class BattleMark
        {
            public double Hours;
            public string Kind;
            public BattleSideRow A, D;
        }

        private static readonly Dictionary<string, List<BattleMark>> Marks = new Dictionary<string, List<BattleMark>>();
        private static readonly object MarksGate = new object();

        /// <summary>How far back the measure of a battle under way looks, hour by hour (module 0.24.7; it was the whole battle from its start).</summary>
        public const double MeasureHours = 12;

        /// <summary>Forgets every battle's kept hours (module 0.27.0: at each load, on the game's thread; a mark is no longer cleared by an older hour asked).</summary>
        public static void ResetMarks()
        {
            lock (MarksGate) Marks.Clear();
        }

        private static BattleSideRow CopySide(BattleSideRow r) => new BattleSideRow
        {
            Leader = r.Leader, Faction = r.Faction, SettlementLed = r.SettlementLed, Healthy = r.Healthy, Wounded = r.Wounded, Casualties = r.Casualties,
            StartHealthy = r.StartHealthy, Power = r.Power, Advantage = r.Advantage, Morale = r.Morale, Spread = r.Spread, Forces = r.Forces
        };

        /// <summary>A share of a side's men that, joining it within an hour, leaves that hour out of the measure (KNOWN-FAULTS 11); fewer, and the hour's error is small.</summary>
        public const double JoinedShare = 0.05;

        /// <summary>
        /// Did men join a side between two kept hours (Dec 7, KNOWN-FAULTS 11)? Its men standing at the second hour and those fallen in between, against those standing at the
        /// first: more by over JoinedShare of them (at least 10 men). At Stranding a relief took the defenders from 958 to 12,434 in an hour; the game's own count of the side's
        /// men at the battle's start rises with every joiner too (905, 1,668, 13,323).
        /// </summary>
        internal static bool Joined(BattleSideRow s0, BattleSideRow s1)
        {
            if (s0 == null || s1 == null) return false;
            double rise = s1.Healthy + Math.Max(0, s1.Casualties - s0.Casualties) - s0.Healthy;
            return rise > Math.Max(10, JoinedShare * s0.Healthy);
        }

        /// <summary>
        /// Keeps this hour of the battle (once an hour) and returns its marks of the MeasureHours up to now. Module 0.27.0 (Nov 30, run 20261129-1125-C2 at Caras
        /// Laerolin): an hour asked that is older than the newest mark (the report's hour, up to 10 hours behind the live map's) no longer clears the battle's marks,
        /// which had sent the measure back to the battle's start: a storm of 150 hours measured by the rules of the battle outside the walls it had just become read
        /// "your blows landed 25%"; it is answered from the marks up to that hour. A load starts them again (ResetMarks).
        /// </summary>
        private static List<BattleMark> MarkHour(BattleRow b, double now)
        {
            lock (MarksGate)
            {
                string key = b.Key ?? (b.Attackers.Leader ?? b.Settlement ?? "?") + "@" + b.StartHours.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                if (!Marks.TryGetValue(key, out List<BattleMark> list)) Marks[key] = list = new List<BattleMark>();
                double newest = list.Count > 0 ? list[list.Count - 1].Hours : double.NegativeInfinity;
                // Dec 7 (KNOWN-FAULTS 11): every hourly copy is kept, the next hour's at least half an hour on (it was 0.99, and the copies come 0.95 to 1.05 hours apart: at
                // Stranding every other hour went unkept, so the hour a relief joined took the hour after it out of the measure too)
                if (now - newest >= 0.5) list.Add(new BattleMark { Hours = now, Kind = b.Kind, A = CopySide(b.Attackers), D = CopySide(b.Defenders) });
                newest = Math.Max(newest, now);
                list.RemoveAll(m => newest - m.Hours > 2 * MeasureHours + 0.5);
                foreach (string k in Marks.Where(kv => kv.Value.Count == 0 || now - kv.Value[kv.Value.Count - 1].Hours > 48).Select(kv => kv.Key).ToList())
                    if (k != key) Marks.Remove(k);
                return list.Where(m => m.Hours <= now + 0.01 && now - m.Hours <= MeasureHours + 0.5).ToList();
            }
        }

        /// <summary>
        /// The hours of the whole rounds the game fought in a battle between two of its hours (Dec 7, KNOWN-FAULTS 13): it fights a round every half hour of map time
        /// from the battle's start, every hour in a storm (MapEvent: the first round 30 or 60 minutes after it begins, DefaultCombatSimulationModel.GetSimulationTickInterval),
        /// so the rounds between two hours are those whose time falls after the first and by the second. The measure ran the rules over the hours between two hourly
        /// copies as they stood, and the copies come 0.97 to 1.04 hours apart: an hour of 1.02 counted three rounds where the game had fought two, so the rules' expected
        /// losses came out about a fifth too high, the measured blows a fifth too weak, and every battle under way was forecast to last longer than it did (doctrine run
        /// 20261205-2232-C2: fights with no one joining ended at a median 0.63 of the measured forecast).
        /// </summary>
        internal static double RoundsBetween(double start, double from, double to, string kind)
        {
            double per = kind == "siege" ? 1 : 2;
            double n = Math.Floor((to - start) * per + 1e-6) - Math.Floor((from - start) * per + 1e-6);
            return n > 0 ? n / per : 0;
        }

        /// <summary>
        /// How much sooner than a full round from now the game fights its next round of a battle under way (Dec 7, KNOWN-FAULTS 13): its rounds fall every half hour (a
        /// storm's every hour) from the battle's start, so the next is due part of a round from now, while a run ahead starts its first a full round later; a battle run
        /// ahead from an hour copied mid-round ended that much later than the game's. 0 for no battle.
        /// </summary>
        internal static double NextRoundLag(BattleRow b, double now)
        {
            if (b == null || double.IsNaN(b.StartHours) || now < b.StartHours) return 0;
            double per = b.Kind == "siege" ? 1 : 2, x = (now - b.StartHours) * per;
            return (x - Math.Floor(x + 1e-6)) / per;
        }

        /// <summary>
        /// The morale a realm takes for a battle side whose morale it cannot see (Dec 7, KNOWN-FAULTS 13), by its parties' kinds, weighted by their men: a lord's party at
        /// the headline (GameBattle.UnseenMorale[1], 100: lords' parties start their battles at 100 in the records), a band of bandits at 43, any other party with no lord
        /// (a caravan, villagers) at 50; a side led by a holding, or with no parties known, at the headline. The frames of doctrine run 20261205-2232-C2's field battles:
        /// lords' parties at 100 (quartiles 100 to 100), bandits at a median 42.6 (39.8 to 46.0), caravans and villagers at 49. Taking bandits at 100 made the rules' blows
        /// on them land a quarter softer than the game's and put off their rout by 19 lost rounds.
        /// </summary>
        internal static float UnseenMoraleOf(BattleSideRow r)
        {
            float head = GameBattle.UnseenMorale[1];
            if (r == null || r.SettlementLed || r.Forces == null || r.Forces.Count == 0) return head;
            double men = 0, sum = 0;
            foreach (ForceRow f in r.Forces)
            {
                float[] t = f?.T;
                if (t == null || t.Length <= ForceTraits.Bandit) continue;
                double n = Math.Max(0, t[ForceTraits.Men]);
                sum += n * (t[ForceTraits.Bandit] > 0 ? BanditMorale : t[ForceTraits.Led] > 0 ? head : UnledMorale);
                men += n;
            }
            return men > 0 ? (float)(sum / men) : head;
        }

        /// <summary>The morale taken for a band of bandits, and for any other party with no lord, whose morale the realm cannot see (UnseenMoraleOf).</summary>
        public const float BanditMorale = 43f, UnledMorale = 50f;

        /// <summary>
        /// A battle under way run ahead at the rates measured in it (0.7.4, after Hollin Gate: by the rules' expectation the
        /// orcs would lose 16 men an hour and break in 3.4 days; over the first 22 hours they lost about 7 an hour, kept their
        /// morale and wore the defenders from 197 down to 65). Each side's blows are scaled by what it actually knocked down against what
        /// the rules expected (0.2 to 5 times); the rest is run ahead with those blows. The other side's morale, which the realm cannot see,
        /// is taken at full (GameBattle.UnseenMorale's headline) in both, so the measure carries it. Null before two rounds or with too few men fallen to measure.
        /// Since module 0.24.7 (Nov 25) the measure is hour by hour over the last MeasureHours: each kept hour run by the rules from that hour's own men,
        /// power, advantage, morale and kind for the hour to the next, against the men who fell in it. Before, the battle was run from its start with the
        /// men it started with and today's kind, so lords who joined later and a storm turned into a battle outside the walls threw the measure off
        /// (run 20261125-1457-C2's battle at Lasgalor, 863 men growing to 15,900 over a day: its factors swung from 0.49 to 2.27). Until two hours are kept,
        /// the old measure from the start.
        /// </summary>
        public static BattleClock Measured(BattleRow b, double now, bool? ownAttackers, IEnumerable<Tuple<bool, int, double>> joiners = null, double horizon = double.NaN,
                                           Func<IEnumerable<ForceRow>, List<float[]>> seer = null)
        {
            if (b?.Attackers == null || b.Defenders == null) return null;
            List<BattleMark> marks = MarkHour(b, now);
            double ran = now - b.StartHours;
            int perHour = b.Kind == "siege" ? 1 : 2;
            if (ran * perHour < 2 || b.Attackers.StartHealthy <= 0 || b.Defenders.StartHealthy <= 0 || b.Attackers.Healthy <= 0 || b.Defenders.Healthy <= 0) return null;
            float unseen = GameBattle.UnseenMorale[1];
            float? mA = ownAttackers == true ? (float?)null : unseen, mD = ownAttackers == false ? (float?)null : unseen;
            double Clamp(double k) => Math.Max(0.2, Math.Min(5, k));
            // module 0.27.0 (Nov 30): the other side's joiners the worse of two ways; a storm's measured rates hold only while it stays a storm
            Massing mass = ownAttackers == true ? Massing.Defenders : ownAttackers == false ? Massing.Attackers : Massing.None;
            bool storm = b.Kind == "siege";
            // 0.24.7: hour by hour over the kept hours
            double hexpA = 0, hexpD = 0, hobsA = 0, hobsD = 0, over = 0;
            int dropped = 0;
            for (int i = 0; i + 1 < marks.Count; i++)
            {
                BattleMark m0 = marks[i], m1 = marks[i + 1];
                double dt = m1.Hours - m0.Hours;
                if (dt <= 0 || m0.A.Healthy <= 0 || m0.D.Healthy <= 0) continue;
                // Dec 7 (KNOWN-FAULTS 11, Stranding day 175: "their blows landed 165%"): an hour in which a side's men rose (a relief joined it during the hour) is left
                // out, since its losses came from a side bigger than the one run; so is every hour of another kind than the battle's now (a storm's hours once a relief
                // has turned it into a battle outside the walls), and an hour across which the kind changed
                if (m0.Kind != b.Kind || m1.Kind != m0.Kind || Joined(m0.A, m1.A) || Joined(m0.D, m1.D)) { dropped++; continue; }
                double fought = RoundsBetween(b.StartHours, m0.Hours, m1.Hours, m0.Kind);
                BattleOutcome step = GameBattle.Run(m0.Kind, b.Town, b.SettlementAdvantage, SideOf(m0.A, mA, false, seer), SideOf(m0.D, mD, m0.D.SettlementLed, seer), null, fought);
                hexpA += m0.A.Healthy - step.AttackersLeft;
                hexpD += m0.D.Healthy - step.DefendersLeft;
                hobsA += Math.Max(0, m1.A.Casualties - m0.A.Casualties);
                hobsD += Math.Max(0, m1.D.Casualties - m0.D.Casualties);
                over += dt;
            }
            if (over >= 2 - 0.01 && hexpA >= 2 && hexpD >= 2 && hobsA + hobsD >= 5)
            {
                BattleSide ha = SideOf(b.Attackers, mA, false, seer), hd = SideOf(b.Defenders, mD, b.Defenders.SettlementLed, seer);
                ha.Hit = Clamp(hobsD / hexpD);
                hd.Hit = Clamp(hobsA / hexpA);
                if (storm) { ha.HitOutside = 1; hd.HitOutside = 1; }
                BattleOutcome ho = GameBattle.Run(b.Kind, b.Town, b.SettlementAdvantage, ha, hd, Joiners(joiners, now), horizon, mass);
                var hc = new BattleClock { Now = now, Storm = b.Kind == "siege", Measured = true, MeasuredHours = over, HitAttackers = ha.Hit, HitDefenders = hd.Hit };
                Fill(hc, ho, now, b);
                return hc;
            }
            // module 0.27.0: no measure from the start for a battle that may have been a storm until a relief or a sally came (it would judge storm hours by the
            // rules of a battle outside the walls): the rules until two hours of it are kept
            if (b.Kind == "siege_outside" || b.Kind == "sally") return null;
            // Dec 7 (KNOWN-FAULTS 11): nor once a kept hour was left out (a relief joined, or the kind changed): the measure from the start would take those in whole
            if (dropped > 0) return null;
            BattleSide a0 = SideOf(b.Attackers, mA, false, seer), d0 = SideOf(b.Defenders, mD, b.Defenders.SettlementLed, seer);
            a0.Men = b.Attackers.StartHealthy;
            d0.Men = b.Defenders.StartHealthy;
            BattleOutcome past = GameBattle.Run(b.Kind, b.Town, b.SettlementAdvantage, a0, d0, null, RoundsBetween(b.StartHours, b.StartHours, now, b.Kind));
            double expA = b.Attackers.StartHealthy - past.AttackersLeft, expD = b.Defenders.StartHealthy - past.DefendersLeft;
            double obsA = b.Attackers.Casualties, obsD = b.Defenders.Casualties;
            if (expA < 2 || expD < 2 || obsA + obsD < 5) return null;
            BattleSide a = SideOf(b.Attackers, mA, false, seer), d = SideOf(b.Defenders, mD, b.Defenders.SettlementLed, seer);
            a.Hit = Clamp(obsD / expD);   // the attackers' blows are what knock the defenders down
            d.Hit = Clamp(obsA / expA);
            if (storm) { a.HitOutside = 1; d.HitOutside = 1; }
            BattleOutcome o = GameBattle.Run(b.Kind, b.Town, b.SettlementAdvantage, a, d, Joiners(joiners, now), horizon, mass);
            var c = new BattleClock { Now = now, Storm = b.Kind == "siege", Measured = true, MeasuredHours = ran, HitAttackers = a.Hit, HitDefenders = d.Hit };
            Fill(c, o, now, b);
            return c;
        }

        /// <summary>
        /// One battle run ahead with the game's own rules (Common.GameBattle: its rounds, strikes, hit chance, lost rounds,
        /// routs and retreats). Joiners: (side, men, the hour they arrive), with their side's mean power.
        /// </summary>
        public static BattleClock Battle(BattleRow b, double now, IEnumerable<Tuple<bool, int, double>> joiners = null, float? attackerMorale = null, float? defenderMorale = null, double horizon = double.NaN,
                                         Massing mass = Massing.None, Func<IEnumerable<ForceRow>, List<float[]>> seer = null)
        {
            var c = new BattleClock { Now = now, Storm = b.Kind == "siege" };
            BattleOutcome o = GameBattle.Run(b.Kind, b.Town, b.SettlementAdvantage, SideOf(b.Attackers, attackerMorale, false, seer), SideOf(b.Defenders, defenderMorale, b.Defenders.SettlementLed, seer),
                                             Joiners(joiners, now), horizon, mass);
            Fill(c, o, now, b);
            return c;
        }

        /// <summary>The same with the other side's unseen morale low, middling and high (its middling run, and the three's hours in words); its joiners the worse of two ways (0.27.0).</summary>
        public static BattleClock BattleByMorale(BattleRow b, double now, bool attackersUnseen, IEnumerable<Tuple<bool, int, double>> joiners, out string hours, double horizon = double.NaN,
                                                 Func<IEnumerable<ForceRow>, List<float[]>> seer = null)
        {
            BattleOutcome[] runs = GameBattle.ByUnseenMorale(b.Kind, b.Town, b.SettlementAdvantage, SideOf(b.Attackers, null, false, seer), SideOf(b.Defenders, null, b.Defenders.SettlementLed, seer),
                                                              attackersUnseen, Joiners(joiners, now), horizon, attackersUnseen ? Massing.Attackers : Massing.Defenders);
            var c = new BattleClock { Now = now, Storm = b.Kind == "siege" };
            Fill(c, runs[1], now, b);
            hours = GameBattle.HoursRange(runs);
            return c;
        }

        private static BattleSide SideOf(BattleSideRow r, float? morale, bool walls, Func<IEnumerable<ForceRow>, List<float[]>> seer = null) =>
            new BattleSide { Men = r.Healthy, Power = r.Power, Advantage = r.Advantage, Morale = morale ?? r.Morale, Walls = walls, LedByPlace = r.SettlementLed, Spread = r.Spread,
                             Forces = seer?.Invoke(r.Forces) };

        /// <summary>
        /// The advantage an enemy leader the realm cannot see gets (module 0.24.7): 1 + 0.001 x the median Tactics of the realm's own lords. Was none (1), as if
        /// every enemy army were led by nobody: run 20261125-1457-C2's two lost battles had Dol Guldur's army at 1.33 and the kingdom's side, led by its castle, at 1.00.
        /// </summary>
        internal static float UnseenEdge(IEnumerable<int> ownTactics)
        {
            List<int> t = (ownTactics ?? Enumerable.Empty<int>()).Where(x => x > 0).OrderBy(x => x).ToList();
            return t.Count == 0 ? 1f : 1f + 0.001f * t[t.Count / 2];
        }

        internal static float UnseenEdge(Snapshot s, string realm) => UnseenEdge(s.Parties.Where(r => r.Faction == realm && r.Kind == "lord").Select(r => r.Tactics));

        // ---------- the commanders' perks as a realm sees them (module 0.27.4, Common.ForceTraits) ----------

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Snapshot, Dictionary<string, float[]>> Typicals =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Snapshot, Dictionary<string, float[]>>();

        /// <summary>A realm's typical lord's perks on a blow: each bonus averaged over its own lord parties (kept for the hour); null when it has none.</summary>
        internal static float[] TypicalPerks(Snapshot s, string realm)
        {
            if (s == null || realm == null) return null;
            Dictionary<string, float[]> d = Typicals.GetValue(s, _ => new Dictionary<string, float[]>(StringComparer.Ordinal));
            lock (d)
            {
                if (!d.TryGetValue(realm, out float[] t))
                    d[realm] = t = ForceTraits.Typical(s.Parties.Where(r => r.Faction == realm && r.Kind == "lord" && r.Traits != null).Select(r => r.Traits));
                return t;
            }
        }

        /// <summary>
        /// A party's traits as a realm sees them: its own lords' perks as they are; any other led party's those of the realm's typical lord (the realm cannot see them,
        /// as it cannot see an enemy leader's skill, taken to be its own lords' median since 0.24.7); a leaderless one's (a garrison, a militia) none. Null with no realm.
        /// </summary>
        internal static float[] Seen(Snapshot s, string realm, string faction, float[] t) => t == null || realm == null ? null : faction == realm ? t : ForceTraits.Unseen(t, TypicalPerks(s, realm));

        internal static List<float[]> Seen(Snapshot s, string realm, IEnumerable<ForceRow> rows) =>
            realm == null || rows == null ? null : rows.Where(f => f?.T != null).Select(f => Seen(s, realm, f.Faction, f.T)).ToList();

        /// <summary>A lord party's (an army leader's: every party of his army) traits as the realm sees them.</summary>
        internal static List<float[]> Seen(Snapshot s, string realm, PartyRow r)
        {
            if (r == null || realm == null) return null;
            if (r.ArmyStrength > 0 && r.ArmyForces != null && r.ArmyForces.Count > 0) return r.ArmyForces.Select(t => Seen(s, realm, r.Faction, t)).ToList();
            return r.Traits != null ? new List<float[]> { Seen(s, realm, r.Faction, r.Traits) } : null;
        }

        /// <summary>A realm's sight of a battle's parties, for its run ahead (null: no perks counted).</summary>
        internal static Func<IEnumerable<ForceRow>, List<float[]>> Seer(Snapshot s, string realm) =>
            realm == null ? null : (Func<IEnumerable<ForceRow>, List<float[]>>)(rows => Seen(s, realm, rows));

        private static List<BattleJoiner> Joiners(IEnumerable<Tuple<bool, int, double>> joiners, double now) =>
            (joiners ?? Enumerable.Empty<Tuple<bool, int, double>>()).Select(j => new BattleJoiner { Attackers = j.Item1, Men = j.Item2, At = Math.Max(0, j.Item3 - now) }).ToList();

        private static void Fill(BattleClock c, BattleOutcome o, double now, BattleRow b = null)
        {
            // Dec 7 (KNOWN-FAULTS 13): the run's first round comes a full round after now, the game's next one when its half hour from the battle's start is due (NextRoundLag)
            c.EndsAt = double.IsNaN(o.Hours) ? double.NaN : now + Math.Max(0, o.Hours - NextRoundLag(b, now));
            c.Winner = o.Winner;
            c.How = o.How;
            c.AttackerLossPerHour = o.AttackerLossPerHour;
            c.DefenderLossPerHour = o.DefenderLossPerHour;
            c.AttackersLeft = o.AttackersLeft;
            c.DefendersLeft = o.DefendersLeft;
            c.Horizon = o.Horizon;
            c.Massed = o.Massed;
            c.MassAt = o.Massed ? o.MassAt : double.NaN;
        }

        /// <summary>The game's strikes per round for each side (GameBattle).</summary>
        public static void StrikesPerRound(bool storm, bool town, float advantage, double attackers, double defenders, out double byAttackers, out double byDefenders)
            => GameBattle.StrikesPerRound(storm, town, advantage, attackers, defenders, out byAttackers, out byDefenders);

        /// <summary>
        /// A field battle between some of the realm's lords and an enemy, by the game's battle rules (GameBattle), from what the realm
        /// knows: its own parties' men, strength (their mean troop power), morale and leader's Tactics; the enemy's men and strength
        /// as seen (or last seen), its morale run low, middling and high, its leader's skill not known (no advantage). The lords
        /// are counted as one side joined at the start.
        /// </summary>
        public static BattleOutcome[] FieldOdds(IList<PartyRow> ours, double enemyMen, double enemyStrength, out BattleSide mine, float[] enemySpread = null, List<float[]> enemyForces = null)
        {
            mine = null;
            if (ours == null || ours.Count == 0 || enemyMen <= 0) return null;
            double men = ours.Sum(r => (double)(r.ArmyMen > 0 ? r.ArmyMen : r.Men)), strength = ours.Sum(r => (double)(r.ArmyStrength > 0 ? r.ArmyStrength : r.Strength));
            if (men <= 0) return null;
            double morale = ours.Sum(r => (r.Morale >= 0 ? r.Morale : 50) * (r.ArmyMen > 0 ? r.ArmyMen : r.Men)) / men;
            PartyRow lead = ours.OrderByDescending(r => r.ArmyMen > 0 ? r.ArmyMen : r.Men).First();
            mine = new BattleSide { Men = men, Power = (float)(strength / men), Advantage = 1f + 0.001f * lead.Tactics, Morale = (float)morale,
                                    Spread = TroopSpread.Combine(ours.Select(r => (r.ArmyStrength > 0 ? r.ArmySpread : r.Spread, (double)(r.ArmyMen > 0 ? r.ArmyMen : r.Men), (double)(r.ArmyStrength > 0 ? r.ArmyStrength : r.Strength)))),
                                    // module 0.27.4: the realm's own lords' perks as they are
                                    Forces = ForceTraits.Join(ours.Select(r => (r.ArmyStrength > 0 && r.ArmyForces != null ? r.ArmyForces : r.Traits != null ? new List<float[]> { r.Traits } : null, (double)(r.ArmyMen > 0 ? r.ArmyMen : r.Men)))) };
            // 0.24.7: the enemy's leader gets the median edge of the lords asked about (UnseenEdge), not none; its morale is run at full and lower (ByUnseenMorale)
            var theirs = new BattleSide { Men = enemyMen, Power = (float)(enemyStrength / enemyMen), Advantage = UnseenEdge(ours.Select(r => r.Tactics)), Morale = 100, Spread = enemySpread, Forces = enemyForces };
            return GameBattle.ByUnseenMorale("field", false, 1f, mine, theirs, false);
        }

        /// <summary>Behind what is reckoned of a battle with the human player in person: what the rules above say of a side that retreats, or of who is left of a beaten one, isn't so there.</summary>
        internal const string NoRetreatFromHim = " He fights in person, so no army of yours retreats from him, whatever these rules say: one that loses to him in the open is gone from the map.";

        /// <summary>"In the field, by the game's battle rules: Bolg alone (139 men) would lose to it in about 3 hours (...); Bolg, Othrod and Ufza together ..."</summary>
        public static string FieldOddsText(Tools.World w, IList<PartyRow> soonest, PartyRow enemy)
        {
            if (soonest == null || soonest.Count == 0 || enemy == null) return null;
            int men = w.KnownMen(enemy.Id) ?? 0;
            double strength = w.KnownStrength(enemy.Id) ?? 0;
            if (men <= 0 || strength <= 0) return null;
            // these rules let a beaten side retreat; a battle the human player fights in person doesn't (Jan 2, 2027, reports.odds-to-the-end)
            bool his = w.InPerson(enemy.Id);
            string One(IList<PartyRow> side)
            {
                BattleOutcome[] runs = FieldOdds(side, men, strength, out BattleSide mine, w.KnownSpread(enemy.Id), w.KnownForces(enemy.Id));
                if (runs == null) return null;
                BattleOutcome o = runs[1];
                List<string> names = side.Select(r => w.Name(r.Id)).ToList();
                string who = names.Count == 1 ? names[0] + " alone" : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1] + " together";
                string head = who + " (" + Text.N((int)mine.Men) + " men)";
                if (o.Winner == null) return head + " would still be fighting after 5 days";
                bool win = o.Winner == "attackers";
                string how = o.How == "rout" ? (win ? ", its morale breaking" : ", yours breaking") : o.How == "retreat" ? (win ? ", it retreating" : ", yours retreating") : "";
                // what the loser keeps (0.11.6), and that a side which retreats gets away with its lords
                int loserLeft = win ? o.DefendersLeft : o.AttackersLeft;
                string rest = (loserLeft > 0 ? Text.N(loserLeft) : "none") + (win ? " of its " + Text.N(men) : " of your " + Text.N((int)mine.Men)) + " left"
                              + (o.How == "retreat" ? (win ? " (it gets away with its lords)" : his ? "" : " (they get away)") : "");
                return head + (win ? " would beat it" : " would lose to it") + how + " in " + GameBattle.HoursRange(runs) + ", " + Text.N(win ? o.AttackersLeft : o.DefendersLeft)
                       + (win ? " of yours" : " of its men") + " still standing and " + rest;
            }
            var parts = new List<string>();
            string first = One(soonest.Take(1).ToList());
            if (first != null) parts.Add(first);
            if (soonest.Count > 1) { string all = One(soonest); if (all != null) parts.Add(all); }
            return parts.Count == 0 ? null : "If they fought in the field, by the game's battle rules (two rounds an hour; nobody leaves a battle once in it): " + string.Join("; ", parts) + "." + (his ? NoRetreatFromHim : "");
        }

        // a village's health at the last two hours it was looked at, to measure a raid's pace (worker only)
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, double[]> RaidSeen = new System.Collections.Concurrent.ConcurrentDictionary<string, double[]>(StringComparer.Ordinal);

        /// <summary>
        /// A raid whose defenders are down (0.7.4: the battle clock had it "won in about an hour" every hour). The game loots the
        /// village when its health runs out (RaidEventComponent: each hour the raiders take (the square root of their number + 5)
        /// / 900 of it, DefaultRaidModel, TAOM adding some peoples' and lords' gifts). The pace is measured from the health's fall
        /// between the last two hours seen when it can be, else the base rule. Returns the hours until it is looted.
        /// </summary>
        public static double RaidHoursLeft(SettlementRow v, double now, double raiders, out double perHour, out bool measured)
        {
            perHour = (Math.Sqrt(Math.Max(0, raiders)) + 5) / 900.0;
            measured = false;
            if (v == null) return double.NaN;
            double[] h = RaidSeen.GetOrAdd(v.Id, _ => new[] { double.NaN, 0, double.NaN, 0 });   // previous hour, its health, last hour, its health
            lock (h)
            {
                if (double.IsNaN(h[2]) || now < h[2] - 0.01) { h[0] = double.NaN; h[2] = now; h[3] = v.HitPoints; }
                else if (now - h[2] >= 0.5) { h[0] = h[2]; h[1] = h[3]; h[2] = now; h[3] = v.HitPoints; }
                double gap = h[2] - h[0];
                if (!double.IsNaN(h[0]) && gap >= 0.5 && gap <= 6 && h[1] > h[3] + 1e-4) { perHour = (h[1] - h[3]) / gap; measured = true; }
            }
            return v.HitPoints / Math.Max(1e-4, perHour);
        }

        public static string KindText(string kind)
        {
            switch (kind)
            {
                case "siege": return "a storm of the walls";
                case "sally": return "a sally from the walls";
                case "siege_outside": return "a battle at the siege camp";
                case "raid": return "a raid";
                case "field": return "a battle in the field";
                default: return "a fight";
            }
        }
    }

    /// <summary>
    /// The walking map's ground, for the worker: the game's TerrainType at the centre of every map unit (MapExport's ground.bin),
    /// read once per map. Null until the map has been copied; the smoke test sets one of its own.
    /// </summary>
    internal sealed class MapGround
    {
        private readonly byte[] _cells;
        private readonly float _x0, _y0, _cell;
        private readonly int _w, _h;
        public readonly string Crc;

        private static MapGround _current;
        private static readonly object Gate = new object();
        /// <summary>Set by a test to stand in for the game's map.</summary>
        public static MapGround Override;

        public MapGround(string crc, byte[] cells, float x0, float y0, float cell, int w, int h)
        {
            Crc = crc; _cells = cells; _x0 = x0; _y0 = y0; _cell = cell <= 0 ? 1 : cell; _w = w; _h = h;
        }

        public int TerrainAt(float x, float y)
        {
            int cx = (int)Math.Floor((x - _x0) / _cell), cy = (int)Math.Floor((y - _y0) / _cell);
            if (cx < 0 || cy < 0 || cx >= _w || cy >= _h) return GamePace.Plain;
            byte g = _cells[cy * _w + cx];
            return g == 0 ? GamePace.Plain : g;
        }

        public static MapGround For(string crc)
        {
            if (Override != null) return Override;
            if (string.IsNullOrEmpty(crc)) return null;
            MapGround m = _current;
            if (m != null && m.Crc == crc) return m;
            lock (Gate)
            {
                if (_current != null && _current.Crc == crc) return _current;
                try
                {
                    string dir = Path.Combine(Paths.Root, "map", crc);
                    string meta = Path.Combine(dir, "meta.json"), ground = Path.Combine(dir, "ground.bin");
                    if (!File.Exists(meta) || !File.Exists(ground)) return null;
                    JObject j = JObject.Parse(File.ReadAllText(meta));
                    int w = (int)j["width"], h = (int)j["height"];
                    byte[] cells = File.ReadAllBytes(ground);
                    if (cells.Length != w * h) return null;
                    _current = new MapGround(crc, cells, (float)j["min_x"], (float)j["min_y"], (float?)j["cell"] ?? 1f, w, h);
                    return _current;
                }
                catch (Exception e) { Diag.Swallowed("reading the walking map's ground for march times", e); return null; }
            }
        }
    }
}
