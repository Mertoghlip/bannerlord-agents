namespace BannerlordAgents.Battle
{
    /// <summary>The first written orders (ontology area battle-written): each does something the game's own orders lack. They say what a formation does, never when that is wise.</summary>
    internal static class BattleOurOrders
    {
        internal static readonly string[] Texts =
        {
@"{""name"": ""hold a place"",
 ""does"": ""stands at a place, goes at an enemy formation that comes too close, and comes back"",
 ""needs"": [""at""],
 ""settings"": {
  ""reach"": {""value"": 30, ""min"": 5, ""max"": 300, ""says"": ""m between the two blocks: how close an enemy may come""},
  ""leash"": {""value"": 60, ""min"": 10, ""max"": 500, ""says"": ""m: how far from the place it goes after him""},
  ""time"": {""value"": 45, ""min"": 5, ""max"": 600, ""says"": ""seconds: how long at most it stays out each time""},
  ""rest"": {""value"": 10, ""min"": 0, ""max"": 600, ""says"": ""seconds back at the place before it goes out again""}},
 ""start"": ""stand"",
 ""steps"": {
  ""stand"": {""order"": {""do"": ""go"", ""at"": ""=place""}, ""rules"": [
   {""if"": ""seconds_there >= rest and nearest_distance <= reach"", ""remember"": {""foe"": ""nearest""}, ""go_on"": ""go_at""}]},
  ""go_at"": {""order"": {""do"": ""charge"", ""target"": ""=foe""}, ""rules"": [
   {""if"": ""gone(foe) or from_place > leash or seconds_in_step > time"", ""go_on"": ""stand""}]}}}",

@"{""name"": ""strike"",
 ""does"": ""charges one formation, stops when it is beaten or the time is up, and gathers again at a place, or where it started when no place is named"",
 ""needs"": [""target""],
 ""settings"": {
  ""beaten"": {""value"": 0.5, ""min"": 0, ""max"": 0.95, ""says"": ""the share of the men it had at the start at which the target counts as beaten, counted by the men it has lost, not by those who have joined it""},
  ""time"": {""value"": 60, ""min"": 5, ""max"": 600, ""says"": ""seconds: how long at most the charge lasts""}},
 ""init"": {""size"": ""men(target)"", ""before"": ""losses(target)""},
 ""start"": ""charge"",
 ""steps"": {
  ""charge"": {""order"": {""do"": ""charge"", ""target"": ""=target""}, ""rules"": [
   {""if"": ""gone(target) or losses(target) - before >= size * (1 - beaten) or (not (losses(target) >= 0) and men(target) <= size * beaten) or seconds_in_step > time"", ""go_on"": ""gather""}]},
  ""gather"": {""order"": {""do"": ""go"", ""at"": ""=place""}, ""rules"": [
   {""if"": ""done"", ""end"": ""the strike is over and it has gathered""}]}}}",

@"{""name"": ""stay by"",
 ""does"": ""keeps its place beside, behind or before another formation of its side as that one moves"",
 ""needs"": [""at"", ""whom""],
 ""start"": ""keep"",
 ""steps"": {
  ""keep"": {""order"": {""do"": ""go"", ""at"": ""=spot""}, ""again"": 1, ""rules"": [
   {""if"": ""gone(whom)"", ""end"": ""the formation it stayed by is gone""}]}}}",

@"{""name"": ""shoot and keep away"",
 ""does"": ""shoots at a formation, or else at the nearest, from a distance, and draws back when it comes closer"",
 ""settings"": {
  ""closest"": {""value"": 60, ""min"": 10, ""max"": 300, ""says"": ""m between the two blocks: closer than this it draws back""},
  ""range"": {""value"": 100, ""min"": 20, ""max"": 400, ""says"": ""m: from further than this (and ten more) it goes nearer, and this far away it stops""},
  ""line"": {""value"": -10000, ""min"": -10000, ""max"": 10000, ""says"": ""metres ahead, as in a place: it doesn't draw back behind this line""}},
 ""start"": ""stand"",
 ""steps"": {
  ""stand"": {""order"": {""do"": ""stop"", ""shoot"": true, ""face"": ""enemy""}, ""rules"": [
   {""if"": ""enemies == 0"", ""end"": ""no enemy is left on the field""},
   {""if"": ""nearest_distance < closest and ahead > line + 10"", ""remember"": {""foe"": ""nearest""}, ""go_on"": ""back""},
   {""if"": ""target != none and distance(target) > range + 10"", ""remember"": {""foe"": ""target""}, ""go_on"": ""closer""},
   {""if"": ""(target == none or gone(target)) and nearest_distance > range + 10"", ""remember"": {""foe"": ""nearest""}, ""go_on"": ""closer""}]},
  ""back"": {""order"": {""do"": ""go"", ""at"": ""=not_behind(near(foe, range), line)""}, ""again"": 3, ""rules"": [
   {""if"": ""gone(foe) or done or nearest_distance >= range"", ""go_on"": ""stand""}]},
  ""closer"": {""order"": {""do"": ""go"", ""at"": ""=near(foe, range)""}, ""again"": 3, ""rules"": [
   {""if"": ""gone(foe) or done or distance(foe) <= range or nearest_distance < closest"", ""go_on"": ""stand""}]}}}"
        };
    }
}
