using System;
using System.Collections.Generic;
using System.Linq;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// The written orders of a siege (contract battle-my-sieges, section 3). The game has ready ways to storm by a side, to hold one and to take one back, but only for formations whose AI
    /// is on. These do the same in steps of the game's ordinary orders, so that my men never go to its AI. No game types.
    /// </summary>
    internal static class BattleSiegeOrders
    {
        private const string Storm = "storm by a side", Hold = "hold a side", Back = "take a side back", Wait = "wait for a way in", Reserve = "go where a side is lost";
        /// <summary>Orders that ended because no way is left begin so, and no other does.</summary>
        private const string None = "no way";

        /// <summary>Nothing threatens the side, seen for as long as "quiet" says: since is the first look at which that was so.</summary>
        private const string Calm = "not open(X) and not threatened(X) and stormers_at(X) == 0";

        /// <summary>
        /// Two rules that remember since when the side is clear, with no stormer on its place or inside and only a few left in front of it (clear), or since when nothing threatens it (since). They say it once for each time it comes true, whichever
        /// step it is seen in, so that a change of step doesn't begin the count anew.
        /// </summary>
        private const string SinceClear = "{\"if\": \"not (stormers_in(X) == 0 and stormers_at(X) <= few)\", \"remember\": {\"is_clear\": \"false\"}}, {\"if\": \"stormers_in(X) == 0 and stormers_at(X) <= few and not is_clear\", \"remember\": {\"clear\": \"battle_seconds\", \"is_clear\": \"true\"}}",
            SinceCalm = "{\"if\": \"not CALM(X)\", \"remember\": {\"is_calm\": \"false\"}}, {\"if\": \"CALM(X) and not is_calm\", \"remember\": {\"since\": \"battle_seconds\", \"is_calm\": \"true\"}}";

        /// <summary>A march that ended without anybody getting there: the game refused it or broke it off. It is given again.</summary>
        private const string Dropped = "(done and not (there > 0) and seconds_in_step >= 3)";

        private static readonly string[] Texts =
        {
@"{""name"": ""storm by a side"",
 ""does"": ""goes in by one side: along with its tower or ram, or at a ladder, or hacking at the gate; then up or in, and fights whoever holds the place, until it is won"",
 ""needs"": [""side""],
 ""settings"": {""few"": {""value"": 5, ""min"": 0, ""max"": 50, ""says"": ""so many of theirs at the place count as nobody""}},
 ""init"": {""clear"": ""0""},
 ""start"": ""look"",
 ""steps"": {
  ""look"": {""rules"": [
   {""if"": ""open(side)"", ""go_on"": ""in""},
   {""if"": ""machine(side) != none"", ""go_on"": ""along""},
   {""if"": ""ladder(side) != none"", ""go_on"": ""foot""},
   {""if"": ""gate(side) != none"", ""go_on"": ""hack""},
   {""if"": ""true"", ""end"": ""no way in is left on the {side} side""}]},
  ""along"": {""order"": {""do"": ""work"", ""thing"": ""=machine(side)"", ""shape"": ""shield wall""}, ""again"": 5, ""rules"": [
   {""if"": ""open(side)"", ""go_on"": ""in""},
   {""if"": ""machine(side) == none or done and not arrived(side) and seconds_in_step >= 3"", ""go_on"": ""look""}]},
  ""foot"": {""order"": {""do"": ""go"", ""at"": ""=foot(side)"", ""shape"": ""shield wall"", ""face"": ""ahead""}, ""again"": 5, ""rules"": [
   {""if"": ""open(side)"", ""go_on"": ""in""},
   {""if"": ""machine(side) != none or ladder(side) == none or LOST"", ""go_on"": ""look""}]},
  ""hack"": {""order"": {""do"": ""strike"", ""thing"": ""=gate(side)""}, ""again"": 2, ""rules"": [
   {""if"": ""open(side)"", ""go_on"": ""in""},
   {""if"": ""machine(side) != none or ladder(side) != none or gate(side) == none or done and seconds_in_step >= 3"", ""go_on"": ""look""}]},
  ""in"": {""order"": {""do"": ""go"", ""at"": ""=wall(side)"", ""width"": ""=fit(side)"", ""shape"": ""line""}, ""again"": 5, ""rules"": [
   {""if"": ""not open(side) and there == 0 or LOST"", ""go_on"": ""look""},
   {""if"": ""defenders_at(side) > few and stormers_at(side) > 0"", ""go_on"": ""fight""},
   {""if"": ""defenders_at(side) <= few and there >= min(5, men)"", ""go_on"": ""won""}]},
  ""fight"": {""order"": {""do"": ""charge""}, ""rules"": [
   {""if"": ""defenders_at(side) <= few"", ""remember"": {""clear"": ""battle_seconds""}},
   {""if"": ""defenders_at(side) <= few and battle_seconds - clear >= 3"", ""go_on"": ""in""},
   {""if"": ""not open(side) and stormers_at(side) == 0"", ""go_on"": ""look""}]},
  ""won"": {""order"": {""do"": ""go"", ""at"": ""=wall(side)"", ""width"": ""=fit(side)"", ""shape"": ""line""}, ""again"": 5, ""rules"": [
   {""if"": ""not (defenders_at(side) <= few and there >= min(5, men))"", ""go_on"": ""in""},
   {""if"": ""seconds_in_step >= 5"", ""end"": ""the {side} side is won: {there} men stand there, {defenders_at(side)} of theirs are left""}]}}}",

@"{""name"": ""hold a side"",
 ""does"": ""waits behind a side and steps up to its place when it is open or threatened, as wide as the place is, pushes ladders off, throws stones and shuts an open gate"",
 ""needs"": [""side""],
 ""settings"": {""quiet"": {""value"": 30, ""min"": 0, ""max"": 600, ""says"": ""seconds without a threat before it steps back again""}},
 ""init"": {""since"": ""0""},
 ""start"": ""look"",
 ""steps"": {
  ""look"": {""rules"": [
   {""if"": ""open(side) or threatened(side) or stormers_at(side) > 0 or behind(side) == none"", ""go_on"": ""up""},
   {""if"": ""true"", ""go_on"": ""back""}]},
  ""back"": {""order"": {""do"": ""go"", ""at"": ""=behind(side)"", ""shape"": ""line""}, ""again"": 5, ""rules"": [
   {""if"": ""open(side) or threatened(side) or stormers_at(side) > 0"", ""go_on"": ""up""},
   {""if"": ""LOST"", ""go_on"": ""back""}]},
  ""up"": {""order"": {""do"": ""go"", ""at"": ""=wall(side)"", ""width"": ""=fit(side)"", ""shape"": ""shield wall"", ""help"": true}, ""again"": 10, ""rules"": [
   {""if"": ""CALM(side)"", ""remember"": {""since"": ""battle_seconds""}},
   {""if"": ""CALM(side) and behind(side) != none and battle_seconds - since >= quiet"", ""go_on"": ""back""},
   {""if"": ""LOST and not CALM(side)"", ""go_on"": ""up""}]}}}",

