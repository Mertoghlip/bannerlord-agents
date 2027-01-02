using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Dec 30: a front in my lieutenant's hands, in the game (FrontTalk, FrontReports). The builder's own checks, beside those written blind (FrontTalkUnit): the words first, which need no
        /// game, then the whole way from my words to the lords' orders and back, on the game's own types, bare, in an application domain of its own.
        /// </summary>
        private static void FrontTalkChecks(string channel)
        {
            if (GroupPieces.First) FrontWords();
            // the hours it makes up wake the realms' own agents too, under no campaign's name: their wake numbers would go on from there in the groups after it
            string dir = Paths.Data("unknown");
            Dictionary<string, byte[]> Wakes() => Directory.GetFiles(dir, "pokes_*").ToDictionary(f => f, File.ReadAllBytes);
            Dictionary<string, byte[]> before = Wakes();
            AppDomain own = AppDomain.CreateDomain("a front in the lieutenant's hands", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (FrontTalkBench)own.CreateInstanceAndUnwrap(typeof(FrontTalkBench).Assembly.FullName, typeof(FrontTalkBench).FullName);
                foreach (string line in bench.Run(Path.Combine(channel, "front-test"))) Check(line[0] == '+', "front: " + line.Substring(1));
            }
            finally
            {
                AppDomain.Unload(own);
                foreach (string f in Wakes().Keys.Where(f => !before.ContainsKey(f))) File.Delete(f);
                foreach (KeyValuePair<string, byte[]> f in before) File.WriteAllBytes(f.Key, f.Value);
            }
            if (GroupPieces.First || Wakes().Count != before.Count) Check(Wakes().Count == before.Count, "front: these checks leave nothing behind for others");
        }

        private static void FrontWords()
        {
            FrontNews News(string kind, string text, bool danger = false) => new FrontNews { Hours = 100, Kind = kind, Text = text, Danger = danger };
            DateTime first = FrontTalk.Real();
            System.Threading.Thread.Sleep(30);
            Check((FrontTalk.Real() - first).TotalMilliseconds > 20 && Math.Abs((FrontTalk.Real() - DateTime.UtcNow).TotalMinutes) < 1 && FrontTalk.Real().Kind == DateTimeKind.Utc, "front: its clock of real time runs, from the time it was at the start");
            double waited = FrontClock.WaitsSeconds;
            try
            {
                var clock = new FrontClock();
                DateTime real = new DateTime(2026, 12, 30, 12, 0, 0);
                clock.Add(News("siege", "x", true));
                clock.Looked(100, real);
                bool before = clock.Overdue(real.AddSeconds(61));
                FrontClock.WaitsSeconds = 60;
                Check(!before && clock.Overdue(real.AddSeconds(61)), "front: a setting of the clock can be set, and holds at once");
            }
            finally { FrontClock.WaitsSeconds = waited; }
            FrontOrder Order(string state, string why = null, int run = 0) => new FrontOrder { Chat = 4, Index = 1, Lord = "lord_a", Words = "Beleg: defend Dale", State = state, Why = why, Run = run };
            Check(FrontReports.Due(3, 100, 172, new FrontNews[0]) && !FrontReports.Due(3, 100, 171, new FrontNews[0]) && FrontReports.Due(3, 100, 101, new[] { News("siege", "x") }) && !FrontReports.Due(3, 100, 101, new[] { News("order", "x"), News("food", "x") })
                  && FrontReports.Due(3, 100, 101, new[] { News("food", "x", true) }) && FrontReports.Due(3, 100, 101, new[] { News("order", "The siege of Nanduhirion was broken.") }) && !FrontReports.Due(3, 100, 101, new[] { News("order", "Imák reached Dale.") }), "front: lieutenant.task-reports: a report is due after the card's days, and at once for a siege or a danger, for an order only when it tells of such a thing");
            string waits = FrontReports.Became(Order(FrontOrder.Waits), 0), runs = FrontReports.Became(Order(FrontOrder.Taken, null, 7), 7), other = FrontReports.Became(Order(FrontOrder.Taken, null, 7), 8);
            Check(waits.Contains("hasn't begun") && runs.Contains("in force") && !other.Contains("in force") && other.Contains("no longer") && FrontReports.Became(Order(FrontOrder.Refused, "he is a prisoner"), 0).Contains("REFUSED by the game: he is a prisoner"),
                  "front: lieutenant.task-report-true: an order runs only while the game has him on it; one that waits hasn't begun (" + waits + " | " + runs + " | " + other + ")");
            List<string> with = FrontReports.With(new[] { Order(FrontOrder.Waits), Order(FrontOrder.Dropped, "Dale fell"), Order(FrontOrder.Asked, "not on the card") });
            Check(with.Count == 3 && with[0].Contains("not begun yet") && with[1].StartsWith("Not given") && with[1].Contains("Dale fell") && with[2].Contains("your yes") && with[2].Contains("not on the card"), "front: under a report stands what was given and hasn't begun, what was held back, and what waits for me (" + string.Join(" | ", with) + ")");
            Check(FrontReports.Own(new[] { News("host", "An army gathers."), News("siege", "Dale is besieged.", true) }, 3, 900).StartsWith("Dale is besieged. (and 1 more") && FrontReports.Own(new FrontNews[0], 3, 1900).Contains("1,900 men"), "front: a report the answer left out is made of the news, the danger first");
            string line = FrontReports.Line("Orc front", "Dale holds.", 8, 2310, 172, "Shall I storm?"), none = FrontReports.Line("Orc front", null, 1, 300, double.NaN, null);
            Check(line.Contains("Dale holds.") && line.Contains("8 lords") && line.Contains("2,310 men") && line.Contains(Text.When(172)) && line.Contains("It asks you: Shall I storm?") && none.Contains("1 lord,") && none.Contains("hasn't reported yet"), "front: lieutenant.task-seen: how it stands, lords and men, the last report and what it asks (" + line + " | " + none + ")");
            FrontReports.Standing S(string name, string besieges = null, string guards = null, bool fights = false, bool gone = false) => new FrontReports.Standing { Name = name, Besieges = besieges, Guards = guards, Fights = fights, NoParty = gone };
            string back = FrontReports.TakingBack(new List<FrontReports.Standing> { S("Beleg", "Nanduhirion"), S("Hallas", "Nanduhirion", null, true), S("Girion", null, "Dale"), S("Bard"), S("Nori", null, null, false, true) });
            Check(back.Contains("Beleg and Hallas lift the siege of Nanduhirion.") && back.Contains("Beleg, Hallas and Bard go into the nearest castle or town of ours that would hold") && back.Contains("Hallas is in a fight and goes after it.") && back.Contains("Girion stays on guard at Dale.") && back.Contains("Nori leads no party now."),
                  "front: lieutenant.task-lords-after: what happens to the lords is said lord by lord (" + back + ")");
        }
    }

    /// <summary>The way of a front in a domain that has the game's DLLs. Each line it returns is a check: "+" or "-", then its words.</summary>
    internal sealed class FrontTalkBench : MarshalByRefObject
    {
        private readonly List<string> _lines = new List<string>();

        public string[] Run(string dir)
        {
            InstalledGame.Find();
            return Checks(dir);
        }

        private string[] Checks(string dir)
        {
            void Check(bool ok, string what) => _lines.Add((ok ? "+" : "-") + what);
            try { new Walk(dir, Check).Run(); }
            catch (Exception e) { Check(false, "a front could not be tried on the game's own types: " + e.ToString().Replace("\r\n", " | ")); }
            return _lines.ToArray();
        }

        private sealed class Walk : LieutenantWorld
        {
            public Walk(string dir, Action<bool, string> check) : base(dir, check) { }

            private const string Campaign1 = "front-talk";
            private Hero _me, _girion, _beorn, _dain;
            private object _time;
            private DateTime _real = new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
            private readonly List<string> _log = new List<string>();
            private readonly List<AgentChannel.AgentOrder> _given = new List<AgentChannel.AgentOrder>();

            public void Run()
            {
                Bridge.CampaignId = Campaign1;
                World();
                Ready();
                foreach (Action part in GroupPieces.Steps(new Action[] { ShownAndBegun, NotOnAnOldYes, ByItsWatches, AnOrder, OnTheDoor, WithTheLimit, OverTheCard, NotAllAtOnce, WhatIOrder, CalledToMyArmy, InThePanel, TheLastLord, OneDies, TakenBackByTheButton, TakenBackInWords, AfterAFight, NoOrderAfterwards, ChangedMeanwhile, ChangedWhileItWaits, NotTwice, OneMessageForAnother, NoAnswer, Unreadable, Reports, AQuestion, ItEnds, Told, TheCardChanges, AChangeOfItsOwn, WithTheSave, ToldOverALoad, SavedWhileItWaits, DangerOverALoad, AnHour, OnTheWay, FromAnotherLoad, WithoutTheFile, InTheOrdersFile, TheWindow, NextOrders, OldSieges, WhatTheGameKnows, MineBesideAChange, MineBeforeTheAnswer, MineAfterwards, TakenBackWhileOneWaits, WaitingAtASave, AnsweredLater, FileWordsAreNoYes, RefusedAfterAReport, AnsweredMeanwhile, FileLost, MyYes, ADifferentOrder, AYesOutsideItsArea, AYesOverALoad, AYesTheGameRefuses, YesByNumber, NoYes, YesBothWays, YesToGold, YesToAnotherRealm, WithoutWhomIOrdered, AChangeWithoutWhomIOrdered, NobodyLeft, WaitingCardOverALoad, DoubledOverALoad, NotTheSameOrder, WrittenBeforeIt, NotABesiegedOne, WhatItReplaces, ANo, AfterTheFight, KeptForDanger, NotTakenAtTheSave, WithoutNumbers, ALateCard, OfAnotherGame, GoldIsNoOrder, OlderAndNewer, ToldNoMore, NoWordsOfMine, DueByItself, OnceMore, WhileItStandsStill, FirstLine, WithHim, HisArmyWithHim, TheWaitingCardToo, TheCardReachesOrders, OffByAChange, TheNextOne, MineAfterMyYes, InTheFrameOfASave, AllSinceTheLast, AStricterLimit, CutOffForGood, OnTheirWayToHim, MyArmy, MineWhileItWaits, MineAndTakenBack, WhatComesAfterItToo, TheLimitOfEach }, nameof(TheWindow), nameof(ANo)))
                {
                    FrontTalk.GivenForTest = null;
                    _given.Clear();
                    _log.Clear();
                    Hours(112000);
                    foreach (Hero h in new[] { _girion, _beorn, _dain }) { Fights(h, false); Alone(h); Put(h, "_heroState", Hero.CharacterStates.Active); }
                    Orders.Reset();
                    Part(part);
                }
                FrontTalk.GivenForTest = null;
            }

            // ---------- the world ----------

            private void Ready()
            {
                _me = Of("main_hero");
                _girion = Of("lord_girion");
                _beorn = Of("lord_beorn");
                object kinds = ((Array)Field(typeof(CampaignObjectManager), "_objects").GetValue(Campaign.Current.CampaignObjectManager)).GetValue(1);
                MBList<Hero> heroes = kinds.GetType().GetFields(All).Select(f => f.GetValue(kinds)).OfType<MBList<Hero>>().First();
                _dain = Bare<Hero>();
                _dain.StringId = "lord_dain";
                Put(_dain, "_clan", _beorn.Clan);
                ((MBList<Hero>)_beorn.Clan.Heroes).Add(_dain);
                heroes.Add(_dain);
                _lords.Add(_dain);
                foreach (Hero h in new[] { _me, _beorn, _dain }) Leads(h);
                Put(Campaign.Current, "MainParty", _me.PartyBelongedTo);
                foreach (Hero h in new[] { _me, _girion, _beorn, _dain }) Put(h.PartyBelongedTo.Party, "MemberRoster", TroopRoster.CreateDummyTroopRoster());
                _time = Field(typeof(Campaign), "MapTimeTracker").GetValue(Campaign.Current);
                var far = Bare<Settlement>();
                far.StringId = "town_far";
                var town = Bare<Town>();
                Put(town, "_isCastle", false);
                Put(town, "_ownerClan", Of("lord_gothmog").Clan);
                far.Town = town;
                Put(far, "SettlementComponent", town);
                foreach (string owner in new[] { "_owner", "_settlement", "Settlement" }) try { Put(town, owner, far); } catch (Exception) { }
                MBObjectManager.Instance.RegisterObject(far);
                Put(Campaign.Current.CampaignObjectManager, "Settlements", new MBList<Settlement> { Settlement.Find("castle_mine"), far });
                FrontTalk.Real = () => _real;
                Directory.CreateDirectory(Path.Combine(_dir, "lieutenant"));
                File.WriteAllText(Path.Combine(_dir, "lieutenant", "warroom-front.md"), "How a front is led.");
                InformationManager.DisplayMessageInternal += m => _log.Add(m.Information);
            }

            private void Leads(Hero h)
            {
                var p = Bare<MobileParty>();
                p.StringId = h.StringId.Replace("lord_", "p_");
                p.IsActive = true;
                var ai = Bare<MobilePartyAi>();
                Put(ai, "_mobileParty", p);
                Put(p, "Ai", ai);
                Put(p, "_attachedParties", new MBList<MobileParty>());
                var party = Bare<PartyBase>();
                Put(party, "MobileParty", p);
                Put(p, "Party", party);
                var his = Bare<LordPartyComponent>();
                Put(his, "_leader", h);
                Put(p, "_partyComponent", his);
                Put(p, "_actualClan", h.Clan);
                Put(h, "_partyBelongedTo", p);
                ((MBList<MobileParty>)Field(typeof(CampaignObjectManager), "_lordParties").GetValue(Campaign.Current.CampaignObjectManager)).Add(p);
                Alone(h);
            }

            /// <summary>He leads an army of his own, with nobody in it (the bench's lords do, so that every order finds what it asks for).</summary>
            private void Alone(Hero h)
            {
                MobileParty p = h.PartyBelongedTo;
                var army = Bare<Army>();
                Put(army, "LeaderParty", p);
                Put(army, "_parties", new MBList<MobileParty> { p });
                Put(p, "_army", army);
            }

            private void Hours(double h) => Put(_time, "_numTicks", Field(typeof(CampaignTime), "_numTicks").GetValue(CampaignTime.Hours((float)h)));

            private void Fights(Hero h, bool now)
            {
                object side = null;
                if (now)
                {
                    side = Bare<TaleWorlds.CampaignSystem.MapEvents.MapEventSide>();
                    Put(side, "_mapEvent", Bare<TaleWorlds.CampaignSystem.MapEvents.MapEvent>());
                }
                Put(h.PartyBelongedTo.Party, "_mapEventSide", side);
            }

            // ---------- what I, my lieutenant and the task say ----------

            private static JObject Card(params string[] lords) => new JObject
            {
                ["name"] = "orc front", ["goal"] = "Hold my castle.", ["hold"] = new JArray("castle_mine"), ["take"] = new JArray(), ["lords"] = new JArray(lords.Length > 0 ? lords : new[] { "lord_girion", "lord_beorn" }), ["stay"] = 0,
                ["report_days"] = 3, ["ends_when"] = "The orcs are gone."
            };
            private static string Task(string what, JObject more = null) { var t = more != null ? (JObject)more.DeepClone() : new JObject(); t["do"] = what; return "\"task\": " + t.ToString(Newtonsoft.Json.Formatting.None); }
            private static string Shows(JObject card) => Task("card", new JObject { ["card"] = card });

            /// <summary>My words and my lieutenant's answer to them.</summary>
            private int Told(string words, string answer) { int n = Say(words); Answer(n, answer); return n; }

            /// <summary>The front is handed over: its card is shown, I say yes, and its first message has gone out, which is returned.</summary>
            private JObject HandOver(params string[] lords)
            {
                Told("Take over the orc front.", Shows(Card(lords)));
                Told("Yes, do that.", Task("begin"));
                return Asked();
            }

            private string FrontDir => Path.Combine(_dir, "lieutenant", "front");

            /// <summary>The message written for the task since I last looked (null: none).</summary>
            private JObject Asked()
            {
                Quiet();
                Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out bool _);
                string f = Path.Combine(FrontDir, "chat.json");
                if (!File.Exists(f)) return null;
                JObject chat = JObject.Parse(File.ReadAllText(f));
                File.Delete(f);
                return chat;
            }

            private static List<string> Lines(JObject chat, string field) => (chat?[field] as JArray ?? new JArray()).Select(x => (string)(x is JObject o ? o["text"] : x)).ToList();
            private static string All1(JObject chat, string field) => string.Join(" / ", Lines(chat, field));

            /// <summary>The task's answer comes into its folder and is read as every answer is; the clock stands still.</summary>
            private void Its(int n, string rest)
            {
                string f = Path.Combine(FrontDir, "orders", "chat-" + n + ".json");
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllText(f, rest.StartsWith("{", StringComparison.Ordinal) ? rest : "{\"chat\": " + n + (rest.Length > 0 ? ", " + rest : "") + "}");
                System.Threading.Thread.Sleep(320);   // a file just written may not be whole yet, so it is passed by (Channel.ScanNow)
                Background.Ask(() => { AgentChannel.Scan(); return true; }, 20000, out bool _);
                Quiet();
            }

            private static string Defend(string lord, string at = "castle_mine") => "{\"lord\": \"" + lord + "\", \"do\": \"defend\", \"at\": \"" + at + "\"}";
            private static string Orders1(params string[] orders) => "\"orders\": [" + string.Join(", ", orders) + "]";
            private void Take() => FrontTalk.GivenForTest = _given.Add;
            private string Given() => _given.Count == 0 ? "nothing given" : string.Join("; ", _given.Select(o => o.File + " " + o.Lord + " " + o.Do + " " + o.At));
            private void Frame() { FrontTalk.Frame(); Quiet(); }
            private string Receipts() => string.Join("\n", NewLines(Path.Combine("lieutenant", "front")));
            private static List<string> Kept(string kind) => ReadAll(Path.Combine(Paths.Data(Campaign1), "lieutenant", "chat.jsonl")).Split('\n').Where(l => l.Contains("\"k\":\"" + kind + "\"")).ToList();
            private static string ReadAll(string f)
            {
                Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out bool _);
                if (!File.Exists(f)) return "";
                using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var sr = new StreamReader(fs)) return sr.ReadToEnd();
            }
            private static string OnCard() => FrontTalk.Book.Running == null ? "no task" : string.Join(",", FrontTalk.Book.Running.Lords);
            private string Log() => string.Join(" / ", _log);
            private static string NotesOf(JObject chat) => All1(chat, "front");
            /// <summary>What my lieutenant is told of the front with my next words.</summary>
            private string Notes() { Lieutenant.OnPlayerSays("How is it?"); JObject chat = Letter(); string notes = NotesOf(chat); Answer(Number(chat)); return notes; }

            // ---------- it begins ----------

            private void ShownAndBegun()
            {
                int kept = Kept("front_card").Count;
                int n = Told("Take over the orc front.", Shows(Card()));
                _check(FrontTalk.Book.Running == null && FrontTalk.Book.Shown?.Name == "orc front" && Asked() == null, "lieutenant.task-asked: my words show a card, and no task runs yet (" + OnCard() + ")");
                _check(_log.Any(l => l.Contains("Hold my castle.") && l.Contains("lord_girion")) && Kept("front_card").Count == kept + 1, "I read the card, and the save's conversation keeps it (" + Log() + ")");
                int m = Told("Yes.", Task("begin"));
                JObject chat = Asked();
                _check(FrontTalk.Book.Running != null && FrontTalk.Book.Running.Given == m && chat != null && (string)chat["kind"] == "begin" && (string)chat["card"]?["name"] == "orc front" && chat["card"]["since"] != null && Lines(chat, "card_words").Count > 3 && (double)chat["hours"] == 112000 && (string)chat["campaign"] == Campaign1
                       && (string)chat["load_id"] == Bridge.LoadId && Lines(chat, "lords").Count == 2 && chat["area"] is JArray && chat["news"] is JArray && chat["orders"] is JArray && chat["proposals"] is JArray && chat["answers_left"] != null && chat["report_due"] != null, "my yes begins it, and its first message goes out at once with all the contract names (" + chat + ")");
                Its(Number(chat), "\"say\": \"All quiet.\"");
                int before = Number(chat);
                Told("Tell the front to mind the ford.", Task("tell", new JObject { ["words"] = "Mind the ford." }));
                chat = Asked();
                _check((string)chat?["kind"] == "words" && Lines(chat, "words").SequenceEqual(new[] { "Mind the ford." }) && Number(chat) == before + 1, "lieutenant.task-told-to-other: what I say of it goes to it at once, with the next number (" + chat?["kind"] + ", " + All1(chat, "words") + ")");
            }

            private void NotOnAnOldYes()
            {
                int a = Say("Take over the orc front."), b = Say("And hurry.");
                Answer(a, Shows(Card()));
                Answer(b, Task("begin"));
                _check(FrontTalk.Book.Running == null && FrontTalk.Book.Shown != null && _log.Any(l => l.Contains("hasn't begun")), "lieutenant.task-begins: words written before I could read the card are no yes to it, and I read so (" + Log() + ")");
                JObject other = Card("lord_girion");
                Told("Yes.", Task("begin", new JObject { ["card"] = other }));
                _check(FrontTalk.Book.Running == null && FrontTalk.Book.Shown.Lords.Count == 1, "nor does a card begin that differs from the one I read; it is shown instead");
                Told("Yes, that one.", Task("begin", new JObject { ["card"] = other }));
                _check(OnCard() == "lord_girion", "with my yes to that one it begins (" + OnCard() + ")");
                // a card that can't stand
                Load();
                _log.Clear();
                JObject wrong = Card("lord_nobody");
                Told("Take it over.", Shows(wrong));
                JObject woken = Letter();
                _check(FrontTalk.Book.Shown == null && _log.Any(l => l.Contains("lord_nobody")) && (string)woken?["kind"] == "watch" && Words(woken).Contains("lord_nobody"), "a card that names nobody isn't shown; I read why, and my lieutenant is woken to put it right (" + Seen(woken) + ")");
                Answer(Number(woken), Shows(wrong));
                _check(Letter() == null, "wrong once more after such a wake, it isn't woken again");
            }

            private void ByItsWatches()
            {
                HandOver();
                int n = Say("Send gold.");
                Answer(n, Gives(Gift("ruler", "lord_nobody", 1000)));
                Clock();
                JObject woken = Letter();
                Answer(Number(woken), Task("take_back"));
                _check((string)woken?["kind"] == "watch" && OnCard() == "lord_girion,lord_beorn", "lieutenant.task-taken-back: an answer to no words of mine doesn't take it back (" + Seen(woken) + ", " + OnCard() + ")");
            }

            // ---------- its orders ----------

            private void AnOrder()
            {
                Take();
                JObject chat = HandOver();
                int given = FrontTalk.Book.Running.Given, n = Number(chat);
                Its(n, Orders1(Defend("lord_girion"), Defend("lord_beorn")) + ", \"say\": \"Both guard the castle.\", \"detail\": \"The orcs are far.\"");
                string before = Given();
                Clock();
                AgentChannel.AgentOrder o = _given.FirstOrDefault();
                _check(before == "nothing given" && _given.Count == 2 && o.Front && o.Of == "chat-" + given + ".json" && o.File == "chat-" + n + ".json" && o.Realm == "player_k", "lieutenant.task-alone: its orders wait for the clock and are given without asking me, as old as my words that gave the task (" + before + " | " + Given() + ", of " + o?.Of + ")");
                _check(_log.Contains("Orc front: Both guard the castle.") && !_log.Any(l => l.Contains("The orcs are far.")), "lieutenant.task-report-where: the first line of its report stands in the message log (" + Log() + ")");
                _check(File.Exists(Path.Combine(FrontDir, "orders", "done", "chat-" + n + ".json")), "its answer is set aside like every other");
                Take();
                Frame();
                Told("Report.", Task("tell", new JObject { ["words"] = "Report." }));
                chat = Asked();
                _check(Lines(chat, "orders").Count == 2 && Lines(chat, "orders").All(l => l.Contains("taken by the game")), "it is told what became of them (" + All1(chat, "orders") + ")");
            }

            /// <summary>The simplest order through the game's own door: a line in the task's receipts, none in the lieutenant's.</summary>
            private void OnTheDoor()
            {
                JObject chat = HandOver();
                Receipts();
                NewLines("lieutenant");
                Its(Number(chat), Orders1(Defend("lord_girion")));
                Clock();
                string its = Receipts(), mine = string.Join("\n", NewLines("lieutenant"));
                _check(its.Contains("chat-" + Number(chat) + ".json order 1 (lord_girion defend") && its.Contains(": APPLIED.") && !mine.Contains("lord_girion"), "contract: front\\receipts.log has a line for it, the lieutenant's own has none (" + its + " | " + mine + ")");
                _check(Orders.HeldBy(_girion.PartyBelongedTo)?.Tool == "defend", "and the lord holds it (" + Orders.HeldBy(_girion.PartyBelongedTo)?.ToolText + ")");
                Told("Report.", Task("tell", new JObject { ["words"] = "Report." }));
                chat = Asked();
                _check(All1(chat, "orders").Contains("in force"), "lieutenant.task-report-true: the task reads that it is in force only since the game has him on it (" + All1(chat, "orders") + ")");
            }

            /// <summary>What goes to the game is the verdict's own order, with the card's limit in it: also in a next order, in a proposal, and by the card as it is when its turn comes.</summary>
            private void WithTheLimit()
            {
                Take();
                JObject card = Card();
                card["take"] = new JArray("town_far");
                card["pull_back"] = 0.6;
                Told("Take over the orc front.", Shows(card));
                Told("Yes, do that.", Task("begin"));
                JObject chat = Asked();
                const string far = "\"do\": \"besiege\", \"at\": \"town_far\"";
                Its(Number(chat), Orders1("{\"lord\": \"lord_girion\", " + far + ", \"pull_back\": 2}", "{\"lord\": \"lord_beorn\", \"do\": \"goto\", \"at\": \"castle_mine\", \"then\": {" + far + "}}") + ", \"propose\": [{\"lord\": \"lord_girion\", " + far + ", \"why\": \"later\"}]");
                Clock();
                double Limit(AgentChannel.AgentOrder o) => o != null && o.Settings.TryGetValue("pull_back", out double d) ? d : -1;
                double next = (double?)_given.LastOrDefault()?.Then?["pull_back"] ?? -1;
                _check(_given.Count == 2 && Limit(_given[0]) == 0.6 && next == 0.6, "lieutenant.task-limit-in-orders: the game gets the verdict's order, the card's limit in it and in its next one (" + Given() + "; " + Limit(_given.FirstOrDefault()) + ", " + next + ")");
                string notes = Notes();
                _check(System.Text.RegularExpressions.Regex.Matches(notes, "\"pull_back\":0.6").Count == 2, "so has what it proposes, as it is given on my yes (" + notes + ")");
                // the card is changed while an order waits for the clock
                Told("Go on.", Task("tell", new JObject { ["words"] = "Go on." }));
                chat = Asked();
                _given.Clear();
                Its(Number(chat), Orders1("{\"lord\": \"lord_girion\", " + far + "}"));
                Told("Pull back sooner.", Task("change", new JObject { ["card"] = new JObject { ["pull_back"] = 0.4 } }));
                Clock();
                _check(_given.Count == 1 && Limit(_given[0]) == 0.4, "and the limit is the card's when the order's turn comes (" + Limit(_given.FirstOrDefault()) + ")");
            }

            private void OverTheCard()
            {
                Take();
                JObject chat = HandOver();
                Receipts();
                Its(Number(chat), Orders1(Defend("lord_dain"), "{\"lord\": \"lord_beorn\", \"do\": \"besiege\", \"at\": \"town_far\"}", Defend("lord_girion"), "{\"lord\": \"lord_girion\", \"do\": \"gift\", \"target\": \"lord_beorn\", \"amount\": 5}"));
                Clock();
                string receipts = Receipts();
                _check(Given() == "chat-" + Number(chat) + ".json lord_girion defend castle_mine", "lieutenant.task-over-the-card: a lord not on the card, a place that may not be taken and gold aren't given, the other order is (" + Given() + ")");
                _check(_log.Any(l => l.StartsWith("Orc front: ")) && Kept("front").Last().Contains("lord_dain") && Kept("front").Last().Contains("town_far") && receipts.Split('\n').Count(l => l.Contains("NOT GIVEN")) == 3, "they are proposals to me with the reason, and its receipts say so (" + Log() + " | " + receipts + ")");
                string notes = Notes();
                _check(notes.Contains("lord_dain") && notes.Contains("\"at\":\"town_far\"") && notes.Contains("proposal 1: ") && notes.Contains("\"do\": \"agree\", \"proposals\": [2]"), "my lieutenant has them with my next words, as they would be given (" + notes + ")");
                Told("Go on.", Task("tell", new JObject { ["words"] = "Go on." }));
                chat = Asked();
                _check(Lines(chat, "proposals").Count == 3, "the task reads that they wait (" + All1(chat, "proposals") + ")");
                int kept = Kept("front").Count;
                Its(Number(chat), Orders1(Defend("lord_dain")));
                _check(Kept("front").Count == kept, "the same one again isn't told a second time");
                Answer(Say("Yes, Dain to my castle."), Gives(Defend("lord_dain")));
                Clock();
                Told("Go on.", Task("tell", new JObject { ["words"] = "Go on." }));
                chat = Asked();
                _check(Lines(chat, "proposals").Count == 2 && !All1(chat, "proposals").Contains("lord_dain"), "one I agree to is given and waits no more (" + All1(chat, "proposals") + ")");
                Its(Number(chat), "\"say\": null");
                Hours(112080);
                Told("Go on.", Task("tell", new JObject { ["words"] = "Go on." }));
                Its(Number(Asked()), "\"say\": null");
                Told("Go on.", Task("tell", new JObject { ["words"] = "Go on." }));
                _check(Lines(Asked(), "proposals").Count == 0, "and what I let lie for three days is let go");
            }

            /// <summary>Three lords guard my castle while a host is near, and two have to stay: of three orders, each allowed by itself, only one goes.</summary>
            private void NotAllAtOnce()
            {
                JObject card = Card("lord_girion", "lord_beorn", "lord_dain");
                card["stay"] = 2;
                Told("Take over the orc front.", Shows(card));
                Told("Yes, do that.", Task("begin"));
                JObject chat = Asked();
                Its(Number(chat), Orders1(Defend("lord_girion"), Defend("lord_beorn"), Defend("lord_dain")));
                Clock();
                bool guard = new[] { _girion, _beorn, _dain }.All(h => Orders.HeldBy(h.PartyBelongedTo)?.Tool == "defend");
                Reads(Hosted(112001));
                Frame();
                Told("Move.", Task("tell", new JObject { ["words"] = "Move." }));
                chat = Asked();
                Take();
                string away(string lord) => "{\"lord\": \"" + lord + "\", \"do\": \"hold\"}";
                Its(Number(chat), Orders1(away("lord_girion"), away("lord_beorn"), away("lord_dain")));
                // a second answer while the first one's orders still wait for the clock
                Told("And now?", Task("tell", new JObject { ["words"] = "And now?" }));
                chat = Asked();
                Its(Number(chat), Orders1(away("lord_beorn")));
                Clock();
                _check(guard && FrontReading.Latest?.Places.Any(p => p.HostNear) == true && _given.Count == 1 && _given[0].Lord == "lord_girion", "lieutenant.task-keeps-places: with a host near, one of three may go and the others stay, also when the next answer asks again (" + guard + ", " + Given() + ")");
            }

            /// <summary>An hour in which five lords of Mordor stand a few hours from my castle.</summary>
            private Snapshot Hosted(double hours)
            {
                Snapshot s = Hour(hours, false);
                for (int i = 0; i < 6; i++)
                {
                    var orc = new PartyRow { Id = "p_orc" + i, Leader = "lord_orc" + i, Name = "Orc " + i, Faction = "mordor", Kind = "lord", Men = 500, Strength = 500, Speed = 4, X = 125 + i, Y = 100, Doing = "Hold", Spottable = true };
                    s.Parties.Add(orc);
                    s.PartyById[orc.Id] = orc;
                    s.WatchedSees[orc.Id] = new Sighting { Party = orc.Id, By = "castle_mine", Distance = 25 };
                }
                return s;
            }

            // ---------- my own orders ----------

            private void WhatIOrder()
            {
                Take();
                JObject chat = HandOver();
                Its(Number(chat), Orders1(Defend("lord_beorn"), Defend("lord_girion")));   // both wait for the clock
                int n = Say("Beorn goes to my castle.");
                Answer(n, Gives(Goto("lord_beorn")));
                Clock();
                _check(OnCard() == "lord_girion" && Receipt(n).Contains("lord_beorn"), "lieutenant.task-mine-wins: a lord I order through my lieutenant leaves the task (" + OnCard() + " | " + Receipt(n) + ")");
                Hours(112007);
                Frame();
                chat = Asked();
                _check(All1(chat, "news").Contains("lord_beorn") && All1(chat, "news").Contains("fill the gap"), "the task is told and is to fill the gap (" + All1(chat, "news") + ")");
                _given.Clear();
                Its(Number(chat), Orders1(Defend("lord_beorn")));
                Clock();
                _check(_given.Count == 0, "lieutenant.task-never-over-mine: no later order of the task takes the place of mine (" + Given() + ")");
                // an order of mine for another lord, and one that gives a lord nothing to do
                Answer(Say("Pay Girion less."), Gives("{\"lord\": \"lord_girion\", \"do\": \"wages\", \"cap\": 500}"));
                Clock();
                _check(OnCard() == "lord_girion", "a cap on his wages is no order to him (" + OnCard() + ")");
                FrontTalk.Mine("lord_girion", "a check");
                _check(FrontTalk.Book.Running == null, "contract: a check says it with Mine; with the last lord the task is over (" + OnCard() + ")");
            }

            private void CalledToMyArmy()
            {
                Take();
                JObject chat = HandOver();
                Its(Number(chat), Orders1(Defend("lord_girion")));
                // I call him to my army while the task's order still waits
                var army = _me.PartyBelongedTo.Army;
                Put(_girion.PartyBelongedTo, "_army", army);
                Orders.JoinedArmy(_girion.PartyBelongedTo);
                bool called = Orders.CalledByRuler(_girion.PartyBelongedTo);
                Clock();
                _check(called && OnCard() == "lord_beorn" && _given.Count == 0, "lieutenant.task-mine-wins: a lord I call to my army leaves the task, and its order that waited isn't given (" + called + ", " + OnCard() + ", " + Given() + ")");
                _check(_log.Any(l => l.Contains("lord_girion") && l.Contains("you called him")), "I read that he left, and why (" + Log() + ")");
                // one who marches with me already when I hand him over
                Load();
                HandOver();
                Frame();
                _check(OnCard() == "lord_girion,lord_beorn", "one whom I had called before I handed the front over stays on the card (" + OnCard() + ")");
            }

            private void InThePanel()
            {
                PartyAIControls.SubModule.PartySettingsManager = new PartyAIControls.CampaignBehaviors.PartyAIClanPartySettingsManager();
                TFAOMFixes.VassalOrders.Commanded.Add("lord_beorn");
                PacLink.Reset(null);
                try
                {
                    HandOver();
                    Frame();
                    var o = new PartyAIControls.PAICustomOrder(null, PartyAIControls.PAICustomOrder.OrderType.PatrolClanLands);
                    PartyAIControls.SubModule.PartySettingsManager.Settings(_beorn).SetOrder(o);
                    Frame();
                    _check(OnCard() == "lord_girion", "lieutenant.task-mine-wins: a lord I order in the panel of Party AI Controls leaves the task at the next frame (" + OnCard() + ", by hand: " + PacLink.ByHand(_beorn) + ")");
                }
                finally { PartyAIControls.SubModule.PartySettingsManager = new PartyAIControls.CampaignBehaviors.PartyAIClanPartySettingsManager(); PacLink.Reset(null); }
            }

            private void TheLastLord()
            {
                HandOver("lord_beorn");
                int ended = Kept("front_ended").Count;
                FrontTalk.Mine("lord_beorn", "you called him to your army");
                _check(FrontTalk.Book.Running == null && Kept("front_ended").Count == ended + 1 && _log.Any(l => l.StartsWith("Orc front: ") && l.Contains("no lord is left")), "lieutenant.task-ends: with no lord left it ends with a last report that says so (" + Log() + ")");
            }

            private void OneDies()
            {
                HandOver();
                Put(_beorn, "_heroState", Hero.CharacterStates.Dead);
                Frame();
                _check(OnCard() == "lord_girion", "lieutenant.task-lord-gone: a lord who has died is struck off (" + OnCard() + ")");
                Told("Report.", Task("tell", new JObject { ["words"] = "Report." }));
                JObject chat = Asked();
                Its(Number(chat), "\"say\": \"It holds.\"");
                _check(Kept("front").Last().Contains("struck off"), "and the next report says so (" + Kept("front").Last() + ")");
            }

            // ---------- taking it back ----------

            private void TakenBackByTheButton()
            {
                Take();
                JObject chat = HandOver();
                var vm = new LieutenantVM();
                vm.Refresh();
                bool line = vm.HasFront && vm.FrontText.Contains("Orc front") && !vm.FrontCardShown;
                vm.ExecuteFront();
                bool card = vm.FrontCardShown && vm.FrontCardText.Contains("Hold my castle.");
                vm.ExecuteTakeBack();
                _check(line && card && FrontTalk.Book.Running != null && vm.FrontCardText.StartsWith("If you take Orc front back now: ") && vm.FrontCardText.Contains("lord_girion and lord_beorn go into the nearest castle or town of ours"),
                       "lieutenant.task-seen: the line opens the card, and the first click on the button says what happens to the lords, and does nothing (" + vm.FrontText + " | " + vm.FrontCardText + ")");
                vm.ExecuteTakeBack();
                bool still = FrontTalk.Book.Running != null && vm.TakeBackText.StartsWith("Yes");
                _real = _real.AddSeconds(1);
                vm.ExecuteTakeBack();
                Clock();
                _check(still, "a double click on it takes nothing back: the second one counts half a second after the first at the earliest");
                _check(FrontTalk.Book.Running == null && !vm.HasFront && !vm.FrontCardShown && _given.Count == 2 && _given.All(o => o.Do == "defend" && o.At == "castle_mine" && o.File == "front-over"), "lieutenant.task-lords-after: the second takes it back, and its lords go into my castle and guard it (" + OnCard() + ", " + Given() + ")");
                _given.Clear();
                Receipts();
                Its(Number(chat), Orders1(Defend("lord_girion")) + ", \"say\": \"Late.\"");
                Clock();
                _check(_given.Count == 0 && Receipts().Contains("NOT TAKEN") && !_log.Any(l => l.Contains("Late.")), "lieutenant.task-taken-back: an answer still on its way is dropped (" + Given() + ")");
                Frame();
                _check(Asked() == null, "and it is asked no more");
            }

            private void TakenBackInWords()
            {
                foreach (string how in new[] { "keep", "free", "guard" })
                {
                    Load();
                    _given.Clear();
                    Take();
                    HandOver();
                    Told("I take it back.", Task("take_back", new JObject { ["lords"] = how }));
                    Clock();
                    string want = how == "keep" ? "nothing given" : string.Join("; ", new[] { "lord_girion", "lord_beorn" }.Select(l => "front-over " + l + (how == "free" ? " free " : " defend castle_mine")));
                    _check(FrontTalk.Book.Running == null && Given() == want, "lieutenant.task-lords-after: taken back in words, \"" + how + "\" (" + Given() + ")");
                }
            }

            private void AfterAFight()
            {
                Take();
                HandOver();
                Fights(_girion, true);
                Told("I take it back.", Task("take_back"));
                Clock();
                Frame();
                string first = Given();
                // the save is made while he still fights, and the game goes on from it
                string kept = FrontTalk.KeepForSave()?.ToString();
                Load();
                Take();
                FrontTalk.AtLoad(JObject.Parse(kept));
                Frame();
                Clock();
                string during = Given();
                Fights(_girion, false);
                Frame();
                Clock();
                _check(first == "front-over lord_beorn defend castle_mine" && during == first && Given().EndsWith("front-over lord_girion defend castle_mine"), "lieutenant.task-lords-after: one in a fight goes behind walls after it, over a save too (" + first + " | " + during + " | " + Given() + ")");
                Frame();
                Clock();
                _check(_given.Count == 2, "each once (" + Given() + ")");
            }

            private void NoOrderAfterwards()
            {
                Take();
                JObject chat = HandOver();
                Its(Number(chat), Orders1(Defend("lord_girion")));
                Told("I take it back.", Task("take_back", new JObject { ["lords"] = "keep" }));
                Clock();
                _check(_given.Count == 0, "lieutenant.task-taken-back: an order that still waited for the clock isn't given either (" + Given() + ")");
            }

            // ---------- what changed meanwhile ----------

            private static FrontNews News(string kind, string text, string place = null, string lord = null, bool danger = false) => new FrontNews { Hours = 112000, Kind = kind, Text = text, Place = place, Lord = lord, Danger = danger };

            private void ChangedMeanwhile()
            {
                Take();
                JObject chat = HandOver();
                FrontTalk.Clock.Add(News("siege", "castle_mine, which the task holds, is besieged.", "castle_mine", null, true));
                Its(Number(chat), Orders1(Defend("lord_girion"), "{\"lord\": \"lord_beorn\", \"do\": \"hold\"}"));
                Clock();
                Frame();
                JObject again = Asked();
                _check(Given() == "chat-" + Number(chat) + ".json lord_beorn hold ", "lieutenant.task-changed-meanwhile: an order for a place that was besieged after the message was written isn't given, the other is (" + Given() + ")");
                _check((string)again?["kind"] == "danger" && All1(again, "news").Contains("is besieged") && All1(again, "orders").Contains("NOT GIVEN"), "and it is asked anew at once, with what changed (" + again?["kind"] + ": " + All1(again, "news") + " | " + All1(again, "orders") + ")");
                _given.Clear();
                Its(Number(again), Orders1(Defend("lord_girion")));
                Clock();
                _check(_given.Count == 1, "the answer to that message knew of it, so its order is given (" + Given() + ")");
            }

            private void ChangedWhileItWaits()
            {
                Take();
                JObject chat = HandOver();
                Its(Number(chat), Orders1(Defend("lord_girion"), "{\"lord\": \"lord_beorn\", \"do\": \"hold\"}"));
                FrontTalk.Clock.Add(News("battle", "lord_beorn is attacked.", null, "lord_beorn", true));
                Clock();
                _check(Given() == "chat-" + Number(chat) + ".json lord_girion defend castle_mine", "lieutenant.task-changed-meanwhile: so is one for an army attacked while the order waited for the clock (" + Given() + ")");
            }

            private void NotTwice()
            {
                Take();
                JObject chat = HandOver();
                Its(Number(chat), Orders1(Defend("lord_girion")));
                Its(Number(chat), Orders1(Defend("lord_girion"), Defend("lord_beorn")));
                Its(Number(chat) + 500, Orders1(Defend("lord_beorn")));
                Clock();
                string receipts = Receipts();
                _check(_given.Count == 1 && receipts.Contains("has been answered already") && receipts.Contains("which this game has not sent"), "one answer to a message, and none to one never sent (" + Given() + ")");
            }

            // ---------- no answer ----------

            /// <summary>chat.json holds one message: one that goes out before the last has its answer takes its place, and must bring what that one told.</summary>
            private void OneMessageForAnother()
            {
                JObject chat = HandOver();
                Its(Number(chat), "\"say\": \"All quiet.\"");
                FrontTalk.Clock.Add(News("siege", "castle_mine, which the task holds, is besieged.", "castle_mine", null, true));
                Frame();
                JObject danger = Asked();
                Told("Mind the ford.", Task("tell", new JObject { ["words"] = "Mind the ford." }));
                JObject words = Asked();
                _check((string)danger?["kind"] == "danger" && (string)words?["kind"] == "words" && All1(words, "news").Contains("is besieged") && (bool)words["report_due"] && Lines(words, "words").Count == 1,
                       "lieutenant.news-none-lost: my words sent while a danger waits for its answer bring the danger too, and its report is still due (" + words?["kind"] + ": " + All1(words, "news") + ", due " + words?["report_due"] + ")");
                Its(Number(words), "\"say\": \"I see to it.\"");
                Hours(112010);
                FrontTalk.Clock.Add(News("order", "lord_girion's order is over."));
                Frame();
                chat = Asked();
                _check(!All1(chat, "news").Contains("is besieged") && !(bool)chat["report_due"], "answered, it is told no more, and nothing is due any longer (" + All1(chat, "news") + ", due " + chat?["report_due"] + ")");
            }

            private void NoAnswer()
            {
                Take();
                JObject chat = HandOver();
                _real = _real.AddSeconds(170);
                Frame();
                bool early = Asked() == null;
                _real = _real.AddSeconds(20);
                Frame();
                JObject again = Asked();
                _check(early && (string)again?["kind"] == "again" && Number(again) == Number(chat) + 1, "lieutenant.task-no-answer: after three minutes it is asked once more (" + early + ", " + again?["kind"] + ")");
                _log.Clear();
                _real = _real.AddSeconds(190);
                Frame();
                _check(Asked() == null && _log.Count(l => l.Contains("no answer came")) == 1 && FrontTalk.Book.Running != null, "if that fails too, one line in the message log tells me, and the task goes on (" + Log() + ")");
                Frame();
                _check(_log.Count(l => l.Contains("no answer came")) == 1, "once only");
                Hours(112010);
                FrontTalk.Clock.Add(News("host", "An army gathers at the ford.", "castle_mine"));
                Frame();
                chat = Asked();
                _check(chat != null && All1(chat, "news").Contains("the ford"), "and it is asked again with its next news (" + All1(chat, "news") + ")");
                Its(Number(chat), Orders1(Defend("lord_girion")));
                Clock();
                _check(_given.Count == 1, "whose answer counts (" + Given() + ")");
            }

            private void Unreadable()
            {
                JObject chat = HandOver();
                Its(Number(chat), "{\"chat\": " + Number(chat) + ", \"orders\": [");
                Frame();
                JObject again = Asked();
                _check((string)again?["kind"] == "again", "lieutenant.task-no-answer: an answer that can't be read is none: it is asked once more, without waiting (" + again?["kind"] + ")");
                Its(Number(again), "\"failed\": true");
                Frame();
                _check(Asked() == null && _log.Any(l => l.Contains("no answer came")), "nor is one that failed (" + Log() + ")");
                Load();
                chat = HandOver();
                Its(Number(chat), "\"say\": null, \"orders\": [], \"failed\": true");
                Frame();
                again = Asked();
                _check((string)again?["kind"] == "again" && Number(again) == Number(chat) + 1, "a failed first answer leads to the second question at once, with no time passing (" + again?["kind"] + ")");
            }

            // ---------- reports ----------

            private void Reports()
            {
                JObject chat = HandOver();
                Its(Number(chat), "\"say\": \"The castle holds.\"");
                _log.Clear();
                Hours(112008);
                FrontTalk.Clock.Add(News("order", "lord_girion's order is over."));
                Frame();
                chat = Asked();
                Its(Number(chat), "\"say\": null");
                _check((bool)chat["report_due"] == false && _log.Count == 0, "lieutenant.task-reports: small news needs no report, and none is made (" + Log() + ")");
                Hours(112016);
                FrontTalk.Clock.Add(News("host", "An enemy host gathers near castle_mine: 9 lords."));
                Frame();
                chat = Asked();
                Its(Number(chat), "\"say\": null");
                _check((bool)chat["report_due"] && _log.Any(l => l.StartsWith("Orc front: An enemy host gathers")), "a host that gathers is told me at once: the answer said nothing, so the game's own news is told (" + Log() + ")");
                _log.Clear();
                Hours(112016 + 73);
                Frame();
                chat = Asked();
                _check((string)chat?["kind"] == "quiet" && (bool)chat["report_due"], "lieutenant.task-report-days: after the card's days a report is due (" + chat?["kind"] + ", " + chat?["report_due"] + ")");
                Its(Number(chat), "\"say\": \"Three quiet days.\", \"detail\": \"Nobody came.\"");
                _check(Log() == "Orc front: Three quiet days." && FrontTalk.Line().Contains("Three quiet days.") && FrontTalk.Line().Contains(Text.When(112089)), "the line in the window says how it stands and when it reported (" + FrontTalk.Line() + ")");
            }

            private void AQuestion()
            {
                JObject chat = HandOver();
                Its(Number(chat), "\"ask\": \"Shall I storm Dale?\"");
                _check(FrontTalk.Line().Contains("Shall I storm Dale?") && _log.Any(l => l.Contains("Shall I storm Dale?")) && Notes().Contains("Shall I storm Dale?"), "lieutenant.task-needs-me: a question stands in the window, and I am told of it at once (" + FrontTalk.Line() + ")");
                Told("Yes, storm it.", Task("tell", new JObject { ["words"] = "Yes, storm it." }));
                _check(!FrontTalk.Line().Contains("storm Dale"), "until I answer it (" + FrontTalk.Line() + ")");
                chat = Asked();
                Its(Number(chat), "\"ask\": \"And Erebor?\"");
                Told("Mind the ford.", Task("tell", new JObject { ["words"] = "x" }));
                chat = Asked();
                Its(Number(chat), "\"ask\": \"And Erebor?\"");
                Hours(112030);
                Frame();
                chat = Asked();
                bool stands = (string)chat?["question"] == "And Erebor?";
                Its(Number(chat), "\"ask\": null");
                _check(stands && !FrontTalk.Line().Contains("Erebor"), "or it has settled itself (" + FrontTalk.Line() + ")");
            }

            private void ItEnds()
            {
                Take();
                JObject chat = HandOver();
                int ended = Kept("front_ended").Count;
                Its(Number(chat), "\"say\": \"The orcs are gone.\", \"ended\": \"its goal is reached\", " + Orders1(Defend("lord_girion")));
                Clock();
                _check(FrontTalk.Book.Running == null && Log().Contains("Orc front: The orcs are gone.") && Kept("front_ended").Count == ended + 1 && Kept("front_ended").Last().Contains("its goal is reached") && _given.All(o => o.File == "front-over") && _given.Count == 2,
                       "lieutenant.task-ends: it ends with a last report, and its lords guard (" + Log() + " | " + Given() + ")");
            }

            private void Told()
            {
                JObject chat = HandOver();
                Its(Number(chat), "\"say\": \"The castle holds.\", \"detail\": \"No orc within a day.\"");
                Lieutenant.OnPlayerSays("How is the front?");
                JObject mine = Letter();
                Lieutenant.OnPlayerSays("Well?");
                JObject again = Letter();
                Answer(Number(again));
                string later = Notes();
                _check(NotesOf(mine).Contains("The castle holds.") && NotesOf(mine).Contains("No orc within a day.") && NotesOf(again).Contains("The castle holds.") && !later.Contains("No orc within a day.") && later.Contains("\"goal\":\"Hold my castle.\""),
                       "lieutenant.task-told-to-other: my lieutenant reads what it reported with each message of mine until it has answered one, and its card with all (" + later + ")");
                _check(!All1(again, "history").Contains("The castle holds."), "it doesn't stand among our earlier lines as well");
            }

            private void TheCardChanges()
            {
                JObject chat = HandOver();
                Its(Number(chat), "\"say\": \"It holds.\"");
                Told("Dain comes along.", Task("change", new JObject { ["card"] = new JObject { ["lords"] = new JArray("lord_girion", "lord_beorn", "lord_dain") } }));
                chat = Asked();
                _check(OnCard() == "lord_girion,lord_beorn,lord_dain" && (string)chat?["kind"] == "words" && Lines(chat, "lords").Count == 3 && Kept("front_card").Last().Contains("lord_dain"), "lieutenant.task-changed: a change in my words holds at once, I read the card, and the task has it (" + OnCard() + ", " + chat?["kind"] + ")");
                Its(Number(chat), "\"say\": \"Good.\"");
                FrontTalk.Mine("lord_beorn", "a check");
                Told("Beorn goes back to the front.", Task("change", new JObject { ["card"] = new JObject { ["lords"] = new JArray("lord_girion", "lord_beorn", "lord_dain") } }));
                Frame();
                _check(OnCard() == "lord_girion,lord_beorn,lord_dain", "lieutenant.task-never-over-mine: a lord of mine comes back when I say so (" + OnCard() + ")");
            }

            /// <summary>A change my lieutenant thinks of itself waits, and a plain typed yes makes it hold.</summary>
            private void AChangeOfItsOwn()
            {
                HandOver();
                Lieutenant.OnPlayerSays("One is enough there.", true);   // from a file: no words I typed
                Answer(Number(Letter()), Task("change", new JObject { ["card"] = new JObject { ["stay"] = 1 } }));
                bool waits = FrontTalk.Book.Running.Stay == 0 && FrontTalk.Book.Shown?.Stay == 1;
                double since = FrontTalk.Book.Running.Since;
                Hours(112005);
                Told("Yes.", Task("begin"));
                _check(waits && FrontTalk.Book.Running.Stay == 1 && FrontTalk.Book.Shown == null && FrontTalk.Book.Running.Since == since, "lieutenant.task-changed: a change it thought of itself waits, and my plain yes makes it hold; it stays the same front (" + waits + ", " + FrontTalk.Book.Running.Stay + ")");
            }

            // ---------- a save and a load ----------

            /// <summary>The save is made now and loaded: what was kept is all the new game has.</summary>
            private void SaveAndLoad()
            {
                string kept = FrontTalk.KeepForSave()?.ToString(Newtonsoft.Json.Formatting.None);
                Load();
                FrontTalk.AtLoad(kept == null ? null : JObject.Parse(kept));
                Quiet();
                Asked();
            }

            private void WithTheSave()
            {
                Take();
                JObject chat = HandOver();
                Its(Number(chat), "\"say\": \"The castle holds.\", \"ask\": \"And Dale?\", " + Orders1(Defend("lord_dain"), Defend("lord_girion")));
                Clock();
                string line = FrontTalk.Line();
                double since = FrontTalk.Book.Running.Since;
                SaveAndLoad();
                _check(OnCard() == "lord_girion,lord_beorn" && FrontTalk.Book.Running.Since == since && FrontTalk.Line() == line, "lieutenant.task-with-the-save: a load brings back the card, its lords, what it last reported and what it asks (" + FrontTalk.Line() + ")");
                Frame();
                _check(Asked() == null, "nothing was open, so it isn't asked at once");
                Told("Go on.", Task("tell", new JObject { ["words"] = "Go on." }));
                JObject next = Asked();
                _check(Number(next) > Number(chat) && Lines(next, "proposals").Count == 1 && All1(next, "orders").Contains("lord_girion") && (string)next["load_id"] == Bridge.LoadId, "its numbers go on, and it knows its proposals and orders of before (" + Number(next) + ", " + All1(next, "proposals") + " | " + All1(next, "orders") + ")");
            }

            /// <summary>A report that comes while my lieutenant writes an answer to me, and then a save.</summary>
            private void ToldOverALoad()
            {
                JObject chat = HandOver();
                Lieutenant.OnPlayerSays("How is the front?");
                JObject mine = Letter();
                Its(Number(chat), "\"say\": \"The castle holds.\"");
                Answer(Number(mine));
                string kept = FrontTalk.KeepForSave().ToString(Newtonsoft.Json.Formatting.None);
                Load();
                FrontTalk.NotHeard("The castle holds.", 112000);   // as the conversation of a save brings one back that came after its last answer
                FrontTalk.AtLoad(JObject.Parse(kept));
                Quiet();
                Lieutenant.OnPlayerSays("And now?");
                string told = Lines(Letter(), "front").FirstOrDefault(x => x.StartsWith("What the front did")) ?? "";
                _check(!NotesOf(mine).Contains("The castle holds.") && told.Split(new[] { "The castle holds." }, StringSplitOptions.None).Length == 2, "lieutenant.task-told-to-other: what it reported while my lieutenant wrote to me is told with my next words, once, also after a load (" + told + ")");
            }

            private void SavedWhileItWaits()
            {
                Take();
                JObject chat = HandOver();
                Its(Number(chat), Orders1(Defend("lord_girion")));
                FrontTalk.Clock.Add(News("siege", "castle_mine is besieged.", "castle_mine", null, true));
                Frame();
                JObject open = Asked();
                SaveAndLoad();
                Clock();
                _check(open != null && _given.Count == 0, "an order that waited at the save isn't in force after the load (" + Given() + ")");
                Frame();
                bool still = Asked() == null;
                Reads(Hour(112000, true));
                Frame();
                JObject next = Asked();
                _check(still && (string)next?["kind"] == "again" && All1(next, "news").Contains("is besieged") && All1(next, "orders").Contains("when the game was saved"), "what was open is asked again once an hour has run, with its news, and the task knows that the order is gone (" + still + ", " + next?["kind"] + ": " + All1(next, "news") + " | " + All1(next, "orders") + ")");
                _check(File.Exists(Path.Combine(FrontDir, "report.txt")), "contract: the realm's report of that hour lies beside it");
                _check(All1(next, "lords").Contains("200 men") && All1(next, "area").Contains("castle_mine"), "with the realm's picture at hand its lords and its area are told from it (" + All1(next, "lords") + " | " + All1(next, "area") + ")");
            }

            /// <summary>An hour of the game as my realm sees it: Girion near my castle, which is besieged or not.</summary>
            private Snapshot Hour(double hours, bool besieged)
            {
                Snapshot s = Picture("player_k", "lord_girion", "castle_mine", hours);
                s.LoadId = Bridge.LoadId;
                s.HostileToWatched.Add("mordor");
                if (!besieged) return s;
                var gothmog = new PartyRow { Id = "p_gothmog", Leader = "lord_gothmog", Name = "lord_gothmog", Faction = "mordor", Kind = "lord", Men = 900, Strength = 900, Speed = 4, X = 101, Y = 100, Doing = "BesiegeSettlement", Besieging = "castle_mine", TargetSettlement = "castle_mine", Spottable = true };
                s.Parties.Add(gothmog);
                s.PartyById[gothmog.Id] = gothmog;
                s.WatchedSees[gothmog.Id] = new Sighting { Party = gothmog.Id, By = "castle_mine", Distance = 1 };
                s.SettlementById["castle_mine"].BesiegedBy = "mordor";
                s.SettlementById["castle_mine"].Besieger = gothmog.Id;
                return s;
            }

            private void Reads(Snapshot s)
            {
                Background.Ask(() => { Brain.OnHour(s); return true; }, 20000, out bool _);
                Quiet();
            }

            /// <summary>A made-up hour: Girion besieges Dale with another of ours, and the rest are on the road to them, as at Dale on Summer 16, 1091.</summary>
            private void OnTheWay()
            {
                var card = new FrontCard { Take = { "town_dale" }, Hold = { "castle_mine" }, Lords = { "lord_girion" } };
                Dictionary<int, ToolInstance> orders = Agents.Serving("player_k").Tools;
                Snapshot s = null;
                PartyRow Ours(string id, float x, float strength)
                {
                    var r = new PartyRow { Id = "p_" + id, Leader = "lord_" + id, Name = id, Faction = "player_k", Kind = "lord", Men = 200, Strength = strength, Speed = 4, X = x, Y = 100, Doing = "Hold" };
                    s.Parties.Add(r);
                    s.PartyById[r.Id] = r;
                    return r;
                }
                void Holding(string id, string kind, string faction, float x)
                {
                    var h = new SettlementRow { Id = id, Name = id, Kind = kind, Faction = faction, X = x, Y = 100, Gx = x, Gy = 100 };
                    s.Settlements.Add(h);
                    s.SettlementById[id] = h;
                }
                string Line(string place) => string.Join(" // ", FrontReports.Area(Runner.WorldFor(s), card, null, 45).Where(x => x.StartsWith("Ours at " + place)));
                void Anew()
                {
                    s = Hour(112001, false);
                    Holding("town_dale", "town", "mordor", 200);
                    Holding("castle_shut", "castle", "player_k", 190);
                    s.SettlementById["castle_shut"].BesiegedBy = "mordor";
                    s.SettlementById["town_dale"].BesiegedBy = "player_k";
                    PartyRow girion = s.PartyById["p_girion"];
                    girion.X = 200; girion.InSettlement = null; girion.Besieging = "town_dale"; girion.Strength = 1000;
                    Ours("elsewhere", 170, 5000);   // nobody sent him
                    Ours("camped", 201, 500).Besieging = "town_dale";
                    orders.Clear();
                }
                try
                {
                    Anew();
                    string alone = Line("town_dale");
                    _check(alone == "Ours at town_dale: 2 lords there now (lord_girion and camped), strength 1,500.", "lieutenant.task-on-the-way: with nobody on the way only who is there is told, also one the task doesn't have (" + alone + ")");

                    var siege = new ToolOrder { At = "town_dale", Party = "p_girion" };
                    for (int i = 10; i >= 1; i--) siege.Lords.Add(Ours("r" + i, 200 - 8 * i, 100 + i).Id);
                    PartyRow led = Ours("chief", 196 - 8 * 11, 300), with = Ours("marcher", 196 - 8 * 11, 200), called = Ours("called", 207, 50), fights = Ours("fighter", 180, 700), shut = Ours("shut", 190, 700), lost = Ours("lost", 90000, 700);
                    led.ArmyLeader = with.ArmyLeader = led.Id; with.Attached = true; led.ArmyStrength = 500; led.ArmyMen = 400; led.ArmyParties = 2;
                    called.ArmyLeader = "p_girion";
                    fights.InBattle = true;
                    shut.InSettlement = "castle_shut";
                    foreach (PartyRow r in new[] { led, with, fights, shut, lost }) siege.Lords.Add(r.Id);
                    orders[900] = new ToolInstance { Id = 900, Order = siege, Def = new ToolDef { Name = "besiege" } };
                    string line = Line("town_dale"), first = GrainGifts.HoursText(Runner.WorldFor(s).HoursFor(s.PartyById["p_r1"], "town_dale")), last = GrainGifts.HoursText(Runner.WorldFor(s).HoursFor(led, "town_dale"));
                    int[] at = new[] { "called (50, ", "r1 (101, " + first, "r2 (102, ", "r7 (107, " }.Select(x => line.IndexOf(x, StringComparison.Ordinal)).ToArray();
                    _check(line.StartsWith("Ours at town_dale: 2 lords there now (lord_girion and camped), strength 1,500. On the way: ") && at.All(x => x > 0) && at.SequenceEqual(at.OrderBy(x => x)) && !line.Contains("r8 (") && first != last,
                           "who is on the way is told with his strength and his hours, the nearest first, eight by name; one called to the army that lies there is one of them (" + line + ")");
                    _check(line.Contains(" and 5 more, the last in " + last + "."), "the others as a number, each lord of an army in it, with the hours of the last (" + last + ")");
                    _check(line.Contains(" All together strength " + Text.N(1500 + 50 + Enumerable.Range(1, 10).Sum(i => 100 + i) + 500) + "."), "all of them together, an army once, and nobody whom no order takes there");
                    _check(line.Contains("fighter (in a fight)") && line.Contains("shut (shut in at castle_shut)") && line.Contains("lost (no way there)"), "one who can't get there is named as that and isn't counted");

                    Anew();
                    s.PartyById["p_girion"].Besieging = null;
                    s.PartyById["p_girion"].X = 100;
                    s.PartyById["p_girion"].InSettlement = "castle_mine";
                    orders[900] = new ToolInstance { Id = 900, Order = new ToolOrder { At = "castle_mine", Party = "p_girion" }, Def = new ToolDef { Name = "defend" } };
                    string guard = Line("");
                    orders[900].Def = new ToolDef { Name = "gather" };
                    orders[900].Order.Lords.Add(Ours("late", 130, 400).Id);
                    string gathers = Line("castle_mine");
                    orders[900] = new ToolInstance { Id = 900, Order = new ToolOrder { At = "town_dale", Party = "p_girion" }, Def = new ToolDef { Name = "besiege" } };
                    s.PartyById["p_girion"].InSettlement = null;
                    string rides = Line("town_dale");
                    _check(guard == "" && gathers.Contains("1 lord there now (lord_girion), strength 1,000. On the way: late (400, ") && gathers.Contains("All together strength 1,400.") && rides.Contains("On the way: lord_girion (1,000, "),
                           "a place where he gathers or rides to has such a line, one he only guards has none (" + guard + " | " + gathers + " | " + rides + ")");
                }
                finally { orders.Clear(); }
            }

            private void AnHour()
            {
                JObject chat = HandOver();
                Its(Number(chat), "\"say\": \"All quiet.\"");
                Reads(Hour(112001, false));
                Frame();
                bool quiet = Asked() == null;
                Hours(112002);
                Reads(Hour(112002, true));
                Frame();
                chat = Asked();
                _check(quiet && (string)chat?["kind"] == "danger" && All1(chat, "news").Contains("DANGER") && All1(chat, "news").Contains("besieged") && (bool)chat["report_due"], "an hour of the game in which my castle is besieged wakes it at once (" + quiet + ", " + chat?["kind"] + ": " + All1(chat, "news") + ")");
                _check(All1(chat, "area").Contains("lord_gothmog") && All1(chat, "area").Contains("BESIEGED by lord_gothmog") && All1(chat, "lords").Contains("200 men"), "it reads the enemy in its area and how its lords stand (" + All1(chat, "area") + " | " + All1(chat, "lords") + ")");
            }

            private void DangerOverALoad()
            {
                // open at the save: asked again with it, once
                JObject chat = HandOver();
                Its(Number(chat), "\"say\": \"All quiet.\"");
                Reads(Hour(112000, false));
                Reads(Hour(112001, true));
                Frame();
                chat = Asked();
                string open = FrontTalk.KeepForSave().ToString();
                SaveAndLoad();
                Reads(Hour(112001, true));
                Frame();
                JObject next = Asked();
                _check((string)chat?["kind"] == "danger" && (string)next?["kind"] == "again" && Lines(next, "news").Count(l => l.Contains("DANGER")) == 1, "lieutenant.task-with-the-save: a danger open at the save is asked again after the load, once (" + chat?["kind"] + ", " + next?["kind"] + ": " + All1(next, "news") + ")");
                // answered, and it still stands
                Its(Number(next), "\"say\": \"It holds.\"");
                SaveAndLoad();
                Reads(Hour(112001, true));
                Frame();
                next = Asked();
                _check(next == null, "one it had answered before the save isn't told a second time (" + next?["kind"] + ": " + All1(next, "news") + ")");
                // open at the save, and over when the game goes on
                Load();
                FrontTalk.AtLoad(JObject.Parse(open));
                Asked();
                Reads(Hour(112001, false));
                Frame();
                next = Asked();
                _check((string)next?["kind"] == "again" && All1(next, "news").Contains("besieged") && !All1(next, "news").Contains("DANGER"), "one that is over by then is told, but hurries nobody (" + next?["kind"] + ": " + All1(next, "news") + ")");
            }

            private void FromAnotherLoad()
            {
                Take();
                JObject chat = HandOver();
                SaveAndLoad();
                Its(Number(chat), Orders1(Defend("lord_girion")) + ", \"say\": \"From before.\"");
                Clock();
                _check(_given.Count == 0 && !_log.Any(l => l.Contains("From before.")) && OnCard() == "lord_girion,lord_beorn", "lieutenant.own-game: no answer from the game I left is carried out (" + Given() + ")");
            }

            private void WithoutTheFile()
            {
                Bridge.History = new History { Load = Bridge.LoadId, Before = new List<HistoryStep>() };
                HandOver();
                Quiet();
                Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out bool _);
                History mine = Bridge.History;
                int next = Background.NewGame();
                Lieutenant.Reset();
                Lieutenant.Restore(mine);
                Background.PostNewGame(next, () => { });
                Quiet();
                _log.Clear();
                FrontTalk.AtLoad(null);
                _check(FrontTalk.Book.Running == null && _log.Any(l => l.Contains("orc front") && l.Contains("isn't in its hands now")), "a save whose orders file is lost: I am told that the front isn't in its hands any more (" + Log() + ")");
                Bridge.History = null;
            }

            private void InTheOrdersFile()
            {
                HandOver();
                string f = Path.Combine(_dir, "orders-file.json");
                Background.Ask(() => { CarryOn.Write(f, "S", 112000, "L", new List<JObject>(), new List<JObject>(), front: FrontTalk.KeepForSave()); return true; }, 20000, out bool _);
                JObject o = JObject.Parse(File.ReadAllText(f));
                _check(o["front"]?["book"] != null, "contract: the save's orders file has it in the field front (" + o["front"]?.ToString(Newtonsoft.Json.Formatting.None).Length + ")");
                typeof(CarryOn).GetMethod("AtLoad").Invoke(null, new object[] { null, double.NaN });
                Quiet();
            }

            private void TheWindow()
            {
                var vm = new LieutenantVM();
                vm.Refresh();
                bool none = !vm.HasFront && vm.FrontText == "" && !vm.FrontCardShown;
                HandOver();
                vm.Refresh();
                vm.ExecuteFront();
                vm.ExecuteTakeBack();
                bool sure = vm.TakeBackText.StartsWith("Yes");
                vm.ExecuteFront();
                bool closed = !vm.FrontCardShown;
                vm.ExecuteFront();
                _check(none && sure && closed && vm.FrontCardShown && !vm.TakeBackText.StartsWith("Yes") && !vm.FrontCardText.StartsWith("If you take"), "the card closed and opened again asks for two clicks anew (" + vm.TakeBackText + ")");
            }

            /// <summary>Sieges carried on from a save made before there was a limit: my lieutenant reads them until it has answered.</summary>
            private void OldSieges()
            {
                var old = (List<string>)Field(typeof(CarryOn), "OldSieges").GetValue(null);
                old.Add("lord_girion besieges town_far, and has no limit for pulling back.");
                Lieutenant.OnPlayerSays("How do we stand?");
                JObject chat = Letter();
                Answer(Number(chat));
                Lieutenant.OnPlayerSays("And now?");
                JObject later = Letter();
                _check(Lines(chat, "sieges_without_limit").Count == 1 && later["sieges_without_limit"] == null, "contract safer-orders: my lieutenant is told of sieges without a limit until it has answered (" + All1(chat, "sieges_without_limit") + " | " + later["sieges_without_limit"] + ")");
            }

            // ---------- what a fresh reader found (Dec 30) ----------

            /// <summary>What stands in my lieutenant's window.</summary>
            private static List<string> InWindow() => ((List<KeyValuePair<string, uint>>)Field(typeof(LieutenantWindow), "Lines").GetValue(null)).Select(l => l.Key).ToList();
            private static string With(params string[] lords) => Task("change", new JObject { ["card"] = new JObject { ["lords"] = new JArray(lords) } });
            private const string All3 = "lord_girion,lord_beorn,lord_dain";

            private static void Calls(Hero lord, Hero me)
            {
                Army army = me.PartyBelongedTo.Army;
                Put(army, "_parties", new MBList<MobileParty> { me.PartyBelongedTo, lord.PartyBelongedTo });
                Put(lord.PartyBelongedTo, "_army", army);
                Orders.JoinedArmy(lord.PartyBelongedTo);
            }

            /// <summary>Party AI Controls is there, and I may order these lords in its panel.</summary>
            private static void Panel(Action then, params string[] lords)
            {
                PartyAIControls.SubModule.PartySettingsManager = new PartyAIControls.CampaignBehaviors.PartyAIClanPartySettingsManager();
                foreach (string l in lords) TFAOMFixes.VassalOrders.Commanded.Add(l);
                PacLink.Reset(null);
                try { then(); }
                finally { PartyAIControls.SubModule.PartySettingsManager = new PartyAIControls.CampaignBehaviors.PartyAIClanPartySettingsManager(); PacLink.Reset(null); }
            }
            private static void ByHand(Hero lord)
                => PartyAIControls.SubModule.PartySettingsManager.Settings(lord).SetOrder(new PartyAIControls.PAICustomOrder(null, PartyAIControls.PAICustomOrder.OrderType.PatrolClanLands));

            private void WhatTheGameKnows()
            {
                Take();
                FrontWorld w = FrontTalk.GameNow();
                string ids = string.Join(",", new[] { "lord_girion", "[lord_girion]", "Lord_Girion", "castle_mine", "Castle_Mine", "irion", "nobody at all", "", "lord_" }.Select(x => w.Id(x) ?? "none"));
                _check(ids == "lord_girion,lord_girion,lord_girion,castle_mine,castle_mine,lord_girion,none,none,none", "contract: Id gives the id of a place or lord however it was written, and none for nobody and for a word that fits several (" + ids + ")");
                _check(w.LeadsNow("lord_girion"), "and an id written otherwise doesn't hide the lord afterwards");
                string alone = string.Join(",", w.ArmyOf("lord_girion") ?? new string[0]);
                Calls(_girion, _me);
                string mine = string.Join(",", FrontTalk.GameNow().ArmyOf("lord_girion") ?? new string[0]);
                _check(alone == "lord_girion" && mine == "main_hero,lord_girion", "contract: ArmyOf gives the lords of his army, its leader first (" + alone + " | " + mine + ")");
                Alone(_girion);
                JObject chat = HandOver();
                Its(Number(chat), Orders1(Defend("lord_girion"), Then(Defend("lord_beorn"), "{\"do\": \"patrol\", \"at\": \"castle_mine\"}")));
                w = FrontTalk.GameNow();
                _check(w.GuardOf("lord_girion") == "castle_mine" && w.GuardOf("lord_beorn") == null, "contract: a guard order that waits counts as guarding, one whose next order leads away doesn't (" + w.GuardOf("lord_girion") + ", " + w.GuardOf("lord_beorn") + ")");
            }

            private void MineBesideAChange()
            {
                Take();
                HandOver();
                Told("Dain comes along, and Beorn goes to my castle for me.", With(All3.Split(',')) + ", " + Gives(Goto("lord_beorn"), Goto("lord_dain")));
                Clock();
                _check(OnCard() == "lord_girion,lord_dain", "lieutenant.task-mine-wins: my order to a lord who was on the card before takes him off it, though the same answer changes the card; one whom that answer puts on it stays (" + OnCard() + ")");
                // given before the change, carried out after it; and the lord named in part, as the game takes it
                Load();
                Take();
                HandOver();
                Answer(Say("Beorn goes to my castle."), Gives(Goto("beorn")));
                Told("Dain comes along.", With(All3.Split(',')));
                bool on = OnCard() == All3;
                Clock();
                _check(on && OnCard() == "lord_girion,lord_dain", "so does one that waited for the clock while the card was changed, and one that names him in part (" + on + ", " + OnCard() + ")");
            }

            private void MineBeforeTheAnswer()
            {
                HandOver();
                int n = Say("Dain comes along.");
                FrontTalk.Mine("lord_beorn", "you called him to your army");
                _log.Clear();
                Answer(n, With(All3.Split(',')));
                _check(OnCard() == "lord_girion,lord_dain" && _log.Any(l => l.Contains("lord_beorn") && l.Contains("stays with your own order")), "lieutenant.task-never-over-mine: an answer written before I took a lord doesn't put him back on the card, and I read so (" + OnCard() + " | " + Log() + ")");
                Told("Beorn goes back to the front.", With(All3.Split(',')));
                _check(OnCard() == All3, "later words of mine do (" + OnCard() + ")");
                Load();
                Panel(() =>
                {
                    Told("Take over the orc front.", Shows(Card()));
                    int yes = Say("Yes, do that.");
                    ByHand(_beorn);
                    Answer(yes, Task("begin"));
                    _check(OnCard() == "lord_girion", "nor does a front begin with a lord whom I ordered in the panel after my yes (" + OnCard() + ")");
                }, "lord_beorn");
            }

            private void MineAfterwards()
            {
                Panel(() =>
                {
                    Take();
                    HandOver();
                    Fights(_girion, true);
                    Fights(_beorn, true);
                    Told("I take it back.", Task("take_back"));
                    Clock();
                    Frame();
                    string before = Given();
                    ByHand(_beorn);
                    Calls(_girion, _me);
                    Fights(_girion, false);
                    Fights(_beorn, false);
                    Frame();
                    Clock();
                    _check(before == "nothing given" && _given.Count == 0, "lieutenant.task-lords-after: one I ordered by hand or called to my army since the task was over is sent nowhere (" + Given() + ")");
                }, "lord_beorn");
            }

            private void TakenBackWhileOneWaits()
            {
                Take();
                JObject chat = HandOver();
                Its(Number(chat), Orders1(Defend("lord_beorn")));   // it waits for the clock
                FrontTalk.Click();
                FrontTalk.ClickTakeBack();
                string says = FrontTalk.CardText();
                _real = _real.AddSeconds(1);
                FrontTalk.ClickTakeBack();
                Clock();
                _check(says.Contains("lord_girion and lord_beorn go into the nearest castle") && Given() == "front-over lord_girion defend castle_mine; front-over lord_beorn defend castle_mine", "lieutenant.task-lords-after: an order that waited isn't one he holds: he is sent home like the others, and I read so before (" + says.Split('\n')[0] + " | " + Given() + ")");
            }

            private void WaitingAtASave()
            {
                Take();
                JObject chat = HandOver();
                Its(Number(chat), Orders1(Defend("lord_girion")));
                JObject kept = JObject.Parse(FrontTalk.KeepForSave().ToString());
                Lieutenant.SavedWhileWaiting("S", 0, 0, FrontTalk.WaitingIn(kept));
                bool said = _log.Any(l => l.Contains("1 order of the front in your lieutenant's hands still waits for the clock"));
                Load();
                Take();
                _log.Clear();
                FrontTalk.AtLoad(kept);
                Quiet();
                _check(said && _log.Any(l => l.Contains("still waited for the game's clock when this save was made") && l.Contains("castle_mine")), "lieutenant.task-with-the-save: I read at the save and at its load that an order of the front isn't in it (" + said + " | " + Log() + ")");
                Asked();
                Reads(Hour(112000, false));
                Frame();
                JObject next = Asked();
                _check((string)next?["kind"] == "again" && All1(next, "orders").Contains("when the game was saved") && Notes().Contains("still waited"), "the front is asked anew once an hour has run, and my lieutenant knows it (" + next?["kind"] + ": " + All1(next, "orders") + ")");
            }

            private void AnsweredLater()
            {
                HandOver();   // its first message is never answered
                FrontTalk.Clock.Add(News("siege", "castle_mine is besieged.", "castle_mine", null, true));
                Told("Report.", Task("tell", new JObject { ["words"] = "Report." }));
                JObject second = Asked();
                Its(Number(second), "\"say\": \"I see to it.\"");
                JObject kept = FrontTalk.KeepForSave();
                _check(!(bool)kept["open"] && !kept["news"].Any(), "lieutenant.task-with-the-save: a message that a later one took the place of isn't open once that is answered, and its news doesn't come back at a load (" + kept["open"] + ", " + kept["news"].Count() + ")");
            }

            private void FileWordsAreNoYes()
            {
                Told("Take over the orc front.", Shows(Card()));
                Lieutenant.OnPlayerSays("Take it over at once.", true);
                Letter();
                int n = Say("How do we stand?");
                Answer(n, Task("begin"));
                _check(FrontTalk.Book.Running == null && FrontTalk.Book.Shown != null, "lieutenant.task-begins: words from a file that wait with typed ones aren't typed (" + OnCard() + ")");
                Told("Yes, do that.", Task("begin"));
                Lieutenant.OnPlayerSays("Dain comes along.", true);
                Letter();
                n = Say("How do we stand?");
                string before = OnCard();
                Answer(n, With(All3.Split(',')));
                _check(before == "lord_girion,lord_beorn" && OnCard() == before && FrontTalk.Book.Shown?.Lords.Count == 3, "lieutenant.task-changed: nor does a change out of them hold at once: it waits for my yes (" + before + " | " + OnCard() + ")");
            }

            private void RefusedAfterAReport()
            {
                JObject chat = HandOver();
                Its(Number(chat), "\"say\": \"Both hold the castle.\", " + Orders1(Defend("lord_girion"), Defend("lord_beorn").TrimEnd('}') + ", \"nonsense\": 5}"));
                bool named = InWindow().Last(l => l.Contains("not begun yet")).Contains("lord_beorn");
                _log.Clear();
                Clock();
                List<string> since = InWindow().SkipWhile(l => !l.Contains("not begun yet")).Skip(1).ToList();
                _check(named && since.Count(l => l.Contains("the game refused an order that the last report named") && l.Contains("lord_beorn") && l.Contains("nonsense")) == 1 && !since.Any(l => l.Contains("lord_girion")) && !_log.Any(l => l.Contains("refused")),
                       "lieutenant.task-report-true: an order that a report named and the game then refuses is told in the window, with the reason, and not in the message log (" + string.Join(" / ", since) + " | " + Log() + ")");
                Hours(112007);
                Frame();
                JObject next = Asked();
                _check((bool?)next?["report_due"] == true && All1(next, "news").Contains("nonsense") && Notes().Contains("the last report named"), "the front's next look owes me a report, and my lieutenant knows of it (" + next?["report_due"] + ", " + All1(next, "news") + ")");
                Its(Number(next), "\"say\": \"Beorn holds it now.\"");
                Hours(112014);
                FrontTalk.Clock.Add(News("order", "lord_girion's order is over."));
                Frame();
                next = Asked();
                _check((bool?)next?["report_due"] == false, "once (" + next?["report_due"] + ")");
            }

            private void AnsweredMeanwhile()
            {
                JObject chat = HandOver();
                Its(Number(chat), "\"ask\": \"Shall I storm Dale?\"");
                Hours(112007);
                FrontTalk.Clock.Add(News("host", "An army gathers at the ford.", "castle_mine"));
                Frame();
                JObject older = Asked();
                Told("Yes, storm it.", Task("tell", new JObject { ["words"] = "Yes, storm it." }));
                JObject newer = Asked();
                _log.Clear();
                Its(Number(older), "\"ask\": \"May I storm Dale now?\"");
                bool quiet = !_log.Any(l => l.Contains("storm Dale")) && !FrontTalk.Line().Contains("storm Dale");
                Its(Number(newer), "\"ask\": \"And Erebor?\"");
                _check(older != null && quiet && FrontTalk.Line().Contains("And Erebor?"), "lieutenant.task-needs-me: a question I have answered isn't put to me anew by an answer to older words; one in the answer to mine is (" + Log() + " | " + FrontTalk.Line() + ")");
            }

            private void FileLost()
            {
                HandOver();
                Load();
                _log.Clear();
                int ended = Kept("front_ended").Count;
                var thread = (List<JObject>)Field(typeof(Lieutenant), "Thread").GetValue(null);
                thread.Add(new JObject { ["k"] = "front_card", ["say"] = "runs", ["t"] = "orc front\nHold my castle." });
                FrontTalk.AtLoad(null);
                FrontTalk.AtLoad(null);
                Quiet();
                _check(_log.Count(l => l.Contains("its orders file is missing")) == 1 && Kept("front_ended").Count == ended + 1, "lieutenant.task-with-the-save: a save whose orders file is lost says once that its front is gone (" + Log() + ")");
            }

            // ---------- my yes to what it asks for, and the card that waits (Dec 30) ----------

            private static string Asks(params string[] orders) => "\"propose\": [" + string.Join(", ", orders) + "]";
            private static string Agree(params int[] numbers) => Task("agree", numbers.Length == 0 ? null : new JObject { ["proposals"] = new JArray(numbers) });
            private const string Far = "{\"lord\": \"lord_beorn\", \"do\": \"watch\", \"at\": \"p500_500\"}";
            private JObject Report1() { Told("Report.", Task("tell", new JObject { ["words"] = "Report." })); return Asked(); }

            private void MyYes()
            {
                JObject chat = HandOver();
                Its(Number(chat), Asks(Goto("lord_beorn")));
                Answer(Say("Yes, do that."), Gives(Goto("beorn")));
                JObject between = Report1();
                Its(Number(between), Asks(Goto("lord_beorn")));   // written before the clock has run: it asks once more
                bool once = !FrontTalk.KeepForSave()["orders"].Any(o => (string)o["state"] == "asked");
                Clock();
                string kept = OnCard();
                JObject after = Report1();
                _check(Lines(between, "proposals").Count == 0 && All1(between, "orders").Contains("your ruler said yes to") && All1(between, "orders").Contains("hasn't begun") && once, "my yes to what it asked for, the order written out: it waits for the clock and is asked for no more (" + All1(between, "orders") + ")");
                _check(kept == "lord_girion,lord_beorn" && All1(after, "orders").Contains("your ruler said yes to") && All1(after, "orders").Contains("in force"), "it is the front's own order: its lord stays on the card, and the front reads what the game made of it (" + kept + " | " + All1(after, "orders") + ")");
                Receipts();
                Its(Number(after), Orders1(Defend("lord_beorn")));
                Clock();
                _check(Orders.HeldBy(_beorn.PartyBelongedTo)?.Tool == "defend" && Receipts().Contains("APPLIED"), "later the front may order him again (" + Orders.HeldBy(_beorn.PartyBelongedTo)?.ToolText + ")");
            }

            private void ADifferentOrder()
            {
                JObject chat = HandOver();
                Its(Number(chat), Asks(Goto("lord_girion"), Goto("lord_beorn")));
                Answer(Say("Girion may go, Beorn defends the castle."), Gives(Goto("lord_girion"), Defend("lord_beorn")));
                Clock();
                _check(OnCard() == "lord_girion", "lieutenant.task-mine-wins: of two in one answer the one whose order differs from what was asked is mine and leaves, the other stays (" + OnCard() + ")");
            }

            private void AYesOutsideItsArea()
            {
                Take();
                JObject chat = HandOver();
                Receipts();
                Its(Number(chat), Orders1(Far));
                string receipts = Receipts();
                Told("Yes, let him watch there.", Agree(1));
                Clock();
                JObject after = Report1();
                _check(receipts.Contains("NOT GIVEN") && receipts.Contains("outside the area") && _given.Count == 1 && _given[0].At == "p500_500" && OnCard() == "lord_girion,lord_beorn" && All1(after, "orders").Contains("your ruler said yes to") && All1(after, "orders").Contains("taken by the game"),
                       "a yes may lead over the card, out of its area, and he stays on it (" + receipts + " | " + OnCard() + " | " + All1(after, "orders") + ")");
            }

            private void AYesOverALoad()
            {
                JObject chat = HandOver();
                Its(Number(chat), Asks(Goto("lord_beorn")));
                SaveAndLoad();
                Told("Yes, do that.", Agree(1));
                JObject waits = JObject.Parse(FrontTalk.KeepForSave().ToString());
                Clock();
                string card = OnCard();
                _check(card == "lord_girion,lord_beorn" && All1(Report1(), "orders").Contains("your ruler said yes to"), "a save and a load between its proposal and my yes change nothing (" + card + ")");
                // saved while my yes waited for the clock: that save doesn't have the order, so I read so and it is asked for as before
                Load();
                _log.Clear();
                FrontTalk.AtLoad(waits);
                Quiet();
                Asked();
                bool again = Notes().Contains("proposal 1: "), said = _log.Any(l => l.Contains("still waited for the game's clock"));
                Answer(Say("Yes, as I said."), Gives(Goto("lord_beorn")));
                JObject written = JObject.Parse(FrontTalk.KeepForSave().ToString());
                Clock();
                _check(FrontTalk.WaitingIn(waits) == 1 && FrontTalk.WaitingIn(written) == 1 && again && said && OnCard() == card, "one saved while my yes waited is asked for as before, and my yes counts then (" + again + ", " + said + ", " + OnCard() + ")");
                Its(Number(Report1()), Asks(Defend("lord_girion")));
                _check((int)FrontTalk.KeepForSave()["orders"].Last(o => (string)o["state"] == "asked")["number"] == 2, "its proposals are counted on over a load");
            }

            private void AYesTheGameRefuses()
            {
                foreach (bool number in new[] { true, false })
                {
                    Load();
                    Hours(112000);
                    string odd = Goto("lord_beorn").TrimEnd('}') + ", \"nonsense\": 5}";
                    JObject chat = HandOver();
                    Its(Number(chat), Asks(odd));
                    _log.Clear();
                    Told("Yes, do that.", number ? Agree(1) : Gives(odd));
                    Clock();
                    int told = _log.Count(l => l.Contains("nonsense"));
                    Hours(112007);
                    Frame();
                    JObject next = Asked();
                    _check(OnCard() == "lord_girion,lord_beorn" && told == 1 && All1(next, "news").Contains("the order your ruler said yes to") && All1(next, "orders").Contains("REFUSED"),
                           "one the game refuses is told to me once and is news to the front, and its lord stays (" + number + ", " + told + ", " + OnCard() + " | " + All1(next, "news") + ")");
                }
            }

            private void YesByNumber()
            {
                Take();
                JObject card = Card();
                card["pull_back"] = 0.6;
                Told("Take over the orc front.", Shows(card));
                Told("Yes, do that.", Task("begin"));
                JObject chat = Asked();
                _log.Clear();
                Its(Number(chat), Asks(Goto("lord_girion"), "{\"lord\": \"lord_beorn\", \"do\": \"besiege\", \"at\": \"town_far\"}"));
                string shown = Kept("front").Last(), notes = Notes();
                FrontTalk.Click();
                string window = FrontTalk.CardText();
                JObject next = Report1();
                _check((int?)next["proposals"]?[1]?["number"] == 2 && ((string)next["proposals"][1]["text"]).StartsWith("2: ") && new[] { shown, notes, window }.All(x => x.Contains("proposal 1: ") && x.Contains("proposal 2: ")),
                       "contract: each proposal has its number, for the front, for my lieutenant, in the report and in the window (" + next["proposals"] + " | " + shown + " | " + window + ")");
                int yes = Told("Yes, besiege it.", Agree(2));
                string before = Given();
                Clock();
                AgentChannel.AgentOrder o = _given.LastOrDefault();
                _check(before == "nothing given" && _given.Count == 1 && o.Do == "besiege" && o.Front && o.Of == "chat-" + yes + ".json" && o.File == "chat-" + Number(chat) + ".json" && (double?)o.Raw["pull_back"] == 0.6 && OnCard() == "lord_girion,lord_beorn",
                       "contract: the one I name goes out as the front's own, as old as my yes, with the card's limit, though the card doesn't let it besiege that (" + Given() + ", of " + o?.Of + ", " + o?.Raw?["pull_back"] + ")");
                _log.Clear();
                Told("Yes, besiege it.", Agree(2, 9));
                Clock();
                _check(_given.Count == 1 && _log.Any(l => l.Contains("proposal 2 is done with") && l.Contains("there is no proposal 9")) && (string)Letter()?["kind"] != "watch", "each once; I read what isn't there or is done with (" + Given() + " | " + Log() + ")");
                Lieutenant.OnPlayerSays("What did you do?");
                _check(Words(Letter()).Contains("proposal 2 is done with"), "and my lieutenant is told");
                Its(Number(next), Asks(Defend("lord_beorn")));
                Told("Yes to it all.", Agree());
                Clock();
                _check(_given.Count == 3 && _given[1].Do == "goto" && _given[2].Do == "defend", "without numbers all that wait (" + Given() + ")");
                _log.Clear();
                Told("Yes to it all.", Agree());
                _check(_log.Any(l => l.Contains("nothing it asked for waits for a yes")), "or I read that none does (" + Log() + ")");
            }

            private void NoYes()
            {
                Take();
                JObject chat = HandOver();
                int early = Say("Yes to whatever it asks.");
                Its(Number(chat), Asks(Goto("lord_beorn")));
                _log.Clear();
                Answer(early, Agree(1));
                Clock();
                _check(_given.Count == 0 && _log.Any(l => l.Contains("proposal 1 was shown only after these words were written")), "words written before a proposal was shown are no yes to it (" + Given() + " | " + Log() + ")");
                Lieutenant.OnPlayerSays("Yes to all of it.", true);
                Letter();
                int n = Say("How do we stand?");
                _log.Clear();
                Answer(n, Agree());
                Clock();
                _check(_given.Count == 0 && _log.Any(l => l.Contains("typed here")), "nor are words from a file, though typed ones come after them (" + Given() + " | " + Log() + ")");
                Told("Yes.", Agree(1));
                FrontTalk.Mine("lord_beorn", "you called him to your army");
                Clock();
                _check(_given.Count == 0 && OnCard() == "lord_girion", "one I ordered between my yes and its turn stays mine (" + Given() + ")");
                Load();
                _log.Clear();
                Told("Yes.", Agree(1));
                _check(_log.Any(l => l.Contains("no task runs")), "without a front there is nothing to say yes to (" + Log() + ")");
            }

            /// <summary>My yes by its number, and the same order written out beside it all the same.</summary>
            private void YesBothWays()
            {
                JObject chat = HandOver();
                Its(Number(chat), Asks(Goto("lord_beorn")));
                Told("Yes, do that.", Agree(1) + ", " + Gives(Goto("lord_beorn")));
                Clock();
                JObject after = Report1();
                _check(OnCard() == "lord_girion,lord_beorn" && Lines(after, "orders").Count(l => l.Contains("your ruler said yes to")) == 1 && All1(after, "orders").Contains("in force"), "written both ways it is still one yes (" + OnCard() + " | " + All1(after, "orders") + ")");
            }

            private void YesToGold()
            {
                foreach (bool beside in new[] { false, true })
                {
                    Load();
                    Fresh();
                    JObject chat = HandOver();
                    Receipts();
                    Its(Number(chat), Asks(Gift("ruler", "lord_beorn", 1000)));
                    int n = Told("Yes, pay him.", Agree(1) + (beside ? ", " + Gives(Gift("ruler", "lord_girion", 2000)) : ""));
                    int before = _beorn.Gold;
                    Clock();
                    string its = Receipts(), mine = Lines("lieutenant");
                    _check(before == 500000 && _beorn.Gold == 501000 && (!beside || _girion.Gold == 502000) && !its.Contains("APPLIED") && mine.Split('\n').Count(l => l.Contains("chat-" + n + ".json") && l.Contains("APPLIED")) == (beside ? 2 : 1) && OnCard() == "lord_girion,lord_beorn",
                           "contract: my gold goes my lieutenant's own way, also beside a gift of its own, and never as an order of the task (" + _beorn.Gold + ", " + _girion.Gold + " | " + its + ")");
                    _check(All1(Report1(), "orders").Contains("your ruler's own dealings"), "and the front reads so");
                }
            }

            private void YesToAnotherRealm()
            {
                JObject chat = HandOver();
                Receipts();
                Its(Number(chat), Asks("{\"act\": \"propose_peace\", \"with\": \"mordor\"}"));
                string notes = Notes();
                int n = Told("Yes, offer it.", Agree(1));
                Clock();
                string mine = Lines("lieutenant");
                _check(notes.Contains("proposal 1: ") && mine.Contains("chat-" + n + ".json") && mine.Contains("propose_peace") && !Receipts().Contains("propose_peace") && All1(Report1(), "orders").Contains("your ruler's own dealings"),
                       "contract: so does an act with another realm (" + notes + " | " + mine.Split('\n').LastOrDefault(l => l.Contains("propose_peace")) + ")");
            }

            private void WithoutWhomIOrdered()
            {
                FrontTalk.Mine("lord_girion", "before");
                Told("Take over the orc front.", Shows(Card()));
                FrontTalk.Mine("lord_beorn", "you called him to your army");
                _log.Clear();
                Told("Yes, do that.", Task("begin", new JObject { ["card"] = Card() }));
                JObject chat = Asked();
                _check(OnCard() == "lord_girion" && Lines(chat, "lords").Count == 1, "lieutenant.task-mine-wins: a lord I ordered since the card was shown isn't on it when it begins; one I ordered before is (" + OnCard() + ")");
                _check(_log.Any(l => l.Contains("lord_beorn isn't in the task, for you ordered him away after its card was shown; a word of yours brings him back"))
                       && Notes().Contains("lord_beorn isn't in the task, for your ruler ordered him away after its card was shown; a word of your ruler's brings him back"), "I read so, and how he comes back, and my lieutenant knows it (" + Log() + ")");
                Told("Beorn too.", With("lord_girion", "lord_beorn"));
                _check(OnCard() == "lord_girion,lord_beorn", "my word brings him back (" + OnCard() + ")");
                // by an order in my lieutenant's answer
                Load();
                Told("Take over the orc front.", Shows(Card()));
                Answer(Say("Beorn goes to my castle first."), Gives(Goto("lord_beorn")));
                Clock();
                Told("Yes, do that.", Task("begin"));
                _check(OnCard() == "lord_girion", "nor is one whom my lieutenant ordered for me meanwhile (" + OnCard() + ")");
            }

            private void AChangeWithoutWhomIOrdered()
            {
                HandOver();
                Lieutenant.OnPlayerSays("Dain comes along, and one is enough there.", true);
                Answer(Number(Letter()), Task("change", new JObject { ["card"] = new JObject { ["stay"] = 1, ["lords"] = new JArray(All3.Split(',')) } }));
                bool waits = FrontTalk.Book.Shown?.Lords.Count == 3;
                FrontTalk.Mine("lord_dain", "you called him to your army");
                _log.Clear();
                Told("Yes.", Task("begin"));
                _check(waits && OnCard() == "lord_girion,lord_beorn" && FrontTalk.Book.Running.Stay == 1 && _log.Any(l => l.Contains("lord_dain isn't in the task")), "a changed card that waited holds without the lord I ordered since it was proposed (" + waits + ", " + OnCard() + " | " + Log() + ")");
            }

            private void NobodyLeft()
            {
                Told("Take over the orc front.", Shows(Card()));
                FrontTalk.Mine("lord_girion", "you called him to your army");
                FrontTalk.Mine("lord_beorn", "you called him to your army");
                _log.Clear();
                Told("Yes, do that.", Task("begin"));
                _check(FrontTalk.Book.Running == null && FrontTalk.Book.Shown?.Lords.Count == 2 && _log.Any(l => l.Contains("nobody is left to work on it")), "with nobody left it doesn't begin, and I read why (" + OnCard() + " | " + Log() + ")");
                Told("Both come back to it.", With("lord_girion", "lord_beorn"));
                Told("Yes, do that.", Task("begin"));
                _check(OnCard() == "lord_girion,lord_beorn", "my word puts them on it again, and my yes begins it (" + OnCard() + " | " + Log() + ")");
            }

            private void WaitingCardOverALoad()
            {
                Told("Take over the orc front.", Shows(Card()));
                FrontTalk.Mine("lord_beorn", "you called him to your army");
                SaveAndLoad();
                Told("Yes, do that.", Task("begin"));
                string before = OnCard();
                Load();
                Told("Take over the orc front.", Shows(Card()));
                SaveAndLoad();
                FrontTalk.Mine("lord_beorn", "you called him to your army");
                Told("Yes, do that.", Task("begin"));
                _check(before == "lord_girion" && OnCard() == "lord_girion", "so it is with a save and a load between, whether I ordered him before it or after (" + before + " | " + OnCard() + ")");
            }

            /// <summary>Girion leads an army in the field, with an enemy of this strength within a day of him.</summary>
            private Snapshot Pressed(double hours, float strength)
            {
                Snapshot s = Hour(hours, false);
                PartyRow girion = s.PartyById["p_girion"];
                girion.ArmyLeader = girion.Id;
                girion.ArmyStrength = girion.Strength;
                girion.ArmyMen = girion.Men;
                girion.ArmyParties = 1;
                var orc = new PartyRow { Id = "p_gothmog", Leader = "lord_gothmog", Name = "lord_gothmog", Faction = "mordor", Kind = "lord", Men = 300, Strength = strength, Speed = 4, X = 125, Y = 100, Doing = "Hold", Spottable = true };
                s.Parties.Add(orc);
                s.PartyById[orc.Id] = orc;
                s.WatchedSees[orc.Id] = new Sighting { Party = orc.Id, By = "castle_mine", Distance = 25 };
                return s;
            }

            private void DoubledOverALoad()
            {
                JObject chat = HandOver();
                Its(Number(chat), "\"say\": \"All quiet.\"");
                for (int h = 112001; h <= 112004; h++) Reads(Pressed(h, 300));
                Frame();
                chat = Asked();
                int first = Lines(chat, "news").Count(l => l.Contains("DANGER"));
                Its(Number(chat), "\"say\": \"He holds.\"");
                string kept = FrontTalk.KeepForSave().ToString();
                SaveAndLoad();
                for (int h = 112005; h <= 112009; h++) { Reads(Pressed(h, 330)); Frame(); }
                JObject same = Asked();
                Load();
                FrontTalk.AtLoad(JObject.Parse(kept));
                Asked();
                var told = new List<string>();
                for (int h = 112005; h <= 112009; h++)
                {
                    Reads(Pressed(h, 700));
                    Frame();
                    JObject next = Asked();
                    if (next == null) continue;
                    told.AddRange(Lines(next, "news").Where(l => l.Contains("DANGER")));
                    Its(Number(next), "\"say\": \"He pulls back.\"");
                }
                _check(first == 1 && same == null && told.Count == 1 && told[0].Contains("strength 700"), "lieutenant.task-told-again: a danger told before the save isn't told again after the load; one that has doubled is, once (" + first + ", " + All1(same, "news") + " | " + string.Join(" / ", told) + ")");
            }

            // ---------- what the last reader found (Dec 30) ----------

            private static List<string> Waiting() => FrontTalk.KeepForSave()["orders"].Where(o => (string)o["state"] == "asked").Select(o => (int)o["number"] + " " + (string)o["order"]["do"] + " " + (string)o["lord"]).ToList();

            /// <summary>An order written out is my yes only where it says what the proposal says.</summary>
            private void NotTheSameOrder()
            {
                string days = Defend("lord_beorn").TrimEnd('}') + ", \"days\": 3}", more = days.Replace("3}", "5}"), later = Then(Goto("lord_beorn"), Defend("lord_beorn"));
                string adjust = "{\"lord\": \"lord_beorn\", \"do\": \"adjust\", \"days\": 3}";
                var cases = new[]
                {
                    new { Asked = days, Mine = more, Yes = false, What = "another number" }, new { Asked = days, Mine = days.Replace("3}", "\"3\", \"why\": \"my own words\"}"), Yes = true, What = "the same one, written otherwise" },
                    new { Asked = days, Mine = Defend("lord_beorn"), Yes = false, What = "one number left out" }, new { Asked = Defend("lord_beorn"), Mine = days, Yes = false, What = "one that wasn't asked" },
                    new { Asked = days, Mine = Defend("lord_beorn").TrimEnd('}') + ", \"settings\": {\"days\": 5}}", Yes = false, What = "another number under settings" },
                    new { Asked = later, Mine = Then(Goto("lord_beorn"), Goto("lord_beorn")), Yes = false, What = "another next order" }, new { Asked = later, Mine = later, Yes = true, What = "the same next order" }, new { Asked = later, Mine = Goto("lord_beorn"), Yes = false, What = "no next order" },
                    new { Asked = Defend("lord_beorn").TrimEnd('}') + ", \"lords\": [\"lord_girion\"]}", Mine = Defend("lord_beorn").TrimEnd('}') + ", \"lords\": [\"lord_dain\"]}", Yes = false, What = "other lords" },
                    new { Asked = adjust, Mine = adjust.Replace("3}", "5}"), Yes = false, What = "adjust, which has no place, with another number" }, new { Asked = adjust, Mine = adjust, Yes = true, What = "adjust with the same" },
                    new { Asked = Defend("lord_beorn"), Mine = Defend("lord_beorn"), Yes = true, What = "what my starting values put in" },
                    new { Asked = Defend("lord_beorn", "town_far").Replace("defend", "besiege"), Mine = Defend("lord_beorn", "town_far").Replace("defend", "besiege"), Yes = true, What = "no word of the limit that the card put into it" },
                    new { Asked = Defend("lord_beorn", "town_far").Replace("defend", "besiege"), Mine = Defend("lord_beorn", "town_far").Replace("defend", "besiege").TrimEnd('}') + ", \"pull_back\": 2}", Yes = false, What = "another limit" }
                };
                foreach (var c in cases)
                {
                    Load();
                    JObject chat = HandOver();
                    Its(Number(chat), Asks(c.Asked));
                    JObject mine = JObject.Parse(c.Mine);
                    if (c.What == "what my starting values put in") { mine["days"] = 3; mine["(starts)"] = new JArray("days"); }
                    int n = Say("Do that.");
                    JArray left = FrontTalk.WithoutYes(new JArray(mine), n);
                    bool yes = Waiting().Count == 0 && left.Count == 0;
                    if (left.Count > 0) FrontTalk.MyOrder(AgentChannel.OrderFrom((JObject)left[0], null, -1, "chat-" + n + ".json"), n);
                    _check(yes == c.Yes && OnCard() == (c.Yes ? "lord_girion,lord_beorn" : "lord_girion"), "an order written out with " + c.What + (c.Yes ? " is my yes, and he stays" : " is my own, and he leaves") + " (" + yes + ", " + OnCard() + ")");
                }
            }

            private void WrittenBeforeIt()
            {
                JObject chat = HandOver();
                int n = Say("Beorn goes to my castle.");
                Its(Number(chat), Asks(Goto("lord_beorn")));   // shown only after I wrote that
                Answer(n, Gives(Goto("lord_beorn")));
                Clock();
                _check(OnCard() == "lord_girion", "lieutenant.task-mine-wins: an order I wrote before the front asked for the same is mine, not a yes to it (" + OnCard() + ")");
            }

            private void NotABesiegedOne()
            {
                Settlement castle = Settlement.Find("castle_mine"), town = Settlement.Find("town_far");
                Clan theirs = town.OwnerClan;
                double around = FrontRules.Around;
                string Nearest() => FrontTalk.GameNow().NearestOurs(new double[] { 0, 0 });
                JObject chat = HandOver();
                Put(town.Town, "_ownerClan", _beorn.Clan);
                try
                {
                    string free = Nearest();
                    Put(castle, "SiegeEvent", Bare<TaleWorlds.CampaignSystem.Siege.SiegeEvent>());
                    string other = Nearest();
                    Its(Number(chat), "\"say\": \"The castle is besieged.\"");
                    bool quiet = !Kept("front").Last().Contains("free of a siege");
                    _check(free == "castle_mine" && castle.IsUnderSiege && other == "town_far" && quiet, "lieutenant.task-where: a besieged place isn't the nearest a lord may pull back to while another is free (" + free + ", " + other + ")");
                    Put(town, "SiegeEvent", Bare<TaleWorlds.CampaignSystem.Siege.SiegeEvent>());
                    // nothing but the card's own place is in the area now, so only a retreat leads to the town
                    FrontRules.Around = -1;
                    Take();
                    chat = Report1();
                    string back = Goto("lord_girion").Replace("castle_mine", "town_far"), too = Goto("lord_beorn").Replace("castle_mine", "town_far");
                    Its(Number(chat), Orders1(back, too) + ", \"say\": \"They pull back.\"");
                    Clock();
                    string first = Kept("front").Last();
                    chat = Report1();
                    Its(Number(chat), "\"say\": \"The castle is still besieged.\"");
                    string second = Kept("front").Last();
                    var card = new FrontCard { Hold = { "castle_mine" }, Lords = { "lord_girion" } };
                    string area = string.Join(" / ", FrontReports.Area(Runner.WorldFor(Hour(112001, true)), card, null, 45)), calm = string.Join(" / ", FrontReports.Area(Runner.WorldFor(Hour(112001, false)), card, null, 45));
                    _check(Nearest() == null && _given.Count == 2 && first.Split(new[] { "No castle or town of ours is free of a siege, town_far neither." }, StringSplitOptions.None).Length == 2 && !second.Contains("free of a siege"),
                           "contract: when none is free a lord may go to any of ours, and the report says so, once (" + Given() + " | " + first + " | " + second + ")");
                    _check(Lines(chat, "orders").Count(l => l.Contains("o castle or town of ours is free of a siege")) == 2 && area.Contains("NONE OF YOUR CASTLES AND TOWNS IS FREE") && !calm.Contains("NONE OF YOUR"),
                           "the front reads so beside each such order, and among its places before it gives one (" + All1(chat, "orders") + ")");
                }
                finally { FrontRules.Around = around; Put(town, "SiegeEvent", null); Put(castle, "SiegeEvent", null); Put(town.Town, "_ownerClan", theirs); }
            }

            private void WhatItReplaces()
            {
                const string peace = "{\"act\": \"propose_peace\", \"with\": \"mordor\"}", war = "{\"act\": \"propose_war\", \"with\": \"mordor\"}";
                JObject chat = HandOver();
                Its(Number(chat), Asks(Gift("ruler", "lord_beorn", 1000), peace, Goto("lord_beorn")));
                Its(Number(Report1()), Asks(Gift("ruler", "lord_girion", 1000), war, "{\"lord\": \"lord_beorn\", \"do\": \"wages\", \"cap\": 500}", Goto("lord_girion")));
                int all = Waiting().Count;
                Its(Number(Report1()), Asks(Defend("lord_beorn")));
                string now = string.Join(", ", Waiting());
                _check(all == 7 && Waiting().Count == 7 && !now.Contains("3 goto") && now.Contains("8 defend lord_beorn") && now.Contains("6 wages"), "a newer proposal takes the place only of one that gives the same lord something to do, never of another's gift, a cap on wages or an act (" + all + " | " + now + ")");
            }

            private void ANo()
            {
                Take();
                JObject chat = HandOver();
                int early = Say("No to whatever it asks.");
                Its(Number(chat), Asks(Goto("lord_beorn"), Goto("lord_girion"), Gift("ruler", "lord_beorn", 1000)));
                Answer(early, Task("refuse"));
                int still = Waiting().Count;
                Told("No to the first.", Task("refuse", new JObject { ["proposals"] = new JArray(1) }));
                string left = string.Join(", ", Waiting());
                JObject next = Report1();
                _check(still == 3 && left.StartsWith("2 goto") && Lines(next, "proposals").Count == 2 && All1(next, "orders").Contains("your ruler said no to lord_beorn"), "contract: my no settles a proposal, and the front reads so; words from before it was shown don't (" + still + " | " + left + " | " + All1(next, "orders") + ")");
                Told("Yes to the rest.", Agree());
                Clock();
                _check(_given.Count == 1 && _given[0].Lord == "lord_girion" && Waiting().Count == 0, "a later yes to all that wait doesn't give what I said no to (" + Given() + ")");
                Its(Number(next), Asks(Defend("lord_beorn")));
                Told("No.", Task("refuse"));
                _log.Clear();
                Told("No.", Task("refuse"));
                _check(Waiting().Count == 0 && _log.Any(l => l.Contains("waits for a no")), "without numbers all that wait are settled (" + Log() + ")");
            }

            private void AfterTheFight()
            {
                foreach (bool danger in new[] { false, true })
                {
                    Load();
                    _given.Clear();
                    Take();
                    JObject chat = HandOver();
                    FrontTalk.Clock.Add(News("battle", danger ? "lord_girion is attacked." : "The fight of lord_girion is over.", null, "lord_girion", danger));
                    Its(Number(chat), Orders1(Goto("lord_girion")));
                    Clock();
                    _check(_given.Count == (danger ? 0 : 1), "lieutenant.task-changed-meanwhile: an order for an army that was attacked meanwhile isn't given, one whose fight is over gets it (" + danger + ", " + Given() + ")");
                }
            }

            private void KeptForDanger()
            {
                int all = FrontClock.AnswersAnHour;
                try
                {
                    JObject chat = HandOver();   // one answer of the hour is used
                    FrontClock.AnswersAnHour = FrontClock.KeptForDanger + 1;
                    FrontTalk.Clock.Add(News("place", "castle_mine is lost.", "castle_mine"));
                    Its(Number(chat), Orders1(Defend("lord_girion")));   // held back, so it is to be asked anew
                    Frame();
                    bool quiet = Asked() == null;
                    FrontTalk.Clock.Add(News("siege", "castle_mine is besieged.", "castle_mine", null, true));
                    Frame();
                    _check(quiet && (string)Asked()?["kind"] == "danger", "lieutenant.task-used-up: the answers kept for danger aren't used to ask anew what changed, unless a danger waits (" + quiet + ")");
                }
                finally { FrontClock.AnswersAnHour = all; }
            }

            private void NotTakenAtTheSave()
            {
                JObject chat = HandOver();
                Its(Number(chat), "\"say\": \"All quiet.\"");
                Reads(Hour(112001, false));
                Frame();
                Reads(Hour(112002, true));   // read, and no frame has taken its news yet
                JObject kept = JObject.Parse(FrontTalk.KeepForSave().ToString());
                Load();
                FrontTalk.AtLoad(kept);
                Asked();
                Reads(Hour(112003, true));
                Frame();
                JObject next = Asked();
                _check(Lines(next, "news").Count(l => l.Contains("DANGER") && l.Contains("besieged")) == 1, "lieutenant.news-none-lost: a danger found just before the save, which no frame had taken, is told after the load, once (" + next?["kind"] + ": " + All1(next, "news") + ")");
            }

            private void WithoutNumbers()
            {
                JObject chat = HandOver();
                Its(Number(chat), Asks(Goto("lord_beorn"), Goto("lord_girion")));
                JObject kept = JObject.Parse(FrontTalk.KeepForSave().ToString());
                kept.Remove("proposals");
                foreach (JToken o in kept["orders"]) { ((JObject)o).Remove("number"); ((JObject)o).Remove("shown"); }
                Load();
                FrontTalk.AtLoad(kept);
                Quiet();
                string now = string.Join(", ", Waiting());
                _check(now == "1 goto lord_beorn, 2 goto lord_girion", "proposals of a save from before they had numbers get theirs at the load (" + now + ")");
            }

            // ---------- the seven points after the blind checks (Dec 30) ----------

            /// <summary>The numbers of the messages say that I had read it, and I hadn't: the card came by a late answer to an older message, after my yes.</summary>
            private void ALateCard()
            {
                string file = Path.Combine(_dir, "lieutenant", "warroom-front.md"), text = File.ReadAllText(file);
                File.Delete(file);
                try
                {
                    Told("Take over the orc front.", Shows(Card()));
                    Told("Yes, do that.", Task("begin"));
                    Lieutenant.OnPlayerSays("And?");
                    _check(OnCard() == "no task" && _log.Any(l => l.Contains("warroom-front.md")) && Words(Letter()).Contains("warroom-front.md"), "contract 4: without its instructions no task begins, and my lieutenant is told why (" + OnCard() + " | " + Log() + ")");
                }
                finally { File.WriteAllText(file, text); }
                Load();
                LateCards();
            }

            private void LateCards()
            {
                int older = Say("Take over the orc front.");
                Answer(Say("How is the harvest?"));
                int yes = Say("Yes, do that.");
                Answer(older, Shows(Card()));
                Answer(yes, Task("begin"));
                _check(FrontTalk.Book.Running == null && FrontTalk.Book.Shown != null, "lieutenant.unread-proposal: a yes from before the card came into the window begins nothing (" + OnCard() + ")");
                Told("Yes, do that.", Task("begin"));
                _check(OnCard() == "lord_girion,lord_beorn", "one from after it does (" + OnCard() + ")");
                // the same for a changed card that waits
                older = Say("How would three do?");
                Lieutenant.OnPlayerSays("Dain comes along.", true);
                int file = Number(Letter());
                Answer(older);
                yes = Say("Yes.");
                Answer(file, With(All3.Split(',')));
                Answer(yes, Task("begin"));
                _check(OnCard() == "lord_girion,lord_beorn" && FrontTalk.Book.Shown?.Lords.Count == 3, "nor does such a yes change the running card (" + OnCard() + ")");
                // the same card once more, after I ordered one of its lords away: that is a new showing
                Load();
                _log.Clear();
                Told("Take over the orc front.", Shows(Card()));
                FrontTalk.Mine("lord_beorn", "you called him to your army");
                older = Say("Is Beorn on it?");
                Answer(Say("How is the harvest?"));
                yes = Say("Yes, do that.");
                Answer(older, Shows(Card()));
                Answer(yes, Task("begin"));
                bool waits = FrontTalk.Book.Running == null && FrontTalk.Book.Shown?.Lords.Count == 2 && _log.Any(l => l.Contains("written before its card could be read"));
                Told("Yes, do that.", Task("begin"));
                _check(waits && OnCard() == "lord_girion,lord_beorn", "the same card shown again with a lord I had ordered away is a new one: a yes from before it is refused, and I read why; one from after it takes him along (" + waits + ", " + OnCard() + ")");
            }

            private void OfAnotherGame()
            {
                Take();
                JObject chat = HandOver();
                Receipts();
                string f = Path.Combine(FrontDir, "orders", "done");
                Its(Number(chat), "\"campaign\": \"another\", " + Orders1(Defend("lord_girion")));
                Its(Number(chat), "\"load_id\": \"another\", " + Orders1(Defend("lord_girion")));
                Clock();
                int left = Receipts().Split('\n').Count(l => l.Contains("NOT TAKEN"));
                bool none = _given.Count == 0;
                Its(Number(chat), "\"campaign\": \"" + Campaign1 + "\", \"load_id\": \"" + Bridge.LoadId + "\", " + Orders1(Defend("lord_beorn")));
                Clock();
                _check(none && left == 2 && Given().Contains("lord_beorn"), "contract: an answer of another campaign or another load is set aside, and the one of this game is still taken (" + left + ", " + Given() + ")");
            }

            private void GoldIsNoOrder()
            {
                HandOver();
                foreach (string o in new[] { Gift("ruler", "lord_beorn", 1000), "{\"lord\": \"lord_beorn\", \"do\": \"wages\", \"cap\": 500}", "{\"lord\": \"ruler\", \"do\": \"grain\", \"target\": \"lord_beorn\", \"amount\": 20}" })
                    FrontTalk.MyOrder(AgentChannel.OrderFrom(JObject.Parse(o), null, -1, "chat-900.json"), 900);
                bool stays = OnCard() == "lord_girion,lord_beorn";
                FrontTalk.MyOrder(AgentChannel.OrderFrom(JObject.Parse(Then("{\"lord\": \"lord_beorn\", \"do\": \"wages\", \"cap\": 500}", Goto("lord_beorn"))), null, -1, "chat-901.json"), 901);
                _check(stays && OnCard() == "lord_girion", "contract: gold, grain and a cap on his wages are no order to a lord; what comes after one is (" + stays + ", " + OnCard() + ")");
            }

            private void OlderAndNewer()
            {
                Take();
                JObject first = HandOver(), second = Report1();
                Its(Number(first), Orders1(Defend("lord_girion")));
                Clock();
                bool older = Given().Contains("lord_girion defend");
                Its(Number(second), Orders1(Goto("lord_girion")));
                Clock();
                _check(older && _given.Count == 2 && _given[1].Do == "goto", "contract: an answer to the older message is taken while the newer one is out, and the newer one's after it (" + Given() + ")");
                first = Report1();
                second = Report1();
                _given.Clear();
                Receipts();
                Its(Number(second), Orders1(Defend("lord_girion")));
                Its(Number(first), Orders1(Goto("lord_girion")) + ", \"say\": \"Late.\"");
                Clock();
                _check(_given.Count == 1 && _given[0].Do == "defend" && Receipts().Contains("NOT TAKEN") && !_log.Any(l => l.Contains("Late.")), "once the newer one is answered, an answer to the older one is left (" + Given() + ")");
            }

            /// <summary>Asked twice and given up, and then an answer comes all the same; and one to the older of two messages.</summary>
            private void ToldNoMore()
            {
                JObject first = HandOver();
                Its(Number(first), "\"say\": \"All quiet.\"");
                FrontTalk.Clock.Add(News("siege", "castle_mine is besieged.", "castle_mine", null, true));
                Frame();
                Asked();
                _real = _real.AddSeconds(190);
                Frame();
                JObject again = Asked();
                _real = _real.AddSeconds(190);
                Frame();   // given up
                Its(Number(again), "\"say\": \"I see to it.\"");
                JObject next = Report1();
                bool late = !All1(next, "news").Contains("besieged");
                FrontTalk.Clock.Add(News("host", "An army gathers at the ford.", "castle_mine"));
                JObject newer = Report1();
                FrontTalk.Clock.Add(News("host", "Another gathers at the bridge.", "castle_mine"));
                Its(Number(newer), "\"say\": null");
                JObject last = Report1();
                _check((string)again?["kind"] == "again" && late && All1(newer, "news").Contains("the ford") && !All1(last, "news").Contains("the ford") && All1(last, "news").Contains("the bridge"),
                       "lieutenant.news-none-lost: what a late answer has answered is told no more, and what came later is (" + All1(next, "news") + " | " + All1(last, "news") + ")");
            }

            private void NoWordsOfMine()
            {
                Take();
                JObject chat = HandOver();
                Its(Number(chat), Asks(Goto("lord_beorn")));
                foreach (string what in new[] { Agree(1), Task("refuse"), Task("take_back"), Task("begin", new JObject { ["card"] = Card("lord_dain") }) })
                {
                    Answer(Say("Send gold."), Gives(Gift("ruler", "lord_nobody", 1000)));
                    Clock();
                    JObject woken = Letter();
                    Answer(Number(woken), what);
                    Clock();
                    _check((string)woken?["kind"] == "watch" && OnCard() == "lord_girion,lord_beorn" && FrontTalk.Book.Shown == null && Waiting().Count == 1 && _given.Count == 0, "contract: in an answer that no words of mine asked for this does nothing: " + what + " (" + OnCard() + ", " + Waiting().Count + ")");
                }
                Answer(Say("Send gold."), Gives(Gift("ruler", "lord_nobody", 1000)));
                Clock();
                Answer(Number(Letter()), With(All3.Split(',')));
                bool waits = OnCard() == "lord_girion,lord_beorn" && FrontTalk.Book.Shown?.Lords.Count == 3;
                Told("Yes.", Task("begin"));
                _check(waits && OnCard() == All3, "lieutenant.task-changed: a change of its own idea is shown there, and holds only with my yes (" + waits + ", " + OnCard() + ")");
            }

            private void DueByItself()
            {
                double quiet = FrontClock.QuietHours;
                try
                {
                    FrontClock.QuietHours = 1000;
                    JObject chat = HandOver();
                    Its(Number(chat), "\"say\": \"All quiet.\"");
                    Hours(112071);
                    Frame();
                    bool early = Asked() == null;
                    Hours(112072);
                    Frame();
                    JObject due = Asked();
                    _check(early && (string)due?["kind"] == "quiet" && (bool)due["report_due"], "contract: when the days of the card are over it is asked for its report at that hour (" + early + ", " + due?["kind"] + ")");
                    _real = _real.AddSeconds(190);
                    Frame();
                    Asked();
                    _real = _real.AddSeconds(190);
                    Frame();
                    for (int i = 0; i < 3; i++) { _real = _real.AddSeconds(190); Hours(112073 + i); Frame(); }
                    _check(Asked() == null, "once: with no answer it waits for its next look");
                }
                finally { FrontClock.QuietHours = quiet; }
            }

            private void OnceMore()
            {
                HandOver();
                Told("I take it back.", Task("take_back"));
                string over = Notes();
                Lieutenant.OnPlayerSays("And now?");
                JObject then = Letter();
                _check(over.Contains("is over: you took it back") && then != null && (then["front"] == null || then["front"].Type == JTokenType.Null), "contract: once it has ended my lieutenant reads so with my next words, and then no more (" + over + " | " + then?["front"] + ")");
            }

            private void WhileItStandsStill()
            {
                JObject chat = HandOver();
                Its(Number(chat), "\"say\": \"All quiet.\"");
                FrontTalk.Clock.Add(News("siege", "castle_mine is besieged.", "castle_mine", null, true));
                Frame();
                Asked();
                SaveAndLoad();
                Frame();
                bool still = Asked() == null;
                _real = _real.AddSeconds(190);
                Frame();
                JObject next = Asked();
                _check(still && (string)next?["kind"] == "again" && All1(next, "news").Contains("besieged"), "lieutenant.task-with-the-save: what was awaited at the save is asked anew after three minutes, though no hour has run (" + still + ", " + next?["kind"] + ": " + All1(next, "news") + ")");
            }

            private void FirstLine()
            {
                JObject chat = HandOver();
                _log.Clear();
                Its(Number(chat), "\"say\": \"The gate stands.\\nGirion lost forty men.\", \"detail\": \"Dale is safe.\"");
                _check(_log.Count == 1 && _log[0] == "Orc front: The gate stands." && InWindow().Any(l => l.Contains("Girion lost forty men.") && l.Contains("Dale is safe.")), "lieutenant.task-report-where: only the first line of what it says stands in the message log (" + Log() + ")");
            }

            private void WithHim()
            {
                HandOver();
                FrontTalk.MyOrder(AgentChannel.OrderFrom(JObject.Parse("{\"lord\": \"lord_dain\", \"do\": \"besiege\", \"at\": \"town_far\", \"lords\": [\"lord_beorn\"]}"), null, -1, "chat-900.json"), 900);
                _check(OnCard() == "lord_girion", "lieutenant.task-mine-wins: a lord I order along with another leaves it too (" + OnCard() + ")");
            }

            // ---------- an army goes with its leader, and a changed card reaches the orders under way (Dec 30) ----------

            /// <summary>These march in the army he leads.</summary>
            private static void Army(Hero leader, params Hero[] with)
            {
                Army army = leader.PartyBelongedTo.Army;
                Put(army, "_parties", new MBList<MobileParty>(new[] { leader }.Concat(with).Select(h => h.PartyBelongedTo)));
                foreach (Hero h in with) Put(h.PartyBelongedTo, "_army", army);
            }

            private JObject Three()
            {
                Told("Take over the orc front.", Shows(Card(All3.Split(','))));
                Told("Yes, do that.", Task("begin"));
                return Asked();
            }

            private void HisArmyWithHim()
            {
                Take();
                Its(Number(Three()), "\"say\": \"All quiet.\"");
                Army(_girion, _dain);
                _log.Clear();
                FrontTalk.MyOrder(AgentChannel.OrderFrom(JObject.Parse(Goto("lord_girion")), null, -1, "chat-900.json"), 900);
                string line = _log.FirstOrDefault(l => l.Contains("left the task")) ?? "";
                _check(OnCard() == "lord_beorn" && _log.Count(l => l.Contains("left the task")) == 1 && line.Contains("lord_girion and lord_dain have left") && line.Contains("lord_dain marches in his army"), "lieutenant.task-mine-wins: whom I order takes along who marches in his army, told in one line (" + OnCard() + " | " + Log() + ")");
                Hours(112007);
                Frame();
                JObject next = Asked();
                _check(All1(next, "news").Contains("lord_dain") && All1(next, "news").Contains("They are on your card no more"), "and the front reads it (" + All1(next, "news") + ")");
                // over a save, and one of the card who has joined such an army since: nobody takes him out of it
                SaveAndLoad();
                Army(_girion, _dain, _beorn);
                Take();
                Told("I take it back.", Task("take_back"));
                Clock();
                _check(_given.Count == 0, "lieutenant.task-lords-after: at its end nobody is sent home out of the army of a lord who is mine, over a save too (" + Given() + ")");
                Alone(_girion); Alone(_dain); Alone(_beorn);
                // in the panel, and he who leads isn't on the card at all
                Load();
                Panel(() =>
                {
                    Told("Take over the orc front.", Shows(Card("lord_beorn", "lord_dain")));
                    Told("Yes, do that.", Task("begin"));
                    Army(_girion, _dain);
                    Frame();
                    ByHand(_girion);
                    Frame();
                    _check(OnCard() == "lord_beorn", "so it is with an order in the panel to a leader who stands on no card (" + OnCard() + ")");
                }, "lord_girion");
            }

            private void TheWaitingCardToo()
            {
                Told("Take over the orc front.", Shows(Card(All3.Split(','))));
                Army(_girion, _dain);
                FrontTalk.Mine("lord_girion", "a check");
                SaveAndLoad();
                Told("Yes, do that.", Task("begin"));
                _check(OnCard() == "lord_beorn", "a card that only waits begins without him and his army, over a save too (" + OnCard() + ")");
            }

            private static JObject Elsewhere(string lords = null)
            {
                var card = new JObject { ["hold"] = new JArray(), ["places"] = new JArray("town_far") };
                if (lords != null) card["lords"] = new JArray(lords.Split(','));
                return card;
            }

            private void TheCardReachesOrders()
            {
                double around = FrontRules.Around;
                try
                {
                    JObject chat = Three();
                    Reads(Hour(112000, false));
                    Its(Number(chat), Orders1(Defend("lord_girion")) + ", " + Asks(Defend("lord_dain")));
                    Told("Yes to that.", Agree(1));
                    Clock();
                    Reads(Hour(112001, false));
                    Its(Number(Report1()), Orders1(Defend("lord_beorn")));   // this one waits for the clock
                    int ran = Orders.HeldBy(_girion.PartyBelongedTo)?.ToolId ?? 0, agreed = Orders.HeldBy(_dain.PartyBelongedTo)?.ToolId ?? 0;
                    _log.Clear();
                    FrontRules.Around = -1;   // nothing but the card's own places is in its area
                    Told("The front lies at the town now.", Task("change", new JObject { ["card"] = Elsewhere() }));
                    string line = _log.FirstOrDefault(l => l.Contains("by its changed card")) ?? "";
                    JObject next = Asked();
                    Clock();
                    Reads(Hour(112002, false));
                    Clock();
                    string now = Orders.HeldBy(_girion.PartyBelongedTo)?.ToolText;
                    _check(ran > 0 && line.Contains("lord_girion: defend castle_mine") && line.Contains("lord_beorn: defend castle_mine") && line.Contains("hadn't begun") && line.Contains("outside") && !line.Contains("lord_dain"), "lieutenant.task-changed: orders that run or wait and don't fit the changed card end, and I read which and why; one I agreed to goes on (" + Log() + ")");
                    _check(All1(next, "news").Contains("by its changed card") || All1(next, "news").Contains("By its changed card"), "the front reads it (" + All1(next, "news") + ")");
                    _check(Orders.HeldBy(_girion.PartyBelongedTo)?.ToolId != ran && Orders.HeldBy(_dain.PartyBelongedTo)?.ToolId == agreed && agreed > 0 && Orders.HeldBy(_beorn.PartyBelongedTo) == null, "in the game too: the first goes on guard by himself, the second never began (" + ran + " | " + now + ")");
                }
                finally { FrontRules.Around = around; }
            }

            private void OffByAChange()
            {
                foreach (string how in new[] { null, "keep", "free" })
                {
                    Load();
                    _given.Clear();
                    Take();
                    JObject chat = Three();
                    Its(Number(chat), Orders1(Goto("lord_beorn")));
                    Clock();
                    _given.Clear();
                    _log.Clear();
                    JObject change = new JObject { ["card"] = new JObject { ["lords"] = new JArray("lord_girion", "lord_dain") } };
                    if (how != null) change["lords"] = how;
                    Told("Beorn is needed no more.", Task("change", change));
                    string line = _log.FirstOrDefault(l => l.Contains("off its card")) ?? "";
                    SaveAndLoad();
                    Take();
                    Frame();
                    Clock();
                    string want = how == "keep" ? "nothing given" : how == "free" ? "front-over lord_beorn free " : "front-over lord_beorn defend castle_mine";
                    _check(Given() == want && line.Contains("lord_beorn is off its card") && line.Contains(how == "keep" ? "keeps the order" : how == "free" ? "goes free" : "castle or town of ours"), "lieutenant.task-changed: whom a change takes off the card " + (how ?? "guards, when I say nothing else") + ", and I read so; over a save too (" + Given() + " | " + line + ")");
                }
            }

            private void TheNextOne()
            {
                double around = FrontRules.Around;
                try
                {
                    Take();
                    JObject chat = Three();
                    Its(Number(chat), Orders1(Then(Goto("lord_girion"), Defend("lord_girion"))) + ", " + Asks(Then(Goto("lord_dain"), Defend("lord_dain"))));
                    Told("Yes to that.", Agree(1));
                    Clock();
                    SaveAndLoad();
                    JObject next = JObject.Parse("{\"do\": \"defend\", \"at\": \"castle_mine\"}");
                    bool before = FrontTalk.NextFits("lord_girion", (JObject)next.DeepClone(), out string why);
                    FrontRules.Around = -1;
                    Told("The front lies at the town now.", Task("change", new JObject { ["card"] = Elsewhere() }));
                    bool fits = FrontTalk.NextFits("lord_girion", (JObject)next.DeepClone(), out why), agreed = FrontTalk.NextFits("lord_dain", (JObject)next.DeepClone(), out string _), other = FrontTalk.NextFits("lord_beorn", (JObject)next.DeepClone(), out string _), nobodys = FrontTalk.NextFits("lord_gothmog", (JObject)next.DeepClone(), out string _);
                    _check(before && !fits && (why ?? "").Contains("outside") && agreed && !other && nobodys, "contract: a next order begins only when the card allows it at that hour, whatever its lord is on, but for one I agreed to; one who isn't on the card isn't asked (" + before + ", " + fits + ": " + why + ", " + agreed + ", " + other + ", " + nobodys + ")");
                    // at the game's own door
                    string refused = null;
                    Its(Number(Asked()), "\"say\": null");
                    FrontRules.Around = around;
                    Told("Back to the castle.", Task("change", new JObject { ["card"] = new JObject { ["hold"] = new JArray("castle_mine"), ["places"] = new JArray() } }));
                    Its(Number(Asked()), Orders1(Defend("lord_girion")));
                    Clock();
                    FrontRules.Around = -1;
                    Told("The front lies at the town now.", Task("change", new JObject { ["card"] = Elsewhere() }));
                    typeof(Orders).GetMethod("StartNext", All).Invoke(null, new object[] { _girion, Bridge.SeatOf("player_k"), "agent", -1, (JObject)next.DeepClone(), null, (Action<string>)(x => refused = x) });
                    Quiet();
                    _check((refused ?? "").Contains("the card of its task doesn't allow it"), "there it is refused like any other next order (" + refused + ")");
                }
                finally { FrontRules.Around = around; }
            }

            private void MineAfterMyYes()
            {
                Take();
                JObject chat = HandOver();
                Its(Number(chat), Asks(Goto("lord_dain")));   // he stands on no card
                Told("Yes to that.", Agree(1));
                FrontTalk.Mine("lord_dain", "you called him to your army");
                Clock();
                _check(_given.Count == 0 && All1(Report1(), "orders").Contains("has ordered lord_dain since that yes"), "lieutenant.task-never-over-mine: my order beats my older yes, also for a lord on no card (" + Given() + ")");
            }

            private void InTheFrameOfASave()
            {
                Panel(() =>
                {
                    HandOver();
                    Frame();
                    ByHand(_beorn);
                    SaveAndLoad();   // no frame between
                    Frame();
                    _check(OnCard() == "lord_girion", "lieutenant.task-with-the-save: an order in the panel in the very frame of a save counts after the load (" + OnCard() + ")");
                    Load();
                    PacLink.Reset(null);
                    PartyAIControls.SubModule.PartySettingsManager = new PartyAIControls.CampaignBehaviors.PartyAIClanPartySettingsManager();
                    Told("Take over the orc front.", Shows(Card()));
                    ByHand(_beorn);
                    SaveAndLoad();
                    Told("Yes, do that.", Task("begin"));
                    _check(OnCard() == "lord_girion", "also for a card that only waits (" + OnCard() + ")");
                }, "lord_beorn");
            }

            /// <summary>Of a chain of orders the changed card keeps those before the first that doesn't fit; the rest is gone, also when the change is taken back, and over a save.</summary>
            private void CutOffForGood()
            {
                double around = FrontRules.Around;
                try
                {
                    JObject chat = Three();
                    Reads(Hour(112000, false));
                    string third = Then(Goto("lord_girion"), Then(Defend("lord_girion"), Goto("lord_girion")));
                    Its(Number(chat), Orders1(third));
                    Clock();
                    ToolInstance t = Agents.Serving("player_k").Tools.TryGetValue(Orders.HeldBy(_girion.PartyBelongedTo)?.ToolId ?? 0, out ToolInstance x) ? x : null;
                    bool whole = t?.Order.Then?["then"] != null && Orders.HeldBy(_girion.PartyBelongedTo).HasNext;
                    _log.Clear();
                    FrontRules.Around = -1;   // a retreat is still allowed, a guard isn't
                    Told("The front lies at the town now.", Task("change", new JObject { ["card"] = Elsewhere() }));
                    Quiet();
                    string line = _log.FirstOrDefault(l => l.Contains("doesn't come any more")) ?? "";
                    Orders.HandOrder held = Orders.HeldBy(_girion.PartyBelongedTo);
                    bool cut = t?.Order.Then == null && !held.HasNext && !held.ToolText.Contains("then");
                    FrontRules.Around = around;
                    Told("Back to the castle.", Task("change", new JObject { ["card"] = new JObject { ["hold"] = new JArray("castle_mine"), ["places"] = new JArray() } }));
                    Quiet();
                    string kept = FrontTalk.KeepForSave()["on_now"]?["lord_girion"]?["order"]?.ToString(Newtonsoft.Json.Formatting.None) ?? "";
                    _check(whole && cut && t.Order.Then == null && line.Contains("lord_girion: defend castle_mine") && kept.Contains("goto") && !kept.Contains("then"), "lieutenant.task-changed: a next order that doesn't fit the changed card is cut off for good, with what was to follow it, and I read which (" + whole + ", " + cut + " | " + line + " | " + kept + ")");
                    // those before it stay
                    Load();
                    chat = Three();
                    Reads(Hour(112000, false));
                    Its(Number(chat), Orders1(Then(Goto("lord_girion"), Then(Goto("lord_girion"), Defend("lord_girion")))));
                    Clock();
                    t = Agents.Serving("player_k").Tools.TryGetValue(Orders.HeldBy(_girion.PartyBelongedTo)?.ToolId ?? 0, out x) ? x : null;
                    FrontRules.Around = -1;
                    Told("The front lies at the town now.", Task("change", new JObject { ["card"] = Elsewhere() }));
                    Quiet();
                    _check((string)t?.Order.Then?["do"] == "goto" && t.Order.Then["then"] == null && Orders.HeldBy(_girion.PartyBelongedTo).HasNext, "one before it that fits stays (" + t?.Order.Then?.ToString(Newtonsoft.Json.Formatting.None) + ")");
                }
                finally { FrontRules.Around = around; }
            }

            private void OnTheirWayToHim()
            {
                Take();
                Three();
                // Dain has been called and is still on his way; Beorn has an order to join
                Army(_girion, _dain);
                var active = (List<Orders.HandOrder>)Field(typeof(Orders), "Active").GetValue(null);
                active.Add(new Orders.HandOrder { Id = 9001, Party = _beorn.PartyBelongedTo, Lord = _beorn, Tool = "join", Verb = "join", Target = _dain.PartyBelongedTo, Source = "agent" });
                _log.Clear();
                FrontTalk.Mine("lord_girion", "you ordered him yourself");
                _check(FrontTalk.Book.Running == null && _log.Any(l => l.Contains("lord_dain") && l.Contains("lord_beorn") && l.Contains("left the task")), "lieutenant.task-mine-wins: those on their way to his army, and one with an order to join it, go with him (" + OnCard() + " | " + Log() + ")");
                Clock();
                _check(_given.Count == 0, "and nobody is sent home out of it (" + Given() + ")");
            }

            private static string Beside(string order, string lord) => order.Substring(0, order.Length - 1) + ", \"lords\": [\"" + lord + "\"]}";

            /// <summary>My yes, and then an order of mine through my lieutenant, while both wait for the clock.</summary>
            private void MineWhileItWaits()
            {
                Take();
                JObject chat = Three();
                Its(Number(chat), Asks(Goto("lord_girion"), Beside(Goto("lord_dain"), "lord_beorn")));
                Told("Yes to both.", Agree(1, 2));
                Told("But Girion and Beorn guard my castle.", Gives(Defend("lord_girion"), Defend("lord_beorn")));
                string yet = OnCard();
                Clock();
                string became = All1(Report1(), "orders");
                _check(yet == All3 && OnCard() == "lord_dain" && _given.Count == 0 && became.Contains("has ordered lord_girion since that yes") && became.Contains("has ordered lord_beorn since that yes"), "lieutenant.task-never-over-mine: an order of mine that still waits for the clock beats my older yes, for its lord and for one it names beside him; nobody is off the card before it is given (" + yet + ", " + OnCard() + ", " + Given() + " | " + became + ")");
                // the other way round, and an order of mine that the game refuses
                Load();
                Take();
                chat = Three();
                Its(Number(chat), Asks(Goto("lord_girion"), Goto("lord_dain")));
                Told("Girion guards the town.", Gives(Defend("lord_girion", "town_far")));
                Told("Yes to both.", Agree(1, 2));
                Clock();
                _check(OnCard() == All3 && Given().Contains("lord_girion goto") && Given().Contains("lord_dain goto"), "a yes after it is the later word, and one that the game refuses takes nobody off (" + OnCard() + ", " + Given() + ")");
            }

            /// <summary>An order of mine and the end of the task, or a change that takes its lord off the card, in one answer.</summary>
            private void MineAndTakenBack()
            {
                foreach (string how in new[] { "back", "changed", "refused" })
                {
                    Load();
                    foreach (Hero h in new[] { _girion, _beorn, _dain }) Alone(h);
                    Orders.Reset();
                    Take();
                    _given.Clear();
                    Three();
                    Army(_girion, _dain);
                    _log.Clear();
                    Told("Girion does what I say now.", Gives(Defend("lord_girion", how == "refused" ? "town_far" : "castle_mine")) + ", " + (how == "changed" ? With("lord_beorn") : Task("take_back")));
                    Frame();
                    Clock();
                    Frame();
                    Clock();
                    string sent = string.Join(",", _given.Select(o => o.Lord).OrderBy(x => x, StringComparer.Ordinal)), line = _log.FirstOrDefault(l => l.Contains("off its card") || l.Contains("is over:")) ?? "";
                    _check(how == "back" ? sent == "lord_beorn" && !line.Contains("lord_girion") : how == "changed" ? sent == "" && OnCard() == "lord_beorn" && line.Contains("lord_girion and lord_dain are off its card and go by your own order") : sent == "lord_beorn,lord_dain,lord_girion",
                           how == "refused" ? "lieutenant.task-lords-after: when the game refuses that order he goes home like the others (" + Given() + ")"
                                            : "lieutenant.task-mine-wins: whom I order in the very answer that " + (how == "back" ? "takes the front back" : "takes him off the card") + " isn't sent home, nor who marches with him (" + Given() + " | " + line + ")");
                }
                foreach (Hero h in new[] { _girion, _beorn, _dain }) Alone(h);
            }

            /// <summary>Of a chain of orders only the last has a number that the card's new limit reaches.</summary>
            private void WhatComesAfterItToo()
            {
                JObject chat = Three();
                Reads(Hour(112000, false));
                Its(Number(chat), Orders1(Then(Goto("lord_girion"), Then(Goto("lord_girion"), Defend("lord_girion")))) + ", " + Asks(Then(Goto("lord_dain"), Defend("lord_dain"))));
                Told("Yes to that.", Agree(1));
                Clock();
                ToolInstance Of(Hero h) => Agents.Serving("player_k").Tools.TryGetValue(Orders.HeldBy(h.PartyBelongedTo)?.ToolId ?? 0, out ToolInstance x) ? x : null;
                double Now1(JObject o) => FrontCard.Number(o?["strike_below"] ?? o?["settings"]?["strike_below"]) ?? double.NaN;
                ToolInstance his = Of(_girion), dains = Of(_dain);
                double first = Now1(his?.Order.Then?["then"] as JObject), agreed = Now1(dains?.Order.Then);
                _log.Clear();
                Told("Pull back sooner.", Task("change", new JObject { ["card"] = new JObject { ["pull_back"] = 0.4 } }));
                Quiet();
                string line = _log.FirstOrDefault(l => l.Contains("the card's limit of 0.4")) ?? "";
                double now = Now1(his?.Order.Then?["then"] as JObject);
                Told("No, hold out longer.", Task("change", new JObject { ["card"] = new JObject { ["pull_back"] = 0.9 } }));
                Quiet();
                double after = Now1(his?.Order.Then?["then"] as JObject), kept = Now1(FrontTalk.KeepForSave()["on_now"]?["lord_girion"]?["order"]?["then"]?["then"] as JObject);
                _check(his != null && !(first <= 0.4) && now == 0.4 && after == 0.4 && kept == 0.4 && line.Contains("goes on, and what comes after it, lord_girion: defend castle_mine") && line.Contains("carries the card's limit of 0.4 now"),
                       "lieutenant.task-limit-in-orders: a stricter limit is written into what comes after his order at the change, two steps on too, and kept for a save; a looser one isn't (" + first + ", " + now + ", " + after + ", " + kept + " | " + line + ")");
                _check(dains?.Order.Then != null && (Now1(dains.Order.Then).Equals(agreed)) && !line.Contains("lord_dain"), "what I agreed to stays out of it (" + agreed + ", " + Now1(dains?.Order.Then) + ")");
            }

            /// <summary>Each order that carries the limit has an option of its own for it; its rules read that from the run itself, every hour (Runner.Scope).</summary>
            private void TheLimitOfEach()
            {
                var on = (Dictionary<string, FrontOrder>)Field(typeof(FrontTalk), "OnNow").GetValue(null);
                foreach ((string verb, string at, string option, string more) in new[] { ("raid", "town_far", "avoid_ratio", ""), ("relieve", "castle_mine", "pull_back", ""), ("gather", "castle_mine", "pull_back", ", \"lords\": [\"lord_dain\"]"), ("besiege", "town_far", "pull_back", "") })
                {
                    Load();
                    Orders.Reset();
                    JObject card = Card(All3.Split(','));
                    card["take"] = new JArray("town_far");
                    card["pull_back"] = 0.75;
                    Told("Take over the orc front.", Shows(card));
                    Told("Yes, do that.", Task("begin"));
                    JObject chat = Asked();
                    Reads(Hour(112000, false));
                    Its(Number(chat), Orders1(Defend("lord_girion")));
                    Clock();
                    Orders.HandOrder held = Orders.HeldBy(_girion.PartyBelongedTo);
                    if (held == null || !Agents.Serving("player_k").Tools.TryGetValue(held.ToolId, out ToolInstance made)) { _check(false, verb + " could not be tried: he holds no order"); continue; }
                    // as in AStricterLimit: the guard he got becomes the game's own order of that kind
                    made.Def = Library.Get(verb);
                    made.Settings[option] = 0.75;
                    held.Tool = verb;
                    held.Stops = null;
                    on["lord_girion"].Order = JObject.Parse("{\"lord\": \"lord_girion\", \"do\": \"" + verb + "\", \"at\": \"" + at + "\", \"" + option + "\": 0.75" + more + "}");
                    _log.Clear();
                    Told("Pull back sooner.", Task("change", new JObject { ["card"] = new JObject { ["pull_back"] = 0.4 } }));
                    Quiet();
                    _check(made.Settings.TryGetValue(option, out double now) && now == 0.4, "lieutenant.task-limit-in-orders: the stricter limit reaches " + verb + " under way, as its " + option + " (" + now + " | " + Log() + ")");
                }
            }

            private void MyArmy()
            {
                HandOver();
                FrontTalk.MyOrder(AgentChannel.OrderFrom(JObject.Parse("{\"do\": \"my_army\", \"at\": \"castle_mine\", \"lords\": [\"lord_beorn\"]}"), null, -1, "chat-900.json"), 900);
                bool talk = OnCard() == "lord_girion";
                Load();
                HandOver();
                Frame();
                Calls(_beorn, _me);
                SaveAndLoad();   // no frame between
                _check(talk && OnCard() == "lord_girion", "lieutenant.task-mine-wins: an army I raise takes its lords off the task, and so does a call in the very frame of a save (" + talk + ", " + OnCard() + ")");
            }

            private void AStricterLimit()
            {
                JObject card = Card(All3.Split(','));
                card["take"] = new JArray("town_far");
                card["pull_back"] = 0.75;
                Told("Take over the orc front.", Shows(card));
                Told("Yes, do that.", Task("begin"));
                JObject chat = Asked();
                Reads(Hour(112000, false));
                Its(Number(chat), Orders1(Defend("lord_girion")));
                Clock();
                // no wars stand here, so the door lets nothing against an enemy's town through: the order is the game's own harass from here on, with the limit its card gave it
                Orders.HandOrder held = Orders.HeldBy(_girion.PartyBelongedTo);
                int run = held?.ToolId ?? 0;
                var on = (Dictionary<string, FrontOrder>)Field(typeof(FrontTalk), "OnNow").GetValue(null);
                if (run > 0 && Agents.Serving("player_k").Tools.TryGetValue(run, out ToolInstance made))
                {
                    made.Def = Library.Get("harass");
                    made.Settings["withdraw_at"] = 0.75;
                    held.Tool = "harass";
                    held.Stops = null;
                    on["lord_girion"].Order = JObject.Parse("{\"lord\": \"lord_girion\", \"do\": \"harass\", \"at\": \"town_far\", \"settings\": {\"withdraw_at\": 0.75}}");
                }
                double Limit() { Quiet(); return Agents.Serving("player_k").Tools.TryGetValue(run, out ToolInstance t) && t.Settings.TryGetValue("withdraw_at", out double v) ? v : double.NaN; }
                string said = Receipts();
                double first = Limit();
                _log.Clear();
                Told("Pull back sooner.", Task("change", new JObject { ["card"] = new JObject { ["pull_back"] = 0.5 } }));
                double stricter = Limit();
                bool line = _log.Any(l => l.Contains("lord_girion: harass town_far") && l.Contains("carries the card's limit of 0.5 now"));
                _log.Clear();
                Told("No, hold out longer.", Task("change", new JObject { ["card"] = new JObject { ["pull_back"] = 0.9 } }));
                double after = Limit();
                SaveAndLoad();   // the run is the game's to keep; what I know of it keeps the number
                double Known() => FrontCard.Number(on.TryGetValue("lord_girion", out FrontOrder x) ? (x.Order["settings"]?["withdraw_at"] ?? x.Order["withdraw_at"]) : null) ?? double.NaN;
                double kept = Known();
                _check(run > 0 && first == 0.75 && stricter == 0.5 && after == 0.5 && kept == 0.5 && line && !_log.Any(l => l.Contains("carries the card's limit")), "lieutenant.task-limit-in-orders: a stricter limit on the changed card reaches an order under way, a looser one doesn't (" + run + ", " + first + ", " + stricter + ", " + after + ", " + kept + ", " + line + " | " + said.Split('\n').Last() + ")");
                // the front makes it stricter still by itself: a card less strict than that loosens nothing
                typeof(FrontTalk).GetMethod("IsOnNow", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Invoke(null, new object[] { new FrontOrder { Lord = "lord_girion", Order = JObject.Parse("{\"lord\": \"lord_girion\", \"do\": \"adjust\", \"withdraw_at\": 0.3}") } });
                double own = Known();
                _log.Clear();
                Told("Pull back a little sooner.", Task("change", new JObject { ["card"] = new JObject { ["pull_back"] = 0.4 } }));
                _check(own == 0.3 && Known() == 0.3, "lieutenant.task-limit-in-orders: a number the front made stricter by itself isn't loosened by the card's (" + own + ", " + Known() + ")");
            }

            private void AllSinceTheLast()
            {
                double quiet = FrontClock.QuietHours;
                try
                {
                    JObject chat = HandOver();
                    Its(Number(chat), "\"say\": \"All quiet.\"");
                    Hours(112010);
                    FrontTalk.Clock.Add(News("food", "Dain's food runs low.", null, "lord_dain"));
                    FrontTalk.Clock.Add(News("host", "An army gathers at the ford.", "castle_mine"));
                    Frame();
                    Its(Number(Asked()), "\"say\": \"An army gathers.\"");   // a report of its own covers both
                    Hours(112020);
                    FrontTalk.Clock.Add(News("food", "Beorn's food runs low.", null, "lord_beorn"));
                    Frame();
                    Its(Number(Asked()), "\"say\": null");
                    SaveAndLoad();
                    Reads(Hour(112020, false));
                    FrontClock.QuietHours = 1000;
                    Hours(112030);
                    FrontTalk.Clock.Add(News("order", "Girion's order is over."));
                    Frame();
                    JObject between = Asked();
                    if (between != null) Its(Number(between), "\"say\": null");
                    Hours(112083);
                    Frame();
                    JObject due = Asked();
                    _log.Clear();
                    Its(Number(due), "\"say\": null");
                    string report = Kept("front").Last();
                    _check((bool?)due?["report_due"] == true && report.Contains("Beorn's food runs low.") && report.Contains("Girion's order is over.") && !report.Contains("Dain's food") && !report.Contains("nothing new"), "lieutenant.task-reports: the game's own report has all that happened since the last one, over looks between and a save, and nothing that one had (" + report + ")");
                }
                finally { FrontClock.QuietHours = quiet; }
            }

            /// <summary>The next order of one that came out of the task is answered in its receipts too.</summary>
            private void NextOrders()
            {
                JObject chat = HandOver();
                Its(Number(chat), Orders1(Defend("lord_girion")));
                Clock();
                Receipts();
                NewLines("lieutenant");
                typeof(Orders).GetMethod("StartNext", All).Invoke(null, new object[] { _girion, Bridge.SeatOf("player_k"), "agent", -1, JObject.Parse("{\"do\": \"defend\", \"at\": \"castle_mine\"}"), null, (Action<string>)(why => { }) });
                Quiet();
                string its = Receipts();
                _check(its.Contains("then order 1 (lord_girion defend") && !string.Join("\n", NewLines("lieutenant")).Contains("then order 1"), "a next order of the task's stands in its receipts (" + its + ")");
            }
        }
    }
}
