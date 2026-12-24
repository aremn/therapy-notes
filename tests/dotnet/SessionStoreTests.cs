using System.IO;
using System.Text.Json;
using AudioRecorderTrayApp;
using AudioRecorderTrayApp.Models;
using AudioRecorderTrayApp.Services;
using Xunit;

[Collection("Private files")]
public sealed class SessionStoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("therapy-notes-").FullName;
    private readonly string _originalRoot = PrivateFile.Root;

    public SessionStoreTests() => PrivateFile.Root = _folder;

    public void Dispose()
    {
        PrivateFile.Root = _originalRoot;
        Directory.Delete(_folder, recursive: true);
    }

    private static SessionStore.SessionMeta Session(string id) => new() { Id = id, CreatedAtUtc = DateTime.UtcNow };

    [Fact]
    public void Unreadable_list_is_not_replaced()
    {
        SessionStore.AddOrUpdate(Session("one"));
        var damaged = File.ReadAllText(SessionStore.FilePath)[..^5];
        File.WriteAllText(SessionStore.FilePath, damaged);

        Assert.Throws<JsonException>(() => SessionStore.AddOrUpdate(Session("two")));

        Assert.Equal(damaged, File.ReadAllText(SessionStore.FilePath));
    }

    [Fact]
    public void Sessions_saved_at_the_same_time_are_all_kept()
    {
        Parallel.For(0, 50, i => SessionStore.AddOrUpdate(Session($"s{i}")));

        Assert.Equal(50, SessionStore.LoadAll().Count);
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(SessionStore.FilePath)!));
    }

    [Fact]
    public void A_client_has_new_sessions_by_id_and_old_ones_by_name()
    {
        SessionStore.AddOrUpdate(new() { Id = "new", ClientId = "id-1" });
        SessionStore.AddOrUpdate(new() { Id = "old", ClientId = "anna" });
        SessionStore.AddOrUpdate(new() { Id = "other", ClientId = "id-2" });

        var anna = SessionStore.LoadFor(new Client { Id = "id-1", Name = "Anna" });

        Assert.Equal(["new", "old"], anna.Select(s => s.Id).Order());
        Assert.Equal(3, SessionStore.LoadFor(null).Count);
    }

    [Fact]
    public void Old_sessions_stay_with_a_client_who_is_renamed()
    {
        SessionStore.AddOrUpdate(new() { Id = "old", ClientId = "anna" });
        SessionStore.AddOrUpdate(new() { Id = "other", ClientId = "Oleg" });

        SessionStore.LinkById(new Client { Id = "id-1", Name = "Anna" });

        Assert.Equal("old", Assert.Single(SessionStore.LoadFor(new Client { Id = "id-1", Name = "Anna K." })).Id);
    }

    [Fact]
    public void A_session_waits_for_upload_until_the_server_accepts_it()
    {
        SessionStore.AddOrUpdate(new() { Id = "one", AwaitsUpload = true });
        SessionStore.AddOrUpdate(new() { Id = "two", AwaitsUpload = true });
        SessionStore.Rename("one", "First");

        SessionStore.MarkUploaded("one");

        Assert.False(SessionStore.AwaitsUpload("one"));
        Assert.True(SessionStore.AwaitsUpload("two"));
    }

    [Fact]
    public void A_session_is_sent_only_from_the_account_that_recorded_it()
    {
        SessionStore.AddOrUpdate(new() { Id = "one", AccountId = "anna" });
        SessionStore.AddOrUpdate(new() { Id = "old" });

        Assert.Equal((true, false), (SessionStore.MayBeSentBy("anna", "one"), SessionStore.MayBeSentBy("oleg", "one")));
        Assert.True(SessionStore.MayBeSentBy("oleg", "old"));
    }

    [Fact]
    public void Renaming_saves_only_a_real_change()
    {
        SessionStore.AddOrUpdate(Session("one"));
        var saves = 0;
        void Count() => saves++;
        SessionStore.SessionsChanged += Count;
        try
        {
            SessionStore.Rename("one", " First ");
            SessionStore.Rename("one", "First");
            SessionStore.Rename("missing", "First");
        }
        finally
        {
            SessionStore.SessionsChanged -= Count;
        }

        Assert.Equal((1, "First"), (saves, SessionStore.LoadAll().Single().Title));
        SessionStore.Rename("one", " ");
        Assert.StartsWith("Сессия ", new SessionViewModel(SessionStore.LoadAll().Single()).Title);
    }

    [Fact]
    public void Selected_days_are_described()
    {
        var day = new DateTime(2026, 3, 1);
        Assert.Equal("Выберите дату", SessionsCalendarView.Describe([]));
        Assert.Equal("Сессии с 01.03.26 по 03.03.26", SessionsCalendarView.Describe([day, day.AddDays(1), day.AddDays(2)]));
        Assert.Equal("Выбрано дней: 2", SessionsCalendarView.Describe([day, day.AddDays(2)]));
    }

    [Fact]
    public void Changing_the_id_keeps_the_session()
    {
        SessionStore.AddOrUpdate(new() { Id = "local", Title = "First", ClientId = "anna" });

        SessionStore.ChangeId("LOCAL", "remote");

        var session = Assert.Single(SessionStore.LoadAll());
        Assert.Equal(("remote", "First", "anna"), (session.Id, session.Title, session.ClientId));
    }
}
