# Battle discovery: what the game exposes inside a battle, and a first recording

I want to explore letting the agents command battle strategy and troop movements inside a battle scene I fight against them. This is the discovery before any design: what Bannerlord 1.4.8 (with TAOM 2.0.26 and my mods) exposes during a battle, read from the decompiled code, and a read-only recorder that captures one battle I play so a design can be written from data. Nothing here designs the feature, and nothing changes how a battle plays.

- **Module 0.34.0** adds the recorder (`BattleRecorder`, `BattleRecord.cs`), off unless `settings.txt` has `battle_record = on`. **Module 0.34.1** adds the survey of the ground (`BattleGroundSurvey`), the castle's and siege's objects, the siege tactics' stages, the announced result, and a retreat told apart from a rout. Its format is in [protocol/README.md](../protocol/README.md#battle-recording-034); the replay tool is `scripts/battle-replay.py`. **Module 0.34.2** drops the ground's material, whose editor-only calls aborted the game as a siege loaded, and adds the `battle_ground` switch.
- The detailed reading notes, with file paths, line numbers and short quotes, each point marked as read in the code or inferred, are in [docs/battle-discovery/notes/](battle-discovery/notes/). Paths there such as `TWMB\Mission.cs` are in the 1.4.8 decompile (`C:\BannerlordArchive\refsrc\TW148`).
- The first recording and its replay: [docs/reports/](reports/) (see "What the recording showed" below).

## The short answer

There is **no blocker** for a read-only recorder, nor (as far as the code shows) for an outside commander later:

| Question | Answer |
|---|---|
| Can a module get into a battle? | Yes: `MBSubModuleBase.OnMissionBehaviorInitialize` adds a `MissionLogic`; start it in `EarlyStart` (the 1.4.8 trap below). |
| Can every order I give be caught? | Yes, during the battle: every path ends in `OrderController.FireOnOrderIssued`, with the formations and the target. Only set-up before the fight escapes (order of battle, auto-deploy). |
| Can the game's AI decisions be read? | Yes. The active behaviour of each formation and the tactic's weights are public; the team's current tactic is a private field (`TeamAIComponent._currentTactic`), read by field without patching. |
| Can an outside commander give orders to the enemy? | Yes: the enemy team's `MasterOrderController`, after `SetControlledByAI(false)`; otherwise the formation AI overwrites any order within half a second. |
| What can one side see? | The game's battle AI sees everything; there is no fog in battles. A sight stand-in (distance, then rays) is the recorder's own. |
| Can a battle be slowed or paused from code? | Slowed: yes (`Mission.AddTimeSpeedRequest`). Paused: only with flags a menu can undo. |
| What does reading cost? | Formations: microseconds. Every soldier at 2 Hz: well under a millisecond. Rays: to be measured (the recorder logs it). |

## Part 1: what the game exposes

### Hooks: how a module attaches to a battle

- **Entry point:** `MBSubModuleBase.OnMissionBehaviorInitialize(Mission)` (`MBSubModuleBase.cs:101`) then `Mission.AddMissionBehavior(...)` (`Mission.cs:4647`), which only calls `OnCreated`.
- **The 1.4.8 start-up trap, confirmed.** `Mission.AfterStart` (`Mission.cs:3823`) runs in this order:
  1. every submodule's `OnBeforeMissionBehaviorInitialize`;
  2. every behaviour's `OnBehaviorInitialize`;
  3. every submodule's `OnMissionBehaviorInitialize`;
  4. every behaviour's `EarlyStart`;
  5. every behaviour's `AfterStart`.

  So a behaviour added in step 3 never gets `OnBehaviorInitialize`; it gets `EarlyStart`, `AfterStart` and the ticks. The earlier battle logging learnt the same lesson.
- **What exists when.**
  - Teams are made in `MissionCombatantsLogic.OnBehaviorInitialize` (`MissionCombatantsLogic.cs:60`), before our hook.
  - Each team's AI and its tactic options are added in that logic's `EarlyStart` (`:92`), before ours.
  - Soldiers appear only on the first `OnMissionTick` of `DeploymentMissionController` (`:83-96`, `SetupTeams`).
  - Our behaviour ticks before that controller's, because tick loops run in reverse list order. So the first frame with soldiers is our second tick.
- **Callbacks used** (`MissionBehavior.cs`):
  - `OnMissionTick(float)` and `OnPreMissionTick(float)`;
  - `OnDeploymentFinished()`;
  - `OnAgentRemoved(Agent affected, Agent affector, AgentState, KillingBlow)`, which fires on the main thread;
  - `OnAgentFleeing(Agent)`, on the main thread one frame after the panic;
  - `OnEndMission()` (protected), `OnMissionStateFinalized()` and `OnRemoveBehavior()`. Closing the game mid-battle skips `OnEndMission`, so the recorder ends on whichever comes first, once.
- **Missing in 1.4.8:**
  - There is no `OnFormationUnitsSpawned`; use `OnTeamDeployed`, or the soldiers' first appearance.
  - `OnAssignPlayerAsSergeantOfFormation` fires in multiplayer only.
- **Deployment ends** when the ready button goes through `DeploymentMissionController.FinishDeployment` to `Mission.OnDeploymentFinished`, which sets `IsDeploymentFinished` and fires `DeploymentFinishedEvent`. The handler is then removed, which fires `OnMissionModeChange` with the *old* mode.

### Threads, and what a per-frame hook costs

