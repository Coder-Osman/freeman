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
        internal static HandSample TapAt(Vector3 target) =>
            new HandSample(true, target, target - Vector3.up * .02f, .02f);
        static HandSample TapApproach(Vector3 target)
        {
            const float speed = 1.2f;
            Vector3 direction = Vector3.forward;
            Vector3 position = target - direction * speed * RhythmJudge.DefaultTapPredictionSeconds;
            return new HandSample(true, position, position - direction * speed * .02f, .02f, true);
        }
        static HandSample Off => new HandSample(false, Vector3.zero, Vector3.zero, .02f);

        [Test]
        public void HandVelocityAverageSuppressesFrameToFrameTrackingJitter()
        {
            var average = new HandVelocityAverage();
            average.Add(0, Vector3.zero, false);
            average.Add(.01, Vector3.right * .003f, true);
            average.Add(.02, Vector3.left * .003f, true);
            average.Add(.03, Vector3.right * .003f, true);
            average.Add(.04, Vector3.left * .003f, true);
            Vector3 filtered = average.Add(.05, Vector3.zero, true);

            Assert.That(.003f / .01f, Is.GreaterThan(RhythmJudge.MinimumTapPredictionSpeed));
            Assert.That(filtered.magnitude, Is.LessThan(RhythmJudge.MinimumTapPredictionSpeed));
        }

        [Test]
        public void HandVelocityAverageIsTimeWeightedAcrossVariableFrameIntervals()
        {
            var average = new HandVelocityAverage();
            average.Add(0, Vector3.zero, false);
            average.Add(.007, Vector3.forward * .007f, true);
            average.Add(.019, Vector3.forward * .019f, true);
            average.Add(.033, Vector3.forward * .033f, true);
            Vector3 velocity = average.Add(.04, Vector3.forward * .04f, true);

            Assert.That(velocity.x, Is.EqualTo(0).Within(.00001f));
            Assert.That(velocity.y, Is.EqualTo(0).Within(.00001f));
            Assert.That(velocity.z, Is.EqualTo(1).Within(.0001f));
        }

        [Test]
        public void HandVelocityAverageTracksDirectionChangeInsideWindow()
        {
            var average = new HandVelocityAverage();
            average.Add(0, Vector3.zero, false);
            average.Add(.02, Vector3.right * .02f, true);
            average.Add(.04, Vector3.zero, true);
            Vector3 velocity = average.Add(.05, Vector3.left * .01f, true);

            Assert.That(velocity.x, Is.EqualTo(-.5f).Within(.0001f));
        }

        [Test]
        public void HandVelocityAverageResetsAcrossTrackingGaps()
        {
            var average = new HandVelocityAverage();
            average.Add(0, Vector3.zero, false);
            average.Add(.02, Vector3.right * .02f, true);
            Assert.AreEqual(Vector3.zero, average.Add(.2, Vector3.right * 10, true));
            Assert.That(average.Add(.21, Vector3.right * 10.01f, true).x, Is.EqualTo(1).Within(.001f));
            Assert.AreEqual(Vector3.zero, average.Add(.22, Vector3.zero, false));
            Assert.That(average.Add(.23, Vector3.forward * .01f, true).z, Is.EqualTo(1).Within(.001f));
        }

        [Test]
        public void HandSampleCanCarryTheFilteredVelocityWithoutChangingItsPositionSegment()
        {
            var hand = new HandSample(true, Vector3.right, Vector3.zero, .01f, Vector3.forward * 2, true);

            Assert.AreEqual(Vector3.forward * 2, hand.Velocity);
            Assert.AreEqual(Vector3.right, hand.Position);
            Assert.AreEqual(Vector3.zero, hand.Previous);
        }

        [Test] public void AutoplayCatchesUpInBeatOrderWithoutHandsOrDuplicateHits()
        {
            var map=Parse("[{\"t\":0,\"x\":0,\"y\":0,\"hold\":[{\"t\":2,\"x\":1,\"y\":0}]},{\"t\":0,\"x\":0,\"y\":0,\"swing\":90},{\"t\":2,\"x\":0,\"y\":0}]");
            var judge=new RhythmJudge(map,.7f);
            Assert.AreEqual(3500, judge.MaxScore);
            Assert.AreEqual("0.00%", judge.Result.PercentText);
            Assert.AreEqual("100.00%", judge.LiveResult.PercentText);
            var events=new System.Collections.Generic.List<(int,Judgement,double)>();
            judge.Judged+=(index,result)=>events.Add((index,result,judge.JudgementSeconds));
            judge.StepAutoplay(.379); Assert.IsEmpty(events);
            judge.StepAutoplay(.38);
            Assert.AreEqual("28.57%", judge.Result.PercentText, "The hold earns its points only on completion.");
            Assert.AreEqual("100.00%", judge.LiveResult.PercentText, "Active holds keep their potential points.");
            judge.StepAutoplay(2); judge.StepAutoplay(2); judge.StepAutoplay(1);
            CollectionAssert.AreEqual(new[]{(0,Judgement.HoldStart,.38),(1,Judgement.Perfect,.38),
                (0,Judgement.HoldComplete,.88),(2,Judgement.Perfect,.88)},events);
            Assert.AreEqual(3500,judge.Score); Assert.AreEqual(1,judge.HoldsCompleted);
            Assert.IsTrue(judge.Path(0).Flicks.Complete);
            Assert.AreEqual(1,judge.HoldPerfect); Assert.AreEqual(1,judge.FlickPerfect); Assert.AreEqual(1,judge.TapPerfect);
            Assert.AreEqual(0,judge.HoldGood+judge.FlickGood+judge.TapGood);
            var manual=new RhythmJudge(map,.7f); manual.Step(2,Off,Off);
            Assert.AreEqual("0.00%", manual.LiveResult.PercentText);
            Assert.AreEqual(3,manual.Misses); Assert.Zero(manual.Perfect);
            Assert.AreEqual(1,manual.HoldMiss); Assert.AreEqual(1,manual.FlickMiss); Assert.AreEqual(1,manual.TapMiss);
        }

        [Test] public void OuterWindowCountsFlickAsPerfectAndTapAsGoodButDoesNotAwardABrokenHold()
        {
            var map = Parse("[{\"t\":0,\"x\":0,\"y\":0},{\"t\":4,\"x\":0,\"y\":0,\"swing\":90},{\"t\":8,\"x\":0,\"y\":0,\"swing\":90,\"hold\":[{\"t\":12,\"x\":0,\"y\":0}]}]");
            var judge = new RhythmJudge(map, .7f);
            foreach (var note in map.Notes)
            {
                var target = map.WorldPosition(note, note.Beat, .7f);
                var hand = note.Swing.HasValue
                    ? new HandSample(true, target, target - map.WorldSwingDirection(note) * .03f, .02f)
                    : TapApproach(target);
                judge.Step(map.BeatToSeconds(note.Beat) + .10, hand, Off);
            }
            Assert.AreEqual("88.57%", judge.LiveResult.PercentText, "Only the Good has cost points so far.");
            judge.Step(map.BeatToSeconds(map.EndBeat) + 1, Off, Off);
            Assert.AreEqual(judge.Result, judge.LiveResult);
            Assert.AreEqual(1, judge.TapGood);
            Assert.AreEqual(1, judge.FlickPerfect);
            Assert.Zero(judge.FlickGood);
            Assert.Zero(judge.HoldGood);
            Assert.AreEqual(1, judge.HoldsBroken);
            Assert.AreEqual(1, judge.HoldMiss);
            Assert.AreEqual(1, judge.Misses);
            Assert.AreEqual(1, judge.Perfect);
            Assert.AreEqual(1, judge.Good);
            Assert.AreEqual(1600, judge.Score);
            Assert.AreEqual("45.71%", judge.Result.PercentText);
            Assert.AreEqual("D", judge.Result.Grade);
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

        [TestCase(.4f, .7f)]
        [TestCase(.4f, 1f)]
        [TestCase(.7f, .4f)]
        public void GuideUsesChartUnitsForSpacingWidthAndSpeedAcrossStops(float stride, float reach)
        {
            var map = Parse("[{\"t\":10,\"x\":0,\"y\":0}]",
                "[{\"t\":0,\"v\":1},{\"t\":1.1,\"v\":0},{\"t\":3,\"v\":1},{\"t\":4}]");
            var guide = new GuideMarkers(map, stride, reach);
            foreach (int side in new[] { -1, 1 })
            {
                var marks = guide.Marks.Where(m => m.Side == side).ToArray();
                Assert.That(marks.Length, Is.EqualTo(9));
                for (int i = 0; i < marks.Length; i++)
                {
                    Assert.That(marks[i].Position.x, Is.EqualTo(side * 1.2f * stride).Within(.0001f));
                    Assert.That(marks[i].Position.z, Is.EqualTo(.25f * stride * i).Within(.0001f));
                    Assert.That(marks[i].Forward, Is.EqualTo(Vector3.forward));
                    Assert.That(marks[i].Speed, Is.EqualTo(1));
                }
            }
            foreach (double beat in new[] { 1.5, 3.9, 1.5 })
            {
                double now = map.BeatToSeconds(beat);
                Assert.That(guide.FirstAfter(now), Is.EqualTo(guide.Marks.Count(m => m.Seconds <= now)));
            }
        }

        [TestCase(90, -1)]
        [TestCase(-90, 1)]
        public void GuidePivotsOnlyOnTheOuterSideEvenWithZeroStep(int turn, int side)
        {
            var map = Parse("[{\"t\":4,\"x\":0,\"y\":0}]",
                $"[{{\"t\":0,\"v\":1}},{{\"t\":1,\"v\":0,\"w\":{turn}}},{{\"t\":2,\"w\":0}},{{\"t\":4}}]");
            var marks = new GuideMarkers(map, 0, .7f).Marks;
            Assert.That(marks.Count, Is.EqualTo(8));
            foreach (var m in marks)
            {
                Assert.That(m.Side, Is.EqualTo(side));
                Assert.That(m.Position.magnitude, Is.EqualTo(.84f).Within(1e-5));
                Assert.That(Vector3.Dot(m.Forward, m.Position), Is.Zero.Within(1e-5));
                Assert.That(map.SecondsToBeat(m.Seconds), Is.InRange(1d, 2d));
            }
        }

        [Test]
        public void GuideOmitsBackwardEdgesAndRetainsTheWebAccelerationPhase()
        {
            var map = Parse("[{\"t\":5,\"x\":0,\"y\":0}]",
                "[{\"t\":0,\"w\":30},{\"t\":2,\"v\":2,\"a\":true},{\"t\":3,\"v\":0},{\"t\":5}]");
            var marks = new GuideMarkers(map, 1, 1).Marks;
            double offset = 1.2 * Math.PI / 6;
            var inside = marks.Where(m => m.Side == 1).ToArray();
            var outside = marks.Where(m => m.Side == -1).ToArray();
            Assert.That(outside.Length, Is.GreaterThan(inside.Length));
            Assert.That(map.SecondsToBeat(inside.First().Seconds), Is.EqualTo(2 * offset).Within(.0001));
            Assert.That(map.SecondsToBeat(inside[1].Seconds), Is.EqualTo(offset + Math.Sqrt(offset * offset + .5)).Within(.0001));
            Assert.That(inside.All(m => map.SecondsToBeat(m.Seconds) < 3), Is.True);
            Assert.That(outside.Any(m => map.SecondsToBeat(m.Seconds) >= 3), Is.True);
            var backwards = Parse("[{\"t\":3,\"x\":0,\"y\":0}]", "[{\"t\":0,\"v\":-1},{\"t\":3}]");
            Assert.IsEmpty(new GuideMarkers(backwards, 1, 1).Marks);
        }

        [Test]
        public void WorkshopArrowsFollowClippedSidewaysMovementThenRotateAtThePivot()
        {
            var sphere = new WorkshopSphere(1.65f, .8f);
            sphere.Set(0, Vector3.zero, 0);
            sphere.Set(3, Vector3.right * 3, 0);
            sphere.Set(4, Vector3.right * 3, -90);
            var map = Beatmap.ForWorkshop("Test", 2, 3.8, Array.Empty<Beatmap.Note>(), default, sphere);
            var marks = new GuideMarkers(map, 0, .7f).Marks;
            Assert.That(marks[0].Seconds, Is.Zero);
            Assert.That(marks[0].Position.x, Is.EqualTo(2).Within(.0001f));
            Assert.That(marks.Where(m => m.Seconds < 1).All(m => m.Forward == Vector3.right &&
                Mathf.Abs(m.Position.z + m.Side * .96f) < .0001f), Is.True);
            Assert.That(marks.Last().Seconds, Is.InRange(1d, 1.8d));
            Assert.That(marks.Where(m => m.Seconds >= 1).All(m => m.Side == 1), Is.True);
        }

        [TestCase(.5)]
        [TestCase(1)]
        [TestCase(3)]
        public void SideMarksFadeBeforeReachingThePlayer(double speed)
        {
            double lead = .6 / speed;
            Assert.That(GuideMarkers.LeadSeconds(lead), Is.EqualTo(2 * lead));
            Assert.That(GuideMarkers.Fade(2 * lead, lead), Is.Zero);
            Assert.That(GuideMarkers.Fade(1.5 * lead, lead), Is.EqualTo(.5f).Within(.0001f));
            Assert.That(GuideMarkers.Fade(.5 * lead, lead), Is.EqualTo(1));
            Assert.That(GuideMarkers.Fade(.25 * lead, lead), Is.Zero);
        }

        [Test] public void NonIncreasingHoldIsRejected()
        { Assert.Throws<FormatException>(() => Single(",\"hold\":[{\"t\":0,\"x\":0,\"y\":0}]")); }

        [TestCase(true, false)] [TestCase(false, true)]
        public void UntrackedGestureCannotScore(bool chartRight, bool playRight)
        {
            var map = Single();
            map.Notes[0].RightHand = chartRight;
            var judge = new RhythmJudge(map, .7f);
            var approach = TapApproach(Vector3.forward * .7f);
            var untracked = new HandSample(false, approach.Position, approach.Previous, approach.DeltaSeconds, true);
            judge.Step(.38, playRight ? Off : untracked, playRight ? untracked : Off);
            Assert.AreEqual(0, judge.Score);
        }

        [TestCase(true, false)] [TestCase(false, false)]
        [TestCase(true, true)] [TestCase(false, true)]
        public void OppositeHandCanHitTapOrFlick(bool chartRight, bool flick)
        {
            var map = Single(flick ? ",\"swing\":0" : "");
            map.Notes[0].RightHand = chartRight;
            var judge = new RhythmJudge(map, .7f);
            var target = map.WorldPosition(map.Notes[0], 0, .7f);
            var hand = flick ? new HandSample(true, target, target - Vector3.up * .05f, .02f) : TapApproach(target);
            judge.Step(.38, chartRight ? hand : Off, chartRight ? Off : hand);
            Assert.AreEqual(1, judge.Perfect);
            Assert.AreEqual(!chartRight, judge.LastContactWasRight(0));
            Assert.AreEqual(chartRight, map.Notes[0].RightHand);
        }

        [Test] public void TwoHandsOnOneNoteScoreOnce()
        {
            var judge = new RhythmJudge(Single(), .7f);
            var hand = TapApproach(Vector3.forward * .7f);
            judge.Step(.38, hand, hand);
            Assert.AreEqual(1, judge.Perfect);
            Assert.AreEqual(1, judge.Combo);
        }

        [TestCase(true)] [TestCase(false)]
        public void OverlappingChordLeavesSharedNoteForHandWithNoOtherTarget(bool swap)
        {
            var map = Parse("[{\"t\":0,\"x\":0,\"y\":0},{\"t\":0,\"x\":10,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f);
            var target = map.WorldPosition(map.Notes[0], 0, .7f);
            var flexible = TapApproach(target);
            var sharedOnly = TapApproach(target - Vector3.right * .1f);
            judge.Step(.38, swap ? flexible : sharedOnly, swap ? sharedOnly : flexible);
            Assert.AreEqual(2, judge.Perfect);
            Assert.AreEqual(swap, judge.LastContactWasRight(0));
            Assert.AreEqual(!swap, judge.LastContactWasRight(1));
        }

        [TestCase(false)] [TestCase(true)]
        public void MixedHitOneHandTakesOnlyOneTapAlongsideFlick(bool right)
        {
            var map = Parse("[{\"t\":0,\"x\":5,\"y\":0},{\"t\":0,\"x\":0,\"y\":0}," +
                "{\"t\":0,\"x\":0,\"y\":0,\"swing\":0},{\"t\":0,\"x\":0,\"y\":0,\"swing\":180}]");
            var judge = new RhythmJudge(map, .7f);
            var p = Vector3.forward * .7f;
            var up = new HandSample(true, p, p - Vector3.up * .02f, .02f);
            judge.Step(.38, right ? Off : up, right ? up : Off);

            CollectionAssert.AreEqual(new[] { NoteState.Pending, NoteState.Hit, NoteState.Hit, NoteState.Pending }, judge.States);
            Assert.AreEqual(right, judge.LastContactWasRight(1));
            Assert.AreEqual(right, judge.LastContactWasRight(2));
            Assert.AreEqual(1, judge.TapPerfect);
            Assert.AreEqual(1, judge.FlickPerfect);
            Assert.AreEqual(2, judge.Combo);
            Assert.AreEqual(2000, judge.Score);
        }

        [Test] public void MixedHitBothHandsCanShareAChordWithoutDuplicatingFlick()
        {
            var map = Parse("[{\"t\":0,\"x\":0,\"y\":0},{\"t\":0,\"x\":10,\"y\":0},{\"t\":0,\"x\":0,\"y\":0,\"swing\":0}]");
            var judge = new RhythmJudge(map, .7f);
            var p = Vector3.forward * .7f;
            HandSample Up(Vector3 point) => new HandSample(true, point, point - Vector3.up * .02f, .02f);
            var left = Up(p - Vector3.right * .1f);
            var right = Up(p);
            judge.Step(.38, left, right);
            Assert.AreEqual(3000, judge.Score);
            judge.Step(.39, left, right);

            Assert.AreEqual(2, judge.TapPerfect);
            Assert.AreEqual(1, judge.FlickPerfect);
            Assert.AreEqual(3000, judge.Score);
            Assert.IsFalse(judge.LastContactWasRight(0));
            Assert.IsTrue(judge.LastContactWasRight(1));
            Assert.IsTrue(judge.LastContactWasRight(2));
        }

        [TestCase(false)] [TestCase(true)]
        public void MixedHitEveryEligibleFlickScoresOnceAlongsideClosestTap(bool bothHands)
        {
            // An exact spatial match on the earlier Tap must lose to the on-beat Tap.
            var map = Parse("[{\"t\":-0.2,\"x\":0,\"y\":0},{\"t\":0,\"x\":7,\"y\":0}," +
                "{\"t\":0,\"x\":-20,\"y\":0,\"swing\":0},{\"t\":0,\"x\":20,\"y\":0,\"swing\":0}," +
                "{\"t\":0,\"x\":50,\"y\":0,\"swing\":0},{\"t\":0.2,\"x\":0,\"y\":0,\"swing\":0}]");
            var judge = new RhythmJudge(map, .7f);
            var p = Vector3.forward * .7f;
            var up = new HandSample(true, p, p - Vector3.up * .02f, .02f);
            judge.Step(.38, up, bothHands ? up : Off);
            Assert.AreEqual(2, judge.FlickPerfect);
            Assert.AreEqual(bothHands ? 2 : 1, judge.TapPerfect);
            Assert.AreEqual(NoteState.Hit, judge.States[1], "Prefer the on-beat Tap over the spatially nearer past one");
            Assert.AreEqual(bothHands ? NoteState.Hit : NoteState.Pending, judge.States[0]);
            Assert.AreEqual(NoteState.Pending, judge.States[4], "Out of range");
            Assert.AreEqual(NoteState.Pending, judge.States[5], "Early sample waits for a better one");
            judge.Step(.49, Off, Off);
            Assert.AreEqual(3, judge.FlickPerfect);
            Assert.AreEqual(1, judge.FlickMiss);
            Assert.AreEqual(bothHands ? 5000 : 4000, judge.Score);
        }

        [Test] public void MixedHitMovingHoldHeadDoesNotReplaceTapOrFlick()
        {
            var map = Parse("[{\"t\":0,\"x\":0,\"y\":0,\"hold\":[{\"t\":4,\"x\":80,\"y\":0}]}," +
                "{\"t\":0,\"x\":0,\"y\":0},{\"t\":0,\"x\":0,\"y\":0,\"swing\":0}]");
            var judge = new RhythmJudge(map, .7f);
            var p = Vector3.forward * .7f;
            judge.Step(.38, new HandSample(true, p, p - Vector3.up * .02f, .02f), Off);
            CollectionAssert.AreEqual(new[] { NoteState.Holding, NoteState.Hit, NoteState.Hit }, judge.States);
            Assert.AreEqual(3, judge.Path(0).Flicks.Consumed);
            Assert.AreEqual(3, judge.Combo);
            Assert.AreEqual(2000, judge.Score);
        }

        [TestCase(.05f)] [TestCase(.40f)]
        public void MixedHitGekkouDownstrokeUsesFlickBoxRegardlessOfHoldRadius(float radius)
        {
            string folder = Path.Combine(Application.dataPath, "Freeman/Resources/FreemanSongs/Gekkou");
            var map = Beatmap.Parse(File.ReadAllText(Path.Combine(folder, "index.json")),
                File.ReadAllText(Path.Combine(folder, "freedom.json")));
            var judge = new RhythmJudge(map, .7f, flickHitRadius: radius);
            int tap = Array.FindIndex(map.Notes, note => note.Beat == 392.5);
            int flick = Array.FindIndex(map.Notes, note => note.Beat == 393);
            var center = map.WorldPosition(map.Notes[tap], 392.5, .7f);
            var previous = center;
            var velocity = new HandVelocityAverage();
            var results = new System.Collections.Generic.List<(int, Judgement)>();
            judge.Judged += (index, result) =>
            {
                if (index == tap || index == flick) results.Add((index, result));
            };
            // Start a 1.5 m/s downstroke 70 ms after the Tap, replayed at 90 Hz.
            for (int frame = -28; frame < 38; frame++)
            {
                double time = map.BeatToSeconds(392.5) + .07 + frame / 90d;
                var point = center + Vector3.down * (1.5f * Mathf.Clamp(frame, 0, 8) / 90f);
                var speed = velocity.Add(time, point, frame != -28);
                judge.Step(time, new HandSample(true, point, previous, 1f / 90, speed), Off);
                previous = point;
            }
            // The downstroke at the Tap is about 34 cm lateral to the next Flick.
            CollectionAssert.AreEqual(new[] { (tap, Judgement.Good), (flick, Judgement.Miss) }, results);
        }

        [Test] public void StationaryUnpressedHandDoesNotAutoPlay()
        { var j = new RhythmJudge(Single(), .7f); j.Step(.38, At(Vector3.forward * .7f, false), Off); Assert.AreEqual(0, j.Score); }

        [TestCase(0, 1000)] [TestCase(.09, 600)]
        public void TimingGradesAndDuplicateFrames(double offset, int expected)
        {
            var j = new RhythmJudge(Single(), .7f); j.Step(.38 + offset, TapApproach(Vector3.forward * .7f), Off);
            j.Step(.40 + offset, TapApproach(Vector3.forward * .7f), Off); Assert.AreEqual(expected, j.Score); Assert.AreEqual(1, j.Combo);
        }

        [TestCase(-.100, 600, 1000, 0)] [TestCase(.100, 600, 1000, 0)]
        [TestCase(-.066, 600, 1000, 0)] [TestCase(.066, 600, 1000, 0)]
        [TestCase(-.065, 1000, 1000, 0)] [TestCase(.065, 1000, 1000, 0)]
        [TestCase(-.101, 0, 0, 1)] [TestCase(.101, 0, 0, 1)]
        public void NoteHeadTimingBoundaries(double offset, int tapScore, int flickScore, int expectedMisses)
        {
            foreach (string extra in new[] { "", ",\"swing\":0", ",\"hold\":[{\"t\":4,\"x\":0,\"y\":0}]" })
            {
                var map = Single(extra);
                var judge = new RhythmJudge(map, .7f);
                double beatTime = map.BeatToSeconds(0);
                var target = map.WorldPosition(map.Notes[0], 0, .7f);
                var hand = new HandSample(true, target, target - Vector3.up * .03f, .02f);
                judge.Step(beatTime + offset, hand, Off);
                judge.Step(beatTime + .101, Off, Off);
                bool hold = map.Notes[0].Hold.Length > 1;
                Assert.AreEqual(hold ? 0 : map.Notes[0].Swing.HasValue ? flickScore : tapScore, judge.Score, extra);
                if (hold) Assert.AreEqual(expectedMisses == 0 ? NoteState.Holding : NoteState.Miss, judge.States[0]);
                Assert.AreEqual(expectedMisses, judge.Misses, extra);
            }
        }

        [TestCase(-.045, -.005, .006)]
        [TestCase(-.1, -.005, .006)]
        [TestCase(-.045, .02, .02)]
        public void ClosestTapWinsEvenAfterAnEarlierPerfect(double firstOffset, double bestOffset, double lockOffset)
        {
            var map = Single();
            var judge = new RhythmJudge(map, .7f);
            double beatTime = map.BeatToSeconds(0);
            var hand = TapApproach(Vector3.forward * .7f);
            var events = new System.Collections.Generic.List<(Judgement Result, double Seconds, bool Right)>();
            judge.Judged += (index, result) => events.Add((result, judge.JudgementSeconds, judge.LastContactWasRight(index)));
            judge.Step(beatTime + firstOffset, hand, Off);
            Assert.IsEmpty(events);
            Assert.AreEqual(NoteState.Pending, judge.States[0]);
            judge.Step(beatTime + bestOffset, Off, hand);
            if (bestOffset < 0)
            {
                judge.Step(beatTime, Off, Off);
                Assert.IsEmpty(events);
                Assert.AreEqual(0, judge.Score);
                judge.Step(beatTime + lockOffset, hand, Off);
            }
            CollectionAssert.AreEqual(new[] { (Judgement.Perfect, beatTime + bestOffset, true) }, events);
            Assert.AreEqual(1000, judge.Score);
            judge.Step(beatTime + .20, hand, hand);
            Assert.AreEqual(1, events.Count);
        }

        [Test] public void EquidistantFlickKeepsEarlierHandAndTime()
        {
            var map = Single(",\"swing\":0");
            var judge = new RhythmJudge(map, .7f);
            double beatTime = map.BeatToSeconds(0);
            var target = map.WorldPosition(map.Notes[0], 0, .7f);
            var hand = new HandSample(true, target, target - Vector3.up * .03f, .02f);
            judge.Step(beatTime - .05, hand, Off);
            Assert.AreEqual(0, judge.Score);
            judge.Step(beatTime + .05, Off, hand);
            Assert.AreEqual(1000, judge.Score);
            Assert.That(judge.JudgementSeconds, Is.EqualTo(beatTime - .05).Within(1e-9));
            Assert.IsFalse(judge.LastContactWasRight(0));
        }

        [Test] public void BestEarlyGoodSurvivesFrameStallPastTheWindow()
        {
            var map = Single();
            var judge = new RhythmJudge(map, .7f);
            double beatTime = map.BeatToSeconds(0);
            var hand = TapApproach(Vector3.forward * .7f);
            judge.Step(beatTime - .10, hand, Off);
            judge.Step(beatTime - .09, Off, hand);
            Assert.AreEqual(0, judge.Score);
            judge.Step(beatTime + .15, Off, Off);
            Assert.AreEqual(1, judge.Good);
            Assert.AreEqual(0, judge.Misses);
            Assert.That(judge.JudgementSeconds, Is.EqualTo(beatTime - .09).Within(1e-9));
            Assert.IsTrue(judge.LastContactWasRight(0));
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

        [TestCase(false)]
        [TestCase(true)]
        public void MissingOrInvalidHeadNeverUnlocksTheMovingHold(bool directional)
        {
            var map = Single((directional ? ",\"swing\":0" : "") + ",\"hold\":[{\"t\":4,\"x\":80,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f, approachSeconds: 2);
            var chain = judge.Path(0).Flicks;
            var head = chain.Center(0);
            double start = map.BeatToSeconds(0);
            judge.Step(start - .06, At(head, false), Off);
            judge.Step(start - .04, Off, At(head, true));
            // Wrong Flick direction, or a Tap 20 cm off-axis inside the body sphere.
            var point = directional ? head : head + Vector3.right * .2f;
            judge.Step(start, new HandSample(true, point, point + Vector3.up * .02f, .02f), Off);
            judge.Step(start + .06, At(chain.Center(3), false), Off);
            Assert.AreEqual(NoteState.Pending, judge.States[0]);
            Assert.Zero(chain.Consumed);
            Assert.AreEqual(start, judge.HoldFrontier(0));
            judge.Step(start + .11, TapAt(head), Off);
            for (int i = 1; i < chain.Count; i++)
                judge.Step(start + .12 + i * .01, At(chain.Center(i), false), Off);
            Assert.AreEqual(NoteState.Miss, judge.States[0]);
            Assert.Zero(chain.Consumed);
            Assert.Zero(judge.Score);
            Assert.Zero(judge.Combo);
            Assert.AreEqual(1, judge.HoldMiss);
            Assert.Zero(judge.HoldsBroken);
        }

        [TestCase(0f, false)]
        [TestCase(.25f, true)]
        public void MovingHoldTapHeadUsesTheConfiguredTapPrediction(float prediction, bool valid)
        {
            var map = Single(",\"hold\":[{\"t\":4,\"x\":80,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f, tapPredictionSeconds: prediction);
            var chain = judge.Path(0).Flicks;
            judge.Step(map.BeatToSeconds(0), TapApproach(chain.Center(0)), Off);
            Assert.AreEqual(valid ? NoteState.Holding : NoteState.Pending, judge.States[0]);
            Assert.AreEqual(valid ? 3 : 0, chain.Consumed);
            Assert.AreEqual(valid, chain.Struck(0));
            Assert.IsFalse(chain.Struck(1));
        }

        [Test] public void MovingHoldFlickRequiresValidDirectionBeforeTracingEvenOnTheSameStroke()
        {
            var map = Single(",\"swing\":0,\"hold\":[{\"t\":4,\"x\":80,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f, approachSeconds: 2);
            var chain = judge.Path(0).Flicks;
            var head = chain.Center(0);
            double start = map.BeatToSeconds(0);
            judge.Step(start - .05, new HandSample(true, chain.Center(4), head, .02f), Off);
            Assert.Zero(chain.Consumed);
            judge.Step(start, Off, TapAt(head));
            Assert.AreEqual(NoteState.Holding, judge.States[0]);
            Assert.AreEqual(3, chain.Consumed);
            Assert.IsTrue(judge.LastContactWasRight(0));
            Assert.AreEqual(1, judge.Combo);
        }

        [Test] public void CreditedTailRemainsPlayableWithoutAnotherScoreComboOrImpulse()
        {
            var map = Single(",\"hold\":[{\"t\":4,\"x\":8,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f, flickHitRadius: .4f, approachSeconds: 2);
            var chain = judge.Path(0).Flicks;
            Assert.AreEqual(3, chain.Count);
            var events = new System.Collections.Generic.List<Judgement>();
            judge.Judged += (_, result) => events.Add(result);
            double start = map.BeatToSeconds(0);
            judge.Step(start, TapAt(chain.Center(0)), Off);
            Assert.AreEqual(NoteState.Hit, judge.States[0]);
            Assert.IsTrue(chain.Complete);
            Assert.IsFalse(chain.Cleared);
            double visible = judge.HoldFrontier(0);
            judge.Step(start + .02, Off, At(chain.Center(1), false));
            Assert.IsTrue(chain.Struck(1));
            Assert.Greater(judge.HoldFrontier(0), visible);
            Assert.Less(judge.HoldFrontier(0), judge.Path(0).End);
            judge.Step(start + .04, Off, At(chain.Center(2), false));
            Assert.IsTrue(chain.Cleared);
            Assert.AreEqual(judge.Path(0).End, judge.HoldFrontier(0));
            Assert.AreEqual(1, judge.HoldPerfect);
            Assert.AreEqual(1, judge.Combo);
            Assert.AreEqual(1500, judge.Score);
            Assert.IsFalse(judge.LastContactWasRight(0));
            Assert.IsFalse(judge.LeftOnHold || judge.RightOnHold);
            CollectionAssert.AreEqual(new[] { Judgement.HoldStart, Judgement.HoldComplete }, events);
        }

        [TestCase(false, false)] [TestCase(true, false)]
        [TestCase(false, true)] [TestCase(true, true)]
        public void HoldOnlyUnlocksLaterContactsInStrokeOrderAcrossHands(bool swap, bool inOrder)
        {
            // Straight along +Z. The far stroke cannot reach the first unconsumed
            // point (#3), but can reach #6 once #3 has actually been struck.
            var map = Parse("[{\"t\":0,\"x\":0,\"y\":0,\"hold\":[{\"t\":4,\"x\":0,\"y\":0}]}]",
                "[{\"t\":0,\"v\":1},{\"t\":8}]");
            var judge = new RhythmJudge(map, .7f, approachSeconds: 2);
            var chain = judge.Path(0).Flicks;
            double start = map.BeatToSeconds(0);
            judge.Step(start, TapAt(chain.Center(0)), Off);
            var near = chain.Center(3);
            var far = near + Vector3.forward * (.75f * judge.FlickHitRadius);
            void Cross(double dt, float frontX, float backX)
            {
                var a = At(near + Vector3.right * frontX, false);
                var b = At(far + Vector3.right * backX, false);
                judge.Step(start + dt, swap ? b : a, swap ? a : b);
            }
            Cross(.11, inOrder ? -.5f : -1.2f, inOrder ? -1.2f : -.5f);
            Assert.AreEqual(3, chain.Consumed);
            Cross(.13, inOrder ? 1.2f : .5f, inOrder ? .5f : 1.2f);
            Assert.IsTrue(chain.Struck(3));
            Assert.AreEqual(inOrder, chain.Struck(6));
            Assert.AreEqual(inOrder ? 9 : 6, chain.Consumed);
            Assert.AreEqual(inOrder ? !swap : swap, judge.LastContactWasRight(0));
        }

        [TestCase(.05f)] [TestCase(.24f)] [TestCase(.40f)] [TestCase(.50f)]
        public void HoldBodyClipsBothPolesAndKeepsTheCurvedRim(float radius)
        {
            var p = new Vector3(.4f, 1.35f, -1.2f);
            var chain = new HoldFlicks(new[] { p, p + Vector3.right }, new[] { 0d, 1d }, 1, radius);
            Assert.IsTrue(chain.TryStrike(0));
            var center = chain.Center(3);
            bool Near(float along, float across) =>
                chain.Contains(3, center + new Vector3(along, across, 0));
            float h = radius / 3;
            Assert.IsTrue(Near(h, 0));
            Assert.IsTrue(Near(-h, 0));
            Assert.IsFalse(Near(h + .001f, 0));
            Assert.IsFalse(Near(-h - .001f, 0));
            Assert.IsTrue(Near(0, radius - .001f));
            Assert.IsFalse(Near(0, radius + .001f));
            Assert.IsTrue(Near(h, .94f * radius));
            Assert.IsFalse(Near(h, .95f * radius), "The clipped volume must still be inside the sphere");
        }

        [TestCase(1, 0, 0)] [TestCase(0, 1, 0)] [TestCase(0, 0, -1)]
        [TestCase(2, -1, 3)] [TestCase(-2, 1, -3)]
        public void HoldSlabFollowsTheStrikeAxisForStaticContactHapticsAndSweeps(int x, int y, int z)
        {
            Vector3 axis = new Vector3(x, y, z).normalized;
            Vector3 across = Vector3.Cross(axis, x == 0 ? Vector3.right : Vector3.up).normalized;
            var chain = new HoldFlicks(new[] { Vector3.zero, axis }, new[] { 0d, 1d }, 1, .4f);
            chain.TryStrike(0);
            double visible = chain.RibbonStart;
            var front = chain.Center(3);
            Assert.IsTrue(chain.Contains(3, front + across * .30f));
            Assert.IsFalse(chain.Contains(3, front - axis * .16f));
            Assert.IsFalse(chain.Near(At(front + axis * .16f), 1));
            Assert.IsTrue(chain.Near(At(front + across * .30f), 1));
            // Traveling parallel to the cut planes, beyond the unlocked edge.
            var a = At(front + axis * .16f - across * .2f);
            var b = At(front + axis * .16f + across * .2f);
            chain.Touch(a, b, Off, Off, 0, .02, 1);
            Assert.AreEqual(3, chain.Consumed);
            Assert.AreEqual(visible, chain.RibbonStart);
            // Both endpoints are outside this point's slab but the stroke crosses it.
            chain.Touch(b, At(front - axis * .16f + across * .2f), Off, Off, .02, .04, 1);
            Assert.IsTrue(chain.Struck(3));
            Assert.AreEqual(6, chain.Consumed);
            Assert.Greater(chain.RibbonStart, visible);
            Assert.IsFalse(chain.Struck(4));
            Assert.IsFalse(chain.Struck(5));
        }

        [Test] public void HorizontalHoldUsesItsOwnTravelDirectionEvenWithAnUpwardFlickHead()
        {
            var map = Single(",\"swing\":0,\"hold\":[{\"t\":4,\"x\":80,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f, approachSeconds: 2);
            var chain = judge.Path(0).Flicks;
            double start = map.BeatToSeconds(0);
            judge.Step(start, TapAt(chain.Center(0)), Off);
            var front = chain.Center(3);
            var along = (front - chain.Center(1)).normalized;
            // 20 cm along the path is too far ahead of every unlocked point.
            judge.Step(start + .01, Off, At(front + along * .2f, false));
            Assert.AreEqual(3, chain.Consumed);
            Assert.IsFalse(chain.RightStruck);
            // The same offset across the path lies inside the full circular section.
            judge.Step(start + .02, Off, Off);
            judge.Step(start + .03, Off, At(front + Vector3.up * .2f, false));
            Assert.IsTrue(chain.Struck(3));
            Assert.AreEqual(6, chain.Consumed);
            Assert.IsTrue(chain.RightStruck);
        }

        [Test] public void HoldCutPlanesTurnWithThePathAndKeepTheLastDirectionAcrossPauses()
        {
            var turn = Vector3.right * .21f;
            var end = turn + Vector3.up * .15f;
            var chain = new HoldFlicks(new[] { Vector3.zero, turn, turn, end, end },
                new[] { 0d, .25, .4, .9, 1d }, .36, .24f);
            // Points at 20 cm and 24 cm are on opposite sides of a sharp corner.
            Assert.IsFalse(chain.Contains(5, chain.Center(5) + Vector3.right * .10f));
            Assert.IsTrue(chain.Contains(5, chain.Center(5) + Vector3.up * .10f));
            foreach (int i in new[] { 6, chain.Count - 1 })
            {
                Assert.IsFalse(chain.Contains(i, chain.Center(i) + Vector3.up * .10f));
                Assert.IsTrue(chain.Contains(i, chain.Center(i) + Vector3.right * .10f));
            }
        }

        [TestCase(0f, true)]
        [TestCase(89.99f, true)]
        [TestCase(90f, true)]
        [TestCase(90.01f, false)]
        [TestCase(120f, false)]
        public void HoldTurnLimitIncludesRightAnglesAndResetsNextFrame(float degrees, bool passes)
        {
            float angle = degrees * Mathf.Deg2Rad;
            var corner = Vector3.right * .09f;
            var outgoing = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            var end = corner + outgoing * .06f;
            var chain = new HoldFlicks(new[] { Vector3.zero, corner, end }, new[] { 0d, .4, 1d }, .15, .24f);
            chain.TryStrike(0);
            chain.Touch(At(Vector3.zero), At(end), Off, Off, 0, .02, 1);

            Assert.IsTrue(chain.Struck(1) && chain.Struck(2));
            Assert.AreEqual(passes, chain.Struck(3));
            Assert.AreEqual(passes, chain.Cleared);
            Assert.IsTrue(chain.Complete, "Credit from #2 still includes #3 and #4");
            if (passes) return;
            Assert.Less(chain.RibbonStart, 1);
            chain.Touch(At(end), At(corner), Off, Off, .02, .04, 1);
            chain.Touch(At(corner), At(end), Off, Off, .04, .06, 1);
            Assert.IsTrue(chain.Cleared);
        }

        [TestCase(.006f, false, true)]
        [TestCase(.020f, false, false)]
        [TestCase(.006f, true, true)]
        [TestCase(.020f, true, false)]
        public void HoldTurnLimitUsesNearestEligibleFlickAtStrokeStart(float offset, bool right, bool outgoing)
        {
            var bend = Vector3.right * .09f;
            var end = bend + new Vector3(-.5f, .8660254f, 0) * .06f;
            var chain = new HoldFlicks(new[] { Vector3.zero, bend, end }, new[] { 0d, .4, 1d }, .15, .24f);
            chain.TryStrike(0);
            // Both strokes cross the incoming #2 before the outgoing #3.
            // Only the second starts closer to #2, even though both end nearer #3.
            var start = chain.Center(3) - Vector3.up * offset - Vector3.forward * .08f;
            var from = At(start);
            var to = At(start + Vector3.up * .02f + Vector3.forward * .16f);
            chain.Touch(right ? Off : from, right ? Off : to, right ? from : Off, right ? to : Off, 0, .02, 1);
            Assert.AreEqual(!outgoing, chain.Struck(2));
            Assert.AreEqual(outgoing, chain.Struck(3));
            Assert.AreEqual(outgoing, chain.Cleared);
        }

        [Test] public void HoldTurnLimitCannotDriftThroughTwoSixtyDegreeBends()
        {
            var middle = new Vector3(.5f, .8660254f, 0);
            var a = Vector3.right * .07f;
            var b = a + middle * .04f;
            var end = b + new Vector3(-.5f, .8660254f, 0) * .04f;
            var chain = new HoldFlicks(new[] { Vector3.zero, a, b, end },
                new[] { 0d, .2, .6, 1d }, .15, .24f);
            chain.TryStrike(0);
            chain.Touch(At(Vector3.zero), At(middle * .16f), Off, Off, 0, .02, 1);
            Assert.IsTrue(chain.Struck(1) && chain.Struck(2));
            Assert.IsFalse(chain.Struck(3) || chain.Struck(4));
        }

        [TestCase(false)] [TestCase(true)]
        public void SimultaneousContactCannotUseCreditGrantedAtThatInstant(bool swap)
        {
            var chain = new HoldFlicks(new[] { Vector3.zero, Vector3.right }, new[] { 0d, 1d }, 1, .4f);
            chain.TryStrike(0);
            var front = At(chain.Center(3), false);
            var locked = At(chain.Center(3) + Vector3.right * .30f, false);
            chain.Touch(Off, swap ? locked : front, Off, swap ? front : locked, 0, .02, 1);
            Assert.AreEqual(6, chain.Consumed);
            Assert.IsTrue(chain.Struck(3));
            Assert.IsFalse(chain.Struck(6));
        }

        [Test] public void ObliqueSweepCanEnterThroughTheCapAfterItsClosestPointToTheSphere()
        {
            var chain = new HoldFlicks(new[] { Vector3.zero, Vector3.right }, new[] { 0d, 1d }, 1, .4f);
            chain.TryStrike(0);
            var center = chain.Center(3);
            var from = At(center + new Vector3(.22f, 0, -.5f), false);
            var to = At(center + new Vector3(.10f, 0, .3f), false);
            chain.Touch(from, to, Off, Off, 0, .02, 1);
            Assert.IsTrue(chain.Struck(3));
            Assert.AreEqual(6, chain.Consumed);
        }

        [Test] public void FollowingASlopeDoesNotStrikeTheFarEdgeWhileStillApproachingTheNextCenter()
        {
            var end = new Vector3(.6f, -.8f, 0);
            var chain = new HoldFlicks(new[] { Vector3.zero, end }, new[] { 0d, 1d }, 1, .4f);
            chain.TryStrike(0);
            double before = chain.RibbonStart;
            chain.Touch(At(end * .01f), At(end * .06f), Off, Off, 0, .02, 1);
            Assert.AreEqual(3, chain.Consumed);
            Assert.AreEqual(before, chain.RibbonStart);
            Assert.IsTrue(chain.Near(At(end * .06f), 1));
            chain.Touch(At(end * .06f), At(end * .08f), Off, Off, .02, .04, 1);
            Assert.IsTrue(chain.Struck(1));
            Assert.IsFalse(chain.Struck(3));
            Assert.AreEqual(4, chain.Consumed);
        }

        [Test] public void HoldFlickHeadStillUsesTheFullSphere()
        {
            var map = Single(",\"swing\":0,\"hold\":[{\"t\":4,\"x\":80,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f);
            var chain = judge.Path(0).Flicks;
            judge.Step(map.BeatToSeconds(0), TapAt(chain.Center(0) + Vector3.up * .26f), Off);
            Assert.AreEqual(NoteState.Holding, judge.States[0]);
            Assert.AreEqual(3, chain.Consumed);
            Assert.IsFalse(chain.Struck(1));
        }

        [Test] public void HoldFlicksCarrySpacingAroundCornersAndIncludeTheExactTail()
        {
            var corner = Vector3.right * .07f;
            var tail = corner + Vector3.up * .06f;
            var chain = new HoldFlicks(new[] { Vector3.zero, corner, corner, tail }, new[] { 0d, .2, .8, 1d }, .13, .24f);
            Assert.That(chain.Count, Is.EqualTo(5));
            Assert.That(chain.Center(0), Is.EqualTo(Vector3.zero));
            Assert.That(Vector3.Distance(chain.Center(1), Vector3.right * .04f), Is.LessThan(1e-6f));
            Assert.That(Vector3.Distance(chain.Center(2), corner + Vector3.up * .01f), Is.LessThan(1e-6f));
            Assert.That(Vector3.Distance(chain.Center(3), corner + Vector3.up * .05f), Is.LessThan(1e-6f));
            Assert.That(chain.Center(4), Is.EqualTo(tail));
        }

        [Test] public void OnlyLiveConsumedFlicksAndTheFirstUnconsumedOneCanStrike()
        {
            var chain = new HoldFlicks(new[] { Vector3.zero, Vector3.right * .36f }, new[] { 0d, 1d }, .36, .24f);
            Assert.AreEqual(10, chain.Count);
            Assert.IsFalse(chain.TryStrike(1));
            Assert.IsTrue(chain.TryStrike(0));
            Assert.AreEqual(3, chain.Consumed);
            Assert.That(chain.RibbonStart, Is.EqualTo(.5d / 9).Within(1e-6));
            Assert.IsFalse(chain.TryStrike(0));
            Assert.IsTrue(chain.Struck(0));
            Assert.IsFalse(chain.Struck(1));
            Assert.IsFalse(chain.TryStrike(4));
            Assert.IsTrue(chain.TryStrike(2));
            Assert.That(chain.RibbonStart, Is.EqualTo(2.5d / 9).Within(1e-6));
            Assert.AreEqual(5, chain.Consumed);
            Assert.IsFalse(chain.TryStrike(1), "A skipped, earlier contact cannot play again");
            Assert.IsFalse(chain.Struck(1), "Cleared by a later strike, not directly hit");
            Assert.AreEqual(5, chain.Consumed);
            Assert.IsFalse(chain.TryStrike(2));
            Assert.IsTrue(chain.TryStrike(5));
            Assert.AreEqual(8, chain.Consumed);
            Assert.IsFalse(chain.TryStrike(9));
            Assert.IsTrue(chain.TryStrike(8));
            Assert.AreEqual(10, chain.Consumed);
            Assert.IsTrue(chain.Complete);
            Assert.IsFalse(chain.Struck(9));
            Assert.IsFalse(chain.Cleared);
            Assert.Less(chain.RibbonStart, 1);
            Assert.IsTrue(chain.TryStrike(9));
            Assert.IsTrue(chain.Cleared);
            Assert.AreEqual(1, chain.RibbonStart);
        }

        [TestCase(.12f)] [TestCase(.25f)] [TestCase(.30f)] [TestCase(.5f)]
        public void HoldFlickSpacingAndContactUseTheConfiguredFlickRadius(float radius)
        {
            var map = Single(",\"hold\":[{\"t\":4,\"x\":80,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f, flickHitRadius: radius, holdJudgementRadius: .05f, approachSeconds: 1);
            var chain = judge.Path(0).Flicks;
            Assert.That(chain.Count, Is.EqualTo(1 + Math.Ceiling(judge.Path(0).Length * 6 / radius)));
            Assert.That(Vector3.Distance(chain.Center(0), chain.Center(1)), Is.EqualTo(radius / 6).Within(1e-5f));
            double time = map.BeatToSeconds(0);
            judge.Step(time, TapAt(chain.Center(0)), Off);
            Assert.AreEqual(3, chain.Consumed);
            var axis = (chain.Center(1) - chain.Center(0)).normalized;
            judge.Step(time + .01, Off, At(chain.Center(1) - axis * (radius / 3 + .001f), false));
            Assert.AreEqual(3, chain.Consumed);
            judge.Step(time + .02, Off, At(chain.Center(1) - axis * (radius / 3 - .001f), false));
            Assert.IsTrue(chain.Struck(1));
            Assert.AreEqual(4, chain.Consumed);
            Assert.AreEqual(0, judge.Perfect);
            Assert.AreEqual(0, judge.Score);
        }

        [Test] public void LateTouchThenCompleteGrantsExactlyOnePerfectAndNoIntermediateScore()
        {
            var map = Single(",\"hold\":[{\"t\":4,\"x\":80,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f, approachSeconds: 1);
            var chain = judge.Path(0).Flicks;
            double time = map.BeatToSeconds(0) + .09;
            judge.Step(time, TapAt(chain.Center(0)), Off);
            Assert.AreEqual(3, chain.Consumed);
            Assert.Zero(judge.HoldPerfect + judge.HoldGood + judge.HoldMiss);
            Assert.Zero(judge.Score);
            judge.Step(time + .01, Off, At(chain.Center(2), false));
            Assert.AreEqual(5, chain.Consumed);
            judge.Step(time + .02, Off, At(chain.Center(chain.Count - 1), false));
            Assert.IsTrue(chain.Complete);
            Assert.AreEqual(1, judge.HoldPerfect);
            Assert.AreEqual(1, judge.Perfect);
            Assert.AreEqual(1, judge.Combo);
            Assert.AreEqual(0, judge.Good);
            Assert.AreEqual(1500, judge.Score);
            Assert.IsTrue(judge.LastContactWasRight(0));
        }

        [Test] public void SingleRemainingFlickStaysVisibleAndIncompleteUntilContact()
        {
            var map = Single(",\"hold\":[{\"t\":4,\"x\":80,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f, approachSeconds: 2);
            var chain = judge.Path(0).Flicks;
            double time = map.BeatToSeconds(0);
            judge.Step(time, TapAt(chain.Center(0)), Off);
            for (int i = 1; i <= chain.Count - 4; i++)
                judge.Step(time + i * .01, At(chain.Center(i), false), Off);
            Assert.AreEqual(chain.Count - 1, chain.Consumed);
            Assert.Less(judge.HoldFrontier(0), judge.Path(0).End);
            Assert.Zero(judge.Perfect);
            judge.Step(time + chain.Count * .01, Off, At(chain.Center(chain.Count - 1), false));
            Assert.IsTrue(chain.Complete);
            Assert.AreEqual(1, judge.HoldPerfect);
        }

        [Test] public void FastStrokeCanCrossFlickHeadAndTailInOneTrackedFrame()
        {
            var map = Single(",\"swing\":90,\"hold\":[{\"t\":4,\"x\":80,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f, approachSeconds: 2);
            var chain = judge.Path(0).Flicks;
            var head = chain.Center(0);
            var tail = chain.Center(chain.Count - 1);
            judge.Step(map.BeatToSeconds(0), new HandSample(true, tail, head - (tail - head) * .25f, .02f), Off);
            Assert.IsTrue(chain.Complete);
            Assert.AreEqual(1, judge.HoldPerfect);
            Assert.AreEqual(1500, judge.Score);
        }

        [Test] public void ShortMovingHoldCanFinishInTheFirstThreeFlicks()
        {
            var map = Single(",\"hold\":[{\"t\":4,\"x\":2,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f);
            var chain = judge.Path(0).Flicks;
            Assert.That(chain.Count, Is.InRange(2, 3));
            judge.Step(map.BeatToSeconds(0), TapAt(chain.Center(0)), Off);
            Assert.IsTrue(chain.Complete);
            Assert.AreEqual(1, judge.HoldPerfect);
            Assert.AreEqual(1, judge.HoldsCompleted);
        }

        [Test] public void HoldMustBeFollowedAndAwardsCompletionOnce()
        {
            var m = Single(",\"hold\":[{\"t\":1,\"x\":0,\"y\":30}]"); var j = new RhythmJudge(m,.7f);
            j.Step(.38, TapAt(m.WorldPosition(m.Notes[0], 0, .7f)), Off);
            for (int i=1;i<=14;i++) { double time=.38+i*.02, beat=m.SecondsToBeat(time); j.Step(time,At(m.Position(m.Notes[0],beat,beat,.7f)),Off); }
            Assert.AreEqual(1,j.HoldsCompleted); Assert.AreEqual(1500,j.Score); Assert.AreEqual(0,j.HoldsBroken);
        }

        [TestCase(.25f, .75, false, false)]
        [TestCase(.40f, .50, false, false)]
        [TestCase(.40f, .75, false, true)]
        [TestCase(.40f, .99, true, true)]
        [TestCase(.40f, 1, true, true)]
        public void SliderCompletesWhenTheFinalGroupCoversTheTail(float radius, double fraction, bool first, bool second)
        {
            var map = Single(",\"hold\":[{\"t\":4,\"x\":80,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f, flickHitRadius: radius, approachSeconds: 1);
            double start = map.BeatToSeconds(0);
            Vector3 Point(double ratio) => map.WorldPosition(map.Notes[0], 4 * ratio, .7f);
            judge.Step(start, TapAt(Point(0)), Off);
            judge.Step(start + .03, At(Point(fraction), false), Off);
            Assert.AreEqual(first ? 1 : 0, judge.HoldsCompleted);
            var chain = judge.Path(0).Flicks;
            // At 40 cm a second sweep can reach another live ball in the overlap.
            int finalGroup = chain.Count - 3;
            if (!first && second)
            {
                Assert.IsFalse(chain.Struck(finalGroup));
                Assert.LessOrEqual(finalGroup, chain.Consumed);
                Assert.LessOrEqual(Vector3.Distance(chain.Center(finalGroup), Point(fraction)), radius);
            }
            judge.Step(start + .06, At(Point(0), false), Off);
            judge.Step(start + .09, At(Point(fraction), false), Off);
            Assert.AreEqual(second ? 1 : 0, judge.HoldsCompleted);
            if (!first && second) Assert.IsTrue(chain.Struck(finalGroup));
            if (second) Assert.AreEqual(start + (first ? .03 : .09), judge.JudgementSeconds, 1e-8);
        }

        [Test] public void SweepingIntoHiddenFutureAndWaitingDoesNotBankCoverage()
        {
            var map = Single(",\"hold\":[{\"t\":4,\"x\":80,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f, approachSeconds: .12);
            var start = map.BeatToSeconds(0);
            judge.Step(start, TapAt(map.WorldPosition(map.Notes[0], 0, .7f)), Off);
            for (int frame = 1; frame <= 131; frame++)
                judge.Step(start + frame * .01, At(map.WorldPosition(map.Notes[0], 4, .7f), false), Off);
            Assert.AreEqual(1, judge.HoldsBroken);
            Assert.AreEqual(0, judge.HoldsCompleted);
        }

        [TestCase(.29, true)] [TestCase(.31, false)]
        public void SliderAllowsACatchUpStrokeOnlyUntilTheDeadline(double delay, bool complete)
        {
            var map = Single(",\"hold\":[{\"t\":4,\"x\":80,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f);
            var head = map.WorldPosition(map.Notes[0], 0, .7f);
            var tail = map.WorldPosition(map.Notes[0], 4, .7f);
            judge.Step(map.BeatToSeconds(0), TapAt(head), Off);
            double finish = map.BeatToSeconds(4) + delay;
            judge.Step(finish - .04, At(head, false), Off);
            judge.Step(finish, At(tail, false), Off);
            Assert.AreEqual(complete ? NoteState.Hit : NoteState.Miss, judge.States[0]);
        }

        [Test] public void HandSwitchTrackingLossAndResumeDoNotFillGaps()
        {
            var map = Single(",\"hold\":[{\"t\":4,\"x\":80,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f, flickHitRadius: .05f, approachSeconds: 1);
            double start = map.BeatToSeconds(0);
            Vector3 Point(double ratio) => map.WorldPosition(map.Notes[0], 4 * ratio, .7f);
            judge.Step(start, TapAt(Point(0)), Off);
            judge.Step(start + .01, At(Point(.15)), Off);
            judge.Step(start + .02, Off, At(Point(.4)));
            judge.Step(start + .03, Off, At(Point(.5)));
            judge.Step(start + .04, Off, Off);
            judge.Step(start + .05, Off, At(Point(.7)));
            judge.Step(start + .06, Off, new HandSample(true, Point(.95), Point(.95), 0));
            judge.Step(start + .07, Off, At(Point(1)));
            judge.Step(map.BeatToSeconds(4) + RhythmJudge.HoldGraceSeconds, Off, Off);
            Assert.AreEqual(1, judge.HoldsBroken);
        }

        [Test] public void SkippedSliderSectionMustBeTracedBeforeTheTail()
        {
            var map = Single(",\"hold\":[{\"t\":4,\"x\":80,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f, flickHitRadius: .05f, approachSeconds: 1);
            double start = map.BeatToSeconds(0);
            Vector3 Point(double ratio) => map.WorldPosition(map.Notes[0], 4 * ratio, .7f);
            judge.Step(start, TapAt(Point(0)), Off);
            judge.Step(start + .01, At(Point(.20)), Off);
            judge.Step(start + .02, Off, At(Point(.75)));
            judge.Step(start + .03, Off, At(Point(1)));
            Assert.Zero(judge.HoldsCompleted);
            Assert.AreEqual(NoteState.Holding, judge.States[0]);
            judge.Step(start + .04, Off, At(Point(.19)));
            judge.Step(start + .05, Off, At(Point(1)));
            Assert.AreEqual(1, judge.HoldsCompleted);
            Assert.IsTrue(judge.LastContactWasRight(0));
        }

        [TestCase(.2f, Judgement.HoldBreak)]
        [TestCase(.3f, Judgement.HoldComplete)]
        public void HoldJudgementThicknessControlsDistanceFromRibbon(float holdRadius, Judgement expected)
        {
            var map = Single(",\"hold\":[{\"t\":4,\"x\":0,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f, null, null, null, null, holdRadius);
            var target = map.WorldPosition(map.Notes[0], map.Notes[0].Beat, .7f);

            judge.Step(map.BeatToSeconds(map.Notes[0].Beat), TapAt(target), Off);
            double end = map.BeatToSeconds(map.Notes[0].EndBeat);
            for (int frame = 1; frame <= 50; frame++)
                judge.Step(map.BeatToSeconds(map.Notes[0].Beat) + frame * .02, At(target + Vector3.right * .25f), Off);
            judge.Step(end + RhythmJudge.HoldGraceSeconds, Off, Off);

            Assert.AreEqual(expected == Judgement.HoldComplete ? 1 : 0, judge.HoldsCompleted);
            Assert.AreEqual(expected == Judgement.HoldBreak ? 1 : 0, judge.HoldsBroken);
        }

        [Test] public void StationaryHoldRequiresItsFullDuration()
        {
            var map = Single(",\"hold\":[{\"t\":4,\"x\":0,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f);
            double startSeconds = map.BeatToSeconds(map.Notes[0].Beat);
            double endSeconds = map.BeatToSeconds(map.Notes[0].EndBeat);
            double step = (endSeconds - startSeconds) / 20;
            var target = map.WorldPosition(map.Notes[0], map.Notes[0].Beat, .7f);

            judge.Step(startSeconds, TapAt(target), Off);
            for (int index = 1; index <= 20; index++)
            {
                double seconds = index == 20 ? endSeconds : startSeconds + step * index;
                judge.Step(seconds, At(target, false), Off);
                if (index < 20)
                {
                    Assert.AreEqual(NoteState.Holding, judge.States[0]);
                    Assert.AreEqual(0, judge.HoldsBroken);
                }
            }

            Assert.AreEqual(NoteState.Hit, judge.States[0]);
            Assert.AreEqual(1, judge.HoldsCompleted);
            Assert.AreEqual(0, judge.HoldsBroken);
        }

        [Test] public void StationaryHoldReleasedAt75PercentBreaksAfterGrace()
        {
            var map = Single(",\"hold\":[{\"t\":4,\"x\":0,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f);
            double startSeconds = map.BeatToSeconds(map.Notes[0].Beat);
            double endSeconds = map.BeatToSeconds(map.Notes[0].EndBeat);
            double step = (endSeconds - startSeconds) / 20;
            var target = map.WorldPosition(map.Notes[0], map.Notes[0].Beat, .7f);

            judge.Step(startSeconds, TapAt(target), Off);
            for (int index = 1; index <= 20; index++)
            {
                double seconds = index == 20 ? endSeconds : startSeconds + step * index;
                judge.Step(seconds, index <= 15 ? At(target, false) : Off, Off);
                if (index == 15)
                {
                    Assert.AreEqual(NoteState.Holding, judge.States[0]);
                    Assert.AreEqual(0, judge.HoldsBroken);
                }
            }

            Assert.AreEqual(NoteState.Holding, judge.States[0]);
            judge.Step(endSeconds + RhythmJudge.HoldGraceSeconds, Off, Off);
            Assert.AreEqual(NoteState.Miss, judge.States[0]);
            Assert.AreEqual(0, judge.HoldsCompleted);
            Assert.AreEqual(1, judge.HoldsBroken);
        }

        [Test] public void ShortHoldFinishesWhileHeadIsWaitingWithoutLosingContactOrHand()
        {
            var map = Single(",\"hold\":[{\"t\":0.08,\"x\":0,\"y\":0}]");
            var judge = new RhythmJudge(map, .7f);
            double beatTime = map.BeatToSeconds(0);
            double tailTime = map.BeatToSeconds(map.Notes[0].EndBeat);
            var target = Vector3.forward * .7f;
            var events = new System.Collections.Generic.List<(Judgement Result, double Seconds, bool Right)>();
            judge.Judged += (index, result) => events.Add((result, judge.JudgementSeconds, judge.LastContactWasRight(index)));
            judge.Step(beatTime - .05, TapAt(target), Off);
            judge.Step(beatTime, Off, At(target, false));
            judge.Step(tailTime, Off, At(target, false));
            Assert.IsEmpty(events);
            judge.Step(beatTime + .055, Off, Off);
            CollectionAssert.AreEqual(new[] { (Judgement.HoldStart, beatTime - .05, false), (Judgement.HoldComplete, tailTime, true) }, events);
            Assert.AreEqual(1500, judge.Score);
            Assert.AreEqual(NoteState.Hit, judge.States[0]);
        }

        [Test] public void LostTrackingBreaksHoldAndCombo()
        {
            var m=Single(",\"hold\":[{\"t\":2,\"x\":0,\"y\":0}]");var j=new RhythmJudge(m,.7f);
            j.Step(.38,TapAt(Vector3.forward*.7f),Off);j.Step(.52,Off,Off);
            Assert.AreEqual(NoteState.Holding,j.States[0]);Assert.AreEqual(0,j.HoldsBroken);
            j.Step(m.BeatToSeconds(m.Notes[0].EndBeat) + RhythmJudge.HoldGraceSeconds,Off,Off);
            Assert.AreEqual(1,j.HoldsBroken);Assert.AreEqual(0,j.Combo);Assert.AreEqual(0,j.HoldsCompleted);
        }

        [Test] public void SwingRequiresMatchingDirectionAndSpeed()
        {
            var j=new RhythmJudge(Single(",\"swing\":0"),.7f);var p=Vector3.forward*.7f;
            j.Step(.38,new HandSample(true,p,p+Vector3.up*.05f,.02f),Off); Assert.AreEqual(0,j.Score);
            j.Step(.40,new HandSample(true,p,p-Vector3.up*.05f,.02f),Off);Assert.AreEqual(1000,j.Score);
        }

        [TestCase(.25f, .40f, .25f, true)]
        [TestCase(-.25f, -.40f, -.25f, true)]
        [TestCase(.251f, 0f, 0f, false)] [TestCase(-.251f, 0f, 0f, false)]
        [TestCase(0f, .401f, 0f, false)] [TestCase(0f, -.401f, 0f, false)]
        [TestCase(0f, 0f, .251f, false)] [TestCase(0f, 0f, -.251f, false)]
        public void StandaloneFlickBoxIncludesFacesAndCorners(float x, float y, float z, bool hit)
        {
            var judge = new RhythmJudge(Single(",\"swing\":0"), .7f);
            // Upward arrow seen head-on: strike up, normal away, transverse left.
            var point = Vector3.forward * .7f + new Vector3(-z, x, y);
            judge.Step(.38, new HandSample(true, point, point, .02f, Vector3.up), Off);
            Assert.AreEqual(hit ? NoteState.Hit : NoteState.Pending, judge.States[0]);
        }

        [TestCase(false)] [TestCase(true)]
        public void StandaloneFlickBoxRotatesWithPlaneAndDiagonalStrike(bool workshop)
        {
            var map = Parse("[{\"t\":1,\"x\":25,\"y\":20,\"swing\":45}]", "[{\"t\":0,\"w\":45},{\"t\":2}]");
            var note = map.Notes[0];
            var plane = Quaternion.Euler(note.Pitch, (float)map.TrailAt(note.Beat).Heading + note.Yaw, 0);
            if (workshop)
            {
                note.Position = new Vector3(1, 2, 3);
                note.Orientation = plane = Quaternion.Euler(35, -65, 10);
                note.StrikeDirection = plane * (Vector3.up + Vector3.right).normalized;
            }
            var target = map.WorldPosition(note, note.Beat, .7f);
            Vector3 strike = plane * (Vector3.up + Vector3.right).normalized;
            Vector3 across = plane * (Vector3.up + Vector3.left).normalized;
            Vector3 normal = plane * Vector3.forward;
            // Both verdicts would be reversed if we ignored the 45-degree swing.
            Check(strike * .23f + across * .23f + normal * .39f, .05f, NoteState.Hit);
            Check(across * .26f, .5f, NoteState.Pending);

            void Check(Vector3 offset, float holdRadius, NoteState expected)
            {
                var judge = new RhythmJudge(map, .7f, flickHitRadius: holdRadius);
                Vector3 p = target + offset;
                judge.Step(map.BeatToSeconds(note.Beat), new HandSample(true, p, p - strike * .01f, .02f), Off);
                Assert.AreEqual(expected, judge.States[0]);
            }
        }

        [TestCase(0f, .6f, .1f, true)]       // Just grazes the corner.
        [TestCase(.002f, .602f, .1f, false)] // Axis intervals overlap the box at different times.
        [TestCase(0f, 0f, -.26f, false)]     // Only the extrapolated ray intersects.
        [TestCase(0f, 0f, .5f, true)]        // Both samples are outside.
        public void StandaloneFlickTestsTheActualSweptSegment(float startSide, float endSide, float endUp, bool hit)
        {
            var judge = new RhythmJudge(Single(",\"swing\":0"), .7f);
            var from = new Vector3(startSide, -.5f, .7f);
            var to = new Vector3(endSide, endUp, .7f);
            judge.Step(.38, new HandSample(true, to, from, .02f), Off);
            Assert.AreEqual(hit ? NoteState.Hit : NoteState.Pending, judge.States[0]);
        }

        [TestCase(.28f, 0f, NoteState.Pending, NoteState.Holding)]
        [TestCase(0f, .35f, NoteState.Hit, NoteState.Pending)]
        public void StandaloneBoxAndHoldHeadSphereAreIndependent(float side, float depth, NoteState flick, NoteState hold)
        {
            var map = Parse("[{\"t\":0,\"x\":0,\"y\":0,\"swing\":0}," +
                "{\"t\":0,\"x\":0,\"y\":0,\"swing\":0,\"hold\":[{\"t\":4,\"x\":80,\"y\":0}]}]");
            var judge = new RhythmJudge(map, .7f);
            judge.Step(.38, TapAt(new Vector3(side, 0, .7f + depth)), Off);
            Assert.AreEqual(flick, judge.States[0]);
            Assert.AreEqual(hold, judge.States[1]);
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
                    int index=Array.FindIndex(m.Notes,n=>n.RightHand==(h==1)&&n.Beat<=beat&&seconds<=m.BeatToSeconds(n.EndBeat)+.011&&j.States[Array.IndexOf(m.Notes,n)]==NoteState.Holding);
                    if(index<0) index=Array.FindIndex(m.Notes,n=>n.RightHand==(h==1)&&Math.Abs(m.BeatToSeconds(n.Beat)-seconds)<.025&&j.States[Array.IndexOf(m.Notes,n)]==NoteState.Pending && seconds+1e-9>=m.BeatToSeconds(n.Beat));
                    if(index>=0)
                    {
                        var note = m.Notes[index];
                        var point = m.Position(note, beat, beat, .7f);
                        hands[h] = note.Hold.Length <= 1 ? TapApproach(m.WorldPosition(note, note.Beat, .7f)) :
                            j.States[index] == NoteState.Pending ? TapAt(point) : At(point);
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
            var hit = TapAt(Vector3.forward * .7f);
            standing.Step(.38, hit, Off);
            walking.Step(.38, hit, Off);
            for(int i=1;i<=135;i++)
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
                    int index=Array.FindIndex(m.Notes,n=>n.RightHand==(h==1)&&n.Beat<=beat&&seconds<=m.BeatToSeconds(n.EndBeat)+.011&&judge.States[Array.IndexOf(m.Notes,n)]==NoteState.Holding);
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
