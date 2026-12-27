using UnityEngine;

namespace Overwound
{
    public enum Finish { Champagne, Brass, Polished, Gunmetal, Black, Steel, Tape, Wood, Paint, Ivory }

    /// <summary>The material library. Colours are linear-looking sRGB picks taken from photographs of real decks.</summary>
    public sealed class Materials
    {
        readonly StageAssets _a;
        public Materials(StageAssets a) { _a = a; }

        static Color C(float r, float g, float b) => new Color(r, g, b, 1);

        public Material Make(Finish f)
        {
            var m = new Material(_a.machined) { name = f.ToString() };
            m.SetTexture("_Streaks", _a.streaks); m.SetTexture("_WoodAlbedo", _a.woodAlbedo); m.SetTexture("_WoodDetail", _a.woodDetail);
            switch (f)
            {
                case Finish.Champagne: Set(m, C(.93f, .845f, .71f), 1, .22f, "TURNED", .60f, .6f, .45f); break;
                case Finish.Brass: Set(m, C(.90f, .74f, .46f), 1, .20f, "TURNED", .35f, 1.2f, .35f); break;
                case Finish.Polished: Set(m, C(.95f, .78f, .48f), 1, .26f, "NONE", 0, 1, 0); break;
                case Finish.Steel: Set(m, C(.72f, .72f, .72f), 1, .24f, "TURNED", .35f, 4, .35f); break;
                case Finish.Gunmetal: Set(m, C(.315f, .30f, .28f), 1, .36f, "BRUSHED", .30f, .50f, 1.4f); break;
                case Finish.Black: Set(m, C(.12f, .115f, .11f), .55f, .38f, "TURNED", .45f, .8f, .55f); break;
                case Finish.Tape: Set(m, C(.36f, .27f, .22f), .35f, .38f, "TURNED", .50f, 1.3f, .60f); break;
                case Finish.Paint: Set(m, C(.10f, .10f, .10f), 0, .45f, "NONE", 0, 1, 0); m.SetFloat("_Bump", .06f); break;
                case Finish.Ivory: Set(m, C(.86f, .78f, .62f), 0, .32f, "NONE", 0, 1, 0); break;
                case Finish.Wood: Set(m, Color.white, 0, .42f, "NONE", 0, 1, 0); m.EnableKeyword("_WOOD"); break;
            }
            return m;
        }

        static void Set(Material m, Color c, float metallic, float rough, string grain, float spread, float scale, float depth)
        {
            m.SetColor("_BaseColor", c); m.SetFloat("_Metallic", metallic); m.SetFloat("_Roughness", rough); m.SetFloat("_Spread", spread);
            m.SetFloat("_GrainScale", scale); m.SetFloat("_GrainDepth", depth); foreach (string g in new[] { "NONE", "TURNED", "BRUSHED" }) if (g == grain) m.EnableKeyword("_GRAIN_" + g); else m.DisableKeyword("_GRAIN_" + g);
        }

        public Material Ring()
        {
            var m = new Material(_a.ring) { name = "Ring" };
            m.SetTexture("_Streaks", _a.streaks); m.SetTexture("_Numerals", _a.numerals); m.SetColor("_BaseColor", C(.93f, .845f, .71f));
            return m;
        }
    }
}