- **Main thread:**
  - `OnPreMissionTick`, `OnPreDisplayMissionTick` and `OnMissionTick` run on the game's main thread.
  - The order events from my UI also fire there, synchronously.
- **Second thread:** the soldiers' and teams' update runs there, started right after the behaviours' `OnMissionTick` (`Mission.OnTick` → `TickAgentsAndTeamsAsync`, `Mission.cs:3792-3799`). The next frame's `OnPreTick` waits for it (`WaitTickCompletion`).
  - Inside that thread: the team AI, the formation AI, `Formation.Tick`, AI-driven unit transfers, `OnAgentPanicked`, `Team.OnFormationAIActiveBehaviorChanged` and `AfterAsyncTickTick`.
  - Handlers of those events must only queue.
- **So the safe moment** to read formations and the AI, and later to give orders, is inside `OnPreMissionTick` or `OnMissionTick`.
- **Cost of the hook itself:** a per-frame hook is one virtual call in a list loop, so it costs nothing measurable. What costs is what it reads (see Cost). The mods' per-frame behaviours measured about 0.3 ms a frame in a 4,400-man battle (frame trace, Dec 20).

### Structure: Team → Formation → Agent

- **Teams.**
  - `Mission.Teams` lists them. `PlayerTeam`, `PlayerAllyTeam` and `PlayerEnemyTeam` name them, and `GetTeamsOfSide(BattleSideEnum)` finds a side's.
  - A campaign battle has my team, one enemy team, and at most one **separate ally team** (`MissionCombatantsLogic.cs:261-273`). The ally team holds allied parties not under my command, and the AI runs it entirely.
  - To tell the ally team from mine, compare the objects: `team == Mission.PlayerAllyTeam`. `Team.IsPlayerAlly` is true for my own team too.
- **Formations.** Every team has 10 fixed formations (`Team.Initialize`, `Team.cs:258`): 8 regular slots (FormationClass 0-7: Infantry, Ranged, Cavalry, HorseArcher, Skirmisher, HeavyInfantry, LightCavalry, HeavyCavalry), plus General (8) and Bodyguard (9). Tactics manage only 0-7.
- **A formation's state** (`Formation.cs`):
  - `RepresentativeClass`, `CountOfUnits`.
  - Position: `CachedAveragePosition` and `CachedMedianPosition`. The game refreshes them every 0.075-0.125 s in its own tick.
  - `Direction` (the facing ordered), `Width`, `Depth`.
  - The current orders: `GetReadonlyMovementOrderReference()` (with `OrderEnum`, `TargetFormation` and `OrderPosition`), `FacingOrder`, `ArrangementOrder`, `FiringOrder`, `FormOrder` and `RidingOrder`, each with an `OrderEnum`.
  - `Captain`, `IsAIControlled`, and `AI.ActiveBehavior`.
- **Morale.** There is **no formation morale**. Morale is per soldier only (`CommonAIComponent.Morale`, read with `agent.GetMorale()`). A formation's morale is our own average over its men.
- **Splitting and merging.**
  - `Formation.TransferUnits` / `TransferUnitsAux` raise `Team.OnFormationsChanged`.
  - The AI's mass transfers come from tactics (`ManageFormationCounts`) inside the second thread.
  - When a formation empties outside deployment, it goes back to the AI by itself.
- **Who controls what.** With me as general, my formations are not AI-controlled (`Team.SetPlayerRole`, `Team.cs:707`), and the formation AI does not run for them (`Formation.cs:2299`).
- **The game's cached figures** (`FormationQuerySystem`, `TeamQuerySystem`) are lazy: a value is recomputed only when read after it expires, with lifetimes of 0.2 to 15 s of battle time, and the reads are not thread-safe. A recorder must not trigger recomputation off its moment. The recorder reads plain fields and `Cached*` values only, plus the team's two power ratios at a tactic change.

### My orders: how they reach the game, and whether every one can be caught

