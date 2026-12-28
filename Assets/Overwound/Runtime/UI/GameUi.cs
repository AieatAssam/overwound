using System;
using System.Collections.Generic;
using Overwound.Core;
using UnityEngine;
using UnityEngine.UIElements;
using Box = Overwound.Core.Box;

namespace Overwound
{
    /// <summary>Printed labels, console and sheets. Everything is placed in points from the same <see cref="Layout"/> the 3D machine uses.</summary>
    public sealed class GameUi
    {
        readonly Session _s; readonly VisualElement _root, _hud, _shelf, _console, _tabs, _bar, _grab, _modal, _brand; readonly ScrollView _list;
        readonly Label _pulses, _rate, _bpm, _tape, _tapLabel; readonly VisualElement _badge; readonly Label _badgeTop, _badgeSub; readonly Key _gear, _crate, _auto, _amount; readonly VisualElement _tap;
        readonly VisualElement[] _tabKeys = new VisualElement[3]; int _tab, _buy; Layout _l; float _slow, _badgeUntil; VisualElement _sheet; Action _sheetRefresh;
        readonly Font _regular, _bold; bool _dirty = true; int _shape = -1;

        public Action<bool> OnTap; public Action<float> OnDrag; public Action<float> OnDragEnd; public Action OnSettings; public Action OnLook; public Action<HapticKind, float> OnFeel;
        public bool ModalOpen => _sheet != null;
        public int Tab => _tab;

        public GameUi(VisualElement root, Session s)
        {
            _s = s; _root = root; root.styleSheets.Add(Resources.Load<StyleSheet>("UI/Overwound"));
            _regular = Resources.Load<Font>("UI/Fonts/Medium"); _bold = Resources.Load<Font>("UI/Fonts/SemiBold");
            root.style.unityFont = _bold; root.style.unityFontDefinition = FontDefinition.FromFont(_bold); root.pickingMode = PickingMode.Ignore;

            _hud = Ui.Box(root, "fill"); _pulses = Ui.Text(_hud, "PULSES", "print tiny abs"); _rate = Ui.Text(_hud, "", "print small abs"); _bpm = Ui.Text(_hud, "BPM", "print tiny abs right"); _tape = Ui.Text(_hud, "", "print small abs right");
            _shelf = Ui.Box(root, "fill");
            _badge = Ui.Box(_shelf, "abs ticket"); _badge.style.alignItems = Align.Center; _badge.style.justifyContent = Justify.Center;
            _badgeTop = Ui.Text(_badge, "", "lit center"); _badgeTop.style.marginTop = -5; _badgeTop.style.marginBottom = -2; _badgeTop.style.fontSize = 16; _badgeSub = Ui.Text(_badge, "", "small center"); _badgeSub.style.fontSize = 12;
            _auto = new Key(_shelf, "AUTO", OpenAutoBuy) { tooltip = "Auto-buy" };
            _auto.AddToClassList("icon-key");
            _auto.Main.style.fontSize = 12;
            _crate = IconKey(_shelf, "crate", "Workshop and crate", OpenWorkshop); _gear = IconKey(_shelf, "gear", "Settings", OpenSettings);

            _console = Ui.Box(root, "abs"); _console.pickingMode = PickingMode.Position;
            _grab = new VisualElement(); _grab.Add(_console, "abs"); var pill = Ui.Box(_grab, "pill abs"); pill.style.left = Length.Percent(50); pill.style.marginLeft = -20; pill.style.top = 21;
            _bar = Ui.Box(_console, "row abs"); _tabs = Ui.Box(_bar, "row grow");
            _brand = Ui.Box(_bar, "grow"); var bt = Ui.Text(_brand, "OVERWOUND", "print"); bt.style.fontSize = 21; bt.style.letterSpacing = 9; Ui.Text(_brand, "POLYRHYTHM RECORDER", "tiny").style.fontSize = 11;
            string[] names = { "RINGS", "TAPE", "REEL" };
            for (int i = 0; i < 3; i++) { int t = i; var b = new Button(() => Select(t)) { text = "" }; b.RemoveFromClassList("unity-button"); b.Add(_tabs, "tab"); Ui.Text(b, names[i]); _tabKeys[i] = b; }
            _amount = new Key(_bar, "×1", () => { _buy = (_buy + 1) % 4; _amount.Main.Set(_buy == 0 ? "×1" : _buy == 1 ? "×10" : _buy == 2 ? "NEXT" : "MAX"); Refresh(); }) { tooltip = "Levels per manual purchase" }; _amount.style.width = 52; _amount.style.height = 52; _amount.style.paddingLeft = _amount.style.paddingRight = 2; _amount.Main.style.fontSize = 15;
            _list = new ScrollView(ScrollViewMode.Vertical) { verticalScrollerVisibility = ScrollerVisibility.Hidden, horizontalScrollerVisibility = ScrollerVisibility.Hidden, touchScrollBehavior = ScrollView.TouchScrollBehavior.Elastic }; _list.Add(_console, "abs");
            _fade = Ui.Box(_console, "abs"); _fade.style.backgroundImage = Resources.Load<Texture2D>("UI/fade"); _ledge = Ui.Box(_fade, "abs"); _ledge.style.backgroundColor = new Color(1, .90f, .76f, .22f); _ledge.style.borderTopWidth = 1; _ledge.style.borderTopColor = Color.black;
            _shade = Ui.Box(_console, "abs"); _shade.style.backgroundImage = Resources.Load<Texture2D>("UI/fade"); _shade.style.unityBackgroundImageTintColor = new Color(0, 0, 0, .75f);
            _pull = Drag(_grab); Drag(_bar);
            root.RegisterCallback<PointerDownEvent>(Settle, TrickleDown.TrickleDown);
            var behind = new VisualElement { pickingMode = PickingMode.Position }; behind.AddToClassList("fill"); root.Insert(0, behind); // Unity sends no event for a touch that meets no element, such as one on the dial

            _tap = new VisualElement { focusable = true, tooltip = "Tap in time" }; _tap.Add(root, "abs"); _tapLabel = Ui.Text(_tap, "TAP", "fill center"); _tapLabel.style.color = new Color(.17f, .10f, .05f); _tapLabel.style.letterSpacing = 3; _tapLabel.style.textShadow = new TextShadow { offset = new Vector2(0, 1), color = new Color(1, .95f, .82f, .25f) };
            _tap.RegisterCallback<PointerDownEvent>(e => { _tap.CapturePointer(e.pointerId); OnTap(true); }); _tap.RegisterCallback<PointerUpEvent>(e => { _tap.ReleasePointer(e.pointerId); OnTap(false); }); _tap.RegisterCallback<PointerCancelEvent>(e => OnTap(false));
            _reader = new ScreenReader(root, () => $"{Format.Number(_s.S.Pulses)} pulses, {Format.Number(_s.Eco.PulsesPerSecond)} a second, {_s.Eco.Bpm:0} beats a minute, tape {_s.Eco.Health * 100:0} percent", () => { OnTap(true); OnTap(false); });
            _modal = Ui.Box(root, "fill scrim"); _modal.Show(false); _modal.pickingMode = PickingMode.Position; _modal.RegisterCallback<PointerDownEvent>(e => { if (e.target == _modal) CloseSheet(); });
        }

        static Key IconKey(VisualElement p, string icon, string name, Action a) { var k = new Key(p, "", a) { tooltip = name }; k.AddToClassList("icon-key"); k.AddToClassList("abs"); k.Clear(); Ui.Icon(k, icon); return k; }

