using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BannerlordAgents;
using BannerlordAgents.Common;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    /// <summary>
    /// Dec 30, 2026: who counts as within reach of a place, beyond the plain cases: enemies out of sight who have joined or left armies since, those last seen where they don't count, our lords
    /// who aren't coming any more, and what a load brings back (orders.reach-who, .reach-seen, .reach-ours, .sightings-kept, reports.host).
    /// </summary>
    internal static partial class Program
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WithinReachChecks()
        {
            const double hour = 901000;
            PartyRow Man(string id, string side, float x, float y = 100, float strength = 800) => new PartyRow { Id = "p_" + id, Leader = "lord_" + id, Name = id, Faction = side, Kind = "lord", Men = 600, Strength = strength, Speed = 4, X = x, Y = y, Doing = "Hold", Spottable = true };
            ViewParty Seen(PartyRow r, double ago, string doing = "holding position") => new ViewParty
            {
                Id = r.Id, Lord = r.Leader, Name = r.Name, Faction = r.Faction, Relation = "enemy", Kind = "lord", Men = r.Men, Strength = r.Strength, X = r.X, Y = r.Y, SeenHours = hour - ago, Doing = doing, March = Pace.FromSpeed(4)
            };
            // a realm's picture with the enemies named here out of its sight
            Snapshot Picture(IEnumerable<PartyRow> all, params PartyRow[] unseen)
            {
                Snapshot s = ToolWorld(hour, all.ToArray());
                foreach (PartyRow r in unseen) s.WatchedSees.Remove(r.Id);
                return s;
            }
            World Of(Snapshot s, params ViewParty[] seen) => new World(s, "orcs", s.WatchedSees, seen.ToDictionary(v => v.Id));

            // eight seen one by one, who form an army nobody of ours sees
            PartyRow[] eight = Enumerable.Range(0, 8).Select(i => Man("wr" + i, "player_k", 172 + i, 112)).ToArray();
            World.Reach apart = Of(Picture(eight, eight), eight.Select(r => Seen(r, 2)).ToArray()).WithinADay("castle_men");
            ViewParty[] kept = eight.Select(r => Seen(r, 2)).ToArray();
            foreach (PartyRow r in eight) { r.ArmyLeader = "p_wr0"; r.Attached = r != eight[0]; }
            eight[0].ArmyParties = 8; eight[0].ArmyStrength = 6400;
            World.Reach joined = Of(Picture(eight, eight), kept).WithinADay("castle_men");
            Check(apart.Lords == 8 && joined.Lords == 8 && Math.Abs(apart.Strength - 6400) < 1 && Math.Abs(joined.Strength - 6400) < 1,
                  "eight enemies out of sight count the same once they have formed an army nobody of ours sees (" + apart.Lords + " with " + apart.Strength + ", then " + joined.Lords + " with " + joined.Strength + ")");
            // the army has been seen since: its lords count with it, not where they stood before
            ViewParty army = Seen(eight[0], 1); army.ArmyParties = 8; army.ArmyMen = 4800; army.Strength = 6400; army.With = eight.Skip(1).Select(r => r.Id).ToList();
            World.Reach once = Of(Picture(eight, eight), new[] { army }.Concat(kept.Skip(1)).ToArray()).WithinADay("castle_men");
            Check(once.Lords == 8 && Math.Abs(once.Strength - 6400) < 1 && once.Who.Count == 1, "an army seen since counts once, with its lords (" + once.Lords + " lords, strength " + once.Strength + ")");
            // it has broken up unseen, and one of its lords stands before us
            foreach (PartyRow r in eight) { r.ArmyLeader = null; r.Attached = false; }
            eight[0].ArmyParties = 0; eight[0].ArmyStrength = 0;
            World.Reach left = Of(Picture(eight, eight.Where(r => r != eight[3]).ToArray()), army).WithinADay("castle_men");
            Check(left.Lords == 8 && Math.Abs(left.Strength - 6400) < 1 && left.Who.Count == 2, "one who has left an army out of sight and stands in sight counts once (" + left.Lords + " lords, strength " + left.Strength + ")");

            // last seen where he doesn't count
            PartyRow far = Man("wr20", "player_k", 172, 112);
            int Count(string doing, string entrance = null, Action<Snapshot> more = null)
            {
                Snapshot s = Picture(new[] { far }, far); more?.Invoke(s);
                ViewParty v = Seen(far, 3, doing); v.Entrance = entrance;
                return Of(s, v).WithinADay("castle_men").Lords;
            }
            Check(Count("holding position") == 1 && Count("raiding Orc Village") == 1 && Count("besieging Orc Keep") == 0 && Count("fighting") == 0, "one out of sight who was last seen besieging or in a battle doesn't count, one who stood still or looted does");
            Check(Count("inside Orc Keep", "castle_two", s => s.SettlementById["castle_two"].BesiegedBy = "orcs") == 0 && Count("inside Fornost", "castle_men") == 1, "nor does one shut in by a siege; one inside the place itself counts while no camp of ours stands there");
            ViewParty edge = Seen(far, 24), late = Seen(far, 24.5);
            Check(Of(Picture(new[] { far }, far), edge).WithinADay("castle_men").Lords == 1 && Of(Picture(new[] { far }, far), late).WithinADay("castle_men").Lords == 0, "he counts until 24 hours after he was last seen");

            // in sight: a raider counts, a fighter elsewhere doesn't
            PartyRow raider = Man("wr21", "player_k", 160, 110); raider.InBattle = true; raider.Raiding = "village_men";
            PartyRow fighter = Man("wr22", "player_k", 160, 112); fighter.InBattle = true;
            Check(Of(Picture(new[] { raider })).WithinADay("castle_men").Lords == 1 && Of(Picture(new[] { fighter })).WithinADay("castle_men").Lords == 0, "in sight, one who loots a village counts, one in a battle elsewhere doesn't");
            PartyRow chased = Man("wr23", "orcs", 171), chaser = Man("wr24", "player_k", 174); chaser.Doing = "EngageParty"; chaser.TargetParty = chased.Id;
            PartyRow stands = Man("wr25", "player_k", 170);
            Check(Of(Picture(new[] { chased, chaser })).WithinADay("castle_men", 0).Lords == 1 && Of(Picture(new[] { stands })).WithinADay("castle_men", 0).Lords == 1 && Of(Picture(new[] { Man("wr26", "player_k", 174) })).WithinADay("castle_men", 0).Lords == 0,
                  "with 0 hours only those count who chase our lord there, are on their way or stand at the very place");

            // what a save keeps of it
            SightBook.Reset();
            World before = Of(Picture(eight, eight), new[] { army });
            SightBook.Note(before);
            JObject save = JObject.Parse(SightBook.KeepForSave().ToString());
            SightBook.Reset();
            int none = Of(Picture(eight, eight)).WithinADay("castle_men").Lords;
            SightBook.AtLoad(save);
            World.Reach back = Of(Picture(eight, eight)).WithinADay("castle_men");
            Check(none == 0 && back.Lords == 8 && Math.Abs(back.Strength - 6400) < 1 && back.Who[0].Eta < 24, "a load brings back who was last seen where (" + none + " without it, " + back.Lords + " lords with strength " + back.Strength + " with it)");
            ViewParty newer = Seen(eight[0], 0.5); newer.X = 60;
            Check(Of(Picture(eight, eight), newer).WithinADay("castle_orc").Who.Any(c => c.Id == "p_wr0" && c.SeenAgo < 1), "and what has been seen since goes before it");
            SightBook.Reset();

            // a host: the one with the most strength round him has too few with him
            PartyRow[] crowd = { Man("wh1", "player_k", 60, 60, 4000), Man("wh2", "player_k", 51, 60, 900), Man("wh3", "player_k", 43, 60, 400), Man("wh4", "player_k", 35, 60, 400), Man("wh5", "player_k", 35, 61, 400), Man("wh6", "player_k", 36, 60, 400) };
            List<Host> hosts = Of(Picture(crowd)).Hosts();
            Check(hosts.Count == 1 && hosts[0].Count == 5 && hosts[0].Lords.Contains("p_wh2") && !hosts[0].Lords.Contains("p_wh1"), "where the strongest has too few round him, the group beside him is a host all the same (" + string.Join("; ", hosts.Select(h => h.Count + " lords, " + h.Strength)) + ")");

            // my lieutenant's starting numbers behind an order of its own making
            var own = new AgentChannel.AgentOrder { Do = "my_muster", Tool = Library.Get("hold"), Then = new JObject { ["do"] = "besiege", ["at"] = "castle_men" } };
            OrderStarts.Give(own);
            Check(own.Starts.Count == 0 && (double?)own.Then["settings"]?["pull_back"] == OrderStarts.PullBack && (double?)own.Then["settings"]?["food_home"] == OrderStarts.FoodHome, "a siege that follows on an order of my lieutenant's own making starts with my numbers too (" + own.Then.ToString(Newtonsoft.Json.Formatting.None) + ")");
        }
    }
}
