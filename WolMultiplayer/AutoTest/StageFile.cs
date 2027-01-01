#if DEBUG
using System.IO;

namespace WolMultiplayer.AutoTest
{
    // Lets the instances of a scenario agree on a step without the messages under test: one
    // writes, the others read. All of them run on this PC. The text goes through memory that they share (GamesShare), and into the file as well: for whoever looks whether it is there,
    // for a game that starts when the writer has ended, and for a text that is too long.
    internal sealed class StageFile
    {
        private readonly string _path;
        private readonly ReadBehind _file;
        private readonly GamesShare _shared;
        private string _written = "", _read = "";
        private int _readFrame = -1;
        private long _job; // the last write that was asked for, see WriteBehind

        internal StageFile(string name) 
        {
            _path = PathOf(name);
            _file = new ReadBehind(_path);
            _shared = GamesShare.Of(Path.GetFileName(_path));
        }

        // Runs side by side use the same names.
        internal static string PathOf(string name) =>
            Path.Combine(Path.GetTempPath(), "wol-" + SaveSandbox.Lane + "-" + name + ".txt");

        // The files of the run before are gone: run-autotest.ps1 takes them away before it starts the first game. All games start together, so
        // while a scenario is being built another game may have written already, and nothing is taken away.
        internal static bool Boots = true;

        internal static void Remove(string path)
        {
            if (!Boots) File.Delete(path);
        }

        internal void Clear()
        {
            _readFrame = -1;
            _written = "";
            if (Boots) return;
            _shared.Write("");
            _job = WriteBehind.Put(_path, null);
        }

        internal void Write(string text)
        {
            _readFrame = -1;
            if (text == _written) return;
            _shared.Write(text);
            _job = WriteBehind.Put(_path, text);
            _written = text;
        }

        // At once, for what must be there before anything else happens. Fails while another instance reads the file, which takes a moment only. Some callers write once.
        internal static void WriteTo(string path, string text)
        {
            for (int tries = 0; ; tries++)
            {
                try { File.WriteAllText(path, text); return; }
                catch (IOException) when (tries < 1000) { System.Threading.Thread.Sleep(1); }
            }
        }

        // "" = nothing there yet. Looked at once a frame at most: some ask many times.
        internal string Read()
        {
            if (_readFrame == UnityEngine.Time.frameCount) return _read;
            if (_shared.Read(out string there))
            {
                _readFrame = UnityEngine.Time.frameCount;
                return _read = there;
            }
            if (_job > 0)
            {
                if (!WriteBehind.IsOver(_job)) return _written;
                _job = 0;
                _file.Forget(_written); // a look from before may still be on its way
            }
            _readFrame = UnityEngine.Time.frameCount;
            return _read = _file.Read();
        }
    }
}
#endif
