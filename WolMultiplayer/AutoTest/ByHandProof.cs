#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;
using Object = UnityEngine.Object;

namespace WolMultiplayer.AutoTest
{
    // by-hand (2 instances): what a player does with the buttons, from the press to the result, as host and as guest, in
    // co-op and versus. No scripted input: simulated devices press (SimulatedHands), so nothing on the way is left out.
    // The host has the controller and the guest keyboard and mouse; from "cast-swapped" on it is the other way round.
    //   co-op    the host joins at the panel; portals; all six arcana slots with the dash and a charged signature; map;
    //            mark, expression and wheel; a relic in the shop and one on the floor; the circle of the guardian,
    //            exit portal and summary; banker, doctor and a chest on the floor of each; the guest drops out and comes back, gets nothing more from the doctor, calls the guardian, and the
    //            exit leads to a boss; his speech, which the host ends while the guest reads on, and the one of another boss,
    //            which the guest has read first; the run is lost twice:
    //            Confirm for a new one, Cancel for the title screen
    //   versus   door, a round after the other in which both strike, another match (Confirm), back to the lobby (Cancel)
    // Every step counts: one that is late or wrong makes the run a FAIL. "needed: false" only means that the steps after it can do
    // without it, so the run goes on and tells about them too. None may pass without having done what it is there for.
    // Helped along: wizards are put near things and are not hurt, gold, the fifth and sixth arcana and the full meter are
    // given, floors are loaded until one has the person and a chest, guardians and losers fall on command. The title menu is
    // confirmed by a call; menus-devices and menus-hub do that and the lobby by hand.
    [Scenario("by-hand")]
    internal sealed class ByHandProof : EndingRun
    {
        private const int Guest = 1;
        private const int Signature = 3;
        private const int Gold = 1000, ForBanker = 300;
        private const float BesidePortal = 4f, OffPortal = 2.5f;
        private const float EnemyFree = 12f; // no person talks with an enemy near
        private const float MapTurnSec = 5f;
        private const float NoChestSec = 4f;
        private const int WheelRight = 2;
        private static readonly Vector2 BelowARelic = new Vector2(0f, -0.5f);
        private const float ReadSec = 2f, ReadLongSec = 8f; // the host, before it goes on
        private static readonly int[] AllSlots = { 0, 1, 2, 4, 5, Signature }, BasicAndDash = { 0, 1 }, Basic = { 0 };
        private static readonly string[] Extra = { "UseEarthAxe", "UseIceChakram" }; // slots 4 and 5
        private static readonly string Relic = DoctorVial.staticID, OtherRelic = CritHealChanceUp.staticID,
            HostsRelic = CritDamageUp.staticID; // not the guest's: if that one is still there, nobody can tell them apart

        private readonly F4HostBootstrapper _startVersus;
        private readonly HashSet<int>[] _cast = { new HashSet<int>(), new HashSet<int>() }; // on this screen, by wizard
        private string _wanted = "";
        private int _relics, _platinum, _marks, _emotes;
        private TreasureChest? _chest;

