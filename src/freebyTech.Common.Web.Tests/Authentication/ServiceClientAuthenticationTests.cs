using System.Security.Claims;
using System.Text.Encodings.Web;
using freebyTech.Common.Web.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace freebyTech.Common.Web.Tests.Authentication;

public class ServiceClientAuthenticationTests
{
  private const string Secret = "the-shared-service-client-id";

  private sealed class StaticOptions : IOptionsMonitor<ServiceClientOptions>
  {
    private readonly ServiceClientOptions _options;
    public StaticOptions(ServiceClientOptions options) => _options = options;
    public ServiceClientOptions CurrentValue => _options;
    public ServiceClientOptions Get(string? name) => _options;
    public IDisposable? OnChange(Action<ServiceClientOptions, string?> listener) => null;
  }

  private static async Task<AuthenticateResult> Authenticate(Action<HttpRequest> arrange, string serviceClientId = Secret)
  {
    var handler = new ServiceClientAuthenticationHandler(
      new StaticOptions(new ServiceClientOptions { ServiceClientId = serviceClientId }), NullLoggerFactory.Instance, UrlEncoder.Default);
    var context = new DefaultHttpContext();
    context.Request.Path = "/jobs/notifications/reminders";
    arrange(context.Request);
    await handler.InitializeAsync(
      new AuthenticationScheme(ServiceClientDefaults.AuthenticationScheme, null, typeof(ServiceClientAuthenticationHandler)), context);
    return await handler.AuthenticateAsync();
  }

  [Fact]
  public async Task No_service_token_is_no_result()
  {
    var result = await Authenticate(r => r.Headers.Authorization = "Bearer abc");
    Assert.True(result.None);
  }

  [Fact]
  public async Task Valid_token_without_impersonation_is_the_service_itself()
  {
    var result = await Authenticate(r =>
    {
      r.Headers.Authorization = $"Service {Secret}";
      r.Headers[ServiceClientDefaults.ServiceNameHeader] = "tiv-jobrunner";
    });
    Assert.True(result.Succeeded);
    var user = result.Principal!;
    Assert.True(user.HasClaim(ServiceClientDefaults.IsServiceClaim, "true"));
    Assert.Equal("tiv-jobrunner", user.FindFirst(ServiceClientDefaults.ServiceNameClaim)!.Value);
    Assert.Null(user.FindFirst(ClaimTypes.NameIdentifier));
    Assert.False(user.HasClaim(c => c.Type == ServiceClientDefaults.ImpersonatedClaim));
  }

  [Fact]
  public async Task Impersonation_gives_the_user_identity()
  {
    var result = await Authenticate(r =>
    {
      r.Headers.Authorization = $"Service {Secret}";
      r.Headers[ServiceClientDefaults.ImpersonationHeader] = "auth0|123,jane@example.com,true";
    });
    Assert.True(result.Succeeded);
    var user = result.Principal!;
    Assert.Equal("auth0|123", user.FindFirst(ClaimTypes.NameIdentifier)!.Value);
    Assert.Equal("jane@example.com", user.FindFirst("https://trackitsvalue.com/email")!.Value);
    Assert.Equal("true", user.FindFirst("https://trackitsvalue.com/email_verified")!.Value);
    Assert.True(user.HasClaim(ServiceClientDefaults.ImpersonatedClaim, "true"));
  }

  [Fact]
  public async Task Impersonation_without_verified_flag_is_unverified()
  {
    var result = await Authenticate(r =>
    {
      r.Headers.Authorization = $"Service {Secret}";
      r.Headers[ServiceClientDefaults.ImpersonationHeader] = "auth0|123,jane@example.com";
    });
    Assert.Equal("false", result.Principal!.FindFirst("https://trackitsvalue.com/email_verified")!.Value);
  }

  [Fact]
  public async Task Empty_impersonated_user_is_refused()
  {
    var result = await Authenticate(r =>
    {
      r.Headers.Authorization = $"Service {Secret}";
      r.Headers[ServiceClientDefaults.ImpersonationHeader] = ",jane@example.com,true";
    });
    Assert.False(result.Succeeded);
  }

  [Fact]
  public async Task Wrong_token_is_refused()
  {
    var result = await Authenticate(r => r.Headers.Authorization = "Service not-it");
    Assert.False(result.Succeeded);
    Assert.Contains("refused", result.Failure!.Message);
  }

  [Fact]
  public async Task Unconfigured_service_refuses_every_service_call()
  {
    var result = await Authenticate(r => r.Headers.Authorization = "Service ", serviceClientId: "");
    Assert.False(result.Succeeded);
    Assert.Contains("not configured", result.Failure!.Message);
  }

  [Theory]
  [InlineData("X-Forwarded-For")]
  [InlineData("X-Real-IP")]
  [InlineData("X-Original-For")]
  [InlineData("X-Original-Proto")]
  public async Task Through_a_proxy_is_refused_even_with_the_right_token(string header)
  {
    var result = await Authenticate(r =>
    {
      r.Headers.Authorization = $"Service {Secret}";
      r.Headers[header] = "203.0.113.9";
    });
    Assert.False(result.Succeeded);
    Assert.Contains("inside the cluster", result.Failure!.Message);
  }

  [Fact]
  public void Selector_recognises_service_calls_only()
  {
    var withToken = new DefaultHttpContext();
    withToken.Request.Headers.Authorization = "Service x";
    var bearer = new DefaultHttpContext();
    bearer.Request.Headers.Authorization = "Bearer x";
    Assert.True(ServiceClientAuthenticationHandler.IsServiceCall(withToken.Request));
    Assert.False(ServiceClientAuthenticationHandler.IsServiceCall(bearer.Request));
    Assert.False(ServiceClientAuthenticationHandler.IsServiceCall(new DefaultHttpContext().Request));
  }

  private static async Task<bool> ServiceOnlyAllows(ClaimsPrincipal user)
  {
    var services = new ServiceCollection().AddLogging().AddAuthorization(o => o.AddServiceOnlyPolicy()).BuildServiceProvider();
    var authorization = services.GetRequiredService<IAuthorizationService>();
    return (await authorization.AuthorizeAsync(user, ServiceClientDefaults.ServiceOnlyPolicy)).Succeeded;
  }

  [Fact]
  public async Task Service_only_policy_allows_the_service_and_refuses_users_and_impersonation()
  {
    var service = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ServiceClientDefaults.IsServiceClaim, "true") }, "ServiceClient"));
    var impersonated = new ClaimsPrincipal(new ClaimsIdentity(new[]
    {
      new Claim(ServiceClientDefaults.IsServiceClaim, "true"),
      new Claim(ServiceClientDefaults.ImpersonatedClaim, "true"),
      new Claim(ClaimTypes.NameIdentifier, "auth0|1"),
    }, "ServiceClient"));
    var user = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "auth0|1") }, "Bearer"));

    Assert.True(await ServiceOnlyAllows(service));
    Assert.False(await ServiceOnlyAllows(impersonated));
    Assert.False(await ServiceOnlyAllows(user));
  }

  [Fact]
  public void Token_comparison()
  {
    Assert.True(ServiceClientAuthenticationHandler.TokensMatch("abc", "abc"));
    Assert.False(ServiceClientAuthenticationHandler.TokensMatch("abc", "abd"));
    Assert.False(ServiceClientAuthenticationHandler.TokensMatch("abc", "abcd"));
  }
}
