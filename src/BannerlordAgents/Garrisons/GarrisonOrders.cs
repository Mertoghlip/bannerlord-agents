using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.ObjectSystem;

namespace BannerlordAgents.Garrisons
{
    /// <summary>
    /// The lieutenant's garrison and holding orders (module 0.32.0, docs/GARRISONS.md): they name a holding, not a lord, and only the ruler's lieutenant may give
    /// them (on the ruler's word, through the same door as every order: Orders.Issue). Since Dec 25 that means an order its answer handed in (NotGiven): until then any agent's order of a
    /// realm with a lieutenant passed, and any agent's at all as a lord's next order, though the templates are the ruler's.
    /// - garrison_template: a named template's settings set, cleared or the template dropped;
    /// - garrison_defaults: the template every vassal's holding takes, and the one every holding of the ruler's clan takes;
    /// - garrison_plan: a holding's own plan: the template it takes, its own settings over it, or no plan at all here;
    /// - garrison_party: a guard party out (patrol or escort), sent another way or home; a recruiter out or home; a transfer of men to another holding; men
    ///   dismissed now, by a dismiss rule or by the troops named (0.32.1);
    /// - projects: the ruler's own clan's holdings only: the building queue, the daily project, the gold kept for building (Projects).
    /// Game's thread.
    /// </summary>
    internal static class GarrisonOrders
    {
        public static readonly HashSet<string> Verbs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "garrison_plan", "garrison_template", "garrison_defaults", "garrison_party", "projects" };

        public static bool IsVerb(string verb) => verb != null && Verbs.Contains(verb.Trim());

        private static readonly string[] PickWords = { "mix", "best", "worst", "list", "off_list", "infantry", "ranged", "cavalry" };

