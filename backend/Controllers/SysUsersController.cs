using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Entities;
using EnterpriseServicePlatform.Domain.Enums;
using EnterpriseServicePlatform.DTOs;
using EnterpriseServicePlatform.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Controllers;

/// <summary>系统用户接口：组织树筛选、用户 CRUD、角色分配、个人菜单权限、启停账号与重置密码。</summary>
[ApiController]
[Route("api/sys/users")]
public class SysUsersController : ControllerBase
{
    private const string DefaultPassword = "123456";
    private readonly AppDbContext _db;
    private readonly IDataScopeService _dataScope;
    private readonly IPermissionService _permissionService;

    public SysUsersController(AppDbContext db, IDataScopeService dataScope, IPermissionService permissionService)
    {
        _db = db;
        _dataScope = dataScope;
        _permissionService = permissionService;
    }

    /// <summary>分页查询用户；按部门筛选时自动包含所选部门的全部下级部门，并按当前账号数据范围过滤。</summary>
    [HttpGet]
    [RequirePermission("sys:user:view")]
    public async Task<ApiResponse<PageResult<UserDto>>> GetPaged([FromQuery] UserQuery query)
    {
        query.Normalize();
        var scope = await _dataScope.GetCurrentAsync();
        var source = _db.SysUsers.AsNoTracking().Include(u => u.Role).Include(u => u.Dept).AsQueryable();
        if (!scope.IsAll)
        {
            if (scope.IsSelfOnly)
            {
                source = source.Where(u => u.Id == scope.UserId);
            }
            else
            {
                var allowedDeptIds = scope.AllowedDeptIdList();
                source = source.Where(u => u.Id == scope.UserId || (u.DeptId != null && allowedDeptIds.Contains(u.DeptId.Value)));
            }
        }
        var keyword = query.Keyword?.Trim();
        if (!string.IsNullOrEmpty(keyword))
        {
            source = source.Where(u => u.Username.Contains(keyword) || u.RealName.Contains(keyword)
                                       || (u.Email != null && u.Email.Contains(keyword))
                                       || (u.Phone != null && u.Phone.Contains(keyword)));
        }
        if (query.DeptId.HasValue)
        {
            var deptIds = await LoadDeptWithDescendantsAsync(query.DeptId.Value);
            source = source.Where(u => u.DeptId != null && deptIds.Contains(u.DeptId.Value));
        }
        if (query.Status.HasValue) source = source.Where(u => u.Status == query.Status.Value);
        if (query.RoleId.HasValue) source = source.Where(u => u.RoleId == query.RoleId.Value);

        var total = await source.LongCountAsync();
        var users = await source.OrderBy(u => u.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync();
        return ApiResponse.Ok(new PageResult<UserDto>
        {
            Items = users.Select(ToDto).ToList(),
            Total = total,
            Page = query.Page,
            PageSize = query.PageSize
        });
    }

    /// <summary>返回完整菜单/按钮权限树，供用户个人权限配置使用。</summary>
    [HttpGet("permission-tree")]
    [RequirePermission("sys:user:view")]
    public async Task<ApiResponse<List<PermissionNodeDto>>> GetPermissionTree()
        => ApiResponse.Ok(await BuildPermissionTreeAsync());

    /// <summary>读取指定用户的角色继承权限与个人追加/移除权限，供“菜单权限”配置回显。</summary>
    [HttpGet("{id:int}/permissions")]
    [RequirePermission("sys:user:view")]
    public async Task<ApiResponse<UserPermissionConfigDto>> GetUserPermissions(int id)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var user = await _db.SysUsers.AsNoTracking().Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == id)
                   ?? throw BizException.NotFound("用户不存在");
        await EnsureUserManageableAsync(user, scope);
        return ApiResponse.Ok(await BuildUserPermissionConfigAsync(user));
    }

    /// <summary>保存指定用户的个人菜单权限覆盖（ALLOW 追加、DENY 移除）；保存后立即清除其权限缓存。</summary>
    [HttpPut("{id:int}/permissions")]
    [RequirePermission("sys:user:manage")]
    [Audit("用户管理", "配置用户菜单权限")]
    public async Task<ApiResponse<UserPermissionConfigDto>> UpdateUserPermissions(int id, [FromBody] UpdateUserPermissionsRequest request)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var user = await _db.SysUsers.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == id)
                   ?? throw BizException.NotFound("用户不存在");
        await EnsureUserManageableAsync(user, scope);
        if (string.Equals(user.Role?.Code, "ADMIN", StringComparison.OrdinalIgnoreCase))
        {
            throw new BizException("超级管理员固定拥有全部权限，无需配置个人菜单权限");
        }

        var denyIds = request.DenyPermissionIds.Distinct().ToList();
        // 自动补齐 ALLOW 权限点的祖先菜单权限码，与角色权限树的父子关联保持一致；DENY 优先。
        var permissionRows = await _db.SysPermissions.AsNoTracking()
            .Select(p => new { p.Id, p.ParentId, p.Code })
            .ToListAsync();
        var parentById = permissionRows.ToDictionary(p => p.Id, p => p.ParentId);
        var allowSet = new HashSet<int>(request.AllowPermissionIds.Distinct());
        var expandQueue = new Queue<int>(allowSet);
        while (expandQueue.Count > 0)
        {
            var currentId = expandQueue.Dequeue();
            if (parentById.TryGetValue(currentId, out var parentId) && parentId.HasValue && allowSet.Add(parentId.Value))
            {
                expandQueue.Enqueue(parentId.Value);
            }
        }
        allowSet.ExceptWith(denyIds);
        var allowIds = allowSet.ToList();
        var allIds = allowIds.Concat(denyIds).Distinct().ToList();
        if (allIds.Count > 0)
        {
            var permissions = permissionRows.Where(p => allIds.Contains(p.Id)).Select(p => new { p.Id, p.Code }).ToList();
            if (permissions.Count != allIds.Count)
            {
                throw new BizException("权限集合中包含无效的权限点，请刷新后重试");
            }
            if (!scope.IsAll)
            {
                var myCodes = (await _permissionService.GetUserPermissionCodesAsync(scope.UserId))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (permissions.Any(p => !myCodes.Contains(p.Code)))
                {
                    throw new BizException("不能配置超出自身权限范围的菜单权限", 403);
                }
            }
        }

        await using var tx = await _db.Database.BeginTransactionAsync();
        await _db.SysUserPermissions.Where(up => up.UserId == id).ExecuteDeleteAsync();
        _db.SysUserPermissions.AddRange(allowIds.Select(pid => new SysUserPermission
        {
            UserId = id,
            PermissionId = pid,
            Effect = PermissionEffect.ALLOW
        }));
        _db.SysUserPermissions.AddRange(denyIds.Select(pid => new SysUserPermission
        {
            UserId = id,
            PermissionId = pid,
            Effect = PermissionEffect.DENY
        }));
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        _permissionService.InvalidateUser(id);
        return ApiResponse.Ok(await BuildUserPermissionConfigAsync(user));
    }

    /// <summary>新增用户；密码留空时使用默认密码 123456，并以 BCrypt 哈希存储。</summary>
    [HttpPost]
    [RequirePermission("sys:user:manage")]
    [Audit("用户管理", "新增用户")]
    public async Task<ApiResponse<UserDto>> Create([FromBody] CreateUserRequest request)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var username = request.Username.Trim();
        if (await _db.SysUsers.AnyAsync(u => u.Username == username))
        {
            throw new BizException($"用户名“{username}”已存在");
        }
        await EnsureDeptExistsAsync(request.DeptId);
        await EnsureDeptAssignableAsync(request.DeptId, scope);
        var role = await EnsureRoleExistsAsync(request.RoleId);
        await EnsureRoleAssignableAsync(role, scope);
        ValidateStatus(request.Status);
        var realName = NormalizeRealName(request.RealName);
        var password = string.IsNullOrWhiteSpace(request.Password) ? DefaultPassword : request.Password;
        if (password.Length < 6) throw new BizException("密码长度需为 6-64 位");

        var user = new SysUser
        {
            Username = username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            RealName = realName,
            DeptId = request.DeptId,
            Email = Clean(request.Email),
            Phone = Clean(request.Phone),
            RoleId = role.Id,
            Status = request.Status,
            CreatedAt = DateTime.Now
        };
        _db.SysUsers.Add(user);
        await _db.SaveChangesAsync();
        return ApiResponse.Ok(await LoadUserDtoAsync(user.Id));
    }

    /// <summary>修改用户资料、角色与状态；禁止越权管理、禁用自己、修改自己的角色或移除最后一个启用的超级管理员。</summary>
    [HttpPut("{id:int}")]
    [RequirePermission("sys:user:manage")]
    [Audit("用户管理", "修改用户")]
    public async Task<ApiResponse<UserDto>> Update(int id, [FromBody] UpdateUserRequest request)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var user = await _db.SysUsers.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == id)
                   ?? throw BizException.NotFound("用户不存在");
        await EnsureUserManageableAsync(user, scope);
        var currentUserId = User.GetUserId();
        ValidateStatus(request.Status);
        await EnsureDeptExistsAsync(request.DeptId);
        await EnsureDeptAssignableAsync(request.DeptId, scope);
        var role = await EnsureRoleExistsAsync(request.RoleId);
        await EnsureRoleAssignableAsync(role, scope);
        var realName = NormalizeRealName(request.RealName);

        if (id == currentUserId && request.Status == 0)
        {
            throw new BizException("不能禁用当前登录账号");
        }
        if (id == currentUserId && request.RoleId != user.RoleId)
        {
            throw new BizException("不能修改当前登录账号的角色，请由其他管理员操作");
        }
        var wasEnabledAdmin = string.Equals(user.Role?.Code, "ADMIN", StringComparison.OrdinalIgnoreCase) && user.Status == 1;
        var remainsEnabledAdmin = string.Equals(role.Code, "ADMIN", StringComparison.OrdinalIgnoreCase) && request.Status == 1;
        if (wasEnabledAdmin && !remainsEnabledAdmin)
        {
            await EnsureNotLastEnabledAdminAsync(id);
        }

        user.RealName = realName;
        user.DeptId = request.DeptId;
        user.Email = Clean(request.Email);
        user.Phone = Clean(request.Phone);
        user.RoleId = role.Id;
        user.Status = request.Status;
        await _db.SaveChangesAsync();
        _permissionService.InvalidateUser(user.Id);
        return ApiResponse.Ok(await LoadUserDtoAsync(user.Id));
    }

    /// <summary>删除用户：不能删除自己、越权删除或删除最后一个启用的超级管理员。</summary>
    [HttpDelete("{id:int}")]
    [RequirePermission("sys:user:manage")]
    [Audit("用户管理", "删除用户")]
    public async Task<ApiResponse<object?>> Delete(int id)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var user = await _db.SysUsers.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == id)
                   ?? throw BizException.NotFound("用户不存在");
        await EnsureUserManageableAsync(user, scope);
        if (id == User.GetUserId()) throw new BizException("不能删除当前登录账号");
        if (string.Equals(user.Role?.Code, "ADMIN", StringComparison.OrdinalIgnoreCase))
        {
            await EnsureNotLastEnabledAdminAsync(id);
        }
        _db.SysUsers.Remove(user);
        await _db.SaveChangesAsync();
        _permissionService.InvalidateUser(id);
        return ApiResponse.Success();
    }

    /// <summary>把指定用户密码重置为默认密码 123456。</summary>
    [HttpPost("{id:int}/reset-password")]
    [RequirePermission("sys:user:manage")]
    [Audit("用户管理", "重置密码")]
    public async Task<ApiResponse<object?>> ResetPassword(int id)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var user = await _db.SysUsers.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == id)
                   ?? throw BizException.NotFound("用户不存在");
        await EnsureUserManageableAsync(user, scope);
        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(DefaultPassword);
        await _db.SaveChangesAsync();
        return ApiResponse.Success("密码已重置为 123456");
    }

    /// <summary>确认除 excludeUserId 之外仍至少存在一个启用的超级管理员。</summary>
    private async Task EnsureNotLastEnabledAdminAsync(int excludeUserId)
    {
        var hasOther = await _db.SysUsers.AsNoTracking()
            .Where(u => u.Id != excludeUserId && u.Status == 1)
            .Join(_db.SysRoles.AsNoTracking(), u => u.RoleId, r => r.Id, (u, r) => r.Code)
            .AnyAsync(code => code == "ADMIN");
        if (!hasOther) throw new BizException("系统至少需要保留一个启用的超级管理员");
    }

    private async Task<SysRole> EnsureRoleExistsAsync(int? roleId)
    {
        if (roleId is null) throw new BizException("请选择角色");
        return await _db.SysRoles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == roleId.Value)
               ?? throw new BizException("所选角色不存在");
    }

    private async Task EnsureDeptExistsAsync(int? deptId)
    {
        if (deptId is null) return;
        if (!await _db.SysDepartments.AsNoTracking().AnyAsync(d => d.Id == deptId.Value))
        {
            throw new BizException("所选部门不存在");
        }
    }

    /// <summary>非全局数据范围账号只能把用户放在自身数据范围内的部门。</summary>
    private Task EnsureDeptAssignableAsync(int? deptId, DataScopeContext scope)
    {
        if (scope.IsAll) return Task.CompletedTask;
        if (deptId is null || !scope.AllowedDeptIds.Contains(deptId.Value))
        {
            throw new BizException("所选部门不在当前账号的数据范围内", 403);
        }
        return Task.CompletedTask;
    }

    /// <summary>非全局数据范围账号不能分配全局范围角色（如老板/超级管理员），防止越权提权。</summary>
    private Task EnsureRoleAssignableAsync(SysRole role, DataScopeContext scope)
    {
        if (scope.IsAll) return Task.CompletedTask;
        if (string.Equals(role.Code, "ADMIN", StringComparison.OrdinalIgnoreCase) || role.DataScope == DataScope.ALL)
        {
            throw new BizException("仅老板或超级管理员可分配全局数据范围角色", 403);
        }
        return Task.CompletedTask;
    }

    /// <summary>校验目标用户是否在当前账号可管理的范围内，且不能越权管理全局范围账号。</summary>
    private Task EnsureUserManageableAsync(SysUser user, DataScopeContext scope)
    {
        if (!scope.CanAccessUser(user.Id, user.DeptId))
        {
            throw new BizException("该用户不在当前账号的数据范围内", 403);
        }
        if (!scope.IsAll && user.Role is not null
            && (string.Equals(user.Role.Code, "ADMIN", StringComparison.OrdinalIgnoreCase) || user.Role.DataScope == DataScope.ALL))
        {
            throw new BizException("仅老板或超级管理员可管理全局数据范围账号", 403);
        }
        return Task.CompletedTask;
    }

    private async Task<List<PermissionNodeDto>> BuildPermissionTreeAsync()
    {
        var perms = await _db.SysPermissions.AsNoTracking().OrderBy(p => p.SortOrder).ThenBy(p => p.Id).ToListAsync();
        var nodes = perms.ToDictionary(p => p.Id, p => new PermissionNodeDto
        {
            Id = p.Id,
            ParentId = p.ParentId,
            Code = p.Code,
            Name = p.Name,
            Type = p.Type,
            RoutePath = p.RoutePath,
            SortOrder = p.SortOrder
        });
        var roots = new List<PermissionNodeDto>();
        foreach (var perm in perms)
        {
            if (perm.ParentId.HasValue && nodes.TryGetValue(perm.ParentId.Value, out var parent))
            {
                parent.Children.Add(nodes[perm.Id]);
            }
            else
            {
                roots.Add(nodes[perm.Id]);
            }
        }
        return roots;
    }

    private async Task<UserPermissionConfigDto> BuildUserPermissionConfigAsync(SysUser user)
    {
        var role = user.Role ?? await _db.SysRoles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == user.RoleId);
        var rolePermissionIds = role is not null && string.Equals(role.Code, "ADMIN", StringComparison.OrdinalIgnoreCase)
            ? await _db.SysPermissions.AsNoTracking().Select(p => p.Id).ToListAsync()
            : await _db.SysRolePermissions.AsNoTracking()
                .Where(rp => rp.RoleId == user.RoleId)
                .Select(rp => rp.PermissionId)
                .ToListAsync();
        var overrides = await _db.SysUserPermissions.AsNoTracking()
            .Where(up => up.UserId == user.Id)
            .ToListAsync();
        return new UserPermissionConfigDto
        {
            UserId = user.Id,
            Username = user.Username,
            RealName = user.RealName,
            RoleId = user.RoleId,
            RoleName = role?.Name ?? string.Empty,
            RoleCode = role?.Code ?? string.Empty,
            RoleDataScope = role?.DataScope ?? DataScope.SELF,
            RolePermissionIds = rolePermissionIds.OrderBy(id => id).ToList(),
            AllowPermissionIds = overrides.Where(x => x.Effect == PermissionEffect.ALLOW).Select(x => x.PermissionId).OrderBy(id => id).ToList(),
            DenyPermissionIds = overrides.Where(x => x.Effect == PermissionEffect.DENY).Select(x => x.PermissionId).OrderBy(id => id).ToList()
        };
    }

    private static string NormalizeRealName(string? realName)
    {
        var value = realName?.Trim() ?? string.Empty;
        if (value.Length < 2) throw new BizException("姓名至少需要 2 个字符");
        if (value.Length > 50) throw new BizException("姓名不能超过 50 个字符");
        return value;
    }

    private static void ValidateStatus(int status)
    {
        if (status is not (0 or 1)) throw new BizException("用户状态仅支持启用(1)或禁用(0)");
    }

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>返回指定部门及其全部后代部门的 ID 集合，用于树形组织筛选。</summary>
    private async Task<List<int>> LoadDeptWithDescendantsAsync(int rootId)
    {
        var all = await _db.SysDepartments.AsNoTracking().Select(d => new { d.Id, d.ParentId }).ToListAsync();
        if (all.All(d => d.Id != rootId)) return new List<int>();
        var result = new HashSet<int> { rootId };
        var queue = new Queue<int>();
        queue.Enqueue(rootId);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var child in all.Where(d => d.ParentId == current).Select(d => d.Id))
            {
                if (result.Add(child)) queue.Enqueue(child);
            }
        }
        return result.ToList();
    }

    private async Task<UserDto> LoadUserDtoAsync(int id)
    {
        var user = await _db.SysUsers.AsNoTracking().Include(u => u.Role).Include(u => u.Dept)
            .FirstOrDefaultAsync(u => u.Id == id) ?? throw BizException.NotFound("用户不存在");
        return ToDto(user);
    }

    private static UserDto ToDto(SysUser u) => new()
    {
        Id = u.Id,
        Username = u.Username,
        RealName = u.RealName,
        DeptId = u.DeptId,
        DeptName = u.Dept?.Name,
        RoleId = u.RoleId,
        RoleCode = u.Role?.Code,
        RoleName = u.Role?.Name,
        Email = u.Email,
        Phone = u.Phone,
        Status = u.Status,
        LastLoginAt = u.LastLoginAt,
        CreatedAt = u.CreatedAt
    };
}
