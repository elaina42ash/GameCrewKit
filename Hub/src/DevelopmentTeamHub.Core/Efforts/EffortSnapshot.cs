namespace DevelopmentTeamHub.Core;

/// <summary>当前事务内可用的推理配置。没有有效来源时保持未指定，禁止据此猜测宿主设置。</summary>
/// <param name="Agent">目标成员代号。</param>
/// <param name="Manager">唯一直属负责人，顶层为空。</param>
/// <param name="Maximum">当前授权所允许的最高档位。</param>
/// <param name="Regular">成员常规档位，未设置时为空。</param>
/// <param name="Task">当前核对的工作编号。</param>
/// <param name="TaskVersion">当前工作版本。</param>
/// <param name="Effort">任务优先、常规其次的请求档位，未设置时为空。</param>
/// <param name="Source">producer、member、task 或 unset。</param>
/// <param name="Basis">生效配置的历史序号。</param>
public sealed record EffortSnapshot(
    string Agent, string? Manager, string Maximum, string? Regular,
    string? Task, long? TaskVersion, string? Effort, string Source, long? Basis);
