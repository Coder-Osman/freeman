using UnityEngine;

namespace Freeman
{
    public readonly struct RhythmRoomArea
    {
        public const float StartRadius = .50f;
        internal const float CenterEntryRadius = .23f, CenterExitRadius = .30f;
        internal const int GroundCells = 7;
        public const float PosterDistance = .75f;
        public const float PosterHalfWidth = .28f;
        public readonly Vector3 Origin;
        public readonly Quaternion Rotation;
        public readonly Rect Area;
        public readonly bool IsUnbounded;
        public Rect Interior => Area;

        RhythmRoomArea(Vector3 origin, Quaternion rotation, Rect area, bool unbounded = false)
        { Origin = origin; Rotation = rotation; Area = area; IsUnbounded = unbounded; }

        // Anchor once on entry. Avoid infinite Rect coordinates in transforms and rendering.
        internal static RhythmRoomArea FreeWorkshop(Vector3 head, float yaw, float floor) =>
            new RhythmRoomArea(new Vector3(head.x, floor, head.z), Quaternion.Euler(0, yaw, 0), default, true);

        internal bool ContainsLocal(Vector2 point) => IsUnbounded
            ? float.IsFinite(point.x) && float.IsFinite(point.y)
            : Contains(Area, point);

        public static bool TryMeasure(Vector3 firstCorner, Vector3 secondCorner, Vector3 thirdCorner, out RhythmRoomArea result)
        {
            result = default;
            var corners = new[] { firstCorner, secondCorner, thirdCorner };
            float bestCosine = .35f;
            bool found = false;
            for (int index = 0; index < corners.Length; index++)
            {
                var corner = corners[index];
                var firstSide = Horizontal(corners[index == 0 ? 1 : 0] - corner);
                var secondSide = Horizontal(corners[index == 2 ? 1 : 2] - corner);
                float length = firstSide.magnitude;
                if (length < 2 || secondSide.magnitude < 2) continue;
                float cosine = Mathf.Abs(Vector2.Dot(firstSide.normalized, secondSide.normalized));
                if (cosine > bestCosine || (found && cosine == bestCosine)) continue;

                var rotation = Quaternion.LookRotation(new Vector3(firstSide.x, 0, firstSide.y));
                var localSecondSide = Quaternion.Inverse(rotation) * new Vector3(secondSide.x, 0, secondSide.y);
                float width = localSecondSide.x;
                if (Mathf.Abs(width) < 2) continue;
                result = new RhythmRoomArea(corner, rotation, Rect.MinMaxRect(Mathf.Min(0, width), 0,
                    Mathf.Max(0, width), length));
                bestCosine = cosine;
                found = true;
            }
            return found;
        }

        public Vector3 ToWorld(Vector2 point, float height = 0) => Origin + Rotation * new Vector3(point.x, height, point.y);

        public Vector2 ToRoom(Vector3 point) => Horizontal(Quaternion.Inverse(Rotation) * (point - Origin));

        public static Vector2 Horizontal(Vector3 point) => new Vector2(point.x, point.z);

        public bool CanPreview(Vector3 head, Vector2 anchor)
        {
            var point = ToRoom(head);
            return Contains(Interior, point) && (point - anchor).sqrMagnitude <= StartRadius * StartRadius;
        }

        public bool CanStart(Vector3 head, Vector3 forward, Vector2 anchor, RectTransform poster)
        {
            if (!CanPreview(head, anchor)) return false;
            var eye = poster.InverseTransformPoint(head);
            var look = poster.InverseTransformVector(forward);
            if (eye.z >= 0 || look.z <= 0) return false;
            return poster.rect.Contains(eye + look * (-eye.z / look.z));
        }

        public Pose PlayfieldPose(Beatmap map, Vector2 anchor, float stride, float eyeHeight)
        {
            return new Pose(NoteOrigin(anchor, eyeHeight) - Rotation * map.TrailPosition(map.StartBeat, stride), Rotation);
        }

        internal Vector3 NoteOrigin(Vector2 anchor, float eyeHeight) => ToWorld(anchor, eyeHeight - .05f);

        public static Rect Footprint(Beatmap map, float stride, float reach, float countdown)
        {
            var bounds = map.HorizontalFootprint(stride, reach, System.Math.Min(map.StartBeat, map.SecondsToBeat(-countdown)));
            bounds.Expand(.002f);
            bounds.Encapsulate(Vector3.zero);
            bounds.Encapsulate(new Vector3(GroundCells * stride, 0, GroundCells * stride));
            var start = Horizontal(map.TrailPosition(map.StartBeat, stride));
            return Rect.MinMaxRect(bounds.min.x - start.x, bounds.min.z - start.y, bounds.max.x - start.x, bounds.max.z - start.y);
        }

        public static Rect Translate(Rect rect, Vector2 offset) => new Rect(rect.position + offset, rect.size);
        public static Rect Union(Rect first, Rect second) => Rect.MinMaxRect(Mathf.Min(first.xMin, second.xMin),
            Mathf.Min(first.yMin, second.yMin), Mathf.Max(first.xMax, second.xMax), Mathf.Max(first.yMax, second.yMax));
        public static bool Contains(Rect rect, Vector2 point) => point.x >= rect.xMin && point.x <= rect.xMax &&
            point.y >= rect.yMin && point.y <= rect.yMax;
        public bool Fits(Rect footprint) => Contains(Interior, footprint.min) && Contains(Interior, footprint.max);

        public bool TryFitAnchor(Rect footprint, Vector2 preferred, Vector2 posterOffset, out Vector2 anchor)
        {
            if (!TryGetAnchorBounds(footprint, posterOffset, out var bounds))
            {
                anchor = default;
                return false;
            }
            anchor = ClampToBounds(bounds, preferred);
            return true;
        }

        internal bool TryGetAnchorBounds(Rect footprint, Vector2 posterOffset, out (Vector2 Min, Vector2 Max) anchorBounds)
        {
            var bounds = Interior;
            float minX = Mathf.Max(bounds.xMin - footprint.xMin, bounds.xMin - posterOffset.x);
            float maxX = Mathf.Min(bounds.xMax - footprint.xMax, bounds.xMax - posterOffset.x);
            float minY = Mathf.Max(bounds.yMin - footprint.yMin, bounds.yMin - posterOffset.y);
            float maxY = Mathf.Min(bounds.yMax - footprint.yMax, bounds.yMax - posterOffset.y);
            if (minX > maxX || minY > maxY)
            {
                anchorBounds = default;
                return false;
            }

            anchorBounds = (new Vector2(minX, minY), new Vector2(maxX, maxY));
            return true;
        }

        internal static Vector2 ClampToBounds((Vector2 Min, Vector2 Max) bounds, Vector2 point) =>
            new Vector2(Mathf.Clamp(point.x, bounds.Min.x, bounds.Max.x), Mathf.Clamp(point.y, bounds.Min.y, bounds.Max.y));

        internal static void SeparateAnchors((Vector2 Min, Vector2 Max) firstBounds, (Vector2 Min, Vector2 Max) secondBounds,
            float spacing, ref Vector2 first, ref Vector2 second)
        {
            float spacingSquared = spacing * spacing;
            if ((first - second).sqrMagnitude >= spacingSquared) return;

            bool firstIsLeft = secondBounds.Max.x - firstBounds.Min.x >= firstBounds.Max.x - secondBounds.Min.x;
            bool firstIsLower = secondBounds.Max.y - firstBounds.Min.y >= firstBounds.Max.y - secondBounds.Min.y;
            var farFirst = new Vector2(firstIsLeft ? firstBounds.Min.x : firstBounds.Max.x,
                firstIsLower ? firstBounds.Min.y : firstBounds.Max.y);
            var farSecond = new Vector2(firstIsLeft ? secondBounds.Max.x : secondBounds.Min.x,
                firstIsLower ? secondBounds.Max.y : secondBounds.Min.y);

            float lower = 0, upper = 1;
            if ((farFirst - farSecond).sqrMagnitude >= spacingSquared)
            {
                for (int step = 0; step < 16; step++)
                {
                    float fraction = (lower + upper) * .5f;
                    var difference = Vector2.Lerp(first, farFirst, fraction) - Vector2.Lerp(second, farSecond, fraction);
                    if (difference.sqrMagnitude < spacingSquared) lower = fraction;
                    else upper = fraction;
                }
            }

            first = ClampToBounds(firstBounds, Vector2.Lerp(first, farFirst, upper));
            second = ClampToBounds(secondBounds, Vector2.Lerp(second, farSecond, upper));
        }
    }
}
