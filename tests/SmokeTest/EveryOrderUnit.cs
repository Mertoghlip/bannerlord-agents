using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using BannerlordAgents;
using BannerlordAgents.Battle;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Every formation that my lieutenant may order gets every order it may get: all eight of an army and, when my words name them, my guards; in the field, storming a castle and holding one. On the game's own types,
        /// with the bench of my formations. Written from the entries (battle-lieutenant.commands, .guards, .ordered-once, .nothing-dropped) and the list of orders in ontology/contracts/battle-talk.md alone.
        /// </summary>
        private static void EveryOrderUnitTests(string root)
        {
            AppDomain own = AppDomain.CreateDomain("every order", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (MyFormationsUnit)own.CreateInstanceAndUnwrap(typeof(MyFormationsUnit).Assembly.FullName, typeof(MyFormationsUnit).FullName);
                foreach (string line in bench.RunEveryOrder(Path.Combine(root, "every-order"))) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    internal sealed partial class MyFormationsUnit
    {
        public string[] RunEveryOrder(string dir)
        {
            InstalledGame.Find();
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            GoEveryOrder(dir);
            return _lines.ToArray();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void GoEveryOrder(string dir)
        {
            try { new Field(Check, dir).RunEveryOrder(); }
            catch (Exception e) { Check(false, "contract: every order could be tried on the game's own types (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
        }

        private sealed partial class Field
        {
            private bool _whole;   // all eight formations of my army have men
            private static readonly FormationClass[] Eight = { FormationClass.Infantry, FormationClass.Ranged, FormationClass.Cavalry, FormationClass.HorseArcher, FormationClass.Skirmisher, FormationClass.HeavyInfantry, FormationClass.LightCavalry, FormationClass.HeavyCavalry };

            /// <summary>The three kinds an ordinary bench army lacks, so that every place of the army has men.</summary>
            private void TheOthers()
            {
                if (!_whole) return;
                foreach (var (kind, n, y) in new[] { (FormationClass.HorseArcher, 9, -60f), (FormationClass.Skirmisher, 7, -120f), (FormationClass.LightCavalry, 6, -180f), (FormationClass.HeavyCavalry, 6, -240f) })
                    for (int i = 0; i < n; i++) Man(_mine, kind, i, y).Formation = F(kind);
                foreach (string field in new[] { "_captain", "Captain" }) try { Set(F(H), field, _mine.ActiveAgents.First(a => a.Formation == F(H))); break; } catch (MissingFieldException) { }
            }

            public void RunEveryOrder()
            {
                Set(typeof(Mission), "_current", Bare<Mission>());
                Engine();
                new Harmony("smoketest.every-order").Patch(AccessTools.Method(typeof(BattleMyMen), "Told"), postfix: new HarmonyMethod(typeof(Field).GetMethod("Hears", All)));
                NoScripts();
                Listen();
                _whole = true;
                foreach (Action part in new Action[] { InTheField, AsIStorm, AsIHold, WithABreach })
                    try { part(); }
                    catch (Exception e) { _check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
                _now = null;
            }

            /// <summary>One order, its words, and what it is for my guards: once, not at all because it goes on by itself, or without its second part.</summary>
            private static (string what, string rest, string guards) O(string what, string rest, string guards = "once") => (what, rest, guards);

            private void InTheField() => Sweep("in the field", () => { _machines = false; Army(); Heard.Clear(); }, new[]
            {
                O("a march", "'do': 'go', 'at': [40, 10]"), O("a march with all that goes with it", "'do': 'go', 'at': [40, 10], 'face': 'enemy', 'width': 30, 'shape': 'line', 'shoot': false"), O("a place beside another formation", "'do': 'go', 'at': {'behind': '<other>', 'by': 20}"),
                O("a charge", "'do': 'charge'"), O("a charge at somebody", "'do': 'charge', 'target': 'their infantry'"), O("an advance", "'do': 'advance'"), O("an advance at somebody", "'do': 'advance', 'target': 'their infantry'"),
                O("falling back", "'do': 'fall back'"), O("falling back from somebody", "'do': 'fall back', 'target': 'their infantry'"), O("following me", "'do': 'follow', 'whom': 'general'"), O("following a captain", "'do': 'follow', 'whom': '<other>'"),
                O("stop", "'do': 'stop'"), O("a retreat", "'do': 'retreat'"), O("a march and then a charge", "'do': 'go', 'at': [5, 0], 'then': {'do': 'charge'}", "the first"), O("a written order", "'do': 'rules', 'order': 'hold a place', 'at': [40, 10]", "never")
            });

            private void AsIStorm() => Sweep("as I storm a castle", () => Siege(true), new[]
            {
                O("a march", "'do': 'go', 'at': [10, 0]"), O("a march to a wall", "'do': 'go', 'at': 'left wall'"), O("a charge", "'do': 'charge'"), O("stop", "'do': 'stop'"), O("work at the ram", "'do': 'work', 'thing': 'ram'"), O("work at the tower", "'do': 'work', 'thing': 'left tower'"),
                O("work at the ballista", "'do': 'work', 'thing': 'ballista'"), O("striking at the gate", "'do': 'strike', 'thing': 'outer gate'"), O("a storm of a side", "'do': 'storm', 'side': 'left'", "never"), O("a march and then a charge", "'do': 'go', 'at': [10, 0], 'then': {'do': 'charge'}", "the first")
            });

            private void AsIHold() => Sweep("as I hold a castle", () => Siege(false), new[]
            {
                O("a march to a wall", "'do': 'go', 'at': 'left wall'"), O("a march behind it", "'do': 'go', 'at': 'behind the left wall'"), O("stop", "'do': 'stop'"), O("work at the ballista", "'do': 'work', 'thing': 'ballista'"),
                O("holding a side", "'do': 'hold side', 'side': 'left'", "never"), O("taking a side back", "'do': 'take back', 'side': 'left'", "never"), O("a march and then another", "'do': 'go', 'at': 'left wall', 'then': {'do': 'go', 'at': 'behind the left wall'}", "the first")
            });

            /// <summary>Out of a castle whose gates are shut nobody is sent on a charge (battle-my-sieges.gates-asked); through a breach everybody may be.</summary>
            private void WithABreach() => Sweep("as I hold a castle with a breach", () => { Siege(false); Quietly(() => { Set(_leftWall, "IsBreachedWall", true); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); }); Frames(10); Calls.Clear(); }, new[]
            {
                O("a charge", "'do': 'charge'"), O("falling back", "'do': 'fall back'")
            });

            private void Sweep(string where, Action begins, (string what, string rest, string guards)[] orders)
            {
                foreach (var (what, rest, guards) in orders)
                {
                    foreach (FormationClass k in Eight)
                    {
                        begins();
                        string words = rest.Replace("<other>", N(k == I ? H : I));
                        MySideTaken t = Give(Orders(Order(k, words)));
                        Frames(20);
                        List<string> since = _lieutenant.Since();
                        bool done = t.Any && t.Refused.Count == 0 && On(k).Count > 0 && !since.Any(l => l.Contains("not given"));
                        _check(done && _out == null, "battle-lieutenant.does-what-i-say: " + where + ", " + what + ": " + N(k) + " (" + k + ") get it, and something is done with them (" + (t.Any ? "" : "not taken; ") + "refused " + All0(t.Refused) + "; since " + All0(since) + "; " + All0(On(k)) + (_out == null ? "" : "; " + _out.GetType().Name + ": " + _out.Message) + ")");
                        _check(Eight.Concat(new[] { G }).Where(x => x != k).All(x => On(x).Count == 0), "battle-lieutenant.whose-men: " + where + ", " + what + ": only " + N(k) + " (" + All0(Calls.Where(c => !c.StartsWith(k + " "))) + ")");
                    }
                    // my guards: not without my naming them, and then once
                    begins();
                    string mine = rest.Replace("<other>", N(I));
                    Give(Orders(Order(G, mine)));
                    Frames(20);
                    _check(On(G).Count == 0, "battle-lieutenant.guards: " + where + ", " + what + ": without my naming them they get nothing (" + All0(On(G)) + ")");
                    begins();
                    _once = N(G);
                    MySideTaken g = Give("{'say': 'the guards', 'guards': true, 'orders': [" + Order(G, mine) + "]}");
                    Frames(20);
                    List<string> after = _lieutenant.Since();
                    int calls = On(G).Count;
                    if (guards == "never")
                        _check(calls == 0 && g.Refused.Any(x => x.IndexOf("guard", StringComparison.OrdinalIgnoreCase) >= 0), "battle-lieutenant.ordered-once: " + where + ", " + what + ": that goes on by itself, so my guards don't get it even when I name them, and it is said (" + calls + " calls; refused " + All0(g.Refused) + ")");
                    else
                    {
                        bool first = guards == "the first";
                        _check(g.Any && (first ? g.Refused.Count == 1 && g.Refused[0].IndexOf("guard", StringComparison.OrdinalIgnoreCase) >= 0 : g.Refused.Count == 0) && calls > 0 && !after.Any(l => l.Contains("not given")), "battle-lieutenant.guards: " + where + ", " + what + (first ? ": named, my guards get its first part, and I am told that the second is left out (" : ": named, my guards get it as any other formation does (") + (g.Any ? "" : "not taken; ") + "refused " + All0(g.Refused) + "; since " + All0(after) + "; " + All0(On(G)) + ")");
                        Calls.Clear();
                        Frames(200);
                        _check(On(G).Count == 0 && !_lieutenant.Given.Contains(N(G)), "battle-lieutenant.ordered-once: " + where + ", " + what + ": once, and they are mine again (" + All0(On(G)) + "; " + Has() + ")");
                    }
                    _check(!Calls.Any(AiOn) && _touched.Count == 0 && _out == null, "battle-lieutenant.no-ai: " + where + ", " + what + ": nobody's AI is switched on, and nobody else is touched (" + All0(Calls.Where(AiOn).Concat(_touched)) + (_out == null ? "" : "; " + _out.GetType().Name + ": " + _out.Message) + ")");
                }
            }
        }
    }
}
