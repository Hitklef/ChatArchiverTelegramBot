using Microsoft.Extensions.Options;

namespace ChatArchiverBot.Host;

/// <summary>Stops the start with the names of the settings that are missing or wrong, never with their values.</summary>
internal sealed class ArchiverOptionsValidator : IValidateOptions<ArchiverOptions>
{
    private const string Prefix = ArchiverOptions.Section + "__";

    public ValidateOptionsResult Validate(string? name, ArchiverOptions options)
    {
        string[] problems = [.. Problems(options)];
        return problems.Length == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(problems);
    }

    private static IEnumerable<string> Problems(ArchiverOptions options) =>
        Missing(options).Select(setting => $"Setting {Prefix}{setting} is required.").Concat(Wrong(options)).Concat(StorageProblems(options.Storage));

    /// <summary>One target, and for a remote one everything a connection needs: a host that is checked, a way to sign in and a folder.</summary>
    private static IEnumerable<string> StorageProblems(StorageOptions storage)
    {
        const string Storage = Prefix + nameof(ArchiverOptions.Storage) + "__";
        if ((storage.Folder.Length > 0) == (storage.Host.Length > 0))
        {
            return [$"Exactly one of {Storage}{nameof(storage.Folder)} and {Storage}{nameof(storage.Host)} must be set."];
        }

        (string Name, bool IsSet)[] forHost =
        [
            (nameof(storage.User), storage.User.Length > 0),
            (nameof(storage.HostKeyFingerprint), storage.HostKeyFingerprint.Length > 0),
            ($"{nameof(storage.Password)} or {Storage}{nameof(storage.PrivateKeyFile)}", storage.Password.Length + storage.PrivateKeyFile.Length > 0),
            (nameof(storage.Root), storage.Root.Length > 0),
        ];
        return forHost.Where(setting => storage.Host.Length > 0 && !setting.IsSet).Select(setting => $"Setting {Storage}{setting.Name} is required.");
    }

    private static IEnumerable<string> Missing(ArchiverOptions options)
    {
        (string Name, bool IsSet)[] required =
        [
            (nameof(options.BotToken), options.BotToken.Length > 0),
            (nameof(options.Administrators), options.Administrators.Count > 0),
            (nameof(options.StateRoot), options.StateRoot.Length > 0),
            (nameof(options.Database), options.Database.Length > 0),
        ];
        return required.Where(setting => !setting.IsSet).Select(setting => setting.Name);
    }

    private static IEnumerable<string> Wrong(ArchiverOptions options)
    {
        (string Name, bool IsRight)[] checkedSettings =
        [
            (nameof(options.TimeZone), TimeZoneInfo.TryFindSystemTimeZoneById(options.TimeZone, out _)),
            (nameof(options.FolderNameBytes), options.FolderNameBytes >= 16),
            (nameof(options.AlertAfterMinutes), options.AlertAfterMinutes >= 0),
            (nameof(options.LagToleranceSeconds), options.LagToleranceSeconds >= 0),
        ];
        return checkedSettings.Where(setting => !setting.IsRight).Select(setting => $"Setting {Prefix}{setting.Name} has a value that cannot be used.");
    }
}
