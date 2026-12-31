using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BannerlordAgents;
using BannerlordAgents.Battle;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;

namespace ShapedBench
{
    /// <summary>
    /// A retreat made in the open, carried out on the map (contract battle-retreat, section 5): the module's BattleRetreatMap with the game's own battle, parties, rosters, event and its own
    /// catching of the beaten (MapEvent.CaptureDefeatedPartyMembers). Made up are who is in the battle and how it went. What comes after the results (setting the army down, breaking parties
    /// up) isn't in it.
    /// </summary>
    internal static class SavedChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static void All()
        {
            object before = Game();
            try { Made(); Shared(); Dead(); DeadAndBeaten(); KeepsAway(); Faults(); Late(); NotMade(); AtVillage(); Anew(); }
            finally { Here(before); }
        }

        // ---------------------------------------------------------------- the made-up campaign

        internal static T Bare<T>() { object o = FormatterServices.GetUninitializedObject(typeof(T)); GC.SuppressFinalize(o); return (T)o; }
        internal static void Set(object o, string name, object value) => MadeBattle.Set(o, name, value);
        internal static CharacterObject _infantry, _archer;
        internal static Campaign _campaign;

        internal static object Game()
        {
            FieldInfo current = typeof(Game).GetField("_current", Any) ?? typeof(Game).GetField("<Current>k__BackingField", Any);
            object was = current.GetValue(null);
            var game = Bare<Game>();
            Set(game, "PlayerTroop", Bare<CharacterObject>());
            Set(game, "RandomGenerator", new MBFastRandom(7));
            current.SetValue(null, game);
            _campaign = Bare<Campaign>();
            Here(_campaign);
            var models = Bare<GameModels>();
            Set(models, "BattleRewardModel", new DefaultBattleRewardModel());
            Set(models, "CharacterStatsModel", new DefaultCharacterStatsModel());
            Set(_campaign, "_gameModels", models);
            var events = new CampaignEvents();
            Set(_campaign, "CampaignEvents", events);
            Set(_campaign, "CampaignEventDispatcher", Activator.CreateInstance(typeof(CampaignEventDispatcher), Any, null, new object[] { new CampaignEventReceiver[] { events } }, null));
            Set(_campaign, "MapTimeTracker", Activator.CreateInstance(typeof(Campaign).Assembly.GetType("TaleWorlds.CampaignSystem.MapTimeTracker", true), true));
            _infantry = Bare<CharacterObject>();
            _archer = Bare<CharacterObject>();
            return was;
        }

        internal static void Here(object campaign) { if (campaign is Campaign || campaign == null) typeof(Campaign).GetProperty(nameof(Campaign.Current)).GetSetMethod(true).Invoke(null, new[] { campaign }); }

        internal static Hero Lord(string name, int health)
        {
            var h = Bare<Hero>();
            var c = Bare<CharacterObject>();
            Set(c, "_heroObject", h);
            Set(h, "_characterObject", c);
            Set(h, "_name", new TextObject("{=!}" + name));
            Set(h, "_health", health);
            Set(h, "_heroState", Hero.CharacterStates.Active);
            Set(h, "Occupation", Occupation.Lord);
            return h;
        }

        private static PartyBase Party(Hero lord)
        {
            var mp = Bare<MobileParty>();
            var p = Bare<PartyBase>();
            Set(p, "MobileParty", mp);
            Set(mp, "Party", p);
            Set(p, "MemberRoster", new TroopRoster(p));
            Set(p, "PrisonRoster", new TroopRoster(p));
            Set(mp, "_attachedParties", new MBList<MobileParty>());
            var c = Bare<LordPartyComponent>();
            Set(c, "_leader", lord);
            Set(c, "MobileParty", mp);
            Set(mp, "_partyComponent", c);
            Set(mp, "IsLordParty", true);
            mp.StringId = "party of " + (lord?.Name?.ToString() ?? "nobody");
            if (lord != null) p.MemberRoster.AddToCounts(lord.CharacterObject, 1);
            return p;
        }

