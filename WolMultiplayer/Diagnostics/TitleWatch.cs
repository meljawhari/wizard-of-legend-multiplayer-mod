#if DEBUG
using HarmonyLib;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// For the recorder: when a big text across the screen is over. Its beginning is a "cos" record; the end is a "went" record with "c" and the number
    /// of that. A text that comes while another one stands ends it (TitleTurns).
    /// </summary>
    internal static class TitleWatch
    {
        private static readonly AccessTools.FieldRef<StageTitleUI, bool> Stands = AccessTools.FieldRefAccess<StageTitleUI, bool>("announcementInProgress");

        private static readonly TitleTurns _turns = new TitleTurns();
        private static StageTitleUI? _title;

        internal static void Clear()
        {
            _turns.Clear();
            _title = null;
        }

        /// <param name="waits">It comes only after a delay.</param>
        internal static void Asked(StageTitleUI title, string number, bool waits)
        {
            if (!ReferenceEquals(_title, title)) Clear();
            _title = title;
            Over(_turns.Asked(number, Stands(title), waits));
        }

        /// <summary>Once per frame, after the game.</summary>
        internal static void Tick()
        {
            if (!(_title is null)) Over(_turns.Look(_title != null && Stands(_title)));
        }

        private static void Over(string number)
        {
            if (number != "") SyncRecorder.Went("c" + number, default);
        }
    }
}
#endif
