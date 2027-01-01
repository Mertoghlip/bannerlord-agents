using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace BannerlordAgents.Battle
{
    /// <summary>The kinds of battle I can be in, as far as the agent cares.</summary>
    internal enum BattleKind { Field, Storm, Ambush, Hideout, Sea, LordsHall }

    /// <summary>How much of my lieutenant's part runs in a battle; each step holds what stands before it (contract battle-lieutenant).</summary>
    internal enum MyLevel { Off, Marks, Talk, Orders }

    /// <summary>
    /// The battle agent's settings: battle.txt in the battle folder (%LOCALAPPDATA%\BannerlordAgents\battle), one "key = value" a line, written with its defaults the first time and
    /// read again as each battle opens. Every part has a switch of its own, and the first one switches off everything.
    /// </summary>
    internal sealed class BattleOptions
    {
        public bool Agent, Wait = true, Place = true, Orders = true, Form = true, Sieges, Engines = true, WaitUnplaced = true, AnyEnemy, Trial;
        public double WaitSeconds = 180, LeastGap = 20, QuietMost = 120, Silence = 60, WaitLeast = 200, LostShare = 0.25, ArmyShare = 0.15, LeastLost = 10, RetreatRest = 12, LookEvery = 0.5, RoomFresh = 15;
        /// <summary>An army that attacks me in the open may retreat (contract battle-retreat, section 5).</summary>
        public bool OpenRetreat = true;
        /// <summary>As the attacker it is asked for an attack or a retreat when it stands idle (contract battle-attack, section 6).</summary>
        public bool Attack = true;
        public double AttackIdle = BattleAttackNumbers.After, AttackLosses = 2, AttackWait = BattleAttackNumbers.Wait, AttackWaits = BattleAttackNumbers.Waits;
        internal BattleAttackNumbers AttackNumbers() => new BattleAttackNumbers { IdleAfter = AttackIdle, IdleLosses = AttackLosses, WaitMost = AttackWait, WaitsMost = (int)Math.Round(AttackWaits) };
        public string Room = "";
        public MyLevel Lieutenant = MyLevel.Off, LieutenantSieges = MyLevel.Orders;
        /// <summary>The line I draw for a formation, and the scatter that fills the walls (contract battle-shaped).</summary>
        public bool Shaped = true, Scatter = true;
        public double ScatterReach = 80;
        /// <summary>Men near a stone pile throw, and archers without arrows fill up at a barrel near them, by themselves (contract battle-shaped, section 8).</summary>
        public bool Supplies = true;
        public double Pace = 0.25, Old = 60;
        internal static readonly string[] UsualKeys = { "B", "P", "M", "C" };
        /// <summary>With Ctrl held: spots, the point I look at, "this was wrong", stop.</summary>
        public string[] Keys = UsualKeys;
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
            new[] { "battle_sieges", "it commands in sieges too" },
            new[] { "battle_engines", "it aims catapults and ballistas in sieges" },
            new[] { "battle_wait_unplaced", "the loading waits also in battles in which I place no men, and the battle's time stands still meanwhile" },
            new[] { "battle_wait_least", "the loading waits only when the enemy's army has so many men, those still to come included (0 to 2000). 0: always" },
            new[] { "battle_any_enemy", "it commands any enemy army, also one without an agent of its own on the map" },
            new[] { "battle_trial", "no agent: a fixed list of orders by the clock, to see whether each is carried out; with battle_sieges on, in sieges too" },
            new[] { "battle_least_gap", "seconds between two wakes at least" },
            new[] { "battle_quiet_most", "seconds in a fight without a wake at most" },
            new[] { "battle_silence", "seconds a wake may stay unanswered before the game's AI takes the army back" },
            new[] { "battle_lost_share", "the share of its men a formation has lost since the last wake when the agent is woken for it, each time anew" },
            new[] { "battle_retreat_rest", "hours on the map for which an army that has retreated from me in the open keeps away from me, unless its realm's agent orders anew (0 to 72). 0: it may come again at once" },
            new[] { "battle_army_share", "the same for its whole army" },
            new[] { "battle_least_lost", "so many men lost since the last wake at least, for either of the two" },
            new[] { "battle_attack", "the enemy's agent is asked for an attack or a retreat when it stands idle as the attacker" },
            new[] { "battle_attack_idle", "seconds without an attack after which it is asked (60 to 900)" },
            new[] { "battle_attack_losses", "percent of all my men that must be lost in that time for it not to count as idle (1 to 20)" },
            new[] { "battle_attack_wait", "seconds one wait may last that it takes instead (30 to 600)" },
            new[] { "battle_attack_waits", "how many such waits there may be between two attacks (0 to 10)" },
            new[] { "battle_room_fresh", "seconds without a sign of life after which the battle room counts as gone" },
            new[] { "battle_retreat_open", "an army that attacks me in the open may retreat, and what is left of it stays on the map" },
            new[] { "battle_lieutenant", "my lieutenant in battles I fight, on my own side: off, marks (spots by a key, no Claude, nobody is moved), talk (it answers and shows) or orders. off: nothing of it runs" },
            new[] { "battle_lieutenant_sieges", "the same for sieges: off, marks, talk or orders. Never further than battle_lieutenant itself" },
            new[] { "battle_lieutenant_pace", "the battle's speed while I write to it (0.1 to 1). 1: full speed" },
            new[] { "battle_lieutenant_old", "seconds of battle after which an answer of it is shown but not carried out" },
            new[] { "battle_lieutenant_keys", "four keys, each with Ctrl held: spots for the formation I have chosen, the point I look at, this was wrong, stop" },
            new[] { "battle_shaped", "shaped formation: with the order menu open F8 and then the left button draws a formation's front along any line, on the field and on walls" },
            new[] { "battle_scatter", "scatter in a siege gives each archer on a wall a place with a free shot, tower floors included. off: the game's own scatter" },
            new[] { "scatter_reach", "so many metres along the walls it spreads them to each side (20 to 200)" },
            new[] { "battle_supplies", "men near a stone pile throw while attackers stand under it, and archers without arrows fill up at an arrow barrel near them, by themselves" },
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
                case "battle_wait_least": return N(WaitLeast);
                case "battle_any_enemy": return On(AnyEnemy);
                case "battle_trial": return On(Trial);
                case "battle_least_gap": return N(LeastGap);
                case "battle_quiet_most": return N(QuietMost);
                case "battle_silence": return N(Silence);
                case "battle_lost_share": return N(LostShare);
                case "battle_retreat_rest": return N(RetreatRest);
                case "battle_army_share": return N(ArmyShare);
                case "battle_least_lost": return N(LeastLost);
                case "battle_attack": return On(Attack);
                case "battle_attack_idle": return N(AttackIdle);
                case "battle_attack_losses": return N(AttackLosses);
                case "battle_attack_wait": return N(AttackWait);
                case "battle_attack_waits": return N(AttackWaits);
                case "battle_lieutenant_sieges": return LieutenantSieges.ToString().ToLowerInvariant();
                case "battle_room_fresh": return N(RoomFresh);
                case "battle_retreat_open": return On(OpenRetreat);
                case "battle_shaped": return On(Shaped);
                case "battle_scatter": return On(Scatter);
                case "scatter_reach": return N(ScatterReach);
                case "battle_supplies": return On(Supplies);
                case "battle_room": return Room;
                case "battle_lieutenant": return Lieutenant.ToString().ToLowerInvariant();
                case "battle_lieutenant_pace": return N(Pace);
                case "battle_lieutenant_old": return N(Old);
                case "battle_lieutenant_keys": return string.Join(", ", Keys);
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
                case "battle_wait_least": return Num(v, 0, 2000, ref WaitLeast);
                case "battle_any_enemy": return Yes(v, ref AnyEnemy);
                case "battle_trial": return Yes(v, ref Trial);
                case "battle_least_gap": return Num(v, 5, 120, ref LeastGap);
                case "battle_quiet_most": return Num(v, 30, 600, ref QuietMost);
                case "battle_silence": return Num(v, 20, 300, ref Silence);
                case "battle_lost_share": return Num(v, 0.1, 0.9, ref LostShare);
                case "battle_retreat_rest": return Num(v, 0, 72, ref RetreatRest);
                case "battle_army_share": return Num(v, 0.05, 0.9, ref ArmyShare);
                case "battle_least_lost": return Num(v, 1, 200, ref LeastLost);
                case "battle_attack": return Yes(v, ref Attack);
                case "battle_attack_idle": return Num(v, 60, 900, ref AttackIdle);
                case "battle_attack_losses": return Num(v, 1, 20, ref AttackLosses);
                case "battle_attack_wait": return Num(v, 30, 600, ref AttackWait);
                case "battle_attack_waits": return Num(v, 0, 10, ref AttackWaits);
                case "battle_lieutenant_sieges": return Step(v, ref LieutenantSieges);
                case "battle_room_fresh": return Num(v, 5, 60, ref RoomFresh);
                case "battle_retreat_open": return Yes(v, ref OpenRetreat);
                case "battle_shaped": return Yes(v, ref Shaped);
                case "battle_scatter": return Yes(v, ref Scatter);
                case "scatter_reach": return Num(v, 20, 200, ref ScatterReach);
                case "battle_supplies": return Yes(v, ref Supplies);
                case "battle_room": Room = v; return true;
                case "battle_lieutenant": return Step(v, ref Lieutenant);
                case "battle_lieutenant_pace": return Num(v, 0.1, 1, ref Pace);
                case "battle_lieutenant_old": return Num(v, 10, 600, ref Old);
                case "battle_lieutenant_keys":
                    string[] four = v.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (four.Length != 4 || new HashSet<string>(four, StringComparer.OrdinalIgnoreCase).Count != 4) return false;
                    Keys = four;
                    return true;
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

        /// <summary>How far my lieutenant goes in a battle of this kind: in a siege never further than the setting for sieges says.</summary>
        internal MyLevel LevelIn(BattleKind kind)
            => kind == BattleKind.Field ? Lieutenant : kind == BattleKind.Storm ? (MyLevel)Math.Min((int)Lieutenant, (int)LieutenantSieges) : MyLevel.Off;

        private static bool Step(string v, ref MyLevel to)
        {
            // only the four words: Enum.TryParse would add up "talk, orders" and take numbers
            foreach (MyLevel l in new[] { MyLevel.Off, MyLevel.Marks, MyLevel.Talk, MyLevel.Orders })
                if (string.Equals(v, l.ToString(), StringComparison.OrdinalIgnoreCase)) { to = l; return true; }
            return false;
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
