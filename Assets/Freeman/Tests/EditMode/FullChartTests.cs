using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Freeman.Tests
{
    public class FullChartTests
    {
        static Beatmap FullMap()
        {
            string folder=Path.Combine(Application.dataPath,"Freeman/Content/UmiyuriKaiteitan");
            return Beatmap.Parse(File.ReadAllText(folder+"/index.json"),File.ReadAllText(folder+"/ovo.json"));
        }

        [Test] public void MeinichiResourcesLoadCompleteChartWithinAudioLength()
        {
            const string folder="FreemanSongs/Meinichi/";
            var metadata=Resources.Load<TextAsset>(folder+"index");
            var chart=Resources.Load<TextAsset>(folder+"liberity");
            var music=Resources.Load<AudioClip>(folder+"Meinichi");
            var cover=Resources.Load<Texture2D>(folder+"Cover");
            Assert.NotNull(metadata);
            Assert.NotNull(chart);
            Assert.NotNull(music);
            Assert.NotNull(cover);
            var map=Beatmap.Parse(metadata.text,chart.text);
            var start = map.TrailAt(map.StartBeat);
            Assert.AreEqual(.4, start.X, 1e-6);
            Assert.AreEqual(5.7, start.Y, 1e-6);
            Assert.AreEqual(35, start.Heading, 1e-6);
            Assert.AreEqual(1117,map.Notes.Length);
            Assert.AreEqual(117,map.Notes.Count(note=>note.Hold.Length>1));
            Assert.AreEqual(592,map.EndBeat);
            Assert.Less(map.BeatToSeconds(map.EndBeat),music.length);
        }

        [Test] public void CompleteUpstreamChartRetainsAllNotesAndTiming()
        {
            var map=FullMap();
            Assert.AreEqual(310,map.Notes.Length);
            Assert.AreEqual(44,map.Notes.Count(n=>n.Hold.Length>1));
            Assert.AreEqual(132,map.Notes.Count(n=>n.Swing.HasValue));
            Assert.AreEqual(300,map.EndBeat);
            Assert.AreEqual(77,map.BeatToSeconds(map.EndBeat));
            Assert.AreEqual(2,map.OffsetSeconds);
        }

        [TestCase(0)] [TestCase(47)] [TestCase(210)]
        public void FullChartStartingPoseMatchesActualHeadWithoutTeleport(float headYaw)
        {
            var map=FullMap();
            var head=new Vector3(3,1.65f,-2);
            var field=RhythmStage.PlayfieldPose(map,head,headYaw,-2,.7f);
            double beat=map.SecondsToBeat(-2);
            var predicted=field.position+field.rotation*(map.TrailPosition(beat,.7f)+Vector3.up*.05f);
            var orientation=field.rotation*Quaternion.Euler(0,(float)map.TrailAt(beat).Heading,0);
            Assert.Less(Vector3.Distance(head,predicted),1e-5);
            Assert.Less(Quaternion.Angle(Quaternion.Euler(0,headYaw,0),orientation),.001);
        }

        [Test] public void Entire310ChartCanFinishThroughNormalWorldJudge()
        {
            var map=FullMap();var judge=new RhythmJudge(map,.7f);
            var off=new HandSample(false,Vector3.zero,Vector3.zero,.005f);
            for(int frame=0;frame<=15600;frame++)
            {
                double seconds=frame*.005,beat=map.SecondsToBeat(seconds);
                var hands=new[]{off,off};
                for(int h=0;h<2;h++)
                {
                    // A flick can be authored on a held path at the same contact point.
                    int index=Array.FindIndex(map.Notes,n=>n.RightHand==(h==1)&&Math.Abs(map.BeatToSeconds(n.Beat)-seconds)<.0026&&judge.States[Array.IndexOf(map.Notes,n)]==NoteState.Pending);
                    if(index<0)index=Array.FindIndex(map.Notes,n=>n.RightHand==(h==1)&&n.Beat<=beat&&seconds<=map.BeatToSeconds(n.EndBeat)+.006&&judge.States[Array.IndexOf(map.Notes,n)]==NoteState.Holding);
                    if(index<0)continue;
                    var note=map.Notes[index];var p=map.WorldPosition(note,beat,.7f);
                    if(!note.Swing.HasValue && note.Hold.Length<=1)
                    {
                        const float speed=1.2f;
                        var direction=Vector3.forward;
                        var position=p-direction*speed*RhythmJudge.DefaultTapPredictionSeconds;
                        hands[h]=new HandSample(true,position,position-direction*speed*.005f,.005f,true);
                    }
                    else hands[h]=new HandSample(true,p,p-map.WorldSwingDirection(note)*.03f,.005f,true);
                }
                judge.Step(seconds,hands[0],hands[1]);
            }
            Assert.AreEqual(310,judge.Perfect+judge.Good);
            var unfinished = map.Notes.Where((note, index) => note.Hold.Length > 1 && judge.States[index] != NoteState.Hit);
            Assert.AreEqual(44,judge.HoldsCompleted, string.Join(", ", unfinished.Select(note => $"{note.Beat}–{note.EndBeat}")));
            Assert.AreEqual(0,judge.Misses);Assert.AreEqual(0,judge.HoldsBroken);
            Assert.AreEqual(judge.Perfect*1000+judge.Good*600+44*500,judge.Score);
        }
    }
}
