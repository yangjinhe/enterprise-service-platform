using System.Text.RegularExpressions;
using EnterpriseServicePlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Data;

/// <summary>EF Core 数据上下文：统一使用小写蛇形表名/列名，并把枚举以字符串形式落库。</summary>
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<SysDepartment> SysDepartments => Set<SysDepartment>();
    public DbSet<SysUser> SysUsers => Set<SysUser>();
    public DbSet<SysRole> SysRoles => Set<SysRole>();
    public DbSet<SysPermission> SysPermissions => Set<SysPermission>();
    public DbSet<SysRolePermission> SysRolePermissions => Set<SysRolePermission>();
    public DbSet<SysUserPermission> SysUserPermissions => Set<SysUserPermission>();
    public DbSet<SysOperationLog> SysOperationLogs => Set<SysOperationLog>();

    public DbSet<BizCustomer> BizCustomers => Set<BizCustomer>();
    public DbSet<BizOrder> BizOrders => Set<BizOrder>();
    public DbSet<BizDocument> BizDocuments => Set<BizDocument>();
    public DbSet<BizDocumentAudit> BizDocumentAudits => Set<BizDocumentAudit>();
    public DbSet<BizLead> BizLeads => Set<BizLead>();
    public DbSet<BizOpportunity> BizOpportunities => Set<BizOpportunity>();
    public DbSet<PerfMonthlyTarget> PerfMonthlyTargets => Set<PerfMonthlyTarget>();

    public DbSet<OpsApiLog> OpsApiLogs => Set<OpsApiLog>();
    public DbSet<OpsServiceNode> OpsServiceNodes => Set<OpsServiceNode>();
    public DbSet<OpsSyncTask> OpsSyncTasks => Set<OpsSyncTask>();
    public DbSet<OpsScheduledJob> OpsScheduledJobs => Set<OpsScheduledJob>();
    public DbSet<OpsJobLog> OpsJobLogs => Set<OpsJobLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // 权限与系统审计域
        modelBuilder.Entity<SysDepartment>(e =>
        {
            e.ToTable("sys_departments");
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Leader).HasMaxLength(50);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Path).HasMaxLength(200).IsRequired();
            e.HasIndex(x => x.ParentId);
            e.HasIndex(x => x.Path);
        });

        modelBuilder.Entity<SysUser>(e =>
        {
            e.ToTable("sys_users");
            e.Property(x => x.Username).HasMaxLength(50).IsRequired();
            e.Property(x => x.PasswordHash).HasMaxLength(100).IsRequired();
            e.Property(x => x.RealName).HasMaxLength(50).IsRequired();
            e.Property(x => x.Email).HasMaxLength(100);
            e.Property(x => x.Phone).HasMaxLength(30);
            e.HasIndex(x => x.Username).IsUnique();
            e.HasOne(x => x.Role).WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Dept).WithMany().HasForeignKey(x => x.DeptId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SysRole>(e =>
        {
            e.ToTable("sys_roles");
            e.Property(x => x.Code).HasMaxLength(50).IsRequired();
            e.Property(x => x.Name).HasMaxLength(50).IsRequired();
            e.Property(x => x.Description).HasMaxLength(200);
            e.Property(x => x.DataScope).HasConversion<string>().HasMaxLength(30);
            e.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<SysPermission>(e =>
        {
            e.ToTable("sys_permissions");
            e.Property(x => x.Code).HasMaxLength(100).IsRequired();
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.RoutePath).HasMaxLength(200);
            e.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<SysRolePermission>(e =>
        {
            e.ToTable("sys_role_permissions");
            e.HasKey(x => new { x.RoleId, x.PermissionId });
            e.HasOne(x => x.Role).WithMany(r => r.RolePermissions).HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Permission).WithMany().HasForeignKey(x => x.PermissionId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SysUserPermission>(e =>
        {
            e.ToTable("sys_user_permissions");
            e.HasKey(x => new { x.UserId, x.PermissionId });
            e.Property(x => x.Effect).HasConversion<string>().HasMaxLength(10);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Permission).WithMany().HasForeignKey(x => x.PermissionId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.PermissionId);
        });

        modelBuilder.Entity<SysOperationLog>(e =>
        {
            e.ToTable("sys_operation_logs");
            e.Property(x => x.Username).HasMaxLength(50);
            e.Property(x => x.Module).HasMaxLength(50);
            e.Property(x => x.Action).HasMaxLength(50);
            e.Property(x => x.HttpMethod).HasMaxLength(10);
            e.Property(x => x.RequestPath).HasMaxLength(300);
            e.Property(x => x.RequestSummary).HasColumnType("text");
            e.Property(x => x.ClientIp).HasMaxLength(64);
            e.Property(x => x.ErrorMsg).HasMaxLength(1000);
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => x.Username);
        });

        // 业务核心域
        modelBuilder.Entity<BizCustomer>(e =>
        {
            e.ToTable("biz_customers");
            e.Property(x => x.CustomerCode).HasMaxLength(50).IsRequired();
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.Level).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.ContactName).HasMaxLength(50);
            e.Property(x => x.ContactPhone).HasMaxLength(30);
            e.Property(x => x.CreditLimit).HasColumnType("decimal(18,2)");
            e.HasIndex(x => x.CustomerCode).IsUnique();
            e.HasIndex(x => x.OwnerDeptId);
            e.HasIndex(x => x.OwnerId);
        });

        modelBuilder.Entity<BizOrder>(e =>
        {
            e.ToTable("biz_orders");
            e.Property(x => x.OrderNo).HasMaxLength(50).IsRequired();
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.Amount).HasColumnType("decimal(18,2)");
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Remark).HasMaxLength(500);
            e.HasIndex(x => x.OrderNo).IsUnique();
            e.HasIndex(x => x.CustomerId);
            e.HasIndex(x => x.OpportunityId);
            e.HasIndex(x => x.OwnerDeptId);
            e.HasOne(x => x.Customer).WithMany(c => c.Orders).HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Opportunity).WithMany().HasForeignKey(x => x.OpportunityId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<BizDocument>(e =>
        {
            e.ToTable("biz_documents");
            e.Property(x => x.DocNo).HasMaxLength(50).IsRequired();
            e.Property(x => x.BusinessType).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.ApplicantName).HasMaxLength(50);
            e.Property(x => x.RequestService).HasMaxLength(100);
            e.Property(x => x.Amount).HasColumnType("decimal(18,2)");
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.PayloadJson).HasColumnType("longtext");
            e.HasIndex(x => x.DocNo).IsUnique();
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => new { x.RefOrderId, x.BusinessType });
            e.HasIndex(x => x.ApplicantDeptId);
            e.HasOne(x => x.RefOrder).WithMany().HasForeignKey(x => x.RefOrderId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<BizDocumentAudit>(e =>
        {
            e.ToTable("biz_document_audits");
            e.Property(x => x.OperatorName).HasMaxLength(50);
            e.Property(x => x.FromStatus).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.ToStatus).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Action).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Comment).HasMaxLength(500);
            e.HasIndex(x => x.DocumentId);
            e.HasOne(x => x.Document).WithMany(d => d.Audits).HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
        });

        // 线索、商机与绩效核算域
        modelBuilder.Entity<BizLead>(e =>
        {
            e.ToTable("biz_leads");
            e.Property(x => x.LeadNo).HasMaxLength(50).IsRequired();
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.CompanyName).HasMaxLength(150).IsRequired();
            e.Property(x => x.ContactName).HasMaxLength(50);
            e.Property(x => x.ContactPhone).HasMaxLength(30);
            e.Property(x => x.Source).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.EstimatedAmount).HasColumnType("decimal(18,2)");
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Remark).HasMaxLength(500);
            e.HasIndex(x => x.LeadNo).IsUnique();
            e.HasIndex(x => x.OwnerId);
            e.HasIndex(x => x.OwnerDeptId);
            e.HasIndex(x => x.CreatedAt);
        });

        modelBuilder.Entity<BizOpportunity>(e =>
        {
            e.ToTable("biz_opportunities");
            e.Property(x => x.OppNo).HasMaxLength(50).IsRequired();
            e.Property(x => x.Title).HasMaxLength(150).IsRequired();
            e.Property(x => x.CompanyName).HasMaxLength(150).IsRequired();
            e.Property(x => x.ContactName).HasMaxLength(50);
            e.Property(x => x.ContactPhone).HasMaxLength(30);
            e.Property(x => x.EstimatedAmount).HasColumnType("decimal(18,2)");
            e.Property(x => x.Stage).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Remark).HasMaxLength(500);
            e.HasIndex(x => x.OppNo).IsUnique();
            e.HasIndex(x => x.OwnerId);
            e.HasIndex(x => x.OwnerDeptId);
            e.HasIndex(x => x.OrderId);
            e.HasIndex(x => x.CreatedAt);
            e.HasOne(x => x.Lead).WithOne(l => l.Opportunity).HasForeignKey<BizOpportunity>(x => x.LeadId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<PerfMonthlyTarget>(e =>
        {
            e.ToTable("perf_monthly_targets");
            e.Property(x => x.Month).HasMaxLength(7).IsRequired();
            e.Property(x => x.OrderTargetAmount).HasColumnType("decimal(18,2)");
            e.Property(x => x.CommissionRate).HasColumnType("decimal(5,2)");
            e.Property(x => x.BonusBase).HasColumnType("decimal(18,2)");
            e.Property(x => x.Remark).HasMaxLength(200);
            e.HasIndex(x => new { x.Month, x.UserId }).IsUnique();
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        // 运维监控与调度域
        modelBuilder.Entity<OpsApiLog>(e =>
        {
            e.ToTable("ops_api_logs");
            e.Property(x => x.Method).HasMaxLength(10).IsRequired();
            e.Property(x => x.Path).HasMaxLength(300).IsRequired();
            e.Property(x => x.ClientIp).HasMaxLength(64);
            e.Property(x => x.TraceId).HasMaxLength(64);
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => x.Path);
        });

        modelBuilder.Entity<OpsServiceNode>(e =>
        {
            e.ToTable("ops_service_nodes");
            e.Property(x => x.NodeName).HasMaxLength(100).IsRequired();
            e.Property(x => x.NodeType).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Endpoint).HasMaxLength(200);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.CpuPercent).HasColumnType("decimal(6,2)");
            e.Property(x => x.MemoryMb).HasColumnType("decimal(12,2)");
            e.Property(x => x.ExtraMetricLabel).HasMaxLength(200);
        });

        modelBuilder.Entity<OpsSyncTask>(e =>
        {
            e.ToTable("ops_sync_tasks");
            e.Property(x => x.TaskCode).HasMaxLength(60).IsRequired();
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.SourceTarget).HasMaxLength(200);
            e.Property(x => x.LastStatus).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.LastMessage).HasMaxLength(500);
            e.HasIndex(x => x.TaskCode).IsUnique();
        });

        modelBuilder.Entity<OpsScheduledJob>(e =>
        {
            e.ToTable("ops_scheduled_jobs");
            e.Property(x => x.JobCode).HasMaxLength(60).IsRequired();
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.HandlerKey).HasMaxLength(100).IsRequired();
            e.Property(x => x.LastStatus).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Description).HasMaxLength(500);
            e.HasIndex(x => x.JobCode).IsUnique();
            e.HasIndex(x => x.NextRunAt);
        });

        modelBuilder.Entity<OpsJobLog>(e =>
        {
            e.ToTable("ops_job_logs");
            e.Property(x => x.TriggerType).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.OutputMessage).HasColumnType("text");
            e.HasIndex(x => x.JobId);
            e.HasIndex(x => x.ExecutedAt);
            e.HasOne(x => x.Job).WithMany(j => j.Logs).HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
        });

        // 表名已显式指定，这里只把属性列名统一转换为 snake_case，避免每个字段手写 HasColumnName。
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                property.SetColumnName(ToSnakeCase(property.Name));
            }
        }
    }

    /// <summary>把 PascalCase 属性名转换为数据库使用的 snake_case 列名。</summary>
    private static string ToSnakeCase(string name)
    {
        return Regex.Replace(name, "(?<=[a-z0-9])([A-Z])", "_$1").ToLowerInvariant();
    }
}
