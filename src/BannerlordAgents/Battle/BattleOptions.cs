using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace BannerlordAgents.Battle
{
    /// <summary>The kinds of battle I can be in, as far as the agent cares.</summary>
    internal enum BattleKind { Field, Storm, Ambush, Hideout, Sea, LordsHall }

    /// <summary>
    /// The battle agent's settings: battle.txt in the battle folder (%LOCALAPPDATA%\BannerlordAgents\battle), one "key = value" a line, written with its defaults the first time and
    /// read again as each battle opens. Every part has a switch of its own, and the first one switches off everything.
    /// </summary>
    internal sealed class BattleOptions
    {
        public bool Agent, Wait = true, Place = true, Orders = true, Form = true, Sieges, Engines = true, WaitUnplaced, AnyEnemy, Trial;
        public double WaitSeconds = 180, LeastGap = 20, QuietMost = 120, Silence = 60, LostShare = 0.5, LookEvery = 0.5, RoomFresh = 15;
        public string Room = "";
        internal string Problem;

        internal static string Folder => Paths.Ensure(Path.Combine(Paths.Root, "battle"));
        internal static string File => Path.Combine(Folder, "battle.txt");

        private static readonly string[][] Said =
        {
            new[] { "battle_agent", "the agent that commands the enemy in battles I fight. off: nothing of all this runs" },
            new[] { "battle_wait", "the loading waits for the agent's plan" },
            new[] { "battle_wait_seconds", "how long at most, by the clock on the wall (10 to 300). Space ends the wait" },
            new[] { "battle_place", "the agent places the enemy's men" },
            new[] { "battle_orders", "the agent gives orders in the fight. off: it only places, and the game's AI fights" },
            new[] { "battle_form", "the agent splits and merges formations" },
            new[] { "battle_sieges", "it commands in sieges too. Not tried yet: first the field" },
            new[] { "battle_engines", "it aims catapults and ballistas in sieges" },
            new[] { "battle_wait_unplaced", "the loading waits also in battles in which I place no men. The least tried part" },
            new[] { "battle_any_enemy", "it commands any enemy army, also one without an agent of its own on the map" },
            new[] { "battle_trial", "no agent: a fixed list of orders by the clock, to see whether each is carried out; with battle_sieges on, in sieges too" },
            new[] { "battle_least_gap", "seconds between two wakes at least" },
            new[] { "battle_quiet_most", "seconds in a fight without a wake at most" },
            new[] { "battle_silence", "seconds a wake may stay unanswered before the game's AI takes the army back" },
            new[] { "battle_lost_share", "the share of its men a formation has lost when the agent is woken for it" },
            new[] { "battle_room_fresh", "seconds without a sign of life after which the battle room counts as gone" },
            new[] { "battle_room", "the battle room's program (BattleRoom.exe). Empty: the one that comes with this module" }
        };

        private string Get(string k)
        {
            switch (k)
            {
                case "battle_agent": return On(Agent);
                case "battle_wait": return On(Wait);
                case "battle_wait_seconds": return N(WaitSeconds);
                case "battle_place": return On(Place);
                case "battle_orders": return On(Orders);
                case "battle_form": return On(Form);
                case "battle_sieges": return On(Sieges);
                case "battle_engines": return On(Engines);
                case "battle_wait_unplaced": return On(WaitUnplaced);
                case "battle_any_enemy": return On(AnyEnemy);
                case "battle_trial": return On(Trial);
                case "battle_least_gap": return N(LeastGap);
                case "battle_quiet_most": return N(QuietMost);
                case "battle_silence": return N(Silence);
                case "battle_lost_share": return N(LostShare);
                case "battle_room_fresh": return N(RoomFresh);
                case "battle_room": return Room;
                default: return null;
            }
        }

        private bool Set(string k, string v)
        {
            switch (k)
            {
                case "battle_agent": return Yes(v, ref Agent);
                case "battle_wait": return Yes(v, ref Wait);
                case "battle_wait_seconds": return Num(v, 10, 300, ref WaitSeconds);
                case "battle_place": return Yes(v, ref Place);
                case "battle_orders": return Yes(v, ref Orders);
                case "battle_form": return Yes(v, ref Form);
                case "battle_sieges": return Yes(v, ref Sieges);
                case "battle_engines": return Yes(v, ref Engines);
                case "battle_wait_unplaced": return Yes(v, ref WaitUnplaced);
                case "battle_any_enemy": return Yes(v, ref AnyEnemy);
                case "battle_trial": return Yes(v, ref Trial);
                case "battle_least_gap": return Num(v, 5, 120, ref LeastGap);
                case "battle_quiet_most": return Num(v, 30, 600, ref QuietMost);
                case "battle_silence": return Num(v, 20, 300, ref Silence);
                case "battle_lost_share": return Num(v, 0.1, 0.9, ref LostShare);
                case "battle_room_fresh": return Num(v, 5, 60, ref RoomFresh);
                case "battle_room": Room = v; return true;
                default: return false;
            }
        }

        /// <summary>Why the agent, and the trial too, stays out of a battle of this kind; null when it may join. An ambush is mine out of a besieged place against its besiegers.</summary>
        internal string StaysOut(BattleKind kind)
        {
            if (!Agent) return "it is switched off";
            switch (kind)
            {
                case BattleKind.Field: return null;
                case BattleKind.Storm: return Sieges ? null : "it is a siege (battle_sieges = off)";
                case BattleKind.Ambush: return "an ambush from inside a besieged place isn't built yet";
                case BattleKind.Hideout: return "it is a bandits' hideout";
                case BattleKind.Sea: return "it is fought at sea";
                default: return "the fight in the lords' hall is the game's own";
            }
        }

        private static string On(bool b) => b ? "on" : "off";
        private static string N(double d) => d.ToString(CultureInfo.InvariantCulture);
        private static bool Yes(string v, ref bool to)
        {
            v = v.ToLowerInvariant();
            if (v == "on" || v == "yes" || v == "true" || v == "1") { to = true; return true; }
            if (v == "off" || v == "no" || v == "false" || v == "0") { to = false; return true; }
            return false;
        }
        private static bool Num(string v, double min, double max, ref double to)
        {
            if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) || double.IsNaN(d) || double.IsInfinity(d)) return false;
            to = Math.Max(min, Math.Min(max, d));
            return true;
        }

        /// <summary>The lines of a settings file; what isn't understood is named in Problem and leaves its default.</summary>
        internal static BattleOptions Read(IEnumerable<string> lines)
        {
            var o = new BattleOptions();
            var odd = new List<string>();
            foreach (string raw in lines ?? new string[0])
            {
                // some editors leave a mark at a file's beginning
                string l = (raw ?? "").Trim().TrimStart('\uFEFF').Trim();
                if (l.Length == 0 || l[0] == '#') continue;
                int i = l.IndexOf('=');
                if (i < 1 || !o.Set(l.Substring(0, i).Trim().ToLowerInvariant(), l.Substring(i + 1).Trim())) odd.Add(l);
            }
            if (odd.Count > 0) o.Problem = "lines not understood in battle.txt: " + string.Join(" | ", odd);
            return o;
        }

        internal string Written()
        {
            var sb = new StringBuilder("# The battle agent (docs/BATTLE-AGENT.md). One \"key = value\" a line; read as each battle opens.\r\n");
            foreach (string[] s in Said) sb.Append("# ").Append(s[1]).Append("\r\n").Append(s[0]).Append(" = ").Append(Get(s[0])).Append("\r\n");
            return sb.ToString();
        }

        /// <summary>Never throws: without a readable file everything is off.</summary>
        internal static BattleOptions Load()
        {
            try
            {
                if (!System.IO.File.Exists(File)) System.IO.File.WriteAllText(File, new BattleOptions().Written(), new UTF8Encoding(false));
                return Read(System.IO.File.ReadAllLines(File));
            }
            catch (Exception e) { return new BattleOptions { Problem = "battle.txt could not be read: " + e.Message }; }
        }
    }
}
