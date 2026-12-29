using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>When a task looks at its front: danger at once, all else together, and never more answers in an hour than I allow (unit front-wakes). It reads no clock of its own.</summary>
    internal sealed class FrontClock
    {
        public void Add(FrontNews n) => throw new NotImplementedException();
        public string Due(double hours, DateTime real) => throw new NotImplementedException();
        public List<FrontNews> Take() => throw new NotImplementedException();
        public void Looked(double hours, DateTime real) => throw new NotImplementedException();
        public void Answered() => throw new NotImplementedException();
        public void Failed(DateTime real) => throw new NotImplementedException();
        public int Left(DateTime real) => throw new NotImplementedException();
        public bool UsedUp(DateTime real) => throw new NotImplementedException();
    }
}
