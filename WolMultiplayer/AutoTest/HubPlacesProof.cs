#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;
using Object = UnityEngine.Object;

namespace WolMultiplayer.AutoTest
{
    // hub-places (2 instances): what a wizard finds in the own room and in the hub besides the people.
    //   mirror, jukebox      the guest and then the host speaks to them, and leaves the mirror without a yes. On both screens the face
    //                        comes, speaks and goes, and the jukebox starts, dances and stops. The album is only the own player's
    //   looks                somebody in the hub turns to the guest on its left and on its right on both screens, then to the host, too
    //                        Without RoomKeepers and NpcCompany the other screen shows an empty mirror, a still jukebox and a back
    //   the broom            in the own room sets off at the same moment, from the same place and the same way on both screens. Without BroomSync each
    //                        screen rolls when and where to for itself (brooms)
    //   the doves            one is gone on the host behind the loading screen, before the guest has heard of it: the guest's
    //                        goes too, and does not stand there for good
    //   three spots          a wizard walks there and Tomi, Mimi or Ward appears, on both screens. The guest and then the host
    //                        opens what they offer (arcana, relics, outfits): only on the own screen, and closed again both are free
    //   the arcana shelves   the guest and then the host unlocks an arcana for gems: their own gems, in their own save
    // One line per place and side for the coverage list: interaction.<name>-<host or guest>.
    [Scenario("hub-places")]
    internal sealed class HubPlacesProof : EndingRun
    {
        private const int Platinum = 500;
        private const float OnShelfSec = 6f; // then something is on it, if this save has anything left to buy

        private sealed class Helper
        {
            public string Name = "", Speaker = "", Menu = "";
            public Type Kind = typeof(Npc);
        }

        private static readonly Helper[] Helpers =
        {
            new Helper { Name = "tomi", Speaker = "SpellBook", Menu = "spells", Kind = typeof(SpellBookNpc) },
            new Helper { Name = "mimi", Speaker = "Mimic", Menu = "relics", Kind = typeof(MimicNpc) },
            new Helper { Name = "ward", Speaker = "Wardrobe", Menu = "wardrobe", Kind = typeof(WardrobeNpc) },
        };

        private readonly StageFile _user = new StageFile("hub-places-user"); // the step that its player is through with
        private Vector2? _shelfAt;
        private int _platinum, _unlocked, _price;

