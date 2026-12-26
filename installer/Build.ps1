$ErrorActionPreference='Stop'
$project=(Resolve-Path "$PSScriptRoot\..").Path
Push-Location $project
try {
    & .\BuildUI.cmd
    if($LASTEXITCODE){throw 'React build failed'}
    $base=Join-Path $project 'artifacts'
    $stage=Join-Path $base ([guid]::NewGuid().ToString('N'))
    dotnet publish desktop/FocusOS.csproj -c Release -m:1 -o $stage
    if($LASTEXITCODE){throw 'Desktop publish failed'}
    $items=Get-ChildItem $stage|Where-Object Extension -ne '.pdb'
    Compress-Archive -LiteralPath $items.FullName -DestinationPath "$base\payload.zip" -Force
    & "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ "/out:$base\FocusOS-Setup.exe" "/win32icon:$project\desktop\FocusOS.ico" /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll /reference:Microsoft.CSharp.dll "/resource:$base\payload.zip,FocusPayload" "$project\installer\Setup.cs" "$project\desktop\Links.cs"
    if($LASTEXITCODE){throw 'Setup compilation failed'}
    Write-Output "$base\FocusOS-Setup.exe"
} finally { Pop-Location }
