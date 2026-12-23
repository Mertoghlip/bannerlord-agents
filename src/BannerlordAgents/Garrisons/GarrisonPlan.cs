using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.Garrisons
{
    /// <summary>What kind of value one setting of a garrison plan takes.</summary>
    internal enum FieldKind { Number, Share, Switch, Word, Troops, Holdings, Rule }

    /// <summary>
    /// One setting of a holding's garrison plan (module 0.32.0, docs/GARRISONS.md): its name in the lieutenant's orders, its kind, the part of the plan it
    /// belongs to, what it means in plain words (the lieutenant's instructions and look-up pages print this), and the Improved Garrisons setting it writes
    /// (null: one of ours, kept by the keeper or the lords' draw rule). No value is fixed in code: every setting has a default only so a plan that leaves it
    /// out still means something, and each default is in its words.
    /// </summary>
    internal sealed class PlanField
    {
        public string Name, Part, Meaning, Ig;
        public FieldKind Kind;
        /// <summary>The words a Word setting takes (null: any word, checked in the game, as a people's id).</summary>
        public string[] Words;
        public double Min = double.NegativeInfinity, Max = double.PositiveInfinity;
        /// <summary>The value a plan that leaves the setting out works with (null: the holding's own setting stays as it is).</summary>
        public JToken Default;
    }

    /// <summary>Every setting a garrison plan may hold, in the order the instructions and pages list them.</summary>
    internal static class PlanFields
    {
        public static readonly string[] Parts = { "size", "recruits", "training", "dismissing", "lords", "sending", "guards", "recruiter" };

        public static readonly IReadOnlyList<PlanField> All = new List<PlanField>
        {
            // ---- size: the garrison's size target, kept by the keeper each day ----
            W("role", "size", new[] { "hub", "feeder", "plain" }, null,
              "what the holding is for, shown in your reports and pages: hub (kept full for lords and transfers to draw on), feeder (sends what it gathers on: send_to), plain. It changes nothing by itself."),
            N("size", "size", null, 0, 100000, null,
              "the garrison's size target in men, a fixed number; when set it wins over food_surplus and money_floor. The garrison recruits up to it (recruit) and sends what is above it (send_to)."),
            N("food_surplus", "size", null, -10000, 10000, null,
              "food a day the holding keeps after its garrison eats: the size target is the largest garrison that leaves this much (the game's rule: every 20 men of a garrison eat 1 food a day). Negative lets its stores run down."),
            S("food_market", "size", null, false,
              "count the food sold in its market as food it makes, when working out food_surplus (default off: market food comes and goes)."),
            N("money_floor", "size", null, -100000, 100000, null,
              "gold a day the holding and its villages must still bring their clan after the garrison's wages and the garrison mod's recruiting and training costs: the size target is no larger than that allows. Negative lets the garrison cost more than the holding brings in."),
            N("min_size", "size", null, 0, 100000, null, "the size target is never below this."),
            N("max_size", "size", null, 0, 100000, null, "the size target is never above this."),

            // ---- recruits: Improved Garrisons' recruiting ----
            S("recruit", "recruits", "EnableRecruitFromRegion", null,
              "the garrison recruits volunteers from the villages around it (they walk in) until it reaches its size target, paid by the owning clan."),
            S("recruit_elites", "recruits", "RecruitOnlyEliteUnits", null, "it recruits only the noble (elite) troops on offer."),
            S("recruit_list", "recruits", "RecruitmentFollowsTemplate", null,
              "it recruits only troops that train into those on its troop list (troops), and its recruiters buy only those."),
            S("prisoners", "recruits", "EnablePrisonerRecruitment", null, "prisoners in its dungeon join the garrison once willing."),
            S("prisoners_over", "recruits", "AllowPrisonerRecruitAboveThreshold", null, "prisoners join even when the garrison is at its size target."),
            S("prisoners_any", "recruits", "PrisonerRecruitmentIgnoresTemplate", null, "prisoners join even when they are not on the troop list."),
            S("game_recruit", "recruits", "VanillaRecruitment", null,
              "the game's own garrison recruiting runs too (the garrison mod switches it off every hour otherwise)."),

            // ---- training ----
            S("train", "training", "EnableTraining", null,
              "the garrison's troops are trained each day toward its troop list (up to top_tier when the list is empty), paid by the owning clan."),
            N("top_tier", "training", "MaxUpgradeTier", 0, 10, null, "troops are trained no higher than this tier."),
            T("troops", "training", "Template",
              "the troop list: troop ids with how many of each the garrison should hold, for example {\"tk_men_spear_gondor_26\": 60}. An empty list {} clears it."),
            S("list_only", "training", "AutoRemoveNonTemplateTroops", null,
              "the garrison mod's own clean-out: every day it dismisses the troops beyond what the troop list needs (they are gone, not sent anywhere). It counts the men below the listed troops against the list's numbers, so men still on their way up to a listed troop go too: a garrison of 460 with none of its 22 listed tier-10 troops kept 24. dismiss (below) dismisses only what its rule says."),
            S("game_train", "training", "VanillaTraining", null, "the game's own daily training of garrison troops runs too."),

            // ---- dismissing: the keeper's dismiss rule (0.32.1, DismissRule) ----
            R("dismiss", "dismissing",
              "worked out every day for each kind of troop in the garrison, and at once when the order is given: true dismisses every man of that kind, a number dismisses that many, false, none or 0 none. Dismissed men are gone, not sent anywhere. It may use these names: "
              + DismissRule.NamesWords() + ". \"misfit\" dismisses every troop that can never be trained into one on the troop list; \"misfit and not besieged\" waits while the holding is besieged; \"misfit and tier < 4\" keeps the misfits of tier 4 and up. Left out here and in its template: nothing is dismissed. Cleared at a holding (or null), the template's rule applies there again; \"false\" dismisses nobody there, whatever its template says."),
            N("dismiss_floor", "dismissing", null, 0, 100000, 0,
              "dismiss never takes the garrison below this many men, wounded counted; when it would, the lowest tiers go first (default 0)."),

            // ---- lords: who may take troops out of the garrison, and how many ----
            S("draw", "lords", null, null,
              "lords of the clan that owns the holding take troops from its garrison by these settings, in place of the game's own rule and the fixes mod's (on), or no lord takes any (off). Left out: the game's and the fixes mod's own rules stay. A lord only ever takes from his own clan's holdings."),
            N("draw_floor", "lords", null, 0, 100000, 0, "lords never take the garrison below this many men, wounded counted (default 0)."),
            N("draw_max", "lords", null, 0, 100000, 0,
              "most men one lord takes in one visit, and in one day while he stays (default 0: as many as his party has room for)."),
            W("draw_pick", "lords", new[] { "mix", "best", "worst", "list", "off_list" }, "mix",
              "which troops lords take first: mix (in proportion to what the garrison holds), best (highest tier first), worst (lowest first), list (those on the troop list first), off_list (those not on it first). Default mix."),
            S("draw_over_wages", "lords", null, false, "lords over their wage limit may take too (default off, as the game's own rule)."),
            S("lords_leave", "lords", null, true, "lords may leave troops in this garrison by the game's own rule when they pass (default on)."),

            // ---- sending: the keeper's transfers to other holdings ----
            H("send_to", "sending", "holdings this garrison sends its men above the size target to, the one furthest below its own size target first (a transfer party walks them there)."),
            N("send_min", "sending", null, 1, 100000, 20, "men above the size target before a transfer party sets out (default 20)."),
            N("send_max", "sending", null, 0, 100000, 0, "most men in one transfer party (default 0: no limit)."),
            W("send_pick", "sending", new[] { "mix", "best", "worst", "list", "off_list" }, "mix", "which troops go first, as draw_pick (default mix)."),
            S("send_other_clans", "sending", null, false, "it may send to holdings of other clans of the realm (default off: its own clan's holdings only)."),
            S("send_fill", "sending", null, true,
              "a holding it sends to takes only what it is short of its own size target (default on); off: it takes all that is sent."),

            // ---- guards: Improved Garrisons' guard parties ----
            S("guards_auto", "guards", "GuardsAutoSpawn", null, "a guard party goes out by itself to patrol around the holding once the garrison passes guards_at men."),
            N("guards_at", "guards", "GuardsAutoSpawnThreshold", 0, 100000, null, "the garrison size above which guards_auto sends a guard party out."),
            N("guards_size", "guards", "GuardsAutoSpawnSize", 1, 100000, null, "men in a guard party guards_auto sends out."),
            S("guards_defend", "guards", "GuardsAutoSpawnToDefend", null,
              "a guard party goes out when one of the holding's villages is raided, strong enough to beat the raiders when the garrison can spare it."),
            Sh("guards_return", "guards", "GuardReturnPercentage", "a guard party comes home once it is down to this share of the men it set out with (0.35 = 35%)."),
            S("guards_hideouts", "guards", "EnableHideoutClear", null, "a patrolling guard party attacks a bandit hideout it sees inside its patrol area when its strength is at least twice the bands' there, and no enemy lord is within its sight; the game's own hideout battle, then back to its patrol (the garrison mod has this switch but never acted on it; our keeper does)."),
            S("guards_sell", "guards", "EnablePrisonerSell", null, "a guard party sells its prisoners and loot."),
            S("guards_horses", "guards", "EnableHorseBuy", null, "a guard party buys horses."),
            S("guards_upgrade", "guards", "GuardEnableUpgradeTroops", null, "a guard party's troops are trained up."),
            S("guards_refill", "guards", "EnableReplenish", null, "a guard party back home refills its ranks from the garrison."),
            S("guards_prisoners", "guards", "GuardEnablePrisonerRecruitment", null, "a guard party takes willing prisoners into its ranks."),

            // ---- recruiter: Improved Garrisons' recruiter parties ----
            S("recruiter_auto", "recruiter", "RecruiterAutoSpawn", null,
              "a recruiter party goes out by itself whenever the troop list is short, tours the villages and brings recruits home (the garrison mod sends one only with recruit_list and train on)."),
            N("recruiter_amount", "recruiter", "RecruiterRecruitAmount", 1, 150, null, "recruits a recruiter party brings home before it comes back (1 to 150)."),
            W("recruiter_culture", "recruiter", null, null, "the people (culture id) whose troops a recruiter buys when recruit_list is off."),
            S("recruiter_elites", "recruiter", "RecruiterRecruitOnlyElites", null, "a recruiter buys only noble (elite) troops."),
            S("recruiter_horses", "recruiter", "RecruiterAllowHorseBuy", null, "a recruiter buys horses for its recruits."),
        };

        private static readonly Dictionary<string, PlanField> ByName = All.ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);

        public static PlanField Find(string name) => name != null && ByName.TryGetValue(name.Trim(), out PlanField f) ? f : null;

        /// <summary>recruiter_culture writes Improved Garrisons' RecruiterCultureToRecruit; kept apart from Ig so a free word is never written as a switch.</summary>
        public const string RecruiterCultureIg = "RecruiterCultureToRecruit";

        private static PlanField N(string name, string part, string ig, double min, double max, double? def, string meaning)
            => new PlanField { Name = name, Part = part, Ig = ig, Kind = FieldKind.Number, Min = min, Max = max, Default = def.HasValue ? new JValue(def.Value) : null, Meaning = meaning };
        private static PlanField Sh(string name, string part, string ig, string meaning)
            => new PlanField { Name = name, Part = part, Ig = ig, Kind = FieldKind.Share, Min = 0, Max = 1, Meaning = meaning };
        private static PlanField S(string name, string part, string ig, bool? def, string meaning)
            => new PlanField { Name = name, Part = part, Ig = ig, Kind = FieldKind.Switch, Default = def.HasValue ? new JValue(def.Value) : null, Meaning = meaning };
        private static PlanField W(string name, string part, string[] words, string def, string meaning)
            => new PlanField { Name = name, Part = part, Kind = FieldKind.Word, Words = words, Default = def != null ? new JValue(def) : null, Meaning = meaning };
        private static PlanField T(string name, string part, string ig, string meaning)
            => new PlanField { Name = name, Part = part, Ig = ig, Kind = FieldKind.Troops, Meaning = meaning };
        private static PlanField H(string name, string part, string meaning)
            => new PlanField { Name = name, Part = part, Kind = FieldKind.Holdings, Meaning = meaning };
        private static PlanField R(string name, string part, string meaning)
            => new PlanField { Name = name, Part = part, Kind = FieldKind.Rule, Meaning = meaning };

        /// <summary>The settings in plain words, one line each, by part (the lieutenant's instructions hold the same list).</summary>
        public static string Help()
        {
            var sb = new StringBuilder();
            foreach (string part in Parts)
            {
                sb.AppendLine(char.ToUpperInvariant(part[0]) + part.Substring(1) + ":");
                foreach (PlanField f in All.Where(x => x.Part == part)) sb.AppendLine("- " + f.Name + " (" + KindWords(f) + "): " + f.Meaning);
            }
            return sb.ToString();
        }

        public static string KindWords(PlanField f)
        {
            switch (f.Kind)
            {
                case FieldKind.Number: return "a number" + (double.IsInfinity(f.Min) ? "" : " from " + Plain(f.Min) + (double.IsInfinity(f.Max) ? "" : " to " + Plain(f.Max)));
                case FieldKind.Share: return "a share from 0 to 1";
                case FieldKind.Switch: return "true or false";
                case FieldKind.Word: return f.Words != null ? string.Join(", ", f.Words) : "a word";
                case FieldKind.Troops: return "troop ids with numbers";
                case FieldKind.Holdings: return "a list of holding ids";
                case FieldKind.Rule: return "a rule in the tool language";
                default: return "a value";
            }
        }

        public static string Plain(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A garrison plan: the settings it sets, each as written (every one optional). A template is a plan with a name; a holding's own plan is laid over its
    /// template (GarrisonBook.Effective). Game-free.
    /// </summary>
    internal sealed class GarrisonPlan
    {
        public readonly Dictionary<string, JToken> Values = new Dictionary<string, JToken>(StringComparer.OrdinalIgnoreCase);

        public bool Has(string name) => Values.ContainsKey(name);
        public int Count => Values.Count;

        public GarrisonPlan Clone()
        {
            var p = new GarrisonPlan();
            foreach (KeyValuePair<string, JToken> kv in Values) p.Values[kv.Key] = kv.Value.DeepClone();
            return p;
        }

        /// <summary>This plan with another laid over it (the other's settings win).</summary>
        public GarrisonPlan Over(GarrisonPlan top)
        {
            GarrisonPlan p = Clone();
            if (top != null) foreach (KeyValuePair<string, JToken> kv in top.Values) p.Values[kv.Key] = kv.Value.DeepClone();
            return p;
        }

        /// <summary>A setting's value as written, else its default (null: neither).</summary>
        public JToken Raw(string name)
        {
            if (Values.TryGetValue(name, out JToken t)) return t;
            return PlanFields.Find(name)?.Default;
        }

        public double? Number(string name)
        {
            JToken t = Raw(name);
            return t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) ? (double?)(double)t : null;
        }

        public bool? Switch(string name)
        {
            JToken t = Raw(name);
            return t != null && t.Type == JTokenType.Boolean ? (bool?)(bool)t : null;
        }

        public string Word(string name)
        {
            JToken t = Raw(name);
            return t != null && t.Type == JTokenType.String ? ((string)t).Trim() : null;
        }

        public Dictionary<string, int> Troops(string name)
        {
            if (!(Raw(name) is JObject o)) return null;
            var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (JProperty p in o.Properties())
                if (p.Value.Type == JTokenType.Integer || p.Value.Type == JTokenType.Float) d[p.Name] = Math.Max(0, (int)Math.Round((double)p.Value));
            return d;
        }

        /// <summary>A rule setting as written (null: none).</summary>
        public string Rule(string name)
        {
            JToken t = Raw(name);
            return t != null && t.Type == JTokenType.String && ((string)t).Trim().Length > 0 ? ((string)t).Trim() : null;
        }

        public List<string> Holdings(string name)
        {
            JToken t = Raw(name);
            if (t is JArray a) return a.Where(x => x.Type == JTokenType.String).Select(x => ((string)x).Trim().Trim('[', ']')).Where(x => x.Length > 0).ToList();
            return new List<string>();
        }

        /// <summary>
        /// Sets each setting given (a JSON object of name: value), checked by its kind; null when all were set, else what was wrong (nothing is set then).
        /// A value of null clears the setting.
        /// </summary>
        public string Set(JObject set)
        {
            if (set == null) return null;
            var ok = new Dictionary<string, JToken>(StringComparer.OrdinalIgnoreCase);
            var wrong = new List<string>();
            foreach (JProperty p in set.Properties())
            {
                PlanField f = PlanFields.Find(p.Name);
                if (f == null) { wrong.Add("'" + p.Name + "' is not a garrison setting"); continue; }
                if (p.Value == null || p.Value.Type == JTokenType.Null) { ok[f.Name] = null; continue; }
                string err = Check(f, p.Value, out JToken value);
                if (err != null) wrong.Add(f.Name + ": " + err);
                else ok[f.Name] = value;
            }
            if (wrong.Count > 0) return string.Join("; ", wrong);
            foreach (KeyValuePair<string, JToken> kv in ok)
            {
                if (kv.Value == null) Values.Remove(kv.Key);
                else Values[kv.Key] = kv.Value;
            }
            return null;
        }

        /// <summary>Clears the settings named; null when each is a setting, else what was wrong.</summary>
        public string Clear(IEnumerable<string> names)
        {
            var wrong = new List<string>();
            foreach (string n in names ?? Enumerable.Empty<string>())
            {
                PlanField f = PlanFields.Find(n);
                if (f == null) wrong.Add("'" + n + "' is not a garrison setting");
                else Values.Remove(f.Name);
            }
            return wrong.Count > 0 ? string.Join("; ", wrong) : null;
        }

        /// <summary>One value checked against its setting's kind; null when good (value is then the value to keep), else why not.</summary>
        public static string Check(PlanField f, JToken t, out JToken value)
        {
            value = null;
            switch (f.Kind)
            {
                case FieldKind.Number:
                case FieldKind.Share:
                    double d;
                    if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) d = (double)t;
                    else if (t.Type == JTokenType.String && double.TryParse(((string)t).Trim().TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                    {
                        if (f.Kind == FieldKind.Share && ((string)t).Trim().EndsWith("%")) d /= 100;
                    }
                    else return "needs a number";
                    if (double.IsNaN(d) || d < f.Min || d > f.Max) return "needs " + PlanFields.KindWords(f);
                    value = new JValue(d);
                    return null;
                case FieldKind.Switch:
                    if (t.Type == JTokenType.Boolean) { value = new JValue((bool)t); return null; }
                    if (t.Type == JTokenType.String)
                    {
                        string s = ((string)t).Trim().ToLowerInvariant();
                        if (s == "true" || s == "on" || s == "yes") { value = new JValue(true); return null; }
                        if (s == "false" || s == "off" || s == "no") { value = new JValue(false); return null; }
                    }
                    return "needs true or false";
                case FieldKind.Word:
                    if (t.Type != JTokenType.String || ((string)t).Trim().Length == 0) return "needs " + PlanFields.KindWords(f);
                    string w = ((string)t).Trim();
                    if (f.Words != null)
                    {
                        string match = f.Words.FirstOrDefault(x => string.Equals(x, w, StringComparison.OrdinalIgnoreCase));
                        if (match == null) return "needs " + PlanFields.KindWords(f);
                        w = match;
                    }
                    value = new JValue(w);
                    return null;
                case FieldKind.Troops:
                    if (!(t is JObject o)) return "needs troop ids with numbers, as {\"<troop id>\": 50}";
                    var clean = new JObject();
                    foreach (JProperty p in o.Properties())
                    {
                        if (!(p.Value.Type == JTokenType.Integer || p.Value.Type == JTokenType.Float) || (double)p.Value < 0) return p.Name + " needs a number of men";
                        clean[p.Name.Trim().Trim('[', ']')] = (int)Math.Round((double)p.Value);
                    }
                    value = clean;
                    return null;
                case FieldKind.Holdings:
                    var list = new JArray();
                    if (t is JArray a) { foreach (JToken x in a) if (x.Type == JTokenType.String && ((string)x).Trim().Length > 0) list.Add(((string)x).Trim().Trim('[', ']')); else return "needs holding ids"; }
                    else if (t.Type == JTokenType.String) foreach (string x in ((string)t).Split(',').Select(x => x.Trim().Trim('[', ']')).Where(x => x.Length > 0)) list.Add(x);
                    else return "needs a list of holding ids";
                    value = list;
                    return null;
                case FieldKind.Rule:
                    // a plain false stops it, as the words offer; a plain true (every man) must be written out as a rule
                    if (t.Type == JTokenType.Boolean && !(bool)t) { value = new JValue("false"); return null; }
                    if (t.Type != JTokenType.String) return "needs a rule written as text, as \"misfit\"";
                    string rule = ((string)t).Trim();
                    string why = DismissRule.Check(rule, out _);
                    if (why != null) return why;
                    value = new JValue(rule);
                    return null;
            }
            return "cannot be set";
        }

        public JObject ToJson()
        {
            var o = new JObject();
            foreach (PlanField f in PlanFields.All) if (Values.TryGetValue(f.Name, out JToken t)) o[f.Name] = t.DeepClone();
            return o;
        }

        public static GarrisonPlan FromJson(JObject o)
        {
            var p = new GarrisonPlan();
            if (o == null) return p;
            foreach (JProperty x in o.Properties())
            {
                PlanField f = PlanFields.Find(x.Name);
                if (f == null || x.Value == null || x.Value.Type == JTokenType.Null) continue;
                if (Check(f, x.Value, out JToken v) == null) p.Values[f.Name] = v;
            }
            return p;
        }

        /// <summary>The plan's settings in short words, in the fields' order ("size 300, recruit on, troops 3 kinds (180 men), send_to Dale").</summary>
        public string Short(Func<string, string> holdingName = null)
        {
            var parts = new List<string>();
            foreach (PlanField f in PlanFields.All)
            {
                if (!Values.TryGetValue(f.Name, out JToken t)) continue;
                parts.Add(f.Name + " " + ValueWords(f, t, holdingName));
            }
            return parts.Count > 0 ? string.Join(", ", parts) : "nothing set";
        }

        public static string ValueWords(PlanField f, JToken t, Func<string, string> holdingName = null)
        {
            switch (f.Kind)
            {
                case FieldKind.Switch: return (bool)t ? "on" : "off";
                case FieldKind.Number: return PlanFields.Plain((double)t);
                case FieldKind.Share: return Math.Round((double)t * 100) + "%";
                case FieldKind.Troops:
                    var o = (JObject)t;
                    return o.Count == 0 ? "(empty)" : o.Count + (o.Count == 1 ? " kind (" : " kinds (") + o.Properties().Sum(p => (int)p.Value) + " men)";
                case FieldKind.Holdings:
                    var a = (JArray)t;
                    return a.Count == 0 ? "(none)" : string.Join(" and ", a.Select(x => holdingName != null ? holdingName((string)x) : (string)x));
                case FieldKind.Rule: return "\"" + (string)t + "\"";
                default: return (string)t;
            }
        }
    }
}
