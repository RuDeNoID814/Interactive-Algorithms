using System.Globalization;

namespace AlgoLab.Labs.Lab5.Graphs;

/// <summary>Один шаг построения минимального остовного дерева.</summary>
public sealed record MstStep(
    string Message,
    int[] TreeVertices,
    int[] TreeEdges,
    int[] CandidateEdges,
    int? AddedVertex,
    int? AddedEdge,
    decimal TotalWeight,
    bool Finished = false);

/// <summary>
/// Алгоритм Прима, разложенный на шаги для пошаговой демонстрации.
/// Дерево растёт из одной вершины: на каждом шаге берётся минимальное ребро,
/// соединяющее построенную часть с новой вершиной неориентированного графа.
/// </summary>
public static class MstTraversal
{
    public static IEnumerable<MstStep> Walk(GraphDocument graph, int start)
    {
        graph.Validate();
        if (graph.Edges.Any(edge => edge.Directed))
            throw new InvalidOperationException("Прим работает с неориентированным графом. Уберите направления рёбер или загрузите пример для Прима.");
        var labels = graph.Vertices.ToDictionary(vertex => vertex.Id, vertex => vertex.Label);
        if (!labels.ContainsKey(start))
            throw new ArgumentOutOfRangeException(nameof(start), "Стартовая вершина отсутствует в графе.");

        var tree = new List<int> { start };
        var treeEdges = new List<int>();
        var candidates = Candidates(graph.Edges, tree);
        decimal total = 0;

        yield return new MstStep(
            $"Начинаем с вершины {labels[start]}. В остове 1 вершина из {graph.Vertices.Count}. "
            + $"Кандидаты — рёбра из остова наружу: {Describe(candidates, graph, labels)}.",
            tree.ToArray(), [], candidates, null, null, total);

        while (tree.Count < graph.Vertices.Count)
        {
            // Линейный поиск минимума: так же, как на лекции — перебираем всех кандидатов.
            GraphEdge? best = null;
            foreach (int id in candidates)
            {
                var edge = graph.Edges.First(candidate => candidate.Id == id);
                if (best is null || edge.Weight < best.Weight || (edge.Weight == best.Weight && edge.Id < best.Id))
                    best = edge;
            }

            if (best is null)
            {
                int left = graph.Vertices.Count - tree.Count;
                yield return new MstStep(
                    $"Свободных вершин осталось {left}, но рёбер из остова к ним нет. "
                    + "Граф несвязный — остовного дерева не существует.",
                    tree.ToArray(), treeEdges.ToArray(), [], null, null, total, Finished: true);
                yield break;
            }

            int outside = tree.Contains(best.From) ? best.To : best.From;
            tree.Add(outside);
            treeEdges.Add(best.Id);
            try { total += best.Weight; }
            catch (OverflowException)
            {
                throw new InvalidOperationException("Суммарный вес остова слишком велик. Уменьшите значения весов.");
            }

            candidates = Candidates(graph.Edges, tree);
            yield return new MstStep(
                $"Минимальное ребро среди кандидатов — {labels[best.From]}—{labels[best.To]} весом {Format(best.Weight)}. "
                + $"Добавляем вершину {labels[outside]}. Вершин в остове: {tree.Count} из {graph.Vertices.Count}, "
                + $"суммарный вес: {Format(total)}.",
                tree.ToArray(), treeEdges.ToArray(), candidates, outside, best.Id, total);
        }

        yield return new MstStep(
            $"Остовное дерево построено: {treeEdges.Count} рёбер, суммарный вес {Format(total)}.",
            tree.ToArray(), treeEdges.ToArray(), [], null, null, total, Finished: true);
    }

    /// <summary>Рёбра, у которых один конец в остове, а другой — ещё нет.</summary>
    private static int[] Candidates(IReadOnlyList<GraphEdge> edges, List<int> tree)
    {
        var inTree = tree.ToHashSet();
        var result = new List<int>();
        foreach (var edge in edges)
        {
            if (inTree.Contains(edge.From) != inTree.Contains(edge.To))
                result.Add(edge.Id);
        }

        // Порядок как при выборе: сначала меньший вес, при равенстве — меньший номер ребра.
        result.Sort((left, right) =>
        {
            var a = edges.First(edge => edge.Id == left);
            var b = edges.First(edge => edge.Id == right);
            int byWeight = a.Weight.CompareTo(b.Weight);
            return byWeight != 0 ? byWeight : a.Id.CompareTo(b.Id);
        });
        return result.ToArray();
    }

    private static string Describe(int[] candidates, GraphDocument graph, Dictionary<int, string> labels)
    {
        if (candidates.Length == 0)
            return "кандидатов нет";

        var parts = new List<string>(candidates.Length);
        foreach (int id in candidates)
        {
            var edge = graph.Edges.First(candidate => candidate.Id == id);
            parts.Add($"{labels[edge.From]}—{labels[edge.To]} ({Format(edge.Weight)})");
        }
        return string.Join(", ", parts);
    }

    private static string Format(decimal value) => value.ToString("G29", CultureInfo.InvariantCulture);
}
