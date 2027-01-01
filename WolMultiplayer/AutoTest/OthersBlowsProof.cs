#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // chest-sync, first floor, after the chests have been looked at: what one guest strikes, as everybody else sees it.
    // Its wizard walks to the elemental chest and swings at it like a player, until a blow has counted on the host. Then it knocks a
    // barrel away that stands at the same place on every screen, with nothing in its way, with a blow that only its own screen has.
    // What fails here ends nothing: the other parts and floors still have their turn.
    // The third screen hears of both from the host only: its checks end in "-third" and need 3 instances.
    // Without the fixes: StruckSync.cs, OnDamageTaken without its prefix: a-guests-blows-here* fails when the copies landed other blows;
    // the news sent to the striking guest only: a-guests-blows-here-third fails. PropSync.cs, Describe with Vector2.zero in place of
    // _push: barrel-goes-off-there-third fails.
    internal sealed class OthersBlowsProof
    {
        internal const float LimitSec = 75f;       // the host waits so long; the steps of a guest take at most 4 + 20 + 1.5 + 15 + 10 s
        private const float OthersLookSec = 4f;    // the other guests still compare the host's own blow
        private const float SwingSec = 20f;
        private const float LastSwingSec = 1.5f;   // a blow that is on its way
        private const float BarrelSec = 15f;       // from the last step until it has gone off on the host and here
        private const float SameSec = 10f;
        private const float Push = 30f;            // slides about 3 units: 15 gave 1.6
        private const float LeastSlide = 1.5f, SamePlace = 1f;
        private const int Way = 6;                 // units that are free where it slides
        private const float BarrelFits = 0.45f;    // its radius is 0.44
        private const float FromOthers = 4.5f;     // from chests and wizards: the explosion reaches 2.25
        private const float FromGuest = 26f;       // a guest's word about what it broke counts up to 30 units away
        private const int Striker = 1;

        private enum Step { Look, Swing, Wait, Barrel, Same, Done }

        private readonly IScenarioHost _host;
        private readonly StageFile _file = new StageFile("chest-sync-blows");
        private ExplosiveBarrel? _barrel;
        private bool _made, _broke, _wentOff;
        private Vector2 _home, _last, _way;

        // Kept once found: a chest that the last element has opened is gone from the floor before it is judged.
        private TreasureChestElemental? _chest;
        private Vector2 _chestAt;
        private int _changesBefore;

        // guest
        private Step _step;
        private float _stepAt = -1f;
        private int _changesAtFirst;

        internal OthersBlowsProof(IScenarioHost host)
        {
            _host = host;
            if (host.IsHostRole) _file.Clear();
        }

        // Guest: the bot's wizard goes there and swings.
        internal Vector2? Target { get; private set; }

        private static string Name(string check) => NetManager.OwnSlot > Striker ? check + "-third" : check;

        // Every frame: where the barrel is, for as long as it is there.
        internal void Look()
        {
            if (_barrel == null || _wentOff) return;
            _last = _barrel.transform.position;
            _broke |= _barrel.fsm != null && _barrel.fsm.currentStateName == "Dead";
            _wentOff = _barrel.destroyed;
        }

        private bool HasGoneOff => _wentOff || _made && _broke && _barrel == null;

        private void MakeBarrel(Vector2 at, Vector2 way)
        {
            _way = way;
            var made = (GameObject)UnityEngine.Object.Instantiate(
                ChaosBundle.Get("Assets/Prefabs/Environment/Destructibles/ExplosiveBarrel.prefab"), at, Quaternion.identity);
            _barrel = made.GetComponent<ExplosiveBarrel>();
            _home = _last = at;
            _made = true;
        }

        // ---- host ----

        internal void Begin(TreasureChestElemental? chest, List<Vector2> chests)
        {
            _chest = chest;
            _changesBefore = StruckSync.StatChanges;
            Vector2 from = GameController.playerScripts[Striker].transform.position;
            var others = chests.ConvertAll(c => new KeyValuePair<float, float>(c.x, c.y));
            foreach (var wizard in GameController.playerScripts)
                if (wizard != null) others.Add(new KeyValuePair<float, float>(wizard.transform.position.x, wizard.transform.position.y));
            // The guest strikes the elemental chest before, and knocks the barrel from there.
            Vector2 near = chest == null ? from : (Vector2)chest.transform.position;
            if (LanePlace.Find(IsFree, near.x, near.y, FromGuest, Way, others, FromOthers, out var lane))
            {
                MakeBarrel(new Vector2(lane.X + 0.5f, lane.Y + 0.5f), new Vector2(lane.WayX, lane.WayY));
                _host.Note("barrel-made", $"at {_home}, {Vector2.Distance(_home, near):F0} units from {near}, to slide by {_way}");
            }
            else _host.Fail("barrel-place", $"nothing free within {FromGuest:F0} units of {near}");
        }

        // Floor, and nothing solid on it. Outside of the rooms there is nothing to touch either, but no floor.
        private static bool IsFree(int x, int y)
        {
            TileGrid tiles = Level.tileGrid;
            int row = -y - 1;
            if (tiles == null || row < 0 || row >= tiles.RowCount || x < 0 || x >= tiles.ColCount) return false;
            var middle = new Vector2(x + 0.5f, y + 0.5f);
            return Tile.CheckTerrainType(tiles[row, x], null) // null: floor
                && Physics2D.OverlapCircle(middle, BarrelFits, ChaosCollisions.layerPit) == null
                && Array.TrueForAll(Physics2D.OverlapCircleAll(middle, BarrelFits), c => c.isTrigger);
        }

        // Every frame while the guests strike.
        internal void HostTells()
        {
            if (_chest != null) _chestAt = _chest.transform.position;
            _file.Write(string.Format(CultureInfo.InvariantCulture, "{0:F2}|{1:F2}|{2}|{3}|{4:F2}|{5:F2}|{6}|{7:F2}|{8:F2}|{9:F0}|{10:F0}|{11}",
                _chestAt.x, _chestAt.y, SolvedHere, StruckSync.StatChanges, _home.x, _home.y, HasGoneOff ? 1 : 0, _last.x, _last.y, _way.x, _way.y,
                IsOpenHere ? 1 : 0));
        }

        // The object still knows both when the game has destroyed it. -1: there never was one here.
        private int SolvedHere => ReferenceEquals(_chest, null) ? -1 : StruckSync.SolvedOf(_chest);
        private bool IsOpenHere => !ReferenceEquals(_chest, null) && _chest.destroyed;

        // Once, when every guest has judged or the time is up.
        internal void HostJudges()
        {
            int blows = StruckSync.StatChanges - _changesBefore;
            Judge("a-guests-blows-count", blows > 0, $"{blows} changes by the blows of slot {Striker}");
            if (!_made) return; // that has failed already
            float slid = Vector2.Distance(_home, _last);
            Judge("barrel-slides", HasGoneOff && slid >= LeastSlide, $"{slid:F1} units from {_home}, gone off here: {HasGoneOff}");
        }

        // ---- guest ----

        private struct Told
        {
            public Vector2 Chest, Home, GoneAt, Way; // Way 0: the host found no place for a barrel
            public int Solved, Changes;
            public bool Gone, Open; // the barrel; the chest
        }

        private bool Read(out Told told)
        {
            told = default(Told);
            string[] part = _file.Read().Split('|');
            if (part.Length != 12) return false;
            float Number(int i) => float.Parse(part[i], CultureInfo.InvariantCulture);
            told = new Told
            {
                Chest = new Vector2(Number(0), Number(1)), Solved = (int)Number(2), Changes = (int)Number(3),
                Home = new Vector2(Number(4), Number(5)), Gone = part[6] == "1", GoneAt = new Vector2(Number(7), Number(8)),
                Way = new Vector2(Number(9), Number(10)), Open = part[11] == "1"
            };
            return true;
        }

        private void Go(Step step, float now)
        {
            _step = step;
            _stepAt = now;
            Target = null;
        }

        // Every frame. True once this guest has judged everything.
        internal bool GuestDone(float now)
        {
            if (_step == Step.Done) return true;
            if (_stepAt < 0f) _stepAt = now;
            float waited = now - _stepAt;
            if (!Read(out var told))
            {
                if (waited <= LimitSec) return false;
                _host.Fail(Name("a-guests-blows-here"), "the host said nothing");
                Go(Step.Done, now);
                return true;
            }
            bool strikes = NetManager.OwnSlot == Striker, barrel = told.Way != Vector2.zero;
            if (ReferenceEquals(_chest, null) && told.Solved >= 0)
                _chest = Array.Find(SceneThings.All<TreasureChestElemental>(),
                    c => Vector2.Distance(c.transform.position, told.Chest) < 0.5f);
            if (barrel && !_made) MakeBarrel(told.Home, told.Way);
            float strikesFor = strikes ? 0f : SwingSec + LastSwingSec;
            switch (_step)
            {
                case Step.Look:
                    if (waited < OthersLookSec) break;
                    _changesAtFirst = told.Changes;
                    Go(strikes ? Step.Swing : Step.Barrel, now);
                    break;
                case Step.Swing:
                    if (told.Solved < 0) { Go(Step.Wait, now); break; } // the host has no such chest
                    Target = told.Chest;
                    if (told.Changes == _changesAtFirst && waited <= SwingSec) break;
                    _host.Note("swings", $"{told.Changes - _changesAtFirst} changes on the host after {waited:F1} s");
                    Go(Step.Wait, now);
                    break;
                case Step.Wait:
                    if (waited < LastSwingSec) break;
                    if (barrel) Knock();
                    Go(Step.Barrel, now);
                    break;
                case Step.Barrel:
                    if (!barrel)
                    {
                        if (waited > strikesFor) Go(Step.Same, now);
                        break;
                    }
                    if (!(told.Gone && HasGoneOff) && waited <= BarrelSec + strikesFor) break;
                    float off = Vector2.Distance(_last, told.GoneAt);
                    Judge(Name("barrel-goes-off-there"), told.Gone && HasGoneOff && off <= SamePlace,
                        $"at {_last}, on the host at {told.GoneAt}, {off:F1} units apart; it stood at {_home}; gone off here: {HasGoneOff}, there: {told.Gone}");
                    Go(Step.Same, now);
                    break;
                case Step.Same:
                    int solved = SolvedHere;
                    bool same = solved >= 0 && solved == told.Solved && IsOpenHere == told.Open && StruckSync.StatChanges == told.Changes;
                    if (!same && waited <= SameSec) break;
                    Judge(Name("a-guests-blows-here"), same,
                        $"{StruckSync.StatChanges} changes shown, {told.Changes} told; {solved} elements solved, {told.Solved} on the host; " +
                        $"open here: {IsOpenHere}, there: {told.Open}");
                    Go(Step.Done, now);
                    break;
            }
            return _step == Step.Done;
        }

        private void Knock()
        {
            var own = GameController.playerScripts[NetManager.OwnSlot];
            bool broke = _barrel != null && _barrel.health.TakeDamage(new AttackInfo
            {
                entity = own, skillCategory = own.skillCategory, skillID = "Test", damage = 9999,
                canHitStun = true, knockbackVector = Push * _way
            }, own, true);
            _host.Note("barrel-knocked", $"at {_home}, broke: {broke}");
        }

        private void Judge(string check, bool good, string seen)
        {
            if (good) _host.Pass(check, seen);
            else _host.Fail(check, seen);
        }
    }
}
#endif
