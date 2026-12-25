using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace EnterpriseServicePlatform.Services;

/// <summary>权限缓存运行指标，供服务节点页展示真实的内存缓存命中率。</summary>
public class CacheMetrics
{
    private long _hits;
    private long _misses;

    public void RecordHit() => Interlocked.Increment(ref _hits);
    public void RecordMiss() => Interlocked.Increment(ref _misses);
    public long Hits => Interlocked.Read(ref _hits);
    public long Misses => Interlocked.Read(ref _misses);

    /// <summary>返回缓存命中率百分比，尚无访问时返回 100。</summary>
    public decimal HitRate()
    {
        var hits = Hits;
        var total = hits + Misses;
        return total == 0 ? 100m : Math.Round(hits * 100m / total, 1);
    }
}

/// <summary>角色权限读取服务：使用 IMemoryCache 按角色缓存权限码，并在角色配置变化时主动失效。</summary>
public interface IPermissionService
{
    /// <summary>获取用户当前生效的权限码集合；用户禁用、角色禁用或不存在时返回空集合。</summary>
    Task<List<string>> GetUserPermissionCodesAsync(int userId);

    /// <summary>获取角色当前生效的权限码集合（带缓存）。</summary>
    Task<List<string>> GetRolePermissionCodesAsync(int roleId);

    /// <summary>角色或角色权限发生变化后清除对应缓存。</summary>
    void InvalidateRole(int roleId);

    /// <summary>用户角色或个人菜单权限发生变化后清除对应缓存。</summary>
    void InvalidateUser(int userId);
}

/// <summary>IPermissionService 的默认实现，ADMIN 角色始终拥有全部权限码。</summary>
public class PermissionService : IPermissionService
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly IMemoryCache _cache;
    private readonly CacheMetrics _metrics;

    public PermissionService(IDbContextFactory<AppDbContext> dbFactory, IMemoryCache cache, CacheMetrics metrics)
    {
        _dbFactory = dbFactory;
        _cache = cache;
        _metrics = metrics;
    }

    /// <summary>个人权限覆盖缓存项：ALLOW 追加、DENY 移除。</summary>
    private sealed record UserPermissionOverrides(List<string> Allow, List<string> Deny);

    public async Task<List<string>> GetUserPermissionCodesAsync(int userId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var user = await db.SysUsers.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new
            {
                u.RoleId,
                u.Status,
                RoleCode = u.Role != null ? u.Role.Code : null,
                RoleStatus = u.Role != null ? u.Role.Status : 0
            })
            .FirstOrDefaultAsync();
        if (user is null || user.Status != 1 || user.RoleStatus != 1)
        {
            return new List<string>();
        }

        var roleCodes = await GetRolePermissionCodesAsync(user.RoleId);
        // 超级管理员固定拥有全部权限，不允许通过个人覆盖削减。
        if (string.Equals(user.RoleCode, "ADMIN", StringComparison.OrdinalIgnoreCase))
        {
            return roleCodes;
        }

        var overrides = await GetUserOverridesAsync(userId);
        if (overrides.Allow.Count == 0 && overrides.Deny.Count == 0)
        {
            return roleCodes;
        }

        var effective = new HashSet<string>(roleCodes, StringComparer.OrdinalIgnoreCase);
        foreach (var deny in overrides.Deny) effective.Remove(deny);
        foreach (var allow in overrides.Allow) effective.Add(allow);
        return effective.ToList();
    }

    public async Task<List<string>> GetRolePermissionCodesAsync(int roleId)
    {
        var cacheKey = $"perm:role:{roleId}";
        if (_cache.TryGetValue(cacheKey, out List<string>? cached) && cached is not null)
        {
            _metrics.RecordHit();
            return cached;
        }

        _metrics.RecordMiss();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var role = await db.SysRoles.AsNoTracking()
            .Where(r => r.Id == roleId)
            .Select(r => new { r.Code, r.Status })
            .FirstOrDefaultAsync();
        if (role is null || role.Status != 1)
        {
            var empty = new List<string>();
            _cache.Set(cacheKey, empty, CacheDuration);
            return empty;
        }

        List<string> codes;
        if (string.Equals(role.Code, "ADMIN", StringComparison.OrdinalIgnoreCase))
        {
            // 超级管理员固定拥有全部权限，避免误删权限配置导致系统无人可管理。
            codes = await db.SysPermissions.AsNoTracking().Select(p => p.Code).ToListAsync();
        }
        else
        {
            codes = await db.SysRolePermissions.AsNoTracking()
                .Where(rp => rp.RoleId == roleId)
                .Join(db.SysPermissions.AsNoTracking(), rp => rp.PermissionId, p => p.Id, (rp, p) => p.Code)
                .Distinct()
                .ToListAsync();
        }

        _cache.Set(cacheKey, codes, CacheDuration);
        return codes;
    }

    /// <summary>读取个人权限覆盖（带缓存）；用户无覆盖时返回空集合。</summary>
    private async Task<UserPermissionOverrides> GetUserOverridesAsync(int userId)
    {
        var cacheKey = $"perm:user:{userId}:overrides";
        if (_cache.TryGetValue(cacheKey, out UserPermissionOverrides? cached) && cached is not null)
        {
            _metrics.RecordHit();
            return cached;
        }

        _metrics.RecordMiss();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var rows = await db.SysUserPermissions.AsNoTracking()
            .Where(up => up.UserId == userId)
            .Join(db.SysPermissions.AsNoTracking(), up => up.PermissionId, p => p.Id,
                (up, p) => new { up.Effect, p.Code })
            .ToListAsync();
        var overrides = new UserPermissionOverrides(
            rows.Where(x => x.Effect == PermissionEffect.ALLOW).Select(x => x.Code).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            rows.Where(x => x.Effect == PermissionEffect.DENY).Select(x => x.Code).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
        _cache.Set(cacheKey, overrides, CacheDuration);
        return overrides;
    }

    public void InvalidateRole(int roleId)
    {
        _cache.Remove($"perm:role:{roleId}");
    }

    public void InvalidateUser(int userId)
    {
        _cache.Remove($"perm:user:{userId}:overrides");
    }
}
