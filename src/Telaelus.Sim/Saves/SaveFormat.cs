using System;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Sessions;

namespace Telaelus.Sim.Saves;

/// <summary>A save's header: what the load list shows without loading the game.</summary>
public sealed class SaveHeader
{
    /// <summary>The save's version; 0 when the file has none (every save from before versions). Writers set <see cref="SaveFormat.Version"/>.</summary>
    public int SaveVersion { get; set; }
    public string GameVersion { get; set; } = "";
    /// <summary>When it was saved, as an ISO 8601 local time.</summary>
    public string SavedAt { get; set; } = "";
    public double PlayTimeSeconds { get; set; }

    /// <summary>The server seed.</summary>
    public int Seed { get; set; }

    public int ShipsLaunched { get; set; }
    public int Buildings { get; set; }
}

/// <summary>
/// A whole save file: its header, the start planet's state, the session's (where the player is and
/// the system; absent in one made from a planet sim alone), and the presentation's own part (pins, zoom).
/// </summary>
public sealed class SaveFile
{
    public SaveHeader Header { get; set; } = new();
    public SaveData Sim { get; set; } = new();
    public SessionSaveData? Session { get; set; }
    public JsonObject? Presentation { get; set; }
}

/// <summary>Why a save cannot be read.</summary>
public enum SaveProblem
{
    /// <summary>The file does not read as a save.</summary>
    Damaged,

    /// <summary>Its version is above this build's.</summary>
    Newer,

    /// <summary>Its version is below this build's: an unsupported old save.</summary>
    Older
}

/// <summary>Why a save cannot be read, as a <see cref="SaveProblem"/> and a message for the player.</summary>
public sealed class SaveFormatException : Exception
{
    public SaveFormatException(SaveProblem kind, string message, Exception? inner = null) : base(message, inner)
    {
        Kind = kind;
    }

    public SaveProblem Kind { get; }
}

/// <summary>
/// The save file: gzip-compressed JSON of a <see cref="SaveFile"/>, enums by name. <see cref="Version"/>
/// is the save version this build writes and reads; a newer one is refused ("Saved by a newer
/// version"), and so is an older one ("Saved by an older version"): old saves are not migrated.
/// </summary>
public static class SaveFormat
{
    public const int Version = 6;

    private static readonly JsonSerializerOptions Options = new()
    {
        Converters =
        {
            new JsonStringEnumConverter()
        }
    };

    public static byte[] Write(SaveFile file)
    {
        using var memory = new MemoryStream();
        using (var zip = new GZipStream(memory, CompressionLevel.Optimal, leaveOpen: true))
        {
            JsonSerializer.Serialize(zip, file, Options);
        }
        return memory.ToArray();
    }

    /// <summary>Reads a save; throws <see cref="SaveFormatException"/> for a damaged file or another version.</summary>
    public static SaveFile Read(byte[] bytes)
    {
        SaveFile? file;
        try
        {
            using var memory = new MemoryStream(bytes);
            using var zip = new GZipStream(memory, CompressionMode.Decompress);
            using var json = new MemoryStream();
            zip.CopyTo(json);
            // The version is checked before the rest is read: another version's save may hold names
            // (a removed research project) that this build cannot read.
            CheckVersion(JsonSerializer.Deserialize<HeaderOnly>(json.ToArray(), Options)?.Header);
            file = JsonSerializer.Deserialize<SaveFile>(json.ToArray(), Options);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or NotSupportedException)
        {
            throw new SaveFormatException(SaveProblem.Damaged, "The save is damaged", ex);
        }
        if (file is null || file.Sim is null || file.Header is null)
        {
            throw new SaveFormatException(SaveProblem.Damaged, "The save is damaged");
        }
        return file;
    }

    private static void CheckVersion(SaveHeader? header)
    {
        if (header is null)
        {
            throw new SaveFormatException(SaveProblem.Damaged, "The save is damaged");
        }
        if (header.SaveVersion > Version)
        {
            throw new SaveFormatException(SaveProblem.Newer, "Saved by a newer version");
        }
        if (header.SaveVersion < Version)
        {
            throw new SaveFormatException(SaveProblem.Older, "Saved by an older version");
        }
    }

    // A save file read for its header alone; the rest is skipped.
    private sealed class HeaderOnly
    {
        public SaveHeader? Header { get; set; }
    }

    /// <summary>The JSON of a sim's state, uncompressed (tests compare these).</summary>
    public static string Json(SaveData data)
    {
        return JsonSerializer.Serialize(data, Options);
    }
}