        /// <summary>A battle in which an army attacked me and lost: its parties, I with my own, and whoever is with me.</summary>
        internal sealed class Fight
        {
            internal readonly MapEvent Event = Bare<MapEvent>();
            internal readonly MapEventSide[] Sides = { Bare<MapEventSide>(), Bare<MapEventSide>() };
            internal readonly PartyBase Me = Party(null);
            internal readonly BattleFullRetreat Retreat = new BattleFullRetreat();
            internal string Told;
            internal double Rest;

            internal Fight(MapEvent.BattleTypes type = MapEvent.BattleTypes.FieldBattle)
            {
                Set(Event, "_sides", Sides);
                Set(Event, "_mapEventType", type);
                Set(Event, "_battleState", BattleState.DefenderVictory);
                Set(Event, "RetreatingSide", BattleSideEnum.None);
                Set(Event, "Position", new CampaignVec2(Vec2.Zero, true));
                for (int i = 0; i < 2; i++)
                {
                    Set(Sides[i], "_battleParties", new MBList<MapEventParty>());
                    Set(Sides[i], "_mapEvent", Event);
                    Set(Sides[i], "MissionSide", (BattleSideEnum)i);
                }
                Set(_campaign, "MainParty", Me.MobileParty);
                Join(Me, 0, 1000);
                Me.MemberRoster.AddToCounts(_infantry, 100);
                var e = Bare<PlayerEncounter>();
                Set(e, "_mapEvent", Event);
                Set(e, "PlayerSide", BattleSideEnum.Defender);
                Set(e, "OpponentSide", BattleSideEnum.Attacker);
                Set(_campaign, "PlayerEncounter", e);
                PlayerEncounter.CampaignBattleResult = CampaignBattleResult.GetResult(BattleState.DefenderVictory);
                Retreat.Look(3, 3, 700, 0);
                Retreat.Declare(750);
            }

            internal MapEventParty Join(PartyBase p, int side, int did = 1)
            {
                var m = Bare<MapEventParty>();
                Set(m, "Party", p);
                foreach (string r in new[] { "_woundedInBattle", "_diedInBattle", "_routedInBattle" }) Set(m, r, TroopRoster.CreateDummyTroopRoster());
                Set(m, "_contributionToBattle", did);
                Set(p, "_mapEventSide", Sides[side]);
                ((MBList<MapEventParty>)typeof(MapEventSide).GetField("_battleParties", Any).GetValue(Sides[side])).Add(m);
                if (Sides[side].LeaderParty == null) Set(Sides[side], "LeaderParty", p);
                return m;
            }

            /// <summary>One of the army that attacked: its healthy infantry, those knocked down in this battle, and those hurt before.</summary>
            internal PartyBase Enemy(Hero lord, int fit, int down, int hurt)
            {
                PartyBase p = Party(lord);
                MapEventParty m = Join(p, 1);
                p.MemberRoster.AddToCounts(_infantry, fit + down + hurt, false, down + hurt);
                if (down > 0) m.WoundedInBattle.AddToCounts(_infantry, down, false, down);
                return p;
            }

            internal string Leave(string why = null, bool storm = false, bool decided = true) => Told = BattleRetreatMap.End("20261230-230000", why, storm, Retreat, decided ? new MissionResult(BattleState.DefenderVictory, true, false, false) : null, Rest);

            /// <summary>The game hands out the results: it tells everybody, then catches whom it may.</summary>
            internal void Results()
            {
                CampaignEventDispatcher.Instance.OnPlayerBattleEnd(Event);
                typeof(MapEvent).GetMethod("CaptureDefeatedPartyMembers", Any).Invoke(Event, new object[] { new MBList<MapEventParty>(Sides[0].Parties), new MBList<MapEventParty>(Sides[1].Parties) });
            }

            internal int Mine => PlayerEncounter.Current.RosterToReceiveLootPrisoners.TotalManCount;
            internal static string Is(PartyBase p) => p.MemberRoster.TotalManCount + " (" + p.MemberRoster.TotalWounded + " hurt)";
        }

        // ---------------------------------------------------------------- the checks

