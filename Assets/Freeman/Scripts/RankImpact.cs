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

        public void Apply(Transform obj, RankPose pose, string grade, float x)
        {
            // The grade sits left of the viewer. Compensate parallax so the
            // next airborne S clears the one already planted on the panel.
            bool gold = grade == "牛";
            float distance = 106 * Power * Approach;
            bool secondMirror = grade == "SS" && x > 0;
            float travel = grade == "SSS" ? .68f : grade == "SS" ? .43f : gold ? .22f : .30f;
            float offset = distance * (secondMirror ? .79f : travel);
            float rise = gold ? 20 : grade == "SSS" ? 34 : 31;
            float size = gold
                ? 1 + (pose.Scale - 1) * Approach * .22f - .115f * Approach * Power
                : 1 + (pose.Scale - 1) * Approach - .015f * Approach * Power;
            // The second mirror turns its broad face toward the viewer in flight.
            if (secondMirror) size -= .055f * Approach;
            obj.localPosition = new Vector3(x * (1 + .085f * Approach) + offset, rise * Power * Approach, -distance);
            var rotation = (pose.Rotation + Vector3.right * (gold ? 24 : -13)) * Approach;
            obj.localRotation = Quaternion.Euler(rotation);
            obj.localScale = Vector3.one * size;
        }
    }
}
