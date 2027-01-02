using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The two clones of the Chaos Clone Dash dash three times: to where their wizard is just then, or along with it, to a place 2.5 units in front of it. Close to that place a
    // step is another way altogether: one stood under two units from it and 0.4 units elsewhere than the host's, and went 24 degrees beside, 3.9 units at the
    // portal in which it vanishes (spells-chaos 2026-12-29_01-36-17, 20.1 s). So the host says of each dash where it began and which way it goes, and a guest's goes on from there. The damage is the host's.
    // It also says where each dash and each slide stopped. By the corner of a rock two clones that began alike do not stop alike: the guest's was held on top of it, and the host's slid past.
    // They stood 4.7 units apart for a second and a half (clear-view-versus-who 2027-01-02_02-11-32, 60.2 s). So a guest's clone whose way goes by a corner stands still at its stop until that word is
    // here (Network/CloneStops.cs), and fades and slides on from there. Any other goes on at once, and is put right if the word, when it comes, names another place.
    // And it says where each clone was made. A long picture of the guest's own game at its cast holds its press back, and the host's wizard runs on meanwhile: the clones came 0.74 units
    // beside the host's, and the word of their first dash was there only in the middle of it, for it began later on the host: 18 and 21 degrees another way (clear-view-versus-who
    // 2027-01-02_03-09-16, 49.5 s). The first slide takes 0.3 s, so the word of its beginning is here long before its end.
    // The game counts up to a third of a second of one picture, and then the slide is over at once: that clone stands still for the word, and slides once more from the host's place (SlideAnew).
    // And a dash that its wizard never did on the host is taken back. The clones of an earlier cast dash along with every dash of their wizard (the game tells them, OnParentDash). One that a blow forestalled on
    // the host sent them off on the guest alone, 0.1 s before the host's went by their own clock and to another place: they faded 13 units apart (clear-view-versus-who 2027-01-02_06-37-15, 51.9 s). With
    // the word that the cast never was such a clone is back where it stood, as it was (NeverWas, Network/CloneBefore.cs), and goes off by its clock. If the host's has begun that very dash by then, it goes on by the host's word.
    [ModFeature]
    internal static class CloneDashes
    {
        private const float WordSec = 1f;     // the host's word for a dash that has not begun here yet waits this long
        private const float BesideWall = 0.6f;
        private const float PutRight = 0.25f; // units: less is not seen of something that slides
        private const float DashFar = 7.5f, SlideFar = 3f; // units: 0.15 s at 50 and 0.3 s at 10, as the game has them
        private const float AtTheCoin = 2f;   // it is told of up to a tenth of a second later

        internal sealed class Clone
        {
            public ChaosClone It = null!;
            public byte Caster, Index;
            public ushort Cast;
            public Vector2 From; // where its last dash began, or its first slide
            public int Picture;      // guest: in which it was made
            public bool IsTold;      // guest: the host's word of that was here
            public int Stopped = -1; // guest: its last stop here, see CloneStops.Number
            public Vector2 StoppedAt; // from there it slides, if that was a dash
            public int Asked = -1;   // guest: the stop for which Doubtful was found out
            public bool Doubtful;
            public float Until;      // guest: it stands still so long for the host's word; 0 = it does not wait
            public int Told;         // guest: the last dash that the host has spoken of
            public CloneBefore? Along; // guest: how it was before it dashed along with its wizard, until the next time
        }

        private static readonly List<Clone> _all = new List<Clone>();
        private static readonly EarlyNews<ShotTarget> _early = new EarlyNews<ShotTarget>(WordSec, 32);
        private static Player.ChaosCloneDash? _now; // the arcana that makes one right now
        private static readonly HunterNumbers[] _numbers = NewNumbers();

        private static readonly AccessTools.FieldRef<ChaosClone, int> Dashes = AccessTools.FieldRefAccess<ChaosClone, int>("dashCounter");
        private static readonly AccessTools.FieldRef<ChaosClone, Vector2> Way = AccessTools.FieldRefAccess<ChaosClone, Vector2>("moveVector");
        private static readonly AccessTools.FieldRef<ChaosClone, Movement> Moves = AccessTools.FieldRefAccess<ChaosClone, Movement>("movement");
        private static readonly AccessTools.FieldRef<ChaosClone, GameObject> Feet = AccessTools.FieldRefAccess<ChaosClone, GameObject>("floorContact");
        private static readonly AccessTools.FieldRef<ChaosClone, FSM> States = AccessTools.FieldRefAccess<ChaosClone, FSM>("fsm");

        private static readonly AccessTools.FieldRef<ChaosClone.CloneMoveState, ChaosQuickStopwatch> SlideTime = AccessTools.FieldRefAccess<ChaosClone.CloneMoveState, ChaosQuickStopwatch>("moveStopwatch");

        private static readonly AccessTools.FieldRef<ChaosQuickStopwatch, int> SlideClock = AccessTools.FieldRefAccess<ChaosQuickStopwatch, int>("cswID");
        private static readonly AccessTools.FieldRef<ChaosClone.CloneSlideState, bool> IsFirst = AccessTools.FieldRefAccess<ChaosClone.CloneSlideState, bool>("firstSlide");
        private static readonly AccessTools.FieldRef<ChaosClone.CloneIdleState, int> RestClock = AccessTools.FieldRefAccess<ChaosClone.CloneIdleState, int>("delayStopwatchID");

        private static readonly AccessTools.FieldRef<FSM, Dictionary<string, IState>> AllStates = AccessTools.FieldRefAccess<FSM, Dictionary<string, IState>>("states");

        private static HunterNumbers[] NewNumbers()
        {
            var all = new HunterNumbers[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new HunterNumbers();
            return all;
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(CloneDashes), name);
            GoneThings.Sweep(_all, clone => clone.It == null);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.ChaosCloneDash), "CreateClone"), prefix: Own(nameof(Makes)), finalizer: Own(nameof(HasMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosClone), "Initialize"), postfix: Own(nameof(Made)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosClone.CloneDashState), "OnEnter"), postfix: Own(nameof(Begins)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosClone.CloneMoveState), "ExitTransition"), prefix: Own(nameof(MayEndDash)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosClone.CloneSlideState), "ExitTransition"), prefix: Own(nameof(MayEndSlide)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosClone), "OnParentDash"), prefix: Own(nameof(WizardDashes)), finalizer: Own(nameof(WentAlong)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosClone.CloneSlideState), "OnEnter"), prefix: Own(nameof(SlideBegins)), finalizer: Own(nameof(SlideHasBegun)));
        }

        /// <summary>A cast begins under the name of one that never was: its first one is the first again.</summary>
        internal static void NamedAgain(int slot) => _numbers[slot].Forget();

        private static void OnSessionEnd()
        {
            _all.Clear();
            _early.Clear();
            _now = null;
            foreach (var numbers in _numbers) numbers.Forget();
        }

        private static void Makes(Player.ChaosCloneDash __instance) => _now = __instance;
        private static void HasMade() => _now = null;

        private static void Made(ChaosClone __instance)
        {
            if (_now == null || !NetManager.SessionActive) return;
            int caster = _now.parent.playerID;
            if (caster < 0 || caster >= NetManager.MaxSlots) return;
            _all.RemoveAll(c => c.It == null);
            ushort cast = AttackDice.CastNumber(_now);
            Vector2 at = __instance.transform.position;
            var clone = new Clone { It = __instance, Caster = (byte)caster, Cast = cast, Index = _numbers[caster].Next(cast), From = at, StoppedAt = at, Picture = Time.frameCount };
            _all.Add(clone);
            Told(clone, CloneStops.AsItIsMade);
        }

        private static void Begins(ChaosClone.CloneDashState __instance)
        {
            if (_all.Count == 0 || !NetManager.SessionActive) return;
            var it = __instance.parent;
            var clone = _all.Find(c => ReferenceEquals(c.It, it));
            if (clone == null) return;
            clone.From = it.transform.position;
            clone.Until = 0f;
            Told(clone, (byte)Dashes(it));
        }

        // Its first slide or a dash begins here. Host: says so. Guest: takes the host's word if that is here already.
        private static void Told(Clone clone, byte round)
        {
            if (NetManager.IsHost)
            {
                Vector2 way = Way(clone.It);
                NetManager.SendMsg(MsgType.ShotTarget, ShotTargetWire.Write(new ShotTarget
                {
                    Caster = clone.Caster, Kind = ShotTarget.Clone, Index = clone.Index, Cast = clone.Cast, Round = round, Target = clone.Caster,
                    X = clone.From.x, Y = clone.From.y, Way = SharedRun.Way(way.x, way.y)
                }));
                return;
            }
            if (_early.TryTake(Time.time, word => word.Kind == ShotTarget.Clone && word.Round == round && word.IsAbout(clone.Caster, clone.Cast, clone.Index), out var told)) Follow(clone, told);
        }

        /// <summary>Guest: where a clone of the host's was made, a dash of it, or where one stopped.</summary>
        internal static void Show(ShotTarget word)
        {
            var clone = _all.FindLast(c => c.It != null && word.IsAbout(c.Caster, c.Cast, c.Index));
            if (word.Kind == ShotTarget.CloneStop)
            {
                ShowStop(clone, word);
                return;
            }
            int due = clone == null ? 1 : ShotTargetWire.Due(Dashes(clone.It), word.Round);
            if (due > 0) _early.AddForgettingOldest(word, Time.time);
            else if (due < 0) return;
            else if (word.Round == CloneStops.AsItIsMade && clone!.Until != 0f) SlideAnew(clone, word);
            else Follow(clone!, word);
        }

        // A slide calls the same method of the state below it: that one is asked as a slide, before.
        private static bool MayEndDash(ChaosClone.CloneMoveState __instance) => !(__instance is ChaosClone.CloneDashState) || MayStop(__instance.parent, false);
        private static bool MayEndSlide(ChaosClone.CloneSlideState __instance) => MayStop(__instance.parent, true);

        // The time of a dash or slide is over. The game asks again in each step until the state has changed.
        private static bool MayStop(ChaosClone it, bool slide)
        {
            if (_all.Count == 0 || !NetManager.SessionActive) return true;
            var clone = Of(it);
            if (clone == null) return true;
            byte stop = CloneStops.Number(Dashes(it), slide);
            Vector2 at = it.transform.position;
            if (NetManager.IsHost)
            {
                NetManager.SendMsg(MsgType.ShotTarget, ShotTargetWire.Write(new ShotTarget
                {
                    Caster = clone.Caster, Kind = ShotTarget.CloneStop, Index = clone.Index, Cast = clone.Cast, Round = stop, Target = clone.Caster, X = at.x, Y = at.y
                }));
                return true;
            }
            if (_early.TryTake(Time.time, word => word.Kind == ShotTarget.CloneStop && word.Round == stop && word.IsAbout(clone.Caster, clone.Cast, clone.Index), out var told))
            {
                at = new Vector2(told.X, told.Y);
                Move(it, at);
            }
            else if (CloneStops.CameInALongPicture(stop, clone.IsTold, Time.frameCount - clone.Picture) && HostsWord.IsAwaited(ref clone.Until))
            {
                Stand(it);
                return false;
            }
            else
            {
                if (clone.Asked != stop)
                {
                    clone.Asked = stop;
                    clone.Doubtful = GoesByACorner(clone, slide ? clone.StoppedAt : clone.From, slide ? SlideFar : DashFar);
                }
                if (clone.Doubtful && HostsWord.IsAwaited(ref clone.Until))
                {
                    Stand(it);
                    if (!slide) StopBlow(it); // its time to strike is over
                    return false;
                }
            }
            Passes(clone, stop, at);
            return true;
        }

        private static void Stand(ChaosClone it)
        {
            var body = it.GetComponent<Rigidbody2D>();
            if (body != null) body.velocity = Vector2.zero;
        }

        private static readonly System.Reflection.MethodInfo Strikes = AccessTools.DeclaredMethod(typeof(ChaosClone), "SetDashAttackStatus");
        private static readonly object[] No = { false };
        private static void StopBlow(ChaosClone it) => Strikes.Invoke(it, No);

        private static void Passes(Clone clone, int stop, Vector2 at)
        {
            clone.Stopped = stop;
            clone.StoppedAt = at;
            clone.Until = 0f;
        }

        // The game lets no clone dash along that is in a dash, and one that stands still for a word is in one.
        private static void WizardDashes(ChaosClone __instance, Player.SkillState __0, out Leaving __state)
        {
            __state = new Leaving { Sounds = RefusedSounds.Working };
            if (_all.Count == 0 || NetManager.IsHost || !NetManager.SessionActive || !(__0 is Player.BaseDashState)) return;
            var clone = Of(__instance);
            var states = States(__instance);
            if (clone == null || states == null) return;
            if (clone.Until != 0f && states.currentState is ChaosClone.CloneDashState)
            {
                Passes(clone, CloneStops.Number(Dashes(__instance), false), __instance.transform.position);
                states.ChangeState("Slide", false);
            }
            RefusedSounds.WorksNow(__instance); // and not its wizard's dash, which sounds here
            __state.Before = AsItIs(clone, states, AttackDice.LastCast(__0.parent.playerID, AttackDice.ButtonOf(__0)));
        }

        // Guest: it dashes along with its wizard now, unless the game did not let it.
        private static void WentAlong(ChaosClone __instance, Leaving __state)
        {
            RefusedSounds.WorksNow(__state.Sounds);
            if (__state.Before is CloneBefore before && Dashes(__instance) == before.Dashes + 1 && Of(__instance) is Clone clone) clone.Along = before;
        }

        private struct Leaving
        {
            public CloneBefore? Before;
            public Component? Sounds; // whose they were before
        }

        private static CloneBefore? AsItIs(Clone clone, FSM states, CastId dash)
        {
            var it = clone.It;
            var slide = states.currentState as ChaosClone.CloneSlideState;
            var rest = states.currentState as ChaosClone.CloneIdleState;
            if (!dash.IsKnown || slide == null && rest == null) return null;
            Vector2 at = it.transform.position, way = Way(it);
            return new CloneBefore
            {
                Dash = dash, Dashes = Dashes(it), Stopped = clone.Stopped, Slides = slide != null, FirstSlide = slide != null && IsFirst(slide),
                X = at.x, Y = at.y, WayX = way.x, WayY = way.y, FromX = clone.From.x, FromY = clone.From.y, StoppedX = clone.StoppedAt.x, StoppedY = clone.StoppedAt.y,
                At = Time.time, Began = Time.unscaledTime, LeftSec = ChaosStopwatch.GetRemainingTime(slide != null ? SlideClock(SlideTime(slide)) : RestClock(rest!)), Rolled = AttackDice.UsesOf(AllStates(states)["Idle"], "OnEnter")
            };
        }

        /// <summary>Guest: the host's wizard never did this cast. Its clones of an earlier one that dashed along with it here are as before.</summary>
        internal static void NeverWas(int slot, CastId cast, bool later)
        {
            if (_all.Count == 0) return;
            foreach (var clone in _all)
            {
                var before = clone.Along;
                if (before == null || clone.Caster != slot || !before.IsOf(cast, later)) continue;
                clone.Along = null;
                if (clone.It == null || States(clone.It) == null || !before.GoesBack(Dashes(clone.It), clone.Told)) continue;
                GoBack(clone, before);
                ThrottledLog.Info("clone-back", $"[ShotSync] A clone of slot {slot} dashed along with a dash that the host's wizard never did, and is back after {1000f * (Time.time - before.At):F0} ms.");
            }
        }

        private static void GoBack(Clone clone, CloneBefore before)
        {
            var it = clone.It;
            var states = States(it);
            before.Now(Time.time, out float x, out float y, out float left);
            Vector2 at = new Vector2(before.X, before.Y), to = new Vector2(x, y);
            Move(it, before.Slides ? BeforeAWall(at, to) : to);
            Stand(it);
            Dashes(it) = before.Dashes;
            Way(it) = new Vector2(before.WayX, before.WayY);
            clone.From = new Vector2(before.FromX, before.FromY);
            clone.StoppedAt = new Vector2(before.StoppedX, before.StoppedY);
            clone.Stopped = before.Stopped;
            clone.Asked = -1;
            clone.Until = 0f;
            states.ChangeState(before.Slides ? "Slide" : "Idle", true); // ends the blow of its dash
            if (states.currentState is ChaosClone.CloneSlideState slide)
            {
                IsFirst(slide) = before.FirstSlide;
                Moves(it).moveVector = Way(it);
                ChaosStopwatch.Stop(SlideClock(SlideTime(slide)));
                SlideClock(SlideTime(slide)) = ChaosStopwatch.Begin(left, false, 0f, 0, 0);
            }
            else if (states.currentState is ChaosClone.CloneIdleState rest)
            {
                ChaosStopwatch.Stop(RestClock(rest));
                RestClock(rest) = ChaosStopwatch.Begin(left, false, 0f, 0, 0);
            }
            AttackDice.NextUseIs(AllStates(states)["Idle"], "OnEnter", before.Rolled); // it has rolled for this rest before
            RefusedSounds.EndSince(clone.Caster, it, before.Began);
        }

        // Guest: the sound of its fading is its own, and can be ended with it.
        private static void SlideBegins(ChaosClone.CloneSlideState __instance, out Component? __state) => __state = RefusedSounds.WorksNow(__instance.parent);
        private static void SlideHasBegun(Component? __state) => RefusedSounds.WorksNow(__state);

        private static Clone? Of(ChaosClone it)
        {
            foreach (var clone in _all) if (ReferenceEquals(clone.It, it)) return clone;
            return null;
        }

        private static bool GoesByACorner(Clone clone, Vector2 begun, float far)
        {
            Vector2 way = Way(clone.It);
            var feet = Feet(clone.It);
            var body = feet == null ? null : feet.GetComponent<Collider2D>();
            if (body == null || way == Vector2.zero) return false;
            Vector2 from = begun + (Vector2)(body.bounds.center - clone.It.transform.position), aside = CloneStops.Beside * new Vector2(-way.y, way.x).normalized;
            float wide = Mathf.Min(body.bounds.extents.x, body.bounds.extents.y);
            return CloneStops.IsInDoubt(Meets(from + aside, wide, way, far), Meets(from - aside, wide, way, far));
        }

        private static CloneStops.Met Meets(Vector2 from, float wide, Vector2 way, float far)
        {
            var hit = Physics2D.CircleCast(from, wide, way, far, ChaosCollisions.layerAllWallAndObst);
            return new CloneStops.Met { Any = hit.collider != null, Inside = hit.collider != null && hit.fraction <= 0f, Far = hit.distance, NormalX = hit.normal.x, NormalY = hit.normal.y };
        }

        private static void Move(ChaosClone it, Vector2 to) => BodyMoves.By(it.transform, it.GetComponent<Rigidbody2D>(), to - (Vector2)it.transform.position);

        // Guest: where the host's clone stopped. One that has not come so far here takes the word up as it does.
        private static void ShowStop(Clone? clone, ShotTarget word)
        {
            if (clone == null || word.Round > clone.Stopped) _early.AddForgettingOldest(word, Time.time);
            else if (word.Round == clone.Stopped)
            {
                Vector2 off = new Vector2(word.X, word.Y) - clone.StoppedAt;
                if (off.magnitude <= PutRight) return;
                Move(clone.It, (Vector2)clone.It.transform.position + off);
                clone.StoppedAt += off;
                CloneStops.BeginsThere(word.Round, off.x, off.y, ref clone.From.x, ref clone.From.y);
                ThrottledLog.Info("clone-stop", $"[ShotSync] A clone of slot {clone.Caster} stopped {off.magnitude:0.0} units from the host's and was put right.");
            }
        }

        /// <summary>Guest: where a coin goes that this wizard takes: to its clone, if one is there and the wizard is not.</summary>
        internal static Vector3 TakesAt(Player wizard, Vector3 item)
        {
            Vector3 at = wizard.transform.position;
            float best = Mathf.Min(AtTheCoin, Vector2.Distance(at, item));
            foreach (var clone in _all)
            {
                if (clone.It == null || clone.Caster != wizard.playerID) continue;
                float far = Vector2.Distance(clone.It.transform.position, item);
                if (far >= best) continue;
                best = far;
                at = clone.It.transform.position;
            }
            return at;
        }

        /// <summary>This place is at a clone of that wizard rather than at itself.</summary>
        internal static bool IsAtClone(Player wizard, Vector2 at)
        {
            float own = Vector2.Distance(wizard.transform.position, at);
            return _all.Exists(clone => clone.It != null && clone.Caster == wizard.playerID && Vector2.Distance(clone.It.transform.position, at) < own);
        }

        // The host's clone is made only now, and this one had to stand still for the word of that: it slides once more, from the host's place. So it dashes as late as the host's, and its wizard has been put right by then.
        private static void SlideAnew(Clone clone, ShotTarget word)
        {
            var it = clone.It;
            if (!(States(it).currentState is ChaosClone.CloneSlideState slide)) return;
            clone.IsTold = true;
            clone.Until = 0f;
            clone.From = clone.StoppedAt = new Vector2(word.X, word.Y);
            Move(it, clone.From);
            float way = word.Way * Mathf.PI / 128f;
            Way(it) = Moves(it).moveVector = new Vector2(Mathf.Cos(way), Mathf.Sin(way));
            SlideTime(slide).IsRunning = true;
        }

        // It has flown past a wall that stops the host's.
        private static Vector2 BeforeAWall(Vector2 from, Vector2 at)
        {
            var wall = Physics2D.Linecast(from, at, ChaosCollisions.layerAllWall);
            return wall.collider == null ? at : Vector2.MoveTowards(wall.point, from, BesideWall);
        }

        // What it has flown since then stays: it is a way of 7 units in a seventh of a second.
        private static void Follow(Clone clone, ShotTarget word)
        {
            var it = clone.It;
            Vector2 at = it.transform.position, way = Way(it), from = new Vector2(word.X, word.Y);
            if (way == Vector2.zero) return;
            ShotTargetWire.Follow(word, clone.From.x, clone.From.y, ref at.x, ref at.y, ref way.x, ref way.y);
            clone.From = from;
            clone.IsTold = true;
            clone.Told = word.Round;
            at = BeforeAWall(from, at);
            clone.StoppedAt += at - (Vector2)it.transform.position; // counts only if that dash is over here
            it.transform.position = new Vector3(at.x, at.y, it.transform.position.z);
            var body = it.GetComponent<Rigidbody2D>();
            if (body != null) body.position = at;
            Way(it) = way;
            var movement = Moves(it);
            if (movement.moveVector != Vector2.zero) movement.moveVector = way;
        }
    }
}
