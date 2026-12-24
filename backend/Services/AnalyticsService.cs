using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Enums;
using EnterpriseServicePlatform.DTOs;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Services;

/// <summary>业务数据分析服务：按时间维度输出业务类型分布、订单金额/单据量趋势、Top 5 客户成交额与审核效率。</summary>
public class AnalyticsService
{
    private readonly AppDbContext _db;

    public AnalyticsService(AppDbContext db)
    {
        _db = db;
    }

    /// <summary>聚合近 days 天（默认 14，限制 1-90）的分析数据；分组统计尽量下推为 SQL GROUP BY。</summary>
    public async Task<AnalyticsSummaryDto> GetSummaryAsync(int days)
    {
        days = Math.Clamp(days, 1, 90);
        var today = DateTime.Today;
        var start = today.AddDays(-(days - 1));
        var end = today.AddDays(1);

        // 1. 业务类型分布
        var typeDistribution = await _db.BizDocuments.AsNoTracking()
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
        var pendingAuditCount = await _db.BizDocuments.AsNoTracking()
            .CountAsync(d => d.CreatedAt >= start && d.CreatedAt < end && d.Status == DocumentStatus.PENDING_AUDIT);
        var completedDocumentCount = await _db.BizDocuments.AsNoTracking()
            .CountAsync(d => d.CreatedAt >= start && d.CreatedAt < end && d.Status == DocumentStatus.COMPLETED);

        // 2. 订单金额与单据量趋势（订单金额排除已取消订单）
        var docByDay = await _db.BizDocuments.AsNoTracking()
            .Where(d => d.CreatedAt >= start && d.CreatedAt < end)
            .GroupBy(d => d.CreatedAt.Date)
            .Select(g => new { Day = g.Key, Count = g.Count() })
            .ToListAsync();
        var orderByDay = await _db.BizOrders.AsNoTracking()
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

        var totalOrderAmount = await _db.BizOrders.AsNoTracking()
            .Where(o => o.CreatedAt >= start && o.CreatedAt < end && o.Status != OrderStatus.CANCELLED)
            .SumAsync(o => (decimal?)o.Amount) ?? 0m;

        // 3. Top 5 客户成交额（按已完成订单聚合）
        var topRaw = await _db.BizOrders.AsNoTracking()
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
        var auditCounts = await _db.BizDocumentAudits.AsNoTracking()
            .Where(a => a.CreatedAt >= start && a.CreatedAt < end
                        && (a.Action == DocumentAction.APPROVE || a.Action == DocumentAction.REJECT))
            .GroupBy(a => a.Action)
            .Select(g => new { Action = g.Key, Count = g.Count() })
            .ToListAsync();
        var approvedCount = auditCounts.FirstOrDefault(x => x.Action == DocumentAction.APPROVE)?.Count ?? 0;
        var rejectedCount = auditCounts.FirstOrDefault(x => x.Action == DocumentAction.REJECT)?.Count ?? 0;
        var approvalRate = approvedCount + rejectedCount == 0
            ? 0m
            : Math.Round(approvedCount * 100m / (approvedCount + rejectedCount), 2);

        var completedTimes = await _db.BizDocuments.AsNoTracking()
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
}
