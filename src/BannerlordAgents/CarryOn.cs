using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using BannerlordAgents.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Library;

namespace BannerlordAgents
{
    /// <summary>
    /// The orders in force carried across a reload of the same save (0.13.5, Oct 29: the test logs and the
    /// agents' records must survive the game being closed and reloaded into the same save, so the test continues when I have to step
    /// off the game and come back to it later). Orders live only in memory and every load clears them, so until now a run carried
    /// on from its save with every agent's lords left to the game's own AI until the agent ordered them again, and each tool's
    /// progress (a guard's refill, a siege's storm rules, a circuit's visits) was lost. Now at every save the orders in force are
    /// written down beside the save's history note, never in the save: each tool order with the very definition it runs, its
    /// settings, state and remembered values and its record so far, and each wage cap; one file per save name
    /// (data\(campaign)\orders\(save).json), overwritten when the save is, as the game overwrites the save. A load of that save at
    /// that hour finds it (the rule History uses for the save's note) and carries each order on: the lord held again and checked
    /// as at any order's start (alive, free, leading his party in the realm, obeying its agent), the realm's agent the same folder
    /// and live, the tool in the state it was in, its move given again. The agent's first look says what carried on and what
    /// could not. Game's thread, except the writing and the tools' side (worker).
    /// </summary>
    internal static class CarryOn
    {
        /// <summary>A save's file is its own only at the hour it was made (as History finds a save's note).</summary>
        private const double SameHour = 0.05;

        // worker: what each realm's first look since the load says of its orders carried on
        private static readonly Dictionary<string, string> Told = new Dictionary<string, string>(StringComparer.Ordinal);

        public static string FileFor(string campaignDir, string save) => Path.Combine(campaignDir, "orders", Safe(save) + ".json");

        private static string Safe(string save)
        {
            char[] bad = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder();
            foreach (char ch in save.Trim()) sb.Append(bad.Contains(ch) ? '_' : ch);
            return sb.Length > 0 ? sb.ToString() : "_";
        }

        // ---------- at a save ----------

        /// <summary>
        /// Game's thread, after a save was written: the orders in force written down for it, as they were taken down when it began (SaveMoment). It asks nothing of the campaign, which
        /// "save and exit" has ended by now.
        /// </summary>
        public static void OnSaved(string save, SaveMoment at)
        {
            if (at == null || string.IsNullOrEmpty(save)) return;
            double hours = at.Hours;
            // a list that could not be taken down then is tried once more: with none, no file is written, and a load says so
            List<JObject> held = at.Orders ?? Orders.KeepForSave();
            List<JObject> caps = at.Wages ?? Wages.KeepForSave();
            string file = FileFor(Paths.Data(at.Campaign), save), load = at.Load;
            // the lieutenant's orders agreed to and not yet given (0.19.2): not in force, so not in the save; the ruler is told now, the lieutenant at a load of it
            int waiting = Lieutenant.WaitingOrders, answers = Lieutenant.WaitingAnswers;
            List<int> chats = Lieutenant.WaitingChats;
            int fronts = FrontTalk.WaitingIn(at.Front);   // and those of a front in its hands (Dec 30)
            if (waiting + fronts > 0)
            {
                try { Lieutenant.SavedWhileWaiting(save, waiting, answers, fronts); }
                catch (Exception e) { Diag.Error("telling the ruler his lieutenant's orders are not in the save", e); }
            }
            Lieutenant.NotToldYet(ref waiting, ref answers, chats);   // and those a save before this one did not hold, while the lieutenant has not been told (Dec 25)
            // the agents' orders and acts still waiting for the clock (Dec 23): carried out after this moment or never, so not in the save; a load of it tells each agent
            JObject agents = WaitingNow();
            JArray grain = at.Grain;
            JObject front = at.Front, words = at.Words;
            JArray rests = at.Rests ?? new JArray();   // empty: none held then, whatever stands there by the time it is written
            // the urgent lane, as each hour's tool steps are: the tools are written as they stood at the hour the save was made in
            // whether garrison plans stood then: their own file is beside this one, and a load without it can tell a loss from none set (Dec 23)
            bool plans = !Garrisons.GarrisonKeeper.Book.Empty;
            bool sieges = OldSieges.Count == 0;   // the lieutenant has been told of its sieges from before the limit for pulling back, or there was none
            PostSaveWrite("orders kept for the save", () => Write(file, save, hours, load, held, caps, waiting, answers, agents, plans, chats, grain, sieges, front, rests, words));
        }

        // module 0.27.8: the save's own writes (its orders file here, its history note in BridgeBehavior) not done yet
        private static int _saveWrites;
        // of those, the ones waiting their turn behind a load's reset (PostSure): while any does, the next waits behind it, so an older save's file never lands on a newer one's
        private static int _inTurn;

        /// <summary>
        /// Module 0.27.8 (Nov 30, run 20261130-0840-C2: the helper was ten in-game hours behind with 1,165 jobs waiting when the autopilot saved TEST AUTO C2 and quit
        /// a second later; neither the save's orders file nor its history note was written, so the next load carried no order on). Any of a save's writes still waiting
        /// for the helper: the autopilot's save is done, and its quit goes ahead, only once they are written.
        /// </summary>
        public static bool SaveWritesPending => Volatile.Read(ref _saveWrites) > 0;

        /// <summary>The longest the game's thread is held for a save's files once the campaign is left or the game is closing.</summary>
        internal static int ExitWaitMs = 8000;   // set only by the smoke test

