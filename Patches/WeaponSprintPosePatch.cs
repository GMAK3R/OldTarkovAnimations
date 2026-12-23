using EFT.Animations;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using System;
using System.Reflection;
using UnityEngine;

namespace ClassicMovement.OldAnimations.Patches;

/// <summary>
/// The 12.10 controller has no sprint-hands layer, so the 5.0 weapon graph never lowers
/// the gun while sprinting. This applies a small procedural offset to the weapon root
/// after the weapon animation has been positioned.
///
/// LateTransformations is the last transform stage of the weapon animation; patching
/// ApplyPosition there made the pose last a single frame before the springs overwrote it.
/// </summary>
public class WeaponSprintPosePatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(
            typeof(ProceduralWeaponAnimation),
            nameof(ProceduralWeaponAnimation.LateTransformations),
            [typeof(float)]);
    }

    [PatchPostfix]
    private static void Postfix(ProceduralWeaponAnimation __instance)
    {
        WeaponSprintPose.Apply(__instance);
    }
}

internal static class WeaponSprintPose
{
    private static float _blend;
    private static bool _loggedFailure;

    /// <summary>Set from the movement state by <see cref="WeaponPoseSync"/>.</summary>
    public static bool Sprinting;

    public static void Apply(ProceduralWeaponAnimation weaponAnimation)
    {
        if (!AnimationModes.Enabled
            || Plugin.SprintPoseEnabled?.Value != true
            || weaponAnimation == null)
        {
            return;
        }

        try
        {
            var aiming = weaponAnimation.IsAiming;
            var target = Sprinting && !aiming ? 1f : 0f;

            _blend = Mathf.MoveTowards(_blend, target, Time.deltaTime * 5f);

            if (_blend <= 0.001f)
            {
                return;
            }

            var spring = weaponAnimation.HandsContainer;

            if (spring == null)
            {
                return;
            }

            var root = spring.WeaponRoot;

            if (root == null)
            {
                return;
            }

            var pitch = (Plugin.SprintPosePitch?.Value ?? 60f) * _blend;
            var roll = (Plugin.SprintPoseRoll?.Value ?? -30f) * _blend;
            var down = (Plugin.SprintPoseDown?.Value ?? 0.1f) * _blend;

            root.localPosition += new Vector3(0f, -down, 0f);
            root.localRotation *= Quaternion.Euler(pitch, 0f, roll);
        }
        catch (Exception ex)
        {
            if (!_loggedFailure)
            {
                _loggedFailure = true;
                Plugin.LogSource.LogWarning($"Weapon sprint pose failed: {ex.Message}");
            }
        }
    }
}
