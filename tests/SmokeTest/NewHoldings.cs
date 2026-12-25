using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Garrisons;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The entry plans.new-holding (ontology/contracts/lieutenant-wakes.md), without the game: a castle or town that has just come to my realm, or to another clan of it, keeps its men
        /// until an order speaks of dismissing or sending on, each for itself. Written from the entry and the contract alone.
        /// </summary>
        private static void NewHoldingChecks()
        {
            NewHoldingWaits();
            NewHoldingOrders();
            NewHoldingClans();
            NewHoldingSaved();
            NewHoldingTold();
        }

        private const string NewHome = "castle_home", NewWon = "castle_won", NewTown = "town_theirs";

        private static GarrisonPlan NewPlan(string json)
        {
            var p = new GarrisonPlan();
            string wrong = p.Set(JObject.Parse(json));
            if (wrong != null) Check(false, "contract: the plan " + json + " could be set (" + wrong + ")");
            return p;
        }

        private const string NewTop = "{\"dismiss\": \"tier < 2\", \"list_only\": true, \"send_to\": [\"castle_home\"], \"recruit\": true, \"max_size\": 250, \"food_surplus\": 5, \"draw\": true, \"draw_floor\": 40}";
        private const string NewVassal = "{\"dismiss\": \"misfit\", \"send_to\": [\"town_theirs\"], \"recruit\": true, \"max_size\": 180}";

        private static GarrisonBook NewBook(string top = NewTop, string vassal = NewVassal)
        {
            var book = new GarrisonBook { ForClan = "top", ForVassals = "vassal" };
            book.Templates["top"] = NewPlan(top);
            book.Templates["vassal"] = NewPlan(vassal);
            return book;
        }

        /// <summary>What the realm holds now: "castle_home=mine".</summary>
        private static List<string> NewLook(GarrisonBook book, params string[] holds)
            => (book.Look(holds.Select(h => new KeyValuePair<string, string>(h.Split('=')[0], h.Split('=')[1])).ToList()) ?? Enumerable.Empty<string>()).ToList();

        /// <summary>The realm holds my home castle and a vassal's town from the start; then the castle is won, for my own clan.</summary>
        private static GarrisonBook NewlyWon(string top = NewTop)
        {
            GarrisonBook book = NewBook(top);
            NewLook(book, NewHome + "=mine", NewTown + "=girion");
            NewLook(book, NewHome + "=mine", NewTown + "=girion", NewWon + "=mine");
            return book;
        }

        private static string NewRule(GarrisonBook book, string at, bool own = true) => book.Effective(at, own, out _)?.Rule("dismiss");
        private static bool NewCleansOut(GarrisonBook book, string at, bool own = true) => book.Effective(at, own, out _)?.Switch("list_only") == true;
        private static string NewSends(GarrisonBook book, string at, bool own = true) => string.Join(",", book.Effective(at, own, out _)?.Holdings("send_to") ?? new List<string>());

        /// <summary>Nobody is dismissed there, by the rule or by the daily clean-out, and nobody is sent on.</summary>
        private static bool NewKeepsMen(GarrisonBook book, string at, bool own = true) => NewRule(book, at, own) == null && !NewCleansOut(book, at, own) && NewSends(book, at, own) == "";
        private static string NewSays(GarrisonBook book, string at, bool own = true)
            => "dismiss " + (NewRule(book, at, own) ?? "nobody") + (NewCleansOut(book, at, own) ? ", only the listed stay" : "") + ", send to " + (NewSends(book, at, own) is string s && s != "" ? s : "nowhere");

        /// <summary>An order for a holding's plan, taken as the game's side takes it: laid over the plan it has.</summary>
        private static void NewOrder(GarrisonBook book, string at, bool own, string json)
        {
            JObject order = JObject.Parse(json);
            HoldingPlan had = book.Holdings.TryGetValue(at, out HoldingPlan h) ? h : null;
            var plan = new HoldingPlan { Use = had?.Use, Off = had?.Off ?? false, Own = had?.Own.Clone() ?? new GarrisonPlan() };
            if (order["use"] != null) plan.Use = (string)order["use"] == "default" ? null : (string)order["use"];
            string wrong = plan.Own.Set(order["set"] as JObject);
            if (wrong != null) Check(false, "contract: the order " + json + " could be laid over the plan (" + wrong + ")");
            book.PutPlan(at, own, plan, new string[0], x => x, GarrisonOrders.OfTheWhole(order, had?.Off ?? false) ? null : GarrisonOrders.SpeaksOf(order));
        }

        private static string NewSet(string set) => "{\"do\": \"garrison_plan\", \"at\": \"castle_won\", \"set\": " + set + "}";
        private static string NewUse(string use) => "{\"do\": \"garrison_plan\", \"at\": \"castle_won\", \"use\": \"" + use + "\"}";

        // ---------- what waits, and what holds at once ----------

        private static void NewHoldingWaits()
        {
            GarrisonBook book = NewBook();
            List<string> first = NewLook(book, NewHome + "=mine", NewTown + "=girion");
            Check(first.Count == 0 && !book.IsNew(NewHome) && !book.IsNew(NewTown), "plans.new-holding: what my realm holds from the start isn't new");
            Check(NewRule(book, NewHome) == "tier < 2" && NewCleansOut(book, NewHome) && NewSends(book, NewHome) == "castle_home" && NewRule(book, NewTown, false) == "misfit" && NewSends(book, NewTown, false) == "town_theirs",
                  "plans.new-holding: and its default plans hold there whole (" + NewSays(book, NewHome) + "; " + NewSays(book, NewTown, false) + ")");

            List<string> then = NewLook(book, NewHome + "=mine", NewTown + "=girion", NewWon + "=mine");
            Check(then.Count == 1 && then[0] == NewWon && book.IsNew(NewWon) && !book.IsNew(NewHome) && !book.IsNew(NewTown), "plans.new-holding: a castle won is new, and it alone (" + string.Join(", ", then) + ")");
            Check(NewRule(book, NewWon) == null, "plans.new-holding: none of its men are dismissed by the default plan (" + NewSays(book, NewWon) + ")");
            Check(!NewCleansOut(book, NewWon), "plans.new-holding: nor by the daily clean-out of those not on the list (" + NewSays(book, NewWon) + ")");
            Check(NewSends(book, NewWon) == "", "plans.new-holding: and none are sent on (" + NewSays(book, NewWon) + ")");
            GarrisonPlan p = book.Effective(NewWon, true, out _);
            Check(p != null && p.Switch("recruit") == true && p.Number("max_size") == 250 && p.Number("food_surplus") == 5 && p.Switch("draw") == true && p.Number("draw_floor") == 40,
                  "plans.new-holding: the rest of the default plan holds at once: recruiting, size, food and what lords may take");
            Check(NewRule(book, NewHome) == "tier < 2" && NewCleansOut(book, NewHome) && NewSends(book, NewHome) == "castle_home", "plans.new-holding: my other castle keeps its plan whole (" + NewSays(book, NewHome) + ")");
            Check(book.Templates["top"].Rule("dismiss") == "tier < 2" && book.Templates["top"].Holdings("send_to").Count == 1, "plans.new-holding: the default plan itself stays as I made it");

            // it goes on waiting, day after day and look after look
            for (int day = 0; day < 5; day++)
            {
                book.NewDay();
                List<string> again = NewLook(book, NewHome + "=mine", NewTown + "=girion", NewWon + "=mine");
                if (again.Count > 0) Check(false, "plans.new-holding: a castle is new once (day " + day + ": " + string.Join(", ", again) + ")");
            }
            Check(NewKeepsMen(book, NewWon), "plans.new-holding: it waits for an order, not for a day: after five days its men are all still there (" + NewSays(book, NewWon) + ")");

            // two at once, and a vassal's
            book = NewBook();
            NewLook(book, NewHome + "=mine");
            then = NewLook(book, NewHome + "=mine", NewWon + "=mine", NewTown + "=girion");
            Check(then.Count == 2 && then.Contains(NewWon) && then.Contains(NewTown) && NewKeepsMen(book, NewWon) && NewKeepsMen(book, NewTown, false) && book.Effective(NewTown, false, out _)?.Number("max_size") == 180,
                  "plans.new-holding: two won between two looks both wait, a vassal's under my vassals' default too (" + NewSays(book, NewTown, false) + ")");

            // a template named later as the default brings no way round it
            book = NewlyWon();
            book.Templates["strict"] = NewPlan("{\"dismiss\": \"misfit\", \"send_to\": [\"town_theirs\"], \"max_size\": 90}");
            book.ForClan = "strict";
            Check(NewKeepsMen(book, NewWon) && book.Effective(NewWon, true, out _)?.Number("max_size") == 90, "plans.new-holding: another default for all my castles is no order about this one: it still waits (" + NewSays(book, NewWon) + ")");
        }

        // ---------- what ends the waiting ----------

        private static void NewHoldingOrders()
        {
            GarrisonBook book = NewlyWon();
            NewOrder(book, NewWon, true, NewSet("{\"max_size\": 300}"));
            Check(NewKeepsMen(book, NewWon) && book.Effective(NewWon, true, out _)?.Number("max_size") == 300, "plans.new-holding: an order that speaks only of its size moves no man (" + NewSays(book, NewWon) + ")");
            NewOrder(book, NewWon, true, NewSet("{\"recruit\": false, \"draw_floor\": 100}"));
            Check(NewKeepsMen(book, NewWon), "plans.new-holding: nor does one about recruits and what lords may take (" + NewSays(book, NewWon) + ")");
            book.NewDay();
            Check(NewKeepsMen(book, NewWon), "plans.new-holding: nor the next day (" + NewSays(book, NewWon) + ")");
            NewOrder(book, NewWon, true, NewSet("{\"dismiss\": \"misfit\"}"));
            Check(!NewCleansOut(book, NewWon), "plans.new-holding: an order that names only the rule for dismissing leaves the daily clean-out waiting (" + NewSays(book, NewWon) + ")");
            Check(NewRule(book, NewWon) == "misfit" && NewSends(book, NewWon) == "", "plans.new-holding: an order that speaks only of dismissing lets nobody be sent on (" + NewSays(book, NewWon) + ")");
            NewOrder(book, NewWon, true, NewSet("{\"send_to\": [\"castle_home\"]}"));
            Check(NewRule(book, NewWon) == "misfit" && NewSends(book, NewWon) == "castle_home", "plans.new-holding: a second one that speaks of sending on ends that wait too (" + NewSays(book, NewWon) + ")");

            book = NewlyWon();
            NewOrder(book, NewWon, true, NewSet("{\"send_to\": [\"town_theirs\"]}"));
            Check(NewSends(book, NewWon) == "town_theirs" && NewRule(book, NewWon) == null && !NewCleansOut(book, NewWon), "plans.new-holding: an order that speaks only of sending on dismisses nobody (" + NewSays(book, NewWon) + ")");

            book = NewlyWon();
            NewOrder(book, NewWon, true, NewSet("{\"dismiss\": \"tier < 3\", \"send_to\": [\"castle_home\"], \"max_size\": 120}"));
            Check(NewRule(book, NewWon) == "tier < 3" && NewSends(book, NewWon) == "castle_home", "plans.new-holding: one order may speak of both (" + NewSays(book, NewWon) + ")");

            book = NewlyWon();
            NewOrder(book, NewWon, true, NewSet("{\"list_only\": true}"));
            Check(NewCleansOut(book, NewWon) && NewSends(book, NewWon) == "", "plans.new-holding: an order for the daily clean-out holds, and sends nobody on (" + NewSays(book, NewWon) + ")");
            Check(NewRule(book, NewWon) == null, "plans.new-holding: and leaves the default plan's rule for dismissing waiting (" + NewSays(book, NewWon) + ")");

            book = NewlyWon();
            NewOrder(book, NewWon, true, NewSet("{\"dismiss\": \"false\"}"));
            Check(NewRule(book, NewWon) is string no && DismissRule.Nobody(no) && NewSends(book, NewWon) == "", "plans.new-holding: told to dismiss nobody, it dismisses nobody and still sends nobody on (" + NewSays(book, NewWon) + ")");

            foreach (string use in new[] { "top", "default" })
            {
                book = NewlyWon();
                NewOrder(book, NewWon, true, NewUse(use));
                Check(NewRule(book, NewWon) == "tier < 2" && NewCleansOut(book, NewWon) && NewSends(book, NewWon) == "castle_home" && !book.IsNew(NewWon),
                      "plans.new-holding: an order that gives it a template (" + use + ") ends the waiting whole (" + NewSays(book, NewWon) + ")");
                book.NewDay();
                Check(NewLook(book, NewHome + "=mine", NewTown + "=girion", NewWon + "=mine").Count == 0 && NewRule(book, NewWon) == "tier < 2", "plans.new-holding: and it doesn't begin again (" + use + ")");
            }
            book = NewlyWon();
            NewOrder(book, NewWon, true, NewUse("none"));
            Check(NewKeepsMen(book, NewWon) && !book.IsNew(NewWon), "plans.new-holding: told to take no template, it has none, and nothing waits any more (" + NewSays(book, NewWon) + ")");
            NewOrder(book, NewWon, true, NewUse("top"));
            Check(NewRule(book, NewWon) == "tier < 2" && NewSends(book, NewWon) == "castle_home", "plans.new-holding: a template given after that holds whole (" + NewSays(book, NewWon) + ")");

            // an order about another castle isn't about this one
            book = NewlyWon();
            NewOrder(book, NewHome, true, "{\"do\": \"garrison_plan\", \"at\": \"castle_home\", \"set\": {\"dismiss\": \"misfit\"}}");
            Check(NewKeepsMen(book, NewWon) && NewRule(book, NewHome) == "misfit", "plans.new-holding: an order that speaks of dismissing at another castle leaves this one waiting (" + NewSays(book, NewWon) + ")");

            // its own settings taken away again, none of which spoke of its men
            book = NewlyWon();
            NewOrder(book, NewWon, true, NewSet("{\"max_size\": 300}"));
            book.DropPlan(NewWon, true, x => x);
            book.NewDay();
            Check(NewKeepsMen(book, NewWon) && book.Effective(NewWon, true, out _)?.Number("max_size") == 250, "plans.new-holding: its own size taken back, it goes on waiting under the default plan (" + NewSays(book, NewWon) + ")");
        }

        // ---------- new to a clan, lost and won again ----------

        private static void NewHoldingClans()
        {
            GarrisonBook book = NewBook();
            NewLook(book, NewHome + "=mine", NewTown + "=girion");
            List<string> then = NewLook(book, NewHome + "=mine", NewTown + "=mine");
            Check(then.Count == 1 && then[0] == NewTown && book.IsNew(NewTown) && NewKeepsMen(book, NewTown), "plans.new-holding: a town that passes from a vassal to my clan is new to it, and its men stay (" + NewSays(book, NewTown) + ")");

            book = NewBook();
            NewLook(book, NewHome + "=mine", NewTown + "=girion");
            then = NewLook(book, NewHome + "=girion", NewTown + "=girion");
            Check(then.Count == 1 && then[0] == NewHome && NewKeepsMen(book, NewHome, false), "plans.new-holding: so is a castle I give to a vassal (" + NewSays(book, NewHome, false) + ")");

            book = NewBook();
            NewLook(book, NewHome + "=mine", NewTown + "=girion");
            then = NewLook(book, NewHome + "=mine", NewTown + "=elrohir");
            Check(then.Count == 1 && then[0] == NewTown && NewKeepsMen(book, NewTown, false), "plans.new-holding: and a town that passes from one vassal to another (" + NewSays(book, NewTown, false) + ")");

            book = NewBook();
            NewLook(book, NewHome + "=mine", NewTown + "=girion");
            NewOrder(book, NewTown, false, "{\"do\": \"garrison_plan\", \"at\": \"town_theirs\", \"set\": {\"dismiss\": \"tier < 3\", \"send_to\": [\"castle_home\"]}}");
            then = NewLook(book, NewHome + "=mine", NewTown + "=mine");
            Check(then.Count == 0 && !book.IsNew(NewTown) && NewRule(book, NewTown) == "tier < 3" && NewSends(book, NewTown) == "castle_home",
                  "plans.new-holding: with a plan of its own, a town that only changes its clan goes on by it (" + NewSays(book, NewTown) + ")");

            // lost and taken back: new again, whatever was ordered there before
            book = NewBook();
            NewLook(book, NewHome + "=mine", NewTown + "=girion");
            NewLook(book, NewHome + "=mine");
            then = NewLook(book, NewHome + "=mine", NewTown + "=girion");
            Check(then.Count == 1 && then[0] == NewTown && NewKeepsMen(book, NewTown, false), "plans.new-holding: a town lost and taken back is new again (" + NewSays(book, NewTown, false) + ")");
            book = NewlyWon();
            NewOrder(book, NewWon, true, NewUse("top"));
            NewLook(book, NewHome + "=mine", NewTown + "=girion");
            NewLook(book, NewHome + "=mine", NewTown + "=girion", NewWon + "=mine");
            Check(book.IsNew(NewWon) && NewKeepsMen(book, NewWon), "plans.new-holding: also one whose waiting an order had ended before it was lost (" + NewSays(book, NewWon) + ")");

            // won by a vassal and given to me before any order: it still waits
            book = NewBook();
            NewLook(book, NewHome + "=mine");
            NewLook(book, NewHome + "=mine", NewWon + "=girion");
            NewLook(book, NewHome + "=mine", NewWon + "=mine");
            Check(book.IsNew(NewWon) && NewKeepsMen(book, NewWon), "plans.new-holding: won, then handed on in my realm: its men are still all there (" + NewSays(book, NewWon) + ")");
        }

        // ---------- a save and a load ----------

        private static GarrisonBook NewLoaded(GarrisonBook book) => GarrisonBook.FromJson(JObject.Parse(book.ToJson().ToString()));

        private static void NewHoldingSaved()
        {
            GarrisonBook book = NewLoaded(NewlyWon());
            List<string> look = NewLook(book, NewHome + "=mine", NewTown + "=girion", NewWon + "=mine");
            Check(look.Count == 0 && book.IsNew(NewWon) && NewKeepsMen(book, NewWon) && NewRule(book, NewHome) == "tier < 2", "plans.new-holding: saved and loaded, the castle still waits, and is not new a second time (" + NewSays(book, NewWon) + ")");
            look = NewLook(book, NewHome + "=mine", NewTown + "=girion", NewWon + "=mine", "castle_later=mine");
            Check(look.Count == 1 && look[0] == "castle_later" && NewKeepsMen(book, "castle_later"), "plans.new-holding: a castle won after the load is new (" + string.Join(", ", look) + ")");

            book = NewlyWon();
            NewOrder(book, NewWon, true, NewSet("{\"dismiss\": \"misfit\"}"));
            book = NewLoaded(book);
            Check(NewRule(book, NewWon) == "misfit" && !NewCleansOut(book, NewWon) && NewSends(book, NewWon) == "", "plans.new-holding: half the waiting over at the save: the other half still waits after the load (" + NewSays(book, NewWon) + ")");

            book = NewlyWon();
            NewOrder(book, NewWon, true, NewUse("top"));
            book = NewLoaded(book);
            look = NewLook(book, NewHome + "=mine", NewTown + "=girion", NewWon + "=mine");
            Check(look.Count == 0 && NewRule(book, NewWon) == "tier < 2" && NewSends(book, NewWon) == "castle_home", "plans.new-holding: the waiting ended before the save doesn't come back with it (" + NewSays(book, NewWon) + ")");

            // before the save the realm held two; after the load it holds one more
            book = NewBook();
            NewLook(book, NewHome + "=mine", NewTown + "=girion");
            book = NewLoaded(book);
            look = NewLook(book, NewHome + "=mine", NewTown + "=girion", NewWon + "=mine");
            Check(look.Count == 1 && look[0] == NewWon, "plans.new-holding: a loaded game still knows what my realm held (" + string.Join(", ", look) + ")");

            // plans saved before there was such a rule
            var old = NewBook().ToJson();
            foreach (JProperty extra in old.Properties().Where(x => !new[] { "templates", "holdings", "vassals", "clan" }.Contains(x.Name)).ToList()) extra.Remove();
            book = GarrisonBook.FromJson(old);
            look = NewLook(book, NewHome + "=mine", NewTown + "=girion", NewWon + "=mine");
            Check(look.Count == 0 && NewRule(book, NewWon) == "tier < 2", "plans.new-holding: a save from before this rule: all my realm holds then is no news (" + NewSays(book, NewWon) + ")");
        }

        // ---------- what I am told ----------

        private static void NewHoldingTold()
        {
            GarrisonBook book = NewlyWon();
            string told = book.HeldBack(NewWon, true, x => x);
            Check(!string.IsNullOrWhiteSpace(told), "plans.new-holding: I am told that its men wait (" + told + ")");
            Check(book.HeldBack(NewHome, true, x => x) == null, "plans.new-holding: of a castle that isn't new there is nothing to tell (" + book.HeldBack(NewHome, true, x => x) + ")");

            foreach (var (plan, what) in new[] { ("{\"dismiss\": \"tier < 2\"}", "dismisses"), ("{\"list_only\": true}", "cleans out"), ("{\"send_to\": [\"castle_home\"], \"max_size\": 100}", "sends on") })
            {
                book = NewlyWon(plan);
                Check(!string.IsNullOrWhiteSpace(book.HeldBack(NewWon, true, x => x)), "plans.new-holding: also where the default plan only " + what + " (" + book.HeldBack(NewWon, true, x => x) + ")");
            }
            foreach (var (plan, what) in new[] { ("{\"recruit\": true, \"max_size\": 250}", "only recruits"), ("{\"dismiss\": \"false\", \"recruit\": true}", "says to dismiss nobody"), ("{\"list_only\": false, \"send_to\": []}", "has both switched off") })
            {
                book = NewlyWon(plan);
                Check(book.HeldBack(NewWon, true, x => x) == null, "plans.new-holding: a default plan that " + what + " would touch no man there, so I'm told nothing (" + book.HeldBack(NewWon, true, x => x) + ")");
            }
            book = NewlyWon();
            book.ForClan = null;
            Check(book.HeldBack(NewWon, true, x => x) == null, "plans.new-holding: nor am I told anything if there is no default plan (" + book.HeldBack(NewWon, true, x => x) + ")");

            book = NewlyWon();
            NewOrder(book, NewWon, true, NewUse("top"));
            Check(book.HeldBack(NewWon, true, x => x) == null, "plans.new-holding: the waiting over, there is nothing more to tell (" + book.HeldBack(NewWon, true, x => x) + ")");
        }
    }
}
