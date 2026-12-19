using System;
using System.Runtime.InteropServices;

namespace NexusDesktop.Services;

/// <summary>
/// Optional system acrylic blur (SetWindowCompositionAttribute).
/// Returns false when the effect is unavailable — callers then keep the
/// plain semi-transparent background and never present it as a
/// system blur effect.
/// </summary>
public static class BlurService
{
    private enum WindowCompositionAttribute
    {
        AccentPolicy = 19
    }

    private enum AccentState
    {
        Disabled = 0,
        EnableGradient = 1,
        EnableTransparentGradient = 2,
        EnableBlurBehind = 3,
        EnableAcrylicBlurBehind = 4
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public uint GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public WindowCompositionAttribute Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowCompositionAttribute(
        IntPtr hwnd, ref WindowCompositionAttributeData data);

    /// <summary>
    /// Tries to enable acrylic behind a layered window.
    /// </summary>
    /// <param name="hwnd">Target window handle.</param>
    /// <param name="tintHex">Tint colour, e.g. "#CC1B1B20".</param>
    public static bool TryEnableAcrylic(IntPtr hwnd, string tintHex)
    {
        if (hwnd == IntPtr.Zero) return false;

        try
        {
            if (!TryParseColor(tintHex, out uint argb)) return false;

            // Gradient colour is stored as AABBGGRR.
            uint a = (argb >> 24) & 0xFF;
            uint r = (argb >> 16) & 0xFF;
            uint g = (argb >> 8) & 0xFF;
            uint b = argb & 0xFF;
            uint gradient = (a << 24) | (b << 16) | (g << 8) | r;

            var accent = new AccentPolicy
            {
                AccentState = (int)AccentState.EnableAcrylicBlurBehind,
                AccentFlags = 2,
                GradientColor = gradient,
                AnimationId = 0
            };

            int size = Marshal.SizeOf<AccentPolicy>();
            IntPtr dataPtr = Marshal.AllocHGlobal(size);

            try
            {
                Marshal.StructureToPtr(accent, dataPtr, false);

                var data = new WindowCompositionAttributeData
                {
                    Attribute = WindowCompositionAttribute.AccentPolicy,
                    Data = dataPtr,
                    SizeOfData = size
                };

                return SetWindowCompositionAttribute(hwnd, ref data);
            }
            finally
            {
                Marshal.FreeHGlobal(dataPtr);
            }
        }
        catch
        {
            return false;
        }
    }

    private static bool TryParseColor(string hex, out uint argb)
    {
        argb = 0;
        if (string.IsNullOrWhiteSpace(hex)) return false;

        var value = hex.Trim().TrimStart('#');

        if (value.Length == 6)
            value = "FF" + value;

        if (value.Length != 8) return false;

        return uint.TryParse(value,
            System.Globalization.NumberStyles.HexNumber, null, out argb);
    }
}
