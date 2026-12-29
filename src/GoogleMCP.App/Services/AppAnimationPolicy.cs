using System.Runtime.InteropServices;

namespace GoogleMCP.App.Services;

// Kebijakan animasi: ForceSmoothAnimations (default true) meng-override Windows Animation effects Off
public static class AppAnimationPolicy
{
    private const uint SpiGetClientAreaAnimation = 0x1042;

    public static volatile bool ForceSmoothAnimations = true;
    public static volatile bool ReducedMotion = false;

    public static event Action? PolicyChanged;

    public static void Configure(bool forceSmoothAnimations, bool reducedMotion)
    {
        if (forceSmoothAnimations && reducedMotion)
        {
            reducedMotion = false;
        }

        ForceSmoothAnimations = forceSmoothAnimations;
        ReducedMotion = reducedMotion;
        PolicyChanged?.Invoke();
    }

    public static bool ShouldAnimate()
    {
        if (ReducedMotion) return false;
        if (ForceSmoothAnimations) return true;
        return IsOsClientAreaAnimationEnabled();
    }

    private static bool IsOsClientAreaAnimationEnabled()
    {
        if (!OperatingSystem.IsWindows()) return true;

        try
        {
            var enabled = true;
            if (SystemParametersInfoW(SpiGetClientAreaAnimation, 0, ref enabled, 0))
            {
                return enabled;
            }
        }
        catch { }

        return true;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfoW(
        uint uiAction,
        uint uiParam,
        [MarshalAs(UnmanagedType.Bool)] ref bool pvParam,
        uint fWinIni);
}
