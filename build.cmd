@echo off
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set FLAGS=/resource:linux\icons.json,icons.json /nologo /optimize+ /r:System.Net.Http.dll /r:System.Web.Extensions.dll /r:System.Security.dll
"%CSC%" %FLAGS% /target:winexe /out:Glance.exe Glance.cs History.cs Provider.cs ChatPlan.cs Glass.cs Themes.cs Features.cs Updates.cs || exit /b 1
if /i "%1"=="test" (
  "%CSC%" %FLAGS% /out:Tests.exe /main:Tests Tests.cs Glance.cs History.cs Provider.cs ChatPlan.cs Glass.cs Themes.cs Features.cs Updates.cs || exit /b 1
  Tests.exe
)
