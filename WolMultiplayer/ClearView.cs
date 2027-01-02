using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // An edge around wizards and enemies, drawn above spells and effects, so that one sees in a big fight where oneself, the friends and the enemies are.
    // Each player's own option, for the own screen only: nothing goes over the wire.
    // How it is drawn. The mod ships no shader, and the game's own outline lies under the spells and is a sign of the game (about to attack: cyan, armor: yellow and a second one).
    // The game's pictures hold numbers of colours, and which pixel is empty stands in the palette only: laid over the body with any other shader they are rectangles. But the
    // game's shader draws a ring one pixel around the body (_OutlineColor) and one two pixels around it (_OutlineColor2), and with a full flash in a clear colour no body at all,
    // as for a rogue in hiding. So the picture of the moment is laid over everything once more with that shader and our colours: only the ring is seen of it.
    // Others have the outer ring only, so that the game's own sign is seen inside of it; the own wizard has both, but leaves the inner one to the game while that uses it. The game's outer ring is always a
    // faint shine of its inner one (signature ready, armor, the last boss), so ours lies over that one and never gives way. A dark ring
    // around an edge comes from four more copies a pixel beside: wizards have one, so they are told from enemies and minions by form too, not by colour alone.
    // That dark ring lies over the inner one too, so for wizards our copy shows the game's sign itself there (Copies.Sign), stronger by what the dark takes from it.
    // Two wizards on one spot: the own edge lies on top, and the other's is drawn further out meanwhile, with those four copies.
    // In versus a clone or a likeness of ice has the edge of its wizard, and its wizard's sign in it: without it, or with another one, it would be told from the real one.
    // Who has none: EdgeRules (Network), and whoever cannot be seen or is no target for the game at the moment.
    // The pictures that are laid over bodies are made as they are first needed, a few in each drawing (EdgeRules.MostAtOnce), and kept until the session ends. Wizards and their likenesses
    // are laid first, so they have the first claim on them; whoever finds none has no edge in this drawing.
    [ModFeature]
    internal static class ClearView
    {
        internal const byte SettingId = 27;
        private const string Layer = "OverlayDoodad"; // the game's highest
        // Each draws the ring only over a body of its own sort: the first shows nothing without a palette (measured by AutoTest/EdgePixels.cs).
        private const string WithPalette = "Chaos/Palette Swap Unlit", WithoutPalette = "Chaos/Sprite Diffuse Outline";
        private const int Beside = 4; // copies for the dark ring
        private const float OverDark = 0.6f;          // of what the game's sign lets through is let through over the dark ring: so it is about as bright as the game's on an ordinary floor
        private const float SeenFrom = 0.5f;          // of its full strength: one that fades out is not shown

        // What is a matter of taste, all in one place: what a player has who never chose, and how each edge looks (EdgeLook: colour, whether both rings, whether the dark one).
        // Blue and not cyan: an enemy that is about to strike has a cyan ring, and ice is pale.
        private const EdgesFor AtFirst = EdgesFor.Players;
        private static readonly Color DarkRing = new Color(0.04f, 0.04f, 0.10f, 0.85f);
        private static readonly EdgeLook[] Looks = // in the order of Edge
        {
            new EdgeLook(Color.clear, false, false),
            new EdgeLook(new Color(1f, 1f, 1f, 0.95f), true, true),       // oneself
            new EdgeLook(new Color(0.40f, 0.68f, 1f, 1f), false, true),   // a friend
            new EdgeLook(new Color(1f, 0.50f, 0.08f, 0.95f), false, true), // an opponent in versus
            new EdgeLook(new Color(1f, 0.16f, 0.16f, 0.60f), false, false), // an enemy
            new EdgeLook(new Color(1f, 0.50f, 0.08f, 0.60f), false, false), // what fights for an opponent
        };

        private struct EdgeLook
        {
            internal readonly Color Color;
            internal readonly bool Both, Dark;
            internal EdgeLook(Color color, bool both, bool dark) { Color = color; Both = both; Dark = dark; }
        }

        internal static readonly string[] Choices = { "Off", "You", "Players", "Players and Enemies" }; // in the order of EdgesFor
        private const float OnePlace = 5f, FurtherOut = 3f; // pixels: so near to the own wizard, its edge would lie under the own one
        private static readonly Vector2[] Ways = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };

        // What is laid over one picture: over a body, or over a hat on it.
        private sealed class Copies
        {
            internal Transform Root = null!;
            internal SpriteRenderer Edge = null!;
            internal readonly SpriteRenderer[] Around = new SpriteRenderer[Beside];
            internal Material Bright = null!, Black = null!;
            internal Texture? Palette;
            internal float Row = -1f, Pixel;
            internal Sprite? Picture;
            internal int Number = -1, Layer = -1;
            internal Edge Kind;
            internal bool Inner, Apart, Plain; // Plain: for a body without a palette
            internal Color Sign; // the game's own inner ring, where our dark one lies over it. Clear: none
#if DEBUG
            internal SpriteRenderer? Body; // for the tests
#endif
        }

        private static readonly List<Copies> _copies = new List<Copies>();
        private static readonly AccessTools.FieldRef<Headgear, SpriteRenderer> PictureOf = AccessTools.FieldRefAccess<Headgear, SpriteRenderer>("spriteRenderer");
        private static readonly List<ChaosClone> _clones = new List<ChaosClone>();
        private static readonly AccessTools.FieldRef<ChaosClone, Player> WizardOf = AccessTools.FieldRefAccess<ChaosClone, Player>("parentPlayer");
        private static readonly AccessTools.FieldRef<ChaosClone, SpriteRenderer> PictureOfClone = AccessTools.FieldRefAccess<ChaosClone, SpriteRenderer>("sprite");
        private static GameObject? _root;
        private static int _used, _shown;
        private static int _made; // pictures made in this drawing
        private static int _below; // enemies and helpers of the last drawing: the numbers of the wizards lie above theirs
        private static Vector2 _ownAt; // of this frame
        private static int _first, _second, _palette, _row, _rows, _flash, _flashes, _dissolved; // the shader's names as numbers, asked for once
