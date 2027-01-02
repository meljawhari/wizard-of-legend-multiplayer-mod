using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The number over an enemy or a wizard that was hit is the host's, on every screen. A guest cannot know it: its own
    // copy of the attack rolls critical hits for itself, and the host may not count the hit at all. So a guest shows
    // spark, sound and red flash at once (HitEffects) and the number when the host tells it, a round trip after the press.
    // The same for what a wizard is healed by (a relic, a potion, an orb): the game doubles a heal by chance, and some relics heal
    // at a critical hit. The sound of the heal comes with the number. And for an enemy that heals itself (EnemyHeals).
    // Crates and the like belong to each screen, and so do their numbers.
    // The partner of the lightning boss has no id, and the number over it was each screen's own: another one on each, or none. It goes by the
    // boss's id with a mark (HitNumber.Partner).
    // A wizard's wards and likenesses of ice have no id either. Their numbers go with the news of what the blow did (ThingHits).
    [ModFeature]
    internal static class HitNumbers
    {
        private static readonly RepeatedNews _news = new RepeatedNews(HitNumbersWire.RepeatSec);
        private static readonly List<HitNumber> _frame = new List<HitNumber>(); // host
        private static readonly List<HitLook> _looks = new List<HitLook>();     // host

        private static readonly AccessTools.FieldRef<Health, string> Text = AccessTools.FieldRefAccess<Health, string>("dmgTextStr");
        private static readonly AccessTools.FieldRef<Health, Player> Wizard = AccessTools.FieldRefAccess<Health, Player>("playerEntity");

        private static readonly System.Reflection.MethodInfo NextNumber = AccessTools.Method(typeof(OverheadNumberPool), "GetOverheadNumber");

        // The TakeDamage that is running. They can nest: a relic may answer a hit.
        internal struct Hit
        {
            public Health? Target;
            public Entity? Attacker;
        }
        private static Hit _running;
        internal static Health? BeingHit => _running.Target;

        /// <summary>A crate, a chest: each screen hits its own, with its own number.</summary>
        internal static bool HitsOwnThing => _running.Target is Health target && target != null && !IsShared(target, out _) && !ThingHits.Has(target);

        private static Health? _healing; // the RestoreHealth that is running
        private static bool _arriving;   // the floor begins: some relics heal then
        private static readonly List<HitNumber> _onArrival = new List<HitNumber>(); // guest: for when its floor is there too
        private const int MostOnArrival = 32;
        // Guest: over an enemy that does not stand here yet, though not for its card's sake (CardOpening), or over the lightning boss's partner before she is made:
        // his statue burst up to 74 ms after the word was here, and the first number was lost (fault-jitter-50 2027-01-02_12-14-29, 67.3 s).
        private static readonly EarlyNews<HitNumber> _early = new EarlyNews<HitNumber>(HitNumber.SeenSec);
        private static readonly NumberRows _rows = new NumberRows();
        private const float RowHeight = 0.8f, ColumnWidth = 1.5f; // units; a digit is about 0.5 wide
        private static readonly AccessTools.FieldRef<OverheadNumber, Vector3> From = AccessTools.FieldRefAccess<OverheadNumber, Vector3>("activationPosition");
        private static readonly AccessTools.FieldRef<OverheadNumber, Vector3> To = AccessTools.FieldRefAccess<OverheadNumber, Vector3>("finalPosition");
        private static readonly AccessTools.FieldRef<Health, int> Healed = AccessTools.FieldRefAccess<Health, int>("healRestoreAmount");
        private static readonly AccessTools.FieldRef<Health, int> TooMuch = AccessTools.FieldRefAccess<Health, int>("calcOverHeal");

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.HitNumbers, (from, data) => Hear(data));
            Pump.Add(604, "hit numbers", () =>
            {
                if (LoadingScreen.loading) _news.StopRepeating();
                _news.Repeat(Time.unscaledTime, message => NetManager.SendMsg(MsgType.HitNumbers, message));
#if DEBUG
                while (_late.Count > 0 && Time.unscaledTime >= _late[0].Key)
                {
                    var data = _late[0].Value;
                    _late.RemoveAt(0);
                    Receive(data);
                }
#endif
                if (Loads) _early.Clear();
                if (_early.Count > 0)
                    foreach (var hit in _early.Take(Time.unscaledTime, ArrivalOf)) Show(hit);
                if (_onArrival.Count == 0 || Loads) return;
                foreach (var heal in _onArrival) Show(heal);
                _onArrival.Clear();
            });
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(HitNumbers), name);
            h.Patch(AccessTools.Method(typeof(Health), "TakeDamage"), prefix: Own(nameof(Begin)), finalizer: Own(nameof(End)));
            h.Patch(AccessTools.Method(typeof(Health), "RestoreHealth"), prefix: Own(nameof(HealBegins)), finalizer: Own(nameof(HealEnds)));
            h.Patch(AccessTools.Method(typeof(LoadingScreen), "StopLoading"), prefix: Own(nameof(ArrivalBegins)), finalizer: Own(nameof(ArrivalEnds)));
            h.Patch(AccessTools.Method(typeof(OverheadNumberPool), "DisplayOverheadNumber"), prefix: Own(nameof(Display)));
            h.Patch(AccessTools.Method(typeof(OverheadNumberPool), "LateUpdate"), postfix: Own(nameof(FrameOver)));
        }

        private static void Begin(Health __instance, AttackInfo givenAttackInfo, Entity attackEntity, out Hit __state)
        {
            __state = _running;
            _running = new Hit { Target = __instance, Attacker = attackEntity != null ? attackEntity : givenAttackInfo?.entity };
        }

        private static void End(Hit __state) => _running = __state;

        private static bool Loads => LoadingScreen.loading || NetManager.PendingSceneName != null;

        // __1: with a number, __2: with a sound.
        private static void HealBegins(Health __instance, bool __1, ref bool __2, out Health? __state)
        {
            __state = _healing;
            _healing = __instance;
            if (__1 && NetManager.IsConnected && !NetManager.IsHost && Wizard(__instance) != null) __2 = false; // it comes with the host's number
        }

        private static void HealEnds(Health? __state) => _healing = __state;

        private static void ArrivalBegins() => _arriving = true;
        private static void ArrivalEnds() => _arriving = false;

        // The heal of a wizard, or of an enemy that heals itself, that is running shows its number.
        private static bool DisplayHeal(Health health, bool doubled, bool star)
        {
            var wizard = Wizard(health);
            ushort target = 0;
            if (wizard == null && !(EnemyHeals.Running && IsShared(health, out target))) return true;
            if (!NetManager.IsHost) return false;
            HitNumber.Sum(_frame, new HitNumber
            {
                Target = wizard != null ? HitNumber.OfWizard(wizard.playerID) : target, Damage = Mathf.Max(0, Healed(health)), Critical = doubled, FromLeft = star,
                Color = _arriving && wizard != null ? NumberColor.HealOnArrival : NumberColor.Heal,
                Shielded = TooMuch(health) < Healed(health) && health.HealthPercentage >= 1f
            });
            return true;
        }

        // False: not shown. Also asked when the player has switched the numbers off.
        private static bool Display(string displayText, Vector2 originVector, Color fillColor, Color borderColor,
                                    Transform parentTransform, float scaleVal, bool showCritSplash, OverheadNumberIcon icon, CritType critType)
        {
            if (_healing is Health healing && NetManager.SessionActive && fillColor == Health.healColor)
                return DisplayHeal(healing, showCritSplash, critType != CritType.Default);
            var target = _running.Target;
            // Something else in the middle of a hit, healing for example, has a text of its own.
            if (target is null || !NetManager.SessionActive || !ReferenceEquals(displayText, Text(target))) return true;
            bool onThing = ThingHits.Has(target);
            if (!IsShared(target, out ushort id) && !onThing) return true;
            bool onPartner = Wizard(target) == null && target is HealthProxy;
            bool isNumber = int.TryParse(displayText, out int damage);
            var hit = new HitNumber
            {
                Target = id, Partner = onPartner, Blank = displayText.Length == 0, Guard = !isNumber && displayText.Length > 0, Damage = Mathf.Max(0, damage),
                Color = ColorOf(fillColor), Shielded = borderColor == Health.shieldedColor, Critical = showCritSplash, Icon = (byte)icon,
                FromLeft = originVector.x < parentTransform.position.x, Size = (byte)Mathf.RoundToInt(Mathf.Clamp01((scaleVal - 1f) * 2f) * 255f)
            };
            if (onThing) return ThingHits.Number(target, hit);
            if (NetManager.IsHost) HitNumber.Sum(_frame, hit);
            else if (!onPartner && !HitEffects.Showing(target)) return false; // the host's hit on a wizard, which has its number too
            if (isNumber && SyncRecorder.On) SyncRecorder.HitCounted(hit, _running.Attacker);
            return NetManager.IsHost;
        }

        private static bool IsShared(Health target, out ushort id)
        {
            var wizard = Wizard(target);
            var enemy = wizard != null ? null : target is HealthProxy ? HitLooks.BossOf(target) : target.GetComponent<EnemyNetId>();
            id = wizard != null ? HitNumber.OfWizard(wizard.playerID) : enemy != null ? (ushort)enemy.Id : (ushort)0;
            return wizard != null || enemy != null;
        }

        // Made at the first hit: Health must not be touched before the game has loaded its data.
        private static Color[]? _colors;
        private static Color[] Colors =>
            _colors ??= new[] { Color.white, Color.gray, Health.playerHurtColor, Health.boostedDmgColor, Health.reducedDmgColor };

        private static NumberColor ColorOf(Color color) => (NumberColor)Mathf.Max(0, System.Array.IndexOf(Colors, color));

        // Host: the game has just added up the numbers of this frame.
        private static void FrameOver()
        {
            WardHealth.FrameOver();
            bool stops = CritStops.TakeStop();
            if (_frame.Count + _looks.Count == 0 && !stops) return;
            _frame.RemoveAll(n => n.Blank);
            if (NetManager.SessionActive && NetManager.IsHost)
                for (int from = 0; from < Mathf.Max(_frame.Count, _looks.Count) || stops && from == 0; from += HitNumbersWire.Most)
                {
                    var some = Part(_frame, from);
                    var looks = Part(_looks, from);
                    bool first = stops && from == 0;
                    NetManager.SendMsg(MsgType.HitNumbers, _news.Add(number => HitNumbersWire.Write(number, some, looks, first), Time.unscaledTime));
                    if (SyncRecorder.On) foreach (var hit in some) if (!hit.IsOnlyHeard) SyncRecorder.NumberShown(hit);
#if DEBUG
                    foreach (var hit in some)
                    {
                        CountHeal(hit);
                        if (hit.Partner) OverPartner.Add(Told(hit));
                    }
#endif
                }
            _frame.Clear();
            _looks.Clear();
        }

        private static List<T> Part<T>(List<T> all, int from) =>
            all.GetRange(Mathf.Min(from, all.Count), Mathf.Clamp(all.Count - from, 0, HitNumbersWire.Most));

        /// <summary>Host: goes out with the numbers of this frame.</summary>
        internal static void Add(HitLook look) => _looks.Add(look);

        private static void Hear(byte[] data)
        {
#if DEBUG
            if (AfterHealth)
            {
                _late.Add(new KeyValuePair<float, byte[]>(float.MaxValue, data));
                return;
            }
            if (LateFor > 0f)
            {
                _late.Add(new KeyValuePair<float, byte[]>(Time.unscaledTime + LateFor, data));
                return;
            }
#endif
            Receive(data);
        }

        private static void Receive(byte[] data)
        {
            var hits = HitNumbersWire.Read(data, out ushort number, out var looks, out bool stops);
            if (!_news.IsNew(number)) return;
            bool loads = Loads;
            foreach (var hit in hits)
                if (!loads) Show(hit);
                else if (hit.Color == NumberColor.HealOnArrival && _onArrival.Count < MostOnArrival) _onArrival.Add(hit);
            if (loads) return;
            foreach (var look in looks) HitLooks.Receive(look);
            if (stops) CritStops.Show();
        }