        private static void Made()
        {
            var f = new Fight();
            Hero zaya = Lord("Zaya", 100), temun = Lord("Temun", 5), rhia = Lord("Rhia", 3);
            PartyBase well = f.Enemy(zaya, 300, 40, 12), down = f.Enemy(temun, 1, 5, 3), beaten = f.Enemy(rhia, 0, 7, 4);
            well.MemberRoster.AddToCounts(_archer, 80, false, 6);
            f.Leave();
            Check.That("as I leave the field the retreat is noted by the game's own note, and the result says that the enemy retreated",
                f.Event.RetreatingSide == BattleSideEnum.Attacker && f.Event.EndedByRetreat && PlayerEncounter.CampaignBattleResult.EnemyRetreated && PlayerEncounter.CampaignBattleResult.PlayerVictory, f.Event.RetreatingSide);
            Check.That("nobody has been moved yet", f.Mine == 0 && well.MemberRoster.TotalManCount == 433, Fight.Is(well));
            Check.That("the agent is told who is left", f.Told == "Your army is left on the map: 398 men in 2 parties. 56 of its men are prisoners. Nothing is left of the party of Rhia.", f.Told);
            f.Results();
            Check.That("the men knocked down are mine, and those hurt before stay with their lords", well.MemberRoster.TotalManCount == 393 && well.MemberRoster.TotalWounded == 18 && well.MemberRoster.Contains(zaya.CharacterObject), Fight.Is(well));
            Check.That("a lord who is down stays while he has a healthy man", down.MemberRoster.TotalManCount == 5 && down.LeaderHero == temun, Fight.Is(down));
            Check.That("a beaten party is empty, without a leader, and its lord is caught", beaten.MemberRoster.TotalManCount == 0 && beaten.LeaderHero == null && PlayerEncounter.Current.RosterToReceiveLootPrisoners.Contains(rhia.CharacterObject), Fight.Is(beaten));
            TroopRoster got = PlayerEncounter.Current.RosterToReceiveLootPrisoners;
            Check.That("I have 56 men and one lord, all of them hurt, and the game's own way of catching took nobody more", got.TotalManCount == 57 && got.TotalRegulars == 56 && got.TotalWoundedRegulars == 56, got.TotalManCount + ", hurt " + got.TotalWounded);
            BattleRetreatMap.Made last = BattleRetreatMap.Last;
            Check.That("what became of each party is kept with the battle's name", last != null && last.Battle == "20261230-230000" && last.Told == f.Told && last.Parties.Count == 3 && last.Ids[2] == "party of Rhia" && BattleSaved.Stay(last.Parties[0]) == 393, last?.Told);
            int before = got.TotalManCount;
            CampaignEventDispatcher.Instance.OnPlayerBattleEnd(f.Event);
            Check.That("a second word of the game moves nobody", got.TotalManCount == before);
        }

        /// <summary>Lords who fight on my side get their part, by what each did.</summary>
        private static void Shared()
        {
            var f = new Fight();
            PartyBase ally = Party(Lord("Aragorn", 100));
            f.Join(ally, 0, 1000);
            f.Enemy(Lord("Zaya", 100), 500, 400, 0);
            f.Leave();
            f.Results();
            Check.That("the prisoners are shared between me and those on my side", f.Mine + ally.PrisonRoster.TotalManCount == 400 && f.Mine > 120 && ally.PrisonRoster.TotalManCount > 120 && ally.PrisonRoster.TotalWounded == ally.PrisonRoster.TotalManCount,
                f.Mine + " mine, " + ally.PrisonRoster.TotalManCount + " his");
        }

        /// <summary>A lord who died stays in his party until the game buries him: he is counted nowhere, and none of his men but those knocked down is caught.</summary>
        private static void Dead()
        {
            var f = new Fight();
            Hero grisha = Lord("Grisha", 1), grasha = Lord("Grasha", 1), son = Lord("Ufta", 100);
            foreach (Hero h in new[] { grisha, grasha }) Set(h, "DeathMark", TaleWorlds.CampaignSystem.Actions.KillCharacterAction.KillCharacterActionDetail.DiedInBattle);
            PartyBase alone = f.Enemy(grisha, 90, 2, 6), led = f.Enemy(grasha, 50, 1, 4);
            led.MemberRoster.AddToCounts(son.CharacterObject, 1);
            var army = Bare<Army>();
            Set(army, "LeaderParty", led.MobileParty);
            Set(led.MobileParty, "_army", army);
            f.Leave();
            Check.That("a dead lord's party breaks up, one with another hero goes on, and the army breaks up with its leader", f.Told == "Your army is left on the map: 55 men in 1 party. 3 of its men are prisoners. The party of Grisha breaks up, for its lord is dead. "
                + "Grasha is dead, and somebody else leads that party now. The army breaks up, for its leader is dead.", f.Told);
            f.Results();
            Check.That("only those knocked down are caught, and the dead stay for the game to bury", f.Mine == 3 && alone.MemberRoster.TotalManCount == 97 && alone.LeaderHero == grisha && led.MemberRoster.TotalManCount == 56, Fight.Is(alone) + ", " + Fight.Is(led));
        }

