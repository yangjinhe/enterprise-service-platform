using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.DTOs;
using EnterpriseServicePlatform.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace EnterpriseServicePlatform.Controllers;

/// <summary>业务单据接口：分页查询、CRUD、提交、审核、办结与 CSV 导出。</summary>
[ApiController]
[Route("api/documents")]
public class DocumentsController : ControllerBase
{
    private readonly DocumentService _documentService;

    public DocumentsController(DocumentService documentService)
    {
        _documentService = documentService;
    }

    /// <summary>按单据号、业务类型、状态分页查询业务单据。</summary>
    [HttpGet]
    [RequirePermission("biz:doc:view")]
    public async Task<ApiResponse<PageResult<DocumentDto>>> GetPaged([FromQuery] DocumentQuery query)
        => ApiResponse.Ok(await _documentService.GetPagedAsync(query));

    /// <summary>按当前筛选条件导出 UTF-8 BOM 的 CSV 文件。</summary>
    [HttpGet("export")]
    [RequirePermission("biz:doc:export")]
    public async Task<IActionResult> Export([FromQuery] DocumentQuery query)
    {
        var bytes = await _documentService.ExportCsvAsync(query);
        return File(bytes, "text/csv; charset=utf-8", $"business_documents_{DateTime.Now:yyyyMMddHHmmss}.csv");
    }

    /// <summary>读取单据详情（含审批流时间线与 JSON 载荷）。</summary>
    [HttpGet("{id:int}")]
    [RequirePermission("biz:doc:view")]
    public async Task<ApiResponse<DocumentDto>> GetDetail(int id)
        => ApiResponse.Ok(await _documentService.GetDetailAsync(id));

    /// <summary>新建草稿单据。</summary>
    [HttpPost]
    [RequirePermission("biz:doc:create")]
    [Audit("业务单据", "新增单据")]
    public async Task<ApiResponse<DocumentDto>> Create([FromBody] SaveDocumentRequest request)
        => ApiResponse.Ok(await _documentService.CreateAsync(request, CurrentOperator()));

    /// <summary>修改草稿或已驳回单据。</summary>
    [HttpPut("{id:int}")]
    [RequirePermission("biz:doc:edit")]
    [Audit("业务单据", "修改单据")]
    public async Task<ApiResponse<DocumentDto>> Update(int id, [FromBody] SaveDocumentRequest request)
        => ApiResponse.Ok(await _documentService.UpdateAsync(id, request));

    /// <summary>删除草稿或已驳回单据。</summary>
    [HttpDelete("{id:int}")]
    [RequirePermission("biz:doc:delete")]
    [Audit("业务单据", "删除单据")]
    public async Task<ApiResponse<object?>> Delete(int id)
    {
        await _documentService.DeleteAsync(id);
        return ApiResponse.Success();
    }

    /// <summary>提交草稿/已驳回单据进入待审核。</summary>
    [HttpPost("{id:int}/submit")]
    [RequirePermission("biz:doc:submit")]
    [Audit("业务单据", "提交审核")]
    public async Task<ApiResponse<DocumentDto>> Submit(int id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] DocumentCommentRequest? request)
        => ApiResponse.Ok(await _documentService.SubmitAsync(id, request?.Comment, CurrentOperator()));

    /// <summary>审核待审核单据：通过或驳回，可通过并直接办结。</summary>
    [HttpPost("{id:int}/audit")]
    [RequirePermission("biz:doc:audit")]
    [Audit("业务单据", "审核单据")]
    public async Task<ApiResponse<DocumentDto>> Audit(int id, [FromBody] AuditDocumentRequest request)
        => ApiResponse.Ok(await _documentService.AuditAsync(id, request, CurrentOperator()));

    /// <summary>确认办结处理中的单据。</summary>
    [HttpPost("{id:int}/complete")]
    [RequirePermission("biz:doc:complete")]
    [Audit("业务单据", "办结单据")]
    public async Task<ApiResponse<DocumentDto>> Complete(int id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] DocumentCommentRequest? request)
        => ApiResponse.Ok(await _documentService.CompleteAsync(id, request?.Comment, CurrentOperator()));

    /// <summary>从 JWT Claims 构造当前操作人信息。</summary>
    private OperatorInfo CurrentOperator() => new(User.GetUserId(), User.GetRealName(), User.GetUsername());
}
