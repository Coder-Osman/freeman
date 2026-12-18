using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Freeman
{
    // Shared by four walls and the result panel, owned by a single stage.
    // The bake preserves the preview's counters, bevels and cut normals.
    internal sealed class RankAssets
    {
        internal sealed class Glyph
        {
            public Mesh Mesh;
            public float Chroma, Stride;
            public int Kind;
        }

        readonly Dictionary<string, Glyph> glyphs = new Dictionary<string, Glyph>();
        internal readonly Material Material, ImpactMaterial;
        static readonly int Phase = Shader.PropertyToID("_Phase");

        public RankAssets()
        {
            Material = new Material(Resources.Load<Shader>("Freeman/RankLetter"));
            ImpactMaterial = new Material(Resources.Load<Shader>("Freeman/RankImpact"));
            using var data = new BinaryReader(new MemoryStream(Resources.Load<TextAsset>("Freeman/RankLetters").bytes));
            while (data.BaseStream.Position < data.BaseStream.Length)
            {
                string grade = data.ReadString();
                var glyph = new Glyph { Kind = glyphs.Count, Chroma = data.ReadSingle(), Stride = data.ReadByte() };
                int count = data.ReadUInt16();
                var points = new Vector3[count];
                var triangles = new int[count];
                for (int j = 0; j < count; j++)
                {
                    points[j] = new Vector3(data.ReadInt16(), data.ReadInt16(), data.ReadInt16()) * .01f;
                    triangles[j] = j;
                }
                glyph.Mesh = new Mesh { name = grade, vertices = points, triangles = triangles };
                glyph.Mesh.RecalculateNormals();
                glyph.Mesh.UploadMeshData(true);
                glyphs.Add(grade, glyph);
            }
        }

        internal bool TryGet(string grade, out Glyph glyph) => glyphs.TryGetValue(grade, out glyph);
        public void SetTime(double seconds) => Material.SetFloat(Phase, (float)(seconds % 9) * (2 * Mathf.PI / 9));

        public void Dispose()
        {
            foreach (var glyph in glyphs.Values) Object.Destroy(glyph.Mesh);
            Object.Destroy(Material);
            Object.Destroy(ImpactMaterial);
        }
    }

    // The six lower grades always use the final pose. The four higher ones
    // rotate into position as a moving front lights the bevel and colours the face.
    internal readonly struct RankPose
    {
        public readonly Vector3 Rotation;
        public readonly float Scale, Opacity, Casting;

        RankPose(float pitch, float yaw, float roll, float scale, float t, float? opacity = null)
        {
            Rotation = new Vector3(pitch, yaw, roll);
            Scale = scale;
            Casting = t;
            Opacity = opacity ?? Smooth(t, 0, .145f);
        }

        static float Smooth(float t, float start, float end) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, t));

        public static RankPose At(string grade, int i, float time)
        {
            switch (grade)
            {
                case "S":
                    float ice = Mathf.Clamp01(time / .86f);
                    float tip = 1 - Smooth(ice, 0, .71f);
                    return new RankPose(-12 * tip, 28 * tip, 0, 1, ice);
                case "SS":
                case "SSS":
                    // The finish travels across the word, while each letter
                    // has its own reveal and turn leading up to its landing.
                    float cast = Mathf.Clamp01(time / RankImpact.SequenceDuration(grade.Length));
                    float local = time - RankImpact.Delay(i);
                    float alpha = Smooth(local, 0, .16f);
                    if (grade == "SS")
                    {
                        float turn = 1 - Smooth(local, 0, .68f);
                        return new RankPose(0, (i == 0 ? 29 : -70) * turn, 0, 1 - .12f * turn, cast, alpha);
                    }
                    float fold = 1 - Smooth(local, 0, .735f);
                    return new RankPose(0, 30 * fold, (1 - i) * 10 * fold, 1 - .21f * fold, cast, alpha);
                case "牛":
                    float gold = Mathf.Clamp01(time / 1.62f);
                    float press = 1 - Smooth(gold, 0, .42f);
                    return new RankPose(54 * press, -14 * press, 0, 1 + .28f * press, gold);
                default:
                    return new RankPose(0, 0, 0, 1, 1);
            }
        }
    }

    // The scoreboard and result use live meshes. Small Canvas labels use
    // orthographic renders of those tilted meshes to respect UI masks and fades.
    public sealed class RankIcon
    {
        static readonly string[] Order = { "D", "C", "B", "A", "AA", "AAA", "S", "SS", "SSS", "牛" };
        readonly UnityEngine.UI.RawImage image;
        string shown;

        public RankIcon(RectTransform parent, float width, float x = 0)
        {
            image = new GameObject("Rank icon", typeof(RectTransform), typeof(UnityEngine.UI.RawImage))
                .GetComponent<UnityEngine.UI.RawImage>();
            image.rectTransform.SetParent(parent, false);
            image.rectTransform.anchoredPosition = new Vector2(x, 0);
            image.rectTransform.sizeDelta = new Vector2(width, width * 96 / 256);
            image.texture = Resources.Load<Texture2D>("Freeman/RankIcons");
            image.raycastTarget = false;
            image.enabled = false;
        }

        public bool Show(string grade)
        {
            if (shown == grade) return image.enabled;
            shown = grade;
            int index = System.Array.IndexOf(Order, grade);
            image.enabled = index >= 0 && image.texture;
            if (image.enabled)
                image.uvRect = new Rect((index % 2) * .5f, 1 - (index / 2 + 1) * .1875f, .5f, .1875f);
            return image.enabled;
        }
    }

    internal sealed class RankWord
    {
        readonly RankAssets assets;
        readonly MeshFilter[] letters = new MeshFilter[3];
        readonly MeshRenderer[] renderers = new MeshRenderer[3];
        readonly MeshRenderer[] impacts = new MeshRenderer[3];
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        static readonly int Rank = Shader.PropertyToID("_Rank");
        static readonly int Casting = Shader.PropertyToID("_Casting");
        static readonly int Flash = Shader.PropertyToID("_ImpactFlash");
        static readonly int Tint = Shader.PropertyToID("_Tint");
        static readonly int Strike = Shader.PropertyToID("_Strike");
        static readonly int ToPanel = Shader.PropertyToID("_RankToPanel");
        static readonly int PanelZ = Shader.PropertyToID("_RankPanelZ");
        readonly Transform root;
        readonly float width, height;
        RankView view;
        string grade;
        RankAssets.Glyph glyph;
        bool settled;

        public RankWord(RankAssets assets, Transform parent, string name, Vector2 position, float width, float height)
        {
            this.assets = assets;
            this.width = width;
            this.height = height;
            root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.localPosition = position;
            root.localRotation = RankView.Side.Rotation;
            for (int i = 0; i < letters.Length; i++)
            {
                var obj = new GameObject("Letter " + i, typeof(MeshFilter), typeof(MeshRenderer));
                obj.transform.SetParent(root, false);
                letters[i] = obj.GetComponent<MeshFilter>();
                var r = renderers[i] = obj.GetComponent<MeshRenderer>();
                r.sharedMaterial = assets.Material;
                r.sortingOrder = parent.GetComponent<Canvas>().sortingOrder + 2;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.enabled = false;
            }
        }

        public void Show(string value, float elapsed = 2)
        {
            if (grade != value)
            {
                grade = value;
                settled = false;
                bool valid = assets.TryGet(value, out glyph);
                for (int i = 0; i < letters.Length; i++)
                {
                    if (impacts[i]) impacts[i].enabled = false;
                    renderers[i].enabled = valid && i < value.Length;
                    letters[i].sharedMesh = renderers[i].enabled ? glyph.Mesh : null;
                }
                if (!valid) return;
                var size = glyph.Mesh.bounds.size;
                float span = size.x + (grade.Length - 1) * glyph.Stride;
                float scale = Mathf.Min(width / span, height / size.y);
                root.localScale = Vector3.one * scale;
                view = grade == "牛" ? RankView.Shallow : RankView.Side;
                root.localRotation = view.Rotation;
                // Keep the back edge of the word in front of its panel.
                Vector3 axis = Quaternion.Inverse(root.localRotation) * Vector3.forward;
                float depthExtent = (span * Mathf.Abs(axis.x) + size.y * Mathf.Abs(axis.y) + size.z * Mathf.Abs(axis.z)) * .5f;
                var anchor = root.localPosition;
                anchor.z = -Mathf.Max(.48f * height, (depthExtent + 1) * scale);
                root.localPosition = anchor;
            }
            if (glyph == null) return;
            var first = RankPose.At(grade, 0, elapsed);
            if (settled && first.Casting == 1) return;
            settled = first.Casting == 1;
            float depth = glyph.Mesh.bounds.extents.z;
            for (int i = 0; i < grade.Length; i++)
            {
                float x = (i - (grade.Length - 1) * .5f) * glyph.Stride;
                var pose = i == 0 ? first : RankPose.At(grade, i, elapsed);
                renderers[i].enabled = pose.Opacity > .001f;
                var hit = settled ? default : RankImpact.At(grade, i, elapsed);
                view.Apply(letters[i].transform, pose, hit, grade, x);
                ShowImpact(i, hit, x, depth);
                BeginBlock(letters[i].transform);
                block.SetFloat(Casting, first.Casting);
                block.SetFloat(Flash, hit.Flash);
                block.SetVector(Rank, new Vector4(glyph.Kind, glyph.Chroma, x, pose.Opacity));
                renderers[i].SetPropertyBlock(block);
            }
        }

        // Object to panel, in the same 100-unit coordinates as the preview.
        // It stays valid as the head or the entire wall moves in the world.
        void BeginBlock(Transform part)
        {
            var position = view.Rotation * part.localPosition;
            block.Clear();
            block.SetFloat(PanelZ, -root.localPosition.z / root.localScale.x);
            block.SetMatrix(ToPanel, Matrix4x4.TRS(position, view.Rotation * part.localRotation, part.localScale));
        }

        void ShowImpact(int i, RankImpact hit, float x, float depth)
        {
            if (!hit.Active || !renderers[i].enabled)
            {
                if (impacts[i]) impacts[i].enabled = false;
                return;
            }
            // Only animated results need these planes. Reuse them on replay.
            if (!impacts[i])
            {
                var plane = RhythmStage.MakePrimitive("Impact " + i, PrimitiveType.Quad, assets.ImpactMaterial, root);
                // Keep all three axes uniform for the panel projection.
                plane.localScale = Vector3.one * 196;
                impacts[i] = plane.GetComponent<MeshRenderer>();
                impacts[i].sortingOrder = renderers[i].sortingOrder - 1;
            }
            var effect = impacts[i];
            effect.enabled = true;
            effect.transform.localPosition = new Vector3(x, 0, depth + 1);
            BeginBlock(effect.transform);
            block.SetVector(Tint, hit.Tint);
            block.SetVector(Strike, new Vector4(hit.Age, hit.Power, hit.Shadow, 0));
            effect.SetPropertyBlock(block);
        }
    }
}
