using System.Text.Json;
using AlgoLab.Labs.Lab5.Graphs;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace AlgoLab.Labs.Lab5;

public partial class Lab5
{
    private readonly List<GraphVertex> _vertices = [];
    private readonly List<GraphEdge> _edges = [];
    private readonly Dictionary<(int From, int To), decimal> _matrix = [];
    private IReadOnlyList<TraversalStep> _steps = [];
    private int _stepIndex;
    private int _startId;
    private TraversalKind _kind;
    private CancellationTokenSource? _playback;
    private int _delay = 600;

    private int _vertexId;
    private string _label = "";
    private int _x;
    private int _y;
    private int _edgeId;
    private int _from;
    private int _to;
    private decimal _weight;
    private bool _directed;
    private string? _notice;
    private bool _error;

    private TraversalStep? CurrentStep => _steps.Count == 0 ? null : _steps[_stepIndex];

    protected override void OnInitialized() => LoadGraph(GraphDocument.Example());

    private void NewGraph() => LoadGraph(new GraphDocument());

    private void LoadExample() => LoadGraph(GraphDocument.Example());

    private void LoadGraph(GraphDocument graph)
    {
        _vertices.Clear();
        _vertices.AddRange(graph.Vertices);
        _edges.Clear();
        _edges.AddRange(graph.Edges);
        _startId = _vertexId = _vertices.FirstOrDefault()?.Id ?? 0;
        _edgeId = 0;
        ReadVertex();
        ReadEdge();
        GraphChanged();
    }

    private async Task LoadAsync(InputFileChangeEventArgs args)
    {
        try
        {
            await using var stream = args.File.OpenReadStream(1024 * 1024);
            LoadGraph(await GraphDocument.ReadAsync(stream));
            _notice = $"Загружен граф из файла «{args.File.Name}».";
        }
        catch (JsonException)
        {
            ShowError("Не удалось прочитать JSON. Для загрузки используйте формат файла редактора.");
        }
        catch (InvalidDataException error)
        {
            ShowError(error.Message);
        }
        catch (IOException error)
        {
            ShowError(error.Message);
        }
    }

    private async Task SaveAsync()
    {
        try
        {
            await JS.InvokeVoidAsync("algoLabSortDemo.downloadTextFile", "graph.json", Snapshot().ToJson());
            _notice = null;
        }
        catch (JSException)
        {
            ShowError("Браузер не смог скачать JSON.");
        }
    }

    private GraphDocument Snapshot() => new() { Vertices = _vertices.ToArray(), Edges = _edges.ToArray() };

    private void AddVertex()
    {
        int id = FreeId(_vertices.Select(vertex => vertex.Id));
        string label = $"V{id}";
        for (int suffix = 2; LabelTaken(label); suffix++)
            label = $"V{id}-{suffix}";

        const int columns = 7;
        const int rows = 5;
        int x = 56;
        int y = 55;
        for (int position = 0; position < columns * rows; position++)
        {
            x = 56 + position % columns * 87;
            y = 55 + position / columns * 72;
            if (_vertices.All(vertex => Math.Abs(vertex.X - x) > 46 || Math.Abs(vertex.Y - y) > 46))
                break;
        }

        _vertices.Add(new GraphVertex(id, label, x, y));
        if (_startId == 0) _startId = id;
        SelectVertex(id);
        if (_edgeId == 0) ReadEdge();
        GraphChanged();
    }

    private void SelectVertex(int id)
    {
        _vertexId = id;
        ReadVertex();
    }

    private void ReadVertex()
    {
        if (_vertices.Find(vertex => vertex.Id == _vertexId) is not { } vertex)
            return;

        (_label, _x, _y) = (vertex.Label, vertex.X, vertex.Y);
    }

    private bool LabelTaken(string label, int except = 0) => _vertices.Any(vertex =>
        vertex.Id != except && string.Equals(vertex.Label.Trim(), label, StringComparison.OrdinalIgnoreCase));

    private void SaveVertex()
    {
        int index = _vertices.FindIndex(vertex => vertex.Id == _vertexId);
        if (index < 0) return;
        string label = _label.Trim();
        if (!GraphDocument.IsValidLabel(label) || LabelTaken(label, _vertexId))
        {
            ShowError("Имя вершины должно быть уникальным и содержать от 1 до 12 символов.");
            return;
        }

        int x = Math.Clamp(_x, GraphDocument.Padding, GraphDocument.Width - GraphDocument.Padding);
        int y = Math.Clamp(_y, GraphDocument.Padding, GraphDocument.Height - GraphDocument.Padding);
        _vertices[index] = new GraphVertex(_vertexId, label, x, y);
        ReadVertex();
        GraphChanged();
    }

