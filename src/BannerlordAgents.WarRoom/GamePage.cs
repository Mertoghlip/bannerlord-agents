using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    /// <summary>
    /// War room 0.26.0 (module 0.30.0, Dec 14): one page asked of the game when the agent looks it up. The game's question book and the lieutenant's look-up files hold an
    /// enemy's page as its first line only, since making every enemy's whole page every hour (a way for each lord of the realm to each enemy it remembered) was most of
    /// the game's helper's work, for pages the agents read about a dozen times a session. The request goes into the orders folder (page-request-ID.json, {"page": its
    /// tag}), which the game watches; its answer comes back in book\pages\page-request-ID.txt: "ok" or "none: why" on the first line, then the page, made from the game's
    /// newest hour.
    /// </summary>
    internal static class GamePage
    {
        internal const string Request = "page-request";

        /// <summary>How long a look-up waits for the game's page (it takes the game milliseconds; the wait covers a helper busy with a longer step).</summary>
        internal static TimeSpan Wait = TimeSpan.FromSeconds(6);

        public static long Asked, Answered, Missed;

        /// <summary>
        /// The page the game made of this key, or null with the reason (problem) when it made none, or did not answer within Wait (the request is then taken back if the
        /// game has not picked it up yet).
        /// </summary>
        public static string Ask(string channelDir, string key, out string problem)
        {
            problem = null;
            Interlocked.Increment(ref Asked);
            if (string.IsNullOrWhiteSpace(channelDir) || string.IsNullOrWhiteSpace(key)) { problem = "no page named"; return null; }
            string orders = Path.Combine(channelDir, "orders"), pages = Path.Combine(channelDir, "book", "pages");
            string id = Request + "-" + DateTime.UtcNow.ToString("HHmmssfff", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            string request = Path.Combine(orders, id + ".json"), answer = Path.Combine(pages, id + ".txt");
            try
            {
                Directory.CreateDirectory(orders);
                string tmp = Path.Combine(channelDir, id + ".json.part");
                File.WriteAllText(tmp, new JsonObject { ["page"] = key, ["asked"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) }.ToJsonString());
                File.Move(tmp, request);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                problem = "the request could not be written (" + e.Message + ")";
                Interlocked.Increment(ref Missed);
                return null;
            }
            var wait = Stopwatch.StartNew();
            while (wait.Elapsed < Wait)
            {
                if (File.Exists(answer))
                {
                    string text = Room.ReadShared(answer);
                    if (text != null)
                    {
                        try { File.Delete(answer); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                        int nl = text.IndexOf('\n');
                        string head = (nl < 0 ? text : text.Substring(0, nl)).Trim(), body = nl < 0 ? "" : text.Substring(nl + 1);
                        if (head == "ok" && body.Trim().Length > 0) { Interlocked.Increment(ref Answered); return body.Replace("\r", "").TrimEnd(); }
                        problem = head.StartsWith("none:", StringComparison.Ordinal) ? head.Substring(5).Trim() : "the game's answer could not be read";
                        Interlocked.Increment(ref Missed);
                        return null;
                    }
                }
                Thread.Sleep(20);
            }
            try { if (File.Exists(request)) File.Delete(request); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            problem = "the game did not answer within " + Wait.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture) + " s";
            Interlocked.Increment(ref Missed);
            return null;
        }
    }
}
