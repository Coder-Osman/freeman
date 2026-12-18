using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Freeman.Tests
{
    public class ChartScoreTests
    {
        [TestCase(0, "D")]
        [TestCase(50, "C")]
        [TestCase(60, "B")]
        [TestCase(70, "BB")]
        [TestCase(75, "BBB")]
        [TestCase(80, "A")]
        [TestCase(90, "AA")]
        [TestCase(94, "AAA")]
        [TestCase(97, "S")]
        [TestCase(98, "SS")]
        [TestCase(99, "SSS")]
        [TestCase(100, "牛")]
        public void GradeIncludesLowerBoundary(int percent, string grade)
        {
            var result = new ChartScore(percent * 10000, 1000000);
            Assert.That(result.Grade, Is.EqualTo(grade));
            Assert.That(result.PercentText, Is.EqualTo($"{percent}.00%"));
            Assert.That(result.IsPerfect, Is.EqualTo(percent == 100));
            if (percent > 0)
            {
                var below = new ChartScore(result.Points - 1, result.Maximum);
                Assert.That(below.Grade, Is.Not.EqualTo(grade));
                Assert.That(below.PercentText, Is.EqualTo($"{percent - 1}.99%"));
                Assert.That(below.IsPerfect, Is.False);
            }
        }

        [TestCase(999999, 1000000, "99.99%", "SSS")]
        [TestCase(1182500, 1182500, "100.00%", "牛")]
        [TestCase(0, 0, "—", "—")]
        [TestCase(1100, 1000, "—", "—")]
        public void PercentageAndGradeStayConsistent(int points, int maximum, string text, string grade)
        {
            var result = new ChartScore(points, maximum);
            Assert.That(result.PercentText, Is.EqualTo(text));
            Assert.That(result.Grade, Is.EqualTo(grade));
        }

        [Test]
        public void HistoryRanksByUnroundedRatioAndUsesCurrentMaximumOnlyForLegacyRuns()
        {
            string path = Path.Combine(Application.temporaryCachePath, "ScoreTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            try
            {
                File.WriteAllText(Path.Combine(path, "performance-v1.jsonl"),
                    "{\"song\":\"A\",\"chart\":\"easy\",\"player\":1,\"score\":9800,\"combo\":20,\"utc\":1}");
                var scores = new ScoreHistory(path);
                scores.Add("A", "easy", 1, new ChartScore(97000, 100000), 50, DateTime.UtcNow);
                scores.Add("A", "easy", 2, new ChartScore(989900, 990000), 20, DateTime.UtcNow);
                scores.Add("A", "easy", 2, new ChartScore(999800, 1000000), 30, DateTime.UtcNow);
                var saved = new ScoreHistory(path);
                var all = saved.Read("A", "easy", ScoreHistory.Order.Score, 10000);
                Assert.That(all.Select(e => e.score), Is.EqualTo(new[] { 989900, 999800, 9800, 97000 }));
                Assert.That(all[2].Result(10000).Grade, Is.EqualTo("SS"));
                var best = saved.Read("A", "easy", ScoreHistory.Order.Player, 10000);
                Assert.That(best.Select(e => e.score), Is.EqualTo(new[] { 9800, 989900 }));
            }
            finally { Directory.Delete(path, true); }
        }
    }
}
