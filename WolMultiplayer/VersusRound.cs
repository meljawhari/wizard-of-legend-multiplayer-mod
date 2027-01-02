using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // What the vanilla versus round is doing, and who may do what in it.
    [ModFeature]
    internal static class VersusRound
    {
        private static readonly FieldInfo Ready = AccessTools.Field(typeof(PvpController), "playersReady");
        private static readonly FieldInfo Begun = AccessTools.Field(typeof(PvpController), "matchInProgress");
        private static readonly FieldInfo Finished = AccessTools.Field(typeof(PvpController), "matchOver");
        private static readonly FieldInfo Wins = AccessTools.Field(typeof(PvpController), "playerWinCounts");
        private static readonly FieldInfo Rounds = AccessTools.Field(typeof(PvpController), "maxRoundCount");
        private static readonly FieldInfo PlayerCount = AccessTools.Field(typeof(PvpController), "numberOfPlayers");
        private static readonly FieldInfo RoundNumber = AccessTools.Field(typeof(PvpController), "roundCounter");

        // Slots that had a player when the running round began.
        private static readonly bool[] _inRound = new bool[NetManager.MaxSlots];

        // From the bell until the arena is reset.
        internal static bool Live => PvpMatchEnd.Controller != null && (bool)Ready.GetValue(PvpMatchEnd.Controller);

        // Decided: the victory text, the token and, after the last round, the rematch question.
        internal static bool Over => PvpMatchEnd.Controller != null && (bool)Finished.GetValue(PvpMatchEnd.Controller);

        // Between two rounds, until the new wizards stand at their start positions. They are created one a
        // frame in the middle of the arena and moved when all are there. Before a rematch they are moved only
        // when all stand still too: whoever walks at once must not hold up the stream for long.
        internal static bool Placing => PvpMatchEnd.Controller != null && !Live
            && ((bool)Begun.GetValue(PvpMatchEnd.Controller) || Time.unscaledTime < _rematchPlacedBy);

        private const float RematchPlacingSec = 0.3f; // seen: 0.02 s
        private static float _rematchPlacedBy;        // unscaled time

        // Host: the arena is emptied for a rematch.
        internal static void RematchBegins() => _rematchPlacedBy = Time.unscaledTime + RematchPlacingSec;

        // Host: a player who joins while a round runs gets a wizard for the next one.
        internal static bool MaySpawn(int slot) => !Live || _inRound[slot];

        // Host: whoever leaves is out of the running round, also when they are back at once.
        internal static void Leave(int slot) => _inRound[slot] = false;

        // Whose wins are to go, since the one who had them is not coming back. Not while a result is being shown: the winner of a match can have left, and the question
        // of the rematch asks who won. On a guest the result may still be on its way to the screen, with the wins from before.
        private static readonly bool[] _freed = new bool[NetManager.MaxSlots];

        /// <summary>Host: the next one in this place begins at zero.</summary>
        internal static void PlaceFreed(int slot) => _freed[slot] = PvpMatchEnd.Controller != null;

        private static void EmptyFreed()
        {
            PvpController? ctrl = PvpMatchEnd.Controller;
            for (int slot = 1; slot < _freed.Length; slot++)
            {
                if (!_freed[slot] || ctrl != null && (Over || _follower.Result != null)) continue;
                _freed[slot] = false;
                if (_score != null && slot < _score.Length) _score[slot] = 0;
                if (ctrl == null) continue;
                if (Wins.GetValue(ctrl) is int[] wins && slot < wins.Length && wins[slot] > 0)
                {
                    wins[slot] = 0;
                    PvpWinTokenWidenPatch.TakeOff(ctrl, slot);
                    Plugin.Log.LogInfo($"[Pvp] slot {slot} is free: its wins are gone");
                }
                if (NetManager.IsHost) NetManager.SendMsg(MsgType.PvpReset, new VersusNews { Kind = VersusNewsKind.Freed, Slot = (byte)slot }.Write());
            }
        }

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            Pump.Add(145, "versus round", () => NoteWhoIsIn());
            Pump.Add(655, "versus decision", Decide);
            WorldReplay.Served += (connId, slot) => { TellScore(slot); TellRound(slot); };
        }

        private static void Decide()
        {
            _countdown.Advance(Time.unscaledTime, Time.timeScale == 0f);
            WatchDecision();
            FollowHost();
            EmptyFreed();
        }

        private static void OnSceneLoaded(string scene) => _follower.Clear();

        private static readonly AccessTools.FieldRef<PvpController, Player?> StoodThere = AccessTools.FieldRefAccess<PvpController, Player?>("playerCheck");

        // An arena that went with its scene, and the result that was being shown in it: that one's token is not to be hung up in the next.
        private static void ForgetGone()
        {
            if (PvpMatchEnd.Controller != null) // Unity's null
            {
                // The result of a round names its winner, and the arena who stood on its floor last: it writes that and reads it right after, in OnTriggerStay2D and OnTriggerExit2D.
                if (_match != null && GoneThings.IsGone(_match)) _match = null;
                if (_counting != null && GoneThings.IsGone(_counting)) _counting = null;
                ref var stood = ref StoodThere(PvpMatchEnd.Controller);
                if (stood == null) stood = null;
                return;
            }
            PvpMatchEnd.Controller = null;
            _match = _counting = null;
        }

        private static void OnSessionEnd()
        {
            _follower.Clear();
            ForgetBegun();
            _score = null;
            Array.Clear(_freed, 0, _freed.Length);
            _match = _counting = null;
        }

        private static void NoteWhoIsIn()
        {
            bool live = Live;
            for (int slot = 1; slot < NetManager.MaxSlots; slot++)
                _inRound[slot] = NetManager.IsSlotConnected(slot) && (!live || _inRound[slot]);
        }

        // Rematch or exit is the winner's choice, or the host's: the host must be able to go on when
        // the winner is not at the keyboard. A choice that arrives while no match has been
        // won must not wait for the next question and answer that one.
        private static void WatchDecision()
        {
            int winner = Over ? MatchWinner() : -1;
            if (winner < 0) NetManager.ConsumePvpChoice();
            NetManager.PvpDeciders =
                winner <= 0 ? 0                                     // nobody yet, or the host
                : NetManager.IsSlotConnected(winner) ? 1 << winner
                : ~0;                                               // the winner left: any guest
        }

        // As in PvpController.MatchOver.
        private static int MatchWinner()
        {
            var wins = (int[]?)Wins.GetValue(PvpMatchEnd.Controller);
            if (wins == null) return -1;
            int needed = (int)((int)Rounds.GetValue(PvpMatchEnd.Controller) * 0.5f + 1f);
            return Array.FindIndex(wins, count => count >= needed);
        }

        private static void Patch(Harmony h)
        {
            Type matchOver = AccessTools.FirstInner(typeof(PvpController), t => t.Name.StartsWith("<MatchOver>"))
                             ?? throw new MissingMemberException("PvpController", "MatchOver");
            MatchStep = AccessTools.Field(matchOver, "$PC") ?? throw new MissingFieldException("MatchOver", "$PC");
            RoundWinner = AccessTools.Field(matchOver, "<winner>__0") ?? throw new MissingFieldException("MatchOver", "winner");
            h.Patch(AccessTools.Method(matchOver, "MoveNext"), prefix: new HarmonyMethod(typeof(VersusRound), nameof(BeforeStep)),
                                                               postfix: new HarmonyMethod(typeof(VersusRound), nameof(AfterStep)));

            Type startBattle = AccessTools.FirstInner(typeof(PvpController), t => t.Name.StartsWith("<StartBattle>"))
                               ?? throw new MissingMemberException("PvpController", "StartBattle");
            CountStep = AccessTools.Field(startBattle, "$PC") ?? throw new MissingFieldException("StartBattle", "$PC");
            CountWait = AccessTools.Field(startBattle, "$current") ?? throw new MissingFieldException("StartBattle", "$current");
            h.Patch(AccessTools.Method(startBattle, "MoveNext"), prefix: new HarmonyMethod(typeof(VersusRound), nameof(BeforeCount)),
                                                                 postfix: new HarmonyMethod(typeof(VersusRound), nameof(AfterCount)));

            foreach (MethodInfo method in new[]
                     {
                         AccessTools.Method(matchOver, "MoveNext"),
                         AccessTools.Method(typeof(PvpController), "ResetStage"),
                     })
                h.Patch(method, prefix: new HarmonyMethod(typeof(EverySlot), nameof(EverySlot.Count)),
                                finalizer: new HarmonyMethod(typeof(EverySlot), nameof(EverySlot.Restore)));
        }

        // Both methods read or clear the wins of slot 0 up to the number of players. With players in
        // slots 0 and 2 that leaves out slot 2, who could never win a match.
        // A class of its own, because BeforeStep keeps a __state on the same method: see PatchGuard.
        private static class EverySlot
        {
            internal static void Count(out int __state)
            {
                __state = 0;
                PvpController? ctrl = PvpMatchEnd.Controller;
                if (ctrl == null || !(Wins.GetValue(ctrl) is int[] wins)) return;
                __state = (int)PlayerCount.GetValue(ctrl);
                PlayerCount.SetValue(ctrl, wins.Length);
            }

            internal static void Restore(int __state)
            {
                if (__state > 0 && PvpMatchEnd.Controller != null) PlayerCount.SetValue(PvpMatchEnd.Controller, __state);
            }
        }

        // -- The result of a round is the host's ----------------------------------------------------------
        // A guest once emptied its arena 40 ms before the host did. The host's last news, with the bodies of the
        // old round, killed its new wizards, and its game gave the round, and the match, to the one left standing.
        // So a guest ends a round only when the host says so, with the host's winner and score, and
        // resets its arena only after the host has.

        private static readonly RoundFollower _follower = new RoundFollower();
        private static FieldInfo MatchStep = null!, RoundWinner = null!;
        private static VersusNews? _showing; // guest: while its game works out the result by itself

