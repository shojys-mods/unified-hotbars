using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using UnifiedHotbars.Core.Model;

namespace UnifiedHotbars.Core.State;

/// <summary>
/// Reads and writes the state file. Each bar is one line of 16 slots: "-" is empty, "*" is left to each
/// character, and anything else is "type:id".
/// </summary>
public static class StateSerializer
{
    public const string Format = "unified-hotbars";
    public const int Version = 1;

    private const byte HighestSlotType = 63;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <param name="includeNames">False leaves out character names, for files that will be given to others.</param>
    public static string Write(SharedState state, bool includeNames = true) => JsonSerializer.Serialize(
        new FileDto
        {
            Format = Format,
            Version = Version,
            Kind = state.Kind,
            ShareFlags = state.ShareFlags,
            Groups = state.Groups
                .OrderBy(g => g.Key.PvP).ThenBy(g => g.Key.JobId)
                .ToDictionary(g => g.Key.ToString(), g => (GroupDto?)new GroupDto
                {
                    UpdatedAt = g.Value.UpdatedAt,
                    UpdatedBy = includeNames ? g.Value.UpdatedBy : null,
                    Bars = g.Value.Bars.ToDictionary(b => b.Key, b => (string?)string.Join(' ', b.Value.Select(FormatSlot))),
                }),
        },
        Options);

    /// <exception cref="FormatException">The text is not a valid state file.</exception>
    public static SharedState Read(string text)
    {
        FileDto? file;
        try
        {
            file = JsonSerializer.Deserialize<FileDto>(text, Options);
        }
        catch (JsonException e)
        {
            throw new FormatException("The file is not valid JSON, or its structure is wrong.", e);
        }

        if (file?.Format != Format) throw new FormatException("This is not a Unified Hotbars file.");
        if (file.Version > Version) throw new FormatException("This file was made by a newer version of Unified Hotbars.");
        if (file.Version < 1) throw new FormatException("The file has no valid version number.");
        if (file.ShareFlags >= 1u << HotbarLayout.Bars) throw new FormatException("The shared-bar settings are out of range.");

        var state = new SharedState { Kind = file.Kind, ShareFlags = file.ShareFlags };
        foreach (var (name, dto) in file.Groups ?? [])
        {
            if (!GroupKey.TryParse(name, out var key) || dto?.Bars is null)
                throw new FormatException($"The hotbar set \"{name}\" is not valid.");
            var group = new GroupState { UpdatedAt = dto.UpdatedAt, UpdatedBy = dto.UpdatedBy ?? "" };
            foreach (var (bar, slots) in dto.Bars)
            {
                if (bar is < 0 or >= HotbarLayout.Bars) throw new FormatException($"\"{name}\" has no bar {bar}.");
                group.Bars[bar] = ParseBar(slots, name, bar);
            }

            state.Groups[key] = group;
        }

        return state;
    }

    private static string FormatSlot(Slot slot) =>
        slot.IsEmpty ? "-" : slot.IsLocal ? "*" : string.Create(CultureInfo.InvariantCulture, $"{slot.Type}:{slot.Id}");

    private static Slot[] ParseBar(string? text, string group, int bar)
    {
        var parts = text?.Split(' ') ?? [];
        if (parts.Length != HotbarLayout.Slots) throw new FormatException($"\"{group}\" bar {bar} does not have 16 slots.");
        return Array.ConvertAll(parts, part => ParseSlot(part)
            ?? throw new FormatException($"\"{group}\" bar {bar} contains an invalid slot: \"{part}\"."));
    }

    private static Slot? ParseSlot(string text)
    {
        if (text == "-") return Slot.Empty;
        if (text == "*") return Slot.Local;
        var split = text.IndexOf(':');
        return split > 0
            && byte.TryParse(text.AsSpan(0, split), NumberStyles.None, CultureInfo.InvariantCulture, out var type)
            && type is > 0 and <= HighestSlotType
            && uint.TryParse(text.AsSpan(split + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                ? new Slot(type, id)
                : null;
    }

    private sealed class FileDto
    {
        public string? Format { get; set; }
        public int Version { get; set; }
        public StateKind Kind { get; set; }
        public uint? ShareFlags { get; set; }
        public Dictionary<string, GroupDto?>? Groups { get; set; }
    }

    private sealed class GroupDto
    {
        public DateTimeOffset UpdatedAt { get; set; }
        public string? UpdatedBy { get; set; }
        public Dictionary<int, string?>? Bars { get; set; }
    }
}