        /// <summary>
        /// Game's thread, with the campaign left at "save and exit" (save: its name) or the game closing (null): held until the helper has written what it was asked to, the save's files
        /// first (Dec 23, KNOWN-FAULTS 78: the helper's thread dies with the game, which may close a second after the save). At most ExitWaitMs, and the log says when that was not enough:
        /// a stuck disk never keeps the game from closing. Idle, the helper answers at once.
        /// </summary>
        internal static void HoldForWrites(string save)
        {
            try
            {
                long t = System.Diagnostics.Stopwatch.GetTimestamp();
                Chronicle.BeforeExit();
                bool done = Background.Finish(ExitWaitMs);
                double ms = Math.Round(Perf.Ms(t), 1);
                Diag.Event("orders", "held for the save's files", new { save, done, ms, save_files_waiting = SaveWritesPending });
                if (done) return;
                string text = (save != null ? "The campaign was left with the save " + save : "The game is closing") + ", and after " + (ExitWaitMs / 1000) + " s the background helper had still not finished (busy with: "
                              + (Background.CurrentJob ?? "nothing") + "). " + (SaveWritesPending ? "Not all of the save's own files (orders, garrison plans, run record, history note) are written yet; without its orders file a load of that save carries no order on." : "The save's own files are written.");
                // straight to watchdog.log: the rest of the log is the helper's to write
                Diag.Alarm("save_files_late", text, false, new { save, busy_with = Background.CurrentJob, waiting = Background.Queued }, direct: true);
            }
            catch (Exception e) { Diag.Error("holding the exit for the save's files", e); }
        }

        /// <summary>One of a save's writes, on the urgent lane, counted until it is done (game's thread posts it).</summary>
        public static void PostSaveWrite(string name, Action write)
        {
            Interlocked.Increment(ref _saveWrites);
            try
            {
                bool inTurn = Background.HelperBehind || Volatile.Read(ref _inTurn) > 0;
                if (inTurn) Interlocked.Increment(ref _inTurn);
                void Job()
                {
                    try { write(); }
                    finally
                    {
                        Interlocked.Decrement(ref _saveWrites);
                        if (inTurn) Interlocked.Decrement(ref _inTurn);
                    }
                }
                // Dec 23: a save made before the helper has come to the loaded game waits its turn behind that load's reset; first in line it would write down the left game's runs.
                // Never dropped: it would count as pending until the game closes, and every later save or quit of the autopilot would wait for it
                if (inTurn) Background.PostSure(name, Job);
                else Background.PostFirst(name, Job);
            }
            catch
            {
                Interlocked.Decrement(ref _saveWrites);
                throw;
            }
        }

