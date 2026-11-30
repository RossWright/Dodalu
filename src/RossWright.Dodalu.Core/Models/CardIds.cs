using System.Globalization;

namespace RossWright.Dodalu.Core.Models;

/// <summary>
/// Stable numeric card ids: zero-padded to at least 5 digits (<c>00001</c>).
/// </summary>
public static class CardIds
{
    public const int MinWidth = 5;

    public static string Format(int number)
    {
        if (number < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(number), "Card numbers must be >= 1.");
        }

        return number.ToString($"D{MinWidth}", CultureInfo.InvariantCulture);
    }

    public static bool TryParseNumber(string? id, out int number)
    {
        number = 0;
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        var trimmed = id.Trim().TrimStart('#');
        if (trimmed.Length == 0 || !trimmed.All(char.IsAsciiDigit))
        {
            return false;
        }

        return int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out number)
            && number > 0;
    }

    /// <summary>
    /// Ensures <see cref="DodaluState.NextCardNumber"/> is at least one past the highest
    /// card number already on the board.
    /// </summary>
    public static void EnsureCounter(DodaluState board)
    {
        ArgumentNullException.ThrowIfNull(board);
        board.Cards ??= [];

        var maxExisting = 0;
        foreach (var card in board.Cards)
        {
            if (TryParseNumber(card.Id, out var parsed) && parsed > maxExisting)
            {
                maxExisting = parsed;
            }
        }

        var minNext = maxExisting + 1;
        if (board.NextCardNumber < minNext)
        {
            board.NextCardNumber = minNext;
        }

        if (board.NextCardNumber < 1)
        {
            board.NextCardNumber = 1;
        }
    }

    /// <summary>
    /// Atomically (within a board update) takes the next number, advances the counter,
    /// and returns the formatted id. Skips any id that somehow already exists.
    /// </summary>
    public static string AllocateNextId(DodaluState board)
    {
        EnsureCounter(board);
        var number = board.NextCardNumber;
        string id;
        do
        {
            id = Format(number);
            number++;
        }
        while (board.Cards.Any(card =>
            string.Equals(card.Id, id, StringComparison.OrdinalIgnoreCase)));

        board.NextCardNumber = number;
        return id;
    }
}
