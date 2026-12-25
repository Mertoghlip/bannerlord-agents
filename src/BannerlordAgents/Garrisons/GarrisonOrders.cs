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

        /// <summary>
        /// A garrison or building order in words, for the list of a proposal: each field as the order takes it (Issue and what it calls), so that none is missing (Dec 25). Game's thread.
        /// </summary>
        internal static string Words(string verb, OrderFields f)
        {
            JObject o = f.Raw;
            string Plain(string name) => LieutenantWords.Plain(name);
            string Where()
            {
                JToken t = f.First("at", "place");
                string id = (t is JArray some ? Str(some.First) : Str(t)) ?? Str(f.Take("holding"));
                if (string.IsNullOrEmpty(id)) f.Refuse("it names no holding");
                return LieutenantWords.Name(id);
            }
            bool? Yes(string field) { bool? b = Bool(o[field]); if (b != null) f.Take(field); return b; }
            double? Number(string field) { double? d = Num(o[field]); if (d != null) f.Take(field); return d; }
            switch (verb)
            {
                case "garrison_template":
                {
                    string name = Str(f.Take("name"));
                    if (string.IsNullOrEmpty(name)) f.Refuse("it names no template");
                    else if (string.Equals(name, "none", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "default", StringComparison.OrdinalIgnoreCase)) f.Refuse("'" + name + "' cannot be a template's name");
                    return "Garrison template '" + (name ?? "?") + "': " + (Bool(o["drop"]) == true && Yes("drop") == true ? "drop it" : SettingsInWords(f) is string s && s.Length > 0 ? s : "no setting of its own");
                }
                case "garrison_defaults":
                {
                    var takes = new List<string>();
                    if (Str(f.Take("vassals")) is string v) takes.Add("vassals' holdings take " + (string.Equals(v, "none", StringComparison.OrdinalIgnoreCase) ? "none" : "'" + v + "'"));
                    if (Str(f.Take("clan")) is string c) takes.Add("your clan's take " + (string.Equals(c, "none", StringComparison.OrdinalIgnoreCase) ? "none" : "'" + c + "'"));
                    if (takes.Count == 0) f.Refuse("it says neither vassals nor clan");
                    return "Garrison defaults: " + string.Join(", ", takes);
                }
                case "garrison_plan":
                {
                    string where = Where();
                    if (Bool(o["drop"]) == true && Yes("drop") == true) return where + ": garrison plan dropped";
                    var parts = new List<string>();
                    if (Yes("off") is bool off) parts.Add(off ? "off" : "on");
                    if (o["use"] != null)
                    {
                        f.Take("use");
                        string use = Str(o["use"]);
                        parts.Add(use == null || string.Equals(use, "default", StringComparison.OrdinalIgnoreCase) ? "use its kind's default" : string.Equals(use, "none", StringComparison.OrdinalIgnoreCase) ? "use no template" : "use '" + use + "'");
                    }
                    if (SettingsInWords(f) is string s && s.Length > 0) parts.Add(s);
                    return where + ": garrison plan " + (parts.Count > 0 ? string.Join("; ", parts) : "as it is");
                }
                case "garrison_party": return PartyInWords(f, Where(), Yes, Number);
                case "projects":
                {
                    string where = Where();
                    return where + ": " + Projects.Words(f);
                }
            }
            return Plain(verb);
        }

        /// <summary>The settings of a plan or template an order clears and sets, as Change reads them: those in "set", or at the order's top level when there is no "set", never both.</summary>
        private static string SettingsInWords(OrderFields f)
        {
            JObject o = f.Raw, set = o["set"] as JObject;
            var parts = new List<string>();
            if (set != null) f.Take("set");
            foreach (JProperty p in (set ?? o).Properties().Where(p => set != null || PlanFields.Find(p.Name) != null).ToList())
            {
                PlanField x = PlanFields.Find(p.Name);
                if (set == null) f.Take(p.Name);
                if (x == null) { f.Refuse("'" + p.Name + "' is not a garrison setting"); parts.Add(LieutenantWords.Plain(p.Name) + " " + LieutenantWords.Value(p.Value)); continue; }
                string name = LieutenantWords.Plain(x.Name);
                if (p.Value.Type == JTokenType.Null) { parts.Add(name + " cleared"); continue; }
                string bad = GarrisonPlan.Check(x, p.Value, out JToken value);
                if (bad != null) { f.Refuse(name + " " + bad); parts.Add(name + " " + LieutenantWords.Value(p.Value)); continue; }
                parts.Add(name + " " + InWords(x, value));
            }
            // one cleared beside "set" stays as it is
            if (set != null) foreach (JProperty p in o.Properties().Where(p => p.Value.Type == JTokenType.Null && PlanFields.Find(p.Name) != null)) f.Unused.Add(LieutenantWords.Plain(p.Name) + " cleared");
            List<string> clear = List(o["clear"]).ToList();
            if (clear.Count > 0)
            {
                f.Take("clear");
                foreach (string c in clear) if (PlanFields.Find(c) == null) f.Refuse("'" + c + "' is not a garrison setting");
                parts.Add("clear " + string.Join(", ", clear).Replace('_', ' '));
            }
            return string.Join(", ", parts);
        }

        private static string InWords(PlanField x, JToken v)
        {
            switch (x.Kind)
            {
                case FieldKind.Switch: return (bool)v ? "on" : "off";
                case FieldKind.Troops: return v is JObject t && t.Count > 0 ? LieutenantWords.Troops(t.Properties().Select(p => new KeyValuePair<string, int>(p.Name, (int)p.Value))) : "none";
                case FieldKind.Holdings: return v is JArray h && h.Count > 0 ? string.Join(" and ", h.Select(id => LieutenantWords.Name((string)id))) : "none";
                case FieldKind.Rule: return "\"" + v + "\"";
                default: return LieutenantWords.Value(v);
            }
        }

        /// <summary>A guard party, a recruiter, men sent to another holding, or men dismissed, as Party reads it.</summary>
        private static string PartyInWords(OrderFields f, string where, Func<string, bool?> yes, Func<string, double?> number)
        {
            JObject o = f.Raw;
            string kind = (Str(f.Take("party")) ?? "").ToLowerInvariant(), action = (Str(o["action"]) ?? "out").ToLowerInvariant(), pick = Str(o["pick"]);
            if (pick != null && !PickWords.Contains(pick, StringComparer.OrdinalIgnoreCase)) f.Refuse("pick needs one of " + string.Join(", ", PickWords));
            string Picked() { f.Take("pick"); return pick != null ? ", picked: " + LieutenantWords.Plain(pick) : ""; }
            // the troops named with a number above nothing, each by its name; the others are written in vain
            string Troops()
            {
                if (!(o["troops"] is JObject all)) return "";
                var named = new List<KeyValuePair<string, int>>();
                foreach (JProperty p in all.Properties()) if (Num(p.Value) is double d && d > 0) named.Add(new KeyValuePair<string, int>(p.Name.Trim().Trim('[', ']'), (int)Math.Round(d)));
                if (named.Count == 0) return "";
                f.Take("troops");
                foreach (JProperty p in all.Properties()) if (!(Num(p.Value) is double d && d > 0)) f.Vain("troops " + LieutenantWords.Name(p.Name), p.Value);
                return LieutenantWords.Troops(named);
            }
            string Men()
            {
                double? asked = number("men");
                int men = (int)Math.Round(asked ?? 0);
                if (men <= 0) f.Refuse("it doesn't say how many men");
                return LieutenantWords.Text(men) + " men";
            }
            switch (kind)
            {
                case "guards":
                {
                    f.Take("action");
                    string lord = Str(o["escort"]);
                    if (action == "out") { string men = Men(); f.Take("escort"); return where + ": guards out, " + men + Picked() + (lord != null ? ", escorting " + LieutenantWords.Name(lord) : ", patrolling round it"); }
                    if (action == "home") return where + ": guards home";
                    if (action == "patrol") return where + ": guards patrol round it";
                    if (action == "escort")
                    {
                        f.Take("escort");
                        if (lord == null) f.Refuse("it names nobody to escort");
                        return where + ": guards escort " + LieutenantWords.Name(lord);
                    }
                    f.Refuse("a guard party's action is out, patrol, escort or home");
                    return where + ": guards " + action;
                }
                case "recruiter":
                {
                    f.Take("action");
                    if (action == "home") return where + ": recruiter home";
                    if (action != "out") f.Refuse("a recruiter's action is out or home");
                    var parts = new List<string>();
                    if (number("amount") is double amount) { if (amount < 1 || amount > 150) f.Refuse("amount is 1 to 150 recruits"); parts.Add("amount " + LieutenantWords.Text((int)amount)); }
                    if (Str(o["culture"]) is string people) { f.Take("culture"); parts.Add("culture " + LieutenantWords.Name(people)); }
                    if (yes("elites") is bool elites) parts.Add("elites " + (elites ? "only" : "no"));
                    if (yes("horses") is bool horses) parts.Add("horses " + (horses ? "yes" : "no"));
                    return where + ": recruiter " + action + (parts.Count > 0 ? " (" + string.Join(", ", parts) + ")" : "");
                }
                case "transfer":
                {
                    f.Take("action");
                    if (action != "out") f.Refuse("a transfer's action is out");
                    string to = Str(f.Take("to")), troops = Troops();
                    if (to == null) f.Refuse("it names no holding the men go to");
                    return where + ": send " + (troops.Length > 0 ? troops : Men() + Picked()) + " to " + LieutenantWords.Name(to);
                }
                case "dismiss":
                {
                    string rule = Str(f.Take("rule")), troops = Troops();
                    if (rule == null && troops.Length == 0) f.Refuse("it names neither a rule nor troops");
                    if (rule != null && troops.Length > 0) f.Refuse("a dismissal takes a rule or troops, not both");
                    if (rule != null && DismissRule.Check(rule, out _) is string bad) f.Refuse("the rule \"" + rule + "\": " + bad);
                    double? floor = number("floor");
                    if (floor < 0) f.Refuse("floor is a number of men, 0 or more");
                    return where + ": dismiss " + string.Join(" and ", new[] { rule != null ? "by the rule \"" + rule + "\"" : null, troops.Length > 0 ? troops : null }.Where(x => x != null)) + (floor != null ? ", keeping at least " + LieutenantWords.Text(floor.Value) + " men" : "");
                }
            }
            f.Refuse("party is guards, recruiter, transfer or dismiss");
            return where + ": " + (kind.Length > 0 ? kind : "a party");
        }
    }
}
