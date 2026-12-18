using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Freeman
{
    // Per-camera sky so calibration can clear the eye buffer to transparent
    // without affecting scene lighting or other cameras.
    internal sealed class SunsetSky : IDisposable
    {
        readonly Camera camera;
        readonly CameraClearFlags originalFlags;
        readonly Skybox skybox;
        readonly bool ownsSkybox, wasEnabled;
        readonly Material material, previous;
        float opacity = -1;

        internal SunsetSky(Camera camera)
        {
            this.camera = camera;
            originalFlags = camera.clearFlags;
            skybox = camera.GetComponent<Skybox>();
            ownsSkybox = !skybox;
            if (ownsSkybox) skybox = camera.gameObject.AddComponent<Skybox>();
            wasEnabled = skybox.enabled;
            previous = skybox.material;
            material = new Material(Resources.Load<Shader>("Freeman/SunsetSky"));
            material.SetTexture("_Tex", Resources.Load<Cubemap>("Freeman/NeonSunset"));
            skybox.material = material;
            skybox.enabled = true;
            SetHeading(0);
            SetOpacity(1);
        }

        // The source sun is 92 degrees left of forward. Keep it to the left of
        // the menu, then keep that heading fixed while the player turns or walks.
        internal void SetHeading(float yaw) => material.SetFloat("_Yaw", yaw + 52);

        internal void SetOpacity(float value)
        {
            if (opacity == value) return;
            opacity = value;
            material.SetFloat("_Opacity", value);
            camera.clearFlags = value > 0 ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
        }

        public void Dispose()
        {
            if (camera) camera.clearFlags = originalFlags;
            if (skybox)
            {
                skybox.material = previous;
                skybox.enabled = wasEnabled;
                if (ownsSkybox) Object.Destroy(skybox);
            }
            Object.Destroy(material);
        }
    }
}
