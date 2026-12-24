# Notes for the battle units' contracts

Drafts, Dec 24, 2026. What must happen stands in the entries. These lines say which of the game's calls and marks the builder and the tester have to agree on. They come from reading the code (1.4.8, TAOM 2.0.26 and my mods), not from a trial.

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

## For the first trial

- After the start, each formation still has the order it was given, with Bodyguards on.
- After a javelin man's last throw: does his weapon slot say nought, or is it empty? Both must count as none left.
- Right at the end, all ordinary formations retreat: how many seconds until the battle is over, and do the general's guards hold it off?
- Do new men stop arriving while all retreat, and come again after another order?
- If the enemy brings elephants: where do the riders go, and who gets their towers' men?
