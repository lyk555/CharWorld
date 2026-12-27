# Puts an official OpenAI key into the game's model settings (outside every project folder) and chooses it here. The key is not shown.
param([string]$Folder = "$env:USERPROFILE\AppData\LocalLow\DefaultCompany\GenerationGame\ModelSettings", [string]$Model = 'gpt-6.3-astra', [string]$Settings = "$PSScriptRoot\settings.json", [switch]$NoCheck)
$ErrorActionPreference = 'Stop'
# (the other settings stay as they are; what is said here is in the language of the interface, "ui")
$old = $null
if (Test-Path $Settings) { try { $old = [IO.File]::ReadAllText($Settings) | ConvertFrom-Json } catch { "settings.json 读不了，改好再来 / settings.json cannot be read, mend it first: $($_.Exception.Message)"; exit 1 } }
function Say([string]$zh, [string]$en) { if ($old -and $old.ui -eq 'en') { $en } else { $zh } }
$secret = Read-Host (Say '把 OpenAI 的 API 钥匙贴在这里（不会显示），回车' 'Paste the OpenAI API key here (it is not shown), then Enter') -AsSecureString
$key = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secret)).Trim()
if ($key.Length -lt 20) { Say '没有收到钥匙，什么都没改。' 'No key was given; nothing was changed.'; exit 1 }
if (-not $NoCheck) {
    try {
        [Net.ServicePointManager]::SecurityProtocol = 'Tls12'
        $list = Invoke-RestMethod 'https://api.openai.com/v1/models' -Headers @{ Authorization = "Bearer $key" } -TimeoutSec 20
        if ($list.data.id -notcontains $Model) { Say "钥匙能用，但它看不到 $Model，什么都没改。" "The key works but cannot use $Model; nothing was changed."; exit 1 }
    } catch { Say "OpenAI 没有接受这把钥匙，什么都没改：$($_.Exception.Message)" "OpenAI did not accept this key; nothing was changed: $($_.Exception.Message)"; exit 1 }
}
$utf8 = New-Object Text.UTF8Encoding $false
[void][IO.Directory]::CreateDirectory($Folder)
$file = Join-Path $Folder 'openai.json'
[IO.File]::WriteAllText($file, (@{ service = 'openai'; scene_looks = $true; services = @{ openai = @{ key = $key; model = $Model } } } | ConvertTo-Json -Depth 5), $utf8)
$own = [ordered]@{ budget = 3; folder = $Folder }
if ($old) { foreach ($p in $old.PSObject.Properties) { $own[$p.Name] = $p.Value } }
$own.models = $file
[IO.File]::WriteAllText($Settings, ($own | ConvertTo-Json), $utf8)
Say "存好了：$file。下次打开 play.cmd 就用它。" "Saved: $file. play.cmd uses it the next time it is opened."
