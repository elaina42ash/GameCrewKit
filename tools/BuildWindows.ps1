#requires -Version 7.0
<#
.SYNOPSIS
    构建 GameCrewKit Windows x64 包，使用真实可执行文件完成验证后再压缩。
.PARAMETER OutputDirectory
    新的输出目录。已有产物不会被清空或覆盖。
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$stage = Join-Path $output 'GameCrewKit'
$bin = Join-Path $stage 'bin'
$runtimeVersion = '10.0.16'

<#
.SYNOPSIS
    调用 SDK 或测试程序，保留控制台诊断并把每个失败转换为非零退出。
.PARAMETER Arguments
    原样转发的 dotnet 参数。
#>
function Invoke-HubBuildStep {
    param([string[]]$Arguments)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "步骤失败 $($Arguments[0])，退出码 $LASTEXITCODE" }
}

# 1. 只在空输出目录中生成文件，不主动移除已有交付。
if ((Test-Path -LiteralPath $output) -and (Get-ChildItem -LiteralPath $output -Force | Select-Object -First 1)) {
    throw '输出目录非空，请指定新目录。'
}
New-Item -Path $stage -ItemType Directory | Out-Null
Push-Location -LiteralPath $root
try {
    # 2. 按锁文件还原，先验证源码和 XML 注释，再构建特定平台的独立运行目录。
    Invoke-HubBuildStep @('restore','GameCrewKit.sln','--locked-mode')
    Invoke-HubBuildStep @('build','GameCrewKit.sln','-c','Release','--no-restore','-p:GenerateDocumentationFile=true')
    Invoke-HubBuildStep @('publish','Hub/src/DevelopmentTeamHub.Cli/DevelopmentTeamHub.Cli.csproj',
        '-c','Release','-r','win-x64','--self-contained','true','-p:RestoreLockedMode=true',
        "-p:RuntimeFrameworkVersion=$runtimeVersion",'-p:DebugType=None','-p:DebugSymbols=false','-o',$bin)

    # 3. 用共同的目录结构分发手册和工具。清单只包括公开材料与示例，不扫描本地工作记录。
    foreach ($folder in 'Hub','Playbook','docs','docs/images','examples','examples/encounter','licenses') {
        New-Item -Path (Join-Path $stage $folder) -ItemType Directory | Out-Null
    }
    $documents = @(
        'LICENSE'
        'README.md'
        'docs/images/studio.png'
        'docs/images/crew.svg'
        'docs/images/architecture.svg'
        'docs/images/retry.svg'
        'TEAM.md'
        'THIRD-PARTY.md'
        'Hub/README.md'
        'Hub/OPERATIONS.md'
        'Hub/ENGINEERING.md'
        'Playbook/Acceptance.md'
        'Playbook/Artifacts.md'
        'Playbook/Collaboration.md'
        'Playbook/Decisions.md'
        'Playbook/Handoff.md'
        'Playbook/Information.md'
        'Playbook/Iteration.md'
        'Playbook/Leadership.md'
        'Playbook/Members.md'
        'Playbook/Organization.md'
        'Playbook/README.md'
        'Playbook/Roles.md'
        'Playbook/Tasks.md'
        'examples/README.md'
        'examples/Demo.ps1'
        'examples/encounter/Pose-A1.md'
        'examples/encounter/Encounter-R3.md'
        'examples/encounter/Encounter-R4.md'
        'licenses/Apache-2.0.txt'
        'licenses/Microsoft.Data.Sqlite-LICENSE.txt'
    )
    foreach ($file in $documents) {
        Copy-Item -LiteralPath $file -Destination (Join-Path $stage $file)
    }

    # 4. 许可随实际运行时版本取得，避免在更换运行时时分发旧的声明。
    $assets = Get-Content -LiteralPath 'Hub/src/DevelopmentTeamHub.Cli/obj/project.assets.json' -Raw | ConvertFrom-Json -AsHashtable
    $runtime = $assets.packageFolders.Keys | ForEach-Object {
        Join-Path $_ "microsoft.netcore.app.runtime.win-x64/$runtimeVersion"
    } | Where-Object { Test-Path -LiteralPath (Join-Path $_ 'LICENSE.TXT') } | Select-Object -First 1
    if (!$runtime) { throw '未找到当前运行时包的声明文件。' }
    Copy-Item -LiteralPath (Join-Path $runtime 'LICENSE.TXT') -Destination (Join-Path $stage 'licenses/dotnet-runtime-LICENSE.txt')
    Copy-Item -LiteralPath (Join-Path $runtime 'THIRD-PARTY-NOTICES.TXT') -Destination (Join-Path $stage 'licenses/dotnet-runtime-THIRD-PARTY-NOTICES.txt')

    # 5. 在真实发布路径运行多进程验收。数据位于临时目录，无需登记真实员工。
    $test = 'Hub/tests/DevelopmentTeamHub.Tests/bin/Release/net10.0/DevelopmentTeamHub.Tests.dll'
    Invoke-HubBuildStep @($test,(Join-Path $bin 'dth.exe'))
    & (Join-Path $stage 'examples/Demo.ps1') -Managed
    & (Join-Path $stage 'examples/Demo.ps1')

    # 6. 生成按相对路径排列的内容清单和便于核对的压缩包摘要。
    $manifest = Get-ChildItem -LiteralPath $stage -Recurse -File | Sort-Object FullName | ForEach-Object {
        $name = [IO.Path]::GetRelativePath($stage,$_.FullName).Replace('\','/')
        $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $_.FullName).Hash
        "$hash  $name"
    }
    $manifest | Set-Content -LiteralPath (Join-Path $stage 'SHA256SUMS.txt') -Encoding utf8
    $zip = Join-Path $output 'GameCrewKit-Windows-x64.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($stage,$zip,[IO.Compression.CompressionLevel]::Optimal,$true)
    $proof = Get-FileHash -Algorithm SHA256 -LiteralPath $zip
    "$($proof.Hash)  $([IO.Path]::GetFileName($zip))" | Set-Content -LiteralPath "$zip.sha256" -Encoding ascii
    $proof
}
finally { Pop-Location }
