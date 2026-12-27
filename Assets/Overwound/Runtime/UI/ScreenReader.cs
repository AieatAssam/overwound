using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Accessibility;
using UnityEngine.UIElements;

namespace Overwound
{
    /// <summary>Describes the visible controls to VoiceOver. Does nothing while no screen reader is on.</summary>
    sealed class ScreenReader
    {
        readonly VisualElement _root; readonly Func<string> _status; readonly Action _tap; float _wait;
        readonly List<VisualElement> _shown = new List<VisualElement>(), _now = new List<VisualElement>(); readonly List<AccessibilityNode> _nodes = new List<AccessibilityNode>(); AccessibilityHierarchy _tree; AccessibilityNode _summary;

        public ScreenReader(VisualElement root, Func<string> status, Action tap) { _root = root; _status = status; _tap = tap; }

        public void Tick(float dt, float scale, VisualElement modal, VisualElement tapKey)
        {
            if (!AssistiveSupport.isScreenReaderEnabled) { if (_tree != null) { AssistiveSupport.activeHierarchy = null; _tree = null; _shown.Clear(); } return; }
            _wait -= dt; if (_wait > 0) return; _wait = .5f;
            _now.Clear(); Collect(modal ?? _root);
            bool same = _tree != null && _now.Count == _shown.Count; for (int i = 0; same && i < _now.Count; i++) same = _now[i] == _shown[i];
            if (!same)
            {
                _tree = new AccessibilityHierarchy(); _nodes.Clear(); _shown.Clear(); _shown.AddRange(_now);
                _summary = _tree.AddNode("Overwound"); _summary.role = AccessibilityRole.StaticText;
                foreach (VisualElement e in _now)
                {
                    AccessibilityNode n = _tree.AddNode(Say(e)); n.role = AccessibilityRole.Button; _nodes.Add(n); VisualElement target = e;
                    n.invoked += () => { if (target == tapKey) _tap(); else if (target is Key k) k.Press(); else using (var ev = NavigationSubmitEvent.GetPooled()) { ev.target = target; target.SendEvent(ev); } return true; };
                }
                AssistiveSupport.activeHierarchy = _tree;
            }
            _summary.label = _status(); _summary.frame = new Rect(0, 0, _root.worldBound.width * scale, 60 * scale);
            for (int i = 0; i < _nodes.Count; i++) { _nodes[i].label = Say(_shown[i]); Rect r = _shown[i].worldBound; _nodes[i].frame = new Rect(r.x * scale, r.y * scale, r.width * scale, r.height * scale); }
            _tree.RefreshNodeFrames();
        }

        void Collect(VisualElement e)
        {
            if (e.resolvedStyle.display == DisplayStyle.None) return;
            if ((e is Button || e is Switch || e.focusable && !string.IsNullOrEmpty(e.tooltip)) && !(e is ScrollView)) { _now.Add(e); return; }
            foreach (VisualElement c in e.Children()) Collect(c);
        }

        static string Say(VisualElement e)
        {
            var b = new StringBuilder(e.tooltip ?? ""); if (e is Switch s) return b.Append(s.Value ? ", on" : ", off").ToString();
            e.Query<Label>().ForEach(l => { if (l.resolvedStyle.display != DisplayStyle.None && l.text.Length > 0) b.Append(b.Length > 0 ? ", " : "").Append(l.text); }); return b.ToString();
        }
    }
}
