using EFT.Animations.NewRecoil;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using System;
using System.Reflection;

namespace ClassicMovement.OldAnimations.Patches;

/// <summary>
/// The 4.1 addon's pre-12.12 recoil: multiplies the local player's recoil forces by the
/// 12.10 ratios while NostalgiaMode is on. With it off the vanilla recoil is untouched.
/// </summary>
public class Pre1212RecoilForcePatch : ModulePatch
{
    // 12.10 defaults from the 4.1 addon (used when recoil1210.json is absent, which it is
    // in the shipped addon).
    private const float UpRatio = 1.24f;
    private const float BackRatio = 1.181f;
    private const float FirstShotBoost = 1.864f;

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(
            typeof(NewRecoilShotEffect),
            nameof(NewRecoilShotEffect.AddRecoilForce),
            [typeof(float)]);
    }

    [PatchPostfix]
    private static void Postfix(NewRecoilShotEffect __instance)
    {
        if (!AnimationModes.Enabled || !IsLocalGun(__instance))
        {
            return;
        }

        try
        {
            var boost = __instance._autoFireShotIndex <= 1 ? FirstShotBoost : 1f;
            var up = UpRatio * boost;
            var back = BackRatio * boost;

            var camera = __instance.CameraRotationRecoil;
            camera.ForceAccumulatorLimitless *= up;

            var handRotation = __instance.HandRotationRecoil;
            handRotation.ForceAccumulatorLimitless *= up;

            var handPosition = __instance.HandPositionRecoil;
            handPosition.ForceAccumulatorLimitless *= back;
        }
        catch (Exception ex)
        {
            ModLog.Warning($"Recoil patch failed: {ex.Message}");
        }
    }

    private static bool IsLocalGun(NewRecoilShotEffect effect)
    {
        if (effect == null)
        {
            return false;
        }

        try
        {
            var firearm = effect._firearmController;

            if (firearm == null)
            {
                return false;
            }

            var player = firearm._player;

            return player != null && player.IsYourPlayer;
        }
        catch
        {
            return false;
        }
    }
}