        public ByHandProof(IScenarioHost host) : base(host, "by-hand", players: 2, totalLimitSec: 960f, byHand: true)
        {
            _startVersus = Bootstrap("versus-lobby", menuIndex: 2);
            Steps = new[]
            {
                new Step("join", 100f, Join),
                new Step("start", 80f, now => InOwnRoom(_start, now)),
                new Step("to-hub", 45f, now => TakePortal(HubScene, 0, now) && Arrived(HubScene)),
                new Step("run-start", 50f, now => StartRun(Guest, now)),
                new Step("cast", 60f, now => Cast(AllSlots, now), needed: false),
                new Step("map", 25f, Map, needed: false),
                new Step("pings", 25f, Pings, needed: false),
                new Step("buy-guest", 30f, now => Buy(Guest, now), needed: false),
                new Step("buy-host", 30f, now => Buy(0, now), needed: false),
                new Step("relic-guest", 25f, now => PickUp(Relic, Guest, now), needed: false),
                new Step("relic-host", 25f, now => PickUp(HostsRelic, 0, now), needed: false),
                new Step("guardian-host", 50f, now => Guardian(now, 0, 3f, bots: false)),
                new Step("exit-guest", 50f, now => LeaveFloor(now, Guest) && ArrivedOnFloor()),
                new Step("cast-swapped", 60f, now => Cast(AllSlots, now), needed: false),
                // The guest's Interact is the button of its first arcana now. The recordings must show no blow.
                new Step("relic-guest-swapped", 25f, now => PickUp(OtherRelic, Guest, now), needed: false),
                new Step("banker-floor", 200f, now => FloorOf(typeof(BankerNpc), "Banker", now)),
                new Step("chest-host", 30f, now => OpenChest(0, now), needed: false),
                new Step("banker-host", 60f, Banker, needed: false),
                new Step("doctor-floor", 200f, now => FloorOf(typeof(DoctorNpc), "Doctor", now)),
                new Step("chest-guest", 30f, now => OpenChest(Guest, now), needed: false),
                new Step("doctor-guest", 60f, Doctor, needed: false),
                new Step("drop-and-return", 90f, DropAndReturn),
                new Step("doctor-again", 45f, DoctorAgain, needed: false),
                new Step("from-doctor", 20f, FromDoctor, needed: false),
                new Step("after-return", 30f, now => Cast(BasicAndDash, now), needed: false),
                new Step("guardian-guest", 50f, now => Guardian(now, Guest, 3f, bots: false)),
                // Every floor loaded for a person counts, so this is the last one before the boss.
                new Step("exit-host", 50f, now => LeaveFloor(now, 0) && ArrivedAtBoss()),
                new Step("boss-speech", 75f, now => BossSpeech(0, now), needed: false),
                new Step("boss-speech-guest", 75f, now => BossSpeech(Guest, now), needed: false),
                new Step("run-over", 30f, RunOver),
                new Step("confirm", 60f, Confirm),
                new Step("to-hub-again", 45f, now => TakePortal(HubScene, Guest, now) && Arrived(HubScene)),
                new Step("second-run", 50f, now => StartRun(0, now)),
                new Step("run-over-again", 30f, RunOver),
                new Step("cancel", 40f, Cancel),
                new Step("versus-lobby", 60f, VersusLobby),
                new Step("versus-door", 45f, now => TakePortal(ArenaScene, 0, now) && Arrived(ArenaScene)),
                new Step("versus-match", 110f, now => Match(Guest, now)),
                new Step("versus-rematch", 40f, Rematch),
                new Step("versus-match-2", 110f, now => Match(0, now)),
                new Step("versus-cancel", 50f, BackToLobby),
                new Step("leave", 25f, Leave),
            };
        }

        protected override bool MayBeOffline => base.MayBeOffline || StepName == "drop-and-return";

        protected override bool TalksItself => StepName.StartsWith("boss-speech");

        protected override void StepBegins()
        {
            DebugMenu.godModeOn = !StepName.StartsWith("boss-speech"); // on: no speech
            if (StepName == "cast-swapped") _swapHands = true;
            foreach (var slots in _cast) slots.Clear();
            _wanted = "";
            _chest = null;
            ExitPortalSync.LongestLook = 0f;
            _relics = Wizard(Guest)?.inventory != null ? Wizard(Guest)!.inventory.itemDict.Count : 0;
            _platinum = Player.platWallet != null ? Player.platWallet.balance : 0;
            _marks = PingEmote.DebugMarksFrom[1 - _slot];
            _emotes = PingEmote.DebugEmotesFrom[1 - _slot];
        }

        protected override void CleanUp() => UnityKeys.Set(KeyCode.T, false);

        // Which arcana each wizard uses here. A signature counts when it was the charged one.
        protected override void EveryFrame()
        {
            for (int slot = 0; slot < Players; slot++)
            {
                Player? p = Wizard(slot);
                if (p == null || p.fsm == null || p.assignedSkills == null || !(p.fsm.currentState is Player.SkillState skill)) continue;
                int at = Array.IndexOf(p.assignedSkills, skill);
                if (at >= 0 && (at != Signature || skill.isUltimate)) _cast[slot].Add(at);
            }
        }

        private static bool Stands(Player p) => p.fsm.currentStateName == "Idle" || p.fsm.currentStateName == "Run";

        // -- The run ----------------------------------------------------------------------------------------

        private bool StartRun(int walker, float now)
        {
            if (_isHost && Once(now, 0f)) GameController.NextLevelName = "Ice";
            TakePortal(string.Empty, walker, now);
            return ArrivedOnFloor();
        }

