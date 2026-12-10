using System;
using System.IO;
using Microsoft.Win32;

namespace Culto.Desktop.Services;

internal static class GpuPreferenceRegistrar
{
    private const string DirectXPreferencesKey = @"Software\Microsoft\DirectX\UserGpuPreferences";
    private const string HighPerformanceValue = "GpuPreference=2;";

    public static void EnsureHighPerformancePreference()
    {
        try
        {
            var processPath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(processPath)) return;
            var appDir = Path.GetDirectoryName(processPath);
            if (string.IsNullOrWhiteSpace(appDir)) return;

            using var key = Registry.CurrentUser.CreateSubKey(DirectXPreferencesKey, writable: true);
            if (key is null) return;

            EnsureExecutablePreference(key, processPath);
            EnsureExecutablePreference(key, Path.Combine(appDir, "CefSharp.BrowserSubprocess.exe"));
            EnsureExecutablePreference(key, Path.Combine(appDir, "MoveHost", "Culto.MoveHost.exe"));
        }
        catch
        {
            // Registry access may be restricted by group policy or sandboxed test hosts.
        }
    }

    private static void EnsureExecutablePreference(RegistryKey key, string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath)) return;
        var fullPath = Path.GetFullPath(executablePath);
        var current = key.GetValue(fullPath) as string;
        if (!string.IsNullOrWhiteSpace(current) && current.Contains(HighPerformanceValue, StringComparison.OrdinalIgnoreCase))
            return;
        key.SetValue(fullPath, HighPerformanceValue, RegistryValueKind.String);
    }
}
