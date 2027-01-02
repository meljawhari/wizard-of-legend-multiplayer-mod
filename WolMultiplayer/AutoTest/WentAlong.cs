#if DEBUG
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// For a test that puts wizards back to their places: what else went there with one of them? Each screen does it at its own moment, so a thing that ends just then ends at two
    /// places (spells-versus-lightning-guest 2027-01-01_13-44-51, 154.1 s, a Magnetic Sphere). Such a step has to wait for it first. Looks at every script of the game near the
    /// wizard, so a kind that nobody thought of is found too.
    /// Not meant: what was beside the wizards before the first cast (their own parts, their bars), particles, whose end nobody compares, whoever has a mind of its own, and wings that have burst.
    /// Nor the numbers over a blow: the game takes them from its pool in turn, and one stands where its blow was and follows nobody (OverheadNumber.LerpPosition goes from one fixed place to another).
    /// One from before, used anew for a blow at the new place, looked as if it had gone there with its wizard (spells-versus-water-host 2027-01-02_03-16-39, 1 of 93).
    /// Nor what was in the air and is now where its own flight takes it (OwnFlight): a Chaos Ward of the step before threw a cluster past a wizard that was put back just then, as far and the same way
    /// (spells-chaos 2027-01-02_07-09-17, 148.2 s, 1 of 52). Thrown at a place, it does not ask for the wizard. One that was taken along is elsewhere than on its way, and still told.
    /// </summary>
    internal sealed class WentAlong
    {
        private const float Far = 1.6f;   // put back from nearer, a follower is not told from one that moves by itself
        private const float Near = 7f;
        private const float Same = 0.8f;  // one that circles its wizard goes on meanwhile

        private struct Beside
        {
            public Component One;
            public Vector2 At;
            public int Wizard;
            public ThrownItem? Thrown;
            public Vector2 ThrownFrom, ThrownTo;
            public Projectile? Shot;
            public Vector2 ShotAt, ShotSpeed;
        }

        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> StartOf = AccessTools.FieldRefAccess<ThrownItem, Vector2>("startPosition");
        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> TargetOf = AccessTools.FieldRefAccess<ThrownItem, Vector2>("targetPosition");
        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> OnItsLine = AccessTools.FieldRefAccess<ThrownItem, Vector2>("lineLerpPosition");
        private static readonly AccessTools.FieldRef<ThrownItem, bool> Begun = AccessTools.FieldRefAccess<ThrownItem, bool>("throwInitiated");
        private static readonly AccessTools.FieldRef<ThrownItem, bool> Landed = AccessTools.FieldRefAccess<ThrownItem, bool>("throwComplete");
        private static readonly AccessTools.FieldRef<ThrownItem, bool> OffItsLine = AccessTools.FieldRefAccess<ThrownItem, bool>("ignoreLineLerpPosition");

        private readonly HashSet<string> _usual = new HashSet<string>();
        private readonly List<Beside> _beside = new List<Beside>();
        private Player[] _wizards = new Player[0];
        private Vector2[] _from = new Vector2[0];
        private bool _begun;
        private float _lookedAt;

        internal readonly List<string> Found = new List<string>();
        internal int PutBack { get; private set; }
        /// <summary>What only flew on as far as a wizard was put, with its step.</summary>
        internal readonly List<string> FlewOn = new List<string>();
        // Each thing once, with its first step: one that stays for good must not push the others out of the line.
        private readonly Dictionary<string, KeyValuePair<string, int>> _times = new Dictionary<string, KeyValuePair<string, int>>();
        internal string Said => _times.Count == 0 ? "" : ": " + string.Join("; ", _times.Select(one => $"{one.Key}, {one.Value.Value} times, first before {one.Value.Key}").ToArray());

        /// <summary>Just before they are put there.</summary>
        internal void Look(Player[] wizards, Vector2[] places)
        {
            _beside.Clear();
            _wizards = wizards;
            _lookedAt = Time.time;
            _from = wizards.Select(wizard => (Vector2)wizard.transform.position).ToArray();
            var far = Enumerable.Range(0, wizards.Length).Where(i => Vector2.Distance(_from[i], places[i]) >= Far).ToArray();
            if (_begun && far.Length == 0) return;
            foreach (var one in SceneThings.All<MonoBehaviour>())
            {
                if (one.GetType().Assembly != typeof(GameController).Assembly || one is ParticleEffect || one is OverheadNumber || IsSpent(one)) continue;
                Vector2 at = one.transform.position;
                if (!_begun)
                {
                    if (_from.Any(from => Vector2.Distance(from, at) < Near)) _usual.Add(KindOf(one));
                    continue;
                }
                if (!far.Any(i => Vector2.Distance(_from[i], at) < Near) || _usual.Contains(KindOf(one))) continue;
                // The bar of a minion hangs under nobody, it only follows it (spells-water 2027-01-01_17-49-52).
                var bar = one as MiniUIBar;
                var owner = (bar != null && bar.parentTrans != null ? bar.parentTrans : one.transform).GetComponentInParent<Entity>();
                if (owner != null && !wizards.Contains(owner)) continue;
                foreach (int i in far)
                    if (Vector2.Distance(_from[i], at) < Near) _beside.Add(InFlight(new Beside { One = one, At = at, Wizard = i }));
            }
            if (_begun) PutBack += far.Length;
            _begun = true;
        }

        /// <summary>Some frames after it.</summary>
        internal void Judge(string step)
        {
            var along = _beside.Where(one => one.One != null && one.One.gameObject.activeInHierarchy && Vector2.Distance((Vector2)one.One.transform.position - one.At,
                (Vector2)_wizards[one.Wizard].transform.position - _from[one.Wizard]) < Same).ToArray();
            FlewOn.AddRange(along.Where(IsOnItsOwnWay).Select(one => $"{KindOf(one.One)} before {step}").Distinct());
            var went = along.Where(one => !IsOnItsOwnWay(one)).Select(one => $"{KindOf(one.One)} with wizard {one.Wizard}").Distinct().ToArray();
            _beside.Clear();
            if (went.Length > 0) Found.Add(step);
            foreach (string one in went) _times[one] = _times.TryGetValue(one, out var before) ? new KeyValuePair<string, int>(before.Key, before.Value + 1) : new KeyValuePair<string, int>(step, 1);
        }

        // What the thing, or what it is a part of, was about to do by itself.
        private static Beside InFlight(Beside one)
        {
            var thrown = one.One.GetComponentInParent<ThrownItem>();
            if (thrown != null && Begun(thrown) && !Landed(thrown) && !OffItsLine(thrown))
            {
                one.Thrown = thrown;
                one.ThrownFrom = StartOf(thrown);
                one.ThrownTo = TargetOf(thrown);
            }
            var shot = one.One.GetComponentInParent<Projectile>();
            if (shot != null && shot.updateVelocity)
            {
                one.Shot = shot;
                one.ShotAt = shot.transform.position;
                one.ShotSpeed = shot.moveVector * shot.moveSpeed;
            }
            return one;
        }

        private bool IsOnItsOwnWay(Beside one)
        {
            if (one.Thrown != null)
            {
                Vector2 at = one.Thrown.transform.position, line = OnItsLine(one.Thrown), from = StartOf(one.Thrown), to = TargetOf(one.Thrown);
                return OwnFlight.IsTheSameThrow(one.ThrownFrom.x, one.ThrownFrom.y, one.ThrownTo.x, one.ThrownTo.y, from.x, from.y, to.x, to.y) && OwnFlight.IsThere(at.x, at.y, line.x, line.y);
            }
            if (one.Shot == null) return false;
            Vector2 now = one.Shot.transform.position, own = one.ShotAt + one.ShotSpeed * (Time.time - _lookedAt);
            return OwnFlight.IsThere(now.x, now.y, own.x, own.y);
        }

        // The game keeps one pair of wings at the wizard for the next Frost Wing Dash. Once their picture has run out they have burst, and nothing of them ends any more.
        private static bool IsSpent(Component one)
        {
            var wings = one.GetComponentInParent<FrostWing>();
            var picture = wings == null ? null : wings.GetComponentInChildren<Animator>();
            return picture != null && picture.GetCurrentAnimatorStateInfo(0).normalizedTime >= 1f;
        }

        private static string KindOf(Component one) => one.GetType().Name + " of " + one.name;
    }
}
#endif
