# Contract: grain from my own inventory (my-grain)

For the lieutenant.grain-* entries: my own way of sending grain by hand, and my lieutenant's order. Names and shapes only. What must happen is in the entries and their notes. The wording of every line is free; the facts an entry names must be in it. What sending does, how long it takes and who can be sent any is the shared part's: [grain-gifts](grain-gifts.md).

All of it runs on the game's thread.

## By my own hand: `GrainHand` (static, internal)

- `GrainHand.Open()`: what the button does. It puts the first question, or says why there is none to put (lieutenant.grain-no-list) in a box with one button.
- The three questions are the game's own boxes, asked through the game's own events, so a check hears and answers them there:
  1. to whom: `MBInformationManager.OnShowMultiSelectionInquiry`, a `MultiSelectionInquiryData` with one `InquiryElement` a lord. Its `Identifier` is the lord's id (`Hero.StringId`), `Title` his line, `IsEnabled` whether he can be chosen, `Hint` the reason when he can't. Exactly one is chosen.
  2. how much: `InformationManager.OnShowTextInquiry`, a `TextInquiryData`. Its `TextCondition` gives back `(bool, string)`: whether what is typed goes on, and else what is wrong with it.
  3. sure: `InformationManager.OnShowInquiry`, an `InquiryData`. Its `AffirmativeAction` sends.
  - Every one of them has a button to stop, and stops the clock (`pauseGameActiveState` is true).
- What they say, without the boxes: `GrainHand.Bar()`, a `string`, why I can't send any at all (null: I can); `GrainHand.Lords()`, a list of `GrainRow { Hero Lord, string Line, string Bar }` in the order shown; `GrainHand.Before(Hero lord)`, the text over the box I type in; `GrainHand.Read(string typed, out int amount)`, null or what is wrong with it; `GrainHand.Question(Hero lord, int amount)`, the text of the last question; `GrainHand.Yes(Hero lord, int amount)`, which sends it with `by` = `"hand"` and gives back null, or the reason why nothing was sent, which I read in a box with one button.
- The button: `LieutenantVM.GrainText` and `LieutenantVM.ExecuteGrain()`. With the window open, it closes in the next frame (`LieutenantWindow.Frame()`) and the first question comes in that same frame, if the map is up. A check has no map screen: it says so by `LieutenantWindow.MapUp`, a `Func<bool>` (null in the game, whose own screens tell). If the window closes because the map isn't up, the question is dropped and doesn't come later. With no window open, as in a check that makes a `LieutenantVM` of its own, the first question, or the reason why there is none, comes within the call itself.
- The action of a box may be called more than once by whoever holds it. The yes of one last question sends once at most.

## My lieutenant's order

- `{"do": "grain", "lord": "ruler", "target": "<lord id>", "amount": 40, "keep_days": 3}` among an answer's `orders` or in its `propose`. My own id does as well as `"ruler"`. `keep_days` left out is grain.keep-days. An `amount` of 0 takes back what still waits. `then` in it is not given.
- `GrainOrder.ForRuler` is filled from the start of the game on. An order that didn't come out of the lieutenant's own answer (`Orders.FromAgent` called by itself, another realm's agent, the console, a next order) is refused there.
- **How a check gives an order:** as in [ruler-gold](ruler-gold.md): `Lieutenant.Sent(n)`, or `Lieutenant.Sent(n, true)` for words out of a file; the answer as a file `chat-n.json`, read by `Lieutenant.ReadAnswer(path, realmId, out _)`; then `Background.DrainToUi`, and `Background.DrainToMain` only while the clock is to run. `Lieutenant.ProposalWords()` holds what waits for my yes, and `receipts.log` one line for each order, `APPLIED.` or `REFUSED.` with the reason.
- What is on its way after it: `GrainGifts.OnTheWay`, with `By` = `"lieutenant"` and `Mine` true. What the game's log says: `InformationManager.DisplayMessageInternal`.
- **What each message tells it:** `LieutenantGrain.Words()`, the section on my grain, a `string` (null only when I lead no party and nothing of mine is on its way or waits to come back). `LieutenantGrain.WaitingWords()`, the orders that still wait (null: none). The game puts them into the message's file `chat.json` as `grain` and `grain_waiting`, and the war room writes them into the message, whether they changed or not.
- A load ends what waited: `LieutenantGrain.Reset()`, called with the gold's.
