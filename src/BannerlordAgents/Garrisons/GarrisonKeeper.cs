using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using BannerlordAgents.Tools;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.ComponentInterfaces;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;

namespace BannerlordAgents.Garrisons
{
    /// <summary>A holding with a plan in force, as the keeper last found it.</summary>
    internal sealed class Planned
    {
        public Settlement Settlement;
        public GarrisonPlan Plan;
        public string Source, Json;
        public bool OwnClan;
        public int? Target;
        public string Why;
        public HoldingNumbers Numbers;
    }

    /// <summary>
    /// The garrison keeper (module 0.32.0, Dec 18; docs/GARRISONS.md). I want my lieutenant to run the realm's garrisons through Improved Garrisons as
    /// recruiting hubs and reserves: villages' recruits come in, the lords of the clan that owns a holding take what they need by its plan, each holding keeps a
    /// food surplus and still makes money after its garrison's wages, front holdings stay full and heartland holdings send their men on. The lieutenant writes
    /// the plans (GarrisonOrders: templates, a default for vassals' holdings and one for my clan's, each holding's own); this keeps them, every day on its own:
    /// - each holding's size target from its plan (a fixed size, or the largest garrison its food surplus and money floor allow: GarrisonMath.Target), written
    ///   with the plan's other settings into the holding's Improved Garrisons settings: my clan's are the mod's own objects (it saves them itself); a vassal's
    ///   holding gets an object of ours in place of the one set every computer holding shares (SettingsPostfix), so only my realm's holdings change;
    /// - transfers of the men above a holding's target to its send_to holdings, the one furthest below its own target first (the mod's transfer parties);
    /// - guard parties out by themselves for vassals' holdings at the plan's numbers (the mod's own does this for my clan's);
    /// - the lords' draw rule: a lord takes troops only from his own clan's holdings, as many as the plan lets him (DrawRule), in place of the game's rule and
    ///   TFAOMFixes' (both stood aside at a holding whose plan sets "draw").
    /// Only while my lieutenant is switched on live and settings.txt's garrisons is on; nothing in the save: the plans are written beside each save (OnSaved)
    /// and taken back at a load of it (AtLoad). Game's thread, except the files.
    /// </summary>
    internal static class GarrisonKeeper
    {
        public static GarrisonBook Book = new GarrisonBook();
        private static readonly Dictionary<string, Planned> PlansById = new Dictionary<string, Planned>(StringComparer.Ordinal);
        // the settings objects we hand Improved Garrisons for vassals' holdings (by town, for the postfix's quick look), and the plan each was made from
        private static readonly Dictionary<Town, object> VassalObjects = new Dictionary<Town, object>();
        private static readonly Dictionary<Town, string> VassalMadeFrom = new Dictionary<Town, string>();
        private static bool _asking;
        private static Kingdom _realm;
        private static int _hours;
        /// <summary>What the keeper did lately, newest last (dated lines; the lieutenant's report shows the last few).</summary>
        internal static readonly List<string> Recent = new List<string>();
        private static readonly Dictionary<string, int> DrawnToday = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> TakenToday = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> DismissedToday = new Dictionary<string, int>(StringComparer.Ordinal);
        private static int _day = -1;

        /// <summary>The realm whose garrisons the keeper runs: my lieutenant's, while it is switched on live (null: none).</summary>
        public static Kingdom Realm => _realm;
        public static bool Active => _realm != null;

        public static bool IsOwnClan(Settlement s) => s?.OwnerClan != null && s.OwnerClan == Clan.PlayerClan;

        /// <summary>Is the realm's lieutenant live now? Rechecked at a load and each hour (an agent switched off stops the keeper at once).</summary>
        private static void CheckActive()
        {
            Kingdom k = null;
            try
            {
                // the agents of this load (Bridge.Configs, the game's thread's own list): the lieutenant's realm is resolved there at the load
                AgentConfig lt = Bridge.Configs.FirstOrDefault(c => c.IsLieutenant && c.Mode == "live" && c.Realm != null);
                if (Settings.Garrisons && Bridge.Running && lt != null && IgLink.Ready) k = Bridge.SeatOf(lt.Realm);
            }
            catch (Exception e) { Diag.Swallowed("the garrison keeper's realm", e); }
            if (k != _realm)
            {
                _realm = k;
                Log.Line("garrison keeper: " + (k != null ? "keeps the garrison plans of " + Names.Faction(k) : "off (" + (!Settings.Garrisons ? "settings.txt's garrisons is off" : !IgLink.Ready ? IgLink.Why : "no lieutenant switched on live") + ")"));
                // switched on (a load, or the lieutenant live again): the size targets worked out and written at once; men are sent and guards go out at the day's keeping
                if (k != null) Keep(null, false);
                else Rebuild();
            }
        }

        // ---------- the plans in force ----------

        /// <summary>The plan in force at a holding (null: none, or the keeper is off).</summary>
        public static Planned PlanAt(Settlement s)
        {
            if (_realm == null || s == null) return null;
            if (!PlansById.TryGetValue(s.StringId, out Planned p)) return null;
            // a holding that changed hands since the plans were laid out: its plan waits for the next rebuild (an owner change makes one at once)
            if (s.MapFaction != _realm || IsOwnClan(s) != p.OwnClan) return null;
            return p;
        }

