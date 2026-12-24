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

    public const string Version = "6.8.0";

    public const string ClassicMovementGuid = "com.boogle.classicmovement";

    internal static ManualLogSource LogSource;

    internal static ConfigEntry<bool> NostalgiaMode;

    internal static ConfigEntry<float> SyncIntervalSeconds;

    internal static ConfigEntry<bool> DiagnosticsLog;

    public override void Load()
    {
        LogSource = Log;

        NostalgiaMode = Config.Bind(
            "General",
            "NostalgiaMode",
            false,
            "True = 2020-era Tarkov animations for your character. False = the vanilla animation set. "
            + "The toggle applies immediately whenever you are not in a raid. Changing it during a raid "
            + "takes effect next raid. "
            + "Movement itself comes from Classic Movement, so keep NoInertia on for the old movement.");

        SyncIntervalSeconds = Config.Bind(
            "Fika",
            "SyncIntervalSeconds",
            60f,
            new ConfigDescription(
                "How often (in seconds) the client publishes its animation set and picks up the other players' sets. "
                + "Lower it for faster propagation when testing.",
                new AcceptableValueRange<float>(5f, 300f),
                new ConfigurationManagerAttributes { IsAdvanced = true }));

        DiagnosticsLog = Config.Bind(
            "Debug",
            "DiagnosticsLog",
            true,
            new ConfigDescription(
                "Writes controller and movement details to the BepInEx log.",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = true }));

        RemoveObsoleteSettings();

        ModLog.Info($"Loading: {Name} {Version}");

        var pluginDirectory = Path.GetDirectoryName(typeof(Plugin).Assembly.Location) ?? Environment.CurrentDirectory;

        AnimationBundles.Load(pluginDirectory);

        WarnIfClassicMovementKeepsInertia();

        AnimationModes.SetEnabled(NostalgiaMode.Value && AnimationBundles.Loaded);

        Enable(new CreateBodyAnimatorPatch());
        Enable(new SetupAnimatorControllerPatch());
        Enable(new Pre1212RecoilForcePatch());
        Enable(new GrenadeBackpackPatch());
        Enable(new GrenadeQuickSlotAddedPatch());
        Enable(new GrenadeQuickSlotRemovedPatch());
        Enable(new GrenadeCenterPositionPatch());
        Enable(new GrenadeCenterThrowPatch());
        Enable(new GrenadeFlashbangPositionPatch());

        AddComponent<SyncBehaviour>();

        NostalgiaMode.SettingChanged += (_, _) =>
        {
            // Swapping controllers under a live player is what produced the odd weapon
            // poses, so a raid that is already running keeps the set it started with.
            if (AnimationModes.IsInRaid())
            {
                ModLog.Warning("[NostalgiaMode] Changed in raid; the new value applies next raid.");
                return;
            }

            AnimationModes.SetEnabled(NostalgiaMode.Value && AnimationBundles.Loaded);
            AnimationSync.ForcePublishSelfMode();
        };

        if (ModLog.Enabled)
        {
            ModulePatch.Summarise(Name);
        }

        ModLog.Info($"Completed: {Name}");
    }

    /// <summary>
    /// Drops the [Sprint pose] section the old builds wrote. Its keys are unbound now, so
    /// they sit in BepInEx's orphaned entries and are re-saved forever. They have to be
    /// removed there; the file edit alone would come back on the next save.
    /// </summary>
    private void RemoveObsoleteSettings()
    {
        try
        {
            var orphaned = typeof(ConfigFile)
                .GetProperty("OrphanedEntries", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?.GetValue(Config) as System.Collections.IDictionary;

            if (orphaned == null)
            {
                return;
            }

            var removed = false;

            foreach (var key in new[] { "Enabled", "Pitch", "Roll", "Down" })
            {
                var definition = new ConfigDefinition("Sprint pose", key);

                if (orphaned.Contains(definition))
                {
                    orphaned.Remove(definition);
                    removed = true;
                }
            }

            if (removed)
            {
                Config.Save();
            }
        }
        catch
        {
            // Never a reason to fail the load; a stale section is harmless.
        }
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
                ModLog.Warning(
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
            ModLog.Error($"Failed to enable patch {patch.GetType().Name}: {ex}");
        }
    }
}
