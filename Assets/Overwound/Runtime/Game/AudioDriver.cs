using Overwound.Core;
using UnityEngine;

namespace Overwound
{
    /// <summary>Lends the audio thread to the synth. Sits next to the AudioListener, so it runs whenever there is an output.</summary>
    public sealed class AudioDriver : MonoBehaviour
    {
        volatile PolyrhythmSynth _synth; double _rate; public volatile bool Silent;
        public void Attach(PolyrhythmSynth s) { _rate = AudioSettings.outputSampleRate; _synth = s; }
        void OnEnable() { AudioSettings.OnAudioConfigurationChanged += Changed; _rate = AudioSettings.outputSampleRate; }
        void OnDisable() => AudioSettings.OnAudioConfigurationChanged -= Changed;
        void Changed(bool device) => _rate = AudioSettings.outputSampleRate;

        void OnAudioFilterRead(float[] data, int channels)
        {
            PolyrhythmSynth s = _synth; if (s == null) return;
            s.Render(data, channels, AudioSettings.dspTime, _rate);
            if (Silent) System.Array.Clear(data, 0, data.Length);
        }
    }
}
