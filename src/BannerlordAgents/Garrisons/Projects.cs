using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Helpers;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Settlements.Buildings;

namespace BannerlordAgents.Garrisons
{
    /// <summary>
    /// The building projects of the ruler's own clan's holdings (module 0.32.0, Dec 18: I want to order my lieutenant to build projects, put gold into the
    /// building reserve and set the daily project, for my clan's holdings only). The game's own calls: BuildingHelper.ChangeCurrentBuildingQueue (the queue),
    /// ChangeDefaultBuilding (the daily project, the work done while the queue is empty) and BoostBuildingProcessWithGold (the reserve, which the game takes
    /// from or gives back to the ruler's purse and spends each day to speed the building). The gold is said as the whole that is to lie there (Dec 25; LieutenantGold.SetAside has the
    /// rules on my purse). Game's thread.
    /// </summary>
    internal static class Projects
    {
        private static string Str(JToken t) => t == null || t.Type == JTokenType.Null || t is JContainer ? null : ((string)t)?.Trim().Trim('[', ']');
        private static double? Num(JToken t) => t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) ? (double?)(double)t : null;
        private static IEnumerable<string> List(JToken t) => t is JArray a ? a.Select(Str).Where(x => !string.IsNullOrEmpty(x)) : Str(t) is string s ? new[] { s } : Enumerable.Empty<string>();

        private static string Name(Building b) => (b.BuildingType.Name?.ToString() ?? b.BuildingType.StringId) + " [" + b.BuildingType.StringId + "]";

        /// <summary>A building of the town by its id or its name.</summary>
        private static Building Find(Town t, string word)
        {
            if (string.IsNullOrEmpty(word)) return null;
            string w = word.Trim().Trim('[', ']');
            return t.Buildings.FirstOrDefault(b => string.Equals(b.BuildingType.StringId, w, StringComparison.OrdinalIgnoreCase))
                   ?? t.Buildings.FirstOrDefault(b => string.Equals(b.BuildingType.Name?.ToString(), w, StringComparison.OrdinalIgnoreCase))
                   ?? t.Buildings.FirstOrDefault(b => Text.Plain(b.BuildingType.Name?.ToString() ?? "").Contains(Text.Plain(w)));
        }

        private static string CanQueue(Building b)
        {
            if (b.BuildingType.IsDailyProject) return Name(b) + " is a daily project (set it with \"daily\")";
            if (b.CurrentLevel >= BuildingType.MaxLevel) return Name(b) + " is at its highest level";
            return null;
        }

        // ontology:begin ruler-gold
        /// <summary>How an order done but for its gold says so.</summary>
        internal const string NoGold = "no gold was set aside";
        private static readonly string[] Works = { "queue", "add", "first", "remove", "daily" }, Gold = { "reserve", "deposit", "withdraw", "keep" };

        /// <summary>The whole amount of gold an order wants to lie at the holding; null when it says none, or says it as gold added or taken out.</summary>
        internal static double? Whole(JObject o) => o == null || Num(o["deposit"]) != null || Num(o["withdraw"]) != null ? null : Num(o["reserve"]);

        /// <summary>What an order written the old way would add to what lies there (from "reserve", when it names one as well, nothing is worked out).</summary>
        internal static double Added(JObject o) => (Num(o["deposit"]) ?? 0) - (Num(o["withdraw"]) ?? 0);

        private static bool SaysGold(JObject o) => Num(o["reserve"]) != null || Num(o["deposit"]) != null || Num(o["withdraw"]) != null;

        /// <summary>Would this order take gold out of the purse (as much is to lie there as does now or more, since the game spends some each day; or the holding is not known)?</summary>
        internal static bool Takes(JObject o)
        {
            if (!SaysGold(o)) return false;
            Town t = Settlement.Find(Str(o["at"]) ?? Str(o["place"]) ?? Str(o["holding"]) ?? "")?.Town;
            return t == null || !(Whole(o) < t.BoostBuildingProcess);
        }

        /// <summary>The order's gold alone, as an order of its own; and the order without it (null: nothing else is in it).</summary>
        internal static JObject GoldOf(JObject o)
        {
            var g = (JObject)o.DeepClone();
            foreach (string k in Works) g.Remove(k);
            return g;
        }
        internal static JObject WithoutGold(JObject o)
        {
            if (Works.All(k => o[k] == null)) return null;
            var w = (JObject)o.DeepClone();
            foreach (string k in Gold) w.Remove(k);
            return w;
        }
        // ontology:end ruler-gold