#if DEBUG
        internal static Action<int>? RoundDecided; // slot of the winner, or VersusNews.Draw
#endif

        private static object? _match;        // guest: the result that its game is showing
        private static int _tokenOf;          // the winner in it

        private static bool Following => NetManager.IsConnected && !NetManager.IsHost;

        // Guest: is it time to end the running round?
        internal static bool EndDue => _follower.EndDue(AsDecided(), Time.unscaledTime);

        // Guest: may its game empty the arena for the next round? If not, FollowHost does it later.
        internal static bool MayReset() => _follower.MayReset();

        internal static void GuestReceive(VersusNews news)
        {
            if (news.Kind == VersusNewsKind.Freed) { _freed[news.Slot] = true; return; }
            if (news.Kind == VersusNewsKind.Score) _score = news.Wins;
            else if (news.Kind == VersusNewsKind.Rematch) _score = null;
            if (news.Kind == VersusNewsKind.Begin || news.Kind == VersusNewsKind.Running)
            {
                _begun = news;
                _countdown.HostBegan(BegunAgo);
                _round = news.Round;
                _begunIn = LoadingScreen.loading || NetManager.PendingSceneName != null ? null : PvpMatchEnd.Controller;
                if (_begunIn == null) _begunIn = null; // Unity's null: an arena that is gone
                _missingSince = -1f;
                return;
            }
            if (news.Kind == VersusNewsKind.Rematch || news.Kind == VersusNewsKind.NextRound) ForgetBegun();
            if (PvpMatchEnd.Controller == null)
            {
                // Its level is still loading.
                if (news.Kind == VersusNewsKind.Result) _score = news.Wins;
                return;
            }
            if (news.Kind == VersusNewsKind.Score) return; // ShowScore
            if (news.Kind == VersusNewsKind.Result) _follower.HearResult(news, Time.unscaledTime);
            else
            {
                PlayerStateSync.IgnoreUpTo(news.LastState);
                if (news.Kind == VersusNewsKind.NextRound) _follower.HearReset();
                else _follower.Clear();
            }
        }

        // -- Who joins in the middle of a match ----------------------------------------------------------
        // Its arena starts with no wins and no tokens. Every token is hung up as the game does it after a round.

        private const float WizardsSec = 5f; // a token has the colour of its wizard, who may have left

        private static int[]? _score;             // guest: of the host, not shown yet
        private static float _scoreFrom = -1f;    // unscaled time, since the arena stands here

        private static void TellScore(int slot)
        {
            if (PvpMatchEnd.Controller == null || !(Wins.GetValue(PvpMatchEnd.Controller) is int[] wins) || Array.TrueForAll(wins, n => n == 0)) return;
            NetManager.SendToSlot(slot, MsgType.PvpReset, new VersusNews { Kind = VersusNewsKind.Score, Wins = wins }.Write());
        }

        // -- ... while a round runs ----------------------------------------------------------------------
        // The game would show it a countdown of its own, as soon as all wizards happen to stand still, and hold them unhurtable until
        // then. So the host tells it of the round: it is in it at once, with the countdown only if the host's still runs. The same
        // goes for a guest whose level was still loading when the round began for the others.

        internal const string WatchText = "You are watching this round. You play from the next one.";
        private const float MissingSec = 1f; // the wizards and the own countdown come within a few frames of the host's word

        private static int _begunMs;              // host: the running round's countdown, by the clock of its world
        private static VersusNews? _begun;        // guest: the round that the host is in
        private static PvpController? _begunIn;   // in this arena, null = in the one that is still to be loaded
        private static float _missingSince = -1f; // unscaled time, since that round could run here and does not
        private static float _buffsBy = -1f;
        private static readonly WaitLine _watchLine = new WaitLine();
        private static bool _watching;

        /// <summary>This player came in the middle of a round and has no wizard in it.</summary>
        internal static bool JoinedToWatch => _watching;

        // By the clock of the host's world and not from the arrival: a message that was lost comes a good while later, and the countdown stands with the world.
        private static float BegunAgo => ((int)PauseSync.WorldMs - _begun!.HostMs) / 1000f;

        private static void TellRound(int slot)
        {
            if (!Live) return;
            byte wizards = 0;
            for (int other = 0; other < NetManager.MaxSlots; other++)
                if (GameController.playerScripts[other] != null) wizards |= (byte)(1 << other);
            NetManager.SendToSlot(slot, MsgType.PvpReset, new VersusNews
            {
                Kind = VersusNewsKind.Running, HostMs = _begunMs, Round = (byte)(int)RoundNumber.GetValue(PvpMatchEnd.Controller),
                Over = Over, Plays = MaySpawn(slot), Wizards = wizards
            }.Write());
        }

        private static void ForgetBegun()
        {
            _countdown.Clear();
            _begun = null;
            _begunIn = null;
            _buffsBy = -1f;
            _watching = false;
            _watchLine.Over();
            if (GameUI.noticeText == WatchText) GameUI.noticeText = string.Empty;
        }

        private static void EnterRound(PvpController ctrl, float now)
        {
            if (_begun == null || NetManager.PendingSceneName != null) return;
            // A joiner has no other arena, and is in the round before its game looks for wizards that stand still, behind the loading screen.
            bool joined = _begun.Kind == VersusNewsKind.Running;
            if (LoadingScreen.loading && !joined || !(Wins.GetValue(ctrl) is int[] wins) || wins.Length == 0) return; // PvpController.Start makes them
            if (_begunIn is null) _begunIn = ctrl; // "is": not Unity's null, which an arena that is gone is too
            if (!ReferenceEquals(_begunIn, ctrl)) { ForgetBegun(); return; } // the host left that arena in the middle of a match
            if (_buffsBy >= 0f) GiveRoomBuffs(ctrl, now);
            if (_watching && _watchLine.Due(now, GameUI.noticeText == WatchText)) GameUI.BroadcastNoticeMessage(WatchText, 600f); // until the reset
            if (Live) return;
            if (_missingSince < 0f) _missingSince = now;
            if (!joined && now - _missingSince < MissingSec) return;

            float ago = BegunAgo;
            bool counts = !_begun.Over && ago < RoundCountdown.LengthSec;
            Plugin.Log.LogInfo($"[Pvp] into round {_begun.Round}, which began {ago:F1} s ago{(_begun.Over ? " and is decided" : "")}, " +
                               $"{(joined && !_begun.Plays ? "watching" : "playing")}");
            RoundNumber.SetValue(ctrl, _begun.Round);
            Begun.SetValue(ctrl, true);
            Ready.SetValue(ctrl, true);
            Finished.SetValue(ctrl, _begun.Over);
            _buffsBy = now + WizardsSec;
            if (counts) ctrl.StartCoroutine((System.Collections.IEnumerator)Do(ctrl, "StartBattle"));
            else Do(ctrl, "TogglePlayerInvulnerable", false);
            _watching = joined && !_begun.Plays;
        }

        private static object Do(PvpController ctrl, string method, params object[] with) =>
            AccessTools.Method(typeof(PvpController), method).Invoke(ctrl, with);

        // As PvpController.Update gives them to all wizards when a round begins: faster ones in the air arena, for one.
        private static void GiveRoomBuffs(PvpController ctrl, float now)
        {
            for (int slot = 0; now < _buffsBy && slot < NetManager.MaxSlots; slot++)
                if ((_begun!.Wizards & 1 << slot) != 0 && GameController.playerScripts[slot] == null) return; // comes with the next states
            _buffsBy = -1f;
            foreach (string room in new[] { "Air", "Earth", "Fire" })
            {
                if (!(bool)AccessTools.Field(typeof(PvpController), "apply" + room + "RoomBuffs").GetValue(ctrl)) continue;
                Do(ctrl, "Apply" + room + "Buffs");
                return;
            }
        }

        private static void ShowScore(PvpController ctrl, float now, bool atOnce)
        {
            if (_score == null || LoadingScreen.loading || !(Wins.GetValue(ctrl) is int[] wins)) { _scoreFrom = -1f; return; }
            if (_scoreFrom < 0f) _scoreFrom = now;
            Player[] wizards = GameController.playerScripts;
            for (int slot = 0; !atOnce && now - _scoreFrom < WizardsSec && slot < _score.Length; slot++)
                if (_score[slot] > 0 && (slot >= wizards.Length || wizards[slot] == null)) return;
            if (wins.Length < _score.Length)
            {
                Array.Resize(ref wins, _score.Length);
                Wins.SetValue(ctrl, wins);
            }
            for (int slot = 0; slot < _score.Length; slot++)
                while (wins[slot] < _score[slot])
                {
                    wins[slot]++; // its place in the row
                    PvpWinTokenWidenPatch.Hang(ctrl, slot);
                }
            Plugin.Log.LogInfo($"[Pvp] wins caught up with the host's: {string.Join("-", Array.ConvertAll(_score, n => n.ToString()))}");
            _score = null;
            _scoreFrom = -1f;
        }

        private static void FollowHost()
        {
            PvpController? ctrl = PvpMatchEnd.Controller;
            if (!(_begunIn is null) && _begunIn == null) ForgetBegun(); // its arena is gone, and the line with it
            if (ctrl == null || !Following) return;
            float now = Time.unscaledTime;
            ShowScore(ctrl, now, atOnce: false);
            EnterRound(ctrl, now);
            if (_follower.BellDue(Live, now))
            {
                Plugin.Log.LogInfo("[Pvp] the host's round is over and has not begun here");
                Begun.SetValue(ctrl, true);
                Ready.SetValue(ctrl, true);
            }
            bool late = !_follower.Waiting;
            bool due = _follower.ResetDue(Live, Over, now);
            if (due && late)
            {
                ctrl.StopAllCoroutines();
                HangCutToken(ctrl);
            }
            if (_follower.TakeMissed() is VersusNews missed)
            {
                _score = missed.Wins;
                ShowScore(ctrl, now, atOnce: true);
                Tell(missed.Winner, missed.Wins);
            }
            if (!due) return;
            PvpMatchEnd.RelayDrivenReset = true;
            try { AccessTools.Method(typeof(PvpController), "ResetStage").Invoke(ctrl, new object[] { false }); }
            finally { PvpMatchEnd.RelayDrivenReset = false; }
        }

        // The game hangs up the winner's token in its fourth step, two seconds before the end, with a sound that a draw has too.
        private static void HangCutToken(PvpController ctrl)
        {
            object? match = _match;
            _match = null;
            if (match == null || !((int)MatchStep.GetValue(match) is >= 1 and <= 3)) return;
            Plugin.Log.LogInfo("[Pvp] arena reset before the result was shown to its end: the host is further");
            SoundManager.PlayAudio("SwordDraw", 1f, false, -1f, -1f);
            if (_tokenOf >= 0) PvpWinTokenWidenPatch.Hang(ctrl, _tokenOf);
        }

        // -- The countdown ----------------------------------------------------------------------------------
        // The host tells from when on it counts. Everybody, the host too, goes through the game's steps by that clock and not by the game's own waits.

        private static readonly RoundCountdown _countdown = new RoundCountdown();
        private static FieldInfo CountStep = null!, CountWait = null!;
        private static object? _counting; // the countdown that goes by the host's clock
        private static byte _round;       // the host's number of it

