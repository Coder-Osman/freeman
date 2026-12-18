using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace Freeman.Tests
{
    public class SourceParityTests
    {
        [Serializable] sealed class Fixtures { public Fixture[] fixtures; }
        [Serializable] sealed class Fixture
        {
            public string id, revision, songJson, chartJson;
            public NoteSample[] notes;
            public TrailSample[] trails;
            public HoldSample[] holds;
            public AnimationSample[] animations;
            public HoldAnimationSample[] holdAnimations;
        }
        [Serializable] sealed class NoteSample { public int index; public Vector3 position, swing; public Vector3[] corners; }
        [Serializable] sealed class TrailSample { public double beat, heading; public Vector3 position; }
        [Serializable] sealed class HoldSample { public int index; public double beat; public Vector3 position; }
        [Serializable] sealed class HoldAnimationSample { public int index; public double remainingSeconds,approachSeconds,alpha; }

        [TestCase(0)] [TestCase(1)]
        public void HoldCursorFadeMatchesExecutedOriginalRenderBeatmap(int fixtureIndex)
        {
            var f=JsonUtility.FromJson<Fixtures>(File.ReadAllText(Path.Combine(Application.dataPath,
                "Freeman/Tests/Fixtures/source-parity.json"))).fixtures[fixtureIndex];
            Assert.IsNotEmpty(f.holdAnimations);
            foreach(var sample in f.holdAnimations)
                Assert.That(RhythmNoteVisuals.HoldOpacity(sample.remainingSeconds,sample.approachSeconds),
                    Is.EqualTo(sample.alpha).Within(1e-6),$"{f.id} hold {sample.index} remaining={sample.remainingSeconds}");
        }
        [Serializable] sealed class AnimationSample
        {
            public int index;
            public double d, alpha, tailAlpha, width, approachAlpha, approachWidth, approachScale;
            public bool white;
            public Vector3 offset;
        }

        [TestCase(0)] [TestCase(1)]
        public void AnimationFramesMatchExecutedOriginalRenderNote(int fixtureIndex)
        {
            var f=JsonUtility.FromJson<Fixtures>(File.ReadAllText(Path.Combine(Application.dataPath,
                "Freeman/Tests/Fixtures/source-parity.json"))).fixtures[fixtureIndex];
            var map=Beatmap.Parse(f.songJson,f.chartJson);
            float maxOffset=0;
            foreach(var sample in f.animations)
            {
                var note=map.Notes[sample.index];
                var animation=new RhythmNoteVisuals.Animation();
                if(sample.d<=0) animation.OnJudged(Judgement.Perfect,0);
                var frame=RhythmNoteVisuals.Evaluate(sample.d,1,-sample.d,animation,note.Swing.HasValue);
                string label=$"{f.id} note {sample.index} d={sample.d}";
                Assert.AreEqual(sample.white,frame.White,label);
                double expectedAlpha=sample.d>0 ? Mathf.SmoothStep(0,1,(float)sample.alpha) : note.Swing.HasValue
                    ? sample.alpha : (sample.alpha-sample.tailAlpha)/(1-sample.tailAlpha);
                Assert.That(frame.Alpha,Is.EqualTo(expectedAlpha).Within(1e-6),label);
                Assert.That(frame.WidthScale*RhythmNoteVisuals.SourceTargetWidth,Is.EqualTo(sample.width).Within(2e-6),label);
                // User-requested stroke scale is the explicit visual difference from source.
                Assert.That(frame.WidthScale*RhythmNoteVisuals.TargetWidth,
                    Is.EqualTo(sample.width*RhythmNoteVisuals.TargetRadius/32*1.5).Within(1e-6),label);
                if(sample.d>0)
                {
                    Assert.IsTrue(frame.ApproachVisible,label);
                    Assert.That(frame.ApproachScale,Is.EqualTo(sample.approachScale).Within(1e-5),label);
                    Assert.That(frame.Alpha,Is.EqualTo(Mathf.SmoothStep(0,1,(float)sample.approachAlpha)).Within(1e-6),label);
                    Assert.AreEqual(4,sample.approachWidth,label);
                    Assert.That(RhythmNoteVisuals.ApproachWidth,
                        Is.EqualTo(sample.approachWidth*RhythmNoteVisuals.TargetRadius/32*1.5).Within(1e-6),label);
                }
                else Assert.IsFalse(frame.ApproachVisible,label);
                float error=Vector3.Distance(sample.offset,RhythmNoteVisuals.ExitOffset(map,note,frame,.7f));
                maxOffset=Mathf.Max(maxOffset,error);
                Assert.Less(error,2e-6,label);
            }
            Directory.CreateDirectory("Logs/Freeman");
            File.WriteAllText($"Logs/Freeman/source-animation-{f.id}.txt",
                $"Upstream {f.revision}; render_note samples={f.animations.Length}; maxOffsetMetres={maxOffset}; " +
                "tap alpha normalized to zero; original duration/displacement/relative stroke curve retained; visual stroke scaled 1.5x by user request; hit origin supplied by judgement.");
        }

        [TestCase(0)] [TestCase(1)]
        public void UnityPositionsDirectionsAndContoursMatchExecutedUpstreamSource(int fixtureIndex)
        {
            var fixtures=JsonUtility.FromJson<Fixtures>(File.ReadAllText(
                Path.Combine(Application.dataPath,"Freeman/Tests/Fixtures/source-parity.json")));
            var f=fixtures.fixtures[fixtureIndex];
            var map=Beatmap.Parse(f.songJson,f.chartJson);
            float maxPosition=0,maxDirection=0,maxCorner=0;
            foreach(var sample in f.trails)
            {
                float error=Vector3.Distance(sample.position,map.TrailPosition(sample.beat,.7f));
                maxPosition=Mathf.Max(maxPosition,error);
                Assert.Less(error,.00002f,$"{f.id} trail beat {sample.beat}");
                Assert.That(map.TrailAt(sample.beat).Heading,Is.EqualTo(sample.heading).Within(1e-6));
            }
            foreach(var sample in f.notes)
            {
                var note=map.Notes[sample.index];
                float error=Vector3.Distance(sample.position,map.WorldPosition(note,note.Beat,.7f));
                maxPosition=Mathf.Max(maxPosition,error);
                Assert.Less(error,.00002f,$"{f.id} note {sample.index}");
                if(!note.Swing.HasValue)continue;
                error=Vector3.Distance(sample.swing,map.WorldSwingDirection(note));
                maxDirection=Mathf.Max(maxDirection,error);
                Assert.Less(error,.00002f,$"{f.id} flick direction {sample.index}");
                var rotation=RhythmNoteVisuals.Rotation(map,note,note.Beat,.7f);
                var corners=RhythmNoteVisuals.Outline(true);
                for(int i=0;i<corners.Length;i++)
                {
                    error=Vector3.Distance(sample.corners[i],rotation*corners[i]*.65f);
                    maxCorner=Mathf.Max(maxCorner,error);
                    Assert.Less(error,.00002f,$"{f.id} flick {sample.index} corner {i}");
                }
            }
            foreach(var sample in f.holds)
            {
                float error=Vector3.Distance(sample.position,map.WorldPosition(map.Notes[sample.index],sample.beat,.7f));
                maxPosition=Mathf.Max(maxPosition,error);
                Assert.Less(error,.00002f,$"{f.id} hold {sample.index} beat {sample.beat}");
            }
            Directory.CreateDirectory("Logs/Freeman");
            File.WriteAllText($"Logs/Freeman/source-parity-{f.id}.txt",
                $"Upstream {f.revision}; notes={f.notes.Length}; trails={f.trails.Length}; holds={f.holds.Length}; maxPositionMetres={maxPosition}; maxDirection={maxDirection}; maxCornerMetres={maxCorner}");
        }

        [Test] public void FlickHoldUsesCircleAfterHitAndKeepsHeadOrientationFixed()
        {
            string content=Path.Combine(Application.dataPath,"Freeman/Content/Kaiteitan");
            var map=Beatmap.Parse(File.ReadAllText(content+"/index.json"),File.ReadAllText(content+"/ovo.json"));
            foreach(var note in map.Notes)
            {
                if(!note.Swing.HasValue || note.Hold.Length<2)continue;
                Assert.IsFalse(RhythmNoteVisuals.ShowHoldCursor(note,NoteState.Pending));
                Assert.IsTrue(RhythmNoteVisuals.ShowHoldCursor(note,NoteState.Holding));
                Assert.IsTrue(RhythmNoteVisuals.ShowHoldCursor(note,NoteState.Hit));
                var start=RhythmNoteVisuals.Rotation(map,note,note.Beat,.7f);
                for(double beat=note.Beat;beat<=note.EndBeat;beat+=.05)
                    Assert.Less(Quaternion.Angle(start,RhythmNoteVisuals.Rotation(map,note,beat,.7f)),.001f);
            }
        }

        [Test] public void HoldCompletionFeedbackRemainsAtEndpoint()
        {
            var note=new Beatmap.Note {Beat=68,Hold=new[]{new Beatmap.Point{Beat=68},new Beatmap.Point{Beat=70}}};
            Assert.AreEqual(68,RhythmNoteVisuals.VisualSampleBeat(note,NoteState.Pending,67));
            Assert.AreEqual(69,RhythmNoteVisuals.VisualSampleBeat(note,NoteState.Holding,69));
            Assert.AreEqual(70,RhythmNoteVisuals.VisualSampleBeat(note,NoteState.Hit,70.1));
        }
    }
}
