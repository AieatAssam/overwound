#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#else
using System.Diagnostics;
#endif

namespace Overwound
{
    /// <summary>Mix plays alongside other apps' audio; Solo silences it.</summary>
    public enum AudioSessionMode { Mix = 0, Solo = 1 }

    /// <summary>Order matches OverwoundNative.mm.</summary>
    public enum HapticKind { Tick, Thump, Swell, Grand, Detent, Press }

    /// <summary>Call from the main thread.</summary>
    public static class NativeBridge
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern double Overwound_MonotonicSeconds();
        [DllImport("__Internal")] static extern double Overwound_OutputLatencySeconds();
        [DllImport("__Internal")] static extern float Overwound_ScreenScale();
        [DllImport("__Internal")] static extern void Overwound_SetAudioMode(int mode);
        [DllImport("__Internal")] static extern int Overwound_ReduceMotion();
        [DllImport("__Internal")] static extern int Overwound_DimFlashingLights();
        [DllImport("__Internal")] static extern int Overwound_LowPowerMode();
        [DllImport("__Internal")] static extern int Overwound_SupportsHaptics();
        [DllImport("__Internal")] static extern void Overwound_PrepareHaptics();
        [DllImport("__Internal")] static extern void Overwound_PlayHaptic(int kind, float intensity);

        /// <summary>Monotonic seconds, still counting while the device sleeps.</summary>
        public static double MonotonicSeconds => Overwound_MonotonicSeconds();
        public static double OutputLatencySeconds => Overwound_OutputLatencySeconds();
        /// <summary>Pixels per point, including Display Zoom.</summary>
        public static float ScreenScale => Overwound_ScreenScale();
        public static bool ReduceMotion => Overwound_ReduceMotion() != 0;
        public static bool DimFlashingLights => Overwound_DimFlashingLights() != 0;
        public static bool LowPowerMode => Overwound_LowPowerMode() != 0;
        public static bool SupportsHaptics => Overwound_SupportsHaptics() != 0;
        public static void SetAudioSessionMode(AudioSessionMode mode) => Overwound_SetAudioMode((int)mode);
        public static void PrepareHaptics() => Overwound_PrepareHaptics();
        public static void PlayHaptic(HapticKind kind, float intensity) => Overwound_PlayHaptic((int)kind, intensity);
#else
        /// <summary>Monotonic seconds. This fallback may not count device sleep.</summary>
        public static double MonotonicSeconds => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        public static double OutputLatencySeconds => 0;
        public static float ScreenScale => UnityEngine.Screen.dpi >= 180 ? 2 : 1;
        public static bool ReduceMotion => false;
        public static bool DimFlashingLights => false;
        public static bool LowPowerMode => false;
        public static bool SupportsHaptics => false;
        public static void SetAudioSessionMode(AudioSessionMode mode) { }
        public static void PrepareHaptics() { }
        public static void PlayHaptic(HapticKind kind, float intensity) { }
#endif
    }
}
