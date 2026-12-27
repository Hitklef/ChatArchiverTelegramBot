using ChatArchiverBot.Host;
using ChatArchiverBot.Infrastructure.Database;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

const string MigrateSwitch = "--migrate";
const string SettingsFileVariable = "ARCHIVER_CONFIG";

HostApplicationBuilder builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder(args);

// Settings live outside the repository: in environment variables or in a file the variable points to.
if (Environment.GetEnvironmentVariable(SettingsFileVariable) is { Length: > 0 } settingsFile)
{
    builder.Configuration.AddJsonFile(settingsFile, optional: false, reloadOnChange: false);
    builder.Configuration.AddEnvironmentVariables();
}

builder.Services.AddChatArchiver(builder.Configuration);
bool migrateOnly = args.Contains(MigrateSwitch);
if (!migrateOnly)
{
    builder.Services.AddArchiverLoops();
}

using IHost host = builder.Build();
if (migrateOnly)
{
    try
    {
        IReadOnlyList<string> applied = await host.Services.GetRequiredService<Migrator>().MigrateAsync(CancellationToken.None);
        Console.WriteLine(applied.Count == 0 ? "The database is up to date." : $"Applied: {string.Join(", ", applied)}");
        return 0;
    }
    catch (SchemaMissingException exception)
    {
        // Something for a person to fix in the database first: the sentence, not a stack trace.
        await Console.Error.WriteLineAsync(exception.Message);
        return 1;
    }
}

await host.RunAsync();
return 0;
