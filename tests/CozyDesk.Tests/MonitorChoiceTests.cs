using CozyDesk.Core;

namespace CozyDesk.Tests;

public sealed class MonitorChoiceTests
{
    static readonly (string, bool)[] Two = [("left", false), ("laptop", true)];

    [Theory]
    [InlineData("", 1)]          // no choice: the Windows main display
    [InlineData("left", 0)]
    [InlineData("LEFT", 0)]
    [InlineData("laptop", 1)]
    [InlineData("unplugged", 1)] // falls back until it returns
    public void Picks_the_saved_monitor_or_the_main_one(string saved, int expected) =>
        Assert.Equal(expected, MonitorChoice.Pick(Two, saved));

    [Fact]
    public void Copes_with_unknown_ids_and_no_monitors()
    {
        Assert.Equal(1, MonitorChoice.Pick([("", false), ("", true)], ""));
        Assert.Equal(-1, MonitorChoice.Pick([], "left"));
    }

    [Fact]
    public void Choice_is_saved_and_older_configs_follow_the_main_display()
    {
        Assert.Equal("left", CozyConfig.FromJson(new CozyConfig { Monitor = "left" }.ToJson()).Monitor);
        Assert.Equal("", CozyConfig.FromJson("""{"version":2}""").Monitor);
        Assert.Equal("", CozyConfig.FromJson("""{"version":2,"monitor":null}""").Monitor);
    }
}
