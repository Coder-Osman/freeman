using UnityEngine;

namespace Freeman
{
    // All times are relative to the first frame of the result panel. Keeping
    // the approach, compression and rebound analytic makes replay frame-rate independent.
    internal readonly struct RankImpact
    {
        public readonly float Age, Power, Lift, Approach, Press, Flash, Shadow;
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
            float fall = Mathf.Clamp01(1 + dt / .30f);
            Approach = 1 - fall * fall * fall;
            Press = power * Smooth(dt, 0, .032f) * (1 - Smooth(dt, .032f, .125f));
            float bounce = Mathf.Clamp01((dt - .063f) / .212f);
            Lift = Approach + .105f * 4 * bounce * (1 - bounce);
            Flash = power * Smooth(dt, -.012f, .015f) * (1 - Smooth(dt, .015f, .145f));
            Shadow = Smooth(time, .035f, .18f) * (.24f + .76f * (1 - Approach)) * (1 - Smooth(Age, .15f, 1));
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
            // The panel is tilted and viewed from its right. Compensate for
            // parallax so the airborne letters don't hide the previous strike.
            float distance = 77 * Power * Lift;
            float offset = distance * (grade == "SSS" ? .48f : grade == "SS" ? .38f : .25f);
            // Leave clearance for the song title above the narrow result strip.
            float rise = grade == "SSS" ? 25 : 18;
            float size = grade == "牛"
                ? 1 + (pose.Scale - 1) * Approach * .22f - .085f * Lift * Power
                : 1 + (pose.Scale - 1) * Approach + .055f * Lift * Power;
            obj.localPosition = new Vector3(x * (1 + .09f * Lift) + offset, rise * Power * Lift - 3.5f * Press,
                -distance + .48f * Press * depth);
            obj.localRotation = Quaternion.Euler(pose.Rotation * Approach + Vector3.right * (7 * Press));
            obj.localScale = new Vector3(1 + .045f * Press, 1 - .11f * Press, 1 - .48f * Press) * size;
        }
    }
}
