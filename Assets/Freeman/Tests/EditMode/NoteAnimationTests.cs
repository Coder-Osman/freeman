using NUnit.Framework;
using UnityEngine;

namespace Freeman.Tests
{
    public class NoteAnimationTests
    {
        [Test] public void ChordsUseExactStartBeatsIncludingHoldsAndIgnoringTails()
        {
            var map = Beatmap.Parse(@"{'bpm':120,'offset':0,'x':0,'y':0,'o':0}",
                @"{'ar':700,'trail':[{'t':0}],'notes':[
                    {'t':2,'x':0,'y':0},
                    {'t':1,'x':-20,'y':0,'hold':[{'t':2,'x':-10,'y':10}]},
                    {'t':1,'x':20,'y':0,'swing':90,'rh':true},
                    {'t':2.000001,'x':0,'y':10},
                    {'t':3,'x':0,'y':0}, {'t':3,'x':10,'y':0}, {'t':3,'x':20,'y':0}
                ]}");
            var expected = new[] { true, true, false, false, true, true, true };
            for (int i = 0; i < expected.Length; i++)
                Assert.AreEqual(expected[i], map.IsChordHead(i), $"Sorted head {i}");
            Assert.IsFalse(Map().IsChordHead(0));
        }

        [Test] public void GoldRibbonsRequireTwoHoldHeadsAtTheSameBeat()
        {
            var map = Beatmap.Parse(@"{'bpm':120,'offset':0}",
                @"{'ar':700,'notes':[
                    {'t':1,'x':0,'y':0,'hold':[{'t':3,'x':0,'y':10}]},
                    {'t':1,'x':10,'y':0},
                    {'t':2,'x':10,'y':0,'hold':[{'t':4,'x':0,'y':0}]},
                    {'t':2,'x':0,'y':0,'swing':90},
                    {'t':3,'x':10,'y':0,'hold':[{'t':4,'x':10,'y':0}]},
                    {'t':4,'x':-10,'y':0,'hold':[{'t':5,'x':0,'y':0}]},
                    {'t':4,'x':0,'y':0},
                    {'t':4,'x':10,'y':0,'swing':90,'hold':[{'t':6,'x':10,'y':10}]}
                ]}");
            for (int i = 0; i < map.Notes.Length; i++)
            {
                Assert.AreEqual(i != 4, map.IsChordHead(i), $"Head {i}");
                Assert.AreEqual(i == 5 || i == 7, map.IsPairedHold(i), $"Ribbon {i}");
            }
        }

        [TestCase(false, false)] [TestCase(false, true)]
        [TestCase(true, false)] [TestCase(true, true)]
        public void IceMeshHasCompleteNonDegenerateTriangles(bool flick, bool rail)
        {
            var mesh = new IceNoteGeometry(flick, rail);
            Assert.AreEqual(mesh.Points.Count, mesh.Colors.Count);
            Assert.AreEqual(mesh.Points.Count, mesh.GoldColors.Count);
            Assert.IsTrue(mesh.GoldColors.TrueForAll(c => c.x > c.y && c.y > c.z));
            Assert.AreEqual(mesh.Points.Count, mesh.UV.Count);
            Assert.Greater(mesh.Triangles.Count, 0);
            Assert.AreEqual(0, mesh.Triangles.Count % 3);
            for (int i = 0; i < mesh.Triangles.Count; i += 3)
            {
                Vector3 a = mesh.Points[mesh.Triangles[i]];
                Vector3 b = mesh.Points[mesh.Triangles[i + 1]];
                Vector3 c = mesh.Points[mesh.Triangles[i + 2]];
                Assert.Greater(Vector3.Cross(b - a, c - a).sqrMagnitude, 1e-12f);
            }
            if (!rail)
            {
                Assert.Greater(mesh.SolidIndexCount, 0);
                Assert.Less(mesh.SolidIndexCount, mesh.Triangles.Count);
                Assert.AreEqual(0, mesh.SolidIndexCount % 3);
                Assert.IsTrue(mesh.Points.Exists(v => v.z <= -.1f));
                Assert.IsTrue(mesh.Points.Exists(v => v.z >= .25f));
                return;
            }
            Assert.AreEqual(0, mesh.SolidIndexCount);
            Assert.AreEqual(0f, mesh.UV[0].x);
            Assert.AreEqual(1f, mesh.UV[mesh.UV.Count - 1].x);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BothBevelsShareTheGlassRampAndTheClosingRailIsIndependent(bool flick)
        {
            var rail = new IceNoteGeometry(flick, true);
            Assert.IsTrue(rail.UV.TrueForAll(uv => uv.y == 2 || uv.y == 3));
            var body = new IceNoteGeometry(flick, false);
            // UV.x == 1 marks the seam of each complete band, excluding
            // the arrow, centre marks and individual crystal flecks.
            bool outer = false, inner = false, middle = false;
            for (int i = 0; i < body.Points.Count; ++i)
            {
                if (body.UV[i].x != 1 || body.UV[i].y == 1) continue;
                var p = body.Points[i];
                if (p.y < .60f) continue;
                Assert.AreEqual(-1, body.UV[i].y);
                if (p.z > -.117f) middle = true;
                else if (p.y > (flick ? 1f : .86f)) outer = true;
                else inner = true;
            }
            Assert.IsTrue(outer && middle && inner);
        }

        [TestCase(false, .078f)] [TestCase(true, .065f)]
        public void PureResizesOnlyTapAndClosesOnItsVisibleEdge(bool flick, float display)
        {
            const float radius = .065f;
            Assert.That(IceNoteSkin.DisplayRadius(radius, flick), Is.EqualTo(display).Within(1e-6));
            Assert.That(IceNoteSkin.RailRadius(radius, flick, RhythmNoteVisuals.ApproachEndScale),
                Is.EqualTo(display).Within(1e-6));
            Assert.That(IceNoteSkin.RailRadius(radius, flick, RhythmNoteVisuals.ApproachStartScale),
                Is.EqualTo(display + 4.1f * radius).Within(1e-6));
        }

        [Test] public void PureSharesMeshesAndKeepsOpacityPerHead()
        {
            Assert.IsNull(IceNoteSkin.Create(false));
            var shader = Resources.Load<Shader>("Freeman/IceNote");
            Assert.IsNotNull(shader);
            Assert.IsNotNull(Resources.Load<Shader>("Freeman/IceShard"));
            if (!shader.isSupported) Assert.Ignore("Graphics device does not support the ice shader.");
            using var skin = IceNoteSkin.Create(true);
            var root = new GameObject("Pure test");
            var material = new Material(shader);
            try
            {
                var a = new RhythmNoteVisuals.Head(root.transform, material, false, .065f, skin, gold: true);
                var b = new RhythmNoteVisuals.Head(root.transform, material, false, .065f, skin);
                var block = new MaterialPropertyBlock();
                a.Draw(new RhythmNoteVisuals.Frame(true, true, false, 1, 1.1f, 1, 0), block);
                b.Draw(new RhythmNoteVisuals.Frame(true, false, true, 0, 1.1f, 2.5f, 0), block);
                var target = a.Glyph.Find("Hit target").GetComponent<MeshRenderer>();
                var faded = b.Glyph.Find("Hit target").GetComponent<MeshRenderer>();
                Assert.AreSame(target.GetComponent<MeshFilter>().sharedMesh, faded.GetComponent<MeshFilter>().sharedMesh);
                Assert.AreSame(target.sharedMaterial, faded.sharedMaterial);
                Assert.AreEqual(2, target.sharedMaterials.Length);
                Assert.That(target.sharedMaterials[1].GetInt("_ZWrite"), Is.Zero, "The halo must not block the guide behind it");
                Assert.That(a.Glyph.Find("Shrinking approach").GetComponent<Renderer>().sharedMaterial.GetInt("_ZWrite"), Is.Zero);
                Assert.IsTrue(target.enabled);
                Assert.IsFalse(faded.enabled);
                Assert.IsFalse(b.Glyph.Find("Shrinking approach").GetComponent<Renderer>().enabled);
                Assert.That(a.Glyph.Find("Shrinking approach").localScale.x, Is.EqualTo(.078f).Within(1e-6));
                a.Glyph.Find("Shrinking approach").GetComponent<Renderer>().GetPropertyBlock(block);
                Assert.AreEqual(1f, block.GetFloat("_Gold"));
                target.GetPropertyBlock(block);
                Assert.AreEqual(1f, block.GetFloat("_Gold"));
                Assert.AreEqual((Color32)IceNoteSkin.Gold, (Color32)block.GetColor("_BaseColor"));
                faded.GetPropertyBlock(block);
                Assert.AreEqual(0f, block.GetFloat("_Gold"));
                Assert.That(RhythmNoteVisuals.SourceWidth(faded, block),
                    Is.EqualTo(2.5f * RhythmNoteVisuals.TargetWidth).Within(1e-6));

                var hit = new RhythmNoteVisuals.Frame(true, false, true, .65f, 1.1f, 2.5f, 0);
                a.Draw(hit, block);
                b.Draw(hit, block);
                target.GetPropertyBlock(block);
                var white = block.GetColor("_BaseColor");
                Assert.AreEqual((Color32)Color.white, (Color32)new Color(white.r, white.g, white.b));
                Assert.AreEqual(.65f, white.a);
                Assert.AreEqual(1f, block.GetVector("_Ice").y);
                faded.GetPropertyBlock(block);
                Assert.AreEqual(white, block.GetColor("_BaseColor"));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(material);
            }
        }

        [TestCase(.5)] [TestCase(1)] [TestCase(3)]
        public void IceRailClosesMonotonicallyWithoutChangingJudgement(double speed)
        {
            const double authored = .665;
            double lead = authored / speed;
            var animation = new RhythmNoteVisuals.Animation();
            animation.BeginApproach(lead);
            float previous = RhythmNoteVisuals.ApproachStartScale;
            for (int i = 0; i <= 1000; i++)
            {
                double remaining = (1000 - i) * lead / 1000;
                var frame = RhythmNoteVisuals.Evaluate(remaining, authored, -remaining, animation, true, lead);
                float scale = IceNoteSkin.ClosedScale(frame.ApproachScale);
                Assert.LessOrEqual(scale, previous);
                if (i <= 880) Assert.That(scale, Is.EqualTo(frame.ApproachScale).Within(1e-6));
                Assert.IsFalse(frame.White);
                previous = scale;
            }
            Assert.AreEqual(1f, previous);
            Assert.IsFalse(animation.HasHeadResult);
            animation.OnJudged(Judgement.Miss, .1);
            var miss = RhythmNoteVisuals.Evaluate(-.1, authored, .1, animation, true, lead);
            Assert.IsFalse(miss.ApproachVisible);
            Assert.IsFalse(miss.White);
            Assert.AreEqual(0f, miss.OffsetInReach);
        }

        [TestCase(.5, false)] [TestCase(.5, true)] [TestCase(2, false)] [TestCase(2, true)]
        public void ScrollSpeedOnlyChangesEntry(double speed, bool flick)
        {
            const double authored = .6;
            double lead = authored / speed;
            var animation = new RhythmNoteVisuals.Animation();
            RhythmNoteVisuals.Frame Sample(double until) => RhythmNoteVisuals.Evaluate(until, authored, -until, animation, flick, lead);
            Assert.IsFalse(Sample(lead + .001).Visible);
            animation.BeginApproach(lead);
            Assert.IsTrue(Sample(lead).Visible);
            Assert.AreEqual(0, Sample(lead).Alpha);
            Assert.That(Sample(lead / 2).Alpha, Is.EqualTo(.5f).Within(1e-6));
            Assert.That(Sample(lead / 2).ApproachScale, Is.EqualTo(3.1f).Within(1e-6));
            Assert.AreEqual(1, Sample(0).Alpha);
            animation.OnJudged(Judgement.Perfect, 0);
            Assert.AreEqual(RhythmNoteVisuals.Evaluate(-.06, authored, .06, animation, flick), Sample(-.06));
        }

        [TestCase(false)] [TestCase(true)]
        public void FirstSampleInsideApproachIsTransparentAndHitTimeDoesNotMove(bool flick)
        {
            var animation = new RhythmNoteVisuals.Animation();
            animation.BeginApproach(.57);
            var first = RhythmNoteVisuals.Evaluate(.57,.6,0,animation,flick);
            Assert.IsTrue(first.Visible);
            Assert.AreEqual(0,first.Alpha);
            animation.BeginApproach(.513);
            var next = RhythmNoteVisuals.Evaluate(.513,.6,.057,animation,flick);
            Assert.That(next.Alpha,Is.EqualTo(.028f).Within(1e-6));
            Assert.AreEqual(RhythmNoteVisuals.ApproachScale(.513,.6),next.ApproachScale);
            Assert.AreEqual(1,RhythmNoteVisuals.Evaluate(0,.6,.57,animation,flick).Alpha);
        }

        [Test] public void DefaultHoldRibbonThicknessMatchesOriginalSourceRatio()
        {
            Assert.That(RhythmNoteVisuals.HoldRibbonWidthAt(RhythmNoteVisuals.TargetRadius), Is.EqualTo(.04875f).Within(1e-6));
            Assert.That(RhythmNoteVisuals.HoldRibbonWidthAt(.13f), Is.EqualTo(.0975f).Within(1e-6));
        }

        [Test] public void OutlineThicknessAppliesRequestedBoostToSourceStrokeRatio()
        {
            // Source fl=320, radius=.1, depth=1: radius=32px, stroke=8px.
            Assert.That(RhythmNoteVisuals.TargetWidth/RhythmNoteVisuals.TargetRadius,Is.EqualTo(1.5f*8f/32f).Within(1e-6));
            Assert.That(RhythmNoteVisuals.TargetWidth,Is.EqualTo(.024375f).Within(1e-6));
            Assert.That(RhythmNoteVisuals.ApproachWidth,Is.EqualTo(.0121875f).Within(1e-6));
            Assert.That(RhythmNoteVisuals.ApproachWidth,Is.EqualTo(RhythmNoteVisuals.TargetWidth/2).Within(1e-6));
        }

        [TestCase(.0325f,.5f)] [TestCase(.065f,1f)] [TestCase(.13f,2f)]
        public void AdjustableRadiusScalesHeadStrokes(float radius,float expectedScale)
        {
            Assert.That(RhythmNoteVisuals.RadiusScale(radius),Is.EqualTo(expectedScale).Within(1e-6));
            Assert.That(RhythmNoteVisuals.TargetWidthAt(radius),Is.EqualTo(RhythmNoteVisuals.TargetWidth*expectedScale).Within(1e-6));
            Assert.That(RhythmNoteVisuals.ApproachWidthAt(radius),Is.EqualTo(RhythmNoteVisuals.ApproachWidth*expectedScale).Within(1e-6));
        }

        [TestCase(false)] [TestCase(true)]
        public void NoteShapeUsesConfiguredRadius(bool flick)
        {
            const float radius = .13f, width = .03f;
            var parent = new GameObject("Radius test");
            try
            {
                var line = RhythmNoteVisuals.Shape("Note", parent.transform, null, flick, width, radius);
                var outline = RhythmNoteVisuals.Outline(flick);
                float scale = radius / .1f;
                Assert.AreEqual(width, line.widthMultiplier);
                Assert.AreEqual(outline.Length, line.positionCount);
                for (int index = 0; index < outline.Length; index++)
                    Assert.That(Vector3.Distance(line.GetPosition(index), outline[index] * scale), Is.LessThan(1e-6f));
            }
            finally { Object.DestroyImmediate(parent); }
        }

        [TestCase(false,Judgement.Perfect)] [TestCase(true,Judgement.Perfect)]
        [TestCase(false,Judgement.Good)] [TestCase(true,Judgement.Good)]
        public void SuccessfulHitImmediatelyJumpsToSourceTwentyPixelStroke(bool flick,Judgement judgement)
        {
            var animation=new RhythmNoteVisuals.Animation();
            var pending=RhythmNoteVisuals.Evaluate(.001,.75,0,animation,flick);
            animation.OnJudged(judgement,0);
            var hit=RhythmNoteVisuals.Evaluate(0,.75,0,animation,flick);
            Assert.AreEqual(1,pending.WidthScale);
            Assert.That(hit.WidthScale/pending.WidthScale,Is.EqualTo(20f/8f).Within(1e-6));
            Assert.That(RhythmNoteVisuals.TargetWidth*hit.WidthScale,Is.EqualTo(.0609375f).Within(1e-6));
            Assert.IsTrue(hit.White); Assert.AreEqual(1,hit.Alpha);
            Assert.IsFalse(hit.ApproachVisible);
            float previous=hit.WidthScale;
            for(int i=1;i<=150;i++)
            {
                var frame=RhythmNoteVisuals.Evaluate(-i*.001,.75,i*.001,animation,flick);
                Assert.Less(frame.WidthScale,previous); previous=frame.WidthScale;
            }
            animation=default;
            Assert.AreEqual(1,RhythmNoteVisuals.Evaluate(.1,.75,0,animation,flick).WidthScale);
        }

        static Beatmap Map(int? swing = null) => Beatmap.Parse(
            "{\"bpm\":240,\"offset\":2000,\"x\":2.6,\"y\":0.3,\"o\":165}",
            "{\"ar\":750,\"trail\":[{\"t\":0}],\"notes\":[{\"t\":4,\"x\":25,\"y\":-30"+
            (swing.HasValue ? ",\"swing\":"+swing.Value : "")+"}]}");

        [TestCase(-.1)] [TestCase(0)] [TestCase(.1)]
        public void OnlyActualSuccessStartsExitAtItsOwnSongTime(double error)
        {
            var map=Map(); var note=map.Notes[0]; double hit=map.BeatToSeconds(note.Beat)+error;
            var animation=new RhythmNoteVisuals.Animation();
            var pending=RhythmNoteVisuals.Evaluate(-error,.75,hit,animation,false);
            Assert.IsFalse(pending.White); Assert.AreEqual(0,pending.OffsetInReach);
            animation.OnJudged(Judgement.Good,hit);
            var first=RhythmNoteVisuals.Evaluate(-error,.75,hit,animation,false);
            Assert.IsTrue(first.White); Assert.AreEqual(1,first.Alpha);
            Assert.IsFalse(first.ApproachVisible); Assert.AreEqual(0,first.OffsetInReach);
            var halfway=RhythmNoteVisuals.Evaluate(-error-.075,.75,hit+.075,animation,false);
            Assert.That(halfway.OffsetInReach,Is.EqualTo(.2).Within(1e-6));
        }

        [TestCase(false)] [TestCase(true)]
        public void ExitFadesContinuouslyToZeroAndRetainsSourceDistance(bool flick)
        {
            var animation=new RhythmNoteVisuals.Animation(); animation.OnJudged(Judgement.Perfect,0);
            float previous=1;
            for(int i=0;i<=100;i++)
            {
                double seconds=.15*i/100;
                var frame=RhythmNoteVisuals.Evaluate(-seconds,.75,seconds,animation,flick);
                Assert.LessOrEqual(frame.Alpha,previous); previous=frame.Alpha;
                Assert.That(frame.OffsetInReach,Is.EqualTo(2*seconds/.75).Within(1e-6));
            }
            var tail=RhythmNoteVisuals.Evaluate(-.15,.75,.15,animation,flick);
            Assert.That(tail.Alpha,Is.EqualTo(0).Within(1e-7));
            Assert.That(tail.OffsetInReach*.7,Is.EqualTo(.28).Within(1e-6));
            Assert.That(tail.WidthScale,Is.EqualTo(flick ? .5 : .744545).Within(1e-5));
            Assert.IsFalse(RhythmNoteVisuals.Evaluate(-.151,.75,.151,animation,flick).Visible);
        }

        [TestCase(0)] [TestCase(90)] [TestCase(180)] [TestCase(270)]
        public void FlickTranslatesAlongAuthoredDirectionWithoutRotating(int swing)
        {
            var map=Map(swing); var note=map.Notes[0];
            var animation=new RhythmNoteVisuals.Animation(); animation.OnJudged(Judgement.Perfect,0);
            var frame=RhythmNoteVisuals.Evaluate(-.075,.75,.075,animation,true);
            var offset=RhythmNoteVisuals.ExitOffset(map,note,frame,.7f);
            Assert.Less(Vector3.Distance(offset,map.WorldSwingDirection(note)*.14f),1e-6);
            var rotation=RhythmNoteVisuals.Rotation(map,note,note.Beat,.7f);
            Assert.Less(Vector3.Distance(rotation*Vector3.up,offset.normalized),1e-6);
            Assert.Less(Quaternion.Angle(rotation,RhythmNoteVisuals.Rotation(map,note,99,.7f)),.001f);
            // Turning the player transforms the entire playfield; it never changes a head's direction.
            var turned=Quaternion.Euler(0,137,0);
            Assert.Less(Vector3.Distance(turned*offset,(turned*rotation*Vector3.up)*.14f),1e-6);
        }

        [Test] public void TapRecoilFollowsFixedOutwardNormal()
        {
            var map=Map(); var note=map.Notes[0];
            var animation=new RhythmNoteVisuals.Animation(); animation.OnJudged(Judgement.Perfect,0);
            var frame=RhythmNoteVisuals.Evaluate(-.075,.75,.075,animation,false);
            var offset=RhythmNoteVisuals.ExitOffset(map,note,frame,.7f);
            var outward=(map.WorldPosition(note,note.Beat,.7f)-map.TrailPosition(note.Beat,.7f)).normalized;
            Assert.Less(Vector3.Distance(offset,outward*.14f),1e-6);
        }

        [Test] public void LatePendingStopsAtSourceRingSizeAndMissFadesInPlace()
        {
            var animation=new RhythmNoteVisuals.Animation();
            var pending=RhythmNoteVisuals.Evaluate(-.1,.75,3.1,animation,true);
            Assert.AreEqual(1.1f,pending.ApproachScale); Assert.AreEqual(1,pending.Alpha);
            Assert.IsTrue(pending.ApproachVisible); Assert.IsFalse(pending.White);
            animation.OnJudged(Judgement.Miss,3.15);
            var missed=RhythmNoteVisuals.Evaluate(-.225,.75,3.225,animation,true);
            Assert.IsFalse(missed.White); Assert.AreEqual(0,missed.OffsetInReach);
            Assert.AreEqual(1,missed.WidthScale);
            Assert.That(missed.Alpha,Is.EqualTo(.5).Within(1e-6));
        }

        [Test] public void PauseFreezesFrameAndResetClearsEveryEvent()
        {
            var animation=new RhythmNoteVisuals.Animation(); animation.OnJudged(Judgement.Perfect,3);
            var paused=RhythmNoteVisuals.Evaluate(-.05,.75,3.05,animation,true);
            for(int i=0;i<10;i++) Assert.AreEqual(paused,RhythmNoteVisuals.Evaluate(-.05,.75,3.05,animation,true));
            Assert.Less(RhythmNoteVisuals.Evaluate(-.1,.75,3.1,animation,true).Alpha,paused.Alpha);
            animation=default;
            Assert.IsFalse(animation.HasHeadResult);
            var restart=RhythmNoteVisuals.Evaluate(.75,.75,2.25,animation,true);
            Assert.IsFalse(restart.White); Assert.AreEqual(0,restart.Alpha); Assert.AreEqual(0,restart.OffsetInReach);
        }

        [TestCase(Judgement.HoldComplete)] [TestCase(Judgement.HoldBreak)]
        public void HoldResultNeverRestartsHeadExit(Judgement result)
        {
            var animation=new RhythmNoteVisuals.Animation(); animation.OnJudged(Judgement.Perfect,3);
            animation.OnJudged(result,5);
            Assert.AreEqual(3,animation.HeadSeconds);
            Assert.IsFalse(RhythmNoteVisuals.Evaluate(-2,.75,5,animation,true).Visible);
            Assert.AreEqual(0,RhythmNoteVisuals.HoldOpacity(5-5.075,.75));
        }

        [TestCase(.3,1)] [TestCase(.15,1)] [TestCase(.075,.5)]
        [TestCase(.001,.006666667)] [TestCase(0,0)] [TestCase(-.075,0)]
        public void HoldCursorFadesBeforeEndpointAndIsTransparentAtAndAfterIt(double remaining,double expected)
        {
            Assert.That(RhythmNoteVisuals.HoldOpacity(remaining,.75),Is.EqualTo(expected).Within(1e-6));
        }

        [Test] public void HoldCursorFadeFreezesWithSongTimeAndScalesWithApproach()
        {
            const double end=10,pausedSongSeconds=9.925;
            float alpha=RhythmNoteVisuals.HoldOpacity(end-pausedSongSeconds,.75);
            Assert.That(alpha,Is.EqualTo(.5).Within(1e-6));
            for(int i=0;i<10;i++) Assert.AreEqual(alpha,RhythmNoteVisuals.HoldOpacity(end-pausedSongSeconds,.75));
            Assert.Less(RhythmNoteVisuals.HoldOpacity(end-9.95,.75),alpha);
            Assert.That(RhythmNoteVisuals.HoldOpacity(.04,.4),Is.EqualTo(.5).Within(1e-6));
        }

        [Test] public void HoldingCursorAndDepartingHeadCanCoexist()
        {
            var note=new Beatmap.Note{Beat=4,Hold=new[]{new Beatmap.Point{Beat=4},new Beatmap.Point{Beat=8}}};
            var animation=new RhythmNoteVisuals.Animation(); animation.OnJudged(Judgement.Perfect,3);
            Assert.IsTrue(RhythmNoteVisuals.ShowHoldCursor(note,NoteState.Holding));
            Assert.IsTrue(RhythmNoteVisuals.Evaluate(-.05,.75,3.05,animation,true).Visible);
            Assert.AreEqual(5,RhythmNoteVisuals.VisualSampleBeat(note,NoteState.Holding,5));
        }
    }
}
