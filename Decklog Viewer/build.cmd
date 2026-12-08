@echo off
rem Rebuilds "Decklog Viewer.exe" with the C# compiler that ships with Windows.
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ ^
  /out:"%~dp0Decklog Viewer.exe" ^
  /r:System.Net.Http.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
  "%~dp0DeckViewer.cs" "%~dp0Settings.cs" "%~dp0Stats.cs" "%~dp0CardFiles.cs" "%~dp0DeckTools.cs"
