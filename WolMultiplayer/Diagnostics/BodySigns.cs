using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// For the recorder: what a player sees on the body of a wizard or an enemy for as long as it lasts, read from the pictures themselves
    /// and not from the numbers behind them. A "sign" record is written when one of them changes.
    ///   key = w&lt;slot&gt; or e&lt;id&gt;, fields: name, value (0 = not there; that is also what no record means)
    /// How the body itself is drawn (outfit, element, size, colour, transparency, layer) is one of them. What has a name and no number is
    /// part of the sign's name, after a point: "Layer.Air" 1.
    /// Every name stands in coverage/cues.tsv, without what follows the point.
    /// </summary>
    internal sealed class BodySigns
    {
        // Put on a body by the game, which only the picture knows.
        private struct Worn
        {
            public Component Picture;
            public Entity Body;
            public string Name;
        }

        private static readonly List<Worn> _worn = new List<Worn>();

        // The auras, shields and hats that a relic makes. What else it remembers (its wizard, a shot, an enemy) is no sign.
        private static readonly Type[] OfRelics =
        {
            typeof(PoisonField), typeof(FireAura), typeof(FrostField), typeof(LightningStorm), typeof(WindField), typeof(NevesAura),
            typeof(ProjectileNegateShield), typeof(ReflectShield), typeof(Headgear),
        };
        // The flames, clouds and marks of a status effect.
        private static readonly Type[] OfEffects = { typeof(BaseEffect), typeof(BurnEffect), typeof(ChaosLungeMarker) };

        private static readonly Dictionary<Type, FieldInfo[]> _fields = new Dictionary<Type, FieldInfo[]>();
        private static readonly FieldInfo? Aura = AccessTools.Field(typeof(OverdriveEffects), "overdriveAuraObj");
        private static readonly FieldInfo? Trail = AccessTools.Field(typeof(Player), "spriteTrail");
        private static readonly FieldInfo? HatOf = AccessTools.Field(typeof(Headgear), "ID");
        private static readonly FieldInfo? ShieldBar = AccessTools.Field(typeof(PlayerHUD), "playerShieldBar");

        private readonly StatMemory _memory = new StatMemory(allFromNone: true);
        // Kept until it is gone from the screen, not until the effect behind it is over: one that stays behind is what we look for.
        private readonly List<KeyValuePair<string, Component>> _pictures = new List<KeyValuePair<string, Component>>();

        private readonly LastingFlash _flash = new LastingFlash();
        private readonly LastingSize _size = new LastingSize();

        /// <summary>Every frame: a blow's flash is over before the next look, and a size that changes says nothing.</summary>
        internal void Follow(Entity body, float now)
        {
            var look = body.spriteRenderer != null ? body.spriteRenderer.sharedMaterial : null;
            _flash.Seen(look != null && look.HasProperty(Flash) && look.GetFloat(Flash) > 0.5f, now);
            // Behind the loading screen nobody sees it, and a game that loads into a world that stands runs only there.
            if (body.spriteRenderer != null)
                _size.Seen(Mathf.Abs(body.spriteRenderer.transform.lossyScale.x), body.anim != null && body.anim.speed == 0f || LoadingScreen.loading, now);
        }

        // A status that is over in the next frame leaves its cloud or flame, which fades for seconds. Looked at four times a second, it was seen on two of four
        // screens (versus-match 2026-12-28_01-06-41, 292.1 s: gas that killed a wizard with one unit of health). So each is noted as it begins.
        private static readonly List<DoTEffect> _begun = new List<DoTEffect>();
        private static readonly FieldInfo? Bearer = AccessTools.Field(typeof(DoTEffect), "parentEntity");

        internal static void Begun(DoTEffect effect)
        {
            if (_begun.Count >= 64) _begun.RemoveAt(0);
            _begun.Add(effect);
        }

        /// <summary>With ForgetGone. Of a body that is gone nobody asks for the signs. No sweep: this class asks the engine for numbers as it begins, which PatchCheck cannot.</summary>
        internal static void LetGoOfGone()
        {
            _begun.RemoveAll(effect => effect == null || Bearer?.GetValue(effect) as Entity == null);
            _worn.RemoveAll(one => one.Picture == null || one.Body == null);
        }

        internal void LetGo() => _pictures.RemoveAll(one => one.Value == null);

        internal static void PutOn(Component picture, Transform? on, string name)
        {
            var body = on != null ? on.GetComponentInParent<Entity>() : null;
            _worn.RemoveAll(w => w.Picture == null || w.Picture == picture);
            if (body != null) _worn.Add(new Worn { Picture = picture, Body = body, Name = name });
        }

        /// <summary>A relic was just put on. Two that make up a set can be gone 0.1 s later, between two looks, while the aura that one of
        /// them made stays for a second.</summary>
        internal void PutsOn(Item relic) => Look(relic, OfRelics, null);

        internal void Wizard(Player wizard, Action<string, float> write)
        {
            _memory.Begin();
            Body(wizard, write);
            if (wizard.overdriveEffects != null && Aura?.GetValue(wizard.overdriveEffects) is GameObject aura) Put(write, "Charged", aura.activeInHierarchy);
            if (Trail?.GetValue(wizard) is SpriteTrail trail && trail != null) Put(write, "Trail", trail.enabled);
            if (wizard.hud != null && ShieldBar?.GetValue(wizard.hud) is Image bar && bar != null) Put(write, "ShieldBar", bar.enabled);
            if (wizard.inventory != null)
                foreach (var relic in wizard.inventory.itemDict.Values) Look(relic, OfRelics, null);
            End(write);
        }

#if DEBUG
        /// <summary>For signature-glow: the aura and the trail of a ready signature, 1 = there.</summary>
        internal static string Glow(Player wizard) =>
            $"{(Aura?.GetValue(wizard.overdriveEffects) is GameObject aura && aura.activeInHierarchy ? 1 : 0)} {(Trail?.GetValue(wizard) is SpriteTrail trail && trail.enabled ? 1 : 0)}";
#endif

        internal void Enemy(Enemy enemy, Action<string, float> write)
        {
            _memory.Begin();
            Body(enemy, write);
            var look = enemy.spriteRenderer != null ? enemy.spriteRenderer.sharedMaterial : null;
            // About to attack, cannot be stunned, in hiding: the game draws all of these as an outline.
            if (look != null && look.HasProperty(Outline)) Put(write, "Outline", look.GetColor(Outline).a > Faint);
            End(write);
        }

        /// <summary>For what is made in a wizard's or an enemy's likeness: its palette, and what else tells two of a kind apart.</summary>
        internal static string LikenessOf(Component copy)
        {
            var picture = copy.GetComponentInChildren<SpriteRenderer>(true);
            var look = picture != null ? picture.sharedMaterial : null;
            string palette = look != null && look.HasProperty(Palette) ? look.GetFloat(Palette).ToString("0") : "-";
            if (copy is ChargeFamiliar familiar) return palette + familiar.element;
            return copy is BasicMinion minion && minion.isUltimate ? palette + "Ultimate" : palette;
        }

        private const float Faint = 0.05f;
        private static readonly int Outline = Shader.PropertyToID("_OutlineColor"), Flash = Shader.PropertyToID("_FlashAmount"),
                                    Palette = Shader.PropertyToID("_PaletteIndex"), Palettes = Shader.PropertyToID("_Palette");

        // Texture and layer names are looked up once: the engine makes a new string each time.
        private static readonly Dictionary<Texture, string> _sets = new Dictionary<Texture, string>();
        private static readonly Dictionary<int, string> _layers = new Dictionary<int, string>();
        private static readonly Dictionary<Color32, string> _tints = new Dictionary<Color32, string>();

        // Fades go in steps: what each of them shows for a moment only is not judged.
        private static float Quarters(float value) => Mathf.Round(value * 4f) / 4f;

        private static string TintOf(Color colour)
        {
            Color32 rough = new Color32((byte)(Mathf.Round(colour.r * 4f) * 60f), (byte)(Mathf.Round(colour.g * 4f) * 60f), (byte)(Mathf.Round(colour.b * 4f) * 60f), 0);
            if (!_tints.TryGetValue(rough, out string name)) _tints[rough] = name = $"Tint.{rough.r}-{rough.g}-{rough.b}";
            return name;
        }

        private void Body(Entity body, Action<string, float> write)
        {
            var picture = body.spriteRenderer;
            if (picture != null)
            {
                Put(write, "Hidden", !picture.enabled || !picture.gameObject.activeInHierarchy);
                var look = picture.sharedMaterial;
                if (look != null)
                {
                    if (look.HasProperty(Flash)) Put(write, "OneColour", _flash.Stays);
                    if (look.HasProperty(Palette)) Put(write, "Colours", look.GetFloat(Palette));
                    if (look.HasProperty(Palettes) && look.GetTexture(Palettes) is Texture set && set != null)
                    {
                        if (!_sets.TryGetValue(set, out string name)) _sets[set] = name = "ColourSet." + set.name;
                        Put(write, name, true);
                    }
                }
                Put(write, "Size", _size.Value);
                Put(write, "SeeThrough", 1f - Quarters(Mathf.Clamp01(picture.color.a)));
                if (picture.color.r < 0.875f || picture.color.g < 0.875f || picture.color.b < 0.875f) Put(write, TintOf(picture.color), true);
                int layer = picture.sortingLayerID;
                if (!_layers.TryGetValue(layer, out string layerName)) _layers[layer] = layerName = "Layer." + picture.sortingLayerName;
                Put(write, layerName, true);
            }
            for (int i = _worn.Count - 1; i >= 0; i--)
            {
                if (_worn[i].Picture == null || !_worn[i].Picture.gameObject.activeInHierarchy) _worn.RemoveAt(i);
                else if (ReferenceEquals(_worn[i].Body, body)) Put(write, _worn[i].Name, true);
            }
            for (int i = _begun.Count - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(Bearer?.GetValue(_begun[i]), body)) continue;
                Look(_begun[i], OfEffects, _begun[i].GetType().Name);
                _begun.RemoveAt(i);
            }
            var effects = body.dotManager != null ? body.dotManager.dotDict : null;
            if (effects == null) return;
            foreach (var effect in effects.Values)
                if (effect != null) Look(effect, OfEffects, effect.GetType().Name);
        }

        // Without a name the picture goes by its class: which of two relics made the one aura that they share differs per screen.
        private void Look(object owner, Type[] kinds, string? name)
        {
            foreach (var field in FieldsOf(owner.GetType(), kinds))
            {
                var picture = field.GetValue(owner) as Component;
                if (picture == null || _pictures.Exists(p => ReferenceEquals(p.Value, picture))) continue;
                _pictures.Add(new KeyValuePair<string, Component>(name ?? (picture is Headgear hat ? "Headgear." + HatOf?.GetValue(hat) : picture.GetType().Name), picture));
            }
        }

        private static FieldInfo[] FieldsOf(Type type, Type[] kinds)
        {
            if (_fields.TryGetValue(type, out var fields)) return fields;
            var found = new List<FieldInfo>();
            for (var t = type; t != null && t != typeof(object); t = t.BaseType)
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (Array.Exists(kinds, k => k.IsAssignableFrom(f.FieldType))) found.Add(f);
            return _fields[type] = found.ToArray();
        }

        private void End(Action<string, float> write)
        {
            for (int i = _pictures.Count - 1; i >= 0; i--)
            {
                if (_pictures[i].Value == null) _pictures.RemoveAt(i);
                else if (_pictures[i].Value.gameObject.activeInHierarchy) Put(write, _pictures[i].Key, true);
            }
            foreach (string name in _memory.Gone()) write(name, 0f);
        }

        private void Put(Action<string, float> write, string name, bool there) => Put(write, name, there ? 1f : 0f);

        private void Put(Action<string, float> write, string name, float value)
        {
            if (_memory.Changed(name, value)) write(name, value);
        }
    }
}
