using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace MonoCheck
{
    // Runs inside the game's own Mono (Program.cs puts it there).
    public static class Inside
    {
        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        public static void Look(string order)
        {
            string[] words = order.Split('|');
            using (var say = new StreamWriter(words[words.Length - 1]) { AutoFlush = true })
                try { Look(words[0], words.Skip(1).Take(words.Length - 2).ToArray(), say); }
                catch (Exception e) { say.WriteLine("NOT CHECKED: " + e); }
        }

        private static void Look(string file, string[] folders, TextWriter say)
        {
            AppDomain.CurrentDomain.AssemblyResolve += (_, asked) =>
            {
                string name = new AssemblyName(asked.Name).Name + ".dll";
                string? found = folders.Select(folder => Path.Combine(folder, name)).FirstOrDefault(File.Exists);
                return found == null ? null : Assembly.LoadFrom(found);
            };
            var mod = Assembly.LoadFrom(file);
            int compiled = 0, open = 0;
            var bad = new List<KeyValuePair<string, string>>();
            foreach (Type type in mod.GetTypes())
                foreach (MethodBase method in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All).Cast<MethodBase>()))
                {
                    if (method.IsAbstract || (method.GetMethodImplementationFlags() & MethodImplAttributes.CodeTypeMask) != MethodImplAttributes.IL) continue;
                    if (method.ContainsGenericParameters || type.ContainsGenericParameters) { open++; continue; }
                    try { method.MethodHandle.GetFunctionPointer(); compiled++; }
                    catch (Exception e)
                    {
                        while (e.InnerException != null) e = e.InnerException;
                        bad.Add(new KeyValuePair<string, string>(e.GetType().Name + ": " + e.Message.Split('\n')[0], type.FullName + "::" + method.Name));
                    }
                }
            foreach (var kind in bad.GroupBy(pair => pair.Key).OrderByDescending(group => group.Count()))
                say.WriteLine(kind.Count() + "  " + kind.Key + "  e.g. " + string.Join(", ", kind.Take(8).Select(pair => pair.Value).ToArray()));
            say.WriteLine((bad.Count == 0 ? "ALL " : "NOT ALL: ") + compiled + " methods compiled by " + Environment.Version + ", " + bad.Count + " refused, " + open + " generic ones not asked");
        }
    }
}
