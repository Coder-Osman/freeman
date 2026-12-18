using UnityEngine;
using UnityEngine.Rendering;

namespace Freeman
{
    // A single set of materials and staging lists serves every Hold in the song.
    internal sealed class IceHoldSkin : System.IDisposable
    {
        internal readonly IceHoldGeometry.Buffer Buffer = new IceHoldGeometry.Buffer();
        internal readonly Material Shell, Water, Contact;
        internal readonly Mesh Quad;

        internal static IceHoldSkin Create()
        {
            var shader = Resources.Load<Shader>("Freeman/IceHold");
            if (shader && shader.isSupported) return new IceHoldSkin(shader);
            Debug.LogWarning("Ice Hold shader unavailable. Using standard Hold ribbons.");
            return null;
        }

        IceHoldSkin(Shader shader)
        {
            // Draw the water through the shell, behind the target and its approach ring.
            Water = new Material(shader) { name = "Hold water", renderQueue = 3001 };
            Water.EnableKeyword("HOLD_WATER");
            Shell = new Material(shader) { name = "Hold prism", renderQueue = 3002 };
            Contact = new Material(shader) { name = "Hold contact", renderQueue = 3006 };
            Contact.EnableKeyword("HOLD_CONTACT");
            Quad = new Mesh { name = "Hold contact" };
            Quad.vertices = new[] { new Vector3(-1,-1), new Vector3(-1,1), new Vector3(1,1), new Vector3(1,-1) };
            Quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            Quad.UploadMeshData(true);
        }

        public void Dispose()
        {
            IceNoteSkin.Release(Quad);
            IceNoteSkin.Release(Water);
            IceNoteSkin.Release(Shell);
            IceNoteSkin.Release(Contact);
        }
    }

    internal sealed class IceHold : System.IDisposable
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int Palette = Shader.PropertyToID("_Palette");
        static readonly int Flow = Shader.PropertyToID("_Flow");
        static readonly int Span = Shader.PropertyToID("_Span");

        readonly MeshRenderer shell, water;
        internal readonly MeshRenderer Cursor;
        readonly Mesh mesh;
        readonly float radius;
        readonly int palette;
        readonly IceHoldGeometry.Buffer buffer;
        IceHoldGeometry geometry;
        double previousFrom = double.NaN, previousTo;
        Vector2 span;
        float spacing;

        internal IceHold(IceHoldSkin skin, Transform parent, float displayRadius, bool flick, bool gold)
        {
            radius = displayRadius * (flick ? .53f : .46f);
            palette = gold ? 2 : flick ? 1 : 0;
            buffer = skin.Buffer;
            mesh = new Mesh { name = "Ice Hold" };
            mesh.MarkDynamic();
            water = Part("Hold water", parent, mesh, skin.Water, 0);
            shell = Part("Hold ribbon", parent, mesh, skin.Shell, 0);
            Cursor = Part("Hold cursor", parent, skin.Quad, skin.Contact, 3);
            Cursor.transform.localScale = Vector3.one * (displayRadius * 1.16f);
        }

        static MeshRenderer Part(string name, Transform parent, Mesh geometry, Material material, int order)
        {
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = geometry;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingOrder = order;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.enabled = false;
            return renderer;
        }

        internal void Prepare(HoldPath path, Vector3 normal)
        {
            if (geometry != null || path.Stationary) return;
            geometry = new IceHoldGeometry(path.Points, path.Times, normal, radius);
            float speed = geometry.Length / (float)(path.End - path.Start);
            spacing = Mathf.Clamp(speed / (4 * radius), 3.2f, 5.1f);
        }

        internal void Draw(double from, double to, float elapsed, float lead, float opacity, float contact,
            MaterialPropertyBlock block)
        {
            block.Clear();
            block.SetFloat(Palette, palette);
            if (Cursor.enabled)
            {
                block.SetColor(BaseColor, new Color(1, 1, 1, contact));
                Cursor.SetPropertyBlock(block);
            }

            bool visible = geometry != null && from < to && opacity > 0;
            if (visible && (from != previousFrom || to != previousTo))
            {
                span = buffer.Write(mesh, geometry, from, to);
                previousFrom = from;
                previousTo = to;
            }
            shell.enabled = water.enabled = visible && span.y > span.x;
            if (!shell.enabled) return;

            // Phase is measured against song time and the full path, never the moving cut.
            float socket = 1 - Mathf.Clamp01(elapsed / (.14f * lead));
            block.SetColor(BaseColor, new Color(1, 1, 1, opacity * Mathf.Clamp01(span.y - span.x)));
            block.SetVector(Span, new Vector4(span.x, span.y, geometry.Length / radius, 0));
            block.SetVector(Flow, new Vector4(radius, spacing, Mathf.Repeat(elapsed * 2.65f, 1), socket));
            shell.SetPropertyBlock(block);
            water.SetPropertyBlock(block);
        }

        public void Dispose() => IceNoteSkin.Release(mesh);
    }
}
