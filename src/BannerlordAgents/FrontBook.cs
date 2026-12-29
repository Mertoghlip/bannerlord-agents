using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>The task that runs and the card that waits for my yes (unit front-card).</summary>
    internal sealed class FrontBook
    {
        public FrontCard Running { get; private set; }
        public FrontCard Shown { get; private set; }

        public void Show(FrontCard card, int chat) => throw new NotImplementedException();
        public string Begin(FrontCard asked, int chat, bool typed, int read, double hours) => throw new NotImplementedException();
        public string Change(JObject fields, int chat, bool typed, FrontWorld w) => throw new NotImplementedException();
        public void End(string why) => throw new NotImplementedException();
        public void Leaves(string lord, string why) => throw new NotImplementedException();
        public void Struck(string lord, string why) => throw new NotImplementedException();
        public List<string> News() => throw new NotImplementedException();
        public JObject KeepForSave() => throw new NotImplementedException();
        public void AtLoad(JObject kept) => throw new NotImplementedException();
        public void Clear() => throw new NotImplementedException();
    }
}
