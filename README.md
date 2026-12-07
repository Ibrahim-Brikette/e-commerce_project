# Maison: e-commerce (ASP.NET Core 10 + PostgreSQL)

An online shop for clothing and fragrances:
- **Shop:** browse, filter, cart without an account, wishlist.
- **Checkout:** cash on delivery or card with Stripe.
- **My account:** orders, addresses, profile.
- **/Manage:** dashboard, products, orders, **reports** (revenue, charts, CSV export), users, roles and permissions.
- **REST API:** `/api/...` for Bruno, Postman or a mobile app. It uses the same services as the pages.

> Working with Git as a team? See **[GIT-GUIDE.md](GIT-GUIDE.md)**.

---

## 1. What you need

| Tool | Why |
|---|---|
| **.NET 10 SDK** | build and run (`dotnet --version` should show 10.x) |
| **PostgreSQL** (14 or newer) and pgAdmin (optional) | the database |
| **EF Core tools** | create the tables: `dotnet tool install --global dotnet-ef` |
| A **Gmail account with 2-step verification** | to send the verification and password emails |
| A **Stripe account** (test mode, free) + the **Stripe CLI** | only for card payments; cash works without it |

---

## 2. Secrets: never in `appsettings.json`

Passwords and keys go in **user-secrets**. They are stored on your PC only (`%APPDATA%\Microsoft\UserSecrets\fd7c62aa-...\secrets.json`), never in the project or in Git. The project already has a `UserSecretsId`.

Open a terminal **in the project folder** (where `e-commerce.csproj` is) and run, replacing every `<...>`:

```powershell
# Database
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=<database name>;Username=<postgres user>;Password=<postgres password>"

# Login tokens: a long random key (at least 64 characters), see below how to make one
dotnet user-secrets set "JwtSettings:SecretKey" "<random key>"

# Emails (Gmail): the "app password" is 16 letters, made in Google Account > Security > 2-Step Verification > App passwords
dotnet user-secrets set "EmailSettings:SenderEmail" "<gmail address>"
dotnet user-secrets set "EmailSettings:Username"    "<gmail address>"
dotnet user-secrets set "EmailSettings:Password"    "<gmail app password>"

# The first admin account, created automatically at startup
dotnet user-secrets set "SeedAdmin:Email"    "<admin email>"
dotnet user-secrets set "SeedAdmin:Password" "<admin password: 8+ chars, upper, lower, digit, symbol>"

# Stripe (only for card payments). Test keys start with sk_test_
dotnet user-secrets set "Stripe:SecretKey"     "<sk_test_...>"
dotnet user-secrets set "Stripe:WebhookSecret" "<whsec_... printed by 'stripe listen', see section 5>"
```

A random JWT key:
- PowerShell 7: `[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(64))`
- Git Bash: `openssl rand -base64 64`

Useful commands:
- `dotnet user-secrets list`: shows what is set. It prints the values, so don't share the output.
- `dotnet user-secrets remove "<key>"`: removes one.

User-secrets are used when the app runs in **Development** (Visual Studio, `dotnet run`). They **override** `appsettings.json`.

### Settings that are not secret (`appsettings.json`, already filled)
| Key | Default | Meaning |
|---|---|---|
| `JwtSettings:Issuer` / `Audience` | `e-commerce-api` / `e-commerce-client` | token names |
| `JwtSettings:AccessTokenExpirationMinutes` | 15 | login token life (renewed automatically) |
| `JwtSettings:RefreshTokenExpirationDays` | 7 | how long you stay logged in |
| `EmailSettings:SmtpHost` / `SmtpPort` | `smtp.gmail.com` / 587 | mail server |
| `EmailSettings:SenderName` | `E-Commerce Store` | sender name in emails |
| `EmailSettings:FrontendBaseUrl` | `https://localhost:7167` | address used in email links: **change it when the site is online** |
| `Stripe:TndToEurRate` | 0.30 | 1 TND = 0.30 EUR for card payments (prices are TND, Stripe charges EUR) |
| `Stripe:Currency` | `eur` | currency charged by Stripe |
| `Stripe:SessionExpiryMinutes` | 30 | an unpaid card order is cancelled after this |

Shop name, contact email (**replace the placeholder `contact@maison.tn`**) and return days are in `Infrastructure/ShopInfo.cs`.

---

## 3. Create the database

1. In PostgreSQL, create an empty database with the name used in the connection string (pgAdmin: Databases → Create).
2. In the project folder:
   ```powershell
   dotnet ef database update
   ```
   This creates every table from the `Migrations` folder. Run it again whenever a new migration is added.

---

## 4. Run the app

