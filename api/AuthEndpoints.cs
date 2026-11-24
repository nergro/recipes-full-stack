using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Recipes.Api;

public class AuthOptions
{
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
}

public record LoginRequest([Required] string Username, [Required] string Password);
public record UserResponse(string Username);

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapPost("/login", async Task<Results<Ok<UserResponse>, UnauthorizedHttpResult>> (
                LoginRequest request, IOptions<AuthOptions> options, HttpContext http, ILogger<Program> logger) =>
            {
                var auth = options.Value;
                var hasher = new PasswordHasher<string>();
                var passwordResult = hasher.VerifyHashedPassword(auth.Username, auth.PasswordHash, request.Password);
                var usernameOk = request.Username == auth.Username;

                if (!usernameOk || passwordResult == PasswordVerificationResult.Failed)
                {
                    logger.LogWarning("Failed login for {Username}", request.Username);
                    return TypedResults.Unauthorized();
                }

                var identity = new ClaimsIdentity(
                    [new Claim(ClaimTypes.Name, auth.Username)],
                    CookieAuthenticationDefaults.AuthenticationScheme);
                await http.SignInAsync(new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });

                return TypedResults.Ok(new UserResponse(auth.Username));
            })
            .AllowAnonymous()
            .RequireRateLimiting("login");

        group.MapPost("/logout", async (HttpContext http) =>
            {
                await http.SignOutAsync();
                return TypedResults.NoContent();
            })
            .AllowAnonymous();

        group.MapGet("/me", (ClaimsPrincipal user) => TypedResults.Ok(new UserResponse(user.Identity!.Name!)));
    }
}