#if DEBUG
        /// <summary>Guest, for the tests: every message comes so much later, as after a lost packet.</summary>
        internal static float LateFor;
        /// <summary>Guest, for the tests: the numbers wait until the stream has shown that an enemy lost health, as when both came in one frame.</summary>
        internal static bool AfterHealth;
        internal static void HealthFell()
        {
            if (!AfterHealth) return;
            AfterHealth = false;
            var held = _late.ToArray();
            _late.Clear();
            foreach (var one in held) Receive(one.Value);
        }
        private static readonly List<KeyValuePair<float, byte[]>> _late = new List<KeyValuePair<float, byte[]>>();
        /// <summary>Guest, for the tests: numbers shown where somebody was whose object is gone.</summary>
        internal static int OverNobody;
        /// <summary>Guest, for the tests: numbers of the host's shown.</summary>
        internal static int Shown { get; private set; }
        /// <summary>For last-moments: how often enemies healed themselves on this screen, how often doubled, and all of it together.</summary>
        internal static int EnemyHealed, EnemyDoubled, EnemyHealth;
        /// <summary>For attack-meets: the numbers over the lightning boss's partner on this screen.</summary>
        internal static readonly List<string> OverPartner = new List<string>();
        /// <summary>Guest, for attack-meets: words of a number over the partner that came while she was not here.</summary>
        internal static int BeforePartner;
        private static string Told(HitNumber hit) => (hit.Guard ? "Guard" : hit.Damage.ToString()) + (hit.Critical ? "!" : "") + hit.Color;
        /// <summary>Guest, for the tests: the most over one target in one frame.</summary>
        internal static int MostAtOnce;
