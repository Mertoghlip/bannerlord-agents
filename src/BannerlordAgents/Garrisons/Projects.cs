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
    /// from or gives back to the ruler's purse and spends each day to speed the building). Game's thread.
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

        /// <summary>The order: queue (replace), add, first, remove, daily, deposit, withdraw, reserve. Null fields are left as they are.</summary>
        public static string Order(JObject o, Settlement s, bool shadow, ref string status)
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
            int reserve = t.BoostBuildingProcess, newReserve = reserve;
            if (Num(o["reserve"]) is double r0) newReserve = (int)Math.Round(r0);
            if (Num(o["deposit"]) is double d0) newReserve += (int)Math.Round(d0);
            if (Num(o["withdraw"]) is double w0) newReserve -= (int)Math.Round(w0);
            if (newReserve < 0) return "the reserve holds " + Text.N(reserve) + " gold, so that much at most can be taken out";
            if (newReserve - reserve > Hero.MainHero.Gold) return "your purse holds " + Text.N(Hero.MainHero.Gold) + " gold, short of the " + Text.N(newReserve - reserve) + " to put in";
            if (newReserve != reserve) said.Add("gold kept for building " + Text.N(reserve) + " to " + Text.N(newReserve) + (newReserve > reserve ? " (from your purse)" : " (back to your purse)"));
            if (said.Count == 0) return "the projects order changes nothing: give queue, add, first, remove, daily, deposit, withdraw or reserve";
            if (shadow) { status = "checked"; return "valid: " + Names.Settlement(s) + ": " + string.Join("; ", said) + " (shadow mode: not carried out)"; }
            if (o["queue"] != null || o["remove"] != null || o["add"] != null || o["first"] != null) BuildingHelper.ChangeCurrentBuildingQueue(queue, t);
            if (daily != null) BuildingHelper.ChangeDefaultBuilding(daily, t);
            if (newReserve != reserve) BuildingHelper.BoostBuildingProcessWithGold(newReserve, t);
            Diag.Event("garrison", "projects", new { holding = s.StringId, queue = t.BuildingsInProgress.Select(b => b.BuildingType.StringId).ToList(), daily = t.CurrentDefaultBuilding?.BuildingType.StringId, reserve = t.BoostBuildingProcess });
            status = "applied";
            GarrisonFacts.Publish();
            return Names.Settlement(s) + ": " + string.Join("; ", said) + ". " + Short(s) + ".";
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

        /// <summary>A projects order in words, for the proposal box.</summary>
        public static string Words(JObject o)
        {
            var parts = new List<string>();
            if (o["queue"] != null) parts.Add("queue " + string.Join(", then ", List(o["queue"])));
            if (o["add"] != null) parts.Add("add " + string.Join(", ", List(o["add"])));
            if (Str(o["first"]) is string f) parts.Add(f + " first");
            if (o["remove"] != null) parts.Add("take out " + string.Join(", ", List(o["remove"])));
            if (Str(o["daily"]) is string d) parts.Add("daily project " + d);
            if (Num(o["deposit"]) is double dep) parts.Add("put " + Text.N((int)dep) + " gold into building");
            if (Num(o["withdraw"]) is double wd) parts.Add("take " + Text.N((int)wd) + " gold back from building");
            if (Num(o["reserve"]) is double rs) parts.Add("keep " + Text.N((int)rs) + " gold for building");
            return parts.Count > 0 ? string.Join("; ", parts) : "projects (nothing)";
        }
    }
}
