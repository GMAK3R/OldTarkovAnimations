using EFT;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using System;
using System.Collections.Generic;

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
    private sealed class ParameterMap
    {
        public int WeaponTypeFloat = -1;
        public int UiWeaponType = -1;
        public int Pistol = -1;
        public int Sprint = -1;
        public int ThirdPerson = -1;
        public int ThirdPersonFloat = -1;
        public int Aiming = -1;
        public int LeftStance = -1;
    }

    // Animator parameter layout never changes for a live animator, so the name scan is
    // done once per animator instead of once per sprint change.
    private static readonly Dictionary<(IntPtr Animator, int ParameterCount), ParameterMap> ParameterMaps = new();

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
                ModLog.Warning($"Weapon graph refresh failed: {ex.Message}");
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

        var map = GetParameterMap(animator);

        if (map.WeaponTypeFloat >= 0)
        {
            animator.SetFloat(map.WeaponTypeFloat, (float)weaponType);
        }

        if (map.UiWeaponType >= 0)
        {
            animator.SetFloat(map.UiWeaponType, (float)weaponType);
        }

        if (map.Pistol >= 0)
        {
            animator.SetBool(map.Pistol, (int)weaponType == 1);
        }

        if (map.Sprint >= 0)
        {
            animator.SetBool(map.Sprint, sprinting);
        }

        if (map.ThirdPerson >= 0)
        {
            animator.SetBool(map.ThirdPerson, (int)view == 1);
        }

        if (map.ThirdPersonFloat >= 0)
        {
            animator.SetFloat(map.ThirdPersonFloat, (int)view == 1 ? 1f : 0f);
        }

        if (map.Aiming >= 0)
        {
            animator.SetBool(map.Aiming, aiming);
        }

        if (map.LeftStance >= 0)
        {
            animator.SetBool(map.LeftStance, leftStance);
        }
    }

    private static ParameterMap GetParameterMap(IAnimator animator)
    {
        var key = (IL2CPP.Il2CppObjectBaseToPtr((Il2CppObjectBase)animator), animator.parameterCount);

        if (ParameterMaps.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var map = new ParameterMap();
        var parameterCount = key.Item2;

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
                    if (isFloat)
                    {
                        map.WeaponTypeFloat = parameter.nameHash;
                    }

                    break;

                case "ui_weapontype":
                    if (isFloat)
                    {
                        map.UiWeaponType = parameter.nameHash;
                    }

                    break;

                case "pistol":
                    if (isBool)
                    {
                        map.Pistol = parameter.nameHash;
                    }

                    break;

                case "sprint":
                case "issprinting":
                    if (isBool)
                    {
                        map.Sprint = parameter.nameHash;
                    }

                    break;

                case "thirdperson":
                    if (isBool)
                    {
                        map.ThirdPerson = parameter.nameHash;
                    }

                    break;

                case "thirdpersonfloat":
                    if (isFloat)
                    {
                        map.ThirdPersonFloat = parameter.nameHash;
                    }

                    break;

                case "aiming":
                case "isaiming":
                    if (isBool)
                    {
                        map.Aiming = parameter.nameHash;
                    }

                    break;

                case "leftstance":
                case "lstance":
                    if (isBool)
                    {
                        map.LeftStance = parameter.nameHash;
                    }

                    break;
            }
        }

        ParameterMaps[key] = map;

        return map;
    }
}