        internal static void Write(string file, string save, double hours, string load, List<JObject> held, List<JObject> caps, int lieutenantWaiting = 0, int lieutenantAnswers = 0, JObject agentsWaiting = null, bool? garrisonPlans = null, List<int> lieutenantChats = null, JArray grain = null, bool siegesTold = false, JObject front = null, JArray rests = null, JObject words = null)
        {
            var orders = new JArray();
            foreach (JObject h in held)
            {
                int id = (int?)h["tool_id"] ?? 0;
                JObject tool = id > 0 ? Runner.Export(id) : null;
                if (tool == null) continue;   // its tool ended meanwhile, or never started
                orders.Add(new JObject { ["hand"] = h, ["tool"] = tool, ["record"] = Outcomes.Export(id) });
            }
            // the self-waking agents' watches (0.18), as they stood
            JObject watches = Watches.ExportAll(hours);
            // 0.25.0 (item 14): each agent's newest poke and newest answered poke at the save, for the load rule that takes an answer written after it
            var pokes = new JObject();
            var answered = new JObject();
            foreach (RealmAgent ag in Agents.All)
            {
                if (ag?.Realm == null || ag.Channel == null) continue;
                pokes[ag.Realm] = ag.Channel.LastPoke;
                answered[ag.Realm] = ag.Channel.LastAnswered;
            }
            var o = new JObject
            {
                ["type"] = "orders_at_save", ["save"] = save, ["hours"] = hours, ["date"] = Text.When(hours), ["load"] = load,
                ["wall"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", Text.Inv), ["wall_utc"] = DateTime.UtcNow.ToString("o", Text.Inv),
                ["orders"] = orders, ["marching"] = new JArray(held.Where(h => (bool?)h["marching"] == true)), ["wages"] = new JArray(caps), ["watches"] = watches, ["pokes"] = pokes, ["answered"] = answered
            };
            if (lieutenantWaiting > 0) o["lieutenant_waiting"] = new JObject { ["orders"] = lieutenantWaiting, ["answers"] = lieutenantAnswers, ["chats"] = new JArray(lieutenantChats ?? new List<int>()) };
            if (agentsWaiting != null) o["waiting"] = agentsWaiting;
            if (garrisonPlans != null) o["garrison_plans"] = garrisonPlans.Value;
            // the gifts of grain under way (Dec 30, GrainGifts): out of their givers' inventories in the save, so what is not written here is lost at a load of it
            if (grain != null && grain.Count > 0) o["grain"] = grain;
            if (front != null) o["front"] = front;   // a front in my lieutenant's hands (Dec 30, FrontTalk)
            if (siegesTold) o["sieges_told"] = true;
            // what the realms' agents had told their armies' commanders for battles against me (battle-word.with-the-save), as it stood when the save began
            words = words ?? BattleWordWay.KeepForSave(hours);
            if (words.Count > 0) o[BattleWordWay.LookupName] = words;
            // what each realm's agent knows of the enemy hosts from before (Dec 30, reports.host-kept)
            JObject hosts = HostBook.KeepForSave();
            if (hosts.Count > 0) o["hosts"] = hosts;
            rests = rests ?? RetreatRest.Write(hours);   // and which armies keep away from me after a retreat (Dec 30, battle-retreat.rest-load)
            if (rests != null && rests.Count > 0) o["rests"] = rests;
            JObject sightings = SightBook.KeepForSave();   // and where it last saw the enemies out of its sight (orders.sightings-kept)
            if (sightings.Count > 0) o["sightings"] = sightings;
            if (!Files.Overwrite(file, o.ToString(Formatting.None), patient: true))
            {
                Diag.Alarm("orders_file_not_written", "The orders file of the save " + save + " could not be written (" + file + "), so a load of that save carries no order on.", true, new { save, file });
                return;
            }
            Diag.Event("orders", "kept for the save", new { save, orders = orders.Count, wages = caps.Count, watches = watches.Properties().Sum(p => (p.Value as JArray)?.Count ?? 0), lieutenant_waiting = lieutenantWaiting, file });
        }

        // ---------- at a load ----------

        /// <summary>
        /// Game's thread, at a load, after the agents of this load are known and Brain.Reset is posted: the orders written down at this
        /// save carried on. The tools' side follows on the worker, after its reset.
        /// </summary>
        public static void AtLoad(string save, double loadedAt)
        {
            _onTheMap = _lieutenantNote = null;
            OldSieges.Clear();
            JObject o = Read(save, loadedAt, out string why);
            GrainGifts.AtLoad(o?["grain"] as JArray);
            FrontTalk.AtLoad(o?["front"] as JObject);
            // before any order is carried on: its first move, given again, may be an attack that rests (Orders.Reset has cleared the table)
            RetreatRest.Read(o?["rests"], loadedAt);
            if (RetreatRest.Unnumbered(loadedAt).Count > 0) Background.Post("message numbers after a retreat", () => Orders.NumberRests(loadedAt));   // saved before the helper had put them in
            // the words to the realms' commanders at once, not at a realm's first hour: a battle can open before it (battle-word.with-the-save)
            BattleWordWay.AtLoad(o?[BattleWordWay.LookupName] as JObject);
            _ownFile = o != null;
            _plansAtSave = (bool?)o?["garrison_plans"];
            SetSaveMark(o);
            if (o == null)
            {
                // Dec 23 (KNOWN-FAULTS 78): said plainly to me and to every agent. Until now a file of another hour was one line in the log, a missing one nothing at all, and the agents
                // went on as if the orders they remember giving stood
                // with no agent switched on there is no order of theirs to miss (a save made without this module, played without agents): the log only
                if (why != null && !Bridge.Configs.Any(c => c.On)) { Log.Line("orders: the save " + save + ": " + why + "; no agent is switched on, so nothing is carried on"); if (GrainAtSave() > 0) Tell("grain_not_carried", save, why, GrainLost(save, why, GrainAtSave()), null); why = null; }
                if (why != null) TellNoFile(save, why);
                List<string> realms = why == null ? new List<string>() : Bridge.Configs.Select(c => c.Realm).Where(r => r != null).Distinct().ToList();
                Dictionary<string, int> grain = realms.ToDictionary(r => r, r => GrainAtSave(r));
                // a realm's agent also had words to its commander, which my lieutenant never has (battle-word.no-file)
                var gives = new HashSet<string>(Bridge.Configs.Where(c => c.Realm != null && !c.IsLieutenant).Select(c => c.Realm), StringComparer.Ordinal);
                Background.Post("orders carried on", () =>
                {
                    Told.Clear();
                    Watches.SetPending(null);
                    HostBook.AtLoad(null);
                    SightBook.AtLoad(null);
                    foreach (string realm in realms) Told[realm] = " " + NoFileForAgent(why, grain.TryGetValue(realm, out int g) ? g : 0, gives.Contains(realm));
                });
                return;
            }
            // the self-waking agents' watches (0.18): each realm's first hour takes its own up, checked again
            var watches = new Dictionary<string, JArray>(StringComparer.Ordinal);
            if (o["watches"] is JObject wo) foreach (JProperty p in wo.Properties()) if (p.Value is JArray wa) watches[p.Name] = wa;
            Background.Post("watches carried on", () => Watches.SetPending(watches));
            // and what was written down of the enemy hosts (Dec 30): none in a save from before
            var hosts = o["hosts"] as JObject;
            var sightings = o["sightings"] as JObject;
            Background.Post("enemy hosts carried on", () => { HostBook.AtLoad(hosts); SightBook.AtLoad(sightings); });
            var tools = new List<KeyValuePair<JObject, JObject>>();
            var refused = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            void Refuse(string realm, string what) { if (realm == null) return; if (!refused.TryGetValue(realm, out List<string> l)) refused[realm] = l = new List<string>(); l.Add(what); }
            foreach (JObject e in (o["orders"] as JArray ?? new JArray()).OfType<JObject>())
            {
                JObject hand = e["hand"] as JObject, tool = e["tool"] as JObject;
                if (hand == null || tool == null) continue;
                string realm = (string)hand["realm"];
                string what = ((string)tool["order"]?["lord_name"] ?? (string)hand["lord"]) + "'s " + ((string)hand["tool"] ?? "order");
                AgentConfig serving = Bridge.Configs.FirstOrDefault(c => c.Realm == realm);
                string reason;
                if (serving == null || serving.Mode != "live") reason = "the realm's agent is not in command now";
                else if (!SameFolder(serving.ChannelDir, (string)tool["owner"])) reason = "another agent commands the realm now";
                else
                {
                    try { reason = Orders.Resume(hand, serving.Lords, (string)tool["order"]?["at"], (string)tool["order"]?["target"], (tool["order"]?["places"] as JArray)?.Select(x => (string)x),
                                                        OrderRules.DefinitionOf((string)tool["def"]?["author"] ?? "ours", (string)tool["def"]?["json"])); }
                    catch (Exception x) { reason = "it could not be carried on (" + x.Message + ")"; Diag.Error("carrying on an order from the save", x); }
                }
                if (reason != null) { Refuse(realm, what + " (" + reason + ")"); Diag.Event("order", "not carried on", new { save, lord = (string)hand["lord"], tool = (string)hand["tool"], why = reason }); }
                else tools.Add(new KeyValuePair<JObject, JObject>(tool, e["record"] as JObject));
            }
            // the lords who march in an army an order brought them into: they go on guard when it breaks up, after the load too (Dec 25, Orders.OutOfArmies)
            foreach (JObject m in (o["marching"] as JArray ?? new JArray()).OfType<JObject>())
            {
                AgentConfig serving = Bridge.Configs.FirstOrDefault(c => c.Realm == (string)m["realm"]);
                if (serving == null || serving.Mode != "live") continue;
                try { Orders.TakeMarching(m); }
                catch (Exception x) { Diag.Error("a lord in an army, from the save", x); }
            }
            int caps = 0;
            foreach (JObject w in (o["wages"] as JArray ?? new JArray()).OfType<JObject>())
            {
                MobileParty p = Orders.PartyById((string)w["party"]);
                AgentConfig serving = p == null ? null : Bridge.Configs.FirstOrDefault(c => c.Realm == p.MapFaction?.StringId);
                string reason = serving == null || serving.Mode != "live" ? "no agent in command" : Wages.Resume(w);
                if (reason == null) caps++;
            }
            // the lieutenant's orders that had not started when the save was made (0.19.2): not in it, so said in the window and told to the lieutenant
            int lost = (int?)o["lieutenant_waiting"]?["orders"] ?? 0;
            if (lost > 0)
            {
                Log.Line("orders: " + lost + " of the lieutenant's orders had not started when " + save + " was made, so it does not hold them");
                try { Lieutenant.NotInSave(save, lost, (int?)o["lieutenant_waiting"]?["answers"] ?? 1, (o["lieutenant_waiting"]?["chats"] as JArray)?.Select(x => (int)x).ToList()); }
                catch (Exception e) { Diag.Error("telling of the lieutenant's orders the save does not hold", e); }
            }
            try { OldSieges.AddRange(WithoutLimit(o, tools.Select(t => t.Key), Lieutenant.IsRealm, id => TaleWorlds.CampaignSystem.Settlements.Settlement.Find(id) is TaleWorlds.CampaignSystem.Settlements.Settlement s ? Names.Settlement(s) : id)); }
            catch (Exception e) { Diag.Error("looking for sieges without a limit for pulling back", e); }
            Log.Line("orders: " + tools.Count + " carried on from " + save + " (" + Text.When((double?)o["hours"] ?? loadedAt) + "), " + refused.Values.Sum(l => l.Count) + " not, " + caps + " wage caps");
            Diag.Event("orders", "carried on", new { save, orders = tools.Count, not_carried = refused.Values.Sum(l => l.Count), wage_caps = caps });
            Background.Post("orders carried on", () => Resume(tools, refused));
        }

        // ---- a save loaded without an orders file of its own hour (Dec 23) ----

        // for me, on the map once it has been up for a second (a line said on the loading screen may be gone before the map is there); and for the lieutenant, with my next words
        private static string _onTheMap, _lieutenantNote;
        private static int _onTheMapFrames;

        /// <summary>What every agent is told: what is not in force, as a fact. why: the file's part of it. words: a realm's agent, who can also have given its commander a word.</summary>
        internal static string NoFileForAgent(string why, int grain = 0, bool words = false)
            => "The game was loaded from a save, and " + why + ". So no order, wage cap or watch of yours from before this load is in force" + (words ? ", and no word to your commander" : "") + ", whatever you remember giving." + (grain > 0 ? " " + Text.N(grain) + " grain that was on its way then is lost." : "");

        /// <summary>What I am told. grain: how much of mine was on its way when it was saved.</summary>
        internal static string NoFileForRuler(string save, string why, int grain = 0)
            => "The save " + save + " was loaded, but " + why + ". So none of the agents' orders, wage caps and watches from before are in force: their lords decide for themselves until new orders are given. " + (grain > 0 ? Text.N(grain) + " of your grain that was on its way then is lost. " : "") + "The agents are told.";

        private static void TellNoFile(string save, string why)
        {
            Tell("orders_not_carried", save, why, NoFileForRuler(save, why, GrainAtSave()), Bridge.Configs.FirstOrDefault(c => c.IsLieutenant) is AgentConfig l ? NoFileForAgent(why, GrainAtSave(l.Realm)) : null);
        }

        /// <summary>How much grain was on its way when the loaded save was made (Dec 30, grain.with-the-save): a realm's, or with none named my own. By the save's note, which is a file of its own.</summary>
        private static int GrainAtSave(string realm = null)
            => (int?)(realm == null ? Bridge.History?.Grain?["mine"] : (Bridge.History?.Grain?["realms"] as JObject)?[realm]) ?? 0;

        /// <summary>What I am told when no agent is switched on, and only my grain is lost.</summary>
        internal static string GrainLost(string save, string why, int grain)
            => "The save " + save + " was loaded, but " + why + ". So " + Text.N(grain) + " of your grain that was on its way then is lost.";

        /// <summary>A loss at a load, said to me in the window and on screen (with any other of this load), and to the lieutenant with my next words (null: nothing for it).</summary>
        private static void Tell(string code, string save, string why, string ruler, string lieutenant)
        {
            Diag.Alarm(code, ruler, false, new { save, why });
            LieutenantWindow.Add("(" + ruler + ")", 0xFFD98F8Fu, false);   // as the window shows what was refused
            _onTheMap = _onTheMap == null ? ruler : _onTheMap + " " + ruler;
            _onTheMapFrames = 0;
            if (lieutenant != null) _lieutenantNote = _lieutenantNote == null ? lieutenant : _lieutenantNote + " " + lieutenant;
        }

        // ---- the lieutenant's garrison plans of the save loaded (Dec 23; GarrisonKeeper has their file) ----

        // what the save's orders file says: whether it is the save's own, and whether garrison plans stood when it was made (null: written before Dec 23, or not known)
        private static bool _ownFile;
        private static bool? _plansAtSave;

        /// <summary>
        /// Game's thread, at a load, after AtLoad: the save's garrison plans were not taken back. why: what is wrong with their file ("is from another hour ..."), or null: there is none.
        /// Told to me and to the lieutenant, whose plans they are, when it is switched on live and there was something to lose. A save made with no plan set writes no file, and leaves an
        /// older save's of the same name lying: since Dec 23 its orders file says which it was; for one from before, a missing file means none was set. A save with neither file may have
        /// lost both, and what is said is true of it either way.
        /// </summary>
        internal static void PlansNotTaken(string save, string why)
        {
            if (string.IsNullOrEmpty(save) || _plansAtSave == false || (why == null && _ownFile && _plansAtSave == null)) return;
            if (!Settings.Garrisons || !Bridge.Configs.Any(c => c.IsLieutenant && c.Mode == "live")) return;
            string what = why != null ? "its garrison plans' file " + why : "it has no garrison plans' file";
            Tell("garrison_plans_not_taken", save, what,
                 "The save " + save + " was loaded, but " + what + ". So none of your lieutenant's garrison plans, templates and defaults from before are in force until it sets new ones. Your lieutenant is told.",
                 "The game was loaded from a save, and " + what + ". So no garrison plan, template or default you set before this load is in force, whatever you remember setting.");
        }

        /// <summary>
        /// What is wrong with a file kept beside a save, when it is not this save's at this hour: "is from another hour (...)"; null when it is. A copied or renamed file still names the
        /// save it was written for, and two hours the date shows alike are told apart by the minutes between them (Dec 23: both read "is from another hour" with the same hour twice).
        /// </summary>
        internal static string NotOwn(JObject o, string save, double loadedAt)
        {
            string named = (string)o["save"];
            double h = (double?)o["hours"] ?? double.NaN;
            string other = named == save ? null : named == null ? "names no save" : "was written for the save " + named;
            if (double.IsNaN(h)) return (other != null ? other + " and " : "") + "names no hour";
            if (Math.Abs(h - loadedAt) <= SameHour) return other;
            string from = Text.When(h), at = Text.When(loadedAt);
            string hour = from != at ? "is from another hour (" + from + "; the save is from " + at + ")"
                                     : "is from " + Math.Round(Math.Abs(h - loadedAt) * 60) + " minutes " + (h < loadedAt ? "before" : "after") + " the save, in the same hour (" + at + ")";
            return other != null ? other + " and " + hour : hour;
        }

        /// <summary>For the lieutenant, with my next words until it has answered some that carried it (Lieutenant.LoadNotes, LoadTold); null: nothing to tell.</summary>
        internal static string LieutenantNote => _lieutenantNote;
        internal static void LieutenantTold() => _lieutenantNote = null;

        /// <summary>My lieutenant has been told of its sieges from before the limit (SiegesWithoutLimit): called once an answer to a message that listed them is taken, so that no other news of the load uses that one telling up.</summary>
        internal static void OldSiegesTold() => OldSieges.Clear();

        // ---- the lieutenant's sieges from before the limit for pulling back (Dec 30, lieutenant.old-sieges) ----

        private static readonly List<string> OldSieges = new List<string>();

        /// <summary>
        /// A line for each siege of my lieutenant's that this load carried on, that was ordered before orders had a limit for pulling back, and that has no other: a withdraw_on_relief above 0 is one. It
        /// goes on as it was given. The place, and the lords ordered there, those still on the march too. Game's thread. Empty when there is none. It fills at a load (AtLoad) and empties at the next one, or with OldSiegesTold, once
        /// an answer to a message that told of the load is taken. A save made while it is empty says so (sieges_told), and a load of that save leaves it empty.
        /// </summary>
        internal static List<string> SiegesWithoutLimit() => OldSieges.ToList();

        /// <summary>The same from a save's orders file: its runs carried on, whose realm is my lieutenant's, and a holding's name by its id. An order's record from before lacks the option.</summary>
        internal static List<string> WithoutLimit(JObject file, IEnumerable<JObject> runs, Func<string, bool> lieutenants, Func<string, string> place)
        {
            var sieges = new List<KeyValuePair<string, List<string>>>();   // by place, in the order they come
            if ((bool?)file?["sieges_told"] == true) return new List<string>();
            foreach (JObject run in runs)
            {
                var o = run["order"] as JObject;
                if (o == null || (string)run["def"]?["name"] != "besiege" || ((string)run["def"]["author"] ?? "ours") != "ours" || ((string)o["source"] ?? "agent") != "agent" || (bool?)run["finished"] == true) continue;
                if (run["settings"]?["pull_back"] != null || !lieutenants((string)run["realm"] ?? (string)o["realm"])) continue;
                if (new[] { "withdraw", "elsewhere", "stranded", "out" }.Contains((string)run["state"])) continue;   // lifted already, he is on his way home
                if (((double?)run["settings"]?["withdraw_on_relief"] ?? 0) > 0) continue;
                string at = (string)o["at"] ?? "?", lord = ((string)o["lord_name"] ?? (string)o["lord"]) + " [" + (string)o["lord"] + "]";
                List<string> there = sieges.FirstOrDefault(s => s.Key == at).Value;
                if (there == null) sieges.Add(new KeyValuePair<string, List<string>>(at, there = new List<string>()));
                there.Add(lord);
            }
            const int most = 6;
            return sieges.Select(s => (s.Key == "?" ? "a place the save doesn't name" : place(s.Key) + " [" + s.Key + "]") + ": " + string.Join(", ", s.Value.Take(most)) + (s.Value.Count > most ? " and " + (s.Value.Count - most) + " more" : "")).ToList();
        }

        /// <summary>Every frame (SubModule): what the load has to say on screen, once the map has been up for about a second. A null check otherwise.</summary>
        internal static void Frame()
        {
            if (_onTheMap == null || Campaign.Current == null || !(TaleWorlds.Core.GameStateManager.Current?.ActiveState is TaleWorlds.CampaignSystem.GameState.MapState) || ++_onTheMapFrames < 60) return;
            string text = _onTheMap;
            _onTheMap = null;
            Ui.Say(text, Colors.Red);
        }

        /// <summary>The save's file, when it is this save's at this hour; else null and why (null: no save was loaded, or it is not known which).</summary>
        private static JObject Read(string save, double loadedAt, out string why)
        {
            why = null;
            if (string.IsNullOrEmpty(save) || double.IsNaN(loadedAt)) return null;
            string file = FileFor(Paths.Data(Bridge.CampaignId), save);
            try
            {
                if (!File.Exists(file)) { why = "it has no orders file"; return null; }
                JObject o = JObject.Parse(File.ReadAllText(file));
                string not = NotOwn(o, save, loadedAt);
                if (not == null) return o;
                why = "its orders file " + not;
                return null;
            }
            catch (Exception e)
            {
                Diag.Error("reading the orders written for the save " + save, e);
                why = "its orders file cannot be read";
                return null;
            }
        }

        private static bool SameFolder(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase); }
            catch (Exception e) { Diag.Swallowed("comparing agent folders", e); return false; }
        }

