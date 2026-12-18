using UnityEngine;

namespace Freeman
{
    // All times are relative to the first frame of the result panel. Keeping
    // the approach and compression analytic makes replay frame-rate independent.
    internal readonly struct RankImpact
    {
        public readonly float Age, Power, Approach, Press, Flash, Shadow;
        public readonly Vector3 Tint;
        public bool Active => Power > 0 && Age < 1;

        static float Smooth(float t, float start, float end) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, t));

        RankImpact(float time, float contact, float power, Vector3 tint)
        {
            float dt = time - contact;
            Tint = tint;
            Power = power;
            Age = dt / (.18f + .23f * power);
            // Pull back slowly, then cover most of the distance in the last
            // 50 ms. Hold maximum compression from 16 to 55 ms after contact.
            float fall = Mathf.Clamp01(1 + dt / .155f);
            Approach = (.73f + .27f * Smooth(dt, -.355f, -.17f)) * (1 - fall * fall * fall);
            Press = power * Smooth(dt, 0, .016f) * (1 - Smooth(dt, .055f, .117f));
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
                    return new RankImpact(time, .56f, .82f, i == 0
                        ? new Vector3(1, .13f, .52f) : new Vector3(1, .29f, .74f));
                case "SSS":
                    var tint = i == 0 ? new Vector3(.04f, .84f, 1) :
                        i == 1 ? new Vector3(.65f, .26f, 1) : new Vector3(1, .38f, .13f);
                    return new RankImpact(time, .55f + .105f * i, .92f, tint);
                case "牛":
                    return new RankImpact(time, .70f, 1.1f, new Vector3(1, .55f, .07f));
                default:
                    return default;
            }
        }

        public void Apply(Transform obj, RankPose pose, string grade, float x, float depth)
        {
            // The grade sits left of the viewer. Compensate parallax so the
            // next airborne S clears the one already planted on the panel.
            bool gold = grade == "牛";
            float distance = 106 * Power * Approach;
            float offset = distance * (grade == "SSS" ? .68f : grade == "SS" ? .43f : gold ? .22f : .30f);
            float rise = gold ? 20 : grade == "SSS" ? 34 : 31;
            float size = gold
                ? 1 + (pose.Scale - 1) * Approach * .22f - .115f * Approach * Power
                : 1 + (pose.Scale - 1) * Approach - .015f * Approach * Power;
            // Once contact is made the back face stays on the plane. Only
            // the material thickness and outline recover from compression.
            float compression = .675f * Press;
            obj.localPosition = new Vector3(x * (1 + .085f * Approach) + offset, rise * Power * Approach,
                -distance + compression * depth);
            var rotation = (pose.Rotation + Vector3.right * (gold ? 24 : -13)) * Approach;
            obj.localRotation = Quaternion.Euler(rotation);
            obj.localScale = new Vector3(1 + .068f * Press, 1 - .185f * Press, 1 - compression) * size;
        }
    }
}
