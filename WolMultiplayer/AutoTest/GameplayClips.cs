#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // No test: it makes the pictures of docs/gameplay.gif (tools/GifMaker), so it is in no suite (coverage/not-synced.tsv).
    //
    // gameplay-coop     four friends run to enemies of a floor and fight them; one that has fallen gets up by the souls of slain enemies; a boss
    // gameplay-versus   four in the arena, then the end of a round
    // gameplay-duel     two in the arena
    //
    // What is seen is the mod as players have it: every wizard is played by its own game, by scripted input, and nothing is drawn that a player would not see (DebugMarkers.Hidden).
    // The host sets the scene before the camera runs: places, names, outfits, hands and full signature meters.
    // Two screens write themselves down, a picture every 0.06 s, for a GIF counts in hundredths: recordings_<role>/clip-<name>-s<slot>-<number>-<ms>.png in the folder of the run.
    [Scenario("gameplay-coop", 0)]
    [Scenario("gameplay-versus", 1)]
    [Scenario("gameplay-duel", 2)]
    internal sealed class GameplayClips : SoakSession
    {
        private sealed class Clip
        {
            internal string Name = "";
            internal string[] Names = new string[0], Outfits = new string[0], Hands = new string[0], Plays = new string[0];
        }

        // No "Pride": whoever wears it falls by the first blow.
        // A hand: basic, dash, four others, and the button of the signature. A play: button:seconds held@distance, over and over; who stands further off goes there first.
        private static readonly Clip Floor = new Clip
        {
            Name = "floor",
            Names = new[] { "Emberlynx", "MossyGoblin", "Zapdoodle", "TofuKnight" },
            Outfits = new[] { "Hope", "Vigor", "Awe", "Pace" },
            Hands = new[]
            {
                "FlameStrikeBasic,FireDash,UseDragonBreath,UseFlameBuster,UseFireBeam,UseBlazingBlitz,2",
                "EarthSpikeBasic,EarthDash,UseEarthCascade,UseDragonStomp,UseSpikeRing,UseThrowBoulder,2",
                "ShockTouchBasic,ThunderDash,UseShockNova,ShootBallLightning,UseThunderDrop,UseShockVolley,4",
                "WindSlashBasic,AirChannelDash,SummonTornado,UseWindSlam,UseSonicBoom,UseSlicingBarrage,2",
            },
            Plays = new[] { "1@9 2@6 0:0.7@2 3@4 5@5", "1@9 2@5 0:0.7@3 3@2.5 5@6", "4@5 1@4 0:0.6@1.8 2@3 3@6", "1@8 2@5 0:0.7@2 4@6 3@4" },
        };

        private static readonly Clip Ghost = new Clip
        {
            Name = "ghost",
            Names = new[] { "BonkWizard", "WispyBean", "OopsAllCrits", "NapQueen" },
            Outfits = new[] { "Tempo", "Grit", "Pink", "Patience" },
            Hands = new[]
            {
                "WaterArcBasic,WaterDash,UseAquaBeam,UseFrostFan,SummonIceWave,UseWhirlpool,4",
                "FlameStrikeBasic,FireDash,SummonMeteorStrike,UseFlameBuster,ShootFireArc,UseFireBlast,2",
                "ShockTouchBasic,ThunderDash,UseShockNova,ShootBallLightning,UseThunderDrop,UseShockVolley,4",
                "UseChaosBasic,ChaosDash,UseChaosBeam,UseChaosWeapons,UseChaosBall,UseChaosLunge,3",
            },
            Plays = new[] { "3@4 0:0.7@2.2 4@5 1@4", "2@6 0:0.7@2 3@4 1@4", "4@5 0:0.6@1.8 2@3 1@4", "3@4 0:0.7@2.2 2@6 1@4" },
        };

        private static readonly Clip BossFight = new Clip
        {
            Name = "boss",
            Names = new[] { "PixelOtter", "HexMuffin", "Noodlebane", "SnowWaffle" },
            Outfits = new[] { "Patience", "Fury", "Venture", "Switch" },
            Hands = new[]
            {
                "AquaCrestBasic,IceDash,UseAquaBeam,SummonIceWave,UseFrostFan,UseIceChakram,3",
                "UseChaosBasic,ChaosDash,UseChaosBeam,UseChaosWeapons,UseChaosBall,UseChaosSwordStorm,2",
                "UseLightningFistBasic,LightningDash,UseThunderDrop,ShootBallLightning,UseLightningSword,UseShockDragon,2",
                "AirSpinBasic,AirTrapDash,SummonTornado,UseTornadoKick,UseSonicBoom,UseSlicingBarrage,2",
            },
            Plays = new[] { "3@6 4@4 0:0.7@2.2 2@6 1@4", "0:0.7@2.2 2@6 3@4 1@4 5@5", "4@4 2@5 0:0.6@2 5@6 1@4", "3@4 0:0.7@2 2@5 1@4 5@5" },
        };

        private static readonly Clip Brawl = new Clip
        {
            Name = "versus",
            Names = new[] { "Voltpickle", "GrimTurnip", "LadyKaboom", "SirDashalot" },
            Outfits = new[] { "Awe", "Greed", "Hope", "Pace" },
            Hands = new[]
            {
                "ShockTouchBasic,ThunderDash,UseShockNova,UseThunderDrop,ShootBallLightning,UsePiercingShock,3",
                "EarthSpikeBasic,EarthDash,UseDragonStomp,UseEarthCascade,UseEarthAxe,UseEarthJump,3",
                "FlameStrikeBasic,FireDash,UseFlamePunch,UseDragonBreath,UseFlameBuster,SummonMeteorStrike,3",
                "WindSlashBasic,AirChannelDash,UseTornadoKick,SummonTornado,UseWindSlam,UseSonicBoom,3",
            },
            Plays = new[] { "1@5 0:0.7@1.8 2@2.5 3@5 5@4", "4@3 0:0.7@2.4 3@5 1@4 2@2", "1@5 2@2 0:0.7@1.9 3@5 4@4", "2@4 0:0.7@1.9 4@3 1@5 3@5" },
        };

        private static readonly Clip Victory = new Clip
        {
            Name = "victory",
            Names = new[] { "TurboSlime", "CaptainCroak", "BiscuitMage", "RuneRaccoon" },
            Outfits = new[] { "Pace", "Patience", "Awe", "Pink" },
            Hands = new[]
            {
                "FlameStrikeBasic,FireDash,UseFlamePunch,UseFlameBuster,UseDragonBreath,UseBlazingBlitz,4",
                "WaterArcBasic,IceDash,UseFrostFan,SummonIceWave,UseAquaBeam,UseIceChakram,3",
                "ShockTouchBasic,ThunderDash,UseShockNova,UseThunderDrop,ShootBallLightning,UseShockVolley,3",
                "WindSlashBasic,AirChannelDash,UseTornadoKick,SummonTornado,UseWindSlam,UseSonicBoom,3",
            },
            Plays = new[] { "1@5 2@2 0:0.7@1.9 4@4 3@3", "2@3 0:0.7@2.2 3@5 1@5 5@4", "1@5 0:0.7@1.8 2@2.5 3@5 5@4", "2@4 0:0.7@1.9 4@3 1@5 3@5" },
        };

        private static readonly Clip Duel = new Clip
        {
            Name = "duel",
            Names = new[] { "CometBadger", "InkyPhantom" },
            Outfits = new[] { "Hope", "Fury" },
            Hands = new[]
            {
                "FlameStrikeBasic,FireDash,UseFlamePunch,UseBlazingBlitz,UseDragonBreath,UseFlameBuster,4",
                "UseChaosScytheBasic,ChaosDash,UseChaosLunge,UseChaosWeapons,UseChaosBeam,UseChaosBall,4",
            },
            Plays = new[] { "1@5 2@2 0:0.8@1.9 3@4 1@5 4@4 5@3", "2@4 0:0.8@2.2 3@3 1@5 4@6 5@3" },
        };

        private static readonly Clip[] Clips = { Floor, Ghost, BossFight, Brawl, Victory, Duel };
        private static readonly int[] Cameras = { 0, 2, 1 }; // the first two that there are

        private const byte NameId = 11;
        private const string BossScene = "FireBossLevel", Writing = "writing";
        private const float DressSec = 30f, SetSec = 1.2f, WriteSec = 60f, EmptySec = 1.2f;
        private const int FallenSlot = 2, LastSouls = 2;

        private readonly int _kind;
        private readonly string _nameBefore;
        private readonly Film _film = new Film();
        private readonly List<string> _made = new List<string>();
        private string _order = "";
        private Clip? _clip;
        private int _number, _plays;
        private string _stage = "";
        private Vector2 _goal;
        private float _dressAt;

        public GameplayClips(IScenarioHost test, int kind) : base(test, kind != 0)
        {
            _kind = kind;
            _nameBefore = Settings.GetString(NameId);
            GuestClaims.BelieveAll = true; // the hands are not what a loadout allows
            InputCapture.SetScriptedProvider(Poll);
        }

        private static Player Wizard(int slot) => GameController.playerScripts[slot];

        // -- Host ------------------------------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            if (_kind == 0)
            {
                yield return Load(GameController.levelNameList[0]);
                yield return Until("wizards-free", 30f, () => !AnyPaused());
                yield return FloorClip(Floor);
                yield return FloorClip(Ghost);
                yield return BossClip();
                yield break;
            }
            yield return Load(Arena.Scene);
            yield return ArenaClip(_kind == 1 ? Brawl : Duel);
            if (_kind == 1) yield return ArenaClip(Victory);
        }

        private void Order(string stage, Vector2 goal) => Say.Dress = $"{_number}|{System.Array.IndexOf(Clips, _clip)}|{stage}|{goal.x.ToString("R")}|{goal.y.ToString("R")}";

        private IEnumerator Dress(Clip clip)
        {
            _number++;
            _clip = clip;
            Order("dress", Vector2.zero);
            yield return Until("dressed-" + clip.Name, DressSec, () => _me.Dressed == _number && EveryGuest(guest => guest.Dressed == _number));
        }

        private void FillMeters()
        {
            foreach (int slot in Party()) if (!Wizard(slot).IsDead) Wizard(slot).OverdriveProgress = 100f;
        }

        private IEnumerator Written()
        {
            Order("cut", _goal);
            yield return Wait(1f); // the guests have heard of it
            yield return Until("written-" + _clip!.Name, WriteSec, () => !_film.Busy && EveryGuest(guest => guest.Problem != Writing));
        }

        private IEnumerator FloorClip(Clip clip)
        {
            yield return Dress(clip);
            if (!FindWay(out Vector2 from, out Vector2 to, out int foes)) { Abort("way-" + clip.Name, "no group of enemies with a free way to it"); yield break; }
            Test.Note("way-" + clip.Name, $"{foes} enemies at {to}, from {from}");
            Vector2 along = (to - from).normalized, aside = new Vector2(-along.y, along.x);
            foreach (int slot in Party()) HostPlaces.Put(Wizard(slot), from - along * (slot * 0.7f) + aside * (slot % 2 == 0 ? 0.8f : -0.8f));
            FillMeters();
            yield return Wait(SetSec);
            if (clip == Ghost)
            {
                yield return Kill(FallenSlot);
                yield return Until("ghost-there", 30f, () => Spectate.GhostOf(FallenSlot) is global::Ghost ghost && ghost.soulRequired > 0);
                var fallen = Spectate.GhostOf(FallenSlot)!;
                // The souls of the fights before; the last ones it gets before the camera.
                int missing = fallen.soulRequired - fallen.soulCount - Mathf.Min(LastSouls, foes);
                if (missing > 0) fallen.ModifySoulCount(missing);
                yield return Wait(1f);
            }
            Order("run", to);
            float limit = Time.unscaledTime + (clip == Ghost ? 16f : 9f), empty = -1f;
            yield return Until("fight-" + clip.Name, 30f, () =>
            {
                float now = Time.unscaledTime;
                bool over = clip == Ghost ? !Wizard(FallenSlot).IsDead : !LivingEnemies().Any(foe => Vector2.Distance(foe.transform.position, to) < 9f);
                if (!over) empty = -1f;
                else if (empty < 0f) empty = now;
                return now >= limit || empty >= 0f && now - empty >= EmptySec;
            });
            if (clip == Ghost) Test.Note("ghost-up", (!Wizard(FallenSlot).IsDead).ToString());
            yield return Written();
        }

        // The largest group of enemies with a long free way to it, best from the side: the screen is wider than high.
        private static bool FindWay(out Vector2 from, out Vector2 to, out int foes)
        {
            from = to = Vector2.zero;
            foes = 0;
            float best = float.MinValue;
            var places = LivingEnemies().Select(foe => (Vector2)foe.transform.position).ToList();
            foreach (Vector2 place in places)
            {
                int near = places.Count(other => Vector2.Distance(place, other) < 5f);
                for (int angle = 0; angle < 360; angle += 15)
                {
                    Vector2 way = Quaternion.Euler(0f, 0f, angle) * Vector3.right;
                    float far = 0f;
                    for (float away = 1f; away <= 11f && Globals.CheckCircle(place + way * away, 0.8f, ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit); away += 0.5f) far = away;
                    Vector2 start = place + way * far;
                    if (far < 5f || places.Any(other => Vector2.Distance(start, other) < 4f)) continue;
                    float worth = 3f * Mathf.Min(near, 5) + far + 2f * Mathf.Abs(way.x);
                    if (worth <= best) continue;
                    best = worth;
                    from = start;
                    to = place;
                    foes = near;
                }
            }
            return foes > 0;
        }

        private IEnumerator BossClip()
        {
            yield return Load(BossScene);
            yield return Until("wizards-free-there", 30f, () => !AnyPaused());
            yield return Dress(BossFight);
            var room = SceneThings.One<BossRoomEventHandler>();
            if (room == null) { Abort("boss-room", "there is none"); yield break; }
            HostPlaces.Put(Wizard(0), (Vector2)room.GetComponent<Collider2D>().bounds.center + 2f * Vector2.right);
            Entity? boss = null;
            yield return Until("boss-appears", 60f, () => (boss = FindBoss()) != null && !AnyPaused());
            Vector2 middle = boss!.transform.position;
            foreach (int slot in Party()) HostPlaces.Put(Wizard(slot), middle + new Vector2(slot % 2 == 0 ? -4f : 4f, slot < 2 ? -1f : -3f));
            FillMeters();
            yield return Wait(0.6f);
            Order("fight", middle);
            float until = Time.unscaledTime + 9.5f;
            yield return Until("fight-boss", 20f, () => Time.unscaledTime >= until || !IsLiving(boss));
            yield return Written();
        }

        private IEnumerator ArenaClip(Clip clip)
        {
            yield return Bell();
            // They begin evenly around the middle of the room, each round again.
            Vector2 middle = Vector2.zero;
            foreach (int slot in Party()) middle += (Vector2)Wizard(slot).transform.position / Party().Count;
            yield return Dress(clip);
            // Near each other, so that all of them are in every screen.
            float[] x = { -2.6f, 2.6f, -2.2f, 2.2f }, y = clip == Duel ? new[] { 0f, 0f } : new[] { -1.3f, -1.3f, 1.3f, 1.3f };
            foreach (int slot in Party())
            {
                HostPlaces.Put(Wizard(slot), middle + new Vector2(x[slot], y[slot]));
                // The end of a round: everybody has been hit before.
                if (clip == Victory) Wizard(slot).health.CurrentHealthValue = (int)((slot == 0 ? 0.6f : 0.2f) * Wizard(slot).health.healthStat.ModifiedValue);
            }
            FillMeters();
            yield return Wait(0.8f);
            Order("fight", middle);
            float until = Time.unscaledTime + (clip == Victory ? 40f : 7.5f), over = -1f;
            yield return Until("fight-" + clip.Name, 45f, () =>
            {
                if (over < 0f && !Arena.RoundRunning) over = Time.unscaledTime;
                return Time.unscaledTime >= until || over >= 0f && Time.unscaledTime - over >= 3f;
            });
            yield return Written();
            if (_kind != 1 || clip == Victory) yield break;
            // On to the next round.
            while (Arena.RoundRunning)
            {
                int? next = Party().Where(slot => slot != 0 && !Wizard(slot).IsDead).Select(slot => (int?)slot).FirstOrDefault();
                if (next == null) break;
                yield return Kill(next.Value);
                yield return Wait(0.3f);
            }
            yield return Until("round-over", 30f, () => !Arena.RoundRunning);
        }

        // -- Every screen ------------------------------------------------------------------------------------

        protected override void EachFrame()
        {
            DebugMarkers.Hidden = true;
            bool films = Cameras.Where(slot => slot <= Guests).Take(2).Contains(InputCapture.LocalSlot);
            if (films) _film.Ready();
            string order = (Test.IsHostRole ? Say : LaneLink.Host)?.Dress ?? "";
            if (order != _order)
            {
                _order = order;
                string[] parts = order.Split('|');
                int number = int.Parse(parts[0]);
                _clip = Clips[int.Parse(parts[1])];
                _goal = new Vector2(float.Parse(parts[3]), float.Parse(parts[4]));
                if (parts[2] != _stage)
                {
                    _stage = parts[2];
                    _bot2.Begin(_clip, InputCapture.LocalSlot);
                    if (films && (_stage == "run" || _stage == "fight")) _film.Begin($"clip-{_clip.Name}-s{InputCapture.LocalSlot}");
                    if (_stage == "cut")
                    {
                        if (films)
                        {
                            _film.Cut();
                            _made.Add($"{_clip.Name}: {_film.Said}");
                        }
                        _plays += _bot2.Casts;
                    }
                }
                if (_stage == "dress" && !Test.IsHostRole) _number = number;
            }
            _film.Write();
            _me.Problem = _film.Busy && _stage == "cut" ? Writing : "";
            if (_stage == "dress" && _clip != null && _me.Dressed != _number && !LoadingScreen.loading && Time.unscaledTime >= _dressAt) PutOn(_clip);
        }

        private void PutOn(Clip clip)
        {
            _dressAt = Time.unscaledTime + 0.5f;
            bool all = true;
            for (int slot = 0; slot < clip.Names.Length; slot++)
            {
                Player? wizard = Wizard(slot);
                if (!SessionLoadout.HasStarted(wizard)) return;
                var hand = Wardrobe.Arcana(clip.Hands[slot]);
                if (slot == InputCapture.LocalSlot)
                {
                    if (PlayerNames.Own() != clip.Names[slot]) Settings.Set(NameId, clip.Names[slot]);
                    Wardrobe.PutOnOwn(wizard!, clip.Outfits[slot], hand);
                }
                all &= Wardrobe.Wears(wizard!, clip.Outfits[slot], hand) && PlayerNames.Of(slot) == clip.Names[slot];
            }
            if (all) _me.Dressed = _number;
        }

        protected override void Judge(bool isHost)
        {
            Settings.Set(NameId, _nameBefore);
            if (_plays > 0) Test.Pass("played", $"{_plays} casts by this screen's wizard"); else Test.Fail("played", "this screen's wizard cast nothing");
            if (_made.Count == 0) return;
            string made = string.Join("; ", _made.ToArray());
            if (_film.Failed == "") Test.Pass("filmed", made); else Test.Fail("filmed", $"{_film.Failed}; {made}");
        }

        // -- The player ---------------------------------------------------------------------------------------

        private readonly Fighter _bot2 = new Fighter();

        private InputState Poll()
        {
            var own = GameController.playerScripts == null || InputCapture.LocalSlot >= GameController.playerScripts.Length ? null : Wizard(InputCapture.LocalSlot);
            if (own == null || own.fsm == null || _stage != "run" && _stage != "fight") return _bot2.Rest();
            return _bot2.Play(own, Versus, _stage == "run" ? _goal : (Vector2?)null);
        }

        private sealed class Fighter
        {
            private struct Move { internal int Button; internal float Hold, Reach; }

            private const float TapSec = 0.07f, GapSec = 0.06f, WalkSec = 1.1f, LeaderSec = 0.15f, PickSec = 0.25f;
            private Move[] _moves = new Move[0];
            private int _next, _slot;
            private float _began, _until, _freeAt, _pickAt, _confirmAt;
            private string? _held;
            private Entity? _foe;
            private BotWalk _walk = new BotWalk();

            internal int Casts { get; private set; }

            internal void Begin(Clip clip, int slot)
            {
                _slot = slot;
                _moves = clip.Plays[slot].Split(' ').Select(text =>
                {
                    string[] sides = text.Split('@'), what = sides[0].Split(':');
                    return new Move { Button = int.Parse(what[0]), Hold = what.Length > 1 ? Number(what[1]) : TapSec, Reach = Number(sides[1]) };
                }).ToArray();
                _next = 0;
                _began = Time.unscaledTime;
                _foe = null;
                _walk = new BotWalk();
            }

            private static float Number(string text) => float.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

            internal InputState Rest()
            {
                var state = new InputState();
                if (_held != null) state.ReleasedButtons.Add(_held);
                _held = null;
                return state;
            }

            internal InputState Play(Player own, bool versus, Vector2? goal)
            {
                float now = Time.unscaledTime;
                var state = new InputState();
                if (_held != null && now >= _until)
                {
                    state.ReleasedButtons.Add(_held);
                    _held = null;
                    _freeAt = now + GapSec;
                }
                if (own.IsDead) return AsGhost(state, now);
                if (now >= _pickAt || !IsLiving(_foe))
                {
                    _pickAt = now + PickSec;
                    var foes = versus ? GameController.playerScripts.Where(other => other != null && other != own && !other.IsDead).Cast<Entity>() : LivingEnemies();
                    // Four in a round and not in two pairs: each goes for the next one.
                    if (versus && GameController.playerScripts.Count(other => other != null) > 2) _foe = foes.OrderBy(foe => (((Player)foe).playerID - own.playerID + 4) % 4).FirstOrDefault();
                    else _foe = foes.OrderBy(foe => Vector2.Distance(foe.transform.position, own.transform.position)).FirstOrDefault(foe => Vector2.Distance(foe.transform.position, own.transform.position) < 14f);
                }
                Vector2 here = own.transform.position;
                // First all run together; the last ones are not held up by the first.
                bool running = goal.HasValue && now - _began < WalkSec + _slot * LeaderSec;
                if (running || _foe == null)
                {
                    if (goal.HasValue && Vector2.Distance(here, goal.Value) > 1.5f) state.AimVector = state.MoveVector = _walk.Toward(here, goal.Value);
                    return state;
                }
                Vector2 to = (Vector2)_foe.transform.position - here;
                float away = to.magnitude;
                Vector2 toward = away > 0.01f ? to / away : Vector2.right;
                state.AimVector = toward;
                if (_held != null)
                {
                    state.HeldButtons.Add(_held);
                    if (away > 1.2f) state.MoveVector = toward;
                    return state;
                }
                for (int i = 0; i < _moves.Length && !own.assignedSkills[_moves[_next].Button].IsReady(); i++) _next = (_next + 1) % _moves.Length;
                var move = _moves[_next];
                if (away > move.Reach) state.MoveVector = _walk.Toward(here, _foe.transform.position);
                else if (away > 1.5f) state.MoveVector = (toward + new Vector2(-toward.y, toward.x) * (_slot % 2 == 0 ? 0.9f : -0.9f)).normalized; // around the foe
                string doing = own.fsm.currentStateName;
                if (now < _freeAt || away > move.Reach || doing != "Idle" && doing != "Run") return state;
                if (move.Button == 1) state.MoveVector = toward;
                _held = "Skill" + move.Button;
                _until = now + move.Hold;
                state.PressedButtons.Add(_held);
                state.HeldButtons.Add(_held);
                _next = (_next + 1) % _moves.Length;
                Casts++;
                return state;
            }

            // Flies to the nearest soul, and gets up as soon as it can.
            private InputState AsGhost(InputState state, float now)
            {
                if (_held != null) return state;
                if (!(Spectate.GhostOf(_slot) is global::Ghost ghost)) return state;
                Vector2 here = ghost.transform.position;
                var soul = SceneThings.All<SoulPowerup>().Where(one => one.gameObject.activeInHierarchy).OrderBy(one => Vector2.Distance(one.transform.position, here)).FirstOrDefault();
                if (soul != null && Vector2.Distance(soul.transform.position, here) > 0.2f) state.MoveVector = ((Vector2)soul.transform.position - here).normalized;
                if (now < _confirmAt) return state;
                _confirmAt = now + 0.5f;
                _held = "Confirm";
                _until = now + TapSec;
                state.PressedButtons.Add(_held);
                state.HeldButtons.Add(_held);
                return state;
            }
        }

        // -- The camera ---------------------------------------------------------------------------------------

        /// <summary>
        /// Keeps the last pictures of this screen, at even steps of time, as the last thing of a frame. Writing them waits until the scene is over, for it takes much longer than a frame.
        /// The window is twice as large as the pictures: one pixel of the game's art is exactly two of theirs, and small letters stay readable.
        /// </summary>
        private sealed class Film
        {
            private const int Width = 768, Height = 432, Most = 200; // twelve seconds
            private const float StepSec = 0.06f;

            private Texture2D[]? _pictures;
            private readonly int[] _ms = new int[Most];
            private Texture2D? _screen;
            private RenderTexture? _small;
            private readonly Diagnostics.BackgroundSave _disk = new Diagnostics.BackgroundSave();
            private string _name = "";
            private int _count, _written, _late, _toCome;
            private float _began, _due;
            private bool _runs;

            internal string Failed = "";
            internal bool Busy => _runs || _written < _count || _toCome > 0;
            internal string Said => $"{Mathf.Min(_count, Most)} pictures, {_late} late";

            internal void Ready()
            {
                if (_pictures != null) return;
                Screen.SetResolution(2 * Width, 2 * Height, false);
                _pictures = new Texture2D[Most];
                for (int i = 0; i < Most; i++) _pictures[i] = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                _screen = new Texture2D(2 * Width, 2 * Height, TextureFormat.RGB24, false) { filterMode = FilterMode.Bilinear };
                _small = new RenderTexture(Width, Height, 0);
                var camera = new GameObject("gameplay clips").AddComponent<Eye>();
                UnityEngine.Object.DontDestroyOnLoad(camera.gameObject);
                camera.Film = this;
            }

            internal void Begin(string name)
            {
                _name = name;
                _count = _written = _late = 0;
                _began = _due = Time.unscaledTime;
                _runs = true;
                if (Screen.width != 2 * Width || Screen.height != 2 * Height) Failed = $"the window is {Screen.width}x{Screen.height}";
            }

            internal void Cut()
            {
                _runs = false;
                _written = Mathf.Max(0, _count - Most); // older ones were written over
            }

            private void Look()
            {
                float now = Time.unscaledTime;
                if (!_runs || now < _due) return;
                if (now - _due > 0.5f * StepSec) _late++;
                _due += StepSec;
                if (_due <= now) _due = now + StepSec;
                var active = RenderTexture.active;
                RenderTexture.active = null;
                _screen!.ReadPixels(new Rect(0f, 0f, 2 * Width, 2 * Height), 0, 0);
                _screen.Apply(false);
                Graphics.Blit(_screen, _small);
                RenderTexture.active = _small;
                _pictures![_count % Most].ReadPixels(new Rect(0f, 0f, Width, Height), 0, 0);
                RenderTexture.active = active;
                _ms[_count % Most] = (int)(1000f * (now - _began) + 0.5f);
                _count++;
            }

            // One picture a frame, every few frames.
            internal void Write()
            {
                _disk.Poll();
                if (_runs || _written >= _count || Time.frameCount % 3 != 0) return;
                int at = _written++ % Most;
                byte[] picture = _pictures![at].EncodeToPNG();
                string folder = Path.Combine(Paths.BepInExRootPath, "wol-recordings"), path = Path.Combine(folder, $"{_name}-{_written - 1:000}-{_ms[at]:00000}.png");
                _toCome++;
                _disk.Start(() =>
                {
                    Directory.CreateDirectory(folder);
                    File.WriteAllBytes(path, picture);
                }, error =>
                {
                    _toCome--;
                    if (error != null) Failed = error;
                });
            }

            private sealed class Eye : MonoBehaviour
            {
                internal Film Film = null!;

                private IEnumerator Start()
                {
                    var end = new WaitForEndOfFrame();
                    while (true)
                    {
                        yield return end;
                        Film.Look();
                    }
                }
            }
        }
    }
}
#endif
