#requires -Version 7.0
# Source build of the Windows desktop application, without official branding.
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $target='x86_64-pc-windows-msvc'
    $env:CARGO_TARGET_DIR=Join-Path $PWD 'build/cargo'
    $env:CARGO_ENCODED_RUSTFLAGS="-Ctarget-feature=+crt-static"
    & cargo build --release --locked --manifest-path native/Cargo.toml -p shijing-core --target $target --features light-edition
    if($LASTEXITCODE){throw 'Rust build failed'}
    $core=Join-Path $env:CARGO_TARGET_DIR "$target/release/shijing-core.exe"
    $hash=(Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash
    & dotnet publish desktop/Wpf/Wpf.csproj -c Release -r win-x64 --self-contained false -o build/app -p:ShijingPublicBeta=true -p:ShijingSmartEdition=true -p:ShijingRepository=sheeepa/Shijing "-p:NativeCorePath=$core" "-p:NativeCoreSha256=$hash"
    if($LASTEXITCODE){throw 'WPF build failed'}
    $notices=Join-Path $PWD 'build/Notices'
    [IO.Directory]::CreateDirectory($notices) | Out-Null
    foreach($f in 'LICENSE','NOTICE','TRADEMARKS.md','DEPENDENCIES.md'){
        Copy-Item -LiteralPath $f -Destination $notices
    }
    foreach($f in 'INTEL_EULA','INTEL_THIRD_PARTY','MPL_2_0','LIGHT_NOTICES','LIGHT_PRIVACY'){
        $file=@{INTEL_EULA='Intel-EULA.txt';INTEL_THIRD_PARTY='Intel-Third-Party.txt';MPL_2_0='MPL-2.0.txt';LIGHT_NOTICES='ThirdPartyNotices.md';LIGHT_PRIVACY='Privacy.md'}[$f]
        Copy-Item -LiteralPath "docs/native/$f.md" -Destination (Join-Path $notices $file)
    }
    $rows=Get-ChildItem -LiteralPath $notices -File | Sort-Object Name | ForEach-Object {
        (Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant()+'  Notices/'+$_.Name
    }
    $rows | Set-Content -LiteralPath build/SHA256SUMS.txt -Encoding utf8NoBOM
    Write-Host 'Start build/app/Shijing.Wpf.exe'
} finally {Pop-Location}