        // Presses the next button this wizard has not cast with yet, once the arcana is ready.
        private void PressNext(int[] slots)
        {
            Player own = Wizard(_slot)!;
            int next = slots.FirstOrDefault(i => !_cast[_slot].Contains(i));
            if (_cast[_slot].IsSupersetOf(slots) || !Stands(own) || own.assignedSkills[next] == null || !own.assignedSkills[next].IsReady()) return;
            if (next != Signature || own.overdriveReady) _tap = "Skill" + next;
        }

        // Both cast at the same time, and each screen must see all of it.
        private bool Cast(int[] slots, float now)
        {
            KeepPartyUnhurt();
            if (!Ready) return false;
            if (slots == AllSlots && Once(now, 0.5f))
            {
                Player own = Wizard(_slot)!;
                for (int i = 0; i < Extra.Length; i++) own.AssignSkillSlot(4 + i, Extra[i], false, false);
                own.lowerHUD.cooldownUI.RefreshEntries();
            }
            if (now - _stepStart > 2f) PressNext(slots);
            if (_isHost && slots == AllSlots)
                for (int slot = 0; slot < Players; slot++) // the meter is the host's to give
                    if (_cast[slot].Count == slots.Length - 1 && !_cast[slot].Contains(Signature) && !Wizard(slot)!.overdriveReady) Wizard(slot)!.OverdriveProgress = 100f;
            bool all = _cast.All(done => done.IsSupersetOf(slots));
            _report = all ? "all of both" : "cast: " + string.Join(" and ", _cast.Select(done => string.Join(",", done.OrderBy(i => i).Select(i => i.ToString()).ToArray())).ToArray());
            return Held(all, 1f, now);
        }

        // One after the other opens the map and closes it. It is the own screen's only.
        private bool Map(float now)
        {
            KeepPartyUnhurt();
            bool open = GameController.minimapFullscreen.IsActive;
            if (now - _stepStart < 1f + MapTurnSec * _slot)
            {
                if (open) Wrong("the friend's button opened the map here");
                return false;
            }
            if (open && !_seen)
            {
                _seen = true;
                _seenAt = now;
            }
            if (!_seen || (open && now - _seenAt > 1.5f)) _tap = "Map";
            return _seen && !open && now - _stepStart > 1f + MapTurnSec * Players;
        }

        // T for a mark, 1 for an expression, T held and the mouse to the right for another one.
        private bool Pings(float now)
        {
            KeepPartyUnhurt();
            float t = now - _stepStart;
            Vector2 middle = new Vector2(Screen.width, Screen.height) / 2f;
            SimulatedMouse.MoveTo(t < 5f ? middle : middle + Screen.height * 0.1f * Vector2.right);
            UnityKeys.Set(KeyCode.T, (t > 1f && t < 1.1f) || (t > 4f && t < 5.5f));
            UnityKeys.Set(KeyCode.Alpha1, t > 2.5f && t < 2.6f);
            if (t > 5f && t < 5.5f && PingEmote.WheelOpen && PingEmote.WheelChoice == WheelRight) _seen = true;
            int marks = PingEmote.DebugMarksFrom[1 - _slot] - _marks, emotes = PingEmote.DebugEmotesFrom[1 - _slot] - _emotes;
            if (PingEmote.Emotes[1 - _slot].Kind == WheelRight && emotes == 2) _seenToo = true;
            if (t < 8f) return false;
            if (_ownDone) return true;
            _report = $"marks {marks}, expressions {emotes}";
            if (!_seen) Wrong("the wheel did not open or follow the mouse");
            if (marks != 1 || emotes != 2 || !_seenToo) Wrong("not what the friend sent");
            return true;
        }

        private bool Buy(int buyer, float now)
        {
            KeepPartyUnhurt();
            if (!Ready) return false;
            if (Once(now, 1f)) Player.goldWallet.balance = Gold;
            if (!_acted) return false;
            if (_wanted == "")
            {
                ItemStoreItem? first = RelicForSale(buyer, Gold);
                if (first == null) { _report = "no relic for sale on this floor"; return false; }
                _wanted = first.ID;
            }
            _report = $"{_wanted}, gold {Player.goldWallet.balance}";
            if (CarriedAs(Wizard(buyer)!, _wanted) != "") return Held(Player.goldWallet.balance < Gold, 1.5f, now);
            ItemStoreItem? shelf = SceneThings.All<StoreItem>().OfType<ItemStoreItem>().FirstOrDefault(s => s.ID == _wanted && s.promptTrigger != null);
            if (AllChose(_wanted) && shelf != null) BuyFrom(shelf, buyer, now);
            return false;
        }

