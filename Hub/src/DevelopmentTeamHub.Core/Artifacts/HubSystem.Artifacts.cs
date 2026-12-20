namespace DevelopmentTeamHub.Core;

/// <summary>成果登记与订阅。Hub 不打开原文件，不自动采纳版本，更不会执行引用中的命令。</summary>
public sealed partial class HubSystem
{
    /// <summary>登记不可覆盖的成果引用，并定向通知订阅成员。</summary>
    /// <param name="id">成果代号。</param>
    /// <param name="revision">明确版本。</param>
    /// <param name="location">项目中的位置或引用。</param>
    /// <param name="digest">可选的作者声明指纹。</param>
    /// <param name="note">变更说明。</param>
    /// <returns>持久化的成果快照。</returns>
    public ArtifactSnapshot Publish(string id, string revision, string location, string? digest, string? note)
    {
        // 1. 同名同版不允许覆盖，保证历史验收依据稳定。
        var author = Identify().Id;
        if (storage.GetArtifact(id, revision) is not null)
            throw new HubException("revision_exists", "该成果版本已登记，请核对原始结果或使用新版本号。");
        var item = new ArtifactSnapshot(id, revision, location, digest, author, note, now);
        storage.AddArtifact(item);
        // 2. 订阅只分发版本变化，不自行触发验收或修改下游工作。
        foreach (var agent in storage.GetSubscribers(id))
            Notify(agent, author, "artifact.published", id, revision);
        return item;
    }
}
