using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BannerlordAgents.Battle;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// What the storm of Dale changed, as far as it needs no game (ontology/contracts/battle-first-battle.md, section 14): an engine that waits while nobody is near the place it aims at, and a garrison that fights to the end.
        /// Written from the entries and the contract alone; each check begins with the id of the entry it tests, or with "contract".
        /// </summary>
        private static void DaleUnitTests()
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                var bench = new DaleBench();
                foreach (Action part in new Action[] { bench.Waits, bench.WaitsByChance, bench.NoRetreat, bench.CutShort, bench.Written })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
                }
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        private sealed class DaleBench
        {
            // ---------- an engine that waits ----------

            private static string T(bool? b) => b == null ? "nothing" : b.Value ? "waits" : "goes on";
            private static string Told(params bool[] there) { var w = new BattleSpotWait(); return string.Join(", ", there.Select(x => T(w.Look(x)))); }

            public void Waits()
            {
                Check(new BattleSpotWait().Waits, "battle-siege.empty-spot: until somebody has looked it doesn't shoot");
                foreach (var (what, there, want) in new[]
                {
                    ("nobody is there, for four looks", new[] { false, false, false, false }, "waits, nothing, nothing, nothing"),
                    ("somebody is there from the start", new[] { true, true, true }, "nothing, nothing, nothing"),
                    ("nobody, and then somebody", new[] { false, true, true }, "waits, goes on, nothing"),
                    ("they come and go", new[] { false, true, false, true, false }, "waits, goes on, nothing, nothing, nothing"),
                    ("somebody at first, then nobody, then somebody again", new[] { true, false, true, false, true }, "nothing, waits, goes on, nothing, nothing")
                })
                {
                    string got = Told(there);
                    Check(got == want, "battle-siege.empty-told: " + what + ": told once each way (" + got + ")");
                }
                var one = new BattleSpotWait();
                one.Look(false); bool still = one.Waits; one.Look(true); bool shoots = !one.Waits; one.Look(false);
                Check(still && shoots && one.Waits, "battle-siege.empty-spot: it waits whenever nobody is there, also when that isn't told again");
            }

            public void WaitsByChance()
            {
                var rnd = new Random(3); int wrong = 0;
                for (int k = 0; k < 500; k++)
                {
                    var w = new BattleSpotWait(); int waits = 0, goes = 0; bool order = true;
                    for (int i = 0; i < 40; i++)
                    {
                        bool there = rnd.Next(3) == 0; bool? told = w.Look(there);
                        if (told == true) { waits++; if (there) order = false; }
                        if (told == false) { goes++; if (waits == 0 || !there) order = false; }
                        if (w.Waits == there) order = false;
                    }
                    if (waits > 1 || goes > 1 || !order) wrong++;
                }
                Check(wrong == 0, "battle-siege.empty-told: five hundred orders with men who come and go by chance: at most one word each way, going on only after waiting (" + wrong + " wrong)");
            }

            // ---------- a garrison fights to the end ----------

            private static BattleOrder O(string what, BattleOrder then = null) => new BattleOrder { Formation = "infantry", Do = what, Then = then };
            private static string Chain(BattleOrder o) { var l = new List<string>(); for (; o != null; o = o.Then) l.Add(o.Do); return string.Join(" > ", l); }
            private const string No = "a garrison fights to the end: there is no \"retreat\" here";

            public void NoRetreat()
            {
                foreach (string how in new[] { "retreat", "Retreat", " retreat ", "RETREAT" }) Check(BattleGarrison.Not(O(how)) == No, "battle-siege.no-retreat-there: \"" + how + "\" is refused, with the reason (" + BattleGarrison.Not(O(how)) + ")");
                foreach (string how in new[] { "fall back", "stop", "charge", "go", "hold side", "rules", null }) Check(BattleGarrison.Not(O(how)) == null, "battle-siege.no-retreat-there: \"" + (how ?? "nothing") + "\" is none (" + BattleGarrison.Not(O(how)) + ")");
                Check(BattleGarrison.Not((BattleOrder)null) == null, "contract, a garrison: no order throws nothing");
            }

            public void CutShort()
            {
                foreach (var (chain, want, cut) in new[]
                {
                    (O("go", O("retreat")), "go", true), (O("go", O("charge", O("retreat", O("stop")))), "go > charge", true), (O("go", O("charge", O("stop"))), "go > charge > stop", false), (O("go"), "go", false),
                    (O("hold side", O("go", O("charge", O("fall back", O("Retreat"))))), "hold side > go > charge > fall back", true)
                })
                {
                    string before = Chain(chain); bool did = BattleGarrison.Cut(chain);
                    Check(did == cut && Chain(chain) == want, "battle-siege.no-retreat-there: " + before + ": " + (cut ? "the retreat goes, with all that would follow it" : "nothing is taken away") + " (" + Chain(chain) + ", " + did + ")");
                }
                Check(!BattleGarrison.Cut(null), "contract, a garrison: no order, nothing to cut");
            }

            private static BattleWritten W(string steps, out List<string> faults) => BattleWritten.Read(("{'name': 'to the keep', 'start': 'a', 'steps': {" + steps + "}}").Replace('\'', '"'), out faults);

            public void Written()
            {
                BattleWritten with = W("'a': {'order': {'do': 'go', 'at': 'left wall'}, 'rules': [{'if': 'seconds_in_step > 5', 'go_on': 'b'}]}, 'b': {'order': {'do': 'retreat'}, 'rules': [{'if': 'false', 'end': true}]}", out List<string> f);
                Check(with != null, "contract, a garrison: a written order with a retreat can still be read, it may be of use in another battle (" + string.Join("; ", f ?? new List<string>()) + ")");
                string no = with == null ? null : BattleGarrison.Not(with);
                Check(no == "its step \"b\" gives \"retreat\", and " + No, "battle-siege.no-retreat-there: but it can't be started here, and the step is named (" + no + ")");
                BattleWritten without = W("'a': {'order': {'do': 'go', 'at': 'left wall'}, 'rules': [{'if': 'seconds_in_step > 5', 'end': 'done, no retreat'}]}", out f);
                Check(without != null && BattleGarrison.Not(without) == null, "battle-siege.no-retreat-there: one that only speaks of a retreat gives none (" + (without == null ? string.Join("; ", f) : BattleGarrison.Not(without)) + ")");
                foreach (string name in BattleWritten.OurNames.ToList()) Check(BattleGarrison.Not(BattleWritten.Ours(name)) == null, "battle-siege.no-retreat-there: our own \"" + name + "\" gives none");
            }
        }
    }
}
