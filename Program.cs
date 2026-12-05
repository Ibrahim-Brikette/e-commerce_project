
    using e_commerce.Models.Data;
    using e_commerce.Models.DTOs.Auth;
    using e_commerce.Models.Entities;
    using e_commerce.Repositories;
    using e_commerce.Services;
<<<<<<< Updated upstream
=======
    using e_commerce.Services.Auth;
    using e_commerce.Services.Email;
    using Microsoft.AspNetCore.Authentication.JwtBearer;
    using Microsoft.AspNetCore.Identity;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.IdentityModel.Tokens;
    using System.Text;
    using System.Threading.RateLimiting;
>>>>>>> Stashed changes

    var builder = WebApplication.CreateBuilder(args);

    builder.Services.AddControllersWithViews();

    builder.Services.AddDbContext<AppDbContext>(options =>
        options.UseNpgsql(
            builder.Configuration.GetConnectionString("DefaultConnection")
        ));

    // 1. Must use <User, Role> to match IdentityDbContext<User, Role, Guid>  +1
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
    });

    // 3. Register Permission Policies
    builder.Services.AddAuthorization(options =>
    {
        foreach (var permission in Permissions.GetAll())
        {
            options.AddPolicy(permission, policy =>
                policy.RequireClaim(Permissions.ClaimType, permission));
        }
    });

    // 4. Register Repositories & Services +1
    builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
    builder.Services.AddScoped<IProductRepository, ProductRepository>();
    builder.Services.AddScoped<IOrderRepository, OrderRepository>();
    builder.Services.AddScoped<ICartRepository, CartRepository>();
    builder.Services.AddScoped<IWishListRepository, WishListRepository>();
<<<<<<< Updated upstream
    builder.Services.AddScoped<IProductService, ProductService>();
    builder.Services.AddScoped<IBrandService, BrandService>();
    builder.Services.AddScoped<ICategoryService, CategoryService>();
=======
    builder.Services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
    builder.Services.AddScoped<IUserActionTokenRepository, UserActionTokenRepository>();
>>>>>>> Stashed changes

    builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("EmailSettings"));
    builder.Services.AddScoped<IEmailService, SmtpEmailService>();
    builder.Services.AddScoped<ITokenService, TokenService>();
    builder.Services.AddScoped<IAuthService, AuthService>();

    // 5. Rate Limiter for public auth endpoints
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = async (context, token) =>
        {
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

    if (!app.Environment.IsDevelopment())
    {
        app.UseExceptionHandler("/Home/Error");
        app.UseHsts();
    }

    app.UseHttpsRedirection();
    app.UseRouting();

    app.UseRateLimiter();
    app.UseAuthentication();
    app.UseAuthorization();

    app.MapStaticAssets();
    app.MapControllers(); // Required for [Route("api/...")] controllers +1

    app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}")
        .WithStaticAssets();

    app.Run();


//dotnet user-secrets set "EmailSettings:SenderEmail" "your-email@gmail.com"
//dotnet user-secrets set "EmailSettings:Username" "your-email@gmail.com"
//dotnet user-secrets set "EmailSettings:Password" "YOUR_16_CHAR_APP_PASSWORD"
//"dotnet" "build",
//"dotnet" "ef",
//"migrations" "add",
//"AddEmailVerificationAndLockout" "dotnet",
//"ef" "database",
//"update"