- **Visual Studio:** choose the **https** profile and press **Ctrl+F5** (without debugging, so it doesn't stop on errors the app already handles).
- **Terminal:** `dotnet run --launch-profile https`

Then open **https://localhost:7167**. The http address is http://localhost:5034.

The first time, trust the local certificate: `dotnet dev-certs https --trust`.

At startup the app creates the roles **Admin** and **Customer**, gives Admin every permission, and creates the admin account from `SeedAdmin`. If `SeedAdmin` is missing, a warning is logged and no admin is created.

---

## 5. Card payments in test mode (optional)

1. Install the Stripe CLI, then run `stripe login` once.
2. Each time you test, keep this running in a second terminal:
   ```powershell
   stripe listen --forward-to https://localhost:7167/api/payments/stripe/webhook --skip-verify
   ```
   The first time, copy the `whsec_...` it prints into `Stripe:WebhookSecret` (section 2).
3. On Stripe's payment page, use a test card: `4242 4242 4242 4242`, any future date (e.g. `12/34`), any 3-digit code, any name. Leave "Save my information" unticked.
   - `4000 0000 0000 0002`: declined.
   - `4000 0000 0000 3220`: asks for 3D Secure. Click **Complete**.

Without `Stripe:SecretKey`, the card option is greyed out and cash still works.

---

## 6. Logging in

### As the admin
| | |
|---|---|
| Address | https://localhost:7167/Account/Login |
| Email | `__________________` (your `SeedAdmin:Email`) |
| Password | `__________________` (your `SeedAdmin:Password`) |

After logging in, the header shows **Manage**, which opens **/Manage**:
- Dashboard
- Orders
- Reports
- Products, Categories, Brands
- Users
- Roles

The admin can also shop like anyone else.

### As a normal user (customer)
| | |
|---|---|
| Address | https://localhost:7167/Account/Login |
| Email | `__________________` |
| Password | `__________________` |

Two ways to get a customer account:
1. **Sign up** at `/Account/Register`, open the verification email and click its link, then log in. You can't log in before verifying. The login page offers to resend the link.
2. **Admin creates it:** /Manage/Users → **+ New account**, role **Customer**. It is verified at once, with no email.

Every new account gets the **Customer** role. It has no permissions, because shopping only needs to be logged in.

### A staff member (e.g. stock keeper)
1. /Manage/Roles → create a role and tick its permissions.
2. /Manage/Users → open the person → **Give role**.
3. They log in again. Changes reach someone already logged in within 15 minutes.

---

## 7. Where things are

| Who | Pages |
|---|---|
| Everyone | `/` home, `/shop` (filters), `/product/{id}`, `/cart`, `/help`, `/terms`, `/privacy` |
| Logged in | `/checkout`, `/account/orders`, `/account/addresses`, `/account/profile`, `/account/wishlist` |
| Staff (permissions) | `/Manage` and its pages (`/Manage/Reports` needs "See reports") |
| API | `/api/...`: see the API guide |

Detailed guides (in the `dotnet` notes folder):
- `api-usage-guide.md`
- `shop-usage-guide.md`
- `customer-checkout-and-account-guide.md`
- `manage-pages-guide.md`
- `reports-guide.md`
- `phase-*.md`: what each step changed

Code layout:
- `Controllers/`: pages (Shop, Basket, Checkout, MyAccount, Account…) and API (`[Route("api/...")]`)
- `Areas/Manage/`: staff pages
- `Services/`: all the business rules, shared by pages and API
- `Models/`: entities, DTOs, view models
- `Views/`, `wwwroot/` (css, js; `lib/chartjs/` is Chart.js for the reports; `uploads/` holds the product photos, not in Git: **back it up**)

---

## 8. Common problems

| You see | Fix |
|---|---|
| `42703: column ... does not exist` | A migration is missing: `dotnet ef database update` |
| "This site can't be reached" | The app is not running, or you opened the wrong port (use 7167) |
| No verification email | Check `EmailSettings` (Gmail app password, not your normal password); the error is in the app's output window |
| Visual Studio stops on an exception that the page handles | Start with **Ctrl+F5**, or reset Debug → Windows → Exception Settings |
| "Too many requests" on login or register | Limited to 10 tries per minute per address; wait a minute |
| Card option greyed out | `Stripe:SecretKey` is not set |
| Card order stays "Not paid" | `stripe listen` is not running; the confirmation page still checks with Stripe, and a background check runs every 5 minutes |
| No "Manage" link | The account has no staff permission, or log out and in again after a role change |
| Prices like `49,90` refused | Type decimals with a dot: `49.90` |
