using System.IO;
using AudioRecorderTrayApp.Services;
using Xunit;

public class WorkFilesTests
{
    [Fact]
    public void Files_of_a_crashed_run_are_deleted_at_the_next_start()
    {
        var before = WorkFiles.Root;
        WorkFiles.Root = Directory.CreateTempSubdirectory("therapy-notes-").FullName;
        try
        {
            var current = WorkFiles.NewPath(".wav");
            File.WriteAllText(current, "");
            var crashed = Directory.CreateDirectory(Path.Combine(WorkFiles.Root, int.MaxValue.ToString())).FullName;
            File.WriteAllText(Path.Combine(crashed, "session.wav"), "");

            WorkFiles.DeleteLeftovers();

            Assert.False(Directory.Exists(crashed));
            Assert.True(File.Exists(current));
        }
        finally
        {
            Directory.Delete(WorkFiles.Root, recursive: true);
            WorkFiles.Root = before;
        }
    }
}
