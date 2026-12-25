using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Services;

/// <summary>解析后的数据范围：数据范围由角色 DataScope 与用户所在部门共同决定。</summary>
public sealed class DataScopeContext
{
    public int UserId { get; init; }
    public int? DeptId { get; init; }
    public DataScope Scope { get; init; } = DataScope.SELF;
    /// <summary>当前账号可访问的部门集合（含本部门/下属部门）；SELF 时为空。</summary>
    public HashSet<int> AllowedDeptIds { get; init; } = new();

    public bool IsAll => Scope == DataScope.ALL;
    public bool IsSelfOnly => Scope == DataScope.SELF;

    public List<int> AllowedDeptIdList() => AllowedDeptIds.ToList();

    /// <summary>判断当前账号是否可访问归属于指定负责人/部门的业务数据。</summary>
    public bool CanAccess(int ownerId, int? ownerDeptId)
    {
        if (IsAll || ownerId == UserId) return true;
        return !IsSelfOnly && ownerDeptId.HasValue && AllowedDeptIds.Contains(ownerDeptId.Value);
    }

    /// <summary>判断指定用户是否在当前账号的数据范围内（用于选择负责人、绩效目标员工等场景）。</summary>
    public bool CanAccessUser(int userId, int? userDeptId)
    {
        if (IsAll || userId == UserId) return true;
        return !IsSelfOnly && userDeptId.HasValue && AllowedDeptIds.Contains(userDeptId.Value);
    }

    /// <summary>不在数据范围内时抛出 403，避免按 ID 访问或修改他人数据。</summary>
    public void EnsureAccess(int ownerId, int? ownerDeptId, string resourceName)
    {
        if (!CanAccess(ownerId, ownerDeptId))
        {
            throw new BizException($"无权访问该{resourceName}（不在当前账号的数据范围内）", 403);
        }
    }

    /// <summary>校验目标负责人是否可被当前账号分配。</summary>
    public void EnsureAssignable(int ownerId, int? ownerDeptId, string resourceName)
    {
        if (!CanAccessUser(ownerId, ownerDeptId))
        {
            throw new BizException($"不能将{resourceName}归属到当前数据范围之外的用户", 403);
        }
    }
}

/// <summary>数据范围读取服务：结合当前登录用户、角色 DataScope 与部门树计算可见部门集合。</summary>
public interface IDataScopeService
{
    /// <summary>读取当前登录请求的数据范围；无登录态时按最小范围 SELF 处理。</summary>
    Task<DataScopeContext> GetCurrentAsync();

    /// <summary>读取指定用户的数据范围。</summary>
    Task<DataScopeContext> GetForUserAsync(int userId);
}

/// <summary>IDataScopeService 默认实现；每次请求按数据库实时状态解析，角色/部门调整后立即生效。</summary>
public class DataScopeService : IDataScopeService
{
    private readonly AppDbContext _db;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public DataScopeService(AppDbContext db, IHttpContextAccessor httpContextAccessor)
    {
        _db = db;
        _httpContextAccessor = httpContextAccessor;
    }

    public async Task<DataScopeContext> GetCurrentAsync()
    {
        var userId = _httpContextAccessor.HttpContext?.User.GetUserId() ?? 0;
        if (userId <= 0)
        {
            return new DataScopeContext { UserId = 0, Scope = DataScope.SELF };
        }
        return await GetForUserAsync(userId);
    }

    public async Task<DataScopeContext> GetForUserAsync(int userId)
    {
        var user = await _db.SysUsers.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new
            {
                u.Id,
                u.DeptId,
                u.Status,
                RoleCode = u.Role != null ? u.Role.Code : null,
                RoleStatus = u.Role != null ? u.Role.Status : 0,
                RoleScope = u.Role != null ? u.Role.DataScope : DataScope.SELF
            })
            .FirstOrDefaultAsync();
        if (user is null || user.Status != 1 || user.RoleStatus != 1)
        {
            return new DataScopeContext { UserId = userId, Scope = DataScope.SELF };
        }

        // 超级管理员固定为全部数据范围，避免误配置导致系统无人可管理。
        var scope = string.Equals(user.RoleCode, "ADMIN", StringComparison.OrdinalIgnoreCase)
            ? DataScope.ALL
            : user.RoleScope;
        if (scope == DataScope.ALL)
        {
            return new DataScopeContext { UserId = userId, DeptId = user.DeptId, Scope = DataScope.ALL };
        }
        if (user.DeptId is null || scope == DataScope.SELF)
        {
            return new DataScopeContext { UserId = userId, DeptId = user.DeptId, Scope = DataScope.SELF };
        }

        var deptId = user.DeptId.Value;
        if (scope == DataScope.DEPT)
        {
            return new DataScopeContext
            {
                UserId = userId,
                DeptId = deptId,
                Scope = scope,
                AllowedDeptIds = new HashSet<int> { deptId }
            };
        }

        // DEPT_AND_CHILDREN：沿 ParentId 向下收集自身及全部下级部门，避免依赖历史数据是否已回填 Path。
        var departments = await _db.SysDepartments.AsNoTracking()
            .Select(d => new { d.Id, d.ParentId })
            .ToListAsync();
        var allowed = new HashSet<int> { deptId };
        var queue = new Queue<int>();
        queue.Enqueue(deptId);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var child in departments.Where(d => d.ParentId == current).Select(d => d.Id))
            {
                if (allowed.Add(child)) queue.Enqueue(child);
            }
        }
        return new DataScopeContext
        {
            UserId = userId,
            DeptId = deptId,
            Scope = scope,
            AllowedDeptIds = allowed
        };
    }
}
