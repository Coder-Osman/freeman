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
        internal readonly Material Material;
        static readonly int Phase = Shader.PropertyToID("_Phase");

        public RankAssets()
        {
            Material = new Material(Resources.Load<Shader>("Freeman/RankLetter"));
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
        }
    }

    // Offsets use the same 100-unit letter height as the meshes. Each S/B/A
    // can enter independently, but texture coordinates span the complete word.
    internal readonly struct RankPose
    {
        public readonly Vector3 Offset, Rotation;
        public readonly float Scale, Opacity;

        RankPose(float x, float y, float pitch, float yaw, float roll, float scale, float opacity)
        {
            Offset = new Vector3(x, y, 0);
            Rotation = new Vector3(pitch, yaw, roll);
            Scale = scale;
            Opacity = opacity;
        }

        public static RankPose At(string grade, int i, float time)
        {
            float sign = i == 0 ? -1 : 1;
            float delay = grade switch
            {
                "BB" => i * .075f,
                "BBB" => Mathf.Abs(i - 1) * .135f,
                "AAA" => i * .115f,
                "SSS" => i * .145f,
                _ => 0
            };
            float duration = grade switch
            {
                "C" => .64f, "BBB" => .6f, "A" => .69f, "AA" => .65f,
                "S" => .49f, "SS" => .72f, "SSS" => .76f, "牛" => 1.14f,
                _ => .55f
            };
            float t = Mathf.Clamp01((time - delay) / duration);
            float remaining = (1 - t) * (1 - t) * (1 - t);
            float arch = 4 * t * (1 - t);
            float alpha = Mathf.SmoothStep(0, 1, t * 2.8f);
            switch (grade)
            {
                case "D": // Draw the brushed surface horizontally into place.
                    return new RankPose(-38 * remaining, 0, 0, -17 * remaining, 0, 1, alpha);
                case "C":
                    return new RankPose(9 * arch, -28 * remaining, 0, 0, -38 * remaining, .9f + .1f*t, alpha);
                case "B":
                    return new RankPose(0, 0, 0, 68 * remaining, 0, 1, alpha);
                case "BB":
                    return new RankPose(0, sign * 44 * remaining, -sign * 22 * remaining, 0, 0, 1, alpha);
                case "BBB":
                    return new RankPose((i - 1) * 22 * remaining, 0, 0, (i - 1) * 45 * remaining, 0,
                        1 - .56f * remaining + .05f * arch, alpha);
                case "A":
                    return new RankPose(0, -38 * remaining + 6 * arch, 34 * remaining, 0, 0, 1, alpha);
                case "AA":
                    return new RankPose(sign * 31 * remaining, 0, 0, sign * 39 * remaining, 0, 1, alpha);
                case "AAA":
                    return new RankPose(0, 42 * remaining - 5 * arch, -42 * remaining, 0, -7 * remaining, 1, alpha);
                case "S":
                    return new RankPose(36 * remaining, 34 * remaining, 0, 0, -12 * remaining, 1 - .18f * remaining, alpha);
                case "SS":
                    return new RankPose(sign * 26 * remaining, sign * 18 * remaining, 0, 0,
                        sign * 53 * remaining, 1 - .24f * remaining, alpha);
                case "SSS":
                    return new RankPose(0, -42 * remaining + 9 * arch, 0, -52 * remaining,
                        0, 1 - .46f * remaining, alpha);
                case "牛": // A short strike, then a single softer rebound.
                    float fall = Mathf.Max(0, 1 - t / .39f);
                    float rebound = Mathf.Clamp01((t - .39f) / .61f);
                    float lift = Mathf.Sin(rebound * Mathf.PI) * (1 - rebound);
                    return new RankPose(0, 37 * fall * fall + 12 * lift, -23 * fall, 0, 0,
                        1 + .28f * fall - .09f * (1 - rebound) + .175f * lift, alpha);
                default:
                    return new RankPose(0, 0, 0, 0, 0, 1, 1);
            }
        }
    }

    internal sealed class RankWord
    {
        readonly RankAssets assets;
        readonly MeshFilter[] letters = new MeshFilter[3];
        readonly MeshRenderer[] renderers = new MeshRenderer[3];
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        static readonly int Rank = Shader.PropertyToID("_Rank");
        readonly Transform root;
        readonly float width, height;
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
            root.localPosition = new Vector3(position.x, position.y, -40);
            for (int i = 0; i < letters.Length; i++)
            {
                var obj = new GameObject("Letter " + i, typeof(MeshFilter), typeof(MeshRenderer));
                obj.transform.SetParent(root, false);
                letters[i] = obj.GetComponent<MeshFilter>();
                var r = renderers[i] = obj.GetComponent<MeshRenderer>();
                r.sharedMaterial = assets.Material;
                r.sortingOrder = parent.GetComponent<Canvas>().sortingOrder + 1;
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
                    renderers[i].enabled = valid && i < value.Length;
                    letters[i].sharedMesh = renderers[i].enabled ? glyph.Mesh : null;
                }
                if (!valid) return;
                var size = glyph.Mesh.bounds.size;
                root.localScale = Vector3.one * Mathf.Min(width / (size.x + (grade.Length - 1) * glyph.Stride), height / size.y);
            }
            if (glyph == null || (settled && elapsed >= 1.15f)) return;
            settled = elapsed >= 1.15f;
            for (int i = 0; i < grade.Length; i++)
            {
                float x = (i - (grade.Length - 1) * .5f) * glyph.Stride;
                var pose = RankPose.At(grade, i, elapsed);
                renderers[i].enabled = pose.Opacity > .001f;
                var obj = letters[i].transform;
                obj.localPosition = Vector3.right * x + pose.Offset;
                obj.localRotation = Quaternion.Euler(pose.Rotation);
                obj.localScale = Vector3.one * pose.Scale;
                block.SetVector(Rank, new Vector4(glyph.Kind, glyph.Chroma, x, pose.Opacity));
                renderers[i].SetPropertyBlock(block);
            }
        }
    }
}
