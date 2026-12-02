@echo off
rem Build Wi-Fi Analyzer for Windows with the built-in .NET Framework 4.8 compiler.
cd /d "%~dp0src"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -codepage:65001 -optimize+ -target:winexe ^
  -out:..\WifiAnalyzer.exe -win32manifest:app.manifest -resource:oui.txt,oui.txt ^
  -r:System.Windows.Forms.dll -r:System.Drawing.dll ^
  AssemblyInfo.cs Model.cs Scanner.cs Theme.cs Widgets.cs Graphs.cs Rows.cs MainForm.cs
