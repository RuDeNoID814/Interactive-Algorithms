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
        && Vertices.All(v => v is not null && v.Id > 0 && v.Id < int.MaxValue - 24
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
    public static List<FlowStep> Trace(FlowNetwork network)
    {
        var flows = new int[network.Edges.Count];
        var total = 0;
        var steps = new List<FlowStep> { new("Начинаем с нулевого потока.", (int[])flows.Clone(), 0, []) };
        while (true)
        {
            // Если до стока больше не добраться, увеличивать поток уже нельзя.
            var path = FindPath(network, flows, total, steps);
            if (path.Count == 0) break;

            // Весь путь может пропустить только столько, сколько пропустит его самое узкое ребро.
            var minimum = path.Min(arc => arc.Residual);
            var limiting = path.First(arc => arc.Residual == minimum);
            var names = string.Join(" → ", path.Select(arc => network.NameOf(arc.From))
                .Append(network.NameOf(network.Sink)));
            var reserves = string.Join(", ", path.Select(arc => arc.Residual));
            var before = (int[])flows.Clone();
            steps.Add(new($"Найден путь {names}.", before, total, path, PathLabel: names));
            steps.Add(new($"Остатки на пути: {reserves}. Наименьший остаток — {minimum}.",
                before, total, path, limiting.EdgeIndex, PathLabel: names, AddedFlow: minimum));

            var changes = new List<string>();
            foreach (var arc in path)
            {
                var previous = flows[arc.EdgeIndex];
                // Прямая дуга добавляет поток, обратная отменяет часть прежнего потока.
                if (arc.Reverse)
                    flows[arc.EdgeIndex] -= minimum;
                else
                    flows[arc.EdgeIndex] += minimum;
                var edge = network.Edges[arc.EdgeIndex];
                var action = arc.Reverse ? "снимаем поток по обратной дуге" : "добавляем поток";
                changes.Add($"{network.NameOf(edge.From)} → {network.NameOf(edge.To)}: "
                    + $"{previous} → {flows[arc.EdgeIndex]} ({action})");
            }
            total += minimum;
            steps.Add(new($"Обновляем поток. {string.Join(". ", changes)}.",
                (int[])flows.Clone(), total, path, limiting.EdgeIndex, PathLabel: names,
                AddedFlow: minimum, FlowApplied: true));
        }

        steps.Add(new($"Увеличивающих путей больше нет. Максимальный поток: {total}.",
            (int[])flows.Clone(), total, [], Finished: true));
        return steps;
    }

    private static List<FlowArc> FindPath(FlowNetwork network, int[] flows, int total, List<FlowStep> steps)
    {
        var outgoing = new Dictionary<int, List<FlowArc>>();
        foreach (var vertex in network.Vertices)
            outgoing[vertex.Id] = new List<FlowArc>();

        for (var index = 0; index < network.Edges.Count; index++)
        {
            var edge = network.Edges[index];
            // Вперёд можно добавить свободную ёмкость, назад можно снять уже отправленный поток.
            var free = edge.Capacity - flows[index];
            outgoing[edge.From].Add(new FlowArc(index, edge.From, edge.To, false, free));
            if (flows[index] > 0)
                outgoing[edge.To].Add(new FlowArc(index, edge.To, edge.From, true, flows[index]));
        }

        // Очередь обходит сеть в ширину. Для каждой вершины запоминаем, как в неё попали.
        var previous = new Dictionary<int, FlowArc>();
        var visited = new HashSet<int> { network.Source };
        var pending = new Queue<int>();
        pending.Enqueue(network.Source);
        var snapshot = (int[])flows.Clone();
        steps.Add(new($"Кладём исток {network.NameOf(network.Source)} в очередь.",
            snapshot, total, [], SearchTitle: "Начинаем поиск пути", ActiveVertex: network.Source));
        while (pending.Count > 0 && !visited.Contains(network.Sink))
        {
            var vertex = pending.Dequeue();
            var name = network.NameOf(vertex);
            steps.Add(new($"Берём {name} из очереди и проверяем рёбра из этой вершины.",
                snapshot, total, [], SearchTitle: $"Проверяем вершину {name}", ActiveVertex: vertex));
            foreach (var arc in outgoing[vertex])
            {
                var target = network.NameOf(arc.To);
                var title = $"Проверяем {name} → {target}";
                if (arc.Residual == 0)
                {
                    steps.Add(new("Ребро заполнено. Дополнительный поток через него не пройдёт.",
                        snapshot, total, [], SearchTitle: title, ActiveVertex: vertex, BlockedEdge: arc.EdgeIndex));
                    continue;
                }
                if (visited.Contains(arc.To))
                {
                    steps.Add(new($"Вершину {target} уже нашли в этом поиске. Пропускаем.",
                        snapshot, total, [arc], SearchTitle: title, ActiveVertex: vertex));
                    continue;
                }
                visited.Add(arc.To);
                previous[arc.To] = arc;
                pending.Enqueue(arc.To);
                var reserve = arc.Reverse
                    ? $"По обратной дуге можно снять до {arc.Residual} единиц прежнего потока."
                    : $"По ребру можно добавить до {arc.Residual} единиц потока.";
                var next = arc.To == network.Sink ? "Дошли до стока." : $"Добавляем {target} в очередь.";
                steps.Add(new($"{reserve} {next}", snapshot, total, [arc],
                    SearchTitle: title, ActiveVertex: arc.To));
                if (arc.To == network.Sink) break;
            }
        }
        if (!visited.Contains(network.Sink)) return [];

        // Восстанавливаем путь от стока к истоку, затем разворачиваем.
        var path = new List<FlowArc>();
        for (var vertex = network.Sink; vertex != network.Source;)
        {
            var arc = previous[vertex];
            path.Add(arc);
            vertex = arc.From;
        }
        path.Reverse();
        return path;
    }
}
