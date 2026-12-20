namespace DevelopmentTeamHub.Core;

/// <summary>携带可机读失败类型的操作异常，由调用边界转换为诊断，事务回滚。</summary>
public sealed class HubException : Exception
{
    /// <summary>稳定的失败代号，调用方无需解析中文提示。</summary>
    public string Code { get; }

    /// <summary>构造明确的操作失败信息。</summary>
    /// <param name="code">机器可读代号。</param>
    /// <param name="message">给操作人的提示。</param>
    public HubException(string code, string message) : base(message) => Code = code;
}
