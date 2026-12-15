using System.Text.Json;
using System.Text.Json.Serialization;

namespace AlgoLab.Labs.Lab5.Graphs;

public readonly record struct GraphPoint(int X, int Y);

public sealed record GraphVertex(int Id, string Label, int X, int Y);

public sealed record GraphEdge(int Id, int From, int To, decimal Weight, bool Directed);

/// <summary>Общий формат редактора и алгоритмов пятой лабораторной.</summary>
public sealed class GraphDocument
{
    public const int Width = 640;
    public const int Height = 400;
    public const int Padding = 36;

    public static GraphPoint ClampPoint(int x, int y) => new(
        Math.Clamp(x, Padding, Width - Padding),
        Math.Clamp(y, Padding, Height - Padding));

    public static int DistanceSquared(int x, int y, GraphPoint point)
    {
        int dx = x - point.X;
        int dy = y - point.Y;
        return dx * dx + dy * dy;
    }

    [JsonRequired]
    public int Version { get; init; } = 1;

    [JsonRequired]
    public IReadOnlyList<GraphVertex> Vertices { get; init; } = [];

    [JsonRequired]
    public IReadOnlyList<GraphEdge> Edges { get; init; } = [];

    public string ToJson() => JsonSerializer.Serialize(this, GraphFileContext.Default.GraphDocument);

    public static async Task<GraphDocument> ReadAsync(Stream stream)
    {
        var graph = await JsonSerializer.DeserializeAsync(stream, GraphFileContext.Default.GraphDocument)
            ?? throw new InvalidDataException("Файл не содержит граф.");

        graph.Validate();
        return graph;
    }

    public void Validate()
    {
        if (Version != 1 || Vertices is null || Edges is null)
            throw new InvalidDataException("Ожидается граф версии 1 со списками вершин и рёбер.");

        var vertexIds = new HashSet<int>();
        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var vertex in Vertices)
        {
            if (vertex is null || vertex.Id <= 0 || !vertexIds.Add(vertex.Id) ||
                !IsValidLabel(vertex.Label) || !labels.Add(vertex.Label.Trim()) ||
                vertex.X is < Padding or > Width - Padding ||
                vertex.Y is < Padding or > Height - Padding)
                throw new InvalidDataException("Проверьте номера, имена и координаты вершин.");
        }

        var edgeIds = new HashSet<int>();
        var arcs = new HashSet<(int From, int To)>();
        foreach (var edge in Edges)
        {
            if (edge is null || edge.Id <= 0 || !edgeIds.Add(edge.Id) ||
                !vertexIds.Contains(edge.From) || !vertexIds.Contains(edge.To) ||
                !arcs.Add((edge.From, edge.To)) ||
                (!edge.Directed && edge.From != edge.To && !arcs.Add((edge.To, edge.From))))
                throw new InvalidDataException("Проверьте, что рёбра ссылаются на существующие вершины и не дублируют связи.");
        }
    }

    public static bool IsValidLabel(string? label) =>
        !string.IsNullOrWhiteSpace(label) && label.Trim().Length <= 12 && !label.Any(char.IsControl);

    public static bool Conflicts(GraphEdge first, GraphEdge second) =>
        first.From == second.From && first.To == second.To ||
        (!first.Directed || !second.Directed) && first.From == second.To && first.To == second.From;

    public static GraphDocument UndirectedExample()
    {
        var example = Example();
        return new GraphDocument
        {
            Vertices = example.Vertices,
            Edges = example.Edges.Select(edge => edge with { Directed = false }).ToArray()
        };
    }

    public static GraphDocument Example() => new()
    {
        Vertices =
        [
            new(1, "A", 95, 190),
            new(2, "B", 245, 100),
            new(3, "C", 245, 285),
            new(4, "D", 415, 100),
            new(5, "E", 415, 285),
            new(6, "F", 548, 190)
        ],
        Edges =
        [
            new(1, 1, 2, 4, false),
            new(2, 1, 3, 0, true),
            new(3, 2, 4, 2, true),
            new(4, 2, 5, 6, false),
            new(5, 3, 5, 3, false),
            new(6, 4, 6, 1, false),
            new(7, 5, 6, 5, true)
        ]
    };
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true)]
[JsonSerializable(typeof(GraphDocument))]
internal sealed partial class GraphFileContext : JsonSerializerContext;
