using ChatArchiverBot.Domain.Chats;

namespace ChatArchiverBot.Domain.Tests.Chats;

public class ChatRegistryTests
{
    private const int Limit = 140;
    private static readonly UserId Admin = new(1);
    private static readonly UserId Stranger = new(99);
    private static readonly Administrators Admins = new([Admin]);
    private static readonly DateTimeOffset At = new(2026, 12, 14, 7, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Removal = At.AddHours(2);
    private static readonly ArchivingStop ByAdmin = ArchivingStop.RemovedBy(Admin, "Адмін", Removal);

    [Fact]
    public void Register_AddedByAdministrator_RegistersWithFolderFromTitle()
    {
        var registry = new ChatRegistry();

        Registration result = Add(registry, -10, "ЖК Соняшник", Admin);

        Assert.Equal(RegistrationOutcome.Registered, result.Outcome);
        Assert.Equal("ЖК Соняшник", result.Chat!.Folder.Value);
        Assert.True(result.Chat.IsActive);
        ChatRegistered raised = Assert.IsType<ChatRegistered>(Assert.Single(registry.DequeueEvents()));
        Assert.False(raised.IsReactivation);
    }

    [Fact]
    public void Register_AddedByStranger_IsRefused()
    {
        var registry = new ChatRegistry();

        Registration result = Add(registry, -10, "Чужий чат", Stranger);

        Assert.Equal(RegistrationOutcome.Refused, result.Outcome);
        Assert.Empty(registry.Chats);
        Assert.IsType<UnauthorizedAddAttempted>(Assert.Single(registry.DequeueEvents()));
    }

    [Fact]
    public void Register_AddedAnonymously_IsRefused()
    {
        var registry = new ChatRegistry();

        Registration result = Add(registry, -10, "Анонімно", null);

        Assert.Equal(RegistrationOutcome.Refused, result.Outcome);
        UnauthorizedAddAttempted raised = Assert.IsType<UnauthorizedAddAttempted>(Assert.Single(registry.DequeueEvents()));
        Assert.Null(raised.AttemptedBy);
    }

    [Fact]
    public void Register_TitleAlreadyTaken_GetsNumber()
    {
        var registry = new ChatRegistry();
        Add(registry, -10, "Склад", Admin);
        Add(registry, -11, "СКЛАД", Admin);

        Registration third = Add(registry, -12, "склад", Admin);

        Assert.Equal(["Склад", "СКЛАД (2)", "склад (3)"], registry.Chats.Select(chat => chat.Folder.Value));
        Assert.Equal(RegistrationOutcome.Registered, third.Outcome);
    }

    [Fact]
    public void Register_SameChatAgain_ChangesNothing()
    {
        var registry = new ChatRegistry();
        Add(registry, -10, "Склад", Admin);
        registry.DequeueEvents();

        Registration again = Add(registry, -10, "Склад", Admin);

        Assert.Equal(RegistrationOutcome.AlreadyActive, again.Outcome);
        Assert.Single(registry.Chats);
        Assert.Empty(registry.DequeueEvents());
    }

    [Fact]
    public void Register_AfterRemoval_ReactivatesTheSameFolder()
    {
        var registry = new ChatRegistry();
        Add(registry, -10, "Склад", Admin);
        registry.MarkRemoved(new ChatId(-10), ByAdmin);
        registry.DequeueEvents();

        Registration again = Add(registry, -10, "Склад, нова назва", Admin);

        Assert.Equal(RegistrationOutcome.Reactivated, again.Outcome);
        Assert.Equal("Склад", Assert.Single(registry.Chats).Folder.Value);
        Assert.True(registry.Chats[0].IsActive);
        Assert.True(Assert.IsType<ChatRegistered>(Assert.Single(registry.DequeueEvents())).IsReactivation);
    }

    [Fact]
    public void Rename_ActiveChat_KeepsFolder()
    {
        var registry = new ChatRegistry();
        Add(registry, -10, "Склад", Admin);
        registry.DequeueEvents();

        bool renamed = registry.Rename(new ChatId(-10), "Склад 2");

        Assert.True(renamed);
        Assert.Equal("Склад", registry.Chats[0].Folder.Value);
        Assert.Equal("Склад 2", registry.Chats[0].Title);
        Assert.IsType<ChatRenamed>(Assert.Single(registry.DequeueEvents()));
        Assert.False(registry.Rename(new ChatId(-10), "Склад 2"));
    }

    [Fact]
    public void Migrate_GroupBecomesSupergroup_KeepsFolderAndRemembersOldNumber()
    {
        var registry = new ChatRegistry();
        Add(registry, -10, "Склад", Admin);
        registry.DequeueEvents();

        bool migrated = registry.Migrate(new ChatId(-10), new ChatId(-1001));

        Assert.True(migrated);
        Assert.Null(registry.FindActive(new ChatId(-10)));
        Assert.Equal("Склад", registry.FindActive(new ChatId(-1001))!.Folder.Value);
        Assert.Same(registry.Find(new ChatId(-10)), registry.Find(new ChatId(-1001)));
        Assert.IsType<ChatMigrated>(Assert.Single(registry.DequeueEvents()));
    }

    [Fact]
    public void Migrate_Repeated_ChangesNothing()
    {
        var registry = new ChatRegistry();
        Add(registry, -10, "Склад", Admin);
        registry.Migrate(new ChatId(-10), new ChatId(-1001));
        registry.DequeueEvents();

        Assert.False(registry.Migrate(new ChatId(-10), new ChatId(-1001)));
        Assert.Empty(registry.DequeueEvents());
    }

    [Fact]
    public void Migrate_NumberBelongsToAnotherChat_IsRefused()
    {
        var registry = new ChatRegistry();
        Add(registry, -10, "Склад", Admin);
        Add(registry, -1001, "Офіс", Admin);

        Assert.False(registry.Migrate(new ChatId(-10), new ChatId(-1001)));
    }

    [Fact]
    public void MarkRemoved_ActiveChat_BecomesInactiveButStaysKnown()
    {
        var registry = new ChatRegistry();
        Add(registry, -10, "Склад", Admin);
        registry.DequeueEvents();

        Assert.True(registry.MarkRemoved(new ChatId(-10), ByAdmin));

        Assert.Null(registry.FindActive(new ChatId(-10)));
        Assert.NotNull(registry.Find(new ChatId(-10)));
        Assert.IsType<BotRemovedFromChat>(Assert.Single(registry.DequeueEvents()));
        Assert.False(registry.MarkRemoved(new ChatId(-10), ByAdmin));
    }

    [Theory]
    [InlineData(1L, StopReason.RemovedByAdder)]
    [InlineData(99L, StopReason.RemovedByUser)]
    [InlineData(null, StopReason.RemovedByUnknown)]
    public void MarkRemoved_SaysWhetherTheOneWhoAddedTheBotRemovedIt(long? by, StopReason expected)
    {
        var registry = new ChatRegistry();
        Add(registry, -10, "Склад", Admin);
        registry.DequeueEvents();
        UserId? remover = by is { } id ? new UserId(id) : null;

        registry.MarkRemoved(new ChatId(-10), ArchivingStop.RemovedBy(remover, "Хтось", Removal));

        var stopped = Assert.IsType<BotRemovedFromChat>(Assert.Single(registry.DequeueEvents()));
        Assert.Equal((expected, remover, "Склад", Removal), (stopped.Stop.Reason, stopped.Stop.By, stopped.Title, stopped.Stop.At));
        Assert.Equal(by is null ? null : "Хтось", stopped.Stop.ByName);
    }

    [Theory]
    [InlineData(StopReason.ChatDeleted)]
    [InlineData(StopReason.MembershipLost)]
    public void MarkRemoved_ChatFoundGone_KeepsTheReasonAndNamesNobody(StopReason reason)
    {
        var registry = new ChatRegistry();
        Add(registry, -10, "Склад", Admin);
        registry.DequeueEvents();

        registry.MarkRemoved(new ChatId(-10), ArchivingStop.Found(reason, Removal));

        var stopped = Assert.IsType<BotRemovedFromChat>(Assert.Single(registry.DequeueEvents()));
        Assert.Equal((reason, null), (stopped.Stop.Reason, stopped.Stop.By));
    }

    [Fact]
    public void Restore_StateRepeatsFolder_Throws()
    {
        ArchivedChatState first = State("Склад", -10);
        ArchivedChatState second = State("СКЛАД", -11);

        Assert.Throws<ArgumentException>(() => ChatRegistry.Restore([first, second]));
    }

    [Fact]
    public void Restore_StateRepeatsChatNumber_Throws()
    {
        Assert.Throws<ArgumentException>(() => ChatRegistry.Restore([State("Склад", -10), State("Офіс", -10)]));
    }

    [Fact]
    public void Restore_ValidState_RoundTrips()
    {
        var registry = new ChatRegistry();
        Add(registry, -10, "Склад", Admin);
        registry.Migrate(new ChatId(-10), new ChatId(-1001));

        ChatRegistry restored = ChatRegistry.Restore(registry.Chats.Select(chat => chat.ToState()));

        Assert.Equal(new ChatId(-1001), restored.Chats[0].ChatId);
        Assert.Equal([new ChatId(-10)], restored.Chats[0].PreviousChatIds);
    }

    private static Registration Add(ChatRegistry registry, long chatId, string title, UserId? by) =>
        registry.Register(new BotAddition(new ChatId(chatId), title, by, At), Admins, Limit);

    private static ArchivedChatState State(string folder, long chatId) =>
        new(FolderName.From(folder, Limit), new ChatId(chatId), [], folder, Admin, At, IsActive: true);
}
