using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// How many charges the arcana of one wizard have left on the host. Every game counts them itself, and
    /// after a blow in the moment of a shot one has fired it and another has not. The count says how often some
    /// arcana fire, so from then on the casts would differ.
    /// </summary>
    internal sealed class SkillCharges
    {
        internal const int Slots = 6;       // Player.assignedSkills
        internal const byte Full = 255;     // also: no arcana, or one without charges
        private const float SteadySec = 0.05f; // three states: after a longer gap nobody knows when a count changed
        // No message was lost: a slow computer, here or there. A clock that is set then is wrong by one such picture at most; one that is never set drifts by some of one with each charge.
        private const float SlowFrameSec = 0.1f;
        private const float ShotsSec = 0.25f; // the shots of one cast follow each other faster (about 0.1 s)
        private const float SettleSec = 0.15f; // a cast or a new charge is not shown everywhere in the same moment

        private const float KeptSec = 5f; // longer than any round trip

        private const float CastToComeSec = 0.6f; // as long as a button stays down for such a cast (PressQueue.LoneTapMs)

        private readonly byte[] _host = NewCounts();
        private readonly byte[] _before = NewCounts(); // what the news before this one said
        private readonly float[] _since = new float[Slots]; // when the difference began, 0 = there is none
        private readonly bool[] _regained = new bool[Slots];
        private float _heardAt = float.NegativeInfinity;
        private readonly byte[] _beforeShots = NewCounts();
        private readonly float[] _shotAt = new float[Slots]; // when the count last went down, 0 = not since it went up

        private readonly bool[] _casting = new bool[Slots];
        private readonly ushort[] _castFrom = new ushort[Slots];
        private readonly int[] _hadAtCast = new int[Slots];
        private readonly bool[] _unanswered = new bool[Slots]; // the host has not met the press of the cast yet
        private readonly bool[] _counted = new bool[Slots];    // the cast that begins now has the host's count already
        private readonly int[] _left = new int[Slots];
        private readonly float[] _firedAt = new float[Slots];
        private readonly bool[] _open = new bool[Slots];
        private readonly ushort[] _castUntil = new ushort[Slots];

        private readonly int[] _most = new int[Slots]; // charges of the full arcana, 0 = not known

        /// <summary>Guest: how many charges the arcana can have now. During a cast that says nothing, see AtStart.</summary>
        internal void NoteMost(int slot, int most, bool casting)
        {
            if (!casting) _most[slot] = most;
        }

        /// <summary>
        /// Guest: how many charges a cast began with, of which the host said "count". A relic can empower a cast as it
        /// begins (the magician's hat): the arcana can then hold more charges than before, but has not got them.
        /// fillsItself: an arcana that takes a number of its own as it begins, the signature of ShootArrow with its 20 arrows. Taken for
        /// one with the hat, it fired as many as the ordinary one on guests: 7 (spells-air 2026-12-27_21-52-33, 101.1 s).
        /// </summary>
        internal int AtStart(int slot, byte count, int mostNow, bool fillsItself = false) =>
            count != Full ? count : !fillsItself && _most[slot] > 0 ? System.Math.Min(_most[slot], mostNow) : mostNow;

        /// <summary>
        /// Guest: with how many charges a cast goes on that has just begun here. have: what it has. One that fills itself has done so on
        /// this screen too, whatever was left on the host before it.
        /// </summary>
        internal int AtCopysStart(int slot, int have, int mostNow, bool fillsItself, float now) =>
            fillsItself ? have : AtStart(slot, AtCastStart(slot, now), mostNow);

        internal static byte[] NewCounts()
        {
            var counts = new byte[Slots];
            for (int i = 0; i < Slots; i++) counts[i] = Full;
            return counts;
        }

        internal static byte Count(int charges, int most) =>
            charges == most || charges >= Full ? Full : (byte)(charges < 0 ? 0 : charges);

        // One byte while everything is full, else a bit and a byte for each that is not.
        internal static void Write(BinaryWriter w, byte[] counts)
        {
            int mask = 0;
            for (int i = 0; i < Slots; i++)
                if (counts[i] != Full) mask |= 1 << i;
            w.Write((byte)mask);
            for (int i = 0; i < Slots; i++)
                if (counts[i] != Full) w.Write(counts[i]);
        }

        internal static void Read(BinaryReader r, byte[] counts)
        {
            int mask = r.ReadByte();
            if (mask >= 1 << Slots) throw new InvalidDataException("charges of an unknown slot");
            for (int i = 0; i < Slots; i++) counts[i] = (mask & (1 << i)) != 0 ? r.ReadByte() : Full;
        }

        /// <summary>Guest: what the host said last.</summary>
        internal byte this[int slot] => _host[slot];

        /// <param name="gapless">No message was lost since the last news.</param>
        internal void Hear(byte[] counts, float now, bool gapless = false)
        {
            bool steady = now - _heardAt <= (gapless ? SlowFrameSec : SteadySec);
            _heardAt = now;
            for (int i = 0; i < Slots; i++)
            {
                _before[i] = _host[i];
                if (counts[i] != _host[i]) _since[i] = 0f;
                _regained[i] = steady && counts[i] > _host[i];
                if (counts[i] > _host[i]) _shotAt[i] = 0f;
                else if (counts[i] < _host[i])
                {
                    if (!Shoots(i, now)) _beforeShots[i] = _host[i];
                    _shotAt[i] = now;
                }
                _host[i] = counts[i];
            }
        }

        private bool Shoots(int slot, float now) => _shotAt[slot] > 0f && now - _shotAt[slot] <= ShotsSec;

        /// <summary>
        /// Guest: the host's count at the start of the cast that begins here now. This copy can be so late that
        /// the news already lacks the first shots of that cast.
        /// </summary>
        internal byte AtCastStart(int slot, float now) => Shoots(slot, now) ? _beforeShots[slot] : _host[slot];

        /// <summary>
        /// Guest, own wizard: the host's count at the start of the cast whose press it has met in this news and not
        /// in the one before. When news were lost, this one can already lack the first shots; a charge can also
        /// have come back just before the cast.
        /// </summary>
        internal byte AtOwnCastStart(int slot) => System.Math.Max(_before[slot], _host[slot]);

        /// <summary>Guest: the host's wizard got a charge back just before this news.</summary>
        internal bool Regained(int slot) => _regained[slot];

        /// <summary>
        /// Guest: the clock for the next charge begins again now, as the host's has just done. Only where the counts agree or this screen lacks
        /// just that one: any other difference is a cast that is still under way.
        /// </summary>
        internal bool SetsClock(int slot, int have, int onHost, bool casting) => !casting && _regained[slot] && (have == onHost || have == onHost - 1);

        private struct Shortening
        {
            internal int Slot;
            internal float Sec, Rest, At;
        }

        private readonly List<Shortening> _shortened = new List<Shortening>();

        /// <summary>Guest: a relic or a spell has just taken "sec" off the clock of the next charge here, which had "rest" to go. Less than 0: given back.</summary>
        internal void Shortened(int slot, float sec, float rest, float now)
        {
            _shortened.RemoveAll(one => now - one.At > KeptSec);
            _shortened.Add(new Shortening { Slot = slot, Sec = sec, Rest = rest, At = now });
        }

        /// <summary>
        /// Guest: SetsClock said yes. By how much the clock of the charge after this one is shorter than a whole one, as the host's is: what was taken off it here since the last charge
        /// came back, and what was more than that charge still lacked, for the game takes the rest off the next one. Without that every such relic was lost on the guest and its next charge
        /// came up to a round trip late. have, onHost: as in SetsClock. ahead: by how much this copy is ahead of the news; what is older than that the host had taken off the charge before.
        /// </summary>
        internal float TakenOffNext(int slot, int have, int onHost, float ahead, float now)
        {
            float sum = 0f;
            for (int i = _shortened.Count - 1; have == onHost && i >= 0; i--)
            {
                var one = _shortened[i];
                if (one.Slot != slot) continue;
                if (now - one.At > ahead + SlowFrameSec) break;
                bool before = one.At + one.Rest - one.Sec <= now; // that charge has come back since
                sum += before ? System.Math.Max(one.Sec - one.Rest, 0f) : one.Sec;
                if (before) break;
            }
            _shortened.RemoveAll(one => one.Slot == slot);
            return System.Math.Max(sum, 0f);
        }

        /// <summary>
        /// Guest: true once when a cast begins. An arcana that fires one shot for each charge counts them a
        /// moment later, and the host may have got one back just before the cast.
        /// </summary>
        internal bool CastBegins(int slot, bool casting)
        {
            bool begins = casting && !_casting[slot];
            _casting[slot] = casting;
            return begins;
        }

        /// <summary>
        /// Guest, own wizard, for an arcana that fires one shot for each charge: how many charges it must have
        /// now, once in each cast: when the host's wizard has met the press (met: the input it has met last).
        /// Its count is that at the start of the host's cast, and here some may be fired already. Else null.
        /// Without a charge left the cast has stopped firing, and goes on only if the host's is not over.
        /// begun: the newest input when the cast began here, not when this is first asked. In between can lie a long frame, and
        /// then the host's count was taken one news too late: it lacked a shot already, and the own wizard fired one too few.
        /// began: how many shots the volley started to fire, 0 = it has not started. The count of the last news can be from before a
        /// charge came back: after 0.3 s without news a wizard that had fired both of its two was taken to have had one, was given one
        /// back and threw a third arc that the host never had (playthrough-air 2026-12-28_12-45-02, 561.8 s).
        /// </summary>
        internal int? OwnCastCount(int slot, bool casting, int have, int onHost, ushort begun, ushort met, bool hostCasts, float now,
                                    bool fillsItself = false, int began = 0)
        {
            if (CastBegins(slot, casting))
            {
                _castFrom[slot] = begun;
                // The first news of a cast can come after its first shot: then the count of the last news before it
                // is that of the start. Without that the host's count gave the fired shot back, and this screen
                // showed one shot more than the host fired.
                _hadAtCast[slot] = _left[slot] = began > 0 ? System.Math.Max(began, have) : System.Math.Max(have, _left[slot]);
                _unanswered[slot] = !_counted[slot];
                _counted[slot] = false;
            }
            if (have < _left[slot]) _firedAt[slot] = now;
            _left[slot] = have;
            if (!casting) _unanswered[slot] = false;
            if (!_unanswered[slot] || (short)(met - _castFrom[slot]) < 0) return null;
            _unanswered[slot] = false;
            if (fillsItself || (have <= 0 && !hostCasts)) return null; // the first: what the host had before does not count
            return System.Math.Max(onHost - (_hadAtCast[slot] - have), 0);
        }

        /// <summary>
        /// Guest, own wizard: between two casts it has been given the host's count, "count". That is no shot. Kept at the count from before,
        /// the next cast took the difference for a shot fired ahead of the host's news, and fired one too few.
        /// </summary>
        internal void Given(int slot, int count) => _left[slot] = count;

        /// <summary>Guest, own wizard: the cast that has just begun has the count of the host's cast.</summary>
        internal void CountedAtStart(int slot) => _counted[slot] = true;

        /// <summary>Guest, own wizard: how long ago the last shot of this cast was seen.</summary>
        internal float SinceShot(int slot, float now) => now - _firedAt[slot];

        /// <summary>
        /// Guest, own wizard: true during its cast and until the host's wizard has met the input that was the
        /// newest when it ended (met: the one it has met last). Before that the host's cast is not over.
        /// </summary>
        internal bool OwnCastOpen(int slot, bool casting, ushort newest, ushort met)
        {
            if (casting)
            {
                _open[slot] = true;
                _castUntil[slot] = newest;
            }
            else if ((short)(met - _castUntil[slot]) >= 0) _open[slot] = false;
            return _open[slot];
        }

        /// <summary>
        /// Guest: whether its copy must take the host's count now. During the cast it must not: the arcana
        /// itself counts down. ahead: by how many seconds the copy is ahead of the host's news.
        /// toCome: this copy has yet to begin a cast that its player has begun, which takes a charge of its own. The host's 0 made the arcana cold here before that: the second Chaos Lunge
        /// of one held button was never seen on a friend's screen after a picture of 0.25 s (no-aim 2026-12-31_04-10-13, 18.2 s).
        /// </summary>
        internal bool MustTake(int slot, byte have, bool casting, float now, float ahead = 0f, bool toCome = false)
        {
            if (casting || have == _host[slot]) _since[slot] = 0f;
            else if (_since[slot] == 0f) _since[slot] = now;
            else if (now - _since[slot] >= SettleSec + ahead + (toCome ? CastToComeSec : 0f))
            {
                _since[slot] = 0f;
                return true;
            }
            return false;
        }
    }
}
