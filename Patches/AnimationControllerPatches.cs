using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using System;
using System.Reflection;

namespace ClassicMovement.OldAnimations.Patches;

/// <summary>
/// Prepares the player's body animator and gives it the old animation set when it applies.
/// </summary>
public class CreateBodyAnimatorPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(
            typeof(Player),
            nameof(Player.CreateBodyAnimator),
            [typeof(bool)]);
    }

    [PatchPrefix]
    private static void Prefix()
    {
        try
        {
            // Remote players can use the old set even when the local player does not,
            // so classic animator mode is needed whenever either side may use it.
            if (AnimationModes.Enabled || AnimationSync.FikaPresent)
            {
                AnimationModes.ForceClassicBodyAnimator();
            }
        }
        catch (Exception ex)
        {
            ModLog.Error($"CreateBodyAnimatorPatch prefix failed: {ex}");
        }
    }

    [PatchPostfix]
    private static void Postfix(Player __instance)
    {
        try
        {
            AnimationModes.Apply(__instance, force: false, fullRebind: false);
        }
        catch (Exception ex)
        {
            ModLog.Error($"CreateBodyAnimatorPatch postfix failed: {ex}");
        }
    }
}

/// <summary>
/// Captures the vanilla controller and swaps in the old one before the animator is created.
/// </summary>
public class SetupAnimatorControllerPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(
            typeof(Player),
            nameof(Player.SetupAnimatorController),
            [typeof(bool)]);
    }

    [PatchPostfix]
    private static void Postfix(Player __instance)
    {
        try
        {
            var created = __instance._createdRuntimeAnimatorController;

            AnimationModes.CaptureVanillaController(created);

            if (created is null)
            {
                return;
            }

            if (AnimationModes.ShouldUseOld(__instance) && AnimationBundles.OldController is not null)
            {
                __instance._createdRuntimeAnimatorController = AnimationBundles.OldController;
            }
            else if (AnimationModes.VanillaController is not null)
            {
                __instance._createdRuntimeAnimatorController = AnimationModes.VanillaController;
            }

            // The body animator may already exist when this runs, so make sure the live
            // animator follows the controller we just chose.
            AnimationModes.Apply(__instance, force: true, fullRebind: false);
        }
        catch (Exception ex)
        {
            ModLog.Error($"SetupAnimatorControllerPatch failed: {ex}");
        }
    }
}
