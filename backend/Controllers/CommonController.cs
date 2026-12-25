using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.DTOs;
using EnterpriseServicePlatform.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Controllers;

/// <summary>通用下拉接口：为线索、商机、绩效等页面提供启用员工选项，不暴露密码等敏感字段，并按当前账号数据范围过滤。</summary>
[ApiController]
[Route("api/common")]
public class CommonController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IDataScopeService _dataScope;

    public CommonController(AppDbContext db, IDataScopeService dataScope)
    {
        _db = db;
        _dataScope = dataScope;
    }

    /// <summary>返回当前账号数据范围内启用中的系统用户（id、用户名、姓名、部门），避免跨部门泄露人员列表。</summary>
    [HttpGet("users")]
    [Authorize]
    public async Task<ApiResponse<List<CommonUserOptionDto>>> GetEnabledUsers()
    {
        var scope = await _dataScope.GetCurrentAsync();
        var source = _db.SysUsers.AsNoTracking().Include(u => u.Dept).Where(u => u.Status == 1);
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
        var users = await source.OrderBy(u => u.Id)
            .Select(u => new CommonUserOptionDto
            {
                Id = u.Id,
                Username = u.Username,
                RealName = u.RealName,
                DeptName = u.Dept != null ? u.Dept.Name : null
            }).ToListAsync();
        return ApiResponse.Ok(users);
    }
}
