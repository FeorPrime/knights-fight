using System.Text.Json;
using System.Text.Json.Serialization;

namespace KnightFight.Bot;

internal sealed class BotConfigFile
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter<Strategy>(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public async Task<BotConfig> LoadAsync(string path, CancellationToken ct) =>
        JsonSerializer.Deserialize<BotConfig>(await File.ReadAllTextAsync(path, ct), JsonOptions)
        ?? throw new InvalidDataException("Invalid bot config.");

    public async Task SaveNewAsync(string path, BotConfig config, CancellationToken ct)
    {
        // Reserve the file before registering so an existing config cannot be overwritten.
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
            Options = FileOptions.Asynchronous
        };
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

        await using var file = new FileStream(path, options);
        await JsonSerializer.SerializeAsync(file, config, JsonOptions, ct);
    }
}