        /// <summary>
        /// The plans in force laid out again from the book (after any change to it, an owner change, and each day), and each holding's Improved Garrisons
        /// settings written from its plan. A vassal's holding with no plan any more goes back to the settings every computer holding shares.
        /// </summary>
        public static void Rebuild()
        {
            var old = new Dictionary<string, Planned>(PlansById, StringComparer.Ordinal);
            PlansById.Clear();
            if (_realm == null) { VassalObjects.Clear(); VassalMadeFrom.Clear(); return; }
            var keepTowns = new HashSet<Town>();
            List<Settlement> forts = _realm.Settlements.Where(x => x != null && x.IsFortification && x.Town != null).ToList();
            List<string> came = Book.Look(forts.Select(x => new KeyValuePair<string, string>(x.StringId, x.OwnerClan?.StringId)));
            foreach (Settlement s in forts)
            {
                bool own = IsOwnClan(s);
                GarrisonPlan plan = Book.Effective(s.StringId, own, out string source);
                if (plan == null) continue;
                string json = plan.ToJson().ToString(Formatting.None);
                old.TryGetValue(s.StringId, out Planned before);
                var p = new Planned { Settlement = s, Plan = plan, Source = source, Json = json, OwnClan = own, Target = before?.Target, Why = before?.Why, Numbers = before?.Numbers };
                PlansById[s.StringId] = p;
                object ig;
                if (own) ig = IgLink.SettingsOf(s.Town);
                else
                {
                    keepTowns.Add(s.Town);
                    // a vassal's holding: our own settings object, made from the shared one when the plan is new or changed
                    if (!VassalObjects.TryGetValue(s.Town, out ig) || !VassalMadeFrom.TryGetValue(s.Town, out string made) || made != json)
                    {
                        _asking = true;
                        object shared;
                        try { shared = IgLink.SettingsOf(s.Town); }
                        finally { _asking = false; }
                        ig = IgLink.NewSettingsLike(shared);
                        VassalObjects[s.Town] = ig;
                        VassalMadeFrom[s.Town] = json;
                    }
                }
                Write(ig, plan, own);
                if (p.Target.HasValue) IgLink.Set(ig, "MaxRecruitThreshold", p.Target.Value);
            }
            foreach (Town t in VassalObjects.Keys.Where(t => !keepTowns.Contains(t)).ToList()) { VassalObjects.Remove(t); VassalMadeFrom.Remove(t); }
            foreach (Settlement s in forts.Where(x => came.Contains(x.StringId))) TellNew(s);
        }

        /// <summary>
        /// A castle or town new to the realm, or to another of its clans, whose plan would dismiss men or send them on (Dec 25): it does not until an order for its plan. Said to me in the
        /// game's message log and to the lieutenant in receipts.log, which reaches it with my next words.
        /// </summary>
        private static void TellNew(Settlement s)
        {
            string would = Book.HeldBack(s.StringId, IsOwnClan(s), GarrisonOrders.HoldingName), name = Names.Settlement(s), clan = Names.Faction(s.OwnerClan), realm = _realm.StringId;
            Diag.Event("garrison", "new holding", new { holding = s.StringId, clan = s.OwnerClan?.StringId, men = s.Town.GarrisonParty?.Party.NumberOfAllMembers ?? 0, held_back = would });
            if (would == null) return;
            Ui.Say(name + " has come to " + clan + ". Its garrison dismisses nobody and sends nobody away until you or your lieutenant order it.", TaleWorlds.Library.Colors.Yellow);
            string line = "garrisons: " + name + " [" + s.StringId + "] has come to " + clan + ". Its default plan would " + would + "; it does not until an order at it speaks of that (dismiss, send_to, list_only) or gives it a template (\"use\"; \"default\" takes the default as it is). "
                          + "All else of the plan works. Your ruler was told that every man stays until then.";
            Background.Post("a new holding told", () => AgentChannel.Event(realm, line));
        }

        /// <summary>A plan's own settings (those it writes, not their defaults) into a holding's Improved Garrisons settings.</summary>
        private static void Write(object ig, GarrisonPlan plan, bool ownClan)
        {
            if (ig == null) return;
            foreach (PlanField f in PlanFields.All)
            {
                if (!plan.Values.TryGetValue(f.Name, out JToken v)) continue;
                try
                {
                    if (f.Kind == FieldKind.Troops) IgLink.SetTroopList(ig, plan.Troops(f.Name));
                    else if (f.Name == "recruiter_culture") IgLink.Set(ig, PlanFields.RecruiterCultureIg, (string)v);
                    else if (f.Ig == null) continue;
                    // a vassal's guards go out by the keeper at the plan's numbers (Improved Garrisons would use its options' numbers for any computer holding)
                    else if (f.Name == "guards_auto" && !ownClan) IgLink.Set(ig, f.Ig, false);
                    else if (f.Kind == FieldKind.Switch) IgLink.Set(ig, f.Ig, (bool)v);
                    else if (f.Kind == FieldKind.Share) IgLink.Set(ig, f.Ig, (float)(double)v);
                    else if (f.Kind == FieldKind.Number) IgLink.Set(ig, f.Ig, (int)Math.Round((double)v));
                }
                catch (Exception e) { Diag.Swallowed("writing the garrison setting " + f.Name, e); }
            }
        }