        private bool PickUp(string relic, int picker, float now)
        {
            KeepPartyUnhurt();
            if (!Ready) return false;
            if (_isHost && Once(now, 1f))
            {
                // The game throws a relic up to 2.5 to each side and takes the dark behind a wall for free floor: one dropped beside
                // a wall lay there, where nobody can go (2026-12-28_06-30-47).
                Vector2 from = Wizard(picker)!.transform.position;
                Vector2? spot = OpenFloor(from);
                if (spot == null) Wrong($"no open floor to drop a relic on near {from}");
                else
                {
                    Place(Wizard(picker)!, spot.Value);
                    LootManager.DropItem(spot.Value, 1, relic, false, 0f);
                }
            }
            ItemDrop? drop = SceneThings.All<ItemDrop>().FirstOrDefault(d => d.itemID == relic);
            if (drop != null)
            {
                _seen = true;
                if (!drop.requireInteract) Wrong("it needs no press");
                // Within reach of a portal is not yet within reach of a relic, which must touch the wizard: its circle of 0.6
                // the feet, or the body above them. From here it does wherever the wizard stops.
                if (now - _stepStart > 3f) WalkAndInteract((Vector2)drop.transform.position + BelowARelic, picker, now);
            }
            return Held(_seen && drop == null && Wizard(picker)!.inventory.ContainsItem(relic), 1f, now);
        }

        // The nearest place that can be reached in a straight line and has free floor all around.
        private static Vector2? OpenFloor(Vector2 from)
        {
            const int Reach = 12; // steps of 1
            const float ThrownTo = 2.6f;
            int blocks = ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit;
            bool Free(Vector2 at, Vector2 way) => Physics2D.CircleCast(at, 0.5f, way, way.magnitude, blocks).collider == null;
            var steps = Enumerable.Range(-Reach, 2 * Reach + 1).ToArray();
            var ways = Enumerable.Range(0, 9).Select(i => ThrownTo * new Vector2(i % 3 - 1, i / 3 - 1)).Where(way => way != Vector2.zero).ToArray();
            foreach (Vector2 step in steps.SelectMany(x => steps.Select(y => new Vector2(x, y))).OrderBy(step => step.sqrMagnitude))
            {
                // The wizard may touch the wall that it stands at, so the line to it is a thin one.
                bool reached = step == Vector2.zero || Physics2D.Raycast(from, step, step.magnitude, blocks).collider == null;
                if (reached && ways.All(way => Free(from + step, way))) return from + step;
            }
            return null;
        }

        // Struck with the first arcana until it opens. On the floors of the banker and the doctor, which are chosen to have one:
        // three of five runs had none on the floors before them, and passed without having opened any.
        private bool OpenChest(int opener, float now)
        {
            KeepPartyUnhurt();
            if (!Ready) return false;
            if (!_acted)
            {
                _chest = PlaythroughProof.ClosedChests().FirstOrDefault();
                if (_chest == null && !Held(true, NoChestSec, now)) return false;
                _acted = true;
                if (_chest == null) Wrong("this floor has no chest");
                else _wanted = ((Vector2)_chest.transform.position).ToString();
            }
            _report = _wanted == "" ? "no chest" : "chest at " + _wanted;
            if (_chest != null && !_chest.destroyed)
            {
                Vector2 at = _chest.transform.position;
                if (_isHost && ((Vector2)Wizard(opener)!.transform.position - at).magnitude > StepAside && Due(now))
                    Place(Wizard(opener)!, PlaythroughProof.FreeAround(at + 2.5f * Vector2.down)[0]);
                if (_slot == opener && now - _stepStart > 2f)
                {
                    _goal = at;
                    _strikes = true;
                    _tap = "Skill0";
                }
                return false;
            }
            return Held(true, 1.5f, now);
        }

        // -- People -----------------------------------------------------------------------------------------

        private bool FloorOf(Type person, string name, float now)
        {
            if (_isHost) RoomNpcsProof.ForceRoom(name);
            return FloorWith(Person(person) != null && PlaythroughProof.ClosedChests().Count > 0, now) && SameFloor("", now);
        }

        private void ClearAround(Type person)
        {
            Npc? npc = Person(person);
            if (!_isHost || npc == null) return;
            foreach (var enemy in SoakSession.LivingEnemies().ToList())
                if (Vector2.Distance(enemy.transform.position, npc.transform.position) < EnemyFree) enemy.health.TakeDamage(Lethal());
        }

