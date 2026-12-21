$fw="C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$refs=Get-ChildItem C:\Windows\System32\WinMetadata\*.winmd | ForEach-Object {"/r:"+$_.FullName}
& "$fw\csc.exe" /nologo /optimize+ /platform:x64 /target:winexe /out:..\outputs\WaveScopeBLE4.exe $refs "/r:$fw\System.Runtime.WindowsRuntime.dll" "/r:$fw\System.Runtime.InteropServices.WindowsRuntime.dll" "/r:$fw\System.Runtime.dll" BLE4.cs
exit $LASTEXITCODE
