param([string]$Tag='1.6.0')
$ErrorActionPreference='Stop'
# 输入已验证的dist版本目录，输出携带全部组件的安装向导，不含任何用户data。
$projectRoot=Split-Path -Parent $PSScriptRoot
$release=Join-Path $projectRoot ('dist\'+$Tag)
$payload=Join-Path $projectRoot ('dist\payload-'+$Tag+'.zip')
$setup=Join-Path $projectRoot ('dist\ReadingFootprint-Setup-'+$Tag+'.exe')
if((Test-Path -LiteralPath $payload) -or (Test-Path -LiteralPath $setup)){throw '输出已存在，请选择新的版本标签。'}
Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem
$archive=[IO.Compression.ZipFile]::Open($payload,[IO.Compression.ZipArchiveMode]::Create)
try {
 foreach($file in Get-ChildItem -LiteralPath $release -File -Recurse){
  $relative=$file.FullName.Substring($release.Length+1)
  if($relative -match '(^|\\)(data|window-cache|tests)(\\|$)'){continue}
  [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$file.FullName,$relative,[IO.Compression.CompressionLevel]::Optimal)
 }
} finally {$archive.Dispose()}
$compiler='C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "/resource:$payload,payload.zip" "/resource:$(Join-Path $projectRoot 'assets\blue-icon-v1\icon-128.png'),brand.png" "/resource:$(Join-Path $projectRoot 'assets\blue-icon-v1\reading-footprint.ico'),brand.ico" "/out:$setup" "/win32manifest:$(Join-Path $projectRoot 'src\app.manifest')" "/win32icon:$(Join-Path $projectRoot 'assets\blue-icon-v1\reading-footprint.ico')" (Join-Path $projectRoot 'src\Setup.cs') (Join-Path $projectRoot 'src\SetupDesign.cs') (Join-Path $projectRoot 'src\AssemblyInfo.cs')
if($LASTEXITCODE -ne 0){throw '安装向导编译失败。'}
Get-FileHash -LiteralPath $setup -Algorithm SHA256 | Select-Object Hash,Path
