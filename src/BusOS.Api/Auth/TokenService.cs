using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using BusOS.Api.Data;
using BusOS.Api.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace BusOS.Api.Auth;

public sealed class TokenService
{
    private readonly JwtOptions _options;
    private readonly BusOsDbContext _db;
    private readonly UserManager<ApplicationUser> _users;

    public TokenService(
        IOptions<JwtOptions> options,
        BusOsDbContext db,
        UserManager<ApplicationUser> users)
    {
        _options = options.Value;
        _db = db;
        _users = users;
    }

    public async Task<(string AccessToken, string RefreshToken, DateTimeOffset AccessExpires, DateTimeOffset RefreshExpires)> IssueAsync(
        ApplicationUser user,
        Guid? tenantId,
        string deviceName,
        string? ipAddress,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.SigningKey) ||
            Encoding.UTF8.GetByteCount(_options.SigningKey) < 32)
        {
            throw new InvalidOperationException(
                "Jwt:SigningKey must be configured with at least 32 bytes through environment variables.");
        }

        var now = DateTimeOffset.UtcNow;
        var accessExpires = now.AddMinutes(_options.AccessTokenMinutes);
        var refreshExpires = now.AddDays(_options.RefreshTokenDays);
        var refreshToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(64)).ToLowerInvariant();

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.UniqueName, user.UserName ?? user.Email ?? string.Empty),
            new(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("tenant_id", tenantId?.ToString() ?? string.Empty)
        };

        var roleNames = (await _users.GetRolesAsync(user)).ToList();

        foreach (var role in roleNames)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        if (tenantId is not null)
        {
            var membershipRoles = await _db.TenantMemberships
                .Where(x => x.UserId == user.Id &&
                            x.TenantId == tenantId &&
                            x.IsActive)
                .Select(x => x.RoleName)
                .Distinct()
                .ToListAsync(cancellationToken);

            foreach (var role in membershipRoles)
            {
                claims.Add(new Claim(ClaimTypes.Role, role));
                if (!roleNames.Contains(role, StringComparer.OrdinalIgnoreCase))
                {
                    roleNames.Add(role);
                }
            }
        }

        foreach (var claim in await _users.GetClaimsAsync(user))
        {
            claims.Add(new Claim(claim.Type, claim.Value));
        }

        var roleClaims = await _db.RoleClaims
            .Join(_db.Roles,
                roleClaim => roleClaim.RoleId,
                role => role.Id,
                (roleClaim, role) => new { roleClaim.ClaimType, roleClaim.ClaimValue, role.Name })
            .Where(x => x.Name != null && roleNames.Contains(x.Name!))
            .ToListAsync(cancellationToken);

        foreach (var claim in roleClaims)
        {
            if (!string.IsNullOrWhiteSpace(claim.ClaimType) &&
                !string.IsNullOrWhiteSpace(claim.ClaimValue))
            {
                claims.Add(new Claim(claim.ClaimType, claim.ClaimValue));
            }
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var jwt = new JwtSecurityToken(
            _options.Issuer,
            _options.Audience,
            claims,
            now.UtcDateTime,
            accessExpires.UtcDateTime,
            credentials);

        var session = new RefreshSession
        {
            UserId = user.Id,
            TenantId = tenantId,
            TokenHash = Hash(refreshToken),
            DeviceName = deviceName,
            IpAddress = ipAddress,
            ExpiresAtUtc = refreshExpires
        };

        _db.RefreshSessions.Add(session);
        await _db.SaveChangesAsync(cancellationToken);

        return (new JwtSecurityTokenHandler().WriteToken(jwt), refreshToken, accessExpires, refreshExpires);
    }

    public async Task<(string AccessToken, string RefreshToken, DateTimeOffset AccessExpires, DateTimeOffset RefreshExpires)?> RotateAsync(
        string refreshToken,
        string deviceName,
        string? ipAddress,
        CancellationToken cancellationToken)
    {
        var hash = Hash(refreshToken);
        var session = await _db.RefreshSessions
            .Include(x => x.User)
            .SingleOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);

        if (session is null || session.User is null || session.RevokedAtUtc is not null ||
            session.ExpiresAtUtc <= DateTimeOffset.UtcNow)
        {
            if (session is not null)
            {
                await RevokeUserSessionsAsync(session.UserId, cancellationToken);
            }
            return null;
        }

        if (!session.User.IsActive)
        {
            return null;
        }

        var issued = await IssueAsync(session.User, session.TenantId, deviceName, ipAddress, cancellationToken);
        var replacement = await _db.RefreshSessions
            .Where(x => x.UserId == session.UserId && x.TokenHash == Hash(issued.RefreshToken))
            .SingleAsync(cancellationToken);

        session.RevokedAtUtc = DateTimeOffset.UtcNow;
        session.ReplacedBySessionId = replacement.Id;
        await _db.SaveChangesAsync(cancellationToken);

        return issued;
    }

    public async Task RevokeUserSessionsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var activeSessions = await _db.RefreshSessions
            .Where(x => x.UserId == userId && x.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        foreach (var session in activeSessions)
        {
            session.RevokedAtUtc = DateTimeOffset.UtcNow;
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    private static string Hash(string token)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
