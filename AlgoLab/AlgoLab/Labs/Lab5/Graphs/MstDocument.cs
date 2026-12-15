using System.Text.Json;
using System.Text.Json.Serialization;

namespace AlgoLab.Labs.Lab5.Graphs;

public sealed class MstDocument
{
    [JsonRequired]
    public int Version { get; init; } = 1;

    [JsonRequired]
    public GraphDocument Graph { get; init; } = new();

    [JsonRequired]
    public int[] TreeEdges { get; init; } = [];

    [JsonRequired]
    public GraphWeight TotalWeight { get; init; }

    [JsonRequired]
    public int StartVertex { get; init; }

    public string ToJson() => JsonSerializer.Serialize(this, MstFileContext.Default.MstDocument);

    public static async Task<MstDocument> ReadAsync(Stream stream)
    {
        var document = await JsonSerializer.DeserializeAsync(stream, MstFileContext.Default.MstDocument)
            ?? throw new InvalidDataException("Файл не содержит остовного дерева.");
        if (document.Version != 1 || document.Graph is null || document.TreeEdges is null)
            throw new InvalidDataException("Ожидается файл версии 1 с графом и списком рёбер остова.");

        var graph = document.Graph;
        graph.Validate();
        var topology = new GraphTopology(graph);
        if (topology.IndexOf(document.StartVertex) < 0)
            throw new InvalidDataException("Стартовая вершина остова отсутствует в графе.");
        if (document.TreeEdges.Length != topology.Count - 1)
            throw new InvalidDataException("В остове должно быть на одно ребро меньше, чем вершин.");

        var edges = graph.Edges.ToDictionary(edge => edge.Id);
        var parent = new int[topology.Count];
        var rank = new int[topology.Count];
        for (int i = 0; i < parent.Length; i++)
            parent[i] = i;

        GraphWeight total = default;
        foreach (int id in document.TreeEdges)
        {
            if (!edges.TryGetValue(id, out var edge))
                throw new InvalidDataException($"Ребро {id} остова отсутствует в графе.");

            int from = Find(topology.IndexOf(edge.From));
            int to = Find(topology.IndexOf(edge.To));
            if (from == to)
                throw new InvalidDataException("В остове обнаружен цикл или повторяющееся ребро.");

            if (rank[from] < rank[to])
                parent[from] = to;
            else
            {
                parent[to] = from;
                if (rank[from] == rank[to])
                    rank[from]++;
            }
            total += edge.Weight;
        }

        if (total != document.TotalWeight)
            throw new InvalidDataException("Суммарный вес остова не совпадает с весами его рёбер.");
        if (total != MstTraversal.MinimumWeight(graph, document.StartVertex))
            throw new InvalidDataException("Файл содержит остовное дерево, но его вес не минимален.");
        return document;

        int Find(int vertex)
        {
            while (parent[vertex] != vertex)
            {
                parent[vertex] = parent[parent[vertex]];
                vertex = parent[vertex];
            }
            return vertex;
        }
    }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true)]
[JsonSerializable(typeof(MstDocument))]
internal sealed partial class MstFileContext : JsonSerializerContext;
