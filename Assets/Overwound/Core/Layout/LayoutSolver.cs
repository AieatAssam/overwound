using System;

namespace Overwound.Core
{
    public enum LayoutClass { Compact, Regular, Wide, Mini }
    public enum Detent { Peek, Half, Full }

    /// <summary>Points, origin at the top left of the window, Y down.</summary>
    public struct Box
    {
        public float X, Y, W, H;
        public Box(float x, float y, float w, float h) { X = x; Y = y; W = w; H = h; }
        public float Right => X + W; public float Bottom => Y + H; public float Cx => X + W / 2; public float Cy => Y + H / 2;
        public bool Overlaps(in Box o, float gap = 0) => W > 0 && o.W > 0 && X < o.Right + gap && o.X < Right + gap && Y < o.Bottom + gap && o.Y < Bottom + gap;
    }

    public struct LayoutInput
    {
        public float Width, Height;
        public float SafeLeft, SafeTop, SafeRight, SafeBottom;
        public float DrawerHeight;      // current height while dragging or animating; below 0 uses the detent
        public Detent Detent;
        public bool LeftHanded, ShowWaterfall, ShowConsole, ShowMeter;
        public float TextScale;
    }

    public struct Layout
    {
        public LayoutClass Class;
        public Box Hud;                 // plate content, inside the safe area
        public Box Dial;                // square; empty when there is no room
        public Box Shelf;               // meter, badge and crate row
        public Box Waterfall;
        public Box Console;             // plate content
        public Box Tap;
        public float DrawerPeek, DrawerHalf, DrawerFull;
        public int Columns;
        public bool ConsoleIsPanel;     // fixed side panel instead of a drawer
    }

    /// <summary>One pure function from window to layout. No device names: only size, shape and safe area matter.</summary>
    public static class LayoutSolver
    {
        public const float Gap = 10, MinDial = 240, MaxDial = 760;

        public static LayoutClass Classify(float w, float h)
        {
            if (w < 320 || (h < 480 && w < 560)) return LayoutClass.Mini;
            if ((w >= 600 && w >= h) || (h < 480 && w >= 560)) return LayoutClass.Wide;
            return w >= 600 ? LayoutClass.Regular : LayoutClass.Compact;
        }

        public static Layout Solve(in LayoutInput asked)
        {
            LayoutInput i = asked;
            // With the status bar hidden a tablet reports no top inset, but its corners are still round.
            if (i.Width >= 600 && i.Height >= 600) i.SafeTop = Math.Max(i.SafeTop, 14);
            float w = Math.Max(1, i.Width - i.SafeLeft - i.SafeRight), h = Math.Max(1, i.Height - i.SafeTop - i.SafeBottom);
            var o = new Layout { Class = Classify(w, h), Columns = 1 };
            float text = Math.Max(1, i.TextScale);
            if (o.Class == LayoutClass.Wide) Wide(i, w, h, text, ref o); else Portrait(i, w, h, text, ref o);
            return o;
        }

        static float Clamp(float lo, float v, float hi) => Math.Max(lo, Math.Min(hi, v));

