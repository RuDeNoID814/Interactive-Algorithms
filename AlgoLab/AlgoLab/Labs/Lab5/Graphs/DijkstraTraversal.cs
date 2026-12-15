using System.Globalization;

namespace AlgoLab.Labs.Lab5.Graphs;

public sealed record VertexDistance(int Vertex, GraphWeight? Distance);

public sealed record DijkstraStep(
    string Message,
    int? Current,
    VertexDistance[] Distances,
    int[] Settled,
    int? RelaxedVertex,
    int? RelaxedEdge,
    int[] Path,
    int[] PathEdges,
    bool Finished = false);

public static class DijkstraTraversal
{
    public static IEnumerable<DijkstraStep> Walk(GraphDocument graph, int start, int target)
    {
        var topology = new GraphTopology(graph);
        int root = topology.IndexOf(start);
        int finish = topology.IndexOf(target);
        if (root < 0 || finish < 0)
            throw new ArgumentException("Обе выбранные вершины должны быть в графе.");

        foreach (var edge in graph.Edges)
            if (edge.Weight < 0)
                throw new InvalidOperationException("Дейкстра работает только с неотрицательными весами.");

        var neighbors = topology.Adjacency();
        var distance = new GraphWeight?[topology.Count];
        var previous = new int[topology.Count];
        Array.Fill(previous, -1);
        var previousEdge = new int[topology.Count];
        var settled = new bool[topology.Count];
        var order = new int[topology.Count];
        int settledCount = 0;
        distance[root] = default(GraphWeight);
        yield return Step($"Стартовой вершине {topology.Label(root)} ставим метку 0. Остальные метки равны ∞.");

        while (true)
        {
            int current = -1;
            GraphWeight best = default;
            for (int i = 0; i < topology.Count; i++)
            {
                if (!settled[i] && distance[i] is { } value && (current < 0 || value.CompareTo(best) < 0))
                {
                    best = value;
                    current = i;
                }
            }

            if (current < 0)
                break;

            settled[current] = true;
            order[settledCount++] = topology.Id(current);
            yield return Step($"Выбираем необработанную вершину {topology.Label(current)} с наименьшей меткой {best}.", current);
            if (current == finish)
                break;

            foreach (var arc in neighbors[current])
            {
                if (settled[arc.To])
                    continue;

                GraphWeight candidate = best + arc.Edge.Weight;
                string edgeWeight = arc.Edge.Weight.ToString("G29", CultureInfo.InvariantCulture);
                string calculation = $"{topology.Label(current)} → {topology.Label(arc.To)}. {best} + {edgeWeight} = {candidate}.";
                if (distance[arc.To] is { } known && candidate.CompareTo(known) >= 0)
                {
                    yield return Step($"{calculation} Сохраняем прежнюю метку {known}.", current, arc.To, arc.Edge.Id);
                    continue;
                }

                distance[arc.To] = candidate;
                previous[arc.To] = current;
                previousEdge[arc.To] = arc.Edge.Id;
                yield return Step($"{calculation} Обновляем метку вершины {topology.Label(arc.To)}.", current, arc.To, arc.Edge.Id);
            }
        }

        if (distance[finish] is not { } total)
        {
            yield return Step($"Вершина {topology.Label(finish)} недостижима из {topology.Label(root)}.", finished: true);
            yield break;
        }

        int length = 1;
        for (int vertex = finish; previous[vertex] >= 0; vertex = previous[vertex])
            length++;
        var path = new int[length];
        var pathEdges = new int[length - 1];
        var labels = new string[length];
        int cursor = finish;
        for (int i = length - 1; i >= 0; i--)
        {
            path[i] = topology.Id(cursor);
            labels[i] = topology.Label(cursor);
            if (i > 0)
                pathEdges[i - 1] = previousEdge[cursor];
            cursor = previous[cursor];
        }
        yield return Step($"Кратчайший путь {string.Join(" → ", labels)}. Длина пути {total}.", path: path,
            pathEdges: pathEdges, finished: true);

        DijkstraStep Step(string message, int? vertex = null, int? relaxed = null, int? edge = null,
            int[]? path = null, int[]? pathEdges = null, bool finished = false)
        {
            var rows = new VertexDistance[topology.Count];
            for (int i = 0; i < rows.Length; i++)
                rows[i] = new VertexDistance(topology.Id(i), distance[i]);
            return new(message, vertex is int from ? topology.Id(from) : null, rows, order[..settledCount],
                relaxed is int to ? topology.Id(to) : null, edge, path ?? [], pathEdges ?? [], finished);
        }
    }
}
