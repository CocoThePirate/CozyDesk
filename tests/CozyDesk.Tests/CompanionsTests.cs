using CozyDesk.Core;

namespace CozyDesk.Tests;

public class CompanionsTests
{
    /// <summary>Stands in for a window: remembers where it was last asked to show its picture.</summary>
    sealed class FakeView : IPetView
    {
        public Action? Clicked { get; set; }
        public Action? Grabbed { get; set; }
        public Action? Released { get; set; }
        public Action? MenuAsked { get; set; }
        public Action? Hovered { get; set; }
        public Action<int, int>? Dragged { get; set; }
        public byte Alpha { set { } }
        public bool Secret { set { } }
        public bool Shown;
        public int FeetX = -1, FeetY = -1, Columns;
        public void Show(bool visible) => Shown = visible;
        public void Present(ReadOnlySpan<uint> art, int columns, int rows, int pixel, int feetX, int feetY, bool mirrored, int turn) =>
            (FeetX, FeetY, Columns) = (feetX, feetY, columns);
        public void Dispose() { }
    }

    static (Companions Pets, List<FakeView> Views) Make(Companion options)
    {
        var views = new List<FakeView>();
        var pets = new Companions(() => { var v = new FakeView(); views.Add(v); return v; });
        return (pets, views);
    }

    static Companion Options(params string[] ids) => new() { Roam = false, Antics = false, Pets = [.. ids.Select((id, i) => new PetSpot { Id = id, Position = 0.25 + 0.5 * i })] };

    [Fact]
    public void Each_companion_gets_a_window_and_is_drawn_standing_on_the_ground()
    {
        var options = Options("Cat", "Fox");
        var (pets, views) = Make(options);
        pets.Place(new RectI(0, 0, 2000, 1200), 1100, 2, options);
        pets.Show(true);
        for (int i = 0; i < 20; i++) pets.Tick(0.05f, Weather.Snow, false, false);
        var drawn = views.Where(v => v.Shown).ToList();
        Assert.Equal(2, drawn.Count);
        Assert.All(drawn, v => Assert.Equal(1100, v.FeetY));
        Assert.All(drawn, v => Assert.InRange(v.FeetX, 0, 2000));
        Assert.Equal(CompanionArt.Width, drawn[0].Columns);
    }

    [Fact]
    public void Companions_stay_put_when_their_stretch_only_grows_or_shrinks()
    {
        var options = Options("Cat");
        var (pets, views) = Make(options);
        pets.Place(new RectI(400, 0, 1600, 1200), 1100, 2, options);
        pets.Show(true);
        for (int i = 0; i < 20; i++) pets.Tick(0.05f, Weather.Snow, false, false);
        int before = views.First(v => v.Shown).FeetX;
        pets.Place(new RectI(380, 0, 1620, 1200), 1100, 2, options, sameScreen: true); // the Dock gained an icon
        for (int i = 0; i < 5; i++) pets.Tick(0.05f, Weather.Snow, false, false);
        Assert.InRange(views.First(v => v.Shown).FeetX - before, -24, 4); // moved with the Dock's left end, not sent home
    }
}
