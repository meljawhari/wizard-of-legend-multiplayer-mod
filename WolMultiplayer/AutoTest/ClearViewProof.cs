#if DEBUG
using System.Collections;
using System.IO;
using System.Linq;
using BepInEx;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // clear-view          in an empty boss room: the party stands with four enemies that strike nobody, then fights twenty,
    //                     who strike nobody either
    // clear-view-versus   in the arena: before the first step, then the round
    // Every screen writes itself down with each choice of the option "Outlines", four frames running: recordings_<role>/clear-<moment>-<choice>.png in the
    // folder of the run. So one sees the same moment four times. Each screen also counts who has an edge: at Off nobody, at You the own wizard only, at Players
    // every living wizard, and enemies only at the last choice.
    [Scenario("clear-view", 0)]
    [Scenario("clear-view-4p", 1)]
    [Scenario("clear-view-versus", 2)]
    [Scenario("clear-view-versus-4p", 3)]
    internal sealed class ClearViewProof : SoakSession
    {
        private const string FightScene = "IceBossLevel"; // its boss room is wide and empty
        private const int Choices = 4, Calm = 4, Thick = 20, Series = 3;
        private const float PicturesSec = 9f; // of one series, on all screens: written one after the other, and the harness takes its own
        private const float ArmedSec = 3f, FightSec = 3f;
        private static readonly string[] Kinds =
        {
            "Knight", "Rogue", "Archer", "Lancer", "SkeletonMage", "FrostKnight", "FlameRogue", "WindArcher", "ThunderLancer", "EarthMage",
        };
        // What covers much of the screen, different for each wizard.
        private static readonly string[][] Hands =
        {
            new[] { "SummonMeteorStrike", "UseChaosWeapons" }, new[] { "SummonTornado", "UseFireBeam" },
            new[] { "UseThunderDrop", "UseDragonBreath" }, new[] { "UseVacuumFlame", "UseShockNova" },
        };

        private const string RedFlash = "redflash"; // everybody flashes as after a blow, on each screen by itself

        private readonly StageFile _order = new StageFile("clear-view");
        private readonly int _before;
        private readonly Diagnostics.BackgroundSave _disk = new Diagnostics.BackgroundSave();
        private BossRoomEventHandler? _room;
        private Vector2 _middle;
        private string _seen = "";
        private int _series, _wrong, _right, _most;
        private string _firstWrong = "";
        private bool _armed;

        public ClearViewProof(IScenarioHost test, int kind) : base(test, kind >= 2)
        {
            _before = Settings.GetInt(ClearView.SettingId);
            _bot.Everything = true;
            if (test.IsHostRole) _order.Clear();
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            _order.Write("arm");
            yield return Load(Versus ? Arena.Scene : FightScene);
            yield return Versus ? Bell() : Until("wizards-free", 30f, () => GameController.playerScripts[0].fsm.currentStateName != "Paused");
            yield return Wait(ArmedSec);
            _middle = Versus ? Vector2.zero : SpellSweepProof.OpenPlace(_room!.transform.Find("BossSpawnPosition").position);
            if (!Versus)
            {
                foreach (int slot in Party()) HostPlaces.Put(GameController.playerScripts[slot], _middle + new Vector2(2.5f * (slot - 0.5f * Guests), 0f));
                Spawn(Calm);
            }
            yield return Wait(0.8f); // they come closer
            yield return Pictures("calm");
            foreach (int slot in Party()) HostPlaces.Put(GameController.playerScripts[slot], _middle + new Vector2(2.5f * (slot - 0.5f * Guests), 0f)); // some had walked into a pit
            yield return Wait(0.4f);
            yield return Pictures(RedFlash); // where the edges are hardest to see
            foreach (int slot in Party()) HostPlaces.Put(GameController.playerScripts[slot], _middle); // the own edge on top, the others' further out
            yield return Wait(0.8f);
            yield return Pictures("onespot");
            Say.Mode = BotMode.Fight;
            for (int i = 1; i <= Series; i++)
            {
                if (!Versus) Spawn(Thick - LivingEnemies().Count());
                yield return Wait(FightSec);
                yield return Pictures("fight" + i);
            }
            Say.Mode = BotMode.Idle;
            yield return Wait(1f);
        }

        private IEnumerator Pictures(string moment)
        {
            _order.Write("picture " + moment);
            yield return Wait(PicturesSec);
        }

        private void Spawn(int count)
        {
            for (int i = 0; i < count; i++)
            {
                float angle = 2f * Mathf.PI * (i + 0.5f) / count;
                Vector2 at = _middle + new Vector2(6f * Mathf.Cos(angle), 3f * Mathf.Sin(angle));
                var foe = Enemy.Spawn(Kinds[i % Kinds.Length], Ground.Near(at) ?? _middle, Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(foe); // they walk about and strike nobody: whether a crowd fights alike on all screens is asked by other tests
            }
        }

        protected override void EachFrame()
        {
            _disk.Poll();
            DebugMarkers.Hidden = true;
            if (!Versus && _room == null && SceneManager.GetActiveScene().name == FightScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false; // no boss: the fight is for the enemies that are called here
            if (Test.IsHostRole)
                foreach (int slot in Party()) // nobody falls while the pictures are taken
                    if (GameController.playerScripts[slot] is Player wizard && !wizard.IsDead) wizard.health.CurrentHealthValue = (int)wizard.health.healthStat.ModifiedValue;
            var own = GameController.playerScripts == null ? null : GameController.playerScripts[InputCapture.LocalSlot];
            if (!_armed && own != null && own.assignedSkills != null && !LoadingScreen.loading && _order.Read() != "")
            {
                _armed = true;
                var hand = own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
                for (int i = 0; i < 2; i++) Wardrobe.Put(hand, 2 + i, new RunArcana { Id = Hands[InputCapture.LocalSlot][i], Upgraded = false });
                PlayerConfigSync.GiveArcana(own, hand, PlayerConfigSync.ArcanaOf(own.stockSkill));
                PlayerConfigSync.Hurry();
            }
            Write();
            string order = _order.Read();
            if (order == _seen || _written < Choices) return;
            _seen = order;
            if (!order.StartsWith("picture ")) return;
            if (_taker == null)
            {
                _taker = new GameObject("clear-view pictures").AddComponent<Taker>();
                _taker.Proof = this;
            }
            _moment = order.Substring("picture ".Length);
            _choice = _written = 0;
            _from = Time.frameCount + 2;
            if (_moment == RedFlash)
                foreach (int slot in Party())
                    if (GameController.playerScripts![slot] is Player wizard && !wizard.IsDead) HitLooks.Flash(wizard.health);
            Settings.Set(ClearView.SettingId, ClearView.Choices[0]);
        }

        // Reads the screen as the last thing of a frame, each choice in a frame of its own.
        private sealed class Taker : MonoBehaviour
        {
            internal ClearViewProof Proof = null!;

            private void OnGUI()
            {
                GUI.depth = -10000; // above all others
                if (Event.current.type == EventType.Repaint) Proof.Look();
            }
        }

        private readonly Texture2D?[] _shots = new Texture2D?[Choices];
        private Taker? _taker;
        private string _moment = "";
        private int _choice = Choices, _from, _written = Choices;

        private void Look()
        {
            if (_choice >= Choices || Time.frameCount < _from) return;
            if (_choice != 0 && ClearView.StillMaking) return; // the pictures for the edges are made a few at a time: looked at when all have theirs
            var shot = _shots[_choice] = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            shot.ReadPixels(new Rect(0f, 0f, Screen.width, Screen.height), 0, 0);
            Count(_choice, _moment);
            _from = Time.frameCount + 1;
            if (++_choice < Choices) Settings.Set(ClearView.SettingId, ClearView.Choices[_choice]);
            else Picture.Take("clear-" + _moment); // what the window itself shows, with everybody's edge
        }

        private void Write()
        {
            if (_written >= _choice || _choice < Choices || Time.frameCount < _from) return;
            _from = Time.frameCount + 15;
            byte[] picture = _shots[_written]!.EncodeToPNG();
            string folder = Path.Combine(Paths.BepInExRootPath, "wol-recordings"), path = Path.Combine(folder, $"clear-{_moment}-{_written}.png");
            _disk.Start(() =>
            {
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(path, picture);
            }, error => { if (error != null) Test.Note("picture-not-written", error); });
            Object.Destroy(_shots[_written]);
            if (++_written == Choices) _series++;
        }

        private void Count(int choice, string moment)
        {
            int[] drawn = choice == 0 ? new int[ClearView.DrawnOf.Length] : ClearView.DrawnOf;
            int own = drawn[(int)Edge.Own], others = drawn[(int)Edge.Friend] + drawn[(int)Edge.Opponent], enemies = drawn[(int)Edge.Enemy];
            int there = ClearView.Shown;
            _most = Mathf.Max(_most, enemies);
            if (choice == 2) SayWhoHasNone(moment);
            bool good = choice == 0 ? there == 0
                : own <= 1 && (choice >= 2 || others == 0) && others <= Guests && (choice == 3 || enemies == 0) && (moment != "calm" || own == 1 && (choice == 1 || others == Guests));
            if (good) { _right++; return; }
            _wrong++;
            if (_firstWrong == "") _firstWrong = $"{moment}, {ClearView.Choices[choice]}: own {own}, others {others}, enemies {enemies}, copies shown {there}";
        }

        // A friend without one, and what the game shows of it just then.
        private void SayWhoHasNone(string moment)
        {
            foreach (var wizard in GameController.playerScripts)
            {
                if (wizard == null || ClearView.EdgeOf(wizard.spriteRenderer) != Edge.None) continue;
                var body = wizard.spriteRenderer;
                var its = body != null ? body.sharedMaterial : null;
                Test.Note("no-outline", $"{moment}: P{wizard.playerID} {wizard.fsm?.currentStateName}, " + (body == null || its == null ? "no picture" :
                    $"on={body.enabled && body.gameObject.activeInHierarchy} alpha={body.color.a:F2} picture={(body.sprite != null ? body.sprite.name : "none")} material={its.name} shader={its.shader.name}" +
                    (its.HasProperty("_OutlineColor2") ? $" rings={its.GetColor("_OutlineColor")} {its.GetColor("_OutlineColor2")} dissolve={its.GetFloat("_DissolveAmount"):F2}" : "")));
            }
        }

        protected override void Judge(bool isHost)
        {
            DebugMarkers.Hidden = false;
            _disk.Finish(5000);
            Settings.Set(ClearView.SettingId, ClearView.Choices[_before]);
            double us = ClearView.Frames == 0 ? 0 : ClearView.Ticks * 1e6 / System.Diagnostics.Stopwatch.Frequency / ClearView.Frames;
            Test.Note("measured", $"{us:F0} microseconds a frame in {ClearView.Frames} frames, at most {_most} enemies with an edge");
            string said = $"{_series} series of pictures, {_right} looks right, {_wrong} wrong; {_firstWrong}";
            if (_series == 0) Test.Fail("edges-as-chosen", "nothing was tested: no series of pictures was taken");
            else if (_wrong == 0 && (Versus || _most > 0)) Test.Pass("edges-as-chosen", said);
            else Test.Fail("edges-as-chosen", said + (_most == 0 ? "; no enemy had an edge" : ""));
        }
    }
}
#endif
