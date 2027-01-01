using System;
using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    internal struct PictureSide
    {
        public ushort Enemy;
        public byte State;  // the number of the state that puts it up
        public byte Number; // which picture of that state, from 0
        public byte Side;   // as the game's FacingDirection: 0 up, 1 right, 2 down, 3 left
        public byte Name;   // of the picture without its side, see PictureSides.Split
    }

    // PictureSide 0x4E, host to guests: to which side an enemy's picture looks, sent as the host puts it up, see EnemyPictures.
    //   [u16 enemy][u8 number of its state][u8 number of the picture * 4 + side][u8 name]
    internal static class PictureSideWire
    {
        internal static byte[] Write(PictureSide p)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(p.Enemy);
                w.Write(p.State);
                w.Write((byte)(p.Number << 2 | p.Side & 3));
                w.Write(p.Name);
                return ms.ToArray();
            }
        }

        internal static PictureSide Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var p = new PictureSide { Enemy = r.ReadUInt16(), State = r.ReadByte() };
                byte both = r.ReadByte();
                p.Number = (byte)(both >> 2);
                p.Side = (byte)(both & 3);
                p.Name = r.ReadByte();
                if (ms.Position != ms.Length) throw new InvalidDataException("picture: bytes left over");
                return p;
            }
        }
    }

    /// <summary>
    /// The pictures of one enemy that look to a side, counted alike on every screen, and on a guest what the host said of them.
    /// No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class PictureSides
    {
        internal const int Up = 0, Right = 1, Down = 2, Left = 3;
        internal const int Most = 64;            // of one state; the host says nothing of later ones
        private const int Kept = 16;
        private const float SamePutSec = 0.1f;   // some states put the same picture up in every frame
        private const float NewsSec = 0.06f;     // between two messages of the stream (20 Hz) and a frame
        private const float MostBehindSec = 0.3f;
        private const float AheadSec = 0.3f;     // a copy that turned by itself is ahead of the host's word of it by no more
        private const float MostLateSec = 0.6f;  // so long ago the host can have made the turn that a late copy makes now
        private const float OldSec = 3f;          // a word about a state: its number comes round again after 256 states

        private static readonly string[] Sides = { "Up", "Right", "Down", "Left" };
        // These follow the enemy as it turns, on a guest too (Entity.PlayAnimOnFaceDirChange).
        private static readonly string[] Turning = { "Idle", "Run", "Walk" };

        /// <summary>False: this picture has no side, or one that goes with every turn.</summary>
        internal static bool Split(string picture, out int side, out byte name)
        {
            name = 0;
            for (side = 0; side < Sides.Length; side++)
            {
                int length = picture.Length - Sides[side].Length;
                if (length <= 0 || !picture.EndsWith(Sides[side], StringComparison.Ordinal)) continue;
                foreach (string turning in Turning)
                    if (length == turning.Length && picture.StartsWith(turning, StringComparison.Ordinal)) return false;
                for (int i = 0; i < length; i++) name = (byte)(name * 31 + picture[i]);
                return true;
            }
            return false;
        }

        internal static string With(string picture, int from, int to) => picture.Substring(0, picture.Length - Sides[from].Length) + Sides[to];

        private int _state = -1, _number;
        private byte _name;
        private float _putAt, _start;
        private int _frame = -2;
        private bool _everyFrame; // it has been put up in one frame after the other

        /// <summary>Which picture of its state this is. One that is put up again at once, or goes on, is still the same.</summary>
        /// <param name="start">Where in the picture it is told to begin.</param>
        /// <param name="goesOn">That is where it is already: it only turns.</param>
        /// <param name="now">In the game's time.</param>
        /// <param name="frame">The number of the frame on this screen.</param>
        internal int Count(int state, byte name, float start, bool goesOn, float now, int frame)
        {
            if (_nextIs >= 0)
            {
                _state = state;
                _number = _nextIs;
                _name = name;
                _start = start;
                _putAt = now;
                _frame = frame;
                _everyFrame = false;
                return _number;
            }
            bool same = state == _state && name == _name && start == _start && frame - _frame <= 1;
            if (state != _state)
            {
                _state = state;
                _number = 0;
            }
            // The fire boss winds up at the first moment of his dash and sets off in its middle, a rogue stabs four times from the end of its picture. Counted
            // as one, the copy turned to where the host's went next (attack-meets 2026-12-28_07-00-00, 963.7 and 19.3 s).
            else if (name != _name || !goesOn && (start != _start || now - _putAt > SamePutSec && !(same && _everyFrame))) _number++;
            // One long frame of the host amid the wind-up of the earth boss's throw counted as a second picture, and his guests looked for the words about all
            // later ones under the wrong number: he threw to the right on the host and down on both guests (playthrough-hard 2026-12-28_07-15-55, 314.5 s).
            _everyFrame = same;
            _frame = frame;
            _name = name;
            _start = start;
            _putAt = now;
            return _number;
        }

        /// <summary>
        /// The next picture has this number in its state, by the game's own count; -1: it is counted. A thunder rogue's touch came late on a guest, and his second stab
        /// 31 ms after the first. Both counted as one picture, and the third and the fourth looked to where the host's one before had (ground-aims 2026-12-29_02-37-41, 156.6 s).
        /// </summary>
        internal void NextIs(int number) => _nextIs = number;
        private int _nextIs = -1;

        /// <summary>What it put up until now does not count: a guest went through a state that the host's never had.</summary>
        internal void StartOver() => _state = -1;

        private struct Told
        {
            public PictureSide It;
            public float At;
        }

        private readonly List<Told> _told = new List<Told>(); // oldest first

        internal void Hear(PictureSide news, float now)
        {
            _told.RemoveAll(t => t.It.State == news.State && t.It.Number == news.Number); // it turned since
            if (_told.Count == Kept) _told.RemoveAt(0);
            _told.Add(new Told { It = news, At = now });
        }

        /// <summary>The host has put this picture up.</summary>
        internal bool Knows(int state, int number, byte name, float now) =>
            _told.Exists(t => t.It.State == state && t.It.Number == number && t.It.Name == name && now - t.At <= OldSec);

        /// <summary>To which side the host's picture looked. Null: no word of it yet, or it was another picture.</summary>
        internal int? SideOf(int state, int number, byte name, float now)
        {
            int at = _told.FindIndex(t => t.It.State == state && t.It.Number == number && t.It.Name == name && now - t.At <= OldSec);
            if (at < 0) return null;
            _shownIn = state;
            _own = -1;
            _side = _told[at].It.Side;
            _toldAt = _told[at].At;
            _behind = Math.Max(0f, Math.Min(now - _toldAt, MostBehindSec));
            return _told[at].It.Side;
        }

        // How much later than the host's word the picture shown now was put up. The stream's facing is news of the same moment as that word, and
        // would mirror a picture before its time: the air boss dashed to the right and was looking to the left on guests, where he went next.
        private int _shownIn = -1, _side, _facing = -1;
        private int _spokeOf = -1; // the state that _facing is about
        private int _own = -1; // to where the copy's own attack has turned it since that picture
        private int _ownAgainst; // what the stream said then
        private float _behind, _toldAt, _facingSince, _ownAt;
        private int _facingIn = -1; // the state in which the stream began to say _facing
        private int _missed = -1;   // what it said before that, in the same state, if the copy has not turned that way by itself
        private bool _didSo;        // it has, for what the stream says now
        private float _missedSince;

        /// <summary>
        /// Guest, in every frame: which way the copy looks. A picture that the copy had put up to the right side by itself was mirrored in the next frame, back to
        /// the side of the one before it, until the stream had caught up or the state was over: the second stab of a thunder rogue, a pose of the earth boss
        /// (attack-meets 2026-12-28_08-50-26, 29.5 s; hit-count 2026-12-28_08-58-41, 156.0 s). The side that the host said of the picture counts until then.
        /// </summary>
        /// <remarks>
        /// Not every picture is spoken of: the fire boss ends his combo by sliding (the slide after a line of fire is, EnemyPictures.Slides). The copy
        /// turned for it at the right moment, and was turned back to the side of the dash before it for 0.24 s (playthrough 2026-12-28_09-33-50, 1019.0 s).
        /// Where the copy's own turn and the stream agree there is nothing to wait for. That holds too if the copy turned first: the stream still told of the dash in that
        /// frame, the turn was forgotten over it, and the last boss slid mirrored for 0.23 s and for 0.37 s (last-boss 2026-12-29_23-29-41, 48.8 s).
        /// </remarks>
        /// <param name="streamed">What the newest message says. Null: that is about another state.</param>
        /// <param name="shown">How it was to look so far.</param>
        /// <param name="own">How it looks now: something else if its own attack has turned it since.</param>
        internal int Facing(int state, int? streamed, int shown, int own, float now)
        {
            int before = _facing;
            // First what the host says, then what the copy did. The word that the fire boss had turned back came in the very frame in which his copy set off: its turn was taken for the one that
            // the stream had told of until then, and the word undid it at once (own-kicks 2026-12-30_15-44-32, 71.8 s).
            if (streamed is int says) Says(state, says, now);
            if (state != _shownIn) _shownIn = _own = -1; // its number comes round again
            else if (own != shown)
            {
                _own = own;
                _ownAgainst = before;
                _ownAt = now;
                _didSo |= own == _facing;
                // Its wind-up was longer than the host's, by slow motion or a long frame after the picture had been put up: the fire boss dashed to the left and had turned back for his throw
                // before the copy set off, which then dashed with its back to the front (own-kicks 2026-12-30_12-49-46, 71.9 s). The copy is as far behind as that turn is old.
                if (own == _missed && own != _facing && _facingIn == state && now - _missedSince <= MostLateSec)
                {
                    _behind = Math.Max(_behind, now - _missedSince);
                    _missed = _own = -1;
                    _side = own;
                    return own;
                }
            }
            // The host's boss turned at his last aim and was struck 150 ms later, as his copy turned: the stream spoke of the stun, no word came of the turn any more, and the
            // copy was mirrored back until its own attack was over (attack-meets-2 2026-12-29_04-31-29, 523.8 s). The last word about this state still counts then.
            if (streamed != null) _spokeOf = state;
            else if (_spokeOf == state && _own >= 0 && _own == _facing) streamed = _own;
            if (!(streamed is int way) || way != _own && !MayTurn(state, way, now)) return state == _shownIn ? _side : shown;
            if (way == _own || way != _ownAgainst || now - _ownAt > AheadSec) _own = -1;
            _side = way;
            return way;
        }

        /// <summary>Guest: may the copy look the way now that the newest message says?</summary>
        /// <param name="now">In real time, as for the two above.</param>
        internal bool MayTurn(int state, int facing, float now)
        {
            Says(state, facing, now);
            if (state != _shownIn) return true;
            float since = _facingSince < _toldAt ? _toldAt + NewsSec : _facingSince; // the first: sent before the picture
            return now - since >= _behind;
        }

        private void Says(int state, int facing, float now)
        {
            if (facing == _facing) return;
            _missed = _facingIn == state && _shownIn == state && !_didSo ? _facing : -1;
            _didSo = false;
            _missedSince = _facingSince;
            _facing = facing;
            _facingIn = state;
            _facingSince = now;
        }
    }
}