        /// <summary>Worker, after its reset at the load: each tool taken up where it was; what each realm's first look will say.</summary>
        private static void Resume(List<KeyValuePair<JObject, JObject>> tools, Dictionary<string, List<string>> refused)
        {
            Told.Clear();
            var carried = new Dictionary<string, int>(StringComparer.Ordinal);
            var upgraded = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (KeyValuePair<JObject, JObject> kv in tools)
            {
                string realm = (string)kv.Key["realm"];
                int id = (int?)kv.Key["id"] ?? 0;
                string why;
                try { why = Runner.Resume(kv.Key, kv.Value); }
                catch (Exception e) { why = "it could not be carried on (" + e.Message + ")"; Diag.Error("taking up a tool from the save", e); }
                if (why == null)
                {
                    carried.TryGetValue(realm ?? "", out int n); carried[realm ?? ""] = n + 1;
                    if (Runner.LastResumeUpgraded) { upgraded.TryGetValue(realm ?? "", out int u); upgraded[realm ?? ""] = u + 1; }
                    continue;
                }
                string what = ((string)kv.Key["order"]?["lord_name"] ?? "a lord") + "'s " + ((string)kv.Key["def"]?["name"] ?? "order");
                if (realm != null) { if (!refused.TryGetValue(realm, out List<string> l)) refused[realm] = l = new List<string>(); l.Add(what + " (" + why + ")"); }
                Diag.Event("tool", "not carried on", new { id, why });
                // held again already: he goes on guard at the realm's first hour, and only one without an agent to serve him is let go
                if (id > 0 && !Runner.NotCarried(kv.Key, why)) Runner.ReleaseSink(id, "its order could not be carried on from the save: " + why);
            }
            foreach (string realm in carried.Keys.Concat(refused.Keys).Distinct())
            {
                carried.TryGetValue(realm, out int n);
                refused.TryGetValue(realm, out List<string> no);
                string text = n > 0 ? " The game was loaded from a save: the " + (n == 1 ? "order" : n + " orders") + " you had in force then carry on as they stood (YOUR ORDERS IN FORCE lists them)." : " The game was loaded from a save.";
                // an intervention by hand at this load (0.17.4): the orders that took the library's newer version, in the order's own terms
                if (upgraded.TryGetValue(realm, out int up) && up > 0)
                    text += " " + (up == 1 ? "One of them" : up + " of them") + " (" + string.Join(", ", Runner.UpgradeAtLoad) + ") now follow" + (up == 1 ? "s" : "")
                            + " that order's newer version from this load on: each goes on from where it stood, a run to carry food to its holding no longer ends it, and it feeds a holding only up to what its stores hold when full.";
                if (no != null && no.Count > 0) text += " Not carried on: " + string.Join("; ", no) + ".";
                Told[realm] = text;
            }
        }

