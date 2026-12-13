namespace JobTracker.Application.Common.Models;

/// <summary>
/// Builds LIKE patterns for case-insensitive "contains" searches. Searches compare upper-cased values, e.g.
/// <c>EF.Functions.Like(x.Column.ToUpper(), SearchPattern.Contains(term), SearchPattern.Escape)</c>, which PostgreSQL
/// can answer from a trigram (pg_trgm) index on <c>upper(column)</c>.
/// </summary>
public static class SearchPattern
{
    public const string Escape = "\\";

    /// <summary>
    /// <c>%TERM%</c> with the term trimmed, upper-cased and its LIKE wildcards escaped, so <c>%</c> and <c>_</c>
    /// typed by the user match literally.
    /// </summary>
    public static string Contains(string term)
    {
        var escaped = term.Trim().ToUpperInvariant()
            .Replace(Escape, Escape + Escape)
            .Replace("%", Escape + "%")
            .Replace("_", Escape + "_");
        return $"%{escaped}%";
    }
}
