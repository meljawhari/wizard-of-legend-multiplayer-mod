#if DEBUG
using System;
using System.Reflection;
using HarmonyLib;

namespace WolMultiplayer.AutoTest
{
    // Names a scenario class, so a new scenario never needs an edit in AutoTestRunner.cs.
    // The class implements IAutoTestScenario and has a constructor (IScenarioHost host) or
    // (IScenarioHost host, int arg). One class may carry several names with different args.
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
    internal sealed class ScenarioAttribute : Attribute
    {
        internal readonly string Name;
        internal readonly int Arg;

        public ScenarioAttribute(string name, int arg = 0)
        {
            Name = name;
            Arg = arg;
        }

        // Null when no class carries this name.
        internal static IAutoTestScenario? Create(string name, IScenarioHost host)
        {
            foreach (Type type in AccessTools.GetTypesFromAssembly(typeof(ScenarioAttribute).Assembly))
            {
                foreach (ScenarioAttribute tag in type.GetCustomAttributes(typeof(ScenarioAttribute), false))
                {
                    if (tag.Name != name) continue;
                    const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                    ConstructorInfo withArg = type.GetConstructor(any, null,
                        new[] { typeof(IScenarioHost), typeof(int) }, null);
                    if (withArg != null)
                        return (IAutoTestScenario)withArg.Invoke(new object[] { host, tag.Arg });
                    ConstructorInfo plain = type.GetConstructor(any, null, new[] { typeof(IScenarioHost) }, null);
                    if (plain != null)
                        return (IAutoTestScenario)plain.Invoke(new object[] { host });
                    throw new InvalidOperationException(type.Name + " has no (IScenarioHost[, int]) constructor");
                }
            }
            return null;
        }
    }
}
#endif
