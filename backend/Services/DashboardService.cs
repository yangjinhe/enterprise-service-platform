using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Entities;
using EnterpriseServicePlatform.Domain.Enums;
using EnterpriseServicePlatform.DTOs;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Services;

/// <summary>工作台聚合服务：基于业务单据、API 日志、操作日志与服务节点表实时计算 KPI 与趋势。</summary>
public class DashboardService
{
    private readonly AppDbContext _db;
    private readonly IDataScopeService _dataScope;

    public DashboardService(AppDbContext db, IDataScopeService dataScope)
    {
        _db = db;
        _dataScope = dataScope;
    }

    /// <summary>计算工作台顶部 4 项 KPI、待审核数量与节点健康摘要；业务单据指标按当前账号数据范围过滤。</summary>
    public async Task<DashboardOverviewDto> GetOverviewAsync()
    {
        var scope = await _dataScope.GetCurrentAsync();
        var now = DateTime.Now;
        var today = now.Date;
        var tomorrow = today.AddDays(1);
        var yesterday = today.AddDays(-1);
        var trendStart = today.AddDays(-6);

        var docsQuery = ApplyDocumentScope(_db.BizDocuments.AsNoTracking(), scope);
        var todayDocCount = await docsQuery.CountAsync(d => d.CreatedAt >= today && d.CreatedAt < tomorrow);
        var yesterdayDocCount = await docsQuery.CountAsync(d => d.CreatedAt >= yesterday && d.CreatedAt < today);
        var docChange = yesterdayDocCount == 0
            ? (todayDocCount > 0 ? 100m : 0m)
            : Math.Round((todayDocCount - yesterdayDocCount) * 100m / yesterdayDocCount, 1);

        // 最近 7 天的 API 日志一次性取出时间与耗时，在内存中同时得到每日调用量、平均耗时与 P95，避免多次扫描大表。
        var recentApi = await _db.OpsApiLogs.AsNoTracking()
            .Where(l => l.CreatedAt >= trendStart && l.CreatedAt < tomorrow)
            .Select(l => new { l.CreatedAt, l.ElapsedMs })
            .ToListAsync();
        var docTrend = new List<int>();
        var apiTrend = new List<int>();
        var avgTrend = new List<decimal>();
        for (var i = 0; i < 7; i++)
        {
            var day = trendStart.AddDays(i);
            docTrend.Add(await docsQuery.CountAsync(d => d.CreatedAt >= day && d.CreatedAt < day.AddDays(1)));
            var dayLogs = recentApi.Where(l => l.CreatedAt >= day && l.CreatedAt < day.AddDays(1)).ToList();
            apiTrend.Add(dayLogs.Count);
            avgTrend.Add(dayLogs.Count == 0 ? 0m : Math.Round((decimal)dayLogs.Average(l => l.ElapsedMs), 1));
        }

        var totalRequests = await _db.OpsApiLogs.LongCountAsync();
        var successRequests = await _db.OpsApiLogs.LongCountAsync(l => l.StatusCode >= 200 && l.StatusCode < 400);
        var successRate = totalRequests == 0 ? 100m : Math.Round(successRequests * 100m / totalRequests, 2);
        var allElapsed = await _db.OpsApiLogs.AsNoTracking().Select(l => l.ElapsedMs).ToListAsync();
        var avgElapsed = allElapsed.Count == 0 ? 0m : Math.Round((decimal)allElapsed.Average(), 1);
        var p95 = Percentile(allElapsed, 0.95);

        var activeWindowStart = now.AddHours(-24);
        var opUserIds = await _db.SysOperationLogs.AsNoTracking()
            .Where(l => l.CreatedAt >= activeWindowStart && l.UserId != null)
            .Select(l => l.UserId!.Value)
            .Distinct()
            .ToListAsync();
        var loginUserIds = await _db.SysUsers.AsNoTracking()
            .Where(u => u.LastLoginAt >= activeWindowStart)
            .Select(u => u.Id)
            .ToListAsync();
        var activeUsers = opUserIds.Union(loginUserIds).Distinct().Count();

        // 历史峰值与近 7 日活跃趋势：按天统计操作日志中的去重用户，并补上当天登录过的用户。
        var historyStart = today.AddDays(-29);
        var historyOps = await _db.SysOperationLogs.AsNoTracking()
            .Where(l => l.CreatedAt >= historyStart && l.UserId != null)
            .Select(l => new { l.CreatedAt, UserId = l.UserId!.Value })
            .ToListAsync();
        var loginHistory = await _db.SysUsers.AsNoTracking()
            .Where(u => u.LastLoginAt != null && u.LastLoginAt >= historyStart)
            .Select(u => new { LastLoginAt = u.LastLoginAt!.Value, u.Id })
            .ToListAsync();
        var activeUserTrend = new List<int>();
        var peak = activeUsers;
        for (var day = historyStart; day <= today; day = day.AddDays(1))
        {
            var dayEnd = day.AddDays(1);
            var ids = historyOps.Where(x => x.CreatedAt >= day && x.CreatedAt < dayEnd).Select(x => x.UserId)
                .Concat(loginHistory.Where(x => x.LastLoginAt >= day && x.LastLoginAt < dayEnd).Select(x => x.Id))
                .Distinct()
                .Count();
            if (day >= trendStart) activeUserTrend.Add(ids);
            if (ids > peak) peak = ids;
        }

        var pendingAuditCount = await docsQuery.CountAsync(d => d.Status == DocumentStatus.PENDING_AUDIT);
        var totalNodes = await _db.OpsServiceNodes.CountAsync();
        var healthyNodes = await _db.OpsServiceNodes.CountAsync(n => n.Status == NodeHealthStatus.HEALTHY);

        return new DashboardOverviewDto
        {
            TodayDocCount = todayDocCount,
            YesterdayDocCount = yesterdayDocCount,
            DocChangePercent = docChange,
            DocTrend = docTrend,
            ApiTotalRequests = totalRequests,
            ApiSuccessRate = successRate,
            ApiTrend = apiTrend,
            ActiveUsers = activeUsers,
            PeakActiveUsers = Math.Max(peak, activeUsers),
            ActiveUserTrend = activeUserTrend,
            AvgElapsedMs = avgElapsed,
            P95ElapsedMs = p95,
            AvgElapsedTrend = avgTrend,
            PendingAuditCount = pendingAuditCount,
            HealthyNodes = healthyNodes,
            TotalNodes = totalNodes,
            GeneratedAt = now
        };
    }

