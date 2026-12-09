using freebyTech.Common.Metering;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace freebyTech.Common.Web.Metering;

/// <summary>
/// The web side of usage metering. The engine, its options and <c>AddUsageMetering</c> are in
/// freebyTech.Common (namespace <c>freebyTech.Common.Metering</c>); this adds what needs ASP.NET Core.
/// </summary>
public static class UsageMeteringWebRegistration
{
  /// <summary>Add the metering middleware to the request pipeline (records + enforces per bucket).</summary>
  public static IApplicationBuilder UseUsageMetering(this IApplicationBuilder app)
    => app.UseMiddleware<UsageMeteringMiddleware>();

  /// <summary>
  /// For a web API that does not own the usage counts and meters through another service's usage
  /// endpoints (the "Api" store): take the caller and their bearer token from the current HTTP request.
  /// </summary>
  public static IServiceCollection AddUsageCallerFromHttpContext(this IServiceCollection services)
  {
    services.AddHttpContextAccessor();
    services.TryAddSingleton<IUsageCallerAccessor, HttpContextUsageCallerAccessor>();
    return services;
  }
}
