using System.IO;
using System.Security.Cryptography;
using System.Text;
using AudioRecorderTrayApp.Models;
using AudioRecorderTrayApp.Services;
using Xunit;

[Collection("Private files")]
public sealed class PrivateFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("therapy-notes-").FullName;
    private readonly string _originalRoot = PrivateFile.Root;

    public PrivateFileTests() => PrivateFile.Root = _folder;

    public void Dispose()
    {
        PrivateFile.Root = _originalRoot;
        Directory.Delete(_folder, recursive: true);
    }

    private string OldFile(string folder, string name, string text)
    {
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(_folder, folder)).FullName, name);
        File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return path;
    }

    private void NothingReadableContains(string secret)
    {
        foreach (var path in Directory.GetFiles(_folder, "*", SearchOption.AllDirectories))
            Assert.DoesNotContain(secret, File.ReadAllText(path));
    }

    [Fact]
    public void Saved_session_is_not_readable_on_the_disk()
    {
        DialogueStore.Save("s1", "Лёша дома");
        MappingStore.Save("s1", new() { ["PERSON_1"] = "Лёша" });
        SegmentsStore.Save("s1", [new SpeakerSegment { Text = "Лёша дома" }]);
        AnalysisStore.Save("s1", "{\"summary\":\"Лёша\"}");

        NothingReadableContains("Лёша");
        Assert.Equal("Лёша дома", DialogueStore.Load("s1"));
        Assert.Equal("Лёша", MappingStore.Load("s1")!["PERSON_1"]);
        Assert.Equal("Лёша дома", Assert.Single(SegmentsStore.Load("s1")!).Text);
        Assert.Equal("{\"summary\":\"Лёша\"}", AnalysisStore.Load("s1"));
        Assert.Null(DialogueStore.Load("s2"));
    }

    [Fact]
    public void Unreadable_file_is_not_taken_for_a_missing_one()
    {
        MappingStore.Save("s1", new() { ["PERSON_1"] = "Лёша" });
        File.WriteAllText(PrivateFile.PathOf("mappings", "s1"), "damaged");

        Assert.Throws<CryptographicException>(() => MappingStore.Load("s1"));
    }

    [Fact]
    public void Old_plain_files_are_encrypted_and_removed()
    {
        OldFile("dialogues", "s1.json", "{\"Version\":1,\"Text\":\"1. Лёша дома\"}");
        OldFile("dialogues", "s2.txt", "Лёша ушёл");
        OldFile("mappings", "s1.json", "{\"PERSON_1\":\"Лёша\"}");
        OldFile("analysis", "s1.json", "{\"summary\":\"Лёша\"}");
        OldFile("", "session.json", "{\"access_token\":\"Лёша\"}");

        OldFiles.Encrypt();

        NothingReadableContains("Лёша");
        Assert.Empty(Directory.GetFiles(_folder, "*.json", SearchOption.AllDirectories));
        Assert.Equal("1. Лёша дома", DialogueStore.Load("s1"));
        Assert.Equal("Лёша ушёл", DialogueStore.Load("s2"));
        Assert.Equal("Лёша", MappingStore.Load("s1")!["PERSON_1"]);
        Assert.Equal("{\"summary\":\"Лёша\"}", AnalysisStore.Load("s1"));
        Assert.Equal("{\"access_token\":\"Лёша\"}", PrivateFile.Read(PrivateFile.PathOf("", "session")));
    }

    [Fact]
    public void Damaged_old_file_stays_and_the_others_are_encrypted()
    {
        var damaged = OldFile("dialogues", "bad.json", "{\"Text\":");
        OldFile("dialogues", "good.json", "{\"Text\":\"Лёша\"}");

        OldFiles.Encrypt();

        Assert.True(File.Exists(damaged));
        Assert.Equal("Лёша", DialogueStore.Load("good"));
    }

    [Fact]
    public void Old_copy_does_not_replace_a_newer_encrypted_file()
    {
        var old = OldFile("mappings", "s1.json", "{\"PERSON_1\":\"старое\"}");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-1));
        MappingStore.Save("s1", new() { ["PERSON_1"] = "новое" });

        OldFiles.Encrypt();

        Assert.Equal("новое", MappingStore.Load("s1")!["PERSON_1"]);
        Assert.False(File.Exists(old));
    }

    [Fact]
    public void Nothing_to_encrypt_on_a_new_computer() => OldFiles.Encrypt();
}
