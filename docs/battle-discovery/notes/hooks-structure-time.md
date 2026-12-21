# Battle discovery: hooks, structure, time (Bannerlord 1.4.8 decompiled source)

Source root: `C:\BannerlordArchive\refsrc\TW148\`. Below, `MB\` = `TaleWorlds.MountAndBlade\TaleWorlds.MountAndBlade\`.
Tags: **[READ]** = seen in code, **[INFER]** = my reading of the code but not proven, **[MEASURED]** = from the
Oct 2 2026 frame trace (memory note tfaom-framerate-research), not from code.
Newly decompiled for this task: `TaleWorlds.MountAndBlade.Helpers` (holds `AgentHelper`) into
`C:\BannerlordArchive\refsrc\TW148\TaleWorlds.MountAndBlade.Helpers`.

---------------------------------------------------------------------------------------------------
## 1. Hooks

### 1.1 How a module gets into a battle
* `MB\MBSubModuleBase.cs:101` `public virtual void OnMissionBehaviorInitialize(Mission mission)` and
  `:105` `public virtual void OnBeforeMissionBehaviorInitialize(Mission mission)`. **[READ]**
* `MB\Mission.cs:4647` `public void AddMissionBehavior(MissionBehavior missionBehavior)` **[READ]**:
  ```csharp
  MissionBehaviors.Add(missionBehavior);
  missionBehavior.Mission = this;
  switch (missionBehavior.BehaviorType) { case Logic: MissionLogics.Add(...); case Other: _otherMissionBehaviors.Add(...); }
  missionBehavior.OnCreated();
  ```
  It only calls `OnCreated`. Nothing else is "caught up" for a late add (no OnBehaviorInitialize/EarlyStart/AfterStart).
* `MB\Mission.cs:4675` `RemoveMissionBehavior` calls `OnRemoveBehavior()` first, then removes. **[READ]**
* Other module entry points: `MBSubModuleBase.AfterAsyncTickTick(float dt)` (`MBSubModuleBase.cs:44`) is called at the
  END of the agents/teams tick (see 1.4 - runs on the async tick thread). `OnApplicationTick(float)` (`:40`) runs every
  frame after the game states tick (`MB\Module.cs:519-524`). **[READ]**
* Also usable: `Mission.AddListener(IMissionListener)` (`MB\IMissionListener.cs`: OnEndMission, OnMissionModeChange,
  OnResetMission, OnDeploymentPlanMade, ...). **[READ]**

### 1.2 Start-up order - the trap is CONFIRMED
`MB\MissionState.cs:251 HandleOpenNew` builds the list: `OnAfterMissionCreated()` on each behaviour from the opener,
then `AddBehaviorsToMission` (logics first, then network, then "other"; `Mission.cs:5085 InitializeStartingBehaviors`),
then `Handler.OnAddBehaviors` (the MissionScreen adds its MissionViews). **[READ]**
For the campaign field battle the opener is `SandBox\Sandbox\SandBoxMissions.cs:656 OpenBattleMission` (29 logics, last
two are `BattleDeploymentMissionController` and `BattleDeploymentHandler`), plus defaults `BasicMissionHandler`,
`CasualtyHandler`, `AgentCommonAILogic` (`MissionState.cs:316`). **[READ]**

`MissionState.FinishMissionLoading` (`MissionState.cs:333`) -> `Mission.Tick(0.001f)` x2 -> `CurrentMission.AfterStart()`.
`MB\Mission.cs:3823 AfterStart()` **[READ]**:
```csharp
_cachedSubModuleList = Module.CurrentModule.CollectSubModules();
foreach (sub) sub.OnBeforeMissionBehaviorInitialize(this);          // 3831
for (int i = 0; i < MissionBehaviors.Count; i++) MissionBehaviors[i].OnBehaviorInitialize();   // 3835
foreach (sub) sub.OnMissionBehaviorInitialize(this);                 // 3839
foreach (b in MissionBehaviors) b.EarlyStart();                      // 3843
_battleSpawnPathSelector.Initialize(); _deploymentPlan.Initialize(); // 3846
foreach (b in MissionBehaviors) b.AfterStart();                      // 3849
foreach (MissionObject o) o.AfterMissionStart(); ...
CurrentState = State.Continuing;                                     // 3859
```
=> A behaviour added in `OnMissionBehaviorInitialize` never gets `OnBehaviorInitialize`; it does get `EarlyStart`,
`AfterStart`, ticks. A behaviour added in `OnBeforeMissionBehaviorInitialize` DOES get `OnBehaviorInitialize`.
Facts relevant to us:
* Teams are created in `MissionCombatantsLogic.OnBehaviorInitialize` (`MB\MissionCombatantsLogic.cs:60`) - so teams
  already exist when our `OnMissionBehaviorInitialize` runs. **[READ]**
* Team AI (`TeamAIGeneral`) + tactic options are added in `MissionCombatantsLogic.EarlyStart` (`:92`). Our behaviour sits
  later in the list, so our `EarlyStart` runs after it (forward loop) -> TeamAI exists in our EarlyStart. **[READ]**
* No soldier exists yet at AfterStart: all initial troops spawn in the first `OnMissionTick` of
  `DeploymentMissionController` (`MB\DeploymentMissionController.cs:83-96` -> `SetupTeams()` `:161`). **[READ]**

### 1.3 Callback signatures (`MB\MissionBehavior.cs`, all `public virtual void` unless noted) **[READ]**
| line | signature | fired from |
|---|---|---|
| 17 | `OnAfterMissionCreated()` | MissionState.HandleOpenNew (only opener-supplied behaviours) |
| 21 | `OnBehaviorInitialize()` | Mission.AfterStart:3835 |
| 25 | `OnCreated()` | Mission.AddMissionBehavior:4660 |
| 29 | `EarlyStart()` | Mission.AfterStart:3843 |
| 33 | `AfterStart()` | Mission.AfterStart:3849 |
| 53 | `OnAgentCreated(Agent agent)` | Mission.CreateAgent:4087 (before build) |
| 57 | `OnAgentBuild(Agent agent, Banner banner)` | Mission.SpawnAgent:4376 (mount, banner null) and :4390 (rider) |
| 61 | `OnAgentTeamChanged(Team prevTeam, Team newTeam, Agent agent)` | Agent.cs:2206 |
| 69 | `OnAgentHit(Agent affectedAgent, Agent affectorAgent, in MissionWeapon affectorWeapon, in Blow blow, in AttackCollisionData attackCollisionData)` | Mission.OnAgentHit:5653 |
| 73 | `OnScoreHit(Agent affected, Agent affector, WeaponComponentData attackerWeapon, bool isBlocked, bool isSiegeEngineHit, in Blow blow, in AttackCollisionData collisionData, float damagedHp, float hitDistance, float shotDifficulty)` | Mission.OnAgentHit:5654 |
| 77 | `OnEarlyAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)` | Mission.OnAgentRemoved:3018 |
| 81 | `OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)` | Mission.OnAgentRemoved:3022 (native MBCallback, :3007) |
| 85 | `OnAgentDeleted(Agent affectedAgent)` | Mission.OnAgentDeleted:2998 |
| 89 | `OnAgentFleeing(Agent affectedAgent)` | Mission.OnAgentFleeing:6778 |
| 93 | `OnAgentPanicked(Agent affectedAgent)` | Mission.OnAgentPanicked:6787 |
| 105/109 | `OnAddTeam(Team)` / `AfterAddTeam(Team)` | TeamCollection.Add, Mission.cs:762/794 |
| 121/126 | `OnEndMissionInternal()` -> `protected virtual OnEndMission()` | Mission.EndMissionInternal:4616 |
| 130 | `OnRemoveBehavior()` | Mission.RemoveMissionBehavior:4677 |
| 134 | `OnFixedMissionTick(float fixedDt)` | Mission.OnFixedTick:3543 (MBCallback isMultiThreadCallable=true!) |
| 138 | `OnPreMissionTick(float dt)` | Mission.OnPreTick:3553 |
| 142 | `OnPreDisplayMissionTick(float dt)` | Mission.OnTick:3756 |
| 146 | `OnMissionTick(float dt)` | Mission.OnTick:3765 |
| 179/183/187 | `OnMissionStateActivated/Finalized/Deactivated()` | Mission.cs:2206/2226/2218 |
| 196 | `OnAssignPlayerAsSergeantOfFormation(Agent agent)` | Team.AssignPlayerAsSergeantOfFormation(MissionPeer,...) Team.cs:388 - MULTIPLAYER ONLY (callers are FlagDomination / MissionNetworkComponent) |
| 200 | `OnDeploymentFinished()` | Mission.OnDeploymentFinished:6819 |
| 204 | `OnAfterDeploymentFinished()` | Mission.OnAfterDeploymentFinished:6836 |
| 208 | `OnTeamDeployed(Team team)` | Mission.OnTeamDeployed:6795 |
| 212 | `OnBattleSideDeployed(BattleSideEnum side)` | Mission.OnBattleSideDeployed:6807 |
| 228 | `OnMissionModeChange(MissionMode oldMissionMode, bool atStart)` - NOTE: gets the OLD mode; read `Mission.Mode` for new | Mission.SetMissionMode:1631 |
| 232 | `protected internal virtual OnAgentControllerChanged(Agent agent, AgentControllerType oldController)` | Agent.cs:1240 |

MissionLogic-only (`MB\MissionLogic.cs`): `OnEndMissionRequest(out bool canLeave)`, `bool MissionEnded(ref MissionResult)`
(polled every 0.1 s mission time by `Mission.CheckMissionEnd` :4811), `OnMissionResultReady(MissionResult)` (:4807),
`ShowBattleResults()` (:4832), `OnBattleEnded()` (only from `Mission.OnEndMissionResult` :4728), `OnRetreatMission()`,
`OnSurrenderMission()`, `OnAutoDeployTeam(Team)`. **[READ]**

**Does not exist in 1.4.8:** `OnFormationUnitsSpawned` (no hit anywhere in TW148). Substitutes: `OnTeamDeployed` /
`OnBattleSideDeployed` (fired by `DefaultBattleMissionAgentSpawnLogic.OnSideDeploymentOver`, `MB\DefaultBattleMissionAgentSpawnLogic.cs:240`,
right after a side's initial troops are spawned, still inside deployment), and the C# event
`DefaultBattleMissionAgentSpawnLogic.OnInitialTroopsSpawned (Action<BattleSideEnum,int>)` (:104). **[READ]**

C# events worth subscribing to (no virtual needed) **[READ]**:
* Mission (`Mission.cs:1552-1586`): `OnBeforeAgentRemoved`, `DeploymentFinishedEvent`, `FormationCaptainChanged`,
  `OnMainAgentChanged`, `OnItemPickUp/Drop`, `Teams.OnPlayerTeamChanged`.
* Team (`Team.cs:185-191`): `OnFormationsChanged (Action<Team,Formation>)`, `OnOrderIssued`, `OnFormationAIActiveBehaviorChanged`,
  `OnFormationsChangedInDeployment`.
* Formation (`Formation.cs:603-619`): `OnUnitAdded`, `OnUnitRemoved`, `OnUnitAttached`, `OnUnitCountChanged`,
  `OnUnitSpacingChanged`, `OnTick`, `OnWidthChanged`, `OnBeforeMovementOrderApplied`, `OnAfterArrangementOrderApplied`.
* FormationAI (`FormationAI.cs:100`): `OnActiveBehaviorChanged`. OrderController: `OnOrderIssued`, `OnSelectedFormationsChanged`.
* Agent: `OnAgentHealthChanged`, `OnMountHealthChanged`.

### 1.4 Per-frame order, iteration, threads
Main thread: `Module.OnApplicationTick` (`MB\Module.cs:463`) -> `GameManagerBase.Current.OnTick` -> `GameStateManager.OnTick`
(`TaleWorlds.Core\...\GameStateManager.cs:193`) -> `MissionState.OnTick(realDt)` (`MissionState.cs:78`) ->
`TickMission` (`:133`) -> `TickMissionAux` (`:212`):
```csharp
CurrentMission.Tick(dt);                       // native IMBMission.Tick; native calls back Mission.OnPreTick (+ OnFixedTick, hits, deaths)
if (_missionTickCount > 2) CurrentMission.OnTick(dt, realDt, updateCamera, asyncAITick);
```
`Mission.OnPreTick` (`Mission.cs:3553`) **[READ]**: `WaitTickCompletion();` (spins `while(!tickCompleted) Thread.Sleep(1)`)
then `for (num = MissionBehaviors.Count-1; num >= 0; num--) MissionBehaviors[num].OnPreMissionTick(dt);`
`Mission.OnTick` (`Mission.cs:3659`) **[READ]**: run queued `_tickActions` -> `MissionTimeTracker.Tick` -> `CheckMissionEnd`
-> return if not Continuing -> reverse loop `OnPreDisplayMissionTick(dt)` (:3756) -> `Handler.UpdateCamera(this, realDt)`
-> `tickCompleted = false` -> reverse loop `OnMissionTick(dt)` (:3765) -> dynamic entities, spawned items ->
`if (doAsyncAITick) TickAgentsAndTeamsAsync(dt); else TickAgentsAndTeamsImp(dt, false);` (:3792-3799).
`TickAgentsAndTeamsImp` (:3624): `TWParallel.For(... Agent.TickParallel)` -> serial `foreach AllAgents: agent.Tick(dt)`
(components' OnTick + AI) -> `foreach Teams: team.Tick(dt)` (TeamAI, Formation.Tick, FormationAI) -> `tickCompleted = true`
-> `MBSubModuleBase.AfterAsyncTickTick(dt)`.
* All behaviour tick loops run in REVERSE list order (Count-1 .. 0). Start-up loops run forward. A module-added behaviour
  (end of list) therefore ticks FIRST each frame. Adding to the end during a reverse loop is not visited this frame;
  removing inside a loop can skip a neighbour. **[READ / INFER]**
* Normal play passes `asyncAITick: true` (`MissionState.cs:201`); fast-forward passes false (sync). **[READ]**
* Thread: OnPreMissionTick / OnPreDisplayMissionTick / OnMissionTick, OnTeamDeployed, OnDeploymentFinished, OnMissionModeChange
  run on the main game thread (MissionState tick path). **[READ]** Native callbacks OnAgentHit/OnAgentRemoved are
  `[MBCallback(null,false)]` (not multi-thread callable) -> main thread during `Mission.Tick`. **[INFER]**
  `OnFixedMissionTick` is `[MBCallback(null, true)]` = multi-thread callable -> may be off-main. **[READ attribute / INFER meaning]**
* The async agents/teams tick runs on another thread, concurrent with the main thread's remaining frame work; the next frame's
  OnPreTick waits for it. **[MEASURED]** (trace: main thread blocked while `TickAgentsAndTeamsImp`'s serial part ran elsewhere)
  plus **[READ]** support: `WaitTickCompletion`, `AddTickActionMT` lock (`Mission.cs:3807`).
  => SAFE WINDOW for reading formations/AI state and issuing orders: `OnPreMissionTick`, `OnPreDisplayMissionTick`,
  `OnMissionTick` (async tick finished, not yet restarted). **[INFER]**
  => Events raised INSIDE the async tick are NOT on the main thread **[INFER from READ call chains]**:
  `OnAgentPanicked` (CommonAIComponent.OnTick -> Panic -> Mission.OnAgentPanicked, `CommonAIComponent.cs:118-135`),
  `Formation.OnTick`, `FormationAI.OnActiveBehaviorChanged` / `Team.OnFormationAIActiveBehaviorChanged`, AI-driven
  `SetMovementOrder` (`OnBeforeMovementOrderApplied`), AI unit transfers (`Team.OnFormationsChanged`, `Formation.OnUnitAdded/Removed`),
  and `AfterAsyncTickTick`. Handlers there must only enqueue.
  `OnAgentFleeing` is main thread: `MissionAgentPanicHandler.OnPreMissionTick` (`MissionAgentPanicHandler.cs:39-53`) collects the
  panicked agents, calls `Retreat()` and then `Mission.OnAgentFleeing` one frame later.
* MissionView (`TaleWorlds.MountAndBlade.View`) gets `OnMissionScreenTick(dt)` from `MissionScreen.OnFrameTick`
  (`...View.Screens\MissionScreen.cs:559-588`, only if `IsMissionTickable`), a separate screen tick whose order relative to the
  async tick is decided natively. **[READ / order unknown]**
* Cost judgement: a per-frame hook is a virtual call inside a list loop; the loop cost is nil. What costs is what we read
  (see 2.4). The measured mods' per-frame behaviours total ~0.3 ms/frame in a 4.4k battle. **[MEASURED]**

### 1.5 Deployment phase and its end
* `DeploymentHandler.AfterStart` sets `Mission.SetMissionMode(MissionMode.Deployment, atStart:true)` and remembers the previous
  mode (`MB\DeploymentHandler.cs:38-42`); `MissionCombatantsLogic.AfterStart` set Battle before it. **[READ]**
* `DeploymentMissionController.AfterStart` sets `Mission.AllowAiTicking = false` (`:29-33`); first `OnMissionTick` -> `SetupTeams()`
  spawns enemy side, sets enemy formations AI-controlled and ticks them once, spawns player side, freezes AI agents
  (`SetIsAIPaused(true)`, alarm None). If `!BattleInitializationModel.CanPlayerSideDeployWithOrderOfBattle()` it finishes at once (`:177-180`). **[READ]**
* Player presses the ready button: `MissionOrderDeploymentControllerVM.ExecuteBeginMission` -> `DeploymentHandler.FinishDeployment()`
  (`ViewModelCollection.Order\MissionOrderDeploymentControllerVM.cs:505`) -> `DeploymentMissionController.FinishDeployment()`
  (`MB\DeploymentMissionController.cs:41-81`):
  `BeforeDeploymentFinished(); Mission.Current.OnDeploymentFinished();` (sets `Mission.IsDeploymentFinished = true`, TeamAI
  OnDeploymentFinished, reverse loop OnDeploymentFinished, then `DeploymentFinishedEvent`) -> agents alarmed + unpaused ->
  player agent Controller=Player -> `AllowAiTicking = true` -> `OnAfterDeploymentFinished()` -> `AfterDeploymentFinished()`
  (BattleDeploymentMissionController: reinforcements on, `RemoveMissionBehavior(_battleDeploymentHandler)` ->
  `DeploymentHandler.OnRemoveBehavior` -> `SetMissionMode(PreviousMissionMode)` -> `OnMissionModeChange(Deployment,false)`)
  -> controller removes itself. **[READ]**
* Ways to notice: `OnDeploymentFinished` (cleanest), `Mission.DeploymentFinishedEvent`, poll `Mission.IsDeploymentFinished`
  (`Mission.cs:1276`), `OnMissionModeChange(oldMode == Deployment)`, `Formation.IsDeployment` (`Mission.Current.Mode == Deployment`). **[READ]**

### 1.6 End of battle
`CheckMissionEnd` -> MissionLogic.MissionEnded -> `MissionEnded = true`, OnMissionResultReady, ShowBattleResults; after
`MissionCloseTimeAfterFinish` -> `EndMissionInternal` (`Mission.cs:4605`) -> listeners' OnEndMission, each behaviour
`OnEndMissionInternal`->`OnEndMission`, agents OnRemove (no OnAgentRemoved behaviour calls here), `Teams.Clear()`, State Over ->
MissionState pops -> `OnMissionStateFinalize` (`Mission.cs:2222`): each `OnMissionStateFinalized()`, then `RemoveMissionBehavior`
for each in reverse (`OnRemoveBehavior`). Closing the game mid-battle skips OnEndMission (memory note
bannerlord-148-behaviour-init-trap) - hook all three behind a once-guard. **[READ]**

---------------------------------------------------------------------------------------------------
## 2. Structure: Mission -> Team -> Formation -> Agent

### 2.1 Teams **[READ]**
* `Mission.Teams` is `TeamCollection : List<Team>` (`Mission.cs:698`). Accessors (`Mission.cs:1302-1326`): `AttackerTeam`,
  `DefenderTeam`, `AttackerAllyTeam`, `DefenderAllyTeam`, `PlayerTeam` (settable), `PlayerEnemyTeam`, `PlayerAllyTeam`, `SpectatorTeam`.
  `Mission.GetTeamsOfSide(BattleSideEnum)` (:5244). Agent lists: `Mission.Agents` (active) / `AllAgents` (`:1398-1400`), `Agent.Main`.
* `TeamCollection.Add` (:751): first team of a side becomes Attacker/Defender, the second AttackerAlly/DefenderAlly; enemies
  set by side (`SetRelations` -> `SetIsEnemyOf`). `AdjustPlayerTeams` (:863) sets PlayerEnemy / PlayerAlly.
* Campaign battle (`MissionCombatantsLogic.OnBehaviorInitialize` :60): player team (player party + everything under the
  player's command), enemy team (one, leader's colours), and at most ONE player-ally team, built when
  `SupportsAllyTeamOnPlayerSide` finds an ally party not under the player's command with troops (:261-273). So allies are
  told apart by Team object: `team == Mission.PlayerTeam` vs `team == Mission.PlayerAllyTeam` (same Side).
* `Team` (`MB\Team.cs`): `Side` (:30, BattleSideEnum), `IsPlayerTeam` (:40 => `Mission.PlayerTeam == this`),
  `IsPlayerAlly` (:52 => same Side as PlayerTeam - TRUE for the player team too), `TeamSide` (PlayerTeam/PlayerAllyTeam/EnemyTeam),
  `IsEnemyOf(Team)` / `IsFriendOf` (:629, native MBTeam), `IsAttacker/IsDefender`, `IsPlayerGeneral`, `IsPlayerSergeant`,
  `GeneralAgent` (:116, settable field-like prop), `Leader` (:145, computed: Agent.Main if on team, else first hero in ActiveAgents
  - loops ActiveAgents each call), `GeneralsFormation`, `BodyGuardFormation`, `ActiveAgents`, `TeamAgents`, `TeamAI`
  (TeamAIGeneral in field battles), `QuerySystem`, `MasterOrderController` / `PlayerOrderController`, `MoraleChangeFactor`.
* Formations: `Team.Initialize` (:258) always makes 10: `FormationsIncludingSpecialAndEmpty` (10 = 8 regular + General(8) +
  Bodyguard(9)), `FormationsIncludingEmpty` (first 8). `GetFormation(FormationClass)`. FormationClass enum
  (`TaleWorlds.Core\...\FormationClass.cs`): Infantry0 Ranged1 Cavalry2 HorseArcher3 Skirmisher4 HeavyInfantry5 LightCavalry6 HeavyCavalry7 General8 Bodyguard9.
* Player control: `Team.SetPlayerRole` (:707) -> `formation.SetControlledByAI(this != Mission.PlayerTeam || !IsPlayerGeneral)`.
  So the player's own formations are NOT AI-controlled when he is general; `Formation.Tick` runs FormationAI only
  `if (Team.HasTeamAi && (IsAIControlled || Team.IsPlayerSergeant))` (`Formation.cs:2299`). The ally team is fully AI.

### 2.2 Formation (`MB\Formation.cs`) **[READ]**
* Identity: `Team` (:100), `Index` (:102), `FormationIndex` (:104, FormationClass slot), `RepresentativeClass` (:181),
  `LogicalClass` (:436), `PhysicalClass => QuerySystem.MainClass` (:494, 15 s cache), `CountOfUnits` (:197 = arrangement units + detached),
  `CountOfUnitsWithoutDetachedOnes`, `DetachedUnits`, `LooseDetachedUnits`, `HasAnyMountedUnit`, `Banner`.
* Position: `CachedAveragePosition` (:260, Vec2), `CachedMedianPosition` (:262, WorldPosition), `CachedCurrentVelocity`,
  `CachedMovementSpeed`, `CachedClosestEnemyFormation`, `SmoothedAverageUnitPosition`, `OrderPosition` (:211, Vec2 from the
  stored WorldPosition), `OrderGroundPosition`, `CurrentPosition` (:556, computed: column -> vanguard agent's Position, else
  CachedAveragePosition + transform), `Direction` (:187, order facing), `CurrentDirection` (:225 = 0.8*QuerySystem.EstimatedDirection + 0.2*Direction),
  `Width` (:422), `Depth` (:217), `UnitSpacing`.
* Orders: `GetReadonlyMovementOrderReference()` (:948, `ref readonly MovementOrder`; fields `OrderEnum` (Charge, ChargeToTarget,
  Move, Retreat, Stop, Advance, FallBack, Follow, FollowEntity, AttackEntity), `OrderType`, `MovementState`, `TargetFormation`,
  `_targetAgent`, `TargetEntity`, `GetPosition(Formation)`), `SetMovementOrder(MovementOrder)` (:701), `FacingOrder` (:396),
  `ArrangementOrder` (:398), `FormOrder` (:400), `RidingOrder` (:402), `FiringOrder` (:404), `GetMovementState()` (:1242).
* Control: `Captain` (:575, setter -> OnCaptainChanged -> agents' UpdateAgentProperties), `PlayerOwner` (:287, setter calls
  `SetControlledByAI(value == null)`), `IsAIControlled` (:184), `SetControlledByAI(bool, bool enforceNotSplittableByAI=false)` (:804),
  `AI` (:235, FormationAI: `ActiveBehavior` (`FormationAI.cs:49`), `IsMainFormation`, `Side`), `IsSplittableByAI` (:318 =
  IsAIOwned && IsConvenientForTransfer), `IsAIOwned` (:330), `TargetFormation`.
* Morale: there is NO formation morale. Only per-agent `CommonAIComponent.Morale` (0-100, `CommonAIComponent.cs:39`), read via
  `agent.GetMorale()` (`AgentComponentExtensions.cs:7`, returns -1 if no component); `IsPanicked`, `IsRetreating` on the component.
  `Team.MoraleChangeFactor` is the only team-level number. Query systems have casualty/power ratios, not morale. A formation
  "morale" would be our own average over its agents.
* Splits/merges visible through: `Formation.TransferUnits(target, n)` (:1977, via MasterOrderController) /
  `TransferUnitsAux` (:1996) -> `Team.TriggerOnFormationsChanged(this)` and `(target)` (:2058); `TransferUnitsWithPriorityFunction`
  (:2498); FormationAI mass transfers (`FormationAI.cs:556`); per-unit `OnUnitAdded` (:2163) / `OnUnitRemoved` (:2226);
  `Team.OnFormationsChangedInDeployment`. 11 call sites of TriggerOnFormationsChanged in total.

### 2.3 Refresh cadence (read cost) **[READ]**
* `QueryData<T>` (`MB\QueryData.cs`): LAZY. `Value` recomputes only when read and `Mission.CurrentTime >= _expireTime`, then
  caches for `lifetime` seconds of mission time. Sync groups recompute together. Not thread-safe (plain fields).
  `Expire()` forces the next read to recompute.
* Formation self-cache timers (`Formation.cs:1940-1943`, checked in `Formation.Tick` :2280, i.e. in the async tick):
  average/median position + velocity every 0.075-0.125 s; integrity data 0.9-1.1 s; movement speed 1.9-2.1 s; closest enemy
  formation 1.4-1.6 s. `OnUnitAddedOrRemoved` resets them. Formation.Tick only runs for formations with CountOfUnits > 0.
* FormationQuerySystem lifetimes (`FormationQuerySystem.cs:314-647`): EstimatedDirection 0.2, EstimatedInterval 0.2,
  WeightedAverageEnemyPosition 0.5, ClosestEnemyAgent / ClosestSignificantlyLargeEnemyFormation / Fastest... 1.5,
  IsUnderCavalryChargeFromFront 2, FormationPower / MeleeFightingPower / unit-class ratios (sync group) 2.5,
  IsUnderRangedAttack / UnderRangedAttackRatio / MakingRangedAttackRatio / inside-castle counts 3, AverageAllyPosition /
  LocalAllyUnits / LocalEnemyUnits (30 m proximity search) / LocalPower* / class booleans 5, MovementSpeedMaximum /
  MaximumMissileRange / CasualtyRatio / HighGround 10, MainClass / MainFormation / local class ratios 15.
* TeamQuerySystem (`TeamQuerySystem.cs:231-560`): Member/Ally/EnemyCount 2, AveragePosition / MedianPosition /
  AverageEnemyPosition / TeamPower / RemainingPowerRatio 5, MedianTargetFormation(+Position) 1, Flank edges 5, class ratios 15,
  TotalPowerRatio etc 10, MaxUnderRangedAttackRatio 3. `DeathCount`, `DeathByRangedCount` are plain counters.
* AI cadence: FormationAI.TickOccasionally every 0.5 s (`FormationAI.cs:116,232`); TeamAI MakeDecision every 5 s
  (`TeamAIComponent.cs:203-207`), occasional tick per `_occasionalTickTime`; TeamAIGeneral think 10 s / apply 1 s (`TeamAIGeneral.cs:12`).
  All gated by `Mission.AllowAiTicking`.
* Practical: reading a stale-but-cached QueryData is free; reading an expired one runs the computation on OUR thread at
  that moment (e.g. LocalEnemyUnits = proximity search). Read in the safe window (OnMissionTick), at our own cadence
  (e.g. once per 1-2 s of mission time), prefer `Formation.Cached*` fields which the game refreshes anyway. **[INFER]**

### 2.4 Agent fields: cheap vs native call **[READ]**
* Direct memory read of a native pointer (no interop): `Agent.Position` (`Agent.cs:680` -> `AgentHelper.GetAgentPosition`,
  `TaleWorlds.MountAndBlade.Helpers\...\AgentHelper.cs:11` `*(Vec3*)ptr`), `State` / `IsActive()` (:1539, :3304), `GetAgentFlags()`
  / `IsHuman` / `IsMount` (:2898), `MovementMode`, `MovementDirectionAsAngle` / `GetMovementDirection()`, controller type.
* Managed fields (free): `Health` (:1477, `_health`), `Formation` (:1102), `Team` (:879), `Character`, `IsHero`,
  `CharacterPowerCached` (:873), `MountAgent`, `IsRunningAway`, morale via `CommonAIComponent` (`GetMorale()`), `IsPanicked`.
* Native interop calls (cost per call): `MovementVelocity`, `Velocity` (+ frame), `AverageVelocity`, `VisualPosition`,
  `LookDirection` (:1463), `GetWorldPosition()` (:2868), `GetCurrentVelocity()`, `IsRetreating()` (the native one, :3309;
  the extension `agent.IsRetreating(true)` reads CommonAIComponent), `GetPathDistanceToPoint`, `CrouchMode`, `WalkMode`.

---------------------------------------------------------------------------------------------------
## 3. Time control

### 3.1 How dt is made (`MissionState.TickMission`, `MissionState.cs:133-210`) **[READ]**
```csharp
CurrentMission.PauseAITick = false;                       // reset EVERY frame (single player)
float num = realDt;
if (Paused || MBCommon.IsPaused) num = 0f;                // MissionState.Paused or engine pause -> dt 0
else if (CurrentMission.FixedDeltaTimeMode) num = CurrentMission.FixedDeltaTime;
if (!GameNetwork.IsSessionActive) { CurrentMission.UpdateSceneTimeSpeed(); num *= CurrentMission.Scene.TimeSpeed; }
if (IsFastForward) { 9 extra sub-ticks of <=0.1 s, sync AI, no camera; then a normal tick }
else TickMissionAux(num, realDt, updateCamera:true, asyncAITick:true);
```
Camera is updated with `realDt` (`Mission.OnTick` -> `Handler.UpdateCamera(this, realDt)`), so the camera keeps normal speed
under slow motion. Behaviours keep getting OnMissionTick with the scaled (or zero) dt.

### 3.2 Levers
1. **Time speed requests** (`Mission.cs:371 struct TimeSpeedRequest(float requestedTime, int requestID)`,
   `AddTimeSpeedRequest` :2113, `RemoveTimeSpeedRequest(int id)` :2128 (RemoveAt(-1) throws if id missing!),
   `GetRequestedTimeSpeed(id, out float)` :2141, `UpdateSceneTimeSpeed` :2083). The scene speed = MIN of all requests, starting
   at 1 -> requests can only SLOW, never speed up; no lower clamp in C# (the cheat key clamps to [0,1], so 0 = frozen time with
   live camera is plausible). **[READ; effect of 0 natively INFER]** Ids in use: 864 order menu (0.25,
   `MissionGauntletSingleplayerOrderUIHandler.cs:330/342`, only if option `BannerlordConfig.SlowDownOnOrder`, default true),
   813 walk/radial menu (0.25, `MissionGauntletMainAgentControlModeView.cs:299`), 624 equip/drop radial (0.25), 1121 cheat
   slow motion (0.1, adjustable, `MissionScreen.cs:3313-3339`, cheat mode only). Pick a unique id; combine via min.
   Effect on player: everything in the scene (agents incl. his own, physics, missiles) runs slower; input works; camera normal.
   Mouse look has a slow-motion sensitivity factor (`MissionScreen.cs:2884`, `Agent.IsLookRotationInSlowMotion` native).
   Sound under slow time: not visible in C#. **[unknown]**
2. **`MissionState.Paused`** (`MissionState.cs:39`, public get/set; `MissionState.Current.Paused = true`): dt = 0, mission keeps
   ticking (behaviours get dt 0), no engine pause, camera input not gated. Used by the cheat "Pause" hotkey
   (`MissionScreen.cs:3342`), debug error mode (:566), native `Mission.PauseMission()` callback (`Mission.cs:6886`); reset to
   false in `MissionScreen.InitializeMissionView` (:380). **[READ]** Simplest "soft pause"; what the engine does with
   animations/sound at dt 0 is native. **[INFER]**
3. **`MBCommon.PauseGameEngine()` / `UnPauseGameEngine()`** (`MB\MBCommon.cs:45-55`): sets static bool `IsPaused` + native
   `IMBWorld.PauseGame/UnpauseGame`. It is a single flag, NOT counted: any closing escape menu / inquiry / options screen /
   retreat widget calls UnPause and cancels everyone's pause. **[READ]** While IsPaused: dt = 0; normal camera input is blocked
   (`MissionScreen.cs:2891` `(!MBCommon.IsPaused || IsPhotoModeEnabled) && ...`); kill-feed / battle UI views skip work.
4. **Escape menu** (`GauntletUI.Mission\MissionGauntletEscapeMenuBase.cs:72-104`): single player only:
   `MBCommon.PauseGameEngine(); Game.Current.GameStateManager.RegisterActiveStateDisableRequest(this);` + a focus layer with
   input restrictions. ActiveStateDisableRequest makes `GameStateManager.OnTick` call `MissionState.OnIdleTick` ->
   `Mission.IdleTick` (native) instead of the mission tick (`GameStateManager.cs:198-200`) -> NO OnPreMissionTick /
   OnMissionTick for anyone while the menu is open. MissionView.OnMissionScreenTick still runs (screen tick). **[READ / last INFER]**
   Same pattern for inquiries with `pauseGameActiveState:true` (`GauntletQueryManager.cs:255-276`), the options screen
   (`MissionGauntletOptionsUIHandler.cs:176`), retreat/surrender popup (`BasicMissionHandler.cs:22`).
5. **Photo mode** (escape menu entry, `MissionGauntletSingleplayerEscapeMenu.cs:148-153`; `MissionScreen.SetPhotoModeEnabled`
   :3604): closes the menu (unpause), then `MBCommon.PauseGameEngine()` + `Scene.SetPhotoModeOn(true)`; no state-disable request,
   so the mission keeps ticking with dt 0 (behaviours still tick). Free camera allowed (photo-mode exception at :2891), mouse shown
   if required, UI hidden. Exit via OnEscape (`MissionGauntletPhotoMode.cs:294`). **[READ]**
6. **Fast forward**: `Mission.SetFastForwardingFromUI(bool)` (`Mission.cs:6854`) -> `IsFastForward` (:1281, native notified);
   MissionState ticks ~10x with sync AI. Cleared on mission end and when the player takes control of an agent. **[READ]**
7. Other knobs: `Mission.AllowAiTicking` (public field :1006; deployment sets false; gates FormationAI/TeamAI/agent AI ticks
   while time runs - agents keep last orders [INFER]); `Mission.PauseAITick` (native, :1201) is overwritten to false every frame
   by MissionState, so it is useless from outside unless re-set inside the tick [INFER]; `Mission.FixedDeltaTimeMode/FixedDeltaTime`.
   `Agent.SetIsAIPaused(bool)` per agent (deployment uses it).

### 3.3 Order menu "slow motion" exactly
`MissionGauntletSingleplayerOrderUIHandler.SetLayerEnabled(true)` (`:318-333`): when the order menu opens, if no radial menu
and `BannerlordConfig.SlowDownOnOrder` -> `AddTimeSpeedRequest(new TimeSpeedRequest(0.25f, 864))`; on close -> remove 864.
The option change handler removes it if the player turns the option off (`:268-271`). Nothing else (no pause). **[READ]**

---------------------------------------------------------------------------------------------------
## 4. Blockers / risks for an "LLM commands troops" design
1. Thread: formation/AI events fire from the async soldiers tick; QueryData is lazy and unsynchronised. Read state and issue
   orders only in OnPreMissionTick/OnMissionTick; do LLM I/O on our own background thread and hand results back through a queue.
2. Pausing: engine pause is one shared bool (menus will undo ours); escape menu stops all mission behaviour ticks; time-speed
   requests can only slow. A "think pause" is best a time-speed request (or MissionState.Paused), owned by us with a unique id.
3. Player's own formations are not AI-controlled when he is general: FormationAI does not run there, so our orders must go
   through the order controllers / SetMovementOrder ourselves; the ally team is a separate, fully AI team (only one per side).
4. No formation morale and no OnFormationUnitsSpawned in 1.4.8.
5. RemoveTimeSpeedRequest with an unknown id throws (RemoveAt(-1)).
