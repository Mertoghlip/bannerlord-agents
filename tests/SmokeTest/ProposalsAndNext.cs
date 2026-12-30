using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The entries lieutenant.proposal-whole and lieutenant.refused-next (ontology/contracts/proposals.md), written from the entries and the contract alone: that the list of a proposal
        /// shows each order whole, and that a next order refused at once is told like any order of the answer. On the game's own types, bare, in an application domain of its own that finds
        /// the game's DLLs in the install (read only, no game started), as GarrisonWhoOrdersChecks does.
        /// </summary>
        private static void ProposalsAndNextChecks(string channel)
        {
            AppDomain own = AppDomain.CreateDomain("what a proposal shows", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (ProposalsAndNextBench)own.CreateInstanceAndUnwrap(typeof(ProposalsAndNextBench).Assembly.FullName, typeof(ProposalsAndNextBench).FullName);
                foreach (string line in bench.Run(Path.Combine(channel, "proposals-and-next-test"))) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    /// <summary>What a proposal shows and what is told of next orders, in a domain that has the game's DLLs. Each line it returns is a check: "+" or "-", then its words.</summary>
    internal sealed partial class ProposalsAndNextBench : MarshalByRefObject
    {
        private readonly List<string> _lines = new List<string>();

        public string[] Run(string dir)
        {
            InstalledGame.Find();
            return Checks(dir);
        }

        private string[] Checks(string dir)
        {
            try { new Walk(dir, Check).Run(); }
            catch (Exception e) { Check(false, "contract: proposals could not be tried on the game's own types: " + e.ToString().Replace("\r\n", " | ")); }
            return _lines.ToArray();
        }

        private void Check(bool ok, string what) => _lines.Add((ok ? "+" : "-") + what);

        private sealed partial class Walk : LieutenantWorld
        {
            public Walk(string dir, Action<bool, string> check) : base(dir, check) { }

            public void Run()
            {
                Bridge.CampaignId = "proposals-and-next";
                World();
                // two of them have names; the others go by their ids
                Named(Of("lord_girion"), "Girion");
                Settlement castle = Settlement.Find("castle_mine");
                Put(castle, "Party", Bare<PartyBase>());   // the game looks for a name there first
                Named(castle, "Dale Keep");
                Part(TheList);
                Part(EachFact);
                Part(WhatComesNext);
                Part(WhatCantBeGiven);
                Part(EveryKind);
                Part(TheOthers);
                Part(Garrisons);
                Part(PartyAi);
                Part(NothingMissing);
                Part(AfterALoad);
                Part(MadeWhenRead);
                Part(FirstLoad);
                Part(CountsAsAnOrder);
                Part(CantBeRead);
                Part(WhileTheClockStands);
                Part(ToldOnce);
                Part(ApprovedMeanwhile);
                Part(InTheSameCall);
                Part(RefusedLater);
            }

            /// <summary>Gives him or it a name, in the game's own kind of text.</summary>
            private static void Named(object of, string name)
            {
                FieldInfo f = Field(of.GetType(), "_name");
                f.SetValue(of, Activator.CreateInstance(f.FieldType, name, null));
            }

            // ---------- lieutenant.proposal-whole ----------

            private const string Mark = "won't be given";

            /// <summary>My lieutenant proposes these orders: the list as I read it. Then I decline.</summary>
            private string Read(params string[] orders)
            {
                Answer(Say("What would you do?"), Proposes(orders));
                Clock();
                string words = Lieutenant.ProposalWords();
                Lieutenant.Decline();
                Quiet();
                return words;
            }

            /// <summary>The line of one order that it proposes alone.</summary>
            private string Line(string order)
            {
                string[] lines = Read(order).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
                return lines.Length == 2 ? lines[1] : "(" + (lines.Length - 1) + " lines: " + string.Join(" / ", lines) + ")";
            }

            /// <summary>Which of these facts are not in the text. A number counts only when it stands there whole.</summary>
            private static List<string> Missing(string text, params string[] facts)
                => facts.Where(f => !(char.IsDigit(f[0]) ? Regex.IsMatch(text, @"(?<![\d.,])" + Regex.Escape(f) + @"(?!\d|[.,]\d)") : text.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();

            private void Shows(string what, string order, params string[] facts)
            {
                string line = Line(order);
                List<string> missing = Missing(line, facts);
                _check(missing.Count == 0 && !line.Contains(Mark), "lieutenant.proposal-whole: " + what + (missing.Count > 0 ? ": not shown: " + string.Join(", ", missing) : "") + " (" + line + ")");
            }

            private void TheList()
            {
                _check(string.IsNullOrEmpty(Lieutenant.ProposalWords()), "contract: nothing waits: the list is empty (\"" + Lieutenant.ProposalWords() + "\")");
                string words = Read(Gift("lord_girion", "lord_beorn", 60000), Then(Goto("lord_beorn"), Goto("lord_beorn")), "{\"do\": \"garrison_template\", \"name\": \"front\", \"set\": {\"max_size\": 300}}");
                string[] lines = words.Replace("\r", "").Split('\n');
                _check(lines[0] == "Waiting for your answer:" && lines.Length == 4 && lines.Skip(1).All(l => l.StartsWith("- ", StringComparison.Ordinal)), "contract: the heading, then one line for each order, a next order in the line of its own (" + words.Replace("\n", " / ") + ")");
                _check(string.IsNullOrEmpty(Lieutenant.ProposalWords()), "contract: declined, it is empty again (\"" + Lieutenant.ProposalWords() + "\")");
            }

            private void EachFact()
            {
                Shows("a gift between two lords: who, to whom, how much, and what he keeps", "{\"lord\": \"lord_girion\", \"do\": \"gift\", \"target\": \"lord_beorn\", \"amount\": 60000, \"keep\": 20000}", "Girion", "gift", "lord_beorn", "60,000", "keep", "20,000");
                Shows("numbers written under \"settings\" as well", "{\"lord\": \"lord_girion\", \"do\": \"gift\", \"target\": \"lord_beorn\", \"settings\": {\"amount\": 1234567, \"keep\": 999}}", "1,234,567", "keep", "999");
                Shows("an army: who gathers it, where, with whom and how long he waits", "{\"lord\": \"lord_girion\", \"do\": \"gather\", \"at\": \"castle_mine\", \"lords\": [\"lord_beorn\", \"lord_nobody\"], \"wait_hours\": 72}",
                      "Girion", "gather", "Dale Keep", "lord_beorn", "lord_nobody", "wait hours", "72");
                Shows("every holding he is to go through", "{\"lord\": \"lord_girion\", \"do\": \"defend\", \"at\": \"castle_mine\", \"places\": [\"castle_mine\", \"castle_far\"]}", "defend", "Dale Keep", "castle_far");
                Shows("against whom", "{\"lord\": \"lord_beorn\", \"do\": \"engage\", \"target\": \"lord_gothmog\", \"give_up_odds\": 2.5}", "lord_beorn", "engage", "lord_gothmog", "give up odds", "2.5");
                Shows("a lord to shadow, and a holding written beside him", "{\"lord\": \"lord_beorn\", \"do\": \"shadow\", \"at\": \"castle_mine\", \"target\": \"lord_gothmog\", \"report_hours\": 6}", "Dale Keep", "lord_gothmog", "report hours", "6");
                Shows("one the game doesn't know goes by its id, a lord as a holding", "{\"lord\": \"lord_nobody\", \"do\": \"goto\", \"at\": \"castle_nowhere\", \"target\": \"lord_noone\"}", "lord_nobody", "goto", "castle_nowhere", "lord_noone");
                Shows("cohesion for an army", Boost("lord_girion"), "Girion", "boost", "cohesion", "5");
                Shows("who is added to an army", "{\"lord\": \"lord_girion\", \"do\": \"add\", \"lords\": [\"lord_beorn\"]}", "Girion", "add", "lord_beorn");
                Shows("who is let go of one", "{\"lord\": \"lord_girion\", \"do\": \"release\", \"lords\": [\"lord_beorn\"]}", "Girion", "release", "lord_beorn");
                Shows("a wage cap", "{\"lord\": \"lord_girion\", \"do\": \"wages\", \"cap\": 3000}", "Girion", "wages", "cap", "3,000");
                Shows("no wage cap", "{\"lord\": \"lord_girion\", \"do\": \"wages\", \"target\": \"none\"}", "Girion", "wages", "none");
                Shows("my own army: where, and whom I call", "{\"do\": \"my_army\", \"at\": \"castle_mine\", \"lords\": [\"lord_girion\", \"lord_beorn\"]}", "Dale Keep", "Girion", "lord_beorn");
                Shows("gold of my own", "{\"lord\": \"ruler\", \"do\": \"gift\", \"target\": \"lord_girion\", \"amount\": 25000, \"keep\": 40000}", "Girion", "25,000", "40,000");
                Shows("a garrison's template", "{\"do\": \"garrison_template\", \"name\": \"front\", \"set\": {\"max_size\": 300}}", "front", "300");
                Shows("a guard party", "{\"do\": \"garrison_party\", \"at\": \"castle_mine\", \"party\": \"guards\", \"action\": \"out\", \"men\": 50}", "Dale Keep", "guards", "50");
                Shows("an order for Party AI Controls", "{\"lord\": \"lord_girion\", \"do\": \"party_ai\", \"order\": {\"do\": \"patrol\", \"at\": \"castle_mine\"}, \"queue\": [{\"do\": \"visit\", \"at\": \"castle_far\"}]}", "Girion", "patrol", "Dale Keep", "visit", "castle_far");
                Keeps("ride_and_rest");
                string own = Line("{\"lord\": \"lord_girion\", \"do\": \"ride_and_rest\", \"at\": \"castle_mine\", \"danger_hours\": 0}");
                _check(Missing(own, "ride and rest", "danger hours", "0").Count == 0 && !own.Contains("_"), "contract: an underscore in the name of an order or of a number is shown as a space (" + own + ")");

                // this computer may write its numbers in another way
                CultureInfo here = Thread.CurrentThread.CurrentCulture;
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                try { Shows("the same numbers on a computer set to German", "{\"lord\": \"lord_girion\", \"do\": \"gift\", \"target\": \"lord_beorn\", \"amount\": 60000, \"keep\": 1500, \"then\": {\"do\": \"engage\", \"target\": \"lord_gothmog\", \"give_up_odds\": 2.5}}", "60,000", "2.5", "1,500"); }
                finally { Thread.CurrentThread.CurrentCulture = here; }
            }

            /// <summary>The line cut before each "then": his order, and each that comes next.</summary>
            private static string[] Steps(string line) => Regex.Split(line, @"\bthen\b");

            private void WhatComesNext()
            {
                string line = Line("{\"lord\": \"lord_girion\", \"do\": \"gift\", \"target\": \"lord_beorn\", \"amount\": 700, \"then\": {\"do\": \"gift\", \"target\": \"lord_beorn\", \"amount\": 5000, \"then\": {\"do\": \"gather\", \"at\": \"castle_far\", \"lords\": [\"lord_beorn\", \"lord_nobody\"], "
                                   + "\"settings\": {\"wait_hours\": 36}, \"then\": {\"do\": \"besiege\", \"at\": \"castle_morgul\", \"relief_ratio\": 1.5}}}}");
                string[] steps = Steps(line);
                _check(steps.Length == 4, "lieutenant.proposal-whole: three orders come next, one after the other: all stand in his line, each after a \"then\" (" + line + ")");
                string[][] want = { new[] { "Girion", "gift", "700" }, new[] { "gift", "lord_beorn", "5,000" }, new[] { "gather", "castle_far", "lord_beorn", "lord_nobody", "wait hours", "36" }, new[] { "besiege", "castle_morgul", "relief ratio", "1.5" } };
                for (int i = 1; i < want.Length; i++)
                {
                    List<string> missing = steps.Length > i ? Missing(steps[i], want[i]) : want[i].ToList();
                    _check(missing.Count == 0, "lieutenant.proposal-whole: number " + i + " of them is shown whole, in its place" + (missing.Count > 0 ? ": not shown: " + string.Join(", ", missing) : "") + " (" + line + ")");
                }
                _check(!line.Contains(Mark), "lieutenant.proposal-whole: they can all be given, so none is marked (" + line + ")");
                line = Line(Then(Goto("lord_girion"), "{\"lord\": \"lord_beorn\", \"do\": \"goto\", \"at\": \"castle_far\"}"));
                steps = Steps(line);
                _check(steps.Length == 2 && Missing(steps[1], "lord_beorn", "goto", "castle_far").Count == 0, "contract: a next order that names another lord is shown as his (" + line + ")");
                // of several orders each keeps its own
                string[] lines = Read(Then(Goto("lord_girion"), "{\"do\": \"defend\", \"at\": \"castle_far\"}"), Goto("lord_beorn"), Then(Gift("lord_beorn", "lord_girion", 700), "{\"do\": \"goto\", \"at\": \"castle_far\"}")).Split('\n');
                _check(lines.Length == 4 && lines[1].Contains("defend") && lines[1].Contains("castle_far") && !Regex.IsMatch(lines[2], @"\bthen\b") && lines[3].Contains("castle_far") && lines[3].Contains("700"), "lieutenant.proposal-whole: of several orders each has what comes next in its own line (" + string.Join(" / ", lines) + ")");
            }

            private static string After(string first) => Then(first, "{\"do\": \"goto\", \"at\": \"castle_far\"}");

            /// <summary>The mark, and beside it a reason: some words of its own.</summary>
            private static bool Marked(string step)
            {
                Match m = Regex.Match(step, @"[^()]*" + Mark + @"[^()]*(\([^()]*\))?");
                return m.Success && Regex.Matches(m.Value.Replace(Mark, ""), @"[A-Za-z']{2,}").Count >= 3;
            }

            /// <summary>The orders that take no next one after them; from the eighth on, those for garrisons and buildings.</summary>
            private static readonly (string what, string order)[] TakesNone =
            {
                ("free", "{\"lord\": \"lord_girion\", \"do\": \"free\"}"), ("wages", "{\"lord\": \"lord_girion\", \"do\": \"wages\", \"cap\": 3000}"), ("adjust", "{\"lord\": \"lord_girion\", \"do\": \"adjust\", \"relief_ratio\": 2}"),
                ("party_ai", "{\"lord\": \"lord_girion\", \"do\": \"party_ai\", \"order\": {\"do\": \"patrol\", \"at\": \"castle_mine\"}}"), ("my_army", "{\"do\": \"my_army\", \"lords\": [\"lord_girion\"]}"),
                ("release without lords", "{\"lord\": \"lord_girion\", \"do\": \"release\"}"), ("a gift from my own purse", Gift("ruler", "lord_girion", 25000)), ("a garrison's template", "{\"do\": \"garrison_template\", \"name\": \"front\", \"set\": {\"max_size\": 300}}"),
                ("the garrisons' defaults", "{\"do\": \"garrison_defaults\", \"vassals\": \"front\"}"), ("a garrison's plan", "{\"do\": \"garrison_plan\", \"at\": \"castle_mine\", \"set\": {\"max_size\": 300}}"),
                ("a guard party", "{\"do\": \"garrison_party\", \"at\": \"castle_mine\", \"party\": \"guards\", \"action\": \"out\", \"men\": 50}"), ("what is built", "{\"do\": \"projects\", \"at\": \"castle_mine\", \"queue\": []}")
            };

            /// <summary>The orders that are done the moment they are given.</summary>
            private static readonly (string what, string order)[] DoneAtOnce =
            {
                ("a gift between lords", Gift("lord_girion", "lord_beorn", 500)), ("disband", "{\"lord\": \"lord_girion\", \"do\": \"disband\"}"), ("boost", Boost("lord_girion")), ("add", "{\"lord\": \"lord_girion\", \"do\": \"add\", \"lords\": [\"lord_beorn\"]}"),
                ("release with lords", "{\"lord\": \"lord_girion\", \"do\": \"release\", \"lords\": [\"lord_beorn\"]}")
            };

            /// <summary>Next orders of every kind but those for garrisons and buildings, each with what of it must show; and which of them may follow an order that keeps its lord busy.</summary>
            private static readonly (string what, string order, string[] facts)[] AnyKind =
            {
                ("a guard", "{\"do\": \"defend\", \"at\": \"castle_far\"}", new[] { "defend", "castle_far" }), ("a siege", "{\"do\": \"besiege\", \"at\": \"castle_morgul\", \"relief_ratio\": 1.5}", new[] { "besiege", "castle_morgul", "1.5" }),
                ("an army to gather", "{\"do\": \"gather\", \"at\": \"castle_far\", \"lords\": [\"lord_beorn\"]}", new[] { "gather", "castle_far", "lord_beorn" }), ("free", "{\"do\": \"free\"}", new[] { "free" }), ("disband", "{\"do\": \"disband\"}", new[] { "disband" }),
                ("a gift", "{\"do\": \"gift\", \"target\": \"lord_beorn\", \"amount\": 5000}", new[] { "gift", "lord_beorn", "5,000" }), ("wages", "{\"do\": \"wages\", \"cap\": 3000}", new[] { "wages", "3,000" }), ("boost", "{\"do\": \"boost\", \"cohesion\": 5}", new[] { "boost", "5" }),
                ("add", "{\"do\": \"add\", \"lords\": [\"lord_beorn\"]}", new[] { "add", "lord_beorn" }), ("release with lords", "{\"do\": \"release\", \"lords\": [\"lord_beorn\"]}", new[] { "release", "lord_beorn" }), ("release without lords", "{\"do\": \"release\"}", new[] { "release" }),
                ("adjust", "{\"do\": \"adjust\", \"relief_ratio\": 1.5}", new[] { "adjust", "1.5" }),
                ("an order for Party AI Controls", "{\"do\": \"party_ai\", \"order\": {\"do\": \"patrol\", \"at\": \"castle_far\"}}", new[] { "patrol", "castle_far" }), ("my own army", "{\"do\": \"my_army\", \"lords\": [\"lord_beorn\"]}", new[] { "lord_beorn" })
            };
            private static readonly string[] MayFollowBusy = { "a guard", "a siege", "an army to gather", "free", "disband" };

            /// <summary>An order of my lieutenant's own, as it writes one in the "tools" of its answer.</summary>
            private static string Tool(string name, bool keep) => "{\"name\": \"" + name + "\", \"keep\": " + (keep ? "true" : "false") + ", \"definition\": {\"about\": \"patrols around its holding\", \"takes\": {\"at\": \"own_fort: the holding\"}, \"start\": \"a\", \"states\": {\"a\": {\"do\": \"patrol at\"}}}}";

            /// <summary>It writes an order of its own and keeps it.</summary>
            private void Keeps(string name)
            {
                Answer(Say("Write that down as an order of your own."), "\"carry_out\": true, \"tools\": [" + Tool(name, true) + "]");
                Clock();
                Heard();
                if (!OwnLibrary.Names("player_k").Contains(name)) _check(false, "contract: an order of its own is kept (" + string.Join(" / ", Lines("lieutenant").Split('\n').Where(l => l.Contains(name))) + ")");
            }

            /// <summary>The line of one order in a proposal that holds more besides.</summary>
            private string OwnLine(string more, string order)
            {
                Answer(Say("What would you do?"), Proposes(order) + ", " + more);
                Clock();
                string words = Lieutenant.ProposalWords();
                Lieutenant.Decline();
                Quiet();
                return words.Split('\n').FirstOrDefault(l => l.StartsWith("- Girion", StringComparison.Ordinal)) ?? "(" + words.Replace("\n", " / ") + ")";
            }

            private void WhatCantBeGiven()
            {
                foreach (var (what, order) in TakesNone)
                {
                    string line = Line(After(order)), step = Steps(line).Last();
                    _check(Missing(step, "goto", "castle_far").Count == 0 && Marked(step), "lieutenant.proposal-whole: " + what + " takes no next order: the one written after it is shown, marked, with the reason (" + line + ")");
                }
                foreach (var (what, order) in DoneAtOnce.Concat(new[] { ("defend", "{\"lord\": \"lord_girion\", \"do\": \"defend\", \"at\": \"castle_mine\"}") }))
                {
                    string line = Line(After(order));
                    _check(Missing(Steps(line).Last(), "goto", "castle_far").Count == 0 && !line.Contains(Mark), "lieutenant.proposal-whole: " + what + " takes a next order: it is shown without a mark (" + line + ")");
                }
                // an order for a garrison or a building is never what a lord does next (plans.orders-alone)
                foreach (var (what, order) in TakesNone.Skip(7))
                {
                    string line = Line(Then(Goto("lord_girion"), order)), step = Steps(line).Skip(1).FirstOrDefault() ?? "";
                    _check(Missing(step, order.Contains("castle_mine") ? "Dale Keep" : "front").Count == 0 && Marked(step), "lieutenant.proposal-whole: " + what + " as what he does next can't be given: shown, marked, with the reason (" + line + ")");
                }
                // what may follow an order that keeps its lord busy, and one that is done at once
                foreach (var (what, order, facts) in AnyKind)
                {
                    bool busy = MayFollowBusy.Contains(what);
                    string line = Line(Then(Goto("lord_girion"), order)), step = Steps(line).Skip(1).FirstOrDefault() ?? "";
                    _check(Missing(step, facts).Count == 0 && (busy ? !line.Contains(Mark) : Marked(step)), "lieutenant.proposal-whole: a ride, and next " + what + ": " + (busy ? "shown without a mark" : "it can't follow, so it is shown and marked, with the reason") + " (" + line + ")");
                    line = Line(Then(Gift("lord_girion", "lord_beorn", 700), order));
                    step = Steps(line).Skip(1).FirstOrDefault() ?? "";
                    _check(Missing(step, facts).Count == 0 && !line.Contains(Mark), "lieutenant.proposal-whole: a gift, and next " + what + ": it can follow, so it isn't marked (" + line + ")");
                }
                foreach (var (what, order) in DoneAtOnce)
                {
                    string wages = Line(Then(order, "{\"do\": \"wages\", \"cap\": 3000}")), queue = Line(Then(order, "{\"do\": \"projects\", \"at\": \"castle_mine\", \"queue\": []}"));
                    _check(!wages.Contains(Mark) && Missing(wages, "3,000").Count == 0 && Marked(Steps(queue).Last()), "lieutenant.proposal-whole: " + what + " is done at once: wages can follow it, what is built can't (" + wages + " / " + queue + ")");
                }
                // the first link that can't come next is marked, and it alone
                string deep = Line(Then(Gift("lord_girion", "lord_beorn", 700), After("{\"do\": \"wages\", \"cap\": 3000}")));
                string[] steps = Steps(deep);
                _check(steps.Length == 3 && !steps[1].Contains(Mark) && Missing(steps[1], "3,000").Count == 0 && Marked(steps[2]), "lieutenant.proposal-whole: after a gift his wages can come next, but nothing after them: only that is marked (" + deep + ")");
                foreach (string cant in new[] { "{\"do\": \"wages\", \"cap\": 3000}", "{\"do\": \"garrison_template\", \"name\": \"front\", \"set\": {\"max_size\": 3000}}", Unknown })
                {
                    deep = Line(Then(Goto("lord_girion"), After(cant)));
                    steps = Steps(deep);
                    _check(steps.Length == 3 && Marked(steps[1]) && Missing(steps[2], "castle_far").Count == 0 && !steps[2].Contains(Mark), "lieutenant.proposal-whole: a ride, next " + Verb(cant) + ", and an order after it: the mark stands behind the second, and what was to follow still stands there, without one (" + deep + ")");
                }
                // a name nobody knows, and one that is his own
                foreach (string first in new[] { Goto("lord_girion"), Gift("lord_girion", "lord_beorn", 700) })
                {
                    string line = Line(Then(first, Unknown));
                    _check(Marked(Steps(line).Last()) && Missing(line, "no such order").Count == 0, "lieutenant.proposal-whole: an order nobody knows can't come next, after " + Verb(first) + " neither: marked, with the reason (" + line + ")");
                }
                string brought = OwnLine("\"tools\": [" + Tool("ride_and_look", false) + "]", Then(Goto("lord_girion"), "{\"do\": \"ride_and_look\", \"at\": \"castle_far\"}"));
                _check(Missing(brought, "ride and look", "castle_far").Count == 0 && !brought.Contains(Mark), "lieutenant.proposal-whole: one the same answer brings along can come next: no mark (" + brought + ")");
                string before = Line(Then(Goto("lord_girion"), "{\"do\": \"watch_and_wait\", \"at\": \"castle_far\"}"));
                Keeps("watch_and_wait");
                string after = Line(Then(Goto("lord_girion"), "{\"do\": \"watch_and_wait\", \"at\": \"castle_far\"}"));
                _check(before.Contains(Mark) && Missing(after, "watch and wait", "castle_far").Count == 0 && !after.Contains(Mark), "lieutenant.proposal-whole: one it keeps can come next once it is kept, and not before (" + before + " / " + after + ")");
                string behind = Line(Then("{\"lord\": \"lord_girion\", \"do\": \"watch_and_wait\", \"at\": \"castle_mine\"}", Gift("lord_girion", "lord_beorn", 700)));
                _check(Marked(Steps(behind).Last()), "lieutenant.proposal-whole: an order of its own keeps the lord busy: a gift can't follow it (" + behind + ")");
                foreach (var (what, next) in Unreadable)
                {
                    string line = Line(Then(Goto("lord_girion"), next));
                    _check(line.Contains("Dale Keep") && Steps(line).Length > 1 && Marked(line.Substring(Steps(line)[0].Length)), "lieutenant.proposal-whole: " + what + " as what he does next can't be read, so it can't be given: marked, with the reason (" + line + ")");
                }
                foreach (string empty in Empty)
                {
                    string line = Line(Then(Goto("lord_girion"), empty));
                    _check(line.Contains("Dale Keep") && Steps(line).Length == 1 && !line.Contains(Mark), "contract: an empty \"then\", " + empty + ", is none: nothing of it in the list (" + line + ")");
                }
                string capitals = Line(After("{\"lord\": \"lord_girion\", \"do\": \" Wages \", \"cap\": 3000}"));
                _check(Marked(Steps(capitals).Last()), "lieutenant.proposal-whole: so it is with the order's name in capitals (" + capitals + ")");
            }

            /// <summary>A proposal kept with a save from before this rule, with its short list: loaded, its list is whole.</summary>
            private void AfterALoad()
            {
                string[] orders =
                {
                    "{\"lord\": \"lord_girion\", \"do\": \"gift\", \"target\": \"lord_beorn\", \"amount\": 60000, \"then\": {\"do\": \"goto\", \"at\": \"castle_far\"}}", "{\"lord\": \"lord_beorn\", \"do\": \"wages\", \"cap\": 3000, \"then\": {\"do\": \"goto\", \"at\": \"castle_mine\"}}"
                };
                string fresh = Read(orders), kept = Bridge.CampaignId;
                Bridge.CampaignId = "proposals-kept";
                try
                {
                    string talk = Path.Combine(Paths.Data(Bridge.CampaignId), "lieutenant");
                    Directory.CreateDirectory(talk);
                    var line = new JObject { ["load"] = "LA", ["h"] = 10, ["k"] = "proposal", ["n"] = 5, ["t"] = "- Girion: gift lord_beorn\n- lord_beorn: wages", ["say"] = "Shall I?", ["o"] = JArray.Parse("[" + string.Join(", ", orders) + "]") };
                    File.WriteAllLines(Path.Combine(talk, "chat.jsonl"), new[] { line.ToString(Newtonsoft.Json.Formatting.None) });
                    Lieutenant.Reset();
                    Lieutenant.Restore(new History { Load = "LB", Save = "a save", Found = "marked", Before = new List<HistoryStep> { new HistoryStep { Load = "LA", Until = 12.5 } } });
                    string words = Lieutenant.ProposalWords();
                    _check(words == fresh && fresh.Contains("60,000") && fresh.Contains("castle_far") && fresh.Contains(Mark), "lieutenant.proposal-whole: a proposal that waits in an older save shows its orders whole once it is loaded, as if it were made now ("
                           + words.Replace("\n", " / ") + (words == fresh ? "" : "; made now: " + fresh.Replace("\n", " / ")) + ")");
                }
                finally { Bridge.CampaignId = kept; }
            }

            // ---------- lieutenant.refused-next ----------

            /// <summary>What can't be read as a next order, and what is none at all.</summary>
            private static readonly (string what, string next)[] Unreadable = { ("a list", "[{\"do\": \"rest\"}]"), ("a plain word", "\"rest\""), ("an order whose name isn't a word", "{\"do\": [\"rest\"]}") };
            private static readonly string[] Empty = { "{}", "[]", "\"\"", "null" };

            /// <summary>One that can't come next at all, for nobody knows it; and one that could, but that the game refuses when its turn comes.</summary>
            private const string Unknown = "{\"do\": \"no_such_order\"}";
            private static readonly string Nobodys = Gift("lord_girion", "lord_nobody", 500);

            /// <summary>What it is told: of how many orders, in the answer to which message, and all its words.</summary>
            private static (int of, int message, string words) Told(JObject chat)
            {
                Match m = Regex.Match(Refused(chat).FirstOrDefault() ?? "", @"^Of the (\d+) orders? in your answer to message #(\d+)");
                return m.Success ? (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), Words(chat)) : (0, 0, Words(chat));
            }

            private void Counts(string what, int of, string[] orders, params string[] named)
            {
                Fresh();
                int n = Asked(orders);
                JObject woken = Heard();
                (int all, int message, string words) = Told(woken);
                List<string> missing = named.Where(f => words.Replace('_', ' ').IndexOf(f.Replace('_', ' '), StringComparison.OrdinalIgnoreCase) < 0).ToList();
                _check((string)woken?["kind"] == "watch" && all == of && message == n && missing.Count == 0, "lieutenant.refused-next: " + what + ": it is woken and told of " + of + " orders, the refused one among them" + (missing.Count > 0 ? "; not named: " + string.Join(", ", missing) : "") + " (" + Seen(woken) + ")");
            }

            private void CountsAsAnOrder()
            {
                int had = Of("lord_beorn").Gold;
                Counts("a gift, and next an order nobody knows", 2, new[] { Then(Gift("lord_girion", "lord_beorn", 1000), Unknown) }, "no_such_order");
                _check(Of("lord_beorn").Gold == had + 1000, "lieutenant.refused-next: the gift itself is made (" + (Of("lord_beorn").Gold - had) + ")");
                Counts("a gift, and next one to a lord nobody knows", 2, new[] { Then(Gift("lord_girion", "lord_beorn", 1000), Gift("lord_girion", "lord_nobody", 500)) }, "lord_nobody");
                Counts("cohesion for an army, and next a gift to a lord nobody knows", 2, new[] { Then(Boost("lord_girion"), Nobodys) }, "lord_nobody");
                Counts("two gifts, one after the other, and next one to a lord nobody knows", 2, new[] { Then(Gift("lord_girion", "lord_beorn", 1000), Then(Gift("lord_girion", "lord_beorn", 500), Nobodys)) }, "lord_nobody");
                Counts("one freed, which takes no next order", 2, new[] { After("{\"lord\": \"lord_girion\", \"do\": \"free\"}") }, "goto");
                Counts("one released, which without lords takes none either", 2, new[] { After("{\"lord\": \"lord_girion\", \"do\": \"release\"}") }, "goto");
                Counts("a gift from my own purse, which takes none", 2, new[] { After(Gift("ruler", "lord_girion", 1000)) }, "goto");
                Counts("a garrison's template, which takes none", 2, new[] { After("{\"do\": \"garrison_template\", \"name\": \"front\", \"set\": {\"max_size\": 300}}") }, "goto");
                Counts("a gift, and next a garrison's template", 2, new[] { Then(Gift("lord_girion", "lord_beorn", 1000), "{\"do\": \"garrison_template\", \"name\": \"front\", \"set\": {\"max_size\": 300}}") }, "garrison");
                Counts("three orders, two of them with a next one that is refused", 5, new[] { Then(Gift("lord_girion", "lord_beorn", 1000), Unknown), Gift("lord_beorn", "lord_girion", 200), After("{\"lord\": \"lord_girion\", \"do\": \"free\"}") }, "no_such_order", "goto");
                // one that starts isn't counted beside the order it belongs to, nor one that never had its turn
                Counts("a gift whose next one is made, and one to a lord nobody knows", 2, new[] { Then(Gift("lord_girion", "lord_beorn", 1000), Gift("lord_girion", "lord_beorn", 500)), Gift("lord_beorn", "lord_nobody", 300) }, "lord_nobody");
                Counts("a gift that can't be made, so its next order never had its turn", 1, new[] { Then(Gift("lord_girion", "lord_nobody", 1000), Gift("lord_girion", "lord_noone", 500)) }, "lord_nobody");
                Counts("a gift that can't be made, and next an order nobody knows, refused before the gift had its turn", 2, new[] { Then(Gift("lord_girion", "lord_nobody", 1000), Unknown) }, "lord_nobody", "no_such_order");
                // as proposed, so given
                Fresh();
                int n = Say("What would you do?");
                Answer(n, Proposes(After("{\"lord\": \"lord_girion\", \"do\": \"free\"}")));
                Clock();
                JObject early = Letter();
                Lieutenant.Approve();
                Clock();
                JObject woken = Heard();
                _check(early == null && Told(woken).of == 2, "lieutenant.refused-next: approved with the button, it is told in the same way, and not before (" + Seen(early) + "; " + Seen(woken) + ")");
            }

            /// <summary>The line that refuses the next order written in order number i of the answer, whatever it was (null: none).</summary>
            private static string RefusedLine(List<string> lines, int i = 1) => lines.FirstOrDefault(l => l.Contains("then order " + i + " (") && l.Contains(": REFUSED."));

            private void CantBeRead()
            {
                foreach (var (what, next) in Unreadable)
                {
                    Fresh();
                    int beorn = Of("lord_beorn").Gold, girion = Of("lord_girion").Gold, n = Say("Do that.");
                    NewLines("lieutenant");
                    Answer(n, Gives(Then(Gift("lord_girion", "lord_beorn", 1000), next), Gift("lord_beorn", "lord_girion", 200), "{\"do\": \"projects\", \"at\": \"castle_mine\", \"queue\": []}") + ", \"letters\": [{\"to\": \"rohan\", \"text\": \"Hold.\"}]");
                    List<string> lines = NewLines("lieutenant");
                    JObject early = Letter();
                    _check(RefusedLine(lines) != null && Lieutenant.WaitingOrders > 0 && early == null, "lieutenant.refused-next: a gift, and next " + what + ", which can't be read: refused while the clock still stands, and not told yet (" + (lines.Count > 0 ? string.Join(" / ", lines) : "no line") + "; " + Seen(early) + ")");
                    Clock();
                    _check(Of("lord_beorn").Gold == beorn + 800 && Of("lord_girion").Gold == girion - 800 && _mine.BuildingsInProgress.Count == 0 && NewLines("lieutenant").Any(l => l.Contains("letter 1 (to rohan)")),
                           "lieutenant.refused-next: the gift it was written in is made all the same, and all else in the answer goes its way, the letter too (" + (Of("lord_beorn").Gold - beorn) + " more with Beorn, " + _mine.BuildingsInProgress.Count + " building queued)");
                    JObject woken = Heard();
                    _check(Told(woken).message == n && Refused(woken).Count > 0, "lieutenant.refused-next: and it is told of it then (" + Seen(woken) + ")");

                    Fresh();
                    n = Asked(Then(Gift("lord_girion", "lord_beorn", 1000), next), Gift("lord_beorn", "lord_girion", 200));
                    woken = Heard();
                    _check(Told(woken).of == 3 && Told(woken).message == n, "lieutenant.refused-next: " + what + " as a next order counts as an order of the answer, beside its two (" + Seen(woken) + ")");

                    List<AgentChannel.AgentOrder> given = Given(out lines, Then(Goto("lord_girion"), next));
                    _check(given.Count == 1 && given[0].Do == "goto" && given[0].Then == null && RefusedLine(lines) != null, "lieutenant.refused-next: he is to ride, and next " + what + ": he rides, with nothing after it (" + Shown(given) + "; " + string.Join(" / ", lines) + ")");
                    given = Given(out lines, Goto("lord_beorn"), Then(Goto("lord_girion"), Then("{\"do\": \"defend\", \"at\": \"castle_mine\"}", next)));
                    _check(given.Count == 2 && (string)given[1].Then?["do"] == "defend" && !(given[1].Then["then"] is JObject) && RefusedLine(lines, 2) != null, "lieutenant.refused-next: further down the line it is refused at once too, and what comes before it stays (" + Shown(given) + "; " + string.Join(" / ", lines) + ")");
                }
                foreach (string empty in Empty)
                {
                    Fresh();
                    int beorn = Of("lord_beorn").Gold;
                    NewLines("lieutenant");
                    Asked(Then(Gift("lord_girion", "lord_beorn", 1000), empty));
                    JObject more = Heard();
                    List<string> lines = NewLines("lieutenant");
                    _check(more == null && Of("lord_beorn").Gold == beorn + 1000 && !lines.Any(l => l.Contains("REFUSED")), "contract: an empty \"then\", " + empty + ", is none: the gift is made and nothing is refused (" + Seen(more) + "; " + string.Join(" / ", lines) + ")");
                }
            }

            /// <summary>What follows an order that takes none is refused as the answer is carried out, whatever becomes of that order.</summary>
            private void WhileTheClockStands()
            {
                foreach (var (what, order) in TakesNone)
                {
                    List<AgentChannel.AgentOrder> given = Given(out List<string> lines, After(order));
                    string line = RefusedLine(lines);
                    _check(given.Count == 1 && given[0].Do == Verb(order) && line != null && line.Contains("goto"), "lieutenant.refused-next: " + what + " takes no next order: the one after it is refused while the clock still stands, and the order itself is given (" + Shown(given) + "; "
                           + (lines.Count > 0 ? string.Join(" / ", lines) : "no line") + ")");
                }
                // what can't follow, though his order takes a next one
                foreach (var (what, order, facts) in AnyKind)
                {
                    bool busy = MayFollowBusy.Contains(what);
                    List<AgentChannel.AgentOrder> given = Given(out List<string> lines, Then(Goto("lord_girion"), order));
                    string line = RefusedLine(lines);
                    _check(given.Count == 1 && given[0].Do == "goto" && (busy ? (string)given[0].Then?["do"] == Verb(order) && line == null : given[0].Then == null && line != null && line.Contains(Verb(order))),
                           "lieutenant.refused-next: a ride, and next " + what + ": " + (busy ? "it goes with his order" : "refused while the clock still stands, and he rides with nothing after it") + " (" + Shown(given) + "; " + string.Join(" / ", lines) + ")");
                    given = Given(out lines, Then(Gift("lord_girion", "lord_beorn", 700), order));
                    _check(given.Count == 1 && (string)given[0].Then?["do"] == Verb(order) && RefusedLine(lines) == null, "lieutenant.refused-next: a gift, and next " + what + ": it goes with the gift (" + Shown(given) + "; " + string.Join(" / ", lines) + ")");
                }
                foreach (string first in new[] { Goto("lord_girion"), Gift("lord_girion", "lord_beorn", 700) })
                {
                    List<AgentChannel.AgentOrder> given = Given(out List<string> lines, Then(first, After(Unknown)));
                    _check(given.Count == 1 && given[0].Then == null && RefusedLine(lines)?.Contains("no_such_order") == true, "lieutenant.refused-next: " + Verb(first) + ", next an order nobody knows and a ride after that: refused at once with what follows it (" + Shown(given) + "; " + string.Join(" / ", lines) + ")");
                }
                foreach (var (what, first, next) in new[]
                {
                    ("a ride to nowhere", Goto("lord_girion"), "{\"do\": \"goto\"}"), ("a gift without its amount", Gift("lord_girion", "lord_beorn", 700), "{\"do\": \"gift\", \"target\": \"lord_beorn\"}"), ("a number its kind doesn't have", Goto("lord_girion"), "{\"do\": \"gather\", \"at\": \"castle_far\", \"lords\": [\"lord_beorn\"], \"no_such_number\": 5}"),
                    ("an army that calls nobody", Goto("lord_girion"), "{\"do\": \"gather\", \"at\": \"castle_far\"}"),
                    ("a gift from my own purse", Gift("lord_girion", "lord_beorn", 700), Gift("ruler", "lord_beorn", 500)), ("a gift from my own purse, after an army broke up", "{\"lord\": \"lord_girion\", \"do\": \"disband\"}", Gift("ruler", "lord_beorn", 500)),
                    ("an order nobody knows, named under \"order\"", Goto("lord_girion"), "{\"order\": \"no_such_order\"}"), ("wages after a ride, named under \"verb\"", Goto("lord_girion"), "{\"verb\": \"wages\", \"cap\": 3000}")
                })
                {
                    List<AgentChannel.AgentOrder> given = Given(out List<string> lines, Then(first, next));
                    _check(given.Count == 1 && given[0].Then == null && RefusedLine(lines) != null, "lieutenant.refused-next: " + what + " can't come next: refused while the clock still stands (" + Shown(given) + "; " + string.Join(" / ", lines) + ")");
                }
                foreach (var (what, next) in new[] { ("a number beyond its limits", "{\"do\": \"gather\", \"at\": \"castle_far\", \"lords\": [\"lord_beorn\"], \"wait_hours\": 500}"), ("a guard, named under \"order\"", "{\"order\": \"defend\", \"at\": \"castle_far\"}"), ("a guard, named under \"verb\"", "{\"verb\": \"defend\", \"at\": \"castle_far\"}") })
                {
                    List<AgentChannel.AgentOrder> given = Given(out List<string> lines, Then(Goto("lord_girion"), next));
                    _check(given.Count == 1 && given[0].Then != null && RefusedLine(lines) == null, "lieutenant.refused-next: " + what + " can come next: it goes with his order (" + Shown(given) + "; " + string.Join(" / ", lines) + ")");
                }
                Keeps("rest_a_while");
                List<AgentChannel.AgentOrder> own = Given(out List<string> said, Then(Goto("lord_girion"), "{\"do\": \"rest_a_while\", \"at\": \"castle_far\"}"));
                _check(own.Count == 1 && (string)own[0].Then?["do"] == "rest_a_while" && RefusedLine(said) == null, "lieutenant.refused-next: an order it keeps can come next (" + Shown(own) + "; " + string.Join(" / ", said) + ")");
                own = new List<AgentChannel.AgentOrder>();
                Lieutenant.GivenForTest = own.Add;
                try
                {
                    int n = Say("Do that.");
                    NewLines("lieutenant");
                    Answer(n, Gives(Then(Goto("lord_girion"), "{\"do\": \"look_about\", \"at\": \"castle_far\"}")) + ", \"tools\": [" + Tool("look_about", false) + "]");
                    said = NewLines("lieutenant");
                    Clock();
                }
                finally { Lieutenant.GivenForTest = null; }
                Heard();
                _check(own.Count == 1 && (string)own[0].Then?["do"] == "look_about" && RefusedLine(said) == null, "lieutenant.refused-next: so can one the same answer brings along (" + Shown(own) + "; " + string.Join(" / ", said) + ")");
                Counts("new numbers for a lord who holds no such order, and next a ride: both are refused", 2, new[] { After("{\"lord\": \"lord_girion\", \"do\": \"adjust\", \"relief_ratio\": 2}") }, "adjust", "goto");
                Counts("my own gold to a lord nobody knows, and next a ride: both are refused", 2, new[] { After(Gift("ruler", "lord_nobody", 1000)) }, "lord_nobody", "goto");
            }

            /// <summary>I approve what an answer proposes while its orders still wait: of each that is refused my lieutenant hears, once (lieutenant.refused).</summary>
            private void ApprovedMeanwhile()
            {
                string nobody = Gift("lord_girion", "lord_nobody", 1000), other = Gift("lord_beorn", "lord_girion", 200);
                foreach (var (what, orders, had, first) in new[]
                {
                    ("while both orders of the same answer still wait", new[] { nobody, other }, 0, "lord_nobody"),
                    ("when one order of the same answer is refused already and one still waits", new[] { nobody, other }, 1, "lord_nobody"),
                    ("while the clock stands, when a next order of the same answer was refused at once", new[] { After("{\"lord\": \"lord_girion\", \"do\": \"free\"}"), other }, 0, "goto"),
                    ("while the clock stands, when a garrison's template was refused as a next order of the same answer", new[] { Then(other, "{\"do\": \"garrison_template\", \"name\": \"front\", \"set\": {\"max_size\": 300}}") }, 0, "garrison")
                })
                {
                    Fresh();
                    int n = Say("Do that, and what else would you do?");
                    Answer(n, Gives(orders) + ", " + Proposes(Gift("lord_girion", "lord_beorn", 300), Gift("lord_girion", "lord_noone", 100)));
                    if (had > 0) { Background.DrainToMain(had); Quiet(); }
                    Lieutenant.Approve();
                    Quiet();
                    var heard = new List<JObject>();
                    for (int i = 0; i < 20; i++)
                    {
                        JObject l = Letter();
                        if (l != null) { heard.Add(l); Answer(Number(l)); }
                        else if (Lieutenant.WaitingOrders == 0 && Background.ToMain.IsEmpty) break;
                        Background.DrainToMain(1);
                    }
                    int Hears(string of) => heard.Count(l => Words(l).IndexOf(of, StringComparison.OrdinalIgnoreCase) >= 0);
                    _check(Hears(first) == 1 && Hears("lord_noone") == 1, "lieutenant.refused: I approve what an answer proposes " + what + ": my lieutenant hears of each refused order, once (" + (heard.Count > 0 ? string.Join("; ", heard.Select(Seen)) : "no message") + ")");
                }
            }

            private void ToldOnce()
            {
                int n = Say("Do that.");
                Answer(n, Gives(Then(Gift("lord_girion", "lord_beorn", 1000), Nobodys), Gift("lord_beorn", "lord_girion", 200)));
                var early = new List<string>();
                if (Letter() is JObject at0) early.Add(Seen(at0));
                for (int i = 0; i < 20 && Lieutenant.WaitingOrders > 1; i++) { Background.DrainToMain(1); if (Letter() is JObject l) early.Add(Seen(l)); }
                _check(early.Count == 0 && Lieutenant.WaitingOrders == 1, "lieutenant.refused-next: refused while another order of the answer still waits: not told yet (" + (early.Count > 0 ? string.Join("; ", early) : "no message") + ")");
                Clock();
                JObject woken = Letter();
                _check(Told(woken).of == 3 && Told(woken).message == n, "lieutenant.refused-next: told once all have had their turn (" + Seen(woken) + ")");
                if (woken != null) Answer(Number(woken));
                Clock();
                JObject more = Letter();
                Lieutenant.OnPlayerSays("Good.");
                JObject next = Letter();
                _check(more == null && Refused(next).Count == 0, "lieutenant.refused-next: and only once, neither again by itself nor with my next words (" + Seen(more) + "; " + Seen(next) + ")");
                if (next != null) Answer(Number(next));
                // all is carried out
                Asked(Then(Gift("lord_girion", "lord_beorn", 1000), Gift("lord_girion", "lord_beorn", 500)));
                more = Letter();
                _check(more == null, "lieutenant.refused-next: a next order that is carried out wakes nobody (" + Seen(more) + ")");
            }

            /// <summary>What whoever gives an order hears of it: its own fate, and each next order refused in the same call.</summary>
            private void InTheSameCall()
            {
                (string status, List<string> next) Give(string realm, string order)
                {
                    AgentChannel.AgentOrder a = AgentChannel.OrderFrom(JObject.Parse(order), null, 7, "poke-7.json");
                    a.Realm = realm;
                    string status = null;
                    var next = new List<string>();
                    Orders.FromAgent(a, (s, r) => status = s, x => next.Add(x?.ToString() ?? ""));
                    int now = next.Count;
                    Clock();
                    if (next.Count != now) next.Add("(" + (next.Count - now) + " came later)");
                    return (status, next);
                }
                foreach (var (what, realm, order, times) in new[]
                {
                    ("a gift, and next one to a lord nobody knows", "player_k", Then(Gift("lord_girion", "lord_beorn", 1000), Nobodys), 1),
                    ("cohesion, and next a gift to a lord nobody knows", "player_k", Then(Boost("lord_girion"), Nobodys), 1),
                    ("two gifts, and next one to a lord nobody knows", "player_k", Then(Gift("lord_girion", "lord_beorn", 1000), Then(Gift("lord_girion", "lord_beorn", 500), Nobodys)), 1),
                    ("one freed, which takes no next order", "player_k", After("{\"lord\": \"lord_girion\", \"do\": \"free\"}"), 1),
                    ("another realm's gift, and next an order nobody knows", "mordor", Then(Gift("lord_gothmog", "lord_shagrat", 1000), Unknown), 1),
                    ("another realm's gift, and next a template for my garrisons", "mordor", Then(Gift("lord_gothmog", "lord_shagrat", 1000), "{\"do\": \"garrison_template\", \"name\": \"front\", \"set\": {\"max_size\": 300}}"), 1),
                    ("a gift, and next another", "player_k", Then(Gift("lord_girion", "lord_beorn", 1000), Gift("lord_girion", "lord_beorn", 500)), 0),
                    ("a gift alone", "player_k", Gift("lord_girion", "lord_beorn", 1000), 0)
                })
                {
                    Fresh();
                    (string status, List<string> next) = Give(realm, order);
                    _check(status == "applied" && next.Count == times, "contract: " + what + ": the order is carried out, and " + times + " refused next order is called out in the same call (" + status + "; " + (next.Count > 0 ? string.Join(" / ", next) : "none") + ")");
                }
                Fresh();
                (string own, List<string> after) = Give("player_k", Then(Gift("lord_girion", "lord_nobody", 1000), Gift("lord_girion", "lord_noone", 500)));
                _check(own == "refused" && after.Count == 0, "contract: an order that is refused itself: that is said, and nothing of what was to come next (" + own + "; " + string.Join(" / ", after) + ")");
                Fresh();
                int had = Of("lord_beorn").Gold;
                By("player_k", Then(Gift("lord_girion", "lord_beorn", 1000), Nobodys));
                _check(Of("lord_beorn").Gold == had + 1000, "contract: nobody has to listen for it (" + (Of("lord_beorn").Gold - had) + " given)");
            }

            /// <summary>One refused when the lord's order is over: nobody is woken for it, and the next message has it.</summary>
            private void RefusedLater()
            {
                Action<ToolOrder, JObject> kept = Runner.NextSink;
                Runner.NextSink = (o, next) => { };
                void Hour(double at) { Background.Ask(() => { Brain.OnHour(Picture("player_k", "lord_girion", "castle_mine", at)); return true; }, 20000, out bool _); Quiet(); }
                try
                {
                    Hour(112000);
                    Answer(Say("How do we stand?"));
                    NewLines("lieutenant");
                    Orders.MoveThen("lord_girion", "player_k", "agent", 7, JObject.Parse("{\"do\": \"goto\", \"at\": \"castle_nowhere\"}"));
                    Clock();
                    List<string> lines = NewLines("lieutenant");
                    Hour(112001);
                    JObject woken = Letter();
                    _check(woken == null, "lieutenant.refused-next: a next order refused later, when the lord's order is over, wakes nobody (" + Seen(woken) + ")");
                    string line = RefusedLine(lines);
                    _check(line != null && line.Contains("lord_girion") && line.Contains("goto"), "contract: receipts.log says that it was refused (" + (lines.Count > 0 ? string.Join(" / ", lines) : "no line") + ")");
                    Lieutenant.OnPlayerSays("And now?");
                    JObject next = Letter();
                    // among the order news since Dec 30 (contract order-news); until then a line of the conversation, "(what became of an order: ...)"
                    List<string> told = new[] { "history", "order_news" }.SelectMany(k => (next?[k] as JArray ?? new JArray()).Select(x => (string)x)).Where(x => x.Contains("Girion") && x.Contains("refused")).ToList();
                    _check(told.Count == 1, "lieutenant.refused-next: my next words bring it, once, as what became of an order (" + (told.Count > 0 ? string.Join(" / ", told) : "nothing of it") + ")");
                }
                finally { Runner.NextSink = kept; }
            }
        }
    }
}