        /// <summary>Worker: what the realm's first look since the load says of its orders (empty when nothing was carried on).</summary>
        public static string NoteFor(string realm) => realm != null && Told.TryGetValue(realm, out string t) ? t : "";

        // ---------- 0.25.0 (item 14): an answer written after the save this session loaded from ----------

        private static readonly object MarkGate = new object();
        private static DateTime _savedUtc = DateTime.MinValue;
        private static readonly Dictionary<string, int> SavedPokes = new Dictionary<string, int>(StringComparer.Ordinal), SavedAnswered = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>Game's thread at a load: when the save was made (by the wall, in UTC) and each agent's newest poke and newest answered poke then; cleared with no file.</summary>
        internal static void SetSaveMark(JObject o)
        {
            lock (MarkGate)
            {
                _savedUtc = DateTime.MinValue;
                SavedPokes.Clear();
                SavedAnswered.Clear();
                WaitingAtSave.Clear();
                if (o == null) return;
                if (o["waiting"] is JObject w)
                    foreach (JProperty x in w.Properties())
                        foreach (JObject e in (x.Value as JArray ?? new JArray()).OfType<JObject>())
                            WaitingAtSave[(x.Name, (int?)e["poke"] ?? -1)] = ((int?)e["orders"] ?? 0, (int?)e["acts"] ?? 0);
                // Newtonsoft reads an ISO time as a date of its own (see Json.Raw): either way it is turned into UTC here
                JToken wt = o["wall_utc"];
                if (wt != null && wt.Type == JTokenType.Date) _savedUtc = ((DateTime)wt).ToUniversalTime();
                else if (wt != null && DateTime.TryParse((string)wt, Text.Inv, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime utc)) _savedUtc = utc.ToUniversalTime();
                if (o["pokes"] is JObject p) foreach (JProperty x in p.Properties()) if (x.Value.Type == JTokenType.Integer) SavedPokes[x.Name] = (int)x.Value;
                if (o["answered"] is JObject a) foreach (JProperty x in a.Properties()) if (x.Value.Type == JTokenType.Integer) SavedAnswered[x.Name] = (int)x.Value;
            }
        }

