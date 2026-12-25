using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Entities;
using EnterpriseServicePlatform.Domain.Enums;
using EnterpriseServicePlatform.DTOs;
using EnterpriseServicePlatform.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Controllers;

/// <summary>角色权限接口：角色 CRUD、权限树查询与角色权限配置，变更后立即清除权限缓存。</summary>
[ApiController]
[Route("api/sys/roles")]
public class SysRolesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IPermissionService _permissionService;
    private readonly IDataScopeService _dataScope;

    public SysRolesController(AppDbContext db, IPermissionService permissionService, IDataScopeService dataScope)
    {
        _db = db;
        _permissionService = permissionService;
        _dataScope = dataScope;
    }

    /// <summary>返回全部角色，附带用户数、权限数与权限 ID 集合（供权限树回显）。</summary>
    [HttpGet]
    [RequirePermission("sys:role:view")]
    public async Task<ApiResponse<List<RoleDto>>> GetAll()
        => ApiResponse.Ok(await LoadRolesAsync(null));

    /// <summary>返回完整菜单/按钮权限树。</summary>
    [HttpGet("permissions/tree")]
    [RequirePermission("sys:role:view")]
    public async Task<ApiResponse<List<PermissionNodeDto>>> GetPermissionTree()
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
        return ApiResponse.Ok(roots);
    }

    /// <summary>新增角色，角色编码全局唯一。</summary>
    [HttpPost]
    [RequirePermission("sys:role:manage")]
    [Audit("角色权限", "新增角色")]
    public async Task<ApiResponse<RoleDto>> Create([FromBody] SaveRoleRequest request)
    {
        await EnsureAllDataScopeAsync();
        var code = request.Code?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(code)) throw new BizException("请输入角色编码");
        if (await _db.SysRoles.AnyAsync(r => r.Code == code))
        {
            throw new BizException($"角色编码“{code}”已存在");
        }
        ValidateStatus(request.Status);
        var role = new SysRole
        {
            Code = code,
            Name = request.Name.Trim(),
            Description = Clean(request.Description),
            DataScope = request.DataScope ?? DataScope.SELF,
            Status = request.Status,
            CreatedAt = DateTime.Now
        };
        _db.SysRoles.Add(role);
        await _db.SaveChangesAsync();
        return ApiResponse.Ok((await LoadRolesAsync(role.Id)).First());
    }

    /// <summary>修改角色名称、描述与状态；超级管理员角色固定启用。</summary>
    [HttpPut("{id:int}")]
    [RequirePermission("sys:role:manage")]
    [Audit("角色权限", "修改角色")]
    public async Task<ApiResponse<RoleDto>> Update(int id, [FromBody] SaveRoleRequest request)
    {
        await EnsureAllDataScopeAsync();
        var role = await _db.SysRoles.FirstOrDefaultAsync(r => r.Id == id)
                   ?? throw BizException.NotFound("角色不存在");
        ValidateStatus(request.Status);
        if (IsAdminRole(role) && request.Status == 0)
        {
            throw new BizException("超级管理员角色不可停用");
        }
        role.Name = request.Name.Trim();
        role.Description = Clean(request.Description);
        role.DataScope = IsAdminRole(role) ? DataScope.ALL : (request.DataScope ?? role.DataScope);
        role.Status = IsAdminRole(role) ? 1 : request.Status;
        await _db.SaveChangesAsync();
        _permissionService.InvalidateRole(role.Id);
        return ApiResponse.Ok((await LoadRolesAsync(role.Id)).First());
    }

    /// <summary>删除未分配给任何用户且非超级管理员的角色。</summary>
    [HttpDelete("{id:int}")]
    [RequirePermission("sys:role:manage")]
    [Audit("角色权限", "删除角色")]
    public async Task<ApiResponse<object?>> Delete(int id)
    {
        await EnsureAllDataScopeAsync();
        var role = await _db.SysRoles.FirstOrDefaultAsync(r => r.Id == id)
                   ?? throw BizException.NotFound("角色不存在");
        if (IsAdminRole(role)) throw new BizException("超级管理员角色不可删除");
        if (await _db.SysUsers.AnyAsync(u => u.RoleId == id))
        {
            throw new BizException("该角色已分配给用户，无法删除，请先调整用户角色");
        }
        _db.SysRoles.Remove(role);
        await _db.SaveChangesAsync();
        _permissionService.InvalidateRole(id);
        return ApiResponse.Success();
    }

    /// <summary>覆盖保存角色权限集合；超级管理员固定拥有全部权限，不允许修改。</summary>
    [HttpPut("{id:int}/permissions")]
    [RequirePermission("sys:role:manage")]
    [Audit("角色权限", "配置角色权限")]
    public async Task<ApiResponse<RoleDto>> UpdatePermissions(int id, [FromBody] UpdateRolePermissionsRequest request)
    {
        await EnsureAllDataScopeAsync();
        var role = await _db.SysRoles.FirstOrDefaultAsync(r => r.Id == id)
                   ?? throw BizException.NotFound("角色不存在");
        if (IsAdminRole(role))
        {
            throw new BizException("超级管理员角色固定拥有全部权限，无需配置");
        }
        var ids = request.PermissionIds.Distinct().ToList();
        if (ids.Count > 0)
        {
            var existCount = await _db.SysPermissions.AsNoTracking().CountAsync(p => ids.Contains(p.Id));
            if (existCount != ids.Count)
            {
                throw new BizException("权限集合中包含无效的权限点，请刷新后重试");
            }
        }

        await using var tx = await _db.Database.BeginTransactionAsync();
        // 先删除旧关联并提交到同一事务，再插入新关联，避免复合主键在重插相同组合时发生主键冲突。
        await _db.SysRolePermissions.Where(rp => rp.RoleId == id).ExecuteDeleteAsync();
        _db.SysRolePermissions.AddRange(ids.Select(pid => new SysRolePermission { RoleId = id, PermissionId = pid }));
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        _permissionService.InvalidateRole(id);
        return ApiResponse.Ok((await LoadRolesAsync(id)).First());
    }

    /// <summary>加载角色列表并聚合用户数与权限 ID；roleId 为空时返回全部角色。</summary>
    private async Task<List<RoleDto>> LoadRolesAsync(int? roleId)
    {
        var roleQuery = _db.SysRoles.AsNoTracking().AsQueryable();
        if (roleId.HasValue) roleQuery = roleQuery.Where(r => r.Id == roleId.Value);
        var roles = await roleQuery.OrderBy(r => r.Id).ToListAsync();
        var userCounts = await _db.SysUsers.AsNoTracking()
            .GroupBy(u => u.RoleId)
            .Select(g => new { RoleId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.RoleId, x => x.Count);
        var links = await _db.SysRolePermissions.AsNoTracking().ToListAsync();
        return roles.Select(r =>
        {
            var permissionIds = links.Where(l => l.RoleId == r.Id).Select(l => l.PermissionId).OrderBy(x => x).ToList();
            return new RoleDto
            {
                Id = r.Id,
                Code = r.Code,
                Name = r.Name,
                Description = r.Description,
                DataScope = r.DataScope,
                Status = r.Status,
                CreatedAt = r.CreatedAt,
                UserCount = userCounts.GetValueOrDefault(r.Id),
                PermissionCount = permissionIds.Count,
                PermissionIds = permissionIds
            };
        }).ToList();
    }

    private static bool IsAdminRole(SysRole role) => string.Equals(role.Code, "ADMIN", StringComparison.OrdinalIgnoreCase);

    /// <summary>角色与权限配置属于全局安全配置，仅全部数据范围账号（老板/超级管理员）可修改。</summary>
    private async Task EnsureAllDataScopeAsync()
    {
        var scope = await _dataScope.GetCurrentAsync();
        if (!scope.IsAll)
        {
            throw new BizException("仅老板或超级管理员可维护角色与权限", 403);
        }
    }

    private static void ValidateStatus(int status)
    {
        if (status is not (0 or 1)) throw new BizException("角色状态仅支持启用(1)或停用(0)");
    }

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}
