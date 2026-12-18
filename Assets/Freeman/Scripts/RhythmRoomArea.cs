using UnityEngine;

namespace Freeman
{
    public readonly struct RhythmRoomArea
    {
        internal const float MinimumSide = 2f;
        internal const float CornerRadius = 1f;
        internal const int HalfArc = 6, SideSamples = 2 * (HalfArc + 1);
        const float MaxCosine = .35f;
        public const float StartRadius = .50f;
        internal const float CenterEntryRadius = .23f;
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

        internal bool ContainsLocal(Vector2 point)
        {
            if (!float.IsFinite(point.x) || !float.IsFinite(point.y)) return false;
            if (IsUnbounded) return true;
            return ContainsRounded(Area, point);
        }

        internal static bool ContainsRounded(Rect area, Vector2 point)
        {
            if (!Contains(area, point)) return false;
            var nearest = new Vector2(Mathf.Clamp(point.x, area.xMin + CornerRadius, area.xMax - CornerRadius),
                Mathf.Clamp(point.y, area.yMin + CornerRadius, area.yMax - CornerRadius));
            return (point - nearest).sqrMagnitude <= CornerRadius * CornerRadius + .000001f;
        }

        // Half a rounded corner at each end, joined by a straight section. Local
        // -Z points into the room. The lobby, shell and play walls share this curve.
        internal static Vector3 WallPoint(float width, float radius, int index)
        {
            int sign = index <= HalfArc ? -1 : 1;
            int step = index <= HalfArc ? HalfArc - index : index - HalfArc - 1;
            float a = step * (Mathf.PI / 4 / HalfArc);
            return new Vector3(sign * (width * .5f - radius + radius * Mathf.Sin(a)), 0, radius * (Mathf.Cos(a) - 1));
        }

        internal Vector3 PerimeterPoint(int side, int sample)
        {
            float width = side % 2 == 0 ? Area.width : Area.height;
            float depth = side % 2 == 0 ? Area.height : Area.width;
            float radius = Mathf.Min(CornerRadius, Mathf.Min(width, depth) / 2);
            var point = WallPoint(width, radius, sample) + Vector3.forward * (depth / 2);
            return ToWorld(Area.center) + Rotation * Quaternion.Euler(0, side * 90, 0) * point;
        }

        internal enum Check { Valid, TooShort, NotSquare }

        // Keep a rotated 2 m edge at the threshold despite float round-off.
        static float SnapMinimum(float metres) => Mathf.Abs(metres - MinimumSide) < .00001f ? MinimumSide : metres;

        internal static float EdgeLength(Vector3 first, Vector3 second) =>
            SnapMinimum(Horizontal(second - first).magnitude);

        // Keep the confirmed wall fixed. Project the new side onto its normal,
        // even on a bad measurement, so the red preview shows what needs correcting.
        internal static Check Extend(Vector3 first, Vector3 second, Vector3 third, out RhythmRoomArea candidate)
        {
            candidate = default;
            var edge = second - first;
            edge.y = 0;
            float length = EdgeLength(first, second);
            if (!float.IsFinite(length) || length < MinimumSide) return Check.TooShort;
            var rotation = Quaternion.LookRotation(edge);
            var local = Quaternion.Inverse(rotation) * (third - first);
            float width = SnapMinimum(Mathf.Abs(local.x));
            if (!float.IsFinite(width) || !float.IsFinite(local.z)) return Check.TooShort;
            local.x = local.x < 0 ? -width : width;
            // The measured points are the centres of the corner cylinders. Validate
            // centre distances, then use the outer tangent planes for all room geometry.
            candidate = new RhythmRoomArea(first, rotation, new Rect(Mathf.Min(0, local.x) - CornerRadius,
                -CornerRadius, width + 2 * CornerRadius, length + 2 * CornerRadius));
            if (width < MinimumSide) return Check.TooShort;
            float error = Mathf.Min(Mathf.Abs(local.z), Mathf.Abs(local.z - length));
            return error > MaxCosine * Mathf.Sqrt(width * width + error * error) ? Check.NotSquare : Check.Valid;
        }

        // For unordered corners, the longest segment is the diagonal.
        // Interactive calibration always starts with a known edge.
        public static bool TryMeasure(Vector3 firstCorner, Vector3 secondCorner, Vector3 thirdCorner, out RhythmRoomArea result)
        {
            float ab = Horizontal(secondCorner - firstCorner).sqrMagnitude;
            float bc = Horizontal(thirdCorner - secondCorner).sqrMagnitude;
            float ac = Horizontal(thirdCorner - firstCorner).sqrMagnitude;
            var check = ab > bc && ab > ac ? Extend(thirdCorner, firstCorner, secondCorner, out result)
                : ac > bc ? Extend(secondCorner, firstCorner, thirdCorner, out result)
                : Extend(firstCorner, secondCorner, thirdCorner, out result);
            if (check == Check.Valid) return true;
            result = default;
            return false;
        }

        // A half-turn changes both coordinate axes without changing the physical boundary.
        internal static Rect HalfTurn(Rect rect) => new Rect(-rect.max, rect.size);
        internal RhythmRoomArea Opposite() => new RhythmRoomArea(Origin,
            Rotation * Quaternion.Euler(0, 180, 0), HalfTurn(Area), IsUnbounded);

        // Rotate the chart axes while preserving the same physical walls and rounded corners.
        internal static Rect RotateLeft(Rect rect) => new Rect(-rect.yMax, rect.xMin, rect.height, rect.width);
        internal RhythmRoomArea TurnLeft() => new RhythmRoomArea(Origin, Rotation * Quaternion.Euler(0, -90, 0),
            new Rect(Area.yMin, -Area.xMax, Area.height, Area.width), IsUnbounded);

        public Vector3 ToWorld(Vector2 point, float height = 0) => Origin + Rotation * new Vector3(point.x, height, point.y);

        public Vector2 ToRoom(Vector3 point) => Horizontal(Quaternion.Inverse(Rotation) * (point - Origin));

        public static Vector2 Horizontal(Vector3 point) => new Vector2(point.x, point.z);

        public bool CanPreview(Vector3 head, Vector2 anchor, float radius = StartRadius)
        {
            var point = ToRoom(head);
            return ContainsLocal(point) && (point - anchor).sqrMagnitude <= radius * radius;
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
        public bool Fits(Rect footprint) => ContainsLocal(footprint.min) && ContainsLocal(footprint.max)
            && ContainsLocal(new Vector2(footprint.xMin, footprint.yMax)) && ContainsLocal(new Vector2(footprint.xMax, footprint.yMin));

        public bool TryFitAnchor(Rect footprint, Vector2 preferred, Vector2 posterOffset, out Vector2 anchor)
        {
            if (!TryGetAnchorBounds(footprint, posterOffset, out var bounds))
            {
                anchor = default;
                return false;
            }
            anchor = ConstrainAnchor(bounds, preferred);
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
            return AnchorFits(anchorBounds, (anchorBounds.Min + anchorBounds.Max) * .5f);
        }

        // The nearest corner of the enclosing footprint determines how far
        // an anchor may approach a fillet. Keep the full extent on straight sides.
        static bool AnchorFits((Vector2 Min, Vector2 Max) bounds, Vector2 point)
        {
            Vector2 clearance = Vector2.Min(point - bounds.Min, bounds.Max - point);
            Vector2 delta = Vector2.Max(Vector2.zero, Vector2.one * CornerRadius - clearance);
            return delta.sqrMagnitude <= CornerRadius * CornerRadius;
        }

        internal static Vector2 ConstrainAnchor((Vector2 Min, Vector2 Max) bounds, Vector2 preferred)
        {
            var point = ClampToBounds(bounds, preferred);
            if (AnchorFits(bounds, point)) return point;
            var inside = (bounds.Min + bounds.Max) * .5f;
            for (int i = 0; i < 16; i++)
            {
                var mid = (inside + point) * .5f;
                if (AnchorFits(bounds, mid)) inside = mid;
                else point = mid;
            }
            return inside;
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
