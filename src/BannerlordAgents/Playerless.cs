using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents
{
    /// <summary>
    /// The switch for the runs an agent plays without you (0.11.2, Oct 23: the switch should be done by a written command,
    /// including giving them gold and food, with a good wanderer found to switch into and the command prepared;
    /// before: switch the player character to a wanderer in a random town, give that character a lot of money and food so it
    /// doesn't die, and simply let the game run). agents.run playerless shows the wanderer it would take and what it would do;
    /// agents.run playerless go [name] does it, the game paused:
    /// - the wanderer: a free one (no clan, nobody's companion, no party, not a prisoner, not a child) in a town that is not your
    ///   kingdom's nor a rival's, at peace with your kingdom and not besieged: of those, the town farthest from every castle, town
    ///   and lord of anyone at war with your kingdom or with the town's owner;
    /// - every lord of your kingdom holding a Party AI Controls order is released, as "Act as you see fit" does (PacLink.Release),
    ///   so your kingdom's agent may command him;
    /// - the wanderer joins your clan as a companion, as hiring one does: the switch mod switches only within your clan, and the
    ///   game cannot make a party for a hero of no clan (LordPartyComponent reads his clan's party template);
    /// - you become him through the switch mod's own switch (PlayerSelectionSwitch.SwitchActions.SwitchPlayer, by name);
    /// - your old character's party, which that switch holds where it stands (the game's AI off, a Party AI Controls order to stay),
    ///   is let go to the game's AI, so your kingdom's agent can command it too;
    /// - Party AI Controls' auto-recruit is switched off for every lord it has settings for, and in its defaults (0.12.1: it held
    ///   Aragorn on a refill from day 14 to the end of run 20261025-1524-C2, where the agent could not command him);
    /// - the wanderer gets gold and grain, and goes into the town; you then choose to wait there and set the clock running.
    /// Nothing guards against pop-ups for now (if something does end up blocking a run, the response comes after). Game's thread.
    /// </summary>
    internal static class Playerless
    {
        public const int Gold = 100000, Grain = 100;

        private sealed class Pick
        {
            public Hero Hero;
            public Settlement Town;
            public float Quiet;
            public string Nearest;
        }

        public const string Usage = "Usage: agents.run playerless [go] [wanderer's name]: without go it shows whom it would take and what it would do";

        public static string Command(List<string> args)
        {
            if (Campaign.Current == null || !Bridge.Running) return "Load a campaign first.";
            List<string> rest = args.Skip(1).ToList();
            if (rest.Count > 0 && string.Equals(rest[0], "undo", StringComparison.OrdinalIgnoreCase)) return Undo(rest.Skip(1).ToList());
            bool go = rest.Count > 0 && string.Equals(rest[0], "go", StringComparison.OrdinalIgnoreCase);
            if (go) rest.RemoveAt(0);
            string name = string.Join(" ", rest).Trim();
            Kingdom mine = Clan.PlayerClan?.Kingdom;
            if (mine == null) return "Your clan is in no kingdom, so there is no kingdom for an agent to rule.";
            if (mine.Leader != Hero.MainHero) return "You do not rule " + Names.Faction(mine) + " now (" + Names.Hero(mine.Leader) + " does): the switch is done already, or the save is not the run's.";
            MethodInfo switchPlayer = HarmonyLib.AccessTools.Method("PlayerSelectionSwitch.SwitchActions:SwitchPlayer");
            if (switchPlayer == null) return "The character-switch mod (PlayerSelectionSwitch) is not loaded, so there is no switch to use.";

            List<Pick> picks = Candidates(mine);
            if (picks.Count == 0) return "No free wanderer is in a quiet town at peace with " + Names.Faction(mine) + " right now.";
            Pick pick = picks[0];
            if (name.Length > 0)
            {
                string q = Text.Plain(name);
                pick = picks.FirstOrDefault(p => Text.Plain(Names.Hero(p.Hero)) == q || string.Equals(p.Hero.StringId, name, StringComparison.OrdinalIgnoreCase))
                       ?? picks.FirstOrDefault(p => Text.Plain(Names.Hero(p.Hero)).Contains(q));
                if (pick == null) return "No free wanderer in a quiet town matches '" + name + "'. The quietest: " + Listing(picks.Take(5));
            }
            List<Hero> held = Held(mine);
            if (!go)
                return "The switch for a run without you would take " + Describe(pick) + ".\n"
                       + "Next quietest: " + Listing(picks.Skip(1).Take(4)) + ".\n"
                       + "It would: release " + (held.Count == 0 ? "no lord (none holds a Party AI Controls order)" : held.Count + " lords' Party AI Controls orders (" + string.Join(", ", held.Take(8).Select(Names.Hero)) + (held.Count > 8 ? ", ..." : "") + ")")
                       + "; take " + Names.Hero(pick.Hero) + " into your clan as a companion and make you him (the switch mod's own switch); let "
                       + Names.Hero(Hero.MainHero) + "'s party go to the game's AI for your kingdom's agent to command; switch off Party AI Controls' auto-recruit for every lord; give "
                       + Text.N(Gold) + " denars and " + Grain + " grain; and take him into " + Names.Settlement(pick.Town) + ".\n"
                       + "Type agents.run playerless go" + (name.Length > 0 ? " " + name : "") + " to do it, with the game paused.";

            if (Mission.Current != null) return "Leave the battle or scene first.";
            Campaign.Current.TimeControlMode = CampaignTimeControlMode.Stop;
            Hero old = Hero.MainHero;
            MobileParty oldParty = MobileParty.MainParty;
            var done = new List<string>();

            // 1. the lords holding your Party AI Controls orders, released for the agent
            var released = new List<string>();
            foreach (Hero h in held)
                if (PacLink.Release(h)) released.Add(Names.Hero(h));
            if (released.Count > 0) done.Add("released " + released.Count + " lords from their Party AI Controls orders (" + string.Join(", ", released) + ")");

            // 2. the wanderer joins your clan, as hiring a companion does; 3. the switch mod's own switch
            Hero w = pick.Hero;
            try
            {
                AddCompanionAction.Apply(Clan.PlayerClan, w);
                switchPlayer.Invoke(null, new object[] { w });
            }
            catch (Exception e)
            {
                Exception inner = e is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : e;
                Diag.Error("the playerless switch", inner);
                return "The switch failed (" + inner.Message + "). " + string.Join("; ", done) + (done.Count > 0 ? "." : "");
            }
            if (Hero.MainHero != w) return "The switch mod did not make you " + Names.Hero(w) + " (you are " + Names.Hero(Hero.MainHero) + ").";
            done.Add("you are " + Names.Hero(w) + ", a companion of your clan now");

            // 4. your old character's party, held by the switch mod where it stands, goes to the game's AI
            if (PacLink.Release(old) || (oldParty != null && oldParty.IsActive))
            {
                if (oldParty != null && oldParty.IsActive) oldParty.Ai.SetDoNotMakeNewDecisions(false);
                done.Add(Names.Hero(old) + "'s party is led by the game's AI now, for your kingdom's agent to command");
                // 0.25.0 (item 41, run 20261125-2341-C2: Aragorn carried loot of about 83,963,978 at the run's first hour, 21,604 a day later): the old party keeps the
                // player's own stash, which the game's AI sells at its first town; said in the run's setup, so day 0's loot is read with it
                int stash = oldParty != null && oldParty.IsActive ? Purse.LootValue(oldParty, out int pieces) : 0;
                if (stash > 0) done.Add(Names.Hero(old) + "'s party keeps your own stash, loot worth about " + Text.N(stash) + ", which the game's AI sells at its first town: day 0's loot counts it");
            }

            // 4b. Party AI Controls' own refill off for every lord, so only the agent sends them to recruit (0.12.1)
            int refillOff = PacLink.AutoRecruitOff(out bool defaultsOff);
            if (refillOff > 0 || defaultsOff)
                done.Add("switched off Party AI Controls' auto-recruit for " + refillOff + (refillOff == 1 ? " lord" : " lords") + (defaultsOff ? " and for new parties" : ""));

            // 5. gold and food; 6. into the town
            GiveGoldAction.ApplyBetweenCharacters(null, w, Gold, true);
            MobileParty.MainParty.ItemRoster.AddToCounts(DefaultItems.Grain, Grain);
            done.Add("gave him " + Text.N(Gold) + " denars and " + Grain + " grain");
            string where;
            try
            {
                if (MobileParty.MainParty.CurrentSettlement == null && PlayerEncounter.Current == null) EncounterManager.StartSettlementEncounter(MobileParty.MainParty, pick.Town);
                where = MobileParty.MainParty.CurrentSettlement == pick.Town ? "he is in " + Names.Settlement(pick.Town) : "he stands at " + Names.Settlement(pick.Town) + "'s gate (click the town to go in)";
            }
            catch (Exception e)
            {
                Diag.Swallowed("taking the wanderer into the town", e);
                where = "he stands at " + Names.Settlement(pick.Town) + "'s gate (click the town to go in)";
            }
            done.Add(where);

            string text = string.Join("; ", done) + ".";
            Run.SetUp("playerless switch: " + text);
            Log.Line("playerless: " + text);
            Diag.Event("run", "playerless switch", new { wanderer = w.StringId, town = pick.Town.StringId, quiet = Math.Round(pick.Quiet, 1), nearest = pick.Nearest, old = old.StringId, released, gold = Gold, grain = Grain });
            return text.Substring(0, 1).ToUpperInvariant() + text.Substring(1)
                   + "\nNow: in the town menu choose to wait there, type agents.run check (it should say C1 or C2 with your kingdom commanded by its agent, or C0 with it left to the game's AI), then set the clock running.";
        }

        public const string UndoUsage = "Usage: agents.run playerless undo [go] [auto=<lord id>,<lord id>] [defaults=clan|kingdom|both|none]: without go it shows what it would do";

        /// <summary>
        /// The switch undone (Dec 7: the save my games with a player start from had been saved over, and the playerless start save is
        /// the one left at the test's start): you become your kingdom's ruler again through the switch mod's own switch, his own party
        /// yours again; the stand-in gives back the gold the switch gave him, the party the switch made for him goes (its men were
        /// made with it), and he leaves your clan, a free wanderer in his town again; Party AI Controls' auto-recruit is switched
        /// back on for the lords named (auto=) and in the defaults named, as a save from before the switch has them (agents.run
        /// autorecruit there). Party AI Controls orders the switch released are not put back (the test start's switch released
        /// none). Game's thread, the clock stopped.
        /// </summary>
        public static string Undo(List<string> rest)
        {
            if (Campaign.Current == null || !Bridge.Running) return "Load a campaign first.";
            bool go = rest.Count > 0 && string.Equals(rest[0], "go", StringComparison.OrdinalIgnoreCase);
            if (go) rest = rest.Skip(1).ToList();
            var auto = new List<string>();
            bool clanDefaults = false, kingdomDefaults = false;
            foreach (string a in rest)
            {
                int eq = a.IndexOf('=');
                string key = (eq < 0 ? a : a.Substring(0, eq)).ToLowerInvariant(), value = eq < 0 ? "" : a.Substring(eq + 1).Trim();
                if (key == "auto") auto.AddRange(value.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0));
                else if (key == "defaults")
                {
                    string d = value.ToLowerInvariant();
                    if (d == "clan") clanDefaults = true;
                    else if (d == "kingdom") kingdomDefaults = true;
                    else if (d == "both") clanDefaults = kingdomDefaults = true;
                    else if (d != "none") return "defaults= takes clan, kingdom, both or none.\n" + UndoUsage;
                }
                else return "I do not know '" + a + "'.\n" + UndoUsage;
            }
            Kingdom mine = Clan.PlayerClan?.Kingdom;
            if (mine == null) return "Your clan is in no kingdom.";
            Hero ruler = mine.Leader, w = Hero.MainHero;
            if (ruler == null || ruler == w) return "You rule " + Names.Faction(mine) + " already: there is no switch to undo.";
            if (ruler.Clan != Clan.PlayerClan) return Names.Hero(ruler) + " rules " + Names.Faction(mine) + " but is not of your clan: this is not the playerless switch.";
            if (!ruler.IsAlive || ruler.IsPrisoner || ruler.PartyBelongedTo == null || ruler.PartyBelongedTo.LeaderHero != ruler)
                return Names.Hero(ruler) + " leads no party of his own now (or is a prisoner): the switch back would make him a new one, so I leave it.";
            if (w.CompanionOf != Clan.PlayerClan || !w.IsWanderer) return "You are " + Names.Hero(w) + ", not a wanderer taken into your clan: this is not the playerless switch's stand-in.";
            MethodInfo switchPlayer = HarmonyLib.AccessTools.Method("PlayerSelectionSwitch.SwitchActions:SwitchPlayer");
            if (switchPlayer == null) return "The character-switch mod (PlayerSelectionSwitch) is not loaded, so there is no switch to use.";

            MobileParty wParty = MobileParty.MainParty;
            Settlement town = w.CurrentSettlement ?? wParty?.CurrentSettlement;
            int gold = Math.Min(Math.Max(w.Gold, 0), Gold);
            bool recruit = auto.Count > 0 || clanDefaults || kingdomDefaults;
            string defaultsWords = clanDefaults && kingdomDefaults ? "both defaults" : clanDefaults ? "the clan's defaults" : "the kingdom's defaults";
            string plan = "make you " + Names.Hero(ruler) + " again (the switch mod's own switch); take back " + Text.N(gold) + " of " + Names.Hero(w) + "'s " + Text.N(w.Gold) + " denars; "
                          + (wParty != null && wParty.LeaderHero == w ? "let his party go (" + Text.N(wParty.MemberRoster.TotalManCount) + " men, made with it by the switch); " : "")
                          + "take him out of your clan, a free wanderer in " + (town != null ? Names.Settlement(town) : "a town the game picks") + " again; "
                          + (recruit ? "switch Party AI Controls' auto-recruit back on for " + (auto.Count > 0 ? string.Join(", ", auto) : "no lord") + (clanDefaults || kingdomDefaults ? " and in " + defaultsWords : "")
                                     : "leave Party AI Controls' auto-recruit as it is (auto= and defaults= name what a save from before the switch has on: agents.run autorecruit there)");
            if (!go) return "The undo would " + plan + ".\nType agents.run playerless undo go" + (rest.Count > 0 ? " " + string.Join(" ", rest) : "") + " to do it, with the game paused.";
            if (Mission.Current != null) return "Leave the battle or scene first.";
            Campaign.Current.TimeControlMode = CampaignTimeControlMode.Stop;
            var done = new List<string>();

            // 1. the switch's gold back
            if (gold > 0)
            {
                GiveGoldAction.ApplyBetweenCharacters(w, null, gold, true);
                done.Add("took back " + Text.N(gold) + " denars from " + Names.Hero(w));
            }

            // 2. the switch mod's own switch, back to the ruler and his own party
            try { switchPlayer.Invoke(null, new object[] { ruler }); }
            catch (Exception e)
            {
                Exception inner = e is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : e;
                Diag.Error("undoing the playerless switch", inner);
                return "The switch back failed (" + inner.Message + "). " + string.Join("; ", done) + (done.Count > 0 ? "." : "");
            }
            if (Hero.MainHero != ruler) return "The switch mod did not make you " + Names.Hero(ruler) + " (you are " + Names.Hero(Hero.MainHero) + "). " + string.Join("; ", done) + (done.Count > 0 ? "." : "");
            done.Add("you are " + Names.Hero(ruler) + " again, leading his own party");
            // the switch mod counts a party it was not playing as borrowed, and hands it to its own orders when you switch away; this is
            // his own party, as before the switch
            try
            {
                Type continuity = HarmonyLib.AccessTools.TypeByName("PlayerSelectionSwitch.SwitchContinuity");
                if (continuity?.GetField("Borrowed", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) is HashSet<string> borrowed) borrowed.Remove(ruler.StringId);
            }
            catch (Exception e) { Diag.Swallowed("the switch mod's list of borrowed parties", e); }

            // 3. the stand-in's party goes (made by the switch, its men with it); he leaves the clan, a free wanderer in his town again
            PacLink.Release(w);
            int men = 0;
            if (wParty != null && wParty.IsActive && wParty.LeaderHero == w)
            {
                foreach (TroopRosterElement e in wParty.MemberRoster.GetTroopRoster().ToList())
                {
                    if (e.Character == null || e.Character == w.CharacterObject || e.Character.IsHero) continue;
                    wParty.MemberRoster.AddToCounts(e.Character, -e.Number, false, -e.WoundedNumber);
                    men += e.Number;
                }
                wParty.PrisonRoster.Clear();
                wParty.ItemRoster.Clear();
            }
            RemoveCompanionAction.ApplyByFire(Clan.PlayerClan, w);
            PacLink.Forget(w);
            if (town != null) TeleportHeroAction.ApplyImmediateTeleportToSettlement(w, town);
            if (!w.IsActive) w.ChangeState(Hero.CharacterStates.Active);
            done.Add((wParty != null && !wParty.IsActive ? "his party is gone (" + Text.N(men) + " men)" : "his party " + (wParty == null ? "was none" : "is still there")) + "; "
                     + Names.Hero(w) + " has left your clan and is " + (w.CurrentSettlement != null ? "in " + Names.Settlement(w.CurrentSettlement) : "nowhere yet (the game places him)")
                     + (w.CompanionOf == null && w.Clan == null ? ", a free wanderer" : ", but still tied to a clan"));

            // 4. Party AI Controls' auto-recruit, as it was before the switch
            if (recruit) done.AddRange(PacLink.AutoRecruitOn(auto, clanDefaults, kingdomDefaults));

            string text = string.Join("; ", done) + ".";
            Run.SetUp("playerless switch undone: " + text);
            Log.Line("playerless undone: " + text);
            Diag.Event("run", "playerless undone", new { ruler = ruler.StringId, stand_in = w.StringId, town = town?.StringId, gold, men, auto, clan_defaults = clanDefaults, kingdom_defaults = kingdomDefaults });
            return text.Substring(0, 1).ToUpperInvariant() + text.Substring(1) + "\nNow save the game under the name you want.";
        }

        /// <summary>Free wanderers in towns at peace with your kingdom and outside the run's realms, the quietest first.</summary>
        private static List<Pick> Candidates(Kingdom mine)
        {
            var quiet = new Quiet(mine);
            var picks = new List<Pick>();
            foreach (Hero h in Hero.AllAliveHeroes)
            {
                if (h == null || !h.IsWanderer || h.Clan != null || h.CompanionOf != null || h.PartyBelongedTo != null || h.IsPrisoner || h.IsChild || h.IsDisabled) continue;
                Settlement town = h.CurrentSettlement;
                if (!quiet.Allowed(town)) continue;
                float best = quiet.Distance(town, out string nearest);
                picks.Add(new Pick { Hero = h, Town = town, Quiet = best, Nearest = nearest });
            }
            return picks.OrderByDescending(p => p.Quiet).ThenBy(p => Names.Hero(p.Hero)).ToList();
        }

        /// <summary>
        /// Towns a stand-in may wait in, the quietest first (the autopilot, 0.23.0: where he goes when his own town is besieged or his kingdom goes to war with
        /// its owner). The same rule as the wanderer's town: not your kingdom's nor a rival's, at peace with your kingdom, not besieged; quiet = far from every
        /// castle, town and lord of anyone at war with your kingdom or with the town's owner.
        /// </summary>
        public static List<Settlement> QuietTowns(Kingdom mine)
        {
            var quiet = new Quiet(mine);
            return Settlement.All.Where(quiet.Allowed).Select(s => new { s, d = quiet.Distance(s, out _) }).OrderByDescending(x => x.d).ThenBy(x => x.s.StringId, StringComparer.Ordinal).Select(x => x.s).ToList();
        }

        private sealed class Quiet
        {
            private readonly Kingdom _mine;
            private readonly HashSet<string> _runRealms = new HashSet<string>(StringComparer.Ordinal);
            private readonly List<Settlement> _forts;
            private readonly List<MobileParty> _lords;

            public Quiet(Kingdom mine)
            {
                _mine = mine;
                _runRealms.Add(mine.StringId);
                foreach (string r in Run.Current?.Rivals ?? Settings.RunRivals.ToList()) _runRealms.Add(r);
                _forts = Settlement.All.Where(s => s != null && s.IsFortification && s.MapFaction != null).ToList();
                _lords = MobileParty.AllLordParties.Where(p => p != null && p.IsActive && p.MapFaction != null).ToList();
            }

            public bool Allowed(Settlement town)
            {
                if (town == null || !town.IsTown || town.IsUnderSiege) return false;
                IFaction owner = town.MapFaction;
                return owner != null && !_runRealms.Contains(owner.StringId) && !FactionManager.IsAtWarAgainstFaction(owner, _mine);
            }

            public float Distance(Settlement town, out string nearest)
            {
                IFaction owner = town.MapFaction;
                bool Hostile(IFaction f) => f != owner && f != null && (FactionManager.IsAtWarAgainstFaction(f, owner) || FactionManager.IsAtWarAgainstFaction(f, _mine));
                float best = float.MaxValue;
                nearest = null;
                var at = town.Position.ToVec2();
                foreach (Settlement s in _forts)
                {
                    if (!Hostile(s.MapFaction)) continue;
                    float d = s.Position.ToVec2().Distance(at);
                    if (d < best) { best = d; nearest = Names.Settlement(s) + " (" + Names.Faction(s.MapFaction) + ")"; }
                }
                foreach (MobileParty p in _lords)
                {
                    if (!Hostile(p.MapFaction)) continue;
                    float d = p.Position.ToVec2().Distance(at);
                    if (d < best) { best = d; nearest = Names.Party(p) + " (" + Names.Faction(p.MapFaction) + ")"; }
                }
                return best;
            }
        }

        /// <summary>Your kingdom's lords with a Party AI Controls order (or queue), your own character among them.</summary>
        private static List<Hero> Held(Kingdom mine)
            => MobileParty.AllLordParties.Where(p => p != null && p.IsActive && p.LeaderHero != null && p.MapFaction == mine && PacLink.HasOrders(p.LeaderHero))
                                         .Select(p => p.LeaderHero).Distinct().ToList();

        private static string Describe(Pick p)
            => Names.Hero(p.Hero) + " [" + p.Hero.StringId + "], in " + Names.Settlement(p.Town) + " (" + Names.Faction(p.Town.MapFaction) + "), "
               + (p.Nearest == null ? "with no war anywhere near" : Math.Round(p.Quiet).ToString("0", Text.Inv) + " from the nearest war, " + p.Nearest);

        private static string Listing(IEnumerable<Pick> picks)
        {
            List<string> l = picks.Select(p => Names.Hero(p.Hero) + " in " + Names.Settlement(p.Town) + " (" + (p.Nearest == null ? "no war near" : Math.Round(p.Quiet).ToString("0", Text.Inv) + " from a war") + ")").ToList();
            return l.Count > 0 ? string.Join("; ", l) : "none";
        }
    }
}
