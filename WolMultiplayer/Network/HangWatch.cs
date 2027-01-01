using UnityEngine;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: finds out soon that a corner holds the own wizard on one of the two screens only. Both ran with the same
    /// input, and a few hundredths of a unit decide who gets past. The one that hangs stands still while the other goes on,
    /// and the difference grows with each step, so there is nothing to wait for as with a dash that starts late.
    /// Or none of the two stands: each slides along another side of the corner (versus-match 2026-12-31_04-29-45, 165.5 and 166.5 s: at a statue
    /// of the arena, 0.14 units apart; one ran up its side, the other along below it, and it was put right at 2.1 and 2.9 units).
    /// </summary>
    internal sealed class HangWatch
    {
        private const float StandsStill = 0.1f;
        private const float WentOn = 0.8f; // a tenth of a second of running
        // A Frost Surf goes that far in two inputs, and one screen can be three behind for no other reason than a slow picture. A Whirlwind is found no later for it.
        // More than SteadyWalk.StepSec, so that the one step of a blow is over by then.
        internal const int StandsInputs = 4;

        private struct Pair
        {
            private bool _begun;
            private Vector2 _stands, _from, _last;
            private float _longest;
            private ushort _since, _input;
            private int _longestWait;

            // Without the longest step: after a pause of the line many inputs count at once, and the host's wizard has
            // not begun to run then.
            internal bool Hangs(Vector2 stands, Vector2 goes, ushort input)
            {
                if (!_begun || Length(stands - _stands) > StandsStill)
                {
                    _stands = stands;
                    _from = _last = goes;
                    _longest = 0f;
                    _since = _input = input;
                    _longestWait = 0;
                }
                _longest = System.Math.Max(_longest, Length(goes - _last));
                _longestWait = System.Math.Max(_longestWait, (ushort)(input - _input));
                _begun = true;
                _last = goes;
                _input = input;
                return Length(goes - _from) - _longest >= WentOn && (ushort)(input - _since) - _longestWait >= StandsInputs - 1;
            }

            internal string Found => $"after {(ushort)(_input - _since)} inputs (the longest wait {_longestWait}) and {Length(_last - _from):F2} units, one step {_longest:F2}";
        }

        // Longer ago than a fifth of a second: no corner parts two that run for so long.
        private const int WindowInputs = 12;
        private const float OneWay = 0.85f; // the cosine of 30 degrees: less than so far aside is one that is only slower or late

        private struct Ways
        {
            private Vector2[] _hosts, _owns;
            private ushort[] _inputs;
            private int _count;
            private float _grew;
            private int _inputsLong;

            // Both ran by the same stick for the last inputs, went two ways, and are that much farther apart than before.
            // Without the longest step, as in Pair.
            internal bool Part(Vector2 host, Vector2 own, ushort input)
            {
                _hosts ??= new Vector2[WindowInputs + 1];
                _owns ??= new Vector2[WindowInputs + 1];
                _inputs ??= new ushort[WindowInputs + 1];
                if (_count > 0 && _inputs[(_count - 1) % _inputs.Length] == input) return false;
                int at = _count % _inputs.Length;
                _hosts[at] = host;
                _owns[at] = own;
                _inputs[at] = input;
                _count++;
                float longest = 0f;
                int longestWait = 0;
                for (int back = 1; back < _count && back < _inputs.Length; back++)
                {
                    int i = (_count - 1 - back) % _inputs.Length, next = (i + 1) % _inputs.Length;
                    int since = (ushort)(input - _inputs[i]);
                    if (since > WindowInputs) return false;
                    longest = System.Math.Max(longest, Length(_hosts[next] - _owns[next] - (_hosts[i] - _owns[i])));
                    longestWait = System.Math.Max(longestWait, (ushort)(_inputs[next] - _inputs[i]));
                    Vector2 hosts = host - _hosts[i], owns = own - _owns[i];
                    float grew = Length(hosts - owns), a = Length(hosts), b = Length(owns);
                    if (grew - longest < WentOn || since - longestWait < StandsInputs - 1 || a <= StandsStill || b <= StandsStill) continue;
                    if (hosts.x * owns.x + hosts.y * owns.y > OneWay * a * b) continue;
                    _grew = grew;
                    _inputsLong = since;
                    return true;
                }
                return false;
            }

            internal string Found => $"after {_inputsLong} inputs, {_grew:F2} units farther apart";
        }

        private Pair _host, _own;
        private Ways _ways;
        private bool _hostHangs, _parted;

        /// <summary>For the log, right after Hear said so: how long it took.</summary>
        internal string Found => _parted ? "both slid, two ways, found " + _ways.Found : _hostHangs ? "the host's hung, found " + _host.Found : "the own one hung, found " + _own.Found;

        /// <summary>
        /// For each state of the host: its place of the wizard, and the own way up to the same input. True if they are apart
        /// because one of them hangs, or because they slide along two walls. runs: it ran or its cast walked (SteadyWalk), on both screens.
        /// </summary>
        /// <param name="input">The one that both places belong to.</param>
        internal bool Hear(Vector2 host, Vector2 own, bool runs, ushort input)
        {
            if (!runs)
            {
                Clear();
                return false;
            }
            bool hostHangs = _host.Hangs(host, own, input), ownHangs = _own.Hangs(own, host, input);
            bool part = _ways.Part(host, own, input);
            _hostHangs = hostHangs;
            _parted = part && !hostHangs && !ownHangs;
            return hostHangs || ownHangs || part;
        }

        internal void Clear()
        {
            _host = _own = new Pair();
            _ways = new Ways();
            _hostHangs = _parted = false;
        }

        private static float Length(Vector2 v) => (float)System.Math.Sqrt(v.x * v.x + v.y * v.y);
    }
}
