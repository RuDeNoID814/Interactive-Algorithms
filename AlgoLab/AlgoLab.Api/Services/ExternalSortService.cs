using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using AlgoLab.Labs.Lab4.Part2_ExternalSorting;

namespace AlgoLab.Api.Services;

public sealed record ExternalSortSummary(string Id, long RowCount, int PassCount, string[] Headers, string[] Logs, ExternalSortFrame?[] Frames);
public sealed record ExternalSortFrame(string Title, string[] Sources, string?[] Records, string?[] Keys, int SelectedIndex, string Output)
{
    public long RunLength { get; init; }
    public long LeftRemaining { get; init; }
    public long RightRemaining { get; init; }
    public long Written { get; init; }
}

/// <summary>
/// File-based merge sorting. Only one row from each current series is held while merging.
/// </summary>
public sealed class ExternalSortService
{
    private const long MaxUploadBytes = 25 * 1024 * 1024;
    private const string RunMarker = "\0ALGOLAB_RUN_END\0";

    /// <summary>Сколько строк лога отдаём клиенту: хватает на полную демонстрацию учебной таблицы.</summary>
    private const int LogLimit = 2000;

    private readonly ConcurrentDictionary<string, SortFile> _results = new(StringComparer.Ordinal);

    /// <summary>Ключ сортировки: столбец, тип значений и разделитель полей в файле.</summary>
    private readonly record struct KeySpec(int Column, bool Numeric, char Delimiter);

    public async Task<ExternalSortSummary> SortAsync(
        Stream upload,
        string method,
        int columnIndex,
        bool numeric,
        string originalName,
        CancellationToken cancellationToken)
    {
        PurgeExpired();

        var directory = Path.Combine(Path.GetTempPath(), "AlgoLabExternalSort", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            var inputPath = Path.Combine(directory, "input.csv");
            using var log = new SortLog(Path.Combine(directory, "operations.log"));
            var (headers, rowCount, delimiter) = await NormalizeAndValidateAsync(upload, inputPath, columnIndex, numeric, cancellationToken);
            var key = new KeySpec(columnIndex, numeric, delimiter);

            AddLog(log, $"Прочитали заголовок: {headers.Length} столбцов, разделитель «{DelimiterName(delimiter)}», записей: {rowCount}. "
                      + $"Сортируем по столбцу «{headers[columnIndex]}» ({(numeric ? "числа" : "текст")}).");

            var methodKey = method.Trim().ToLowerInvariant();
            string sortedPath;
            int passes;
            switch (methodKey)
            {
                case "direct":
                    (sortedPath, passes) = await SortFixedAsync(inputPath, directory, rowCount, key, fanIn: 2, log, cancellationToken);
                    break;
                case "natural":
                    (sortedPath, passes) = await SortNaturalAsync(inputPath, directory, rowCount, key, log, cancellationToken);
                    break;
                case "threeway":
                    (sortedPath, passes) = await SortFixedAsync(inputPath, directory, rowCount, key, fanIn: 3, log, cancellationToken);
                    break;
                default:
                    throw new InvalidDataException("Неизвестный метод слияния.");
            }

            var id = Guid.NewGuid().ToString("N");
            _results[id] = new SortFile(sortedPath, directory, originalName, DateTimeOffset.UtcNow.AddHours(3));
            return new ExternalSortSummary(id, rowCount, passes, headers, log.ToArray(), log.Frames.ToArray());
        }
        catch
        {
            // Сортировка не удалась — временные файлы больше никому не нужны.
            TryDeleteDirectory(directory);
            throw;
        }
    }

    /// <summary>Удаляет результаты, срок хранения которых истёк, вместе с временными папками.</summary>
    private void PurgeExpired()
    {
        foreach (var (id, item) in _results)
        {
            if (item.ExpiresAt > DateTimeOffset.UtcNow) continue;
            if (_results.TryRemove(id, out _)) TryDeleteDirectory(item.Directory);
        }
    }

    public bool TryGetResult(string id, out string path, out string downloadName)
    {
        path = "";
        downloadName = "sorted.csv";
        if (!_results.TryGetValue(id, out var item)) return false;
        if (item.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            _results.TryRemove(id, out _);
            TryDeleteDirectory(item.Directory);
            return false;
        }

        path = item.Path;
        downloadName = $"{Path.GetFileNameWithoutExtension(item.OriginalName)}_sorted.csv";
        return File.Exists(path);
    }

