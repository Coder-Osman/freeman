using System;
using UnityEngine;
using static Freeman.WorkshopProject;

namespace Freeman
{
    internal sealed partial class RhythmWorkshop
    {
        readonly Vector3[] samples = new Vector3[6];
        int sampleCount, sampleIndex;
        bool cursorFlick, repairing;
        float? stickSwing;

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

        internal static float? StickAngle(Vector2 axis)
        {
            if (axis.sqrMagnitude < .45f * .45f) return null;
            float angle = Mathf.Atan2(axis.x, axis.y) * Mathf.Rad2Deg;
            float cardinal = Mathf.Round(angle / 45) * 45;
            return Mathf.Repeat(Mathf.Abs(angle - cardinal) < 7 ? cardinal : Mathf.Round(angle / 5) * 5, 360);
        }

        void ShowTarget(Vector3 position, Quaternion facing)
        {
            bool flick = tool is Tool.Flick or Tool.AttachFlick ||
                (tool == Tool.Hold && pendingHold == null && stickSwing.HasValue);
            if (flick != cursorFlick)
            {
                RhythmNoteVisuals.SetOutline(placementCursor, flick, .027f);
                cursorFlick = flick;
            }
            if (flick) facing *= Quaternion.AngleAxis(-stickSwing.GetValueOrDefault(), Vector3.forward);
            placementCursor.transform.SetLocalPositionAndRotation(position, facing);
        }

        void ResetEditing()
        {
            repairing = project != null && !project.FitsHands();
        }
    }
}
