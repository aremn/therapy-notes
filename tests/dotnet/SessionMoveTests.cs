using System.IO;
using AudioRecorderTrayApp.Services;
using Xunit;

[Collection("Private files")]
public sealed class SessionMoveTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("therapy-notes-").FullName;
    private readonly string _originalRoot = PrivateFile.Root;

    public SessionMoveTests()
    {
        PrivateFile.Root = _folder;
        SessionStore.AddOrUpdate(new() { Id = "local" });
        MappingStore.Save("local", new() { ["PERSON_1"] = "Лёша" });
        SegmentsStore.Save("local", []);
    }

    public void Dispose()
    {
        PrivateFile.Root = _originalRoot;
        Directory.Delete(_folder, recursive: true);
    }

    private string[] FilesNamed(string id) => Directory.GetFiles(_folder, id + ".*", SearchOption.AllDirectories);

    [Fact]
    public void Nothing_stays_under_the_local_id()
    {
        DialogueStore.Save("local", "text");
        AnalysisStore.Save("local", "{}");

        SessionMove.ToRemoteId("local", "remote");

        Assert.Empty(FilesNamed("local"));
        Assert.Equal(4, FilesNamed("remote").Length);
        Assert.Equal("Лёша", MappingStore.Load("remote")!["PERSON_1"]);
        Assert.Equal("remote", Assert.Single(SessionStore.LoadAll()).Id);
    }

    [Fact]
    public void The_first_session_is_moved_before_any_report_exists()
    {
        DialogueStore.Save("local", "text");

        SessionMove.ToRemoteId("local", "remote");

        Assert.Empty(FilesNamed("local"));
        Assert.Equal("text", DialogueStore.Load("remote"));
    }

    [Fact]
    public void A_session_that_cannot_be_moved_keeps_its_id_and_names()
    {
        Assert.Throws<InvalidOperationException>(() => SessionMove.ToRemoteId("local", "remote"));

        Assert.Equal("local", Assert.Single(SessionStore.LoadAll()).Id);
        Assert.Equal("Лёша", MappingStore.Load("local")!["PERSON_1"]);
    }
}
