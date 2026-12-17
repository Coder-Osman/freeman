using UnityEngine;

namespace Freeman
{
    // Colour denotes the required action, independently of the authored hand assignment.
    public static class RhythmNoteVisuals
    {
        public const float TargetRadius = .065f;
        public const float ApproachStartScale = 5.1f;
        public const float ApproachEndScale = 1.1f;
        public const double ExitFraction = .2;
        // render.ts: radius .1 at depth 1 projects to 32px with fl=320.
        // Keep source animation ratios, with the requested 1.5x visual stroke boost.
        // Unity strokes remain world-space: distant notes retain natural perspective.
        public const float SourceTargetWidth = 8f;
        public const float SourceApproachWidth = 4f;
        public const float SourceHoldRibbonWidth = 16f;
        public const float StrokeMultiplier = 1.5f;
        public const float TargetWidth = TargetRadius * (SourceTargetWidth / 32f) * StrokeMultiplier;
        public const float ApproachWidth = TargetWidth * (SourceApproachWidth / SourceTargetWidth);
        public const float HoldRibbonWidth = TargetWidth * (SourceHoldRibbonWidth / SourceTargetWidth);

        public static float RadiusScale(float radius) => Mathf.Max(0, radius) / TargetRadius;
        public static float TargetWidthAt(float radius) => TargetWidth * RadiusScale(radius);
        public static float ApproachWidthAt(float radius) => ApproachWidth * RadiusScale(radius);
        public static float HoldRibbonWidthAt(float radius) => HoldRibbonWidth * RadiusScale(radius);
        internal sealed class Head
        {
            public readonly Transform Glyph;
            public readonly bool Gold;
            readonly Renderer target, approach;
            readonly bool crystal;
            readonly Renderer dot;
            readonly bool flick;
            readonly Color color;
            float radius;
            public float DisplayRadius => crystal ? IceNoteSkin.DisplayRadius(radius, flick) : radius;

            public Head(Transform parent, Material material, bool flick, float radius, IceNoteSkin skin, bool gold = false)
            {
                this.flick = flick;
                this.radius = radius;
                color = material.GetColor("_BaseColor");
                Glyph = new GameObject(flick ? "Flick silhouette" : "Tap circle").transform;
                Glyph.SetParent(parent, false);
                crystal = skin != null;
                Gold = crystal && gold;
                if (crystal)
                {
                    target = skin.Part("Hit target", Glyph, flick, false);
                    approach = skin.Part("Shrinking approach", Glyph, flick, true);
                    target.transform.localScale = Vector3.one * DisplayRadius;
                    return;
                }
                target = Shape("Hit target", Glyph, material, flick, TargetWidthAt(radius), radius);
                approach = Shape("Shrinking approach", Glyph, material, flick, ApproachWidthAt(radius), radius);
                if (flick) return;
                var centre = RhythmStage.MakePrimitive("Tap centre", PrimitiveType.Sphere, material, Glyph);
                centre.localScale = Vector3.one * (.012f * RadiusScale(radius));
                dot = centre.GetComponent<Renderer>();
            }

            public void Resize(float value)
            {
                if (radius == value) return;
                radius = value;
                if (crystal)
                {
                    target.transform.localScale = Vector3.one * DisplayRadius;
                    return;
                }
                SetOutline((LineRenderer)target, flick, radius);
                SetOutline((LineRenderer)approach, flick, radius);
                ((LineRenderer)approach).widthMultiplier = ApproachWidthAt(radius);
                if (dot != null) dot.transform.localScale = Vector3.one * (.012f * RadiusScale(radius));
            }

            public void Draw(Frame frame, MaterialPropertyBlock properties)
            {
                Glyph.gameObject.SetActive(frame.Visible);
                if (crystal)
                {
                    IceNoteSkin.Draw(target, approach, flick, Gold, radius, frame, properties);
                    return;
                }
                var tint = frame.White ? Color.white : color;
                SetOpacity(target, tint, frame.Alpha, properties);
                SetOpacity(approach, color, frame.Alpha, properties);
                if (dot != null) SetOpacity(dot, tint, frame.Alpha, properties);
                approach.enabled = frame.ApproachVisible;
                approach.transform.localScale = Vector3.one * frame.ApproachScale;
                ((LineRenderer)target).widthMultiplier = TargetWidthAt(radius) * frame.WidthScale;
            }
        }

