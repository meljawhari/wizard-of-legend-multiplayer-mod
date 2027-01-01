using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // People who change the run for the whole party: in the hub the boss rush, the harder run, random builds, the first
    // area and the jeweler; in front of the last boss the one who starts the run over; in the own room the mirror that leads to
    // the tutorial. The game does what they promise on the screen of whoever talks. A guest's yes therefore goes to the host,
    // which does it for the run or refuses, and tells everybody. With the deed the host puts the price on the guest's
    // account (BuyerPlatinum), so it is paid once, also by a guest that loses the connection before the answer. Until the answer comes
    // its dialogue waits and cannot be left. If two say yes at once, the host's order counts.
    // The host itself deals with them as in the game. What a random build gives: RandomBuildSync.
    // Wire format and rules: RunChoiceWire.
    [ModFeature]
    internal static class RunChoiceSync
    {
        private const string Rush = "RushRunMod", Hard = "HardRunMod", Random = "RandomRun";
        private const string MirrorInOwnRoom = "Mirror-PlayerRoom";

        private static readonly Type[] Sellers =
        {
            typeof(BossRushNpc), typeof(DifficultyNpc), typeof(RandomBuildNpc), typeof(EpicBeardWizardNpc), typeof(JewelerNpc), typeof(LoopNpc)
        };

        private static readonly FieldInfo Harder = AccessTools.Field(typeof(DifficultyNpc), "difficultySet");
        private static readonly FieldInfo RushPortal = AccessTools.Field(typeof(BossRushNpc), "bossRushTP");
        private static readonly FieldInfo GoldReturn = AccessTools.Field(typeof(JewelerNpc), "goldReturn");
        private static readonly FieldInfo JewelerEnd = AccessTools.Field(typeof(JewelerNpc), "endDialogIndex");
        private static readonly FieldInfo LoopReady = AccessTools.Field(typeof(LoopNpc), "loopReady");
        private static readonly FieldInfo LoopStarted = AccessTools.Field(typeof(LoopNpc), "loopStarted");
        private static readonly FieldInfo ToTutorial = AccessTools.Field(typeof(MirrorNpc), "loadTutorial");
        private static readonly MethodInfo OpenRushPortal = AccessTools.Method(typeof(BossRushNpc), "EnableTeleporter");
        private static readonly MethodInfo InitiateLoop = AccessTools.Method(typeof(LoopNpc), "InitiateLoop");

        private static byte _taken; // guest: what the host said last

        // Guest: a yes that the host has not answered yet.
        private static RunChoice _asked;
        private static Npc? _asking;

        /// <summary>Guest: this one waits for the host's answer.</summary>
        internal static bool Asks(Npc npc) => _asked != RunChoice.None && npc == _asking;

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.HubChoice, (from, data) =>
            {
                if (!NetManager.IsHost) { GuestReceive(RunChoiceWire.Read(data)); return; }
                RunChoice choice = RunChoiceWire.ReadGuest(data, out string relic);
                if (choice == RunChoice.None) RandomBuildSync.HostReceive(from, relic);
                else HostAsked(from, choice);
            });
            Pump.Add(674, "run choices", () => { if (IsGuest) Follow(); });
            WorldReplay.Served += (connId, slot) =>
                NetManager.SendToSlot(slot, MsgType.HubChoice, RunChoiceWire.Write(new RunChoiceNews { Taken = InForce() }));
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(RunChoiceSync), name);
            foreach (Type seller in Sellers)
                h.Patch(AccessTools.DeclaredMethod(seller, "HandleConditionalInteraction"),
                    prefix: Own(nameof(StepPrefix)), postfix: Own(nameof(StepPostfix)));
            h.Patch(AccessTools.DeclaredMethod(typeof(LoopNpc), "Exiting"), prefix: Own(nameof(LoopBeginsPrefix)));
            h.Patch(AccessTools.Method(typeof(LoopNpc), "LoadLoop"), prefix: Own(nameof(HostLoadsPrefix)));
            h.Patch(AccessTools.DeclaredMethod(typeof(MirrorNpc), "Exiting"),
                prefix: Own(nameof(MirrorPrefix)), postfix: Own(nameof(MirrorPostfix)));
        }

        private static void OnSessionEnd()
        {
            _taken = 0;
            Forget();
        }

        // Whoever was asked is gone with its scene, also if the host left before it had answered.
        private static void ForgetGone()
        {
            if (_asking == null) Forget();
        }

        private static void Forget()
        {
            _asked = RunChoice.None;
            _asking = null;
        }

        // Host, before the scene change is relayed: the guests' own LoadLevel clears the rest.
        internal static void HostLoads(string scene)
        {
            if (RunChoices.NewStart(scene, SceneManager.GetActiveScene().name)) Tell(new RunChoiceNews());
        }

        // ---- the dialogues ----

        // The next line is the one for which the game takes the platinum.
        private static RunChoice ChoiceAt(Npc npc)
        {
            int line = npc.CurrentDialogIndex;
            if (npc is BossRushNpc) return line == 3 ? RunChoice.BossRush : RunChoice.None;
            if (npc is DifficultyNpc) return line == 3 ? RunChoice.HardMode : RunChoice.None;
            if (npc is RandomBuildNpc) return line == 2 ? RunChoice.RandomBuild : RunChoice.None;
            if (npc is JewelerNpc) return line == 3 ? RunChoice.Gold : RunChoice.None;
            if (npc is LoopNpc) return line == 4 ? RunChoice.Loop : RunChoice.None;
            return line >= 4 && line <= 8 ? (RunChoice)((int)RunChoice.IceFirst + line - 4) : RunChoice.None;
        }

        // What they say to somebody who comes too late.
        private static int LineAfter(Npc npc)
        {
            if (npc is RandomBuildNpc) return 3;
            if (npc is EpicBeardWizardNpc) return 8;
            if (npc is JewelerNpc) return (int)JewelerEnd.GetValue(npc);
            return npc is LoopNpc ? 5 : 4;
        }

        internal static int CostOf(Npc npc) =>
            (int)AccessTools.Field(npc.GetType(), npc is LoopNpc ? "platCost" : "cost").GetValue(npc);

        private static bool StepPrefix(Npc __instance, ref bool __result, out RunChoice __state)
        {
            __state = RunChoice.None;
            if (!NetManager.SessionActive) return true;
            if (__instance == _asking)
            {
                __result = true; // the question stays until the host has answered
                return false;
            }
            RunChoice choice = ChoiceAt(__instance);
            if (choice == RunChoice.None) return true;
            if (RunChoices.Has(NetManager.IsHost ? InForce() : _taken, choice))
            {
                __instance.CurrentDialogIndex = LineAfter(__instance); // somebody said yes while this one was asked
                __result = false;
                return false;
            }
            if (NetManager.IsHost)
            {
                __state = choice;
                return true;
            }
            if (Player.platWallet.balance < CostOf(__instance)) return true; // they say so themselves
            _asked = choice;
            _asking = __instance;
            NetManager.SendMsg(MsgType.HubChoice, RunChoiceWire.WriteYes(choice));
            __result = true;
            return false;
        }

        // The host's own wizard. The run starts over only when that dialogue is closed, but the game holds everybody from here on.
        private static void StepPostfix(RunChoice __state)
        {
            if (__state == RunChoice.None || !RunChoices.Has(InForce(), __state)) return;
            if (__state == RunChoice.Loop) TellAgreed(NetManager.OwnSlot);
            else TellDone(__state, NetManager.OwnSlot);
        }

        private static void LoopBeginsPrefix(LoopNpc __instance)
        {
            if (NetManager.HostsSession && (bool)LoopReady.GetValue(__instance)) TellDone(RunChoice.Loop, NetManager.OwnSlot);
        }

        private static bool HostLoadsPrefix() => !IsGuest;

        // The game loads the tutorial here, which a guest may not.
        private static void MirrorPrefix(MirrorNpc __instance, out bool __state)
        {
            __state = (bool)ToTutorial.GetValue(__instance);
            if (__state && NetManager.HostsSession) TellDone(RunChoice.Tutorial, NetManager.OwnSlot);
        }

        private static void MirrorPostfix(MirrorNpc __instance, bool __state)
        {
            if (!__state || !IsGuest) return;
            ToTutorial.SetValue(__instance, false);
            NetManager.SendMsg(MsgType.HubChoice, RunChoiceWire.WriteYes(RunChoice.Tutorial));
        }

        // ---- host ----

        // What this screen's game has. Read from the game, because the host may have paid before anybody was connected.
        internal static byte InForce() => InForce(SceneLook.All<LoopNpc>());

        // For who asks in every frame and has them at hand: the search takes 2 to 3 ms in the hub.
        internal static byte InForce(System.Collections.Generic.IEnumerable<LoopNpc> loops)
        {
            byte taken = 0;
            void Add(RunChoice choice, bool on) { if (on) taken |= RunChoices.Flag(choice); }
            RunModifier mods = GameController.runModifier;
            if (mods != null)
            {
                Add(RunChoice.BossRush, mods.HasMod(Rush));
                Add(RunChoice.HardMode, mods.HasMod(Hard));
                Add(RunChoice.RandomBuild, mods.HasMod(Random));
            }
            // After a run these two stay as they were until the hub is there again.
            if (!GameController.resetHubVars || SceneManager.GetActiveScene().name == "Hub")
            {
                Add(RunChoice.IceFirst, EpicBeardWizardNpc.levelLocked);
                Add(RunChoice.Gold, JewelerNpc.goldTraded);
            }
            foreach (var npc in loops)
                Add(RunChoice.Loop, (bool)LoopReady.GetValue(npc) || (bool)LoopStarted.GetValue(npc));
            return taken;
        }

        private static void Tell(RunChoiceNews news) => NetManager.SendMsg(MsgType.HubChoice, RunChoiceWire.Write(news));

        private static void TellAgreed(int slot) =>
            Tell(new RunChoiceNews { Answer = RunAnswer.Agreed, Choice = RunChoice.Loop, Slot = (byte)slot, Taken = InForce() });

        private static void TellDone(RunChoice choice, int slot)
        {
            var news = new RunChoiceNews { Answer = RunAnswer.Done, Choice = choice, Slot = (byte)slot, Taken = InForce() };
            Tell(news);
            Plugin.Log.LogInfo($"[Hub] Slot {slot} said yes to {choice}");
            if (slot != NetManager.OwnSlot) GameUI.BroadcastNoticeMessage(RunChoices.Text(news, PlayerNames.Of(slot)));
        }

        private static Player? Wizard(int slot)
        {
            Player[] wizards = GameController.playerScripts;
            return wizards != null && slot < wizards.Length ? wizards[slot] : null;
        }

        private static Npc? Offering(RunChoice choice)
        {
            foreach (UnityEngine.Object found in UnityEngine.Object.FindObjectsOfType(SellerOf(choice)))
                if (choice != RunChoice.Tutorial || ((Npc)found).myDialogID == MirrorInOwnRoom) return (Npc)found;
            return null;
        }

        // Somebody whom this save has not unlocked is in the scene too, switched off.
        private static Npc? NotUnlocked(RunChoice choice)
        {
            foreach (UnityEngine.Object found in Resources.FindObjectsOfTypeAll(SellerOf(choice)))
                if (((Npc)found).gameObject.scene == SceneManager.GetActiveScene()) return (Npc)found; // a prefab is in none
            return null;
        }

        // A no sounds and looks as in the shops, on every screen (ShopSounds.Answer). asked: the one the own wizard talks to.
        // Also over an empty place, if the person is not there for this save: the friend stands in front of it.
        private static void ShowRefusal(RunChoice choice, int slot, Npc? asked)
        {
            Npc? npc = asked != null ? asked : Offering(choice);
            if (npc == null && choice != RunChoice.Tutorial) npc = NotUnlocked(choice);
            if (npc == null && slot != NetManager.OwnSlot) return; // this screen is in another scene
#if DEBUG
            StatRefused++;
#endif
            FriendSounds.Play("MenuError", Wizard(slot));
            if (npc != null) npc.PlayEmote(ShopSounds.No);
        }

        private static void HostAsked(int slot, RunChoice choice)
        {
            Player? wizard = Wizard(slot);
            Npc? offers = Offering(choice);
            bool near = offers != null && wizard != null && FloorLootSync.IsNear(offers, wizard);
            int price = offers == null || choice == RunChoice.Tutorial ? 0 : CostOf(offers);
            RunAnswer answer = RunChoices.Decide(InForce(), choice, offers != null, near, LoadingScreen.loading || !PumpStages.CanLoadLevel(), BuyerPlatinum.BalanceOf(slot) >= price);
            if (answer == RunAnswer.Done)
            {
                BuyerPlatinum.Charge(slot, price); // first, so that it is paid when the news comes
                if (choice == RunChoice.Loop) TellAgreed(slot);
                Do(choice, offers!);
                ShowThanks(choice, false);
                TellDone(choice, slot);
                if (choice == RunChoice.Tutorial) GameController.LoadLevel("Tutorial"); // after the news, which the relay of the scene must not overtake
                return;
            }
            ThrottledLog.Info("run choice", $"[Hub] Slot {slot} may not have {choice}: {answer}", burst: 5);
            Tell(new RunChoiceNews { Answer = answer, Choice = choice, Slot = (byte)slot, Taken = InForce() });
            ShowRefusal(choice, slot, null);
        }

        private static Type SellerOf(RunChoice choice)
        {
            switch (choice)
            {
                case RunChoice.BossRush: return typeof(BossRushNpc);
                case RunChoice.HardMode: return typeof(DifficultyNpc);
                case RunChoice.RandomBuild: return typeof(RandomBuildNpc);
                case RunChoice.Gold: return typeof(JewelerNpc);
                case RunChoice.Loop: return typeof(LoopNpc);
                case RunChoice.Tutorial: return typeof(MirrorNpc);
                default: return typeof(EpicBeardWizardNpc);
            }
        }

        // What the game does after it has taken the platinum.
        private static void Do(RunChoice choice, Npc npc)
        {
            switch (choice)
            {
                case RunChoice.BossRush:
                    GameController.runModifier.AddMod(new RushRunMod());
                    OpenRushPortal.Invoke(npc, null);
                    break;
                case RunChoice.HardMode:
                    GameController.runModifier.AddMod(new HardRunMod());
                    Harder.SetValue(null, true);
                    break;
                case RunChoice.RandomBuild:
                    GameController.runModifier.AddMod(new RandRunMod());
                    break;
                case RunChoice.Gold:
                    JewelerNpc.goldTraded = true;
                    Player.goldWallet.Deposit((int)GoldReturn.GetValue(npc)); // the guests' purse follows, see GoldBalance
                    break;
                case RunChoice.Loop:
                    StartLoop((LoopNpc)npc);
                    break;
                case RunChoice.Tutorial:
                    break;
                default:
                    EpicBeardWizardNpc.levelLocked = true;
                    GameController.NextLevelName = RunChoices.Area(choice); // the guests get the new order, see BiomeOrderPatch
                    break;
            }
        }

        // What the game shows when the platinum is taken, for whoever did not have the game's own dialogue do it.
        // The voice is for the buyer only.
        private static void ShowThanks(RunChoice choice, bool mine)
        {
            if (choice == RunChoice.Tutorial) return; // the loading screen follows
            var npc = (Npc?)UnityEngine.Object.FindObjectOfType(SellerOf(choice));
            if (npc == null) return;
            Vector3 above = npc.transform.position + 2.75f * Vector3.up;
            string voice;
            switch (choice)
            {
                case RunChoice.BossRush:
                    Vector3 portal = ((GameObject)RushPortal.GetValue(npc)).transform.position;
                    Sparkle(portal, 7);
                    Sparkle(portal + 2f * Vector3.up, 4);
                    Sparkle(portal + 1.5f * Vector3.left, 3);
                    Sparkle(portal + 1.5f * Vector3.right, 3);
                    voice = "BossRush0";
                    break;
                case RunChoice.Loop:
                    npc.PlayDefaultEmote();
                    voice = "Looper0";
                    break;
                case RunChoice.RandomBuild:
                    Emote(11, above);
                    voice = "Shuffler0";
                    break;
                case RunChoice.Gold:
                    Emote(1, above);
                    voice = "Jeweler0";
                    break;
                default: // the harder run and the first area: two old wizards
                    Emote(12, above);
                    voice = "OldWizard0";
                    break;
            }
            if (mine) SoundManager.PlayAudio(voice, 1f, false, -1f, -1f);
        }

        // New powers for a wizard. Whoever talks sees this from the game. A wizard that comes back later and has them already
        // stands elsewhere, or the seller is not there.
        internal static void SparkleBeside(Npc? seller, Player wizard, int count)
        {
            if (seller != null && FloorLootSync.IsNear(seller, wizard)) Sparkle(wizard.transform.position + 0.25f * Vector3.up, count);
        }

        private static void Sparkle(Vector3 at, int count) =>
            PoolManager.GetPoolItem<ParticleEffect>("SparkleAura").Emit(count, at, null, null, 0f, null, null);

        internal static void Emote(int kind, Vector3 at) =>
            PoolManager.GetPoolItem<EmoteEmitter>().Emit((EmoteType)kind, 1, at, null, null, 0f, null, null);

        // As LoopNpc.Exiting, also while somebody else on this screen talks to it.
        private static void StartLoop(LoopNpc npc)
        {
            if ((bool)LoopStarted.GetValue(npc)) return;
            if (IsOpen(npc)) CloseDialogue(npc);
            npc.player = null;
            npc.activationTrigger.enabled = false;
            LoopReady.SetValue(npc, false);
            LoopStarted.SetValue(npc, true);
            GameController.PauseAllPlayers(true);
            npc.StartCoroutine((System.Collections.IEnumerator)InitiateLoop.Invoke(npc, null));
        }

        internal static bool IsOpen(Npc npc) =>
            npc.player != null && GameUI.dialogManager.IsActive && DialogManager.currentDialogID == npc.myDialogID;

        private static void CloseDialogue(Npc npc)
        {
            GameUI.dialogManager.ResetDialog(npc.myDialogID, 0);
            GameUI.dialogManager.Deactivate(false);
        }

        // ---- guest ----

        private static void GuestReceive(RunChoiceNews news)
        {
            _taken = news.Taken;
            Follow();
            if (news.Answer == RunAnswer.State) return;
            if (news.Answer == RunAnswer.Roll) { RandomBuildSync.RollLate(); return; }
            bool mine = news.Slot == NetManager.OwnSlot, done = news.Answer == RunAnswer.Done;
            if (!done && news.Answer != RunAnswer.Agreed)
            {
                if (mine) GameUI.BroadcastNoticeMessage(RunChoices.Text(news, "")); // why, for the one who asked
                ShowRefusal(news.Choice, news.Slot, mine ? _asking : null);
                if (mine && news.Choice == _asked) Answered(false);
                return;
            }
            bool begins = done && news.Choice == RunChoice.Loop; // all has been said when it was agreed
            if (!begins && !mine)
                GameUI.BroadcastNoticeMessage(RunChoices.Text(news, PlayerNames.Of(news.Slot)));
            if (news.Answer == RunAnswer.Agreed)
            {
                ShowThanks(news.Choice, mine);
                GameController.PauseAllPlayers(true);
                return;
            }
            if (mine && news.Choice == _asked) Answered(done);
            if (done && !begins) ShowThanks(news.Choice, mine);
            if (begins)
                foreach (var npc in UnityEngine.Object.FindObjectsOfType<LoopNpc>()) StartLoop(npc);
        }

