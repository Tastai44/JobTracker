using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace JobTracker.Infrastructure.Persistence.Converters;

/// <summary>
/// Stores every <see cref="DateTime"/> as UTC and marks values read back as <see cref="DateTimeKind.Utc"/>.
/// Unspecified values are assumed to already be UTC (the domain uses the *Utc suffix for these properties).
/// </summary>
public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    v => v.Kind == DateTimeKind.Utc ? v
        : v.Kind == DateTimeKind.Local ? v.ToUniversalTime()
        : DateTime.SpecifyKind(v, DateTimeKind.Utc),
    v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
