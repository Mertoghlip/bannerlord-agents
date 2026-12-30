using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Battle;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using Fight = ShapedBench.SavedChecks.Fight;

namespace ShapedBench
{
    /// <summary>
    /// The moment a battle ends on the map (contract battle-report, section 5), with the module's own Notices and the game's own battle and rosters: which realm reads the report, which the
    /// news lines as ever, and what the report says of the result and its cost.
    /// </summary>
    internal static class ReportMapChecks
    {
        private static Kingdom _rhun, _orcs, _mine;
        private static string _dir;
        private static int _n;

        internal static void All()
        {
            object before = SavedChecks.Game();
            _dir = Path.Combine(Path.GetTempPath(), "report-map-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                _rhun = Realm("rhun", "Rhûn"); _orcs = Realm("orcs", "Orcs"); _mine = Realm("gondor", "Gondor");
                SavedChecks.Set(SavedChecks._campaign, "PlayerDefaultFaction", House(_mine));
                _town = Place("town_V2", "Osgiliath", 4.2f, 0);
                var places = SavedChecks.Bare<CampaignObjectManager>();
                SavedChecks.Set(places, "Settlements", new MBReadOnlyList<Settlement>(new List<Settlement> { Place("town_far", "Umbar", 90, 90), _town }));
                SavedChecks.Set(SavedChecks._campaign, "CampaignObjectManager", places);
                Bridge.Seats = new List<Kingdom> { _rhun, _orcs, _mine };
                Bridge.Running = true;
                Background.Start();
                Lost(); Won(); Off(); Retreats(); Storm(); Goes(); Reset();
            }
            finally
            {
                Bridge.Running = false;
                Bridge.Seats = null;
                BattleReportMap.Reset();
                Background.Finish(5000);
                BattleReportDesk.Reset(null, null, null, 0);
                Names.Clear();
                SavedChecks.Here(before);
                try { Directory.Delete(_dir, true); } catch (IOException) { }
            }
        }

        // ---------------------------------------------------------------- who is there

        private static Settlement _town;

        private static Kingdom Realm(string id, string name)
        {
            var k = SavedChecks.Bare<Kingdom>();
            k.StringId = id;
            SavedChecks.Set(k, "Name", new TextObject("{=!}" + name));
            return k;
        }

        private static Clan House(Kingdom k)
        {
            var c = SavedChecks.Bare<Clan>();
            SavedChecks.Set(c, "_kingdom", k);
            return c;
        }

        private static Settlement Place(string id, string name, float x, float y)
        {
            var s = SavedChecks.Bare<Settlement>();
            s.StringId = id;
            SavedChecks.Set(s, "_name", new TextObject("{=!}" + name));
            SavedChecks.Set(s, "_position", new CampaignVec2(new Vec2(x, y), true));
            SavedChecks.Set(s, "Party", SavedChecks.Bare<PartyBase>());
            return s;
        }

        /// <summary>A lord's party that had so many healthy men as the battle began and has so many now.</summary>
        private static PartyBase Lord(Fight f, string name, Kingdom realm, int began, int now, bool caught = false)
        {
            Hero h = SavedChecks.Lord(name, 100);
            h.StringId = "lord_" + name;
            PartyBase p = f.Enemy(h, now, 0, 0);
            MapEventParty e = f.Event.PartiesOnSide(BattleSideEnum.Attacker).First(x => x.Party == p);
            SavedChecks.Set(e, "_healthyManCountAtStart", began + 1);   // he himself is one of them
            SavedChecks.Set(p.MobileParty, "_actualClan", House(realm));
            SavedChecks.Set(p.MobileParty.LordPartyComponent, "Owner", h);
            if (!caught) return p;
            SavedChecks.Set(p.MobileParty.LordPartyComponent, "_leader", null);
            SavedChecks.Set(h, "_heroState", Hero.CharacterStates.Prisoner);
            return p;
        }

        /// <summary>An army of Rhûn with a lord of the orcs in it attacked me and lost.</summary>
        private static Fight Army(MapEvent.BattleTypes type = MapEvent.BattleTypes.FieldBattle, bool caught = true)
        {
            var f = new Fight(type);
            SavedChecks.Set(f.Me.MobileParty, "_actualClan", House(_mine));
            f.Me.MobileParty.StringId = "main_party";
            Lord(f, "Khamul", _rhun, 9000, 100);
            Lord(f, "Zaya", _rhun, 1000, 0, caught);
            Lord(f, "Bolg", _orcs, 1500, 200);
            return f;
        }

