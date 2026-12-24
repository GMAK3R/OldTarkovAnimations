using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using ClassicMovement.OldAnimations.Patches;
using SPTushonka.Reflection.Patching;
using System;
using System.IO;

namespace ClassicMovement.OldAnimations;

/// <summary>
/// Classic Movement - Old Animations, the animation set addon for Classic Movement.
/// It swaps the player body animator controller for the 2020-era one and keeps every
/// player in a Fika raid on the animation set their own client reports.
/// </summary>
[BepInPlugin(Guid, Name, Version)]
[BepInDependency(ClassicMovementGuid)]
public class Plugin : BasePlugin
{
    public const string Guid = "com.boogle.classicmovement.oldanimations";

    public const string Name = "Classic Movement - Old Animations";

    public const string Version = "6.2.1";

    public const string ClassicMovementGuid = "com.boogle.classicmovement";

    internal static ManualLogSource LogSource;

    internal static ConfigEntry<bool> NostalgiaMode;

    internal static ConfigEntry<float> SyncIntervalSeconds;

    internal static ConfigEntry<bool> DiagnosticsLog;

    internal static ConfigEntry<bool> SprintPoseEnabled;

    internal static ConfigEntry<float> SprintPosePitch;

    internal static ConfigEntry<float> SprintPoseRoll;

    internal static ConfigEntry<float> SprintPoseDown;

    public override void Load()
    {
        LogSource = Log;

        LogSource.LogInfo($"Loading: {Name} {Version}");

        NostalgiaMode = Config.Bind(
            "General",
            "NostalgiaMode",
            false,
            "True = 2020-era Tarkov animations for your character. False = the vanilla animation set. "
            + "Movement itself comes from Classic Movement, so keep NoInertia on for the old movement.");

        SyncIntervalSeconds = Config.Bind(
            "Fika",
            "SyncIntervalSeconds",
            60f,
            new ConfigDescription(
                "How often (in seconds) the client publishes its animation set and picks up the other players' sets. "
                + "Lower it for faster propagation when testing.",
                new AcceptableValueRange<float>(5f, 300f)));

        SprintPoseEnabled = Config.Bind(
            "Sprint pose",
            "Enabled",
            false,
            "Procedural sprint weapon offset, off by default. The authentic sprint pose needs to be authored into the 5.0 weapon prefab controllers; this is only a stand-in.");

        SprintPosePitch = Config.Bind(
            "Sprint pose",
            "Pitch",
            60f,
            new ConfigDescription("How far the muzzle drops while sprinting (degrees).", new AcceptableValueRange<float>(0f, 120f)));

        SprintPoseRoll = Config.Bind(
            "Sprint pose",
            "Roll",
            -30f,
            new ConfigDescription("Sideways tilt of the weapon while sprinting (degrees).", new AcceptableValueRange<float>(-90f, 90f)));

        SprintPoseDown = Config.Bind(
            "Sprint pose",
            "Down",
            0.1f,
            new ConfigDescription("How far the weapon drops while sprinting (metres).", new AcceptableValueRange<float>(0f, 0.5f)));

        DiagnosticsLog = Config.Bind(
            "Debug",
            "DiagnosticsLog",
            true,
            "Writes controller swap details to the BepInEx log.");

        var pluginDirectory = Path.GetDirectoryName(typeof(Plugin).Assembly.Location) ?? Environment.CurrentDirectory;

        AnimationBundles.Load(pluginDirectory);

        WarnIfClassicMovementKeepsInertia();

        AnimationModes.SetEnabled(NostalgiaMode.Value && AnimationBundles.Loaded, live: false);

        Enable(new CreateBodyAnimatorPatch());
        Enable(new SetupAnimatorControllerPatch());

        if (SprintPoseEnabled.Value)
        {
            Enable(new WeaponSprintPosePatch());
        }

        AddComponent<SyncBehaviour>();

        NostalgiaMode.SettingChanged += (_, _) =>
        {
            AnimationModes.SetEnabled(NostalgiaMode.Value && AnimationBundles.Loaded, live: true);
            AnimationSync.ForcePublishSelfMode();
        };

        ModulePatch.Summarise(Name);

        LogSource.LogInfo($"Completed: {Name}");
    }

    private static void WarnIfClassicMovementKeepsInertia()
    {
        try
        {
            var config = Type.GetType("OldTarkovMovement.Plugin, ClassicMovement", throwOnError: false)
                ?.GetField("ModConfig", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)
                ?.GetValue(null);

            var noInertia = config?.GetType()
                .GetProperty("NoInertia")
                ?.GetValue(config) as bool?;

            if (noInertia == false)
            {
                LogSource.LogWarning(
                    "Classic Movement has NoInertia off. The old animation set is made for the old movement states, "
                    + "so turn NoInertia on in ClassicMovementServer's settings.jsonc for the intended look.");
            }
        }
        catch
        {
            // The check is a courtesy, never a reason to fail the load.
        }
    }

    private static void Enable(ModulePatch patch)
    {
        try
        {
            patch.Enable();
        }
        catch (Exception ex)
        {
            LogSource.LogError($"Failed to enable patch {patch.GetType().Name}: {ex}");
        }
    }
}
