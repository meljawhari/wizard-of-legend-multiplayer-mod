#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;
using Saw = WolMultiplayer.AutoTest.EdgeWatch.Saw;

namespace WolMultiplayer.AutoTest
{
    // Who has an outline and who never, with the option "Outlines" at "Players and Enemies". EdgeWatch looks in every frame on every screen; these tests bring about what is rare, and count it.
    // clear-view-who          a mimic lies there as a chest and a coffin stands shut; rogues hide and strike; each wizard has a minion, which has no edge in co-op; the guest's wizard falls
    //                         and its ghost is there; then a floor further; then the last boss, form after form; at the end the choices You and Off
    // clear-view-versus-who   the wizards leave likenesses of ice and clones behind and have minions: a likeness has the edge of its wizard, a minion the thin one; two wizards on one spot
    // In both a while with every signature ready: each wizard keeps its edge, with the game's own ring inside of it; in versus also their clones and likenesses, which show the same. In
    // clear-view-who the armor of the super rogue and the last boss besides. recordings_<role>/ready-*.png in the folder of the run: a picture of each for a person.
    // Meanwhile each wizard puts on a mask, which shows the ring of its wizard from the first picture on (new-mask-has-the-sign, only-who-may).
    // Without the rule for masks: in ClearView.cs Around with the mask's own picture as the last word of its second Follow: both fail by only-who-may.
    // Without the rules: in ClearView.cs Follow with "if (_OutlineColor2 is lit) return false;" at its beginning: both fail by ready-keeps-its-edge and only-who-may; in ClearView.cs IsSecret with "return false" at its beginning: clear-view-who fails; Likenesses with "return;": clear-view-versus-who fails.
    [Scenario("clear-view-who", 0)]
    [Scenario("clear-view-versus-who", 1)]
    internal sealed class ClearViewWhoProof : SoakSession
    {
        private const string FirstFloor = "IceBossLevel", NextFloor = "FireBossLevel", LastFloor = "FinalBossLevel";
        private const float LieSec = 3f, HideSec = 20f, LookSec = 2f, FarAway = 9f, VersusSec = 20f, FormSec = 30f, ReadySec = 4f, ReadyFightSec = 10f;
        private const string Mask = "DamageUpAtLowHealth";
        private const int Masks = 3; // times
        private const float WornSec = 0.7f;
        private const int Turns = 10; // each of the five enemies twice
        private static readonly string[] MinionsOf = { "UseFireMinion", "UseWaterMinion", "UseEarthMinion", "UseWindMinion" };
        private static readonly string[] SeekersOf = { "UseFlameSeekers", "SummonIceSeekers", "UseThunderSeekers", "UseChaosMinion" };

        private readonly StageFile _order = new StageFile("clear-view-who");
        private readonly int _before;
        private BossRoomEventHandler? _room;
        private string _seen = "", _dash = "";
        private bool _armed;
        private int _bossesShown;
        private bool _full; // host: every meter is kept full
        private readonly Diagnostics.BackgroundSave _disk = new Diagnostics.BackgroundSave();
        private ReadyPictures? _taker;
        private readonly HashSet<string> _pictures = new HashSet<string>();

        public ClearViewWhoProof(IScenarioHost test, int versus) : base(test, versus == 1)
        {
            _before = Settings.GetInt(ClearView.SettingId);
            _bot.Everything = true;
            EdgeWatch.Closely = true;
            if (test.IsHostRole) _order.Clear();
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            _order.Write("3 IceDash");
            yield return Versus ? InVersus() : InCoop();
            _order.Write("1");
            yield return Wait(LookSec);
            _order.Write("0");
            yield return Wait(LookSec);
        }

