using System.Net;
using System.Net.Http.Json;

namespace Recipes.Api.Tests;

public class AuthTests(RecipesApiFactory factory) : IClassFixture<RecipesApiFactory>
{
    [Fact]
    public async Task Recipes_require_login()
    {
        var anonymous = factory.CreateClient();

        var response = await anonymous.GetAsync("/api/recipes");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Photos_require_login()
    {
        var anonymous = factory.CreateClient();

        var response = await anonymous.GetAsync("/photos/anything.jpg");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Health_is_public()
    {
        var response = await factory.CreateClient().GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Spa_pages_are_public()
    {
        var response = await factory.CreateClient().GetAsync("/recipes/1");

        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(RecipesApiFactory.Username, "wrong password")]
    [InlineData("someone-else", RecipesApiFactory.Password)]
    public async Task Wrong_credentials_return_401_and_no_cookie(string username, string password)
    {
        var client = factory.CreateClient();

        var login = await client.LoginAsync(username, password, ensureSuccess: false);
        var me = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        Assert.False(login.Headers.Contains("Set-Cookie"));
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Fact]
    public async Task Login_then_me_returns_the_user_and_logout_ends_it()
    {
        var client = factory.CreateClient();

        await client.LoginAsync();
        var me = await client.GetFromJsonAsync<UserResponse>("/api/auth/me");
        var recipes = await client.GetAsync("/api/recipes");

        await client.PostAsync("/api/auth/logout", null);
        var afterLogout = await client.GetAsync("/api/recipes");

        Assert.Equal(RecipesApiFactory.Username, me!.Username);
        Assert.Equal(HttpStatusCode.OK, recipes.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);
    }

    [Fact]
    public async Task Auth_cookie_is_httponly_and_samesite_strict()
    {
        var login = await factory.CreateClient().LoginAsync();

        var cookie = Assert.Single(login.Headers.GetValues("Set-Cookie"), c => c.StartsWith("recipes.auth="));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
    }
}

// Its own class, so its own factory and rate limiter: the other tests' logins don't count here.
public class LoginRateLimitTests(RecipesApiFactory factory) : IClassFixture<RecipesApiFactory>
{
    [Fact]
    public async Task Too_many_login_attempts_return_429()
    {
        var client = factory.CreateClient();
        // The factory already used 1 attempt (its shared client). 4 more wrong ones reach the limit of 5.
        for (var i = 0; i < 4; i++)
        {
            await client.LoginAsync(password: "wrong", ensureSuccess: false);
        }

        var blocked = await client.LoginAsync(ensureSuccess: false); // correct password, still blocked

        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
    }
}
