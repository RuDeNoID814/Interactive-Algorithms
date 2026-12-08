using AlgoLab.Models;

namespace AlgoLab.Services;

public static class ApproximationService
{
    public static ApproximationResult Fit(IReadOnlyList<BenchmarkPoint> experimental, ComplexityType complexity)
    {
        if (experimental.Count == 0) return new ApproximationResult();
        var basis = experimental.Select(p => GetComplexityValue(p.N, complexity)).ToArray();
        if (basis.Any(x => !double.IsFinite(x)) || experimental.Any(p => !double.IsFinite(p.TimeMs)))
            throw new ArgumentException("Значения слишком велики для аппроксимации double.");

        // Масштабирование не меняет МНК, но предотвращает переполнение x*x.
        double scale = basis.Max(Math.Abs);
        double numerator = 0, denominator = 0;
        for (int i = 0; i < basis.Length; i++)
        {
            double x = scale == 0 ? 0 : basis[i] / scale;
            numerator += experimental[i].TimeMs * x;
            denominator += x * x;
        }
        double scaledCoefficient = denominator == 0 ? 0 : numerator / denominator;
        double coefficient = scale == 0 ? 0 : scaledCoefficient / scale;
        var points = experimental.Select((p, i) => new BenchmarkPoint
        {
            N = p.N,
            TimeMs = scale == 0 ? 0 : scaledCoefficient * (basis[i] / scale)
        }).ToList();
        return new ApproximationResult
        {
            Coefficient = coefficient,
            R2 = CalculateR2(experimental, points),
            Mse = CalculateMse(experimental, points),
            Points = points
        };
    }

    public static double GetComplexityValue(int n, ComplexityType complexity)
    {
        double value = Math.Max(1, n);
        return complexity switch
        {
            ComplexityType.Constant => 1,
            ComplexityType.Logarithmic => Math.Log2(Math.Max(2, value)),
            ComplexityType.Linear => value,
            ComplexityType.Linearithmic => value * Math.Log2(Math.Max(2, value)),
            ComplexityType.Quadratic => value * value,
            ComplexityType.Cubic => value * value * value,
            ComplexityType.Exponential => Math.Pow(2, value),
            ComplexityType.Factorial => Factorial(n),
            _ => value
        };
    }

    public static double CalculateMse(IReadOnlyList<BenchmarkPoint> actual, IReadOnlyList<BenchmarkPoint> predicted)
    {
        if (actual.Count == 0) return 0;
        var predictions = new Dictionary<int, double>();
        foreach (var p in predicted) predictions.TryAdd(p.N, p.TimeMs);
        double mse = 0;
        for (int i = 0; i < actual.Count; i++)
        {
            double difference = actual[i].TimeMs - predictions.GetValueOrDefault(actual[i].N);
            // Среднее считаем постепенно, не суммируя потенциально большие квадраты.
            mse += (difference * difference - mse) / (i + 1);
        }
        if (!double.IsFinite(mse)) throw new ArgumentException("Ошибка аппроксимации выходит за диапазон double.");
        return mse;
    }

    private static double CalculateR2(IReadOnlyList<BenchmarkPoint> actual, IReadOnlyList<BenchmarkPoint> predicted)
    {
        double average = actual.Average(p => p.TimeMs);
        double scale = actual.Select(p => Math.Abs(p.TimeMs - average))
            .Concat(actual.Select((p, i) => Math.Abs(p.TimeMs - predicted[i].TimeMs))).Max();
        if (scale == 0) return 1;
        double total = 0, residual = 0;
        for (int i = 0; i < actual.Count; i++)
        {
            double delta = (actual[i].TimeMs - average) / scale;
            double error = (actual[i].TimeMs - predicted[i].TimeMs) / scale;
            total += delta * delta;
            residual += error * error;
        }
        // Для постоянного ряда используем конечную договорённость: совпало — 1, иначе 0.
        return total == 0 ? (residual == 0 ? 1 : 0) : 1 - residual / total;
    }

    private static double Factorial(int n)
    {
        if (n > 170) return double.PositiveInfinity;
        double result = 1;
        for (int i = 2; i <= n; i++) result *= i;
        return result;
    }
}
