#if DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // What may stand in no log and no recording, because players send those along when something is wrong: the password, what lets a friend in by an
    // invite, and the token by which a guest gets its own wizard back. This writes the values of a test run into a file of its own beside them; the
    // harness looks for them everywhere (Find-Secrets in scripts/lane-common.ps1), fails the run if one is there, and deletes the file.
    internal static class RunSecrets
    {
        internal const string FileName = "wol-run-secrets.txt"; // in BepInEx/, <kind> TAB <value>; also named in scripts/lane-common.ps1
        private const float LookSec = 0.25f;
        private const byte PasswordSetting = 2;

        private static readonly HashSet<string> _written = new HashSet<string>();
        private static readonly FieldInfo Password = Of("_password"), JoinSecret = Of("_joinSecret"), Token = Of("_sessionToken");
        private static float _nextLook;

        private static FieldInfo Of(string name) =>
            AccessTools.Field(typeof(NetManager), name) ?? throw new MissingFieldException("NetManager", name);

        internal static void Tick(float now)
        {
            if (now < _nextLook) return;
            _nextLook = now + LookSec;
            Note("start", "run"); // so that the harness sees that this was on
            Note("password", Settings.GetString(PasswordSetting));
            Note("password", (string)Password.GetValue(null));
            Note("join-secret", (string)JoinSecret.GetValue(null));
            ulong token = (ulong)Token.GetValue(null);
            if (token != 0) Note("session-token", token.ToString());
        }

        private static void Note(string kind, string value)
        {
            if (value.Length > 0 && _written.Add(kind + value))
                WriteBehind.Put(Path.Combine(BepInEx.Paths.BepInExRootPath, FileName), kind + "\t" + value + "\n", added: true);
        }
    }
}
#endif
