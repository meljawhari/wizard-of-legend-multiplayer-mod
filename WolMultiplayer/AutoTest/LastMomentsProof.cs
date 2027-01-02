#if DEBUG
using System;
using System.Collections;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // last-moments   in an empty boss room: what something shows in its last moment is seen by the guest too
    //   chest-sparkles   the host opens a chest right after it was dropped, before its sparkle. Both screens must show that, once
    //   chests-side-by-side   two enemies that fell side by side leave a chest each, 0.3 units apart, in one frame: one becomes a party chest and the
    //                    other stays plain. The guest must have the same two at the same places
    //   armor-breaks     a super knight loses its armor and dies in the same moment. The guest must see the armor break
    //   outline-after    a super rogue has healed itself and puts its armor on again: the outline that says so is there on both screens, as often
    //   heals-as-often   a super rogue heals itself, wounded, wounded and with doubled heals, and at full health, where it is over after two
    //                    frames: as many numbers and sounds on both screens, as many of them doubled, and the same amount. The guest's copy heals nothing by its own count
    //   burn-before-its-enemy  the guest hears of a knight only after the news that it burns and of a blow on it: it burns there and shows the number
    //   rogue-hides-at-once   three super rogues hide, each up to 10 units away. The guest's copy is there in one picture and does not glide. Without
    //                    SuperRogueStealthState in EnemyStateSync.Teleports it was in between for two or three pictures
    //   orbs-called-at-once   the same for the orbs that a super summoner calls around itself. Without entry.IsPut in EnemyStateSync.Jumps they glide
    //   orbs-called-into-a-line   the same into a line, where each stands for one frame and winds up. As above, and also without the PutGoal in the KeepEnded of OnStateChange:
    //                    the guest hears of the wind-up alone
    //   armor-breaks-again   the armor of a super summoner is off, and the last of his orbs falls: it breaks once more for all to see, on both screens. Without ArmorFellAgain in
    //                    EnemyArmor.LastMinionLeft the guest sees it once
    //   buyer-falls-host, -guest   (LastMomentsFalls.cs) a wizard with 5 health and the relic that pays with health what is missing buys something 30 gold too
    //                    dear, and the other player presses for it 0.1 s later: the buyer lies there with the relic, the purse is empty, the shelf is sold once
    //   both-fall-with-rings   both fall in one frame, each with a ring that brings it back, and both ask for it: both stand, both rings are used up, the run is
    //                    not over, and one portal opens, for the second. Without AnotherStood in Spectate.ShowReturn: two on the guest
    // Up to three knights: one that has just dropped its armor by itself on the guest has none left to break.
    //
    // Without the fixes: ChestSyncPatch.cs without Opens: chest-sparkles fails. EnemyStateSync.cs, Die without
    // FallsBeforeDeath: armor-breaks fails. ChestSyncPatch.Find with the newest within reach in place of the nearest (every distance 0): chests-side-by-side
    // fails, both plain on the guest. EnemyStatusSync.ArrivalOf with "Gone" for a ToCome: burn-before-its-enemy fails, no flames; HitNumbers.Show without the
    // "_early.Add": the number is missing. EnemyArmor.cs, EndsOutline with "return false": outline-after fails.
    // EnemyHeals.cs, Heal with "_isCopy = false" (the copy heals by its own count again): heals-as-often fails,
    // with heals of the guest's own. The host's numbers alone would not show it: a copy's heal shows none.
    // Co-op only: versus has neither chests nor enemies.
    [Scenario("last-moments")]
    internal sealed partial class LastMomentsProof : SweepSession, IAutoTestScenario
    {
        private const string Room = "IceBossLevel", Kind = "SuperKnight", Chest = "chest", Armor = "armor", Outline = "outline", Often = "heals", Pair = "chests", Burns = "burns", Burnt = "burnt",
                             Rogue = "SuperRogue", Heals = "Regen";
        private const int Times = 3, Wound = 50; // healed in a bit more than a second
        private const float HealSec = 15f;
        private const float LimitSec = 20f, ShownSec = 4f, ArmoredSec = 1.5f, AtOnceSec = 0.05f;
        private const int Knights = 3;
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("LastMoments", true, 0);
        private int _before; // guest

        public LastMomentsProof(IScenarioHost test) : base(test, false)
        {
            HoldTheKnight();
            WatchFalls();
            WatchArmor();
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Room);
            yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            Vector2 middle = SceneThings.One<BossRoomEventHandler>().transform.Find("BossSpawnPosition").position;
            yield return OpenAtOnce(middle);
            yield return TwoChests(middle + 4.5f * Vector2.left);
            yield return BurnsBeforeItComes(middle);
            yield return DieWithoutArmor(middle);
            yield return OutlineAfterAttack(middle);
            yield return HealsAsOften(middle);
            yield return RoguesHide(middle);
            yield return OrbsAreCalled(middle);
            yield return ArmorBreaksAgain(middle);
            yield return Falls(middle); // last: from here on the wizards stand in the middle
            yield return Wait(1.5f);
        }

        private IEnumerator OpenAtOnce(Vector2 at)
        {
            Order(Chest);
            yield return Until("guest-looks-at-chests", LimitSec, () => GuestSays() == "0");
            int before = ChestSyncPatch.SparklesShown;
            float[] chances = ChestSyncPatch.SetChances(0f, 0f, 0f);
            var chest = ((GameObject)UnityEngine.Object.Instantiate(TreasureChest.Prefab, at, Quaternion.identity)).GetComponent<TreasureChest>();
            chest.lootTableName = "TreasureChest";
            chest.dropLoot = false; // nothing is to lie around
            ChestSyncPatch.HostDropped(at);
            yield return Wait(AtOnceSec);
            ChestSyncPatch.SetChances(chances[0], chances[1], chances[2]);
            int byItself = ChestSyncPatch.SparklesShown - before;
            // Without loot in it the game opens it in silence. The guest shows a chest that is opened, as always.
            Diagnostics.SyncRecorder.StepApart(EmptyChest, fewer: "snd/StandardChestOpen,cos/ConfettiEffect");
            chest.Break();
            Diagnostics.SyncRecorder.StepOver(EmptyChest);
            yield return Within(ShownSec, () => GuestSays() != "0");
            yield return Wait(1f);
            int here = ChestSyncPatch.SparklesShown - before;
            Check("chest-sparkles", here == 1 && GuestSays() == "1", $"{here} on the host ({byItself} before it was opened), {GuestSays()} on the guest");
        }

        private const string EmptyChest = "a chest without loot is opened on this screen";
        private const float Apart = 0.3f;
        private static string Text(float v) => (Mathf.Round(10f * v) / 10f + 0f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

        private IEnumerator TwoChests(Vector2 at)
        {
            Vector2 second = at + Apart * Vector2.right;
            float[] chances = ChestSyncPatch.SetChances(2f, 0f, 0f); // compared with a number from 0 to 1
            foreach (Vector2 place in new[] { at, second })
            {
                var chest = ((GameObject)UnityEngine.Object.Instantiate(TreasureChest.Prefab, place, Quaternion.identity)).GetComponent<TreasureChest>();
                chest.lootTableName = "TreasureChest";
                chest.preventElemental = place == second; // that one can become no party chest either
                ChestSyncPatch.HostDropped(place);
            }
            yield return Wait(AtOnceSec);
            ChestSyncPatch.SetChances(chances[0], chances[1], chances[2]);
            yield return Wait(1f);
            string here = ChestsAt(at), wanted = $"party 0.0 0.0, plain {Text(Apart)} 0.0";
            Order(Pair, at.x.ToString("R", System.Globalization.CultureInfo.InvariantCulture), at.y.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            yield return Within(LimitSec, () => GuestSays() == here);
            Check("chests-side-by-side", here == wanted && GuestSays() == here, $"{here} on the host, {GuestSays()} on the guest" + (here == wanted ? "" : $"; nothing was tested, the host was to have {wanted}"));
        }

        private static string ChestsAt(Vector2 at)
        {
            var all = Array.FindAll(SceneThings.All<TreasureChest>(), c => Vector2.Distance(c.transform.position, at) < 1f);
            Array.Sort(all, (a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
            return string.Join(", ", Array.ConvertAll(all, c => $"{(c is TreasureChestParty ? "party" : c is TreasureChestElemental ? "elemental" : "plain")} {Text(c.transform.position.x - at.x)} {Text(c.transform.position.y - at.y)}"));
        }

        private IEnumerator DieWithoutArmor(Vector2 at)
        {
            Order(Armor);
            yield return Until("guest-looks-at-armor", LimitSec, () => GuestSays() == "0");
            int knights = 0;
            while (knights < Knights && GuestSays() == "0")
            {
                Test.Moments.Forget();
                knights++;
                var knight = (MiniBoss)Enemy.Spawn(Kind, at, Level.levelContainer, false, true, false, true, false);
                yield return Until("knight-is-known", LimitSec, () => EnemyStateSync.HasId(knight) && knight.fsm != null && knight.fsm.currentState != null);
                yield return Wait(1f);
                float until = Time.unscaledTime + ArmoredSec;
                yield return Within(ArmoredSec + 1f, () =>
                {
                    knight.AllowHurtState(false, true, false);
                    return Time.unscaledTime >= until;
                });
                knight.AllowHurtState(true, false, false);
                if (knight != null) knight.health.TakeDamage(new AttackInfo { skillID = "LastMoments", damage = 99999 });
                yield return Until("knight-is-dead", LimitSec, () => knight == null || knight.fsm.currentStateName == "Dead");
                yield return Within(ShownSec, () => GuestSays() != "0");
            }
            Check("armor-breaks", GuestSays() == "1", $"{knights} knights fell with their armor, the guest saw it break {GuestSays()} times");
        }

        private IEnumerator OutlineAfterAttack(Vector2 at)
        {
            Order(Outline);
            yield return Until("guest-looks-at-outlines", LimitSec, () => GuestSays() == "0");
            var rogue = (MiniBoss)Enemy.Spawn(Rogue, at, Level.levelContainer, false, true, false, true, false);
            yield return Until("rogue-is-known", LimitSec, () => EnemyStateSync.HasId(rogue) && rogue.fsm != null && rogue.fsm.currentState != null);
            yield return Wait(1f);
            _outlines = 0;
            _healed = _counted = false;
            for (int i = 0; i < Times; i++)
            {
                yield return Until("rogue-is-free", LimitSec, () => { CountOutlines(rogue); return !EnemyKept.Attacks(rogue.fsm.currentState); }); // not out of a blow of its own
                rogue.health.CurrentHealthValue -= Wound;
                rogue.fsm.ChangeState(Heals, true);
                yield return Until("rogue-heals", HealSec, () => { CountOutlines(rogue); return rogue.fsm.currentStateName != Heals; });
                yield return Within(ShownSec / 2f, () => { CountOutlines(rogue); return false; }, orNot: "it only looks for that long");
            }
            int here = _outlines;
            string there = GuestSays();
            foreach (var enemy in SceneThings.All<Enemy>()) enemy.health.TakeDamage(new AttackInfo { skillID = "LastMoments", damage = 99999 });
            Check("outline-after", here > 0 && there == here.ToString(), $"after {Times} healings: {here} times on the host, {there} times on the guest");
        }

        private IEnumerator HealsAsOften(Vector2 at)
        {
            var rogue = (MiniBoss)Enemy.Spawn(Rogue, at, Level.levelContainer, false, true, false, true, false);
            yield return Until("second-rogue-is-known", LimitSec, () => EnemyStateSync.HasId(rogue) && rogue.fsm != null && rogue.fsm.currentState != null);
            yield return Wait(1f);
            Order(Often);
            yield return Until("guest-counts-heals", LimitSec, () => GuestSays() == NoHeal);
            _heals = HealsNow();
            for (int i = 0; i < Times; i++)
            {
                bool wounded = i < Times - 1;
                yield return Until("rogue-is-free-again", LimitSec, () => !EnemyKept.Attacks(rogue.fsm.currentState));
                HealRoll.TestRoll = i == 1 ? HealRoll.Doubled : HealRoll.Plain;
                rogue.health.CurrentHealthValue = (int)rogue.health.healthStat.ModifiedValue - (wounded ? Wound : 0);
                rogue.fsm.ChangeState(Heals, true);
                yield return Until("rogue-heals-again", HealSec, () => rogue.fsm.currentStateName != Heals);
                HealRoll.TestRoll = null;
                yield return Wait(ShownSec / 2f);
            }
            string here = HealsSince(_heals), there = GuestSays();
            foreach (var enemy in SceneThings.All<Enemy>()) enemy.health.TakeDamage(new AttackInfo { skillID = "LastMoments", damage = 99999 });
            Check("heals-as-often", here != NoHeal && there == here, $"{Times} healings: {here} on the host, {there} on the guest");
        }

        private const string NoHeal = "0 heals, 0 doubled, 0 health, 0 by a copy itself";
        private int[] _heals = new int[4];

        private static int[] HealsNow() => new[] { HitNumbers.EnemyHealed, HitNumbers.EnemyDoubled, HitNumbers.EnemyHealth, EnemyHeals.OwnOnGuest };

        private static string HealsSince(int[] before)
        {
            int[] now = HealsNow();
            return $"{now[0] - before[0]} heals, {now[1] - before[1]} doubled, {now[2] - before[2]} health, {now[3] - before[3]} by a copy itself";
        }

        // Once for each healing: until the next attack drops the armor, it is on and drawn.
        private int _outlines;
        private bool _healed, _counted;

        private void CountOutlines(MiniBoss? rogue)
        {
            if (rogue == null || rogue.fsm == null || rogue.fsm.currentState == null) return;
            if (rogue.fsm.currentStateName == Heals)
            {
                _healed = true;
                _counted = false;
                return;
            }
            if (!_healed || _counted) return;
            if (EnemyArmor.IsOff(rogue)) _healed = false;
            else if (rogue.spriteRenderer.material.GetColor("_OutlineColor").a > 0f)
            {
                _counted = true;
                _outlines++;
            }
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            CloseDoor();
            if (ObeyFalls(order, isNew)) return;
            foreach (int slot in new[] { 0, Guest })
                if (!Wizard(slot).health.deathProof.CurrentValue) Wizard(slot).health.deathProof.AddMod(_survive);
            if (!Test.IsHostRole && order[1] == Outline)
            {
                if (isNew) _outlines = 0;
                CountOutlines(SceneThings.One<SuperRogue>());
                Answer(order, _outlines.ToString());
                return;
            }
            if (!Test.IsHostRole && order[1] == Often)
            {
                if (isNew) _heals = HealsNow();
                Answer(order, HealsSince(_heals));
                return;
            }
            if (!Test.IsHostRole && (order[1] == Burns || order[1] == Burnt))
            {
                ObeyBurns(order, isNew);
                return;
            }
            if (!Test.IsHostRole && order[1] == Pair)
            {
                Answer(order, ChestsAt(new Vector2(float.Parse(order[2], System.Globalization.CultureInfo.InvariantCulture), float.Parse(order[3], System.Globalization.CultureInfo.InvariantCulture))));
                return;
            }
            if (!Test.IsHostRole && order[1] == ArmorAgain)
            {
                if (isNew) _armorBroke = 0;
                var summoner = SceneThings.One<SuperSummoner>();
                Answer(order, $"{_armorBroke} {(summoner != null && EnemyArmor.IsOff(summoner) ? "off" : "on")}");
                return;
            }
            if (!Test.IsHostRole && order[1] == Puts)
            {
                if (isNew) ForgetPuts();
                WatchPuts(order[2]);
                Answer(order, $"{_puts} {_glides}");
                return;
            }
            if (Test.IsHostRole || (order[1] != Chest && order[1] != Armor)) return;
            int count = order[1] == Chest ? ChestSyncPatch.SparklesShown : EnemyArmor.FallsShown;
            if (isNew) _before = count;
            Answer(order, (count - _before).ToString());
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way

        private void Check(string name, bool good, string detail)
        {
            if (good) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }
    }
}
#endif