        private static BattleReportMap.Go Opens(Fight f, string battle)
        {
            var about = new BattleAbout { Campaign = "camp", Load = "L1", Hours = 100, Date = "Autumn 3, 1089, 14:00", Kind = f.Event.IsSiegeAssault ? BattleKinds.Storm : BattleKinds.Field, Side = "attacker", OwnMen = 11500, TheirMen = 100 };
            BattleReportMap.Go go = BattleReportMap.Opens(f.Event, about, "rhun", battle);
            go.Report.Answered = true;
            return go;
        }

        /// <summary>The battle ends on the map, and everybody has read what the game's news and the hour bring. on: Rhûn's agent is switched on.</summary>
        private static Dictionary<string, List<Notice>> Ends(Fight f, bool on = true)
        {
            string dir = Path.Combine(_dir, (++_n).ToString());
            AgentConfig Of(string realm, string mode, string kind = "realm") => new AgentConfig { Realm = realm, Mode = mode, Kind = kind, ChannelDir = Path.Combine(dir, realm) };
            var h = new History { Load = "L1", Before = new List<HistoryStep>() };
            Background.Finish(20000);
            Brain.Reset("report-map", 100, new List<AgentConfig> { Of("rhun", on ? "live" : "off"), Of("orcs", "live"), Of("gondor", "live", "lieutenant") }, null, h);
            BattleReportDesk.Reset(dir, "camp", h, 100);
            Notices.OnBattleEnded(f.Event);
            Background.Post("the hour", () => { foreach (string r in new[] { "rhun", "orcs", "gondor" }) BattleReportDesk.Hour(Agents.Of(r), 101); });
            Check.That("the helper came to its end", Background.Finish(20000));
            return new[] { "rhun", "orcs", "gondor" }.ToDictionary(r => r, r => Agents.Of(r).Memory.News.ToList());
        }

        private static string Kinds(IEnumerable<Notice> l) => string.Join(", ", l.Select(n => n.Kind));
        private static string Same(IEnumerable<Notice> l) => string.Join("\n", l.Select(n => n.Kind + "|" + n.Text + "|" + n.Quiet + "|" + n.Place + "|" + n.RecordOnly + "|" + (n.Since == null ? "" : string.Join(";", n.Since.Where(s => s.Key != "rhun").Select(s => s.Key + "=" + s.Value)))));

        // ---------------------------------------------------------------- the checks

        private static Dictionary<string, List<Notice>> _asEver;

        private static void Lost()
        {
            _asEver = Ends(Army());
            Check.That("without a commander the realm reads the news lines as ever", Kinds(_asEver["rhun"]) == "battle_big, battle" && Kinds(_asEver["orcs"]) == "battle_big" && Kinds(_asEver["gondor"]) == "battle", Kinds(_asEver["rhun"]) + " / " + Kinds(_asEver["orcs"]) + " / " + Kinds(_asEver["gondor"]));

            Fight f = Army();
            BattleReportMap.Go go = Opens(f, "20261230-100000");
            go.Report.Fallen = 3000;
            BattleReportMap.Left(go);
            Dictionary<string, List<Notice>> l = Ends(f);
            string wanted = "The battle at the spot 4 west of Osgiliath [p0_0], Autumn 3, 1089, 14:00 (field battle), which the human player fought in person: you lost. You were the attacker, under Khamul, with 11,500 men against 100. Yours: 3,000 fell. "
                + "It cost your realm 9,900 men and 1 lord, who is a prisoner now: Zaya. Your commander's own words on it come with a later message, if it writes any.";
            Check.That("with one it reads the report alone, with the result and what it cost that realm", Kinds(l["rhun"]) == "battle_report" && l["rhun"][0].Text == wanted, l["rhun"].Count == 0 ? "none" : l["rhun"][0].Text);
            Check.That("the other realm and mine read what they always did, word for word", Same(l["orcs"]) == Same(_asEver["orcs"]) && Same(l["gondor"]) == Same(_asEver["gondor"]) && Agents.Of("rhun").Memory.SinceLast.Count == 0, Same(l["orcs"]) + " / " + Same(l["gondor"]));
            Check.That("a report in the time of the clock on the wall", go.Report.EndedUtc.Length == 20 && go.Report.EndedUtc.EndsWith("Z"), go.Report.EndedUtc);
        }

        private static void Won()
        {
            Fight f = Army();
            SavedChecks.Set(f.Event, "_battleState", BattleState.AttackerVictory);
            BattleReportMap.Left(Opens(f, "20261230-100100"));
            Dictionary<string, List<Notice>> l = Ends(f);
            Check.That("a won one doesn't wake, however many fell", Kinds(l["rhun"]) == "battle_report" && l["rhun"][0].RecordOnly && l["rhun"][0].Text.Contains("in person: you won. ") && Agents.Of("rhun").Memory.SinceLast.Count == 1, l["rhun"].FirstOrDefault()?.Text);
            Check.That("while the other realm is woken as ever", Kinds(l["orcs"]) == "battle_big");
        }

