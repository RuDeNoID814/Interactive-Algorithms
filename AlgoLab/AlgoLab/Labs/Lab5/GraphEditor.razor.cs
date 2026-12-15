using System.Text.Json;
using AlgoLab.Labs.Lab5.Graphs;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace AlgoLab.Labs.Lab5;

public partial class GraphEditor
{
    [Parameter, EditorRequired] public string Title { get; set; } = "";
    [Parameter, EditorRequired] public GraphDocument Graph { get; set; } = new();
    [Parameter] public EventCallback<GraphDocument> GraphChanged { get; set; }
    [Parameter] public RenderFragment? ChildContent { get; set; }
    [Parameter] public TraversalStep? Step { get; set; }
    [Parameter] public GraphHighlight? Highlight { get; set; }
    [Parameter] public Func<GraphDocument>? Example { get; set; }
    [Parameter] public bool ShowMatrix { get; set; }
    [Parameter] public bool Undirected { get; set; }

    private readonly List<GraphVertex> _vertices = [];
    private readonly List<GraphEdge> _edges = [];
    private readonly Dictionary<(int From, int To), decimal> _matrix = [];

    private GraphDocument? _currentGraph;
    private (int Id, GraphPoint Point)? _preview;
    private bool _placing;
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

    private IReadOnlyList<GraphVertex> DisplayVertices => _preview is { } preview
        ? _vertices.Select(v => v.Id == preview.Id ? v with { X = preview.Point.X, Y = preview.Point.Y } : v).ToArray()
        : _vertices;

    protected override void OnParametersSet()
    {
        if (!ReferenceEquals(Graph, _currentGraph))
        {
            ReplaceGraph(Graph);
            _currentGraph = Graph;
        }
    }

    private Task NewGraph() => ChangeGraph(new GraphDocument());
    private Task LoadExample() => ChangeGraph(Example?.Invoke() ?? GraphDocument.Example());

    private async Task ChangeGraph(GraphDocument graph)
    {
        ReplaceGraph(graph);
        await PublishGraph();
    }

    private void ReplaceGraph(GraphDocument graph)
    {
        _vertices.Clear();
        _vertices.AddRange(graph.Vertices);
        _edges.Clear();
        _edges.AddRange(graph.Edges);
        _vertexId = _vertices.FirstOrDefault()?.Id ?? 0;
        _edgeId = 0;
        _placing = false;
        _preview = null;
        _notice = null;
        _error = false;
        ReadVertex();
        ReadEdge();
        RebuildMatrix();
    }

