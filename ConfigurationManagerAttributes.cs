namespace ClassicMovement.OldAnimations;

/// <summary>
/// Tag object read by BepInEx Configuration Manager. Entries tagged with
/// <see cref="IsAdvanced"/> are hidden unless advanced mode is enabled.
/// </summary>
internal sealed class ConfigurationManagerAttributes
{
    public bool? IsAdvanced;
}