        /// <summary>
        /// The load rule for an answer left in the orders folder from before this session (0.25.0, item 14; run 20261125-2341-C2, restart 2: review #13293's answer, 8 camp-strike
        /// orders, came 12 seconds after the save and was set aside as answering "a situation that no longer exists"): it is taken when it was written after the save this session
        /// loaded from and answers a wake made at or before the save (its poke number no newer than the realm's newest poke then). A save written before 0.25.0 has no mark: none is.
        /// </summary>
        internal static bool TakesAtLoad(string realm, DateTime writtenUtc, int poke)
        {
            lock (MarkGate)
            {
                if (_savedUtc == DateTime.MinValue || realm == null || poke < 0 || !SavedPokes.TryGetValue(realm, out int newest)) return false;
                return writtenUtc > _savedUtc && poke <= newest;
            }
        }

        /// <summary>
        /// The load rule by poke number alone (Dec 7, KNOWN-FAULTS 55; doctrine run day 78: wake #21550 was posted 8 s before the restart's save, its answer of 7 orders
        /// was written after the reload, and all 7 were refused "from before the game was loaded again"): an answer to a wake made at or before the save this session
        /// loaded from (its poke number no newer than the realm's newest poke then) was not in force at the save, so it is taken, whenever its file was written, at the
        /// load or later. A save written before 0.25.0 has no mark: none is.
        /// </summary>
        internal static bool TakesByPoke(string realm, int poke)
        {
            lock (MarkGate)
            {
                if (_savedUtc == DateTime.MinValue || realm == null || poke < 0 || !SavedPokes.TryGetValue(realm, out int newest)) return false;
                return poke <= newest;
            }
        }

