using EnterpriseServicePlatform.Domain.Enums;

namespace EnterpriseServicePlatform.DTOs;

/// <summary>统一响应体的只读视图，供审计过滤器在不了解泛型参数时读取业务状态码。</summary>
public interface IApiResponse
{
    int Code { get; }
    string Message { get; }
    object? Data { get; }
}

/// <summary>统一响应格式：{ code, message, data }，业务状态由 code 表达。</summary>
public class ApiResponse<T> : IApiResponse
{
    public int Code { get; set; } = 200;
    public string Message { get; set; } = "success";
    public T? Data { get; set; }

    object? IApiResponse.Data => Data;
}

/// <summary>统一响应的快捷构造方法。</summary>
public static class ApiResponse
{
    /// <summary>构造成功响应，默认 message 为 success。</summary>
    public static ApiResponse<T> Ok<T>(T data, string message = "success")
        => new() { Code = 200, Message = message, Data = data };

    /// <summary>构造无业务数据的成功响应。</summary>
    public static ApiResponse<object?> Success(string message = "success")
        => new() { Code = 200, Message = message, Data = null };

    /// <summary>构造业务失败响应（HTTP 状态仍为 200，由 code 区分错误类型）。</summary>
    public static ApiResponse<object?> Fail(int code, string message)
        => new() { Code = code, Message = message, Data = null };
}

/// <summary>统一分页返回结构。</summary>
public class PageResult<T>
{
    public List<T> Items { get; set; } = new();
    public long Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

/// <summary>分页查询参数基类，统一约束页码与页大小，避免超大页拖垮数据库。</summary>
public class PagedQuery
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 10;

    /// <summary>把页码收敛到 [1, ∞)，页大小收敛到 [1, 100]。</summary>
    public void Normalize()
    {
        if (Page < 1) Page = 1;
        if (PageSize < 1) PageSize = 10;
        if (PageSize > 100) PageSize = 100;
    }
}

/// <summary>业务单据列表与导出的筛选条件。</summary>
public class DocumentQuery : PagedQuery
{
    public string? DocNo { get; set; }
    public BusinessType? BusinessType { get; set; }
    public DocumentStatus? Status { get; set; }
}
