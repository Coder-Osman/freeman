using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Freeman
{
    // Collect upcoming note heads during the normal stage pass. Never rely on
    // an active note renderer: the cue starts before the note itself appears.
    internal sealed class NoteEdgeGuide
    {
        [System.Flags]
        internal enum Side { None = 0, Left = 1, Right = 2, Both = Left | Right }

        internal struct Frame
        {
            readonly double lead;
            readonly Matrix4x4 view, leftClip, rightClip;
            internal Side Sides { get; private set; }

            internal Frame(double noteLead, Matrix4x4 view, Matrix4x4 leftClip, Matrix4x4 rightClip)
            {
                lead = 1.5 * noteLead;
                this.view = view;
                this.leftClip = leftClip;
                this.rightClip = rightClip;
                Sides = Side.None;
            }

            internal void Include(NoteState state, double until, Vector3 target)
            {
                if (lead <= 0 || state != NoteState.Pending || until < 0 || until > lead + 1e-7 || Sides == Side.Both)
                    return;

                // A perspective divide mirrors points behind the viewer. Use
                // signed head-space X there, with both turns valid at exactly 180°.
                Vector3 headSpace = view.MultiplyPoint3x4(target);
                if (headSpace.z >= 0)
                {
                    if (headSpace.z == 0 && Mathf.Abs(headSpace.x) < .00001f) return;
                    Sides |= Mathf.Abs(headSpace.x) < .00001f ? Side.Both : headSpace.x < 0 ? Side.Left : Side.Right;
                    return;
                }

                // A note inside either eye's horizontal frustum needs no turn.
                // Looking above or below a note alone must not request a turn.
                var p = new Vector4(target.x, target.y, target.z, 1);
                Vector4 a = leftClip * p, b = rightClip * p;
                if (a.x < -a.w && b.x < -b.w) Sides |= Side.Left;
                if (a.x >  a.w && b.x >  b.w) Sides |= Side.Right;
            }
        }

        readonly Camera camera;
        readonly Material material;
        readonly Mesh strips;
        static readonly int SidesId = Shader.PropertyToID("_Sides");

        internal NoteEdgeGuide(Camera camera)
        {
            this.camera = camera;
            material = new Material(Resources.Load<Shader>("Freeman/NoteEdgeGuide"));
            // Clip space spans [-1,1]. Z carries the gradient from inner to outer edge.
            const float stripWidth = .25f; // Fraction of each rendered eye viewport per side.
            const float inner = 1f - 2f * stripWidth;
            strips = new Mesh
            {
                name = "Offscreen note edge strips",
                vertices = new[]
                {
                    new Vector3(-1,-1,1), new Vector3(-inner,-1,0), new Vector3(-1,1,1), new Vector3(-inner,1,0),
                    new Vector3(1,-1,1), new Vector3(inner,-1,0), new Vector3(1,1,1), new Vector3(inner,1,0)
                },
                triangles = new[] { 0,1,2, 2,1,3, 4,5,6, 6,5,7 }
            };
            strips.UploadMeshData(true);
        }

        internal Frame BeginFrame(Transform stage, double noteLead)
        {
            Matrix4x4 world = stage.localToWorldMatrix;
            Matrix4x4 view = camera.worldToCameraMatrix * world;
            if (!camera.stereoEnabled)
            {
                Matrix4x4 clip = camera.projectionMatrix * view;
                return new Frame(noteLead, view, clip, clip);
            }
            Matrix4x4 Clip(Camera.StereoscopicEye eye) =>
                camera.GetStereoProjectionMatrix(eye) * camera.GetStereoViewMatrix(eye) * world;
            return new Frame(noteLead, view, Clip(Camera.StereoscopicEye.Left), Clip(Camera.StereoscopicEye.Right));
        }

        internal void Draw(Side sides)
        {
            if (sides == Side.None) return;
            material.SetVector(SidesId, new Vector4((sides & Side.Left) != 0 ? 1 : 0,
                (sides & Side.Right) != 0 ? 1 : 0, 0, 0));
            // Submit for this camera and frame only. Pauses and scene transitions
            // cannot leave a head-locked renderer behind.
            var draw = new RenderParams(material)
            {
                camera = camera,
                worldBounds = new Bounds(camera.transform.position, Vector3.one * 4),
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false
            };
            Graphics.RenderMesh(draw, strips, 0, Matrix4x4.identity);
        }

        internal void Dispose()
        {
            Object.Destroy(material);
            Object.Destroy(strips);
        }
    }
}
