using System.Text.RegularExpressions;
using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Entities;
using EnterpriseServicePlatform.Domain.Enums;
using EnterpriseServicePlatform.DTOs;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Services;

/// <summary>客户档案服务：维护客户 CRUD、授信额度约束，并实时汇总历史订单与授信占用。</summary>
public class CustomerService
{
    private static readonly SemaphoreSlim CodeLock = new(1, 1);
    private readonly AppDbContext _db;
    private readonly IDataScopeService _dataScope;

    public CustomerService(AppDbContext db, IDataScopeService dataScope)
    {
        _db = db;
        _dataScope = dataScope;
    }

    /// <summary>分页查询客户，附带每户历史订单数、累计订单额、进行中占用额度与可用额度，并按数据范围过滤。</summary>
    public async Task<PageResult<CustomerDto>> GetPagedAsync(CustomerQuery query)
    {
        query.Normalize();
        var scope = await _dataScope.GetCurrentAsync();
        var source = _db.BizCustomers.AsNoTracking().AsQueryable();
        if (!scope.IsAll)
        {
            var allowedDeptIds = scope.AllowedDeptIdList();
            source = scope.IsSelfOnly
                ? source.Where(c => c.OwnerId == scope.UserId)
                : source.Where(c => c.OwnerId == scope.UserId || (c.OwnerDeptId != null && allowedDeptIds.Contains(c.OwnerDeptId.Value)));
        }
        var keyword = query.Keyword?.Trim();
        if (!string.IsNullOrEmpty(keyword))
        {
            source = source.Where(c => c.CustomerCode.Contains(keyword) || c.Name.Contains(keyword)
                                       || (c.ContactName != null && c.ContactName.Contains(keyword))
                                       || (c.ContactPhone != null && c.ContactPhone.Contains(keyword)));
        }
        if (query.Level.HasValue) source = source.Where(c => c.Level == query.Level.Value);
        if (query.Status.HasValue) source = source.Where(c => c.Status == query.Status.Value);

        var total = await source.LongCountAsync();
        var customers = await source.OrderBy(c => c.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync();
        var stats = await LoadOrderStatsAsync(customers.Select(c => c.Id).ToList());

        return new PageResult<CustomerDto>
        {
            Items = customers.Select(c => ToDto(c, stats.GetValueOrDefault(c.Id))).ToList(),
            Total = total,
            Page = query.Page,
            PageSize = query.PageSize
        };
    }

    /// <summary>返回数据范围内的客户下拉选项（含停用客户），并实时计算授信占用，供订单表单选择与额度提示。</summary>
    public async Task<List<CustomerOptionDto>> GetOptionsAsync()
    {
        var scope = await _dataScope.GetCurrentAsync();
        var source = _db.BizCustomers.AsNoTracking().AsQueryable();
        if (!scope.IsAll)
        {
            var allowedDeptIds = scope.AllowedDeptIdList();
            source = scope.IsSelfOnly
                ? source.Where(c => c.OwnerId == scope.UserId)
                : source.Where(c => c.OwnerId == scope.UserId || (c.OwnerDeptId != null && allowedDeptIds.Contains(c.OwnerDeptId.Value)));
        }
        var customers = await source.OrderByDescending(c => c.Status).ThenBy(c => c.Id).ToListAsync();
        var stats = await LoadOrderStatsAsync(customers.Select(c => c.Id).ToList());
        return customers.Select(c =>
        {
            var s = stats.GetValueOrDefault(c.Id);
            return new CustomerOptionDto
            {
                Id = c.Id,
                CustomerCode = c.CustomerCode,
                Name = c.Name,
                Level = c.Level,
                CreditLimit = c.CreditLimit,
                ActiveOrderAmount = s.Active,
                AvailableCredit = Math.Max(0, c.CreditLimit - s.Active),
                Status = c.Status
            };
        }).ToList();
    }

    /// <summary>新增客户；客户编号留空时按 CUS-001 规则自动递增生成。</summary>
    public async Task<CustomerDto> CreateAsync(SaveCustomerRequest request)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var name = NormalizeName(request.Name);
        var level = request.Level ?? throw new BizException("请选择客户等级");
        ValidateCreditLimit(request.CreditLimit);
        var status = request.Status ?? 1;
        ValidateStatus(status);

        var customer = await WithCodeLockAsync(async () =>
        {
            var code = request.CustomerCode?.Trim();
            if (string.IsNullOrEmpty(code))
            {
                code = await GenerateCodeAsync();
            }
            else
            {
                if (!Regex.IsMatch(code, "^[A-Za-z0-9_-]{2,50}$"))
                    throw new BizException("客户编号需为 2-50 位字母、数字、下划线或连字符");
                if (await _db.BizCustomers.AnyAsync(c => c.CustomerCode == code))
                    throw new BizException($"客户编号“{code}”已存在");
            }

            var entity = new BizCustomer
            {
                CustomerCode = code,
                Name = name,
                Level = level,
                ContactName = Clean(request.ContactName),
                ContactPhone = Clean(request.ContactPhone),
                CreditLimit = request.CreditLimit,
                Status = status,
                OwnerId = scope.UserId > 0 ? scope.UserId : null,
                OwnerDeptId = scope.DeptId,
                CreatedAt = DateTime.Now
            };
            _db.BizCustomers.Add(entity);
            await _db.SaveChangesAsync();
            return entity;
        });
        return ToDto(customer, default);
    }

