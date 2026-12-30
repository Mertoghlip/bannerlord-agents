using System;
using TaleWorlds.CampaignSystem;

namespace BannerlordAgents
{
    /// <summary>
    /// The agents' order for a gift of grain (Dec 30, unit grain-gifts): {"do": "grain", "lord": giver, "target": lord, "amount": 40, "keep_days": 3}. It sends through GrainGifts and is
    /// no order for the giver, who keeps the one he holds; its next order (then) starts at once, as after a gift of gold. My own grain is none of its business: an order that names me as
    /// the giver goes to my lieutenant's part (ForRuler), which looks itself whether it came out of its answer to my words. Game's thread.
    /// </summary>
    internal static class GrainOrder
    {
        public const string Verb = "grain";
        /// <summary>How the lieutenant names me as the giver; my own id does as well.</summary>
        public const string Ruler = "ruler";

        public delegate string RulersGrain(AgentChannel.AgentOrder a, Kingdom realm, bool shadow, ref string status);

        /// <summary>My lieutenant's part. While there is none, no order takes grain from me.</summary>
        public static RulersGrain ForRuler;

        /// <summary>Am I meant, by the lieutenant's word for me or by my own id?</summary>
        private static bool IsRuler(string word)
        {
            string w = (word ?? "").Trim().Trim('[', ']').Trim();
            return string.Equals(w, Ruler, StringComparison.OrdinalIgnoreCase) || w.Length > 0 && string.Equals(w, Hero.MainHero?.StringId, StringComparison.OrdinalIgnoreCase);
        }

        public static bool Is(string verb) => string.Equals((verb ?? "").Trim(), Verb, StringComparison.OrdinalIgnoreCase);

        public static string Issue(AgentChannel.AgentOrder a, Kingdom realm, string source, bool forceLive, ref string status)
        {
            string mode = Orders.ModeOf(realm);
            bool shadow = !forceLive && mode == "shadow";
            string error = null;
            Hero giver = IsRuler(a.Lord) ? Hero.MainHero : Orders.FindHero(realm, a.Lord, out error);
            if (giver == null) return error ?? "there is nobody to take the grain from";
            string to = (a.Target ?? a.At ?? "").Trim();
            Hero lord = to.Length == 0 ? null : IsRuler(to) ? Hero.MainHero : Orders.FindHero(realm, to, out error);
            if (lord != null && lord == Hero.MainHero) return "grain is sent to the lords of the realm, not to " + Names.Hero(lord) + ", the human player";
            if (giver == Hero.MainHero) return ForRuler != null ? ForRuler(a, realm, shadow, ref status) : "no order takes grain from " + Names.Hero(giver) + ", the human player";
            if (to.Length == 0) return "grain needs \"target\": the lord of your realm who gets it, and \"amount\"";
            if (lord == null) return error;
            if (!a.Settings.TryGetValue("amount", out double want) || double.IsNaN(want) || want < 1 || want > int.MaxValue) return "grain needs \"amount\": how much grain to send";
            int amount = (int)Math.Round(want);
            double keep = GrainGifts.Keep(a.Settings.TryGetValue("keep_days", out double d) ? d : (double?)null, out string note);
            GrainLook k = GrainGifts.Look(giver, lord, amount, keep);
            if (k.Refusal != null) return k.Refusal + (note != null ? ". " + note : "");
            if (!shadow && !(forceLive || (mode == "live" && Orders.ObeysAgent(giver)))) return Orders.NotYours(giver);
            string text = Who(giver) + (shadow ? " would send " : " sends ") + Text.N(amount) + " grain to " + Who(lord) + ": it arrives " + Text.When(k.ArrivesAt) + ", in " + GrainGifts.HoursText(k.Hours) + ". " + Facts(giver, lord, amount, k) + (note != null ? ". " + note : "");
            if (shadow) { status = "checked"; return "valid: " + text + " (shadow mode: not carried out)"; }
            GrainLoad sent = GrainGifts.Send(giver, lord, amount, keep, "agent", out string refusal);
            if (sent == null) return refusal;
            Diag.Count("order:grain");
            Diag.Event("order", "grain", new { giver = giver.StringId, lord = lord.StringId, amount, keep_days = keep, load = sent.Id, source = a.File, poke = a.Poke });
            status = "applied";
            return text + Orders.GiftAfter(giver, a, realm, source, forceLive);
        }

        private static string Who(Hero h) => Names.Hero(h) + " [" + h.StringId + "]";

        /// <summary>The food of both, and what the lord can carry when it is less than he gets, for an order's answer: facts only, without the last full stop.</summary>
        internal static string Facts(Hero giver, Hero lord, int amount, GrainLook k)
        {
            string name = Names.Hero(lord);
            return name + " has food for " + DaysText(k.LordDays) + " now, " + DaysText(k.LordDaysAfter) + " with this grain"
                   + (k.Coming > 0 ? ", and " + Text.N(k.Coming) + " more grain is on its way to him already" : "")
                   + (amount > k.LordRoom ? ". He can carry only " + Text.N(k.LordRoom) + " more grain now: a lord who is overloaded throws away what weighs him down, food beyond twenty days' worth too" : "")
                   + ". " + Names.Hero(giver) + " keeps food for " + DaysText(k.GiverDays);
        }

        private static string DaysText(double days)
        {
            if (double.IsInfinity(days)) return "any time";
            double d = Math.Floor(days * 10) / 10;
            return d.ToString(d < 10 ? "0.#" : "0", Text.Inv) + (d == 1 ? " day" : " days");
        }
    }
}
