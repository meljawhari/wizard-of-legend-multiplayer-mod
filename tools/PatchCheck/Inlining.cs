using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Mono writes a method of under 20 bytes of code into a caller that it compiles. A patch of the method turns that off for it, but only
    // for what is compiled afterwards: MeteorRain.SetSkillInfo, 15 bytes, was patched after its caller, MeteorRainCloud.CreateMeteorRain, so
    // its patch never ran, and the rain burst on guests' screens after its cast was refused. Nothing says so while the game runs. So every
    // small method that the mod patches, however it patches it, is a fault if a caller of it is compiled already: patched before it, or, for
    // a patch that comes once the game runs, any caller at all. Unless it is here with the reason.
    internal static class Inlining
    {
        private const int Below = 20;

        private const string UiWatch = "observes only (PlayerRoomUIPatch): where it is not heard, a fault is in the game's own log all the same";

        private static readonly Dictionary<string, string> Reviewed = new Dictionary<string, string>
        {
            { "InputController.GetAnyDeviceButtonDown", "written into PlayerCharacterSelectUI.Update, which asks for the join prompt; the answer is only put in at the match's end, where PvpController asks" },
            { "PlayerRoomUI.IsUsingSpellBook", UiWatch },
            { "PlayerRoomUI.IsUsingWardrobe", UiWatch },
            { "PlayerRoomUI.IsUsingRelicChest", UiWatch },
            { "PlayerRoomUI.IsUsingLoadout", UiWatch },
        };

        /// <param name="order">The methods in the order in which they are patched, each as often as it is.</param>
        /// <param name="early">So many of them are patched before the game runs.</param>
        internal static List<string> Faults(List<MethodBase> order, int early, string managed)
        {
            var faults = new List<string>();
            var first = new Dictionary<int, int>(); // method -> where it is patched first, and last
            var last = new Dictionary<int, int>();
            for (int i = 0; i < order.Count; i++)
            {
                if (!order[i].Module.Name.StartsWith("Assembly-CSharp", System.StringComparison.Ordinal)) continue;
                if (!first.ContainsKey(order[i].MetadataToken)) first.Add(order[i].MetadataToken, i);
                last[order[i].MetadataToken] = i;
            }
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll")).Assembly;
            var methods = game.MainModule.GetTypes().SelectMany(t => t.Methods).ToList();
            var small = new Dictionary<int, MethodDefinition>();
            foreach (var method in methods)
                if (first.ContainsKey(method.MetadataToken.ToInt32()) && method.HasBody && method.Body.CodeSize < Below && !method.Body.HasExceptionHandlers
                    && !method.NoInlining && !(method.IsVirtual && !method.IsFinal))
                    small.Add(method.MetadataToken.ToInt32(), method);

            var callers = new Dictionary<int, string>();
            foreach (var method in methods)
            {
                if (!method.HasBody) continue;
                foreach (var line in method.Body.Instructions)
                {
                    if (line.OpCode.Code != Code.Call && line.OpCode.Code != Code.Callvirt && line.OpCode.Code != Code.Newobj) continue;
                    var called = line.Operand as MethodReference;
                    if (called is GenericInstanceMethod generic) called = generic.ElementMethod;
                    if (!(called is MethodDefinition own) || !small.ContainsKey(own.MetadataToken.ToInt32())) continue;
                    int at = first[own.MetadataToken.ToInt32()];
                    bool compiled = last.TryGetValue(method.MetadataToken.ToInt32(), out int its) ? its < at : at >= early;
                    if (compiled) callers[own.MetadataToken.ToInt32()] = $"{method.DeclaringType.Name}.{method.Name}";
                }
            }

            var seen = new HashSet<string>();
            foreach (var one in small.Where(s => callers.ContainsKey(s.Key)))
            {
                string name = $"{one.Value.DeclaringType.Name}.{one.Value.Name}";
                seen.Add(name);
                if (!Reviewed.ContainsKey(name))
                    faults.Add($"{name} has {one.Value.Body.CodeSize} bytes of code and is patched after its caller {callers[one.Key]} may have been compiled: the patch never runs there");
            }
            foreach (string gone in Reviewed.Keys.Where(k => !seen.Contains(k)))
                faults.Add($"{gone} is not a small method that is patched any more: take it off the list in tools/PatchCheck/Inlining.cs");
            return faults;
        }
    }
}
