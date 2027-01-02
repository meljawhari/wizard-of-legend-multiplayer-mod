// MonoCheck [<WolMultiplayer.dll> ...] (without a name: the builds of this folder): has the game's own Mono (mono.dll, Unity 5.6, .NET 3.5) compile every method of the mod, without the game.
// What the mod reaches directly in the game's private types is allowed or refused by that runtime as it compiles, and by no other: .NET's compiler and runtime say nothing about it.
// No scene, no Unity, no save: only mono.dll is loaded into this program. Exit code 0: every method compiled; 1: some did not, each with the runtime's words.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Mono.Cecil;

internal static unsafe class Program
{
    private static nint _mono;
    private static nint F(string name) => NativeLibrary.GetExport(_mono, name);
    private static nint S(string text) => Marshal.StringToCoTaskMemUTF8(text);

    private static int Main(string[] args)
    {
        bool without = args.Length > 0 && args[0] == "-without"; // the counter-proof: the same DLL without the word that lets Mono allow it
        if (without) args = args[1..];
        if (args.Length == 0) args = new[] { "Debug", "Release" }.Select(c => Path.Combine(Lib, "..", "bin", c, "net35", "WolMultiplayer.dll")).Where(File.Exists).Select(Path.GetFullPath).ToArray();
        if (args.Length == 0) { Console.WriteLine("NOT CHECKED: the mod is not built"); return 2; }
        if (!without && !args.Contains("-one")) return args.Max(file => Math.Max(Apart("-one", file), Apart("-without", file))); // one Mono loads one WolMultiplayer
        args = args.Where(arg => arg != "-one").ToArray();
        string game = Environment.GetEnvironmentVariable("WOL_GAME") ?? typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(d => d.Key == "GameDir").Value ?? "";
        string data = Path.Combine(game, "WizardOfLegend_Data"), managed = Path.Combine(data, "Managed"), dll = Path.Combine(data, "Mono", "mono.dll");
        if (!File.Exists(dll)) { Console.WriteLine("NOT CHECKED: no " + dll); return 2; }
        _mono = NativeLibrary.Load(dll);
        ((delegate* unmanaged[Cdecl]<nint, nint, void>)F("mono_set_dirs"))(S(managed), S(Path.Combine(data, "Mono", "etc")));
        string copies = Directory.CreateTempSubdirectory("MonoCheck").FullName; // game code among them: gone again at the end
        foreach (string file in new[] { "Assembly-CSharp.dll", "Assembly-CSharp-firstpass.dll", "UnityEngine.dll", "UnityEngine.UI.dll", "Rewired_Core.dll" })
            Calm(Path.Combine(managed, file), Path.Combine(copies, file), false, managed);
        ((delegate* unmanaged[Cdecl]<nint, void>)F("mono_set_assemblies_path"))(S(copies + ";" + managed));
        nint domain = ((delegate* unmanaged[Cdecl]<nint, nint, nint>)F("mono_jit_init_version"))(S("MonoCheck"), S("v2.0.50727"));
        string inside = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Inside", "bin", Path.GetFileName(Path.GetDirectoryName(AppContext.BaseDirectory.TrimEnd('\\', '/')))!, "net35", "MonoCheckInside.dll");
        nint assembly = ((delegate* unmanaged[Cdecl]<nint, nint, nint>)F("mono_domain_assembly_open"))(domain, S(Path.GetFullPath(inside)));
        if (assembly == 0) { Console.WriteLine("NOT CHECKED: the game's Mono does not load " + inside); return 2; }
        nint image = ((delegate* unmanaged[Cdecl]<nint, nint>)F("mono_assembly_get_image"))(assembly);
        nint type = ((delegate* unmanaged[Cdecl]<nint, nint, nint, nint>)F("mono_class_from_name"))(image, S("MonoCheck"), S("Inside"));
        nint method = ((delegate* unmanaged[Cdecl]<nint, nint, int, nint>)F("mono_class_get_method_from_name"))(type, S("Look"), 1);
        int worst = 0, number = 0;
        void** parameters = stackalloc void*[1];
        foreach (string file in args)
        {
            string said = Path.GetTempFileName();
            string own = Path.Combine(copies, (++number).ToString());
            Directory.CreateDirectory(own);
            Calm(Path.GetFullPath(file), Path.Combine(own, Path.GetFileName(file)), without, managed, Path.Combine(game, "BepInEx", "core"), copies);
            string order = string.Join("|", Path.Combine(own, Path.GetFileName(file)), Lib, copies, managed, Path.Combine(game, "BepInEx", "core"), said);
            nint text = ((delegate* unmanaged[Cdecl]<nint, nint, nint>)F("mono_string_new"))(domain, S(order));
            nint thrown = 0;
            parameters[0] = (void*)text;
            ((delegate* unmanaged[Cdecl]<nint, nint, void**, nint*, nint>)F("mono_runtime_invoke"))(method, 0, parameters, &thrown);
            string[] lines = File.ReadAllLines(said);
            File.Delete(said);
            if (without)
            {
                int refused = lines.Count(line => line.Contains("AccessException"));
                Console.WriteLine($"  Counter-proof, without SkipVerification (AllowUnsafeBlocks): {refused} methods refused" + (refused == 0 ? ". NOTHING IS PROVEN: this check would notice nothing" : ""));
                if (refused == 0) worst = 1;
                continue;
            }
            Console.WriteLine(file);
            foreach (string line in lines) Console.WriteLine("  " + line);
            if (thrown != 0 || lines.Length == 0 || !lines[^1].StartsWith("ALL ")) worst = 1;
        }
        Console.Out.Flush();
        // Mono holds what it has loaded until the program ends: another one clears away, once this is over.
        foreach (string left in Directory.GetDirectories(Path.GetTempPath(), "MonoCheck*"))
            try { Directory.Delete(left, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Environment.Exit(worst); // Mono stays in the process: nothing of it is taken down
        return worst;
    }

    private static int Apart(string how, string file)
    {
        var start = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { ArgumentList = { typeof(Program).Assembly.Location, how, file } };
        using var one = System.Diagnostics.Process.Start(start)!;
        one.WaitForExit();
        return one.ExitCode;
    }

    private static string Lib => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "WolMultiplayer", "lib"));

    private const string StaticParts = "static_parts";

    // A copy whose static initialisers are plain methods: compiled too, run by nobody. Left as they are, old Mono runs them as it compiles a method that touches such a class, and most of them ask Unity, which is not here.
    private static void Calm(string from, string to, bool without, params string[] folders)
    {
        var resolver = new DefaultAssemblyResolver();
        foreach (string folder in folders.Append(Path.GetDirectoryName(from)!)) resolver.AddSearchDirectory(folder);
        using var module = ModuleDefinition.ReadModule(from, new ReaderParameters { AssemblyResolver = resolver });
        if (without) module.Assembly.SecurityDeclarations.Clear();
        foreach (var type in module.GetTypes())
            foreach (var first in type.Methods.Where(method => method.IsConstructor && method.IsStatic))
            {
                first.IsSpecialName = first.IsRuntimeSpecialName = false;
                first.Name = StaticParts;
            }
        module.Write(to);
    }
}
