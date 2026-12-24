using System.Globalization;
using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Entities;
using EnterpriseServicePlatform.Domain.Enums;
using EnterpriseServicePlatform.DTOs;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Services;

/// <summary>订单服务：校验客户与授信额度、维护订单状态机，并在订单完成/手动发起时联动生成结算单。</summary>
public class OrderService
{
    private readonly AppDbContext _db;
    private readonly BusinessNoService _noService;
    private readonly SettlementService _settlementService;

    public OrderService(AppDbContext db, BusinessNoService noService, SettlementService settlementService)
    {
        _db = db;
        _noService = noService;
        _settlementService = settlementService;
    }

    /// <summary>分页查询订单，支持按订单号/标题/客户名关键字、状态与客户筛选。</summary>
    public async Task<PageResult<OrderDto>> GetPagedAsync(OrderQuery query)
    {
        query.Normalize();
        var source = _db.BizOrders.AsNoTracking().Include(o => o.Customer).AsQueryable();
        var keyword = query.Keyword?.Trim();
        if (!string.IsNullOrEmpty(keyword))
        {
            source = source.Where(o => o.OrderNo.Contains(keyword) || o.Title.Contains(keyword)
                                       || (o.Customer != null && o.Customer.Name.Contains(keyword)));
        }
        if (query.Status.HasValue) source = source.Where(o => o.Status == query.Status.Value);
        if (query.CustomerId.HasValue) source = source.Where(o => o.CustomerId == query.CustomerId.Value);

        var total = await source.LongCountAsync();
        var orders = await source.OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync();
        var owners = await LoadOwnerNamesAsync(orders.Select(o => o.OwnerId).Distinct().ToList());
        var settlements = await LoadSettlementsAsync(orders.Select(o => o.Id).ToList());
        return new PageResult<OrderDto>
        {
            Items = orders.Select(o => ToDto(o, owners.GetValueOrDefault(o.OwnerId) ?? "未知用户",
                settlements.GetValueOrDefault(o.Id))).ToList(),
            Total = total,
            Page = query.Page,
            PageSize = query.PageSize
        };
    }

    /// <summary>读取单个订单详情（含客户、负责人、结算单状态）。</summary>
    public async Task<OrderDto> GetAsync(int id)
    {
        var order = await _db.BizOrders.AsNoTracking().Include(o => o.Customer).FirstOrDefaultAsync(o => o.Id == id)
                    ?? throw BizException.NotFound("订单不存在");
        var owners = await LoadOwnerNamesAsync(new List<int> { order.OwnerId });
        var settlements = await LoadSettlementsAsync(new List<int> { order.Id });
        return ToDto(order, owners.GetValueOrDefault(order.OwnerId) ?? "未知用户", settlements.GetValueOrDefault(order.Id));
    }

    /// <summary>创建订单：校验客户启用状态与可用授信额度（授信额度 - 进行中订单占用），订单号按日递增生成。</summary>
    public async Task<OrderDto> CreateAsync(SaveOrderRequest request, OperatorInfo op)
    {
        var customerId = request.CustomerId ?? throw new BizException("请选择客户");
        var title = NormalizeTitle(request.Title);
        ValidateAmount(request.Amount);
        var customer = await _db.BizCustomers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == customerId)
                       ?? throw new BizException("所选客户不存在");
        if (customer.Status != 1)
        {
            throw new BizException($"客户“{customer.Name}”已停用，无法创建订单");
        }
        await EnsureCreditAvailableAsync(customer, request.Amount, excludeOrderId: null);

