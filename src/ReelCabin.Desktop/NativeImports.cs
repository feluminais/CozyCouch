using System.Runtime.InteropServices;

// Every import is a Windows system DLL. Loading from System32 only stops a DLL of the same name beside the app.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
