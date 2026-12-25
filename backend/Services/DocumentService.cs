using System.Globalization;
using System.Text;
using System.Text.Json;
using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Entities;
using EnterpriseServicePlatform.Domain.Enums;
using EnterpriseServicePlatform.DTOs;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Services;

/// <summary>业务单据核心服务：负责分页查询、CRUD、审批状态机、审计留痕与 CSV 导出。</summary>
public class DocumentService
{
    private const int MaxPayloadLength = 16000;
    private readonly AppDbContext _db;
    private readonly BusinessNoService _noService;
    private readonly IPermissionService _permissionService;
    private readonly IDataScopeService _dataScope;

    public DocumentService(AppDbContext db, BusinessNoService noService, IPermissionService permissionService, IDataScopeService dataScope)
    {
        _db = db;
        _noService = noService;
        _permissionService = permissionService;
        _dataScope = dataScope;
    }

    /// <summary>按单号、业务类型、状态分页查询单据（按创建时间倒序），并按当前账号数据范围过滤。</summary>
    public async Task<PageResult<DocumentDto>> GetPagedAsync(DocumentQuery query)
    {
        query.Normalize();
        var scope = await _dataScope.GetCurrentAsync();
        var source = ApplyScope(BuildFilteredQuery(query), scope);
        var total = await source.LongCountAsync();
        var docs = await source.AsNoTracking()
            .Include(d => d.RefOrder)
            .OrderByDescending(d => d.CreatedAt)
            .ThenByDescending(d => d.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync();
        return new PageResult<DocumentDto>
        {
            Items = docs.Select(d => ToDto(d, includePayload: false, includeAudits: false)).ToList(),
            Total = total,
            Page = query.Page,
            PageSize = query.PageSize
        };
    }

    /// <summary>读取单据详情，包含完整 JSON 载荷与按时间正序排列的审批流转记录；不在数据范围内时拒绝访问。</summary>
    public async Task<DocumentDto> GetDetailAsync(int id)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var doc = await _db.BizDocuments.AsNoTracking()
            .Include(d => d.RefOrder)
            .Include(d => d.Audits)
            .FirstOrDefaultAsync(d => d.Id == id) ?? throw BizException.NotFound("业务单据不存在");
        await EnsureDocumentAccessAsync(doc, scope);
        return ToDto(doc, includePayload: true, includeAudits: true);
    }

    /// <summary>新建草稿单据，单号在进程内锁保护下按日递增生成；申请人部门快照取当前操作人所在部门。</summary>
    public async Task<DocumentDto> CreateAsync(SaveDocumentRequest request, OperatorInfo op)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var businessType = request.BusinessType ?? throw new BizException("请选择业务类型");
        var title = NormalizeTitle(request.Title);
        var payload = NormalizePayload(request.PayloadJson);
        ValidateAmount(request.Amount, required: false);
        await EnsureRefOrderExistsAsync(request.RefOrderId);

