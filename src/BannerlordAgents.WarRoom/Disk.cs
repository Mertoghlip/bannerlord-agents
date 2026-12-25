using System.Text;

namespace BannerlordAgents.WarRoom
{
    /// <summary>
    /// How the war room writes its files (Dec 23). Windows refuses to replace, or to open, a file for a moment while another program has it open (the game reading it, a virus
    /// check, the search index, a backup): "Access to the path is denied". Each file was written and moved into its place once, with no second try, and such a refusal could end a
    /// war room in the middle of an answer, or repeat one already given. So every file is written here: a few short tries over about a second, then the error, which the
    /// caller either answers for (an answer that could not be written was not given) or has told in the log and goes on (Keep).
    /// </summary>
    internal static class Disk
    {
        /// <summary>The waits between the tries, in ms: six tries in about a second; Brief for what stands in the way of a wake and does no harm when it is missed.</summary>
        internal static readonly int[] Patient = { 40, 80, 160, 300, 450 }, Brief = { 30, 90 }, Once = { };

        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        /// <summary>Where Keep tells what could not be written: the log of the war room running (one to a program).</summary>
        internal static Action<string> Say;

        /// <summary>An error of the files, which must end no war room: not for this program to mend, and mostly gone a moment later.</summary>
        public static bool Refused(Exception e) => e is IOException || e is UnauthorizedAccessException;

        /// <summary>Does another try make sense? Not for a file or folder that is not there.</summary>
        private static bool Passing(Exception e) => Refused(e) && !(e is FileNotFoundException || e is DirectoryNotFoundException || e is DriveNotFoundException || e is PathTooLongException);

        /// <summary>For the self-test: told of each refusal that is tried again, before its wait, so a file can be let go after so many tries instead of after so many milliseconds.</summary>
        internal static Action Retrying;

        /// <summary>One step on a file, tried again while it is refused; the last error is thrown.</summary>
        public static void Try(Action step, int[] waits = null)
        {
            waits ??= Patient;
            for (int i = 0; ; i++)
            {
                try { step(); return; }
                catch (Exception e) when (i < waits.Length && Passing(e)) { Retrying?.Invoke(); Thread.Sleep(waits[i]); }
            }
        }

        /// <summary>A file replaced in whole: written beside it and moved over it, so a reader finds the old one or the new one. When it cannot be, the old one stands and nothing is left beside it.</summary>
        public static void Replace(string path, string text, int[] waits = null) => Replace(path, tmp => File.WriteAllText(tmp, text, Utf8), waits);

        public static void Replace(string path, Action<string> write, int[] waits = null)
        {
            string tmp = path + ".part";
            bool written = false;
            try
            {
                Try(() =>
                {
                    if (!written) { write(tmp); written = true; }
                    File.Move(tmp, path, true);
                }, waits);
            }
            catch (Exception e) when (Refused(e))
            {
                try { File.Delete(tmp); } catch (Exception x) when (Refused(x)) { }
                throw;
            }
        }

        /// <summary>A file written elsewhere first, moved into its place (over: over the one that is there).</summary>
        public static void Move(string from, string to, bool over = false) => Try(() => File.Move(from, to, over));

        /// <summary>
        /// A file's text (Dec 25); null when it is not there at all. One that is there and stays refused is thrown, never taken for empty: what is kept in memory from it is written
        /// over it later, and an agent's handover and notes would be gone.
        /// </summary>
        public static string Read(string path, int[] waits = null)
        {
            string text = null;
            try
            {
                Try(() =>
                {
                    using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var sr = new StreamReader(fs, Utf8);
                    text = sr.ReadToEnd();
                }, waits);
            }
            catch (Exception e) when (e is FileNotFoundException || e is DirectoryNotFoundException) { return null; }
            return text;
        }

        /// <summary>
        /// A file that can be read but holds no whole record any more (cut short): waiting does not mend it, so a copy is kept beside it under another name before anything is written in
        /// its place. Throws when that copy cannot be made: then nothing may be written over it. instead: what is used in its place, for the log.
        /// </summary>
        public static void SetAside(string path, string why, string instead = null)
        {
            string to = path + ".unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            Try(() => File.Copy(path, to, true));
            Say?.Invoke(Path.GetFileName(path) + " cannot be understood (" + why.TrimEnd('.') + "): it is kept as " + Path.GetFileName(to) + ", and " + (instead ?? "what it held is missing from now on") + ".");
        }

        public static void Write(string path, string text, Encoding encoding = null, int[] waits = null) => Try(() => File.WriteAllText(path, text, encoding ?? Utf8), waits);

        /// <summary>Lines added to a file. Only its opening is tried again, so nothing is ever added twice.</summary>
        public static void Append(string path, string text, int[] waits = null)
        {
            FileStream fs = null;
            Try(() => fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read), waits);
            using (fs)
            {
                byte[] b = Utf8.GetBytes(text);
                fs.Write(b, 0, b.Length);
            }
        }

        /// <summary>
        /// Can a file be put into this folder now? The very steps an answer goes through (written beside, moved into place, with the same tries), under a name nobody reads, and taken away
        /// again. Null when it can, else why not.
        /// </summary>
        public static string CannotWriteIn(string folder)
        {
            string test = Path.Combine(folder, "write-test");
            try
            {
                Directory.CreateDirectory(folder);
                Replace(test, "");
            }
            catch (Exception e) when (Refused(e)) { return e.Message; }
            try { File.Delete(test); } catch (Exception e) when (Refused(e)) { }
            return null;
        }

        /// <summary>
        /// Can this very file be put in its place now? The place itself, if something is there, opened as replacing it needs; then the same text beside it, moved under a name nobody reads
        /// and taken away again. Null when it can, else why not. For an answer that was refused although an empty test file went in (Room.MayAsk).
        /// </summary>
        public static string CannotPut(string path, string text)
        {
            string test = Path.ChangeExtension(path, ".test");
            try
            {
                Try(() => { if (File.Exists(path)) new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose(); }, Brief);
                Replace(test, text, Brief);
            }
            catch (Exception e) when (Refused(e)) { return e.Message; }
            try { File.Delete(test); } catch (Exception e) when (Refused(e)) { }
            return null;
        }

        /// <summary>Could a line be added to this file now? Null when it could, else why not; nothing is written.</summary>
        public static string CannotAdd(string path)
        {
            try { Try(() => new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read).Dispose()); return null; }
            catch (Exception e) when (Refused(e)) { return e.Message; }
        }

        /// <summary>How often, at most, what could not be saved is written again in a quiet moment (ms).</summary>
        internal static int SaveAgainMs = 5000;

        /// <summary>What is kept beside the work (the memory, a record, a log): when it cannot be written the log says so and the work goes on. True when it was written.</summary>
        public static bool Keep(string what, Action write)
        {
            try { write(); return true; }
            catch (Exception e) when (Refused(e)) { Say?.Invoke(what + " could not be written (" + e.Message + ")."); return false; }
        }

        /// <summary>A record of a call, kept in its folder.</summary>
        public static void Record(string path, string text, Encoding encoding = null) => Keep("The call's " + Path.GetFileName(path), () => Write(path, text, encoding, Brief));
    }
}
