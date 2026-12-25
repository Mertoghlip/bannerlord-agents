namespace BannerlordAgents.WarRoom
{
    /// <summary>
    /// A file of lines that grows, and at a load may be cut back: a conversation's checkpoints, the memory's snapshots. A line that was refused used to be told in the log and gone, so a
    /// later load found no place to go back to; a cut that was refused broke the load off half done. Since Dec 25 both wait here, in their order, and go into the file with the next
    /// write that is let through (Talk.Save and Memory.Save try it again, in quiet moments too).
    /// </summary>
    internal sealed class LineFile
    {
        private readonly string _path, _what;
        private readonly object _gate = new object();
        /// <summary>The lines the file is to hold from its beginning, when it was cut back and that is not written yet.</summary>
        private List<string> _cut;
        /// <summary>Lines added and not written yet.</summary>
        private readonly List<string> _more = new List<string>();

        public LineFile(string path, string what)
        {
            _path = path;
            _what = what;
        }

        /// <summary>Something of it is not in the file yet.</summary>
        public bool Waits { get { lock (_gate) return _cut != null || _more.Count > 0; } }

        /// <summary>Every line, those that wait too; none when there is no such file. Throws when the file is there and cannot be read.</summary>
        public List<string> Lines()
        {
            lock (_gate)
            {
                IEnumerable<string> held = _cut ?? (IEnumerable<string>)(Disk.Read(_path) ?? "").Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0);
                return held.Concat(_more).ToList();
            }
        }

        /// <summary>One line more; false when it has to wait.</summary>
        public bool Add(string line)
        {
            lock (_gate)
            {
                bool waited = Waits;
                _more.Add(line);
                return Write(waited ? Disk.Once : null);
            }
        }

        /// <summary>From now on it holds these lines only; false when that has to wait.</summary>
        public bool CutTo(IEnumerable<string> lines)
        {
            lock (_gate)
            {
                bool waited = Waits;
                _cut = lines.ToList();
                _more.Clear();
                return Write(waited ? Disk.Once : null);
            }
        }

        /// <summary>What waits, written; true when nothing waits any more.</summary>
        public bool Write(int[] waits = null)
        {
            lock (_gate)
            {
                if (!Waits) return true;
                bool written = Disk.Keep(_what, () =>
                {
                    if (_cut != null) Disk.Replace(_path, string.Concat(_cut.Concat(_more).Select(l => l + "\n")), waits);
                    else Disk.Append(_path, string.Concat(_more.Select(l => l + "\n")), waits);
                });
                if (!written) return false;
                _cut = null;
                _more.Clear();
                return true;
            }
        }
    }
}
