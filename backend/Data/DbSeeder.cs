using System.Text.Json;
using EnterpriseServicePlatform.Domain.Entities;
using EnterpriseServicePlatform.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Data;

/// <summary>
/// 幂等初始化种子数据：首次启动时写入完整 RBAC、8 家客户、20 笔订单、35 张业务单据（含 11 张结算单）、
/// 500 条 API 监控日志、5 个服务节点、3 个同步任务与 3 个定时调度任务；已有数据的表不会被重复写入。
/// </summary>
public class DbSeeder
{
    private static readonly JsonSerializerOptions PayloadJsonOptions = new(JsonSerializerDefaults.Web);

    private record PermSeed(string Code, string Name, PermissionType Type, string? RoutePath, int SortOrder, PermSeed[]? Children = null);
    private record OrderSeed(int CustomerIndex, string Title, decimal Amount, OrderStatus Status, int DaysAgo, int Hour, int Minute, string? Remark, DocumentStatus? SettlementStatus);
    private record DocSeed(BusinessType Type, string Title, DocumentStatus Status, int DaysAgo, int Hour, int Minute, int ApplicantIndex, decimal? Amount, string? RejectComment, string? PayloadJson);
    private record LeadSeed(string Name, int CustomerIndex, string ContactName, string ContactPhone, LeadSource Source, decimal EstimatedAmount, int OwnerIndex, LeadStatus Status, string? Remark, int? ConvertedOppIndex, string? CompanyNameOverride = null);
    private record OppSeed(string Title, int? LeadSeedIndex, int CustomerIndex, OpportunityStage Stage, decimal EstimatedAmount, int OwnerIndex, string? Remark);
    private record UserSeed(string Username, string RealName, string Password, string RoleCode, int DeptIndex, string Email, string Phone, DateTime? LastLoginAt);

    private readonly AppDbContext _db;

    public DbSeeder(AppDbContext db)
    {
        _db = db;
    }

    /// <summary>执行幂等种子初始化，整个过程处于同一事务中，失败会完整回滚。</summary>
    public async Task SeedAsync()
    {
        var now = DateTime.Now;
        await using var tx = await _db.Database.BeginTransactionAsync();

        var userIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (!await _db.SysPermissions.AnyAsync() && !await _db.SysRoles.AnyAsync() && !await _db.SysUsers.AnyAsync())
        {
            userIds = await SeedRbacAsync(now);
        }
        else
        {
            userIds = await _db.SysUsers.AsNoTracking().ToDictionaryAsync(u => u.Username, u => u.Id, StringComparer.OrdinalIgnoreCase);
        }

        if (!await _db.BizCustomers.AnyAsync())
        {
            await SeedBusinessAsync(now, userIds);
        }
        if (!await _db.OpsServiceNodes.AnyAsync())
        {
            await SeedNodesAsync(now);
        }
        if (!await _db.OpsSyncTasks.AnyAsync())
        {
            await SeedSyncTasksAsync();
        }
        if (!await _db.OpsScheduledJobs.AnyAsync())
        {
            await SeedJobsAsync(now);
        }
        if (!await _db.OpsApiLogs.AnyAsync())
        {
            await SeedApiLogsAsync(now, userIds);
        }
        if (!await _db.SysOperationLogs.AnyAsync())
        {
            await SeedOperationLogsAsync(now, userIds);
        }

        // 绩效/线索/商机扩展：既支持新库全量初始化，也支持旧库升级后自动补齐权限、菜单与种子数据。
        await SeedPerformanceExtensionAsync(now, userIds);
        // 组织与数据权限扩展：补齐新组织/岗位角色/测试账号，并回填存量数据的归属部门。
        await SeedOrgDataScopeExtensionAsync(now, userIds);

        await tx.CommitAsync();
    }

