using System.IO;

namespace WolMultiplayer.Network
{
    // Messages that come and go sixty times a second. A stream and a reader or writer for each of them is more garbage than the
    // message itself, and the game stands still for up to a tenth of a second whenever the garbage is collected (hitchGcMs in a
    // recording). These keep theirs. One belongs to one thread, or to one lock. Uses no Unity type.

    internal sealed class WireReader
    {
        private MemoryStream _bytes = new MemoryStream();
        private BinaryReader? _reader;
        private bool _busy; // the last message was not read to its end: its reader may hold half a character

        /// <summary>A reader at the beginning of this message, until the next call. Done() after the last read.</summary>
        internal BinaryReader Over(byte[] message)
        {
            if (_reader == null || _busy) _reader = new BinaryReader(_bytes = new MemoryStream());
            _busy = true;
            _bytes.SetLength(0);
            _bytes.Write(message, 0, message.Length);
            _bytes.Position = 0;
            return _reader;
        }

        internal bool AtEnd => _bytes.Position == _bytes.Length;

        internal void Done() => _busy = false;
    }

    internal sealed class WireWriter
    {
        private readonly MemoryStream _bytes = new MemoryStream();
        private readonly BinaryWriter _writer;

        internal WireWriter() => _writer = new BinaryWriter(_bytes);

        /// <summary>For a new message. What an earlier one left behind is gone, also of one that failed.</summary>
        internal BinaryWriter Begin()
        {
            _writer.Flush();
            _bytes.SetLength(0);
            return _writer;
        }

        internal long Length => _bytes.Length;

        internal byte[] Message()
        {
            _writer.Flush();
            return _bytes.ToArray();
        }
    }
}
