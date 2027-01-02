#if DEBUG
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// Whether an outline is to be SEEN. That a copy lies over a body proves nothing: over minions and the last boss one did, and the pictures of the run showed no edge (clear-view-who and
    /// clear-view-versus-who 2027-01-01_20-06-41 and _20-08-18, both passed). So the copy alone is drawn into a small picture, with and without the colours of its rings (EdgeCount): what is
    /// there without them is the body drawn a second time, what is there only with them is the edge. Not by colour alone: copies over bodies without a palette are lit by the lights of the
    /// scene, and over a minion 36 of the 50 pixels of a ring had another colour (clear-view-versus-who 2027-01-02_03-09-16). Once for each way of drawing a body and each kind of edge, and
    /// once more for a wizard at whom the game shows a sign: that the inner ring is there beside ours. Once for each, the body is let show on purpose: the count has to find it.
    /// </summary>
    internal static class EdgePixels
    {
        private const int Side = 160, OwnLayer = 31, MostLooks = 10, Enough = 12;

        private sealed class Result
        {
            internal int Looks, Ring, Rest, Sign, Off;
            internal EdgeCount.Dot FirstOff;
            internal bool Signed, Tried, Told;
        }

        private static readonly Dictionary<string, Result> _all = new Dictionary<string, Result>();
        private static Camera? _camera;
        private static RenderTexture? _target;
        private static Texture2D? _read;

        internal static int Kinds => _all.Count(one => one.Value.Looks >= MostLooks || one.Value.Ring >= Enough);
        internal static int Unseen => _all.Count(one => one.Value.Looks >= MostLooks && one.Value.Ring < Enough);
        internal static int Doubled => _all.Count(one => one.Value.Rest >= Enough);
        internal static int Tried => _all.Count(one => one.Value.Tried);
        internal static int CannotTell => _all.Count(one => one.Value.Tried && !one.Value.Told);
        internal static int Signs => _all.Count(one => one.Value.Signed && one.Value.Looks > 0);
        internal static int SignsUnseen => _all.Count(one => one.Value.Signed && one.Value.Looks >= MostLooks && one.Value.Sign < Enough);
        internal static string Summary => string.Join("; ", _all.Select(one => $"{one.Key}: ring {one.Value.Ring}{(one.Value.Off > 0 ? $" ({one.Value.Off} in another colour, as {one.Value.FirstOff.R}/{one.Value.FirstOff.G}/{one.Value.FirstOff.B})" : "")}, body {one.Value.Rest}{(one.Value.Signed ? ", sign " + one.Value.Sign : "")}, {one.Value.Looks} looks").ToArray());

        internal static void Begin() => _all.Clear();

        internal static void Look(SpriteRenderer body, Edge kind, SpriteRenderer edge, float pixel, Color color, Color inner)
        {
            var its = body.sharedMaterial;
            bool signed = inner.a > 0f && inner != color;
            string key = its.shader.name + " " + kind + (signed ? " with a sign" : "");
            if (!_all.TryGetValue(key, out var result)) _all[key] = result = new Result { Signed = signed };
            if (result.Looks >= MostLooks || result.Ring >= Enough && (!signed || result.Sign >= Enough)) return;
            result.Looks++;
            var counted = Count(edge, pixel, color, signed);
            if (counted.Ring >= result.Ring) { result.Ring = counted.Ring; result.Off = counted.Off; result.FirstOff = counted.FirstOff; }
            result.Rest = Mathf.Max(result.Rest, counted.Body);
            result.Sign = Mathf.Max(result.Sign, counted.Sign);
            if (!result.Tried && result.Ring >= Enough)
            {
                result.Tried = true;
                result.Told = SeesABody(edge, pixel, color, signed);
            }
            if (result.Looks == MostLooks && result.Ring < Enough) TryOthers(key, its, edge, pixel, color);
        }

        // The copy without its flash shows the body: a count that finds none there could find no doubled body.
        private static bool SeesABody(SpriteRenderer edge, float pixel, Color color, bool signed)
        {
            var before = edge.sharedMaterial;
            var shown = new Material(before);
            shown.SetFloat("_FlashAmount", 0f);
            edge.sharedMaterial = shown;
            int body = Count(edge, pixel, color, signed).Body;
            edge.sharedMaterial = before;
            Object.Destroy(shown);
            return body >= Enough;
        }

        // What would be seen with another way of drawing the copy: for whoever has to mend it.
        private static void TryOthers(string key, Material its, SpriteRenderer edge, float pixel, Color color)
        {
            var before = edge.sharedMaterial;
            foreach (string name in new[] { its.shader.name, "Chaos/Sprite (Unlit Outline)", "Chaos/Sprite Diffuse Outline", before.shader.name })
            {
                var shader = Shader.Find(name);
                if (shader == null) { Plugin.Log.LogInfo($"[Outlines] {key}: no shader {name}"); continue; }
                var other = new Material(before) { shader = shader };
                if (name == before.shader.name && other.HasProperty("_Palette")) other.SetTexture("_Palette", Texture2D.whiteTexture);
                edge.sharedMaterial = other;
                var counted = Count(edge, pixel, color, false);
                string has = string.Join(" ", new[] { "_Color", "_Palette", "_OutlineColor", "_OutlineColor2", "_FlashColor", "_FlashAmount", "_DissolveAmount" }.Where(other.HasProperty).ToArray());
                Plugin.Log.LogInfo($"[Outlines] {key}, drawn with {name}: ring {counted.Ring}, body {counted.Body}; it knows {has}");
                edge.sharedMaterial = before;
                Object.Destroy(other);
            }
        }

        // color: what the outer ring is to have. A copy whose material holds another has no edge of ours, whatever is drawn.
        private static EdgeCount.Counted Count(SpriteRenderer edge, float pixel, Color color, bool signed)
        {
            if (_camera == null)
            {
                _camera = new GameObject("outline test camera").AddComponent<Camera>();
                _camera.enabled = false;
                _camera.orthographic = true;
                _camera.clearFlags = CameraClearFlags.SolidColor;
                _camera.backgroundColor = Color.clear;
                _camera.cullingMask = 1 << OwnLayer;
                Object.DontDestroyOnLoad(_camera.gameObject);
            }
            if (_target == null) _target = new RenderTexture(Side, Side, 16);
            if (_read == null) _read = new Texture2D(Side, Side, TextureFormat.ARGB32, false);
            _camera.targetTexture = _target;
            _camera.orthographicSize = Side / 2 * pixel;
            _camera.transform.position = edge.bounds.center + 10f * Vector3.back;
            var its = edge.sharedMaterial;
            var bare = new Material(its);
            edge.sharedMaterial = bare;
            var full = Picture(edge);
            bare.SetColor("_OutlineColor", Color.clear);
            var noInner = Picture(edge);
            bare.SetColor("_OutlineColor2", Color.clear);
            var noRings = Picture(edge);
            edge.sharedMaterial = its;
            Object.Destroy(bare);
            var counted = EdgeCount.Of(full, noInner, noRings, signed, Dot(color));
            if (its.HasProperty("_OutlineColor2") && its.GetColor("_OutlineColor2") != color) counted.Ring = 0;
            return counted;
        }

        private static EdgeCount.Dot[] Picture(SpriteRenderer edge)
        {
            int layer = edge.gameObject.layer;
            var active = RenderTexture.active;
            edge.gameObject.layer = OwnLayer;
            _camera!.Render();
            edge.gameObject.layer = layer;
            RenderTexture.active = _target;
            _read!.ReadPixels(new Rect(0, 0, Side, Side), 0, 0);
            RenderTexture.active = active;
            var read = _read.GetPixels32();
            var dots = new EdgeCount.Dot[read.Length];
            for (int i = 0; i < read.Length; i++) dots[i] = new EdgeCount.Dot(read[i].r, read[i].g, read[i].b, read[i].a);
            return dots;
        }

        private static EdgeCount.Dot Dot(Color color)
        {
            Color32 one = color;
            return new EdgeCount.Dot(one.r, one.g, one.b, one.a);
        }
    }
}
#endif
