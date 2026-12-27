using ChatArchiverBot.Domain.Monitoring;

namespace ChatArchiverBot.Domain.Tests.Monitoring;

public class IncidentBoardTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 14, 7, 0, 0, TimeSpan.Zero);
    private static readonly IncidentKey Database = new(IncidentKind.DatabaseUnavailable);
    private static readonly IncidentKey Disk = new(IncidentKind.DiskWriteFailed);

    private static readonly AlertRules Rules = new(
        new Dictionary<IncidentKind, TimeSpan> { [IncidentKind.DatabaseUnavailable] = TimeSpan.FromMinutes(5) },
        [TimeSpan.FromHours(1), TimeSpan.FromHours(6)]);

    [Fact]
    public void Report_SameKeyManyTimes_IsOneIncidentWithCounter()
    {
        var board = new IncidentBoard(Rules);
        for (int attempt = 0; attempt < 100; attempt++)
        {
            board.Report(Disk, $"attempt {attempt}", Start.AddSeconds(attempt));
        }

        Incident incident = Assert.Single(board.Incidents);
        Assert.Equal(100, incident.Occurrences);
        Assert.Equal("attempt 99", incident.LastReason);
        Assert.Equal(Start, incident.FirstSeenAt);
        Assert.Single(board.CollectDue(Start.AddSeconds(100)));
    }

    [Fact]
    public void CollectDue_KindWithoutThreshold_IsDueAtOnce()
    {
        var board = new IncidentBoard(Rules);
        board.Report(Disk, "disk full", Start);

        DueNotice due = Assert.Single(board.CollectDue(Start));

        Assert.Equal(NoticeKind.Opened, due.Kind);
    }

    [Fact]
    public void CollectDue_BeforeThreshold_IsNotDue()
    {
        var board = new IncidentBoard(Rules);
        board.Report(Database, "refused", Start);

        Assert.Empty(board.CollectDue(Start.AddMinutes(4)));
        Assert.Single(board.CollectDue(Start.AddMinutes(5)));
    }

    [Fact]
    public void Clear_BeforeThreshold_LeavesNoTraceAndNoEvent()
    {
        var board = new IncidentBoard(Rules);
        board.Report(Database, "refused", Start);

        board.Clear(Database, Start.AddMinutes(2));

        Assert.Empty(board.Incidents);
        Assert.Empty(board.CollectDue(Start.AddHours(1)));
        Assert.Empty(board.DequeueEvents());
    }

    [Fact]
    public void MarkAnnounced_Opened_RaisesEventAndStopsBeingDue()
    {
        var board = new IncidentBoard(Rules);
        board.Report(Disk, "disk full", Start);

        board.MarkAnnounced(board.CollectDue(Start)[0], Start);

        Assert.IsType<IncidentOpened>(Assert.Single(board.DequeueEvents()));
        Assert.Empty(board.CollectDue(Start.AddMinutes(59)));
    }

    [Fact]
    public void CollectDue_NotMarked_StaysDue()
    {
        var board = new IncidentBoard(Rules);
        board.Report(Disk, "disk full", Start);

        board.CollectDue(Start);

        Assert.Single(board.CollectDue(Start.AddMinutes(1)));
        Assert.Empty(board.DequeueEvents());
    }

    [Fact]
    public void Reminders_FollowScheduleThenRepeatDaily()
    {
        var board = new IncidentBoard(Rules);
        board.Report(Disk, "disk full", Start);
        board.MarkAnnounced(board.CollectDue(Start)[0], Start);

        Assert.Equal(NoticeKind.Reminder, AnnounceSingle(board, Start.AddHours(1)));
        Assert.Empty(board.CollectDue(Start.AddHours(5)));
        Assert.Equal(NoticeKind.Reminder, AnnounceSingle(board, Start.AddHours(6)));
        Assert.Empty(board.CollectDue(Start.AddHours(29)));
        Assert.Equal(NoticeKind.Reminder, AnnounceSingle(board, Start.AddHours(30)));
        Assert.Empty(board.CollectDue(Start.AddHours(53)));
        Assert.Equal(NoticeKind.Reminder, AnnounceSingle(board, Start.AddHours(54)));
    }

    [Fact]
    public void Clear_AnnouncedIncident_IsDueAsResolvedThenLeavesTheBoard()
    {
        var board = new IncidentBoard(Rules);
        board.Report(Disk, "disk full", Start);
        board.MarkAnnounced(board.CollectDue(Start)[0], Start);
        board.DequeueEvents();

        board.Clear(Disk, Start.AddMinutes(30));
        DueNotice due = Assert.Single(board.CollectDue(Start.AddMinutes(30)));
        board.MarkAnnounced(due, Start.AddMinutes(30));

        Assert.Equal(NoticeKind.Resolved, due.Kind);
        Assert.Equal(Start.AddMinutes(30), due.Incident.ResolvedAt);
        Assert.IsType<IncidentResolved>(Assert.Single(board.DequeueEvents()));
        Assert.Empty(board.Incidents);
    }

    [Fact]
    public void Report_AfterResolution_OpensNewIncident()
    {
        var board = new IncidentBoard(Rules);
        board.Report(Disk, "disk full", Start);
        board.MarkAnnounced(board.CollectDue(Start)[0], Start);
        board.Clear(Disk, Start.AddMinutes(30));

        board.Report(Disk, "disk full again", Start.AddMinutes(31));

        Assert.Equal(2, board.Incidents.Count);
        Assert.Equal([NoticeKind.Resolved, NoticeKind.Opened], board.CollectDue(Start.AddMinutes(31)).Select(due => due.Kind));
    }

    [Fact]
    public void Report_DifferentSubjects_AreDifferentIncidents()
    {
        var board = new IncidentBoard(Rules);
        board.Report(new IncidentKey(IncidentKind.UnregisteredChat, "-10"), "a", Start);
        board.Report(new IncidentKey(IncidentKind.UnregisteredChat, "-11"), "b", Start);

        Assert.Equal(2, board.Incidents.Count);
    }

    [Fact]
    public void Restore_KeepsWhatWasAlreadyAnnounced()
    {
        var board = new IncidentBoard(Rules);
        board.Report(Disk, "disk full", Start);
        board.MarkAnnounced(board.CollectDue(Start)[0], Start);

        IncidentBoard restored = IncidentBoard.Restore(Rules, board.Incidents.Select(incident => incident.ToState()));

        Assert.Empty(restored.CollectDue(Start.AddMinutes(30)));
        Assert.Single(restored.CollectDue(Start.AddHours(1)));
    }

    private static NoticeKind AnnounceSingle(IncidentBoard board, DateTimeOffset now)
    {
        DueNotice due = Assert.Single(board.CollectDue(now));
        board.MarkAnnounced(due, now);
        return due.Kind;
    }
}
