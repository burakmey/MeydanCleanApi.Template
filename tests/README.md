# Tests

Tests for the parts of the template where being wrong is expensive and being right is not obvious
from reading the code.

Three projects, on xUnit v3 with Shouldly:

| Project | Covers | Needs |
| :--- | :--- | :--- |
| `MeydanCleanApi.Template.UnitTests` | Validators, handlers, storage signing, tokens, claims, middleware, startup guards | nothing |
| `MeydanCleanApi.Template.ArchitectureTests` | The layer rules, as assertions over the built assemblies | nothing |
| `MeydanCleanApi.Template.IntegrationTests` | Real HTTP against the real app and a real database | Docker |

```bash
dotnet run --project tests/MeydanCleanApi.Template.UnitTests
```

`dotnet test` is what you would normally reach for. On the SDK this template targets it discovers no
tests at all and exits 5, because xUnit v3 builds each test project as its own executable under
Microsoft.Testing.Platform. `dotnet run` on the project is the same tests by the shorter route, and
it is what the `Test` step in [ci.yml](../.github/workflows/ci.yml) does for each project in turn.

---

## Unit tests

No database, no HTTP host. Everything runs in memory or in a temporary directory.

| Suite | What it pins down |
| :--- | :--- |
| `LocalStorageServiceTests` | Signed upload and download URLs: that a signature is tied to one operation, one path and one expiry, and that the traversal guard refuses a path leaving the storage root |
| `JwtTokenServiceTests` | Token expiry comes from the clock abstraction, claims survive a round trip, a foreign-signed token is refused, and the refresh hash is keyed |
| `CurrentUserServiceTests` | Which claim names the identity is read from. Every permission check asks this service who the caller is, and a claim it fails to find reads as "not that user" rather than as an error |
| `ResolverTests` | That an unknown storage provider or auth provider fails loudly instead of falling back to whichever implementation happens to be registered first |
| `CorrelationIdMiddlewareTests` | Which inbound correlation ids are trusted. The value reaches the log file, so anything accepted here is something a caller can write into the log |
| `ProductionSecretGuardTests` | That the API refuses to start outside Development while a signing key published in this repository is still configured |
| `StartupOptionsValidationTests` | Settings Infrastructure refuses to start without: a storage provider that has an implementation, and a refresh cookie path |
| `AuthRouteTests` | The auth route stays lowercase and is the same constant the refresh cookie is scoped to, because browsers match cookie paths case-sensitively |
| `CreatePendingFileCommandValidatorTests` | The extension allow list, size limit and container whitelist — the rules that decide what a client may put in storage |
| `AuthValidatorTests` | The rules in front of the three sign-in paths, every one of them reached by an anonymous caller |
| `IdOnlyValidatorTests` | That an empty identifier is refused before a handler goes looking for it |
| `PagingValidatorTests` | The page size cap, which is what keeps one request from asking for the whole table |
| `SampleProductValidatorTests` | The rules on the worked example, which is what a new project copies |
| `GetFileDownloadUrlQueryHandlerTests` | Who may obtain a download link, including that both administrative roles count |
| `FileLifecycleHandlerTests` | Confirming and deleting: that nothing is saved when storage cannot find the bytes, and that the permanent step comes after the recoverable one |
| `SampleProductFileHandlerTests` | Attaching and detaching: both sides must exist, a pending file cannot be attached, and a link cannot be reached by naming only half of it |

Several of these are regression tests for defects the code once had. Those carry a comment saying
which, so a later change that reintroduces one fails with an explanation rather than a bare red.

---

## Architecture tests

`LayerDependencyTests` turns the layer map in the [root README](../README.md#layer-map) into
assertions over the built assemblies, using NetArchTest: Domain depends on no layer of ours,
Application knows nothing of Infrastructure, Persistence or WebApi, neither of those two knows the
other, and Infrastructure does not reach for EF Core.

A diagram in a README goes stale quietly. These fail the build instead, naming the offending type.

---

## Integration tests

Real HTTP through `WebApplicationFactory`, against a PostgreSQL container that
[Testcontainers](https://testcontainers.com/) starts and throws away per run. So they need Docker
running, but no database of your own and no connection string.

| Suite | What it pins down |
| :--- | :--- |
| `AuthEndpointTests` | Signing in, the refresh cookie's attributes, that a wrong password and an unknown address are indistinguishable, per-field validation messages in both languages, and that a used refresh token stops working |
| `RateLimitingTests` | That the limiter actually refuses the request after the configured number, on the stricter auth bucket |
| `FileEndpointTests` | The whole upload cycle — stage, upload, confirm, link, download — plus a tampered signature, a download link used to upload, and a staged file that has no link yet |
| `PersistenceBehaviourTests` | Audit timestamps, the soft-delete query filter, and that a computed property gets no column of its own |

`ApiFactory` overrides the connection string, the signing keys and the rate limits, and points
uploads at a temporary directory, so a run leaves nothing behind.

**In a new project these do not pass yet.** The schema comes from the migrations, and a project
created from this template starts with none — they have to come from your own model rather than be
inherited. Create the first one and they run:

```bash
dotnet ef migrations add InitialCreate --project src/YourProject.Persistence --startup-project src/YourProject.WebApi
```

Until then they stop with that message rather than failing one table at a time.

---

## Conventions

**Real collaborators where they are cheap.** `CorrelationIdContext`, `JwtTokenService` and the
validators are constructed directly rather than mocked. There is no mocking library: a dependency
that cannot be constructed cheaply gets a hand-written stub, and the shared ones live in
`UnitTests/Common`. Only the clock is faked, through `FixedClock`, because waiting for an expiry is
not a test.

**Names say the rule, not the method.** `UploadSignature_IsNotAcceptedAsADownloadSignature` survives
a rename of the method it exercises; `IsSignatureValid_ReturnsFalse` does not.

**One fixed culture.** [xunit.runner.json](xunit.runner.json) pins it, because this template ships
Turkish and English resources: a test that leaned on the machine's language would pass here and fail
on a CI runner set to another one.

---

## What is deliberately not covered

- **Repository paging.** `ReadRepository.GetPagedAsync` takes a `configureQuery` hook that nothing
  calls today, so its ordering logic is untested and unused at the same time. Worth covering as soon
  as something uses it.
- **Login timing.** Rejecting a wrong password and rejecting an unknown address are meant to take the
  same time. Asserting on a duration is flaky on shared CI hardware, so this is verified by reading
  the code rather than by a test.
- **Google sign-in.** Verifying a real ID token needs Google's keys and a real token. The resolver
  that chooses the verifier is covered; the verifier itself is not.
