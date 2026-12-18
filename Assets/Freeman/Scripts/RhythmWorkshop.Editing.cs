using System;
using UnityEngine;
using static Freeman.WorkshopProject;

namespace Freeman
{
    internal sealed partial class RhythmWorkshop
    {
        readonly Vector3[] samples = new Vector3[6];
        int sampleCount, sampleIndex;
        bool repairing;

        // Filter just the last few stationary tip samples. Large moves,
        // transport changes and tracking loss must never drag a new note back.
        Vector3 Stabilize(Vector3 raw)
        {
            if (sampleCount > 0 && (raw - samples[(sampleIndex + samples.Length - 1) % samples.Length]).sqrMagnitude > .035f * .035f)
                sampleCount = 0;
            if (sampleCount == 0) sampleIndex = 0;
            samples[sampleIndex] = raw;
            sampleIndex = (sampleIndex + 1) % samples.Length;
            sampleCount = Math.Min(samples.Length, sampleCount + 1);
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < sampleCount; i++) sum += samples[i];
            Vector3 average = sum / sampleCount;
            return Vector3.Lerp(average, raw, Mathf.InverseLerp(.018f, .038f, (raw - average).magnitude));
        }

        void ResetEditing()
        {
            repairing = project != null && !project.FitsHands();
        }
    }
}