        /// <summary>The game works out as a campaign begins how long an hour is; without it no hour can be told. Gives what it was before.</summary>
        private static object Hour(object ticks)
        {
            FieldInfo hour = typeof(CampaignTime).GetField("TimeTicksPerHour", Any);
            object had = hour.GetValue(null);
            hour.SetValue(null, ticks);
            return had;
        }

        /// <summary>A dead lord is caught by nobody, also where his whole party is beaten; and a hero who died beside him takes nothing over.</summary>
        private static void DeadAndBeaten()
        {
            var f = new Fight();
            Hero grisha = Lord("Grisha", 1), grasha = Lord("Grasha", 1), son = Lord("Ufta", 100);
            foreach (Hero h in new[] { grisha, grasha, son }) Set(h, "DeathMark", TaleWorlds.CampaignSystem.Actions.KillCharacterAction.KillCharacterActionDetail.DiedInBattle);
            PartyBase beaten = f.Enemy(grisha, 0, 3, 2), led = f.Enemy(grasha, 50, 1, 4);
            led.MemberRoster.AddToCounts(son.CharacterObject, 1);
            f.Leave();
            Check.That("where the lord and the other hero are both dead nobody takes the party over", f.Told?.Contains("The party of Grasha breaks up") == true && !f.Told.Contains("somebody else leads"), f.Told);
            f.Results();
            Check.That("a dead lord whose party is beaten is caught by nobody, and stays for the game to bury", f.Mine == 6 && !PlayerEncounter.Current.RosterToReceiveLootPrisoners.Contains(grisha.CharacterObject)
                && beaten.MemberRoster.Contains(grisha.CharacterObject) && beaten.LeaderHero == grisha, f.Mine + " mine, " + Fight.Is(beaten));
        }

        /// <summary>Who is left keeps away from me for the hours that were set; a party of which nothing is left has no such hours (contract retreat-rest).</summary>
        private static void KeepsAway()
        {
            object had = Hour(new DefaultCampaignTimeModel().TimeTicksPerMillisecond * 3600000L);
            RetreatRest.Reset();
            try
            {
                var f = new Fight { Rest = 12 };
                Clan Of_(string name) { var c = Bare<Clan>(); c.StringId = name; return c; }
                Clan theirs = Of_("orcs");
                Set(f.Me.MobileParty, "_actualClan", Of_("gondor"));
                MobileParty Of(string name, int fit)
                {
                    MobileParty p = f.Enemy(Lord(name, 100), fit, 5, 0).MobileParty;
                    if (fit == 0) p.Party.MemberRoster.AddToCounts(p.LeaderHero.CharacterObject, -1);
                    Set(p, "Ai", Bare<MobilePartyAi>());
                    Set(p.Ai, "_mobileParty", p);
                    Set(p, "IsActive", true);
                    Set(p, "_actualClan", theirs);
                    return p;
                }
                MobileParty left = Of("Zaya", 30), gone = Of("Temun", 0);
                double now = CampaignTime.Now.ToHours;
                f.Leave();
                bool before = RetreatRest.Of(left.StringId, now) != null;
                f.Results();
                Check.That("once the results are handed out, and not before, who is left keeps away from me for twelve hours", !before && RetreatRest.Of(left.StringId, now)?.Until == now + 12 && left.Ai.DoNotAttackMainPartyUntil.IsFuture, RetreatRest.Of(left.StringId, now)?.Until);
                Check.That("a party of which nothing is left isn't noted", RetreatRest.Of(gone.StringId, now) == null);
            }
            finally { RetreatRest.Reset(); Hour(had); }
        }

