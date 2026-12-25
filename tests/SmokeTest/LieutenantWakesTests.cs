using System.Collections.Generic;
using System.Linq;
using BannerlordAgents;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Dec 25: what wakes my lieutenant without a word of mine: what the game refused of an answer, told once; regular reports of several watches that come together; watches given
        /// before the game has run an hour. The way through the game's side is walked in LieutenantGoldGifts.cs, which has a realm to walk it in.
        /// </summary>
        private static void LieutenantWakesTests()
        {
            LieutenantWakes.Reset();
            LieutenantWakes.Given(12, 30);
            LieutenantWakes.Refused(12, "(Dain is a prisoner.)");
            LieutenantWakes.Refused(12, "Nori's recruit order was not given: his clan's purse, 0, is below the 50 the game asks");
            string told = LieutenantWakes.Done(12);
            Check(told == "Of the 30 orders in your answer to message #12 (diplomatic acts and letters counted) the game refused 2: Dain is a prisoner; Nori's recruit order was not given: his clan's purse, 0, is below the 50 the game asks."
                  && LieutenantWakes.Done(12) == null, "refused orders: told together, once an answer (" + told + ")");
            LieutenantWakes.Given(13, 1);
            LieutenantWakes.Refused(99, "of an answer nobody knows");
            Check(LieutenantWakes.Done(13) == null && LieutenantWakes.Done(99) == null, "refused orders: an answer with none refused tells nothing");
            LieutenantWakes.Given(14, 40);
            for (int i = 0; i < 20; i++) LieutenantWakes.Refused(14, "reason " + i + " " + new string('x', 400));
            string many = LieutenantWakes.Done(14);
            Check(many.Contains("refused 20: reason 0 ") && many.Contains("reason 7 ") && !many.Contains("reason 8 ") && many.Contains("and more (receipts.log has them all)") && many.Length < 9 * LieutenantWakes.LongestReason + 200, "refused orders: a long list is cut and says where the rest is");
            LieutenantWakes.Given(15, 2);
            LieutenantWakes.Refused(15, "a");
            LieutenantWakes.Reset();
            Check(LieutenantWakes.Done(15) == null, "refused orders: a load forgets those of the game that is left");

            Watch W(string name, double every, double last) => new Watch { Name = name, CheckEvery = every, LastCheck = last };
            List<Trigger> Due(string name) => new List<Trigger> { new Trigger { Hours = 100, Kind = "check_in", Text = "Check-in on your watch \"" + name + "\" (every 12 hours): none." } };
            var watches = new List<Watch> { W("first", 12, 100), W("soon", 12, 94), W("later", 12, 95), W("none", 0, 94), W("fired", 12, 94) };
            List<Trigger> found = Due("first");
            found.Add(new Trigger { Hours = 100, Kind = "watch", Text = "Your watch \"fired\": the orcs come." });
            LieutenantWakes.Together(watches, 100, found);
            Check(found.Count == 3 && found[2].Text.StartsWith("Check-in on your watch \"soon\" (every 12 hours; it was due in 6 and comes along)") && watches.Single(w => w.Name == "soon").LastCheck == 100 && watches.Single(w => w.Name == "later").LastCheck == 95
                  && watches.Single(w => w.Name == "fired").LastCheck == 94, "watches: a report due within six hours comes along with one that is due, and its time starts anew; others keep theirs (" + string.Join(" | ", found.Select(t => t.Text)) + ")");
            var alone = new List<Trigger> { new Trigger { Hours = 100, Kind = "watch", Text = "Your watch \"fired\": the orcs come." } };
            LieutenantWakes.Together(new List<Watch> { W("soon", 12, 94) }, 100, alone);
            Check(alone.Count == 1, "watches: a condition that turns true brings no reports along");

            LieutenantWakes.Hold(JArray.Parse("[{\"name\": \"old\"}]"), 3, false, 1);
            LieutenantWakes.Hold(JArray.Parse("[{\"name\": \"new\"}]"), 4, false, 2);
            List<LieutenantWakes.Held> held = LieutenantWakes.TakeHeld(2);
            Check(held.Count == 1 && held[0].Chat == 4 && LieutenantWakes.TakeHeld(2).Count == 0, "watches: those given before the first hour are taken on it, once, and none of a game that was left");
            void Hold(int chat, string watch) => LieutenantWakes.Hold(JArray.Parse(watch), chat, false, 3);
            Hold(5, "[{\"name\": \"road\", \"names\": {\"x\": \"nobody\"}}, {\"name\": \"Gone \", \"wake_if\": [\"?\"]}, {\"name\": \"stays\"}, 7]");
            Hold(6, "[{\"name\": \"road\", \"check_every\": 5}, {\"name\": \"gone\", \"end\": true}, {\"name\": \"old\", \"check_every\": 3}]");
            Hold(7, "[{\"name\": \"old\", \"end\": true}, {\"name\": \"never\", \"end\": true}]");
            string counts = string.Join(" ", LieutenantWakes.TakeHeld(3, new[] { "old" }).Select(h => h.Chat + ":" + h.Watch.ToString(Newtonsoft.Json.Formatting.None)));
            Check(counts == "5:[{\"name\":\"stays\"},7] 6:[{\"name\":\"road\",\"check_every\":5}] 7:[{\"name\":\"old\",\"end\":true},{\"name\":\"never\",\"end\":true}]",
                  "watches: of several given for one name before that hour the last counts; one ended again was never there, unless it stands from the save; the end of one nobody gave is still answered (" + counts + ")");
        }
    }
}
