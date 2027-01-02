using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BannerlordAgents.BattleRoom;
using BannerlordAgents.WarRoom;
using Newtonsoft.Json.Linq;
using static BattleTests.FirstBattleChecks;

namespace BattleTests
{
    /// <summary>
    /// Battles in which nobody is set down before the fight: what the message that asks for the plan says there (battle-placing.none-told; contract battle-loading, "Where nobody is set down").
    /// Written from the entries and the contract alone, without seeing the code. What the game does with a place it can't use is the module's half.
    /// </summary>
    internal static class PlacingChecks
    {
        private const string Why = "the field is loaded and both armies stand on it; nobody is set down in this battle, and the fight begins once you have answered";

        internal static void Run(string root)
        {
            In(root);
            string was = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT");
            double grace = Room.OpeningGrace, delay = Room.SessionDelay;
            Room.OpeningGrace = 0.3;
            Room.SessionDelay = 0;
            try
            {
                Program.Part("battle-placing.none-told: where nobody is set down", NobodySetDown);
                Program.Part("battle-placing.none-told: where men can be set down", AsItWas);
                Program.Part("battle-placing.none-told: the messages after it", LaterOn);
            }
            finally
            {
                Claude.Fake = null;
                Room.OpeningGrace = grace;
                Room.SessionDelay = delay;
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", was);
            }
        }

        private static void Check(bool ok, string what) => Program.Check(ok, what);
        private static string[] Lines(string message) => (message ?? "").Replace("\r", "").Split('\n').Select(l => l.TrimEnd()).ToArray();
        private static string Last(string message) => Lines(message).LastOrDefault(l => l.Length > 0) ?? "nothing";
        private static string Nobody(int n) => "Asked: the plan. Nobody is set down in this battle: your men begin from where they stand now, and \"place\" can't be used. \"men\" and \"orders\" are carried out when the fight begins. Answer with one JSON object and nothing outside it, \"wake\": " + n + ".";
        private static string Placing(int n) => "Asked: the plan. \"men\" and \"place\" are carried out now, before the fight; \"orders\" are given when the fight begins. If the fight has begun when your answer arrives, places become marches. Answer with one JSON object and nothing outside it, \"wake\": " + n + ".";

        private static JObject Field(int n, bool? setsDown, bool zone, string why = Why)
        {
            JObject ground = Ground(null);
            if (zone) ground["zone"] = new JArray(20.0, 60.0, 110.0, 60.0, 110.0, 260.0, 20.0, 260.0);
            JObject w = Wake(n, "field", ground);
            if (setsDown != null) w["sets_down"] = setsDown;
            w["why"] = new JArray(why);
            return w;
        }

        /// <summary>The message this wake becomes, after the battle's opening, and the picture that goes with it.</summary>
        private static string Ask(JObject wake, out string picture)
        {
            using var t = new Talking("enemy");
            t.Ask(Wake(1, "opening", null));
            string m = t.Ask(wake), file = Directory.GetFiles(Path.Combine(t.Folder, "talk"), "002-picture*.png").OrderBy(f => f.Length).FirstOrDefault();
            picture = file == null ? null : Convert.ToBase64String(File.ReadAllBytes(file));
            return m;
        }

        private static void NobodySetDown()
        {
            string none = Ask(Field(2, false, true), out string drawn), bare = Ask(Field(2, false, false), out string without), usual = Ask(Field(2, null, true), out string zoned);
            Check(Last(none) == Nobody(2), "battle-placing.none-told: where nobody is set down the message ends with the contract's words: the men begin from where they stand, and \"place\" can't be used (" + Last(none) + ")");
            Check(none.Contains(Why), "contract battle-loading: and it is woken with the reason that says so (" + (Line(none, null, "the field is loaded") ?? "not there") + ")");
            string[] offers = Lines(none).Where(l => l != Nobody(2) && Regex.IsMatch(l, "\"place\"|places become|before the fight; ")).ToArray();
            Check(offers.Length == 0, "battle-placing.none-told: nowhere else in it is a place offered (" + Words(offers.Select(Short)) + ")");
            Check(none == bare && !Regex.IsMatch(none, @"\bzone\b", RegexOptions.IgnoreCase), "battle-placing.none-told: neither do its words have the zone: they are the same as without one (" + (Line(none, null, @"(?i)\bzone\b") ?? "no word of it") + ")");
            Check(drawn != null && drawn == without && drawn != zoned, "battle-placing.none-told: nor does its picture");

            // all else is as it is where men can be set down
            string[] gone = Lines(usual).Except(Lines(none)).Where(l => l != Placing(2)).ToArray(), came = Lines(none).Except(Lines(usual)).Where(l => l != Nobody(2)).ToArray();
            Check(came.Length == 0 && gone.All(l => Regex.IsMatch(l, @"\bzone\b", RegexOptions.IgnoreCase)), "contract battle-loading: every other line is as it was, but those on the zone (gone: " + Words(gone.Select(Short)) + "; new: " + Words(came.Select(Short)) + ")");

            string wait = Ask(Field(2, false, true, Why.Replace("and the fight begins once you have answered", "and nothing waits for your answer")), out _);
            Check(Last(wait) == Nobody(2) && wait.Contains("nobody is set down in this battle, and nothing waits for your answer"), "contract battle-loading: where nothing waits for the answer it ends with the same words, and the reason says so");
        }

        private static void AsItWas()
        {
            string usual = Ask(Field(2, null, true, "the field is loaded"), out string zoned), bare = Ask(Field(2, null, false, "the field is loaded"), out string without);
            Check(Last(usual) == Placing(2) && !usual.Contains("Nobody is set down"), "contract battle-loading: where men can be set down the message ends as it always did (" + Last(usual) + ")");
            Check(zoned != null && zoned != without, "battle-picture.zone-while-placing: and its picture has the zone");
            Check(usual != bare, "battle-placing.none-told: the check notices it: with a zone the words are others than without one");
        }

        private static void LaterOn()
        {
            using var t = new Talking("enemy");
            t.Ask(Wake(1, "opening", null));
            t.Ask(Field(2, false, true));
            string fight = t.Ask(Wake(3, "fight", null)), later = t.Ask(Event(4));
            Check(fight != "no message" && !fight.Contains("Asked: the plan") && !later.Contains("Asked: the plan") && !fight.Contains("Nobody is set down"), "contract battle-loading: once the fight has begun the messages are the usual ones (" + Last(fight) + ")");

            // what became of its places comes with the next message, word for word as the game wrote it
            JObject w = Event(5);
            string[] told = { "archers: not set down at [42, -300], nobody is set down in this battle; its order counts", "infantry: not set down at spot 2, nobody is set down in this battle; it marches there instead" };
            w["last"] = new JArray(told.Cast<object>().ToArray());
            string next = t.Ask(w);
            Check(told.All(next.Contains), "battle-placing.unused-told: what became of each place stands in the next message (" + (Line(next, null, "not set down") ?? "not there") + ")");
        }
    }
}
