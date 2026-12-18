using System.Globalization;

namespace Freeman
{
    public readonly struct ChartScore
    {
        internal const int HitPoints = 1000, GoodPoints = 600, HoldPoints = 1500;
        public readonly int Points, Maximum;

        internal ChartScore(int points, int maximum)
        {
            Points = points;
            Maximum = maximum;
        }

        internal static int MaximumFor(Beatmap map)
        {
            int total = 0;
            foreach (var note in map.Notes)
                total += note.Hold.Length > 1 ? HoldPoints : HitPoints;
            return total;
        }

        // An old score can exceed the current chart's maximum after a chart revision.
        bool Valid => Maximum > 0 && Points >= 0 && Points <= Maximum;
        internal double Ratio => Valid ? (double)Points / Maximum : -1;
        public bool IsPerfect => Maximum > 0 && Points == Maximum;

        // Truncate before formatting so a near miss never displays the next grade.
        internal int Hundredths => Valid ? (int)(10000L * Points / Maximum) : -1;
        internal static string FormatPercent(int hundredths) => hundredths < 0
            ? "—"
            : (hundredths / 100m).ToString("0.00", CultureInfo.InvariantCulture) + "%";
        public string PercentText => FormatPercent(Hundredths);

        // The full-score reward is reserved for completed runs.
        public string LiveGrade => IsPerfect ? "SSS" : Grade;

        public string Grade => Hundredths switch
        {
            10000 => "牛",
            >= 9900 => "SSS",
            >= 9800 => "SS",
            >= 9700 => "S",
            >= 9400 => "AAA",
            >= 9000 => "AA",
            >= 8000 => "A",
            >= 7000 => "B",
            >= 6000 => "C",
            >= 0 => "D",
            _ => "—"
        };
    }
}