        // Recording and regression probes report the authored animation values,
        // independent of the geometry used to draw a particular skin.
        public static float SourceScale(Renderer approach, MaterialPropertyBlock block)
        {
            if (approach is LineRenderer) return approach.transform.localScale.x;
            approach.GetPropertyBlock(block);
            return block.GetVector("_Ice").x;
        }

        public static float SourceWidth(Renderer renderer, MaterialPropertyBlock block, bool approach = false)
        {
            if (renderer is LineRenderer line) return line.widthMultiplier;
            renderer.GetPropertyBlock(block);
            var state = block.GetVector("_Ice");
            return approach ? ApproachWidthAt(state.w) : TargetWidthAt(state.w) * state.z;
        }

        internal static void SetOpacity(Renderer renderer, Color color, float alpha, MaterialPropertyBlock properties)
        {
            properties.Clear();
            color.a *= alpha;
            properties.SetColor(Props.BaseColor, color);
            renderer.SetPropertyBlock(properties);
        }

        static class Props { internal static readonly int BaseColor = Shader.PropertyToID("_BaseColor"); }

        // Only judgement events start an exit. Song time also freezes it while paused.
        public struct Animation
        {
            public double? EntryWindow { get; private set; }
            public bool HasHeadResult { get; private set; }
            public bool Successful { get; private set; }
            public double HeadSeconds { get; private set; }

            public void BeginApproach(double until)
            {
                EntryWindow ??= until;
            }

            public void OnJudged(Judgement judgement, double songSeconds)
            {
                if (judgement == Judgement.HoldComplete || judgement == Judgement.HoldBreak)
                    return;
                if (!HasHeadResult)
                {
                    HasHeadResult = true;
                    Successful = judgement == Judgement.Perfect || judgement == Judgement.Good || judgement == Judgement.HoldStart;
                    HeadSeconds = songSeconds;
                }
            }
        }

        public readonly struct Frame
        {
            public readonly bool Visible, ApproachVisible, White;
            public readonly float Alpha, ApproachScale, WidthScale, OffsetInReach;
            public Frame(bool visible, bool approachVisible, bool white, float alpha,
                float approachScale, float widthScale, float offsetInReach)
            {
                Visible = visible; ApproachVisible = approachVisible; White = white;
                Alpha = alpha; ApproachScale = approachScale; WidthScale = widthScale; OffsetInReach = offsetInReach;
            }
        }

        public static Frame Evaluate(double until, double approachSeconds, double songSeconds, Animation animation, bool flick,
            double? entrySeconds = null)
        {
            if (!animation.HasHeadResult)
            {
                double lead = entrySeconds ?? approachSeconds;
                return new Frame(until <= lead, true, false, Opacity(until,animation.EntryWindow ?? lead),
                    ApproachScale(until,lead), 1, 0);
            }
            double u = System.Math.Max(0,(songSeconds-animation.HeadSeconds)/approachSeconds);
            float progress = Mathf.Clamp01((float)(u/ExitFraction));
            if (!animation.Successful)
                return new Frame(u <= ExitFraction, false, false, 1-progress, ApproachEndScale, 1, 0);
            // render.ts: d=-u, lineWidth=4+16*w. Source width 8 is our base width.
            double cutoff = System.Math.Exp(flick ? -1.6 : -2.4);
            double w = (System.Math.Exp(-8*System.Math.Min(u,ExitFraction))-cutoff)/(1-cutoff);
            double tail = (System.Math.Exp(-1.6)-cutoff)/(1-cutoff);
            float alpha = flick ? (float)w : (float)((w-tail)/(1-tail));
            return new Frame(u <= ExitFraction, false, true, Mathf.Clamp01(alpha), ApproachEndScale,
                (float)((4+16*w)/SourceTargetWidth), (float)(2*System.Math.Min(u,ExitFraction)));
        }

        public static Vector3 ExitOffset(Beatmap map, Beatmap.Note note, Frame frame, float reach) =>
            (note.Swing.HasValue ? map.WorldSwingDirection(note) : Rotation(map,note,note.Beat,reach)*Vector3.forward)
                * (frame.OffsetInReach*reach);

