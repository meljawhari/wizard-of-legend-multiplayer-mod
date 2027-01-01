using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Babylon Scales take two seconds off the cooldowns that run on a wizard as they help it. The host says which it counted, each by the cast that began it, and a guest does the same to
    /// the same ones. It told them apart by the round trip: one that the own wizard began within some pictures after the help on the host was shortened here and not there, so it
    /// was ready too early and its next cast could be refused (found by reading, O863). Uses no Unity type.
    /// </summary>
    internal sealed class TimeOffs
    {
        [System.Flags]
        internal enum Step { Nothing = 0, Take = 1, GiveBack = 2, Wait = 4 }

        internal const float WaitSec = 1f; // a copy that runs behind begins that cooldown by then
        internal const int None = -1;

        /// <summary>One arcana of a guest's wizard at the host's word. Each cooldown is named by the cast that began it (AttackDice.CastNumber), None = there is none.</summary>
        /// <param name="onHost">The one that the host's scales shortened.</param>
        /// <param name="here">The one that this screen's own touch shortened before the word came.</param>
        /// <param name="now">The one that runs here now.</param>
        /// <param name="oneClock">With charges there is one clock for all casts.</param>
        internal static Step Next(int onHost, int here, int now, bool oneClock)
        {
            if (onHost != None && here != None && IsSame(onHost, here, oneClock)) return Step.Nothing;
            var step = here != None && now != None && IsSame(here, now, oneClock) ? Step.GiveBack : Step.Nothing;
            if (onHost == None) return step;
            // The host's is not this one: a copy that runs behind has yet to begin it, or it is over here.
            return step == Step.Nothing && now != None && IsSame(onHost, now, oneClock) ? Step.Take : step | Step.Wait;
        }

        /// <summary>0: a screen does not know which cast began it (it joined after that), and then what runs is taken for the same.</summary>
        internal static bool IsSame(int one, int other, bool oneClock) => oneClock || one == 0 || other == 0 || one == other;

        internal struct Owed
        {
            public int Slot, Skill;
            public ushort Cast;
            public float Sec, Until;
        }

        private readonly List<Owed> _owed = new List<Owed>();

        internal int Count => _owed.Count;

        internal void Wait(Owed one) => _owed.Add(one);

        /// <summary>Those whose cooldown has begun here since, and never later than WaitSec. begun: it runs, and is of that cast.</summary>
        internal void Tick(float now, System.Func<Owed, bool> begun, System.Action<Owed> take)
        {
            for (int i = 0; i < _owed.Count;)
            {
                var one = _owed[i];
                bool due = now < one.Until && begun(one);
                if (due) take(one);
                if (due || now >= one.Until) _owed.RemoveAt(i);
                else i++;
            }
        }

        internal void Clear() => _owed.Clear();
    }
}
