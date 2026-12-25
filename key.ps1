# Puts an official OpenAI key into the game's model settings (outside every project folder) and chooses it here. The key is not shown.
param([string]$Folder = "$env:USERPROFILE\AppData\LocalLow\DefaultCompany\GenerationGame\ModelSettings", [string]$Model = 'gpt-6.3-astra', [string]$Settings = "$PSScriptRoot\settings.json", [switch]$NoCheck)
$ErrorActionPreference = 'Stop'
$secret = Read-Host '把 OpenAI 的 API 钥匙贴在这里（不会显示），回车' -AsSecureString
$key = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secret)).Trim()
if ($key.Length -lt 20) { '没有收到钥匙，什么都没改。'; exit 1 }
if (-not $NoCheck) {
    try {
        [Net.ServicePointManager]::SecurityProtocol = 'Tls12'
        $list = Invoke-RestMethod 'https://api.openai.com/v1/models' -Headers @{ Authorization = "Bearer $key" } -TimeoutSec 20
        if ($list.data.id -notcontains $Model) { "钥匙能用，但它看不到 $Model，什么都没改。"; exit 1 }
    } catch { "OpenAI 没有接受这把钥匙，什么都没改：$($_.Exception.Message)"; exit 1 }
}
$utf8 = New-Object Text.UTF8Encoding $false
$file = Join-Path $Folder 'openai.json'
[IO.File]::WriteAllText($file, (@{ service = 'openai'; scene_looks = $true; services = @{ openai = @{ key = $key; model = $Model } } } | ConvertTo-Json -Depth 5), $utf8)
$own = @{ budget = 3; folder = $Folder }
if (Test-Path $Settings) { $old = [IO.File]::ReadAllText($Settings) | ConvertFrom-Json; $own.budget = $old.budget; $own.folder = $old.folder }
$own.models = $file
[IO.File]::WriteAllText($Settings, ($own | ConvertTo-Json), $utf8)
"存好了：$file。下次打开 play.cmd 就用它。"
