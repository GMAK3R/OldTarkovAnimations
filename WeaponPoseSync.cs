using Comfort.Common;
using EFT;
using System;
using UnityEngine;

namespace ClassicMovement.OldAnimations;

/// <summary>
/// Keeps the weapon side of the sprint in sync with the movement state.
///
/// The 5.0 game runs the body animator with the Base Layer up and the Weapon layer at
/// weight 0, because it no longer uses that layer for the first-person weapon. The old
/// 12.10 controller puts the sprint weapon pose on the Weapon layer, so the gun stays in
/// the ready pose unless that layer is weighted back in.
///
/// Do not touch ProceduralWeaponAnimation.Sprint here: it only drives the sprint FOV,
/// and forcing it zooms the camera.
/// </summary>
internal static class WeaponPoseSync
{
    private const int WeaponLayer = 1;

    private static bool? _lastSprint;
    private static float _nextLog;

    public static void Tick()
    {
        if (!AnimationModes.Enabled)
        {
            return;
        }

        try
        {
            if (!Singleton<GameWorld>.Instantiated)
            {
                return;
            }

            var player = Singleton<GameWorld>.Instance.MainPlayer;

            if (player == null)
            {
                return;
            }

            var movementContext = player.MovementContext;

            if (movementContext == null)
            {
                return;
            }

            var sprint = movementContext.IsSprintEnabled;

            // The old controller animates the sprint weapon pose on its Weapon layer.
            var weaponWeight = -1f;

            try
            {
                var animator = player.BodyAnimatorCommon;

                if (animator != null && animator.layerCount > WeaponLayer)
                {
                    weaponWeight = animator.GetLayerWeight(WeaponLayer);

                    if (weaponWeight < 0.99f)
                    {
                        animator.SetLayerWeight(WeaponLayer, 1f);
                        weaponWeight = 1f;
                    }
                }
            }
            catch
            {
                // The body animator can be between controllers.
            }

            try
            {
                if (player.HandsController is EFT.Player.FirearmController firearm
                    && firearm.FirearmsAnimator != null)
                {
                    firearm.FirearmsAnimator.SetSprint(sprint);
                }
            }
            catch
            {
                // Not a firearm.
            }

            if ((_lastSprint != sprint || weaponWeight < 0.99f) && Time.realtimeSinceStartup >= _nextLog)
            {
                _lastSprint = sprint;
                _nextLog = Time.realtimeSinceStartup + 1f;

                Plugin.LogSource.LogInfo($"[WeaponPose] sprint={sprint} weaponLayer={weaponWeight:0.00}.");
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogWarning($"[WeaponPose] sync failed: {ex.Message}");
        }
    }
}
