using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EnterpriseServicePlatform.Data;

/// <summary>EF Core 设计时上下文工厂：仅用于生成迁移，不连接数据库、不执行启动迁移与种子逻辑。</summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
                               ?? "Server=localhost;Port=3306;Database=enterprise_service_platform;User=root;Password=CHANGE_ME;CharSet=utf8mb4;SslMode=None;AllowPublicKeyRetrieval=True;";
        var versionText = Environment.GetEnvironmentVariable("Database__ServerVersion") ?? "5.7.44";
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseMySql(connectionString, new MySqlServerVersion(Version.Parse(versionText)))
            .Options;
        return new AppDbContext(options);
    }
}
