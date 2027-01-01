using System;
using System.Collections.Generic;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// The numbers of the wizards and enemies as this copy has them, for the sync recorder: shield, health
    /// limit, armor, resistances, what relics and outfits do to each arcana, and status effects with their
    /// level. A "num" record is written when one of them changes.
    ///   key = w&lt;slot&gt; or e&lt;id&gt;, fields: name, value
    /// Names that begin with "sts." (a status effect; value = its level) or "s." (what differs from the
    /// arcana's own data) are 0 while there is no record of them. All others are written when first seen.
    /// </summary>
    internal sealed class StatMemory
    {
        private readonly bool _allFromNone;
        private readonly Dictionary<string, float> _last = new Dictionary<string, float>();
        private readonly HashSet<string> _seen = new HashSet<string>();
        private readonly List<string> _gone = new List<string>();

        /// <param name="allFromNone">Every name is 0 while there is no record of it.</param>
        internal StatMemory(bool allFromNone = false) => _allFromNone = allFromNone;

        internal void Begin() => _seen.Clear();

        /// <summary>True if the value has to be written.</summary>
        internal bool Changed(string name, float value)
        {
            _seen.Add(name);
            float rounded = (float)Math.Round(value, 2);
            bool known = _last.TryGetValue(name, out float last);
            if (known ? last == rounded : rounded == 0f && IsFromNone(name)) return false;
            _last[name] = rounded;
            return true;
        }

        /// <summary>Those of the last pass that this one did not see are back at 0.</summary>
        internal List<string> Gone()
        {
            _gone.Clear();
            foreach (var pair in _last)
                if (pair.Value != 0f && IsFromNone(pair.Key) && !_seen.Contains(pair.Key)) _gone.Add(pair.Key);
            foreach (string name in _gone) _last.Remove(name);
            return _gone;
        }

        private bool IsFromNone(string name) =>
            _allFromNone || name.StartsWith("sts.", StringComparison.Ordinal) || name.StartsWith("s.", StringComparison.Ordinal);
    }

    /// <summary>The names of an arcana's numbers, each put together once.</summary>
    internal sealed class SkillNames
    {
        internal readonly string Cooldown, MaxCharges, Level;
        private readonly string _start;
        private readonly Dictionary<string, string> _mods = new Dictionary<string, string>();

        internal SkillNames(string skill)
        {
            _start = "s." + skill + ".";
            Cooldown = _start + "cooldown";
            MaxCharges = _start + "maxCharges";
            Level = _start + "level";
        }

        /// <summary>".mod": a key such as "cooldown" is also the name of the value itself.</summary>
        internal string Mod(string key)
        {
            if (!_mods.TryGetValue(key, out string? name)) _mods[key] = name = _start + key + ".mod";
            return name;
        }
    }

    /// <summary>
    /// At which level of an arcana what a relic does to it is read. The level of a basic arcana is the step of its combo, that of some others the kind of their last
    /// cast, and it stays so until the next cast. Read at that level, the push of a blow under one relic was -6.30 after a third stroke and -3.60 for a guest
    /// who came back and had seen no stroke yet: red until the next one, though the relic did the same everywhere
    /// (fault-dropout-8s-on-death-rejoin 2026-12-29_15-26-45, 17.8 s). So it is read at one level that depends on the arcana's data alone.
    /// </summary>
    internal static class TellingLevel
    {
        /// <summary>The one with the largest number, counted from 0: there a relic that multiplies shows most, and one is never missed because the first is 0.</summary>
        internal static int Of(List<float> own)
        {
            int best = 0;
            for (int i = 1; i < own.Count; i++) if (Math.Abs(own[i]) > Math.Abs(own[best])) best = i;
            return best;
        }

        internal static int Of(List<int> own)
        {
            int best = 0;
            for (int i = 1; i < own.Count; i++) if (Math.Abs(own[i]) > Math.Abs(own[best])) best = i;
            return best;
        }

        /// <summary>A switch shows what sets it where it is the other way round by itself.</summary>
        internal static int Of(List<bool> own, bool set) => Math.Max(0, own.IndexOf(!set));
    }

    /// <summary>
    /// Whether the one colour of a body stays. Each blow gives it for 0.1 s of the game's time, and the end of any blow's takes it off, however
    /// many follow. Four looks a second caught some of these on each screen, and with a blow every quarter of a second the same look
    /// again and again (spells-chaos 2026-12-28_00-58-00_L1, 115.5 s and 183.0 s: the blows agreed). A blow's is a "cos" record, from the call that begins it (SyncRecorder.BodyFlashed).
    /// What stays is an enemy in hiding, 3 s and longer, or a colour that was left behind.
    /// </summary>
    internal sealed class LastingFlash
    {
        internal const float StaysSec = 0.5f; // the 0.1 s and the longest step of the game's time in one frame, 0.33 s

        private float _since = -1f;

        internal bool Stays { get; private set; }

        /// <summary>Every frame.</summary>
        /// <param name="now">The game's time: in slow motion and in a pause a blow's lasts longer too.</param>
        internal void Seen(bool on, float now)
        {
            if (!on) _since = -1f;
            else if (_since < 0f) _since = now;
            Stays = on && now - _since >= StaysSec;
        }
    }

    /// <summary>
    /// How large a body is drawn once that stays. A laser orb swells and shrinks with each attack (1.4 to 0.5 and back in 0.8 s), a body that falls
    /// into a pit shrinks: four looks a second caught other moments of the same movement on each screen (boss-sync-last2 2026-12-28_01-28-48,
    /// 19.7 and 23.2 s). A body that stays larger or smaller than on the other screen is what we look for.
    /// </summary>
    internal sealed class LastingSize
    {
        internal const float StaysSec = 0.5f; // as LastingFlash; none of those movements rests so long but at its end
        private const float Same = 0.01f;

        private const float Still = 0.0005f;

        private float _size, _rest, _since = -1f, _restsSince;

        /// <summary>The last size that stayed; 0 = none yet.</summary>
        internal float Value { get; private set; }

        /// <summary>Every frame.</summary>
        /// <param name="stopped">Its animation is held, as by ice: it can be in the middle of the movement.</param>
        /// <param name="now">The game's time: a movement stands still in a pause and lasts longer in slow motion.</param>
        internal void Seen(float size, bool stopped, float now)
        {
            if (stopped) _since = -1f;
            else if (_since < 0f || Math.Abs(size - _size) >= Same)
            {
                _size = _rest = size;
                _since = _restsSince = now;
            }
            else if (Math.Abs(size - _rest) >= Still)
            {
                _rest = size;
                _restsSince = now;
            }
            // How large it is now: an orb's attack ends at 0.99, its Idle is 1, and the first of the two was written down for good (last-boss-3 2026-12-28_03-39-25).
            // But not the first step of a movement: a wizard that begins to shrink in a pit was 0.99 on one screen (relics-duel-5 2026-12-28_04-54-03, 50.2 s).
            if (!stopped && now - _since >= StaysSec && (now - _restsSince >= StaysSec || Math.Abs(Value - _size) >= Same)) Value = size;
        }
    }

    /// <summary>
    /// To which side a body is drawn. The recorder looks at the end of a frame, and what is drawn then stays on the screen until the next one: the time of a frame belongs to
    /// the side of the look before it. Counted for the new side, a wizard that lay to the left for one frame of 101 ms and then to the right was written down as "to the right all along",
    /// and the comparison told of 222 ms to the wrong side that nobody had seen (soak-versus-4p 2026-12-29_22-02-09, 518.7 s).
    /// </summary>
    internal struct ShownSide
    {
        private bool _before;

        internal bool Left { get; private set; }

        /// <summary>Once in each frame. left: null while it cannot be seen; the side that was seen last counts.</summary>
        internal void Look(bool? left)
        {
            _before = Left;
            Left = left ?? Left;
        }

        /// <summary>How much of the time since the look before it was drawn to the left.</summary>
        internal float LeftSec(float frameSec) => _before ? frameSec : 0f;
    }

    /// <summary>
    /// How far a picture is as it begins. An attack can put its picture at a place and hold it there: an earth lancer's lies at a quarter through its whole
    /// wind-up, from the first update on. Whether the frame before it shows the picture at 0 depends on where the steps of the physics fall, on
    /// each screen anew, and the recording said "began at 0.00" here and "at 0.25" there (attack-meets 2026-12-28_03-37-30, 50.4 s).
    /// So a jump in its first two frames counts as its beginning.
    /// A flame zone enemy throws again when its picture has just come to its end, and puts it to the middle as it throws. Until then it holds the picture at 0: for a
    /// frame or three, or not at all, by the frames of each screen (playthrough-loop 2026-12-28_07-03-33, 1451.1 and 1456.4 s). So a picture that has
    /// stood still since it began, and not for longer than a start may be off, begins where it is put.
    /// One that has stood still for longer does not, also if that were only two frames: a boss holds Ready at 0 for its whole wind-up (0.2 s) and then puts it to the middle. On a guest
    /// two frames of 138 and 82 ms were all of that, and the recording said that the boss was shown half way through (soak-coop-3p 2026-12-30_08-35-52, 871.4 s).
    /// </summary>
    internal static class PictureStart
    {
        internal const int Frames = 2;
        private const float JumpSec = 0.05f; // more than it can go by itself, beyond the time of the frame
        private const float StoodSec = 0.05f; // "startMs" of the comparison

        /// <param name="frame">Which frame of the picture this is, the one in which it began being 0.</param>
        /// <param name="shown">How far it was in the frame before, 1 = its end.</param>
        /// <param name="lengthSec">Of the whole picture.</param>
        /// <param name="stoodSec">For how long it has not moved at all since it began, -1: it has moved.</param>
        internal static bool IsPut(int frame, float shown, float now, float lengthSec, float frameSec, float stoodSec = -1f) =>
            frame >= 1 && (stoodSec >= 0f ? stoodSec <= StoodSec : frame <= Frames) && Jumps(shown, now, lengthSec, frameSec);

        /// <summary>It is further than it can have gone by itself in this frame. An arcana that is charged holds its picture still and puts it on as it is let go. A blow in that
        /// very frame ended it on the host, and one frame before on both guests: 0.30 and 0.00 of the picture after 0.3 s (moments-versus 2026-12-28_23-31-32, 195.0 s).
        /// So one that stood still until its last frame ends where it stood.</summary>
        internal static bool Jumps(float shown, float now, float lengthSec, float frameSec) => lengthSec > 0f && (now - shown) * lengthSec > frameSec + JumpSec;
    }
}
