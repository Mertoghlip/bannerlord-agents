# Notes for the battle units' contracts

Drafts, Dec 24 and 25, 2026. What must happen stands in the entries. These lines say which of the game's calls and marks the builder and the tester have to agree on. They come from reading the code (1.4.8, TAOM 2.0.26 and my mods), not from a trial.

## battle-hands

- **The turn.** Orders are given and men are moved only in `OnMissionTick`. Not in a screen's tick or `OnApplicationTick`, where the game's battle AI may be at work beside us.
- **The fight has begun** in the first `OnMissionTick` in which `Mission.IsDeploymentFinished` is true and `Mission.Mode` is no longer `Deployment`. The game does all of the change in one call (`DeploymentMissionController.FinishDeployment`): it turns stops into marches, then Bodyguards moves the guard's men. So nothing of that comes after us. Not in our own `OnDeploymentFinished`: Bodyguards works later than that.
- **The battle is decided** once `Mission.MissionEnded` or `Mission.IsMissionEnding` is true. It is looked at first in every turn. `OnMissionResultReady` reaches only behaviours of the Logic type.
- **The switch** is `Formation.SetControlledByAI(false)`. All eight ordinary formations are looked at in every turn, the empty ones too: men and `IsAIControlled`.
- **Another's order** is found by comparing the formation's movement order with the one given last: its kind, its place and its target. An order the game has swapped is told apart by its last one no longer being able to go on.
- **The order controls** are the enemy army's own `MasterOrderController`, or the formation's own setters. Never `new OrderController(...)`, and never `Team.GetOrderControllerOf` for a man who has none.

## battle-forming

- **Moving men.** Code names each man itself (`Agent.Formation`), between `OnMassUnitTransferStart` and `OnMassUnitTransferEnd` of both formations. It uses none of the game's transfer calls. So no AI switch is copied from one formation to the other, and none may be relied on: the AI of the receiving formation is switched off and its order given in the same turn.
- **Men who come in by themselves** are taken over whichever way the switch stands, so `battle-orders.filled-again` holds as it is.
- **Spears and javelins** go by the weapon's sort (`ItemObject.ItemType`: Polearm, Thrown), what is left by the number in the man's weapon slot. Not by the game's own tests of a man (`Agent.HasSpearCached`, `Agent.HasThrownCached`). The recorder's count uses the same.

## battle-loading

- **The wait** is a battle view of ours whose `IsReady()` says no. The game asks only views it knows: mark the class `[DefaultView]`, or call `MissionScreen.RegisterView` after adding it. A view merely added in the module's start-up hook is never asked.
- **An error in `IsReady()` isn't caught** and comes again every frame. So it is wrapped, and says yes after an error. The time limit is checked inside it, by the clock on the wall.
- **The men are there** once `DeploymentMissionController.TeamSetupOver` is true. The spawning itself is never held back: in a siege the game would then take a side for beaten.
- **Setting down:** AI off, width, a fixed facing, `SetMovementOrder(Move)`, `SetPositioning`, and `ForceUpdateCachedAndFormationValues` for each man. Only a "go" sets men down. The whole rectangle has to fit the zone (`Mission.DeploymentPlan`), not only its front.
- **Where I place nobody:** `MissionState.Current.Paused`, set after the men are there. The game switches it off again while loading, so not earlier.
- **The text** goes where TAOM writes its own progress (`LoadingWindowViewModel.DescriptionText`). The key is read in `OnApplicationTick`, and isn't Escape.
- **Released** in every way a battle can end or be left.

## battle-siege

- **The ready ways** need the formation's AI on, the game's siege plan out of the way (a quiet tactic of ours as the only one), weights set to one way, and `FormationAI.Side` or the archers' place set.
- **The side is checked first:** one without gate, breach and machine makes `BehaviorAssaultWalls` fail. Changing the side works out all ways anew.
- **The word for the ladders** (`TeamAISiegeComponent.SetAreLaddersReady`) comes only from the game's plan. With that set aside, code gives it every second.
- **One crew alone:** `SetForcedUse(false)` first, then `StartUsingMachine(machine, true)`, and only if `IsUsedByFormation` is false. Ladders can't be kept from calling.
- **Lanes are built anew when the fight begins** in a defence, so none is kept from the placing.
- **Places on a wall** come from the marked place's own point, with its height.

## battle-picture

- **The files** are found by `Mission.SceneName` in the modules' `SceneObj` folders, and read on the helper thread, 0.2 to 0.6 s. Nothing in the engine is called for it.
- **Checked** against `Scene.GetTerrainHeight` before use.
- **Two levels:** in a siege, walking ground whose group number ends in 1 is inside the castle; more than 4 m above the earth it is the wall. That holds only in sieges.
- **Objects:** only `ActiveMissionObjects`; wall sections only with a `DefenseSide`; no machine whose `IsDeactivated` is true.
- **Never** a `TacticalPosition`'s region as a wood: "Forest" is only its default.

## For the first trial

- After the start, each formation still has the order it was given, with Bodyguards on.
- After a javelin man's last throw: does his weapon slot say nought, or is it empty? Both must count as none left.
- Right at the end, all ordinary formations retreat: how many seconds until the battle is over, and do the general's guards hold it off?
- Do new men stop arriving while all retreat, and come again after another order?
- If the enemy brings elephants: where do the riders go, and who gets their towers' men?
- The loading held for 40 seconds: does the picture stay, does the text show, does the key work, and are placing screen, camera and mouse as always afterwards?
- An enemy formation set down 40 m away: do the men stand in ranks, horses too, and do they still stand there 10 seconds after I press ready?
- In a battle where I place nobody: does anything move or shoot while time stands still, and can men be set down then?
- In a siege: does "storm by a side" climb as the game's own storm does, with its plan set aside? Does a formation in the yard stay there? Does the ram get only the crew that was named?
- Can the map's files be read while the battle has them open, on a made field, one of the game's fields and a TAOM castle?
