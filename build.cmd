@echo off
cd /d "%~dp0"
if not exist node_modules\mathjax-full\package.json (
  call npm ci --ignore-scripts --no-audit --no-fund || exit /b 1
)
node build-math.js || exit /b 1
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist obj mkdir obj
"%CSC%" /nologo /r:System.IO.Compression.dll,System.IO.Compression.FileSystem.dll /out:obj\RestoreMath.exe RestoreMath.cs || exit /b 1
obj\RestoreMath.exe || exit /b 1
set MATH=obj\math
set FLAGS=/r:System.IO.Compression.dll /resource:obj\engine.zip,engine.zip /lib:%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF /r:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll /r:%MATH%\WpfMath.dll,%MATH%\XamlMath.Shared.dll /resource:%MATH%\WpfMath.dll,WpfMath.dll /resource:%MATH%\XamlMath.Shared.dll,XamlMath.Shared.dll /resource:MathLicense.md,MathLicense.md /resource:%MATH%\Fonts.md,Fonts.md /resource:linux\icons.json,icons.json /nologo /optimize+ /r:System.Net.Http.dll /r:System.Web.Extensions.dll /r:System.Security.dll
"%CSC%" %FLAGS% /target:winexe /out:Glance.exe Glance.cs History.cs Provider.cs ChatPlan.cs Glass.cs Themes.cs Features.cs MathEngine.cs Equations.cs Updates.cs || exit /b 1
if /i "%1"=="test" (
  "%CSC%" %FLAGS% /out:Tests.exe /main:Tests Tests.cs Glance.cs History.cs Provider.cs ChatPlan.cs Glass.cs Themes.cs Features.cs MathEngine.cs Equations.cs Updates.cs || exit /b 1
  Tests.exe
)
