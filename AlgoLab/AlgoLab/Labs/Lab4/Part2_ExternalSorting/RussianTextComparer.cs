namespace AlgoLab.Labs.Lab4.Part2_ExternalSorting;

/// <summary>
/// Сравнение строк по русскому алфавиту, не зависящее от настроек системы.
/// </summary>
/// <remarks>
/// Обычное посимвольное сравнение (Ordinal) ставит «ё» после «я», а заглавные буквы
/// перед строчными, поэтому «ёлка» оказывалась после «яблока». Здесь «ё» стоит между
/// «е» и «ж», а регистр не учитывается: «Берёза» и «берёза» считаются равными ключами,
/// и устойчивая сортировка оставляет их в исходном порядке.
/// Результат не зависит от культуры браузера или сервера, поэтому воспроизводим.
/// </remarks>
public static class RussianTextComparer
{
    /// <summary>Сравнивает две строки: меньше нуля, ноль или больше нуля.</summary>
    public static int Compare(string? left, string? right)
    {
        left ??= "";
        right ??= "";

        int length = Math.Min(left.Length, right.Length);

        for (int i = 0; i < length; i++)
        {
            int a = Weight(left[i]);
            int b = Weight(right[i]);

            if (a != b) return a < b ? -1 : 1;
        }

        // Все общие символы совпали: короче — меньше.
        return left.Length.CompareTo(right.Length);
    }

    /// <summary>
    /// «Вес» символа для сравнения. Вес буквы удвоен, чтобы между «е» и «ж»
    /// нашлось свободное место для «ё».
    /// </summary>
    private static int Weight(char symbol)
    {
        char lower = char.ToLowerInvariant(symbol);

        return lower == '\u0451' // ё
            ? '\u0435' * 2 + 1   // между е (2·е) и ж (2·ж)
            : lower * 2;
    }
}