        // ---------- Dec 23: the agents' orders and acts that still waited for the game's clock at a save or a load ----------

        // by realm and poke: how many orders and diplomatic acts; those a save was made over (its own file says), and those left with their game at a load and not told yet (GameQueue)
        private static readonly Dictionary<(string Realm, int Poke), (int Orders, int Acts)> WaitingAtSave = new Dictionary<(string, int), (int, int)>(), LeftNow = new Dictionary<(string, int), (int, int)>();

        /// <summary>The realm's first look since a load has said it. Kept until then: with a second save loaded before that look, the first load's were told to nobody.</summary>
        internal static void LeftTold(string realm)
        {
            lock (MarkGate) foreach ((string Realm, int Poke) k in LeftNow.Keys.Where(k => k.Realm == realm).ToList()) LeftNow.Remove(k);
        }

        /// <summary>One order or act of an agent's answer went with the game that was left (AgentChannel.LeftBehind).</summary>
        internal static void NoteLeft(string realm, int poke, bool order)
        {
            if (realm == null) return;
            lock (MarkGate) Add(LeftNow, realm, poke, order);
        }

        private static void Add(Dictionary<(string Realm, int Poke), (int Orders, int Acts)> to, string realm, int poke, bool order)
        {
            to.TryGetValue((realm, poke), out (int Orders, int Acts) n);
            to[(realm, poke)] = order ? (n.Orders + 1, n.Acts) : (n.Orders, n.Acts + 1);
        }

        /// <summary>Game's thread, at a save: what of the agents' answers waits for the clock now, for the save's file ({realm: [{poke, orders, acts}]}); null for nothing.</summary>
        internal static JObject WaitingNow()
        {
            var by = new Dictionary<(string Realm, int Poke), (int Orders, int Acts)>();
            foreach (object of in Background.ToMain.OfAgents())
            {
                if (of is AgentChannel.AgentOrder a && a.Realm != null) Add(by, a.Realm, a.Poke, true);
                else if (of is DiploAct d && d.Realm != null) Add(by, d.Realm, d.Poke, false);
            }
            if (by.Count == 0) return null;
            var o = new JObject();
            foreach (IGrouping<string, KeyValuePair<(string Realm, int Poke), (int Orders, int Acts)>> g in by.GroupBy(x => x.Key.Realm))
                o[g.Key] = new JArray(g.OrderBy(x => x.Key.Poke).Select(x => new JObject { ["poke"] = x.Key.Poke, ["orders"] = x.Value.Orders, ["acts"] = x.Value.Acts }));
            return o;
        }

        /// <summary>For the realm's first look since the load: what of its answers is not in this game because it still waited for the clock, one sentence or two for each answer.</summary>
        internal static List<string> LeftNotes(string realm)
        {
            var notes = new List<string>();
            if (realm == null) return notes;
            lock (MarkGate)
            {
                foreach (int poke in WaitingAtSave.Keys.Concat(LeftNow.Keys).Where(k => k.Realm == realm).Select(k => k.Poke).Distinct().OrderBy(p => p))
                {
                    bool atSave = WaitingAtSave.TryGetValue((realm, poke), out (int Orders, int Acts) n);
                    if (!atSave) n = LeftNow[(realm, poke)];
                    if (n.Orders + n.Acts <= 0) continue;
                    string what = string.Join(" and ", new[] { n.Orders > 0 ? n.Orders + (n.Orders == 1 ? " order" : " orders") : null, n.Acts > 0 ? n.Acts + (n.Acts == 1 ? " diplomatic act" : " diplomatic acts") : null }.Where(x => x != null));
                    bool one = n.Orders + n.Acts == 1;
                    notes.Add("Of your answer" + (poke >= 0 ? " to #" + poke : "") + ", " + what + (one ? " was" : " were") + " still waiting for the game's clock when the game was " + (atSave ? "saved" : "loaded")
                              + ", so " + (one ? "it is" : "they are") + " not in force in this game. Give again any that still stands.");
                }
            }
            return notes;
        }

        /// <summary>When the save this session loaded from was made, by the wall in UTC (DateTime.MinValue when not known).</summary>
        internal static DateTime SavedUtc { get { lock (MarkGate) return _savedUtc; } }

        /// <summary>The realm's newest answered poke when the save this session loaded from was made (-1 when not known).</summary>
        internal static int AnsweredAtSave(string realm)
        {
            lock (MarkGate) return realm != null && SavedAnswered.TryGetValue(realm, out int n) ? n : -1;
        }