- **One path in.** Every order I give during a battle goes through `Team.PlayerOrderController` (`Team.cs:92`, created with the team, its owner set to me at deployment). That covers:
  - the order menu and the F1-F9 keys (1.4.8's "visual orders": `VisualOrder.ExecuteOrder`, `OrderItemVM`);
  - click and drag moves (`OrderTroopPlacer` → `SetOrderWithTwoPositions(MoveToLineSegment...)`);
  - clicking an enemy to charge it (`SetOrderWithFormation(Charge, target)`);
  - facing, width, fire, mount and delegate-to-AI toggles;
  - troop transfers.
- **One event out.** Each `SetOrder*` method ends in `FireOnOrderIssued` *after* the formations already hold the new order (`OrderController.cs`, e.g. L434).
  - Signature: `OnOrderIssuedDelegate(OrderType, MBReadOnlyList<Formation> appliedFormations, OrderController, params object[])`.
  - The extra values are the target: a `WorldPosition` (or two), a facing `Vec2`, a width, a `Formation`, an `Agent`, an `IOrderable`, or a troop count.
  - `Team.OnOrderIssued` (`Team.cs:187`) re-raises every controller's event, so one handler catches mine and the AI's alike.
- **Two details for a listener.**
  - The formation list is the controller's live selection, so copy it in the handler.
  - A click or drag move fires, per formation, one `Move`, one `LookAtDirection` and one `FormCustom`, with that formation's exact place, facing and width (L1602-1604). Then one `MoveToLineSegment` follows for all of them.
- **What escapes the event** (all before the fight, and readable from the formations' state when the battle starts):
  - the order-of-battle screen's troop redistribution and captain placement;
  - the final spots from the "Auto deploy" button;
  - RTS Camera moving my own body into another formation;
  - RTS Camera's hideout fast-forward, in hideouts only.

  The game itself also changes orders without an event:
  - a Charge with no enemies becomes a Stop;
  - a Follow with a dead target becomes a Charge;
  - when I die, my whole team goes to the AI (`Team.DelegateCommandToAI`).
- **RTS Camera Universal.**
  - The loader picks `payloads\v13` on 1.4.8 and loads only that folder. Its Command System and minimap sit in `v13-disabled` and never load; its log shows they last loaded on Sep 11.
  - Its patches change the order menu and mouse input only; orders still go through the controller.
  - It gives orders itself only in hideouts.
  - Free camera hands my body to the AI but leaves the formations alone.
  - Its slow motion, pause and fast forward have no keys bound.
  - One risk: its cheat menu has a "switch team" button, and cheat mode is on. It has never been used.
  - Its Command System must stay disabled, because it would queue orders and apply them outside the event.
- **PlayerSelectionSwitch** works on the campaign map only.

### The game's battle AI: how it decides

Three layers: the **team AI** picks a tactic; the tactic sets **weights** on each formation's behaviours; each formation's **behaviour** turns into its orders.

- **Team AI.**
  - `MissionCombatantsLogic.EarlyStart` (`:92-221`) gives each team a `TeamAIGeneral` in field battles, `TeamAISiegeAttacker` or `TeamAISiegeDefender` in sieges, and the sally-out classes in sally battles. Hideouts get none.
  - Then each team does `QuerySystem.Expire(); ResetTactic();`.
- **Which tactics a campaign battle may use** (`MissionCombatantsLogic.cs:145-181`). The skill counted is the **highest Tactics of any party leader on that side** (`PartyBase.GetTacticsSkillAmount`), not only the general's:

  | Side | Always | Tactics 20+ adds | Tactics 50+ adds |
  |---|---|---|---|
  | Attacker | Charge | FullScaleAttack, RangedHarrassmentOffensive | FrontalCavalryCharge, CoordinatedRetreat |
  | Defender | Charge | FullScaleAttack, DefensiveEngagement, DefensiveLine | FrontalCavalryCharge, DefensiveRing, HoldChokePoint |

  - Sieges: one fixed tactic each, BreachWalls and DefendCastle.
  - Sally battles: hit-and-run or defence, plus Charge.
  - A caravan or villagers' side always gets DefensiveLine (`MissionCaravanOrVillagerTacticsHandler`).
- **When it re-picks** (`TeamAIComponent.cs:203-207`, `MakeDecision`): every 5 s of battle time, a fixed timer.
  - The new pick is `MaxBy(options, weight × (current ? 1.5 : 1))`, so a new tactic must beat the current one by half again.
  - Each tactic's `GetTacticWeight` reads the team's figures:
    - FullScaleAttack: infantry share × √RemainingPowerRatio.
    - FrontalCavalryCharge: cavalry share.
    - Charge: casualties so far and the power ratio.
    - CoordinatedRetreat: rises as power is lost.
    - The defensive tactics: zero unless `IsDefenseApplicable` and the scene has a suitable **tactical position** (high ground, a ring or a choke point).
  - Tactics also have private phases ("battle joined" yes or no, retreat stages).
  - There is **no event** when the tactic changes; the recorder compares `_currentTactic` every frame.
- **Behaviours.**
  - Each formation's `FormationAI` re-picks every 0.5 s.
  - Score = the behaviour's situational `GetAIWeight()` × the `WeightFactor` its tactic set. Typically 1, but TacticCharge sets 10,000 on Charge and DefensiveLine sets 10 on the archers' Defend.
  - The current behaviour gets ×2 for its first 5 s, fading to ×1.2 by 10 s (`PreserveExpireTime`).
  - The active behaviour rewrites the formation's ordinary orders (move, facing, arrangement) on its tick.
  - Public reads: `formation.AI.ActiveBehavior`, `BehaviorCount`, `GetBehaviorAtIndex(i).WeightFactor`, and the events `FormationAI.OnActiveBehaviorChanged` and `Team.OnFormationAIActiveBehaviorChanged` (fired in the second thread).
- **Not side-effect free.** `GetTacticWeight()` and some behaviours' `GetAIWeight()` change state: positions are re-picked and flags set. The recorder never calls them. It records the weights the tactics set and which behaviour won.
- **The general's Tactics skill** decides only which tactics exist (above).
  - It does not make the AI choose better or faster: `MakeDecision` never reads it.
  - In battle the skill's perks act through captains: damage, speed and morale.
- **What TAOM and my mods change here.**
  - Nothing touches how tactics or behaviours are chosen. TAOM's order patches touch only my team.
  - At the soldier level:
    - TAOM's warg riders leave their formation while raging, and its dread aura drains morale.
    - TFAOMFixes streams reinforcements one for one at 8 a second per side, instead of in waves.
    - Bodyguards gives every AI team a guard formation of up to 5 men, with a behaviour the tactics never reset.
  - ChooseYourTroops affects only my opening spawn.
  - Party AI Controls, Improved Garrisons and DismembermentPlus do nothing in battle.
- **Not checked yet.** Two notes from the reading:
  - Ground made by the generated-battlefields mod may have no tactical positions, which would silently drop DefensiveLine, DefensiveRing and HoldChokePoint. `TeamAI.TacticalPositions.Count` shows it.
  - If TFAOMFixes' `tfaomfix.match_hero lords` was ever run on the save, every lord carries my Tactics, and every enemy army gets the full option list. The recording's `tactic_options` show it.

### Levers an outside commander would need

- **Giving orders to any team's formation.**
  - Use that team's `MasterOrderController`. It has no owner, so it can select any living formation, and it plays no voice lines:
    1. `SelectFormation(f)`;
    2. `SetOrder(OrderType.AIControlOff)`;
    3. the order itself, e.g. `SetOrderWithTwoPositions(MoveToLineSegment, a, b)`, `SetOrderWithFormation(Charge, target)` or `SetOrder(ArrangementCloseOrder / HoldFire / StandYourGround …)`.
  - These fire the same `OnOrderIssued`, so a recorder sees them.
  - The direct alternative: `f.SetControlledByAI(false)` and then `SetMovementOrder`, `SetFacingOrder`, `SetArrangementOrder`, `SetFiringOrder` or `SetFormOrder` on the formation.
- **Taking a formation away from the AI** is required.
  - While `IsAIControlled` is true, the formation AI runs every 0.5 s and writes its behaviour's orders straight onto the formation, so an outside order lasts at most half a second.
  - The team AI re-plans every 1 s and re-picks tactics every 5 s. It changes weights and moves troops only in AI-held formations.
  - Its men stay put too (corrected Dec 24): `Formation.IsAIOwned` turns false with `SetControlledByAI(false)`, because every team is created with `IsPlayerGeneral` true, so the field tactics no longer merge or split it. A formation that loses its last man goes back to the AI by itself. The siege tactics' own transfers are not all checked.
- **Giving it back:** `SetControlledByAI(true)` applies the AI's current order at once; follow it with `team.ResetTactic()`.
- **When:** once the fight has begun. At the start of deployment the game puts every enemy formation under the AI and lets it place them in one tick; then the AI is paused until deployment ends, and the end doesn't change who holds a formation (corrected Dec 24). Just after it, Bodyguards still moves the men of the general's guard.
- **Not to use:**
  - `ClearTacticOptions()`: the next tactic decision crashes.
  - `Mission.AllowAiTicking`: it is global, and stops every soldier's own AI too.

### Sight

- **The game's battle AI sees everything.**
  - Formation and team queries scan every enemy by distance only: `FormationQuerySystem.cs:501` (nearest enemy) and `:629` (weighted enemy position, every 0.5 s).
  - Its strength ratios even count reinforcements not yet on the field (`BattlePowerCalculationLogic.cs:31-57`).
  - My own formation markers show every formation too.
- **The only sight rule in a normal battle** is each archer checking his own target (`Agent.GetLastTargetVisibilityState`: not checked, not seen, clear, friend in the way). Siege engines check their shot path.
  - The game's stealth sight (`AgentNavigator.CanSeeAgent`: 30 m, a view cone, one eye-to-eye ray) never runs in battles, because battle troops spawn already alarmed (`MissionBattleSideSpawnContext.cs:373`).
  - There is no view distance or fog of war. Fog only cuts missile range (×0.8), and rain, fog and night only add archer error.
- **Calls for a test of sight:** `Scene.RayCastForClosestEntityOrTerrain`, `Scene.CheckPointCanSeePoint` and `Agent.GetEyeGlobalPosition`, all native.
  - Scenes have tree physics on by default, so trunks probably block rays, while grass and leaves probably do not (inferred). Woods would then give flicker, not cover.
- **The recorder's stand-in.** A side sees an enemy formation if one of its formations is within 40 m of it. Otherwise one ray is cast from its nearest formation (1.7 m over the ground) to the enemy's centre (1.2 m over the ground), and the enemy counts as seen if the ray hits nothing short of it.
  - At most 48 rays a frame.
  - Blind spots:
    - a formation's centre is not where all its men are;
    - forests probably hide no one;
    - a ray from my formation's centre is not what my soldiers on its edge see.

### The ground

The recorder's first version saw only bare terrain heights on a coarse grid. The game exposes much more of the ground, and since module 0.34.1 the recorder surveys all of it:

- **Heights:** `Scene.GetTerrainHeight`. The terrain's own grid is also there, node by node: `GetTerrainData`, `GetTerrainNodeData`, `GetTerrainHeightData`.
- **What stands on the ground:** `Scene.GetHeightAtPoint(point, BodyFlags, ref height)` gives the top of the highest solid body at a point. Its difference from the terrain shows walls, buildings, rocks and trees' trunks, but not leaves, which have no body.
- **Where soldiers can walk:** the walking map, `Scene.GetNavMeshFaceIndex(ref PathFaceRecord, Vec3, bool)`: a point without a face is ground no soldier can stand on (cliffs, deep water, walls' sides, rocks). Also `IsLineToPointClear` and `DoesPathExistBetweenFaces` for whether one place can be reached from another.
- **Water:** `Scene.GetWaterLevelAtPosition(position, useWaterRenderer, checkWaterBodyEntities)` against the terrain gives the depth.
- **What the ground is made of:** the terrain's own grid (`GetTerrainData`, `GetTerrainNodeData`, `GetTerrainPhysicsMaterialIndexData`, `PhysicsMaterial.GetNameAtIndex`).
  - **Not usable in a battle.** The game calls these only on the campaign map or never; they are the editor's.
  - Module 0.34.1 read them in a siege, and the game aborted as the battle loaded: Dec 21, 20:51, `ucrtbase.dll` fail-fast 0xc0000409, no crash report.
  - 0.34.2 dropped them. Since then the survey makes only calls the game's own battle code makes, with the same arguments.
- **The places the map's maker marked for the game's AI:** scene objects of the classes `TacticalPosition` (HighGround, ChokePoint, Cliff, Regional, SpecialMissionPosition, with facing, width, slope and whether it can be climbed) and `TacticalRegion` (Forest, DifficultTerrain, Opening, with a radius). These are the places DefensiveLine, DefensiveRing and HoldChokePoint need. Generated ground may have none.
- **A castle's and a siege's objects:** `CastleGate` (Open, Closed, destroyed), `WallSegment` (`IsBreachedWall`), `BatteringRam`, `SiegeTower`, `SiegeLadder` (each with its own stage), the catapults and ballistas (`SiegeWeapon`), with hit points (`UsableMachine.DestructionComponent`). All are in `Mission.MissionObjects`.
- **A siege tactic's stage:** `TacticDefendCastle.CurrentTacticState` (public: ProperDefense, DesperateDefense, RetreatToKeep, SallyOut) and `TacticBreachWalls._tacticState` (private, read by field).

- **The lesson for any design:** inside a battle, call only what the game's own battle code calls, the way it calls it. A native call the game never makes there can abort the game, and no error handler can catch that.

**How the recorder surveys it.**
- The grid has about 150 points along the battle's longer side, never closer than 4 m: about 5.6 m and 22,500 points on a field like the first recording's, 4 m on a castle's.
- It is surveyed a little each frame from the battle's start: at most 0.3 ms a frame, kept apart from the recorder's own budget. It is usually done during deployment.
- It is written once whole as the `ground` line. The castle's objects are then followed every frame written, and a change of state, a destruction, or a tenth of hit points lost is an `object` event.
- The replay draws the survey: shaded relief with contours, water, what stands on the ground, the ground soldiers cannot walk on, the marked places, and the castle's objects with their state at each moment.
- It can be switched off on its own with `battle_ground = off`; the recording goes on without it.

**Still blind.** It cannot see what the ground is made of (since 0.34.2), leaves and undergrowth, which have no body (a wood shows only where the map's maker marked a forest region, or by its trunks), or roads.

### Time

- **Slowing.** `Mission.AddTimeSpeedRequest(new Mission.TimeSpeedRequest(speed, id))` / `RemoveTimeSpeedRequest(id)`.
  - Requests combine as the minimum, so they can only slow, never speed up.
  - The game applies no lower limit.
  - The camera stays at full speed.
  - The order menu itself slows to 0.25 (id 864, the "slow down on order" option, on by default).
  - `RemoveTimeSpeedRequest` throws if the id is not there.
- **Pausing.**
  - `MissionState.Paused` is a soft pause: battle time stops, our hooks keep ticking, and the camera stays free.
  - `MBCommon.PauseGameEngine` is one shared on/off flag. Closing any menu clears it, cancelling a pause of ours, and it also blocks normal camera control.
  - The Escape menu switches the mission to idle ticks: no `OnMissionTick` runs while it is open.
  - Photo mode uses the engine pause, with our hooks still ticking at zero time.
- **What slowing does to sound and animation** is decided inside the engine and cannot be seen in the C# code.

### Cost of reading

- **Plain reads:**
  - Direct memory reads, no call into the engine: a soldier's `Position`, `State` and flags (`AgentHelper`, a pointer read).
  - Plain managed fields: `Health`, `Team`, `Formation`, morale, and every formation field and order.
- **Calls into the engine:** eye position, look direction, velocity, target, AI state, every ray, and nearby-soldier searches (which also take a global lock).
- **Speeds measured on this laptop:** one crossing into the engine takes about 8-10 ns, a field read about 0.5 ns. The engine's own work comes on top.
- **Estimates per read,** with a 1,500-man battle at about 24 ms a frame and a 500-man one at about 12 ms. The budget is about 0.1-0.25 ms a frame, with no single frame over 0.5 ms:

  | What is read | 500 men | 1,500 men |
  |---|---|---|
  | Formations only | ≤ 20 µs | ≤ 20 µs |
  | Every man, plain fields | 25-150 µs | 75-450 µs |
  | Every man + 3 engine calls | 55-315 µs | 0.17-0.95 ms |

  Formations at 10 Hz fit easily. Every man fits at 2 Hz, or at 10 Hz split over frames.
- **Unknown until measured in the game:** the cost of one ray (guessed at 2-20 µs), which decides whether sight at 10 Hz is affordable. Battles already keep one core near full ([PLAN.md](PLAN.md)), and rays can only run on that thread. The recorder logs its time on the game's thread for every frame (`ms`, `rays`, the end line's median, 95th and worst), and raises `battle_recorder_slow` over 2 ms a frame written or 0.5 ms between frames.

### The earlier battle logging

- **Where it is.** It lives in TFAOMFixes: `C:\BannerlordArchive\src-TFAOMFixes148`, with an older ancestor in `src-TFAOMFixes\SessionLog.cs`.
  - It writes to `%LOCALAPPDATA%\TFAOMFixes`: `boot_log.txt`, and one `profile_<time>.csv` per battle (145 of them).
  - Its switch file is set to `profile`, so it runs in every battle today.
- **The pieces:**
  - a heartbeat counted on `Mission.Tick`;
  - a background watcher every 2 s ("got going", "still loading", "STOPPED BEATING", a "battle over" summary, and the console command `tfaomfix.battlestate`);
  - an end mark that notices however the battle ends;
  - a frame profiler started in `EarlyStart`, which queues one CSV row a second and writes 10-second reports and `profile_live.txt`;
  - samplers that read 8 soldiers a frame;
  - one line per reinforcement.
- **What it taught** (a pattern to follow, not code to copy: this project never copies from TFAOMFixes):
  - start in `EarlyStart`;
  - count time in real seconds;
  - keep quiet while loading or in the background;
  - open the battle's file late, and only for combat;
  - sample a few soldiers, not all;
  - end with one summary line.
- **What it costs.** Its "full" modes were turned off for their cost: a catcher on every beat, a listener on every error, and a helmet audit of every soldier in one frame. "profile-deep" doubled the soldiers' update and made 85% of the garbage. Logs written into OneDrive slowed battles.
- **What a new recorder can reuse:** its per-battle frame-time CSV gives the baseline frame times to compare against with this recorder on and off.

### Generated ground

- The generated-battlefields mods (ProceduralScenes with TAOMProceduralScenes, started only in my own play) reuse the scene slots `scn_generated_terrain1` to `5`.
- The reliable check is `Mission.SceneName.StartsWith("scn_generated")`, the add-on's own test; it needs no reference to either mod.
- Only field and caravan battles are swapped, never sieges, and TAOM's own hand-made fields are kept.

## The recorder (module 0.34.0)

- **What it is.** It is read-only:
  - it never gives an order, never changes the AI and never touches the campaign;
  - it never calls an AI scoring function, and patches nothing;
  - the series copy (`series-0.31.4`) is untouched.
- **When it runs.** It is attached by `SubModule.OnMissionBehaviorInitialize` only when `battle_record = on`, in a campaign battle I am in (`MapEvent.PlayerMapEvent`, `CombatType == Combat`).
- **On the game's thread** (`BattleRecorder`, a `MissionLogic`):
  - `EarlyStart` subscribes to every team's `OnOrderIssued`.
  - Every `OnMissionTick`, it compares each team's `_currentTactic` and each formation's `ActiveBehavior` with the frame before. A change is an event.
  - At `battle_record_hz` (default 2) it writes a frame:
    - every formation's state, orders, behaviour and the tactic's weights;
    - morale and runners from one pass over the soldiers;
    - losses (from `OnAgentRemoved`);
    - up to 300 soldiers' positions;
    - contacts and routs;
    - sight, with at most 48 rays.
  - Order events may come from the second thread (the AI's transfers), so they only build a record and queue it.
- **On the helper:** `BattleLog` writes `data\<campaign id>\battle-<time>.jsonl` beside `in_person.jsonl`. The game's thread never writes a file.
- **The header:**
  - the kind of battle, the place, the scene, and whether the ground was generated;
  - the teams with their realm, general, Tactics, men, team AI class and **tactic options**;
  - the battle's edge, and a terrain height grid over it.
- **The end line:** totals, the result, and the recorder's own cost.
- **The replay tool** is `scripts/battle-replay.py <file>`. I chose a script over Runs.exe or the dashboard: it needs no build, it never touches the game or a running program, and the page it writes is a single file with the recording inside, which can be kept in the repository and opened anywhere.
  - The page draws everything itself on a canvas: the ground's heights and edge, formations as boxes of their width and depth turned to their facing, the soldiers' sample as dots, my orders as arrows and lines, and the AI's tactic changes as captions.
  - A headless Chrome or Edge takes PNGs of key frames from the same page: the start, first contact, the turning point (the biggest one-minute swing), the first rout and the end.
- **Checks outside the game.**
  - The smoke test (`Battle0340.cs`, 8 checks) writes a made-up battle through the real writer and reads it back.
  - The replay tool runs on that sample.

## What the recording showed

The first recording is a field battle on generated ground, which I fought and won on Dec 21: [docs/reports/2026-12-21-first-battle-recording.md](reports/2026-12-21-first-battle-recording.md), with its replay and pictures in [docs/battle-discovery/first-recording/](battle-discovery/first-recording/). The sides: 900 of mine against Dol Guldur's 2,700 on the field at a time, both refilled by reinforcements; 1,448 against 12,770 men lost; 33 minutes of battle time.

- **The recording is complete.**
  - Every change to my formations' orders between frames has an order event.
  - The game's own deployment defaults also come through my controller, at the very start.
  - The only changes without an event belong to the Bodyguards mod's guard formation, which the game's AI runs.
- **The recorder held its budget on the median:** 0.96 ms per frame written, 95th 1.77 ms.
  - Its cost grows with the men on the field (0.48 ms at about 500, 1.39 ms at 3,600) and with the rays.
  - The worst frame, 21.2 ms, was the first, when it reads the ground's heights.
  - 176 frames or ticks went over budget, mostly in the opening minutes with 3,600 men on the field.
  - So 2 Hz with rays fits. 10 Hz would need the soldiers' pass spread over frames.
- **The team AI changed tactic only 5 times in 33 minutes:** FullScaleAttack → RangedHarrassmentOffensive → Charge → FullScaleAttack → CoordinatedRetreat.
  - Each change came at a power-ratio level (2.75, 2.64, 2.47, 1.37, 0.72), not on a particular move of mine.
  - The battle turned on its all-out charge at 673 s, after which it lost 2,509 men in three minutes against my 141.
- **The formation AI flaps.** The enemy's cavalry, archers and horse archers changed behaviour 60 to 107 times each. Up to a third of those changes came within 2 s of the one before, down to a single 0.5 s tick.
- **The rout event also fires on an ordered retreat.** The enemy's last "rout" was its retreat tactic's run for the border, at morale 90.
- **Generals' Tactics of 330 on both sides** gave the enemy every attacker tactic. This is probably the TFAOMFixes parity command, and it matters for any comparison.
- **The sight stand-in** found enemy formations hidden more often than seen (21,793 against 18,000 tests). That needs a check before a design leans on it.

The second recording is a siege: my storm of Tham Aeldir, won on Dec 21. The report is [docs/reports/2026-12-21-second-battle-recording-siege.md](reports/2026-12-21-second-battle-recording-siege.md), with its replay and pictures in [docs/battle-discovery/second-recording/](battle-discovery/second-recording/). I had 2,148 men against a garrison of 853 with no general; 5.6 minutes of battle time; I lost 31 men and the garrison all of them.

- **The recording is complete again.**
  - My 85 order events after the start are there, including the order to push the battering ram (the siege-object path, with the object's type).
  - The only unmatched changes are the game's own: Charge became Stop when no enemy was left.
  - The game's siege set-up gives both sides the same defaults at the start.
- **In a siege the team AI never changes its one tactic.** Its reactions show elsewhere:
  - in its formations' behaviours, among them a new group made at 210 s to kill attackers inside the castle (`BehaviorEliminateEnemyInsideCastle`);
  - in 10 unit transfers between formations through its own controller, thickening the points under attack.
  - The tactic's internal state (`TacticDefendCastle.CurrentTacticState`, public) was not yet recorded; module 0.34.1 records it each frame and as a `stage` event.
- **What a siege commander would need that the recorder lacked:** the siege engines' state (built, moving, destroyed), the gate and the walls; the ground's heights alone showed the castle only as a hill. Module 0.34.1 adds them (see "The ground").
- **The end line said "battle ended", not "won".** The game had not filled in the siege's result when the recorder ended, so the result must come from the game's announcement of it.
- **The cost matched the field battle:** a median 1.03 ms per frame written with 3,000 men on the field.

The third recording is the first with the ground surveyed: my defence of Tham Aeldir against Rhûn, which I left before its end. The report is [docs/reports/2026-12-21-third-battle-recording-siege-defence.md](reports/2026-12-21-third-battle-recording-siege-defence.md), with its replay and pictures in [docs/battle-discovery/third-recording/](battle-discovery/third-recording/).

- **The survey:** 14,043 points, one every 4.1 m. It was whole 3.3 s after the soldiers appeared, at a cost of 34 ms of the game's thread over 103 frames.
- **What it found:**
  - the castle's walls and buildings (982 points);
  - the water along the north edge (2,817);
  - 24 plain marked positions, none of them high ground or a choke point;
  - 87 castle and siege objects.
- **The walking map's test has some false spots.** 93% of the soldiers sampled stood on ground it marks walkable; 7% stood where it says they cannot.
- **The siege as events:** Rhûn's tower was destroyed before it reached the walls (108-176 s). Its ram broke the outer gate (15,000 hit points) in 28 s and the inner gate by 214 s. Its BreachWalls went to total attack at 824 s.
- **The cost:** a median 1.35 ms per frame written.
- **A mod moves my men between formations.** 2,662 unit transfers on my side, about two a second, came through the game's own controller, between my archer groups and slot 6 (the Bodyguards mod's guard, likely). They are 92% of the events.

Recordings four to six are two defences of Tham Aeldir against Rhûn that I won, and a field battle on generated ground. They are written up in [docs/reports/2026-12-22-battle-recordings-four-to-six.md](reports/2026-12-22-battle-recordings-four-to-six.md), with all eight recordings in one table. Each is in its folder under [docs/battle-discovery/](battle-discovery/). Since then every recording is kept whole there, gzipped, and the two short tries that were not written up are in `partial-recordings/`.

- **Rhûn's storms ended by its own tactic, not by its men's morale.**
  - Twice BreachWalls went from total attack to Retreating, and its men ran on an order at morale 93 to 100.
  - No formation of Rhûn's routed in either battle.
- **The same defence played twice from one save** went from 1,945 lost against 3,175 (third recording, left after 20 minutes) to 209 against 6,064 (fourth, won). My bow's arrows were ballista bolts in the fourth. The recorder cannot say how much of that is the bow (open question 9).
- **The game mends a castle's gates between storms of one siege.**
- **Generated ground marks places a commander could use:** 4 of high ground and 4 openings in the sixth recording. The castle's map had only plain ones.
- **The recorder held as before:** a median 1.29 to 1.54 ms per frame, each survey 31 to 38 ms spread over 100 to 125 frames, and no error.

## Levers and constraints a design must respect

- **Hooks:** a `MissionLogic` added in `OnMissionBehaviorInitialize`, started in `EarlyStart` and ended once, on whichever of `OnEndMission`, `OnMissionStateFinalized` and `OnRemoveBehavior` comes first.
- **Threads:**
  - Read state and give orders only in `OnPreMissionTick` / `OnMissionTick`.
  - AI events and AI-made order events arrive in the soldiers' parallel update, so they must only queue.
  - Never call the game from our helper's thread. The agents' answers would arrive on the helper and wait for the next frame's safe moment.
- **Costs:**
  - Reading formations is free.
  - Reading every soldier at 2 Hz costs well under a millisecond a frame.
  - Rays and other calls into the engine are what must be budgeted. The recorder measures them.
  - Battles already keep the main core near full.
- **How the AI reacts to orders from outside:**
  - An AI-held formation overwrites any order within 0.5 s.
  - A formation taken with `SetControlledByAI(false)` keeps its orders and, in field battles, its men (corrected Dec 24: `IsAIOwned` turns false with it).
  - The team AI keeps re-picking tactics every 5 s for the formations it still holds.
  - Giving back takes `SetControlledByAI(true)` + `ResetTactic()`.
  - The `MasterOrderController` path fires the same events as mine, so a recording of an agent-led battle would look like one of mine.
- **Sight:** the game's AI is all-seeing. A fog-respecting commander would start with less than the AI it replaces. To be fair, it needs the same sight rule on both sides, or it accepts the gap.
- **Time:**
  - Slowing is possible: one request, the minimum wins, and the camera keeps full speed.
  - A pause of our own that a menu cannot undo is not.
  - A model's answer of 10-90 s is 10-90 s of battle at full speed, against battles I fight of about 10 minutes.

## Risks

- **Version drift.** `_currentTactic` and `_availableTactics` are private fields of 1.4.8, read by name, and would move with a game update. The recorder then records no tactic and says so; it does not fail.
- **Silent failures.** TAOM's crash catcher wraps the mission's tick (inferred), so an error in AI code or in a future patch could be swallowed without a trace. The recorder catches its own errors and writes them to our error log.
- **The camera mod's switch-team cheat** would make the enemy my team mid-battle. The recorder would then follow the new `PlayerTeam` for roles only from the next battle.
- **The camera mod's Command System,** if it is ever enabled, queues orders outside the order event.
- **Generated ground** may give the defender fewer tactics than hand-made ground (no tactical positions), so battles on it may not be comparable with others.
- **Mods acting at the soldier level** blur the AI picture:
  - Bodyguards' formation 9;
  - TAOM's raging warg riders and dread aura;
  - TFAOMFixes' reinforcement stream re-triggering merges.
- **A model in the loop** answers in 10-90 s while the AI re-plans every 0.5-5 s. Anything an agent commands must be carried out between its answers by coded behaviour.

## Open questions for me to decide

None of these is decided here; each has my reading of the trade-off.

1. **Who commands the enemy's side.**
   - *The realm's own agent*, in its continuous conversation: it knows the war and the lords, but its context is large and its answers slow, and a battle would interrupt its war.
   - *A battle commander* it briefs: fresh, small, fast, and briefed with the realm's intent. But the briefing is a new seam where intent can be lost.
2. **How often a model can act.** With 10-90 s answers, a 10-minute battle gives roughly 7-60 decisions.
   - A plan at the start (deployment and a first move) plus a few re-plans on events (contact, a rout, a tactic flip of mine, a flank turned) fits.
   - Anything faster than a few calls a minute does not.
3. **What coded behaviours carry out its orders between calls.**
   - *The game's own behaviours, steered by weights* (set a tactic or `SetBehaviorWeight`): cheap and robust, but coarse.
   - *Our own small behaviours* (hold this line, screen that flank, charge when they close within X, fall back when losses pass Y): precise, but more to build and test.
   - *Direct orders only*: simplest, but stale between calls.
4. **Which battles come first.**
   - Field battles on generated ground: most frequent in my play, and the ground is drawn from the map.
   - Sieges: one fixed tactic each, so less to gain from choosing tactics, more from timing.
   - Hideouts: no team AI at all.
5. **How much the commander sees.**
   - Everything, as the game's AI does: a fair fight with the AI, and simple.
   - The recorder's sight stand-in: closer to a real commander, but weaker than the AI it replaces.
6. **Whether to slow the battle while the model thinks.**
   - Slowing to 0.25 while a call is out keeps decisions timely, but changes how I play.
   - Never slowing is fair to me, but stale for the agent.
7. **How to measure it against the game's own AI.**
   - The same battle (same save, same armies, same ground) fought by me against the game's AI and against the agent, several times each. Compare losses, the result, and the time to break.
   - The recorder's files give the frames for both. Generated ground varies, so the same scene seed matters.
8. **How much of the enemy to hand over.** All formations, or only some (e.g. the cavalry) with the rest on the game's AI, which keeps re-picking tactics for the formations it still holds.
9. **Whether the recorder should note whose blows they were.**
   - The game hands the recorder the striker with each man it takes off the field, so the striker's formation (or me in person) costs one more field per loss.
   - A siege object's hits would need a hook on the object's own hits, which the recorder does not have.
   - Without them, a change of weapon, mine or the enemy's, can be judged only by the totals, as with my bow in recordings three and four.

## Running it

1. Close the game. Then `scripts\deploy.ps1` (it refuses while the game runs), and set `battle_record = on` in `%LOCALAPPDATA%\BannerlordAgents\settings.txt` (and `battle_record_hz` if wanted).
2. Play a battle. The file appears in `%LOCALAPPDATA%\BannerlordAgents\data\<campaign id>\` as `battle-<time>.jsonl`; the session's trace has `battle` lines ("recording", "recorded") and any `battle_recorder_slow` alarm.
3. Run `python scripts\battle-replay.py <file> --out <folder>`: the page and five PNGs (start, first contact, the turning point, the first rout, the end). For a long battle add `--every 2` (one frame a second); for a copy to keep, `--every 20 --agents 100 --trim-out <file>`.
4. To keep a recording, gzip it into its folder under `docs/battle-discovery/` (`battle-<time>.jsonl.gz`, about a tenth of its size). The replay script reads a gzipped recording as it is.
