using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Entities;
using EnterpriseServicePlatform.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Controllers;

/// <summary>系统用户接口：组织树筛选、用户 CRUD、角色分配、启停账号与重置密码。</summary>
[ApiController]
[Route("api/sys/users")]
public class SysUsersController : ControllerBase
{
    private const string DefaultPassword = "123456";
    private readonly AppDbContext _db;

    public SysUsersController(AppDbContext db)
    {
        _db = db;
    }

    /// <summary>分页查询用户；按部门筛选时自动包含所选部门的全部下级部门。</summary>
    [HttpGet]
    [RequirePermission("sys:user:view")]
    public async Task<ApiResponse<PageResult<UserDto>>> GetPaged([FromQuery] UserQuery query)
    {
        query.Normalize();
        var source = _db.SysUsers.AsNoTracking().Include(u => u.Role).Include(u => u.Dept).AsQueryable();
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

    /// <summary>新增用户；密码留空时使用默认密码 123456，并以 BCrypt 哈希存储。</summary>
    [HttpPost]
    [RequirePermission("sys:user:manage")]
    [Audit("用户管理", "新增用户")]
    public async Task<ApiResponse<UserDto>> Create([FromBody] CreateUserRequest request)
    {
        var username = request.Username.Trim();
        if (await _db.SysUsers.AnyAsync(u => u.Username == username))
        {
            throw new BizException($"用户名“{username}”已存在");
        }
        await EnsureDeptExistsAsync(request.DeptId);
        var role = await EnsureRoleExistsAsync(request.RoleId);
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

    /// <summary>修改用户资料、角色与状态；禁止禁用自己、修改自己的角色或移除最后一个启用的超级管理员。</summary>
    [HttpPut("{id:int}")]
    [RequirePermission("sys:user:manage")]
    [Audit("用户管理", "修改用户")]
    public async Task<ApiResponse<UserDto>> Update(int id, [FromBody] UpdateUserRequest request)
    {
        var user = await _db.SysUsers.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == id)
                   ?? throw BizException.NotFound("用户不存在");
        var currentUserId = User.GetUserId();
        ValidateStatus(request.Status);
        await EnsureDeptExistsAsync(request.DeptId);
        var role = await EnsureRoleExistsAsync(request.RoleId);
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
        return ApiResponse.Ok(await LoadUserDtoAsync(user.Id));
    }

    /// <summary>删除用户：不能删除自己或最后一个启用的超级管理员。</summary>
    [HttpDelete("{id:int}")]
    [RequirePermission("sys:user:manage")]
    [Audit("用户管理", "删除用户")]
    public async Task<ApiResponse<object?>> Delete(int id)
    {
        var user = await _db.SysUsers.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == id)
                   ?? throw BizException.NotFound("用户不存在");
        if (id == User.GetUserId()) throw new BizException("不能删除当前登录账号");
        if (string.Equals(user.Role?.Code, "ADMIN", StringComparison.OrdinalIgnoreCase))
        {
            await EnsureNotLastEnabledAdminAsync(id);
        }
        _db.SysUsers.Remove(user);
        await _db.SaveChangesAsync();
        return ApiResponse.Success();
    }

    /// <summary>把指定用户密码重置为默认密码 123456。</summary>
    [HttpPost("{id:int}/reset-password")]
    [RequirePermission("sys:user:manage")]
    [Audit("用户管理", "重置密码")]
    public async Task<ApiResponse<object?>> ResetPassword(int id)
    {
        var user = await _db.SysUsers.FirstOrDefaultAsync(u => u.Id == id)
                   ?? throw BizException.NotFound("用户不存在");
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

    private async Task<Domain.Entities.SysRole> EnsureRoleExistsAsync(int? roleId)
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