#if DEBUG
        internal static int StatRefused; // seen on this screen, whoever was refused
#endif

        private static void Answered(bool done)
        {
            Npc? npc = _asking;
            RunChoice choice = _asked;
            Forget();
            if (done) SoundManager.PlayAudio("MenuBuy", 1f, false, -1f, -1f);
            if (npc == null || !IsOpen(npc)) return; // the scene has changed meanwhile
            if (!done || choice == RunChoice.Loop)
            {
                npc.playerLeavingDialog = true;
                return;
            }
            // The jeweler has a line of its own for the trade.
            npc.CurrentDialogIndex = npc is JewelerNpc ? 3 : LineAfter(npc);
            GameUI.dialogManager.DisplayDialog(npc.myDialogID, -1, npc.player.playerData.name, "", "", false, false);
        }

        // The game forgets all of it with every new start, also when somebody joins after it was paid for.
        private static void Follow()
        {
            string scene = ActiveScene.Name;
            RunModifier mods = GameController.runModifier;
            if (_taken == 0 || mods == null || scene == "TitleScreen" || scene == "InitialLoad") return;
            if (RunChoices.Has(_taken, RunChoice.BossRush) && !mods.HasMod(Rush))
            {
                mods.AddMod(new RushRunMod());
                foreach (var npc in UnityEngine.Object.FindObjectsOfType<BossRushNpc>()) OpenRushPortal.Invoke(npc, null);
            }
            if (RunChoices.Has(_taken, RunChoice.HardMode))
            {
                if (!mods.HasMod(Hard)) mods.AddMod(new HardRunMod());
                Harder.SetValue(null, true);
            }
            if (RunChoices.Has(_taken, RunChoice.RandomBuild) && !mods.HasMod(Random))
            {
                bool during = Globals.InGameScene(scene); // joined later: the builds of this run are given out
                mods.AddMod(new RandRunMod { useOnLevelWasLoaded = !during, useOnLoadComplete = !during });
            }
            if (RunChoices.Has(_taken, RunChoice.IceFirst)) EpicBeardWizardNpc.levelLocked = true;
            if (RunChoices.Has(_taken, RunChoice.Gold)) JewelerNpc.goldTraded = true;
        }
    }
}
