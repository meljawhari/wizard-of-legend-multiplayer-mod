using System.IO;

namespace WolMultiplayer.Network
{
    internal enum StatusKind : byte { Burn, Slow, Shock, Poison, Chaos, Root, Charm, Lock, Weak, Harm, Tendril }

    internal struct EnemyStatus
    {
        internal const byte NoWizard = 0xFF;

        public ushort Enemy;    // or the slot of a wizard
        public bool OnWizard;
        public bool OnProp;     // a crate, an icicle and so on, known by the place where it first stood
        public float PropX, PropY;
        public StatusKind Kind;
        public byte Level;      // of a charm: 1 = it is faster, too (an empowered arrow); of Weak: the element (the game's ElementType)
        public byte By;         // the wizard whose hit it was, or NoWizard
        public string Category; // under which the game keeps its numbers: "Player0", "Enemy"
        public float RootSec;   // how long it is rooted, weak to an element (Weak) or takes more damage (Harm). The others last as long as their level says

        /// <summary>
        /// It ran already on the host, and is only made longer. A copy where it has just ended gets it back, but not as one that begins: a burn has a sound for that. A knight burnt
        /// on for 16 ms on the host, until the next fire came, and flared up again on both guests (moments-random, 108 s, four runs of 2026-12-29).
        /// </summary>
        public bool Again;

        /// <summary>Nothing is heard of it: on the host's screen it burnt before.</summary>
        public bool IsNoBeginning => Again || Runs;

        /// <summary>The kinds that the game plays a sound for as they begin or are made longer: PatchCheck (Statuses.cs) compares them with the game's code.</summary>
        internal static bool IsHeard(StatusKind kind) => kind == StatusKind.Burn || kind == StatusKind.Slow || kind == StatusKind.Poison || kind == StatusKind.Chaos;

        /// <summary>
        /// Whether the host heard it now. A burn is heard as it begins, a slow and poison each time they are made longer as well (SlowDotEffect.Refresh, until 1.9.3 taken for a burn:
        /// spells-air 2027-01-02_17-41-40, 160 on the host and 42 on the guest), and chaos only then: as it begins, its InitDotVars runs before its Init has noted where it is, and plays
        /// nothing (rehearsal of dying-status 2027-01-02_10-49-44). Every status and the game's code for it: coverage/status-sounds.tsv.
        /// </summary>
        internal bool SoundsNow => !Runs && (Kind == StatusKind.Slow || Kind == StatusKind.Poison || Kind == (Again ? StatusKind.Chaos : StatusKind.Burn));

        /// <summary>Whether the host tells of what a blow just brought. Not if something stronger of the same kind runs on: the game changes nothing then.</summary>
        internal static bool Counts(int running, int brought) => running <= brought;

        public int HeardMs;     // guest: when the word came. Not on the wire

        // For somebody who joins: it began before, and this much is left of it.
        public bool Runs;
        public byte Ticks;      // hits still to come; 0 for a slow or a root, which have none
        public float Sec;       // until the next of them, or until the end

        /// <summary>To somebody who was told that it runs: it is over on the host.</summary>
        public bool IsOver => Runs && Ticks == 0 && Sec == 0f;

        /// <summary>Told to everybody as it begins. The others only to who joins, for every screen sees what brings them.</summary>
        public bool ToAll => Kind <= StatusKind.Root || ByTouch;

        /// <summary>Its attack gives it to whom it touches, without a blow that anybody tells of. So the host tells of it on a wizard as well.</summary>
        public bool ByTouch => Kind >= StatusKind.Weak;
        public bool SaysHowLong => Kind == StatusKind.Root || Kind == StatusKind.Weak || Kind == StatusKind.Harm;
    }

    /// <summary>
    /// Whether a screen rolls for itself what a blow leaves behind: burn, freeze, slow, shock, poison, chaos, root. A guest does so only for a
    /// wizard, where the chances are those that the host named, and for a practice dummy that only this screen has: there the dice are
    /// the same on every screen (AttackRolls.OnDummy). Of everything else it is told.
    /// </summary>
    internal static class StatusDice
    {
        internal static bool MayRoll(bool connected, bool host, bool onWizard, bool onDummy) => !connected || host || onWizard || onDummy;
    }

    // EnemyStatus 0x4C, host to guests: a hit made an enemy burn, slow down and so on, or did so again; see EnemyStatusSync.
    //   [u16 enemy][u8 kind][u8 level][u8 wizard, 0xFF none][str category, at most 40], and for a root, a weakness (kind 8) and more damage (9), which wards give, [f32 seconds]
    // To a guest that has just arrived, about everything that runs already: kind + 128, + 64 if it is on a wizard, whose slot then stands
    // in place of the enemy; at the end also [u8 hits left][f32 seconds to the next, or to the end]. + 32: it is on a prop, and
    // [f32 x][f32 y] follow the category. Later once more with 0 hits and 0 seconds: it is over, perhaps before its time.
    // + 16: it ran already and is made longer. The wizard and the category are then those of the one that runs.
    // The hold of a Creeping Tendril is kind 10. What an attack gives by its touch (8 to 10) is told of a wizard too as it begins: + 64 without + 128.
    // A charm (kind 6) and a lock on arcana (7) go only to who has just arrived; everybody else sees the arrow, the relic or the nullifier that does it.
    // Uses no Unity type.
    internal static class EnemyStatusWire
    {
        private const int MostOfName = 40;
        private const byte LastElement = 6;
        private const byte RunsFlag = 128, WizardFlag = 64, PropFlag = 32, AgainFlag = 16;

        internal static byte[] Write(EnemyStatus status)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(status.Enemy);
                w.Write((byte)((byte)status.Kind | (status.Runs ? RunsFlag : 0) | (status.OnWizard ? WizardFlag : 0) | (status.OnProp ? PropFlag : 0) | (status.Again ? AgainFlag : 0)));
                w.Write(status.Level);
                w.Write(status.By);
                w.Write(status.Category);
                if (status.OnProp)
                {
                    w.Write(status.PropX);
                    w.Write(status.PropY);
                }
                if (status.SaysHowLong) w.Write(status.RootSec);
                if (status.Runs)
                {
                    w.Write(status.Ticks);
                    w.Write(status.Sec);
                }
                return ms.ToArray();
            }
        }

        internal static EnemyStatus Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                ushort on = r.ReadUInt16();
                byte kind = r.ReadByte();
                var status = new EnemyStatus
                {
                    Enemy = on, Kind = (StatusKind)(kind & ~(RunsFlag | WizardFlag | PropFlag | AgainFlag)), Again = (kind & AgainFlag) != 0, OnProp = (kind & PropFlag) != 0, Runs = (kind & RunsFlag) != 0, OnWizard = (kind & WizardFlag) != 0,
                    Level = r.ReadByte(), By = r.ReadByte(), Category = WireRead.Name(r, MostOfName)
                };
                if (status.Kind > StatusKind.Tendril || !status.ToAll && !status.Runs || status.Kind == StatusKind.Weak && status.Level > LastElement) throw new InvalidDataException($"status {status.Kind}");
                if (status.OnProp)
                {
                    if (status.OnWizard) throw new InvalidDataException("status: on a wizard and on a prop");
                    status.PropX = WireRead.Finite(r);
                    status.PropY = WireRead.Finite(r);
                }
                if (status.SaysHowLong) status.RootSec = WireRead.Finite(r);
                if (status.Runs)
                {
                    status.Ticks = r.ReadByte();
                    status.Sec = WireRead.Finite(r);
                }
                if (ms.Position != ms.Length) throw new InvalidDataException("status: bytes left over");
                return status;
            }
        }
    }
}
