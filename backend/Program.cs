using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Enums;
using EnterpriseServicePlatform.DTOs;
using EnterpriseServicePlatform.Middleware;
using EnterpriseServicePlatform.Services;
using EnterpriseServicePlatform.Services.Jobs;
using EnterpriseServicePlatform.Services.Sync;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// ---------- 数据库：兼容 MySQL 5.7/8.0，显式指定服务端版本以生成正确的 SQL ----------
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("缺少 ConnectionStrings:DefaultConnection 配置");
var versionText = builder.Configuration["Database:ServerVersion"] ?? "5.7.44";
var serverVersion = new MySqlServerVersion(Version.Parse(versionText));
// 开启重试执行策略会禁止业务层显式事务（结算单/审批流依赖事务保证原子性），因此这里保持默认执行策略。
builder.Services.AddDbContextFactory<AppDbContext>(options => options.UseMySql(connectionString, serverVersion));
// 控制器与服务使用作用域上下文，中间件/后台任务使用工厂创建独立上下文，二者物理隔离。
builder.Services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext());

// ---------- 基础设施与业务服务 ----------
builder.Services.AddMemoryCache();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<CacheMetrics>();
builder.Services.AddSingleton<ProcessMetricsCollector>();
builder.Services.AddSingleton<BusinessNoService>();
builder.Services.AddSingleton<ApiLogQueue>();
builder.Services.AddSingleton<NodeHealthService>();
builder.Services.AddScoped<IPermissionService, PermissionService>();
builder.Services.AddScoped<IDataScopeService, DataScopeService>();
builder.Services.AddScoped<DocumentService>();
builder.Services.AddScoped<CustomerService>();
builder.Services.AddScoped<SettlementService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<LeadService>();
builder.Services.AddScoped<OpportunityService>();
builder.Services.AddScoped<PerformanceService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<AnalyticsService>();
builder.Services.AddScoped<ISyncTaskHandler, SyncOrderSettlementHandler>();
builder.Services.AddScoped<ISyncTaskHandler, SyncCustomerStatsHandler>();
builder.Services.AddScoped<ISyncTaskHandler, SyncArchiveLogsHandler>();
builder.Services.AddScoped<SyncTaskService>();
builder.Services.AddScoped<IJobHandler, NodeHealthCheckHandler>();
builder.Services.AddScoped<IJobHandler, OrderTimeoutCheckHandler>();
builder.Services.AddScoped<IJobHandler, ApiLogCleanupHandler>();
builder.Services.AddScoped<JobExecutionService>();
builder.Services.AddScoped<OperationAuditFilter>();
builder.Services.AddHostedService<ApiLogWriterService>();
builder.Services.AddHostedService<JobSchedulerService>();

// ---------- JWT 认证 ----------
var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtKey = jwtSection["Key"] ?? throw new InvalidOperationException("缺少 Jwt:Key 配置");
if (Encoding.UTF8.GetByteCount(jwtKey) < 32)
{
    throw new InvalidOperationException("Jwt:Key 长度至少需要 32 字节，请通过环境变量 Jwt__Key 配置安全密钥");
}
// 生产环境禁止沿用仓库内置占位密钥，防止公开仓库中的默认密钥被用于伪造 Token。
if (!builder.Environment.IsDevelopment() && jwtKey.StartsWith("CHANGE_ME", StringComparison.Ordinal))
{
    throw new InvalidOperationException("生产环境必须通过环境变量 Jwt__Key 配置独立的 JWT 签名密钥");
}
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtSection["Issuer"],
            ValidateAudience = true,
            ValidAudience = jwtSection["Audience"],
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
        options.Events = new JwtBearerEvents
        {
            // 已签发 Token 每次请求都校验账号与角色是否仍处于启用状态，禁用后立即失效。
            OnTokenValidated = async context =>
            {
                var idText = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                if (!int.TryParse(idText, out var userId) || userId <= 0)
                {
                    context.Fail("登录状态无效");
                    return;
                }
                var factory = context.HttpContext.RequestServices.GetRequiredService<IDbContextFactory<AppDbContext>>();
                await using var db = await factory.CreateDbContextAsync();
                var active = await db.SysUsers.AsNoTracking()
                    .Where(u => u.Id == userId && u.Status == 1)
                    .Join(db.SysRoles.AsNoTracking().Where(r => r.Status == 1), u => u.RoleId, r => r.Id, (u, r) => r.Code)
                    .AnyAsync();
                if (!active) context.Fail("账号或所属角色已被禁用");
            },
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json; charset=utf-8";
                await context.Response.WriteAsync(JsonSerializer.Serialize(ApiResponse.Fail(401, "未登录或登录状态已过期，请重新登录"), JsonOptions));
            },
            OnForbidden = async context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json; charset=utf-8";
                await context.Response.WriteAsync(JsonSerializer.Serialize(ApiResponse.Fail(403, "无权限执行此操作"), JsonOptions));
            }
        };
    });
