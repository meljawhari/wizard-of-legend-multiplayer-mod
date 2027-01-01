using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: the parts of a blob that has split on the host, until the copy of the whole one dies too (EnemyStateSync.WaitsForItsWhole). Uses no Unity type.
    /// </summary>
    internal sealed class HeldParts
    {
        /// <summary>A copy finishes its attack for up to 0.3 s (LateAttack). After this the word of the death is lost or late, and the parts fight already.</summary>
        internal const float LongestSec = 0.35f;

        private struct Part
        {
            public int Whole, Id;
            public byte[] Data;
            public float Since;
        }

        private static readonly List<byte[]> None = new List<byte[]>();
        private readonly List<Part> _all = new List<Part>();

        public bool Any => _all.Count > 0;

        public void Hold(int whole, int id, byte[] data, float now) => _all.Add(new Part { Whole = whole, Id = id, Data = data, Since = now });

        /// <summary>Whether this one is itself a part that is held: it can split before it was shown.</summary>
        public bool Holds(int id) => _all.Exists(part => part.Id == id);

        /// <summary>Those of this whole one, in the host's order. They are held no longer.</summary>
        public List<byte[]> Of(int whole)
        {
            if (!_all.Exists(part => part.Whole == whole)) return None;
            var its = _all.FindAll(part => part.Whole == whole);
            _all.RemoveAll(part => part.Whole == whole);
            return its.ConvertAll(part => part.Data);
        }

        /// <summary>This part and the others of its whole one, if it is held.</summary>
        public List<byte[]> WithPart(int id)
        {
            int i = _all.FindIndex(part => part.Id == id);
            return i < 0 ? None : Of(_all[i].Whole);
        }

        /// <param name="time">As the copy of the whole one, whose attack gets back what a standstill took.</param>
        public List<byte[]> Overdue(float now, PlayedTime time) => Any && time.Waited(_all[0].Since, now) >= LongestSec ? Of(_all[0].Whole) : None;

        public void Clear() => _all.Clear();
    }
}
