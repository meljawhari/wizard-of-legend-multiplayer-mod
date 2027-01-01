#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Three checks of last-moments (LastMomentsProof.cs says what they show and when they fail): wizards fall while something else goes on.
    internal sealed partial class LastMomentsProof
    {
        private const string Buying = "buys", Rings = "rings", Prepared = "ready";
        private const int Cost = 40, Little = 10, HealthLeft = 5; // 30 gold are missing, and that many health points are not there either
        private const float AfterSec = 0.1f;    // the other one, so that the host knows which press came first
        private const float ClockSec = 0.7f;    // until then the order has reached the guest
        private const float Side = 0.35f, NearIt = 0.3f, TapFor = 0.06f;
        private const float RollsSec = 0.3f;    // the shelf's own Start picks a relic at random; then it gets the one of the test
        private const float GetUpSec = 3f;      // the game takes the button only a moment after the fall
        private const float FallSettleSec = 2f;

        private static readonly string Sold = IgnorePits.staticID, PaysWithHealth = BuyWithHP.staticID, Ring = ResurrectRing.staticID;
        private static readonly AccessTools.FieldRef<ItemStoreItem, string> Goods = AccessTools.FieldRefAccess<ItemStoreItem, string>("itemID");
        private static readonly AccessTools.FieldRef<StoreItem, List<Player>> ServedAt = AccessTools.FieldRefAccess<StoreItem, List<Player>>("shoppers");

        // Every screen.
        private string _fall = "";
        private int _buyer;
        private Vector2 _shelfAt;
        private ItemStoreItem? _shelf;
        private bool _wasServed, _over, _pressedOnce, _isDown;
        private DateTime _pressAt = DateTime.MaxValue;
        private float _liftAt;
        private static int _portals;

        private static void PortalOpens() => _portals++;

        // Nobody walks through the door here, and the boss must not come. From the first order on: the news of a wizard that the host puts in the middle can be
        // here before the order that says so, and this screen then took it for one that the boss's room calls, with a portal (2026-12-28_19-10-55, 56.9 s).
        private Collider2D? _door;
        private void CloseDoor()
        {
            if (_door == null) _door = SceneThings.One<BossRoomEventHandler>()?.GetComponent<Collider2D>();
            if (_door != null) _door.enabled = false;
        }

        private void WatchFalls()
        {
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), "SpawnAllyPortal"), postfix: new HarmonyMethod(typeof(LastMomentsProof), nameof(PortalOpens)));
            InputCapture.SetScriptedProvider(PressOnce);
        }

        private static string Exact(float v) => v.ToString("R", CultureInfo.InvariantCulture);

        // True: the order was one of these.
        private bool ObeyFalls(string[] order, bool isNew)
        {
            switch (order[1])
            {
                case "arm":
                    if (isNew)
                    {
                        _fall = order[2];
                        _buyer = int.Parse(order[3]);
                        _shelfAt = new Vector2(float.Parse(order[4], CultureInfo.InvariantCulture), float.Parse(order[5], CultureInfo.InvariantCulture));
                        _wasServed = _over = _pressedOnce = false;
                        _pressAt = DateTime.MaxValue;
                    }
                    foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, false);
                    if (ArePrepared()) Answer(order, Prepared);
                    return true;
                case "shelf":
                    if (_shelf == null && !Test.IsHostRole) _shelf = NewShelf(); // it gets the host's goods by its place
                    if (_shelf == null || _shelf.ID != Sold || _shelf.Cost != Cost || Player.goldWallet.balance != Little) return true;
                    var served = ServedAt(_shelf);
                    if (!served.Contains(Wizard(0)) || !served.Contains(Wizard(Guest))) return true;
                    _wasServed = true;
                    Answer(order, Prepared);
                    return true;
                case "press": // <the host's moment> <the guest's>
                    if (isNew)
                    {
                        _portals = 0;
                        _pressedOnce = false;
                        _pressAt = new DateTime(long.Parse(order[2 + InputCapture.LocalSlot]), DateTimeKind.Utc);
                    }
                    _over |= Spectate.RunOver;
                    return true;
                case "seen":
                    Answer(order, TellFall());
                    return true;
                default:
                    return false;
            }
        }

        private bool ArePrepared()
        {
            for (int slot = 0; slot <= Guest; slot++)
            {
                var wizard = Wizard(slot);
                if (!IsFree(wizard) || wizard.health.deathProof.CurrentValue || Vector2.Distance(wizard.transform.position, StandsAt(slot)) > NearIt) return false;
                var relics = wizard.inventory;
                if (relics.ContainsItem(Sold) || relics.ContainsItem(PaysWithHealth) != (_fall == Buying && slot == _buyer) || relics.ContainsItem(Ring) != (_fall == Rings)) return false;
                if (_fall == Buying && slot == _buyer && wizard.health.CurrentHealthValue != HealthLeft) return false;
            }
            return true;
        }

        private Vector2 StandsAt(int slot) => _shelfAt + HostPlaces.FromShelf + (slot == 0 ? -Side : Side) * Vector2.right;

        private ItemStoreItem NewShelf() => UnityEngine.Object.Instantiate(ItemStoreItem.Prefab, _shelfAt, Quaternion.identity).GetComponent<ItemStoreItem>();

        private string TellFall()
        {
            string Who(Func<Player, bool> which) => string.Join("+", new[] { 0, Guest }.Where(slot => which(Wizard(slot))).Select(slot => slot.ToString()).ToArray());
            string text = $"dead {Who(w => w.IsDead)}, ring {Who(w => w.inventory.ContainsItem(Ring))}, over {_over}";
            return _fall == Buying ? $"{text}, relic {Who(w => w.inventory.ContainsItem(Sold))}, gold {Player.goldWallet.balance}, shelf {(_wasServed && _shelf == null ? "sold" : "stands")}"
                : $"{text}, portals {_portals}";
        }

        private InputState PressOnce()
        {
            var state = new InputState();
            string button = _fall == Rings ? "Confirm" : "Interact";
            if (_isDown)
            {
                _isDown = Time.unscaledTime < _liftAt;
                (_isDown ? state.HeldButtons : state.ReleasedButtons).Add(button);
                return state;
            }
            if (_pressedOnce || DateTime.UtcNow < _pressAt) return state;
            _pressedOnce = _isDown = true;
            _liftAt = Time.unscaledTime + TapFor;
            state.PressedButtons.Add(button);
            state.HeldButtons.Add(button);
            return state;
        }

        // -- Host --------------------------------------------------------------------------------

        private IEnumerator Falls(Vector2 middle)
        {
            yield return Within(LimitSec, () => !LivingEnemies().Any());
            Vector2 at = SpellSweepProof.OpenPlace(middle);
            for (int buyer = 0; buyer <= Guest; buyer++) yield return BuyerFalls(buyer, at);
            yield return BothFall(at);
        }

        private IEnumerator Prepare(string what, int buyer, Vector2 at)
        {
            foreach (var left in SceneThings.All<PickupItem>())
                if (left.gameObject.activeSelf) left.Disable(); // a coin would change the purse
            _shelfAt = at;
            for (int slot = 0; slot <= Guest; slot++)
            {
                MomentHooks.BringBack(slot);
                FoundRelic.Only(slot, what == Rings ? Ring : slot == buyer ? PaysWithHealth : "", Sold, PaysWithHealth, Ring);
                Vector2 place = StandsAt(slot);
                place = HostPlaces.Put(Wizard(slot), place);
                Wizard(slot).lastCheckpoint = place;
                Say.PlacedAt[slot] = place;
                Say.Placed[slot]++;
            }
            if (what == Buying) Wizard(buyer).health.CurrentHealthValue = HealthLeft;
            Order("arm", what, buyer.ToString(), Exact(at.x), Exact(at.y));
            yield return Within(LimitSec, () => HostSays(Prepared) && GuestSays() == Prepared);
        }

        private void PressAt(DateTime host, DateTime guest) => Order("press", host.Ticks.ToString(), guest.Ticks.ToString());

        private IEnumerator BuyerFalls(int buyer, Vector2 at)
        {
            yield return Prepare(Buying, buyer, at);
            _shelf = NewShelf();
            yield return Wait(RollsSec);
            if (_shelf != null)
            {
                Goods(_shelf) = Sold;
                _shelf.isOnSale = false;
                _shelf.costStat.Initialize(Cost, true);
            }
            Player.goldWallet.balance = Little;
            Order("shelf");
            yield return Within(LimitSec, () => HostSays(Prepared) && GuestSays() == Prepared);
            DateTime first = DateTime.UtcNow.AddSeconds(ClockSec), second = first.AddSeconds(AfterSec);
            PressAt(buyer == 0 ? first : second, buyer == 0 ? second : first);
            yield return Wait(ClockSec + FallSettleSec);
            yield return JudgeFall("buyer-falls-" + NameOf(buyer), $"dead {buyer}, ring , over False, relic {buyer}, gold 0, shelf sold");
            if (_shelf != null) UnityEngine.Object.Destroy(_shelf.gameObject);
        }

        private IEnumerator BothFall(Vector2 at)
        {
            yield return Prepare(Rings, Guest, at);
            bool fell = MomentHooks.Apply(MomentThing.Death, 0) & MomentHooks.Apply(MomentThing.Death, Guest);
            yield return Wait(GetUpSec);
            bool bothLay = Wizard(0).IsDead && Wizard(Guest).IsDead;
            DateTime first = DateTime.UtcNow.AddSeconds(ClockSec);
            PressAt(first, first.AddSeconds(AfterSec));
            yield return Within(LimitSec, () => !Wizard(0).IsDead && !Wizard(Guest).IsDead);
            yield return Wait(FallSettleSec);
            // The first one gets up where it lies. The second comes to it, through a portal.
            yield return JudgeFall("both-fall-with-rings", "dead , ring , over False, portals 1", fell && bothLay ? "" : "nothing was tested, not both lay there; ");
        }

        private IEnumerator JudgeFall(string check, string wanted, string untested = "")
        {
            Order("seen");
            yield return Within(LimitSec, () => HostSays(wanted) && GuestSays() == wanted, orNot: "the check compares both answers");
            string here = TellFall(), there = GuestSays();
            Check(check, untested == "" && here == wanted && there == wanted, $"{untested}{here} on the host, {there} on the guest" + (here == wanted && there == wanted ? "" : "; expected " + wanted));
        }
    }
}
#endif
