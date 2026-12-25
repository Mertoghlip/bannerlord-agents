using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;

namespace BannerlordAgents.Garrisons
{
    /// <summary>
    /// What the lieutenant reads of the realm's garrisons (module 0.32.0): YOUR GARRISONS in its report (a line a castle or town), each holding's look-up page
    /// with the plan in force and its numbers in full (and the buildings of the ruler's clan's), and lookups/garrisons.txt with the templates, the defaults,
    /// every holding's own plan, what the keeper did lately and what each setting means. Made on the game's thread every few hours, after each order and after
    /// each day's keeping; read on the helper's thread as made (one object swapped in whole).
    /// </summary>
    internal static class GarrisonFacts
    {
        private sealed class Published
        {
            public string Realm, Section, BookPage;
            public Dictionary<string, string> Pages;
        }

        private static volatile Published _now;

        /// <summary>The report's YOUR GARRISONS for this realm (null: the keeper is off, or another realm's).</summary>
        public static string SectionFor(string realm) { Published p = _now; return p != null && p.Realm == realm ? p.Section : null; }
        public static string PageFor(string realm, string holding) { Published p = _now; return p != null && p.Realm == realm && p.Pages.TryGetValue(holding, out string t) ? t : null; }
        public static string BookPageFor(string realm) { Published p = _now; return p != null && p.Realm == realm ? p.BookPage : null; }

        /// <summary>Game's thread: every fact made again from the game as it stands.</summary>
        public static void Publish()
        {
            try
            {
                Kingdom realm = GarrisonKeeper.Realm;
                if (realm == null) { _now = null; return; }
                List<Settlement> forts = realm.Settlements.Where(s => s != null && s.IsFortification && s.Town != null)
                                              .OrderBy(s => GarrisonKeeper.IsOwnClan(s) ? 0 : 1).ThenBy(s => Names.Settlement(s), StringComparer.Ordinal).ToList();
                var pages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var sb = new StringBuilder();
                GarrisonBook book = GarrisonKeeper.Book;
                sb.AppendLine("(Garrison plans: your lieutenant's garrison orders set them; the keeper holds each holding to its plan every day. Each holding's page, lookups/<id>.txt, has its plan and numbers in full; lookups/garrisons.txt the templates and what each setting means. Food and gold are a day.)");
                sb.AppendLine("- Templates: " + (book.Templates.Count > 0 ? string.Join("; ", book.Templates.Select(kv => "'" + kv.Key + "' (" + kv.Value.Short(GarrisonOrders.HoldingName) + ")")) : "none")
                              + ". Vassals' holdings take " + (book.ForVassals != null ? "'" + book.ForVassals + "'" : "no template") + "; your clan's take " + (book.ForClan != null ? "'" + book.ForClan + "'" : "no template") + ".");
                foreach (Settlement s in forts)
                {
                    sb.AppendLine("- " + LineFor(s));
                    pages[s.StringId] = PageFor(s);
                }
                List<string> recent = GarrisonKeeper.Recent.Skip(Math.Max(0, GarrisonKeeper.Recent.Count - 6)).ToList();
                if (recent.Count > 0) sb.AppendLine("- The keeper lately: " + string.Join(" ", recent));
                _now = new Published { Realm = realm.StringId, Section = sb.ToString().TrimEnd(), Pages = pages, BookPage = BookPage(realm) };
            }
            catch (Exception e) { Diag.Error("the garrison facts", e); }
        }

        /// <summary>The most troop kinds a holding's page lists one by one.</summary>
        private const int MaxKinds = 250;

        private static string Signed(double v) => (v >= 0 ? "+" : "") + v.ToString("0.0", Text.Inv);
        private static string SignedN(double v) => (v >= 0 ? "+" : "") + Text.N((int)Math.Round(v));

