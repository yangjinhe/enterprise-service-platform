using System.Globalization;
using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Entities;
using EnterpriseServicePlatform.Domain.Enums;
using EnterpriseServicePlatform.DTOs;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Services;

/// <summary>
/// 月度绩效自动核算服务：月初录入目标后无需手工重算，每次查询都按当月真实数据实时计算。
/// 核算口径：有效新增线索数（10%）、新增商机数（20%）、已完成订单数（15%）、已完成订单金额（55%）；
/// 销售提成 = 成交金额 × 提成比例；绩效奖金 = 奖金基数 × min(综合达成率, 200%)。
/// </summary>
public class PerformanceService
{
    private const decimal LeadWeight = 10m;
    private const decimal OpportunityWeight = 20m;
    private const decimal OrderCountWeight = 15m;
    private const decimal OrderAmountWeight = 55m;

    private readonly AppDbContext _db;
    private readonly IDataScopeService _dataScope;

    public PerformanceService(AppDbContext db, IDataScopeService dataScope)
    {
        _db = db;
        _dataScope = dataScope;
    }

    /// <summary>汇总某月绩效：按当前账号数据范围返回本人/本团队/本中心/全部已录入指标员工与未配置员工列表。</summary>
    public async Task<PerformanceSummaryDto> GetSummaryAsync(string? month, OperatorInfo current)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var (monthKey, start, end) = ResolveMonth(month);
        var targetQuery = ApplyTargetScope(_db.PerfMonthlyTargets.AsNoTracking().Where(t => t.Month == monthKey), scope);
        var targets = await targetQuery.OrderBy(t => t.UserId).ToListAsync();

        var targetUserIds = targets.Select(t => t.UserId).ToList();
        var users = await LoadUsersAsync(targetUserIds);
        var actuals = await LoadActualsAsync(targetUserIds, start, end);
        var items = new List<PerformanceItemDto>();
        foreach (var target in targets)
        {
            if (!users.TryGetValue(target.UserId, out var user)) continue;
            items.Add(BuildItem(target, user, actuals.GetValueOrDefault(target.UserId) ?? new Actuals()));
        }

        // 未录入指标员工：仅返回当前数据范围内可见的启用员工。
        var enabledQuery = ApplyUserScope(_db.SysUsers.AsNoTracking().Include(u => u.Dept).Where(u => u.Status == 1), scope);
        var enabledUsers = await enabledQuery.OrderBy(u => u.Id).ToListAsync();
        var targetUserIdSet = targetUserIds.ToHashSet();
        var unconfigured = enabledUsers.Where(u => !targetUserIdSet.Contains(u.Id))
            .Select(u => new UnconfiguredUserDto { UserId = u.Id, Username = u.Username, RealName = u.RealName, DeptName = u.Dept?.Name })
            .ToList();

