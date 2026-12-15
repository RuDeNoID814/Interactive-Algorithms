using System.Globalization;

namespace AlgoLab.Labs.Lab5.Graphs;

public sealed record MstStep(
    string Message,
    int[] TreeVertices,
    int[] TreeEdges,
    int[] CandidateEdges,
    int? AddedVertex,
    int? AddedEdge,
    GraphWeight TotalWeight,
    bool Finished = false,
    bool Complete = false);

public static class MstTraversal
{
    public static IEnumerable<MstStep> Walk(GraphDocument graph, int start, bool ignoreDirections = false)
    {
        if (!ignoreDirections && graph.Edges.Any(edge => edge.Directed))
            throw new InvalidOperationException("Для алгоритма Прима нужен неориентированный граф.");

        var search = new PrimSearch(graph, start);
        var candidates = new int[graph.Edges.Count];
        int candidateCount = search.FindCandidates(candidates, out int best);
        yield return Step($"Начинаем с вершины {search.Topology.Label(search.Start)}. В остове 1 вершина из {search.Topology.Count}.");

        while (search.VertexCount < search.Topology.Count && best >= 0)
        {
            var edge = graph.Edges[best];
            int added = search.Add(best);
            candidateCount = search.FindCandidates(candidates, out best);
            yield return Step(
                $"Выбираем ребро {search.Topology.Label(search.Topology.IndexOf(edge.From))}—{search.Topology.Label(search.Topology.IndexOf(edge.To))} " +
                $"весом {edge.Weight.ToString("G29", CultureInfo.InvariantCulture)}. Добавляем вершину {search.Topology.Label(added)}. " +
                $"Суммарный вес {search.TotalWeight}.", search.Topology.Id(added), edge.Id);
        }

        bool complete = search.VertexCount == search.Topology.Count;
        string message = complete
            ? $"Остовное дерево построено. Рёбер {search.VertexCount - 1}, суммарный вес {search.TotalWeight}."
            : $"Вершин в построенной части {search.VertexCount} из {search.Topology.Count}. Граф несвязный, остова нет.";
        yield return Step(message, finished: true, complete: complete);

        MstStep Step(string description, int? vertex = null, int? edge = null, bool finished = false, bool complete = false) =>
            new(description, search.TreeVertices[..search.VertexCount], search.TreeEdges[..(search.VertexCount - 1)],
                candidates[..candidateCount], vertex, edge, search.TotalWeight, finished, complete);
    }

    internal static GraphWeight? MinimumWeight(GraphDocument graph, int start)
    {
        var search = new PrimSearch(graph, start);
        while (search.VertexCount < search.Topology.Count)
        {
            search.FindCandidates(Span<int>.Empty, out int best);
            if (best < 0)
                return null;
            search.Add(best);
        }
        return search.TotalWeight;
    }

    // Прим использует неориентированную проекцию графа. Обе стороны ребра равноправны.
    private sealed class PrimSearch
    {
        private readonly IReadOnlyList<GraphEdge> _edges;
        private readonly bool[] _included;
        private readonly int[] _from;
        private readonly int[] _to;

        public PrimSearch(GraphDocument graph, int start)
        {
            Topology = new GraphTopology(graph);
            Start = Topology.IndexOf(start);
            if (Start < 0)
                throw new ArgumentOutOfRangeException(nameof(start), "Стартовая вершина отсутствует в графе.");

            _edges = graph.Edges;
            _from = new int[_edges.Count];
            _to = new int[_edges.Count];
            for (int i = 0; i < _edges.Count; i++)
            {
                _from[i] = Topology.IndexOf(_edges[i].From);
                _to[i] = Topology.IndexOf(_edges[i].To);
            }

            _included = new bool[Topology.Count];
            _included[Start] = true;
            TreeVertices = new int[Topology.Count];
            TreeVertices[0] = start;
            TreeEdges = new int[Topology.Count - 1];
        }

        public GraphTopology Topology { get; }
        public int Start { get; }
        public int[] TreeVertices { get; }
        public int[] TreeEdges { get; }
        public int VertexCount { get; private set; } = 1;
        public GraphWeight TotalWeight { get; private set; }

        public int FindCandidates(Span<int> candidates, out int best)
        {
            best = -1;
            int count = 0;
            for (int i = 0; i < _edges.Count; i++)
            {
                if (_included[_from[i]] == _included[_to[i]])
                    continue;

                var edge = _edges[i];
                if (!candidates.IsEmpty)
                    candidates[count++] = edge.Id;
                if (best < 0 || edge.Weight < _edges[best].Weight ||
                    (edge.Weight == _edges[best].Weight && edge.Id < _edges[best].Id))
                    best = i;
            }
            return count;
        }

        public int Add(int edgeIndex)
        {
            int added = _included[_from[edgeIndex]] ? _to[edgeIndex] : _from[edgeIndex];
            _included[added] = true;
            var edge = _edges[edgeIndex];
            TreeEdges[VertexCount - 1] = edge.Id;
            TreeVertices[VertexCount++] = Topology.Id(added);
            TotalWeight += edge.Weight;
            return added;
        }
    }
}
