using System;
using Overwound.Core;
using NUnit.Framework;

namespace Overwound.Tests
{
    public class LayoutTests
    {
        [TestCase(402, 874, LayoutClass.Compact), TestCase(375, 667, LayoutClass.Compact), TestCase(744, 1133, LayoutClass.Regular)]
        [TestCase(1376, 1032, LayoutClass.Wide), TestCase(874, 402, LayoutClass.Wide), TestCase(300, 700, LayoutClass.Mini)]
        public void ClassFollowsTheWindow(float w, float h, LayoutClass c) => Assert.AreEqual(c, LayoutSolver.Classify(w, h));

        [Test]
        public void NothingOverlapsInAnyWindow()
        {
            for (int w = 280; w <= 1440; w += 12)
                for (int h = 320; h <= 1440; h += 12)
                    for (int flags = 0; flags < 24; flags++)
                    {
                        var i = new LayoutInput
                        {
                            Width = w, Height = h, SafeTop = 24, SafeBottom = 20, DrawerHeight = -1, Detent = (Detent)(flags % 3), TextScale = 1,
                            ShowWaterfall = (flags & 4) != 0, ShowConsole = true, ShowMeter = true, LeftHanded = flags >= 12,
                        };
                        Layout o = LayoutSolver.Solve(i);
                        string at = $"{w}x{h} {o.Class} {i.Detent}";
                        Assert.GreaterOrEqual(o.Tap.W, 44, at);
                        Assert.That(o.Tap.X >= 0 && o.Tap.Right <= w && o.Tap.Bottom <= h, at + " tap outside");
                        if (o.Dial.W > 0)
                        {
                            Assert.That(o.Dial.X >= 0 && o.Dial.Right <= w + .01f, at + " dial outside");
                            Assert.IsFalse(o.Dial.Overlaps(o.Hud), at + " dial/hud");
                            if (i.Detent != Detent.Full) Assert.IsFalse(o.Dial.Overlaps(o.Console), at + " dial/console");
                            if (o.Waterfall.W > 0) Assert.IsFalse(o.Dial.Overlaps(o.Waterfall), at + " dial/waterfall");
                        }
                        if (o.ConsoleIsPanel) Assert.IsFalse(o.Tap.Overlaps(o.Shelf) || o.Tap.Overlaps(o.Waterfall) || Math.Sqrt((o.Tap.Cx - o.Dial.Cx) * (o.Tap.Cx - o.Dial.Cx) + (o.Tap.Cy - o.Dial.Cy) * (o.Tap.Cy - o.Dial.Cy)) < (o.Tap.W + o.Dial.W) / 2, at + " tap over the stage");
                        if (o.Waterfall.W > 0) Assert.GreaterOrEqual(o.Waterfall.H, 80, at);
                    }
        }

        [Test]
        public void CommonDevicesGetALargeDial()
        {
            Layout phone = LayoutSolver.Solve(new LayoutInput { Width = 402, Height = 874, SafeTop = 62, SafeBottom = 34, DrawerHeight = -1, Detent = Detent.Half, ShowWaterfall = true, ShowConsole = true });
            Assert.GreaterOrEqual(phone.Dial.W, 320); Assert.Greater(phone.Waterfall.H, 80);
            Layout pad = LayoutSolver.Solve(new LayoutInput { Width = 1376, Height = 1032, SafeTop = 24, SafeBottom = 20, DrawerHeight = -1, Detent = Detent.Half, ShowWaterfall = true, ShowConsole = true });
            Assert.GreaterOrEqual(pad.Dial.W, 560); Assert.Greater(pad.Waterfall.H, 180);
            foreach (var (w, h) in new[] { (744, 1133), (820, 1180), (834, 1194), (834, 1210), (1024, 1366), (1032, 1376) })
                foreach (int top in new[] { 0, 24 })
                {
                    Layout tall = LayoutSolver.Solve(new LayoutInput { Width = w, Height = h, SafeTop = top, SafeBottom = 20, DrawerHeight = -1, Detent = Detent.Half, ShowWaterfall = true, ShowConsole = true });
                    Assert.Greater(tall.Waterfall.H, 80, $"{w}x{h} has no waterfall"); Assert.GreaterOrEqual(tall.Dial.W, 400, $"{w}x{h} dial");
                }
        }
    }
}
