using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using AlgoLab.Labs.Lab5.Graphs;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace AlgoLab.Labs.Lab5;

public partial class MaxFlow
{
    private FlowNetwork Network { get; set; } = FlowNetwork.Example();
    private List<FlowStep> Steps { get; set; } = [];
    private FlowStep? Current => Steps.Count == 0 ? null : Steps[Index];
    private int Index { get; set; }
    private int Furthest { get; set; }
    private int Delay { get; set; } = 750;
    private bool Playing => _playback is not null;
    private string Error { get; set; } = "";
    private string Selection => EdgeIndex >= 0
        ? $"{Network.NameOf(Network.Edges[EdgeIndex].From)} → {Network.NameOf(Network.Edges[EdgeIndex].To)}. "
          + $"Поток: {Current?.Flows[EdgeIndex] ?? 0}. Ёмкость: {Network.Edges[EdgeIndex].Capacity}. "
          + $"Свободно: {Network.Edges[EdgeIndex].Capacity - (Current?.Flows[EdgeIndex] ?? 0)}."
        : VertexId > 0 ? $"Выбрана вершина {Network.NameOf(VertexId)}." : "";
    private int VertexId { get; set; }
    private string VertexName { get; set; } = "";
    private int VertexX { get; set; } = 210;
    private int VertexY { get; set; } = 300;
    private int EdgeIndex { get; set; } = -1;
    private int EdgeFrom { get; set; } = 1;
    private int EdgeTo { get; set; } = 2;
    private int Capacity { get; set; } = 1;
    private CancellationTokenSource? _playback;
    private GraphPointer? _pointer;
    private ElementReference _canvas;
    private bool _placing;
    private (int Id, GraphPoint Point)? _preview;
    private string Download
    {
        get
        {
            var graph = new GraphDocument
            {
                Vertices = Network.Vertices.Select(v => new GraphVertex(v.Id, v.Name, v.X, v.Y)).ToArray(),
                Edges = Network.Edges.Select((e, i) => new GraphEdge(i + 1, e.From, e.To, e.Capacity, true)).ToArray()
            };
            var json = JsonNode.Parse(graph.ToJson())!.AsObject();
            if (Network.Source != Network.Sink)
            {
                json["source"] = Network.Source;
                json["sink"] = Network.Sink;
            }
            return "data:application/json;base64,"
                + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json.ToJsonString()));
        }
    }

    protected override Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
            return Task.CompletedTask;
        _pointer = new GraphPointer(
            point => InvokeAsync(() => { PlaceVertex(point); StateHasChanged(); }),
            (id, point) => InvokeAsync(() => { MoveVertex(id, point); StateHasChanged(); }),
            (id, point) => InvokeAsync(() =>
            {
                _preview = point is { } position ? (id, position) : null;
                StateHasChanged();
            }));
        return _pointer.ConnectAsync(JS, _canvas);
    }

    private void LoadExample() => ReplaceNetwork(FlowNetwork.Example());
    private void NewGraph() => ReplaceNetwork(new FlowNetwork());

    private async Task LoadFile(InputFileChangeEventArgs args)
    {
        Pause();
        try
        {
            await using var stream = args.File.OpenReadStream(128 * 1024);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            buffer.Position = 0;
            var graph = await GraphDocument.ReadAsync(buffer);
            if (graph.Vertices.Count > 24)
            {
                Error = "В транспортной сети допускается до 24 вершин.";
                return;
            }
            if (graph.Edges.Any(e => e.From == e.To || e.Weight < 0
                || e.Weight > 1_000_000 || e.Weight != decimal.Truncate(e.Weight)))
            {
                Error = "Для сети нужны рёбра без петель с целой пропускной способностью от 0 до 1 000 000.";
                return;
            }

            var network = new FlowNetwork
            {
                Vertices = graph.Vertices.Select(v => new FlowVertex(v.Id, v.Label.Trim(), v.X, v.Y)).ToList(),
                Source = graph.Vertices.FirstOrDefault()?.Id ?? 0,
                Sink = graph.Vertices.LastOrDefault()?.Id ?? 0
            };
            foreach (var edge in graph.Edges)
            {
                network.Edges.Add(new FlowEdge(edge.From, edge.To, (int)edge.Weight));
                if (!edge.Directed)
                    network.Edges.Add(new FlowEdge(edge.To, edge.From, (int)edge.Weight));
            }

            buffer.Position = 0;
            using var json = await JsonDocument.ParseAsync(buffer);
            if (json.RootElement.TryGetProperty("source", out var source)
                && json.RootElement.TryGetProperty("sink", out var sink)
                && source.ValueKind == JsonValueKind.Number && sink.ValueKind == JsonValueKind.Number
                && source.TryGetInt32(out var sourceId) && sink.TryGetInt32(out var sinkId)
                && sourceId != sinkId
                && network.Vertices.Any(v => v.Id == sourceId) && network.Vertices.Any(v => v.Id == sinkId))
            {
                network.Source = sourceId;
                network.Sink = sinkId;
            }
            if (!network.IsValidGraph())
            {
                Error = "Не удалось преобразовать граф в транспортную сеть. Допускается до 80 направленных рёбер.";
                return;
            }
            ReplaceNetwork(network);
        }
        catch (InvalidDataException ex)
        {
            Error = ex.Message;
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            Error = "Не удалось открыть сеть. Выбери JSON-файл размером до 128 КБ.";
        }
    }

    private void ReplaceNetwork(FlowNetwork network)
    {
        Network = network;
        _placing = false;
        _preview = null;
        NewVertex();
        NewEdge();
        Reset();
    }

    private void NewVertex()
    {
        ClearEdgeFocus();
        VertexId = 0;
        VertexName = "";
        for (var y = 85; y <= 325; y += 80)
        for (var x = 90; x <= 550; x += 90)
        {
            if (!IsFree(new GraphPoint(x, y))) continue;
            VertexX = x;
            VertexY = y;
            return;
        }
    }

    private void NewEdge()
    {
        EdgeIndex = -1;
        EdgeFrom = Network.Vertices.FirstOrDefault()?.Id ?? 0;
        EdgeTo = Network.Vertices.Skip(1).FirstOrDefault()?.Id ?? 0;
        Capacity = 1;
    }

    private void ClearEdgeFocus()
    {
        if (EdgeIndex >= 0) NewEdge();
    }

    private void SelectVertex(Microsoft.AspNetCore.Components.ChangeEventArgs args)
    {
        if (int.TryParse(args.Value?.ToString(), out var id) && id > 0)
            PickVertex(Network.Vertices.First(v => v.Id == id));
        else NewVertex();
    }

    private void PickVertex(FlowVertex vertex)
    {
        if (EdgeIndex >= 0)
            NewEdge();
        VertexId = vertex.Id;
        VertexName = vertex.Name;
        VertexX = vertex.X;
        VertexY = vertex.Y;
    }

    private void TogglePlacement()
    {
        _placing = !_placing;
        Error = "";
    }

    private void PlaceVertex(GraphPoint point)
    {
        if (!_placing)
            return;

        string name = VertexId == 0 && !string.IsNullOrWhiteSpace(VertexName) ? VertexName.Trim() : "";
        if (name.Length == 0)
        {
            int number = 1;
            do
            {
                name = $"V{number++}";
            } while (Network.Vertices.Any(v => v.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
        }

        if (SaveVertex(0, name, point))
            _placing = false;
    }

    private void MoveVertex(int id, GraphPoint point)
    {
        _preview = null;
        int index = Network.Vertices.FindIndex(vertex => vertex.Id == id);
        if (index < 0)
            return;
        if (!IsFree(point, id))
        {
            Error = "Передвиньте вершину дальше от соседней.";
            return;
        }

        var vertex = Network.Vertices[index] with { X = point.X, Y = point.Y };
        Network.Vertices[index] = vertex;
        PickVertex(vertex);
        Error = "";
    }

    private bool IsFree(GraphPoint point, int except = 0) => Network.Vertices.All(v =>
        v.Id == except || GraphDocument.DistanceSquared(v.X, v.Y, point) >= 55 * 55);

    private void ApplyVertex() => SaveVertex(VertexId, VertexName.Trim(), new GraphPoint(VertexX, VertexY));

    private bool SaveVertex(int id, string name, GraphPoint point)
    {
        if (!GraphDocument.IsValidLabel(name) || point != GraphDocument.ClampPoint(point.X, point.Y))
        {
            Error = "Укажите название до 12 символов и координаты внутри схемы.";
            return false;
        }
        if (Network.Vertices.Any(v => v.Id != id && v.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            Error = "Вершина с таким названием уже есть.";
            return false;
        }

        int index = Network.Vertices.FindIndex(v => v.Id == id);
        bool adding = index < 0;
        if ((adding || new GraphPoint(Network.Vertices[index].X, Network.Vertices[index].Y) != point) && !IsFree(point, id))
        {
            Error = "Передвиньте вершину дальше от соседней.";
            return false;
        }
        if (adding && Network.Vertices.Count >= 24)
        {
            Error = "На схеме можно разместить до 24 вершин.";
            return false;
        }

        int vertexId = adding ? Enumerable.Range(1, 24).First(i => Network.Vertices.All(v => v.Id != i)) : id;
        var updated = new FlowVertex(vertexId, name, point.X, point.Y);
        if (adding)
            Network.Vertices.Add(updated);
        else
            Network.Vertices[index] = updated;

        if (adding && Network.Vertices.Count <= 2)
        {
            Network.Source = Network.Vertices[0].Id;
            Network.Sink = Network.Vertices[^1].Id;
            NewEdge();
        }
        Reset();
        PickVertex(updated);
        return true;
    }

    private void DeleteVertex()
    {
        if (VertexId == 0) return;
        Network.Vertices.RemoveAll(v => v.Id == VertexId);
        Network.Edges.RemoveAll(e => e.From == VertexId || e.To == VertexId);
        if (Network.Source == VertexId)
            Network.Source = Network.Vertices.FirstOrDefault(v => v.Id != Network.Sink)?.Id ?? (Network.Vertices.FirstOrDefault()?.Id ?? 0);
        if (Network.Sink == VertexId)
            Network.Sink = Network.Vertices.FirstOrDefault(v => v.Id != Network.Source)?.Id ?? (Network.Vertices.FirstOrDefault()?.Id ?? 0);
        NewVertex();
        NewEdge();
        Reset();
    }

    private void SelectEdge(Microsoft.AspNetCore.Components.ChangeEventArgs args)
    {
        if (int.TryParse(args.Value?.ToString(), out var index) && index >= 0)
            PickEdge(index);
        else NewEdge();
    }

    private void PickEdge(int index)
    {
        VertexId = 0;
        EdgeIndex = index;
        var edge = Network.Edges[index];
        EdgeFrom = edge.From;
        EdgeTo = edge.To;
        Capacity = edge.Capacity;
    }

    private void ApplyEdge()
    {
        if (EdgeFrom == EdgeTo || Capacity is < 0 or > 1_000_000
            || !Network.Vertices.Any(v => v.Id == EdgeFrom) || !Network.Vertices.Any(v => v.Id == EdgeTo))
        {
            Error = "Выбери разные вершины и целую пропускную способность от 0 до 1 000 000.";
            return;
        }
        if (Network.Edges.Where((_, i) => i != EdgeIndex).Any(e => e.From == EdgeFrom && e.To == EdgeTo))
        {
            Error = "Ребро с таким направлением уже есть.";
            return;
        }
        if (EdgeIndex < 0 && Network.Edges.Count >= 80)
        {
            Error = "На схеме можно разместить до 80 рёбер.";
            return;
        }
        var edge = new FlowEdge(EdgeFrom, EdgeTo, Capacity);
        if (EdgeIndex < 0)
        {
            Network.Edges.Add(edge);
            EdgeIndex = Network.Edges.Count - 1;
        }
        else Network.Edges[EdgeIndex] = edge;
        Reset();
    }

    private void DeleteEdge()
    {
        if (EdgeIndex < 0) return;
        Network.Edges.RemoveAt(EdgeIndex);
        NewEdge();
        Reset();
    }

    private bool Prepare()
    {
        if (!Network.IsValid())
        {
            Error = "Проверь сеть и выбери разные вершины для истока и стока.";
            return false;
        }
        Error = "";
        if (Steps.Count == 0) Steps = FordFulkerson.Trace(Network).ToList();
        return true;
    }

    private async Task PlayAsync()
    {
        if (Playing || !Prepare()) return;
        if (Current?.Finished == true) Show(0);
        using var playback = new CancellationTokenSource();
        _playback = playback;
        try
        {
            while (Index + 1 < Steps.Count)
            {
                await Task.Delay(Delay, playback.Token);
                if (!ReferenceEquals(_playback, playback))
                    return;
                Show(Index + 1);
                await InvokeAsync(StateHasChanged);
            }
        }
        catch (OperationCanceledException) when (playback.IsCancellationRequested) { }
        finally
        {
            if (_playback == playback) _playback = null;
        }
    }

    private void Show(int index)
    {
        Index = index;
        Furthest = Math.Max(Furthest, index);
    }

    private void Jump(int index)
    {
        Pause();
        if (index >= 0 && index < Steps.Count) Show(index);
    }

    private void Next()
    {
        Pause();
        var wasEmpty = Steps.Count == 0;
        if (Prepare()) Show(wasEmpty ? 0 : Math.Min(Index + 1, Steps.Count - 1));
    }

    private void Pause()
    {
        var playback = _playback;
        _playback = null;
        playback?.Cancel();
    }

    private void Reset()
    {
        Pause();
        Steps = [];
        Index = 0;
        Furthest = 0;
        Error = "";
    }

    public async ValueTask DisposeAsync()
    {
        Pause();
        if (_pointer is not null)
            await _pointer.DisposeAsync();
    }

    private static string N(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private int PreviewX => Math.Clamp(VertexX, GraphDocument.Padding, GraphDocument.Width - GraphDocument.Padding);
    private int PreviewY => Math.Clamp(VertexY, GraphDocument.Padding, GraphDocument.Height - GraphDocument.Padding);
    private bool ShowVertexPreview =>
        VertexId == 0 && EdgeIndex < 0 && !string.IsNullOrWhiteSpace(VertexName);

    private static readonly (string Id, string Color)[] ArrowColors =
        [("flow-arrow", "#64748b"), ("flow-active-arrow", "#2563eb"), ("flow-limit-arrow", "#dc2626")];

    private static string ArrowId(string css) => css switch
    {
        "limit" => "flow-limit-arrow",
        "active-edge" => "flow-active-arrow",
        _ => "flow-arrow"
    };

    private string EdgeFocus(int index)
    {
        if (EdgeIndex < 0) return "";
        return index == EdgeIndex ? "edge-selected" : "edge-dimmed";
    }

    private (int X, int Y) DisplayPosition(FlowVertex vertex)
    {
        if (_preview is { } preview && vertex.Id == preview.Id)
            return (preview.Point.X, preview.Point.Y);
        return vertex.Id == VertexId ? (PreviewX, PreviewY) : (vertex.X, vertex.Y);
    }

    private sealed record EdgeLine(double X1, double Y1, double X2, double Y2);
    private sealed record EdgeLabel(int EdgeIndex, double X, double Y, double Width, string Text,
        double AnchorX, double AnchorY);

    private EdgeLine EdgePoints(FlowEdge edge)
    {
        var a = DisplayPosition(Network.Vertices.First(v => v.Id == edge.From));
        var b = DisplayPosition(Network.Vertices.First(v => v.Id == edge.To));
        var distance = Math.Max(1, Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2)));
        var dx = (b.X - a.X) / distance;
        var dy = (b.Y - a.Y) / distance;
        var offset = Network.Edges.Any(e => e.From == edge.To && e.To == edge.From) ? 11 : 0;
        var inset = Math.Min(Math.Sqrt(26 * 26 - offset * offset), distance / 2);
        return new(a.X + dx * inset - dy * offset, a.Y + dy * inset + dx * offset,
            b.X - dx * inset - dy * offset, b.Y - dy * inset + dx * offset);
    }

    private List<EdgeLabel> PlaceLabels(EdgeLine[] lines)
    {
        var labels = new List<EdgeLabel>();
        var vertices = Network.Vertices.Select(DisplayPosition).ToList();
        if (ShowVertexPreview) vertices.Add((PreviewX, PreviewY));
        double[] positions = [.5, .35, .65, .25, .75];
        int[] offsets = [12, -12, 19, -19, 28, -28, 38, -38];

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var dx = line.X2 - line.X1;
            var dy = line.Y2 - line.Y1;
            var length = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
            var caption = $"{Current?.Flows[i] ?? 0} / {Network.Edges[i].Capacity}";
            var width = caption.Length * 6 + 8;
            EdgeLabel? best = null;
            var bestScore = int.MaxValue;

            // Ищем свободное место рядом со своим ребром.
            foreach (var offset in offsets)
            foreach (var t in positions)
            {
                var anchorX = line.X1 + dx * t;
                var anchorY = line.Y1 + dy * t;
                var x = Math.Clamp(anchorX - dy / length * offset, width / 2.0 + 2, GraphDocument.Width - width / 2.0 - 2);
                var y = Math.Clamp(anchorY + dx / length * offset, 9, GraphDocument.Height - 9);
                var score = 20 * labels.Count(label => Math.Abs(label.X - x) < (label.Width + width) / 2 + 3
                    && Math.Abs(label.Y - y) < 17);
                score += 12 * vertices.Count(v => Math.Abs(v.X - x) < width / 2.0 + 26 && Math.Abs(v.Y - y) < 33);
                score += lines.Count(other => TouchesLabel(other, x, y, width));
                if (score >= bestScore) continue;
                best = new EdgeLabel(i, x, y, width, caption, anchorX, anchorY);
                bestScore = score;
                if (score == 0) break;
            }
            labels.Add(best!);
        }
        return labels;
    }

    private static bool TouchesLabel(EdgeLine line, double x, double y, double width)
    {
        // Масштабируем оси по ширине и высоте подписи и ищем ближайшую точку отрезка.
        var halfWidth = width / 2 + 4;
        var ax = (line.X1 - x) / halfWidth;
        var ay = (line.Y1 - y) / 11;
        var dx = (line.X2 - line.X1) / halfWidth;
        var dy = (line.Y2 - line.Y1) / 11;
        var t = Math.Clamp(-(ax * dx + ay * dy) / Math.Max(.001, dx * dx + dy * dy), 0, 1);
        return Math.Pow(ax + t * dx, 2) + Math.Pow(ay + t * dy, 2) < 1;
    }
}
