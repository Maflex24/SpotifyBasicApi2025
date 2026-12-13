using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Primitives;
using SpotifyBasicApi2025.Models;

namespace SpotifyBasicApi2025.Services;

/// <summary>Token Spotify zaszyfrowany w HttpOnly cookie konkretnej sesji przeglądarki.</summary>
public class TokenManagerService
{
    private const string CookieName = "spotify_library_session";
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IDataProtector _protector;
    private readonly SemaphoreSlim _userIdentityLoadLock = new(1, 1);

    public readonly record struct UserSessionSnapshot(long Version, string? CachedSpotifyUserId, DateTime? PendingLoginAtUtc);

    private sealed record ProtectedSession
    {
        public SpotifyTokenResponse Token { get; init; } = new();
        public DateTimeOffset ExpiresAtUtc { get; init; }
        public long Version { get; init; }
        public string? CachedSpotifyUserId { get; init; }
        public DateTime? PendingLoginAtUtc { get; init; }
    }

    public TokenManagerService(IHttpContextAccessor httpContextAccessor, IDataProtectionProvider dataProtectionProvider)
    {
        _httpContextAccessor = httpContextAccessor;
        _protector = dataProtectionProvider.CreateProtector("SpotifyBasicApi2025.TokenSession.v1");
    }

    public SpotifyTokenResponse? GetCurrentToken() => ReadSession()?.Token;

    public void SetToken(SpotifyTokenResponse token, DateTime? loginAtUtc = null, string? refreshedWith = null)
    {
        var context = _httpContextAccessor.HttpContext ?? throw new InvalidOperationException("Sesja Spotify wymaga żądania HTTP.");
        lock (context)
        {
            var previous = ReadSession();
            var currentSessionRefresh = refreshedWith != null && refreshedWith == previous?.Token.RefreshToken;
            WriteSession(context, new ProtectedSession
            {
                Token = token,
                ExpiresAtUtc = DateTimeOffset.UtcNow.AddSeconds(token.ExpiresIn),
                Version = (previous?.Version ?? 0) + 1,
                CachedSpotifyUserId = currentSessionRefresh ? previous?.CachedSpotifyUserId : null,
                PendingLoginAtUtc = currentSessionRefresh ? previous?.PendingLoginAtUtc : loginAtUtc
            });
        }
    }

    public void ClearToken()
    {
        var context = _httpContextAccessor.HttpContext;
        if (context == null) return;
        lock (context)
        {
            context.Items[typeof(ProtectedSession)] = null;
            context.Response.Cookies.Delete(CookieName, new CookieOptions { Path = "/", SameSite = SameSiteMode.Lax });
        }
    }
    public bool HasValidToken() => !string.IsNullOrWhiteSpace(GetCurrentToken()?.AccessToken);
    public string? GetAccessToken() => GetCurrentToken()?.AccessToken;
    public string? GetRefreshToken() => GetCurrentToken()?.RefreshToken;

    public bool IsExpiringSoon(int seconds = 60)
    {
        var session = ReadSession();
        return session != null && DateTimeOffset.UtcNow.AddSeconds(seconds) >= session.ExpiresAtUtc;
    }

    public DateTimeOffset? GetExpiresAt() => ReadSession()?.ExpiresAtUtc;

    public UserSessionSnapshot? GetUserSessionSnapshot()
    {
        var session = ReadSession();
        return session == null || string.IsNullOrWhiteSpace(session.Token.AccessToken)
            ? null : new UserSessionSnapshot(session.Version, session.CachedSpotifyUserId, session.PendingLoginAtUtc);
    }

    public bool IsSessionCurrent(long version)
    {
        var session = ReadSession();
        return session != null && !string.IsNullOrWhiteSpace(session.Token.AccessToken) && session.Version == version;
    }

    public bool TryCacheSpotifyUserId(long version, string spotifyUserId)
    {
        var context = _httpContextAccessor.HttpContext;
        if (context == null) return false;
        lock (context)
        {
            var session = ReadSession();
            if (session == null || string.IsNullOrWhiteSpace(session.Token.AccessToken) || session.Version != version) return false;
            WriteSession(context, session with { CachedSpotifyUserId = spotifyUserId, PendingLoginAtUtc = null });
            return true;
        }
    }

    public Task WaitForUserIdentityLoadAsync() => _userIdentityLoadLock.WaitAsync();
    public void ReleaseUserIdentityLoad() => _userIdentityLoadLock.Release();

    private ProtectedSession? ReadSession()
    {
        var context = _httpContextAccessor.HttpContext;
        if (context == null) return null;
        lock (context)
        {
            if (context.Items.TryGetValue(typeof(ProtectedSession), out var cached)) return cached as ProtectedSession;

            var value = context.Request.Cookies[CookieName];
            ProtectedSession? session = null;
            if (!string.IsNullOrWhiteSpace(value))
            {
                try { session = JsonSerializer.Deserialize<ProtectedSession>(_protector.Unprotect(value)); }
                catch { }
            }
            context.Items[typeof(ProtectedSession)] = session;
            return session;
        }
    }

    private void WriteSession(HttpContext context, ProtectedSession session)
    {
        context.Items[typeof(ProtectedSession)] = session;
        var headers = context.Response.Headers;
        if (headers.SetCookie.Count > 0)
        {
            // OAuth exchange and profile verification can update the same cookie in one response.
            headers.SetCookie = new StringValues(headers.SetCookie
                .Where(cookie => cookie?.StartsWith(CookieName + "=", StringComparison.Ordinal) != true).ToArray());
        }
        context.Response.Cookies.Append(CookieName, _protector.Protect(JsonSerializer.Serialize(session)), new CookieOptions
        {
            HttpOnly = true,
            Secure = context.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            Expires = DateTimeOffset.UtcNow.AddDays(30),
            IsEssential = true
        });
    }
}
