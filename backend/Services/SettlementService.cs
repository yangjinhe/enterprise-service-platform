using System.Text.Json;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Entities;
using EnterpriseServicePlatform.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Services;

/// <summary>订单结算单生成服务：供订单完结、手动发起结算与同步任务复用，保证同一订单只生成一张结算单。</summary>
public class SettlementService
{
    private static readonly JsonSerializerOptions PayloadJsonOptions = new(JsonSerializerDefaults.Web);
    private readonly BusinessNoService _noService;
    private readonly ILogger<SettlementService> _logger;

    public SettlementService(BusinessNoService noService, ILogger<SettlementService> logger)
    {
        _noService = noService;
        _logger = logger;
    }

    /// <summary>
    /// 为指定订单生成待审核结算单据并写入提交审计；已存在结算单时直接返回原单。
    /// 调用方若开启事务，本方法内的 SaveChanges 仍在事务范围内。
    /// </summary>
    public async Task<(BizDocument Document, bool Created)> EnsureForOrderAsync(
        AppDbContext db, BizOrder order, int operatorId, string operatorName, string source, string comment, int? applicantDeptId = null)
    {
        // 结算单号同样占用单据号序列，因此必须在单据锁内完成查重、取号与保存，避免并发生成重复单号或重复结算单。
        return await _noService.WithDocNoLockAsync(async () =>
        {
            var existing = await db.BizDocuments
                .Where(d => d.RefOrderId == order.Id && d.BusinessType == BusinessType.SETTLEMENT)
                .OrderBy(d => d.Id)
                .FirstOrDefaultAsync();
            if (existing is not null)
            {
                return (existing, false);
            }

            var now = DateTime.Now;
            var customerName = await db.BizCustomers.AsNoTracking()
                .Where(c => c.Id == order.CustomerId)
                .Select(c => c.Name)
                .FirstOrDefaultAsync() ?? string.Empty;
            var doc = new BizDocument
            {
                DocNo = await _noService.NextDocNoAsync(db, now),
                BusinessType = BusinessType.SETTLEMENT,
                Title = $"订单结算 - {order.OrderNo}",
                ApplicantId = operatorId,
                ApplicantName = operatorName,
                // 结算单数据范围跟随订单归属部门，而不是触发结算的系统/管理员部门。
                ApplicantDeptId = applicantDeptId ?? order.OwnerDeptId,
                RequestService = "SettlementService",
                Amount = order.Amount,
                RefOrderId = order.Id,
                Status = DocumentStatus.PENDING_AUDIT,
                PayloadJson = JsonSerializer.Serialize(new
                {
                    orderNo = order.OrderNo,
                    orderTitle = order.Title,
                    customerId = order.CustomerId,
                    customerName,
                    orderAmount = order.Amount,
                    source
                }, PayloadJsonOptions),
                SubmittedAt = now,
                UpdatedAt = now,
                CreatedAt = now
            };
            doc.Audits.Add(new BizDocumentAudit
            {
                OperatorId = operatorId,
                OperatorName = operatorName,
                FromStatus = null,
                ToStatus = DocumentStatus.PENDING_AUDIT,
                Action = DocumentAction.SUBMIT,
                Comment = comment,
                CreatedAt = now
            });
            db.BizDocuments.Add(doc);
            await db.SaveChangesAsync();
            _logger.LogInformation("订单 {OrderNo} 生成结算单 {DocNo}（来源：{Source}）", order.OrderNo, doc.DocNo, source);
            return (doc, true);
        });
    }
}
