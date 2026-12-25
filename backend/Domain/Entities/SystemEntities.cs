using EnterpriseServicePlatform.Domain.Enums;

namespace EnterpriseServicePlatform.Domain.Entities;

/// <summary>组织架构部门，通过 ParentId 组成树形结构；Path 为物化路径（如 /1/3/），便于快速判断部门子树。</summary>
public class SysDepartment
{
    public int Id { get; set; }
    public int? ParentId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Leader { get; set; }
    public int? LeaderUserId { get; set; }
    public DepartmentType Type { get; set; } = DepartmentType.DEPARTMENT;
    /// <summary>物化路径：/根ID/.../本部门ID/，用于快速查询全部下级部门。</summary>
    public string Path { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public int Status { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>系统用户，密码仅保存 BCrypt 哈希，角色决定其权限集合。</summary>
public class SysUser
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string RealName { get; set; } = string.Empty;
    public int? DeptId { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public int RoleId { get; set; }
    public int Status { get; set; } = 1;
    public DateTime? LastLoginAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public SysRole? Role { get; set; }
    public SysDepartment? Dept { get; set; }
}

/// <summary>角色定义，Code 为稳定的业务编码（ADMIN/BOSS/DIRECTOR 等），DataScope 决定其可见数据范围。</summary>
public class SysRole
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    /// <summary>数据范围：老板/管理员为 ALL，总监与销售主管为 DEPT_AND_CHILDREN，销售为 SELF。</summary>
    public DataScope DataScope { get; set; } = DataScope.SELF;
    public int Status { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public List<SysRolePermission> RolePermissions { get; set; } = new();
}

/// <summary>菜单与按钮权限点，ParentId 为空表示顶级菜单分组。</summary>
public class SysPermission
{
    public int Id { get; set; }
    public int? ParentId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public PermissionType Type { get; set; } = PermissionType.MENU;
    public string? RoutePath { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>角色与权限点的多对多关联。</summary>
public class SysRolePermission
{
    public int RoleId { get; set; }
    public int PermissionId { get; set; }

    public SysRole? Role { get; set; }
    public SysPermission? Permission { get; set; }
}

/// <summary>用户级权限覆盖：在角色权限基础上按人追加（ALLOW）或移除（DENY）权限点，实现“每个人的菜单可配置”。</summary>
public class SysUserPermission
{
    public int UserId { get; set; }
    public int PermissionId { get; set; }
    public PermissionEffect Effect { get; set; } = PermissionEffect.ALLOW;

    public SysUser? User { get; set; }
    public SysPermission? Permission { get; set; }
}

/// <summary>写操作审计日志，由全局 OperationAuditFilter 自动写入。</summary>
public class SysOperationLog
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
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
