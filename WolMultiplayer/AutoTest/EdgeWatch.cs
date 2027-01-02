#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// In every test and in every frame in which the option "Outlines" (ClearView.cs) has drawn: whose edge is there, and who has none. So joining, leaving, dying, coming back, a new floor, the
    /// forms of the last boss and the way back to the title are looked at wherever a test does them, at the choice that a player has who never chose. clear-view-who and clear-view-versus-who
    /// bring about what is rare, with "Players and Enemies", and count it. It asks the game's own state and the pictures, not the rules in ClearView.
    /// </summary>
    internal static class EdgeWatch
    {
        internal enum Saw { Look, Own, Friend, Opponent, Enemy, Helper, LikeOther, LikeOwn, Chest, Still, Hidden, DeadWizard, Ghost, NoHelper, Apart, GamesSign, ReadyOwn, ReadyFriend, ReadyOpponent, ReadyLikeness, NewMask, Armored, Boss, Off }

        private static readonly int[] _saw = new int[Enum.GetValues(typeof(Saw)).Length];
        private static readonly List<string> _bosses = new List<string>();
        internal static bool Watching;
        internal static bool Closely; // also searches the scene for clones and ghosts, which takes time: for the tests of the outlines themselves
        private const int SearchEvery = 3; // frames
        internal static int Wrong { get; private set; }
        internal static string First { get; private set; } = "";

        internal static int Of(Saw what) => _saw[(int)what];
        internal static int Bosses => _bosses.Count; // forms of the last boss that had an edge
        internal static string Summary => string.Join(", ", ((Saw[])Enum.GetValues(typeof(Saw))).Where(one => Of(one) > 0).Select(one => one + " " + Of(one)).ToArray());

        internal static void Begin()
        {
            Array.Clear(_saw, 0, _saw.Length);
            _bosses.Clear();
            Wrong = 0;
            First = "";
            Closely = false;
            _told.Clear();
            EdgePixels.Begin();
            Watching = true;
            ClearView.Drawn = Drawn;
        }

        private static void Note(Saw what) => _saw[(int)what]++;

        private static void Say(string what)
        {
            if (Wrong++ > 0) return;
            First = $"{what} (scene {ActiveScene.Name}, frame {Time.frameCount})";
            Plugin.Log.LogWarning("[Outlines] " + First);
        }

        // covered: a window lies over the own screen, and nobody has one.
        private static void Drawn(EdgesFor shows, bool covered)
        {
            if (!Watching) return;
            bool session = NetManager.IsHost || NetManager.IsConnected;
            if (shows == EdgesFor.Nobody || !session || covered)
            {
                Note(Saw.Off);
                if (ClearView.Shown != 0 || ClearView.AnyOn) Say($"an edge is there at choice {shows}, session {session}, covered {covered}");
                return;
            }
            Note(Saw.Look);
            var wizards = GameController.playerScripts;
            int own = NetManager.IsHost ? 0 : NetManager.OwnSlot;
            bool versus = GameController.pvpOn;
            for (int i = 0; i < ClearView.Shown; i++) LookAt(i, ClearView.BodyAt(i), ClearView.KindAt(i), shows, own, versus);
            for (int slot = 0; slot < wizards.Length; slot++) LookFor(wizards[slot], slot == own, shows, versus);
            if (shows == EdgesFor.Everybody) LookForEnemies();
            LookForLikenesses(shows, own, versus);
        }

        // No edge, as the pictures are made a few in each drawing (EdgeRules.MostAtOnce): only in a drawing that made as many as it may.
        private static bool NotYetMade(Edge kind) => kind == Edge.None && ClearView.StillMaking;

        private static bool Visible(SpriteRenderer? picture) =>
            picture != null && picture.enabled && picture.gameObject.activeInHierarchy && picture.sprite != null && picture.color.a >= 0.5f && !GoneByShader(picture.sharedMaterial);

        // Whatever it is drawn with: this look once took a body without a palette for one that is not to be seen, as the option did, and so was silent about minions and the last boss without an edge.
        private static bool GoneByShader(Material its) => its == null || its.HasProperty("_FlashAmount") && its.HasProperty("_FlashColor") && its.GetFloat("_FlashAmount") > 0.5f && its.GetColor("_FlashColor").a < 0.5f || its.HasProperty("_DissolveAmount") && its.GetFloat("_DissolveAmount") > 0.5f;

        private static bool HasGamesSecondRing(SpriteRenderer picture) => picture.sharedMaterial.HasProperty("_OutlineColor2") && picture.sharedMaterial.GetColor("_OutlineColor2").a > 0f;

        private static Color SignOf(SpriteRenderer picture) => picture.sharedMaterial != null && picture.sharedMaterial.HasProperty("_OutlineColor") ? picture.sharedMaterial.GetColor("_OutlineColor") : Color.clear;

        // Our dark ring lies over the game's sign at a wizard, so our edge has to show it itself, in its colour and no fainter; that of a likeness shows its wizard's, or it is told from it.
        private static void SignShows(int i, Player? wizard, string name)
        {
            if (wizard == null || wizard.spriteRenderer == null) return;
            Color sign = SignOf(wizard.spriteRenderer), ring = ClearView.InnerRingOf(i);
            if (sign.a > 0f ? ring.a < sign.a || ring.r != sign.r || ring.g != sign.g || ring.b != sign.b : ClearView.KindAt(i) != Edge.Own && ring.a > 0f) Say($"the edge of {name} shows the sign {ring}, and P{wizard.playerID} has {sign}");
        }

        // Every edge that is there.
        private static void LookAt(int i, SpriteRenderer? body, Edge kind, EdgesFor shows, int own, bool versus)
        {
            if (body == null) { Say($"an edge of kind {kind} over something that is gone"); return; }
            if (!ClearView.Fits(body)) Say($"the edge of {body.name} is not where it is, or of another picture");
            if (!Visible(body)) Say($"{body.name} of {body.transform.root.name} is not to be seen and has an edge");
            bool sign = body.sharedMaterial.HasProperty("_OutlineColor") && body.sharedMaterial.GetColor("_OutlineColor").a > 0f;
            if (sign) Note(Saw.GamesSign);
            bool wizards = kind == Edge.Own || kind == Edge.Friend || kind == Edge.Opponent;
            if (Closely) EdgePixels.Look(body, kind, ClearView.EdgeAt(i), ClearView.PixelAt(i), ClearView.ColorOf(kind), wizards ? ClearView.InnerRingOf(i) : Color.clear);
            if (sign && !wizards && ClearView.InnerRingOf(i).a > 0f) Say($"the edge of {body.name} covers the game's own sign");
            if (ClearView.IsApart(i)) Note(Saw.Apart);
            if (shows < EdgesFor.Players && kind != Edge.Own) Say($"{kind} at the choice {shows}");
            if (shows < EdgesFor.Everybody && (kind == Edge.Enemy || kind == Edge.Helper)) Say($"{kind} at the choice {shows}");
            if (body.GetComponentInParent<Ghost>() != null) Say("a ghost has an edge");
            var entity = body.GetComponentInParent<Entity>();
            if (entity == null) return; // a hat, or a clone of chaos: see LookForLikenesses
            if (entity.health != null && entity.health.CurrentHealthValue <= 0 && !(entity is Player)) Say($"{entity.name} is dead and has an edge");
            bool right = kind == Edge.Own ? entity is Player self && self.playerID == own
                : kind == Edge.Friend ? !versus && entity is Player friend && friend.playerID != own
                : kind == Edge.Opponent ? versus && (entity is IceDecoy || entity is Player other && other.playerID != own)
                : kind == Edge.Helper ? versus && WizardHelpers.IsOne(entity)
                : kind == Edge.Enemy && !(entity is Player) && !WizardHelpers.IsOne(entity);
            if (entity is Player signed)
            {
                SignShows(i, signed, body.name);
                if (!ReferenceEquals(body, signed.spriteRenderer) && SignOf(signed.spriteRenderer).a > 0f && SignOf(body) != SignOf(signed.spriteRenderer)) Note(Saw.NewMask); // the game has not given it the ring yet
                if (signed.overdriveReady && HasGamesSecondRing(body)) Note(kind == Edge.Own ? Saw.ReadyOwn : kind == Edge.Friend ? Saw.ReadyFriend : Saw.ReadyOpponent);
            }
            if (kind == Edge.Enemy && HasGamesSecondRing(body) && Mathf.Min(SignOf(body).g, SignOf(body).b) < 0.5f) Note(Saw.Armored); // not while it fades in, white
            if (!right) Say($"{entity.name} has the edge of kind {kind}, versus {versus}, own slot {own}");
            Note(kind == Edge.Own ? Saw.Own : kind == Edge.Friend ? Saw.Friend : kind == Edge.Opponent ? Saw.Opponent : kind == Edge.Helper ? Saw.Helper : Saw.Enemy);
        }

        private static void LookFor(Player? wizard, bool isOwn, EdgesFor shows, bool versus)
        {
            if (wizard == null) return;
            var kind = ClearView.EdgeOf(wizard.spriteRenderer);
            if (wizard.IsDead)
            {
                Note(Saw.DeadWizard);
                if (kind != Edge.None) Say($"P{wizard.playerID} has fallen and has the edge {kind}");
                return;
            }
            if (!Visible(wizard.spriteRenderer)) return;
            var meant = isOwn ? Edge.Own : shows < EdgesFor.Players ? Edge.None : versus ? Edge.Opponent : Edge.Friend;
            if (kind != meant && !NotYetMade(kind)) Say($"P{wizard.playerID} in {wizard.fsm?.currentStateName} has the edge {kind}, not {meant}");
        }

        private static void LookForEnemies()
        {
            foreach (var puppet in EnemyStateSync.Puppets)
            {
                var enemy = puppet != null ? puppet.Entity as Enemy : null;
                if (enemy == null || enemy.spriteRenderer == null || enemy.fsm == null) continue;
                var kind = ClearView.EdgeOf(enemy.spriteRenderer);
                string state = enemy.fsm.currentStateName;
                bool hidden = !Visible(enemy.spriteRenderer);
                bool lies = enemy is MimicEnemy && state == "Idle";
                bool still = enemy is Coffin && state == "Idle" && enemy.health.CurrentHealthValue >= (int)enemy.health.healthStat.ModifiedValue;
                if (lies) Note(Saw.Chest);
                if (still) Note(Saw.Still);
                if (hidden && enemy.gameObject.activeInHierarchy && enemy.health.CurrentHealthValue > 0) Note(Saw.Hidden);
                if ((lies || still || hidden) && kind != Edge.None) Say($"{enemy.name} in {state} is not to be told, and has the edge {kind}");
                if (enemy is FinalBoss last && kind == Edge.Enemy)
                {
                    Note(Saw.Boss);
                    string form = last.chaosMode ? "1" : last.superMode ? "3" : "2";
                    if (!_bosses.Contains(form)) _bosses.Add(form);
                }
                // One that stands there for all to see, alive, and that the game counts among the enemies.
                if (!lies && !still && !hidden && kind == Edge.None && !ClearView.StillMaking && (state == "Chase" || enemy is FinalBoss && (state == "Ready" || state == "Idle")) && GameController.enemies.Contains(enemy.gameObject) && enemy.health.CurrentHealthValue > 0)
                    Say($"{enemy.name} in {state} has no edge: {LookOf(enemy)}");
            }
        }

        private static void LookForLikenesses(EdgesFor shows, int own, bool versus)
        {
            if (Closely && Time.frameCount % SearchEvery == 0)
            {
                foreach (var ghost in SceneThings.All<Ghost>()) if (ghost != null) Note(Saw.Ghost);
                foreach (var clone in SceneThings.All<ChaosClone>()) if (clone != null && Picture(clone) != null) LikenessIn(Picture(clone), Of(clone), shows, own, versus, clone.name);
            }
            foreach (var decoy in IceDecoys.Here)
                if (decoy != null && decoy.fsm?.currentStateName != "Dead" && decoy.health.CurrentHealthValue > 0 && decoy.attack?.atkInfo != null && WizardCategory.SlotOf(decoy.attack.atkInfo.skillCategory, NetManager.MaxSlots) is int slot && slot >= 0)
                    LikenessIn(decoy.spriteRenderer, slot, shows, own, versus, decoy.name);
            foreach (var puppet in EnemyStateSync.Puppets)
                if (puppet != null && puppet.Entity != null && WizardHelpers.IsOne(puppet.Entity)) AHelper(puppet.Entity, shows, own, versus);
        }

        // Whose it is stands at the end of its name: the game puts it there as it is summoned.
        internal static int OwnerOf(Entity helper)
        {
            if (helper is ChargeFamiliar familiar) return familiar.parentEntity is Player wizard ? wizard.playerID : -1;
            string name = helper.name;
            return name.Length > 7 && name.Substring(name.Length - 7, 6) == "Player" ? name[name.Length - 1] - '0' : -1;
        }

        private static readonly HashSet<string> _told = new HashSet<string>();

        private static void AHelper(Entity helper, EdgesFor shows, int own, bool versus)
        {
            int slot = OwnerOf(helper);
            var picture = helper.spriteRenderer;
            var kind = ClearView.EdgeOf(picture);
            bool others = versus && slot >= 0 && slot != own && shows == EdgesFor.Everybody;
            if (!others)
            {
                Note(Saw.NoHelper);
                if (kind != Edge.None) Say($"{helper.name} has the edge {kind}, versus {versus}, own slot {own}, choice {shows}");
                return;
            }
            if (kind != Edge.None) return; // LookAt has judged and counted it
            string look = LookOf(helper);
            if (_told.Count < 20 && _told.Add(helper.name + look)) Plugin.Log.LogInfo($"[Outlines] {helper.name} has no edge: {look}");
            // By the picture alone, whatever it is drawn with: one that the player sees.
            if (Visible(picture) && helper.health.CurrentHealthValue > 0 && !ClearView.StillMaking)
                Say($"{helper.name} of P{slot} is there and has no edge: {look}");
        }

        private static string LookOf(Entity body)
        {
            var picture = body.spriteRenderer;
            var its = picture != null ? picture.sharedMaterial : null;
            return $"{body.GetType().Name} health={body.health?.CurrentHealthValue} attack={body.attack?.atkInfo?.skillCategory} category={body.skillCategory} " + (picture == null || its == null ? "no picture" :
                $"on={picture.enabled && picture.gameObject.activeInHierarchy} alpha={picture.color.a:F1} sprite={picture.sprite != null} shader={its.shader.name} palette={its.HasProperty("_Palette")}"
                + (its.HasProperty("_OutlineColor2") ? $" rings={its.GetColor("_OutlineColor").a:F1}/{its.GetColor("_OutlineColor2").a:F1}" : "")
                + (its.HasProperty("_FlashAmount") ? $" flash={its.GetFloat("_FlashAmount"):F1}" : "") + (its.HasProperty("_DissolveAmount") ? $" dissolve={its.GetFloat("_DissolveAmount"):F1}" : ""));
        }

        private static readonly HarmonyLib.AccessTools.FieldRef<ChaosClone, Player> Whose = HarmonyLib.AccessTools.FieldRefAccess<ChaosClone, Player>("parentPlayer");
        private static readonly HarmonyLib.AccessTools.FieldRef<ChaosClone, SpriteRenderer> Picture = HarmonyLib.AccessTools.FieldRefAccess<ChaosClone, SpriteRenderer>("sprite");
        private static int Of(ChaosClone clone) => Whose(clone) != null ? Whose(clone).playerID : -1;

        // It has the edge of its wizard, or it is told from it. In co-op, and the own ones: none.
        private static void LikenessIn(SpriteRenderer picture, int slot, EdgesFor shows, int own, bool versus, string name)
        {
            if (!Visible(picture)) return;
            var kind = ClearView.EdgeOf(picture);
            var meant = versus && slot != own && slot >= 0 && shows >= EdgesFor.Players ? Edge.Opponent : Edge.None;
            Note(slot == own ? Saw.LikeOwn : Saw.LikeOther);
            if (kind != meant && !NotYetMade(kind)) Say($"{name} of P{slot} ({picture.name}) has the edge {kind}, not {meant}");
            if (kind != Edge.Opponent || meant != kind) return;
            var wizard = GameController.playerScripts[slot];
            for (int i = 0; i < ClearView.Shown; i++)
                if (ReferenceEquals(ClearView.BodyAt(i), picture)) SignShows(i, wizard, name);
            if (wizard != null && wizard.overdriveReady) Note(Saw.ReadyLikeness);
        }

        /// <summary>At the end of every run.</summary>
        internal static void Tell(IScenarioHost test)
        {
            Watching = false;
            if (Wrong > 0) test.Fail("outlines", $"{Wrong} wrong, the first: {First}; {Summary}");
            else test.Note("outlines", Of(Saw.Look) + Of(Saw.Off) == 0 ? "never looked at" : Summary);
        }
    }
}
#endif
