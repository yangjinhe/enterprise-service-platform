using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Entities;
using EnterpriseServicePlatform.Domain.Enums;
using EnterpriseServicePlatform.DTOs;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Services;

/// <summary>商机服务：维护线索转化/直接创建的商机、阶段流转，并为订单关联与绩效核算提供数据。</summary>
public class OpportunityService
{
    private readonly AppDbContext _db;
    private readonly BusinessNoService _noService;
    private readonly IDataScopeService _dataScope;

    public OpportunityService(AppDbContext db, BusinessNoService noService, IDataScopeService dataScope)
    {
        _db = db;
        _noService = noService;
        _dataScope = dataScope;
    }

    /// <summary>定义商机阶段允许的下一阶段集合；WON 为终态，LOST 可重新激活回需求确认。</summary>
    public static List<OpportunityStage> AllowedNextStages(OpportunityStage stage) => stage switch
    {
        OpportunityStage.QUALIFICATION => new List<OpportunityStage> { OpportunityStage.PROPOSAL, OpportunityStage.NEGOTIATION, OpportunityStage.LOST },
        OpportunityStage.PROPOSAL => new List<OpportunityStage> { OpportunityStage.NEGOTIATION, OpportunityStage.WON, OpportunityStage.LOST },
        OpportunityStage.NEGOTIATION => new List<OpportunityStage> { OpportunityStage.WON, OpportunityStage.LOST },
        OpportunityStage.LOST => new List<OpportunityStage> { OpportunityStage.QUALIFICATION },
        _ => new List<OpportunityStage>()
    };

    /// <summary>按关键字、阶段、归属销售分页查询商机（按创建时间倒序），并按当前账号数据范围过滤。</summary>
    public async Task<PageResult<OpportunityDto>> GetPagedAsync(OpportunityQuery query)
    {
        query.Normalize();
        var scope = await _dataScope.GetCurrentAsync();
        var source = _db.BizOpportunities.AsNoTracking()
            .Include(o => o.Lead)
            .Include(o => o.Customer)
            .AsQueryable();
        if (!scope.IsAll)
        {
            var allowedDeptIds = scope.AllowedDeptIdList();
            source = scope.IsSelfOnly
                ? source.Where(o => o.OwnerId == scope.UserId)
                : source.Where(o => o.OwnerId == scope.UserId || (o.OwnerDeptId != null && allowedDeptIds.Contains(o.OwnerDeptId.Value)));
        }
        var keyword = query.Keyword?.Trim();
        if (!string.IsNullOrEmpty(keyword))
        {
            source = source.Where(o => o.OppNo.Contains(keyword) || o.Title.Contains(keyword)
                                       || o.CompanyName.Contains(keyword)
                                       || (o.ContactName != null && o.ContactName.Contains(keyword))
                                       || (o.Customer != null && o.Customer.Name.Contains(keyword)));
        }
        if (query.Stage.HasValue) source = source.Where(o => o.Stage == query.Stage.Value);
        if (query.OwnerId.HasValue) source = source.Where(o => o.OwnerId == query.OwnerId.Value);

        var total = await source.LongCountAsync();
        var opportunities = await source.OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync();
        var owners = await LoadOwnerNamesAsync(opportunities.Select(o => o.OwnerId).Distinct().ToList());
        var orderNos = await LoadOrderNosAsync(opportunities.Where(o => o.OrderId.HasValue).Select(o => o.OrderId!.Value).ToList());
        return new PageResult<OpportunityDto>
        {
            Items = opportunities.Select(o => ToDto(o, owners.GetValueOrDefault(o.OwnerId) ?? "未知用户",
                o.OrderId.HasValue ? orderNos.GetValueOrDefault(o.OrderId.Value) : null)).ToList(),
            Total = total,
            Page = query.Page,
            PageSize = query.PageSize
        };
    }