        private IEnumerator InCoop()
        {
            yield return Load(FirstFloor);
            yield return Free();
            Vector2 middle = SpellSweepProof.OpenPlace(_room!.transform.Find("BossSpawnPosition").position);
            foreach (int slot in Party()) HostPlaces.Put(GameController.playerScripts[slot], middle + new Vector2(1.5f * slot, 0f));
            yield return AllReady(ReadySec);
            var chest = Call("MimicEnemy", middle + FarAway * Vector2.left);
            var coffin = Call("Coffin", middle + FarAway * Vector2.right);
            yield return Wait(LieSec);
            foreach (var one in new[] { chest, coffin })
                if (one != null) yield return Fell(one, "enemy-dies");
            HarmlessEnemy.Make(Call("Knight", middle + 4f * Vector2.up));
            Say.Mode = BotMode.Fight; // the wizards call their minions, which have no edge in co-op
            yield return Until("helpers-stand", 20f, () => EdgeWatch.Of(Saw.NoHelper) > 0);
            yield return Wait(LookSec);
            Say.Mode = BotMode.Idle;
            foreach (var one in LivingEnemies().ToArray()) yield return Fell(one, "enemy-dies");
            foreach (string kind in new[] { "Rogue", "FlameRogue", "SuperRogue", "Archer", "Knight" }) HarmlessEnemy.Make(Call(kind, middle + 4f * Vector2.up));
            Say.Mode = BotMode.Stroll; // nobody strikes them, so they hide as long as they like
            for (int i = 0; i < Turns; i++) // one after the other: the rogues hide, and the others show the game's own sign before they strike
            {
                yield return Wait(HideSec / Turns);
                var all = LivingEnemies().OfType<Enemy>().ToArray();
                if (all.Length > 0) Order(all[i % all.Length]);
            }
            Say.Mode = BotMode.Idle;
            foreach (var one in LivingEnemies().ToArray()) yield return Fell(one, "enemy-dies");
            yield return Kill(1);
            yield return Wait(LookSec);
            yield return Load(NextFloor);
            yield return Free();
            yield return Wait(LookSec);
            yield return Load(LastFloor);
            yield return Until("free-to-walk", 15f, () => !AnyPaused());
            // Walking in brings him: beside the middle of the door, something round stands there.
            Gather(SceneThings.One<BossRoomEventHandler>().GetComponent<Collider2D>().bounds.center + 2f * Vector3.right);
            Say.Mode = BotMode.Confirm; // his speeches
            yield return Until("first-form-fights", FormSec, () => Fighting(first: true) != null);
            Say.Mode = BotMode.Idle;
            yield return Wait(LookSec);
            if (Fighting(first: true) is Entity boss) yield return Fell(boss, "form-ends");
            Say.Mode = BotMode.Confirm;
            yield return Until("second-form-fights", FormSec, () => Fighting(first: false) != null);
            Say.Mode = BotMode.Idle;
            yield return Wait(LookSec);
        }

        private IEnumerator InVersus()
        {
            yield return Load(Arena.Scene);
            yield return Bell();
            Say.Mode = BotMode.Fight;
            yield return Until("minion-of-each-stands", 40f, MinionOfEach); // they last some seconds, and the bots call them again
            yield return Wait(VersusSec);
            // Nothing but the dash between the blows, so that the signature stays ready. The meter stays full over both: one that is empty for half a second only is taken for a signature given back.
            _order.Write("3 IceDash ready");
            yield return AllReady(ReadyFightSec, "3 ChaosCloneDash ready");
            _order.Write("3 ChaosCloneDash");
            yield return Wait(VersusSec);
            _order.Write("2 ChaosCloneDash"); // the likenesses have their edge at Players too, and the minions none
            yield return Wait(VersusSec / 2f);
            Say.Mode = BotMode.Idle;
            _order.Write("3 ChaosCloneDash");
            yield return Wait(1f);
            foreach (int slot in Party()) HostPlaces.Put(GameController.playerScripts[slot], Vector2.zero);
            yield return Wait(LookSec);
        }

        // A full meter is a ready signature, on every screen; an empty one ends it.
        private IEnumerator AllReady(float seconds, string then = "")
        {
            _full = true;
            yield return Until("signatures-ready", 10f, () => Party().All(slot => GameController.playerScripts[slot].overdriveReady));
            yield return Wait(seconds);
            for (int i = 0; i < Masks; i++)
            {
                foreach (int slot in Party()) FoundRelic.Only(slot, Mask, Mask);
                yield return Wait(WornSec);
                if (Versus) break; // in the arena nobody loses a relic, so the host tells no guest of one that is gone (RunRestore.InRun): it stays on
                foreach (int slot in Party()) FoundRelic.Only(slot, "", Mask);
                yield return Wait(WornSec);
            }
            if (then != "")
            {
                _order.Write(then);
                yield return Wait(seconds);
            }
            _full = false;
            foreach (int slot in Party()) GameController.playerScripts[slot].OverdriveProgress = 0f;
            yield return Wait(0.5f);
        }

        private static FinalBoss? Fighting(bool first) => FindBoss() is FinalBoss his && his.chaosMode == first && !(his.fsm?.currentState is FinalBoss.FinalBossIntroState) ? his : null;

        private bool MinionOfEach() => Party().All(slot => EnemyStateSync.Puppets.Any(one => one != null && one.Entity is BasicMinion minion && minion.health.CurrentHealthValue > 0 && EdgeWatch.OwnerOf(minion) == slot));

