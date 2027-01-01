using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;

namespace WolMultiplayer.PatchCheck
{
    // A wizard is made in one frame and gets its arcana, its state machine and its things in Player.Start in the next. News of the host can come in between: it had stood still as
    // the guests' wizards were made, and both guests' handler of ArcanaRest threw, so that the word was lost (ping-emote-3p 2026-12-29_16-16-09). These are asked for any wizard
    // that is there, whatever comes when. Each is called here with one whose Start has not run.
    internal static class Unready
    {
        private static readonly string[] AskedAnyTime =
        {
            "LostTimeSync.SetOn", "LostTimeSync.Of", "LostTimeSync.MoveStatuses", "ArcanaRest.Of", "RefusedCasts.EndFlight",
            "ArcanaMemory.CutThere",
        };

        internal static List<string> Faults(Assembly mod)
        {
            const BindingFlags All = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            var faults = new List<string>();
            var player = mod.GetType("WolMultiplayer.CutBefore", true)!.GetMethod("TakeBack", All)!.GetParameters()[0].ParameterType;
            foreach (string name in AskedAnyTime)
            {
                string[] words = name.Split('.');
                bool found = false;
                foreach (var method in mod.GetType("WolMultiplayer." + words[0], true)!.GetMethods(All))
                {
                    var takes = method.GetParameters();
                    if (method.Name != words[1] || takes.Length == 0 || !takes[0].ParameterType.IsAssignableFrom(player) || takes[0].ParameterType == typeof(object)) continue;
                    found = true;
                    var given = new object?[takes.Length];
                    for (int i = 0; i < takes.Length; i++) given[i] = takes[i].ParameterType.IsValueType ? Activator.CreateInstance(takes[i].ParameterType) : null;
                    object wizard = FormatterServices.GetUninitializedObject(player);
                    player.GetField("playerID")!.SetValue(wizard, 1);
                    given[0] = wizard;

                    try
                    {
                        if (method.Invoke(null, given) is IEnumerable all)
                            foreach (object? _ in all) { }
                    }
                    catch (Exception e)
                    {
                        var cause = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
                        faults.Add($"{name} throws for a wizard whose Start has not run (PlayerStateSync.ArcanaOf): {cause.GetType().Name} {cause.Message} {(cause.StackTrace ?? "").Trim().Split('\n')[0].Trim()}");
                    }
                }
                if (!found) faults.Add($"{name} is gone: tools/PatchCheck/Unready.cs");
            }
            return faults;
        }
    }
}
