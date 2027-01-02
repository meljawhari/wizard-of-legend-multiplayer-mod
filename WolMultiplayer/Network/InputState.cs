using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace WolMultiplayer.Network
{
    /// <summary>What a player's own device and options say about aiming; dashes, melee steps and leaps depend on it.
    /// InMenu: that player is in a menu or a dialogue of the own screen (MenuStance).
    /// FastRun: the own wizard got fast in its present or last run (RunSlide). WindsUp, Holds: it casts an arcana that charges, and has not raised
    /// its arm yet, or holds it (HoldTells). Holds alone, or both, of a swing that charges: it does so, or it went off charged (ChargeRule). Both are no held arcana in the hand: ask HoldRule.</summary>
    [System.Flags]
    public enum AimOptions : byte { None = 0, Gamepad = 1, MouseAim = 2, MouseDash = 4, LockAim = 8, InMenu = 16, FastRun = 32, WindsUp = 64, Holds = 128 }

    /// <summary>
    /// Snapshot of one player's input for a single frame. Goes over the network in an InputStreams message.
    /// </summary>
    public class InputState
    {
        // Wire: [u8 slot][u16 seq][f32 move.x][f32 move.y][f32 aim.x][f32 aim.y]
        //       [u16 held][u16 pressed][u16 released][u8 aim options][u8 mouse distance * 32]
        //       [u8 shot][u32 rest of a swing's name][u16 its direction, a full turn = 65536][u48 hand][u8 cut][u8 0, or the run out of a cast: see RunOut][u8 where it looks: see Looks][2 * s8 which way it ran last: see StopWay]
        // Bit i of a mask = InputCapture.GameplayActions[i]; unknown bits are ignored.
        public const int WireSize = 45;

        // WHICH player this input drives: the host relays the inputs of up to 3 guests, and each
        // guest needs every OTHER player's stream for its puppets.
        public byte Slot;
        // Counts sent frames, wraps. On the host, RemoteInputs[slot].Seq is the frame whose
        // movement the simulation currently uses.
        public ushort Seq;
        public Vector2 MoveVector;
        // Real aim (mouse-aware) — attacks fire toward this. Approximating aim
        // with MoveVector made stationary attacks fire in a garbage direction.
        public Vector2 AimVector;
        public AimOptions Options;
        // From the wizard to the mouse pointer. The game compares it with 2.25 at most, so the
        // 8 units that fit the byte are enough.
        public float MouseDistance;
        internal const float MostDistance = 7.9f;
        // The last shot of the own wizard's volley, counted from 1, and which way it went (ToldShots). 0 = none.
        // With bit 64: how often its Chaos Ball has beaten (HeldBeats). With bit 128 alone: the name of its last swing (ToldSwings).
        public byte Shot;
        // With the name of a swing in Shot: the rest of it (SwingCount.NameOf). Else it says nothing.
        public uint ShotMore;
        public Vector2 ShotWay;
        /// <summary>The whole name of the last swing, or what else Shot says.</summary>
        internal ulong ShotWord => SwingCount.IsName(Shot) ? (ulong)ShotMore << 8 | Shot : Shot;
        // Of a remote wizard: how many Chaos Balls those words have begun so far (ToldBeats.Count). Not sent.
        internal byte Balls;
        // The last cast of the own wizard and which hand it struck with (HandWord). 0 = none.
        public ulong Hand;
        // The cast that this one cut short, and how many steps it had made (CutWord). 0 = none.
        public byte Cut;
        // The last cast out of which the own wizard ran, and which way (see RunOut).
        internal RunOut Ran;
        // With the stick at rest: which way the own wizard ran in the last picture before that (RunSlide). 0 = it did not run then.
        internal Vector2 StopWay;
        public HashSet<string> HeldButtons = new HashSet<string>();
        public HashSet<string> PressedButtons = new HashSet<string>();
        public HashSet<string> ReleasedButtons = new HashSet<string>();
        // With a release: how many casts the own wizard began while that button was down (the first skill button, if
        // several go up at once). Else with a press: 0 if the own wizard did not cast with it at once, else 1 and one
        // more for each shot of the volley that this cast cut short (see VolleyShots). Goes with the presses
        // and releases of InputStreams, which are repeated until they arrive.
        // ByFallen instead: on the player's own screen this wizard lies there, and its ghost gets the press.
        public byte Casts;
        // A press with which the wizard cast in the very frame in which it fell was the wizard's (IsOfGhost).
        internal const byte ByFallen = 255, MostCasts = ByFallen - 1; // the second: that many or more

        /// <summary>The own wizard lies there. castWithIt: it has cast with this very press, so it still stood then.</summary>
        internal static bool IsOfGhost(bool fallen, bool castWithIt) => fallen && !castWithIt;
        // Added to Casts of a press alone: it used the signature on the player's own screen. The news of the full meter can come later than the press.
        // Three bits say which button that was, for two can go down at once; what is left counts to 15.
        private const byte Signs = 128;
        private const int SkillShift = 4, MostWithIt = 15;
        // With a press in the frame of a release: what Casts would say of that press alone.
        public byte Beside;
        // Goes with them too: the last pull into a room that locked which the own wizard had behind it (PullsMet).
        public byte Pulls;
        // Goes with a press too: the number of the loadout that the player's own wizard had (PlayerConfig.Number), 0 = not said.
        // In the upper half of the pressed buttons (InputStreams), which the eight buttons leave free.
        public byte Loadout;
        // Goes with a press too: where the player's own wizard looked, 1 + FacingDirection, 0 = not said (PressFacing). With PressLook.AtRest: it did not aim. PointerNear: how close the pointer was.
        public byte Faces;
        // The same in every input: where the player's own wizard looks now. A cast that goes by the walking stick asks again as it goes on (PressLook).
        // Beside that, for the cast that Shot names: how close the pointer was as it began (PointerNear), and with PressLook.AtRest that it had no aim.
        public byte Looks;
        // From a guest: the number of the last blow that has stunned or frozen its wizard on its own screen. The host puts in its place, for the
        // other guests, that of the last one it gave this wizard, if they may not have heard of it yet (NetManager.FreshBlow). 0 = none.
        public ushort Blow;

        // What the other guests' copies of a wizard may do. World actions run once, on the host: a
        // copy that also pressed Interact or Confirm would open the chest a second time.
        internal static readonly ushort PuppetButtons = (ushort)~(Bit("Interact") | Bit("Confirm"));

        internal void Write(BinaryWriter w, ushort allowed)
        {
            w.Write(Slot);
            w.Write(Seq);
            WriteDirection(w, MoveVector);
            WriteDirection(w, AimVector);
            w.Write((ushort)(MaskOf(HeldButtons) & allowed));
            w.Write((ushort)(MaskOf(PressedButtons) & allowed));
            w.Write((ushort)(MaskOf(ReleasedButtons) & allowed));
            w.Write((byte)Options);
            w.Write((byte)System.Math.Min(255f, MouseDistance * 32f));
            w.Write(Shot);
            w.Write(ShotMore);
            w.Write((ushort)(int)System.Math.Round(System.Math.Atan2(ShotWay.y, ShotWay.x) / FullTurn * 65536.0));
            HandWord.Write(w, Hand);
            w.Write(Cut);
            Ran.Write(w);
            w.Write(Looks);
            RunOut.WriteWay(w, StopWay);
        }

        // Vectors come out finite and at most 1 long, whatever was sent.
        internal static InputState Read(BinaryReader r)
        {
            var state = new InputState();
            state.ReadFrom(r);
            return state;
        }

        /// <summary>The same into one that is there already. Its three sets are filled anew.</summary>
        internal void ReadFrom(BinaryReader r)
        {
            Slot = r.ReadByte();
            Seq = r.ReadUInt16();
            MoveVector = ReadDirection(r);
            AimVector = ReadDirection(r);
            Fill(HeldButtons, r.ReadUInt16());
            Fill(PressedButtons, r.ReadUInt16());
            Fill(ReleasedButtons, r.ReadUInt16());
            Options = (AimOptions)r.ReadByte();
            MouseDistance = r.ReadByte() / 32f;
            Shot = r.ReadByte();
            ShotMore = r.ReadUInt32();
            ShotWay = WayOf(r.ReadUInt16());
            Hand = HandWord.Read(r);
            Cut = r.ReadByte();
            Ran = RunOut.Read(r);
            Looks = r.ReadByte();
            StopWay = RunOut.ReadWay(r);
        }

        private const double FullTurn = 2.0 * System.Math.PI;

        private static Vector2 WayOf(ushort turn) =>
            new Vector2((float)System.Math.Cos(turn / 65536.0 * FullTurn), (float)System.Math.Sin(turn / 65536.0 * FullTurn));

        internal static void WriteDirection(BinaryWriter w, Vector2 direction)
        {
            w.Write(direction.x);
            w.Write(direction.y);
        }

        internal static Vector2 ReadDirection(BinaryReader r)
        {
            float x = r.ReadSingle(), y = r.ReadSingle();
            double length = System.Math.Sqrt((double)x * x + (double)y * y);
            if (double.IsNaN(length) || double.IsInfinity(length)) return new Vector2(0f, 0f);
            if (length <= 1.0) return new Vector2(x, y);
            return new Vector2((float)(x / length), (float)(y / length));
        }

        internal const int Skills = 6; // the first of InputCapture.GameplayActions

        // Notes the number of the input for each skill button that it presses.
        internal static void NotePresses(ushort[] skills, ushort pressed, ushort seq)
        {
            for (int skill = 0; skill < Skills; skill++)
                if ((pressed & (1 << skill)) != 0) skills[skill] = seq;
        }

        /// <summary>
        /// The skill buttons that the others still hold down and that this input neither holds nor lets go: a menu took them. down: what they hold, before this input and after it.
        /// A receiver lets go of them as well (InputStreams.LetGo), but cannot know how many casts were made, and a copy that was a picture late left the last swing out.
        /// </summary>
        internal static ushort GoneUnsaid(ref ushort down, ushort pressed, ushort released, ushort held)
        {
            var gone = (ushort)(down & ~pressed & ~released & ~held & ((1 << Skills) - 1));
            down = (ushort)(held | pressed & ~released);
            return gone;
        }

        /// <summary>The first skill button in this mask, or -1.</summary>
        internal static int FirstSkill(ushort buttons)
        {
            for (int skill = 0; skill < Skills; skill++)
                if ((buttons & (1 << skill)) != 0) return skill;
            return -1;
        }

        /// <summary>What the first press of a skill button did, as <see cref="Casts"/> says it of a press alone.</summary>
        internal static byte OfPress(ushort released, byte casts, byte beside) =>
            casts == ByFallen || FirstSkill(released) < 0 ? casts : beside;

        /// <summary>The skill button that <see cref="Casts"/> is about, or -1.</summary>
        internal static int CountsCasts(ushort pressed, ushort released)
        {
            int up = FirstSkill(released);
            return up >= 0 ? up : FirstSkill(pressed);
        }

        /// <summary><see cref="Casts"/> of a press. cutShots: what the volley that it cut short had fired by then.</summary>
        internal static int CastByPress(bool cast, int cutShots) => cast ? System.Math.Min(Signs - 2, 1 + cutShots) : 0;

        /// <summary><see cref="Casts"/> of a press, or of a press and a release, with the word that it used the signature.</summary>
        /// <param name="begins">False with the relic that gives health for a full meter: that use is no cast, and the button counts as ever. Told as one, the press of
        /// a wizard that was in another cast stayed down on the other screens until that was over, and they cast alone (relics-3 2026-12-28_18-04-12, 40.9 and 115.2 s).</param>
        internal static byte Signed(ushort released, byte casts, int skill, bool begins = true) =>
            casts == ByFallen || FirstSkill(released) >= 0 ? casts : (byte)(Signs | skill << SkillShift | System.Math.Min(System.Math.Max((int)casts, begins ? 1 : 0), MostWithIt));

        /// <summary><see cref="Casts"/> without that word. signs: the button that used the signature, or -1.</summary>
        internal static byte Unsigned(ushort released, byte casts, out int signs)
        {
            signs = -1;
            if (casts == ByFallen || FirstSkill(released) >= 0 || (casts & Signs) == 0) return casts;
            if (IsToSign(released, casts))
            {
                signs = casts & MostWithIt;
                return 0;
            }
            int skill = casts >> SkillShift & 7;
            if (skill < Skills) signs = skill;
            return (byte)(casts & MostWithIt);
        }

        // In place of the button, which is in the lower half then: with a button there the byte is never ByFallen.
        private const int NotYet = 7;

        /// <summary><see cref="Casts"/> of a press alone in the air: it is the signature, but that begins only after the dash, if the button is still down then. Told as a cast, the
        /// others held the button down until the end of the dash and cast a signature that its player, who had tapped, never saw (moments-random-fight 2026-12-31_01-03-25, 227.3 s).</summary>
        internal static byte ToSign(int skill) => (byte)(Signs | NotYet << SkillShift | skill);

        internal static bool IsToSign(ushort released, byte casts) =>
            FirstSkill(released) < 0 && casts >> SkillShift == (Signs >> SkillShift | NotYet) && (casts & MostWithIt) < Skills;

        // In place of the button: no skill has this number, and with 7 the byte could be ByFallen.
        private const int PlainDash = 6;

        /// <summary><see cref="Casts"/> of a press alone, with the word that it was a dash during its cooldown on the player's own screen: a plain one (ColdDashes).</summary>
        internal static byte Plain(ushort released, byte casts) => casts == 0 || casts == ByFallen || FirstSkill(released) >= 0 || (casts & Signs) != 0
            ? casts : (byte)(Signs | PlainDash << SkillShift | System.Math.Min((int)casts, MostWithIt));

        internal static bool IsPlain(ushort released, byte casts) => FirstSkill(released) < 0 && casts >> SkillShift == (Signs >> SkillShift | PlainDash);

        /// <summary><see cref="Casts"/> without the word of a signature; that of a plain dash stays.</summary>
        internal static byte WithoutSignature(ushort released, byte casts) => IsPlain(released, casts) ? casts : Unsigned(released, casts, out _);

        private static int Bit(string action)
        {
            int i = System.Array.IndexOf(InputCapture.GameplayActions, action);
            return i < 0 ? 0 : 1 << i;
        }

        internal static ushort MaskOf(HashSet<string> set)
        {
            int mask = 0;
            foreach (var action in set) mask |= Bit(action);
            return (ushort)mask;
        }

        internal static HashSet<string> ToSet(ushort mask)
        {
            var set = new HashSet<string>();
            Fill(set, mask);
            return set;
        }

        private static void Fill(HashSet<string> set, ushort mask)
        {
            set.Clear();
            var actions = InputCapture.GameplayActions;
            for (int i = 0; i < actions.Length; i++)
                if ((mask & (1 << i)) != 0) set.Add(actions[i]);
        }
    }
}
