using AlgoLab.Labs.Lab3.Queue;
using AlgoLab.Labs.Lab3.Stack;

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
        var topology = new GraphTopology(graph);
        int root = topology.IndexOf(start);
        if (root < 0)
            throw new ArgumentOutOfRangeException(nameof(start));

        var neighbors = topology.Adjacency();
        var seen = new bool[topology.Count];
        var order = new int[topology.Count];
        int count = 0;
        seen[root] = true;

        var steps = kind switch
        {
            TraversalKind.BreadthFirst => BreadthFirst(),
            TraversalKind.DepthFirst => DepthFirst(),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        foreach (var step in steps)
            yield return step;

        TraversalStep Step(string message, int? vertex, int? edge, int[] frontier, bool finished = false) =>
            new(message, vertex is int index ? topology.Id(index) : null, edge, order[..count], frontier, finished);

        IEnumerable<TraversalStep> BreadthFirst()
        {
            var queue = new LinkedQueue<int>();
            queue.Enqueue(root);
            yield return Step($"Добавляем стартовую вершину {topology.Label(root)} в очередь.", root, null, Snapshot());

            while (queue.TryDequeue(out int current))
            {
                order[count++] = topology.Id(current);
                yield return Step($"Берём {topology.Label(current)} из начала очереди и посещаем её.", current, null, Snapshot());
                foreach (var arc in neighbors[current])
                {
                    string transition = $"{topology.Label(current)} → {topology.Label(arc.To)}.";
                    if (seen[arc.To])
                    {
                        yield return Step($"{transition} Сосед уже обнаружен, пропускаем.", current, arc.Edge.Id, Snapshot());
                        continue;
                    }

                    seen[arc.To] = true;
                    queue.Enqueue(arc.To);
                    yield return Step($"{transition} Добавляем нового соседа в конец очереди.", current, arc.Edge.Id, Snapshot());
                }
            }

            yield return Step("Очередь пуста. Обход завершён.", null, null, [], finished: true);

            int[] Snapshot()
            {
                var frontier = new int[queue.Count];
                int index = 0;
                foreach (int vertex in queue)
                    frontier[index++] = topology.Id(vertex);
                return frontier;
            }
        }

        IEnumerable<TraversalStep> DepthFirst()
        {
            var stack = new MyStack<Frame>();
            stack.Push(new Frame(root, 0));
            order[count++] = topology.Id(root);
            yield return Step($"Кладём стартовую вершину {topology.Label(root)} в стек и посещаем её.", root, null, Snapshot());

            while (!stack.IsEmpty())
            {
                var frame = stack.Pop();
                var arcs = neighbors[frame.Vertex];
                if (frame.Next == arcs.Length)
                {
                    yield return Step($"У вершины {topology.Label(frame.Vertex)} нет непросмотренных соседей. Снимаем её со стека.",
                        frame.Vertex, null, Snapshot());
                    continue;
                }

                stack.Push(frame with { Next = frame.Next + 1 });
                var arc = arcs[frame.Next];
                string transition = $"{topology.Label(frame.Vertex)} → {topology.Label(arc.To)}.";
                if (seen[arc.To])
                {
                    yield return Step($"{transition} Сосед уже посещён, пропускаем.", frame.Vertex, arc.Edge.Id, Snapshot());
                    continue;
                }

                seen[arc.To] = true;
                stack.Push(new Frame(arc.To, 0));
                order[count++] = topology.Id(arc.To);
                yield return Step($"{transition} Кладём соседа в стек и посещаем его.", arc.To, arc.Edge.Id, Snapshot());
            }

            yield return Step("Стек пуст. Обход завершён.", null, null, [], finished: true);

            int[] Snapshot()
            {
                var frontier = new int[stack.Count];
                int index = frontier.Length;
                foreach (var frame in stack.TopValues(frontier.Length))
                    frontier[--index] = topology.Id(frame.Vertex);
                return frontier;
            }
        }
    }

    private readonly record struct Frame(int Vertex, int Next);
}
