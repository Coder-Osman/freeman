using UnityEngine;

namespace Freeman
{
    // All times are relative to the first frame of the result panel. Keeping
    // the approach analytic makes replay frame-rate independent.
    internal readonly struct RankImpact
    {
        public readonly float Age, Power, Approach, Flash, Shadow;
        public readonly Vector3 Tint;
        public bool Active => Power > 0 && Age < 1;

        static float Smooth(float t, float start, float end) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, t));

        // Leave 40 ms between one landing and the next descent.
        const float FirstContact = .64f, FallSeconds = .24f;
        public static float Delay(int i) => .28f * i;
        public static float SequenceDuration(int count) => FirstContact + Delay(count - 1) + .40f;

        RankImpact(float time, float contact, float power, Vector3 tint, float fallSeconds = .155f)
        {
            float dt = time - contact;
            Tint = tint;
            Power = power;
            Age = dt / (.18f + .23f * power);
            // Pull back before each descent. Only the light changes after contact.
            float fall = Mathf.Clamp01(1 + dt / fallSeconds);
            float pull = Smooth(dt + fallSeconds, -.20f, -.015f);
            Approach = (.73f + .27f * pull) * (1 - fall * fall * fall);
            Flash = power * Smooth(dt, -.004f, .009f) * (1 - Smooth(dt, .031f, .115f));
            Shadow = Smooth(time, .035f, .18f) * (.17f + .83f * (1 - Approach)) * (1 - Smooth(Age, .20f, 1));
        }

        public static RankImpact At(string grade, int i, float time)
        {
            switch (grade)
            {
                case "S":
                    return new RankImpact(time, .48f, .72f, new Vector3(.07f, .77f, 1));
                case "SS":
                    return new RankImpact(time - Delay(i), FirstContact, .82f, i == 0
                        ? new Vector3(1, .13f, .52f) : new Vector3(1, .29f, .74f), FallSeconds);
                case "SSS":
                    var tint = i == 0 ? new Vector3(.04f, .84f, 1) :
                        i == 1 ? new Vector3(.65f, .26f, 1) : new Vector3(1, .38f, .13f);
                    return new RankImpact(time - Delay(i), FirstContact, .92f, tint, FallSeconds);
                case "牛":
                    return new RankImpact(time, .70f, 1.1f, new Vector3(1, .55f, .07f));
                default:
                    return default;
            }
        }
    }

    // The preview uses YXZ, +Z toward the viewer. Reflect Z once for Unity.
    // Layout (wall, result, icon) never changes the camera or the motion.
    internal readonly struct RankView
    {
        public static readonly RankView Side = new RankView(.23f, .61f);
        public static readonly RankView Shallow = new RankView(.16f, .31f);
        public readonly Quaternion Rotation;
        readonly float offset, rise;

        RankView(float pitch, float yaw)
        {
            Rotation = Quaternion.Euler(-pitch * Mathf.Rad2Deg, yaw * Mathf.Rad2Deg, 0);
            offset = Mathf.Tan(yaw) * Mathf.Cos(pitch);
            rise = Mathf.Sin(pitch);
        }

        public void Apply(Transform letter, RankPose pose, RankImpact hit, string grade, float x)
        {
            // Keep the drive in the word's own frame. The projection onto
            // the score panel is shared by the glyph and its contact wave.
            bool gold = grade == "牛";
            float approach = hit.Approach;
            float lift = hit.Power * approach;
            float distance = 128 * lift;
            float travel = grade == "SSS" || x > 0 ? .105f : grade == "SS" ? -.24f : gold ? -.19f : -.35f;
            var position = new Vector3(x * (1 + .085f * approach) + distance * (offset + travel),
                distance * rise + 21 * lift, -distance);
            var rotation = (pose.Rotation + Vector3.right * (gold ? 24 : -13)) * approach;
            float size = 1 + (pose.Scale - 1) * approach * (gold ? .45f : 1) + (grade.Length > 1 ? .13f : .205f) * lift;
            letter.SetLocalPositionAndRotation(position, Quaternion.Euler(rotation));
            letter.localScale = Vector3.one * size;
        }
    }
}
