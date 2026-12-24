# Battle AI discovery: team tactics, formation behaviours, what is readable, what mods change

Discovery only (no design). Bannerlord 1.4.8 + TAOM 2.0.26. Written 2026-12-21.

Markers: **[read]** = seen in code at the path/line given. **[inferred]** = my conclusion from code, not observed in a running game.

Path shorthands:
- `TWMB\` = `C:\BannerlordArchive\refsrc\TW148\TaleWorlds.MountAndBlade\TaleWorlds.MountAndBlade\`
- `SBX\` = `C:\BannerlordArchive\refsrc\TW148\SandBox\`
- `CS\` = `C:\BannerlordArchive\refsrc\TW148\TaleWorlds.CampaignSystem\`
- `TAOM.cs` = `C:\BannerlordArchive\refsrc\TAOM2026\TAOM.decompiled.cs` (single-file decompile of TAOM.dll; dll dated Sep 4, decompile Sep 12)
- `DEC\` = `<scratch>\decomp\` (new decompiles made for this study: Bodyguards, DismembermentPlus, CheatsForBannerlord, RTSCameraUniversal v13 payload)

---

## 0. The three layers, in one picture

```
Mission.OnTick (TWMB\Mission.cs:3659)
  -> all MissionBehaviors.OnMissionTick                      (3765-3768)
  -> TickAgentsAndTeams (async engine callback or direct)    (3792-3799, 3624-3640)
       -> Team.Tick (TWMB\Team.cs:573)
            -> TeamAIComponent.Tick       every frame, but:   (TeamAIComponent.cs:196-213)
                 MakeDecision()            every 5 s  -> picks the TACTIC
                 TickOccasionally()        every 1 s  -> tactic sets BEHAVIOUR WEIGHTS on formations
            -> Formation.Tick (Formation.cs:2280) -> FormationAI.Tick  every 0.5 s
                 FindBestBehavior()   -> picks the BEHAVIOUR (weight x tactic factor, hysteresis)
                 ActiveBehavior.TickOccasionally() -> writes the formation's ORDERS (move/facing/arrangement)
  -> agents (native agent AI) carry out the orders
