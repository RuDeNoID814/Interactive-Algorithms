using AlgoLab.Labs.Lab5.Graphs;

namespace AlgoLab.Labs.Lab5;

public sealed class GraphPlayback<TStep>(Func<TStep, string> describe) : IDisposable where TStep : class
{
    private TStep[] _steps = [];
    private CancellationTokenSource? _playing;

    public TStep? Current => Count == 0 ? null : _steps[Index];
    public IReadOnlyList<string> Messages { get; private set; } = [];
    public int Count => _steps.Length;
    public int Index { get; private set; }
    public int Delay { get; set; } = 600;
    public bool Playing => _playing is not null;
    public bool AtEnd => Index >= Count - 1;

    public void Set(IEnumerable<TStep> steps)
    {
        Stop();
        _steps = steps.ToArray();
        Messages = _steps.Select(describe).ToArray();
        Index = 0;
    }

    public void Clear() => Set([]);

    public void Previous()
    {
        Stop();
        if (Index > 0)
            Index--;
    }

    public void Next()
    {
        Stop();
        if (!AtEnd)
            Index++;
    }

    public void Jump(int index)
    {
        Stop();
        if (index >= 0 && index < Count)
            Index = index;
    }

    public async Task ToggleAsync(Func<Task> redraw)
    {
        if (Playing)
        {
            Stop();
            return;
        }

        using var playback = new CancellationTokenSource();
        _playing = playback;
        try
        {
            while (!AtEnd)
            {
                await Task.Delay(Delay, playback.Token);
                if (!ReferenceEquals(_playing, playback))
                    return;
                Index++;
                await redraw();
            }
        }
        catch (OperationCanceledException) when (playback.IsCancellationRequested)
        {
        }
        finally
        {
            if (ReferenceEquals(_playing, playback))
                _playing = null;
        }
    }

    private void Stop()
    {
        var playback = _playing;
        _playing = null;
        playback?.Cancel();
    }

    public void Dispose() => Stop();
}

internal static class GraphEditorState
{
    public static int ExistingVertex(GraphDocument graph, int selected, int except = 0)
    {
        if (graph.Vertices.Any(vertex => vertex.Id == selected && vertex.Id != except))
            return selected;
        return graph.Vertices.FirstOrDefault(vertex => vertex.Id != except)?.Id ?? 0;
    }

    // Смена координат не меняет ни результат, ни текст шагов.
    public static bool SameAlgorithmInput(GraphDocument previous, GraphDocument next) =>
        previous.Vertices.Select(v => (v.Id, v.Label)).SequenceEqual(next.Vertices.Select(v => (v.Id, v.Label))) &&
        previous.Edges.SequenceEqual(next.Edges);
}
