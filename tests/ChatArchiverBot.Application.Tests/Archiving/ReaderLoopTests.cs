using ChatArchiverBot.Application.Archiving;
using ChatArchiverBot.Application.Events;
using ChatArchiverBot.Application.Tests.Fakes;
using ChatArchiverBot.Domain.Monitoring;
using Microsoft.Extensions.Logging.Abstractions;

namespace ChatArchiverBot.Application.Tests.Archiving;

public sealed class ReaderLoopTests : IDisposable
{
    private readonly ManualClock _clock = new(Bench.Start);
    private readonly ReaderSignal _signal = new("delivery", IncidentKind.ArchiveLagging);
    private readonly FakeReader _reader = new();

    public void Dispose() => _signal.Dispose();

    [Fact]
    public async Task Pass_that_succeeds_takes_the_pending_mark_off()
    {
        _signal.Notify(_clock.Now);

        await Loop().RunOnceAsync(CancellationToken.None);

        Assert.Null(_signal.PendingSince);
    }

    [Fact]
    public async Task Pass_that_fails_leaves_work_pending_even_when_nothing_new_arrived()
    {
        _reader.Fails = true;

        await Loop().RunOnceAsync(CancellationToken.None);
        DateTimeOffset? pendingAfterFailure = _signal.PendingSince;
        _reader.Fails = false;
        await Loop().RunOnceAsync(CancellationToken.None);

        Assert.Equal(_clock.Now, pendingAfterFailure);
        Assert.Null(_signal.PendingSince);
    }

    [Fact]
    public async Task Line_that_arrives_during_a_pass_stays_pending()
    {
        _reader.DuringPass = () => _signal.Notify(_clock.Now);

        await Loop().RunOnceAsync(CancellationToken.None);

        Assert.Equal(_clock.Now, _signal.PendingSince);
    }

    private ReaderLoop Loop() => new(_reader, _signal, TimeSpan.FromMinutes(1), _clock, NullLogger<ReaderLoop>.Instance);

    private sealed class FakeReader : IArchiveReader
    {
        public bool Fails { get; set; }

        public Action DuringPass { get; set; } = () => { };

        public Task RunOnceAsync(CancellationToken cancellationToken)
        {
            DuringPass();
            return Fails ? Task.FromException(new IOException("disk")) : Task.CompletedTask;
        }
    }
}
