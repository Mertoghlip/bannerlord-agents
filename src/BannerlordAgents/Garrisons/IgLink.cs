using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;

namespace BannerlordAgents.Garrisons
{
    /// <summary>
    /// Improved Garrisons (v4.2.0.7, read in its decompiled code on Dec 18; docs/GARRISONS.md), reached by name at run time as Party AI Controls is (PacLink):
    /// a holding's settings object (GarrisonBehavior.GetTownSettings), its guard parties, recruiters and transfer parties, the troop mover between two
    /// parties, and the activity log's costs. Game's thread only. Never writes the mod's options file or its saved settings file: the settings objects it
    /// keeps for the player's clan are its own and it saves them itself; the ones we hand it for vassals' holdings live only in memory (GarrisonKeeper).
    /// </summary>
    internal static class IgLink
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static bool _tried;
        private static string _why = "not looked for yet";

        private static PropertyInfo _mainBehavior, _mainPartyBehavior, _mainParty, _mainLogs;
        private static MethodInfo _getTownSettings, _setTroopsByName, _getTroopList, _moveTroops, _removeParty;
        private static Type _settingsType, _templateType, _patrolType, _escortType;
        private static readonly Dictionary<string, PropertyInfo> Props = new Dictionary<string, PropertyInfo>(StringComparer.Ordinal);
        private static FieldInfo _guardsField, _recruitersField, _transfersField, _aiParty;
        private static MethodInfo _newGuards, _guardsOf, _isGuards, _newRecruiter, _hasRecruiter, _recruiterOf, _allRecruiters, _newTransfer, _hasTransfer, _allTransfers, _transferHome, _guardsHome;
        private static MethodInfo _giveOrder, _guardsReturn, _recruiterReturn, _getLog, _allGuards;
        private static PropertyInfo _initialSize, _templateName;
        private static FieldInfo _logWeeklyRecruit, _logWeeklyTrain;
        private static PropertyInfo _logDailyRecruits, _logDailyUpgrades;

