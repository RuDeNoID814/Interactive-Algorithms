using System.Globalization;

namespace AlgoLab.Labs.Lab5.Graphs;

/// <summary>Метка вершины: <c>null</c> означает «бесконечно далеко».</summary>
public sealed record VertexDistance(int Vertex, decimal? Distance);

/// <summary>Один шаг алгоритма Дейкстры.</summary>
public sealed record DijkstraStep(
    string Message,
    int? Current,
    IReadOnlyList<VertexDistance> Distances,
    int[] Settled,
    int? RelaxedVertex,
    int? RelaxedEdge,
    int[] Path,
    bool Finished = false);

/// <summary>
/// Алгоритм Дейкстры, разложенный на шаги. Вершина с минимальной меткой выбирается
/// линейным перебором — без готовых очередей с приоритетом, чтобы был виден сам алгоритм.
/// Работает только с неотрицательными весами: для отрицательных нужен Беллман — Форд.
/// </summary>
public static class DijkstraTraversal
{
    public static IEnumerable<DijkstraStep> Walk(GraphDocument graph, int start, int target)
    {
        var labels = graph.Vertices.ToDictionary(vertex => vertex.Id, vertex => vertex.Label);
        if (!labels.ContainsKey(start))
            throw new ArgumentOutOfRangeException(nameof(start), "Стартовая вершина отсутствует в графе.");
        if (!labels.ContainsKey(target))
            throw new ArgumentOutOfRangeException(nameof(target), "Конечная вершина отсутствует в графе.");
        if (graph.Edges.Any(edge => edge.Weight < 0))
            throw new InvalidOperationException("Дейкстра работает только с неотрицательными весами.");

        var ids = graph.Vertices.Select(vertex => vertex.Id).ToArray();
        var index = new Dictionary<int, int>(ids.Length);
        for (int i = 0; i < ids.Length; i++)
            index[ids[i]] = i;

        var distance = new decimal?[ids.Length];
        var previous = new int?[ids.Length];
        var settled = new bool[ids.Length];
        var order = new List<int>();
        distance[index[start]] = 0;

        yield return Step(
            $"Стартовой вершине {labels[start]} ставим метку 0. Остальные вершины пока недостижимы (∞).",
            null, null, null);

        while (true)
        {
            int current = -1;
            decimal best = decimal.MaxValue;
            for (int i = 0; i < ids.Length; i++)
            {
                if (settled[i] || distance[i] is not decimal value)
                    continue;
                if (current < 0 || value < best)
                {
                    best = value;
                    current = i;
                }
            }

            if (current < 0)
                break;

            settled[current] = true;
            order.Add(ids[current]);

            yield return Step(
                $"Выбираем среди необработанных вершину с минимальной меткой — {labels[ids[current]]} ({Format(best)}). "
                + "Отмечаем её обработанной.",
                ids[current], null, null);

            if (ids[current] == target)
                break;

            foreach (var edge in graph.Edges)
            {
                int neighbor;
                if (edge.From == ids[current])
                    neighbor = edge.To;
                else if (!edge.Directed && edge.To == ids[current])
                    neighbor = edge.From;
                else
                    continue;

                int targetIndex = index[neighbor];
                if (settled[targetIndex])
                    continue;

                // Переполнение не должно мешать найти другой, более короткий путь.
                if (best > decimal.MaxValue - edge.Weight)
                {
                    yield return Step(
                        $"Переход {labels[ids[current]]} → {labels[neighbor]} даёт слишком большую длину. Проверяем другие пути.",
                        ids[current], neighbor, edge.Id);
                    continue;
                }
                decimal candidate = best + edge.Weight;
                if (distance[targetIndex] is decimal known && candidate >= known)
                {
                    yield return Step(
                        $"{labels[ids[current]]} → {labels[neighbor]}: {Format(best)} + {Format(edge.Weight)} = {Format(candidate)}, "
                        + $"а метка уже {Format(known)} — оставляем без изменений.",
                        ids[current], neighbor, edge.Id);
                    continue;
                }

                string before = distance[targetIndex] is decimal old ? Format(old) : "∞";
                distance[targetIndex] = candidate;
                previous[targetIndex] = ids[current];
                yield return Step(
                    $"{labels[ids[current]]} → {labels[neighbor]}: {Format(best)} + {Format(edge.Weight)} = {Format(candidate)} "
                    + $"меньше {before}. Обновляем метку {labels[neighbor]} = {Format(candidate)}.",
                    ids[current], neighbor, edge.Id);
            }
        }

        if (distance[index[target]] is not decimal total)
        {
            if (GraphTraversal.Walk(graph, start, TraversalKind.BreadthFirst).Last().Order.Contains(target))
                throw new InvalidOperationException("Путь существует, но его длина не помещается в числовой диапазон. Уменьшите веса рёбер.");
            yield return Step(
                $"Вершина {labels[target]} недостижима из {labels[start]} — пути нет.",
                null, null, null, [], Finished: true);
            yield break;
        }

        var path = new List<int>();
        int? cursor = target;
        while (cursor is int id)
        {
            path.Add(id);
            cursor = previous[index[id]];
        }
        path.Reverse();

        yield return Step(
            $"Кратчайший путь {labels[start]} → {labels[target]}: {string.Join(" → ", path.Select(id => labels[id]))}. "
            + $"Длина пути {Format(total)}.",
            null, null, null, path.ToArray(), Finished: true);

        DijkstraStep Step(
            string message, int? current, int? relaxed, int? edge,
            int[]? path = null, bool Finished = false) =>
            new(message, current, Distances(), order.ToArray(), relaxed, edge, path ?? [], Finished);

        IReadOnlyList<VertexDistance> Distances()
        {
            var rows = new VertexDistance[ids.Length];
            for (int i = 0; i < ids.Length; i++)
                rows[i] = new VertexDistance(ids[i], distance[i]);
            return rows;
        }
    }

    private static string Format(decimal value) => value.ToString("G29", CultureInfo.InvariantCulture);
}
