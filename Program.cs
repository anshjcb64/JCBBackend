using AshPro.Api.Constants;
using AshPro.Api.Extensions;
using AshPro.Api.Middleware;
using AshPro.Api.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAppOptions(builder.Configuration);
builder.Services.AddAppDatabase(builder.Configuration, builder.Environment);
builder.Services.AddAppServices();
builder.Services.AddAppSecurity(builder.Configuration, builder.Environment);
builder.Services.AddAppCors(builder.Configuration);
builder.Services.AddAppRateLimiting(builder.Configuration);

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddControllers();
builder.Services.AddOpenApi();

var app = builder.Build();

// Must run first so rate limiting, HTTPS redirection and HSTS see the real client IP and scheme.
var proxy = app.Configuration.GetSection(ProxyOptions.SectionName).Get<ProxyOptions>() ?? new ProxyOptions();
if (proxy.TrustForwardedHeaders)
{
    app.UseForwardedHeaders();
}


app.UseExceptionHandler();
app.UseMiddleware<SecurityHeadersMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}
else
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseCors(SecurityConstants.CorsPolicy);
app.UseRateLimiter();
app.UseMiddleware<CsrfHeaderMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health").AllowAnonymous();
app.MapControllers();

app.Run();
