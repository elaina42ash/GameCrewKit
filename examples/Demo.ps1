#requires -Version 7.0
<#
.SYNOPSIS
    通过 GameCrewKit 演示第六章打断教学的设计评审和交接，不调用任何 Codex 接口。
.PARAMETER Executable
    可选的 dth.exe 位置。默认读取交付包内的入口。
.PARAMETER Managed
    用隔离的六名虚构成员演示管理关系、转交、会签、退回与复验。省略时仍运行自由协作示例。
#>
[CmdletBinding()]
param([string]$Executable = (Join-Path $PSScriptRoot '../bin/dth.exe'), [switch]$Managed)
$ErrorActionPreference = 'Stop'
$programPath = (Resolve-Path -LiteralPath $Executable).Path
$temporaryRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$demoId = 'gamecrewkit-demo-' + [Guid]::NewGuid().ToString('N')
$demoHome = Join-Path $temporaryRoot $demoId

<#
.SYNOPSIS
    以本次演示的模拟员工身份启动一个独立 CLI 进程。
.PARAMETER Actor
    模拟员工代号。仅进入子进程环境，不改变当前 Codex 线程。
.PARAMETER Arguments
    原样传给 Hub 的参数列表。
.OUTPUTS
    本次命令的业务结果。非零退出直接终止演示。
#>
function Invoke-HubDemoStep {
    param([string]$Actor, [string[]]$Arguments)

    # 1. 覆盖子进程的三个环境变量，隔离工作空间、数据目录和合成身份。
    $start = [Diagnostics.ProcessStartInfo]::new($programPath)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.Environment['DTH_HOME'] = $demoHome
    $start.Environment['DTH_WORKSPACE'] = $demoId
    $start.Environment['CODEX_THREAD_ID'] = "sample-$Actor"
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8
    $start.StandardErrorEncoding = [Text.Encoding]::UTF8
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }

    # 2. 同时读取输出与错误，校验当前调用人及对象，防止失败后继续展示成功。
    $process = [Diagnostics.Process]::Start($start)
    try {
        $output = $process.StandardOutput.ReadToEndAsync()
        $failure = $process.StandardError.ReadToEndAsync()
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) { throw $failure.Result }
        $envelope = $output.Result | ConvertFrom-Json
        if (!$envelope.ok -or $envelope.actor -ne $Actor -or $envelope.workspace -ne $demoId) { throw '身份或项目不匹配。' }
        return $envelope.result
    }
    finally { $process.Dispose() }
}

<#
.SYNOPSIS
    在本地约定的文件位置核对一条成果登记，只读取本包随附的样稿。
.PARAMETER Entry
    由验收人查询得到的成果版本。
.PARAMETER Document
    演示中明确选定的文件名，不能用消息或数据库中的路径指定。
.PARAMETER Revision
    本次待核对的修订号。
.OUTPUTS
    核对通过的原件内容。
#>
function Read-HubDemoEvidence {
    param($Entry, [string]$Document, [string]$Revision)
    # 1. 将待验引用与已知位置、修订号及原件的实际指纹逐一核对。
    $path = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot "encounter/$Document")).Path
    if ($Entry.revision -cne $Revision -or $Entry.location -cne $path -or
        $Entry.digest -ne (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash) {
        throw "待验原件或登记版本不符 $Document"
    }
    return Get-Content -Raw -LiteralPath $path -Encoding utf8
}

<#
.SYNOPSIS
    由已领取任务的员工登记本包内的样稿，并提交该项任务的当前版本。
.PARAMETER Actor
    负责提交样稿的模拟员工代号。
.PARAMETER Task
    本次领取命令返回的任务。
.PARAMETER Artifact
    成果代号，同一成果的不同修订沿用这个代号。
.PARAMETER Revision
    本次交付的修订号。
.PARAMETER Document
    样稿文件名。
