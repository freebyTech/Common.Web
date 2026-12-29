namespace freebyTech.Common.Web.Authentication;

/// <summary>
/// Names used by service-to-service authentication: <c>Authorization: Service &lt;shared service client ID&gt;</c>,
/// optionally with <c>Impersonation: &lt;userId&gt;,&lt;email&gt;,&lt;emailVerified&gt;</c> to act as a user.
/// </summary>
public static class ServiceClientDefaults
{
  /// <summary>The scheme that validates <c>Authorization: Service ...</c>.</summary>
  public const string AuthenticationScheme = "ServiceClient";

  /// <summary>
  /// The policy scheme registered by <c>AddServiceClient</c>: forwards to <see cref="AuthenticationScheme"/> when the
  /// request carries a service token, otherwise to the API's normal scheme (JWT bearer). Make it the default scheme.
  /// </summary>
  public const string SelectorScheme = "ServiceClientOrDefault";

  /// <summary>Authorization policy for job routes: the service itself, not a user and not an impersonated user.</summary>
  public const string ServiceOnlyPolicy = "ServiceOnly";

  /// <summary>The <c>Authorization</c> header prefix.</summary>
  public const string TokenPrefix = "Service ";

  public const string ImpersonationHeader = "Impersonation";

  /// <summary>Informational: the calling service, logged with every service call. Not trusted for anything.</summary>
  public const string ServiceNameHeader = "Service-Name";

  /// <summary>Present ("true") on every service-call principal.</summary>
  public const string IsServiceClaim = "https://freebytech.com/service";

  /// <summary>The <see cref="ServiceNameHeader"/> value of the call.</summary>
  public const string ServiceNameClaim = "https://freebytech.com/service-name";

  /// <summary>Present ("true") when the call acts as a user through the <see cref="ImpersonationHeader"/>.</summary>
  public const string ImpersonatedClaim = "https://freebytech.com/impersonated";

  /// <summary>
  /// Headers a reverse proxy adds to every request it forwards. ingress-nginx sets X-Forwarded-For and X-Real-IP and a
  /// caller cannot remove them; ASP.NET's forwarded-headers middleware moves X-Forwarded-For / -Proto into
  /// X-Original-For / -Proto, so those are refused too. Any of them means the call came through the ingress.
  /// </summary>
  public static readonly IReadOnlyList<string> ProxyHeaders =
    new[] { "X-Forwarded-For", "X-Real-IP", "X-Original-For", "X-Original-Proto" };
}
