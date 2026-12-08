using System.Globalization;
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

    /// <summary>Что сейчас показано на холсте: обход, остов или путь.</summary>
    private string _mode = "traversal";
    private string? _lastFragment;

    private readonly List<MstStep> _mstSteps = [];
    private int _mstIndex;
    private int _mstStartId;
    private string? _mstNotice;
    private bool _mstError;
    private CancellationTokenSource? _mstPlayback;

    private readonly List<DijkstraStep> _pathSteps = [];
    private int _pathIndex;
    private int _pathStartId;
    private int _pathTargetId;
    private string? _pathNotice;
    private bool _pathError;
    private CancellationTokenSource? _pathPlayback;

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

    private void LoadMstExample()
    {
        var example = GraphDocument.Example();
        LoadGraph(new GraphDocument
        {
            Vertices = example.Vertices,
            Edges = example.Edges.Select(edge => edge with { Directed = false }).ToArray()
        });
    }

    private void LoadGraph(GraphDocument graph)
    {
        _vertices.Clear();
        _vertices.AddRange(graph.Vertices);
        _edges.Clear();
        _edges.AddRange(graph.Edges);
        _startId = _vertexId = _vertices.FirstOrDefault()?.Id ?? 0;
        _mstStartId = _startId;
        _pathStartId = _startId;
        _pathTargetId = _vertices.Skip(1).FirstOrDefault()?.Id ?? _startId;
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
        bool Exists(int id) => _vertices.Any(vertex => vertex.Id == id);
        int first = _vertices.FirstOrDefault()?.Id ?? 0;
        if (!Exists(_startId)) _startId = first;
        if (!Exists(_mstStartId)) _mstStartId = first;
        if (!Exists(_pathStartId)) _pathStartId = first;
        if (!Exists(_pathTargetId))
            _pathTargetId = _vertices.FirstOrDefault(vertex => vertex.Id != _pathStartId)?.Id ?? first;
        _notice = null;
        _error = false;
        _mode = "traversal";
        ResetTraversal();
        ResetMst();
        ResetPath();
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
        _mode = "traversal";
        ResetTraversal();
        ResetMst();
        ResetPath();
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

    private void Jump(int index)
    {
        StopPlayback();
        if (index >= 0 && index < _steps.Count) _stepIndex = index;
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

    public void Dispose()
    {
        StopPlayback();
        StopMstPlayback();
        StopPathPlayback();
    }

    // ---------- Задание 3: минимальное остовное дерево (алгоритм Прима) ----------

    private TraversalStep? CanvasStep => _mode == "traversal" ? CurrentStep : null;

    private MstStep? CurrentMstStep => _mstSteps.Count == 0 ? null : _mstSteps[_mstIndex];

    private bool CanSaveMst => CurrentMstStep is { Finished: true } step
        && _vertices.Count > 0 && step.TreeVertices.Length == _vertices.Count
        && step.TreeEdges.Length == _vertices.Count - 1;

    private DijkstraStep? CurrentPathStep => _pathSteps.Count == 0 ? null : _pathSteps[_pathIndex];

    /// <summary>Подсветка холста для текущего алгоритма.</summary>
    private GraphHighlight? Highlight => _mode switch
    {
        "mst" when CurrentMstStep is { } step => new GraphHighlight
        {
            Active = step.AddedVertex is int added ? new[] { added } : Array.Empty<int>(),
            ActiveEdge = step.AddedEdge,
            TreeVertices = step.TreeVertices,
            TreeEdges = step.TreeEdges,
            CandidateEdges = step.CandidateEdges
        },
        "path" when CurrentPathStep is { } step => new GraphHighlight
        {
            Active = step.Current is int current ? new[] { current } : Array.Empty<int>(),
            ActiveEdge = step.RelaxedEdge,
            Settled = step.Settled,
            Frontier = step.Distances
                .Where(row => row.Distance is not null && !step.Settled.Contains(row.Vertex))
                .Select(row => row.Vertex)
                .ToArray(),
            PathEdges = PathEdgeIds(step.Path),
            Notes = step.Distances.ToDictionary(
                row => row.Vertex,
                row => row.Distance is decimal distance ? FormatWeight(distance) : "∞")
        },
        _ => null
    };

    private void BuildMst()
    {
        ResetMst();
        if (_vertices.Count == 0)
        {
            ShowMstError("Сначала добавьте вершины в граф.");
            return;
        }

        if (_mstStartId == 0)
            _mstStartId = _vertices[0].Id;

        try
        {
            _mstSteps.AddRange(MstTraversal.Walk(Snapshot(), _mstStartId));
            _mode = "mst";
            ResetTraversal();
            ResetPath();
            _mstError = false;
            _mstNotice = null;
        }
        catch (ArgumentOutOfRangeException error)
        {
            ShowMstError(error.Message);
        }
        catch (InvalidOperationException error)
        {
            ResetMst();
            ShowMstError(error.Message);
        }
    }

    private void MstPrevious()
    {
        StopMstPlayback();
        if (_mstIndex > 0) _mstIndex--;
    }

    private void MstNext()
    {
        StopMstPlayback();
        if (_mstIndex + 1 < _mstSteps.Count) _mstIndex++;
    }

    private void MstJump(int index)
    {
        StopMstPlayback();
        if (index >= 0 && index < _mstSteps.Count) _mstIndex = index;
    }

    private async Task ToggleMstPlayback()
    {
        if (_mstPlayback is not null)
        {
            StopMstPlayback();
            return;
        }

        using var playback = new CancellationTokenSource();
        _mstPlayback = playback;
        try
        {
            while (_mstIndex + 1 < _mstSteps.Count)
            {
                await Task.Delay(_delay, playback.Token);
                if (!ReferenceEquals(_mstPlayback, playback)) return;
                _mstIndex++;
                StateHasChanged();
            }
        }
        catch (OperationCanceledException) when (playback.IsCancellationRequested)
        {
            // Ручное управление и редактирование графа останавливают автопоказ.
        }
        finally
        {
            if (ReferenceEquals(_mstPlayback, playback)) _mstPlayback = null;
        }
    }

    private void StopMstPlayback()
    {
        _mstPlayback?.Cancel();
        _mstPlayback = null;
    }

    private void ResetMst()
    {
        StopMstPlayback();
        _mstSteps.Clear();
        _mstIndex = 0;
        _mstNotice = null;
        _mstError = false;
        if (_mode == "mst") _mode = "traversal";
    }

    private void ShowMstError(string message)
    {
        _mstNotice = message;
        _mstError = true;
    }

    private async Task SaveMstAsync()
    {
        if (!CanSaveMst || CurrentMstStep is not { } step)
        {
            ShowMstError("Сначала завершите построение остова, соединяющего все вершины графа.");
            return;
        }

        try
        {
            var document = new MstDocument
            {
                Graph = Snapshot(),
                TreeEdges = step.TreeEdges,
                TotalWeight = step.TotalWeight,
                StartVertex = _mstStartId
            };
            document.Validate();
            await JS.InvokeVoidAsync("algoLabSortDemo.downloadTextFile", "mst.json", document.ToJson());
            _mstError = false;
            _mstNotice = "Остов сохранён в файл mst.json.";
        }
        catch (JSException)
        {
            ShowMstError("Браузер не смог скачать файл.");
        }
        catch (InvalidDataException error)
        {
            ShowMstError(error.Message);
        }
    }

    private async Task LoadMstAsync(InputFileChangeEventArgs args)
    {
        try
        {
            await using var stream = args.File.OpenReadStream(1024 * 1024);
            var document = await MstDocument.ReadAsync(stream);
            LoadGraph(document.Graph);
            if (document.StartVertex != 0 && _vertices.Any(vertex => vertex.Id == document.StartVertex))
                _mstStartId = document.StartVertex;

            _mstSteps.Add(new MstStep(
                $"Загружено сохранённое остовное дерево: {document.TreeEdges.Length} рёбер, "
                + $"суммарный вес {FormatWeight(document.TotalWeight)}.",
                _vertices.Select(vertex => vertex.Id).ToArray(),
                document.TreeEdges, [], null, null, document.TotalWeight, Finished: true));
            _mode = "mst";
            _mstError = false;
            _mstNotice = $"Загружены граф и остов из файла «{args.File.Name}».";
        }
        catch (JsonException)
        {
            ShowMstError("Не удалось прочитать JSON остовного дерева.");
        }
        catch (InvalidDataException error)
        {
            ShowMstError(error.Message);
        }
        catch (IOException error)
        {
            ShowMstError(error.Message);
        }
    }

    // ---------- Задание 4: кратчайший путь (алгоритм Дейкстры) ----------

    private void BuildPath()
    {
        ResetPath();
        if (_vertices.Count == 0)
        {
            ShowPathError("Сначала добавьте вершины в граф.");
            return;
        }

        if (_pathStartId == 0) _pathStartId = _vertices[0].Id;
        if (_pathTargetId == 0) _pathTargetId = _vertices.FirstOrDefault(vertex => vertex.Id != _pathStartId)?.Id ?? _pathStartId;

        if (_edges.Any(edge => edge.Weight < 0))
        {
            ShowPathError("Дейкстра работает только с неотрицательными весами: уберите отрицательные рёбра.");
            return;
        }

        try
        {
            _pathSteps.AddRange(DijkstraTraversal.Walk(Snapshot(), _pathStartId, _pathTargetId));
            _mode = "path";
            ResetTraversal();
            ResetMst();
            _pathError = false;
            _pathNotice = null;
        }
        catch (InvalidOperationException error)
        {
            ResetPath();
            ShowPathError(error.Message);
        }
        catch (ArgumentOutOfRangeException error)
        {
            ShowPathError(error.Message);
        }
    }

    private void PathPrevious()
    {
        StopPathPlayback();
        if (_pathIndex > 0) _pathIndex--;
    }

    private void PathNext()
    {
        StopPathPlayback();
        if (_pathIndex + 1 < _pathSteps.Count) _pathIndex++;
    }

    private void PathJump(int index)
    {
        StopPathPlayback();
        if (index >= 0 && index < _pathSteps.Count) _pathIndex = index;
    }

    private async Task TogglePathPlayback()
    {
        if (_pathPlayback is not null)
        {
            StopPathPlayback();
            return;
        }

        using var playback = new CancellationTokenSource();
        _pathPlayback = playback;
        try
        {
            while (_pathIndex + 1 < _pathSteps.Count)
            {
                await Task.Delay(_delay, playback.Token);
                if (!ReferenceEquals(_pathPlayback, playback)) return;
                _pathIndex++;
                StateHasChanged();
            }
        }
        catch (OperationCanceledException) when (playback.IsCancellationRequested)
        {
        }
        finally
        {
            if (ReferenceEquals(_pathPlayback, playback)) _pathPlayback = null;
        }
    }

    private void StopPathPlayback()
    {
        _pathPlayback?.Cancel();
        _pathPlayback = null;
    }

    private void ResetPath()
    {
        StopPathPlayback();
        _pathSteps.Clear();
        _pathIndex = 0;
        _pathNotice = null;
        _pathError = false;
        if (_mode == "path") _mode = "traversal";
    }

    private void ShowPathError(string message)
    {
        _pathNotice = message;
        _pathError = true;
    }

    private int[] PathEdgeIds(int[] path)
    {
        var result = new List<int>();
        for (int i = 0; i + 1 < path.Length; i++)
        {
            var edge = _edges.FirstOrDefault(candidate =>
                candidate.From == path[i] && candidate.To == path[i + 1]
                || (!candidate.Directed && candidate.From == path[i + 1] && candidate.To == path[i]));
            if (edge is not null) result.Add(edge.Id);
        }
        return result.ToArray();
    }

    private string FormatWeight(decimal value) => value.ToString("G29", CultureInfo.InvariantCulture);

    private string FormatEdges(int[] edgeIds)
    {
        if (edgeIds.Length == 0) return "—";

        var parts = new List<string>(edgeIds.Length);
        foreach (int id in edgeIds)
        {
            var edge = _edges.FirstOrDefault(candidate => candidate.Id == id);
            if (edge is null) continue;
            parts.Add($"{Label(edge.From)}—{Label(edge.To)} ({FormatWeight(edge.Weight)})");
        }
        return parts.Count == 0 ? "—" : string.Join(", ", parts);
    }

    /// <summary>Прокрутка к нужной секции, когда перешли по ссылке вида /lab5/traversal#mst.</summary>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        string fragment = Navigation.ToAbsoluteUri(Navigation.Uri).Fragment.TrimStart('#');
        if (fragment.Length == 0)
        {
            _lastFragment = null;
            return;
        }

        if (fragment == _lastFragment) return;
        _lastFragment = fragment;

        try
        {
            await JS.InvokeVoidAsync("algoLabGraph.scrollToId", fragment);
        }
        catch (JSException)
        {
            // Страница работает и без прокрутки — например, если скрипт ещё не загрузился.
        }
    }
}
