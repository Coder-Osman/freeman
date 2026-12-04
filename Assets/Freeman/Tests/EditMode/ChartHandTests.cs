using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace Freeman.Tests
{
    public class ChartHandTests
    {
        ChartHandPath left, right;

        [OneTimeSetUp] public void LoadChart()
        {
            string song = Path.Combine(Application.dataPath, "Freeman/Content/UmiyuriKaiteitan");
            var map = Beatmap.Parse(File.ReadAllText(song + "/index.json"), File.ReadAllText(song + "/ovo.json"));
            left = new ChartHandPath(map, false); right = new ChartHandPath(map, true);
        }

        [TestCase(-8, .6643173f, 0f, 1.271926f, .0905867f, 0f, 1.1181953f)]
        [TestCase(0, .9068044f, 0f, 1.131926f, -.0494133f, 0f, .8757082f)]
        [TestCase(2.4, 1.0155084f, 0f, .7262371f, -.0229605f, .0317951f, .3667836f)]
        [TestCase(8.32, 1.2876193f, .0756516f, -.1511244f, 1.1924359f, -.1381455f, -.4018867f)]
        [TestCase(68, 1.8323152f, .1811733f, 2.8010129f, 1.9802316f, -.1811733f, 3.3530443f)]
        [TestCase(68.74, 1.7835836f, .1811733f, 3.2505059f, 2.2020671f, -.1811733f, 3.623438f)]
        [TestCase(70, 2.2232238f, .1811733f, 3.8571945f, 2.7752553f, -.1811733f, 3.7092781f)]
        [TestCase(182.5, 1.2136356f, -.0390677f, 2.9850559f, 1.2336712f, .1215537f, 3.4130591f)]
        [TestCase(340, 1.4611635f, -.5156007f, 2.4962146f, 1.701733f, -.5156007f, 3.1571737f)]
        public void MatchesUpstream2220762OnCurrentChart(double beat, float lx, float ly, float lz, float rx, float ry, float rz)
        {
            Assert.IsTrue(left.TryPosition(beat, .7f, out var leftPoint));
            Assert.IsTrue(right.TryPosition(beat, .7f, out var rightPoint));
            Assert.That(Vector3.Distance(leftPoint, new Vector3(lx, ly, lz)), Is.LessThan(.00001f));
            Assert.That(Vector3.Distance(rightPoint, new Vector3(rx, ry, rz)), Is.LessThan(.00001f));
        }

        [Test] public void UnchartedHandIsHiddenAndLongRestStaysFinite()
        {
            var map = Beatmap.Parse("{bpm:120,offset:0}", "{ar:500,notes:[{t:0,x:5,y:0},{t:2000,x:-5,y:0}]}");
            Assert.IsFalse(new ChartHandPath(map, true).TryPosition(12, .7f, out _));
            Assert.IsTrue(new ChartHandPath(map, false).TryPosition(1000, .7f, out var point));
            Assert.That(point.magnitude, Is.LessThan(1f));
        }
    }
}