    private static async Task<(string[] Headers, long RowCount, char Delimiter)> NormalizeAndValidateAsync(
        Stream upload,
        string outputPath,
        int columnIndex,
        bool numeric,
        CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(upload, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var header = await reader.ReadLineAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(header)) throw new InvalidDataException("Файл пустой.");

        // Excel в русской локали сохраняет CSV с «;», в английской — с «,»: определяем сами.
        var delimiter = DetectDelimiter(header);
        var headers = ParseCsvLine(header, delimiter).ToArray();
        if (columnIndex < 0 || columnIndex >= headers.Length)
        {
            throw new InvalidDataException("Выбранного столбца нет в заголовке CSV.");
        }

        long rowCount = 0;
        await using var writer = new StreamWriter(outputPath, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        await writer.WriteLineAsync(header.AsMemory(), cancellationToken);
        string? row;
        while ((row = await reader.ReadLineAsync(cancellationToken)) is not null)
        {
            if (row.Length == 0) continue;
            var cells = ParseCsvLine(row, delimiter);
            if (cells.Count != headers.Length)
            {
                throw new InvalidDataException($"Строка {rowCount + 2} содержит {cells.Count} полей, а в заголовке {headers.Length}.");
            }
            if (numeric && !TryParseNumber(cells[columnIndex], out _))
            {
                throw new InvalidDataException($"В строке {rowCount + 2} значение «{cells[columnIndex]}» не является числом.");
            }
            await writer.WriteLineAsync(row.AsMemory(), cancellationToken);
            rowCount++;
            if (rowCount > MaxUploadBytes / 2)
            {
                throw new InvalidDataException("В файле слишком много коротких строк.");
            }
        }

        return (headers, rowCount, delimiter);
    }

    private static async Task<(string Path, int Passes)> SortFixedAsync(
        string source,
        string directory,
        long rows,
        KeySpec key,
        int fanIn,
        SortLog log,
        CancellationToken token)
    {
        if (rows <= 1)
        {
            AddLog(log, "В файле не больше одной записи: порядок уже готов.");
            return (source, 0);
        }

        long runLength = 1;
        var pass = 0;
        while (runLength < rows)
        {
            token.ThrowIfCancellationRequested();
            pass++;
            var passDirectory = Path.Combine(directory, $"pass-{pass}");
            Directory.CreateDirectory(passDirectory);
            var inputs = Enumerable.Range(0, fanIn).Select(i => Path.Combine(passDirectory, $"series-{i + 1}.csv")).ToArray();
            var output = Path.Combine(passDirectory, "merged.csv");
            await DistributeFixedRunsAsync(source, inputs, rows, runLength, key, log, token);
            AddLog(log, fanIn == 2
                ? $"Проход {pass}: объединяем пары серий длиной до {runLength} записей."
                : $"Проход {pass}: объединяем тройки серий длиной до {runLength} записей.");
            if (fanIn == 2)
            {
                await MergeTwoFilesAsync(inputs[0], inputs[1], output, rows, runLength, key, log, token);
            }
            else
            {
                await MergeThreeFilesAsync(inputs, output, rows, runLength, key, log, token);
            }

            // Серии этого прохода больше не нужны.
            foreach (var path in inputs) TryDeleteFile(path);

            if (source != Path.Combine(directory, "input.csv")) TryDeleteFile(source);
            source = output;
            runLength *= fanIn;
        }

        AddLog(log, $"Готово за {pass} проход(а/ов). Вспомогательные серии слились в один упорядоченный файл.");
        return (source, pass);
    }

    private static async Task DistributeFixedRunsAsync(string source, string[] paths, long rows, long runLength, KeySpec key, SortLog log, CancellationToken token)
    {
        using var reader = new StreamReader(source, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var header = await reader.ReadLineAsync(token) ?? "";
        var writers = paths.Select(path => new StreamWriter(path, false, new UTF8Encoding(false))).ToArray();
        try
        {
            foreach (var writer in writers) await writer.WriteLineAsync(header.AsMemory(), token);
            long consumed = 0;
            var runNumber = 0L;
            while (consumed < rows)
            {
                var writer = writers[(int)(runNumber % writers.Length)];
                var count = Math.Min(runLength, rows - consumed);
                var firstRow = "";
                var lastRow = "";
                for (long i = 0; i < count; i++)
                {
                    var row = await reader.ReadLineAsync(token);
                    if (row is null) break;
                    if (i == 0) firstRow = row;
                    lastRow = row;
                    await writer.WriteLineAsync(row.AsMemory(), token);
                    consumed++;
                }
                AddLog(log, $"Серия {runNumber + 1} → {Path.GetFileName(paths[(int)(runNumber % writers.Length)])}: {count} записей, «{Preview(firstRow)}» … «{Preview(lastRow)}».",
                    Frame($"Серия {runNumber + 1}: {count} записей", ["Начало серии", "Конец серии"], [firstRow, lastRow], -1, paths[(int)(runNumber % writers.Length)], key));
                runNumber++;
            }
        }
        finally
        {
            foreach (var writer in writers) await writer.DisposeAsync();
        }
    }

    private static async Task MergeTwoFilesAsync(string first, string second, string output, long rows, long runLength, KeySpec key, SortLog log, CancellationToken token)
    {
        using var a = new StreamReader(first, Encoding.UTF8);
        using var b = new StreamReader(second, Encoding.UTF8);
        await using var writer = new StreamWriter(output, false, new UTF8Encoding(false));
        var header = await a.ReadLineAsync(token) ?? await b.ReadLineAsync(token) ?? "";
        _ = await b.ReadLineAsync(token);
        await writer.WriteLineAsync(header.AsMemory(), token);

        long consumed = 0;
        long written = 0;
        while (consumed < rows)
        {
            var leftCount = Math.Min(runLength, rows - consumed);
            consumed += leftCount;
            var rightCount = Math.Min(runLength, rows - consumed);
            consumed += rightCount;
            var left = leftCount > 0 ? await a.ReadLineAsync(token) : null;
            var right = rightCount > 0 ? await b.ReadLineAsync(token) : null;
            while (leftCount > 0 || rightCount > 0)
            {
                // При равных ключах раньше идёт запись из левой серии.
                bool takeLeft = rightCount == 0 ||
                    (leftCount > 0 && CompareRows(left!, right!, key) <= 0);
                var row = takeLeft ? left! : right!;
                await writer.WriteLineAsync(row.AsMemory(), token);
                written++;
                var reason = leftCount > 0 && rightCount > 0
                    ? $"Сравниваем «{Preview(left!)}» и «{Preview(right!)}»."
                    : $"Серия {(takeLeft ? "B" : "A")} закончилась.";
                AddLog(log, $"{reason} В C записываем «{Preview(row)}» из {(takeLeft ? "A" : "B")}.",
                    Frame("Запись одной строки в C", [first, second], [left, right], takeLeft ? 0 : 1, output, key) with
                    {
                        RunLength = runLength,
                        LeftRemaining = leftCount,
                        RightRemaining = rightCount,
                        Written = written
                    });

                if (takeLeft)
                {
                    leftCount--;
                    left = leftCount > 0 ? await a.ReadLineAsync(token) : null;
                }
                else
                {
                    rightCount--;
                    right = rightCount > 0 ? await b.ReadLineAsync(token) : null;
                }
            }
        }
    }

    private static async Task MergeThreeFilesAsync(string[] inputs, string output, long rows, long runLength, KeySpec key, SortLog log, CancellationToken token)
    {
        var readers = inputs.Select(path => new StreamReader(path, Encoding.UTF8)).ToArray();
        await using var writer = new StreamWriter(output, false, new UTF8Encoding(false));
        try
        {
            var header = await readers[0].ReadLineAsync(token) ?? "";
            for (var i = 1; i < readers.Length; i++) _ = await readers[i].ReadLineAsync(token);
            await writer.WriteLineAsync(header.AsMemory(), token);
            var consumed = 0L;

            while (consumed < rows)
            {
                var remaining = new long[3];
                for (var i = 0; i < 3; i++)
                {
                    remaining[i] = Math.Min(runLength, rows - consumed);
                    consumed += remaining[i];
                }
                var current = new string?[3];
                for (var i = 0; i < 3; i++)
                {
                    if (remaining[i] > 0) current[i] = await readers[i].ReadLineAsync(token);
                }

                while (remaining.Any(count => count > 0))
                {
                    var smallest = -1;
                    for (var i = 0; i < 3; i++)
                    {
                        if (remaining[i] <= 0) continue;
                        if (smallest < 0 || CompareRows(current[i]!, current[smallest]!, key) < 0)
                        {
                            smallest = i;
                        }
                    }

                    if (remaining.Count(count => count > 0) > 1)
                    {
                        var candidates = Enumerable.Range(0, 3)
                            .Where(index => remaining[index] > 0)
                            .Select(index => $"серия {index + 1}: «{Preview(current[index]!)}»");
                        AddLog(log, $"Сравниваем {string.Join("; ", candidates)}. Берём запись из серии {smallest + 1}.",
                            Frame("Выбор наименьшей записи из трёх серий", inputs, current, smallest, output, key));
                    }
                    await writer.WriteLineAsync(current[smallest]!.AsMemory(), token);
                    remaining[smallest]--;
                    current[smallest] = remaining[smallest] > 0 ? await readers[smallest].ReadLineAsync(token) : null;
                }
            }
        }
        finally
        {
            foreach (var reader in readers) reader.Dispose();
        }
    }

    private static async Task<(string A, string B, long Runs)> DistributeNaturalRunsAsync(string source, string directory, KeySpec key, int pass, SortLog log, CancellationToken token)
    {
        var aPath = Path.Combine(directory, $"natural-{pass}-a.csv");
        var bPath = Path.Combine(directory, $"natural-{pass}-b.csv");
        using var reader = new StreamReader(source, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var header = await reader.ReadLineAsync(token) ?? "";
        await using var a = new StreamWriter(aPath, false, new UTF8Encoding(false));
        await using var b = new StreamWriter(bPath, false, new UTF8Encoding(false));
        await a.WriteLineAsync(header.AsMemory(), token);
        await b.WriteLineAsync(header.AsMemory(), token);

        var runs = 0L;
        var rowsInRun = 0L;
        var previous = "";
        var firstInRun = "";
        var currentWriter = a;
        string? line;
        while ((line = await reader.ReadLineAsync(token)) is not null)
        {
            if (line == RunMarker) continue;
            if (rowsInRun > 0 && CompareRows(previous, line, key) > 0)
            {
                await currentWriter.WriteLineAsync(RunMarker.AsMemory(), token);
                AddLog(log, $"Найдена естественная серия из {rowsInRun} записей: «{Preview(firstInRun)}» … «{Preview(previous)}».",
                    Frame($"Естественная серия {runs + 1}: {rowsInRun} записей", ["Начало серии", "Конец серии"], [firstInRun, previous], -1, runs % 2 == 0 ? aPath : bPath, key));
                runs++;
                currentWriter = runs % 2 == 0 ? a : b;
                rowsInRun = 0;
            }
            if (rowsInRun == 0) firstInRun = line;
            await currentWriter.WriteLineAsync(line.AsMemory(), token);
            rowsInRun++;
            previous = line;
        }

        if (rowsInRun > 0)
        {
            await currentWriter.WriteLineAsync(RunMarker.AsMemory(), token);
            AddLog(log, $"Найдена естественная серия из {rowsInRun} записей: «{Preview(firstInRun)}» … «{Preview(previous)}».",
                    Frame($"Естественная серия {runs + 1}: {rowsInRun} записей", ["Начало серии", "Конец серии"], [firstInRun, previous], -1, runs % 2 == 0 ? aPath : bPath, key));
            runs++;
        }
        AddLog(log, $"Проход {pass}: обнаружено упорядоченных серий — {runs}.");
        return (aPath, bPath, runs);
    }

    private static async Task<(string Path, long Runs)> MergeNaturalFilesAsync(string aPath, string bPath, string output, KeySpec key, SortLog log, CancellationToken token)
    {
        using var a = new StreamReader(aPath, Encoding.UTF8);
        using var b = new StreamReader(bPath, Encoding.UTF8);
        await using var writer = new StreamWriter(output, false, new UTF8Encoding(false));
        var header = await a.ReadLineAsync(token) ?? await b.ReadLineAsync(token) ?? "";
        _ = await b.ReadLineAsync(token);
        await writer.WriteLineAsync(header.AsMemory(), token);
        var mergedRuns = 0L;

        var left = await StartNaturalRunAsync(a, token);
        var right = await StartNaturalRunAsync(b, token);
        while (left is not null || right is not null)
        {
            while (left is not null || right is not null)
            {
                if (left is null)
                {
                    await writer.WriteLineAsync(right!.AsMemory(), token);
                    right = await ReadNaturalRunRowAsync(b, token);
                }
                else if (right is null)
                {
                    await writer.WriteLineAsync(left.AsMemory(), token);
                    left = await ReadNaturalRunRowAsync(a, token);
                }
                else if (CompareRows(left, right, key) <= 0)
                {
                    AddLog(log, $"Сравниваем «{Preview(left)}» и «{Preview(right)}»; берём первую запись.",
                        Frame("Сравнение голов естественных серий", [aPath, bPath], [left, right], 0, output, key));
                    await writer.WriteLineAsync(left.AsMemory(), token);
                    left = await ReadNaturalRunRowAsync(a, token);
                }
                else
                {
                    AddLog(log, $"Сравниваем «{Preview(left)}» и «{Preview(right)}»; берём вторую запись.",
                        Frame("Сравнение голов естественных серий", [aPath, bPath], [left, right], 1, output, key));
                    await writer.WriteLineAsync(right.AsMemory(), token);
                    right = await ReadNaturalRunRowAsync(b, token);
                }
            }

            await writer.WriteLineAsync(RunMarker.AsMemory(), token);
            mergedRuns++;
            left = await StartNaturalRunAsync(a, token);
            right = await StartNaturalRunAsync(b, token);
        }

        AddLog(log, $"После слияния осталось серий: {mergedRuns}.");
        return (output, mergedRuns);
    }

    private static async Task<string?> StartNaturalRunAsync(StreamReader reader, CancellationToken token)
    {
        string? line;
        while ((line = await reader.ReadLineAsync(token)) is not null && line == RunMarker) { }
        return line;
    }

    private static async Task<string?> ReadNaturalRunRowAsync(StreamReader reader, CancellationToken token)
    {
        var line = await reader.ReadLineAsync(token);
        return line is null || line == RunMarker ? null : line;
    }

    private static async Task<(string Path, int Passes)> SortNaturalAsync(string source, string directory, long rows, KeySpec key, SortLog log, CancellationToken token)
    {
        if (rows == 0)
        {
            AddLog(log, "В файле нет записей для сортировки.");
            return (source, 0);
        }

        for (var pass = 1; pass <= rows; pass++)
        {
            token.ThrowIfCancellationRequested();
            var distribution = await DistributeNaturalRunsAsync(source, directory, key, pass, log, token);
            if (distribution.Runs <= 1)
            {
                var finalPath = Path.Combine(directory, "sorted.csv");
                var sortedInput = distribution.Runs == 0 ? distribution.A : distribution.Runs % 2 == 1 ? distribution.A : distribution.B;
                await StripRunMarkersAsync(sortedInput, finalPath, token);
                if (source != Path.Combine(directory, "input.csv")) TryDeleteFile(source);
                AddLog(log, $"Готово: таблица упорядочена за {pass} проход(а/ов) естественного слияния.");
                return (finalPath, pass);
            }

            var output = Path.Combine(directory, $"natural-{pass}-merged.csv");
            var merged = await MergeNaturalFilesAsync(distribution.A, distribution.B, output, key, log, token);
            if (source != Path.Combine(directory, "input.csv")) TryDeleteFile(source);
            TryDeleteFile(distribution.A);
            TryDeleteFile(distribution.B);
            source = merged.Path;
        }

        throw new InvalidDataException("Не удалось завершить естественное слияние.");
    }

    private static async Task StripRunMarkersAsync(string source, string output, CancellationToken token)
    {
        using var reader = new StreamReader(source, Encoding.UTF8);
        await using var writer = new StreamWriter(output, false, new UTF8Encoding(false));
        string? line;
        while ((line = await reader.ReadLineAsync(token)) is not null)
        {
            if (line != RunMarker) await writer.WriteLineAsync(line.AsMemory(), token);
        }
    }

    private static int CompareRows(string left, string right, KeySpec key)
    {
        var a = ParseCsvLine(left, key.Delimiter)[key.Column].Trim();
        var b = ParseCsvLine(right, key.Delimiter)[key.Column].Trim();
        if (key.Numeric)
        {
            TryParseNumber(a, out var leftValue);
            TryParseNumber(b, out var rightValue);
            return leftValue.CompareTo(rightValue);
        }

        // Русский алфавит: «ё» между «е» и «ж», регистр не важен, от настроек сервера не зависит.
        return RussianTextComparer.Compare(a, b);
    }

    /// <summary>
    /// Читает число: допускает пробелы между разрядами и запятую как десятичный разделитель.
    /// </summary>
    private static bool TryParseNumber(string value, out decimal number)
    {
        number = 0;
        if (string.IsNullOrWhiteSpace(value)) return false;

        var cleaned = value
            .Replace("\u00A0", "")
            .Replace("\u202F", "")
            .Replace(" ", "")
            .Replace(',', '.');

        return decimal.TryParse(
            cleaned,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
            CultureInfo.InvariantCulture,
            out number);
    }

    /// <summary>
    /// Определяет разделитель полей по строке заголовка (вне кавычек): «;», «,» или табуляция.
    /// </summary>
    public static char DetectDelimiter(string header)
    {
        int semicolons = 0, commas = 0, tabs = 0;
        var quoted = false;

        foreach (var ch in header)
        {
            if (ch == '"') quoted = !quoted;
            else if (!quoted)
            {
                if (ch == ';') semicolons++;
                else if (ch == ',') commas++;
                else if (ch == '\t') tabs++;
            }
        }

        if (tabs > semicolons && tabs > commas) return '\t';
        return semicolons > commas ? ';' : ',';
    }

    private static string DelimiterName(char delimiter) => delimiter == '\t' ? "табуляция" : delimiter.ToString();

    public static List<string> ParseCsvLine(string line, char delimiter = ',')
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else
                {
                    quoted = !quoted;
                }
            }
            else if (ch == delimiter && !quoted)
            {
                cells.Add(cell.ToString());
                cell.Clear();
            }
            else
            {
                cell.Append(ch);
            }
        }
        cells.Add(cell.ToString());
        return cells;
    }

