using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BannerlordAgents;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Dec 30: grain from my own inventory, by my own hand in three boxes and by my lieutenant on my word (GrainHand, LieutenantGrain). The builder's own checks, beside those written
        /// blind (MyGrainUnit): the boxes, the whole way of an answer, and what my lieutenant reads, on the game's own types, bare, in an application domain of its own.
        /// </summary>
        private static void LieutenantGrainChecks(string channel)
        {
            AppDomain own = AppDomain.CreateDomain("grain from the ruler", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (LieutenantGrainBench)own.CreateInstanceAndUnwrap(typeof(LieutenantGrainBench).Assembly.FullName, typeof(LieutenantGrainBench).FullName);
                foreach (string line in bench.Run(Path.Combine(channel, "grain-test"))) Check(line[0] == '+', "grain: " + line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    internal sealed class LieutenantGrainBench : MarshalByRefObject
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
            catch (Exception e) { Check(false, "my grain could not be tried on the game's own types: " + e.ToString().Replace("\r\n", " | ")); }
            return _lines.ToArray();
        }

        private sealed class Walk : LieutenantWorld
        {
            public Walk(string dir, Action<bool, string> check) : base(dir, check) { }

            private ItemObject _grain;
            private Hero _me, _girion, _beorn, _son, _dain, _brand;
            private readonly HashSet<Settlement> _besieged = new HashSet<Settlement>();
            private readonly HashSet<string> _noWay = new HashSet<string>();
            private readonly Dictionary<MobileParty, double> _eats = new Dictionary<MobileParty, double>(), _room = new Dictionary<MobileParty, double>();
            private int _ways;
            private double _way = 50;   // 20 hours at speed 3
            private bool _inventory;
            private readonly List<string> _log = new List<string>();
            // the boxes as they were put, the newest last
            private readonly List<object> _boxes = new List<object>();
            private bool _paused = true;

            public void Run()
            {
                World();
                Ready();
                foreach (Action part in new Action[] { TheList, NoList, ThreeBoxes, WhatITyped, TheLastQuestion, BetweenTheBoxes, OnMyWord, NobodyElse, WhileItWaits, Together, DaysKept, InQuotes, ByItself, NotTwice, OnlyProposed, WhatItReads, OverALoad }) Part(part);
            }

            private void Ready()
            {
                _grain = Bare<ItemObject>();
                _grain.StringId = "grain";
                Put(_grain, "Weight", 10f);
                Put(_grain, "IsFood", true);
                var items = Bare<DefaultItems>();
                Put(items, "_itemGrain", _grain);
                Put(Campaign.Current, "DefaultItems", items);

                object kinds = ((Array)Field(typeof(CampaignObjectManager), "_objects").GetValue(Campaign.Current.CampaignObjectManager)).GetValue(1);
                MBList<Hero> heroes = kinds.GetType().GetFields(All).Select(f => f.GetValue(kinds)).OfType<MBList<Hero>>().First();
                Hero Lord(string id, Clan of)
                {
                    var h = Bare<Hero>();
                    h.StringId = id;
                    Put(h, "_clan", of);
                    heroes.Add(h);
                    _lords.Add(h);
                    return h;
                }
                _me = Of("main_hero");
                _girion = Of("lord_girion");
                _beorn = Of("lord_beorn");
                _son = Lord("lord_son", _girion.Clan);
                ((MBList<Hero>)_girion.Clan.Heroes).Add(_son);
                // a companion of mine who leads a party: no clan's list of heroes has him
                _dain = Lord("lord_dain", _me.Clan);
                _brand = Lord("lord_brand", _beorn.Clan);
                ((MBList<Hero>)_beorn.Clan.Heroes).Add(_brand);
                foreach (Hero twin in new[] { Lord("lord_t1", _beorn.Clan), Lord("lord_t2", _beorn.Clan) })
                {
                    Put(twin, "_name", Activator.CreateInstance(Field(typeof(Hero), "_name").FieldType, "Dushgar", null));
                    ((MBList<Hero>)_beorn.Clan.Heroes).Add(twin);
                }
                foreach (Hero h in new[] { _me, _girion, _beorn, _son, _dain, Of("lord_gothmog") }) Party(h);

                GrainGifts.WayLength = (a, b) => { _ways++; return _noWay.Contains(b.LeaderHero.StringId) ? double.NaN : _way; };
                GrainGifts.Eats = p => _eats.TryGetValue(p, out double e) ? e : 0;
                GrainGifts.Room = p => _room.TryGetValue(p, out double r) ? r : 100000;
                GrainGifts.InventoryOpen = () => _inventory;
                GrainGifts.Besieged = s => _besieged.Contains(s);
                // the realm's history has no store here
                FieldInfo tell = typeof(GrainGifts).GetField("Tell", All);
                if (tell != null) tell.SetValue(null, new Action<IFaction, string, string, string, bool>((a, b, c, d, e) => { }));

                InformationManager.DisplayMessageInternal += m => { if (m.Information.StartsWith("[Agents] ", StringComparison.Ordinal)) _log.Add(m.Information); };   // its answers show there too while its window is shut
                MBInformationManager.OnShowMultiSelectionInquiry += (d, pause, first) => { _boxes.Add(d); _paused &= pause; };
                InformationManager.OnShowTextInquiry += (d, pause, first) => { _boxes.Add(d); _paused &= pause; };
                InformationManager.OnShowInquiry += (d, pause, first) => { _boxes.Add(d); _paused &= pause; };
            }

            private void Party(Hero h)
            {
                MobileParty p = h.PartyBelongedTo;
                if (p == null)
                {
                    p = Bare<MobileParty>();
                    p.StringId = h.StringId.Replace("lord_", "p_");
                    p.IsActive = true;
                    var party = Bare<PartyBase>();
                    Put(party, "MobileParty", p);
                    Put(p, "Party", party);
                    var his = Bare<LordPartyComponent>();
                    Put(his, "_leader", h);
                    Put(p, "_partyComponent", his);
                    Put(p, "_actualClan", h.Clan);
                    Put(h, "_partyBelongedTo", p);
                    Put(p, "_attachedParties", new MBList<MobileParty>());
                    // the world around me counts on every party leading an army (Fresh)
                    var army = Bare<Army>();
                    Put(army, "LeaderParty", p);
                    Put(army, "_parties", new MBList<MobileParty> { p });
                    Put(p, "_army", army);
                    ((MBList<MobileParty>)Field(typeof(CampaignObjectManager), "_lordParties").GetValue(Campaign.Current.CampaignObjectManager)).Add(p);
                }
                Put(p.Party, "ItemRoster", new ItemRoster());
                Put(p.Party, "MemberRoster", TroopRoster.CreateDummyTroopRoster());
            }

            /// <summary>So much grain, so much eaten a day, so many men.</summary>
            private void Has(Hero h, int grain, double eats, int men = 100)
            {
                MobileParty p = h.PartyBelongedTo;
                int more = grain - p.ItemRoster.GetItemNumber(_grain);
                if (more != 0) p.ItemRoster.AddToCounts(_grain, more);
                _eats[p] = eats;
                Put(p.MemberRoster, "_totalRegulars", men);
            }

            private int Mine => GrainGifts.Has(_me);

            /// <summary>I have 200 grain and eat 10 a day; the lords have food for 2, 5, 8 and 11 days. Nothing is under way, nobody is besieged, and no box was put yet.</summary>
            private void Anew(int mine = 200)
            {
                GrainGifts.Reset();
                _besieged.Clear();
                _noWay.Clear();
                _room.Clear();
                foreach (Hero h in _lords.Where(x => x.PartyBelongedTo != null)) Put(h.PartyBelongedTo, "_currentSettlement", null);
                _inventory = false;
                Has(_me, mine, 10);
                Has(_girion, 50, 10, 214);
                Has(_beorn, 16, 8, 90);
                Has(_son, 80, 10, 60);
                Has(_dain, 110, 10, 30);
                _boxes.Clear();
                _log.Clear();
                _ways = 0;
                _way = 50;
                _paused = true;
            }

            private Settlement Inside(Hero h, bool besieged)
            {
                Settlement s = TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<Settlement>("castle_mine");
                Put(h.PartyBelongedTo, "_currentSettlement", s);
                if (besieged) _besieged.Add(s); else _besieged.Remove(s);
                return s;
            }

            private T Box<T>() where T : class => _boxes.LastOrDefault() as T;
            private MultiSelectionInquiryData List => Box<MultiSelectionInquiryData>();
            private void Choose(string id) => List.AffirmativeAction(List.InquiryElements.Where(e => (string)e.Identifier == id).ToList());

            private static string Grain(string to, string amount, string more = "", string from = "ruler") => "{\"lord\": \"" + from + "\", \"do\": \"grain\", \"target\": \"" + to + "\", \"amount\": " + amount + more + "}";
            /// <summary>My words and the answer to them, the clock standing still.</summary>
            private int Told(params string[] orders) { int n = Say("Do that."); Answer(n, Gives(orders)); return n; }
            private string Way() => string.Join("; ", GrainGifts.OnTheWay.Select(l => l.Amount + " to " + l.Lord + " by " + l.By + (l.Mine ? "" : ", not mine")));
            private string State() => Mine + " | " + Way();
            private string Log() => string.Join(" | ", _log);

            // ---------- by my own hand ----------

            private void TheList()
            {
                Anew();
                GrainGifts.Send(_me, _beorn, 7, 0, "hand", out _);
                Inside(_girion, true);
                _ways = 0;
                List<GrainRow> rows = GrainHand.Lords();
                string all = string.Join(" | ", rows.Select(r => r.Line + (r.Bar != null ? " [" + r.Bar + "]" : "")));
                _check(string.Join(",", rows.Select(r => r.Lord.StringId)) == "lord_beorn,lord_girion,lord_son,lord_dain", "the list has the lords of my realm who lead a party, a companion of mine too, him whose food ends first at the top, and not me, a lord without a party or another realm's (" + all + ")");
                _check(rows[0].Line.Contains("90 men") && rows[0].Line.Contains("2 days") && rows[0].Line.Contains("7 grain on its way") && rows[1].Line.Contains("214 men") && rows[1].Line.Contains("5 days") && rows[1].Line.Contains("no grain on its way"), "each line has his men, how long his food lasts and what is on its way to him");
                _check(rows[1].Bar != null && rows[1].Bar.Contains("besieged") && rows.Count(r => r.Bar != null) == 1 && _ways == 0, "a lord inside a besieged place stands there with the reason, and the list looks for no way (" + _ways + ")");
                GrainHand.Open();
                InquiryElement barred = List.InquiryElements.First(e => (string)e.Identifier == "lord_girion");
                _check(_boxes.Count == 1 && !barred.IsEnabled && barred.Hint.Contains("besieged") && List.InquiryElements.Count(e => e.IsEnabled) == 3 && List.MinSelectableOptionCount == 1 && List.MaxSelectableOptionCount == 1 && List.IsSeachAvailable && List.IsExitShown && _paused && _ways == 0, "the first box: one lord is chosen, he can't be, I can search for a name, the game stands still, and I can stop");
            }

            private void NoList()
            {
                string Said(Action make)
                {
                    Anew();
                    make();
                    GrainHand.Open();
                    var box = Box<InquiryData>();
                    return _boxes.Count == 1 && box != null && box.IsAffirmativeOptionShown && !box.IsNegativeOptionShown && _paused && GrainHand.Bar() != null ? box.Text : "no such box: " + _boxes.Count;
                }
                string none = Said(() => Has(_me, 0, 10)), inside = Said(() => Inside(_me, true)), open = Said(() => _inventory = true);
                MobileParty his = _me.PartyBelongedTo;
                string noParty;
                Put(_me, "_partyBelongedTo", null);
                try { _boxes.Clear(); GrainHand.Open(); noParty = Box<InquiryData>()?.Text; }
                finally { Put(_me, "_partyBelongedTo", his); }
                string noRealm;
                object realm = Field(typeof(Clan), "_kingdom").GetValue(_me.Clan);
                Put(_me.Clan, "_kingdom", null);
                try { _boxes.Clear(); GrainHand.Open(); noRealm = Box<InquiryData>()?.Text ?? "a list"; }
                finally { Put(_me.Clan, "_kingdom", realm); }
                _check(noRealm.Contains("You serve no realm"), "when I serve no realm the button says so and shows no lords (" + noRealm + ")");
                _check(none == "You have no grain." && inside.Contains("besieged") && open.Contains("inventory") && noParty == "You lead no party.", "when I can't send any at all the button says why, in a box with one button, and shows no lords (" + none + " | " + inside + " | " + open + " | " + noParty + ")");
            }

            private void ThreeBoxes()
            {
                Anew();
                new LieutenantVM().ExecuteGrain();
                Choose("lord_beorn");
                var how = Box<TextInquiryData>();
                string over = how?.Text ?? "";
                how.AffirmativeAction("40");
                var sure = Box<InquiryData>();
                string before = State();
                _check(_boxes.Count == 3 && how.TitleText.Contains("lord_beorn") && how.IsNegativeOptionShown && sure.IsNegativeOptionShown && _paused && before == "200 | ", "the button asks three things one after the other, each of which I can stop at, the game standing still, and nothing leaves before my yes (" + _boxes.Count + ", " + before + ")");
                _check(over.Contains("200 grain") && over.Contains("2 days") && over.Contains("can carry 10,000 grain more") && over.Contains("No grain is on its way") && over.Contains("about 20 hours"), "over the amount I read what I have, his food, what he can carry, what is on its way to him and how long mine takes (" + over.Replace("\n", " / ") + ")");
                sure.AffirmativeAction();
                GrainLoad sent = GrainGifts.OnTheWay.SingleOrDefault();
                _check(State() == "160 | 40 to lord_beorn by hand" && _boxes.Count == 3 && sent.Mine && Math.Abs(sent.ArrivesAt - sent.SentAt - 20) < 1e-6 && _log.Count == 1, "my yes sends it, and no box comes after (" + State() + ", " + Log() + ")");
                sure.AffirmativeAction();
                sure.AffirmativeAction();
                _check(State() == "160 | 40 to lord_beorn by hand" && _boxes.Count == 3, "the same yes given again sends no second time (" + State() + ", " + _boxes.Count + ")");
                // with my lieutenant's window open: it closes in the next frame, and the first question comes in the same one
                Anew();
                try
                {
                    Put(null, "_layer", System.Runtime.Serialization.FormatterServices.GetUninitializedObject(Field(typeof(LieutenantWindow), "_layer").FieldType), typeof(LieutenantWindow));
                    LieutenantWindow.MapUp = () => true;
                    new LieutenantVM().ExecuteGrain();
                    int at = _boxes.Count;
                    LieutenantWindow.Frame();
                    _check(at == 0 && !LieutenantWindow.IsOpen && _boxes.Count == 1 && List.InquiryElements.Count == 4, "with the window open the button waits for the next frame, which closes the window and asks (" + at + ", " + _boxes.Count + ")");
                    LieutenantWindow.Frame();
                    _check(_boxes.Count == 1, "and asks once");
                }
                finally { LieutenantWindow.MapUp = null; Put(null, "_layer", null, typeof(LieutenantWindow)); }
                // a yes that came too late counts as given as well
                Anew();
                GrainHand.Open(); Choose("lord_beorn"); Box<TextInquiryData>().AffirmativeAction("40");
                var late = Box<InquiryData>();
                _inventory = true;
                late.AffirmativeAction();
                string why = Box<InquiryData>().Text;
                _inventory = false;
                late.AffirmativeAction();
                _check(State() == "200 | " && _boxes.Count == 4 && why.Contains("inventory"), "a yes that couldn't be carried out says why once and sends nothing later (" + State() + ", " + _boxes.Count + ", " + why + ")");
                // stopped at each
                Anew();
                GrainHand.Open(); List.NegativeAction(null);
                GrainHand.Open(); Choose("lord_beorn"); Box<TextInquiryData>().NegativeAction();
                GrainHand.Open(); Choose("lord_beorn"); Box<TextInquiryData>().AffirmativeAction("40"); Box<InquiryData>().NegativeAction();
                _check(_boxes.Count == 6 && State() == "200 | ", "stopped at any of the three, nothing is sent and no box follows (" + _boxes.Count + ", " + State() + ")");
            }

            private void WhatITyped()
            {
                Anew();
                GrainHand.Open();
                Choose("lord_beorn");
                var how = Box<TextInquiryData>();
                string[] wrong = { "", "  ", null, "0", "-5", "1.5", "1,5", "forty", "201", "99999999999999", "{x" }, right = { "1", "200", " 40 " };
                _check(wrong.All(t => !how.TextCondition(t).Item1 && !string.IsNullOrEmpty(how.TextCondition(t).Item2)) && right.All(t => how.TextCondition(t).Item1), "only a whole number from one to what I have goes on, and the box says what is wrong with anything else (" + string.Join(" | ", wrong.Select(t => t + ": " + how.TextCondition(t).Item2)) + ")");
                _check(GrainHand.Read(" 40 ", out int forty) == null && forty == 40 && GrainHand.Read("201", out int none).Contains("200") && none == 0, "what is typed is read, and too much says how much I have");
                how.AffirmativeAction("201");
                _check(_boxes.Count == 3 && Box<TextInquiryData>() != null && State() == "200 | ", "should it get through all the same, the box comes again");
            }

            private void TheLastQuestion()
            {
                Anew();
                _room[_beorn.PartyBelongedTo] = 250;
                string q = GrainHand.Question(_beorn, 40), when = Text.When(CampaignTime.Now.ToHours + 20);
                _check(q.Contains("40 grain to lord_beorn") && q.Contains("can't be called back") && q.Contains(when) && q.Contains("2 days now, and for 7 days with it") && q.Contains("only 25 grain more, so 15 of it") && q.Contains("your own food lasts 16 days") && !q.Contains("Beware"),
                       "the last question names the lord, the amount, that it can't be called back, its hour, his food, what he can't carry and my own food (" + q.Replace("\n", " / ") + ")");
                _way = 26;   // 10 hours and 24 minutes: it is there at the eleventh
                string full = Text.When(CampaignTime.Now.ToHours + 11), part = GrainHand.Question(_beorn, 10);
                int n = Asked(Grain("lord_beorn", "10"));
                _check(part.Contains("It arrives " + full) && Receipt(n).Contains("it arrives " + full) && LieutenantGrain.Words().Contains("there " + full) && _log.Any(l => l.Contains(full)), "every line names the full hour at which it really is there (" + full + " | " + part.Replace("\n", " / ") + " | " + Receipt(n) + " | " + LieutenantGrain.Words() + ")");
                Anew();
                string all = GrainHand.Question(_beorn, 180), three = GrainHand.Question(_beorn, 170);
                _check(all.Contains("your own food lasts 2 days. Beware: that is less than the 3 days") && !three.Contains("Beware") && GrainHand.Yes(_beorn, 200) == null && State() == "0 | 200 to lord_beorn by hand", "I may send all of it, and am warned when less stays than any other giver has to keep (" + all.Replace("\n", " / ") + ")");
            }

            private void BetweenTheBoxes()
            {
                // no way over land: the list didn't look, the next step does
                Anew();
                _noWay.Add("lord_beorn");
                GrainHand.Open();
                Choose("lord_beorn");
                string noWay = Box<InquiryData>()?.Text ?? "";
                // he is shut in between the last question and my yes
                Anew();
                GrainHand.Open(); Choose("lord_beorn"); Box<TextInquiryData>().AffirmativeAction("40");
                InquiryData sure = Box<InquiryData>();
                Inside(_beorn, true);
                sure.AffirmativeAction();
                var why = Box<InquiryData>();
                _check(noWay.Contains("no way") && why != sure && why.Text.Contains("besieged") && !why.IsNegativeOptionShown && _paused && State() == "200 | ", "when it can't be sent any more at my yes, nothing leaves and I read why (" + noWay + " | " + why.Text + " | " + State() + ")");
                // he is gone altogether after the list
                Anew();
                GrainHand.Open();
                List.AffirmativeAction(new List<InquiryElement> { new InquiryElement("lord_nobody", "gone", null) });
                _check(Box<InquiryData>() != null && State() == "200 | ", "a lord who is no longer there ends it with a word");
            }

            // ---------- by my lieutenant, on my word ----------

            private void OnMyWord()
            {
                Anew();
                _room[_girion.PartyBelongedTo] = 200;
                int n = Told(Grain("lord_girion", "40"));
                string before = State(), waits = LieutenantGrain.WaitingWords();
                Clock();
                string r = Receipt(n), when = Text.When(CampaignTime.Now.ToHours + 20);
                _check(before == "200 | " && waits == "40 to lord_girion [lord_girion]" && State() == "160 | 40 to lord_girion by lieutenant" && LieutenantGrain.WaitingWords() == null, "an order out of its answer to my words waits for the clock, then the grain goes (" + before + ", " + waits + ", " + State() + ")");
                _check(Applied(r) && r.Contains("40 grain to lord_girion [lord_girion]") && r.Contains(when) && r.Contains("about 20 hours") && r.Contains("can carry only 20 grain more") && r.Contains("160 grain left"), "the receipt says to whom, how much, when it arrives, what he can't carry and what I have left (" + r + ")");
                _check(_log.Count == 1 && _log[0].Contains("40") && _log[0].Contains("lord_girion") && _log[0].Contains(when) && _log[0].Contains("160"), "and the game's log says it to me, once (" + Log() + ")");
                var talk = (List<JObject>)Field(typeof(Lieutenant), "Thread").GetValue(null);
                JObject kept = talk.LastOrDefault(l => l["grain"] != null);
                _check(kept != null && (int)kept["n"] == n && (string)kept["grain"]["to"] == "lord_girion" && (int)kept["grain"]["amount"] == 40 && kept["g"] == null, "the save's conversation keeps what was sent, to whom and by which answer (" + kept?.ToString(Newtonsoft.Json.Formatting.None) + ")");
                int m = Asked(Grain("lord_beorn", "10", from: "main_hero"), Grain("lord_beorn", "5"));
                _check(State() == "150 | 40 to lord_girion by lieutenant; 10 to lord_beorn by lieutenant" && Receipt(m, 2).Contains("REFUSED"), "my own id names me as well as \"ruler\", and one answer sends a lord grain once (" + State() + ")");
                // what is to come after it is not given, and said so
                NewLines("lieutenant");
                int t = Asked(Then(Grain("lord_son", "5"), Goto("lord_son")));
                string cut = NextRefused(NewLines("lieutenant"), Goto("lord_son"));
                _check(Applied(Receipt(t)) && cut != null && Way().EndsWith("5 to lord_son by lieutenant", StringComparison.Ordinal), "a next order written after it isn't given, and it is told so (" + cut + ")");
                // more days than an order takes, and less
                Anew();
                int k = Asked(Grain("lord_girion", "10", ", \"keep_days\": 40"));
                string much = Receipt(k);
                Anew(400);
                int k2 = Asked(Grain("lord_girion", "10", ", \"keep_days\": 40"));
                _check(much.Contains("REFUSED") && much.Contains("30 days") && much.Contains("keep_days 40 is taken as 30") && Applied(Receipt(k2)) && Receipt(k2).Contains("keep_days 40 is taken as 30"), "a number of days past the limit is taken as the limit, and the answer says so (" + much + ")");
            }

            private void NobodyElse()
            {
                Anew();
                (string s1, string r1) = By("player_k", Grain("lord_girion", "10"));
                (string s2, string r2) = By("player_k", Grain("lord_girion", "10", from: "main_hero"));
                (string s3, string r3) = By("mordor", Grain("lord_gothmog", "10"));
                int n = Asked(Then(Gift("lord_girion", "lord_beorn", 10), Grain("lord_son", "10")), Grain("main_hero", "10"), Grain("lord_gothmog", "10"), Grain("lord_brand", "10"), "{\"lord\": \"ruler\", \"do\": \"grain\", \"target\": \"lord_girion\"}");
                _check(new[] { s1, s2, s3 }.All(s => s == "refused") && State() == "200 | ", "an order that didn't come out of my lieutenant's own answer sends none of mine, nor does a next order (" + r1 + " | " + r2 + " | " + r3 + " | " + State() + ")");
                _check(Enumerable.Range(2, 4).All(i => Receipt(n, i).Contains("REFUSED")), "nor one to me, to another realm's lord, to one without a party, or without an amount (" + string.Join(" | ", Enumerable.Range(2, 4).Select(i => Receipt(n, i))) + ")");
                int m = Asked(Grain("girion", "10"), Grain("dushgar", "10"));
                _check(State() == "200 | " && Receipt(m).Contains("no lord's whole name is girion, and grain goes only by an id or a whole name: lord_girion [lord_girion]") && Receipt(m, 2).Contains("several lords are called dushgar"), "a part of a name, or a name two lords have, sends nothing and says whom it could mean (" + Receipt(m) + " | " + Receipt(m, 2) + ")");
            }

            private void WhileItWaits()
            {
                Anew();
                int n1 = Told(Grain("lord_girion", "50"), Grain("lord_beorn", "5"));
                _log.Clear();
                int n2 = Told(Grain("lord_girion", "30"));
                string changed = Log(), waits = LieutenantGrain.WaitingWords();
                Clock();
                _check(State() == "165 | 5 to lord_beorn by lieutenant; 30 to lord_girion by lieutenant" && waits == "5 to lord_beorn [lord_beorn]; 30 to lord_girion [lord_girion]" && changed.Contains("from 50 to 30") && Receipt(n1).Contains("put 30 grain in its place before it was sent"), "a newer order for a lord takes the waiting one's place, with its amount the new whole, and I am told (" + State() + " | " + changed + " | " + Receipt(n1) + ")");
                JObject after = Letter();
                _check(after == null, "an order I changed myself wakes nobody as refused (" + Seen(after) + ")");
                Anew();
                Told(Grain("lord_girion", "50"));
                _log.Clear();
                int n3 = Told(Grain("lord_girion", "0"), Grain("lord_beorn", "50"));
                string back = Log();
                Clock();
                _check(State() == "150 | 50 to lord_beorn by lieutenant" && back.Contains("took back the 50 grain for lord_girion") && Applied(Receipt(n3)), "an amount of zero takes it back, and another gets it instead (" + State() + " | " + back + ")");
                // too late: it is on its way
                Anew();
                Told(Grain("lord_girion", "50"));
                int late = Say("Not him, Beorn.");
                Clock();
                _log.Clear();
                Answer(late, Gives(Grain("lord_girion", "0"), Grain("lord_beorn", "50")));
                Clock();
                _check(State() == "150 | 50 to lord_girion by lieutenant" && Receipt(late).Contains("50 grain has been sent to lord_girion") && Receipt(late).Contains("can't be called back") && Receipt(late, 2).Contains("meant in its place") && Log().Contains("did not take back the grain for lord_girion"), "once it is on its way it can be neither changed nor taken back, and what was meant in its place isn't sent on top (" + State() + " | " + Receipt(late) + " | " + Receipt(late, 2) + " | " + Log() + ")");
            }

            private void Together()
            {
                // 200 grain, 10 eaten a day: with 3 days kept 170 can go
                Anew();
                int n = Asked(Grain("lord_girion", "100"), Grain("lord_beorn", "80"));
                _check(State() == "200 | " && Receipt(n).Contains("come to 180") && Receipt(n).Contains("200 grain") && Receipt(n).Contains("170") && Receipt(n, 2).Contains("REFUSED") && _log.Count == 1 && _log[0].Contains("lord_girion (100 asked) and lord_beorn (80 asked)"), "all an answer sends is weighed together: too much, and none goes, with what I have and what could go (" + State() + " | " + Receipt(n) + " | " + Log() + ")");
                Anew();
                int k = Asked(Grain("lord_girion", "60", ", \"keep_days\": 1"), Grain("lord_beorn", "60", ", \"keep_days\": 9"));
                string most = State();
                Anew();
                Asked(Grain("lord_girion", "60", ", \"keep_days\": 1"), Grain("lord_beorn", "50", ", \"keep_days\": 9"));
                _check(most == "200 | " && Receipt(k).Contains("110") && Receipt(k).Contains("9 days") && State() == "90 | 60 to lord_girion by lieutenant; 50 to lord_beorn by lieutenant", "the most days that any order of the answer names hold for all of them (" + most + " | " + Receipt(k) + " | " + State() + ")");
                // but one that fails for its lord's sake has no say in them
                Anew();
                Inside(_beorn, true);
                int shut = Asked(Grain("lord_girion", "150", ", \"keep_days\": 1"), Grain("lord_beorn", "10", ", \"keep_days\": 9"));
                _check(State() == "50 | 150 to lord_girion by lieutenant" && Receipt(shut, 2).Contains("besieged"), "an order refused for its lord's sake has no say in the days kept (" + State() + " | " + Receipt(shut) + ")");
                // all my food counts, but only grain goes
                Anew();
                var meat = Bare<ItemObject>();
                meat.StringId = "meat";
                Put(meat, "IsFood", true);
                _me.PartyBelongedTo.ItemRoster.AddToCounts(meat, 30);
                Asked(Grain("lord_girion", "200"));
                string all = State();
                _me.PartyBelongedTo.ItemRoster.AddToCounts(meat, -30);
                Anew();
                int one = Asked(Grain("lord_girion", "201", ", \"keep_days\": 0"));
                _check(all == "0 | 200 to lord_girion by lieutenant" && Receipt(one).Contains("REFUSED") && Receipt(one).Contains("200 grain"), "other food of mine counts for the days kept, and more than I have is refused (" + all + " | " + Receipt(one) + ")");
            }

            private void DaysKept()
            {
                // "not him, Beorn, and one day is enough": what is taken back sends nothing, so it has no say in the days, named or not
                Anew();
                Told(Grain("lord_girion", "50"));
                int n = Asked(Grain("lord_girion", "0"), Grain("lord_beorn", "190", ", \"keep_days\": 1"));
                string back = State();
                Anew();
                Told(Grain("lord_girion", "50"));
                Asked(Grain("lord_girion", "0", ", \"keep_days\": 9"), Grain("lord_beorn", "190", ", \"keep_days\": 1"));
                _check(back == "10 | 190 to lord_beorn by lieutenant" && State() == back, "an order that takes grain back has no say in the days kept (" + back + " | " + State() + " | " + Receipt(n, 2) + ")");
                // of two that send, the one that names no days counts with the usual 3
                Anew();
                Asked(Grain("lord_girion", "90"), Grain("lord_beorn", "100", ", \"keep_days\": 1"));
                string one = State();
                Anew();
                int none = Asked(Grain("lord_girion", "90"), Grain("lord_beorn", "100"));
                _check(one == "200 | " && State() == "200 | " && Receipt(none).Contains("only 170 can go"), "one that names no days counts with the usual 3, beside one that names 1 as well (" + one + " | " + State() + " | " + Receipt(none) + ")");
                int p = Say("What would you send?");
                Answer(p, Proposes(Grain("lord_son", "0", ", \"keep_days\": 9"), Grain("lord_girion", "90"), Grain("lord_beorn", "100", ", \"keep_days\": 1")));
                string[] l = Lieutenant.ProposalWords().Split('\n').Where(x => x.StartsWith("- ", StringComparison.Ordinal)).ToArray();
                _check(l.Length == 3 && l.Skip(1).All(x => x.EndsWith("keeping food for 3 days", StringComparison.Ordinal)), "and a proposal shows it so (" + string.Join(" | ", l) + ")");
            }

            private void InQuotes()
            {
                Anew();
                int n = Asked(Grain("lord_girion", "\"110\"", ", \"keep_days\": \"9\""));
                string sent = State();
                Anew();
                int over = Asked(Grain("lord_girion", "\"111\"", ", \"keep_days\": \"9\""));
                string kept = State();
                Anew();
                Asked("{\"lord\": \"ruler\", \"do\": \"grain\", \"target\": \"lord_girion\", \"settings\": {\"amount\": \" 40 \", \"keep_days\": \"9\"}}");
                _check(sent == "90 | 110 to lord_girion by lieutenant" && kept == "200 | " && Receipt(over).Contains("food for 9 days") && State() == "160 | 40 to lord_girion by lieutenant", "numbers in quotes are read as numbers (" + sent + " | " + Receipt(n) + " | " + Receipt(over) + " | " + State() + ")");
                Anew();
                int bad = Asked(Grain("lord_girion", "10", ", \"keep_days\": \"ten\""), Grain("lord_son", "\"forty\""), Grain("lord_beorn", "20", ", \"keep_days\": true"), Grain("lord_dain", "5"));
                _check(State() == "195 | 5 to lord_dain by lieutenant" && Receipt(bad).Contains("REFUSED") && Receipt(bad).Contains("\"keep_days\" is a word, and a number belongs there") && Receipt(bad, 2).Contains("\"amount\" is a word") && Receipt(bad, 3).Contains("\"keep_days\" is true")
                       && new[] { "lord_girion", "lord_son", "lord_beorn" }.All(x => _log.Any(m => m.Contains("no grain to " + x))), "one that can't be read as a number refuses its order aloud, and the others go (" + State() + " | " + Receipt(bad) + " | " + Receipt(bad, 2) + " | " + Receipt(bad, 3) + " | " + Log() + ")");
                int p = Say("What would you send?");
                Answer(p, Proposes(Grain("lord_girion", "\"40\"", ", \"keep_days\": \"9\""), Grain("lord_beorn", "10", ", \"keep_days\": \"ten\"")));
                string[] l = Lieutenant.ProposalWords().Split('\n').Where(x => x.StartsWith("- ", StringComparison.Ordinal)).ToArray();
                _check(l.Length == 2 && l[0].EndsWith("40 grain from your own inventory to lord_girion (clan_girion), your party keeping food for 9 days", StringComparison.Ordinal) && l[1].Contains("won't be given: \"keep_days\" is a word"), "and a proposal reads them the same way (" + string.Join(" | ", l) + ")");
            }

            private void ByItself()
            {
                Anew();
                Inside(_girion, true);
                _noWay.Add("lord_son");
                int n = Asked(Grain("lord_girion", "150"), Grain("lord_son", "150"), Grain("lord_beorn", "40"));
                _check(State() == "160 | 40 to lord_beorn by lieutenant" && Receipt(n).Contains("besieged") && Receipt(n, 2).Contains("no way") && Log().Contains("no grain to lord_girion") && Log().Contains("no grain to lord_son"), "an order that fails for its lord's sake is refused alone, and the others' grain goes (" + State() + " | " + Receipt(n) + " | " + Receipt(n, 2) + " | " + Log() + ")");
                // he is shut in while the order waits
                Anew();
                int m = Told(Grain("lord_girion", "50"), Grain("lord_beorn", "40"));
                Inside(_girion, true);
                Clock();
                _check(State() == "160 | 40 to lord_beorn by lieutenant" && Receipt(m).Contains("besieged"), "also when it happens while the order waits (" + State() + ")");
                // I am in no place to send any
                Anew();
                int i = Told(Grain("lord_girion", "50"));
                _inventory = true;
                Clock();
                string open = Receipt(i);
                _inventory = false;
                int j = Told(Grain("lord_girion", "50"), Grain("lord_beorn", "10"));
                Inside(_me, true);
                Clock();
                _check(State() == "200 | " && open.Contains("inventory") && Receipt(j).Contains("besieged") && Receipt(j, 2).Contains("besieged"), "none goes out of an open inventory or a besieged place (" + open + " | " + Receipt(j) + ")");
            }

            private void NotTwice()
            {
                // two messages before the first answer: the lord of the first gets none by the second, another of the same clan does
                Anew();
                int a1 = Say("Send Girion 50."), a2 = Say("What does he eat?");
                Answer(a1, Gives(Grain("lord_girion", "50")));
                Clock();
                Answer(a2, Gives(Grain("lord_girion", "50"), Grain("lord_son", "20")));
                Clock();
                _check(State() == "130 | 50 to lord_girion by lieutenant; 20 to lord_son by lieutenant" && Receipt(a2).Contains("which had not been read yet"), "an answer I hadn't read sent him some: the next sends him none, but his clansman his, lord by lord (" + State() + " | " + Receipt(a2) + ")");
                Asked(Grain("lord_girion", "50"));
                _check(State().StartsWith("80 | ", StringComparison.Ordinal), "asked again in later words, it goes (" + State() + ")");
                // the answer to later words was read first
                Anew();
                int b1 = Say("Send Girion 50."), b2 = Say("Make it 30.");
                Answer(b2, Gives(Grain("lord_girion", "30")));
                Answer(b1, Gives(Grain("lord_girion", "50"), Grain("lord_beorn", "5")));
                Clock();
                _check(State() == "170 | 30 to lord_girion by lieutenant" && Receipt(b1, 2).Contains("REFUSED"), "an answer that comes in after the one to later words of mine sends none (" + State() + ")");
                // the same grain again after a save that held only a part of its answer
                var book = new GrainBook();
                var talk = new List<JObject> { new JObject { ["k"] = "heard", ["n"] = 7, ["h"] = 1000, ["grain"] = new JObject { ["to"] = "lord_a", ["name"] = "A", ["amount"] = 50 } }, new JObject { ["k"] = "heard", ["n"] = 7, ["h"] = 1000, ["g"] = new JObject { ["to"] = "lord_b", ["name"] = "B", ["amount"] = 9 } } };
                List<GoldBook.Gift> kept = book.FromSave(talk, new[] { 7 });
                _check(kept.Count == 1 && kept[0].To == "lord_a" && kept[0].Amount == 50 && new GoldBook().FromSave(talk, new[] { 7 }).Single().To == "lord_b", "of a save's conversation the grain's book reads the grain, and the gold's the gold");
            }

            private void OnlyProposed()
            {
                Anew();
                int w = Say("Do that.");
                ((Dictionary<int, bool>)Field(typeof(Lieutenant), "WatchMessages").GetValue(null))[w] = false;
                Answer(w, Gives(Grain("lord_girion", "40")));
                Clock();
                string watch = Lieutenant.ProposalWords().Replace("\n", " ");
                _check(State() == "200 | " && watch.Contains("40 grain from your own inventory to lord_girion (clan_girion), your party keeping food for 3 days"), "after a watch it only proposes, shown with whom, how much and the days I keep (" + watch + ")");
                Lieutenant.OnPlayerSays("(Left for this load.) Send Girion 40.", true);
                int f = Number(Letter());
                Answer(f, Gives(Grain("lord_girion", "40"), Gift("ruler", "lord_girion", 7), Boost("lord_girion")));
                Clock();
                string file = Lieutenant.ProposalWords().Replace("\n", " ");
                _check(State() == "200 | " && _me.Gold == 500000 && file.Contains("40 grain from your own") && file.Contains("7 gold from your own") && !file.Contains("boost"), "so do words from a file, the grain and the gold of one answer, and its other orders are given (" + file + ")");
                int y = Say("Yes, do.");
                Answer(y, Gives(Grain("lord_girion", "40")));
                Clock();
                _check(State() == "160 | 40 to lord_girion by lieutenant", "my yes in typed words sends it (" + State() + ")");
                // a proposal shows it as it would be given
                int p = Say("What would you send?");
                Answer(p, Proposes(Grain("lord_girion", "20", ", \"keep_days\": 5"), Grain("lord_beorn", "10"), Grain("lord_son", "0"), Grain("lord_son", "15", from: "lord_girion"), Then(Grain("lord_dain", "15", ", \"keep_days\": 50", "lord_girion"), Goto("lord_girion")), "{\"lord\": \"ruler\", \"do\": \"grain\", \"target\": \"lord_dain\"}"));
                string shown = Lieutenant.ProposalWords();
                string[] l = shown.Split('\n').Where(x => x.StartsWith("- ", StringComparison.Ordinal)).ToArray();
                _check(l.Length == 6 && l[0].Contains("20 grain from your own inventory to lord_girion (clan_girion), your party keeping food for 5 days") && l[1].Contains("keeping food for 5 days") && l[2].Contains("Take back the grain for lord_son") && l[5].Contains("won't be given") && !shown.Contains("not used") && !shown.Contains("no order is called"), "a proposal shows my grain as it would be given, the most days named for all, and marks one without an amount (" + shown.Replace("\n", " ") + ")");
                _check(l[3].Contains("lord_girion: grain lord_son (amount 15, keep days 3)") && l[4].Contains("grain lord_dain (amount 15, keep days 30, not 50)") && l[4].Contains("; then") && !l[4].Contains("won't"), "and one between two lords with its numbers and what comes after it (" + l[3] + " | " + l[4] + ")");
            }

            private void WhatItReads()
            {
                Anew();
                Asked(Grain("lord_girion", "40"));
                Told(Grain("lord_beorn", "10"));
                Lieutenant.OnPlayerSays("How much is left?");
                JObject chat = Letter();
                string grain = (string)chat["grain"], when = Text.When(CampaignTime.Now.ToHours + 20);
                _check(grain == LieutenantGrain.Words() && grain.Contains("160 grain") && grain.Contains("16 days") && grain.Contains("130 of it can go") && grain.Contains("40 to lord_girion [lord_girion], there " + when) && (string)chat["grain_waiting"] == "10 to lord_beorn [lord_beorn]", "each message has how much grain I have, how long my food lasts, how much could go, what is on its way with its hour, and what still waits (" + grain + " | " + chat["grain_waiting"] + ")");
                Anew();
                Inside(_me, true);
                string shut = LieutenantGrain.Words();
                MobileParty his = _me.PartyBelongedTo;
                Put(_me, "_partyBelongedTo", null);
                string none;
                try { none = LieutenantGrain.Words(); } finally { Put(_me, "_partyBelongedTo", his); }
                _check(shut.Contains("None can be sent now") && shut.Contains("besieged") && none == null, "it says when none can be sent and why, and nothing when I lead no party (" + shut + ")");
                Clock();
            }

            private void OverALoad()
            {
                Anew();
                Told(Grain("lord_girion", "40"));
                Load();
                Clock();
                _check(State() == "200 | " && LieutenantGrain.WaitingWords() == null && GrainOrder.ForRuler != null, "what waited when a save was loaded isn't sent in the loaded game (" + State() + ")");
                LieutenantGrain.BeforeSave(new[] { new JObject { ["k"] = "heard", ["n"] = 7, ["h"] = CampaignTime.Now.ToHours, ["grain"] = new JObject { ["to"] = "lord_girion", ["name"] = "lord_girion", ["amount"] = 50 } } }, new[] { 7 });
                bool told = Lieutenant.LoadNotes().Any(x => x.Contains("50 to lord_girion [lord_girion]") && x.Contains("#7"));
                int n = Asked(Grain("lord_girion", "50"));
                string once = State(), why = Receipt(n);
                bool still = Lieutenant.LoadNotes().Any(x => x.Contains("50 to lord_girion"));
                Asked(Grain("lord_girion", "50"));
                _check(told && !still && once == "200 | " && why.Contains("before the save this game was loaded from was made") && State() == "150 | 50 to lord_girion by lieutenant", "after a save that held only a part of an answer it is told what grain had gone, and the same again is refused once (" + why + " | " + State() + ")");
            }
        }
    }
}
