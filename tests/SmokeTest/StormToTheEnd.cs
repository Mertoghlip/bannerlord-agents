using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// A storm I defend in person is fought to the end (Jan 2, 2027, besiege.storm-to-the-end): a realm that besieges a place of my realm reads it with its siege, and every enemy realm with what it
        /// can look up about me, also what a lost one leaves. Nobody else reads it.
        /// </summary>
        private static int StormToTheEndAlone()
        {
            string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "BannerlordAgents-smoketest-storm-to-the-end");
            try { System.IO.Directory.Delete(root, true); } catch { /* first run */ }
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            return StormToTheEndRun();   // a separate method, so nothing of the module is touched before the folder is set
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static int StormToTheEndRun()
        {
            Diag.StartLaunch();
            Settings.Notify = false;
            Live.CampaignRunning = true;
            StormToTheEndTests();
            Console.WriteLine(_failures == 0 ? "ALL PASSED" : _failures + " FAILED");
            return _failures == 0 ? 0 : 1;
        }

        private static void StormToTheEndTests()
        {
            const string said = "If Aragorn defends it in person, a storm is fought to the end: your commander has no retreat there.";
            PartyRow Camp(string realm) => new PartyRow { Id = "p_camp", Leader = "lord_camp", Name = "Azog", Faction = realm, Kind = "lord", Men = 900, Strength = 1500, X = 171, Y = 100, Doing = "BesiegeSettlement", Spottable = true };
            PartyRow Me(string inside) => new PartyRow { Id = "main_party", Leader = "lord_aragorn", Name = "Aragorn", Faction = "player_k", Kind = "lord", Men = 300, Strength = 700, X = 170, Y = 100, InSettlement = inside, Doing = "Hold" };
            Snapshot World(string place, string besiegers, string inside, bool plays = true)
            {
                Snapshot s = ToolWorld(69000, Camp(besiegers), Me(inside));
                s.HumanPlays = plays;
                s.SettlementById[place].BesiegedBy = besiegers;
                s.SettlementById[place].Besieger = "p_camp";
                s.Sieges.Add(new SiegeRow { Settlement = place, Besieger = "p_camp", BesiegerFaction = besiegers, StartHours = 68990, WallLevel = 1, Prep = 0.5f, PrepRate = 0.04f });
                return s;
            }
            string Line(Snapshot s, string realm, string place) => Views.Clocks(s, realm, s.WatchedSees, new HashSet<string>()).FirstOrDefault(l => l.Contains("[" + place + "]")) ?? "";
            string inside1 = Line(World("castle_men", "orcs", "castle_men"), "orcs", "castle_men"), away = Line(World("castle_men", "orcs", null), "orcs", "castle_men");
            Check(inside1.TrimEnd().EndsWith(said) && away.TrimEnd().EndsWith(said), "besiege.storm-to-the-end: who besieges a place of my realm reads it with its siege, wherever I am, so that it doesn't tell where: " + (away.Length > 220 ? away.Substring(away.Length - 220) : away));
            string none = Line(World("castle_men", "orcs", null, false), "orcs", "castle_men");
            Check(none.Length > 0 && !none.Contains("fought to the end"), "besiege.storm-to-the-end: not where nobody plays in person");
            string ours = Line(World("castle_orc", "player_k", null), "orcs", "castle_orc");
            Check(ours.Length > 0 && !ours.Contains("fought to the end"), "besiege.storm-to-the-end: nor with a siege of a place of its own: " + ours.Length + " characters");
            Snapshot p = World("castle_men", "orcs", null);
            string look = InPerson.Section(p, "orcs") ?? "", mine = InPerson.Section(p, "player_k") ?? "";
            Check(look.Contains("- " + InPerson.OpenLost) && look.Contains("- " + InPerson.StormLost) && InPerson.OpenLost.Contains("your commander has no retreat") && InPerson.OpenLost.EndsWith(BannerlordAgents.Battle.BattleRetreat.OpenLost)
                  && BannerlordAgents.Battle.BattleRetreat.Means("field battle", "attacker", false, false).Contains(BannerlordAgents.Battle.BattleRetreat.OpenLost), "reports.to-the-end: every enemy realm can look up that no battle I fight in person has a retreat, and what one lost in the open leaves, in the words its commander reads");
            string here = InPerson.Section(World("castle_men", "orcs", "castle_men"), "orcs") ?? "";
            Check(look == here, "reports.to-the-end: the same wherever I am");
            Check(look.Contains(InPerson.StormLost) && InPerson.StormLost.Contains("When it is lost") && !mine.Contains("fought to the end"), "besiege.storm-to-the-end: every enemy realm can look up what such a storm is and what a lost one leaves; my own realm's page is as it was");
            // what is reckoned of a battle with me lets nobody of theirs get away
            PartyRow weak = Camp("orcs");
            weak.Men = 200; weak.Strength = 250; weak.Morale = 60;
            Snapshot f = ToolWorld(69010, weak, Me(null));
            f.WatchedSees["main_party"] = new Sighting { Party = "main_party", By = "Azog", Distance = 2f };
            f.SettlementById["castle_men"].Besieger = null;
            string Odds() => Forecast.FieldOddsText(BannerlordAgents.Tools.Runner.WorldFor(f), new List<PartyRow> { f.PartyById["p_camp"] }, f.PartyById["main_party"]) ?? "";
            string odds = Odds();
            f.HumanPlays = false;
            string plain = Odds();
            Check(odds.Contains("would lose to it") && odds.EndsWith(Forecast.NoRetreatFromHim) && !odds.Contains("they get away") && plain.Contains("would lose to it") && !plain.Contains("retreats from him"),
                  "reports.odds-to-the-end: what is reckoned of a battle with me says that no army of theirs retreats from me: " + odds + " / with nobody in person: " + plain);
            p.HumanPlays = false;
            Check(InPerson.Section(p, "orcs") == null, "besiege.storm-to-the-end: nothing of it where nobody plays in person");
        }
    }
}
