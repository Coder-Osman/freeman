using System.Collections;
using System.Linq;
using System.IO;
using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Freeman.Tests
{
    public class LobbyTests
    {
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        static string Scratch() => Path.Combine(Application.temporaryCachePath, "LobbyTests-" + Guid.NewGuid().ToString("N"));

        [Test]
        public void HistorySurvivesReloadAndKeepsChartsAndPlayersSeparate()
        {
            string path = Scratch();
            try
            {
                var scores = new ScoreHistory(path);
                var time = DateTime.UtcNow;
                scores.Add("A","easy",1,100,4,time);
                scores.Add("B","easy",2,400,5,time);
                scores.Add("A","hard",1,800,6,time);
                scores.Add("A","easy",2,300,2,time.AddMinutes(1));
                File.AppendAllText(Directory.GetFiles(path).Single(), "\n{\"truncated\":");
                scores.Add("A","easy",1,200,5,time.AddMinutes(2));
                var disk = new ScoreHistory(path);
                int[] Values(ScoreHistory.Order order) => disk.Read("A","easy",order).Select(e => e.score).ToArray();
                Assert.That(Values(ScoreHistory.Order.Score), Is.EqualTo(new[] { 300, 200, 100 }));
                Assert.That(Values(ScoreHistory.Order.Time), Is.EqualTo(new[] { 200, 300, 100 }));
                Assert.That(Values(ScoreHistory.Order.Player), Is.EqualTo(new[] { 200, 300 }));
                Assert.That(disk.ReadError, Is.True);
                Assert.That(disk.Read("A","hard",ScoreHistory.Order.Score).Single().combo, Is.EqualTo(6));
            }
            finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
        }
    }
}
