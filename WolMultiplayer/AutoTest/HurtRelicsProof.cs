#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // hurt-relics, hurt-relics-versus   The seven relics that a blow sets off and that rest afterwards (HurtRelics.cs), on the guest's wizard. For each:
    //   goes-off-<relic>    ready on the host, resting on the guest: the host's blow sets it off on both. For the one that takes shots away, a shot of an enemy goes on both screens.
    //   stays-off-<relic>   resting on the host, ready on the guest: another blow sets it off on neither
    //   not-twice           a blow that leaves the wizard more health than FreeCooldownsAtLowHealth asks for, but less than twice the blow above that, sets it off on neither, though it is
    //                       ready on both. Three blows, as a guest often has the host's health before it shows the blow. Without the fix (HurtRelics.FreeAsOnHost: "return true;" after
    //                       the first line) it goes off on the guest
    //   weaker-slow-comes   a strong slow runs on the guest only, as if it had ended on the host: the weaker one of the host's blow counts on both, and both wizards are as fast
    //   weaker-slow-does-nothing   the strong one runs on the host only: the weaker one does nothing on either. Both fail without the fix (WizardHitSync.MayAdd: "return true;" as its first line)
    //   shield-first, shield-again, heal-after-shield   FreeCooldownsAtLowHealth goes off at the first change of the health after a blow, if little is left. A blow that only the shield
    //                       takes changes none: it goes off on neither, also when the health has not changed since the wizard got the relic. Healed by 1 after that it goes off on both.
    //                       Without the fix (HurtRelics.FreeAsOnHost: ">=" for ">", and no NoteHealth) it goes off on the guest at the blow
    //   crit-stops-host-wizard, crit-stops-guest-wizard   SuperCritChance, which here always works: a critical blow of this wizard holds the time on both screens. Without the fix (CritStops.Show:
    //                       "return;" first) the guest's goes on
    //   crit-own-roll       the guest's own copy of a blow is critical: its time goes on. Without the fix (CritStops.MayRoll: "return true;" at its end) it is held on that screen alone
    // Without the fix (HurtRelics.AsOnHost, FreeAsOnHost and BurstsAsOnHost: "return true;" after the first line): all goes-off and stays-off fail, except stays-off-DestroyEnemyProjectilesOnHit.
    [Scenario("hurt-relics")]
    [Scenario("hurt-relics-versus")]
    internal sealed class HurtRelicsProof : SweepSession, IAutoTestScenario
    {
        private const string Room = "IceBossLevel", Ready = "ready", Went = "went off", Not = "did not", ShotStays = "went off, the shot flies on";
        private const float RoomSec = 30f, LimitSec = 8f, BetweenSec = 0.7f, NewsSec = 1.5f, SafeSec = 4f; // the last: longer than the three seconds without harm that one of them gives
        private static readonly AccessTools.FieldRef<DestroyEnemyProjectilesOnHit, List<Projectile>> Shots =
            AccessTools.FieldRefAccess<DestroyEnemyProjectilesOnHit, List<Projectile>>("enemyProjectiles");
        private static readonly AccessTools.FieldRef<Fireball, bool> Burst = AccessTools.FieldRefAccess<Fireball, bool>("impactPlayed");
        private Fireball? _shot;
        private bool _hadShot;

        public HurtRelicsProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal)) { }

        private float _rests; // when the guest's relic will have rested, as the step left it
        private bool _went;

        private static Item? Relic(string id) => Wizard(Guest).inventory.itemDict.TryGetValue(id, out Item relic) ? relic : null;

        private static bool TakesShots(string id) => id == DestroyEnemyProjectilesOnHit.staticID;

        private void Strike(string id)
        {
            var wizard = Wizard(Guest);
            _struckAt = Time.unscaledTime;
            wizard.health.invulnerable = false;
            if (id == Free) wizard.health.CurrentHealthValue = Mathf.Max(2, Mathf.FloorToInt(WholeHealth * PlayerStatusBar.healthBlinkThreshold));
            wizard.health.TakeDamage(new AttackInfo
            {
                skillCategory = "Enemy", skillID = "HurtRelicsTest", damage = 1, attackerPosition = wizard.transform.position,
                burnChance = id == nameof(BurstOnDotItem) ? 1f : 0f, burnLevel = 1,
                gameObject = TakesShots(id) && _shot != null ? _shot.gameObject : null
            });
        }

        private const string Free = nameof(FreeCooldownsAtLowHealth);
        private static float WholeHealth => Wizard(Guest).health.healthStat.ModifiedValue;

        // The wizard keeps more than the relic asks for; the same blow once more would leave it less.
        private IEnumerator NotTwice()
        {
            float little = WholeHealth * PlayerStatusBar.healthBlinkThreshold;
            int blow = Mathf.RoundToInt(0.2f * WholeHealth), went = 0, tested = 0;
            for (int i = 0; i < 3; i++)
            {
                HurtRelics.EndRest(Relic(Free)!);
                var health = Wizard(Guest).health;
                health.invulnerable = false;
                health.CurrentHealthValue = Mathf.RoundToInt(little + 1.5f * blow);
                Order("ready", Free);
                yield return Within(LimitSec, () => GuestSays() == Ready);
                health.TakeDamage(new AttackInfo { skillCategory = "Enemy", skillID = "HurtRelicsTest", damage = blow, attackerPosition = health.transform.position });
                int left = health.CurrentHealthValue, taken = Mathf.RoundToInt(little + 1.5f * blow) - left;
                if (left > little && left - taken <= little && !HurtRelics.Rests(Relic(Free)!)) tested++;
                yield return Wait(NewsSec);
                Order("did-ready", Free);
                yield return Within(LimitSec, () => GuestSays() != "");
                if (GuestSays() != Not) went++;
            }
            Check("not-twice", tested == 3 && went == 0, $"{tested} of 3 blows were as the step wants them, after {went} it went off on the guest");
        }

        private const int Strong = 3, Weak = 1;
        private const float SlowNewsSec = 0.4f; // the strong one lasts 2.25 s, and the comparison looks at a slow for 1 s
        private const string SlowId = "SlowStatus";

        // Level and speed of the guest's wizard, as this screen has them.
        private static string Slow() => (Slowed() is DoTEffect slow ? "level " + slow.skillLevel : "none") + $", speed {Wizard(Guest).movement.moveSpeedStat.CurrentValue:F2}";

        private static DoTEffect? Slowed() => Wizard(Guest).dotManager.dotDict.TryGetValue(SlowId, out var slow) ? slow : null;

        // The strong slow is the step's own, on this screen only, and it is heard as it begins. The step says so before that. On the guest the host's weaker one is heard with it, so no sound is named there; on the host nothing else is: the weaker slow beside a stronger one has no sound (DoTManager.AddDot).
        private void SlowDown()
        {
            Diagnostics.SyncRecorder.StepApart(StrongHere, more: Test.IsHostRole ? "snd/SlowEffect" : "");
            Wizard(Guest).dotManager.AddDot(new SlowDotEffect("Enemy", Strong, Wizard(Guest), Wizard(Guest)));
        }

        private const string StrongHere = "a strong slow runs on one screen only";

        private IEnumerator WeakerSlow(bool strongOnHost)
        {
            string name = strongOnHost ? SlowDoesNothing : SlowComes;
            yield return Within(LimitSec, () => Slowed() == null);
            // The strong one of the step before runs longer on the guest than the weak one here, and it swallowed the blow of this step: green without the fix (2026-12-31_09-08-13, 36.2 s).
            Order("no-slow");
            yield return Within(LimitSec, () => GuestSays() == Ready);
            bool rid = GuestSays() == Ready;
            string free = Slow();
            bool asked = true;
            if (strongOnHost) SlowDown();
            else
            {
                Order("strong-slow");
                yield return Within(LimitSec, () => GuestSays() == Ready);
                asked = GuestSays() == Ready;
            }
            var health = Wizard(Guest).health;
            health.invulnerable = false;
            health.TakeDamage(new AttackInfo { skillCategory = "Enemy", skillID = "HurtRelicsTest", damage = 1, attackerPosition = health.transform.position, slowChance = 100f, slowLevel = Weak });
            string here = Slow();
            yield return Wait(SlowNewsSec);
            Order("slow");
            yield return Within(LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            if (strongOnHost)
            {
                Wizard(Guest).dotManager.RemoveDot(SlowId);
                Diagnostics.SyncRecorder.StepOver(StrongHere);
            }
            // The guest never had the host's strong one: nothing of the weak one may be there.
            string wanted = strongOnHost ? free : here;
            if (!rid) Test.Fail(name, "nothing was tested: the guest's wizard was still slowed by the step before");
            else if (!asked || !here.StartsWith("level " + (strongOnHost ? Strong : Weak), StringComparison.Ordinal) || there == "")
                Test.Fail(name, $"nothing was tested: on the host {here}, the guest {(asked ? "" : "never had the strong one and ")}says '{there}'");
            else Check(name, there == wanted, $"on the host {here}, on the guest {there}, wanted {wanted}");
            yield return Wait(NewsSec);
        }

        private static readonly AccessTools.FieldRef<SuperCritChance, float> LuckOf = AccessTools.FieldRefAccess<SuperCritChance, float>("superCritChance");
        private static readonly AccessTools.FieldRef<SuperCritChance, int> MoreOf = AccessTools.FieldRefAccess<SuperCritChance, int>("superDamage");
        private const string Lucky = "SuperCritChance", Stops = "crit-stops-", OwnRoll = "crit-own-roll";
        private const float HeldBelow = 0.5f, StopSec = 1f;
        private float _slowest = 1f;

        private static string StopStep(int slot) => Stops + (slot == 0 ? "host-wizard" : "guest-wizard");

        // Each screen for itself: the relic of this one always works, and adds only one to the blow.
        private static bool MakeLucky(int slot)
        {
            var bag = Wizard(slot).inventory;
            if (!bag.itemDict.ContainsKey(Lucky)) bag.AddItem(Lucky, false, true);
            if (!bag.itemDict.TryGetValue(Lucky, out Item relic) || !(relic is SuperCritChance one)) return false;
            LuckOf(one) = 1f;
            MoreOf(one) = 1;
            return true;
        }

        private static AttackInfo CriticalOf(int slot) => new AttackInfo
        {
            skillCategory = Wizard(slot).skillCategory, skillID = "HurtRelicsTest", damage = 1, critHitChance = 1f, critDmgModifier = 1f, attackerPosition = Wizard(slot).transform.position
        };

        private IEnumerator CritStop(int slot, bool ownRoll)
        {
            string name = ownRoll ? OwnRoll : StopStep(slot);
            yield return Recovered();
            bool lucky = MakeLucky(slot);
            Order("lucky", slot.ToString());
            yield return Within(LimitSec, () => GuestSays() == Ready);
            lucky &= GuestSays() == Ready;
            _slowest = 1f;
            if (ownRoll) Order("roll", slot.ToString());
            else
            {
                var struck = Wizard(slot == 0 ? Guest : 0);
                struck.health.invulnerable = false;
                struck.health.TakeDamage(CriticalOf(slot), Wizard(slot));
                _struckAt = Time.unscaledTime;
            }
            yield return Wait(StopSec); // ObeysStop looks at the time in every picture
            bool here = _slowest < HeldBelow;
            Order("held");
            yield return Within(LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            Order("unlucky", slot.ToString());
            Wizard(slot).inventory.RemoveItem(Lucky, true, false);
            yield return Within(LimitSec, () => GuestSays() == Ready);
            if (!lucky || !ownRoll && !here) Test.Fail(name, $"nothing was tested: the relic {(lucky ? "did not hold the host's time" : "is not there on both screens")}");
            else Check(name, there == (ownRoll ? GoesOn : Held) && here != ownRoll, $"the time was {(here ? Held : GoesOn)} on the host, {there} on the guest");
        }

        private const string Held = "held", GoesOn = "going on";

        private bool ObeysStop(string[] order, bool isNew)
        {
            if (order[1] != "lucky" && order[1] != "roll" && order[1] != "held" && order[1] != "unlucky") return false;
            // In every picture, from the order that brings the relic on: the blow comes while that is still the last order.
            _slowest = order[1] == "lucky" && isNew ? 1f : Mathf.Min(_slowest, Time.timeScale);
            if (Test.IsHostRole) return true;
            if (!isNew) return true;
            int slot = order[1] == "held" ? 0 : int.Parse(order[2]);
            if (order[1] == "lucky") Answer(order, MakeLucky(slot) ? Ready : Not);
            else if (order[1] == "held") Answer(order, _slowest < HeldBelow ? Held : GoesOn);
            else if (order[1] == "roll") Attack.globalCritEventHandlers?.Invoke(CriticalOf(slot), Wizard(slot), Wizard(slot == 0 ? Guest : 0));
            else
            {
                if (Wizard(slot).inventory.itemDict.ContainsKey(Lucky)) Wizard(slot).inventory.RemoveItem(Lucky, true, false);
                Answer(order, Ready);
            }
            return true;
        }

        private IEnumerator Blows(string id)
        {
            for (int i = id == InvulnerableOnMultiHurt.staticID ? 3 : 1; i > 0; i--)
            {
                Strike(id);
                yield return Wait(BetweenSec);
            }
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : Room);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            yield return Until("wizards-free", RoomSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            yield return Only(SlowComes, () => WeakerSlow(strongOnHost: false));
            yield return Only(SlowDoesNothing, () => WeakerSlow(strongOnHost: true));
            foreach (int slot in new[] { 0, Guest }) yield return Only(StopStep(slot), () => CritStop(slot, ownRoll: false));
            yield return Only(OwnRoll, () => CritStop(Guest, ownRoll: true));
            foreach (string id in SetOffRelics.Names)
            {
                if (!LootManager.completeItemDict.ContainsKey(id))
                {
                    Test.Fail("no-such-relic", id + " is not in the game's table, so no wizard can carry it");
                    continue;
                }
                if (!NamesOf(id).Any(Test.Wants)) continue;
                if (id == Free) // no change of the health after it has the relic
                {
                    Wizard(Guest).health.CurrentHealthValue = Little;
                    yield return Wait(NewsSec);
                }
                // First the wait, then the relic, then at once the first order: in versus the guest gives it to itself at that. The other way round it had it 1.8 s after the host
                // (hurt-relics-versus 2026-12-30_16-14-01, 24.5, 32.6, 40.8 and 48.8 s).
                yield return Recovered();
                Wizard(Guest).inventory.AddItem(id, false, true);
                if (id == Free)
                {
                    yield return Only(ShieldFirst, () => Shielded(ShieldFirst));
                    yield return Only(ShieldAgain, () => Shielded(ShieldAgain));
                    yield return Only(HealAfterShield, () => Shielded(HealAfterShield));
                }
                yield return Only(GoesOff + id, () => GoesOffStep(id));
                yield return Only(StaysOff + id, () => StaysOffStep(id));
                if (id == Free)
                {
                    yield return Only(Twice, NotTwice);
                    Wizard(Guest).health.CurrentHealthValue = Mathf.RoundToInt(WholeHealth);
                }
                // Else the last ones are tried on a wizard that carries all the others, and the blow sets those off too. In versus the guest takes it off itself, at once: Obey.
                Wizard(Guest).inventory.RemoveItem(id, true, false);
                Order("off", id);
                yield return Within(LimitSec, () => GuestSays() == Ready);
            }
        }

        private const string GoesOff = "goes-off-", StaysOff = "stays-off-", Twice = "not-twice", ShieldFirst = "shield-first", ShieldAgain = "shield-again", HealAfterShield = "heal-after-shield",
            SlowComes = "weaker-slow-comes", SlowDoesNothing = "weaker-slow-does-nothing";

        private static IEnumerable<string> NamesOf(string id) =>
            new[] { GoesOff + id, StaysOff + id }.Concat(id == Free ? new[] { ShieldFirst, ShieldAgain, HealAfterShield, Twice } : new string[0]);

        public override Func<IEnumerable<string>> StepNames => () => new[] { SlowComes, SlowDoesNothing, StopStep(0), StopStep(Guest), OwnRoll }.Concat(SetOffRelics.Names.SelectMany(NamesOf));

        // A step that comes right after another one: the wizard cannot be hurt yet.
        private IEnumerator Safe()
        {
            yield return Recovered();
            HurtRelics.EndRest(Relic(_next)!);
        }

        private IEnumerator Recovered() { yield return Wait(Mathf.Max(0f, _struckAt + SafeSec - Time.unscaledTime)); }

        private float _struckAt = -SafeSec;
        private string _next = "";

        private IEnumerator GoesOffStep(string id)
        {
            _next = id;
            yield return Safe();
            Order("rest", id);
            yield return Within(LimitSec, () => GuestSays() == Ready && Relic(id) != null && !HurtRelics.Rests(Relic(id)!));
            yield return Blows(id);
            bool here = HurtRelics.Rests(Relic(id)!);
            yield return Wait(NewsSec);
            Order("did-rest", id);
            yield return Within(LimitSec, () => GuestSays() != "");
            Check(GoesOff + id, here && GuestSays() == Went, $"on the host it {(here ? Went : Not)}, on the guest it {GuestSays()}");
        }

        private IEnumerator StaysOffStep(string id)
        {
            _next = id;
            yield return Safe();
            Order("ready", id);
            yield return Within(LimitSec, () => GuestSays() == Ready);
            if (!HurtRelics.Rests(Relic(id)!)) HurtRelics.BeginRest(Relic(id)!);
            bool rests = HurtRelics.Rests(Relic(id)!);
            yield return Blows(id);
            yield return Wait(NewsSec);
            Order("did-ready", id);
            yield return Within(LimitSec, () => GuestSays() != "");
            Check(StaysOff + id, rests && GuestSays() == Not, $"on the host it {(rests ? "rested" : "was ready, so that nothing was tested")}, on the guest it {GuestSays()}");
        }

        private static int Little => Mathf.Max(2, Mathf.FloorToInt(0.5f * WholeHealth * PlayerStatusBar.healthBlinkThreshold));

        private IEnumerator Shielded(string step)
        {
            const float Shield = 100f;
            const int Blow = 5;
            _next = Free;
            yield return Safe();
            var health = Wizard(Guest).health;
            health.invulnerable = false;
            if (health.CurrentHealthValue != Little) health.CurrentHealthValue = Little;
            float most = health.shieldStat.ModifiedValue;
            health.shieldStat.ModifiedValue = Shield;
            health.shieldStat.CurrentValue = Shield; // the property plays a sound
            Order("ready", Free);
            yield return Within(LimitSec, () => GuestSays() == Ready);
            yield return Wait(NewsSec); // the guest has its health and its shield
            int before = health.CurrentHealthValue, shield = health.CurrentShieldValue;
            health.TakeDamage(new AttackInfo { skillCategory = "Enemy", skillID = "HurtRelicsTest", damage = Blow, attackerPosition = health.transform.position });
            _struckAt = Time.unscaledTime;
            bool tested = health.CurrentHealthValue == before && health.CurrentShieldValue < shield && before <= WholeHealth * PlayerStatusBar.healthBlinkThreshold;
            yield return Wait(NewsSec);
            bool here = HurtRelics.Rests(Relic(Free)!);
            Order("did-ready", Free);
            yield return Within(LimitSec, () => GuestSays() != "");
            string blow = tested ? $"a blow took {shield - health.CurrentShieldValue} of the shield at {before} health" : "nothing was tested, the shield did not take the blow alone";
            string first = $"{blow}: on the host it {(here ? Went : Not)}, on the guest it {GuestSays()}";
            bool good = tested && !here && GuestSays() == Not;
            if (step != HealAfterShield) Check(step, good, first);
            else
            {
                health.CurrentHealthValue = before + 1;
                here = HurtRelics.Rests(Relic(Free)!);
                yield return Wait(NewsSec);
                Order("did-ready", Free);
                yield return Within(LimitSec, () => GuestSays() != "");
                Check(step, good && here && GuestSays() == Went, $"{first}; then it was healed by 1: on the host it {(here ? Went : Not)}, on the guest it {GuestSays()}");
            }
            health.shieldStat.CurrentValue = 0f;
            health.shieldStat.ModifiedValue = most;
            health.CurrentHealthValue = Mathf.RoundToInt(WholeHealth); // the relic has seen the blow now, on both
            yield return Wait(NewsSec);
        }

        private void Check(string name, bool good, string detail)
        {
            if (good) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way

        // A ball that hangs over the wizard and touches nobody; the relic knows it as an enemy's.
        private void HangShot(Item relic)
        {
            _shot = UnityEngine.Object.Instantiate(Fireball.Prefab, Wizard(Guest).transform.position + 3f * Vector3.up, Quaternion.identity).GetComponent<Fireball>();
            _shot.enabled = false; // it bursts at the end, and stays where it is until the next order
            foreach (var edge in _shot.GetComponentsInChildren<Collider2D>(true)) edge.enabled = false;
            Shots((DestroyEnemyProjectilesOnHit)relic).Clear();
            Shots((DestroyEnemyProjectilesOnHit)relic).Add(_shot);
            _hadShot = true;
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(Guest) == null || ObeysStop(order, isNew)) return;
            if (order[1] == "no-slow")
            {
                if (!Test.IsHostRole && Slowed() == null) Answer(order, Ready);
                return;
            }
            if (order[1] == "strong-slow" || order[1] == "slow")
            {
                if (Test.IsHostRole || !isNew) return;
                if (order[1] == "strong-slow") SlowDown();
                else Diagnostics.SyncRecorder.StepOver(StrongHere);
                Answer(order, order[1] == "slow" ? Slow() : Ready);
                return;
            }
            // In versus nobody tells a guest of a relic that comes in the middle of a match, for in play none does.
            if (Versus && !Test.IsHostRole && (order[1] == "rest" || order[1] == "ready") && Relic(order[2]) == null) Wizard(Guest).inventory.AddItem(order[2], false, true);
            if (order[1] == "off")
            {
                if (Test.IsHostRole) return;
                if (isNew && Versus) Wizard(Guest).inventory.RemoveItem(order[2], true, false);
                if (Relic(order[2]) == null) Answer(order, Ready);
                return;
            }
            var relic = Relic(order[2]);
            if (relic == null) return;
            if (order[1] == "rest" && TakesShots(order[2]) && !_hadShot) HangShot(relic);
            if (order[1] == "ready" && _shot != null) UnityEngine.Object.Destroy(_shot.gameObject);
            if (Test.IsHostRole) return;
            _went |= HurtRelics.RestEnds(relic) > _rests + 0.25f * HurtRelics.WholeRest(relic);
            switch (order[1])
            {
                case "rest":
                    if (GuestReady(order, isNew)) break;
                    Diagnostics.SyncRecorder.StepApart("a relic rests on the guest only");
                    HurtRelics.BeginRest(relic);
                    HurtRelics.ShortenRest(relic, 0.5f);
                    Leave(relic);
                    _done = order[order.Length - 1];
                    Answer(order, Ready);
                    break;
                case "ready":
                    if (GuestReady(order, isNew)) break;
                    Diagnostics.SyncRecorder.StepApart("a relic is ready on the guest only");
                    HurtRelics.EndRest(relic);
                    Leave(relic);
                    _done = order[order.Length - 1];
                    Answer(order, Ready);
                    break;
                case "did-rest":
                    if (isNew) Answer(order, !_went ? Not : TakesShots(order[2]) && _shot != null && _shot.gameObject.activeInHierarchy && !Burst(_shot) ? ShotStays : Went);
                    break;
                case "did-ready":
                    if (isNew) Answer(order, _went ? Went : Not);
                    break;
            }
        }

        private void Leave(Item relic)
        {
            _rests = HurtRelics.RestEnds(relic);
            _went = false;
        }

        private string _done = "";
        private bool GuestReady(string[] order, bool isNew) => !isNew && _done == order[order.Length - 1]; // the relic may come later than the order; its number is the last word
    }
}
#endif