        var orderId = await _noService.WithOrderNoLockAsync(async () =>
        {
            var now = DateTime.Now;
            var order = new BizOrder
            {
                OrderNo = await _noService.NextOrderNoAsync(_db, now),
                CustomerId = customerId,
                Title = title,
                Amount = request.Amount,
                Status = OrderStatus.PENDING,
                OwnerId = op.Id,
                DeliveryDate = request.DeliveryDate?.Date,
                Remark = Clean(request.Remark),
                CreatedAt = now,
                UpdatedAt = now
            };
            _db.BizOrders.Add(order);
            await _db.SaveChangesAsync();
            return order.Id;
        });
        return await GetAsync(orderId);
    }

    /// <summary>修改待处理/处理中订单；若变更客户或金额会按目标客户重新校验可用授信额度。</summary>
    public async Task<OrderDto> UpdateAsync(int id, SaveOrderRequest request)
    {
        var order = await _db.BizOrders.FirstOrDefaultAsync(o => o.Id == id)
                    ?? throw BizException.NotFound("订单不存在");
        if (order.Status is OrderStatus.COMPLETED or OrderStatus.CANCELLED)
        {
            throw new BizException($"订单当前状态为“{BusinessLabels.OrderStatus(order.Status)}”，不可编辑");
        }

        var customerId = request.CustomerId ?? throw new BizException("请选择客户");
        var title = NormalizeTitle(request.Title);
        ValidateAmount(request.Amount);
        var customer = await _db.BizCustomers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == customerId)
                       ?? throw new BizException("所选客户不存在");
        if (customerId != order.CustomerId && customer.Status != 1)
        {
            throw new BizException($"目标客户“{customer.Name}”已停用，无法变更订单");
        }
        await EnsureCreditAvailableAsync(customer, request.Amount, excludeOrderId: order.Id);

        order.CustomerId = customerId;
        order.Title = title;
        order.Amount = request.Amount;
        order.DeliveryDate = request.DeliveryDate?.Date;
        order.Remark = Clean(request.Remark);
        order.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    /// <summary>
    /// 订单状态流转：PENDING→PROCESSING/CANCELLED，PROCESSING→COMPLETED/CANCELLED。
    /// 流转为 COMPLETED 时在同一事务内自动生成待审核结算单据。
    /// </summary>
    public async Task<OrderDto> ChangeStatusAsync(int id, UpdateOrderStatusRequest request, OperatorInfo op)
    {
        var target = request.Status ?? throw new BizException("请选择目标状态");
        await using var tx = await _db.Database.BeginTransactionAsync();
        var order = await LockOrderAsync(id);
        var allowed = (order.Status, target) switch
        {
            (OrderStatus.PENDING, OrderStatus.PROCESSING) => true,
            (OrderStatus.PENDING, OrderStatus.CANCELLED) => true,
            (OrderStatus.PROCESSING, OrderStatus.COMPLETED) => true,
            (OrderStatus.PROCESSING, OrderStatus.CANCELLED) => true,
            _ => false
        };
        if (!allowed)
        {
            throw new BizException($"订单当前为“{BusinessLabels.OrderStatus(order.Status)}”，不能流转为“{BusinessLabels.OrderStatus(target)}”");
        }

        var now = DateTime.Now;
        order.Status = target;
        order.UpdatedAt = now;
        if (target == OrderStatus.CANCELLED)
        {
            var reason = Clean(request.Remark);
            if (reason is not null)
            {
                order.Remark = string.IsNullOrEmpty(order.Remark)
                    ? $"取消原因：{reason}"
                    : $"{order.Remark}；取消原因：{reason}";
                if (order.Remark.Length > 500) order.Remark = order.Remark[..500];
            }
            await _db.SaveChangesAsync();
        }
        else if (target == OrderStatus.COMPLETED)
        {
            // 结算单复用当前事务：订单状态与结算单据要么同时成功，要么一起回滚。
            await _settlementService.EnsureForOrderAsync(_db, order, op.Id, op.Name, "ORDER_COMPLETED",
                "订单完成自动生成结算单");
        }
        else
        {
            await _db.SaveChangesAsync();
        }

        await tx.CommitAsync();
        return await GetAsync(id);
    }

    /// <summary>为已完成但尚无结算单的订单手动发起结算，同一订单重复发起会返回明确业务错误。</summary>
    public async Task<OrderDto> CreateSettlementAsync(int id, OperatorInfo op)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        var order = await LockOrderAsync(id);
        if (order.Status != OrderStatus.COMPLETED)
        {
            throw new BizException("仅已完成订单可发起结算单");
        }
        var (doc, created) = await _settlementService.EnsureForOrderAsync(_db, order, op.Id, op.Name,
            "MANUAL_CREATE", "业务人员手动发起结算");
        if (!created)
        {
            throw new BizException($"该订单已生成结算单（{doc.DocNo}），请勿重复发起");
        }
        await tx.CommitAsync();
        return await GetAsync(id);
    }

    /// <summary>校验目标客户可用授信额度；编辑订单时排除自身占用的额度。</summary>
    private async Task EnsureCreditAvailableAsync(BizCustomer customer, decimal amount, int? excludeOrderId)
    {
        var activeQuery = _db.BizOrders.AsNoTracking()
            .Where(o => o.CustomerId == customer.Id
                        && (o.Status == OrderStatus.PENDING || o.Status == OrderStatus.PROCESSING));
        if (excludeOrderId.HasValue) activeQuery = activeQuery.Where(o => o.Id != excludeOrderId.Value);
        var occupied = await activeQuery.SumAsync(o => (decimal?)o.Amount) ?? 0m;
        var available = Math.Max(0m, customer.CreditLimit - occupied);
        if (amount > available)
        {
            throw new BizException(
                $"订单金额 ¥{Format(amount)} 超出客户“{customer.Name}”可用授信额度 ¥{Format(available)}（授信额度 ¥{Format(customer.CreditLimit)}，已占用 ¥{Format(occupied)}）");
        }
    }

    /// <summary>加载一批订单的负责人姓名映射（sys_users 不做外键约束，避免删除用户时破坏历史订单）。</summary>
    private async Task<Dictionary<int, string>> LoadOwnerNamesAsync(List<int> ownerIds)
    {
        if (ownerIds.Count == 0) return new Dictionary<int, string>();
        return await _db.SysUsers.AsNoTracking()
            .Where(u => ownerIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.RealName);
    }

    /// <summary>加载一批订单关联的结算单，存在多张时取最早生成的一张。</summary>
    private async Task<Dictionary<int, BizDocument>> LoadSettlementsAsync(List<int> orderIds)
    {
        if (orderIds.Count == 0) return new Dictionary<int, BizDocument>();
        var docs = await _db.BizDocuments.AsNoTracking()
            .Where(d => d.RefOrderId != null && orderIds.Contains(d.RefOrderId.Value) && d.BusinessType == BusinessType.SETTLEMENT)
            .OrderBy(d => d.Id)
            .ToListAsync();
        return docs.GroupBy(d => d.RefOrderId!.Value).ToDictionary(g => g.Key, g => g.First());
    }

    /// <summary>在事务内锁定订单行，避免并发的完成/取消/发起结算互相覆盖。</summary>
    private async Task<BizOrder> LockOrderAsync(int id)
    {
        var order = await _db.BizOrders
            .FromSqlInterpolated($"SELECT * FROM biz_orders WHERE id = {id} FOR UPDATE")
            .FirstOrDefaultAsync();
        return order ?? throw BizException.NotFound("订单不存在");
    }

    private static OrderDto ToDto(BizOrder o, string ownerName, BizDocument? settlement) => new()
    {
        Id = o.Id,
        OrderNo = o.OrderNo,
        CustomerId = o.CustomerId,
        CustomerName = o.Customer?.Name ?? string.Empty,
        CustomerCode = o.Customer?.CustomerCode ?? string.Empty,
        Title = o.Title,
        Amount = o.Amount,
        Status = o.Status,
        OwnerId = o.OwnerId,
        OwnerName = ownerName,
        DeliveryDate = o.DeliveryDate,
        Remark = o.Remark,
        CreatedAt = o.CreatedAt,
        UpdatedAt = o.UpdatedAt,
        SettlementDocId = settlement?.Id,
        SettlementDocNo = settlement?.DocNo,
        SettlementDocStatus = settlement?.Status
    };

    private static string NormalizeTitle(string? title)
    {
        var value = title?.Trim() ?? string.Empty;
        if (value.Length < 2) throw new BizException("订单标题至少需要 2 个字符");
        if (value.Length > 200) throw new BizException("订单标题不能超过 200 个字符");
        return value;
    }

    private static void ValidateAmount(decimal amount)
    {
        if (amount <= 0) throw new BizException("订单金额必须大于 0");
        if (amount > 999_999_999_999.99m) throw new BizException("订单金额超出允许范围");
    }

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static string Format(decimal value) => value.ToString("N2", CultureInfo.InvariantCulture);
}