        /// <summary>The mod is loaded and every member we use was found.</summary>
        public static bool Ready => Find();
        public static string Why { get { Find(); return _why; } }
        public static Type SettingsType { get { Find(); return _settingsType; } }
        public static MethodInfo GetTownSettingsMethod { get { Find(); return _getTownSettings; } }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Find()
        {
            if (_tried) return _settingsType != null && _getTownSettings != null && _mainBehavior != null;
            _tried = true;
            try
            {
                Type main = HarmonyLib.AccessTools.TypeByName("ImprovedGarrisons.Main");
                if (main == null) { _why = "Improved Garrisons is not loaded"; return false; }
                Type behavior = HarmonyLib.AccessTools.TypeByName("ImprovedGarrisons.SaveSystem.GarrisonBehavior");
                _settingsType = HarmonyLib.AccessTools.TypeByName("ImprovedGarrisons.SaveSystem.SaveData.DataTypes.GarrisonSettings");
                _templateType = HarmonyLib.AccessTools.TypeByName("ImprovedGarrisons.SaveSystem.SaveData.DataTypes.TrainingTemplate");
                _patrolType = HarmonyLib.AccessTools.TypeByName("ImprovedGarrisons.AI.Orders.PartyOrder.OrderPatrol");
                _escortType = HarmonyLib.AccessTools.TypeByName("ImprovedGarrisons.AI.Orders.PartyOrder.OrderEscort");
                _mainBehavior = main.GetProperty("GarrisonBehavior", Any);
                _mainPartyBehavior = main.GetProperty("GarrisonPartyBehavior", Any);
                _mainParty = main.GetProperty("PartyManagement", Any);
                _mainLogs = main.GetProperty("ActivityLogManager", Any);
                _getTownSettings = behavior?.GetMethod("GetTownSettings", Any, null, new[] { typeof(Town) }, null);
                if (_settingsType != null) foreach (PropertyInfo p in _settingsType.GetProperties(BindingFlags.Instance | BindingFlags.Public)) Props[p.Name] = p;
                _setTroopsByName = _templateType?.GetMethod("SetTroops", Any, null, new[] { typeof(Dictionary<string, int>) }, null);
                _getTroopList = _templateType?.GetMethod("GetTroopList", Any, null, Type.EmptyTypes, null);
                _templateName = _templateType?.GetProperty("Name", Any);
                Type partyBehavior = HarmonyLib.AccessTools.TypeByName("ImprovedGarrisons.Behaviours.GarrisonPartyBehavior");
                _moveTroops = partyBehavior?.GetMethod("TransferTroopsFromPartyToParty", Any);
                _removeParty = partyBehavior?.GetMethod("RemovePartyHelper", Any, null, new[] { typeof(MobileParty) }, null);
                Type pm = HarmonyLib.AccessTools.TypeByName("ImprovedGarrisons.AI.AIManagers.PartyManager");
                _guardsField = pm?.GetField("mobileGarrisonManagement", Any);
                _recruitersField = pm?.GetField("garrisonRecruiterPartyManagement", Any);
                _transfersField = pm?.GetField("transferPartyManagement", Any);
                Type mg = HarmonyLib.AccessTools.TypeByName("ImprovedGarrisons.AI.AIManagers.MobileGarrisonManager");
                _newGuards = mg?.GetMethod("CreateMobileGarrison", Any, null, new[] { typeof(Settlement), typeof(Settlement), typeof(bool), typeof(bool) }, null);
                _guardsOf = mg?.GetMethod("GetMobileGarrisonPartyOfSettlement", Any, null, new[] { typeof(Settlement) }, null);
                _isGuards = mg?.GetMethod("IsMobileGarrisonParty", Any, null, new[] { typeof(MobileParty) }, null);
                _guardsHome = mg?.GetMethod("GetMobileGarrisonHome", Any, null, new[] { typeof(MobileParty) }, null);
                _allGuards = mg?.GetMethod("GetAllMobileGarrisons", Any, null, Type.EmptyTypes, null);
                Type rm = HarmonyLib.AccessTools.TypeByName("ImprovedGarrisons.AI.AIManagers.GarrisonRecruiterPartyManager");
                _newRecruiter = rm?.GetMethod("CreateGarrisonRecruiterParty", Any, null, new[] { typeof(Settlement), typeof(Settlement), typeof(bool) }, null);
                _hasRecruiter = rm?.GetMethod("SettlementHasARecruiter", Any, null, new[] { typeof(Settlement) }, null);
                _recruiterOf = rm?.GetMethod("GetRecruiterOfSettlement", Any, null, new[] { typeof(Settlement) }, null);
                _allRecruiters = rm?.GetMethod("GetAllRecruiters", Any, null, Type.EmptyTypes, null);
                Type tm = HarmonyLib.AccessTools.TypeByName("ImprovedGarrisons.AI.AIManagers.TransferPartyManager");
                _newTransfer = tm?.GetMethod("CreateNewTransferParty", Any, null, new[] { typeof(Settlement), typeof(Settlement) }, null);
                _hasTransfer = tm?.GetMethod("SettlementHasTransferParty", Any, null, new[] { typeof(Settlement) }, null);
                _allTransfers = tm?.GetMethod("GetAllTransferParties", Any, null, Type.EmptyTypes, null);
                _transferHome = tm?.GetMethod("GetTransferPartyHome", Any, null, new[] { typeof(MobileParty) }, null);
                Type ai = HarmonyLib.AccessTools.TypeByName("ImprovedGarrisons.AI.AITypes.ImprovedPartyAi");
                _aiParty = ai?.GetField("mobileParty", Any);
                _giveOrder = ai?.GetMethod("GiveAndExecuteOrder", Any);
                _initialSize = ai?.GetProperty("InitialSize", Any);
                _guardsReturn = HarmonyLib.AccessTools.TypeByName("ImprovedGarrisons.AI.AITypes.MobileGarrison")?.GetMethod("SetReturnMode", Any, null, Type.EmptyTypes, null);
                _recruiterReturn = HarmonyLib.AccessTools.TypeByName("ImprovedGarrisons.AI.AITypes.GarrisonRecruiter")?.GetMethod("SetReturnMode", Any, null, Type.EmptyTypes, null);
                Type logs = HarmonyLib.AccessTools.TypeByName("ImprovedGarrisons.ActivityLogging.ActivityLogManager");
                _getLog = logs?.GetMethod("GetActivityLog", Any, null, new[] { typeof(Town) }, null);
                Type log = HarmonyLib.AccessTools.TypeByName("ImprovedGarrisons.ActivityLogging.ActivityLog");
                _logWeeklyRecruit = log?.GetField("WeeklyRecruitmentCosts", Any);
                _logWeeklyTrain = log?.GetField("WeeklyTrainingCosts", Any);
                _logDailyRecruits = log?.GetProperty("DailyRecruits", Any);
                _logDailyUpgrades = log?.GetProperty("DailyUpgrades", Any);
                var missing = new List<string>();
                void Need(object m, string what) { if (m == null) missing.Add(what); }
                Need(_mainBehavior, "Main.GarrisonBehavior"); Need(_getTownSettings, "GetTownSettings"); Need(_settingsType, "GarrisonSettings"); Need(_setTroopsByName, "TrainingTemplate.SetTroops");
                Need(_mainParty, "Main.PartyManagement"); Need(_newGuards, "CreateMobileGarrison"); Need(_guardsOf, "GetMobileGarrisonPartyOfSettlement"); Need(_newRecruiter, "CreateGarrisonRecruiterParty");
                Need(_newTransfer, "CreateNewTransferParty"); Need(_moveTroops, "TransferTroopsFromPartyToParty"); Need(_aiParty, "ImprovedPartyAi.mobileParty"); Need(_giveOrder, "GiveAndExecuteOrder");
                Need(_patrolType, "OrderPatrol"); Need(_escortType, "OrderEscort");
                foreach (string p in PlanFields.All.Where(f => f.Ig != null && f.Kind != FieldKind.Troops).Select(f => f.Ig).Concat(new[] { "MaxRecruitThreshold", "Template", PlanFields.RecruiterCultureIg }))
                    if (!Props.ContainsKey(p)) missing.Add("GarrisonSettings." + p);
                if (_settingsType == null || _getTownSettings == null || _mainBehavior == null) { _why = "Improved Garrisons' settings could not be found (" + string.Join(", ", missing) + ")"; _settingsType = null; return false; }
                _why = missing.Count == 0 ? "found" : "found, but not: " + string.Join(", ", missing);
                return true;
            }
            catch (Exception e)
            {
                _why = "looking for Improved Garrisons failed (" + e.GetType().Name + ": " + e.Message + ")";
                Diag.Swallowed("finding Improved Garrisons", e);
                _settingsType = null;
                return false;
            }
        }

