// Whether the guest's went where the host's word says: AutoTest/WordPlaces.cs. The places are those of recordings.
using System;
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class WordPlacesTests
    {
        private const int Knight = 16692;
        private const float Beside = 3f;
        private static readonly (float X, float Y)[] Host = { (0.5f, 38.46f), (0.89f, 39.14f), (1.67f, 38.9f) };
        private static readonly (float X, float Y)[] Late = { (1.61f, 38.46f), (2.4f, 39.14f), (3.18f, 38.9f) }; // after a picture of 82 ms

        private static string Report(string how, params (float X, float Y)[] places) =>
            "cast 1.90 " + string.Join(" ", places.Select(at => WordPlaces.Say(how, Knight, at.X, at.Y)));
        private static (float, float)[] Moved((float X, float Y)[] from, float by) => from.Select(at => (at.X + by, at.Y)).ToArray();
        private static string? Wrong(string guest) => WordPlaces.Wrong(Report(WordPlaces.Met, Host), guest, Knight, Beside);

        // arcana-meets-1 2026-12-29_15-06-26: moved by 1.89, 1.49 and 1.49 units, each to where the word said.
        [Test]
        private static void ArrowsThatBeganFurtherOnArePutWhereTheWordSays() =>
            T.Equal(null, Wrong(Report(WordPlaces.Met, Late) + " " + Report(WordPlaces.Put, Moved(Host, Beside))), "each at the host's place and three units");

        [Test]
        private static void OnesThatBeganWhereTheHostsDidAreToo() =>
            T.Equal(null, Wrong(Report(WordPlaces.Met, Host) + " " + Report(WordPlaces.Put, Moved(Host, Beside))), "without a slow picture");

        [Test]
        private static void WhatWentElsewhereOrStayedIsAFault()
        {
            string late = Report(WordPlaces.Met, Late);
            T.Check(Wrong(late + " " + Report(WordPlaces.Put, Moved(Late, Beside)))!.Contains("units from the place"), "three units on from its own place is wrong now");
            T.Check(Wrong(late + " " + Report(WordPlaces.Put, Host))!.Contains("units from the place"), "the host's own place, which the word did not name");
            T.Check(Wrong(late + " " + Report(WordPlaces.Put, (3.5f, 38.46f), (3.89f, 39.14f), (6.2f, 38.9f)))!.Contains("units from the place"), "one of three");
            T.Equal("the guest's stayed where it had met its target", Wrong(Report(WordPlaces.Met, Host)), "never moved");
            T.Equal("the guest's stayed where it had met its target", Wrong(Report(WordPlaces.Met, Host) + " put:7:3.50,38.46"), "that was at somebody else");
        }

        // The step then tries once more (its words end like this), and fails if it finds nothing to test again.
        [Test]
        private static void OneThatHadMetItThereAlreadyTestsNothing()
        {
            T.Check(Wrong(Report(WordPlaces.Met, (3.4f, 38.46f)))!.EndsWith("so nothing is tested", StringComparison.Ordinal), "no need to move it");
            T.Check(WordPlaces.Wrong("cast 1.90", Report(WordPlaces.Met, Host), Knight, Beside)!.EndsWith("so nothing is tested", StringComparison.Ordinal), "nobody on the host");
        }
    }
}
