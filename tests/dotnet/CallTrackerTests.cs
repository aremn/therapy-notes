using AudioRecorderTrayApp;
using Xunit;

public class CallTrackerTests
{
    private static readonly HashSet<string> Nobody = [];
    private static readonly HashSet<string> Chrome = ["chrome"];
    private readonly CallTracker _calls = new();

    [Fact]
    public void A_call_is_announced_once_through_silence_and_other_tabs()
    {
        Assert.True(_calls.Update("chrome", Chrome));
        Assert.False(_calls.Update("chrome", Chrome));
        for (var i = 0; i < 10; i++)
            Assert.False(_calls.Update(null, Chrome));
        Assert.False(_calls.Update("chrome", Chrome));
    }

    [Fact]
    public void Changing_the_microphone_is_not_a_new_call()
    {
        _calls.Update("chrome", Chrome);
        _calls.Update(null, Nobody);
        _calls.Update(null, Nobody);
        Assert.False(_calls.Update("chrome", Chrome));
    }

    [Fact]
    public void The_next_call_is_announced()
    {
        _calls.Update("chrome", Chrome);
        for (var i = 0; i < 3; i++)
            _calls.Update(null, Nobody);
        Assert.True(_calls.Update("chrome", Chrome));
    }

    [Fact]
    public void A_microphone_without_a_call_is_not_announced() => Assert.False(_calls.Update(null, Chrome));
}