        // ---------- Improved Garrisons' settings lookup (GameHooks: a postfix, after any other mod's) ----------

        /// <summary>A vassal's holding with a plan gets our settings object in place of the shared one. Called for every holding many times an hour: a dictionary look only.</summary>
        internal static void SettingsPostfix(Town __0, ref object __result)
        {
            if (_asking || __0 == null || VassalObjects.Count == 0) return;
            if (VassalObjects.TryGetValue(__0, out object ours) && ours != null) __result = ours;
        }

        /// <summary>For the self-check after the hooks attach: does the settings lookup hand back our object for a vassal's holding with a plan? (null: none to try)</summary>
        internal static bool? PostfixWorks()
        {
            KeyValuePair<Town, object> any = VassalObjects.FirstOrDefault(kv => kv.Value != null);
            if (any.Key == null) return null;
            return ReferenceEquals(IgLink.SettingsOf(any.Key), any.Value);
        }

        // ---------- the hour, the day ----------

        /// <summary>Game's thread, each hour: whether the lieutenant is live, and every few hours the facts the lieutenant reads.</summary>
        public static void Hourly()
        {
            CheckActive();
            if (_realm != null) GuardHideouts.Hourly();
            if (_realm != null) TellZeroTargets();
            if (++_hours % FactsEveryHours == 0) GarrisonFacts.Publish();
        }

        /// <summary>The holdings whose size target of 0 was told, each once (ZeroTargets).</summary>
        private static readonly ZeroTargets Zeros = new ZeroTargets();

        /// <summary>
        /// A holding whose size target came out at 0 takes no recruits: told once, to the ruler in the lieutenant's window (or the message log) and to the lieutenant with his next words.
        /// Not while it is besieged, nor from a target worked out under siege: its food is cut off then.
        /// </summary>
        private static void TellZeroTargets()
        {
            var now = new List<ZeroTarget>();
            foreach (Planned p in PlansById.Values)
            {
                if (p.Target != 0 || p.Numbers == null || p.Numbers.Besieged || p.Settlement.IsUnderSiege || PlanAt(p.Settlement) != p) continue;
                if (!(GarrisonMath.NoRecruits(p.Plan, p.Numbers) is string why)) continue;
                string settings = string.Join(", ", new[] { "food_surplus", "food_market", "money_floor", "min_size" }.Where(f => p.Plan.Raw(f) != null)
                                                        .Select(f => f + " " + GarrisonPlan.ValueWords(PlanFields.Find(f), p.Plan.Raw(f))));
                now.Add(new ZeroTarget { Id = p.Settlement.StringId, Name = Names.Settlement(p.Settlement), Why = why, Settings = settings });
            }
            List<ZeroTarget> fresh = Zeros.New(now);
            if (fresh.Count == 0) return;
            string line = ZeroTargets.ForLieutenant(fresh), realm = _realm.StringId;
            LieutenantWindow.Add(ZeroTargets.ForRuler(fresh), 0xFFEFA25Au, true);
            Background.Post("a size target of 0 told", () => AgentChannel.Event(realm, line));
            Diag.Event("garrison", "zero target told", new { holdings = fresh.Select(z => z.Id).ToList() });
        }

        /// <summary>The facts are written again this often (hours); also after each order and each day's keeping.</summary>
        public const int FactsEveryHours = 4;

        /// <summary>Game's thread, each day: the plans kept (targets, settings, transfers, vassals' guards), the lords in planned holdings draw, the facts written.</summary>
        public static void Daily()
        {
            CheckActive();
            int day = (int)Math.Floor(CampaignTime.Now.ToDays);
            if (day != _day) { _day = day; DrawnToday.Clear(); TakenToday.Clear(); DismissedToday.Clear(); }
            if (_realm == null) { GarrisonFacts.Publish(); return; }
            Book.NewDay();
            Keep(null);
            DailyDraw();
            GarrisonFacts.Publish();
        }

        /// <summary>
        /// The plans kept now (ids: only these holdings; null: every one): each holding's size target found and written, its settings written, and with act the men
        /// its dismiss rule names dismissed (0.32.1), its men above its target sent on and a vassal's guards sent out at the plan's numbers. A rule that waits for the next day's keeping is not in the plan in force (GarrisonBook). Returns what it did, in words.
        /// </summary>
        public static List<string> Keep(ICollection<string> ids, bool act = true)
        {
            var did = new List<string>();
            if (_realm == null) return did;
            Rebuild();
            foreach (Planned p in PlansById.Values.Where(x => ids == null || ids.Contains(x.Settlement.StringId)).ToList())
            {
                try
                {
                    Settlement s = p.Settlement;
                    p.Numbers = Numbers(s, p.Plan.Switch("food_market") == true);
                    if (!s.IsUnderSiege || !p.Target.HasValue)
                    {
                        p.Target = GarrisonMath.Target(p.Plan, p.Numbers, out string why);
                        p.Why = why;
                    }
                    object ig = p.OwnClan ? IgLink.SettingsOf(s.Town) : VassalObjects.TryGetValue(s.Town, out object o) ? o : null;
                    if (p.Target.HasValue && ig != null) IgLink.Set(ig, "MaxRecruitThreshold", p.Target.Value);
                    if (act && p.Plan.Rule("dismiss") is string rule)
                    {
                        string d = Dismiss(s, rule, p.Plan.Number("dismiss_floor") ?? 0, null, out int gone);
                        if (gone > 0) did.Add(Names.Settlement(s) + " dismissed " + d + " by its rule \"" + rule + "\"");
                    }
                    if (act && !p.OwnClan) { string g = VassalGuards(p); if (g != null) did.Add(g); }
                }
                catch (Exception e) { Diag.Error("keeping the garrison plan of " + p.Settlement?.StringId, e); }
            }
            foreach (Planned p in PlansById.Values.Where(x => act && (ids == null || ids.Contains(x.Settlement.StringId))).ToList())
            {
                try { string sent = SendOn(p); if (sent != null) did.Add(sent); }
                catch (Exception e) { Diag.Error("sending on from " + p.Settlement?.StringId, e); }
            }
            foreach (string d in did) Note(d);
            return did;
        }

