namespace CozyDesk.Core;

public enum FocusState : byte { Off, Working, Resting }
public enum FocusEvent : byte { None, BreakBegins, BreakOver }

/// <summary>A focus session followed by a break a fifth as long: 25 and 5 minutes, or 50 and 10.</summary>
public sealed class FocusTimer
{
    double _ends;

    public FocusState State { get; private set; }
    public int Minutes { get; private set; }
    /// <summary>Long sessions come with a laptop instead of a book.</summary>
    public bool Laptop => Minutes >= 50;

    public void Start(int minutes, double now)
    {
        Minutes = Math.Clamp(minutes, 1, 240);
        (State, _ends) = (FocusState.Working, now + Minutes * 60);
    }

    /// <summary>Joins a session already under way, to end when a friend's does.</summary>
    public void StartUntil(int minutes, double ends)
    {
        Minutes = Math.Clamp(minutes, 1, 240);
        (State, _ends) = (FocusState.Working, ends);
    }

        public void Stop() => State = FocusState.Off;

    /// <summary>The names of friends focusing along, shown with the time left.</summary>
    public string With { get; set; } = "";

    public double SecondsLeft(double now) => State == FocusState.Off ? 0 : Math.Max(0, _ends - now);
    /// <summary>Whole minutes, rounded up, so it never claims to be over early.</summary>
    public int MinutesLeft(double now) => (int)Math.Ceiling(SecondsLeft(now) / 60);

    public FocusEvent Update(double now)
    {
        if (State == FocusState.Off || now < _ends) return FocusEvent.None;
        if (State == FocusState.Resting)
        {
            State = FocusState.Off;
            return FocusEvent.BreakOver;
        }
        (State, _ends) = (FocusState.Resting, now + Math.Max(1, Minutes / 5) * 60);
        return FocusEvent.BreakBegins;
    }

    public string Describe(double now) => State switch
    {
        FocusState.Working => With.Length > 0 ? $"Focus with {With}: {MinutesLeft(now)} min left" : $"Focus: {MinutesLeft(now)} min left",
        FocusState.Resting => $"Break: {MinutesLeft(now)} min left",
        _ => "",
    };
}
