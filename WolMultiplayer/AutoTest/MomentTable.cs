#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.AutoTest
{
    /// <summary>When something comes in between: just before the host looks at the press; as the cast begins; as its arcana comes out; a little after that.</summary>
    internal enum MomentPhase { Press, Begin, Strike, After }

    /// <summary>
    /// What comes in between. On the host: Blow to Relic but for Swap, Poison, Push (a body shoves the caster), Heal (a blow and a heal in one frame) and Room (the next
    /// room is loaded, or in versus the round ends). On the caster's own screen: Swap (another arcana in its place), Release (it lets the button go), Menu (it opens the pause
    /// menu), Pause (then everybody does, and time stands still), StallOwn (its game stands still for a moment) and Drop (its connection is cut, and it comes back). StallHost
    /// and StallFriend: another game stands still. Both: another wizard strikes the same enemy.
    /// </summary>
    internal enum MomentThing { Nothing, Blow, Scratch, Freeze, Death, Fall, Grab, Swap, Relic, Release, Poison, Push, Heal, Menu, Pause, StallOwn, StallFriend, StallHost, Both, Room, Drop }

    /// <summary>What the caster presses next. Same: the same arcana again. Refused: another arcana, and the host refuses that press without any blow.</summary>
    internal enum MomentThen { Nothing, Other, Signature, Refused, Same }

    /// <summary>One moment: who casts what, what comes in between and when, and what the caster does then.</summary>
    internal sealed class MomentCell
    {
        internal string Name = "", Group = "", Arcana = "", Next = "", Relic = "", Named = "";
        internal int Rank, Offset, Caster;
        internal int Other; // who strikes the same enemy (Both), and stands beside it
        internal bool Signature, Versus;
        internal bool AtOnce; // the next press does not wait until the caster is free
        internal float HoldSec;
        internal MomentPhase Phase;
        internal MomentThing Thing;
        internal MomentThen Then;

        /// <summary>It happens on the caster's screen, or on a guest's: the host hears of it a little later.</summary>
        internal bool OnItsOwnScreen => Thing == MomentThing.Swap || Thing == MomentThing.Release || Thing == MomentThing.Menu || Thing == MomentThing.Pause || Thing == MomentThing.StallOwn
            || Thing == MomentThing.StallFriend || Thing == MomentThing.Drop;
        /// <summary>Everything is made anew: the wizards, or the whole floor.</summary>
        internal bool NewFloor => Thing == MomentThing.Room || Thing == MomentThing.Drop;
        internal bool FullMeter => Signature || Then == MomentThen.Signature;
    }

    // The table of the scenarios `moments`: groups of arcana that go alike, crossed with what can come in between. Without the game, so that the
    // unit tests can check it. MomentsProof plays it. Ranks: see Build.
    //
    // Left out, and why:
    //   leap x fall             nobody has checked that the game lets a wizard in the air fall into a pit. If it does not, only the test could make it
    //   refused x own wizard    nobody refuses the host's own presses, so with the phase Press the caster is always a guest
    //   two wizards at one prop or one pickup in one frame     in both-at-once: nobody has to cast anything for it. Here are two at one enemy, and a blow with a heal
    internal static class MomentTable
    {
        internal const int Parts = 4, Rooms = 5; // Rooms: a part of its own, with the cells that load a room or cut the connection
        private const float ReleaseLatestSec = 3f;
        // The host's own game standing still is StallHost, and its connection cannot be cut.
        private static readonly MomentThing[] OnlyAGuest = { MomentThing.StallOwn, MomentThing.StallFriend, MomentThing.StallHost, MomentThing.Drop };

        internal const string Plain = "WindSlashBasic", PlainDash = "Dash", Ball = "ShootFireball", Burst = "SummonTornado";

        // Group, how long the button is held, its arcana. The first one stands for the group with the seed 0; any other seed draws one for each cell. A new
        // arcana of the game belongs in one of them: the test fails when it is in none.
        private static readonly object[][] Groups =
        {
            new object[] { "swing", 0.06f, "WindSlashBasic UseShatterStone UseEarthAxe UseFrostSwing UseLightningFist UseShockWhip UseSlicingBarrage UseBlazingCombo AirDartBasic "
                + "AirSpinBasic AquaCrestBasic BoltRailBasic EarthSpikeBasic FireBounceBasic FlameCrossBasic FlameStrikeBasic IceDaggerBasic "
                + "ShockTouchBasic ThunderOrbBasic UseAirStreakBasic UseChaosBasic UseChaosScytheBasic UseEarthAxeBasic UseFireOrbBasic "
                + "UseIceChargeSwordBasic UseLightningFistBasic UsePhantomRoguesBasic UseRockThrowBasic VineWhipBasic WaterArcBasic" },
            new object[] { "shot", 0.06f, "ShootFireball ShootBoltClaymore SummonShark SwordThrow UseAirWave UseAquaDragon UseChaosSwordSummon UseCombustionWave UseCreepingTendril "
                + "UseDragonBreath UseDragonGrade UseEarthBoomerang UseEarthCascade UseEarthWheel UseExplosiveCharge UseFlameBuster UseFlameReturner "
                + "UseFlameSlash UseFlameTrap UseFlameWolf UseHammerThrow UseIonSpike UseMortalCoil UsePiercingShock UseShockBoomerang UseShockDragon "
                + "UseShockLace UseSonicBoom UseThrowBoulder UseThunderAnchor UseTwister UseVineWave UseVoidShift UseVortexWave" },
            new object[] { "volley", 0.3f, "UseWaterBounce UseThunderFan CircleStrike ShootArrow ShootFireArc SummonBubbleBarrage UseIceBoomerang UseShockVolley MultiShot "
                + "UseFlakField UsePlantBarrage UseCurrentBurst SummonHomingMissiles UseLightningXStrike UseShockLine UseDrillFan UseFrostFan "
                + "UseVoltSplinter UseAeroRipple UseAquaBlitz UseFlameSwirl UseLightningShuriken" },
            new object[] { "held", 1f, "UseFireBeam UseAquaBeam UseChaosBeam ShootBallLightning UseChaosBall UseExplodingBoulder UseWaterBall UseWindBall UseVacuumFlame "
                + "ThrowIceLance UsePoisonBolas UseShockSpear" },
            new object[] { "dash", 0.06f, "IceDash AirChannelDash AirTrapDash BubbleDash ChainedDash ChaosCloneDash ChaosDash Dash EarthDash FireDash FireMineDash FlameShieldDash "
                + "FrostWingDash LightningDash LightningShadowDash MagmaBombDash PhantomMageDash PoisonDash SlicingFieldDash ThunderDash VineDash "
                + "VinePullDash WaterDash FreezingLunge UseChaosLunge UseShieldCharge UseEarthDrill UseBlazingBlitz TeleStrike" },
            new object[] { "leap", 0.06f, "UseEarthJump UseRisingDragon UseChaosDrop UseEarthRebound UseFlameLeap UseFlamePunch UseFrostSurf UseThunderDrop UseVineJump "
                + "UseWaterSlam UseWhirlpool UseWindSlam UseHeroicLeap UseDragonStomp UseTornadoKick" },
            new object[] { "steps", 0.3f, "SummonMeteorStrike SummonTornado SummonBlizzard SummonSwordStorm SummonChurningEarth SummonFireWall SummonIceWave SummonThunderWave "
                + "SummonTumbleFist UseChaosSwordStorm UseChaosCluster UseFireBombard UseFireBlast UseWhirlwind UseShockNova UseLightningSword "
                + "UseWaterBlast" },
            new object[] { "buff", 0.06f, "UseWhirlingAxe Berserk UseAquaCooling UseChaosWeapons UseEarthEnhance UseElectricAura UseWindDefense SummonBoulderShield UseFrostBlock "
                + "UseMagSphere UseBabylonScales UseAeroRing UseVortexOrbital UseCircleBurner UseSpikeRing StalwartDefenders UseIceChakram" },
            new object[] { "helper", 0.06f, "UseEarthMinion UseFireMinion UseWindMinion UseLightningMinion UseWaterMinion UseChaosMinion UseFlameSeekers UseWindSeekers "
                + "UseEarthSeekers UseThunderSeekers SummonIceSeekers UseFireWard UseWindWard UseEarthWard UseLightningWard UseWaterWard UseChaosWard "
                + "UseAirSentry UsePhantomKnights UsePhantomLancers UsePhantomArchers UsePhantomSummoners UseWindFalcon" },
            new object[] { "holds", 0.06f, "UseAquaPrison UseGraspingEarth UseChaosEraser ShootVacuumShot UseMindControlCloud" },
        };

        // Those that can be the signature; first the one of each group for the seed 0.
        private static readonly string[] CanBeSignature = ("ShootFireball UseAquaBeam UseChaosLunge UseRisingDragon SummonTornado FreezingLunge MultiShot ShootArrow ShootBallLightning ShootFireArc "
            + "ShootVacuumShot SummonHomingMissiles SummonIceWave SummonMeteorStrike SummonTumbleFist SwordThrow TeleStrike ThrowIceLance UseAeroRipple "
            + "UseAquaDragon UseBlazingBlitz UseChaosBall UseChaosBeam UseChaosCluster UseChaosDrop UseChaosEraser UseChaosMinion UseChaosSwordStorm "
            + "UseChaosSwordSummon UseCurrentBurst UseEarthAxe UseEarthBoomerang UseEarthCascade UseEarthDrill UseEarthJump UseEarthWheel UseFireBeam "
            + "UseFireBlast UseFlameReturner UseFlameSlash UseFlameSwirl UseFrostFan UseFrostSwing UseHammerThrow UseIceBoomerang UseIceChakram "
            + "UseLightningFist UseLightningSword UseLightningXStrike UseMortalCoil UsePhantomKnights UsePiercingShock UsePlantBarrage UsePoisonBolas "
            + "UseShatterStone UseShockDragon UseShockNova UseSlicingBarrage UseSonicBoom UseSpikeRing UseThunderDrop UseThunderFan UseVacuumFlame "
            + "UseVoidShift UseVoltSplinter UseWaterBall UseWaterBlast UseWhirlingAxe UseWhirlpool UseWhirlwind UseWindFalcon UseWindSlam").Split(' ');

        // What is pressed next: one of each group whose press makes something at once.
        private static readonly string[] Nexts = { Ball, "UseWaterBounce", "UseFireBeam", "IceDash", "UseEarthJump", "SummonMeteorStrike", "UseWhirlingAxe", "UseEarthMinion", "UseAquaPrison" };

        internal static IEnumerable<string> Arcana => Groups.SelectMany(g => ((string)g[2]).Split(' '));
        internal static IEnumerable<string> Signatures => CanBeSignature;

        private static string[] ArcanaOf(string group, bool signature)
        {
            var all = ((string)Groups.First(g => (string)g[0] == group, "the group " + group)[2]).Split(' ');
            return signature ? CanBeSignature.Where(all.Contains).ToArray() : all;
        }

        // From the name and the seed only: a cell draws the same on every screen and in every part, and seeds that follow each other go through the whole group.
        private static T Drawn<T>(IList<T> from, string name, int seed)
        {
            if (seed == 0) return from[0];
            int hash = 17;
            foreach (char c in name) hash = unchecked(hash * 31 + c) & 0xFFFFFF;
            return from[(hash + seed) % from.Count];
        }

        private static readonly string[] All = { "swing", "shot", "volley", "held", "dash", "leap", "steps", "buff", "helper", "holds" };
        private static readonly string[] Moving = { "shot", "volley", "held", "dash", "leap", "steps" };

        internal static List<MomentCell> Build(bool versus, int seed = 0)
        {
            var cells = new List<MomentCell>();
            void Add(int rank, string group, MomentPhase phase, MomentThing thing, MomentThen then = MomentThen.Nothing, int offset = 0,
                bool signature = false, bool atOnce = false, string relic = "", string arcana = "")
            {
                if (group == "leap" && thing == MomentThing.Fall) return;
                var cell = new MomentCell
                {
                    Rank = rank, Group = group, Phase = phase, Thing = thing, Then = then, Offset = offset, Signature = signature,
                    HoldSec = thing == MomentThing.Release ? ReleaseLatestSec : (float)Groups.First(g => (string)g[0] == group, "the group " + group)[1],
                    AtOnce = atOnce, Relic = relic, Versus = versus, Named = arcana,
                    // In turns, by the row and not by the number of the cell: a new row leaves the names of the others as they are. Three rows can all fall to one side, as the
                    // menus did to the host: TurnsTests counts.
                    Caster = phase == MomentPhase.Press || then == MomentThen.Refused || OnlyAGuest.Contains(thing) ? 1 : (Array.IndexOf(All, group) + (int)thing + (int)phase) % 2,
                };
                cell.Name = NameOf(cell);
                // Not in the name: "guest" is either of them, and the next seed takes the other.
                if (cell.Caster != 0) cell.Caster = WhoDoes.GuestFor(cell.Name, seed);
                cell.Other = WhoDoes.OtherThan(cell.Caster, cell.Name, seed);
                // The repeated cast of a guest is refused by the cooldown if there is one: on all screens or on none.
                cell.Arcana = arcana != "" ? arcana : relic != "" ? ArcanaOf(group, signature)[0] : Drawn(ArcanaOf(group, signature), cell.Name, seed);
                bool dash = ArcanaOf("dash", false).Contains(cell.Arcana);
                cell.Next = then == MomentThen.Same ? cell.Arcana : then == MomentThen.Signature ? cell.Arcana == Burst ? Ball : Burst
                    : Drawn(Nexts.Where(n => n != cell.Arcana && !((dash || thing == MomentThing.Swap) && n == "IceDash")).ToList(), cell.Name + "next", seed);
                cells.Add(cell);
            }

            if (versus)
            {
                foreach (string group in Moving)
                {
                    Add(1, group, MomentPhase.Press, MomentThing.Blow, MomentThen.Other);
                    Add(1, group, MomentPhase.Strike, MomentThing.Blow, MomentThen.Other);
                }
                foreach (string group in new[] { "shot", "dash", "volley" })
                {
                    Add(2, group, MomentPhase.Strike, MomentThing.Freeze);
                    Add(3, group, MomentPhase.Strike, MomentThing.Nothing, MomentThen.Signature);
                }
                foreach (string group in new[] { "shot", "leap", "steps" })
                {
                    Add(3, group, MomentPhase.Press, MomentThing.Blow, signature: true);
                    Add(3, group, MomentPhase.Strike, MomentThing.Blow, signature: true);
                }
                Add(3, "steps", MomentPhase.Press, MomentThing.Blow, MomentThen.Refused, signature: true);
                foreach (string group in new[] { "shot", "volley", "steps" }) Add(1, group, MomentPhase.Strike, MomentThing.Scratch);
                foreach (string group in new[] { "shot", "leap" }) Add(1, group, MomentPhase.Press, MomentThing.Scratch);
                foreach (string group in new[] { "shot", "buff", "helper" }) Add(5, group, MomentPhase.After, MomentThing.Room);
                return cells;
            }

            // 1. The next cast, of another arcana, after one that was refused or cut.
            foreach (string group in All)
            {
                Add(1, group, MomentPhase.Press, MomentThing.Blow, MomentThen.Other);
                Add(1, group, MomentPhase.Strike, MomentThing.Blow, MomentThen.Other);
            }
            foreach (string group in new[] { "shot", "leap", "steps" }) Add(1, group, MomentPhase.Strike, MomentThing.Blow, MomentThen.Other, atOnce: true);

            // 2. Ice, death, a fall and a grab in every part of a cast.
            var strong = new[] { MomentThing.Freeze, MomentThing.Death, MomentThing.Fall, MomentThing.Grab };
            foreach (var thing in strong)
            {
                foreach (string group in Moving) Add(2, group, MomentPhase.Strike, thing);
                Add(2, "shot", MomentPhase.Press, thing);
                if (thing == MomentThing.Grab) continue; // its lance flies for some frames: no telling one frame from the next
                Add(2, "shot", MomentPhase.Strike, thing, offset: -1);
                Add(2, "leap", MomentPhase.Strike, thing, offset: -1);
            }
            foreach (string group in new[] { "buff", "helper", "holds" })
            {
                Add(2, group, MomentPhase.After, MomentThing.Freeze);
                Add(2, group, MomentPhase.After, MomentThing.Death);
            }

            // 3. The signature against everything.
            foreach (string group in All)
            {
                if (ArcanaOf(group, true).Length == 0) continue;
                Add(3, group, MomentPhase.Press, MomentThing.Blow, signature: true);
                Add(3, group, MomentPhase.Strike, MomentThing.Blow, signature: true);
            }
            Add(3, "steps", MomentPhase.Begin, MomentThing.Blow, signature: true, offset: 1);
            Add(3, "steps", MomentPhase.Press, MomentThing.Blow, MomentThen.Refused, signature: true);
            foreach (var thing in strong)
            {
                if (thing == MomentThing.Fall) continue;
                foreach (string group in new[] { "leap", "steps" }) Add(3, group, MomentPhase.Press, thing, signature: true);
                foreach (string group in new[] { "shot", "leap", "steps" }) Add(3, group, MomentPhase.Strike, thing, signature: true);
            }
            Add(3, "steps", MomentPhase.Strike, MomentThing.Fall, signature: true);
            foreach (string group in Moving) Add(3, group, MomentPhase.Strike, MomentThing.Nothing, MomentThen.Signature);
            Add(3, "shot", MomentPhase.Strike, MomentThing.Blow, MomentThen.Signature, atOnce: true);
            Add(3, "shot", MomentPhase.Strike, MomentThing.Freeze, MomentThen.Signature, atOnce: true);

            // 4. The arcana is swapped, or the relic given away, while the cast or what it made is alive.
            foreach (string group in new[] { "shot", "steps" }) Add(4, group, MomentPhase.Strike, MomentThing.Swap);
            foreach (string group in new[] { "shot", "volley", "held", "steps", "buff", "helper", "holds" }) Add(4, group, MomentPhase.After, MomentThing.Swap);
            Add(4, "swing", MomentPhase.Strike, MomentThing.Relic, relic: "OnBasicFireArcItem"); // two arcs with every stroke
            Add(4, "dash", MomentPhase.After, MomentThing.Relic, relic: "DamageUpWithDash");     // stronger for a while after a dash
            Add(4, "helper", MomentPhase.After, MomentThing.Relic, relic: "SummonHealthItem");   // one helper more

            // What was named as left out of the first four: the same arcana again after a cut, the button let go, a blow that stuns nobody, poison.
            foreach (string group in new[] { "swing", "shot", "dash", "leap", "steps" }) Add(1, group, MomentPhase.Strike, MomentThing.Blow, MomentThen.Same);
            foreach (string group in new[] { "shot", "volley", "held", "steps" })
            {
                Add(1, group, MomentPhase.Begin, MomentThing.Release, offset: 1);
                Add(1, group, MomentPhase.Begin, MomentThing.Release, offset: 20);
                Add(1, group, MomentPhase.Strike, MomentThing.Scratch);
            }
            foreach (string group in new[] { "shot", "leap" }) Add(1, group, MomentPhase.Press, MomentThing.Scratch); // the press stands
            Add(1, "held", MomentPhase.Begin, MomentThing.Release, signature: true, offset: 20);
            Add(1, "volley", MomentPhase.Strike, MomentThing.Release);
            foreach (string group in new[] { "leap", "steps" }) Add(1, group, MomentPhase.Strike, MomentThing.Scratch, signature: true);
            foreach (string group in new[] { "held", "leap", "helper" }) Add(2, group, MomentPhase.After, MomentThing.Poison);

            // 5. Another room with something alive; 7. the connection cut. In the part Rooms.
            foreach (string group in new[] { "shot", "volley", "leap", "steps", "buff", "helper", "holds" }) Add(5, group, MomentPhase.After, MomentThing.Room);
            foreach (string group in new[] { "held", "steps", "helper" }) Add(7, group, MomentPhase.After, MomentThing.Drop);

            // 6. The pause menu in the middle of a cast: only the caster's, or everybody's.
            foreach (string group in new[] { "shot", "volley", "held", "leap", "steps" }) Add(6, group, MomentPhase.Strike, MomentThing.Menu);
            foreach (string group in new[] { "volley", "held", "dash", "leap", "steps", "buff", "helper" }) Add(6, group, MomentPhase.Strike, MomentThing.Pause);

            // 8. A long frame, on the caster's screen, a friend's, the host's.
            foreach (var thing in new[] { MomentThing.StallOwn, MomentThing.StallFriend, MomentThing.StallHost })
                foreach (string group in new[] { "volley", "held", "steps" }) Add(8, group, MomentPhase.Strike, thing);
            Add(8, "steps", MomentPhase.Strike, MomentThing.StallFriend, signature: true);

            // So long that the game does not count all of it: every clock is behind then.
            foreach (var thing in new[] { MomentThing.StallOwn, MomentThing.StallFriend, MomentThing.StallHost })
                foreach (string group in new[] { "shot", "buff", "helper" }) Add(8, group, MomentPhase.After, thing);

            // 9. Shoved while casting (a grab is in 2).
            foreach (string group in new[] { "shot", "volley", "held", "steps" }) Add(9, group, MomentPhase.Strike, MomentThing.Push);

            // 10. Two things at once: a blow and a heal, two wizards at one enemy.
            foreach (string group in new[] { "shot", "volley", "held", "leap", "steps" }) Add(10, group, MomentPhase.Strike, MomentThing.Heal);
            foreach (string group in new[] { "swing", "shot", "holds" }) Add(10, group, MomentPhase.Begin, MomentThing.Both);

            // Always the same arcana, beside the drawn ones: one that comes out in the frame in which its cast begins. Which kind the cells above meet is up to the draw.
            foreach (var thing in new[] { MomentThing.Freeze, MomentThing.Death, MomentThing.Fall }) Add(2, "shot", MomentPhase.Strike, thing, offset: -1, arcana: "UseFlameWolf");
            return cells;
        }

        private static string NameOf(MomentCell c) => string.Join(".", new[]
        {
            c.Group + (c.Signature ? "-signature" : ""),
            c.Phase.ToString().ToLowerInvariant() + (c.Offset == 0 ? "" : c.Offset.ToString("+0;-0")),
            c.Thing.ToString().ToLowerInvariant(),
            c.Then == MomentThen.Nothing ? "" : (c.AtOnce ? "at-once-" : "then-") + c.Then.ToString().ToLowerInvariant(),
            c.Named == "" ? "" : "with-" + c.Named,
            c.Caster == 0 ? "host" : "guest",
        }.Where(part => part != "").ToArray());

        /// <summary>The cells of one part, 0 = of all but those of the part Rooms. There the ones that cut the connection come first: the comparison begins after them.
        /// Those with a named arcana are all in the last part, and the others stay where they were.</summary>
        internal static List<MomentCell> Part(IList<MomentCell> cells, int part) => part == Rooms ? cells.Where(c => c.NewFloor).OrderBy(c => c.Thing != MomentThing.Drop).ToList()
            : cells.Where(c => (!c.NewFloor || c.Versus) && c.Named == "").Where((cell, i) => part == 0 || i % Parts == part - 1)
                .Concat(cells.Where(c => c.Named != "" && (part == 0 || part == Parts))).ToList();

        /// <summary>The cells that one of these names means, parted by commas; * stands for anything.</summary>
        internal static List<MomentCell> Named(IEnumerable<MomentCell> cells, string names)
        {
            var filter = new StepFilter(names);
            return cells.Where(cell => filter.IsSet && filter.Wants(cell.Name)).ToList();
        }

        /// <param name="offset">Frames from the phase to the thing.</param>
        /// <param name="early">The arcana had not come out yet when the thing came.</param>
        /// <param name="lineMs">One way of the line, if the run makes it long (-LatencyMs).</param>
        /// <param name="withItsCast">The arcana came out in the frame in which its cast began, as Flame Wolf, Mortal Coil and many leaps do (ExecuteSkill in their OnEnter). There is no
        /// frame before that at any picture rate, and that frame is as early as the thing can come (moments-4 2026-12-31_20-36-36, shot.strike-1.death.guest: "0 frames after the phase").</param>
        internal static bool Reached(MomentCell cell, int offset, bool early, int lineMs = 0, bool withItsCast = false) =>
            cell.Offset < 0 ? early || withItsCast && offset == 0 : !early && Math.Abs(offset - cell.Offset) <= MostOff(cell) + (HeardLater(cell) ? lineMs * 120 / 1000 : 0);

        private static bool HeardLater(MomentCell cell) => cell.Thing == MomentThing.Both || cell.OnItsOwnScreen;

        // The lance of a grab flies for a few frames, and the host hears a little later of what happens on a guest's screen, or when another wizard has begun.
        private static int MostOff(MomentCell cell) => cell.Thing == MomentThing.Grab || HeardLater(cell)
            ? cell.Thing == MomentThing.StallOwn || cell.Thing == MomentThing.StallFriend ? Later + StallMs * 120 / 1000 : Later : cell.Phase == MomentPhase.After ? 6 : 1;

        internal static int StallOf(MomentCell cell) => cell.Phase == MomentPhase.After ? 1500 : StallMs;
        internal static bool IsLongStall(MomentCell cell) => cell.Phase == MomentPhase.After
            && (cell.Thing == MomentThing.StallOwn || cell.Thing == MomentThing.StallFriend || cell.Thing == MomentThing.StallHost);
        internal const int StallMs = 250; // a screen that stood still says so only afterwards
        private const int Later = 15;     // frames: 0.12 s at the 120 of a suite

        /// <summary>So many cells missed their moment that the run proves too little: more than one in ten.</summary>
        internal static bool TooFew(int missed, int all) => all == 0 || missed * 10 > all;
    }
}
#endif
