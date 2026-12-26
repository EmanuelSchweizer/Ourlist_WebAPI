# CLAUDE.md

REST API for a shared shopping list app ("OurList"): ASP.NET Core (.NET 10),
EF Core, PostgreSQL, SignalR. The Next.js frontend lives in a separate repo
(`shopping_list_app`). See `README.md` for features and local configuration.

## Commands

```bash
dotnet build ShoppingList_WebAPI.sln
```

```bash
dotnet run --project ShoppingList_WebAPI
```

```bash
dotnet test ShoppingList_WebAPI.Tests
```

```bash
dotnet ef migrations add <Name> --project ShoppingList_WebAPI
```

- Running the app needs PostgreSQL, plus `ConnectionStrings:DefaultConnection`,
  `ApiKey` and `Jwt:Secret|Issuer|Audience` in `appsettings.Development.json`
  (gitignored) or environment variables. Never commit secrets.
- The app listens on `PORT` (default 8080). Migrations and `SeedData` run on
  every startup.

## Workflow

For every feature, in this order:

1. **Tests first.** Write the tests for the new behavior, run them and see them
   fail for the expected reason. Only then write the feature.
2. **Implement** just enough to make the tests pass, following the clean code
   principles below.
3. **Validation loop** after every implementation: build and run the tests, fix
   what fails, and repeat until both succeed. Never weaken, skip or delete a
   test just to make it pass.
4. **Review** once at the end of the feature, then give the user suggestions for
   improvement.

```bash
dotnet build ShoppingList_WebAPI.sln && dotnet test ShoppingList_WebAPI.Tests
```

The review covers **only the code of the feature just built** (its diff and new
files). Never scan the whole project. Present the suggestions to the user and
let them decide; don't apply them unasked.

## Clean code

- Meaningful names that say what something does.
- Small methods and classes with a single responsibility.
- No duplication; extract shared logic.
- Keep it simple: no abstractions or features nobody asked for.
- Depend on interfaces and inject dependencies.
- Prefer guard clauses to deep nesting.
- No dead or commented-out code. Comments explain why, not what.

## Layout (`ShoppingList_WebAPI/`)

| Folder | Content |
|---|---|
| `Controllers/` | Thin: read the user from claims, call a service, return the result |
| `Services/<Area>/` | Business logic and authorization checks, interface + class |
| `DTOs/<Area>DTOs/` | Request and response types; entities are never returned |
| `Models/`, `Data/` | EF entities, `AppDbContext` (relations, indexes), seed and demo data |
| `Extensions/` | DI, auth, CORS/SignalR, rate limiting, claim helpers |
| `Middleware/` | API key check, global exception handler |
| `Hubs/` | SignalR hub at `/hubs/shoppingList` |

## Conventions

- Primary constructors for dependency injection.
- Register new services in `Extensions/ApplicationServicesExtensions.cs`.
- Async methods take a `CancellationToken` and pass it on to EF.
- Services use `AppDbContext` directly; there is no repository layer.
- Don't catch and translate errors in controllers. Throw, and
  `GlobalExceptionHandlerMiddleware` maps the exception:

  | Exception | Status |
  |---|---|
  | `KeyNotFoundException` | 404 |
  | `InvalidOperationException`, `ArgumentException` | 400 |
  | `UnauthorizedAccessException` | 403 |
  | `OperationCanceledException` | 408 |
  | anything else | 500 |

- The exception message is sent to the client (except for 408 and 500), so keep
  internal details out of it.

## Access rules

- Every request needs the `X-API-Key` header, except the paths listed in
  `ApiKeyMiddleware.ExemptPaths`.
- Protected endpoints need `[Authorize]`; there is no global default. Get the
  user ID with `User.GetUserId()`, never from the request.
- List items: owner **or** shared user. Renaming and sharing a list: owner only.
  Deleting a list as a shared user only removes that user's share.
- Lists are joined with an invite link (`POST /SharedList/{listId}/invite`,
  `POST /SharedList/join`): one link per list, usable by several people for 7
  days, stored hashed. Removing a participant disables it.
- Answer "no access" with `KeyNotFoundException`, so the response does not
  reveal that the list exists.
- Roles are `user`, `admin` and `demoAdmin`. `demoAdmin` is read-only and gets
  `DemoData` instead of real users. Keep it that way for new admin endpoints.
- `UserController.ResolveOrCreateUser` returns tokens for any email without a
  password. Only the API key protects it, so the key must stay server-side in
  the frontend.
- `POST /User/demo` creates a temporary `demoAdmin` with buddies and sample
  lists. Only demo users have `DemoSessionId` and `DemoExpiresAt`; cleanup must
  never touch users without them. They are deleted on logout or by
  `DemoCleanupService` after 2 hours, and can only share within their session.
- The app server makes the API calls, so anonymous limits by IP are shared by
  all users. `/User/refresh` therefore has its own shared, generous limit.
- Access tokens live 15 minutes, refresh tokens 30 days. Refresh tokens are
  stored hashed and rotated; reusing a revoked one revokes all of the user's
  tokens.

## Data

- Users are not simply deleted: `UserService.DeleteUserAsync` first moves their
  items in other people's lists to the placeholder user
  (`SeedData.DeletedUserEmail`). A new foreign key to `User` needs the same care.
- Change the schema through a new migration; don't edit existing ones.
- Timestamps are `DateTime.UtcNow`.

## Live updates

Only list items are live. `ListItemsService` saves first, then sends
`ItemAdded`, `ItemUpdated` or `ItemDeleted` to the group `list-{id}`. Event names
and payloads are a contract with the frontend.

## Tests

xUnit with the EF InMemory provider; use `TestDbContextFactory.Create()` for a
fresh database per test. There is no mocking library; `TestHelpers/` has
`TestData` for users, lists and items and `FakeHubContext` for SignalR. Test names start with the
method, usually `Method_WhenCondition_ExpectedResult`.
InMemory does not enforce unique indexes, foreign keys or delete behavior.

## Deployment

`.github/workflows/test.yml` runs the tests on every pull request. A push to
`main` triggers `.github/workflows/deploy-backend.yml`, which runs the same
tests first and only if they pass builds the Docker image, pushes it to AWS ECR
and redeploys the ECS service. `README.md` and the `Dockerfile` comments still
mention Railway.