        readonly Action<int, float> _pull;

        /// <summary>Where a finger first landed, in points from the top left. Null when it is not known. The preview replaces this.</summary>
        public Func<int, Vector2?> Landed = finger =>
        {
            for (int i = 0; i < UnityEngine.Input.touchCount; i++) { Touch t = UnityEngine.Input.GetTouch(i); if (t.fingerId == finger) return new Vector2(t.rawPosition.x, Screen.height - t.rawPosition.y); }
            return null;
        };

        /// <summary>After a slow frame a new touch is reported where the finger is by then, not where it landed. Give a swipe that began on the drawer handle to the handle, and don't let one press a button it only slid onto.</summary>
        void Settle(PointerDownEvent v)
        {
            if (v.pointerId < PointerId.touchPointerIdBase || !(v.target is VisualElement hit)) return;
            if (!(Landed(v.pointerId - PointerId.touchPointerIdBase) is Vector2 at)) return;
            at /= _root.panel.scaledPixelsPerPoint; bool slid = (at - (Vector2)v.position).magnitude >= 9; Key key = hit as Key ?? hit.GetFirstAncestorOfType<Key>(); if (key != null) key.Slid = slid; if (!slid) return;
            if (_sheet == null && !_l.ConsoleIsPanel && _grab.worldBound.Contains(at)) { _pull(v.pointerId, at.y); v.StopImmediatePropagation(); }
            else if (hit == _modal) v.StopImmediatePropagation();
        }

        /// <summary>Lets an element drag the drawer. Returns a way to start the drag from a given height.</summary>
        Action<int, float> Drag(VisualElement e)
        {
            float start = 0; int finger = -1; bool on = false, moved = false;
            e.pickingMode = PickingMode.Position;
            e.RegisterCallback<PointerDownEvent>(v => { if (_l.ConsoleIsPanel || on) return; on = true; finger = v.pointerId; moved = false; start = v.position.y; if (v.target == e) e.CapturePointer(v.pointerId); /* a brisk swipe leaves the narrow handle before it has moved far enough to count as a drag */ }, TrickleDown.TrickleDown);
            e.RegisterCallback<PointerMoveEvent>(v => { if (!on || v.pointerId != finger) return; float d = start - v.position.y; if (!moved && Mathf.Abs(d) > 9) { moved = true; e.CapturePointer(v.pointerId); } if (moved) OnDrag(d); }, TrickleDown.TrickleDown);
            e.RegisterCallback<PointerUpEvent>(v => { if (v.pointerId != finger) return; float far = start - v.position.y; if (on && !moved && Mathf.Abs(far) > 9) { moved = true; OnDrag(far); } /* in a slow frame the lift can arrive with no move before it */ if (on && moved) { on = false; e.ReleasePointer(v.pointerId); OnDragEnd(start - v.position.y); } on = false; if (e.HasPointerCapture(v.pointerId)) e.ReleasePointer(v.pointerId); }, TrickleDown.TrickleDown);
            e.RegisterCallback<PointerCaptureOutEvent>(v => { if (on && moved) OnDragEnd(0); on = false; });
            return (id, y) => { on = true; finger = id; moved = false; start = y; e.CapturePointer(id); };
        }

        public void Select(int tab) { _tab = tab; OnFeel?.Invoke(HapticKind.Detent, .5f); _dirty = true; Refresh(); }
        public void Refresh() { _slow = 0; }

        // ---- placement ----
        public void Arrange(in Layout l, Vector2 window, Box counter, Box bpm, Box meter, Vector2 keyShift, float lift)
        {
            bool shape = l.Class != _l.Class || l.Columns != _l.Columns; _l = l; if (shape) _dirty = true;
            float tight = l.Hud.H < 60 ? 0 : 3;
            _pulses.At(counter.Right + 10, counter.Y, 70, counter.H); _bpm.At(bpm.X - 60, bpm.Y, 50, bpm.H);
            _pulses.Show(bpm.X - counter.Right > 118);
            _rate.At(counter.X + 6, counter.Bottom + tight, 200, 18); _tape.At(bpm.Right - 176, bpm.Bottom + tight, 170, 18);

            Box sh = l.Shelf; _shelf.Show((sh.W > 0 || l.ConsoleIsPanel) && (l.ConsoleIsPanel || l.Console.Y >= sh.Bottom - 6));
            float k = 48, right = sh.W > 0 ? sh.Right : l.Hud.Right - 12, y = sh.W > 0 ? sh.Bottom - k - 2 : l.Hud.Bottom + 8;
            _gear.At(right - k + 4, y, k, k); _crate.At(right - k * 2 + 2, y, k, k);
            _auto.At(right - k * 3, y, k, k);
            float start = _s.S.Has(UnlockFlag.Meter) ? meter.Right + 6 : sh.X;
            float endKeys = right - (_s.Eco.AutoUnlocked(0) ? 3 : 2) * k - 2;
            float bw = Mathf.Clamp(endKeys - start, 0, 220);
            float mid = Mathf.Clamp(sh.Cx, start + bw / 2, endKeys - bw / 2);
            _badgeTop.style.maxWidth = _badgeSub.style.maxWidth = Mathf.Max(0, bw - 12);
            _badgeTop.style.fontSize = bw < 130 ? 12 : 16;
            _badgeSub.style.fontSize = bw < 130 ? 10 : 12;
            _narrow = bw < 150; _badge.At(mid - bw / 2, sh.Bottom - 50, bw, 48); // meter, window and keys share one bottom edge

            Box c = l.Console; _console.At(c.X, c.Y, c.W, window.y - c.Y);
            float m = 14, top = l.ConsoleIsPanel ? 14 : 20; bool tapHere = l.Tap.Cy > c.Y && l.Tap.Cx > c.X && l.Tap.Cx < c.Right && l.Tap.Y < c.Y + 40;
            bool left = tapHere && l.Tap.Cx < c.Cx; float cut = tapHere ? l.Tap.W + 12 : 0;
            _grab.Show(!l.ConsoleIsPanel); _grab.At(0, -14, c.W, 40); _bar.At(m + (left ? cut : 0), top + (tapHere ? (l.Tap.H - 52) / 2 - 4 : 0), c.W - m * 2 - cut, 52);
            float ly = top + (tapHere ? Mathf.Max(52, l.Tap.H) : 52) + (tapHere ? 16 : 10); float foot = l.ConsoleIsPanel && l.Tap.Cx > c.X && l.Tap.Cx < c.Right && !tapHere ? c.Bottom - l.Tap.Y + 8 : 0;
            _list.At(m, ly, c.W - m * 2, Mathf.Max(0, (l.ConsoleIsPanel ? c.H - foot : window.y - c.Y) - ly)); _list.contentContainer.style.paddingBottom = Mathf.Max(8, window.y - c.Bottom + 8);
            // where the TAP key sits below the list, the cards slide in under the plate that carries it
            bool under = foot > 0; float end = ly + _list.style.height.value.value; float span = under && window.x - c.Right < 40 ? window.x - c.X : c.W; _fade.At(0, end - 28, span, 28);
            _fade.style.unityBackgroundImageTintColor = under ? new Color(0, 0, 0, .85f) : new Color(.075f, .064f, .054f); _ledge.At(0, 26, span, 2); _ledge.Show(under); _shade.At(0, -26, c.W, 26); _shade.style.opacity = lift;
            _tap.At(l.Tap.X, l.Tap.Y, l.Tap.W, l.Tap.H); _tapLabel.style.translate = new Translate(keyShift.x, keyShift.y); _tapLabel.style.fontSize = l.Tap.W * .235f;
            if (_sheet != null) PlaceSheet(window, l);
            foreach (Button t in _tabKeys) t.style.maxWidth = l.ConsoleIsPanel ? StyleKeyword.None : StyleKeyword.Null;
            _window = window; _root.EnableInClassList("large", window.x >= 700 && window.y >= 700);
        }
        readonly VisualElement _fade, _ledge, _shade; readonly ScreenReader _reader; Vector2 _window; bool _narrow;