#if DEBUG
        internal static readonly int[] DrawnOf = new int[6]; // of this frame, by kind
        internal static int Frames;
        internal static int Shown => _shown;
        /// <summary>The edge that this picture has right now.</summary>
        internal static Edge EdgeOf(SpriteRenderer? body)
        {
            for (int i = 0; i < _shown; i++)
                if (body != null && ReferenceEquals(_copies[i].Body, body)) return _copies[i].Kind;
            return Edge.None;
        }

        /// <summary>Whether that edge lies where the picture is, and is of the same picture.</summary>
        internal static bool Fits(SpriteRenderer body)
        {
            for (int i = 0; i < _shown; i++)
                if (ReferenceEquals(_copies[i].Body, body))
                    return ReferenceEquals(_copies[i].Edge.sprite, body.sprite) && (_copies[i].Root.position - body.transform.position).sqrMagnitude < 0.0001f && _copies[i].Root.gameObject.activeInHierarchy;
            return false;
        }

        internal static SpriteRenderer? BodyAt(int i) => _copies[i].Body;
        internal static SpriteRenderer EdgeAt(int i) => _copies[i].Edge;
        internal static float PixelAt(int i) => _copies[i].Pixel;
        internal static Color ColorOf(Edge kind)
        {
            var look = Looks[(int)kind];
            return look.Color;
        }
        internal static Edge KindAt(int i) => _copies[i].Kind;
        internal static bool IsApart(int i) => _copies[i].Apart;
        internal static Color InnerRingOf(int i) => _copies[i].Bright.GetColor(_first);
        internal static bool AnyOn
        {
            get
            {
                foreach (var one in _copies)
                    if (one.Root != null && one.Root.gameObject.activeSelf) return true;
                return false;
            }
        }
        /// <summary>Draws so many times at once, and says how many bytes more are in use after it. -1: a collection fell into it.</summary>
        internal static long BytesOf(int times)
        {
            int collections = System.GC.CollectionCount(0);
            long used = System.GC.GetTotalMemory(false);
            for (int i = 0; i < times; i++) Draw((EdgesFor)Settings.GetInt(SettingId));
            used = System.GC.GetTotalMemory(false) - used;
            return System.GC.CollectionCount(0) == collections ? used : -1;
        }
        /// <summary>After each turn: the choice, and whether a window lies over the own screen.</summary>
        internal static System.Action<EdgesFor, bool>? Drawn;

        internal static int Made => _copies.Count;
        internal static int MostMadeAtOnce; // in one drawing
        internal static int LeftOut; // bodies and hats of this drawing that found no picture
        /// <summary>Someone has no edge in this drawing only because no more pictures may be made in it.</summary>
        internal static bool StillMaking => LeftOut > 0 && !EdgeRules.MayMake(_made);
        internal static long Garbage; // bytes that were more in use after the drawing than before
        internal static long Ticks;
        internal static long WorkedUs; // in microseconds, by the thread's own clock, which stands while another program has the processor
