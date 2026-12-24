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
        /// Dec 24: my lieutenant gives gold from my clan's treasury, my own purse, to the other clans of my realm. Only it can, only in an answer to my words, and never twice. The whole way
        /// of an answer (its file, the frame, the helper, the clock, the order door, the game's own payment) is walked on the game's own heroes, clans and realm, bare, in an application
        /// domain of its own that finds the game's DLLs in the install (read only, no game started), as SiegeDoorTests does.
        /// </summary>
        private static void LieutenantGoldTests(string channel)
        {
            AppDomain own = AppDomain.CreateDomain("gifts from the ruler's purse", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (LieutenantGoldBench)own.CreateInstanceAndUnwrap(typeof(LieutenantGoldBench).Assembly.FullName, typeof(LieutenantGoldBench).FullName);
                foreach (string line in bench.Run(Path.Combine(channel, "gold-test"))) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
            GoldAfterSaveTests();
        }

        /// <summary>
        /// A save made when an answer's gold was given and the rest of its orders were not (Nov 13: 7 of 85 orders carried out in a second of the clock, the gold first, then the save): the
        /// lieutenant is told only how many orders are gone, so the same gift is refused once, and once only.
        /// </summary>
        private static void GoldAfterSaveTests()
        {
            JObject Line(string kind, int n, double h, JObject gold = null) { var l = new JObject { ["k"] = kind, ["n"] = n, ["h"] = h, ["t"] = "x" }; if (gold != null) l["g"] = gold; return l; }
            JObject Gold(string to, string clan, int amount) => new JObject { ["to"] = to, ["name"] = to, ["clan"] = clan, ["clan_name"] = clan, ["amount"] = amount };
            var talk = new List<JObject>
            {
                Line("carried", 117, 900), Line("heard", 117, 901, Gold("lord_old", "clan_old", 9000)), Line("carried", 119, 1000), Line("heard", 119, 1001, Gold("lord_a", "clan_a", 50000)), Line("heard", 119, 1001)
            };
            string Ask(GoldBook b, int chat, int seen, double amount, double hours, string to = "lord_a")
            {
                var g = new GoldBook.Gift { Order = new object(), Target = to, Wanted = amount, Keep = 0 };
                b.Agree(chat, seen, false, new List<GoldBook.Gift> { g });
                string no = b.Turn(g, 1000000, hours, x => { x.To = x.Name = x.Target; x.Clan = x.ClanName = "clan_" + x.Target.Substring(5); return null; });
                if (no == null) b.Settle(g, true, hours);
                return no;
            }
            var book = new GoldBook();
            List<GoldBook.Gift> paid = book.FromSave(talk, 1);
            string again = Ask(book, 121, -1, 50000, 1003), overlap = Ask(book, 122, -1, 50000, 1003), wanted = Ask(book, 123, 122, 50000, 1004);
            Check(paid.Count == 1 && paid[0].To == "lord_a" && paid[0].Amount == 50000 && paid[0].Of.Chat == 119, "gold: of a save that did not hold all of the last answer, the gold that answer had given is known (" + paid.Count + ")");
            Check(again != null && again.Contains("the same 50,000 by the answer to message #119, before the save") && overlap != null && wanted == null, "gold: the same gift given again after such a save is refused once, and passes once I have written again (" + again + ")");
            var other = new GoldBook();
            other.FromSave(talk, 1);
            Check(Ask(other, 121, -1, 20000, 1003) == null && Ask(other, 122, 121, 9000, 1003, "lord_old") == null, "gold: another amount, or gold of an answer the save held whole, is no such gift");
            var late = new GoldBook();
            late.FromSave(talk, 1);
            Check(Ask(late, 140, -1, 50000, 1001 + GoldBook.AfterSaveHours + 1) == null, "gold: nor is one asked for days later");
        }
    }

    /// <summary>My lieutenant's gifts from my purse, in a domain that has the game's DLLs. Each line it returns is a check: "+" or "-", then its words.</summary>
    internal sealed class LieutenantGoldBench : MarshalByRefObject
    {
        public string[] Run(string dir)
        {
            InstalledGame.Find();
            return Checks(dir);
        }

        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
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

        private static string[] Checks(string dir)
        {
            var lines = new List<string>();
            void Check(bool ok, string what) => lines.Add((ok ? "+" : "-") + "gold: " + what);
            try { Gifts(dir, Check); }
            catch (Exception e) { Check(false, "the gifts could not be tried on the game's own types: " + e.ToString().Replace("\r\n", " | ")); }
            return lines.ToArray();
        }

        /// <summary>Another mod that listens to payments and fails.</summary>
        private sealed class Fails : CampaignEventReceiver
        {
            public bool Now;
            public override void OnHeroOrPartyTradedGold((Hero, PartyBase) giver, (Hero, PartyBase) recipient, (int, string) goldAmount, bool showNotification)
            {
                if (Now) throw new InvalidOperationException("a listener failed");
            }
        }

        private static void Gifts(string dir, Action<bool, string> check)
        {
            Directory.CreateDirectory(dir);
            Settings.AgentDir = Path.Combine(dir, "channel");
            Settings.Agent = "live";

            // a campaign with a clock, one realm of three clans, mine among them, and their lords; nobody leads a party
            var campaign = Bare<Campaign>();
            object time = FormatterServices.GetUninitializedObject(typeof(Campaign).Assembly.GetType("TaleWorlds.CampaignSystem.MapTimeTracker"));
            Put(null, "TimeTicksPerHour", 1000L, typeof(CampaignTime));
            Put(time, "_numTicks", Field(typeof(CampaignTime), "_numTicks").GetValue(CampaignTime.Hours(112000)));
            Put(campaign, "MapTimeTracker", time);
            var fails = new Fails();
            Put(campaign, "CampaignEventDispatcher", Activator.CreateInstance(typeof(CampaignEventDispatcher), All, null, new object[] { new CampaignEventReceiver[] { fails } }, null));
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
            Clan House(string id)
            {
                var c = Bare<Clan>();
                c.StringId = id;
                Put(c, "_kingdom", realm);
                Put(c, "_heroesCache", new MBList<Hero>());
                clans.Add(c);
                return c;
            }
            Hero Lord(string id, Clan of, bool leads, int gold)
            {
                var h = Bare<Hero>();
                h.StringId = id;
                Put(h, "_clan", of);
                if (leads) Put(of, "_leader", h);
                ((MBList<Hero>)of.Heroes).Add(h);
                heroes.Add(h);
                h.Gold = gold;
                return h;
            }
            Clan mine = House("clan_mine"), girion = House("clan_girion"), brand = House("clan_brand");
            Hero me = Lord("main_hero", mine, true, 0), cousin = Lord("lord_cousin", mine, false, 0), g = Lord("lord_girion", girion, true, 0), son = Lord("lord_son", girion, false, 0), b = Lord("lord_brand", brand, true, 0);
            Put(campaign, "PlayerDefaultFaction", mine);
            var body = Bare<CharacterObject>();
            Put(body, "_heroObject", me);
            var game = Bare<Game>();
            Put(game, "PlayerTroop", body);
            Put(null, "_current", game, typeof(Game));
            Bridge.Seats = new List<Kingdom> { realm };

            // ---------- the way an answer goes ----------
            bool Until(Func<bool> done, bool clock)
            {
                for (int w = 0; w < 2000; w++)
                {
                    Background.DrainToUi(50);
                    if (clock) Background.DrainToMain(50);
                    if (done()) return true;
                    Thread.Sleep(5);
                }
                return false;
            }
            // whatever went before has run its course; clock: the game's clock runs meanwhile
            void Settle(bool clock = true)
            {
                bool through = false;
                Background.ToUi.Enqueue(() => { Background.PostFirst("marker", () => { if (clock) Background.ToMain.Enqueue(() => through = true); else through = true; }); });
                if (!Until(() => through, clock)) check(false, "the marker came through the queues within ten seconds");
            }
            void Load()
            {
                int next = Background.NewGame();
                Lieutenant.Reset();
                Lieutenant.Restore(null);
                Background.PostNewGame(next, () => { });
                Background.Ask(() => true, 20000, out bool _);
            }
            string Receipts()
            {
                Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out _);
                string f = Path.Combine(dir, "channel", "receipts.log");
                if (!File.Exists(f)) return "";
                using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var sr = new StreamReader(fs)) return sr.ReadToEnd();
            }
            string Receipt(int n, int order = 1) => Receipts().Split('\n').LastOrDefault(l => l.Contains("chat-" + n + ".json order " + order + " ("))?.Trim() ?? "(no receipt)";
            void Answer(int n, string orders, string rest = "\"carry_out\": true")
            {
                string f = Path.Combine(dir, "chat-" + n + ".json");
                File.WriteAllText(f, "{\"chat\": " + n + ", \"pending_chat\": -1, \"say\": \"Done.\", " + rest + ", \"orders\": [" + orders + "]}");
                Lieutenant.ReadAnswer(f, "player_k", out _);
            }
            string Gift(string to, int amount, string more = "", string from = "ruler") => "{\"lord\": \"" + from + "\", \"do\": \"gift\", \"target\": \"" + to + "\", \"amount\": " + amount + more + "}";
            void Purses(int my) { me.Gold = my; g.Gold = son.Gold = b.Gold = cousin.Gold = 0; }
            string Gold() => me.Gold + "/" + g.Gold + "/" + son.Gold + "/" + b.Gold;
            int at = 0;
            // my words, sent now; the number of the message
            int Say() { Lieutenant.Sent(++at); return at; }

            // ---------- given, once, by its answer only ----------
            Load();
            Purses(100000);
            int n1 = Say();
            Answer(n1, Gift("lord_girion", 50000));
            Settle(false);
            string before = Gold(), waits = LieutenantGold.WaitingWords();
            Settle();
            string first = Receipt(n1);
            check(before == "100000/0/0/0" && waits == "50,000 to lord_girion [lord_girion]" && Gold() == "50000/50000/0/0" && LieutenantGold.WaitingWords() == null,
                  "a gift I asked for waits for the clock, told as waiting, and is then paid from my purse into the clan leader's (" + before + ", " + waits + ", " + Gold() + ")");
            check(first.Contains(": APPLIED. your ruler gave 50,000 to lord_girion [lord_girion], leader of clan_girion: lord_girion now has 50,000, and 50,000 is left in your ruler's purse"), "its receipt says what was given, to whom, and what is left (" + first + ")");

            int n2 = Say();
            Answer(n2, Gift("lord_son", 5000, from: "main_hero") + ", " + Gift("lord_brand", 6000));
            Settle();
            check(Gold() == "39000/50000/5000/6000", "a lord of another clan by name, and another clan beside, my own id naming me as well as \"ruler\" (" + Gold() + ")");

            // ---------- two messages close together: the case of Dec 21 ----------
            Purses(500000);
            int a1 = Say(), a2 = Say();
            Answer(a1, Gift("lord_girion", 50000));
            Settle();
            Answer(a2, Gift("lord_girion", 50000) + ", " + Gift("lord_son", 7000) + ", " + Gift("lord_brand", 20000));
            Settle();
            string twice = Receipt(a2);
            check(Gold() == "430000/50000/0/20000", "two messages before the first answer: the clan that answer gave gold to gets none by the second, whoever of it is named, and another clan does (" + Gold() + ")");
            check(twice.Contains(": REFUSED. no gold left your ruler's purse for lord_girion (50,000 asked): clan_girion got 50,000 (lord_girion) by the answer to message #" + a1 + ", which had not been read yet when message #" + a2 + " was written"),
                  "and the receipt says why (" + twice + ")");
            int a3 = Say();
            Answer(a3, Gift("lord_girion", 50000));
            Settle();
            check(Gold() == "380000/100000/0/20000", "words written after I had read it can give as much again (" + Gold() + ")");

            // the clock stands still: the lieutenant takes the gift for lost and gives it again
            Purses(500000);
            int c1 = Say();
            Answer(c1, Gift("lord_brand", 40000));
            Settle(false);
            int c2 = Say();
            Answer(c2, Gift("lord_brand", 40000) + ", " + Gift("lord_girion", 1000));
            Settle(false);
            int c3 = Say();
            Answer(c3, Gift("lord_brand", 3000));
            Settle();
            string still = Receipt(c2);
            check(Gold() == "456000/1000/0/43000" && still.Contains("still waited for the clock when this one was agreed to"), "the same gift again while the first waits for the clock is paid once; another amount on top is another gift (" + Gold() + " | " + still + ")");

            // the same answer read twice, and the same lord twice in an answer
            Purses(500000);
            int d1 = Say();
            Answer(d1, Gift("lord_girion", 10000) + ", " + Gift("lord_girion", 10000));
            Settle();
            string inOne = Gold();
            Answer(d1, Gift("lord_brand", 10000));
            Settle();
            check(inOne == "490000/10000/0/0" && Gold() == inOne, "a lord named twice in an answer gets it once, and a second answer to the same message gives nothing (" + inOne + ", " + Gold() + ")");

            // ---------- a purse too small ----------
            Purses(55000);
            int e1 = Say();
            Answer(e1, Gift("lord_girion", 30000) + ", " + Gift("lord_brand", 30000));
            Settle();
            string both = Gold(), little = Receipt(e1);
            int e2 = Say();
            Answer(e2, Gift("lord_girion", 50000));
            Settle();
            string one = Gold(), most = Receipt(e2);
            int e3 = Say();
            Answer(e3, Gift("lord_girion", 50000, ", \"keep\": 5000"));
            Settle();
            check(both == "55000/0/0/0" && little.Contains("the 2 gifts of this answer come to 60,000, and the purse holds 55,000 and keeps at least 10,000, so it can give 45,000 at most: none of them was made"),
                  "gifts that together come to more than I can give are none of them made, with the numbers (" + both + " | " + little + ")");
            check(one == "55000/0/0/0" && most.Contains("so it can give 45,000 at most") && Gold() == "5000/50000/0/0", "nor is one alone given in part; with another \"keep\" it is given (" + most + ", " + Gold() + ")");

            // ---------- who never gets it, and who never gives it ----------
            Purses(500000);
            int f1 = Say();
            Answer(f1, Gift("main_hero", 1000) + ", " + Gift("lord_cousin", 1000) + ", " + Gift("lord_nobody", 1000) + ", " + "{\"lord\": \"ruler\", \"do\": \"gift\", \"target\": \"lord_brand\"}" + ", "
                       + "{\"lord\": \"lord_girion\", \"do\": \"gift\", \"target\": \"main_hero\", \"amount\": 1}");
            Settle();
            check(Gold() == "500000/0/0/0" && cousin.Gold == 0 && Enumerable.Range(1, 5).All(i => Receipt(f1, i).Contains(": REFUSED. ")),
                  "nothing goes to me, my own clan, a stranger, or without an amount, nor from another lord to me (" + Gold() + " | " + string.Join(" | ", Enumerable.Range(1, 5).Select(i => Receipt(f1, i))) + ")");

            string Agent(string json)
            {
                AgentChannel.AgentOrder o = AgentChannel.OrderFrom(JObject.Parse(json), null, 7, "poke-7.json");
                o.Realm = "player_k";
                string got = null;
                Orders.FromAgent(o, (status, reason) => got = status + ": " + reason);
                return got;
            }
            g.Gold = 60000;
            string byId = Agent(Gift("lord_brand", 1000, from: "main_hero")), byWord = Agent(Gift("lord_brand", 1000)),
                   then = Agent("{\"lord\": \"lord_girion\", \"do\": \"gift\", \"target\": \"lord_brand\", \"amount\": 100, \"then\": " + Gift("lord_brand", 1000, from: "main_hero") + "}");
            check(me.Gold == 500000 && byId.StartsWith("refused: the gift order never takes from", StringComparison.Ordinal) && byWord.StartsWith("refused: ", StringComparison.Ordinal)
                  && then.StartsWith("applied: ", StringComparison.Ordinal) && then.Contains("His next order (then) was not given: the gift order never takes from") && b.Gold == 100,
                  "an agent of my own realm cannot give my gold, by my id, as \"ruler\", or as a next order; its own lords' it can (" + byId + " | " + byWord + " | " + then + ")");

            // the lieutenant woken by its watches: I said nothing
            Purses(500000);
            var fromWatches = (Dictionary<int, bool>)Field(typeof(Lieutenant), "WatchMessages").GetValue(null);
            int w1 = Say();
            fromWatches[w1] = false;
            Answer(w1, Gift("lord_brand", 25000));
            Settle();
            check(Gold() == "500000/0/0/0" && Lieutenant.ProposalWords().Contains("25,000 gold from your own purse to lord_brand (clan_brand), keeping at least 10,000"),
                  "an answer to its watches gives none of my gold: the gift waits for my yes, with its amount (" + Gold() + " | " + Lieutenant.ProposalWords().Replace("\n", " ") + ")");
            Answer(w1, Gift("lord_brand", 25000));
            Settle();
            check(Gold() == "500000/0/0/0", "nor does a second answer to that message (" + Gold() + ")");

            // ---------- a save loaded ----------
            int l1 = Say();
            Answer(l1, Gift("lord_brand", 25000));
            Settle(false);
            Load();
            Settle();
            int l2 = Say();
            Load();
            Answer(l2, Gift("lord_brand", 25000));
            Settle();
            check(Gold() == "500000/0/0/0" && LieutenantGold.WaitingWords() == null, "a gift still waiting when a save is loaded, or answered only after it, is not paid in the loaded game (" + Gold() + ")");

            // a save made with the gold given and the rest of the answer not: the conversation it holds tells which gold
            int s1 = Say();
            Answer(s1, Gift("lord_brand", 25000));
            Settle();
            Lieutenant.NotInSave("S", 3, 1);
            string told = string.Join(" | ", Lieutenant.LoadNotes());
            int s2 = Say();
            Answer(s2, Gift("lord_brand", 25000));
            Settle();
            string held = Gold();
            check(told.Contains("Gold given from your ruler's purse just before that save was made is in this game") && told.Contains("25,000 to lord_brand [lord_brand] (your answer to message #" + s1 + ")") && held == "475000/0/0/25000",
                  "after a load of a save that held an answer's gold and not all its orders, the lieutenant is told of that gold, and the same gift again is refused (" + told + " | " + held + " | " + Receipt(s2) + ")");

            // ---------- something that listens to the payment fails after the gold has moved ----------
            Purses(100000);
            fails.Now = true;
            int x1 = Say();
            Answer(x1, Gift("lord_girion", 50000));
            Settle();
            fails.Now = false;
            check(Gold() == "50000/50000/0/0" && Receipt(x1).Contains(": APPLIED. "), "gold that has moved is told as given even when something else fails on it (" + Gold() + " | " + Receipt(x1) + ")");
        }
    }
}
