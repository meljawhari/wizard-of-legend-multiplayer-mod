#if DEBUG
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // versus-match: four players, three complete matches in one session.
    //
    //   versus menu, lobby, everybody takes a loadout, arena door, a match to its last round, rematch to
    //   its last round, back to the lobby, everybody takes another loadout, another arena, a match, lobby
    //
    // The bots fight every round (SoakBot). When a round has gone on for a while the host takes all but one point
    // of health from those who still stand, so that the next blow fells: in every round somebody must fall
    // by a blow, of another wizard or of an enemy of the arena, or by one of its hazards (ice, fire and the like),
    // and in every match somebody by a wizard's. Only if that does not end it either, the host fells one, which a note tells.
    // Every instance keeps its own list of who won which round; list and score must be equal on all.
    // The number of the scenario says which two arenas: the four together use all seven.
    //
    // versus-result: nobody fights. First each guest's wizard falls once, as into a pit, and must come back where the host's game
    // has that wizard, though each game picks the place at random. Then the host fells the wizards by a list, among them all at once (a draw), and
    // the winner a moment after its win. The results must be those of the list on every screen.
    // In the second round the guests' copies of the winner lie dead before their game looks who stands, as when the news of its fall is there first: that is no draw. Without the fix
    // (PvpWinnerTextPatch.Prefix: leave out WrongDraw) the match fails there, a draw is announced for a round that was won. In versus-match it comes by chance, in 5 of its runs.
    //
    // In all of them a round has one result, and none comes while the winner of the match is asked.
    //
    // Needs 4 instances with cleared saves.
    [Scenario("versus-match", 0)]
    [Scenario("versus-match-air", 1)]
    [Scenario("versus-match-chaos", 2)]
    [Scenario("versus-match-lightning", 3)]
    [Scenario("versus-result", Listed)]
    internal sealed class VersusMatchProof : StepRun
    {
        // As the doors of the lobby name them; the one without a name leads to the plain arena.
        private const string PlainArena = "DefaultRoom";
        private static readonly string[][] Arenas =
        {
            new[] { "", "EarthRoom" }, new[] { "AirRoom", "WaterRoom" },
            new[] { "ChaosRoom", "FireRoom" }, new[] { "LightningRoom", "" },
        };
        private static readonly string[][] Loadouts =
        {
            new[] { "Patience", "ShockTouchBasic", "FireDash", "UseEarthAxe", "UseFireBeam" },
            new[] { "Hope", "AirSpinBasic", "EarthDash", "UseIceChakram", "UseShockNova" },
        };

        private const int Listed = 4;
        private const int Draw = VersusNews.Draw;
        private static readonly int[] MatchList = { Draw, 1, 2, Draw, 1 }, RematchList = { 3, 3 };
        private const float BellSec = 0.25f;    // after the host's; rounds without a lost message had 0.09 to 0.18 s before the guests went by its clock
        private const float CalmSec = 1.5f;     // of a listed round
        private const float FollowsSec = 0.1f;  // then its winner falls too
        private const float FallSec = 2f, StandsSec = 1f, SamePlace = 0.5f; // the free tiles around a place are a unit apart

        private const float FightSec = 15f;     // then one more blow is enough
        private const float StubbornSec = 45f;  // then the host fells one
        private const float LooksSec = 5f;      // after the arrival
        private const float MatchSec = 720f;    // nine rounds at most, and those in which the last two fall together

        private readonly F4HostBootstrapper _start;

        // Current step.
        private int[] _wins = new int[0];
        private readonly List<int> _winners = new List<int>();
        private readonly List<int> _results = new List<int>(); // of every round, draws too
        private int _drawsBefore; // announced on this screen before the match
        private bool _decided;        // a round of any match; the list begins anew with each step
        private readonly bool _listed;
        private int[] _list = MatchList;
        private float _felledAt;
        private float _fallAt = -1f, _upSince, _backSince = -1f; // the falls of the first round
        private bool _cameBack;
        private Vector2? _landed; // where the own wizard was in the first frame after its flight back from the pit
        private int _fallen;
        private float _roundAt;
        private int _rounds, _felledBefore, _byEnemiesBefore, _byWizardsBefore, _byHazardsBefore, _helped;
        private bool _begins;
        private float _arrivedAt;
        private int _bells;        // guest: of rounds of which the host's countdown was heard of
        private float _latestBell; // seconds apart from the host's

        public VersusMatchProof(IScenarioHost host, int number) : base(host, "versus-match", players: 4, totalLimitSec: 2700f)
        {
            _start = new F4HostBootstrapper(host, "versus-lobby", menuIndex: 2);
            _listed = number == Listed;
            VersusRound.RoundDecided = winner =>
            {
                _results.Add(winner);
                _decided = true;
            };
            VersusRound.BellRang = late =>
            {
                _bells++;
                _latestBell = Mathf.Max(_latestBell, Mathf.Abs(late));
            };
            if (_isHost) Blows.Apply();
            Announced.Apply();
            if (_listed)
            {
                _present = this;
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(VersusRound), "BeforeStep"), postfix: new HarmonyMethod(typeof(VersusMatchProof), nameof(LiesFirst)));
                Steps = new[]
                {
                    new Step("join", 100f, Join),
                    new Step("lobby", 80f, Lobby),
                    new Step("door", 60f, now => EnterArena("", 1, 0, now)),
                    new Step("match", MatchSec, Match),
                    new Step("rematch", MatchSec, Rematch),
                    new Step("back-to-lobby", 60f, BackToLobby),
                    new Step("saves", 20f, CheckSaves, needed: false),
                    new Step("leave", 25f, Leave),
                };
                return;
            }
            string first = Arenas[number][0], second = Arenas[number][1];
            Steps = new[]
            {
                new Step("join", 100f, Join),
                new Step("lobby", 80f, Lobby),
                new Step("loadout", 30f, now => ChangeLoadout(0, now), needed: false),
                new Step("door", 60f, now => EnterArena(first, 1, 0, now)),
                new Step("match", MatchSec, Match),
                new Step("rematch", MatchSec, Rematch),
                new Step("back-to-lobby", 60f, BackToLobby),
                new Step("other-loadout", 30f, now => ChangeLoadout(1, now), needed: false),
                new Step("other-door", 60f, now => EnterArena(second, 2, 1, now)),
                new Step("other-match", MatchSec, Match),
                new Step("lobby-again", 60f, BackToLobby),
                new Step("saves", 20f, CheckSaves, needed: false),
                new Step("leave", 25f, Leave),
            };
        }

        protected override void BeforeRun()
        {
            Invariants.Settled = true;
            Invariants.Start();
        }

        protected override void StepBegins()
        {
            NewMatch();
            _begins = false;
            _arrivedAt = -1f;
        }

        private void NewMatch()
        {
            _wins = new int[Players];
            _winners.Clear();
            _results.Clear();
            _drawsBefore = Announced.Draws;
            _list = StepName == "rematch" ? RematchList : MatchList;
            _felledAt = -1f;
            _roundAt = -1f;
            _rounds = _helped = 0;
            _byWizardsBefore = Blows.WizardsFelled;
        }

        protected override void CleanUp()
        {
            Invariants.Stop();
            Blows.Counting = false;
            if (!_isHost && _decided)
            {
                string bells = $"{_bells} bells, at most {_latestBell:F3} s from the host's";
                if (_bells > 0 && _latestBell <= BellSec) _host.Pass("bell", bells);
                else _host.Fail("bell", bells + $" (limit {BellSec})");
            }
            if (!_isHost && _decided)
            {
                // As each round begins every wizard comes with its small effect. Guests showed only the first one's.
                int[] blinks = Enumerable.Range(0, Players).Select(slot => CoverageProbe.Times("F2.puppet.blink" + slot)).ToArray();
                string shown = "effects of arriving in the arena by slot: " + string.Join(", ", blinks.Select(times => times.ToString()).ToArray());
                if (blinks[0] > 0 && blinks.All(times => times == blinks[0])) _host.Pass("blinks", shown);
                else _host.Fail("blinks", shown);
            }
            if (Invariants.Breaches == 0 && Invariants.Looks > 0) _host.Pass("invariants", $"none broken in {Invariants.Looks} looks");
            else _host.Fail("invariants", $"{Invariants.Breaches} broken in {Invariants.Looks} looks, first: {Invariants.First}");
        }

        private bool Lobby(float now)
        {
            if (_start.Pump(now) == F4HostBootstrapper.Status.Failed) { End(); return false; }
            if (!Held(SceneName == LobbyScene && Ready, 2f, now)) return false;
            if (_ownDone) return true;
            GameDataManager.Save(true, true);
            _saveInHub = Fields(SaveSandbox.ReloadFromDisk());
            _ownSaveEntry = _saveInHub["p0"]; // until ChangeLoadout, which not every match has
            string wanted = $"{Wizard(_slot)!.outfitID}|{BasicOf(Wizard(_slot)!)},";
            if (!_ownSaveEntry.StartsWith(wanted)) Wrong($"saved {_ownSaveEntry}, expected {wanted}...");
            _report = Looks();
            return true;
        }

        private static string[] LoadoutFor(int slot, int time) => Loadouts[(slot + time) % Loadouts.Length];

        private static bool Wears(Player p, string[] loadout) =>
            p.outfitID == loadout[0] && ScenarioGates.LoadoutOf(p).Replace("!", "") == string.Join("|", loadout.Skip(1).ToArray());

        private static bool AllWear(int time) => AllWizards(p => Wears(p, LoadoutFor(p.playerID, time)));

        // Each player on their own screen; everybody must see all of them.
        private bool ChangeLoadout(int time, float now)
        {
            if (Once(now, 1f))
            {
                Player me = Wizard(_slot)!;
                string[] mine = LoadoutFor(_slot, time);
                if (me.outfitID != mine[0] && !me.EquipOutfit(mine[0])) Wrong($"outfit {mine[0]} was refused");
                for (int i = 1; i < mine.Length; i++) me.AssignSkillSlot(i - 1, mine[i], false, false);
            }
            if (Ready) _report = Looks();
            if (!Held(_acted && Ready && AllWear(time), 1.5f, now)) return false;
            if (_ownDone) return true;
            GameDataManager.Save(true, true);
            _ownSaveEntry = Fields(SaveSandbox.ReloadFromDisk())["p0"];
            string wanted = $"{LoadoutFor(_slot, time)[0]}|{LoadoutFor(_slot, time)[1]},";
            if (!_ownSaveEntry.StartsWith(wanted)) Wrong($"saved {_ownSaveEntry}, expected {wanted}...");
            return true;
        }

        private bool EnterArena(string arena, int walker, int time, float now)
        {
            TakePortal(ArenaScene, walker, now, arena);
            if (!Arrived(ArenaScene)) return false;
            string here = PvpController.selectedRoomName;
            _report = here + " " + Looks();
            if (_ownDone) return true;
            if (here != (arena == "" ? PlainArena : arena)) Wrong("the wrong arena");
            if (_listed || AllWear(time)) return true;
            if (_arrivedAt < 0f) _arrivedAt = now;
            if (now - _arrivedAt < LooksSec) return false;
            Wrong("somebody does not wear what they took");
            return true;
        }

        // -- A match ----------------------------------------------------------------------------------------

        private int RoundsToWin =>
            (int)((int)AccessTools.Field(typeof(PvpController), "maxRoundCount").GetValue(PvpMatchEnd.Controller) * 0.5f + 1f); // as MatchOver

        private bool Match(float now)
        {
            if (_ownDone) return true;
            HostJoinsAgain(_start, now);
            if (_stopped) return false;
            CountWins();
            if (_stopped) return false;
            if (_listed) WinnerFollows(now);
            if (_listed && !_isHost && !_cameBack) CompareReturn(now);
            if (PvpMatchEnd.PromptActive()) return MatchEnds();

            if (!Arena.RoundRunning)
            {
                if (_roundAt >= 0f) RoundEnds();
                return false;
            }
            if (_roundAt < 0f)
            {
                if (!Arena.RoundFresh(Enumerable.Range(0, Players))) return false;
                _roundAt = now;
                _rounds++;
                if (ScoreCheck.Wrong(Arena.Wins()) is string misread && misread != "") Wrong($"round {_rounds}, the score: {misread}"); // also the first after a rematch: none
                if (_rounds == 2) OutfitWays.Worn(_host, "Round", 0, 1); // the wizards are other ones than in the first
                _felledBefore = Blows.WizardsFelled;
                _byEnemiesBefore = Blows.FelledByEnemies;
                _byHazardsBefore = Blows.FelledByHazards;
                if (!AllWizards(p => p.health.CurrentHealthValue >= 0.9f * p.health.healthStat.ModifiedValue)) // the bell was a moment ago
                    Wrong($"round {_rounds} begins with " + string.Join(", ", Enumerable.Range(0, Players).Select(HealthOf).ToArray()));
            }
            if (_listed)
            {
                if (_isHost) FellByList(now);
                return false;
            }
            _bot.Versus = _fights = true;
            Blows.Counting = true;
            if (_isHost) Referee(now);
            return false;
        }

        private void FellByList(float now)
        {
            if (!_cameBack && !AllFellAndStand(now)) return;
            if (now - _roundAt < CalmSec || _felledAt >= 0f || _rounds > _list.Length) return;
            _felledAt = now;
            for (int slot = 0; slot < Players; slot++)
                if (slot != _list[_rounds - 1]) Wizard(slot)!.health.TakeDamage(Lethal());
        }

        private bool AllFellAndStand(float now)
        {
            if (now - _roundAt < CalmSec) return false;
            if (_fallAt >= 0f && (now - _fallAt < FallSec || !AllWizards(p => p.fsm.currentStateName == "Idle"))) _upSince = now;
            if (_fallAt >= 0f && now - _upSince < 2f * StandsSec) return false;
            // One after the other: a wizard in the way takes a free tile from the next.
            if (_fallen == Players - 1) return _cameBack = true;
            _fallAt = _upSince = now;
            Wizard(++_fallen)!.fsm.ChangeState("Fall", false);
            return false;
        }

        // Before the host's game puts it right: the place that this screen had chosen for its own wizard.
        private void CompareReturn(float now)
        {
            // After "Fall" the game flies it back for 0.2 s ("TeleToLoc"): in the first frame of that it is still over the pit (2026-12-29_16-10-14_L1).
            if (_landed == null && PitReturn.OwnCameBackAt != null && !OwnLanding.IsOnItsWay(Wizard(_slot)!.fsm.currentStateName)) _landed = Wizard(_slot)!.transform.position;
            if (PitReturn.OwnCameBackAt == null || Wizard(_slot)!.fsm.currentStateName != "Idle") { _backSince = now; return; }
            if (now - _backSince < StandsSec) return;
            _cameBack = true;
            Vector2 here = PitReturn.OwnCameBackAt.Value, there = PlayerStateSync.LastStreamPos[_slot];
            // The place that was handed to the game is not yet where the wizard was put.
            if (!(_landed is Vector2 landed) || Vector2.Distance(landed, there) > SamePlace) Wrong($"after a fall this screen's wizard was at {_landed}, the host's at {there}");
            else if (Vector2.Distance(here, there) > SamePlace) Wrong($"after a fall this screen sent its wizard to {here}, the host to {there}");
            else _host.Pass("same-place-after-fall", $"here {here}, host {there}");
        }

        private const int LiesFirstIn = 1; // of the results of a match, from 0
        private static VersusMatchProof? _present;

        // Guest, right before its game looks who still stands. The news of the fall itself follows.
        private static void LiesFirst(bool __state, VersusNews? ____showing)
        {
            if (!__state || _present == null || _present._isHost || ____showing == null || ____showing.Winner == Draw || _present._results.Count != LiesFirstIn) return;
            Wizard(____showing.Winner)?.fsm.ChangeState("Dead");
        }

        // The round is decided; its winner falls before the others have heard of it.
        private void WinnerFollows(float now)
        {
            if (!_isHost || _felledAt < 0f || now - _felledAt < FollowsSec) return;
            _felledAt = -1f;
            int winner = _list[_rounds - 1];
            if (winner == Draw) return;
            if (Arena.RoundRunning) Wrong($"round {_rounds} goes on with one wizard");
            else Fell(winner);
        }

        private static string HealthOf(int slot) => $"{Wizard(slot)!.health.CurrentHealthValue}/{Wizard(slot)!.health.healthStat.ModifiedValue}";

        private void Referee(float now)
        {
            if (now - _roundAt < FightSec || !Due(now)) return;
            List<Player> up = Enumerable.Range(0, Players).Select(Wizard).Where(p => p != null && !p.IsDead).Select(p => p!).ToList();
            if (up.Count < 2) return;
            foreach (Player p in up)
            {
                if (p.health.CurrentHealthValue <= 1) continue;
                HurtRelics.ForgetBlow(p);
                p.health.CurrentHealthValue = 1;
            }
            if (now - _roundAt < StubbornSec) return;
            _roundAt = now - FightSec; // the others get their time as well
            _helped++;
            _host.Note("helped", $"round {_rounds}: slot {up[0].playerID} was felled by the test");
            up[0].health.TakeDamage(Lethal());
        }

        private void RoundEnds()
        {
            _roundAt = -1f;
            if (_isHost && !_listed && Blows.WizardsFelled == _felledBefore && Blows.FelledByEnemies == _byEnemiesBefore
                && Blows.FelledByHazards == _byHazardsBefore)
                Wrong($"in round {_rounds} nobody fell by a blow; the last one by {Blows.LastFall}");
        }

        private void CountWins()
        {
            int[] wins = Arena.Wins();
            if (wins.Length == 0) return; // the arena is just being built
            if (wins.Length != Players) { Fail($"the arena counts {wins.Length} players"); return; }
            for (int slot = 0; slot < Players; slot++)
            {
                if (wins[slot] == _wins[slot]) continue;
                if (wins[slot] != _wins[slot] + 1) Wrong($"slot {slot} went from {_wins[slot]} to {wins[slot]} wins");
                _winners.Add(slot);
            }
            _wins = wins;
        }

        private bool MatchEnds()
        {
            _report = $"winners {string.Join(",", _winners.Select(slot => slot.ToString()).ToArray())} score {Score} rounds {Results(_results)}";
            int toWin = RoundsToWin;
            string? wrongName = Announced.WrongWinner(Winner);
            if (wrongName != null) Wrong(wrongName);
            // A guest's own copy of the winner may lie dead as the round ends. Without PvpWinnerTextPatch: a draw is announced there for a round that was won.
            int draws = Announced.Draws - _drawsBefore, real = _results.Count(winner => winner == Draw);
            if (draws != real) Wrong($"a draw was announced {draws} times, and {real} rounds were one");
            if (_listed && !_cameBack) Wrong("nobody saw this wizard come back from its fall");
            else if (_wins.Max() != toWin || _wins.Count(w => w == toWin) != 1 || _winners.Last("a winner") != Winner) Wrong($"a wrong end, {toWin} wins are needed");
            else if (_listed && !_results.SequenceEqual(_list)) Wrong($"the rounds should have ended {Results(_list)}");
            else if (_isHost && _results.Count != _rounds) Wrong($"{_results.Count} results in {_rounds} rounds");
            else if (_isHost && !_listed && Blows.WizardsFelled == _byWizardsBefore) Wrong("nobody fell by a wizard's blow in the whole match");
            else if (_wins.Sum() > _rounds) Wrong($"{_wins.Sum()} wins in {_rounds} rounds");
            else _host.Note("rounds", $"{_rounds} rounds, {_helped} helped");
            return true;
        }

        private static string Results(IEnumerable<int> rounds) =>
            string.Join(",", rounds.Select(winner => winner == Draw ? "draw" : winner.ToString()).ToArray());

        private int Winner => System.Array.IndexOf(_wins, _wins.Max());

        // The winner of the match before is asked, and wants another one. It starts from zero.
        private bool Rematch(float now)
        {
            if (_begins) return Match(now);
            if (PvpMatchEnd.PromptActive())
            {
                NothingMoreDecided();
                WinnerPresses("Confirm", now);
                return false;
            }
            HostJoinsAgain(_start, now);
            if (_stopped || Arena.Wins().Length != Players || Arena.Wins().Sum() != 0) return false;
            _begins = true;
            NewMatch();
            return false;
        }

        // The results of the match were counted in the step before.
        private void NothingMoreDecided()
        {
            if (_results.Count > 0) Wrong("another result while the winner is asked");
        }

        private void WinnerPresses(string button, float now)
        {
            int[] wins = Arena.Wins();
            if (wins.Length == 0 || System.Array.IndexOf(wins, wins.Max()) != _slot || now - _stepStart < 1f) return;
            ScriptedKeyboard.Active = true;
            _tap = button;
        }

        private bool BackToLobby(float now)
        {
            if (_loads == _loadsBefore)
            {
                if (!PvpMatchEnd.PromptActive()) return false;
                NothingMoreDecided();
                WinnerPresses("Cancel", now);
                return false;
            }
            HostJoinsAgain(_start, now);
            if (!Held(!_stopped && SceneName == LobbyScene && Ready, 2f, now)) return false;
            _report = Looks();
            return true;
        }
    }
}
#endif
