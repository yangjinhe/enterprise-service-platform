using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Services.Sync;

/// <summary>同步任务处理器返回结果：实际处理条数与可读执行说明。</summary>
public record SyncResult(int ProcessedCount, string Message);

/// <summary>数据同步任务处理器策略接口，按 TaskCode 路由到具体实现。</summary>
public interface ISyncTaskHandler
{
    string TaskCode { get; }
    Task<SyncResult> ExecuteAsync(AppDbContext db, CancellationToken cancellationToken);
}

/// <summary>SYNC_ORDER_SETTLEMENT：扫描已完成但未生成结算单的订单，批量补建待审核结算单据。</summary>
public class SyncOrderSettlementHandler : ISyncTaskHandler
{
    private readonly SettlementService _settlementService;

    public SyncOrderSettlementHandler(SettlementService settlementService)
    {
        _settlementService = settlementService;
    }

    public string TaskCode => "SYNC_ORDER_SETTLEMENT";

    public async Task<SyncResult> ExecuteAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var orders = await db.BizOrders
            .Where(o => o.Status == OrderStatus.COMPLETED
                        && !db.BizDocuments.Any(d => d.RefOrderId == o.Id && d.BusinessType == BusinessType.SETTLEMENT))
            .OrderBy(o => o.Id)
            .ToListAsync(cancellationToken);
        var createdNos = new List<string>();
        foreach (var order in orders)
        {
            var (doc, created) = await _settlementService.EnsureForOrderAsync(db, order, 0, "系统同步",
                "SYNC_ORDER_SETTLEMENT", "同步任务补建结算单", order.OwnerDeptId);
            if (created) createdNos.Add(doc.DocNo);
        }

        var message = createdNos.Count > 0
            ? $"补建 {createdNos.Count} 张结算单：{string.Join("、", createdNos.Take(10))}"
            : "未发现缺失结算单的已完成订单，无需补建";
        return new SyncResult(createdNos.Count, message);
    }
}

/// <summary>SYNC_CUSTOMER_STATS：汇总校验各客户订单状态与授信额度占用，报告超授信客户。</summary>
public class SyncCustomerStatsHandler : ISyncTaskHandler
{
    public string TaskCode => "SYNC_CUSTOMER_STATS";

    public async Task<SyncResult> ExecuteAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var customers = await db.BizCustomers.AsNoTracking().OrderBy(c => c.Id).ToListAsync(cancellationToken);
        var orders = await db.BizOrders.AsNoTracking()
            .Select(o => new { o.CustomerId, o.Status, o.Amount })
            .ToListAsync(cancellationToken);

        var overLimit = new List<string>();
        foreach (var customer in customers)
        {
            var active = orders.Where(o => o.CustomerId == customer.Id
                                           && (o.Status == OrderStatus.PENDING || o.Status == OrderStatus.PROCESSING))
                .Sum(o => o.Amount);
            if (active > customer.CreditLimit) overLimit.Add(customer.Name);
        }

        var validOrders = orders.Count(o => o.Status != OrderStatus.CANCELLED);
        var message = overLimit.Count == 0
            ? $"已核验 {customers.Count} 家客户、{validOrders} 笔有效订单，授信占用均在额度内"
            : $"已核验 {customers.Count} 家客户、{validOrders} 笔有效订单；发现 {overLimit.Count} 家客户超授信：{string.Join("、", overLimit)}";
        return new SyncResult(customers.Count, message);
    }
}

/// <summary>SYNC_ARCHIVE_LOGS：统计并清理 30 天前的过期 API 监控明细。</summary>
public class SyncArchiveLogsHandler : ISyncTaskHandler
{
    public string TaskCode => "SYNC_ARCHIVE_LOGS";

    public async Task<SyncResult> ExecuteAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var cutoff = DateTime.Now.AddDays(-30);
        var deleted = await db.OpsApiLogs.Where(l => l.CreatedAt < cutoff).ExecuteDeleteAsync(cancellationToken);
        return new SyncResult(deleted, $"已清理 {deleted} 条 30 天前（{cutoff:yyyy-MM-dd HH:mm} 之前）的 API 监控日志");
    }
}