        // render_beatmap fades the cursor BEFORE the authored hold endpoint. A
        // completion event must never restart that fade or leave an end-point ghost.
        public static float HoldOpacity(double secondsUntilEnd, double approachSeconds) =>
            Mathf.Clamp01((float)(secondsUntilEnd/(ExitFraction*approachSeconds)));

        // Song-clock based, so pause/restart behave exactly like the approach contour.
        public static float Opacity(double secondsUntilHit, double approachSeconds)
        {
            if (approachSeconds <= 0) return secondsUntilHit <= 0 ? 1 : 0;
            return Mathf.SmoothStep(0,1,(float)(1-secondsUntilHit/approachSeconds));
        }

        public static Material TransparentMaterial(Material source, float brightness = 1)
        {
            var material = new Material(source) { name = source.name + " transparent (runtime)" };
            var color = source.GetColor("_BaseColor");
            material.SetColor("_BaseColor", new Color(color.r * brightness, color.g * brightness, color.b * brightness, color.a));
            material.SetFloat("_Surface", 1);
            material.SetFloat("_Blend", 0);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return material;
        }

        public static Material MaterialFor(Beatmap.Note note, Material tap, Material flick) =>
            note.Swing.HasValue ? flick : tap;

        public static float ApproachScale(double secondsUntilHit, double approachSeconds) =>
            ApproachEndScale + 4 * Mathf.Clamp01((float)(secondsUntilHit / approachSeconds));

        public static Vector3[] Outline(bool flick)
        {
            if (flick)
            {
                // The source render.ts SWING six-point silhouette, with its tip aligned
                // to local +Y. The complete glyph rotates with WorldSwingDirection.
                return new[] { new Vector3(0,-.08f,0), new Vector3(.1f,-.14f,0),
                    new Vector3(.1f,.06f,0), new Vector3(0,.12f,0),
                    new Vector3(-.1f,.06f,0), new Vector3(-.1f,-.14f,0) };
            }
            var points = new Vector3[64];
            for (int i = 0; i < points.Length; i++)
            {
                float angle = i * Mathf.PI * 2 / points.Length;
                points[i] = new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0) * .1f;
            }
            return points;
        }

        public static Quaternion Rotation(Beatmap map, Beatmap.Note note, double sampleBeat, float reach)
        {
            if (note.Position.HasValue)
            {
                if (!note.StrikeDirection.HasValue) return note.Orientation;
                var direction = Quaternion.Inverse(note.Orientation) * note.StrikeDirection.Value;
                return note.Orientation * Quaternion.AngleAxis(-Mathf.Atan2(direction.x, direction.y) * Mathf.Rad2Deg, Vector3.forward);
            }
            // The authored head is a fixed plane, independent of the moving hold cursor.
            float heading = (float)map.TrailAt(note.Beat).Heading + note.Yaw;
            return Quaternion.Euler(note.Pitch,heading,0) *
                Quaternion.AngleAxis(-(note.Swing ?? 0),Vector3.forward);
        }

        public static bool ShowHoldCursor(Beatmap.Note note, NoteState state) =>
            note.Hold.Length > 1 && (state == NoteState.Holding || state == NoteState.Hit);

        public static double VisualSampleBeat(Beatmap.Note note, NoteState state, double beat) =>
            ShowHoldCursor(note,state) ? System.Math.Max(note.Beat,System.Math.Min(note.EndBeat,beat)) : note.Beat;

        public static LineRenderer Shape(string name, Transform parent, Material material, bool flick, float width,
            float radius = TargetRadius)
        {
            var obj = new GameObject(name); obj.transform.SetParent(parent,false);
            var line = obj.AddComponent<LineRenderer>(); line.sharedMaterial = material;
            line.useWorldSpace = false; line.loop = true;
            line.widthMultiplier = width; line.numCornerVertices = 5; line.numCapVertices = 3;
            SetOutline(line, flick, radius);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return line;
        }

        internal static void SetOutline(LineRenderer line, bool flick, float radius)
        {
            var points = Outline(flick);
            // Scale both glyph types to the same readable target footprint.
            float scale = Mathf.Max(0, radius) / .1f;
            for(int i=0;i<points.Length;i++) points[i] *= scale;
            line.positionCount = points.Length; line.SetPositions(points);
        }
    }
}
