using UnityEngine;
using UnityEngine.Rendering;

namespace Freeman
{
    // The V16 poster's animated solids, rings and chips in Start menu space.
    // One dynamic mesh, one stereo draw. The room supplies the sky and floor.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(AudioSource))]
    internal sealed class EntranceTitle : MonoBehaviour
    {
        const int VertexBytes = 20;
        const MeshUpdateFlags Upload = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
        TextAsset motion;
        Texture2D atlas;
        Material material;
        Mesh mesh;
        MeshRenderer display;
        AudioSource sound;
        int frames, fps, vertexStart, lastFrame;
        double startTime;
        bool synced;

        void Awake()
        {
            // Header (u32): rate, frame count, max vertices, glyph resolution,
            // vertex offsets including a sentinel. Followed by 3x2 R8 glyphs
            // and a stream of quads: float3 position, RGBA8 tint, UV8 + kind + light.
            motion = Resources.Load<TextAsset>("Freeman/EntranceMotion");
            var header = motion.GetData<int>();
            fps = header[0];
            frames = header[1];
            int capacity = header[2], cell = header[3];
            int pixels = cell * cell * 6, atlasStart = (frames + 5) * sizeof(int);
            vertexStart = atlasStart + pixels;
            atlas = new Texture2D(cell * 3, cell * 2, TextureFormat.R8, false, true)
                { name = "Entrance distances", wrapMode = TextureWrapMode.Clamp };
            atlas.LoadRawTextureData(motion.GetData<byte>().GetSubArray(atlasStart, pixels));
            atlas.Apply(false, true);

            mesh = new Mesh { name = "FREEMAN" };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(capacity,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm8, 4));
            var indices = new int[capacity / 4 * 6];
            for (int i = 0, v = 0; i < indices.Length; i += 6, v += 4)
            {
                indices[i] = indices[i + 3] = v;
                indices[i + 1] = v + 1;
                indices[i + 2] = indices[i + 4] = v + 2;
                indices[i + 5] = v + 3;
            }
            mesh.SetIndices(indices, MeshTopology.Triangles, 0, false);
            // Include the outer tips of the tangent planes during the overhead approach.
            mesh.bounds = new Bounds(new Vector3(0, 600, -200), new Vector3(3000, 1400, 800));
            GetComponent<MeshFilter>().sharedMesh = mesh;
            material = new Material(Resources.Load<Shader>("Freeman/Entrance")) { mainTexture = atlas };
            display = GetComponent<MeshRenderer>();
            display.sharedMaterial = material;
            display.shadowCastingMode = ShadowCastingMode.Off;
            display.receiveShadows = false;
            display.lightProbeUsage = LightProbeUsage.Off;
            display.reflectionProbeUsage = ReflectionProbeUsage.Off;

            sound = GetComponent<AudioSource>();
            sound.playOnAwake = false;
            sound.loop = false;
            sound.spatialBlend = 0;
            sound.volume = .58f;
            sound.clip = Resources.Load<AudioClip>("Freeman/EntranceSound");
        }

        // The room calls Show every tick. Only the menu's activation edge
        // should start the cue. Closing the menu also stops the audio.
        void OnEnable()
        {
            lastFrame = -1;
            ShowPose(0);
            synced = false;
            startTime = Time.realtimeSinceStartupAsDouble;
            sound.Play();
        }

        void OnDisable() => sound.Stop();

        void Update()
        {
            if (lastFrame == frames - 1) return;
            // The first audio buffer may start late on a cold launch. Follow
            // the playing clip and interpolate between mixer blocks for XR.
            // With audio disabled the unscaled clock still finishes the title.
            double now = Time.realtimeSinceStartupAsDouble;
            int sample = sound.timeSamples;
            if (sample > 0)
            {
                double elapsed = sample / (double)sound.clip.frequency;
                if (!synced || System.Math.Abs(now - startTime - elapsed) > .025)
                    startTime = now - elapsed;
                synced = true;
            }
            else if (!synced && sound.isPlaying && now - startTime < 1) return;
            ShowPose(now - startTime);
        }

        internal void ShowPose(double elapsed)
        {
            int frame = Mathf.Clamp((int)(elapsed * fps + 1e-6), 0, frames - 1);
            if (frame == lastFrame) return;
            lastFrame = frame;
            var offsets = motion.GetData<int>();
            int first = offsets[frame + 4], count = offsets[frame + 5] - first;
            display.enabled = count != 0;
            if (count == 0) return;

            mesh.SetVertexBufferData(motion.GetData<byte>(), vertexStart + first * VertexBytes,
                0, count * VertexBytes, 0, Upload);
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, count / 4 * 6)
                { bounds = mesh.bounds, vertexCount = count }, Upload);
        }

        void OnDestroy()
        {
            Destroy(mesh);
            Destroy(material);
            Destroy(atlas);
        }
    }
}
