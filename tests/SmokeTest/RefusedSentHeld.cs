using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using BannerlordAgents;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The entries lieutenant.refused, lieutenant.really-sent and lieutenant.watch-held (ontology/contracts/lieutenant-wakes.md), written from the entries and the contract alone. My words,
        /// the lieutenant's answer and the game's clock are walked on the game's own types, bare, in an application domain of its own that finds the game's DLLs in the install (read only,
        /// no game started), as BuildingGoldTests does.
        /// </summary>
        private static void RefusedSentHeldChecks(string channel)
        {
            AppDomain own = AppDomain.CreateDomain("what wakes the lieutenant", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (RefusedSentHeldBench)own.CreateInstanceAndUnwrap(typeof(RefusedSentHeldBench).Assembly.FullName, typeof(RefusedSentHeldBench).FullName);
                foreach (string line in bench.Run(Path.Combine(channel, "refused-sent-held-test"))) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    /// <summary>What wakes the lieutenant, which answers count and which watches wait, in a domain that has the game's DLLs. Each line it returns is a check: "+" or "-", then its words.</summary>
    internal sealed class RefusedSentHeldBench : MarshalByRefObject
    {
        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        private readonly List<string> _lines = new List<string>();

        public string[] Run(string dir)
        {
            InstalledGame.Find();
            return Checks(dir);
        }

        private string[] Checks(string dir)
        {
            try { new Walk(dir, Check).Run(); }
            catch (Exception e) { Check(false, "contract: the lieutenant's wakes could not be tried on the game's own types: " + e.ToString().Replace("\r\n", " | ")); }
            return _lines.ToArray();
        }

        private void Check(bool ok, string what) => _lines.Add((ok ? "+" : "-") + what);

        private static T Bare<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));

        private static FieldInfo Field(Type from, string name)
        {
            for (Type t = from; t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, All) ?? t.GetField("<" + name + ">k__BackingField", All);
                if (f != null) return f;
            }
            throw new MissingFieldException(from.Name, name);
        }

        private static void Put(object o, string name, object value, Type from = null)
        {
            FieldInfo f = Field(from ?? o.GetType(), name);
            f.SetValue(f.IsStatic ? null : o, value);
        }

        /// <summary>The lists a clan or a realm always has in the game (its fiefs, its parties, ...), empty where the bench gives none.</summary>
        private static void Lists(object of)
        {
            for (Type t = of.GetType(); t != null; t = t.BaseType)
                foreach (FieldInfo f in t.GetFields(All))
                    if (!f.IsStatic && f.FieldType.IsGenericType && f.FieldType.GetGenericTypeDefinition() == typeof(MBList<>) && f.GetValue(of) == null) f.SetValue(of, Activator.CreateInstance(f.FieldType));
        }

        /// <summary>One campaign: my clan and Girion's in my realm, my lieutenant, and two agents of other folders.</summary>
        private sealed class Walk
        {
            private readonly string _dir;
            private readonly Action<bool, string> _check;
            private Hero _me, _girion;
            private RealmAgent _agent, _enemys, _sameRealm;
            private int _load;

            public Walk(string dir, Action<bool, string> check) { _dir = dir; _check = check; }

            public void Run()
            {
                World();
                Part(RefusedOnce);
                Part(RefusedProposes);
                Part(RefusedWhileAnswering);
                Part(RefusedAtLoad);
                Part(RefusedSwitch);
                Part(OneAnswer);
                Part(OnlySent);
                Part(OnlyFromItsFolder);
                Part(HeldUntilTheHour);
                Part(HeldWrongOnes);
                Part(HeldAtLoadAndSave);
            }

            /// <summary>Each part begins in a freshly loaded game; one that breaks off leaves the others to run.</summary>
            private void Part(Action part)
            {
                Load();
                _me.Gold = 500000;
                _girion.Gold = 0;
                try { part(); }
                catch (Exception e) { _check(false, "contract: " + part.Method.Name + " could be walked to its end: " + e.ToString().Replace("\r\n", " | ")); }
            }

            // ---------- the world ----------

            private void World()
            {
                Directory.CreateDirectory(_dir);
                Settings.AgentDir = Path.Combine(_dir, "channel");
                Settings.Agent = "live";
                var campaign = Bare<Campaign>();
                object time = FormatterServices.GetUninitializedObject(typeof(Campaign).Assembly.GetType("TaleWorlds.CampaignSystem.MapTimeTracker"));
                Put(null, "TimeTicksPerHour", 1000L, typeof(CampaignTime));
                Put(time, "_numTicks", Field(typeof(CampaignTime), "_numTicks").GetValue(CampaignTime.Hours(112000)));
                Put(campaign, "MapTimeTracker", time);
                Put(campaign, "CampaignEventDispatcher", Activator.CreateInstance(typeof(CampaignEventDispatcher), All, null, new object[] { new CampaignEventReceiver[0] }, null));
                var objects = Bare<CampaignObjectManager>();
                var heroes = new MBList<Hero>();
                Put(objects, "_mobileParties", new MBList<MobileParty>());
                Put(objects, "_lordParties", new MBList<MobileParty>());
                Type kinds = typeof(CampaignObjectManager).GetNestedType("CampaignObjectType`1", BindingFlags.NonPublic).MakeGenericType(typeof(Hero));
                Array finders = Array.CreateInstance(typeof(CampaignObjectManager).GetNestedType("ICampaignObjectType", BindingFlags.NonPublic), 5);
                finders.SetValue(Activator.CreateInstance(kinds, All, null, new object[] { heroes }, null), 1);
                Put(objects, "_objects", finders);
                Put(campaign, "CampaignObjectManager", objects);
                Put(null, "Current", campaign, typeof(Campaign));

                var realm = Bare<Kingdom>();
                realm.StringId = "player_k";
                var clans = new MBList<Clan>();
                Put(realm, "_clans", clans);
                Lists(realm);
                Clan House(string id)
                {
                    var c = Bare<Clan>();
                    c.StringId = id;
                    Put(c, "_kingdom", realm);
                    Lists(c);
                    clans.Add(c);
                    return c;
                }
                Hero Lord(string id, Clan of)
                {
                    var h = Bare<Hero>();
                    h.StringId = id;
                    Put(h, "_clan", of);
                    Put(of, "_leader", h);
                    ((MBList<Hero>)of.Heroes).Add(h);
                    heroes.Add(h);
                    return h;
                }
                Clan mine = House("clan_mine"), girion = House("clan_girion");
                _me = Lord("main_hero", mine);
                _girion = Lord("lord_girion", girion);
                Put(campaign, "PlayerDefaultFaction", mine);
                var body = Bare<CharacterObject>();
                Put(body, "_heroObject", _me);
                var game = Bare<Game>();
                Put(game, "PlayerTroop", body);
                Put(null, "_current", game, typeof(Game));
                Bridge.Seats = new List<Kingdom> { realm };
                Bridge.Running = true;
            }

            // ---------- my words, its answers, the clock ----------

            private string Folder => Path.Combine(_dir, "lieutenant");

            private RealmAgent AgentOf(string realm, string kind, string folder)
            {
                Directory.CreateDirectory(Path.Combine(_dir, folder, "orders"));
                return new RealmAgent(new AgentConfig { Realm = realm, Kind = kind, Mode = "live", ChannelDir = Path.Combine(_dir, folder) });
            }

            /// <summary>A save is loaded: what waited is left, and the agents are set up anew on the helper's thread, as at every load.</summary>
            private void Load()
            {
                Quiet();
                Bridge.LoadId = "load-" + ++_load;
                _agent = AgentOf("player_k", "lieutenant", "lieutenant");
                _enemys = AgentOf("mordor", "realm", "mordor");
                _sameRealm = AgentOf("player_k", "realm", "steward");
                Bridge.Configs = new List<AgentConfig> { _agent.Config, _enemys.Config, _sameRealm.Config };
                int next = Background.NewGame();
                Lieutenant.Reset();
                Lieutenant.Restore(null);
                var all = new List<RealmAgent> { _agent, _enemys, _sameRealm };
                Background.PostNewGame(next, () => Put(null, "_all", all, typeof(Agents)));
                Background.Ask(() => true, 20000, out bool _);
                Quiet();
                Letter();
            }

            /// <summary>What was begun has run its course on the frame's queue and the helper's, the game's clock standing still.</summary>
            private void Quiet()
            {
                for (int round = 0; round < 4; round++)
                {
                    bool through = false;
                    Background.ToUi.Enqueue(() => Background.PostFirst("marker", () => Background.Post("marker", () => Background.ToUi.Enqueue(() => through = true))));
                    for (int w = 0; w < 4000 && !through; w++)
                    {
                        Background.DrainToUi(50);
                        if (!through) Thread.Sleep(1);
                    }
                    if (!through) { _check(false, "contract: the marker came through the queues within ten seconds"); return; }
                }
            }

            /// <summary>The clock runs just long enough for one order to have its turn.</summary>
            private void Turn() { Background.DrainToMain(1); Quiet(); }

            /// <summary>The clock runs until nothing waits for it any more.</summary>
            private void Clock()
            {
                Quiet();
                for (int i = 0; i < 100 && (Lieutenant.WaitingOrders > 0 || !Background.ToMain.IsEmpty); i++) Turn();
                Quiet();
            }

            /// <summary>The message written for the lieutenant since I last looked (null: none). It is taken away, so that the next one shows.</summary>
            private JObject Letter()
            {
                Quiet();
                Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out bool _);
                string f = Path.Combine(Folder, "chat.json");
                if (!File.Exists(f)) return null;
                JObject chat = JObject.Parse(File.ReadAllText(f));
                File.Delete(f);
                return chat;
            }

            private static int Number(JObject chat) => (int?)chat?["number"] ?? -1;
            private static bool Woken(JObject chat) => (string)chat?["kind"] == "watch" && string.IsNullOrEmpty((string)chat["said"]);
            private static List<string> Texts(JObject chat, string field) => (chat?[field] as JArray ?? new JArray()).Select(x => (string)x).ToList();
            private static string Refusals(JObject chat) => string.Join(" / ", Texts(chat, "refused"));
            private static string News(JObject chat) => string.Join(" / ", Texts(chat, "watch_news"));
            private static string Seen(JObject chat) => chat == null ? "no message" : "message #" + Number(chat) + " of kind " + chat["kind"] + ", refused: " + (Refusals(chat) is string r && r != "" ? r : "none") + ", watch news: " + (News(chat) is string w && w != "" ? w : "none");

            /// <summary>I write to my lieutenant; the message as it is sent.</summary>
            private JObject Say(string words)
            {
                Lieutenant.OnPlayerSays(words);
                JObject chat = Letter();
                if (chat == null || (string)chat["said"] != words) _check(false, "contract: my words reach the lieutenant as chat.json (" + Seen(chat) + ")");
                return chat;
            }

            private string Written(int n, string rest, string folder = null)
            {
                string f = Path.Combine(folder ?? _dir, "chat-" + n + ".json");
                File.WriteAllText(f, "{\"chat\": " + n + ", \"pending_chat\": -1, \"say\": \"As you say.\"" + (rest.Length > 0 ? ", " + rest : "") + "}");
                return f;
            }

            /// <summary>Its answer to message n is read; the clock stands still.</summary>
            private void Answer(int n, string rest = "") { Lieutenant.ReadAnswer(Written(n, rest), "player_k", out _); Quiet(); }

            private static string Gives(params string[] orders) => "\"carry_out\": true, \"orders\": [" + string.Join(", ", orders) + "]";
            private static string Gift(string to, int amount) => "{\"lord\": \"ruler\", \"do\": \"gift\", \"target\": \"" + to + "\", \"amount\": " + amount + "}";
            private static string Sets(params string[] watches) => "\"watch\": [" + string.Join(", ", watches) + "]";
            private static string Watched(string name, int every = 12) => "{\"name\": \"" + name + "\", \"check_every\": " + every + "}";

            private string Lines(string folder)
            {
                Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out bool _);
                string f = Path.Combine(_dir, folder, "receipts.log");
                if (!File.Exists(f)) return "";
                using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs)) return sr.ReadToEnd();
            }

            private int NotTaken(int n, string folder = "lieutenant") => Lines(folder).Split('\n').Count(l => l.Contains("chat-" + n + ".json") && l.Contains("NOT TAKEN"));

            // ---------- lieutenant.refused ----------

            private void RefusedOnce()
            {
                int n = Number(Say("Send gold to three houses."));
                Answer(n, Gives(Gift("lord_nobody", 1000), Gift("lord_girion", 2000), Gift("lord_noone", 3000)));
                JObject early = Letter();
                _check(early == null && Lieutenant.WaitingOrders == 3, "lieutenant.refused: while its orders wait for the clock, nothing wakes it (" + Seen(early) + "; " + Lieutenant.WaitingOrders + " wait)");
                var before = new List<string>();
                for (int i = 0; i < 20 && Lieutenant.WaitingOrders > 1; i++) { Turn(); if (Letter() is JObject l) before.Add(Seen(l)); }
                _check(before.Count == 0 && Lieutenant.WaitingOrders == 1, "lieutenant.refused: one order refused and one of the answer still waiting: it isn't woken yet (" + (before.Count > 0 ? string.Join("; ", before) : "no message") + ")");
                Clock();
                JObject woken = Letter();
                _check(Woken(woken), "lieutenant.refused: the last order has had its turn: it is woken, without words of mine (" + Seen(woken) + ")");
                _check(Refusals(woken).Contains("lord_nobody") && Refusals(woken).Contains("lord_noone"), "lieutenant.refused: and told both orders the game refused (" + Seen(woken) + ")");
                _check(woken != null && !Texts(woken, "refused").Any(t => t.Contains("lord_girion")) && _girion.Gold == 2000, "lieutenant.refused: the one that went through isn't among them (" + Seen(woken) + "; Girion has " + _girion.Gold + ")");
                Clock();
                JObject more = Letter();
                _check(more == null, "lieutenant.refused: once, not again while it answers (" + Seen(more) + ")");
                Answer(Number(woken));
                Clock();
                more = Letter();
                _check(more == null, "lieutenant.refused: nor after its answer (" + Seen(more) + ")");
                JObject next = Say("Good.");
                _check(Refusals(next) == "", "lieutenant.refused: nor with my next words (" + Seen(next) + ")");
                // all went through
                Answer(Number(next), Gives(Gift("lord_girion", 1000)));
                Clock();
                more = Letter();
                _check(more == null && _girion.Gold == 3000, "lieutenant.refused: an answer whose orders all go through wakes nobody (" + Seen(more) + "; Girion has " + _girion.Gold + ")");
                // the only order; and one that can't be read
                n = Number(Say("Another thousand to the house of nobody."));
                Answer(n, Gives(Gift("lord_nobody", 1000)));
                Clock();
                woken = Letter();
                _check(Woken(woken) && Refusals(woken).Contains("lord_nobody"), "lieutenant.refused: an answer's only order, refused, wakes it (" + Seen(woken) + ")");
                Answer(Number(woken));
                n = Number(Say("And to me."));
                Answer(n, Gives(Gift("main_hero", 1000)));
                Clock();
                woken = Letter();
                _check(Woken(woken) && Texts(woken, "refused").Count > 0, "lieutenant.refused: so does a gift to myself, refused for another reason (" + Seen(woken) + ")");
                Answer(Number(woken));
                n = Number(Say("A thousand to Girion."));
                int had = _girion.Gold;
                Answer(n, Gives("{\"lord\": \"ruler\", \"do\": \"gift\", \"target\": \"lord_girion\", \"amount\": 1000, \"why\": [\"he\", \"asked\"]}"));
                Clock();
                woken = Letter();
                _check(_girion.Gold == had && Woken(woken) && Texts(woken, "refused").Count == 1, "lieutenant.refused: and an order that can't be read, which is refused before the clock runs (" + Seen(woken) + ")");
            }

            private void RefusedProposes()
            {
                int n = Number(Say("A thousand to the house of nobody."));
                Answer(n, Gives(Gift("lord_nobody", 1000)));
                Clock();
                JObject woken = Letter();
                bool none = string.IsNullOrEmpty(Lieutenant.ProposalWords());
                Answer(Number(woken), Gives(Gift("lord_girion", 7000)));
                Clock();
                _check(Woken(woken) && none && _girion.Gold == 0 && _me.Gold == 500000 && !string.IsNullOrEmpty(Lieutenant.ProposalWords()),
                       "lieutenant.refused: what it would do instead it proposes, even if it writes it as an order: no gold moves, and it waits for my yes (" + _girion.Gold + " with Girion; \"" + Lieutenant.ProposalWords() + "\")");
                JObject yes = Say("Yes, do that.");
                Answer(Number(yes), "\"pending_chat\": " + Number(woken) + ", " + Gives(Gift("lord_girion", 7000), Gift("lord_noone", 500)));
                Clock();
                _check(_girion.Gold == 7000, "lieutenant.refused: with my yes it is done (" + _girion.Gold + " with Girion)");
                JObject again = Letter();
                _check(Woken(again) && Refusals(again).Contains("lord_noone") && !Refusals(again).Contains("lord_nobody"), "lieutenant.refused: and what the game refuses of that answer wakes it anew, with that alone (" + Seen(again) + ")");
            }

            private void RefusedWhileAnswering()
            {
                // I write again before the last order has had its turn: it hears of the refusal after that answer
                int n = Number(Say("A thousand to the house of nobody."));
                Answer(n, Gives(Gift("lord_nobody", 1000)));
                JObject second = Say("And how does the war go?");
                _check(Refusals(second) == "", "lieutenant.refused: words sent before the order had its turn say nothing of it (" + Seen(second) + ")");
                Clock();
                JObject early = Letter();
                _check(early == null, "lieutenant.refused: while it answers another message it isn't woken (" + Seen(early) + ")");
                Answer(Number(second));
                JObject woken = Letter();
                _check(Woken(woken) && Refusals(woken).Contains("lord_nobody"), "lieutenant.refused: that answer in, it is told (" + Seen(woken) + ")");
                Answer(Number(woken));
                Clock();
                JObject more = Letter();
                _check(more == null, "lieutenant.refused: and only then, once (" + Seen(more) + ")");

                // I write a third time first
                n = Number(Say("A thousand to the house of no one."));
                Answer(n, Gives(Gift("lord_noone", 1000)));
                second = Say("And how does the war go?");
                Clock();
                JObject third = Say("Well?");
                _check((string)third?["kind"] != "watch" && Refusals(third).Contains("lord_noone"), "lieutenant.refused: my next words come first: it is told with them (" + Seen(third) + ")");
                Answer(Number(third));
                Clock();
                more = Letter();
                _check(more == null, "lieutenant.refused: and isn't woken for it afterwards (" + Seen(more) + ")");
                JObject fourth = Say("Good.");
                _check(Refusals(fourth) == "", "lieutenant.refused: nor told a second time (" + Seen(fourth) + ")");
                Answer(Number(fourth));

                // two answers wait for the clock together, each with an order refused
                int a = Number(Say("A thousand to the house of nobody.")), b = Number(Say("And one to the house of no one."));
                Answer(a, Gives(Gift("lord_nobody", 1000)));
                Answer(b, Gives(Gift("lord_noone", 1000), Gift("lord_girion", 1000)));
                var heard = new List<JObject>();
                for (int i = 0; i < 20; i++)
                {
                    Turn();
                    JObject l = Letter();
                    if (l == null) { if (Lieutenant.WaitingOrders == 0) break; continue; }
                    heard.Add(l);
                    Answer(Number(l));
                }
                _check(heard.Count >= 1 && heard.All(Woken) && heard.Sum(l => l["refused"].ToString().Split(new[] { "lord_nobody" }, StringSplitOptions.None).Length > 1 ? 1 : 0) == 1
                       && heard.Count(l => Refusals(l).Contains("lord_noone")) == 1, "lieutenant.refused: two answers, each with an order refused: it hears of each once (" + string.Join("; ", heard.Select(Seen)) + ")");
            }

            private void RefusedAtLoad()
            {
                int n = Number(Say("A thousand to the house of nobody."));
                Answer(n, Gives(Gift("lord_nobody", 1000)));
                Load();
                Clock();
                JObject more = Letter();
                _check(more == null, "lieutenant.refused: a save loaded while its orders wait: they are left with that game, and nothing wakes it here (" + Seen(more) + ")");
                // refused already, but not told yet, when the save is loaded
                n = Number(Say("A thousand to the house of no one."));
                Answer(n, Gives(Gift("lord_noone", 1000)));
                Say("And how does the war go?");
                Clock();
                Load();
                Clock();
                more = Letter();
                _check(more == null, "lieutenant.refused: a refusal not told yet stays with the game it was in (" + Seen(more) + ")");
                JObject next = Say("Where are we?");
                _check(Refusals(next) == "", "lieutenant.refused: my first words here say nothing of it either (" + Seen(next) + ")");
            }

            private void RefusedSwitch()
            {
                _check(Settings.LieutenantRefusals, "contract: Settings.LieutenantRefusals is on");
                Put(null, "LieutenantRefusals", false, typeof(Settings));
                try
                {
                    int n = Number(Say("A thousand to the house of nobody."));
                    Answer(n, Gives(Gift("lord_nobody", 1000)));
                    Clock();
                    JObject more = Letter();
                    _check(more == null, "contract: switched off, a refused order wakes nobody (" + Seen(more) + ")");
                }
                finally { Put(null, "LieutenantRefusals", true, typeof(Settings)); }
            }

            // ---------- lieutenant.really-sent ----------

            private void OneAnswer()
            {
                _agent.Latest = Hour(100);
                int n = Number(Say("A thousand to Girion."));
                Answer(n, Gives(Gift("lord_girion", 1000)) + ", " + Sets(Watched("bree")));
                Clock();
                _check(_girion.Gold == 1000 && _agent.Watches.Count == 1 && NotTaken(n) == 0, "lieutenant.really-sent: the answer to my words counts (" + _girion.Gold + " with Girion, " + _agent.Watches.Count + " watch)");
                Answer(n, Gives(Gift("lord_girion", 5000)) + ", " + Sets(Watched("ash")) + ", \"propose\": [" + Gift("lord_girion", 900) + "]");
                Clock();
                _check(_girion.Gold == 1000, "lieutenant.really-sent: a second answer to the same message gives nothing (" + _girion.Gold + " with Girion)");
                _check(_agent.Watches.Count == 1 && _agent.Watches[0].Name == "bree", "lieutenant.really-sent: sets no watch (" + string.Join(", ", _agent.Watches.Select(w => w.Name)) + ")");
                _check(string.IsNullOrEmpty(Lieutenant.ProposalWords()), "lieutenant.really-sent: and proposes nothing (\"" + Lieutenant.ProposalWords() + "\")");
                _check(NotTaken(n) == 1, "contract: it stands in receipts.log as NOT TAKEN (" + NotTaken(n) + " lines)");

                // the second comes while the first one's order still waits for the clock
                n = Number(Say("Two thousand more."));
                Answer(n, Gives(Gift("lord_girion", 2000)));
                Answer(n, Gives(Gift("lord_girion", 3000)));
                Clock();
                _check(_girion.Gold == 3000 && NotTaken(n) == 1, "lieutenant.really-sent: nor if it comes before the first one's order had its turn: the first counts (" + _girion.Gold + " with Girion)");

                // the first answer only said something
                n = Number(Say("What do you think of him?"));
                Answer(n);
                Answer(n, Gives(Gift("lord_girion", 3000)));
                Clock();
                _check(_girion.Gold == 3000 && NotTaken(n) == 1, "lieutenant.really-sent: an answer without an order was the answer too (" + _girion.Gold + " with Girion)");

                // two messages close together, their answers the wrong way round
                int a = Number(Say("Watch the north.")), b = Number(Say("And the south."));
                Answer(b, Sets(Watched("south")));
                Answer(a, Sets(Watched("north")));
                Clock();
                _check(_agent.Watches.Any(w => w.Name == "south") && _agent.Watches.Any(w => w.Name == "north") && NotTaken(a) == 0 && NotTaken(b) == 0,
                       "lieutenant.really-sent: two messages, each with its answer, in whatever order they come (" + string.Join(", ", _agent.Watches.Select(w => w.Name)) + ")");
            }

            private void OnlySent()
            {
                int n = Number(Say("How do we stand?"));
                Answer(n);
                // an answer to a message I haven't written yet
                Answer(n + 1, Gives(Gift("lord_girion", 4000)));
                Clock();
                _check(_girion.Gold == 0 && NotTaken(n + 1) == 1, "lieutenant.really-sent: an answer to a message never sent gives nothing, and receipts.log says so (" + _girion.Gold + " with Girion, " + NotTaken(n + 1) + " lines)");
                int m = Number(Say("A thousand to Girion."));
                _check(m == n + 1, "contract: my next message has the next number (" + m + " after " + n + ")");
                Answer(m, Gives(Gift("lord_girion", 1000)));
                Clock();
                _check(_girion.Gold == 1000, "lieutenant.really-sent: that message sent later, its real answer counts (" + _girion.Gold + " with Girion)");
                Lieutenant.ReadAnswer(WrittenBare("{\"say\": \"Done.\", " + Gives(Gift("lord_girion", 4000)) + "}"), "player_k", out _);
                Clock();
                _check(_girion.Gold == 1000, "lieutenant.really-sent: an answer that names no message gives nothing (" + _girion.Gold + " with Girion)");

                // a file that can't be read is no answer
                n = Number(Say("Another thousand."));
                string half = Path.Combine(_dir, "chat-" + n + ".json");
                File.WriteAllText(half, "{\"chat\": " + n + ", \"carry_out\": true, \"orders\": [{\"lord\": \"ru");
                bool read = Lieutenant.ReadAnswer(half, "player_k", out string why);
                Quiet();
                Answer(n, Gives(Gift("lord_girion", 1000)));
                Clock();
                _check(!read && !string.IsNullOrEmpty(why) && _girion.Gold == 2000, "contract: a file half written is not read, and the whole one after it counts (" + why + "; " + _girion.Gold + " with Girion)");

                // sent before the load, answered after it
                n = Number(Say("Five thousand for Girion."));
                Load();
                Answer(n, Gives(Gift("lord_girion", 5000)));
                Clock();
                _check(_girion.Gold == 2000 && NotTaken(n) == 1, "lieutenant.really-sent: an answer to words said before the load gives nothing (" + _girion.Gold + " with Girion, " + NotTaken(n) + " lines)");
                m = Number(Say("A thousand for Girion."));
                _check(m > n, "lieutenant.really-sent: no number is used a second time after a load (" + m + " after " + n + ")");
                Answer(m, Gives(Gift("lord_girion", 1000)));
                Answer(n, Gives(Gift("lord_girion", 5000)));
                Clock();
                _check(_girion.Gold == 3000, "lieutenant.really-sent: words said in this game are answered as ever, and the old answer still gives nothing (" + _girion.Gold + " with Girion)");
            }

            private string WrittenBare(string json)
            {
                string f = Path.Combine(_dir, "chat-bare.json");
                File.WriteAllText(f, json);
                return f;
            }

            private void OnlyFromItsFolder()
            {
                void Look(RealmAgent a) { Background.Ask(() => { a.Channel.Scan(); return true; }, 20000, out bool _); Quiet(); }
                foreach (RealmAgent a in new[] { _agent, _enemys, _sameRealm }) Look(a);
                int n = Number(Say("A thousand to Girion."));
                string Into(RealmAgent a, int amount) { string f = Written(n, Gives(Gift("lord_girion", amount)), Path.Combine(a.Config.ChannelDir, "orders")); Thread.Sleep(400); Look(a); return f; }
                foreach (var (a, folder, what) in new[] { (_enemys, "mordor", "an enemy realm's agent"), (_sameRealm, "steward", "another agent of my own realm") })
                {
                    int before = NotTaken(n, folder);
                    Into(a, 6000);
                    Clock();
                    _check(_girion.Gold == 0, "lieutenant.really-sent: an answer to me in the folder of " + what + " gives nothing (" + _girion.Gold + " with Girion)");
                    _check(NotTaken(n, folder) == before + 1, "contract: that folder's receipts.log says it was not taken (" + (NotTaken(n, folder) - before) + " lines)");
                }
                string mine = Into(_agent, 1000);
                Clock();
                _check(_girion.Gold == 1000, "lieutenant.really-sent: the real answer, from my lieutenant's own folder, still counts after them (" + _girion.Gold + " with Girion)");
                _check(!File.Exists(mine) && Directory.GetFiles(Path.Combine(Folder, "orders", "done")).Length > 0, "contract: and its file is put away as done");
                Into(_agent, 6000);
                Clock();
                _check(_girion.Gold == 1000 && NotTaken(n) == 1, "lieutenant.really-sent: a second one there gives nothing (" + _girion.Gold + " with Girion, " + NotTaken(n) + " lines)");
            }

            // ---------- lieutenant.watch-held ----------

            private static Snapshot Hour(double hours) => new Snapshot { Hours = hours, Watched = "player_k" };

            /// <summary>The first hour of this load comes.</summary>
            private void FirstHour(double hours)
            {
                RealmAgent a = _agent;
                Snapshot s = Hour(hours);
                Background.Ask(() => { Lieutenant.TakeHeldWatches(a, s, null); return true; }, 20000, out bool _);
                a.Latest = s;
                Quiet();
            }

            private string Kept => _agent.Watches.Count == 0 ? "none" : string.Join(", ", _agent.Watches.Select(w => w.Name + " every " + w.CheckEvery + " h from " + w.LastCheck + " until " + w.Until));

            /// <summary>What the lieutenant hears next: what wakes it, or else what my next words bring.</summary>
            private JObject Next() => Letter() ?? Say("Go on.");

            private void HeldUntilTheHour()
            {
                int n = Number(Say("Tell me every twelve hours how Bree stands."));
                Answer(n, Sets(Watched("bree")));
                JObject told = Next();
                _check(_agent.Watches.Count == 0, "lieutenant.watch-held: a watch given before the game has run an hour isn't set yet (" + Kept + ")");
                _check(!News(told).Contains("bree"), "lieutenant.watch-held: it isn't refused for being early: nothing of that is said (" + Seen(told) + ")");
                Answer(Number(told));
                FirstHour(200);
                Watch w = _agent.Watches.FirstOrDefault(x => x.Name == "bree");
                _check(_agent.Watches.Count == 1 && w != null && w.CheckEvery == 12, "lieutenant.watch-held: that hour come, it is set (" + Kept + ")");
                _check(w != null && w.LastCheck == 200 && w.Until > 200, "lieutenant.watch-held: and its time runs from that hour (" + Kept + ")");
                told = Next();
                _check(!News(told).Contains("refused"), "lieutenant.watch-held: nobody is told that it was refused (" + Seen(told) + ")");
                Answer(Number(told));
                // it was taken up once
                Background.Ask(() => { _agent.Watches.Clear(); return true; }, 20000, out bool _);
                FirstHour(201);
                _check(_agent.Watches.Count == 0, "lieutenant.watch-held: it is set once: ended since, it doesn't come back with the next hour (" + Kept + ")");
                // with an hour behind it, a watch is set at once
                n = Number(Say("And the road north."));
                Answer(n, Sets(Watched("north", 6)));
                _check(_agent.Watches.Count == 1 && _agent.Watches[0].Name == "north" && _agent.Watches[0].LastCheck == 201, "lieutenant.watch-held: once the game has run an hour, a watch is set at once (" + Kept + ")");
            }

            private void HeldWrongOnes()
            {
                int n = Number(Say("Watch Bree, Ashurz and the ford."));
                Answer(n, Sets(Watched("bree"), Watched("bad name"), Watched("ash", 8)));
                JObject early = Letter();
                _check(early == null && _agent.Watches.Count == 0, "lieutenant.watch-held: several given early: none is set or refused before the hour (" + Seen(early) + "; " + Kept + ")");
                int m = Number(Say("And the south."));
                Answer(m, Sets(Watched("south", 24)));
                FirstHour(300);
                _check(string.Join(",", _agent.Watches.Select(x => x.Name).OrderBy(x => x, StringComparer.Ordinal)) == "ash,bree,south", "lieutenant.watch-held: all that are right are set in that hour, of both answers (" + Kept + ")");
                JObject told = Next();
                _check(News(told).Contains("bad name"), "lieutenant.watch-held: the one that is wrong is told then, by its name (" + Seen(told) + ")");
                _check(!News(told).Contains("\"bree\"") && !News(told).Contains("\"ash\"") && !News(told).Contains("\"south\""), "lieutenant.watch-held: and it alone (" + Seen(told) + ")");

                // changed and ended while they wait
                Load();
                n = Number(Say("Watch Bree and Ashurz."));
                Answer(n, Sets(Watched("bree"), Watched("ash", 8)));
                m = Number(Say("Bree every four hours, and leave Ashurz."));
                Answer(m, Sets(Watched("bree", 4), "{\"name\": \"ash\", \"end\": true}"));
                FirstHour(400);
                _check(_agent.Watches.Count == 1 && _agent.Watches[0].Name == "bree" && _agent.Watches[0].CheckEvery == 4, "lieutenant.watch-held: given anew before that hour, a watch is set as last given; one ended meanwhile isn't there (" + Kept + ")");
                told = Next();
                _check(!News(told).Contains("refused"), "lieutenant.watch-held: and none of that is a refusal (" + Seen(told) + ")");
            }

            private void HeldAtLoadAndSave()
            {
                JObject Saved(double hours) { JObject o = null; Background.Ask(() => { o = Watches.ExportAll(hours); return true; }, 20000, out bool _); return o; }
                List<JObject> Mine(double hours) => (Saved(hours)?["player_k"] as JArray ?? new JArray()).OfType<JObject>().ToList();
                int n = Number(Say("Watch Bree."));
                Answer(n, Sets(Watched("bree")));
                List<JObject> kept = Mine(500);
                _check(kept.Count == 1 && (string)kept[0]["name"] == "bree" && (double?)kept[0]["check_every"] == 12, "lieutenant.watch-held: a save made before that hour holds the watch that waits (" + new JArray(kept).ToString(Newtonsoft.Json.Formatting.None) + ")");
                FirstHour(500);
                kept = Mine(500);
                _check(kept.Count == 1 && (string)kept[0]["name"] == "bree", "lieutenant.watch-held: a save made after it holds it once (" + new JArray(kept).ToString(Newtonsoft.Json.Formatting.None) + ")");
                n = Number(Say("Watch Ashurz too."));
                Load();
                kept = Mine(500);
                _check(kept.Count == 0, "lieutenant.watch-held: after a load a save holds none of the game that was left (" + new JArray(kept).ToString(Newtonsoft.Json.Formatting.None) + ")");

                n = Number(Say("Watch Bree."));
                Answer(n, Sets(Watched("bree")));
                Load();
                _check(Mine(600).Count == 0, "lieutenant.watch-held: a load drops those that still wait: a save made then doesn't hold them");
                FirstHour(600);
                JObject told = Next();
                _check(_agent.Watches.Count == 0 && !News(told).Contains("bree"), "lieutenant.watch-held: nor are they set in the first hour of the game loaded (" + Kept + "; " + Seen(told) + ")");
                Answer(Number(told), Sets(Watched("ash", 8)));
                _check(_agent.Watches.Count == 1 && _agent.Watches[0].Name == "ash", "lieutenant.watch-held: a watch given there is set as ever (" + Kept + ")");
            }
        }
    }
}
