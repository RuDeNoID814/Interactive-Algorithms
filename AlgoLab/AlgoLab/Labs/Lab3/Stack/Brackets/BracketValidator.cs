namespace AlgoLab.Labs.Lab3.Stack.Brackets;

public static class BracketValidator
{
    public sealed record BracketStep(int Pos, char Ch, string Action, string StackState);

    public const int MaxTraceSteps = 300;
    public const int MaxShownStackValues = 32;
    public const int MaxTextLength = 200_000;

    public sealed record BracketResult(bool Balanced, string Message, List<BracketStep> Steps)
    {
        public bool TraceTruncated { get; init; }
    }

    public static BracketResult CheckBrackets(string text)
    {
        if (text.Length > MaxTextLength)
            return new(false, "Используйте текст до 200 000 символов.", new());

        const string open = "([{", close = ")]}";
        var stack = new MyStack<(char ch, int pos)>();
        var steps = new List<BracketStep>();

        bool truncated = false;
        string State() => "[ " + (stack.Count > MaxShownStackValues ? "… " : "")
            + string.Join(" ", stack.TopValues(MaxShownStackValues).Reverse().Select(x => x.ch)) + " ]";

        void Record(int pos, char ch, string action)
        {
            if (steps.Count < MaxTraceSteps) steps.Add(new(pos, ch, action, State()));
            else truncated = true;
        }
        BracketResult Result(bool balanced, string message) =>
            new(balanced, message, steps) { TraceTruncated = truncated };

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            int oi = open.IndexOf(c), ci = close.IndexOf(c);
            if (oi >= 0)
            {
                stack.Push((c, i));
                Record(i + 1, c, "Push");
            }
            else if (ci >= 0)
            {
                if (stack.IsEmpty())
                {
                    Record(i + 1, c, "Ошибка: нет открывающей");
                    return Result(false, $"Лишняя «{c}» в позиции {i + 1}: стек пуст.");
                }
                var (top, tpos) = stack.Pop();
                if (open.IndexOf(top) != ci)
                {
                    Record(i + 1, c, $"Ошибка: ожидалась закрывающая для «{top}»");
                    return Result(false, $"Позиция {i + 1}: «{c}» не соответствует «{top}» из позиции {tpos + 1}.");
                }
                Record(i + 1, c, $"Pop (пара «{top}»)");
            }
        }

        if (!stack.IsEmpty())
        {
            var (top, tpos) = stack.Top();
            return Result(false, $"Не закрыта «{top}» из позиции {tpos + 1}.");
        }
        return Result(true, "Скобки расставлены правильно.");
    }
}
