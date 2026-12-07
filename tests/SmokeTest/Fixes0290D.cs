using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Dec 7 (docs/KNOWN-FAULTS.md, the module's share of the war room's wakes, handovers and reviews): lords left with no order wake a self-waking agent (17), fresh books go ahead
        /// of briefings and stop once withdrawn (22), votes are held and promised by the measured order delay with their options in the notice (49), and the watches' words (65, 66).
        /// Each with numbers like its entry's example.
        /// </summary>
        private static void Fixes0290DTests(string root)
        {
            // the realm's agent as the checks before left it, made to set its own wakes for these checks and put back after (no new campaign: the checks after these read its state)
            RealmAgent orcs = Agents.Of("orcs");
            if (orcs == null)
            {
                Brain.Reset("smoketest", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", Path.Combine(root, "fix0290d_orcs"), "live", "all") }, null);
                orcs = Agents.Of("orcs");
            }
            string wake = orcs.Config.Wake;
            orcs.Config.Wake = "self";
            Action<int, Move> keptMove = Runner.MoveSink;
            Action<int, string> keptRelease = Runner.ReleaseSink;
            Runner.MoveSink = (id, m) => { };
            Runner.ReleaseSink = (id, why) => { };
            try
            {
                FreeLords0290D(orcs);
                FreshBook0290D(orcs);
                Votes0290D();
                WatchWords0290D();
            }
            finally
            {
                Runner.Reset();
                FreeLords.Reset();
                Runner.MoveSink = keptMove;
                Runner.ReleaseSink = keptRelease;
                orcs.Config.Wake = wake;
            }
        }

        private static PartyRow Lord0290D(string id, string name, float x, float y, int men) => new PartyRow
        {
            Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = "orcs", Kind = "lord", Men = men, SizeLimit = 600, Strength = men * 2, Speed = 5, FoodDays = 20, X = x, Y = y, Doing = "Hold", Spottable = true
        };

        // ---------- 17: lords left with no order wake a self-waking agent ----------

        private static void FreeLords0290D(RealmAgent orcs)
        {
            string dir = orcs.Channel.Dir;
            Runner.Reset();
            FreeLords.Reset();
            // Gárjan's army (Imák marching in it), Lek under an order, Ask with none all along, Svana taken prisoner (no party)
            PartyRow garjan = Lord0290D("garjan", "Gárjan", 100, 100, 400), imak = Lord0290D("imak", "Imák", 100, 100, 300), lek = Lord0290D("lek", "Lek", 104, 100, 250), ask = Lord0290D("ask", "Ask", 110, 100, 200);
            PartyRow svana = Lord0290D("svana", "Svana", 120, 100, 150);
            garjan.ArmyLeader = garjan.Id; garjan.ArmyMen = 700; garjan.ArmyParties = 2; garjan.ArmyStrength = 1400;
            imak.ArmyLeader = garjan.Id; imak.Attached = true;
            var gOrder = new ToolOrder { Tool = "rest", Lord = garjan.Leader, LordName = garjan.Name, Party = garjan.Id, At = "castle_orc", Realm = "orcs" };
            var lOrder = new ToolOrder { Tool = "rest", Lord = lek.Leader, LordName = lek.Name, Party = lek.Id, At = "castle_orc", Realm = "orcs" };
            Runner.Start(29001, gOrder);
            Runner.Start(29002, lOrder);
            double h0 = 97000;
            bool quietFirst = FreeLords.Look(ToolWorld(h0, garjan, imak, lek, ask), "orcs", true).Count == 0;
            bool quietSame = FreeLords.Look(ToolWorld(h0 + 1, garjan, imak, lek, ask), "orcs", false).Count == 0;
            // the army breaks up (Gárjan's order ends with it), Lek's order ends, Svana is freed
            Runner.Ended(29001, "the army broke up");
            Runner.Ended(29002, "rested");
            garjan.ArmyLeader = null; garjan.ArmyMen = 0; garjan.ArmyParties = 0; garjan.ArmyStrength = 0;
            imak.ArmyLeader = null; imak.Attached = false;
            List<Trigger> told = FreeLords.Look(ToolWorld(h0 + 2, garjan, imak, lek, ask, svana), "orcs", false);
            string text = told.Count == 1 ? told[0].Text : "";
            Check(quietFirst && quietSame && told.Count == 1 && told[0].Kind == FreeLords.Kind && text.StartsWith(FreeLords.LineStart + " (the game's own AI leads each until you order him or leave him to it): ", StringComparison.Ordinal)
                  && text.Contains("Gárjan [lord_garjan], 400 men (his order ended)") && text.Contains("Imák [lord_imak], 300 men (he is out of the army he marched in)") && text.Contains("Lek [lord_lek], 250 men (his order ended)")
                  && text.Contains("Svana [lord_svana], 150 men (freed, or new to your realm)") && !text.Contains("lord_ask"),
                  "KNOWN-FAULTS 17: an army breaking up (Gárjan's, day 38), an order ending and a lord freed put every lord left with no order in one line in that hour, not Ask, who had none before: " + text);
            bool once = FreeLords.Look(ToolWorld(h0 + 3, garjan, imak, lek, ask, svana), "orcs", false).Count == 0;
            Runner.Start(29003, lOrder);
            FreeLords.Look(ToolWorld(h0 + 4, garjan, imak, lek, ask, svana), "orcs", false);
            Runner.Ended(29003, "rested");
            List<Trigger> again = FreeLords.Look(ToolWorld(h0 + 5, garjan, imak, lek, ask, svana), "orcs", false);
            var line = new Trigger { Hours = h0 + 2, Kind = FreeLords.Kind, Text = text };
            WakeRules.Sort(line);
            WakeRules.SortSelf(line, new HashSet<string>(), "orcs");
            Check(once && again.Count == 1 && again[0].Text.Contains("Lek [lord_lek]") && !again[0].Text.Contains("Imák") && line.Lane == WakeRules.Now,
                  "KNOWN-FAULTS 17: each lord is told once (again only after an order of yours held him in between), and the line wakes a self-waking agent at once (it rode the next wake as \"self_rides_next\"): " + line.Rule);

            // in play: the hourly look puts the line in the next poke's reasons
            string Poke() { Files.FlushAll(); return ReadIf(Path.Combine(dir, "poke.txt")); }
            Channel ch = AgentChannel.For("orcs");
            void Answer(int n)
            {
                string orders = Path.Combine(dir, "orders");
                Directory.CreateDirectory(orders);
                File.WriteAllText(Path.Combine(orders, "poke-" + n + ".json"), "{\"poke\": " + n + ", \"orders\": []}");
                System.Threading.Thread.Sleep(350);
                AgentChannel.Scan();
            }
            Runner.Reset();
            FreeLords.Reset();
            double h1 = h0 + 100;
            Runner.Start(29004, lOrder);
            Brain.OnHour(ToolWorld(h1, lek, ask));
            Answer(ch.LastPoke);
            Brain.OnHour(ToolWorld(h1 + 1, lek, ask));
            int before = Brain.PokesWatched;
            Runner.Ended(29004, "rested");
            Brain.OnHour(ToolWorld(h1 + 2, lek, ask));
            string p = Poke();
            string why = p.IndexOf("WHY YOU ARE ASKED NOW", StringComparison.Ordinal) >= 0 ? p.Substring(p.IndexOf("WHY YOU ARE ASKED NOW", StringComparison.Ordinal)) : "";
            Check(Brain.PokesWatched == before + 1 && why.Contains(FreeLords.LineStart) && why.Contains("Lek [lord_lek], 250 men (his order ended)"),
                  "KNOWN-FAULTS 17: in play, the hour Lek's order ends with none to follow, a self-waking agent is woken about him: " + (why.Length > 300 ? why.Substring(0, 300) : why).Replace("\r", "").Replace("\n", " | "));
            Answer(ch.LastPoke);
        }

        // ---------- 22: a fresh book goes ahead of a briefing, says it has started, and stops once withdrawn ----------

        private static void FreshBook0290D(RealmAgent orcs)
        {
            // the write queue: a job asked for first goes ahead of the one under way, which carries on after it
            Writes.Drain();
            var log = new List<string>();
            IEnumerable Job(string name, int n)
            {
                for (int i = 0; i < n; i++) { log.Add(name + i); yield return null; }
            }
            Writes.Add("briefing", Job("b", 4));
            Writes.Next()();
            Writes.Add("fresh book", Job("k", 2), first: true);
            Writes.Drain();
            Check(string.Join(",", log) == "b0,k0,k1,b1,b2,b3",
                  "KNOWN-FAULTS 22: a fresh book the war room waits on goes ahead of a briefing under way (36 of a run's 97 withdrawn requests had waited behind one): " + string.Join(",", log));

            // a request taken up says so at once (book\started.txt), and one withdrawn mid-build stops at the next step instead of being built whole and thrown away
            string dir = orcs.Channel.Dir;
            PartyRow bolg = Lord0290D("bolg", "Bolg", 104, 100, 250);
            double h = 97300;
            Brain.OnHour(ToolWorld(h, bolg));
            Writes.Drain();
            Brain.OnHour(ToolWorld(h + 3, bolg));
            Writes.Drain();
            string orders = Path.Combine(dir, "orders"), book = Path.Combine(dir, "book");
            Directory.CreateDirectory(orders);
            File.WriteAllText(Path.Combine(orders, "book-request-d1.json"), "{}");
            AgentChannel.Scan();
            Writes.Next()();
            string started = ReadIf(Path.Combine(book, "started.txt"));
            File.WriteAllText(Path.Combine(orders, "book-request-d1.withdrawn"), "");
            int steps = 0;
            for (Action a = Writes.Next(); a != null; a = Writes.Next()) { a(); steps++; }
            string stamp = ReadIf(Path.Combine(book, "now.txt"));
            Check(started.StartsWith("book-request-d1\n", StringComparison.Ordinal) && steps <= 2 && !stamp.StartsWith("book-request-d1", StringComparison.Ordinal) && !File.Exists(Path.Combine(orders, "book-request-d1.withdrawn")),
                  "KNOWN-FAULTS 22: a fresh book under way is marked started for the war room, and a request withdrawn after its first step stops at the next (" + steps + " more steps; before, it was built whole and thrown away)");
            File.WriteAllText(Path.Combine(orders, "book-request-d2.json"), "{}");
            AgentChannel.Scan();
            Writes.Drain();
            Check(ReadIf(Path.Combine(book, "now.txt")).StartsWith("book-request-d2\n" + (h + 3).ToString("R", Text.Inv), StringComparison.Ordinal),
                  "KNOWN-FAULTS 22: the next request is built and stamped as before");
        }

        // ---------- 49: votes held and promised by the measured delay, with their options in the notice ----------

        private static void Votes0290D()
        {
            VoteTiming.Reset();
            VoteTiming.Lag("new_kingdom", out double u0, out double l0);
            VoteTiming.NoteLag("new_kingdom", 5, 13);
            VoteTiming.Lag("new_kingdom", out double u, out double l);
            double window = VoteTiming.Window(12, l, 2);
            // the reminder: at the last hour a late answer (13 hours) and 2 spare hours still fit, after the first 3 hours
            bool early = VoteTiming.ReminderDue(window - 2, 2, l, 2), due = VoteTiming.ReminderDue(15.5, 4, l, 2), late = VoteTiming.ReminderDue(14.5, 5, l, 2), tooLate = VoteTiming.TooLate(14.5, l, 2);
            string reminder = VoteTiming.ReminderText("v5", "Who rules Dale", "Winter 3, 1088, 14:00", u, l);
            Check(u0 == Theatre.DefaultUsualLag && l0 == Theatre.DefaultLateLag && u == 5 && l == 13 && window == 19 && !early && due && !late && tooLate
                  && reminder.Contains("about 5 in-game hours after the report they answer, and about 13 for one answer in ten, so a vote in your next answer still counts")
                  && VoteTiming.Window(12, 2, 2) == 12 && VoteTiming.Window(12, 60, 2) == VoteTiming.MaxVoteHours,
                  "KNOWN-FAULTS 49: a vote stays open while one answer in ten (13 hours) and spare hours still fit (19 hours, not a fixed 12), and its reminder that the next answer still counts comes only while a late answer would: " + reminder);
            string note = VoteTiming.DelayNote(5, 13, 19);
            Check(note.Contains("about 5 in-game hours") && note.Contains("about 13 for one answer in ten") && note.Contains("it closes in 19 hours, so vote in this answer."),
                  "KNOWN-FAULTS 49: the vote's notice gives the delay as a rule and for one answer in ten beside its closing: " + note);
            var vote = new DiploVote { Id = "v5", Title = "Who rules Dale", Proposer = "Bard's clan" };
            vote.Options.AddRange(new[] { "Bard II", "Val", "Ask" });
            vote.Support.AddRange(new[] { 0.40f, 0.35f, 0.25f });
            vote.Override.AddRange(new[] { 0, 120, 210 });
            string options = DiploRules.OptionsText(vote);
            Check(options == "Options and the clans' support so far: 1 Bard II 40%; 2 Val 35% (to decide it against the clans: 120 influence); 3 Ask 25% (to decide it against the clans: 210 influence).",
                  "KNOWN-FAULTS 49: a vote's options, with the clans' support and the cost of deciding against them, read as OPEN VOTES has them, for its notice (day 31: \"the vote v5 has no option 'Bit Gror'\"): " + options);
            VoteTiming.Reset();
        }

        // ---------- 65, 66: the watches' words ----------

        private static void WatchWords0290D()
        {
            PartyRow naglur = Lord0290D("naglur", "Naglur", 120, 100, 2000);
            Snapshot s = ToolWorld(50000, naglur);
            var list = new List<Watch>();
            Watches.Taken fort = Watches.Take(list, JObject.Parse(@"{""name"": ""sirannon_siege"", ""names"": {""fort"": ""castle_two""}, ""wake_if"": [{""if"": ""besieged(fort)""}, {""if"": ""distance(fort, castle_orc) < 3""}]}"), 7, s, null, "orcs");
            Check(fort.Status == "refused" && fort.Reason.Contains("names: 'fort' is a built-in name of the language (the function fort(...)), so it cannot be one of your names: call it something else, such as fort_1")
                  && !fort.Reason.Contains("'fort' is not one of its names"),
                  "KNOWN-FAULTS 66: a watch naming a place \"fort\" is refused once, saying it is the language's own function, not again for each condition that reads it: " + fort.Reason);
            Watches.Taken pipe = Watches.Take(list, JObject.Parse(@"{""name"": ""three_sieges"", ""names"": {""hg"": ""castle_orc"", ""te"": ""castle_two""}, ""wake_if"": [{""if"": ""besieged(hg) | besieged(te)""}]}"), 7, s, null, "orcs");
            Watches.Taken two = Watches.Take(list, JObject.Parse(@"{""name"": ""two_sieges"", ""names"": {""hg"": ""castle_orc"", ""te"": ""castle_two""}, ""wake_if"": [{""if"": ""besieged(hg)""}, {""if"": ""besieged(te)""}]}"), 7, s, null, "orcs");
            Check(pipe.Status == "refused" && pipe.Reason.Contains("unexpected '|'") && pipe.Reason.Contains("join conditions with \"or\"") && two.Status == "kept"
                  && two.Reason.Contains("wakes you if besieged(hg) or besieged(te)") && !Watches.Section(list, s).Contains(" | "),
                  "KNOWN-FAULTS 65: the watches page joins a watch's conditions with \" or \", a form the language reads, and a condition written with '|' is told to use \"or\": " + pipe.Reason + " || " + two.Reason);
        }
    }
}