    private void DeleteVertex()
    {
        _vertices.RemoveAll(vertex => vertex.Id == _vertexId);
        _edges.RemoveAll(edge => edge.From == _vertexId || edge.To == _vertexId);
        if (_startId == _vertexId) _startId = _vertices.FirstOrDefault()?.Id ?? 0;
        SelectVertex(_vertices.FirstOrDefault()?.Id ?? 0);
        if (_edges.All(edge => edge.Id != _edgeId)) _edgeId = 0;
        ReadEdge();
        GraphChanged();
    }

    private void SelectEdge(int id)
    {
        _edgeId = id;
        ReadEdge();
    }

    private void ReadEdge()
    {
        if (_edges.Find(edge => edge.Id == _edgeId) is { } edge)
        {
            (_from, _to, _weight, _directed) = (edge.From, edge.To, edge.Weight, edge.Directed);
            return;
        }

        _from = _vertices.FirstOrDefault()?.Id ?? 0;
        _to = _vertices.Skip(1).FirstOrDefault()?.Id ?? _from;
        _weight = 1;
        _directed = false;
    }

    private void SaveEdge()
    {
        int id = _edgeId == 0 ? FreeId(_edges.Select(edge => edge.Id)) : _edgeId;
        var updated = new GraphEdge(id, _from, _to, _weight, _directed);
        if (_edges.Any(edge => edge.Id != _edgeId && GraphDocument.Conflicts(edge, updated)))
        {
            ShowError("Такая связь уже есть. Измените существующее ребро или выберите другое направление.");
            return;
        }

        int index = _edges.FindIndex(edge => edge.Id == _edgeId);
        if (index < 0) _edges.Add(updated);
        else _edges[index] = updated;
        SelectEdge(id);
        GraphChanged();
    }

    private void DeleteEdge()
    {
        _edges.RemoveAll(edge => edge.Id == _edgeId);
        SelectEdge(0);
        GraphChanged();
    }

    private static int FreeId(IEnumerable<int> usedIds)
    {
        var used = usedIds.ToHashSet();
        return Enumerable.Range(1, used.Count + 1).First(id => !used.Contains(id));
    }

    private void GraphChanged()
    {
        _notice = null;
        _error = false;
        ResetTraversal();
        _matrix.Clear();
        foreach (var edge in _edges)
        {
            _matrix[(edge.From, edge.To)] = edge.Weight;
            if (!edge.Directed) _matrix[(edge.To, edge.From)] = edge.Weight;
        }
    }

    private void ShowError(string message)
    {
        _notice = message;
        _error = true;
    }

    private string Label(int id) => _vertices.Find(vertex => vertex.Id == id)?.Label ?? "—";

    private string FormatVertices(int[] ids) => ids.Length == 0 ? "—" : string.Join(" · ", ids.Select(Label));

    private void Begin(TraversalKind kind)
    {
        ResetTraversal();
        _kind = kind;
        _steps = GraphTraversal.Walk(Snapshot(), _startId, kind).ToArray();
    }

    private void ResetTraversal()
    {
        StopPlayback();
        _steps = [];
        _stepIndex = 0;
    }

    private void Previous()
    {
        StopPlayback();
        if (_stepIndex > 0) _stepIndex--;
    }

    private void Next()
    {
        StopPlayback();
        if (_stepIndex + 1 < _steps.Count) _stepIndex++;
    }

    private async Task TogglePlayback()
    {
        if (_playback is not null)
        {
            StopPlayback();
            return;
        }

        using var playback = new CancellationTokenSource();
        _playback = playback;
        try
        {
            while (_stepIndex + 1 < _steps.Count)
            {
                await Task.Delay(_delay, playback.Token);
                if (!ReferenceEquals(_playback, playback)) return;
                _stepIndex++;
                StateHasChanged();
            }
        }
        catch (OperationCanceledException) when (playback.IsCancellationRequested)
        {
            // Ручное управление и редактирование графа останавливают автопоказ.
        }
        finally
        {
            if (ReferenceEquals(_playback, playback)) _playback = null;
        }
    }

    private void StopPlayback()
    {
        _playback?.Cancel();
        _playback = null;
    }

    public void Dispose() => StopPlayback();
}