        /// <summary>A holding's numbers for its size target, from the game's own models (the food, the clan's income from it, the garrison's wages).</summary>
        internal static HoldingNumbers Numbers(Settlement s, bool countMarket)
        {
            var n = new HoldingNumbers();
            Town t = s?.Town;
            if (t == null) return n;
            MobileParty g = t.GarrisonParty;
            n.Garrison = g?.Party.NumberOfAllMembers ?? 0;
            n.Besieged = s.IsUnderSiege;
            n.MarketFood = t.FoodChange - t.FoodChangeWithoutMarketStocks;
            SettlementFoodModel food = Campaign.Current.Models.SettlementFoodModel;
            n.MenPerFood = Math.Max(1, food.NumberOfMenOnGarrisonToEatOneFood);
            n.FoodBefore = food.CalculateTownFoodStocksChange(t, countMarket, false).ResultNumber + n.Garrison / n.MenPerFood;
            Clan c = s.OwnerClan;
            if (c != null)
            {
                ClanFinanceModel fin = Campaign.Current.Models.ClanFinanceModel;
                double income = Campaign.Current.Models.SettlementTaxModel.CalculateTownTax(t).ResultNumber;
                income += fin.CalculateTownIncomeFromTariffs(c, t, false).ResultNumber;
                income += fin.CalculateTownIncomeFromProjects(t);
                foreach (Village v in t.Villages) income += fin.CalculateVillageIncome(c, v, false);
                n.Income = income;
            }
            if (IgLink.Costs(t, out double wr, out double wt, out _, out _)) n.OtherCosts = (wr + wt) / 7.0;
            if (g != null && n.Garrison > 0) n.WagePerMan = (double)g.TotalWage / n.Garrison;
            return n;
        }

        // ---------- sending on ----------

        /// <summary>Men on their way to each holding in the mod's transfer parties.</summary>
        internal static Dictionary<string, int> Incoming()
        {
            var d = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (KeyValuePair<MobileParty, Settlement> kv in IgLink.Transfers())
                if (kv.Value != null) d[kv.Value.StringId] = (d.TryGetValue(kv.Value.StringId, out int had) ? had : 0) + kv.Key.MemberRoster.TotalManCount;
            return d;
        }

        /// <summary>The holding's men above its target sent on to its send_to holdings, by its plan (null: nothing sent).</summary>
        private static string SendOn(Planned p)
        {
            Settlement s = p.Settlement;
            List<string> to = p.Plan.Holdings("send_to");
            if (to.Count == 0 || !p.Target.HasValue || s.IsUnderSiege || IgLink.HasTransfer(s)) return null;
            int garrison = s.Town.GarrisonParty?.Party.NumberOfAllMembers ?? 0;
            int over = garrison - p.Target.Value;
            int min = (int)Math.Max(1, p.Plan.Number("send_min") ?? 1);
            if (over < min) return null;
            bool otherClans = p.Plan.Switch("send_other_clans") == true, fill = p.Plan.Switch("send_fill") != false;
            Dictionary<string, int> incoming = Incoming();
            var shortBy = new List<KeyValuePair<string, int>>();
            Settlement first = null;
            foreach (string id in to)
            {
                Settlement d = Settlement.Find(id);
                if (d == null || d == s || !d.IsFortification || d.MapFaction != _realm || d.IsUnderSiege) continue;
                if (!otherClans && d.OwnerClan != s.OwnerClan) continue;
                if (first == null) first = d;
                Planned dp = PlanAt(d);
                int dg = d.Town.GarrisonParty?.Party.NumberOfAllMembers ?? 0;
                int coming = incoming.TryGetValue(d.StringId, out int c) ? c : 0;
                shortBy.Add(new KeyValuePair<string, int>(d.StringId, dp?.Target.HasValue == true ? dp.Target.Value - dg - coming : (fill ? 0 : int.MaxValue / 2)));
            }
            string pick = fill ? GarrisonMath.SendTarget(shortBy) : (GarrisonMath.SendTarget(shortBy) ?? first?.StringId);
            if (pick == null) return null;
            Settlement dest = Settlement.Find(pick);
            int n = over;
            int room = shortBy.First(kv => kv.Key == pick).Value;
            if (fill) n = Math.Min(n, room);
            double most = p.Plan.Number("send_max") ?? 0;
            if (most > 0) n = Math.Min(n, (int)most);
            if (n < min) return null;
            string done = Transfer(s, dest, n, p.Plan.Word("send_pick") ?? "mix", null, out int moved);
            return done == null ? Names.Settlement(s) + " sent " + moved + " men above its target of " + p.Target.Value + " to " + Names.Settlement(dest) : null;
        }

