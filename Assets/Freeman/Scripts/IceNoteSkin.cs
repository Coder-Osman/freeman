using UnityEngine;
using UnityEngine.Rendering;

namespace Freeman
{
    // One skin per stage (or settings preview). Every head shares these meshes.
    internal sealed class IceNoteSkin : System.IDisposable
    {
        readonly Mesh[] meshes = new Mesh[4];
        readonly Material material, solid;
        readonly Material[] bodyMaterials;
        Material shards;
        public Material Shards
        {
            get
            {
                if (shards) return shards;
                var shader = Resources.Load<Shader>("Freeman/IceShard");
                if (shader && shader.isSupported) shards = new Material(shader) { name = "Freeman ice fragments" };
                return shards;
            }
        }

        static class Props
        {
            internal static readonly int Gold = Shader.PropertyToID("_Gold");
            internal static readonly int Ice = Shader.PropertyToID("_Ice");
            internal static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        }
        internal static readonly Color Blue = new Color32(0, 201, 255, 255);
        internal static readonly Color Pink = new Color32(255, 41, 138, 255);
        internal static readonly Color Gold = new Color32(255, 168, 17, 255);
        internal static readonly Color Champagne = new Color32(255, 244, 155, 255);
        internal static readonly Color GoldRibbon = new Color32(255, 189, 68, 255);
        internal static readonly Color GoldCursor = new Color32(255, 223, 123, 255);

        public static IceNoteSkin Create(bool enabled)
        {
            if (!enabled) return null;
            var shader = Resources.Load<Shader>("Freeman/IceNote");
            if (shader && shader.isSupported) return new IceNoteSkin(shader);
            Debug.LogWarning("Freeman ice shader unavailable. Using standard note outlines.");
            return null;
        }

        IceNoteSkin(Shader shader)
        {
            material = new Material(shader) { name = "Pure ice lens and rail" };
            solid = new Material(shader) { name = "Pure ice shell", renderQueue = (int)RenderQueue.Transparent + 4 };
            solid.SetInt("_ZWrite", 1);
            solid.SetInt("_Cull", (int)CullMode.Back);
            bodyMaterials = new[] { solid, material };
        }

        public MeshRenderer Part(string name, Transform parent, bool flick, bool rail)
        {
            int slot = (flick ? 2 : 0) + (rail ? 1 : 0);
            if (!meshes[slot])
            {
                var data = new IceNoteGeometry(flick, rail);
                var mesh = new Mesh { name = (flick ? "Ice Flick " : "Ice Tap ") + name };
                mesh.SetVertices(data.Points);
                mesh.SetColors(data.Colors);
                mesh.SetUVs(0, data.UV);
                mesh.SetUVs(1, data.GoldColors);
                if (rail) mesh.SetTriangles(data.Triangles, 0);
                else
                {
                    int split = data.SolidIndexCount;
                    mesh.subMeshCount = 2;
                    mesh.SetTriangles(data.Triangles, 0, split, 0);
                    mesh.SetTriangles(data.Triangles, split, data.Triangles.Count - split, 1);
                }
                mesh.RecalculateNormals();
                mesh.UploadMeshData(true);
                meshes[slot] = mesh;
            }
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = meshes[slot];
            var renderer = go.AddComponent<MeshRenderer>();
            if (rail) renderer.sharedMaterial = material;
            else renderer.sharedMaterials = bodyMaterials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.sortingOrder = rail ? 1 : 2;
            return renderer;
        }

        // As in the Pure preview, enlarge Tap without scaling the travel distance.
        internal static float DisplayRadius(float radius, bool flick) => radius * (flick ? 1 : 1.2f);

        internal static float RailRadius(float radius, bool flick, float scale) =>
            DisplayRadius(radius, flick) + radius * (ClosedScale(scale) - 1);

        // Retain the original song clock and hit window. Remove the visual gap only
        // over the final 12% of travel, including the pending late-hit window.
        internal static float ClosedScale(float scale)
        {
            float gap = RhythmNoteVisuals.ApproachEndScale - 1;
            float t = Mathf.Clamp01((scale - RhythmNoteVisuals.ApproachEndScale) / .48f);
            return scale - gap * (1 - t * t * (3 - 2 * t));
        }

        public static void Draw(Renderer body, Renderer rail, bool flick, bool gold, float radius,
            RhythmNoteVisuals.Frame frame, MaterialPropertyBlock block)
        {
            var color = gold ? Gold : flick ? Pink : Blue;
            if (frame.White) color = gold ? Champagne : Color.white;
            color.a = frame.Alpha;
            block.Clear();
            block.SetVector(Props.Ice, new Vector4(frame.ApproachScale, frame.White ? 1 : 0,
                frame.WidthScale, radius));
            block.SetColor(Props.BaseColor, color);
            block.SetFloat(Props.Gold, gold ? 1 : 0);
            // A fully transparent shell must never occlude another note.
            body.enabled = frame.Alpha > 0;
            body.SetPropertyBlock(block);
            rail.enabled = frame.ApproachVisible;
            if (!rail.enabled) return;
            float r = RailRadius(radius, flick, frame.ApproachScale);
            rail.transform.localScale = new Vector3(r, r, DisplayRadius(radius, flick));
            rail.SetPropertyBlock(block);
        }

        public void Dispose()
        {
            foreach (var mesh in meshes) Release(mesh);
            Release(shards);
            Release(solid);
            Release(material);
        }

        static void Release(Object resource)
        {
            if (!resource) return;
            if (Application.isPlaying) Object.Destroy(resource);
            else Object.DestroyImmediate(resource);
        }
    }
}