@"{""name"": ""take a side back"",
 ""does"": ""gathers behind a side the stormers have, goes at it together and holds it until none of them is on its place or inside, and only a few are left in front of it"",
 ""needs"": [""side""],
 ""settings"": {
  ""gather"": {""value"": 20, ""min"": 0, ""max"": 300, ""says"": ""seconds it gathers behind the side at most""},
  ""few"": {""value"": 5, ""min"": 0, ""max"": 50, ""says"": ""so many of theirs still in front of the place count as nobody""}},
 ""init"": {""clear"": ""0"", ""is_clear"": ""false""},
 ""start"": ""look"",
 ""steps"": {
  ""look"": {""rules"": [
   {""if"": ""stormers_at(side) == 0"", ""end"": ""no stormer is on the {side} side""},
   {""if"": ""behind(side) == none"", ""go_on"": ""go_at""},
   {""if"": ""true"", ""go_on"": ""behind_it""}]},
  ""behind_it"": {""order"": {""do"": ""go"", ""at"": ""=behind(side)"", ""shape"": ""line""}, ""again"": 5, ""rules"": [
   {""if"": ""done or seconds_in_step >= gather"", ""go_on"": ""go_at""}]},
  ""go_at"": {""order"": {""do"": ""go"", ""at"": ""=wall(side)"", ""width"": ""=fit(side)"", ""shape"": ""line""}, ""again"": 5, ""rules"": [
   CLEAR(side),
   {""if"": ""there >= min(5, men)"", ""go_on"": ""hold_it""},
   {""if"": ""LOST"", ""go_on"": ""go_at""}]},
  ""hold_it"": {""order"": {""do"": ""go"", ""at"": ""=wall(side)"", ""width"": ""=fit(side)"", ""shape"": ""line"", ""help"": true}, ""again"": 5, ""rules"": [
   CLEAR(side),
   {""if"": ""there == 0 or LOST"", ""go_on"": ""go_at""},
   {""if"": ""is_clear and battle_seconds - clear >= 5 and there >= min(5, men)"", ""end"": ""the {side} side is ours again""}]}}}",

