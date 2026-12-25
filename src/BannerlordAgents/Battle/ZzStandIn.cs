// The shapes of ontology/contracts/battle-lieutenant.md, 2, until the tools' own part of them is joined; then this file goes.
using System.Collections.Generic;
namespace BannerlordAgents.Battle
{
    internal interface IMySide
    {
        MyLevel Level { get; } double Pace { get; } double Old { get; } bool There { get; } bool Fight { get; } bool Over { get; } double T { get; }
        BattleAbout About { get; } BattleFrameOfReference Frame { get; } BattleGround Ground { get; } BattleMoment Moment(bool full); List<string> Given { get; } List<string> Since(); string[] Keys { get; }
        int Send(BattleWake w); bool Answer(out BattleReply r); string Gone { get; }
        MySideTaken Take(BattleAnswer a, double wordsAt); void Mark(List<string> spots); string Wrong(string words, string spot, bool right); void Stop(string why);
    }
    internal sealed class MySideTaken { public List<string> Given = new List<string>(), Refused = new List<string>(); public bool Any; }
    internal sealed class MyTold { public string Kind, Text, Formation; }
}
