# MeydanCleanApi.Template

An ASP.NET Core Web API starter built on Clean Architecture and CQRS, targeting .NET 10 and
PostgreSQL.

This page covers getting a new project running. Each layer has its own README with the detail for
that layer.

---

## What is in the box

| Area | What it provides |
| :--- | :--- |
| Architecture | Domain, Application, Infrastructure, Persistence, WebApi, with no reverse references |
| CQRS | Commands, queries and handlers dispatched by a small built-in mediator, no MediatR licence needed |
| Validation | FluentValidation as a pipeline behavior; failures return HTTP 400 with per-field messages |
| Persistence | EF Core on PostgreSQL, generic repositories, unit of work, seeders |
| Auth | ASP.NET Core Identity, JWT access tokens, refresh token rotation, Google sign-in, role policies |
| Files | Direct-to-storage uploads with presigned URLs; local disk and Supabase providers included |
| Localization | `.resx` resources in English and Turkish, selected per request |
| Operations | Serilog, correlation ids, rate limiting, CORS, health checks, settings validated at startup |
| Tests | xUnit v3 unit, architecture and integration tests; the integration ones run against a real PostgreSQL container |
| Dependencies | Every package version, and every shared build setting, declared once centrally |

---

## Layer map

```text
Domain          entities, enums, domain exceptions, constants        depends on nothing
   ▲
Application     commands, queries, handlers, abstractions            depends on Domain
   ▲
   ├── Infrastructure   auth, tokens, storage providers, clock       depends on Application
   └── Persistence      DbContext, repositories, seeders             depends on Application
          ▲
        WebApi          controllers, middleware, DI composition      depends on all of the above
```

---

## Requirements

- .NET 10 SDK
- Visual Studio 2026, or any editor with C# support
- PostgreSQL 14 or newer
- The EF Core CLI: `dotnet tool install --global dotnet-ef`

