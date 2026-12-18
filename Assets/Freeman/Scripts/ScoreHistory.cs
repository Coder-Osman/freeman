using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Freeman
{
    // One append per completed manual run. A damaged line cannot invalidate other runs.
    internal sealed class ScoreHistory
    {
        internal enum Order { Score, Time, Player }
        internal const int Players = 8;
        [Serializable]
        internal sealed class Entry
        {
            public int player, score, maxScore, combo;
            public long utc;
            public string song, chart;

            // Older performance-v1 records only stored raw points.
            public ChartScore Result(int chartMaximum) => new ChartScore(score, maxScore == 0 ? chartMaximum : maxScore);
        }

        readonly string file;
        readonly List<Entry> entries = new List<Entry>();
        bool loaded;
        public bool ReadError { get; private set; }
        public bool WriteError { get; private set; }

        public ScoreHistory(string directory)
        {
            file = Path.Combine(directory, "performance-v1.jsonl");
        }

        void Load()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                if (!File.Exists(file)) return;
                foreach (var line in File.ReadLines(file))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    Entry e;
                    try { e = JsonUtility.FromJson<Entry>(line); }
                    catch (ArgumentException) { ReadError = true; continue; }
                    if (e == null || string.IsNullOrWhiteSpace(e.song) || string.IsNullOrWhiteSpace(e.chart) ||
                        e.player < 1 || e.player > Players || e.score < 0 || e.maxScore < 0 || e.combo < 0 ||
                        e.utc <= 0 || e.utc > DateTime.MaxValue.Ticks)
                    { ReadError = true; continue; }
                    // The same Meinichi chart shipped as DEBUG before it received its rating.
                    if (e.song == "Meinichi" && e.chart == "debug") e.chart = "liberity";
                    entries.Add(e);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("读取本机成绩失败 " + e.Message);
                ReadError = true;
            }
        }

        public void Add(string song, string chart, int player, ChartScore result, int combo, DateTime utc)
        {
            Load();
            var entry = new Entry { song = song, chart = chart, player = player, score = result.Points,
                maxScore = result.Maximum, combo = combo, utc = utc.ToUniversalTime().Ticks };
            entries.Add(entry);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                // Prefix a delimiter so an interrupted previous append remains isolated.
                File.AppendAllText(file, "\n" + JsonUtility.ToJson(entry));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("本次成绩只在本次运行中保留 " + e.Message);
                WriteError = true;
            }
        }

        public Entry[] Read(string song, string chart, Order order, int chartMaximum)
        {
            Load();
            var runs = entries.Where(e => e.song == song && e.chart == chart);
            if (order == Order.Time) return runs.OrderByDescending(e => e.utc).ToArray();
            var byScore = runs.OrderByDescending(e => e.Result(chartMaximum).Ratio)
                .ThenByDescending(e => e.combo).ThenByDescending(e => e.utc);
            return order == Order.Player
                ? byScore.GroupBy(e => e.player).OrderBy(g => g.Key).Select(g => g.First()).ToArray()
                : byScore.ToArray();
        }
    }
}
