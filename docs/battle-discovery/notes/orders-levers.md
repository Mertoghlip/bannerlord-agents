# Battle orders: how they flow, can every player order be caught, levers for an outside commander

Discovery only (read-only). Bannerlord 1.4.8, TAOM 2.0.26 pack. Written 2026-12-21.
Legend: **[read]** = seen in the decompiled code at the cited line; **[inferred]** = my conclusion from reading, not run in game.

Base paths used below:
- `MB`  = `C:\BannerlordArchive\refsrc\TW148\TaleWorlds.MountAndBlade\TaleWorlds.MountAndBlade\`
- `MBV` = `C:\BannerlordArchive\refsrc\TW148\TaleWorlds.MountAndBlade.View\`
- `VMC` = `C:\BannerlordArchive\refsrc\TW148\TaleWorlds.MountAndBlade.ViewModelCollection\`
- `GUI` = `C:\BannerlordArchive\refsrc\TW148\TaleWorlds.MountAndBlade.GauntletUI\TaleWorlds.MountAndBlade.GauntletUI\`
- `RTS` = `<scratch>\decomp\RTSCamera_v13\` (new decompile of `payloads\v13\RTSCamera.dll`, which also contains the MissionSharedLibrary code)
- `RTSL` = `...\battle-discovery\decomp\RTSCameraLoader\` (loader), `RTSCS` = `...\battle-discovery\decomp\RTSCameraCommandSystem_v13disabled\` (the disabled Command System, decompiled for comparison only)

---------------------------------------------------------------------------------------------------

## 1. The player's orders

### 1.1 Who holds the order controllers [read]

`MB\Team.cs`
- L16 `private List<OrderController> _orderControllers;`
- L90 `public OrderController MasterOrderController => _orderControllers[0];`
- L92 `public OrderController PlayerOrderController => _orderControllers[1];`
- L279-288 `Initialize()`: both are created with `new OrderController(Mission, this, null)` (Owner = null) and each one's `OnOrderIssued` is forwarded into the team: `orderController.OnOrderIssued += OrderController_OnOrderIssued;`
- L187 `public event OnOrderIssuedDelegate OnOrderIssued;` (team-level event; L328-331 just re-raises every controller's event)
- L695-705 `GetOrderControllerOf(Agent agent)`: finds the controller whose `Owner == agent`, else creates a new one (Owner = agent) and also forwards its event to `Team.OnOrderIssued`. Used by multiplayer sergeants; single-player uses `PlayerOrderController`.
- L210-220 `SetCustomOrderController(master, player)` swaps both controllers and copies the delegates across (`AssignDelegatesToController`, OrderController.cs L78-82). No caller in the native land-battle code I read; the Naval DLC is the likely user and it is OFF in LauncherData.xml (`NavalDLC` `<IsSelected>false`).

The player's controller gets its owner when the player's team deploys: `MB\AssignPlayerRoleInTeamMissionController.cs` L53 `team.PlayerOrderController.Owner = base.Mission.InitialPlayerAgent;` and, if the player is general, L58 `item.PlayerOwner = base.Mission.InitialPlayerAgent;` for every formation, then L61 `SelectAllFormations()`.

Every team (player, ally, enemy) gets a team AI: `MB\MissionCombatantsLogic.cs` L97-101 field battle `team2.AddTeamAI(new TeamAIGeneral(base.Mission, team2));`, sieges L106-113 `TeamAISiegeAttacker/Defender(..., 5f, 1f)`.

### 1.2 Selection [read] — `MB\OrderController.cs`
- L103-125 `protected virtual SelectFormation(Formation, Agent selectorAgent)`; L127 public `SelectFormation(Formation)` uses `Owner`. Asserts (does not throw) if already selected/not selectable.
- L174-181 `IsFormationSelectable`: `if (selectorAgent == null || formation.PlayerOwner == selectorAgent) return formation.GetCountOfUnitsWithCondition(a => a.Health > 0f) > 0;` → a controller with Owner == null (MasterOrderController) can select ANY formation of its team that has living men.
- L132-150 `DeselectFormation`, L192-217 `SelectAllFormations`, L219-230 `ClearSelectedFormations`.
- L48 `public event Action OnSelectedFormationsChanged;` (no arguments), raised in L94-101.

### 1.3 Issuing — every public order method ends in `FireOnOrderIssued` [read]

`MB\OnOrderIssuedDelegate.cs` L5:
```csharp
public delegate void OnOrderIssuedDelegate(OrderType orderType, MBReadOnlyList<Formation> appliedFormations, OrderController orderController, params object[] delegateParams);
```
`MB\OrderController.cs` L46 `public event OnOrderIssuedDelegate OnOrderIssued;`, L1683-1689 `FireOnOrderIssued(...)` just invokes it.

Common shape of each method: `BeforeSetOrder(orderType)` → (client network message) → mutate the selected formations → `AfterSetOrder(orderType)` → `FireOnOrderIssued(...)`. So the event fires **synchronously, once the formations already carry the new order**, in the same frame, on the main thread (inside the UI tick).

| Method (OrderController.cs) | Order types handled | What it does to formations | delegateParams |
|---|---|---|---|
| `SetOrder(OrderType)` L232-435 | Charge, StandYourGround, AdvanceTenPaces, FallBackTenPaces, Advance, FallBack, Retreat, LookAtEnemy, HoldFire, FireAtWill, Dismount, Mount, AIControlOn, AIControlOff, Arrangement* (Line/CloseOrder=ShieldWall/Loose/Circular/Schiltron=Square/Vee=Skein/Column/Scatter), FormDeep/Wide/Wider | `SetMovementOrder(MovementOrder.MovementOrderCharge)` etc., `SetFacingOrder`, `SetFiringOrder`, `SetRidingOrder`, `SetControlledByAI`, `SetArrangementOrder`, `SetFormOrder` | none (L434) |
| `SetOrderWithAgent(OrderType, Agent)` L747-770 | FollowMe | `SetMovementOrder(MovementOrder.MovementOrderFollow(agent))` | `(Agent)` (L769) |
| `SetOrderWithPosition(OrderType, WorldPosition)` L772-814 | Move, LookAtDirection, FormCustom | `MovementOrderMove(pos)` / `FacingOrderLookAtDirection(dir)` / `FormOrderCustom(width)` | `(WorldPosition)` (L813) |
| `SetOrderWithFormation(OrderType, Formation)` L816-848 | Charge, Advance | `SetMovementOrder(Charge/Advance)` then `SetTargetFormation(target)` | `(Formation target)` (L847) |
| `SetOrderWithFormationAndPercentage` L850-864 | none valid (asserts) | nothing | `(Formation, float)` |
| `SetOrderWithFormationAndNumber(Transfer, Formation, int)` L931-995 | Transfer | `TransferUnitsAux` per selected formation | `(Formation target, int n)` or `(Formation target, object[]{total, perFormation...})` when >1 source |
| `TransferUnitWithPriorityFunction(...)` L866-924 | Transfer (order-of-battle screen) | `TransferUnitsWithPriorityFunction` | same as above |
| `SetOrderWithTwoPositions(OrderType, WorldPosition, WorldPosition)` L997-1022 | MoveToLineSegment, MoveToLineSegmentWithHorizontalLayout | via `MoveToLineSegment` (below) | `(WorldPosition p1, WorldPosition p2)` (L1021) |
| `SetOrderWithOrderableObject(IOrderable)` L1024-1113 | `target.GetOrder(side)`: Use, AttackEntity, PointDefence, Move, MoveToLineSegment(+Horizontal), FollowEntity | `StartUsingMachine` / `MovementOrderAttackEntity` / `MovementOrderMove` / `MovementOrderFollowEntity` | `(IOrderable target)` (L1112) |
| `TransferUnits(source, target, count)` L1650-1654 | Transfer | `TransferUnitsAux` | `(Formation target, int count)`; appliedFormations = `{source}` |
| `SplitFormation(formation, count)` L1656-1681 | Transfer (AI use: `Formation.cs` L1957 calls `Team.MasterOrderController.SplitFormation`) | | `(Formation newFormation, int n)` |

**MoveToLineSegment sub-events** (L1551-1632): for click/drag moves, before the summary event, it fires one event *per formation* with a fresh one-element list:
- normal line: L1602-1604 `FireOnOrderIssued(OrderType.Move, [f], this, WorldPosition)`, `(LookAtDirection, [f], this, Vec2 direction)`, `(FormCustom, [f], this, float width)`;
- "line too short" (single click): L1614-1615 `(Move, [f], pos)` + `(LookAtEnemy, [f])`, or L1623-1624 `(Move,[f],pos)` + `(LookAtDirection,[f], Vec2)`.
Then the outer `SetOrderWithTwoPositions` fires `(MoveToLineSegment[WithHorizontalLayout], SelectedFormations, p1, p2)`. So one drag = 3×N + 1 events; the per-formation ones carry each formation's exact destination, facing and width. [read]

**Gotchas for a listener** [read]:
- `appliedFormations` is usually `SelectedFormations`, i.e. the controller's live `_selectedFormations` list (L40, L434). Copy it inside the handler; it changes on the next selection.
- `BeforeSetOrder` (L728-745) silently does two things with no event of their own: deselects formations that are no longer selectable, and for any order other than AIControlOn/Off: `if (selectedFormation.IsAIControlled && selectedFormation.PlayerOwner != null) selectedFormation.SetControlledByAI(false);` → giving any order to a delegated formation takes it back from the AI.
- `TryCancelStopOrder` (L1740-1750) silently turns a Stop into a Move-in-place before facing/arrangement/form/mount orders.
- `GetOrderFormCustomWidth` (L1645-1648) uses `Agent.Main.Position` — width orders depend on the player agent existing.
- `AfterSetOrder` (L698-726): forces agents to refresh their formation slots, randomises decide times, plays voice/gesture only `if (Owner != null && AreGesturesEnabled())`.
- `AddOrderOverride`/`GetOverridenOrderType` (L1696-1738) are dead code: nothing consults `orderOverrides`.

**Other order events** [read]:
- `Formation.OnBeforeMovementOrderApplied` (`MB\Formation.cs` L617, raised L703 at the top of `SetMovementOrder`): `Action<Formation, MovementOrder.MovementOrderEnum>`. Fires for EVERY movement-order change (player, AI, substitution), carries only the enum — no position. There is no `OnMovementOrderChanged`.
- `Formation.OnAfterArrangementOrderApplied` (L619, raised L751): `Action<Formation, ArrangementOrderEnum>`; also fires for AI changes.
- No events for facing / firing / form / riding changes (L733-802 plain setters).
- `Team.OnFormationAIActiveBehaviorChanged` (`Team.cs` L189): `Action<Formation>` when a formation's AI behaviour switches.
- `Team.OnFormationsChanged` (L185): `Action<Team, Formation>` — fired by mass re-arrangement (order of battle) and unit moves.
- `SiegeWeaponController.OnOrderIssued` (`MB\SiegeWeaponController.cs` L22, raised L264): `Action<SiegeWeaponOrderType, IEnumerable<SiegeWeapon>>` — separate event for siege engine orders; in 1.4.8 the only caller I found is the multiplayer network handler (`MissionNetworkComponent.cs` L1059), no single-player UI path. [read/inferred]
- Native subscribers to learn from: `MBV\TaleWorlds.MountAndBlade.View.MissionViews.Sound\MusicBattleMissionView.cs` L81, `MB\AgentVictoryLogic.cs` L120, `VMC\...Order\MissionOrderTroopControllerVM.cs` L444, `VMC\...OrderOfBattle\OrderOfBattleVM.cs` L698, `MB\TaleWorlds.MountAndBlade.Missions.Handlers\BattleDeploymentHandler.cs` L26 (subscribes to `PlayerTeam.OnOrderIssued`).

### 1.4 Order kinds [read]
- `MB\OrderType.cs` L3-48: None, Move, MoveToLineSegment, MoveToLineSegmentWithHorizontalLayout, Charge, ChargeWithTarget, StandYourGround, FollowMe, FollowEntity, Retreat, AdvanceTenPaces, FallBackTenPaces, Advance, FallBack, LookAtEnemy, LookAtDirection, ArrangementLine, ArrangementCloseOrder, ArrangementLoose, ArrangementCircular, ArrangementSchiltron, ArrangementVee, ArrangementColumn, ArrangementScatter, FormCustom, FormDeep, FormWide, FormWider, CohesionHigh/Medium/Low, HoldFire, FireAtWill, RideFree, Mount, Dismount, AIControlOn, AIControlOff, Transfer, Use, AttackEntity, PointDefence, Count. (Numeric values used in decompiled UI code: Move=1, MoveToLineSegment=2, …Horizontal=3, Charge=4, StandYourGround=6, FollowMe=7, Retreat=9, Advance=12, FallBack=13, LookAtEnemy=14, LookAtDirection=15, FormCustom=24, HoldFire=31, FireAtWill=32, Mount=34, Dismount=35, AIControlOn=36, AIControlOff=37.)
- `MB\MovementOrder.cs` L12-25 `MovementOrderEnum`: Invalid 0, AttackEntity 1, Charge 2, ChargeToTarget 3, Follow 4, FollowEntity 5, Move 7, Retreat 8, Stop 9, Advance 10, FallBack 11. (There is no AttachToEntity in 1.4.8.) Factories: L51-61 statics `MovementOrderCharge/Retreat/Stop/Advance/FallBack`, L397 `MovementOrderChargeToTarget(Formation)`, L402 `MovementOrderFollow(Agent)`, L407 `MovementOrderFollowEntity(GameEntity)`, L412 `MovementOrderMove(WorldPosition)`, L417 `MovementOrderAttackEntity(GameEntity, bool)`. `MovementStateEnum` L27-33: Charge, Hold, Retreat, StandGround.
- `MB\FacingOrder.cs` L18 `FacingOrderLookAtEnemy`, L32 `FacingOrderLookAtDirection(Vec2)`.
- `MB\ArrangementOrder.cs` L12-22 enum Circle, Column, Line, Loose, Scatter, ShieldWall, Skein, Square; statics L32-46.
- `MB\FiringOrder.cs` L13 `FiringOrderFireAtWill`, L15 `FiringOrderHoldYourFire`.
- `MB\FormOrder.cs` L20-24 `FormOrderDeep/Wide/Wider`, L52 `FormOrderCustom(float width)`.
- `MB\RidingOrder.cs` L14-18 `RidingOrderFree/Mount/Dismount`.
- Delegate to AI: `OrderType.AIControlOn/Off` → `Formation.SetControlledByAI(bool)` (OrderController.cs L340-351).

### 1.5 How the UI issues them [read]

1.4.8 has a new "visual order" layer. Everything the order menu does is a `VisualOrder.ExecuteOrder(OrderController, VisualOrderExecutionParameters)` (`VMC\TaleWorlds.MountAndBlade.ViewModelCollection.Order.Visual\VisualOrder.cs` L28), called from `OrderItemVM.OnExecuteAction` (`VMC\...Order\OrderItemVM.cs` L36-39). The controller passed is always `MissionOrderVM.OrderController => Mission.PlayerTeam.PlayerOrderController` (`VMC\...Order\MissionOrderVM.cs` L127).

Default order set (`MBV\TaleWorlds.MountAndBlade.View.VisualOrders\DefaultVisualOrderProvider.cs` L35-105; legacy layout L107+ same classes):
- Move → `MoveVisualOrder` → `SetOrderWithTwoPositions(MoveToLineSegment, p, p)` (`MBV\...MovementOrders\MoveVisualOrder.cs`)
- Follow → `FollowMeVisualOrder` → `SetOrderWithAgent(FollowMe, agent)` (L23)
- Charge → `ChargeVisualOrder` → `SetOrderWithFormation(Charge, target)` if a target formation is under the cursor, else `SetOrder(Charge)` (L26/L30)
- Advance → `AdvanceVisualOrder` → `SetOrderWithFormation(Advance, f)` / `SetOrder(Advance)` (L26/L30)
- Fallback/Stop/Retreat → `SetOrder(FallBack/StandYourGround/Retreat)`
- Arrangements → `ArrangementVisualOrder` → `SetOrder(arrangement.OrderType)` (L62)
- Facing → `ToggleFacingVisualOrder` → `SetOrderWithPosition(LookAtDirection, pos)` / `SetOrder(LookAtEnemy)` (L41/L45)
- Fire / Mount / Delegate-to-AI toggles → `GenericToggleVisualOrder` → `SetOrder(positive|negative)` (L105/L109); built as `("order_toggle_fire", FireAtWill, HoldFire)`, `("order_toggle_mount", Mount, Dismount)`, `("order_toggle_ai", AIControlOn, AIControlOff)` (single-player only).
- Transfer → `TransferTroopsVisualOrder` only opens the transfer UI; confirm → `MissionOrderTroopControllerVM` L498 `OrderController.SetOrderWithFormationAndNumber(OrderType.Transfer, ...)`.
- Providers are pluggable: `VisualOrderFactory.RegisterProvider` (`VMC\...Order.Visual\VisualOrderFactory.cs` L16); the last registered available provider wins (L40-49). Registered natively: `MBV\...\ViewSubModule.cs` L165 (default) and `SandBox.View\SandBoxViewSubModule.cs` L110 (hideout-only provider). A mod could register a provider whose orders call anything.

Input handling (`GUI\GauntletOrderUIHandler.cs`):
- Keys (ids from `MB\MissionOrderHotkeyCategory.cs`): 68 ViewOrders, 69-77 SelectOrder1..9/Return (L504-539 → `OrderItemVM.ExecuteAction` L558 or open order set L586-589), 78 EveryoneHear + 79-86 Group0..7Hear (L596-631 → `OnTroopFormationSelected` = selection only), 87 HoldOrder (L378-397).
- Action button with the menu open (L401-457): enemy formation under cursor → `GetChargeOrder().ExecuteAction` (L422-424, → `SetOrderWithFormation(Charge)`); orderable object under cursor → `OrderController.SetOrderWithOrderableObject` (L438); facing cursor → `SetOrderWithPosition(LookAtDirection)` (L448); width cursor → `SetOrderWithPosition(FormCustom)` (L451).
- Click/drag on ground: `MBV\TaleWorlds.MountAndBlade.View.MissionViews.Order\OrderTroopPlacer.cs` L551-561 `OrderController.SetOrderWithTwoPositions(MoveToLineSegment[WithHorizontalLayout], start, end)`; clicking a formation L637-638 `ClearSelectedFormations(); SelectFormation(...)`.

### 1.6 Paths that change formations WITHOUT `OnOrderIssued` [read unless marked]

Player-caused:
1. **Order-of-battle screen (deployment only), troop redistribution**: `VMC\...OrderOfBattle\OrderOfBattleVM.cs` L1423, L1527, L1769 `_orderController.RearrangeFormationsAccordingToFilters(...)` → `OrderController.cs` L926-929 → `Team.RearrangeFormationsAccordingToFilter` (`Team.cs` L475-571): moves units, sets Move/Stop directly, raises only `Team.OnFormationsChanged`. (Its other transfers, L664 and L1749, do fire.)
2. **Order-of-battle captain/hero placement**: `OrderOfBattleFormationItemVM.cs` L1255-1314, `OrderOfBattleVM.cs` L873-928 set `agent.Formation =` / `Formation.Captain =` directly. Not an order, no event.
3. **Deployment "Auto deploy" button**: `MissionOrderDeploymentControllerVM.ExecuteAutoDeploy` (L513-522) → `BattleDeploymentHandler.AutoDeployTeamUsingDeploymentPlan` (`MB\...Missions.Handlers\BattleDeploymentHandler.cs` L29-77): the default orders go through `SetOrder` (fire, L86-95), but the final per-formation `SetFormOrder/SetMovementOrder(Move)/SetFacingOrder/SetPositioning/SetMovementOrder(Stop)` (L47-58) are direct — final deployed spots have no event. Siege version: `SiegeDeploymentHandler.AutoDeployTeamUsingTeamAI` L167+.
4. **RTS Camera (installed, active)**: choosing a formation for the player's own body — mod menu (`RTS\RTSCamera.Config\RTSCameraOptionClassFactory.cs` L172-178, L217-224) or automatically at the end of deployment because `AssignPlayerFormation=Default` (`RTS\RTSCamera.Logic.SubLogic\SwitchFreeCameraLogic.cs` L253-329, L572-581) → `RTS\MissionSharedLibrary.Utilities\Utility.cs` L291-353 `SetPlayerFormationClass`: if the target formation is empty it calls `SetControlledByAI`, `SetMovementOrder(MovementOrderMove(...))` or `CopyOrdersFrom` (L355-382: SetMovementOrder/FormOrder/RidingOrder/FiringOrder/SetControlledByAI/FacingOrder/ArrangementOrder) directly, then moves the player agent. Only the player's own agent and an empty formation are affected.
5. **RTS Camera hideout fast-forward**: `RTS\RTSCamera.Utilities\Utility.cs` L178-197 `FastForwardInHideout` sets `SetMovementOrder(MovementOrderCharge)` + `SetFiringOrder(FireAtWill)` directly on all player formations. Hideouts only; config `FastForwardHideout=Never`, `FastForwardHideoutPrompted=false` (the first hideout fight will ask once).
6. **RTS Camera "switch team" (cheat menu)**: `RTS\RTSCamera.Logic.SubLogic\SwitchTeamLogic.cs` L41-93 `SwapTeam()` sets `Mission.PlayerTeam = Mission.PlayerEnemyTeam` (L78). Needs `NativeConfig.CheatMode` — and `engine_config.txt` has `cheat_mode = 1`; hotkey unbound and `SwitchTeamHotkeyEnabled=false`, but the L-menu button exists (`RTSCameraOptionClassFactory.cs` L371). Never used: the log has no "Switched to the enemy team." line in its whole history.

Game-caused (not the player's choice, listed so a listener is not surprised):
7. Player agent removed → `Team.DelegateCommandToAI()` (`MB\Mission.cs` L3024 + L3046-3048 → `Team.cs` L467-473): all formations of the player's team become AI-controlled, no order event.
8. Formation emptied outside deployment → `SetControlledByAI(true)` (`Formation.cs` L2217-2220).
9. Movement-order substitution each tick (`Formation.cs` L2308-2311 → `MovementOrder.cs` L786-831, L1107-1115): Charge with no enemies → Stop; Follow (agent dead), ChargeToTarget (target empty), AttackEntity/FollowEntity (machine destroyed) → Charge.
10. AI behaviours and tactics (section 4) and unit transfers by tactics (`Formation.TransferUnits` — no event).
11. `Team.Tick` retreat override (`Team.cs` L581-590) when `Mission.RetreatSide == Side`; `RetreatSide` has a private setter and nothing assigns it in 1.4.8 (dead) [read].

### 1.7 Verdict for question 1 [inferred from the reads above]
Every order the player gives **during the battle** (menu, F1-F9 keys, click/drag, click-on-enemy charge, facing, width, delegate toggle, transfer, siege objects) runs through `PlayerOrderController` and ends in `OnOrderIssued` with the formations and the target position/formation/agent/object. Subscribe to `Mission.PlayerTeam.PlayerOrderController.OnOrderIssued` (or `Team.OnOrderIssued` and filter `orderController == team.PlayerOrderController`, which also survives `SetCustomOrderController`). Copy `appliedFormations`. Treat the per-formation sub-events of MoveToLineSegment as the authoritative positions.

What escapes it: deployment-only set-up (order-of-battle redistribution and captains, Auto-deploy final positions) and the RTS Camera player-formation switch / hideout fast-forward. None of these is an in-battle command to troops; they can be read from formation state at battle start (`Mission.Mode` Deployment → Battle). **No blocker** for catching in-battle orders, provided the RTS Camera Command System stays disabled (see 2.5).

---------------------------------------------------------------------------------------------------

## 2. RTS Camera Universal

### 2.1 Loader and payload [read]
`Modules\RTSCameraUniversal\SubModule.xml` registers only `RTSCameraUniversal.Loader.dll` / `RTSCameraUniversal.UniversalLoaderSubModule` (module version v1.1.2).
`RTSL\RTSCameraUniversal\UniversalLoaderSubModule.cs`:
- L60-61 `int num = DetectGameMinor(); string text = (_variant = ((num == 2) ? "v12" : "v13"));` — 1.4.8 → minor 4 → **v13**. `DetectGameMinor` L565-597 reads `bin\Win64_Shipping_Client\Version.xml` (`v1.4.8`).
- L65 payload dir = `<module>\payloads\v13`; L82 `Directory.GetFiles(text2, "*.dll")` (top folder only, not recursive) → loads `0Harmony.dll`, `MissionLibrary.dll`, `RTSCamera.dll`, `RTSCameraAgentComponent.dll`. **`payloads\v13-disabled` is never read**, so `RTSCamera.CommandSystem.dll` and `BattleMiniMap*.dll` do not load.
- L113-141 instantiates every `MBSubModuleBase` found and forwards the engine callbacks to them (L250-272).

Log confirms: `D:\Mount and Blade II Bannerlord\Configs\RTSCamera\RTSCameraUniversal.log` (Documents → D: junction). Every session since 2026-09-11 13:13 logs exactly one payload submodule, `RTSCamera.RTSCameraSubModule` (462 times). `RTSCamera.CommandSystem.CommandSystemSubModule` and `BattleMiniMap.BattleMiniMapSubModule` appear only in the two 2026-09-11 sessions at 12:35 and 12:55 (log lines 63-64, 89-90), before the folder was renamed (`v13-disabled` timestamp Sep 11 13:13). `RTSCameraSubModule.IsCommandSystemInstalled` (`RTS\RTSCamera\RTSCameraSubModule.cs` L73) looks for a module named `RTSCamera.CommandSystem`, which does not exist → false.

Note on the log path you gave: `C:\ProgramData\Mount and Blade II Bannerlord\crashes\2026-12-21_13.20.43\` does not exist on this machine (`C:\ProgramData\Mount and Blade II Bannerlord\` holds only `Shaders` and `logs`). I used the live log above. Its 2026-12-21 sessions: 10:02:38 (the one that would match a 13:20 crash; only the standard start-up lines, no in-battle lines), 14:04:11 (free camera on/off 4 times between 14:37 and 14:47, "Controlling: Aragorn"), 17:00:12. Each session also logs `Patch_MissionFormationTargetSelectionHandler did NOT apply on this game version` (harmless: hover distance for picking enemy formations).

### 2.2 Does it issue orders, and how [read]
- Normal order flow is untouched: its order-UI patches (`RTS\RTSCamera.Patch.Fix\Patch_MissionOrderVM.cs`, `Patch_OrderItemBaseVM.cs`, `Patch_MissionGauntletSingleplayerOrderUIHandler.cs`, `RTS\RTSCamera.CommandSystem.Patch\Patch_OrderTroopPlacer.cs`) only keep the menu open in free camera, change mouse/drag input and hide the order message. When it re-executes a selected order it uses `OrderItemBaseVM.ExecuteAction` (Patch_MissionOrderVM.cs `Prefix_TryCloseToggleOrder`) → native visual order → OrderController.
- Orders it gives itself: hideout only — `Patch_HideoutMissionController.Postfix_OnAgentRemoved` → `PlayerOrderController.SetOrder(Charge)` if the selected formation is retreating when the player dies (fires the event); `FastForwardInHideout` (direct, 1.6 item 5). Naval-only `NavalToggleShipOrderOrder` (Naval DLC off).
- Direct formation writes: only `SetPlayerFormationClass`/`CopyOrdersFrom` (1.6 item 4), `SwitchTeamLogic.SwapTeam` (re-sets `PlayerOwner` and `SetControlledByAI` with the same values, L84-92), naval `Patch_MissionShip` L111.
- Listener: `RTS\RTSCamera.Logic.SubLogic\CampaignSkillLogic.cs` L109 subscribes `PlayerOrderController.OnOrderIssued` (Tactics XP while in free camera, L112-118). Harmless.

### 2.3 Who controls what [read]
- Free camera (F10, `RTSCameraGameKeyConfig.xml`): `SwitchFreeCameraLogic.SwitchToFreeCamera` L801-839 → `UpdateMainAgentControllerInFreeCamera` → `RTS\RTSCamera.Utilities\Utility.cs` L89-121: with `PlayerControllerInFreeCamera=1` (AgentControllerType.AI, `TaleWorlds.Core\AgentControllerType.cs`: None, AI, Player) the player's own body is handed to the AI (`MissionSharedLibrary Utility.AIControlMainAgent`, L557+: `MainAgent.Controller = AI`). Formations are not touched. Order menu may open on switch (`OrderOnSwitchingCamera=true`, L533-546).
- `DefaultToFreeCamera=DeploymentStage` → free camera during deployment (L340-343), back to the player at battle start (L398-408).
- Control another trooper: hotkey E (`ControlTroop`) and, with `TimingOfControlAllyAfterDeath=Always`, automatically after the player dies (`SwitchFreeCameraLogic.cs` L702-749 → `ControlTroopLogic.SetToMainAgent` L59-...: `Mission.MainAgent = agent` or `PlayerControlAgent(agent)`). Then `CommanderLogic.OnMainAgentChanged` (`RTS\RTSCamera.Logic.SubLogic\CommanderLogic.cs`) → `Utility.SetPlayerAsCommander` (MissionSharedLibrary Utility.cs L251-266): `PlayerTeam.PlayerOrderController.Owner = MainAgent` and writes `Formation._playerOwner` by reflection (no SetControlledByAI). So after death the player keeps commanding through the same `PlayerOrderController` (the native death hand-off `DelegateCommandToAI` still runs first; the next order takes formations back via BeforeSetOrder). `Patch_Mission.Prefix_CanTakeControlOfAgent` (L66) forces the native "take control" to false.
- "Command the battle" mode (`RTS\RTSCamera.CampaignGame.Behavior\CommandBattleBehavior.cs` L56, L135, L205 `CommandMode = true` from an extra encounter/siege menu option): player body is AI-driven, commands from free camera; still the same PlayerOrderController.
- Switch team: section 1.6 item 6.

### 2.4 Time speed [read]
- Slow motion: Harmony prefix on `Mission.UpdateSceneTimeSpeed` (`RTS\RTSCamera.Patch\Patch_Mission.cs` L42-51): `__instance.Scene.TimeSpeed = SlowMotionFactor` while `SlowMotionMode`. Config `SlowMotionMode=false`, `SlowMotionOnRtsView=false`, factor 0.2.
- Pause: `MissionSpeedLogic.TogglePause` L105-110 `MissionState.Current.Paused = !...`; fast forward: L90-101 `SetFastForwardingFromUI`.
- Hotkeys `Pause`, `SlowMotion`, `Fastforward` are unbound in `RTSCameraGameKeyConfig.xml`; only reachable from the L menu. The log (which records every on-screen message, `MissionSharedLibrary Utility.cs` L146-176) has no "Mission paused.", "Slow Motion Mode Enabled." or "Fast Forward Mode Enabled." line in its whole history.

Config snapshot (`D:\Mount and Blade II Bannerlord\Configs\RTSCamera\RTSCameraConfig.xml`, Sep 11): DefaultToFreeCamera=DeploymentStage, PlayerControllerInFreeCamera=1 (AI), PlayerFormation=NumberOfRegularFormations, AssignPlayerFormation=Default, SlowMotionMode=false, TimingOfControlAllyAfterDeath=Always, ControlTroopsInPlayerPartyOnly=true, SwitchTeamHotkeyEnabled=false, DisableDeathHotkeyEnabled=false, OrderOnSwitchingCamera=true, KeepOrderUIOpenInFreeCamera=true. `CommandSystemConfig.xml` exists but is unused while the Command System is not loaded.

### 2.5 Warning: the disabled Command System would break "catch every order" [read, partly inferred]
`RTSCS` (decompiled `payloads\v13-disabled\RTSCamera.CommandSystem.dll`): replaces the visual orders with its own (`RTSCamera.CommandSystem.Orders.VisualOrders\RTSCommand*VisualOrder.cs`), keeps an order queue (Shift-click; `RTSCamera.CommandSystem.Logic\CommandQueueLogic.cs`) and patches `OrderController` (`Patch_OrderController.cs`: transpilers on `MoveToLineSegment`, `SetOrderWithPosition`, prefixes on the Simulate*/GetActive* methods). E.g. `RTSCommandChargeVisualOrder.ExecuteOrder` L38-63: immediate orders still call `orderController.SetOrderWithFormation/SetOrder`, but queued ones go to `CommandQueueLogic.AddOrderToQueue` and are applied later; 16 files (counting its own copy of the shared library) contain direct `SetMovementOrder/SetFacingOrder/SetArrangementOrder/SetControlledByAI` calls. If it is ever re-enabled, queued orders need their own hook. Keep it disabled.

---------------------------------------------------------------------------------------------------

## 3. PlayerSelectionSwitch [read]
`C:\BannerlordArchive\src-PlayerSelectionSwitch148`: campaign-only. `SubModule.cs` adds one `CampaignBehaviorBase` (`PSSBehavior`) and a UIExtender patch for the clan screen; no mission behaviours, no mission Harmony patches. `PSSBehavior.cs` listens to `CampaignEvents.BattleStarted` (map prompt "Switch to X?" before a battle), `MapEventEnded`, `TickEvent`, `HourlyTickPartyEvent`; `OnTick` returns at once `if (Mission.Current != null)` (L192) and the console command refuses "Leave the battle first." (L214). `SwitchContinuity.cs` patches Party AI Controls (campaign hourly). Inside a battle it does nothing; its only effect is that the "player" entering the battle may be a borrowed clan member/vassal, so the player's team is that hero's side.

Other installed mods with source here: `src-TFAOMFixes148` has no order/AI-control calls; only `src-TFAOMLastStand\LastStand.cs` touches formation orders (Last Stand mode). Bodyguards, ChooseYourTroopsTFAOM, FastMode, TFAOMHost, ProceduralScenes were not checked.

---------------------------------------------------------------------------------------------------

## 4. Levers for an outside commander

### 4.1 Giving orders to any team's formation

A) Through the enemy team's `MasterOrderController` (mirrors what the UI does; native precedent `SandBox\...Hideout\HideoutAmbushMissionController.cs` L677 and `SandBox\...Towns\AlleyFightMissionHandler.cs` L103 `Mission.PlayerEnemyTeam.MasterOrderController.SetOrder(Charge)`) [read]:
```csharp
OrderController oc = enemyTeam.MasterOrderController;      // Owner == null: any living formation selectable
oc.ClearSelectedFormations();
oc.SelectFormation(f);                                     // public overload, OrderController.cs L127
oc.SetOrder(OrderType.AIControlOff);                       // take it from the AI (see 4.2) — needed, see note
oc.SetOrderWithTwoPositions(OrderType.MoveToLineSegment, left, right);   // move + face + width in one go
oc.SetOrderWithPosition(OrderType.Move, wp);               // plain move
oc.SetOrderWithFormation(OrderType.Charge, targetFormation);
oc.SetOrderWithPosition(OrderType.LookAtDirection, wpToLookAt);
oc.SetOrder(OrderType.ArrangementCloseOrder);              // ShieldWall; Line/Loose/Circular/Schiltron/Vee/Column/Scatter
oc.SetOrder(OrderType.HoldFire);  oc.SetOrder(OrderType.FireAtWill);
oc.SetOrder(OrderType.StandYourGround / Retreat / Advance / FallBack / Charge / Mount / Dismount / LookAtEnemy);
oc.ClearSelectedFormations();
```
Notes [read]: with Owner == null there is no voice/gesture (AfterSetOrder L722) and `BeforeSetOrder` does NOT turn AI control off for enemy formations (it only does so when `PlayerOwner != null`, L740) — so call `AIControlOff` (or 4.2) yourself. The event goes to the enemy team's `Team.OnOrderIssued`, not the player's. Avoid `FormCustom` via `SetOrderWithPosition` (uses `Agent.Main.Position`, L1647); use `f.SetFormOrder(FormOrder.FormOrderCustom(width))`. The player's `PlayerOrderController` cannot select enemy formations (their `PlayerOwner` is null and its Owner is the player).

B) Directly on the formation (`MB\Formation.cs`) [read]:
```csharp
f.SetControlledByAI(false);                                     // L804
f.SetMovementOrder(MovementOrder.MovementOrderMove(worldPos));  // L701; also MovementOrderCharge/Stop/Retreat/Advance/FallBack, MovementOrderChargeToTarget(t), MovementOrderFollow(agent)
f.SetTargetFormation(target);                                   // L835 — AFTER SetMovementOrder, which clears it (L730)
f.SetFacingOrder(FacingOrder.FacingOrderLookAtDirection(dir));  // L733 (or FacingOrderLookAtEnemy)
f.SetArrangementOrder(ArrangementOrder.ArrangementOrderShieldWall); // L738
f.SetFiringOrder(FiringOrder.FiringOrderHoldYourFire);          // L792
f.SetFormOrder(FormOrder.FormOrderCustom(width));               // L768 (Deep/Wide/Wider)
f.SetRidingOrder(RidingOrder.RidingOrderDismount);              // L779
```
Direct writes skip `AfterSetOrder` (agents' slot refresh `ForceUpdateCachedAndFormationValues`, `SetHasPendingUnitPositions(false)`, `SetRandomDecideTimeOfAgentsWithIndices`) and `TryCancelStopOrder` [read]; troops will still pick the order up on their own update cycle, possibly a little later [inferred]. Path A is the safer default.

`WorldPosition` from a point: `new WorldPosition(Mission.Current.Scene, UIntPtr.Zero, vec3, false)` as the UI does (`GauntletOrderUIHandler.cs` L448).

### 4.2 Taking control from the AI and giving it back [read]

- Per formation: `Formation.SetControlledByAI(false)` (L804-833: sets `IsAIControlled`, calls `ActiveBehavior.OnLostAIControl()`); or `OrderType.AIControlOff` via an OrderController.
- Give back: `SetControlledByAI(true)` — immediately force-ticks the formation AI and applies `AI.ActiveBehavior.CurrentOrder` (L811-825). Then `team.ResetTactic()` (`Team.cs` L439-445 → `TeamAIComponent.ResetTactic` L184-194: resets timers, `MakeDecision`, `TickOccasionally`) to re-plan at once.
- Whole team: loop formations (as `Team.DelegateCommandToAI` L467-473 does for "on"). `Team.SetPlayerRole(isGeneral, isSergeant)` (L707-715) re-sets every formation to `this != Mission.PlayerTeam || !IsPlayerGeneral` → always AI for a non-player team; not a lever for the enemy.
- Do NOT `ClearTacticOptions()`: `TeamAIComponent.MakeDecision` (L254-336) then runs `MaxBy` on an empty list during battle → `InvalidOperationException("Sequence contains no elements")` (`TaleWorlds.Core\Extensions.cs` L57-61). There is no public "remove TeamAI".
- Do NOT use `Mission.AllowAiTicking=false`: it is global and also stops individual soldiers' AI (`Agent.cs` L4736/4783, `HumanAIComponent.cs` L204/249, `CommonAIComponent.cs` L80).
- `Team.IsPlayerGeneral`/`IsPlayerSergeant`: every team is created with `IsPlayerGeneral = true, IsPlayerSergeant = false` (`Team.cs` L201-202, `Mission.cs` L751-757 default args; `MissionCombatantsLogic.cs` L238/245/250 pass no role) and only the player team's role is changed (`AssignPlayerRoleInTeamMissionController.cs` L43). For the enemy this means: AI ticking is gated purely by `IsAIControlled` (no sergeant mode), and `IsAIOwned` (L330-349) is false once the formation is not AI-controlled, so field tactics will not split it.

### 4.3 What overwrites orders, how often, gated by which flags [read]

Tick chain: `Team.Tick(dt)` (`Team.cs` L573-611) → `TeamAI.Tick(dt)` when `Mission.AllowAiTicking && HasBots` → then each non-empty `Formation.Tick(dt)`.

1. **Formation AI — every 0.5 s** (the one that overwrites):
   - `Formation.Tick` L2299: `if (Team.HasTeamAi && (IsAIControlled || Team.IsPlayerSergeant)) AI.Tick();`
   - `FormationAI.Tick` (`MB\FormationAI.cs` L232-238): `if (Mission.Current.AllowAiTicking && (Mission.Current.ForceTickOccasionally || _tickTimer.Check(...))) TickOccasionally(...)`; timer L116 `new Timer(CurrentTime + 0.5f * (0.1f*FormationIndex + 0.05f*TeamIndex), 0.5f)` → period 0.5 s, staggered.
   - `FormationAI.TickOccasionally` L240-292: `FindBestBehavior()` (weights) then L245-255 `if (!_formation.IsAIControlled) {…sergeant reminder…} else ActiveBehavior.TickOccasionally();`; fallback path L286-289 `if (_formation.IsAIControlled) _formation.SetMovementOrder(behaviorComponent.CurrentOrder);`.
   - Behaviours write orders straight onto the formation, e.g. `MB\BehaviorDefend.cs` L50-54 `Formation.SetMovementOrder(CurrentOrder); Formation.SetFacingOrder(CurrentFacingOrder);` + arrangement/form (L59-83); `MB\BehaviorCharge.cs` L22-34 `SetMovementOrder(CurrentOrder)`, on activation L37-42 `SetFiringOrder(FireAtWill)`, `SetArrangementOrder(Line)` (`BehaviorComponent.OnBehaviorActivated` L117-120 runs these only `if (Formation.IsAIControlled)`). 48 Behavior*.cs files follow this pattern.
   - → An order given to a formation that is still AI-controlled survives at most ~0.5 s. With `IsAIControlled == false` none of this runs.
2. **Team AI** (`MB\TeamAIComponent.cs` L196-213): `MakeDecision()` every 5 s (L203-207), `TickOccasionally()` every `_occasionalTickTime` = applyTimerTime = **1 s** (TeamAIGeneral default `(…, 10f, 1f)`, `TeamAIGeneral.cs` L12; sieges `5f, 1f`), gated by `AllowAiTicking && HasBots` (L340). `TacticComponent.TickOccasionally` and subclasses set behaviour weights (`formation.AI.SetBehaviorWeight<…>`) — dormant while the formation is not AI-controlled — and move units between formations: `ManageFormationCounts`/`SplitFormationClassIntoGivenNumber` only for `IsAIOwned` formations (`TacticComponent.cs` L220-259), `ConsolidateFormations` skips `!IsAIControlled` (L191-201); field tactics pick their formations with `f.IsAIControlled` as priority (L478-505). Siege tactics rebalance lanes partly unfiltered (`TacticBreachWalls.cs` L111, L395, L459; `TacticDefendCastle.cs` L202, L245, L305, L597, L609, L824) [read; whether each list is pre-filtered by IsAIControlled was checked only for L638/L647/L1048/L301/L590].
3. **Things that flip AI control back on by themselves**:
   - **Start** of deployment (corrected Dec 24, 2026; it said the end): `MB\DeploymentMissionController.cs` L141-160 `SetupAIOfEnemyTeam`, called from `SetupTeams` (L162-168) on the first mission tick: every non-empty enemy formation `SetControlledByAI(true)`, `team.ResetTactic()`, one tick with teleporting to place them, then `AllowAiTicking = false`. `FinishDeployment` (L41-81) only turns `AllowAiTicking` back on (L75) and leaves the AI flags as they are. → take control once the fight has begun; the Bodyguards mod still moves the guard's men just after that.
   - Formation emptied outside deployment: `Formation.cs` L2217-2220.
   - Units moved into an empty formation copy the source's flag: `Formation.cs` L2008-2011/L2506-2509 → `CopyOrdersFrom` L2544-2560 `SetControlledByAI(target.IsAIControlled || !target.Team.IsPlayerGeneral)` (enemy IsPlayerGeneral = true → copies).
   - General's formation (index 8) and bodyguard (9) are created AI-controlled with `BehaviorGeneral`/`BehaviorProtectGeneral` (`GeneralsAndCaptainsAssignmentLogic.cs` L204-247); TeamAI re-weights the bodyguard if the general's formation empties (`TeamAIComponent.cs` L198-202).
   - Sally-out set-up (`SallyOutMissionController.cs` L235/L244), siege deployment (`SiegeDeploymentMissionController.cs` L120), `Team.AddTeamAI` (L447-465), `Team.SetPlayerRole`, `Team.DelegateCommandToAI` (player's team on player death).
4. **Still active even with AI control off**: movement-order substitution each frame (`Formation.cs` L2308-2311, see 1.6 item 9), `ArrangementOrder.TickOccasionally` and `_movementOrder.Tick` (Formation.cs L2319, L2325; normal order execution), soldiers' own combat AI, morale/rout (CommonAIComponent), detachments/siege-engine use (`Team.cs` L600-603 `DetachmentManager.TickDetachments`).

Flags summary: `Formation.IsAIControlled` (main gate for behaviours), `Team.HasTeamAi`, `Team.IsPlayerSergeant` (would force AI ticking; false for the enemy), `Mission.AllowAiTicking` (global), `Mission.ForceTickOccasionally` (makes AI tick every frame; set temporarily inside `SetControlledByAI(true)` and by deployment), `Formation.IsAIOwned` (splitting), `Formation.PlayerOwner` (selectability by a player-owned controller; auto AI-off in BeforeSetOrder), `Team.IsPlayerGeneral` (default control flags, IsAIOwned, CopyOrdersFrom).

### 4.4 Useful observers for the commander [read]
- `Formation.OnBeforeMovementOrderApplied` / `OnAfterArrangementOrderApplied` to notice any change (AI or substitution) on the enemy's formations.
- `Team.OnFormationAIActiveBehaviorChanged` to see what the native AI would be doing.
- `OrderController.GetActiveMovementOrderOf/FacingOrderOf/ArrangementOrderOf/FormOrderOf/FiringOrderOf/RidingOrderOf/AIControlOrderOf` (OrderController.cs L1115-1181) to read any formation's current orders as OrderType.
- `Formation.GetReadonlyMovementOrderReference()`, `Formation.OrderPosition`, `Formation.TargetFormation`, `Formation.FacingOrder`, `ArrangementOrder`, `FormOrder`, `FiringOrder`, `RidingOrder` (L396-404).