#if DEBUG
        internal static Action<float>? BellRang; // guest: seconds after the host's
#endif

        private static bool BeforeCount(object __instance, ref bool __result, out int __state)
        {
            int step = __state = (int)CountStep.GetValue(__instance);
            if (step == 0)
            {
                _counting = NetManager.IsConnected ? __instance : null;
                _countdown.Begin();
                if (!Following) _begunMs = (int)PauseSync.WorldMs; // for who joins before it counts
                if (Following && _begun != null) _countdown.HostBegan(BegunAgo); // who had just joined did not know the host's clock yet
                return true;
            }
            if (step < 0 || !ReferenceEquals(__instance, _counting)) return true;
            if (NetManager.IsHost)
            {
                if (_countdown.CountsFromNow()) TellBegun();
                _countdown.HostBegan(((int)PauseSync.WorldMs - _begunMs) / 1000f);
            }
            else if (_begun != null) _countdown.StandsAt(BegunAgo);
            if (!_countdown.Due(step))
            {
                __result = true; // asked again in the next frame
                return false;
            }
            if (Following && _countdown.Hosts != null && PvpMatchEnd.Controller != null) RoundNumber.SetValue(PvpMatchEnd.Controller, _round);
#if DEBUG
            if (step == RoundCountdown.Bell && _countdown.AfterBell is float late) BellRang?.Invoke(late);
#endif
            return true;
        }

        private static void AfterCount(object __instance, int __state)
        {
            if (ReferenceEquals(__instance, _counting)) CountWait.SetValue(__instance, null);
            if (__state == 0) _countdown.ReadyShown(); // only a host asks
        }

        private static void TellBegun()
        {
            _begunMs = (int)PauseSync.WorldMs;
            if (PvpMatchEnd.Controller == null) return;
            NetManager.SendMsg(MsgType.PvpReset, new VersusNews
            {
                Kind = VersusNewsKind.Begin, HostMs = _begunMs, Round = (byte)(int)RoundNumber.GetValue(PvpMatchEnd.Controller)
            }.Write());
        }

        private static bool Lies(Player wizard) => wizard.fsm != null && wizard.fsm.currentStateName == "Dead";

        // The winner may have fallen since: a result that came a little late waited for nothing then.
        private static bool AsDecided()
        {
            if (_follower.Result == null || GameController.activePlayers == null) return false;
            foreach (Player wizard in GameController.activePlayers)
                if (wizard != null && wizard.playerID != _follower.Result.Winner && !Lies(wizard)) return false;
            return true;
        }

        // The game takes the first wizard that still stands for the winner, in the first step of MatchOver.
        // The question after the last round is a step in every frame.
        private static void BeforeStep(object __instance, out bool __state)
        {
            __state = (int)MatchStep.GetValue(__instance) == 0;
            if (!__state || !Following) return;
            if (PvpMatchEnd.Controller != null) ShowScore(PvpMatchEnd.Controller, Time.unscaledTime, atOnce: true); // before the new win
            _showing = _follower.TakeResult();
            _match = __instance;
            _tokenOf = _showing?.Winner ?? VersusNews.Draw;
            if (_showing == null || GameController.activePlayers == null) return;
            foreach (Player wizard in GameController.activePlayers)
                if (wizard != null && wizard.playerID != _showing.Winner && !Lies(wizard) && wizard.fsm != null)
                    wizard.fsm.ChangeState("Dead"); // the news of it is still on its way
        }

        private static void AfterStep(object __instance, bool __state)
        {
            PvpController? ctrl = PvpMatchEnd.Controller;
            if (!__state || ctrl == null || !NetManager.IsConnected) return;
            var wins = (int[]?)Wins.GetValue(ctrl) ?? new int[0];
            if (NetManager.IsHost)
            {
                var winner = RoundWinner.GetValue(__instance) as Player;
                var news = new VersusNews
                {
                    Kind = VersusNewsKind.Result, Wins = wins,
                    Winner = winner != null ? winner.playerID : VersusNews.Draw
                };
                NetManager.SendMsg(MsgType.PvpReset, news.Write());
                Tell(news.Winner, wins);
            }
            else if (_showing != null)
            {
                var players = GameController.playerScripts;
                int winner = _showing.Winner;
                if (winner != VersusNews.Draw && RoundWinner.GetValue(__instance) as Player == null) // a draw for the game, which counts no round then
                    RoundNumber.SetValue(ctrl, (int)RoundNumber.GetValue(ctrl) + 1);
                RoundWinner.SetValue(__instance, winner >= 0 && winner < players.Length ? players[winner] : null);
                if (wins.Length < _showing.Wins.Length) wins = new int[_showing.Wins.Length];
                Array.Clear(wins, 0, wins.Length);
                _showing.Wins.CopyTo(wins, 0);
                Wins.SetValue(ctrl, wins);
                Tell(winner, wins);
                _showing = null;
            }
        }

        private static void Tell(int winner, int[] wins)
        {
            Plugin.Log.LogInfo($"[Pvp] round over: {(winner == VersusNews.Draw ? "a draw" : "slot " + winner + " wins")}, " +
                               $"score {string.Join("-", Array.ConvertAll(wins, w => w.ToString()))}");
#if DEBUG
            RoundDecided?.Invoke(winner);
#endif
        }

        // Guest: its own copy of the winner may lie dead already. The game would announce a draw, without the confetti of a win.
        internal static bool WrongDraw(string text) =>
            _showing != null && _showing.Winner != VersusNews.Draw && text == TextManager.GetUIText("pvp-double");

        // What the game is about to announce, corrected.
        // shorter: what is left of the name (the first) so that the words behind it (the second) are on the screen too.
        internal static string ResultText(string text, Func<string, string, string>? shorter = null)
        {
            // The game calls the winner of the match "Player 1" or "Player 2" (slots 2 and 3 too).
            string won = " " + TextManager.GetUIText("pvp-winner");
            if (text != TextManager.GetUIText("playerName-0") + won && text != TextManager.GetUIText("playerName-1") + won)
                return text;
            int winner = MatchWinner();
            if (winner < 0) return text;
            string name = PlayerNames.Of(winner);
            return (shorter != null ? shorter(name, won) : name) + won;
        }
    }
}
