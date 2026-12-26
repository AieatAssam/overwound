using Elapsong.Core;
using UnityEngine;

namespace Elapsong
{
    public sealed class AppRoot : MonoBehaviour
    {
        void Start() => Debug.Log($"[Elapsong] boot {Screen.width}x{Screen.height} safe={Screen.safeArea} rate={AudioSettings.outputSampleRate}");
    }
}
