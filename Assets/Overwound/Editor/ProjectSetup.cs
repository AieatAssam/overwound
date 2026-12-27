using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Overwound.EditorTools
{
    /// <summary>Reproducible project configuration. Run from the menu or with -executeMethod.</summary>
    public static class ProjectSetup
    {
        public const string ScenePath = "Assets/Overwound/Scenes/Main.unity";
        const string PipelinePath = "Assets/Overwound/Settings/OverwoundURP.asset";
        const string RendererPath = "Assets/Overwound/Settings/OverwoundRenderer.asset";

        [MenuItem("Overwound/Configure Project")]
        public static void Configure()
        {
            ConfigurePipeline();
            ConfigurePlayer();
            ConfigureTextures();
            ConfigureStageAssets();
            ConfigureInterface();
            BuildScene();
            AssetDatabase.SaveAssets();
            Debug.Log("[Overwound] project configured");
        }

        static void ConfigurePipeline()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, RendererPath);
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }
            var rendererAsset = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            rendererAsset.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>("Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
            EditorUtility.SetDirty(rendererAsset);
            pipeline.msaaSampleCount = 4;
            pipeline.supportsHDR = true;
            pipeline.colorGradingMode = ColorGradingMode.HighDynamicRange;
            pipeline.colorGradingLutSize = 32;
            pipeline.shadowDistance = StageRig.Distance + 1.5f;
            pipeline.shadowCascadeCount = 1;
            pipeline.mainLightShadowmapResolution = 2048;
            var so = new SerializedObject(pipeline);
            so.FindProperty("m_MainLightShadowsSupported").boolValue = false;
            so.FindProperty("m_SoftShadowsSupported").boolValue = false;
            so.FindProperty("m_SoftShadowQuality").intValue = (int)SoftShadowQuality.High;
            so.FindProperty("m_AdditionalLightsRenderingMode").intValue = (int)LightRenderingMode.Disabled;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);
            GraphicsSettings.defaultRenderPipeline = pipeline;
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipeline;
                QualitySettings.vSyncCount = 0;
            }
        }

        static void ConfigurePlayer()
        {
            PlayerSettings.companyName = "Aieat";
            PlayerSettings.productName = "Overwound";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SplashScreen.show = false; PlayerSettings.SplashScreen.showUnityLogo = false; PlayerSettings.SplashScreen.backgroundColor = new Color(.09f, .075f, .06f);
            PlayerSettings.iOS.SetiPhoneLaunchScreenType(iOSLaunchScreenType.ImageAndBackgroundConstant); PlayerSettings.iOS.SetiPadLaunchScreenType(iOSLaunchScreenType.ImageAndBackgroundConstant);
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Overwound/Icon/icon.png");
            if (icon) PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, "com.aieat.overwound");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
            PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneAndiPad;
            PlayerSettings.iOS.requiresFullScreen = false;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = true;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.iOS.hideHomeButton = false;
            PlayerSettings.muteOtherAudioSources = false;
            var ps = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]); ps.FindProperty("appleEnableProMotion").boolValue = true; ps.ApplyModifiedPropertiesWithoutUndo();
        }

        static void ConfigureTextures()
        {
            void Set(string name, bool srgb, bool repeat, int size, TextureImporterCompression c = TextureImporterCompression.CompressedHQ)
            {
                var t = (TextureImporter)AssetImporter.GetAtPath("Assets/Overwound/Textures/" + name + ".png");
                t.textureType = TextureImporterType.Default; t.sRGBTexture = srgb; t.mipmapEnabled = true; t.anisoLevel = 8; t.npotScale = TextureImporterNPOTScale.None;
                t.wrapMode = !repeat ? TextureWrapMode.Clamp : name.StartsWith("walnut") ? TextureWrapMode.Mirror : TextureWrapMode.Repeat; t.filterMode = FilterMode.Trilinear; t.maxTextureSize = size; t.textureCompression = c;
                t.SaveAndReimport();
            }
            Set("walnut_albedo", true, true, 2048); Set("walnut_detail", false, true, 2048); Set("streaks", false, true, 1024, TextureImporterCompression.Uncompressed);
            Set("meter_face", true, false, 1024); Set("numerals", false, false, 2048); Set("drum_digits", false, false, 2048); Set("drum_suffix", false, false, 4096);
        }

        static void ConfigureInterface()
        {
            const string dir = "Assets/Overwound/Resources/UI/";
            foreach (string g in AssetDatabase.FindAssets("t:Texture2D", new[] { dir.TrimEnd('/') }))
            {
                if (!(AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(g)) is TextureImporter t)) continue;
                t.textureType = TextureImporterType.GUI; t.mipmapEnabled = false; t.npotScale = TextureImporterNPOTScale.None; t.alphaIsTransparency = true; t.textureCompression = TextureImporterCompression.Uncompressed; t.wrapMode = TextureWrapMode.Clamp; t.SaveAndReimport();
            }
            if (!File.Exists(dir + "Theme.tss")) { File.WriteAllText(dir + "Theme.tss", "@import url(\"unity-theme://default\");\n"); AssetDatabase.ImportAsset(dir + "Theme.tss"); }
            var p = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(dir + "Panel.asset");
            if (p == null) { p = ScriptableObject.CreateInstance<UnityEngine.UIElements.PanelSettings>(); AssetDatabase.CreateAsset(p, dir + "Panel.asset"); }
            p.themeStyleSheet = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.ThemeStyleSheet>(dir + "Theme.tss"); p.scaleMode = UnityEngine.UIElements.PanelScaleMode.ConstantPixelSize; EditorUtility.SetDirty(p);
        }

        const string StageAssetsPath = "Assets/Overwound/Resources/StageAssets.asset";
        static void ConfigureStageAssets()
        {
            var a = AssetDatabase.LoadAssetAtPath<StageAssets>(StageAssetsPath);
            if (a == null) { a = ScriptableObject.CreateInstance<StageAssets>(); AssetDatabase.CreateAsset(a, StageAssetsPath); }
            Shader S(string n) => AssetDatabase.LoadAssetAtPath<Shader>("Assets/Overwound/Shaders/" + n + ".shader");
            Texture2D T(string n) => AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Overwound/Textures/" + n + ".png");
            a.machined = S("Machined"); a.ring = S("Ring"); a.waterfall = S("Waterfall"); a.glow = S("Glow"); a.drum = S("Drum"); a.meter = S("Meter"); a.meterFace = T("meter_face");
            a.streaks = T("streaks"); a.numerals = T("numerals"); a.woodAlbedo = T("walnut_albedo"); a.woodDetail = T("walnut_detail");
            a.drumDigits = T("drum_digits"); a.drumSuffix = T("drum_suffix");
            EditorUtility.SetDirty(a);
        }

        static void BuildScene()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(0x0F, 0x11, 0x15, 0xFF);
            cam.gameObject.AddComponent<AudioListener>();
            new GameObject("App").AddComponent<AppRoot>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }
    }
}
