using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // Behind the own pause menu the world goes on online, and the buttons are the menu's: the own wizard feels none, and the other screens are sent none
    // (InputInjector.cs). That held for the wizard's own updates only. Its ghost, and what waits for a second press, ask by themselves, and did something on this screen
    // alone. So whoever asks a device for buttons or the stick outside those updates has to be behind the menu too.
    internal static class Pressing
    {
        // The menu takes these from everybody (InputCapture.PauseMenuTakes), or they open and close menus.
        private static readonly HashSet<string> OfMenus = new HashSet<string> { "Interact", "Confirm", "Cancel", "Menu", "EquipMenu" };
        private static readonly string[] Menus = { "UI", "Menu", "Window", "DialogManager" };
        // Asked through somebody else's method, or no press. By the method that asks.
        private static readonly Dictionary<string, string> Known = new Dictionary<string, string>
        {
            { "ChaosInputDevice", "the device itself" },
            { "Movement", "moves whoever calls it: a wizard or a ghost, in its own update" },
        };

        internal static List<string> Faults(string managed)
        {
            var patched = new HashSet<string>(Harmony.GetAllPatchedMethods().Where(m => Harmony.GetPatchInfo(m).Finalizers.Any(p => p.PatchMethod.Name == "MenuAsBefore"))
                .Select(m => m.DeclaringType!.FullName!.Replace('+', '/')));
            var asks = new HashSet<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (var type in game.GetTypes())
                foreach (var method in type.Methods)
                {
                    if (!method.HasBody || !method.Body.Instructions.Any(step => step.Operand is MethodReference called && called.DeclaringType.Name == "ChaosInputDevice"
                            && (called.Name.StartsWith("GetButton", StringComparison.Ordinal) || called.Name == "GetMoveVector"))) continue;
                    bool waits = type.Name.StartsWith("<", StringComparison.Ordinal);
                    var outer = type;
                    while (outer.DeclaringType != null) outer = outer.DeclaringType;
                    if (outer.Name == "Player" && !waits || Known.ContainsKey(outer.Name) || Menus.Any(end => outer.Name.EndsWith(end, StringComparison.Ordinal))) continue;
                    var said = method.Body.Instructions.Where(step => step.Operand is string).Select(step => (string)step.Operand).ToList();
                    bool stick = method.Body.Instructions.Any(step => step.Operand is MethodReference called && called.Name == "GetMoveVector");
                    bool fromAField = !said.Any(OfMenus.Contains);
                    if (!stick && !fromAField && !said.Any(one => one.StartsWith("Skill", StringComparison.Ordinal))) continue;
                    asks.Add(waits ? type.FullName : outer.FullName);
                }
            var faults = asks.Where(one => !patched.Contains(one)).OrderBy(one => one)
                .Select(one => $"{one} asks for buttons outside its wizard's update, so it feels those of the own pause menu: InputInjector.PatchOthersThatAsk").ToList();
            faults.AddRange(patched.Where(one => !asks.Contains(one)).Select(one => $"{one} asks for no button: take it out of InputInjector.PatchOthersThatAsk"));
            Console.WriteLine($"{asks.Count} types ask for buttons outside a wizard's update, all behind the own pause menu");
            return faults;
        }
    }
}