    /// <summary>修改客户资料；授信额度不得低于进行中订单占用额度，存在进行中订单时不可停用。</summary>
    public async Task<CustomerDto> UpdateAsync(int id, SaveCustomerRequest request)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var customer = await _db.BizCustomers.FirstOrDefaultAsync(c => c.Id == id)
                       ?? throw BizException.NotFound("客户不存在");
        if (customer.OwnerId.HasValue)
        {
            scope.EnsureAccess(customer.OwnerId.Value, customer.OwnerDeptId, "客户");
        }
        else if (!scope.IsAll)
        {
            throw new BizException("无权访问该客户（不在当前账号的数据范围内）", 403);
        }
        var name = NormalizeName(request.Name);
        var level = request.Level ?? throw new BizException("请选择客户等级");
        ValidateCreditLimit(request.CreditLimit);
        var status = request.Status ?? customer.Status;
        ValidateStatus(status);

        var stats = (await LoadOrderStatsAsync(new List<int> { id })).GetValueOrDefault(id);
        if (request.CreditLimit < stats.Active)
        {
            throw new BizException($"授信额度不能低于当前已占用额度 ¥{stats.Active:N2}");
        }
        if (customer.Status == 1 && status == 0 && stats.Active > 0)
        {
            throw new BizException("该客户存在进行中的订单，结清或取消后再停用");
        }

        customer.Name = name;
        customer.Level = level;
        customer.ContactName = Clean(request.ContactName);
        customer.ContactPhone = Clean(request.ContactPhone);
        customer.CreditLimit = request.CreditLimit;
        customer.Status = status;
        await _db.SaveChangesAsync();
        return ToDto(customer, stats);
    }

    /// <summary>删除没有任何订单记录的客户；存在关联订单时要求改用停用。</summary>
    public async Task DeleteAsync(int id)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var customer = await _db.BizCustomers.FirstOrDefaultAsync(c => c.Id == id)
                       ?? throw BizException.NotFound("客户不存在");
        if (customer.OwnerId.HasValue)
        {
            scope.EnsureAccess(customer.OwnerId.Value, customer.OwnerDeptId, "客户");
        }
        else if (!scope.IsAll)
        {
            throw new BizException("无权访问该客户（不在当前账号的数据范围内）", 403);
        }
        if (await _db.BizOrders.AnyAsync(o => o.CustomerId == id))
        {
            throw new BizException("该客户存在关联订单，无法删除，请改为停用");
        }
        _db.BizCustomers.Remove(customer);
        await _db.SaveChangesAsync();
    }

    /// <summary>批量聚合客户的订单数与金额：OrderCount/Total 排除已取消订单，Active 统计待处理与处理中订单。</summary>
    private async Task<Dictionary<int, (int Count, decimal Total, decimal Active)>> LoadOrderStatsAsync(List<int> customerIds)
    {
        if (customerIds.Count == 0) return new Dictionary<int, (int, decimal, decimal)>();
        var rows = await _db.BizOrders.AsNoTracking()
            .Where(o => customerIds.Contains(o.CustomerId))
            .GroupBy(o => o.CustomerId)
            .Select(g => new
            {
                CustomerId = g.Key,
                Count = g.Count(o => o.Status != OrderStatus.CANCELLED),
                Total = g.Sum(o => o.Status == OrderStatus.CANCELLED ? 0m : o.Amount),
                Active = g.Sum(o => o.Status == OrderStatus.PENDING || o.Status == OrderStatus.PROCESSING ? o.Amount : 0m)
            })
            .ToListAsync();
        return rows.ToDictionary(r => r.CustomerId, r => (r.Count, r.Total, r.Active));
    }

    private static CustomerDto ToDto(BizCustomer c, (int Count, decimal Total, decimal Active) stats) => new()
    {
        Id = c.Id,
        CustomerCode = c.CustomerCode,
        Name = c.Name,
        Level = c.Level,
        ContactName = c.ContactName,
        ContactPhone = c.ContactPhone,
        CreditLimit = c.CreditLimit,
        Status = c.Status,
        CreatedAt = c.CreatedAt,
        OrderCount = stats.Count,
        TotalOrderAmount = stats.Total,
        ActiveOrderAmount = stats.Active,
        AvailableCredit = Math.Max(0, c.CreditLimit - stats.Active)
    };

    private async Task<T> WithCodeLockAsync<T>(Func<Task<T>> action)
    {
        await CodeLock.WaitAsync();
        try
        {
            return await action();
        }
        finally
        {
            CodeLock.Release();
        }
    }

    /// <summary>按现有 CUS-xxx 编号的最大数字后缀递增生成新客户编号。</summary>
    private async Task<string> GenerateCodeAsync()
    {
        var codes = await _db.BizCustomers.AsNoTracking()
            .Where(c => c.CustomerCode.StartsWith("CUS-"))
            .Select(c => c.CustomerCode)
            .ToListAsync();
        var max = codes.Select(code => int.TryParse(code[4..], out var n) ? n : 0).DefaultIfEmpty(0).Max();
        return $"CUS-{(max + 1):D3}";
    }

    private static string NormalizeName(string? name)
    {
        var value = name?.Trim() ?? string.Empty;
        if (value.Length < 2) throw new BizException("客户名称至少需要 2 个字符");
        if (value.Length > 150) throw new BizException("客户名称不能超过 150 个字符");
        return value;
    }

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static void ValidateCreditLimit(decimal limit)
    {
        if (limit < 0) throw new BizException("授信额度不能为负数");
        if (limit > 999_999_999_999.99m) throw new BizException("授信额度超出允许范围");
    }

    private static void ValidateStatus(int status)
    {
        if (status is not (0 or 1)) throw new BizException("客户状态仅支持启用(1)或停用(0)");
    }
}