    /// <summary>按天聚合近 N 天的业务单据量与 API 调用量，缺失日期补零；单据量按数据范围过滤。</summary>
    public async Task<List<TrendPointDto>> GetTrendsAsync(int days)
    {
        var scope = await _dataScope.GetCurrentAsync();
        days = Math.Clamp(days, 7, 30);
        var today = DateTime.Today;
        var start = today.AddDays(-(days - 1));
        var end = today.AddDays(1);

        var docDates = await ApplyDocumentScope(_db.BizDocuments.AsNoTracking(), scope)
            .Where(d => d.CreatedAt >= start && d.CreatedAt < end)
            .Select(d => d.CreatedAt)
            .ToListAsync();
        var apiDates = await _db.OpsApiLogs.AsNoTracking()
            .Where(l => l.CreatedAt >= start && l.CreatedAt < end)
            .Select(l => l.CreatedAt)
            .ToListAsync();

        var result = new List<TrendPointDto>(days);
        for (var i = 0; i < days; i++)
        {
            var day = start.AddDays(i);
            var dayEnd = day.AddDays(1);
            result.Add(new TrendPointDto
            {
                Date = day.ToString("yyyy-MM-dd"),
                Label = day.ToString("MM-dd"),
                DocCount = docDates.Count(t => t >= day && t < dayEnd),
                ApiCount = apiDates.Count(t => t >= day && t < dayEnd)
            });
        }
        return result;
    }

    /// <summary>读取服务节点列表，供工作台右侧状态面板展示。</summary>
    public async Task<List<ServiceNodeDto>> GetNodesAsync()
    {
        var nodes = await _db.OpsServiceNodes.AsNoTracking().OrderBy(n => n.Id).ToListAsync();
        return nodes.Select(NodeHealthService.ToDto).ToList();
    }

    /// <summary>按当前账号数据范围过滤业务单据。</summary>
    private IQueryable<BizDocument> ApplyDocumentScope(IQueryable<BizDocument> source, DataScopeContext scope)
    {
        if (scope.IsAll) return source;
        var allowedDeptIds = scope.AllowedDeptIdList();
        if (scope.IsSelfOnly)
        {
            return source.Where(d => d.ApplicantId == scope.UserId
                                     || (d.RefOrderId != null && _db.BizOrders.Any(o => o.Id == d.RefOrderId.Value && o.OwnerId == scope.UserId)));
        }
        return source.Where(d => d.ApplicantId == scope.UserId
                                 || (d.ApplicantDeptId != null && allowedDeptIds.Contains(d.ApplicantDeptId.Value))
                                 || (d.RefOrderId != null && _db.BizOrders.Any(o => o.Id == d.RefOrderId.Value
                                     && (o.OwnerId == scope.UserId || (o.OwnerDeptId != null && allowedDeptIds.Contains(o.OwnerDeptId.Value))))));
    }

    /// <summary>用最近邻法计算百分位值，空集合返回 0。</summary>
    private static int Percentile(List<int> values, double percentile)
    {
        if (values.Count == 0) return 0;
        values.Sort();
        var rank = (int)Math.Ceiling(percentile * values.Count) - 1;
        return values[Math.Clamp(rank, 0, values.Count - 1)];
    }
}