#endif

#if DEBUG
        private static void CountHeal(HitNumber hit)
        {
            if (!hit.IsHeal || hit.IsWizard) return;
            EnemyHealed++;
            if (hit.Critical) EnemyDoubled++;
            EnemyHealth += hit.Damage;
        }
#endif

        // A fallen one that still lies there gets its number too.
        private static Arrival ArrivalOf(int enemy) =>
            EnemyStateSync.EntityOrFallen(enemy) is Entity there ? EnemyStateSync.ArrivalOf(there) : EnemyStateSync.ArrivalOf(enemy);

        private static Arrival ArrivalOf(HitNumber hit)
        {
            var enemy = ArrivalOf(hit.Target);
            return HitNumber.ArrivalOver(enemy, hit.Partner, hit.Partner && enemy == Arrival.Here && EnemyStateSync.EntityOrFallen(hit.Target) is Entity boss && HitLooks.PartnerOf(boss) != null);
        }

        // Straight to the screen: the game's queue would add up two frames of the host that arrive together.
        private static void Show(HitNumber hit)
        {
            if (!hit.IsWizard) CardOpening.WasHit(hit.Target);
            var wizards = GameController.playerScripts;
            int slot = hit.Target - HitNumber.Wizards;
            var entity = !hit.IsWizard ? EnemyStateSync.EntityOrFallen(hit.Target) : wizards != null && slot < wizards.Length ? wizards[slot] : null;
#if DEBUG
            if (hit.Partner && entity != null && HitLooks.PartnerOf(entity) == null) BeforePartner++;
#endif
            if (!hit.IsWizard && ArrivalOf(hit) == Arrival.ToCome)
            {
                _early.Add(hit, Time.unscaledTime);
                return;
            }
            var health = entity != null && entity.gameObject.activeInHierarchy ? hit.Partner ? HitLooks.PartnerOf(entity) : entity.health : null;
            // Gone here. The blow that killed a seeker still gets its number, where that was (helpers 2026-12-28_04-43-16, 406.3 s: two went without).
            var place = Vector3.zero;
            if (health == null && (hit.IsWizard || hit.IsHeal || !EnemyStateSync.FellJustNow(hit.Target, out place))) return;
#if DEBUG
            Shown++;
            if (health == null) OverNobody++;
            CountHeal(hit);
            if (hit.Partner && health != null) OverPartner.Add(Told(hit));
#endif
            if (SyncRecorder.On && !hit.IsOnlyHeard) SyncRecorder.NumberShown(hit);
            if (hit.IsHeal && hit.IsWizard) HealSound(hit, entity as Player);
            else if (hit.IsHeal) EnemyHeals.Heard(entity!);
            else if (!hit.IsWizard && !hit.Guard && !hit.Partner && health != null && EnemyStateSync.PuppetOf(entity!) is EnemyNetId copy) AttackBeats.WasHit(copy, health, hit.Damage);
            if (!OverheadNumberPool.showNumbers || hit.IsOnlyHeard) return;
            // Without one the number stays where it begins, as the game has it.
            var at = health == null ? null : hit.Partner ? health.transform : health.useHurtBoxTransform && entity!.hurtBoxTransform != null ? entity.hurtBoxTransform : health.transform;
            if (at != null) place = at.position;
            var number = (OverheadNumber)NextNumber.Invoke(null, null);
            if (hit.IsHeal)
            {
                number.Activate(hit.Damage.ToString(), place, Health.healColor, OverheadNumber.defaultBorderColor,
                    place, at, true, hit.Critical ? 2f : 1f, hit.Critical, OverheadNumberIcon.None, (CritType)(hit.FromLeft ? 1 : 0));
                PutInRow(number, hit.Target);
                return;
            }
            Put(number, hit, place, at, hit.Partner ? hit.Target | HitLooks.OnPartner : hit.Target);
        }

        /// <summary>Guest: the host's number over one that has no id, which stands here. target: tells it from everything else.</summary>
        internal static void ShowOver(Health health, HitNumber hit, int target)
        {
            if (OverheadNumberPool.showNumbers) Put((OverheadNumber)NextNumber.Invoke(null, null), hit, health.transform.position, health.transform, target);
        }

        private static void Put(OverheadNumber number, HitNumber hit, Vector3 place, Transform? at, int target)
        {
            Vector2 from = (Vector2)place + (hit.FromLeft ? Vector2.left : Vector2.right);
            number.Activate(hit.Guard ? TextManager.GetUIText("combat-guard") : hit.Damage.ToString(), from,
                Colors[(int)hit.Color], hit.Shielded ? Health.shieldedColor : OverheadNumber.defaultBorderColor, place, at, true,
                hit.Guard ? 0.5f : 1f + hit.Size / 510f, hit.Critical, (OverheadNumberIcon)hit.Icon, CritType.Default);
            PutInRow(number, target);
        }

        // Each above the one before that came in the same frame. It flies from From to To.
        private static void PutInRow(OverheadNumber number, int target)
        {
            int n = _rows.Next(target, Time.frameCount);
#if DEBUG
            MostAtOnce = Mathf.Max(MostAtOnce, n + 1);
#endif
            if (n == 0) return;
            var aside = new Vector3(NumberRows.ColumnOf(n) * ColumnWidth, NumberRows.RowOf(n) * RowHeight, 0f);
            From(number) += aside;
            To(number) += aside;
            number.transform.position += aside;
        }

        // As in RestoreHealth.
        private static void HealSound(HitNumber heal, Player? wizard)
        {
            FriendSounds.Play("Heal", wizard, heal.Critical ? 1.25f : 1f);
            if (heal.Shielded) FriendSounds.Play("FullHealth", wizard);
        }

        private static void OnSessionEnd()
        {
#if DEBUG
            OverPartner.Clear();
            BeforePartner = 0;
#endif
            _early.Clear();
            _onArrival.Clear();
            _news.Clear();
            _frame.Clear();
            _looks.Clear();
        }
    }
}
