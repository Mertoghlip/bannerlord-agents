using System;
using System.Collections.Generic;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// My side of the battle I'm in, for my lieutenant (contract battle-lieutenant, section 2): the tools' half, which BattleMine is. The talk's half (LieutenantBattle) knows nothing else
    /// of the battle.
    /// </summary>
    internal interface IMySide
    {
        /// <summary>As it counts in this battle: never Orders in a siege.</summary>
        MyLevel Level { get; }
        double Pace { get; }
        double Old { get; }
        /// <summary>Both armies stand on the field: it can be looked at and asked about.</summary>
        bool There { get; }
        bool Fight { get; }
        /// <summary>Decided, or I have left.</summary>
        bool Over { get; }
        /// <summary>The battle's own time (s).</summary>
        double T { get; }
        BattleAbout About { get; }
        /// <summary>Null until There.</summary>
        BattleFrameOfReference Frame { get; }
        BattleGround Ground { get; }
        /// <summary>full: with arrows, shields and morale, which takes a look at every man.</summary>
        BattleMoment Moment(bool full);
        List<string> Given { get; }
        /// <summary>By its name in the tables, the number under which I know each formation of mine, also of those that have gone in this battle. My guards have none.</summary>
        IReadOnlyDictionary<string, int> Groups { get; }
        /// <summary>What became of its orders since the last call; empties itself.</summary>
        List<string> Since();

        /// <summary>To the battle room: N and Battle are filled in here; gives N.</summary>
        int Send(BattleWake w);
        bool Answer(out BattleReply r);
        /// <summary>The tools' four keys, for a line of help: spots, point, wrong, stop.</summary>
        string[] Keys { get; }
        /// <summary>Why no answer can come now; null while the battle room is there or about to be.</summary>
        string Gone { get; }

        /// <summary>wordsAt: T when the words it answers went out.</summary>
        MySideTaken Take(BattleAnswer a, double wordsAt);
        /// <summary>These spots, crossings and ends of crossings are marked on the field; none: the marks go. Gives back the names nobody knows; when it knows none of them, what is marked stays.</summary>
        List<string> Mark(List<string> names);
        /// <summary>What is marked on the field now, by its answer or by my own keys, a line each with place and numbers.</summary>
        List<string> Marks { get; }
        /// <summary>Keeps the moment with all that belongs to it. Gives the note's name, null when it couldn't.</summary>
        string Wrong(string words, string spot, bool right);
        /// <summary>Its orders are over for all formations, and they are mine again.</summary>
        void Stop(string why);
    }

    internal sealed class MySideTaken
    {
        /// <summary>A line for each part, in words for me.</summary>
        public List<string> Given = new List<string>(), Refused = new List<string>();
        public bool Any;
    }

    /// <summary>Something for my eyes, once. Kind: refused, broken, asked, hand, instead (a place that came too late has become a march) or stopped.</summary>
    internal sealed class MyTold { public string Kind, Text, Formation; }
}