        /// <summary>The garrison's troops as the picker sees them (troop list: on it or not).</summary>
        internal static List<TroopCount> TroopsOf(MobileParty g, Dictionary<string, int> list)
        {
            var troops = new List<TroopCount>();
            if (g == null) return troops;
            foreach (TroopRosterElement e in g.MemberRoster.GetTroopRoster())
            {
                CharacterObject c = e.Character;
                if (c == null || c.IsHero) continue;
                troops.Add(new TroopCount
                {
                    Id = c.StringId, Tier = c.Tier, Number = e.Number, Healthy = Math.Max(0, e.Number - e.WoundedNumber),
                    OnList = list != null && list.ContainsKey(c.StringId), Mounted = c.IsMounted, Ranged = c.IsRanged
                });
            }
            return troops;
        }

        private static List<Tuple<CharacterObject, int>> AsCharacters(List<KeyValuePair<string, int>> picks)
            => picks.Select(kv => new Tuple<CharacterObject, int>(TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<CharacterObject>(kv.Key), kv.Value)).Where(x => x.Item1 != null && x.Item2 > 0).ToList();

        /// <summary>
        /// A transfer party of n men (or of the troops named) from one holding to another, by the mod's own transfer party, which walks them there and hands them to
        /// its garrison. Null when sent; else why not. moved: men it took.
        /// </summary>
        internal static string Transfer(Settlement from, Settlement to, int n, string pick, Dictionary<string, int> troops, out int moved)
        {
            moved = 0;
            if (from.IsUnderSiege) return Names.Settlement(from) + " is under siege";
            if (IgLink.HasTransfer(from)) return Names.Settlement(from) + " already has a transfer party on the way";
            MobileParty g = from.Town.GarrisonParty;
            if (g == null || g.MemberRoster.TotalHealthyCount <= 0) return Names.Settlement(from) + "'s garrison has no one fit to march";
            List<KeyValuePair<string, int>> picks;
            List<TroopCount> have = TroopsOf(g, IgLink.TroopList(SettingsFor(from)));
            if (troops != null && troops.Count > 0)
            {
                picks = new List<KeyValuePair<string, int>>();
                foreach (KeyValuePair<string, int> kv in troops)
                {
                    TroopCount t = have.FirstOrDefault(x => string.Equals(x.Id, kv.Key, StringComparison.OrdinalIgnoreCase));
                    if (t == null || t.Healthy <= 0) return Names.Settlement(from) + "'s garrison holds no " + kv.Key + " fit to march";
                    picks.Add(new KeyValuePair<string, int>(t.Id, Math.Min(t.Healthy, kv.Value)));
                }
            }
            else picks = GarrisonMath.Pick(have, n, pick);
            if (picks.Sum(kv => kv.Value) <= 0) return "no one to send";
            MobileParty party = IgLink.NewTransfer(from, to);
            if (party == null) return "no transfer party could set out from " + Names.Settlement(from) + " to " + Names.Settlement(to) + " (no way there)";
            if (!IgLink.MoveTroops(g, AsCharacters(picks), party.Party))
            {
                IgLink.RemoveParty(party);
                return "the troops could not be handed to the transfer party";
            }
            moved = party.MemberRoster.TotalManCount;
            Diag.Event("garrison", "transfer", new { from = from.StringId, to = to.StringId, men = moved, pick });
            return null;
        }

        /// <summary>The settings object Improved Garrisons uses for a holding now (ours for a vassal's planned holding).</summary>
        internal static object SettingsFor(Settlement s)
            => s?.Town == null ? null : !IsOwnClan(s) && VassalObjects.TryGetValue(s.Town, out object o) ? o : IgLink.SettingsOf(s.Town);

        // ---------- dismissing (0.32.1, DismissRule) ----------

        /// <summary>The ids of the troops a troop is trained into (the game's upgrade lines).</summary>
        private static IEnumerable<string> UpgradesOf(string id)
        {
            CharacterObject c = TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<CharacterObject>(id);
            CharacterObject[] up = c?.UpgradeTargets;
            return up == null ? Enumerable.Empty<string>() : up.Where(x => x != null).Select(x => x.StringId);
        }