    /// <summary>读取单个商机详情，不在数据范围内时拒绝访问。</summary>
    public async Task<OpportunityDto> GetAsync(int id)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var opp = await _db.BizOpportunities.AsNoTracking()
            .Include(o => o.Lead).Include(o => o.Customer)
            .FirstOrDefaultAsync(o => o.Id == id) ?? throw BizException.NotFound("商机不存在");
        scope.EnsureAccess(opp.OwnerId, opp.OwnerDeptId, "商机");
        var owners = await LoadOwnerNamesAsync(new List<int> { opp.OwnerId });
        var orderNos = await LoadOrderNosAsync(opp.OrderId.HasValue ? new List<int> { opp.OrderId.Value } : new List<int>());
        return ToDto(opp, owners.GetValueOrDefault(opp.OwnerId) ?? "未知用户",
            opp.OrderId.HasValue ? orderNos.GetValueOrDefault(opp.OrderId.Value) : null);
    }

    /// <summary>返回可被订单关联的商机选项：未输单且尚未关联订单，且在当前账号数据范围内。</summary>
    public async Task<List<OpportunityOptionDto>> GetOptionsAsync()
    {
        var scope = await _dataScope.GetCurrentAsync();
        var source = _db.BizOpportunities.AsNoTracking()
            .Where(o => o.Stage != OpportunityStage.LOST && o.OrderId == null);
        if (!scope.IsAll)
        {
            var allowedDeptIds = scope.AllowedDeptIdList();
            source = scope.IsSelfOnly
                ? source.Where(o => o.OwnerId == scope.UserId)
                : source.Where(o => o.OwnerId == scope.UserId || (o.OwnerDeptId != null && allowedDeptIds.Contains(o.OwnerDeptId.Value)));
        }
        return await source
            .OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
            .Select(o => new OpportunityOptionDto
            {
                Id = o.Id,
                OppNo = o.OppNo,
                Title = o.Title,
                CompanyName = o.CompanyName,
                CustomerId = o.CustomerId,
                EstimatedAmount = o.EstimatedAmount,
                Stage = o.Stage,
                ExpectedCloseDate = o.ExpectedCloseDate,
                OrderId = o.OrderId
            }).ToListAsync();
    }

    /// <summary>直接创建商机（不经线索），初始阶段为需求确认，商机号按日递增生成。</summary>
    public async Task<OpportunityDto> CreateAsync(SaveOpportunityRequest request, OperatorInfo op)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var title = NormalizeTitle(request.Title);
        ValidateAmount(request.EstimatedAmount);
        var ownerId = request.OwnerId ?? op.Id;
        var owner = await EnsureEnabledUserAsync(ownerId);
        scope.EnsureAssignable(owner.Id, owner.DeptId, "商机");
        var customer = await LoadCustomerAsync(request.CustomerId, scope);
        var companyName = ResolveCompanyName(request.CompanyName, customer);
        var oppId = await _noService.WithOppNoLockAsync(async () =>
        {
            var now = DateTime.Now;
            var entity = new BizOpportunity
            {
                OppNo = await _noService.NextOppNoAsync(_db, now),
                Title = title,
                LeadId = null,
                CustomerId = customer?.Id,
                CompanyName = companyName,
                ContactName = Clean(request.ContactName),
                ContactPhone = Clean(request.ContactPhone),
                EstimatedAmount = request.EstimatedAmount,
                Stage = OpportunityStage.QUALIFICATION,
                OwnerId = owner.Id,
                OwnerDeptId = owner.DeptId ?? scope.DeptId,
                ExpectedCloseDate = request.ExpectedCloseDate?.Date,
                Remark = Clean(request.Remark),
                CreatedAt = now,
                UpdatedAt = now
            };
            _db.BizOpportunities.Add(entity);
            await _db.SaveChangesAsync();
            return entity.Id;
        });
        return await GetAsync(oppId);
    }

    /// <summary>
    /// 由线索转化创建商机（调用方负责事务与线索行锁）：沿用线索负责人，商机号在商机锁内生成。
    /// 客户信息优先取关联客户名称，金额与标题可由转化请求覆盖。
    /// </summary>
    public async Task<BizOpportunity> CreateFromLeadCoreAsync(BizLead lead, ConvertLeadRequest? request, OperatorInfo op)
    {
        var scope = await _dataScope.GetCurrentAsync();
        request ??= new ConvertLeadRequest();
        var title = string.IsNullOrWhiteSpace(request.Title) ? lead.Name : NormalizeTitle(request.Title);
        var amount = request.EstimatedAmount ?? lead.EstimatedAmount;
        ValidateAmount(amount);
        var customer = await LoadCustomerAsync(request.CustomerId, scope);
        var companyName = customer?.Name ?? lead.CompanyName;
        var owner = await EnsureEnabledUserAsync(lead.OwnerId);
        return await _noService.WithOppNoLockAsync(async () =>
        {
            var now = DateTime.Now;
            var entity = new BizOpportunity
            {
                OppNo = await _noService.NextOppNoAsync(_db, now),
                Title = title,
                LeadId = lead.Id,
                CustomerId = customer?.Id,
                CompanyName = companyName,
                ContactName = lead.ContactName,
                ContactPhone = lead.ContactPhone,
                EstimatedAmount = amount,
                Stage = OpportunityStage.QUALIFICATION,
                OwnerId = lead.OwnerId,
                OwnerDeptId = lead.OwnerDeptId ?? owner.DeptId ?? scope.DeptId,
                ExpectedCloseDate = request.ExpectedCloseDate?.Date,
                Remark = lead.Remark,
                CreatedAt = now,
                UpdatedAt = now
            };
            _db.BizOpportunities.Add(entity);
            await _db.SaveChangesAsync();
            return entity;
        });
    }

    /// <summary>编辑尚未转订单的商机基础信息（不改变阶段，阶段通过独立接口推进）。</summary>
    public async Task<OpportunityDto> UpdateAsync(int id, SaveOpportunityRequest request)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var opp = await _db.BizOpportunities.FirstOrDefaultAsync(o => o.Id == id)
                  ?? throw BizException.NotFound("商机不存在");
        scope.EnsureAccess(opp.OwnerId, opp.OwnerDeptId, "商机");
        if (opp.OrderId.HasValue)
        {
            throw new BizException("该商机已转为订单，不可编辑基础信息");
        }
        var title = NormalizeTitle(request.Title);
        ValidateAmount(request.EstimatedAmount);
        var ownerId = request.OwnerId ?? opp.OwnerId;
        var owner = await EnsureEnabledUserAsync(ownerId);
        scope.EnsureAssignable(owner.Id, owner.DeptId, "商机");
        var customer = await LoadCustomerAsync(request.CustomerId, scope);
        var companyName = ResolveCompanyName(request.CompanyName, customer, opp.CompanyName);

        opp.Title = title;
        opp.CustomerId = customer?.Id;
        opp.CompanyName = companyName;
        opp.ContactName = Clean(request.ContactName);
        opp.ContactPhone = Clean(request.ContactPhone);
        opp.EstimatedAmount = request.EstimatedAmount;
        opp.OwnerId = owner.Id;
        opp.OwnerDeptId = owner.DeptId ?? opp.OwnerDeptId ?? scope.DeptId;
        opp.ExpectedCloseDate = request.ExpectedCloseDate?.Date;
        opp.Remark = Clean(request.Remark);
        opp.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    /// <summary>推进商机阶段：校验状态机，赢单记录赢单时间，输单可重新激活，阶段说明追加到备注。</summary>
    public async Task<OpportunityDto> ChangeStageAsync(int id, UpdateOpportunityStageRequest request, OperatorInfo op)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var target = request.Stage ?? throw new BizException("请选择目标阶段");
        await using var tx = await _db.Database.BeginTransactionAsync();
        var opp = await _db.BizOpportunities.FromSqlInterpolated($"SELECT * FROM biz_opportunities WHERE id = {id} FOR UPDATE")
                      .FirstOrDefaultAsync() ?? throw BizException.NotFound("商机不存在");
        scope.EnsureAccess(opp.OwnerId, opp.OwnerDeptId, "商机");
        if (opp.OrderId.HasValue)
        {
            throw new BizException("该商机已转为订单，不可再变更阶段");
        }
        if (opp.Stage == target)
        {
            throw new BizException("目标阶段与当前阶段相同，无需变更");
        }
        if (!AllowedNextStages(opp.Stage).Contains(target))
        {
            throw new BizException($"商机当前处于“{BusinessLabels.OpportunityStage(opp.Stage)}”，不能流转到“{BusinessLabels.OpportunityStage(target)}”");
        }
        var now = DateTime.Now;
        opp.Stage = target;
        opp.WonAt = target == OpportunityStage.WON ? now : null;
        if (target == OpportunityStage.QUALIFICATION) opp.WonAt = null;
        opp.UpdatedAt = now;
        var remark = Clean(request.Remark);
        if (remark is not null)
        {
            // 阶段流转没有独立日志表，把操作人填写的阶段说明追加到商机备注中，保留变更上下文。
            var note = $"[{now:yyyy-MM-dd HH:mm} {op.Name} 更新为{BusinessLabels.OpportunityStage(target)}] {remark}";
            var merged = string.IsNullOrEmpty(opp.Remark) ? note : $"{opp.Remark}；{note}";
            opp.Remark = merged.Length > 500 ? merged[..500] : merged;
        }
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return await GetAsync(id);
    }

    /// <summary>批量加载负责人姓名映射。</summary>
    private async Task<Dictionary<int, string>> LoadOwnerNamesAsync(List<int> ids)
    {
        if (ids.Count == 0) return new Dictionary<int, string>();
        return await _db.SysUsers.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.RealName);
    }

    /// <summary>批量加载订单号映射，用于商机列表展示关联订单。</summary>
    private async Task<Dictionary<int, string>> LoadOrderNosAsync(List<int> orderIds)
    {
        if (orderIds.Count == 0) return new Dictionary<int, string>();
        return await _db.BizOrders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.OrderNo);
    }

    private async Task<SysUser> EnsureEnabledUserAsync(int userId)
    {
        var user = await _db.SysUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId && u.Status == 1);
        return user ?? throw new BizException("归属销售不存在或已被禁用");
    }

    private async Task<BizCustomer?> LoadCustomerAsync(int? customerId, DataScopeContext scope)
    {
        if (customerId is null) return null;
        var customer = await _db.BizCustomers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == customerId.Value)
                       ?? throw new BizException("关联客户不存在");
        if (!scope.IsAll && customer.OwnerId.HasValue)
        {
            scope.EnsureAccess(customer.OwnerId.Value, customer.OwnerDeptId, "客户");
        }
        return customer;
    }

    /// <summary>确定商机上的客户/公司名称：优先显式输入，其次关联客户名称，最后保留原值；均为空时报错。</summary>
    private static string ResolveCompanyName(string? input, BizCustomer? customer, string? fallback = null)
    {
        var value = Clean(input) ?? customer?.Name ?? fallback;
        if (string.IsNullOrWhiteSpace(value)) throw new BizException("请输入客户/公司名称或选择关联客户");
        if (value.Length > 150) throw new BizException("客户/公司名称不能超过 150 个字符");
        return value;
    }

    private static string NormalizeTitle(string? title)
    {
        var value = title?.Trim() ?? string.Empty;
        if (value.Length < 2) throw new BizException("商机标题至少需要 2 个字符");
        if (value.Length > 150) throw new BizException("商机标题不能超过 150 个字符");
        return value;
    }

    private static void ValidateAmount(decimal amount)
    {
        if (amount <= 0) throw new BizException("商机预估金额必须大于 0");
        if (amount > 999_999_999_999.99m) throw new BizException("商机预估金额超出允许范围");
    }

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>商机实体转 DTO，附带负责人、线索/客户名称、关联订单号与允许的下一阶段。</summary>
    public static OpportunityDto ToDto(BizOpportunity o, string ownerName, string? orderNo) => new()
    {
        Id = o.Id,
        OppNo = o.OppNo,
        Title = o.Title,
        LeadId = o.LeadId,
        LeadName = o.Lead?.Name,
        CustomerId = o.CustomerId,
        CustomerName = o.Customer?.Name,
        CompanyName = o.CompanyName,
        ContactName = o.ContactName,
        ContactPhone = o.ContactPhone,
        EstimatedAmount = o.EstimatedAmount,
        Stage = o.Stage,
        OwnerId = o.OwnerId,
        OwnerName = ownerName,
        ExpectedCloseDate = o.ExpectedCloseDate,
        WonAt = o.WonAt,
        OrderId = o.OrderId,
        OrderNo = orderNo,
        Remark = o.Remark,
        CreatedAt = o.CreatedAt,
        UpdatedAt = o.UpdatedAt,
        AllowedNextStages = AllowedNextStages(o.Stage)
    };
}
