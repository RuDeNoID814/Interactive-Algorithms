using AlgoLab.Models;

namespace AlgoLab.Services;

public class ExperimentSaveService
{
    private readonly ExperimentHistoryService _historyService;

    public ExperimentSaveService(
        ExperimentHistoryService historyService)
    {
        _historyService = historyService;
    }


    public async Task<ExperimentDto?> SaveAsync(
        string slug,
        string name,
        string complexity,
        int maxN,
        int step,
        int runs,
        IReadOnlyList<BenchmarkPoint> points,
        ApproximationResult approximation,
        IReadOnlyList<BenchmarkPoint>? individualRuns = null,
        IReadOnlyList<MatrixSurfacePoint>? surfacePoints = null,
        string metric = "time-ms",
        string cacheKey = "")
    {
        var experiment =
            new ExperimentDto
            {
                AlgorithmSlug = slug,
                AlgorithmName = name,
                Complexity = complexity,
                MaxN = maxN,
                Step = step,
                Runs = runs,
                Metric = metric,
                CacheKey = cacheKey,

                ApproximationCoefficient =
                    approximation.Coefficient,

                R2 =
                    approximation.R2,
                Mse = ApproximationService.CalculateMse(points, approximation.Points)
            };


        // =========================================
        // ОБЫЧНЫЕ 2D-ТОЧКИ
        // =========================================

        var approximationTimes = new Dictionary<int, double>();
        foreach (var point in approximation.Points)
        {
            approximationTimes.TryAdd(point.N, point.TimeMs);
        }

        foreach (var point in points)
        {
            approximationTimes.TryGetValue(point.N, out double approximationTimeMs);


            experiment.Points.Add(
                new ExperimentPointDto
                {
                    N = point.N,
                    M = 0,
                    Run = 0,

                    TimeMs =
                        point.TimeMs,

                    ApproximationTimeMs =
                        approximationTimeMs,

                    IsAverage = true,
                    Is3D = false
                });
        }


        // =========================================
        // ОТДЕЛЬНЫЕ ЗАПУСКИ
        // =========================================

        if (individualRuns is not null)
        {
            foreach (var point in individualRuns)
            {
                experiment.Points.Add(
                    new ExperimentPointDto
                    {
                        N = point.N,
                        M = 0,

                        Run = point.Run,

                        TimeMs =
                            point.TimeMs,

                        ApproximationTimeMs = 0,

                        IsAverage = false,
                        Is3D = false
                    });
            }
        }


        // =========================================
        // MATRIX SURFACE
        // =========================================

        if (surfacePoints is not null)
        {
            foreach (var point in surfacePoints)
            {
                experiment.Points.Add(
                    new ExperimentPointDto
                    {
                        N = point.N,

                        M = point.M,

                        Run = 0,

                        TimeMs =
                            point.TimeMs,

                        ApproximationTimeMs = 0,

                        IsAverage = false,

                        Is3D = true
                    });
            }
        }


        return await _historyService
            .SaveAsync(experiment);
    }

    // Кэш различает метрику и дополнительные параметры алгоритма.

    public Task<ExperimentDto?> CheckCacheAsync(
        string slug, int maxN, int step, int runs,
        string metric = "time-ms", string cacheKey = "")
        => _historyService.FindByParametersAsync(slug, maxN, step, runs, metric, cacheKey);
}
