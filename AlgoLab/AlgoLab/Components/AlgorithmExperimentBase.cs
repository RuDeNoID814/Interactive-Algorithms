using AlgoLab.Models;
using AlgoLab.Services;
using Microsoft.AspNetCore.Components;

namespace AlgoLab.Components;

public abstract class AlgorithmExperimentBase : ComponentBase
{
    [Inject] protected ExperimentSaveService SaveService { get; set; } = default!;
    protected abstract string AlgorithmSlug { get; }
    protected abstract string AlgorithmName { get; }
    protected abstract string AlgorithmComplexity { get; }
    protected abstract ComplexityType ComplexityType { get; }
    protected virtual string MeasurementMetric => "time-ms";
    protected virtual string ExperimentCacheKey => "";
    protected virtual int MaxN { get; set; } = 2000;
    protected virtual int Step { get; set; } = 50;
    protected virtual int Runs { get; set; } = 5;
    protected int CurrentN { get; set; }
    protected int CurrentRun { get; set; }
    protected double Progress { get; set; }
    protected bool Running { get; set; }
    protected string Error { get; set; } = "";
    protected string Saved { get; set; } = "";
    protected List<BenchmarkPoint> Points { get; set; } = new();
    protected ApproximationResult Approximation { get; set; } = new();
    protected bool ShowCachePrompt { get; set; }
    protected ExperimentDto? CachedExperiment { get; set; }
    protected IReadOnlyList<BenchmarkPoint> CachedIndividualRuns { get; private set; } = Array.Empty<BenchmarkPoint>();
    protected string ProgressStyle => $"width:{Progress.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)}%;";
    protected virtual IReadOnlyList<BenchmarkPoint>? GetIndividualRuns() => null;
    protected virtual ApproximationResult ComputeApproximation(List<BenchmarkPoint> points)
        => ApproximationService.Fit(points, ComplexityType);

    protected Task OnRunClicked() => ShowCachePrompt ? Task.CompletedTask : ExecuteExperimentAsync(checkCache: true);

    protected virtual void UseCachedResult()
    {
        if (Running) return;
        ShowCachePrompt = false;
        if (CachedExperiment is null) return;
        Points = CachedExperiment.Points.Where(p => p.IsAverage && !p.Is3D)
            .OrderBy(p => p.N).Select(p => new BenchmarkPoint { N = p.N, TimeMs = p.TimeMs }).ToList();
        var approximationPoints = CachedExperiment.Points.Where(p => p.IsAverage && !p.Is3D)
            .OrderBy(p => p.N).Select(p => new BenchmarkPoint { N = p.N, TimeMs = p.ApproximationTimeMs }).ToList();
        CachedIndividualRuns = CachedExperiment.Points.Where(p => !p.IsAverage && !p.Is3D)
            .OrderBy(p => p.N).ThenBy(p => p.Run)
            .Select(p => new BenchmarkPoint { N = p.N, Run = p.Run, TimeMs = p.TimeMs }).ToList();
        Approximation = new ApproximationResult
        {
            Coefficient = CachedExperiment.ApproximationCoefficient,
            R2 = CachedExperiment.R2,
            Mse = CachedExperiment.Mse,
            Points = approximationPoints
        };
        Saved = "Загружен сохранённый эксперимент.";
        StateHasChanged();
    }

    protected Task ForceRecalculate()
    {
        if (Running) return Task.CompletedTask;
        ShowCachePrompt = false;
        return ExecuteExperimentAsync(checkCache: false);
    }

    private async Task ExecuteExperimentAsync(bool checkCache)
    {
        if (Running) return;
        Error = Saved = "";
        if (MaxN < 1 || MaxN > 1_000_000 || Step < 1 || Runs < 1 || Runs > 100)
        {
            Error = "n: 1–1 000 000, шаг больше нуля, число запусков: 1–100.";
            return;
        }
        if ((MaxN - 1L) / Step + 2 > 1000)
        {
            Error = "Не более 1000 точек на графике. Увеличьте шаг.";
            return;
        }
        Running = true; // Блокируем также ожидание ответа о кэше.
        Progress = 0;
        int maxN = MaxN, step = Step, runs = Runs;
        string metric = MeasurementMetric, cacheKey = ExperimentCacheKey;
        try
        {
            if (checkCache)
            {
                try
                {
                    var cache = await SaveService.CheckCacheAsync(AlgorithmSlug, maxN, step, runs, metric, cacheKey);
                    if (cache is not null)
                    {
                        CachedExperiment = cache;
                        ShowCachePrompt = true;
                        return;
                    }
                }
                catch (HttpRequestException) { /* Без API вычисления всё равно доступны. */ }
                catch (TaskCanceledException) { /* Таймаут API не отменяет локальное вычисление. */ }
            }
            Points = new();
            Approximation = new();
            CachedIndividualRuns = Array.Empty<BenchmarkPoint>();
            Points = await RunExperimentLogicAsync(maxN, step, runs, (n, run, progress) =>
            {
                CurrentN = n; CurrentRun = run; Progress = progress;
                StateHasChanged();
            });
            Approximation = ComputeApproximation(Points);
            try
            {
                await SaveService.SaveAsync(AlgorithmSlug, AlgorithmName, AlgorithmComplexity,
                    maxN, step, runs, Points, Approximation, GetIndividualRuns(), metric: metric, cacheKey: cacheKey);
                Saved = "Эксперимент сохранён.";
            }
            catch (Exception ex)
            {
                Error = "Результат вычислен, но не сохранён: " + ex.Message;
            }
        }
        catch (Exception ex) { Error = ex.Message; }
        finally
        {
            Running = false;
            CurrentN = CurrentRun = 0;
        }
    }

    protected abstract Task<List<BenchmarkPoint>> RunExperimentLogicAsync(
        int maxN, int step, int runs, Action<int, int, double> updateProgress);

    protected static List<int> BuildSizes(int max, int step)
    {
        if (max < 1 || step < 1) throw new ArgumentOutOfRangeException(nameof(step));
        var result = new List<int>();
        for (long n = 1; n <= max; n += step)
        {
            if (result.Count >= 1000) throw new ArgumentException("Не более 1000 точек. Увеличьте шаг.");
            result.Add((int)n);
        }
        if (result[^1] != max) result.Add(max);
        return result;
    }
}
