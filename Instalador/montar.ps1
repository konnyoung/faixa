# Monta o instalador do Faixa: compila, junta o .NET deste computador e fecha tudo em um .exe.
# Uso: powershell -ExecutionPolicy Bypass -File montar.ps1 [-App pasta-ja-compilada]
param([string]$App,[string]$Work="$env:TEMP\faixa-instalador")
$ErrorActionPreference='Stop'; $here=Split-Path -Parent $MyInvocation.MyCommand.Path; $src=Join-Path (Split-Path $here) 'Faixa'; $u=New-Object Text.UTF8Encoding $false
if(-not $App){ $App="$Work\compilado"; dotnet build "$src\Faixa.csproj" -c Release -nologo -v q -o $App; if($LASTEXITCODE){ throw 'O Faixa não compilou.' } }
$run=[IO.File]::ReadAllText("$App\Faixa.runtimeconfig.json") | ConvertFrom-Json; $net="$env:ProgramFiles\dotnet"; $ver=(Get-ChildItem "$net\shared\Microsoft.WindowsDesktop.App" -Directory | Where-Object { $_.Name -like '8.0.*' -and (Test-Path "$net\shared\Microsoft.NETCore.App\$($_.Name)") } | Sort-Object { [version]$_.Name } | Select-Object -Last 1).Name; if(-not $ver){ throw '.NET 8 Desktop não encontrado.' }
$pack="$Work\pacote-$([guid]::NewGuid().ToString('N').Substring(0,8))"; New-Item -ItemType Directory -Force "$pack\pt-BR","$pack\licencas-dotnet" | Out-Null
# primeiro a base, depois a parte de janelas, que traz as versões completas dos nomes repetidos
Copy-Item "$net\shared\Microsoft.NETCore.App\$ver\*" $pack -Exclude '*.deps.json','*.runtimeconfig.json','.version'; Get-ChildItem "$net\shared\Microsoft.WindowsDesktop.App\$ver" -File | Where-Object { $_.Name -notmatch '\.deps\.json$|\.runtimeconfig\.json$|^\.version$' } | Copy-Item -Destination $pack -Force
Copy-Item "$net\shared\Microsoft.WindowsDesktop.App\$ver\pt-BR\*" "$pack\pt-BR"; Copy-Item "$net\host\fxr\$ver\hostfxr.dll" $pack; Copy-Item "$net\LICENSE.txt","$net\ThirdPartyNotices.txt" "$pack\licencas-dotnet"; Copy-Item "$App\Faixa.exe","$App\Faixa.dll" $pack
$cfg=[ordered]@{ runtimeOptions=[ordered]@{ tfm='net8.0'; includedFrameworks=@([ordered]@{name='Microsoft.NETCore.App';version=$ver},[ordered]@{name='Microsoft.WindowsDesktop.App';version=$ver}); configProperties=$run.runtimeOptions.configProperties } }; [IO.File]::WriteAllText("$pack\Faixa.runtimeconfig.json",($cfg | ConvertTo-Json -Depth 6),$u)
# lista do que vai junto. Sem ela, o Faixa não abre quando é iniciado de dentro da própria pasta (atalho, duplo clique)
$run2=[ordered]@{}; $nat=[ordered]@{}; $res=[ordered]@{}
foreach($f in Get-ChildItem $pack -Recurse -File -Filter *.dll | Where-Object Name -ne 'Faixa.dll'){ $r=$f.FullName.Substring($pack.Length+1).Replace('\','/'); $fv=$f.VersionInfo; $i=[ordered]@{ fileVersion="$($fv.FileMajorPart).$($fv.FileMinorPart).$($fv.FileBuildPart).$($fv.FilePrivatePart)" }
 $an=$null; try{ $an=[Reflection.AssemblyName]::GetAssemblyName($f.FullName) } catch { }
 if($r -like '*/*'){ $res[$r]=[ordered]@{ locale=$r.Split('/')[0] } } elseif($an){ $run2[$r]=[ordered]@{ assemblyVersion="$($an.Version)"; fileVersion=$i.fileVersion } } else { $nat[$r]=$i } }
if(-not $nat['coreclr.dll'] -or -not $run2['System.Private.CoreLib.dll'] -or -not $run2['PresentationFramework.dll']){ throw 'A lista do .NET ficou incompleta.' }
$tg='.NETCoreApp,Version=v8.0/win-x64'; $fx="Faixa/$((Get-Item "$App\Faixa.exe").VersionInfo.FileVersion)"; $rp="runtimepack.Faixa.DotNet/$ver"
$deps=[ordered]@{ runtimeTarget=[ordered]@{ name=$tg; signature='' }; compilationOptions=[ordered]@{}; targets=[ordered]@{ $tg=[ordered]@{ $fx=[ordered]@{ dependencies=[ordered]@{ 'runtimepack.Faixa.DotNet'=$ver }; runtime=[ordered]@{ 'Faixa.dll'=[ordered]@{} } }; $rp=[ordered]@{ runtime=$run2; native=$nat; resources=$res } } }; libraries=[ordered]@{ $fx=[ordered]@{ type='project'; serviceable=$false; sha512='' }; $rp=[ordered]@{ type='runtimepack'; serviceable=$false; sha512='' } } }
[IO.File]::WriteAllText("$pack\Faixa.deps.json",($deps | ConvertTo-Json -Depth 8),$u)
# prova: tem de continuar aberto quando iniciado de dentro da própria pasta
$x=Start-Process "$pack\Faixa.exe" -ArgumentList '--fechar' -WorkingDirectory $pack -PassThru; $null=$x.Handle; if(-not $x.WaitForExit(20000)){ Stop-Process -Id $x.Id -Confirm:$false; throw 'O Faixa do pacote não respondeu.' }; if($x.ExitCode){ throw "O Faixa do pacote não abre (código 0x$('{0:X}' -f $x.ExitCode))." }
$v=(Get-Item "$App\Faixa.exe").VersionInfo.FileVersion; $csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"; [IO.File]::WriteAllText("$Work\versao.cs","[assembly: System.Reflection.AssemblyVersion(`"$v`")][assembly: System.Reflection.AssemblyFileVersion(`"$v`")]",$u)
$base=@('/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001',"/win32icon:$src\Faixa.ico","/win32manifest:$here\Instalador.manifest",'/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.IO.Compression.dll','/r:System.Core.dll')
& $csc $base "/out:$pack\Desinstalar Faixa.exe" "$here\Instalador.cs" "$Work\versao.cs"; if($LASTEXITCODE){ throw 'O desinstalador não compilou.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem; $zip="$pack.zip"; [IO.Compression.ZipFile]::CreateFromDirectory($pack,$zip,[IO.Compression.CompressionLevel]::Optimal,$false)
$out="$here\Faixa-Instalador-$(([version]$v).ToString(3)).exe"; & $csc $base "/out:$out" "/resource:$zip,pacote.zip" "/resource:$here\icone.png,icone.png" "$here\Instalador.cs" "$Work\versao.cs"; if($LASTEXITCODE){ throw 'O instalador não compilou.' }
"Pronto: $out ($([Math]::Round((Get-Item $out).Length/1MB)) MB, .NET $ver)"
