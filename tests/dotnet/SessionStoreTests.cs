using System.IO;
using System.Text.Json;
using AudioRecorderTrayApp.Services;
using Xunit;

public sealed class SessionStoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("therapy-notes-").FullName;
    private readonly string _originalPath = SessionStore.FilePath;

    public SessionStoreTests() => SessionStore.FilePath = Path.Combine(_folder, "sessions", "sessions.json");

    public void Dispose()
    {
        SessionStore.FilePath = _originalPath;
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
    public void Changing_the_id_keeps_the_session()
    {
        SessionStore.AddOrUpdate(new() { Id = "local", Title = "First", ClientId = "anna" });

        SessionStore.ChangeId("LOCAL", "remote");

        var session = Assert.Single(SessionStore.LoadAll());
        Assert.Equal(("remote", "First", "anna"), (session.Id, session.Title, session.ClientId));
    }
}
