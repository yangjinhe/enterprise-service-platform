using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Entities;
using EnterpriseServicePlatform.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Controllers;

/// <summary>组织架构接口：部门树数据、增删改，带层级与用户占用保护。</summary>
[ApiController]
[Route("api/sys/departments")]
public class SysDepartmentsController : ControllerBase
{
    private readonly AppDbContext _db;

    public SysDepartmentsController(AppDbContext db)
    {
        _db = db;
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

    /// <summary>新增部门，同级下不允许重名，父部门必须存在。</summary>
    [HttpPost]
    [RequirePermission("sys:dept:manage")]
    [Audit("组织管理", "新增部门")]
    public async Task<ApiResponse<DepartmentDto>> Create([FromBody] SaveDepartmentRequest request)
    {
        var name = request.Name.Trim();
        ValidateStatus(request.Status);
        await EnsureParentValidAsync(request.ParentId, selfId: null);
        await EnsureSiblingNameUniqueAsync(request.ParentId, name, selfId: null);

        var dept = new SysDepartment
        {
            ParentId = request.ParentId,
            Name = name,
            Leader = Clean(request.Leader),
            SortOrder = request.SortOrder,
            Status = request.Status,
            CreatedAt = DateTime.Now
        };
        _db.SysDepartments.Add(dept);
        await _db.SaveChangesAsync();
        return ApiResponse.Ok(ToDto(dept, 0));
    }

    /// <summary>修改部门；禁止把部门挂到自己或自己的后代节点下形成环。</summary>
    [HttpPut("{id:int}")]
    [RequirePermission("sys:dept:manage")]
    [Audit("组织管理", "修改部门")]
    public async Task<ApiResponse<DepartmentDto>> Update(int id, [FromBody] SaveDepartmentRequest request)
    {
        var dept = await _db.SysDepartments.FirstOrDefaultAsync(d => d.Id == id)
                   ?? throw BizException.NotFound("部门不存在");
        var name = request.Name.Trim();
        ValidateStatus(request.Status);
        await EnsureParentValidAsync(request.ParentId, selfId: id);
        await EnsureSiblingNameUniqueAsync(request.ParentId, name, selfId: id);

        dept.ParentId = request.ParentId;
        dept.Name = name;
        dept.Leader = Clean(request.Leader);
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

    private static DepartmentDto ToDto(SysDepartment d, int userCount) => new()
    {
        Id = d.Id,
        ParentId = d.ParentId,
        Name = d.Name,
        Leader = d.Leader,
        SortOrder = d.SortOrder,
        Status = d.Status,
        CreatedAt = d.CreatedAt,
        UserCount = userCount
    };
}
