using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // Host: which enemies go into this tick's EnemyState message. One that moves or acts is in every
    // message. The stream is unreliable, so its last change is repeated for a moment, and after that an
    // enemy at rest is only sent now and then: for a guest that missed all of it, or has just arrived.
    internal sealed class EnemyStream
    {
        internal const int RepeatTicks = 5; // after the last change
        internal const int RestTicks = 8;   // 0.4 s at 20 Hz: below the 0.5 s in which screens must agree

        private struct Sent
        {
            public EnemyStateEntry Entry;
            public ushort ChangedAt;
            public bool Resting;
        }
        private readonly Dictionary<int, Sent> _sent = new Dictionary<int, Sent>();

        internal void Clear() => _sent.Clear();

        // Removes from the list what need not be sent. The calm ones only move: every other message does, until their state changes.
        internal void KeepDue(ushort tick, List<EnemyStateEntry> entries, HashSet<int>? calm = null)
        {
            int kept = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                bool known = _sent.TryGetValue(entry.Id, out var sent);
                if (known && (tick + entry.Id) % 2 != 0 && calm != null && calm.Contains(entry.Id) && sent.Entry.StateSeq == entry.StateSeq) continue;
                if (!known || !EnemyWire.LooksSame(sent.Entry, entry))
                    _sent[entry.Id] = sent = new Sent { Entry = entry, ChangedAt = tick };
                else if (!sent.Resting && (ushort)(tick - sent.ChangedAt) > RepeatTicks)
                {
                    sent.Resting = true;
                    _sent[entry.Id] = sent;
                }
                // By id, so that they do not all come in the same message.
                if (!sent.Resting || (tick + entry.Id) % RestTicks == 0) entries[kept++] = entry;
            }
            entries.RemoveRange(kept, entries.Count - kept);
        }

        /// <summary>Puts short states of one enemy that have just ended (EndedStates) before its present one.
        /// Such an entry is what the enemy was as that state ended.</summary>
        internal static void AddMissed(List<EnemyStateEntry> entries, List<EnemyStateEntry> missed)
        {
            int at = entries.FindIndex(e => e.Id == missed[0].Id);
            if (at >= 0) entries.InsertRange(at, missed);
        }
    }

    // Host: the short states of one enemy that have just ended. Every message repeats them for a moment. A state of a tenth of a
    // second is told of in two or three messages, and one that is over before the next message in that one alone: a guest that
    // lost them never heard of the state (fault-lossy-5, 2026-12-27: two lost in a row, and three birds stood still for longer).
    internal sealed class EndedStates
    {
        internal const int LongestMs = 200;       // a longer one that was told of is in at least four messages itself
        internal const float RepeatSec = 0.15f;   // three messages; below what a guest still shows (EnemyTrack.TooOld)

        private readonly List<EnemyStateEntry> _entries = new List<EnemyStateEntry>();
        private readonly List<float> _endedAt = new List<float>();

        /// <param name="entry">The enemy as the state ends; its age is how long the state lasted.</param>
        /// <param name="told">A message has told of the state while it ran. None has if one long frame of the host was all of it: a
        /// lancer's dash of 0.31 s, whose smoke and glow no guest saw (enemies-earth, 2026-12-27).</param>
        internal void Add(EnemyStateEntry entry, float now, bool told = true)
        {
            if (told && entry.AgeMs > LongestMs) return;
            _entries.Add(entry);
            _endedAt.Add(now);
        }

        /// <summary>Those to be told of in a message that goes out now, oldest first.</summary>
        internal List<EnemyStateEntry> Due(float now)
        {
            while (_endedAt.Count > 0 && now - _endedAt[0] > RepeatSec)
            {
                _endedAt.RemoveAt(0);
                _entries.RemoveAt(0);
            }
            return _entries;
        }

        /// <summary>For the news of its death: the last of them that is no blow, null = none. A dash that began and ended in that death
        /// between two messages is in none of the stream, since a dead enemy is not in it.</summary>
        internal EnemyStateEntry? LastBeforeDeath(float now)
        {
            var due = Due(now);
            for (int i = due.Count - 1; i >= 0; i--)
                if (!EnemyTrack.Interrupts(due[i].State)) return due[i];
            return null;
        }
    }

    // Host: what the attack before a blow or a death had let off. A lancer threw its javelin and struck once more, and died in the frame after
    // that: no message told of the strike, so the guests' copies were still in the throw, and the death spoke only of the strike. The
    // javelin hurt on the host, and no guest saw it (ground-aims 2026-12-27_21-59-49, 67.3 s). So a state that no guest hears of
    // leaves what was said of the one before it, as its time counts for that one too (StateSpan).
    internal struct LetOffBefore
    {
        internal bool CameOff { get; private set; }
        internal byte Steps { get; private set; }
        internal byte Notes { get; private set; } // of a boss's attack; of an archer's: 1 = its bow was heard
        internal float SteppedAt { get; private set; }

        /// <summary>
        /// Its last step can still be missing on a guest, which only the next blow can say then. Later every copy has made it or waits no more, and the blow
        /// can speak of a newer attack.
        /// </summary>
        internal bool StillCounts(float now) => Steps > 0 && now - SteppedAt < LateAttack.LongestShortSec;

        /// <summary>A state ends.</summary>
        /// <param name="heardOf">Guests are told of it.</param>
        /// <param name="steppedAt">When it came to the last of its steps.</param>
        internal void Ends(bool heardOf, bool cameOff, byte steps, byte notes, float steppedAt)
        {
            if (!heardOf) return;
            CameOff = cameOff;
            Steps = steps;
            Notes = notes;
            SteppedAt = steppedAt;
        }
    }

    // Host: how long an enemy was in the state before. A guest does not go on to the next one earlier. Two changes can
    // fall between two messages: a guest never hears of the state in between, so its time counts for the one before
    // it. Else a guest cut that one short; the super rogue hides after exactly one second and then stayed visible.
    internal struct StateSpan
    {
        private const float UpdatedSec = LateAttack.UpdatedSec + 0.001f; // it goes out in whole milliseconds
        private const float SeenSec = 0.0015f; // 1 of them. 0 says that it was left in the moment in which it began (EnemyTrack.LeftAtOnce)

        private float _since;
        private int _frame;
        private bool _told;
        internal float Before { get; private set; }

        /// <param name="now">Time.time. While the engine moves the bodies that is the time of the physics step, up to 0.01 s behind the frame: a blow
        /// from there ended a dash in its second frame, when its puff of air was out, and the news said 0.019 s, too short for one
        /// (playthrough-air 2026-12-28_09-57-31, 868.9 s, both guests). So the frames count too. A step right at the beginning of the next frame comes less
        /// than a millisecond after the one before: the last boss's dash was hurt then, and guests left it out (playthrough-loop 09-57-30, 2177.7 s).</param>
        /// <param name="frame">Time.frameCount.</param>
        internal void Enter(float now, int frame = 0)
        {
            float ran = now - _since;
            if (frame > _frame + 1 && ran < UpdatedSec) ran = UpdatedSec;
            else if (frame > _frame && ran < SeenSec) ran = SeenSec;
            Before = ran + (_told ? 0f : Before);
            _since = now;
            _frame = frame;
            _told = false;
        }

        internal void Told() => _told = true;

        /// <summary>The first state of an enemy that is announced only now: guests show it from here on.</summary>
        internal void Announced(float now, int frame = 0)
        {
            _since = now;
            _frame = frame;
            _told = true;
            Before = 0f;
        }

        internal bool IsTold => _told;

#if DEBUG
        /// <summary>For tests: a message has told of this state, and it has gone on for so long that the guests show it too.</summary>
        internal bool IsShown(float now) => _told && now - _since >= ShownBySec;

        /// <summary>A copy begins a state up to a quarter of a second late (EnemyStateSync.MaxLate). A boss rests for half a second at least.</summary>
        internal const float ShownBySec = 0.3f;
#endif
    }

    /// <summary>What the host says of a stun in one number: how long it is (1 = the usual), and less than zero if no stars are over the enemy.</summary>
    internal static class StunShows
    {
        internal static float Said(float length, bool stars) => stars ? length : -length;
        internal static float LengthOf(float said) => Math.Abs(said);
        internal static bool HasStars(float said) => said > 0f;

        /// <summary>Guest: the host's enemy has stars, and a stun of this length alone gives none.</summary>
        internal static bool LacksStars(float said, bool shown) => HasStars(said) && !shown;

        private const float LateSec = 0.15f;

        /// <summary>
        /// Guest: the time of the stars is up, for so long already. The host's may have had a frame left when the next blow came, and turn on; that word is
        /// on its way. So these stay for a moment. They went, and came anew with their sound, on both guests (moments-random 2026-12-29_03-12-18, 279.8 s).
        /// </summary>
        internal static bool StayFor(float upSince) => upSince < LateSec;

        /// <summary>
        /// Every screen: the stars of a wizard go when its stun does. In the game they have a clock of their own, and the stun ends with its picture, which is a frame behind it. A blow
        /// in that frame lengthened the stun and found the stars gone, and the game does not bring those back: a guest's wizard lay for 1.3 s without them, while the host, whose
        /// frame had been a long one, still had them (boss-sync-last3 2026-12-30_00-26-30, 20.1 s).
        /// </summary>
        internal static bool GoWithTheStun(bool overAWizard, bool stunned, bool ofThisStun) => overAWizard && stunned && ofThisStun;

        /// <summary>
        /// Guest: the stars of a boss, a small boss, a pinata or a boss dummy. On the host one clock ends both stun and stars, and the copy's stun ends by the host's word: while it goes on,
        /// the host's may have got more time by a blow that is on its way (last-boss-3 2027-01-01_13-19-48, 48.0 s).
        /// </summary>
        internal static bool GoWithTheClock(bool ofThisStun, bool isTheHosts) => ofThisStun && isTheHosts;
    }

    /// <summary>
    /// Guest: a blow or a death of the host's enemy ends an attack that the copy here began a little later. What the
    /// host's had let off by then is real there, and hit wizards on a screen that never showed it. So the copy goes on
    /// until its attack has lasted as long.
    /// </summary>
    internal static class LateAttack
    {
        internal const float LongestSec = 0.15f;     // a blow and a death do not wait longer
        internal const float ShownWithinSec = 0.25f; // an attack that ended longer ago is over here too
        // For a part that the host's attack had and the copy has not: a copy's state begins up to a quarter of a second late
        // (EnemyStateSync.MaxLate), and what the host's let off hurts there, seen or not.
        internal const float LongestShortSec = 0.3f;

        /// <param name="ran">How long the attack has run here.</param>
        /// <param name="ranOnHost">How long the host's ran.</param>
        /// <param name="frame">How much later than its clock something can come off.</param>
        /// <param name="waited">Since the blow or the death was heard of.</param>
        /// <param name="partIsMissing">Something that the host's attack had begun is still to come up here.</param>
        internal static bool ComesFirst(float ran, float ranOnHost, float frame, float waited, bool partIsMissing = false) =>
            waited < (partIsMissing ? LongestShortSec : LongestSec) && ran < ranOnHost + frame;

        internal const float SlowestPace = 0.1f;

        /// <summary>
        /// Whether what is missing of an attack can still come within the wait. A boss's death slows the game down to a hundredth for 0.35 s. The waits go by real time and the clocks of the
        /// attack by the game's, so an enemy that died with him stood there for the whole wait and then died (a big ghoul, playthrough-hard 2026-12-30_14-26-02, 866.4 s). A pause is the same.
        /// </summary>
        /// <param name="hasBegun">What is missing has begun here, and only its next frame is waited for.</param>
        internal static bool CanStillCome(float pace, bool hasBegun) => hasBegun || pace >= SlowestPace;

        /// <summary>How often a copy's volley is run to make what it lacks at once. A step can take two runs: a wave ends in one and begins in the next.</summary>
        internal static int TriesFor(int steps, int stepsOnHost) => stepsOnHost > steps ? 2 * (stepsOnHost - steps) + 2 : 0;

        /// <summary>
        /// The frame is for something that the host's attack had let off. If nothing had come of it, the copy goes on for as long as the host's ran and no longer: after a frame
        /// of 184 ms the allowance was 0.39 s, and a lancer that had died before its blow struck on the guest (rooms-earth-2 2026-12-29_20-23-38, 236.8 s).
        /// </summary>
        internal static float FrameFor(bool nothingCameOff, float frame) => nothingCameOff ? 0f : frame;

        /// <summary>
        /// A mage makes its fireballs one by one, and both screens count them (MageVolley, ArcherVolley). With the time alone the copy
        /// went on for a frame too long and now and then made one that the host's mage never did.
        /// </summary>
        /// <param name="lacksSound">The host's archer had been heard drawing its bow, the copy not yet.</param>
        internal static bool ComesFirst(int steps, int stepsOnHost, float waited, bool lacksSound = false) => waited < LongestShortSec && (steps < stepsOnHost || lacksSound);

        internal const byte WindsUp = 1, ShowsLine = 2;

        /// <summary>
        /// Host: what the death of a relic's familiar says of its charge. One that went as it wound up counts as a step: the copy winds up too, which is to be heard, and goes
        /// before its line is there, unless the host's had been seen. With 0 its time counts, as for any other attack: it had flown.
        /// </summary>
        internal static byte ChargeSteps(bool began, bool woundUp, bool showedLine) => !began || woundUp ? (byte)0 : showedLine ? ShowsLine : WindsUp;

        /// <summary>
        /// What an attack shows goes on in a later frame (a beam that hums), and the host's had not come to that: the copy ends as soon as it has shown the beginning.
        /// </summary>
        /// <param name="shown">The copy has shown it.</param>
        /// <param name="notes">What the host noted at the end. None: that has not been heard of.</param>
        internal static bool HadOnlyItsBeginning(bool shown, byte? notes, byte wentOn) => shown && notes is byte told && told != wentOn;

        /// <summary>
        /// A lancer that is hit in the air has only its throw or its strike left. If the host's had not come to that, the copy, once in the
        /// air, ends at once: the frame more that the time allows was enough for a javelin that nobody else had.
        /// </summary>
        internal static bool LeapIsOver(bool jumped, int stepsOnHost) => jumped && stepsOnHost == 0;

        /// <summary>
        /// How far a lancer's leap has come: it has struck or thrown, and an earth lancer then lets spikes come up one after the other.
        /// </summary>
        /// <param name="spikes">How many it makes, 0 before the first is due.</param>
        /// <param name="left">So many of them are still to come.</param>
        internal static byte LeapSteps(bool struck, int spikes, int left) => (byte)(struck ? 1 + System.Math.Max(spikes - left, 0) : 0);

        internal const byte NothingYet = 1; // steps of an attack that has begun and done nothing

        /// <summary>
        /// A zone enemy strikes once its wind-up is over. Whether the host's attack was over before that: a blow says so by naming no steps
        /// (AttackBeats.NothingYet), any other end by naming the first. One that ended by itself names none.
        /// </summary>
        internal static bool HadNotStruck(bool byABlow, int stepsOnHost) => byABlow ? stepsOnHost == 0 : stepsOnHost == NothingYet;

        /// <summary>What the copy made after this many beats of its attack, the host's never had. With as many beats a note can tell: an earth minion's landing.</summary>
        /// <param name="notes">So many the attack had noted with it, 0: its beats alone tell.</param>
        internal static bool IsTooMuch(int beats, int notes, int stepsOnHost, int notesOnHost) =>
            1 + beats > stepsOnHost || 1 + beats == stepsOnHost && notes > notesOnHost && notesOnHost < byte.MaxValue;

        /// <summary>The end of the host's attack is heard of soon after it. A copy that was that much ahead was not: then the two went different ways, and nothing goes out.</summary>
        internal static bool CanBeNews(float ahead) => ahead <= 0.5f;

        /// <summary>Whether a particle of this age came with a strike of so long ago. Emitters are shared: what is older or younger is another's.</summary>
        internal static bool CameWithIt(float age, float ago) => Math.Abs(age - ago) <= 0.05f; // a particle ages a frame ahead or behind

        /// <summary>
        /// An ordinary enemy's blow with a weapon sounds at a certain point of its picture. A blow that ends it is shown at once and the attack a little
        /// late, so the copy had not come to the sound that the host's had just made (helpers 2026-12-28_04-43-16, 323.0 s).
        /// In doubt there is none: the host's looks once a frame, so its sound can come a frame after that point.
        /// </summary>
        /// <param name="shown">How far the copy's picture is, 1 = once through.</param>
        /// <param name="soundAt">At which part of it the sound comes.</param>
        /// <param name="length">Of the picture, in seconds.</param>
        internal static bool HadSounded(float shown, float soundAt, float length, float ran, float ranOnHost, float frame) =>
            shown < soundAt && ranOnHost > ran && ran + (soundAt - shown) * length + frame <= ranOnHost;

        /// <summary>
        /// Whether a blow that ends this state must be heard of itself, also if another blow follows before the next message. The copy can lack a sound, a puff or
        /// a shot of that state, or have one too many, and looks at the news right after it.
        /// </summary>
        internal static bool CanLeaveSomething(bool isSkill, string? state) => state != null && !EnemyTrack.Interrupts(state) && (isSkill || state.Contains("Attack"));

        /// <summary>The copy has gone on with its attack for as long as the host's lasted. The next state is known and waits for something.</summary>
        internal static bool IsOver(float ran, float ranOnHost) => ran >= ranOnHost;

        /// <summary>
        /// A boss's attack in parts (AttackBeats): until it has as many beats and has lasted as long. A frame longer only if the host's
        /// had noted something that the copy has not yet, as a landing. AttackBeats sees to it that no further beat comes.
        /// While a part is missing it waits longer: after a frame that stood still the last arrows of a wind zone enemy, shot
        /// just before it was killed, did not come on a guest (rooms-air-1 2026-12-27_22-59-53, 127.2 s).
        /// </summary>
        /// <param name="lands">What the copy lacks is its landing, which no clock tells: a part like any other. A coffin that was 0.17 s behind died one
        /// frame before it came down (attack-meets 2026-12-28_12-19-07, 391.0 s).</param>
        /// <param name="falls">The host's died, and all that its attack had let off is here. A copy that has as much falls at once: by the time alone it fell as late as its last
        /// state had begun, and with a boss the slow motion, so the wizards ran on for up to 0.17 s (playthrough-earth 2026-12-30_17-08-13, 1159.4 s: 5 units).</param>
        internal static bool ComesFirst(int steps, int stepsOnHost, bool lacksNote, float ran, float ranOnHost, float frame, float waited, bool lands = false, bool falls = false) =>
            steps < stepsOnHost || lands ? waited < LongestShortSec : (!falls || lacksNote) && waited < LongestSec && ran < ranOnHost + (lacksNote ? frame : 0f);

        /// <summary>
        /// Some dashes leave their puff of air in the frame after they began. In a frame of 41 ms the blow that ended one was due
        /// already, and one guest saw no puff (playthrough-fire 2026-12-27_17-30-53, 959.9 s). The blow waits for that frame, if the
        /// host's dash was long enough to have had one.
        /// </summary>
        internal static bool HasItsFirstFrame(float ran, float ranOnHost, float frame) => ran > frame + 0.001f || ranOnHost < 0.04f;

        /// <summary>
        /// A copy's state has its first Update two frames after it began (EnemyStateSync.RunState). The host's had one if it lasted two of
        /// its frames. How long those are is not known here: at under 50 frames a second a copy may show what the host's just did not.
        /// </summary>
        /// <param name="idle">So many Updates do nothing first: a frost lancer lights its beam only in the second. Hit 30 ms after that, it had none on two guests
        /// (playthrough-lightning 2026-12-28_14-49-34, 437.7 s).</param>
        internal static bool HadItsFirstUpdate(int beganInFrame, int frame, float ranOnHost, int idle = 0) =>
            frame > beganInFrame + 1 + idle || ranOnHost < UpdatedSec * (1 + idle);

        /// <summary>The host's attack ran long enough for a step of the physics, which comes before the Update of a frame.</summary>
        /// <param name="ranOnHost">Told in whole milliseconds, so half of one is given away.</param>
        internal static bool HadAStep(float ranOnHost, float step) => ranOnHost >= step - 0.0005f;

        internal const float UpdatedSec = 0.02f; // StateSpan sees to it that one with an Update is never told shorter

        /// <summary>
        /// A rogue goes into hiding at the end of its state for that. A copy that began it late is taken out of it before: it was not hidden then, and kept the
        /// thin outline until it died (playthrough-air 2026-12-28_09-57-31, 600.9 s). So it hides first, if the host's had come to its end.
        /// </summary>
        /// <param name="next">The state that the host's went on to.</param>
        /// <param name="ranOnHost">How long the host's was in it.</param>
        /// <param name="takesSec">How long that takes.</param>
        internal static bool HidesFirst(string next, float ranOnHost, float takesSec)
        {
            const float ClockSec = 0.05f;
            return !EnemyTrack.Interrupts(next) && next != "Fall" && ranOnHost >= takesSec - ClockSec;
        }

        /// <summary>
        /// What a state makes as it begins or lets off gets its Start from the engine before the next frame. In the game a blow always comes in
        /// a later frame, and the end of a state may use what only Start sets: a ball of water could not go out.
        /// </summary>
        /// <param name="madeInFrame">In which the copy's state began, or let off.</param>
        /// <param name="madeNothing">The host left it as it began, and such a state makes nothing.</param>
        internal static bool MayEnd(int madeInFrame, int frame, bool madeNothing = false) => madeNothing || frame != madeInFrame;

        /// <summary>
        /// Guest: whether a copy's state runs in this frame. The copies get their states after the animators have run, so in the next frame a state would still read the
        /// picture before it: it waits one more. One that reads no picture does not wait: a dash of the last boss lasts from its first step on, each one of five in a
        /// row began a frame later than the one before, and guests saw the last 137 ms late instead of 71 (playthrough-rush 2026-12-29_03-47-30, 440.0 to 440.9 s).
        /// </summary>
        internal static bool MayRun(int appliedInFrame, int frame, bool readsItsPicture) => frame > appliedInFrame + (readsItsPicture ? 1 : 0);
    }

    /// <summary>
    /// The projectiles that an enemy makes in one state, counted on every screen (EnemyShots.cs). The host says how many
    /// its enemy made. A copy that has fewer goes on for a moment before the next state ends the attack: the shot can hurt.
    /// One that would make more than the host's, which has died, takes them back: they would hurt nobody.
    /// </summary>
    internal static class ShotCount
    {
        internal const float LongestSec = 0.3f; // no next state waits longer

        /// <summary>
        /// Whether a shot of the host's is still to come here. A blow waited for half as long, unlike one that cuts off a mage or a boss (LateAttack): a blob
        /// spitter's copy began late in a frame of 111 ms, and its blob, which hurts, was given up 50 ms before it was due (attack-meets 2026-12-28_08-50-26, 138.0 s).
        /// </summary>
        /// <param name="waited">Since the next state could have been shown.</param>
        internal static bool Awaits(int here, int onHost, float waited) => here < onHost && waited < LongestSec;

        /// <summary>Which of the copy's shots of that state the host's enemy never made: all from this one on.</summary>
        internal static int FirstTooMany(int appliedState, int hostState, int onHost) =>
            appliedState == hostState ? onHost : int.MaxValue;

        /// <summary>
        /// The same where only what the state itself made may go out: whether the last of those is one too many. The host's count can
        /// hold the others or not, so they are taken as not in it, and a shot in doubt stays.
        /// </summary>
        /// <param name="others">So many of the copy's shots of that state something else made.</param>
        internal static bool IsTooMany(int here, int others, int onHost) => here - others > onHost;
    }

    /// <summary>
    /// Guest: which part of an attack in several parts begins, each being the same state again. The host says only whether it is a later one. The copy counts a part
    /// at its end, and a slow computer leaves each a moment before that: a super blob's third jump counted as the second. The copy waited for one more, and lay
    /// there in its landing for the rest of the attack (attack-meets 2026-12-28_08-50-26, 85.5 s).
    /// </summary>
    internal struct AttackParts
    {
        private int _begun;

        /// <param name="counted">What the copy has counted by itself.</param>
        /// <returns>How many parts were before this one.</returns>
        internal int Begins(bool later, int counted)
        {
            _begun = later ? _begun + 1 : 0;
            return later ? Math.Max(counted, _begun) : 0;
        }
    }

    // Guest: what arrived about one enemy, and where to show it.
    internal sealed class EnemyTrack
    {
        internal const float SendInterval = 0.05f; // 20 Hz

        /// <summary>
        /// In the frame that is nearest to the time. It was the first after it: with 60 pictures a second mostly the fourth, 67 ms, and a guest that shows
        /// all of it 50 ms late had nothing for the rest. A body in a dash, which is not carried on, stood still there for a moment.
        /// Not quite half a frame: with 30 pictures a second it would go out in every one.
        /// </summary>
        internal static bool IsDue(float sinceSend, float frameSec) => sinceSend >= SendInterval - 0.4f * Math.Min(frameSec, SendInterval);

        /// <summary>
        /// Guest: whether somebody still stood on the host in the moment that a copy shows now. That the run is over is known at once, and enemies are shown two intervals
        /// late, or later (<paramref name="late"/>).
        /// </summary>
        internal static bool StoodThen(float overFor, float late) => overFor < 2f * SendInterval + late;

        /// <summary>At any frame rate. A fixed 0.01 s never came true at 60 pictures a second.</summary>
        internal static bool WasLastFrame(float since, float frameSec) => since <= 1.5f * frameSec;

        /// <summary>
        /// For tests that show something between two messages. After a long frame the last one is a frame old too, but the next goes out in this very frame
        /// (last-shots 2026-12-29_04-27-19, up-killed: frames of 57 and 85 ms, so guests had been told of the state that was to stay unheard).
        /// </summary>
        internal static bool LeavesAFrame(float since, float frameSec) => WasLastFrame(since, frameSec) && !IsDue(since, frameSec);

        // One lost message and a little jitter. A dash is over by then, and going on would shoot past its end.
        internal const float MaxExtrap = 0.1f;
        // Units a second. What is faster is a dash: it can end at any moment, so a late message must not carry it on.
        private const float FastestWalk = 15f;
        // Messages that waited for one long frame, or that came together, were a few milliseconds apart by this clock, and the body made the way
        // of 0.05 s in one picture. So each keeps at least two thirds of its distance to the one before, and the body goes at one and
        // a half times its speed at most until it has caught up. More than one interval it does not fall behind: after a
        // longer hang it is moved on at once, and goes on evenly from there.
        private const float CatchUp = 1.5f, MostBehind = SendInterval;

        internal EnemyStateEntry Entry;
        private const int StatesSaid = 8;
        private readonly EnemyStateEntry[] _said = new EnemyStateEntry[StatesSaid]; // by the number of the state
        internal struct StateNews
        {
            public EnemyStateEntry Entry;
            /// <summary>When this screen shows the body where it was as the state began. Null: not known.</summary>
            public float? Due;
            /// <summary>The earliest time at which it could be shown: due and arrived.</summary>
            public float Ready;
            /// <summary>When it was heard of.</summary>
            public float Came;
            /// <summary>It must show now, because a blow has come after it.</summary>
            public bool Hurried;
            /// <summary>It began by putting the enemy where the entry says.</summary>
            public bool Jumps;
            /// <summary>The last place before it that is known.</summary>
            public float FromX, FromY;
        }
        // The states that arrived, oldest first. The one before them can still be running here when two more have
        // come: a chase of less than a tenth of a second between two attacks would be left out.
        private readonly List<StateNews> _states = new List<StateNews>();
        private const float TooOld = 0.25f; // seconds: a state that has been over for that long is left out
        // One that a blow has hurried waits until the copy has done what is missing before it, for up to LateAttack.LongestShortSec. It was left out 0.05 s before that was over: a
        // lancer threw its javelin at last, and its strike, which had sounded on the host, never came (last-shots 2026-12-30_16-26-00, 309.1 s).
        internal const float HurriedTooOld = LateAttack.LongestShortSec + 0.1f;
        // The last ones heard of, shown or not. What a state left behind on the host is said by the one right after it, and
        // that one may never show here: a blow can follow it at once, or a second blow the first.
        private readonly List<StateNews> _heard = new List<StateNews>();
        private const int Remembered = 8;
        private ushort _tick;
        private float _prevX, _prevY, _prevTime, _curTime;
        // The positions before those two, oldest first, for a body that is shown later (see EnemyStateSync.StateClock).
        private struct Spot { public float X, Y, Time; public bool BeforeJump; }
        private const int Older = 8;
        private readonly List<Spot> _older = new List<Spot>(Older);
        // Where the host's body was in the first message of each of the last states, and when that is due here.
        private struct FirstPlace { public byte State; public float X, Y, Time; }
        private readonly List<FirstPlace> _firsts = new List<FirstPlace>(Older);
        private float _ago;     // how long before its message the last entry was so: a state that had just ended (EndOf)
        private float _stepSec; // the host took this long from the previous position to this one
        private float _shown = float.MinValue; // until when its way was drawn
        private double? _hostSec; // when the host sent the last message
        private bool _hasPrev;

        internal EnemyTrack(ushort tick, EnemyStateEntry entry, float now)
        {
            _tick = tick;
            Entry = entry;
            _said[entry.StateSeq % StatesSaid] = entry;
            _curTime = now;
            BeginsAt(entry);
            Add(entry, now, now);
        }

        /// <summary>From the news that there is an enemy. What the stream has told of it already is newer.</summary>
        /// <returns>True: nothing was known of it.</returns>
        internal static bool Begin(Dictionary<int, EnemyTrack> tracks, ushort tick, EnemyStateEntry entry, float now)
        {
            if (tracks.ContainsKey(entry.Id)) return false;
            tracks[entry.Id] = new EnemyTrack(tick, entry, now);
            return true;
        }

        /// <summary>
        /// From the news of its death, if no message has told of it at all: it came, attacked and was over between two of them. At 120 pictures a second a minion attacks 16 ms after it was
        /// summoned, and one that ended then died on the guests without its attack, as nothing was known that the last state could follow (helpers-3 2026-12-31_11-03-42, 211.9 s).
        /// </summary>
        /// <returns>True: nothing was known of it, and that state is all there is to show.</returns>
        internal static bool BeginWithTheLast(Dictionary<int, EnemyTrack> tracks, EnemyStateEntry last, float now) => Begin(tracks, 0, last, now);

        // counts: when the entry counts as heard of, for the places as well: a state begins where the body was as it began.
        private void Add(EnemyStateEntry entry, float now, float counts, bool jumps = false)
        {
            if (Interrupts(entry.State)) HurryUp(now);
            float? due = DueOf(entry, counts);
            var news = new StateNews { Entry = entry, Due = due, Ready = Math.Max(due ?? now, now), Came = now, Jumps = jumps, FromX = Entry.X, FromY = Entry.Y };
            _states.Add(news);
            if (_heard.Count == Remembered) _heard.RemoveAt(0);
            _heard.Add(news);
            DropOld(now);
        }

        // A blow or a death does not wait. What still waited, and has therefore happened on the host, shows right before it: the
        // smoke of a dash, for instance. Of several only the last, but no standing: an orb of the lightning boss burst, stood for a frame and was hit, and
        // two guests saw it stand and not burst (playthrough-air 2026-12-28_09-57-31, 670.2 s). Before it one that began with a leap: a rogue teleported,
        // lunged a frame later and was hit, and no guest saw its smoke and its portal (playthrough-loop 2026-12-28_09-57-30, 963.3 s).
        internal void HurryUp(float now)
        {
            int over = Shown < 0 ? 0 : IndexOf(Shown) + 1; // the one that runs here does not wait
            if (over > 0) _states.RemoveRange(0, over);
            _states.RemoveAll(s => Interrupts(s.Entry.State));
            if (_states.Count == 0) return;
            int shows = _states.Count - 1;
            while (shows > 0 && OnlyStands(_states[shows].Entry.State)) shows--;
            if (OnlyStands(_states[shows].Entry.State)) shows = _states.Count - 1;
            var last = Hurried(_states[shows], null, now);
            int leapt = shows - 1;
            while (leapt >= 0 && !_states[leapt].Jumps) leapt--;
            StateNews? leap = leapt < 0 ? (StateNews?)null : Hurried(_states[leapt], null, now);
            if (leap != null) last.Due = now; // one without a time would leave out what is before it (DropOld)
            _states.Clear();
            if (leap != null) _states.Add(leap.Value);
            _states.Add(last);
        }

        private static StateNews Hurried(StateNews news, float? due, float now)
        {
            news.Due = due;
            news.Hurried = true;
            news.Ready = Math.Min(news.Ready, now);
            return news;
        }

        /// <summary>The number of the state that the copy is in, -1: none yet.</summary>
        internal int Shown = -1;

        /// <summary>Nothing comes in it, and nothing at its end.</summary>
        internal static bool OnlyStands(string state) => state == "Idle" || state == "Roam";

        private void DropOld(float now)
        {
            while (_states.Count > 1 && (_states[1].Due == null || now - _states[1].Due > (_states[0].Hurried ? HurriedTooOld : TooOld))) _states.RemoveAt(0);
        }

        // Shows at once, whatever was going on.
        internal static bool Interrupts(string state) => state == "Dead" || state.Contains("Hurt") || state.Contains("Frozen");

        /// <summary>
        /// The last that the host said while its enemy was in the state with that number. The copy can begin an attack when the news of the blow that ended
        /// it is here already: the aim in the newest entry is then not this attack's, and a thunder mage's ion spikes stood 28 degrees off on one
        /// guest (playthrough-fire 2026-12-28_07-20-45, 965.1 s). Not known: the newest.
        /// </summary>
        internal EnemyStateEntry SaidIn(int state)
        {
            if (state < 0) return Entry;
            var said = _said[state % StatesSaid];
            return said.StateSeq == state && said.Id == Entry.Id ? said : Entry;
        }

        /// <summary>
        /// Which way the newest message says it looks counts for the state with that number (-1: none yet). If the host's enemy is in another one
        /// already, its look belongs to that: an earth lancer that had gone on to its walk to the right struck to the right here for its last
        /// two frames, upwards on the host (attack-meets 2026-12-28_04-33-27, 50.3 s).
        /// </summary>
        internal bool LooksSoIn(int shown) => shown < 0 || Entry.StateSeq == shown;

        /// <summary>The state to show after the one with that number (-1: none yet). False: there is none.</summary>
        internal bool NextState(int shown, float now, out StateNews next)
        {
            // A new copy of the enemy starts with what the host's does now.
            int over = shown < 0 ? _states.Count - 1 - (FirstAndStruck(now) ? 1 : 0) : IndexOf(shown) + 1;
            if (over > 0) _states.RemoveRange(0, over);
            DropOld(now);
            next = _states.Count > 0 ? _states[0] : new StateNews { Entry = Entry };
            return next.Entry.StateSeq != shown;
        }

        // An enemy that has just woken has no state here yet either. Its first attack and the blow that ended it can come in one message or two close together: the attack comes first then, as for
        // any other copy, or nobody hears it wind up (playthrough-earth 2026-12-30_17-08-13, 53.97 and 513.74 s: five of eight such attacks of called orbs).
        // Only what HurryUp has left before a blow, and only fresh: who joins, or a copy that comes late, starts with the present.
        private bool FirstAndStruck(float now)
        {
            int last = _states.Count - 1;
            return last > 0 && Interrupts(_states[last].Entry.State) && _states[last - 1].Hurried && !OnlyStands(_states[last - 1].Entry.State) && now - _states[last - 1].Came <= TooOld;
        }

#if DEBUG
        /// <summary>For a test that holds a copy back: the names of the states that wait here and came after the one with that number, all if it is not here any more.</summary>
        internal List<string> WaitingAfter(int said, out int last)
        {
            var names = new List<string>();
            last = said;
            for (int i = IndexOf(said) + 1; i < _states.Count; i++)
            {
                names.Add(_states[i].Entry.State);
                last = _states[i].Entry.StateSeq;
            }
            return names;
        }
#endif

        // Asked in every frame for every enemy, so without a lambda: it would make garbage each time.
        private int IndexOf(int state)
        {
            for (int i = 0; i < _states.Count; i++)
                if (_states[i].Entry.StateSeq == state) return i;
            return -1;
        }

        /// <summary>
        /// What the host said as the state with that number ended, whether or not it still shows here: with how many shots
        /// (Entry.Shots), and since when this screen could have ended it too. False: not heard of. That news may be lost.
        /// </summary>
        internal bool EndOfState(int shown, StateNews next, out StateNews end)
        {
            end = next;
            int at = shown < 0 ? -1 : _heard.Count - 1;
            while (at >= 0 && _heard[at].Entry.StateSeq != (byte)(shown + 1)) at--;
            if (at < 0) return false;
            end = _heard[at];
            end.Ready = Math.Min(end.Ready, next.Ready);
            return true;
        }

        /// <summary>
        /// Something other than a blow ended the host's state with that number, so it came to its end. The state after it can have been too
        /// short for a message: then the next one that is known has a later number.
        /// </summary>
        internal bool CameToItsEnd(int shown, StateNews next) =>
            EndOfState(shown, next, out var end) ? !Interrupts(end.Entry.State) : next.Entry.StateSeq != (byte)(shown + 1);

        /// <summary>The same for an enemy that died in the state with the number diedIn.</summary>
        internal bool EndedBefore(int shown, byte diedIn) =>
            shown >= 0 && (sbyte)(byte)(diedIn - shown) > 0 && (!EndOfState(shown, default(StateNews), out var end) || !Interrupts(end.Entry.State));

        /// <summary>
        /// Guest: a minion goes back to standing after each attack, on the host often for a single frame, of which no message tells. Its next attack
        /// begins with the standing picture still up, and the copy kept the last one of the attack before.
        /// </summary>
        internal static bool StoodBetween(string shown, byte number, string next, byte nextNumber) =>
            shown == "Attack" && next != "Idle" && next != "Dead" && !Interrupts(next) && nextNumber != (byte)(number + 1);

        /// <summary>
        /// Guest: a minion comes to an attack only by walking, often for a frame or two, of which no message tells. The flame minion flares up as it sets off,
        /// and that was missing (playthrough-loop 2026-12-28 on 588, 1329.6 s).
        /// </summary>
        internal static bool WalkedBetween(string shown, byte number, string next, byte nextNumber) =>
            next == "Attack" && shown != "MoveToEnemy" && nextNumber != (byte)(number + 1);

        /// <summary>
        /// The same of a copy that has shown nothing yet: it begins with what the host's does now, and a minion is at its first attack 35 ms after it was called (0 it stands, 1 it walks, 2 it attacks; one
        /// more if it followed its wizard first). The flare has a pause of 0.75 s and an attack takes 0.43, so a copy that missed the first one flared up before every other attack than the host's, as long as
        /// it lived (memory-rounds 2026-12-31_23-24-07, 16.6 s: 5 of 12 copies). Only the first attack: of a later one, which who joins sees first, nobody knows whether the host's flared up before it.
        /// </summary>
        internal static bool WalkedToItsFirst(string next, byte number) => next == "Attack" && (number == 2 || number == 3);

        /// <summary>
        /// The host's enemy went over from the state with that number to another one that is no blow, and that one says that the attack before it
        /// had let off what it had (Choice). Also when a blow or the death followed at once, which then speaks only of the later state.
        /// </summary>
        internal bool HadLetOff(int shown)
        {
            for (int i = shown < 0 ? -1 : _heard.Count - 1; i >= 0; i--)
                if (_heard[i].Entry.StateSeq == (byte)(shown + 1)) return _heard[i].Entry.Choice && !Interrupts(_heard[i].Entry.State);
            return false;
        }

        /// <summary>The state with that number has arrived and is still to be shown.</summary>
        internal bool Awaits(byte state) => IndexOf(state) >= 0;

        /// <summary>The state right after that one, if it has arrived.</summary>
        internal bool Following(byte state, out EnemyStateEntry next)
        {
            int at = IndexOf((byte)(state + 1));
            next = at < 0 ? default(EnemyStateEntry) : _states[at].Entry;
            return at >= 0;
        }

        /// <summary>The host's enemy was through with that state and went on by itself: no blow and no death ended it, as far as has arrived.</summary>
        internal bool WentOn(int shown) => shown >= 0 && Following((byte)shown, out var next) && !Interrupts(next.State);

        /// <summary>
        /// The host's enemy left the state with that number in the very moment it began, so it never ran there. The state after it always
        /// comes in the same message (EndedStates).
        /// </summary>
        internal bool LeftAtOnce(byte state)
        {
            for (int i = _heard.Count - 1; i >= 0; i--)
                if (_heard[i].Entry.StateSeq == (byte)(state + 1)) return _heard[i].Entry.LastedMs == 0;
            return false;
        }

        private static float? DueOf(EnemyStateEntry entry, float now)
        {
            if (entry.AgeMs == EnemyWire.OldState) return null;
            return now + SendInterval - entry.AgeMs / 1000f;
        }

        /// <summary>When the state ended that the entry at this place tells of, if the next one is about the same enemy:
        /// it began then (AddMissed). Else now.</summary>
        internal static float EndOf(List<EnemyStateEntry> entries, int at, float now)
        {
            float end = now;
            for (int i = at + 1; i < entries.Count && entries[i].Id == entries[at].Id; i++) end -= entries[i].AgeMs / 1000f;
            return end;
        }

        /// <summary>The entry repeats a state (EndedStates) that this guest has already heard of. The present one follows it, or
        /// comes in the next message. A minion that went home at once in that very state, after a message had told of it, says so only here if its next attack is what the next message
        /// tells of: the two whirls of a wind minion were on the host alone (spells-air 2026-12-31_11-09-31, 114.9 s).</summary>
        internal bool Knows(List<EnemyStateEntry> entries, int at)
        {
            const int MostRepeated = 16;
            int newer = (sbyte)(byte)(entries[at].StateSeq - Entry.StateSeq);
            if (newer == 0) return at + 1 < entries.Count && entries[at + 1].Id == entries[at].Id && !entries[at].TellsOfAWayHome(Entry);
            return newer < 0 && newer > -MostRepeated;
        }

        /// <summary>What the news of the enemy's death says of its last short state is not known here yet.</summary>
        internal bool IsNews(EnemyStateEntry before) => (sbyte)(byte)(before.StateSeq - Entry.StateSeq) > 0 || before.StateSeq == Entry.StateSeq && before.TellsOfAWayHome(Entry);

        /// <summary>The same as Receive, from the news of its death.</summary>
        internal void ReceiveLast(EnemyStateEntry before, float now, bool jumps) => Receive(_tick, before, now, jumps);

        /// <param name="jumps">The new state began by putting the enemy where it is now. It did not walk there.</param>
        /// <param name="now">When the enemy was so: before the message came, if the entry tells of a state that had ended (EndOf).</param>
        /// <param name="arrived">When the message came; null = now.</param>
        /// <param name="late">So much later than usual it came (StreamClock). The body goes as if it had come in time, a blow counts from now.</param>
        /// <param name="hostSec">When the host sent it; null: only its number is known.</param>
        internal void Receive(ushort tick, EnemyStateEntry entry, float now, bool jumps = false, float? arrived = null, float late = 0f, double? hostSec = null)
        {
            short ticks = (short)(tick - _tick);
            if (ticks < 0) return; // overtaken
            _tick = tick;
            // An enemy at rest is sent rarely. When it sets off, it did so just now and not at the last message.
            bool rested = !_hasPrev || (_prevX == Entry.X && _prevY == Entry.Y);
            if (_hasPrev) Remember(_prevX, _prevY, _prevTime);
            float ago = Math.Max(0f, (arrived ?? now) - now);
            float sent = hostSec != null && _hostSec != null ? Math.Max(0f, (float)(hostSec.Value - _hostSec.Value)) : ticks * SendInterval;
            _hostSec = hostSec;
            float onHost = Math.Max(0f, sent - ago + _ago); // from the entry before to this one
            if (rested) onHost = Math.Min(onHost, SendInterval);
            _ago = ago;
            // A missed state can have ended before the last message came.
            float even = now - late;
            // The body is past the last place that was known. A dash is not carried on, so it stands, and one that has just begun is ahead of the walk
            // that was. It goes on from where the last picture had it, and does not leap.
            float from = _curTime, fromX = Entry.X, fromY = Entry.Y;
            if (!rested && _shown > _curTime && (IsFast || Fast(entry.X - Entry.X, entry.Y - Entry.Y, sent)))
            {
                from = _shown;
                At(_shown, out fromX, out fromY);
            }
            float counts = Math.Max(even, from + onHost / CatchUp), tooFar = counts - Math.Max(even, now) - MostBehind;
            if (tooFar > 0f)
            {
                MoveOn(tooFar, ref from);
                counts -= tooFar;
            }
            if (entry.StateSeq != Entry.StateSeq) Add(entry, now, Interrupts(entry.State) ? now : counts, jumps); // a blow is not held back
            now = counts;
            _stepSec = rested || sent <= 0f ? SendInterval : sent;
            if (from > _curTime) Remember(Entry.X, Entry.Y, _curTime);
            _prevTime = rested ? Math.Max(_curTime, now - SendInterval) : from;
            _prevX = fromX;
            _prevY = fromY;
            if (jumps)
            {
                float jumpedAt = Math.Max(_curTime, now - entry.AgeMs / 1000f);
                Remember(Entry.X, Entry.Y, _curTime);
                Remember(Entry.X, Entry.Y, jumpedAt);
                for (int i = 0; i < _older.Count; i++)
                {
                    var spot = _older[i];
                    spot.BeforeJump = true;
                    _older[i] = spot;
                }
                _prevTime = jumpedAt;
                _prevX = entry.X;
                _prevY = entry.Y;
            }
            _hasPrev = true;
            _curTime = now;
            if (entry.StateSeq != Entry.StateSeq) BeginsAt(entry);
            Entry = entry;
            _said[entry.StateSeq % StatesSaid] = entry;
        }

        /// <summary>
        /// The state that began with a leap begins here now, and the body goes with it. If it begins before its time, as the first of a new copy
        /// does, the body would still stand in the old place for up to 50 ms: a mage's portal opened and sounded where it had left, not where it came out
        /// (playthrough-loop 2026-12-28_13-56-09, 463.9 s: 11 units; about 1 of 10 of all such leaps).
        /// </summary>
        internal void Leaps()
        {
            int from = _older.FindLastIndex(s => s.BeforeJump);
            _older.RemoveRange(0, from + 1);
        }

        /// <summary>
        /// The word that the host put it somewhere came after the message that showed it there: the newest step that is it, of the last ones, becomes a leap. False: none is.
        /// </summary>
        /// <param name="isIt">From where, to where.</param>
        internal bool LeaptJustNow(Func<float, float, float, float, bool> isIt, float withinSec)
        {
            if (!_hasPrev) return false;
            float since = _curTime - withinSec;
            if (isIt(_prevX, _prevY, Entry.X, Entry.Y))
            {
                float leaptAt = Math.Min(_curTime, Math.Max(_prevTime, _curTime - Entry.AgeMs / 1000f));
                Remember(_prevX, _prevY, _prevTime);
                StandsUntil(_older.Count - 1, leaptAt);
                _prevTime = leaptAt;
                _prevX = Entry.X;
                _prevY = Entry.Y;
                return true;
            }
            var next = new Spot { X = _prevX, Y = _prevY, Time = _prevTime };
            for (int i = _older.Count - 1; i >= 0 && next.Time >= since; i--)
            {
                if (isIt(_older[i].X, _older[i].Y, next.X, next.Y))
                {
                    StandsUntil(i, next.Time);
                    return true;
                }
                next = _older[i];
            }
            return false;
        }

        // It stood in that place until then, and was in the next one at once.
        private void StandsUntil(int index, float time)
        {
            for (int i = 0; i <= index; i++)
            {
                var spot = _older[i];
                spot.BeforeJump = true;
                _older[i] = spot;
            }
            _older.Insert(index + 1, new Spot { X = _older[index].X, Y = _older[index].Y, Time = time, BeforeJump = true });
            if (_older.Count > Older) _older.RemoveAt(0);
        }

        // All that was heard of counts as that much older. What still waits begins sooner, with the body.
        private void MoveOn(float sec, ref float from)
        {
            _curTime -= sec;
            _prevTime -= sec;
            from -= sec;
            for (int i = 0; i < _older.Count; i++)
            {
                var spot = _older[i];
                spot.Time -= sec;
                _older[i] = spot;
            }
            for (int i = 0; i < _firsts.Count; i++)
            {
                var first = _firsts[i];
                first.Time -= sec;
                _firsts[i] = first;
            }
            for (int i = 0; i < _states.Count; i++)
            {
                var state = _states[i];
                if (state.Due == null) continue;
                state.Due -= sec;
                state.Ready = Math.Max(state.Due.Value, state.Came);
                _states[i] = state;
            }
        }

        private void BeginsAt(EnemyStateEntry entry)
        {
            if (_firsts.Count == Older) _firsts.RemoveAt(0);
            _firsts.Add(new FirstPlace { State = entry.StateSeq, X = entry.X, Y = entry.Y, Time = _curTime });
        }

        // Seconds that a state can have begun before the body was due where it did: one interval, and what the body is shown late.
        private const float MostAhead = 0.35f;

        /// <summary>
        /// The copy stands where a blow ended the way of the host's body, at once and mostly before the body is due there. The way of the stream is drawn straight from one message to the
        /// next, so it is short of that place until the first message that knows of the blow. Until then the copy goes from the one place to the other, and does not go back. That
        /// was one interval, however long the host took: his frame of 66 ms met the blow, and the last boss went back into his dash by 0.67 units
        /// (attack-meets-4 2026-12-30_09-47-40, 26.7 s).
        /// </summary>
        /// <param name="stop">Where the host's body was stopped, and in which state.</param>
        /// <param name="stoppedAt">When, by the host's clock (StreamClock.At).</param>
        /// <param name="now">As for PositionAt, which gave x and y.</param>
        internal void FromTheStop(LetOff stop, double stoppedAt, float now, ref float x, ref float y)
        {
            if (!(ShownAgo(stoppedAt, now) is float ago) || ago <= -MostAhead) return;
            int at = _firsts.FindIndex(f => (byte)(f.State - stop.State) < 128);
            float shown = now - SendInterval;
            if (at < 0 || shown >= _firsts[at].Time) return;
            var first = _firsts[at];
            float left = first.Time - shown, u = ago <= 0f ? 0f : ago / (ago + left);
            x = stop.X + (first.X - stop.X) * u;
            y = stop.Y + (first.Y - stop.Y) * u;
        }

        /// <summary>The body is not yet shown where the first message of this state had it: a blow shows at once, and the body comes after.</summary>
        /// <param name="now">As for PositionAt.</param>
        internal bool IsBefore(byte state, float now)
        {
            for (int i = _firsts.Count - 1; i >= 0; i--)
                if (_firsts[i].State == state) return now - SendInterval < _firsts[i].Time;
            return (sbyte)(byte)(state - Entry.StateSeq) > 0; // no message knows of it yet
        }

        /// <summary>For how long before that time of the host's the way is drawn straight to a place after it: since the message before.</summary>
        internal float DrawnBefore(double hostSec)
        {
            if (_hostSec == null) return SendInterval;
            float time = _curTime + (float)(hostSec - _hostSec.Value), since = float.MinValue;
            foreach (var spot in _older) if (spot.Time <= time) since = Math.Max(since, spot.Time);
            if (_hasPrev && _prevTime <= time) since = Math.Max(since, _prevTime);
            if (_curTime <= time) since = Math.Max(since, _curTime);
            return since == float.MinValue ? SendInterval : Math.Min(time - since, MostAhead);
        }

        private void Remember(float x, float y, float time)
        {
            if (_older.Count == Older) _older.RemoveAt(0);
            _older.Add(new Spot { X = x, Y = y, Time = time });
        }

        // Shown one send interval behind.
        /// <summary>How long ago this screen showed the body as it was at that time of the host's (StreamClock.At); below 0: it will. Null: not known.</summary>
        internal float? ShownAgo(double hostSec, float now) => _hostSec == null ? (float?)null : now - SendInterval - (_curTime + (float)(hostSec - _hostSec.Value));

        /// <summary>Where this screen shows the body at that time, for what happens there then. Draws nothing.</summary>
        internal void PlaceAt(float time, out float x, out float y) => At(time - SendInterval, out x, out y);

        internal void PositionAt(float now, out float x, out float y)
        {
            _shown = now - SendInterval;
            if (StaysBefore(_shown, out x, out y)) return;
            At(_shown, out x, out y);
        }

        // The state that begins with a leap can wait for a frame after the body was due there, as the one before it had just begun: the last boss was in the new place for one
        // picture, back in the old one for the next, and then vanished from there in flames (playthrough-rush 2026-12-29_02-22-53, 449.9 s: 15.6 units).
        private bool StaysBefore(float time, out float x, out float y)
        {
            x = y = 0f;
            int last = _older.FindLastIndex(s => s.BeforeJump);
            if (last < 0 || time < _older[last].Time || time - _older[last].Time > TooOld || !_states.Exists(IsLeapToCome)) return false;
            x = _older[last].X;
            y = _older[last].Y;
            return true;
        }

        private bool IsLeapToCome(StateNews news) => news.Jumps && Shown >= 0 && (byte)(news.Entry.StateSeq - Shown) is > 0 and < 128;

        private void At(float time, out float x, out float y)
        {
            x = Entry.X;
            y = Entry.Y;
            if (!_hasPrev) return;
            if (time < _prevTime && _older.Count > 0)
            {
                Before(time, out x, out y);
                return;
            }
            float dt = _curTime - _prevTime;
            if (dt <= 0f) dt = SendInterval;
            float u = (time - _prevTime) / dt;
            // Above 1 the next message is late: continue at the host's last known speed, capped. How close
            // together the last two messages arrived says nothing about that speed.
            float ahead = u <= 1f ? Math.Max(u, 0f) - 1f : Math.Min(time - _curTime, MaxExtrap) / _stepSec;
            if (ahead > 0f && IsFast) return;
            x += (Entry.X - _prevX) * ahead;
            y += (Entry.Y - _prevY) * ahead;
        }

        private bool IsFast => Fast(Entry.X - _prevX, Entry.Y - _prevY, _stepSec);

        private static bool Fast(float stepX, float stepY, float sec) => stepX * stepX + stepY * stepY > FastestWalk * sec * FastestWalk * sec;

        private void Before(float time, out float x, out float y)
        {
            var next = new Spot { X = _prevX, Y = _prevY, Time = _prevTime };
            for (int i = _older.Count - 1; i >= 0; i--)
            {
                var spot = _older[i];
                if (time >= spot.Time)
                {
                    float u = next.Time > spot.Time ? (time - spot.Time) / (next.Time - spot.Time) : 1f;
                    x = spot.X + (next.X - spot.X) * u;
                    y = spot.Y + (next.Y - spot.Y) * u;
                    return;
                }
                next = spot;
            }
            x = next.X;
            y = next.Y;
        }
    }
}
