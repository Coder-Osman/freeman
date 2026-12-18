using UnityEngine;
using static UnityEngine.Mathf;

namespace Freeman
{
    // Closed-form motion, in panel units and seconds. The tip is the pivot.
    // Unity's camera looks along +Z, so positive travel towards the eye subtracts Z.
    internal static class GyroMotion
    {
        public const float TravelSpeed = 1.5f;
        const float ApproachSeconds = 2.45f;
        public const float Contact = ApproachSeconds / TravelSpeed;
        const float SpinHz = 3.47f, PrecessionHz = .79f, Tilt = 32 * Deg2Rad;
        // Start with the tip just inside the top of the results view. Only the
        // first straight descent changes; the lift, strike and orbit keep their timing.
        const float EntryHeight = 1.30f, ApexHeight = .84f;
        const float FallDuration = .375f; // 0.25 s at the current travel speed.
        const float ApexTime = ApproachSeconds - FallDuration;
        // Stretch only the rising half of the parabola. Both sides meet at zero velocity.
        const float RiseStretch = 2f;
        static readonly float LiftTime = ApexTime - FallDuration*RiseStretch*Sqrt(.5f);
        const float Sweep = 3.65f, Width = .54f, Depth = .33f, Turns = 1.12f;
        const float Drag = .38f, Braking = 1.38f, FrameTurns = 1.68f, Lean = 5.6f;
        const float Tau = 2*PI, NearScale = 2.55f, Diameter = 182, Distance = 922;
        const float Settle = .66f;
        public const float Unit = Diameter/4.9f;
        public static readonly Vector3 Rest = new Vector3(-211,-13,-185);
        // The original trophy's lens looked down the grade slot. In the game both eyes
        // are centred on the panel. Correct the resting azimuth once, without billboarding.
        static readonly float SlotYaw = Atan2(Rest.x,Distance)*Rad2Deg;

        static float Smooth(float x)
        {
            x = Clamp01(x);
            return x*x*x*(10+x*(6*x-15));
        }

        // Match position, velocity and acceleration where the approach meets the orbit.
        static float Approach(float u, float start, float handle, float shoulder, float speed, float accel)
        {
            float v=1-u;
            return v*v*v*v*v*start + 5*u*v*v*v*v*handle + 10*u*u*v*v*v*shoulder
                + u*u*u*v*v*(.5f*accel-4*speed) - u*u*u*u*v*speed;
        }

        static Vector2 Route(float t)
        {
            float s=(t-ApproachSeconds)/Sweep, w=Tau*Turns;
            if (s<0)
            {
                float u=t/ApproachSeconds, ratio=ApproachSeconds/Sweep, rate=w*ratio;
                return new Vector2(Approach(u,1.22f,1.24f,1.02f,0,Width*rate*rate),
                    Approach(u,1,.87f,.68f,-Depth*rate,2*Drag*ratio*Depth*rate));
            }
            if (s>=1) return Vector2.zero;
            float radius=Exp(-Drag*s-Braking*s*s)*(1-Smooth((s-Settle)/(1-Settle)));
            return radius*new Vector2(Width*(1-Cos(w*s)),-Depth*Sin(w*s));
        }

        static float Height(float t)
        {
            if (t>=ApproachSeconds) return 0;
            if (t<LiftTime) return Lerp(EntryHeight,ApexHeight*.5f,t/LiftTime);
            float phase=(t-ApexTime)/FallDuration;
            if (phase<0) phase/=RiseStretch;
            return ApexHeight*(1-phase*phase);
        }

        internal static Vector3 Tip(float t)
        {
            float dt=t-ApproachSeconds, elapsed=dt-Sweep;
            float drift=Smooth(1+elapsed/(Sweep*(1-Settle)));
            float phase=.28f+1.17f*elapsed+.26f*Sin(.81f*elapsed);
            float x=drift*.066f*(.8f*Sin(phase)+.2f*Sin(.53f*elapsed));
            float z=-drift*.14f*(.75f*Cos(phase)+.25f*Cos(.72f*elapsed));
            var route=Route(t);
            return Rest+new Vector3(-Rest.x*route.x+Diameter*x, Diameter*Height(t),
                -Distance*(1-1/NearScale)*route.y-Diameter*z);
        }

        internal static void Sample(float t, Transform pivot, Transform cradle, Transform inner, Transform flywheel)
        {
            float spinTime=t;
            t*=TravelSpeed;
            float s=(t-ApproachSeconds)/Sweep;
            const float h=.18f;
            var accel=(Route(t-1.5f*h)-2*Route(t-.5f*h)+Route(t+.5f*h))/(h*h);
            accel.y*=3;
            accel*=.78f*(1-Smooth(s))/Sqrt(1.5625f+accel.sqrMagnitude);
            float wobble=2.84f*t+.21f*Sin(1.63f*t);
            float wind=Max(0,1-t/(ApproachSeconds+Settle*Sweep));
            float yaw=-.39f-Tau*FrameTurns*Pow(wind,2.35f)+.08f*Sin(1.29f*t)+.035f*Sin(.71f*t);
            var roll=Quaternion.AngleAxis(Lean*(-accel.x+.2f*Sin(wobble)),Vector3.forward);
            var pitch=Quaternion.AngleAxis(-Lean*(accel.y+.2f*Cos(wobble)),Vector3.right);
            var turn=Quaternion.AngleAxis(SlotYaw-yaw*Rad2Deg,Vector3.up);
            pivot.SetLocalPositionAndRotation(Tip(t),roll*pitch*turn);
            t=spinTime;
            float phi=2.12f-Tau*PrecessionHz*(t+.067f*Sin(1.27f*t)+.084f*Sin(Tau*t/13.71f));
            // Keep both trunnions attached while the axis precesses.
            cradle.localRotation=Quaternion.AngleAxis(-Atan2(Sin(Tilt)*Sin(phi),Cos(Tilt))*Rad2Deg,Vector3.right);
            inner.localRotation=Quaternion.AngleAxis(-Asin(Sin(Tilt)*Cos(phi))*Rad2Deg,Vector3.forward);
            // The upright spindle's local Y points towards the viewer in Unity.
            flywheel.localRotation=Quaternion.AngleAxis(-360*SpinHz*(t+.055f*Sin(.89f*t)),Vector3.forward);
        }
    }
}