        /// <summary>A holding's garrison in one line: who holds it, its garrison and target, its plan, food and gold, who takes from it, its parties out.</summary>
        public static string LineFor(Settlement s)
        {
            Planned p = GarrisonKeeper.PlanAt(s);
            HoldingNumbers n = p?.Numbers ?? GarrisonKeeper.Numbers(s, false);
            Town t = s.Town;
            bool own = GarrisonKeeper.IsOwnClan(s);
            var parts = new List<string>();
            parts.Add(Names.Settlement(s) + " [" + s.StringId + "], " + (own ? "your clan's" : (s.OwnerClan?.Name?.ToString() ?? "?") + "'s") + (s.IsUnderSiege ? ", UNDER SIEGE" : ""));
            parts.Add("garrison " + Text.N(n.Garrison) + (p?.Target != null ? " of target " + Text.N(p.Target.Value) + (p.Target == 0 && GarrisonMath.NoRecruits(p.Plan, n) != null ? " (takes no recruits from its villages)" : "") : ""));
            if (p != null) parts.Add((p.Plan.Word("role") is string role ? role + ", " : "") + "plan: " + p.Source);
            else parts.Add("no plan");
            // 0.32.1: the game's own day's change, its market's food included, beside the change without it (0.32.0 showed only the plan's count, market left out)
            double foodNow = t.FoodChange, noMarket = t.FoodChangeWithoutMarketStocks;
            parts.Add(Signed(foodNow) + " food (" + Signed(noMarket) + " without its market; stores " + Text.N((int)t.FoodStocks) + " of " + Text.N(t.FoodStocksUpperLimit()) + (t.FoodStocks <= 0 && foodNow < 0 ? ", STARVING" : "") + ")");
            int wages = t.GarrisonParty?.TotalWage ?? 0;
            parts.Add(SignedN(n.Income - n.OtherCosts - wages) + " gold after its garrison (" + Text.N(wages) + " wages)");
            if (p != null)
            {
                bool? draw = p.Plan.Switch("draw");
                if (draw == true) parts.Add("its clan's lords take down to " + PlanFields.Plain(p.Plan.Number("draw_floor") ?? 0) + (p.Plan.Number("draw_max") is double m && m > 0 ? ", at most " + PlanFields.Plain(m) + " a visit" : ""));
                else if (draw == false) parts.Add("no lord takes from it");
                List<string> to = p.Plan.Holdings("send_to");
                if (to.Count > 0) parts.Add("sends above target to " + string.Join(" and ", to.Select(GarrisonOrders.HoldingName)));
            }
            int drawn = GarrisonKeeper.DrawnAt(s.StringId);
            if (drawn > 0) parts.Add("lords took " + drawn + " today");
            // 0.32.1: the misfits (only where the holding has a troop list) and what its dismiss rule took today
            List<TroopFacts> facts = GarrisonKeeper.FactsOf(s, out _);
            int misfits = facts.Where(x => x.Misfit == true).Sum(x => x.Men);
            if (misfits > 0) parts.Add(Text.N(misfits) + " misfits (troops never trained into one on its troop list)");
            if (p?.Plan.Rule("dismiss") is string rule) parts.Add(DismissRule.Nobody(rule) ? "dismisses nobody" : "dismisses by \"" + rule + "\"");
            if (GarrisonKeeper.Book.WaitingRule(s.StringId, own) is string waits) parts.Add("its template's rule \"" + waits + "\" dismisses men here from the next day's keeping");
            if (GarrisonKeeper.Book.HeldBack(s.StringId, own, GarrisonOrders.HoldingName) is string held) parts.Add("new: its plan would " + held + ", but not until an order speaks of that");
            int dismissed = GarrisonKeeper.DismissedAt(s.StringId);
            if (dismissed > 0) parts.Add("dismissed " + Text.N(dismissed) + " today");
            MobileParty guards = IgLink.GuardsOf(s);
            if (guards != null) parts.Add("guard party " + (IgLink.GuardsDoing(s) ?? "out") + " (" + guards.MemberRoster.TotalManCount + " men)");
            MobileParty rec = IgLink.RecruiterOf(s);
            if (rec != null) parts.Add("recruiter out (" + rec.MemberRoster.TotalManCount + " men)");
            int coming = IgLink.Transfers().Where(kv => kv.Value == s).Sum(kv => kv.Key.MemberRoster.TotalManCount);
            if (coming > 0) parts.Add(coming + " men on the way in");
            if (IgLink.HasTransfer(s)) parts.Add("a transfer party of its own on the way out");
            if (own) parts.Add(Projects.Short(s));
            return string.Join("; ", parts.Where(x => !string.IsNullOrEmpty(x))) + ".";
        }

