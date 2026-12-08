namespace AlgoLab.Labs.Lab2;

public sealed class RecursionTrace
{
    public List<Call> Calls { get; } = [];
    public List<Step> Steps { get; } = [];

    public int Enter(string label, int? parent)
    {
        int index = Calls.Count;
        Calls.Add(new Call(label, parent, parent is { } id ? Calls[id].Depth + 1 : 0));
        Record(index, $"Входим в {label}.");
        return index;
    }

    public void Record(int call, string message) => Steps.Add(new Step(call, Calls.Count, message));

    public sealed record Call(string Label, int? Parent, int Depth);
    public sealed record Step(int Active, int VisibleCount, string Message);
}
