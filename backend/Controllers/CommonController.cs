using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Controllers;

/// <summary>通用下拉接口：为线索、商机、绩效等页面提供启用员工选项，不暴露密码等敏感字段。</summary>
[ApiController]
[Route("api/common")]
public class CommonController : ControllerBase
{
    private readonly AppDbContext _db;

    public CommonController(AppDbContext db)
    {
        _db = db;
    }

    /// <summary>返回启用中的系统用户（id、用户名、姓名、部门），任意已登录用户可读取。</summary>
    [HttpGet("users")]
    [Authorize]
    public async Task<ApiResponse<List<CommonUserOptionDto>>> GetEnabledUsers()
    {
        var users = await _db.SysUsers.AsNoTracking().Include(u => u.Dept)
            .Where(u => u.Status == 1).OrderBy(u => u.Id)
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
