using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Entities;
using EnterpriseServicePlatform.Domain.Enums;
using EnterpriseServicePlatform.DTOs;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Services;

/// <summary>线索服务：线索录入、跟进、标记无效与转商机；有效线索数是绩效“新增线索数”的唯一来源。</summary>
public class LeadService
{
    private readonly AppDbContext _db;
    private readonly BusinessNoService _noService;
    private readonly OpportunityService _opportunityService;
    private readonly IDataScopeService _dataScope;

    public LeadService(AppDbContext db, BusinessNoService noService, OpportunityService opportunityService, IDataScopeService dataScope)
    {
        _db = db;
        _noService = noService;
        _opportunityService = opportunityService;
        _dataScope = dataScope;
    }

    /// <summary>按关键字、状态、来源、归属销售分页查询线索（按创建时间倒序），并按当前账号数据范围过滤。</summary>
    public async Task<PageResult<LeadDto>> GetPagedAsync(LeadQuery query)
    {
        query.Normalize();
        var scope = await _dataScope.GetCurrentAsync();
        var source = _db.BizLeads.AsNoTracking().Include(l => l.Opportunity).AsQueryable();
        if (!scope.IsAll)
        {
            var allowedDeptIds = scope.AllowedDeptIdList();
            source = scope.IsSelfOnly
                ? source.Where(l => l.OwnerId == scope.UserId)
                : source.Where(l => l.OwnerId == scope.UserId || (l.OwnerDeptId != null && allowedDeptIds.Contains(l.OwnerDeptId.Value)));
        }
        var keyword = query.Keyword?.Trim();
        if (!string.IsNullOrEmpty(keyword))
        {
            source = source.Where(l => l.LeadNo.Contains(keyword) || l.Name.Contains(keyword)
                                       || l.CompanyName.Contains(keyword)
                                       || (l.ContactName != null && l.ContactName.Contains(keyword))
                                       || (l.ContactPhone != null && l.ContactPhone.Contains(keyword)));
        }
        if (query.Status.HasValue) source = source.Where(l => l.Status == query.Status.Value);
        if (query.Source.HasValue) source = source.Where(l => l.Source == query.Source.Value);
        if (query.OwnerId.HasValue) source = source.Where(l => l.OwnerId == query.OwnerId.Value);

        var total = await source.LongCountAsync();
        var leads = await source.OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync();
        var owners = await LoadOwnerNamesAsync(leads.Select(l => l.OwnerId).Distinct().ToList());
        return new PageResult<LeadDto>
        {
            Items = leads.Select(l => ToDto(l, owners.GetValueOrDefault(l.OwnerId) ?? "未知用户")).ToList(),
            Total = total,
            Page = query.Page,
            PageSize = query.PageSize
        };
    }

