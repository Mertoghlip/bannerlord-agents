using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using BannerlordAgents;
using BannerlordAgents.Garrisons;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The entries plans.who-orders and plans.orders-alone (ontology/contracts/garrison-orders.md), written from the entries and the contract alone: who may give orders for garrisons and
        /// for what is built, and that such an order is never what a lord does next. Every way an order comes is walked on the game's own types, bare, in an application domain of its own
        /// that finds the game's DLLs in the install (read only, no game started), as RefusedSentHeldChecks does.
        /// </summary>
        private static void GarrisonWhoOrdersChecks(string channel)
        {
            AppDomain own = AppDomain.CreateDomain("who orders the garrisons", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (GarrisonWhoOrdersBench)own.CreateInstanceAndUnwrap(typeof(GarrisonWhoOrdersBench).Assembly.FullName, typeof(GarrisonWhoOrdersBench).FullName);
                foreach (string line in bench.Run(Path.Combine(channel, "garrison-who-orders-test"))) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    /// <summary>Who gives orders for garrisons and buildings, in a domain that has the game's DLLs. Each line it returns is a check: "+" or "-", then its words.</summary>
    internal sealed class GarrisonWhoOrdersBench : MarshalByRefObject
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
            catch (Exception e) { Check(false, "contract: the garrison orders could not be tried on the game's own types: " + e.ToString().Replace("\r\n", " | ")); }
            return _lines.ToArray();
        }

        private void Check(bool ok, string what) => _lines.Add((ok ? "+" : "-") + what);

        private sealed class Walk : LieutenantWorld
        {
            public Walk(string dir, Action<bool, string> check) : base(dir, check) { }

            public void Run()
            {
                World();
                Part(HisAnswer);
                Part(WhatIApprove);
                Part(NoOtherAgent);
                Part(NotHisWhileMineWaits);
                Part(OutOfTheFolders);
                Part(OldAnswers);
                Part(NextOfOthers);
                Part(NextOfMine);
                Part(HisOwnOrder);
                Part(ToldOfThem);
                Part(WhatFollows);
                Part(BesideOthers);
                Part(NextApproved);
                Part(FromASave);
            }

            /// <summary>All that such an order can change here: the garrison book, and the building queue of my castle.</summary>
            private string Stands => GarrisonKeeper.Book.ToJson().ToString(Newtonsoft.Json.Formatting.None) + ", " + _mine.BuildingsInProgress.Count + " building queued";

            private static double? SizeOf(string template) => GarrisonKeeper.Book.Templates.TryGetValue(template, out GarrisonPlan p) ? p.Number("max_size") : null;

            // ---------- the orders ----------

            private static string Template(string name, int size) => "{\"do\": \"garrison_template\", \"name\": \"" + name + "\", \"set\": {\"max_size\": " + size + "}}";
            private const string Drop = "{\"do\": \"garrison_template\", \"name\": \"old\", \"drop\": true}";
            private const string Defaults = "{\"do\": \"garrison_defaults\", \"vassals\": \"none\", \"clan\": \"old\"}";
            private const string Plan = "{\"do\": \"garrison_plan\", \"at\": \"castle_mine\", \"set\": {\"max_size\": 300}}";
            private const string Guards = "{\"do\": \"garrison_party\", \"at\": \"castle_mine\", \"party\": \"guards\", \"action\": \"out\", \"men\": 50}";
            private const string Queue = "{\"do\": \"projects\", \"at\": \"castle_mine\", \"queue\": []}";

            /// <summary>Each of these changes something, but the guard party, which needs men to be there: whether that one was let through shows in the game's word on it.</summary>
            private static readonly (string what, string order)[] Every =
            {
                ("a new template", Template("front", 300)), ("a template changed", Template("old", 900)), ("a template dropped", Drop), ("other defaults", Defaults), ("a plan for my castle", Plan),
                ("a guard party out of my castle", Guards), ("my castle's building queue emptied", Queue)
            };

            private static string Name(string order) { JObject o = JObject.Parse(order); return ((string)(o["do"] ?? o["order"] ?? o["verb"])).Trim(); }
            /// <summary>The order's name as an agent may write it too: with capitals, or under another word than "do".</summary>
            private static readonly string[] Otherwise =
            {
                Template("front", 300).Replace("garrison_template", " Garrison_Template "), Template("front", 300).Replace("\"do\"", "\"order\""), Queue.Replace("projects", "PROJECTS"), Queue.Replace("\"do\"", "\"verb\"")
            };

            /// <summary>Do these words speak of that order, however they put it?</summary>
            private static bool SpeaksOf(string words, string order)
            {
                bool Has(string w) => words.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0;
                return order.Contains("\"projects\"") ? Has("projects") || Has("build") : Has("garrison");
            }

            /// <summary>The two agents that are not my lieutenant: whose they are, their realm, and two lords of it.</summary>
            private static readonly (string whose, string realm, string lord, string other)[] Others =
            {
                ("another realm's agent", "mordor", "lord_gothmog", "lord_shagrat"), ("another agent of my own realm", "player_k", "lord_girion", "lord_beorn")
            };

            // ---------- plans.who-orders ----------

            /// <summary>My lieutenant, in its answers to me.</summary>
            private void HisAnswer()
            {
                _check(Settings.Garrisons, "contract: Settings.Garrisons is on");
                int n = Asked(Template("front", 300));
                _check(SizeOf("front") == 300 && Applied(Receipt(n)), "plans.who-orders: my lieutenant's answer to me makes a template (" + Stands + "; " + Receipt(n) + ")");
                JObject more = Letter();
                _check(more == null, "plans.who-orders: and nothing of it was refused (" + Seen(more) + ")");
                n = Asked("{\"do\": \"garrison_defaults\", \"vassals\": \"front\", \"clan\": \"old\"}");
                _check(GarrisonKeeper.Book.ForVassals == "front" && GarrisonKeeper.Book.ForClan == "old" && Applied(Receipt(n)), "plans.who-orders: its answer sets the defaults (" + Stands + "; " + Receipt(n) + ")");
                n = Asked(Drop);
                _check(SizeOf("old") == null && SizeOf("front") == 300 && Applied(Receipt(n)), "plans.who-orders: its answer drops a template (" + Stands + "; " + Receipt(n) + ")");
                n = Asked(Queue);
                _check(_mine.BuildingsInProgress.Count == 0 && Applied(Receipt(n)), "plans.who-orders: its answer empties my castle's building queue (" + Stands + "; " + Receipt(n) + ")");

                // with the garrison mod missing, an order that is let through is refused for that alone
                Fresh();
                Mod(false);
                string[] four = { Template("front", 300), Defaults, Plan, Guards };
                n = Asked(four);
                for (int i = 0; i < four.Length; i++)
                    _check(Receipt(n, i + 1).Contains("Improved Garrisons cannot be reached"), "plans.who-orders: its order number " + (i + 1) + " is let through as far as the garrison mod, which is missing here (" + Receipt(n, i + 1) + ")");
            }

            /// <summary>What I approve with the button counts as its answer.</summary>
            private void WhatIApprove()
            {
                string before = Stands;
                Answer(Say("What would you do about the garrisons?"), Proposes(Template("front", 300), Queue));
                Clock();
                _check(Stands == before && !string.IsNullOrEmpty(Lieutenant.ProposalWords()), "plans.who-orders: what it only proposes changes nothing (" + Stands + "; \"" + Lieutenant.ProposalWords() + "\")");
                Lieutenant.Approve();
                Clock();
                _check(SizeOf("front") == 300 && _mine.BuildingsInProgress.Count == 0, "plans.who-orders: approved with the button, it is done as its answer would be (" + Stands + ")");
                JObject more = Letter();
                _check(more == null, "plans.who-orders: and nothing of it was refused (" + Seen(more) + ")");

                Fresh();
                before = Stands;
                Answer(Say("And what else?"), Proposes(Template("front", 300), Queue));
                Lieutenant.Decline();
                Clock();
                _check(Stands == before, "plans.who-orders: declined, it changes nothing (" + Stands + ")");
            }

            private void NoOtherAgent()
            {
                foreach (var (whose, realm, _, _) in Others)
                    foreach (var (what, order) in Every)
                    {
                        Fresh();
                        Mod(true);
                        string before = Stands;
                        (string status, string reason) = By(realm, order);
                        bool untouched = Stands == before;
                        string stands = Stands;
                        // with the mod missing, an order that was let through says so
                        Mod(false);
                        (string status2, string reason2) = By(realm, order);
                        bool through = (reason2 ?? "").Contains("cannot be reached");
                        _check(untouched && status == "refused" && !string.IsNullOrEmpty(reason) && status2 == "refused" && !through,
                               "plans.who-orders: " + whose + " orders " + what + ": refused, and nothing changes (" + status + ": " + reason + (through ? "; with the mod missing: " + reason2 : "") + (untouched ? "" : "; now " + stands) + ")");
                    }
                // however it writes the order's name
                Mod(true);
                foreach (var (whose, realm, _, _) in Others)
                {
                    Fresh();
                    string before = Stands;
                    foreach (string order in Otherwise) By(realm, order);
                    _check(Stands == before, "plans.who-orders: " + whose + ": nor with the order's name written another way (" + Stands + ")");
                }
                // nor does its trying take anything from my lieutenant
                Fresh();
                int n = Asked(Template("front", 300));
                _check(SizeOf("front") == 300 && Applied(Receipt(n)), "plans.who-orders: after them my lieutenant's own order is carried out as ever (" + Stands + "; " + Receipt(n) + ")");
            }

            /// <summary>My lieutenant's order waits for the clock; the same one from somebody else doesn't pass for it.</summary>
            private void NotHisWhileMineWaits()
            {
                foreach (var (whose, realm, _, _) in Others)
                {
                    Fresh();
                    int n = Say("Three hundred men for the front.");
                    Answer(n, Gives(Template("front", 300)));
                    AgentChannel.AgentOrder theirs = AgentChannel.OrderFrom(JObject.Parse(Template("front", 900)), null, 7, "poke-7.json");
                    theirs.Realm = realm;
                    Orders.FromAgent(theirs, (s, r) => { });
                    bool early = SizeOf("front") != null;
                    Clock();
                    _check(!early && SizeOf("front") == 300 && Applied(Receipt(n)), "plans.who-orders: while my lieutenant's order waits for the clock, the same kind of order from " + whose + " doesn't pass for it; my lieutenant's is carried out then ("
                           + (early ? "theirs was carried out; " : "") + Stands + "; " + Receipt(n) + ")");
                }
            }

            /// <summary>Files in the agents' folders: only my lieutenant's answer to a message of mine counts.</summary>
            private void OutOfTheFolders()
            {
                void Look(RealmAgent a) { Background.Ask(() => { a.Channel.Scan(); return true; }, 20000, out bool _); Clock(); }
                void Poke(RealmAgent a, params string[] orders)
                {
                    File.WriteAllText(Path.Combine(a.Config.ChannelDir, "orders", "poke-7.json"), "{\"poke\": 7, \"orders\": [" + string.Join(", ", orders) + "]}");
                    Thread.Sleep(400);
                    Look(a);
                }
                var all = new[] { (a: _agent, folder: "lieutenant", whose: "my lieutenant's own"), (a: _enemys, folder: "mordor", whose: "another realm's agent's"), (a: _sameRealm, folder: "steward", whose: "another of my realm's agents'") };
                foreach (var x in all) Look(x.a);
                string before = Stands;
                foreach (var (a, folder, whose) in all)
                {
                    Fresh();
                    Poke(a, Template("front", 300), Defaults, Queue);
                    bool taken = !File.Exists(Path.Combine(a.Config.ChannelDir, "orders", "poke-7.json"));
                    _check(taken && Stands == before, "plans.who-orders: a file in " + whose + " folder that answers no message of mine changes nothing (" + Stands + (taken ? "" : "; the file wasn't read") + ")");
                }
                foreach (string folder in new[] { "lieutenant", "mordor" })
                {
                    string[] said = Lines(folder).Split('\n').Where(l => l.Contains("poke-7.json")).Select(l => l.Trim()).ToArray();
                    _check(said.Length > 0 && !said.Any(Applied), "contract: the receipts.log there has the game's word on it (" + (said.Length > 0 ? string.Join(" / ", said) : "nothing") + ")");
                }

                // an answer to a real message of mine, but in another agent's folder
                Fresh();
                int n = Say("Three hundred men for the front.");
                foreach (RealmAgent a in new[] { _enemys, _sameRealm })
                {
                    Written(n, Gives(Template("front", 900), Queue), Path.Combine(a.Config.ChannelDir, "orders"));
                    Thread.Sleep(400);
                    Look(a);
                }
                _check(Stands == before, "plans.who-orders: an answer to me out of another agent's folder changes nothing (" + Stands + ")");
                Written(n, Gives(Template("front", 300)), Path.Combine(_agent.Config.ChannelDir, "orders"));
                Thread.Sleep(400);
                Look(_agent);
                _check(SizeOf("front") == 300, "plans.who-orders: the real one, out of my lieutenant's folder, is carried out (" + Stands + ")");
            }

            /// <summary>An answer that doesn't count (lieutenant.really-sent) gives no such order either.</summary>
            private void OldAnswers()
            {
                int n = Say("Three hundred men for the front.");
                Answer(n, Gives(Template("front", 300)));
                Answer(n, Gives(Template("front", 900), Queue));
                Clock();
                _check(SizeOf("front") == 300 && _mine.BuildingsInProgress.Count == 1, "plans.who-orders: a second answer to the same message changes nothing (" + Stands + ")");
                Fresh();
                string before = Stands;
                n = Say("Three hundred men for the front.");
                Load();
                Answer(n, Gives(Template("front", 300), Queue));
                Clock();
                _check(Stands == before, "plans.who-orders: nor does an answer to words said before the load (" + Stands + ")");
            }

            // ---------- plans.orders-alone ----------

            /// <summary>The next order after one that is done at once, from agents that may give no such order at all. What becomes of their own order isn't looked at.</summary>
            private void NextOfOthers()
            {
                foreach (var (whose, realm, lord, other) in Others)
                    foreach (var (first, said) in new[] { (Gift(lord, other, 1000), "a gift"), (Boost(lord), "cohesion for an army") })
                    {
                        Fresh();
                        int had = Of(other).Gold;
                        (string status, string reason) = By(realm, Then(first, Gift(lord, other, 500)));
                        int given = Of(other).Gold - had - (said == "a gift" ? 1000 : 0);
                        _check(given == 500, "contract: the way is real: " + whose + " orders " + said + ", and what comes next for the lord starts in the same call (" + given + " of 500 given; " + status + ": " + reason + ")");
                        foreach (var (what, order) in Every)
                        {
                            Fresh();
                            string before = Stands;
                            (status, reason) = By(realm, Then(first, order));
                            bool untouched = Stands == before;
                            string stands = Stands;
                            // with the mod missing, an order that was let through says so
                            Mod(false);
                            string reason2 = By(realm, Then(first, order)).reason ?? "";
                            Mod(true);
                            bool through = reason2.Contains("cannot be reached");
                            _check(untouched && !through, "plans.orders-alone: " + whose + " orders " + said + ", and next " + what + ": that changes nothing (" + status + ": " + reason + (through ? "; with the mod missing: " + reason2 : "") + (untouched ? "" : "; now " + stands) + ")");
                        }
                        Fresh();
                        string still = Stands;
                        By(realm, Then(first, Then(Gift(lord, other, 500), Template("front", 300))));
                        By(realm, Then(first, Then(Gift(lord, other, 500), Queue)));
                        _check(Stands == still, "plans.orders-alone: " + whose + ", " + said + ": nor as the next order but one (" + Stands + ")");
                        foreach (string order in Otherwise) By(realm, Then(first, order));
                        _check(Stands == still, "plans.orders-alone: " + whose + ", " + said + ": nor with the order's name written another way (" + Stands + ")");
                    }
            }

            /// <summary>The same in my lieutenant's own answer to me: it may give such an order, but not as what a lord does next.</summary>
            private void NextOfMine()
            {
                foreach (var (what, order) in Every)
                {
                    Fresh();
                    string before = Stands;
                    int had = Of("lord_beorn").Gold, n = Say("Do that.");
                    NewLines("lieutenant");
                    Answer(n, Gives(Then(Gift("lord_girion", "lord_beorn", 1000), order)));
                    List<string> lines = NewLines("lieutenant");
                    string line = NextRefused(lines, order);
                    _check(line != null && line.Contains("lord_girion") && Lieutenant.WaitingOrders > 0, "plans.orders-alone: my lieutenant orders a gift, and next " + what + ": that is refused at once, while the clock still stands (" + (lines.Count > 0 ? string.Join(" / ", lines) : "no line") + ")");
                    Clock();
                    _check(Stands == before && Of("lord_beorn").Gold == had + 1000, "plans.orders-alone: " + what + " as a next order isn't carried out, but the gift is (" + Stands + "; " + (Of("lord_beorn").Gold - had) + " given; " + Receipt(n) + ")");
                    JObject woken = Heard();
                    _check(SpeaksOf(Words(woken), order), "plans.orders-alone: " + what + " as a next order: my lieutenant is told that it was refused (" + Seen(woken) + ")");
                }
                // after a gift out of my own purse
                Fresh();
                string still = Stands;
                int girion = Of("lord_girion").Gold;
                Asked(Then(Gift("ruler", "lord_girion", 1000), Template("front", 300)));
                JObject told = Heard();
                _check(Stands == still && Of("lord_girion").Gold == girion + 1000 && SpeaksOf(Words(told), Template("front", 300)),
                       "plans.orders-alone: nor after a gift out of my own purse, which is made, and it is told (" + Stands + "; " + (Of("lord_girion").Gold - girion) + " given; " + Seen(told) + ")");
                // after an order that is refused itself
                Fresh();
                Asked(Then(Gift("lord_girion", "lord_nobody", 1000), Queue));
                told = Heard();
                _check(Stands == still && Words(told).Contains("lord_nobody") && SpeaksOf(Words(told), Queue), "plans.orders-alone: nor after a gift that can't be made: it is told of both (" + Stands + "; " + Seen(told) + ")");
                // written another way
                Fresh();
                Asked(Otherwise.Select(o => Then(Gift("lord_girion", "lord_beorn", 1000), o)).ToArray());
                told = Heard();
                _check(Stands == still && Otherwise.All(o => Words(told).IndexOf(Name(o), StringComparison.OrdinalIgnoreCase) >= 0), "plans.orders-alone: nor with the order's name written another way (" + Stands + "; " + Seen(told) + ")");
            }

            /// <summary>The orders an answer of my lieutenant's gives, as the game would get them, and the lines its receipts.log got before the clock ran.</summary>
            private List<AgentChannel.AgentOrder> Given(out List<string> lines, params string[] orders)
            {
                var given = new List<AgentChannel.AgentOrder>();
                Lieutenant.GivenForTest = given.Add;
                try
                {
                    int n = Say("Do that.");
                    NewLines("lieutenant");
                    Answer(n, Gives(orders));
                    lines = NewLines("lieutenant");
                    Clock();
                }
                finally { Lieutenant.GivenForTest = null; }
                Heard();
                return given;
            }

            private static string Shown(List<AgentChannel.AgentOrder> given)
                => given.Count == 0 ? "nothing given" : string.Join("; ", given.Select(o => o.Do + ", next " + (o.Then == null ? "none" : o.Then.ToString(Newtonsoft.Json.Formatting.None))));

            /// <summary>His own order is carried out as one that has no next order, however long it takes him.</summary>
            private void HisOwnOrder()
            {
                List<AgentChannel.AgentOrder> given = Given(out List<string> lines, Then(Goto("lord_girion"), Goto("lord_girion")));
                _check(given.Count == 1 && given[0].Do == "goto" && (string)given[0].Then?["do"] == "goto" && !lines.Any(l => l.Contains("REFUSED")), "contract: any other next order goes with his own (" + Shown(given) + ")");
                foreach (var (what, order) in Every)
                {
                    given = Given(out lines, Then(Goto("lord_girion"), order));
                    _check(given.Count == 1 && given[0].Do == "goto" && given[0].Then == null, "plans.orders-alone: he is to ride to my castle, and next " + what + ": his own order goes on as one that has no next order (" + Shown(given) + ")");
                    _check(NextRefused(lines, order) != null, "plans.orders-alone: and next " + what + " is refused at once, not when he has got there (" + (lines.Count > 0 ? string.Join(" / ", lines) : "no line") + ")");
                }
                foreach (string order in Otherwise)
                {
                    given = Given(out lines, Then(Goto("lord_girion"), order));
                    _check(given.Count == 1 && given[0].Then == null, "plans.orders-alone: so it is with the order's name written another way, " + order + " (" + Shown(given) + ")");
                }
                // two orders of the answer, the second with such a next one
                given = Given(out lines, Then(Goto("lord_girion"), Goto("lord_girion")), Then(Goto("lord_beorn"), Queue));
                _check(given.Count == 2 && given[0].Then != null && given[1].Then == null && NextRefused(lines, Queue, 2) is string line && line.Contains("lord_beorn"),
                       "plans.orders-alone: of two orders in the answer only the one it was written in loses its next order, and the line names it (" + Shown(given) + "; " + string.Join(" / ", lines) + ")");
                // further down the line
                given = Given(out lines, Then(Goto("lord_girion"), Then(Gift("lord_girion", "lord_beorn", 500), Then(Template("front", 300), Goto("lord_girion")))));
                _check(given.Count == 1 && (string)given[0].Then?["do"] == "gift" && !(given[0].Then["then"] is JObject) && NextRefused(lines, Template("front", 300)) != null,
                       "plans.orders-alone: as the next order but one it is refused at once too: what comes before it stays, and what was to follow it is left out (" + Shown(given) + "; " + string.Join(" / ", lines) + ")");
            }

            /// <summary>My lieutenant is told once, after all orders of the answer have had their turn.</summary>
            private void ToldOfThem()
            {
                string before = Stands;
                int n = Say("Do that.");
                Answer(n, Gives(Then(Gift("lord_girion", "lord_beorn", 1000), Template("front", 300)), Then(Gift("lord_beorn", "lord_girion", 1000), Queue), Gift("lord_girion", "lord_beorn", 200)));
                var early = new List<string>();
                if (Letter() is JObject at0) early.Add(Seen(at0));
                for (int i = 0; i < 20 && Lieutenant.WaitingOrders > 1; i++) { Background.DrainToMain(1); if (Letter() is JObject l) early.Add(Seen(l)); }
                _check(early.Count == 0 && Lieutenant.WaitingOrders == 1, "plans.orders-alone: while an order of the same answer still waits for the clock my lieutenant isn't woken (" + (early.Count > 0 ? string.Join("; ", early) : "no message") + ")");
                Clock();
                JObject woken = Letter();
                _check((string)woken?["kind"] == "watch" && SpeaksOf(Words(woken), Queue) && SpeaksOf(Words(woken), Template("front", 300)),
                       "plans.orders-alone: then it is woken, and told of both next orders that were refused (" + Seen(woken) + ")");
                if (woken != null) Answer(Number(woken));
                Clock();
                JObject more = Letter();
                _check(more == null && Stands == before, "plans.orders-alone: once (" + Seen(more) + "; " + Stands + ")");
            }

            /// <summary>What was to follow such an order is left out too, wherever the order stood.</summary>
            private void WhatFollows()
            {
                foreach (var (what, order) in new[] { ("a new template", Template("front", 300)), ("my castle's building queue emptied", Queue) })
                {
                    Fresh();
                    string gift = Gift("lord_girion", "lord_beorn", 500);
                    int had = Of("lord_beorn").Gold, n = Say("Do that.");
                    NewLines("lieutenant");
                    Answer(n, Gives(Then(order, gift)));
                    List<string> lines = NewLines("lieutenant");
                    Clock();
                    bool done = order == Queue ? _mine.BuildingsInProgress.Count == 0 : SizeOf("front") == 300;
                    _check(done && Applied(Receipt(n)) && Of("lord_beorn").Gold == had, "plans.orders-alone: " + what + ", by itself, and a gift written to follow it: the first is carried out, the gift isn't (" + Stands + "; " + (Of("lord_beorn").Gold - had) + " given; " + Receipt(n) + ")");
                    JObject woken = Heard();
                    _check(NextRefused(lines, gift) != null && Words(woken).IndexOf("gift", StringComparison.OrdinalIgnoreCase) >= 0,
                           "plans.orders-alone: " + what + ", and a gift to follow it: my lieutenant is told that the gift was refused (" + Seen(woken) + "; " + string.Join(" / ", lines) + ")");

                    Fresh();
                    string before = Stands;
                    had = Of("lord_beorn").Gold;
                    Asked(Then(Gift("lord_girion", "lord_beorn", 1000), Then(order, gift)));
                    woken = Heard();
                    _check(Stands == before && Of("lord_beorn").Gold == had + 1000, "plans.orders-alone: a gift, next " + what + ", and after it another gift: only the first gift is made (" + Stands + "; " + (Of("lord_beorn").Gold - had) + " given)");
                    _check(SpeaksOf(Words(woken), order), "plans.orders-alone: a gift, next " + what + ", and after it another gift: my lieutenant is told (" + Seen(woken) + ")");
                }
            }

            /// <summary>By itself means: an order of its own in the answer. Others may stand beside it.</summary>
            private void BesideOthers()
            {
                int had = Of("lord_beorn").Gold;
                int n = Asked(Gift("lord_girion", "lord_beorn", 1000), Template("front", 300), Queue);
                _check(Of("lord_beorn").Gold == had + 1000 && SizeOf("front") == 300 && _mine.BuildingsInProgress.Count == 0,
                       "plans.orders-alone: beside other orders in the same answer, each as an order of its own, they are all carried out (" + Stands + "; " + Receipt(n, 2) + "; " + Receipt(n, 3) + ")");
                JObject more = Heard();
                _check(more == null, "plans.orders-alone: and none is refused (" + Seen(more) + ")");

                Fresh();
                Asked(Then(Gift("lord_girion", "lord_beorn", 1000), Template("rear", 900)), Template("front", 300));
                JObject told = Heard();
                _check(SizeOf("rear") == null && SizeOf("front") == 300 && SpeaksOf(Words(told), Template("rear", 900)), "plans.orders-alone: one given as a next order and one by itself: only the second is carried out, and the first is told as refused (" + Stands + "; " + Seen(told) + ")");
            }

            private void NextApproved()
            {
                string before = Stands;
                int had = Of("lord_beorn").Gold;
                NewLines("lieutenant");
                Answer(Say("What would you do?"), Proposes(Then(Gift("lord_girion", "lord_beorn", 1000), Template("front", 300))));
                Clock();
                JObject early = Letter();
                _check(early == null && NextRefused(NewLines("lieutenant"), Template("front", 300)) == null, "plans.orders-alone: only proposed, nothing is refused yet (" + Seen(early) + ")");
                Lieutenant.Approve();
                Quiet();
                List<string> lines = NewLines("lieutenant");
                _check(NextRefused(lines, Template("front", 300)) != null, "plans.orders-alone: approved with the button, the next order is refused at once (" + string.Join(" / ", lines) + ")");
                Clock();
                JObject told = Heard();
                _check(Stands == before && Of("lord_beorn").Gold == had + 1000 && SpeaksOf(Words(told), Template("front", 300)), "plans.orders-alone: the gift is made, the template isn't, and my lieutenant is told (" + Stands + "; "
                       + (Of("lord_beorn").Gold - had) + " given; " + Seen(told) + ")");
            }

            /// <summary>The realm as its agent sees it: the lord's party, close to a castle of his realm's that nobody threatens.</summary>
            private static Snapshot Picture(string realm, string lord, string castle)
            {
                var s = new Snapshot { Campaign = "garrisons", Hours = 112000, Date = "Summer 9, 1085", PlayerFaction = "player_k", PlayerParty = "main_party", Watched = realm, WatchedSees = new Dictionary<string, Sighting>(), InspectedByWatched = new HashSet<string> { castle } };
                foreach (string f in new[] { "player_k", "mordor" }) { s.Factions[f] = new FactionRow { Id = f, Name = f }; s.FactionNames[f] = f; }
                var home = new SettlementRow { Id = castle, Name = castle, Kind = "castle", Faction = realm, X = 100, Y = 100, Garrison = 450, GarrisonStrength = 600, Militia = 120, WallLevel = 1 };
                s.Settlements.Add(home);
                s.SettlementById[home.Id] = home;
                var he = new PartyRow { Id = lord.Replace("lord_", "p_"), Leader = lord, Name = lord, Faction = realm, Kind = "lord", Men = 200, SizeLimit = 200, Strength = 200, Speed = 4, FoodDays = 30, Gold = 5000, X = 104, Y = 100, Doing = "Hold", Spottable = true };
                s.Parties.Add(he);
                s.PartyById[he.Id] = he;
                return s;
            }

            /// <summary>One that already waits in a save, from before this rule: the lord's order is over, and it comes next for him.</summary>
            private void FromASave()
            {
                var starts = new List<KeyValuePair<string, JObject>>();
                Action<ToolOrder, JObject> kept = Runner.NextSink;
                Runner.NextSink = (o, next) => starts.Add(new KeyValuePair<string, JObject>(o.Lord, next));
                try
                {
                    foreach (var (agent, folder, realm, lord, other, castle) in new[] { (_agent, "lieutenant", "player_k", "lord_girion", "lord_beorn", "castle_mine"), (_enemys, "mordor", "mordor", "lord_gothmog", "lord_shagrat", "castle_morgul") })
                    {
                        agent.Latest = Picture(realm, lord, castle);
                        void Over(string next) { starts.Clear(); Orders.MoveThen(lord, realm, "agent", 7, JObject.Parse(next)); Clock(); }
                        string Went() => starts.Count == 0 ? "no order follows" : string.Join("; ", starts.Select(x => x.Key + ": " + x.Value.ToString(Newtonsoft.Json.Formatting.None)));
                        Fresh();
                        int had = Of(other).Gold;
                        Over(Gift(lord, other, 500));
                        _check(Of(other).Gold == had + 500 && starts.Count == 0, "contract: the way is real: the order of a lord of " + realm + " is over, and his next one starts (" + (Of(other).Gold - had) + " of 500 given; " + Went() + ")");
                        foreach (var (what, order) in Every)
                        {
                            Fresh();
                            string before = Stands;
                            NewLines(folder);
                            Over(order);
                            string line = NewLines(folder).FirstOrDefault(l => l.Contains(": REFUSED.") && l.Contains(Verb(order)));
                            _check(Stands == before && line != null, "plans.orders-alone: " + what + " waits in a save as the next order of a lord of " + realm + ": refused when its turn comes (" + Stands + "; " + (line ?? "no line") + ")");
                            _check(starts.Count == 1 && starts[0].Key == lord && (string)starts[0].Value["do"] == "defend" && (string)starts[0].Value["at"] == castle,
                                   "plans.orders-alone: " + what + " refused when its turn came: the lord of " + realm + " goes on guard (" + Went() + ")");
                        }
                        Fresh();
                        string still = Stands;
                        had = Of(other).Gold;
                        Over(Then(Template("front", 300), Gift(lord, other, 500)));
                        _check(Stands == still && Of(other).Gold == had, "plans.orders-alone: what was to follow it in the save is left out too, for a lord of " + realm + " (" + Stands + "; " + (Of(other).Gold - had) + " given)");
                        foreach (string order in Otherwise) Over(order);
                        _check(Stands == still, "plans.orders-alone: nor does one written another way in a save change anything, for a lord of " + realm + " (" + Stands + ")");
                    }
                }
                finally { Runner.NextSink = kept; }
            }
        }
    }
}
