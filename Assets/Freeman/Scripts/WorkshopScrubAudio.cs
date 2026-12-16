using System;
using System.Threading;
using UnityEngine;

namespace Freeman
{
    // One producer (the controller update) and one consumer (Unity's mixer).
    // Only the producer touches the imported AudioClip. A long song needs no full PCM copy.
    internal sealed class WorkshopScrubBuffer
    {
        const int Capacity = 16384, Mask = Capacity - 1;
        const double MaxPitch = 8;
        readonly float[] left = new float[Capacity], right = new float[Capacity];
        readonly int outputRate;
        AudioClip source;
        float[] window;
        int firstFrame = -1, frameCount, channels, frequency, total;
        double remainder;
        long written, consumed, discard;
        int reset;
        float lastLeft, lastRight;

        internal WorkshopScrubBuffer(int outputRate) { this.outputRate = outputRate; }

        public void Bind(AudioClip clip)
        {
            Stop();
            source = clip;
            firstFrame = -1;
            window = null;
            if (!clip) return;
            frequency = clip.frequency;
            channels = clip.channels;
            total = clip.samples;
            frameCount = Math.Min(total, frequency / 2 + 4);
            window = new float[frameCount * channels];
        }

        public void Stop()
        {
            remainder = 0;
            Volatile.Write(ref discard, Volatile.Read(ref written));
            Interlocked.Exchange(ref reset, 1);
        }

        public bool Write(double from, double to, double elapsed)
        {
            if (!source || elapsed <= 0 || from == to) return false;
            // Speed = signed song-time distance / real time. For very fast sweeps
            // sample a short grain at the new position instead of queueing seconds of audio.
            elapsed = Math.Min(elapsed, .05);
            double duration = total / (double)frequency;
            to = Math.Clamp(to, 0, duration);
            bool grain = Math.Abs(to - from) > MaxPitch * elapsed + 1e-7;
            from = Math.Clamp(from, Math.Max(0, to - MaxPitch * elapsed), Math.Min(duration, to + MaxPitch * elapsed));
            if (from == to) return false;
            double exact = outputRate * elapsed + remainder;
            int count = (int)Math.Round(exact);
            if (count < 1) return false;
            remainder = exact - count;
            long start = written;
            if (start - Volatile.Read(ref consumed) > Capacity - count) return false;

            double a = from * frequency, b = to * frequency;
            int low = Math.Clamp((int)Math.Min(a, b), 0, total - 1);
            int high = Math.Min(total - 1, (int)Math.Ceiling(Math.Max(a, b)) + 1);
            if (firstFrame < 0 || low < firstFrame || high >= firstFrame + frameCount)
            {
                int offset = Math.Clamp(b > a ? low : high - frameCount + 1, 0, total - frameCount);
                if (!source.GetData(window, offset)) return false;
                firstFrame = offset;
            }

            // Linear interpolation for slow motion. Average multiple points per output
            // sample when speeding up to reduce aliasing. Never wrap past the last frame.
            double step = (b - a) / count;
            int taps = Math.Clamp((int)Math.Ceiling(Math.Abs(step)), 1, 16);
            double advance = step / taps;
            double position = a - firstFrame + advance * .5;
            int second = channels > 1 ? 1 : 0;
            int edge = Math.Max(1, Math.Min(count / 4, outputRate / 1000));
            for (int i = 0; i < count; i++)
            {
                float l = 0, r = 0;
                for (int j = 0; j < taps; j++, position += advance)
                {
                    double p = Math.Clamp(position, 0, frameCount - 1);
                    int frame = (int)p;
                    float w = (float)(p - frame);
                    int x = frame * channels, y = Math.Min(frame + 1, frameCount - 1) * channels;
                    l += window[x] + (window[y] - window[x]) * w;
                    r += window[x + second] + (window[y + second] - window[x + second]) * w;
                }
                int slot = (int)((start + i) & Mask);
                // At very high speeds successive grains need not touch. Soften the splice.
                float gain = grain ? Math.Min(1, Math.Min(i + 1, count - i) / (float)edge) : 1;
                left[slot] = l * gain / taps;
                right[slot] = r * gain / taps;
            }
            Volatile.Write(ref written, start + count);
            return true;
        }

