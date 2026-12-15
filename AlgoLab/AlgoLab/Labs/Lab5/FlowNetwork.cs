using AlgoLab.Labs.Lab3.Queue;
using AlgoLab.Labs.Lab5.Graphs;

namespace AlgoLab.Labs.Lab5;

public sealed record FlowVertex(int Id, string Name, int X, int Y);
public sealed record FlowEdge(int From, int To, int Capacity);

public sealed class FlowNetwork
{
    public List<FlowVertex> Vertices { get; set; } = [];
    public List<FlowEdge> Edges { get; set; } = [];
    public int Source { get; set; }
    public int Sink { get; set; }

    public bool IsValid() => IsValidGraph() && Exists(Source) && Exists(Sink) && Source != Sink;

    public bool IsValidGraph() =>
        Vertices is { Count: <= 24 } && Edges is { Count: <= 80 }
        && Vertices.All(v => v is not null && v.Id > 0
            && GraphDocument.IsValidLabel(v.Name)
            && v.X is >= GraphDocument.Padding and <= GraphDocument.Width - GraphDocument.Padding
            && v.Y is >= GraphDocument.Padding and <= GraphDocument.Height - GraphDocument.Padding)
        && Vertices.Select(v => v.Id).Distinct().Count() == Vertices.Count
        && Vertices.Select(v => v.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == Vertices.Count
        && Edges.All(e => e is not null && e.From != e.To && Exists(e.From) && Exists(e.To)
            && e.Capacity is >= 0 and <= 1_000_000)
        && Edges.Select(e => (e.From, e.To)).Distinct().Count() == Edges.Count;

    private bool Exists(int id) => Vertices.Any(vertex => vertex.Id == id);
    public string NameOf(int id) => Vertices.First(vertex => vertex.Id == id).Name;

    public static FlowNetwork Example() => new()
    {
        Vertices = [new(1, "S", 90, 200), new(2, "A", 320, 96),
            new(3, "B", 320, 305), new(4, "T", 550, 200)],
        Edges = [new(1, 2, 5), new(1, 3, 3), new(2, 3, 2), new(2, 4, 3), new(3, 4, 4)],
        Source = 1,
        Sink = 4
    };
}

public sealed record FlowArc(int EdgeIndex, int From, int To, bool Reverse, int Residual);
public sealed record FlowStep(string Description, int[] Flows, int Total,
    IReadOnlyList<FlowArc> Path, int Bottleneck = -1, bool Finished = false,
    string PathLabel = "", int AddedFlow = 0, bool FlowApplied = false,
    string SearchTitle = "", int? ActiveVertex = null, int? BlockedEdge = null);

public static class FordFulkerson
{
    // Поиск в ширину в остаточной сети даёт вариант Эдмондса — Карпа.
    public static IEnumerable<FlowStep> Trace(FlowNetwork network)
    {
        if (!network.IsValid())
            throw new ArgumentException("Для расчёта нужна корректная сеть с разными истоком и стоком.", nameof(network));

        int start = VertexIndex(network.Source);
        int target = VertexIndex(network.Sink);
        var outgoing = new ResidualArc[network.Vertices.Count][];
        var counts = new int[outgoing.Length];
        var from = new int[network.Edges.Count];
        var to = new int[network.Edges.Count];
        for (int i = 0; i < network.Edges.Count; i++)
        {
            var edge = network.Edges[i];
            from[i] = VertexIndex(edge.From);
            to[i] = VertexIndex(edge.To);
            counts[from[i]]++;
            counts[to[i]]++;
        }
        for (int i = 0; i < outgoing.Length; i++)
            outgoing[i] = new ResidualArc[counts[i]];
        Array.Clear(counts);
        for (int i = 0; i < network.Edges.Count; i++)
        {
            outgoing[from[i]][counts[from[i]]++] = new ResidualArc(i, to[i], false);
            outgoing[to[i]][counts[to[i]]++] = new ResidualArc(i, from[i], true);
        }

        var flows = new int[network.Edges.Count];
        var previous = new FlowArc?[outgoing.Length];
        int total = 0;
        yield return new FlowStep("Начинаем с нулевого потока.", (int[])flows.Clone(), 0, []);

        while (true)
        {
            Array.Clear(previous);
            var snapshot = (int[])flows.Clone();
            foreach (var step in Search(snapshot))
                yield return step;
            if (previous[target] is null)
                break;

            var reversed = new FlowArc[outgoing.Length - 1];
            int length = 0;
            for (int vertex = target; vertex != start;)
            {
                var arc = previous[vertex]!;
                reversed[length++] = arc;
                vertex = arc.Reverse ? to[arc.EdgeIndex] : from[arc.EdgeIndex];
            }

            var path = new FlowArc[length];
            var labels = new string[length + 1];
            var reserves = new int[length];
            labels[length] = network.Vertices[target].Name;
            for (int i = 0; i < length; i++)
            {
                var arc = reversed[length - 1 - i];
                path[i] = arc;
                labels[i] = network.NameOf(arc.From);
                reserves[i] = arc.Residual;
            }

            var limiting = path[0];
            foreach (var arc in path)
                if (arc.Residual < limiting.Residual)
                    limiting = arc;

            int minimum = limiting.Residual;
            string names = string.Join(" → ", labels);
            yield return new FlowStep($"Найден путь {names}.", snapshot, total, path, PathLabel: names);
            yield return new FlowStep($"Остатки на пути: {string.Join(", ", reserves)}. Наименьший остаток — {minimum}.",
                snapshot, total, path, limiting.EdgeIndex, PathLabel: names, AddedFlow: minimum);

            var changes = new string[length];
            for (int i = 0; i < length; i++)
            {
                var arc = path[i];
                int before = flows[arc.EdgeIndex];
                flows[arc.EdgeIndex] += arc.Reverse ? -minimum : minimum;
                var edge = network.Edges[arc.EdgeIndex];
                var action = arc.Reverse ? "снимаем поток по обратной дуге" : "добавляем поток";
                changes[i] = $"{network.NameOf(edge.From)} → {network.NameOf(edge.To)}: {before} → {flows[arc.EdgeIndex]} ({action})";
            }
            total += minimum;
            yield return new FlowStep($"Обновляем поток. {string.Join(". ", changes)}.",
                (int[])flows.Clone(), total, path, limiting.EdgeIndex, PathLabel: names,
                AddedFlow: minimum, FlowApplied: true);
        }

        yield return new FlowStep($"Увеличивающих путей больше нет. Максимальный поток: {total}.", flows, total, [], Finished: true);

        IEnumerable<FlowStep> Search(int[] snapshot)
        {
            var visited = new bool[outgoing.Length];
            var queue = new LinkedQueue<int>();
            visited[start] = true;
            queue.Enqueue(start);
            yield return new FlowStep($"Кладём исток {network.Vertices[start].Name} в очередь.",
                snapshot, total, [], SearchTitle: "Начинаем поиск пути", ActiveVertex: network.Source);

            while (queue.TryDequeue(out int vertex))
            {
                var current = network.Vertices[vertex];
                yield return new FlowStep($"Берём {current.Name} из очереди и проверяем рёбра из этой вершины.",
                    snapshot, total, [], SearchTitle: $"Проверяем вершину {current.Name}", ActiveVertex: current.Id);
                foreach (var entry in outgoing[vertex])
                {
                    int residual = entry.Reverse
                        ? flows[entry.EdgeIndex]
                        : network.Edges[entry.EdgeIndex].Capacity - flows[entry.EdgeIndex];
                    if (entry.Reverse && residual == 0)
                        continue;

                    var destination = network.Vertices[entry.To];
                    var arc = new FlowArc(entry.EdgeIndex, current.Id, destination.Id, entry.Reverse, residual);
                    string title = $"Проверяем {current.Name} → {destination.Name}";
                    if (residual == 0)
                    {
                        yield return new FlowStep("Ребро заполнено. Дополнительный поток через него не пройдёт.",
                            snapshot, total, [], SearchTitle: title, ActiveVertex: current.Id, BlockedEdge: arc.EdgeIndex);
                        continue;
                    }
                    if (visited[entry.To])
                    {
                        yield return new FlowStep($"Вершину {destination.Name} уже нашли в этом поиске. Пропускаем.",
                            snapshot, total, [arc], SearchTitle: title, ActiveVertex: current.Id);
                        continue;
                    }

                    visited[entry.To] = true;
                    previous[entry.To] = arc;
                    bool found = entry.To == target;
                    string reserve = arc.Reverse
                        ? $"По обратной дуге можно снять до {arc.Residual} единиц прежнего потока."
                        : $"По ребру можно добавить до {arc.Residual} единиц потока.";
                    string next = found ? "Дошли до стока." : $"Добавляем {destination.Name} в очередь.";
                    yield return new FlowStep($"{reserve} {next}", snapshot, total, [arc],
                        SearchTitle: title, ActiveVertex: destination.Id);

                    if (found)
                        yield break;
                    queue.Enqueue(entry.To);
                }
            }
        }

        int VertexIndex(int id)
        {
            for (int i = 0; i < network.Vertices.Count; i++)
                if (network.Vertices[i].Id == id)
                    return i;
            return -1;
        }
    }

    private readonly record struct ResidualArc(int EdgeIndex, int To, bool Reverse);
}
