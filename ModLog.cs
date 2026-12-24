namespace ClassicMovement.OldAnimations;

/// <summary>
/// Every line this mod writes goes through here, and only when Debug/DiagnosticsLog is on.
/// </summary>
internal static class ModLog
{
    /// <summary>True when the addon is allowed to write to the log.</summary>
    public static bool Enabled => Plugin.DiagnosticsLog?.Value == true;

    public static void Info(string message)
    {
        if (Enabled)
        {
            Plugin.LogSource?.LogInfo(message);
        }
    }

    public static void Warning(string message)
    {
        if (Enabled)
        {
            Plugin.LogSource?.LogWarning(message);
        }
    }

    public static void Error(string message)
    {
        if (Enabled)
        {
            Plugin.LogSource?.LogError(message);
        }
    }
}
