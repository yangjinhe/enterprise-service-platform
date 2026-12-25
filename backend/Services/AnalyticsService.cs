using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Entities;
using EnterpriseServicePlatform.Domain.Enums;
using EnterpriseServicePlatform.DTOs;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Services;

/// <summary>业务数据分析服务：按时间维度输出业务类型分布、订单金额/单据量趋势、Top 5 客户成交额与审核效率；聚合结果按当前账号数据范围过滤。</summary>
public class AnalyticsService
{
    private readonly AppDbContext _db;
    private readonly IDataScopeService _dataScope;

    public AnalyticsService(AppDbContext db, IDataScopeService dataScope)
    {
        _db = db;
        _dataScope = dataScope;
    }

    /// <summary>聚合近 days 天（默认 14，限制 1-90）的分析数据；分组统计尽量下推为 SQL GROUP BY。</summary>
    public async Task<AnalyticsSummaryDto> GetSummaryAsync(int days)
    {
        var scope = await _dataScope.GetCurrentAsync();
        days = Math.Clamp(days, 1, 90);
        var today = DateTime.Today;
        var start = today.AddDays(-(days - 1));
        var end = today.AddDays(1);

        // 1. 业务类型分布
        var scopedDocs = ApplyDocumentScope(_db.BizDocuments.AsNoTracking(), scope);
        var typeDistribution = await scopedDocs
            .Where(d => d.CreatedAt >= start && d.CreatedAt < end)
            .GroupBy(d => d.BusinessType)
            .Select(g => new TypeDistributionItemDto
            {
                Type = g.Key,
                Count = g.Count(),
                Amount = g.Sum(d => d.Amount ?? 0m)
            })
            .ToListAsync();
        typeDistribution = typeDistribution.OrderBy(t => t.Type).ToList();

        var totalDocumentCount = typeDistribution.Sum(t => t.Count);
        var pendingAuditCount = await scopedDocs
            .CountAsync(d => d.CreatedAt >= start && d.CreatedAt < end && d.Status == DocumentStatus.PENDING_AUDIT);
        var completedDocumentCount = await scopedDocs
            .CountAsync(d => d.CreatedAt >= start && d.CreatedAt < end && d.Status == DocumentStatus.COMPLETED);

        // 2. 订单金额与单据量趋势（订单金额排除已取消订单）
        var scopedOrders = ApplyOrderScope(_db.BizOrders.AsNoTracking(), scope);
        var docByDay = await scopedDocs
            .Where(d => d.CreatedAt >= start && d.CreatedAt < end)
            .GroupBy(d => d.CreatedAt.Date)
            .Select(g => new { Day = g.Key, Count = g.Count() })
            .ToListAsync();
        var orderByDay = await scopedOrders
            .Where(o => o.CreatedAt >= start && o.CreatedAt < end && o.Status != OrderStatus.CANCELLED)
            .GroupBy(o => o.CreatedAt.Date)
            .Select(g => new { Day = g.Key, Count = g.Count(), Amount = g.Sum(o => o.Amount) })
            .ToListAsync();
        var trend = new List<AnalyticsTrendPointDto>(days);
        for (var i = 0; i < days; i++)
        {
            var day = start.AddDays(i);
            var docPoint = docByDay.FirstOrDefault(x => x.Day == day);
            var orderPoint = orderByDay.FirstOrDefault(x => x.Day == day);
            trend.Add(new AnalyticsTrendPointDto
            {
                Date = day.ToString("yyyy-MM-dd"),
                Label = day.ToString("MM-dd"),
                OrderAmount = orderPoint?.Amount ?? 0m,
                OrderCount = orderPoint?.Count ?? 0,
                DocumentCount = docPoint?.Count ?? 0
            });
        }

        var totalOrderAmount = await scopedOrders
            .Where(o => o.CreatedAt >= start && o.CreatedAt < end && o.Status != OrderStatus.CANCELLED)
            .SumAsync(o => (decimal?)o.Amount) ?? 0m;

        // 3. Top 5 客户成交额（按已完成订单聚合）
        var topRaw = await scopedOrders
            .Where(o => o.CreatedAt >= start && o.CreatedAt < end && o.Status == OrderStatus.COMPLETED)
            .GroupBy(o => new { o.CustomerId, CustomerName = o.Customer!.Name })
            .Select(g => new
            {
                g.Key.CustomerId,
                g.Key.CustomerName,
                OrderCount = g.Count(),
                Amount = g.Sum(o => o.Amount)
            })
            .OrderByDescending(x => x.Amount)
            .Take(5)
            .ToListAsync();
        var topCustomers = topRaw.Select(x => new TopCustomerDto
        {
            CustomerId = x.CustomerId,
            CustomerName = x.CustomerName,
            OrderCount = x.OrderCount,
            Amount = x.Amount
        }).ToList();

        // 4. 审核通过率与平均处理耗时：审核动作按时间窗口统计，处理耗时按窗口内办结单据的提交到办结间隔计算。
        var scopedDocIds = scopedDocs.Select(d => d.Id);
        var auditCounts = await _db.BizDocumentAudits.AsNoTracking()
            .Where(a => scopedDocIds.Contains(a.DocumentId) && a.CreatedAt >= start && a.CreatedAt < end
                        && (a.Action == DocumentAction.APPROVE || a.Action == DocumentAction.REJECT))
            .GroupBy(a => a.Action)
            .Select(g => new { Action = g.Key, Count = g.Count() })
            .ToListAsync();
        var approvedCount = auditCounts.FirstOrDefault(x => x.Action == DocumentAction.APPROVE)?.Count ?? 0;
        var rejectedCount = auditCounts.FirstOrDefault(x => x.Action == DocumentAction.REJECT)?.Count ?? 0;
        var approvalRate = approvedCount + rejectedCount == 0
            ? 0m
            : Math.Round(approvedCount * 100m / (approvedCount + rejectedCount), 2);

        var completedTimes = await scopedDocs
            .Where(d => d.Status == DocumentStatus.COMPLETED && d.SubmittedAt != null
                        && d.UpdatedAt >= start && d.UpdatedAt < end)
            .Select(d => new { SubmittedAt = d.SubmittedAt!.Value, d.UpdatedAt })
            .ToListAsync();
        var avgHours = completedTimes.Count == 0
            ? 0m
            : Math.Round((decimal)completedTimes.Average(t => Math.Max(0, (t.UpdatedAt - t.SubmittedAt).TotalHours)), 2);

        return new AnalyticsSummaryDto
        {
            Days = days,
            StartDate = start.ToString("yyyy-MM-dd"),
            EndDate = today.ToString("yyyy-MM-dd"),
            TotalDocumentCount = totalDocumentCount,
            TotalOrderAmount = totalOrderAmount,
            PendingAuditCount = pendingAuditCount,
            CompletedDocumentCount = completedDocumentCount,
            ApprovedCount = approvedCount,
            RejectedCount = rejectedCount,
            ApprovalRate = approvalRate,
            AvgProcessHours = avgHours,
            TypeDistribution = typeDistribution,
            Trend = trend,
            TopCustomers = topCustomers
        };
    }

    /// <summary>按当前账号数据范围过滤单据；由订单生成的结算单同时按订单归属判断。</summary>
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

    /// <summary>按当前账号数据范围过滤订单。</summary>
    private static IQueryable<BizOrder> ApplyOrderScope(IQueryable<BizOrder> source, DataScopeContext scope)
    {
        if (scope.IsAll) return source;
        var allowedDeptIds = scope.AllowedDeptIdList();
        return scope.IsSelfOnly
            ? source.Where(o => o.OwnerId == scope.UserId)
            : source.Where(o => o.OwnerId == scope.UserId || (o.OwnerDeptId != null && allowedDeptIds.Contains(o.OwnerDeptId.Value)));
    }
}
