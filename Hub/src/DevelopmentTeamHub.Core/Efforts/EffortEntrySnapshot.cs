namespace DevelopmentTeamHub.Core;

/// <summary>一次推理强度决定、宿主请求或人工核对。历史只追加，不能把请求当成实际执行。</summary>
/// <param name="Sequence">空间内的强度流水号，提交前为零。</param>
/// <param name="Agent">目标稳定代号，创建线程的请求可早于成员登记。</param>
/// <param name="Operation">producer、member、task、prepare、dispatch 或 report。</param>
/// <param name="Actor">操作成员。制作人由独立入口指定，此处为空。</param>
/// <param name="Effort">规范化档位。清除配置和人工回报不填写。</param>
/// <param name="Task">临时档位对应的工作编号，常规档位为空。</param>
/// <param name="TaskVersion">当时的任务版本，用来判断此后是否发生改派。</param>
/// <param name="OrganizationVersion">当时的组织版本，用来核对调组及接替。</param>
/// <param name="Session">请求针对的实际会话。未绑定时为空。</param>
/// <param name="Basis">请求引用配置序号，回报引用请求序号。</param>
/// <param name="Observation">人工比对结果 matched 或 mismatch，不能改变配置。</param>
/// <param name="Evidence">人工核对依据。</param>
/// <param name="At">操作时刻，采用协调世界时。</param>
public sealed record EffortEntrySnapshot(
    long Sequence, string Agent, string Operation, string? Actor, string? Effort,
    string? Task, long? TaskVersion, long OrganizationVersion, string? Session,
    long? Basis, string? Observation, string? Evidence, string At);
