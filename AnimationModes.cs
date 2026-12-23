using Comfort.Common;
using EFT;
using Il2CppInterop.Runtime;
using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ClassicMovement.OldAnimations;

/// <summary>
/// Decides which body animator controller every player should use and applies it.
/// </summary>
internal static class AnimationModes
{
    public static bool Enabled { get; private set; }

    public static RuntimeAnimatorController VanillaController { get; private set; }

    private static bool? _originalUseBodyFastAnimator;
    private static bool? _originalUseSpiritPlayer;

    public static void SetEnabled(bool enabled, bool live)
    {
        Enabled = enabled && AnimationBundles.Loaded;

        if (Enabled)
        {
            ForceClassicBodyAnimator();
        }
        else
        {
            RestoreAnimatorSettings();
        }

        if (live)
        {
            ApplyToAll(force: true);
        }

        Plugin.LogSource.LogInfo($"[NostalgiaMode] {(Enabled ? "ENABLED" : "DISABLED")}{(live ? ", swapped live player controllers." : string.Empty)}");
    }

    public static void CaptureVanillaController(RuntimeAnimatorController controller)
    {
        if (controller != null
            && string.Equals(controller.name, "Player_anim_controller", StringComparison.OrdinalIgnoreCase))
        {
            VanillaController = controller;
        }
    }

    public static bool ShouldUseOld(Player player)
    {
        if (player == null || AnimationBundles.OldController == null)
        {
            return false;
        }

        if (player.UsedSimplifiedSkeleton || IsBtrFallback(player))
        {
            return false;
        }

        if (IsLocalPlayer(player))
        {
            return Enabled;
        }

        if (!AnimationSync.FikaPresent)
        {
            return false;
        }

        var profileId = player.ProfileId;

        return !string.IsNullOrEmpty(profileId) && AnimationSync.GetRemoteOldMode(profileId);
    }

    public static void Apply(Player player, bool force = false)
    {
        if (player == null)
        {
            return;
        }

        try
        {
            if (player.UsedSimplifiedSkeleton || IsBtrFallback(player))
            {
                return;
            }

            var animator = player.BodyAnimatorCommon;

            if (animator == null)
            {
                return;
            }

            var useOld = ShouldUseOld(player);
            var desired = useOld ? AnimationBundles.OldController : VanillaController;

            if (desired == null)
            {
                return;
            }

            if (animator.runtimeAnimatorController == desired && !force)
            {
                return;
            }

            animator.runtimeAnimatorController = desired;

            try
            {
                animator.RebindBones();
            }
            catch
            {
                // Some animator implementations are already bound.
            }

            try
            {
                animator.Reset();
                animator.speed = 1f;
            }
            catch (Exception ex)
            {
                Plugin.LogSource.LogWarning($"Could not reset the swapped animator: {ex.Message}");
            }

            ResetLayerWeights(animator, useOld);

            if (Plugin.DiagnosticsLog.Value)
            {
                Plugin.LogSource.LogInfo(
                    $"[NostalgiaMode] {PlayerLabel(player)} now uses the {(useOld ? "old" : "vanilla")} controller ({animator.layerCount} layers).");
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogWarning($"Could not apply the animation controller: {ex.Message}");
        }
    }

    public static void ApplyToAll(bool force)
    {
        foreach (var player in GetPlayers())
        {
            Apply(player, force);
        }
    }

    public static void ForceClassicBodyAnimator()
    {
        try
        {
            var config = AppEnvironment.Config;

            if (config == null)
            {
                return;
            }

            _originalUseBodyFastAnimator ??= config.UseBodyFastAnimator;
            _originalUseSpiritPlayer ??= config.UseSpiritPlayer;

            if (config.UseBodyFastAnimator)
            {
                config.UseBodyFastAnimator = false;
                Plugin.LogSource.LogInfo("Disabled UseBodyFastAnimator so the body controller can be swapped at runtime.");
            }

            if (config.UseSpiritPlayer)
            {
                config.UseSpiritPlayer = false;
                Plugin.LogSource.LogInfo("Disabled UseSpiritPlayer because the old animation set does not support the spirit player.");
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogWarning($"Could not adjust the animator settings: {ex.Message}");
        }
    }

    private static void RestoreAnimatorSettings()
    {
        try
        {
            var config = AppEnvironment.Config;

            if (config == null)
            {
                return;
            }

            if (_originalUseBodyFastAnimator.HasValue)
            {
                config.UseBodyFastAnimator = _originalUseBodyFastAnimator.Value;
            }

            if (_originalUseSpiritPlayer.HasValue)
            {
                config.UseSpiritPlayer = _originalUseSpiritPlayer.Value;
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogWarning($"Could not restore the animator settings: {ex.Message}");
        }
    }

    private static void ResetLayerWeights(IAnimator animator, bool oldMode)
    {
        try
        {
            var layerCount = animator.layerCount;

            if (layerCount <= 0)
            {
                return;
            }

            var weights = oldMode
                ? new[] { 0f, 1f, 0f, 0f }
                : new[]
                {
                    0f, 1f, 0f, 1f, 1f, 1f, 1f, 1f, 1f, 1f,
                    1f, 0f, 0f, 0f, 1f, 1f, 0f, 0f, 0f, 0f,
                    1f, 0f,
                };

            for (var i = 0; i < weights.Length && i < layerCount; i++)
            {
                animator.SetLayerWeight(i, weights[i]);
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogWarning($"Could not reset the body layer weights: {ex.Message}");
        }
    }

    private static bool IsLocalPlayer(Player player)
    {
        try
        {
            if (player.IsYourPlayer)
            {
                return true;
            }
        }
        catch
        {
            // Some player stubs do not have a profile yet.
        }

        try
        {
            return Singleton<GameWorld>.Instantiated && Singleton<GameWorld>.Instance.MainPlayer == player;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsBtrFallback(Player player)
    {
        try
        {
            var role = player.Profile?.Info?.Settings?.Role;

            if (role.HasValue && (int)role.Value == 46)
            {
                return true;
            }

            return (int)player.BtrState >= 2;
        }
        catch
        {
            return false;
        }
    }

    private static List<Player> GetPlayers()
    {
        var players = new List<Player>();

        try
        {
            if (Singleton<GameWorld>.Instantiated)
            {
                foreach (var player in Singleton<GameWorld>.Instance.AllAlivePlayersList)
                {
                    if (player != null)
                    {
                        players.Add(player);
                    }
                }

                return players;
            }
        }
        catch
        {
            // Fall through to the scene scan.
        }

        try
        {
            foreach (var asset in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Player>()))
            {
                if (asset != null && asset is Player player)
                {
                    players.Add(player);
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogWarning($"Could not list the players in the scene: {ex.Message}");
        }

        return players;
    }

    private static string PlayerLabel(Player player)
    {
        try
        {
            return IsLocalPlayer(player) ? "local player" : player.ProfileId;
        }
        catch
        {
            return "player";
        }
    }
}
