using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using BannerlordAgents.Battle;
using Newtonsoft.Json.Linq;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using Path = System.IO.Path;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit battle-attack in the battle itself (contract battle-attack, section 7): the enemy's agent attacks me in the open on the game's own types and stands there. It is asked, may wait, is told, loses its army to
        /// the game's AI and gets it back with an attack. Written from the entries and the contract alone; each check begins with the id of the entry it tests, or with "contract" and its section.
        /// </summary>
        private static void BattleIdleBenchTests(string root)
        {
            AppDomain own = AppDomain.CreateDomain("the enemy stands idle", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (MyFormationsUnit)own.CreateInstanceAndUnwrap(typeof(MyFormationsUnit).Assembly.FullName, typeof(MyFormationsUnit).FullName);
                foreach (string line in bench.RunIdle(Path.Combine(root, "their-idling", DateTime.Now.ToString("HHmmssfff", CultureInfo.InvariantCulture)))) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    internal sealed partial class MyFormationsUnit
    {
        public string[] RunIdle(string dir)
        {
            InstalledGame.Find();
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            GoIdle(dir);
            return _lines.ToArray();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void GoIdle(string dir)
        {
            try { new Field(Check, dir).RunIdle(); }
            catch (Exception e) { Check(false, "contract 7: an idle attacker could be tried on the game's own types (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
        }

        private sealed partial class Field
        {
            private string CauseB1 => _mayRetreat ? CauseB : OnlyB;
            private string CauseLast1 => _mayRetreat ? CauseLast : OnlyC;
            private const string Stand = "'orders': [{'formation': 'infantry', 'do': 'stop', 'why': 'hold'}, {'formation': 'archers', 'do': 'stop', 'why': 'hold'}]", CauseA = "you are the attacker, and for ", CauseB = "your wait is over (\"the new men\"): attack, or retreat",
                                 CauseLast = "still no attack and no retreat: if this answer brings neither, the game's own AI takes your army over", AiLeads = "the game's own AI leads your army, because you neither attacked nor retreated; an answer that attacks or retreats makes you lead again";

            public void RunIdle()
            {
                TheirsReady();
                RetreatReady();
                foreach (Action part in GroupPieces.Steps(new Action[] { IdleToTheEnd, IdleToTheEndWhereItMay, IdleThenAttacks, IdleRetreats, IdleDefender, IdleSwitchedOff, IdlePlaces }, nameof(IdleToTheEndWhereItMay), nameof(IdleThenAttacks)))
                    try { _kindSaid = null; part(); }
                    catch (Exception e) { _check(false, "contract 7: " + part.Method.Name + " ran to its end without an exception (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
                    finally { _kindSaid = null; _mayRetreat = false; _asksAttack = null; _breaksIn = false; RetreatKeys.Down.Clear(); }
            }

            /// <summary>It attacks me in the open field; its two formations are told to stand, and stand. The numbers are the smallest that battle.txt takes.</summary>
            private bool Idles(string kind = "field battle", bool attacks = true, bool asked = true, string plan = Stand)
            {
                LogBegins();
                Screen.Clear();
                _waves = null;
                _kindSaid = kind;
                _asksAttack = asked ? new JObject { ["idle_after"] = 60, ["idle_losses"] = 2, ["enough_men"] = 25, ["retreat_men"] = 75, ["nearer"] = 20, ["wait_most"] = 30, ["waits_most"] = 1, ["asks_again"] = 60 } : null;
                _moreOptions = new[] { "battle_attack = " + (asked || !attacks ? "on" : "off"), "battle_attack_idle = 60", "battle_attack_wait = 30", "battle_attack_waits = 1" };
                try { Theirs(null, attacks); } finally { _kindSaid = null; _asksAttack = null; _moreOptions = new string[0]; }
                bool there = Until(() => Last != null, Long);
                if (there) Starts("{'wake': 1, " + plan + "}");
                return there;
            }

            /// <summary>The next wake with this cause. Any other is answered with nothing new.</summary>
            private JObject Wakes1(string cause, int after)
            {
                for (int i = 0; i < 12; i++)
                {
                    JObject w = Next(after, Long);
                    if (w == null) return null;
                    if (Texts(w["why"]).Contains(cause)) return w;
                    after = (int)w["n"];
                    Answers("{'wake': " + after + ", 'orders': []}");
                }
                return null;
            }
            private static double T(JObject w) => (double?)w?["t"] ?? -1;
            private string Whys() => string.Join(" / ", Wakes().Select(w => N0((float)T(w)) + " s: " + Texts(w["why"])));

            /// <summary>The game's AI has its army. An answer that only names places is weighed as the marches they would be: no attack. Nothing of it is carried out, and each place is told so.</summary>
            private void IdlePlaces()
            {
                if (!Idles()) { _check(false, "battle-attack.late-place: its agent is asked at all"); return; }
                JObject w = Wakes1(CauseA, 0);
                if (w == null) { _check(false, "battle-attack.late-place: it stands idle and is asked (" + Whys() + ")"); return; }
                int n = (int)w["n"];
                Answers("{'wake': " + n + ", 'orders': [{'formation': 'archers', 'do': 'stop', 'why': 'hold'}]}");
                w = Wakes1(CauseLast1, n);
                if (w == null) { _check(false, "battle-attack.late-place: it is asked a last time (" + Whys() + ")"); return; }
                n = (int)w["n"];
                Answers("{'wake': " + n + ", 'orders': [{'formation': 'archers', 'do': 'stop', 'why': 'hold'}]}");
                bool over = Until(() => GivenBack1, Long);
                JObject later = Next(n, 40000);
                _check(over && later != null, "battle-attack.handed-over: the game's AI has the army, and the agent is woken again (" + How() + ")");
                if (later == null) return;
                n = (int)later["n"];
                Calls.Clear();
                Answers("{'wake': " + n + ", 'place': [{'formation': 'archers', 'at': [42, -300]}, {'formation': 'infantry', 'at': [30, 0]}], 'orders': [{'formation': 'infantry', 'do': 'stop', 'why': 'hold'}]}");
                Waits1(1500);
                _check(GivenBack1, "battle-attack.late-place: two places and a stop: that is no attack, and it doesn't lead again (" + How() + ")");
                later = Next(n, 40000);
                string[] last = (later?["last"] as JArray)?.Select(x => (string)x).ToArray() ?? new string[0];
                _check(last.Count(l => l == "archers: not set down at [42, -300], nothing of that answer was carried out") == 1 && last.Count(l => l == "infantry: not set down at [30, 0], nothing of that answer was carried out") == 1, "battle-placing.unused-told: each place is told, word for word, that nothing of that answer was carried out (" + All0(last) + ")");
                _check(!last.Any(l => l.Contains("marches there instead") || l.Contains("its order counts")), "contract battle-attack 7: and no line says that somebody marches there, or that an order counts (" + All0(last) + ")");
                if (later == null) return;
                // with an attack beside it the place becomes what it always does
                n = (int)later["n"];
                Answers("{'wake': " + n + ", 'place': [{'formation': 'archers', 'at': [20, 40]}], 'orders': [{'formation': 'infantry', 'do': 'charge', 'target': 'their infantry', 'why': 'on them'}]}");
                bool leads = Until(() => !_theirs.GetFormation(I).IsAIControlled, Long);
                later = Next(n, 40000);
                last = (later?["last"] as JArray)?.Select(x => (string)x).ToArray() ?? new string[0];
                _check(leads && last.Any(l => l.StartsWith("archers: not set down at [20, 40], ", StringComparison.Ordinal) && l.EndsWith("; it marches there instead", StringComparison.Ordinal)), "battle-attack.leads-again: the infantry charges: it leads again, and the archers march to their place (" + How() + "; " + All0(last) + ")");
            }

            private void IdleToTheEndWhereItMay() { _mayRetreat = true; IdleToTheEnd(); }
            private void IdleToTheEnd()
            {
                if (!Idles()) { _check(false, "battle-attack.asked: its agent is asked at all"); return; }
                bool leads = !_theirs.GetFormation(I).IsAIControlled;
                JObject w = Wakes1(CauseA, 0);
                _check(leads && w != null && Texts(w["why"]).Contains(" s there was no attack: attack" + (_mayRetreat ? ", or retreat" : "")) && Texts(w["why"]).Contains("retreat") == _mayRetreat, "battle-attack.asked: it attacks me in the open field, and all its men stand: it is woken with that as the cause, and asked for an attack alone" + (_mayRetreat ? " (or a retreat, for a check allows one)" : "") + " (" + (leads ? "" : "it never led; ") + Whys() + ")");
                if (w == null) return;
                _check(LoggedSoon(@"the battle agent: as the attacker it stood \d+ s without an attack \(\d+ s\); it is asked").Count >= 1, "battle-attack.log: the log says when it counts as idle (" + LogSays() + ")");
                // it waits
                int n = (int)w["n"];
                Answers("{'wake': " + n + ", 'waits': {'for': 'the new men', 'seconds': 10}}");
                float from = _m.CurrentTime;
                w = Wakes1(CauseB1, n);
                _check(w != null && T(w) - from >= 9 && T(w) - from <= 20, "battle-attack.may-wait: it waits ten seconds for the new men: it is woken when they are over, with what it waited for (" + N0((float)(T(w) - from)) + " s later; " + Whys() + ")");
                _check(!_theirs.GetFormation(I).IsAIControlled && LoggedSoon("it waits 10 s for \"the new men\"").Count >= 1, "battle-attack.log: it leads on meanwhile, and the log has the wait (" + How() + "; " + LogSays() + ")");
                if (w == null) return;
                // a second one isn't allowed; then neither
                n = (int)w["n"];
                Answers("{'wake': " + n + ", 'waits': {'for': 'the new men', 'seconds': 10}}");
                w = Wakes1(CauseLast1, n);
                string neither = _mayRetreat ? "you are the attacker, and this was neither an attack nor a retreat." : OnlyTold, why1 = _mayRetreat ? "it neither attacked nor retreated" : "it didn't attack";
                string told = string.Join(" ", Wakes().Where(x => (int)x["n"] > n).Select(x => x.ToString(Newtonsoft.Json.Formatting.None).Replace("\\\"", "\"")));
                _check(w != null && (told.Contains("you have waited 1 time since your last attack, and that is all there is; " + neither) || told.Contains("you have waited 1 times since your last attack, and that is all there is; " + neither)), "battle-attack.told-again: only one wait is allowed here: it is told so, and asked a last time (" + string.Join(" / ", Wakes().Where(x => (int)x["n"] > n).Select(x => Texts(x["why"]) + "; " + Texts(x["last"]))) + ")");
                if (w == null) return;
                n = (int)w["n"];
                Answers("{'wake': " + n + ", 'orders': [{'formation': 'archers', 'do': 'stop', 'why': 'hold'}]}");
                bool over = Until(() => GivenBack1, Long);
                _check(over, "battle-attack.handed-over: that answer brings neither: the game's own AI has the army now (" + How() + ")");
                _check(Screen.Any(s => s.Contains(why1)), "contract 7: and my screen says why (" + All0(Screen) + ")");
                _check(LoggedSoon("a second time: the game's AI takes the army over").Count == 1, "battle-attack.log: the log too (" + LogSays() + ")");
                // from then on
                JObject later = Next(n, 40000);
                _check(later != null && later.ToString(Newtonsoft.Json.Formatting.None).Contains(_mayRetreat ? AiLeads : OnlyLeads), "contract 7: the next wake says that the game's AI leads, why, and what makes the agent lead again (" + (later == null ? "no wake" : Texts(later["why"]) + "; " + Texts(later["last"])) + ")");
                if (later == null) return;
                n = (int)later["n"];
                Answers("{'wake': " + n + ", 'orders': [{'formation': 'infantry', 'do': 'stop', 'why': 'hold'}, {'formation': 'archers', 'do': 'fall back', 'why': 'back'}]}");
                Waits1(900);
                _check(GivenBack1, "battle-attack.leads-again: it answers with orders that neither attack nor retreat: nothing of them is carried out (" + How() + ")");
                later = Next(n, 40000);
                _check(later != null && later.ToString(Newtonsoft.Json.Formatting.None).Contains(_mayRetreat ? "this one did neither, and nothing of it was carried out" : "the game's own AI leads your army until an answer attacks; this one didn't, and nothing of it was carried out"), "battle-attack.leads-again: and it is told why (" + (later == null ? "no wake" : Texts(later["last"])) + ")");
                if (later == null) return;
                Answers("{'wake': " + later["n"] + ", 'orders': [{'formation': 'infantry', 'do': 'charge', 'why': 'at them'}]}");
                bool again = Until(() => !_theirs.GetFormation(I).IsAIControlled && Does(_theirs.GetFormation(I)).StartsWith("Charge"), Long);
                _check(again, "battle-attack.leads-again: it answers with a charge of its infantry: it leads again (" + How() + ")");
            }

            private void IdleThenAttacks()
            {
                if (!Idles()) return;
                JObject w = Wakes1(CauseA, 0);
                if (w == null) { _check(false, "battle-attack.asked: it stands idle and is asked (" + Whys() + ")"); return; }
                int n = (int)w["n"];
                Answers("{'wake': " + n + ", 'orders': [{'formation': 'infantry', 'do': 'charge', 'why': 'at them'}]}");
                Until(() => Does(_theirs.GetFormation(I)).StartsWith("Charge"), Long);
                Runs(300);
                _check(!Wakes().Any(x => (int)x["n"] > n && (Texts(x["why"]).Contains(CauseA) || Texts(x["why"]).Contains(CauseLast1))) && !_theirs.GetFormation(I).IsAIControlled, "battle-attack.acts: asked, it charges: for the next half minute of the charge it isn't asked again (" + How() + "; " + Whys() + ")");
            }

            private void IdleRetreats()
            {
                _mayRetreat = true;
                if (!Idles()) return;
                JObject w = Wakes1(CauseA, 0);
                if (w == null) { _check(false, "battle-attack.asked: it stands idle and is asked (" + Whys() + ")"); return; }
                int n = (int)w["n"];
                Answers(BothAway.Replace("'wake': 1", "'wake': " + n));
                Until(() => AllAway, Long);
                Runs(300);
                _check(AllAway && !Wakes().Any(x => (int)x["n"] > n && (Texts(x["why"]).Contains(CauseA) || Texts(x["why"]).Contains(CauseLast))), "battle-attack.no-asking: asked, it retreats with its whole army: nothing more is asked, and the army stays its own (" + How() + "; " + Whys() + ")");
            }

            private void IdleDefender()
            {
                if (!Idles(attacks: false, asked: false)) return;
                Runs(1000);
                _check(!Whys().Contains(CauseA) && !_theirs.GetFormation(I).IsAIControlled, "battle-attack.asked: where it defends it may stand as long as it likes (" + Whys() + ")");
            }

            private void IdleSwitchedOff()
            {
                if (!Idles(asked: false)) return;
                Runs(1000);
                _check(!Whys().Contains(CauseA) && !_theirs.GetFormation(I).IsAIControlled, "contract 6: battle_attack is off: it attacks me, stands, and isn't asked (" + Whys() + ")");
            }
        }
    }
}
