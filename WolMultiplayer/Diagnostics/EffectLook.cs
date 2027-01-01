using System.Collections.Generic;
using UnityEngine;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// For the recorder: how an effect looks as it appears, for the fields of a "cos" record after its place: size, turn, colour, layer. "-" is what the
    /// effect does not have. How long it stands is not there: most effects of the game are one emitter that is used again and again.
    /// </summary>
    internal static class EffectLook
    {
        private const string None = "-";
        private const float ColourSteps = 4f;

        private static readonly Dictionary<Color32, string> _colours = new Dictionary<Color32, string>();
        private static readonly Dictionary<int, string> _layers = new Dictionary<int, string>();

        /// <param name="particles">Of a ParticleEffect: what it emits with. An override of its look is in there by then.</param>
        internal static void Read(Component effect, ParticleSystem? particles, out string size, out string turn, out string colour, out string layer)
        {
            size = turn = colour = layer = None;
            Renderer? shown;
            float large;
            if (particles != null)
            {
                var main = particles.main;
                large = main.startSize.constantMax;
                colour = NameOf(main.startColor.mode == ParticleSystemGradientMode.Color ? main.startColor.color : main.startColor.colorMax);
                shown = particles.GetComponent<Renderer>();
            }
            else
            {
                var picture = effect.GetComponentInChildren<SpriteRenderer>();
                if (picture == null) return;
                large = 1f;
                colour = NameOf(picture.color);
                shown = picture;
            }
            var body = shown != null ? shown.transform : effect.transform;
            Vector2 up = body.TransformVector(Vector3.up);
            size = RecordWriter.Num(large * up.magnitude);
            turn = RecordWriter.Int(Mathf.RoundToInt(Mathf.Atan2(up.y, up.x) * Mathf.Rad2Deg));
            if (shown != null) layer = LayerOf(shown);
        }

        // The engine makes a new string each time, so each name is looked up once.
        private static string LayerOf(Renderer shown)
        {
            int id = shown.sortingLayerID;
            if (!_layers.TryGetValue(id, out string name)) _layers[id] = name = shown.sortingLayerName;
            return name;
        }

        private static string NameOf(Color colour)
        {
            var rough = new Color32(Rough(colour.r), Rough(colour.g), Rough(colour.b), Rough(colour.a));
            if (!_colours.TryGetValue(rough, out string name)) _colours[rough] = name = $"{rough.r}-{rough.g}-{rough.b}-{rough.a}";
            return name;
        }

        private static byte Rough(float part) => (byte)Mathf.Clamp(Mathf.Round(part * ColourSteps), 0f, 255f);
    }
}
