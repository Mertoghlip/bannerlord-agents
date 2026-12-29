using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace BannerlordAgents
{
    /// <summary>One lord of my realm in the list of whom I can send grain.</summary>
    internal sealed class GrainRow
    {
        public Hero Lord;
        /// <summary>What the list says of him; and why he can't be chosen (null: he can).</summary>
        public string Line, Bar;
    }

    /// <summary>
    /// Grain sent by my own hand (Dec 30, unit my-grain, the lieutenant.grain-* entries): the button in my lieutenant's window (LieutenantVM.ExecuteGrain) asks me three things in the game's
    /// own boxes, to whom, how much, and whether I am sure. Each box holds the game still, and the next is put before the last is gone, so the clock never runs between them; I can stop at
    /// each. A lord can die, be taken or change sides at any time, so from box to box goes his id alone, and he is looked up anew. What may be sent, and the sending, are the shared
    /// part's (GrainGifts). Game's thread.
    /// </summary>
    internal static class GrainHand
    {
        // ---------- the boxes ----------

        /// <summary>The button: the first question, or why there is none.</summary>
        public static void Open() => Safely(() =>
        {
            string bar = Bar();
            if (bar != null) { Nothing(bar); return; }
            List<InquiryElement> lords = Lords().Select(r => new InquiryElement(r.Lord.StringId, r.Line, null, r.Bar == null, Hint(r.Bar))).ToList();
            MBInformationManager.ShowMultiSelectionInquiry(new MultiSelectionInquiryData("Send grain to whom?", "You have " + Text.N(GrainGifts.Has(Hero.MainHero)) + " grain. Whose food ends first stands at the top.", lords, true, 1, 1, "Next", "Stop",
                chosen => Safely(() => HowMuch(chosen?.FirstOrDefault()?.Identifier as string)), _ => { }, "", true), true);
        });

        private static void HowMuch(string id)
        {
            Hero lord = id != null ? Hero.Find(id) : null;
            string no = GrainGifts.Look(Hero.MainHero, lord, 1, 0).Refusal;   // the list didn't look for a way
            if (no != null) { Nothing(no); return; }
            InformationManager.ShowTextInquiry(new TextInquiryData("Grain for " + Names.Hero(lord), Before(lord), true, true, "Next", "Stop", typed => Safely(() => Sure(id, typed)), () => { }, false, typed =>
            {
                string wrong = Read(typed, out _);
                return Tuple.Create(wrong == null, Hint(wrong));
            }), true);
        }

        private static void Sure(string id, string typed)
        {
            if (Read(typed, out int amount) != null) { HowMuch(id); return; }
            Hero lord = Hero.Find(id);
            string no = GrainGifts.Look(Hero.MainHero, lord, amount, 0).Refusal;
            if (no != null) { Nothing(no); return; }
            bool said = false;
            InformationManager.ShowInquiry(new InquiryData("Send " + Text.N(amount) + " grain to " + Names.Hero(lord) + "?", Question(lord, amount), true, true, "Send it", "Stop", () => Safely(() =>
            {
                if (said) return;   // one question is one gift, whatever calls its yes again
                said = true;
                string late = Yes(Hero.Find(id), amount);
                if (late != null) Nothing(late);
            }), () => { }), true);
        }

        private static void Nothing(string why) => InformationManager.ShowInquiry(new InquiryData("No grain is sent", Sentence(why), true, false, "OK", null, null, null), true);

        /// <summary>A box calls back in the middle of the game's own handling of it.</summary>
        private static void Safely(Action what)
        {
            try { what(); }
            catch (Exception e) { Diag.Error("sending grain by hand", e); }
        }

        /// <summary>Under a line that can't be chosen, or a button that can't be pressed; braces mean something to the game's texts.</summary>
        private static string Hint(string why) => why == null ? null : Sentence(why).Replace('{', '(').Replace('}', ')');
        private static string Sentence(string why) => why.Length == 0 ? why : char.ToUpper(why[0], CultureInfo.InvariantCulture) + why.Substring(1).TrimEnd('.') + ".";

        // ---------- what they say ----------

        /// <summary>Why I can't send any grain at all now; null when I can.</summary>
        public static string Bar()
            => Shut("you are", "you lead") ?? (!(Hero.MainHero.MapFaction is Kingdom) ? "you serve no realm, and grain goes to the lords of your own" : GrainGifts.InventoryOpen() ? "an inventory or a trade is open: close it first" : GrainGifts.Has(Hero.MainHero) < 1 ? "you have no grain" : Leaders().Count == 0 ? "no other lord of your realm leads a party now" : null);

        internal static bool Leads(Hero h) => h?.PartyBelongedTo is MobileParty p && p.IsActive && p.LeaderHero == h && p.PartyComponent is LordPartyComponent;

        /// <summary>Why I am in no place to send any; null when I am. are, lead: of whom it speaks, me or my lieutenant's ruler.</summary>
        internal static string Shut(string are, string lead)
        {
            Hero me = Hero.MainHero;
            if (me.IsPrisoner) return are + " a prisoner";
            if (!Leads(me)) return lead + " no party";
            return me.PartyBelongedTo.CurrentSettlement is Settlement s && GrainGifts.Besieged(s) ? are + " inside " + Names.Settlement(s) + ", which is besieged" : null;
        }

        /// <summary>The other lords of my realm who lead a party. A companion of mine who leads one stands in no clan's list of lords, so the parties are gone through as well.</summary>
        private static List<Hero> Leaders()
        {
            Hero me = Hero.MainHero;
            IEnumerable<Hero> lords = MobileParty.AllLordParties.Select(p => p.LeaderHero);
            if (me.MapFaction is Kingdom realm) lords = lords.Concat(realm.Clans.SelectMany(c => c.Heroes));
            return lords.Where(h => h != null && h != me && Leads(h) && h.MapFaction == me.MapFaction).Distinct().ToList();
        }

        /// <summary>The list, him whose food ends first at the top. It looks for no ways, which would take long for a hundred lords.</summary>
        public static List<GrainRow> Lords()
        {
            Hero me = Hero.MainHero;
            return Leaders().Select(h => (Lord: h, Look: GrainGifts.Look(me, h, 0, 0))).OrderBy(x => x.Look.LordDays).ThenBy(x => Names.Hero(x.Lord), StringComparer.Ordinal).Select(x => new GrainRow
            {
                Lord = x.Lord, Bar = GrainGifts.Bar(me, x.Lord),
                Line = Names.Hero(x.Lord) + ": " + Text.N(x.Lord.PartyBelongedTo.MemberRoster?.TotalManCount ?? 0) + " men, food for " + Days(x.Look.LordDays) + ", " + (x.Look.Coming > 0 ? Text.N(x.Look.Coming) : "no") + " grain on its way"
            }).ToList();
        }

        /// <summary>Over the box I type the amount in.</summary>
        public static string Before(Hero lord)
        {
            GrainLook k = GrainGifts.Look(Hero.MainHero, lord, 1, 0);
            string name = Names.Hero(lord);
            return "You have " + Text.N(k.Has) + " grain.\n" + name + " has food for " + Days(k.LordDays) + " and can carry " + Text.N(k.LordRoom) + " grain more. "
                   + (k.Coming > 0 ? Text.N(k.Coming) + " grain is" : "No grain is") + " on its way to him already.\n"
                   + (double.IsNaN(k.Hours) ? "No way over land was found from you to him." : "Yours would take " + GrainGifts.HoursText(k.Hours) + ".") + "\n\nHow much do you send?";
        }

        /// <summary>What I typed as an amount; null, or what is wrong with it.</summary>
        public static string Read(string typed, out int amount)
        {
            amount = 0;
            string t = (typed ?? "").Trim();
            if (t.Length == 0) return "type how much grain to send";
            if (!t.All(c => c >= '0' && c <= '9')) return "that is no whole number: type digits alone, such as 40";
            if (t.All(c => c == '0')) return "it has to be at least 1";
            int has = GrainGifts.Has(Hero.MainHero);
            if (!int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n > has) return "you have only " + Text.N(has) + " grain";
            amount = n;
            return null;
        }

        /// <summary>The last question.</summary>
        public static string Question(Hero lord, int amount)
        {
            GrainLook k = GrainGifts.Look(Hero.MainHero, lord, amount, 0);
            string name = Names.Hero(lord), send = "You send " + Text.N(amount) + " grain to " + name + ". It leaves your inventory now and can't be called back.\n\n";
            if (k.Refusal != null) return send + "It can't be sent now: " + k.Refusal + ".";
            double least = GrainGifts.Keep(null, out _);
            return send + "It arrives " + Text.When(k.ArrivesAt) + ", in " + GrainGifts.HoursText(k.Hours) + ". " + name + " has food for " + Days(k.LordDays) + " now, and for " + Days(k.LordDaysAfter) + " with it."
                   + (amount > k.LordRoom ? " He can carry only " + Text.N(k.LordRoom) + " grain more, so " + Text.N(amount - k.LordRoom) + " of it is more than he can carry." : "")
                   + "\n\nWithout it your own food lasts " + Days(k.GiverDays) + "." + (k.GiverDays < least ? " Beware: that is less than the " + Days(least) + " every other giver has to keep." : "");
        }

        /// <summary>My yes: it is sent (null), or why nothing left my inventory.</summary>
        public static string Yes(Hero lord, int amount)
            => GrainGifts.Send(Hero.MainHero, lord, amount, 0, "hand", out string refusal) != null ? null : refusal ?? "the game did not send it";

        /// <summary>Days of food in words, never more than there are.</summary>
        internal static string Days(double days)
        {
            if (double.IsInfinity(days)) return "any number of days";
            double d = Math.Floor(Math.Max(0, days) * 10 + 1e-6) / 10;
            return d.ToString("#,0.#", Text.Inv) + (d == 1 ? " day" : " days");
        }
    }
}
