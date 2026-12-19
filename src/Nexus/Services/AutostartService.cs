using System;
using Microsoft.Win32;

namespace NexusDesktop.Services;

/// <summary>Windows autostart registration (HKCU Run key).</summary>
public static class AutostartService
{
    private const string KeyPath =
        @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "NexusDesktop";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return key?.GetValue(ValueName) is not null;
        }
        catch
        {
            return false;
        }
    }

    public static bool SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
            if (key is null) return false;

            if (enabled)
            {
                var exe = Environment.ProcessPath
                          ?? System.Diagnostics.Process.GetCurrentProcess()
                              .MainModule?.FileName;
                if (string.IsNullOrEmpty(exe)) return false;

                key.SetValue(ValueName, $"\"{exe}\" --tray");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }
}
