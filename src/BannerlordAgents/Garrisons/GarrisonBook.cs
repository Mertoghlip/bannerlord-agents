using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.Garrisons
{
    /// <summary>A holding's own plan: the template it takes (null: its kind's default; "none": no template) and its own settings laid over it.</summary>
    internal sealed class HoldingPlan
    {
        public string Use;
        /// <summary>Off: no plan at all here, the defaults included (the holding is left to the game and the garrison mod as they are).</summary>
        public bool Off;
        public GarrisonPlan Own = new GarrisonPlan();
    }

    /// <summary>
    /// The realm's garrison plans (module 0.32.0, docs/GARRISONS.md): named templates, the template every vassal's holding takes and the one every holding of
    /// the ruler's own clan takes (both optional), and each holding's own plan. Kept by the lieutenant's orders, written down at each save beside it (never in
    /// it) and taken back at a load of that save, as the orders in force are (GarrisonKeeper). Game-free; the game's thread alone changes it.
    /// </summary>
    internal sealed class GarrisonBook
    {
        public readonly Dictionary<string, GarrisonPlan> Templates = new Dictionary<string, GarrisonPlan>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The template every holding of a vassal clan takes unless it has its own (null: none).</summary>
        public string ForVassals;
        /// <summary>The template every holding of the ruler's own clan takes unless it has its own (null: none).</summary>
        public string ForClan;
        public readonly Dictionary<string, HoldingPlan> Holdings = new Dictionary<string, HoldingPlan>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Holdings whose own dismiss setting was cleared while their template's rule dismisses men: that rule does not work there until the next day's keeping (NewDay), whatever is
        /// ordered meanwhile, so the plan in force holds none (Effective), and the keeper dismisses only by the plan in force. Written down with the plans.
        /// </summary>
        private readonly HashSet<string> _waiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The template's dismiss rule this holding is spared until the next day's keeping (null: none, or it has a rule of its own).</summary>
        public string WaitingRule(string holding, bool ownClan)
        {
            if (holding == null || !_waiting.Contains(holding)) return null;
            Holdings.TryGetValue(holding, out HoldingPlan h);
            if (h != null && (h.Off || h.Own.Has("dismiss"))) return null;
            string rule = TemplateAt(h, ownClan, out _)?.Rule("dismiss");
            return DismissRule.Nobody(rule) ? null : rule;
        }

        /// <summary>The day's keeping begins: every template's rule works again where it waited.</summary>
        public void NewDay() => _waiting.Clear();

        // ---------- holdings new to the realm, or to another of its clans (Dec 25: at Dannenglor my clan's default dismissed 316 of the 320 men right after it was won) ----------

        /// <summary>What a plan can do to men that are there already.</summary>
        private static readonly string[] OnMen = { "dismiss", "list_only", "send_to" };
        /// <summary>
        /// Those of OnMen that do not work yet at a holding since it came: each until an order speaks of it, or gives the holding a template or none. All else of the plan works. An order for
        /// something else, "keep three hundred men there", ends none of it: the default would dismiss in the same call (Dec 25, found by a reader). Written down with the plans.
        /// </summary>
        private readonly Dictionary<string, HashSet<string>> _new = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        /// <summary>
        /// The realm's castles and towns as last looked at, each with its clan (null: never, so what is there at the first look is not new). Written down with the plans (Dec 25, found by the
        /// Tester): without it, what came while my lieutenant was switched off, and nobody looked, counted as held from the start, and the default plan could have dismissed its men.
        /// </summary>
        private Dictionary<string, string> _known;

        public bool IsNew(string holding) => holding != null && _new.ContainsKey(holding);
        private bool Holds(string holding, string part) => holding != null && _new.TryGetValue(holding, out HashSet<string> parts) && parts.Contains(part);

        /// <summary>An order at a holding: the settings it speaks of (null: its whole plan) are no longer held back.</summary>
        private void Spoken(string holding, IEnumerable<string> of)
        {
            if (!_new.TryGetValue(holding, out HashSet<string> parts)) return;
            if (of != null) parts.ExceptWith(of);
            if (of == null || parts.Count == 0) _new.Remove(holding);
        }

        /// <summary>
        /// The realm's castles and towns as they stand now (id, its clan's id): returns those that came since the last look, won or with a clan that joined, or given to another clan of the
        /// realm. One that only changed its clan and has a plan of its own keeps to that: it was ordered for this very place.
        /// </summary>
        public List<string> Look(IEnumerable<KeyValuePair<string, string>> now)
        {
            var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> kv in now) seen[kv.Key] = kv.Value;
            List<string> came = _known == null ? new List<string>()
                : seen.Where(kv => !_known.TryGetValue(kv.Key, out string clan) || (clan != kv.Value && !Holdings.ContainsKey(kv.Key))).Select(kv => kv.Key).ToList();
            _known = seen;
            foreach (string h in came) _new[h] = new HashSet<string>(OnMen, StringComparer.OrdinalIgnoreCase);
            foreach (string h in _new.Keys.Where(h => !seen.ContainsKey(h)).ToList()) _new.Remove(h);
            return came;
        }

        /// <summary>What a holding's plan would do to its men but does not while it is new, in words (null: nothing, or it is not new).</summary>
        public string HeldBack(string holding, bool ownClan, Func<string, string> holdingName)
        {
            if (!IsNew(holding)) return null;
            Holdings.TryGetValue(holding, out HoldingPlan h);
            if (h != null && h.Off) return null;
            GarrisonPlan p = (TemplateAt(h, ownClan, out _) ?? new GarrisonPlan()).Over(h?.Own);
            var would = new List<string>();
            if (Holds(holding, "dismiss") && !DismissRule.Nobody(p.Rule("dismiss"))) would.Add("dismiss men by \"" + p.Rule("dismiss") + "\"");
            if (Holds(holding, "list_only") && p.Switch("list_only") == true) would.Add("dismiss those its troop list does not need (list_only)");
            if (Holds(holding, "send_to") && p.Holdings("send_to").Count > 0) would.Add("send men above its target to " + string.Join(" and ", p.Holdings("send_to").Select(holdingName)));
            return would.Count > 0 ? string.Join(", and ", would) : null;
        }

        /// <summary>
        /// A holding's own plan kept, the settings an order cleared in it named (AfterClearing's words back, or null). A dismiss rule of its own ends the wait. speaksOf: the settings the order
        /// names (null: the plan as a whole, by a template, none, or off), for a holding that is new.
        /// </summary>
        public string PutPlan(string holding, bool ownClan, HoldingPlan plan, IEnumerable<string> cleared, Func<string, string> holdingName, IEnumerable<string> speaksOf = null)
        {
            Holdings[holding] = plan;
            Spoken(holding, speaksOf);
            if (plan.Own.Has("dismiss")) _waiting.Remove(holding);
            return AfterClearing(holding, ownClan, cleared, holdingName, out _);
        }

        /// <summary>A holding's own plan forgotten; its own dismiss setting goes with it, as if cleared.</summary>
        public string DropPlan(string holding, bool ownClan, Func<string, string> holdingName)
        {
            bool ruled = Holdings.TryGetValue(holding, out HoldingPlan had) && had.Own.Has("dismiss");
            Holdings.Remove(holding);   // at a new holding what is held back stays so: "forget that again" asks for no dismissing
            return AfterClearing(holding, ownClan, ruled ? new[] { "dismiss" } : null, holdingName, out _);
        }

        public bool Empty => Templates.Count == 0 && ForVassals == null && ForClan == null && Holdings.Count == 0 && _new.Count == 0;

        /// <summary>
        /// The plan in force at a holding: its template (its own "use", else its kind's default) with its own settings over it. Null: no plan applies (none
        /// was set, or the holding's plan is off). source says where it came from, in words.
        /// </summary>
        public GarrisonPlan Effective(string holding, bool ownClan, out string source)
        {
            source = null;
            Holdings.TryGetValue(holding ?? "", out HoldingPlan h);
            if (h != null && h.Off) { source = "switched off here"; return null; }
            GarrisonPlan basePlan = TemplateAt(h, ownClan, out string use);
            if (basePlan == null && (h == null || h.Own.Count == 0)) return null;
            GarrisonPlan p = (basePlan ?? new GarrisonPlan()).Over(h?.Own);
            if (WaitingRule(holding, ownClan) != null) p.Values.Remove("dismiss");
            if (Holds(holding, "dismiss")) p.Values.Remove("dismiss");
            if (Holds(holding, "send_to")) p.Values.Remove("send_to");
            if (Holds(holding, "list_only") && p.Switch("list_only") == true) p.Values["list_only"] = false;
            var from = new List<string>();
            if (basePlan != null) from.Add("template '" + use + "'" + (h?.Use == null ? " (the default for " + (ownClan ? "your clan's" : "vassals'") + " holdings)" : ""));
            if (h != null && h.Own.Count > 0) from.Add("its own settings (" + h.Own.Count + ")");
            source = string.Join(" with ", from);
            return p;
        }

        /// <summary>The template a holding takes: its own "use", else its kind's default (null: none); use: its name.</summary>
        private GarrisonPlan TemplateAt(HoldingPlan h, bool ownClan, out string use)
        {
            use = h?.Use ?? (ownClan ? ForClan : ForVassals);
            return use != null && !string.Equals(use, "none", StringComparison.OrdinalIgnoreCase) && Templates.TryGetValue(use, out GarrisonPlan t) ? t : null;
        }

        /// <summary>
        /// What settings cleared at a holding leave there, in words: each goes back to its template's (null: the template sets none of them, so they are simply gone). dismisses: the
        /// template's dismiss rule is among them and dismisses men, so the holding is not rid of dismissing (Dec 22: Dannenglor's cleared to stop it, and the template's went on). Men
        /// dismissed are gone, so it then waits there until the next day's keeping: there is time to say otherwise.
        /// </summary>
        public string AfterClearing(string holding, bool ownClan, IEnumerable<string> cleared, Func<string, string> holdingName, out bool dismisses)
        {
            dismisses = false;
            Holdings.TryGetValue(holding ?? "", out HoldingPlan h);
            // its own rule on dismissing is gone: whichever template's comes to work here, one switched on later the same day too, waits until the next day's keeping (WaitingRule)
            if (holding != null && h?.Own.Has("dismiss") != true && cleared?.Any(f => string.Equals(f, "dismiss", StringComparison.OrdinalIgnoreCase)) == true) _waiting.Add(holding);
            if (h != null && h.Off) return null;
            GarrisonPlan t = TemplateAt(h, ownClan, out string use);
            List<PlanField> back = (cleared ?? Enumerable.Empty<string>()).Select(PlanFields.Find).Where(f => f != null && t != null && t.Has(f.Name) && h?.Own.Has(f.Name) != true).Distinct().ToList();
            if (back.Count == 0) return null;
            dismisses = back.Any(f => f.Name == "dismiss") && !DismissRule.Nobody(t.Rule("dismiss"));
            return "Cleared here, so template '" + use + "' decides again: " + string.Join(", ", back.Select(f => f.Name + " " + GarrisonPlan.ValueWords(f, t.Values[f.Name], holdingName))) + "."
                   + (dismisses ? " That rule dismisses men here too, from the next day's keeping on, not at once. To dismiss nobody here, set dismiss to \"false\"." : "");
        }

        /// <summary>Where each setting of the plan in force comes from: "template" or "own" (for the look-up page).</summary>
        public string SourceOf(string holding, bool ownClan, string field)
        {
            if (Holdings.TryGetValue(holding ?? "", out HoldingPlan h) && h.Own.Has(field)) return "own";
            return "template";
        }

        /// <summary>The holdings whose plan names the template (or that take it as a default, among the ids given).</summary>
        public List<string> TakersOf(string template, IEnumerable<KeyValuePair<string, bool>> holdingsAndOwnClan)
        {
            var list = new List<string>();
            foreach (KeyValuePair<string, bool> kv in holdingsAndOwnClan)
            {
                Holdings.TryGetValue(kv.Key, out HoldingPlan h);
                if (h != null && h.Off) continue;
                string use = h?.Use ?? (kv.Value ? ForClan : ForVassals);
                if (string.Equals(use, template, StringComparison.OrdinalIgnoreCase)) list.Add(kv.Key);
            }
            return list;
        }

        public GarrisonBook Clone() => FromJson(ToJson());

        public JObject ToJson()
        {
            var t = new JObject();
            foreach (KeyValuePair<string, GarrisonPlan> kv in Templates.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase)) t[kv.Key] = kv.Value.ToJson();
            var h = new JObject();
            foreach (KeyValuePair<string, HoldingPlan> kv in Holdings.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            {
                var o = new JObject();
                if (kv.Value.Use != null) o["use"] = kv.Value.Use;
                if (kv.Value.Off) o["off"] = true;
                o["set"] = kv.Value.Own.ToJson();
                h[kv.Key] = o;
            }
            var j = new JObject { ["templates"] = t, ["holdings"] = h };
            if (ForVassals != null) j["vassals"] = ForVassals;
            if (ForClan != null) j["clan"] = ForClan;
            if (_waiting.Count > 0) j["dismiss_waits"] = new JArray(_waiting.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Cast<object>().ToArray());
            if (_new.Count > 0) j["new_holdings"] = new JObject(_new.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase).Select(x => new JProperty(x.Key, new JArray(x.Value.OrderBy(p => p, StringComparer.Ordinal).Cast<object>().ToArray()))));
            if (_known != null) j["realm_held"] = new JObject(_known.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase).Select(x => new JProperty(x.Key, x.Value)));
            return j;
        }

        public static GarrisonBook FromJson(JObject o)
        {
            var b = new GarrisonBook();
            if (o == null) return b;
            if (o["templates"] is JObject t) foreach (JProperty p in t.Properties()) b.Templates[p.Name] = GarrisonPlan.FromJson(p.Value as JObject);
            if (o["holdings"] is JObject h)
                foreach (JProperty p in h.Properties())
                {
                    if (!(p.Value is JObject ho)) continue;
                    b.Holdings[p.Name] = new HoldingPlan { Use = (string)ho["use"], Off = (bool?)ho["off"] ?? false, Own = GarrisonPlan.FromJson(ho["set"] as JObject) };
                }
            b.ForVassals = (string)o["vassals"];
            b.ForClan = (string)o["clan"];
            foreach (JToken w in o["dismiss_waits"] as JArray ?? new JArray()) if (w.Type == JTokenType.String) b._waiting.Add((string)w);
            foreach (JProperty p in (o["new_holdings"] as JObject ?? new JObject()).Properties())
                b._new[p.Name] = new HashSet<string>((p.Value as JArray ?? new JArray()).Where(x => x.Type == JTokenType.String).Select(x => (string)x), StringComparer.OrdinalIgnoreCase);
            if (o["realm_held"] is JObject held)
            {
                b._known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (JProperty p in held.Properties()) b._known[p.Name] = p.Value.Type == JTokenType.String ? (string)p.Value : null;
            }
            return b;
        }
    }

    /// <summary>One kind of troop in a garrison, as the keeper and the lords' draw rule pick from it (game-free).</summary>
    internal sealed class TroopCount
    {
        public string Id;
        public int Tier, Number, Healthy;
        public bool OnList, Mounted, Ranged;
    }

    /// <summary>A holding's numbers for its size target, read from the game's own models (GarrisonKeeper).</summary>
    internal sealed class HoldingNumbers
    {
        /// <summary>Food a day the holding has before its garrison eats (made, bought in its market if counted, less what its people and buildings eat).</summary>
        public double FoodBefore;
        /// <summary>Men of a garrison who eat one food a day (the game's model: 20).</summary>
        public double MenPerFood = 20;
        /// <summary>Gold a day the holding and its villages bring their clan, and the garrison mod's recruiting and training costs a day.</summary>
        public double Income, OtherCosts;
        /// <summary>The garrison's wages a day for each man (its wages over its men); 0 when it holds nobody.</summary>
        public double WagePerMan;
        public int Garrison;
        public bool Besieged;
        /// <summary>Food a day the holding's market sells, whether FoodBefore counts it or not.</summary>
        public double MarketFood;
    }

    /// <summary>The size target and troop picking (module 0.32.0): game-free, so the smoke test checks them.</summary>
    internal static class GarrisonMath
    {
        /// <summary>The largest garrison that leaves the holding this much food a day.</summary>
        public static int FoodCap(double foodBefore, double surplus, double menPerFood)
            => (int)Math.Floor(Math.Max(0, (foodBefore - surplus) * Math.Max(1, menPerFood)));

        /// <summary>The largest garrison whose wages leave the holding this much gold a day (null: its wage a man is not known).</summary>
        public static int? MoneyCap(double income, double otherCosts, double floor, double wagePerMan)
            => wagePerMan > 0 ? (int?)(int)Math.Floor(Math.Max(0, (income - otherCosts - floor) / wagePerMan)) : null;

        /// <summary>How many of a garrison's men lords may take by its plan: none where it lets no lord take any (draw off), else those above its draw_floor, wounded counted (no floor named: all).</summary>
        public static int LordsMayTake(GarrisonPlan plan, int men) => plan.Switch("draw") == false ? 0 : (int)Math.Max(0, men - Math.Ceiling(plan.Number("draw_floor") ?? 0));

        /// <summary>The garrison's size target by the plan, and how it was found (null: the plan sets none).</summary>
        public static int? Target(GarrisonPlan p, HoldingNumbers n, out string why)
        {
            why = null;
            if (p == null) return null;
            int? target = null;
            var reasons = new List<string>();
            double? size = p.Number("size"), surplus = p.Number("food_surplus"), floor = p.Number("money_floor");
            if (size.HasValue)
            {
                target = (int)Math.Round(size.Value);
                reasons.Add("size " + target);
            }
            else
            {
                if (surplus.HasValue && n != null)
                {
                    int food = FoodCap(n.FoodBefore, surplus.Value, n.MenPerFood);
                    target = food;
                    reasons.Add("food " + (surplus.Value >= 0 ? "+" : "") + PlanFields.Plain(surplus.Value) + " a day allows " + food);
                }
                if (floor.HasValue && n != null)
                {
                    int? money = MoneyCap(n.Income, n.OtherCosts, floor.Value, n.WagePerMan);
                    if (money.HasValue)
                    {
                        reasons.Add("money " + (floor.Value >= 0 ? "+" : "") + PlanFields.Plain(floor.Value) + " a day allows " + money.Value);
                        target = target.HasValue ? Math.Min(target.Value, money.Value) : money;
                    }
                    else reasons.Add("money: the garrison is empty, so its wage a man is not known yet");
                }
            }
            double? min = p.Number("min_size"), max = p.Number("max_size");
            if (target.HasValue || min.HasValue)
            {
                int t = target ?? (int)Math.Round(min.Value);
                if (max.HasValue && t > max.Value) { t = (int)Math.Round(max.Value); reasons.Add("at most " + t); }
                if (min.HasValue && t < min.Value) { t = (int)Math.Round(min.Value); reasons.Add("at least " + t); }
                target = t;
            }
            else if (max.HasValue) { target = (int)Math.Round(max.Value); reasons.Add("at most " + target); }
            if (target == 0 && NoRecruits(p, n) is string nobody) reasons.Add("so it takes no recruits from its villages: " + nobody);
            why = reasons.Count > 0 ? string.Join("; ", reasons) : null;
            return target;
        }

        /// <summary>
        /// Why a plan's food surplus or money floor leaves no room for a single man of a garrison, in plain words. Null when they do leave room, and when the plan wants it so: a size or
        /// a max_size of 0 written in it, or recruiting switched off.
        /// </summary>
        public static string NoRecruits(GarrisonPlan p, HoldingNumbers n)
        {
            if (p == null || n == null || p.Number("size").HasValue || p.Number("max_size") <= 0 || p.Switch("recruit") == false) return null;
            string N(double v) => v.ToString("#,0.#", System.Globalization.CultureInfo.InvariantCulture);
            var why = new List<string>();
            if (p.Number("food_surplus") is double keep && FoodCap(n.FoodBefore, keep, n.MenPerFood) == 0)
                why.Add((n.FoodBefore < 0 ? "its own food is " + N(-n.FoodBefore) + " a day short before its garrison eats" : "its own food leaves " + N(n.FoodBefore) + " a day before its garrison eats")
                        + (keep > 0 ? ", and its plan keeps " + N(keep) : "")
                        + (p.Switch("food_market") != true && n.MarketFood >= 0.05 ? " (the " + N(n.MarketFood) + " a day its market sells is not counted)" : ""));
            if (p.Number("money_floor") is double floor && MoneyCap(n.Income, n.OtherCosts, floor, n.WagePerMan) == 0)
                why.Add("it brings its clan " + N(n.Income - n.OtherCosts) + " gold a day before wages, and its plan keeps " + N(floor));
            return why.Count > 0 ? string.Join("; ", why) : null;
        }

        /// <summary>
        /// Up to count healthy men out of the troops, by the rule: mix (in proportion to what is there), best (highest tier first), worst (lowest first),
        /// list (those on the troop list first, then mix), off_list (those not on it first, then mix), infantry / ranged / cavalry (that kind first, then mix).
        /// Deterministic. Returns (troop id, men) pairs.
        /// </summary>
        public static List<KeyValuePair<string, int>> Pick(IList<TroopCount> troops, int count, string rule)
        {
            var taken = new Dictionary<string, int>(StringComparer.Ordinal);
            var left = troops.Where(t => t != null && t.Healthy > 0).ToDictionary(t => t.Id, t => t.Healthy, StringComparer.Ordinal);
            int want = Math.Max(0, Math.Min(count, left.Values.Sum()));
            void Take(string id, int n)
            {
                if (n <= 0) return;
                n = Math.Min(n, left[id]);
                left[id] -= n;
                taken[id] = (taken.TryGetValue(id, out int had) ? had : 0) + n;
                want -= n;
            }
            void InOrder(IEnumerable<TroopCount> order) { foreach (TroopCount t in order) { if (want <= 0) return; Take(t.Id, Math.Min(want, left[t.Id])); } }
            void Mix(IEnumerable<TroopCount> pool)
            {
                List<TroopCount> list = pool.Where(t => left[t.Id] > 0).ToList();
                int total = list.Sum(t => left[t.Id]);
                if (total <= 0 || want <= 0) return;
                int n = Math.Min(want, total);
                // largest remainder: each kind's share of n, the remainders by size
                var shares = list.Select(t => new { t, exact = (double)n * left[t.Id] / total }).ToList();
                var whole = shares.ToDictionary(s => s.t.Id, s => (int)Math.Floor(s.exact), StringComparer.Ordinal);
                int rest = n - whole.Values.Sum();
                foreach (var s in shares.OrderByDescending(s => s.exact - Math.Floor(s.exact)).ThenByDescending(s => s.t.Tier).ThenBy(s => s.t.Id, StringComparer.Ordinal))
                {
                    if (rest <= 0) break;
                    whole[s.t.Id]++;
                    rest--;
                }
                foreach (var s in shares) Take(s.t.Id, whole[s.t.Id]);
            }
            List<TroopCount> live = troops.Where(t => t != null && t.Healthy > 0).ToList();
            switch ((rule ?? "mix").Trim().ToLowerInvariant())
            {
                case "best": InOrder(live.OrderByDescending(t => t.Tier).ThenByDescending(t => t.Healthy).ThenBy(t => t.Id, StringComparer.Ordinal)); break;
                case "worst": InOrder(live.OrderBy(t => t.Tier).ThenByDescending(t => t.Healthy).ThenBy(t => t.Id, StringComparer.Ordinal)); break;
                case "list": Mix(live.Where(t => t.OnList)); Mix(live); break;
                case "off_list": Mix(live.Where(t => !t.OnList)); Mix(live); break;
                case "infantry": Mix(live.Where(t => !t.Mounted && !t.Ranged)); Mix(live); break;
                case "ranged": Mix(live.Where(t => t.Ranged && !t.Mounted)); Mix(live); break;
                case "cavalry": Mix(live.Where(t => t.Mounted)); Mix(live); break;
                default: Mix(live); break;
            }
            if (want > 0) Mix(live);
            return troops.Where(t => t != null && taken.ContainsKey(t.Id)).Select(t => new KeyValuePair<string, int>(t.Id, taken[t.Id])).ToList();
        }

        /// <summary>
        /// The lords' draw rule: how many men a lord may take now. room: places left in his party; garrison: men in it, wounded counted; healthy: its men fit to
        /// march; floor and most from the plan (most 0: no limit); takenToday: what he took here already this day.
        /// </summary>
        public static int DrawCount(int room, int garrison, int healthy, double floor, double most, int takenToday)
        {
            int n = Math.Min(room, Math.Min(garrison - (int)Math.Ceiling(Math.Max(0, floor)), healthy));
            if (most > 0) n = Math.Min(n, (int)Math.Floor(most) - Math.Max(0, takenToday));
            return Math.Max(0, n);
        }

        /// <summary>Which of the holdings a garrison sends to first: the one furthest below its size target (short: target less garrison less men on the way).</summary>
        public static string SendTarget(IEnumerable<KeyValuePair<string, int>> shortBy)
            => shortBy.Where(kv => kv.Value > 0).OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key).FirstOrDefault();
    }
}
