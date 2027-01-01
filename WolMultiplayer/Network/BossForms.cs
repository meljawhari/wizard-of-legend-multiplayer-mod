namespace WolMultiplayer.Network
{
    // The forms of the last boss on a guest's screen. Between two of them he falls ("Dead") and makes an entrance
    // ("Intro"), and the game goes to the next form only if the one came right after the other. Without a speech in
    // between, the fall lasts a single frame on the host, and most messages about his state miss it.
    // No Unity types: the unit tests link this file.
    internal static class BossForms
    {
        // The byte of the fight: form and third form (BossFightJoin) in bits 0-2, the speeches in 3-5, and:
        internal const byte Intro = 64; // his first intro runs. Whoever is there sees it, also a guest that is behind
        internal const byte Beaten = 128; // he fell while a wizard still stood: the room is won
        private const int SpeechShift = 3, MostSpeeches = 7;

        /// <summary>The host is past the fight, so past everything that the boss says.</summary>
        internal const byte AllSaid = Beaten | MostSpeeches << SpeechShift;

        /// <summary>Whether a host can say this: a boss that is beaten fights in no form and makes no entrance.</summary>
        internal static bool CanBe(byte fight) => (fight & Beaten) == 0 || (fight & (Intro | 7)) == 0;

        /// <summary>The boss lies there on this screen. The game counts a room as won unless all wizards lie there too, and each screen counted for itself:
        /// the boss's fall comes later to a guest than the wizards', so a boss that fell a moment before the last wizard was won on the host only, with title,
        /// confetti, fanfare and chest (soak-coop-3p 2026-12-29_22-02-08, 1374.9 s). A guest goes by the host's word.</summary>
        /// <param name="hostsFight">Null: no guest.</param>
        /// <param name="formsFollow">The last boss only falls between two forms. The host has no word for that; CatchUp puts a form right.</param>
        internal static bool IsWon(byte? hostsFight, bool formsFollow, int lying, int wizards) =>
            hostsFight == null || formsFollow ? lying != wizards : (hostsFight.Value & Beaten) != 0;

        /// <summary>How many speeches of the boss the host is through with, added to what it tells of the fight.</summary>
        internal static byte WithSpeeches(byte fight, int speeches) =>
            (byte)(fight | WireFit.Byte("speeches of a boss", speeches, MostSpeeches) << SpeechShift);

        internal static int Speeches(byte fight) => fight >> SpeechShift & MostSpeeches;

        /// <summary>A speech is over on a guest once it is on the host. A guest that has read it already waits for that,
        /// but not when the host's boss fights without having spoken.</summary>
        internal static bool SpeechIsOver(byte hostsFight, int ownSpeeches, bool read) =>
            Speeches(hostsFight) > ownSpeeches || (read && (hostsFight & 3) != 0);

        /// <summary>A guest that has not met the boss, by the host's word of the fight: the intro is over without it, or it came in the
        /// middle of one. False: its screen is only behind, and the intro is still to come there.</summary>
        internal static bool MissedTheIntro(byte hostsFight) => (hostsFight & Intro) == 0;

        /// <summary>How long a guest's intro may go on in the host's fight. The ends of an intro that both saw were 22 to 25 ms apart; a word
        /// of the host that is lost once comes a round trip later, up to 200 ms here.</summary>
        internal const float MostLateSec = 0.25f;

        /// <summary>The boss fights on the host already, in the form that this guest's intro leads to or a later one, and can
        /// hit the wizard that the intro still holds.</summary>
        internal static bool IntroIsLate(byte hostsFight, int leadsTo, float fightsForSec) =>
            (hostsFight & 3) >= leadsTo && fightsForSec > MostLateSec;

        /// <summary>A guest that joined while the boss speaks or makes an entrance: the game holds every wizard on the host, also this one's,
        /// but nothing holds it here. It would walk about and be pulled back all the time.</summary>
        /// <param name="hostHoldsForSec">Since when the host's copy of the own wizard has neither stood free nor walked.</param>
        internal static bool IsHeld(bool held, bool waiting, bool ownIsFree, bool hostIsFree, float hostHoldsForSec) =>
            waiting && !hostIsFree && (held || ownIsFree && hostHoldsForSec >= HeldAfterSec);

        internal const float HeldAfterSec = 0.5f; // longer than the news of an own cast is on its way

        internal const string Fall = "Dead", Entrance = "Intro", Shielding = "FinalBossChaosShield";

        /// <summary>The host's state follows a dash of the last form, which leaves him shown and airborne. The
        /// host's dash is often over within one frame, and no message tells of it.</summary>
        internal static bool AfterADash(bool lastForm, string next) =>
            lastForm && next.StartsWith("FinalBossSuper", System.StringComparison.Ordinal);

        /// <summary>His armor is off, and it breaks for all to see once more: as he evades after his great attack. Mostly he gets ready before the next one and puts it on again,
        /// but not if he is near his target then.</summary>
        internal static bool BreaksAgain(bool firstForm, bool afterHisGreatAttack, string next) => !firstForm && afterHisGreatAttack && next == "Dash";

        /// <summary>He dashes if his target is further away than this.</summary>
        internal static float DashRange(bool leftOutOnHost) => leftOutOnHost ? float.MaxValue : -1f;

        /// <summary>He evades out of a combo: the host's boss went through a portal to the middle and calls his shield.
        /// The copy does it at the host's word alone (LastBossPuppet.EvadePrefix).</summary>
        internal static bool Evades(bool stunned, bool firstForm, string next) => stunned && firstForm && next == Shielding;

        /// <summary>First form: he did not walk to where he is between these two states of the host's.</summary>
        internal static bool Evaded(string before, string next) => before == "Hurt" && next == Shielding;

        /// <summary>He makes an entrance out of the fight, so he fell and no message told of it.</summary>
        internal static bool FellUnseen(string? state, string next, bool fights) =>
            fights && next == Entrance && state != Fall;

        /// <summary>The host's boss fights in a later form. A fall that shows here comes first.</summary>
        /// <param name="hostForm">0: he does not fight there now.</param>
        internal static bool IsBehind(int hostForm, int ownForm, string? state, bool begun) =>
            begun && hostForm > ownForm && state != Fall && state != Entrance;

        /// <summary>In his first form he has no armor and a blow can stun him, but none pushes him: the state that calls his shield says so.
        /// In the later forms a blow pushes him as long as the armor is off, whatever is left of a shield.</summary>
        internal static bool StandsFirm(bool firstForm, bool armorOff) => firstForm && armorOff;

        /// <summary>In his last form he has an outline for as long as the armor is on. Only the state between two rounds of attacks draws it,
        /// so who comes in the middle of a round did not see it until the next (boss-sync-last3 2026-12-28_01-05-18_L1, 6.5 s).</summary>
        internal static bool HasOutline(bool lastForm, bool armorOff, string? state) =>
            lastForm && !armorOff && state != Fall && state != Entrance;

        /// <summary>The stance in which the last boss draws the outline of his armor.</summary>
        internal const string Stance = "Ready";
        /// <summary>The outline fades in for so long (Entity.FlashInOutline), and a fall that comes before the end puts it out. Else it stays while he lies there and gets up.</summary>
        internal const int GlowFadesInMs = 80;

        /// <summary>Whether he glows as he falls between two forms. His copy stood half as long as the host's before the killing blow, and lay there dark for 1.6 s while the
        /// host's glowed (last-boss-3 2027-01-01_05-35-27, 51.2 s). So every screen goes by how long the host's stood. Null: as the game leaves it.</summary>
        /// <param name="formsFollow">False: this is his last fall, and the game puts it out.</param>
        /// <param name="glowedBefore">It was there as he took that stance, so none faded in.</param>
        internal static bool? GlowsOn(bool formsFollow, string? before, bool glowedBefore, int stoodMs) =>
            formsFollow && before == Stance && !glowedBefore ? stoodMs >= GlowFadesInMs : (bool?)null;

        /// <summary>One blow that goes through his shield kills him, and the host's shield is gone with him. The copy keeps its own until it falls too: it would
        /// burst before that. By the time that the message goes out he may lie there or be up again, and his health grows.</summary>
        internal static bool FallsWithHisShield(int hp, int shield, string hostState, string? ownState) =>
            shield == 0 && (hp <= 0 || hostState is Fall or Entrance && ownState is not (Fall or Entrance));

        /// <summary>He goes on behind a shield that he called while this guest was not there to see it.</summary>
        /// <param name="firstForm">Only then does he call one. What was left of its number as he fell stays with him in his next forms, with nothing around him.</param>
        /// <param name="shieldThen">When the host's state began.</param>
        /// <param name="shieldNow">0: it broke since then, and would break again here.</param>
        internal static bool LacksBarrier(bool firstForm, string next, bool hasBarrier, int shieldThen, int shieldNow) =>
            firstForm && !hasBarrier && shieldThen > 0 && shieldNow > 0 && next != Shielding && next != Fall && next != Entrance;
    }
}
