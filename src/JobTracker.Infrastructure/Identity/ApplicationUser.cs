using Microsoft.AspNetCore.Identity;

namespace JobTracker.Infrastructure.Identity;

/// <summary>An account that signs in to the API. Its user name is its email address.</summary>
public class ApplicationUser : IdentityUser<Guid>
{
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