    /// <summary>写入新组织架构（总公司→基础/创新业务中心→销售组）、权限树、岗位角色及其权限闭包、默认账号。</summary>
    private async Task<Dictionary<string, int>> SeedRbacAsync(DateTime now)
    {
        var company = new SysDepartment
        {
            Name = "总公司", Leader = "老板", Type = DepartmentType.COMPANY, SortOrder = 1, Status = 1,
            CreatedAt = now.AddMonths(-10), Path = "/"
        };
        _db.SysDepartments.Add(company);
        await _db.SaveChangesAsync();
        company.Path = $"/{company.Id}/";

        var basicCenter = new SysDepartment
        {
            ParentId = company.Id, Name = "基础业务中心", Leader = "总监", Type = DepartmentType.BUSINESS_CENTER,
            SortOrder = 1, Status = 1, CreatedAt = now.AddMonths(-10), Path = "/"
        };
        var innovCenter = new SysDepartment
        {
            ParentId = company.Id, Name = "创新业务中心", Leader = "总监", Type = DepartmentType.BUSINESS_CENTER,
            SortOrder = 2, Status = 1, CreatedAt = now.AddMonths(-10), Path = "/"
        };
        _db.SysDepartments.AddRange(basicCenter, innovCenter);
        await _db.SaveChangesAsync();
        basicCenter.Path = $"{company.Path}{basicCenter.Id}/";
        innovCenter.Path = $"{company.Path}{innovCenter.Id}/";

        var basicTeam = new SysDepartment
        {
            ParentId = basicCenter.Id, Name = "基础销售组", Leader = "销售主管", Type = DepartmentType.SALES_TEAM,
            SortOrder = 1, Status = 1, CreatedAt = now.AddMonths(-10), Path = "/"
        };
        var innovTeam = new SysDepartment
        {
            ParentId = innovCenter.Id, Name = "创新销售组", Leader = "销售主管", Type = DepartmentType.SALES_TEAM,
            SortOrder = 1, Status = 1, CreatedAt = now.AddMonths(-10), Path = "/"
        };
        _db.SysDepartments.AddRange(basicTeam, innovTeam);
        await _db.SaveChangesAsync();
        basicTeam.Path = $"{basicCenter.Path}{basicTeam.Id}/";
        innovTeam.Path = $"{innovCenter.Path}{innovTeam.Id}/";
        await _db.SaveChangesAsync();
        // 部门顺序：0 总公司、1 基础业务中心、2 基础销售组、3 创新业务中心、4 创新销售组
        var deptIds = new[] { company.Id, basicCenter.Id, basicTeam.Id, innovCenter.Id, innovTeam.Id };

        var topPermissions = BuildPermissionSeeds();
        var codeToId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var parentByCode = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        // 分两层插入：先写顶级菜单拿到自增 ID，再写子菜单与按钮挂接 ParentId。
        foreach (var p in topPermissions)
        {
            var entity = new SysPermission { ParentId = null, Code = p.Code, Name = p.Name, Type = p.Type, RoutePath = p.RoutePath, SortOrder = p.SortOrder };
            _db.SysPermissions.Add(entity);
            await _db.SaveChangesAsync();
            codeToId[p.Code] = entity.Id;
            parentByCode[p.Code] = null;
        }
        foreach (var p in topPermissions)
        {
            if (p.Children is null) continue;
            await InsertChildPermissionsAsync(p.Children, codeToId[p.Code], codeToId, parentByCode, p.Code);
        }

        var roleAdmin = new SysRole { Code = "ADMIN", Name = "超级管理员", Description = "系统内置超级管理员，拥有全部菜单与操作权限及全部数据范围", DataScope = DataScope.ALL, Status = 1, CreatedAt = now.AddMonths(-10) };
        var roleBoss = new SysRole { Code = "BOSS", Name = "老板", Description = "查看全部业务与经营数据，可配置角色与人员权限", DataScope = DataScope.ALL, Status = 1, CreatedAt = now.AddMonths(-10) };
        var roleDirector = new SysRole { Code = "DIRECTOR", Name = "总监", Description = "查看并管理本业务中心及下属销售团队的客户、线索、商机、订单与绩效", DataScope = DataScope.DEPT_AND_CHILDREN, Status = 1, CreatedAt = now.AddMonths(-10) };
        var roleSupervisor = new SysRole { Code = "SALES_SUPERVISOR", Name = "销售主管", Description = "查看并管理本销售团队的业务数据与成员绩效", DataScope = DataScope.DEPT_AND_CHILDREN, Status = 1, CreatedAt = now.AddMonths(-10) };
        var roleSales = new SysRole { Code = "SALES", Name = "销售人员", Description = "仅查看和维护本人名下的客户、线索、商机、订单与绩效", DataScope = DataScope.SELF, Status = 1, CreatedAt = now.AddMonths(-10) };
        var roleAuditor = new SysRole { Code = "AUDITOR", Name = "业务审核员", Description = "负责业务单据审核与办结，可查看客户、订单、分析及运维监控，不可维护系统配置", DataScope = DataScope.ALL, Status = 1, CreatedAt = now.AddMonths(-10) };
        var roleOperator = new SysRole { Code = "OPERATOR", Name = "业务专员", Description = "负责客户、订单与业务单据的日常录入和提交，无审核、运维及系统管理权限", DataScope = DataScope.SELF, Status = 1, CreatedAt = now.AddMonths(-10) };
        _db.SysRoles.AddRange(roleAdmin, roleBoss, roleDirector, roleSupervisor, roleSales, roleAuditor, roleOperator);
        await _db.SaveChangesAsync();

        var auditorCodes = new[]
        {
            "dashboard:view", "biz:doc:view", "biz:doc:audit", "biz:doc:complete", "biz:doc:export",
            "biz:customer:view", "biz:order:view", "biz:lead:view", "biz:opportunity:view", "perf:view", "biz:analytics:view",
            "ops:api:view", "ops:node:view", "ops:sync:view", "ops:job:view", "ops:job:log"
        };
        var operatorCodes = new[]
        {
            "dashboard:view", "biz:doc:view", "biz:doc:create", "biz:doc:edit", "biz:doc:delete", "biz:doc:submit", "biz:doc:export",
            "biz:customer:view", "biz:customer:create", "biz:customer:edit", "biz:customer:delete",
            "biz:order:view", "biz:order:create", "biz:order:edit", "biz:order:status", "biz:order:settlement",
            "biz:lead:view", "biz:lead:manage", "biz:opportunity:view", "biz:opportunity:manage", "perf:view",
            "biz:analytics:view"
        };

        _db.SysRolePermissions.AddRange(codeToId.Keys.Select(code => new SysRolePermission { RoleId = roleAdmin.Id, PermissionId = codeToId[code] }));
        _db.SysRolePermissions.AddRange(codeToId.Keys.Select(code => new SysRolePermission { RoleId = roleBoss.Id, PermissionId = codeToId[code] }));
        foreach (var code in ExpandWithAncestors(DirectorPermissionCodes(), parentByCode))
            _db.SysRolePermissions.Add(new SysRolePermission { RoleId = roleDirector.Id, PermissionId = codeToId[code] });
        foreach (var code in ExpandWithAncestors(SupervisorPermissionCodes(), parentByCode))
            _db.SysRolePermissions.Add(new SysRolePermission { RoleId = roleSupervisor.Id, PermissionId = codeToId[code] });
        foreach (var code in ExpandWithAncestors(SalesPermissionCodes(), parentByCode))
            _db.SysRolePermissions.Add(new SysRolePermission { RoleId = roleSales.Id, PermissionId = codeToId[code] });
        foreach (var code in ExpandWithAncestors(auditorCodes, parentByCode))
            _db.SysRolePermissions.Add(new SysRolePermission { RoleId = roleAuditor.Id, PermissionId = codeToId[code] });
        foreach (var code in ExpandWithAncestors(operatorCodes, parentByCode))
            _db.SysRolePermissions.Add(new SysRolePermission { RoleId = roleOperator.Id, PermissionId = codeToId[code] });
        await _db.SaveChangesAsync();

        var userSeeds = new[]
        {
            new UserSeed("admin", "系统管理员", "Admin@123", "ADMIN", 0, "admin@esp.local", "13800000001", now.AddHours(-2)),
            new UserSeed("boss", "周明远", "Boss@123", "BOSS", 0, "boss@esp.local", "13800000010", now.AddHours(-4)),
            new UserSeed("auditor", "林静", "Audit@123", "AUDITOR", 0, "auditor@esp.local", "13800000002", now.AddDays(-1).AddHours(-3)),
            new UserSeed("operator", "陈明", "Oper@123", "OPERATOR", 2, "operator@esp.local", "13800000003", now.AddHours(-20)),
            new UserSeed("director_basic", "刘志远", "Director@123", "DIRECTOR", 1, "director_basic@esp.local", "13800000011", now.AddHours(-6)),
            new UserSeed("supervisor_basic", "张海峰", "Super@123", "SALES_SUPERVISOR", 2, "supervisor_basic@esp.local", "13800000012", now.AddHours(-8)),
            new UserSeed("sales_basic", "李欣然", "Sales@123", "SALES", 2, "sales_basic@esp.local", "13800000013", now.AddHours(-10)),
            new UserSeed("sales_basic2", "王浩", "Sales@123", "SALES", 2, "sales_basic2@esp.local", "13800000014", now.AddHours(-12)),
            new UserSeed("director_innov", "赵文博", "Director@123", "DIRECTOR", 3, "director_innov@esp.local", "13800000021", now.AddHours(-7)),
            new UserSeed("supervisor_innov", "陈思雨", "Super@123", "SALES_SUPERVISOR", 4, "supervisor_innov@esp.local", "13800000022", now.AddHours(-9)),
            new UserSeed("sales_innov", "孙宇", "Sales@123", "SALES", 4, "sales_innov@esp.local", "13800000023", now.AddHours(-11)),
            new UserSeed("sales_innov2", "周琳", "Sales@123", "SALES", 4, "sales_innov2@esp.local", "13800000024", now.AddHours(-13))
        };
        var roles = new Dictionary<string, int>
        {
            ["ADMIN"] = roleAdmin.Id,
            ["BOSS"] = roleBoss.Id,
            ["DIRECTOR"] = roleDirector.Id,
            ["SALES_SUPERVISOR"] = roleSupervisor.Id,
            ["SALES"] = roleSales.Id,
            ["AUDITOR"] = roleAuditor.Id,
            ["OPERATOR"] = roleOperator.Id
        };
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var seed in userSeeds)
        {
            var user = new SysUser
            {
                Username = seed.Username,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(seed.Password),
                RealName = seed.RealName,
                DeptId = deptIds[seed.DeptIndex],
                Email = seed.Email,
                Phone = seed.Phone,
                RoleId = roles[seed.RoleCode],
                Status = 1,
                LastLoginAt = seed.LastLoginAt,
                CreatedAt = now.AddMonths(-6)
            };
            _db.SysUsers.Add(user);
            await _db.SaveChangesAsync();
            result[seed.Username] = user.Id;
        }
        return result;
    }

    /// <summary>总监默认权限：本中心业务全流程、绩效与经营分析，不含系统/运维配置。</summary>
    private static string[] DirectorPermissionCodes() => new[]
    {
        "dashboard:view", "biz:doc:view", "biz:doc:audit", "biz:doc:complete", "biz:doc:export",
        "biz:customer:view", "biz:customer:create", "biz:customer:edit", "biz:customer:delete",
        "biz:order:view", "biz:order:create", "biz:order:edit", "biz:order:status", "biz:order:settlement",
        "biz:lead:view", "biz:lead:manage", "biz:opportunity:view", "biz:opportunity:manage",
        "perf:view", "perf:target:manage", "biz:analytics:view"
    };

    /// <summary>销售主管默认权限：与总监接近但不含审批办结之外的越级能力，数据范围限定在本销售组。</summary>
    private static string[] SupervisorPermissionCodes() => new[]
    {
        "dashboard:view", "biz:doc:view", "biz:doc:audit", "biz:doc:complete", "biz:doc:export",
        "biz:customer:view", "biz:customer:create", "biz:customer:edit", "biz:customer:delete",
        "biz:order:view", "biz:order:create", "biz:order:edit", "biz:order:status", "biz:order:settlement",
        "biz:lead:view", "biz:lead:manage", "biz:opportunity:view", "biz:opportunity:manage",
        "perf:view", "perf:target:manage", "biz:analytics:view"
    };

    /// <summary>销售人员默认权限：本人数据范围内的客户/线索/商机/订单/单据与本人绩效。</summary>
    private static string[] SalesPermissionCodes() => new[]
    {
        "dashboard:view", "biz:doc:view", "biz:doc:create", "biz:doc:edit", "biz:doc:delete", "biz:doc:submit", "biz:doc:export",
        "biz:customer:view", "biz:customer:create", "biz:customer:edit", "biz:customer:delete",
        "biz:order:view", "biz:order:create", "biz:order:edit", "biz:order:status", "biz:order:settlement",
        "biz:lead:view", "biz:lead:manage", "biz:opportunity:view", "biz:opportunity:manage",
        "perf:view", "biz:analytics:view"
    };

    /// <summary>递归写入子菜单及按钮权限，并登记每个权限码的父级关系用于计算角色权限闭包。</summary>
    private async Task InsertChildPermissionsAsync(PermSeed[] children, int parentId, Dictionary<string, int> codeToId, Dictionary<string, string?> parentByCode, string? parentCode = null)
    {
        foreach (var child in children)
        {
            var entity = new SysPermission { ParentId = parentId, Code = child.Code, Name = child.Name, Type = child.Type, RoutePath = child.RoutePath, SortOrder = child.SortOrder };
            _db.SysPermissions.Add(entity);
            await _db.SaveChangesAsync();
            codeToId[child.Code] = entity.Id;
            parentByCode[child.Code] = parentCode;
            if (child.Children is not null)
            {
                await InsertChildPermissionsAsync(child.Children, entity.Id, codeToId, parentByCode, child.Code);
            }
        }
    }

    /// <summary>完整菜单/按钮权限树，与前端侧边栏和按钮权限一一对应。</summary>
    private static PermSeed[] BuildPermissionSeeds()
    {
        static PermSeed Button(string code, string name, int order) => new(code, name, PermissionType.BUTTON, null, order);
        return new[]
        {
            new PermSeed("dashboard:view", "首页工作台", PermissionType.MENU, "/dashboard", 1),
            new PermSeed("menu:biz", "业务核心中心", PermissionType.MENU, null, 2, new[]
            {
                new PermSeed("biz:doc:view", "业务单据管理", PermissionType.MENU, "/documents", 1, new[]
                {
                    Button("biz:doc:create", "新增单据", 1), Button("biz:doc:edit", "编辑单据", 2), Button("biz:doc:delete", "删除单据", 3),
                    Button("biz:doc:submit", "提交审核", 4), Button("biz:doc:audit", "审核单据", 5), Button("biz:doc:complete", "办结单据", 6),
                    Button("biz:doc:export", "导出单据", 7)
                }),
                new PermSeed("biz:customer:view", "客户管理", PermissionType.MENU, "/customers", 2, new[]
                {
                    Button("biz:customer:create", "新增客户", 1), Button("biz:customer:edit", "编辑客户", 2), Button("biz:customer:delete", "删除客户", 3)
                }),
                new PermSeed("biz:order:view", "订单管理", PermissionType.MENU, "/orders", 3, new[]
                {
                    Button("biz:order:create", "新增订单", 1), Button("biz:order:edit", "编辑订单", 2),
                    Button("biz:order:status", "更新订单状态", 3), Button("biz:order:settlement", "发起结算单", 4)
                }),
                new PermSeed("biz:lead:view", "线索管理", PermissionType.MENU, "/leads", 4, new[]
                {
                    Button("biz:lead:manage", "维护线索与转商机", 1)
                }),
                new PermSeed("biz:opportunity:view", "商机管理", PermissionType.MENU, "/opportunities", 5, new[]
                {
                    Button("biz:opportunity:manage", "维护商机与阶段推进", 1)
                }),
                new PermSeed("perf:view", "绩效自动核算", PermissionType.MENU, "/performance", 6, new[]
                {
                    Button("perf:target:manage", "录入与调整指标", 1), Button("perf:view:all", "查看全员绩效", 2)
                }),
                new PermSeed("biz:analytics:view", "业务数据分析", PermissionType.MENU, "/analytics", 7)
            }),
            new PermSeed("menu:ops", "C# 后端服务管理", PermissionType.MENU, null, 3, new[]
            {
                new PermSeed("ops:api:view", "API 接口监控", PermissionType.MENU, "/ops/api-monitor", 1),
                new PermSeed("ops:node:view", "服务节点状态", PermissionType.MENU, "/ops/nodes", 2, new[] { Button("ops:node:check", "立即巡检", 1) }),
                new PermSeed("ops:sync:view", "数据同步任务", PermissionType.MENU, "/ops/sync-tasks", 3, new[] { Button("ops:sync:run", "立即同步", 1) })
            }),
            new PermSeed("ops:job:view", "任务调度中心", PermissionType.MENU, "/ops/jobs", 4, new[]
            {
                Button("ops:job:manage", "管理任务", 1), Button("ops:job:trigger", "立即触发任务", 2), Button("ops:job:log", "查看执行日志", 3)
            }),
            new PermSeed("menu:sys", "系统管理", PermissionType.MENU, null, 5, new[]
            {
                new PermSeed("sys:user:view", "组织与用户", PermissionType.MENU, "/system/users", 1, new[]
                {
                    Button("sys:user:manage", "管理用户", 1), Button("sys:dept:manage", "管理组织架构", 2)
                }),
                new PermSeed("sys:role:view", "角色权限配置", PermissionType.MENU, "/system/roles", 2, new[] { Button("sys:role:manage", "管理角色与权限", 1) }),
                new PermSeed("sys:log:view", "系统操作日志", PermissionType.MENU, "/system/logs", 3)
            })
        };
    }

    /// <summary>把选中权限码的祖先菜单一并加入角色授权，保持权限树父子关联的一致性。</summary>
    private static IEnumerable<string> ExpandWithAncestors(IEnumerable<string> codes, Dictionary<string, string?> parentByCode)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var code in codes)
        {
            var current = code;
            while (!string.IsNullOrEmpty(current) && result.Add(current))
            {
                current = parentByCode.GetValueOrDefault(current);
            }
        }
        return result;
    }

    /// <summary>写入客户、订单、业务单据、审批历史与订单结算单。</summary>
    private async Task SeedBusinessAsync(DateTime now, Dictionary<string, int> userIds)
    {
        var operatorId = userIds.GetValueOrDefault("operator", 0);
        var adminId = userIds.GetValueOrDefault("admin", 0);
        var auditorId = userIds.GetValueOrDefault("auditor", 0);
        var users = await _db.SysUsers.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.RealName);
        var userDepts = await _db.SysUsers.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.DeptId);
        var basicOwnerId = userIds.GetValueOrDefault("sales_basic", 0);
        if (basicOwnerId == 0) basicOwnerId = operatorId;
        var innovOwnerId = userIds.GetValueOrDefault("sales_innov", 0);
        if (innovOwnerId == 0) innovOwnerId = operatorId;
        var operatorName = users.GetValueOrDefault(operatorId, "陈明");
        var adminName = users.GetValueOrDefault(adminId, "系统管理员");
        var auditorName = users.GetValueOrDefault(auditorId, "林静");

        var customerSpecs = new (string Code, string Name, CustomerLevel Level, string Contact, string Phone, decimal Credit, int Status)[]
        {
            ("CUS-001", "华辰科技有限公司", CustomerLevel.VIP, "张伟", "13800138001", 2_000_000m, 1),
            ("CUS-002", "恒远供应链有限公司", CustomerLevel.VIP, "李娜", "13800138002", 1_500_000m, 1),
            ("CUS-003", "星河智能制造有限公司", CustomerLevel.VIP, "王强", "13800138003", 1_800_000m, 1),
            ("CUS-004", "蓝海数字科技有限公司", CustomerLevel.NORMAL, "赵敏", "13800138004", 800_000m, 1),
            ("CUS-005", "鼎盛建筑工程有限公司", CustomerLevel.NORMAL, "刘洋", "13800138005", 600_000m, 1),
            ("CUS-006", "青禾医疗科技有限公司", CustomerLevel.NORMAL, "陈静", "13800138006", 500_000m, 1),
            ("CUS-007", "远航物流有限公司", CustomerLevel.POTENTIAL, "周涛", "13800138007", 200_000m, 1),
            ("CUS-008", "启明新能源有限公司", CustomerLevel.POTENTIAL, "孙丽", "13800138008", 150_000m, 0)
        };
        var customers = customerSpecs.Select((c, i) =>
        {
            // 前 4 家客户归属基础业务中心销售，后 4 家归属创新业务中心销售，便于演示按组织的数据分级。
            var customerOwnerId = i < 4 ? basicOwnerId : innovOwnerId;
            return new BizCustomer
            {
                CustomerCode = c.Code,
                Name = c.Name,
                Level = c.Level,
                ContactName = c.Contact,
                ContactPhone = c.Phone,
                CreditLimit = c.Credit,
                Status = c.Status,
                OwnerId = customerOwnerId,
                OwnerDeptId = userDepts.GetValueOrDefault(customerOwnerId),
                CreatedAt = now.AddDays(-(120 - i * 5))
            };
        }).ToList();
        _db.BizCustomers.AddRange(customers);
        await _db.SaveChangesAsync();

        // 20 笔订单：12 笔已完成（其中 11 笔带结算单、1 笔待同步任务/手动发起结算）、3 笔处理中、3 笔待处理、2 笔已取消。
        var orderSeeds = new[]
        {
            new OrderSeed(0, "企业协同办公平台一期采购", 286_000m, OrderStatus.COMPLETED, 13, 9, 30, null, DocumentStatus.COMPLETED),
            new OrderSeed(1, "仓储物流调度系统升级", 198_000m, OrderStatus.COMPLETED, 12, 10, 10, null, DocumentStatus.COMPLETED),
            new OrderSeed(2, "MES 产线数据采集改造", 320_000m, OrderStatus.COMPLETED, 11, 14, 20, null, DocumentStatus.PROCESSING),
            new OrderSeed(3, "数据中台报表模块实施", 128_000m, OrderStatus.COMPLETED, 10, 9, 40, null, DocumentStatus.COMPLETED),
            new OrderSeed(0, "年度运维托管服务", 96_000m, OrderStatus.COMPLETED, 9, 11, 5, null, DocumentStatus.PENDING_AUDIT),
            new OrderSeed(4, "项目成本管理系统", 156_000m, OrderStatus.COMPLETED, 8, 15, 15, null, DocumentStatus.REJECTED),
            new OrderSeed(5, "患者随访管理平台", 88_000m, OrderStatus.COMPLETED, 7, 10, 25, null, DocumentStatus.COMPLETED),
            new OrderSeed(1, "运输结算对账模块", 74_000m, OrderStatus.COMPLETED, 6, 13, 50, null, DocumentStatus.PROCESSING),
            new OrderSeed(2, "设备预测性维护模块", 142_000m, OrderStatus.COMPLETED, 5, 9, 10, null, DocumentStatus.PENDING_AUDIT),
            new OrderSeed(6, "订单跟踪小程序", 32_000m, OrderStatus.COMPLETED, 4, 16, 0, null, DocumentStatus.COMPLETED),
            new OrderSeed(3, "BI 大屏可视化项目", 68_000m, OrderStatus.COMPLETED, 3, 10, 35, null, DocumentStatus.COMPLETED),
            new OrderSeed(0, "移动审批应用开发", 118_000m, OrderStatus.COMPLETED, 2, 14, 5, null, null),
            new OrderSeed(2, "质检数据分析服务", 164_000m, OrderStatus.PROCESSING, 6, 10, 45, null, null),
            new OrderSeed(1, "供应商门户优化", 82_000m, OrderStatus.PROCESSING, 4, 14, 30, null, null),
            new OrderSeed(5, "预约挂号系统运维", 46_000m, OrderStatus.PROCESSING, 1, 11, 20, null, null),
            new OrderSeed(4, "智慧工地巡检应用", 92_000m, OrderStatus.PENDING, 8, 9, 55, null, null),
            new OrderSeed(6, "运单打印服务", 28_000m, OrderStatus.PENDING, 3, 15, 10, null, null),
            new OrderSeed(5, "电子病历接口改造", 72_000m, OrderStatus.PENDING, 0, 0, 0, null, null),
            new OrderSeed(3, "旧版官网改版", 45_000m, OrderStatus.CANCELLED, 9, 16, 20, "客户预算调整，暂停实施", null),
            new OrderSeed(1, "临时报表开发", 18_000m, OrderStatus.CANCELLED, 2, 9, 15, "需求重复提报，已合并至主项目", null)
        };

        var orderItems = new List<(OrderSeed Spec, int Index, BizOrder Order)>();
        for (var i = 0; i < orderSeeds.Length; i++)
        {
            var spec = orderSeeds[i];
            var createdAt = spec.DaysAgo == 0
                ? now.AddMinutes(-(45 + i * 6))
                : now.Date.AddDays(-spec.DaysAgo).AddHours(spec.Hour).AddMinutes(spec.Minute);
            var ownerId = i % 5 == 0 ? adminId : operatorId;
            var order = new BizOrder
            {
                CustomerId = customers[spec.CustomerIndex].Id,
                Title = spec.Title,
                Amount = spec.Amount,
                Status = spec.Status,
                OwnerId = ownerId,
                OwnerDeptId = userDepts.GetValueOrDefault(ownerId),
                DeliveryDate = createdAt.Date.AddDays(12 + i % 9),
                Remark = spec.Remark,
                CreatedAt = createdAt,
                UpdatedAt = createdAt
            };
            order.UpdatedAt = spec.Status switch
            {
                OrderStatus.COMPLETED => Clamp(createdAt.AddHours(8 + (i % 5) * 6).AddMinutes(i * 7 % 50), createdAt, now.AddMinutes(-25)),
                OrderStatus.CANCELLED => Clamp(createdAt.AddHours(3 + (i % 4) * 4), createdAt, now.AddMinutes(-12)),
                OrderStatus.PROCESSING => Clamp(createdAt.AddHours(4 + (i % 3) * 3), createdAt, now.AddMinutes(-15)),
                _ => createdAt
            };
            orderItems.Add((spec, i, order));
        }

        var orderDailySeq = new Dictionary<string, int>();
        foreach (var item in orderItems.OrderBy(x => x.Order.CreatedAt).ThenBy(x => x.Index))
        {
            var dayKey = item.Order.CreatedAt.ToString("yyyyMMdd");
            orderDailySeq[dayKey] = orderDailySeq.GetValueOrDefault(dayKey) + 1;
            item.Order.OrderNo = $"SO{dayKey}{orderDailySeq[dayKey]:D3}";
        }
        _db.BizOrders.AddRange(orderItems.Select(x => x.Order));
        await _db.SaveChangesAsync();

        var docs = new List<BizDocument>();
        var docSeeds = new[]
        {
            new DocSeed(BusinessType.PURCHASE, "服务器与存储设备扩容采购", DocumentStatus.PENDING_AUDIT, 0, 0, 0, 0, 186_000m, null, null),
            new DocSeed(BusinessType.DATA_SYNC, "CRM 客户主数据同步", DocumentStatus.PROCESSING, 0, 0, 0, 0, null, null, null),
            new DocSeed(BusinessType.CUSTOMER_CHANGE, "华辰科技开票信息变更", DocumentStatus.PENDING_AUDIT, 0, 0, 0, 0, null, null,
                "{\"customerCode\":\"CUS-001\",\"changeField\":\"invoiceTitle\",\"before\":\"华辰科技有限公司\",\"after\":\"华辰科技（集团）有限公司\"}"),
            new DocSeed(BusinessType.PURCHASE, "办公用品供应商准入申请", DocumentStatus.DRAFT, 0, 0, 0, 0, 28_000m, null, null),
            new DocSeed(BusinessType.PURCHASE, "研发测试环境云资源采购", DocumentStatus.PENDING_AUDIT, 1, 9, 20, 0, 96_000m, null, null),
            new DocSeed(BusinessType.DATA_SYNC, "订单数据仓库每日同步", DocumentStatus.COMPLETED, 1, 10, 5, 1, null, null, null),
            new DocSeed(BusinessType.BASE_DATA, "客户等级评定规则更新", DocumentStatus.PENDING_AUDIT, 2, 9, 40, 1, null, null, null),
            new DocSeed(BusinessType.CUSTOMER_CHANGE, "恒远供应链联系人变更", DocumentStatus.REJECTED, 2, 11, 15, 0, null, "缺少客户盖章的变更说明附件，请补充后重新提交", null),
            new DocSeed(BusinessType.PURCHASE, "网络安全等保测评服务采购", DocumentStatus.PROCESSING, 3, 14, 10, 1, 75_000m, null, null),
            new DocSeed(BusinessType.DATA_SYNC, "历史订单归档数据迁移", DocumentStatus.COMPLETED, 3, 9, 30, 0, null, null, null),
            new DocSeed(BusinessType.BASE_DATA, "仓库库位编码规范初始化", DocumentStatus.COMPLETED, 4, 10, 20, 0, null, null, null),
            new DocSeed(BusinessType.CUSTOMER_CHANGE, "星河智能制造授信额度调整", DocumentStatus.PENDING_AUDIT, 4, 15, 5, 0, null, null, null),
            new DocSeed(BusinessType.PURCHASE, "生产车间工控机采购", DocumentStatus.PENDING_AUDIT, 5, 9, 50, 0, 132_000m, null, null),
            new DocSeed(BusinessType.DATA_SYNC, "供应商主数据清洗同步", DocumentStatus.PROCESSING, 6, 13, 25, 1, null, null, null),
            new DocSeed(BusinessType.BASE_DATA, "费用报销科目体系维护", DocumentStatus.DRAFT, 6, 16, 10, 1, null, null, null),
            new DocSeed(BusinessType.PURCHASE, "年度员工体检服务采购", DocumentStatus.COMPLETED, 7, 9, 15, 1, 54_000m, null, null),
            new DocSeed(BusinessType.CUSTOMER_CHANGE, "青禾医疗科技收货地址更新", DocumentStatus.COMPLETED, 8, 10, 45, 0, null, null, null),
            new DocSeed(BusinessType.DATA_SYNC, "财务凭证接口数据补录", DocumentStatus.REJECTED, 8, 14, 30, 0, null, "补录区间与财务关账周期冲突，请调整后重新提交", null),
            new DocSeed(BusinessType.BASE_DATA, "标准客户行业分类字典导入", DocumentStatus.PENDING_AUDIT, 9, 11, 0, 1, null, null, null),
            new DocSeed(BusinessType.PURCHASE, "华东区办公场地租赁服务", DocumentStatus.PROCESSING, 10, 9, 35, 1, 240_000m, null, null),
            new DocSeed(BusinessType.CUSTOMER_CHANGE, "蓝海数字科技等级升级为 VIP", DocumentStatus.PROCESSING, 11, 15, 20, 0, null, null, null),
            new DocSeed(BusinessType.DATA_SYNC, "跨系统组织架构数据同步", DocumentStatus.COMPLETED, 12, 10, 0, 1, null, null, null),
            new DocSeed(BusinessType.BASE_DATA, "产品计量单位换算表更新", DocumentStatus.DRAFT, 13, 9, 25, 0, null, null, null),
            new DocSeed(BusinessType.PURCHASE, "老旧打印设备批量更新", DocumentStatus.PENDING_AUDIT, 13, 14, 40, 0, 36_000m, null, null)
        };

        for (var i = 0; i < docSeeds.Length; i++)
        {
            var seed = docSeeds[i];
            var createdAt = seed.DaysAgo == 0
                ? TodayTime(now, i)
                : now.Date.AddDays(-seed.DaysAgo).AddHours(seed.Hour).AddMinutes(seed.Minute);
            var applicantId = seed.ApplicantIndex == 0 ? operatorId : adminId;
            var applicantName = seed.ApplicantIndex == 0 ? operatorName : adminName;
            var doc = new BizDocument
            {
                BusinessType = seed.Type,
                Title = seed.Title,
                ApplicantId = applicantId,
                ApplicantName = applicantName,
                ApplicantDeptId = userDepts.GetValueOrDefault(applicantId),
                RequestService = Common.BusinessLabels.DefaultRequestService(seed.Type),
                Amount = seed.Amount,
                Status = seed.Status,
                PayloadJson = seed.PayloadJson ?? BuildPayload(seed.Type, seed.Title, i, customers, now),
                CreatedAt = createdAt
            };
            var (submittedAt, updatedAt, audits) = BuildTimeline(createdAt, seed.Status, now, i, applicantId, applicantName,
                auditorId, auditorName, seed.RejectComment);
            doc.SubmittedAt = submittedAt;
            doc.UpdatedAt = updatedAt;
            doc.Audits.AddRange(audits);
            docs.Add(doc);
        }

        // 为 11 笔已完成订单生成结算单，时间晚于订单完成时间，覆盖待审核/处理中/已完成/已驳回四种状态。
        foreach (var item in orderItems)
        {
            if (item.Spec.SettlementStatus is null) continue;
            var order = item.Order;
            var createdAt = Clamp(order.UpdatedAt.AddMinutes(15 + (item.Index % 5) * 6), order.UpdatedAt, now.AddMinutes(-2));
            var doc = new BizDocument
            {
                BusinessType = BusinessType.SETTLEMENT,
                Title = $"订单结算 - {order.OrderNo}",
                ApplicantId = 0,
                ApplicantName = "系统",
                ApplicantDeptId = order.OwnerDeptId,
                RequestService = "SettlementService",
                Amount = order.Amount,
                RefOrderId = order.Id,
                Status = item.Spec.SettlementStatus.Value,
                PayloadJson = JsonSerializer.Serialize(new
                {
                    orderNo = order.OrderNo,
                    orderTitle = order.Title,
                    customerId = order.CustomerId,
                    customerName = customers[item.Spec.CustomerIndex].Name,
                    orderAmount = order.Amount,
                    source = "ORDER_COMPLETED"
                }, PayloadJsonOptions),
                SubmittedAt = createdAt,
                CreatedAt = createdAt,
                UpdatedAt = createdAt
            };
            var status = item.Spec.SettlementStatus.Value;
            var latest = createdAt;
            doc.Audits.Add(NewAudit(0, "系统", null, DocumentStatus.PENDING_AUDIT, DocumentAction.SUBMIT, "订单完成自动生成结算单", createdAt));
            if (status == DocumentStatus.REJECTED)
            {
                latest = Clamp(createdAt.AddMinutes(90), createdAt, now.AddSeconds(-5));
                doc.Audits.Add(NewAudit(auditorId, auditorName, DocumentStatus.PENDING_AUDIT, DocumentStatus.REJECTED,
                    DocumentAction.REJECT, "结算金额与合同付款节点不一致，请核对后重新提交", latest));
            }
            else if (status is DocumentStatus.PROCESSING or DocumentStatus.COMPLETED)
            {
                var approvedAt = Clamp(createdAt.AddMinutes(75), createdAt, now.AddSeconds(-10));
                doc.Audits.Add(NewAudit(auditorId, auditorName, DocumentStatus.PENDING_AUDIT, DocumentStatus.PROCESSING,
                    DocumentAction.APPROVE, "结算金额核对无误，同意办理", approvedAt));
                latest = approvedAt;
                if (status == DocumentStatus.COMPLETED)
                {
                    var completedAt = Clamp(createdAt.AddMinutes(180), approvedAt, now.AddSeconds(-5));
                    doc.Audits.Add(NewAudit(auditorId, auditorName, DocumentStatus.PROCESSING, DocumentStatus.COMPLETED,
                        DocumentAction.COMPLETE, "结算款项已核对，确认办结", completedAt));
                    latest = completedAt;
                }
            }
            doc.UpdatedAt = latest;
            docs.Add(doc);
        }

        // 所有单据按创建时间先后占用当日流水号，保证单号与时间顺序一致。
        var docDailySeq = new Dictionary<string, int>();
        docs.Sort((a, b) => a.CreatedAt.CompareTo(b.CreatedAt));
        foreach (var doc in docs)
        {
            var dayKey = doc.CreatedAt.ToString("yyyyMMdd");
            docDailySeq[dayKey] = docDailySeq.GetValueOrDefault(dayKey) + 1;
            doc.DocNo = $"TR{dayKey}{docDailySeq[dayKey]:D3}";
        }
        _db.BizDocuments.AddRange(docs);
        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// 生成“今天”的单据创建时间：常规情况取当前时刻前 30-70 分钟；若刚过零点导致该时间落到昨天，
    /// 则把今日单据按比例压缩到零点至当前时刻之间，保证任何启动时刻都有真实的今日业务数据。
    /// </summary>
    private static DateTime TodayTime(DateTime now, int index)
    {
        var candidate = now.AddMinutes(-(30 + index * 13));
        if (candidate.Date == now.Date) return candidate;
        var elapsed = now - now.Date;
        var fractions = new[] { 0.72, 0.52, 0.34, 0.16 };
        var fraction = fractions[index % fractions.Length];
        return now.Date + TimeSpan.FromTicks((long)(elapsed.Ticks * fraction));
    }

    /// <summary>根据目标状态生成审批时间线与对应审计记录，时间不会超过当前时刻。</summary>
    private static (DateTime? SubmittedAt, DateTime UpdatedAt, List<BizDocumentAudit> Audits) BuildTimeline(
        DateTime createdAt, DocumentStatus status, DateTime now, int seed, int applicantId, string applicantName,
        int auditorId, string auditorName, string? rejectComment)
    {
        var audits = new List<BizDocumentAudit>();
        if (status == DocumentStatus.DRAFT)
        {
            return (null, createdAt, audits);
        }
        var max = now.AddSeconds(-5);
        var submittedAt = Clamp(createdAt.AddMinutes(10 + seed % 15), createdAt, max);
        audits.Add(NewAudit(applicantId, applicantName, null, DocumentStatus.PENDING_AUDIT, DocumentAction.SUBMIT, "提交审核", submittedAt));
        if (status == DocumentStatus.PENDING_AUDIT)
        {
            return (submittedAt, submittedAt, audits);
        }
        if (status == DocumentStatus.REJECTED)
        {
            var rejectedAt = Clamp(createdAt.AddHours(2 + seed % 4), submittedAt, max);
            audits.Add(NewAudit(auditorId, auditorName, DocumentStatus.PENDING_AUDIT, DocumentStatus.REJECTED,
                DocumentAction.REJECT, rejectComment ?? "资料不完整，请补充后重新提交", rejectedAt));
            return (submittedAt, rejectedAt, audits);
        }
        var approvedAt = Clamp(createdAt.AddHours(1.5 + seed % 3), submittedAt, max);
        audits.Add(NewAudit(auditorId, auditorName, DocumentStatus.PENDING_AUDIT, DocumentStatus.PROCESSING,
            DocumentAction.APPROVE, "资料齐全，审核通过", approvedAt));
        if (status == DocumentStatus.PROCESSING)
        {
            return (submittedAt, approvedAt, audits);
        }
        var completedAt = Clamp(createdAt.AddHours(5 + seed % 4), approvedAt, max);
        audits.Add(NewAudit(auditorId, auditorName, DocumentStatus.PROCESSING, DocumentStatus.COMPLETED,
            DocumentAction.COMPLETE, "业务已办理完成，确认办结", completedAt));
        return (submittedAt, completedAt, audits);
    }

    private static BizDocumentAudit NewAudit(int operatorId, string operatorName, DocumentStatus? from, DocumentStatus to,
        DocumentAction action, string comment, DateTime at) => new()
    {
        OperatorId = operatorId,
        OperatorName = operatorName,
        FromStatus = from,
        ToStatus = to,
        Action = action,
        Comment = comment,
        CreatedAt = at
    };

    private static DateTime Clamp(DateTime value, DateTime min, DateTime max)
    {
        if (max < min) max = min;
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }

    /// <summary>按业务类型生成真实的 JSON 扩展载荷。</summary>
    private static string BuildPayload(BusinessType type, string title, int index, List<BizCustomer> customers, DateTime now)
    {
        var customer = customers[index % customers.Count];
        object payload = type switch
        {
            BusinessType.PURCHASE => new
            {
                category = index % 3 == 0 ? "IT 设备与软件" : "运营服务",
                budgetYear = 2026,
                costCenter = index % 2 == 0 ? "技术研发部" : "业务运营部",
                purchaseMode = index % 2 == 0 ? "询比价" : "单一来源",
                budgetIncluded = true
            },
            BusinessType.DATA_SYNC => new
            {
                sourceSystem = index % 2 == 0 ? "CRM" : "ERP",
                targetSystem = index % 3 == 0 ? "数据仓库" : "主数据平台",
                syncMode = index % 2 == 0 ? "增量" : "全量",
                batchSize = 200 + index % 5 * 100,
                retryPolicy = "失败重试 3 次"
            },
            BusinessType.CUSTOMER_CHANGE => new
            {
                customerCode = customer.CustomerCode,
                customerName = customer.Name,
                changeField = "授信额度",
                before = "原额度",
                after = "调整后额度",
                effectiveDate = now.AddDays(1).ToString("yyyy-MM-dd")
            },
            BusinessType.BASE_DATA => new
            {
                dataSet = title,
                version = $"2026.{index + 1}",
                records = 120 + index * 23,
                owner = "主数据管理组",
                effectiveDate = now.ToString("yyyy-MM-dd")
            },
            _ => new { title }
        };
        return JsonSerializer.Serialize(payload, payload.GetType(), PayloadJsonOptions);
    }

    /// <summary>写入 5 个服务节点，真实指标会在应用启动后由 NodeHealthService 立即刷新。</summary>
    private async Task SeedNodesAsync(DateTime now)
    {
        _db.OpsServiceNodes.AddRange(
            new OpsServiceNode { NodeName = "API Gateway", NodeType = NodeType.GATEWAY, Endpoint = "/api", Status = NodeHealthStatus.HEALTHY, LastHeartbeatAt = now, ExtraMetricLabel = "等待首次巡检" },
            new OpsServiceNode { NodeName = "Core Business Service", NodeType = NodeType.CORE_API, Endpoint = "/api/documents", Status = NodeHealthStatus.HEALTHY, LastHeartbeatAt = now, ExtraMetricLabel = "等待首次巡检" },
            new OpsServiceNode { NodeName = "Data Sync Service", NodeType = NodeType.SYNC_WORKER, Endpoint = "background://sync", Status = NodeHealthStatus.HEALTHY, LastHeartbeatAt = now, ExtraMetricLabel = "等待首次巡检" },
            new OpsServiceNode { NodeName = "MySQL Database", NodeType = NodeType.MYSQL, Endpoint = "mysql://database:3306", Status = NodeHealthStatus.HEALTHY, LastHeartbeatAt = now, ExtraMetricLabel = "等待首次巡检" },
            new OpsServiceNode { NodeName = "Permission Cache", NodeType = NodeType.CACHE, Endpoint = "memory://permission-cache", Status = NodeHealthStatus.HEALTHY, LastHeartbeatAt = now, ExtraMetricLabel = "等待首次巡检" });
        await _db.SaveChangesAsync();
    }

    /// <summary>写入 3 个内置数据同步任务。</summary>
    private async Task SeedSyncTasksAsync()
    {
        _db.OpsSyncTasks.AddRange(
            new OpsSyncTask { TaskCode = "SYNC_ORDER_SETTLEMENT", Name = "订单结算单补建", SourceTarget = "Orders(COMPLETED) -> SettlementDocs", LastStatus = SyncTaskStatus.IDLE, LastMessage = "尚未执行" },
            new OpsSyncTask { TaskCode = "SYNC_CUSTOMER_STATS", Name = "客户订单与授信核验", SourceTarget = "Orders -> CustomerStats", LastStatus = SyncTaskStatus.IDLE, LastMessage = "尚未执行" },
            new OpsSyncTask { TaskCode = "SYNC_ARCHIVE_LOGS", Name = "过期 API 日志归档清理", SourceTarget = "ops_api_logs(>30d) -> Archive", LastStatus = SyncTaskStatus.IDLE, LastMessage = "尚未执行" });
        await _db.SaveChangesAsync();
    }

    /// <summary>写入 3 个默认定时调度任务，首次执行时间从当前时刻按间隔顺延。</summary>
    private async Task SeedJobsAsync(DateTime now)
    {
        _db.OpsScheduledJobs.AddRange(
            new OpsScheduledJob { JobCode = "JOB-001", Name = "节点健康巡检", HandlerKey = "NodeHealthCheckHandler", IntervalSeconds = 60, IsEnabled = true, NextRunAt = now.AddSeconds(60), LastStatus = JobLastStatus.IDLE, Description = "刷新 .NET 进程、MySQL 探活与权限缓存指标" },
            new OpsScheduledJob { JobCode = "JOB-002", Name = "订单超时巡检", HandlerKey = "OrderTimeoutCheckHandler", IntervalSeconds = 300, IsEnabled = true, NextRunAt = now.AddSeconds(300), LastStatus = JobLastStatus.IDLE, Description = "扫描超过 24 小时未处理的草稿与待审核单据" },
            new OpsScheduledJob { JobCode = "JOB-003", Name = "API 日志清理", HandlerKey = "ApiLogCleanupHandler", IntervalSeconds = 3600, IsEnabled = true, NextRunAt = now.AddSeconds(3600), LastStatus = JobLastStatus.IDLE, Description = "按 30 天保留策略清理过期 API 监控明细" });
        await _db.SaveChangesAsync();
    }

    /// <summary>生成 500 条分布于近 14 天的历史 API 调用记录，路径、耗时、状态码与用户分布贴近真实访问。</summary>
    private async Task SeedApiLogsAsync(DateTime now, Dictionary<string, int> userIds)
    {
        var rng = new Random(20261224);
        var endpoints = new (string Method, string Path, int BaseMs)[]
        {
            ("GET", "/api/dashboard/overview", 120), ("GET", "/api/dashboard/trends", 85), ("GET", "/api/documents", 95),
            ("GET", "/api/documents/12", 35), ("POST", "/api/documents", 165), ("GET", "/api/customers", 70),
            ("POST", "/api/customers", 130), ("GET", "/api/orders", 88), ("POST", "/api/orders", 150),
            ("POST", "/api/orders/14/status", 175), ("GET", "/api/analytics/summary", 320), ("GET", "/api/ops/nodes", 60),
            ("GET", "/api/ops/api-logs", 145), ("GET", "/api/ops/api-metrics", 155), ("GET", "/api/ops/sync-tasks", 58),
            ("POST", "/api/ops/sync-tasks/1/run", 210), ("GET", "/api/sys/users", 72), ("GET", "/api/sys/roles", 55),
            ("PUT", "/api/sys/roles/2/permissions", 110), ("GET", "/api/sys/operation-logs", 185),
            ("POST", "/api/auth/login", 140), ("GET", "/api/auth/profile", 45)
        };
        var userIdPool = new[]
        {
            userIds.GetValueOrDefault("admin", 0), userIds.GetValueOrDefault("auditor", 0),
            userIds.GetValueOrDefault("operator", 0), userIds.GetValueOrDefault("operator", 0)
        };
        var logs = new List<OpsApiLog>(500);
        for (var i = 0; i < 500; i++)
        {
            var ep = endpoints[rng.Next(endpoints.Length)];
            // 前 36 条日志均匀落在“今天”，确保刚过零点启动时今日 API 趋势仍有真实可读的数据；其余日志随机分布在近 14 天。
            var createdAt = i < 36
                ? now.Date + TimeSpan.FromTicks((long)((now - now.Date).Ticks * ((i + 1) / 37.0)))
                : now.AddMinutes(-rng.Next(60, 14 * 24 * 60 - 5));
            var roll = rng.NextDouble();
            int status;
            if (roll < 0.925) status = 200;
            else if (roll < 0.95) status = ep.Method == "POST" || ep.Method == "PUT" ? 201 : 200;
            else if (roll < 0.96) status = 400;
            else if (roll < 0.974) status = 401;
            else if (roll < 0.986) status = 403;
            else if (roll < 0.993) status = 404;
            else if (roll < 0.998) status = 500;
            else status = 503;

            var elapsed = Math.Max(6, ep.BaseMs + rng.Next(-ep.BaseMs / 2, ep.BaseMs / 2 + 1));
            if (rng.NextDouble() < 0.16) elapsed += rng.Next(120, 620);
            if (status >= 500) elapsed += rng.Next(280, 900);

            int? userId = rng.NextDouble() < 0.04 ? null : userIdPool[rng.Next(userIdPool.Length)];
            logs.Add(new OpsApiLog
            {
                Method = ep.Method,
                Path = ep.Path,
                StatusCode = status,
                ElapsedMs = elapsed,
                ClientIp = $"192.168.10.{rng.Next(20, 96)}",
                UserId = userId,
                TraceId = Guid.NewGuid().ToString("N"),
                CreatedAt = createdAt
            });
        }
        logs.Sort((a, b) => a.CreatedAt.CompareTo(b.CreatedAt));
        _db.OpsApiLogs.AddRange(logs);
        await _db.SaveChangesAsync();
    }

    /// <summary>生成 36 条近 7 天的写操作审计记录，便于系统操作日志页面直接演示筛选与分页。</summary>
    private async Task SeedOperationLogsAsync(DateTime now, Dictionary<string, int> userIds)
    {
        var scenarios = new (string Username, string Module, string Action, string Method, string Path, string Summary, bool Success, string? Error)[]
        {
            ("admin", "用户管理", "新增用户", "POST", "/api/sys/users", "{\"username\":\"zhoujie\",\"realName\":\"周杰\",\"roleId\":3,\"status\":1}", true, null),
            ("operator", "业务单据", "新增单据", "POST", "/api/documents", "{\"businessType\":\"PURCHASE\",\"title\":\"办公耗材补库采购\",\"amount\":12800}", true, null),
            ("auditor", "业务单据", "审核单据", "POST", "/api/documents/26/audit", "{\"approve\":true,\"comment\":\"资料齐全，同意办理\"}", true, null),
            ("operator", "客户管理", "修改客户", "PUT", "/api/customers/2", "{\"name\":\"恒远供应链有限公司\",\"level\":\"VIP\",\"creditLimit\":1500000}", true, null),
            ("admin", "角色权限", "配置角色权限", "PUT", "/api/sys/roles/2/permissions", "{\"permissionIds\":[2,3,5,6,7,8,9,10,11,12,13,18]}", true, null),
            ("operator", "订单管理", "新增订单", "POST", "/api/orders", "{\"customerId\":4,\"title\":\"数据治理咨询服务\",\"amount\":86000}", true, null),
            ("auditor", "业务单据", "审核单据", "POST", "/api/documents/27/audit", "{\"approve\":false,\"comment\":\"缺少必要的附件说明\"}", true, null),
            ("operator", "订单管理", "更新订单状态", "POST", "/api/orders/13/status", "{\"status\":\"PROCESSING\"}", true, null),
            ("admin", "任务调度", "立即触发任务", "POST", "/api/ops/jobs/1/trigger", "{}", true, null),
            ("operator", "订单管理", "新增订单", "POST", "/api/orders", "{\"customerId\":5,\"title\":\"临时增补采购\",\"amount\":980000}", false, "订单金额 ¥980,000.00 超出客户“鼎盛建筑工程有限公司”可用授信额度 ¥508,000.00"),
            ("admin", "数据同步", "立即同步", "POST", "/api/ops/sync-tasks/2/run", "{}", true, null),
            ("auditor", "认证", "用户登录", "POST", "/api/auth/login", "{\"username\":\"auditor\",\"password\":\"***\"}", true, null)
        };
        var logs = new List<SysOperationLog>(36);
        for (var i = 0; i < 36; i++)
        {
            var s = scenarios[i % scenarios.Length];
            logs.Add(new SysOperationLog
            {
                UserId = userIds.GetValueOrDefault(s.Username),
                Username = s.Username,
                Module = s.Module,
                Action = s.Action,
                HttpMethod = s.Method,
                RequestPath = s.Path,
                RequestSummary = s.Summary,
                ClientIp = $"192.168.10.{30 + i % 40}",
                IsSuccess = s.Success,
                ErrorMsg = s.Error,
                ElapsedMs = 45 + i * 17 % 260,
                // 前 3 条操作日志落在今天，其余按 4.5 小时间隔覆盖近 7 天，保证任何启动时刻“今日活跃”都有数据。
                CreatedAt = i < 3
                    ? now.Date + TimeSpan.FromTicks((long)((now - now.Date).Ticks * (0.85 - i * 0.25)))
                    : now.AddHours(-(i * 4.5 + 0.3))
            });
        }
        _db.SysOperationLogs.AddRange(logs);
        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// 绩效/线索/商机扩展的幂等初始化：旧库升级后自动补充新权限与角色授权，并在新表为空时写入演示数据。
    /// 新库首次启动时基线种子已包含新权限，本方法只负责写入线索、商机与月度指标。
    /// </summary>
    private async Task SeedPerformanceExtensionAsync(DateTime now, Dictionary<string, int> userIds)
    {
        if (!await _db.SysPermissions.AnyAsync(p => p.Code == "perf:view"))
        {
            await AddPerformancePermissionsAsync();
        }
        if (!await _db.BizLeads.AnyAsync() && !await _db.BizOpportunities.AnyAsync())
        {
            await SeedPipelineAsync(now, userIds);
        }
        if (!await _db.PerfMonthlyTargets.AnyAsync())
        {
            await SeedTargetsAsync(now, userIds);
        }
    }

    /// <summary>旧库升级路径：向 menu:biz 下追加线索/商机/绩效菜单与按钮权限，并授予内置角色。</summary>
    private async Task AddPerformancePermissionsAsync()
    {
        var parentId = await _db.SysPermissions.Where(p => p.Code == "menu:biz").Select(p => p.Id).FirstOrDefaultAsync();
        if (parentId == 0)
        {
            throw new InvalidOperationException("缺少 menu:biz 权限分组，无法初始化线索/商机/绩效扩展权限");
        }

        var codeToId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var menus = new (string Code, string Name, string Route, int Sort, (string Code, string Name)[] Buttons)[]
        {
            ("biz:lead:view", "线索管理", "/leads", 4, new[] { ("biz:lead:manage", "维护线索与转商机") }),
            ("biz:opportunity:view", "商机管理", "/opportunities", 5, new[] { ("biz:opportunity:manage", "维护商机与阶段推进") }),
            ("perf:view", "绩效自动核算", "/performance", 6, new[] { ("perf:target:manage", "录入与调整指标"), ("perf:view:all", "查看全员绩效") })
        };
        foreach (var menu in menus)
        {
            var menuEntity = new SysPermission
            {
                ParentId = parentId,
                Code = menu.Code,
                Name = menu.Name,
                Type = PermissionType.MENU,
                RoutePath = menu.Route,
                SortOrder = menu.Sort
            };
            _db.SysPermissions.Add(menuEntity);
            await _db.SaveChangesAsync();
            codeToId[menu.Code] = menuEntity.Id;
            var order = 1;
            foreach (var button in menu.Buttons)
            {
                var buttonEntity = new SysPermission
                {
                    ParentId = menuEntity.Id,
                    Code = button.Code,
                    Name = button.Name,
                    Type = PermissionType.BUTTON,
                    RoutePath = null,
                    SortOrder = order++
                };
                _db.SysPermissions.Add(buttonEntity);
                await _db.SaveChangesAsync();
                codeToId[button.Code] = buttonEntity.Id;
            }
        }

        var roles = await _db.SysRoles.Where(r => r.Code == "ADMIN" || r.Code == "AUDITOR" || r.Code == "OPERATOR").ToListAsync();
        var grants = new Dictionary<string, string[]>
        {
            ["ADMIN"] = new[] { "biz:lead:view", "biz:lead:manage", "biz:opportunity:view", "biz:opportunity:manage", "perf:view", "perf:target:manage", "perf:view:all" },
            ["AUDITOR"] = new[] { "biz:lead:view", "biz:opportunity:view", "perf:view" },
            ["OPERATOR"] = new[] { "biz:lead:view", "biz:lead:manage", "biz:opportunity:view", "biz:opportunity:manage", "perf:view" }
        };
        foreach (var role in roles)
        {
            if (!grants.TryGetValue(role.Code, out var codes)) continue;
            foreach (var code in codes)
            {
                _db.SysRolePermissions.Add(new SysRolePermission { RoleId = role.Id, PermissionId = codeToId[code] });
            }
        }
        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// 写入近 14 条线索（内部将 7 条有效线索转为 9 个商机中的 7 个，另 2 个商机为直接创建），
    /// 时间全部落在当前自然月内，保证首次启动时绩效页即有真实的线索/商机达成数据。
    /// </summary>
    private async Task SeedPipelineAsync(DateTime now, Dictionary<string, int> userIds)
    {
        var operatorId = userIds.GetValueOrDefault("operator", 0);
        var adminId = userIds.GetValueOrDefault("admin", 0);
        if (operatorId <= 0 || adminId <= 0) return;
        var customers = await _db.BizCustomers.OrderBy(c => c.Id).ToListAsync();
        if (customers.Count == 0) return;
        var ownerIds = new[] { operatorId, adminId };
        var users = await _db.SysUsers.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.RealName);
        var userDepts = await _db.SysUsers.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.DeptId);

        // 线索索引 0-9 归属业务员（9 条有效 + 1 条无效），10-13 归属管理员（3 条有效 + 1 条无效）。
        var leadSeeds = new[]
        {
            new LeadSeed("华辰科技二期数字化咨询线索", 0, "张伟", "13800138001", LeadSource.REFERRAL, 120_000m, 0, LeadStatus.CONVERTED, "老客户增购，预算已确认", 0),
            new LeadSeed("恒远供应链仓储优化线索", 1, "李娜", "13800138002", LeadSource.EXHIBITION, 80_000m, 0, LeadStatus.CONVERTED, "展会现场登记，计划升级调度模块", 1),
            new LeadSeed("星河智能制造质检系统线索", 2, "王强", "13800138003", LeadSource.PHONE, 150_000m, 0, LeadStatus.CONVERTED, "质检数据人工统计效率低，有明确痛点", 2),
            new LeadSeed("蓝海数字科技数据治理线索", 3, "赵敏", "13800138004", LeadSource.WEBSITE, 90_000m, 0, LeadStatus.CONVERTED, "官网留资，需梳理主数据标准", 3),
            new LeadSeed("鼎盛建筑工程项目管理线索", 4, "刘洋", "13800138005", LeadSource.REFERRAL, 140_000m, 0, LeadStatus.CONVERTED, "项目成本管控诉求，已转商机跟进", 4),
            new LeadSeed("青禾医疗患者随访平台线索", 5, "陈静", "13800138006", LeadSource.ADS, 60_000m, 0, LeadStatus.FOLLOWING, "已完成首次需求沟通，等待方案确认", null),
            new LeadSeed("远航物流运单系统优化线索", 6, "周涛", "13800138007", LeadSource.WEBSITE, 35_000m, 0, LeadStatus.FOLLOWING, "现有运单打印效率低，正在收集需求", null),
            new LeadSeed("启明新能源能耗监测平台线索", 7, "孙丽", "13800138008", LeadSource.PHONE, 70_000m, 0, LeadStatus.NEW, "电话咨询，待安排首次拜访", null),
            new LeadSeed("瑞丰食品经销商门户线索", 7, "钱峰", "13912340001", LeadSource.EXHIBITION, 45_000m, 0, LeadStatus.NEW, "行业展会获取，待资格确认", null, "瑞丰食品有限公司"),
            new LeadSeed("本地生活服务平台合作线索", 7, "吴女士", "13912340002", LeadSource.OTHER, 8_000m, 0, LeadStatus.INVALID, "个人渠道，无企业主体与明确预算", null, "个人渠道"),
            new LeadSeed("华辰科技集团级协同平台线索", 0, "张伟", "13800138001", LeadSource.REFERRAL, 260_000m, 1, LeadStatus.CONVERTED, "集团多子公司协同需求，重点跟进", 6),
            new LeadSeed("恒远供应链结算中心线索", 1, "李娜", "13800138002", LeadSource.EXHIBITION, 150_000m, 1, LeadStatus.CONVERTED, "财务共享中心建设规划", 7),
            new LeadSeed("蓝海数字科技 AI 报表线索", 3, "赵敏", "13800138004", LeadSource.WEBSITE, 110_000m, 1, LeadStatus.FOLLOWING, "希望将现有报表升级为智能分析", null),
            new LeadSeed("个人兼职合作线索", 5, "王先生", "13912340003", LeadSource.OTHER, 5_000m, 1, LeadStatus.INVALID, "非目标客户，暂不跟进", null, "个人渠道")
        };

        var leadEntries = new List<(LeadSeed Spec, int Index, BizLead Entity)>();
        for (var i = 0; i < leadSeeds.Length; i++)
        {
            var seed = leadSeeds[i];
            var customer = customers[Math.Min(seed.CustomerIndex, customers.Count - 1)];
            var createdAt = CurrentMonthTime(now, i, leadSeeds.Length);
            var entity = new BizLead
            {
                Name = seed.Name,
                CompanyName = seed.CompanyNameOverride ?? customer.Name,
                ContactName = seed.ContactName,
                ContactPhone = seed.ContactPhone,
                Source = seed.Source,
                EstimatedAmount = seed.EstimatedAmount,
                OwnerId = ownerIds[seed.OwnerIndex],
                OwnerDeptId = userDepts.GetValueOrDefault(ownerIds[seed.OwnerIndex]),
                Status = seed.Status,
                Remark = seed.Remark,
                CreatedAt = createdAt,
                UpdatedAt = createdAt
            };
            leadEntries.Add((seed, i, entity));
        }
        var leadDailySeq = new Dictionary<string, int>();
        foreach (var item in leadEntries.OrderBy(x => x.Entity.CreatedAt).ThenBy(x => x.Index))
        {
            var dayKey = item.Entity.CreatedAt.ToString("yyyyMMdd");
            leadDailySeq[dayKey] = leadDailySeq.GetValueOrDefault(dayKey) + 1;
            item.Entity.LeadNo = $"LS{dayKey}{leadDailySeq[dayKey]:D3}";
        }
        _db.BizLeads.AddRange(leadEntries.Select(x => x.Entity));
        await _db.SaveChangesAsync();

        var oppSeeds = new[]
        {
            new OppSeed("华辰科技二期数字化咨询项目", 0, 0, OpportunityStage.WON, 120_000m, 0, "方案与报价已确认，合同流程已完成"),
            new OppSeed("恒远供应链仓储优化项目", 1, 1, OpportunityStage.NEGOTIATION, 80_000m, 0, "商务条款沟通中，预计月底前签约"),
            new OppSeed("星河智能制造质检系统项目", 2, 2, OpportunityStage.PROPOSAL, 150_000m, 0, "已提交方案与报价，等待客户评审"),
            new OppSeed("蓝海数字科技数据治理项目", 3, 3, OpportunityStage.QUALIFICATION, 90_000m, 0, "已完成需求访谈，待输出范围说明"),
            new OppSeed("鼎盛建筑工程项目管理平台", 4, 4, OpportunityStage.LOST, 140_000m, 0, "客户本年度预算冻结，项目暂停"),
            new OppSeed("青禾医疗绩效管理升级项目", null, 5, OpportunityStage.NEGOTIATION, 68_000m, 0, "老客户二次合作，商务谈判中"),
            new OppSeed("华辰科技集团级协同平台", 10, 0, OpportunityStage.WON, 260_000m, 1, "集团级重点项目，已完成赢单"),
            new OppSeed("恒远供应链结算中心项目", 11, 1, OpportunityStage.PROPOSAL, 150_000m, 1, "方案报价阶段，等待财务负责人反馈"),
            new OppSeed("蓝海数字科技 AI 报表项目", null, 3, OpportunityStage.NEGOTIATION, 110_000m, 1, "重点客户增购，谈判中")
        };

        var oppEntries = new List<(OppSeed Spec, int Index, BizOpportunity Entity)>();
        for (var j = 0; j < oppSeeds.Length; j++)
        {
            var seed = oppSeeds[j];
            BizLead? lead = seed.LeadSeedIndex.HasValue ? leadEntries[seed.LeadSeedIndex.Value].Entity : null;
            var customer = customers[Math.Min(seed.CustomerIndex, customers.Count - 1)];
            // 由线索转化的商机创建时间晚于线索 2-5 小时；直接创建的商机按本月时间轴落在中后段。
            var createdAt = lead is not null
                ? Clamp(lead.CreatedAt.AddHours(2 + j % 4).AddMinutes(15 + j * 3), lead.CreatedAt, now)
                : CurrentMonthTime(now, 14 + j, 24);
            DateTime updatedAt;
            DateTime? wonAt = null;
            if (seed.Stage == OpportunityStage.WON)
            {
                wonAt = Clamp(createdAt.AddHours(5 + j % 3), createdAt, now);
                updatedAt = wonAt.Value;
            }
            else if (seed.Stage == OpportunityStage.LOST)
            {
                updatedAt = Clamp(createdAt.AddHours(6), createdAt, now);
            }
            else
            {
                updatedAt = createdAt;
            }
            var entity = new BizOpportunity
            {
                Title = seed.Title,
                LeadId = lead?.Id,
                CustomerId = customer.Id,
                CompanyName = customer.Name,
                ContactName = lead?.ContactName ?? customer.ContactName,
                ContactPhone = lead?.ContactPhone ?? customer.ContactPhone,
                EstimatedAmount = seed.EstimatedAmount,
                Stage = seed.Stage,
                OwnerId = ownerIds[seed.OwnerIndex],
                OwnerDeptId = userDepts.GetValueOrDefault(ownerIds[seed.OwnerIndex]),
                ExpectedCloseDate = createdAt.Date.AddDays(20 + j % 12),
                WonAt = wonAt,
                OrderId = null,
                Remark = seed.Remark,
                CreatedAt = createdAt,
                UpdatedAt = updatedAt
            };
            oppEntries.Add((seed, j, entity));
        }
        var oppDailySeq = new Dictionary<string, int>();
        foreach (var item in oppEntries.OrderBy(x => x.Entity.CreatedAt).ThenBy(x => x.Index))
        {
            var dayKey = item.Entity.CreatedAt.ToString("yyyyMMdd");
            oppDailySeq[dayKey] = oppDailySeq.GetValueOrDefault(dayKey) + 1;
            item.Entity.OppNo = $"OP{dayKey}{oppDailySeq[dayKey]:D3}";
        }
        _db.BizOpportunities.AddRange(oppEntries.Select(x => x.Entity));
        await _db.SaveChangesAsync();

        // 回写已转化线索的状态与转化时间，保持线索列表“已转商机”记录完整。
        foreach (var item in leadEntries)
        {
            if (item.Spec.ConvertedOppIndex is null) continue;
            var opp = oppEntries[item.Spec.ConvertedOppIndex.Value].Entity;
            item.Entity.Status = LeadStatus.CONVERTED;
            item.Entity.ConvertedAt = opp.CreatedAt;
            item.Entity.UpdatedAt = opp.CreatedAt;
        }
        await _db.SaveChangesAsync();
    }

    /// <summary>写入当前自然月的两份演示指标：业务员（陈明）与管理岗（系统管理员），用于展示不同达成率与等级。</summary>
    private async Task SeedTargetsAsync(DateTime now, Dictionary<string, int> userIds)
    {
        var adminId = userIds.GetValueOrDefault("admin", 0);
        var operatorId = userIds.GetValueOrDefault("operator", 0);
        if (adminId <= 0 || operatorId <= 0) return;
        var month = now.ToString("yyyy-MM");
        var targets = new List<PerfMonthlyTarget>
        {
            new()
            {
                Month = month, UserId = operatorId, LeadTargetCount = 10, OpportunityTargetCount = 6,
                OrderTargetCount = 10, OrderTargetAmount = 1_100_000m, CommissionRate = 3.00m, BonusBase = 3_000m,
                Remark = "月初录入：聚焦线索转化与重点客户成交", CreatedBy = adminId, CreatedAt = now, UpdatedAt = now
            },
            new()
            {
                Month = month, UserId = adminId, LeadTargetCount = 5, OpportunityTargetCount = 3,
                OrderTargetCount = 4, OrderTargetAmount = 600_000m, CommissionRate = 2.00m, BonusBase = 4_000m,
                Remark = "管理岗兼顾重点客户与团队目标", CreatedBy = adminId, CreatedAt = now, UpdatedAt = now
            }
        };
        _db.PerfMonthlyTargets.AddRange(targets);
        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// 组织与数据权限扩展：新库补齐角色数据范围修正，旧库升级时创建新组织/岗位角色/账号，
    /// 并回填存量线索、商机、订单、单据、客户与部门路径，保证数据分级立即可用。
    /// </summary>
    private async Task SeedOrgDataScopeExtensionAsync(DateTime now, Dictionary<string, int> userIds)
    {
        await RebuildDeptPathsAsync();

        // 旧库内置角色默认数据范围修正：管理员/审核员看全部，业务专员仅本人。
        var legacyRoles = await _db.SysRoles.Where(r => r.Code == "ADMIN" || r.Code == "AUDITOR" || r.Code == "OPERATOR").ToListAsync();
        var changed = false;
        foreach (var role in legacyRoles)
        {
            var expected = role.Code is "ADMIN" or "AUDITOR" ? DataScope.ALL : DataScope.SELF;
            if (role.DataScope != expected)
            {
                role.DataScope = expected;
                changed = true;
            }
        }
        if (changed) await _db.SaveChangesAsync();

        if (!await _db.SysRoles.AnyAsync(r => r.Code == "BOSS"))
        {
            await AddOrgAndRoleExtensionAsync(now);
        }
        else
        {
            var newRoles = await _db.SysRoles
                .Where(r => r.Code == "BOSS" || r.Code == "DIRECTOR" || r.Code == "SALES_SUPERVISOR" || r.Code == "SALES")
                .ToListAsync();
            foreach (var role in newRoles)
            {
                var expected = role.Code switch
                {
                    "BOSS" => DataScope.ALL,
                    "DIRECTOR" or "SALES_SUPERVISOR" => DataScope.DEPT_AND_CHILDREN,
                    _ => DataScope.SELF
                };
                if (role.DataScope != expected)
                {
                    role.DataScope = expected;
                    changed = true;
                }
            }
            if (changed) await _db.SaveChangesAsync();
        }

        await BackfillDataScopeAsync();
    }

    /// <summary>旧库升级：保留现有根部门作为总公司，在其下补齐业务中心/销售组、岗位角色与演示账号。</summary>
    private async Task AddOrgAndRoleExtensionAsync(DateTime now)
    {
        var company = await _db.SysDepartments.Where(d => d.ParentId == null).OrderBy(d => d.Id).FirstOrDefaultAsync();
        if (company is null)
        {
            company = new SysDepartment
            {
                Name = "总公司", Leader = "老板", Type = DepartmentType.COMPANY, SortOrder = 1, Status = 1,
                CreatedAt = now, Path = "/"
            };
            _db.SysDepartments.Add(company);
            await _db.SaveChangesAsync();
        }
        else
        {
            company.Type = DepartmentType.COMPANY;
            if (string.IsNullOrWhiteSpace(company.Leader)) company.Leader = "老板";
        }

        var basicCenter = await EnsureChildDeptAsync(company.Id, "基础业务中心", "总监", DepartmentType.BUSINESS_CENTER, 10, now);
        var innovCenter = await EnsureChildDeptAsync(company.Id, "创新业务中心", "总监", DepartmentType.BUSINESS_CENTER, 20, now);
        var basicTeam = await EnsureChildDeptAsync(basicCenter.Id, "基础销售组", "销售主管", DepartmentType.SALES_TEAM, 1, now);
        var innovTeam = await EnsureChildDeptAsync(innovCenter.Id, "创新销售组", "销售主管", DepartmentType.SALES_TEAM, 1, now);
        await _db.SaveChangesAsync();

        var perms = await _db.SysPermissions.AsNoTracking().ToListAsync();
        var codeToId = perms.ToDictionary(p => p.Code, p => p.Id, StringComparer.OrdinalIgnoreCase);
        var parentByCode = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var permCodeById = perms.ToDictionary(p => p.Id, p => p.Code);
        foreach (var p in perms)
        {
            parentByCode[p.Code] = p.ParentId.HasValue && permCodeById.TryGetValue(p.ParentId.Value, out var parentCode)
                ? parentCode
                : null;
        }

        var roleSpecs = new (string Code, string Name, string Description, DataScope Scope)[]
        {
            ("BOSS", "老板", "查看全部业务与经营数据，可配置角色与人员权限", DataScope.ALL),
            ("DIRECTOR", "总监", "查看并管理本业务中心及下属销售团队的客户、线索、商机、订单与绩效", DataScope.DEPT_AND_CHILDREN),
            ("SALES_SUPERVISOR", "销售主管", "查看并管理本销售团队的业务数据与成员绩效", DataScope.DEPT_AND_CHILDREN),
            ("SALES", "销售人员", "仅查看和维护本人名下的客户、线索、商机、订单与绩效", DataScope.SELF)
        };
        var roleIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var spec in roleSpecs)
        {
            var role = await _db.SysRoles.FirstOrDefaultAsync(r => r.Code == spec.Code);
            if (role is null)
            {
                role = new SysRole
                {
                    Code = spec.Code,
                    Name = spec.Name,
                    Description = spec.Description,
                    DataScope = spec.Scope,
                    Status = 1,
                    CreatedAt = now
                };
                _db.SysRoles.Add(role);
                await _db.SaveChangesAsync();
            }
            else
            {
                role.DataScope = spec.Scope;
            }
            roleIds[spec.Code] = role.Id;
        }
        await _db.SaveChangesAsync();

        foreach (var spec in roleSpecs)
        {
            var roleId = roleIds[spec.Code];
            if (await _db.SysRolePermissions.AnyAsync(rp => rp.RoleId == roleId))
            {
                continue;
            }
            var codes = spec.Code switch
            {
                "BOSS" => codeToId.Keys.ToArray(),
                "DIRECTOR" => DirectorPermissionCodes(),
                "SALES_SUPERVISOR" => SupervisorPermissionCodes(),
                _ => SalesPermissionCodes()
            };
            foreach (var code in ExpandWithAncestors(codes, parentByCode))
            {
                if (codeToId.TryGetValue(code, out var permissionId))
                {
                    _db.SysRolePermissions.Add(new SysRolePermission { RoleId = roleId, PermissionId = permissionId });
                }
            }
        }
        await _db.SaveChangesAsync();

        var userSpecs = new (string Username, string RealName, string Password, string RoleCode, int DeptId, string Email, string Phone, DateTime? LastLoginAt)[]
        {
            ("boss", "周明远", "Boss@123", "BOSS", company.Id, "boss@esp.local", "13800000010", now.AddHours(-4)),
            ("director_basic", "刘志远", "Director@123", "DIRECTOR", basicCenter.Id, "director_basic@esp.local", "13800000011", now.AddHours(-6)),
            ("supervisor_basic", "张海峰", "Super@123", "SALES_SUPERVISOR", basicTeam.Id, "supervisor_basic@esp.local", "13800000012", now.AddHours(-8)),
            ("sales_basic", "李欣然", "Sales@123", "SALES", basicTeam.Id, "sales_basic@esp.local", "13800000013", now.AddHours(-10)),
            ("sales_basic2", "王浩", "Sales@123", "SALES", basicTeam.Id, "sales_basic2@esp.local", "13800000014", now.AddHours(-12)),
            ("director_innov", "赵文博", "Director@123", "DIRECTOR", innovCenter.Id, "director_innov@esp.local", "13800000021", now.AddHours(-7)),
            ("supervisor_innov", "陈思雨", "Super@123", "SALES_SUPERVISOR", innovTeam.Id, "supervisor_innov@esp.local", "13800000022", now.AddHours(-9)),
            ("sales_innov", "孙宇", "Sales@123", "SALES", innovTeam.Id, "sales_innov@esp.local", "13800000023", now.AddHours(-11)),
            ("sales_innov2", "周琳", "Sales@123", "SALES", innovTeam.Id, "sales_innov2@esp.local", "13800000024", now.AddHours(-13))
        };
        foreach (var spec in userSpecs)
        {
            if (await _db.SysUsers.AnyAsync(u => u.Username == spec.Username)) continue;
            _db.SysUsers.Add(new SysUser
            {
                Username = spec.Username,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(spec.Password),
                RealName = spec.RealName,
                DeptId = spec.DeptId,
                Email = spec.Email,
                Phone = spec.Phone,
                RoleId = roleIds[spec.RoleCode],
                Status = 1,
                LastLoginAt = spec.LastLoginAt,
                CreatedAt = now.AddMonths(-6)
            });
        }
        await _db.SaveChangesAsync();
        await RebuildDeptPathsAsync();
    }

    private async Task<SysDepartment> EnsureChildDeptAsync(int parentId, string name, string leader,
        DepartmentType type, int sortOrder, DateTime now)
    {
        var dept = await _db.SysDepartments.FirstOrDefaultAsync(d => d.ParentId == parentId && d.Name == name);
        if (dept is not null)
        {
            dept.Type = type;
            if (string.IsNullOrWhiteSpace(dept.Leader)) dept.Leader = leader;
            return dept;
        }
        dept = new SysDepartment
        {
            ParentId = parentId,
            Name = name,
            Leader = leader,
            Type = type,
            SortOrder = sortOrder,
            Status = 1,
            CreatedAt = now,
            Path = "/"
        };
        _db.SysDepartments.Add(dept);
        await _db.SaveChangesAsync();
        return dept;
    }

    /// <summary>按父子关系重建全部部门物化路径（根为 /，子节点追加 父路径 + 自身 ID + /）。</summary>
    private async Task RebuildDeptPathsAsync()
    {
        var all = await _db.SysDepartments.ToListAsync();
        if (all.Count == 0) return;
        var byId = all.ToDictionary(d => d.Id);
        var visited = new HashSet<int>();
        var queue = new Queue<SysDepartment>();
        foreach (var dept in all.Where(d => d.ParentId is null || !byId.ContainsKey(d.ParentId.Value)).OrderBy(d => d.Id))
        {
            dept.Path = $"/{dept.Id}/";
            visited.Add(dept.Id);
            queue.Enqueue(dept);
        }
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var child in all.Where(d => d.ParentId == current.Id).OrderBy(d => d.Id))
            {
                if (!visited.Add(child.Id)) continue;
                child.Path = $"{current.Path}{child.Id}/";
                queue.Enqueue(child);
            }
        }
        await _db.SaveChangesAsync();
    }

    /// <summary>回填存量业务数据的归属部门快照；客户优先跟随首笔订单负责人，其次保持原归属。</summary>
    private async Task BackfillDataScopeAsync()
    {
        var userDepts = await _db.SysUsers.AsNoTracking().Where(u => u.DeptId != null)
            .ToDictionaryAsync(u => u.Id, u => u.DeptId!.Value);
        var changed = false;

        foreach (var lead in await _db.BizLeads.Where(l => l.OwnerDeptId == null).ToListAsync())
        {
            if (userDepts.TryGetValue(lead.OwnerId, out var dept))
            {
                lead.OwnerDeptId = dept;
                changed = true;
            }
        }
        foreach (var opp in await _db.BizOpportunities.Where(o => o.OwnerDeptId == null).ToListAsync())
        {
            if (userDepts.TryGetValue(opp.OwnerId, out var dept))
            {
                opp.OwnerDeptId = dept;
                changed = true;
            }
        }
        foreach (var order in await _db.BizOrders.Where(o => o.OwnerDeptId == null).ToListAsync())
        {
            if (userDepts.TryGetValue(order.OwnerId, out var dept))
            {
                order.OwnerDeptId = dept;
                changed = true;
            }
        }
        if (changed)
        {
            await _db.SaveChangesAsync();
            changed = false;
        }

        var orderRefs = await _db.BizOrders.AsNoTracking()
            .Select(o => new { o.Id, o.CustomerId, o.OwnerId, o.OwnerDeptId })
            .ToListAsync();
        var orderOwnerDept = orderRefs.ToDictionary(o => o.Id, o => o.OwnerDeptId);
        foreach (var doc in await _db.BizDocuments.Where(d => d.ApplicantDeptId == null).ToListAsync())
        {
            int? dept = null;
            if (doc.RefOrderId.HasValue && orderOwnerDept.TryGetValue(doc.RefOrderId.Value, out var orderDept))
            {
                dept = orderDept;
            }
            if (dept is null && userDepts.TryGetValue(doc.ApplicantId, out var userDept))
            {
                dept = userDept;
            }
            if (dept.HasValue)
            {
                doc.ApplicantDeptId = dept;
                changed = true;
            }
        }
        if (changed)
        {
            await _db.SaveChangesAsync();
            changed = false;
        }

        var fallbackOwner = await _db.SysUsers.AsNoTracking()
            .Where(u => u.Role != null && u.Role.Code == "ADMIN" && u.DeptId != null)
            .Select(u => new { u.Id, DeptId = u.DeptId!.Value })
            .FirstOrDefaultAsync();
        foreach (var customer in await _db.BizCustomers.Where(c => c.OwnerDeptId == null).ToListAsync())
        {
            var firstOrder = orderRefs.Where(o => o.CustomerId == customer.Id).OrderBy(o => o.Id).FirstOrDefault();
            if (firstOrder is not null)
            {
                customer.OwnerId ??= firstOrder.OwnerId;
                var dept = firstOrder.OwnerDeptId
                           ?? (userDepts.TryGetValue(firstOrder.OwnerId, out var userDept) ? userDept : (int?)null);
                if (dept.HasValue)
                {
                    customer.OwnerDeptId = dept;
                    changed = true;
                }
            }
            else if (fallbackOwner is not null)
            {
                // 无任何订单的历史客户归属到系统管理员所在部门，避免出现无归属的“孤儿客户”。
                customer.OwnerId ??= fallbackOwner.Id;
                customer.OwnerDeptId = fallbackOwner.DeptId;
                changed = true;
            }
        }
        if (changed) await _db.SaveChangesAsync();
    }

    /// <summary>
    /// 生成当前自然月内的时间点：按 (index+1)/(total+1) 的比例分布在月初至当前时刻之间，
    /// 保证任何日期启动时演示线索与商机都归属于当前考核月份。
    /// </summary>
    private static DateTime CurrentMonthTime(DateTime now, int index, int total)
    {
        var monthStart = new DateTime(now.Year, now.Month, 1);
        var elapsed = now - monthStart;
        if (elapsed <= TimeSpan.Zero) return now;
        var fraction = (index + 1.0) / (total + 1.0);
        return monthStart + TimeSpan.FromTicks((long)(elapsed.Ticks * fraction));
    }
}