        private void Show(string what)
        {
            if (_pictures.Add(what)) Picture.Take("outline-" + what);
        }

        private object Free() => Until("wizards-free", 30f, () => GameController.playerScripts[0].fsm.currentStateName != "Paused" && (_room != null || ActiveScene.Name == LastFloor));

        private static void Order(Enemy enemy)
        {
            string state = enemy.fsm.HasState("Stealth") ? "Stealth" : "Attack";
            if (enemy.fsm.currentStateName != "Chase") return; // the game itself goes there only from its chase: one that was struck just then showed its armor break on one screen only
            if (enemy.fsm.HasState(state) && enemy.UpdateTargetInfo(-1f, false) != null) enemy.fsm.ChangeState(state, true);
        }

        private static Enemy Call(string kind, Vector2 at) => Enemy.Spawn(kind, Ground.Near(at) ?? at, Level.levelContainer, false, kind != "MimicEnemy" && kind != "Coffin", false, true, false);

        protected override void EachFrame()
        {
            if (!Versus && (ActiveScene.Name == FirstFloor || ActiveScene.Name == NextFloor))
            {
                if (_room == null) _room = SceneThings.One<BossRoomEventHandler>();
                if (_room != null) _room.GetComponent<Collider2D>().enabled = false; // no boss there
            }
            if (Test.IsHostRole && Say.Mode == BotMode.Fight)
                foreach (int slot in Party()) // nobody falls in the fight
                    if (GameController.playerScripts[slot] is Player wizard && !wizard.IsDead) wizard.health.CurrentHealthValue = (int)wizard.health.healthStat.ModifiedValue;
            if (Test.IsHostRole && _full)
                foreach (int slot in Party())
                    if (GameController.playerScripts[slot] is Player wizard && !wizard.IsDead) wizard.OverdriveProgress = 100f;
            _disk.Poll();
            if (_taker == null)
            {
                _taker = new GameObject("outlines of who is ready").AddComponent<ReadyPictures>();
                _taker.Proof = this;
                Object.DontDestroyOnLoad(_taker.gameObject);
            }
            // For a person: what a minion's and the last boss's edge look like, the first time that they are there.
            if (ClearView.DrawnOf[(int)Edge.Helper] > 0) Show("helper");
            if (EdgeWatch.Bosses > _bossesShown) Show("boss-" + ++_bossesShown);
            string order = _order.Read();
            if (order == "") return;
            string[] words = order.Split(' ');
            if (order != _seen)
            {
                _seen = order;
                Settings.Set(ClearView.SettingId, ClearView.Choices[int.Parse(words[0])]);
                _bot.Everything = words.Length < 3;
                _bot.Spell = "Skill1"; // the dash
                if (words.Length > 1 && words[1] != _dash)
                {
                    _dash = words[1];
                    _armed = false;
                }
            }
            var own = GameController.playerScripts == null ? null : GameController.playerScripts[InputCapture.LocalSlot];
            if (_armed || _dash == "" || own == null || own.assignedSkills == null || LoadingScreen.loading || own.IsDead) return;
            _armed = true;
            var hand = own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            string[] others = { _dash, MinionsOf[InputCapture.LocalSlot], SeekersOf[InputCapture.LocalSlot] };
            for (int i = 0; i < others.Length; i++) Wardrobe.Put(hand, 1 + i, new RunArcana { Id = others[i], Upgraded = false });
            PlayerConfigSync.GiveArcana(own, hand, PlayerConfigSync.ArcanaOf(own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        // Reads the screen as the last thing of a frame: who is ready, once together, once with an armored enemy, once beside each kind of likeness.
        private sealed class ReadyPictures : MonoBehaviour
        {
            private const float AfterSec = 1f; // the sparks with which it gets ready are gone
            internal ClearViewWhoProof Proof = null!;
            private readonly HashSet<string> _taken = new HashSet<string>();
            private int _likenesses, _armored;
            private float _readySince = -1f;

            private void OnGUI()
            {
                GUI.depth = -10000; // above all others
                if (Event.current.type != EventType.Repaint || LoadingScreen.loading) return;
                int likenesses = EdgeWatch.Of(Saw.ReadyLikeness), armored = EdgeWatch.Of(Saw.Armored);
                bool likeness = likenesses > _likenesses, armor = armored > _armored;
                _likenesses = likenesses;
                _armored = armored;
                if (armor) Take("armor");
                var wizards = GameController.playerScripts;
                var own = wizards == null ? null : wizards[InputCapture.LocalSlot];
                if (own == null || !own.overdriveReady) { _readySince = -1f; return; }
                if (_readySince < 0f) _readySince = Time.time;
                if (Time.time - _readySince < AfterSec) return;
                if (likeness) Take("beside-" + Proof._dash);
                else if (!GameController.pvpOn) Take("together");
            }

            private void Take(string what)
            {
                if (!_taken.Add(what)) return;
                var shot = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                shot.ReadPixels(new Rect(0f, 0f, Screen.width, Screen.height), 0, 0);
                byte[] picture = shot.EncodeToPNG();
                Destroy(shot);
                string folder = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "wol-recordings"), path = System.IO.Path.Combine(folder, "ready-" + what + ".png");
                Proof._disk.Start(() =>
                {
                    System.IO.Directory.CreateDirectory(folder);
                    System.IO.File.WriteAllBytes(path, picture);
                }, error => { if (error != null) Proof.Test.Note("picture-not-written", error); });
            }
        }

        private static readonly Saw[] ReadyInCoop = { Saw.ReadyOwn, Saw.ReadyFriend, Saw.Armored }, ReadyInVersus = { Saw.ReadyOwn, Saw.ReadyOpponent, Saw.ReadyLikeness };

        // What has to have been there on this screen, or the looks say nothing of it.
        private static readonly Saw[] InCoopSeen = { Saw.Own, Saw.Friend, Saw.Enemy, Saw.Chest, Saw.Still, Saw.Hidden, Saw.NoHelper, Saw.DeadWizard, Saw.Ghost, Saw.GamesSign, Saw.Boss, Saw.Off };
        private static readonly Saw[] InVersusSeen = { Saw.Own, Saw.Opponent, Saw.Helper, Saw.LikeOther, Saw.LikeOwn, Saw.NoHelper, Saw.Apart, Saw.Off };

        protected override void Judge(bool isHost)
        {
            Settings.Set(ClearView.SettingId, ClearView.Choices[_before]);
            _disk.Finish(5000);
            if (_taker != null) Object.Destroy(_taker.gameObject);
            var ready = Versus ? ReadyInVersus : ReadyInCoop;
            string counted = string.Join(", ", ready.Select(one => one + " " + EdgeWatch.Of(one)).ToArray());
            var without = ready.Where(one => EdgeWatch.Of(one) == 0).ToArray();
            if (EdgeWatch.Of(Saw.Look) > 0 && without.Length == 0) Test.Pass("ready-keeps-its-edge", counted);
            else Test.Fail("ready-keeps-its-edge", "some had no edge of ours while the game's two rings were lit: " + counted);
            Test.None("signs-are-to-be-seen", EdgePixels.SignsUnseen, EdgePixels.Signs, "edges hide the game's own sign: " + EdgePixels.Summary);
            int masks = EdgeWatch.Of(Saw.NewMask);
            if (masks > 0) Test.Pass("new-mask-has-the-sign", $"{masks} pictures with a mask that had no ring of the game yet; what our edge showed there is judged by only-who-may");
            else Test.Fail("new-mask-has-the-sign", "nothing was tested: no mask was seen before the game gave it the ring of its wizard");
            var missing = (Versus ? InVersusSeen : InCoopSeen).Where(one => EdgeWatch.Of(one) == 0).Select(one => one.ToString()).ToArray();
            if (EdgeWatch.Of(Saw.Look) > 0 && missing.Length == 0) Test.Pass("all-were-there", EdgeWatch.Summary);
            else Test.Fail("all-were-there", $"nothing was tested of {string.Join(", ", missing)}; {EdgeWatch.Summary}");
            if (!Versus)
            {
                if (EdgeWatch.Bosses > 1) Test.Pass("boss-changes-form", $"{EdgeWatch.Bosses} forms of the last boss had an edge");
                else Test.Fail("boss-changes-form", $"{EdgeWatch.Bosses} forms of the last boss had an edge, and he was to change once");
            }
            Test.None("edges-are-to-be-seen", EdgePixels.Unseen, EdgePixels.Kinds, "ways of drawing a body show no edge: " + EdgePixels.Summary);
            Test.None("no-body-twice", EdgePixels.Doubled, EdgePixels.Kinds, "copies show the body too: " + EdgePixels.Summary);
            Test.None("no-body-twice-can-tell", EdgePixels.CannotTell, EdgePixels.Tried, "copies that showed their body on purpose were not found out: " + EdgePixels.Summary);
            Test.None("only-who-may", EdgeWatch.Wrong, EdgeWatch.Of(Saw.Look), "looks were wrong, the first: " + EdgeWatch.First);
        }
    }
}
#endif
