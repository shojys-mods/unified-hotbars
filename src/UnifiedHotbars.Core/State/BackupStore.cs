using System.Globalization;

namespace UnifiedHotbars.Core.State;

/// <param name="ContentId">The character, or null for a backup of the shared state.</param>
public sealed record Backup(string Path, DateTimeOffset TakenAt, ulong? ContentId);

/// <summary>Keeps recent copies of anything the plugin is about to overwrite.</summary>
public sealed class BackupStore(string directory, TimeProvider clock)
{
    /// <summary>How many to keep for the shared state, and for each character.</summary>
    public const int Kept = 15;

    private const string TimeFormat = "yyyyMMdd-HHmmss-fff";
    private const string SharedPrefix = "shared";

    private List<Backup>? cached;

    public IReadOnlyList<Backup> All => cached ??= Scan();

    public void SaveCharacter(ulong contentId, SharedState state) =>
        Add(contentId.ToString(CultureInfo.InvariantCulture), path => AtomicFile.Write(path, StateSerializer.Write(state)));

    /// <summary>Copies the shared file as it is, even when it cannot be read as a state.</summary>
    public void SaveShared(string sourcePath)
    {
        if (File.Exists(sourcePath)) Add(SharedPrefix, path => File.Copy(sourcePath, path, true));
    }

    private void Add(string owner, Action<string> write)
    {
        Directory.CreateDirectory(directory);
        var stamp = clock.GetUtcNow().ToString(TimeFormat, CultureInfo.InvariantCulture);
        write(Path.Combine(directory, $"{owner}_{stamp}.json"));
        cached = Scan();
        foreach (var old in cached.Where(b => Owner(b) == owner).Skip(Kept).ToList())
        {
            File.Delete(old.Path);
            cached.Remove(old);
        }
    }

    private static string Owner(Backup backup) => backup.ContentId?.ToString(CultureInfo.InvariantCulture) ?? SharedPrefix;

    private List<Backup> Scan()
    {
        if (!Directory.Exists(directory)) return [];
        var found = new List<Backup>();
        foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
        {
            var parts = Path.GetFileNameWithoutExtension(path).Split('_');
            if (parts.Length != 2) continue;
            if (!DateTimeOffset.TryParseExact(parts[1], TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var taken)) continue;
            if (parts[0] == SharedPrefix) found.Add(new Backup(path, taken, null));
            else if (ulong.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id)) found.Add(new Backup(path, taken, id));
        }

        return [.. found.OrderByDescending(b => b.TakenAt)];
    }
}
