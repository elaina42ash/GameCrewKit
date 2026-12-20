namespace DevelopmentTeamHub.Core;

/// <summary>只提供本次启动来源的会话线索，不赋予任何业务授权。</summary>
public interface ISessionProvider
{
    /// <summary>读取当前宿主会话，缺失时返回明确失败。</summary>
    /// <returns>由适配器添加平台前缀的会话标识。</returns>
    string GetSession();
}
