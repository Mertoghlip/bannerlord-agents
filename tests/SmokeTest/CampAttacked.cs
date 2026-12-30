using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    /// <summary>
    /// Dec 30, 2026: a battle at a siege camp of ours. The game gives a battle outside the walls no place: the count of who could be at the siege fell to nobody the hour the relief of
    /// Nanduhirion struck, and no message said that a battle had begun there (orders.reach-who, besiege.camp-attacked).
    /// </summary>
    internal static partial class Program
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void CampAttackedChecks()
        {
            PartyRow Man(string id, string side, float x, bool camped) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = id, Faction = side, Kind = "lord", Men = 600, Strength = 800, Speed = 4, X = x, Y = 100, Doing = camped ? "BesiegeSettlement" : "Hold", Spottable = true,
                Besieging = camped ? "castle_men" : null, TargetSettlement = camped ? "castle_men" : null
            };
            Snapshot At(double hour, string fight, string place, bool turned = false, double began = double.NaN)
            {
                PartyRow[] ours = { Man("ca1", "orcs", 168, true), Man("ca2", "orcs", 168, true) }, relief = { Man("ca3", "player_k", 167, false), Man("ca4", "player_k", 167, false), Man("ca5", "player_k", 167, false) };
                bool with = fight == "outside" || fight == null;
                Snapshot s = ToolWorld(hour, ours.Concat(relief).ToArray());
                s.SettlementById["castle_men"].BesiegedBy = "orcs"; s.SettlementById["castle_men"].Besieger = "p_ca1";
                s.Sieges.Add(new SiegeRow { Settlement = "castle_men", Besieger = "p_ca1", BesiegerFaction = "orcs", StartHours = hour - 30, Prep = 1, AttackerMen = 1200, Attackers = 1600, DefenderMen = 800, Defenders = 900, CampBattle = fight });
                if (fight == null) return s;
                BattleSideRow Side(string faction, params PartyRow[] rows)
                {
                    var side = new BattleSideRow { Faction = faction, Leader = rows.Length > 0 ? rows[0].Id : "castle_men", Healthy = 600 * Math.Max(1, rows.Length), StartHealthy = 600 * Math.Max(1, rows.Length), Power = 1.5f };
                    foreach (PartyRow r in rows) { side.Parties.Add(r.Id); r.InBattle = true; }
                    return side;
                }
                BattleSideRow camp = Side("orcs", ours), them = Side("player_k", with ? relief : new PartyRow[0]);
                bool attacks = fight == "storm" || turned;
                s.Battles.Add(new BattleRow { Key = attacks ? "storm@1" : "relief@2", Kind = fight == "outside" ? "siege_outside" : fight == "sally" ? "sally" : "siege", Settlement = place, X = 168, Y = 100, StartHours = double.IsNaN(began) ? hour : began,
                                              Attackers = attacks ? camp : them, Defenders = attacks ? them : camp });
                return s;
            }
            string file = Path.Combine(Brain.Dir, "notices.jsonl");
            List<JObject> All() { Files.FlushAll(); return ReadIf(file).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(JObject.Parse).Where(o => (string)(o["news"] ?? o["News"]) == "camp_attacked").ToList(); }
            string Of(JObject o) => (string)(o["text"] ?? o["Text"]);
            int before = All().Count;
            List<string> Hour(Snapshot s) { int n = All().Count; CampAttacks.Hour(s, () => Runner.WorldFor(s)); return All().Skip(n).Select(Of).ToList(); }

            // the count, before the relief strikes and while it fights in a battle that has no place
            World.Reach quiet = Runner.WorldFor(At(900100, null, null)).WithinADay("castle_men"), fought = Runner.WorldFor(At(900101, "outside", null)).WithinADay("castle_men");
            Check(quiet.Lords == 3 && fought.Lords == 3 && Math.Abs(quiet.Strength - fought.Strength) < 1, "who could be at our siege: the relief counts the same before it strikes the camp and while it fights there in a battle without a place ("
                                                                                                          + quiet.Lords + " and " + fought.Lords + " lords, strength " + quiet.Strength + " and " + fought.Strength + ")");
            Snapshot elsewhere = At(900102, "outside", null);
            foreach (PartyRow r in elsewhere.Parties) if (r.Faction == "orcs") r.Besieging = null;
            elsewhere.Battles[0].X = 120; elsewhere.Sieges.Clear(); elsewhere.SettlementById["castle_men"].BesiegedBy = null;
            Check(Runner.WorldFor(elsewhere).WithinADay("castle_men").Lords == 0, "who fights elsewhere isn't counted, as before");

            CampAttacks.Reset();
            List<string> none = Hour(At(900110, null, null)), storm = Hour(At(900111, "storm", "castle_men")), struck = Hour(At(900112, "outside", null)), again = Hour(At(900113, "outside", null, began: 900112));
            Check(none.Count == 0 && storm.Count == 0, "no word of an attack on the camp in a quiet hour, nor of our own storm");
            Check(struck.Count == 1 && again.Count == 0 && struck[0].Contains("Fornost") && struck[0].Contains("ca3, ca4 and ca5 struck") && struck[0].Contains("Theirs 1,800 men") && struck[0].Contains("yours 1,200 men") && !struck[0].Contains("storm"),
                  "a relief strikes the camp: told once, who attacks and both sides' men (" + string.Join(" // ", struck.Concat(again)) + ")");
            CampAttacks.Reset();
            Hour(At(900120, null, null)); Hour(At(900121, "storm", "castle_men"));
            List<string> turned = Hour(At(900122, "outside", null, turned: true, began: 900121)), sally = Hour(At(900123, "sally", "castle_men"));
            Check(turned.Count == 1 && turned[0].Contains("a relief has turned the storm into a battle outside the walls") && turned[0].Contains("yours 1,200 men"), "a relief that turns our storm into a battle outside is told (" + string.Join(" // ", turned) + ")");
            Check(sally.Count == 1 && sally[0].Contains("the defenders of Fornost have come out"), "a sally is told (" + string.Join(" // ", sally) + ")");
            // a battle that was hours old at a load has been told of already
            CampAttacks.Reset();
            Snapshot old = At(900130, "outside", null); old.Battles[0].StartHours -= 5;
            Check(Hour(old).Count == 0, "a battle under way for hours when a save is loaded isn't told again");
            CampAttacks.Reset();
            Check(WakeRules.NewsLanes["camp_attacked"] == WakeRules.NewsLanes["pulled_back"], "word of an attack on our camp wakes a realm's agent at once, as word of an army that pulls back does");
        }
    }
}