        public void ShowConsole(bool on, bool tabs) { _console.Show(on); _tabs.Show(tabs); _brand.Show(!tabs); _amount.Show(on && _tab == 0 && _s.S.LifetimePulses > 3000); }

        // ---- badge ----
        float _pop = -9;
        public void Badge(string top, string sub, float seconds) { _badgeTop.Set(top); _badgeSub.Set(sub); _badgeSub.Show(!string.IsNullOrEmpty(sub)); _badgeUntil = Time.time + seconds; _badge.Show(true); _pop = Time.time; }

        // ---- refresh ----
        public void Tick(float dt)
        {
            _reader.Tick(dt, _root.panel.scaledPixelsPerPoint, _sheet, _tap);
            float q = (Time.time - _pop) / .2f; if (q < 1.2f) { float z = 1 + .08f * Mathf.Sin(Mathf.Clamp01(q) * Mathf.PI); _badge.style.scale = new Scale(new Vector3(z, z, 1)); }
            _slow -= dt; if (_slow > 0) return; _slow = .1f;
            GameState g = _s.S; Economy e = _s.Eco;
            double push = e.GhostPush; _rate.Set("+" + Format.Number(e.PulsesPerSecond) + " / s" + (push >= 1.05 ? $" · GHOSTS {Times(Math.Round(push, 1))}" : "")); _tape.Set(g.Has(UnlockFlag.Meter) ? $"TAPE {Mathf.RoundToInt((float)e.Health * 100)}%" : "");
            _auto.Show(e.AutoUnlocked(0));
            _auto.Main.EnableInClassList("lit", g.AutoBuyMask != 0);
            _crate.Show(g.Has(UnlockFlag.Workshop));
            if (Time.time > _badgeUntil)
            {
                bool soon = _s.Next.Any && _s.Next.Count >= _s.Big && _s.Next.Beat - g.LastPaidBeat <= _s.B.telegraphBeats;
                if (soon) { _badge.Show(true); _badgeTop.Set($"{EventNames.Of(_s.Next.Count).ToUpperInvariant()} IN {_s.Next.Beat - g.LastPaidBeat}"); _badgeSub.Set(_narrow ? "Tap: +25%" : "Tap on the beat for +25%"); _badgeSub.Show(true); }
                else if (!g.Rings[1].Owned && g.Pulses >= e.LevelCost(1))
                {
                    _badge.Show(true); _badgeTop.Set("ADD SUB-KICK"); _badgeSub.Set("Two lamps pay ×4"); _badgeSub.Show(true);
                }
                else if (!g.FirstTapUsed) { _badge.Show(true); _badgeTop.Set("TAP IN TIME"); _badgeSub.Set(_narrow ? "on the beat" : "as a lamp meets the needle"); _badgeSub.Show(true); }
                else if (e.StreakUntilBeat > g.LastPaidBeat && e.StreakLevel > 0)
                {
                    _badge.Show(true); _badgeTop.Set($"IN TIME ×{e.StreakBonus:0.0}");
                    _badgeSub.Set($"{e.StreakUntilBeat - g.LastPaidBeat} beats left"); _badgeSub.Show(true);
                }
                else _badge.Show(false);
            }
            _tabKeys[1].Show(g.Has(UnlockFlag.TapeTab)); _tabKeys[2].Show(g.Has(UnlockFlag.ReelTab)); for (int i = 0; i < 3; i++) _tabKeys[i].EnableInClassList("on", i == _tab);
            _amount.Show(_tab == 0 && g.LifetimePulses > 3000);
            int shape = _tab * 1000; for (int i = 0; i < 8; i++) if (e.RingVisible(i)) shape += 1; for (int t = 0; t < 5; t++) if (e.TierVisible(t)) shape += 10; if (g.Has(UnlockFlag.BuyRing1)) shape += 100;
            if (_dirty || shape != _shape) { _dirty = false; _shape = shape; Build(); }
            foreach (Action a in _live) a();
            _fade.style.opacity = Mathf.Clamp01((_list.contentContainer.layout.height - _list.layout.height - _list.scrollOffset.y - 8) / 24);
            _sheetRefresh?.Invoke();
        }

        readonly List<Action> _live = new List<Action>();
        VisualElement _colA, _colB; int _cards;
        VisualElement Card(string cls = "well") { VisualElement parent = _l.Columns > 1 && _cards++ % 2 == 1 ? _colB : _colA; return Ui.Box(parent, "card " + cls); }

        void Build()
        {
            _live.Clear(); _list.Clear(); _cards = 0; _list.scrollOffset = Vector2.zero;
            VisualElement cols = Ui.Box(_list.contentContainer, "row"); cols.style.alignItems = Align.FlexStart;
            _colA = Ui.Box(cols, "grow"); _colB = _colA; _colA.style.flexBasis = 0;
            if (_l.Columns > 1) { _colB = Ui.Box(cols, "grow"); _colB.style.flexBasis = 0; _colB.style.marginLeft = 10; }
            if (_tab == 0)
            {
                for (int i = 0; i < 8; i++) if (_s.Eco.RingVisible(i)) RingCard(i);
            }
            if (_tab == 1) TapeCards();
            if (_tab == 2) for (int t = 0; t < 5; t++) if (_s.Eco.TierVisible(t)) TierCard(t);
            if (_tab == 2) { CollectedCard(); GhostCard(); Guide(_colA); }
        }

        public void OpenAutoBuy()
        {
            var body = Sheet("AUTO-BUY", 460, 670, out _);
            var e = _s.Eco;
            Ui.Text(body, "PERMANENT BUYERS", "section");
            Ui.Text(body, $"Selected rings share {e.B.autoBuyShare * 100:0}% of new beat income while you play. Each buys one level at a time, at most once per beat. ×10, NEXT and MAX only affect manual purchases. Gold rims mark active buyers.", "small wrap");
            for (int i = 0; i < _s.S.Rings.Length; i++)
            {
                int ring = i;
                var row = Ui.Box(body, "row"); row.style.minHeight = 52;
                string voice = e.B.rings[i].voice;
                Ui.Text(row, voice, "grow");
                if (!e.AutoUnlocked(i))
                    Ui.Text(row, e.B.tiers[e.B.autoBuyTier[i]].name, "small right");
                else
                    new Switch(row, e.AutoEnabled(i), on =>
                    {
                        e.SetAutoBuy(ring, on);
                        OnFeel?.Invoke(HapticKind.Detent, .7f); OnSettings(); Refresh();
                    }) { tooltip = "Auto-buy " + voice };
            }
            Ui.Text(body, "Unlocks and switches survive every reset. No Acetate is spent. Away earnings never fund auto-buy.", "small wrap");
        }

