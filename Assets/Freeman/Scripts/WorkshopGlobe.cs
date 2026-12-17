using System;
using System.Collections.Generic;
using UnityEngine;

namespace Freeman
{
    // Geometry is built once at unit radius. Scrubbing only moves the two roots.
    internal sealed class WorkshopGlobe
    {
        readonly Transform root, shell, ground;
        readonly LineRenderer trail;
        readonly List<(LineRenderer line, float opacity)> rings = new List<(LineRenderer, float)>();
        bool? centered;
        readonly MaterialPropertyBlock tint = new MaterialPropertyBlock();

        public WorkshopGlobe(Transform scene, Material material)
        {
            Transform Group(string name, Transform parent)
            {
                var child = new GameObject(name).transform;
                child.SetParent(parent, false);
                return child;
            }
            LineRenderer Line(Transform parent, string name, Color color, float width, float opacity, params Vector3[] points)
            {
                var line = Group(name, parent).gameObject.AddComponent<LineRenderer>();
                line.sharedMaterial = material;
                line.sortingOrder = -1;
                line.useWorldSpace = false;
                line.widthMultiplier = width;
                line.numCornerVertices = 2;
                line.positionCount = points.Length;
                line.SetPositions(points);
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                RhythmNoteVisuals.SetOpacity(line, color, opacity, tint);
                return line;
            }

            root = Group("Sphere guides", scene);
            shell = Group("Note sphere", root);
            ground = Group("Sphere floor", root);
            var ice = new Color(.28f, .76f, 1);
            var gold = new Color(1, .8f, .34f);
            void Ring(Transform parent, string name, Func<float, Vector3> path, float width, float opacity)
            {
                var pts = new Vector3[80];
                for (int i = 0; i < pts.Length; i++) pts[i] = path(360f * i / pts.Length);
                var line = Line(parent, name, ice, width, opacity, pts);
                line.loop = true;
                rings.Add((line, opacity));
            }
            for (int i = -2; i <= 2; i++)
                Ring(shell, "Latitude", a => Quaternion.Euler(i * 30, a, 0) * Vector3.forward,
                    i == 0 ? .003f : .0017f, i == 0 ? .62f : .34f);
            for (int i = 0; i < 6; i++)
                Ring(shell, "Longitude", a => Quaternion.Euler(a, i * 30, 0) * Vector3.forward,
                    .0017f, i == 0 ? .55f : .32f);
            Line(shell, "Forward", gold, .009f, .9f,
                new Vector3(-.055f, .075f, .991f), new Vector3(0, .135f, .991f), new Vector3(.055f, .075f, .991f));
            Ring(ground, "Footprint", a => Quaternion.Euler(0, a, 0) * Vector3.forward * WorkshopFollow.Tolerance, .009f, .74f);
            Line(ground, "Heading", gold, .014f, 1, new Vector3(-.08f, 0, .21f),
                new Vector3(0, 0, .31f), new Vector3(.08f, 0, .21f));
            trail = Line(root, "Center path", WorkshopIcons.Mint, .018f, .83f);
            root.gameObject.SetActive(false);
        }

        public void Path(WorkshopSphere sphere)
        {
            root.gameObject.SetActive(sphere != null);
            if (sphere == null) return;
            trail.enabled = sphere.Keys.Count > 1;
            trail.positionCount = sphere.Keys.Count;
            for (int i = 0; i < sphere.Keys.Count; i++)
            {
                Vector3 p = sphere.Keys[i].Center;
                p.y = .016f;
                trail.SetPosition(i, p);
            }
            shell.localScale = Vector3.one * sphere.Radius;
        }

        public void Show(WorkshopSphere.Key key, bool canFollow)
        {
            if (centered != canFollow)
            {
                centered = canFollow;
                Color color = canFollow ? new Color(.12f, .49f, 1) : new Color(.14f, .94f, .38f);
                foreach (var ring in rings) RhythmNoteVisuals.SetOpacity(ring.line, color, ring.opacity, tint);
            }
            var rotation = Quaternion.Euler(0, key.Heading, 0);
            shell.SetLocalPositionAndRotation(key.Center, rotation);
            ground.SetLocalPositionAndRotation(new Vector3(key.Center.x, .02f, key.Center.z), rotation);
        }
    }
}