#>
function Submit-HubDemoDocument {
    param([string]$Actor, $Task, [string]$Artifact, [string]$Revision, [string]$Document)
    # 1. 原件留在随包目录。只向本次临时工作空间登记引用和指纹。
    $path = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot "encounter/$Document")).Path
    $digest = (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash
    Invoke-HubDemoStep $Actor @('publish',$Artifact,'--revision',$Revision,'--path',$path,'--digest',$digest) | Out-Null
    Invoke-HubDemoStep $Actor @('task','submit',$Task.id,'--version',$Task.version,'--artifact',$Artifact,'--revision',$Revision) | Out-Null
}

<#
.SYNOPSIS
    六名虚构成员用一次转交、一次限任务直联和一次返工完成关卡设计评审。
#>
function Invoke-ManagedHubExample {
    # 1. 两个专业组各自邀请执行成员。负责复核的测试工程师直属项目负责人。
    Invoke-HubDemoStep lead @('init','--managed','--agent','lead','--name','林岚','--team','项目部','--role','项目负责人') | Out-Null
    $members = @(
        @('lead','design','唐宁','策划部','主策划',$true),
        @('lead','art','方屿','美术部','美术负责人',$true),
        @('design','level','顾言','策划部','关卡策划',$false),
        @('art','motion','苏禾','美术部','动作美术',$false),
        @('lead','qa','周澄','测试部','测试工程师',$false)
    )
    foreach ($member in $members) {
        $supervisor, $employee, $name, $group, $position, $manager = $member
        $invitation = @('org','invite',$employee,'--session',"sample-$employee")
        if ($manager) { $invitation += '--manager' }
        Invoke-HubDemoStep $supervisor $invitation | Out-Null
        Invoke-HubDemoStep $employee @('join','--agent',$employee,'--name',$name,'--team',$group,'--role',$position) | Out-Null
    }
    $overview = Invoke-HubDemoStep lead @('overview')
    if ($overview.members -ne 6 -or $overview.directReports.Count -ne 3) { throw '组织关系不符。' }
    '1  林岚带领主策划、美术负责人和测试工程师。两个专业组各有一位执行成员。'

    # 2. 转交同一个请求，接收方派工。关卡稿等动作依据，复核等两项均通过。
    $request = Invoke-HubDemoStep level @('request','create','order','--title','第六章需要蓄力动作顺序','--note','错过打断后需要找到可以重试的姿势')
    if ($request.decider -ne 'design') { throw '请求未交直属负责人。' }
    $sent = Invoke-HubDemoStep design @('request','forward','order','--to','art','--version',$request.version,'--note','请核实动作顺序，时长另测')
    $assigned = Invoke-HubDemoStep art @('request','assign','order','--task','pose','--to','motion','--version',$sent.version,'--note','提交关键姿势依据')
    $branch = Invoke-HubDemoStep design @('task','create','branch','--title','第六章打断与重试分支','--to','level','--depends','pose')
    $test = Invoke-HubDemoStep lead @('task','create','review','--title','独立复核分支和动作依据','--to','qa','--depends','pose','--depends','branch')
    if ($assigned.task -ne 'pose' -or $branch.state -ne 'blocked' -or $test.state -ne 'blocked') { throw '任务或依赖不符。' }
    '2  顾言提出 order，唐宁转交，方屿把 pose 派给苏禾。关卡稿与测试复核正在等输入。'

    # 3. 两位主管会签。执行成员仅直接核对双方约定的姿势线索。
    $proposal = Invoke-HubDemoStep design @('link','grant','cues','--from','level','--to','motion','--task','pose','--scope','核对蓄力与恢复的姿势顺序')
    $approval = (Invoke-HubDemoStep art @('overview')).decisions.approvals[0]
    if ($approval.id -ne $proposal.id) { throw '未找到待会签项目。' }
    Invoke-HubDemoStep art @('link','approve','cues','--version',$approval.version) | Out-Null
    $mail = Invoke-HubDemoStep motion @('send','--to','level','--grant','cues','--task','pose','--message','是否要标出错过后第一次恢复收步？')
    Invoke-HubDemoStep level @('reply',$mail.id,'--message','需要，用它清除旧提示。') | Out-Null
    '3  两位主管会签 cues。苏禾和顾言直接核对恢复收步这一处动作。'

    # 4. 美术负责人先验原件，再批准动作任务。验收后确认原请求履行，直联关闭。
    $work = (Invoke-HubDemoStep motion @('next','--brief')).tasks[0]
    $pose = Invoke-HubDemoStep motion @('task','accept','pose','--version',$work.version)
    Submit-HubDemoDocument motion $pose poses A1 'Pose-A1.md'
    $draft = (Invoke-HubDemoStep art @('next')).reviews[0]
    Read-HubDemoEvidence $draft.artifact 'Pose-A1.md' A1 | Out-Null
    Invoke-HubDemoStep art @('task','approve','pose','--version',$draft.version,'--note','仅采用姿势顺序') | Out-Null
    $result = Invoke-HubDemoStep level @('request','show','order')
    $link = Invoke-HubDemoStep lead @('link','show','cues')
    $ready = (Invoke-HubDemoStep level @('task','show','branch')).task
    if ($result.request.state -ne 'fulfilled' -or $result.steps.Count -ne 3 -or $link.state -ne 'closed' -or $ready.state -ne 'ready') {
        throw '请求、直联或关卡任务状态不符。'
    }
    '4  A1 姿势顺序通过，order 已完成，cues 已关闭。顾言可以领取关卡任务。'

    # 5. 主策划读到 R3 缺少重试路径。退回期间不能提前开始复核。
    $first = Invoke-HubDemoStep level @('task','accept','branch','--version',$ready.version)
    Submit-HubDemoDocument level $first encounter R3 'Encounter-R3.md'
    $initial = (Invoke-HubDemoStep design @('next')).reviews[0]
    $before = Read-HubDemoEvidence $initial.artifact 'Encounter-R3.md' R3
    if ($before.Contains('| 重试准备 |')) { throw '初稿已包含重试分支，演示情节不符。' }
    $returned = Invoke-HubDemoStep design @('task','return','branch','--version',$initial.version,'--note','错过后没有再次尝试的路径')
    if ((Invoke-HubDemoStep qa @('task','show','review')).task.state -ne 'blocked') { throw '退回后复核不应解锁。' }
    $again = Invoke-HubDemoStep level @('task','accept','branch','--version',$returned.version)
    Submit-HubDemoDocument level $again encounter R4 'Encounter-R4.md'
    $revised = (Invoke-HubDemoStep design @('next')).reviews[0]
    $after = Read-HubDemoEvidence $revised.artifact 'Encounter-R4.md' R4
    if (!$after.Contains('| 重试准备 |')) { throw '修订稿缺少重试准备。' }
    Invoke-HubDemoStep design @('task','approve','branch','--version',$revised.version,'--note','已补足重试准备和再次尝试') | Out-Null
    '5  唐宁退回 R3，复核继续等待。顾言用 R4 补足重试路径，主策划验收后放行。'

    # 6. 测试岗独立重读三条明确的版本记录和实物，仅就样稿可见的差异提交结论。
    $check = (Invoke-HubDemoStep qa @('next','--brief')).tasks[0]
    if ($check.id -ne 'review' -or $check.state -ne 'ready') { throw '复核尚未解锁。' }
    $active = Invoke-HubDemoStep qa @('task','accept','review','--version',$check.version)
    $cues = Read-HubDemoEvidence (Invoke-HubDemoStep qa @('artifact','poses','--revision','A1')) 'Pose-A1.md' A1
    $old = Read-HubDemoEvidence (Invoke-HubDemoStep qa @('artifact','encounter','--revision','R3')) 'Encounter-R3.md' R3
    $new = Read-HubDemoEvidence (Invoke-HubDemoStep qa @('artifact','encounter','--revision','R4')) 'Encounter-R4.md' R4
    if (!$cues.Contains('收步') -or $old.Contains('| 重试准备 |') -or !$new.Contains('| 重试准备 |') -or
        !$new.Contains('恢复收步') -or !$new.Contains('| 再次尝试 |')) { throw '原件与复核依据不符。' }
    Invoke-HubDemoStep qa @('task','submit','review','--version',$active.version,'--note','已核对 A1、R3 和 R4 指纹。R4 增加恢复收步后的重试路径，实际时长和玩家理解待测。') | Out-Null
    $report = (Invoke-HubDemoStep lead @('next')).reviews[0]
    if ($report.task -ne 'review') { throw '项目负责人未收到复核结论。' }
    Invoke-HubDemoStep lead @('task','approve','review','--version',$report.version,'--note','接收分支设计复核，保留可玩版实测事项') | Out-Null
    if ((Invoke-HubDemoStep lead @('overview')).states.done -ne 3) { throw '仍有未完成任务。' }
    '6  周澄独立核对 A1、R3、R4 的位置、版本、指纹和重试线索。林岚收稿，三项任务均完成。'
    'GameCrewKit 管理演示通过。仅验证设计交接，动画时长和玩家体验待实测。'
}