    private async Task LoadAsync(InputFileChangeEventArgs args)
    {
        try
        {
            await using var stream = args.File.OpenReadStream(1024 * 1024);
            var graph = await GraphDocument.ReadAsync(stream);
            await ChangeGraph(graph);
            _notice = $"Загружен граф из файла «{args.File.Name}».";
        }
        catch (JsonException)
        {
            ShowError("Не удалось прочитать JSON графа. Используйте файл в формате редактора.");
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

    private Task PublishGraph()
    {
        _notice = null;
        _error = false;
        RebuildMatrix();
        _currentGraph = Snapshot();
        return GraphChanged.InvokeAsync(_currentGraph);
    }

    private void RebuildMatrix()
    {
        if (!ShowMatrix)
            return;
        _matrix.Clear();
        foreach (var edge in _edges)
        {
            _matrix[(edge.From, edge.To)] = edge.Weight;
            if (!edge.Directed)
                _matrix[(edge.To, edge.From)] = edge.Weight;
        }
    }

    private void TogglePlacement()
    {
        _placing = !_placing;
        _notice = null;
    }

    private async Task PlaceVertex(GraphPoint point)
    {
        if (!_placing)
            return;
        if (!IsFree(point))
        {
            ShowError("Выберите место чуть дальше от другой вершины.");
            return;
        }
        await AddVertex(point);
    }

    private Task AddVertexAtFreePosition()
    {
        for (int y = 55; y <= GraphDocument.Height - GraphDocument.Padding; y += 52)
            for (int x = 56; x <= GraphDocument.Width - GraphDocument.Padding; x += 52)
            {
                var point = new GraphPoint(x, y);
                if (IsFree(point))
                    return AddVertex(point);
            }
        _placing = true;
        ShowError("Выберите свободное место на схеме или освободите место, передвинув вершины.");
        return Task.CompletedTask;
    }

    private async Task AddVertex(GraphPoint point)
    {
        int id = FreeId(_vertices.Select(vertex => vertex.Id));
        string label = $"V{id}";
        for (int suffix = 2; LabelTaken(label); suffix++)
            label = $"V{id}-{suffix}";

        _vertices.Add(new GraphVertex(id, label, point.X, point.Y));
        _placing = false;
        SelectVertex(id);
        if (_edgeId == 0)
            ReadEdge();
        await PublishGraph();
    }

    private Task PreviewVertex((int Id, GraphPoint? Point) item)
    {
        _preview = item.Point is { } point ? (item.Id, point) : null;
        return Task.CompletedTask;
    }

    private async Task MoveVertex((int Id, GraphPoint Point) move)
    {
        _preview = null;
        int index = _vertices.FindIndex(v => v.Id == move.Id);
        if (index < 0)
            return;

        if (!IsFree(move.Point, move.Id))
        {
            ShowError("Передвиньте вершину дальше от соседней.");
            return;
        }

        _vertices[index] = _vertices[index] with { X = move.Point.X, Y = move.Point.Y };
        SelectVertex(move.Id);
        await PublishGraph();
    }

    private bool IsFree(GraphPoint point, int except = 0) => _vertices.All(v =>
        v.Id == except || GraphDocument.DistanceSquared(v.X, v.Y, point) >= 44 * 44);

    private void SelectVertex(int id)
    {
        _vertexId = id;
        ReadVertex();
    }

    private void ReadVertex()
    {
        if (_vertices.Find(vertex => vertex.Id == _vertexId) is { } vertex)
            (_label, _x, _y) = (vertex.Label, vertex.X, vertex.Y);
    }

    private bool LabelTaken(string label, int except = 0) => _vertices.Any(vertex =>
        vertex.Id != except && string.Equals(vertex.Label.Trim(), label, StringComparison.OrdinalIgnoreCase));

    private async Task SaveVertex()
    {
        int index = _vertices.FindIndex(vertex => vertex.Id == _vertexId);
        if (index < 0)
            return;
        string label = _label.Trim();
        if (!GraphDocument.IsValidLabel(label) || LabelTaken(label, _vertexId))
        {
            ShowError("Имя вершины должно быть уникальным и содержать от 1 до 12 символов.");
            return;
        }

        var point = GraphDocument.ClampPoint(_x, _y);
        var vertex = _vertices[index];
        if ((point.X != vertex.X || point.Y != vertex.Y) && !IsFree(point, _vertexId))
        {
            ShowError("Передвиньте вершину дальше от соседней.");
            return;
        }
        _vertices[index] = vertex with { Label = label, X = point.X, Y = point.Y };
        ReadVertex();
        await PublishGraph();
    }

    private async Task DeleteVertex()
    {
        _vertices.RemoveAll(vertex => vertex.Id == _vertexId);
        _edges.RemoveAll(edge => edge.From == _vertexId || edge.To == _vertexId);
        SelectVertex(_vertices.FirstOrDefault()?.Id ?? 0);
        if (_edges.All(edge => edge.Id != _edgeId))
            _edgeId = 0;
        ReadEdge();
        await PublishGraph();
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

    private async Task SaveEdge()
    {
        if (_vertices.All(v => v.Id != _from) || _vertices.All(v => v.Id != _to))
        {
            ShowError("Выберите существующие вершины для обоих концов ребра.");
            return;
        }

        int id = _edgeId == 0 ? FreeId(_edges.Select(edge => edge.Id)) : _edgeId;
        var updated = new GraphEdge(id, _from, _to, _weight, _directed);
        if (_edges.Any(edge => edge.Id != _edgeId && GraphDocument.Conflicts(edge, updated)))
        {
            ShowError("Такая связь уже есть. Измените существующее ребро или выберите другое направление.");
            return;
        }

        int index = _edges.FindIndex(edge => edge.Id == _edgeId);
        if (index < 0)
            _edges.Add(updated);
        else
            _edges[index] = updated;
        SelectEdge(id);
        await PublishGraph();
    }

    private async Task DeleteEdge()
    {
        _edges.RemoveAll(edge => edge.Id == _edgeId);
        SelectEdge(0);
        await PublishGraph();
    }

    private static int FreeId(IEnumerable<int> ids)
    {
        var used = ids.ToHashSet();
        return Enumerable.Range(1, used.Count + 1).First(id => !used.Contains(id));
    }

    private void ShowError(string message)
    {
        _notice = message;
        _error = true;
    }

    private string Label(int id) => _vertices.Find(vertex => vertex.Id == id)?.Label ?? "—";
}
