using System.Text;

namespace AlgoLab.Labs.Lab4.Part2_ExternalSorting;

internal static class CsvRecords
{
    public static char DetectDelimiter(string header)
    {
        int semicolons = 0, commas = 0, tabs = 0;
        bool quoted = false;
        foreach (char symbol in header)
        {
            if (symbol == '"')
                quoted = !quoted;
            else if (!quoted)
            {
                if (symbol == ';') semicolons++;
                else if (symbol == ',') commas++;
                else if (symbol == '\t') tabs++;
            }
        }

        if (tabs > semicolons && tabs > commas) return '\t';
        return semicolons > commas ? ';' : ',';
    }

    public static List<string> Parse(string record, char delimiter)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        bool quoted = false;
        bool closedQuote = false;
        for (int i = 0; i < record.Length; i++)
        {
            char symbol = record[i];
            if (symbol == '\0')
                throw new InvalidDataException("Запись CSV содержит нулевой символ.");

            if (quoted)
            {
                if (symbol != '"')
                    field.Append(symbol);
                else if (i + 1 < record.Length && record[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else
                {
                    quoted = false;
                    closedQuote = true;
                }
            }
            else if (symbol == delimiter)
            {
                fields.Add(field.ToString());
                field.Clear();
                closedQuote = false;
            }
            else if (closedQuote)
            {
                throw new InvalidDataException("После закрывающей кавычки CSV ожидается разделитель.");
            }
            else if (symbol == '"')
            {
                if (field.Length != 0)
                    throw new InvalidDataException("Кавычка в CSV должна стоять в начале поля.");
                quoted = true;
            }
            else
            {
                field.Append(symbol);
            }
        }

        if (quoted)
            throw new InvalidDataException("В записи CSV не закрыта кавычка.");
        fields.Add(field.ToString());
        return fields;
    }
}

/// <summary>Читает логические записи и сохраняет переносы внутри полей в кавычках.</summary>
internal sealed class CsvRecordReader(TextReader source)
{
    private readonly char[] _buffer = new char[4096];
    private int _position;
    private int _length;
    private bool _skipLineFeed;

    public async ValueTask<string?> ReadAsync(CancellationToken token = default)
    {
        var record = new StringBuilder();
        bool quoted = false;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (_position == _length)
            {
                _length = await source.ReadAsync(_buffer.AsMemory(), token);
                _position = 0;
                if (_length == 0)
                {
                    if (quoted)
                        throw new InvalidDataException("В записи CSV не закрыта кавычка.");
                    return record.Length == 0 ? null : record.ToString();
                }
            }

            while (_position < _length)
            {
                char symbol = _buffer[_position++];
                if (_skipLineFeed)
                {
                    _skipLineFeed = false;
                    if (symbol == '\n') continue;
                }

                // Двойная кавычка меняет состояние дважды и оставляет поле открытым.
                if (symbol == '"') quoted = !quoted;
                if (!quoted && symbol is ('\r' or '\n'))
                {
                    _skipLineFeed = symbol == '\r';
                    return record.ToString();
                }

                record.Append(symbol);
            }
        }
    }
}
