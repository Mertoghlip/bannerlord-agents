using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.Battle
{
    /// <summary>Why no further answer comes in this battle: what a battle room writes the moment it knows (contract battle-stops, section 1). No game types.</summary>
    internal sealed class BattleStop
    {
        internal const string File = "stopped.json";
        /// <summary>plan (my own setting), limit (the plan is used up), sign-in, calls, failed.</summary>
        public string Kind, Why;

        // the battle room's own reasons begin so
        internal const string LimitReached = "the usage limit of the Claude subscription is reached", IsSignedOut = "Claude Code is signed out", CallsReached = "the limit of calls for one battle is reached", UsedUp = "the Claude plan is used";

        /// <summary>Which of its reasons this is, for what I am told to do about it.</summary>
        internal static BattleStop Of(string why)
        {
            why = string.IsNullOrWhiteSpace(why) ? "no reason was given" : why.Trim();
            bool Begins(string with) => why.StartsWith(with, StringComparison.Ordinal);
            string kind = why.IndexOf("credit balance", StringComparison.OrdinalIgnoreCase) >= 0 ? "failed" : Begins(LimitReached) || Begins(UsedUp + " up") ? "limit" : Begins(IsSignedOut) ? "sign-in" : Begins(CallsReached) ? "calls" : Begins(UsedUp) ? "plan" : "failed";
            return new BattleStop { Kind = kind, Why = why };
        }

        /// <summary>Null when it can't be read. A kind nobody knows counts as failed: then I'm told at least why.</summary>
        internal static BattleStop Read(string json)
        {
            JObject o;
            try { o = JToken.Parse(json ?? "") as JObject; }
            catch (JsonException) { return null; }
            if (o == null) return null;
            string Text(string name) => o[name] is JValue v && v.Type == JTokenType.String && ((string)v).Trim().Length > 0 ? ((string)v).Trim() : null;
            string kind = Text("kind")?.ToLowerInvariant();
            return new BattleStop { Kind = kind == "plan" || kind == "limit" || kind == "sign-in" || kind == "calls" ? kind : "failed", Why = Text("why") ?? "no reason was given" };
        }
    }

    /// <summary>What I read when one of the two agents of a battle has stopped: what and why, who leads those men now, and what I can do.</summary>
    internal static class BattleStops
    {
        /// <summary>mine: my lieutenant, else the enemy's agent. led: it had the enemy's army. told: the kind I was told of in this battle already, by the other one; null: none. more: said right after the reason, before the advice, which the game's chat may cut.</summary>
        internal static string Words(bool mine, BattleStop stop, bool led, string told, string more = null)
        {
            bool same = told != null && string.Equals(told, stop.Kind, StringComparison.OrdinalIgnoreCase);
            return (mine ? "Your lieutenant has stopped" : "The enemy's agent has stopped") + (same ? " for the same reason. " : ": " + stop.Why.TrimEnd('.', ' ') + ". ") + (more == null ? "" : more + " ")
                + (mine ? "Your men keep the orders they have, and only you give new ones." : led ? "The game's AI leads the enemy's army again." : "The game's AI leads the enemy's army.")
                + (same ? "" : " " + Do(stop.Kind));
        }

        private static string Do(string kind)
        {
            switch (kind)
            {
                case "plan": return "That limit is yours (usage_most, one for each of the two agents): any chat can change it for you. It counts from the next battle.";
                case "limit": return "Nothing in the game can lift that: the plan fills up again by itself. The next battle tries again.";
                case "sign-in": return "Sign in to Claude Code again. It counts from the next battle.";
                case "calls": return "That limit is yours (calls_most, for one battle). The next battle begins anew.";
                default: return "The next battle tries again. If it happens there too, tell any chat.";
            }
        }
    }
}