        /// <summary>The order: queue (replace), add, first, remove, daily, reserve (the whole gold that is to lie there). Null fields are left as they are.</summary>
        public static string Order(AgentChannel.AgentOrder a, JObject o, Settlement s, bool shadow, ref string status)
        {
            if (!GarrisonKeeper.IsOwnClan(s)) return Names.Settlement(s) + " is not your clan's: building orders are for your clan's holdings only";
            Town t = s.Town;
            var queue = t.BuildingsInProgress.ToList();
            var said = new List<string>();
            List<Building> Resolve(IEnumerable<string> words, out string error)
            {
                var list = new List<Building>();
                error = null;
                foreach (string w in words)
                {
                    Building b = Find(t, w);
                    if (b == null) { error = "no building '" + w + "' in " + Names.Settlement(s) + " (lookups/" + s.StringId + ".txt lists them)"; return null; }
                    list.Add(b);
                }
                return list;
            }
            string err;
            if (o["queue"] != null)
            {
                List<Building> q = Resolve(List(o["queue"]), out err);
                if (q == null) return err;
                foreach (Building b in q) if ((err = CanQueue(b)) != null) return err;
                queue = q.Distinct().ToList();
                said.Add("queue now " + (queue.Count > 0 ? string.Join(", then ", queue.Select(Name)) : "empty"));
            }
            if (o["remove"] != null)
            {
                List<Building> r = Resolve(List(o["remove"]), out err);
                if (r == null) return err;
                queue.RemoveAll(r.Contains);
                said.Add("taken out of the queue: " + string.Join(", ", r.Select(Name)));
            }
            if (o["add"] != null)
            {
                List<Building> add = Resolve(List(o["add"]), out err);
                if (add == null) return err;
                foreach (Building b in add) { if ((err = CanQueue(b)) != null) return err; if (!queue.Contains(b)) queue.Add(b); }
                said.Add("added to the queue: " + string.Join(", ", add.Select(Name)));
            }
            if (Str(o["first"]) is string first)
            {
                Building b = Find(t, first);
                if (b == null) return "no building '" + first + "' in " + Names.Settlement(s);
                if ((err = CanQueue(b)) != null) return err;
                queue.Remove(b);
                queue.Insert(0, b);
                said.Add(Name(b) + " first");
            }
            Building daily = null;
            if (Str(o["daily"]) is string dw)
            {
                daily = Find(t, dw);
                if (daily == null) return "no building '" + dw + "' in " + Names.Settlement(s);
                if (!daily.BuildingType.IsDailyProject) return Name(daily) + " is not a daily project; daily projects here: " + string.Join(", ", t.Buildings.Where(b => b.BuildingType.IsDailyProject).Select(Name));
                said.Add("daily project " + Name(daily));
            }
            bool works = said.Count > 0, gold = SaysGold(o);
            if (!works && !gold) return "the projects order changes nothing: give queue, add, first, remove, daily or reserve (the whole gold that is to lie there for building)";
            if (!shadow)
            {
                if (o["queue"] != null || o["remove"] != null || o["add"] != null || o["first"] != null) BuildingHelper.ChangeCurrentBuildingQueue(queue, t);
                if (daily != null) BuildingHelper.ChangeDefaultBuilding(daily, t);
            }
            // ontology:begin ruler-gold
            // the gold last: what else the order says is done whether or not it can be set aside, and nothing after it can make a payment read as refused
            if (gold)
            {
                bool done = LieutenantGold.SetAside(a, s, shadow, out string how);
                if (!done && !works) return NoGold + " at " + Names.Settlement(s) + ": " + how;
                said.Add(done ? how : NoGold + ": " + how);
            }
            // ontology:end ruler-gold
            if (shadow) { status = "checked"; return "valid: " + Names.Settlement(s) + ": " + string.Join("; ", said) + " (shadow mode: not carried out)"; }
            status = "applied";
            Diag.Event("garrison", "projects", new { holding = s.StringId, queue = t.BuildingsInProgress.Select(b => b.BuildingType.StringId).ToList(), daily = t.CurrentDefaultBuilding?.BuildingType.StringId, reserve = t.BoostBuildingProcess });
            string now = "";
            try { GarrisonFacts.Publish(); now = " " + Short(s) + "."; }
            catch (Exception e) { Diag.Error("the holding's pages after a building order", e); }
            return Names.Settlement(s) + ": " + string.Join("; ", said) + "." + now;
        }

        /// <summary>The holding's building in a line: what is being built, the daily project, the reserve.</summary>
        public static string Short(Settlement s)
        {
            Town t = s?.Town;
            if (t == null) return "";
            Building now = t.BuildingsInProgress.Count > 0 ? t.BuildingsInProgress.Peek() : null;
            Building daily = t.CurrentDefaultBuilding;
            var parts = new List<string>();
            if (now != null)
                parts.Add("building " + (now.BuildingType.Name?.ToString() ?? now.BuildingType.StringId) + " to level " + (now.CurrentLevel + 1) + " (" + Math.Round(100 * BuildingHelper.GetProgressOfBuilding(now, t)) + "%, about "
                          + BuildingHelper.GetDaysToComplete(now, t) + " days)" + (t.BuildingsInProgress.Count > 1 ? " and " + (t.BuildingsInProgress.Count - 1) + " more queued" : ""));
            else parts.Add("nothing queued");
            if (daily != null) parts.Add("daily project " + (daily.BuildingType.Name?.ToString() ?? daily.BuildingType.StringId));
            if (t.BoostBuildingProcess > 0) parts.Add(Text.N(t.BoostBuildingProcess) + " gold kept for building");
            return string.Join(", ", parts);
        }

