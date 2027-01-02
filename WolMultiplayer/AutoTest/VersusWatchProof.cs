#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // versus-watch-3p, versus-watch-4p   Once a wizard has fallen in a round of versus, its body counts for no camera, and its player chooses whom to watch (VersusView.cs).
    // One round for each step, every screen looks for itself:
    //   guest-falls   the first guest's wizard falls; its player watches everybody, goes round with Interact to each who lives and back to everybody
    //   host-falls    the same with the host's wizard, which fell far from the others: on their screens the zoom lets go of it
    // In both of them too: the press reaches the host as no input of the wizard that lies; with four players the one who is watched falls, and the next one is shown;
    // the last death of the round leaves the picture where it was; with the next bell all is as usual.
    // Without the fix (CameraSyncPatch.cs: the camera goes to Lerp(others, own, 0.65) and the zoom to the farthest wizard; VersusWatch.TakesInteract "=> false") both
    // steps fail at the first look: the camera is nearer to the body than to those who live.
    [Scenario("versus-watch-3p")]
    [Scenario("versus-watch-4p")]
    internal sealed class VersusWatchProof : SweepSession, IAutoTestScenario
    {
        private const string GuestFalls = "guest-falls", HostFalls = "host-falls", Arena4 = "WaterRoom", Button = "Interact", Everybody = "everybody", Usual = "usual";
        private const float LimitSec = 20f, SettleSec = 2f, PictureSec = 4f; // the harness looks for pictures to take every three seconds
        private const float SamePlace = 1f, SameSize = 0.3f, FarAway = 25f;

        private bool _press, _release;
        private float _pictureAt = -1f;
        private int _pictures;
        private int _heard; // host: presses of Interact by a wizard that lies

        public VersusWatchProof(IScenarioHost test) : base(test, true) => InputCapture.SetScriptedProvider(Poll);

        protected override string? CannotRun => Guests >= 2 ? null : "this test needs two guests or more";

        public override Func<IEnumerable<string>> StepNames => () => new[] { GuestFalls, HostFalls };

        private InputState Poll()
        {
            var state = new InputState();
            if (_release)
            {
                _release = false;
                state.ReleasedButtons.Add(Button);
            }
            else if (_press)
            {
                _press = false;
                _release = true;
                state.PressedButtons.Add(Button);
                state.HeldButtons.Add(Button);
            }
            return state;
        }

        protected override void EachFrame()
        {
            if (!Test.IsHostRole) return;
            for (int slot = 1; slot <= Guests; slot++)
                if (Wizard(slot) != null && Wizard(slot).IsDead && NetManager.RemoteInputs[slot].PressedButtons.Contains(Button)) _heard++;
            if (Wizard(0) != null && Wizard(0).IsDead && Wizard(0).inputDevice.GetButtonDown(Button)) _heard++;
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            PvpController.selectedRoomName = Arena4;
            yield return Load(Arena.Scene);
            yield return Only(GuestFalls, () => Round(GuestFalls, Guest, false));
            yield return Only(HostFalls, () => Round(HostFalls, 0, true));
        }

        private IEnumerator Round(string step, int fallen, bool far)
        {
            var bad = new List<string>();
            var good = new List<string>();
            yield return Bell();
            if (!Arena.RoundRunning) { Test.Fail(step, "nothing was tested: no round"); yield break; }
            if (Living().Length < 3) { Test.Fail(step, $"nothing was tested: too few live ({Living().Length})"); yield break; }
            _heard = 0;
            if (far) PlaceEverywhere(Wizard(fallen), (Vector2)Wizard(fallen).transform.position + FarAway * Vector2.up);
            yield return Wait(SettleSec);
            yield return EverybodyLooks("before", Usual, Living(), -1, bad, good);
            Take(step + "-before");
            yield return Wait(PictureSec);

            yield return Kill(fallen);
            if (!Wizard(fallen).IsDead) { Test.Fail(step, "nothing was tested: nobody lies"); yield break; }
            Take(step + "-after");
            yield return Wait(SettleSec);
            yield return EverybodyLooks("after the fall", Everybody, Living(), fallen, bad, good);
            yield return Wait(PictureSec);

            foreach (int next in Living().Concat(new[] { -1 }).ToArray())
            {
                yield return Press(fallen);
                string what = next < 0 ? Everybody : next.ToString();
                yield return Looks(fallen, "watching " + what, what, next < 0 ? Living() : new[] { next }, bad, good);
                yield return Wait(PictureSec);
            }
            (_heard == 0 ? good : bad).Add($"{_heard} presses reached the wizard that lies");

            if (Living().Length > 2) // the one who is watched falls
            {
                yield return Press(fallen);
                int watched = Living()[0], then = Living()[1];
                yield return Looks(fallen, "watching " + watched, watched.ToString(), new[] { watched }, bad, good);
                yield return Kill(watched);
                yield return Wait(SettleSec);
                yield return Looks(fallen, $"after {watched} fell", then.ToString(), new[] { then }, bad, good);
                foreach (int _ in Living().Where(slot => slot >= then).ToArray()) yield return Press(fallen); // past the last one: everybody again
                yield return Looks(fallen, "watching everybody again", Everybody, Living(), bad, good);
            }

            int[] last = Living();
            yield return Kill(last[far ? 0 : 1]); // another winner in each round: two wins of one end the match, and no bell comes
            Take(step + "-last-death");
            yield return Wait(1f);
            yield return Looks(fallen, "after the last death", "", last, bad, good); // no line: nothing is left to choose
            yield return Until("round-over", 30f, () => !Arena.RoundRunning);
            yield return Bell();
            yield return Wait(SettleSec);
            yield return EverybodyLooks("in the next round", Usual, Living(), -1, bad, good);

            string all = string.Join("; ", bad.Count > 0 ? bad.ToArray() : good.ToArray());
            if (good.Count > 0 && bad.Count == 0) Test.Pass(step, all);
            else Test.Fail(step, all);
        }

        private static void Take(string label) => Picture.Take(label);

        private int[] Living() => Enumerable.Range(0, Guests + 1).Where(slot => Wizard(slot) != null && !Wizard(slot).IsDead).ToArray();

        private IEnumerator Press(int slot)
        {
            _hostSaid = ""; // what the host said to the order before is no answer to this one
            Order("press", slot.ToString());
            yield return Until("pressed", LimitSec, () => Said(slot) == "pressed");
            yield return Wait(SettleSec);
        }

        // Every screen: who lives as usual, who lies as it is told to.
        private IEnumerator EverybodyLooks(string when, string line, int[] living, int fallen, List<string> bad, List<string> good)
        {
            for (int slot = 0; slot <= Guests; slot++)
                yield return Looks(slot, when, slot == fallen ? line : Usual, living, bad, good);
        }

        private IEnumerator Looks(int screen, string when, string line, int[] shown, List<string> bad, List<string> good)
        {
            _hostSaid = "";
            Order("look", screen.ToString(), line == Usual ? Usual : "watch", string.Join(".", shown.Select(slot => slot.ToString()).ToArray()), line == Usual ? "" : line);
            yield return Until("looked", LimitSec, () => Said(screen) != "");
            string said = Said(screen);
            (said.StartsWith("good", StringComparison.Ordinal) ? good : bad).Add($"{NameOf(screen)} {when}: {said}");
        }

        private string _hostSaid = "";
        private string Said(int screen) => screen == 0 ? _hostSaid : GuestSays(screen);

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (isNew) _hostSaid = "";
            if (_pictureAt >= 0f && now >= _pictureAt)
            {
                _pictureAt = -1f;
                Take($"watcher-{++_pictures}"); // on the screen of whoever watches, while the line stands
            }
            if (!isNew || order[2] != InputCapture.LocalSlot.ToString()) return;
            string answer;
            switch (order[1])
            {
                case "press":
                    _press = true;
                    _pictureAt = now + 0.7f; // the camera has glided
                    answer = "pressed";
                    break;
                case "look":
                    if (order[5] == Everybody) _pictureAt = now; // the hint after the fall
                    answer = See(order[3] == Usual, order[4].Split('.').Select(one => int.Parse(one, CultureInfo.InvariantCulture)).ToArray(), order[5]);
                    break;
                default: return;
            }
            if (Test.IsHostRole) _hostSaid = answer;
            else Answer(order, answer);
        }

        // This screen, now. What is expected is worked out here from the wizards, without the rule of the mod.
        private static string See(bool usual, int[] shown, string line)
        {
            Camera camera = Camera.main;
            Vector2 at = camera.transform.position;
            Vector2[] places = shown.Select(slot => (Vector2)Wizard(slot).transform.position).ToArray();
            Vector2 aim;
            float size = camera.orthographicSize, game = CameraController.originalCameraSize;
            bool sized;
            string wanted;
            if (usual)
            {
                Vector2 own = Own.transform.position;
                var others = shown.Where(slot => slot != InputCapture.LocalSlot).Select(slot => (Vector2)Wizard(slot).transform.position).ToArray();
                Vector2 middle = others.Aggregate(Vector2.zero, (sum, one) => sum + one) / others.Length;
                aim = Vector2.Lerp(middle, own, 0.65f);
                float need = Mathf.Max(game, 0.42f * others.Max(one => Vector2.Distance(own, one)));
                sized = Mathf.Abs(size - need) <= SameSize;
                wanted = need.ToString("F1", CultureInfo.InvariantCulture);
            }
            else
            {
                aim = new Vector2(places.Min(one => one.x) + places.Max(one => one.x), places.Min(one => one.y) + places.Max(one => one.y)) / 2f;
                sized = places.All(one => Mathf.Abs(one.x - at.x) < size * camera.aspect && Mathf.Abs(one.y - at.y) < size) && size >= game - SameSize;
                wanted = "one that shows them";
            }
            float off = Vector2.Distance(at, aim);
            string notice = GameUI.noticeText ?? "";
            bool told = usual || (line == Everybody ? notice.StartsWith("Watching everyone", StringComparison.Ordinal)
                : line == "" ? !notice.StartsWith("Watching", StringComparison.Ordinal) : Names(notice, int.Parse(line, CultureInfo.InvariantCulture)));
            return $"{(off <= SamePlace && sized && told ? "good" : "bad")}, {off.ToString("F1", CultureInfo.InvariantCulture)} units beside its aim, zoom {size.ToString("F1", CultureInfo.InvariantCulture)} ({wanted})"
                + (told ? "" : $", the line says '{notice.Replace('\n', ' ').Replace((char)124, ' ')}'");
        }

        private static bool Names(string notice, int slot) => notice.StartsWith("Watching " + PlayerNames.Of(slot), StringComparison.Ordinal);

        protected override void Judge(bool isHost) { }
    }
}
#endif
