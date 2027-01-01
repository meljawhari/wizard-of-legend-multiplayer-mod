#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    // relic-kinds-1 and -2: which relic is played with which arcana, how, and by what one sees that the relic did something with it. The pairs that the sweep of the
    // relics carries but does not judge: coverage/relic-kinds.tsv names the scenario for each. Uses no Unity type: unit tests.
    internal static class RelicKindsPlan
    {
        // How the step is played.
        internal const string Tap = "tap", Hold = "hold", TapUntil = "tap until", Shot = "shot in the way", Cast = "cast", Signature = "signature", Chance = "cast until",
            Again = "cast often", ThenBasic = "then basic", ThenDash = "then dash", ThenOther = "then other", ThenKill = "then kill", Dashes = "dashes", KillThenDashes = "kill, then dashes",
            MinionKill = "minion kills";
        // What one sees it by (KindsLook.Of).
        internal const string Swings = "swings", Combo = "combo", Shots = "shots", PutOut = "put out", Damage = "damage", Crit = "crit", Empowered = "empowered", Rest = "rest",
            CastsReady = "ready", Buff = "buff", Minions = "minions", Life = "life", Health = "health";

        internal const string OtherArcana = "ShootFireArc"; // the one of ThenOther

        internal sealed class Row
        {
            internal int Part;
            internal string Relic = "", Arcana = "", How = "", Watch = "";
            internal float Least; // so far from the same without the relic; less than 0: it must be smaller

            /// <summary>Rows with the same have the same step without a relic.</summary>
            internal string Plain => (How == KillThenDashes ? Dashes : How == TapUntil ? Tap : How) + " " + Arcana;

            /// <summary>Without the relic there is none.</summary>
            internal bool NeedsPlain => Watch != Shots && Watch != PutOut;

            internal bool ByChance => How == Chance || How == ThenOther || How == TapUntil || How == Shot;
        }

        internal const string HeldOnce = "FireBounceBasic"; // most basic arcana, Wind Slash too, go on without that relic while the button is down (autoHoldStat)
        internal const string Basic = "WindSlashBasic", Fireball = "ShootFireball", Minion = "UseWindMinion";

        private static Row New(int part, string relic, string arcana, string how, string watch, float least) =>
            new Row { Part = part, Relic = relic, Arcana = arcana, How = how, Watch = watch, Least = least };

        internal static readonly Row[] Rows =
        {
            New(1, "AttackSpeedItem", Basic, Tap, Swings, 2f), // faster, and no pause after a combo
            New(1, "AutoBasicCombo", HeldOnce, Hold, Swings, 2f), // else one stroke for each press
            New(1, "ExtraBasicCombo", Basic, Tap, Combo, 1f),
            New(1, "OnBasicAirTwisterItem", Basic, TapUntil, Shots, 1f),
            New(1, "OnBasicEarthDrillItem", Basic, TapUntil, Shots, 1f),
            New(1, "OnBasicFireArcItem", Basic, TapUntil, Shots, 1f),
            New(1, "OnBasicLightningStrikeItem", Basic, TapUntil, Shots, 1f),
            New(1, "OnBasicWaterShotItem", Basic, TapUntil, Shots, 1f),
            New(1, "MeleeBasicNegatesProjectiles", Basic, Shot, PutOut, 1f),
            New(1, "BaseJumpSkillDamageUp", "UseEarthJump", Cast, Damage, 1f),
            New(1, "IncreaseBuffDuration", "Berserk", Cast, Buff, 0.5f),
            New(1, "IncreaseWaveSize", Fireball, Signature, Crit, 0.5f),
            New(1, "EnhanceDash", "FireDash", Cast, Empowered, 1f),
            New(1, "ExtraSkillCharge", "Dash", Dashes, CastsReady, 1f),
            New(1, "FreeDashChargesOnKillChance", "Dash", KillThenDashes, CastsReady, 2f),
            New(2, "SummonCDItem", Minion, Cast, Rest, -0.4f),
            New(2, "SummonCountItem", Minion, Cast, Minions, 1f),
            New(2, "SummonDamageItem", Minion, Cast, Damage, 1f),
            New(2, "SummonDurationItem", Minion, Cast, Life, 1f),
            New(2, "SummonDamageDurationUpCooldownUp", Minion, Cast, Life, 1f),
            New(2, "SummonHealthItem", Minion, Again, Minions, 1f), // its number: how many a wizard may have at once
            New(2, "SummonVampiricItem", Minion, MinionKill, Health, 1f),
            New(3, "AltElementLowersCD", Fireball, ThenBasic, Rest, -1f),
            New(3, "DashCancelLowersCD", Fireball, ThenDash, Rest, -0.8f),
            New(3, "KillsLowerCDs", Fireball, ThenKill, Rest, -1f),
            New(3, "MagicianHat", Fireball, Chance, Rest, -0.5f),
            New(3, "MagicianSet", Fireball, Chance, Rest, -0.5f),
            New(3, "ResetCDChance", Fireball, Chance, Rest, -0.5f),
            New(3, "WaterArcanaCountItem", Fireball, ThenOther, Rest, -0.5f),
        };

        /// <summary>"" or why this step proves nothing: what the relic does was not to be seen on the host.</summary>
        internal static string Unmoved(Row row, KindsLook with, KindsLook? plain)
        {
            float had = plain == null ? 0f : plain.Of(row.Watch), has = with.Of(row.Watch);
            if (had >= 0f && has >= 0f && (row.Least < 0f ? has - had <= row.Least : has - had >= row.Least)) return "";
            return $"proves nothing: {row.Watch} {KindsLook.Text(has)} with the relic, {KindsLook.Text(had)} without it";
        }
    }

    /// <summary>What one screen saw of the caster in a step of relic-kinds. The clocks are its own: only how long something took goes over.</summary>
    internal sealed class KindsLook
    {
        internal sealed class OneCast
        {
            internal float Rest = -1f; // from its beginning until it is ready again; -1: not seen to the end
            internal bool Empowered, Ready;
            internal int Damage;
            internal float Crit;
        }

        internal const float SameSec = 0.35f, SameLife = 0.6f;
        internal const int ManyCharges = 50; // the relic that gives free dashes gives 99

        /// <summary>
        /// A row of dashes is over once the last has its charge back. A dash rests for 4.0 s, and the look was over about 4.0 s after the first: the charge came back in that
        /// moment, and only one screen had seen it (relic-kinds-1 2026-12-29_01-42-16, 276.6 s).
        /// </summary>
        /// <param name="resting">The last dash was not seen ready again.</param>
        /// <param name="most">So many charges it holds. With the free ones it would rest for as long as they last.</param>
        internal static bool DashesGoOn(float since, float taps, bool resting, int most) => since < taps || resting && most < ManyCharges;

        internal readonly List<OneCast> Casts = new List<OneCast>();
        internal int Round = -1, Swings, Combo, Shots, PutOut, Minions, Health, Charges;
        internal float Buff, CritSec, Life;
        internal bool Busy;

        /// <summary>One number for what a row watches; -1: there is none.</summary>
        internal float Of(string what)
        {
            var rests = Casts.Where(c => c.Rest >= 0f).Select(c => c.Rest).ToList();
            switch (what)
            {
                case RelicKindsPlan.Swings: return Swings;
                case RelicKindsPlan.Combo: return Combo;
                case RelicKindsPlan.Shots: return Shots;
                case RelicKindsPlan.PutOut: return PutOut;
                case RelicKindsPlan.Minions: return Minions;
                case RelicKindsPlan.Health: return Health;
                case RelicKindsPlan.Buff: return Buff;
                case RelicKindsPlan.Life: return Life > 0f ? Life : -1f;
                case RelicKindsPlan.CastsReady: return Casts.Count(c => c.Ready);
                case RelicKindsPlan.Rest: return rests.Count == 0 ? -1f : rests.Min();
                case RelicKindsPlan.Damage: return Casts.Count == 0 ? -1f : Casts.Max(c => c.Damage);
                case RelicKindsPlan.Crit: return Casts.Count == 0 ? -1f : Casts.Max(c => c.Crit);
                case RelicKindsPlan.Empowered: return Casts.Count(c => c.Empowered);
                default: throw new ArgumentException(what);
            }
        }

        /// <summary>Where the two screens do not agree. A button that is let go in the middle of a combo may end it one stroke earlier on one of them.</summary>
        internal static List<string> Differences(KindsLook host, KindsLook guest)
        {
            var found = new List<string>();
            void Same(string what, float a, float b, float within)
            {
                if (Math.Abs(a - b) > within + 0.001f) found.Add($"{what} {Text(a)} on the host, {Text(b)} on the guest");
            }
            Same("swings", host.Swings, guest.Swings, 1f);
            Same("longest combo", host.Combo, guest.Combo, 0f);
            Same("shots of the relic", host.Shots, guest.Shots, 0f);
            // Whether a shot is met by the last or the next stroke may differ, but not that shots are put out.
            if (host.PutOut > 0 != guest.PutOut > 0) Same("shots put out", host.PutOut, guest.PutOut, 0f);
            Same("most minions at once", host.Minions, guest.Minions, 0f);
            Same("health", host.Health, guest.Health, 0f);
            Same("charges", host.Charges, guest.Charges, 0f);
            Same("seconds of the buff", host.Buff, guest.Buff, SameSec);
            Same("seconds of the critical chance", host.CritSec, guest.CritSec, SameSec);
            Same("seconds of a minion", host.Life, guest.Life, SameLife);
            Same("casts", host.Casts.Count, guest.Casts.Count, 0f);
            for (int i = 0; i < host.Casts.Count && i < guest.Casts.Count; i++)
            {
                OneCast a = host.Casts[i], b = guest.Casts[i];
                string cast = $"cast {i + 1}: ";
                if (a.Rest >= 0f != b.Rest >= 0f) found.Add($"{cast}ready again only on the {(a.Rest >= 0f ? "host" : "guest")}");
                else Same(cast + "seconds until it is ready again", a.Rest, b.Rest, SameSec);
                Same(cast + "empowered", a.Empowered ? 1f : 0f, b.Empowered ? 1f : 0f, 0f);
                Same(cast + "a charge for it", a.Ready ? 1f : 0f, b.Ready ? 1f : 0f, 0f);
                Same(cast + "damage", a.Damage, b.Damage, 0f);
                Same(cast + "critical chance", a.Crit, b.Crit, 0.01f);
            }
            return found;
        }

        internal static string Text(float number) => number.ToString("0.##", CultureInfo.InvariantCulture);

        // Goes through a file of the test, whose own sign between two parts is "|".
        public override string ToString() => string.Join(" ", new[] { Round, Busy ? 1 : 0, Swings, Combo, Shots, PutOut, Minions, Health, Charges }.Select(n => n.ToString(CultureInfo.InvariantCulture))
            .Concat(new[] { Buff, CritSec, Life }.Select(Text))
            .Concat(Casts.Select(c => string.Join("/", new[] { Text(c.Rest), c.Empowered ? "1" : "0", c.Ready ? "1" : "0", Text(c.Damage), Text(c.Crit) }))).ToArray());

        /// <summary>Null: this is no look.</summary>
        internal static KindsLook? Read(string text)
        {
            string[] parts = text.Split(' ');
            if (parts.Length < 12) return null;
            int Whole(int i) => int.Parse(parts[i], CultureInfo.InvariantCulture);
            float Number(string s) => float.Parse(s, CultureInfo.InvariantCulture);
            var look = new KindsLook
            {
                Round = Whole(0), Busy = Whole(1) == 1, Swings = Whole(2), Combo = Whole(3), Shots = Whole(4), PutOut = Whole(5), Minions = Whole(6), Health = Whole(7), Charges = Whole(8),
                Buff = Number(parts[9]), CritSec = Number(parts[10]), Life = Number(parts[11]),
            };
            foreach (string[] c in parts.Skip(12).Select(p => p.Split('/')))
                look.Casts.Add(new OneCast { Rest = Number(c[0]), Empowered = c[1] == "1", Ready = c[2] == "1", Damage = (int)Number(c[3]), Crit = Number(c[4]) });
            return look;
        }

        internal string Told => $"swings {Swings}, combo {Combo}, shots {Shots}, put out {PutOut}, minions {Minions}, health {Health}, charges {Charges}, buff {Text(Buff)} s, "
            + $"critical for {Text(CritSec)} s, minion's life {Text(Life)} s, casts (ready again after s/empowered/had a charge/damage/critical chance) "
            + string.Join(" ", Casts.Select(c => $"{Text(c.Rest)}/{(c.Empowered ? 1 : 0)}/{(c.Ready ? 1 : 0)}/{c.Damage}/{Text(c.Crit)}").ToArray());
    }
}
#endif
