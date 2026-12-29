using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>Whether an order out of a task may be given; if so, as it is given, with the card's limit in it.</summary>
    internal sealed class FrontVerdict
    {
        public bool Allowed;
        public string Why;
        public JObject Order;
    }

    /// <summary>What a task may do without asking me (unit front-card).</summary>
    internal static class FrontRules
    {
        public static FrontVerdict Judge(JObject order, FrontCard card, FrontWorld w) => throw new NotImplementedException();
    }
}