@"{""name"": ""wait for a way in"",
 ""does"": ""waits at a place until a side is open, and until so many stormers are up there"",
 ""needs"": [""at"", ""side""],
 ""settings"": {""up"": {""value"": 0, ""min"": 0, ""max"": 1000, ""says"": ""so many stormers must be at the side's place first""}},
 ""start"": ""wait"",
 ""steps"": {
  ""wait"": {""order"": {""do"": ""go"", ""at"": ""=place""}, ""again"": 5, ""rules"": [
   {""if"": ""open(side) and (up == 0 or stormers_at(side) >= up)"", ""end"": ""the {side} side is open now""},
   {""if"": ""not open(side) and machine(side) == none and ladder(side) == none and gate(side) == none"", ""end"": ""no way in is left on the {side} side""},
   {""if"": ""LOST"", ""go_on"": ""wait""}]}}}",

@"{""name"": ""go where a side is lost"",
 ""does"": ""waits at a place as a reserve until a side is lost, the one given as \""side\"" or else whichever is lost first, takes it back, and comes back to the place when others hold it or nothing threatens it any more"",
 ""needs"": [""at""],
 ""settings"": {
  ""gather"": {""value"": 20, ""min"": 0, ""max"": 300, ""says"": ""seconds it gathers behind the side at most""},
  ""quiet"": {""value"": 30, ""min"": 0, ""max"": 600, ""says"": ""seconds without a threat before it leaves the side again""},
  ""few"": {""value"": 5, ""min"": 0, ""max"": 50, ""says"": ""so many of theirs still in front of the place count as nobody""}},
 ""init"": {""since"": ""0"", ""clear"": ""0"", ""is_calm"": ""false"", ""is_clear"": ""false"", ""which"": ""none""},
 ""start"": ""ready"",
 ""steps"": {
  ""ready"": {""order"": {""do"": ""go"", ""at"": ""=place""}, ""again"": 5, ""rules"": [
   {""if"": ""side == none and lost_side != none"", ""remember"": {""which"": ""lost_side"", ""is_calm"": ""false"", ""is_clear"": ""false""}, ""go_on"": ""look""},
   {""if"": ""side != none and lost(side)"", ""remember"": {""which"": ""side"", ""is_calm"": ""false"", ""is_clear"": ""false""}, ""go_on"": ""look""},
   {""if"": ""LOST"", ""go_on"": ""ready""}]},
  ""look"": {""rules"": [
   {""if"": ""behind(which) == none"", ""go_on"": ""go_at""},
   {""if"": ""true"", ""go_on"": ""behind_it""}]},
  ""behind_it"": {""order"": {""do"": ""go"", ""at"": ""=behind(which)"", ""shape"": ""line""}, ""again"": 5, ""rules"": [
   {""if"": ""done or seconds_in_step >= gather"", ""go_on"": ""go_at""}]},
  ""go_at"": {""order"": {""do"": ""go"", ""at"": ""=wall(which)"", ""width"": ""=fit(which)"", ""shape"": ""line""}, ""again"": 5, ""rules"": [
   CLEAR(which),
   QUIET(which),
   {""if"": ""is_calm and battle_seconds - since >= quiet or is_clear and battle_seconds - clear >= 5 and defenders_at(which) - men >= HELD"", ""go_on"": ""ready""},
   {""if"": ""there >= min(5, men)"", ""go_on"": ""hold_it""},
   {""if"": ""LOST"", ""go_on"": ""go_at""}]},
  ""hold_it"": {""order"": {""do"": ""go"", ""at"": ""=wall(which)"", ""width"": ""=fit(which)"", ""shape"": ""line"", ""help"": true}, ""again"": 5, ""rules"": [
   CLEAR(which),
   QUIET(which),
   {""if"": ""is_calm and battle_seconds - since >= quiet or is_clear and battle_seconds - clear >= 5 and defenders_at(which) - men >= HELD"", ""go_on"": ""ready""},
   {""if"": ""there == 0 or LOST"", ""go_on"": ""go_at""}]}}}"
        };

        private static Dictionary<string, BattleWritten> _all;
        private static readonly List<string> _faulty = new List<string>();
        /// <summary>What is wrong with one of these; none is offered that has a fault. Empty in every build that passed its checks.</summary>
        internal static IEnumerable<string> Faults { get { All(); return _faulty; } }

        internal static IEnumerable<string> Names => All().Keys;
        internal static BattleWritten Ours(string name) => name != null && All().TryGetValue(name.Trim(), out BattleWritten w) ? w : null;

        private static Dictionary<string, BattleWritten> All()
        {
            if (_all != null) return _all;
            var d = new Dictionary<string, BattleWritten>(StringComparer.OrdinalIgnoreCase);
            foreach (string text in Texts)
            {
                string t = text;
                foreach (string s in new[] { "side", "which" })
                    t = t.Replace("CLEAR(" + s + ")", SinceClear.Replace("X", s)).Replace("QUIET(" + s + ")", SinceCalm.Replace("X", s)).Replace("CALM(" + s + ")", "(" + Calm.Replace("X", s) + ")");
                t = t.Replace("LOST", Dropped).Replace("HELD", BattleCastleSide.Held.ToString());
                BattleWritten w = BattleWritten.Read(t, out List<string> faults, true);
                if (w != null) d[w.Name] = w; else _faulty.Add(string.Join("; ", faults));
            }
            return _all = d;
        }

        /// <summary>The written order that carries out storm, hold side or take back on my side; null for any other order. In my words it stays what was ordered.</summary>
        internal static BattleOrder Instead(BattleOrder o)
        {
            string name = o?.Do == "storm" ? Storm : o?.Do == "hold side" ? Hold : o?.Do == "take back" ? Back : null;
            if (name == null) return null;
            return new BattleOrder
            {
                Formation = o.Formation, Do = "rules", Rules = name, Side = o.Side, Called = o.Words, At = o.At, Target = o.Target, Whom = o.Whom, Thing = o.Thing, Shape = o.Shape, Ride = o.Ride, Why = o.Why,
                Face = o.Face, Width = o.Width, Fit = o.Fit, Shoot = o.Shoot, Alone = o.Alone, Settings = o.Settings, Then = o.Then
            };
        }

        /// <summary>Why one of these can't start here; null when it can, and for every other order. storms: whether the army that gets the order storms; null when that isn't known.</summary>
        internal static string No(BattleOrder o, BattleMoment now, bool? storms = null)
        {
            BattleWritten w = o == null || o.Do != "rules" ? null : Ours(o.Rules);
            if (w == null) return null;
            if (now?.Sides == null || now.Sides.Count == 0) return "this is no siege: \"" + w.Name + "\" is for castles";
            bool attack = w.Name == Storm || w.Name == Wait;
            if (storms.HasValue && storms.Value != attack) return attack ? "your army holds the castle; \"" + w.Name + "\" is for those who storm" : "your army storms; \"" + w.Name + "\" is for those who hold the castle";
            if (o.Side == null) return w.Needs.Contains("side") ? "\"" + w.Name + "\" needs \"side\"" : null;
            return BattleSiegeSides.By(now, o.Side) == null ? "the castle has no side \"" + o.Side + "\"" : null;
        }

        /// <summary>These are the words of a storm that was won or a side taken back; not of one that ended because nobody was there, or because there is a way in now.</summary>
        internal static bool Won(string ended) => ended != null && (ended.Contains(" side is won: ") || ended.EndsWith(" side is ours again", StringComparison.Ordinal));

        /// <summary>These are the words of one of these orders that ended because no way is left: its next order isn't given then.</summary>
        internal static bool NoWay(string ended) => ended != null && ended.StartsWith(None, StringComparison.Ordinal);
    }
}
