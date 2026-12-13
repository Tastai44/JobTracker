namespace JobTracker.Infrastructure.Persistence.Configurations;

/// <summary>Enums are stored as readable strings; check constraints keep the column to known names.</summary>
internal static class EnumCheck
{
    public const int MaxLength = 32;

    public static string Sql(string column, IEnumerable<string> names) =>
        $"{column} IN ({string.Join(", ", names.Select(n => $"'{n}'"))})";
}
