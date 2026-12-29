using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using BannerlordAgents;
using BannerlordAgents.Tools;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Gifts of grain (unit grain-gifts, Dec 30): out of the giver's own inventory, to a lord of the same realm, there after the time a party at speed 3.0 needs. Written from the entries
        /// grain.* and the contract grain-gifts alone. What matters most: no grain comes from nothing, none is given twice and none is lost without a word, whatever becomes of the two on the
        /// way and over a save at every stage. Walked on the game's own heroes, parties and inventories, bare, in a domain of its own that finds the game's DLLs (GrainWorld).
        /// </summary>
        private static void GrainGiftTests(string root, string[] only = null)
        {
            AppDomain own = AppDomain.CreateDomain("gifts of grain", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (GrainGiftsBench)own.CreateInstanceAndUnwrap(typeof(GrainGiftsBench).Assembly.FullName, typeof(GrainGiftsBench).FullName);
                foreach (string line in bench.Run(Path.Combine(root, "grain-gifts"), only ?? new string[0]))
                    if (line[0] == ' ') Console.WriteLine(line); else Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
            if (only == null || only.Length == 0 || only.Any(w => "what an agent reads".Contains(w))) GrainSeenTests();
        }

        /// <summary>"SmokeTest --grain-gifts [words]": these checks alone; with words, only the parts whose name holds one of them.</summary>
        private static int GrainGiftsAlone(string[] args)
        {
            string root = Path.Combine(Path.GetTempPath(), "BannerlordAgents-smoketest-grain");
            try { Directory.Delete(root, true); } catch { /* first run */ }
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            return GrainGiftsAloneRun(root, args.Skip(1).ToArray());   // a separate method, so nothing of the module is touched before the folder is set
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static int GrainGiftsAloneRun(string root, string[] only)
        {
            Check(Paths.Root == root, "the test writes to its own folder, never the game's (" + Paths.Root + ")");
            Diag.StartLaunch();
            Settings.Notify = false;
            Settings.AgentDir = Path.Combine(root, "agent");
            GrainGiftTests(root, only);
            Console.WriteLine(_failures == 0 ? "\nALL OF THESE CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }

        /// <summary>grain.seen, on the lord's own page: made-up rows, no game.</summary>
        /// <summary>An hour with this lord of the orcs in it, his row as the hourly copy made it, and what their agent can read of him.</summary>
        internal static string GrainPagesOf(double hour, PartyRow row)
        {
            row.Faction = "orcs"; row.X = 100; row.Y = 100; row.InSettlement = row.Entrance = null; row.Men = 200; row.Strength = 300; row.Speed = 5; row.Doing = "Hold";
            Snapshot s = ToolWorld(hour, row);
            var seen = new Dictionary<string, ViewParty>();
            return string.Join("\n", Facts.Lookups(new World(s, "orcs", s.WatchedSees, seen), seen).Values);
        }

        private static void GrainSeenTests()
        {
            var plain = new PartyRow();
            Check(plain.Grain == -1 && plain.GrainComing == null, "contract, grain.seen: a row says of itself that its grain isn't known (" + plain.Grain + ")");
            PartyRow Of(string id, string name, string faction, float x, int grain, params GrainDue[] coming) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = faction, Kind = "lord", Men = 200, SizeLimit = 300, Strength = 300, Speed = 5, FoodDays = 20, X = x, Y = 100, Doing = "Hold", Spottable = true,
                Grain = grain, GrainComing = coming.Length > 0 ? coming.ToList() : null
            };
            const double now = 91000, one = 91023, two = 91071;
            GrainDue Due(int amount, double at) => new GrainDue { Amount = amount, ArrivesAt = at };
            Snapshot s = ToolWorld(now, Of("bolg", "Bolg", "orcs", 100, 7753, Due(6641, one), Due(5529, two)), Of("grip", "Grip", "orcs", 110, 0), Of("yazneg", "Yazneg", "orcs", 120, -1),
                                   Of("mauhur", "Mauhur", "player_k", 130, 7753, Due(6641, one)));
            var seen = new Dictionary<string, ViewParty>();
            Dictionary<string, string> pages = Facts.Lookups(new World(s, "orcs", s.WatchedSees, seen), seen);
            string Page(string id) => pages.TryGetValue("lord_" + id, out string p) ? p : "";
            string Lines(string page) => string.Join(" / ", page.Replace("\r", "").Split('\n').Where(l => l.IndexOf("grain", StringComparison.OrdinalIgnoreCase) >= 0));
            bool Number(string text, int n) => System.Text.RegularExpressions.Regex.IsMatch(text.Replace(",", ""), @"(?<!\d)" + n + @"(?!\d)");
            string bolg = Page("bolg"), grip = Page("grip"), yazneg = Page("yazneg"), mauhur = Page("mauhur");
            Check(Number(Lines(bolg), 7753), "grain.seen: a lord's page says how much grain he carries (" + Lines(bolg) + ")");
            Check(Number(bolg, 6641) && bolg.Contains(Text.When(one)) && Number(bolg, 5529) && bolg.Contains(Text.When(two)), "grain.seen: and all that others have sent him, each with the hour it arrives (" + Lines(bolg) + ")");
            Check(Number(Lines(grip), 0) || System.Text.RegularExpressions.Regex.IsMatch(Lines(grip), @"\bno grain\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase), "grain.seen: that he carries none is said too (" + Lines(grip) + ")");
            Check(yazneg.Length > 0 && !yazneg.Contains("-1"), "contract, grain.seen: where it isn't known, no number is made up (" + Lines(yazneg) + ")");
            Check(mauhur.Length > 0 && !Number(mauhur, 7753) && !Number(mauhur, 6641), "grain.seen: another realm's lord shows nothing of his grain nor of what comes to him (" + Lines(mauhur) + ")");
            // one who marches in another lord's army is commanded all the same: wherever it stands, it has to be there
            PartyRow led = Of("gorbag", "Gorbag", "orcs", 100, 8864, Due(7752, one)), leads = Of("bolg", "Bolg", "orcs", 100, 5);
            leads.ArmyLeader = led.ArmyLeader = leads.Id;
            leads.ArmyMen = 400; leads.ArmyParties = 2; leads.ArmyStrength = 600;
            led.Attached = true;
            Snapshot army = ToolWorld(now, leads, led);
            Dictionary<string, string> read = Facts.Lookups(new World(army, "orcs", army.WatchedSees, seen), seen);
            foreach (string of in new[] { "lord_gorbag", "lord_bolg" })
            {
                read.TryGetValue(of, out string p);
                Check(p != null && p.Contains("Gorbag") && Number(p, 8864) && Number(p, 7752) && p.Contains(Text.When(one)), "grain.seen: a lord who marches in another's army: his grain and what is coming to him stand on " + (of == "lord_gorbag" ? "a page of his own" : "his leader's page, with his name") + " (" + (p == null ? "no such page" : Lines(p)) + ")");
            }
            // the rivals know of the order: what they are told of their orders names it with its parts
            string repo = AppDomain.CurrentDomain.BaseDirectory;
            while (repo != null && !File.Exists(Path.Combine(repo, "agent", "warroom-system.template.md"))) repo = Path.GetDirectoryName(repo);
            string[] texts = Directory.GetFiles(Path.Combine(repo, "agent"), "warroom-*.template.md");
            string[] paragraphs = texts.SelectMany(f => File.ReadAllText(f).Replace("\r", "").Split('\n')).Where(l => l.Contains("grain") && l.Contains("amount") && l.Contains("target") && l.Contains("keep_days")).ToArray();
            Check(paragraphs.Length > 0, "grain.instructions: the rivals' instructions name the order, with whom, how much and the days it keeps (" + (paragraphs.Length > 0 ? paragraphs[0].Trim() : "in none of " + texts.Length + " files") + ")");
            string[] listed = Library.Text().Replace("\r", "").Split('\n').Where(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"\bgrain\b") && l.Contains("target") && l.Contains("amount") && l.Contains("keep_days")).ToArray();
            Check(listed.Length > 0, "grain.instructions: and so does the list of orders they get (tools.txt) (" + (listed.Length > 0 ? listed[0].Trim() : "nowhere") + ")");
            string all = string.Join("\n", pages.Where(p => p.Key != "lord_bolg").Select(p => p.Value));
            Check(!Number(all, 6641), "grain.seen: what is on its way to one stands on no other lord's or place's page as theirs");
        }
    }

    /// <summary>The gifts of grain in a domain that has the game's DLLs. Each line it returns is a check: "+" or "-", then its words; a blank first: a note.</summary>
    internal sealed class GrainGiftsBench : MarshalByRefObject
    {
        public override object InitializeLifetimeService() => null;
        public string[] Run(string dir, string[] only) { InstalledGame.Find(); return Checks(dir, only); }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static string[] Checks(string dir, string[] only)
        {
            var lines = new List<string>();
            try { new GrainGiftsUnit(dir, (ok, what) => lines.Add((ok ? "+" : "-") + what.Replace("\r\n", " | ").Replace("\n", " | ")), lines.Add) { Only = only }.Run(); }
            catch (Exception e) { lines.Add("-contract: the gifts of grain could be tried on the game's own types: " + e.ToString().Replace("\r\n", " | ")); }
            return lines.ToArray();
        }
    }

    internal sealed class GrainGiftsUnit : GrainWorld
    {
        public string[] Only = new string[0];
        private readonly Action<string> _note;
        public GrainGiftsUnit(string dir, Action<bool, string> check, Action<string> note) : base(dir, check) { _note = note; }

        public void Run()
        {
            Background.Start();
            foreach (var part in new (string Name, Action Do)[]
            {
                ("the game's own ways", TheGamesOwn), ("who gives and who gets", WhoGives), ("who can't get any", CantGet), ("who can't give any", CantGive), ("a load", ALoad), ("how much", HowMuch), ("food kept", FoodKept),
                ("days kept by an order", KeepDays), ("a look", ALook), ("how much, by chance", HowMuchByChance), ("the time", TheTime), ("no way", NoWay), ("there", There), ("wherever he is", WhereverHeIs),
                ("the giver meanwhile", TheGiverMeanwhile), ("turned round", TurnedRound), ("waiting for the giver", Waiting), ("the giver dead", GiverDead), ("two at once", TwoAtOnce), ("brings nothing", BringsNothing),
                ("my inventory open", MyInventoryOpen), ("no room", NoRoom), ("over a save", OverASave), ("another game", AnotherGame), ("the save's file", TheSavesFile), ("the file missing", TheFileMissing),
                ("the game's hour", TheGamesHour), ("the hourly copy", TheHourlyCopy), ("told to me", ToldToMe), ("the hour that is said", TheHourSaid), ("told in which realm", ToldInWhichRealm), ("told to an agent", ToldToAnAgent), ("wakes nobody", WakesNobody), ("the agents' order", TheOrder), ("the order refused", TheOrderRefused),
                ("the order's days", TheOrdersDays), ("shadow", Shadow), ("my grain and me", MyGrainAndMe), ("he keeps his order", HeKeepsHisOrder), ("then", ThenNext), ("out of an answer", OutOfAnAnswer), ("by chance", ByChance)
            })
            {
                if (Only.Length > 0 && !Only.Any(part.Name.Contains)) continue;
                var clock = Stopwatch.StartNew();
                var ruler = GrainOrder.ForRuler;
                try { Anew(); part.Do(); }
                catch (Exception e) { _check(false, "contract: " + part.Name + " could be walked to its end: " + e); }
                finally { GrainOrder.ForRuler = ruler; }
                _note("  (" + part.Name + ": " + clock.ElapsedMilliseconds + " ms)");
            }
        }

        private static bool None(string s) => string.IsNullOrWhiteSpace(s);

        /// <summary>A new world has nothing under way: with grain of the last one in it, no count here would mean anything, and some would never end.</summary>
        private new void Anew(double hour = Start)
        {
            base.Anew(hour);
            if (Loads.Count > 0) throw new InvalidOperationException("contract, Reset: grain of the game before is still under way: " + Loads.Count + " loads");
        }

        /// <summary>This grain can't be sent: every way to ask says so with a reason, and nothing moves or is told. atFault: the two can't have to do with each other, so Bar says it too.</summary>
        private void Refuses(string id, string what, Hero from, Hero to, int amount = 20, double keep = 0, bool atFault = true, string by = "agent")
        {
            int all = Everything, his = Grain(from), theirs = Grain(to), told = Told.Count;
            string before = ShownAll, bar = GrainGifts.Bar(from, to);
            GrainLook look = GrainGifts.Look(from, to, amount, keep);
            GrainLoad sent = Send(from, to, amount, keep, by, out string why);
            _check(None(bar) != atFault && !None(look.Refusal) && sent == null && !None(why) && Everything == all && Grain(from) == his && Grain(to) == theirs && ShownAll == before && Told.Count == told,
                   id + ": " + what + " (" + (bar ?? "no bar") + " | " + (look.Refusal ?? "a look allows it") + " | " + (why ?? "no reason") + "; " + Shown(sent) + ")");
        }

        /// <summary>This grain can be sent, and is: it has left the giver, nobody has it yet.</summary>
        private GrainLoad Sends(string id, string what, Hero from, Hero to, int amount = 20, double keep = 0, string by = "agent")
        {
            int all = Everything, his = Grain(from), theirs = Grain(to), count = Loads.Count;
            string bar = GrainGifts.Bar(from, to);
            GrainLook look = GrainGifts.Look(from, to, amount, keep);
            GrainLoad sent = Send(from, to, amount, keep, by, out string why);
            _check(bar == null && look.Refusal == null && sent != null && None(why) && sent.Amount == amount && Grain(from) == his - amount && Grain(to) == theirs && Loads.Count == count + 1 && Everything == all,
                   id + ": " + what + " (" + (bar ?? look.Refusal ?? why ?? Shown(sent)) + "; he has " + Grain(from) + " left of " + his + ")");
            return sent;
        }

        private void Filled(int each = 100) { foreach (Hero h in Everyone) if (h.PartyBelongedTo?.LeaderHero == h) SetGrain(h, each); }

        // ---------- who ----------

        private void TheGamesOwn()
        {
            // no map is loaded here, so the game's way-finder can't be asked: 30 and 40 apart are 50 as the crow flies
            double line = OwnWay(Me.PartyBelongedTo, Girion.PartyBelongedTo);
            _check(Math.Abs(line - 50) < 0.01, "grain.time: where the game can't be asked for its way, the straight line stands in for it (" + line + ", 50 wanted)");
            Put(Castle, "SiegeEvent", Bare<TaleWorlds.CampaignSystem.Siege.SiegeEvent>());
            _check(OwnSiege(Castle) && !OwnSiege(Town), "contract, for the checks: a place counts as besieged while the game has a siege there");
            Filled();
            _check(GrainGifts.Has(Me) == 100 && GrainGifts.Has(Girion) == 100, "contract, Has: the grain in the inventory of the party he leads (" + GrainGifts.Has(Me) + ")");
            SetFood(Me, Fish, 30);
            SetFood(Me, Sheep, 9);
            _check(GrainGifts.Has(Me) == 100, "contract, Has: other food isn't grain (" + GrainGifts.Has(Me) + ")");
            _check(GrainGifts.Has(Aide) == 0 && GrainGifts.Has(Idle) == 0, "contract, Has: none for one who rides in my party, and none for one without a party (" + GrainGifts.Has(Aide) + ", " + GrainGifts.Has(Idle) + ")");
        }

        private void WhoGives()
        {
            Filled(1000);
            Sends("grain.who-gives", "I send some to a lord of my realm by my own hand", Me, Girion, by: "hand");
            Sends("grain.who-gives", "and through my lieutenant", Me, Brand, by: "lieutenant");
            Sends("grain.who-gives", "an agent sends some from one of its lords to another", Gothmog, Shagrat);
            Sends("grain.to-whom", "to one of the giver's own clan", Girion, Son);
            Sends("grain.to-whom", "to one of my own clan", Me, Cousin, by: "hand");
            Sends("grain.to-whom", "to a lord whose clan is hired for pay", Me, Hired, by: "hand");
            Sends("grain.to-whom", "and from one", Hired, Brand);
            Enters(Brand, Town);
            Sends("grain.to-whom", "to one inside a town that nobody besieges", Me, Brand, by: "hand");
            Enters(Me, Castle);
            Sends("grain.not-out-of-a-siege", "from one inside a castle that nobody besieges", Me, Girion, by: "hand");
            Leaves(Me);
            Enters(Son, Village);
            Sends("grain.to-whom", "to one in a village", Me, Son, by: "hand");
            Besieged.Add(Theirs);
            Camps(Girion, Theirs);
            Sends("grain.to-whom", "to one in the siege camp before a castle: he isn't inside", Me, Girion, by: "hand");
            Sends("grain.not-out-of-a-siege", "and from one in the camp", Girion, Brand);
            Besieged.Add(Castle);
            Sends("grain.to-whom", "to one on the map while another castle of ours is besieged", Me, Cousin, by: "hand");
        }

        /// <summary>Every state in which a lord can't be sent grain, or given it when it is there.</summary>
        private (string What, Action<Hero> Befalls)[] Lost => new (string, Action<Hero>)[]
        {
            ("a prisoner", Captured),
            ("a lord without a party", LosesParty),
            ("a lord inside a besieged castle", h => { Enters(h, Castle); Besieged.Add(Castle); }),
            ("a lord inside a besieged town", h => { Enters(h, Town); Besieged.Add(Town); }),
            ("a dead lord", Dies),
            ("a lord who has gone over to another realm", h => Joins(h.Clan, Mordor)),
            ("a lord who serves no realm any more", h => Joins(h.Clan, null)),
            ("one who rides in another's party", h => { LosesParty(h); Put(h, "_partyBelongedTo", Cousin.PartyBelongedTo); })
        };

        private void CantGet()
        {
            var why = new List<string>();
            foreach (var x in Lost)
            {
                Anew();
                Filled();
                x.Befalls(Brand);
                Refuses(x.What.Contains("realm") ? "grain.who-gives" : "grain.to-whom", "none can be sent to " + x.What, Girion, Brand);
                Refuses(x.What.Contains("realm") ? "grain.who-gives" : "grain.to-whom", "none by my own hand to " + x.What, Me, Brand, by: "hand");
                why.Add(Reason(GrainGifts.Bar(Girion, Brand)));
            }
            _check(new[] { 0, 1, 2, 5 }.Select(i => why[i]).Distinct().Count() == 4, "contract, Bar: it says why: a prisoner, no party, a besieged place and another realm are four different reasons (" + string.Join(" | ", why) + ")");
            Anew();
            Filled();
            Refuses("grain.who-gives", "none to a lord of another realm", Me, Gothmog, by: "hand");
            Refuses("grain.who-gives", "none to one who only rides with me", Me, Aide, by: "hand");
            Refuses("grain.to-whom", "none to a lord who sits at home", Girion, Idle);
            Refuses("grain.any-lord", "nobody sends any to himself", Girion, Girion);
            Refuses("grain.any-lord", "nor do I", Me, Me, by: "hand");
            // free of it again, he can be sent some
            Captured(Brand);
            Freed(Brand);
            Sends("grain.to-whom", "once he is free and leads a party again he can be sent some", Girion, Brand);
            Enters(Son, Castle);
            Besieged.Add(Castle);
            Besieged.Clear();
            Sends("grain.to-whom", "and once the siege is over", Girion, Son);
        }

        private void CantGive()
        {
            foreach (var x in Lost.Where(l => !l.What.Contains("realm")))
            {
                Anew();
                Filled();
                x.Befalls(Girion);
                Refuses("grain.not-out-of-a-siege", x.What + " can't send any", Girion, Brand);
            }
            Anew();
            Filled();
            Enters(Me, Castle);
            Besieged.Add(Castle);
            Refuses("grain.not-out-of-a-siege", "nor can I out of a besieged castle, by my own hand", Me, Brand, by: "hand");
            Enters(Brand, Castle);
            Refuses("grain.not-out-of-a-siege", "nor to one inside with me", Me, Brand, by: "hand");
            Anew();
            Filled();
            MobileParty mine = Me.PartyBelongedTo;
            Captured(Me);
            Refuses("grain.not-out-of-a-siege", "nor can I as a prisoner", Me, Brand, by: "hand");
            // taken, but the party still under his name for a moment: he is a prisoner all the same
            Anew();
            Filled();
            Put(Girion, "_heroState", Hero.CharacterStates.Prisoner);
            Refuses("grain.not-out-of-a-siege", "a prisoner can't send any, though a party still goes by his name", Girion, Brand);
            Refuses("grain.to-whom", "nor be sent any", Brand, Girion);
            Anew();
            Filled();
            Refuses("grain.who-gives", "a lord of another realm sends me none", Gothmog, Me);
        }

        private void ALoad()
        {
            Filled();
            Way = (a, b) => 57.5;   // 23 hours
            GrainLoad l = Send(Me, Girion, 41, 0, "hand", out _), t = Send(Me, Girion, 3, 0, "lieutenant", out _), o = Send(Gothmog, Shagrat, 5, 0, "agent", out _);
            _check(l != null && l.Giver == "main_hero" && l.Lord == "lord_girion" && l.GiverName == "Aragorn" && l.LordName == "Girion" && l.Realm == "player_k" && l.Amount == 41 && Near(l.SentAt, Start) && Near(l.DueAt, Start + 23) && Near(l.ArrivesAt, Start + 23) && !l.Back && l.Mine && l.By == "hand",
                   "contract, GrainLoad: it says who sent it to whom, the realm, how much, when it left and when it is there (" + Shown(l) + ", " + l?.GiverName + ", " + l?.LordName + ")");
            _check(t != null && t.Mine && t.By == "lieutenant" && o != null && !o.Mine && o.By == "agent" && o.Realm == "mordor", "contract, GrainLoad: whose it was and by whom it was sent (" + Shown(t) + "; " + Shown(o) + ")");
            _check(Loads.Select(x => x.Id).Distinct().Count() == 3 && Loads.Count == 3, "contract, GrainLoad: every load has a number of its own (" + ShownAll + ")");
            _check(Grain(Me) == 56 && Grain(Gothmog) == 95 && Grain(Girion) == 100, "grain.at-once: it has left the giver's inventory at that moment, and the lord hasn't got it yet (" + Grain(Me) + ", " + Grain(Gothmog) + ", " + Grain(Girion) + ")");
        }

        // ---------- how much ----------

        private void HowMuch()
        {
            SetGrain(Girion, 100);
            foreach (int wrong in new[] { 0, -1, -40, int.MinValue }) Refuses("grain.at-once", "an amount of " + wrong + " sends nothing and makes nothing", Girion, Brand, wrong, atFault: false);
            foreach (int more in new[] { 101, 100000, int.MaxValue }) Refuses("grain.not-smaller", more + " of 100 can't be sent, and no smaller amount goes instead", Girion, Brand, more, atFault: false);
            Send(Girion, Brand, 137, 0, "agent", out string why);
            _check(Has(why, 100), "grain.not-smaller: the refusal says how much he has (" + why + ")");
            Sends("grain.at-once", "all of it can go when nothing is held back", Girion, Brand, 100);
            Refuses("grain.not-smaller", "he has none left then", Girion, Brand, 1, atFault: !None(GrainGifts.Bar(Girion, Brand)));   // whether that already bars him is left open
            SetGrain(Girion, 1);
            Sends("grain.at-once", "one single sack", Girion, Brand, 1);
            Refuses("grain.not-smaller", "none can come from an empty inventory", Son, Brand, 1, atFault: !None(GrainGifts.Bar(Son, Brand)));
            // what he hasn't got in grain doesn't come out of his other food
            SetGrain(Son, 10);
            SetFood(Son, Fish, 500);
            Refuses("grain.not-smaller", "11 of 10, with 500 fish beside it", Son, Brand, 11, atFault: false);
            Sends("grain.at-once", "the 10 go, the fish stay", Son, Brand, 10);
            _check(Bags(Son).GetItemNumber(Fish) == 500 && Grain(Son) == 0, "grain.at-once: only grain leaves the inventory (" + Bags(Son).GetItemNumber(Fish) + " fish)");
            // whatever else is in it, and wherever the grain lies among it, before and after
            Anew();
            foreach (Hero h in new[] { Son, Brand }) { SetFood(h, Fish, 50); SetGrain(h, 10); SetFood(h, Sheep, 7); }
            Send(Son, Brand, 4);
            Until(Start + 20);
            string Bag(Hero h) => Grain(h) + " grain, " + Bags(h).GetItemNumber(Fish) + " fish, " + Bags(h).GetItemNumber(Sheep) + " sheep";
            _check(Bag(Son) == "6 grain, 50 fish, 7 sheep" && Bag(Brand) == "14 grain, 50 fish, 7 sheep", "grain.arrives: with fish and sheep in both inventories only grain leaves the one and comes into the other (" + Bag(Son) + "; " + Bag(Brand) + ")");
        }

        /// <summary>At this amount and not one more: of so much, with so many days kept, exactly this many can go.</summary>
        private void Limit(string what, int most, double keep, Hero h = null)
        {
            Hero from = h ?? Girion;
            int has = Grain(from);
            GrainLook look = GrainGifts.Look(from, Brand, Math.Max(1, most), keep);
            GrainLoad over = Send(from, Brand, most + 1, keep, "agent", out string why);
            bool after = Grain(from) == has;
            GrainLoad all = most > 0 ? Send(from, Brand, most, keep, "agent", out _) : null;
            _check(look.Has == has && look.CanSend == most && over == null && after && (most == 0 || (all != null && Grain(from) == has - most)) && Has(why, has) && (Has(why, most) || most == 0 && Regex_(why, @"\b(none|nothing|no grain|not any|not one)\b")),
                   "grain.keeps-food: " + what + ": " + most + " of " + has + " can go and not one more, and the refusal says both (" + look.Has + ", " + look.CanSend + "; " + why + "; " + Shown(all) + ")");
        }

        private void FoodKept()
        {
            SetGrain(Girion, 100);
            Limit("he eats 10 a day and keeps 3 days", 70, 3);
            Anew(); SetGrain(Girion, 100); SetFood(Girion, Fish, 12);
            Limit("12 fish are food too", 82, 3);
            Anew(); SetGrain(Girion, 100); SetFood(Girion, Fish, 30);
            Limit("30 fish are his three days: all the grain can go", 100, 3);
            Anew(); SetGrain(Girion, 100); SetFood(Girion, Fish, 400);
            Limit("he never sends more grain than he has, however many fish", 100, 3);
            Anew(); SetGrain(Girion, 100); SetFood(Girion, Sheep, 6);
            Limit("a sheep is meat for two, as the game counts his food", 82, 3);
            Anew(); SetGrain(Girion, 100); Eats[Girion] = 7.25;
            Limit("7.25 a day are 21.75 in three days, so 22 sacks stay", 78, 3);
            Anew(); SetGrain(Girion, 30);
            Limit("just his three days", 0, 3);
            Anew(); SetGrain(Girion, 12);
            Limit("less than his three days", 0, 3);
            Anew(); SetGrain(Girion, 31);
            Limit("one more than that", 1, 3);
            Anew(); SetGrain(Girion, 100);
            Limit("he keeps half a day", 95, 0.5);
            Anew(); SetGrain(Girion, 100);
            Limit("he keeps 30 days and has 10", 0, 30);
            Anew(); SetGrain(Girion, 100); Eats[Girion] = 0;
            GrainLook idle = GrainGifts.Look(Girion, Brand, 100, 3);
            _check(idle.Refusal == null && idle.CanSend == 100 && double.IsPositiveInfinity(idle.GiverDays), "grain.keeps-food: one who eats nothing can send it all, and his food lasts for ever (" + (idle.Refusal ?? "allowed") + ", " + idle.GiverDays + ")");
            Anew(); SetGrain(Me, 100); Eats[Me] = 50;
            Sends("grain.keeps-food", "what I send by my own hand isn't held back: 100 of 100, though I eat 50 a day", Me, Brand, 100, 0, "hand");
            Anew(); SetGrain(Me, 100); Eats[Me] = 50;
            Refuses("grain.keeps-food", "through my lieutenant, with three days kept, none of it can go", Me, Brand, 1, 3, false, "lieutenant");
            // whose food counts
            Anew(); SetGrain(Girion, 100); Eats[Brand] = 1000; SetFood(Brand, Fish, 5000);
            Limit("what the lord who gets it eats and has doesn't matter", 70, 3);
        }

        private void KeepDays()
        {
            foreach (var x in new (double? Asked, double Kept, bool Said)[] { (null, 3, false), (3, 3, false), (0, 0, false), (30, 30, false), (12.5, 12.5, false), (30.5, 30, true), (50, 30, true), (1e9, 30, true), (-0.5, 0, true), (-2, 0, true) })
            {
                double kept = GrainGifts.Keep(x.Asked, out string note);
                _check(Near(kept, x.Kept) && None(note) != x.Said && (!x.Said || Has(note, (int)x.Kept)), "grain.keep-days: " + (x.Asked?.ToString(CultureInfo.InvariantCulture) ?? "no number") + " named: " + x.Kept + " days are kept" + (x.Said ? ", and it is said" : ", nothing to say")
                       + " (" + kept.ToString(CultureInfo.InvariantCulture) + ", " + (note ?? "no note") + ")");
            }
        }

        private void ALook()
        {
            SetGrain(Girion, 100);
            SetGrain(Brand, 40);
            SetFood(Brand, Fish, 20);
            Eats[Brand] = 20;
            Room[Brand] = 405;   // a sack weighs 10
            Send(Me, Brand, 1);   // refused: I have none
            SetGrain(Me, 50);
            SetGrain(Son, 50);
            Way = (a, b) => 40;
            Send(Me, Brand, 11);
            Send(Son, Brand, 7);
            Send(Son, Cousin, 5);
            Way = (a, b) => 57.5;
            int all = Everything;
            string before = ShownAll;
            GrainLook l = GrainGifts.Look(Girion, Brand, 60, 3);
            _check(l.Refusal == null && l.Has == 100 && l.CanSend == 70 && Near(l.GiverDays, 4), "contract, GrainLook: what he has, what can go, and how long his food lasts after it: 40 at 10 a day (" + l.Has + ", " + l.CanSend + ", " + l.GiverDays + " days)");
            _check(Near(l.Hours, 23) && Near(l.ArrivesAt, Start + 23), "contract, GrainLook: how long the way takes, and the hour it is there (" + l.Hours + ", " + l.ArrivesAt + ")");
            _check(Near(l.LordDays, 3) && Near(l.LordDaysAfter, 6), "contract, GrainLook: how long the lord's food lasts now, all of it counted, and with this amount more (" + l.LordDays + ", " + l.LordDaysAfter + ")");
            _check(Near(Math.Floor(N(l.LordRoom)), 40), "contract, GrainLook: he can carry 405 more, and a sack weighs 10: 40 sacks (" + l.LordRoom + ")");
            _check(l.Coming == 18, "contract, GrainLook: what others have sent him already, 11 and 7, and not what goes to another (" + l.Coming + ")");
            _check(Everything == all && Grain(Girion) == 100 && Grain(Brand) == 40 && ShownAll == before && Told.Count(t => t.Text.Contains("60")) == 0, "contract, Look: it moves nothing (" + ShownAll + ")");
            GrainLook much = GrainGifts.Look(Girion, Brand, 500, 3), none = GrainGifts.Look(Girion, Brand, 0, 3);
            foreach (GrainLook r in new[] { much, none })
                _check(!None(r.Refusal) && r.Has == 100 && r.CanSend == 70 && Near(r.LordDays, 3) && Near(Math.Floor(N(r.LordRoom)), 40) && r.Coming == 18,
                       "contract, GrainLook: with a refusal too it says what he has, what can go, the lord's days, his room and what is coming (" + r.Refusal + "; " + r.Has + ", " + r.CanSend + ", " + r.LordDays + ", " + r.LordRoom + ", " + r.Coming + ")");
            Room[Brand] = -80;
            _check(Near(N(GrainGifts.Look(Girion, Brand, 60, 3).LordRoom), 0), "contract, GrainLook: overloaded as he is he can carry no more, not less than nothing (" + GrainGifts.Look(Girion, Brand, 60, 3).LordRoom + ")");
            Way = (a, b) => 51;
            GrainLook odd = GrainGifts.Look(Girion, Brand, 60, 3);
            _check(Near(odd.Hours, 20.4) && Near(odd.ArrivesAt, Start + 21), "grain.full-hour: a way of 20 hours and 24 minutes: the look names the full hour at which it is there (" + odd.Hours + ", " + odd.ArrivesAt + ")");
            Way = (a, b) => 57.5;
            // a load that turned round isn't on its way to him any more, nor to its giver as a gift
            Until(Start + 15);
            Captured(Brand);
            Until(Start + 16);   // the two from before are due now
            Freed(Brand);
            _check(Loads.Count(x => x.Back) == 2 && GrainGifts.Look(Girion, Brand, 10, 0).Coming == 0 && GrainGifts.Look(Girion, Son, 10, 0).Coming == 0, "grain.seen: grain that turned round isn't on its way to him any more, and his own on its way back isn't counted for its giver ("
                   + ShownAll + "; " + GrainGifts.Look(Girion, Brand, 10, 0).Coming + ", " + GrainGifts.Look(Girion, Son, 10, 0).Coming + ")");
            // sending asks everything anew
            Anew();
            SetGrain(Girion, 100);
            bool could = GrainGifts.Look(Girion, Brand, 60, 0).Refusal == null;
            SetGrain(Girion, 59);
            Refuses("contract, Send", "a look allowed 60, but he has 59 by now", Girion, Brand, 60, atFault: false);
            SetGrain(Girion, 100);
            could &= GrainGifts.Look(Girion, Brand, 60, 0).Refusal == null;
            Enters(Brand, Castle);
            Besieged.Add(Castle);
            Refuses("contract, Send", "a look allowed it, but the lord is besieged by now", Girion, Brand, 60);
            _check(could, "contract, Look: both looks had allowed it");
        }

        private void HowMuchByChance()
        {
            var r = new Random(3012);
            double[] eats = { 0, 0.25, 0.5, 1, 1.25, 2.5, 4, 7.75, 10, 13.5, 40 };
            string wrong = null;
            int tried = 0, none = 0;
            for (int i = 0; i < 400 && wrong == null; i++)
            {
                if (i % 40 == 0) Anew();
                int grain = r.Next(3) == 0 ? r.Next(0, 8) : r.Next(0, 400), fish = r.Next(3) == 0 ? r.Next(0, 90) : 0, sheep = r.Next(4) == 0 ? r.Next(0, 12) : 0;
                double keep = r.Next(5) == 0 ? 0 : r.Next(0, 61) / 2.0, eat = eats[r.Next(eats.Length)];
                SetGrain(Girion, grain); SetFood(Girion, Fish, fish); SetFood(Girion, Sheep, sheep);
                Eats[Girion] = eat;
                int most = 0;
                for (int n = 1; n <= grain; n++) if (eat == 0 || grain + fish + 2 * sheep - n >= keep * eat) most = n;
                GrainLook look = GrainGifts.Look(Girion, Brand, Math.Max(1, most), keep);
                bool okay = look.CanSend == most && look.Has == grain && (most == 0 ? look.Refusal != null : look.Refusal == null) && GrainGifts.Look(Girion, Brand, most + 1, keep).Refusal != null;
                if (okay && most > 0 && eat > 0) okay = Near(look.GiverDays, (grain + fish + 2 * sheep - most) / eat);
                tried++;
                if (most == 0) none++;
                if (!okay) wrong = grain + " grain, " + fish + " fish, " + sheep + " sheep, " + eat + " a day, " + keep + " days kept: " + most + " expected, " + look.CanSend + " found, " + look.GiverDays + " days, " + (look.Refusal ?? "allowed");
            }
            _check(wrong == null && tried == 400, "grain.keeps-food: 400 inventories made by chance: always the largest amount that leaves him his days, and never one more (" + (wrong ?? none + " of them could spare none") + ")");
        }

        // ---------- the way and its time ----------

        private void TheTime()
        {
            foreach (var x in new[] { (Way: 50.0, Hours: 20.0), (Way: 57.5, Hours: 23.0), (Way: 2.5, Hours: 1.0), (Way: 1.0, Hours: 0.4), (Way: 600.0, Hours: 240.0) })
            {
                Anew();
                Filled();
                Way = (a, b) => x.Way;
                GrainLoad l = Send(Girion, Brand, 20);
                _check(l != null && Near(l.DueAt - Start, x.Hours) && Near(l.ArrivesAt - Start, Math.Ceiling(x.Hours)), "grain.time: at speed 3.0 a way of " + x.Way + " takes " + x.Hours + " hours, and it is there at the full hour after it (" + (l?.DueAt - Start) + ", " + (l?.ArrivesAt - Start) + ")");
            }
            Anew();
            Filled();
            // the way over the map, between the two as they stand
            WaysAsked.Clear();
            Way = (a, b) => a == Girion.PartyBelongedTo && b == Brand.PartyBelongedTo ? 75 : 5000;
            GrainLoad by = Send(Girion, Brand, 20);
            _check(by != null && Near(by.ArrivesAt - Start, 30) && WaysAsked.Count > 0 && WaysAsked.All(w => w == "p_girion > p_brand"), "grain.time: the way is the game's, from the giver to the lord, not the straight line of 36 between them (" + Shown(by) + "; " + string.Join(", ", WaysAsked.Distinct()) + ")");
            WaysAsked.Clear();
            for (int i = 0; i < 20; i++) GrainGifts.Bar(Girion, Brand);
            _check(WaysAsked.Count == 0, "contract, Bar: it looks for no way (" + WaysAsked.Count + ")");
            // its hour is fixed: they ride on, the way grows, and nothing changes
            Way = (a, b) => 5000;
            Put(Brand.PartyBelongedTo, "_position", new TaleWorlds.CampaignSystem.CampaignVec2(new TaleWorlds.Library.Vec2(900, 900), true));
            Put(Girion.PartyBelongedTo, "_position", new TaleWorlds.CampaignSystem.CampaignVec2(new TaleWorlds.Library.Vec2(5, 5), true));
            int had = Grain(Brand);
            Until(Start + 29);
            bool notYet = Grain(Brand) == had && Loads.Count == 1 && Near(Loads[0].ArrivesAt, Start + 30);
            Until(Start + 30);
            _check(notYet && Grain(Brand) == had + 20 && Loads.Count == 0, "grain.time: its hour is fixed when it is sent, wherever the two go (" + Grain(Brand) + "; " + ShownAll + ")");
            // by day and by night alike
            var hours = new List<double>();
            for (int h = 0; h < 24; h += 3)
            {
                Anew(Start + h);
                Filled();
                hours.Add(Send(Girion, Brand, 1).ArrivesAt - Now);
            }
            _check(hours.All(h => Near(h, 20)), "grain.time: the same by day and by night (" + string.Join(", ", hours.Select(h => h.ToString("0.##"))) + ")");
        }

        private void NoWay()
        {
            Filled();
            Way = (a, b) => double.NaN;
            int all = Everything;
            GrainLook look = GrainGifts.Look(Girion, Brand, 20, 0);
            Refuses("grain.no-way", "where the game finds no way over land nothing is sent", Girion, Brand, 20, 0, false);
            _check(double.IsNaN(look.Hours) && double.IsNaN(look.ArrivesAt) && look.Has == 100 && look.CanSend == 100, "contract, GrainLook: no way found: no hours and no hour, the rest is filled in (" + look.Hours + ", " + look.ArrivesAt + ", " + look.Has + ")");
            Refuses("grain.no-way", "by my own hand neither", Me, Brand, 20, 0, false, "hand");
            Way = (a, b) => b == Brand.PartyBelongedTo ? double.NaN : 50;
            Sends("grain.no-way", "to another lord, whom a way leads to, it goes", Girion, Son);
            _check(Everything == all, "grain.no-way: nothing got lost by it (" + Everything + " of " + all + ")");
        }

        // ---------- there ----------

        private void There()
        {
            Filled();
            Send(Girion, Brand, 37);
            Until(Start + 19);
            bool before = Grain(Brand) == 100 && Loads.Count == 1;
            Until(Start + 20);
            bool there = Grain(Brand) == 137 && Loads.Count == 0;
            GrainGifts.Hour(Start + 20);
            Until(Start + 200);
            _check(before && there, "grain.arrives: at its hour it is in the lord's inventory, not an hour before (" + before + ", " + Grain(Brand) + ")");
            _check(Grain(Brand) == 137 && Grain(Girion) == 63 && Loads.Count == 0, "grain.arrives: and once only, also when the same hour is called twice (" + Grain(Brand) + ", " + Grain(Girion) + ")");
            // between two full hours
            Anew(Start + 0.4);
            Filled();
            GrainLoad l = Send(Girion, Brand, 37);
            bool exact = Near(l.DueAt, Start + 20.4) && Near(l.ArrivesAt, Start + 21);
            Until(Start + 20);
            before = Grain(Brand) == 100;
            Until(Start + 21);
            _check(exact && before && Grain(Brand) == 137, "grain.arrives: due at 24 minutes past, it is there at the next full hour and not before it is due (" + l.DueAt + ", " + l.ArrivesAt + "; " + before + ", " + Grain(Brand) + ")");
            // sent after the hour was called, to one at the same spot
            Anew();
            Filled();
            Until(Start + 1);
            Way = (a, b) => 0;
            GrainLoad here = Send(Girion, Brand, 37);
            Until(Start + 2);
            _check(here != null && Near(here.DueAt, Start + 1) && Grain(Brand) == 137 && Loads.Count == 0, "grain.arrives: to one who stands beside him it is there at the next full hour (" + Shown(here) + ", " + Grain(Brand) + ")");
            // hours that were never called are made up for
            Anew();
            Filled();
            Send(Girion, Brand, 37);
            At(Start + 33);
            GrainGifts.Hour(Start + 33);
            _check(Grain(Brand) == 137 && Loads.Count == 0, "contract, Hour: what fell due before that hour is given too (" + Grain(Brand) + ")");
        }

        private void WhereverHeIs()
        {
            void Case(string what, Action change, Func<int> got = null)
            {
                Anew();
                Filled();
                Send(Girion, Brand, 37);
                Until(Start + 10);
                change();
                int had = got?.Invoke() ?? Grain(Brand);
                Until(Start + 20);
                _check((got?.Invoke() ?? Grain(Brand)) == had + 37 && Loads.Count == 0, "grain.arrives: " + what + ": it is given to him (" + Grain(Brand) + " after " + had + "; " + ShownAll + ")");
            }
            Case("he has ridden far away and no way leads there any more", () => Way = (a, b) => double.NaN);
            Case("he is inside a town of ours by then", () => Enters(Brand, Town));
            Case("he lies in a siege camp", () => { Besieged.Add(Theirs); Camps(Brand, Theirs); });
            Case("he can't carry any more", () => Room[Brand] = -500);
            Case("his castle was besieged and is free again", () => { Enters(Brand, Castle); Besieged.Add(Castle); Until(Start + 15); Besieged.Clear(); });
            Case("he was taken and leads a new party by then", () => { Captured(Brand); Until(Start + 15); Freed(Brand); });
            Case("he changed sides and came back before it was there", () => { Joins(Brand.Clan, Mordor); Until(Start + 15); Joins(Brand.Clan, My); });
            Case("my inventory is open at that moment", () => InventoryOpen = true);
        }

        private void TheGiverMeanwhile()
        {
            foreach (var x in Lost)
            {
                Anew();
                Filled();
                Send(Girion, Brand, 37);
                Until(Start + 10);
                x.Befalls(Girion);
                Until(Start + 20);
                _check(Grain(Brand) == 137 && Loads.Count == 0 && !Told.Any(t => t.Kind == "grain_turned" || t.Kind == "grain_lost"), "grain.arrives: the giver is by then " + x.What + ": that doesn't matter, the lord has his grain (" + Grain(Brand) + "; " + ShownAll + ")");
            }
        }

        // ---------- turned round ----------

        private void TurnedRound()
        {
            var why = new List<string>();
            foreach (var x in Lost)
            {
                Anew();
                Filled();
                GrainLoad l = Send(Girion, Brand, 37);
                Until(Start + 19);
                x.Befalls(Brand);
                int had = Grain(Brand);
                Until(Start + 20);
                bool turned = Loads.Count == 1 && Loads[0].Back && Loads[0].Amount == 37 && Near(Loads[0].ArrivesAt, Start + 40) && Loads[0].Id == l.Id && Grain(Brand) == had && Grain(Girion) == 63;
                string shown = ShownAll;
                why.Add(Reason(Told.FirstOrDefault(t => t.Kind == "grain_turned")?.Text));
                Until(Start + 39);
                bool waits = Grain(Girion) == 63 && Loads.Count == 1;
                Until(Start + 40);
                _check(turned && waits && Grain(Girion) == 100 && Loads.Count == 0, "grain.turns-back: " + x.What + " can't be given it: it turns round and is back with its giver after the same time once more (" + shown + "; then " + Grain(Girion) + ")");
            }
            _check(new[] { 0, 1, 2, 5 }.Select(i => why[i]).Distinct().Count() == 4 && why.All(w => w.Length > 0), "grain.i-am-told: what is told of it says why it turned round (" + string.Join(" | ", why) + ")");
            // both have gone over together: he doesn't belong to the realm it was sent in any more
            Anew();
            Filled();
            Send(Girion, Son, 37);
            Joins(Girion.Clan, Mordor);
            Until(Start + 20);
            bool round = Loads.Count == 1 && Loads[0].Back && Grain(Son) == 100;
            Until(Start + 40);
            _check(round && Grain(Girion) == 100, "grain.turns-back: giver and lord have both gone over to another realm: it turns round, and its giver has it back there (" + Grain(Son) + ", " + Grain(Girion) + ")");
            // free again before it is back: it goes home all the same
            Anew();
            Filled();
            Send(Girion, Brand, 37);
            Enters(Brand, Castle);
            Besieged.Add(Castle);
            Until(Start + 21);
            Besieged.Clear();
            Until(Start + 39);
            bool stays = Grain(Brand) == 100 && Loads.Count == 1 && Loads[0].Back;
            Until(Start + 60);
            _check(stays && Grain(Brand) == 100 && Grain(Girion) == 100 && Loads.Count == 0, "grain.turns-back: once it has turned round it goes home, though the siege ends an hour later (" + Grain(Brand) + ", " + Grain(Girion) + ")");
            // counted from the hour it was due
            Anew(Start + 0.4);
            Filled();
            Send(Girion, Brand, 37);
            Captured(Brand);
            Until(Start + 40);
            bool early = Grain(Girion) == 63;
            double due = Loads.Count == 1 ? Loads[0].DueAt : double.NaN, full = Loads.Count == 1 ? Loads[0].ArrivesAt : double.NaN;
            Until(Start + 41);
            _check(early && Near(due, Start + 40.4) && Near(full, Start + 41) && Grain(Girion) == 100, "grain.turns-back: the way back counts from the hour it was due, 20:24, so it is back at 40:24, that is at the full hour after it (" + (due - Start) + "; " + early + ", " + Grain(Girion) + ")");
            // a way of 20 hours and 24 minutes, sent at a full hour: there at 21, and back after 40:48, not after twice 21
            Anew();
            Filled();
            Way = (a, b) => 51;
            Send(Girion, Brand, 37);
            Until(Start + 20);
            Captured(Brand);
            Until(Start + 40);
            early = Grain(Girion) == 63 && Loads.Count == 1;
            Until(Start + 41);
            _check(early && Grain(Girion) == 100, "grain.turns-back: a way of 20:24 there and as much back: it is back at the full hour after 40:48 (" + early + ", " + Grain(Girion) + ")");
            // mine
            Anew();
            Filled();
            Send(Me, Brand, 37, 0, "hand", out _);
            Dies(Brand);
            Until(Start + 40);
            _check(Grain(Me) == 100 && Loads.Count == 0, "grain.turns-back: my own comes back to me (" + Grain(Me) + ")");
        }

        /// <summary>What keeps a giver from having his grain back, and how it ends.</summary>
        private (string What, Action<Hero> Befalls, Action<Hero> Ends)[] Away => new (string, Action<Hero>, Action<Hero>)[]
        {
            ("a prisoner", Captured, Freed),
            ("without a party", LosesParty, h => Raises(h)),
            ("inside a besieged castle", h => { Enters(h, Castle); Besieged.Add(Castle); }, h => Besieged.Clear()),
            ("inside a besieged town", h => { Enters(h, Town); Besieged.Add(Town); }, Leaves),
            ("riding in another's party", h => { LosesParty(h); Put(h, "_partyBelongedTo", Cousin.PartyBelongedTo); }, h => Raises(h))
        };

        private void Waiting()
        {
            foreach (Hero of in new[] { null, (Hero)Me })
                foreach (var x in Away)
                {
                    bool mine = of != null;
                    if (mine && x.What.StartsWith("riding", StringComparison.Ordinal)) continue;
                    Anew();
                    Filled();
                    Hero giver = mine ? Me : Girion;
                    Send(giver, Brand, 37, 0, mine ? "hand" : "agent", out _);
                    Dies(Brand);
                    Until(Start + 30);
                    x.Befalls(giver);
                    Until(Start + 47);
                    bool waits = Loads.Count == 1 && Loads[0].Back && Loads[0].Amount == 37 && !Told.Any(t => t.Kind == "grain_back" || t.Kind == "grain_lost");
                    string shown = ShownAll;
                    if (mine && !x.What.StartsWith("inside", StringComparison.Ordinal)) Freed(giver); else x.Ends(giver);
                    int had = Grain(giver);
                    Until(Start + 48);
                    _check(waits && Grain(giver) == had + 37 && Loads.Count == 0 && Told.Count(t => t.Kind == "grain_back") == 1, "grain.back-waits: " + (mine ? "I am " : "the giver is ") + x.What + " when it is back: it waits, and is " + (mine ? "mine" : "his") + " as soon as that ends ("
                           + shown + "; then " + Grain(giver) + " after " + had + ")");
                }
            // one thing after the other
            Anew();
            Filled();
            Send(Girion, Brand, 37);
            Captured(Brand);
            Captured(Girion);
            Until(Start + 45);
            Freed(Girion);
            Enters(Girion, Castle);
            Besieged.Add(Castle);
            Until(Start + 50);
            bool still = Loads.Count == 1 && Grain(Girion) == 0;
            Leaves(Girion);
            Until(Start + 51);
            _check(still && Grain(Girion) == 37, "grain.back-waits: free, but shut in a siege at once: it goes on waiting until he is out of that too (" + still + ", " + Grain(Girion) + ")");
            // what others hold him for doesn't matter: he serves another realm
            Anew();
            Filled();
            Send(Girion, Brand, 37);
            Captured(Brand);
            Until(Start + 30);
            Joins(Girion.Clan, Mordor);
            Until(Start + 40);
            _check(Grain(Girion) == 100 && Loads.Count == 0, "grain.turns-back: he has it back also if he serves another realm by then (" + Grain(Girion) + ")");
        }

        private void GiverDead()
        {
            // the giver dies at three moments: on the way there, on the way back, while it waits
            foreach (int at in new[] { 5, 25, 45 })
            {
                Anew();
                Filled();
                Send(Son, Brand, 37);
                Captured(Brand);
                if (at == 45) { Until(Start + 30); Captured(Son); }
                Until(Start + at);
                Dies(Son);
                Until(Start + at - at % 5 + 5);
                Until(Start + 46);
                _check(Grain(Girion) == 137 && Loads.Count == 0 && !Told.Any(t => t.Kind == "grain_lost"), "grain.back-waits: the giver dies " + (at == 5 ? "while it is on its way" : at == 25 ? "while it comes back" : "while it waits for him") + ": it goes to the head of his clan (" + Grain(Girion) + "; " + ShownAll + ")");
            }
            // to him in the same way: it waits for the head too
            foreach (var x in Away)
            {
                Anew();
                Filled();
                Send(Son, Brand, 37);
                Dies(Brand);
                Dies(Son);
                x.Befalls(Girion);
                Until(Start + 47);
                bool waits = Loads.Count == 1;
                x.Ends(Girion);
                int had = Grain(Girion);
                Until(Start + 48);
                _check(waits && Grain(Girion) == had + 37 && Loads.Count == 0, "grain.back-waits: the giver is dead and the head of his clan " + x.What + ": it waits for him in the same way (" + waits + ", " + Grain(Girion) + " after " + had + ")");
            }
            // the head was the giver himself, and another took his place
            Anew();
            Filled();
            Send(Girion, Brand, 37);
            Dies(Brand);
            Dies(Girion);
            Heads(Girion.Clan, Son);
            Until(Start + 40);
            _check(Grain(Son) == 137 && Loads.Count == 0, "grain.back-waits: the giver headed his clan himself: his successor gets it (" + Grain(Son) + ")");
            // to me, for one of my own clan
            Anew();
            Filled();
            Send(Cousin, Brand, 37);
            Dies(Brand);
            Dies(Cousin);
            Until(Start + 40);
            _check(Grain(Me) == 137, "grain.back-waits: of my own clan I am the head (" + Grain(Me) + ")");
            // nobody left
            foreach (string head in new[] { "none", "himself, dead", "another, dead too" })
            {
                Anew();
                Filled();
                int all = Everything;
                Send(Girion, Brand, 37);
                Dies(Brand);
                Dies(Girion);
                if (head == "none") Heads(Girion.Clan, null);
                if (head.StartsWith("another", StringComparison.Ordinal)) { Dies(Son); Heads(Girion.Clan, Son); }
                int left = Everything;
                Until(Start + 39);
                bool until = Loads.Count == 1 && !Told.Any(t => t.Kind == "grain_lost");
                Until(Start + 41);
                Said lost = Told.FirstOrDefault(t => t.Kind == "grain_lost");
                _check(until && Loads.Count == 0 && Everything == left - 37 && Told.Count(t => t.Kind == "grain_lost") == 1 && Has(lost?.Text, 37), "grain.back-waits: the clan's head is " + head + ": it is lost when it is back, and that is told (" + ShownAll + "; " + (lost?.ToString() ?? "nothing told") + ")");
            }
            // only once a new head stands there it isn't: dead while it waits for a head who is a prisoner
            Anew();
            Filled();
            Send(Son, Brand, 37);
            Dies(Brand);
            Dies(Son);
            Captured(Girion);
            Until(Start + 45);
            Dies(Girion);
            Lord("lord_heir", "Derufin", Girion.Clan, 100, 100);
            Heads(Girion.Clan, Who("lord_heir"));
            Until(Start + 46);
            _check(Grain(Who("lord_heir")) == 37 && Loads.Count == 0, "grain.back-waits: the head dies too while it waits, and his heir gets it (" + Grain(Who("lord_heir")) + "; " + ShownAll + ")");
        }

        private void TwoAtOnce()
        {
            Filled();
            Send(Girion, Brand, 11);
            Send(Son, Brand, 22);
            Send(Girion, Brand, 11);
            Until(Start + 20);
            _check(Grain(Brand) == 144 && Grain(Girion) == 78 && Grain(Son) == 78 && Loads.Count == 0, "grain.arrives: three loads for one lord in the same hour, two of them alike: he gets all three (" + Grain(Brand) + "; " + ShownAll + ")");
            Anew();
            Filled();
            Send(Girion, Brand, 30);
            Send(Brand, Girion, 12);
            Until(Start + 20);
            _check(Grain(Girion) == 82 && Grain(Brand) == 118 && Loads.Count == 0, "grain.arrives: two send each other some, and both loads are there in the same hour (" + Grain(Girion) + ", " + Grain(Brand) + ")");
            Anew();
            Filled();
            Send(Girion, Brand, 30);
            Send(Girion, Son, 12);
            Send(Me, Brand, 7);
            Captured(Brand);
            Until(Start + 20);
            bool one = Grain(Son) == 112 && Loads.Count == 2 && Loads.All(l => l.Back);
            Until(Start + 40);
            _check(one && Grain(Girion) == 88 && Grain(Me) == 100 && Loads.Count == 0, "grain.turns-back: of three loads due in one hour two turn round and one is given, and each comes back to its own giver (" + one + ", " + Grain(Girion) + ", " + Grain(Me) + ")");
            // one is due there and another back in the same hour, with the same lord
            Anew();
            Filled();
            Send(Girion, Brand, 30);
            Captured(Brand);
            Until(Start + 20);
            Send(Son, Girion, 5);
            Until(Start + 40);
            _check(Grain(Girion) == 105 && Loads.Count == 0, "grain.turns-back: his own comes back in the hour in which another's gift is there: he has both (" + Grain(Girion) + ")");
            // the grain he is given goes on at once
            Anew();
            SetGrain(Girion, 30);
            Send(Girion, Brand, 30);
            Until(Start + 20);
            Sends("grain.at-once", "what he was given he can send on", Brand, Son, 30);
            // very many
            Anew();
            Filled(1000);
            int all = Everything;
            for (int i = 0; i < 300; i++) { int k = i; Way = (a, b) => 2.5 * (1 + k % 30); Send(i % 2 == 0 ? Girion : Son, i % 3 == 0 ? Brand : Cousin, 1 + i % 5); }
            int sent = Loads.Count;
            Until(Start + 40);
            _check(sent == 300 && Loads.Count == 0 && Everything == all, "grain.arrives: 300 loads under way together: all are given, and there is as much grain as before (" + sent + ", " + Everything + " of " + all + ")");
        }

        private void BringsNothing()
        {
            Filled();
            string Purse() => string.Join(", ", new[] { Me, Girion, Brand, Son }.Select(h => h.Gold)) + "; " + string.Join(", ", new[] { Me, Girion, Brand }.Select(h => h.Clan.Influence.ToString("0.##", CultureInfo.InvariantCulture)));
            string before = Purse();
            var heard = new List<string>();
            CampaignEvents.HeroOrPartyTradedGold.AddNonSerializedListener(this, (g, t, n, s) => heard.Add("gold"));
            CampaignEvents.HeroRelationChanged.AddNonSerializedListener(this, (a, b, c, d, e, f, g) => heard.Add("relations"));
            Send(Me, Girion, 20, 0, "hand", out _);
            Send(Girion, Brand, 20);
            Until(Start + 20);
            Send(Me, Girion, 20, 0, "hand", out _);
            Dies(Girion);
            Until(Start + 60);
            _check(Purse() == before && heard.Count == 0, "grain.brings-nothing: neither gold nor influence nor relations change, sent, given or come back (" + Purse() + "; " + string.Join(", ", heard) + ")");
        }

        private void MyInventoryOpen()
        {
            Filled();
            InventoryOpen = true;
            Refuses("grain.inventory-open", "while my inventory or a trade is open none can be sent out of it by my hand", Me, Brand, by: "hand");
            Refuses("grain.inventory-open", "nor by my lieutenant", Me, Brand, 20, 3, true, "lieutenant");
            Sends("grain.inventory-open", "other lords' inventories have nothing to do with it", Girion, Brand);
            InventoryOpen = false;
            Sends("grain.inventory-open", "once it is closed I can", Me, Brand, by: "hand");
        }

        private void NoRoom()
        {
            Filled();
            Room[Brand] = 170;
            GrainLook just = GrainGifts.Look(Girion, Brand, 17, 0), over = GrainGifts.Look(Girion, Brand, 60, 0);
            _check(just.Refusal == null && over.Refusal == null && Near(N(over.LordRoom), 17), "grain.room: he can carry 17 more, 60 are sent all the same, and the look beforehand says 17 (" + (over.Refusal ?? "allowed") + ", " + over.LordRoom + ")");
            Sends("grain.room", "60 go to him", Girion, Brand, 60);
            Until(Start + 20);
            _check(Grain(Brand) == 160, "grain.room: and he gets them all (" + Grain(Brand) + ")");
        }

        // ---------- over a save ----------

        /// <summary>What a save keeps, through the text its file holds; every record as it stands.</summary>
        private static JArray Kept()
        {
            JArray k = GrainGifts.KeepForSave();
            return k == null ? null : JArray.Parse(k.ToString(Newtonsoft.Json.Formatting.None));
        }
        private static string All_ => string.Join("; ", Loads.OrderBy(l => l.Id).Select(l => Shown(l) + ", due " + l.DueAt.ToString("0.###", CultureInfo.InvariantCulture) + ", " + l.GiverName + ", " + l.LordName));

        private void OverASave()
        {
            CultureInfo was = Thread.CurrentThread.CurrentCulture;
            foreach (string culture in new[] { "", "tr-TR" })
                foreach (int at in new[] { 0, 7, 19, 20, 33, 40, 46 })
                {
                    Thread.CurrentThread.CurrentCulture = new CultureInfo(culture);
                    try
                    {
                        // one is there in time, one turns round, one waits for its giver, one is mine
                        void Begins()
                        {
                            Anew(Start + 0.4);
                            Filled();
                            Way = (a, b) => 50;
                            Send(Girion, Son, 11);
                            Send(Girion, Brand, 22);
                            Send(Cousin, Brand, 33);
                            Send(Me, Brand, 44, 0, "hand", out _);
                            Send(Me, Son, 5, 0, "lieutenant", out _);
                            Captured(Brand);
                            Captured(Cousin);
                        }
                        string Ends()
                        {
                            Until(Start + 47);
                            string s = ShownAll + " | ";
                            Freed(Cousin);
                            Until(Start + 60);
                            return s + string.Join(", ", new[] { Me, Girion, Son, Cousin }.Select(Grain)) + ", " + ShownAll;
                        }
                        Begins();
                        Until(Start + at);
                        string without = Ends();
                        Begins();
                        Until(Start + at);
                        string before = All_;
                        JArray kept = Kept();
                        string asKept = kept?.ToString();
                        GrainGifts.Reset();
                        bool empty = Loads.Count == 0;
                        GrainGifts.AtLoad(kept);
                        string after = All_;
                        string with = Ends();
                        _check(empty && after == before && with == without && with.EndsWith("95, 89, 116, 33, nothing on its way", StringComparison.Ordinal), "grain.with-the-save: saved and loaded " + at + " hours after it was sent" + (culture == "tr-TR" ? ", on a Turkish Windows" : "") + ": the same loads with the same hours, and all ends as without it ("
                               + (after == before ? "the same" : before + " BECAME " + after) + "; " + with + (with == without ? "" : " INSTEAD OF " + without) + ")");
                    }
                    finally { Thread.CurrentThread.CurrentCulture = was; }
                }
            // what was taken down for the save doesn't change any more: its file is written later
            Anew();
            Filled();
            Send(Girion, Brand, 22);
            JArray live = GrainGifts.KeepForSave();
            string then = live.ToString();
            Captured(Brand);
            Until(Start + 25);
            Send(Girion, Son, 1);
            _check(live.ToString() == then && live.Count == 1, "grain.with-the-save: what was taken down as the save began stays as it was then, whatever happens before it is written");
            // nothing under way
            Anew();
            JArray none = Kept();
            GrainGifts.AtLoad(none);
            _check((none == null || none.Count == 0) && Loads.Count == 0, "grain.with-the-save: with nothing on its way nothing is kept, and a load of it brings nothing (" + (none?.Count ?? 0) + ")");
            // a number of its own also after a load
            Anew();
            Filled();
            Send(Girion, Brand, 1); Send(Girion, Brand, 2); Send(Girion, Brand, 3);
            JArray three = Kept();
            GrainGifts.Reset();
            GrainGifts.AtLoad(three);
            for (int i = 0; i < 4; i++) Send(Son, Brand, 10 + i);
            _check(Loads.Count == 7 && Loads.Select(l => l.Id).Distinct().Count() == 7, "contract, GrainLoad: loads sent after a load of the game get numbers none of the others has (" + string.Join(", ", Loads.Select(l => l.Id)) + ")");
            // a name with quotes and letters of its own
            Anew();
            Hero odd = Lord("lord_odd", "Glóin \"Ötzi\" \\ Gümüş", Me.Clan, 100, 100);
            SetGrain(odd, 50);
            Send(odd, Brand, 5);
            string names = All_;
            JArray n = Kept();
            GrainGifts.Reset();
            GrainGifts.AtLoad(n);
            _check(All_ == names && Loads[0].GiverName == Names.Hero(odd), "grain.with-the-save: names come back as they were (" + (Loads.Count > 0 ? Loads[0].GiverName : "none") + ")");
        }

        private void AnotherGame()
        {
            // a save, more sent after it, and the save is loaded again
            Filled();
            Send(Girion, Brand, 22);
            Until(Start + 5);
            JArray save = Kept();
            Send(Girion, Brand, 9);
            Send(Son, Brand, 8);
            Until(Start + 30);
            Anew(Start + 5);
            Filled();
            SetGrain(Girion, 78);
            GrainGifts.AtLoad(save);
            bool only = Loads.Count == 1 && Loads[0].Amount == 22 && Near(Loads[0].ArrivesAt, Start + 20);
            string shown = ShownAll;
            Until(Start + 19);
            bool before = Grain(Brand) == 100;
            Until(Start + 60);
            _check(only && before && Grain(Brand) == 122 && Grain(Girion) == 78 && Grain(Son) == 100, "grain.with-the-save: the save is loaded after 25 hours more were played: what was on its way in it comes at its hour, and nothing sent after it (" + shown + "; " + Grain(Brand) + ", " + Grain(Girion) + ")");
            // another save is loaded while grain is on its way
            GrainGifts.Reset();
            _check(Loads.Count == 0, "contract, Reset: nothing is under way");
            Send(Son, Brand, 8);
            GrainGifts.AtLoad(null);
            _check(Loads.Count == 0, "contract, AtLoad: none kept: nothing is under way, nothing left of the game before (" + ShownAll + ")");
            GrainGifts.AtLoad(save);
            GrainGifts.AtLoad(save);
            _check(Loads.Count == 1, "grain.with-the-save: the same save loaded twice brings its grain once (" + ShownAll + ")");
            int had = Grain(Brand), his = Grain(Girion);
            _check(his == 78, "grain.with-the-save: a load takes nothing more out of the giver's inventory (" + his + ")");
        }

        private const string CampaignName = "grain-gifts";
        private void Opens(double hour)
        {
            Anew(hour);
            Bridge.CampaignId = CampaignName;
            Bridge.LoadId = "load-" + hour;
            Bridge.History = new History { Load = Bridge.LoadId };
            Bridge.Configs = new List<AgentConfig> { new AgentConfig { Realm = "mordor", Mode = "live", ChannelDir = Path.Combine(_dir, "mordor") }, new AgentConfig { Realm = "player_k", Kind = "lieutenant", Mode = "live", ChannelDir = Path.Combine(_dir, "lieutenant") } };
            new BridgeBehavior().RegisterEvents();
        }
        private static void Settle() => Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out bool _);
        private static string FileOf(string save) => CarryOn.FileFor(Paths.Data(CampaignName), save);
        private JObject Saves(string name)
        {
            Events.OnBeforeSave();
            Events.OnSaveOver(true, name);
            Settle();
            return File.Exists(FileOf(name)) ? JObject.Parse(File.ReadAllText(FileOf(name))) : null;
        }

        private void TheSavesFile()
        {
            Opens(Start + 3);
            Filled();
            Way = (a, b) => 50;
            Send(Girion, Brand, 22);
            Send(Me, Son, 5, 0, "hand", out _);
            string before = All_;
            JObject file = Saves("GRAIN");
            _check(file?["grain"] is JArray g && g.Count == 2, "contract, over a save: the save's orders file has the field grain with what is on its way (" + (file?["grain"]?.ToString(Newtonsoft.Json.Formatting.None) ?? "no such field") + ")");
            // save and exit: the campaign is gone when the save is over
            Send(Son, Brand, 3);
            string three = All_;
            CampaignEvents.OnSaveOverEvent.AddNonSerializedListener(new object(), (ok, name) => { Bridge.Stop(); Put(null, "Current", null, typeof(Campaign)); });
            Events.OnBeforeSave();
            Events.OnSaveOver(true, "GRAIN EXIT");
            Settle();
            Opens(Start + 3);
            _check(Loads.Count == 0, "contract, Reset: a new game begins with nothing under way");
            CarryOn.AtLoad("GRAIN EXIT", Start + 3);
            Settle();
            _check(All_ == three, "grain.with-the-save: after \"save and exit\" a load of that save carries on what was on its way (" + ShownAll + ")");
            Opens(Start + 3);
            Send(Son, Brand, 3);
            GrainGifts.Reset();
            CarryOn.AtLoad("GRAIN", Start + 3);
            Settle();
            _check(All_ == before, "grain.with-the-save: and a load of the first save what was on its way in that one (" + ShownAll + ")");
            int brand = Grain(Brand);
            Until(Start + 23);
            _check(Grain(Brand) == brand + 22 && Loads.Count == 0, "grain.with-the-save: it is there at its hour (" + Grain(Brand) + ")");
            // a file written before there were gifts of grain
            JObject old = JObject.Parse(File.ReadAllText(FileOf("GRAIN")));
            old.Remove("grain");
            File.WriteAllText(FileOf("GRAIN"), old.ToString());
            Opens(Start + 3);
            CarryOn.AtLoad("GRAIN", Start + 3);
            Settle();
            _check(Loads.Count == 0, "grain.with-the-save: a save from before there were gifts of grain is loaded without any (" + ShownAll + ")");
        }

        private static System.Collections.IList Window_ => (System.Collections.IList)Field(typeof(LieutenantWindow), "Lines").GetValue(null);

        /// <summary>That save is loaded, as the game does it: its note first, then its orders. What I am told of it, and each agent of the realm it plays.</summary>
        private (string me, string mordor, string mine) LoadsIt(string save, double hour, bool agents)
        {
            Opens(hour);
            if (!agents) Bridge.Configs = new List<AgentConfig>();
            Lieutenant.Reset();
            Field(typeof(CarryOn), "_onTheMap").SetValue(null, null);
            Window_.Clear();
            Bridge.History = History.Of(Bridge.LoadId, hour, save, Paths.Data(CampaignName), false);
            CarryOn.AtLoad(save, hour);
            Settle();
            Quiet();
            string me = string.Join(" | ", Window_.Cast<KeyValuePair<string, uint>>().Select(l => l.Key).Concat(new[] { (string)Field(typeof(CarryOn), "_onTheMap").GetValue(null) }).Concat(Log).Where(x => !None(x)));
            return (me, CarryOn.NoteFor("mordor"), string.Join(" | ", Lieutenant.LoadNotes()));
        }
        private static bool OfGrain(string said) => said != null && said.IndexOf("grain", StringComparison.OrdinalIgnoreCase) >= 0;

        private void TheFileMissing()
        {
            // 22 and 5 of mine, 7 of a vassal's of mine, 43 of Mordor's; one of them on its way back
            void Under(string save, bool agents, bool any = true)
            {
                Opens(Start);
                if (!agents) Bridge.Configs = new List<AgentConfig>();
                Filled();
                if (any)
                {
                    Way = (a, b) => 50;
                    Send(Me, Brand, 22, 0, "hand", out _);
                    Way = (a, b) => 100;
                    Send(Me, Son, 5, 0, "lieutenant", out _);
                    Send(Girion, Son, 7);
                    Send(Gothmog, Shagrat, 43);
                    Captured(Brand);
                    Until(Start + 22);
                }
                else At(Start + 22);
                JObject file = Saves(save);
                _check((file?["grain"] as JArray)?.Count == (any ? 4 : 0) || !any && file != null && file["grain"] == null, "grain.with-the-save: kept with the save, " + (agents ? "" : "no agent switched on, ") + (any ? "four loads" : "nothing under way") + " (" + (file == null ? "no file" : file["grain"]?.ToString(Newtonsoft.Json.Formatting.None) ?? "no field") + ")");
            }
            const double at = Start + 22;
            foreach (bool agents in new[] { true, false })
            {
                string who = agents ? "" : ", no agent switched on";
                Under("G", agents);
                JObject sum = GrainGifts.InSave();
                _check((int?)sum?["mine"] == 27 && (int?)sum["realms"]?["player_k"] == 34 && (int?)sum["realms"]?["mordor"] == 43, "contract, InSave: how much is under way of each realm, there and back, and how much of it is mine" + who + " (" + sum?.ToString(Newtonsoft.Json.Formatting.None) + ")");
                JToken noted = History.Of("x", at, "G", Paths.Data(CampaignName), false).Grain;
                _check(noted != null && JToken.DeepEquals(noted, sum), "contract, InSave: it stands in the note the save leaves" + who + " (" + noted?.ToString(Newtonsoft.Json.Formatting.None) + ")");
                string whole = File.ReadAllText(FileOf("G"));
                var fine = LoadsIt("G", at, agents);
                _check(Loads.Count == 4 && !OfGrain(fine.me) && !OfGrain(fine.mordor) && !OfGrain(fine.mine), "grain.with-the-save: loaded with its file it is carried on, and nothing is said of a loss" + who + " (" + ShownAll + "; " + fine.me + " | " + fine.mordor + ")");
                foreach (string how in new[] { "gone", "cut off half-way", "from another hour" })
                {
                    if (how == "gone") File.Delete(FileOf("G"));
                    else if (how == "cut off half-way") File.WriteAllText(FileOf("G"), whole.Substring(0, whole.Length / 2));
                    else { JObject older = JObject.Parse(whole); older["hours"] = Start - 100; File.WriteAllText(FileOf("G"), older.ToString()); }
                    var said = LoadsIt("G", at, agents);
                    _check(Loads.Count == 0 && OfGrain(said.me) && Has(said.me, 27), "grain.file-missing: the save's file is " + how + who + ": the grain is lost, and I am told how much of mine, 27 (" + (said.me == "" ? "nothing said" : said.me) + ")");
                    if (!agents) continue;
                    _check(OfGrain(said.mordor) && Has(said.mordor, 43), "grain.file-missing: the save's file is " + how + ": the agent of Mordor is told how much of its realm's, 43 (" + said.mordor + ")");
                    _check(OfGrain(said.mine) && Has(said.mine, 34), "grain.file-missing: the save's file is " + how + ": my lieutenant is told how much of my realm's, 34 (" + said.mine + ")");
                    _check(!Has(said.mordor, 34) && !Has(said.mordor, 27) && !Has(said.mine, 43), "grain.seen: and neither of them hears of the other's");
                }
                // nothing was under way: nothing is said of grain
                Under("EMPTY", agents, false);
                File.Delete(FileOf("EMPTY"));
                var none = LoadsIt("EMPTY", at, agents);
                _check(!OfGrain(none.me) && !OfGrain(none.mordor) && !OfGrain(none.mine) && (agents || none.me == ""), "grain.file-missing: nothing was on its way in that save: nothing is said of grain" + who + " (" + none.me + " | " + none.mordor + ")");
                // a save from before this rule: its note says nothing of grain
                Background.Ask(() => { Files.CloseAll(); return true; }, 20000, out bool _);   // the note's file is held open for the next save
                string notes = History.NotesFile(Paths.Data(CampaignName)), kept = File.ReadAllText(notes);
                File.WriteAllLines(notes, kept.Replace("\r", "").Split('\n').Where(l => l.Trim().Length > 0).Select(l => { JObject o = JObject.Parse(l); o.Remove("grain"); return o.ToString(Newtonsoft.Json.Formatting.None); }));
                if (File.Exists(FileOf("G"))) File.Delete(FileOf("G"));
                var old = LoadsIt("G", at, agents);
                _check(!OfGrain(old.me) && !OfGrain(old.mordor) && !OfGrain(old.mine) && (agents || old.me == ""), "grain.file-missing: a save from before this rule, its file missing: nothing is said of grain" + who + " (" + old.me + " | " + old.mordor + ")");
                File.Delete(notes);
                old = LoadsIt("G", at, agents);
                _check(!OfGrain(old.me) && !OfGrain(old.mordor) && !OfGrain(old.mine) && (agents || old.me == ""), "grain.file-missing: the note is missing too: nothing is known of any grain, and nothing said of it" + who + " (" + old.me + " | " + old.mordor + ")");
            }
            // the words themselves
            string ruler = CarryOn.NoFileForRuler("S", "it has no orders file", 1234), ruler0 = CarryOn.NoFileForRuler("S", "it has no orders file", 0), agent = CarryOn.NoFileForAgent("it has no orders file", 1234), agent0 = CarryOn.NoFileForAgent("it has no orders file", 0), alone = CarryOn.GrainLost("S", "it has no orders file", 1234);
            _check(OfGrain(ruler) && Has(ruler, 1234) && OfGrain(agent) && Has(agent, 1234) && OfGrain(alone) && Has(alone, 1234) && !OfGrain(ruler0) && !OfGrain(agent0), "contract, a missing file: each of the three texts names how much, and with none the first two say nothing of grain (" + ruler + " | " + agent + " | " + alone + ")");
        }

        private void TheGamesHour()
        {
            Opens(Start);
            Filled();
            Way = (a, b) => 2.5;
            Send(Girion, Brand, 22);
            At(Start + 1);
            Events.HourlyTick();
            _check(Grain(Brand) == 122 && Loads.Count == 0, "contract, Hour: the game calls it every hour (" + Grain(Brand) + "; " + ShownAll + ")");
            Settle();
        }

        private static bool Nothing(ref float __result) { __result = 0; return false; }
        private static bool NoNumber(ref int __result) { __result = 0; return false; }
        private static bool Skip() => false;

        /// <summary>One lord's row of the hourly copy (Capture.Row). What else a row holds needs the game's models, which aren't here: it is left out.</summary>
        private void TheHourlyCopy()
        {
            Put(Game.Current, "DefaultSiegeEngineTypes", Bare<DefaultSiegeEngineTypes>());   // the copy looks them up as it is first used
            Put(Game.Current, "DefaultSkills", Bare<DefaultSkills>());
            var h = new Harmony("smoketest.grain-row");
            var nothing = new HarmonyMethod(typeof(GrainGiftsUnit).GetMethod("Nothing", All));
            var number = new HarmonyMethod(typeof(GrainGiftsUnit).GetMethod("NoNumber", All));
            var skip = new HarmonyMethod(typeof(GrainGiftsUnit).GetMethod("Skip", All));
            var gone = new List<System.Reflection.MethodBase>();
            void Without(System.Reflection.MethodBase m, HarmonyMethod by) { if (m == null) return; h.Patch(m, prefix: by); gone.Add(m); }
            try
            {
                foreach (string s in new[] { "EstimatedStrength" }) Without(AccessTools.PropertyGetter(typeof(PartyBase), s), nothing);
                foreach (string s in new[] { "Morale", "FoodChange" }) Without(AccessTools.PropertyGetter(typeof(MobileParty), s), nothing);
                Without(AccessTools.PropertyGetter(typeof(Hero), "PowerModifier"), nothing);
                Without(AccessTools.PropertyGetter(typeof(PartyBase), "PartySizeLimit"), number);
                Without(AccessTools.Method(typeof(MobileParty), "GetNumDaysForFoodToLast"), number);
                Without(AccessTools.Method(typeof(Hero), "GetSkillValue"), number);
                foreach (string s in new[] { "SpreadOf", "TraitsOf", "Way", "Pace", "Entrance" }) Without(AccessTools.Method(typeof(Capture), s), skip);
                Without(AccessTools.Method(typeof(Purse), "Fill"), skip);
                Without(AccessTools.Method(typeof(BattleEnds), "Fill"), skip);
                Filled();
                SetGrain(Brand, 77);
                Way = (a, b) => 50;
                Send(Girion, Brand, 11);
                Way = (a, b) => 100;
                Send(Me, Brand, 22, 0, "hand", out _);
                Send(Brand, Son, 7);
                PartyRow own = Capture.Row(Brand.PartyBelongedTo, true), other = Capture.Row(Brand.PartyBelongedTo, false), none = Capture.Row(Hired.PartyBelongedTo, true);
                string Coming(PartyRow r) => r.GrainComing == null ? "none" : string.Join(", ", r.GrainComing.Select(d => d.Amount + " at " + (d.ArrivesAt - Start)));
                _check(own.Grain == 70 && own.GrainComing?.Count == 2 && own.GrainComing.Any(d => d.Amount == 11 && Near(d.ArrivesAt, Start + 20)) && own.GrainComing.Any(d => d.Amount == 22 && Near(d.ArrivesAt, Start + 40)),
                       "contract, grain.seen: an own lord's row has the grain he carries and what others have sent him, with its hour (" + own.Grain + "; " + Coming(own) + ")");
                _check(other.Grain == -1 && other.GrainComing == null, "contract, grain.seen: any other lord's row doesn't (" + other.Grain + "; " + Coming(other) + ")");
                _check(none.Grain == 100 && (none.GrainComing == null || none.GrainComing.Count == 0), "contract, grain.seen: nothing is coming to one who was sent none (" + none.Grain + "; " + Coming(none) + ")");
                // due at 24 minutes past: whoever reads of it reads the full hour at which he has it
                Way = (a, b) => 51;
                Send(Girion, Hired, 6641);   // more than he has
                SetGrain(Girion, 9000);
                Send(Girion, Hired, 6641);
                string page = Program.GrainPagesOf(Start, Capture.Row(Hired.PartyBelongedTo, true));
                _check(page.Contains(Text.When(Start + 21)) && !page.Contains(Text.When(Start + 20)), "grain.full-hour: due at 20:24, it is there at 21:00, and that hour stands on his page (" + string.Join(" / ", page.Split('\n').Where(l => l.IndexOf("grain", StringComparison.OrdinalIgnoreCase) >= 0)) + ")");
                GrainGifts.Reset();
                SetGrain(Brand, 77);
                Way = (a, b) => 50;
                Send(Girion, Brand, 11);
                Way = (a, b) => 100;
                Send(Me, Brand, 22, 0, "hand", out _);
                Send(Brand, Son, 7);
                // turned round: neither his any more nor its giver's
                Captured(Son);
                Until(Start + 41);
                PartyRow giver = Capture.Row(Brand.PartyBelongedTo, true);
                _check(Loads.Count == 1 && Loads[0].Back && giver.Grain == 70 + 33 && (giver.GrainComing == null || giver.GrainComing.Count == 0), "grain.seen: his own on its way back isn't counted for him (" + giver.Grain + "; " + Coming(giver) + "; " + ShownAll + ")");
            }
            finally { foreach (System.Reflection.MethodBase m in gone) h.Unpatch(m, HarmonyPatchType.Prefix, h.Id); }
        }

        // ---------- told ----------

        private static bool Regex_(string text, string pattern) => System.Text.RegularExpressions.Regex.IsMatch(text, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        private new List<Said> Of(string kind) => Told.Where(t => t.Kind == kind).ToList();
        private string ToldAll => Told.Count == 0 ? "nothing told" : string.Join(" / ", Told);
        private string LogAll { get { Quiet(); return Log.Count == 0 ? "nothing in my log" : string.Join(" / ", Log); } }
        /// <summary>What my log has got since it was last looked at.</summary>
        private List<string> Read() { Quiet(); var l = Log.ToList(); Log.Clear(); return l; }

        private void ToldToMe()
        {
            foreach (string by in new[] { "hand", "lieutenant" })
            {
                Anew();
                Filled();
                Way = (a, b) => 57.5;
                Read();
                Send(Me, Brand, 41, 0, by, out _);
                List<string> log = Read();
                string how = by == "hand" ? " by my own hand" : " by my lieutenant";
                _check(log.Any(l => Has(l, 41) && l.Contains("Brand") && SaysHour(l, Start + 23, Start)), "grain.i-am-told: sent" + how + ": my message log says what goes to whom and when it is there (" + string.Join(" / ", log) + ")");
                Said s = Of("grain_sent").FirstOrDefault();
                _check(Of("grain_sent").Count == 1 && s.Realm == "player_k" && Has(s.Text, 41) && s.Text.Contains("Brand") && SaysHour(s.Text, Start + 23, Start), "grain.i-am-told: and the realm's history the same (" + ToldAll + ")");
                Until(Start + 22);
                _check(Read().Count == 0 && Told.Count == 1, "grain.i-am-told: nothing more until it is there (" + ToldAll + ")");
                Until(Start + 23);
                log = Read();
                _check(log.Count(l => l.Contains("Brand") && Has(l, 41)) == 1 && Of("grain_arrived").Count == 1 && Of("grain_arrived")[0].Realm == "player_k" && Of("grain_arrived")[0].Text.Contains("Brand") && Has(Of("grain_arrived")[0].Text, 41),
                       "grain.i-am-told: that it is there, once in my log and once in the history (" + string.Join(" / ", log) + "; " + ToldAll + ")");
            }
            // turned round, and back
            Anew();
            Filled();
            Send(Me, Brand, 41, 0, "hand", out _);
            Captured(Brand);
            Read();
            Told.Clear();
            Until(Start + 20);
            List<string> turned = Read();
            _check(turned.Count(l => l.Contains("Brand") && Has(l, 41)) == 1 && Of("grain_turned").Count == 1 && Of("grain_turned")[0].Text.Contains("Brand") && turned.Any(l => l.IndexOf("prison", StringComparison.OrdinalIgnoreCase) >= 0 || l.IndexOf("captive", StringComparison.OrdinalIgnoreCase) >= 0 || l.IndexOf("captur", StringComparison.OrdinalIgnoreCase) >= 0),
                   "grain.i-am-told: that it turned round and why, in my log and in the history (" + string.Join(" / ", turned) + "; " + ToldAll + ")");
            Until(Start + 39);
            bool quiet = Read().Count == 0;
            Until(Start + 40);
            List<string> back = Read();
            _check(quiet && back.Count(l => Has(l, 41)) == 1 && Of("grain_back").Count == 1 && Of("grain_back")[0].Realm == "player_k" && Has(Of("grain_back")[0].Text, 41), "grain.i-am-told: that it is back (" + string.Join(" / ", back) + "; " + ToldAll + ")");
            // back, but waiting for me: told as back once I have it, and turned round once only
            Anew();
            Filled();
            Send(Me, Brand, 41, 0, "hand", out _);
            Captured(Brand);
            Captured(Me);
            Until(Start + 50);
            bool never = Of("grain_back").Count == 0 && Of("grain_turned").Count == 1;
            Read();
            Freed(Me);
            Until(Start + 52);
            back = Read();
            _check(never && back.Count(l => Has(l, 41)) == 1 && Of("grain_back").Count == 1, "grain.i-am-told: back while I am a prisoner: told as back once it is mine, and only once (" + string.Join(" / ", back) + "; " + ToldAll + ")");
            // lost
            Anew();
            Filled();
            Send(Me, Brand, 41, 0, "hand", out _);
            Dies(Brand);
            Dies(Me);
            Heads(Me.Clan, null);
            Until(Start + 39);
            Read();
            Until(Start + 40);
            List<string> lost = Read();
            _check(lost.Count(l => Has(l, 41)) == 1 && Of("grain_lost").Count == 1 && Of("grain_lost")[0].Realm == "player_k", "grain.i-am-told: that it is lost (" + string.Join(" / ", lost) + "; " + ToldAll + ")");
            // nothing of what wasn't sent, nor of others' grain
            Anew();
            Filled();
            Read();
            Send(Me, Brand, 4100, 0, "hand", out _);
            Send(Me, Gothmog, 41, 0, "hand", out _);
            _check(Told.Count == 0 && Read().Count == 0, "grain.i-am-told: nothing sent, nothing told (" + ToldAll + "; " + LogAll + ")");
            Send(Girion, Brand, 41);
            Send(Gothmog, Shagrat, 42);
            Send(Gothmog, Ufthak, 43);
            Captured(Shagrat);
            Until(Start + 45);
            _check(Read().Count == 0, "grain.i-am-told: my log has my own grain in it, not other lords', and nothing of another realm's (" + LogAll + ")");
        }

        private void ToldToAnAgent()
        {
            Filled();
            Send(Gothmog, Shagrat, 41);
            Until(Start + 20);
            _check(Of("grain_arrived").Count == 1 && Of("grain_arrived")[0].Realm == "mordor" && Has(Of("grain_arrived")[0].Text, 41) && Of("grain_arrived")[0].Text.Contains("Shagrat"), "grain.agent-told: that it is there stands in the realm's history, how much and with whom (" + ToldAll + ")");
            Told.Clear();
            Send(Gothmog, Shagrat, 43);
            Captured(Shagrat);
            Until(Start + 60);
            Said turned = Of("grain_turned").FirstOrDefault(), back = Of("grain_back").FirstOrDefault();
            _check(Of("grain_turned").Count == 1 && turned.Realm == "mordor" && !turned.OnlyHistory && Has(turned.Text, 43) && turned.Text.Contains("Shagrat"), "grain.agent-told: that it turned round comes with the agent's next message, not only into the history (" + ToldAll + ")");
            _check(Of("grain_back").Count == 1 && back.Realm == "mordor" && !back.OnlyHistory && Has(back.Text, 43) && back.Text.Contains("Gothmog"), "grain.agent-told: and that it is back (" + ToldAll + ")");
            Told.Clear();
            Send(Gorbag, Ufthak, 44);
            Dies(Ufthak);
            Dies(Gorbag);
            Dies(Shagrat);
            Until(Start + 100);
            Said lost = Of("grain_lost").FirstOrDefault();
            _check(Of("grain_lost").Count == 1 && lost.Realm == "mordor" && !lost.OnlyHistory && Has(lost.Text, 44), "grain.agent-told: and that it is lost (" + ToldAll + ")");
            _check(Told.All(t => t.Realm == "mordor"), "grain.seen: my realm hears nothing of Mordor's grain (" + ToldAll + ")");
        }

        /// <summary>Due at 24 minutes past, it is there at the next full hour: that one is said, wherever an hour is said.</summary>
        private void TheHourSaid()
        {
            Anew(Start + 0.4);
            Filled();
            Way = (a, b) => 57.5;   // due at 23:24, there at 24:00
            Read();
            Send(Me, Brand, 41, 0, "hand", out _);
            List<string> log = Read();
            string there = Text.When(Start + 24), early = Text.When(Start + 23);
            bool Right(string t) => t != null && !t.Contains(early) && !t.Contains(BannerlordAgents.Calendar.WhenShort(Start + 23)) && SaysHour(t, Start + 24, Start + 0.4);
            _check(log.Any(l => Has(l, 41) && Right(l)) && Right(Of("grain_sent").FirstOrDefault()?.Text), "grain.full-hour: due at 23:24 it is there at 24:00, and that is the hour I am told: " + there + ", not " + early + " (" + string.Join(" / ", log) + "; " + ToldAll + ")");
            Load();
            var (status, reason) = Gives("mordor", Grain("lord_gothmog", "lord_shagrat", "41"));
            _check(status == "applied" && Right(reason), "grain.full-hour: and the hour the order's answer says (" + reason + ")");
            // turned round: where it is said when it is back, that is the full hour too
            Captured(Brand);
            Until(Start + 24);
            string turned = Of("grain_turned").FirstOrDefault()?.Text;
            _check(turned != null && !turned.Contains(Text.When(Start + 46)), "grain.full-hour: turned round, due back at 46:24: no hour before the full one is named (" + turned + ")");
        }

        private void ToldInWhichRealm()
        {
            // the giver has gone over to my realm by the time his grain turns round, is back, or is lost
            foreach (string end in new[] { "back", "lost" })
            {
                Anew();
                Filled();
                Send(Shagrat, Gothmog, 43);
                Captured(Gothmog);
                Joins(Shagrat.Clan, My);
                if (end == "lost") { Dies(Shagrat); Dies(Gorbag); }
                Until(Start + 41);
                string[] kinds = { "grain_turned", "grain_" + end };
                _check(kinds.All(k => Of(k).Count == 1 && Of(k)[0].Realm == "mordor") && Told.All(t => t.Realm == "mordor"), "grain.agent-told: its giver serves another realm by then: that it turned round and is " + end + " is told in the realm it was sent in, and in no other (" + ToldAll + ")");
            }
        }

        private void WakesNobody()
        {
            foreach (string kind in new[] { "grain_sent", "grain_arrived", "grain_turned", "grain_back", "grain_lost" })
            {
                // the texts as they are told, one of each kind
                Anew();
                Filled();
                Send(Me, Brand, 41, 0, "hand", out _);
                Send(Gothmog, Shagrat, 42);
                if (kind == "grain_arrived") Until(Start + 20);
                else if (kind != "grain_sent")
                {
                    Captured(Brand); Captured(Shagrat);
                    if (kind == "grain_lost") { Dies(Me); Heads(Me.Clan, null); Dies(Gothmog); Heads(Gothmog.Clan, null); }
                    Until(Start + 41);
                }
                List<Said> told = Of(kind);
                bool any = told.Count > 0, woke = false;
                string lanes = "";
                foreach (Said s in told)
                {
                    var t = new Trigger { Kind = kind, Text = s.Text, Hours = Now, Party = s.Party };
                    WakeRules.Sort(t);
                    string first = t.Lane;
                    WakeRules.SortSelf(t, null);
                    string self = t.Lane;
                    WakeRules.Sort(t);
                    WakeRules.SortSelf(t, new HashSet<string> { s.Party ?? "", "p_shagrat", "p_gothmog" });
                    lanes += " " + first + "/" + self + "/" + t.Lane;
                    woke |= !s.OnlyHistory && (first == WakeRules.Now || self == WakeRules.Now || t.Lane == WakeRules.Now);   // what only goes into the history wakes nobody anyway
                }
                _check(any && !woke, "grain.agent-told: " + kind.Replace('_', ' ') + " wakes no agent, by the rules nor by those of one that sets its own wakes (" + (any ? lanes.Trim() : "nothing told of this kind") + ")");
            }
        }

        // ---------- the agents' order ----------

        private static string Grain(string from, string to, string amount, string more = "") => "{\"do\": \"grain\", \"lord\": \"" + from + "\", \"target\": \"" + to + "\"" + (amount == null ? "" : ", \"amount\": " + amount) + more + "}";

        /// <summary>The order is given, and the game's word on it.</summary>
        private (string status, string reason) Gives(string realm, string order) => By(realm, order);

        private void OrderRefused(string id, string what, string realm, string order, params int[] says)
        {
            int all = Everything;
            string before = ShownAll;
            var (status, reason) = Gives(realm, order);
            _check(status == "refused" && !None(reason) && ShownAll == before && Everything == all && (says.Length == 0 || Has(reason, says)), id + ": " + what + " (" + status + ": " + reason + "; " + ShownAll + ")");
        }

        private void TheOrder()
        {
            Load();
            Filled();
            Way = (a, b) => 57.5;
            var (status, reason) = Gives("mordor", Grain("lord_gothmog", "lord_shagrat", "41"));
            GrainLoad l = Loads.FirstOrDefault();
            _check(status == "applied" && Loads.Count == 1 && l.Amount == 41 && l.Giver == "lord_gothmog" && l.Lord == "lord_shagrat" && l.By == "agent" && !l.Mine && Grain(Gothmog) == 59, "contract, the agents' order: 41 go from one of its lords to another (" + status + ": " + reason + "; " + ShownAll + ")");
            _check(Has(reason, 41) && SaysHour(reason, Start + 23, Start), "grain.agent-told: the answer says how much goes and when it is there (" + reason + ")");
            (status, reason) = Gives("mordor", Grain("Gorbag", "Ufthak", "12"));
            _check(status == "applied" && Loads.Count == 2 && Loads.Any(x => x.Giver == "lord_gorbag" && x.Lord == "lord_ufthak" && x.Amount == 12), "contract, the agents' order: by their names as well (" + status + ": " + reason + ")");
            Until(Start + 23);
            _check(Grain(Shagrat) == 141 && Grain(Ufthak) == 112 && Loads.Count == 0, "grain.arrives: and they have it at that hour (" + Grain(Shagrat) + ", " + Grain(Ufthak) + ")");
            (status, reason) = Gives("mordor", Grain("lord_shagrat", "lord_gorbag", "5"));
            _check(status == "applied", "grain.to-whom: to one of the giver's own clan (" + status + ": " + reason + ")");
            // the lord who gets it needn't be the agent's to command, the giver must be
            _enemys.Config.Lords = "lord_gothmog, lord_shagrat";
            (status, reason) = Gives("mordor", Grain("lord_gothmog", "lord_ufthak", "5"));
            _check(status == "applied", "grain.any-lord: to a lord the agent doesn't command (" + status + ": " + reason + ")");
            OrderRefused("grain.who-gives", "but not from one", "mordor", Grain("lord_ufthak", "lord_gothmog", "5"));
            _enemys.Config.Lords = "all";
            // he can't carry so much
            Room[Shagrat] = 170;
            (status, reason) = Gives("mordor", Grain("lord_gorbag", "lord_shagrat", "39"));
            _check(status == "applied" && Has(reason, 39, 17), "grain.room: he can carry 17 more: 39 go all the same, and the answer says 17 (" + status + ": " + reason + ")");
            // my open inventory is nobody else's
            InventoryOpen = true;
            (status, reason) = Gives("mordor", Grain("lord_gothmog", "lord_gorbag", "1"));
            _check(status == "applied", "grain.inventory-open: my open inventory doesn't hold up another realm's lords (" + status + ": " + reason + ")");
        }

        private void TheOrderRefused()
        {
            Load();
            Filled();
            OrderRefused("contract, the agents' order", "without an amount", "mordor", Grain("lord_gothmog", "lord_shagrat", null));
            foreach (string amount in new[] { "0", "-5", "4294967336", "1e300", "\"forty\"", "null", "true", "[41]" }) OrderRefused("grain.not-smaller", "an amount of " + amount + " sends nothing", "mordor", Grain("lord_gothmog", "lord_shagrat", amount));
            OrderRefused("grain.not-smaller", "137 of 100, of which 30 are his three days: nothing goes, and the refusal says what he has and what he could send", "mordor", Grain("lord_gothmog", "lord_shagrat", "137"), 100, 70);
            OrderRefused("grain.keeps-food", "71, one more than leaves him his three days", "mordor", Grain("lord_gothmog", "lord_shagrat", "71"), 100, 70);
            OrderRefused("contract, the agents' order", "without a target", "mordor", "{\"do\": \"grain\", \"lord\": \"lord_gothmog\", \"amount\": 20}");
            OrderRefused("contract, the agents' order", "to a lord nobody knows", "mordor", Grain("lord_gothmog", "lord_nobody", "20"));
            OrderRefused("contract, the agents' order", "from a lord nobody knows", "mordor", Grain("lord_nobody", "lord_gothmog", "20"));
            OrderRefused("grain.any-lord", "to himself", "mordor", Grain("lord_gothmog", "lord_gothmog", "20"));
            OrderRefused("grain.to-whom", "to a lord of another realm", "mordor", Grain("lord_gothmog", "lord_girion", "20"));
            OrderRefused("grain.who-gives", "from a lord of another realm", "mordor", Grain("lord_girion", "lord_gothmog", "20"));
            OrderRefused("grain.who-gives", "between two lords of another realm", "mordor", Grain("lord_girion", "lord_brand", "20"));
            Way = (a, b) => double.NaN;
            OrderRefused("grain.no-way", "where no way leads", "mordor", Grain("lord_gothmog", "lord_shagrat", "20"));
            Way = (a, b) => 50;
            foreach (var x in Lost.Take(5))
            {
                Anew();
                Filled();
                x.Befalls(Shagrat);
                OrderRefused("grain.to-whom", "to " + x.What, "mordor", Grain("lord_gothmog", "lord_shagrat", "20"));
                OrderRefused("grain.not-out-of-a-siege", "from " + x.What, "mordor", Grain("lord_shagrat", "lord_gothmog", "20"));
            }
        }

        private void TheOrdersDays()
        {
            Load();
            void Case(string more, int most, string what, int? says = null)
            {
                Anew();
                SetGrain(Gothmog, 100);
                Eats[Gothmog] = 2;
                OrderRefused("grain.keep-days", what + ": " + (most + 1) + " of 100 can't go at 2 a day", "mordor", Grain("lord_gothmog", "lord_shagrat", (most + 1).ToString(), more));
                var (status, reason) = Gives("mordor", Grain("lord_gothmog", "lord_shagrat", most.ToString(), more));
                _check(status == "applied" && Grain(Gothmog) == 100 - most && (says == null || Has(reason, says.Value)), "grain.keep-days: " + what + ": " + most + " can go" + (says != null ? ", and the answer says that " + says + " days are kept" : "") + " (" + status + ": " + reason + ")");
            }
            Case("", 94, "no number named: three days are kept");
            Case(", \"keep_days\": 10", 80, "ten days");
            Case(", \"keep_days\": 30", 40, "thirty days");
            Case(", \"keep_days\": 45", 40, "forty-five days: thirty are the most", 30);
            Case(", \"settings\": {\"keep_days\": 5}", 90, "five, written among the settings");
            Case(", \"keep_days\": 0", 100, "none");
            Case(", \"keep_days\": -4", 100, "less than none: none are kept", 0);
        }

        private void Shadow()
        {
            Load();
            Filled();
            _enemys.Config.Mode = "shadow";
            Way = (a, b) => 57.5;
            int all = Everything;
            var (status, reason) = Gives("mordor", Grain("lord_gothmog", "lord_shagrat", "41"));
            _check(status == "checked" && Loads.Count == 0 && Grain(Gothmog) == 100 && Everything == all && Told.Count == 0, "contract, the agents' order: in shadow mode it is checked and nothing moves or is told (" + status + ": " + reason + "; " + ShownAll + ")");
            (status, reason) = Gives("mordor", Grain("lord_gothmog", "lord_shagrat", "410"));
            _check(status == "refused" && Loads.Count == 0, "contract, the agents' order: one that couldn't be carried out is refused there too (" + status + ": " + reason + ")");
        }

        private void MyGrainAndMe()
        {
            Load();
            Filled();
            GrainOrder.ForRuler = null;
            foreach (string me in new[] { "ruler", "main_hero", "Aragorn" })
            {
                OrderRefused("grain.who-gives", "no agent of my realm takes grain from me, named \"" + me + "\"", "player_k", Grain(me, "lord_brand", "20"));
                OrderRefused("grain.who-gives", "nor one of another realm", "mordor", Grain(me, "lord_shagrat", "20"));
                OrderRefused("grain.who-gives", "nor sends me any", "player_k", Grain("lord_brand", me, "20"));
                OrderRefused("grain.who-gives", "nor from another realm", "mordor", Grain("lord_shagrat", me, "20"));
            }
            // my lieutenant's part of it
            var calls = new List<string>();
            string word = "applied";
            AgentChannel.AgentOrder got = null;
            Kingdom of = null;
            GrainOrder.ForRuler = (AgentChannel.AgentOrder a, Kingdom realm, bool shadow, ref string status) => { got = a; of = realm; calls.Add(a.Target + (shadow ? ", shadow" : "")); status = word; return "my lieutenant's word on it"; };
            foreach (string me in new[] { "ruler", "main_hero" })
            {
                calls.Clear();
                var (status, reason) = Gives("player_k", Grain(me, "lord_brand", "20", ", \"keep_days\": 4"));
                _check(status == "applied" && reason != null && reason.StartsWith("my lieutenant's word on it", StringComparison.Ordinal) && calls.SequenceEqual(new[] { "lord_brand" }) && of == My && got?.Settings["amount"] == 20 && got.Settings["keep_days"] == 4 && Loads.Count == 0,
                       "contract, for my lieutenant: an order for \"" + me + "\" goes to its own part as it is written, and that part's word is the answer (" + status + ": " + reason + "; " + string.Join(", ", calls) + ")");
            }
            word = "refused";
            var (no, why) = Gives("player_k", Grain("ruler", "lord_brand", "20"));
            _check(no == "refused" && why != null && why.StartsWith("my lieutenant's word on it", StringComparison.Ordinal), "contract, for my lieutenant: a refusal of its part is one (" + no + ": " + why + ")");
            calls.Clear();
            Gives("player_k", Grain("lord_girion", "lord_brand", "20"));
            _check(calls.Count == 0 && Loads.Count == 1, "contract, for my lieutenant: another lord's grain doesn't go there (" + calls.Count + "; " + ShownAll + ")");
            word = "applied";
            foreach (string me in new[] { "ruler", "main_hero", "Aragorn" })
            {
                OrderRefused("contract, for my lieutenant", "a target that is me (\"" + me + "\") is refused in any case", "player_k", Grain("lord_girion", me, "20"));
                OrderRefused("contract, for my lieutenant", "also from me to me", "player_k", Grain("ruler", me, "20"));
            }
            foreach (RealmAgent x in new[] { _agent, _sameRealm }) x.Config.Mode = "shadow";
            calls.Clear();
            word = "checked";
            Gives("player_k", Grain("ruler", "lord_brand", "20"));
            _check(calls.SequenceEqual(new[] { "lord_brand, shadow" }), "contract, for my lieutenant: it hears that its agent is in shadow mode (" + string.Join(", ", calls) + ")");
        }

        private void HeKeepsHisOrder()
        {
            Load();
            Filled();
            var o = new ToolOrder { Tool = "hold", Lord = Gothmog.StringId, LordName = "Gothmog", Party = Gothmog.PartyBelongedTo.StringId };
            var a = new AgentChannel.AgentOrder { Lord = Gothmog.StringId, Do = "hold" };
            string status = "refused";
            string said = Orders.GiveTool(Gothmog, Gothmog.PartyBelongedTo, Library.Get("hold"), o, a, Mordor, "agent", "hold", "Gothmog hold", new List<string>(), ref status);
            var active = (System.Collections.IList)Field(typeof(Orders), "Active").GetValue(null);
            object[] before = active.Cast<object>().ToArray();
            bool held = Orders.Holds(Gothmog.PartyBelongedTo);
            var (given, reason) = Gives("mordor", Grain("lord_gothmog", "lord_shagrat", "20"));
            _check(held && given == "applied" && Orders.Holds(Gothmog.PartyBelongedTo) && active.Cast<object>().SequenceEqual(before) && !Orders.Holds(Shagrat.PartyBelongedTo),
                   "contract, the agents' order: it is no order for the giver, who keeps the one he holds, nor for the lord who gets it (" + status + ": " + said + "; then " + given + ": " + reason + ")");
        }

        private static string With(string order, string next) => order.Substring(0, order.Length - 1) + ", \"then\": " + next + "}";

        private void ThenNext()
        {
            Load();
            Filled();
            string gold = "{\"do\": \"gift\", \"target\": \"lord_gorbag\", \"amount\": 7000}";
            Gothmog.Gold = 500000;
            Gorbag.Gold = 0;
            var (status, reason) = Gives("mordor", With(Grain("lord_gothmog", "lord_shagrat", "20"), gold));
            _check(status == "applied" && Loads.Count == 1 && Gorbag.Gold == 7000 && Gothmog.Gold == 493000, "contract, the agents' order: a next order may follow, and it is the giver's: gold from him (" + status + ": " + reason + "; " + Gorbag.Gold + ")");
            Anew();
            Filled();
            (status, reason) = Gives("mordor", With(Grain("lord_gothmog", "lord_shagrat", "20"), "{\"do\": \"grain\", \"target\": \"lord_gorbag\", \"amount\": 11}"));
            _check(status == "applied" && Loads.Count == 2 && Loads.All(l => l.Giver == "lord_gothmog") && Loads.Any(l => l.Lord == "lord_gorbag" && l.Amount == 11) && Grain(Gothmog) == 69, "contract, the agents' order: more grain for another may follow (" + status + ": " + reason + "; " + ShownAll + ")");
            Anew();
            Filled();
            (status, reason) = Gives("mordor", With("{\"do\": \"gift\", \"lord\": \"lord_gothmog\", \"target\": \"lord_gorbag\", \"amount\": 7000}", "{\"do\": \"grain\", \"target\": \"lord_shagrat\", \"amount\": 11}"));
            _check(status == "applied" && Loads.Count == 1 && Loads[0].Amount == 11, "contract, the agents' order: and it can follow a gift of gold (" + status + ": " + reason + "; " + ShownAll + ")");
            Anew();
            Filled();
            (status, reason) = Gives("mordor", With(Grain("lord_gothmog", "lord_shagrat", "50"), "{\"do\": \"grain\", \"target\": \"lord_gorbag\", \"amount\": 50}"));
            _check(status == "applied" && Loads.Count == 1 && Loads[0].Amount == 50 && Grain(Gothmog) == 50, "contract, the agents' order: a next one that can't be carried out changes nothing of the first (" + status + ": " + reason + "; " + ShownAll + ")");
            // refused, its next one does what a refused gift's does
            Gorbag.Gold = 0;
            Gives("mordor", With("{\"do\": \"gift\", \"lord\": \"lord_gothmog\", \"target\": \"lord_nobody\", \"amount\": 7000}", gold));
            int afterGold = Gorbag.Gold;
            Gorbag.Gold = 0;
            (status, reason) = Gives("mordor", With(Grain("lord_gothmog", "lord_nobody", "20"), gold));
            _check(status == "refused" && Gorbag.Gold == afterGold, "contract, the agents' order: refused, its next one is dealt with as after a refused gift of gold (" + status + ": " + reason + "; " + Gorbag.Gold + ", with gold " + afterGold + ")");
        }

        private void OutOfAnAnswer()
        {
            Load();
            Filled();
            string orders = Path.Combine(_dir, "mordor", "orders");
            void Answers(int n, string rest)
            {
                string f = Path.Combine(orders, "poke-" + n + ".json");
                File.WriteAllText(f, "{\"poke\": " + n + ", \"summary\": \"Grain.\", \"orders\": [" + rest + "]}");
                Thread.Sleep(400);   // one still being written is left for the next look
                _enemys.Channel.Scan();
                Clock();
                _enemys.Channel.Scan();
                Clock();
            }
            Answers(7, Grain("lord_gothmog", "lord_shagrat", "\"41\"") + ", " + Grain("lord_gothmog", "lord_gorbag", "\"many\"") + ", " + Grain("lord_gothmog", "lord_ufthak", "20") + ", " + Grain("lord_gothmog", "lord_ufthak", "20"));
            _check(Loads.Count == 2 && Loads.Any(l => l.Lord == "lord_shagrat" && l.Amount == 41) && Loads.Any(l => l.Lord == "lord_ufthak" && l.Amount == 20) && Grain(Gothmog) == 39,
                   "grain.keeps-food: out of an agent's answer: 41 (in quotes) and 20 go, \"many\" doesn't, and the second 20 would leave him less than his three days (" + ShownAll + "; " + string.Join(" / ", NewLines("mordor")) + ")");
            int before = Loads.Count;
            Answers(8, Grain("lord_gorbag", "lord_ufthak", "51", ", \"keep_days\": \"5\"") + ", " + Grain("lord_gorbag", "lord_gothmog", "50", ", \"keep_days\": \"5\""));
            Answers(9, Grain("lord_shagrat", "lord_gothmog", "3", ", \"keep_days\": \"many\""));
            _check(!Loads.Any(l => l.Giver == "lord_shagrat"), "orders.unreadable: a number of days that is a word: the order is refused, not carried out with another number (" + ShownAll + "; " + NewLines("mordor").LastOrDefault() + ")");
            _check(Loads.Count == before + 1 && Loads.Any(l => l.Lord == "lord_gothmog" && l.Amount == 50), "grain.keep-days: a number of days in quotes counts too: 51 of 100 would leave him less than five days, 50 go (" + ShownAll + "; " + string.Join(" / ", NewLines("mordor")) + ")");
        }

        // ---------- the whole, by chance ----------

        /// <summary>One load as it has to stand by the rules.</summary>
        private sealed class Due
        {
            public Hero Giver, Lord;
            public string Realm;
            public int Amount;
            public double At, Hours;
            public bool Back;
        }

        /// <summary>
        /// Some hundred hours in which lords send each other grain, are taken, freed, shut in, killed, change sides, and the game is saved and loaded, all by chance; worked out here once more by the
        /// rules, and held against the inventories and what is on its way at every hour.
        /// </summary>
        private void ByChance()
        {
            var happened = new SortedDictionary<string, int>();
            void Note(string what) { happened.TryGetValue(what, out int n); happened[what] = n + 1; }
            string wrong = null;
            for (int seed = 1; seed <= 200 && wrong == null; seed++)
            {
                var r = new Random(seed);
                Anew(Start + (seed % 3 == 0 ? 0.35 : 0));
                if (Loads.Count > 0) { wrong = "still on its way as a new game begins: " + Loads.Count; break; }
                Hero[] all = { Me, Girion, Son, Brand, Hired, Cousin, Gothmog, Shagrat, Gorbag, Ufthak };
                var has = all.ToDictionary(h => h, h => r.Next(0, 300));
                foreach (Hero h in all) SetGrain(h, has[h]);
                var inside = new Dictionary<Hero, Settlement>();
                var due = new List<Due>();
                var told = new Dictionary<string, int> { ["grain_arrived"] = 0, ["grain_turned"] = 0, ["grain_back"] = 0, ["grain_lost"] = 0 };
                bool Dead(Hero h) => h == null || h.HeroState == Hero.CharacterStates.Dead;
                bool Leads(Hero h) => !Dead(h) && h.HeroState != Hero.CharacterStates.Prisoner && h.PartyBelongedTo?.LeaderHero == h;
                bool Reached(Hero h) => Leads(h) && !(inside.TryGetValue(h, out Settlement s) && s != null && Besieged.Contains(s));
                var steps = new Queue<string>();
                void Step(string s) { steps.Enqueue(s); if (steps.Count > 14) steps.Dequeue(); }

                for (int hour = 1; hour <= 260 && wrong == null; hour++)
                {
                    for (int k = r.Next(0, 4); k > 0; k--)
                    {
                        Hero h = all[r.Next(all.Length)];
                        switch (r.Next(15))
                        {
                            case 0: case 1: case 2: case 3: case 4: case 5:
                                Hero to = all[r.Next(1, all.Length)];   // nobody sends me any
                                if (r.Next(5) != 0) to = all.Skip(1).Where(x => x != h && x.Clan.Kingdom == h.Clan.Kingdom && Leads(x)).OrderBy(x => r.Next()).FirstOrDefault() ?? to;
                                int amount = r.Next(8) == 0 ? r.Next(-3, 1) : r.Next(1, 90);
                                double keep = r.Next(2) == 0 ? 0 : 3, way = r.Next(12) == 0 ? double.NaN : 2.5 * r.Next(1, 40) + (r.Next(4) == 0 ? 0.8 : 0);
                                Way = (a, b) => way;
                                InventoryOpen = r.Next(10) == 0;
                                bool can = h != to && Reached(h) && Reached(to) && h.Clan.Kingdom != null && h.Clan.Kingdom == to.Clan.Kingdom && amount > 0 && amount <= has[h] && has[h] - amount >= keep * 10 && !double.IsNaN(way) && !(h == Me && InventoryOpen);
                                if (h.Clan.Kingdom == null || to.Clan.Kingdom == null) break;   // what a giver without a realm may do is left open
                                GrainLoad sent = Send(h, to, amount, keep, h == Me ? "hand" : "agent", out string why);
                                Step(Now.ToString("0.##") + ": " + h.StringId + " sends " + amount + " to " + to.StringId + ", way " + way + ": " + (why ?? "sent"));
                                if (sent != null != can) { wrong = "sent " + (sent != null) + ", by the rules " + can; break; }
                                if (!can) { Note("refused"); break; }
                                has[h] -= amount;
                                due.Add(new Due { Giver = h, Lord = to, Realm = h.Clan.Kingdom.StringId, Amount = amount, At = Now + way / 2.5, Hours = way / 2.5 });
                                Note("sent");
                                break;
                            case 6: case 7:
                                if (Dead(h)) break;
                                if (h.HeroState == Hero.CharacterStates.Prisoner || h.PartyBelongedTo == null) { Freed(h); inside.Remove(h); if (h != Me) has[h] = 0; Step(h.StringId + " free"); }
                                else if (r.Next(5) == 0) { if (r.Next(3) == 0) LosesParty(h); else Captured(h); inside.Remove(h); if (h != Me) has[h] = 0; Step(h.StringId + " taken"); Note("taken"); }
                                break;
                            case 8: case 9:
                                if (!Leads(h)) break;
                                inside[h] = r.Next(3) == 0 ? null : r.Next(2) == 0 ? Castle : Town;
                                Put(h.PartyBelongedTo, "_currentSettlement", inside[h]);
                                Step(h.StringId + " in " + (inside[h]?.StringId ?? "the open"));
                                break;
                            case 10: case 11:
                                Settlement p = r.Next(2) == 0 ? Castle : Town;
                                if (!Besieged.Remove(p) && r.Next(3) == 0) Besieged.Add(p);
                                Step(p.StringId + (Besieged.Contains(p) ? " besieged" : " free"));
                                break;
                            case 12:
                                if (h.Clan == Me.Clan || r.Next(4) != 0) break;
                                Joins(h.Clan, h.Clan.Kingdom == My ? Mordor : My);
                                Step(h.Clan.StringId + " goes over");
                                Note("changed sides");
                                break;
                            case 13:
                                if (h == Me || Dead(h) || r.Next(9) != 0) break;
                                Dies(h);
                                has[h] = 0;
                                if (h.Clan.Leader == h && r.Next(3) != 0) Heads(h.Clan, all.FirstOrDefault(x => x.Clan == h.Clan && !Dead(x)));
                                Step(h.StringId + " dead, head " + (h.Clan.Leader?.StringId ?? "none"));
                                Note("dead");
                                break;
                            case 14:
                                JArray kept = Kept();
                                GrainGifts.Reset();
                                if (Loads.Count > 0) { wrong = "still on its way after Reset: " + Loads.Count; break; }
                                GrainGifts.AtLoad(kept);
                                Step("saved and loaded");
                                Note("saved and loaded");
                                break;
                        }
                        if (wrong != null) break;
                        if (r.Next(3) == 0) { Hero g = all[r.Next(all.Length)]; if (Leads(g)) { has[g] += 40; SetGrain(g, has[g]); } }
                    }
                    if (wrong != null) break;
                    double now = Math.Floor(Now) + 1;
                    At(now);
                    GrainGifts.Hour(now);
                    foreach (Due d in due.Where(d => d.At <= now + 1e-9).ToList())
                    {
                        if (!d.Back)
                        {
                            if (Reached(d.Lord) && d.Lord.Clan.Kingdom?.StringId == d.Realm) { has[d.Lord] += d.Amount; due.Remove(d); told["grain_arrived"]++; Note("given"); }
                            else { d.Back = true; d.At += d.Hours; told["grain_turned"]++; Note("turned round"); }
                            continue;
                        }
                        Hero whose = Dead(d.Giver) ? d.Giver.Clan.Leader : d.Giver;
                        if (Dead(whose)) { due.Remove(d); told["grain_lost"]++; Note("lost"); }
                        else if (Reached(whose)) { has[whose] += d.Amount; due.Remove(d); told["grain_back"]++; Note(whose == d.Giver ? "back" : "back to the clan's head"); }
                        else Note("an hour of waiting");
                    }
                    Hero off = all.FirstOrDefault(h => Leads(h) && Grain(h) != has[h]);
                    string By_(IEnumerable<string> l) => string.Join("; ", l.OrderBy(x => x, StringComparer.Ordinal));
                    string mine = By_(due.Select(d => d.Amount + " " + d.Giver.StringId + ">" + d.Lord.StringId + " " + (d.At > now ? d.At.ToString("0.00", CultureInfo.InvariantCulture) : "due") + (d.Back ? " back" : ""))),
                           its = By_(Loads.Select(d => d.Amount + " " + d.Giver + ">" + d.Lord + " " + (d.DueAt > now ? d.DueAt.ToString("0.00", CultureInfo.InvariantCulture) : "due") + (d.Back ? " back" : "")));
                    if (off != null) wrong = off.StringId + " has " + Grain(off) + ", by the rules " + has[off];
                    else if (mine != its) wrong = "on its way: " + its + ", by the rules: " + mine;
                    else if (Loads.Any(d => d.DueAt > now && !Near(d.ArrivesAt, Math.Ceiling(d.DueAt - 1e-6)))) wrong = "not the full hour: " + ShownAll;
                    else if (told.Any(t => Of(t.Key).Count != t.Value)) wrong = "told: " + string.Join(", ", told.Select(t => t.Key + " " + Of(t.Key).Count + " of " + t.Value));
                    else
                    {
                        Hero ask = all[r.Next(all.Length)], other = all.FirstOrDefault(x => x != ask && Leads(x));
                        if (other != null && Leads(ask) && ask.Clan.Kingdom != null && GrainGifts.Look(other, ask, 1, 0).Coming != due.Where(d => !d.Back && d.Lord == ask).Sum(d => d.Amount)) wrong = "coming to " + ask.StringId + ": " + GrainGifts.Look(other, ask, 1, 0).Coming;
                    }
                    if (wrong != null) wrong = "seed " + seed + ", hour " + now + ": " + wrong + "; before it: " + string.Join(", ", steps);
                }
                if (wrong != null && !wrong.StartsWith("seed", StringComparison.Ordinal)) wrong = "seed " + seed + ": " + wrong + "; before it: " + string.Join(", ", steps);
            }
            _check(wrong == null, "grain.arrives, grain.turns-back, grain.back-waits, grain.with-the-save: 200 games of 260 hours made by chance: every inventory, every load and every word told is as the rules have it (" + (wrong ?? string.Join(", ", happened.Select(h => h.Value + " " + h.Key))) + ")");
            string[] wanted = { "sent", "given", "turned round", "back", "back to the clan's head", "lost", "an hour of waiting", "saved and loaded", "changed sides", "taken", "dead" };
            _check(wrong != null || wanted.All(w => happened.TryGetValue(w, out int n) && n >= 5), "contract: and in those games all of it came to pass (" + string.Join(", ", wanted.Where(w => !happened.TryGetValue(w, out int n) || n < 5)) + ")");
        }
    }
}