        public HubPlacesProof(IScenarioHost host) : base(host, "hub-places", players: 2, totalLimitSec: 790f)
        {
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(AccessTools.Inner(typeof(BroomNpc), "BroomRoamState"), "OnEnter"),
                prefix: new HarmonyMethod(typeof(HubPlacesProof), nameof(SeesOtherWays)), postfix: new HarmonyMethod(typeof(HubPlacesProof), nameof(BroomSetsOff)));
            _guestSeesOtherWays = !_isHost;
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(StoreItem), "OnTriggerStay2D"), prefix: new HarmonyMethod(typeof(HubPlacesProof), nameof(Touched)));
            if (_isHost) _user.Clear();
            if (!_isHost) _guestRoams.Clear();
            var steps = new List<Step>
            {
                new Step("join", 100f, Join),
                new Step("start", 80f, now => InOwnRoom(_start, now)),
                new Step("brooms", 60f, Brooms, needed: false), // the hub has none
            };
            foreach (int user in new[] { 1, 0 })
            {
                int it = user; // for the closures
                string side = it == 0 ? "-host" : "-guest";
                steps.Add(new Step("mirror" + side, 40f, now => Moves(typeof(MirrorNpc), it, now, "Speak"), needed: false));
                steps.Add(new Step("jukebox" + side, 60f, now => Moves(typeof(JukeboxNpc), it, now, "Interact", "Dance"), needed: false));
            }
            steps.Add(new Step("hub", 60f, now => TakePortal(HubScene, 1, now) && Held(Arrived(HubScene) && AllWizards(p => !Paused(p)), 3f, now)));
            steps.Add(new Step("doves", 30f, Doves, needed: false));
            foreach (int user in new[] { 1, 0 })
                foreach (float to in new[] { -1f, 1f })
                {
                    int it = user;
                    float x = to;
                    steps.Add(new Step("looks-" + (x < 0f ? "left" : "right") + (it == 0 ? "-host" : "-guest"), 30f, now => LooksAt(it, x, now), needed: false));
                }
            foreach (Helper helper in Helpers)
            {
                Helper it = helper; // for the closures
                steps.Add(new Step(it.Name + "-appears", 30f, now => Appears(it, now)));
                steps.Add(new Step(it.Name + "-guest", 40f, now => Opens(it, 1, now), needed: false));
                steps.Add(new Step(it.Name + "-host", 40f, now => Opens(it, 0, now), needed: false));
            }
            steps.Add(new Step("arcana-guest", 50f, now => Unlock(1, now), needed: false));
            steps.Add(new Step("arcana-host", 50f, now => Unlock(0, now), needed: false));
            steps.Add(new Step("leave", 25f, Leave));
            Steps = steps.ToArray();
        }

        protected override void BeforeRun()
        {
            SaveSandbox.GivePlatinum(GameDataManager.gameData, Platinum);
            GameDataManager.Save(false, false);
        }

        protected override void StepBegins()
        {
            _shelfAt = null;
            _spot = null;
            _roams.Clear();
            _platinum = Player.platWallet != null ? Player.platWallet.balance : 0;
            _unlocked = ArcanaNow();
            _did.Clear();
            _walkedOff = false;
            _album = SoundManager.bgmTrack;
            _stepBeganAt = DateTime.UtcNow.Ticks / (double)TimeSpan.TicksPerSecond;
        }

        // -- The mirror and the jukebox ------------------------------------------------------------------

        private readonly HashSet<string> _did = new HashSet<string>(); // poses seen in this step
        private readonly Vector2?[] _home = new Vector2?[2]; // where they stand in the own room, away from everything
        private bool _walkedOff;
        private BGMTrackType _album;

        // A yes to the mirror would be the tutorial.
        protected override bool TalksItself => StepName.StartsWith("mirror") || base.TalksItself;

        private static bool Stands(Npc npc, string pose) => npc.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName(pose);

        // The host first, as in Talk.
        private void Stand(int slot, Vector2 spot, float now)
        {
            Player wizard = Wizard(slot)!;
            if (!(_isHost || _slot == slot) || Paused(wizard) || ((Vector2)wizard.transform.position - spot).magnitude <= Reach) return;
            if ((_isHost || ((Vector2)PlayerStateSync.LastStreamPos[slot] - spot).magnitude <= Reach) && Due(now)) Place(wizard, spot);
        }

        private bool Moves(Type kind, int user, float now, params string[] poses)
        {
            Npc? npc = Person(kind);
            Player? wizard = Wizard(user);
            if (npc == null || wizard == null || Wizard(1 - user) == null) return false;
            foreach (string pose in poses)
                if (Stands(npc, pose)) _did.Add(pose);
            bool mirror = npc is MirrorNpc;
            for (int slot = 0; slot < Players; slot++)
                if (_home[slot] == null) _home[slot] = Wizard(slot)!.transform.position;

            if (!_walkedOff)
            {
                bool over = Talk(kind, user, now);
                if (_slot == user)
                {
                    bool speaks = Paused(wizard) && DialogManager.dialogInProgress;
                    if (speaks && !_seen) { _seen = true; _seenAt = now; }
                    if (mirror && speaks) _tap = now - _seenAt > 2f ? "Cancel" : null;
                    if (!_seen || !over || now - _seenAt < 4f) return false;
                    _user.Write(StepName);
                }
                else if (_user.Read() != StepName) return false;
                _walkedOff = true;
            }
            // Away again: the face goes, and the dance ends.
            Stand(user, _home[user]!.Value, now);
            if (!Held(Stands(npc, mirror ? "Hidden" : "Idle"), 1f, now)) return false;
            if (_ownDone) return true;
            string missing = string.Join(" ", poses.Where(p => !_did.Contains(p)).ToArray());
            if (missing != "") Wrong("not seen here: " + missing);
            else Covered(kind.Name, user, string.Join(" ", poses) + " on both screens");
            if (!mirror && _slot != user && SoundManager.bgmTrack != _album) Wrong("the other player's album plays here");
            if (!mirror && _slot == user)
            {
                if (SoundManager.bgmTrack == _album) Wrong("no other album was chosen");
                // Back to the one of this save, which the test must not change.
                SoundManager.bgmTrack = _album;
                GameDataManager.gameVars.SetValue(GameVarsKey.BgmTrack, (int)_album);
                GameDataManager.SaveGameVars();
            }
            return true;
        }

        // -- Whom they look at ---------------------------------------------------------------------------

        private Npc? _looker;

        private static bool Turns(Npc npc) => (bool)AccessTools.Field(typeof(Npc), "autoFacePlayer").GetValue(npc);
        private static bool LooksRight(Npc npc) => (bool)AccessTools.Field(typeof(Npc), "facingRight").GetValue(npc);

        // The guest stays at the right side when the host comes to the left: they look at the lower slot.
        private bool LooksAt(int user, float side, float now)
        {
            if (_looker == null)
                _looker = SceneThings.All<Npc>().Where(n => Turns(n) && n.GetComponent<Collider2D>().enabled)
                    .OrderBy(n => n.name, StringComparer.Ordinal).ThenBy(n => n.transform.position.x).FirstOrDefault();
            Player? wizard = Wizard(user);
            if (_looker == null || wizard == null) return false;
            Vector2 spot = (Vector2)_looker.transform.position + new Vector2(0.8f * side, -0.4f);
            Stand(user, spot, now);
            _report = _looker.name;
            return Held(((Vector2)wizard.transform.position - spot).magnitude < 0.7f && LooksRight(_looker) == side > 0f, 1.5f, now);
        }

        private bool _doveGone;

        // -- The broom -----------------------------------------------------------------------------------

        private sealed class Roam
        {
            public BroomNpc Broom = null!;
            public Vector2 From;
            public Vector2? Then; // where it was a second later
            public double At;     // by the clock of the computer, which both screens share
            public float Since;
        }

        private static readonly List<Roam> _roams = new List<Roam>(); // of this step
        private readonly StageFile _guestRoams = new StageFile("hub-places-brooms");
        private const int LeastRoams = 3;
        private const float RoamLookSec = 1f, RoamTimeSec = 0.5f, SameStart = 0.5f, SameWay = 1f, WentSomewhere = 1f;

        // Which ways are free is looked up as it sets off. On the guest everything stands in the way for that moment, so it must go by the host's word alone: in the arena one of 38 went another way
        // by itself, which three roams here would seldom show.
        private static bool _guestSeesOtherWays;
        private const int Everything = ~0;
        private static int? _mask;
        private static readonly AccessTools.FieldRef<BroomNpc, int> MaskOf = AccessTools.FieldRefAccess<BroomNpc, int>("collisionLayerMask");

        private static void SeesOtherWays(State<BroomNpc> __instance)
        {
            if (!_guestSeesOtherWays) return;
            _mask = MaskOf(__instance.parent);
            MaskOf(__instance.parent) = Everything;
        }

        private static void BroomSetsOff(State<BroomNpc> __instance)
        {
            BroomNpc broom = __instance.parent;
            if (_mask != null) MaskOf(broom) = _mask.Value;
            _mask = null;
            _roams.Add(new Roam { Broom = broom, From = broom.transform.position, At = DateTime.UtcNow.Ticks / (double)TimeSpan.TicksPerSecond, Since = Time.time });
        }

        private static void FollowBrooms()
        {
            foreach (Roam roam in _roams)
                if (roam.Then == null && roam.Broom != null && Time.time - roam.Since >= RoamLookSec) roam.Then = roam.Broom.transform.position;
        }

        private static string Number(double n) => n.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

        // The host looks for each of the guest's among its own. Its list begins with the step, earlier than the guest's.
        private bool Brooms(float now)
        {
            List<Roam> seen = _roams.FindAll(r => r.Then != null);
            if (!_isHost)
            {
                if (seen.Count < LeastRoams) return false;
                _guestRoams.Write(string.Join("\n", seen.Take(LeastRoams).Select(r =>
                    string.Join(" ", new[] { r.At, r.From.x, r.From.y, r.Then!.Value.x, r.Then.Value.y }.Select(Number).ToArray())).ToArray()));
                return true;
            }
            if (_ownDone) return true;
            string[] guests = _guestRoams.Read().Split('\n');
            if (guests.Length < LeastRoams || !Held(true, RoamLookSec + RoamTimeSec, now)) return false;
            int wrong = 0, compared = 0;
            bool moved = false;
            foreach (string line in guests)
            {
                double[] n = line.Split(' ').Select(w => double.Parse(w, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                Vector2 from = new Vector2((float)n[1], (float)n[2]), then = new Vector2((float)n[3], (float)n[4]);
                moved |= (then - from).magnitude > WentSomewhere;
                if (n[0] < _stepBeganAt + RoamTimeSec) continue; // the host's list may not have it
                compared++;
                if (!seen.Any(r => Math.Abs(r.At - n[0]) < RoamTimeSec && (r.From - from).magnitude < SameStart && (r.Then!.Value - then).magnitude < SameWay)) wrong++;
            }
            string mine = string.Join("; ", seen.Select(r => $"{Number(r.At)} {r.From} {r.Then}").ToArray());
            if (wrong > 0) Wrong($"{wrong} of the guest's {guests.Length} set off otherwise here. Guest: {string.Join("; ", guests)}. Host: {mine}");
            else if (!moved || compared == 0) Wrong($"nothing was tested: {compared} compared, and did one come away from its place: {moved}. {mine}");
            else _host.Note("brooms", mine);
            return true;
        }

        private double _stepBeganAt;

        protected override void EveryFrame()
        {
            FollowBrooms();
            if (!_isHost || _doveGone || !LoadingScreen.loading || SceneName != HubScene || SceneEnemySync.UnboundCount == 0) return;
            Dove? dove = SceneThings.All<Dove>().FirstOrDefault();
            if (dove == null) return;
            _doveGone = true;
            Object.Destroy(dove.gameObject);
        }

        private bool Doves(float now)
        {
            if (!Steady($"{SceneThings.All<Dove>().Count()} doves, {SceneEnemySync.UnboundCount} without an id", now)) return false;
            if (_isHost && !_ownDone && !_doveGone) Wrong("nothing was tested: no dove behind the loading screen");
            return true;
        }

        private static int ArcanaNow() => int.Parse(Fields(SaveSandbox.Fingerprint())["skills"].Split(':')[1]);

        private void Covered(string name, int slot, string detail)
        {
            if (_isHost && !_ownDone) _host.Pass($"interaction.{name}-{(slot == 0 ? "host" : "guest")}", detail);
        }

        // -- The three spots ----------------------------------------------------------------------------

        private NPCSpawner? _spot; // of this step

        private bool Appears(Helper helper, float now)
        {
            if (_spot == null) _spot = SceneThings.All<NPCSpawner>().FirstOrDefault(s => s.speakerID == helper.Speaker);
            if (_spot == null) return false;
            if (Person(helper.Kind) == null) WalkAndInteract(_spot.GetComponent<Collider2D>().bounds.center, 1, now);
            if (!Held(SceneThings.All<Npc>().Count(helper.Kind.IsInstanceOfType) == 1, 2f, now)) return false;
            Covered("NPCSpawner", 1, helper.Name);
            return true;
        }

        private bool Opens(Helper helper, int user, float now)
        {
            string wanted = helper.Menu + ":P" + user;
            List<string> open = MenuUse.OpenNow();
            if (_slot != user)
            {
                // The other screen shows nothing of it, and its wizard is free.
                if (!_ownDone && open.Contains(wanted)) Wrong("this menu belongs to the other screen");
                if (!_ownDone && Paused(Wizard(_slot)!)) Wrong("this wizard is held by the other one's menu");
                Talk(helper.Kind, user, now); // the host moves the guest's wizard too
                if (!Held(_user.Read() == StepName, 1f, now)) return false;
                Covered(helper.Kind.Name, user, "opened and closed");
                return true;
            }
            if (open.Contains(wanted))
            {
                if (!_seen) { _seen = true; _seenAt = now; }
                if (now - _seenAt > 2f) _tap = "Cancel";
                return false;
            }
            if (!_seen) { Talk(helper.Kind, user, now); return false; }
            if (!Held(open.Count == 0 && !Paused(Wizard(user)!), 1f, now)) return false;
            _user.Write(StepName);
            Covered(helper.Kind.Name, user, "opened and closed");
            return true;
        }

        // -- The arcana shelves --------------------------------------------------------------------------

        private static SkillStoreItem[] Shelves() => SceneThings.All<StoreItem>().OfType<SkillStoreItem>()
            .Where(s => s.usePlatinumCost && s.promptTrigger != null).OrderBy(s => s.transform.position.x).ToArray();

        private const int SparePrompts = 3; // the one stand-in, and what the pool may grow by
        private string _shelfSeen = "";
        private int _promptsBefore;
        private static int _friendTouches; // of the other wizard at a shelf, on this screen

        private static void Touched(Collider2D __0)
        {
            Player? wizard = __0.transform.parent != null ? __0.transform.parent.GetComponent<Player>() : null;
            if (wizard != null && wizard.playerID != InputCapture.LocalSlot) _friendTouches++;
        }

        private static int Prompts() => Resources.FindObjectsOfTypeAll<OverheadPrompt>().Length;

        // What stands there is the buyer's own business; the shelf is in the same place on both screens.
        private bool Unlock(int buyer, float now)
        {
            if (_slot != buyer)
            {
                Player wizard = Wizard(buyer)!;
                if (_isHost && _shelfAt == null && Shelves().Length > 0) _shelfAt = Shelves()[0].promptTrigger.bounds.center;
                if (_isHost && _shelfAt != null && Due(now) && ((Vector2)wizard.transform.position - _shelfAt.Value).magnitude > Reach) Place(wizard, _shelfAt.Value);
                // A friend at a shelf leaves no button prompt behind, hidden or not. Without the fix: in OwnPrompts.cs, TouchPrefix, call
                // GetComponentInChildren<OverheadPrompt>() without "true": every touch then makes one more, and friend-leaves-no-prompts fails.
                if (_shelfSeen != StepName) { _shelfSeen = StepName; _promptsBefore = Prompts(); _friendTouches = 0; }
                if (_user.Read() != StepName) return false;
                if (!Held(true, 3f, now)) return false;
                if (_ownDone) return true;
                int more = Prompts() - _promptsBefore;
                _host.None("friend-leaves-no-prompts", Mathf.Max(0, more - SparePrompts), _friendTouches, $"touches of the friend left a prompt too many ({more} more in all)");
                if (Player.platWallet.balance != _platinum) Wrong("the other player's purchase cost gems here");
                if (ArcanaNow() != _unlocked) Wrong("the other player's purchase changed this save");
                Covered("ArcanaShelf", buyer, "own gems, own save");
                return true;
            }
            if (Player.platWallet.balance == _platinum)
            {
                SkillStoreItem? shelf = Shelves().FirstOrDefault();
                if (shelf != null)
                {
                    _price = shelf.Cost;
                    BuyFrom(shelf, buyer, now);
                }
                else if (now - _stepStart > OnShelfSec) { Wrong("nothing to buy for this save"); return true; }
                return false;
            }
            if (!Held(ArcanaNow() > _unlocked, 1f, now)) return false;
            if (_ownDone) return true;
            if (_platinum - Player.platWallet.balance != _price) Wrong($"it cost {_platinum - Player.platWallet.balance}, the price was {_price}");
            if (ArcanaNow() != _unlocked + 1) Wrong($"{ArcanaNow() - _unlocked} arcana for one price");
            _user.Write(StepName);
            // The host is told so by its own purchase; the guest's shows in the host's step above.
            Covered("ArcanaShelf", buyer, "one arcana for " + _price);
            return true;
        }
    }
}
#endif
