using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Npgsql;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ParkRegistry;

internal sealed class RegistryApi : IDisposable
{
    private readonly WebApplication app;
    private readonly X509Certificate2 certificate;

    private RegistryApi(WebApplication app, X509Certificate2 certificate)
    {
        this.app = app;
        this.certificate = certificate;
    }

    public static RegistryApi Start(RegistryStore store)
    {
        var certificate = CreateCertificate();
        WebApplication? app = null;
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                Args = [], ContentRootPath = AppContext.BaseDirectory, EnvironmentName = "Production"
            });
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(server =>
                server.Listen(IPAddress.Loopback, 0, local => local.UseHttps(certificate)));
            builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
            builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
            {
                options.Cookie.Name = "park_session";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.ExpireTimeSpan = TimeSpan.FromMinutes(45);
                options.SlidingExpiration = false;
                options.Events.OnRedirectToLogin = ctx => Error(ctx.HttpContext, 401, "Войдите в программу.");
                options.Events.OnRedirectToAccessDenied = ctx => Error(ctx.HttpContext, 403, "У этой роли нет доступа к операции.");
                options.Events.OnValidatePrincipal = ctx =>
                {
                    var identity = ctx.Principal;
                    var key = identity?.FindFirstValue(ClaimTypes.NameIdentifier);
                    var role = identity?.FindFirstValue(ClaimTypes.Role);
                    var account = key is not null ? store.GetAccount(key, selectById: true) : null;
                    if (account is not { Active: true } || account.User.Role != role)
                        ctx.RejectPrincipal();
                    return Task.CompletedTask;
                };
            });
            builder.Services.AddAuthorization();
            app = builder.Build();
            app.Use(async (context, next) =>
            {
                try
                {
                    await next(context);
                }
                catch (RuleException ex)
                {
                    await Error(context, ex.Code, ex.Message);
                }
                catch (DbException ex) when (IsConflict(ex))
                {
                    var message = context.Request.Path.StartsWithSegments("/catalogs")
                        ? "Запись с такими реквизитами уже существует."
                        : context.Request.Path.Value?.EndsWith("/components", StringComparison.Ordinal) == true
                          || context.Request.Path.Value?.EndsWith("/component-replacements", StringComparison.Ordinal) == true
                            ? "Комплектующая или позиция уже занята. Обновите карточку."
                            : "Инвентарный номер уже занят.";
                    await Error(context, 409, message);
                }
                catch (DbException ex) when (IsBusy(ex))
                {
                    await Error(context, 503, "База данных занята. Повторите операцию.");
                }
                catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.InvalidPassword
                    or PostgresErrorCodes.InvalidAuthorizationSpecification or PostgresErrorCodes.InsufficientPrivilege)
                {
                    await Error(context, 503, "Проверьте имя, пароль и права пользователя PostgreSQL.");
                }
                catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InvalidCatalogName)
                {
                    await Error(context, 503, "База PostgreSQL не найдена. Проверьте её имя в postgres.json.");
                }
                catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UndefinedTable or PostgresErrorCodes.UndefinedColumn)
                {
                    await Error(context, 503, "Таблицы не найдены. Проверьте Schema в postgres.json и импортируйте park_registry.sql.");
                }
                catch (NpgsqlException ex) when (ex is not PostgresException)
                {
                    await Error(context, 503, "Не удалось подключиться к PostgreSQL. Проверьте сервер, хост и порт.");
                }
                catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
                {
                }
                catch (Exception ex) when (!context.Response.HasStarted)
                {
                    System.Diagnostics.Trace.WriteLine($"{context.TraceIdentifier} {ex.GetType().Name}");
                    await Error(context, 500, $"Операция не завершена. Код обращения: {context.TraceIdentifier}.");
                }
            });
            app.UseAuthentication();
            app.UseAuthorization();
            Map(app, store);
            app.StartAsync().GetAwaiter().GetResult();
            return new(app, certificate);
        }
        catch
        {
            app?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            certificate.Dispose();
            throw;
        }
    }

    private static void Map(WebApplication app, RegistryStore store)
    {
        var hasher = new PasswordHasher<string>();
        var dummyHash = hasher.HashPassword("DUMMY", Guid.NewGuid().ToString("N"));
        app.MapGet("/database/connection", () =>
        {
            store.CheckConnection();
            return Results.NoContent();
        }).AllowAnonymous();

        app.MapPost("/session", async (Credentials data, HttpContext ctx) =>
        {
            var login = (data.Login ?? "").Trim().ToUpperInvariant();
            if (login.Length is < 1 or > 32 || string.IsNullOrEmpty(data.Password) || data.Password.Length > 128)
                throw new RuleException(401, "Проверьте логин и пароль.");
            var account = store.GetAccount(login);
            var valid = hasher.VerifyHashedPassword(login, account?.Hash ?? dummyHash, data.Password);
            if (account is not { Active: true } || valid == PasswordVerificationResult.Failed)
                throw new RuleException(401, "Проверьте логин и пароль.");
            var user = account.User;
            var claims = new ClaimsIdentity([
                new(ClaimTypes.NameIdentifier, user.Id.ToString(CultureInfo.InvariantCulture)),
                new(ClaimTypes.Name, user.Login), new(ClaimTypes.Role, user.Role)
            ], CookieAuthenticationDefaults.AuthenticationScheme);
            await ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(claims));
            return Results.Ok(user);
        }).AllowAnonymous();
        app.MapDelete("/session", async (HttpContext ctx) =>
        {
            await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        }).AllowAnonymous();

        app.MapGet("/catalogs", () => store.ReadCatalogs()).RequireAuthorization();
        app.MapPost("/catalogs/{kind}", (string kind, CatalogInput input) => store.AddCatalog(kind, input))
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin));

        var equipment = app.MapGroup("/equipment").RequireAuthorization();
        equipment.MapGet("", (string? number, int? type, int? place, int? status, int? page) =>
            store.List(number, type, place, status, page ?? 1));
        equipment.MapGet("/{id:int}", (int id, DateTime? at) => store.Details(id, at));
        equipment.MapPost("", (EquipmentInput input, HttpContext ctx) =>
        {
            var result = store.SaveEquipment(UserId(ctx), null, input);
            return Results.Created($"/equipment/{result.Id}", result);
        }).RequireAuthorization(policy => policy.RequireRole(Roles.Admin));
        equipment.MapPut("/{id:int}", (int id, EquipmentInput input, HttpContext ctx) =>
            store.SaveEquipment(UserId(ctx), id, input)).RequireAuthorization(policy => policy.RequireRole(Roles.Admin));

        equipment.MapPost("/{id:int}/component-replacements", (int id, ComponentInput input, HttpContext ctx) =>
            store.Replace(id, UserId(ctx), input)).RequireAuthorization(policy => policy.RequireRole(Roles.Engineer));
        equipment.MapPost("/{id:int}/components", (int id, ComponentInput input, HttpContext ctx) =>
            store.ChangeComponents(id, UserId(ctx), input, "installed")).RequireAuthorization(policy => policy.RequireRole(Roles.Engineer));
        equipment.MapPost("/{id:int}/component-removals", (int id, ComponentInput input, HttpContext ctx) =>
            store.ChangeComponents(id, UserId(ctx), input, "removed")).RequireAuthorization(policy => policy.RequireRole(Roles.Engineer));
        equipment.MapPost("/{id:int}/maintenance", (int id, ComponentInput input, HttpContext ctx) =>
            store.ChangeComponents(id, UserId(ctx), input, "maintenance")).RequireAuthorization(policy => policy.RequireRole(Roles.Engineer));
        app.MapGet("/components/available", () => store.AvailableComponents())
            .RequireAuthorization(policy => policy.RequireRole(Roles.Engineer));
        app.MapGet("/reports/equipment-summary", (int? place) => store.GetSummary(place))
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin, Roles.Manager));
    }

    public RegistryClient CreateClient()
    {
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        var pin = certificate.GetCertHash(HashAlgorithmName.SHA256);
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            CookieContainer = new CookieContainer(),
            ServerCertificateCustomValidationCallback = (request, received, _, _) =>
                request.RequestUri is { IsLoopback: true }
                && received is not null && received.NotBefore <= DateTime.Now && received.NotAfter >= DateTime.Now
                && CryptographicOperations.FixedTimeEquals(pin, received.GetCertHash(HashAlgorithmName.SHA256))
        };
        return new RegistryClient(new HttpClient(handler) { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(15) });
    }

    private static X509Certificate2 CreateCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=ParkRegistry Loopback", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(san.Build());
        var purposes = new OidCollection { new("1.3.6.1.5.5.7.3.1") };
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(purposes, critical: true));
        var now = DateTimeOffset.UtcNow;
        using var generated = request.CreateSelfSigned(now.AddMinutes(-5), now.AddDays(7));
        // Schannel needs a user key container. The import does not add a trusted root.
        return new X509Certificate2(generated.Export(X509ContentType.Pfx), (string?)null, X509KeyStorageFlags.UserKeySet);
    }

    private static int UserId(HttpContext ctx) => int.Parse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier)!, CultureInfo.InvariantCulture);

    private static bool IsConflict(DbException ex) => ex is SqliteException { SqliteExtendedErrorCode: 1555 or 2067 }
        or PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static bool IsBusy(DbException ex) => ex is SqliteException { SqliteErrorCode: 5 or 6 }
        or PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure
            or PostgresErrorCodes.LockNotAvailable };

    private static Task Error(HttpContext ctx, int status, string message)
    {
        ctx.Response.StatusCode = status;
        return ctx.Response.WriteAsJsonAsync(new ApiProblem(message));
    }

    public void Dispose()
    {
        app.DisposeAsync().AsTask().GetAwaiter().GetResult();
        certificate.Dispose();
    }
}