        private static object Behavior => _mainBehavior?.GetValue(null, null);
        private static object Manager(FieldInfo f) { object pm = _mainParty?.GetValue(null, null); return pm != null ? f?.GetValue(pm) : null; }

        // ---------- settings ----------

        /// <summary>The settings Improved Garrisons gives a holding (its own object for the player's clan; a fresh shared one for others, unless ours stands in).</summary>
        public static object SettingsOf(Town t) => Ready && t != null ? _getTownSettings.Invoke(Behavior, new object[] { t }) : null;

        /// <summary>A new settings object, as the mod makes one (its options' defaults), with every setting of another copied in, its troop list too.</summary>
        public static object NewSettingsLike(object from)
        {
            if (!Ready) return null;
            object o = Activator.CreateInstance(_settingsType);
            if (from == null) return o;
            foreach (PropertyInfo p in Props.Values)
            {
                if (!p.CanRead || !p.CanWrite || p.Name == "Template") continue;
                try { p.SetValue(o, p.GetValue(from, null), null); } catch (Exception e) { Diag.Swallowed("copying a garrison setting", e); }
            }
            SetTroopList(o, TroopList(from));
            return o;
        }

        public static object Get(object settings, string prop)
            => settings != null && Props.TryGetValue(prop, out PropertyInfo p) ? p.GetValue(settings, null) : null;

        /// <summary>Sets one setting (bool, int, float or string, converted to its own type); false when it is not there.</summary>
        public static bool Set(object settings, string prop, object value)
        {
            if (settings == null || !Props.TryGetValue(prop, out PropertyInfo p) || !p.CanWrite) return false;
            Type t = p.PropertyType;
            object v = value == null ? null : t == typeof(string) ? value.ToString() : Convert.ChangeType(value, t, Text.Inv);
            p.SetValue(settings, v, null);
            return true;
        }

        public static Dictionary<string, int> TroopList(object settings)
        {
            object t = Get(settings, "Template");
            if (t == null || _getTroopList == null) return new Dictionary<string, int>(StringComparer.Ordinal);
            return _getTroopList.Invoke(t, null) is Dictionary<string, int> d ? new Dictionary<string, int>(d, StringComparer.Ordinal) : new Dictionary<string, int>(StringComparer.Ordinal);
        }

