using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using AshPro.Api.Constants;
using AshPro.Api.Data;
using AshPro.Api.Infrastructure;
using AshPro.Api.Options;
using AshPro.Api.Services.Admin;
using AshPro.Api.Services.Auth;
using AshPro.Api.Services.Clients;
using AshPro.Api.Services.Common;
using AshPro.Api.Services.Crew;
using AshPro.Api.Services.Finance;
using AshPro.Api.Services.Fleet;
using AshPro.Api.Services.Operations;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace AshPro.Api.Extensions
{
    /// <summary>Composition root helpers keeping Program.cs declarative.</summary>
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddAppOptions(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddOptions<JwtOptions>().Bind(configuration.GetSection(JwtOptions.SectionName))
                .ValidateDataAnnotations()
                .Validate(o => Encoding.UTF8.GetByteCount(o.Key) >= JwtOptions.MinimumKeyBytes,
                    $"Jwt:Key must be at least {JwtOptions.MinimumKeyBytes} bytes (set it with user secrets or the Jwt__Key environment variable).")
                .ValidateOnStart();
            services.AddOptions<AuthCookieOptions>().Bind(configuration.GetSection(AuthCookieOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
            services.AddOptions<RateLimitingOptions>().Bind(configuration.GetSection(RateLimitingOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
            services.Configure<SmtpOptions>(configuration.GetSection(SmtpOptions.SectionName));
            services.Configure<CorsOptions>(configuration.GetSection(CorsOptions.SectionName));
            services.Configure<ForwardedHeadersOptions>(options =>
            {
                // Only the hop added by the platform proxy is trusted; client-supplied entries further left are ignored.
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                options.ForwardLimit = 1;
                options.KnownIPNetworks.Clear(); // the platform proxy IP is not fixed
                options.KnownProxies.Clear();
            });
            return services;
        }

        /// <summary>Supabase PostgreSQL is the only data store; the schema is owned by backend/database/schema.sql.</summary>
        public static IServiceCollection AddAppDatabase(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
        {
            var configured = configuration.GetConnectionString("Supabase");
            if (string.IsNullOrWhiteSpace(configured))
            {
                throw new InvalidOperationException(
                    "ConnectionStrings:Supabase is not configured. Set it in appsettings.{Environment}.json, 'dotnet user-secrets' or the ConnectionStrings__Supabase environment variable.");
            }

            // The committed connection string carries no password; it is supplied separately as a secret
            // (Database__Password on the host), so it is never stored in source control.
            var builder = new NpgsqlConnectionStringBuilder(configured);
            var password = configuration[DatabaseOptions.PasswordKey];
            if (!string.IsNullOrEmpty(password))
            {
                builder.Password = password;
            }
            if (!environment.IsDevelopment() && string.IsNullOrEmpty(builder.Password))
            {
                throw new InvalidOperationException(
                    $"The database password is missing. Set the {DatabaseOptions.PasswordEnvironmentVariable} environment variable.");
            }
            var connectionString = builder.ConnectionString;

            services.AddScoped<AuditStampInterceptor>();
            services.AddDbContext<AppDbContext>((sp, options) => options
                .UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure(3))
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(sp.GetRequiredService<AuditStampInterceptor>()));
            services.AddHealthChecks().AddDbContextCheck<AppDbContext>("supabase");
            return services;
        }

        public static IServiceCollection AddAppServices(this IServiceCollection services)
        {
            services.AddHttpContextAccessor();
            services.AddMemoryCache();

            // Infrastructure
            services.AddScoped<IUserContext, HttpUserContext>();
            services.AddScoped<IAuditTrail, AuditTrail>();
            services.AddScoped<ILookupValidator, LookupValidator>();
            services.AddSingleton<IAppSettingsProvider, AppSettingsProvider>();
            services.AddSingleton<IPermissionCatalog, PermissionCatalog>();
            services.AddSingleton<IJwtTokenIssuer, JwtTokenIssuer>();
            services.AddSingleton<IEmailSender, SmtpEmailSender>();
            services.AddScoped<IMoneyTransactionService, MoneyTransactionService>();

            // Modules
            services.AddScoped<IAuthService, AuthService>();
            services.AddScoped<IUserService, UserService>();
            services.AddScoped<IAuditLogService, AuditLogService>();
            services.AddScoped<ISettingsService, SettingsService>();
            services.AddScoped<IReferenceDataService, ReferenceDataService>();
            services.AddScoped<IVehicleService, VehicleService>();
            services.AddScoped<IRentalContractService, RentalContractService>();
            services.AddScoped<IVehicleDocumentService, VehicleDocumentService>();
            services.AddScoped<IMaintenanceRecordService, MaintenanceRecordService>();
            services.AddScoped<IDriverService, DriverService>();
            services.AddScoped<IAttendanceService, AttendanceService>();
            services.AddScoped<IDriverAdvanceService, DriverAdvanceService>();
            services.AddScoped<ICustomerService, CustomerService>();
            services.AddScoped<ICustomerReceiptService, CustomerReceiptService>();
            services.AddScoped<ISiteService, SiteService>();
            services.AddScoped<ITripService, TripService>();
            services.AddScoped<IFuelPurchaseService, FuelPurchaseService>();
            services.AddScoped<IExpenseService, ExpenseService>();
            services.AddScoped<ILedgerService, LedgerService>();
            services.AddScoped<IReportService, ReportService>();
            services.AddScoped<IDashboardService, DashboardService>();
            return services;
        }

        /// <summary>
        /// JWT bearer read from the HttpOnly session cookie. Each request re-checks the account is active, so
        /// deactivation takes effect immediately. Authorization is permission-based (role_permission table).
        /// </summary>
        public static IServiceCollection AddAppSecurity(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
        {
            var jwt = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
            var cookieName = configuration.GetSection(AuthCookieOptions.SectionName).Get<AuthCookieOptions>()?.Name;

            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
            {
                options.RequireHttpsMetadata = !environment.IsDevelopment();
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30)
                };
                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        if (cookieName != null && context.Request.Cookies.TryGetValue(cookieName, out var token) && !string.IsNullOrWhiteSpace(token))
                        {
                            context.Token = token;
                        }
                        return Task.CompletedTask;
                    },
                    OnTokenValidated = async context =>
                    {
                        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                        var active = Guid.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
                            && await db.Set<Domain.AppUser>().AsNoTracking().AnyAsync(u => u.UserId == userId && u.IsActive);
                        if (!active) context.Fail("Account is inactive or no longer exists.");
                    }
                };
            });

            services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
            services.AddSingleton<IAuthorizationHandler, PermissionHandler>();
            services.AddAuthorizationBuilder()
                .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
            return services;
        }

        public static IServiceCollection AddAppCors(this IServiceCollection services, IConfiguration configuration)
        {
            var origins = configuration.GetSection(CorsOptions.SectionName).Get<CorsOptions>()?.AllowedOrigins ?? [];
            services.AddCors(options => options.AddPolicy(SecurityConstants.CorsPolicy, policy =>
            {
                if (origins.Length == 0) return; // fail closed: no cross-origin access unless origins are configured
                policy.WithOrigins(origins)
                    .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
                    .WithHeaders("Content-Type", SecurityConstants.CsrfHeaderName)
                    .AllowCredentials()
                    .SetPreflightMaxAge(TimeSpan.FromMinutes(10));
            }));
            return services;
        }

        public static IServiceCollection AddAppRateLimiting(this IServiceCollection services, IConfiguration configuration)
        {
            var limits = configuration.GetSection(RateLimitingOptions.SectionName).Get<RateLimitingOptions>() ?? new RateLimitingOptions();

            static string ClientKey(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            static FixedWindowRateLimiterOptions PerMinute(int permits) => new() { PermitLimit = permits, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 };

            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    RateLimitPartition.GetFixedWindowLimiter(ClientKey(context), _ => PerMinute(limits.GlobalPermitsPerMinute)));
                options.AddPolicy(SecurityConstants.AuthRateLimitPolicy, context =>
                    RateLimitPartition.GetFixedWindowLimiter(ClientKey(context), _ => PerMinute(limits.AuthPermitsPerMinute)));
                options.OnRejected = async (context, token) =>
                {
                    const string message = "Too many requests. Please wait a minute and try again.";
                    context.HttpContext.Response.Headers.RetryAfter = "60";
                    await context.HttpContext.Response.WriteAsJsonAsync(new ProblemDetails
                    {
                        Status = StatusCodes.Status429TooManyRequests,
                        Title = "TOO_MANY_REQUESTS",
                        Detail = message,
                        Extensions = { ["code"] = "TOO_MANY_REQUESTS", ["message"] = message }
                    }, token);
                };
            });
            return services;
        }
    }
}
