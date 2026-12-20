using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Tools;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Module 0.33.0: bandit hideouts. A realm learns a hideout by seeing it (what it holds as seen, forgotten after 3 days, dropped when seen empty); its tools
        /// know it as a target that never moves; the guard order strikes the weakest one near its loop that it would clearly win against, never one far stronger,
        /// and never while an enemy lord is in view near its holding; the strike is an engage aimed at the hideout.
        /// </summary>
        private static void Hideouts0330Tests()
        {
            Runner.Reset();
            Library.DangerHours.Default = 3;
            var moves = new List<KeyValuePair<int, Move>>();
            Action<int, Move> keptMove = Runner.MoveSink;
            Action<int, string> keptRelease = Runner.ReleaseSink;
            Runner.MoveSink = (id, m) => moves.Add(new KeyValuePair<int, Move>(id, m));
            Runner.ReleaseSink = (id, why) => { };
            Brain.Get("orcs").Hideouts.Clear();
            try
            {
                HideoutMemory0330();
                HideoutStrike0330(moves);
            }
            finally
            {
                Runner.Reset();
                Runner.MoveSink = keptMove;
                Runner.ReleaseSink = keptRelease;
                Brain.Get("orcs").Hideouts.Clear();
            }
        }

        private static HideoutRow Hideout0330(string id, float x, float y, int bands, float strength) =>
            new HideoutRow { Id = id, Name = "the bandit hideout near Orc Village", X = x, Y = y, Bands = bands, Men = bands * 15, Strength = strength, Faction = bands > 0 ? "looters" : null };

        /// <summary>The hour's world with hideouts, those in seen seen by the realm.</summary>
        private static Snapshot HideoutWorld0330(double hours, IEnumerable<HideoutRow> hideouts, IEnumerable<string> seen, params PartyRow[] parties)
        {
            Snapshot s = ToolWorld(hours, parties);
            foreach (HideoutRow h in hideouts) { s.Hideouts.Add(h); s.HideoutById[h.Id] = h; }
            s.WatchedHideouts = new Dictionary<string, string>();
            foreach (string id in seen) s.WatchedHideouts[id] = "Bolg";
            return s;
        }

        private static void HideoutMemory0330()
        {
            Brain.Memory m = Brain.Get("orcs");
            double h0 = 130000;
            var full = Hideout0330("hideout_m1", 112, 100, 3, 60);
            var unseen = Hideout0330("hideout_m2", 300, 300, 4, 80);
            Brain.NoteHideouts(m, HideoutWorld0330(h0, new[] { full, unseen }, new[] { "hideout_m1" }));
            bool learned = m.Hideouts.ContainsKey("hideout_m1") && !m.Hideouts.ContainsKey("hideout_m2");

            World w = new World(HideoutWorld0330(h0 + 1, new[] { full, unseen }, new string[0]), "orcs", new Dictionary<string, Sighting>(), null).KnownHideouts(m.Hideouts);
            PartyRow r = w.Party("hideout_m1");
            bool known = r != null && r.Kind == "hideout" && w.InView("hideout_m1") && !w.Gone("hideout_m1") && w.KnownStrength("hideout_m1") == 60
                         && w.Party("hideout_m2") == null && w.Gone("hideout_m2") && w.HideoutsNear("castle_orc", 20).Select(x => x.Id).SequenceEqual(new[] { "hideout_m1" });
            bool fog = Brain.Known(HideoutWorld0330(h0 + 1, new HideoutRow[0], new string[0]), "orcs", new Dictionary<string, Sighting>(), m, null).Contains("hideout_m1");

            // seen now with more bands: the hour's own numbers; seen empty: clear, dropped; not seen for over 3 days: forgotten
            var more = Hideout0330("hideout_m1", 112, 100, 5, 110);
            World w2 = new World(HideoutWorld0330(h0 + 2, new[] { more }, new[] { "hideout_m1" }), "orcs", new Dictionary<string, Sighting>(), null).KnownHideouts(m.Hideouts);
            bool nowNumbers = w2.KnownStrength("hideout_m1") == 110;
            Brain.NoteHideouts(m, HideoutWorld0330(h0 + 3, new[] { Hideout0330("hideout_m1", 112, 100, 0, 0) }, new[] { "hideout_m1" }));
            bool cleared = !m.Hideouts.ContainsKey("hideout_m1");
            Brain.NoteHideouts(m, HideoutWorld0330(h0 + 4, new[] { full }, new[] { "hideout_m1" }));
            Brain.NoteHideouts(m, HideoutWorld0330(h0 + 4 + 73, new[] { full }, new string[0]));
            bool forgotten = !m.Hideouts.ContainsKey("hideout_m1");
            Check(learned && known && fog && nowNumbers && cleared && forgotten,
                  "0.33.0: a realm learns a bandit hideout by seeing it (" + learned + "); its tools know it as a target that never moves, in view, its bands' strength as seen, not one it never saw ("
                  + known + "); the fog check knows its id (" + fog + "); seen again, the hour's own numbers (" + nowNumbers + "); seen empty it is clear and dropped (" + cleared
                  + "); unseen for over 3 days it is forgotten (" + forgotten + ")");
        }

        private static void HideoutStrike0330(List<KeyValuePair<int, Move>> moves)
        {
            Brain.Memory m = Brain.Get("orcs");
            // Simir (600) guards Orc Castle; a hideout 10 east of it holds three bands, 60 in all; no enemy lord about
            Runner.Reset();
            m.Hideouts.Clear();
            var simir = Guard0290("hd1", "Simir", 600, 100, 100);
            var weak = Hideout0330("hideout_s1", 110, 100, 3, 60);
            double h0 = 131000;
            Diag.Hours = h0;
            Brain.OnHour(HideoutWorld0330(h0, new[] { weak }, new[] { weak.Id }, simir));
            Runner.Start(9931, Defend0290(simir, "castle_orc"));
            moves.Clear();
            for (int k = 1; k <= 4 && !moves.Any(x => x.Key == 9931 && x.Value.Verb == "engage"); k++) { Diag.Hours = h0 + k; Brain.OnHour(HideoutWorld0330(h0 + k, new[] { weak }, new[] { weak.Id }, simir)); }
            World w = Runner.WorldFor(HideoutWorld0330(Diag.Hours, new[] { weak }, new[] { weak.Id }, simir));
            object pick = ScopeFor(9931, w)?.Call("weakest_hideout_within", new object[] { 10.0 });
            bool struck = moves.Any(x => x.Key == 9931 && x.Value.Verb == "engage" && x.Value.Party == "hideout_s1");
            string n = Notices0290();
            bool told = n.Contains("Simir goes at the bandit hideout near Orc Village");
            Runner.Ended(9931, "test over");

            // the same guard and a hideout far stronger than his side: never struck
            Runner.Reset();
            m.Hideouts.Clear();
            var strong = Hideout0330("hideout_s2", 110, 100, 8, 900);
            double h1 = h0 + 20;
            Diag.Hours = h1;
            Brain.OnHour(HideoutWorld0330(h1, new[] { strong }, new[] { strong.Id }, simir));
            Runner.Start(9932, Defend0290(simir, "castle_orc"));
            moves.Clear();
            for (int k = 1; k <= 4; k++) { Diag.Hours = h1 + k; Brain.OnHour(HideoutWorld0330(h1 + k, new[] { strong }, new[] { strong.Id }, simir)); }
            bool spared = !moves.Any(x => x.Key == 9932 && x.Value.Verb == "engage");
            Runner.Ended(9932, "test over");

            // a weak hideout, but an enemy lord in view 40 off his holding: he keeps to his holding
            Runner.Reset();
            m.Hideouts.Clear();
            var lord = Enemy0290("hd2", "Galenor", 3000, 140, 115, speed: 3);
            double h2 = h1 + 20;
            Diag.Hours = h2;
            Brain.OnHour(HideoutWorld0330(h2, new[] { weak }, new[] { weak.Id }, simir, lord));
            Runner.Start(9933, Defend0290(simir, "castle_orc"));
            moves.Clear();
            for (int k = 1; k <= 4; k++) { Diag.Hours = h2 + k; Brain.OnHour(HideoutWorld0330(h2 + k, new[] { weak }, new[] { weak.Id }, simir, lord)); }
            bool stayed = !moves.Any(x => x.Key == 9933 && x.Value.Verb == "engage" && x.Value.Party == "hideout_s1");
            Runner.Ended(9933, "test over");

            Check(Equals(pick, "hideout_s1") && struck && told && spared && stayed,
                  "0.33.0: the guard order picks the weakest bandit hideout it knows within reach (" + Show(pick) + ") and strikes it, an engage aimed at the hideout (" + struck
                  + "), saying so by its name (" + told + "); one far stronger than his side is never struck (" + spared + "); and none while an enemy lord is in view near his holding (" + stayed + ")");
            Runner.Reset();
        }

        private static string Show(object v) => v == null ? "none" : v.ToString();
    }
}
