namespace WolMultiplayer.Network
{
    /// <summary>
    /// On a guest: where something that turns again and again by itself (a Wind Falcon) turns next. The host names the place of each turn. One that gets to its turn before
    /// the word waits there, and one that the word overtakes turns at the host's place at once. If no word comes it goes on alone. Uses no Unity type.
    /// </summary>
    internal sealed class HeldTurn
    {
        internal enum Step { FlyOn, Wait, There, Alone }

        // On top of the round trip. With 0.15 s a caster whose game had stuttered for 0.14 s as he cast was 0.16 s ahead, and three of his five falcons gave up
        // 0.1 s before the word came: they turned up to 2 units beside (helpers-1 2026-12-29_19-34-44, 186.8 s). It is only waited for so long if the word is late.
        private const float WaitSec = 0.3f;

        internal static float Patience(int rttMs) => WaitSec + System.Math.Max(0, rttMs) / 1000f;

        private Rebound _word;
        private bool _has;
        private float _since = float.NaN;

        /// <summary>The host's has made this turn. Only the latest counts.</summary>
        internal void Told(Rebound word)
        {
            if (_has && word.Nth <= _word.Nth) return;
            _word = word;
            _has = true;
        }

        /// <summary>It is not on its way to a turn any more. A word that came keeps its worth.</summary>
        internal void StopWaiting() => _since = float.NaN;

        /// <summary>So long it has waited at this turn, in seconds.</summary>
        internal float Waited(float now) => float.IsNaN(_since) ? 0f : now - _since;

        /// <summary>Asked in every frame in which it is on its way to a turn.</summary>
        /// <param name="nth">Which turn that is.</param>
        /// <param name="due">It would turn now.</param>
        /// <param name="patience">How long the word may take. Longer while the host's game stands still, which no turn of its own outlasts.</param>
        internal Step Next(int nth, bool due, float now, float patience, out Rebound there)
        {
            there = _word;
            if (_has && _word.Nth >= nth)
            {
                _has = false;
                _since = float.NaN;
                return Step.There;
            }
            if (!due)
            {
                _since = float.NaN;
                return Step.FlyOn;
            }
            if (float.IsNaN(_since)) _since = now;
            if (now - _since < patience) return Step.Wait;
            _since = float.NaN;
            return Step.Alone;
        }
    }
}