        /// <summary>The settings' troop list replaced (a fresh "Default" list when it had none).</summary>
        public static void SetTroopList(object settings, Dictionary<string, int> troops)
        {
            if (settings == null || _templateType == null || _setTroopsByName == null) return;
            object t = Get(settings, "Template");
            if (t == null)
            {
                t = Activator.CreateInstance(_templateType, "Default");
                Props["Template"].SetValue(settings, t, null);
            }
            _setTroopsByName.Invoke(t, new object[] { new Dictionary<string, int>(troops ?? new Dictionary<string, int>(), StringComparer.Ordinal) });
        }

        // ---------- parties ----------

        private static MobileParty PartyOfAi(object ai) => ai != null ? _aiParty?.GetValue(ai) as MobileParty : null;

        private static object GuardsAi(Settlement s) => s != null && _guardsOf != null ? _guardsOf.Invoke(Manager(_guardsField), new object[] { s }) : null;

        /// <summary>The holding's guard party out on the map (null: none).</summary>
        public static MobileParty GuardsOf(Settlement s) => PartyOfAi(GuardsAi(s));

        public static bool IsGuards(MobileParty p) => p != null && _isGuards != null && (bool)_isGuards.Invoke(Manager(_guardsField), new object[] { p });

        /// <summary>The holding's guard party's order object now (the mod's OrderPatrol while it patrols), or null (module 0.33.0, GuardHideouts).</summary>
        public static object GuardsCurrentOrder(Settlement s)
        {
            object ai = GuardsAi(s);
            return ai?.GetType().GetProperty("CurrentOrder", Any)?.GetValue(ai, null);
        }

        /// <summary>What the holding's guard party is doing (patrol, escort, returning, ...) by its order's kind, or null.</summary>
        public static string GuardsDoing(Settlement s)
        {
            object ai = GuardsAi(s);
            if (ai == null) return null;
            object order = ai.GetType().GetProperty("CurrentOrder", Any)?.GetValue(ai, null);
            string kind = order?.GetType().Name ?? "";
            if (kind.EndsWith("Patrol")) return "patrolling";
            if (kind.EndsWith("Escort")) return "escorting";
            if (kind.EndsWith("Defense")) return "defending";
            if (kind.EndsWith("MergeGarrison")) return "going home";
            return kind.Length > 0 ? kind.Replace("Order", "").ToLowerInvariant() : "waiting";
        }

        /// <summary>A new, empty guard party of the holding at its gate (npc: one of a computer's holding: the mod then sends the player no messages about it).</summary>
        public static MobileParty NewGuards(Settlement s, bool npc)
        {
            object pb = _newGuards?.Invoke(Manager(_guardsField), new object[] { s, s, npc, false });
            return (pb as PartyBase)?.MobileParty;
        }

        /// <summary>Gives the holding's guard party a patrol round its holding, or an escort of a party (null: patrol).</summary>
        public static bool GuardsOrder(Settlement s, MobileParty escort)
        {
            object ai = GuardsAi(s);
            if (ai == null || _giveOrder == null) return false;
            object order = escort != null ? Activator.CreateInstance(_escortType, escort) : Activator.CreateInstance(_patrolType, s);
            _giveOrder.Invoke(ai, new[] { order });
            return true;
        }

        public static bool GuardsHome(Settlement s)
        {
            object ai = GuardsAi(s);
            if (ai == null || _guardsReturn == null) return false;
            _guardsReturn.Invoke(ai, null);
            return true;
        }

        /// <summary>Tells the guard party how many men it set out with (its return share counts from it).</summary>
        public static void SetSetOutSize(Settlement s, int men)
        {
            object ai = GuardsAi(s);
            try { _initialSize?.SetValue(ai, men, null); } catch (Exception e) { Diag.Swallowed("a guard party's starting size", e); }
        }

        public static bool HasRecruiter(Settlement s) => s != null && _hasRecruiter != null && (bool)_hasRecruiter.Invoke(Manager(_recruitersField), new object[] { s });

        public static MobileParty RecruiterOf(Settlement s)
        {
            object r = s != null ? _recruiterOf?.Invoke(Manager(_recruitersField), new object[] { s }) : null;
            return PartyOfAi(r);
        }

