using System;
using System.Collections.Generic;
using System.Reflection;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// A retreat of the enemy's whole army in the open, carried out on the map (contract battle-retreat, section 5). The game knows such a retreat from the battles it works out by
    /// itself: the side that retreats is noted in the battle, and then nobody of it is caught and no party with men is dissolved. In a battle I fight nobody notes it; that is done here,
    /// in two steps. When I leave the field (End) the battle is looked over and the retreat is noted. When the game hands out the results (HandOut), just before it does, the men who
    /// were knocked down go over to the winners, for the game would leave them with their army.
    ///
    /// The first rule: any fault leaves the battle as one that was lost (battle-retreat.fails-as-before). Everything is looked up before anything is changed, and a note that can't be
    /// followed through is taken back before the game has reckoned. Nothing here throws. Only on the game's thread.
    /// </summary>
    internal static class BattleRetreatMap
    {
        /// <summary>A retreat that was made, for the report to the realms' agents: each party as I left the field.</summary>
        internal sealed class Made
        {
            /// <summary>The battle's name, as its folder has it; null in the trial.</summary>
            public string Battle;
            public double Hours;
            public string Told;
            public List<SavedParty> Parties = new List<SavedParty>();
            /// <summary>The parties' ids on the map, in the same order.</summary>
            public List<string> Ids = new List<string>();
        }

        /// <summary>The last one that was carried out in this start of the game; Battle says which battle it was.</summary>
        internal static Made Last { get; private set; }

        /// <summary>The game can be asked which side retreats, but not told: the one thing here that needs a look behind its door.</summary>
        private static readonly MethodInfo Note = typeof(MapEvent).GetProperty(nameof(MapEvent.RetreatingSide))?.GetSetMethod(true);

        /// <summary>One party of the army that retreats: the game's record of it, and ours.</summary>
        private sealed class Row { public MapEventParty Party; public SavedParty Saved; }

        /// <summary>What was noted as I left the field and waits for the results.</summary>
        private sealed class Noted { public MapEvent Event; public BattleSideEnum Side; public string Battle; public double Rest; }
        private static Noted _noted;
        private static readonly object Results = new object(), Raid = new object();   // under these names the game knows the two listeners

        /// <summary>A campaign begins or is loaded: what was noted of the one before belongs to a map that is gone. Its listeners went with it.</summary>
        internal static void Reset() { _noted = null; _raid = null; }

        // ---------------------------------------------------------------- when I leave the field

        /// <summary>
        /// The battle is over and the game has already said of every man still running how he ran. why: what BattleRetreat.Not gave; storm: a castle or town was stormed; retreat: that of the
        /// agent's whole army; result: null when I left before it was decided; rest: for so many hours the army keeps away from me afterwards. Gives what the agent is told of it, null when no retreat was made.
        /// </summary>
        internal static string End(string battle, string why, bool storm, BattleFullRetreat retreat, MissionResult result, double rest = 0)
        {
            _noted = null;
            if (retreat == null || !retreat.Stands) return null;   // nobody ran as a whole army: there is nothing to say either
            try
            {
                string not = BattleSaved.NotMade(why, storm, retreat.Declared, result != null, result != null && result.PlayerVictory);
                if (not != null) { Log.Line("the battle agent: no retreat in the open was made: " + not); return null; }
                MapEvent me = MapEvent.PlayerMapEvent;
                string fault = Fault(me);
                if (fault != null) { Failed(fault, null); return null; }
                BattleSideEnum side = BattleSeat.SideOf(me, false);
                string told = BattleSaved.Told(Saved(Read(me, side)));
                Remember(me, side, battle, rest);
                return told;
            }
            catch (Exception e) { Failed("an error, " + e.Message, e); return null; }
        }

        /// <summary>
        /// The retreat is noted, and the result says that the enemy retreated: when the last man on the field ran off it, the game would take me back to the encounter otherwise, against
        /// those who are left. Both or neither.
        /// </summary>
        private static void Remember(MapEvent me, BattleSideEnum side, string battle, double rest)
        {
            CampaignBattleResult before = PlayerEncounter.CampaignBattleResult;
            BattleSideEnum was = me.RetreatingSide;
            try
            {
                PlayerEncounter.CampaignBattleResult = CampaignBattleResult.GetResult(me.BattleState, true);
                Note.Invoke(me, new object[] { side });
                if (!me.EndedByRetreat || me.RetreatingSide != side) throw new InvalidOperationException("the game doesn't take the note");
                // the newest listener is asked first: before the game's own, which heals the leaders a little
                CampaignEvents.OnPlayerBattleEndEvent.AddNonSerializedListener(Results, HandOut);
                _noted = new Noted { Event = me, Side = side, Battle = battle, Rest = rest };
            }
            catch (Exception)
            {
                _noted = null;
                PlayerEncounter.CampaignBattleResult = before;
                Note.Invoke(me, new object[] { was });
                throw;
            }
        }

        /// <summary>Why the retreat can't be carried out in this battle; null when it can.</summary>
        private static string Fault(MapEvent me)
        {
            if (Note == null) return "this version of the game has no place for it";
            if (me == null || PlayerEncounter.Current == null || PlayerEncounter.Battle != me) return "the battle isn't one of mine on the map";
            if (me.IsFinalized) return "the battle is already over on the map";
            if (me.IsNavalMapEvent || me.IsSiegeAmbush || !(me.IsFieldBattle || me.IsRaid || me.IsSiegeOutside)) return "the battle isn't one in the open (" + me.EventType + ")";
            if (me.WinningSide != me.PlayerSide) return "the battle isn't won for me on the map";
            BattleSideEnum side = BattleSeat.SideOf(me, false);
            foreach (MapEventParty p in me.PartiesOnSide(side))
                if (p.Party.IsSettlement || (p.Party.MobileParty != null && (p.Party.MobileParty.IsGarrison || p.Party.MobileParty.IsMilitia))) return "men of a place fight on the side that retreats";
            // a battle I first let the game work out and then fought myself can bring such notes along
            if (me.PursuitRoundNumber != 0) return "the game still counts a pursuit";
            return me.RetreatingSide == BattleSideEnum.None || me.RetreatingSide == side ? null : "the game has noted that the other side retreats";
        }

        // ---------------------------------------------------------------- who is left

        private static List<Row> Read(MapEvent me, BattleSideEnum side)
        {
            var l = new List<Row>();
            foreach (MapEventParty p in me.PartiesOnSide(side)) l.Add(new Row { Party = p, Saved = Read(p) });
            return l;
        }

        private static List<SavedParty> Saved(List<Row> rows)
        {
            var l = new List<SavedParty>();
            foreach (Row r in rows) l.Add(r.Saved);
            return l;
        }

        private static SavedParty Read(MapEventParty p)
        {
            Hero lord = p.Party.LeaderHero;
            MobileParty mp = p.Party.MobileParty;
            var s = new SavedParty
            {
                Name = lord?.Name?.ToString() ?? p.Party.Name?.ToString(),
                HasLord = lord != null, LordDead = lord != null && Dead(lord), LordDown = lord != null && !Dead(lord) && lord.IsWounded,
                LedArmy = mp?.Army != null && mp.Army.LeaderParty == mp
            };
            TroopRoster men = p.Party.MemberRoster;
            for (int i = 0; i < men.Count; i++)
            {
                TroopRosterElement e = men.GetElementCopyAtIndex(i);
                if (e.Number <= 0) continue;
                if (e.Character.IsHero)
                {
                    // one who died stays in the party until the battle is over on the map. Another hero who is hurt stays as the lord does; he is counted nowhere
                    Hero h = e.Character.HeroObject;
                    if (h == null || Dead(h)) continue;
                    if (!h.IsWounded) s.Fit++;
                    if (h != lord) s.TakesOver = s.LordDead;
                    continue;
                }
                int down = Down(p, e);
                s.Fit += e.Number - e.WoundedNumber;
                s.Down += down;
                s.HurtBefore += e.WoundedNumber - down;
            }
            return s;
        }

        private static bool Dead(Hero h) => !h.IsAlive || h.DeathMark != KillCharacterAction.KillCharacterActionDetail.None;

        /// <summary>How many men of this kind were knocked down in this battle: the game keeps them apart from those who were hurt before.</summary>
        private static int Down(MapEventParty p, TroopRosterElement e) => Math.Max(0, Math.Min(e.WoundedNumber, p.WoundedInBattle.GetTroopCount(e.Character)));

        // ---------------------------------------------------------------- when the results are handed out

        /// <summary>One who won and may take prisoners: where they go, whose they are (null: mine, which wait for the screen of the loot), and his part of them.</summary>
        private sealed class Share { public TroopRoster To; public PartyBase By; public float Part; }

        /// <summary>Knocked-down men of one kind who leave their party, and to whom they go.</summary>
        private sealed class Move { public TroopRoster From; public CharacterObject Kind; public int Men; public readonly Dictionary<TroopRoster, int> To = new Dictionary<TroopRoster, int>(); }

        /// <summary>The game is about to hand out the results of a battle of mine.</summary>
        private static void HandOut(MapEvent me)
        {
            Noted n = _noted;
            _noted = null;
            try { CampaignEvents.OnPlayerBattleEndEvent.ClearListeners(Results); }
            catch (Exception e) { Diag.Swallowed("the battle agent: letting go of a listener", e); }
            if (n == null || !ReferenceEquals(n.Event, me)) return;
            List<Row> rows;
            try
            {
                string fault = Fault(me) ?? (me.RetreatingSide == n.Side && me.EndedByRetreat ? null : "the note of it is gone");
                if (fault != null) { Undo(me, fault, null); return; }
                rows = Read(me, n.Side);
                List<Share> shares = Shares(me);
                var moves = new List<Move>();
                var heroes = new List<KeyValuePair<PartyBase, Hero>>();
                foreach (Row r in rows) Plan(r, shares, moves, heroes);
                // changed from here on. Who has gone over is in his party no more: should an error come now, the game takes the others as after a battle that was lost, and nobody twice
                foreach (Move m in moves)
                {
                    m.From.AddToCounts(m.Kind, -m.Men, false, -m.Men);
                    foreach (KeyValuePair<TroopRoster, int> to in m.To) to.Key.AddToCounts(m.Kind, to.Value, false, to.Value);
                }
                foreach (KeyValuePair<PartyBase, Hero> h in heroes) Take(h.Key, h.Value, shares);
            }
            catch (Exception e) { Undo(me, "an error, " + e.Message, e); return; }
            try { Done(me, n, rows); }
            catch (Exception e) { Diag.Error("the battle agent: after a retreat on the map", e, true); }
        }

        /// <summary>Among whom the wounded are shared, by the game's own reckoning (what each did in the battle).</summary>
        private static List<Share> Shares(MapEvent me)
        {
            Campaign.Current.Models.BattleRewardModel.GetCaptureMemberChancesForWinnerParties(me, me.PartiesOnSide(me.WinningSide), out MBList<KeyValuePair<MapEventParty, float>> hurt, out _);
            var l = new List<Share>();
            foreach (KeyValuePair<MapEventParty, float> w in hurt)
            {
                MobileParty mp = w.Key.Party.MobileParty;
                TroopRoster to = w.Key.RosterToReceiveLootPrisoners;
                if (to != null) l.Add(new Share { To = to, Part = w.Value, By = !w.Key.IsNpcParty ? null : mp != null && (mp.IsMilitia || mp.IsGarrison) ? mp.HomeSettlement.Party : w.Key.Party });
            }
            return l;
        }

        private static Share Draw(List<Share> l)
        {
            float x = MBRandom.RandomFloat;
            foreach (Share s in l) if ((x -= s.Part) <= 0f) return s;
            return l.Count == 0 ? null : l[l.Count - 1];
        }

        private static void Plan(Row r, List<Share> shares, List<Move> moves, List<KeyValuePair<PartyBase, Hero>> heroes)
        {
            bool beaten = BattleSaved.Beaten(r.Saved);
            TroopRoster men = r.Party.Party.MemberRoster;
            for (int i = 0; i < men.Count; i++)
            {
                TroopRosterElement e = men.GetElementCopyAtIndex(i);
                if (e.Number <= 0) continue;
                if (e.Character.IsHero)
                {
                    if (beaten && e.Character.HeroObject != null) heroes.Add(new KeyValuePair<PartyBase, Hero>(r.Party.Party, e.Character.HeroObject));
                    continue;
                }
                int n = beaten ? e.WoundedNumber : Down(r.Party, e);
                if (n <= 0) continue;
                var m = new Move { From = men, Kind = e.Character, Men = n };
                moves.Add(m);
                if (!Campaign.Current.Models.BattleRewardModel.CanTroopBeTakenPrisoner(e.Character)) continue;   // as in the game: gone, but nobody's
                for (int k = 0; k < n; k++)
                {
                    Share s = Draw(shares);
                    if (s != null) m.To[s.To] = (m.To.TryGetValue(s.To, out int had) ? had : 0) + 1;
                }
            }
        }

        /// <summary>A lord whose party is beaten goes the game's way for the beaten (MapEvent.CaptureDefeatedPartyMembers): caught, or without a party. One who died is the game's to bury.</summary>
        private static void Take(PartyBase party, Hero h, List<Share> shares)
        {
            if (Dead(h)) return;
            if (h.Occupation != Occupation.Special)
            {
                if (party.IsMobile && party.LeaderHero == h) party.MobileParty.RemovePartyLeader();
                Share s = h.CanBecomePrisoner() ? Draw(shares) : null;
                if (s?.By != null) TakePrisonerAction.Apply(s.By, h);
                else if (s != null)
                {
                    s.To.AddToCounts(h.CharacterObject, 1);
                    party.MemberRoster.AddToCounts(h.CharacterObject, -1);
                }
            }
            if (party.MemberRoster.GetTroopCount(h.CharacterObject) > 0) MakeHeroFugitiveAction.Apply(h);
        }

        private static void Done(MapEvent me, Noted n, List<Row> rows)
        {
            var made = new Made { Battle = n.Battle, Hours = CampaignTime.Now.ToHours, Parties = Saved(rows) };
            foreach (Row r in rows) made.Ids.Add(r.Party.Party.MobileParty?.StringId);
            made.Told = BattleSaved.Told(made.Parties);
            Last = made;
            Log.Line("the battle agent: a retreat in the open was made: " + made.Told);
            var left = new List<MobileParty>();
            foreach (Row r in rows) if (r.Party.Party.MobileParty is MobileParty mp && BattleSaved.Stay(r.Saved) > 0) left.Add(mp);
            BannerlordAgents.Orders.RetreatMade(left, n.Rest);
            if (me.IsRaid) Watch(me, rows);
        }

        /// <summary>The note is taken back before the game has reckoned: it catches and dissolves as after any battle I win.</summary>
        private static void Undo(MapEvent me, string why, Exception e)
        {
            try { if (me.RetreatingSide != BattleSideEnum.None) Note.Invoke(me, new object[] { BattleSideEnum.None }); }
            catch (Exception x) { Diag.Error("the battle agent: taking back the note of a retreat", x, true); }
            Failed(why, e);
        }

        private static void Failed(string why, Exception e)
        {
            try
            {
                Log.Line("the battle agent: the retreat could not be carried out on the map: " + why + "; the battle ends as one that was lost");
                if (e != null) Diag.Error("the battle agent: a retreat on the map", e, true);
            }
            catch { }
        }

        // ---------------------------------------------------------------- a raid

        private sealed class Raided { public MapEvent Event; public Settlement Village; public readonly List<MobileParty> Parties = new List<MobileParty>(); }
        private static Raided _raid;

        /// <summary>
        /// At a village the game sends the leader of the raid back to it as the battle's very last step, as after a fight against the militia (RaidEventComponent.OnFinalize). An army that
        /// retreated from me there would turn round at once: it stands where it was set down instead, as after every other retreat.
        /// </summary>
        private static void Watch(MapEvent me, List<Row> rows)
        {
            _raid = new Raided { Event = me, Village = me.MapEventSettlement };
            foreach (Row r in rows) if (r.Party.Party.MobileParty != null) _raid.Parties.Add(r.Party.Party.MobileParty);
            CampaignEvents.TickEvent.ClearListeners(Raid);
            CampaignEvents.TickEvent.AddNonSerializedListener(Raid, AfterRaid);
        }

        private static void AfterRaid(float dt)
        {
            try
            {
                Raided r = _raid;
                if (r != null && !r.Event.IsFinalized) return;   // the screens of the loot are still open
                _raid = null;
                CampaignEvents.TickEvent.ClearListeners(Raid);
                if (r == null) return;
                foreach (MobileParty p in r.Parties)
                    if (p.IsActive && p.MapEvent == null && p.DefaultBehavior == AiBehavior.RaidSettlement && p.TargetSettlement == r.Village) p.SetMoveModeHold();
            }
            catch (Exception e) { Diag.Error("the battle agent: an army that retreated from a village", e, true); }
        }
    }
}
