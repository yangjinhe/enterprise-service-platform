using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Entities;
using EnterpriseServicePlatform.Domain.Enums;
using EnterpriseServicePlatform.DTOs;
using EnterpriseServicePlatform.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Controllers;

/// <summary>组织架构接口：部门树数据、增删改，带层级、物化路径、类型与用户占用保护。</summary>
[ApiController]
[Route("api/sys/departments")]
public class SysDepartmentsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IDataScopeService _dataScope;

    public SysDepartmentsController(AppDbContext db, IDataScopeService dataScope)
    {
        _db = db;
        _dataScope = dataScope;
    }

    /// <summary>返回全部部门（按排序号、ID 升序），附带直属用户数。</summary>
    [HttpGet]
    [RequirePermission("sys:user:view")]
    public async Task<ApiResponse<List<DepartmentDto>>> GetAll()
    {
        var depts = await _db.SysDepartments.AsNoTracking().OrderBy(d => d.SortOrder).ThenBy(d => d.Id).ToListAsync();
        var counts = await _db.SysUsers.AsNoTracking().Where(u => u.DeptId != null)
            .GroupBy(u => u.DeptId!.Value)
            .Select(g => new { DeptId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.DeptId, x => x.Count);
        return ApiResponse.Ok(depts.Select(d => ToDto(d, counts.GetValueOrDefault(d.Id))).ToList());
    }

    /// <summary>新增部门，同级下不允许重名，父部门必须存在，并生成物化路径。</summary>
    [HttpPost]
    [RequirePermission("sys:dept:manage")]
    [Audit("组织管理", "新增部门")]
    public async Task<ApiResponse<DepartmentDto>> Create([FromBody] SaveDepartmentRequest request)
    {
        await EnsureAllDataScopeAsync();
        var name = request.Name.Trim();
        ValidateStatus(request.Status);
        await EnsureParentValidAsync(request.ParentId, selfId: null);
        await EnsureSiblingNameUniqueAsync(request.ParentId, name, selfId: null);
        await EnsureLeaderValidAsync(request.LeaderUserId);
        var parentPath = await LoadParentPathAsync(request.ParentId);

        var dept = new SysDepartment
        {
            ParentId = request.ParentId,
            Name = name,
            Leader = Clean(request.Leader),
            LeaderUserId = request.LeaderUserId,
            Type = request.Type ?? DepartmentType.DEPARTMENT,
            Path = "/",
            SortOrder = request.SortOrder,
            Status = request.Status,
            CreatedAt = DateTime.Now
        };
        _db.SysDepartments.Add(dept);
        await _db.SaveChangesAsync();
        dept.Path = $"{parentPath}{dept.Id}/";
        await _db.SaveChangesAsync();
        return ApiResponse.Ok(ToDto(dept, 0));
    }

    /// <summary>修改部门；禁止把部门挂到自己或自己的后代节点下形成环，并同步重算子树物化路径。</summary>
    [HttpPut("{id:int}")]
    [RequirePermission("sys:dept:manage")]
    [Audit("组织管理", "修改部门")]
    public async Task<ApiResponse<DepartmentDto>> Update(int id, [FromBody] SaveDepartmentRequest request)
    {
        await EnsureAllDataScopeAsync();
        var dept = await _db.SysDepartments.FirstOrDefaultAsync(d => d.Id == id)
                   ?? throw BizException.NotFound("部门不存在");
        var name = request.Name.Trim();
        ValidateStatus(request.Status);
        await EnsureParentValidAsync(request.ParentId, selfId: id);
        await EnsureSiblingNameUniqueAsync(request.ParentId, name, selfId: id);
        await EnsureLeaderValidAsync(request.LeaderUserId);
        var parentPath = await LoadParentPathAsync(request.ParentId);

        // 先按原父子关系收集子树，再更新父级与自身路径，最后按 BFS 顺序重写后代路径。
        var all = await _db.SysDepartments.ToListAsync();
        var pathById = new Dictionary<int, string> { [id] = $"{parentPath}{id}/" };
        var queue = new Queue<int>();
        queue.Enqueue(id);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var child in all.Where(d => d.ParentId == current).OrderBy(d => d.Id))
            {
                child.Path = $"{pathById[current]}{child.Id}/";
                pathById[child.Id] = child.Path;
                queue.Enqueue(child.Id);
            }
        }

        dept.ParentId = request.ParentId;
        dept.Name = name;
        dept.Leader = Clean(request.Leader);
        dept.LeaderUserId = request.LeaderUserId;
        dept.Type = request.Type ?? dept.Type;
        dept.Path = pathById[id];
        dept.SortOrder = request.SortOrder;
        dept.Status = request.Status;
        await _db.SaveChangesAsync();
        var userCount = await _db.SysUsers.CountAsync(u => u.DeptId == id);
        return ApiResponse.Ok(ToDto(dept, userCount));
    }

    /// <summary>删除部门：存在子部门或已分配用户时拒绝删除。</summary>
    [HttpDelete("{id:int}")]
    [RequirePermission("sys:dept:manage")]
    [Audit("组织管理", "删除部门")]
    public async Task<ApiResponse<object?>> Delete(int id)
    {
        await EnsureAllDataScopeAsync();
        var dept = await _db.SysDepartments.FirstOrDefaultAsync(d => d.Id == id)
                   ?? throw BizException.NotFound("部门不存在");
        if (await _db.SysDepartments.AnyAsync(d => d.ParentId == id))
        {
            throw new BizException("该部门下存在子部门，请先处理子部门");
        }
        if (await _db.SysUsers.AnyAsync(u => u.DeptId == id))
        {
            throw new BizException("该部门下仍有用户，请先调整用户所属部门");
        }
        _db.SysDepartments.Remove(dept);
        await _db.SaveChangesAsync();
        return ApiResponse.Success();
    }

    /// <summary>校验父部门存在且不会形成循环引用。</summary>
    private async Task EnsureParentValidAsync(int? parentId, int? selfId)
    {
        if (parentId is null) return;
        if (selfId.HasValue && parentId == selfId.Value) throw new BizException("上级部门不能选择本部门");
        var all = await _db.SysDepartments.AsNoTracking().Select(d => new { d.Id, d.ParentId }).ToListAsync();
        if (all.All(d => d.Id != parentId.Value)) throw new BizException("上级部门不存在");
        // 从目标父节点向上回溯，若遇到自身说明目标父节点位于自身子树中，会形成环。
        var cursor = parentId;
        var visited = new HashSet<int>();
        while (cursor.HasValue && visited.Add(cursor.Value))
        {
            if (selfId.HasValue && cursor == selfId.Value) throw new BizException("不能将部门移动到其下级部门中");
            cursor = all.FirstOrDefault(d => d.Id == cursor.Value)?.ParentId;
        }
    }

    private async Task EnsureSiblingNameUniqueAsync(int? parentId, string name, int? selfId)
    {
        var duplicate = await _db.SysDepartments.AnyAsync(d => d.ParentId == parentId && d.Name == name
                                                              && (selfId == null || d.Id != selfId.Value));
        if (duplicate) throw new BizException("同级部门下已存在同名部门");
    }

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static void ValidateStatus(int status)
    {
        if (status is not (0 or 1)) throw new BizException("部门状态仅支持启用(1)或停用(0)");
    }

    /// <summary>组织架构调整直接影响数据范围，仅全部数据范围账号（老板/超级管理员）可维护。</summary>
    private async Task EnsureAllDataScopeAsync()
    {
        var scope = await _dataScope.GetCurrentAsync();
        if (!scope.IsAll)
        {
            throw new BizException("仅老板或超级管理员可维护组织架构", 403);
        }
    }

    private async Task EnsureLeaderValidAsync(int? leaderUserId)
    {
        if (leaderUserId is null) return;
        if (!await _db.SysUsers.AsNoTracking().AnyAsync(u => u.Id == leaderUserId.Value))
        {
            throw new BizException("部门负责人用户不存在");
        }
    }

    private async Task<string> LoadParentPathAsync(int? parentId)
    {
        if (parentId is null) return "/";
        var path = await _db.SysDepartments.AsNoTracking()
            .Where(d => d.Id == parentId.Value)
            .Select(d => d.Path)
            .FirstOrDefaultAsync();
        if (string.IsNullOrEmpty(path)) return "/";
        return path.EndsWith("/") ? path : $"{path}/";
    }

    private static DepartmentDto ToDto(SysDepartment d, int userCount) => new()
    {
        Id = d.Id,
        ParentId = d.ParentId,
        Name = d.Name,
        Leader = d.Leader,
        LeaderUserId = d.LeaderUserId,
        Type = d.Type,
        Path = d.Path,
        SortOrder = d.SortOrder,
        Status = d.Status,
        CreatedAt = d.CreatedAt,
        UserCount = userCount
    };
}
