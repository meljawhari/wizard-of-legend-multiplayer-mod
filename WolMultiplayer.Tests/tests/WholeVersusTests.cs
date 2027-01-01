// VersusRound.cs and the match-end part of NetManager.cs and PluginPump.cs (see WholeSessionTests).
using System.Linq;
using System.Reflection;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class WholeVersusTests
    {
        private const string Won = " <pvp-winner>";

        private static PvpController Arena(params int[] wins)
        {
            var arena = new PvpController { playerWinCounts = wins, numberOfPlayers = wins.Count(w => w >= 0) };
            PvpMatchEnd.Controller = arena;
            UnityEngine.Object.InScene.Add(arena);
            return arena;
        }

        // ISSUES 68: the game only knows "Player 1" and "Player 2".
        [Test]
        private static void TheWinnerIsAnnouncedByName()
        {
            Session.Clear();
            for (int winner = 0; winner < 4; winner++)
            {
                var wins = new[] { 1, 2, 0, 2 };
                wins[winner] = 3;
                Arena(wins);
                T.Equal("Name" + winner + Won, VersusRound.ResultText((winner == 0 ? "<playerName-0>" : "<playerName-1>") + Won),
                        "slot " + winner);
            }
            Arena(2, 2, 1);
            T.Equal("<playerName-1>" + Won, VersusRound.ResultText("<playerName-1>" + Won), "nobody has won yet");
            T.Equal("<pvp-double>", VersusRound.ResultText("<pvp-double>"), "a draw stays a draw");
            T.Equal("<pvp-victory>", VersusRound.ResultText("<pvp-victory>"), "other texts stay");
            Session.Clear();
        }

        // ISSUES 72: players in slots 0 and 2. The game goes through the wins up to the number of players.
        [Test]
        private static void EverySlotCountsWhileTheGameLooksForAWinner()
        {
            Session.Clear();
            var arena = Arena(0, 0, 3);
            arena.numberOfPlayers = 2;
            var around = new object[] { 0 };
            EverySlot("Count").Invoke(null, around);
            T.Equal(3, arena.numberOfPlayers, "all three slots are looked at");
            EverySlot("Restore").Invoke(null, around);
            T.Equal(2, arena.numberOfPlayers, "two players again");
            Session.Clear();
        }

        private static MethodInfo Hidden(string name) =>
            typeof(VersusRound).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!;

        private static MethodInfo EverySlot(string name) =>
            typeof(VersusRound).GetNestedType("EverySlot", BindingFlags.NonPublic)!.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!;

        // ISSUES 105
        [Test]
        private static void OnlyTheWinnersAnswerToThisQuestionCounts()
        {
            Session.Clear();
            int port = Session.Host();
            using var one = Peer.Joining(port, 51);
            using var two = Peer.Joining(port, 52);
            var arena = Arena(0, 0, 0);
            Session.Frame();

            void Answer(Peer who, byte choice)
            {
                int before = who.Count(MsgType.Pong);
                who.Send(MsgType.PvpChoice, choice);
                who.Send(MsgType.Ping, new byte[8]); // answered at once, so the choice has been read by then
                Session.Until(() => who.Count(MsgType.Pong) > before, "the host reading it");
                Session.Frame();
            }

            Answer(two, 1);
            T.Check(NetManager.PendingPvpChoice == null, "too early: no match has been won");
            arena.playerWinCounts = new[] { 0, 0, 3 };
            arena.matchOver = true;
            Session.Frame();
            Answer(one, 1);
            T.Check(NetManager.PendingPvpChoice == null, "not theirs to decide");
            Answer(two, 0);
            T.Equal(0, NetManager.PendingPvpChoice ?? -1, "the winner's answer");
            Session.Until(() => one.Count(MsgType.PvpChoice) == 1, "the other guest hearing it");

            arena.playerWinCounts = new[] { 0, 0, 0 };
            arena.matchOver = false;
            Session.Frame();
            T.Check(NetManager.PendingPvpChoice == null, "gone with the question it answered");
            Session.Clear();
        }

        // ISSUES 96: whoever comes back in the middle of a match.
        [Test]
        private static void AJoinerIsShownTheScoreSoFar()
        {
            Session.Clear();
            using var host = Peer.Joined();
            host.Send(MsgType.PvpReset, new VersusNews { Kind = VersusNewsKind.Score, Wins = new[] { 1, 0, 2 } }.Write());
            // A round ends while this guest's arena is still loading.
            host.Send(MsgType.PvpReset, new VersusNews { Kind = VersusNewsKind.Result, Winner = 0, Wins = new[] { 2, 0, 2 } }.Write());
            host.Send(MsgType.Ping, new byte[8]);
            Session.Until(() => host.Count(MsgType.Pong) > 0, "both being read");
            Session.Frame();
            var arena = Arena(0, 0);
            GameController.playerScripts = new[] { new Player(), new Player(), null!, null! };
            Session.Frame();
            T.Equal(0, arena.Did.Count, "a token waits for the colour of its wizard");
            GameController.playerScripts[2] = new Player();
            Session.Until(() => arena.Did.Count > 0, "the tokens");
            T.Equal("token 0/1,token 0/2,token 2/1,token 2/2", string.Join(",", arena.Did), "each in its place");
            T.Equal("2,0,2", string.Join(",", arena.playerWinCounts), "wins");
            Session.Frame();
            T.Equal(4, arena.Did.Count, "only once");
            Session.Clear();
        }

        // Whoever got the place of one who had left had that one's wins too, and with one more the match.
        [Test]
        private static void WhoGetsAFreedPlaceBeginsAtZero()
        {
            Session.Clear();
            using var host = Peer.Joined();
            void Hear(VersusNews news)
            {
                int before = host.Count(MsgType.Pong);
                host.Send(MsgType.PvpReset, news.Write());
                host.Send(MsgType.Ping, new byte[8]);
                Session.Until(() => host.Count(MsgType.Pong) > before, "the news being read");
                Session.Frame();
            }
            var arena = Arena(1, 0, 2);
            arena.matchInProgress = arena.matchOver = true;
            Hear(new VersusNews { Kind = VersusNewsKind.Freed, Slot = 2 });
            T.Equal("1,0,2", string.Join(",", arena.playerWinCounts), "a result is being shown");
            arena.matchOver = false;
            Session.Frame();
            T.Equal("1,0,0", string.Join(",", arena.playerWinCounts), "then");
            T.Equal("no tokens 2", string.Join(",", arena.Did), "its tokens go with them");

            // Its arena is still loading: the score came first, with the wins of the one before.
            PvpMatchEnd.Controller = null;
            Hear(new VersusNews { Kind = VersusNewsKind.Score, Wins = new[] { 1, 0, 2 } });
            Hear(new VersusNews { Kind = VersusNewsKind.Freed, Slot = 2 });
            arena = Arena(0, 0, 0);
            GameController.playerScripts = new[] { new Player(), new Player(), new Player(), null! };
            Session.Until(() => arena.Did.Count > 0, "the tokens");
            T.Equal("1,0,0", string.Join(",", arena.playerWinCounts), "who joins hears of no win");
            Session.Clear();
        }

        // The host's result and its reset come together after a break: the round counts, though it was never shown.
        [Test]
        private static void AResultThatNobodySawHangsItsToken()
        {
            Session.Clear();
            using var host = Peer.Joined();
            var arena = Arena(0, 1);
            arena.playersReady = true;
            GameController.playerScripts = new[] { new Player(), new Player { playerID = 1 }, null!, null! };
            GameController.activePlayers = new[] { GameController.playerScripts[0], GameController.playerScripts[1] };
            host.Send(MsgType.PvpReset, new VersusNews { Kind = VersusNewsKind.Result, Winner = 0, Wins = new[] { 1, 1 } }.Write());
            host.Send(MsgType.PvpReset, new VersusNews { Kind = VersusNewsKind.NextRound, LastState = 5 }.Write());
            host.Send(MsgType.Ping, new byte[8]);
            Session.Until(() => host.Count(MsgType.Pong) > 0, "both being read");
            Session.Until(() => arena.Did.Contains("reset"), "the reset");
            T.Equal("stop,token 0/1,reset", string.Join(",", arena.Did), "stopped, the win hung up, reset");
            T.Equal("1,1", string.Join(",", arena.playerWinCounts), "wins");
            Session.Clear();
        }

        // The guest showed the result late, and the host's arena is reset already. What is left of it comes at once.
        [Test]
        private static void ACutResultStillHasItsTokenAndSound()
        {
            FieldInfo Of(string name) => typeof(VersusRound).GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!;
            object? stepBefore = Of("MatchStep").GetValue(null);
            Of("MatchStep").SetValue(null, typeof(CutMatch).GetField("Step"));
            try
            {
                foreach (var (what, step, winner, did, sound) in new[]
                {
                    ("before its token", 3, 1, "token 1/1", true), ("a draw", 3, VersusNews.Draw, "", true),
                    ("its token hangs already", 4, 1, "", false), ("over", -1, 1, "", false),
                })
                {
                    var arena = Arena(0, 1);
                    SoundManager.Played.Clear();
                    Of("_match").SetValue(null, new CutMatch { Step = step });
                    Of("_tokenOf").SetValue(null, winner);
                    for (int twice = 0; twice < 2; twice++) Hidden("HangCutToken").Invoke(null, new object[] { arena });
                    T.Equal(did, string.Join(",", arena.Did), what);
                    T.Equal(sound ? "SwordDraw" : "", string.Join(",", SoundManager.Played), what + ": sound");
                }
            }
            finally { Of("MatchStep").SetValue(null, stepBefore); }
        }

        private sealed class CutMatch { public int Step; }

        // Who joins in the middle of a round is in it at once: nothing of the game's own beginning.
        [Test]
        private static void AJoinerIsInTheRoundThatRuns()
        {
            foreach (var (what, agoMs, over, plays, did) in new[]
            {
                ("in the fight", 20000, false, false, "invulnerable False,air buffs"), ("in the countdown", 1000, false, false, "countdown,air buffs"),
                ("the result is shown", 2000, true, false, "invulnerable False,air buffs"), ("with a wizard", 20000, false, true, "invulnerable False,air buffs"),
            })
            {
                Session.Clear();
                GameUI.noticeText = "";
                using var host = Peer.Joined();
                Tell(host, new VersusNews
                {
                    Kind = VersusNewsKind.Running, HostMs = HostNow - agoMs, Round = 3, Over = over, Plays = plays, Wizards = 5
                });
                var arena = Arena(0, 0);
                arena.applyAirRoomBuffs = true;
                GameController.playerScripts = new[] { new Player(), null!, null!, null! };
                Session.Frame();
                T.Check(arena.playersReady && arena.matchInProgress && arena.matchOver == over, what + ": in the round");
                T.Equal(3, arena.roundCounter, what + ": its number");
                T.Check(!arena.Did.Contains("air buffs"), what + ": one wizard is still to come");
                GameController.playerScripts[2] = new Player { playerID = 2 };
                Session.Until(() => arena.Did.Contains("air buffs"), "the buffs of the arena");
                T.Equal(did, string.Join(",", arena.Did), what);
                if (!plays) Session.Until(() => GameUI.noticeText == VersusRound.WatchText, "being told");
                else T.Check(GameUI.noticeText == "", what + ": not told to watch");

                Tell(host, new VersusNews { Kind = VersusNewsKind.NextRound, LastState = 9 });
                Session.Until(() => arena.Did.Contains("reset"), "the next round");
                T.Check(GameUI.noticeText == "", what + ": it plays now");
            }
            Session.Clear();
        }

        // The round began for the others while this guest's level was loading, and here nothing begins by itself.
        [Test]
        private static void ALateArrivalFollowsIntoTheRound()
        {
            Session.Clear();
            using var host = Peer.Joined();
            Tell(host, new VersusNews { Kind = VersusNewsKind.Begin, HostMs = HostNow - 5000, Round = 1 });
            var arena = Arena(0, 0);
            GameController.playerScripts = new[] { new Player(), new Player { playerID = 1 }, null!, null! };
            Session.Frame();
            T.Check(!arena.playersReady, "its own countdown is given a moment");
            Session.Until(() => arena.playersReady, "the round");
            T.Equal("invulnerable False", string.Join(",", arena.Did), "without a countdown");

            // The host goes elsewhere in the middle of the match: the next arena knows nothing of it.
            var next = Arena(0, 0);
            Session.Frame();
            Session.Frame();
            T.Check(!next.playersReady && next.Did.Count == 0, "another arena");
            Session.Clear();
        }

        // What the host tells, and to whom.
        [Test]
        private static void TheHostTellsAJoinerOfTheRound()
        {
            Session.Clear();
            int port = Session.Host();
            var arena = Arena(1, 0);
            arena.playersReady = true;
            arena.roundCounter = 2;
            GameController.playerScripts = new[] { new Player(), null!, new Player { playerID = 2 }, null! };
            Session.Frame();
            using var one = Peer.Joining(port, 51);
            Hidden("TellRound").Invoke(null, new object[] { 1 });
            Session.Until(() => one.Count(MsgType.PvpReset) > 0, "the news");
            var news = VersusNews.Read(one[MsgType.PvpReset]);
            T.Check(news.Kind == VersusNewsKind.Running && news.Round == 2 && !news.Over && !news.Plays, "round 2, to watch");
            T.Equal(5, (int)news.Wizards, "the wizards in it");

            arena.playersReady = false;
            int before = one.Count(MsgType.PvpReset);
            Hidden("TellRound").Invoke(null, new object[] { 1 });
            Session.Frame();
            T.Equal(before, one.Count(MsgType.PvpReset), "between two rounds there is nothing to tell");
            Session.Clear();
        }

        private static int HostNow => (int)NetManager.LocalClockMs + NetManager.HostClockOffsetMs;

        private static void Tell(Peer host, VersusNews news)
        {
            int before = host.Count(MsgType.Pong);
            host.Send(MsgType.PvpReset, news.Write());
            host.Send(MsgType.Ping, new byte[8]);
            Session.Until(() => host.Count(MsgType.Pong) > before, "the news being read");
            Session.Frame();
        }

        [Test]
        private static void ARematchForgetsTheScoreOfTheJoiner()
        {
            Session.Clear();
            using var host = Peer.Joined();
            host.Send(MsgType.PvpReset, new VersusNews { Kind = VersusNewsKind.Score, Wins = new[] { 1, 0 } }.Write());
            host.Send(MsgType.PvpReset, new VersusNews { Kind = VersusNewsKind.Rematch }.Write());
            host.Send(MsgType.Ping, new byte[8]);
            Session.Until(() => host.Count(MsgType.Pong) > 0, "both being read");
            Session.Frame();
            var arena = Arena(0, 0);
            GameController.playerScripts = new[] { new Player(), new Player(), null!, null! };
            Session.Frame();
            T.Equal("0,0", string.Join(",", arena.playerWinCounts), "wins");
            Session.Clear();
        }

        // ISSUES 292: the host has decided while the guest's game still asks.
        [Test]
        private static void ARematchEndsTheGuestsOwnQuestion()
        {
            Session.Clear();
            using var host = Peer.Joined();
            var arena = Arena(3, 0);
            arena.matchInProgress = arena.matchOver = true;
            host.Send(MsgType.PvpReset, new VersusNews { Kind = VersusNewsKind.Rematch, LastState = 77 }.Write());
            Session.Until(() => arena.Did.Contains("reset all"), "the reset");
            T.Equal("stop,reset all", string.Join(",", arena.Did), "its own question is stopped first");
            T.Check(!arena.matchInProgress, "no match is running");
            T.Equal(77, (int)PlayerStateSync.Ignored.Single(), "wizards of the match before are not brought back");
            Session.Clear();
        }
    }
}
