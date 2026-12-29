using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;

namespace freebyTech.Common.Web.Authentication;

/// <summary>
/// Opt-in registration of service-to-service authentication. A service that should accept service calls adds:
/// <code>
/// services.AddAuthentication(o =>
///   {
///     o.DefaultScheme = ServiceClientDefaults.SelectorScheme;          // service token, or the normal scheme
///   })
///   .AddJwtBearer(...)
///   .AddServiceClient(JwtBearerDefaults.AuthenticationScheme, o => o.ServiceClientId = ...);
/// services.AddAuthorization(o => o.AddServiceOnlyPolicy());
/// </code>
/// and marks job routes <c>[Authorize(Policy = ServiceClientDefaults.ServiceOnlyPolicy)]</c>. A service that does not
/// call these accepts no service calls.
/// </summary>
public static class ServiceClientAuthenticationExtensions
{
  /// <summary>
  /// Adds the <see cref="ServiceClientDefaults.AuthenticationScheme"/> handler and the
  /// <see cref="ServiceClientDefaults.SelectorScheme"/> policy scheme, which forwards a request with a service token to
  /// the handler and anything else to <paramref name="fallbackScheme"/>.
  /// </summary>
  public static AuthenticationBuilder AddServiceClient(this AuthenticationBuilder builder, string fallbackScheme, Action<ServiceClientOptions> configure)
  {
    builder.AddScheme<ServiceClientOptions, ServiceClientAuthenticationHandler>(ServiceClientDefaults.AuthenticationScheme, configure);
    builder.AddPolicyScheme(ServiceClientDefaults.SelectorScheme, $"Service client, otherwise {fallbackScheme}", options =>
    {
      options.ForwardDefaultSelector = context =>
        ServiceClientAuthenticationHandler.IsServiceCall(context.Request) ? ServiceClientDefaults.AuthenticationScheme : fallbackScheme;
    });
    return builder;
  }

  /// <summary>
  /// <see cref="ServiceClientDefaults.ServiceOnlyPolicy"/>: the caller is the service itself (a valid service token,
  /// no impersonation). A user token, or a service call impersonating a user, is refused with 403.
  /// </summary>
  public static AuthorizationOptions AddServiceOnlyPolicy(this AuthorizationOptions options)
  {
    options.AddPolicy(ServiceClientDefaults.ServiceOnlyPolicy, policy => policy
      .RequireAuthenticatedUser()
      .RequireAssertion(context =>
        context.User.HasClaim(ServiceClientDefaults.IsServiceClaim, "true") &&
        !context.User.HasClaim(c => c.Type == ServiceClientDefaults.ImpersonatedClaim)));
    return options;
  }
}