        // Audio thread. Never wait for the game thread, allocate or call Unity APIs here.
        public void Read(float[] samples, int outputChannels, float volume = 1)
        {
            int frames = samples.Length / outputChannels;
            // Clear the fade tail even if the previous block consumed the last sample exactly.
            if (Interlocked.Exchange(ref reset, 0) != 0) lastLeft = lastRight = 0;
            long skip = Volatile.Read(ref discard);
            long end = Volatile.Read(ref written);
            long cursor = Math.Max(consumed, skip);
            if (skip > consumed) lastLeft = lastRight = 0;
            // Drop stale audio after a hitch rather than drifting behind the controller.
            cursor = Math.Max(cursor, end - Math.Max(frames, outputRate / 16));
            int available = (int)Math.Min(frames, end - cursor);
            int fade = Math.Max(1, outputRate / 500);
            bool starting = lastLeft == 0 && lastRight == 0;
            int lead = starting ? frames - available : 0;
            for (int i = 0; i < frames; i++)
            {
                int j = i - lead;
                float l = 0, r = 0;
                if (j >= 0 && j < available)
                {
                    int slot = (int)((cursor + j) & Mask);
                    float gain = starting ? Math.Min(1, (j + 1f) / fade) : 1;
                    l = left[slot] * gain;
                    r = right[slot] * gain;
                }
                else if (j >= available)
                {
                    float gain = Math.Max(0, 1 - (j - available + 1f) / fade);
                    l = lastLeft * gain;
                    r = lastRight * gain;
                }
                if (j == available - 1 && j >= 0) { lastLeft = l; lastRight = r; }
                int output = i * outputChannels;
                samples[output] = (outputChannels == 1 ? (l + r) * .5f : l) * volume;
                if (outputChannels > 1) samples[output + 1] = r * volume;
            }
            if (available + lead < frames) lastLeft = lastRight = 0;
            Volatile.Write(ref consumed, cursor + available);
        }
    }

    [RequireComponent(typeof(AudioSource))]
    internal sealed class WorkshopScrubAudio : MonoBehaviour
    {
        WorkshopScrubBuffer buffer;
        AudioSource output;
        AudioClip carrier;
        double stopAt;

        void Awake()
        {
            output = GetComponent<AudioSource>();
            output.playOnAwake = false;
            output.spatialBlend = 0;
            output.loop = true;
            int rate = AudioSettings.outputSampleRate;
            if (rate <= 0) rate = 48000;
            buffer = new WorkshopScrubBuffer(rate);
            // A silent looping carrier keeps the filter's layout stereo and separate from X playback.
            carrier = AudioClip.Create("Workshop drag output", 1024, 2, rate, false);
            output.clip = carrier;
        }

        public void Bind(AudioClip clip) => buffer.Bind(clip);

        public void Move(double from, double to, double elapsed)
        {
            buffer.Write(from, to, elapsed);
            if (!output.isPlaying) output.Play();
            stopAt = Time.unscaledTimeAsDouble + .10;
        }

        // Let the mixer finish even a one-frame swipe. The buffer emits silence when empty.
        void Update()
        {
            if (output.isPlaying && Time.unscaledTimeAsDouble >= stopAt) Stop();
        }

        public void Stop()
        {
            if (output && output.isPlaying) output.Stop();
            buffer.Stop();
        }

        // Replacing the carrier samples also replaces the source's volume adjustment.
        void OnAudioFilterRead(float[] data, int channels) => buffer?.Read(data, channels, RhythmWorkshop.PreviewVolume);
        void OnDestroy() { if (carrier) Destroy(carrier); }
    }
}