Docker replaces the PostgreSQL and EF Core requirements. See [Running in Docker](#running-in-docker).

---

## Shared build settings

Two files at the repository root hold what every project would otherwise repeat. MSBuild imports
both before each project file, so the project files are left carrying only what is genuinely their
own — the Web API's user-secrets id, each test project's own references.

The test projects add a third: [tests/Directory.Build.props](tests/Directory.Build.props), holding
what only they need — running as an executable, no XML documentation, the shared runner settings.
MSBuild stops at the first such file it finds on the way up, so that one imports the root file
explicitly rather than inheriting from it.

[Directory.Build.props](Directory.Build.props) holds the settings: `TargetFramework`,
`ImplicitUsings`, `Nullable` and `GenerateDocumentationFile`. Moving to a newer framework is one edit
rather than six, and no project can be left behind on the old one. A project that needs something
different sets it again in its own file, which wins.

### Package versions

Versions live in [Directory.Packages.props](Directory.Packages.props), not in the project files. A
project asks for a package by name only:

```xml
<PackageReference Include="FluentValidation" />
```

This is Central Package Management, a built-in NuGet feature. It matters here because the same
Microsoft libraries are referenced from four projects: with a version on each one, a patch bump means
finding all four, and missing one leaves two versions of the same library resolving against each
other. NuGet fails the restore if a project declares its own version, so the two cannot disagree
silently.

To add a package: one `PackageVersion` in that file, one `PackageReference` in the project that needs
it. To upgrade the Microsoft runtime libraries as a set, edit the `MicrosoftRuntimeVersion` property
once.

---

## Getting started

### 1. Create a project

Install the template, then create a project from it:

```bash
dotnet new install .
```

```bash
dotnet new meydanclean -n YourApi
```

The name after `-n` replaces `MeydanCleanApi.Template` everywhere: folder names, project names,
namespaces and the text of these documents. `-n YourApi` produces `YourApi.Domain`,
`YourApi.Application`, `YourApi.Infrastructure`, `YourApi.Persistence`, `YourApi.WebApi` and
`YourApi.slnx`. **Every command below is written with the template name, and reads with the chosen
name inside a generated project.**

Two options are available:

- `--IncludeSamples false` leaves out the `SampleProduct` reference feature.
- `--DatabaseName your_db` sets the database name used in the sample connection string.

Cloning this repository and renaming the projects by hand works too.

### 2. Supply the settings

No secret is in `appsettings*.json`. `secrets.example.json` (for `dotnet run`) and `.env.example`
(for Docker) list every per-environment setting under the same names, with throwaway signing keys so
a copied example runs straight away. Those keys are public, so the API refuses to start outside
Development while any of them is still configured and names the key at fault.

For `dotnet run`, load the example into user-secrets in one go (from the repository root), then put
your own database password in its connection string. User-secrets are stored outside the repository,
so nothing typed here can be committed by accident:

```bash
cat secrets.example.json | dotnet user-secrets set --project src/MeydanCleanApi.Template.WebApi
```

In Windows PowerShell, through `cmd`: PowerShell's own pipe adds a byte-order mark the tool cannot read.

```powershell
cmd /c "type secrets.example.json | dotnet user-secrets set --project src\MeydanCleanApi.Template.WebApi"
```

Or set the keys one by one from the `*.WebApi` folder:

```bash
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=meydanclean_db;Username=postgres;Password=YOUR_PASSWORD"
```

```bash
dotnet user-secrets set "Tokens:Jwt:JwtSecurityKey" "replace-with-32-or-more-random-characters"
```

```bash
dotnet user-secrets set "Tokens:Jwt:RefreshSecurityKey" "replace-with-a-different-32-plus-character-string"
```

An administrator account is created on first run when these two are also set. The seeder only acts
on a completely empty users table, so it never replaces an existing account:

```bash
dotnet user-secrets set "SeedData:SuperAdminEmail" "admin@example.com"
```

```bash
dotnet user-secrets set "SeedData:SuperAdminPassword" "YOUR_STRONG_PASSWORD"
```

Production reads the same keys from environment variables, with `__` for nesting, for example
`Tokens__Jwt__JwtSecurityKey`. The full explanation is in the
[WebApi README](src/MeydanCleanApi.Template.WebApi/README.md#configuration--secrets).

### 3. Create the first migration

The repository ships an `InitialCreate` migration, so cloning and running works straight away. The
API applies pending migrations itself at startup, so no command is needed to get going.

A project created with `dotnet new` does **not** receive it, because the migration must match the
chosen options and the entity names of the new domain. Generate the first one there:

```bash
dotnet ef migrations add InitialCreate --project src/MeydanCleanApi.Template.Persistence --startup-project src/MeydanCleanApi.Template.WebApi
```

After renaming entities in a cloned copy, delete the `Migrations` folder and run the same command to
regenerate from the new model.

### 4. Run it in Visual Studio 2026

Open `MeydanCleanApi.Template.slnx`, make sure the `*.WebApi` project is the startup project, and
press F5. The browser opens Swagger UI.

From the command line:

```bash
dotnet run --project src/MeydanCleanApi.Template.WebApi
```

Swagger UI is at `/swagger` in Development.

Three health endpoints are mapped:

| Endpoint | Checks | Access |
| :--- | :--- | :--- |
| `/health` | nothing, only that the process answers | anonymous |
| `/health/ready` | the database | anonymous |
| `/health/details` | everything, with per-check timings and failure reasons | Admin |

The first two stay anonymous because load balancers and orchestrators probe without a token.

---

## Running in Docker

Docker Compose runs the API and a PostgreSQL 18 container together, so neither PostgreSQL nor the
.NET SDK has to be installed:

```bash
cp .env.example .env
```

```bash
docker compose up -d --build
```

The API is then at http://localhost:5080/swagger.

**[DOCKER.md](DOCKER.md) is the full guide** — the Docker words explained, what the images,
containers and volumes are for, daily commands, disk cleanup and troubleshooting.

---

## Where to read more

| Layer | Covers |
| :--- | :--- |
| [Domain](src/MeydanCleanApi.Template.Domain/README.md) | Entities, base classes, enums, domain exceptions, error codes |
| [Application](src/MeydanCleanApi.Template.Application/README.md) | CQRS flow, the mediator, pipeline behaviors, validators, localization, removing the sample feature |
| [Infrastructure](src/MeydanCleanApi.Template.Infrastructure/README.md) | Authentication, tokens, refresh cookies, file storage providers |
| [Persistence](src/MeydanCleanApi.Template.Persistence/README.md) | DbContext, EF Core mappings, repositories, transactions, seeders |
| [WebApi](src/MeydanCleanApi.Template.WebApi/README.md) | Controllers, middleware order, authorization policies, startup behaviour, configuration and secrets |
| [Tests](tests/README.md) | What the tests cover, what they deliberately do not, and why |
| [DOCKER.md](DOCKER.md) | Everything about running this project in containers |

---

## Tests

Three projects under `tests/`, on xUnit v3 with Shouldly:

| Project | Covers | Needs |
| :--- | :--- | :--- |
| `MeydanCleanApi.Template.UnitTests` | Validators, handlers, storage signing, tokens, claims, middleware, startup guards | nothing |
| `MeydanCleanApi.Template.ArchitectureTests` | The layer rules in the map above, as assertions over the built assemblies | nothing |
| `MeydanCleanApi.Template.IntegrationTests` | Real HTTP against the real app: auth, rate limiting, the whole file upload cycle, audit timestamps, the soft-delete filter | Docker |

The integration project starts its own PostgreSQL container through Testcontainers, so it needs
Docker running but no database of your own and no connection string. It does need the first
migration, because the schema comes from there — see
[Create the first migration](#3-create-the-first-migration) above.

Run one project:

```bash
dotnet run --project tests/MeydanCleanApi.Template.UnitTests
```

`dotnet test` is what you would normally reach for, and it is what CI used to run. On the SDK this
template targets it discovers no tests at all and exits 5, because xUnit v3 builds each test project
as its own executable under Microsoft.Testing.Platform. `dotnet run` on the project is the same tests
by the shorter route, and it is what [the CI workflow](.github/workflows/ci.yml) does for each
project in turn.

---

## Licence

See [LICENSE.txt](LICENSE.txt).