        void RingCard(int i)
        {
            RingSpec p = _s.B.rings[i]; VisualElement c = Card();
            var badge = new Button(() => { if (_s.S.Rings[i].Owned) { _s.ToggleMute(i); OnFeel?.Invoke(HapticKind.Press, .5f); Refresh(); } }) { text = "", tooltip = "Mute " + p.voice }; badge.RemoveFromClassList("unity-button"); badge.Add(c, "badge"); Ui.Text(badge, p.prime.ToString(), "fill");
            VisualElement mid = Ui.Box(c, "grow"); mid.style.overflow = Overflow.Hidden; Label name = Ui.Text(mid, p.voice), sub = Ui.Text(mid, "", "small"), earns = Ui.Text(mid, "", "small lit"); earns.tooltip = "What this ring adds to pulses per second"; VisualElement leds = Ui.Box(mid, "leds"); var led = new VisualElement[10]; for (int k = 0; k < 10; k++) led[k] = Ui.Box(leds, "led"); Label mile = Ui.Text(mid, "", "small"); mile.style.marginTop = 1;
            Key echo = null, buy = null;
            echo = new Key(c, "", () => { if (_s.BuyEcho(i)) { OnFeel?.Invoke(HapticKind.Press, .8f); Refresh(); } }, "ECHO") { tooltip = "Add an echo to " + p.voice }; echo.style.width = 68; echo.style.height = _window.x >= 700 && _window.y >= 700 ? 74 : 64; echo.style.flexShrink = 0;
            buy = new Key(c, "", () => { if (_s.BuyLevels(i, ManualAmount(i))) { OnFeel?.Invoke(HapticKind.Press, .6f); Refresh(); } }, "", true) { tooltip = "Buy levels of " + p.voice }; buy.style.width = 84; buy.style.height = _window.x >= 700 && _window.y >= 700 ? 74 : 64; buy.style.flexShrink = 0; bool slim = _l.Console.W < 350; if (slim) { name.style.fontSize = 15; echo.style.width = 56; buy.style.width = 68; echo.style.paddingLeft = echo.style.paddingRight = buy.style.paddingLeft = buy.style.paddingRight = 3; echo.Main.style.fontSize = buy.Main.style.fontSize = 15; badge.style.width = badge.style.height = 38; badge.style.marginRight = 6; }
            var rim = Ui.Box(buy, "auto-rim");
            string manualTip = buy.tooltip, autoTip = manualTip + " (auto-buy on)";
            _live.Add(() =>
            {
                RingState r = _s.S.Rings[i]; Economy e = _s.Eco; badge.EnableInClassList("off", !r.Owned || r.Muted);
                rim.Show(e.AutoEnabled(i));
                buy.tooltip = e.AutoEnabled(i) ? autoTip : manualTip;
                leds.Show(r.Owned); mile.Show(r.Owned); int nextLevel = (r.Level / _s.B.milestoneEvery + 1) * _s.B.milestoneEvery;
                bool backs = i + 1 < _s.S.Rings.Length && _s.S.Rings[i + 1].Owned;
                mile.Set(backs ? $"×2 at {nextLevel} · Back {e.Backing(i) * 100:0.#}%" : $"×2 at level {nextLevel}");
                earns.Show(r.Owned);
                bool more = r.Echoes < p.EchoCapacity;
                echo.Show(r.Owned && more && _s.S.Has(UnlockFlag.BuyRing1) && (r.Echoes > 0 || _s.S.RunPulses > e.EchoCost(i) * .25));
                if (!r.Owned) { sub.Set(slim ? $"Every {p.prime}" : $"Hits every {p.prime} beats"); buy.Top.Set("ADD RING"); buy.Main.Set(Format.Price(p.unlockCost)); buy.Gain(e.GainPerSecond(i, 1, 0)); buy.Look(true, _s.S.Pulses >= p.unlockCost); return; }
                double cost = e.BulkCost(i, ManualAmount(i), out int n); bool first = i == 0 && !_s.S.Has(UnlockFlag.BuyRing1); buy.Show(!first);
                string lamps = $"{r.Echoes}/{p.EchoCapacity}";
                sub.Set(r.Muted ? $"Muted · Lv {r.Level} · {lamps}" : $"Lv {r.Level} · {lamps} echoes");
                double mine = e.RingPerSecond(i), all = e.PulsesPerSecond; earns.Set($"+{Format.Number(mine)}/s · {Share(mine / all)}");
                buy.Top.Set($"+{n} LVL"); buy.Main.Set(Format.Price(cost)); buy.Gain(e.GainPerSecond(i, n, 0)); buy.Look(true, _s.S.Pulses >= cost);
                if (more)
                {
                    echo.Top.Set($"ECHO {r.Echoes + 1}");
                    echo.Gain(e.GainPerSecond(i, 0, 1));
                    echo.Main.Set(Format.Price(e.EchoCost(i)));
                    echo.Look(true, _s.S.Pulses >= e.EchoCost(i));
                }
                int lit = (int)Math.Floor((r.Level % _s.B.milestoneEvery) * 10.0 / _s.B.milestoneEvery + .001); for (int k = 0; k < 10; k++) led[k].EnableInClassList("on", k < lit);
            });
        }
        static string Share(double x) => x > 0 && x < .01 ? "<1%" : $"{x * 100:0}%";
        int ManualAmount(int i) => _buy == 0 ? 1 : _buy == 1 ? 10 : _buy == 2
            ? _s.B.milestoneEvery - _s.S.Rings[i].Level % _s.B.milestoneEvery : int.MaxValue;

        void Upgrade(string title, Func<string> sub, Func<string> top, Func<double> cost, Func<bool> max, Func<bool> buy)
        {
            VisualElement c = Card(); VisualElement mid = Ui.Box(c, "grow"); Ui.Text(mid, title); Label l = Ui.Text(mid, "", "small wrap"); Key k = null;
            k = new Key(c, "", () => { if (buy()) { OnFeel?.Invoke(HapticKind.Press, .7f); Refresh(); } }, "", true) { tooltip = title }; k.style.flexShrink = 0; k.style.width = 92; k.style.height = 52;
            _live.Add(() => { l.Set(sub()); bool m = max(); k.Top.Set(top()); k.Main.Set(m ? "MAX" : Format.Price(cost())); k.Look(!m, _s.S.Pulses >= cost()); });
        }

        void TapeCards()
        {
            Economy e = _s.Eco; GameState g = _s.S; Balance b = _s.B;
            Upgrade(g.TierCount[3] > 0 ? "Motor Speed · Kept" : "Motor Speed", () => g.BpmSteps >= b.maxBpmSteps ? $"{e.Bpm:0} beats a minute" : $"{e.Bpm:0} beats a minute. Next: +{Format.Number(e.BpmGainPerSecond)}/s", () => $"+{b.bpmPerStep:0} BPM", () => e.BpmCost, () => g.BpmSteps >= b.maxBpmSteps, _s.BuyBpm);
            Upgrade("Preservation", () => g.Preservation == 0 ? "Slows tape wear" : e.PermanentPreservation > 0 ? $"Lv {g.Preservation} · Keep {e.PermanentPreservation} after reset" : $"Tape wears {(1 - Math.Pow(b.preservationFactor, g.Preservation)) * 100:0}% slower", () => "-18% WEAR", () => e.PreservationCost, () => g.Preservation >= b.maxPreservation, _s.BuyPreservation);
            VisualElement c = Card("well-soft"); VisualElement m = Ui.Box(c, "grow"); Ui.Text(m, "Tape Health"); Label l = Ui.Text(m, "", "small wrap"); Label v = Ui.Text(c, "", "lit right");
            _live.Add(() => { l.Set(e.WearFree ? "Signal keeps your tape at full health." : "Worn tape sounds darker and pays less. A bounce loads fresh tape."); v.Set($"{e.Health * 100:0}%"); });
            c = Card("well-soft"); m = Ui.Box(c, "grow"); Ui.Text(m, "Resonance"); Label l2 = Ui.Text(m, "", "small wrap"); Label v2 = Ui.Text(c, "", "lit right"); v2.style.marginLeft = 10;
            _live.Add(() => { l2.Set("Extra income, up to +60%. Rises when two rings' long lamps pass the needle on back-to-back beats, then fades. More rings, more often."); v2.Set($"+{(e.ResonanceBonus - 1) * 100:0}%"); });
            Guide(_colA);
        }

