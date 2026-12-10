using e_commerce.Models.Data;
using e_commerce.Models.DTOs.Auth;
using e_commerce.Models.Entities;
using e_commerce.Repositories;
using e_commerce.Services;
using e_commerce.Services.Auth;
using e_commerce.Services.Email;
using e_commerce.Services.Payments;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using e_commerce.Infrastructure;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews()
    // Enums travel as text in JSON ("Shipped", not 3), in requests and responses
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// One JSON error shape (ProblemDetails) for every /api error
builder.Services.AddProblemDetails();
builder.Services.AddMemoryCache();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("DefaultConnection")
    ));

// 1. Must use <User, Role> to match IdentityDbContext<User, Role, Guid>
builder.Services
    .AddIdentity<User, Role>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders();

// 2. Configure JWT Authentication (must come AFTER AddIdentity)
var jwtSettings = builder.Configuration.GetSection("JwtSettings");
var secretKey = jwtSettings["SecretKey"];
if (string.IsNullOrWhiteSpace(secretKey) || secretKey.Length < 32)
    throw new InvalidOperationException("JwtSettings:SecretKey must be at least 32 characters (set it via dotnet user-secrets).");

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.MapInboundClaims = false;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtSettings["Issuer"],
        ValidAudience = jwtSettings["Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey)),
        ClockSkew = TimeSpan.Zero
    };

    // Hybrid login: the browser sends the JWT in the HttpOnly "accessToken" cookie.
    // Bruno / mobile apps keep using "Authorization: Bearer ...", which always wins.
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = ctx =>
        {
            if (!ctx.Request.Headers.ContainsKey("Authorization"))
            {
                // A token refreshed earlier in this request (AuthCookieRefreshMiddleware) comes first
                ctx.Token = ctx.HttpContext.Items[AuthCookies.AccessToken] as string
                            ?? ctx.Request.Cookies[AuthCookies.AccessToken];
            }
            return Task.CompletedTask;
        },

        // Not logged in: pages go to the login page, /api requests get 401 (JSON)
        OnChallenge = ctx =>
        {
            if (ctx.Request.Path.StartsWithSegments("/api")) return Task.CompletedTask;
            ctx.HandleResponse();
            var returnUrl = Uri.EscapeDataString(ctx.Request.Path + ctx.Request.QueryString);
            ctx.Response.Redirect($"/Account/Login?returnUrl={returnUrl}");
            return Task.CompletedTask;
        },

        // Logged in but missing the permission: pages go to an "access denied" page, /api requests get 403
        OnForbidden = ctx =>
        {
            if (!ctx.Request.Path.StartsWithSegments("/api"))
                ctx.Response.Redirect("/Account/AccessDenied");
            return Task.CompletedTask;
        }
    };
});

// 3. Register Permission Policies
builder.Services.AddAuthorization(options =>
{
    foreach (var permission in Permissions.GetAll())
    {
        options.AddPolicy(permission, policy =>
            policy.RequireClaim(Permissions.ClaimType, permission));
    }

    // "At least one of" policies for the /Manage pages (see Infrastructure/ManagePolicies.cs)
    ManagePolicies.Register(options);
});

// 4. Register Repositories & Services
builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
builder.Services.AddScoped<IProductRepository, ProductRepository>();
builder.Services.AddScoped<IOrderRepository, OrderRepository>();
builder.Services.AddScoped<ICartRepository, CartRepository>();
builder.Services.AddScoped<IWishListRepository, WishListRepository>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IBrandService, BrandService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddScoped<ICartService, CartService>();
// Cart of the pages: database cart when logged in, protected cookie for visitors (Services/ShopCartService.cs)
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IShopCartService, ShopCartService>();
builder.Services.AddScoped<IOrderViewService, OrderViewService>();   // orders as the pages show them
builder.Services.AddScoped<IManageReadService, ManageReadService>(); // /Manage dashboard and user list
builder.Services.AddScoped<IReportService, ReportService>();         // /Manage/Reports and /api/admin/reports
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IWishListService, WishListService>();
builder.Services.AddScoped<IAddressService, AddressService>();
builder.Services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
builder.Services.AddScoped<IUserActionTokenRepository, UserActionTokenRepository>();

builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("EmailSettings"));
builder.Services.AddScoped<IEmailService, SmtpEmailService>();
builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IAccessControlService, AccessControlService>();
builder.Services.AddScoped<ICatalogService, CatalogService>();
builder.Services.AddScoped<IProfileService, ProfileService>();
builder.Services.AddScoped<IProductImageService, ProductImageService>();
// Product photos are saved in wwwroot/uploads/products (swap this class to store them elsewhere)
builder.Services.AddSingleton<IFileStorage, LocalFileStorage>();

// Card payments with Stripe. Keys in user-secrets: Stripe:SecretKey, Stripe:WebhookSecret.
// Without a SecretKey the app still runs: card orders are refused, cash orders work.
builder.Services.Configure<StripeSettings>(builder.Configuration.GetSection("Stripe"));
builder.Services.AddSingleton<IStripeGateway, StripeGateway>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
// Every 5 minutes: unpaid card orders whose payment page expired are cancelled and their stock comes back
builder.Services.AddHostedService<StripePaymentSweeper>();

// Stock holds at checkout (5 minutes) and live stock news in the browser (SignalR hub at /hubs/stock)
builder.Services.AddSignalR();
builder.Services.AddScoped<IStockNotifier, StockNotifier>();
builder.Services.AddScoped<IStockHoldService, StockHoldService>();
// Every 15 seconds: expired holds are removed and the people watching those products are told, live
builder.Services.AddHostedService<StockHoldSweeper>();

// 5. Rate Limiter for public auth endpoints
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, token) =>
    {
        // Pages (/Account/...): show a friendly page instead of JSON
        if (!context.HttpContext.Request.Path.StartsWithSegments("/api"))
        {
            context.HttpContext.Response.Redirect("/Account/TooManyRequests");
            return;
        }
        context.HttpContext.Response.ContentType = "application/json";
        await context.HttpContext.Response.WriteAsJsonAsync(
            new { message = "Too many requests from this IP. Please slow down and try again shortly." },
            cancellationToken: token);
    };

    options.AddPolicy("AuthStrict", httpContext =>
    {
        var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    });
});

var app = builder.Build();

// Create roles, Admin permissions and the first admin user if they don't exist yet
using (var scope = app.Services.CreateScope())
{
    await DbSeeder.SeedAsync(scope.ServiceProvider);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error/500");   // pages: friendly "Something went wrong" (ErrorController)
    app.UseHsts();
}

// /api requests: exceptions -> ProblemDetails JSON (ApiExceptionHandler), and empty error
// responses (401, 403, 404 for unknown routes...) also get a ProblemDetails body.
// Pages keep the developer error page (Development) or /error/500 (Production).
app.UseWhen(ctx => ctx.Request.Path.StartsWithSegments("/api"), api =>
{
    api.UseExceptionHandler();
    api.UseStatusCodePages();
});

// Pages: an empty error response (404 product not found, 403...) shows the friendly page /error/{code},
// keeping the status code. The API is not concerned: it keeps its JSON answers above.
app.UseWhen(ctx => !ctx.Request.Path.StartsWithSegments("/api"), pages =>
{
    pages.UseStatusCodePagesWithReExecute("/error/{0}");
});

app.UseHttpsRedirection();

// Pages and forms use English number and date formats whatever the PC's language is,
// so a price typed as 49.90 is read correctly (a French Windows would expect 49,90).
var shopCulture = new System.Globalization.CultureInfo("en-US");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new Microsoft.AspNetCore.Localization.RequestCulture(shopCulture),
    SupportedCultures = new[] { shopCulture },
    SupportedUICultures = new[] { shopCulture }
});

app.UseRouting();

// Renews the login cookies before they expire (must run before UseAuthentication)
app.UseMiddleware<AuthCookieRefreshMiddleware>();

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// Serves files added while the app runs (uploaded product photos in wwwroot/uploads).
// MapStaticAssets below only knows the files that existed at build time.
app.UseStaticFiles();

app.MapStaticAssets();
app.MapControllers(); // Required for [Route("api/...")] controllers
app.MapHub<e_commerce.Hubs.StockHub>("/hubs/stock");   // live stock news (product page, checkout)

// Management pages: /Manage/{controller}/{action}/{id?} (Areas/Manage), protected by permissions
app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();