namespace AlgoLab.Labs.Lab5.Graphs;

public enum TraversalKind
{
    BreadthFirst,
    DepthFirst
}

public sealed record TraversalStep(
    string Message, int? Vertex, int? Edge, int[] Order, int[] Frontier, bool Finished = false);

public static class GraphTraversal
{
    public static IEnumerable<TraversalStep> Walk(GraphDocument graph, int start, TraversalKind kind)
    {
        var labels = graph.Vertices.ToDictionary(vertex => vertex.Id, vertex => vertex.Label);
        if (!labels.ContainsKey(start))
            throw new ArgumentOutOfRangeException(nameof(start));

        var vertexOrder = graph.Vertices.Select((vertex, index) => (vertex.Id, index))
            .ToDictionary(item => item.Id, item => item.index);
        var neighbors = graph.Vertices.ToDictionary(vertex => vertex.Id, _ => new List<Arc>());
        foreach (var edge in graph.Edges)
        {
            neighbors[edge.From].Add(new Arc(edge.To, edge.Id));
            if (!edge.Directed && edge.From != edge.To)
                neighbors[edge.To].Add(new Arc(edge.From, edge.Id));
        }
        foreach (var arcs in neighbors.Values)
            arcs.Sort((left, right) => vertexOrder[left.To].CompareTo(vertexOrder[right.To]));

        var seen = new HashSet<int> { start };
        var order = new List<int>();
        var steps = kind switch
        {
            TraversalKind.BreadthFirst => BreadthFirst(),
            TraversalKind.DepthFirst => DepthFirst(),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        foreach (var step in steps)
            yield return step;

        IEnumerable<TraversalStep> BreadthFirst()
        {
            var queue = new Queue<int>();
            queue.Enqueue(start);
            yield return Step($"Добавляем стартовую вершину {labels[start]} в очередь.", start);

            while (queue.TryDequeue(out var vertex))
            {
                order.Add(vertex);
                yield return Step($"Берём {labels[vertex]} из начала очереди и посещаем её.", vertex);
                foreach (var arc in neighbors[vertex])
                {
                    if (seen.Add(arc.To))
                    {
                        // Помечаем вершину при добавлении, чтобы очередь не содержала повторов.
                        queue.Enqueue(arc.To);
                        yield return Step($"{labels[vertex]} → {labels[arc.To]}. Добавляем нового соседа в конец очереди.", vertex, arc.Edge);
                    }
                    else
                    {
                        yield return Step($"{labels[vertex]} → {labels[arc.To]}. Сосед уже обнаружен, пропускаем.", vertex, arc.Edge);
                    }
                }
            }

            yield return Step(FinishMessage("Очередь пуста."), finished: true);

            TraversalStep Step(string message, int? vertex = null, int? edge = null, bool finished = false) =>
                new(message, vertex, edge, order.ToArray(), queue.ToArray(), finished);
        }

        IEnumerable<TraversalStep> DepthFirst()
        {
            var stack = new Stack<Frame>();
            stack.Push(new Frame(start, 0));
            order.Add(start);
            yield return Step($"Посещаем стартовую вершину {labels[start]} и кладём её в стек.", start);

            while (stack.TryPop(out var frame))
            {
                var vertex = frame.Vertex;
                var arcs = neighbors[vertex];
                if (frame.Next == arcs.Count)
                {
                    yield return Step($"У {labels[vertex]} больше нет непроверенных соседей. Снимаем вершину со стека.", vertex);
                    continue;
                }

                // Сохраняем позицию в списке соседей, чтобы продолжить после возврата.
                stack.Push(frame with { Next = frame.Next + 1 });
                var arc = arcs[frame.Next];
                if (seen.Add(arc.To))
                {
                    stack.Push(new Frame(arc.To, 0));
                    order.Add(arc.To);
                    yield return Step($"{labels[vertex]} → {labels[arc.To]}. Посещаем соседа и идём глубже.", arc.To, arc.Edge);
                }
                else
                {
                    yield return Step($"{labels[vertex]} → {labels[arc.To]}. Сосед уже посещён, пропускаем.", vertex, arc.Edge);
                }
            }

            yield return Step(FinishMessage("Стек пуст."), finished: true);

            TraversalStep Step(string message, int? vertex = null, int? edge = null, bool finished = false) =>
                new(message, vertex, edge, order.ToArray(), stack.Reverse().Select(frame => frame.Vertex).ToArray(), finished);
        }

        string FinishMessage(string message) =>
            $"{message} Обход завершён. Посещено {order.Count} из {labels.Count} вершин.";
    }

    private readonly record struct Arc(int To, int Edge);
    private readonly record struct Frame(int Vertex, int Next);
}