        /// <summary>Sends a recruiter party out of the holding with an escort the mod picks from the garrison (null: it could not).</summary>
        public static MobileParty NewRecruiter(Settlement s)
            => (_newRecruiter?.Invoke(Manager(_recruitersField), new object[] { s, s, true }) as PartyBase)?.MobileParty;

        public static bool RecruiterHome(Settlement s)
        {
            object r = s != null ? _recruiterOf?.Invoke(Manager(_recruitersField), new object[] { s }) : null;
            if (r == null || _recruiterReturn == null) return false;
            _recruiterReturn.Invoke(r, null);
            return true;
        }

        public static bool HasTransfer(Settlement s) => s != null && _hasTransfer != null && (bool)_hasTransfer.Invoke(Manager(_transfersField), new object[] { s });

        /// <summary>A new, empty transfer party from one holding to another (null: no way there).</summary>
        public static MobileParty NewTransfer(Settlement from, Settlement to)
            => (_newTransfer?.Invoke(Manager(_transfersField), new object[] { from, to }) as PartyBase)?.MobileParty;

        /// <summary>Every transfer party on the map with the holding it is bound for.</summary>
        public static List<KeyValuePair<MobileParty, Settlement>> Transfers()
        {
            var list = new List<KeyValuePair<MobileParty, Settlement>>();
            object tm = Manager(_transfersField);
            if (tm == null || _allTransfers == null) return list;
            if (_allTransfers.Invoke(tm, null) is IEnumerable all)
                foreach (MobileParty p in all.OfType<MobileParty>())
                    if (p != null && p.IsActive) list.Add(new KeyValuePair<MobileParty, Settlement>(p, _transferHome?.Invoke(tm, new object[] { p }) as Settlement ?? p.HomeSettlement));
            return list;
        }

        /// <summary>Every guard party on the map (with its holding).</summary>
        public static List<KeyValuePair<MobileParty, Settlement>> AllGuards()
        {
            var list = new List<KeyValuePair<MobileParty, Settlement>>();
            object mg = Manager(_guardsField);
            if (mg == null || _allGuards == null) return list;
            if (_allGuards.Invoke(mg, null) is IEnumerable all)
                foreach (MobileParty p in all.OfType<MobileParty>())
                    if (p != null && p.IsActive) list.Add(new KeyValuePair<MobileParty, Settlement>(p, _guardsHome?.Invoke(mg, new object[] { p }) as Settlement));
            return list;
        }

        /// <summary>Moves troops from one party to another the mod's own way; false when it would not.</summary>
        public static bool MoveTroops(MobileParty from, List<Tuple<CharacterObject, int>> troops, PartyBase to)
        {
            object pb = _mainPartyBehavior?.GetValue(null, null);
            if (pb == null || _moveTroops == null) return false;
            return _moveTroops.Invoke(pb, new object[] { from, troops, to }) is bool b && b;
        }

        public static void RemoveParty(MobileParty p)
        {
            object pb = _mainPartyBehavior?.GetValue(null, null);
            try { _removeParty?.Invoke(pb, new object[] { p }); } catch (Exception e) { Diag.Swallowed("removing a garrison mod party", e); }
        }

        // ---------- the activity log ----------

        /// <summary>The holding's recruiting and training costs over the last week, and its recruits and promotions today, from the mod's activity log.</summary>
        public static bool Costs(Town t, out double weeklyRecruit, out double weeklyTrain, out int recruitsToday, out int upgradesToday)
        {
            weeklyRecruit = weeklyTrain = 0;
            recruitsToday = upgradesToday = 0;
            object logs = _mainLogs?.GetValue(null, null);
            object log = logs != null && t != null ? _getLog?.Invoke(logs, new object[] { t }) : null;
            if (log == null) return false;
            weeklyRecruit = Convert.ToDouble(_logWeeklyRecruit?.GetValue(log) ?? 0f, Text.Inv);
            weeklyTrain = Convert.ToDouble(_logWeeklyTrain?.GetValue(log) ?? 0f, Text.Inv);
            recruitsToday = Convert.ToInt32(_logDailyRecruits?.GetValue(log, null) ?? 0, Text.Inv);
            upgradesToday = Convert.ToInt32(_logDailyUpgrades?.GetValue(log, null) ?? 0, Text.Inv);
            return true;
        }
    }
}
