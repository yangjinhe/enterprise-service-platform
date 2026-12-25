using EnterpriseServicePlatform.Data;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Services;

/// <summary>单号生成服务：通过进程内异步锁串行化“取号 + 落库”，保证 TR/SO 单号在并发下不重复。</summary>
public class BusinessNoService
{
    private readonly SemaphoreSlim _docLock = new(1, 1);
    private readonly SemaphoreSlim _orderLock = new(1, 1);
    private readonly SemaphoreSlim _leadLock = new(1, 1);
    private readonly SemaphoreSlim _oppLock = new(1, 1);

    /// <summary>在单据取号锁内执行一段异步逻辑，调用方必须在委托内完成新单据的 SaveChanges。</summary>
    public async Task<T> WithDocNoLockAsync<T>(Func<Task<T>> action)
    {
        await _docLock.WaitAsync();
        try
        {
            return await action();
        }
        finally
        {
            _docLock.Release();
        }
    }

    /// <summary>在订单取号锁内执行一段异步逻辑，调用方必须在委托内完成新订单的 SaveChanges。</summary>
    public async Task<T> WithOrderNoLockAsync<T>(Func<Task<T>> action)
    {
        await _orderLock.WaitAsync();
        try
        {
            return await action();
        }
        finally
        {
            _orderLock.Release();
        }
    }

    /// <summary>在线索取号锁内执行一段异步逻辑，调用方必须在委托内完成新线索的 SaveChanges。</summary>
    public async Task<T> WithLeadNoLockAsync<T>(Func<Task<T>> action)
    {
        await _leadLock.WaitAsync();
        try
        {
            return await action();
        }
        finally
        {
            _leadLock.Release();
        }
    }

    /// <summary>在商机取号锁内执行一段异步逻辑，调用方必须在委托内完成新商机的 SaveChanges。</summary>
    public async Task<T> WithOppNoLockAsync<T>(Func<Task<T>> action)
    {
        await _oppLock.WaitAsync();
        try
        {
            return await action();
        }
        finally
        {
            _oppLock.Release();
        }
    }

    /// <summary>生成下一个线索号：LS + yyyyMMdd + 3 位当日递增序号（调用方需持有线索锁）。</summary>
    public async Task<string> NextLeadNoAsync(AppDbContext db, DateTime now)
    {
        var prefix = $"LS{now:yyyyMMdd}";
        var existing = await db.BizLeads.AsNoTracking()
            .Where(l => l.LeadNo.StartsWith(prefix))
            .Select(l => l.LeadNo)
            .ToListAsync();
        var max = existing.Select(no => ParseSuffix(no, prefix)).DefaultIfEmpty(0).Max();
        return $"{prefix}{(max + 1):D3}";
    }

    /// <summary>生成下一个商机号：OP + yyyyMMdd + 3 位当日递增序号（调用方需持有商机锁）。</summary>
    public async Task<string> NextOppNoAsync(AppDbContext db, DateTime now)
    {
        var prefix = $"OP{now:yyyyMMdd}";
        var existing = await db.BizOpportunities.AsNoTracking()
            .Where(o => o.OppNo.StartsWith(prefix))
            .Select(o => o.OppNo)
            .ToListAsync();
        var max = existing.Select(no => ParseSuffix(no, prefix)).DefaultIfEmpty(0).Max();
        return $"{prefix}{(max + 1):D3}";
    }

    /// <summary>生成下一个业务单据号：TR + yyyyMMdd + 3 位当日递增序号（调用方需持有单据锁）。</summary>
    public async Task<string> NextDocNoAsync(AppDbContext db, DateTime now)
    {
        var prefix = $"TR{now:yyyyMMdd}";
        var existing = await db.BizDocuments.AsNoTracking()
            .Where(d => d.DocNo.StartsWith(prefix))
            .Select(d => d.DocNo)
            .ToListAsync();
        var max = existing.Select(no => ParseSuffix(no, prefix)).DefaultIfEmpty(0).Max();
        return $"{prefix}{(max + 1):D3}";
    }

    /// <summary>生成下一个订单号：SO + yyyyMMdd + 3 位当日递增序号（调用方需持有订单锁）。</summary>
    public async Task<string> NextOrderNoAsync(AppDbContext db, DateTime now)
    {
        var prefix = $"SO{now:yyyyMMdd}";
        var existing = await db.BizOrders.AsNoTracking()
            .Where(o => o.OrderNo.StartsWith(prefix))
            .Select(o => o.OrderNo)
            .ToListAsync();
        var max = existing.Select(no => ParseSuffix(no, prefix)).DefaultIfEmpty(0).Max();
        return $"{prefix}{(max + 1):D3}";
    }

    /// <summary>解析单号前缀后的数字序号，格式异常时按 0 处理以兼容人工导入数据。</summary>
    private static int ParseSuffix(string no, string prefix)
    {
        if (no.Length <= prefix.Length) return 0;
        return int.TryParse(no[prefix.Length..], out var value) ? value : 0;
    }
}
