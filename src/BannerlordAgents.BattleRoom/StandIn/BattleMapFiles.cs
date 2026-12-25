using System.Globalization;
using System.Text;

namespace BannerlordAgents.Common
{
    /// <summary>
    /// Stands in for src/Common/BattleMapFiles.cs (contract recorder-ground) until that file is there: the same names, but no map is read. The project leaves this file out
    /// as soon as the real one exists.
    /// </summary>
    public sealed class FieldMap
    {
        public double X0, Y0, Step;
        public int Nx, Ny;
        public byte[] Walk;
        public List<double[]> Trees = new List<double[]>();
        public bool TreesListed;
        public double WoodStep;
        public int WoodNx, WoodNy;
        public byte[] Wood;
        public string Fault;
        public double? HeightAt(double x, double y) => null;
    }

    public static class MapFiles
    {
        public static FieldMap Read(string sceneFolder, double minX, double minY, double maxX, double maxY, double step, bool siege) => null;

        public static bool Agrees(FieldMap map, IEnumerable<double[]> points) => false;
    }

    /// <summary>The walking ground as text and back: each run of equal points as the value's letter and its length, "a120b45".</summary>
    public static class Runs
    {
        public static string Pack(byte[] values)
        {
            var sb = new StringBuilder();
            for (int i = 0; values != null && i < values.Length;)
            {
                int j = i;
                while (j < values.Length && values[j] == values[i]) j++;
                sb.Append((char)('a' + values[i])).Append((j - i).ToString(CultureInfo.InvariantCulture));
                i = j;
            }
            return sb.ToString();
        }

        public static byte[] Unpack(string text)
        {
            var values = new List<byte>();
            for (int i = 0; text != null && i < text.Length;)
            {
                byte v = (byte)(text[i++] - 'a');
                int n = 0;
                while (i < text.Length && char.IsDigit(text[i])) n = n * 10 + (text[i++] - '0');
                for (int k = 0; k < n; k++) values.Add(v);
            }
            return values.ToArray();
        }
    }
}
