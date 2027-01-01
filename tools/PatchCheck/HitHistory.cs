using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // AttackMemory lets go of the hits that an attack looked through as soon as the look is over: through them each wizard held those of all rounds before it. That takes nothing
    // away only as long as the game's Attack.CheckAttackHistory alone reads those two fields, and writes each before it reads it. The same for the wizard that a healing orb names.
    internal static class HitHistory
    {
        // field, the one method that may use it
        private static readonly Dictionary<string, string> Fields = new Dictionary<string, string>
        {
            { "Attack.atkHistQueue", "CheckAttackHistory" },
            { "Attack.atkHistInfo", "CheckAttackHistory" },
            { "HealthPowerup.player", "OnTriggerEnter2D" }, // GoneThings.Healed
            { "Arcana.entityScript", "InitCardSettings" }, // GoneThings.CardIsMade
            // GoneThings.LetGoOfTheLast
            { "PlayerRunData.tempSkillState", "Init" },
            { "FlameBurst.tempBurst", "CreateBurst" },
            { "FireExplosion.currentExplosion", "SpawnExplosion" },
            { "LightningStream.tempStream", "Create" },
            { "ShockWhip.tempShock", "Create" },
            { "PvpController.playerCheck", "OnTriggerStay2D OnTriggerExit2D" } // VersusRound.ForgetGone
        };
        // A list that the mod takes destroyed things out of (GoneThings.ForgetGone), and who may use it: LoadLevel empties it before it fills it, InitEntityLists makes it.
        private const string Loaded = "GameController.previousPlayers", LoadedBy = "LoadLevel InitEntityLists";

        internal static List<string> Faults(string managed)
        {
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll")); return Compare(game.GetTypes().SelectMany(type => type.Methods));
        }

        internal static List<string> Compare(IEnumerable<MethodDefinition> methods)
        {
            var faults = new List<string>();
            var written = new HashSet<string>();
            foreach (var method in methods.Where(one => one.HasBody))
                foreach (var one in method.Body.Instructions)
                {
                    if (!(one.Operand is FieldReference field)) continue;
                    string name = field.DeclaringType.Name + "." + field.Name;
                    if (name == Loaded && !LoadedBy.Split(' ').Contains(method.Name)) faults.Add($"{method.DeclaringType.Name}.{method.Name} uses {name}, out of which the mod takes destroyed wizards");
                    if (!Fields.TryGetValue(name, out string only)) continue;
                    if (!only.Split(' ').Contains(method.Name) || method.DeclaringType.Name != field.DeclaringType.Name) faults.Add($"{method.DeclaringType.Name}.{method.Name} uses {name}, which the mod empties after each {only}");
                    else if (one.OpCode == OpCodes.Stfld || one.OpCode == OpCodes.Stsfld) written.Add(name + method.Name);
                    else if (!written.Contains(name + method.Name)) faults.Add($"{method.Name} reads {name} before it writes it: the mod may not empty it");
                }
            faults.AddRange(Fields.SelectMany(pair => pair.Value.Split(' ').Select(by => pair.Key + by)).Where(one => !written.Contains(one)).Select(one => $"{one} is not written there: tools/PatchCheck/HitHistory.cs looks for the wrong thing"));
            return faults;
        }
    }
}