        /// <summary>A holding's garrison in full, for its look-up page.</summary>
        private static string PageFor(Settlement s)
        {
            var sb = new StringBuilder();
            Planned p = GarrisonKeeper.PlanAt(s);
            HoldingNumbers n = p?.Numbers ?? GarrisonKeeper.Numbers(s, false);
            Town t = s.Town;
            bool own = GarrisonKeeper.IsOwnClan(s);
            MobileParty g = t.GarrisonParty;
            sb.AppendLine();
            sb.AppendLine("GARRISON (" + (own ? "your clan's holding" : "held by " + (s.OwnerClan?.Name?.ToString() ?? "?") + ", a vassal clan") + "; your lieutenant's garrison orders set its plan)");
            if (p == null) sb.AppendLine("- No plan: the garrison mod's " + (own ? "own settings for it" : "settings shared by every computer-held holding") + ", the game's and the fixes mod's rules for lords taking troops.");
            else
            {
                sb.AppendLine("- Plan in force: " + p.Source + ".");
                sb.AppendLine("- Size target: " + (p.Target.HasValue ? Text.N(p.Target.Value) + " (" + (p.Why ?? "") + ")" : "none (the plan sets none)") + ".");
                sb.AppendLine("- Its settings: " + string.Join("; ", PlanFields.All.Where(f => p.Plan.Has(f.Name)).Select(f => f.Name + " " + GarrisonPlan.ValueWords(f, p.Plan.Values[f.Name], GarrisonOrders.HoldingName)
                                                                                                    + (GarrisonKeeper.Book.SourceOf(s.StringId, own, f.Name) == "own" ? " (its own)" : ""))) + ".");
            }
            if (p != null && GarrisonKeeper.Book.WaitingRule(s.StringId, own) is string waits) sb.AppendLine("- Dismissing: its own setting was cleared, so its template's rule \"" + waits + "\" dismisses men here from the next day's keeping on.");
            if (p != null && GarrisonKeeper.Book.HeldBack(s.StringId, own, GarrisonOrders.HoldingName) is string held) sb.AppendLine("- New here: its plan would " + held + ". It does not until an order at it speaks of that (dismiss, send_to, list_only) or gives it a template (\"use\"; \"default\" takes the default as it is).");
            double garrisonEats = n.Garrison / n.MenPerFood;
            sb.AppendLine("- Garrison " + Text.N(n.Garrison) + (g != null ? " (" + Text.N(g.MemberRoster.TotalHealthyCount) + " fit, " + Text.N(g.MemberRoster.TotalWounded) + " wounded)" : "") + ", militia " + Text.N((int)t.Militia) + ".");
            sb.AppendLine("- Food a day by the game's count: " + Signed(t.FoodChange) + " with the food sold in its market, " + Signed(t.FoodChangeWithoutMarketStocks) + " without it.");
            sb.AppendLine("- Food a day for the size target: " + Signed(n.FoodBefore) + " before the garrison eats" + (p?.Plan.Switch("food_market") == true ? " (market food counted)" : " (market food not counted)") + ", the garrison eats " + garrisonEats.ToString("0.0", Text.Inv)
                          + " (1 a day for every " + PlanFields.Plain(n.MenPerFood) + " men), so " + Signed(n.FoodBefore - garrisonEats) + ". Stores " + Text.N((int)t.FoodStocks) + " of " + Text.N(t.FoodStocksUpperLimit()) + ". Prosperity " + Text.N((int)t.Prosperity) + " (" + Signed(t.ProsperityChange) + " a day), loyalty " + Text.N((int)t.Loyalty) + " (" + Signed(t.LoyaltyChange) + " a day).");
            int wages = g?.TotalWage ?? 0;
            sb.AppendLine("- Gold a day to " + (s.OwnerClan?.Name?.ToString() ?? "its clan") + ": " + SignedN(n.Income) + " from it and its villages (tax, tariffs, projects, villages), its garrison's wages " + Text.N(wages)
                          + (n.Garrison > 0 ? " (" + n.WagePerMan.ToString("0.00", Text.Inv) + " a man)" : "") + ", the garrison mod's recruiting and training about " + Text.N((int)Math.Round(n.OtherCosts))
                          + ": " + SignedN(n.Income - n.OtherCosts - wages) + ". " + (s.OwnerClan?.Name?.ToString() ?? "Its clan") + " holds " + Text.N(s.OwnerClan?.Gold ?? 0) + " gold"
                          + (!own && (s.OwnerClan?.Gold ?? 0) < 8000 ? " (under 8,000: the game stops paying a computer clan's garrisons then, and unpaid garrisons desert)" : "") + ".");
            if (g != null)
            {
                List<TroopCount> troops = GarrisonKeeper.TroopsOf(g, IgLink.TroopList(GarrisonKeeper.SettingsFor(s)));
                if (troops.Count > 0)
                {
                    var byTier = troops.GroupBy(x => x.Tier).OrderBy(x => x.Key).Select(x => "tier " + x.Key + " " + Text.N(x.Sum(y => y.Number)));
                    int all = Math.Max(1, troops.Sum(x => x.Number));
                    sb.AppendLine("- Its troops by tier: " + string.Join(", ", byTier) + "; mounted " + Math.Round(100.0 * troops.Where(x => x.Mounted).Sum(x => x.Number) / all) + "%, ranged "
                                  + Math.Round(100.0 * troops.Where(x => x.Ranged && !x.Mounted).Sum(x => x.Number) / all) + "%.");
                    // 0.32.1: every kind (the misfits marked), not the largest 25
                    Dictionary<string, TroopFacts> facts = GarrisonKeeper.FactsOf(s, out HoldFacts hold).ToDictionary(x => x.Id, StringComparer.Ordinal);
                    bool hasList = facts.Values.Any(x => x.ToList.HasValue);
                    sb.AppendLine("- Its troops, every kind (id: men" + (hasList ? "; * marks a misfit: not on its troop list and never trained into a troop on it" : "") + "): "
                                  + string.Join(", ", troops.OrderByDescending(x => x.Number).ThenBy(x => x.Id, StringComparer.Ordinal).Take(MaxKinds)
                                                            .Select(x => x.Id + ": " + x.Number + (facts.TryGetValue(x.Id, out TroopFacts f) && f.Misfit == true ? "*" : "")))
                                  + (troops.Count > MaxKinds ? ", and " + (troops.Count - MaxKinds) + " kinds more (" + Text.N(troops.OrderByDescending(x => x.Number).ThenBy(x => x.Id, StringComparer.Ordinal).Skip(MaxKinds).Sum(x => x.Number)) + " men)" : "") + ".");
                    if (hasList)
                    {
                        List<TroopFacts> mis = facts.Values.Where(x => x.Misfit == true).ToList();
                        sb.AppendLine("- Misfits: " + (mis.Count > 0 ? Text.N(mis.Sum(x => x.Men)) + " men of " + mis.Count + " kinds (" + Text.N(mis.Sum(x => x.Wounded)) + " wounded), tiers "
                                                                       + string.Join(", ", mis.GroupBy(x => x.Tier).OrderBy(x => x.Key).Select(x => x.Key + ": " + x.Sum(y => y.Men))) : "none") + ".");
                    }
                    else sb.AppendLine("- Misfits: not known (it has no troop list to measure them by).");
                    string rule = p?.Plan.Rule("dismiss");
                    if (rule != null && DismissRule.Check(rule, out BannerlordAgents.Tools.Expr e) == null)
                    {
                        double floor = p.Plan.Number("dismiss_floor") ?? 0;
                        List<KeyValuePair<string, int>> would = DismissRule.Dismissals(facts.Values.ToList(), e, hold, floor, out string err);
                        sb.AppendLine("- Its dismiss rule \"" + rule + "\" (floor " + PlanFields.Plain(floor) + "): " + (would.Count > 0 ? "would dismiss " + Text.N(would.Sum(kv => kv.Value)) + " men of " + would.Count + " kinds now" : "dismisses no one now")
                                      + (GarrisonKeeper.DismissedAt(s.StringId) is int today && today > 0 ? "; dismissed " + Text.N(today) + " today" : "") + (err != null ? "; it fails on " + err : "") + ".");
                    }
                }
            }
            object ig = GarrisonKeeper.SettingsFor(s);
            Dictionary<string, int> list = IgLink.TroopList(ig);
            if (list.Count > 0)
            {
                Dictionary<string, int> have = g != null ? GarrisonKeeper.TroopsOf(g, null).ToDictionary(x => x.Id, x => x.Number, StringComparer.Ordinal) : new Dictionary<string, int>();
                sb.AppendLine("- Troop list (" + list.Count + " kinds, " + Text.N(list.Values.Sum()) + " men; what it has): " + string.Join(", ", list.Take(30).Select(kv => kv.Key + " " + kv.Value + " (" + (have.TryGetValue(kv.Key, out int h) ? h : 0) + ")"))
                              + (list.Count > 30 ? ", and " + (list.Count - 30) + " more" : "") + ".");
            }
            if (ig != null)
            {
                string On(string prop) => IgLink.Get(ig, prop) is bool b ? (b ? "on" : "off") : "?";
                sb.AppendLine("- The garrison mod now: recruits " + On("EnableRecruitFromRegion") + " up to " + (IgLink.Get(ig, "MaxRecruitThreshold") ?? "?") + " (elites only " + On("RecruitOnlyEliteUnits") + ", by the list " + On("RecruitmentFollowsTemplate")
                              + "), prisoners join " + On("EnablePrisonerRecruitment") + ", trains " + On("EnableTraining") + " up to tier " + (IgLink.Get(ig, "MaxUpgradeTier") ?? "?") + ", off-list dismissed " + On("AutoRemoveNonTemplateTroops")
                              + ", guards out by themselves " + On("GuardsAutoSpawn") + " (above " + (IgLink.Get(ig, "GuardsAutoSpawnThreshold") ?? "?") + ", " + (IgLink.Get(ig, "GuardsAutoSpawnSize") ?? "?") + " men), guards when a village is raided "
                              + On("GuardsAutoSpawnToDefend") + ", recruiter by itself " + On("RecruiterAutoSpawn") + ".");
            }
            if (IgLink.Costs(t, out double wr, out double wt, out int rToday, out int uToday))
                sb.AppendLine("- The garrison mod's log: " + rToday + " recruits and " + uToday + " promotions today; this week's costs: recruiting " + Text.N((int)wr) + ", training " + Text.N((int)wt) + ".");
            int drawn = GarrisonKeeper.DrawnAt(s.StringId);
            if (drawn > 0) sb.AppendLine("- Lords took " + drawn + " men from it today by your rule.");
            MobileParty guards = IgLink.GuardsOf(s);
            sb.AppendLine("- Guard party: " + (guards != null ? (IgLink.GuardsDoing(s) ?? "out") + ", " + guards.MemberRoster.TotalManCount + " men" : "none out") + ". Recruiter: "
                          + (IgLink.RecruiterOf(s) is MobileParty r ? "out, " + r.MemberRoster.TotalManCount + " men" : "none out") + ".");
            if (own) sb.Append(Projects.Page(s));
            return sb.ToString();
        }