        static void Portrait(in LayoutInput i, float w, float h, float text, ref Layout o)
        {
            bool regular = o.Class == LayoutClass.Regular, mini = o.Class == LayoutClass.Mini;
            float hud = (regular ? 84 : mini ? 52 : 66) * (1 + (text - 1) * .6f);
            o.Hud = new Box(i.SafeLeft, i.SafeTop, w, hud);

            if (mini)
            {
                o.DrawerPeek = o.DrawerHalf = o.DrawerFull = 88;
            }
            else
            {
                o.DrawerPeek = regular ? Clamp(132, .13f * h, 184) : 112;
                o.DrawerHalf = regular ? Clamp(300, .32f * h, 400) : Clamp(236, .305f * h, 300);
                o.DrawerFull = Math.Max(o.DrawerHalf, Math.Min(Clamp(360, (regular ? .52f : .60f) * h, 680), h - hud - 72));
            }
            float drawer = i.DrawerHeight >= 0 ? i.DrawerHeight : i.Detent == Detent.Peek ? o.DrawerPeek : i.Detent == Detent.Half ? o.DrawerHalf : o.DrawerFull;
            o.Console = new Box(i.SafeLeft, i.SafeTop + h - drawer, w, drawer);
            o.Columns = regular ? 2 : 1;

            // The dial is measured against at least the Half drawer, so opening Full slides over it instead of shrinking it.
            float steady = Math.Min(drawer, o.DrawerHalf);
            float room = h - hud - steady - Gap * 2;
            float shelf = mini ? 0 : regular ? 60 : 46;
            float widest = regular ? w - 96 : mini ? w - 16 : w * .85f;
            float d = Math.Min(Math.Min(widest, room - shelf - (regular ? 14 : 0)), MaxDial);
            float rest = room - shelf - d;
            float minFall = regular ? 140 : 84;
            if (i.ShowWaterfall && !mini && rest < minFall)
            {
                float smaller = room - shelf - minFall;
                if (smaller >= Math.Max(MinDial, d * (regular ? .72f : .86f))) { d = smaller; rest = minFall; }
            }
            if (d < 120) { o.Dial = default; o.Shelf = default; d = 0; }
            else
            {
                bool fall = i.ShowWaterfall && rest >= minFall;
                float spare = fall ? Math.Max(0, rest - (regular ? 340 : 230)) : rest;
                float top = i.SafeTop + hud + Gap + spare * .5f;
                o.Dial = new Box(i.SafeLeft + (w - d) / 2, top, d, d);
                if (shelf > 0) o.Shelf = new Box(i.SafeLeft + 16, top + d - 8, w - 32, shelf + 8);
                if (fall)
                {
                    float y = top + d + shelf;
                    o.Waterfall = new Box(i.SafeLeft, y, w, i.SafeTop + h - steady - y);
                }
            }
            float t = regular ? 92 : mini ? 64 : 76;
            float cx = i.LeftHanded ? i.SafeLeft + 16 + t / 2 : i.SafeLeft + w - 16 - t / 2;
            if (!i.ShowConsole) { t = regular ? 104 : 92; cx = i.SafeLeft + w / 2; }
            float cy = i.ShowConsole ? o.Console.Y + (mini ? 12 : 16) + t / 2 : o.Console.Cy;
            o.Tap = new Box(cx - t / 2, cy - t / 2, t, t);
        }

        static void Wide(in LayoutInput i, float w, float h, float text, ref Layout o)
        {
            o.ConsoleIsPanel = true;
            float p = w >= 700 ? Clamp(300, (h < 480 ? .42f : .34f) * w, 420) : Clamp(264, .44f * w, 300);
            p = Math.Min(w * .5f, p * (1 + (text - 1) * .4f));
            float stage = w - p, left = i.LeftHanded ? i.SafeLeft + p : i.SafeLeft;
            o.Console = new Box(i.LeftHanded ? i.SafeLeft : i.SafeLeft + stage, i.SafeTop, p, h);
            o.DrawerPeek = o.DrawerHalf = o.DrawerFull = h;
            float hud = h < 480 ? 52 : 72;
            o.Hud = new Box(left, i.SafeTop, stage, hud);

            float fall = i.ShowWaterfall && h >= 600 ? Clamp(120, .22f * h, 240) : 0;
            float shelf = h >= 480 ? 48 : 0;
            float d = Math.Min(Math.Min(stage - 40, h - hud - fall - shelf - Gap * 2), MaxDial);
            if (d < 320 && fall > 0) { fall = 0; d = Math.Min(Math.Min(stage - 40, h - hud - shelf - Gap * 2), MaxDial); }
            float spare = h - hud - fall - shelf - Gap * 2 - d;
            float top = i.SafeTop + hud + Gap + spare * .5f;
            o.Dial = new Box(left + (stage - d) / 2, top, d, d);
            if (shelf > 0) o.Shelf = new Box(left + 24, top + d - 8, stage - 48, shelf + 8);
            if (fall > 0) o.Waterfall = new Box(left, i.SafeTop + h - fall, stage, fall);

            float t = h < 560 ? 72 : 96;
            // Under the thumb nearest the screen edge when it clears the dial, else at the foot of the console.
            float cx = i.LeftHanded ? left + stage - 20 - t / 2 : left + 20 + t / 2;
            float cy = i.SafeTop + h - (fall > 0 ? fall + 20 : 20) - t / 2;
            float dx = cx - o.Dial.Cx, dy = cy - o.Dial.Cy;
            bool clear = Math.Sqrt(dx * dx + dy * dy) >= d / 2 + t / 2 + 8, tall = h >= 600;
            // A tall console has room for a large key at its foot, which is also where a hand holding the tablet rests.
            if (tall) t = h >= 760 ? 124 : 104;
            // The shelf holds the meter and the small keys, so the key never sits on it.
            clear = clear && (shelf <= 0 || cy + t / 2 <= o.Shelf.Y || cy - t / 2 >= o.Shelf.Bottom);
            if (!clear || tall) { cx = o.Console.Cx; cy = i.SafeTop + h - (tall ? 34 : 16) - t / 2; }
            o.Tap = new Box(cx - t / 2, cy - t / 2, t, t);
        }
    }
}
