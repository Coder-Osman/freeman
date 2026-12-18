using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Freeman.Tests
{
    public class HitFeedbackTests
    {
        sealed class FakeHaptics : IRhythmHapticOutput
        {
            public bool Accept = true;
            public readonly List<bool> Stops = new List<bool>();
            public void Stop(bool rightHand) => Stops.Add(rightHand);
            public readonly List<(bool right,float amplitude,float duration)> Calls = new List<(bool,float,float)>();
            public bool Send(bool rightHand,float amplitude,float duration)
            { Calls.Add((rightHand,amplitude,duration)); return Accept; }
        }

        GameObject owner, stage;
        Beatmap map;
        RhythmHitFeedback feedback;
        RhythmHitFeedback.Settings settings;
        FakeHaptics haptics;
        readonly ParticleSystem.Particle[] particles = new ParticleSystem.Particle[12];

        [Test] public void ZeroStrengthSilencesHitsAndSustainedHoldOnBothHands()
        {
            settings.masterStrength = 0;
            feedback.OnJudged(0, Judgement.Perfect, 1);
            feedback.OnJudged(1, Judgement.Perfect, 1);
            feedback.FlushHaptics(1, true, true);
            Assert.That(haptics.Calls, Is.Empty);
        }
        static readonly Color Blue = new Color(.3f,.66f,1), Red = new Color(1,.3f,.43f);

        [SetUp] public void Setup()
        {
            var json = new StringBuilder("{\"ar\":750,\"trail\":[{\"t\":0}],\"notes\":[");
            for(int i=0;i<40;i++)
            {
                if(i>0)json.Append(',');
                json.Append("{\"t\":").Append(4+i).Append(",\"x\":25,\"y\":-30,\"rh\":").Append(i%2==1?"true":"false");
                if(i%2==1)json.Append(",\"swing\":90");
                if(i==0)json.Append(",\"hold\":[{\"t\":8,\"x\":-20,\"y\":15}]");
                json.Append('}');
            }
            json.Append("]}");
            map=Beatmap.Parse("{\"bpm\":240,\"offset\":2000,\"x\":2.6,\"y\":0.3,\"o\":165}",json.ToString());
            owner=new GameObject("Feedback test owner"); stage=new GameObject("Feedback test stage");
            stage.transform.SetPositionAndRotation(new Vector3(2,1.6f,-3),Quaternion.Euler(0,137,0));
            settings=new RhythmHitFeedback.Settings(); haptics=new FakeHaptics();
            var material=AssetDatabase.LoadAssetAtPath<Material>("Assets/Freeman/Materials/Hit Geometry.mat");
            Assert.IsNotNull(material,"Persistent particle material must be included in the scene/build.");
            feedback=new RhythmHitFeedback(map,.7f,stage.transform,owner.transform,material,Blue,Red,settings,haptics);
        }

        [TearDown] public void Cleanup()
        { feedback?.Dispose(); UnityEngine.Object.DestroyImmediate(owner); UnityEngine.Object.DestroyImmediate(stage); }

        [TestCase(false,false,Judgement.Perfect,.60f,.035f)]
        [TestCase(true,false,Judgement.Perfect,.60f,.035f)]
        [TestCase(false,true,Judgement.Perfect,.60f,.05f)]
        [TestCase(true,true,Judgement.Perfect,.60f,.05f)]
        [TestCase(false,false,Judgement.Good,.45f,.035f)]
        [TestCase(true,false,Judgement.Good,.45f,.035f)]
        [TestCase(false,true,Judgement.Good,.45f,.05f)]
        [TestCase(true,true,Judgement.Good,.45f,.05f)]
        public void ClassifiedImpulseRoutesOnlyToOwningHand(bool right,bool flick,Judgement judgement,float amplitude,float duration)
        {
            map.Notes[0].RightHand=right; map.Notes[0].Swing=flick?90:(float?)null;
            feedback.OnJudged(0,judgement,3); Assert.AreEqual(0,haptics.Calls.Count);
            feedback.FlushHaptics(); Assert.AreEqual(1,haptics.Calls.Count);
            Assert.AreEqual(right,haptics.Calls[0].right);
            Assert.That(haptics.Calls[0].amplitude,Is.EqualTo(amplitude).Within(1e-6));
            Assert.That(haptics.Calls[0].duration,Is.EqualTo(duration).Within(1e-6));
            Assert.AreEqual(1,feedback.HapticAccepted);
        }

        [Test] public void SameFrameMergesMaxAmplitudeAndDurationIndependentlyPerHand()
        {
            settings.tapAmplitude=.8f; settings.tapDuration=.02f;
            map.Notes[1].RightHand=false;
            feedback.OnJudged(0,Judgement.Perfect,3); feedback.OnJudged(1,Judgement.Perfect,3); feedback.OnJudged(3,Judgement.Perfect,3);
            feedback.FlushHaptics(); feedback.FlushHaptics();
            Assert.AreEqual(3,feedback.HapticEvents); Assert.AreEqual(2,haptics.Calls.Count);
            Assert.AreEqual((false,.8f,.05f),haptics.Calls[0]); Assert.AreEqual((true,.6f,.05f),haptics.Calls[1]);
            Assert.AreEqual(1,feedback.LeftRequests); Assert.AreEqual(1,feedback.RightRequests);
        }

        [TestCase(false)] [TestCase(true)]
        public void HoldCanStartWithOppositeHandAndTransferAlongItsPath(bool chartRight)
        {
            var note = map.Notes[0];
            note.RightHand = chartRight;
            var judge = new RhythmJudge(map, .7f);
            double seconds = map.BeatToSeconds(note.Beat);
            judge.Judged += (index, result) => feedback.OnJudged(index, result, seconds, judge.LastContactWasRight(index));
            for (int frame = 0; frame <= 50; frame++)
            {
                seconds = map.BeatToSeconds(note.Beat) + frame * .02;
                var position = map.WorldPosition(note, map.SecondsToBeat(seconds), .7f);
                var contact = frame == 0 ? RhythmTests.TapAt(position) : new HandSample(true, position, position, .02f);
                bool right = frame < 25 ? !chartRight : chartRight;
                judge.Step(seconds, !right || frame == 24 ? contact : default, right || frame == 24 ? contact : default);
                feedback.FlushHaptics(seconds, judge);
            }
            Assert.AreEqual(1, judge.HoldsCompleted);
            Assert.AreEqual(0, judge.HoldsBroken);
            Assert.AreEqual(!chartRight, haptics.Calls[0].right);
            Assert.True(haptics.Calls.Exists(c => c.right == chartRight && c.duration == .30f));
            Assert.False(haptics.Calls.Exists(c => c.amplitude == settings.holdCompleteAmplitude));
        }

        [Test] public void EarlyMovingHoldHeadCannotBeTriggeredAgainByTheOtherHand()
        {
            var note = map.Notes[0];
            var judge = new RhythmJudge(map, .7f);
            double beatTime = map.BeatToSeconds(note.Beat);
            var position = map.WorldPosition(note, note.Beat, .7f);
            var hand = RhythmTests.TapAt(position);
            judge.Judged += (index, result) => feedback.OnJudged(index, result, judge.JudgementSeconds, judge.LastContactWasRight(index));
            judge.Step(beatTime - .045, hand, default);
            feedback.FlushHaptics();
            Assert.AreEqual(1, haptics.Calls.Count);
            Assert.IsFalse(haptics.Calls[0].right);
            judge.Step(beatTime, default, hand);
            feedback.FlushHaptics();
            Assert.AreEqual(1, feedback.HeadBursts);
            Assert.AreEqual(1, haptics.Calls.Count);
            Assert.Zero(judge.HoldPerfect);
        }

        RhythmJudge BeginMovingHold()
        {
            var judge = new RhythmJudge(map, .7f, approachSeconds: 2);
            judge.Judged += (index, result) => feedback.OnJudged(index, result, judge.JudgementSeconds,
                judge.LastContactWasRight(index));
            judge.Step(3, RhythmTests.TapAt(judge.Path(0).Flicks.Center(0)), default);
            feedback.FlushHaptics(3, judge);
            return judge;
        }

        [Test] public void StrikingCreditedPointsRefreshesOnlyTheStrikingHandForThreeTenths()
        {
            var judge = BeginMovingHold();
            var chain = judge.Path(0).Flicks;
            Assert.AreEqual(3, chain.Consumed);
            Assert.AreEqual((false, .60f, .035f), haptics.Calls[0]);

            void Follow(double time, int point)
            {
                Vector3 p = chain.Center(point);
                judge.Step(time, default, new HandSample(true, p, p, .02f));
                feedback.FlushHaptics(time, judge);
            }

            Follow(3.01, 1); // Already credited by the head.
            Assert.True(chain.Struck(1));
            Assert.AreEqual((true, .12f, .30f), haptics.Calls[1]);
            Follow(3.04, 1);
            Follow(3.09, 1);
            Assert.AreEqual(2, haptics.Calls.Count, "Resting near a point cannot retrigger it.");
            Follow(3.11, 2);
            Assert.True(chain.Struck(2));
            Assert.AreEqual((true, .12f, .30f), haptics.Calls[2]);
            Follow(3.42, 2);
            Assert.AreEqual(3, haptics.Calls.Count);
            Assert.IsEmpty(haptics.Stops);
            feedback.ClearPendingHaptics();
            Assert.IsEmpty(haptics.Stops, "The impulse expired on its own.");
        }

        [Test] public void ConsumingTheLastGroupStopsBothHandsAndNeverBuzzesForTheVisibleTail()
        {
            var judge = BeginMovingHold();
            var chain = judge.Path(0).Flicks;
            double time = 3.05;
            // Reacquire a stationary point on alternating hands. Each physical strike
            // credits one further point, leaving two visible points at completion.
            for (int i = 1; i <= chain.Count - 3; i++)
            {
                var p = chain.Center(i);
                var hand = new HandSample(true, p, p, .005f);
                judge.Step(time, i % 2 == 0 ? hand : default, i % 2 == 1 ? hand : default);
                feedback.FlushHaptics(time, judge);
                Assert.True(chain.Struck(i), $"point {i}");
                time += .005;
            }
            Assert.True(chain.Complete);
            Assert.False(chain.Cleared);
            Assert.AreEqual(1, judge.HoldsCompleted);
            CollectionAssert.AreEquivalent(new[] { false, true }, haptics.Stops);
            Assert.AreEqual(1, feedback.CompletionBursts);
            Assert.AreEqual(chain.Count - 3, haptics.Calls.Count);
            int count = haptics.Calls.Count;
            judge.Step(time, default, default);
            var tail = chain.Center(chain.Count - 1);
            judge.Step(time + .02, new HandSample(true, tail, tail, .02f), default);
            feedback.FlushHaptics(time + .02, judge);
            Assert.True(chain.Cleared);
            Assert.AreEqual(count, haptics.Calls.Count);
        }

        [Test] public void MovingStrikeStopsOnPauseAndDoesNotResumeByProximity()
        {
            settings.masterStrength = .5f;
            var judge = BeginMovingHold();
            var p = judge.Path(0).Flicks.Center(1);
            var hand = new HandSample(true, p, p, .02f);
            judge.Step(3.06, default, hand);
            feedback.FlushHaptics(3.06, judge);
            Assert.AreEqual((true, .06f, .30f), haptics.Calls[1]);
            feedback.ClearPendingHaptics();
            CollectionAssert.AreEqual(new[] { true }, haptics.Stops);
            judge.Step(3.08, default, hand);
            feedback.FlushHaptics(3.08, judge);
            Assert.AreEqual(2, haptics.Calls.Count);
        }

        [Test] public void FinishingOnTheHeadDoesNotBuzzOrSuppressAnIndependentNote()
        {
            var note = map.Notes[0];
            note.Hold[1].Pitch = note.Pitch;
            note.Hold[1].Yaw = note.Yaw + 3;
            var judge = BeginMovingHold();
            Assert.AreEqual(1, judge.HoldsCompleted);
            Assert.IsEmpty(haptics.Calls);
            feedback.OnJudged(1, Judgement.Perfect, 3, false);
            feedback.FlushHaptics(3, judge);
            Assert.AreEqual((false, .60f, .05f), haptics.Calls[0]);
        }

        [Test] public void HoldSustainRespectsHapticSettingsAndResetsItsCadenceOnPause()
        {
            settings.masterStrength = .5f;
            feedback.FlushHaptics(3, leftOnHold: true, rightOnHold: true);
            feedback.FlushHaptics(3.01, leftOnHold: true, rightOnHold: true);
            CollectionAssert.AreEqual(new[] { (false, .06f, .05f), (true, .06f, .05f) }, haptics.Calls);

            feedback.ClearPendingHaptics();
            feedback.FlushHaptics(3.02);
            Assert.AreEqual(2, haptics.Calls.Count);
            feedback.FlushHaptics(3.025, leftOnHold: true);
            Assert.AreEqual((false, .06f, .05f), haptics.Calls[2]);

            settings.hapticsEnabled = false;
            feedback.FlushHaptics(3.1, leftOnHold: true, rightOnHold: true);
            Assert.AreEqual(3, haptics.Calls.Count);
        }

        [TestCase(0, false)] [TestCase(1, false)]
        [TestCase(0, true)] [TestCase(1, true)]
        public void PureEmitsNineShardsPerHeadAndThreeAtHoldRelease(int index, bool gold)
        {
            feedback.Dispose();
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Freeman/Materials/Hit Geometry.mat");
            feedback = new RhythmHitFeedback(map, .7f, stage.transform, owner.transform, material,
                Blue, Red, settings, haptics, iceShards: true);
            feedback.OnJudged(index, Judgement.Perfect, 3, gold: gold);
            Assert.AreEqual(5, feedback.CopyParticles(0, particles));
            feedback.Advance(3.05);
            Assert.AreEqual(9, feedback.CopyParticles(0, particles));
            if (gold) AssertGoldShards(9);
            Assert.Greater(particles[0].rotation, 0);
            feedback.Advance(3.32);
            Assert.AreEqual(0, feedback.ActiveParticles);
            if (index != 0) return;
            feedback.OnJudged(0, Judgement.HoldComplete, 4, gold: gold);
            feedback.Advance(4.05);
            Assert.AreEqual(3, feedback.CopyParticles(0, particles));
            if (gold) AssertGoldShards(3);
        }

        void AssertGoldShards(int count)
        {
            for (int i = 0; i < count; i++)
            {
                var c = particles[i].startColor;
                Assert.IsTrue(c.r > c.g && c.g > c.b, $"Shard {i} is {c}");
            }
        }

        [Test] public void DuplicateHeadAndHoldEventsDoNotRepeatFeedback()
        {
            Assert.IsTrue(feedback.OnJudged(0,Judgement.Perfect,3));
            Assert.IsFalse(feedback.OnJudged(0,Judgement.Good,3));
            Assert.IsFalse(feedback.OnJudged(0,Judgement.Perfect,3.1));
            Assert.IsTrue(feedback.OnJudged(0,Judgement.HoldComplete,4));
            Assert.IsFalse(feedback.OnJudged(0,Judgement.HoldComplete,4.1));
            Assert.AreEqual(1,feedback.HeadBursts); Assert.AreEqual(1,feedback.CompletionBursts); Assert.AreEqual(3,feedback.DuplicateEvents);
        }

        [TestCase(true)] [TestCase(false)]
        public void BothHoldTypesKeepEndpointParticlesButOnlyStationaryHoldsBuzzAtCompletion(bool stationary)
        {
            var note = map.Notes[0];
            if (stationary)
            {
                note.Hold[1].Pitch = note.Pitch;
                note.Hold[1].Yaw = note.Yaw;
            }
            var judge = new RhythmJudge(map, .7f);
            Assert.AreEqual(stationary, judge.Path(0).Stationary);
            feedback.OnJudged(0,Judgement.Good,3); feedback.FlushHaptics(3, judge);
            feedback.Advance(3.5); feedback.FlushHaptics(3.5, judge); Assert.AreEqual(1,haptics.Calls.Count);
            feedback.OnJudged(0,Judgement.HoldComplete,4); feedback.FlushHaptics(4, judge);
            Assert.AreEqual(stationary ? 2 : 1, haptics.Calls.Count);
            if (stationary) Assert.AreEqual((false,.25f,.025f),haptics.Calls[1]);
            var burst=feedback.GetBurstInfo(0);
            Assert.IsTrue(burst.Request.Complete); Assert.AreEqual(2,burst.Count);
            Assert.Less(Vector3.Distance(stage.transform.TransformPoint(map.WorldPosition(note,8,.7f)),burst.Request.Position),1e-6);
            float distance = Vector3.Distance(burst.Request.Position,stage.transform.TransformPoint(map.WorldPosition(note,4,.7f)));
            if (stationary) Assert.Less(distance, 1e-6);
            else Assert.Greater(distance, .1f);
            Assert.AreEqual(2,feedback.CopyParticles(0,particles));
            feedback.Advance(4d+feedback.GetSpawnDelay(0,3));
            Assert.AreEqual(3,feedback.CopyParticles(0,particles));
            for(int i=0;i<3;i++)
            {
                Assert.AreEqual(255,particles[i].startColor.r); Assert.AreEqual(255,particles[i].startColor.g); Assert.AreEqual(255,particles[i].startColor.b);
                Assert.That(particles[i].startLifetime,Is.InRange(.135f,.18f));
                float age=particles[i].startLifetime-particles[i].remainingLifetime;
                Assert.That(particles[i].startSize3D.x/(1-.4f*age/particles[i].startLifetime),Is.EqualTo(.0126f).Within(1e-6));
                Assert.That(feedback.GetSpawnOffset(0,particles[i].randomSeed).magnitude,Is.InRange(.00999f,.02501f));
                Assert.Less(Mathf.Abs(Vector3.Dot(particles[i].velocity,burst.Request.Normal)),1e-6);
            }
        }

        [TestCase(Judgement.Miss)] [TestCase(Judgement.HoldBreak)]
        public void FailuresNeverCreateSuccessFeedback(Judgement judgement)
        {
            feedback.OnJudged(0,judgement,3); feedback.FlushHaptics();
            Assert.AreEqual(0,feedback.ActiveParticles); Assert.AreEqual(0,haptics.Calls.Count);
            feedback.OnJudged(0,Judgement.HoldComplete,4); Assert.AreEqual(0,feedback.CompletionBursts);
        }

        [Test] public void BrokenHoldDoesNotEmitCompletionAfterHead()
        {
            feedback.OnJudged(0,Judgement.Perfect,3); feedback.FlushHaptics();
            feedback.OnJudged(0,Judgement.HoldBreak,3.5); feedback.OnJudged(0,Judgement.HoldComplete,4); feedback.FlushHaptics();
            Assert.AreEqual(1,haptics.Calls.Count); Assert.AreEqual(0,feedback.CompletionBursts);
        }

        [Test] public void CompletionRequiresSuccessfulHoldHead()
        { feedback.OnJudged(0,Judgement.HoldComplete,4); feedback.OnJudged(1,Judgement.HoldComplete,4); Assert.AreEqual(0,feedback.ActiveParticles); }

        [Test] public void MissingOrRejectingDeviceDoesNotSuppressVisualFeedback()
        {
            haptics.Accept=false; feedback.OnJudged(1,Judgement.Perfect,3); feedback.FlushHaptics();
            Assert.That(feedback.ActiveParticles,Is.InRange(4,6)); Assert.AreEqual(1,feedback.HapticRejected); Assert.AreEqual(0,feedback.HapticAccepted);
            Assert.IsFalse(new XriRhythmHapticOutput(null,null).Send(false,.5f,.03f));
        }

        [Test] public void InspectorSwitchAndMultiplierAreRespectedAndClamped()
        {
            settings.hapticsEnabled=false; feedback.OnJudged(0,Judgement.Perfect,3); feedback.FlushHaptics();
            Assert.AreEqual(0,haptics.Calls.Count); Assert.That(feedback.ActiveParticles,Is.InRange(4,6));
            settings.hapticsEnabled=true; settings.masterStrength=2; settings.flickDuration=.3f;
            feedback.OnJudged(1,Judgement.Perfect,3); feedback.FlushHaptics();
            Assert.AreEqual((true,1f,.05f),haptics.Calls[0]);
            feedback.OnJudged(2,Judgement.Perfect,3); settings.hapticsEnabled=false; feedback.FlushHaptics();
            Assert.AreEqual(1,haptics.Calls.Count);
        }

        [TestCase(-.10)] [TestCase(.10)]
        public void HitStartsAtActualSongTimeAndOriginalWorldAnchor(double error)
        {
            double time=map.BeatToSeconds(map.Notes[0].Beat)+error;
            feedback.OnJudged(0,Judgement.Good,time); int count=feedback.CopyParticles(0,particles);
            Vector3 anchor=stage.transform.TransformPoint(map.WorldPosition(map.Notes[0],4,.7f));
            for(int i=0;i<count;i++)Assert.That(Vector3.Distance(anchor,particles[i].position),Is.InRange(.02499f,.05001f));
            Vector3 initial=particles[0].position;
            Assert.AreEqual(time,feedback.GetBurstInfo(0).Request.SongSeconds);
            feedback.Advance(time+.05); feedback.CopyParticles(0,particles);
            Assert.Less(Vector3.Distance(initial+particles[0].velocity*.05f,particles[0].position),1e-6);
        }

        [TestCase(0)] [TestCase(90)] [TestCase(180)] [TestCase(270)]
        public void FlickSpawnCovarianceIsElongatedAlongAuthoredAxis(int swing)
        {
            float alongSquares=0,acrossSquares=0,alongSum=0,acrossSum=0;
            int count=0;
            for(int index=1;index<map.Notes.Length;index+=2)
            {
                map.Notes[index].Swing=swing;
                feedback.OnJudged(index,Judgement.Perfect,index);
                var info=feedback.GetBurstInfo(0);
                var axis=info.Request.Direction; var side=Vector3.Cross(info.Request.Normal,axis);
                for(uint seed=1;seed<=info.TotalCount;seed++)
                {
                    var offset=feedback.GetSpawnOffset(0,seed);
                    float along=Vector3.Dot(offset,axis),across=Vector3.Dot(offset,side);
                    alongSum+=along; acrossSum+=across; alongSquares+=along*along; acrossSquares+=across*across; count++;
                }
            }
            Assert.Greater(alongSquares-alongSum*alongSum/count,3*(acrossSquares-acrossSum*acrossSum/count));
        }

        [TestCase(0)] [TestCase(90)] [TestCase(180)] [TestCase(270)]
        public void FlickStaysInAuthoredThirtyDegreeConeWithYawPitchAndStageRotation(int swing)
        {
            map.Notes[1].Swing=swing;
            feedback.OnJudged(1,Judgement.Perfect,3); feedback.Advance(3.1); int count=feedback.CopyParticles(0,particles);
            Assert.That(count,Is.InRange(8,12));
            Vector3 direction=stage.transform.TransformDirection(map.WorldSwingDirection(map.Notes[1]));
            var request=feedback.GetBurstInfo(0).Request;
            for(int i=0;i<count;i++)
            {
                Assert.GreaterOrEqual(Vector3.Dot(direction,particles[i].velocity.normalized),Mathf.Cos(30*Mathf.Deg2Rad)-1e-6);
                Assert.Less(Mathf.Abs(Vector3.Dot(request.Normal,particles[i].velocity)),1e-6);
            }
        }

        [TestCase(0)] [TestCase(1)]
        public void CircleCountsSizesColoursSpreadSpeedAndLifetimeMatchPlan(int index)
        {
            feedback.OnJudged(index,Judgement.Perfect,3); feedback.Advance(3.1); int count=feedback.CopyParticles(0,particles);
            Assert.That(count,Is.InRange(8,12)); int whites=0,coloured=0;
            var request=feedback.GetBurstInfo(0).Request;
            for(int i=0;i<count;i++)
            {
                var size=particles[i].startSize3D;
                float age=.1f-feedback.GetSpawnDelay(0,particles[i].randomSeed);
                Assert.That(size.x/(1-.4f*age/particles[i].startLifetime),Is.InRange(.01819f,.03081f)); Assert.AreEqual(size.x,size.y);
                Assert.That(Vector3.ProjectOnPlane(particles[i].velocity,request.Normal).magnitude,Is.InRange(.31999f,.56001f));
                Assert.That(particles[i].startLifetime,Is.InRange(.18f,.27f));
                if(particles[i].startColor.r==255 && particles[i].startColor.g==255 && particles[i].startColor.b==255)whites++; else coloured++;
            }
            Assert.AreEqual(count-count/3,whites); Assert.AreEqual(count/3,coloured);
        }

        [TestCase(0,0)] [TestCase(25,-30)] [TestCase(-80,60)]
        public void TapParticlesRecoilAwayAlongFixedNormalWhileSpreading(float yaw,float pitch)
        {
            map.Notes[0].Yaw=yaw; map.Notes[0].Pitch=pitch;
            feedback.OnJudged(0,Judgement.Perfect,3); feedback.CopyParticles(0,particles);
            var request=feedback.GetBurstInfo(0).Request;
            feedback.Advance(3.15); int count=feedback.CopyParticles(0,particles);
            for(int i=0;i<count;i++)
            {
                float age=.15f-feedback.GetSpawnDelay(0,particles[i].randomSeed);
                Vector3 initial=request.Position+feedback.GetSpawnOffset(0,particles[i].randomSeed);
                Assert.That(Vector3.Dot(request.Normal,particles[i].velocity),Is.EqualTo(.9f).Within(1e-6));
                Assert.That(Vector3.Dot(request.Normal,particles[i].position-initial),Is.EqualTo(.9f*age).Within(1e-6));
                Assert.That(Vector3.ProjectOnPlane(particles[i].position-initial,request.Normal).magnitude/age,Is.InRange(.31999f,.56001f));
            }
        }

        [TestCase(0)] [TestCase(1)]
        public void InitialCirclePositionsAreDistributedAcrossTheOriginalNotePlane(int index)
        {
            feedback.OnJudged(index,Judgement.Perfect,3); feedback.Advance(3.1); int count=feedback.CopyParticles(0,particles);
            var request=feedback.GetBurstInfo(0).Request;
            for(int i=0;i<count;i++)
            {
                float age=.1f-feedback.GetSpawnDelay(0,particles[i].randomSeed);
                var offset=particles[i].position-request.Position-particles[i].velocity*age;
                Assert.That(RhythmHitFeedback.SourceSpawnRadius(request,offset),Is.InRange(.02499f,.05001f));
                Assert.Less(Mathf.Abs(Vector3.Dot(offset,request.Normal)),1e-6);
                Assert.Less(Vector3.Distance(offset,feedback.GetSpawnOffset(0,particles[i].randomSeed)),1e-6);
            }
        }

        [Test] public void PersistentSolidCircleMaterialAndCameraFacingRenderersStayRound()
        {
            var renderers=owner.GetComponentsInChildren<ParticleSystemRenderer>();
            var material=renderers[0].sharedMaterial;
            var texture=material.GetTexture("_BaseMap") as Texture2D;
            Assert.IsNotNull(texture); Assert.IsTrue(AssetDatabase.Contains(texture));
            Assert.That(texture.GetPixel(64,64).a,Is.EqualTo(1));
            Assert.That(texture.GetPixel(0,0).a,Is.EqualTo(0));
            Assert.That(texture.GetPixel(10,64).a,Is.EqualTo(1));
            Assert.That(texture.GetPixel(64,10).a,Is.EqualTo(1));
            foreach(var renderer in renderers)
            {
                Assert.AreEqual(ParticleSystemRenderMode.Billboard,renderer.renderMode);
                Assert.AreEqual(ParticleSystemRenderSpace.View,renderer.alignment);
                Assert.AreSame(material,renderer.sharedMaterial);
            }
        }

        [Test] public void GoodFadesSmoothlyWithGentleShrinkAndLeavesNoTailParticles()
        {
            feedback.OnJudged(0,Judgement.Good,3); feedback.CopyParticles(0,particles);
            var initial=particles[0];
            Assert.That(initial.startColor.a/255f,Is.EqualTo(.75).Within(1f/255));
            feedback.Advance(3+initial.startLifetime*.5); feedback.CopyParticles(0,particles);
            Assert.That(particles[0].startColor.a/255f,Is.EqualTo(.75*.5).Within(1f/255));
            Assert.Less(Vector3.Distance(particles[0].startSize3D,initial.startSize3D*.8f),1e-6);
            feedback.Advance(3.313); Assert.AreEqual(0,feedback.ActiveParticles); Assert.AreEqual(0,feedback.CopyParticles(0,particles));
        }

        [TestCase(0,Judgement.Perfect)] [TestCase(1,Judgement.Perfect)]
        [TestCase(0,Judgement.Good)] [TestCase(1,Judgement.Good)]
        public void EveryFragmentFadesMonotonicallyWithoutCollapsingIntoSpecks(int index,Judgement judgement)
        {
            feedback.OnJudged(index,judgement,3);
            int count=feedback.GetBurstInfo(0).TotalCount;
            var initialSize=new float[count];
            var alpha=new byte[count];
            var seen=new bool[count];
            for(int step=0;step<=63;step++)
            {
                feedback.Advance(3+step*.005);
                int live=feedback.CopyParticles(0,particles);
                for(int i=0;i<live;i++)
                {
                    int seed=(int)particles[i].randomSeed-1;
                    if(!seen[seed])
                    {
                        seen[seed]=true; alpha[seed]=particles[i].startColor.a;
                        float age=step*.005f-feedback.GetSpawnDelay(0,particles[i].randomSeed);
                        initialSize[seed]=particles[i].startSize3D.x/(1-.4f*age/particles[i].startLifetime);
                    }
                    Assert.LessOrEqual(particles[i].startColor.a,alpha[seed]);
                    Assert.GreaterOrEqual(particles[i].startSize3D.x,initialSize[seed]*.5999f);
                    Assert.LessOrEqual(particles[i].startSize3D.x,initialSize[seed]+1e-6);
                    alpha[seed]=particles[i].startColor.a;
                }
            }
            Assert.AreEqual(0,feedback.ActiveParticles);
            for(int i=0;i<count;i++) { Assert.IsTrue(seen[i]); Assert.LessOrEqual(alpha[i],2,"Each circle fades independently after its own birth."); }
        }

        [TestCase(0)] [TestCase(1)]
        public void ShorterParticleTailRemainsSmoothAndBothWavesExpireBy313ms(int index)
        {
            feedback.OnJudged(index,Judgement.Perfect,3);
            feedback.Advance(3.18);
            int count=feedback.CopyParticles(0,particles);
            Assert.Greater(count,0,"The faster fade still has a readable tail at 180ms.");
            float maxAlpha=0;
            for(int i=0;i<count;i++)maxAlpha=Mathf.Max(maxAlpha,particles[i].startColor.a/255f);
            Assert.Greater(maxAlpha,.05f,"Surviving particles must still be visibly opaque.");
            feedback.Advance(3.313); Assert.AreEqual(0,feedback.ActiveParticles);
        }

        [Test] public void PauseFreezesParticlesAndClearsOnlyQueuedHaptics()
        {
            feedback.OnJudged(1,Judgement.Perfect,3); feedback.Advance(3.05); feedback.CopyParticles(0,particles); var before=particles[0];
            feedback.ClearPendingHaptics(); feedback.Advance(3.05); feedback.FlushHaptics(); feedback.CopyParticles(0,particles);
            Assert.AreEqual(before.position,particles[0].position); Assert.AreEqual(before.startColor,particles[0].startColor);
            Assert.AreEqual(0,haptics.Calls.Count);
            feedback.Advance(3.10); feedback.CopyParticles(0,particles); Assert.Greater(Vector3.Distance(before.position,particles[0].position),.01f);
        }

        [TestCase(0)] [TestCase(1)]
        public void PlayerAndOwnerTurningDoNotDragExistingWorldParticles(int index)
        {
            feedback.OnJudged(index,Judgement.Perfect,3); feedback.Advance(3.05); feedback.CopyParticles(0,particles); var before=particles[0];
            stage.transform.SetPositionAndRotation(new Vector3(40,-8,25),Quaternion.Euler(0,250,0));
            owner.transform.SetPositionAndRotation(new Vector3(-3,0,3),Quaternion.Euler(0,75,0));
            feedback.Advance(3.1); feedback.CopyParticles(0,particles);
            Assert.Less(Vector3.Distance(before.position+before.velocity*.05f,particles[0].position),1e-6);
            Assert.AreEqual(before.rotation3D,particles[0].rotation3D);
        }

        [Test] public void RestartClearsAllStateAndAllowsSameNoteAgain()
        {
            feedback.OnJudged(0,Judgement.Perfect,3); feedback.ResetSession(); feedback.FlushHaptics();
            Assert.AreEqual(0,feedback.ActiveBursts); Assert.AreEqual(0,haptics.Calls.Count);
            Assert.IsTrue(feedback.OnJudged(0,Judgement.Perfect,3)); Assert.AreEqual(1,feedback.HeadBursts);
            feedback.ClearEffects(); Assert.AreEqual(0,feedback.CopyParticles(0,particles));
        }

        [Test] public void DenseHitsReuseExactlyThirtyTwoSlotsAndRecycleOldest()
        {
            int objectsBefore=owner.GetComponentsInChildren<ParticleSystem>().Length;
            for(int i=0;i<40;i++) { map.Notes[i].Swing=90; feedback.OnJudged(i,Judgement.Perfect,3); }
            Assert.AreEqual(32,objectsBefore); Assert.AreEqual(objectsBefore,owner.GetComponentsInChildren<ParticleSystem>().Length);
            Assert.AreEqual(32,feedback.ActiveBursts); Assert.That(feedback.ActiveParticles,Is.InRange(128,192)); Assert.AreEqual(8,feedback.RecycledBursts);
            int expected=0;
            for(int i=0;i<32;i++)expected+=feedback.GetBurstInfo(i).TotalCount;
            feedback.Advance(3.1); Assert.AreEqual(expected,feedback.ActiveParticles); Assert.LessOrEqual(feedback.ActiveParticles,384);
            for(int i=0;i<32;i++) Assert.GreaterOrEqual(feedback.GetBurstInfo(i).Request.NoteIndex,8);
            feedback.Advance(3.313); Assert.AreEqual(0,feedback.ActiveParticles);
        }

        [TestCase(0)] [TestCase(1)]
        public void TwoWavesHaveDistinctBirthsAndDoNotRepeatHaptics(int index)
        {
            feedback.OnJudged(index,Judgement.Perfect,3); feedback.FlushHaptics();
            var info=feedback.GetBurstInfo(0); int firstCount=info.FirstWaveCount, total=info.TotalCount;
            Assert.That(firstCount,Is.InRange(4,6)); Assert.That(total-firstCount,Is.InRange(4,6));
            Assert.AreEqual(firstCount,feedback.CopyParticles(0,particles));
            float delay=info.SecondWaveDelay;
            Assert.That(delay,Is.InRange(.0275f,.0425f));
            for(uint seed=1;seed<=total;seed++)Assert.AreEqual(seed<=firstCount?0:delay,feedback.GetSpawnDelay(0,seed));
            feedback.Advance(3+delay-.001); Assert.AreEqual(firstCount,feedback.CopyParticles(0,particles));
            var first=particles[0];
            feedback.Advance(3d+delay); Assert.AreEqual(total,feedback.CopyParticles(0,particles));
            Assert.LessOrEqual(particles[0].startColor.a,first.startColor.a);
            Assert.Greater(Vector3.Distance(particles[0].position,first.position),0);
            for(int i=firstCount;i<total;i++)
            {
                Assert.Less(Vector3.Distance(particles[i].position,feedback.GetBurstInfo(0).Request.Position+feedback.GetSpawnOffset(0,particles[i].randomSeed)),1e-6);
                Assert.That(particles[i].remainingLifetime,Is.EqualTo(particles[i].startLifetime).Within(1e-6));
                Assert.AreEqual(255,particles[i].startColor.a);
            }
            feedback.FlushHaptics(); Assert.AreEqual(1,haptics.Calls.Count);
        }

        [TestCase(0)] [TestCase(1)]
        public void RandomOriginsAvoidRegularSpacingAndVaryBetweenNotes(int index)
        {
            feedback.OnJudged(index,Judgement.Perfect,3);
            var info=feedback.GetBurstInfo(0); var request=info.Request; var angles=new float[info.TotalCount];
            for(int i=0;i<angles.Length;i++)
            {
                var local=Quaternion.Inverse(request.PlaneRotation)*feedback.GetSpawnOffset(0,(uint)i+1);
                angles[i]=Mathf.Repeat(Mathf.Atan2(local.y,local.x)*Mathf.Rad2Deg,360);
            }
            Array.Sort(angles); float minGap=360,maxGap=0;
            for(int i=0;i<angles.Length;i++)
            {
                float gap=(i==angles.Length-1?angles[0]+360:angles[i+1])-angles[i];
                minGap=Mathf.Min(minGap,gap); maxGap=Mathf.Max(maxGap,gap);
            }
            Assert.Greater(maxGap-minGap,30,"The burst should not form equally spaced spokes.");
            feedback.OnJudged(index+2,Judgement.Perfect,3);
            Assert.Greater(Vector3.Distance(feedback.GetSpawnOffset(0,1),feedback.GetSpawnOffset(1,1)),.005f);
            Assert.AreNotEqual(info.SecondWaveDelay,feedback.GetBurstInfo(1).SecondWaveDelay);
        }

        [Test] public void PauseDefersSecondWaveAndRestartCancelsIt()
        {
            feedback.OnJudged(0,Judgement.Perfect,3);
            var info=feedback.GetBurstInfo(0);
            feedback.Advance(3.02); feedback.Advance(3.02);
            Assert.AreEqual(info.FirstWaveCount,feedback.CopyParticles(0,particles));
            feedback.Advance(3.05); Assert.AreEqual(info.TotalCount,feedback.CopyParticles(0,particles));
            feedback.ResetSession(); feedback.OnJudged(0,Judgement.Perfect,5);
            feedback.Advance(5.02); feedback.ResetSession(); feedback.Advance(5.1);
            Assert.AreEqual(0,feedback.ActiveParticles); Assert.AreEqual(0,feedback.ActiveBursts);
            Assert.AreEqual(0,feedback.CopyParticles(0,particles));
        }

        [Test] public void WaveCountsVaryIndependentlyAcrossNotesAndUseOnlyTheExistingPool()
        {
            var firstCounts=new HashSet<int>(); var secondCounts=new HashSet<int>(); bool unequal=false;
            for(int i=0;i<40;i++)
            {
                feedback.ResetSession(); feedback.OnJudged(i,Judgement.Perfect,3);
                var info=feedback.GetBurstInfo(0); int second=info.TotalCount-info.FirstWaveCount;
                Assert.That(info.FirstWaveCount,Is.InRange(4,6)); Assert.That(second,Is.InRange(4,6));
                Assert.AreEqual(info.FirstWaveCount,feedback.CopyParticles(0,particles));
                firstCounts.Add(info.FirstWaveCount); secondCounts.Add(second); unequal|=info.FirstWaveCount!=second;
                feedback.Advance(3.05); Assert.AreEqual(info.TotalCount,feedback.CopyParticles(0,particles));
                for(int j=0;j<info.TotalCount;j++)Assert.That(particles[j].startLifetime,Is.InRange(.18f,.27f));
            }
            CollectionAssert.AreEquivalent(new[]{4,5,6},firstCounts);
            CollectionAssert.AreEquivalent(new[]{4,5,6},secondCounts); Assert.IsTrue(unequal);
            Assert.AreEqual(32,owner.GetComponentsInChildren<ParticleSystem>().Length);
        }

        [Test] public void WarmFeedbackUpdateAllocatesNoManagedMemory()
        {
            settings.hapticsEnabled=false;
            for(int j=0;j<3;j++) { feedback.ResetSession(); feedback.OnJudged(1,Judgement.Perfect,3); feedback.Advance(3.1); }
            feedback.ResetSession();
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<40;i++) { feedback.OnJudged(i,Judgement.Perfect,3+i*.001); feedback.Advance(3.0005+i*.001); }
            long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            Assert.AreEqual(0,allocated,"Only the new feedback path is measured; test setup/renderer capture are excluded.");
        }
    }
}
