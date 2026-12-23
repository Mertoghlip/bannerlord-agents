using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BannerlordAgents;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Dec 23 (docs/KNOWN-FAULTS.md 73): the chances to strike met an enemy group of no strength (its men all wounded, or gone that hour) with no lord of ours within reach:
        /// "Index was out of range", and what was being built was lost with it. A wake in run 20261221-0452-C2 (Dec 21, 09:24, day 104), a review's fresh book in run
        /// 20261222-1730-C2 (Dec 22, 23:52), whose review waited 30 s and answered from the book it began with. The module builds the list for every realm agent, whatever its
        /// chances_page says, so facts-only agents meet it too.
        /// </summary>
        private static void ChancesTests(string root)
        {
            PartyRow Party(string id, string name, string faction, float x, float y, int men, float strength) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = faction, Kind = "lord", Men = men, SizeLimit = 400, Strength = strength, Speed = 4.5f, FoodDays = 20, X = x, Y = y,
                Doing = "Hold", Spottable = true, Gold = 5000
            };
            PartyRow Raider(string id, string name, float x, float y, int men, float strength)
            {
                PartyRow r = Party(id, name, "player_k", x, y, men, strength);
                r.Doing = "RaidSettlement";
                r.TargetSettlement = "village_orc";
                return r;
            }
            Func<ViewParty, ViewParty, double> hours = (a, b) => Views.Dist(a.X, a.Y, b.X, b.Y) / 3.0;
            List<string> Chances(params PartyRow[] parties)
            {
                Snapshot s = ToolWorld(140000, parties);
                return Views.ChanceLines(Views.Build(s, "orcs", s.WatchedSees, s.HostileToWatched, new Brain.Memory()), hours);
            }
            string Try(Func<List<string>> f) { try { return string.Join(" | ", f()); } catch (Exception e) { return "threw " + e.GetType().Name; } }
            PartyRow bolg = Party("ch1", "Bolg", "orcs", 104, 100, 300, 500);
            string none = Try(() => Chances(bolg, Raider("ch2", "Halbarad", 230, 200, 40, 0)));
            string noLords = Try(() => Chances(Raider("ch2", "Halbarad", 230, 200, 40, 0)));
            Check(none == "" && noLords == "", "chances: an enemy of no strength with none of ours within reach is no chance, and the list is built (\"" + none + "\", \"" + noLords + "\")");
            string near = Try(() => Chances(bolg, Raider("ch2", "Halbarad", 110, 104, 40, 0), Raider("ch3", "Beregond", 230, 200, 40, 0), Raider("ch4", "Mablung", 108, 98, 50, 120)));
            Check(near.Contains("Halbarad [lord_ch2]") && near.Contains("Mablung [lord_ch4]") && !near.Contains("Beregond"), "chances: beside it, those with ours near are listed as before (" + near + ")");

            // the three places the module builds it: a wake, a review's briefing, a fresh book before a question
            string dir = Path.Combine(root, "chances_orcs");
            var cfg = AgentConfig.FromSettings("orcs", dir, "live", "all");
            cfg.Wake = "self";
            cfg.News = "theatre";
            Brain.Reset("smoketest-chances", double.NaN, new List<AgentConfig> { cfg }, null);
            Channel ch = AgentChannel.For("orcs");
            double h0 = 140100;
            Diag.Drain();
            int errors = ReadIf(Path.Combine(Diag.SessionDir, "errors.log")).Length;
            int before = Brain.PokesWatched;
            var hurt = Raider("ch5", "Halbarad", 230, 200, 40, 0);
            Diag.Hours = h0;
            string wake;
            try { Brain.OnHour(ToolWorld(h0, bolg, hurt)); wake = "ok"; } catch (Exception e) { wake = "threw " + e.GetType().Name; }
            Files.FlushAll();
            Check(wake == "ok" && Brain.PokesWatched == before + 1 && ReadIf(Path.Combine(dir, "poke.txt")).Contains("Halbarad"), "chances: a wake is written with such an enemy in view (" + wake + ", " + (Brain.PokesWatched - before) + ")");
            Diag.Hours = h0 + 2;
            try { Brain.OnHour(ToolWorld(h0 + 2, bolg, hurt)); } catch { /* told by the wake above */ }
            string orders = Path.Combine(dir, "orders");
            Directory.CreateDirectory(orders);
            File.WriteAllText(Path.Combine(orders, "book-request-ch.json"), "{}");
            AgentChannel.Scan();
            Writes.Drain();
            string stamp = ReadIf(Path.Combine(dir, "book", "now.txt"));
            Check(stamp.StartsWith("book-request-ch\n" + (h0 + 2).ToString("R", Text.Inv) + "\n", StringComparison.Ordinal), "chances: so is the fresh book the war room asks for (" + stamp.Replace("\n", "|") + ")");
            AskBriefing(ch, dir);
            Check(ReadIf(Path.Combine(dir, "report.txt")).Contains("(written for your council of war") && ReadIf(Path.Combine(dir, "council.txt")).StartsWith("COUNCIL BRIEFING"), "chances: and a review's briefing");
            Diag.Drain();
            Check(ReadIf(Path.Combine(Diag.SessionDir, "errors.log")).Length == errors, "chances: with no error on the way");
        }
    }
}
