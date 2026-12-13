using Microsoft.AspNetCore.Mvc;
using SpotifyBasicApi2025.Models;
using SpotifyBasicApi2025.Services;

namespace SpotifyBasicApi2025.Controllers
{
    [Route("api/auth")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly AuthService _authService;
        private readonly TokenManagerService _tokenManager;
        private readonly UserService _userService;

        public AuthController(AuthService authService, TokenManagerService tokenManager, UserService userService)
        {
            _authService = authService;
            _tokenManager = tokenManager;
            _userService = userService;
        }

        [HttpGet("login")]
        public ActionResult<string> Login()
        {
            var authUrl = _authService.GetAuthorizationUrl();
            return Ok(new { authUrl });
        }

        // Nowy endpoint do wymiany kodu odbieranego przez frontend na tokeny po stronie API
        [HttpPost("exchange-code")]
        public async Task<IActionResult> ExchangeCode([FromBody] string code)
        {
            if (string.IsNullOrWhiteSpace(code))
                return BadRequest("Brak kodu autoryzacji");

            var token = await _authService.ExchangeCodeForTokenAsync(code);

            if (token == null)
            {
                return BadRequest("Nie udało się wymienić kodu na tokeny");
            }

            await _userService.GetCurrentUserIdAsync();

            // Token pozostaje w zaszyfrowanym HttpOnly cookie sesji; nie zwracamy go do JavaScript.
            return Ok(new { authenticated = true, expiresAt = _tokenManager.GetExpiresAt() });
        }

        [HttpPost("refresh")]
        public async Task<IActionResult> RefreshToken([FromBody] string refreshToken)
        {
            if (string.IsNullOrEmpty(refreshToken))
            {
                return BadRequest("Brak refresh token");
            }

            var tokenResponse = await _authService.RefreshTokenAsync(refreshToken);

            if (tokenResponse == null)
                return BadRequest("Nie udało się odświeżyć tokenu");

            return Ok(new { authenticated = true, expiresAt = _tokenManager.GetExpiresAt() });
        }

        [HttpPost("refresh-current")]
        public async Task<IActionResult> RefreshCurrentToken()
        {
            var tokenResponse = await _authService.RefreshCurrentTokenAsync();

            if (tokenResponse == null)
                return BadRequest("Brak zapisanego refresh token lub nie udało się odświeżyć tokenu");

            return Ok(new { authenticated = true, expiresAt = _tokenManager.GetExpiresAt() });
        }

        [HttpGet("current-token")]
        public IActionResult GetCurrentToken()
        {
            var token = _tokenManager.GetCurrentToken();

            if (token == null)
                return NotFound("Brak zapisanego tokenu");

            return Ok(new { authenticated = true, expiresAt = _tokenManager.GetExpiresAt() });
        }

        [HttpDelete("clear-token")]
        public ActionResult ClearToken()
        {
            _tokenManager.ClearToken();
            return Ok("Token został wyczyszczony");
        }
    }

    [Route("callback")]
    [ApiController]
    public class CallbackController : ControllerBase
    {
        private readonly AuthService _authService;
        private readonly UserService _userService;

        public CallbackController(AuthService authService, UserService userService)
        {
            _authService = authService;
            _userService = userService;
        }

        [HttpGet]
        public async Task<IActionResult> Callback(string code, string state)
        {
            try
            {
                if (string.IsNullOrEmpty(code))
                {
                    return BadRequest("Brak kodu autoryzacji");
                }

                // Wymień kod na tokeny
                var tokenResponse = await _authService.ExchangeCodeForTokenAsync(code);

                if (tokenResponse == null)
                {
                    return BadRequest("Nie udało się uzyskać tokenów");
                }

                var userProfile = await _userService.GetVerifiedSpotifyProfileAsync();
                return Ok(new { message = "Autoryzacja zakończona pomyślnie", user = userProfile });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Błąd podczas callback: {ex.Message}");
                return StatusCode(500, "Wystąpił błąd podczas autoryzacji");
            }
        }
    }
}
