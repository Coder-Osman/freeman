using UnityEngine;

namespace Freeman
{
    public readonly struct RhythmRoomArea
    {
        public const float StartRadius = .50f;
        public const float PosterDistance = .75f;
        public const float PosterHalfWidth = .28f;
        public readonly Vector3 Origin;
        public readonly Quaternion Rotation;
        public readonly Rect Area;
        public Rect Interior => Area;

        RhythmRoomArea(Vector3 origin, Quaternion rotation, Rect area)
        { Origin = origin; Rotation = rotation; Area = area; }

        public static bool TryMeasure(Vector3 firstCorner, Vector3 secondCorner, Vector3 thirdCorner, out RhythmRoomArea result)
        {
            result = default;
            var firstSide = Horizontal(secondCorner - firstCorner);
            var secondSide = Horizontal(thirdCorner - firstCorner);
            if (firstSide.magnitude < 2 || secondSide.magnitude < 2) return false;
            var cosine = Mathf.Abs(Vector2.Dot(firstSide.normalized, secondSide.normalized));
            if (cosine > .35f) return false;

            var rotation = Quaternion.LookRotation(new Vector3(firstSide.x, 0, firstSide.y));
            var localSecondSide = Quaternion.Inverse(rotation) * new Vector3(secondSide.x, 0, secondSide.y);
            var width = localSecondSide.x;
            if (Mathf.Abs(width) < 2) return false;
            result = new RhythmRoomArea(firstCorner, rotation, Rect.MinMaxRect(Mathf.Min(0, width), 0,
                Mathf.Max(0, width), firstSide.magnitude));
            return true;
        }

        public Vector3 ToWorld(Vector2 point, float height = 0) => Origin + Rotation * new Vector3(point.x, height, point.y);

        public Vector2 ToRoom(Vector3 point) => Horizontal(Quaternion.Inverse(Rotation) * (point - Origin));

        public static Vector2 Horizontal(Vector3 point) => new Vector2(point.x, point.z);

        public bool CanStart(Vector3 head, Vector3 forward, Vector2 anchor, Quaternion localFacing)
        {
            var point = ToRoom(head);
            var poster = anchor + Horizontal(localFacing * Vector3.forward) * PosterDistance;
            var toPoster = poster - point;
            var look = Horizontal(Quaternion.Inverse(Rotation) * forward);
            return Contains(Interior, point) && (point - anchor).sqrMagnitude <= StartRadius * StartRadius &&
                Vector2.Dot(look.normalized, toPoster.normalized) >= .819152f;
        }

        public Pose PlayfieldPose(Beatmap map, Vector2 anchor, float stride, float eyeHeight)
        {
            return new Pose(ToWorld(anchor, eyeHeight - .05f) - Rotation * map.TrailPosition(map.StartBeat, stride), Rotation);
        }

        public static Rect Footprint(Beatmap map, float stride, float reach, float countdown)
        {
            var bounds = map.HorizontalFootprint(stride, reach, System.Math.Min(map.StartBeat, map.SecondsToBeat(-countdown)));
            bounds.Expand(.002f);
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
            var bounds = Interior;
            float minX = Mathf.Max(bounds.xMin - footprint.xMin, bounds.xMin - posterOffset.x);
            float maxX = Mathf.Min(bounds.xMax - footprint.xMax, bounds.xMax - posterOffset.x);
            float minY = Mathf.Max(bounds.yMin - footprint.yMin, bounds.yMin - posterOffset.y);
            float maxY = Mathf.Min(bounds.yMax - footprint.yMax, bounds.yMax - posterOffset.y);
            if (minX > maxX || minY > maxY)
            {
                anchor = default;
                return false;
            }

            anchor = new Vector2(Mathf.Clamp(preferred.x, minX, maxX), Mathf.Clamp(preferred.y, minY, maxY));
            return true;
        }
    }
}
