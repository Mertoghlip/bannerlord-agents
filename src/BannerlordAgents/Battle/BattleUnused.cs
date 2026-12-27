using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// What is written into an order of my lieutenant's and changes nothing: a side for a march, a wedge for a storm whose steps choose their shape, a word nobody knows. It is named to me
    /// and to it, and the rest of the order is carried out (entry battle-lieutenant.nothing-dropped). No game types.
    /// </summary>
    internal static class BattleUnused
    {
        private static readonly HashSet<string> Parts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "formation", "do", "at", "along", "edge", "face", "width", "shape", "shoot", "ride", "target", "whom", "side", "thing", "alone", "order", "settings", "then", "why", "help"
        };

        /// <summary>What of the written order couldn't be read into it and hasn't been named yet. row: as it was written; o: what was read of it.</summary>
        internal static void Unread(JObject row, BattleOrder o, List<string> faults)
        {
            string who = o?.Formation;
            for (int link = 0; row != null && o != null; link++)
            {
                string at = who + (link == 0 ? "" : ", the order after it");
                foreach (JProperty p in row.Properties())
                {
                    if (p.Value.Type == JTokenType.Null) continue;
                    if (!Parts.Contains(p.Name)) { faults.Add(at + ": an order has no part called \"" + p.Name + "\""); continue; }
                    bool lost = false;
                    switch (p.Name.ToLowerInvariant())
                    {
                        case "at": lost = o.At == null; break;
                        case "side": lost = o.Side == null; break;
                        case "target": lost = o.Target == null; break;
                        case "whom": lost = o.Whom == null; break;
                        case "thing": lost = o.Thing == null; break;
                        case "along": if (o.Do != "shape") faults.Add(at + ": \"along\" means nothing for \"" + o.Do + "\" and is left out"); break;
                        case "edge": if (o.Do != "shape") faults.Add(at + ": \"edge\" means nothing for \"" + o.Do + "\" and is left out"); break;
                        case "settings": if (o.Do != "rules") faults.Add(at + ": \"settings\" mean nothing for \"" + o.Do + "\" and are left out"); break;
                    }
                    if (lost) faults.Add(at + ": its \"" + p.Name + "\" can't be read and is left out");
                }
                row = row.Properties().FirstOrDefault(p => BattleText.Same(p.Name, "then"))?.Value as JObject;
                o = o.Then;
            }
        }

        /// <summary>In words what an order holds that it has no use for, its next orders too; null when there is nothing of that. written: the written order of a name.</summary>
        internal static string Words(BattleOrder o, Func<string, BattleWritten> written)
        {
            var l = new List<string>();
            for (int link = 0; o != null; o = o.Then, link++)
            {
                BattleWritten w = BattleSiegeOrders.Instead(o) is BattleOrder steps ? BattleSiegeOrders.Ours(steps.Rules) : o.Do == "rules" ? written?.Invoke(o.Rules) : null;
                if (o.Do == "rules" && w == null) continue;   // refused for that, and told so
                bool plain = o.Do != "rules";
                var idle = new List<string>();
                void Look(string part, object value, bool used) { if (value != null && !used) idle.Add("\"" + part + "\" (" + value + ")"); }
                Look("at", o.At, plain ? o.Do == "go" || o.Do == "shoot from" : Asks(w, "at", "place", "from_place"));
                Look("target", o.Target, plain ? o.Do == "charge" || o.Do == "advance" || o.Do == "fall back" : Asks(w, "target"));
                Look("whom", o.Whom, plain ? o.Do == "follow" : Asks(w, "whom"));
                Look("side", o.Side, plain ? o.Do == "storm" || o.Do == "hold side" || o.Do == "take back" : Asks(w, "side"));
                Look("thing", o.Thing, o.Do == "strike" || o.Do == "work" || o.Do == "leave");
                if (o.Alone && o.Do != "work") idle.Add("\"alone\"");
                // the steps of a siege order set shape and width themselves (battle-my-sieges.step-shapes)
                if (w != null && BattleSiegeOrders.Ours(w.Name) != null)
                {
                    Look("shape", o.Shape, false);
                    if (o.Width.HasValue || o.Fit) idle.Add("\"width\" (" + (o.Fit ? "fit" : BattleText.N(o.Width.Value) + " m") + ")");
                }
                if (idle.Count > 0) l.Add(string.Join(", ", idle) + (idle.Count == 1 ? " means" : " mean") + " nothing for " + (link == 0 ? "\"" : "the next order, \"") + (plain ? o.Do : w.Name) + "\", and " + (idle.Count == 1 ? "is" : "are") + " left out");
            }
            return l.Count == 0 ? null : string.Join("; ", l);
        }

        /// <summary>It needs that part of the order, or one of its expressions asks for it by one of these names.</summary>
        private static bool Asks(BattleWritten w, string need, params string[] names) => w.Needs.Contains(need) || w.Mentions.Contains(need) || names.Any(w.Mentions.Contains);
    }
}
