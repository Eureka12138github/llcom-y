#requires -Version 5.1
<#
.SYNOPSIS
把构建产物发布到 Gitee 发行版（Release）。

.DESCRIPTION
Gitee Go 的构建环境只有 Linux 容器，本项目的 WPF / .NET Framework 4.6.2 无法在那里构建，
因此发布流程仍由 GitHub Actions（windows-latest）完成，构建好后由本脚本把 zip 同步到 Gitee Release。

- 指定 tag 的 Gitee 发行版不存在则自动创建，存在则复用；
- 同名附件已存在时先删除再上传，可重复执行（幂等）；
- 令牌从 -Token 或环境变量 GITEE_TOKEN 读取，禁止写进仓库；
- Gitee 私人令牌需勾选 projects（仓库读写）权限。

.EXAMPLE
$env:GITEE_TOKEN = "你的私人令牌"
powershell -ExecutionPolicy Bypass -File scripts\gitee-release.ps1 -Tag v2.0.0.6 -Files artifacts\release\llcom-y-x64.zip, artifacts\release\llcom-y-x86.zip
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$Tag,

    [Parameter(Mandatory = $true)]
    [string[]]$Files,

    [string]$Owner = "eurekashadow",
    [string]$Repo = "llcom-y",
    [string]$Token = $env:GITEE_TOKEN,
    [string]$ReleaseName,
    [string]$BodyFile = "CHANGES.md",
    [string]$TargetCommitish = "master"
)

$ErrorActionPreference = "Stop"
$api = "https://gitee.com/api/v5/repos/$Owner/$Repo"

if ([string]::IsNullOrWhiteSpace($Token)) {
    throw "缺少 Gitee 令牌：请通过 -Token 或环境变量 GITEE_TOKEN 传入"
}
if ([string]::IsNullOrWhiteSpace($ReleaseName)) {
    $ReleaseName = "LLCOM-Y $Tag"
}

# 错误消息脱敏，避免令牌随 URL 打进日志
function Protect-Token([string]$text) {
    if ($text -and $Token) { return $text.Replace($Token, "***") }
    return $text
}

function Get-HttpStatus($errorRecord) {
    try { return [int]$errorRecord.Exception.Response.StatusCode } catch { return 0 }
}

# 1) 查找 / 创建发行版
# 用发行版列表按 tag_name 匹配，避免 /releases/tags/{tag} 在带 access_token 查询时可能返回 404 的问题。
$release = $null
try {
    $releases = @(Invoke-RestMethod -Uri "$api/releases?per_page=100&access_token=$([uri]::EscapeDataString($Token))" -Method Get)
    $release = $releases | Where-Object { $_.tag_name -eq $Tag } | Select-Object -First 1
} catch {
    throw "查询 Gitee 发行版失败：$(Protect-Token $_.Exception.Message)"
}

if ($null -eq $release) {
    $body = ""
    if ($BodyFile -and (Test-Path -LiteralPath $BodyFile)) {
        $body = Get-Content -LiteralPath $BodyFile -Raw -Encoding UTF8
    }
    $payload = @{
        access_token     = $Token
        tag_name         = $Tag
        target_commitish = $TargetCommitish
        name             = $ReleaseName
        body             = $body
        prerelease       = $false
    } | ConvertTo-Json -Depth 3
    try {
        $release = Invoke-RestMethod -Uri "$api/releases" -Method Post `
            -ContentType "application/json; charset=utf-8" `
            -Body ([System.Text.Encoding]::UTF8.GetBytes($payload))
    } catch {
        throw "创建 Gitee 发行版失败（检查令牌是否含 projects 权限、tag 是否已推送到 Gitee）：$(Protect-Token $_.Exception.Message)"
    }
    Write-Host "已在 Gitee 创建发行版：$ReleaseName（tag $Tag）"
} else {
    Write-Host "复用 Gitee 已有发行版：$($release.name)（tag $Tag）"
}

# 2) 上传附件（同名先删后传，保证重跑可覆盖）
# GitHub Actions（海外 runner）到 Gitee 的附件上传可能很慢，默认 HttpClient 100 秒超时会中断；
# 这里放宽到 15 分钟，并对每个附件最多重试 3 次。
Add-Type -AssemblyName System.Net.Http
$http = New-Object System.Net.Http.HttpClient
$http.Timeout = [TimeSpan]::FromMinutes(15)
try {
    foreach ($file in $Files) {
        $item = Get-Item -LiteralPath $file -ErrorAction Stop
        $assetName = $item.Name

        $existing = @($release.assets) | Where-Object { $_.name -eq $assetName } | Select-Object -First 1
        if ($existing) {
            try {
                Invoke-RestMethod -Uri "$api/releases/$($release.id)/attach_files/$($existing.id)?access_token=$([uri]::EscapeDataString($Token))" -Method Delete | Out-Null
            } catch {
                throw "删除 Gitee 旧附件失败：$(Protect-Token $_.Exception.Message)"
            }
        }

        $bytes = [System.IO.File]::ReadAllBytes($item.FullName)
        $maxAttempts = 3
        for ($attempt = 1; $attempt -le $maxAttempts; $attempt++) {
            $form = New-Object System.Net.Http.MultipartFormDataContent
            $content = [System.Net.Http.ByteArrayContent]::new($bytes)
            $content.Headers.ContentType = [System.Net.Http.Headers.MediaTypeHeaderValue]::Parse("application/octet-stream")
            $tokenContent = [System.Net.Http.StringContent]::new($Token)
            $form.Add($tokenContent, "access_token")
            $form.Add($content, "file", $assetName)

            try {
                $uploadUri = "$api/releases/$($release.id)/attach_files?access_token=$([uri]::EscapeDataString($Token))"
                $response = $http.PostAsync($uploadUri, $form).GetAwaiter().GetResult()
                $text = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
                if (-not $response.IsSuccessStatusCode) {
                    throw "HTTP $([int]$response.StatusCode)：$(Protect-Token $text)"
                }
                $asset = $text | ConvertFrom-Json
                if (-not $asset.browser_download_url) {
                    throw "Gitee 返回异常：$(Protect-Token $text)"
                }
                Write-Host "已上传：$assetName -> $($asset.browser_download_url)"
                break
            } catch {
                if ($attempt -ge $maxAttempts) {
                    throw "上传 Gitee 附件失败（$assetName）：$(Protect-Token $_.Exception.Message)"
                }
                Write-Warning "上传 $assetName 失败（第 $attempt/$maxAttempts 次），稍后重试：$(Protect-Token $_.Exception.Message)"
                Start-Sleep -Seconds (5 * $attempt)
            } finally {
                $form.Dispose()
            }
        }
    }
} finally {
    $http.Dispose()
}
