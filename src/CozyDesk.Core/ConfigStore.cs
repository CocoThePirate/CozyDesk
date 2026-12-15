using System.Text.Json;

namespace CozyDesk.Core;

public sealed class ConfigStore(string directory)
{
    public string Directory { get; } = directory;
    public string FilePath { get; } = Path.Combine(directory, "config.json");

    /// <summary>%APPDATA%\CozyDesk on Windows, ~/Library/Application Support/CozyDesk on a Mac, or COZYDESK_HOME when set (portable installs and testing).</summary>
    public static ConfigStore Default()
    {
        var home = Environment.GetEnvironmentVariable("COZYDESK_HOME");
        if (!string.IsNullOrWhiteSpace(home)) return new(home);
        return new(OperatingSystem.IsMacOS()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "CozyDesk")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CozyDesk"));
    }

    /// <summary>Never throws for bad content: an unreadable file is set aside and defaults are used.</summary>
    public CozyConfig Load()
    {
        string json;
        try { json = File.ReadAllText(FilePath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(); }

        try { return CozyConfig.FromJson(json); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException)
        {
            try { File.Copy(FilePath, Path.Combine(Directory, "config.corrupt.json"), overwrite: true); }
            catch (Exception io) when (io is IOException or UnauthorizedAccessException) { }
            return new();
        }
    }

    /// <summary>Writes to a temporary file then swaps it in, so a crash cannot leave half a config.</summary>
    public bool Save(CozyConfig config)
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, config.ToJson());
            File.Move(tmp, FilePath, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
