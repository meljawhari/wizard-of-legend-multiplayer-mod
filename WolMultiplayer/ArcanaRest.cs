using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Whoever comes back into a run gets new wizards on their screen, whose arcana are all ready. On the host those cast a moment ago
    // still rest: it refused the next cast of the one that came back, while their own screen showed it, and that began the whole
    // cooldown there. And a friend's button that did nothing for the friend made the copy cast.
    // The same after a long frame of the host, whose clocks are behind then (LostTimeSync).
    // A buff that a friend cast before showed nothing there either: no glow, no lightning at its casts, and what it washes off its wizard stayed.
    // So the host says how long each has to rest yet, once the guest stands on the floor. Arcana with charges go by PlayerState (SkillCharges).
    // What a guest reckons by itself after a long frame is not exact: the engine counts a third of a second of it in one piece, and what begins in that piece begins at its end;
    // a cast that waits for its button ends on the host only when the guest's game goes on; the cooldown of seekers begins by the host's word. In stood-clocks 2026-12-29_05-13-11
    // that made 0.3 to 1.3 s. So the host says it again: to a guest whose game stood still, and as the cooldown of a cast begins that was under way in a standstill.
    [ModFeature]
    internal static class ArcanaRest
    {
        private const float Least = 0.1f; // s; the host lets a press wait for so much (PressQueue)

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.ArcanaRest, Hear);
            Pump.Add(95, "arcana that rest", Tick);
        }

        private static void OnSessionEnd()
        {
            _underWay.Clear();
            _early.Clear();
        }

        private static void OnSceneLoaded(string scene) => _early.Clear(); // whoever takes over a run is told when the floor stands

        // Host: a cast that was under way as a game stood still, and whose cooldown has not begun.
        private sealed class UnderWay
        {
            public Player.SkillState Arcana = null!;
            public ushort Cast;
            public float Until;
            public readonly bool[] To = new bool[NetManager.MaxSlots];
        }

        private const float BeginsSec = 1f; // after the end of the cast; what lasts longer than that has a clock of its own (LastingThings)
        private static readonly List<UnderWay> _underWay = new List<UnderWay>();

        private static void Tick()
        {
            if (!NetManager.IsConnected) return;
            if (!NetManager.IsHost)
            {
                while (_early.Take(IsHere, Time.time, out var word)) Take(word);
                return;
            }
            for (int slot = 1; slot < NetManager.MaxSlots; slot++)
            {
                if (!NetManager.TakeStood(slot) || !NetManager.IsSlotConnected(slot) || LoadingScreen.loading) continue; // after a load: LoadClocks
                Tell(slot, 0f, buffs: false);
                Watch(slot);
            }
            for (int i = _underWay.Count - 1; i >= 0; i--)
            {
                var one = _underWay[i];
                bool same = one.Arcana.parent != null && one.Arcana.cooldownRef != null && AttackDice.CastNumber(one.Arcana) == one.Cast;
                if (same && ReferenceEquals(one.Arcana.parent!.fsm?.currentState, one.Arcana)) one.Until = Time.time + BeginsSec;
                bool begun = same && !one.Arcana.cooldownRef!.Ready;
                if (!begun && same && Time.time <= one.Until) continue;
                _underWay.RemoveAt(i);
                if (!begun) continue;
                for (int slot = 1; slot < one.To.Length; slot++)
                    if (one.To[slot] && NetManager.IsSlotConnected(slot)) TellOf(slot, one.Arcana);
            }
        }

        private static void Watch(int slot)
        {
            foreach (var wizard in GameController.playerScripts)
            {
                if (wizard == null || !(wizard.fsm?.currentState is Player.SkillState arcana) || !Rests(arcana) || !arcana.cooldownRef.Ready) continue;
                ushort cast = AttackDice.CastNumber(arcana);
                if (cast == 0) continue; // no button has it
                var one = _underWay.Find(u => ReferenceEquals(u.Arcana, arcana) && u.Cast == cast);
                if (one == null) _underWay.Add(one = new UnderWay { Arcana = arcana, Cast = cast });
                one.To[slot] = true;
                one.Until = Time.time + BeginsSec;
            }
        }

        private static void TellOf(int slot, Player.SkillState arcana)
        {
            var wizard = arcana.parent;
            var message = new ArcanaRestMessage { Wizard = (byte)wizard.playerID };
            message.Rests.AddRange(Of(wizard).Where(rest => rest.Arcana == arcana.skillID));
            if (message.Rests.Count == 0) return;
            NetManager.SendToSlot(slot, MsgType.ArcanaRest, message.Serialize());
            Plugin.Log.LogInfo($"[Run] Told slot {slot} that an arcana of P{wizard.playerID} rests from now on: {Describe(message)}");
        }

        // Also one that is being cast as the signature: most cooldowns begin with the cast, and the game calls it the signature until the cast is over. Left out until then, that of a friend's
        // Chaos Cluster was 0.36 s too long here for good, as much as this game had stood still longer than the host's (moments-3 2026-12-31_23-30-56).
        private static bool Rests(Player.SkillState? arcana) => arcana != null && arcana.cooldownRef != null && !arcana.isChargeSkill;

        /// <summary>Host: this guest has taken over the run just now.</summary>
        internal static void Tell(int slot) => Tell(slot, 0f, buffs: true);

        /// <summary>Host: this game stood still, and did not count so much of it (s).</summary>
        internal static void TellAll(float lost)
        {
            for (int slot = 1; slot < NetManager.MaxSlots; slot++)
            {
                if (!NetManager.IsSlotConnected(slot)) continue;
                Tell(slot, lost, buffs: false);
                Watch(slot);
            }
        }

        private static void Tell(int slot, float lost, bool buffs)
        {
            foreach (var wizard in GameController.playerScripts)
            {
                if (wizard == null) continue;
                var message = new ArcanaRestMessage { Wizard = (byte)wizard.playerID, Lost = lost };
                message.Rests.AddRange(Of(wizard));
                if (buffs)
                    foreach (var arcana in PlayerStateSync.ArcanaOf(wizard))
                        if (RefusedCasts.BuffLeft(arcana) is float left && left > Least) message.Buffs.Add(new KeyValuePair<string, float>(arcana.skillID, left));
                if (message.Rests.Count == 0 && message.Buffs.Count == 0 && lost <= 0f) continue;
                NetManager.SendToSlot(slot, MsgType.ArcanaRest, message.Serialize());
                Plugin.Log.LogInfo($"[Run] Told slot {slot} which arcana of P{wizard.playerID} rest: {Describe(message)}");
            }
        }

        /// <summary>Host: the wizard did not cast with this press. Tells everybody how long its arcana rests yet (s), if it is worth a word, and says it.</summary>
        internal static float TellRefused(Player wizard, int skill, ushort press)
        {
            var arcana = wizard.assignedSkills[skill];
            float rest = PlayerStateSync.ColdRest(wizard, skill);
            if (!Rests(arcana) || rest <= Least) return rest; // that much a press waits for; charges go by PlayerState
            var message = new ArcanaRestMessage { Wizard = (byte)wizard.playerID, Refused = press };
            message.Rests.Add(new ArcanaRestMessage.Rest { Arcana = arcana.skillID, Sec = rest });
            NetManager.SendMsg(MsgType.ArcanaRest, message.Serialize());
            return rest;
        }

        /// <summary>Host: this dash of the wizard met its cooldown. Tells everybody how long that lasts yet, for a dash with everything was perhaps shown there.</summary>
        internal static void TellPlain(Player wizard, int skill, CastId cast)
        {
            var message = new ArcanaRestMessage { Wizard = (byte)wizard.playerID, Refused = cast.Press, Plain = true };
            message.Rests.Add(new ArcanaRestMessage.Rest { Arcana = wizard.assignedSkills[skill].skillID, Sec = PlayerStateSync.ColdRest(wizard, skill), Cast = cast.Number });
            NetManager.SendMsg(MsgType.ArcanaRest, message.Serialize());
        }

        /// <summary>The arcana of this wizard that are not ready, and how long that lasts (s).</summary>
        internal static IEnumerable<ArcanaRestMessage.Rest> Of(Player wizard)
        {
            var all = PlayerStateSync.ArcanaOf(wizard);
            for (int i = 0; i < all.Length; i++)
            {
                float rest = Rests(all[i]) ? PlayerStateSync.ColdRest(wizard, i, alsoAsSignature: true) : 0f;
                if (rest > Least) yield return new ArcanaRestMessage.Rest { Arcana = all[i].skillID, Sec = rest, Cast = AttackDice.CastNumber(all[i]) };
            }
        }

        private static void Hear(int from, byte[] data)
        {
            if (NetManager.IsHost) return;
var message = ArcanaRestMessage.Deserialize(data, NetManager.MaxSlots);
            Player? wizard = WizardOf(message.Wizard);
            // The own wizard's presses reach the host half a round trip later, and this took as long.
            float ahead = message.Wizard == NetManager.OwnSlot ? Mathf.Max(NetManager.LastRttMs, 0) / 1000f : 0f;
            if (message.Refused != 0)
            {
                var refused = message.Rests[0];
                int skill = wizard == null ? -1 : System.Array.FindIndex(PlayerStateSync.ArcanaOf(wizard), a => a != null && a.skillID == refused.Arcana);
                if (skill < 0 || skill >= InputState.Skills) return;
                CastCosts.HostRests(message.Wizard, skill, message.Refused, Mathf.Max(0f, refused.Sec - ahead));
                if (message.Plain) ColdDashes.HostWasPlain(wizard!, skill, new CastId { Skill = skill, Press = message.Refused, Number = (byte)refused.Cast }, Mathf.Max(0f, refused.Sec - ahead));
                return;
            }
            if (message.Lost > 0f) LostTimeSync.HostLost(wizard, message.Wizard, message.Lost);
            // First: one of them shortens the rest of the others as it begins, which the host has counted.
            foreach (var runs in message.Buffs)
                HearOne(new EarlyRests.Word { Wizard = message.Wizard, Arcana = runs.Key, Works = true, EndsAt = Time.time + runs.Value - ahead });
            foreach (var rest in message.Rests)
                HearOne(new EarlyRests.Word { Wizard = message.Wizard, Arcana = rest.Arcana, Cast = rest.Cast, EndsAt = Time.time + rest.Sec - ahead });
            Plugin.Log.LogInfo($"[Run] Arcana of P{message.Wizard} that rest: {Describe(message)}");
        }

        // Guest: words of arcana that are not here yet (ping-emote-3p 2026-12-29_16-16-09: the host stood still as the wizards had just been made on the guests' screens).
        private static readonly EarlyRests _early = new EarlyRests();

        private static Player? WizardOf(int slot)
        {
            Player[] all = GameController.playerScripts;
            return all != null && slot < all.Length ? all[slot] : null;
        }

        private static Player.SkillState? ArcanaOf(EarlyRests.Word word)
        {
            Player? wizard = WizardOf(word.Wizard);
            return wizard == null || wizard.fsm == null || !wizard.isActiveAndEnabled ? null : PlayerStateSync.ArcanaOf(wizard).FirstOrDefault(a => a != null && a.skillID == word.Arcana);
        }

        private static bool IsHere(EarlyRests.Word word) => ArcanaOf(word) != null;

        private static void HearOne(EarlyRests.Word word)
        {
            if (IsHere(word)) Take(word);
            else
            {
                _early.Hold(word);
                ThrottledLog.Info("early-rest", $"[Run] {ThrottledLog.Printable(word.Arcana, 64)} of P{word.Wizard} is not here yet: the host's word of it waits");
            }
        }

        private static void Take(EarlyRests.Word word)
        {
            var arcana = ArcanaOf(word)!;
            float left = word.EndsAt - Time.time;
            if (word.Works)
            {
                RefusedCasts.GoOn(arcana.parent, arcana, left);
                return;
            }
            if (!Rests(arcana)) return;
            var cooldown = arcana.cooldownRef;
            bool sameCast = word.Cast != 0 && word.Cast == AttackDice.CastNumber(arcana), ready = cooldown.Ready;
            var told = LostTime.WhatTheHostSays(sameCast, LateCooldowns.IsToCome(arcana), ready,
                ready ? 0f : ChaosStopwatch.GetRemainingTime(cooldown.remainingTimeStopwatchID), left);
            if (told == LostTime.Told.NotMet) return;
            if (told == LostTime.Told.OnceItBegins)
            {
                LostTimeSync.EndsIn(arcana, left);
                return;
            }
            cooldown.Reset(); // a cast that the host refused meanwhile
            LostTimeSync.IsPaid(arcana); // the host's number holds all of it
            if (left > 0f)
            {
                // Not by CooldownManager.StartCooldownTimer: a relic takes that for a cast and rolls its dice.
                cooldown.remainingTimeStopwatchID = ChaosStopwatch.Begin(left, false, 0f, 0, 0);
                cooldown.IsCharging = true;
            }
            if (sameCast && ready) LostTimeSync.MayBeginAnew(arcana, Mathf.Max(left, 0f));
        }

        private static string Describe(ArcanaRestMessage message) =>
            string.Join(", ", message.Rests.Select(r => $"{ThrottledLog.Printable(r.Arcana, 64)} {r.Sec:F1} s")
                .Concat(message.Buffs.Select(b => $"{ThrottledLog.Printable(b.Key, 64)} works for {b.Value:F1} s")).ToArray());
    }
}