        /// <summary>Was a save mark read at this load (a save made with 0.25.0 or later)?</summary>
        internal static bool HasSaveMark { get { lock (MarkGate) return _savedUtc != DateTime.MinValue; } }
    }

    /// <summary>
    /// What the files beside a save need of the campaign, taken down on the game's thread as the save begins (Dec 23, KNOWN-FAULTS 78): the campaign may be gone by the time the save is
    /// over ("save and exit"). The clock stands and no order starts or ends while the game saves (MapState.OnTick does nothing else then), so this is what the save holds. It belongs to
    /// that one save: the next save throws it away as it begins, and so does this one's end, kept or failed (BridgeBehavior).
    /// </summary>
    internal sealed class SaveMoment
    {
        /// <summary>The campaign's id, this load of it, and the save's in-game hour.</summary>
        public string Campaign, Load;
        public double Hours;
        /// <summary>Which records are this game's history (the bridge drops it when the campaign ends).</summary>
        public History History;
        /// <summary>The orders and wage caps in force, as rows for the save's file (null: could not be listed).</summary>
        public List<JObject> Orders, Wages;
        /// <summary>The gifts of grain under way (Dec 30), and how much that is, for the save's note (GrainGifts.InSave).</summary>
        public JArray Grain;
        public JObject GrainSum;
        /// <summary>The front in my lieutenant's hands (Dec 30, FrontTalk); null for none.</summary>
        public JObject Front;
        /// <summary>The armies that keep away from me after a retreat (Dec 30, RetreatRest); null for none.</summary>
        public JArray Rests;
        /// <summary>The realms' agents' words to their commanders (BattleWordWay.KeepForSave).</summary>
        public JObject Words;

        /// <summary>Game's thread, before the lords are handed back; null when the bridge serves no campaign.</summary>
        public static SaveMoment Take()
        {
            if (!Bridge.Running || TaleWorlds.CampaignSystem.Campaign.Current == null) return null;
            var m = new SaveMoment { Campaign = Bridge.CampaignId, Load = Bridge.LoadId, Hours = CampaignTime.Now.ToHours, History = Bridge.History };
            PacLink.LookAtAll();   // an order the ruler has just given by hand: ours isn't written down beside it, or the load would lay it over his
            try { m.Orders = BannerlordAgents.Orders.KeepForSave(); }
            catch (Exception e) { Diag.Error("listing the orders for a save", e); }
            try { m.Wages = BannerlordAgents.Wages.KeepForSave(); }
            catch (Exception e) { Diag.Error("listing the wage caps for a save", e); }
            try { m.Grain = GrainGifts.KeepForSave(); m.GrainSum = GrainGifts.InSave(); }
            catch (Exception e) { Diag.Error("listing the gifts of grain for a save", e); }
            try { m.Front = FrontTalk.KeepForSave(); }
            catch (Exception e) { Diag.Error("the front in the lieutenant's hands, for a save", e); }
            m.Rests = RetreatRest.Write(m.Hours);
            try { m.Words = BattleWordWay.KeepForSave(m.Hours); }
            catch (Exception e) { Diag.Error("listing the words to the commanders for a save", e); }
            return m;
        }
    }

    /// <summary>
    /// The war rooms of this load's agents (0.13.5, for when I step off the game and come back to it later): a running war room
    /// holds a lock named after its folder (WarRoom LiveLock). At each load, an agent switched on whose war room is not running is
    /// started when settings.txt names the war room's program (war_room), with no window, else an alarm says so. Game's thread.
    /// </summary>
    internal static class WarRooms
    {
        /// <summary>The lock's name, as WarRoom.LiveLock makes it from the folder.</summary>
        internal static string LockName(string folder)
        {
            byte[] hash;
            using (SHA256 sha = SHA256.Create()) hash = sha.ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(folder).TrimEnd('\\', '/').ToLowerInvariant()));
            var sb = new StringBuilder(@"Local\BannerlordAgents.WarRoom.");
            for (int i = 0; i < 8; i++) sb.Append(hash[i].ToString("X2", Text.Inv));
            return sb.ToString();
        }

        /// <summary>Is a war room running for this agent folder?</summary>
        public static bool Running(string folder)
        {
            if (!Mutex.TryOpenExisting(LockName(folder), out Mutex m)) return false;
            using (m)
            {
                try
                {
                    if (!m.WaitOne(0)) return true;
                    m.ReleaseMutex();
                    return false;
                }
                catch (AbandonedMutexException) { m.ReleaseMutex(); return false; }
            }
        }

        /// <summary>At a load: every agent switched on has its war room, started now when it was not running.</summary>
        public static void Check(IEnumerable<AgentConfig> configs)
        {
            foreach (AgentConfig c in configs)
            {
                if (!c.On || string.IsNullOrEmpty(c.Workspace)) continue;
                bool up;
                try { up = Running(c.Workspace); }
                catch (Exception e) { Diag.Swallowed("checking a war room's lock", e); continue; }
                if (up) continue;
                string exe = Settings.WarRoom;
                if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
                {
                    Diag.Alarm("war_room_down", "The war room for " + c.Workspace + " is not running, so that agent will not answer. Start it with scripts\\agents.ps1 start"
                                                + (string.IsNullOrWhiteSpace(exe) ? " (or name its program as war_room in settings.txt, and the game starts it at a load)." : " (war_room in settings.txt names " + exe + ", which is missing)."));
                    continue;
                }
                try
                {
                    var psi = new System.Diagnostics.ProcessStartInfo(exe, "run --dir \"" + c.Workspace + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(exe) };
                    System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi);
                    Log.Line("war room for " + c.Workspace + " was not running: started it (process " + (p?.Id.ToString(Text.Inv) ?? "?") + ")");
                    Diag.Event("session", "war room started", new { folder = c.Workspace, exe, pid = p?.Id });
                }
                catch (Exception e) { Diag.Error("starting the war room for " + c.Workspace, e); }
            }
        }
    }
}
