using System;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// A phantom knight dashes at its target, strikes from a few steps before it, runs through and dashes again from where
    /// that run ended, three to six times. A frame more or less in one run moves its end by a unit, and the next strike with it, so
    /// the screens drift apart. The host says where each run ended, seen from the target; the knight here goes
    /// there while it gathers for the next dash. It does not stand yet then: it runs on at 13 units a second until that dash, so the
    /// host says which way, too. A dead target is no place to measure from: its body slides, and is gone soon. Then the host says where on the floor the
    /// knight stands (Fixed). No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class SharedRun
    {
        internal const float MoveSec = 0.06f; // it stands for longer than that between two runs
        internal const float MostWaitSec = 0.4f; // for somebody to go for
        internal const float LastWordSec = 1f;
        internal const float BodySec = 1f;    // a guest keeps the body of a dead enemy that long for a knight, on top of the game's time
        internal const float Reach = 7.9f;    // that a byte can say; a run ends nearer
        internal const byte Fixed = 0x80;     // in the number of the run: the place is one on the floor, up to a multiple of Lap
        internal const float Lap = 16f;       // what a byte goes round: the screens' knights are never half of that apart
        internal const int NoTarget = -1;
        private const int Rounds = 8;         // a knight has six at most

        private struct End
        {
            public bool Known, Fixed;
            public float X, Y, Glides;
            public byte Way;
            public int From;
        }

        private readonly End[] _there = new End[Rounds];
        private int _round = -1; // -1: it is in a run, or has not made one yet
        private float _x, _y, _atX, _atY, _offX, _offY, _leftX, _leftY, _sec;
        private int _from;
        private bool _fits, _turn;

        /// <summary>How many strikes are still to come, of one that has so many left and has struck in this run or not.</summary>
        internal static int ToCome(int left, bool struck) => Math.Max(0, struck ? left - 1 : left);

        /// <summary>How far it has come, less with each strike and each end of a run.</summary>
        internal static int Progress(int left, bool struck) => Math.Max(0, 2 * left - (struck ? 1 : 0));

        /// <summary>Host: a knight that vanishes there has not come to the end of its way, and the guests are told. In its last run it strikes no more, but the game cuts that run short too, in the
        /// frame in which the body of its target is gone. The guest's ran on by itself and vanished 2.8 units further on (spells-chaos 2027-01-02_04-40-00, 82.8 s).</summary>
        internal static bool EndsEarly(int left, bool struck) => Progress(left, struck) > 0;

        /// <summary>The host's knight was gone at that point of its way, and this one has come as far.</summary>
        /// <param name="hosts">Below 0: the host's was not gone early.</param>
        internal static bool IsOver(int here, int hosts) => hosts >= 0 && here <= hosts;

        /// <summary>
        /// Guest: a knight that finds nobody goes on looking for so long. Its enemy can appear here a moment later than on the host. Once it is gone no word brings it back, so
        /// this does not go by the round trip: a slow picture of the host's makes the word later than that.
        /// </summary>
        internal static bool StillLooks(float sinceFirst) => sinceFirst < MostWaitSec;

        /// <summary>
        /// Guest: a phantom orb that finds nobody stays for the host's word. A burst cannot be taken back, and the host always says whom its orb goes for, or that it found
        /// nobody. One picture of 77 ms on the host made its word 0.2 s late, just after the guest's three orbs had burst (shots-apart 2026-12-29_14-28-49, 225.5 s).
        /// </summary>
        internal static bool OrbStays(float sinceFirst) => sinceFirst < LastWordSec;

        /// <summary>
        /// How long a guest's phantom waits for the host's word, if the word can still turn it afterwards. With 0.15 s on top of the round trip a knight whose wizard's player
        /// had a picture of 73 ms at the cast struck 6 ms after the host's, before the word was here (2026-12-28_13-02-45_L4).
        /// </summary>
        internal static float Patience(int rttMs) => Math.Min(LastWordSec, AwaitWord.Patience(rttMs));

        /// <summary>The host's knight goes for another target than the one here. False: this one has struck as often as the host's
        /// or is behind, and needs no further strike for that.</summary>
        internal static bool StrikesAgain(int toCome, int hostsToCome) => toCome < hostsToCome;

        /// <summary>The host's knight chose that target later than this one is now.</summary>
        internal static bool ChoosesLater(int toCome, int hostsToCome) => toCome > hostsToCome;

        /// <param name="left">How many strikes it has left.</param>
        /// <param name="x">Where it stands, seen from its target.</param>
        /// <param name="from">Which target that is. Two places seen from two targets say nothing about each other. NoTarget: it has none.</param>
        /// <param name="atX">Where it stands on the floor.</param>
        internal void EndsHere(int left, float x, float y, int from = 0, float atX = 0f, float atY = 0f)
        {
            _round = left;
            _x = InReach(x); // the host's word says no more than that either
            _y = InReach(y);
            _from = from;
            _atX = atX;
            _atY = atY;
            Compare();
        }

        /// <param name="left">RoundOf: a plain number of strikes left says that it does not glide.</param>
        internal void EndedThere(int left, float x, float y, byte way = 0, int from = 0)
        {
            bool isFixed = (left & Fixed) != 0;
            float glides = GlideOf(left);
            left = LeftOf(left);
            if (left == 0) return; // after the last strike there is no word
            _there[left] = new End { Known = true, Fixed = isFixed, X = x, Y = y, Way = way, From = from, Glides = glides };
            if (left == _round) Compare();
        }

        /// <summary>It strikes: news of the run before comes too late.</summary>
        internal void Strikes()
        {
            if (_round < 0) return; // what GoesOver has begun goes on
            _round = -1;
            _fits = _turn = false;
            _sec = 0f;
        }

        /// <summary>It has struck, and the host's word which way it runs on came later: it goes over to there, on top of its run.</summary>
        internal void GoesOver(float x, float y)
        {
            _leftX = x;
            _leftY = y;
            _sec = MoveSec;
        }

        /// <summary>The host has said where this run ended: its knight has come further than this one.</summary>
        internal bool HostIsAhead => _round >= 0 && _round < Rounds && _there[_round].Known;

        /// <summary>Guest: its knight still goes for a dead enemy whose body would vanish now. The host's went for it a moment ago, when it was there.</summary>
        internal bool WantsBody(bool struckThere, float sinceDone) => (HostIsAhead || struckThere) && sinceDone < BodySec;

#if DEBUG
        /// <summary>For the notes of shots-apart: what is known here of the host's end of the run that has just ended.</summary>
        internal string Facts() => _round < 0 || _round >= Rounds || !_there[_round].Known ? "no word"
            : $"{(_there[_round].Fixed ? "floor" : "target")} {_there[_round].X:0.0}/{_there[_round].Y:0.0}, {(_fits ? $"off {_offX:0.0}/{_offY:0.0}" : "another target")}";
#endif

        private void Compare()
        {
            _sec = 0f;
            _fits = _turn = false;
            if (_round < 0 || _round >= Rounds || !_there[_round].Known) return;
            var there = _there[_round];
            if (!there.Fixed && there.From != _from) return;
            _offX = there.Fixed ? Nearest(there.X - _atX) : there.X - _x;
            _offY = there.Fixed ? Nearest(there.Y - _atY) : there.Y - _y;
            _fits = _turn = true;
            _sec = MoveSec;
        }

        /// <summary>It has gathered for its next dash. True: not yet, the host's word about the run before is still to come, or it is
        /// on its way to where the host's stands.</summary>
        /// <param name="sinceEnd">How long ago that run ended here.</param>
        internal bool Waits(float sinceEnd, int rttMs)
        {
            if (_round < 0) return false;
            if (_fits) return _turn || _sec > 0f;
            return (_round >= Rounds || !_there[_round].Known) && sinceEnd < Patience(rttMs);
        }

        /// <summary>
        /// How much farther than by itself a knight goes on from the end of its run, so that it begins its next dash as far along as the host's: below 0, less far. One that a standstill made late hurries, has
        /// glided already as its run ends, was put back to where the host's run ended, and dashed on from there (shots-apart 2026-12-30_12-40-08). It was then given the whole glide of a run that ends at 14
        /// units a second, 1.75 units. But the host's can have slowed down too, and dashes on at once: two of the guest's began their dashes 1.7 units too far along (moments-random-fight
        /// 2026-12-30_17-05-15, 292.6 s). So the host says how far its knight glides.
        /// </summary>
        /// <param name="hosts">How far the host's glides: GlideOf its word.</param>
        /// <param name="ran">How far this one has run on since the end of its run.</param>
        /// <param name="still">How far it glides from now until its next dash: Glides. 0 for one that dashes or stands.</param>
        internal static float Lacks(float hosts, float ran, float still) => hosts - ran - still;

        /// <summary>How far something comes in that time that has this speed and only slows down.</summary>
        internal static float Glides(float speed, float drag, float sec) => sec <= 0f ? 0f : drag <= 0f ? speed * sec : speed / drag * (1f - (float)Math.Exp(-drag * sec));

        /// <summary>
        /// How long a knight gathers between a run and its next dash, by the time of the game. Those of one cast differ: the first dashes on after 0.12 s, the last after 0.56, and a knight whose
        /// picture is far enough at once.
        /// </summary>
        /// <param name="from">How far the picture has to be, in parts of its length.</param>
        /// <param name="now">How far it is.</param>
        internal static float Gathers(float from, float now, float lengthSec) => Math.Max(0f, from - now) * Math.Max(0f, lengthSec) + TwoPictures;

        private const float TwoPictures = 1f / 30f; // the game dashes two frames after a run at the earliest

        /// <summary>The Round of the host's word about the end of a run: the strikes left, whether the place is one on the floor, and how far its knight glides on.</summary>
        internal static byte RoundOf(int left, bool isFixed, float glides) =>
            (byte)(left & Rounds - 1 | (int)Math.Round(Math.Min(MostGlides, Math.Max(0f, glides / GlideStep))) << GlideBit | (isFixed ? Fixed : 0));

        internal static int LeftOf(int round) => round & Rounds - 1;
        internal static float GlideOf(int round) => (round >> GlideBit & MostGlides) * GlideStep;

        /// <summary>The farthest glide that the word can say.</summary>
        internal const float FarthestGlide = MostGlides * GlideStep;
        private const int GlideBit = 3, MostGlides = 15;
        // Units, at most 3.45. It was 0.15, at most 2.25: enough for the knights of the usual cast (1.8), but the one of the signature that strikes six times glides up to 3.3,
        // and the guest's began its dashes up to 1.5 units short of the host's (spells-chaos 2026-12-30_22-42-16).
        private const float GlideStep = 0.23f;

#if DEBUG
        /// <summary>For shots-apart: how far the host's run ended from the one here, or null without a word that fits.</summary>
        internal bool HostsEnd(out float offX, out float offY)
        {
            offX = _offX;
            offY = _offY;
            return _fits;
        }
#endif

        /// <summary>How far the host's knight glides from the end of the run that has just ended here, once its word is here.</summary>
        internal float HostsGlide => _fits ? _there[_round].Glides : 0f;

        /// <summary>Once for each run: the way in which the host's knight runs on, of length 1. False: nothing to turn.</summary>
        /// <param name="ranX">How far this one has run on since the end of its run.</param>
        /// <param name="lacks">How much farther than that it goes: Lacks.</param>
        internal bool Turns(float ranX, float ranY, out float x, out float y, float lacks = 0f)
        {
            x = y = 0f;
            if (!_turn) return false;
            _turn = false;
            double angle = _there[_round].Way * Math.PI / 128;
            x = (float)Math.Cos(angle);
            y = (float)Math.Sin(angle);
            float ran = (float)Math.Sqrt(ranX * ranX + ranY * ranY) + lacks;
            _leftX = _offX + ran * x - ranX;
            _leftY = _offY + ran * y - ranY;
            return true;
        }

        /// <summary>By how much to move it in this step. False: not at all. Ask Turns before.</summary>
        internal bool Step(float sec, out float x, out float y)
        {
            x = y = 0f;
            if (_turn || _sec <= 0f || sec <= 0f) return false;
            float part = Math.Min(1f, sec / _sec);
            x = _leftX * part;
            y = _leftY * part;
            _leftX -= x;
            _leftY -= y;
            _sec -= sec;
            if (part >= 1f) _sec = 0f;
            return true;
        }

        /// <summary>A direction in one byte.</summary>
        internal static byte Way(float x, float y) => (byte)((int)Math.Round(Math.Atan2(y, x) * 128 / Math.PI) & 0xFF);

        /// <summary>The place in the two bytes that name an enemy in other words of its kind.</summary>
        internal static ushort Pack(float x, float y) => (ushort)(Byte(x) | Byte(y) << 8);
        /// <summary>The same for a place on the floor. Read it with X and Y too.</summary>
        internal static ushort PackFixed(float x, float y) => Pack(Nearest(x), Nearest(y));
        private static float Nearest(float v) => v - Lap * (float)Math.Floor(v / Lap + 0.5f);
        internal static float X(ushort place) => (sbyte)(place & 0xFF) / 16f;
        internal static float Y(ushort place) => (sbyte)(place >> 8) / 16f;

        private static float InReach(float v) => Math.Max(-Reach, Math.Min(Reach, v));
        private static int Byte(float v) => (int)Math.Round(InReach(v) * 16f) & 0xFF;
    }

    /// <summary>
    /// Guest: the last run of a phantom knight whose host's was cut short in it. One rule, whoever struck first and whenever the word comes: it ends where it was as long after its own last strike as the
    /// host's ran after that one's. Whether the knight is late (struck after the host's, or as the word is here already), ahead (past that place as the word comes) or at the end of its own run, which
    /// takes 0.15 s, and vanishing, which takes 0.35 s: what it ran too far it goes back. The host's time is that between its two words, so the way of the words does not count.
    /// Left over: a knight that is gone as the word comes, so one that struck over 0.4 s sooner. No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class CutRun
    {
        private readonly System.Collections.Generic.List<float> _secs = new System.Collections.Generic.List<float>(), _far = new System.Collections.Generic.List<float>(); // picture by picture
        private int? _hostStruckMs;
        private float? _hostsSec;
        private float _sec;
        private bool _runs;

        internal void HostStruckLast(int heardMs) => _hostStruckMs = heardMs;

        /// <summary>Without the word of its strike nobody knows how long it ran: the one here ends where it is.</summary>
        internal void HostIsGone(int heardMs) => _hostsSec = _hostStruckMs is int struck ? Math.Max(0f, (heardMs - struck) / 1000f) : 0f;

        /// <summary>It strikes for the last time.</summary>
        /// <param name="picture">How long this picture is: it is counted right after this, and the run begins with it.</param>
        internal void Strikes(float picture)
        {
            _secs.Clear();
            _far.Clear();
            _sec = -picture;
            _runs = true;
        }

        /// <summary>In each picture. True, once: it ends now, and goes back by so much.</summary>
        /// <param name="sec">How long this picture is, at the pace of the knight.</param>
        /// <param name="far">How far it is from where it struck.</param>
        /// <param name="vanishes">Its own run is over.</param>
        internal bool Ends(float sec, float far, bool vanishes, out float back)
        {
            back = 0f;
            if (!_runs) return false;
            if (!vanishes)
            {
                _sec += sec;
                _secs.Add(_sec);
                _far.Add(far);
            }
            if (!(_hostsSec is float hosts) || !vanishes && _sec < hosts) return false;
            _runs = false;
            if (hosts > 0f) back = Math.Max(0f, far - FarAfter(hosts, far));
            return true;
        }

        private float FarAfter(float hosts, float now)
        {
            float sec = 0f, far = 0f;
            for (int i = 0; i < _secs.Count; i++)
            {
                if (_secs[i] <= 0f) continue;
                if (_secs[i] >= hosts) return far + (_far[i] - far) * (hosts - sec) / (_secs[i] - sec);
                sec = _secs[i];
                far = _far[i];
            }
            return now; // it never ran as long
        }
    }
}
