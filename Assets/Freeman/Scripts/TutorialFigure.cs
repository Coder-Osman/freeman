using UnityEngine;

namespace Freeman
{
    // Coordinates are local to the demonstration. +X is the viewer's right,
    // and the instructor faces -Z. Every joint is sampled from the music clock.
    internal sealed class TutorialFigure
    {
        readonly Transform head, chest, hips, spine, neckline;
        readonly Transform[] shoulders = new Transform[2], elbows = new Transform[2], hands = new Transform[2],
            upper = new Transform[2], lower = new Transform[2], knees = new Transform[2],
            thighs = new Transform[2], shins = new Transform[2], shoes = new Transform[2];
        readonly Renderer[] parts;
        readonly MaterialPropertyBlock tint = new MaterialPropertyBlock();
        readonly float size;
        readonly Transform body;
        readonly Material material;

        internal TutorialFigure(Transform parent, Material material, float size)
        {
            this.size = size;
            this.material = material;
            body = new GameObject("Instructor").transform;
            body.SetParent(parent, false);
            head = Joint("Head", .32f);
            chest = Joint("Chest", .092f);
            hips = Joint("Hips", .102f);
            spine = Rod("Spine");
            neckline = Rod("Neck");
            for (int i = 0; i < 2; ++i)
            {
                string side = i == 0 ? "Screen left " : "Screen right ";
                shoulders[i] = Rod(side + "shoulder");
                upper[i] = Rod(side + "upper arm");
                lower[i] = Rod(side + "forearm");
                elbows[i] = Joint(side + "elbow", .079f);
                hands[i] = Joint(side + "hand", .0945f);
                thighs[i] = Rod(side + "thigh");
                shins[i] = Rod(side + "shin");
                knees[i] = Joint(side + "knee", .085f);
                shoes[i] = Joint(side + "foot", .093f);
                shoes[i].localScale = Vector3.Scale(shoes[i].localScale, new Vector3(1, .78f, 2.3f));
            }
            parts = body.GetComponentsInChildren<Renderer>();
        }

        Transform Joint(string name, float diameter)
        {
            var joint = RhythmStage.MakePrimitive(name, PrimitiveType.Sphere, material, body);
            joint.localScale = Vector3.one * (diameter * size);
            return joint;
        }

        Transform Rod(string name) => RhythmStage.MakePrimitive(name, PrimitiveType.Cylinder, material, body);

        void Connect(Transform rod, Vector3 a, Vector3 b, float width)
        {
            var segment = b - a;
            rod.localPosition = (a + b) * .5f;
            rod.localRotation = Quaternion.FromToRotation(Vector3.up, segment);
            rod.localScale = new Vector3(width * size, segment.magnitude * .5f, width * size);
        }

        // Two equal links bend in a specified plane. The wrist stays exactly on
        // the target even on a cross-body reach.
        void Bend(Transform first, Transform second, Transform pivot, Vector3 a, Vector3 b, Vector3 pole, float length)
        {
            var axis = b - a;
            var outwards = Vector3.ProjectOnPlane(pole, axis).normalized;
            var mid = (a + b) * .5f + outwards * Mathf.Sqrt(Mathf.Max(0, length * length - .25f * axis.sqrMagnitude));
            pivot.localPosition = mid;
            Connect(first, a, mid, .067f);
            Connect(second, mid, b, .058f);
        }

        internal Vector3 Rest(int side) => new Vector3(side * .31f, -.42f, -.26f) * size;

        internal void Pose(Vector3 center, float travel, float floor, Vector3 left, Vector3 right, float alpha)
        {
            float phase = travel / (.44f * size);
            float bounce = Mathf.Abs(Mathf.Sin(Mathf.PI * phase));
            var shoulder = center + Vector3.up * (.034f * size * bounce);
            float height = Mathf.Clamp(center.y - floor, 1.5f * size, 2.65f * size);
            var pelvis = shoulder + new Vector3(0, -.40f * height, .06f * size);
            chest.localPosition = shoulder;
            hips.localPosition = pelvis;
            head.localPosition = shoulder + Vector3.up * (.29f * size);
            Connect(spine, pelvis, shoulder, .085f);
            Connect(neckline, shoulder, head.localPosition, .065f);
            for (int i = 0; i < 2; i++)
            {
                int side = 2 * i - 1;
                var socket = shoulder + Vector3.right * (side * size * .225f);
                Connect(shoulders[i], shoulder, socket, .069f);
                hands[i].localPosition = i == 0 ? left : right;
                Bend(upper[i], lower[i], elbows[i], socket, hands[i].localPosition,
                    new Vector3(side * .64f, -1, .15f), .54f * size);
                // Alternate planted and swinging feet. Stopped beats retain the last pose.
                float step = Mathf.Repeat(phase + i, 2f);
                float lift = step < 1 ? Mathf.Sin(Mathf.PI * step) : 0;
                float ahead = step < 1 ? 2 * Mathf.SmoothStep(0, 1, step) - step : 2 - step;
                var foot = center + new Vector3(side * .17f * size, -height + .12f * size * lift,
                    (.5f - ahead) * .44f * size * Mathf.Clamp01(phase));
                shoes[i].localPosition = foot;
                Bend(thighs[i], shins[i], knees[i], pelvis, foot, new Vector3(side * .15f, 0, -1), .324f * height);
            }
            foreach (var part in parts)
            {
                var joint = part.transform;
                var color = joint == hands[0] ? new Color(.36f, 1, .82f)
                    : joint == hands[1] ? new Color(1, .86f, .16f)
                    : new Color(.93f, .96f, 1);
                RhythmNoteVisuals.SetOpacity(part, color, alpha, tint);
            }
        }
    }
}
