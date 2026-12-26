using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Elapsong
{
    /// <summary>
    /// Camera and key light. One world unit is 100 points, the panel is the plane z = 0 with its origin at the window's top left,
    /// and that plane always lands exactly on the interface grid, whatever the camera does.
    /// </summary>
    public sealed class StageRig : MonoBehaviour
    {
        public const float Unit = 100f, Distance = 24f;
        public Camera Cam { get; private set; }
        public Vector2 Size { get; private set; }  // world units
        /// <summary>Panel point the camera stands in front of: the dial, so the needle and the marks behind it line up.</summary>
        public Vector2 Focus { get; set; }
        Light _key;
        static readonly int Tilt = Shader.PropertyToID("_StudioTilt"), Centre = Shader.PropertyToID("_StudioCentre");

        public static Vector3 At(float xPoints, float yPoints, float z = 0) => new Vector3(xPoints / Unit, -yPoints / Unit, z);

        public void Init(Camera cam)
        {
            Cam = cam;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; cam.allowHDR = true; cam.allowMSAA = true;
            cam.nearClipPlane = 6; cam.farClipPlane = 17;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true; data.renderShadows = true; data.antialiasing = AntialiasingMode.None;
            _key = new GameObject("Key light").AddComponent<Light>();
            _key.transform.SetParent(transform, false);
            _key.type = LightType.Directional; _key.shadows = LightShadows.Soft; _key.shadowStrength = 1; _key.shadowBias = .02f; _key.shadowNormalBias = .1f;

            var volume = gameObject.AddComponent<Volume>(); volume.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>(); volume.sharedProfile = profile;
            var tone = profile.Add<Tonemapping>(true); tone.mode.value = TonemappingMode.Neutral;
            Bloom = profile.Add<Bloom>(true); Bloom.threshold.value = .95f; Bloom.intensity.value = 1.3f; Bloom.scatter.value = .62f; Bloom.highQualityFiltering.value = true;
            var grade = profile.Add<ColorAdjustments>(true); grade.postExposure.value = .42f; grade.contrast.value = 9; grade.saturation.value = 10; grade.colorFilter.value = Color.white; grade.hueShift.value = 0;
            var vig = profile.Add<Vignette>(true); vig.intensity.value = .22f; vig.smoothness.value = .6f;
        }
        public Bloom Bloom { get; private set; }

        /// <param name="tilt">Head movement around the machine, about -1 to 1 on each axis.</param>
        public void Frame(Vector2 sizePoints, Vector2 tilt, float level, float time)
        {
            Size = sizePoints / Unit;
            var mid = new Vector3(Size.x * .5f, -Size.y * .5f, 0);
            Vector3 eye = new Vector3(Focus.x, Focus.y, 0) + new Vector3(tilt.x * .55f, tilt.y * .55f, -Distance);
            Cam.transform.SetPositionAndRotation(eye, Quaternion.identity);
            Cam.nearClipPlane = Distance - Mathf.Clamp(Mathf.Min(Size.x, Size.y) * .62f, 1.5f, 5); Cam.farClipPlane = Distance + 1.5f; // a shallow slab keeps the shadow map sharp
            float n = Cam.nearClipPlane, k = n / Distance;
            Cam.projectionMatrix = Matrix4x4.Frustum((0 - eye.x) * k, (Size.x - eye.x) * k, (-Size.y - eye.y) * k, (0 - eye.y) * k, n, Cam.farClipPlane);
            var from = new Vector3(-3.6f + tilt.x * 2.4f, 5.6f + tilt.y * 2.4f, -7.5f);
            _key.transform.rotation = Quaternion.LookRotation(-from);
            Shader.SetGlobalVector(Tilt, new Vector4(tilt.x, tilt.y, level, time));
            Shader.SetGlobalVector(Centre, new Vector4(mid.x, mid.y, Size.x * .5f, Size.y * .5f));
        }
    }
}
