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

    /// <summary>
    /// Forgets the last pushed sprint state. The body/hands graphs are replaced on a
    /// NostalgiaMode toggle, so the next tick has to push everything again.
    /// </summary>
    public static void ResetState()
    {
        _lastSprint = null;
        _loggedPlayer = null;
    }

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

            // 4.1's MovementContext.SetPatrol raises IsInPatrol and calls
            // HandsAnimator.SetPatrol(...), which is the animation that lowers the
            // first-person weapon while sprinting. The modern sprint path no longer
            // calls it for the local player, so drive it here.
            try
            {
                movementContext.SetPatrol(sprint);
            }
            catch
            {
                // SetPatrol is optional on stubs.
            }

            var animator = player.BodyAnimatorCommon;

            if (animator != null && ModLog.Enabled && !ReferenceEquals(player, _loggedPlayer))
            {
                _loggedPlayer = player;
                LogLayers(animator, Math.Min(animator.layerCount, 4));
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

            if (_lastSprint != sprint)
            {
                _lastSprint = sprint;

                // Same as the 4.1 addon: re-push the sprint/aim parameters into the
                // body and hands graphs when the sprint state changes.
                WeaponGraphRefresh.Refresh(player);

                if (ModLog.Enabled && Time.realtimeSinceStartup >= _nextLog)
                {
                    _nextLog = Time.realtimeSinceStartup + 1f;
                    ModLog.Info($"[WeaponPose] sprint={sprint}.");
                }
            }
        }
        catch (Exception ex)
        {
            ModLog.Warning($"[WeaponPose] sync failed: {ex.Message}");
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

            ModLog.Info($"[WeaponPose] body layers: {text}");
        }
        catch (Exception ex)
        {
            ModLog.Warning($"[WeaponPose] could not read the layer names: {ex.Message}");
        }
    }
}
