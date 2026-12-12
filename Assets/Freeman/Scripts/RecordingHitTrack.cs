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
            double first = startSeconds, last = first;
            foreach (var note in map.Notes) last = Math.Max(last, map.BeatToSeconds(note.EndBeat));
            int frames = checked((int)Math.Round((last-startSeconds)*tap.frequency) + Math.Max(tap.samples,flick.samples));
            var mix = new float[checked(frames*tap.channels)];
            foreach (var note in map.Notes)
                Mix(note.Beat, note.Swing.HasValue ? flickSamples : tapSamples, volume);
            void Mix(double beat, float[] samples, float gain)
            {
                int offset = (int)Math.Round((map.BeatToSeconds(beat)-first)*tap.frequency)*tap.channels;
                for (int sample = 0; sample < samples.Length; sample++) mix[offset+sample] += samples[sample]*gain;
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
