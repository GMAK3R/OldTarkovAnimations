using Comfort.Common;
using EFT;
using System;
using UnityEngine;

namespace ClassicMovement.OldAnimations;

/// <summary>
/// Writes what the movement state machine and the body animator are doing into the log.
/// Used to tell an input/state problem apart from an animator/root-motion problem.
/// </summary>
internal static class MovementDiagnostics
{
    private const float LogInterval = 1f;
    private const float LogDurationSeconds = 180f;

    private static float _nextLog;
    private static Player _player;
    private static float _firstSeen;
    private static Vector3 _lastPosition;

    public static void Tick()
    {
        // Deliberately not gated on the Debug/DiagnosticsLog config entry: an old
        // config file keeps the value it was created with, and these lines only run
        // while the old animation set is active.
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

            var now = Time.realtimeSinceStartup;

            if (!ReferenceEquals(player, _player))
            {
                _player = player;
                _firstSeen = now;
                _lastPosition = player.Transform.position;
                _nextLog = 0f;
            }

            if (now < _nextLog || now - _firstSeen > LogDurationSeconds)
            {
                return;
            }

            _nextLog = now + LogInterval;

            var movementContext = player.MovementContext;

            if (movementContext == null)
            {
                Plugin.LogSource.LogWarning("[MoveDiag] MovementContext is null");
                return;
            }

            var animator = player.BodyAnimatorCommon;
            var controllerName = animator?.runtimeAnimatorController?.name ?? "null";
            var layerCount = animator?.layerCount ?? -1;
            var animatorState = "?";

            if (animator != null && layerCount > 0)
            {
                try
                {
                    var info = animator.GetCurrentAnimatorStateInfo(0);
                    animatorState = animator.GetStateName(ref info);
                }
                catch
                {
                    animatorState = "?";
                }
            }

            var position = player.Transform.position;
            var moved = (position - _lastPosition).magnitude;
            _lastPosition = position;

            var direction = movementContext.MovementDirection;
            var delta = movementContext.PlayerAnimatorDeltaPosition;
            var paramsText = "?";

            if (animator != null)
            {
                try
                {
                    paramsText =
                        $"p={animator.GetFloat(PlayerAnimator.POSE_LEVEL_PARAM_HASH):0.00} "
                        + $"sp={animator.GetFloat(PlayerAnimator.SPEED_PARAM_HASH):0.00} "
                        + $"dx={animator.GetFloat(PlayerAnimator.DIRECTION_X_PARAM_HASH):0.00} "
                        + $"dy={animator.GetFloat(PlayerAnimator.DIRECTION_Y_PARAM_HASH):0.00} "
                        + $"spr={animator.GetBool(PlayerAnimator.SPRINT_PARAM_HASH)} "
                        + $"ss={animator.GetFloat(PlayerAnimator.SPRINT_SPEED_PARAM_HASH):0.00} "
                        + $"si={animator.GetFloat(PlayerAnimator.SPRINT_INERTIA_PARAM_HASH):0.00} "
                        + $"inert={animator.GetBool(PlayerAnimator.INERT_PARAM_HASH)} "
                        + $"w1={(layerCount > 1 ? animator.GetLayerWeight(1) : -1f):0.00}";
                }
                catch
                {
                    paramsText = "?";
                }
            }

            Plugin.LogSource.LogWarning(
                $"[MoveDiag] ctx={movementContext.GetType().Name} ctrl={controllerName} layers={layerCount} "
                + $"anim={animatorState} baseW={(animator != null && layerCount > 0 ? animator.GetLayerWeight(0) : -1f):0.00} "
                + $"state={movementContext.CurrentState?.Name}/{movementContext.CurrentState?.Type} "
                + $"dir=({direction.x:0.00},{direction.y:0.00}) moved={moved:0.000} "
                + $"delta=({delta.x:0.000},{delta.y:0.000},{delta.z:0.000}) "
                + $"speed={movementContext.SmoothedCharacterMovementSpeed:0.000} pose={movementContext.PoseLevel:0.00} "
                + $"grounded={movementContext.IsGrounded} canWalk={movementContext.CanWalk} canSprint={movementContext.CanSprint} "
                + $"states={movementContext.States?.Count ?? -1} fast={AppEnvironment.Config?.UseBodyFastAnimator} "
                + $"spirit={AppEnvironment.Config?.UseSpiritPlayer} "
                + $"phys={(player.Physical != null ? player.Physical.Sprinting : false)} "
                + $"pwa={(player.ProceduralWeaponAnimation != null ? player.ProceduralWeaponAnimation.Sprint : false)} "
                + $"hands={player.HandsController?.GetType().Name ?? "null"} {paramsText}");
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogWarning($"[MoveDiag] failed: {ex.Message}");
        }
    }
}