        private static void Faults()
        {
            foreach (var x in new[]
            {
                new KeyValuePair<string, Action<Fight, PartyBase>>("a garrison fights on its side", (f, p) => Set(p.MobileParty, "IsGarrison", true)),
                new KeyValuePair<string, Action<Fight, PartyBase>>("the game counts it as a sally", (f, p) => Set(f.Event, "_mapEventType", MapEvent.BattleTypes.SallyOut)),
                new KeyValuePair<string, Action<Fight, PartyBase>>("it isn't won for me on the map", (f, p) => Set(f.Event, "_battleState", BattleState.None)),
                new KeyValuePair<string, Action<Fight, PartyBase>>("it isn't my battle", (f, p) => Set(PlayerEncounter.Current, "_mapEvent", null)),
                new KeyValuePair<string, Action<Fight, PartyBase>>("the game counts a pursuit", (f, p) => Set(f.Event, "PursuitRoundNumber", 2))
            })
            {
                var f = new Fight();
                PartyBase p = f.Enemy(Lord("Zaya", 100), 30, 10, 5);
                x.Value(f, p);
                f.Leave();
                Check.That("nothing is changed when " + x.Key, f.Told == null && f.Event.RetreatingSide == BattleSideEnum.None && !PlayerEncounter.CampaignBattleResult.EnemyRetreated, f.Told);
            }
        }

        /// <summary>A fault only shows when the results are handed out: the note is taken back, and the game catches as after any battle I win.</summary>
        private static void Late()
        {
            var f = new Fight();
            PartyBase p = f.Enemy(null, 30, 10, 5);
            f.Leave();
            Check.That("first it is noted", f.Told != null && f.Event.EndedByRetreat);
            Set(p.MobileParty, "IsGarrison", true);
            f.Results();
            Check.That("a later fault takes the note back, and the whole party is gone, as after a battle that was lost", f.Event.RetreatingSide == BattleSideEnum.None && p.MemberRoster.TotalManCount == 0 && f.Mine >= 15, Fight.Is(p) + ", mine " + f.Mine);

            f = new Fight();
            p = f.Enemy(null, 30, 10, 5);
            f.Leave();
            var other = new Fight();
            PartyBase q = other.Enemy(null, 20, 10, 5);
            other.Results();
            Check.That("a note of one battle does nothing in another", other.Event.RetreatingSide == BattleSideEnum.None && q.MemberRoster.TotalManCount == 0 && p.MemberRoster.TotalManCount == 45, Fight.Is(p) + ", " + Fight.Is(q));
        }

        /// <summary>At a village the game sends the leader of the raid back to it as the very last step: he stands instead, and only he, once the battle is over on the map.</summary>
        private static void AtVillage()
        {
            var f = new Fight(MapEvent.BattleTypes.Raid);
            Settlement village = Bare<Settlement>(), other = Bare<Settlement>();
            Set(f.Event, "MapEventSettlement", village);
            var l = new List<MobileParty>();
            foreach (Settlement to in new[] { village, other })
            {
                MobileParty p = f.Enemy(null, 30, 10, 5).MobileParty;
                Set(p, "Ai", Bare<MobilePartyAi>());
                Set(p.Ai, "_mobileParty", p);
                Set(p, "IsActive", true);
                Set(p, "_defaultBehavior", AiBehavior.RaidSettlement);
                Set(p, "_targetSettlement", to);
                l.Add(p);
            }
            f.Leave();
            CampaignEventDispatcher.Instance.OnPlayerBattleEnd(f.Event);
            CampaignEventDispatcher.Instance.Tick(0.1f);
            Check.That("while the battle still stands on the map nothing is done", l[0].DefaultBehavior == AiBehavior.RaidSettlement);
            foreach (MobileParty p in l) Set(p.Party, "_mapEventSide", null);
            Set(f.Event, "_state", MapEventState.WaitingRemoval);
            CampaignEventDispatcher.Instance.Tick(0.1f);
            Check.That("then he who was sent back to the village stands, and another goes where he goes", l[0].DefaultBehavior == AiBehavior.Hold && l[1].DefaultBehavior == AiBehavior.RaidSettlement, l[0].DefaultBehavior + ", " + l[1].DefaultBehavior);
        }

