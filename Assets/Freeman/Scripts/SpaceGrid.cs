using UnityEngine;

namespace Freeman
{
    // Visual reference only. It has no colliders and never participates in room checks.
    internal sealed class SpaceGrid
    {
        readonly Material material;
        readonly Transform[] sides = new Transform[4];
        readonly Transform floor;
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();

        public SpaceGrid(Transform parent, bool workshop)
        {
            material = new Material(Resources.Load<Shader>("Freeman/SpaceGrid"));
            material.SetFloat("_Workshop", workshop ? 1 : 0);
            floor = Face("Grid floor", Quaternion.Euler(90, 0, 0));
            for (int i = 0; i < sides.Length; i++)
                sides[i] = Face("Grid wall " + i, Quaternion.Euler(0, i * 90, 0));

            Transform Face(string name, Quaternion rotation)
            {
                var face = RhythmStage.MakePrimitive(name, PrimitiveType.Quad, material, parent);
                face.localRotation = rotation;
                face.GetComponent<Renderer>().sortingOrder = -3;
                return face;
            }
        }

        public void SetBackground(bool sunset, float passthrough)
        {
            material.SetFloat("_ShowSky", sunset ? 1 : 0);
            material.SetFloat("_Passthrough", passthrough);
        }

        public void Place(Rect rect)
        {
            const float height = 3.5f;
            var center = new Vector3(rect.center.x, 0, rect.center.y);
            PlaceFace(floor, center, rect.width, rect.height);
            for (int i = 0; i < sides.Length; i++)
            {
                float depth = i % 2 == 0 ? rect.height : rect.width;
                var position = center + Vector3.up * (height / 2) + sides[i].localRotation * Vector3.forward * (depth / 2);
                PlaceFace(sides[i], position, i % 2 == 0 ? rect.width : rect.height, height);
            }
        }

        void PlaceFace(Transform face, Vector3 position, float w, float h)
        {
            face.localPosition = position;
            face.localScale = new Vector3(w, h, 1);
            properties.SetVector("_Dimensions", new Vector4(w, h, face == floor ? 1 : 0, 0));
            face.GetComponent<Renderer>().SetPropertyBlock(properties);
        }

        public void Dispose() => Object.Destroy(material);
    }
}
