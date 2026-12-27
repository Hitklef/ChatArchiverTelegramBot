using ChatArchiverBot.Infrastructure.Database;
using ChatArchiverBot.Infrastructure.Tests.Support;
using Microsoft.Extensions.Logging;

namespace ChatArchiverBot.Infrastructure.Tests.Database;

public sealed partial class OpsLogTests
{
    private readonly FixedClock _clock = new(Sample.At(14, 12, 0));
    private readonly FakeStore _store = new();

    [Fact]
    public async Task Named_event_reaches_the_store_with_its_fields()
    {
        var backlog = new LogBacklog(100);
        using var provider = new DatabaseLoggerProvider(backlog, _clock);
        ILogger logger = provider.CreateLogger("Tests");

        LogChatRegistered(logger, "ЖК Соняшник", -1001234);
        LogNoise(logger, "деталі");
        await Pump(backlog).PumpOnceAsync(CancellationToken.None);

        LogRecord record = Assert.Single(_store.Written);
        Assert.Equal((4001, "ChatRegistered", LogLevel.Information, "Tests"), (record.EventId, record.EventName, record.Level, record.Category));
        Assert.Equal("Chat ЖК Соняшник registered as -1001234", record.Message);
        Assert.Equal("{\"Folder\":\"ЖК Соняшник\",\"ChatId\":\"-1001234\"}", record.Fields);
        Assert.Equal(_clock.Now, record.LoggedAt);
    }

    [Fact]
    public async Task Full_backlog_drops_lines_without_blocking_and_the_gap_is_marked()
    {
        var backlog = new LogBacklog(2);
        for (int number = 0; number < 5; number++)
        {
            backlog.Add(Record($"line {number}"));
        }

        await Pump(backlog).PumpOnceAsync(CancellationToken.None);

        Assert.Equal(3, _store.Written.Count);
        Assert.Equal(OpsLogPump.GapEventId, _store.Written[0].EventId);
        Assert.StartsWith("3 log records", _store.Written[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Database_that_is_down_loses_lines_and_the_marker_counts_them()
    {
        var backlog = new LogBacklog(100);
        OpsLogPump pump = Pump(backlog);
        _store.IsDown = true;
        backlog.Add(Record("lost one"));
        backlog.Add(Record("lost two"));
        await pump.PumpOnceAsync(CancellationToken.None);
        _store.IsDown = false;
        backlog.Add(Record("kept"));

        await pump.PumpOnceAsync(CancellationToken.None);
        backlog.Add(Record("later"));
        await pump.PumpOnceAsync(CancellationToken.None);

        Assert.Equal(["2 log records were not written to the database", "kept", "later"], _store.Written.Select(record => record.Message));
    }

    private static LogRecord Record(string message) =>
        new(DateTimeOffset.UnixEpoch, LogLevel.Information, "Tests", 1, "Test", message, null, null);

    [LoggerMessage(EventId = 4001, EventName = "ChatRegistered", Level = LogLevel.Information, Message = "Chat {Folder} registered as {ChatId}")]
    private static partial void LogChatRegistered(ILogger logger, string folder, long chatId);

    [LoggerMessage(EventId = 4002, EventName = "Noise", Level = LogLevel.Debug, Message = "Noise {Details}")]
    private static partial void LogNoise(ILogger logger, string details);

    private OpsLogPump Pump(LogBacklog backlog) => new(backlog, _store, _clock, TimeSpan.Zero);

    private sealed class FakeStore : IOpsLogStore
    {
        public List<LogRecord> Written { get; } = [];

        public bool IsDown { get; set; }

        public Task WriteAsync(IReadOnlyList<LogRecord> records, CancellationToken cancellationToken)
        {
            if (IsDown)
            {
                throw new TimeoutException("The database does not answer.");
            }

            Written.AddRange(records);
            return Task.CompletedTask;
        }
    }
}
