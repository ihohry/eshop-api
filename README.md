# EShop API

An e-commerce REST API built with ASP.NET Core 10, EF Core and PostgreSQL, with production-minded practices from day one: structured logging, validated configuration, consistent error handling and CI.

> **Status:** under active development. See [Status](#status) below.

## Tech stack

- .NET 10, ASP.NET Core minimal APIs
- EF Core 10 with PostgreSQL 17 (Docker)
- Serilog for structured logging
- OpenAPI with the Scalar UI (Development only)
- GitHub Actions for CI, Dependabot for dependency updates
- ASP.NET Core Identity with JWT access tokens and rotating refresh tokens
- MailKit for email, Mailpit as the development mail server
- Product images stored on local disk behind an interface (cloud storage can replace it later)
- Stripe Checkout (hosted payment page) for card payments, with webhooks and refunds
- xUnit v3 tests: integration tests on a real PostgreSQL (Testcontainers), domain unit tests and architecture tests
- CodeQL code scanning on pushes and pull requests to `main`, and weekly

## Architecture

A modular monolith with three projects and three test projects. Dependencies point inward (Api, Infrastructure, Domain):

- `src/EShop.Api`: endpoints, middleware, composition root
- `src/EShop.Domain`: entities and domain rules, no dependencies
- `src/EShop.Infrastructure`: EF Core, DbContext, options, Identity, email
- `tests/`: `EShop.Api.IntegrationTests`, `EShop.Domain.UnitTests`, `EShop.ArchitectureTests`

Other design choices:

- Errors are returned as RFC 9457 ProblemDetails, handled by one global exception handler.
- Settings are typed options validated on startup. Secrets come from environment variables or user-secrets, never from committed files.
- Strict analyzers are enabled, and warnings are treated as errors.
- Concurrency-sensitive rules (stock, cancel, refresh, refunds) are decided by the database and covered by parallel integration tests.

## Getting started

### Prerequisites

- .NET SDK 10.0.401 or newer (see `global.json`)
- Docker with Docker Compose v2 (Linux: `docker.io` + compose plugin; Windows and macOS: Docker Desktop)

### Run locally

The steps below use a Bash shell (Linux and macOS). On Windows, use the PowerShell variant further down.

```bash
# 1. Create your local settings and set a password in .env
cp .env.example .env

# 2. Start PostgreSQL (host port 5433)
docker compose up -d

# 3. Store the connection string in user-secrets
#    (use the same password as POSTGRES_PASSWORD in .env)
dotnet user-secrets set "ConnectionStrings:Default" \
  "Host=localhost;Port=5433;Database=eshop;Username=eshop;Password=<your password>" \
  --project src/EShop.Api

# 4. Restore packages and the pinned dotnet-ef tool, then apply the migrations
dotnet restore
dotnet tool restore
dotnet ef database update \
  --project src/EShop.Infrastructure \
  --startup-project src/EShop.Api

# 5. Set a JWT signing key in user-secrets (at least 43 characters, which is
#    256 bits in base64; the app does not start without it)
dotnet user-secrets set "Identity:Jwt:SigningKey" "$(openssl rand -base64 48)" --project src/EShop.Api

# 5b. Store your Stripe test keys in user-secrets (the Stripe settings are
#     validated on startup; use a sandbox key that starts with sk_test_)
dotnet user-secrets set "Stripe:SecretKey" "sk_test_..." --project src/EShop.Api
dotnet user-secrets set "Stripe:WebhookSecret" "whsec_..." --project src/EShop.Api

# 6. Run the API
dotnet run --project src/EShop.Api
```

To receive Stripe webhooks locally, install the [Stripe CLI](https://docs.stripe.com/stripe-cli) and run it in a second terminal, with your `sk_test_...` key (the same sandbox as the app):

```bash
stripe listen --api-key "sk_test_..." --events checkout.session.completed --forward-to localhost:5097/webhooks/stripe
```

The command prints a `whsec_...` signing secret. Store it as `Stripe:WebhookSecret` (as in step 5b) and restart the API.

**macOS:** install the .NET SDK (for example `brew install --cask dotnet-sdk`) and Docker Desktop, then use the Bash steps above.

**Windows (PowerShell):** install the .NET SDK and Docker Desktop. Differences from the Bash steps:

```powershell
# 1. Copy the settings file
Copy-Item .env.example .env

# 3. Use backticks (not backslashes) for line breaks, or put the command on one line
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5433;Database=eshop;Username=eshop;Password=<your password>" --project src/EShop.Api

# 4. Put the command on one line
dotnet ef database update --project src/EShop.Infrastructure --startup-project src/EShop.Api

# 5. openssl is usually not available; generate the key with .NET instead
$key = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
dotnet user-secrets set "Identity:Jwt:SigningKey" $key --project src/EShop.Api
```

Steps 2, 5b and 6 are the same (the Stripe commands are single-line and work in PowerShell too). Step 4 is the same, except that the `dotnet ef` command must be on one line. These Windows and macOS steps are written from the tool documentation; the project is developed and tested on Linux.

Check that it works (on Windows PowerShell use `curl.exe`, because `curl` is an alias there):

```bash
curl -i http://localhost:5097/health
```

Development mail inbox (Mailpit): <http://localhost:8025>

The email settings for Development (Mailpit, sender address, link templates) are in `appsettings.Development.json`. In production there is no such file: all required values come from environment variables, where a double underscore replaces the colon (for example `Identity__Jwt__SigningKey`, `Email__Host`, `Email__Password`, `Stripe__SecretKey`, `Stripe__WebhookSecret`).

## Run the API in a container

The API can also run as a container next to PostgreSQL, Mailpit and a Caddy reverse proxy. The container uses the `Production` environment, so this is a check of the delivery setup. For daily development, `dotnet run` is faster.

1. In `.env`, set `POSTGRES_PASSWORD`, `JWT_SIGNING_KEY` (generate it with `openssl rand -base64 48`), `STRIPE_SECRET_KEY` and `STRIPE_WEBHOOK_SECRET`. `.env.example` lists all variables. Docker Compose stops with a message when a required value is missing.
2. Start the stack (ports 80 and 443 on your machine must be free):

   ```bash
   docker compose --profile app up -d --build
   ```

3. Check it:

   ```bash
   curl -k -i https://localhost/api/health
   ```

   The `-k` option is needed because, for `localhost`, Caddy uses its own local certificate, which `curl` does not trust.

Notes:
- The plain `docker compose up -d` starts only PostgreSQL and Mailpit. The `migrate`, `api` and `caddy` services are in the `app` profile.
- The layout is same-origin: the API is served at `/api` and a frontend is planned for `/`. Caddy removes the `/api` prefix before it forwards a request, so the API itself keeps its normal paths (`/health`, `/auth/login`, ...). Until there is a frontend, all other paths return `404`.
- Caddy redirects HTTP to HTTPS. For a real domain, set `SITE_ADDRESS` in `.env` to the domain name: Caddy then gets and renews a certificate by itself (the domain must point to the server, and ports 80 and 443 must be reachable from the internet).
- The API is also published on `127.0.0.1:8080`, so you can call it directly from your machine without the proxy.
- The compose network has a fixed address range (`172.28.0.0/16`). The API accepts the client address from the `X-Forwarded-For` header only from requests that come from this range (that is, from Caddy), so other clients cannot fake it (see "Running behind a reverse proxy").
- Database migrations are applied automatically. The `migrate` service runs an EF Core migration bundle (built in the `Dockerfile`) once and exits. The `api` service starts only after `migrate` has finished successfully, so the schema is ready before any API instance runs. If a migration fails, the API does not start; check the reason with `docker compose logs migrate`. A second `up` is safe: the bundle skips migrations that are already applied, so when nothing is pending it changes nothing and ends with `Done.`
- The migration bundle is built for `linux-x64`. On an ARM machine, change `-r linux-x64` in the `Dockerfile` to `-r linux-arm64`.
- CI builds the `migrate` and API images on every pull request, on every push to `main` and once a week, without publishing them. This finds a broken `Dockerfile` before it is merged. It does not update images on your machine; to rebuild them on the newest base images, run `docker compose --profile app build --pull` and then `docker compose --profile app up -d`.
- Uploaded product images are stored in the Docker volume `eshop-api-images`. Caddy keeps its certificates in the volume `caddy-data`.
- The links in confirmation and password reset emails point to `http://localhost:8080`. They are placeholders until there is a frontend.

### API documentation

In Development, the interactive API documentation is available at <http://localhost:5097/scalar>.

### Running the tests

```bash
dotnet test
```

The integration tests start a real PostgreSQL 17 with Testcontainers, so Docker must be running. No other setup or secrets are needed: the tests use fake email and payment services and a temporary image folder. The domain unit tests and the architecture tests need no Docker.

## Authentication

| Endpoint | Description |
| --- | --- |
| `POST /auth/register` | Create an account and send a confirmation email |
| `POST /auth/confirm-email` | Confirm the email address |
| `POST /auth/resend-confirmation` | Send the confirmation email again |
| `POST /auth/login` | Get an access token and a refresh token |
| `POST /auth/refresh` | Rotate the refresh token |
| `POST /auth/logout` | Revoke the refresh token family |
| `POST /auth/forgot-password` | Send a password reset email |
| `POST /auth/reset-password` | Set a new password |
| `GET /me` | Show the current user (needs an access token) |

Emails (confirmation and password reset) are handed to a background dispatcher, so these endpoints do not wait for the mail server. Known limitation: the dispatcher keeps waiting emails in memory, so they are lost if the application crashes, and a failed email is not retried. A user can request a new email with `POST /auth/resend-confirmation` or `POST /auth/forgot-password`.

Confirmation and password reset links are protected with ASP.NET Core Data Protection keys. The keys are stored in the database (table `DataProtectionKeys`), so a link stays valid after a restart or after the container is recreated, and all instances share the same keys. The application name is fixed to `EShop.Api`, so `dotnet run`, the container and the tests use the same keys. Known limitation: the keys are stored unencrypted. They protect only links that are valid for 24 hours, but the database and its backups should still be treated as sensitive.

## Catalog

Public endpoints:

| Endpoint | Description |
| --- | --- |
| `GET /categories` | Category tree (two levels) |
| `GET /products` | Active products, with paging, category filter, search and sorting |
| `GET /products/{slug}` | Product details with images |
| `GET /images/{fileName}` | Product image file |

Admin endpoints (role `Admin`):

| Endpoint | Description |
| --- | --- |
| `POST/PUT/DELETE /admin/categories` | Manage categories |
| `POST/PUT/DELETE /admin/products` | Manage products (delete deactivates the product) |
| `PUT /admin/products/{id}/stock` | Set the stock quantity |
| `POST/DELETE /admin/products/{id}/images` | Upload and delete product images |

Image URLs in product responses are paths relative to the API, for example `/images/{fileName}`. A client that reaches the API under a prefix (for example `/api` behind the reverse proxy) must add that prefix itself.

In Development, an empty catalog is filled with sample data on startup.

## Cart

All cart endpoints need a logged-in user.

| Endpoint | Description |
| --- | --- |
| `GET /cart` | Show the cart with prices from the catalog |
| `POST /cart/items` | Add a product |
| `PUT /cart/items/{productId}` | Set the quantity |
| `DELETE /cart/items/{productId}` | Remove a product |
| `DELETE /cart` | Clear the cart |

## Orders

Customer endpoints (logged-in user):

| Endpoint | Description |
| --- | --- |
| `POST /orders` | Checkout: turn the cart into an order and reserve the stock |
| `GET /orders` | List my orders (paged, newest first) |
| `GET /orders/{id}` | Show one of my orders |
| `POST /orders/{id}/cancel` | Cancel an order that is not yet paid or confirmed |
| `POST /orders/{id}/pay` | Get a payment link for a prepaid order |

At checkout the customer chooses a delivery method (`Courier` or `PickupPoint`) and a payment method:

- `Prepaid` (default): the order waits for payment (`PendingPayment`).
- `PayOnReceipt`: pickup points only. The order waits for the admin to confirm it (`PendingConfirmation`). This is disabled by default (`Orders:PayOnReceiptEnabled`) and limited by `Orders:PayOnReceiptMaxTotal` (default 300).

Unpaid and unconfirmed orders expire after a payment window (`Orders:PaymentWindowMinutes`, default 24 hours). A background worker checks every `Orders:ExpiryCheckIntervalSeconds` (default 60) and returns the stock of expired orders.

Admin endpoints (role `Admin`):

| Endpoint | Description |
| --- | --- |
| `GET /admin/orders` | List all orders (paged, optional `status` filter) |
| `GET /admin/orders/{id}` | Show any order |
| `POST /admin/orders/{id}/mark-paid` | Confirm the payment (prepaid orders) |
| `POST /admin/orders/{id}/confirm` | Confirm an order after contacting the customer (pay on receipt) |
| `POST /admin/orders/{id}/ship` | Mark as shipped |
| `POST /admin/orders/{id}/deliver` | Mark as delivered |
| `POST /admin/orders/{id}/refuse` | The customer refused the parcel (pay on receipt); returns the stock |
| `POST /admin/orders/{id}/cancel` | Cancel an order that was not shipped and return the stock |
| `POST /admin/orders/{id}/refund` | Refund a paid or cancelled prepaid order through Stripe |

## Returns and warranty

A customer can return products from a delivered order within the return window (`Orders:ReturnWindowDays`, default 14). Orders show `returnableUntil` once they are delivered. Several partial returns per order are possible, as long as the total does not exceed the quantity bought.

Customer endpoints (logged-in user):

| Endpoint | Description |
| --- | --- |
| `POST /orders/{orderId}/returns` | Request a return (product lines, quantities, reason) |
| `GET /orders/{orderId}/returns` | List the returns of my order |

Admin endpoints (role `Admin`):

| Endpoint | Description |
| --- | --- |
| `GET /admin/returns` | List returns (paged, optional `status` filter) |
| `GET /admin/returns/{id}` | Show one return |
| `POST /admin/returns/{id}/approve` | Approve a request |
| `POST /admin/returns/{id}/reject` | Reject a request, with an optional reason |
| `POST /admin/returns/{id}/receive` | Mark the goods as received and return them to stock |
| `POST /admin/returns/{id}/refund` | Refund a received return (through Stripe for prepaid orders; a status change for pay on receipt) |

For prepaid orders the refund goes through Stripe (see [Payments](#payments)); for pay-on-receipt orders it is only a status, and the money is returned manually.

Every product has `warrantyMonths` (default 24, `0` means no warranty). It is shown in the product responses and can be set by an admin when creating or updating a product. Warranty claims are a manual support process; the API has no warranty logic.

## Payments

Prepaid orders are paid on a Stripe-hosted Checkout page (test mode in development). The provider is behind `IPaymentGateway`, so another one can be added later.

1. The customer calls `POST /orders/{id}/pay` and gets a payment link. A valid open link is returned again. The link lives until the earlier of the order expiry and 23 hours, and `/pay` is refused when less than 31 minutes remain. The link can be forwarded to someone else.
2. Stripe calls `POST /webhooks/stripe`. This endpoint is anonymous; the Stripe signature check is the authentication. Only `checkout.session.completed` with a paid status is handled, and the order and payment become `Paid` in one transaction. Repeated events are harmless.
3. If an order is cancelled or expires, its open payment link is closed. If a payment still arrives for an order that is no longer waiting for payment, it is refunded automatically.

Settings (section `Stripe`): `SecretKey`, `WebhookSecret`, `SuccessUrlTemplate`, `CancelUrlTemplate`. Keys come from user-secrets or environment variables (`Stripe__SecretKey`, `Stripe__WebhookSecret`), never from files.

### Refunds

- `POST /admin/orders/{id}/refund`: refunds a `Paid` or `Cancelled` prepaid order (a paid order is cancelled first, and the stock is returned).
- `POST /admin/returns/{id}/refund`: for prepaid orders, this refunds the stored return amount through Stripe. Partial refunds are supported; the payment becomes `Refunded` when the full amount is returned.
- Before refunding, the API checks Stripe for an existing refund with the same key, so a retry never refunds twice. A Stripe failure gives `502` and can be repeated.
- Returns of pay-on-receipt orders stay a manual status change, because the money can be cash, card or something else.

Known limitations: a failed automatic refund of a late payment is not retried (refund it in the Stripe Dashboard), and refunds made by hand in the Dashboard are not detected.

## Running behind a reverse proxy

In production, put the API behind a reverse proxy that terminates TLS and forwards plain HTTP to the API over a private network. The proxy reports the original client address and scheme in the `X-Forwarded-For` and `X-Forwarded-Proto` headers. By default the API ignores these headers, because any client could send fake ones and avoid the rate limit. To use them, list the proxies you trust:

| Setting | Environment variable | Default | Meaning |
|---|---|---|---|
| `Https:TrustForwardedHeaders` | `Https__TrustForwardedHeaders` | `false` | Use the forwarded headers |
| `Https:KnownProxies` | `Https__KnownProxies__0`, `__1`, ... | none | IP addresses of trusted proxies |
| `Https:KnownNetworks` | `Https__KnownNetworks__0`, `__1`, ... | none | Trusted networks in CIDR notation, for example `172.18.0.0/16` |
| `Https:HstsMaxAgeDays` | `Https__HstsMaxAgeDays` | `365` | How long browsers must use HTTPS only (1 to 730) |

The API does not start if `TrustForwardedHeaders` is `true` without at least one known proxy or network, or if an address is invalid. Only requests that come from a listed proxy are allowed to set the client address, so the per-client rate limit keeps working.

Outside Development the API sends the `Strict-Transport-Security` header (without `includeSubDomains` and `preload`). Make sure HTTPS works on your domain before you deploy, because browsers remember the header for the configured time.

The Docker Compose setup with Caddy (see "Run the API in a container") is a working example. Behind a proxy that serves the API under `/api`, the Stripe webhook address is `https://<your domain>/api/webhooks/stripe`. The proxy removes `/api`, so the endpoint stays `/webhooks/stripe`.

## Status

Identity, catalog, cart, orders (including pay on receipt), returns with warranty, payments and the test suite are complete. The production delivery work is next.

- [x] Foundation: solution structure, error handling, PostgreSQL, logging, CI
- [x] Identity (registration, email confirmation, login, JWT, refresh tokens, password reset)
- [x] Catalog (categories, products, images, stock)
- [x] Cart
- [x] Orders and inventory (checkout, expiry, pay on receipt)
- [x] Returns and warranty
- [x] Payments (Stripe Checkout, webhook, refunds)
- [x] Tests and quality (integration, unit and architecture tests, CodeQL)
- [ ] Delivery