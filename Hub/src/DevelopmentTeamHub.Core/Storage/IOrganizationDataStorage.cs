namespace DevelopmentTeamHub.Core;

/// <summary>管理空间的任职、组织变更及直联持久化边界。与成员、任务共用当前命令的事务。</summary>
/// <remarks>只保存已由 HubSystem 确认的状态。读方法返回脱离存储的快照。</remarks>
public interface IOrganizationDataStorage
{
    #region 任职与邀请

    /// <summary>按成员读取当前或已结束的任职。</summary>
    /// <param name="agent">稳定成员编号。</param>
    /// <returns>任职记录，未登记为空。</returns>
    PositionSnapshot? GetPosition(string agent);

    /// <summary>取得组织中全部已登记的任职。</summary>
    /// <returns>按成员代号排序，包含离职历史。</returns>
    IReadOnlyList<PositionSnapshot> GetPositions();

    /// <summary>保存单个任职的生效关系。</summary>
    /// <param name="position">同一事务内核对过的完整任职快照。</param>
    void SavePosition(PositionSnapshot position);

    /// <summary>更新名册姓名、部门和岗位说明，保留稳定身份。</summary>
    /// <param name="agent">任职成员。</param>
    /// <param name="name">成员显示姓名。</param>
    /// <param name="team">部门显示名。</param>
    /// <param name="role">岗位显示名。</param>
    void UpdateProfile(string agent, string name, string? team, string? role);

    /// <summary>读取尚未接手的邀请。</summary>
    /// <returns>按拟任成员代号排序的快照。</returns>
    IReadOnlyList<InvitationSnapshot> GetInvitations();

    /// <summary>写入指定会话的邀请。</summary>
    /// <param name="invitation">尚未登记的拟任成员。</param>
    void AddInvitation(InvitationSnapshot invitation);

    /// <summary>在接手或撤销时删除邀请。</summary>
    /// <param name="agent">邀请中保留的成员代号。</param>
    void RemoveInvitation(string agent);

    /// <summary>读取本空间最新组织版本。</summary>
    /// <returns>尚未建组时为零。</returns>
    long GetOrganizationVersion();

    /// <summary>记录一次组织关系变化。</summary>
    /// <param name="step">包含实际操作者和生效版本的记录。</param>
    void AddOrganizationStep(OrganizationStepSnapshot step);

    /// <summary>查询组织变更依据。</summary>
    /// <returns>按版本升序排列的历史。</returns>
    IReadOnlyList<OrganizationStepSnapshot> GetOrganizationSteps();

    #endregion

    #region 任务责任变更

    /// <summary>保留与一次工作步骤关联的承接及验收责任变化。</summary>
    /// <param name="transfer">本次经核实的前后任与切换依据。</param>
    void AddWorkTransfer(WorkTransferSnapshot transfer);

    /// <summary>按工作版本查阅交接历史。</summary>
    /// <param name="task">任务代号。</param>
    /// <returns>与步骤版本一一对应的责任变化。</returns>
    IReadOnlyList<WorkTransferSnapshot> GetWorkTransfers(string task);

    #endregion

    #region 直联与消息依据

    /// <summary>按编号读取一项授权。</summary>
    /// <param name="id">授权代号。</param>
    /// <returns>保存的原始约定，不含按当前时间推断的到期状态。</returns>
    ContactGrantSnapshot? GetGrant(string id);

    /// <summary>枚举全部约定。</summary>
    /// <returns>按登记顺序排列的快照。</returns>
    IReadOnlyList<ContactGrantSnapshot> GetGrants();

    /// <summary>新增或按上一版本更新一项约定。</summary>
    /// <param name="grant">本次决定后的状态。</param>
    void SaveGrant(ContactGrantSnapshot grant);

    /// <summary>登记消息的直联或检查依据，供回复和到期判断使用。</summary>
    /// <param name="message">已保存的消息。</param>
    /// <param name="grant">限定直联编号，检查消息为空。</param>
    /// <param name="inspector">发起检查者，限定直联为空。</param>
    void AddContact(string message, string? grant, string? inspector);

    /// <summary>查询历史消息的特殊联系依据。</summary>
    /// <param name="message">已核对可见性的消息代号。</param>
    /// <returns>直联编号或检查发起人，常规消息两者都为空。</returns>
    (string? Grant, string? Inspector) GetContact(string message);

    /// <summary>撤销已不应直接催办的消息提醒，保留正文和收件记录。</summary>
    /// <param name="grant">需要停止提醒的直联编号。</param>
    void ResolveGrantSignals(string grant);

    /// <summary>读取尚需核算转达路径的变化，不读取他人的信件内容。</summary>
    /// <returns>有待提醒标志的变化。</returns>
    IReadOnlyList<SignalSnapshot> GetSignals();

    /// <summary>清除经当前事务核实可由本次提示覆盖的单条变化。</summary>
    /// <param name="sequence">变化序号。</param>
    /// <returns>实际清除的条数。</returns>
    int ResolveSignal(long sequence);

    #endregion
}
