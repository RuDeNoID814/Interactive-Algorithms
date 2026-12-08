using System.Diagnostics;
using AlgoLab.Models;

namespace AlgoLab.Labs.Lab1.Basics;

internal static class ArrayPassBenchmark
{
    private static long _result;

    public static async Task<List<BenchmarkPoint>> MeasureAsync(
        IReadOnlyList<int> sizes, int runs, Func<int[], long> operation,
        Action<int, int, double> updateProgress)
    {
        var points = new List<BenchmarkPoint>(sizes.Count);
        Volatile.Write(ref _result, operation([1, 2, 3, 4]));

        foreach (int n in sizes)
        {
            // Сумма и произведение получают одинаковые данные при одном и том же n.
            var random = new Random(n);
            var values = new int[n];
            for (int i = 0; i < values.Length; i++)
                values[i] = random.Next(1, 10);

            int batchSize = Math.Clamp(32768 / n, 1, 16);
            double elapsed = 0;
            for (int run = 1; run <= runs; run++)
            {
                elapsed += MeasurePasses(values, operation, batchSize);
                updateProgress(n, run, (points.Count + (double)run / runs) * 100 / sizes.Count);
                await Task.Yield();
            }
            points.Add(new BenchmarkPoint { N = n, TimeMs = elapsed / runs });
        }

        return points;
    }

    private static double MeasurePasses(int[] values, Func<int[], long> operation, int batchSize)
    {
        const int maxPasses = 128;
        long start = Stopwatch.GetTimestamp();
        long elapsed;
        long checksum = 0;
        int passes = 0;
        do
        {
            int end = Math.Min(passes + batchSize, maxPasses);
            for (; passes < end; passes++)
                checksum = unchecked(checksum + operation(values));

            // Таймер читается после пакета, чтобы не измерять его при каждой короткой операции.
            elapsed = Stopwatch.GetTimestamp() - start;
        } while (passes < maxPasses && elapsed < Stopwatch.Frequency / 500);
        Volatile.Write(ref _result, checksum);
        return 1000.0 * elapsed / Stopwatch.Frequency / passes;
    }
}