        // He gives platinum for all the gold.
        private bool Banker(float now)
        {
            KeepPartyUnhurt();
            ClearAround(typeof(BankerNpc));
            if (Once(now, 0.5f)) Player.goldWallet.balance = ForBanker;
            if (!_acted) return false;
            bool over = Talk(typeof(BankerNpc), 0, now);
            _report = "gold " + Player.goldWallet.balance;
            if (!Held(over && Player.goldWallet.balance == 0, 1.5f, now)) return false;
            if (_isHost && !_ownDone && Player.platWallet.balance <= _platinum) Wrong("no platinum");
            return true;
        }

        // He gives a relic for an arcana.
        private bool Doctor(float now)
        {
            KeepPartyUnhurt();
            ClearAround(typeof(DoctorNpc));
            bool over = Talk(typeof(DoctorNpc), Guest, now);
            _report = Relics(Wizard(Guest)!);
            if (!Held(over && Wizard(Guest)!.inventory.itemDict.Count > _relics, 1.5f, now)) return false;
            FollowsAtOnce(); // the host may have stood where the portal opened
            return true;
        }

        // On the screen of a player who has come back he is a new one. He must not take a second arcana, for which the
        // host gives nothing.
        private bool DoctorAgain(float now)
        {
            KeepPartyUnhurt();
            ClearAround(typeof(DoctorNpc));
            if (!Ready || RunRestore.Waiting) return false;
            if (Once(now, 1f)) _wanted = Carried();
            if (!_acted) return false;
            bool over = Talk(typeof(DoctorNpc), Guest, now);
            _report = Carried();
            if (!Held(over && now - _stepStart > 8f, 1.5f, now)) return false;
            if (Carried() != _wanted) Wrong("the doctor dealt again; before: " + _wanted);
            return true;
        }

        private static string Carried() => ScenarioGates.LoadoutOf(Wizard(Guest)!) + " " + Relics(Wizard(Guest)!);

        // The first arcana and Interact are the same button on a controller: beside a person it begins a talk. Both go to the
        // start of the floor, but not onto the portal that stands there once somebody was at the doctor's: it leads back to him.
        private bool FromDoctor(float now)
        {
            KeepPartyUnhurt();
            if (!Ready) return false;
            Vector2 start = Level.startPosition;
            if (_isHost && Once(now, 0.5f))
            {
                Portal[] portals = SceneThings.All<Portal>();
                List<Vector2> free = Globals.Vector2DirectionalArray.SelectMany(way => PlaythroughProof.FreeAround(start + BesidePortal * way))
                    .Where(spot => portals.All(portal => Vector2.Distance(portal.transform.position, spot) > OffPortal)).ToList();
                if (free.Count == 0) { Wrong("no place at the start of the floor away from its portal"); return true; }
                for (int slot = 0; slot < Players; slot++) Place(Wizard(slot)!, free[slot % free.Count]);
            }
            return Held(AllWizards(p => Vector2.Distance(p.transform.position, start) < EnemyFree
                && SceneThings.All<Npc>().All(npc => Vector2.Distance(npc.transform.position, p.transform.position) > npc.maxPlayerRange + 1f)), 1f, now);
        }

        // -- Coming back, and the end of a run --------------------------------------------------------------

        private bool DropAndReturn(float now)
        {
            KeepPartyUnhurt();
            return DropAndReconnect(now, Guest) && Ready && OnFloor && (_slot != Guest || _loads > _loadsBefore) && Held(true, 3f, now);
        }

        // The slow one is still reading when the other is through. When the host is, the fight begins for both, not before.
        // The first boss is where the exit portal led to, the second one is loaded.
        private bool BossSpeech(int first, float now)
        {
            KeepPartyUnhurt();
            if (first == Guest)
            {
                if (_isHost && Once(now, 1f)) GameController.LoadLevel(SceneName == "IceBossLevel" ? "EarthBossLevel" : "IceBossLevel");
                if (!ArrivedAtBoss()) return false;
            }
            var room = SceneThings.All<BossRoomEventHandler>().FirstOrDefault();
            if (room == null || !Ready) return false;
            if (GameUI.dialogManager.IsActive)
            {
                if (!_seen) _seenAt = now;
                _seen = true;
                if (_isHost ? now - _seenAt > (first == 0 ? ReadSec : ReadLongSec) : first == Guest) _tap = "Confirm";
                return false;
            }
            if (!_seen)
            {
                if (room.GetComponent<Collider2D>().enabled) WalkIntoBossRoom(room);
                // Keys know eight directions and would lead along the middle: first to the side, then in.
                Vector2 at = Wizard(_slot)!.transform.position;
                if (_goal is Vector2 to && Mathf.Abs(to.x - at.x) > Reach) _goal = new Vector2(to.x, at.y);
                return false;
            }
            if (!_isHost && first == Guest && now - _seenAt < ReadLongSec - 2f && !Paused(Wizard(_slot)!)) Wrong("free before the host is through");
            return Held(FightingBoss(room) != null && AllWizards(p => !Paused(p)), 1f, now);
        }