    /// <summary>读取单条线索详情（含已转化商机信息），不在数据范围内时拒绝访问。</summary>
    public async Task<LeadDto> GetAsync(int id)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var lead = await _db.BizLeads.AsNoTracking().Include(l => l.Opportunity)
                       .FirstOrDefaultAsync(l => l.Id == id) ?? throw BizException.NotFound("线索不存在");
        scope.EnsureAccess(lead.OwnerId, lead.OwnerDeptId, "线索");
        var owners = await LoadOwnerNamesAsync(new List<int> { lead.OwnerId });
        return ToDto(lead, owners.GetValueOrDefault(lead.OwnerId) ?? "未知用户");
    }

    /// <summary>新建线索：默认归属当前操作人，线索号在进程内锁保护下按日递增生成。</summary>
    public async Task<LeadDto> CreateAsync(SaveLeadRequest request, OperatorInfo op)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var name = NormalizeName(request.Name, "线索名称");
        var companyName = NormalizeName(request.CompanyName, "客户/公司名称");
        var source = request.Source ?? throw new BizException("请选择线索来源");
        ValidateAmount(request.EstimatedAmount);
        var ownerId = request.OwnerId ?? op.Id;
        var owner = await EnsureEnabledUserAsync(ownerId);
        scope.EnsureAssignable(owner.Id, owner.DeptId, "线索");
        var status = request.Status ?? LeadStatus.NEW;
        if (status is not (LeadStatus.NEW or LeadStatus.FOLLOWING))
        {
            throw new BizException("新建线索状态仅支持“新建”或“跟进中”");
        }
        var leadId = await _noService.WithLeadNoLockAsync(async () =>
        {
            var now = DateTime.Now;
            var entity = new BizLead
            {
                LeadNo = await _noService.NextLeadNoAsync(_db, now),
                Name = name,
                CompanyName = companyName,
                ContactName = Clean(request.ContactName),
                ContactPhone = Clean(request.ContactPhone),
                Source = source,
                EstimatedAmount = request.EstimatedAmount,
                OwnerId = ownerId,
                OwnerDeptId = owner.DeptId ?? scope.DeptId,
                Status = status,
                Remark = Clean(request.Remark),
                CreatedAt = now,
                UpdatedAt = now
            };
            _db.BizLeads.Add(entity);
            await _db.SaveChangesAsync();
            return entity.Id;
        });
        return await GetAsync(leadId);
    }

    /// <summary>编辑新建/跟进中的线索；状态可改为新建、跟进中或无效，但不能直接改为已转商机。</summary>
    public async Task<LeadDto> UpdateAsync(int id, SaveLeadRequest request)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var lead = await _db.BizLeads.FirstOrDefaultAsync(l => l.Id == id)
                   ?? throw BizException.NotFound("线索不存在");
        scope.EnsureAccess(lead.OwnerId, lead.OwnerDeptId, "线索");
        if (lead.Status is LeadStatus.CONVERTED or LeadStatus.INVALID)
        {
            throw new BizException($"线索当前状态为“{BusinessLabels.LeadStatus(lead.Status)}”，不可再编辑");
        }
        var name = NormalizeName(request.Name, "线索名称");
        var companyName = NormalizeName(request.CompanyName, "客户/公司名称");
        var source = request.Source ?? throw new BizException("请选择线索来源");
        ValidateAmount(request.EstimatedAmount);
        var ownerId = request.OwnerId ?? lead.OwnerId;
        var owner = await EnsureEnabledUserAsync(ownerId);
        scope.EnsureAssignable(owner.Id, owner.DeptId, "线索");
        var targetStatus = request.Status ?? lead.Status;
        if (targetStatus == LeadStatus.CONVERTED)
        {
            throw new BizException("请通过“转商机”操作将线索转为商机");
        }
        if (targetStatus is not (LeadStatus.NEW or LeadStatus.FOLLOWING or LeadStatus.INVALID))
        {
            throw new BizException("线索状态仅支持新建、跟进中或无效");
        }
        lead.Name = name;
        lead.CompanyName = companyName;
        lead.ContactName = Clean(request.ContactName);
        lead.ContactPhone = Clean(request.ContactPhone);
        lead.Source = source;
        lead.EstimatedAmount = request.EstimatedAmount;
        lead.OwnerId = ownerId;
        lead.OwnerDeptId = owner.DeptId ?? lead.OwnerDeptId ?? scope.DeptId;
        lead.Status = targetStatus;
        lead.Remark = Clean(request.Remark);
        lead.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    /// <summary>
    /// 线索转商机：事务内锁定线索行并校验状态，创建商机后把线索置为已转商机；
    /// 商机沿用线索归属销售，保证线索与商机业绩归属同一人。
    /// </summary>
    public async Task<OpportunityDto> ConvertAsync(int id, ConvertLeadRequest? request, OperatorInfo op)
    {
        var scope = await _dataScope.GetCurrentAsync();
        await using var tx = await _db.Database.BeginTransactionAsync();
        var lead = await _db.BizLeads.FromSqlInterpolated($"SELECT * FROM biz_leads WHERE id = {id} FOR UPDATE")
                       .FirstOrDefaultAsync() ?? throw BizException.NotFound("线索不存在");
        scope.EnsureAccess(lead.OwnerId, lead.OwnerDeptId, "线索");
        if (lead.Status == LeadStatus.CONVERTED)
        {
            throw new BizException("该线索已转为商机，请勿重复转化");
        }
        if (lead.Status == LeadStatus.INVALID)
        {
            throw new BizException("无效线索不可转为商机");
        }
        var opp = await _opportunityService.CreateFromLeadCoreAsync(lead, request, op);
        var now = DateTime.Now;
        lead.Status = LeadStatus.CONVERTED;
        lead.ConvertedAt = now;
        lead.UpdatedAt = now;
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return await _opportunityService.GetAsync(opp.Id);
    }

    private async Task<Dictionary<int, string>> LoadOwnerNamesAsync(List<int> ids)
    {
        if (ids.Count == 0) return new Dictionary<int, string>();
        return await _db.SysUsers.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.RealName);
    }

    private async Task<SysUser> EnsureEnabledUserAsync(int userId)
    {
        var user = await _db.SysUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId && u.Status == 1);
        return user ?? throw new BizException("归属销售不存在或已被禁用");
    }

    private static string NormalizeName(string? value, string fieldName)
    {
        var text = value?.Trim() ?? string.Empty;
        if (text.Length < 2) throw new BizException($"{fieldName}至少需要 2 个字符");
        if (text.Length > 150) throw new BizException($"{fieldName}不能超过 150 个字符");
        return text;
    }

    private static void ValidateAmount(decimal amount)
    {
        if (amount < 0) throw new BizException("预估金额不能为负数");
        if (amount > 999_999_999_999.99m) throw new BizException("预估金额超出允许范围");
    }

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>线索实体转 DTO；已转商机的线索从导航属性带出商机 ID 与编号。</summary>
    public static LeadDto ToDto(BizLead l, string ownerName) => new()
    {
        Id = l.Id,
        LeadNo = l.LeadNo,
        Name = l.Name,
        CompanyName = l.CompanyName,
        ContactName = l.ContactName,
        ContactPhone = l.ContactPhone,
        Source = l.Source,
        EstimatedAmount = l.EstimatedAmount,
        OwnerId = l.OwnerId,
        OwnerName = ownerName,
        Status = l.Status,
        Remark = l.Remark,
        ConvertedAt = l.ConvertedAt,
        OpportunityId = l.Opportunity?.Id,
        OpportunityNo = l.Opportunity?.OppNo,
        CreatedAt = l.CreatedAt,
        UpdatedAt = l.UpdatedAt
    };
}
