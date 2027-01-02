using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Two enemies stand side by side, or one at the edge of the reach, and the screens disagree on whom an arcana met. That the host tells whom it met is not enough: what follows has to be put
    // right too. The lightning of a Current Burst struck another enemy on one guest for half a second, and a Frost Surf that was over on its player's screen rode on for 1.8 s on the host
    // (playthrough-earth 2026-12-30_14-49-56). So each arcana that does something at a touch has a row in coverage/met-other.tsv with both answers.
    // The arcana are those of coverage/touch.tsv before its enemies, which tools/Catalog keeps whole, and all that ArcanaMeets follows.
    internal static class MetOther
    {
        private const string List = "coverage/met-other.tsv", Touches = "coverage/touch.tsv", EnemiesFrom = "# Enemies and bosses", GoesOver = "HeldTarget.GoOver";
        private static readonly string[] Alone = { "back", "waits", "owner", "short", "host" };

        internal sealed class Known
        {
            internal string? Keeps;  // in what the game keeps in mind whom it met; null: it does not
            internal bool Followed;  // ArcanaMeets has it in its table
            internal bool Holds;     // HeldTarget.Holds
            internal bool AsksDead;  // the game asks whether whom it met is dead, and lets go then
            internal bool LetsGo;    // HeldTarget.LetsGoOfTheDead
            internal bool Counts;    // OwnTouchWire.Counts
            internal bool Waits;     // a friend's copy does nothing before the host's word (copiesWait), or nobody's does (waits)
            internal bool Moves;     // it stops its wizard, and a copy that waited would run on too far
        }

        internal static List<string> Faults(Assembly mod, string managed)
        {
            if (!File.Exists(List) || !File.Exists(Touches)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            const BindingFlags any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var arcana = mod.GetType("WolMultiplayer.ArcanaMeets", true);
            var holds = mod.GetType("WolMultiplayer.HeldTarget", true).GetMethod("Holds", any) ?? throw new MissingMethodException("HeldTarget", "Holds");
            var counts = mod.GetType("WolMultiplayer.Network.OwnTouchWire", true).GetMethod("Counts", any) ?? throw new MissingMethodException("OwnTouchWire", "Counts");
            var letsGo = mod.GetType("WolMultiplayer.HeldTarget", true).GetMethod("LetsGoOfTheDead", any) ?? throw new MissingMethodException("HeldTarget", "LetsGoOfTheDead");
            var all = new Dictionary<string, Known>();
            foreach (string method in File.ReadAllLines(Touches).TakeWhile(line => !line.StartsWith(EnemiesFrom, StringComparison.Ordinal)).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')[0]))
                all[method] = new Known();
            foreach (object kind in (IEnumerable)(arcana.GetField("_kinds", any) ?? throw new MissingFieldException("ArcanaMeets", "_kinds")).GetValue(null))
            {
                object Of(string name) => (kind.GetType().GetField(name, any) ?? throw new MissingFieldException("Kind", name)).GetValue(kind);
                var meet = (MethodInfo)Of("Meet");
                var by = new[] { Of("By") };
                all[meet.DeclaringType!.FullName + "::" + meet.Name] = new Known { Followed = true, Holds = (bool)holds.Invoke(null, by)!, Counts = (bool)counts.Invoke(null, by)!, LetsGo = (bool)letsGo.Invoke(null, by)!, Waits = (bool)Of("CopiesWait") || (bool)Of("Waits"), Moves = (bool)Of("Moves") };
            }
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            var faults = new List<string>();
            foreach (var one in all)
            {
                string[] parts = one.Key.Split(new[] { "::" }, StringSplitOptions.None);
                var method = game.GetType(parts[0].Replace('+', '/'))?.Methods.FirstOrDefault(m => m.Name == parts[1]);
                if (method == null) faults.Add($"{Touches}: the game has no {one.Key}");
                else
                {
                    one.Value.Keeps = Keeps(method);
                    one.Value.AsksDead = method.DeclaringType.Methods.Any(m => m.HasBody && m.Body.Instructions.Any(step => step.OpCode == OpCodes.Ldstr && (string)step.Operand == "Dead"));
                }
            }
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            faults.AddRange(Compare(all, rows, name => IsThere(mod, name)));
            Console.WriteLine($"{all.Count} arcana that do something at a touch, {all.Values.Count(one => one.Keeps != null)} of them keep in mind whom they met");
            return faults;
        }

        private static bool IsThere(Assembly mod, string name)
        {
            string[] parts = name.Split('.');
            return parts.Length == 2 && mod.GetType("WolMultiplayer." + parts[0]) is Type type
                && type.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Any(one => one.Name == parts[1]);
        }

        // Whom: somebody, or where or what of them. In a field or a list of the arcana, or in something that it makes there and hands it to.
        private static readonly string[] Whom = { "Entity", "Transform", "Player", "Enemy", "Health", "Collider2D" };

        private static string? Keeps(MethodDefinition method)
        {
            var open = new Queue<MethodDefinition>(new[] { method });
            var seen = new HashSet<MethodDefinition>();
            while (open.Count > 0)
            {
                var one = open.Dequeue();
                if (one == null || !seen.Add(one) || !one.HasBody) continue;
                foreach (var step in one.Body.Instructions)
                {
                    if (step.OpCode == OpCodes.Stfld && step.Operand is FieldReference field && Whom.Contains(field.FieldType.Name)) return field.Name;
                    if (!(step.Operand is MethodReference called)) continue;
                    if (called.Name == "Add" && called.DeclaringType is GenericInstanceType list && list.GenericArguments.Any(arg => Whom.Contains(arg.Name))) return "a list";
                    // Only with somebody given along: what else the arcana does there is not about whom it met.
                    if (called.DeclaringType.FullName == method.DeclaringType.FullName && called.Parameters.Any(p => Whom.Contains(p.ParameterType.Name))) open.Enqueue(called.Resolve());
                }
            }
            return null;
        }

        internal static List<string> Compare(Dictionary<string, Known> all, List<string[]> rows, Func<string, bool> isThere)
        {
            if (all.Count == 0 || !all.Values.Any(one => one.Followed)) return new List<string> { "no arcana does anything at a touch: tools/PatchCheck/MetOther.cs looks for the wrong thing" };
            var faults = all.Keys.Where(one => rows.Count(row => row[0] == one) != 1).OrderBy(one => one, StringComparer.Ordinal)
                .Select(one => $"{List} needs one row for {one}: what becomes of it if the host's met somebody else, and if only this screen's met anybody{(all[one].Keeps == null ? "" : " (it keeps in mind whom: " + all[one].Keeps + ")")}").ToList();
            foreach (var row in rows)
            {
                if (!all.TryGetValue(row[0], out var known)) { faults.Add($"{List}: {row[0]} is no arcana that does something at a touch"); continue; }
                if (row.Length != 4 || row[3].Trim().Length < 10) { faults.Add($"{List}: {row[0]} needs four columns, the last one a reason"); continue; }
                string other = row[1], alone = row[2];
                bool over = other.StartsWith("over:", StringComparison.Ordinal);
                if (!over && other != "nobody" && other != "noted" && other != "open") faults.Add($"{List}: {row[0]} needs over:<Class.Method>, noted, nobody or open");
                if (other == "open" && !System.Text.RegularExpressions.Regex.IsMatch(row[3], @"\bO\d+\b")) faults.Add($"{List}: {row[0]} is a known gap: name its item (O...)");
                if (over && !isThere(other.Substring(5))) faults.Add($"{List}: {row[0]}: the mod has no {other.Substring(5)}");
                if (known.Keeps != null && other == "nobody") faults.Add($"{List}: {row[0]} keeps in mind whom it met ({known.Keeps}): it must go over to whom the host's met (HeldTarget.GoOver), or \"noted\" and why nothing goes by it");
                if (known.Followed && known.Holds != (other == "over:" + GoesOver)) faults.Add(known.Holds ? $"{List}: HeldTarget lets {row[0]} go over, and the row does not say so" : $"{List}: HeldTarget.Holds does not have {row[0]}");
                if (Array.IndexOf(Alone, alone) < 0) faults.Add($"{List}: {row[0]} needs {string.Join(", ", Alone)} in the third column");
                // A body can still be touched. What had let go of one had nothing left with which to go over to the living one that the host's struck (playthrough-earth 2026-12-30_17-08-13, 781.8 s).
                if (known.Holds && known.AsksDead != known.LetsGo) faults.Add(known.AsksDead ? $"{List}: the game's {row[0]} lets go of one that is dead: HeldTarget.GoOver must be able to take another one all the same, then name it in HeldTarget.LetsGoOfTheDead" : $"{List}: HeldTarget.LetsGoOfTheDead has {row[0]}, and the game's asks for no dead one");
                // A friend's Phantom Rogue struck once more behind somebody whom only this screen's had touched, and nothing takes that back (moments-random, 41 times on 29 and 30 December).
                if (known.Followed && alone == "short" && !known.Waits && !known.Moves) faults.Add($"{List}: what {row[0]} does at a touch of this screen only stays: let a friend's copy wait for the word (copiesWait in ArcanaMeets.FillTable)");
                // What stops and bursts at a touch, and then flies on, is seen to burst twice (a friend's Vacuum Flame, clear-view-4p+fps120 2027-01-02_03-07-11, 77.9 s).
                if (known.Followed && alone == "back" && row[3].StartsWith("it stops there", StringComparison.Ordinal) && !known.Waits && !known.Moves) faults.Add($"{List}: {row[0]} stops and bursts at a touch of this screen only, and then flies on and bursts again: let a friend's copy wait for the word (copiesWait in ArcanaMeets.FillTable)");
                if (known.Counts != (alone == "owner")) faults.Add(known.Counts ? $"{List}: the owner's touch counts for {row[0]} (OwnTouchWire.Counts), and the row does not say so" : $"{List}: OwnTouchWire.Counts does not have {row[0]}");
            }
            return faults;
        }

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            Dictionary<string, Known> One(bool keeps, bool holds = false, bool counts = false) => new Dictionary<string, Known> { { "Bolt::OnHit", new Known { Followed = true, Keeps = keeps ? "target" : null, Holds = holds, Counts = counts } } };
            List<string[]> Row(string other, string alone) => new List<string[]> { new[] { "Bolt::OnHit", other, alone, "a reason for the test" } };
            int Found(Dictionary<string, Known> all, List<string[]> rows) => Compare(all, rows, name => name == GoesOver).Count;
            if (Found(One(false), Row("nobody", "back")) != 0) return "that a row is enough";
            if (Found(One(true, true, true), Row("over:" + GoesOver, "owner")) != 0) return "that both answers of the mod are enough";
            if (Found(One(false), new List<string[]>()) != 1) return "an arcana without an answer";
            var dead = One(true, true);
            dead.Values.First().AsksDead = true;
            if (Found(dead, Row("over:" + GoesOver, "back")) != 1) return "one that lets go of the dead and does not go over from there";
            if (Found(One(true), Row("nobody", "back")) != 1) return "one that keeps in mind whom it met and does not go over";
            if (Found(One(true), Row("over:" + GoesOver, "back")) != 1) return "a row that says it goes over, and the mod does not do it";
            if (Found(One(true), Row("open", "back")) != 1) return "a known gap without its item";
            if (Found(One(false), Row("over:Nobody.Knows", "back")) != 1) return "a method that is not there";
            if (Found(One(false), Row("nobody", "owner")) != 1) return "a row that says the owner's touch counts, and it does not";
            if (Found(One(false), Row("nobody", "short")) != 1) return "a touch that nothing takes back, and a friend's copy does not wait";
            var waits = One(false);
            waits.Values.First().Waits = true;
            if (Found(waits, Row("nobody", "short")) != 0) return "that a friend's copy waits";
            var bursts = new List<string[]> { new[] { "Bolt::OnHit", "nobody", "back", "it stops there and opens" } };
            if (Found(One(false), bursts) != 1) return "one that bursts at a touch and flies on, and a friend's copy does not wait";
            if (Found(waits, bursts) != 0) return "that a friend's copy of one that bursts waits";
            return Found(One(false, counts: true), Row("nobody", "back")) == 1 ? null : "a touch of the owner that counts, and the row does not say so";
        }
    }
}
