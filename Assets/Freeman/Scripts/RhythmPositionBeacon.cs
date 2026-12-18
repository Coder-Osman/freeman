using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Freeman
{
    internal sealed class RhythmPositionBeacon : IDisposable
    {
        const float Radius = RhythmRoomArea.StartRadius;
        const float Height = 1.6f;
        const float RiseSeconds = .6f;
        const int Segments = 64;
        const float InnerOpacity = .04f;
        const float OuterOpacity = .14f;
        readonly Color accent;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int Flow = Shader.PropertyToID("_Flow");

        readonly GameObject root;
        readonly Mesh mesh;
        readonly Material shaftMaterial;
        readonly Material ringMaterial;
        readonly MeshRenderer shaftRenderer;
        readonly LineRenderer baseRing;
        readonly MaterialPropertyBlock shaftProperties = new MaterialPropertyBlock();
        bool visible;
        float fullScale = 1;
        float riseTime;
        float flow;

        public RhythmPositionBeacon(Transform parent, Material ringSource, string name, Color? tint = null)
        {
            accent = tint ?? new Color(.46f, .95f, .81f);
            var shader = Resources.Load<Shader>("Freeman/PositionBeacon");
            if (!shader) throw new InvalidOperationException("Missing position beacon shader.");

            root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.SetActive(false);
            mesh = BuildMesh();
            var shaft = new GameObject("Beacon shaft");
            shaft.transform.SetParent(root.transform, false);
            var filter = shaft.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            shaftRenderer = shaft.AddComponent<MeshRenderer>();
            shaftRenderer.enabled = false;
            shaftRenderer.shadowCastingMode = ShadowCastingMode.Off;
            shaftRenderer.receiveShadows = false;
            shaftMaterial = new Material(shader);
            shaftRenderer.sharedMaterial = shaftMaterial;

            ringMaterial = RhythmNoteVisuals.TransparentMaterial(ringSource);
            ringMaterial.SetColor(BaseColor, Color.white);
            baseRing = root.AddComponent<LineRenderer>();
            baseRing.useWorldSpace = false;
            baseRing.loop = true;
            baseRing.positionCount = Segments;
            baseRing.widthMultiplier = .012f;
            baseRing.numCapVertices = 2;
            baseRing.sharedMaterial = ringMaterial;
            baseRing.shadowCastingMode = ShadowCastingMode.Off;
            baseRing.receiveShadows = false;
            for (int segment = 0; segment < Segments; segment++)
            {
                float angle = 2 * Mathf.PI * segment / Segments;
                baseRing.SetPosition(segment, new Vector3(Mathf.Sin(angle) * Radius, .008f, Mathf.Cos(angle) * Radius));
            }
        }

        public static float OpacityAtDistance(float distance)
        {
            float normalized = Mathf.InverseLerp(Radius, Radius + .4f, distance);
            return Mathf.Lerp(InnerOpacity, OuterOpacity, Mathf.SmoothStep(0, 1, normalized));
        }

        public float RingRadius { get; private set; } = Radius;

        public void SetRingRadius(float radius)
        {
            RingRadius = radius;
            root.transform.localScale = new Vector3(radius / Radius, 1, radius / Radius);
        }

        public void SetFloorPosition(Vector3 position) => root.transform.position = position;

        public void CenterShaftAt(float worldY)
        {
            fullScale = Mathf.Max(.01f, 2 * (worldY - root.transform.position.y) / Height);
            ScaleShaft();
        }

        void ScaleShaft()
        {
            float rise = Mathf.SmoothStep(0, 1, riseTime / RiseSeconds);
            shaftRenderer.enabled = rise > 0;
            shaftRenderer.transform.localScale = new Vector3(1, fullScale * rise, 1);
        }

        public void SetVisible(bool value)
        {
            if (visible == value) return;
            visible = value;
            riseTime = 0;
            flow = 0;
            shaftRenderer.enabled = false;
            root.SetActive(visible);
        }

        public void UpdateLobby(float playerDistance, float deltaTime, bool showShaft)
        {
            SetVisible(true);
            riseTime = showShaft ? Mathf.Min(RiseSeconds, riseTime + deltaTime) : 0;
            flow = showShaft ? (flow + deltaTime * .5f) % 1 : 0;
            float opacity = OpacityAtDistance(playerDistance + (Radius - RingRadius));
            ScaleShaft();
            shaftRenderer.GetPropertyBlock(shaftProperties);
            shaftProperties.SetColor(BaseColor, new Color(accent.r, accent.g, accent.b, opacity));
            shaftProperties.SetFloat(Flow, flow);
            shaftRenderer.SetPropertyBlock(shaftProperties);
            var ringColor = new Color(accent.r, accent.g, accent.b, opacity * 3.2f);
            baseRing.startColor = baseRing.endColor = ringColor;
        }

        static Mesh BuildMesh()
        {
            var vertices = new Vector3[(Segments + 1) * 2];
            var normals = new Vector3[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[Segments * 6];
            for (int segment = 0; segment <= Segments; segment++)
            {
                float angle = 2 * Mathf.PI * segment / Segments;
                float horizontalX = Mathf.Sin(angle), horizontalZ = Mathf.Cos(angle);
                int bottom = segment * 2;
                vertices[bottom] = new Vector3(horizontalX * Radius, 0, horizontalZ * Radius);
                vertices[bottom + 1] = new Vector3(horizontalX * Radius, Height, horizontalZ * Radius);
                normals[bottom] = normals[bottom + 1] = new Vector3(horizontalX, 0, horizontalZ);
                uv[bottom] = new Vector2((float)segment / Segments, 0);
                uv[bottom + 1] = new Vector2((float)segment / Segments, 1);
                if (segment == Segments) continue;
                int nextBottom = bottom + 2;
                int triangle = segment * 6;
                triangles[triangle] = bottom;
                triangles[triangle + 1] = nextBottom;
                triangles[triangle + 2] = nextBottom + 1;
                triangles[triangle + 3] = bottom;
                triangles[triangle + 4] = nextBottom + 1;
                triangles[triangle + 5] = bottom + 1;
            }

            var result = new Mesh { name = "Position Beacon Cylinder" };
            result.vertices = vertices;
            result.normals = normals;
            result.uv = uv;
            result.triangles = triangles;
            result.RecalculateBounds();
            return result;
        }

        public void Dispose()
        {
            if (Application.isPlaying)
            {
                Object.Destroy(root);
                Object.Destroy(mesh);
                Object.Destroy(shaftMaterial);
                Object.Destroy(ringMaterial);
            }
            else
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(shaftMaterial);
                Object.DestroyImmediate(ringMaterial);
            }
        }
    }
}
