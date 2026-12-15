namespace AlgoLab.Labs.Lab5.Graphs;

/// <summary>Индексы вершин в алгоритмах совпадают с их порядком в документе.</summary>
internal sealed class GraphTopology
{
    internal readonly record struct Arc(int To, GraphEdge Edge);

    private readonly GraphDocument _graph;
    private readonly int[] _sortedIds;
    private readonly int[] _indices;

    public GraphTopology(GraphDocument graph)
    {
        _graph = graph;
        _sortedIds = new int[Count];
        _indices = new int[Count];
        for (int i = 0; i < Count; i++)
        {
            _sortedIds[i] = graph.Vertices[i].Id;
            _indices[i] = i;
        }
        Array.Sort(_sortedIds, _indices);
    }

    public int Count => _graph.Vertices.Count;
    public int Id(int index) => _graph.Vertices[index].Id;
    public string Label(int index) => _graph.Vertices[index].Label;

    public int IndexOf(int id)
    {
        int position = Array.BinarySearch(_sortedIds, id);
        return position < 0 ? -1 : _indices[position];
    }

    public Arc[][] Adjacency()
    {
        var counts = new int[Count];
        foreach (var edge in _graph.Edges)
        {
            counts[IndexOf(edge.From)]++;
            if (!edge.Directed && edge.From != edge.To)
                counts[IndexOf(edge.To)]++;
        }

        var arcs = new Arc[Count][];
        for (int i = 0; i < Count; i++)
            arcs[i] = new Arc[counts[i]];
        Array.Clear(counts);
        foreach (var edge in _graph.Edges)
        {
            int from = IndexOf(edge.From);
            int to = IndexOf(edge.To);
            arcs[from][counts[from]++] = new Arc(to, edge);
            if (!edge.Directed && from != to)
                arcs[to][counts[to]++] = new Arc(from, edge);
        }

        foreach (var neighbors in arcs)
            Array.Sort(neighbors, static (left, right) => left.To.CompareTo(right.To));
        return arcs;
    }
}
