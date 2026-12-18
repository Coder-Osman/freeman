using System;
using System.IO;
using System.Text;
using UnityEngine;
using Side = Freeman.NoteEdgeGuide.Side;

namespace Freeman
{
    // Angles are horizontal head-relative bearings, left negative and right positive.
    internal sealed class NoteEdgeLog
    {
        const string Tag = "[Freeman][EdgeGuide]";
        const int RotateBytes = 1024 * 1024;
        readonly StringBuilder pending = new StringBuilder();
        string file;
        bool started;
        Side previous;

        internal NoteEdgeLog() : this(Application.isEditor ? null : Application.persistentDataPath) { }

        internal NoteEdgeLog(string directory)
        {
            if (!string.IsNullOrEmpty(directory)) file = Path.Combine(directory, "edge-guide.log");
        }

        // The shader divides projected width, not degrees. Invert each eye's
        // projection at the same boundaries, using directions at infinity.
        static float Bearing(Matrix4x4 clip, float x) =>
            Mathf.Atan2(x * clip.m32 - clip.m02, clip.m00 - x * clip.m30) * Mathf.Rad2Deg;

        internal static string Ranges(Matrix4x4 clip, int halfAngle)
        {
            float Project(float x, float side)
            {
                float w = clip.m30 * x + clip.m32;
                return w > .0001f ? Mathf.Clamp((clip.m00 * x + clip.m02) / w, -1, 1) : side;
            }
            float Degrees(float x) => Bearing(clip, x);
            float slope = Mathf.Tan(halfAngle * Mathf.Deg2Rad);
            float left = halfAngle > 0 ? Project(-slope, -1) : -1;
            float right = halfAngle > 0 ? Project(slope, 1) : 1;
            float outer = (right - left) * NoteEdgeGuide.OuterFraction;
            float total = outer + (right - left) * NoteEdgeGuide.FadeFraction;
            float a = Degrees(left), b = Degrees(left + outer), c = Degrees(left + total);
            float d = Degrees(right - total), e = Degrees(right - outer), f = Degrees(right);
            return FormattableString.Invariant($"renderDeg=[{Degrees(-1):F2},{Degrees(1):F2}] visibleDeg=[{a:F2},{f:F2}]") +
                FormattableString.Invariant($" leftDeg=[{a:F2},{c:F2}] leftSolidDeg=[{a:F2},{b:F2}] leftFadeDeg=[{b:F2},{c:F2}]") +
                FormattableString.Invariant($" rightDeg=[{d:F2},{f:F2}] rightSolidDeg=[{e:F2},{f:F2}] rightFadeDeg=[{d:F2},{e:F2}]") +
                FormattableString.Invariant($" leftDotDeg={b:F2} rightDotDeg={e:F2}");
        }

        internal void View(Camera camera, int halfAngle, bool calibration)
        {
            bool stereo = camera && camera.stereoEnabled;
            var head = camera ? Matrix4x4.Rotate(camera.transform.rotation) : Matrix4x4.identity;
            Matrix4x4 Clip(Camera.StereoscopicEye eye) => stereo
                ? camera.GetStereoProjectionMatrix(eye) * camera.GetStereoViewMatrix(eye) * head
                : camera.projectionMatrix * camera.worldToCameraMatrix * head;
            var left = camera ? Clip(Camera.StereoscopicEye.Left) : default;
            var right = stereo ? Clip(Camera.StereoscopicEye.Right) : left;
            float min = halfAngle > 0 ? -halfAngle : Mathf.Min(Bearing(left, -1), Bearing(right, -1));
            float max = halfAngle > 0 ? halfAngle : Mathf.Max(Bearing(left, 1), Bearing(right, 1));
            string source = halfAngle > 0 ? "calibrated" : "projection";
            string action = calibration ? $"calibration disappearedDeg={halfAngle + NoteEdgeGuide.SafetyMargin}" : "play";
            Write(FormattableString.Invariant($"event={action} source={source} playerDeg=[{min:F2},{max:F2}] fovDeg={max - min:F2}") +
                FormattableString.Invariant($" band=1/20+7/60 peakAlpha={NoteEdgeGuide.PeakOpacity:F2} dotDiameterDeg={NoteEdgeGuide.DotDiameterDegrees:F2} dotAlpha={NoteEdgeGuide.DotOpacity:F2}") +
                FormattableString.Invariant($" fadeStart={NoteEdgeGuide.FadeStart:F1} fadeComplete={NoteEdgeGuide.FadeComplete:F1}"));
            if (camera) Write($"eye={(stereo ? "Left" : "Mono")} {Ranges(left, halfAngle)}");
            if (stereo) Write("eye=Right " + Ranges(right, halfAngle));
            Flush();
        }

        internal void Begin(Camera camera, int halfAngle)
        {
            if (started) return;
            started = true;
            View(camera, halfAngle, false);
        }

        internal void Light(Side side)
        {
            if (side == previous) return;
            previous = side;
            Write($"event=light side={side}");
            if (pending.Length >= 4096) Flush();
        }

        void Write(string message)
        {
            string line = $"{Tag} {DateTime.UtcNow:O} {message}";
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", line);
            if (file != null) pending.AppendLine(line);
        }

        internal void Flush()
        {
            if (pending.Length == 0) return;
            try
            {
                var info = new FileInfo(file);
                if (info.Exists && info.Length >= RotateBytes)
                {
                    File.Delete(file + ".1");
                    File.Move(file, file + ".1");
                }
                File.AppendAllText(file, pending.ToString());
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                file = null;
                Debug.LogWarning($"{Tag} 文件写入失败，继续输出到系统日志。{error.Message}");
            }
            pending.Clear();
        }
    }
}
