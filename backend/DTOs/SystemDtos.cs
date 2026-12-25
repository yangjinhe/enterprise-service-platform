using System.ComponentModel.DataAnnotations;
using EnterpriseServicePlatform.Domain.Enums;

namespace EnterpriseServicePlatform.DTOs;

/// <summary>部门返回模型，UserCount 为直属用户数。</summary>
public class DepartmentDto
{
    public int Id { get; set; }
    public int? ParentId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Leader { get; set; }
    public int? LeaderUserId { get; set; }
    public DepartmentType Type { get; set; }
    public string Path { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public int Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public int UserCount { get; set; }
}

/// <summary>新增/修改部门请求。</summary>
public class SaveDepartmentRequest
{
    public int? ParentId { get; set; }

    [Required(ErrorMessage = "请输入部门名称")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "部门名称长度需为 2-100 个字符")]
    public string Name { get; set; } = string.Empty;

    [StringLength(50, ErrorMessage = "负责人不能超过 50 个字符")]
    public string? Leader { get; set; }

    /// <summary>部门负责人用户 ID（选填），用于组织展示与管理链。</summary>
    public int? LeaderUserId { get; set; }

    public DepartmentType? Type { get; set; }

    public int SortOrder { get; set; }
    public int Status { get; set; } = 1;
}

/// <summary>用户列表筛选与分页条件。</summary>
public class UserQuery : PagedQuery
{
    public string? Keyword { get; set; }
    public int? DeptId { get; set; }
    public int? Status { get; set; }
    public int? RoleId { get; set; }
}

/// <summary>系统用户返回模型（不含密码哈希）。</summary>
public class UserDto
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string RealName { get; set; } = string.Empty;
    public int? DeptId { get; set; }
    public string? DeptName { get; set; }
    public int RoleId { get; set; }
    public string? RoleCode { get; set; }
    public string? RoleName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public int Status { get; set; }
    public DateTime? LastLoginAt { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>新增用户请求，密码留空时使用默认密码 123456。</summary>
public class CreateUserRequest
{
    [Required(ErrorMessage = "请输入用户名")]
    [RegularExpression("^[a-zA-Z0-9_]{3,32}$", ErrorMessage = "用户名需为 3-32 位字母、数字或下划线")]
    public string Username { get; set; } = string.Empty;

    [StringLength(64, MinimumLength = 6, ErrorMessage = "密码长度需为 6-64 位")]
    public string? Password { get; set; }

    [Required(ErrorMessage = "请输入姓名")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "姓名长度需为 2-50 个字符")]
    public string RealName { get; set; } = string.Empty;

    public int? DeptId { get; set; }

    [EmailAddress(ErrorMessage = "邮箱格式不正确")]
    [StringLength(100)]
    public string? Email { get; set; }

    [StringLength(30, ErrorMessage = "手机号不能超过 30 个字符")]
    public string? Phone { get; set; }

    [Required(ErrorMessage = "请选择角色")]
    public int? RoleId { get; set; }

    public int Status { get; set; } = 1;
}

/// <summary>修改用户请求（用户名不可修改）。</summary>
public class UpdateUserRequest
{
    [Required(ErrorMessage = "请输入姓名")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "姓名长度需为 2-50 个字符")]
    public string RealName { get; set; } = string.Empty;

    public int? DeptId { get; set; }

    [EmailAddress(ErrorMessage = "邮箱格式不正确")]
    [StringLength(100)]
    public string? Email { get; set; }

    [StringLength(30, ErrorMessage = "手机号不能超过 30 个字符")]
    public string? Phone { get; set; }

    [Required(ErrorMessage = "请选择角色")]
    public int? RoleId { get; set; }

    public int Status { get; set; } = 1;
}

/// <summary>角色返回模型，包含权限 ID 集合供前端权限树回显。</summary>
public class RoleDto
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DataScope DataScope { get; set; }
    public int Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public int UserCount { get; set; }
    public int PermissionCount { get; set; }
    public List<int> PermissionIds { get; set; } = new();
}

/// <summary>新增/修改角色请求，Code 仅新增时生效。</summary>
public class SaveRoleRequest
{
    [RegularExpression("^[A-Z][A-Z0-9_]{1,29}$", ErrorMessage = "角色编码需为 2-30 位大写字母、数字或下划线，且以字母开头")]
    public string? Code { get; set; }

    [Required(ErrorMessage = "请输入角色名称")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "角色名称长度需为 2-50 个字符")]
    public string Name { get; set; } = string.Empty;

    [StringLength(200, ErrorMessage = "角色描述不能超过 200 个字符")]
    public string? Description { get; set; }

    public DataScope? DataScope { get; set; }

    public int Status { get; set; } = 1;
}

/// <summary>角色权限配置请求。</summary>
public class UpdateRolePermissionsRequest
{
    public List<int> PermissionIds { get; set; } = new();
}

/// <summary>用户个人菜单权限配置：角色继承权限 + 个人追加/移除的权限点。</summary>
public class UserPermissionConfigDto
{
    public int UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string RealName { get; set; } = string.Empty;
    public int RoleId { get; set; }
    public string RoleName { get; set; } = string.Empty;
    public string RoleCode { get; set; } = string.Empty;
    public DataScope RoleDataScope { get; set; }
    public List<int> RolePermissionIds { get; set; } = new();
    public List<int> AllowPermissionIds { get; set; } = new();
    public List<int> DenyPermissionIds { get; set; } = new();
}

/// <summary>保存用户个人权限覆盖请求；DENY 优先于 ALLOW。</summary>
public class UpdateUserPermissionsRequest
{
    public List<int> AllowPermissionIds { get; set; } = new();
    public List<int> DenyPermissionIds { get; set; } = new();
}

/// <summary>权限树节点。</summary>
public class PermissionNodeDto
{
    public int Id { get; set; }
    public int? ParentId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public PermissionType Type { get; set; }
    public string? RoutePath { get; set; }
    public int SortOrder { get; set; }
    public List<PermissionNodeDto> Children { get; set; } = new();
}

/// <summary>系统操作日志筛选条件。</summary>
public class OperationLogQuery : PagedQuery
{
    public string? Username { get; set; }
    public string? Module { get; set; }
    public bool? IsSuccess { get; set; }

    /// <summary>开始日期（yyyy-MM-dd，含当天）。</summary>
    public DateTime? StartDate { get; set; }

    /// <summary>结束日期（yyyy-MM-dd，含当天）。</summary>
    public DateTime? EndDate { get; set; }
}

/// <summary>系统操作日志返回模型。</summary>
public class OperationLogDto
{
    public long Id { get; set; }
    public int? UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Module { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string HttpMethod { get; set; } = string.Empty;
    public string RequestPath { get; set; } = string.Empty;
    public string? RequestSummary { get; set; }
    public string? ClientIp { get; set; }
    public bool IsSuccess { get; set; }
    public string? ErrorMsg { get; set; }
    public long ElapsedMs { get; set; }
    public DateTime CreatedAt { get; set; }
}
