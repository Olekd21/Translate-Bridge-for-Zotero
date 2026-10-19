param([string]$Tag = '1.6.0')
$ErrorActionPreference = 'Stop'
# 普通可手动运行脚本：输入src/ui/connectors，输出新的dist版本目录。
$projectRoot = Split-Path -Parent $PSScriptRoot
$outputRoot = Join-Path $projectRoot ('dist\' + $Tag)
if (Test-Path -LiteralPath $outputRoot) { throw '该版本输出已存在，请使用新Tag，避免覆盖已验证文件。' }
New-Item -ItemType Directory -Path $outputRoot | Out-Null
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$vendor = Join-Path $projectRoot 'vendor\webview2-1.0.3537.50'
$arguments = @('/nologo','/target:winexe','/platform:x64','/optimize+','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Web.Extensions.dll',('/r:' + (Join-Path $vendor 'Microsoft.Web.WebView2.Core.dll')),('/r:' + (Join-Path $vendor 'Microsoft.Web.WebView2.WinForms.dll')),('/out:' + (Join-Path $outputRoot 'ReadingFootprint.exe')))
foreach ($name in @('index.html','app.js','weread-view.js','notes.js','ai.js','weread.js','library.js','style.css','connect.html','connect.js')) { $arguments += '/resource:' + (Join-Path $projectRoot ('ui\' + $name)) + ',' + $name }
$arguments += (Join-Path $projectRoot 'src\Core.cs')
$arguments += (Join-Path $projectRoot 'src\BrowserBridge.cs')
$arguments += (Join-Path $projectRoot 'src\Notes.cs')
$arguments += (Join-Path $projectRoot 'src\Library.cs')
$arguments += (Join-Path $projectRoot 'src\ZoteroBridge.cs')
$arguments += (Join-Path $projectRoot 'src\AiNotes.cs')
$arguments += (Join-Path $projectRoot 'src\Weread.cs')
$arguments += (Join-Path $projectRoot 'src\WereadApi.cs')
$arguments += '/r:System.Security.dll'
if($Tag -like '*weread-test*'){$arguments += '/define:WEREAD_TEST'}
if($Tag -like '*bridge-test*'){$arguments += '/define:BRIDGE_TEST'}
$arguments += (Join-Path $projectRoot 'src\Report.cs')
$arguments += (Join-Path $projectRoot 'src\Program.cs')
$arguments += (Join-Path $projectRoot 'src\Dashboard.cs')
$arguments += (Join-Path $projectRoot 'src\ReadingWidget.cs')
$arguments += (Join-Path $projectRoot 'src\Pairing.cs')
$arguments += '/resource:' + (Join-Path $projectRoot 'assets\blue-icon-v1\reading-footprint.ico') + ',brand.ico'
$arguments += '/resource:' + (Join-Path $projectRoot 'assets\reading-footprint-blue.svg') + ',brand.svg'
$arguments += '/resource:' + (Join-Path $projectRoot 'assets\blue-icon-v1\icon-128.png') + ',brand.png'
$arguments += (Join-Path $projectRoot 'src\AssemblyInfo.cs')
$arguments += '/win32manifest:' + (Join-Path $projectRoot 'src\app.manifest')
$arguments += '/win32icon:' + (Join-Path $projectRoot 'assets\blue-icon-v1\reading-footprint.ico')
& $compiler @arguments
if ($LASTEXITCODE -ne 0) { throw '编译失败。' }
foreach($file in @('Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll','LICENSE.txt','NOTICE.txt')) {Copy-Item -LiteralPath (Join-Path $vendor $file) -Destination (Join-Path $outputRoot $file)}
& node (Join-Path $projectRoot 'scripts\build-browser.cjs')
if($LASTEXITCODE -ne 0){throw 'Browser build failed'}
Copy-Item -LiteralPath (Join-Path $projectRoot 'connectors\browser') -Destination (Join-Path $outputRoot 'browser-extension') -Recurse
$zoteroPackage = Join-Path $projectRoot 'dist\translate-bridge-zotero-1.6.0.xpi'
if (!(Test-Path -LiteralPath $zoteroPackage)) { throw '请先运行 node scripts/build-zotero-bridge.cjs 构建 Zotero 组件。' }
$zoteroOutput = Join-Path $outputRoot 'zotero-connector'
New-Item -ItemType Directory -Path $zoteroOutput | Out-Null
Copy-Item -LiteralPath $zoteroPackage -Destination $zoteroOutput
Add-Type -AssemblyName System.IO.Compression.FileSystem
if (Test-Path -LiteralPath (Join-Path $projectRoot 'README.md')) { Copy-Item -LiteralPath (Join-Path $projectRoot 'README.md') -Destination (Join-Path $outputRoot '使用说明.md') }
Get-FileHash -LiteralPath (Join-Path $outputRoot 'ReadingFootprint.exe') -Algorithm SHA256 | Select-Object Hash,Path
