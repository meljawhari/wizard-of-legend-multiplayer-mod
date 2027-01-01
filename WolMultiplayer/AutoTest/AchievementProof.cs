#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // achievements, with two guests
    // What one wizard does counts on the account of its player only (OwnAchievements). SaveSandbox stops every achievement; AchievementWatch notes on
    // each screen which would have come. In the fire boss's room:
    //   row-of-the-guest    the first guest's wizard strikes 52 of 62 blows in a row, the host's ten: only that guest gets HitSpellCombo
    //   row-of-nobody       both strike 30: 60 in a row, and nobody gets it
    //   cursed-of-the-guest the second guest's wizard takes four cursed relics: only that guest gets HoldFourCursed
    //   fight-of-two        the second guest's wizard has lost health as the boss dies, the others have not: those two get PerfectBoss
    //
    // Without the fix: in OwnAchievements.cs, May always true. Expected then: row-of-the-guest and row-of-nobody fail, the host gets it for the blows of both.
    // Without the fix: in OwnAchievements.cs, Patch does nothing. Expected then: fight-of-two fails, nobody gets it.
    [Scenario("achievements")]
    internal sealed class AchievementProof : SweepSession, IAutoTestScenario
    {
        private const string Scene = "FireBossLevel", Ready = "ready";
        private const float LimitSec = 20f, IntroSec = 30f, StunSec = 8f, ShownSec = 1.5f, BetweenSec = 0.05f, OutroSec = 3f;
        private const int Hurt = 2, Cursed = 4, Tries = 3;
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("Achievements", true, 0);
        private readonly List<string[]> _found = new List<string[]>(); // name, what is right, what was

        public AchievementProof(IScenarioHost test) : base(test, false) { }

        protected override string? CannotRun => Guests == 2 ? null : "this test needs exactly two guests";

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Scene);
            yield return Until("free", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(1)) && IsFree(Wizard(2)));
            // Beside the middle: something round stands there. The game calls the guests' wizards in.
            HostPlaces.PutQuietly(Wizard(0), (Vector2)SceneThings.One<BossRoomEventHandler>().GetComponent<Collider2D>().bounds.center + 2f * Vector2.right);
            yield return Until("boss-fights", IntroSec, () => AttackMeetsProof.FightingBoss() != null);

            yield return Row("row-of-the-guest", 52, 10, "none HitSpellCombo none");
            yield return Row("row-of-nobody", 30, 30, "none none none");

            yield return Begin();
            foreach (string id in LootManager.completeItemDict.Where(i => i.Value != null && i.Value.isCursed).Select(i => i.Key).OrderBy(i => i, StringComparer.Ordinal))
                if (Wizard(Hurt).inventory.CursedCount < Cursed) Wizard(Hurt).inventory.AddItem(id, false, true);
            yield return Wait(ShownSec);
            yield return Judge("cursed-of-the-guest", "none none HoldFourCursed");

            yield return Begin();
            var boss = AttackMeetsProof.FightingBoss()!;
            foreach (var wizard in GameController.activePlayers)
            {
                wizard.health.invulnerable = true; // nobody else may be hurt in the last moment
                int full = (int)wizard.health.healthStat.ModifiedValue;
                wizard.health.CurrentHealthValue = wizard.playerID == Hurt ? full / 2 : full;
            }
            yield return Wait(ShownSec); // the guests hear of it
            boss.health.CurrentHealthValue = 1;
            boss.fsm.ChangeState("Idle", true);
            yield return Wait(BetweenSec);
            Blow(boss, Wizard(0));
            yield return Wait(OutroSec);
            yield return Judge("fight-of-two", "PerfectBoss PerfectBoss none", "PerfectBoss");
        }

        private IEnumerator Begin()
        {
            Order("arm");
            AchievementWatch.Forget();
            yield return Until("guests-ready", LimitSec, () => GuestSays(1) == Ready && GuestSays(2) == Ready);
        }

        private static void Blow(Entity target, Player by) => target.health.TakeDamage(new AttackInfo
        {
            entity = by, skillCategory = by.skillCategory, skillID = "Achievements", damage = 1, canHitStun = true, hitStunDurationModifier = 1f,
            attackerPosition = by.transform.position,
        }, by);

        // A boss that gets away between two blows ends the row: once more then.
        private IEnumerator Row(string name, int guests, int hosts, string expected)
        {
            for (int i = 0; i < Tries; i++)
            {
                int before = _rows.Count;
                yield return Begin();
                var boss = AttackMeetsProof.FightingBoss()!;
                boss.fsm.ChangeState("Idle", true);
                for (int g = 0, h = 0; g + h < guests + hosts;)
                {
                    yield return Wait(BetweenSec);
                    boss.health.CurrentHealthValue = (int)boss.health.healthStat.ModifiedValue;
                    bool own = h * guests < g * hosts;
                    Blow(boss, Wizard(own ? 0 : 1));
                    if (own) h++; else g++;
                }
                yield return Within(StunSec, () => _rows.Count > before);
                yield return Wait(ShownSec);
                if (_rows.Count == before + 1 && _rows[before] == guests + hosts) break;
            }
            Test.Note(name, "rows " + string.Join(" ", _rows.Select(r => r.ToString()).ToArray()));
            yield return Judge(name, expected);
        }

        private readonly List<int> _rows = new List<int>(); // that the host's boss has ended

        // only: the others are no matter of this step. The boss's own come as it dies.
        private IEnumerator Judge(string name, string expected, string only = "")
        {
            string here = Kept(AchievementWatch.Given, only);
            Order("say");
            yield return Within(LimitSec, () => GuestSays(1) != "" && GuestSays(2) != "");
            _found.Add(new[] { name, expected, $"{here} {Kept(GuestSays(1), only)} {Kept(GuestSays(2), only)}" });
        }

        private static string Kept(string given, string only) => only == "" ? given.Replace(' ', '+') : given.Split(' ').Contains(only) ? only : "none";

        protected override void Obey(string[] order, bool isNew, float now)
        {
            for (int slot = 0; slot <= 2; slot++)
                if (Wizard(slot) != null) KeepAlive(Wizard(slot).health, _survive, true);
            if (Test.IsHostRole)
            {
                WatchRow();
                return;
            }
            if (!isNew) return;
            if (order[1] == "arm")
            {
                AchievementWatch.Forget();
                Answer(order, Ready);
            }
            else if (order[1] == "say") Answer(order, AchievementWatch.Given);
        }

        private int _row;

        private void WatchRow()
        {
            int row = HitCountSync.RowsEnded;
            if (row != _row) _rows.Add(HitCountSync.LastRow);
            _row = row;
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guests
            foreach (string[] one in _found)
                if (one[1] == one[2]) Test.Pass(one[0], one[2]);
                else Test.Fail(one[0], $"host, first and second guest would have got: {one[2]}; right is: {one[1]}");
        }
    }
}
#endif
