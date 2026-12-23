using Comfort.Common;
using EFT;
using System;
using UnityEngine;

namespace ClassicMovement.OldAnimations;

/// <summary>
/// Keeps the weapon side of the sprint in sync with the movement state.
/// The arms/weapon graph follows <c>Physical.Sprinting</c>, which the old movement
/// states do not always raise, leaving the weapon in the ready pose while sprinting.
/// </summary>
internal static class WeaponPoseSync
{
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

            try
            {
                var weaponAnimation = player.ProceduralWeaponAnimation;

                if (weaponAnimation != null && weaponAnimation.Sprint != sprint)
                {
                    weaponAnimation.Sprint = sprint;
                }
            }
            catch
            {
                // No weapon in hands.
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

                Plugin.LogSource.LogInfo($"[WeaponPose] sprint={sprint} (physical={player.Physical?.Sprinting}).");
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogWarning($"[WeaponPose] sync failed: {ex.Message}");
        }
    }
}
