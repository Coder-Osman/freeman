using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Freeman.Tests
{
    public class RhythmTests
    {
        const string Song = "{\"bpm\":240,\"offset\":380,\"x\":0,\"y\":0,\"o\":0}";
        static Beatmap Parse(string notes, string trail = "[{\"t\":0}]") =>
            Beatmap.Parse(Song, "{\"ar\":600,\"trail\":" + trail + ",\"notes\":" + notes + "}");
        static Beatmap Single(string extra = "") => Parse("[{\"t\":0,\"x\":0,\"y\":0,\"rh\":false" + extra + "}]");
        static HandSample At(Vector3 p, bool pressed = true) => new HandSample(true, p, p, .02f, pressed);
        static HandSample TapApproach(Vector3 target)
        {
            const float speed = 1.2f;
            Vector3 direction = Vector3.forward;
            Vector3 position = target - direction * speed * RhythmJudge.DefaultTapPredictionSeconds;
            return new HandSample(true, position, position - direction * speed * .02f, .02f, true);
        }
        static HandSample Off => new HandSample(false, Vector3.zero, Vector3.zero, .02f);

        [Test] public void AutoplayCatchesUpInBeatOrderWithoutHandsOrDuplicateHits()
        {
            var map=Parse("[{\"t\":0,\"x\":0,\"y\":0,\"hold\":[{\"t\":2,\"x\":1,\"y\":0}]},{\"t\":0,\"x\":0,\"y\":0,\"swing\":90},{\"t\":2,\"x\":0,\"y\":0}]");
            var judge=new RhythmJudge(map,.7f);
            var events=new System.Collections.Generic.List<(int,Judgement,double)>();
            judge.Judged+=(index,result)=>events.Add((index,result,judge.AutoplayEventSeconds));
            judge.StepAutoplay(.379); Assert.IsEmpty(events);
            judge.StepAutoplay(2); judge.StepAutoplay(2); judge.StepAutoplay(1);
            CollectionAssert.AreEqual(new[]{(0,Judgement.Perfect,.38),(1,Judgement.Perfect,.38),
                (0,Judgement.HoldComplete,.88),(2,Judgement.Perfect,.88)},events);
            Assert.AreEqual(3500,judge.Score); Assert.AreEqual(1,judge.HoldsCompleted);
            var manual=new RhythmJudge(map,.7f); manual.Step(2,Off,Off);
            Assert.AreEqual(3,manual.Misses); Assert.Zero(manual.Perfect);
        }

        [Test] public void RealStandardRetainsAllNotesHoldsAndCrossHandAssignment()
        {
            string folder = Path.Combine(Application.dataPath, "Freeman/Content/Kaiteitan");
            var m = Beatmap.Parse(File.ReadAllText(folder + "/index.json"), File.ReadAllText(folder + "/standard.json"));
            Assert.AreEqual(27, m.Notes.Length); Assert.AreEqual(8, m.Notes.Count(n => n.Hold.Length > 0));
            Assert.IsTrue(m.Notes.First(n => n.Beat == 5).RightHand);
            Assert.AreEqual(-20, m.Notes.First(n => n.Beat == 5).Yaw);
            Assert.AreEqual(17, m.EndBeat);
        }

        [TestCase(-4)] [TestCase(0)] [TestCase(17)] [TestCase(68.5)]
        public void BeatClockRoundTripsWithPositiveOffset(double beat)
        { var m = Single(); Assert.AreEqual(beat, m.SecondsToBeat(m.BeatToSeconds(beat)), 1e-10); Assert.AreEqual(.38, m.BeatToSeconds(0), 1e-10); }

        [Test] public void PositiveChartPitchMapsDownAsInBrowserCanvas()
        {
            var m = Parse("[{\"t\":0,\"x\":30,\"y\":30}]"); var p = m.Position(m.Notes[0], 0, 0, .7f);
            Assert.AreEqual(.3031089, p.x, 1e-6); Assert.AreEqual(-.35, p.y, 1e-6); Assert.AreEqual(.525, p.z, 1e-6);
        }

        [TestCase(-30, 1)] [TestCase(30, -1)]
        public void ChartPitchMatchesSourceScreenVerticalAxis(float pitch,int expectedUpSign)
        {
            var m=Parse("[{\"t\":0,\"x\":0,\"y\":"+pitch+"}]");
            Assert.AreEqual(expectedUpSign,Math.Sign(m.WorldPosition(m.Notes[0],0,.7f).y));
        }

        [Test] public void SourceHoldFromZeroToPositivePitchMovesDown()
        {
            var m=Single(",\"hold\":[{\"t\":1,\"x\":0,\"y\":30}]");
            Assert.Less(m.WorldPosition(m.Notes[0],1,.7f).y,m.WorldPosition(m.Notes[0],0,.7f).y);
        }

        [TestCase(0,0,1)] [TestCase(90,1,0)] [TestCase(180,0,-1)] [TestCase(270,-1,0)] [TestCase(-90,-1,0)]
        public void FlickAnglesFollowClockwiseScreenCardinals(float angle,float x,float y)
        {
            var m=Single(",\"swing\":"+angle);var note=m.Notes[0];var expected=new Vector3(x,y,0);
            Assert.That(Vector3.Distance(expected,m.WorldSwingDirection(note)),Is.LessThan(1e-5));
            Assert.That(Vector3.Distance(expected,RhythmNoteVisuals.Rotation(m,note,0,.7f)*Vector3.up),Is.LessThan(1e-5));
            var p=Vector3.forward*.7f;
            var good=new RhythmJudge(m,.7f);good.Step(.38,new HandSample(true,p,p-expected*.05f,.02f),Off);
            var opposite=new RhythmJudge(m,.7f);opposite.Step(.38,new HandSample(true,p,p+expected*.05f,.02f),Off);
            Assert.AreEqual(1000,good.Score);Assert.AreEqual(0,opposite.Score);
        }

        [Test] public void HoldUsesOriginalDirectionChordInterpolation()
        {
            var m = Parse("[{\"t\":0,\"x\":0,\"y\":-30,\"hold\":[{\"t\":2,\"x\":0,\"y\":30}]}]");
            var p = m.Position(m.Notes[0], 1, 1, .7f);
            Assert.AreEqual(0, p.y, 1e-6); Assert.AreEqual(.7 * Math.Cos(Math.PI / 6), p.z, 1e-6);
        }

        [Test] public void MissingSwingDiffersFromZeroDegreeSwing()
        { Assert.IsNull(Single().Notes[0].Swing); Assert.AreEqual(0, Single(",\"swing\":0").Notes[0].Swing); }

        [Test] public void TrailIntegratesTurningAndStopsWithoutSpuriousTailRotation()
        {
            var m = Parse("[{\"t\":1,\"x\":0,\"y\":0}]", "[{\"t\":0,\"v\":1,\"w\":90},{\"t\":1}]");
            var p = m.TrailAt(1); Assert.AreEqual(2 / Math.PI, p.X, 1e-8); Assert.AreEqual(2 / Math.PI, p.Y, 1e-8);
            Assert.AreEqual(90, m.TrailAt(100).Heading); Assert.AreEqual(p.X, m.TrailAt(100).X);
        }

        [Test] public void TrailAccelerationAndMissingVelocityInheritSourceSemantics()
        {
            var m = Parse("[{\"t\":3,\"x\":0,\"y\":0}]", "[{\"t\":0,\"v\":1},{\"t\":2,\"v\":3,\"a\":true},{\"t\":3}]");
            Assert.AreEqual(4, m.TrailAt(2).X, 1e-8); Assert.AreEqual(7, m.TrailAt(3).X, 1e-8);
        }

        [Test] public void SameBeatTrailNodeChangesVelocityWithoutMovingTheOrigin()
        {
            var map = Parse("[{\"t\":1,\"x\":0,\"y\":0}]", "[{\"t\":-1,\"v\":0},{\"t\":0,\"v\":2,\"a\":true},{\"t\":0,\"v\":0,\"w\":90},{\"t\":1}]");
            Assert.AreEqual(1, map.TrailAt(0).X, 1e-8);
            Assert.AreEqual(1, map.TrailAt(1).X, 1e-8);
            Assert.AreEqual(90, map.TrailAt(1).Heading, 1e-8);
        }

        [Test] public void NonIncreasingHoldIsRejected()
        { Assert.Throws<FormatException>(() => Single(",\"hold\":[{\"t\":0,\"x\":0,\"y\":0}]")); }

        [Test] public void WrongHandAndUntrackedHandCannotScore()
        {
            var j = new RhythmJudge(Single(), .7f); var p = Vector3.forward * .7f;
            j.Step(.38, Off, At(p)); Assert.AreEqual(0, j.Score);
            j.Step(.39, new HandSample(false, p, p, .02f, true), Off); Assert.AreEqual(0, j.Score);
        }

        [Test] public void StationaryUnpressedHandDoesNotAutoPlay()
        { var j = new RhythmJudge(Single(), .7f); j.Step(.38, At(Vector3.forward * .7f, false), Off); Assert.AreEqual(0, j.Score); }

        [TestCase(0, 1000)] [TestCase(.09, 1000)]
        public void TimingGradesAndDuplicateFrames(double offset, int expected)
        {
            var j = new RhythmJudge(Single(), .7f); j.Step(.38 + offset, TapApproach(Vector3.forward * .7f), Off);
            j.Step(.40 + offset, TapApproach(Vector3.forward * .7f), Off); Assert.AreEqual(expected, j.Score); Assert.AreEqual(1, j.Combo);
        }

        [TestCase(-.139, 1000, 0)] [TestCase(.139, 1000, 0)]
        [TestCase(-.141, 0, 1)] [TestCase(.141, 0, 1)]
        public void TapPredictionUsesOriginalHitWindow(double offset, int expectedScore, int expectedMisses)
        {
            var judge = new RhythmJudge(Single(), .7f);
            judge.Step(.38 + offset, TapApproach(Vector3.forward * .7f), Off);
            judge.Step(.521, Off, Off);
            Assert.AreEqual(expectedScore, judge.Score);
            Assert.AreEqual(expectedMisses, judge.Misses);
        }

        [Test] public void ForwardPredictionCatchesTapBeyondCurrentHitRadius()
        {
            var judge = new RhythmJudge(Single(), .7f);
            var target = Vector3.forward * .7f;
            var hand = TapApproach(target);
            Assert.Greater(Vector3.Distance(target, hand.Position), RhythmJudge.HitRadius);
            judge.Step(.38, hand, Off);
            Assert.AreEqual(1000, judge.Score);
        }

        [TestCase(.139f, 1000)] [TestCase(.141f, 0)]
        public void TapPredictionRespectsHitRadius(float lateralOffset, int expectedScore)
        {
            var judge = new RhythmJudge(Single(), .7f);
            var target = Vector3.forward * .7f;
            var approach = TapApproach(target);
            var offset = Vector3.right * lateralOffset;
            var hand = new HandSample(true, approach.Position + offset, approach.Previous + offset,
                approach.DeltaSeconds, approach.Pressed);
            judge.Step(.38, hand, Off);
            Assert.AreEqual(expectedScore, judge.Score);
        }

        [Test] public void TapDoesNotFallBackToBackwardSweepOrButtonPress()
        {
            var judge = new RhythmJudge(Single(), .7f);
            var target = Vector3.forward * .7f;
            var hand = new HandSample(true, target + Vector3.right * .2f, target - Vector3.right * .1f, .02f, true);
            Assert.LessOrEqual(RhythmJudge.DistanceToSegment(target, hand.Previous, hand.Position), RhythmJudge.HitRadius);
            judge.Step(.38, hand, Off);
            Assert.AreEqual(0, judge.Score);
        }

        [Test] public void TapRequiresMinimumPredictionSpeedEvenWhenPressed()
        {
            var judge = new RhythmJudge(Single(), .7f);
            var target = Vector3.forward * .7f;
            var position = target - Vector3.right * .1f;
            var hand = new HandSample(true, position, position - Vector3.right * .2f * .02f, .02f, true);
            judge.Step(.38, hand, Off);
            Assert.AreEqual(0, judge.Score);
        }

        [Test] public void TapPredictionHorizonIsConfigurable()
        {
            var judge = new RhythmJudge(Single(), .7f, null, .1f);
            judge.Step(.38, TapApproach(Vector3.forward * .7f), Off);
            Assert.AreEqual(.1f, judge.TapPredictionSeconds);
            Assert.AreEqual(0, judge.Score);
        }

        [Test] public void MissExpiresAndCannotBeHitLater()
        { var j = new RhythmJudge(Single(), .7f); j.Step(.54, Off, Off); j.Step(.55, At(Vector3.forward * .7f), Off); Assert.AreEqual(1, j.Misses); Assert.AreEqual(0, j.Score); }

        [Test] public void SimultaneousHandsBothScore()
        {
            var m = Parse("[{\"t\":0,\"x\":-20,\"y\":0},{\"t\":0,\"x\":20,\"y\":0,\"rh\":true}]");
            var j = new RhythmJudge(m, .7f); j.Step(.38, TapApproach(m.WorldPosition(m.Notes[0],0,.7f)), TapApproach(m.WorldPosition(m.Notes[1],0,.7f)));
            Assert.AreEqual(2000,j.Score); Assert.AreEqual(2,j.Combo);
        }

        [Test] public void HoldMustBeFollowedAndAwardsCompletionOnce()
        {
            var m = Single(",\"hold\":[{\"t\":1,\"x\":0,\"y\":30}]"); var j = new RhythmJudge(m,.7f);
            for (int i=0;i<=14;i++) { double time=.38+i*.02, beat=m.SecondsToBeat(time); j.Step(time,At(m.Position(m.Notes[0],beat,beat,.7f)),Off); }
            Assert.AreEqual(1,j.HoldsCompleted); Assert.AreEqual(1500,j.Score); Assert.AreEqual(0,j.HoldsBroken);
        }

        [Test] public void LostTrackingBreaksHoldAndCombo()
        {
            var m=Single(",\"hold\":[{\"t\":2,\"x\":0,\"y\":0}]");var j=new RhythmJudge(m,.7f);
            j.Step(.38,At(Vector3.forward*.7f),Off);j.Step(.52,Off,Off);
            Assert.AreEqual(1,j.HoldsBroken);Assert.AreEqual(0,j.Combo);Assert.AreEqual(0,j.HoldsCompleted);
        }

        [Test] public void SwingRequiresMatchingDirectionAndSpeed()
        {
            var j=new RhythmJudge(Single(",\"swing\":0"),.7f);var p=Vector3.forward*.7f;
            j.Step(.38,new HandSample(true,p,p+Vector3.up*.05f,.02f),Off); Assert.AreEqual(0,j.Score);
            j.Step(.40,new HandSample(true,p,p-Vector3.up*.05f,.02f),Off);Assert.AreEqual(1000,j.Score);
        }

        [TestCase(.29f, 1000)] [TestCase(.31f, 0)]
        public void FlickThicknessControlsDistanceFromGesture(float lateralOffset, int expectedScore)
        {
            var target = Vector3.forward * .7f;
            var direction = Vector3.up;
            var offset = Vector3.right * lateralOffset;
            var hand = new HandSample(true, target + offset, target + offset - direction * .05f, .02f, true);
            var judge = new RhythmJudge(Single(",\"swing\":0"), .7f, null, null, .3f);

            judge.Step(.38, hand, Off);

            Assert.AreEqual(expectedScore, judge.Score);
        }

        [TestCase(25f, 0)] [TestCase(35f, 1000)]
        public void FlickDirectionToleranceControlsAllowedAngle(float toleranceDegrees, int expectedScore)
        {
            var target = Vector3.forward * .7f;
            var direction = Quaternion.AngleAxis(30, Vector3.forward) * Vector3.up;
            var hand = new HandSample(true, target, target - direction * .05f, .02f, true);
            var judge = new RhythmJudge(Single(",\"swing\":0"), .7f, null, null, null, toleranceDegrees);

            judge.Step(.38, hand, Off);

            Assert.AreEqual(expectedScore, judge.Score);
        }

        [Test] public void EntireStandardChartCanFinishWithAllHolds()
        {
            string folder=Path.Combine(Application.dataPath,"Freeman/Content/Kaiteitan");
            var m=Beatmap.Parse(File.ReadAllText(folder+"/index.json"),File.ReadAllText(folder+"/standard.json"));var j=new RhythmJudge(m,.7f);
            for(int frame=0;frame<600;frame++)
            {
                double seconds=frame*.01,beat=m.SecondsToBeat(seconds);var hands=new[]{Off,Off};
                for(int h=0;h<2;h++)
                {
                    int index=Array.FindIndex(m.Notes,n=>n.RightHand==(h==1)&&n.Beat<=beat&&n.EndBeat>beat&&j.States[Array.IndexOf(m.Notes,n)]==NoteState.Holding);
                    if(index<0) index=Array.FindIndex(m.Notes,n=>n.RightHand==(h==1)&&Math.Abs(m.BeatToSeconds(n.Beat)-seconds)<.006&&j.States[Array.IndexOf(m.Notes,n)]==NoteState.Pending);
                    if(index>=0)
                    {
                        var note = m.Notes[index];
                        hands[h] = note.Hold.Length > 1 ? At(m.Position(note,beat,beat,.7f)) : TapApproach(m.WorldPosition(note,note.Beat,.7f));
                    }
                }
                j.Step(seconds,hands[0],hands[1]);
            }
            Assert.AreEqual(27,j.Perfect);Assert.AreEqual(8,j.HoldsCompleted);Assert.AreEqual(31000,j.Score);Assert.AreEqual(0,j.Misses);Assert.AreEqual(0,j.HoldsBroken);
        }

        [Test] public void WorldNoteIsFixedWhileBrowserProjectionChangesWithPlayer()
        {
            var m = Parse("[{\"t\":4,\"x\":0,\"y\":0}]", "[{\"t\":0,\"v\":1},{\"t\":8}]");
            var n = m.Notes[0];
            Assert.That(m.WorldPosition(n,0,.7f).z, Is.EqualTo(3.5f).Within(1e-6));
            Assert.That(m.WorldPosition(n,4,.7f), Is.EqualTo(m.WorldPosition(n,0,.7f)));
            Assert.That(m.Position(n,4,4,.7f).z, Is.EqualTo(.7f).Within(1e-6));
            Assert.That(m.Position(n,4,0,.7f).z, Is.EqualTo(3.5f).Within(1e-6));
        }

        [Test] public void StandingPlayerCannotHitNoteSeveralMetresAlongRoute()
        {
            var m = Parse("[{\"t\":4,\"x\":0,\"y\":0}]", "[{\"t\":0,\"v\":1},{\"t\":8}]");
            var standing = new RhythmJudge(m,.7f); var walking = new RhythmJudge(m,.7f);
            double time = m.BeatToSeconds(4);
            standing.Step(time,At(Vector3.forward*.7f),Off);
            walking.Step(time,TapApproach(m.WorldPosition(m.Notes[0],4,.7f)),Off);
            Assert.AreEqual(0,standing.Score); Assert.AreEqual(1000,walking.Score);
            standing.Step(time+.15,Off,Off); Assert.AreEqual(1,standing.Misses);
        }

        [Test] public void MovingHoldRequiresFollowingWorldPath()
        {
            var m = Parse("[{\"t\":0,\"x\":0,\"y\":0,\"hold\":[{\"t\":4,\"x\":0,\"y\":0}]}]",
                "[{\"t\":0,\"v\":1},{\"t\":8}]");
            var standing = new RhythmJudge(m,.7f); var walking = new RhythmJudge(m,.7f);
            for(int i=0;i<=105;i++)
            {
                double time=.38+i*.01,beat=m.SecondsToBeat(time);
                standing.Step(time,At(Vector3.forward*.7f),Off);
                walking.Step(time,At(m.WorldPosition(m.Notes[0],beat,.7f)),Off);
            }
            Assert.AreEqual(1,standing.HoldsBroken); Assert.AreEqual(1,walking.HoldsCompleted);
        }

        [Test] public void OriginalOvoRequiresTranslationAndLargeTurns()
        {
            string folder=Path.Combine(Application.dataPath,"Freeman/Content/Kaiteitan");
            var m=Beatmap.Parse(File.ReadAllText(folder+"/index.json"),File.ReadAllText(folder+"/ovo.json"));
            Assert.AreEqual(75,m.Notes.Length); Assert.AreEqual(38,m.Notes.Count(n=>n.Swing.HasValue));
            float distance=0; var last=m.TrailPosition(-4,.7f); double minHeading=0,maxHeading=0;
            for(double beat=-3.9;beat<=m.EndBeat;beat+=.1)
            { var p=m.TrailPosition(beat,.7f); distance+=Vector3.Distance(last,p); last=p;
                minHeading=Math.Min(minHeading,m.TrailAt(beat).Heading); maxHeading=Math.Max(maxHeading,m.TrailAt(beat).Heading); }
            Assert.Greater(distance,5); Assert.Greater(maxHeading-minHeading,180);
        }

        [Test] public void ApproachOutlineShrinksMonotonicallyToSourceEndpoint()
        {
            const double approach=.75;
            Assert.That(RhythmNoteVisuals.ApproachScale(approach,approach),Is.EqualTo(5.1f).Within(1e-6));
            float last=float.MaxValue;
            for(int i=0;i<=100;i++)
            {
                float scale=RhythmNoteVisuals.ApproachScale(approach*(1-i/100.0),approach);
                Assert.LessOrEqual(scale,last);last=scale;
            }
            Assert.AreEqual(1.1f,RhythmNoteVisuals.ApproachScale(0,approach));
            Assert.AreEqual(1.1f,RhythmNoteVisuals.ApproachScale(-.1,approach));
        }

        [Test] public void NotesFadeFromInvisibleToOpaqueWithinApproachWindow()
        {
            const double approach = .6;
            Assert.AreEqual(0,RhythmNoteVisuals.Opacity(approach+.01,approach));
            Assert.AreEqual(0,RhythmNoteVisuals.Opacity(approach,approach));
            Assert.That(RhythmNoteVisuals.Opacity(approach*.99,approach),Is.EqualTo(.000298f).Within(1e-6));
            Assert.That(RhythmNoteVisuals.Opacity(approach*.5,approach),Is.EqualTo(.5f).Within(1e-5));
            Assert.That(RhythmNoteVisuals.Opacity(approach*.25,approach),Is.EqualTo(.84375f).Within(1e-5));
            Assert.AreEqual(1,RhythmNoteVisuals.Opacity(0,approach));
        }

        [Test] public void FadeIsMonotonicAndFrozenAtUnchangedSongTime()
        {
            float previous = 0;
            for (int frame=0;frame<=100;frame++)
            {
                double until = .6-frame*.006;
                float opacity = RhythmNoteVisuals.Opacity(until,.6);
                Assert.GreaterOrEqual(opacity,previous);
                Assert.AreEqual(opacity,RhythmNoteVisuals.Opacity(until,.6));
                previous = opacity;
            }
        }

        [Test] public void ShortApproachStillReachesOpaqueAtHitTime()
        {
            Assert.AreEqual(0,RhythmNoteVisuals.Opacity(.05,.05));
            Assert.That(RhythmNoteVisuals.Opacity(.025,.05),Is.EqualTo(.5f).Within(1e-5));
            Assert.AreEqual(1,RhythmNoteVisuals.Opacity(0,.05));
        }

        [Test] public void NoteMaterialUsesAlphaBlendingWithoutDepthWrites()
        {
            var source = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            var material = RhythmNoteVisuals.TransparentMaterial(source);
            try
            {
                Assert.IsTrue(material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"));
                Assert.AreEqual(1,material.GetFloat("_Surface"));
                Assert.AreEqual(0,material.GetFloat("_ZWrite"));
                Assert.AreEqual((float)UnityEngine.Rendering.BlendMode.SrcAlpha,material.GetFloat("_SrcBlend"));
                Assert.AreEqual((float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha,material.GetFloat("_DstBlend"));
            }
            finally { UnityEngine.Object.DestroyImmediate(source); UnityEngine.Object.DestroyImmediate(material); }
        }

        [Test] public void TapAndFlickColoursAreIndependentOfHand()
        {
            var blue=new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            var red=new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            try
            {
                foreach(bool right in new[]{false,true})
                {
                    var note=new Beatmap.Note{RightHand=right};
                    Assert.AreSame(blue,RhythmNoteVisuals.MaterialFor(note,blue,red));
                    note.Swing=0;Assert.AreSame(red,RhythmNoteVisuals.MaterialFor(note,blue,red));
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(blue);UnityEngine.Object.DestroyImmediate(red); }
        }

        [TestCase(0)] [TestCase(90)] [TestCase(-90)] [TestCase(180)]
        public void FlickGlyphDirectionMatchesJudgeIncludingRotatedRoute(float angle)
        {
            var m=Parse("[{\"t\":1,\"x\":25,\"y\":20,\"swing\":"+angle+"}]","[{\"t\":0,\"w\":45},{\"t\":2}]");
            var n=m.Notes[0];var rotation=RhythmNoteVisuals.Rotation(m,n,n.Beat,.7f);
            Assert.Greater(Vector3.Dot(rotation*Vector3.up,m.WorldSwingDirection(n)),.9999f);
            var outline=RhythmNoteVisuals.Outline(true);
            Assert.AreEqual(6,outline.Length);Assert.That(outline[3].y,Is.EqualTo(.12f));
        }

        [Test] public void TapOutlineIsCircularAndContainsNoDirectionTip()
        {
            var points=RhythmNoteVisuals.Outline(false);Assert.AreEqual(64,points.Length);
            foreach(var p in points)Assert.That(p.magnitude,Is.EqualTo(.1f).Within(1e-6));
        }

        [Test] public void EntireOvoScoresUsingWorldHandsAndAuthoredSwingDirections()
        {
            string folder=Path.Combine(Application.dataPath,"Freeman/Content/Kaiteitan");
            var m=Beatmap.Parse(File.ReadAllText(folder+"/index.json"),File.ReadAllText(folder+"/ovo.json"));
            var judge=new RhythmJudge(m,.7f);
            for(int frame=0;frame<1900;frame++)
            {
                double seconds=frame*.01,beat=m.SecondsToBeat(seconds); var hands=new[]{Off,Off};
                for(int h=0;h<2;h++)
                {
                    int index=Array.FindIndex(m.Notes,n=>n.RightHand==(h==1)&&n.Beat<=beat&&n.EndBeat>beat&&judge.States[Array.IndexOf(m.Notes,n)]==NoteState.Holding);
                    if(index<0) index=Array.FindIndex(m.Notes,n=>n.RightHand==(h==1)&&Math.Abs(m.BeatToSeconds(n.Beat)-seconds)<.006&&judge.States[Array.IndexOf(m.Notes,n)]==NoteState.Pending);
                    if(index<0)continue;
                    var note=m.Notes[index]; var p=m.WorldPosition(note,beat,.7f);
                    hands[h]=!note.Swing.HasValue && note.Hold.Length<=1
                        ? TapApproach(m.WorldPosition(note,note.Beat,.7f))
                        : new HandSample(true,p,p-m.WorldSwingDirection(note)*.03f,.01f,true);
                }
                judge.Step(seconds,hands[0],hands[1]);
            }
            Assert.AreEqual(75,judge.Perfect); Assert.AreEqual(7,judge.HoldsCompleted);
            Assert.AreEqual(0,judge.Misses); Assert.AreEqual(0,judge.HoldsBroken); Assert.AreEqual(78500,judge.Score);
        }
    }
}
