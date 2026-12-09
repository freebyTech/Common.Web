using System.Security.Claims;
using freebyTech.Common.Metering;
using Microsoft.AspNetCore.Http;

namespace freebyTech.Common.Web.Metering;

/// <summary>
/// An <see cref="IUsageCallerAccessor"/> for web hosts: the signed-in user of the current HTTP request
/// (keyed by their <c>sub</c> claim) and the bearer token the request carried. For a web API that does
/// not own the usage counts and meters through another service's usage endpoints (the "Api" store).
/// Register it with <see cref="UsageMeteringWebRegistration.AddUsageCallerFromHttpContext"/>.
/// </summary>
public sealed class HttpContextUsageCallerAccessor : IUsageCallerAccessor
{
  private const string BearerPrefix = "Bearer ";

  private readonly IHttpContextAccessor _context;

  public HttpContextUsageCallerAccessor(IHttpContextAccessor context)
  {
    _context = context;
  }

  /// <inheritdoc />
  public UsageCaller? Current
  {
    get
    {
      var context = _context.HttpContext;
      var user = context?.User;
      if (user?.Identity?.IsAuthenticated != true) return null;

      var key = user.FindFirst("sub")?.Value ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
      if (string.IsNullOrEmpty(key)) return null;

      var header = context!.Request.Headers.Authorization.ToString();
      var token = header.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase) ? header[BearerPrefix.Length..].Trim() : null;
      return new UsageCaller(key, string.IsNullOrEmpty(token) ? null : token);
    }
  }
}
