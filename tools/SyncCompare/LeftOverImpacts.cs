using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A burst among a crowd sounds once on each body that it strikes, but of many at once only some are heard: of nine blows of an Earth Axe the guest heard seven, of the host's eight all. The
        // one on a mimic was silent on the guest, and the guest's burst struck one enemy more, which was heard. Those two sounds were left over and no pair (versus-match-chaos 2027-01-01_06-46-31, 77.8 s:
        // 3.1 units apart).
        // An axe that leaps bursts twice within 0.3 s: the host's sound of the first burst on a wizard, whose blow was silent on the guest, stood beside the guest's sound of the second burst on an enemy
        // that the host's had not struck (2027-01-01_08-16-53, 150.6 s: 7.2 units). Both bursts were at the same places on all four screens.
        // Silent means here: the recorder left it out, as SoundRecorder does with a sound within 0.05 s and 1.5 units of the last one of its name. The game plays no second one within 0.05 s at all, wherever
        // it is. Of 375 silent blows in three runs all but five were so near (up to 1.56 as worked out from the places told), and those five were blows of another kind. One that is further off is missing.
        // Whom a burst strikes is judged by the blows themselves. Only if both are sounds of blows of the same wizard, on two bodies, and the guest dealt the host's blow as well, as strong.
        // If the host's sound of the guest's blow is there too, that one is its partner.
        private bool OnTwoBodiesOfOneBurst(Rec h, Rec g)
        {
            const int By = 2; // who struck
            const int LeftOutMs = 50;
            const double LeftOutWithin = 1.6; // 1.5, and what a body can be off between two of its places
            if (h.Kind != "snd" || BlowOf(_host, h) is not { } there || BlowOf(_guest, g) is not { } here || there.Key == here.Key || there.F.Length <= By || here.F.Length <= By || there.F[By] != here.F[By]) return false;
            if ((FlashOf(_host, there) ?? BodyOf(_host, there)) is not var (hostX, hostY)) return false;
            var same = Near(_guest, there);
            return same.Count > 0 && same.All(LeftOut) && !Near(_host, here).Any(r => Heard(_host, r));

            bool LeftOut(Rec blow) => !Heard(_guest, blow) && BodyOf(_guest, blow) is var (x, y)
                && _guest.Of("snd").LastOrDefault(r => IsIts(r) && r.Index < blow.Index) is { } last && blow.T - last.T <= LeftOutMs
                && Math.Sqrt(Math.Pow(x + h.Num(1) - hostX - last.Num(1), 2) + Math.Pow(y + h.Num(2) - hostY - last.Num(2), 2)) <= LeftOutWithin;
            // A body that a blow throws about is elsewhere within a picture, and its place is told every 0.1 s only: 0.8 units off at 150.6 s. Its flash lies on it.
            static (double X, double Y)? FlashOf(Recording game, Rec blow) =>
                new[] { "cos", "hid" }.SelectMany(kind => game.OfItsFrame(game.Of(kind), blow.T)).FirstOrDefault(r => r.F[0] == "Flash." + blow.Key) is { } flash ? (flash.Num(1), flash.Num(2)) : null;
            static (double X, double Y)? BodyOf(Recording game, Rec blow) => PlaceAt(game.InOrder(blow.Key.StartsWith('e') ? "ene" : "wiz", blow.Key[1..]), blow.T);
            List<Rec> Near(Recording game, Rec blow) =>
                Between(game.InOrder("hit", blow.Key), blow.T - OneMomentMs, blow.T + OneMomentMs).Where(r => r.F.Length > By && r.F[By] == blow.F[By] && r.F[0] == blow.F[0]).ToList();
            bool Heard(Recording game, Rec blow) => blow.Index + 1 < game.Records.Count && game.Records[blow.Index + 1] is var next && IsIts(next) && game.SameFrame(blow.T, next.T);
            bool IsIts(Rec r) => r.Kind == "snd" && r.F[0] == h.F[0];
            static Rec? BlowOf(Recording game, Rec sound) =>
                sound.Index > 0 && game.Records[sound.Index - 1] is { Kind: "hit" } blow && game.SameFrame(blow.T, sound.T) ? blow : null;
        }
    }
}
