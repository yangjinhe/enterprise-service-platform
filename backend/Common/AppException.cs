namespace EnterpriseServicePlatform.Common;

/// <summary>业务异常：由全局异常中间件转换为 HTTP 200 + 业务错误码的统一响应。</summary>
public class BizException : Exception
{
    public int Code { get; }

    public BizException(string message, int code = 400) : base(message)
    {
        Code = code;
    }

    /// <summary>资源不存在（业务码 404）。</summary>
    public static BizException NotFound(string message) => new(message, 404);
}

/// <summary>接口审计注解：为写操作声明可读的模块名与动作名，未标注时由过滤器按控制器推断。</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public class AuditAttribute : Attribute
{
    public string Module { get; }
    public string Action { get; }

    public AuditAttribute(string module, string action)
    {
        Module = module;
        Action = action;
    }
}

/// <summary>标记无需写审计日志的接口（例如健康检查、登录探测）。</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public class SkipAuditAttribute : Attribute
{
}
