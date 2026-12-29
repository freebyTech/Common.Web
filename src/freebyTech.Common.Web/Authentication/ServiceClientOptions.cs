using Microsoft.AspNetCore.Authentication;

namespace freebyTech.Common.Web.Authentication;

/// <summary>Options for <see cref="ServiceClientAuthenticationHandler"/>.</summary>
public class ServiceClientOptions : AuthenticationSchemeOptions
{
  /// <summary>
  /// The shared service client ID (one per environment, from the cluster Secret). When empty, every service call is
  /// refused.
  /// </summary>
  public string ServiceClientId { get; set; } = string.Empty;

  /// <summary>Claim type given the impersonated user's email. Default: trackItsValue's Auth0 claim.</summary>
  public string EmailClaimType { get; set; } = "https://trackitsvalue.com/email";

  /// <summary>Claim type given the impersonated user's email-verified flag.</summary>
  public string EmailVerifiedClaimType { get; set; } = "https://trackitsvalue.com/email_verified";
}
