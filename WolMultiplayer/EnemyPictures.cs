using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // To which side an enemy's pictures look. EnemySwings has the turn as a state begins. Many attacks turn again later (the dashes of the
    // air boss and of the fire boss, the lances of the ice boss), roll a pose (the earth boss that rests), or look another way a moment later, which was
    // then all that guests heard of. So the host says of each such picture to which side it put it up, and the copy puts it up like that.
    // Pictures of standing and walking go with the facing of the stream as before. A seeker's roll is SeekerSync's.
    [ModFeature]
    internal static class EnemyPictures
    {
        private const float MendSec = 0.3f; // a picture that has been up for longer stays as it is

        internal static int Turned { get; private set; } // for the log and scenarios
        internal static int Mended { get; private set; }

        // Guest: the copy turns the picture itself, with the stream.
        internal static bool Follows;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) =>
            NetManager.Handle(MsgType.PictureSide, (from, data) => Hear(PictureSideWire.Read(data)));

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Chaos.AnimatorExtensions.AnimationExtension), nameof(Chaos.AnimatorExtensions.AnimationExtension.PlayDirectional)),
                    prefix: new HarmonyMethod(typeof(EnemyPictures), nameof(Puts)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ThunderRogue.ThunderRogueTeleStrikeState), nameof(ThunderRogue.ThunderRogueTeleStrikeState.AttackTarget)),
                    prefix: new HarmonyMethod(typeof(EnemyPictures), nameof(Stabs)), finalizer: new HarmonyMethod(typeof(EnemyPictures), nameof(HasStabbed)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FireBoss.FireBossDragonLineState), nameof(FireBoss.FireBossDragonLineState.PlayAnim)), prefix: new HarmonyMethod(typeof(EnemyPictures), nameof(Slides)));
        }

        // The fire boss and the last boss end their line of fire with one picture for both sides ("Slide", "SlideRight"), which the game does not put up by PlayDirectional. To which side he turns for it goes by a wizard's place to the
        // left or right of his way: straight above or below him a rounding decided, and both guests showed him mirrored until the stream had caught up, for 0.24 s (last-boss-3 2027-01-01_03-47-26, 45.5 s).
        private static void Slides(FireBoss.FireBossDragonLineState __instance, int __0, bool ___slideAnimDirectional, float ___slideAnimTime)
        {
            const int ToSlide = 2;
            if (__0 != ToSlide || ___slideAnimDirectional || __instance.parent == null) return;
            string picture = "SlideRight"; // only for the word: the game puts up its own
            Puts(__instance.parent.anim, ref picture, ___slideAnimTime);
        }

        // The only attack that turns between two of the same picture by a clock. Its first stab, as the move ends, is number 0; __2 counts those after it from 0.
        private static void Stabs(ThunderRogue.ThunderRogueTeleStrikeState __instance, int __2) => Number(__instance, __2 + 1);
        private static void HasStabbed(ThunderRogue.ThunderRogueTeleStrikeState __instance) => Number(__instance, -1);

        private static void Number(ThunderRogue.ThunderRogueTeleStrikeState strike, int number)
        {
            if (!NetManager.SessionActive || strike.parent == null) return;
            var netId = strike.parent.GetComponent<EnemyNetId>();
            if (netId != null) netId.Pictures.NextIs(number);
        }

        private static void Puts(Animator __0, ref string __1, float __3)
        {
            if (Follows || !NetManager.SessionActive || __0 == null || __1 == null || !PictureSides.Split(__1, out int side, out byte name)) return;
            var netId = __0.GetComponentInParent<EnemyNetId>();
            if (netId == null || netId.Entity == null || netId.Entity is Seeker || netId.Entity.anim != __0) return;
            var enemy = netId.Entity;
            if (side == PictureSides.Right && enemy.facingDirection == FacingDirection.Left) side = PictureSides.Left; // there is one for both
            int state = NetManager.IsHost ? netId.StateSeq : netId.AppliedSeq;
            if (state < 0) return;
            // As the ice boss turns his lances: from where the picture is.
            bool goesOn = __3 != 0f && __3 == __0.GetCurrentAnimatorStateInfo(0).normalizedTime;
            int number = netId.Pictures.Count(state, name, __3, goesOn, Time.time, Time.frameCount);
            if (number >= PictureSides.Most) return;
            if (NetManager.IsHost)
            {
                if (netId.SaidState == state && netId.SaidNumber == number && netId.SaidSide == side) return; // put up in every frame
                netId.SaidState = state;
                netId.SaidNumber = number;
                netId.SaidSide = side;
                NetManager.SendMsg(MsgType.PictureSide, PictureSideWire.Write(new PictureSide
                {
                    Enemy = (ushort)netId.Id, State = (byte)state, Number = (byte)number, Side = (byte)side, Name = name
                }));
                return;
            }
            netId.PutState = state;
            netId.PutNumber = number;
            netId.PutName = name;
            netId.PutSide = side;
            netId.PutAt = Time.unscaledTime;
            netId.PutPicture = __1;
            if (!(netId.Pictures.SideOf(state, number, name, Time.unscaledTime) is int host) || host == side) return;
            __1 = Turn(netId, host);
        }

        // The game takes the picture to the left for the one to the right and mirrors it by the facing.
        private static string Turn(EnemyNetId netId, int host)
        {
            string picture = netId.PutPicture;
            PictureSides.Split(picture, out int written, out _);
            picture = PictureSides.With(picture, written, host == PictureSides.Left ? PictureSides.Right : host);
            netId.HostFacing = netId.ShownFacing = netId.Entity.facingDirection = (FacingDirection)host;
            netId.Entity.isFacingRight = host != PictureSides.Left;
            netId.PutPicture = picture;
            Turned++;
            ThrottledLog.Info("enemy-picture", $"[EnemySync] {EnemyStateSync.KeyOf(netId.Entity)} {netId.Id} puts {picture} up as the host's, not to side {netId.PutSide} ({Turned} so far)");
            netId.PutSide = host;
            return picture;
        }

        // On a poor line the word can come after the picture.
        private static void Hear(PictureSide news)
        {
            var netId = EnemyStateSync.NetIdOf(news.Enemy);
            if (netId == null) return;
            netId.Pictures.Hear(news, Time.unscaledTime);
            var enemy = netId.Entity;
            if (netId.PutState != news.State || netId.PutState != netId.AppliedSeq || netId.PutNumber != news.Number || netId.PutName != news.Name
                || Time.unscaledTime - netId.PutAt > MendSec || enemy == null || enemy.anim == null || !enemy.gameObject.activeInHierarchy) return;
            netId.Pictures.SideOf(news.State, news.Number, news.Name, Time.unscaledTime); // it looks that way from now on
            if (netId.PutSide == news.Side) return;
            PictureSides.Split(netId.PutPicture, out int written, out _);
            string shown = written == PictureSides.Left ? PictureSides.With(netId.PutPicture, written, PictureSides.Right) : netId.PutPicture;
            var now = enemy.anim.GetCurrentAnimatorStateInfo(0);
            string picture = Turn(netId, news.Side);
            Mended++;
            if (now.IsName(shown) && shown != picture) enemy.anim.Play(picture, 0, now.normalizedTime);
        }
    }
}