        private static string Str(JToken t) => t == null || t.Type == JTokenType.Null || t is JContainer ? null : ((string)t)?.Trim().Trim('[', ']');
        private static double? Num(JToken t) => t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) ? (double?)(double)t : null;
        private static bool? Bool(JToken t) => t != null && t.Type == JTokenType.Boolean ? (bool?)(bool)t : null;
        private static IEnumerable<string> List(JToken t) => t is JArray a ? a.Select(Str).Where(x => !string.IsNullOrEmpty(x)) : Str(t) is string s ? s.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0) : Enumerable.Empty<string>();

        /// <summary>Why such an order is no lord's next order (then), and has none.</summary>
        internal const string Alone = "an order for a holding stands by itself in the answer, beside the lords' orders";

        /// <summary>Why this garrison order is not to be carried out, by whose it is; null for one my lieutenant's answer to my words handed in (plans.who-orders, plans.orders-alone).</summary>
        internal static string NotGiven(AgentChannel.AgentOrder a, Kingdom realm)
        {
            if (Lieutenant.HandedIn(a)) return null;
            string verb = a.Do.Trim();
            Diag.Count("order:garrison order not the lieutenant's");
            return a.File == "then" && Lieutenant.IsRealm(realm.StringId) ? verb + " was not given: " + Alone : verb + " is only for the ruler's lieutenant, in an answer to its ruler";
        }

        /// <summary>What an order as written is to do.</summary>
        internal static string VerbOf(JObject o) => Str(o?["do"] ?? o?["order"] ?? o?["verb"]);

        /// <summary>
        /// An order of my lieutenant's without what can't be chained to it (plans.orders-alone): a garrison order among its next ones (then), with what comes after that, or the next one of a
        /// garrison order. next: what was left out; null for an order that has none, which comes back as it is.
        /// </summary>
        internal static JObject Apart(JObject o, out JObject next)
        {
            next = null;
            int kept = 0;
            for (JObject at = o; next == null && at["then"] is JObject then; at = then, kept++)
                if (IsVerb(VerbOf(at)) || IsVerb(VerbOf(then))) next = then;
            if (next == null) return o;
            var rest = (JObject)o.DeepClone();
            JObject last = rest;
            for (int i = 1; i < kept; i++) last = (JObject)last["then"];
            last.Remove("then");
            return rest;
        }

        /// <summary>One order of the lieutenant's. Sets status: applied, checked (shadow) or refused.</summary>
        public static string Issue(AgentChannel.AgentOrder a, Kingdom realm, bool shadow, bool live, ref string status)
        {
            string verb = (a.Do ?? "").Trim().ToLowerInvariant();
            JObject o = a.Raw ?? new JObject();
            if (!shadow && !live) return "the ruler's lieutenant is not in command (switched off or watching only)";
            if (verb != "projects")
            {
                if (!IgLink.Ready) return "Improved Garrisons cannot be reached (" + IgLink.Why + ")";
                if (!Settings.Garrisons) return "the garrison orders are switched off (settings.txt's garrisons)";
            }
            switch (verb)
            {
                case "garrison_template": return Template(o, realm, shadow, ref status);
                case "garrison_defaults": return Defaults(o, realm, shadow, ref status);
                case "garrison_plan": return Plan(a, o, realm, shadow, ref status);
                case "garrison_party": return Party(a, o, realm, shadow, ref status);
                case "projects":
                    Settlement s = Holding(a, o, realm, out string err);
                    if (s == null) return err;
                    return Projects.Order(a, o, s, shadow, ref status);
            }
            return "'" + verb + "' is not a garrison order";
        }

        /// <summary>The holding an order names ("at", or "holding"): a castle or town of the realm.</summary>
        internal static Settlement Holding(AgentChannel.AgentOrder a, JObject o, Kingdom realm, out string error)
        {
            string id = a.At ?? Str(o["holding"]);
            error = null;
            if (string.IsNullOrEmpty(id)) { error = "the order names no holding (\"at\": \"<holding id>\")"; return null; }
            Settlement s = Settlement.Find(id) ?? Orders.SettlementFor(id, out error);
            if (s == null) { error = error ?? "no holding '" + id + "'"; return null; }
            if (!s.IsFortification || s.Town == null) { error = Names.Settlement(s) + " is not a castle or town"; return null; }
            if (s.MapFaction != realm) { error = Names.Settlement(s) + " is not a holding of " + Names.Faction(realm); return null; }
            return s;
        }

        /// <summary>The realm's castles and towns, each with whether it is the ruler's clan's.</summary>
        private static List<KeyValuePair<string, bool>> RealmHoldings(Kingdom realm)
            => realm.Settlements.Where(s => s != null && s.IsFortification && s.Town != null).Select(s => new KeyValuePair<string, bool>(s.StringId, GarrisonKeeper.IsOwnClan(s))).ToList();

        /// <summary>A plan's settings checked against the game: its troops are troops, its send_to holdings are castles or towns, its recruiters' people is a people.</summary>
        private static string CheckInGame(GarrisonPlan p)
        {
            var wrong = new List<string>();
            Dictionary<string, int> troops = p.Troops("troops");
            if (troops != null)
                foreach (string id in troops.Keys)
                {
                    CharacterObject c = MBObjectManager.Instance.GetObject<CharacterObject>(id);
                    if (c == null || c.IsHero) wrong.Add("troops: '" + id + "' is not a troop");
                }
            foreach (string id in p.Holdings("send_to"))
            {
                Settlement s = Settlement.Find(id);
                if (s == null || !s.IsFortification) wrong.Add("send_to: '" + id + "' is not a castle or town");
            }
            string culture = p.Word("recruiter_culture");
            if (culture != null && MBObjectManager.Instance.GetObject<CultureObject>(culture) == null) wrong.Add("recruiter_culture: '" + culture + "' is not a people");
            return wrong.Count > 0 ? string.Join("; ", wrong) : null;
        }

        /// <summary>Its settings changed: clear first, then set (null: good).</summary>
        private static string Change(GarrisonPlan p, JObject o)
        {
            string e = p.Clear(List(o["clear"]));
            if (e != null) return e;
            JObject set = o["set"] as JObject;
            if (set == null)
            {
                // the settings may also stand at the order's top level
                set = new JObject();
                foreach (JProperty x in o.Properties()) if (PlanFields.Find(x.Name) != null) set[x.Name] = x.Value;
            }
            return p.Set(set) ?? CheckInGame(p);
        }

        /// <summary>The settings an order clears: named in "clear", or set to null.</summary>
        internal static List<string> Cleared(JObject o)
            => List(o["clear"]).Concat(((o["set"] as JObject) ?? o).Properties().Where(x => x.Value == null || x.Value.Type == JTokenType.Null).Select(x => x.Name).Where(x => PlanFields.Find(x) != null)).ToList();

        /// <summary>Does an order speak of a holding's plan as a whole: does it name a template (or none, or the default), or switch the plan off or on again?</summary>
        internal static bool OfTheWhole(JObject o, bool wasOff) => !string.IsNullOrWhiteSpace(Str(o["use"])) || (Bool(o["off"]) is bool off && off != wasOff);

        /// <summary>The settings an order speaks of: those it sets and those it clears.</summary>
        internal static List<string> SpeaksOf(JObject o)
            => Cleared(o).Concat(((o["set"] as JObject) ?? o).Properties().Select(x => x.Name)).Select(PlanFields.Find).Where(f => f != null).Select(f => f.Name).Distinct().ToList();

        private static string Did(List<string> did) => did.Count > 0 ? " The keeper at once: " + string.Join("; ", did) + "." : "";

        private static string Template(JObject o, Kingdom realm, bool shadow, ref string status)
        {
            string name = Str(o["name"]);
            if (string.IsNullOrEmpty(name)) return "garrison_template needs \"name\"";
            if (string.Equals(name, "none", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "default", StringComparison.OrdinalIgnoreCase)) return "'" + name + "' cannot be a template's name";
            GarrisonBook book = GarrisonKeeper.Book;
            List<string> takers = book.TakersOf(name, RealmHoldings(realm));
            if (Bool(o["drop"]) == true)
            {
                if (!book.Templates.ContainsKey(name)) return "there is no template '" + name + "'";
                if (shadow) { status = "checked"; return "valid: template '" + name + "' would be dropped (shadow mode: not carried out)"; }
                book.Templates.Remove(name);
                if (string.Equals(book.ForVassals, name, StringComparison.OrdinalIgnoreCase)) book.ForVassals = null;
                if (string.Equals(book.ForClan, name, StringComparison.OrdinalIgnoreCase)) book.ForClan = null;
                foreach (HoldingPlan h in book.Holdings.Values.Where(h => string.Equals(h.Use, name, StringComparison.OrdinalIgnoreCase))) h.Use = null;
                List<string> did0 = GarrisonKeeper.Keep(takers);
                GarrisonFacts.Publish();
                status = "applied";
                return "Template '" + name + "' dropped" + (takers.Count > 0 ? "; " + takers.Count + " holdings that took it keep only their own settings, or their kind's default" : "") + "." + Did(did0);
            }
            GarrisonPlan p = book.Templates.TryGetValue(name, out GarrisonPlan had) ? had.Clone() : new GarrisonPlan();
            string err = Change(p, o);
            if (err != null) return "template '" + name + "': " + err;
            if (shadow) { status = "checked"; return "valid: template '" + name + "' would be " + p.Short() + " (shadow mode: not carried out)"; }
            book.Templates[name] = p;
            List<string> did = GarrisonKeeper.Keep(takers);
            GarrisonFacts.Publish();
            status = "applied";
            return "Template '" + name + "' " + (had == null ? "made" : "changed") + ": " + p.Short(HoldingName) + ". "
                   + (takers.Count > 0 ? "Holdings taking it: " + string.Join(", ", takers.Select(HoldingName)) + "." : "No holding takes it yet (garrison_defaults, or a holding's own \"use\").") + Did(did);
        }

        private static string Defaults(JObject o, Kingdom realm, bool shadow, ref string status)
        {
            GarrisonBook book = GarrisonKeeper.Book;
            string vassals = Str(o["vassals"]), clan = Str(o["clan"]);
            if (vassals == null && clan == null) return "garrison_defaults needs \"vassals\" or \"clan\" (a template's name, or \"none\")";
            foreach (string t in new[] { vassals, clan })
                if (t != null && !string.Equals(t, "none", StringComparison.OrdinalIgnoreCase) && !book.Templates.ContainsKey(t)) return "there is no template '" + t + "' (make it with garrison_template first)";
            if (shadow) { status = "checked"; return "valid: the defaults would change (shadow mode: not carried out)"; }
            string Name(string t) => t == null ? null : string.Equals(t, "none", StringComparison.OrdinalIgnoreCase) ? null : book.Templates.Keys.First(k => string.Equals(k, t, StringComparison.OrdinalIgnoreCase));
            if (vassals != null) book.ForVassals = Name(vassals);
            if (clan != null) book.ForClan = Name(clan);
            List<string> did = GarrisonKeeper.Keep(null);
            GarrisonFacts.Publish();
            status = "applied";
            return "Defaults now: vassals' holdings take " + (book.ForVassals != null ? "'" + book.ForVassals + "'" : "no template") + ", your clan's take " + (book.ForClan != null ? "'" + book.ForClan + "'" : "no template")
                   + " (a holding's own plan wins). " + GarrisonKeeper.All.Count() + " holdings have a plan in force." + Did(did);
        }

        private static string Plan(AgentChannel.AgentOrder a, JObject o, Kingdom realm, bool shadow, ref string status)
        {
            Settlement s = Holding(a, o, realm, out string err);
            if (s == null) return err;
            GarrisonBook book = GarrisonKeeper.Book;
            string name = Names.Settlement(s);
            if (Bool(o["drop"]) == true)
            {
                if (shadow) { status = "checked"; return "valid: " + name + "'s own plan would be dropped (shadow mode: not carried out)"; }
                string back0 = book.DropPlan(s.StringId, GarrisonKeeper.IsOwnClan(s), HoldingName);
                List<string> did0 = GarrisonKeeper.Keep(new[] { s.StringId });
                GarrisonFacts.Publish();
                status = "applied";
                return name + "'s own plan dropped: " + GarrisonFacts.LineFor(s) + (back0 != null ? " " + back0 : "") + Did(did0);
            }
            HoldingPlan had = book.Holdings.TryGetValue(s.StringId, out HoldingPlan h0) ? h0 : null;
            var h = new HoldingPlan { Use = had?.Use, Off = had?.Off ?? false, Own = had?.Own.Clone() ?? new GarrisonPlan() };
            if (Bool(o["off"]) is bool off) h.Off = off;
            if (o["use"] != null)
            {
                string use = Str(o["use"]);
                if (use == null || string.Equals(use, "default", StringComparison.OrdinalIgnoreCase)) h.Use = null;
                else if (string.Equals(use, "none", StringComparison.OrdinalIgnoreCase)) h.Use = "none";
                else if (!book.Templates.ContainsKey(use)) return "there is no template '" + use + "' (make it with garrison_template first)";
                else h.Use = book.Templates.Keys.First(k => string.Equals(k, use, StringComparison.OrdinalIgnoreCase));
            }
            err = Change(h.Own, o);
            if (err != null) return name + ": " + err;
            if (shadow) { status = "checked"; return "valid: " + name + "'s plan would be " + (h.Off ? "off" : (h.Use != null ? "template '" + h.Use + "' with " : "") + h.Own.Short(HoldingName)) + " (shadow mode: not carried out)"; }
            string back = book.PutPlan(s.StringId, GarrisonKeeper.IsOwnClan(s), h, Cleared(o), HoldingName, OfTheWhole(o, had?.Off ?? false) ? null : SpeaksOf(o));
            List<string> did = GarrisonKeeper.Keep(new[] { s.StringId });
            GarrisonFacts.Publish();
            status = "applied";
            return name + ": " + GarrisonFacts.LineFor(s) + (back != null ? " " + back : "") + Did(did);
        }

        internal static string HoldingName(string id) => Settlement.Find(id) is Settlement s ? Names.Settlement(s) : id;

        /// <summary>A party of the realm an escort order names: a lord's id (his party) or a party's own id.</summary>
        private static MobileParty PartyNamed(string id, Kingdom realm)
        {
            if (string.IsNullOrEmpty(id)) return null;
            Hero h = Hero.Find(id);
            MobileParty p = h?.PartyBelongedTo;
            if (p == null)
            {
                try { p = Campaign.Current.CampaignObjectManager.Find<MobileParty>(id); } catch (Exception e) { Diag.Swallowed("finding a party by id", e); }
            }
            return p != null && p.IsActive && p.MapFaction == realm ? p : null;
        }

        private static string Party(AgentChannel.AgentOrder a, JObject o, Kingdom realm, bool shadow, ref string status)
        {
            Settlement s = Holding(a, o, realm, out string err);
            if (s == null) return err;
            string name = Names.Settlement(s);
            string kind = (Str(o["party"]) ?? "").ToLowerInvariant();
            string action = (Str(o["action"]) ?? "out").ToLowerInvariant();
            string pick = Str(o["pick"]) ?? "mix";
            if (!PickWords.Contains(pick, StringComparer.OrdinalIgnoreCase)) return "pick needs one of " + string.Join(", ", PickWords);
            switch (kind)
            {
                case "guards":
                {
                    MobileParty escort = null;
                    string escortId = Str(o["escort"]);
                    if (escortId != null && (escort = PartyNamed(escortId, realm)) == null) return "no party of the realm '" + escortId + "' to escort";
                    if (action == "out")
                    {
                        int men = (int)Math.Round(Num(o["men"]) ?? 0);
                        if (men <= 0) return "a guard party needs \"men\" (how many go out)";
                        if (shadow) { status = "checked"; return "valid: " + men + " men of " + name + "'s garrison would go out as its guard party (shadow mode: not carried out)"; }
                        string why = GarrisonKeeper.GuardsOut(s, men, pick, escort, out int moved);
                        if (why != null) return why;
                        status = "applied";
                        GarrisonKeeper.Note(name + "'s guard party went out on the ruler's word (" + moved + " men, " + (escort != null ? "escorting " + Names.Party(escort) : "patrolling round it") + ")");
                        GarrisonFacts.Publish();
                        return name + "'s guard party is out: " + moved + " men, " + (escort != null ? "escorting " + Names.Party(escort) : "patrolling round " + name) + ".";
                    }
                    if (IgLink.GuardsOf(s) == null) return name + " has no guard party out";
                    if (shadow) { status = "checked"; return "valid (shadow mode: not carried out)"; }
                    if (action == "home") { IgLink.GuardsHome(s); status = "applied"; GarrisonFacts.Publish(); return name + "'s guard party is going home."; }
                    if (action == "patrol") { IgLink.GuardsOrder(s, null); status = "applied"; GarrisonFacts.Publish(); return name + "'s guard party patrols round " + name + "."; }
                    if (action == "escort")
                    {
                        if (escort == null) return "an escort needs \"escort\": the lord (or party) to escort";
                        IgLink.GuardsOrder(s, escort);
                        status = "applied";
                        GarrisonFacts.Publish();
                        return name + "'s guard party escorts " + Names.Party(escort) + ".";
                    }
                    return "a guard party's action is out, patrol, escort or home";
                }
                case "recruiter":
                {
                    if (action == "home")
                    {
                        if (!IgLink.HasRecruiter(s)) return name + " has no recruiter out";
                        if (shadow) { status = "checked"; return "valid (shadow mode: not carried out)"; }
                        IgLink.RecruiterHome(s);
                        status = "applied";
                        GarrisonFacts.Publish();
                        return name + "'s recruiter is coming home.";
                    }
                    if (action != "out") return "a recruiter's action is out or home";
                    if (s.IsUnderSiege) return name + " is under siege: no recruiter can get out";
                    if (IgLink.HasRecruiter(s)) return name + " already has a recruiter out";
                    if ((s.Town.GarrisonParty?.MemberRoster.TotalHealthyCount ?? 0) <= 0) return name + "'s garrison has no one to escort a recruiter";
                    double? amount = Num(o["amount"]);
                    if (amount.HasValue && (amount < 1 || amount > 150)) return "amount: 1 to 150 recruits";
                    string culture = Str(o["culture"]);
                    if (culture != null && MBObjectManager.Instance.GetObject<CultureObject>(culture) == null) return "'" + culture + "' is not a people";
                    if (shadow) { status = "checked"; return "valid: a recruiter would go out of " + name + " (shadow mode: not carried out)"; }
                    object ig = GarrisonKeeper.SettingsFor(s);
                    if (amount.HasValue) IgLink.Set(ig, "RecruiterRecruitAmount", (int)amount.Value);
                    if (culture != null) IgLink.Set(ig, PlanFields.RecruiterCultureIg, culture);
                    if (Bool(o["elites"]) is bool el) IgLink.Set(ig, "RecruiterRecruitOnlyElites", el);
                    if (Bool(o["horses"]) is bool ho) IgLink.Set(ig, "RecruiterAllowHorseBuy", ho);
                    MobileParty r = IgLink.NewRecruiter(s);
                    if (r == null) return "no recruiter could go out of " + name + " (the garrison mod found no troops in it to escort one)";
                    status = "applied";
                    string what = name + "'s recruiter is out (" + r.MemberRoster.TotalManCount + " men as escort), to bring " + (IgLink.Get(ig, "RecruiterRecruitAmount") ?? "?") + " recruits home";
                    GarrisonKeeper.Note(what + " on the ruler's word");
                    GarrisonFacts.Publish();
                    return what + ".";
                }
                case "transfer":
                {
                    if (action != "out") return "a transfer's action is out (it ends when it gets there)";
                    string toId = Str(o["to"]);
                    if (toId == null) return "a transfer needs \"to\": the holding the men go to";
                    Settlement to = Settlement.Find(toId) ?? Orders.SettlementFor(toId, out _);
                    if (to == null || !to.IsFortification || to.Town == null) return "'" + toId + "' is not a castle or town";
                    if (to.MapFaction != realm) return Names.Settlement(to) + " is not a holding of " + Names.Faction(realm);
                    if (to == s) return "a transfer goes to another holding";
                    if (to.IsUnderSiege) return Names.Settlement(to) + " is under siege";
                    Dictionary<string, int> troops = null;
                    if (o["troops"] is JObject tj)
                    {
                        troops = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                        foreach (JProperty p in tj.Properties()) if (Num(p.Value) is double d && d > 0) troops[p.Name.Trim().Trim('[', ']')] = (int)Math.Round(d);
                    }
                    int men = (int)Math.Round(Num(o["men"]) ?? 0);
                    if ((troops == null || troops.Count == 0) && men <= 0) return "a transfer needs \"men\" (how many) or \"troops\" ({\"<troop id>\": n})";
                    if (shadow) { status = "checked"; return "valid: men of " + name + " would walk to " + Names.Settlement(to) + " (shadow mode: not carried out)"; }
                    string why = GarrisonKeeper.Transfer(s, to, men, pick, troops, out int moved);
                    if (why != null) return why;
                    status = "applied";
                    GarrisonKeeper.Note(name + " sent " + moved + " men to " + Names.Settlement(to) + " on the ruler's word");
                    GarrisonFacts.Publish();
                    return moved + " men of " + name + " are on their way to " + Names.Settlement(to) + " (a transfer party; they join its garrison when they get there).";
                }
                case "dismiss":
                {
                    // 0.32.1: men dismissed now, once: by a rule in the tool language (as a plan's dismiss) or the troops named; never below "floor"
                    string rule = Str(o["rule"]);
                    Dictionary<string, int> troops = null;
                    if (o["troops"] is JObject tj)
                    {
                        troops = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                        foreach (JProperty p in tj.Properties()) if (Num(p.Value) is double d && d > 0) troops[p.Name.Trim().Trim('[', ']')] = (int)Math.Round(d);
                    }
                    if (rule == null && (troops == null || troops.Count == 0)) return "a dismissal needs \"rule\" (a rule in the tool language, as \"misfit\") or \"troops\" ({\"<troop id>\": n})";
                    if (rule != null && troops != null && troops.Count > 0) return "a dismissal takes \"rule\" or \"troops\", not both";
                    if (rule != null && DismissRule.Check(rule, out _) is string bad) return "the rule \"" + rule + "\": " + bad;
                    double floor = Num(o["floor"]) ?? GarrisonKeeper.PlanAt(s)?.Plan.Number("dismiss_floor") ?? 0;
                    if (floor < 0) return "floor: a number of men, 0 or more";
                    if (shadow) { status = "checked"; return "valid: men of " + name + "'s garrison would be dismissed (shadow mode: not carried out)"; }
                    string what = GarrisonKeeper.Dismiss(s, rule, floor, troops, out int gone);
                    if (gone <= 0) return name + ": " + what;
                    status = "applied";
                    GarrisonKeeper.Note(name + " dismissed " + what + " on the ruler's word");
                    GarrisonFacts.Publish();
                    return name + " dismissed " + what + ".";
                }
            }
            return "garrison_party needs \"party\": guards, recruiter, transfer or dismiss";
        }

        /// <summary>A garrison order in words, for the proposal box (game's thread).</summary>
        public static string Words(JObject o)
        {
            string verb = (Str(o["do"]) ?? "").ToLowerInvariant();
            string at = Str(o["at"] ?? o["holding"]);
            string where = at != null ? HoldingName(at) : null;
            string Settings()
            {
                var parts = new List<string>();
                if (o["set"] is JObject set) parts.AddRange(set.Properties().Select(p => p.Name + " " + Short(p.Value)));
                foreach (JProperty p in o.Properties()) if (PlanFields.Find(p.Name) != null) parts.Add(p.Name + " " + Short(p.Value));
                if (o["clear"] != null) parts.Add("clear " + string.Join(", ", List(o["clear"])));
                return string.Join(", ", parts);
            }
            switch (verb)
            {
                case "garrison_template":
                    return "Garrison template '" + Str(o["name"]) + "': " + (Bool(o["drop"]) == true ? "drop it" : Settings());
                case "garrison_defaults":
                    return "Garrison defaults: " + string.Join(", ", new[] { Str(o["vassals"]) is string v ? "vassals' holdings take '" + v + "'" : null, Str(o["clan"]) is string c ? "your clan's take '" + c + "'" : null }.Where(x => x != null));
                case "garrison_plan":
                    return where + ": garrison plan " + (Bool(o["drop"]) == true ? "dropped" : string.Join("; ", new[] { Bool(o["off"]) is bool off ? (off ? "off" : "on") : null, Str(o["use"]) is string u ? "use '" + u + "'" : null, Settings() }.Where(x => !string.IsNullOrEmpty(x))));
                case "garrison_party":
                    string party = Str(o["party"]) ?? "?", action = Str(o["action"]) ?? "out";
                    if (party == "transfer") return where + ": send " + (Num(o["men"]) is double m ? m + " men" : "troops") + " to " + HoldingName(Str(o["to"]) ?? "?");
                    if (party == "dismiss")
                        return where + ": dismiss " + (Str(o["rule"]) is string r ? "by the rule \"" + r + "\"" : o["troops"] is JObject dj ? Short(dj) : "?") + (Num(o["floor"]) is double fl ? ", keeping at least " + fl + " men" : "");
                    return where + ": " + party + " " + action + (Num(o["men"]) is double gm ? " (" + gm + " men)" : "") + (Str(o["escort"]) is string e ? ", escorting " + (Hero.Find(e) is Hero eh ? Names.Hero(eh) : e) : "");
                case "projects":
                    return where + ": " + Projects.Words(o);
            }
            return verb;
        }

        private static string Short(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null) return "(cleared)";
            if (t.Type == JTokenType.Boolean) return (bool)t ? "on" : "off";
            if (t is JObject jo) return jo.Count + " kinds (" + jo.Properties().Sum(p => p.Value.Type == JTokenType.Integer || p.Value.Type == JTokenType.Float ? (int)(double)p.Value : 0) + " men)";
            if (t is JArray ja) return string.Join(" and ", ja.Select(x => HoldingName(Str(x) ?? "?")));
            return t.ToString();
        }
    }
}
