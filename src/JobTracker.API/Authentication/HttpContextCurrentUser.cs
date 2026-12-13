using JobTracker.Application.Common.Interfaces;
using Microsoft.IdentityModel.JsonWebTokens;

namespace JobTracker.API.Authentication;

/// <summary>Reads the current user's id from the <c>sub</c> claim of the validated access token.</summary>
public sealed class HttpContextCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public Guid? UserId
    {
        get
        {
            var user = httpContextAccessor.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated != true)
                return null;

            return Guid.TryParse(user.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id) ? id : null;
        }
    }
}