        private bool RunOver(float now)
        {
            if (_isHost && Once(now, 3f))
                for (int slot = 0; slot < Players; slot++) Fell(slot);
            return Held(Spectate.RunOver && AllWizards(p => p.IsDead) && SummaryStands(), 1f, now);
        }

        // The guest says it is ready, which moves nobody; the host then goes on.
        private bool Confirm(float now)
        {
            if (_loads == _loadsBefore)
            {
                if (LoadingScreen.loading) return false;
                if (RunOverWait.Waiting) _seen = true;
                if (_isHost ? now - _stepStart > 5f : !_seen && now - _stepStart > 1f) _tap = "Confirm";
                return false;
            }
            if (!_isHost && !_seen) Wrong("the guest's Confirm did nothing");
            HostJoinsAgain(_start, now);
            return Held(!_stopped && SceneName == RoomScene && Ready, 2f, now);
        }

        private bool Cancel(float now)
        {
            if (_isHost && SceneName != TitleScene && !LoadingScreen.loading && now - _stepStart > 2f) _tap = "Cancel";
            bool together = _isHost ? NetManager.PeerSlotCount == Players - 1 : NetManager.IsConnected;
            return Held(SceneName == TitleScene && !LoadingScreen.loading && together, 2f, now);
        }

        // -- Versus -----------------------------------------------------------------------------------------

        private bool VersusLobby(float now)
        {
            if (_startVersus.Pump(now) == F4HostBootstrapper.Status.Failed) { End(); return false; }
            return Held(SceneName == LobbyScene && Ready, 2f, now);
        }

        // In every round both must be able to strike before the host fells the loser.
        private bool Match(int winner, float now)
        {
            int[] wins = Arena.Wins();
            if (PvpMatchEnd.PromptActive())
            {
                _report = "score " + Score;
                if (!_ownDone && (wins.Length != Players || wins[winner] < 2 || wins[1 - winner] != 0)) Wrong("a wrong score");
                return true;
            }
            HostJoinsAgain(_startVersus, now);
            if (_ownDone || _stopped) return _ownDone;
            if (!Arena.RoundRunning) { _seenAt = -1f; return false; }
            if (_seenAt < 0f)
            {
                if (!Arena.RoundFresh(Enumerable.Range(0, Players))) return false;
                _seenAt = now;
                foreach (var slots in _cast) slots.Clear();
            }
            _report = $"round at {Score}, struck: host {_cast[0].Contains(0)}, guest {_cast[Guest].Contains(0)}";
            if (now - _seenAt > 1f && !Dead(_slot)) PressNext(Basic);
            Player? loser = Wizard(1 - winner);
            if (_isHost && now - _seenAt > 3f && _cast.All(slots => slots.Contains(0)) && loser != null && !loser.IsDead && Due(now)) loser.health.TakeDamage(Lethal());
            return false;
        }

        private bool Rematch(float now)
        {
            if (PvpMatchEnd.PromptActive())
            {
                if (_slot == Guest && now - _stepStart > 1f) _tap = "Confirm"; // the winner is asked
                return false;
            }
            HostJoinsAgain(_startVersus, now);
            return !_stopped && Arena.Wins().Length == Players && Arena.Wins().Sum() == 0;
        }

        private bool BackToLobby(float now)
        {
            if (_loads == _loadsBefore)
            {
                if (_isHost && PvpMatchEnd.PromptActive() && now - _stepStart > 1f) _tap = "Cancel";
                return false;
            }
            HostJoinsAgain(_startVersus, now);
            return Held(!_stopped && SceneName == LobbyScene && Ready, 2f, now);
        }
    }
}
#endif
