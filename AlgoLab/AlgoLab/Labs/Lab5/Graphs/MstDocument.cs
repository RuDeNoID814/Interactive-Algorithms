using System.Text.Json;
using System.Text.Json.Serialization;

namespace AlgoLab.Labs.Lab5.Graphs;

/// <summary>
/// Файл сохранения задания 3: граф вместе с построенным остовным деревом.
/// Отдельный документ нужен, чтобы загрузка возвращала и граф, и уже найденный остов.
/// </summary>
public sealed class MstDocument
{
    [JsonRequired]
    public int Version { get; init; } = 1;

    [JsonRequired]
    public GraphDocument Graph { get; init; } = new();

    /// <summary>Номера рёбер, вошедших в остов.</summary>
    [JsonRequired]
    public int[] TreeEdges { get; init; } = [];

    [JsonRequired]
    public decimal TotalWeight { get; init; }

    [JsonRequired]
    public int StartVertex { get; init; }

    public string ToJson() => JsonSerializer.Serialize(this, MstFileContext.Default.MstDocument);

    public static async Task<MstDocument> ReadAsync(Stream stream)
    {
        var document = await JsonSerializer.DeserializeAsync(stream, MstFileContext.Default.MstDocument)
            ?? throw new InvalidDataException("Файл не содержит остовного дерева.");
        document.Validate();
        return document;
    }

    public void Validate()
    {
        if (Version != 1 || Graph is null || TreeEdges is null)
            throw new InvalidDataException("Ожидается файл версии 1 с графом и списком рёбер остова.");

        Graph.Validate();
        if (Graph.Vertices.Count == 0 || !Graph.Vertices.Any(vertex => vertex.Id == StartVertex))
            throw new InvalidDataException("В файле остова должна быть существующая стартовая вершина.");
        if (Graph.Edges.Any(edge => edge.Directed))
            throw new InvalidDataException("Для остовного дерева нужен неориентированный граф.");
        if (TreeEdges.Length != Graph.Vertices.Count - 1)
            throw new InvalidDataException("Готовый остов должен содержать на одно ребро меньше, чем вершин.");

        var edges = Graph.Edges.ToDictionary(edge => edge.Id);
        if (TreeEdges.Length != TreeEdges.Distinct().Count())
            throw new InvalidDataException("В остове повторяются рёбра.");

        var neighbors = Graph.Vertices.ToDictionary(vertex => vertex.Id, _ => new List<int>());
        decimal total = 0;
        foreach (int id in TreeEdges)
        {
            if (!edges.TryGetValue(id, out var edge))
                throw new InvalidDataException($"Ребро {id} остова отсутствует в графе.");
            neighbors[edge.From].Add(edge.To);
            neighbors[edge.To].Add(edge.From);
            try { total += edge.Weight; }
            catch (OverflowException)
            {
                throw new InvalidDataException("Суммарный вес остова слишком велик.");
            }
        }

        var seen = new HashSet<int> { StartVertex };
        var queue = new Queue<int>();
        queue.Enqueue(StartVertex);
        while (queue.TryDequeue(out int vertex))
            foreach (int neighbor in neighbors[vertex])
                if (seen.Add(neighbor)) queue.Enqueue(neighbor);

        // Связность вместе с n−1 рёбрами исключает циклы и петли.
        if (seen.Count != Graph.Vertices.Count)
            throw new InvalidDataException("Рёбра остова должны соединять все вершины без циклов.");
        if (total != TotalWeight)
            throw new InvalidDataException("Указанный вес остова не совпадает с суммой весов его рёбер.");
        try
        {
            if (MstTraversal.Walk(Graph, StartVertex).Last().TotalWeight != total)
                throw new InvalidDataException("Загруженное дерево не является минимальным остовом этого графа.");
        }
        catch (InvalidOperationException error)
        {
            throw new InvalidDataException(error.Message, error);
        }
    }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true)]
[JsonSerializable(typeof(MstDocument))]
internal sealed partial class MstFileContext : JsonSerializerContext;
