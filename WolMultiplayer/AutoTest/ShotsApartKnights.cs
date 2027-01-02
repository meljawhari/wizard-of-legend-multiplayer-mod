#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Phantom knights of shots-apart: one whose target falls before the word about it is read (knights-fell), and notes of every run.
    internal sealed partial class ShotsApartProof
    {
        private const int LastKnight = KnightCount - 1;
        private const float HoldsAtMostSec = 3f; // the step fails then, and nothing hangs
        private static readonly MethodInfo ShowsWord = AccessTools.DeclaredMethod(typeof(ShotTargetSync), "Show");
        private static readonly AccessTools.FieldRef<PhantomKnight, bool> HasGathered = AccessTools.FieldRefAccess<PhantomKnight, bool>("frameSkipped");
        private static bool _fells, _passes;
        private static ShotTarget? _heldWord;
        private static float _fellSince;
        private static int _firstTarget;  // whom the last knight's first strike went for
        private static bool _heldUntilFell;
        private static readonly List<string> _notes = new List<string>();
        private static readonly HashSet<int> _onTheWay = new HashSet<int>();

        private static void ForgetKnightNotes(string how)
        {
            _fells = how == TargetFell;
            _heldWord = null;
            _heldUntilFell = false;
            _fellSince = Time.time;
            _firstTarget = 0;
            _notes.Clear();
            _onTheWay.Clear();
            _throws = how == Thrown || how == JustHit;
            _asItIsHit = how == JustHit;
            _isHit = false;
            _putAsHit = 0;
            _cuts = how == CutRun;
            KnightRuns.Fled.Clear();
            _targetStoodAt = 0f;
            _inReach.Clear();
            _waitsOutside.Clear();
            _glides = how == Glide || how == Far;
            _allRun = how == Far;
            _runEnds.Clear();
            _glided.Clear();
        }

        // -- knights-glide

        private const int LeastGlides = 2; // of the three between its strikes
        private const float GlidesAlike = 0.4f; // on average: the host's end their runs at 12 to 16 units a second, and a frame there is 0.2 units
        private static bool _glides, _allRun;
        private const float FarGlide = 2.4f; // farther than the word could once say
        private const float FarAlike = 0.2f; // on average: 0.10 at most in the rehearsal of 2026-12-30 23:09, and a word that ends at 2.25 units makes 0.3 to 0.45 of the same glides
        private static readonly Dictionary<int, Vector2> _runEnds = new Dictionary<int, Vector2>(); // 10 * knight + strikes left, on the host
        private static readonly Dictionary<int, float> _glided = new Dictionary<int, float>(); // from the end of the host's run to where the next dash begins here

        // Before KnightRuns.After looks at its speed.
        private static void NotesGlide(PhantomKnight knight, int before)
        {
            if (!_glides) return;
            int left = StrikesLeft(knight), key = 10 * NumberOf(knight) + left;
            if (left < before && left > 0)
            {
                _runEnds[key] = knight.rigidbody2D.position;
                // The host's 1 and 3, the guest's 0, 2 and 4: each case is there, one that has glided and one that has not, on either screen.
                if (_allRun || NumberOf(knight) % 2 == 1 != NetManager.IsHost) return;
                Diagnostics.SyncRecorder.StepApart("a phantom knight stands still as its run ends");
                knight.rigidbody2D.velocity = Vector2.zero;
                return;
            }
            if (!OnItsWay(knight) || _glided.ContainsKey(key) || !_runEnds.TryGetValue(key, out Vector2 end)) return;
            if (!NetManager.IsHost)
            {
                if (!(KnightRuns.HostsEnd(knight) is Vector2 its)) return; // no word: nothing to compare with
                end = its;
            }
            _glided[key] = Vector2.Distance(end, knight.rigidbody2D.position);
            if (_notes.Count < 100) _notes.Add($"{key} glided {_glided[key]:0.00}{(NetManager.IsHost ? "" : $", the host said {KnightRuns.HostsGlide(knight):0.00}")}");
        }

        private static string GlidesText() => string.Join("/", _glided.OrderBy(g => g.Key).Select(g => $"{g.Key}={g.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}").ToArray());

        private void JudgesGlides(string name, Attempt attempt, string[] said)
        {
            string text = (said.FirstOrDefault(s => s.StartsWith("glides=", StringComparison.Ordinal)) ?? "glides=").Substring(7);
            var there = text.Split('/').Select(s => s.Split('=')).Where(p => p.Length == 2).ToDictionary(p => int.Parse(p[0]), p => Number(p[1]));
            var off = _glided.Where(g => there.ContainsKey(g.Key)).GroupBy(g => g.Key / 10).Where(g => g.Count() >= LeastGlides)
                .ToDictionary(g => g.Key, g => g.Average(one => there[one.Key] - one.Value));
            SaysKnightNotes(name);
            float limit = _allRun ? FarAlike : GlidesAlike;
            string seen = $"how much farther than the host's the guest's knights came until their next dash, on average (at most {limit}): "
                + string.Join(", ", off.OrderBy(o => o.Key).Select(o => $"{o.Key} by {o.Value:0.00}").ToArray()) + $"; knight and strikes left = units: {GlidesText()} on the host, {text} on the guest";
            if (_allRun && !_glided.Values.Any(g => g >= FarGlide))
            {
                if (attempt.Again($"nothing was tested: none of the host's knights came {FarGlide} units far; {seen}")) return;
                Check(name, false, $"nothing was tested: none of the host's knights came {FarGlide} units far; {seen}");
                return;
            }
            if (off.Count < KnightCount && attempt.Again($"only {off.Count} of {KnightCount} knights had the word at two dashes; {seen}")) return;
            Check(name, off.Count == KnightCount && off.Values.All(o => Mathf.Abs(o) <= limit), seen);
        }

        // False: later.
        private static bool HoldsWord(ShotTarget __0)
        {
            if (!_fells || _passes || _heldUntilFell || NetManager.IsHost || __0.Kind != ShotTarget.Knight || __0.Index != LastKnight || __0.Round != Strikes || __0.Target != ShotTarget.Enemy) return true;
            Diagnostics.SyncRecorder.StepApart("the word of the last knight's target waits until that enemy has fallen");
            _heldWord = __0;
            return false;
        }

        // knights-early, guest: the host's words about first strikes that came between the order and the cast here.
        private static bool _waitsForKnights;
        private static int _beforeKnights;

        private static void WaitsForKnights(bool waits)
        {
            _waitsForKnights = waits;
            _beforeKnights = 0;
        }

        // knights-last, guest: the word about each last strike comes so long after it, as to a knight that is ahead of the host's.
        private const float SideLateSec = 0.1f;
        private static readonly List<KeyValuePair<ShotTarget, int>> _heldSides = new List<KeyValuePair<ShotTarget, int>>();
        private static readonly Dictionary<int, float> _lastStruckAt = new Dictionary<int, float>();
        private static bool _sidePasses;

        // False: later.
        private static bool HoldsSide(ShotTarget word, int heardMs)
        {
            if (!_lastRun || _sidePasses || NetManager.IsHost || word.Round != 1) return true;
            _heldSides.Add(new KeyValuePair<ShotTarget, int>(word, heardMs));
            return false;
        }

        private static void HeldSidesGoOn()
        {
            for (int i = _heldSides.Count - 1; i >= 0; i--)
            {
                var one = _heldSides[i];
                if (!_lastStruckAt.TryGetValue(one.Key.Index, out float struck) || Time.time - struck < SideLateSec) continue;
                _heldSides.RemoveAt(i);
                _sidePasses = true;
                try { KnightRuns.HostsSide(one.Key, one.Value); }
                finally { _sidePasses = false; }
            }
        }

        private static void ForgetSides()
        {
            _heldSides.Clear();
            _lastStruckAt.Clear();
        }

        // knights-cut: the game's own call, as it makes it once the target is gone.
        private const float CutAfterSec = 0.05f; // that run is 3 to 5 units long
        private static readonly MethodInfo Vanishes = AccessTools.DeclaredMethod(typeof(PhantomKnight), "DestroyKnight");
        private static readonly AccessTools.FieldRef<PhantomKnight, bool> IsVanishing = AccessTools.FieldRefAccess<PhantomKnight, bool>("destroyQueued");
        private static bool _cuts;

        private static void CutsLastRun(PhantomKnight knight)
        {
            int number = NumberOf(knight);
            if (!_cuts || !_lastFrom.TryGetValue(number, out Vector2 from)) return;
            if (NetManager.IsHost && !IsVanishing(knight) && StrikesLeft(knight) == 1 && Time.time - _lastStruckAt[number] >= CutAfterSec) Vanishes.Invoke(knight, null);
            if (IsVanishing(knight)) _lastWays[number] = knight.rigidbody2D.position - from;
        }

        private void JudgesCut(string name, string[] said)
        {
            string ways = LastWaysText(), waysThere = said.Where(s => s.StartsWith("ways:", StringComparison.Ordinal)).Select(s => s.Substring(5)).FirstOrDefault() ?? "";
            var ours = LastWaysOf(ways);
            var theirs = LastWaysOf(waysThere);
            int near = ours.Count(s => theirs.TryGetValue(s.Key, out Vector2 other) && Vector2.Distance(s.Value, other) <= Together);
            Check(name, ours.Count == KnightCount && theirs.Count == KnightCount && near == KnightCount,
                $"{near} of {KnightCount} knights vanished as far into their last run, at most {Text(Together)} units apart; knight = how far: {ways} on the host, {waysThere} on the guest");
        }

        private static void HeldWordGoesOn()
        {
            HeldSidesGoOn();
            if (!(_heldWord is ShotTarget word)) return;
            bool fell = EnemyStateSync.Fell(word.EnemyId, out _);
            if (!fell && Time.time - _fellSince < HoldsAtMostSec) return;
            _heldWord = null;
            _heldUntilFell = fell;
            _passes = true;
            try { ShowsWord.Invoke(null, new object[] { word }); }
            finally { _passes = false; }
        }

        // As one that is behind the host's.
        private static void WaitsForTheFall(PhantomKnight knight)
        {
            if (_fells && !NetManager.IsHost && !_heldUntilFell && NumberOf(knight) == LastKnight && StrikesLeft(knight) == Strikes && !OnItsWay(knight) && Time.time - _fellSince < HoldsAtMostSec)
            {
                Diagnostics.SyncRecorder.StepApart("the last knight waits until its enemy has fallen");
                HasGathered(knight) = false;
            }
        }

        private static string FellText() => $"fell={_firstTarget}/{(_heldUntilFell ? 1 : 0)}";

        // False: the guest's last knight waited for nothing.
        private bool JudgesFell(string name, string[] said)
        {
            string[] there = (said.FirstOrDefault(s => s.StartsWith("fell=", StringComparison.Ordinal)) ?? "fell=0/0").Substring(5).Split('/');
            string seen = $"the last knight struck first at enemy {_firstTarget} on the host, at {there[0]} on the guest";
            if (there[1] != "1") Test.Fail(name, "nothing was tested: no word waited on the guest for the fall of that enemy; " + seen);
            else if (_firstTarget != 0 && there[0] == _firstTarget.ToString()) Test.Pass(name, seen);
            else Test.Fail(name, seen);
            return there[1] == "1";
        }

        private static void NotesStrike(int knight, int left, Entity target)
        {
            int id = target.GetComponent<EnemyNetId>() is EnemyNetId its && its != null ? its.Id : -1;
            if (knight == LastKnight && left == Strikes) _firstTarget = id;
            if (_notes.Count < 100) _notes.Add($"{knight}{left} strikes at {id}");
        }

        // -- knights-thrown: the host's blow, as an enemy's. The guest's knights are ahead by KnightsAheadSec. The first of them stand just out of reach until their target flies on this screen,
        // and just in reach then, as the one of moments-random-versus 2026-12-31_17-06-40; the host's set out after the blow. Left to themselves they were there before the blow or after the
        // flight: three casts of four were good without the repair too (2026-12-31, 18:00).
        private const float ThrowAfterSec = 0.2f, ThrowSpeed = 40f, JustOutside = 3f, JustInside = 2.3f, Flown = 0.5f, FlownSec = 0.05f, LeastThrown = 3f, ThrownAheadSec = 0.3f; // units
        // Only those that set out well before the blow is here (0.1 s and more). The third sets out as the target begins to fly: a picture decided whether it was put there too, 0.3 s ahead of the
        // host's, which the first two of the host's then threw the target away from once more (shots-apart-versus 2027-01-01_07-58-04: 2.3 units).
        private const int PutInReach = 2;
        private static bool _throws;
        private static bool _throwComes;
        private static float _throwAt;
        private static Vector2 _throwWay, _thrownFrom;
        private static Vector2 _targetStood; // guest: the target, a moment ago
        private static float _targetStoodAt;
        private static Dictionary<Rigidbody2D, RigidbodyConstraints2D>? _heldForThrow; // co-op, host: the enemy would walk to the caster meanwhile
        private static readonly HashSet<int> _inReach = new HashSet<int>();
        // -- knights-hit: the same, but the guest's stand in reach in the first step after the blow, before their target has moved at all. An enemy on a guest's screen is not told of the push: versus only.
        private static bool _asItIsHit, _isHit;
        private static int _putAsHit;

        private static void TargetIsHit(Entity __instance, bool __result)
        {
            if (__result && _asItIsHit && !NetManager.IsHost && __instance is Player && ReferenceEquals(__instance, ArchersAim())) _isHit = true;
        }

        private static void ComesAsItFlies(PhantomKnight knight, Entity target)
        {
            int number = NumberOf(knight);
            if (StrikesLeft(knight) != Strikes || number >= PutInReach || _inReach.Contains(number)) return;
            Vector2 its = target.transform.position;
            if (_targetStoodAt == 0f || Time.time - _targetStoodAt > FlownSec && Vector2.Distance(its, _targetStood) < Flown)
            {
                _targetStood = its;
                _targetStoodAt = Time.time;
            }
            bool flies = _asItIsHit ? _isHit : Vector2.Distance(its, _targetStood) >= Flown;
            if (flies) _inReach.Add(number);
            // One that sets out later goes its own way.
            if (flies && !_waitsOutside.Remove(number)) return;
            if (!flies) _waitsOutside.Add(number);
            else if (_asItIsHit) _putAsHit++;
            Diagnostics.SyncRecorder.StepApart("the phantom knight is in reach as its target is thrown away");
            // Straight beside, above or below it: near a diagonal a knight waits for the host's side anyway, and so did the arena's without the repair (2026-12-31, 18:27).
            Vector2 straight = Mathf.Abs(_throwWay.x) > Mathf.Abs(_throwWay.y) ? new Vector2(Mathf.Sign(_throwWay.x), 0f) : new Vector2(0f, Mathf.Sign(_throwWay.y));
            EnemyPlaces.Put(knight, its - (flies ? JustInside : JustOutside) * straight);
        }

        private static readonly HashSet<int> _waitsOutside = new HashSet<int>();

        private static void Throws(int caster, Vector2 way)
        {
            _caster = caster; // whose target it is: Cast says so only later
            _throwComes = true;
            _throwAt = Time.time + ThrowAfterSec;
            _throwWay = way;
            _heldForThrow = EnemiesHeld();
            if (ArchersAim() is Entity target) _thrownFrom = target.transform.position;
        }

        private static void ThrowsOn()
        {
            if (!NetManager.IsHost || !_throwComes || Time.time < _throwAt || !(ArchersAim() is Entity target) || target == null) return;
            _throwComes = false;
            if (_heldForThrow != null)
                foreach (var one in _heldForThrow)
                    if (one.Key != null) one.Key.constraints = one.Value;
            _heldForThrow = null;
            Vector2 at = target.transform.position;
            target.health.TakeDamage(new AttackInfo
            {
                skillCategory = Enemy.globalEnemySkillCategory, skillID = "FrostLancerIceLance", skillLevel = 1, damage = 1, canHitStun = true,
                knockbackVector = ThrowSpeed * _throwWay, knockbackMultiplier = 1f, attackerPosition = at - _throwWay
            }, null, true);
        }

        private static bool AllStruckOnce()
        {
            for (int knight = 0; knight < KnightCount; knight++)
                if (!_strikes.ContainsKey(10 * knight + Strikes)) return false;
            return true;
        }

        // The guest's are 0.3 s ahead and wait 0.25 s and a round trip for the word, so the later ones strike without it: at the same place only as long as the host's come right after. In 4 of 58
        // casts of versus the host's third knight struck after both second strikes of the first two, and the target flew on outward: the fifth was up to 1.3 units apart. With a picture of 74 ms on the host on top
        // of it, it was 2.0 (shots-apart-versus 2027-01-01_22-21-52); such a picture alone made 0.3 to 0.5. A try with such a picture is played again, as in knights-side.
        private void JudgesThrown(string name, Attempt attempt, string[] said, Dictionary<int, Vector2> here, Dictionary<int, Vector2> there, Vector2 way, float longest)
        {
            var first = here.Where(s => s.Key % 10 == Strikes && there.ContainsKey(s.Key)).OrderBy(s => s.Key).ToDictionary(s => s.Key / 10, s => Vector2.Distance(s.Value, there[s.Key]));
            string fled = (said.FirstOrDefault(s => s.StartsWith("fled:", StringComparison.Ordinal)) ?? "fled:0").Substring(5);
            // By the host alone: how far beyond their target's first place its knights struck.
            float thrown = here.Where(s => s.Key % 10 == Strikes).Select(s => Vector2.Dot(s.Value - _thrownFrom, way)).DefaultIfEmpty(0f).Max() + StrikesFrom;
            string seen = $"the target had been thrown up to {thrown:0.0} units as the host's knights struck first, it fled from {fled} of the guest's {KnightCount} as they had it in reach; "
                + "knight = units between that strike on the two screens: " + string.Join("/", first.Select(s => $"{s.Key}={s.Value:0.0}").ToArray());
            if (thrown < LeastThrown || fled == "0")
            {
                seen = (thrown < LeastThrown ? "the blow did not throw the target far enough; " : "no knight had it in reach as it flew there; ") + seen;
                if (attempt.Again("nothing was tested: " + seen)) return;
                Test.Fail(name, "nothing was tested: " + seen);
                return;
            }
            var theirs = SidesOf(said.Where(s => s.StartsWith("sides:", StringComparison.Ordinal)).Select(s => s.Substring(6)).FirstOrDefault() ?? "");
            var knewNothing = first.Where(s => s.Value > Together)
                .Select(s => theirs.TryGetValue((10 * s.Key + Strikes).ToString(), out string side) && side.EndsWith("?", StringComparison.Ordinal)).ToArray();
            if (first.Count == KnightCount && Attempt.PictureMadeIt(longest, LongFrame, knewNothing) && attempt.Again($"the host's picture stood for {Text(longest)} s before its knights had struck: {seen}")) return;
            Check(name, first.Count == KnightCount && first.Values.All(far => far <= Together), seen);
        }

        // -- knights-ahead: when each knight dashes, by the clock of this computer, which all games of a test share.
        private const int EarlyMs = 60;   // a picture of 33 ms on either side
        private static readonly Dictionary<int, long> _outs = new Dictionary<int, long>(); // 10 * knight + strikes left

        private static void NotesOut(PhantomKnight knight)
        {
            int key = 10 * NumberOf(knight) + StrikesLeft(knight);
            if (OnItsWay(knight) && StrikesLeft(knight) > 0 && !_outs.ContainsKey(key)) _outs[key] = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        }

        private static string OutsText() => string.Join("/", _outs.OrderBy(o => o.Key).Select(o => $"{o.Key}={o.Value}").ToArray());

        private void JudgesDashes(string name, Attempt attempt, string there, bool all)
        {
            var theirs = there.Split('/').Select(s => s.Split('=')).Where(p => p.Length == 2).ToDictionary(p => int.Parse(p[0]), p => long.Parse(p[1]));
            var later = _outs.Where(o => theirs.ContainsKey(o.Key)).OrderBy(o => o.Key).ToDictionary(o => o.Key, o => theirs[o.Key] - o.Value);
            int ahead = later.Count(o => o.Key % 10 == Strikes && o.Value < -EarlyMs);
            int runs = later.Count(o => o.Key % 10 != Strikes), early = later.Count(o => o.Key % 10 != Strikes && o.Value < -EarlyMs), wanted = KnightCount * (Strikes - 1);
            string seen = $"{early} of the guest's {runs} dashes after a run ({wanted} wanted) began more than {EarlyMs} ms before the host's (none may), {ahead} of {KnightCount} first ones; "
                + "knight and strikes left = ms later than the host's: " + string.Join("/", later.Select(o => $"{o.Key}={o.Value}").ToArray());
            if (ahead < KnightCount && attempt.Again("not all of the guest's knights were ahead: " + seen)) return;
            // One alone can be a long picture of the host's. Without the repair there were 2 to 7 in each of four casts, with it none in four (2026-12-31_01-06, _00-58).
            if (early == 1 && attempt.Again("one alone was early: " + seen)) return;
            Check(name, all && ahead == KnightCount && runs == wanted && early == 0, seen);
        }

        // Before KnightRuns.After, so the end of a run is told in the frame after it.
        private static void NotesRun(PhantomKnight knight, int before)
        {
            if (!_dead && !_stutters && !_glides || _notes.Count >= 100) return;
            int key = 10 * NumberOf(knight) + StrikesLeft(knight);
            Vector2 at = knight.rigidbody2D.position;
            string place = $"{at.x:0.0}/{at.y:0.0} at {NetManager.NowMs % 100000}";
            if (StrikesLeft(knight) < before) _notes.Add($"{key} ends {place}, {knight.rigidbody2D.velocity.magnitude:0} fast");
            if (!OnItsWay(knight)) _onTheWay.Remove(key);
            else if (_onTheWay.Add(key)) _notes.Add($"{key} dashes {place}, {KnightRuns.FactsOf(knight)}");
        }

        private void SaysKnightNotes(string step)
        {
            for (int i = 0; i < _notes.Count; i += 10) Test.Note("knights", $"{step} {string.Join("; ", _notes.Skip(i).Take(10).ToArray())}");
        }
    }
}
#endif