        /// <summary>Each kind of troop in a holding's garrison as a dismiss rule sees it, and the holding's own facts.</summary>
        internal static List<TroopFacts> FactsOf(Settlement s, out HoldFacts h)
        {
            var troops = new List<TroopFacts>();
            Town t = s.Town;
            MobileParty g = t?.GarrisonParty;
            Planned p = PlanAt(s);
            h = new HoldFacts
            {
                Garrison = g?.Party.NumberOfAllMembers ?? 0, Target = p?.Target, Besieged = s.IsUnderSiege, Day = (int)Math.Floor(CampaignTime.Now.ToDays),
                FoodStores = t?.FoodStocks ?? 0, FoodChange = t != null ? t.FoodChange : 0
            };
            if (g == null) return troops;
            Dictionary<string, int> list = IgLink.TroopList(SettingsFor(s));
            CultureObject holdingPeople = s.Culture, clanPeople = s.OwnerClan?.Culture;
            foreach (TroopRosterElement e in g.MemberRoster.GetTroopRoster())
            {
                CharacterObject c = e.Character;
                if (c == null || c.IsHero || e.Number <= 0) continue;
                bool onList = list.ContainsKey(c.StringId);
                troops.Add(new TroopFacts
                {
                    Id = c.StringId, Tier = c.Tier, Men = e.Number, Wounded = Math.Min(e.Number, e.WoundedNumber), Mounted = c.IsMounted, Ranged = c.IsRanged,
                    TopOfLine = c.UpgradeTargets == null || c.UpgradeTargets.Length == 0, OnList = onList, ListMen = onList ? list[c.StringId] : 0,
                    ToList = list.Count == 0 ? (bool?)null : onList || DismissRule.Reaches(c.StringId, list.Keys, UpgradesOf),
                    HoldingPeople = holdingPeople != null && c.Culture == holdingPeople, ClanPeople = clanPeople != null && c.Culture == clanPeople
                });
            }
            return troops;
        }

        /// <summary>
        /// Men of a holding's garrison dismissed now, by a dismiss rule (or the troops named: id to men), never below the floor. They are gone. Returns the men
        /// dismissed in words ("120 men: 80 tk_a, 40 tk_b") or, with none dismissed, why not; gone: how many.
        /// </summary>
        internal static string Dismiss(Settlement s, string ruleText, double floor, Dictionary<string, int> named, out int gone)
        {
            gone = 0;
            MobileParty g = s.Town?.GarrisonParty;
            if (g == null || g.MemberRoster.TotalRegulars <= 0) return Names.Settlement(s) + " has no garrison troops";
            List<TroopFacts> troops = FactsOf(s, out HoldFacts h);
            List<KeyValuePair<string, int>> picks;
            string error = null;
            if (named != null && named.Count > 0)
            {
                var wanted = new List<KeyValuePair<string, int>>();
                foreach (KeyValuePair<string, int> kv in named)
                {
                    TroopFacts t = troops.FirstOrDefault(x => string.Equals(x.Id, kv.Key, StringComparison.OrdinalIgnoreCase));
                    if (t == null) return Names.Settlement(s) + "'s garrison holds no " + kv.Key;
                    wanted.Add(new KeyValuePair<string, int>(t.Id, Math.Min(t.Men, Math.Max(0, kv.Value))));
                }
                // the troops named, cut by the floor in the same order a rule's are
                var asRule = troops.Where(t => wanted.Any(w => w.Key == t.Id)).Select(t => new TroopFacts { Id = t.Id, Tier = t.Tier, Men = wanted.First(w => w.Key == t.Id).Value }).ToList();
                picks = DismissRule.Dismissals(asRule, Expr.Parse("true"), h, floor, out error);
            }
            else
            {
                string why = DismissRule.Check(ruleText, out Expr rule);
                if (why != null) return "the dismiss rule \"" + ruleText + "\": " + why;
                picks = DismissRule.Dismissals(troops, rule, h, floor, out error);
            }
            if (error != null) Log.Line("garrison keeper: the dismiss rule at " + s.StringId + " failed on " + error);
            if (picks.Count == 0) return "nothing to dismiss" + (floor > 0 && h.Garrison <= floor ? " (the garrison is at its floor of " + PlanFields.Plain(floor) + ")" : "");
            TroopRoster roster = g.MemberRoster;
            var done = new List<KeyValuePair<string, int>>();
            foreach (KeyValuePair<string, int> kv in picks)
            {
                CharacterObject c = TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<CharacterObject>(kv.Key);
                if (c == null) continue;
                int idx = roster.FindIndexOfTroop(c);
                if (idx < 0) continue;
                TroopRosterElement e = roster.GetElementCopyAtIndex(idx);
                int n = Math.Min(kv.Value, e.Number);
                if (n <= 0) continue;
                int w = Math.Min(n, e.WoundedNumber);   // the wounded first
                roster.AddToCounts(c, -n, false, -w);
                done.Add(new KeyValuePair<string, int>(c.StringId, n));
                gone += n;
            }
            if (gone <= 0) return "nothing to dismiss";
            DismissedToday[s.StringId] = (DismissedToday.TryGetValue(s.StringId, out int had) ? had : 0) + gone;
            Diag.Event("garrison", "dismissed", new { holding = s.StringId, men = gone, kinds = done.Count, rule = named != null && named.Count > 0 ? null : ruleText, garrison = roster.TotalManCount });
            List<KeyValuePair<string, int>> most = done.OrderByDescending(kv => kv.Value).ToList();
            return gone + " men of " + done.Count + (done.Count == 1 ? " kind (" : " kinds (") + string.Join(", ", most.Take(8).Select(kv => kv.Value + " " + kv.Key))
                   + (most.Count > 8 ? ", and " + most.Skip(8).Sum(kv => kv.Value) + " more of " + (most.Count - 8) + " kinds" : "") + "), leaving " + roster.TotalManCount;
        }

        public static int DismissedAt(string holding) => DismissedToday.TryGetValue(holding, out int n) ? n : 0;

        // ---------- guard parties ----------

