#if UNITY_EDITOR
using System;
using UnityEngine;

namespace Freeman
{
    public static class RecordingHitTrack
    {
        public static AudioClip Build(Beatmap map, AudioClip tap, AudioClip flick, float volume, out double startSeconds)
        {
            if (!tap || !flick || tap.frequency != flick.frequency || tap.channels != flick.channels)
                throw new InvalidOperationException("Recording requires matching PCM hit clips.");
            var tapSamples = new float[tap.samples * tap.channels];
            var flickSamples = new float[flick.samples * flick.channels];
            if (!tap.GetData(tapSamples,0) || !flick.GetData(flickSamples,0))
                throw new InvalidOperationException("Recording hit clips are not readable.");
            startSeconds = map.BeatToSeconds(map.Notes[0].Beat);
            double last = map.BeatToSeconds(map.Notes[map.Notes.Length-1].Beat);
            int frames = checked((int)Math.Round((last-startSeconds)*tap.frequency) + Math.Max(tap.samples,flick.samples));
            var mix = new float[checked(frames*tap.channels)];
            foreach (var note in map.Notes)
            {
                int offset = (int)Math.Round((map.BeatToSeconds(note.Beat)-startSeconds)*tap.frequency)*tap.channels;
                var samples = note.Swing.HasValue ? flickSamples : tapSamples;
                for (int sample = 0; sample < samples.Length; sample++) mix[offset+sample] += samples[sample]*volume;
            }
            var clip = AudioClip.Create("Recording - chart hits",frames,tap.channels,tap.frequency,false);
            if (!clip.SetData(mix,0))
            {
                UnityEngine.Object.Destroy(clip);
                throw new InvalidOperationException("Failed to prepare recording hit audio.");
            }
            return clip;
        }
    }
}
#endif