$created = $false
try {
    # 1. 每次只创建自己的工作空间，切换模式也不复用历史数据。
    New-Item -ItemType Directory -Path $demoHome | Out-Null
    $created = $true
    if ($Managed) {
        Invoke-ManagedHubExample
        return
    }
    Invoke-HubDemoStep lead @('init','--agent','lead','--name','林岚') | Out-Null
    Invoke-HubDemoStep level @('join','--agent','level','--name','顾言') | Out-Null
    Invoke-HubDemoStep qa @('join','--agent','qa','--name','周澄') | Out-Null
    '1  已建立自由空间，项目负责人、关卡策划和测试工程师已登记。'

    # 2. 关卡策划请测试工程师复核，向项目负责人抄送。二者回执互不影响。
    $mail = Invoke-HubDemoStep level @('send','--to','qa','--cc','lead','--message','请复核第六章重试路径','--key','first')
    Invoke-HubDemoStep qa @('ack',$mail.id) | Out-Null
    $letter = Invoke-HubDemoStep level @('show',$mail.id)
    if ($letter.receipts.Count -ne 2 -or @($letter.receipts | Where-Object acceptedAt).Count -ne 1) { throw '回执不符合预期。' }
    '2  一封信有两位收件人，只有周澄已接手。'

    # 3. 自由空间允许承办人交接，接手人仍须等待前置工作通过。
    Invoke-HubDemoStep lead @('task','create','draft','--title','提交第六章修订稿','--to','level','--reviewer','qa') | Out-Null
    Invoke-HubDemoStep lead @('task','create','cases','--title','整理重试测试用例','--to','level','--depends','draft') | Out-Null
    $handoff = Invoke-HubDemoStep level @('task','handoff','cases','--version','1','--to','qa','--note','用核对后的分支编写用例')
    if ($handoff.state -ne 'blocked' -or $handoff.owner -ne 'qa') { throw '交接没有保留前置依赖。' }
    '3  用例已交给周澄，仍在等待关卡稿通过。'

    # 4. 核对本包的实际 R4 稿件。批准后回读后续工作，演示到解锁为止。
    $draft = Invoke-HubDemoStep level @('task','accept','draft','--version','1')
    Submit-HubDemoDocument level $draft encounter R4 'Encounter-R4.md'
    $review = (Invoke-HubDemoStep qa @('next')).reviews[0]
    $content = Read-HubDemoEvidence $review.artifact 'Encounter-R4.md' R4
    if (!$content.Contains('| 重试准备 |')) { throw '待验稿缺少重试准备。' }
    Invoke-HubDemoStep qa @('task','approve','draft','--version',$review.version,'--note','已核实重试准备分支') | Out-Null
    $next = (Invoke-HubDemoStep qa @('next')).tasks[0]
    if ($next.id -ne 'cases' -or $next.state -ne 'ready') { throw '依赖未解除。' }
    '4  R4 已通过。用例编写已进入周澄的可执行列表。'
    'GameCrewKit 自由协作演示通过。未向真实线程发信。'
}
finally {
    # 5. 仅删除本次分配的临时目录，核对解析后的根路径、随机目录名及重解析点。
    if ($created -and (Test-Path -LiteralPath $demoHome)) {
        $directory = Get-Item -LiteralPath $demoHome
        if ($directory.Parent.FullName -eq [IO.Path]::TrimEndingDirectorySeparator($temporaryRoot) -and
            $directory.Name -eq $demoId -and !$directory.LinkType) {
            Remove-Item -LiteralPath $directory.FullName -Recurse -Force
        }
    }
}
