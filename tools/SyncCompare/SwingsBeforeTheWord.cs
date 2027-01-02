using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // The swing of a guest's knight that sounded while the word of the blow that stopped the host's was on its way (O971).
    internal sealed partial class Comparer
    {
        // The swing sounds at a part of the picture (Enemy.AttackState.PlayAttackAudio). A blow stopped the host's knight 9 ms before that; its copy came to the sound 24 ms after the blow and heard of the
        // stun 9 ms later (spells-earth+fps120 2026-12-31_21-57-32, 53.4 s). In 22-51-41, 53.2 s, the copy was even 3 ms before the blow, as slow motion had ended sooner here. The stun goes with the
        // stream of the enemies, every 50 ms; the number of the blow is there at once, but does not say whether it stunned. To hold each swing back for that word would make all the right ones late.
        // Only if the same attack ended by a blow that both screens saw, the copy heard of it after its sound and as soon as the stream can say it, and the host's picture lacked no more than that time.
        private bool SwungBeforeTheWordOfTheBlow(string name, Rec sound)
        {
            const int StreamMs = 50; // EnemyTrack.SendInterval; the guest shows the word in its next picture
            if (!name.EndsWith("Attack", StringComparison.Ordinal)) return false;
            return _hostSpawns.Any(e =>
            {
                string id = e.Key;
                if (_guest.InOrder("ene", id).FindLast(r => r.T <= sound.T) is not { } body || Math.Abs(body.Num(0) - sound.Num(1)) > SamePlace || Math.Abs(body.Num(1) - sound.Num(2)) > SamePlace) return false;
                List<Rec> here = _host.InOrder("est", id), there = _guest.InOrder("est", id);
                int copy = there.FindLastIndex(s => s.T <= sound.T);
                if (copy < 0 || there[copy].F[0] != "Attack" || copy + 1 >= there.Count || there[copy + 1] is var heard && heard.F[0] != "Hurt") return false;
                int began = here.FindLastIndex(s => s.F[0] == "Attack" && Math.Abs(s.T - there[copy].T) <= SameStepMs);
                if (began < 0 || began + 1 >= here.Count || here[began + 1] is var blow && blow.F[0] != "Hurt") return false;
                long onItsWay = heard.T - blow.T;
                if (onItsWay < 0 || !_guest.AtMostAFrame(blow.T + StreamMs, heard.T) || !_host.WithinAFrameOf(_host.InOrder("hit", "e" + id), blow.T).Any()
                    || !Between(_guest.InOrder("hit", "e" + id), there[copy].T, heard.T).Any()) return false;
                // The row of a picture is written as it ends, and says how far it had come.
                if (Ended(_host, blow.T) is not { } h || (Ended(_guest, heard.T) ?? PictureThatTheWordEnded(id, heard)) is not { } g || h.F.Length < 4 || g.F.Length < 4 || h.F[0] != g.F[0] || !h.F[0].StartsWith("Attack", StringComparison.Ordinal)) return false;
                double lacked = g.Num(3) - (heard.T - sound.T) - h.Num(3);
                return lacked >= 0 && lacked <= onItsWay;

                Rec? Ended(Recording game, long at) => game.WithinAFrameOf(game.InOrder("pic", "e" + id), at).FirstOrDefault(p => p.T >= at);
            });
        }

        // The picture of the guest's copy that the word of a blow ended, told by what it is and not by when its row was written: that is the end of the next frame, and the word can come early in its own.
        // Two frames of 20 ms under a meteor storm, too short to be on record as slow, put 34 ms between the two, and neither this rule nor StruckAtTheSamePicture found the row
        // (O1148: spells-fire 2027-01-01_18-31-37, 116.3 s). Only the first row after the word, of a picture that was on as the word came, and the next one shows the stun.
        private Rec? PictureThatTheWordEnded(string id, Rec heard)
        {
            var pictures = _guest.InOrder("pic", "e" + id);
            int i = FirstAtOrAfter(pictures, heard.T);
            return i + 1 < pictures.Count && pictures[i].F.Length > 4 && pictures[i].T - pictures[i].Num(4) <= heard.T && pictures[i + 1].F[0].StartsWith("Hurt", StringComparison.Ordinal) ? pictures[i] : null;
        }
    }
}
