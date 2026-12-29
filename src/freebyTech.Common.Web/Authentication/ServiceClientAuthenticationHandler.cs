using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace freebyTech.Common.Web.Authentication;

/// <summary>
/// Validates <c>Authorization: Service &lt;shared service client ID&gt;</c>, the service-to-service scheme tiv-shout-out
/// has always used, and turns it into a principal:
/// <list type="bullet">
/// <item>without an <c>Impersonation</c> header, the service itself (<see cref="ServiceClientDefaults.IsServiceClaim"/>,
///   no user identity): allowed only where <see cref="ServiceClientDefaults.ServiceOnlyPolicy"/> is required;</item>
/// <item>with <c>Impersonation: userId,email,emailVerified</c>, that user (NameIdentifier, email claims), marked
///   <see cref="ServiceClientDefaults.ImpersonatedClaim"/>, so the API applies the user's own privileges.</item>
/// </list>
/// Service calls are accepted only from inside the cluster: a request carrying any of
/// <see cref="ServiceClientDefaults.ProxyHeaders"/> came through the ingress and is refused. That check is not
/// configurable.
/// </summary>
public class ServiceClientAuthenticationHandler : AuthenticationHandler<ServiceClientOptions>
{
  public ServiceClientAuthenticationHandler(IOptionsMonitor<ServiceClientOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : base(options, logger, encoder)
  {
  }

  /// <summary>True when the request presents a service token (used by the selector scheme).</summary>
  public static bool IsServiceCall(Microsoft.AspNetCore.Http.HttpRequest request)
  {
    var header = request.Headers.Authorization.ToString();
    return header.StartsWith(ServiceClientDefaults.TokenPrefix, StringComparison.Ordinal);
  }

  protected override Task<AuthenticateResult> HandleAuthenticateAsync()
  {
    var header = Request.Headers.Authorization.ToString();
    if (!header.StartsWith(ServiceClientDefaults.TokenPrefix, StringComparison.Ordinal))
      return Task.FromResult(AuthenticateResult.NoResult());

    var serviceName = Request.Headers[ServiceClientDefaults.ServiceNameHeader].ToString();
    if (string.IsNullOrWhiteSpace(serviceName)) serviceName = "unknown";

    if (string.IsNullOrWhiteSpace(Options.ServiceClientId))
    {
      Logger.LogWarning("Service call from {ServiceName} refused: this service has no service client ID configured.", serviceName);
      return Task.FromResult(AuthenticateResult.Fail("Service calls are not configured on this service."));
    }

    foreach (var proxyHeader in ServiceClientDefaults.ProxyHeaders)
    {
      if (Request.Headers.ContainsKey(proxyHeader))
      {
        Logger.LogWarning("Service call from {ServiceName} to {Path} refused: it came through a proxy ({Header}); service calls are accepted only from inside the cluster.",
          serviceName, Request.Path.Value, proxyHeader);
        return Task.FromResult(AuthenticateResult.Fail("Service calls are accepted only from inside the cluster."));
      }
    }

    var presented = header.Substring(ServiceClientDefaults.TokenPrefix.Length).Trim();
    if (!TokensMatch(presented, Options.ServiceClientId))
    {
      Logger.LogWarning("Service call from {ServiceName} to {Path} refused: the service token does not match.", serviceName, Request.Path.Value);
      return Task.FromResult(AuthenticateResult.Fail("Service token refused."));
    }

    var claims = new List<Claim>
    {
      new(ServiceClientDefaults.IsServiceClaim, "true"),
      new(ServiceClientDefaults.ServiceNameClaim, serviceName),
    };

    var impersonation = Request.Headers[ServiceClientDefaults.ImpersonationHeader].ToString();
    string? userId = null;
    if (!string.IsNullOrWhiteSpace(impersonation))
    {
      var parts = impersonation.Split(',', 3);
      userId = parts[0].Trim();
      if (userId.Length == 0)
        return Task.FromResult(AuthenticateResult.Fail("Impersonation header must be userId,email,emailVerified."));
      claims.Add(new Claim(ClaimTypes.NameIdentifier, userId));
      claims.Add(new Claim(ServiceClientDefaults.ImpersonatedClaim, "true"));
      if (parts.Length > 1 && parts[1].Trim().Length > 0)
        claims.Add(new Claim(Options.EmailClaimType, parts[1].Trim()));
      var verified = parts.Length > 2 && parts[2].Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
      claims.Add(new Claim(Options.EmailVerifiedClaimType, verified ? "true" : "false"));
    }

    Logger.LogInformation("Service call from {ServiceName} to {Method} {Path}{Impersonating}",
      serviceName, Request.Method, Request.Path.Value, userId == null ? "" : $" impersonating {userId}");

    var identity = new ClaimsIdentity(claims, Scheme.Name);
    var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);
    return Task.FromResult(AuthenticateResult.Success(ticket));
  }

  /// <summary>Constant-time comparison (of SHA-256 digests, so the lengths always match).</summary>
  public static bool TokensMatch(string presented, string expected)
  {
    var a = SHA256.HashData(Encoding.UTF8.GetBytes(presented));
    var b = SHA256.HashData(Encoding.UTF8.GetBytes(expected));
    return CryptographicOperations.FixedTimeEquals(a, b);
  }
}