        /// <summary>
        /// A guard party of n men out of the holding's garrison (picked by the rule), patrolling round it, or escorting a party. Null when it went out; else why not.
        /// </summary>
        internal static string GuardsOut(Settlement s, int n, string pick, MobileParty escort, out int moved)
        {
            moved = 0;
            if (s.IsUnderSiege) return Names.Settlement(s) + " is under siege: no guard party can get out";
            if (IgLink.GuardsOf(s) != null) return Names.Settlement(s) + " already has a guard party out (order it home first, or give it patrol or escort)";
            MobileParty g = s.Town.GarrisonParty;
            if (g == null || g.MemberRoster.TotalHealthyCount <= 0) return Names.Settlement(s) + "'s garrison has no one fit to march";
            List<KeyValuePair<string, int>> picks = GarrisonMath.Pick(TroopsOf(g, IgLink.TroopList(SettingsFor(s))), n, pick);
            if (picks.Sum(kv => kv.Value) <= 0) return "no one to send";
            MobileParty party = IgLink.NewGuards(s, !IsOwnClan(s));
            if (party == null) return "no guard party could be made at " + Names.Settlement(s);
            if (!IgLink.MoveTroops(g, AsCharacters(picks), party.Party))
            {
                IgLink.RemoveParty(party);
                return "the troops could not be handed to the guard party";
            }
            moved = party.MemberRoster.TotalManCount;
            IgLink.SetSetOutSize(s, moved);
            IgLink.GuardsOrder(s, escort);
            Diag.Event("garrison", "guards out", new { holding = s.StringId, men = moved, pick, escort = escort?.StringId });
            return null;
        }

        /// <summary>A vassal's holding with guards_auto: its guard party out at the plan's numbers once the garrison passes guards_at (null: none went out).</summary>
        private static string VassalGuards(Planned p)
        {
            if (p.Plan.Switch("guards_auto") != true) return null;
            double? at = p.Plan.Number("guards_at"), size = p.Plan.Number("guards_size");
            Settlement s = p.Settlement;
            if (!at.HasValue || !size.HasValue || s.IsUnderSiege || IgLink.GuardsOf(s) != null) return null;
            int garrison = s.Town.GarrisonParty?.Party.NumberOfAllMembers ?? 0;
            if (garrison <= at.Value || garrison <= size.Value) return null;
            string why = GuardsOut(s, (int)size.Value, "mix", null, out int moved);
            return why == null ? Names.Settlement(s) + "'s guard party went out to patrol (" + moved + " men; its garrison passed " + PlanFields.Plain(at.Value) + ")" : null;
        }

        // ---------- the lords' draw rule ----------

        /// <summary>Does the plan at this holding say who takes troops (draw set either way)? Then the game's rule and TFAOMFixes' stand aside here.</summary>
        public static bool DrawOwns(Settlement s) => PlanAt(s)?.Plan.Switch("draw").HasValue == true;

        /// <summary>
        /// How many men lords may still take out of this garrison by the plan in force, for an order that takes men by a limit of its own (a recruiting order's garrison_floor, which until
        /// Dec 25 never looked at the plan). No plan here: no limit.
        /// </summary>
        public static int LordsMayTake(Settlement s) => PlanAt(s) is Planned p ? GarrisonMath.LordsMayTake(p.Plan, s.Town?.GarrisonParty?.MemberRoster.TotalManCount ?? 0) : int.MaxValue;

        /// <summary>May lords leave troops here by the game's own rule? (A plan's lords_leave; true where none says.)</summary>
        public static bool LeaveAllowed(Settlement s) => PlanAt(s)?.Plan.Switch("lords_leave") != false;

        /// <summary>Game's thread, a party entering a holding: a lord of its own clan takes troops by its plan.</summary>
        public static void OnEntered(MobileParty party, Settlement s)
        {
            if (_realm == null || party == null || s == null || !s.IsFortification) return;
            if (!DrawOwns(s)) return;
            Draw(party, s, true);
        }

        private static void DailyDraw()
        {
            foreach (Planned p in PlansById.Values.ToList())
            {
                if (p.Plan.Switch("draw") != true) continue;
                foreach (MobileParty m in p.Settlement.Parties.ToList()) Draw(m, p.Settlement, false);
            }
        }

        /// <summary>How many a lord of the holding's own clan takes now, and takes them (0: none).</summary>
        internal static int Draw(MobileParty party, Settlement s, bool entering)
        {
            Planned p = PlanAt(s);
            if (p == null || p.Plan.Switch("draw") != true) return 0;
            if (!party.IsLordParty || !party.IsActive || party.IsDisbanding || party.IsMainParty) return 0;
            Hero lead = party.LeaderHero;
            if (lead == null || lead == Hero.MainHero || lead.Clan == null || lead.Clan != s.OwnerClan) return 0;   // only from his own clan's holdings
            if (s.IsUnderSiege || s.Town?.GarrisonParty == null) return 0;
            if (p.Plan.Switch("draw_over_wages") != true && party.IsWageLimitExceeded()) return 0;
            MobileParty g = s.Town.GarrisonParty;
            TroopRoster roster = g.MemberRoster;
            string key = party.StringId + "@" + s.StringId;
            int already = TakenToday.TryGetValue(key, out int t) ? t : 0;
            int n = GarrisonMath.DrawCount(party.Party.PartySizeLimit - party.Party.NumberOfAllMembers, roster.TotalManCount, roster.TotalHealthyCount,
                                           p.Plan.Number("draw_floor") ?? 0, p.Plan.Number("draw_max") ?? 0, already);
            if (n <= 0) return 0;
            List<KeyValuePair<string, int>> picks = GarrisonMath.Pick(TroopsOf(g, IgLink.TroopList(SettingsFor(s))), n, p.Plan.Word("draw_pick") ?? "mix");
            int got = 0;
            foreach (Tuple<CharacterObject, int> c in AsCharacters(picks))
            {
                roster.AddToCounts(c.Item1, -c.Item2);
                party.MemberRoster.AddToCounts(c.Item1, c.Item2);
                got += c.Item2;
            }
            if (got <= 0) return 0;
            TakenToday[key] = already + got;
            DrawnToday[s.StringId] = (DrawnToday.TryGetValue(s.StringId, out int d) ? d : 0) + got;
            Diag.Event("garrison", "lord took", new { lord = lead.StringId, holding = s.StringId, men = got, garrison = roster.TotalManCount, entering });
            return got;
        }

