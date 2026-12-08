namespace AlgoLab.Labs.Lab5.Graphs;

/// <summary>
/// Состояние подсветки графа для пошаговых алгоритмов, у которых нет очереди или стека:
/// минимальное остовное дерево и кратчайший путь.
/// </summary>
public sealed record GraphHighlight
{
    /// <summary>Вершина, с которой алгоритм работает прямо сейчас.</summary>
    public IReadOnlyCollection<int> Active { get; init; } = [];

    /// <summary>Достигнутые, но ещё не обработанные вершины.</summary>
    public IReadOnlyCollection<int> Frontier { get; init; } = [];

    /// <summary>Обработанные вершины — в Дейкстре они зачёркнуты.</summary>
    public IReadOnlyCollection<int> Settled { get; init; } = [];

    /// <summary>Вершины, уже попавшие в остов.</summary>
    public IReadOnlyCollection<int> TreeVertices { get; init; } = [];

    /// <summary>Рёбра остова.</summary>
    public IReadOnlyCollection<int> TreeEdges { get; init; } = [];

    /// <summary>Рёбра на границе остова — из них выбирается следующее минимальное.</summary>
    public IReadOnlyCollection<int> CandidateEdges { get; init; } = [];

    /// <summary>Рёбра найденного кратчайшего пути.</summary>
    public IReadOnlyCollection<int> PathEdges { get; init; } = [];

    /// <summary>Ребро, которое рассматривается на текущем шаге.</summary>
    public int? ActiveEdge { get; init; }

    /// <summary>Подписи под вершинами: метки расстояний, суммы и так далее.</summary>
    public IReadOnlyDictionary<int, string> Notes { get; init; } = new Dictionary<int, string>();
}
