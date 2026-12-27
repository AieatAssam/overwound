using UnityEngine;

namespace Overwound
{
    /// <summary>Everything the 3D machine needs that must be included in a build. Filled in by ProjectSetup.</summary>
    public sealed class StageAssets : ScriptableObject
    {
        public Shader machined, ring, waterfall, glow, drum, meter;
        public Texture2D streaks, numerals, woodAlbedo, woodDetail, drumDigits, drumSuffix, meterFace;
        public static StageAssets Load() => Resources.Load<StageAssets>("StageAssets");
    }
}
