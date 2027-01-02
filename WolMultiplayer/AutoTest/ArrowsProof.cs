#if DEBUG
using System;
using System.Collections.Generic;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // arrows-3p / -4p in the hub, arrows-versus-3p / -4p in a round: whether every arrow to a friend out of sight, and every mark at the edge of the screen,
    // points from where it is drawn at what it is for (the owner's match of 2027-01-01: "doesnt seem 100% accurate"), and whether a name stays by its wizard.
    //  arrows-point, marks-point: the wizards go around in a ring, so that each has the others in ever other directions, with the small map on and two relics
    //      under the own bar, which arrows give way to. PointingWatch measures every one in every picture. Then a friend stands, for every screen once, where the right
    //      place of its arrow is taken: in the arena no turn of the ring did that (arrows-versus-3p 2027-01-01_17-42-08, "every arrow had its right place free").
    //  name-by-its-wizard: for each screen in turn a friend stands where its name would come to lie on the lower end of the own bar, then of the list of friends. Going to
    //      the side of them, as it did, it ended up to 4 units away; there is room right below. All stand where both places have floor: in the hub a wall put the friend
    //      a unit lower, and its name never came to the bar (arrows-3p 2027-01-01_17-44-28).
    //  arrows-point-after-own-death: slot 1 has fallen, one of the others is far above it.
    //  arrow-to-a-body (the host): in versus none, as the body only lies there until the next round; in co-op one, as its player can get up.
    [Scenario("arrows-3p", 2)]
    [Scenario("arrows-4p", 3)]
    [Scenario("arrows-versus-3p", 1002)]
    [Scenario("arrows-versus-4p", 1003)]
    internal sealed class ArrowsProof : HubScenario
    {
        private const float MostDegrees = 3f; // an arrow stands on whole pixels: half of one, 12 away from what it shows, are 2.4
        private const float MostAway = 1.9f;  // units from the middle of a wizard to its name; above it, where it belongs, it is 1.65
        private const int Turns = 12;
        private const float TurnSec = 1.2f, StandSec = 3f, SettleSec = 1.5f;
        private const int Fallen = 1;
        private const float TagHeight = 2.4f; // as in OffscreenIndicators

        private readonly bool _versus;
        private readonly Queue<KeyValuePair<float, Action>> _steps = new Queue<KeyValuePair<float, Action>>();
        private readonly Vector2?[] _spots = new Vector2?[NetManager.MaxSlots];
        private float _at;
        private int _looksAt = -1;
        private float _looksFrom;
        private int _looks, _looksAside;
        private float _farthest;
        private bool _mapOn, _watchesBody;
        private int _pressFrames;
        private int _bodyAway; // pictures with the body out of sight

        public ArrowsProof(IScenarioHost host, int arg) : base(host, arg % 1000, arg >= 1000) => _versus = arg >= 1000;

        private static int Own => InputCapture.LocalSlot;
        private int Players => Guests + 1;

        protected override void Begin(float now)
        {
            var start = (Vector2)GameController.playerScripts[0].transform.position;
            if (_versus)
            {
                Vector2 sum = Vector2.zero;
                for (int slot = 0; slot < Players; slot++) sum += (Vector2)GameController.playerScripts[slot].transform.position;
                start = sum / Players; // the middle of the arena
                Then(0f, ScoreForEveryone);
            }
            Then(0f, () =>
            {
                if (GameController.minimap != null && !GameController.minimap.isActiveAndEnabled) { GameController.minimap.Activate(); _mapOn = true; }
                foreach (string relic in new[] { BankLoan.staticID, DamageUpWithDash.staticID }) GameController.playerScripts[Own].inventory.AddItem(relic, false, true);
                OffscreenIndicators.ArrowsAside = 0;
                PointingWatch.Forget();
            });
            for (int turn = 0; turn < Turns; turn++)
            {
                int at = turn;
                Then(TurnSec, () =>
                {
                    Stand(slot => start + Ring(at / (float)Turns + slot / (float)Players, _versus ? 10f : 13f));
                    if (at % 4 == Own) PingEmote.DebugSend(PingEmoteCodec.Marker, start + Ring(at / (float)Turns + 0.1f, 26f));
                });
                if (at == 7) Then(TurnSec, () => Photo("arrows-ring"), Picture.HoldSec);
            }
            foreach (int friend in new[] { 1, 0 }) // the first for every screen but that of slot 1, the second for that one
            {
                int far = friend;
                Then(TurnSec, () => StandWhereTaken(start, far));
                Then(StandSec, () => { });
            }
            Then(0f, () =>
            {
                Judge("arrows-point", PointingWatch.Arrows, PointingWatch.ArrowWorst, PointingWatch.ArrowWhere + $"; {OffscreenIndicators.ArrowsAside} of them had given way");
                Judge("marks-point", PointingWatch.Marks, PointingWatch.MarkWorst, PointingWatch.MarkWhere);
                int aside = OffscreenIndicators.ArrowsAside;
                Check("arrows-gave-way", aside > 0, aside > 0 ? $"{aside} drawn elsewhere than at their right place" : "nothing was tested: every arrow had its right place free");
            });
            for (int screen = 0; screen < Players; screen++)
            {
                int who = screen, friend = (screen + 1) % Players;
                foreach (string what in new[] { "bar", "list" })
                {
                    string place = what;
                    Then(0.2f, () =>
                    {
                        Vector2 there = Under(place == "bar" ? OwnStatusBar.Box : FriendBars.Box, place == "bar");
                        Vector2 from = WithFloor(start, there);
                        Stand(slot => slot == friend ? from + there : from);
                        if (Own == who) LookAt(friend);
                    });
                    if (screen == 0) Then(StandSec, () => Photo("arrows-name-" + place), Picture.HoldSec);
                    Then(StandSec, () => { if (Own == who) JudgeName("name-by-its-wizard-" + place, friend); });
                }
            }
            Then(0.2f, () => Stand(slot => start + (slot == 0 ? new Vector2(5f, FarUp) : new Vector2(-3f * slot, -FarUp))));
            Then(1f, () => { if (IsHost) Fell(Fallen); });
            Then(SettleSec, PointingWatch.Forget);
            // In versus the camera of a fallen one may show all the living; after Interact it follows one of them, and another one is then out of sight.
            Then(0.2f, () => { if (_versus && Own == Fallen) _pressFrames = 5; });
            Then(SettleSec, () => { _watchesBody = true; PointingWatch.Forget(); });
            Then(StandSec, () => Photo("arrows-own-death"), Picture.HoldSec);
            Then(0.2f, () =>
            {
                _watchesBody = false;
                if (IsHost) JudgeBody();
                if (Own != Fallen) return;
                bool dead = GameController.playerScripts[Own].IsDead;
                if (!dead) Host.Fail("arrows-point-after-own-death", "nothing was tested: the own wizard is up");
                else Judge("arrows-point-after-own-death", PointingWatch.Arrows, PointingWatch.ArrowWorst, PointingWatch.ArrowWhere);
            });
            // Guests say "done" with a button: in the hub the fallen one gets up for it, in versus the round ends.
            Then(1f, () =>
            {
                Array.Clear(_spots, 0, _spots.Length);
                if (_mapOn) GameController.minimap.Disable();
                if (!IsHost) return;
                if (!_versus) MomentHooks.BringBack(Fallen);
                else for (int slot = 1; slot < Players; slot++) Fell(slot);
            });
            Then(2f, () => { });
        }

        protected override bool Act(float now)
        {
            if (IsHost)
                for (int slot = 0; slot < Players; slot++)
                    if (GameController.playerScripts[slot] is Player wizard && wizard != null && !wizard.IsDead) HostPlaces.Keep(wizard, _spots[slot]);
            if (_looksAt >= 0 && now >= _looksFrom && PointingWatch.NameAway(_looksAt) is float away && away >= 0f)
            {
                _looks++;
                if (OffscreenIndicators.IsAside(_looksAt)) _looksAside++;
                _farthest = Mathf.Max(_farthest, away);
            }
            if (_watchesBody && GameController.playerScripts[Fallen] is Player body && body != null && body.IsDead && !OffscreenIndicators.IsOnScreen(Camera.main, body)) _bodyAway++;
            while (_steps.Count > 0 && now - PhaseStart >= _steps.Peek().Key) _steps.Dequeue().Value();
            return _steps.Count == 0;
        }

        private void Then(float after, Action act, float held = 0f)
        {
            _at += after;
            _steps.Enqueue(new KeyValuePair<float, Action>(_at, act));
            _at += held;
        }

        // Up and down from the middle, so much that whoever is up is never on a screen that shows one who is down, and the other way round.
        private static float FarUp => 1.2f * CameraController.originalCameraSize;

        protected override void Drive(InputState state)
        {
            if (_pressFrames <= 0) return;
            if (_pressFrames == 5) state.PressedButtons.Add("Interact");
            if (--_pressFrames == 0) state.ReleasedButtons.Add("Interact");
        }

        private void Photo(string label) { if (IsHost) Picture.Take(label); }

        private void Stand(Func<int, Vector2> where)
        {
            if (!IsHost) return;
            for (int slot = 0; slot < Players; slot++)
                if (GameController.playerScripts[slot] is Player wizard && wizard != null && !wizard.IsDead) _spots[slot] = HostPlaces.Put(wizard, where(slot));
        }

        private static Vector2 Ring(float part, float far) => far * new Vector2(Mathf.Cos(part * 2f * Mathf.PI), Mathf.Sin(part * 2f * Mathf.PI));

        private void Judge(string name, int looks, float worst, string where) =>
            Check(name, looks >= 30 && worst <= MostDegrees, looks < 30 ? $"nothing was tested: {looks} drawn" : $"{looks} drawn, at worst {worst:F1} degrees past it: {where}");

        // -- Places ------------------------------------------------------------------------------------

        // Can a wizard walk there from the middle, and stand? Beyond the wall around an arena there is no wall either.
        private static bool IsOpen(Vector2 from, Vector2 at) =>
            Physics2D.Linecast(from, at, ChaosCollisions.layerAllWallAndObst).collider == null && Ground.Near(at) == at;

        // The place nearest to the middle from which the other one, that far away, has floor as well.
        private static Vector2 WithFloor(Vector2 middle, Vector2 away)
        {
            Vector2 best = middle;
            float nearest = float.MaxValue;
            for (float x = -6f; x <= 6f; x += 0.5f)
                for (float y = -6f; y <= 6f; y += 0.5f)
                {
                    Vector2 at = middle + new Vector2(x, y);
                    float far = x * x + y * y;
                    if (far >= nearest || !IsOpen(middle, at) || !IsOpen(at, at + away)) continue;
                    nearest = far;
                    best = at;
                }
            return best;
        }

        // Puts the friend far from all the others, who stand together, so that on their screens the right place of its arrow is taken by a bar, a score or the relics, and
        // the arrow has to turn most for having given way. Looked for in the boxes as they are now: where the scores stand may change.
        private void StandWhereTaken(Vector2 middle, int friend)
        {
            if (!IsHost) return;
            var open = new List<Vector2>();
            for (float x = -12f; x <= 12f; x += 2f)
                for (float y = -12f; y <= 12f; y += 2f)
                    if (IsOpen(middle, middle + new Vector2(x, y))) open.Add(middle + new Vector2(x, y));

            var taken = new List<ScreenBox>(VersusScreen.Scores);
            foreach (ScreenBox? thing in new[] { OwnStatusBar.Box, FriendBars.Box, OwnStatusBar.Relics }) if (thing is ScreenBox box) taken.Add(box);
            float wide = Screen.width, high = Screen.height, art = high / 360f; // one art pixel, as large as OffscreenIndicators draws it
            float half = 3.5f * art, margin = 6f * art, mostTurn = 0f;
            Vector2 group = middle, far = middle;
            foreach (Vector2 from in open)
                foreach (Vector2 to in open)
                {
                    Vector2 away = to - from;
                    float size = CameraController.originalCameraSize;
                    Vector2 look = Vector2.zero; // from the group to the middle of its screen
                    if (_versus)
                    {
                        look = away * ((1f - VersusView.OwnShare) / Guests);
                        size = Mathf.Max(size, VersusView.ZoomPerUnit * away.magnitude);
                    }
                    Vector2 way = (away - look + 0.75f * Vector2.up) * (high / (2f * size));
                    way.y = -way.y;
                    if (Mathf.Abs(way.x) < wide * 0.5f + 20f * art && Mathf.Abs(way.y) < high * 0.5f + 20f * art) continue; // in sight
                    ScreenBox right = ScreenEdge.AtEdge(wide, high, way.x, way.y, 33f * art, 23f * art, half, margin);
                    bool isTaken = false;
                    foreach (ScreenBox thing in taken) isTaken |= right.Overlaps(thing);
                    if (!isTaken) continue;
                    ScreenBox place = new NearestPlace(1).Find(0, right, taken, ScreenEdge.ForArrows(wide, high, margin), 4f * art);
                    float x = wide * 0.5f + way.x, y = high * 0.5f + way.y;
                    float turn = PointsTo.Apart(PointsTo.Degrees(wide * 0.5f, high * 0.5f, x, y), PointsTo.Degrees((place.Left + place.Right) * 0.5f, place.Top + half, x, y));
                    if (turn <= mostTurn) continue;
                    mostTurn = turn;
                    group = from;
                    far = to;
                }
            Host.Note("arrow-place-taken", $"slot {friend} at {far}, the others at {group}: {mostTurn:F1} degrees to turn, of {open.Count} places with {taken.Count} things on the screen");
            Stand(slot => slot == friend ? far : group);
        }

        // -- Names -------------------------------------------------------------------------------------

        // How far from all the others, who stand together, a friend has to be so that on their screens its name would lie on the lower end of this. Every window has the same size.
        private Vector2 Under(ScreenBox? thing, bool rightEnd)
        {
            if (!(thing is ScreenBox box)) return Vector2.zero;
            float unit = Screen.height / (2f * CameraController.originalCameraSize);
            float x = rightEnd ? box.Right - 0.015f * Screen.width : (box.Left + box.Right) * 0.5f, bottom = box.Bottom + 0.013f * Screen.height;
            var fromMiddle = new Vector2((x - Screen.width * 0.5f) / unit, (Screen.height * 0.5f - bottom) / unit - TagHeight);
            // In versus the middle of the screen is 35 % of the way to the middle of the others.
            return fromMiddle / (_versus ? 1f - (1f - VersusView.OwnShare) / Guests : 1f);
        }

        private void LookAt(int slot)
        {
            _looksAt = slot;
            _looksFrom = Time.unscaledTime + SettleSec;
            _looks = _looksAside = 0;
            _farthest = 0f;
        }

        private void JudgeName(string name, int slot)
        {
            _looksAt = -1;
            string at = OffscreenIndicators.TagOf.TryGetValue(slot, out ScreenBox tag) ? $"({tag.Left:F0},{tag.Top:F0})-({tag.Right:F0},{tag.Bottom:F0})" : "-";
            string seen = $"slot {slot}: {_looks} looks, {_looksAside} of them with the name moved aside, at most {_farthest:F2} units from its wizard, last at {at} of {Screen.width}x{Screen.height}";
            Check(name, _looksAside >= 10 && _farthest <= MostAway, (_looksAside < 10 ? "nothing was tested: the name did not have to give way; " : "") + seen);
        }

        private void JudgeBody()
        {
            int arrows = PointingWatch.ArrowsTo[Fallen];
            if (_versus) Host.None("arrow-to-a-body", arrows, _bodyAway, "pictures with the body out of sight had an arrow to it");
            else Check("arrow-to-a-body", _bodyAway >= 30 && arrows > 0, $"{(_bodyAway < 30 ? "nothing was tested: " : "")}{arrows} arrows in {_bodyAway} pictures with the body out of sight");
        }

        // -- The game's own things ---------------------------------------------------------------------

        // As in LayoutProof: a row of rounds won shows only after a win.
        private void ScoreForEveryone()
        {
            var match = PvpMatchEnd.Controller!;
            var counts = MenuDriver.Get<int[]>(match, "playerWinCounts");
            for (int slot = 0; slot < Players; slot++)
            {
                int before = counts[slot];
                counts[slot] = 1;
                PvpWinTokenWidenPatch.Hang(match, slot);
                counts[slot] = before;
            }
        }

        private static void Fell(int slot)
        {
            var wizard = GameController.playerScripts[slot];
            if (wizard == null || wizard.IsDead) return;
            wizard.health.CurrentHealthValue = 0;
            wizard.fsm.ChangeState("Dead", false);
        }
    }
}
#endif
