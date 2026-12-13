using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SpotifyBasicApi2025.Entities.Context;
using SpotifyBasicApi2025.Services;

namespace SpotifyBasicApi2025.Controllers;

[ApiController]
[Route("api/spotify/activity")]
public sealed class SpotifyActivityController(
    UserService userService,
    TokenManagerService tokenManager,
    AuthService authService,
    DatabaseContext context,
    TimeProvider timeProvider) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Record(CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        if (tokenManager.GetExpiresAt() is not { } expiresAt)
            return Unauthorized();
        if (expiresAt <= now && await authService.RefreshCurrentTokenAsync() == null)
            return Unauthorized();

        var userId = await userService.GetCurrentUserIdAsync();
        if (userId == null)
            return Unauthorized();

        var day = DateOnly.FromDateTime(now.UtcDateTime);
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO `SpotifyActivityDays` (`UserId`, `DayUtc`, `LastUsedAtUtc`)
            VALUES ({userId}, {day}, {now.UtcDateTime})
            ON DUPLICATE KEY UPDATE `LastUsedAtUtc` = GREATEST(`LastUsedAtUtc`, {now.UtcDateTime})
            """, ct);
        return NoContent();
    }
}
