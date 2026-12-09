using System.Net;
using System.Security.Claims;
using System.Text;
using freebyTech.Common.Metering;
using freebyTech.Common.Web.Metering;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace freebyTech.Common.Web.Tests.Metering;

/// <summary>
/// The web side of usage metering: the caller taken from the HTTP request, and the middleware. The
/// engine itself is tested in freebyTech.Common.
/// </summary>
public class UsageMeteringWebTests
{
  private sealed class RecordingHandler : HttpMessageHandler
  {
    public List<(HttpMethod Method, string? Authorization)> Requests { get; } = new();

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Requests.Add((request.Method, request.Headers.Authorization?.ToString()));
      const string answer = """{"allowed":true,"state":"Ok","bucket":"mcp-tool","tier":"free","enforcement":"Enforce","resetAtUtc":"2099-01-01T00:00:00Z","dimensions":[{"name":"calls","used":1,"limit":50,"percent":2,"state":"Ok"}]}""";
      return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, Encoding.UTF8, "application/json") });
    }
  }

  private static DefaultHttpContext SignedIn(string subject, string token)
  {
    var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", subject) }, "Bearer")) };
    context.Request.Headers.Authorization = $"Bearer {token}";
    return context;
  }

  [Fact]
  public void The_caller_is_the_requests_signed_in_user_and_bearer_token()
  {
    var accessor = new HttpContextAccessor { HttpContext = SignedIn("auth0|ann", "request-token") };

    Assert.Equal(new UsageCaller("auth0|ann", "request-token"), new HttpContextUsageCallerAccessor(accessor).Current);
  }

  [Fact]
  public void A_request_without_a_signed_in_user_has_no_caller()
  {
    Assert.Null(new HttpContextUsageCallerAccessor(new HttpContextAccessor { HttpContext = new DefaultHttpContext() }).Current);
    Assert.Null(new HttpContextUsageCallerAccessor(new HttpContextAccessor()).Current);
  }

  [Fact]
  public async Task With_the_api_store_the_background_service_posts_as_the_user_after_the_request_has_ended()
  {
    var handler = new RecordingHandler();
    var services = new ServiceCollection();
    services.AddLogging();
    services.AddUsageCallerFromHttpContext();
    services.AddUsageMetering(options =>
    {
      options.Store = UsageMeteringOptions.ApiStore;
      options.SyncMode = UsageSyncMode.Background;
      options.Api.BaseUrl = "https://api.example.test/tiv";
    });
    services.AddHttpClient(HttpUsageClient.ClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
    await using var provider = services.BuildServiceProvider();
    var http = provider.GetRequiredService<IHttpContextAccessor>();

    http.HttpContext = SignedIn("auth0|ann", "request-token");
    using (var scope = provider.CreateScope())
    {
      var meter = scope.ServiceProvider.GetRequiredService<IUsageMeter>();
      Assert.True((await meter.CheckAsync("mcp-tool")).Allowed);
      await meter.RecordAsync(new UsageRecord("mcp-tool"));
    }
    Assert.Equal((HttpMethod.Get, "Bearer request-token"), Assert.Single(handler.Requests));

    http.HttpContext = null;
    await provider.GetServices<IHostedService>().OfType<UsageSyncService>().Single().SyncOnceAsync();

    Assert.Equal((HttpMethod.Post, "Bearer request-token"), handler.Requests[1]);
  }

  private sealed class FixedUser : ICurrentUserAccessor
  {
    public bool IsAuthenticated => true;
    public Guid UserId { get; } = Guid.NewGuid();
  }

  private sealed class CountingMeter : IUsageMeter
  {
    public bool Allowed = true;
    public List<string> Calls { get; } = new();

    public UsageCheckResult Check(string bucket)
    {
      Calls.Add($"check {bucket}");
      return new UsageCheckResult { Allowed = Allowed, State = Allowed ? UsageState.Ok : UsageState.Blocked, Bucket = bucket, Tier = "free", Enforcement = UsageEnforcementMode.Enforce, ResetAtUtc = new DateTime(2099, 1, 1, 0, 0, 0, DateTimeKind.Utc) };
    }

    public void Record(UsageRecord record) => Calls.Add($"record {record.Bucket}");
  }

  private static async Task<(DefaultHttpContext Context, bool Served)> Run(CountingMeter meter, string? bucket)
  {
    var served = false;
    var middleware = new UsageMeteringMiddleware(_ =>
    {
      served = true;
      return Task.CompletedTask;
    });
    var context = new DefaultHttpContext();
    context.Response.Body = new MemoryStream();
    if (bucket != null)
    {
      context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(new UsageBucketAttribute(bucket)), "test"));
    }
    var options = Microsoft.Extensions.Options.Options.Create(new UsageMeteringOptions());
    await middleware.Invoke(context, meter, new FixedUser(), new Monitor(options.Value));
    return (context, served);
  }

  private sealed class Monitor : IOptionsMonitor<UsageMeteringOptions>
  {
    public Monitor(UsageMeteringOptions value) => CurrentValue = value;
    public UsageMeteringOptions CurrentValue { get; }
    public UsageMeteringOptions Get(string? name) => CurrentValue;
    public IDisposable? OnChange(Action<UsageMeteringOptions, string?> listener) => null;
  }

  [Fact]
  public async Task The_middleware_checks_before_a_tagged_endpoint_and_records_after()
  {
    var meter = new CountingMeter();

    var (_, served) = await Run(meter, "bulk-save");

    Assert.True(served);
    Assert.Equal(new[] { "check bulk-save", "record bulk-save" }, meter.Calls);
  }

  [Fact]
  public async Task The_middleware_answers_402_and_does_not_serve_or_record_when_the_allowance_is_used_up()
  {
    var meter = new CountingMeter { Allowed = false };

    var (context, served) = await Run(meter, "bulk-save");

    Assert.False(served);
    Assert.Equal(StatusCodes.Status402PaymentRequired, context.Response.StatusCode);
    Assert.Equal(new[] { "check bulk-save" }, meter.Calls);
  }

  [Fact]
  public async Task The_middleware_leaves_untagged_endpoints_alone()
  {
    var meter = new CountingMeter();

    var (_, served) = await Run(meter, bucket: null);

    Assert.True(served);
    Assert.Empty(meter.Calls);
  }
}
