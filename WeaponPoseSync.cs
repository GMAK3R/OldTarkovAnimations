using Comfort.Common;
using EFT;
using System;
using UnityEngine;

namespace ClassicMovement.OldAnimations;

/// <summary>
/// Keeps the weapon side of the sprint in sync with the movement state.
///
/// The 5.0 game runs the body animator with the Base Layer up and the extra layers at
/// weight 0, because it drives the first-person weapon from layers the old controller
/// does not always use the same way. The old 12.10 controller puts the sprint weapon
/// pose on one of its 4 layers, so the gun stays in the ready pose unless those layers
/// are weighted in.
///
/// Do not touch ProceduralWeaponAnimation.Sprint here: it only drives the sprint FOV,
/// and forcing it zooms the camera.
/// </summary>
internal static class WeaponPoseSync
{
    private static Player _loggedPlayer;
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
            var animator = player.BodyAnimatorCommon;

            if (animator != null)
            {
                // Only Base Layer and Weapon may be weighted in. UtilityOperation and GUI
                // override the body pose and freeze the player when weighted to 1.
                var layerCount = Math.Min(animator.layerCount, 2);

                for (var i = 0; i < layerCount; i++)
                {
                    if (animator.GetLayerWeight(i) < 0.99f)
                    {
                        animator.SetLayerWeight(i, 1f);
                    }
                }

                if (!ReferenceEquals(player, _loggedPlayer))
                {
                    _loggedPlayer = player;
                    LogLayers(animator, Math.Min(animator.layerCount, 4));
                }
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

            if (_lastSprint != sprint && Time.realtimeSinceStartup >= _nextLog)
            {
                _lastSprint = sprint;
                _nextLog = Time.realtimeSinceStartup + 1f;

                Plugin.LogSource.LogInfo($"[WeaponPose] sprint={sprint}.");
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogWarning($"[WeaponPose] sync failed: {ex.Message}");
        }
    }

    private static void LogLayers(IAnimator animator, int layerCount)
    {
        try
        {
            var text = string.Empty;

            for (var i = 0; i < layerCount; i++)
            {
                text += $"{i}='{animator.GetLayerName(i)}' w={animator.GetLayerWeight(i):0.00} ";
            }

            Plugin.LogSource.LogInfo($"[WeaponPose] body layers: {text}");
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogWarning($"[WeaponPose] could not read the layer names: {ex.Message}");
        }
    }
}
