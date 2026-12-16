using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Freeman
{
    internal sealed class RhythmSettingsPreview : IDisposable
    {
        const double Interval = 1.5;
        const int Corners = 4;
        const float RevealSeconds = .25f;
        const float ReachSphereLineOpacity = .14f;
        static readonly Color GuideColor = new Color(.55f, .88f, .85f);
        static readonly Color PlayerColor = new Color(1, .77f, .35f);

        sealed class PreviewTap
        {
            public int Sequence = -1;
            public double HitTime;
            public RhythmNoteVisuals.Animation Entry;
            public RhythmNoteVisuals.Head Head;
        }

        readonly PreviewTap[] taps;
        readonly double authoredSeconds;
        double revealedAt;
        float guideVisibility = -1;
        readonly Material material;
        readonly IceNoteSkin skin;
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        readonly Transform sphere, stance, playerMarker;
        readonly LineRenderer stepGuide;
        readonly LineRenderer[] sphereLines;
        readonly float floorY;
        double lead;
        public Transform Root { get; }

        public RhythmSettingsPreview(Transform parent, Pose pose, Material tapMaterial, double authoredSeconds,
            float radius, float floorHeight, bool useIceNotes)
        {
            this.authoredSeconds = authoredSeconds;
            skin = IceNoteSkin.Create(useIceNotes);
            Root = new GameObject("Common settings preview").transform;
            Root.gameObject.SetActive(false);
            Root.SetParent(parent, false);
            Root.SetPositionAndRotation(pose.position, pose.rotation * Quaternion.Euler(0, 180, 0));
            floorY = floorHeight + .015f - pose.position.y;
            material = RhythmNoteVisuals.TransparentMaterial(tapMaterial);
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
            stepGuide = Guide("Half-step from start", Root, .009f, .65f);
            stepGuide.positionCount = 2;
            double longest = authoredSeconds / RhythmRoom.MinimumScrollSpeed + authoredSeconds * RhythmNoteVisuals.ExitFraction;
            taps = new PreviewTap[Corners * Math.Max(1, (int)Math.Ceiling(longest / (Corners * Interval)))];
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

        public void Configure(float stride, float reach, float radius, float height, double speed, double now)
        {
            double nextLead = authoredSeconds / speed;
            Vector3 station = Vector3.forward * .5f;
            sphere.localPosition = station * stride + Vector3.up * height;
            sphere.localScale = Vector3.one * reach;
            stance.localPosition = station * stride + Vector3.up * floorY;
            stepGuide.SetPosition(0, Vector3.up * floorY);
            stepGuide.SetPosition(1, stance.localPosition);
            foreach (var tap in taps)
            {
                if (tap.Sequence >= 0 && tap.HitTime > now && lead != nextLead)
                {
                    double ratio = nextLead / lead;
                    tap.HitTime = now + (tap.HitTime - now) * ratio;
                    double window = (tap.Entry.EntryWindow ?? lead) * ratio;
                    tap.Entry = default;
                    tap.Entry.BeginApproach(window);
                }
                var head = tap.Head;
                head.Resize(radius);
                var direction = head.Glyph.localRotation * Vector3.forward;
                head.Glyph.localPosition = Beatmap.TargetPosition(station, direction, stride, reach) + Vector3.up * height;
            }
            lead = nextLead;
        }

        public void Render(double now, Transform head)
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
                revealedAt = now;
                foreach (var tap in taps)
                {
                    tap.Sequence = -1;
                    tap.Head.Glyph.gameObject.SetActive(false);
                }
                Root.gameObject.SetActive(true);
            }
            Vector3 position = Root.InverseTransformPoint(head.position);
            playerMarker.localPosition = new Vector3(position.x, floorY + .004f, position.z);
            float visibility = Mathf.SmoothStep(0, 1, (float)(now - revealedAt) / RevealSeconds);
            if (visibility != guideVisibility)
            {
                guideVisibility = visibility;
                foreach (var line in sphereLines) RhythmNoteVisuals.SetOpacity(line, GuideColor, ReachSphereLineOpacity * visibility, properties);
                RhythmNoteVisuals.SetOpacity(stance.GetComponent<LineRenderer>(), GuideColor, .9f * visibility, properties);
                RhythmNoteVisuals.SetOpacity(playerMarker.GetComponent<LineRenderer>(), PlayerColor, visibility, properties);
                RhythmNoteVisuals.SetOpacity(stepGuide, GuideColor, .65f * visibility, properties);
            }
            int newest = (int)Math.Floor((now - revealedAt) / Interval);
            for (int sequence = Math.Max(0, newest - taps.Length + 1); sequence <= newest; sequence++)
            {
                var tap = taps[sequence % taps.Length];
                if (tap.Sequence != sequence)
                {
                    tap.Sequence = sequence;
                    tap.HitTime = revealedAt + sequence * Interval + lead;
                    tap.Entry = default;
                    tap.Entry.BeginApproach(Math.Max(0, tap.HitTime - now));
                }
                double until = tap.HitTime - now;
                if (until < 0) tap.Entry.OnJudged(Judgement.Miss, tap.HitTime);
                tap.Head.Draw(RhythmNoteVisuals.Evaluate(until, authoredSeconds, now, tap.Entry, false, lead), properties);
            }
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
