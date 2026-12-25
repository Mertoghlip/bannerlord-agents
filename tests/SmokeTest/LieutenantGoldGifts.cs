using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using BannerlordAgents;
using BannerlordAgents.Garrisons;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Settlements.Buildings;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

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
                Line("carried", 117, 900), Line("heard", 117, 901, Gold("lord_old", "clan_old", 9000)), Line("carried", 119, 1000), Line("heard", 119, 1001, Gold("lord_a", "clan_a", 50000)), Line("heard", 119, 1001),
                Line("carried", 120, 1001)   // an answer with only a tool: nothing of it waits for the clock, so the save's file does not name it
            };
            string Ask(GoldBook b, int chat, int seen, double amount, double hours, string to = "lord_a")
            {
                var g = new GoldBook.Gift { Order = new object(), Target = to, Wanted = amount, Keep = 0 };
                string Who(GoldBook.Gift x) { x.To = x.Name = x.Target; x.Clan = x.ClanName = "clan_" + x.Target.Substring(5); return null; }
                b.Sent(chat, seen, false);
                b.Agree(chat, false, new List<GoldBook.Gift> { g }, Who);
                b.Turn(g, 1000000, hours, Who);
                b.Settle(g, g.Refusal == null, hours);
                return g.Refusal;
            }
            var book = new GoldBook();
            int[] cut = { 119 };
            List<GoldBook.Gift> paid = book.FromSave(talk, cut);
            string again = Ask(book, 121, -1, 50000, 1003), overlap = Ask(book, 122, -1, 50000, 1003), wanted = Ask(book, 123, 122, 50000, 1004);
            Check(paid.Count == 1 && paid[0].To == "lord_a" && paid[0].Amount == 50000 && paid[0].Of.Chat == 119, "gold: of a save that did not hold all of the last answer, the gold that answer had given is known (" + paid.Count + ")");
            Check(again != null && again.Contains("50,000 has been given to lord_a by the answer to message #119, before the save") && overlap != null && wanted == null, "gold: the same gift given again after such a save is refused once, and passes once I have written again (" + again + ")");
            var other = new GoldBook();
            other.FromSave(talk, cut);
            Check(Ask(other, 121, -1, 20000, 1003) == null && Ask(other, 122, 121, 9000, 1003, "lord_old") == null, "gold: another amount, or gold of an answer the save held whole, is no such gift");
            var late = new GoldBook();
            late.FromSave(talk, cut);
            Check(Ask(late, 140, -1, 50000, 1001 + GoldBook.AfterSaveHours + 1) == null, "gold: nor is one asked for days later");
            // the book itself refuses a second answer to one message, should one ever come this far (Lieutenant takes none)
            var twice = new GoldBook();
            Ask(twice, 5, -1, 10000, 10);
            var again5 = new GoldBook.Gift { Order = new object(), Target = "lord_a", Wanted = 10000, Keep = 0 };
            twice.Agree(5, true, new List<GoldBook.Gift> { again5 }, x => { x.To = x.Name = x.Target; x.Clan = x.ClanName = "clan_a"; return null; });
            Check(again5.Refusal != null && again5.Refusal.Contains("message #5 had been answered already, and 10,000 to lord_a has been given by that answer; its gold is given once") && again5.Advice.StartsWith("Give more only if your ruler asks"),
                  "gold: a second answer to one message gives none, and says what has been given (" + again5.Refusal + ")");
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
            // two lords of one name, in a third clan
            Clan twins = House("clan_twins");
            Hero one1 = Lord("lord_t1", twins, true, 0), two2 = Lord("lord_t2", twins, false, 0);
            foreach (Hero twin in new[] { one1, two2 }) Put(twin, "_name", Activator.CreateInstance(Field(typeof(Hero), "_name").FieldType, "Dushgar", null));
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
            int Say(bool fromFile = false) { Lieutenant.Sent(++at, fromFile); return at; }

            // ---------- given, once, by its answer only ----------
            Load();
            Purses(100000);
            // nothing said yet in this session: a late answer can only be of one before
            Answer(300, Gift("lord_girion", 50000));
            Settle();
            string older = Receipts().Split('\n').LastOrDefault(l => l.Contains("chat-300.json"))?.Trim() ?? "(nothing)";
            check(Gold() == "100000/0/0/0" && older.Contains("NOT TAKEN. It answers message #300, from before this game was loaded"), "an answer left from the session before is not taken, and not called one to a message never sent (" + older + ")");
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
            check(twice.Contains(": REFUSED. no gold left your ruler's purse for lord_girion (50,000 asked): 50,000 has been given to lord_girion by the answer to message #" + a1 + ", which had not been read yet when message #" + a2 + " was written. Give more only if your ruler asks for more on top of that"),
                  "and the receipt says why (" + twice + ")");
            int a3 = Say();
            Answer(a3, Gift("lord_girion", 50000));
            Settle();
            check(Gold() == "380000/100000/0/20000", "words written after I had read it can give as much again (" + Gold() + ")");

            // ---------- the clock stands still while I write: a gift that waits can still be changed or taken back ----------
            // my words, answered at once, the clock not running
            int Asked(string orders) { int n = Say(); Answer(n, orders); Settle(false); return n; }
            // the lieutenant takes the gift for lost and gives it again
            Purses(500000);
            int c1 = Asked(Gift("lord_brand", 40000));
            Asked(Gift("lord_brand", 40000) + ", " + Gift("lord_girion", 1000));
            Settle();
            check(Gold() == "459000/1000/0/40000" && Receipt(c1).Contains("put 40,000 in its place before it was paid"), "the same gift again while the first waits for the clock is paid once (" + Gold() + " | " + Receipt(c1) + ")");
            // "make it 30,000", then "20,000 more", said as the new whole; the other gift of the first answer stands
            Purses(500000);
            int k1 = Asked(Gift("lord_girion", 50000) + ", " + Gift("lord_brand", 5000)), k2 = Asked(Gift("lord_girion", 30000));
            string now30 = LieutenantGold.WaitingWords();
            int k3 = Asked(Gift("lord_girion", 50000));
            Settle();
            check(Gold() == "445000/50000/0/5000" && now30 == "5,000 to lord_brand [lord_brand]; 30,000 to lord_girion [lord_girion]" && Receipt(k1).Contains(": REFUSED. ") && Receipt(k2).Contains(": REFUSED. ")
                  && Receipt(k3).Contains("your ruler gave 50,000 to lord_girion") && Receipt(k3).Contains("in place of the 30,000 of your answer to message #" + k2 + ", which was not paid"),
                  "a new amount for a lord whose gift still waits takes its place, again and again, and only the last is paid (" + Gold() + " | " + now30 + " | " + Receipt(k3) + ")");
            // "don't give it after all"
            Purses(500000);
            int t1 = Asked(Gift("lord_girion", 50000)), t2 = Asked(Gift("lord_girion", 0));
            string none = LieutenantGold.WaitingWords();
            Settle();
            check(Gold() == "500000/0/0/0" && none == null && Receipt(t1).Contains("took it back before it was paid") && Receipt(t2).Contains(": APPLIED. the gift of 50,000 to lord_girion [lord_girion], leader of clan_girion, from your answer to message #" + t1 + ", was taken back"),
                  "an amount of 0 takes back a gift that still waits (" + Gold() + " | " + Receipt(t1) + " | " + Receipt(t2) + ")");
            // "no, Brand instead", in either order
            int i1 = Asked(Gift("lord_girion", 50000));
            Asked(Gift("lord_brand", 50000) + ", " + Gift("lord_girion", 0));
            Settle();
            check(Gold() == "450000/0/0/50000", "\"Brand instead\" is one gift taken back and one given (" + Gold() + " | " + Receipt(i1) + ")");
            // the first answer not read yet, its gift still waiting: the correction counts, and one repeated by mistake too
            Purses(500000);
            int o1 = Say(), o2 = Say();
            Answer(o1, Gift("lord_girion", 50000) + ", " + Gift("lord_brand", 8000));
            Answer(o2, Gift("lord_girion", 30000) + ", " + Gift("lord_brand", 8000));
            Settle();
            check(Gold() == "462000/30000/0/8000", "so does one written before the first answer came, and what it repeats is paid once (" + Gold() + ")");

            // the window closed before the answer came: the gift it was to change is paid by then
            Purses(500000);
            Asked(Gift("lord_girion", 50000));
            int p2 = Say();
            Settle();
            Answer(p2, Gift("lord_girion", 30000));
            Settle();
            check(Gold() == "450000/50000/0/0" && Receipt(p2).Contains("which still waited for the clock when message #" + p2 + " was written, so this gift was meant in its place. Give more only if your ruler asks for more on top of that"),
                  "a correction that comes after the gift was paid pays nothing on top (" + Gold() + " | " + Receipt(p2) + ")");
            Asked(Gift("lord_son", 50000));
            int q2 = Say();
            Settle();
            Answer(q2, Gift("lord_son", 0) + ", " + Gift("lord_brand", 50000));
            Settle();
            check(Gold() == "400000/50000/50000/0" && Receipt(q2).Contains("was not taken back: 50,000 has been given to lord_son") && Receipt(q2, 2).Contains("this one may have been meant in its place"),
                  "nor does \"Brand instead\": with the first paid by then, Brand gets nothing until I say so again (" + Gold() + " | " + Receipt(q2) + " | " + Receipt(q2, 2) + ")");
            check(Receipt(q2, 2).Contains("Tell your ruler what has been given, and give this only when your ruler says so"), "and the lieutenant is told to wait for my word on it");
            int q3 = Asked(Gift("lord_brand", 50000));
            Settle();
            check(Gold() == "350000/50000/50000/50000", "and then it does (" + Gold() + " | " + Receipt(q3) + ")");

            // "split it, 25,000 each with Brand": in time, too late, and with the first answer not read yet
            string split = Gift("lord_girion", 25000) + ", " + Gift("lord_brand", 25000);
            Purses(500000);
            Asked(Gift("lord_girion", 50000));
            Asked(split);
            Settle();
            string inTime = Gold();
            Purses(500000);
            Asked(Gift("lord_girion", 50000));
            int z2 = Say();
            Settle();
            Answer(z2, split);
            Settle();
            string tooLate = Gold(), brands = Receipt(z2, 2);
            // the other way round in the answer
            Purses(500000);
            Asked(Gift("lord_girion", 50000));
            int z3 = Say();
            Settle();
            Answer(z3, Gift("lord_brand", 25000) + ", " + Gift("lord_girion", 25000));
            Settle();
            string turned = Gold();
            check(inTime == "450000/25000/0/25000" && tooLate == "450000/50000/0/0" && turned == tooLate && brands.Contains("the same answer was to make smaller a gift to lord_girion, which could not be done, and this one may have been meant in its place")
                  && brands.Contains("give this only when your ruler says so"), "a gift split with another lord pays the split in time, and nothing on top too late (" + inTime + " | " + tooLate + " | " + turned + " | " + brands + ")");
            Purses(500000);
            int j1 = Say(), j2 = Say();
            Answer(j1, Gift("lord_girion", 50000));
            Settle();
            Answer(j2, split);
            Settle();
            string flightPaid = Gold();
            Purses(500000);
            int j3 = Say(), j4 = Say();
            Answer(j3, Gift("lord_girion", 50000));
            Answer(j4, split);
            Settle();
            check(flightPaid == "450000/50000/0/0" && Gold() == "450000/25000/0/25000", "so with two messages before the first answer, paid by then or not (" + flightPaid + " | " + Gold() + ")");
            // a change to more, or to as much, is no split: another lord's gift beside it is made
            Purses(500000);
            Asked(Gift("lord_girion", 50000));
            int z4 = Say();
            Settle();
            Answer(z4, Gift("lord_girion", 70000) + ", " + Gift("lord_brand", 6000));
            Settle();
            check(Gold() == "444000/50000/0/6000", "a change to more that comes too late is refused alone (" + Gold() + ")");

            // two gifts to one clan in an answer not read yet, one of them changed: the change is not lost for the other's sake
            Purses(500000);
            int m1 = Say(), m2 = Say();
            Answer(m1, Gift("lord_girion", 50000) + ", " + Gift("lord_son", 5000));
            Answer(m2, Gift("lord_girion", 30000));
            Settle();
            string kept = Gold();
            // but what took the place of a gift that would have been refused itself is refused too
            Purses(500000);
            int m3 = Say(), m4 = Say(), m5 = Say();
            Answer(m3, Gift("lord_girion", 50000));
            Settle();
            Answer(m4, Gift("lord_girion", 30000));
            Answer(m5, Gift("lord_girion", 20000));
            Settle();
            check(kept == "465000/30000/5000/0" && Gold() == "450000/50000/0/0", "one of two gifts to a clan can be changed before their answer is read, and a chain of changes pays nothing on top of a gift paid (" + kept + " | " + Gold() + ")");

            // the same answer read twice, and the same lord twice in an answer
            Purses(500000);
            int d1 = Say();
            Answer(d1, Gift("lord_girion", 10000) + ", " + Gift("lord_girion", 10000));
            Settle();
            string inOne = Gold();
            Answer(d1, Gift("lord_brand", 10000));
            Settle();
            string second = Receipts().Split('\n').LastOrDefault(l => l.Contains("chat-" + d1 + ".json: "))?.Trim() ?? "";
            Answer(d1, Gift("lord_girion", 10000));
            Settle();
            check(inOne == "490000/10000/0/0" && Gold() == inOne && second.Contains("NOT TAKEN. Message #" + d1 + " has been answered already"), "a lord named twice in an answer gets it once, and a second answer to the same message gives nothing (" + inOne + ", " + Gold() + " | " + second + ")");
            check(Receipts().Split('\n').Count(l => l.Contains("chat-" + d1 + ".json: NOT TAKEN")) == 1, "however often its file is read, that is said once");

            // the answer to my later words read before the one to the earlier: its gold would undo what those words changed
            Purses(500000);
            int turn1 = Say(), turn2 = Say();
            Answer(turn2, Gift("lord_girion", 30000));
            Answer(turn1, Gift("lord_girion", 50000) + ", " + Gift("lord_brand", 20000));
            Settle();
            string outOfTurn = Receipts().Split('\n').LastOrDefault(l => l.Contains("chat-" + turn1 + ".json order 1"))?.Trim() ?? "";
            check(Gold() == "470000/30000/0/0" && outOfTurn.Contains("the answer to later words of your ruler's was taken before this one") && !outOfTurn.Contains("answered already"), "an answer read after the one to my later words gives no gold, and says why (" + Gold() + " | " + outOfTurn + ")");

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

            // by an id or a whole name only
            int h1 = Asked(Gift("girion", 1000) + ", " + Gift("lord_", 1000) + ", " + Gift("dushgar", 1000) + ", " + Gift("DUSH", 1000));
            Settle();
            check(Gold() == "500000/0/0/0" && one1.Gold + two2.Gold == 0 && Receipt(h1).Contains("no lord's whole name is girion, and gold goes only by an id or a whole name: lord_girion [lord_girion] of clan_girion")
                  && Receipt(h1, 2).Contains("lord_brand [lord_brand]") && Receipt(h1, 3).Contains("several lords are called dushgar: Dushgar [lord_t1] of clan_twins, Dushgar [lord_t2] of clan_twins") && Receipt(h1, 4).Contains(": REFUSED. "),
                  "a part of a name, or one that fits two lords, is refused with those it fits (" + Receipt(h1) + " | " + Receipt(h1, 3) + ")");
            // a lord who cannot be looked up (he has no clan, and the game fails on the way to his home)
            var beyond = Bare<Hero>();
            beyond.StringId = "lord_beyond";
            heroes.Add(beyond);
            int v1 = Asked(Gift("lord_beyond", 3000) + ", " + Gift("lord_girion", 2000));
            Settle();
            heroes.Remove(beyond);
            check(Gold() == "498000/2000/0/0" && Receipt(v1).Contains(": REFUSED. ") && Receipt(v1).Contains("looking up lord_beyond failed") && Receipt(v1, 2).Contains(": APPLIED. "),
                  "a look-up that fails ends its own gift, and the next one reaches its lord (" + Gold() + " | " + Receipt(v1) + " | " + Receipt(v1, 2) + ")");
            // however a gift comes to have nobody to go to, no gold leaves
            Purses(500000);
            int u1 = Asked(Gift("lord_girion", 2000));
            GoldBook.Gift lost = LieutenantGold.Book.Standing[0];
            lost.Of.Weighed = true;
            lost.Hero = null;
            Settle();
            check(Gold() == "500000/0/0/0" && Receipt(u1).Contains("there is nobody to give it to"), "a gift with nobody to go to moves no gold (" + Gold() + " | " + Receipt(u1) + ")");

            // a number never sent, and the lieutenant's own next answer after it
            Answer(at + 50, Gift("lord_girion", 2000));
            Settle();
            string unsent = Gold(), left = Receipts().Split('\n').LastOrDefault(l => l.Contains("chat-" + (at + 50) + ".json"))?.Trim() ?? "(nothing)";
            Asked(Gift("lord_girion", 2000));
            Settle();
            check(unsent == "500000/0/0/0" && left.Contains("NOT TAKEN") && left.Contains("which was never sent") && Gold() == "498000/2000/0/0", "an answer to a number never sent is not taken, and does not stand in the way of the next (" + unsent + " | " + left + " | " + Gold() + ")");
            // the same file from the folder of another agent, one of my own realm
            Purses(500000);
            string Dropped(string kind)
            {
                int n = Say();
                string folder = Path.Combine(dir, "folder-" + kind), file = Path.Combine(folder, "orders", "chat-" + n + ".json");
                var agent = new RealmAgent(new AgentConfig { Realm = "player_k", Kind = kind, Mode = "live", ChannelDir = folder });
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                Background.Ask(() => { agent.Channel.Scan(); return true; }, 20000, out _);   // the first look sets aside what is older than the session
                File.WriteAllText(file, "{\"chat\": " + n + ", \"say\": \"Done.\", \"carry_out\": true, \"orders\": [" + Gift("lord_girion", 2000) + "]}");
                File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddSeconds(-1));
                Background.Ask(() => { agent.Channel.Scan(); return true; }, 20000, out _);
                Settle();
                Background.Ask(() => { agent.Channel.Close(); Files.FlushAll(); return true; }, 20000, out _);
                return (File.Exists(file) ? "still there" : "read") + ", " + Gold();
            }
            string realmAgent = Dropped("realm"), lieutenants = Dropped("lieutenant");
            check(realmAgent == "read, 500000/0/0/0" && lieutenants == "read, 498000/2000/0/0", "an answer to my words is taken from the lieutenant's folder only (another agent's: " + realmAgent + "; the lieutenant's: " + lieutenants + ")");

            // words left in a file for a load go out as mine, but I did not type them
            Purses(500000);
            int y1 = Say(true);
            Answer(y1, Gift("lord_girion", 2000) + ", " + "{\"lord\": \"lord_girion\", \"do\": \"gift\", \"target\": \"lord_nobody\", \"amount\": 1}");
            Settle();
            string fromFile = Gold() + " | " + Lieutenant.ProposalWords().Replace("\n", " ");
            int y2 = Say(true), y3 = Say();
            Answer(y3, Gift("lord_girion", 2000));
            Settle();
            string among = Gold();
            int y4 = Say();
            Answer(y4, Gift("lord_girion", 2000));
            Settle();
            check(fromFile == "500000/0/0/0 | Waiting for your answer: - 2,000 gold from your own purse to lord_girion (clan_girion), keeping at least 10,000" && !Receipt(y1).Contains("no receipt") && among == "500000/0/0/0" && Gold() == "498000/2000/0/0",
                  "words from a file lead only to a proposal of my gold, their other orders are given, and so with words I typed before they were answered; my yes after it gives it (" + fromFile + " | " + among + " | " + Gold() + " | #" + y2 + ")");
            Purses(500000);
            Settle();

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

            // ---------- gold for building at my castles (Dec 25): the whole amount that is to lie there ----------
            Bridge.Configs = new List<AgentConfig> { new AgentConfig { Realm = "player_k", Kind = "lieutenant", Mode = "live" } };
            MBObjectManager.Init();
            MBObjectManager.Instance.RegisterType<Settlement>("Settlement", "Settlements", 4u);
            Town Castle(string id, Clan of)
            {
                var t = Bare<Town>();
                Put(t, "_isCastle", true);
                Put(t, "_ownerClan", of);
                Put(t, "Buildings", new MBList<Building>());
                Put(t, "BuildingsInProgress", new Queue<Building>());
                var s = Bare<Settlement>();
                s.StringId = id;
                s.Town = t;
                Put(s, "SettlementComponent", t);
                Put(t, "_owner", Bare<PartyBase>());
                Put(Field(typeof(Town), "_owner").GetValue(t), "Settlement", s);
                MBObjectManager.Instance.RegisterObject(s);
                return t;
            }
            Town keep = Castle("castle_mine", mine), hold = Castle("castle_two", mine), theirs = Castle("castle_theirs", girion);
            Put(mine, "_fiefsCache", new MBList<Town> { keep, hold });
            string Lay(string at2, int whole, string more = "") => "{\"do\": \"projects\", \"at\": \"" + at2 + "\", \"reserve\": " + whole + more + "}";
            string Lies() => me.Gold + "/" + keep.BoostBuildingProcess + "/" + hold.BoostBuildingProcess;
            void Empty(int my) { Purses(my); keep.BoostBuildingProcess = hold.BoostBuildingProcess = theirs.BoostBuildingProcess = 0; }

            Empty(100000);
            int g1 = Asked(Lay("castle_mine", 50000));
            string laid0 = Lies(), laidWaits = LieutenantGold.WaitingWords();
            Settle();
            string laid = Receipt(g1);
            check(laid0 == "100000/0/0" && laidWaits == "gold for building at castle_mine [castle_mine] to 50,000" && Lies() == "50000/50000/0" && LieutenantGold.BuildingWords() == "castle_mine [castle_mine] 50,000"
                  && laid.Contains(": APPLIED. ") && laid.Contains("gold for building 0 to 50,000 (50,000 from your ruler's purse, which holds 50,000 now)"),
                  "building: gold I asked for waits for the clock, then lies at the castle, and the receipt says so (" + laid0 + " | " + laidWaits + " | " + Lies() + " | " + laid + ")");
            // the same order again, read by me, unread, and by a second answer to one message: nothing more is taken
            int g2 = Say(), g3 = Say();
            Answer(g2, Lay("castle_mine", 50000));
            Settle();
            Answer(g3, Lay("castle_mine", 50000) + ", " + Lay("castle_mine", 50000));
            Answer(g3, Lay("castle_mine", 50000));
            Settle();
            check(Lies() == "50000/50000/0" && Receipt(g3, 2).Contains("stays at 50,000"), "building: the same amount said again takes nothing (" + Lies() + " | " + Receipt(g3, 2) + ")");
            // some of it spent since: it is filled up; a smaller amount and zero give back what is not spent
            keep.BoostBuildingProcess = 45000;
            Asked(Lay("castle_mine", 48000));
            Settle();
            string filled = Lies();
            Asked(Lay("castle_mine", 20000));
            Settle();
            string less = Lies();
            Asked(Lay("castle_mine", 0));
            Settle();
            check(filled == "47000/48000/0" && less == "75000/20000/0" && Lies() == "95000/0/0", "building: only what is missing is taken, and a smaller amount or zero gives back the rest (" + filled + " | " + less + " | " + Lies() + ")");
            // changed while it waits: the last amount counts, and the gold moves once
            Empty(100000);
            int g4 = Asked(Lay("castle_mine", 80000));
            Asked(Lay("castle_mine", 30000));
            string changed = LieutenantGold.WaitingWords();
            Settle();
            check(Lies() == "70000/30000/0" && changed == "gold for building at castle_mine [castle_mine] to 30,000" && Receipt(g4).Contains("no gold was set aside at castle_mine: the answer to message #"), "building: a new amount takes the place of one that waits (" + Lies() + " | " + Receipt(g4) + ")");

            // too little gold: weighed with what else the answer takes; what the order says about the buildings is done all the same
            Empty(60000);
            var log = new List<string>();
            Action<InformationMessage> listen = m => log.Add(m.Information);
            InformationManager.DisplayMessageInternal += listen;
            int g5 = Asked(Gift("lord_girion", 30000) + ", " + Lay("castle_mine", 30000));
            Settle();
            InformationManager.DisplayMessageInternal -= listen;
            List<string> toldMe = log.Where(l => l.Contains("Your lieutenant ")).ToList();
            check(toldMe.Count == 1 && toldMe[0].Contains("Your lieutenant gave nothing to lord_girion (30,000 asked) and set aside no gold for building at castle_mine: what this answer gives and sets aside comes to 60,000"),
                  "building: when the purse can't pay a gift and the gold for building together, I am told of both in one line (" + string.Join(" | ", toldMe) + ")");
            string both2 = Lies() + "/" + g.Gold;
            int g6 = Asked(Lay("castle_mine", 30000) + ", " + Lay("castle_two", 25000));
            Settle();
            string twoCastles = Lies();
            int g7 = Asked(Lay("castle_mine", 55000, ", \"queue\": []"));
            Settle();
            string rest = Receipt(g7);
            Asked(Lay("castle_mine", 55000, ", \"keep\": 5000"));
            Settle();
            check(both2 == "60000/0/0/0" && twoCastles == "60000/0/0" && Receipt(g5, 2).Contains("no gold was set aside at castle_mine: what this answer gives and sets aside comes to 60,000, and the purse holds 60,000 and keeps at least 10,000, so it can give 50,000 at most: none of it was done")
                  && Receipt(g6).Contains(": REFUSED. ") && Lies() == "5000/55000/0", "building: weighed with the gifts and with each other, all of it or none, and never below what stays in my purse (" + both2 + " | " + twoCastles + " | " + Receipt(g5, 2) + " | " + Lies() + ")");
            check(rest.Contains(": APPLIED. castle_mine: queue now empty; no gold was set aside: 55,000 more are needed, and the purse holds 60,000"), "building: the rest of the order is done when the gold can't be (" + rest + ")");
            // taking back is never refused for the purse's sake
            me.Gold = 0;
            Asked(Lay("castle_mine", 10000));
            Settle();
            check(Lies() == "45000/10000/0", "building: gold can be taken back with an empty purse (" + Lies() + ")");

            // only by my lieutenant, on words I typed
            Empty(500000);
            keep.BoostBuildingProcess = 800;
            string out0 = Agent(Lay("castle_mine", 0)), outSame = Agent(Lay("castle_mine", 800)), lay800 = Lies();
            keep.BoostBuildingProcess = 0;
            check(lay800 == "500000/800/0" && out0.StartsWith("refused: ", StringComparison.Ordinal) && outSame.StartsWith("refused: ", StringComparison.Ordinal), "building: another agent takes none back into my purse either (" + lay800 + " | " + out0 + ")");
            string byAgent = Agent(Lay("castle_mine", 1000)), byWatch;
            int g8 = Say();
            fromWatches[g8] = false;
            Answer(g8, Lay("castle_mine", 1000));
            Settle();
            byWatch = Lies() + " " + Lieutenant.ProposalWords().Replace("\n", " ");
            int g9 = Say(true);
            Answer(g9, Lay("castle_mine", 1000, ", \"queue\": []"));
            Settle();
            string byFile = Lies() + " " + Lieutenant.ProposalWords().Replace("\n", " ");
            int g10 = Say();
            Answer(g10, Lay("castle_mine", 1000));
            Settle();
            check(byAgent.StartsWith("refused: ", StringComparison.Ordinal) && byAgent.Contains("only for the ruler's lieutenant") && byWatch.StartsWith("500000/0/0 Waiting for your answer: - castle_mine: have 1,000 of your own gold lie ready for building in all", StringComparison.Ordinal)
                  && byFile.StartsWith("500000/0/0 Waiting for your answer: - castle_mine: have 1,000", StringComparison.Ordinal) && !byFile.Contains("queue") && Receipt(g9).Contains(": APPLIED. castle_mine: queue now empty") && Lies() == "499000/1000/0",
                  "building: another agent takes none; a watch or a file only proposes, and the file's other orders are given; my yes does it (" + byAgent + " | " + byWatch + " | " + byFile + " | " + Receipt(g9) + " | " + Lies() + ")");
            // words from a file may give gold back, but take none, also not what was spent since they were answered
            keep.BoostBuildingProcess = 1000;
            int f2 = Say(true);
            Answer(f2, Lay("castle_mine", 1000));
            Settle();
            string asItIs = Lies() + " " + Lieutenant.ProposalWords().Replace("\n", " ");
            int f3 = Say(true);
            Answer(f3, Lay("castle_mine", 900));
            Settle(false);
            keep.BoostBuildingProcess = 500;
            Settle();
            string spent = Lies();
            int f4 = Say(true);
            Answer(f4, Lay("castle_mine", 300));
            Settle();
            check(asItIs.StartsWith("499000/1000/0 Waiting for your answer: - castle_mine: have 1,000", StringComparison.Ordinal) && spent == "499000/500/0" && Receipt(f3).Contains("some of what lay there has been spent") && Lies() == "499200/300/0",
                  "building: words from a file give gold back and take none, also when some was spent meanwhile (" + asItIs + " | " + spent + " | " + Receipt(f3) + " | " + Lies() + ")");
            Purses(499000);
            keep.BoostBuildingProcess = 1000;
            // the old way of saying it, a vassal's castle, less than nothing
            int g11 = Asked("{\"do\": \"projects\", \"at\": \"castle_mine\", \"deposit\": 5000}, " + Lay("castle_theirs", 1000) + ", " + Lay("castle_mine", -5) + ", {\"do\": \"projects\", \"at\": \"castle_mine\", \"withdraw\": 400}");
            Settle();
            check(Lies() == "499000/1000/0" && theirs.BoostBuildingProcess == 0 && Receipt(g11).Contains(": REFUSED. ") && Receipt(g11).Contains("1,000 lies there now, so with this order it would be 6,000") && Receipt(g11, 2).Contains("not your clan's")
                  && Receipt(g11, 3).Contains(": REFUSED. ") && Receipt(g11, 4).Contains("it would be 600"), "building: gold added or taken out is refused with the whole to say, and none goes to a vassal's castle (" + Lies() + " | " + Receipt(g11) + " | " + Receipt(g11, 2) + " | " + Receipt(g11, 3) + ")");
            // "not Girion, put it into the castle": too late for the first, so nothing is taken for the second
            Empty(500000);
            Asked(Gift("lord_girion", 50000));
            int g12 = Say();
            Settle();
            Answer(g12, Gift("lord_girion", 0) + ", " + Lay("castle_mine", 50000));
            Settle();
            check(Lies() == "450000/0/0", "building: gold meant in place of a gift already paid is not taken (" + Lies() + " | " + Receipt(g12, 2) + ")");
            // something else fails on the payment, between the purse and the castle
            Empty(100000);
            fails.Now = true;
            int g13 = Asked(Lay("castle_mine", 50000));
            Settle();
            fails.Now = false;
            check(Lies() == "50000/50000/0" && Receipt(g13).Contains(": APPLIED. "), "building: gold that left the purse lies at the castle even when something else fails on it (" + Lies() + " | " + Receipt(g13) + ")");
            // left waiting at a load
            Empty(100000);
            Asked(Lay("castle_mine", 50000));
            Load();
            Settle();
            check(Lies() == "100000/0/0", "building: what waits when a save is loaded is not taken there (" + Lies() + ")");
            Purses(500000);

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
            Answer(s1, Gift("lord_brand", 25000) + ", {\"lord\": \"lord_brand\", \"do\": \"free\"}");
            Until(() => Lieutenant.WaitingOrders == 2 && Background.ToMain.Count == 2, false);   // both have reached the clock's queue, whatever the helper's pace
            Background.DrainToMain(1);   // the clock runs for a moment: the gold, which goes first, and no more
            List<int> chats = Lieutenant.WaitingChats;
            string saveFile = Path.Combine(dir, "save.json");
            Background.Ask(() => { CarryOn.Write(saveFile, "S", 112000, "load", new List<JObject>(), new List<JObject>(), Lieutenant.WaitingOrders, Lieutenant.WaitingAnswers, lieutenantChats: chats); Files.FlushAll(); return true; }, 20000, out _);
            JToken inFile = JObject.Parse(File.ReadAllText(saveFile))["lieutenant_waiting"];
            check(b.Gold == 25000 && (int)inFile["orders"] == 1 && inFile["chats"].Select(x => (int)x).SequenceEqual(new[] { s1 }), "a save's file names the answers it does not hold whole (" + inFile.ToString(Newtonsoft.Json.Formatting.None) + ")");
            Settle();
            Lieutenant.NotInSave("S", 1, 1, chats);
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

            // ---------- what the game refused of an answer wakes the lieutenant, once (Dec 25) ----------
            Load();
            string channel = Path.Combine(dir, "lieutenant");
            var serving = new RealmAgent(new AgentConfig { Realm = "player_k", Kind = "lieutenant", Mode = "live", ChannelDir = channel });
            Put(null, "_all", new List<RealmAgent> { serving }, typeof(Agents));
            JObject Woken()
            {
                Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out _);
                string f = Path.Combine(channel, "chat.json");
                if (!File.Exists(f)) return null;
                JObject o = JObject.Parse(File.ReadAllText(f));
                File.Delete(f);
                return o;
            }
            Purses(500000);
            at = 0;
            Lieutenant.Sent(at = 400);
            Answer(400, Gift("lord_nobody", 10) + ", " + Gift("lord_brand", 20) + ", " + Gift("main_hero", 30));
            Until(() => Lieutenant.WaitingOrders == 3 && Background.ToMain.Count == 3, false);
            Background.DrainToMain(1);
            for (int i = 0; i < 20; i++) { Background.DrainToUi(50); Thread.Sleep(5); }
            JObject early = Woken();
            Settle();
            Settle();
            JObject woken = Woken();
            check(early == null && woken != null && (string)woken["kind"] == "watch" && (string)woken["said"] == "" && woken["refused"] is JArray r && r.Count == 1 && ((string)r[0]).StartsWith("Of the 3 orders in your answer to message #400", StringComparison.Ordinal)
                  && ((string)r[0]).Contains("the game refused 2: ruler gift lord_nobody: ") && ((string)r[0]).Contains("ruler gift main_hero: ") && ((string)r[0]).Contains("cannot go back to the giver") && b.Gold == 20,
                  "refused: the lieutenant is woken once, after the answer's last order, with what was refused and why (" + woken?["refused"]?.ToString(Newtonsoft.Json.Formatting.None) + ")");
            // its answer to that only proposes, and wakes nobody again
            int wake = (int?)woken?["number"] ?? -1;
            Answer(wake, Gift("lord_nobody", 10));
            Settle();
            Settle();
            check(Woken() == null && Lieutenant.ProposalWords().Contains("10 gold from your own purse"), "refused: what it answers to that is a proposal, and no order of it can be refused in turn");
            // its answer read a second time, as when the file can't be moved away: nothing of it is carried out, though the mark of the wake is gone
            g.Gold = 50000;
            string lords = "{\"lord\": \"lord_girion\", \"do\": \"gift\", \"target\": \"lord_brand\", \"amount\": 5}";
            Answer(wake, lords);
            Settle();
            Answer(wake, lords);
            Settle();
            check(g.Gold == 50000 && b.Gold == 20, "refused: an answer to a wake read again is not carried out as if I had said it (" + g.Gold + ", " + b.Gold + ")");
            Woken();
            // a gift I changed myself while it waited is no refusal to tell of; nor is anything with the switch off
            Lieutenant.Sent(500);
            Answer(500, Gift("lord_brand", 1000));
            Settle(false);
            Lieutenant.Sent(501);
            Answer(501, Gift("lord_brand", 2000));
            Settle();
            Settle();
            Lieutenant.Sent(510);
            Answer(510, Lay("castle_mine", 700, ", \"queue\": []"));
            Settle(false);
            Lieutenant.Sent(511);
            Answer(511, Lay("castle_mine", 600));
            Settle();
            Settle();
            JObject byMe = Woken();
            Settings.LieutenantRefusals = false;
            Lieutenant.Sent(520);
            Answer(520, Gift("lord_nobody", 10));
            Settle();
            Settle();
            Settings.LieutenantRefusals = true;
            check(byMe == null && b.Gold == 2020 && Woken() == null, "refused: a gift another took the place of is not told of, and with the switch off nothing is (" + byMe?["refused"] + ", " + b.Gold + ")");
            // while my words wait for an answer it rides the next message
            Lieutenant.Sent(521);
            Answer(521, Gift("lord_nobody", 10));
            Until(() => Background.ToMain.Count == 1, false);
            Lieutenant.Sent(522);
            Settle();
            Settle();
            JObject none522 = Woken();
            Answer(522, "", "\"carry_out\": false");
            Settle();
            Settle();
            JObject after = Woken();
            check(none522 == null && after != null && ((string)after["refused"]?[0] ?? "").Contains("message #521"), "refused: while a message of mine waits for its answer it waits too (" + after?["refused"]?.ToString(Newtonsoft.Json.Formatting.None) + ")");
            // the call to it failed: told again with the next message, but it wakes nobody by itself
            int failing = (int?)after?["number"] ?? -1;
            Answer(failing, "", "\"failed\": true");
            Settle();
            Settle();
            JObject quiet = Woken();
            check(quiet == null && ((List<string>)typeof(Lieutenant).GetMethod("RefusedFor", All).Invoke(null, new object[] { 540 })).Count == 1, "refused: when the call to it fails it goes with the next message, and isn't tried over and over");
            Lieutenant.Sent(540);
            Answer(540, "", "\"carry_out\": false");
            Settle();
            // a watch given while no hour has run since the load: kept, not refused, and set on the first hour
            string beforeHour = (string)after?["watches"] ?? "";
            Lieutenant.Sent(550);
            Answer(550, "", "\"watch\": [{\"name\": \"bree\", \"check_every\": 12}, {\"name\": \"bad name\", \"check_every\": 12}]");
            Settle();
            Settle();
            int setEarly = serving.Watches.Count;
            // a save made before that hour writes down what is held and what waits from the save before
            JArray written = null;
            Background.Ask(() => { Watches.SetPending(new Dictionary<string, JArray> { ["player_k"] = JArray.Parse("[{\"name\": \"old\", \"check_every\": 5}, {\"name\": \"bree\", \"check_every\": 7}]") }); written = Watches.ExportAll(112000)["player_k"] as JArray; return true; }, 20000, out _);
            check(written != null && written.Count == 3 && written.Any(w => (string)w["name"] == "old") && written.Any(w => (string)w["name"] == "bree" && (int)w["check_every"] == 12 && (double)w["until"] == 112072),
                  "watches: a save made before the first hour keeps those of the save before and those given meanwhile (" + written?.ToString(Newtonsoft.Json.Formatting.None) + ")");
            // read back at the load: conditions written as plain words, as an answer may have them, don't cost the watches behind them
            var back = new List<Watch>();
            List<string> notBack = null;
            Background.Ask(() => { notBack = Watches.Import(back, JArray.Parse("[{\"name\": \"plain\", \"wake_if\": [\"1 == 2\"], \"until\": 112072}, {\"name\": \"behind\", \"check_every\": 5, \"until\": 112072}]"), new Snapshot { Hours = 112001, Watched = "player_k" }, null, "player_k"); return true; }, 20000, out _);
            check(back.Select(w => w.Name).SequenceEqual(new[] { "plain", "behind" }) && back.All(w => w.Until == 112072) && notBack.Count == 0, "watches: a save's are read back whole, those with conditions in plain words too, each to its own end (" + string.Join(", ", back.Select(w => w.Name + " " + w.Until)) + ")");
            // the hour has run, but the save's watches are not taken up yet: one given now must not be wiped by them
            serving.Latest = new Snapshot { Hours = 112000, Watched = "player_k" };
            Lieutenant.Sent(551);
            Answer(551, "", "\"watch\": [{\"name\": \"between\", \"check_every\": 12}]");
            Settle();
            Settle();
            int between = serving.Watches.Count;
            Background.Ask(() => { Watches.SetPending(null); serving.Latest = null; return true; }, 20000, out _);
            JObject refusedEarly = Woken();
            Background.Ask(() => { Lieutenant.TakeHeldWatches(serving, new Snapshot { Hours = 112000, Watched = "player_k" }, null); return true; }, 20000, out _);
            Settle();
            Settle();
            JObject badOne = Woken();
            check(beforeHour.Contains("has not run an hour since the load") && setEarly == 0 && refusedEarly == null && between == 0 && serving.Watches.Count == 2 && serving.Watches[0].Name == "bree" && serving.Watches[1].Name == "between" && serving.Watches[0].LastCheck == 112000 && ((string)badOne?["watch_news"]?[0] ?? "").Contains("bad name"),
                  "watches: one given before the first hour after a load is set on that hour, and only one that is wrong is sent back then (" + setEarly + ", " + serving.Watches.Count + " | " + badOne?["watch_news"] + ")");
            Answer((int?)badOne?["number"] ?? -1, "", "\"carry_out\": false");
            Settle();
            // ---------- letters (Dec 25): one that is none, one that cannot be read, and one the helper only gets to after a load ----------
            string Mailed(int n, int index)
            {
                Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out _);
                string f = Path.Combine(channel, "receipts.log");
                if (!File.Exists(f)) return "";
                using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var sr = new StreamReader(fs))
                    return sr.ReadToEnd().Split('\n').LastOrDefault(l => l.Contains("chat-" + n + ".json letter " + index + " ("))?.Trim() ?? "";
            }
            Lieutenant.Sent(560);
            Answer(560, "", "\"carry_out\": true, \"letters\": [\"Tell Rohan to ride\", {\"to\": {\"a\": 1}, \"text\": \"x\"}]");
            Settle();
            Settle();
            check(Mailed(560, 1).Contains(": REFUSED. it could not be read: a letter is an object") && Mailed(560, 2).Contains(": REFUSED. "), "letters: one that is none, or can't be read, is answered in the receipts (" + Mailed(560, 1) + " | " + Mailed(560, 2) + ")");
            Woken();
            Lieutenant.Sent(570);
            Answer(570, "", "\"carry_out\": true, \"letters\": [{\"to\": \"rohan\", \"text\": \"Ride.\"}]");
            Until(() => Background.ToMain.Count == 1, false);
            var busy = new ManualResetEvent(false);
            Background.PostFirst("something long", () => busy.WaitOne(20000));
            Background.DrainToMain(5);   // the clock runs: the letter is handed to the helper, which is busy
            int nextGame = Background.NewGame();
            Lieutenant.Reset();
            Lieutenant.Restore(null);
            Background.PostNewGame(nextGame, () => { });
            busy.Set();
            Background.Ask(() => true, 20000, out bool _);
            Settle();
            string crossed = Mailed(570, 1);
            check(crossed.Length == 0 || crossed.Contains(": REFUSED. it is of chat-570.json, from before the game was loaded again, so it was not sent"), "letters: one the helper only gets to after a load is not sent in the loaded game (" + crossed + ")");

            // the castle's gold refused in an order that was otherwise done
            Lieutenant.Sent(600);
            Answer(600, Lay("castle_mine", 9000000, ", \"queue\": []"));
            Settle();
            Settle();
            JObject castle = Woken();
            check(castle != null && ((string)castle["refused"]?[0] ?? "").Contains("no gold was set aside: "), "refused: gold for building that could not be set aside is told, though the rest of the order was done (" + castle?["refused"]?.ToString(Newtonsoft.Json.Formatting.None) + ")");

            // ---------- orders for garrisons and buildings (Dec 25): only out of its answer, and each by itself ----------
            // as if Improved Garrisons were there: it is only asked whether it is
            Put(null, "_tried", true, typeof(IgLink));
            Put(null, "_settingsType", typeof(object), typeof(IgLink));
            Put(null, "_getTownSettings", typeof(object).GetMethod("ToString"), typeof(IgLink));
            Put(null, "_mainBehavior", typeof(string).GetProperty("Length"), typeof(IgLink));
            Settings.Garrisons = true;
            Put(realm, "_settlementsCache", new MBList<Settlement>());
            GarrisonBook plans = GarrisonKeeper.Book;
            string Template(string name, int most = 300) => "{\"do\": \"garrison_template\", \"name\": \"" + name + "\", \"set\": {\"max_size\": " + most + "}}";
            const string drop = "{\"do\": \"garrison_template\", \"name\": \"front\", \"drop\": true}";
            string Pays(string from, string to, string then) => "{\"lord\": \"" + from + "\", \"do\": \"gift\", \"target\": \"" + to + "\", \"amount\": 5, \"then\": " + then + "}";
            string Named() => string.Join(",", plans.Templates.Keys.OrderBy(x => x));
            string Told()
            {
                Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out _);
                using (var fs = new FileStream(Path.Combine(channel, "receipts.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var sr = new StreamReader(fs)) return sr.ReadToEnd();
            }
            string Line(string of) => Told().Split('\n').LastOrDefault(l => l.Contains(of + " order 1 ("))?.Trim() ?? "(no receipt)";
            Woken();
            Lieutenant.Sent(610);
            Answer(610, Template("front"));
            Settle();
            string own = Named();
            Lieutenant.Sent(611);
            Answer(611, "", "\"propose\": [" + Template("mine") + "]");
            Settle();
            string proposed = Named();
            Lieutenant.Approve();
            Settle();
            check(own == "front" && proposed == "front" && Named() == "front,mine" && Line("chat-610.json").Contains(": APPLIED. "), "garrison orders: my lieutenant's are carried out, given at once or once I have approved them (" + own + " | " + proposed + " | " + Named() + " | " + Line("chat-610.json") + ")");
            // the realm of another agent, with two lords
            var orcs = Bare<Kingdom>();
            orcs.StringId = "orcs";
            Put(orcs, "_settlementsCache", new MBList<Settlement>());
            Put(orcs, "_clans", new MBList<Clan>());
            Clan horde = House("clan_orcs");
            clans.Remove(horde);
            Put(horde, "_kingdom", orcs);
            ((MBList<Clan>)Field(typeof(Kingdom), "_clans").GetValue(orcs)).Add(horde);
            Hero chief = Lord("lord_chief", horde, true, 60000), orc = Lord("lord_orc", horde, false, 0);
            Bridge.Seats = new List<Kingdom> { realm, orcs };
            Bridge.Configs = new List<AgentConfig> { serving.Config, new AgentConfig { Realm = "orcs", Kind = "realm", Mode = "live" } };
            Put(null, "_all", new List<RealmAgent> { serving, new RealmAgent(new AgentConfig { Realm = "orcs", Kind = "realm", Mode = "live", ChannelDir = Path.Combine(dir, "orcs") }) }, typeof(Agents));
            string Of(string of, string json)
            {
                AgentChannel.AgentOrder o = AgentChannel.OrderFrom(JObject.Parse(json), null, 7, "poke-7.json");
                o.Realm = of;
                string got = null;
                Orders.FromAgent(o, (status, reason) => got = status + ": " + reason);
                return got;
            }
            g.Gold = 60000;
            b.Gold = 0;
            var tried = new[] { Of("player_k", drop), Of("orcs", drop), Of("player_k", Pays("lord_girion", "lord_brand", drop)), Of("orcs", Pays("lord_chief", "lord_orc", drop)) };
            Orders.MoveThen("lord_chief", "orcs", "agent", 7, JObject.Parse(drop));
            Orders.MoveThen("lord_girion", "player_k", "agent", 7, JObject.Parse(drop));
            Settle();
            check(Named() == "front,mine" && tried[0].StartsWith("refused: ", StringComparison.Ordinal) && tried[1].StartsWith("refused: ", StringComparison.Ordinal) && tried[2].Contains("was not given") && tried[3].Contains("was not given") && b.Gold == 5 && orc.Gold == 5,
                  "garrison orders: no agent of my own realm or of another gives one, neither by itself nor as what a lord does next, now or when his order is over (" + Named() + " | " + string.Join(" | ", tried) + ")");
            // an answer file in its folder that answers no message of mine
            Background.Ask(() => { serving.Channel.Scan(); return true; }, 20000, out _);
            Directory.CreateDirectory(Path.Combine(channel, "orders"));
            File.WriteAllText(Path.Combine(channel, "orders", "poke-7.json"), "{\"poke\": 7, \"orders\": [" + drop + "]}");
            Thread.Sleep(500);
            Background.Ask(() => { serving.Channel.Scan(); return true; }, 20000, out _);
            Settle();
            string stray = Line("poke-7.json");
            check(Named() == "front,mine" && stray.Contains(": REFUSED. ") && stray.Contains("only for the ruler's lieutenant"), "garrison orders: nor does a file in my lieutenant's folder that answers no message of mine (" + stray + ")");
            // my lieutenant's own, chained to a lord's order: that is given all the same, and it hears of the rest at once
            Woken();
            g.Gold = 60000;
            b.Gold = 0;
            Lieutenant.Sent(620);
            Answer(620, Pays("lord_girion", "lord_brand", drop) + ", " + "{\"do\": \"garrison_template\", \"name\": \"third\", \"set\": {\"max_size\": 10}, \"then\": " + drop + "}");
            Settle(false);
            string early620 = Told();
            Settle();
            Settle();
            JObject chained = Woken();
            string what = (string)chained?["refused"]?[0] ?? "";
            check(Named() == "front,mine,third" && b.Gold == 5 && early620.Contains("then order 1 (lord_girion garrison_template): REFUSED. ") && !early620.Contains("chat-620.json order 1") && what.StartsWith("Of the 4 orders in your answer to message #620", StringComparison.Ordinal) && what.Contains("the game refused 2: lord_girion gift lord_brand: garrison_template, written as its next order, was not given: an order for a holding stands by itself"),
                  "garrison orders: chained to a lord's order or to another of its kind, one is refused before the clock runs, the order it hangs on is given, and my lieutenant is woken and told (" + Named() + " | " + what + ")");

            // what can't come after an order is left out with all that follows it; other chains stay whole, and the answer's own order is not changed (LieutenantWords.Cut)
            string Left(string order, out string cut)
            {
                JObject was = JObject.Parse(order), kept = LieutenantWords.Cut(was, LieutenantWords.Own("player_k", JArray.Parse("[{\"name\": \"my_loop\"}]")), out JToken next, out string never);
                cut = next == null ? null : next.ToString(Newtonsoft.Json.Formatting.None) + " " + never;
                return kept.ToString(Newtonsoft.Json.Formatting.None) + (was.ToString() == JObject.Parse(order).ToString() ? "" : " (the answer's own order was changed)");
            }
            const string whole = "{\"do\":\"defend\",\"at\":\"a\",\"then\":{\"do\":\"rest\",\"then\":{\"do\":\"harass\"}}}", chain = "{\"do\":\"release\",\"lords\":\"lord_son\",\"then\":{\"do\":\"disband\",\"then\":{\"do\":\"rest\"}}}";
            string still0 = Left(whole, out string gone0), still1 = Left(chain, out string gone1), still2 = Left("{\"do\":\"defend\",\"then\":{\"do\":\"rest\",\"then\":{\"order\":\"Projects\",\"then\":{\"do\":\"harass\"}}}}", out string gone2),
                   still3 = Left("{\"do\":\"garrison_party\",\"at\":\"b\",\"then\":{\"do\":\"defend\"}}", out string gone3), still4 = Left("{\"do\":\"defend\",\"then\":{\"do\":[\"garrison_plan\"]}}", out string gone4), still5 = Left("{\"do\":\"defend\",\"then\":[{\"do\":\"rest\"}]}", out string gone5),
                   still6 = Left("{\"do\":\"defend\",\"then\":{\"do\":\"rest\",\"why\":[\"a\"]}}", out string gone6);
            check(still0 == whole && gone0 == null && still1 == chain && gone1 == null && still2 == "{\"do\":\"defend\",\"then\":{\"do\":\"rest\"}}" && gone2.StartsWith("{\"order\":\"Projects\"", StringComparison.Ordinal) && still3 == "{\"do\":\"garrison_party\",\"at\":\"b\"}" && gone3.Contains("stands by itself")
                  && new[] { still4, still5, still6 }.All(x => x == "{\"do\":\"defend\"}") && gone4.Contains("what to do") && gone5.Contains("a list can't come next") && gone6.Contains("could not be read"),
                  "next orders: what can't be given is cut out of the chain, with the reason (" + string.Join(" | ", still2, gone2, still3, gone3, gone4, gone5, gone6) + ")");
            string blank = string.Join(" ", new[] { "{}", "[]", "null", "\" \"" }.Select(x => Left("{\"do\":\"defend\",\"then\":" + x + "}", out string cn) + (cn ?? "")));
            string[] takeNone = { "free", "wages", "adjust", "party_ai", "my_army", "release" }, takeOne = { "disband", "boost", "add", "gift", "gather", "defend", "recruit_round" };
            bool Takes(string verb) => !Left("{\"lord\":\"lord_girion\",\"do\":\"" + verb + "\",\"then\":{\"do\":\"rest\"}}", out string cv).Contains("rest") == (cv != null) && cv == null;
            Left(Gift("lord_brand", 5, ", \"then\": {\"do\":\"rest\"}"), out string cg);
            // by their names: what holds its lord goes on with a tool of ours or of its own, free or disband; after what is done at once comes any order; a name nobody knows is none
            bool Follows(string first, string then) { Left("{\"lord\":\"lord_girion\",\"do\":\"" + first + "\",\"lords\":[\"lord_son\"],\"then\":{\"do\":\"" + then + "\"}}", out string cf); return cf == null; }
            string fits = string.Join(" ", new[] { "defend", "gather", "my_loop" }.SelectMany(f => new[] { "Rest", "my_loop", "free", "disband", "gift", "wages", "adjust", "boost", "no_such_order" }.Select(t => Follows(f, t) ? "y" : "n")));
            string fitsAtOnce = string.Join(" ", new[] { "gift", "disband", "release" }.SelectMany(f => new[] { "rest", "my_loop", "free", "gift", "wages", "adjust", "boost", "my_army", "no_such_order" }.Select(t => Follows(f, t) ? "y" : "n")));
            check(fits == string.Join(" ", Enumerable.Repeat("y y y y n n n n n", 3)) && fitsAtOnce == string.Join(" ", Enumerable.Repeat("y y y y y y y y n", 3)), "next orders: what can follow what, by name (" + fits + " | " + fitsAtOnce + ")");
            check(blank == string.Join(" ", Enumerable.Repeat("{\"do\":\"defend\"}", 4)) && !takeNone.Any(Takes) && takeOne.All(Takes) && cg != null, "next orders: an empty one is none, and the orders that take none are known (" + blank + " | " + cg + ")");

            // the list of a proposal: each order whole
            string List(string orders)
            {
                Lieutenant.Sent(++at);
                Answer(at, "", "\"propose\": [" + orders + "]");
                Settle();
                return Lieutenant.ProposalWords();
            }
            at = 700;
            string list = List("{\"lord\": \"lord_girion\", \"do\": \"gather\", \"at\": \"castle_mine\", \"lords\": [\"lord_son\", \"lord_brand\"], \"wait_hours\": 72, \"settings\": {\"radius\": 0.5}, \"why\": \"a secret\", \"then\": {\"do\": \"besiege\", \"at\": \"castle_two\", \"then\": {\"lord\": \"lord_son\", \"do\": \"rest\"}}}, "
                               + "{\"lord\": \"lord_girion\", \"do\": \"gift\", \"target\": \"lord_brand\", \"amount\": 50000}, {\"do\": \"my_army\", \"lords\": [\"lord_son\"]}, {\"lord\": \"lord_brand\", \"do\": \"release\", \"lords\": [\"lord_son\"]}, "
                               + "{\"lord\": \"lord_brand\", \"do\": \"recruit_round\", \"places\": [\"castle_two\", \"nowhere\"], \"then\": " + Template("fourth") + "}, {\"lord\": \"lord_brand\", \"do\": \"rest\", \"then\": [{\"do\": \"harass\"}]}, {\"lord\": \"lord_son\", \"do\": [1]}, "
                               + "{\"lord\": \"lord_son\", \"do\": \"party_ai\", \"order\": {\"do\": \"guard\", \"at\": \"castle_mine\"}, \"options\": {\"buy_horses\": true}}");
            string[] want =
            {
                "Waiting for your answer:", "- lord_girion: gather castle_mine, with lord_son, lord_brand (radius 0.5, wait hours 72); then besiege castle_two; then lord_son: rest", "- lord_girion: gift lord_brand (amount 50,000)", "- Your army: call lord_son",
                "- lord_brand: release lord_son", "- lord_brand: recruit round, places castle_two, nowhere; then Garrison template 'fourth': max size 300 (won't be given: an order for a holding stands by itself in the answer, beside the lords' orders)",
                "- lord_brand: rest; then [{\"do\":\"harass\"}] (won't be given: a list can't come next, only one order, which can have a next one of its own)", "- lord_son: ? (won't be given: it doesn't say what to do: \"do\" is one word)",
                "- lord_son: in Party AI Controls, order guard castle_mine; buy horses yes"
            };
            string wrong = string.Join(" || ", list.Split('\n').Select((l, n) => n < want.Length && l == want[n] ? null : l).Where(l => l != null));
            check(list.Split('\n').Length == want.Length && wrong == "", "a proposal's list shows each order whole: who, where, with whom, its numbers and all that comes after it, or why that can't be (" + (wrong == "" ? "all lines" : wrong) + ")");

            // a next order refused in the same call counts as an order of the answer, and those after an unreadable one, and its letter, still go their way
            Woken();
            g.Gold = 60000;
            b.Gold = 0;
            Lieutenant.Sent(720);
            Answer(720, Pays("lord_girion", "lord_brand", "{\"do\": \"gift\", \"target\": \"lord_nobody\", \"amount\": 5}") + ", " + Pays("lord_girion", "lord_brand", "{\"do\": [\"garrison_plan\"]}") + ", " + Pays("lord_girion", "lord_brand", "[{\"do\": \"rest\"}]") + ", " + Template("fifth"),
                   "\"carry_out\": true, \"letters\": [{\"to\": \"rohan\", \"text\": \"Ride.\"}]");
            Settle();
            Settle();
            string three = (string)Woken()?["refused"]?[0] ?? "", mailed = Mailed(720, 1);
            check(b.Gold == 15 && Named().Contains("fifth") && mailed.Length > 0 && three.StartsWith("Of the 8 orders in your answer to message #720", StringComparison.Ordinal) && three.Contains("its next order, gift, was refused: ") && three.Contains("an order, written as its next order, was not given: it doesn't say what to do: \"do\" is one word; ")
                  && three.Contains("a list, written as its next order, was not given: "), "next orders: one refused at once is told like any order, one that can't be read is refused by itself, and the rest of the answer goes its way (" + b.Gold + " | " + Named() + " | " + mailed + " | " + three + ")");
            // the proposal beside the orders approved while they still wait: the refusal noted before is not lost
            Lieutenant.Sent(730);
            Answer(730, Pays("lord_girion", "lord_brand", drop), "\"carry_out\": true, \"propose\": [" + Template("sixth") + "]");
            Settle(false);
            Lieutenant.Approve();
            Settle();
            Settle();
            string kept730 = (string)Woken()?["refused"]?[0] ?? "";
            check(Named().Contains("sixth") && kept730.StartsWith("Of the 3 orders in your answer to message #730", StringComparison.Ordinal) && kept730.Contains("the game refused 1: "), "next orders: a refusal noted before I approve the same answer's proposal is told all the same (" + kept730 + ")");
        }
    }
}