        private static string BookPage(Kingdom realm)
        {
            GarrisonBook book = GarrisonKeeper.Book;
            var sb = new StringBuilder();
            sb.AppendLine("The garrison plans of " + Names.Faction(realm) + ", as of " + Text.When(CampaignTime.Now.ToHours) + ".");
            sb.AppendLine("Defaults: vassals' holdings take " + (book.ForVassals != null ? "'" + book.ForVassals + "'" : "no template") + "; your clan's take " + (book.ForClan != null ? "'" + book.ForClan + "'" : "no template") + ".");
            sb.AppendLine("TEMPLATES");
            if (book.Templates.Count == 0) sb.AppendLine("- none");
            List<KeyValuePair<string, bool>> holdings = realm.Settlements.Where(s => s.IsFortification && s.Town != null).Select(s => new KeyValuePair<string, bool>(s.StringId, GarrisonKeeper.IsOwnClan(s))).ToList();
            foreach (KeyValuePair<string, GarrisonPlan> kv in book.Templates)
            {
                List<string> takers = book.TakersOf(kv.Key, holdings);
                sb.AppendLine("- '" + kv.Key + "': " + kv.Value.Short(GarrisonOrders.HoldingName) + ". Taken by: " + (takers.Count > 0 ? string.Join(", ", takers.Select(GarrisonOrders.HoldingName)) : "no holding") + ".");
            }
            sb.AppendLine("HOLDINGS' OWN PLANS");
            if (book.Holdings.Count == 0) sb.AppendLine("- none");
            foreach (KeyValuePair<string, HoldingPlan> kv in book.Holdings)
                sb.AppendLine("- " + GarrisonOrders.HoldingName(kv.Key) + " [" + kv.Key + "]: " + (kv.Value.Off ? "no plan here (off)" : (kv.Value.Use != null ? "template '" + kv.Value.Use + "', " : "") + kv.Value.Own.Short(GarrisonOrders.HoldingName)) + ".");
            sb.AppendLine("WHAT THE KEEPER DID LATELY");
            if (GarrisonKeeper.Recent.Count == 0) sb.AppendLine("- nothing yet");
            foreach (string l in GarrisonKeeper.Recent.Skip(Math.Max(0, GarrisonKeeper.Recent.Count - 25))) sb.AppendLine("- " + l);
            sb.AppendLine("WHAT EACH SETTING MEANS");
            sb.Append(PlanFields.Help());
            return sb.ToString();
        }
    }
}
