# Contract: the order news my lieutenant gets (order-news)

For the lieutenant.news* entries. Names and shapes only. What must happen is in the entries and their notes. The wording of every line is free; the facts an entry names must be in it.

## `OrderNews` (static, internal; it needs no game)

- `OrderNews.Line { double Hours, string Kind, string Text, string Party, string Place }`: one piece of news as the game hears it. `Kind` is `"tool"` (an order speaks while it runs), `"order_ended"` or `"order_arrived"`. `Text` begins with or holds the names of lords and places. `Party` is the lord's party id, `Place` the id of the castle or town it is about; both may be null.
- `OrderNews.Grave(Line)`, a `bool` (lieutenant.news-grave).
- `OrderNews.Together(IEnumerable<Line>)`, a list of `OrderNews.Group { bool Grave, double Hours, int Count, List<string> Lords, string Text }`, the grave ones first, in the order of lieutenant.news-grave, and of the same kind the newest first. `Count` is how many pieces of news it stands for. `Text` is the line as it is told, with the names and the count of the others in it.
- `OrderNews.ForLieutenant(IEnumerable<Line>)`, a `List<string>`: the lines of a message, the last one the count of what isn't shown, if anything isn't.
- `OrderNews.ForMe(IEnumerable<Line>)`, a `List<string>`: what I am shown of news that comes at one time (on fast-forward that can be the news of many hours). Empty when nothing is grave.
- `OrderNews.Watched(IEnumerable<KeyValuePair<string, Line>>)`, a `List<string>`: the news of followed lords, the key being the name of the watch, which stands in its line.
- The settings: `OrderNews.MostNames`, `OrderNews.MostLines`, `OrderNews.MyLines`, `int`.

## On the way

- `Lieutenant.Heard(List<Trigger>)` takes the news of an hour. All of it goes into the save's conversation (`chat.jsonl`, `k` = `"heard"`), and into `conversation.txt` word for word.
- `Lieutenant.NewsSince()`, a `List<OrderNews.Line>`: what came since the last message it answered.
- The message's file `chat.json` has `order_news`, the lines of `ForLieutenant`, null when there is none. The `history` in it holds no order news any more, so that the news doesn't push my words out of it.
- The war room (`LieutenantRoom*.cs`) writes them into the message under a heading of its own, `ORDER NEWS SINCE YOUR LAST ANSWER`, in every kind of message: my words, a wake, the first of a new conversation. The part `WHAT BECAME OF ORDERS` keeps what the game's receipts say of each order given or refused and has no order news in it (`tool: ` and `order ended: ` lines of `receipts.log`). When there are more receipts than it shows, it says how many.
- Shown to me: `LieutenantWindow.Add` and `InformationManager.DisplayMessageInternal`.

## For the checks

- Two real bundles, as my game had them in one go: `tests/SmokeTest/Fixtures/order-news-spring14.json` (22 pieces: my lords gather before Nanduhirion, the storm is held, many lines of small matter around it) and `tests/SmokeTest/Fixtures/order-news-summer6.json` (58 pieces: a relief of 42 lords comes for that camp). Each is a list of `{hours, kind, text, party, place}`, in the order they came.
- The reading of a message is checked in the war room's self-test (`LieutenantRoom.Message`, and the later messages of a conversation), with a `chat.json` that has `order_news`.