        /// <summary>
        /// The game's own word that a lord leaves me alone, given at his retreat (contract retreat-rest): an order his realm gives him afterwards and that leads him at me takes it back, for him and
        /// for all who march with him. While it stands the game lets a lord who reaches me only talk (HeroHelper.WillLordAttack), which can't be asked here: it needs the whole campaign.
        /// The save keeps the word as an hour, so one that was taken back before the save is over after a load too.
        /// </summary>
        private static void Anew()
        {
            var f = new Fight();
            MobileParty Lord_(string name)
            {
                MobileParty p = f.Enemy(Lord(name, 100), 30, 0, 0).MobileParty;
                Set(p, "Ai", Bare<MobilePartyAi>());
                Set(p.Ai, "_mobileParty", p);
                Set(p, "IsActive", true);
                return p;
            }
            MethodInfo may = typeof(Orders).GetMethod("MayFightMe", Any), at = typeof(Orders).GetMethod("GoesAtMe", Any);
            bool Keeps(MobileParty p) => p.Ai.DoNotAttackMainPartyUntil.IsFuture;
            void Word(params MobileParty[] l) { foreach (MobileParty p in l) typeof(MobilePartyAi).GetProperty("DoNotAttackMainPartyUntil").GetSetMethod(true).Invoke(p.Ai, new object[] { CampaignTime.HoursFromNow(12) }); }
            MobileParty led = Lord_("Zaya"), along = Lord_("Temun"), other = Lord_("Rhia");
            ((MBList<MobileParty>)typeof(MobileParty).GetField("_attachedParties", Any).GetValue(led)).Add(along);
            object had = Hour(new DefaultCampaignTimeModel().TimeTicksPerMillisecond * 3600000L);
            double now = CampaignTime.Now.ToHours;
            RetreatRest.Reset();
            try
            {
                Orders.HandOrder Order(int poke) => new Orders.HandOrder { Party = led, Lord = led.LeaderHero, Verb = "engage", Target = f.Me.MobileParty, Poke = poke };
                void Give(Orders.HandOrder o) { if ((bool)at.Invoke(null, new object[] { o })) may.Invoke(null, new object[] { o }); }   // as Orders.Apply begins
                Word(led, along, other);
                Give(Order(9));
                Check.That("without a retreat of his nothing of the game's own word is touched", Keeps(led) && Keeps(along));
                RetreatRest.Made(new[] { led.StringId, along.StringId, other.StringId }, id => "orcs", r => 5, "gondor", now, 12);
                Give(Order(5));
                Check.That("after a retreat an order from before it leaves the game's word standing", Keeps(led) && Keeps(along) && Keeps(other));
                Orders.HandOrder home = Order(6);
                home.Verb = "hold";
                home.Target = null;
                Give(home);
                Check.That("so does a new one that doesn't lead him at me", Keeps(led) && Keeps(along));
                // the order's own start does it, whatever else it needs of a whole campaign
                try { typeof(Orders).GetMethod("Apply", Any).Invoke(null, new object[] { Order(6) }); }
                catch (TargetInvocationException) { }
                Check.That("a new order that leads him at me takes it back, for him and those who march with him, and for nobody else", !Keeps(led) && !Keeps(along) && Keeps(other));
                Check.That("and the hour it is set to is over, so that a save made now keeps it over", led.Ai.DoNotAttackMainPartyUntil.ToHours <= now + 1e-6, led.Ai.DoNotAttackMainPartyUntil.ToHours);
            }
            finally { RetreatRest.Reset(); Hour(had); }
        }

        private static void NotMade()
        {
            var f = new Fight();
            f.Enemy(null, 30, 10, 5);
            Check.That("a fight to the death, a storm, and a battle I left leave everything as it is", f.Leave(BattleRetreat.InTheOpen) == null && f.Leave(null, true) == null && f.Leave(null, false, false) == null && f.Event.RetreatingSide == BattleSideEnum.None);
            f.Retreat.End();
            Check.That("so does one without a full retreat", f.Leave() == null && f.Event.RetreatingSide == BattleSideEnum.None);
        }
    }
}
