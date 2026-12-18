using System;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Freeman
{
    internal sealed class RhythmSettingsPreview : IDisposable
    {
        readonly Beatmap map;
        readonly int beatsPerTap;
        double previousTime = double.NaN;
        int firstSequence;
        const int Corners = 4;
        const float RevealSeconds = .25f;
        const float ReachSphereLineOpacity = .14f;
        static readonly Color GuideColor = new Color(.55f, .88f, .85f);
        static readonly Color PlayerColor = new Color(1, .77f, .35f);

        sealed class PreviewTap
        {
            public int Sequence = -1;
            public double HitTime;
            public double? BestOffset;
            public bool BestRight;
            public RhythmNoteVisuals.Animation Entry;
            public RhythmNoteVisuals.Head Head;
        }

        readonly RhythmGame game;
        readonly HandVelocityAverage[] velocities = { new HandVelocityAverage(), new HandVelocityAverage() };
        readonly LineRenderer burst;
        readonly Text timing;
        readonly RectTransform feedback;
        double feedbackAt = double.NegativeInfinity;
        Color hitColor;
        float prediction, noteRadius;
        readonly PreviewTap[] taps;
        readonly double authoredSeconds;
        double revealedAt;
        float guideVisibility = -1;
        readonly Material material;
        readonly IceNoteSkin skin;
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        readonly Transform sphere, stance, playerMarker;
        readonly LineRenderer[] sphereLines;
        readonly float floorY;
        double lead;
        public Transform Root { get; }

        public RhythmSettingsPreview(RhythmGame game, Transform parent, Pose pose, Beatmap map,
            float radius, float floorHeight)
        {
            this.game = game;
            this.map = map;
            authoredSeconds = map.ApproachSeconds;
            // Fast charts encode subdivisions as beats. Use the same grid at
            // every scroll speed and leave time for alternating hands.
            beatsPerTap = Math.Max(1, (int)Math.Ceiling(map.Bpm / 150));
            double interval = beatsPerTap * 60 / map.Bpm;
            skin = IceNoteSkin.Create(game.useIceNotes);
            Root = new GameObject("Common settings preview").transform;
            Root.gameObject.SetActive(false);
            Root.SetParent(parent, false);
            Root.SetPositionAndRotation(pose.position, pose.rotation * Quaternion.Euler(0, 180, 0));
            floorY = floorHeight + .015f - pose.position.y;
            material = RhythmNoteVisuals.TransparentMaterial(game.leftMaterial);
            sphere = new GameObject("Reach sphere").transform;
            sphere.SetParent(Root, false);
            for (int longitude = 0; longitude < 6; longitude++)
                Ring("Meridian", sphere, .004f, ReachSphereLineOpacity).transform.localRotation = Quaternion.Euler(0, longitude * 30, 0);
            for (int latitude = -60; latitude <= 60; latitude += 30)
            {
                var parallel = Ring("Parallel", sphere, .004f, ReachSphereLineOpacity).transform;
                parallel.localRotation = Quaternion.Euler(90, 0, 0);
                parallel.localPosition = Vector3.up * Mathf.Sin(latitude * Mathf.Deg2Rad);
                parallel.localScale = Vector3.one * Mathf.Cos(latitude * Mathf.Deg2Rad);
            }
            sphereLines = sphere.GetComponentsInChildren<LineRenderer>(true);
            stance = Ring("Preview standing position", Root, .014f, .9f).transform;
            stance.localScale = Vector3.one * .17f;
            stance.localRotation = Quaternion.Euler(90, 0, 0);
            playerMarker = Ring("Player floor position", Root, .035f, 1).transform;
            playerMarker.localScale = Vector3.one * .10f;
            playerMarker.localRotation = Quaternion.Euler(90, 0, 0);
            burst = Ring("Practice pulse", Root, .012f, 1);
            burst.enabled = false;
            feedback = new GameObject("Practice feedback", typeof(RectTransform), typeof(Canvas)).GetComponent<RectTransform>();
            feedback.SetParent(Root, false);
            feedback.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            feedback.sizeDelta = new Vector2(410, 72);
            feedback.localScale = Vector3.one * .0008f;
            timing = RhythmStage.MakeText("Timing", feedback, Vector2.zero, 42, Color.white);
            timing.font = Resources.Load<Font>("FreemanUI/NotoSansSC-Regular");
            timing.fontStyle = FontStyle.Bold;
            var shadow = timing.gameObject.AddComponent<Outline>();
            shadow.effectColor = new Color(.01f, .025f, .05f, .9f);
            shadow.effectDistance = new Vector2(2, -2);
            feedback.gameObject.SetActive(false);
            double longest = Math.Max(authoredSeconds, RhythmRoom.MaxApproachMs / 1000d)
                + authoredSeconds * RhythmNoteVisuals.ExitFraction;
            taps = new PreviewTap[Corners * Math.Max(1, (int)Math.Ceiling(longest / (Corners * interval)))];
            for (int slot = 0; slot < taps.Length; slot++)
            {
                int corner = slot % Corners;
                const float extent = .42f;
                var head = new RhythmNoteVisuals.Head(Root, material, false, radius, skin);
                head.Glyph.name = $"Corner {corner} Tap {slot / Corners}";
                var normal = new Vector3(corner == 0 || corner == 3 ? -extent : extent, corner < 2 ? extent : -extent,
                    Mathf.Sqrt(1 - 2 * extent * extent));
                head.Glyph.localRotation = Quaternion.LookRotation(normal);
                head.Glyph.gameObject.SetActive(false);
                taps[slot] = new PreviewTap { Head = head };
            }
        }

        LineRenderer Guide(string name, Transform parent, float width, float opacity)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.sharedMaterial = material;
            line.useWorldSpace = false;
            line.widthMultiplier = width;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            RhythmNoteVisuals.SetOpacity(line, GuideColor, opacity, properties);
            return line;
        }

        LineRenderer Ring(string name, Transform parent, float width, float opacity)
        {
            var line = Guide(name, parent, width, opacity);
            line.loop = true;
            line.positionCount = 64;
            for (int vertex = 0; vertex < line.positionCount; vertex++)
            {
                float angle = vertex * (2 * Mathf.PI / line.positionCount);
                line.SetPosition(vertex, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0));
            }
            return line;
        }

        public void Configure(float reach, float radius, float height, double approachSeconds)
        {
            noteRadius = radius;
            prediction = RhythmRoom.TapPredictionSeconds(game.tapPredictionSeconds);
            lead = approachSeconds;
            sphere.localPosition = Vector3.up * height;
            sphere.localScale = Vector3.one * reach;
            stance.localPosition = Vector3.up * floorY;
            foreach (var tap in taps)
            {
                var head = tap.Head;
                head.Resize(radius);
                head.Glyph.localPosition = sphere.localPosition + head.Glyph.localRotation * Vector3.forward * reach;
            }
        }

        void ResetTaps()
        {
            previousTime = double.NaN;
            feedbackAt = double.NegativeInfinity;
            feedback.gameObject.SetActive(false);
            burst.enabled = false;
            foreach (var v in velocities) v.Reset();
            foreach (var tap in taps)
            {
                tap.Sequence = -1;
                tap.Head.Glyph.gameObject.SetActive(false);
            }
        }

        public void Render(double frameTime, Transform head, double? songSeconds)
        {
            bool visible = Root.gameObject.activeSelf;
            var heading = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            float alignment = Vector3.Dot(heading.normalized, Root.forward);
            if (alignment < (visible ? .35f : .5f))
            {
                if (visible) Root.gameObject.SetActive(false);
                return;
            }
            if (!visible)
            {
                revealedAt = frameTime;
                ResetTaps();
                Root.gameObject.SetActive(true);
            }
            Vector3 position = Root.InverseTransformPoint(head.position);
            playerMarker.localPosition = new Vector3(position.x, floorY + .004f, position.z);
            float visibility = Mathf.SmoothStep(0, 1, (float)(frameTime - revealedAt) / RevealSeconds);
            if (visibility != guideVisibility)
            {
                guideVisibility = visibility;
                foreach (var line in sphereLines) RhythmNoteVisuals.SetOpacity(line, GuideColor, ReachSphereLineOpacity * visibility, properties);
                RhythmNoteVisuals.SetOpacity(stance.GetComponent<LineRenderer>(), GuideColor, .9f * visibility, properties);
                RhythmNoteVisuals.SetOpacity(playerMarker.GetComponent<LineRenderer>(), PlayerColor, visibility, properties);
            }
            if (!songSeconds.HasValue)
            {
                if (!double.IsNaN(previousTime)) ResetTaps();
                return;
            }

            // Sample the playing clip, including the source offset and preview seek.
            // Head turns, frame drops and speed changes never retime a beat.
            double now = songSeconds.Value;
            if (now < previousTime) ResetTaps();
            if (double.IsNaN(previousTime))
                firstSequence = Math.Max(0, (int)Math.Ceiling(map.SecondsToBeat(now + .15) / beatsPerTap));
            previousTime = now;
            var left = Sample(0, game.leftController, frameTime);
            var right = Sample(1, game.rightController, frameTime);
            int newest = (int)Math.Floor(map.SecondsToBeat(now + lead) / beatsPerTap);
            foreach (var tap in taps)
                if (tap.Sequence > newest || tap.Sequence <= newest - taps.Length)
                {
                    tap.Sequence = -1;
                    if (tap.Head.Glyph.gameObject.activeSelf) tap.Head.Glyph.gameObject.SetActive(false);
                }
            for (int sequence = Math.Max(firstSequence, newest - taps.Length + 1); sequence <= newest; sequence++)
            {
                var tap = taps[sequence % taps.Length];
                if (tap.Sequence != sequence)
                {
                    tap.Sequence = sequence;
                    tap.BestOffset = null;
                    tap.HitTime = map.BeatToSeconds(sequence * beatsPerTap);
                    tap.Entry = default;
                }
                double until = tap.HitTime - now;
                if (!tap.Entry.HasHeadResult) Judge(tap, now, left, right);
                // Keep the original fade-out while the late window is still open.
                var animation = tap.Entry;
                if (until < 0 && !animation.HasHeadResult) animation.OnJudged(Judgement.Miss, tap.HitTime);
                tap.Head.Draw(RhythmNoteVisuals.Evaluate(until, authoredSeconds, now, animation, false, lead), properties);
            }
            DrawHit(now, head);
        }

        HandSample Sample(int hand, Transform controller, double now)
        {
            if (!game.PreviewTracked(hand, controller))
            {
                velocities[hand].Reset();
                return default;
            }
            var point = controller.TransformPoint(Vector3.forward * .08f);
            return new HandSample(true, point, point, 0, velocities[hand].Add(now, point, true));
        }

        void Judge(PreviewTap tap, double now, HandSample left, HandSample right)
        {
            const double epsilon = 1e-9;
            double offset = now - tap.HitTime;
            var target = tap.Head.Glyph;
            if (Math.Abs(offset) <= RhythmJudge.HitWindow + epsilon &&
                (!tap.BestOffset.HasValue || Math.Abs(offset) < Math.Abs(tap.BestOffset.Value)))
            {
                bool l = RhythmJudge.TryTap(left, target.position, prediction, out float dl);
                bool r = RhythmJudge.TryTap(right, target.position, prediction, out float dr);
                if (l || r)
                {
                    tap.BestOffset = offset;
                    tap.BestRight = r && (!l || dr < dl);
                }
            }

            if (!tap.BestOffset.HasValue)
            {
                if (offset > RhythmJudge.HitWindow + epsilon) tap.Entry.OnJudged(Judgement.Miss, tap.HitTime);
                return;
            }
            // Like live play, keep the closest contact while a more accurate one is possible.
            double best = tap.BestOffset.Value;
            if (offset + epsilon < Math.Abs(best)) return;
            bool perfect = Math.Abs(best) <= RhythmJudge.PerfectWindow + epsilon;
            tap.Entry.OnJudged(perfect ? Judgement.Perfect : Judgement.Good, now);
            timing.text = perfect ? "Perfect" : best < 0 ? "Early" : "Late";
            hitColor = perfect ? new Color(1,.88f,.43f) : best < 0 ? WorkshopIcons.Blue : WorkshopIcons.Coral;
            burst.transform.SetPositionAndRotation(target.position, target.rotation);
            feedbackAt = now;
            game.PlayPracticeHit(tap.BestRight, perfect);
        }

        void DrawHit(double now, Transform head)
        {
            float age = (float)(now - feedbackAt);
            burst.enabled = age < .28f;
            if (burst.enabled)
            {
                float p = age / .28f;
                burst.transform.localScale = Vector3.one * (noteRadius + .16f * p);
                burst.widthMultiplier = Mathf.Lerp(.018f, .002f, p);
                RhythmNoteVisuals.SetOpacity(burst, hitColor, 1 - p, properties);
            }
            bool show = age < .58f;
            if (feedback.gameObject.activeSelf != show) feedback.gameObject.SetActive(show);
            if (!show) return;
            var label = burst.transform.position + Vector3.up * (noteRadius * 1.2f + .068f + age * .11f);
            if ((label - head.position).sqrMagnitude > .0001f)
                feedback.SetPositionAndRotation(label, Quaternion.LookRotation(label - head.position));
            timing.color = new Color(hitColor.r, hitColor.g, hitColor.b, Mathf.Clamp01((.58f - age) / .19f));
        }

        public void Dispose()
        {
            Root.gameObject.SetActive(false);
            Object.Destroy(Root.gameObject);
            skin?.Dispose();
            Object.Destroy(material);
        }
    }
}
