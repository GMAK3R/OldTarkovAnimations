using EFT;
using System;

namespace ClassicMovement.OldAnimations;

/// <summary>
/// The 4.1 addon's RefreshWeaponAnimatorState, ported to 5.0.
///
/// After the body controller is swapped the weapon graph can be left on the wrong
/// parameters. This pushes the weapon type, point of view, sprint, aiming and left
/// stance into the body and hands animators, using the parameter names the animators
/// actually have.
/// </summary>
internal static class WeaponGraphRefresh
{
    private static bool _loggedFailure;

    public static void Refresh(Player player)
    {
        if (player == null)
        {
            return;
        }

        try
        {
            var movementContext = player.MovementContext;

            if (movementContext == null)
            {
                return;
            }

            var playerAnimator = movementContext.PlayerAnimator;

            if (playerAnimator == null)
            {
                return;
            }

            var hands = player.HandsController;
            var weaponType = player.GetWeaponAnimationType(hands);
            var aiming = hands != null && hands.IsAiming;
            var sprinting = movementContext.IsSprintEnabled;
            var leftStance = movementContext.LeftStanceController != null && movementContext.LeftStanceController.LeftStance;

            playerAnimator.SetWeaponId(weaponType);
            movementContext.PlayerAnimatorPointOfView(player.PointOfView);

            Apply(playerAnimator.Animator, weaponType, player.PointOfView, sprinting, aiming, leftStance);

            if (hands is EFT.Player.FirearmController firearm && firearm.FirearmsAnimator != null)
            {
                playerAnimator.SetAiming(aiming);

                var firearmsAnimator = firearm.FirearmsAnimator;

                // The 4.1 addon toggled it so the graph re-evaluates the transition.
                firearmsAnimator.SetSprint(false);
                firearmsAnimator.SetSprint(sprinting);
                firearmsAnimator.SetAiming(aiming);

                Apply(firearmsAnimator.Animator, weaponType, player.PointOfView, sprinting, aiming, leftStance);
            }
        }
        catch (Exception ex)
        {
            if (!_loggedFailure)
            {
                _loggedFailure = true;
                Plugin.LogSource.LogWarning($"Weapon graph refresh failed: {ex.Message}");
            }
        }
    }

    private static void Apply(
        IAnimator animator,
        EFT.PlayerAnimator.EWeaponAnimationType weaponType,
        EPointOfView view,
        bool sprinting,
        bool aiming,
        bool leftStance)
    {
        if (animator == null)
        {
            return;
        }

        var parameterCount = animator.parameterCount;

        for (var i = 0; i < parameterCount; i++)
        {
            var parameter = animator.GetParameter(i);
            var name = animator.GetParameterName(parameter.nameHash)?.ToLowerInvariant();

            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            var isFloat = parameter.type == UnityEngine.AnimatorControllerParameterType.Float;
            var isBool = parameter.type == UnityEngine.AnimatorControllerParameterType.Bool;

            switch (name)
            {
                case "weapontypefloat":
                case "ui_weapontype":
                    if (isFloat)
                    {
                        animator.SetFloat(parameter.nameHash, (float)weaponType);
                    }

                    break;

                case "pistol":
                    if (isBool)
                    {
                        animator.SetBool(parameter.nameHash, (int)weaponType == 1);
                    }

                    break;

                case "sprint":
                case "issprinting":
                    if (isBool)
                    {
                        animator.SetBool(parameter.nameHash, sprinting);
                    }

                    break;

                case "thirdperson":
                    if (isBool)
                    {
                        animator.SetBool(parameter.nameHash, (int)view == 1);
                    }

                    break;

                case "thirdpersonfloat":
                    if (isFloat)
                    {
                        animator.SetFloat(parameter.nameHash, (int)view == 1 ? 1f : 0f);
                    }

                    break;

                case "aiming":
                case "isaiming":
                    if (isBool)
                    {
                        animator.SetBool(parameter.nameHash, aiming);
                    }

                    break;

                case "leftstance":
                case "lstance":
                    if (isBool)
                    {
                        animator.SetBool(parameter.nameHash, leftStance);
                    }

                    break;
            }
        }
    }
}