    private static string Preview(string row) => row.Length <= 70 ? row : row[..67] + "…";

    private static void AddLog(SortLog log, string line, ExternalSortFrame? frame = null) => log.Write(line, frame);

    private static ExternalSortFrame Frame(string title, string[] sources, string?[] records, int selected, string output, KeySpec key) =>
        new(title, sources.Select(Path.GetFileName).Select(name => name ?? "").ToArray(),
            records.Select(row => row is null ? null : row.Length <= 240 ? row : row[..237] + "…").ToArray(),
            records.Select(row => row is null ? null : Preview(ParseCsvLine(row, key.Delimiter)[key.Column])).ToArray(),
            selected, Path.GetFileName(output));

    // Keep a small preview for the browser; the full action log goes to disk.
    private sealed class SortLog(string path) : IDisposable
    {
        private readonly StreamWriter _writer = new(path, false, new UTF8Encoding(false));
        private readonly List<string> _preview = [];

        public List<ExternalSortFrame?> Frames { get; } = [];

        public void Write(string line, ExternalSortFrame? frame)
        {
            _writer.WriteLine(line);
            if (_preview.Count < LogLimit)
            {
                _preview.Add(line);
                Frames.Add(frame);
            }
            else if (_preview.Count == LogLimit)
            {
                _preview.Add($"На экране первые {LogLimit} действий. Полный лог можно скачать отдельным файлом.");
                Frames.Add(null);
            }
        }

        public string[] ToArray() => _preview.ToArray();
        public void Dispose() => _writer.Dispose();
    }

    public bool TryGetLog(string id, out string path)
    {
        path = "";
        if (!TryGetResult(id, out _, out _) || !_results.TryGetValue(id, out var item)) return false;
        path = Path.Combine(item.Directory, "operations.log");
        return File.Exists(path);
    }

    private static void TryDeleteDirectory(string? path)
    {
        try { if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private sealed record SortFile(string Path, string Directory, string OriginalName, DateTimeOffset ExpiresAt);
}
