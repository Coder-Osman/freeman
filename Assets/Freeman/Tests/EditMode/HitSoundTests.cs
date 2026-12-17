using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Freeman.Tests
{
    public class HitSoundTests
    {
        Scene preview;
        RhythmGame game;

        [OneTimeSetUp] public void OpenPrototype()
        {
            preview = EditorSceneManager.OpenPreviewScene("Assets/Freeman/Scenes/RhythmPrototype.unity");
            game = preview.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<RhythmGame>()).Single();
        }

        [OneTimeTearDown] public void ClosePrototype()
        {
            if (preview.IsValid()) EditorSceneManager.ClosePreviewScene(preview);
        }

        [TestCase(false, "Tap")]
        [TestCase(true, "Flick")]
        public void SceneReferencesPreloadedPcm(bool flick, string name)
        {
            var clip = flick ? game.flickHitSound : game.tapHitSound;
            Assert.IsNotNull(clip);
            Assert.AreEqual("Assets/Freeman/Content/HitSounds/" + name + ".wav", AssetDatabase.GetAssetPath(clip));
            Assert.AreEqual(AudioClipLoadType.DecompressOnLoad, clip.loadType);
            Assert.AreEqual(AudioCompressionFormat.PCM, (AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clip)) as AudioImporter).defaultSampleSettings.compressionFormat);
            Assert.IsTrue(clip.preloadAudioData);
            Assert.IsTrue(clip.LoadAudioData());
            var samples = new float[clip.samples * clip.channels];
            Assert.IsTrue(clip.GetData(samples, 0));
            Assert.IsTrue(samples.Any(sample => Mathf.Abs(sample) > .1f));
            Assert.That(game.hitSoundVolume, Is.InRange(.01f, 1f));
        }

        [TestCase(Judgement.Perfect)]
        [TestCase(Judgement.Good)]
        public void FullChartUsesHeadActionIncludingFlickHolds(Judgement judgement)
        {
            var map = Beatmap.Parse(game.songMetadata.text, game.beatmapJson.text);
            Assert.IsTrue(map.Notes.Any(note => note.Hold.Length > 1 && note.Swing.HasValue));
            foreach (var note in map.Notes)
            {
                var head = note.Hold.Length > 1 ? Judgement.HoldStart : judgement;
                Assert.AreSame(note.Swing.HasValue ? game.flickHitSound : game.tapHitSound, game.HitSoundFor(note, head));
            }
        }

        [TestCase(Judgement.Miss)]
        [TestCase(Judgement.HoldComplete)]
        [TestCase(Judgement.HoldBreak)]
        public void NonHeadEventsStaySilent(Judgement judgement)
        {
            Assert.IsNull(game.HitSoundFor(new Beatmap.Note(), judgement));
            Assert.IsNull(game.HitSoundFor(new Beatmap.Note { Swing = 0 }, judgement));
        }

        [Test] public void RecordingMixPlacesChordsAndFlicksAtTheirExactSamples()
        {
            var tap=AudioClip.Create("tap",16,1,8000,false); var flick=AudioClip.Create("flick",16,1,8000,false);
            AudioClip mix=null;
            try
            {
                var pulse=new float[16]; pulse[0]=.4f; tap.SetData(pulse,0); pulse[0]=.6f; flick.SetData(pulse,0);
                var map=Beatmap.Parse("{\"bpm\":120,\"offset\":125}","{\"ar\":600,\"notes\":[{\"t\":0,\"x\":0,\"y\":0,\"hold\":[{\"t\":1,\"x\":20,\"y\":0}]},{\"t\":0,\"x\":1,\"y\":0,\"swing\":90},{\"t\":0.25,\"x\":0,\"y\":0,\"swing\":0}]}");
                Assert.IsNull(game.HitSoundFor(map.Notes[0], Judgement.HoldComplete));
                mix=RecordingHitTrack.Build(map,tap,flick,.5f,out double start);
                Assert.AreEqual(.125,start); var pcm=new float[mix.samples]; Assert.IsTrue(mix.GetData(pcm,0));
                Assert.That(pcm[0],Is.EqualTo(.5f).Within(.0001f));
                Assert.That(pcm[1000],Is.EqualTo(.3f).Within(.0001f));
                Assert.That(pcm[4000], Is.Zero);
                Assert.AreEqual(2,pcm.Count(value=>Mathf.Abs(value)>.0001f));
            }
            finally { if(mix)Object.DestroyImmediate(mix); Object.DestroyImmediate(tap); Object.DestroyImmediate(flick); }
        }
    }
}