        public static int DrawnAt(string holding) => DrawnToday.TryGetValue(holding, out int n) ? n : 0;

        // ---------- what it did ----------

        internal static void Note(string what)
        {
            string line = Text.When(CampaignTime.Now.ToHours) + ": " + what + ".";
            Recent.Add(line);
            while (Recent.Count > 40) Recent.RemoveAt(0);
            Log.Line("garrison keeper: " + what);
            Diag.Event("garrison", "kept", new { what });
        }

        // ---------- at a load, at a save ----------

        private static string FileFor(string save)
        {
            char[] bad = Path.GetInvalidFileNameChars();
            string safe = new string(save.Trim().Select(ch => bad.Contains(ch) ? '_' : ch).ToArray());
            return Path.Combine(Paths.Data(Bridge.CampaignId), "garrisons", (safe.Length > 0 ? safe : "_") + ".json");
        }

        /// <summary>Game's thread, after a save was written: the plans written down beside it (never in it). hours: the save's own, since at "save and exit" the campaign and its clock are gone (Dec 23).</summary>
        public static void OnSaved(string save, double hours)
        {
            if (string.IsNullOrEmpty(save)) return;
            if (Book.Empty && Recent.Count == 0) return;
            var o = new JObject
            {
                ["type"] = "garrisons_at_save", ["save"] = save, ["hours"] = hours, ["date"] = Text.When(hours),
                ["book"] = Book.ToJson(), ["recent"] = new JArray(Recent.Cast<object>().ToArray()), ["zero_told"] = Zeros.ToJson()
            };
            string file = FileFor(save), text = o.ToString(Formatting.Indented);
            CarryOn.PostSaveWrite("garrison plans kept for the save", () => Files.Overwrite(file, text));
        }

        /// <summary>Game's thread, at a load: the plans written down at this save at this hour taken back (else none).</summary>
        public static void AtLoad(string save, double loadedAt)
        {
            Book = new GarrisonBook();
            Recent.Clear();
            DrawnToday.Clear();
            TakenToday.Clear();
            DismissedToday.Clear();
            PlansById.Clear();
            VassalObjects.Clear();
            GuardHideouts.Reset();
            Zeros.Reset(null);
            VassalMadeFrom.Clear();
            _realm = null;
            _day = -1;
            // a file that is not there, of another save or hour, or not readable: said to me and the lieutenant when there was something to lose (Dec 23, CarryOn.PlansNotTaken)
            bool taken = string.IsNullOrEmpty(save) || double.IsNaN(loadedAt);
            string why = null;
            try
            {
                if (!taken)
                {
                    string file = FileFor(save);
                    if (File.Exists(file))
                    {
                        JObject o = JObject.Parse(File.ReadAllText(file));
                        why = CarryOn.NotOwn(o, save, loadedAt);
                        if (why == null)
                        {
                            Book = GarrisonBook.FromJson(o["book"] as JObject);
                            foreach (JToken l in (o["recent"] as JArray ?? new JArray())) Recent.Add((string)l);
                            Zeros.Reset(o["zero_told"] as JArray);
                            taken = true;
                            Log.Line("garrison keeper: " + Book.Templates.Count + " templates and " + Book.Holdings.Count + " holdings' plans taken back from " + save);
                        }
                        else Log.Line("garrison keeper: the plans' file of the save " + save + " " + why + ": none taken back");
                    }
                }
            }
            catch (Exception e)
            {
                Diag.Error("taking back the garrison plans of the save " + save, e);
                why = "cannot be read";
            }
            if (!taken) CarryOn.PlansNotTaken(save, why);
            CheckActive();
            GarrisonFacts.Publish();
        }

        /// <summary>Game's thread, a clan came to the realm or left it, with its castles (Dec 25): what came is new from this moment, so that a save made before the next day's keeping knows it.</summary>
        public static void OnClanMoved()
        {
            if (_realm != null) Rebuild();
        }

        /// <summary>Game's thread, a holding changed hands: its plan follows its new owner's kind (or stops, out of the realm).</summary>
        public static void OnOwnerChanged(Settlement s)
        {
            if (_realm == null || s == null || !s.IsFortification) return;
            Rebuild();
        }

        /// <summary>Every holding of the realm with a plan in force now (for the facts and the console).</summary>
        internal static IEnumerable<Planned> All => PlansById.Values;
    }
}
