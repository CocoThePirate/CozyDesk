using System.IO;

namespace CozyDesk.Settings;

/// <summary>The packs from the repository's examples folder, written next to the user's own for them to copy.</summary>
static class PackExamples
{
    /// <summary>Creates the folder, with examples whose names start with "_" so they are not loaded. Never overwrites anything.</summary>
    public static void Write(string folder)
    {
        Directory.CreateDirectory(folder);
        var assembly = typeof(PackExamples).Assembly;
        foreach (string name in assembly.GetManifestResourceNames())
        {
            if (!name.StartsWith("examples/", StringComparison.Ordinal)) continue;
            string target = Path.Combine(folder, "_" + name["examples/".Length..].Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(target)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var from = assembly.GetManifestResourceStream(name)!;
            using var to = File.Create(target);
            from.CopyTo(to);
        }
        string help = Path.Combine(folder, "READ ME.txt");
        if (!File.Exists(help)) File.WriteAllText(help, """
            Your own companions, visitors and particles go here, one folder each.

            1. Copy one of the folders that start with "_" and remove the "_" from its name.
            2. Change sheet.png in any drawing program and pack.json in Notepad.
            3. In CozyDesk, press Reload under Extras > Your own art.

            Every setting is explained at
            https://github.com/CocoThePirate/CozyDesk/blob/main/docs/CREATING_COMPANIONS.md

            """.ReplaceLineEndings("\r\n"));
    }
}
