using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Freeman
{
    // Each chevron is one stereo-projected quad. Its two round strokes are
    // composited once, behind the notes, like a single path on the web canvas.
    internal sealed class MovementGuide
    {
        readonly GameObject root;
        readonly Mesh mesh;
        readonly Material material;
        readonly GuideMarkers markers;
        readonly double noteLead, beatsPerSecond, endSeconds;
        readonly List<Vector3> tips = new List<Vector3>(128);
        readonly List<Vector3> backs = new List<Vector3>(128);
        readonly List<Vector4> corners = new List<Vector4>(128);
        readonly List<int> indices = new List<int>(192);
        Rect? room;

        public MovementGuide(Transform parent, Beatmap map, float stride, float reach, double noteApproachSeconds)
        {
            markers = new GuideMarkers(map, stride, reach);
            noteLead = noteApproachSeconds;
            beatsPerSecond = map.Bpm / 60;
            endSeconds = map.BeatToSeconds(map.EndBeat);
            root = new GameObject("Movement guide", typeof(MeshFilter), typeof(MeshRenderer));
            root.transform.SetParent(parent, false);
            root.SetActive(false);
            mesh = new Mesh { name = "Movement arrows" };
            mesh.MarkDynamic();
            root.GetComponent<MeshFilter>().sharedMesh = mesh;
            material = new Material(Resources.Load<Shader>("Freeman/MovementGuide"));
            var renderer = root.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        public void Place(float eyeY, Rect? area)
        {
            root.transform.localPosition = Vector3.up * (eyeY - root.transform.parent.position.y);
            room = area;
        }

        public void Render(double seconds, SessionState state, bool hidden)
        {
            if (state != SessionState.Playing || hidden || seconds >= endSeconds)
            {
                root.SetActive(false);
                return;
            }

            tips.Clear();
            backs.Clear();
            corners.Clear();
            indices.Clear();
            int first = markers.FirstAfter(seconds + .25 * noteLead);
            double lead = GuideMarkers.LeadSeconds(noteLead);
            float unit = markers.Unit;
            // Bound work even for a corrupt workshop key with an extreme speed.
            for (int i = first; i < markers.Marks.Count && i < first + 512; i++)
            {
                var mark = markers.Marks[i];
                double until = mark.Seconds - seconds;
                if (until >= lead) break;
                float fade = GuideMarkers.Fade(until, noteLead);
                if (fade <= 0) continue;
                // render.ts uses beats for the exponential entrance, including
                // the user's per-song approach time converted from seconds.
                double age = (lead - until) * beatsPerSecond;
                float slide = .3f - 2 * mark.Speed * (float)Math.Exp(-6 * age);
                var back = mark.Position + mark.Forward * (slide * unit);
                var tip = back + mark.Forward * (.1f * unit);
                if (room is Rect rect && (!Inside(rect, back) || !Inside(rect, tip))) continue;
                int v = tips.Count;
                for (int corner = 0; corner < 4; corner++)
                {
                    tips.Add(tip);
                    backs.Add(back);
                    corners.Add(new Vector4(corner & 1, corner >> 1, .2f * unit, .3f * fade));
                }
                indices.Add(v); indices.Add(v + 1); indices.Add(v + 2);
                indices.Add(v + 2); indices.Add(v + 1); indices.Add(v + 3);
            }

            bool visible = tips.Count != 0;
            if (visible != root.activeSelf) root.SetActive(visible);
            if (!visible) return;
            mesh.Clear();
            mesh.SetVertices(tips);
            mesh.SetUVs(0, corners);
            mesh.SetUVs(1, backs);
            mesh.SetTriangles(indices, 0);
            // The vertex shader expands each tip to both wings and a round cap.
            var bounds = mesh.bounds;
            bounds.Expand(.5f * unit + .1f);
            mesh.bounds = bounds;
        }

        static bool Inside(Rect area, Vector3 p) =>
            RhythmRoomArea.ContainsRounded(area, new Vector2(p.x, p.z));

        public void Dispose()
        {
            Object.Destroy(mesh);
            Object.Destroy(material);
            Object.Destroy(root);
        }
    }
}
