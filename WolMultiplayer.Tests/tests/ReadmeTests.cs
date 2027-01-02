// What players read before they have the mod: the names and links in it have to be right, and nobody who knows better looks at them every day.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    internal static class ReadmeTests
    {
        private const string Guide = "docs/INSTALL.md", Changes = "docs/CHANGES-SINCE-1.1.0.md", Package = "for-Thunderstore-only.zip", Loader = "https://github.com/BepInEx/BepInEx/releases/";

        private static string Read(string root, string file) => File.ReadAllText(Path.Combine(root, file)).Replace("\r", "");

        /// <summary>What is wrong with the links to the loader, "" if nothing is.</summary>
        private static string LoaderFault(string guide)
        {
            var file = Regex.Match(guide, @"\[BepInEx_win_x64_(5\.4\.[\d.]*\d)\.zip\]\(" + Regex.Escape(Loader) + @"download/v([\d.]+)/BepInEx_win_x64_([\d.]+)\.zip\)");
            if (!file.Success) return "no link to the loader's file itself";
            string version = file.Groups[1].Value;
            if (file.Groups[2].Value != version || file.Groups[3].Value != version) return "the link leads to another version than it says";
            if (!guide.Contains("](" + Loader + "tag/v" + version + ")")) return "no link to the page of this version";
            var others = Regex.Matches(guide, @"(?:BepInEx_\w+?_|releases/(?:tag|download)/v)(\d+(?:\.\d+)+)").Select(m => m.Groups[1].Value).Where(v => v != version).Distinct();
            return others.Any() ? "other versions beside " + version + ": " + string.Join(", ", others) : "";
        }

        /// <summary>The names that scripts/make-release.ps1 puts into the zip, without the pictures.</summary>
        private static IEnumerable<string> InZip(string script)
        {
            string contents = Regex.Match(script, @"function Get-Contents\(.*?\n}", RegexOptions.Singleline).Value;
            return Regex.Matches(contents, "\"([\\w.-]+\\.(?:dll|txt|md))\"").Select(m => m.Groups[1].Value).Concat(contents.Contains("WolHud/") ? new[] { "WolHud" } : new string[0]);
        }

        /// <summary>The names below "plugins" in the picture of the folders.</summary>
        private static IEnumerable<string> InPicture(string guide) =>
            Regex.Match(guide, @"\n {4}plugins\n((?: {6}\S.*\n)+)").Groups[1].Value.Split('\n').Where(l => l != "").Select(l => l.Trim().Split(' ')[0]);

        private static string Sorted(IEnumerable<string> names) => string.Join(", ", names.Distinct().OrderBy(n => n, StringComparer.Ordinal));

        private static string WithoutCode(string text) => Regex.Replace(text, @"```.*?```", "", RegexOptions.Singleline);

        /// <summary>A text as it is shown (shop false: what waits for Thunderstore is a comment), or as it will be once the package is there.</summary>
        private static string Shown(string text, bool shop)
        {
            text = shop ? Regex.Replace(text, @"^(?:<!-- THUNDERSTORE|THUNDERSTORE -->)\n", "", RegexOptions.Multiline) : text;
            return Regex.Replace(text, @"<!--.*?-->\n?", "", RegexOptions.Singleline);
        }

        /// <summary>What is wrong with the page in the shop, where nobody is in the repository. A link into the repository has to lead to a file of it. read: as for Dead.</summary>
        private static IEnumerable<string> ShopFaults(string page, Func<string, string?> read)
        {
            foreach (string link in Regex.Matches(page, @"\]\(([^)\s]+)\)").Select(m => m.Groups[1].Value))
            {
                if (!link.StartsWith("https://") && !link.StartsWith("<REPOSITORY>")) yield return "no whole address: " + link;
                var file = Regex.Match(link, @"^<REPOSITORY>/blob/v<VERSION>/([^#]+)(?:#(.+))?$");
                if (!file.Success || file.Groups[1].Value == Changes) continue; // make-release.ps1 takes CHANGELOG.md if that page is not there
                string? text = read(file.Groups[1].Value);
                if (text == null || file.Groups[2].Success && !Anchors(Shown(text, false)).Contains(file.Groups[2].Value)) yield return "leads nowhere: " + link;
            }
            foreach (string place in Regex.Matches(page, "<[A-Z]+>").Select(m => m.Value).Distinct()) if (place != "<VERSION>" && place != "<REPOSITORY>") yield return "nobody fills in " + place;
            if (page.Length > 90000) yield return "too long for the site";
        }

        /// <summary>The names that GitHub gives the headings of a page.</summary>
        private static HashSet<string> Anchors(string text) => Regex.Matches(WithoutCode(text), @"^#+ (.+)$", RegexOptions.Multiline)
            .Select(m => Regex.Replace(m.Groups[1].Value.Trim().ToLowerInvariant(), @"[^\w\- ]", "").Replace(' ', '-')).ToHashSet();

        /// <summary>Links within the repository that lead nowhere. read: the text of a file, null if it is not there.</summary>
        private static IEnumerable<string> Dead(string file, Func<string, string?> read)
        {
            string up = string.Concat(Enumerable.Repeat("../", file.Count(c => c == '/') + 2)); // from .../blob/<version>/ to the pages of GitHub
            foreach (string link in Regex.Matches(WithoutCode(read(file)!), @"\]\(([^)\s]+)\)").Select(m => m.Groups[1].Value))
            {
                if (link.StartsWith("https://") || link == up + "releases" || link == up + "issues") continue;
                string[] parts = link.Split('#');
                string target = parts[0] == "" ? file : Path.GetRelativePath(".", Path.Combine(Path.GetDirectoryName(file)!, parts[0])).Replace('\\', '/');
                string? text = read(target);
                if (text == null || parts.Length > 1 && !Anchors(text).Contains(parts[1])) yield return file + ": " + link;
            }
        }

        [Test]
        private static void TheGuideLinksTheLoaderItself()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            T.Equal("", LoaderFault(Read(root, Guide)), "the loader in " + Guide);
        }

        [Test]
        private static void TheGuideNamesWhatIsInTheZip()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string guide = Read(root, Guide), names = Sorted(InZip(Read(root, "scripts/make-release.ps1")));
            T.Check(names.Contains("WolMultiplayer.dll") && names.Contains("LiteNetLib.dll") && names.Contains("WolHud"), "the names of the zip are found: " + names);
            T.Equal(names, Sorted(InPicture(guide)), "the zip, and the picture of the folders");
            string remove = Regex.Match(guide, @"## Removing the mod\n(.*?)\n## ", RegexOptions.Singleline).Value;
            T.Equal("", Sorted(names.Split(new[] { ", " }, StringSplitOptions.None).Where(n => !n.StartsWith("WolMultiplayer-") && !remove.Contains("`" + n + "`"))), "not named under Removing the mod");
            T.Check(guide.Contains("`WolMultiplayer-vX.Y.Z.zip` from the [Releases page]"), "the name of the zip and where it is");
        }

        [Test]
        private static void ReadmeLeadsToTheGuideAndHasNoStepsOfItsOwn()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string readme = Read(root, "README.md");
            int link = readme.IndexOf("](" + Guide + ")", StringComparison.Ordinal);
            T.Check(link > 0 && link < readme.IndexOf("## What it does", StringComparison.Ordinal), "the guide is linked at the top");
            T.Check(!readme.Contains("BepInEx_") && !readme.Contains("WolMultiplayer-v"), "files to download are named in the guide only");
        }

        [Test]
        private static void NoLinkIsDead()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            foreach (bool shop in new[] { false, true })
            {
                string? read(string file) => File.Exists(Path.Combine(root, file)) ? Shown(Read(root, file), shop) : null;
                T.Equal("", string.Join("; ", new[] { "README.md", "CHANGELOG.md", "docs/TESTING.md", Guide }.SelectMany(f => Dead(f, read))), "links that lead nowhere" + (shop ? ", once the package is there" : ""));
            }
        }

        [Test]
        private static void ThePageInTheShopStandsByItself()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string page = Read(root, "thunderstore/README.md");
            T.Equal("", string.Join("; ", ShopFaults(page, file => File.Exists(Path.Combine(root, file)) ? Read(root, file) : null)), "the page in the shop");
            T.Equal(1, Regex.Matches(page, "Originally based on a mod by ").Count, "whose mod it was is said once");
            string manifest = Read(root, "thunderstore/manifest.json");
            T.Check(manifest.Contains("\"version_number\": \"<VERSION>\"") && manifest.Contains("\"website_url\": \"<REPOSITORY>\""), "version and page are filled in, not typed");
            byte[] icon = File.ReadAllBytes(Path.Combine(root, "thunderstore/icon.png"));
            T.Equal("0,0,1,0,0,0,1,0", string.Join(",", icon.Skip(16).Take(8)), "the icon has 256x256");
        }

        // Thunderstore takes down a mod made with AI that does not say so. What the built DLL says: tools/PatchCheck/Disclosed.cs.
        private const string MadeWithAi = "Most of this mod's code, tests and texts were written with Claude Code, directed by meljawhari.";

        /// <summary>What is missing of what the package's page and the project say about AI.</summary>
        private static IEnumerable<string> NotSaid(string page, string project)
        {
            if (!page.Contains("\n## Made with AI\n\n" + MadeWithAi + "\n")) yield return "the page in the shop";
            project = Regex.Replace(project, "<!--.*?-->", "", RegexOptions.Singleline);
            foreach (string line in new[] { "\"AI_Assisted_Creation\" Value=\"[^\"]*generative AI", "\"AI_Model_Vendor\" Value=\"[^\"]*Claude Code" })
                if (!Regex.IsMatch(project, "<AssemblyMetadata Include=" + line)) yield return line.Split('"')[1];
        }

        [Test]
        private static void ThatItWasMadeWithAiIsSaid()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string page = Read(root, "thunderstore/README.md"), project = Read(root, "WolMultiplayer/WolMultiplayer.csproj");
            T.Equal("", string.Join("; ", NotSaid(page, project)), "what Thunderstore asks for");
            T.Equal("the page in the shop; AI_Assisted_Creation; AI_Model_Vendor", string.Join("; ", NotSaid(page.Replace("Claude Code", "care"), project.Replace("<AssemblyMetadata", "<!-- <AssemblyMetadata").Replace("/>", "/> -->"))), "and it is noticed");
            T.Check(page.Contains("\nOriginally based on a mod by [SlightlyEpic]("), "whose mod it was still stands there");
            foreach (string file in new[] { "scripts/make-release.ps1", ".github/scripts/thunderstore.py" })
            {
                string words = Regex.Match(Read(root, file), "(?:MadeWithAi|MADE_WITH_AI) = [\"']([^\"']+)[\"']").Groups[1].Value;
                T.Check(words.Length > 20 && page.Contains(words), "the words that " + file + " looks for: " + words);
            }
        }

        [Test]
        private static void TheUploadTakesTheFileThatTheScriptMakes()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            foreach (string file in new[] { "scripts/make-release.ps1", "scripts/measure-baseline.ps1", ".github/scripts/thunderstore.py", ".github/workflows/thunderstore.yml", "docs/BUILDING.md", "AGENTS.md" })
                T.Equal(Package, Sorted(Regex.Matches(Read(root, file), @"[\w-]*[Tt]hunderstore[\w-]*\.zip").Select(m => m.Value)), "the name of the package in " + file);
            string names = Sorted(InZip(Read(root, "scripts/make-release.ps1")).Where(n => n != "WolHud")), script = Read(root, ".github/scripts/thunderstore.py");
            T.Equal(names, Sorted(Regex.Matches(Regex.Match(script, @"^MOD = .*$", RegexOptions.Multiline).Value, @"'([\w.-]+\.(?:dll|txt|md))'").Select(m => m.Groups[1].Value)), "the files of the mod that the upload expects");
            string flow = Read(root, ".github/workflows/thunderstore.yml");
            T.Check(!Regex.IsMatch(flow, @"^\s*-?\s*uses:", RegexOptions.Multiline), "nobody else's action has the key");
            T.Check(Regex.IsMatch(flow, @"^permissions:\n  contents: read\n\n", RegexOptions.Multiline), "it may only read");
            T.Equal(1, Regex.Matches(flow, @"secrets\.THUNDERSTORE_TOKEN").Count, "the key is given to one step");
            T.Equal("THUNDERSTORE_TEAM, THUNDERSTORE_TOKEN", Sorted(Regex.Matches(flow, @"secrets\.(\w+)").Select(m => m.Groups[1].Value)), "and no other secret is asked for");
            T.Check(flow.Contains("${{ vars.THUNDERSTORE_TEAM || secrets.THUNDERSTORE_TEAM }}"), "the team may be a variable or a secret");
            T.Check(!flow.Contains("pull_request"), "no strange code runs with it");
        }

        [Test]
        private static void WhatIsWrongIsFound()
        {
            string link(string said, string tag, string file) => $"[BepInEx_win_x64_{said}.zip]({Loader}download/v{tag}/BepInEx_win_x64_{file}.zip) [page]({Loader}tag/v{said})";
            T.Equal("", LoaderFault(link("5.4.23.6", "5.4.23.6", "5.4.23.6")), "right");
            T.Equal("no link to the loader's file itself", LoaderFault("Download BepInEx 5.4 from its releases page."), "only named");
            T.Equal("no link to the loader's file itself", LoaderFault(link("6.0.0", "6.0.0", "6.0.0")), "version 6");
            T.Equal("the link leads to another version than it says", LoaderFault(link("5.4.23.6", "5.4.23.6", "5.4.23.5")), "another file");
            T.Equal("no link to the page of this version", LoaderFault(link("5.4.23.6", "5.4.23.6", "5.4.23.6").Replace("tag/v5.4.23.6", "tag/v5.4.23.5")), "another page");
            T.Equal("other versions beside 5.4.23.6: 5.4.22", LoaderFault(link("5.4.23.6", "5.4.23.6", "5.4.23.6") + " BepInEx_macos_universal_5.4.22.zip"), "one was forgotten");
            T.Equal("A.dll, B.txt, WolHud", Sorted(InZip("function Get-Contents([string]$dll) {\n \"A.dll\" = $dll\n $list[\"WolHud/$($p.Name)\"] = 1\n $list[\"B.txt\"] = \"$RepoRoot\\LICENSE\"\n}\n\"C.dll\"")), "names of the zip");
            T.Equal("A.dll, WolHud", Sorted(InPicture("x\n    plugins\n      A.dll\n      WolHud    pictures\n```\n")), "names of the picture");
            const string waits = "a\n<!-- THUNDERSTORE\nb\nTHUNDERSTORE -->\nc <!-- d -->e\n";
            T.Equal("a\nc e\n", Shown(waits, false), "what waits is not shown"); T.Equal("a\nb\nc e\n", Shown(waits, true), "and shown later");
            T.Equal("no whole address: docs/I.md; leads nowhere: <REPOSITORY>/blob/v<VERSION>/gone.md; leads nowhere: <REPOSITORY>/blob/v<VERSION>/README.md#b; nobody fills in <TEAM>", string.Join("; ", ShopFaults(
                "[a](docs/I.md) [b](<REPOSITORY>/blob/v<VERSION>/gone.md) [c](<REPOSITORY>/blob/v<VERSION>/README.md#b) [d](<REPOSITORY>/blob/v<VERSION>/README.md#a) [e](https://x.y) <TEAM>", f => f == "README.md" ? "# A\n" : null)), "faults of the page in the shop");
            var pages = new Dictionary<string, string>
            {
                ["README.md"] = "# A b!\n[x](#a-b) [y](gone/b.md) [z](#c) [w](https://x.y) [v](docs/I.md#d--e-f) [u](docs/I.md#g) [t](../../releases)",
                ["docs/I.md"] = "## D / E (f)\n[x](../README.md#a-b) [y](../../releases) [z](../../../releases) [w](README.md)",
            };
            string? read(string file) => pages.TryGetValue(file, out string? text) ? text : null;
            T.Equal("README.md: gone/b.md; README.md: #c; README.md: docs/I.md#g", string.Join("; ", Dead("README.md", read)), "dead links of the first page");
            T.Equal("docs/I.md: ../../releases; docs/I.md: README.md", string.Join("; ", Dead("docs/I.md", read)), "and of one in a folder");
        }
    }
}
