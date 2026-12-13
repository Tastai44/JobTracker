using JobTracker.Domain.Common;

namespace JobTracker.Domain.Entities;

/// <summary>
/// An employer the user applies to. Job applications reference a company by id.
/// Each company belongs to one user (its owner), and names are unique per owner.
/// </summary>
public class Company : BaseEntity
{
    public const int NameMaxLength = 200;
    public const int WebsiteMaxLength = 2048;
    public const int IndustryMaxLength = 100;
    public const int LocationMaxLength = 200;
    public const int NotesMaxLength = 4000;

    /// <summary>The user who owns this company. Set once at creation.</summary>
    public Guid OwnerId { get; private set; }

    public string Name { get; private set; } = null!;

    /// <summary>Upper-cased name, used to keep company names unique regardless of case.</summary>
    public string NormalizedName { get; private set; } = null!;

    public string? Website { get; private set; }
    public string? Industry { get; private set; }
    public string? Location { get; private set; }
    public string? Notes { get; private set; }

    private Company() { } // EF Core

    public static Company Create(
        Guid ownerId,
        string name,
        string? website = null,
        string? industry = null,
        string? location = null,
        string? notes = null)
    {
        var company = new Company { OwnerId = Guard.RequiredId(ownerId, nameof(OwnerId)) };
        company.Apply(name, website, industry, location, notes);
        return company;
    }

    public static string Normalize(string name) => name.Trim().ToUpperInvariant();

    public void Update(string name, string? website, string? industry, string? location, string? notes)
    {
        Apply(name, website, industry, location, notes);
        Touch();
    }

    private void Apply(string name, string? website, string? industry, string? location, string? notes)
    {
        Name = Guard.Required(name, nameof(Name), NameMaxLength);
        NormalizedName = Normalize(Name);
        Website = Guard.OptionalHttpUrl(website, nameof(Website));
        Industry = Guard.Optional(industry, nameof(Industry), IndustryMaxLength);
        Location = Guard.Optional(location, nameof(Location), LocationMaxLength);
        Notes = Guard.Optional(notes, nameof(Notes), NotesMaxLength);
    }
}
