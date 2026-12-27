using System;
using Overwound.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Overwound
{
    static class Ui
    {
        public static T Add<T>(this T e, VisualElement parent, string classes = null) where T : VisualElement
        {
            if (classes != null) foreach (string c in classes.Split(' ')) e.AddToClassList(c);
            parent.Add(e); return e;
        }
        public static VisualElement Box(VisualElement parent, string classes) { var e = new VisualElement { pickingMode = PickingMode.Ignore }; return e.Add(parent, classes); }
        public static Label Text(VisualElement parent, string text, string classes = null) { var l = new Label(text) { pickingMode = PickingMode.Ignore }; return l.Add(parent, classes); }
        public static void Set(this Label l, string t) { if (l.text != t) l.text = t; }
        public static void Show(this VisualElement e, bool on) { var d = on ? DisplayStyle.Flex : DisplayStyle.None; if (e.style.display != d) e.style.display = d; }
        public static void At(this VisualElement e, float x, float y, float w, float h) { e.style.position = Position.Absolute; e.style.left = x; e.style.top = y; e.style.width = w; e.style.height = h; }
        public static VisualElement Icon(VisualElement parent, string name) { VisualElement i = Box(parent, "icon"); i.style.backgroundImage = Resources.Load<Texture2D>("UI/icon_" + name); return i; }
    }

    /// <summary>A machine key with up to two lines. Holding it repeats, which is how levels are bought in bulk.</summary>
    sealed class Key : Button
    {
        public readonly Label Top, Main; Label _gain; readonly Action _act; IVisualElementScheduledItem _repeat; Vector3 _down; bool _held;
        /// <summary>The finger landed elsewhere and slid here, so this touch may scroll but not press.</summary>
        public bool Slid;

        public Key(VisualElement parent, string main, Action act, string top = null, bool repeats = false)
        {
            text = ""; _act = act; this.Add(parent, "key");
            RemoveFromClassList("unity-button"); focusable = true;
            if (top != null) Top = Ui.Text(this, top, "key-top");
            Main = Ui.Text(this, main, "key-main");
            clicked += () => { if (!_held && !Slid) Fire(); };
            if (!repeats) return;
            RegisterCallback<PointerDownEvent>(e => { _down = e.position; _held = false; _repeat?.Pause(); if (Slid) return; _repeat = schedule.Execute(() => { _held = true; _act(); }).StartingIn(380).Every(85); }, TrickleDown.TrickleDown);
            RegisterCallback<PointerMoveEvent>(e => { if ((e.position - _down).sqrMagnitude > 144) _repeat?.Pause(); });
            RegisterCallback<PointerUpEvent>(e => _repeat?.Pause(), TrickleDown.TrickleDown);
            RegisterCallback<PointerCancelEvent>(e => _repeat?.Pause()); RegisterCallback<PointerCaptureOutEvent>(e => _repeat?.Pause());
        }
        void Fire() => _act();
        /// <summary>A third line: what the purchase adds to the income.</summary>
        public void Gain(double perSecond) { _gain ??= Ui.Text(this, "", "key-gain"); _gain.Set($"+{Format.Number(perSecond)}/s"); }
        public void Press() => _act();
        public void Look(bool amber, bool enabled) { EnableInClassList("amber", amber && enabled); EnableInClassList("off", amber && !enabled); }
    }

    /// <summary>Slide across to confirm. Used where a tap would be too easy to make by accident.</summary>
    sealed class SlideKey : VisualElement
    {
        readonly VisualElement _knob; readonly Label _label; int _finger; float _x, _grab; bool _drag, _on; readonly Action _confirm; IVisualElementScheduledItem _back;
        public SlideKey(VisualElement parent, Action confirm)
        {
            _confirm = confirm; this.Add(parent, "slide groove"); _label = Ui.Text(this, "", "fill center tiny"); _knob = Ui.Box(this, "key slide-knob coral"); Ui.Icon(_knob, "arrow").style.unityBackgroundImageTintColor = new Color(.2f, .1f, .03f);
            RegisterCallback<PointerDownEvent>(e => { if (!_on || _drag || e.localPosition.x > _x + 90) return; _drag = true; _grab = e.localPosition.x - _x; this.CapturePointer(e.pointerId); _finger = e.pointerId; _back?.Pause(); e.StopPropagation(); });
            RegisterCallback<PointerMoveEvent>(e => { if (_drag && e.pointerId == _finger) { Move(e.localPosition.x - _grab); e.StopPropagation(); } });
            RegisterCallback<PointerUpEvent>(e => { if (!_drag || e.pointerId != _finger) return; End(); this.ReleasePointer(e.pointerId); });
            RegisterCallback<PointerCaptureOutEvent>(e => { if (_drag) End(); });
        }
        float Max => Mathf.Max(1, resolvedStyle.width - 80);
        void Move(float x) { _x = Mathf.Clamp(x, 0, Max); _knob.style.left = 4 + _x; _label.style.opacity = 1 - _x / Max * 1.4f; }
        void End() { _drag = false; bool go = _x > Max * .9f; if (go) _confirm(); _back = schedule.Execute(() => { Move(_x * .78f); if (_x < .5f) { Move(0); _back.Pause(); } }).Every(16); }
        public void Look(bool on, string text) { _on = on; _label.Set(text); _knob.EnableInClassList("coral", on); _knob.EnableInClassList("off", !on); pickingMode = on ? PickingMode.Position : PickingMode.Ignore; }
    }

    sealed class Switch : VisualElement
    {
        bool _value;
        public bool Value => _value;
        public Switch(VisualElement parent, bool value, Action<bool> changed)
        {
            this.Add(parent, "toggle groove"); focusable = true; Ui.Box(this, "toggle-lamp"); Ui.Box(this, "toggle-knob"); Set(value);
            this.AddManipulator(new Clickable(() => { Set(!_value); changed(_value); }));
        }
        void Set(bool v) { _value = v; EnableInClassList("on", v); }
    }

    sealed class Fader : VisualElement
    {
        readonly VisualElement _knob, _fill; float _v; readonly Action<float> _changed; bool _drag; int _finger;
        public Fader(VisualElement parent, float value, Action<float> changed)
        {
            this.Add(parent, "fader"); _changed = changed; VisualElement slot = Ui.Box(this, "slot fader-slot"); _fill = Ui.Box(slot, "fader-fill"); _knob = Ui.Box(this, "fader-knob"); _v = value;
            RegisterCallback<GeometryChangedEvent>(e => Paint());
            RegisterCallback<PointerDownEvent>(e => { if (_drag) return; _drag = true; _finger = e.pointerId; this.CapturePointer(e.pointerId); To(e.localPosition.x); e.StopPropagation(); });
            RegisterCallback<PointerMoveEvent>(e => { if (_drag && e.pointerId == _finger) { To(e.localPosition.x); e.StopPropagation(); } });
            RegisterCallback<PointerUpEvent>(e => { if (e.pointerId != _finger) return; _drag = false; this.ReleasePointer(e.pointerId); });
            RegisterCallback<PointerCaptureOutEvent>(e => _drag = false); RegisterCallback<PointerCancelEvent>(e => _drag = false);
        }
        void To(float x) { _v = Mathf.Clamp01((x - 17) / Mathf.Max(1, resolvedStyle.width - 34)); Paint(); _changed(_v); }
        void Paint() { float w = resolvedStyle.width - 34; if (float.IsNaN(w)) return; _knob.style.left = w * _v; _fill.style.width = Mathf.Max(0, w * _v + 10); }
    }
}
