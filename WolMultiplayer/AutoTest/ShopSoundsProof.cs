#if DEBUG
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // shop-sounds (2 instances): what a player hears of the others, of a shop and of the music. On a floor with a relic for sale:
    //   far-and-near    an emote of the other wizard is loud close by, quieter further off and not played far away; the own one
    //                   always is. The wizard is put there for the call alone, so no other screen sees anything of it. The same for the
    //                   horn of a purchase that a relic paid for (FriendSounds.cs without the line of FreePurchaseChance: "horn" is 1.00)
    //   own-source      a sound that goes on is given the source of another one that still plays: it is heard all the same, and not begun anew
    //                   while it goes on (without LoopSounds.cs it stays silent;
    //                   for the arcana that ask their source themselves: begin LoopSounds.LetGo with "return;")
    //   music           the guest's game is given another track, as if it had come later: the host's comes back by itself
    //   refused         the guest presses at a shelf without gold: its own screen says no
    //   free            a relic pays for the guest's purchase: both screens celebrate, and the shopkeeper says the same on both
    // Without the change the guest hears a far friend at full volume, keeps its track, gets no answer and sees no confetti.
    // The harness may run without sound: the calls are looked at, not what comes out.
    [Scenario("shop-sounds")]
    internal sealed class ShopSoundsProof : EndingRun
    {
        private const int Buyer = 1;
        private const int Gold = 2000;
        private const float Near = 2f, Further = 14f, Far = 60f;
        private const string OtherTrack = "Boss";

        private static readonly System.Reflection.FieldInfo Chance = AccessTools.Field(typeof(FreePurchaseChance), "activateChance");
        private static readonly System.Reflection.MethodInfo Emote = AccessTools.Method(typeof(Player), "ShowEmote");

        private static bool _listens, _played;
        private static float _volume;

        private readonly float _chance = (float)Chance.GetValue(null);
        private string _wanted = "";
        private string _track = "";
        private string? _clip; // what the game played before, looked up at the game's own source of the music
        private int _refusals, _shown;

        public ShopSoundsProof(IScenarioHost host) : base(host, "shop-sounds", players: 2, totalLimitSec: 540f)
        {
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudio"), postfix: new HarmonyMethod(typeof(ShopSoundsProof), nameof(Hear)));
            Steps = new[]
            {
                new Step("join", 100f, Join),
                new Step("start", 80f, now => InOwnRoom(_start, now)),
                new Step("shop", 200f, now => FloorWith(RelicForSale(Buyer, Gold) != null, now) && SameFloor(RelicForSale(Buyer, Gold)!.ID, now)),
                new Step("far-and-near", 20f, FarAndNear, needed: false),
                new Step("own-source", 20f, OwnSource, needed: false),
                new Step("music", 30f, Music, needed: false),
                new Step("refused", 40f, Refused, needed: false),
                new Step("relic", 20f, GiveRelic),
                new Step("free", 40f, Free, needed: false),
                new Step("leave", 25f, Leave),
            };
        }

        protected override void StepBegins()
        {
            _refusals = ShopSounds.Refusals;
            _shown = FreePurchase.Shown;
            _track = MusicSync.Asked;
            _clip = null;
        }

        protected override void CleanUp() => Chance.SetValue(null, _chance);

        private static void Hear(float __4, bool __runOriginal)
        {
            if (!_listens) return;
            _played = __runOriginal;
            _volume = __4;
        }

        // The volume that the game is asked for: 1 = as it is, 0 = not played at all.
        private static float Volume(Player wizard, float away) => Volume(wizard, away, () => Emote.Invoke(wizard, new object[] { 0 }));

        private static float Volume(Player wizard, float away, System.Action sounds)
        {
            Vector3 place = wizard.transform.position;
            wizard.transform.position = (Vector3)CameraController.V2Position + away * Vector3.right;
            _listens = true;
            _played = false;
            try { sounds(); }
            finally
            {
                _listens = false;
                wizard.transform.position = place;
            }
            return !_played ? 0f : _volume < 0f ? 1f : _volume;
        }

        private bool FarAndNear(float now)
        {
            KeepPartyUnhurt();
            if (!Once(now, 2f)) return _acted;
            Player own = Wizard(_slot)!, other = Wizard(1 - _slot)!;
            float near = Volume(other, Near), further = Volume(other, Further), far = Volume(other, Far), mine = Volume(own, Far);
            string heard = $"the other's at {Near}: {near:F2}, at {Further}: {further:F2}, at {Far}: {far:F2}, the own: {mine:F2}";
            float horn = HornVolume(other, Further), farHorn = HornVolume(other, Far), ownHorn = HornVolume(own, Far);
            heard += $"; the other's horn at {Further}: {horn:F2}, at {Far}: {farHorn:F2}, the own: {ownHorn:F2}";
            _host.Note("volumes", heard);
            if (!(horn > 0f && horn < 1f && farHorn == 0f && ownHorn == 1f)) Wrong("horn: " + heard);
            if (!(near > further && further > 0f && far == 0f && mine == 1f)) Wrong(heard);
            return true;
        }

        // Each screen shows its own confetti here: not for the recording.
        private static float HornVolume(Player buyer, float away)
        {
            bool records = Diagnostics.SyncRecorder.On;
            Diagnostics.SyncRecorder.On = false;
            try { return Volume(buyer, away, () => FreePurchase.Show(buyer)); }
            finally
            {
                Diagnostics.SyncRecorder.On = records;
                FreePurchase.Begins(); // the host has sold nothing
            }
        }

        private bool OwnSource(float now)
        {
            KeepPartyUnhurt();
            if (!Once(now, 1f)) return _acted;
            bool records = Diagnostics.SyncRecorder.On; // this screen's own
            Diagnostics.SyncRecorder.On = false;
            AudioSource? borrowed = null, loop = null;
            try
            {
                Transform at = Wizard(_slot)!.transform;
                borrowed = SoundManager.PlayAudio("ImpactAir", 1f, true, -1f, -1f);
                if (borrowed == null || !borrowed.isPlaying) { Wrong("no sound plays here: not checked"); return true; }
                loop = SoundManager.PlayIfNotPlaying("StandardSpin", borrowed, at, false, -1f, -1f);
                if (loop == null || loop == borrowed || !loop.isPlaying || !loop.loop) Wrong("the spin is silent while its source plays another sound");
                else if (SoundManager.PlayIfNotPlaying("StandardSpin", loop, at, false, -1f, -1f) != loop) Wrong("the spin begins anew while it goes on");
                // The arcana that ask their source themselves. Those with a source for all of their kind can be asked without one.
                int asked = 0;
                foreach (var one in LoopSounds.Keepers)
                {
                    if (!one.Value.Source.IsStatic) continue;
                    var before = one.Value.Source.GetValue(null);
                    one.Value.Source.SetValue(null, borrowed);
                    LoopSounds.LetGo(one.Key, null);
                    if (one.Value.Source.GetValue(null) != null) Wrong($"{one.Value.Of}.{one.Value.Method} takes the source of another sound for its own");
                    one.Value.Source.SetValue(null, before);
                    asked++;
                }
                _host.Note("loops", $"{asked} of {LoopSounds.Keepers.Count} asked");
                if (asked == 0) Wrong("no loop with a source for all of its kind");
            }
            finally
            {
                Diagnostics.SyncRecorder.On = records;
                foreach (var source in new[] { borrowed, loop })
                    if (source != null)
                    {
                        source.Stop();
                        source.loop = false; // or the game keeps it for the spin
                    }
            }
            return true;
        }

        private bool Music(float now)
        {
            KeepPartyUnhurt();
            if (!_acted && _clip == null)
            {
                if (SoundManager.BGMTransitionInProgress) return false;
                _clip = BossSyncProof.Music();
            }
            if (!_isHost && Once(now, 1f))
            {
                Diagnostics.SyncRecorder.StepApart("another track plays");
                SoundManager.PlayBGM(OtherTrack);
            }
            // That the mod asked for the track again is not enough: it plays, and nothing is on its way in.
            if (!(_isHost || _acted) || MusicSync.Asked != _track || SoundManager.BGMTransitionInProgress || BossSyncProof.Music() != _clip) return false;
            _report = "music " + MusicSync.Asked;
            return true;
        }

        private ItemStoreItem? Shelf()
        {
            ItemStoreItem? shelf = _wanted == "" ? RelicForSale(Buyer, Gold) : null;
            if (shelf != null) _wanted = shelf.ID;
            foreach (var one in SceneThings.All<ItemStoreItem>())
                if (one.ID == _wanted && one.promptTrigger != null) return one;
            return null;
        }

        private bool Refused(float now)
        {
            KeepPartyUnhurt();
            if (_isHost && Once(now, 0f)) Player.goldWallet.balance = 0;
            var shelf = Shelf();
            if (shelf == null) { Wrong("the shelf is gone"); return true; }
            BuyFrom(shelf, Buyer, now);
            // The host's own game says it, the guest's says it at the host's word.
            _report = _wanted;
            return _isHost || ShopSounds.Refusals > _refusals;
        }

        private bool GiveRelic(float now)
        {
            KeepPartyUnhurt();
            if (_isHost && Once(now, 1f))
            {
                Player.goldWallet.balance = Gold;
                Wizard(Buyer)!.inventory.AddItem(FreePurchaseChance.staticID, false, true);
                Chance.SetValue(null, 2f);
            }
            return Wizard(Buyer)!.inventory.ContainsItem(FreePurchaseChance.staticID) && Steady("gold " + Player.goldWallet.balance, now);
        }

        private bool Free(float now)
        {
            KeepPartyUnhurt();
            bool bought = CarriedAs(Wizard(Buyer)!, _wanted) != "";
            if (!bought && Shelf() is ItemStoreItem shelf) BuyFrom(shelf, Buyer, now);
            if (!Held(bought, 1f, now)) return false;
            if (!_isHost && FreePurchase.Shown != _shown + 1) Wrong($"celebrated {FreePurchase.Shown - _shown} times");
            if (Player.goldWallet.balance != Gold) Wrong($"the purse has {Player.goldWallet.balance} after a purchase for nothing");
            _report = $"{_wanted}, the shopkeeper said '{ShopSounds.Said}'";
            return true;
        }
    }
}
#endif
