using System.Security.Claims;
using GuildSaber.Api.Features.Guilds.Members;
using GuildSaber.Database.Contexts.Server;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.Auth.Authorization;

/// <summary>
/// Hydrates the current user's claims with guild permissions based on their player ID.
/// </summary>
public class GuildPermissionClaimTransformer(ServerDbContext dbContext, IHttpContextAccessor httpContextAccessor)
    : IClaimsTransformation
{
    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity is not ClaimsIdentity { IsAuthenticated: true } identity ||
            identity.HasClaim(c => c.Type.StartsWith(AuthConstants.GuildPermissionClaimPrefix)) ||
            identity.FindFirst(AuthConstants.PlayerIdClaimType) is not { } claim ||
            !PlayerId.TryParse(claim.Value, out var playerId))
            return principal;

        var player = await dbContext.Players
            .Where(x => x.Id == playerId)
            .Select(x => new
            {
                x.IsManager,
                Memberships = x.Members.AsQueryable()
                    .Where(MemberService.ActiveMember)
                    .Where(m => m.Permissions != EPermission.None)
                    .Select(m => new { m.GuildId, m.Permissions })
                    .ToArray()
            })
            .FirstOrDefaultAsync(httpContextAccessor.HttpContext?.RequestAborted ?? default);
        if (player is null) return principal;

        if (player.IsManager && !identity.HasClaim(ClaimTypes.Role, AuthConstants.ManagerRole))
            identity.AddClaim(new Claim(ClaimTypes.Role, AuthConstants.ManagerRole));

        foreach (var member in player.Memberships)
            identity.AddClaim(new Claim(AuthConstants.GuildPermissionClaimType(member.GuildId.ToString()),
                ((int)member.Permissions).ToString()));

        return principal;
    }
}