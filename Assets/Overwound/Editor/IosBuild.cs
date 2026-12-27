using System;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Overwound.EditorTools
{
    public static class IosBuild
    {
        [MenuItem("Overwound/Export Xcode Project (Simulator)")]
        public static void Simulator() => Export(iOSSdkVersion.SimulatorSDK, "Builds/ios-simulator");

        [MenuItem("Overwound/Export Xcode Project (Device)")]
        public static void Device() => Export(iOSSdkVersion.DeviceSDK, "Builds/ios-device");

        static void Export(iOSSdkVersion sdk, string path)
        {
            var previous = PlayerSettings.iOS.sdkVersion;
            try
            {
                PlayerSettings.iOS.sdkVersion = sdk;
                if (sdk == iOSSdkVersion.SimulatorSDK)
                    PlayerSettings.iOS.simulatorSdkArchitecture = AppleMobileArchitectureSimulator.ARM64;
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ProjectSetup.ScenePath },
                    locationPathName = path,
                    target = BuildTarget.iOS,
                    options = BuildOptions.Development,
                });
                Debug.Log($"[Overwound] export {report.summary.result} errors={report.summary.totalErrors}");
                if (report.summary.result != BuildResult.Succeeded)
                    throw new Exception("iOS export failed");
            }
            finally { PlayerSettings.iOS.sdkVersion = previous; }
        }
    }
}
