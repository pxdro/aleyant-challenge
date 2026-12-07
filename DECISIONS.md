# Decisions

## Delivery and persistence

- Use ASP.NET Core on .NET 10, Vue, and SQL Server 2022 Developer.
  SQL Server and Vue are the brief's preferred choices.
  PostgreSQL would also meet the brief and support a native ARM database container.
  The supported local path uses an x86-64 Linux Docker engine.
- Pin the SQL Server container to `2022-CU27-GDR2-ubuntu-22.04`.
  The Docker registry returned `not found` for the planned CU28 tag.
  CU27 GDR2 serves the same SQL Server 2022 Developer setup.
- Serve Vue from ASP.NET Core on one origin and publish its port to loopback.
  The API and SignalR use the same origin as the storefront.
  SQL Server stays on the Compose network and an authenticated query gates startup.
- Enable automatic migration and seed explicitly for the Compose database.
  A supplied `ConnectionStrings__Catalog` alone leaves bootstrap disabled.
  The initial EF Core migration owns the sample data, and a persistent identity bootstrap marker makes Bob a one-time seed.
  A restart retains catalog changes and account changes made in the same volume.

## Catalog

- Store parentage as a nullable category foreign key, with each top-level category at level one.
  The seeded root is editable and the catalog can have several roots.
  Products can belong to any category.
- Trim category names and use a case-insensitive, accent-sensitive SQL collation for global uniqueness.
  Validate a move against cycles and the ten-level limit across its entire subtree.
  Require Bob to empty a category before deleting it.
  This preserves its children and products until Bob acts on them.
- Use EF Core for migrations and writes and Dapper for the shared catalog read.
  Serialize writes that protect catalog invariants and read the tree and products inside one transaction.
  The design favors consistency for a small catalog where Bob reorganizes categories and products frequently.
- Return both the category tree and the matching products in the public catalog response.
  The shop combines applied category branches as a union and includes descendants.
  SignalR tells clients to refetch after a committed change.
  The storefront confirms the chosen product still belongs to the applied results before opening its details.

## Accounts

- Keep the storefront public.
  Registration creates a User account, and catalog and account administration require a current Admin role.
  User management covers listing, deleting, promoting, and demoting.
  It protects the last administrator.
- Use ASP.NET Core Identity for password hashing and its native opaque bearer ticket for this first-party demo.
  Store the access ticket and its expiry in the tab's `sessionStorage` so an unexpired session survives a page reload.
  Validate a restored session with the API before granting admin access.
  Clear the saved session on sign-out, expiry, or when the API reports the session is invalid.
  An app restart invalidates existing tickets, so the next protected access requires a new sign-in.
  This keeps the existing API contract and makes the ticket readable by scripts running on the same origin.
  Token renewal is a follow-up. Expired sessions require a new sign-in.
  Email confirmation, password recovery, and email and password editing are outside the agreed scope.

## Before production

- Terminate TLS and configure a trusted SQL Server certificate, a least-privilege application account, and managed secrets.
  The local Compose path uses HTTP on loopback, the database's local `sa` login, and an explicit SQL certificate trust override.
- Run migrations with a deployment identity and establish tested backups, restores, and recovery objectives.
  The local database volume provides persistence for the demo.
- Choose the production identity and account recovery flow, protect the data protection key ring, and define session lifetimes and abuse controls.
  Add audit history and operational monitoring for catalog and account changes.
- Measure catalog sizes and access patterns before choosing pagination, caches, a hierarchy index, or a SignalR scale-out mechanism.
  The local design reads the small catalog within a single application instance.

## Future improvements

### Security

- Require email verification for newly registered accounts.
- Expose the password policy through an API endpoint so the registration form renders guidance from the same policy the server enforces.
- Move session credentials from `sessionStorage` to `HttpOnly` cookies and add refresh-token rotation and revocation.
- Rate-limit the login and registration endpoints.

### Performance

- Paginate product results from `GET /api/catalog` while preserving category filters.
  Show the pages as an infinite-scroll product grid in the storefront.
- Expire and purge old `CreationReceipts` after a documented window for idempotent retries.
- Replace the global catalog write lock with optimistic concurrency that preserves category tree invariants.
- Add a SignalR backplane to propagate catalog updates across app instances.
- Coalesce overlapping catalog reads triggered by SignalR events, reconnects, and fallback refreshes.

### Reliability

- Add application liveness and readiness health checks and expose observability metrics.

### Cleanliness

- Replace `Catalog.postman_collection.json` with an OpenAPI specification and add Scalar if interactive documentation is needed.
- Use PrimeVue components consistently for forms, dialogs, and other UI controls.

## AI use

AI assisted with reading the brief, comparing options, drafting implementation and tests, and running independent reviews.
Separate builders worked on the API, Vue UI, and delivery, and the planner coordinated the shared contract.
Pedro chose the stack, category deletion rule, multi-category behavior, public access, and account scope.
Pedro's manual review identified the need to keep sign-in through a page reload.
Pedro reviewed the Backend and Frontend code and approved the integrated build after a second manual QA pass.
See [WORKLOG.md](WORKLOG.md) for implementation and verification evidence.
