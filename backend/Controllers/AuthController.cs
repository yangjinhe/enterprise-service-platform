using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.DTOs;
using EnterpriseServicePlatform.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace EnterpriseServicePlatform.Controllers;

/// <summary>认证接口：登录签发 JWT、读取当前用户资料与权限码、修改本人密码。</summary>
[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _configuration;
    private readonly IPermissionService _permissionService;

    public AuthController(AppDbContext db, IConfiguration configuration, IPermissionService permissionService)
    {
        _db = db;
        _configuration = configuration;
        _permissionService = permissionService;
    }

    /// <summary>校验用户名、BCrypt 密码、账号与角色启用状态，更新最后登录时间并签发 12 小时有效的 JWT。</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [Audit("认证", "用户登录")]
    public async Task<ApiResponse<LoginResponse>> Login([FromBody] LoginRequest request)
    {
        var username = request.Username.Trim();
        var user = await _db.SysUsers.Include(u => u.Role).Include(u => u.Dept)
            .FirstOrDefaultAsync(u => u.Username == username);
        if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            throw new BizException("用户名或密码错误");
        }
        if (user.Status != 1)
        {
            throw new BizException("账号已被禁用，请联系管理员");
        }
        if (user.Role is null || user.Role.Status != 1)
        {
            throw new BizException("所属角色已停用，请联系管理员");
        }

        user.LastLoginAt = DateTime.Now;
        await _db.SaveChangesAsync();

        var jwt = _configuration.GetSection("Jwt");
        var key = jwt["Key"] ?? throw new InvalidOperationException("缺少 Jwt:Key 配置");
        var expiresHours = int.TryParse(jwt["ExpiresHours"], out var hours) ? Math.Clamp(hours, 1, 72) : 12;
        var expiresAt = DateTime.UtcNow.AddHours(expiresHours);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new("realName", user.RealName),
            new("roleId", user.RoleId.ToString()),
            new("roleCode", user.Role.Code),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: jwt["Issuer"],
            audience: jwt["Audience"],
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expiresAt,
            signingCredentials: credentials);
        var tokenString = new JwtSecurityTokenHandler().WriteToken(token);

        var permissions = await _permissionService.GetUserPermissionCodesAsync(user.Id);
        return ApiResponse.Ok(new LoginResponse
        {
            Token = tokenString,
            ExpiresAt = expiresAt,
            User = BuildProfile(user, permissions)
        });
    }

    /// <summary>返回当前登录用户的最新资料与权限码集合，供前端刷新页面时恢复登录态。</summary>
    [HttpGet("profile")]
    [Authorize]
    public async Task<ApiResponse<UserProfileDto>> Profile()
    {
        var userId = User.GetUserId();
        var user = await _db.SysUsers.AsNoTracking().Include(u => u.Role).Include(u => u.Dept)
            .FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null || user.Status != 1)
        {
            throw new BizException("账号不存在或已被禁用", 401);
        }
        var permissions = await _permissionService.GetUserPermissionCodesAsync(user.Id);
        return ApiResponse.Ok(BuildProfile(user, permissions));
    }

    /// <summary>校验原密码后更新为新密码的 BCrypt 哈希。</summary>
    [HttpPut("password")]
    [Authorize]
    [Audit("认证", "修改密码")]
    public async Task<ApiResponse<object?>> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        var userId = User.GetUserId();
        var user = await _db.SysUsers.FirstOrDefaultAsync(u => u.Id == userId)
                   ?? throw new BizException("当前用户不存在", 401);
        if (!BCrypt.Net.BCrypt.Verify(request.OldPassword, user.PasswordHash))
        {
            throw new BizException("原密码不正确");
        }
        if (request.OldPassword == request.NewPassword)
        {
            throw new BizException("新密码不能与原密码相同");
        }
        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
        await _db.SaveChangesAsync();
        return ApiResponse.Success("密码修改成功，请重新登录");
    }

    /// <summary>实体转当前用户资料 DTO。</summary>
    private static UserProfileDto BuildProfile(Domain.Entities.SysUser user, List<string> permissions) => new()
    {
        Id = user.Id,
        Username = user.Username,
        RealName = user.RealName,
        DeptId = user.DeptId,
        DeptName = user.Dept?.Name,
        RoleId = user.RoleId,
        RoleCode = user.Role?.Code ?? string.Empty,
        RoleName = user.Role?.Name ?? string.Empty,
        Email = user.Email,
        Phone = user.Phone,
        Permissions = permissions
    };
}
