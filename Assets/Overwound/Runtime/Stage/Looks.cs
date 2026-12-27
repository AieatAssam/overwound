using UnityEngine;
using UnityEngine.UIElements;

namespace Overwound
{
    /// <summary>The faceplates and scope colours that can be earned.</summary>
    public static class Looks
    {
        public static void Swatch(VisualElement e, string id)
        {
            var t = Resources.Load<Texture2D>("UI/swatch_" + id); if (t != null) e.style.backgroundImage = t;
        }

        public static void Panel(Material wood, string id)
        {
            wood.DisableKeyword("_WOOD"); wood.DisableKeyword("_GRAIN_BRUSHED"); wood.EnableKeyword("_GRAIN_NONE"); wood.SetFloat("_Metallic", 0); wood.SetFloat("_Bump", 0); wood.SetFloat("_Roughness", .42f); wood.SetColor("_BaseColor", Color.white);
            switch (id)
            {
                case "aluminium": wood.DisableKeyword("_GRAIN_NONE"); wood.EnableKeyword("_GRAIN_BRUSHED"); wood.SetFloat("_Metallic", 1); wood.SetColor("_BaseColor", new Color(.74f, .75f, .76f)); wood.SetFloat("_Roughness", .34f); wood.SetFloat("_Spread", .34f); wood.SetFloat("_GrainScale", 1.1f); wood.SetFloat("_GrainDepth", .6f); break;
                case "ivory": wood.SetColor("_BaseColor", new Color(.86f, .81f, .70f)); wood.SetFloat("_Roughness", .5f); wood.SetFloat("_Bump", .02f); wood.SetFloat("_BumpScale", 26); break;
                case "midnight": wood.SetColor("_BaseColor", new Color(.115f, .125f, .15f)); wood.SetFloat("_Roughness", .62f); wood.SetFloat("_Bump", .05f); wood.SetFloat("_BumpScale", 26); break;
                default: wood.EnableKeyword("_WOOD"); break;
            }
        }

        public static void Scope(Material m, string id)
        {
            Color low = new Color(.75f, .30f, .07f), high = new Color(3.4f, 1.55f, .42f), align = new Color(.35f, 2.3f, 2.4f); Vector4 style = new Vector4(1, 1, -.16f, 1);
            if (id == "cyan") { low = new Color(.05f, .38f, .42f); high = new Color(.5f, 2.6f, 2.7f); align = new Color(3.4f, 1.55f, .42f); }
            if (id == "contour") { low = new Color(.40f, .42f, .38f); high = new Color(2.2f, 2.2f, 1.9f); style = new Vector4(1.2f, 1.1f, -.16f, 0); }
            m.SetColor("_Low", low); m.SetColor("_High", high); m.SetColor("_AlignColor", align); m.SetVector("_Style", style);
        }
    }
}
