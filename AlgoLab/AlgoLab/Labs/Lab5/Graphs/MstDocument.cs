using System.Text.Json;
using System.Text.Json.Serialization;

namespace AlgoLab.Labs.Lab5.Graphs;

/// <summary>
/// Файл сохранения задания 3: граф вместе с построенным остовным деревом.
/// Отдельный документ нужен, чтобы загрузка возвращала и граф, и уже найденный остов.
/// </summary>
public sealed class MstDocument
{
    public int Version { get; init; } = 1;

    public GraphDocument Graph { get; init; } = new();

    /// <summary>Номера рёбер, вошедших в остов.</summary>
    public int[] TreeEdges { get; init; } = [];

    public decimal TotalWeight { get; init; }

    public int StartVertex { get; init; }

    public string ToJson() => JsonSerializer.Serialize(this, MstFileContext.Default.MstDocument);

    public static async Task<MstDocument> ReadAsync(Stream stream)
    {
        var document = await JsonSerializer.DeserializeAsync(stream, MstFileContext.Default.MstDocument)
            ?? throw new InvalidDataException("Файл не содержит остовного дерева.");

        if (document.Version != 1 || document.Graph is null || document.TreeEdges is null)
            throw new InvalidDataException("Ожидается файл версии 1 с графом и списком рёбер остова.");

        var edges = document.Graph.Edges.ToDictionary(edge => edge.Id);
        if (document.TreeEdges.Length != document.TreeEdges.Distinct().Count())
            throw new InvalidDataException("В остове повторяются рёбра.");

        foreach (int id in document.TreeEdges)
        {
            if (!edges.ContainsKey(id))
                throw new InvalidDataException($"Ребро {id} остова отсутствует в графе.");
        }

        if (document.TreeEdges.Length > document.Graph.Vertices.Count)
            throw new InvalidDataException("В остове больше рёбер, чем вершин в графе.");

        return document;
    }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true)]
[JsonSerializable(typeof(MstDocument))]
internal sealed partial class MstFileContext : JsonSerializerContext;