        private static void Off()
        {
            Fight f = Army();
            BattleReportMap.Left(Opens(f, "20261230-100200"));
            Dictionary<string, List<Notice>> l = Ends(f, false);
            Check.That("an agent switched off by then: no report, and all news lines as before", new[] { "rhun", "orcs", "gondor" }.All(r => Same(l[r]) == Same(_asEver[r])), Kinds(l["rhun"]));
            f = Army();
            BattleReportMap.Left(Opens(Army(), "20261230-100201"));
            l = Ends(f);
            Check.That("a note of another battle does nothing in this one", Same(l["rhun"]) == Same(_asEver["rhun"]));
            BattleReportMap.Reset();
        }

        /// <summary>A retreat of its whole army in the open: made on the map or not, by the game's own word and not by ours.</summary>
        private static void Retreats()
        {
            Fight f = Army(caught: false);
            BattleReportMap.Go go = Opens(f, "20261230-230000");   // the name under which the bench's battle retreats
            go.Retreated = true;
            f.Leave();
            f.Results();
            BattleReportMap.Left(go);
            Dictionary<string, List<Notice>> l = Ends(f);
            Check.That("made on the map: broken off, and it wakes", l["rhun"].Count == 1 && go.Report.Ended == BattleReports.BrokenOff && l["rhun"][0].News == "battle_lost" && f.Event.HasWinner, go.Report.Ended + ", " + (f.Told ?? "no retreat") + ", " + BattleRetreatMap.Last?.Battle);
            Check.That("as long as nothing rests no other realm reads a line of it", Same(l["orcs"]) == Same(_asEver["orcs"]), Same(l["orcs"]));

            f = Army();
            go = Opens(f, "20261230-100301");
            go.Retreated = true;
            BattleReportMap.Left(go);
            Ends(f);
            Check.That("one that couldn't be carried out there is lost", go.Report.Ended == BattleReports.Lost, go.Report.Ended);
        }

        private static void Storm()
        {
            foreach (bool gone in new[] { false, true })
            {
                Fight f = Army(MapEvent.BattleTypes.Siege);
                SavedChecks.Set(f.Event, "MapEventSettlement", _town);
                BattleReportMap.Go go = Opens(f, "2026123" + (gone ? 1 : 0) + "-100400");
                go.Retreated = true;
                BattleReportMap.Left(go);
                if (!gone) SavedChecks.Set(f.Event, "_battleState", BattleState.None);   // the siege goes on: the game says of such a storm that nobody has won
                Dictionary<string, List<Notice>> l = Ends(f);
                if (gone) Check.That("a storm in which nobody was left to go on with is lost, also after a retreat", go.Report.Ended == BattleReports.Lost, go.Report.Ended);
                else Check.That("a storm called off is broken off and told, though the game has no winner and no news line", go.Report.Ended == BattleReports.BrokenOff && Kinds(l["rhun"]) == "battle_report" && l["rhun"][0].Place == "town_V2" && go.Report.Where == "at Osgiliath [town_V2]"
                    && go.Report.Lost == 9900 && l["orcs"].Count + l["gondor"].Count == 0, go.Report.Where + ", " + go.Report.Ended);
            }
        }

        private static void Goes()
        {
            Fight f = Army();
            BattleReportMap.Go first = Opens(f, "20261230-100500"), second = Opens(f, "20261230-100600");
            BattleReportMap.Left(first);
            BattleReportMap.Left(second);
            Dictionary<string, List<Notice>> l = Ends(f);
            Check.That("several goes at one battle: a report each, and the result and its cost in the last alone", Kinds(l["rhun"]) == "battle_report, battle_report" && first.Report.Ended == BattleReports.Undecided && first.Report.LeftByPlayer && first.Report.Lost == -1
                && second.Report.Ended == BattleReports.Lost && !second.Report.LeftByPlayer && second.Report.Lost == 9900 && l["rhun"].All(n => n.News == "battle_lost"));
            Check.That("and the news lines of it still only for the others", Same(l["orcs"]) == Same(_asEver["orcs"]));
        }

        private static void Reset()
        {
            Fight f = Army();
            BattleReportMap.Left(Opens(f, "20261230-100700"));
            BattleReportMap.Reset();
            Check.That("a load forgets what was noted before it", Same(Ends(f)["rhun"]) == Same(_asEver["rhun"]));
        }
    }
}
