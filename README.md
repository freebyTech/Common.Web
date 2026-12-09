# Common.Web

Common Web Library for freebyTech Software written in .NET 10.0. Because it is written in .NET 10.0, this library can be run on Windows, Linux, or a Mac.

Technologies currently used are:

- .NET 10.0

## Installing Required Tools

| Tool                               | URL                                            |
| ---------------------------------- | ---------------------------------------------- |
| Git for Windows                    | https://git-scm.com/download/win               |
| Install Latest .NET 10.0 SDK       | https://www.microsoft.com/net/download/windows |
| Install Latest LTS Version of Node | https://nodejs.org/en/                         |
| Install Latest LTS Version of Node | https://nodejs.org/en/                         |

# Building this project

```
# Building the library
cd ./src/freebyTech.Common.Web
dotnet build

# Building and running unit tests
cd ./src/freebyTech.Common.Web.Tests
dotnet test

# Build via the docker build file
docker build ./src -t freebyTech/common-web
```

# Pulling this package from NuGet

The standard released version of this package can be referenced in a project by pulling it from NuGet.

```
# VS Code or command line usage
dotnet add package freebyTech.Common.Web

# Visual Studio Package Manager Console
install-package freebyTech.Common.Web
```

---

# Usage Metering & Quotas

The metering engine (`IUsageMeter`, the stores, options, tiers, background sync and `AddUsageMetering`) lives
in **freebyTech.Common**, namespace `freebyTech.Common.Metering`. Its README has the full guide.

This library adds the two pieces that need ASP.NET Core, in namespace `freebyTech.Common.Web.Metering`:

| Piece | What it does |
|---|---|
| `app.UseUsageMetering()` | The request middleware: for an endpoint tagged `[UsageBucket("...")]` it checks the caller's allowance before the endpoint runs (`402` when it is enforced and used up) and records one call after. |
| `services.AddUsageCallerFromHttpContext()` | For a web API that does not own the usage counts and meters through another service (`UsageMetering:Store = "Api"`): takes the caller (`sub` claim) and their bearer token from the current request. |

```csharp
using freebyTech.Common.Metering;       // AddUsageMetering, IUsageMeter, [UsageBucket], ports
using freebyTech.Common.Web.Metering;   // UseUsageMetering, AddUsageCallerFromHttpContext

builder.Services.AddUsageMetering(builder.Configuration);
// ...
app.UseAuthentication();
app.UseUsageMetering();
```

**Upgrading from a version where the engine was in this library:** change
`using freebyTech.Common.Web.Metering;` to `using freebyTech.Common.Metering;` (keep both where
`UseUsageMetering()` is called). Nothing else changed in the existing API.