        var docId = await _noService.WithDocNoLockAsync(async () =>
        {
            var now = DateTime.Now;
            var doc = new BizDocument
            {
                DocNo = await _noService.NextDocNoAsync(_db, now),
                BusinessType = businessType,
                Title = title,
                ApplicantId = op.Id,
                ApplicantName = op.Name,
                ApplicantDeptId = scope.DeptId,
                RequestService = NormalizeService(request.RequestService, businessType),
                Amount = request.Amount,
                RefOrderId = request.RefOrderId,
                Status = DocumentStatus.DRAFT,
                PayloadJson = payload,
                SubmittedAt = null,
                CreatedAt = now,
                UpdatedAt = now
            };
            _db.BizDocuments.Add(doc);
            await _db.SaveChangesAsync();
            return doc.Id;
        });
        return await GetDetailAsync(docId);
    }

    /// <summary>修改草稿或已驳回单据；已进入审核/处理流程的单据不可修改。</summary>
    public async Task<DocumentDto> UpdateAsync(int id, SaveDocumentRequest request)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var doc = await _db.BizDocuments.FirstOrDefaultAsync(d => d.Id == id)
                  ?? throw BizException.NotFound("业务单据不存在");
        await EnsureDocumentAccessAsync(doc, scope);
        if (doc.Status is not (DocumentStatus.DRAFT or DocumentStatus.REJECTED))
        {
            throw new BizException($"当前状态为“{BusinessLabels.DocumentStatus(doc.Status)}”，仅草稿或已驳回单据可编辑");
        }

        var businessType = request.BusinessType ?? throw new BizException("请选择业务类型");
        var title = NormalizeTitle(request.Title);
        var payload = NormalizePayload(request.PayloadJson);
        ValidateAmount(request.Amount, required: false);
        await EnsureRefOrderExistsAsync(request.RefOrderId);

        doc.BusinessType = businessType;
        doc.Title = title;
        doc.RequestService = NormalizeService(request.RequestService, businessType);
        doc.Amount = request.Amount;
        doc.RefOrderId = request.RefOrderId;
        doc.PayloadJson = payload;
        doc.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        return await GetDetailAsync(id);
    }

    /// <summary>删除草稿或已驳回单据及其审批历史，保留流转中的业务数据。</summary>
    public async Task DeleteAsync(int id)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var doc = await _db.BizDocuments.FirstOrDefaultAsync(d => d.Id == id)
                  ?? throw BizException.NotFound("业务单据不存在");
        await EnsureDocumentAccessAsync(doc, scope);
        if (doc.Status is not (DocumentStatus.DRAFT or DocumentStatus.REJECTED))
        {
            throw new BizException($"当前状态为“{BusinessLabels.DocumentStatus(doc.Status)}”，仅草稿或已驳回单据可删除");
        }
        _db.BizDocuments.Remove(doc);
        await _db.SaveChangesAsync();
    }

    /// <summary>提交草稿/已驳回单据进入待审核，并在同一事务内写入 SUBMIT 审计记录。</summary>
    public async Task<DocumentDto> SubmitAsync(int id, string? comment, OperatorInfo op)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var auditComment = NormalizeOptionalComment(comment);
        await using var tx = await _db.Database.BeginTransactionAsync();
        var doc = await LockDocumentAsync(id);
        await EnsureDocumentAccessAsync(doc, scope);
        if (doc.Status is not (DocumentStatus.DRAFT or DocumentStatus.REJECTED))
        {
            throw new BizException($"当前状态为“{BusinessLabels.DocumentStatus(doc.Status)}”，仅草稿或已驳回单据可提交");
        }

        var from = doc.Status;
        var now = DateTime.Now;
        doc.Status = DocumentStatus.PENDING_AUDIT;
        doc.SubmittedAt = now;
        doc.UpdatedAt = now;
        _db.BizDocumentAudits.Add(NewAudit(doc.Id, op, from, DocumentStatus.PENDING_AUDIT, DocumentAction.SUBMIT,
            auditComment ?? (from == DocumentStatus.REJECTED ? "修改后重新提交" : "提交审核"), now));
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return await GetDetailAsync(id);
    }

    /// <summary>
    /// 审核待审核单据：通过后进入处理中或直接办结，驳回后进入已驳回；每次状态变更写审计记录。
    /// </summary>
    public async Task<DocumentDto> AuditAsync(int id, AuditDocumentRequest request, OperatorInfo op)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var comment = NormalizeOptionalComment(request.Comment);
        if (!request.Approve && string.IsNullOrWhiteSpace(comment))
        {
            throw new BizException("驳回单据时必须填写驳回原因");
        }
        if (request.Approve && request.CompleteDirectly)
        {
            // 直接办结绕过“处理中”阶段，因此要求操作人同时具备办结权限，避免仅审核权限被越权使用。
            var codes = await _permissionService.GetUserPermissionCodesAsync(op.Id);
            if (!codes.Contains("biz:doc:complete", StringComparer.OrdinalIgnoreCase))
            {
                throw new BizException("当前账号没有单据办结权限，无法选择直接办结", 403);
            }
        }

        await using var tx = await _db.Database.BeginTransactionAsync();
        var doc = await LockDocumentAsync(id);
        await EnsureDocumentAccessAsync(doc, scope);
        if (doc.Status != DocumentStatus.PENDING_AUDIT)
        {
            throw new BizException($"当前状态为“{BusinessLabels.DocumentStatus(doc.Status)}”，仅待审核单据可执行审核操作");
        }

        var now = DateTime.Now;
        if (!request.Approve)
        {
            doc.Status = DocumentStatus.REJECTED;
            doc.UpdatedAt = now;
            _db.BizDocumentAudits.Add(NewAudit(doc.Id, op, DocumentStatus.PENDING_AUDIT, DocumentStatus.REJECTED,
                DocumentAction.REJECT, comment, now));
        }
        else
        {
            doc.Status = DocumentStatus.PROCESSING;
            doc.UpdatedAt = now;
            _db.BizDocumentAudits.Add(NewAudit(doc.Id, op, DocumentStatus.PENDING_AUDIT, DocumentStatus.PROCESSING,
                DocumentAction.APPROVE, comment ?? "审核通过", now));
            if (request.CompleteDirectly)
            {
                doc.Status = DocumentStatus.COMPLETED;
                _db.BizDocumentAudits.Add(NewAudit(doc.Id, op, DocumentStatus.PROCESSING, DocumentStatus.COMPLETED,
                    DocumentAction.COMPLETE, "审核通过并直接办结", now));
            }
        }

        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return await GetDetailAsync(id);
    }

    /// <summary>确认办结处理中的单据，状态流转为已完成并写入 COMPLETE 审计记录。</summary>
    public async Task<DocumentDto> CompleteAsync(int id, string? comment, OperatorInfo op)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var auditComment = NormalizeOptionalComment(comment) ?? "确认办结";
        await using var tx = await _db.Database.BeginTransactionAsync();
        var doc = await LockDocumentAsync(id);
        await EnsureDocumentAccessAsync(doc, scope);
        if (doc.Status != DocumentStatus.PROCESSING)
        {
            throw new BizException($"当前状态为“{BusinessLabels.DocumentStatus(doc.Status)}”，仅处理中单据可确认办结");
        }

        var now = DateTime.Now;
        doc.Status = DocumentStatus.COMPLETED;
        doc.UpdatedAt = now;
        _db.BizDocumentAudits.Add(NewAudit(doc.Id, op, DocumentStatus.PROCESSING, DocumentStatus.COMPLETED,
            DocumentAction.COMPLETE, auditComment, now));
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return await GetDetailAsync(id);
    }

    /// <summary>按当前筛选条件与数据范围导出 UTF-8 BOM 的 CSV 文件内容。</summary>
    public async Task<byte[]> ExportCsvAsync(DocumentQuery query)
    {
        var scope = await _dataScope.GetCurrentAsync();
        var docs = await ApplyScope(BuildFilteredQuery(query), scope).AsNoTracking()
            .Include(d => d.RefOrder)
            .OrderByDescending(d => d.CreatedAt)
            .ThenByDescending(d => d.Id)
            .Take(20000)
            .ToListAsync();

        var sb = new StringBuilder();
        sb.AppendLine("单据号,业务类型,标题,申请人,请求服务,金额,关联订单,状态,提交时间,更新时间");
        foreach (var d in docs)
        {
            sb.AppendLine(string.Join(",",
                Csv(d.DocNo),
                Csv(BusinessLabels.BusinessType(d.BusinessType)),
                Csv(d.Title),
                Csv(d.ApplicantName),
                Csv(d.RequestService),
                Csv(d.Amount?.ToString("0.00", CultureInfo.InvariantCulture) ?? string.Empty),
                Csv(d.RefOrder?.OrderNo ?? string.Empty),
                Csv(BusinessLabels.DocumentStatus(d.Status)),
                Csv(d.SubmittedAt?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? string.Empty),
                Csv(d.UpdatedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))));
        }

        var bom = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(sb.ToString());
        var result = new byte[bom.Length + body.Length];
        Buffer.BlockCopy(bom, 0, result, 0, bom.Length);
        Buffer.BlockCopy(body, 0, result, bom.Length, body.Length);
        return result;
    }

    /// <summary>按当前账号数据范围过滤单据查询；SELF 范围额外允许查看本人订单生成的结算单。</summary>
    private IQueryable<BizDocument> ApplyScope(IQueryable<BizDocument> source, DataScopeContext scope)
    {
        if (scope.IsAll) return source;
        var allowedDeptIds = scope.AllowedDeptIdList();
        if (scope.IsSelfOnly)
        {
            return source.Where(d => d.ApplicantId == scope.UserId
                                     || (d.RefOrderId != null && _db.BizOrders.Any(o => o.Id == d.RefOrderId.Value && o.OwnerId == scope.UserId)));
        }
        return source.Where(d => d.ApplicantId == scope.UserId
                                 || (d.ApplicantDeptId != null && allowedDeptIds.Contains(d.ApplicantDeptId.Value))
                                 || (d.RefOrderId != null && _db.BizOrders.Any(o => o.Id == d.RefOrderId.Value
                                     && (o.OwnerId == scope.UserId || (o.OwnerDeptId != null && allowedDeptIds.Contains(o.OwnerDeptId.Value))))));
    }

    /// <summary>校验单条单据是否可被当前账号访问；由订单生成的结算单同时按所属订单归属判断。</summary>
    private async Task EnsureDocumentAccessAsync(BizDocument doc, DataScopeContext scope)
    {
        if (scope.CanAccess(doc.ApplicantId, doc.ApplicantDeptId)) return;
        if (doc.RefOrderId.HasValue)
        {
            var owner = await _db.BizOrders.AsNoTracking()
                .Where(o => o.Id == doc.RefOrderId.Value)
                .Select(o => new { o.OwnerId, o.OwnerDeptId })
                .FirstOrDefaultAsync();
            if (owner is not null && scope.CanAccess(owner.OwnerId, owner.OwnerDeptId)) return;
        }
        throw new BizException("无权访问该业务单据（不在当前账号的数据范围内）", 403);
    }

    /// <summary>构造带筛选条件的单据查询，供分页与导出复用。</summary>
    private IQueryable<BizDocument> BuildFilteredQuery(DocumentQuery query)
    {
        var source = _db.BizDocuments.AsQueryable();
        var docNo = query.DocNo?.Trim();
        if (!string.IsNullOrEmpty(docNo)) source = source.Where(d => d.DocNo.Contains(docNo));
        if (query.BusinessType.HasValue) source = source.Where(d => d.BusinessType == query.BusinessType.Value);
        if (query.Status.HasValue) source = source.Where(d => d.Status == query.Status.Value);
        return source;
    }

    /// <summary>在事务内用 SELECT ... FOR UPDATE 锁定单据行，防止并发重复提交/审核。</summary>
    private async Task<BizDocument> LockDocumentAsync(int id)
    {
        var doc = await _db.BizDocuments
            .FromSqlInterpolated($"SELECT * FROM biz_documents WHERE id = {id} FOR UPDATE")
            .FirstOrDefaultAsync();
        return doc ?? throw BizException.NotFound("业务单据不存在");
    }

    private static BizDocumentAudit NewAudit(int documentId, OperatorInfo op, DocumentStatus? from, DocumentStatus to,
        DocumentAction action, string? comment, DateTime now) => new()
    {
        DocumentId = documentId,
        OperatorId = op.Id,
        OperatorName = op.Name,
        FromStatus = from,
        ToStatus = to,
        Action = action,
        Comment = comment,
        CreatedAt = now
    };

    private static DocumentDto ToDto(BizDocument d, bool includePayload, bool includeAudits) => new()
    {
        Id = d.Id,
        DocNo = d.DocNo,
        BusinessType = d.BusinessType,
        Title = d.Title,
        ApplicantId = d.ApplicantId,
        ApplicantName = d.ApplicantName,
        RequestService = d.RequestService,
        Amount = d.Amount,
        RefOrderId = d.RefOrderId,
        RefOrderNo = d.RefOrder?.OrderNo,
        Status = d.Status,
        PayloadJson = includePayload ? d.PayloadJson : null,
        SubmittedAt = d.SubmittedAt,
        UpdatedAt = d.UpdatedAt,
        CreatedAt = d.CreatedAt,
        Audits = includeAudits
            ? d.Audits.OrderBy(a => a.CreatedAt).ThenBy(a => a.Id).Select(a => new DocumentAuditDto
            {
                Id = a.Id,
                OperatorId = a.OperatorId,
                OperatorName = a.OperatorName,
                FromStatus = a.FromStatus,
                ToStatus = a.ToStatus,
                Action = a.Action,
                Comment = a.Comment,
                CreatedAt = a.CreatedAt
            }).ToList()
            : new List<DocumentAuditDto>()
    };

    private static string NormalizeTitle(string? title)
    {
        var value = title?.Trim() ?? string.Empty;
        if (value.Length < 2) throw new BizException("单据标题至少需要 2 个字符");
        if (value.Length > 200) throw new BizException("单据标题不能超过 200 个字符");
        return value;
    }

    private static string NormalizeService(string? service, BusinessType type)
    {
        var value = service?.Trim();
        return string.IsNullOrEmpty(value) ? BusinessLabels.DefaultRequestService(type) : value;
    }

    /// <summary>校验并规范化 JSON 载荷：空值存为 {}，必须为合法 JSON 对象或数组且不超过 16KB。</summary>
    private static string NormalizePayload(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload)) return "{}";
        var value = payload.Trim();
        if (value.Length > MaxPayloadLength) throw new BizException("JSON 载荷不能超过 16000 个字符");
        try
        {
            using var doc = JsonDocument.Parse(value);
            if (doc.RootElement.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
            {
                throw new BizException("JSON 载荷必须为对象或数组");
            }
        }
        catch (JsonException)
        {
            throw new BizException("JSON 载荷格式不合法，请检查后重试");
        }
        return value;
    }

    private static void ValidateAmount(decimal? amount, bool required)
    {
        if (amount is null)
        {
            if (required) throw new BizException("金额不能为空");
            return;
        }
        if (amount <= 0) throw new BizException("金额必须大于 0");
        if (amount > 999_999_999_999.99m) throw new BizException("金额超出允许范围");
    }

    private async Task EnsureRefOrderExistsAsync(int? refOrderId)
    {
        if (refOrderId is null) return;
        var exists = await _db.BizOrders.AsNoTracking().AnyAsync(o => o.Id == refOrderId.Value);
        if (!exists) throw new BizException("关联订单不存在");
    }

    private static string? NormalizeOptionalComment(string? comment)
    {
        var value = comment?.Trim();
        if (string.IsNullOrEmpty(value)) return null;
        if (value.Length > 500) throw new BizException("意见内容不能超过 500 个字符");
        return value;
    }

    private static string Csv(string? value)
    {
        var text = value ?? string.Empty;
        if (text.Contains(',') || text.Contains('"') || text.Contains('\n') || text.Contains('\r'))
        {
            return $"\"{text.Replace("\"", "\"\"")}\"";
        }
        return text;
    }
}
