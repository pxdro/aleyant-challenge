# Aleyant catalog

The storefront lets customers browse and filter the print catalog.
Bob manages the same categories, products, and user roles in the admin.

## Run locally

Use Docker Engine 28 or later on Linux x86-64, Compose v2, and at least 4 GB of memory available to Docker.
Docker Desktop on an x86-64 host can run the Linux engine.
The first build needs network access to pull images and restore packages.
Compose builds the API and Vue assets, so this path only requires Docker.

1. In a fresh checkout, copy the configuration example from the repository root.

   PowerShell

   ```powershell
   Copy-Item .env.example .env
   ```

   Bash

   ```sh
   cp .env.example .env
   ```

2. Set two different local passwords in `.env`.
   Each should have at least 12 characters, including uppercase and lowercase letters, a digit, and a symbol such as `!`.
   Use letters, digits, `!`, `@`, or `_` to keep both Compose and the SQL connection string unambiguous.
   `BOB_PASSWORD` is the sign-in password for `bob@email.com` on the first startup of a new database.
   Keep `MSSQL_SA_PASSWORD` with that database volume.
   Keep `.env` private and redact the passwords from `docker compose config` or container inspection output before sharing it.
   Set a unique `COMPOSE_PROJECT_NAME` in `.env` to give this checkout its own database volume if you run another copy locally.
   Set a different `APP_PORT` if both copies will run at once.
3. Build and start the stack.
   Starting the database under Compose accepts the SQL Server Developer license for development and testing.

   ```sh
   docker compose up --build -d
   docker compose ps
   ```

4. Open [the storefront](http://127.0.0.1:8080/) once bootstrap finishes.
   The admin is at [`/admin`](http://127.0.0.1:8080/admin).
   If port 8080 is occupied, set `APP_PORT` in `.env` and use the new port in both URLs.
   If the app does not respond, use `docker compose logs app db` to check database readiness and application startup.

The application serves the Vue assets, API, and live connection from the same loopback address.
SQL Server is reachable by the app on the Compose network.
The app applies the migrations and seeds the sample catalog and Bob on a fresh database.
Database files live in the project's `catalog-data` volume.

## Reviewer walkthrough

1. Open the storefront in a regular window.
   Expand the category tree, select **Business Essentials**, and apply the filter.
   Open **Business Cards** and check the name, description, and price range in its details.
2. Open the admin in a separate window and sign in as `bob@email.com` with `BOB_PASSWORD`.
   Reload the admin tab and confirm the same session can still open the admin.
   Move **Business Cards** from **Business Essentials** to **Marketing Materials**.
   In the storefront, keep the applied filter and check that **Business Cards** disappears without a reload.
   Apply **Marketing Materials** and confirm **Business Cards** appears there.
   Apply both categories and check that **Business Cards** appears once.
3. In the admin, create a temporary category, rename it, move it, and delete it once empty.
   Use a temporary product to exercise creation, details editing, category moves, and deletion.
   Try deleting a category that still contains a product and check that the admin explains the conflict.
4. Register a disposable account in a separate browser session.
   Sign in, browse the public storefront, and try the admin route as that account.
   As Bob, open **Users**, promote the new account, and sign in with it again to check admin access.
   As Bob, demote it, check that its admin access is revoked, and delete the test account.
   Try demoting Bob as the last administrator and verify the operation is refused.
5. Rename **Business Cards** to **Business Cards QA** in the admin.
   Register a second disposable account, promote it as Bob, and sign in as that account.
   Use it to change Bob's role to User.
6. Run `docker compose up -d --no-deps --force-recreate app`.
   Sign in again as the second administrator after the app starts.
   Confirm **Business Cards QA** still appears only under **Marketing Materials** in the two filters.
   In **Users**, confirm that one Bob account appears and still has the User role.
   To repeat the walkthrough, rename the product back to **Business Cards** and move it back to **Business Essentials**.
   Promote Bob, sign in as Bob, and remove the test administrator.

## Stop or reset

`docker compose down` stops and removes the containers while keeping the catalog database.
To start a fresh demo, `docker compose down --volumes` permanently deletes that project's catalog and account data.
The next startup will seed a new database.

## Tests

The API integration tests use SQL Server through Docker and require the .NET 10 SDK.

```sh
dotnet test tests/Catalog.Api.Tests/Catalog.Api.Tests.csproj --configuration Release
```

The browser tests require Node.js 24 and a dedicated Compose stack with a fresh database.
Copy `.env.example` to `.env.playwright` and set distinct local passwords and a free `APP_PORT`, such as `8081`.
Use a shell without exported `APP_PORT`, `BOB_PASSWORD`, or `MSSQL_SA_PASSWORD` so Compose reads these values from `.env.playwright`.
Start it from the repository root with a project name that differs from your reviewer stack.

```sh
docker compose --env-file .env.playwright -p aleyant-playwright up --build -d
```

Once the catalog responds, set `CATALOG_BASE_URL` to this stack's loopback URL and `BOB_PASSWORD` to the value from `.env.playwright`.
Run the browser tests from the repository root.

```sh
cd src/Catalog.Web
npm ci
npx playwright install chromium
npm run test:e2e
```

On a minimal Linux host, use `npx playwright install --with-deps chromium` to install Chromium and its system dependencies.

From the repository root, remove the test stack and its disposable volume when finished.
Use the same project name you used to start it.

```sh
docker compose --env-file .env.playwright -p aleyant-playwright down --volumes
```

See [DECISIONS.md](DECISIONS.md) for the design choices and production gaps.
