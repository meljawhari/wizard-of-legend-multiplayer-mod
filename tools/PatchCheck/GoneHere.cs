using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // The host's words name enemies by number, and the news of a death goes out at once: a touch that kills is told right after it, and on a guest nobody living has that number
    // any more. The word was then dropped, though most of what it says still holds. The pillars of a Void Shift struck five times instead of ten (O177), and no test was red for
    // it. So every method that looks an enemy up by its number has a line in coverage/gone.tsv: what it does when nobody is found, and what a player sees of that.
    // A method that only hands on whom it found has no line, those that call it do. "body": it also finds one that has just died and still lies there; "living": it does not.
    // Not found: EnemyStateSync itself (the stream of states, which is about the living), and a number that is held against EnemyNetId.Id in a list of the feature's own.
    internal static class GoneHere
    {
        private const string List = "coverage/gone.tsv"; // Class.method, living or body, kind, why
        private const string Home = "EnemyStateSync";
        private static readonly string[] Kinds = { "goes on", "nothing left", "never", "own", "later" };
        private static readonly string[] Living = { "EntityOf", "NetIdOf", "TryGetEnemy" }, Bodies = { "EntityOrFallen", "FellJustNow", "Fell" };
        private static readonly string[] Handed = { "Entity", "Enemy", "EnemyNetId", "GameObject", "TargetInfo", "IState", "Object" };

        internal static List<string> Faults(string dll)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            var mod = Opened.Of(dll); return Compare(Found(mod, Home), rows, Builds.IsForTests(mod));
        }

        internal static List<string> Compare(ICollection<string> found, List<string[]> rows, bool tests)
        {
            var faults = found.Where(one => rows.All(row => row.Length < 2 || row[0] + " " + row[1] != one))
                .Select(one => $"{one}: looks an enemy up by its number. What if it has died here? {List} does not say").ToList();
            foreach (var row in rows)
            {
                if (row.Length != 4 || !Kinds.Contains(row[2]) || row[3].Trim().Length < 20)
                {
                    faults.Add($"{List}: {row[0]} needs living or body, one of {string.Join(", ", Kinds)}, and why");
                    continue;
                }
                string one = row[0] + " " + row[1];
                if (Builds.OfPlayers(row[3], tests, found.Contains(one)) is string fault)
                {
                    if (fault != "") faults.Add($"{List}: {one} {fault}");
                }
                else if (!found.Contains(one)) faults.Add($"{List}: {one} is there no more");
            }
            return faults;
        }

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var own = Opened.Of(typeof(GoneHere).Assembly.Location);
            {
                string found = string.Join(", ", Found(own, "GoneHereSample").Where(one => one.StartsWith("GoneHereUser.", StringComparison.Ordinal)).ToArray());
                const string wanted = "GoneHereUser.Asks living, GoneHereUser.Both body, GoneHereUser.Later living, GoneHereUser.Through living, GoneHereUser.ThroughBody body";
                if (found != wanted) return $"every way to look an enemy up: found {found} instead of {wanted}";
            }
            var row = new[] { "A.B", "living", "never", "one that does this is not dead" };
            if (Compare(new[] { "A.B living" }, new List<string[]> { row }, true).Count != 0) return "that a handler with its row is right";
            if (Compare(new[] { "A.B living", "A.C living" }, new List<string[]> { row }, true).Count != 1) return "a handler without a row";
            return Compare(new[] { "A.B body" }, new List<string[]> { row }, true).Count == 2 ? null : "a handler that finds the body now";
        }

        internal static List<string> Found(ModuleDefinition mod, string home)
        {
            var calls = new Dictionary<string, HashSet<string>>(); // by the method that holds the call
            var hands = new HashSet<string>(); // hand on whom they found
            foreach (var type in mod.GetTypes().Where(type => !Growing.ForTests(type) && type.Name != home && Outermost(type) != home))
                foreach (var method in type.Methods.Where(method => method.HasBody))
                {
                    string name = NameOf(method, out bool isInside);
                    if (!calls.TryGetValue(name, out var its)) calls[name] = its = new HashSet<string>();
                    foreach (var step in method.Body.Instructions)
                        if (step.Operand is MethodReference called) its.Add(called.DeclaringType.Name + "." + called.Name + "/" + Taken(called));
                    if (!isInside && Handed.Contains(method.ReturnType.Name)) hands.Add(name);
                }
            var finds = new Dictionary<string, bool>(); // true: the body too
            foreach (string one in Living) finds[home + "." + one] = false;
            foreach (string one in Bodies) finds[home + "." + one] = true;
            string Bare(string call) => call.Substring(0, call.LastIndexOf('/'));
            bool? Asks(string name)
            {
                var its = calls[name].Select(call => finds.ContainsKey(call) ? call : Bare(call)).Where(finds.ContainsKey).ToList();
                return its.Count == 0 ? (bool?)null : its.Any(call => finds[call]);
            }
            for (bool isNew = true; isNew;)
            {
                isNew = false;
                foreach (string name in hands)
                    if (Asks(name) is bool body && (!finds.TryGetValue(name, out bool was) || body && !was))
                    {
                        finds[name] = body;
                        isNew = true;
                    }
            }
            return calls.Keys.Where(name => !finds.ContainsKey(name)).Select(name => new KeyValuePair<string, bool?>(Bare(name), Asks(name))).Where(one => one.Value != null)
                .Select(one => one.Key + (one.Value == true ? " body" : " living")).Distinct().OrderBy(one => one, StringComparer.Ordinal).ToList();
        }

        private static string Outermost(TypeDefinition type)
        {
            while (type.DeclaringType != null) type = type.DeclaringType;
            return type.Name;
        }

        // What a lambda or an iterator does counts for the method that holds it. With the types of its parameters: there are several of one name.
        private static string NameOf(MethodDefinition method, out bool isInside)
        {
            var type = method.DeclaringType;
            string name = method.Name;
            isInside = false;
            if (name.StartsWith("<", StringComparison.Ordinal) && name.IndexOf('>') > 1)
            {
                name = name.Substring(1, name.IndexOf('>') - 1);
                isInside = true;
            }
            while (type.Name.StartsWith("<", StringComparison.Ordinal) && type.DeclaringType != null)
            {
                if (type.Name.IndexOf('>') > 1) name = type.Name.Substring(1, type.Name.IndexOf('>') - 1);
                type = type.DeclaringType;
                isInside = true;
            }
            return type.Name + "." + name + "/" + (isInside ? "" : Taken(method));
        }

        private static string Taken(MethodReference method) => string.Join(",", method.Parameters.Select(one => one.ParameterType.Name).ToArray());

        private static class GoneHereSample // never runs
        {
            internal static Entity? EntityOf(int id) => id > 0 ? new Entity() : null;
            internal static Entity? EntityOrFallen(int id) => EntityOf(id);
        }

        private sealed class Entity { }

        private static class GoneHereUser // never runs
        {
            internal static bool Asks(int id) => GoneHereSample.EntityOf(id) != null;
            internal static Func<bool> Later(int id) => () => GoneHereSample.EntityOf(id) != null;
            private static Entity? One(int id) => GoneHereSample.EntityOf(id);
            private static Entity? One(int id, bool dead) => dead ? GoneHereSample.EntityOrFallen(id) : null;
            internal static bool Through(int id) => One(id) != null;
            internal static bool ThroughBody(int id) => One(id, true) != null;
            internal static bool Both(int id) => One(id) != null || GoneHereSample.EntityOrFallen(id) != null;
        }
    }
}
