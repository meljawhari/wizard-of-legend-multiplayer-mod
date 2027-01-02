// What the test clear-view* reads from its pictures of one copy: ring, sign and body.
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class EdgeCountTests
    {
        private static readonly EdgeCount.Dot None = new EdgeCount.Dot(0, 0, 0, 0), Orange = new EdgeCount.Dot(255, 128, 20, 242);

        private static EdgeCount.Dot[] Row(params EdgeCount.Dot[] dots) => dots;

        // clear-view-versus-who 2027-01-02: the ring over a minion, lit by the scene, was for 36 of 50 pixels in another colour.
        [Test]
        private static void ARingInAnotherColourIsNoBody()
        {
            var tinted = new EdgeCount.Dot(255, 40, 10, 242);
            var counted = EdgeCount.Of(Row(Orange, tinted, tinted, None), Row(Orange, tinted, tinted, None), Row(None, None, None, None), false, Orange);
            T.Equal(3, counted.Ring, "ring");
            T.Equal(2, counted.Off, "of it in another colour");
            T.Equal(0, counted.Body, "body");
        }

        // Also a body in the ring's own colour, which the colour alone would take for ring.
        [Test]
        private static void WhatIsThereWithoutTheRingsIsTheBody()
        {
            var grey = new EdgeCount.Dot(90, 90, 90, 255);
            var black = new EdgeCount.Dot(0, 0, 0, 255);
            var counted = EdgeCount.Of(Row(Orange, grey, Orange, black), Row(Orange, grey, Orange, black), Row(None, grey, Orange, black), false, Orange);
            T.Equal(1, counted.Ring, "ring");
            T.Equal(3, counted.Body, "body");
        }

        [Test]
        private static void TheInnerRingIsTheSignIfThereIsOne()
        {
            var cyan = new EdgeCount.Dot(0, 255, 255, 255);
            var full = Row(Orange, cyan, cyan);
            // without its colour a pixel of the inner ring is gone, or has the outer one's
            var noInner = Row(Orange, None, Orange);
            var counted = EdgeCount.Of(full, noInner, Row(None, None, None), true, Orange);
            T.Equal(1, counted.Ring, "ring");
            T.Equal(2, counted.Sign, "sign");
            counted = EdgeCount.Of(full, noInner, Row(None, None, None), false, Orange);
            T.Equal(3, counted.Ring, "with no sign all of it is ring");
        }

        [Test]
        private static void ARingTooDarkToBeSeenIsNotCounted()
        {
            var dark = new EdgeCount.Dot(10, 5, 1, 242);
            var counted = EdgeCount.Of(Row(dark, None), Row(dark, None), Row(None, None), false, Orange);
            T.Equal(0, counted.Ring, "ring");
            T.Equal(0, counted.Body, "body");
        }
    }
}
