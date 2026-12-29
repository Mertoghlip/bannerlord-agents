using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameState;
using TaleWorlds.CampaignSystem.Map;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace BannerlordAgents
{
    /// <summary>One gift of grain under way: to the lord, on its way back, or waiting for its giver.</summary>
    internal sealed class GrainLoad
    {
        public int Id;
        /// <summary>The two heroes' ids, their names as they were when it was sent, the giver's clan and the realm both served then.</summary>
        public string Giver, Lord, GiverName, LordName, GiverClan, Realm;
        public int Amount;
        /// <summary>In-game hours: when it was sent, and to the minute when it falls due: there, or once it has turned round, back.</summary>
        public double SentAt, DueAt;
        /// <summary>The full hour at which it really is there, or back (GrainGifts.Hour comes once an hour): the one that is said and read.</summary>
        public double ArrivesAt => GrainGifts.FullHour(DueAt);
        /// <summary>It turned round, for this reason.</summary>
        public bool Back;
        public string Why;
        /// <summary>It is my own grain.</summary>
        public bool Mine;
        /// <summary>Who sent it: "hand", "lieutenant" or "agent".</summary>
        public string By;
    }

    /// <summary>Grain on its way to a lord, as the hourly copy holds it.</summary>
    internal sealed class GrainDue
    {
        public int Amount;
        public double ArrivesAt;
    }

    /// <summary>What sending grain would do; nothing has moved.</summary>
    internal sealed class GrainLook
    {
        /// <summary>Why it can't be sent; null when it can.</summary>
        public string Refusal;
        /// <summary>The grain the giver carries, how much of it may go, the grain on its way to the lord already, and how much more he can carry without being overloaded.</summary>
        public int Has, CanSend, Coming, LordRoom;
        /// <summary>Days of food: the giver's after it, the lord's now, and the lord's with this much more.</summary>
        public double GiverDays, LordDays, LordDaysAfter;
        /// <summary>How long the way takes, and the full in-game hour at which it is there (NaN: no way was looked for, or none found).</summary>
        public double Hours = double.NaN, ArrivesAt = double.NaN;
    }

    /// <summary>
    /// Gifts of grain (Dec 30, unit grain-gifts, the grain.* entries): grain leaves a giver's inventory and is in the inventory of another lord of his realm after the time a party at
    /// Speed would need along the game's own way between them. No party carries it on the map. What is under way stands in this list and in the file of orders beside each save, never in
    /// the save itself (CarryOn). It says and moves the same for all who send: my own hand, my lieutenant, and the agents' order (GrainOrder). Game's thread.
    /// </summary>
    internal static class GrainGifts
    {
        /// <summary>grain.speed: the speed sent grain travels at, as the game shows a party's speed.</summary>
        public const double Speed = Tools.ToolDef.GrainSpeed;
        /// <summary>grain.keep-days: the days of food a giver keeps for his own men when an order names no other number.</summary>
        public const double KeepDays = Tools.ToolDef.GrainKeepDays;

        /// <summary>Hours a party of speed 1 needs for a map unit (1.2, game.speed-in-an-hour), without the last digits of a float: a long way would else fall due just after its hour.</summary>
        private static readonly double HoursPerUnit = Math.Round(1.0 / Common.GamePace.UnitsPerSpeedHour, 5);

        /// <summary>The first full hour of the game on or after this one: what is due at 10:24 is given at 11:00.</summary>
        public static double FullHour(double due) => double.IsNaN(due) ? due : Math.Ceiling(due - 1e-6);

        private static readonly List<GrainLoad> Loads = new List<GrainLoad>();
        private static int _last;

        public static IReadOnlyList<GrainLoad> OnTheWay => Loads;

        // what the game is asked, each to be stood in for by the checks, which have no map and no models
        internal static Func<MobileParty, MobileParty, double> WayLength = GameWay;
        internal static Func<MobileParty, double> Eats = p => Math.Max(0, -p.FoodChange);
        internal static Func<MobileParty, double> Room = p => p.InventoryCapacity - p.TotalWeightCarried;
        internal static Func<bool> InventoryOpen = () => GameStateManager.Current?.GameStates.Any(s => s is InventoryState) == true;
        internal static Func<Settlement, bool> Besieged = s => s.IsUnderSiege;
        internal static Action<IFaction, string, string, string, bool> Tell = (realm, kind, text, party, record) => Notices.Order(realm, kind, text, party, record);

        // ---------- who and how much ----------

        /// <summary>The party he leads as a lord, or null.</summary>
        private static MobileParty Leads(Hero h)
        {
            MobileParty p = h?.PartyBelongedTo;
            return p != null && p.IsActive && p.LeaderHero == h && p.PartyComponent is LordPartyComponent ? p : null;
        }

        private static int Grain(MobileParty p) => p?.ItemRoster?.GetItemNumber(DefaultItems.Grain) ?? 0;

        public static int Has(Hero giver) => Grain(Leads(giver));

        /// <summary>The same for a party's row in the hourly copy.</summary>
        public static int Has(MobileParty p) => Grain(p);

        /// <summary>What is on its way to him, soonest first; null when nothing is.</summary>
        public static List<GrainDue> ComingTo(Hero lord)
        {
            if (Loads.Count == 0 || lord == null) return null;
            List<GrainDue> all = Loads.Where(l => !l.Back && l.Lord == lord.StringId).OrderBy(l => l.ArrivesAt).Select(l => new GrainDue { Amount = l.Amount, ArrivesAt = l.ArrivesAt }).ToList();
            return all.Count > 0 ? all : null;
        }

        /// <summary>Why nothing can be put into his inventory or taken out of it now; null when it can.</summary>
        private static string Shut(Hero h)
        {
            string name = Names.Hero(h);
            if (h.IsDead) return name + " is dead";
            if (h.IsPrisoner) return name + " is a prisoner";
            MobileParty p = Leads(h);
            if (p == null) return name + " is not leading a party";
            return p.CurrentSettlement is Settlement s && Besieged(s) ? name + " is inside " + Names.Settlement(s) + ", which is besieged" : null;
        }

        /// <summary>Why the lord can't be given any of this giver's grain now, whoever sends it; null when he can.</summary>
        private static string LordBar(IFaction realm, Hero lord)
        {
            if (lord.IsDead) return Names.Hero(lord) + " is dead";
            return realm == null || lord.MapFaction != realm ? Names.Hero(lord) + " is not of the realm the grain is from" : Shut(lord);
        }

        public static string Bar(Hero giver, Hero lord)
        {
            if (giver == null) return "there is nobody to take the grain from";
            if (lord == null) return "there is nobody to send the grain to";
            if (giver == lord) return Names.Hero(giver) + " can't send grain to himself";
            if (lord == Hero.MainHero) return "grain is sent to the lords of the realm, not to " + Names.Hero(lord) + ", the human player";
            return Shut(giver) ?? LordBar(giver.MapFaction, lord);
        }

        /// <summary>The days of food an order holds back (its keep_days; null: none given), within the limits every order's number is held to, and in words when that changed it.</summary>
        public static double Keep(double? asked, out string note)
        {
            note = null;
            if (asked == null || double.IsNaN(asked.Value)) return KeepDays;
            double keep = Math.Max(0, Math.Min(Tools.ToolDef.GrainKeepMost, asked.Value));
            if (keep != asked.Value) note = "keep_days " + Tools.ToolDef.Num(asked.Value) + " is taken as " + Tools.ToolDef.Num(keep) + " (it can be 0 to " + Tools.ToolDef.Num(Tools.ToolDef.GrainKeepMost) + ")";
            return keep;
        }

        private static double Days(double food, double eats) => eats > 0 ? Math.Max(0, food) / eats : double.PositiveInfinity;

        public static GrainLook Look(Hero giver, Hero lord, int amount, double keepDays)
        {
            var k = new GrainLook { Refusal = Bar(giver, lord) };
            MobileParty from = Leads(giver), to = Leads(lord);
            double keep = double.IsNaN(keepDays) ? KeepDays : Math.Max(0, keepDays);
            if (from != null)
            {
                double eats = Eats(from);
                k.Has = Grain(from);
                // all he eats counts for his men, not only grain; what must stay is rounded up, so that they are never short of it
                k.CanSend = (int)Math.Max(0, Math.Min(k.Has, Math.Floor(from.ItemRoster.TotalFood - keep * eats + 1e-6)));
                k.GiverDays = Days(from.ItemRoster.TotalFood - amount, eats);
            }
            if (to != null)
            {
                double eats = Eats(to), weight = DefaultItems.Grain.Weight;
                k.LordDays = Days(to.ItemRoster.TotalFood, eats);
                k.LordDaysAfter = Days(to.ItemRoster.TotalFood + (double)Math.Max(0, amount), eats);
                k.LordRoom = weight > 0 ? (int)Math.Min(int.MaxValue, Math.Floor(Math.Max(0, Room(to)) / weight + 1e-6)) : int.MaxValue;
                k.Coming = Loads.Where(l => !l.Back && l.Lord == lord.StringId).Sum(l => l.Amount);
            }
            if (k.Refusal != null) return k;
            if (amount < 1) { k.Refusal = "it needs an amount: how much grain to send"; return k; }
            if (amount > k.CanSend)
            {
                string name = Names.Hero(giver);
                k.Refusal = k.Has == 0 ? name + " has no grain to send"
                          : name + " has " + Text.N(k.Has) + " grain" + (amount > k.Has ? ", not " + Text.N(amount) : "") + ", and could send " + (k.CanSend < k.Has ? (k.CanSend == 0 ? "none" : Text.N(k.CanSend)) + " of it" + Kept(keep) : "all " + Text.N(k.Has));
                return k;
            }
            double way = WayLength(from, to);
            if (double.IsNaN(way) || double.IsInfinity(way) || way < 0) { k.Refusal = "there is no way over land from " + Names.Hero(giver) + " to " + Names.Hero(lord); return k; }
            k.Hours = way / Speed * HoursPerUnit;
            k.ArrivesAt = FullHour(CampaignTime.Now.ToHours + k.Hours);
            return k;
        }

        private static string Kept(double days) => ", for " + days.ToString("0.#", Text.Inv) + (days == 1 ? " day" : " days") + " of food must stay with his own men";

        // ---------- sending ----------

        public static GrainLoad Send(Hero giver, Hero lord, int amount, double keepDays, string by, out string refusal)
        {
            bool mine = giver != null && giver == Hero.MainHero;
            // an open inventory puts the goods back as they were when it was opened, if what was done in it is undone: the grain would be there twice
            if (mine && InventoryOpen()) { refusal = "an inventory is open; close it first"; return null; }
            GrainLook k = Look(giver, lord, amount, keepDays);
            refusal = k.Refusal;
            if (refusal != null) return null;
            MobileParty from = Leads(giver);
            if (!Put(from, -amount)) { refusal = "the game did not take the grain out of " + Names.Hero(giver) + "'s inventory"; return null; }
            var l = new GrainLoad
            {
                Id = ++_last, Giver = giver.StringId, Lord = lord.StringId, GiverName = Names.Hero(giver), LordName = Names.Hero(lord), GiverClan = giver.Clan?.StringId, Realm = giver.MapFaction?.StringId,
                Amount = amount, SentAt = CampaignTime.Now.ToHours, DueAt = CampaignTime.Now.ToHours + k.Hours, Mine = mine, By = by
            };
            Loads.Add(l);
            Diag.Count("grain:sent");
            Diag.Event("grain", "sent", new { id = l.Id, giver = l.Giver, lord = l.Lord, amount, by, hours = Math.Round(k.Hours, 2), arrives = Text.When(l.ArrivesAt), left = Grain(from), lord_days = Said(k.LordDays), lord_room = k.LordRoom });
            if (mine)
            {
                bool hand = by == "hand";
                Ui.Say((hand ? "You sent " : "Your lieutenant sent ") + Text.N(amount) + (hand ? "" : " of your") + " grain to " + l.LordName + ". It arrives " + Text.When(l.ArrivesAt) + ", in " + HoursText(k.Hours) + ". You have "
                       + Text.N(Grain(from)) + " left.", Colors.Yellow);
                Told(l, "grain_sent", l.GiverName + " sent " + Text.N(amount) + " grain to " + Lord(l) + "; it arrives " + Text.When(l.ArrivesAt) + ".", true);
                if (hand) Recorder.OnGrainSent(lord, amount, k.Hours);
            }
            return l;
        }

        private static double? Said(double days) => double.IsInfinity(days) || double.IsNaN(days) ? (double?)null : Math.Round(days, 1);

        internal static string HoursText(double hours)
        {
            int h = (int)Math.Round(hours);
            return h < 1 ? "less than an hour" : "about " + Text.N(h) + (h == 1 ? " hour" : " hours");
        }

        /// <summary>
        /// Grain into a party's inventory, or out of it. The game tells others of the change after it is made, and one of them can fail then: what counts is what lies in the inventory.
        /// </summary>
        private static bool Put(MobileParty p, int amount)
        {
            int had = Grain(p);
            try { p.ItemRoster.AddToCounts(DefaultItems.Grain, amount); }
            catch (Exception e) { Diag.Error("moving grain", e); }
            return Grain(p) == had + amount;
        }

        // ---------- under way ----------

        /// <summary>What falls due by now: given to the lord, turned round, or given back. Nothing is due twice in one hour.</summary>
        public static void Hour(double now)
        {
            if (Loads.Count == 0) return;
            foreach (GrainLoad l in Loads.Where(x => now >= x.ArrivesAt - 1e-6).ToList())
            {
                try { if (l.Back) Return(l); else Arrive(l); }
                catch (Exception e) { Diag.Error("a gift of grain that is due", e); }   // it stays on the list and is tried again next hour
            }
        }

        private static void Arrive(GrainLoad l)
        {
            Hero lord = Hero.Find(l.Lord);
            // he need only be of the realm it was sent in: what has become of the giver doesn't matter (grain.arrives)
            string why = lord == null ? l.LordName + " is gone" : LordBar(lord.MapFaction?.StringId == l.Realm ? lord.MapFaction : null, lord);
            MobileParty p = why == null ? Leads(lord) : null;
            if (why == null && !Put(p, l.Amount)) why = "the game did not put it into " + l.LordName + "'s inventory";
            if (why == null)
            {
                Loads.Remove(l);
                Diag.Count("grain:arrived");
                Diag.Event("grain", "arrived", new { id = l.Id, giver = l.Giver, lord = l.Lord, amount = l.Amount, party = p.StringId });
                if (l.Mine) Ui.Say("Your " + Text.N(l.Amount) + " grain has reached " + l.LordName + ".", Colors.Yellow);
                Told(l, "grain_arrived", l.GiverName + "'s " + Text.N(l.Amount) + " grain reached " + Lord(l) + ".", true, p.StringId);
                return;
            }
            // the way back takes as long as the way there, counted from the hour it was to be there
            l.Back = true;
            l.Why = why;
            l.DueAt += l.DueAt - l.SentAt;
            Diag.Count("grain:turned round");
            Diag.Event("grain", "turned round", new { id = l.Id, giver = l.Giver, lord = l.Lord, amount = l.Amount, why, back = Text.When(l.ArrivesAt) });
            if (l.Mine) Ui.Say("Your " + Text.N(l.Amount) + " grain could not be given to " + l.LordName + ": " + why + ". It has turned round and is back with you " + Text.When(l.ArrivesAt) + ".", Colors.Red);
            Told(l, "grain_turned", l.GiverName + "'s " + Text.N(l.Amount) + " grain could not be given to " + Lord(l) + ": " + why + ". It has turned round and is back with him " + Text.When(l.ArrivesAt) + ".", l.Mine);
        }

        private static void Return(GrainLoad l)
        {
            Hero giver = Hero.Find(l.Giver), to = giver;
            if (giver == null || giver.IsDead)
            {
                Clan clan = giver?.Clan ?? (l.GiverClan == null ? null : Clan.FindFirst(c => c.StringId == l.GiverClan));
                to = clan?.Leader;
                if (to == null || to.IsDead)
                {
                    Loads.Remove(l);
                    Diag.Count("grain:lost");
                    Diag.Event("grain", "lost", new { id = l.Id, giver = l.Giver, clan = l.GiverClan, amount = l.Amount });
                    string lost = Text.N(l.Amount) + " grain that " + l.GiverName + " had sent to " + Lord(l) + " is lost: he is dead, and his clan has no head to take it back.";
                    if (l.Mine) Ui.Say(lost, Colors.Red);
                    Told(l, "grain_lost", lost, l.Mine);
                    return;
                }
            }
            // it waits while he can't take it
            if (Shut(to) != null) return;
            MobileParty p = Leads(to);
            if (!Put(p, l.Amount)) throw new InvalidOperationException("the game did not put " + l.Amount + " grain back into " + to.StringId + "'s inventory");
            Loads.Remove(l);
            Diag.Count("grain:back");
            Diag.Event("grain", "back", new { id = l.Id, giver = l.Giver, given_to = to.StringId, amount = l.Amount });
            string heir = to == giver ? "" : ", the head of his clan, since he is dead";
            if (l.Mine) Ui.Say("The " + Text.N(l.Amount) + " grain that could not be given to " + l.LordName + " is back" + (to == Hero.MainHero ? " with you." : " with " + Names.Hero(to) + heir + "."), Colors.Yellow);
            Told(l, "grain_back", l.GiverName + "'s " + Text.N(l.Amount) + " grain that could not be given to " + Lord(l) + " is back with " + (to == giver ? "him" : Names.Hero(to) + " [" + to.StringId + "]" + heir) + ".", l.Mine, p.StringId);
        }

        private static string Lord(GrainLoad l) => l.LordName + " [" + l.Lord + "]";

        /// <summary>To the realm it was sent in, and to no other, wherever the two serve by now. record: only into its history.</summary>
        private static void Told(GrainLoad l, string kind, string text, bool record, string party = null)
        {
            IFaction realm = new[] { Hero.Find(l.Giver)?.MapFaction, Hero.Find(l.Lord)?.MapFaction, Bridge.SeatOf(l.Realm) }.FirstOrDefault(f => f != null && f.StringId == l.Realm);
            if (realm != null) Tell(realm, kind, text, party, record);
        }

        // ---------- the way ----------

        /// <summary>
        /// The length of the way the game would lead a party from one to the other now, asked as it asks for a marching party's own (MobileParty.ComputePath); NaN when it finds none.
        /// The straight line stands in only when the game can't be asked.
        /// </summary>
        private static double GameWay(MobileParty from, MobileParty to)
        {
            Vec2 a = from.Position.ToVec2(), b = to.Position.ToVec2();
            try
            {
                PathFaceRecord fa = from.CurrentNavigationFace, fb = to.CurrentNavigationFace;
                if (fa.FaceIndex == fb.FaceIndex) return a.Distance(b);
                int[] closed = Campaign.Current.Models.PartyNavigationModel.GetInvalidTerrainTypesForNavigationType(MobileParty.NavigationType.Default);
                var way = new NavigationPath();
                if (!Campaign.Current.MapSceneWrapper.GetPathBetweenAIFaces(fa, fb, a, b, 0.3f, way, closed, 2f, from.GetRegionSwitchCostFromSeaToLand(), from.GetRegionSwitchCostFromLandToSea())) return double.NaN;
                double length = 0;
                Vec2 at = a;
                for (int i = 0; i < way.Size; i++) { length += at.Distance(way.PathPoints[i]); at = way.PathPoints[i]; }
                return length + at.Distance(b);
            }
            catch (Exception e)
            {
                Diag.Error("asking the game for the way of a gift of grain", e);
                return a.Distance(b);
            }
        }

        // ---------- over a save ----------

        /// <summary>At a load, before the save's own are taken: nothing is under way.</summary>
        public static void Reset()
        {
            Loads.Clear();
            _last = 0;
        }

        public static JArray KeepForSave()
            => new JArray(Loads.Select(l => new JObject
            {
                ["id"] = l.Id, ["giver"] = l.Giver, ["giver_name"] = l.GiverName, ["clan"] = l.GiverClan, ["lord"] = l.Lord, ["lord_name"] = l.LordName, ["realm"] = l.Realm, ["amount"] = l.Amount,
                ["sent_at"] = l.SentAt, ["due_at"] = l.DueAt, ["back"] = l.Back, ["why"] = l.Why, ["mine"] = l.Mine, ["by"] = l.By
            }));

        /// <summary>
        /// How much is under way, for the save's note in the history (History.NoteFor): of each realm, and of my own grain. The note is a file of its own, so a load whose orders file is
        /// missing still knows what is lost with it; the note of a save from before Dec 30 says nothing.
        /// </summary>
        public static JObject InSave()
        {
            var realms = new JObject();
            foreach (IGrouping<string, GrainLoad> g in Loads.GroupBy(l => l.Realm ?? "")) realms[g.Key] = g.Sum(l => l.Amount);
            return new JObject { ["realms"] = realms, ["mine"] = Loads.Where(l => l.Mine).Sum(l => l.Amount) };
        }

        /// <summary>What was under way when the loaded save was made (null: nothing, or a save from before Dec 30).</summary>
        public static void AtLoad(JArray kept)
        {
            Reset();
            foreach (JToken t in kept ?? new JArray())
            {
                try
                {
                    var o = (JObject)t;
                    var l = new GrainLoad
                    {
                        Id = (int)o["id"], Giver = (string)o["giver"], GiverName = (string)o["giver_name"], GiverClan = (string)o["clan"], Lord = (string)o["lord"], LordName = (string)o["lord_name"], Realm = (string)o["realm"],
                        Amount = (int)o["amount"], SentAt = (double)o["sent_at"], DueAt = (double)o["due_at"], Back = (bool?)o["back"] ?? false, Why = (string)o["why"], Mine = (bool?)o["mine"] ?? false, By = (string)o["by"]
                    };
                    if (l.Giver == null || l.Lord == null || l.Amount < 1) throw new FormatException("a gift of grain without its giver, its lord or an amount");
                    Loads.Add(l);
                    _last = Math.Max(_last, l.Id);
                }
                catch (Exception e) { Diag.Error("a gift of grain under way in the save", e); }
            }
            if (Loads.Count > 0) Diag.Event("grain", "carried on", new { loads = Loads.Count, grain = Loads.Sum(l => l.Amount) });
        }
    }
}