```

Tactic = team-wide plan (one per team). Behaviour = one formation's current job. Orders = MovementOrder / FacingOrder / ArrangementOrder / FiringOrder / FormOrder on the Formation, the same objects the player's order bar sets.

---

## 1. Team AI

### 1.1 Base class `TeamAIComponent` — `TWMB\TeamAIComponent.cs` [read]

Key private state:
```csharp
private readonly List<TacticComponent> _availableTactics;   // line 36
private TacticComponent _currentTactic;                      // line 48
private MissionTime _nextTacticChooseTime;                   // line 58
private MissionTime _nextOccasionalTickTime;                 // line 60
private readonly float _occasionalTickTime;                  // line 56 (= applyTimerTime)
public List<TacticalPosition> TacticalPositions;             // line 50 (public field)
public List<TacticalRegion> TacticalRegions;                 // line 52 (public field)
public TacticalDecisionDelegate OnNotifyTacticalDecision;    // line 32 (public field)
```
`CurrentTactic` is a **protected** property; its **private setter** (lines 70-86) is the only place a tactic is switched:
```csharp
private set {
    _currentTactic?.OnCancel();
    _currentTactic = value;
    if (_currentTactic != null) { _currentTactic.OnApply(); _currentTactic.TickOccasionally(); }
}
```
Public API: `AddTacticOption(TacticComponent)` (129), `RemoveTacticOption(Type)` (134), `ClearTacticOptions()` (139), `ResetTactic(bool keepCurrentTactic = true)` (184-194: resets timers, calls `MakeDecision()` and `TickOccasionally()` at once), `IsCurrentTactic(TacticComponent)` (346), `IsDefenseApplicable` (66, public get), `GetIsFirstTacticChosen` (68), `NotifyTacticalDecision(in TacticalDecision)` (149).

Tick (lines 196-213):
```csharp
if (Team.BodyGuardFormation != null && Team.BodyGuardFormation.CountOfUnits > 0 && (Team.GeneralsFormation == null || Team.GeneralsFormation.CountOfUnits == 0)) {
    Team.BodyGuardFormation.AI.ResetBehaviorWeights();
    Team.BodyGuardFormation.AI.SetBehaviorWeight<BehaviorCharge>(1f);   // bodyguard with no general to guard: charge
}
if (_nextTacticChooseTime.IsPast) { MakeDecision(); _nextTacticChooseTime = MissionTime.SecondsFromNow(5f); }
if (_nextOccasionalTickTime.IsPast) { TickOccasionally(); _nextOccasionalTickTime = MissionTime.SecondsFromNow(_occasionalTickTime); }
```
So: **tactic re-pick every 5 s of mission time (hard-coded)**; **tactic tick every `applyTimerTime` s** (1 s for every team AI the campaign creates). The constructor's `_thinkTimer`/`_applyTimer` (92-93) are only reset in `ResetTactic`, never read in `Tick` [read]: the "thinkTimerTime" argument (10 s default) has no effect on the 5 s cadence.

`MakeDecision()` (lines 254-336) — the whole tactic choice:
1. Bail out if the team has no non-empty formation (257).
2. If no enemy team has a non-empty formation: switch to `TacticCharge` if it is an option (261-299).
3. `CheckIsDefenseApplicable()` (300).
4. Pick the best option with a 1.5x bonus to the current one (301):
```csharp
TacticComponent tacticComponent = MaxBy(availableTactics, to => to.GetTacticWeight() * ((to == _currentTactic) ? 1.5f : 1f));
```
5. Switch rule (302-322): switch if there is no current tactic; else if the best differs and `CurrentTactic.ResetTacticalPositions()` returns **false** (the base default, `TacticComponent.cs:615-618`) switch; if it returns true (DefensiveLine, DefensiveRing, HoldChokePoint re-pick their ground and return true) switch only if `best.GetTacticWeight() > current.GetTacticWeight() * 1.5f` (re-computed after the re-pick).
   - Net effect **[inferred]**: hysteresis = a challenger must beat the current tactic by 50 %; no minimum time on a tactic beyond the 5 s cadence.
6. If the player is a sergeant on this team, a quick message names the new tactic class (`str_team_ai_tactic_text`, 330-334). Nothing is announced for an enemy team.

`CheckIsDefenseApplicable()` (215-247): false for any team whose `Side != 0` (BattleSideEnum.Defender = 0), i.e. **attackers never get defensive tactics**. For the defender: compares the share of its men under/killed by ranged fire with the enemy's; `IsDefenseApplicable = pow(own/enemy, 3*(enemyRanged+enemyHorseArcher ratio)) <= 1.5`.

### 1.2 Subclasses [read]

| Class | File | Notes |
|---|---|---|
| `TeamAIGeneral` | `TWMB\TeamAIGeneral.cs` | ctor defaults `thinkTimerTime = 10f, applyTimerTime = 1f` (line 12). `OnUnitAddedToFormationForTheFirstTime` (17-89) adds the field behaviour set to every formation (singleplayer list lines 53-87: General/ProtectGeneral for formations 8/9, Charge, PullBack, Regroup, Reserve, Retreat, Stop, TacticalCharge, Advance, CautiousAdvance, CavalryScreen, Defend, DefensiveRing, FireFromInfantryCover, Flank, HoldHighGround, HorseArcherSkirmish, MountedSkirmish, ProtectFlank, ScreenedSkirmish, Skirmish, SkirmishBehindFormation, SkirmishLine, Vanguard, ShootFromCliff). |
| `TeamAISiegeComponent` (abstract) | `TWMB\TeamAISiegeComponent.cs` | Tick (103-154) refreshes siege lanes then `base.Tick`. Gates/lanes/castle key positions. |
| `TeamAISiegeAttacker` | `TWMB\TeamAISiegeAttacker.cs` | behaviours: AssaultWalls, ShootFromSiegeTower, UseSiegeMachines, WaitForLadders, SparseSkirmish, Skirmish, RetreatToKeep + common (22-48). |
| `TeamAISiegeDefender` | `TWMB\TeamAISiegeDefender.cs` | DefendCastleKeyPosition, EliminateEnemyInsideCastle, RetakeCastleKeyPosition, RetreatToKeep, SallyOut, UseMurderHole, ShootFromCastleWalls, SparseSkirmish + common (28-55). |
| `TeamAISallyOutAttacker` / `TeamAISallyOutDefender` | `TWMB\TeamAISallyOut*.cs` | Sally-out ("siege ambush") behaviour sets. |

### 1.3 Where team AI is attached [read]

`TWMB\MissionCombatantsLogic.cs`, `EarlyStart()` lines 92-221:
```csharp
case Mission.MissionTeamAITypeEnum.FieldBattle:  foreach team: team.AddTeamAI(new TeamAIGeneral(base.Mission, team2));          // 97-102
case Mission.MissionTeamAITypeEnum.Siege:        Attacker -> TeamAISiegeAttacker(.., 5f, 1f); Defender -> TeamAISiegeDefender(.., 5f, 1f)   // 103-115
case Mission.MissionTeamAITypeEnum.SallyOut:     Attacker -> TeamAISallyOutDefender(.., 5f, 1f); else -> TeamAISallyOutAttacker(.., 5f, 1f) // 116-128
```
Enum `Mission.MissionTeamAITypeEnum` (`TWMB\Mission.cs:658-666`): NoTeamAI=0, FieldBattle=1, Siege=2, SallyOut=3, NavalBattle=4, NavalRaid=5. The type is stored in public `Mission.MissionTeamAIType`.

`Team.AddTeamAI` (`TWMB\Team.cs:447-465`): sets every formation `SetControlledByAI(!forceNotAIControlled && (this != Mission.PlayerTeam || !IsPlayerGeneral))` → **every enemy formation starts AI-controlled**; then InitializeDetachments, ResetTactic, one FormationAI tick, one TickOccasionally.

Campaign mission builders in `SBX\Sandbox\SandBoxMissions.cs` (type passed to `MissionCombatantsLogic`):
- `OpenBattleMission(MissionInitializerRecord)` (656-760): type 1 FieldBattle (line 724). Normal field battles, plus siege-outside / sally / blockade map events that `CS\Helpers\MenuHelper.cs` routes to the field-battle branch (277, 375-409) **[read]**.
- `OpenCaravanBattleMission` (762): type 1 (825) **plus** `MissionCaravanOrVillagerTacticsHandler` (857).
- `OpenSiegeMissionWithDeployment` (1367): type 2 Siege, or 3 SallyOut when `isSallyOut` (1446). SallyOut is used by `PlayerEncounter.StartSiegeAmbushMission` (`CS\...Encounters\PlayerEncounter.cs:2027-2039`).
- `OpenSiegeMissionNoDeployment` (1515): type 1 (1582) — no campaign caller found **[read: grep]**.
- Hideout (1125/1193), alley/combat-with-dialogue, settlement-entry, lords' hall (1693), camp: type 0 NoTeamAI → no team AI at all (the first switch adds none, so `HasTeamAi` is false and the second switch's NoTeamAI branch does nothing).

### 1.4 Which tactics a campaign battle gets — exact code [read]

`TWMB\MissionCombatantsLogic.cs:145-181`:
```csharp
int num = BattleCombatants.Where(bc => bc.Side == team.Side).Max(bcs => bcs.GetTacticsSkillAmount());
team.AddTacticOption(new TacticCharge(team));
if ((float)num >= 20f) {
    team.AddTacticOption(new TacticFullScaleAttack(team));
    if (team.Side == BattleSideEnum.Defender) { AddTacticOption(new TacticDefensiveEngagement(team)); AddTacticOption(new TacticDefensiveLine(team)); }
    if (team.Side == BattleSideEnum.Attacker) { AddTacticOption(new TacticRangedHarrassmentOffensive(team)); }
}
if ((float)num >= 50f) {
    team.AddTacticOption(new TacticFrontalCavalryCharge(team));
    if (team.Side == BattleSideEnum.Defender) { AddTacticOption(new TacticDefensiveRing(team)); AddTacticOption(new TacticHoldChokePoint(team)); }
    if (team.Side == BattleSideEnum.Attacker) { AddTacticOption(new TacticCoordinatedRetreat(team)); }
}
```
- Skill source: `CS\TaleWorlds.CampaignSystem.Party\PartyBase.cs:690-697` `IBattleCombatant.GetTacticsSkillAmount()` = `LeaderHero.GetSkillValue(DefaultSkills.Tactics)` or 0 with no hero. `BattleCombatants` = `MapEvent.InvolvedParties` (SandBoxMissions.cs:724), so it is the **highest Tactics of any party leader on that side**, not only the army leader. Bandits/looters with no hero leader → 0 → Charge only.
- Summary table:

| Side | Tactics < 20 | 20-49 adds | >= 50 adds |
|---|---|---|---|
| Attacker | Charge | FullScaleAttack, RangedHarrassmentOffensive | FrontalCavalryCharge, CoordinatedRetreat |
| Defender | Charge | FullScaleAttack, DefensiveEngagement, DefensiveLine | FrontalCavalryCharge, DefensiveRing, HoldChokePoint |

- Siege (182-197): attacker `TacticBreachWalls`, defender `TacticDefendCastle` — no skill gate.
- SallyOut (198-213): Defender `TacticSallyOutHitAndRun`, Attacker `TacticSallyOutDefense`, both + `TacticCharge`.
- Caravan/villager side: `SBX\SandBox.Missions.MissionLogics\MissionCaravanOrVillagerTacticsHandler.cs:10-23` adds `TacticDefensiveLine` in EarlyStart to the side holding a caravan (or villagers outside a settlement), regardless of skill.
- After the options: every team `QuerySystem.Expire(); ResetTactic();` (216-220).

### 1.5 TacticComponent subclasses and their weights [read]

Base `TWMB\TacticComponent.cs`: `GetTacticWeight()` protected internal virtual, returns 0 (589-592). `OnApply()` sets `IsTacticReapplyNeeded = true` (82-85); `OnCancel()` empty (78-80); only `TacticCharge` overrides `OnApply` (it calls base and blows a horn for a sergeant player) **[read: grep]**. `ResetTacticalPositions()` default false (615-618).

Common helpers:
- `AssignTacticFormations1121()` (475-506): `ManageFormationCounts(1,1,2,1)` = merge/split AI formations by `TransferUnits` into 1 infantry, 1 ranged, 2 cavalry, 1 horse-archer formation; picks `_mainInfantry` (sets `AI.IsMainFormation = true`, `Side = Middle`), `_archers`, `_leftCavalry` (`Side = Left`), `_rightCavalry` (`Side = Right`), `_rangedCavalry` — all **protected** fields (26-34).
- `SetDefaultBehaviorWeights(f)` (581-587): Charge 1, PullBack 1, Stop 1, Reserve 1.
- `CalculateNotEngagingTacticalAdvantage(team)` (213-218): grows (1 → up to 1.5^x) when the enemy has more cavalry than we do.

Abbreviations below: RPR = `Team.QuerySystem.RemainingPowerRatio`, TPR = `TotalPowerRatio`, ratios are team class ratios from `TeamQuerySystem`.

| Tactic (file) | GetTacticWeight main inputs (line) | Phases / state (private) |
|---|---|---|
| `TacticCharge` (TacticCharge.cs) | 59-88: max of (a) casualties-so-far across all teams' first 8 formations relative to dominant class ratio (+0.33 for defender); attacker with RPR/TPR < 0.5 → 0 for this term; (b) `LinearExtrapolation(0, 1.6*dominantRatio, RPR*k*0.5)`. Rises as the battle bleeds and when stronger. | none; **every** 1 s tick resets each formation and sets `BehaviorCharge` WeightFactor 10000 (14-26). |
| `TacticFullScaleAttack` | 179-183: `InfantryRatio * N / (N - horseArchers) * sqrt(RPR)` | `_hasBattleBeenJoined` (Advance ↔ Attack). Joined when main infantry is within 5 s (10 s once joined) of closest enemy's top speed (106-113). |
| `TacticRangedHarrassmentOffensive` | 179-191: 0 with no ranged formation; ranged share of non-HA × clamp(ownRanged/enemyRanged, 0.5, 2) × sqrt(RPR) | `_hasBattleBeenJoined` (Advance/Attack, infantry CautiousAdvance). |
| `TacticFrontalCavalryCharge` | 175-179: cavalry share of non-HA × sqrt(RPR) | `_hasBattleBeenJoined` measured on `_cavalry`, 7 s/14 s (102-109). Uses ManageFormationCounts(1,1,1,1). |
| `TacticCoordinatedRetreat` | 164-185: `LinearExtrapolation(0, dominantRatio, clamp(TPR/RPR,0,4)/2)` × 0.8-1.2 by own vs enemy cavalry × min(1, sqrt(RPR)). Rises as power is lost. | `_canWeSafelyRunAway` (OrganizedRetreat → RunForTheBorder once infantry is within 75 m of `_retreatPosition`, 94-97). |
| `TacticDefensiveEngagement` | 173-192: 0 unless `IsDefenseApplicable` and an infantry formation; (inf+ranged)×1.1×NotEngagingAdvantage×(0.7-1 by distance of main infantry to `HighGroundCloseToForeseenBattleGround`)/sqrt(RPR) | `_hasBattleBeenJoined` (Defend/Engage, infantry HoldHighGround). |
| `TacticDefensiveLine` | 204-219: 0 unless defense applicable, infantry, and a **scene TacticalPosition (HighGround/SpecialMissionPosition) or forest TacticalRegion** passes eligibility (DetermineMainDefensiveLine 335-372); (inf+ranged)×1.2×positionScore×NEA/sqrt(RPR). `ResetTacticalPositions()` → re-pick + true (198-202). | `_hasBattleBeenJoined`, `_mainDefensiveLineObject`, `_linkedRangedDefensivePosition`. |
| `TacticDefensiveRing` | 115-137: 0 unless defense applicable, infantry + archers, infantry circumference can enclose archers, and a ring TacticalPosition; min(inf,ranged)×3×score×NEA/sqrt(RPR) | `_mainRingPosition`. |
| `TacticHoldChokePoint` | 114-133: 0 unless defense applicable, infantry, a choke-point TacticalPosition; (inf+min(inf,ranged))×clamp(enemyCount/ownCount, .33, 3)×score×NEA×1.3/sqrt(RPR) | `_chokePointTacticalPosition`, `_linkedRangedDefensivePosition`. |
| `TacticBreachWalls` (siege) | 662-665: constant 10 | `private enum TacticState { Unset, AssaultUnderRangedCover, TotalAttack, Retreating }` field `_tacticState` (49-79). |
| `TacticDefendCastle` (siege) | 1082-1089: 10, or 5 when `_isTacticFailing` | `public TacticState CurrentTacticState { get; private set; }` (61): ProperDefense / DesperateDefense / RetreatToKeep / SallyOut (11-17). |
| `TacticSallyOutHitAndRun` | 379-382: 10 | `_state`: HeadingOutFromCastle, DestroyingSiegeWeapons, CavalryRetreating, InfantryRetreating; raises `NotifyTacticalDecision` (335). |
| `TacticSallyOutDefense` | 442-445: 10 | `_weaponsToBeDefendedState`. |
| `TacticPerimeterDefense` | 270-277: 10 if a defend position is valid | not used by campaign battles **[read: grep, no AddTacticOption]**. |
| `TacticStop`, `TacticSergeantMPBotTactic` | — | multiplayer/debug. |

Where tactics set behaviour weights (examples, all [read]):
- FullScaleAttack `Advance()` 20-61: infantry Advance; archers SkirmishLine/ScreenedSkirmish/Skirmish; L/R cavalry ProtectFlank(+FlankSide)/CavalryScreen; HA MountedSkirmish/HorseArcherSkirmish. `Attack()` 63-104: infantry Advance + TacticalCharge; cavalry Flank + TacticalCharge.
- DefensiveLine `Defend()` 30-75: infantry `SetBehaviorWeight<BehaviorDefend>(1f).TacticalDefendPosition = _mainDefensiveLineObject`; archers `BehaviorDefend` weight **10** on the linked ranged position.
- CoordinatedRetreat 28-92: PullBack 1.5 for archers/cavalry; `RunForTheBorder()` → every formation `BehaviorRetreat` 1.
- Each phase method starts with `formation.AI.ResetBehaviorWeights()` + `SetDefaultBehaviorWeights` (so a phase switch replaces the whole weight set).

Phase re-application cadence (e.g. TacticDefensiveLine.TickOccasionally 161-196): weights are rewritten only when the phase flag flips, when `IsTacticReapplyNeeded` is set (OnApply, position change), or when `CheckAndSetAvailableFormationsChanged()` (133-159) sees a change in AI-controlled formation count or a formation changing class/emptying — then `ManageFormationCounts()` (merge/split) runs again. TacticCharge is the exception: it rewrites every second.

---

## 2. Formation behaviours

### 2.1 `FormationAI` — `TWMB\FormationAI.cs` [read]

```csharp
private const float BehaviorPreserveTime = 5f;                 // 35
private readonly List<BehaviorComponent> _behaviors;           // 41
private BehaviorComponent _activeBehavior;                     // 43
public BehaviorComponent ActiveBehavior { get; private set; }  // 49-70
public BehaviorSide Side { get; set; }                         // 72-94 (Left/Middle/Right)
public bool IsMainFormation { get; set; }                      // 96
public int BehaviorCount => _behaviors.Count;                  // 98
public event Action<Formation> OnActiveBehaviorChanged;        // 100
public BehaviorComponent GetBehaviorAtIndex(int index)         // 310-317
public T GetBehavior<T>()                                       // 138-155
public T SetBehaviorWeight<T>(float w) => sets behavior.WeightFactor = w, returns it   // 120-131
public void ResetBehaviorWeights() => behavior.ResetBehavior() for all (WeightFactor = 0)  // 358-364
```
Tick cadence: `_tickTimer = new Timer(now + 0.5f * stagger, 0.5f)` (116), stagger = 0.1×FormationIndex + 0.05×TeamIndex. `Tick()` (232-238) runs `TickOccasionally` when `Mission.AllowAiTicking && (ForceTickOccasionally || timer)` → **every 0.5 s per formation**.

Choice — `FindBestBehavior()` (169-210):
```csharp
if (!(behavior.WeightFactor > 1E-07f)) continue;            // only behaviours the tactic switched on
float num2 = behavior.GetAIWeight() * behavior.WeightFactor;
if (behavior == ActiveBehavior)
    num2 *= MBMath.Lerp(1.2f, 2f, MBMath.ClampFloat((behavior.PreserveExpireTime - Mission.Current.CurrentTime) / 5f, 0f, 1f), float.MinValue);