        void Guide(VisualElement parent) { var k = new Key(parent, "HOW IT WORKS", OpenGuide); k.style.height = 48; k.style.marginBottom = 8; k.Main.style.fontSize = 15; k.Main.style.letterSpacing = 2; }

        static string Percent(double x) => "+" + (x < 1e6 ? x.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture) : Format.Number(x)) + "%";
        static string Gate(double x) => x >= 1e6 ? $"{x / 1e6:0.#}M" : $"{x:0}";
        static string Times(double x) => "×" + (x < 100 ? x.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture) : Format.Number(x));
        static Label Row(VisualElement parent, string left, out Label name)
        {
            VisualElement r = Ui.Box(parent, "row"); r.style.marginTop = 3; name = Ui.Text(r, left, "small grow"); return Ui.Text(r, "", "small lit right");
        }

        /// <summary>What the player has collected across resets, and what each kind does.</summary>
        void CollectedCard()
        {
            Economy e = _s.Eco; GameState g = _s.S; Balance b = _s.B; VisualElement c = Card("well-soft"); c.style.flexDirection = FlexDirection.Column; c.style.alignItems = Align.Stretch;
            VisualElement h = Ui.Box(c, "row"); Ui.Text(h, "Collected", "grow"); Label total = Ui.Text(h, "", "lit right"); _live.Add(() => total.Set($"{Times(e.PrestigeMultiplier)} income"));
            void Line(Func<double> held, string what, string each, Func<string> effect)
            {
                Label v = Row(c, "", out Label n); n.style.color = new Color(.92f, .87f, .78f); n.style.marginTop = 4; Label note = Ui.Text(c, each, "small wrap"); note.style.marginBottom = 3; _live.Add(() => { n.Set($"{Format.Number(held())} {what}"); v.Set(effect()); });
            }
            Line(() => g.Currency[0], "Oxide", $"Each adds {b.tiers[0].bonusPerUnit * 100:0}% to all income. Bounce a run to earn it.", () => Percent(b.tiers[0].bonusPerUnit * g.Currency[0] * 100));
            Line(() => g.GhostReelCount, "Ghost reels", $"Each adds {b.ghostReelBonus * 100:0}% to all income. One for every bounce.", () => Percent(b.ghostReelBonus * g.GhostReelCount * 100));
            for (int i = 1; i < 5; i++)
            {
                int t = i; if (!e.TierVisible(t)) break;
                Line(() => g.Currency[t], b.tiers[t].currency, $"Each adds {b.tiers[t].bonusPerUnit:0} to the income multiplier.", () => Percent(b.tiers[t].bonusPerUnit * g.Currency[t] * 100));
            }
        }

        /// <summary>The reels that play along, how fast they were and how much they push this run right now.</summary>
        void GhostCard()
        {
            Economy e = _s.Eco; if (_s.S.Reels.Count == 0) return; VisualElement c = Card("well-soft"); c.style.flexDirection = FlexDirection.Column; c.style.alignItems = Align.Stretch;
            VisualElement h = Ui.Box(c, "row"); Ui.Text(h, "Playing along", "grow"); Label total = Ui.Text(h, "", "lit right");
            Ui.Text(c, "Your two newest ghost reels pull this run up towards the speed they ended at. The push fades as you catch up.", "small wrap").style.marginBottom = 4;
            for (int i = 0; i < _s.B.ghostsPlaying; i++)
            {
                int n = i; Label v = Row(c, "", out Label name);
                _live.Add(() => { GhostReel r = e.Playing(n); v.parent.Show(r != null); if (r == null) return; double p = e.PushOf(r); name.Set($"Reel {r.Number:00}, {Format.Number(r.Speed)}/s"); v.Set(p > 1.005 ? Times(p) : "Caught up"); });
            }
            _live.Add(() => total.Set($"{Times(e.GhostPush)} income"));
        }

        static readonly string[] TierText =
        {
            "Record a ghost reel and load fresh tape. Ring levels reset. Keep your collection and permanent upgrades.",
            "Start at 105 BPM with full echoes on Woodblock and Sub-Kick. Unlock both auto-buyers. Keep leftover Oxide.",
            "Unlock Tape Bell, four more buyers and 24 hours of away income. Start at 120 BPM. Each of the first six Seals adds a permanent Preservation level.",
            "Unlock Low Reed and the final two buyers. Keep motor upgrades across resets. Bounce after 60 seconds. Each of the first six Dubplates installs a permanent echo on another ring.",
            "Keep all purchased echoes across resets. Start with three rings and maximum Preservation. Bounce after 30 seconds. Keep all currencies and cut progress."
        };

        static string Estimate(double seconds)
        {
            if (seconds < 60) return $"{Math.Ceiling(seconds):0} s";
            if (seconds < 3600) return $"{Math.Ceiling(seconds / 60):0} min";
            if (seconds < 86400) return $"{seconds / 3600:0.#} h";
            if (seconds < 365 * 86400) return $"{Math.Ceiling(seconds / 86400):0} days";
            return "over a year";
        }

        void PressPreview(VisualElement card)
        {
            var e = _s.Eco;
            var title = Ui.Text(card, "ACETATE PREVIEW", "small");
            title.style.marginTop = 6;
            Label pace = Row(card, "Oxide/min this run", out _);
            Label reward = Row(card, "Press now → after bounce", out _);
            Label gap = Row(card, "", out Label target);
            Label eta = Row(card, "", out Label timing);
            _live.Add(() =>
            {
                double rate = e.OxidePerMinute;
                pace.Set(rate >= 1000 ? Format.Number(rate) : rate > 0 && rate < .01 ? "<0.01" : rate.ToString("0.00"));
                double after = e.AcetateAfterBounce;
                reward.Set($"+{Format.Number(e.TierReward(1))} → +{Format.Number(after)}");
                target.Set($"For +{Format.Number(after + 1)} Acetate");
                gap.Set($"{Format.Price(e.NextPressOxide - e.OxideAfterBounce)} more Oxide");
                double seconds = e.SecondsToNextPress;
                double rewardNow = e.TierReward(0);
                if (seconds >= 86400 && rewardNow > 0)
                {
                    // Compare with repeating the current bounce, not just waiting
                    // for the entire Oxide shortfall in one very long run.
                    double runs = Math.Ceiling((e.NextPressOxide - e.OxideAfterBounce) / rewardNow);
                    double repeat = Math.Max(0, e.BounceDelay - _s.S.RunSeconds)
                        + runs * Math.Max(e.BounceDelay, _s.S.RunSeconds);
                    if (repeat < seconds)
                    {
                        timing.Set("Repeat this pace");
                        eta.Set($"{Format.Price(runs)} more runs · ~{Estimate(repeat)}");
                        return;
                    }
                }
                timing.Set("This run at current rate");
                eta.Set($"~{Estimate(seconds)}");
            });
        }

        void UpgradeProgress(VisualElement card, int t, string unit)
        {
            Economy e = _s.Eco;
            var p = e.B.tiers[t];
            var (name, target) = e.NextUpgrade(t);
            bool repeat = name == null;
            double banked = e.S.Currency[t];
            if (repeat)
            {
                target = banked + 1;
                name = t == 0 ? "Another ghost reel and income bonus"
                    : $"+{e.GainPerReward(t).ToString("#,0.##")} to the income multiplier";
            }
            var title = Ui.Text(card, repeat ? "REPEAT REWARD" : "NEXT PERMANENT UPGRADE", "small");
            title.style.marginTop = 6;
            Ui.Text(card, name, "lit wrap");
            var track = Ui.Box(card, "goal-track");
            var partial = Ui.Box(track, "fill goal-partial");
            var pending = Ui.Box(track, "fill goal-pending");
            var earned = Ui.Box(track, "fill goal-earned");
            var detail = Ui.Text(card, "", "small wrap");
            detail.style.marginBottom = 5;
            double start = repeat ? 0 : banked;
            double goal = repeat ? 1 : target;
            earned.style.width = Length.Percent((float)(100 * start / goal));
            _live.Add(() =>
            {
                double reward = e.TierReward(t);
                double lower = reward == 0 ? 0 : e.NeededForMore(t, reward - 1);
                double fraction = (e.TierCounter(t) - lower) / (e.NeededForMore(t, reward) - lower);
                partial.style.width = Length.Percent((float)(100 * Math.Min(1, (start + reward + fraction) / goal)));
                pending.style.width = Length.Percent((float)(100 * Math.Min(1, (start + reward) / goal)));
                double need = target - banked;
                double projected = banked + reward;
                string status = reward >= need
                    ? (e.TierReady(t) ? $"Ready to {p.verb.ToLowerInvariant()}" : "Waiting for bounce")
                    : t == 0 ? $"{Format.Number(need - reward)} more Oxide"
                    : $"{Format.Price(need * p.gate - e.TierCounter(t))} more {unit}";
                string progress = reward > 0
                    ? $"{Format.Number(banked)} → {Format.Number(projected)}"
                    : Format.Number(banked);
                detail.Set(repeat ? status : $"{progress} / {Format.Number(target)} {p.currency} · {status}");
            });
        }

        void TierCard(int t)
        {
            TierSpec p = _s.B.tiers[t]; Economy e = _s.Eco; string unit = t == 0 ? "pulses" : _s.B.tiers[t < 3 ? t - 1 : t == 3 ? 1 : 2].currency;
            VisualElement c = Card(); c.style.flexDirection = FlexDirection.Column; c.style.alignItems = Align.Stretch;
            VisualElement h = Ui.Box(c, "row"); Ui.Text(h, p.name, "grow"); Label gain = Ui.Text(h, "", "coral right"); Label sub = Ui.Text(c, TierText[t], "small wrap"); sub.style.marginTop = 2; sub.style.marginBottom = 4;
            UpgradeProgress(c, t, unit);
            Label made = Row(c, t == 0 ? "Pulses made this run" : t < 3 ? $"{unit} you hold" : t == 3 ? "Acetate toward cut" : "Seals toward broadcast", out _), pays = Row(c, "Pays", out _), hold = Row(c, $"Your {p.currency}", out _), next = Row(c, "", out Label nextName), income = Row(c, "Income multiplier", out _), speed = t == 0 ? Row(c, "The new reel plays at", out _) : null;
            if (t == 0) PressPreview(c);
            if (t == 1)
            {
                Row(c, "Lifetime Acetate", out _).Set(Format.Number(_s.S.LifetimeAcetate));
                Label kept = Row(c, "Oxide after pressing", out _);
                _live.Add(() => kept.Set(Format.Number(e.OxideAfterPress)));
                var warning = Ui.Text(c, "", "small coral wrap");
                _live.Add(() =>
                {
                    warning.Show(e.TierReady(1) && e.TierReward(0) > 0);
                    warning.Set($"Pressing now loses this run’s {Format.Number(e.TierReward(0))} unbanked Oxide. Bounce first to press for +{Format.Number(e.AcetateAfterBounce)} Acetate.");
                });
            }
            if (t == 2)
                Row(c, "Permanent Preservation", out _).Set($"Lv {e.PermanentPreservation}");
            if (t >= 2)
            {
                Label carry = Row(c, t == 2 ? "Acetate after sealing" : "Progress carried over", out _);
                _live.Add(() => carry.Set($"{Format.Number(e.TierCounter(t) % p.gate)} {unit}"));
            }
            Label why = Ui.Text(c, t == 0
                ? $"{Gate(p.gate)} pulses pay 1 Oxide. Spent pulses count. Bounce to bank Oxide, then press separately."
                : $"Ends the run. Every {Gate(p.gate)} {unit} pays 1 and adds {e.GainPerReward(t):0.##} to the income multiplier.", "small wrap"); why.style.marginTop = 4; why.style.marginBottom = 8;
            var slide = new SlideKey(c, () => { if (_s.Prestige(t)) { _dirty = true; Refresh(); } });
            _live.Add(() =>
            {
                double r = e.TierReward(t), have = e.TierCounter(t), wait = t == 0 ? e.BounceDelay - _s.S.RunSeconds : 0; bool ok = e.TierReady(t);
                gain.Set(r >= 1 ? $"+{Format.Number(r)} {p.currency}" : ""); made.Set(Format.Number(have));
                pays.Set(r >= 1 ? $"+{Format.Number(r)} {p.currency}{(t == 0 ? ", +1 reel" : "")}" : "Nothing yet"); double now = _s.S.Currency[t]; hold.Set(r >= 1 ? $"{Format.Number(now)} → {Format.Number(now + r)}" : Format.Number(now));
                nextName.Set($"To reach +{Format.Number(r + 1)}"); next.Set($"{Format.Price(e.NeededForMore(t, r) - have)} more");
                income.Set(r >= 1 ? $"{Times(e.PrestigeMultiplier)} → {Times(e.MultiplierAfter(t))}" : Times(e.PrestigeMultiplier));
                speed?.Set($"{Format.Number(e.PulsesPerSecond)}/s");
                slide.Look(ok, ok ? "SLIDE TO " + p.verb.ToUpperInvariant() : have < p.gate ? $"{Format.Number(have)} / {Format.Number(p.gate)} {unit}".ToUpperInvariant() : $"READY IN {Math.Ceiling(wait):0} S");
            });
        }

        public void OpenGuide()
        {
            Balance b = _s.B; VisualElement body = Sheet("HOW IT WORKS", 520, 820, out _);
            void Part(string title, string text) { Ui.Text(body, title, "section"); Label l = Ui.Text(body, text, "small wrap"); l.style.fontSize = 15; }
            Part("OVERWOUND", "Build a beat from loops of different lengths. Stack their hits to earn pulses, then record a ghost reel to play alongside your next run.");
            Part("RINGS", "Each ring turns once every 3, 5, 7 beats and so on. When its long lamp meets the needle, it plays and pays. Tap the numbered badge to mute a voice. Muted rings still pay.");
            Part("LEVELS", $"Every level pays more. Every {b.milestoneEvery} levels the ring's output doubles. Choose NEXT to buy exactly enough levels for the next doubling, or MAX to spend what you can afford.");
            Part("ECHOES", $"An echo adds a round lamp, so the ring plays on one more beat of every turn, for {_s.Eco.EchoYield * 100:0}% of its normal pay. Longer loops take up to eight echoes. The first press fills both starter rings. Echoes always pay half.");
            double Pay(int n) => _s.Eco.EventMultiplier(n); Part("ALIGNMENTS", $"Rings that meet the needle on the same beat multiply each other. Two pay ×{Pay(2):0}, three ×{Pay(3):0}, four ×{Pay(4):0}, five ×{Pay(5):0} and six ×{Pay(6):#,0}. A new ring raises the income of all the others.");
            Part("BACKING", "When rings line up, each earlier ring earns extra pulses based on the combined hit value of all later rings. The Back percentage shows this bonus. It grows with level, reaching 12.5% at level 50 and 20% at level 110. It never reduces another ring’s payout.");
            Part("TAPPING", $"Tap as a lamp meets the needle for ×{b.streak1:0.0} income, then ×{b.streak2:0}, for {b.streakBeats} beats. A mistimed tap ends that and costs {b.missBeats:0} beats of income, at most {b.missShare * 100:0}% of your pulses. Hit an announced alignment on the beat for {b.syncBonus * 100:0}% more.");
            Part("TAPE HEALTH", _s.Eco.WearFree ? "Your Signal keeps tape at 100% health, including while away." : $"Tape wears as it plays, and all income is multiplied by its health, down to {b.healthFloor * 100:0}%. Preservation slows the wear. A bounce loads fresh tape.");
            Part("RESONANCE", $"When two rings' long lamps pass the needle on back-to-back beats, income rises {b.resonancePerCharge * 100:0}%, up to {b.resonanceCap * 100:0}%. It fades within a few beats. Owning more rings makes it happen more often.");
            Part("OXIDE AND GHOST REELS", $"A bounce ends the run and pays Oxide for the pulses it made: 1 at {Gate(b.tiers[0].gate)}, about double for every ten times more. Each Oxide adds {b.tiers[0].bonusPerUnit * 100:0}% to all income, and each ghost reel {b.ghostReelBonus * 100:0}%. Bounce early at first, then let each run grow.");
            Part("GHOSTS PLAYING ALONG", $"You hear your {b.ghostsPlaying} newest reels. While your run is slower than a reel was when it ended, that reel multiplies your income: by {Math.Pow(10, b.ghostPull):0.00} for every ten times faster it was. Finish a run at a high speed and the next one starts quicker. Muting a reel only silences it.");
            Part("AUTO-BUY", "Acetate unlocks the first two buyers. Master Vault unlocks the next four. Lacquer unlocks Tape Bell and Low Reed buyers. Tap AUTO beside Settings. A gold rim marks each active buyer. These unlocks never reset, even after spending your Acetate.");
            Part("PERMANENT UPGRADES", "Gold shows what you hold. Cream shows what the reset would add. Bronze shows partial progress toward another unit. Reach the target and complete the reset to unlock the reward.");
            Part("SIGNAL", "At 2 Signal, away earnings last 48 hours. At 4, alignments of four or more rings pay double. At 8, tape never wears out. At 16, every run starts with all eight rings at level 25. Further broadcasts keep adding income.");
            Part("ACETATE AND BEYOND", $"Press every {b.tiers[1].gate:0} banked Oxide into 1 Acetate and keep the remainder. Each Acetate adds {b.tiers[1].bonusPerUnit:0} to the base multiplier alongside Oxide and reels. Vault Seals replace whole batches of {b.tiers[2].gate:0} Acetate. Dubplates and Signal reward earned totals without spending currencies. All bonuses add together and surplus progress carries over.");
        }

        // ---- sheets ----
        VisualElement Sheet(string title, float width, float height, out ScrollView body)
        {
            CloseSheet(); _modal.Show(true); _sheet = new VisualElement(); _sheet.Add(_modal, "abs sheet"); _sheet.userData = new Vector2(width, height);
            VisualElement head = Ui.Box(_sheet, "row"); head.style.paddingLeft = 22; head.style.paddingRight = 12; head.style.paddingTop = 12; head.style.height = 64; Ui.Text(head, title, "head print grow");
            var x = new Key(head, "", CloseSheet) { tooltip = "Close" }; x.AddToClassList("icon-key"); x.Clear(); Ui.Icon(x, "close");
            body = new ScrollView(ScrollViewMode.Vertical) { verticalScrollerVisibility = ScrollerVisibility.Hidden, horizontalScrollerVisibility = ScrollerVisibility.Hidden, touchScrollBehavior = ScrollView.TouchScrollBehavior.Elastic }; body.Add(_sheet, "grow"); body.style.marginLeft = body.style.marginRight = 18; body.style.marginBottom = 16; body.style.marginTop = 4;
            PlaceSheet(_window, _l); OnFeel?.Invoke(HapticKind.Detent, .6f); return body.contentContainer;
        }
        void PlaceSheet(Vector2 win, in Layout l)
        {
            var want = (Vector2)_sheet.userData; float top = l.Hud.Y + 6, bottom = Mathf.Max(l.Console.Bottom, l.Tap.Bottom); float w = Mathf.Min(want.x, win.x - 20), h = Mathf.Min(want.y, bottom - top - 6);
            _sheet.At((win.x - w) / 2, top + (bottom - top - h) / 2, w, h);
        }
        public void CloseSheet() { if (_sheet == null) return; _sheet.RemoveFromHierarchy(); _sheet = null; _sheetRefresh = null; _modal.Show(false); }

        public void OpenSettings()
        {
            VisualElement b = Sheet("SETTINGS", 480, 690, out _); Settings s = _s.Settings;
            void Level(string n, double v, Action<float> set) { VisualElement r = Ui.Box(b, "row"); Label l = Ui.Text(r, n); l.style.width = 112; var f = new Fader(r, (float)v, x => { set(x); _s.SendMix(); OnSettings(); }); f.AddToClassList("grow"); }
            void Toggle(string n, string d, bool v, Action<bool> set) { VisualElement r = Ui.Box(b, "row"); r.style.minHeight = 54; VisualElement m = Ui.Box(r, "grow"); Ui.Text(m, n); if (d != null) Ui.Text(m, d, "small wrap"); new Switch(r, v, x => { set(x); OnFeel?.Invoke(HapticKind.Detent, .7f); OnSettings(); }) { tooltip = n }; }
            Ui.Text(b, "SOUND", "section"); Level("Volume", s.Volume, x => s.Volume = x); Level("Tape hiss", s.HissLevel / 2, x => s.HissLevel = x * 2); Level("Ghost reels", s.ReelLevel, x => s.ReelLevel = x);
            VisualElement t = Ui.Box(b, "row"); Label tl = Ui.Text(t, "Timing"); tl.style.width = 112; Label tv = null; var tf = new Fader(t, (float)(s.LatencyOffsetMs / 300), x => { s.LatencyOffsetMs = Math.Round(x * 30) * 10; tv.Set($"{s.LatencyOffsetMs:0} ms"); OnSettings(); }); tf.AddToClassList("grow"); tv = Ui.Text(t, $"{s.LatencyOffsetMs:0} ms", "small right"); tv.style.width = 52;
            Ui.Text(b, "Raise Timing if wireless headphones sound late against the needle.", "small wrap");
            Toggle("Play alone", "Pause music from other apps", s.SoloAudio, x => s.SoloAudio = x);
            Ui.Text(b, "FEEL", "section"); Toggle("Haptics", null, s.Haptics, x => s.Haptics = x); Toggle("Softer light", "Dims alignment flashes", s.ReduceFlashes, x => s.ReduceFlashes = x); Toggle("Left-handed", "Moves the TAP key", s.LeftHanded, x => s.LeftHanded = x);
            Toggle("Keep screen on", null, s.KeepAwake, x => s.KeepAwake = x); Toggle("Smoother motion", "Up to 120 frames a second, uses more battery", s.HighFrameRate, x => s.HighFrameRate = x);
            Ui.Text(b, "HELP", "section"); Guide(b);
            Ui.Text(b, "ABOUT", "section"); Ui.Text(b, "Overwound. No ads, no purchases, nothing leaves this device. Set in Barlow by Jeremy Tribby, SIL Open Font Licence.", "small wrap");
        }

        const int RecentReels = 3;
        public void OpenWorkshop() => ShowWorkshop(RecentReels);

        void ShowWorkshop(int reelLimit)
        {
            VisualElement b = Sheet("WORKSHOP & CRATE", 520, 820, out ScrollView sv); GameState g = _s.S; float keep = 0;
            Ui.Text(b, "Earned by playing. Reaching an amount unlocks a look for good and spends nothing.", "small wrap");
            void Rebuild() { keep = sv.scrollOffset.y; ShowWorkshop(reelLimit); var next = _sheet.Q<ScrollView>(); next.schedule.Execute(() => next.scrollOffset = new Vector2(0, keep)).StartingIn(16); }
            VisualElement hold = Ui.Box(b, "row"); hold.style.flexWrap = Wrap.Wrap; hold.style.marginTop = 6;
            for (int t = 0; t < 5; t++) if (g.TierCount[t] > 0) { VisualElement q = Ui.Box(hold, "chip on"); q.style.marginRight = 8; q.style.marginBottom = 4; Ui.Text(q, $"{Format.Number(g.Currency[t])} {_s.B.tiers[t].currency.ToUpperInvariant()}"); }
            void Chip(VisualElement r, string text, bool on, Action a) { var c = new Button(a) { text = "" }; c.RemoveFromClassList("unity-button"); c.style.backgroundColor = StyleKeyword.Null; c.style.minHeight = 44; c.style.justifyContent = Justify.Center; c.style.backgroundColor = Color.clear; Ui.Add(c, r); VisualElement k = Ui.Box(c, on ? "chip on" : "chip"); Ui.Text(k, text); }

            Ui.Text(b, "GHOST REELS", "section");
            Ui.Text(b, g.Reels.Count == 0 ? "Bounce a run to archive it here." : "The two newest play along with your run.", "small wrap");
            void Reel(int i, VisualElement parent)
            {
                GhostReel r = g.Reels[i]; VisualElement c = Ui.Box(parent, "card well"); VisualElement ic = Ui.Icon(c, "reel"); ic.style.width = ic.style.height = 34; ic.style.marginRight = 10; bool plays = i >= g.Reels.Count - _s.B.ghostsPlaying; ic.style.unityBackgroundImageTintColor = r.Muted || !plays ? new Color(.45f, .40f, .33f) : new Color(.93f, .80f, .55f);
                VisualElement m = Ui.Box(c, "grow"); Ui.Text(m, $"Reel {r.Number:00} · {EventNames.Of(r.BestEvent)}"); Ui.Text(m, $"Rings to {r.Primes[r.Primes.Length - 1]} · {r.Bpm:0} BPM · {Format.Number(r.Speed)}/s", "small"); if (plays) Chip(c, r.Muted ? "MUTED" : "PLAYING", !r.Muted, () => { _s.ToggleReel(r); Rebuild(); });
            }
            for (int i = 0; i < Math.Min(RecentReels, g.Reels.Count); i++)
                Reel(g.Reels.Count - 1 - i, b);
            if (g.Reels.Count > RecentReels)
            {
                const int batch = 10;
                Key toggle = null, more = null;
                VisualElement older = null;
                void ShowUntil(int limit)
                {
                    reelLimit = Math.Min(limit, g.Reels.Count);
                    if (reelLimit == RecentReels) older.Clear();
                    for (int i = RecentReels + older.childCount; i < reelLimit; i++)
                        Reel(g.Reels.Count - 1 - i, older);

                    bool expanded = reelLimit > RecentReels;
                    int left = g.Reels.Count - reelLimit;
                    toggle.Main.Set(expanded ? "Show newest 3 only" : $"Show older reels ({left})");
                    more.Show(expanded && left > 0);
                    more.Main.Set($"Show {Math.Min(batch, left)} more · {left} remaining");
                }
                toggle = new Key(b, "", () => ShowUntil(reelLimit == RecentReels ? RecentReels + batch : RecentReels));
                older = Ui.Box(b, null);
                older.style.flexShrink = 0;
                more = new Key(b, "", () => ShowUntil(reelLimit + batch));
                ShowUntil(reelLimit);
            }
            void Group(string title, CatalogItem[] items, Func<string> now, Action<string> use, Action<VisualElement, string> swatch)
            {
                Ui.Text(b, title, "section");
                foreach (CatalogItem it in items)
                {
                    bool own = Catalog.Owned(g, it), on = now() == it.Id; VisualElement c = Ui.Box(b, "card well"); VisualElement sw = Ui.Box(c, "swatch"); swatch(sw, it.Id); if (!own) sw.style.opacity = .45f;
                    Label n = Ui.Text(c, it.Name, "grow"); if (!own) n.AddToClassList("small"); n.style.fontSize = 17; Chip(c, on ? "ACTIVE" : own ? "USE" : "REACH " + it.Requirement(_s.B).ToUpperInvariant(), on, () => { if (own && !on) { use(it.Id); OnFeel?.Invoke(HapticKind.Detent, .7f); OnLook(); Rebuild(); } });
                }
            }
            Group("STUDIO FACEPLATES", Catalog.Faceplates, () => g.Faceplate, x => g.Faceplate = x, (e, id) => Looks.Swatch(e, id));
            Group("PERCUSSION KITS", Catalog.Kits, () => g.Kit, _s.SetKit, (e, id) => Looks.Swatch(e, id));
            Group("SPECTROGRAM THEMES", Catalog.Themes, () => g.Theme, x => g.Theme = x, (e, id) => Looks.Swatch(e, id));
        }

        public void OpenAway(AwayReport a)
        {
            VisualElement b = Sheet("WHILE YOU WERE AWAY", 420, a.Seconds > a.Counted + 60 ? 288 : 268, out _); string before = $"{a.HealthBefore * 100:0}%", after = $"{a.HealthAfter * 100:0}%"; Label n = Ui.Text(b, "+" + Format.Number(a.Earned), "lit center"); n.style.fontSize = 46; n.style.marginTop = 6; Ui.Text(b, "PULSES", "tiny center");
            Label l = Ui.Text(b, $"The tape ran for {Format.Duration(a.Counted)}{(a.Seconds > a.Counted + 60 ? " and then reached its end" : "")}. {(before == after ? $"Health held at {after}." : $"Health went from {before} to {after}.")}", "small wrap center"); l.style.marginTop = 12; l.style.fontSize = 15;
            var k = new Key(b, "CONTINUE", CloseSheet); k.Look(true, true); k.style.height = 56; k.style.marginTop = 18;
        }
    }
}