        return new PerformanceSummaryDto
        {
            Month = monthKey,
            MonthStart = start.ToString("yyyy-MM-dd"),
            MonthEnd = end.AddDays(-1).ToString("yyyy-MM-dd"),
            ViewAll = !scope.IsSelfOnly,
            Weights = BuildWeights(),
            Items = items,
            UnconfiguredUsers = unconfigured,
            Totals = new PerformanceTotalsDto
            {
                TargetUserCount = items.Count,
                CompletedOrderCount = items.Sum(i => i.OrderActualCount),
                CompletedOrderAmount = RoundMoney(items.Sum(i => i.OrderActualAmount)),
                TotalCommission = RoundMoney(items.Sum(i => i.CommissionAmount)),
                TotalBonus = RoundMoney(items.Sum(i => i.PerformanceBonus)),
                TotalPayable = RoundMoney(items.Sum(i => i.TotalPayable)),
                AvgScore = items.Count == 0 ? 0m : Math.Round(items.Average(i => i.Score), 2)
            },
            GeneratedAt = DateTime.Now
        };
    }

    /// <summary>查看指定员工某月绩效明细；目标员工必须位于当前账号的数据范围内。</summary>
    public async Task<PerformanceDetailDto> GetDetailAsync(string? month, int? userId, OperatorInfo current)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var (monthKey, start, end) = ResolveMonth(month);
        var targetUserId = userId ?? current.Id;
        if (targetUserId != current.Id)
        {
            var targetUser = await _db.SysUsers.AsNoTracking()
                .Where(u => u.Id == targetUserId)
                .Select(u => new { u.Id, u.DeptId })
                .FirstOrDefaultAsync() ?? throw BizException.NotFound("员工不存在");
            if (!scope.CanAccessUser(targetUser.Id, targetUser.DeptId))
            {
                throw new BizException("仅可查看当前数据范围内员工的绩效明细", 403);
            }
        }
        var target = await _db.PerfMonthlyTargets.AsNoTracking()
                         .FirstOrDefaultAsync(t => t.Month == monthKey && t.UserId == targetUserId)
                     ?? throw BizException.NotFound("该员工当月尚未录入绩效指标");
        var users = await LoadUsersAsync(new List<int> { targetUserId });
        if (!users.TryGetValue(targetUserId, out var user)) throw BizException.NotFound("员工不存在");
        var actuals = await LoadActualsAsync(new List<int> { targetUserId }, start, end);
        var item = BuildItem(target, user, actuals.GetValueOrDefault(targetUserId) ?? new Actuals());

        var leads = await _db.BizLeads.AsNoTracking().Include(l => l.Opportunity)
            .Where(l => l.OwnerId == targetUserId && l.CreatedAt >= start && l.CreatedAt < end && l.Status != LeadStatus.INVALID)
            .OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id).ToListAsync();
        var opportunities = await _db.BizOpportunities.AsNoTracking().Include(o => o.Lead).Include(o => o.Customer)
            .Where(o => o.OwnerId == targetUserId && o.CreatedAt >= start && o.CreatedAt < end)
            .OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id).ToListAsync();
        var orders = await _db.BizOrders.AsNoTracking().Include(o => o.Customer).Include(o => o.Opportunity)
            .Where(o => o.OwnerId == targetUserId && o.Status == OrderStatus.COMPLETED && o.UpdatedAt >= start && o.UpdatedAt < end)
            .OrderByDescending(o => o.UpdatedAt).ThenByDescending(o => o.Id).ToListAsync();
        var orderNos = await _db.BizOrders.AsNoTracking()
            .Where(o => o.OwnerId == targetUserId && o.Status == OrderStatus.COMPLETED && o.UpdatedAt >= start && o.UpdatedAt < end)
            .ToDictionaryAsync(o => o.Id, o => o.OrderNo);

        return new PerformanceDetailDto
        {
            Item = item,
            Weights = BuildWeights(),
            Leads = leads.Select(l => LeadService.ToDto(l, user.RealName)).ToList(),
            Opportunities = opportunities.Select(o => OpportunityService.ToDto(o, user.RealName,
                o.OrderId.HasValue ? orderNos.GetValueOrDefault(o.OrderId.Value) : null)).ToList(),
            Orders = orders.Select(o => MapOrder(o, user.RealName)).ToList(),
            GeneratedAt = DateTime.Now
        };
    }

    /// <summary>新增月度绩效指标；同一员工同一月份只允许一份指标，且目标员工须位于当前数据范围内。</summary>
    public async Task<PerformanceItemDto> CreateTargetAsync(SavePerformanceTargetRequest request, OperatorInfo op)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var (monthKey, _, _) = ResolveMonth(request.Month);
        var userId = request.UserId ?? throw new BizException("请选择员工");
        var user = await _db.SysUsers.AsNoTracking().Include(u => u.Dept).FirstOrDefaultAsync(u => u.Id == userId)
                   ?? throw new BizException("所选员工不存在");
        if (user.Status != 1) throw new BizException("已停用员工不可录入绩效指标");
        if (!scope.CanAccessUser(user.Id, user.DeptId))
        {
            throw new BizException("所选员工不在当前账号的数据范围内", 403);
        }
        ValidateTargetValues(request);
        if (await _db.PerfMonthlyTargets.AnyAsync(t => t.Month == monthKey && t.UserId == userId))
        {
            throw new BizException($"员工“{user.RealName}”在 {monthKey} 的绩效指标已存在，请直接编辑调整");
        }

        var now = DateTime.Now;
        var target = new PerfMonthlyTarget
        {
            Month = monthKey,
            UserId = userId,
            LeadTargetCount = request.LeadTargetCount,
            OpportunityTargetCount = request.OpportunityTargetCount,
            OrderTargetCount = request.OrderTargetCount,
            OrderTargetAmount = request.OrderTargetAmount,
            CommissionRate = request.CommissionRate,
            BonusBase = request.BonusBase,
            Remark = Clean(request.Remark),
            CreatedBy = op.Id,
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.PerfMonthlyTargets.Add(target);
        await _db.SaveChangesAsync();
        return await ComputeItemAsync(target, user);
    }

    /// <summary>调整已录入的绩效指标；考核月份与员工不可变更，避免历史归属被改写。</summary>
    public async Task<PerformanceItemDto> UpdateTargetAsync(int id, SavePerformanceTargetRequest request, OperatorInfo op)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var target = await _db.PerfMonthlyTargets.FirstOrDefaultAsync(t => t.Id == id)
                     ?? throw BizException.NotFound("绩效指标不存在");
        var (monthKey, _, _) = ResolveMonth(request.Month);
        if (request.UserId.HasValue && request.UserId.Value != target.UserId)
        {
            throw new BizException("考核员工不可修改，请为其他员工新建指标");
        }
        if (!string.Equals(monthKey, target.Month, StringComparison.Ordinal))
        {
            throw new BizException("考核月份不可修改，请为其他月份新建指标");
        }
        ValidateTargetValues(request);
        var user = await _db.SysUsers.AsNoTracking().Include(u => u.Dept).FirstOrDefaultAsync(u => u.Id == target.UserId)
                   ?? throw new BizException("员工不存在");
        if (!scope.CanAccessUser(user.Id, user.DeptId))
        {
            throw new BizException("该绩效指标所属员工不在当前账号的数据范围内", 403);
        }
        target.LeadTargetCount = request.LeadTargetCount;
        target.OpportunityTargetCount = request.OpportunityTargetCount;
        target.OrderTargetCount = request.OrderTargetCount;
        target.OrderTargetAmount = request.OrderTargetAmount;
        target.CommissionRate = request.CommissionRate;
        target.BonusBase = request.BonusBase;
        target.Remark = Clean(request.Remark);
        target.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        return await ComputeItemAsync(target, user);
    }

    /// <summary>按当前账号数据范围过滤绩效指标查询。</summary>
    private IQueryable<PerfMonthlyTarget> ApplyTargetScope(IQueryable<PerfMonthlyTarget> query, DataScopeContext scope)
    {
        if (scope.IsAll) return query;
        if (scope.IsSelfOnly) return query.Where(t => t.UserId == scope.UserId);
        var allowedDeptIds = scope.AllowedDeptIdList();
        return query.Where(t => t.UserId == scope.UserId
                                || _db.SysUsers.Any(u => u.Id == t.UserId && u.DeptId != null && allowedDeptIds.Contains(u.DeptId.Value)));
    }

    /// <summary>按当前账号数据范围过滤用户查询。</summary>
    private static IQueryable<SysUser> ApplyUserScope(IQueryable<SysUser> query, DataScopeContext scope)
    {
        if (scope.IsAll) return query;
        if (scope.IsSelfOnly) return query.Where(u => u.Id == scope.UserId);
        var allowedDeptIds = scope.AllowedDeptIdList();
        return query.Where(u => u.Id == scope.UserId || (u.DeptId != null && allowedDeptIds.Contains(u.DeptId.Value)));
    }

    /// <summary>查询并组装单个员工当前月的绩效结果。</summary>
    private async Task<PerformanceItemDto> ComputeItemAsync(PerfMonthlyTarget target, SysUser user)
    {
        var (_, start, end) = ResolveMonth(target.Month);
        var actuals = await LoadActualsAsync(new List<int> { target.UserId }, start, end);
        return BuildItem(target, user, actuals.GetValueOrDefault(target.UserId) ?? new Actuals());
    }

    /// <summary>按目标员工集合一次性加载当月实际数据，避免逐个员工查询造成 N+1。</summary>
    private async Task<Dictionary<int, Actuals>> LoadActualsAsync(List<int> userIds, DateTime start, DateTime end)
    {
        var result = userIds.Distinct().ToDictionary(id => id, _ => new Actuals());
        if (result.Count == 0) return result;
        var ids = result.Keys.ToList();

        var leadCounts = await _db.BizLeads.AsNoTracking()
            .Where(l => ids.Contains(l.OwnerId) && l.CreatedAt >= start && l.CreatedAt < end && l.Status != LeadStatus.INVALID)
            .GroupBy(l => l.OwnerId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToListAsync();
        foreach (var row in leadCounts) result[row.UserId] = result[row.UserId] with { Leads = row.Count };

        var oppCounts = await _db.BizOpportunities.AsNoTracking()
            .Where(o => ids.Contains(o.OwnerId) && o.CreatedAt >= start && o.CreatedAt < end)
            .GroupBy(o => o.OwnerId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToListAsync();
        foreach (var row in oppCounts) result[row.UserId] = result[row.UserId] with { Opportunities = row.Count };

        var orderStats = await _db.BizOrders.AsNoTracking()
            .Where(o => ids.Contains(o.OwnerId) && o.Status == OrderStatus.COMPLETED && o.UpdatedAt >= start && o.UpdatedAt < end)
            .GroupBy(o => o.OwnerId)
            .Select(g => new { UserId = g.Key, Count = g.Count(), Amount = g.Sum(o => o.Amount) })
            .ToListAsync();
        foreach (var row in orderStats)
        {
            result[row.UserId] = result[row.UserId] with { OrderCount = row.Count, OrderAmount = row.Amount };
        }

        var wonStats = await _db.BizOpportunities.AsNoTracking()
            .Where(o => ids.Contains(o.OwnerId) && o.Stage == OpportunityStage.WON && o.WonAt != null && o.WonAt >= start && o.WonAt < end)
            .GroupBy(o => o.OwnerId)
            .Select(g => new { UserId = g.Key, Count = g.Count(), Amount = g.Sum(o => o.EstimatedAmount) })
            .ToListAsync();
        foreach (var row in wonStats)
        {
            result[row.UserId] = result[row.UserId] with { WonOpportunityCount = row.Count, WonOpportunityAmount = row.Amount };
        }
        return result;
    }

    /// <summary>按固定权重把实际达成与目标合成为绩效结果（纯计算，不访问数据库）。</summary>
    private static PerformanceItemDto BuildItem(PerfMonthlyTarget target, SysUser user, Actuals actuals)
    {
        var leadRate = Percent(actuals.Leads, target.LeadTargetCount);
        var oppRate = Percent(actuals.Opportunities, target.OpportunityTargetCount);
        var orderCountRate = Percent(actuals.OrderCount, target.OrderTargetCount);
        var orderAmountRate = Percent(actuals.OrderAmount, target.OrderTargetAmount);
        var composite = Math.Round(
            (leadRate * LeadWeight + oppRate * OpportunityWeight + orderCountRate * OrderCountWeight + orderAmountRate * OrderAmountWeight) / 100m,
            2);
        var bonusMultiplier = Math.Round(Math.Min(composite / 100m, 2m), 4);
        var commission = RoundMoney(actuals.OrderAmount * target.CommissionRate / 100m);
        var bonus = RoundMoney(target.BonusBase * bonusMultiplier);
        return new PerformanceItemDto
        {
            TargetId = target.Id,
            UserId = target.UserId,
            Username = user.Username,
            RealName = user.RealName,
            DeptName = user.Dept?.Name,
            Month = target.Month,
            LeadTargetCount = target.LeadTargetCount,
            LeadActualCount = actuals.Leads,
            LeadRate = leadRate,
            OpportunityTargetCount = target.OpportunityTargetCount,
            OpportunityActualCount = actuals.Opportunities,
            OpportunityRate = oppRate,
            OrderTargetCount = target.OrderTargetCount,
            OrderActualCount = actuals.OrderCount,
            OrderCountRate = orderCountRate,
            OrderTargetAmount = target.OrderTargetAmount,
            OrderActualAmount = actuals.OrderAmount,
            OrderAmountRate = orderAmountRate,
            WonOpportunityCount = actuals.WonOpportunityCount,
            WonOpportunityAmount = actuals.WonOpportunityAmount,
            CompositeRate = composite,
            Score = composite,
            Grade = ResolveGrade(composite),
            CommissionRate = target.CommissionRate,
            BonusBase = target.BonusBase,
            BonusMultiplier = bonusMultiplier,
            CommissionAmount = commission,
            PerformanceBonus = bonus,
            TotalPayable = RoundMoney(commission + bonus),
            TargetRemark = target.Remark,
            UpdatedAt = target.UpdatedAt
        };
    }

    /// <summary>由商机与订单实体组装明细中的订单 DTO。</summary>
    private static OrderDto MapOrder(BizOrder o, string ownerName) => new()
    {
        Id = o.Id,
        OrderNo = o.OrderNo,
        CustomerId = o.CustomerId,
        CustomerName = o.Customer?.Name ?? string.Empty,
        CustomerCode = o.Customer?.CustomerCode ?? string.Empty,
        Title = o.Title,
        Amount = o.Amount,
        Status = o.Status,
        OwnerId = o.OwnerId,
        OwnerName = ownerName,
        DeliveryDate = o.DeliveryDate,
        Remark = o.Remark,
        CreatedAt = o.CreatedAt,
        UpdatedAt = o.UpdatedAt,
        OpportunityId = o.OpportunityId,
        OpportunityNo = o.Opportunity?.OppNo,
        OpportunityTitle = o.Opportunity?.Title
    };

    private async Task<Dictionary<int, SysUser>> LoadUsersAsync(List<int> userIds)
    {
        if (userIds.Count == 0) return new Dictionary<int, SysUser>();
        return await _db.SysUsers.AsNoTracking().Include(u => u.Dept)
            .Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id);
    }

    /// <summary>解析 YYYY-MM 考核月份，缺省取当前自然月；返回 [月初, 下月初) 半开区间。</summary>
    private static (string Month, DateTime Start, DateTime End) ResolveMonth(string? month)
    {
        var text = string.IsNullOrWhiteSpace(month) ? DateTime.Now.ToString("yyyy-MM") : month.Trim();
        if (!DateTime.TryParseExact(text, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start))
        {
            throw new BizException("考核月份格式需为 YYYY-MM");
        }
        if (start.Year < 2000 || start.Year > 2100) throw new BizException("考核月份超出允许范围");
        return (text, start, start.AddMonths(1));
    }

    private static void ValidateTargetValues(SavePerformanceTargetRequest request)
    {
        if (request.LeadTargetCount < 1 || request.OpportunityTargetCount < 1 || request.OrderTargetCount < 1)
        {
            throw new BizException("线索、商机与成交订单目标数均需大于等于 1");
        }
        if (request.OrderTargetAmount <= 0) throw new BizException("成交金额目标必须大于 0");
        if (request.CommissionRate < 0 || request.CommissionRate > 100) throw new BizException("提成比例需在 0 到 100 之间");
        if (request.BonusBase < 0) throw new BizException("绩效奖金基数不能为负数");
    }

    private static decimal Percent(decimal actual, decimal target)
    {
        if (target <= 0) return 100m;
        return Math.Round(actual * 100m / target, 2, MidpointRounding.AwayFromZero);
    }

    private static decimal RoundMoney(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>绩效等级：S ≥ 120%、A ≥ 100%、B ≥ 80%、C ≥ 60%，其余为 D。</summary>
    private static string ResolveGrade(decimal compositeRate) => compositeRate switch
    {
        >= 120m => "S",
        >= 100m => "A",
        >= 80m => "B",
        >= 60m => "C",
        _ => "D"
    };

    private static PerformanceWeightsDto BuildWeights() => new()
    {
        Lead = LeadWeight,
        Opportunity = OpportunityWeight,
        OrderCount = OrderCountWeight,
        OrderAmount = OrderAmountWeight
    };

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>单个员工当月实际达成数据包。</summary>
    private sealed record Actuals(
        int Leads = 0,
        int Opportunities = 0,
        int OrderCount = 0,
        decimal OrderAmount = 0m,
        int WonOpportunityCount = 0,
        decimal WonOpportunityAmount = 0m);
}
