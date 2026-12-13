using Microsoft.AspNetCore.Mvc;
using SpotifyBasicApi2025.Models;
using SpotifyBasicApi2025.Services;

namespace SpotifyBasicApi2025.Controllers;

[ApiController]
[Route("api/admin/spotify-accounts")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SpotifyAccountsAdminController(
    AppUserAuthService appUserAuthService,
    UserService userService,
    SpotifyAccountAdminService accounts) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<SpotifyAccountAdminModel>>> GetAccounts(CancellationToken ct)
    {
        try { await appUserAuthService.RequireAdministratorAsync(); }
        catch (UnauthorizedAccessException ex) { return Unauthorized(ex.Message); }

        var currentSpotifyId = await userService.GetCurrentUserIdAsync();
        return Ok(await accounts.GetAccountsAsync(currentSpotifyId, ct));
    }

    [HttpGet("{spotifyId}/tags")]
    public async Task<ActionResult<List<SpotifyAccountTagCount>>> GetTags(string spotifyId, CancellationToken ct)
    {
        try { await appUserAuthService.RequireAdministratorAsync(); }
        catch (UnauthorizedAccessException ex) { return Unauthorized(ex.Message); }

        var currentSpotifyId = await userService.GetCurrentUserIdAsync();
        var tags = await accounts.GetTagsAsync(spotifyId, currentSpotifyId, ct);
        return tags == null ? NotFound() : Ok(tags);
    }
}
