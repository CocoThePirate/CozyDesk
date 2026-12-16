using System.Runtime.CompilerServices;

namespace CozyDesk.Core;

/// <summary>
/// Keeps the <see cref="Scrapbook"/> for an app: counts what happens, holds back milestones until there is a moment to
/// show one, and saves the file a minute after something changed rather than every time.
/// </summary>
public sealed class Journal(string directory)
{
    const double SaveEvery = 60;

    readonly ConditionalWeakTable<ParticleField, Box> _fallen = new();
    readonly Queue<Milestone> _waiting = [];
    double _saveAt = double.PositiveInfinity;

    sealed class Box { public long Seen; }

    public Scrapbook Book { get; } = Scrapbook.Load(directory);
    public string Directory => directory;

    /// <summary>Counts what has fallen on a screen since last time, as that weather.</summary>
    public void Fell(ParticleField field, Weather weather, bool counting)
    {
        var box = _fallen.GetOrCreateValue(field);
        long now = field.Fallen, since = now - box.Seen;
        box.Seen = now;
        if (counting && since > 0 && since < 100_000) Note(Book.Fell(weather, since));
    }

    public void Caught() => Note(Book.CaughtOne());
    public void Threw(int count = 1) { if (count > 0) Note(Book.Threw(count)); }
    public void Focused(int minutes) => Note(Book.Focused(minutes));
    public void Walked(string kind, float points) => Note(Book.Walk(kind, points));
    public void Visited() => Changed(Book.Visited);
    public void Hosted() => Changed(Book.Hosted);
    public void Keep(Postcard card, string from, bool souvenir) => Changed(() => Book.Keep(card, from, souvenir, DateTime.Now));
    public void Fought(string friend, bool won) => Changed(() => Book.Fought(friend, won));

    void Changed(Action change) { change(); Note(null); }

    void Note(Milestone? milestone)
    {
        if (milestone is { } m && _waiting.Count < 4) _waiting.Enqueue(m);
        if (double.IsPositiveInfinity(_saveAt)) _saveAt = Clock() + SaveEvery;
    }

    /// <summary>The next round number to celebrate, if one is waiting.</summary>
    public Milestone? TakeMilestone() => _waiting.TryDequeue(out var m) ? m : null;

    /// <summary>Saves if a change has waited long enough. Call about once a second.</summary>
    public void Tick()
    {
        if (Clock() >= _saveAt) Flush();
    }

    /// <summary>Saves now if anything changed: on the way out, or when a window wants to show the latest.</summary>
    public void Flush()
    {
        _saveAt = double.PositiveInfinity;
        if (Book.Dirty) Book.Save(directory);
    }

    static double Clock() => Environment.TickCount64 / 1000.0;
}