... behavior.PrecalculateMovementOrder(); num2 *= behavior.NavmeshlessTargetPositionPenalty;
```
Activation sets `PreserveExpireTime = now + 10f` (63). Hysteresis **[inferred from the formula]**: the active behaviour gets ×2.0 for its first 5 s, falling linearly to ×1.2 at 10 s and ×1.2 after. A behaviour whose target point has no navmesh gets a temporary penalty (`BehaviorComponent.NavmeshlessTargetPositionPenalty`, BehaviorComponent.cs:31-57, recovers over 5-10 s).

`TickOccasionally` (240-292): if a best behaviour was found → `ActiveBehavior = best`; if the formation `IsAIControlled` → `ActiveBehavior.TickOccasionally()` (254), else (player sergeant in MP) only a reminder. The fall-back path (no weighted behaviour) uses "special behaviours" and sets `_formation.SetMovementOrder(behaviorComponent.CurrentOrder)` when changed (284-291).

Who ticks it: `Formation.Tick` (`TWMB\Formation.cs:2280-2301`): `if (Team.HasTeamAi && (IsAIControlled || Team.IsPlayerSergeant)) AI.Tick();`. A formation that is **not** AI-controlled gets no behaviour tick (and no orders from the AI) — but its team's tactic still writes WeightFactors onto it.

### 2.2 `BehaviorComponent` — `TWMB\BehaviorComponent.cs` [read]

```csharp
public bool IsCurrentOrderChanged;                        // 21
private MovementOrder _currentOrder;                      // 23
protected FacingOrder CurrentFacingOrder = FacingOrder.FacingOrderLookAtEnemy;   // 25 (protected)
public MovementOrder CurrentOrder { get; protected set; } // 59-70
public float PreserveExpireTime { get; set; }             // 72
public float WeightFactor { get; set; }                   // 74  <- the tactic's dial
public float GetAIWeight() => GetAiWeight() * NavmeshlessTargetPositionPenalty;   // 149-152 (public)
protected abstract float GetAiWeight();                   // 154 (situational score)
protected virtual void CalculateCurrentOrder()            // 172
public void PrecalculateMovementOrder()                   // 176-180
internal void OnBehaviorActivated()                       // 103-121 -> OnBehaviorActivatedAux() if IsAIControlled
protected virtual void OnBehaviorActivatedAux()           // 99
public virtual void OnBehaviorCanceled()                  // 123
public virtual void TickOccasionally()                    // 145
public virtual void ResetBehavior() { WeightFactor = 0f; }// 156-159
```
Behaviour → orders, e.g. `TWMB\BehaviorAdvance.cs`:
- `OnBehaviorActivatedAux` (119-128): `CalculateCurrentOrder(); Formation.SetMovementOrder(CurrentOrder); SetFacingOrder(CurrentFacingOrder); SetArrangementOrder(Line); SetFiringOrder(FireAtWill); SetFormOrder(Wide);`
- `TickOccasionally` (130-169): recompute order each 0.5 s; melee infantry under ranged fire within ~80 m switches to ShieldWall (or Loose without shields), back to Line out of range.
- `BehaviorCharge` (TWMB\BehaviorCharge.cs:17-35): `CurrentOrder = ChargeToTarget(closest enemy formation)` (or plain Charge) and set every tick.
So orders are refreshed at the formation tick (0.5 s) by the active behaviour, and at activation.

### 2.3 Field behaviours and their situational scores (GetAiWeight) [read]

Effective score = `GetAIWeight()` × tactic `WeightFactor` (typically 1; TacticCharge 10000 on Charge; DefensiveLine 10 on archers' Defend; retreat PullBack 1.5).

| Behaviour | GetAiWeight (file:line) |
|---|---|
| Advance | 1 (BehaviorAdvance.cs:171-174) |
| CautiousAdvance | 1 (:239) |
| Charge | distance-in-seconds to closest enemy, local power ratio vs RemainingPowerRatio, slope, flanking bonus, class factors; ~0.1-1.4 (BehaviorCharge.cs:46-165, 167-202); 0.2 if no target but enemies exist |
| TacticalCharge | same kind of calc (BehaviorTacticalCharge.cs:331-357); has its own `ChargeState` Undetermined/Charging/ChargingPast/Reforming/Bracing (10-19) |
| Defend | 1 (BehaviorDefend.cs:104) |
| DefensiveRing | 1 if a position, else 0 (:82-89) |
| HoldHighGround | 1 if an enemy formation exists (:78-85) |
| ShootFromCliff | 1 (:109) |
| FireFromInfantryCover | 2 for a ranged formation with a main formation and an enemy (:76-87) |
| ProtectFlank | 1.2 if not main formation and a main formation exists (:164-175) |
| CavalryScreen | 1.2 only when enemy cavalry is flanking, else 0 (:120-131) |
| Vanguard | 1.2 (:90-101) |
| Flank | 0 unless geometry allows flanking the closest enemy (:51-...) |
| Skirmish | Lerp(0.1,1, ranged share×2) (:220-224) |
| SkirmishLine / ScreenedSkirmish | ranged share × main-formation reliability × distance factor 0.5-1.2 (:96-116 / :96-123) |
| SkirmishBehindFormation | 10 (:89) |
| HorseArcherSkirmish | 0.9, or 0.09 if enemy unreachable (:19-26) |
| MountedSkirmish | 1, or 0.1 (:189-196) |
| PullBack | 0.1-1 when the enemy targeting us is close (4-10 s) and not faster by >2 m/s, power-weighted (:47-...) |
| Regroup | Lerp(0.1, 1.2, coherence×spread/ideal) (:31-40) |
| Reserve | 0.04 for non-main formations while enemies exist (:81-109) |
| Retreat | TPR/RPR × (0.05 + sqrt(formation's lost power share)) (:25-30) |
| Stop | 0.01 (:26-29) |
| General | 1.2 (:94-101) |
| ProtectGeneral | 1 if a general formation exists, else 0 (:18-25) |

### 2.4 Hooks / events when tactic or behaviour changes [read]

- **Behaviour change**: `FormationAI.OnActiveBehaviorChanged` (public event, FormationAI.cs:100; fired in setter 64-67) and team-level `Team.OnFormationAIActiveBehaviorChanged` (public event, `TWMB\Team.cs:189`, relayed 407-412 for non-empty formations; subscribed per formation at 277). The native order UI uses it (`MissionOrderVM.cs:395`). Also `BehaviorComponent.OnBehaviorActivated` (internal) / `OnBehaviorActivatedAux` (protected virtual) / `OnBehaviorCanceled` (public virtual).
- **Tactic change**: no public event. `TacticComponent.OnApply` / `OnCancel` (protected internal virtual) are called only from the private `CurrentTactic` setter. `TeamAIComponent.OnTacticAppliedForFirstTime()` (249-252) only clears the `GetIsFirstTacticChosen` flag. `OnNotifyTacticalDecision` (public delegate) is raised only by `TacticSallyOutHitAndRun` (335) and consumed by `SallyOutMissionController` (72).
- **Orders**: `Formation.OnBeforeMovementOrderApplied` (public event `Action<Formation, MovementOrderEnum>`, Formation.cs:617, raised first thing in `SetMovementOrder`, 701-703) and `OnAfterArrangementOrderApplied` (619). These fire for player and AI orders alike.

---

## 3. The general's Tactics skill [read unless marked]

1. **Which tactics exist** (section 1.4) — the only use of the skill in battle AI. `MakeDecision` never reads the skill: no better or worse re-picking, no faster cadence, no noise. The general agent himself is not an input to any `GetTacticWeight`.
2. **Perks inside the battle** come from the *captain* role (a hero leading a formation; the general leads his own): `SBX\SandBox.GameComponents\SandboxAgentApplyDamageModel.cs:398-405` (Coaching, LawKeeper, Gensdarmes damage), `:592` (EliteReserves damage taken), `SandboxAgentStatCalculateModel.cs:1561-1574` (ExtendedSkirmish, DecisiveBattle, SmallUnitTactics speed), `SandboxBattleMoraleModel.cs:164-168` (TightFormations / LooseFormations morale), `:384` (Improviser). These change troop stats, not AI choices.
3. Leader-role Tactics effects worded "when troops are sent to confront the enemy" and `DefaultSkillEffects.TacticsAdvantage` ("Simulation advantage", `CS\TaleWorlds.CampaignSystem\DefaultSkillEffects.cs:265`) are auto-resolve only (`DefaultCombatSimulationModel`).
4. General/bodyguard formations: `TWMB\GeneralsAndCaptainsAssignmentLogic.cs` — the general agent is the named side leader or highest-power hero (177-202); with >= 50 members the general gets formation 8 (`BehaviorGeneral`) and up to 20 bodyguards in formation 9 (`BehaviorProtectGeneral`) (111-127, 204-250). `createBodyguard` is false in sieges (SandBoxMissions.cs:1490, 1612). Skill does not enter this.
5. **[inferred, possible]** TFAOMFixes has a console `tfaomfix.match_hero lords` (`C:\BannerlordArchive\src-TFAOMFixes148\Parity.cs:19-25, 82-83`) that copies every skill from the player onto every lord. If it was ever run on this save, every lord carries the player's Tactics and every enemy army gets the full option list. Not checked against the save.

---

## 4. Timing, threads and deployment [read unless marked]

- Async AI tick: `Mission.OnTick` (`TWMB\Mission.cs:3659-3800`) runs every behaviour's `OnMissionTick` (3765-3768) **then** starts `TickAgentsAndTeamsAsync` (engine callback → `TickAgentsAndTeamsImp`, 3624-3640: agents parallel, then `team.Tick(dt)` for each team). `OnPreTick` (3552-3556) calls `WaitTickCompletion()` before the next frame's `OnPreMissionTick`. `MissionState` passes `asyncAITick: true` in normal play (MissionState.cs ~201). **[inferred]** Team/formation AI state is stable while `OnPreMissionTick`/`OnMissionTick` run; a reader should read there, not from another thread.
- Deployment: `DeploymentMissionController.cs:31` sets `Mission.AllowAiTicking = false` while the player deploys; `SetupAIOfEnemyTeam` (140-158) ticks the enemy team once (ResetTactic + `team.Tick(0f)`) to place it, then turns AI ticking off again; `:75` turns it back on when deployment finishes. Enemy tactics/behaviours do not run during the player's deployment except that one placement tick.
- `Team.Tick` (Team.cs:573-594): when `Mission.RetreatSide` is this side, every formation is forced to `MovementOrderRetreat` and the team AI does not tick.

---

## 5. What is readable at run time (for a future reader) [read for visibility; usage notes inferred]

| Want | Where | Access |
|---|---|---|
| Team AI object | `Team.TeamAI` | public get |
| AI type of the battle | `Mission.MissionTeamAIType` | public |
| Current tactic | `TeamAIComponent._currentTactic` | **private field**; `CurrentTactic` protected; `IsCurrentTactic(t)` public but the option list `_availableTactics` is private |
| Tactic options | `TeamAIComponent._availableTactics` | private |
| Tactic weights | `TacticComponent.GetTacticWeight()` | protected internal virtual (reflection / Harmony postfix). **Not pure**: DefensiveLine/Ring/ChokePoint re-pick positions and may set `IsTacticReapplyNeeded`; `CheckAndDetermineFormation` can change `_mainInfantry`. |
| Tactic phase | `_hasBattleBeenJoined`, `_canWeSafelyRunAway`, `_tacticState`, `_state` | private per class; `TacticDefendCastle.CurrentTacticState` public |
| Tactic's formation roles | `_mainInfantry`, `_archers`, `_leftCavalry`, `_rightCavalry`, `_rangedCavalry` | protected; visible indirectly via public `FormationAI.IsMainFormation` and `FormationAI.Side` |
| Defense gate | `TeamAIComponent.IsDefenseApplicable` | public get |
| Scene tactical ground | `TeamAIComponent.TacticalPositions`, `TacticalRegions`, `StrategicAreas` | public |
| Active behaviour | `formation.AI.ActiveBehavior` | public get |
| All behaviours + tactic dials | `formation.AI.BehaviorCount`, `GetBehaviorAtIndex(i)`, `.WeightFactor` | public |
| Situational score | `behavior.GetAIWeight()` | public; not pure in some behaviours (ScreenedSkirmish recalculates its order, several cache `_mainFormation`) |
| Behaviour hysteresis | `behavior.PreserveExpireTime` | public |
| Behaviour's intended order | `behavior.CurrentOrder` (public get); `CurrentFacingOrder` (protected field) | |
| Applied orders | `formation.GetReadonlyMovementOrderReference()`, `FacingOrder`, `ArrangementOrder`, `FormOrder`, `RidingOrder`, `FiringOrder`, `TargetFormation`, `OrderPosition` | public (Formation.cs:211, 237, 396-404, 948) |
| AI in control? | `formation.IsAIControlled`, `IsAIOwned`, `IsSplittableByAI` | public |
| Inputs | `Team.QuerySystem` (TeamQuerySystem: ratios, RemainingPowerRatio, TotalPowerRatio, TeamPower, AverageEnemyPosition, MedianTargetFormationPosition …), `formation.QuerySystem` | public (lazy cached values) |
| Change events | `Team.OnFormationAIActiveBehaviorChanged`, `FormationAI.OnActiveBehaviorChanged`, `Formation.OnBeforeMovementOrderApplied` | public events |

Notes for reading [inferred]:
- Tactic change has no event: poll `_currentTactic` once a second (e.g. `AccessTools.FieldRefAccess<TeamAIComponent, TacticComponent>("_currentTactic")`), or Harmony-postfix the private setter `TeamAIComponent.set_CurrentTactic`. Avoid patching `TacticComponent.OnApply` (one-line body; `TacticCharge.OnApply` calls it non-virtually, a JIT inlining candidate — see the Harmony inlining trap memory) and the tiny `get_CurrentTactic`.
- Logging the weights the game actually used: postfix each `GetTacticWeight` override (virtual, called via callvirt, so not inlined) and record values during `MakeDecision` (note the 1.5x for the current tactic is applied in `MakeDecision`'s lambda, not inside GetTacticWeight).
- Formation 8 (general) and 9 (bodyguard) are in `FormationsIncludingSpecialAndEmpty`, not in `FormationsIncludingEmpty` (Team.cs:270-276: only indices < 8). Tactics only manage 0-7.
- **Corrected Dec 24, 2026.** For a non-player team, `Formation.IsAIOwned` (Formation.cs:330-351) turns **false** with `SetControlledByAI(false)`: every team is created with `IsPlayerGeneral = true` (Team.cs:201, Mission.cs:751-757) and only the player team's role is changed later, so the getter takes the player-general branch and the field tactics leave the formation's men alone (orders-levers.md 4.2 had it right). To keep a formation under the AI but unsplittable, switch the AI off first, then `SetControlledByAI(true, true)`: on a formation already under the AI that call returns at once (806-809).

---

## 6. What TAOM and the loaded mods change

### 6.0 Which mods are actually loaded [read]
`D:\Mount and Blade II Bannerlord\Configs\LauncherData.xml` (Documents is on D:) ticks: TAOM.Dependencies, Bannerlord.Harmony, Native, SandBoxCore, Sandbox, StoryMode, CustomBattle, LOTRLOME_Armory, TAOM, TAOM_Map, TFAOMHost, PartyAIControls, ImprovedGarrisons, DismembermentPlus, zzCharacterCreation, TFAOMFixes, PlayerSelectionSwitch, ChooseYourTroopsTFAOM, CheatsForBannerlord, Bodyguards, **RTSCameraUniversal**, BannerlordAgents. ProceduralScenes + TAOMProceduralScenes are added only by `C:\BannerlordArchive\procscenes\play.ps1 -With …` (my own play, not tests). MCM ships inside TAOM.Dependencies (MBOptionScreen dlls), so MCM settings are live.

### 6.1 TAOM (`TAOM.cs`) [read: grep for subclasses, AddTacticOption, TeamAI*, Tactic*, FormationAI, Behavior*, OrderController, MissionAgentSpawnLogic, all `[HarmonyPatch(typeof(...))]` and TargetMethod targets]
- **No** TeamAIComponent / TacticComponent / BehaviorComponent subclasses, **no** AddTacticOption, **no** patches on TeamAI*, Tactic*, FormationAI, MissionCombatantsLogic, OrderController or spawn logic. Native tactic/behaviour choice is untouched.
- `BehaviorComponent.OnBehaviorActivated` transpiler (`TAOM.cs:60853-60905`, category Patch66_Enlistment, applied at 2794): replaces the `ToString()` in the "soldier instruction" quick message with `GetBehaviorString()`. Cosmetic, only shown to a player standing in an AI formation.
- `Formation.SetMovementOrder` postfixes, applied lazily on first mission (2903-2910):
  - SmartCavalryAI `Patch31_FormationSetMovementOrder` (21934-…): returns unless `__instance.Team == Mission.PlayerTeam`; and `EnableSmartCavalryAI` default **false** (4304), not overridden. Its mission behaviour (`SmartCavalryAIMissionBehavior.OnMissionTick`, ~22089-22130) also loops only the player team. Off, player-only.
  - CompanionTactics `Patch35_Formation_SetMovementOrder` (89288-89340): clears a stance for player-team formations. Player-only.
- MixedFormations `Patch30_FormationGetOrderPositionOfUnit` prefix (37571-37650, applied 2381; `EnableMixedFormations` default true, 4179): re-slots units inside a formation that has a registered layout; layouts are only given by `ApplyDefaultsToPlayerTeam` / player cycling (~37450-37500). Player-only placement, no decision change.
- Agent-level creature AI (all teams): behaviour trees in `BehaviorTreeMissionLogic` (643), `WargMissionBehavior` (7888). Warg "rage": `PrepareOnFirstCall` (8598, ~8700-8708) sets an AI rider's `Formation = null`; `WargAiControlledGetToEnemy` (8842, ~8925-8940) `SetScriptedPositionAndDirection` toward the attacker; `CleanIfEnemyDied` (8129, ~8241) puts the rider back in a formation. While raging, those riders ignore formation orders. Elephant: mahout moved into the Cavalry formation (`ElephantMissionBehavior`, 67976, ~68057-68062). Spider (18271), Mumakil (36496), WarRam similar creature logic.
- DreadAura (`DreadAuraMissionLogic`, 72588; `EnableDreadAura` default true, 4564): morale drain around dread sources (radius ≤ 30, up to 50 morale/s per config caps at ~72085-72095). Feeds morale/rout → RemainingPowerRatio → tactic/behaviour weights indirectly.
- Models replaced for missions: `TaomAgentStatCalculateModel : SandboxAgentStatCalculateModel` (99849; overrides UpdateAgentStats, GetEffectiveMaxHealth, CanAgentRideMount), `TaomCombatMechanicsModel` as AgentApplyDamageModel (2691), `TaomBattleBannerBearersModel` (2693). Stats/damage, not decisions.
- SiegeDismount (23933-23960) and other spawn-time features: agent equipment/mounts only.
- Crash capture (`Patch37_CrashReport`, applied 2253 when `EnableCrashCapture`, default true at ~82491): finalizers on `Mission.Tick` (83646) and `MissionBehavior.OnMissionTick` (83656) call `HandleAndSwallow` (83406-83440), which hands the exception to TAOM's crash service and returns null. **[inferred]** The `MissionBehavior.OnMissionTick` finalizer wraps only the empty base method, not overrides; the `Mission.Tick` one wraps the native tick that calls back into team/formation AI, so an exception thrown inside AI ticks (or in code patched into them) can be swallowed instead of crashing.
- TAOM settings file `D:\Mount and Blade II Bannerlord\Configs\ModSettings\Global\TAOM\TAOM.json` holds only `EnableSiegeDefenseEvents: false`; all battle settings are at their defaults.
- `TAOM.NativeSkinFixes.dll`: native C++ (PE32+ non-.NET, MinHook) skinning-list fix; `EnableNativeSkinFixes` default false (3839). No AI.

### 6.2 TFAOMFixes (`C:\BannerlordArchive\src-TFAOMFixes148`, read-only) [read]
No tactic/behaviour/team-AI code. Battle-relevant pieces:
- `Reinforcements.cs` (armed SubModule.cs:69): switches sandbox reinforcement settings from Wave to Balanced "replace the fallen one for one, checked every second" and caps `MissionBattleSideSpawnContext.TryReinforcementSpawn` at `PerSecond = 8f` per side (line 36; `reinforce.txt` absent in `D:\…\TFAOMFixes\`, so default 8/s applies). **[inferred]** Formations refill continuously, so tactics see a steady stream of formation-count/class changes (`CheckAndSetAvailableFormationsChanged` → re-merge and re-apply) and power ratios move smoothly instead of in waves.
- `CrowdAi.cs`: during a crowd crush, stretches each foot soldier's native AI movement intervals (AgentDrivenProperties 22/23) ×2 via `AgentStatCalculateModel.SetAiRelatedProperties`; switch `trim_crowdai.txt` = **test** (alternates on/off every 20 s of crush). Agent steering only.
- `FollowSpeed.cs`: `HumanAIComponent.GetDesiredSpeedInFormation` — only under a Follow order aimed at the player.
- `Trims.cs` (trims.txt = on): per-frame caches (ladder push, focus ray, siege-engine crew weight `UsableMachine.GetDetachmentWeight`, ranged-siege aim, player unit). Header says "None of them touches … what anyone decides to do"; crew/aim answers may be up to a frame/moment old.
- `BattleSizeCap.cs`, `AgentCap.cs` (agentcap.txt = 10), battle_size.txt = 3600: battle size and engine ceiling → bigger formations, more reinforcement.
- `MissionGuard.cs`: counts Mission.Tick beats, reports and **rethrows**.
- `LadderQueueFix.cs`, `FireCatapults.cs` (player-clan fiefs' siege engines), `TwoHandedCrush`, `Decapitation`, `MountPower`: combat/siege mechanics, not decisions.
- `Parity.cs` match_hero: see 3.5.

### 6.3 Bodyguards (`DEC\Bodyguards\`, decompiled for this study) [read]
- Settings `D:\…\ModSettings\Global\Bodyguards\bodyguards_v2.json`: `EnableBodyguardsForAIGenerals: true`, `CreateBodyguardsAtBattleStart: true`, `RtsFormationCompatibilityMode: true`.
- `AddBodyguardsMissionBehavior.OnMissionModeChange` (934-972): when deployment mode ends, for **every non-player team** `CreateAIBodyguards(team)` (512-558): empties formation 9 back to default formations (this undoes the native up-to-20 bodyguards), then puts `min(50% of eligible, 5)` best agents (mounted preference) into formation 9, `SetControlledByAI(true)`, `team.BodyGuardFormation = formation` and `ConfigureFormationAI` (624-650): `SetDefaultBehaviorWeights` + adds `BehaviorProtectVIPAgent` with `SetBehaviorWeight(100f)`.
- `BehaviorProtectVIPAgent` (`DEC\Bodyguards\Bodyguards\BehaviorProtectVIPAgent.cs`): `GetAiWeight` 100 while the VIP lives (38-49), order `MovementOrderFollow(VIP)` every tick (27-36); `ResetBehavior()` override (51-54) does **not** call base, so `ResetBehaviorWeights()` never zeroes it **[inferred]** — the native "bodyguard with no general formation → charge" rule (TeamAIComponent.cs:198-202) cannot override it. Score 100×100 vs Charge ≈ 1.
- Harmony: prefix + finalizer on the `Agent.Formation` setter (`UnifiedHarmonyPatches.cs:52-140`) blocks moving a guard out of a guard formation, but returns early when `RtsFormationCompatibilityMode` (true here) → effectively off.

### 6.4 ChooseYourTroops (`C:\BannerlordArchive\src-ChooseYourTroops148`) [read]
Spawn-side only (`ChooseYourTroopsBehavior.cs`): `MapEventSide.AllocateTroops` prefix filters the **player side's** opening spawn to the picked troops (36-…); `DefaultBattleMissionAgentSpawnLogic.Init` postfix moves unpicked men to the reinforcement pool (183-224); `PartyGroupTroopSupplier.SupplyTroops` postfix lowers any side's opening to what was supplied when short (226-…). No AI or order code.

### 6.5 Party AI Controls (`C:\BannerlordArchive\refsrc\PAI`) and Improved Garrisons (`C:\BannerlordArchive\refsrc\IG`) [read: grep]
No mission behaviours, no Harmony on mission types; their `Mission.Current` uses are "not in a mission" guards (`PAI\PartyAIControls\SubModule.cs:145`, `IG\ImprovedGarrisons\Main.cs:77, 293`). Campaign only. Indirect: they decide which parties fight, hence whose Tactics skill counts.

### 6.6 DismembermentPlus (`DEC\DismembermentPlus\`) [read]
`DismembermentPlusMissionLogic.OnRegisterBlow`/`OnMissionTick` — visual dismemberment. No AI. (TFAOMFixes `Decapitation` carries its logic on 1.4.8.)

### 6.7 ProceduralScenes / TAOMProceduralScenes [read where possible]
- ProceduralScenes method bodies are encrypted (`C:\BannerlordArchive\procscenes\decompiled\ProceduralScenes\*.cs` show "Invalid MethodBodyBlock"); per the project memory it swaps the field-battle scene in `SandBoxMissions.OpenBattleMission`/`OpenCaravanBattleMission` for a generated one; navmesh inherited.
- Helper `C:\BannerlordArchive\src-TAOMProceduralScenes`: `BankStart.cs:291-…` postfix on `DefaultTeamDeploymentPlan.MakeDeploymentPlan` moves each side's planned formation frames to its own river bank (deployment positions only); `WaterSlow.cs` 55 % speed near water on generated maps (agent speed); `KeepTaomScenes.cs` keeps TAOM_Map/LOTRLOME battle scenes; `BattleDirection.cs`/`MordorSky.cs` on `Mission.Initialize`. No AI code.
- **[inferred, worth a run-time check]** `DefensiveLine`, `HoldChokePoint` and `DefensiveRing` only score above 0 when the scene has `TacticalPosition` / forest `TacticalRegion` mission objects (TeamAIComponent ctor 96-97 collects them; DefensiveLine 335-372). A generated scene probably has none, so on my generated fields defenders would choose only among Charge / FullScaleAttack / DefensiveEngagement / FrontalCavalryCharge. Checkable live: `team.TeamAI.TacticalPositions.Count`.

### 6.8 Extra loaded mods not in the brief [read]
- **RTSCameraUniversal** (ticked; active payload `Modules\RTSCameraUniversal\payloads\v13\`, decompiled to `DEC\RTSCameraUniversal\`): patches UI/order screens, `Mission.OnDeploymentFinished`, `Mission.OnTeamDeployed`, `Mission.UpdateSceneTimeSpeed` (slow motion), `AgentHumanAILogic.OnAgentControllerChanged`, `Mission.CanTakeControlOfAgent`, `LadderQueueManager.OnTickParallelAux`, etc. It toggles `SetControlledByAI` on the **player** team's formations (`MissionSharedLibrary.Utilities\Utility.cs:329-373`) and has a "switch to enemy team" command (`RTSCamera.Logic.SubLogic\SwitchTeamLogic.cs:55-100`: `Mission.PlayerTeam = Mission.PlayerEnemyTeam`, re-owns the enemy order controller). No team-AI/tactic patches found.
- **CheatsForBannerlord** (`DEC\CheatsForBannerlord\`): `SandboxBattleMoraleModel.CanPanicDueToMorale` postfix (EnemiesNeverRunAway / PartyNeverRunsAway), damage/knockdown/stat postfixes; `D:\…\Configs\CheatsForBannerlord.txt` has EnemiesNeverRunAway=False and damage at 100 %, NoFriendlyFire=True, MountInvincible=True. Nothing on AI decisions.
- **BannerlordAgents** (this repo) and **PlayerSelectionSwitch**: `Mission.Current` checks only ("leave the battle first"); no mission code.
- TFAOMHost: no DLL.

---

## 7. Anything that would block reading the AI's choices [inferred unless noted]

1. Current tactic, tactic options, weights and phases are **private/protected**: reflection or Harmony is needed (no public getter, no event). Field names above are from the 1.4.8 decompile and will move with game versions.
2. `GetTacticWeight()` and some `GetAIWeight()` are not side-effect free; calling them from outside can change tactic state (position re-pick, reapply flag, `_mainInfantry`). Prefer recording the values the game computes (postfixes) over calling them.
3. Harmony inlining risk on tiny targets (`TacticComponent.OnApply`, `get_CurrentTactic`); safer: read `_currentTactic` by field, or patch the private setter / `MakeDecision`.
4. Threading: AI ticks run after `OnMissionTick` via the async engine callback; read in `OnPreMissionTick`/`OnMissionTick` of a mission behaviour.
5. TAOM's crash finalizer on `Mission.Tick` may swallow exceptions thrown inside AI ticks (so a broken reader/patch fails silently) — watch TAOM's crash log.
6. During player deployment enemy AI is paused (`AllowAiTicking = false`) after one placement tick: there is no tactic churn to read until deployment ends.
7. Several things override the tactic picture at agent or formation level: Bodyguards' weight-100 VIP formation 9 on every AI team; TAOM warg riders leaving their formation while raging; creature behaviour trees; TAOM dread morale drain; TFAOMFixes' continuous reinforcement stream re-triggering merges.
8. Siege/sally battles have exactly one tactic (BreachWalls / DefendCastle, or HitAndRun/SallyOutDefense + Charge): the informative state there is the tactic's internal phase (`_tacticState`, `CurrentTacticState`, `_state`), not the tactic choice.
9. Generated battlefields likely lack scene tactical positions, which silently removes three defender tactics (check `TacticalPositions.Count`).
