using System.ComponentModel.DataAnnotations;

namespace EnterpriseServicePlatform.DTOs;

/// <summary>登录请求参数。</summary>
public class LoginRequest
{
    [Required(ErrorMessage = "请输入用户名")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "请输入密码")]
    public string Password { get; set; } = string.Empty;
}

/// <summary>登录成功返回的令牌与当前用户信息。</summary>
public class LoginResponse
{
    public string Token { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public UserProfileDto User { get; set; } = new();
}

/// <summary>当前登录用户资料与权限码集合。</summary>
public class UserProfileDto
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string RealName { get; set; } = string.Empty;
    public int? DeptId { get; set; }
    public string? DeptName { get; set; }
    public int RoleId { get; set; }
    public string RoleCode { get; set; } = string.Empty;
    public string RoleName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public List<string> Permissions { get; set; } = new();
}

/// <summary>修改本人密码请求。</summary>
public class ChangePasswordRequest
{
    [Required(ErrorMessage = "请输入原密码")]
    public string OldPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "请输入新密码")]
    [StringLength(64, MinimumLength = 6, ErrorMessage = "新密码长度需为 6-64 位")]
    public string NewPassword { get; set; } = string.Empty;
}

/// <summary>工作台顶部 KPI 聚合结果，全部来自数据库实时查询。</summary>
public class DashboardOverviewDto
{
    public int TodayDocCount { get; set; }
    public int YesterdayDocCount { get; set; }
    public decimal DocChangePercent { get; set; }
    public List<int> DocTrend { get; set; } = new();
    public long ApiTotalRequests { get; set; }
    public decimal ApiSuccessRate { get; set; }
    public List<int> ApiTrend { get; set; } = new();
    public int ActiveUsers { get; set; }
    public int PeakActiveUsers { get; set; }
    public List<int> ActiveUserTrend { get; set; } = new();
    public decimal AvgElapsedMs { get; set; }
    public int P95ElapsedMs { get; set; }
    public List<decimal> AvgElapsedTrend { get; set; } = new();
    public int PendingAuditCount { get; set; }
    public int HealthyNodes { get; set; }
    public int TotalNodes { get; set; }
    public DateTime GeneratedAt { get; set; }
}

/// <summary>近 N 天业务量与 API 调用量趋势点。</summary>
public class TrendPointDto
{
    public string Date { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public int DocCount { get; set; }
    public int ApiCount { get; set; }
}
