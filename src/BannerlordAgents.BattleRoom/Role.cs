using BannerlordAgents.Battle;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>
    /// Whom a battle room serves (contract battle-lieutenant). The room itself - its files, calls, limits, pictures and tools - is the same for both; what each one reads, how its
    /// messages are put together and what stays after a battle stands here. As it is written here: the agent of the army I fight.
    /// </summary>
    internal class Role
    {
        internal static readonly Role Enemy = new Role();

        /// <summary>By the word the program was started with (run --for lieutenant); null for one that isn't known.</summary>
        internal static Role For(string name) => string.IsNullOrWhiteSpace(name) || Is(name, Enemy) ? Enemy : Is(name, LieutenantRole.One) ? LieutenantRole.One : null;
        private static bool Is(string name, Role r) => string.Equals(name.Trim(), r.Name, StringComparison.OrdinalIgnoreCase);

        /// <summary>By the folder in which its battles lie, for the verbs that are given a file.</summary>
        internal static Role Of(string root) => string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root))), LieutenantRole.One.Folder, StringComparison.OrdinalIgnoreCase) ? LieutenantRole.One : Enemy;

        internal virtual string Name => "enemy";
        /// <summary>Its own folder below the battle folder; null: the battle folder itself.</summary>
        internal virtual string Folder => null;
        internal string Root() => Folder == null ? Room.DefaultRoot() : Path.Combine(Room.DefaultRoot(), Folder);

        /// <summary>The settings before its own battleroom.txt is read.</summary>
        internal virtual Settings Fresh() => new Settings();
        /// <summary>What it is told once, at the beginning of a conversation.</summary>
        internal virtual string Instructions(string language, bool newMen = false) => Room.Instructions(language, newMen: newMen);
        /// <summary>The same for one battle: what the enemy's agent reads goes by whether it may retreat there, and whether it commands a stormed garrison.</summary>
        internal string Instructions(string language, Battle b) => ReferenceEquals(this, Enemy) ? Room.Instructions(language, b.Garrison, b.MayRetreat, b.Attack, b.NewMenBehind, b.Storms) : Instructions(language, b.NewMenBehind);
        /// <summary>One wake in words.</summary>
        internal virtual string Compose(Battle b, int n, JObject wake, Page.Extra x) => Page.Compose(b, n, wake, x);
        /// <summary>What a new conversation is told of earlier battles.</summary>
        internal virtual string Opening(BattleMemory m) => m.Opening();
        /// <summary>Why the field can't be looked at while it answers a wake of this kind; null when it can. With BeforeTheFight only questions for spots are answered.</summary>
        internal virtual string NotNow(string kind, Battle b)
            => kind == "opening" ? "The field is still loading; there is nothing to see yet." : kind == "field" ? BattleTools.BeforeTheFight : b.IsOver ? "The battle is over." : null;
        /// <summary>Its answer as the module will read it.</summary>
        internal virtual BattleAnswer Read(string answer) => BattleAnswers.Read(answer);

        /// <summary>A newer wake stops the answer to an older one of this kind, instead of waiting for it.</summary>
        internal virtual bool Overtakes(string kind) => false;
        /// <summary>Questions for spots that I ask by a key are answered here (Finds).</summary>
        internal virtual bool Finds => false;

        /// <summary>After a battle it looks back in a session of its own.</summary>
        internal virtual bool LooksBack => true;
        /// <summary>Of the orders it wrote in a battle, by name, those that stay after it. answers: all of its answers in that battle.</summary>
        internal virtual IEnumerable<JObject> Keeps(Dictionary<string, JObject> written, IEnumerable<JObject> answers) => written.Values;
    }

    /// <summary>My lieutenant in a battle of mine. It has no session after a battle, and an order it wrote stays only when I said so ("keep").</summary>
    internal sealed partial class LieutenantRole : Role
    {
        internal static readonly LieutenantRole One = new LieutenantRole();

        internal override string Name => "lieutenant";
        internal override string Folder => "lieutenant";
        internal override bool Overtakes(string kind) => true;
        internal override bool Finds => true;
        internal override bool LooksBack => false;
        internal override BattleAnswer Read(string answer) => BattleAnswers.Read(answer, true);
        internal override IEnumerable<JObject> Keeps(Dictionary<string, JObject> written, IEnumerable<JObject> answers)
        {
            var said = new HashSet<string>(answers.SelectMany(a => Js.Lines(a["keep"])), StringComparer.OrdinalIgnoreCase);
            return written.Where(w => said.Contains(w.Key)).Select(w => w.Value);
        }
    }
}
