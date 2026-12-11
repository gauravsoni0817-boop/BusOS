using BusOS.Api.Auth;
using BusOS.Api.Data;
using BusOS.Api.Identity;
using BusOS.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace BusOS.Api.Controllers;

[ApiController]
[Route("api/auth")]
[EnableRateLimiting("auth")]
public sealed class AuthController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly RoleManager<ApplicationRole> _roles;
    private readonly TokenService _tokens;
    private readonly BusOsDbContext _db;
    private readonly IEmailDelivery _email;

    public AuthController(
        UserManager<ApplicationUser> users,
        SignInManager<ApplicationUser> signIn,
        RoleManager<ApplicationRole> roles,
        TokenService tokens,
        BusOsDbContext db,
        IEmailDelivery email)
    {
        _users = users;
        _signIn = signIn;
        _roles = roles;
        _tokens = tokens;
        _db = db;
        _email = email;
    }

    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(RegisterResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        if (await _users.FindByEmailAsync(request.Email) is not null)
        {
            return Conflict(new { message = "An account already exists for this email." });
        }

        foreach (var roleName in new[] { "Passenger", "Driver", "Owner", "SuperAdmin" })
        {
            if (!await _roles.RoleExistsAsync(roleName))
            {
                await _roles.CreateAsync(new ApplicationRole(roleName));
            }
        }

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = request.Email.Trim(),
            Email = request.Email.Trim(),
            DisplayName = request.DisplayName.Trim()
        };

        var result = await _users.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            return ValidationProblem(new ValidationProblemDetails(
                result.Errors
                    .GroupBy(x => x.Code)
                    .ToDictionary(x => x.Key, x => x.Select(y => y.Description).ToArray())));
        }

        await _users.AddToRoleAsync(user, "Passenger");

        var emailToken = await _users.GenerateEmailConfirmationTokenAsync(user);
        await _email.SendAsync(
            user.Email,
            "Verify your BusOS email",
            $"BusOS email verification token: {emailToken}",
            cancellationToken);

        await AddAuditAsync(null, null, "identity.register", "User", user.Id.ToString(), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, new RegisterResponse(user.Id, user.Email));
    }

    [HttpPost("verify-email")]
    [AllowAnonymous]
    public async Task<IActionResult> VerifyEmail(VerifyEmailRequest request)
    {
        var user = await _users.FindByEmailAsync(request.Email);
        if (user is null)
        {
            return BadRequest(new { message = "Email verification failed." });
        }

        var result = await _users.ConfirmEmailAsync(user, request.Token);
        return result.Succeeded
            ? Ok(new { message = "Email verified." })
            : BadRequest(new { message = "Email verification failed." });
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(MfaChallengeResponse), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var user = await _users.FindByEmailAsync(request.Email);
        if (user is null || !user.IsActive)
        {
            return Unauthorized(new { message = "Invalid email or password." });
        }

        var passwordResult = await _signIn.CheckPasswordSignInAsync(user, request.Password, true);
        if (!passwordResult.Succeeded)
        {
            return Unauthorized(new { message = "Invalid email or password." });
        }

        if (!await _users.IsEmailConfirmedAsync(user))
        {
            return Forbid();
        }

        if (await _users.GetTwoFactorEnabledAsync(user))
        {
            if (string.IsNullOrWhiteSpace(request.MfaCode))
            {
                return StatusCode(StatusCodes.Status403Forbidden,
                    new MfaChallengeResponse("two_factor", "A two-factor code is required."));
            }

            if (!await _users.VerifyTwoFactorTokenAsync(
                user,
                TokenOptions.DefaultAuthenticatorProvider,
                request.MfaCode))
            {
                return Unauthorized(new { message = "Invalid two-factor code." });
            }
        }

        Guid? tenantId = null;
        var membership = await _db.TenantMemberships
            .Where(x => x.UserId == user.Id && x.IsActive)
            .OrderBy(x => x.JoinedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

        if (membership is not null)
        {
            tenantId = membership.TenantId;
        }

        var deviceName = string.IsNullOrWhiteSpace(request.DeviceName)
            ? "Unknown device"
            : request.DeviceName.Trim();
        var issued = await _tokens.IssueAsync(
            user,
            tenantId,
            deviceName,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        await AddAuditAsync(user.Id, tenantId, "identity.login", "User", user.Id.ToString(), cancellationToken);
        return Ok(new AuthResponse(
            issued.AccessToken,
            issued.RefreshToken,
            issued.AccessExpires,
            issued.RefreshExpires));
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<IActionResult> Refresh(RefreshRequest request, CancellationToken cancellationToken)
    {
        var issued = await _tokens.RotateAsync(
            request.RefreshToken,
            string.IsNullOrWhiteSpace(request.DeviceName) ? "Unknown device" : request.DeviceName.Trim(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return issued is null
            ? Unauthorized(new { message = "Refresh session is invalid or revoked." })
            : Ok(new AuthResponse(
                issued.Value.AccessToken,
                issued.Value.RefreshToken,
                issued.Value.AccessExpires,
                issued.Value.RefreshExpires));
    }

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        var user = await _users.FindByEmailAsync(request.Email);
        if (user is not null)
        {
            var token = await _users.GeneratePasswordResetTokenAsync(user);
            await _email.SendAsync(
                user.Email!,
                "Reset your BusOS password",
                $"BusOS password reset token: {token}",
                cancellationToken);
        }

        return Ok(new { message = "If the account exists, password recovery instructions have been sent." });
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request)
    {
        var user = await _users.FindByEmailAsync(request.Email);
        if (user is null)
        {
            return BadRequest(new { message = "Password reset failed." });
        }

        var result = await _users.ResetPasswordAsync(user, request.Token, request.NewPassword);
        return result.Succeeded
            ? Ok(new { message = "Password reset." })
            : BadRequest(new { message = "Password reset failed." });
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        var userIdValue = User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value;
        if (!Guid.TryParse(userIdValue, out var userId))
        {
            return Unauthorized();
        }

        await _tokens.RevokeUserSessionsAsync(userId, cancellationToken);
        await AddAuditAsync(userId, null, "identity.logout", "User", userId.ToString(), cancellationToken);
        return NoContent();
    }

    [HttpGet("sessions")]
    [Authorize]
    public async Task<IActionResult> Sessions(CancellationToken cancellationToken)
    {
        var userIdValue = User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value;
        if (!Guid.TryParse(userIdValue, out var userId))
        {
            return Unauthorized();
        }

        var sessions = await _db.RefreshSessions
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .Select(x => new
            {
                x.Id,
                x.DeviceName,
                x.IpAddress,
                x.CreatedAtUtc,
                x.ExpiresAtUtc,
                IsActive = x.RevokedAtUtc == null && x.ExpiresAtUtc > DateTimeOffset.UtcNow
            })
            .ToListAsync(cancellationToken);

        return Ok(sessions);
    }

    [HttpDelete("sessions/{sessionId:guid}")]
    [Authorize]
    public async Task<IActionResult> RevokeSession(Guid sessionId, CancellationToken cancellationToken)
    {
        var userIdValue = User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value;
        if (!Guid.TryParse(userIdValue, out var userId))
        {
            return Unauthorized();
        }

        var session = await _db.RefreshSessions
            .SingleOrDefaultAsync(x => x.Id == sessionId && x.UserId == userId, cancellationToken);
        if (session is null)
        {
            return NotFound();
        }

        session.RevokedAtUtc ??= DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        await AddAuditAsync(userId, session.TenantId, "identity.session.revoke", "RefreshSession", session.Id.ToString(), cancellationToken);
        return NoContent();
    }

    private async Task AddAuditAsync(
        Guid? actorUserId,
        Guid? tenantId,
        string action,
        string entityType,
        string entityId,
        CancellationToken cancellationToken)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = actorUserId,
            TenantId = tenantId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
        });
        await _db.SaveChangesAsync(cancellationToken);
    }
}
