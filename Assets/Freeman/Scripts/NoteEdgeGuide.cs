using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Freeman
{
    // Collect upcoming note heads during the normal stage pass. Never rely on
    // an active note renderer: the cue starts before the note itself appears.
    internal sealed class NoteEdgeGuide
    {
        internal const string AnglePreference = "Freeman.Room.ViewHalfAngleDegrees";
        internal const float AnchorFraction = 1f / 20, TriangleOpacity = .6f;
        internal const float CircumdiameterDegrees = 5, TriangleInsetDegrees = 4;
        internal const double FadeStart = 1.7, FadeComplete = 1.5;
        internal const int StepDegrees = 5, SafetyMargin = 10, MaxDegrees = 90;
        internal static int SavedHalfAngle
        {
            get
            {
                int angle = PlayerPrefs.GetInt(AnglePreference, 0);
                return angle > 0 && angle <= MaxDegrees - SafetyMargin ? angle : 0;
            }
        }

        // Keep the saved, narrower view for marker placement. The turn cue
        // triggers at the red line the player confirmed during calibration.
        internal static int TriggerHalfAngle(int savedHalfAngle) =>
            savedHalfAngle > 0 ? Mathf.Min(savedHalfAngle + SafetyMargin, MaxDegrees) : 0;

        [System.Flags]
        internal enum Side { None = 0, Left = 1, Right = 2, Both = Left | Right }

        internal struct Frame
        {
            readonly double start, full;
            readonly float sinLimit, cosLimit;
            readonly Matrix4x4 view, leftClip, rightClip;
            internal float Left { get; private set; }
            internal float Right { get; private set; }
            internal Side Sides => (Left > 0 ? Side.Left : Side.None) | (Right > 0 ? Side.Right : Side.None);

            internal Frame(double noteLead, Matrix4x4 view, Matrix4x4 leftClip, Matrix4x4 rightClip, int halfAngle = 0)
            {
                start = FadeStart * noteLead;
                full = FadeComplete * noteLead;
                float limit = TriggerHalfAngle(halfAngle) * Mathf.Deg2Rad;
                sinLimit = Mathf.Sin(limit);
                cosLimit = Mathf.Max(0, Mathf.Cos(limit));
                this.view = view;
                this.leftClip = leftClip;
                this.rightClip = rightClip;
                Left = Right = 0;
            }

            internal void Include(NoteState state, double until, Vector3 target)
            {
                if (start <= 0 || state != NoteState.Pending || until < 0 || until >= start ||
                    (Left >= 1 && Right >= 1)) return;

                // Compute each frame from song time. A later note cannot dim an
                // earlier one, and a side without any qualifying notes clears immediately.
                Side side = Outside(target);
                if (side == Side.None) return;
                float amount = until <= full ? 1 : (float)((start - until) / (start - full));
                if ((side & Side.Left) != 0) Left = Mathf.Max(Left, amount);
                if ((side & Side.Right) != 0) Right = Mathf.Max(Right, amount);
            }

            Side Outside(Vector3 target)
            {
                Vector3 headSpace = view.MultiplyPoint3x4(target);
                float lateral = Mathf.Abs(headSpace.x);
                if (sinLimit > 0)
                {
                    // Signed distance to the nearer horizontal boundary. This also
                    // handles a 90° disappearance angle without tan(90°).
                    if (lateral * cosLimit + headSpace.z * sinLimit <= .000001f) return Side.None;
                }

                // Projecting a point behind the viewer would mirror the turn.
                if (headSpace.z >= 0)
                {
                    if (lateral < .00001f) return headSpace.z == 0 ? Side.None : Side.Both;
                    return headSpace.x < 0 ? Side.Left : Side.Right;
                }
                if (sinLimit > 0) return headSpace.x < 0 ? Side.Left : Side.Right;

                // A note inside either eye's horizontal frustum needs no turn.
                // Looking above or below a note alone must not request a turn.
                var p = new Vector4(target.x, target.y, target.z, 1);
                Vector4 a = leftClip * p, b = rightClip * p;
                if (a.x < -a.w && b.x < -b.w) return Side.Left;
                if (a.x >  a.w && b.x >  b.w) return Side.Right;
                return Side.None;
            }
        }

        readonly Camera camera;
        readonly Material material;
        readonly int halfAngle;
        readonly Mesh quads;
        readonly MeshRenderer overlay;
        readonly NoteEdgeLog log = new NoteEdgeLog();
        int drawFrame = -1;
        static readonly int SidesId = Shader.PropertyToID("_Sides");

        static readonly int LeftRayId = Shader.PropertyToID("_LeftRay");
        static readonly int RightRayId = Shader.PropertyToID("_RightRay");

        internal NoteEdgeGuide(Camera camera, int halfAngle = 0)
        {
            this.camera = camera;
            this.halfAngle = halfAngle;
            material = new Material(Resources.Load<Shader>("Freeman/NoteEdgeGuide"));
            float radius = Mathf.Tan(.5f * CircumdiameterDegrees * Mathf.Deg2Rad);
            material.SetFloat("_AnchorFraction", AnchorFraction);
            material.SetFloat("_RadiusTan", radius);
            material.SetFloat("_InsetTan", Mathf.Tan(TriangleInsetDegrees * Mathf.Deg2Rad));
            // Ink green (#0B4F3A). Premultiply once in the active working space.
            Color ink = new Color32(11, 79, 58, 255);
            if (QualitySettings.activeColorSpace == ColorSpace.Linear) ink = ink.linear;
            material.SetVector("_TriangleInk", new Vector4(ink.r, ink.g, ink.b, 1) * TriangleOpacity);
            // X selects the side. Z runs from the inner to the outer edge in the shader.
            quads = new Mesh
            {
                name = "Offscreen note markers",
                vertices = new[]
                {
                    new Vector3(-1,-1,1), new Vector3(-.5f,-1,0), new Vector3(-1,1,1), new Vector3(-.5f,1,0),
                    new Vector3(1,-1,1), new Vector3(.5f,-1,0), new Vector3(1,1,1), new Vector3(.5f,1,0)
                },
                triangles = new[] { 0,1,2, 2,1,3, 4,5,6, 6,5,7 }
            };
            quads.UploadMeshData(true);

            // Transparent sorting order precedes the material queue. Draw above
            // the ice rails, note heads and Hold cursor (orders 1, 2 and 3).
            var surface = new GameObject(quads.name);
            surface.transform.SetParent(camera.transform, false);
            surface.AddComponent<MeshFilter>().sharedMesh = quads;
            overlay = surface.AddComponent<MeshRenderer>();
            overlay.enabled = false;
            overlay.sharedMaterial = material;
            overlay.sortingOrder = 4;
            overlay.shadowCastingMode = ShadowCastingMode.Off;
            overlay.receiveShadows = false;
            overlay.allowOcclusionWhenDynamic = false;
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
        }

        // Keep the one-frame, one-camera lifetime even if gameplay pauses or
        // calibration ends without submitting another draw.
        void BeforeCamera(ScriptableRenderContext context, Camera current)
        {
            if (!overlay) return;
            bool visible = current == camera && drawFrame == Time.frameCount;
            if (overlay.enabled != visible) overlay.enabled = visible;
        }

        internal Frame BeginFrame(Transform stage, double noteLead)
        {
            log.Begin(camera, halfAngle);
            Matrix4x4 world = stage.localToWorldMatrix;
            Matrix4x4 view = camera.worldToCameraMatrix * world;
            if (halfAngle > 0) return new Frame(noteLead, view, default, default, halfAngle);
            if (!camera.stereoEnabled)
            {
                Matrix4x4 clip = camera.projectionMatrix * view;
                return new Frame(noteLead, view, clip, clip);
            }
            Matrix4x4 Clip(Camera.StereoscopicEye eye) =>
                camera.GetStereoProjectionMatrix(eye) * camera.GetStereoViewMatrix(eye) * world;
            return new Frame(noteLead, view, Clip(Camera.StereoscopicEye.Left), Clip(Camera.StereoscopicEye.Right));
        }

        internal void Draw(in Frame frame)
        {
            log.Marker(frame.Sides);
            Draw(frame.Left, frame.Right, halfAngle, false);
        }

        internal void DrawCalibration(int angle) => Draw(1, 1, angle, true);

        void Draw(float leftAmount, float rightAmount, int angle, bool calibrating)
        {
            bool visible = leftAmount > 0 || rightAmount > 0;
            drawFrame = visible ? Time.frameCount : -1;
            if (!visible) return;
            material.SetVector(SidesId, new Vector4(leftAmount, rightAmount,
                calibrating ? 1 : 0, calibrating || angle > 0 ? 1 : 0));
            if (calibrating || angle > 0)
            {
                // Project directions at infinity so the same bearing is used in both eyes.
                Vector3 forward = camera.transform.forward * Mathf.Cos(angle * Mathf.Deg2Rad);
                Vector3 right = camera.transform.right * Mathf.Sin(angle * Mathf.Deg2Rad);
                material.SetVector(LeftRayId, forward - right);
                material.SetVector(RightRayId, forward + right);
            }
        }

        internal void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            log.Marker(Side.None);
            log.Flush();
            if (overlay)
            {
                overlay.enabled = false;
                Object.Destroy(overlay.gameObject);
            }
            Object.Destroy(material);
            Object.Destroy(quads);
        }
    }
}