#endif

        private static void Init(ConfigFile cfg)
        {
            Settings.Register(new SettingDef
            {
                Id = SettingId, Section = "Players", Key = "ClearView", Owner = SettingOwner.Personal, Kind = SettingKind.Choice,
                Choices = Choices, Default = Choices[(int)AtFirst],
                Label = "Outlines", Help = "An outline above all spells, so you find yourself and others in a big fight.",
            });
            _first = Shader.PropertyToID("_OutlineColor");
            _second = Shader.PropertyToID("_OutlineColor2");
            _palette = Shader.PropertyToID("_Palette");
            _row = Shader.PropertyToID("_PaletteIndex");
            _rows = Shader.PropertyToID("_PaletteCount");
            _flash = Shader.PropertyToID("_FlashColor");
            _flashes = Shader.PropertyToID("_FlashAmount");
            _dissolved = Shader.PropertyToID("_DissolveAmount");
            Pump.Add(994, "outlines", Tick); // after the last that moves or turns a picture (993)
        }

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_clones, clone => clone == null);
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosClone), "Initialize"), postfix: new HarmonyMethod(typeof(ClearView), nameof(CloneMade)));
        }

        // Every kind of clone is made ready by this one method. They are kept whatever the option says: it can be switched on while one is there.
        private static void CloneMade(ChaosClone __instance)
        {
            if (!NetManager.SessionActive) return;
            for (int i = _clones.Count - 1; i >= 0; i--)
                if (_clones[i] == null) _clones.RemoveAt(i);
            _clones.Add(__instance);
        }

        private static void OnSceneLoaded(string scene) => _clones.Clear();

        private static void OnSessionEnd()
        {
            _clones.Clear();
            _ownAt = Vector2.zero;
            foreach (var copies in _copies)
            {
                if (copies.Bright != null) Object.Destroy(copies.Bright);
                if (copies.Black != null) Object.Destroy(copies.Black);
            }
            if (_root != null) Object.Destroy(_root);
            _root = null;
            _copies.Clear();
            _used = _shown = _below = _made = 0;
#if DEBUG
            MostMadeAtOnce = LeftOut = 0;
            System.Array.Clear(DrawnOf, 0, DrawnOf.Length);
            Frames = 0;
            Ticks = Garbage = 0;
            WorkedUs = 0;
#endif
        }

        private static void Tick()
        {
            var shows = (EdgesFor)Settings.GetInt(SettingId);
            // Not SessionActive: that stays true until the title screen, and the end of a session has emptied all this before.
            if (shows == EdgesFor.Nobody || !(NetManager.IsHost || NetManager.IsConnected))
            {
                if (_shown > 0) HideAll();
#if DEBUG
                Drawn?.Invoke(shows, false);
#endif
                return;
            }
#if DEBUG
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            System.Array.Clear(DrawnOf, 0, DrawnOf.Length);
            long used = System.GC.GetTotalMemory(false);
            double worked = Diagnostics.ThreadClock.NowMs;
            Draw(shows);
            WorkedUs += (long)(1000 * (Diagnostics.ThreadClock.NowMs - worked));
            used = System.GC.GetTotalMemory(false) - used;
            if (used > 0) Garbage += used;
            Ticks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
            Frames++;
            var wizards = GameController.playerScripts;
            int own = SessionLoadout.OwnSlot;
            if (wizards != null && own < wizards.Length) Drawn?.Invoke(shows, OffscreenIndicators.Covered(wizards[own]));
#else
            Draw(shows);
#endif
        }

        private static void Draw(EdgesFor shows)
        {
            _used = _made = 0;
#if DEBUG
            LeftOut = 0;
#endif
            var players = GameController.playerScripts;
            int own = SessionLoadout.OwnSlot;
            if (players != null && own < players.Length && !OffscreenIndicators.Covered(players[own]))
            {
                bool versus = GameController.pvpOn;
                _ownAt = players[own] != null ? (Vector2)players[own].transform.position : Vector2.zero;
                // Wizards first, for the pictures that there are; their numbers lie above those of enemies and helpers, the own one's above all others.
                int number = _below;
                for (int slot = 0; slot < players.Length; slot++)
                    if (slot != own) Wizard(players[slot], EdgeRules.OfWizard(shows, false, versus), ref number);
                if (versus) Likenesses(own, EdgeRules.OfWizard(shows, false, true), ref number);
                Wizard(players[own], EdgeRules.OfWizard(shows, true, versus), ref number);
                int ofWizards = _used, below = 0;
                if (shows == EdgesFor.Everybody) Enemies(ref below);
                if (versus && shows == EdgesFor.Everybody) Helpers(own, ref below);
                if (below != _below) Renumber(ofWizards, below);
            }
            HideFrom(_used);
#if DEBUG
            if (_made > MostMadeAtOnce) MostMadeAtOnce = _made;
#endif
        }

        // The number of enemies has changed: the wizards, laid already, go above the new ones.
        private static void Renumber(int ofWizards, int below)
        {
            for (int i = 0; i < ofWizards; i++)
            {
                var copies = _copies[i];
                Dress(copies, copies.Kind, copies.Number - _below + below, copies.Inner, copies.Apart);
            }
            _below = below;
        }

        private static void Wizard(Player? wizard, Edge kind, ref int number)
        {
            if (kind == Edge.None || wizard == null || !wizard.gameObject.activeInHierarchy || wizard.IsDead || !IsSeen(wizard.spriteRenderer)) return;
            Around(wizard, kind, number++);
        }

        // Versus: the clones and the likenesses of ice of the others. The own ones have no edge, or one would look for oneself at them.
        private static void Likenesses(int own, Edge kind, ref int number)
        {
            if (kind == Edge.None) return;
            for (int i = 0; i < _clones.Count; i++)
            {
                var clone = _clones[i];
                if (clone == null || !clone.gameObject.activeInHierarchy || WizardOf(clone) == null || WizardOf(clone).playerID == own || !IsSeen(PictureOfClone(clone))) continue;
                if (Follow(PictureOfClone(clone), kind, number, WizardOf(clone).spriteRenderer)) number++;
            }
            var decoys = IceDecoys.Here;
            for (int i = 0; i < decoys.Count; i++)
            {
                var decoy = decoys[i];
                if (decoy == null || !decoy.gameObject.activeInHierarchy || !IsSeen(decoy.spriteRenderer) || IsSecret(decoy)) continue;
                int slot = OwnerOf(decoy);
                if (slot >= 0 && slot != own) Around(decoy, kind, number++, PictureOfWizard(slot));
            }
        }

        private static SpriteRenderer? PictureOfWizard(int slot)
        {
            var wizards = GameController.playerScripts;
            return slot < wizards.Length && wizards[slot] != null ? wizards[slot].spriteRenderer : null;
        }

        // Versus: the minions, turrets and seekers of the others hurt too. In co-op those of a friend need no edge.
        private static void Helpers(int own, ref int number)
        {
            foreach (var puppet in EnemyStateSync.Puppets)
            {
                var body = puppet != null ? puppet.Entity : null;
                if (body == null || !body.gameObject.activeInHierarchy || !WizardHelpers.IsOne(body) || !IsSeen(body.spriteRenderer) || IsSecret(body)) continue;
                int slot = OwnerOf(body);
                if (slot >= 0 && slot != own) Around(body, Edge.Helper, number++);
            }
        }

        // -1: nobody's.
        private static int OwnerOf(Entity body)
        {
            if (body is ChargeFamiliar familiar) return familiar.parentEntity is Player wizard ? wizard.playerID : -1;
            int slot = body.attack != null && body.attack.atkInfo != null ? WizardCategory.SlotOf(body.attack.atkInfo.skillCategory, NetManager.MaxSlots) : -1;
            return slot >= 0 ? slot : WizardCategory.SlotOf(body.skillCategory, NetManager.MaxSlots);
        }

        private static void Enemies(ref int number)
        {
            var enemies = GameController.enemies; // without those that hide: the game takes them out while nobody can aim at them
            if (enemies == null) return;
            for (int i = 0; i < enemies.Count; i++)
            {
                if (enemies[i] == null || !enemies[i].activeInHierarchy) continue;
                var body = enemies[i].GetComponent<Entity>();
                // An enemy's likeness of ice has one like the enemy itself: without it, it would be told from the real one.
                if (body == null || !(body is Enemy || body is BasicMinion || body is IceDecoy) || !IsSeen(body.spriteRenderer) || IsSecret(body)) continue;
                Around(body, Edge.Enemy, number++);
            }
        }

        // Whoever the game means to be overlooked: a mimic that lies there as a chest, a coffin or a statue that stands there and was never struck, a plant that has not come up, and an enemy in hiding. And the dead.
        private static bool IsSecret(Entity body)
        {
            if (body.health != null && body.health.CurrentHealthValue <= 0) return true;
            if (body is SuperRogue rogue && EnemyStateSync.HidingOf(rogue) is SuperRogue.SuperRogueStealthState his && EnemyStateSync.IsHidden(his)) return true;
            var state = body.fsm?.currentState;
            return state is MimicEnemy.MimicIdleState || state is Enemy.StealthState hides && EnemyStateSync.IsHidden(hides)
                || state is Enemy.IdleState && (body is Coffin || body is MovingStatue) && IsUnhurt(body) || state is PoisonPlant.PoisonPlantSpawnState;
        }

        private static bool IsUnhurt(Entity body) => body.health == null || body.health.CurrentHealthValue >= (int)body.health.healthStat.ModifiedValue;

        private static bool IsSeen(SpriteRenderer? picture) =>
            picture != null && picture.enabled && picture.sprite != null && picture.color.a >= SeenFrom && picture.gameObject.activeInHierarchy;

        private static void Around(Entity body, Edge kind, int number, SpriteRenderer? signed = null)
        {
            // What it wears shows the ring of the wearer. The game gives a mask that ring only in the mask's own LateUpdate, so one that was put on just now has none yet.
            if (signed == null) signed = body.spriteRenderer;
            if (!Follow(body.spriteRenderer, kind, number, signed)) return;
#if DEBUG
            DrawnOf[(int)kind]++;
#endif
            if (!Headgear.EquippedHeadgearList.TryGetValue(body, out var hats) || hats == null) return;
            for (int i = 0; i < hats.Count; i++)
                if (hats[i] != null && IsSeen(PictureOf(hats[i]))) Follow(PictureOf(hats[i]), kind, number, signed);
        }

        // signed: at whose picture the game's sign is; everyone has to say it. False: it has no edge, as it is not to be seen. Whatever it is drawn with: wizards and many enemies have a palette; minions, seekers and others have
        // none ("Chaos/Sprite Diffuse Outline", "Chaos/Sprite (Unlit Outline)"), and only the shape of the picture counts for the ring.
        private static bool Follow(SpriteRenderer body, Edge kind, int number, SpriteRenderer signed)
        {
            var its = body.sharedMaterial;
            if (its == null) return false;
            // The game hides a body with a full flash in a clear colour, and lets one come or go by dissolving it.
            if (its.HasProperty(_flashes) && its.HasProperty(_flash) && its.GetFloat(_flashes) * (1f - its.GetColor(_flash).a) > 1f - SeenFrom || its.HasProperty(_dissolved) && its.GetFloat(_dissolved) > SeenFrom) return false;
            if (_used == _copies.Count)
            {
                if (!EdgeRules.MayMake(_made))
                {
#if DEBUG
                    LeftOut++;
#endif
                    return false;
                }
                _copies.Add(Make());
                _made++;
            }
            var copies = _copies[_used++];
#if DEBUG
            copies.Body = body;
#endif
            var picture = body.sprite;
            if (!ReferenceEquals(copies.Picture, picture)) SetPicture(copies, picture);
            var look = Looks[(int)kind];
            // The inner ring is the game's as long as it uses it: the signature that is ready shows there.
            Color sign = look.Dark ? SignAt(signed != null ? signed.sharedMaterial : null) : Color.clear;
            bool inner = look.Both && sign.a <= 0f;
            if (copies.Sign != sign)
            {
                copies.Sign = sign;
                if (!inner) copies.Bright.SetColor(_first, sign);
            }
            bool apart = kind != Edge.Own && look.Dark && ((Vector2)body.transform.position - _ownAt).sqrMagnitude < OnePlace * OnePlace * copies.Pixel * copies.Pixel;
            if (copies.Number != number || copies.Kind != kind || copies.Inner != inner || copies.Apart != apart) Dress(copies, kind, number, inner, apart);
            bool hasPalette = its.HasProperty(_palette);
            if (copies.Plain == hasPalette)
            {
                copies.Plain = !hasPalette;
                copies.Bright.shader = copies.Black.shader = Shader.Find(hasPalette ? WithPalette : WithoutPalette);
                copies.Row = -1f; // a palette is set anew
            }
            var palette = hasPalette ? its.GetTexture(_palette) : null;
            float row = hasPalette ? its.GetFloat(_row) : 0f, rows = hasPalette ? its.GetFloat(_rows) : 0f;
            if (hasPalette && (!ReferenceEquals(copies.Palette, palette) || copies.Row != row))
            {
                copies.Palette = palette;
                copies.Row = row;
                SetPalette(copies.Bright, palette, row, rows);
                SetPalette(copies.Black, palette, row, rows);
            }
            if (copies.Layer != body.gameObject.layer) SetLayer(copies, body.gameObject.layer);
            var at = body.transform;
            copies.Root.position = at.position;
            copies.Root.rotation = at.rotation;
            Vector3 size = at.lossyScale;
            if (body.flipX) size.x = -size.x;
            if (body.flipY) size.y = -size.y;
            copies.Root.localScale = size;
            if (_used <= _shown) return true;
            copies.Root.gameObject.SetActive(true);
            _shown = _used;
            return true;
        }

        private static Color SignAt(Material? its)
        {
            if (its == null || !its.HasProperty(_first)) return Color.clear;
            Color sign = its.GetColor(_first);
            if (sign.a > 0f) sign.a = 1f - OverDark * (1f - sign.a);
            return sign;
        }

        private static void HideAll()
        {
            Hide(0);
            _shown = 0;
        }

        private static void HideFrom(int first)
        {
            Hide(first);
            _shown = first;
        }

        private static void Hide(int first)
        {
            for (int i = first; i < _shown && i < _copies.Count; i++)
            {
                if (_copies[i].Root != null) _copies[i].Root.gameObject.SetActive(false);
                _copies[i].Picture = null; // a wizard's or an enemy's, which may be gone
#if DEBUG
                _copies[i].Body = null;
#endif
            }
        }

        private static Copies Make()
        {
            if (_root == null)
            {
                _root = new GameObject("WolMultiplayer outlines");
                Object.DontDestroyOnLoad(_root);
            }
            var made = new Copies { Root = new GameObject("outline").transform, Bright = NewMaterial(), Black = NewMaterial() };
            made.Root.gameObject.SetActive(false);
            made.Root.SetParent(_root.transform, false);
            made.Edge = MakeOne(made.Root, made.Bright);
            for (int i = 0; i < Beside; i++) made.Around[i] = MakeOne(made.Root, made.Black);
            made.Black.SetColor(_first, Color.clear);
            return made;
        }

        private static Material NewMaterial()
        {
            var made = new Material(Shader.Find(WithPalette)) { name = "WolMultiplayer outline" };
            made.SetColor("_Color", Color.white);
            made.SetColor("_FlashColor", Color.clear); // the body itself is not drawn
            made.SetFloat("_FlashAmount", 1f);
            return made;
        }

        private static SpriteRenderer MakeOne(Transform root, Material material)
        {
            var one = new GameObject("copy");
            one.transform.SetParent(root, false);
            var made = one.AddComponent<SpriteRenderer>();
            made.sharedMaterial = material;
            made.sortingLayerName = Layer;
            return made;
        }

        private static void Dress(Copies copies, Edge kind, int number, bool inner, bool apart)
        {
            var look = Looks[(int)kind];
            copies.Number = number;
            copies.Kind = kind;
            copies.Inner = inner;
            copies.Apart = apart;
            copies.Bright.SetColor(_first, inner ? look.Color : copies.Sign);
            copies.Bright.SetColor(_second, look.Color);
            copies.Black.SetColor(_second, apart ? look.Color : DarkRing);
            copies.Edge.sortingOrder = number * 2 + 1;
            foreach (var one in copies.Around)
            {
                one.enabled = look.Dark;
                one.sortingOrder = number * 2;
            }
            SetAround(copies);
        }

        private static void SetAround(Copies copies)
        {
            for (int i = 0; i < Beside; i++) copies.Around[i].transform.localPosition = (copies.Apart ? FurtherOut : 1f) * copies.Pixel * Ways[i];
        }

        private static void SetPalette(Material material, Texture? palette, float row, float rows)
        {
            material.SetTexture(_palette, palette);
            material.SetFloat(_row, row);
            material.SetFloat(_rows, rows);
        }

        private static void SetLayer(Copies copies, int layer)
        {
            copies.Layer = layer;
            copies.Edge.gameObject.layer = layer;
            foreach (var one in copies.Around) one.gameObject.layer = layer;
        }

        private static void SetPicture(Copies copies, Sprite picture)
        {
            copies.Picture = picture;
            copies.Edge.sprite = picture;
            foreach (var one in copies.Around) one.sprite = picture;
            float pixel = 1f / picture.pixelsPerUnit;
            if (copies.Pixel == pixel) return;
            copies.Pixel = pixel;
            SetAround(copies);
        }
    }
}
