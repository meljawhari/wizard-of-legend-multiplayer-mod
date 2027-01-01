namespace WolMultiplayer.Network
{
    // How far a boss's attack is, counted the same way on every screen (AttackBeats.cs). All that comes in parts goes by the clocks of
    // the attack: a wind-up that is over, a pause between two rocks, an interval that is ready for the next ball. Each is a beat,
    // counted as the attack takes note of it. Its own notes (rock thrown, dash over) are counted as they change: what follows a landing or a dash has no clock.
    // Uses no Unity type.
    internal sealed class BeatCount
    {
        private struct Clock
        {
            public int Id;
            public int Left;  // intervals not used yet
            public bool Done; // it has run out, and the attack knows
        }

        private readonly Clock[] _clocks;
        private readonly bool[] _notes;
        private readonly bool[] _inUpdate, _inStep; // where the attack looks at the clock
        private bool _notesKnown;

        internal int Beats { get; private set; }
        internal int Changes { get; private set; }

        /// <summary>Guest: how many beats the host's attack had when it ended.</summary>
        internal int Limit = int.MaxValue;

        internal BeatCount(int clocks, int notes)
        {
            _clocks = new Clock[clocks];
            _notes = new bool[notes];
            _inUpdate = new bool[clocks];
            _inStep = new bool[clocks];
            for (int i = 0; i < clocks; i++) _inUpdate[i] = true;
        }

        /// <summary>
        /// The attack looks at this clock in the step of the physics (FixedUpdate), and only there unless it says both. A wind minion's wind-up was over in such a step, its spin was seen and heard, and 2 ms
        /// later, before the next Update, a new cast ended it: no beat had been counted, so the host said that there was none, and no guest saw the spin (helpers-1 2026-12-30_00-14-20, 100.6 s).
        /// </summary>
        internal void LooksInStep(int clock, bool both)
        {
            _inStep[clock] = true;
            _inUpdate[clock] = both;
        }

        /// <summary>Before the attack begins: a clock that still has its old number has not been started in this one.</summary>
        internal void Old(int clock, int id) => _clocks[clock] = new Clock { Id = id, Done = true };

        internal void Begin()
        {
            Beats = Changes = 0;
            Limit = int.MaxValue;
            _doomedAt = _struckAt = null;
            _deathIsHere = false;
            _notesKnown = false;
        }

        /// <param name="left">Intervals that the attack has not used yet, 0 for an ordinary clock.</param>
        /// <param name="noted">The attack looks at its clocks now. Before that a clock that has run out has done nothing.</param>
        /// <param name="inStep">In the step of the physics: then only at those that it looks at there.</param>
        internal void See(int clock, int id, bool runs, int left, bool noted, bool inStep = false)
        {
            noted &= inStep ? _inStep[clock] : _inUpdate[clock];
            var it = _clocks[clock];
            if (id != it.Id) it = new Clock { Id = id, Left = left };
            if (it.Done) return;
            if (!runs) left = 0;
            if (left < it.Left) Beats += it.Left - left;
            it.Left = left;
            if (!runs && noted)
            {
                Beats++;
                it.Done = true;
            }
            _clocks[clock] = it;
        }

        /// <summary>Whether the attack would come to another beat if it went on now. After See.</summary>
        internal bool IsDue(int clock, bool runs, int ready) => !_clocks[clock].Done && (!runs || ready > 0);

        /// <summary>Guest, as the game's time all but stands: which clock would run out next, so that its beat can be made now. -1: none is awaited.</summary>
        /// <param name="left">Seconds until a clock runs out or has its next interval, 0 if it has by now. Null: it stands, and never does.</param>
        /// <param name="notDue">One that has run out by now brought nothing: the attack does not look at it yet.</param>
        internal int Next(System.Func<int, float?> left, bool notDue)
        {
            int next = -1;
            float soonest = float.MaxValue;
            for (int i = 0; i < _clocks.Length; i++)
            {
                if (_clocks[i].Done || !(left(i) is float its) || its >= soonest || notDue && its <= 0f) continue;
                soonest = its;
                next = i;
            }
            return next;
        }

        /// <summary>The attack looks at this clock in the step of the physics and nowhere else.</summary>
        internal bool OnlyInStep(int clock) => _inStep[clock] && !_inUpdate[clock];

        internal void Note(int note, bool value)
        {
            if (_notesKnown && _notes[note] != value) Changes++;
            _notes[note] = value;
        }

        internal void NotesSeen() => _notesKnown = true;

        // The host's number of a blow is here two frames and more before the death that it brought. In between a copy began what the host's never came to: a
        // frost spirit's ice came up for 20 ms (rooms-ice-1 2026-12-29_20-30-17, 209.6 s). So nothing new begins until the death says how far the host's was.
        // The host's next frame lies before that news, and of 190 and 139 ms were two in which mages made a fireball more (rooms-earth-1 2026-12-29_21-53-39). With 0.1 s
        // the waves of an earth spirit came 6 and 2 ms before the death (attack-meets-1 2026-12-29_22-40-31, 77.0 and 99.1 s). One that lives has other health soon.
        internal const float DoomedSec = 0.3f;
        private float? _doomedAt;
        private int _healthThen;
        private bool _deathIsHere;

        /// <summary>Guest: the host has said a blow that is no less than the health which is left here.</summary>
        internal void Doomed(int damage, int health, float now)
        {
            if (_deathIsHere || damage < health) return;
            _doomedAt = now;
            _healthThen = health;
        }

        /// <summary>Guest: the copy begins an attack, and the number of the deadly blow was here before it (attack-meets-3 2026-12-30_07-00-37, 64.9 s: the host's orb lived for
        /// 32 ms of its attack, and the copy began it 29 ms after that). It counts from when it came. After Begin.</summary>
        internal void KnowsOf(BeatCount? before)
        {
            if (before == null || before._doomedAt == null) return;
            _doomedAt = before._doomedAt;
            _healthThen = before._healthThen;
        }

        /// <summary>The host has not said yet how far its attack came.</summary>
        internal bool IsOpen => !_deathIsHere && Limit == int.MaxValue;

        /// <summary>The death is here, and says itself how far the attack was (Limit).</summary>
        internal void DeathIsHere()
        {
            _doomedAt = null;
            _deathIsHere = true;
        }

        /// <summary>Not once the host has told of other health since: then it lives. That it has none left can be here before the number, or without one, and says the same
        /// (attack-meets-1 2026-12-29_21-29-01, 106.26 s: 16 ms before).</summary>
        internal bool WaitsForDeath(int health, float now)
        {
            if (health <= 0 && _doomedAt == null) Doomed(0, health, now);
            return _doomedAt is float at && (health <= 0 || health == _healthThen) && now - at < DoomedSec;
        }

        // A blow that it lives through is told at once too, and the state in which it ends the attack goes with the next message of the stream, up to 50 ms later. A copy is mostly further
        // behind than that, but not after a long frame of the host, which it makes up for, nor if that message is lost. A wind
        // rogue's copy came to the end of its wind-up: it threw a shuriken that the host's never threw, and its burst, its dust and its sounds had been shown when it was taken back
        // (moments-random-fight 2026-12-30_20-34-44, 67.9 s: the number at 67.912, the shuriken at 67.928, the state at 67.931).
        internal const float StruckSec = 0.12f; // the next message, or the one after it if that is lost
        internal const float FreeSec = 0.2f;   // from one wait to the next: one that no blow stops is hit again and again, and its attack has to go on
        private float? _struckAt;
        private int _healthAtBlow;

        /// <summary>Guest: the host has said a blow that leaves it some health.</summary>
        internal void Struck(int damage, int health, float now)
        {
            if (damage <= 0 || damage >= health || _struckAt is float last && now - last < FreeSec) return;
            _struckAt = now;
            _healthAtBlow = health;
        }

        /// <summary>Guest: what the blow stopped is known, whatever the health says. What the host's attack had let off has to come now.</summary>
        internal void WordIsHere() => _struckAt = null;

        /// <summary>Guest: whether that blow stopped the attack is not known here yet. The message that says so has its health too.</summary>
        internal bool WaitsForWord(int health, float now) => IsOpen && _struckAt is float at && health == _healthAtBlow && now - at < StruckSec;

        /// <summary>Not once it is as far as the host's was. If two clocks are due and one beat is missing it goes on: a part too few can hurt
        /// somebody who does not see it.</summary>
        internal bool MayGoOn(bool due) => !due || Beats < Limit;
    }
}