builder.Services.AddAuthorization(options =>
{
    // 全局回退策略要求登录，公开接口（登录、健康检查）需显式标注 [AllowAnonymous]。
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});

// ---------- CORS（开发环境 Vite 直连时使用；生产环境由同一后端托管前端静态资源） ----------
var corsOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? Array.Empty<string>();
if (corsOrigins.Length == 0) corsOrigins = new[] { "http://localhost:5173", "http://127.0.0.1:5173" };
builder.Services.AddCors(options => options.AddPolicy("Frontend", policy =>
    policy.WithOrigins(corsOrigins).AllowAnyHeader().AllowAnyMethod()));

// ---------- MVC、统一模型校验错误与 Swagger ----------
builder.Services.AddControllers(options => options.Filters.AddService<OperationAuditFilter>())
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var message = context.ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage)
            .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "请求参数校验失败";
        return new OkObjectResult(ApiResponse.Fail(400, message));
    };
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "企业级综合业务服务管理平台 API",
        Version = "v1",
        Description = "业务单据审批、客户订单、数据分析、API 监控、节点巡检、任务调度与 RBAC 系统管理接口"
    });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "JWT Bearer 认证，格式：Bearer {token}",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

// ---------- 启动时自动迁移、初始化种子数据并刷新真实节点指标 ----------
using (var scope = app.Services.CreateScope())
{
    var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
    await using var db = await factory.CreateDbContextAsync();
    await db.Database.MigrateAsync();
    await new DbSeeder(db).SeedAsync();
    var nodeHealth = scope.ServiceProvider.GetRequiredService<NodeHealthService>();
    await nodeHealth.CheckAllAsync();
}

// ---------- 中间件管线 ----------
app.UseMiddleware<GlobalExceptionMiddleware>();
app.UseMiddleware<RequestBodyBufferingMiddleware>();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseRouting();
app.UseCors("Frontend");

// 生产环境由后端托管前端构建产物（发布时把 frontend/dist 复制到 backend/wwwroot）。
// 静态文件必须在认证/授权中间件之前，否则 JS/CSS/图标等匿名资源会被回退授权策略拦截为 401。
var webRoot = app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot");
if (File.Exists(Path.Combine(webRoot, "index.html")))
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
}

app.UseAuthentication();
app.UseMiddleware<ApiMetricsMiddleware>();
app.UseAuthorization();

app.MapGet("/api/health", (IConfiguration config) => ApiResponse.Ok(new
{
    status = "ok",
    service = "EnterpriseServicePlatform",
    version = "1.1.0",
    database = $"MySQL {versionText}",
    serverTime = DateTime.Now
})).AllowAnonymous();

app.MapControllers();
app.MapFallback(async context =>
{
    // 未匹配到任何 API 的 /api/** 请求返回统一 JSON 404，而不是回退到前端 index.html。
    if (context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/swagger"))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsync(JsonSerializer.Serialize(ApiResponse.Fail(404, "接口不存在"), JsonOptions));
        return;
    }
    var index = Path.Combine(webRoot, "index.html");
    if (File.Exists(index))
    {
        context.Response.ContentType = "text/html; charset=utf-8";
        await context.Response.SendFileAsync(index);
    }
    else
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        await context.Response.WriteAsync("Frontend has not been built. Run npm run build in frontend/ first.");
    }
}).AllowAnonymous();

await app.RunAsync();

/// <summary>统一响应 JSON 序列化配置，供 JWT 认证事件与全局异常处理复用。</summary>
public partial class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
}