        /// <summary>The holding's buildings in full, for its look-up page.</summary>
        public static string Page(Settlement s)
        {
            Town t = s?.Town;
            if (t == null) return "";
            var sb = new StringBuilder();
            sb.AppendLine("BUILDINGS (your clan's holding: the projects order sets the queue, the daily project and the gold kept for building)");
            sb.AppendLine("- Construction: " + Text.D(t.Construction) + " a day. Gold kept for building: " + Text.N(t.BoostBuildingProcess) + " (spent a little each day to speed the building; your purse holds " + Text.N(Hero.MainHero.Gold) + ").");
            List<Building> queue = t.BuildingsInProgress.ToList();
            if (queue.Count == 0) sb.AppendLine("- The queue is empty: the daily project is worked on.");
            for (int i = 0; i < queue.Count; i++)
            {
                Building b = queue[i];
                sb.AppendLine("- " + (i == 0 ? "Building now: " : "Then: ") + Name(b) + " to level " + (b.CurrentLevel + 1) + ", " + Math.Round(100 * BuildingHelper.GetProgressOfBuilding(b, t)) + "% done"
                              + (i == 0 ? ", about " + BuildingHelper.GetDaysToComplete(b, t) + " days" : "") + ".");
            }
            Building daily = t.CurrentDefaultBuilding;
            sb.AppendLine("- Daily project: " + (daily != null ? Name(daily) : "none") + ". Daily projects here: " + string.Join(", ", t.Buildings.Where(b => b.BuildingType.IsDailyProject).Select(Name)) + ".");
            sb.AppendLine("- Every building (level of " + BuildingType.MaxLevel + ", the next level's cost in construction):");
            foreach (Building b in t.Buildings.Where(b => !b.BuildingType.IsDailyProject))
                sb.AppendLine("  - " + Name(b) + ": level " + b.CurrentLevel + (b.CurrentLevel < BuildingType.MaxLevel ? ", next " + Text.N(b.GetConstructionCost()) : ", at its highest") + (queue.Contains(b) ? ", queued" : "")
                              + (b.BuildingType.Explanation != null ? ". " + Clip(b.BuildingType.GetExplanationAtLevel(Math.Min(BuildingType.MaxLevel, b.CurrentLevel + 1))?.ToString()) : "") + ".");
            return sb.ToString();
        }

        private static string Clip(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\n", " ").Trim().TrimEnd('.');
            return s.Length > 140 ? s.Substring(0, 140) + "..." : s;
        }

        /// <summary>What a projects order does, in words, for the list of a proposal: each field as Order takes it.</summary>
        internal static string Words(OrderFields f)
        {
            JObject o = f.Raw;
            Town t = TaleWorlds.ObjectSystem.MBObjectManager.Instance == null ? null : Settlement.Find(Str(o["at"]) ?? Str(o["place"]) ?? Str(o["holding"]) ?? "")?.Town;
            // a building by its name; one the holding doesn't have, as written
            string Named(string word)
            {
                Building b = t == null ? null : Find(t, word);
                if (b == null && t != null) f.Refuse("it has no building '" + word + "'");
                return b != null ? Name(b) : LieutenantWords.Plain(word);
            }
            string All(string field) => string.Join(", ", List(o[field]).Select(Named));
            bool Written(string field) { if (o[field] == null) return false; f.Take(field); return true; }
            var parts = new List<string>();
            if (Written("queue")) parts.Add(List(o["queue"]).Any() ? "queue " + string.Join(", then ", List(o["queue"]).Select(Named)) : "queue emptied");
            if (Written("remove")) parts.Add("take out " + All("remove"));
            if (Written("add")) parts.Add("add " + All("add"));
            if (Str(o["first"]) is string first) { f.Take("first"); parts.Add(Named(first) + " first"); }
            if (Str(o["daily"]) is string d) { f.Take("daily"); parts.Add("daily project " + Named(d)); }
            // ontology:begin ruler-gold
            if (Whole(o) is double rs)
            {
                f.Take("reserve");
                if (Num(o["keep"]) != null) f.Take("keep");
                parts.Add("have " + rs.ToString("N0", Text.Inv) + " of your own gold lie ready for building in all, keeping at least " + (Num(o["keep"]) ?? Tools.ToolDef.GiftKeep).ToString("N0", Text.Inv) + " in your purse");
            }
            else if (SaysGold(o) && parts.Count == 0) f.Refuse("gold for building is said as the whole amount that is to lie there (reserve)");   // beside works, it is only written in vain
            // ontology:end ruler-gold
            if (parts.Count == 0) f.Refuse("it changes nothing");
            return parts.Count > 0 ? string.Join("; ", parts) : "projects (nothing)";
        }
    }
}
