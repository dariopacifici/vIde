namespace VDev.Core;

/// <summary>Fuzzy matching leggero (sottosequenza, multi-token) per quick open e command palette.</summary>
public static class FuzzyMatcher
{
    /// <summary>
    /// Restituisce un punteggio maggiore di 0 se tutte le parole di <paramref name="query"/>
    /// compaiono come sottosequenza in <paramref name="candidate"/>; <c>null</c> altrimenti.
    /// </summary>
    public static double? Score(string? query, string? candidate)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return 0.01;
        }

        if (string.IsNullOrEmpty(candidate))
        {
            return null;
        }

        var tokens = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var total = 0.0;

        foreach (var token in tokens)
        {
            var tokenScore = ScoreToken(token, candidate);
            if (tokenScore is null)
            {
                return null;
            }

            total += tokenScore.Value;
        }

        // Bonus per match contiguo dell'intera query e per match nel nome del file.
        var lowerQuery = query.Trim().ToLowerInvariant();
        var lowerCandidate = candidate.ToLowerInvariant();
        var contiguous = lowerCandidate.IndexOf(lowerQuery, StringComparison.Ordinal);
        if (contiguous >= 0)
        {
            total += 12;
            if (contiguous == 0 || IsBoundary(candidate, contiguous))
            {
                total += 8;
            }
        }

        var lastSlash = candidate.LastIndexOfAny(['/', '\\']);
        var baseName = lastSlash >= 0 ? candidate[(lastSlash + 1)..] : candidate;
        if (baseName.StartsWith(lowerQuery, StringComparison.OrdinalIgnoreCase))
        {
            total += 22;
        }

        // Preferisce percorsi più corti a parità di qualità del match.
        total += Math.Max(0, 6 - candidate.Length / 24.0);
        return total;
    }

    private static double? ScoreToken(string token, string candidate)
    {
        var m = token.Length;
        var n = candidate.Length;
        if (m == 0)
        {
            return 0;
        }

        if (m > n)
        {
            return null;
        }

        var previous = new double[n];
        var current = new double[n];
        Array.Fill(previous, double.NegativeInfinity);

        for (var i = 0; i < m; i++)
        {
            Array.Fill(current, double.NegativeInfinity);
            var tokenChar = token[i];
            var any = false;

            for (var j = 0; j < n; j++)
            {
                if (!CharEquals(candidate[j], tokenChar) || j < i)
                {
                    continue;
                }

                var charScore = 4.0;
                if (char.IsUpper(tokenChar) && candidate[j] == tokenChar)
                {
                    charScore += 0.5;
                }

                if (IsBoundary(candidate, j))
                {
                    charScore += 9;
                }

                if (i == 0)
                {
                    current[j] = charScore - j * 0.08;
                    any = true;
                    continue;
                }

                var best = double.NegativeInfinity;
                var bestAt = -1;
                for (var k = i - 1; k < j; k++)
                {
                    if (double.IsNegativeInfinity(previous[k]))
                    {
                        continue;
                    }

                    var gap = j - k - 1;
                    var transition = gap == 0 ? 9.0 : -Math.Min(gap, 8) * 0.35;
                    var value = previous[k] + transition;
                    if (value > best)
                    {
                        best = value;
                        bestAt = k;
                    }
                }

                if (bestAt >= 0)
                {
                    current[j] = best + charScore;
                    any = true;
                }
            }

            if (!any)
            {
                return null;
            }

            (previous, current) = (current, previous);
        }

        var result = double.NegativeInfinity;
        for (var j = m - 1; j < n; j++)
        {
            result = Math.Max(result, previous[j]);
        }

        return double.IsNegativeInfinity(result) ? null : result;
    }

    private static bool CharEquals(char a, char b) =>
        char.ToLowerInvariant(a) == char.ToLowerInvariant(b);

    private static bool IsBoundary(string text, int index)
    {
        if (index <= 0)
        {
            return true;
        }

        var prev = text[index - 1];
        var curr = text[index];
        if (prev is '/' or '\\' or '_' or '-' or '.' or ' ' or ':')
        {
            return true;
        }

        return char.IsLower(prev) && char.IsUpper(curr);
    }
}
