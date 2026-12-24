using Comfort.Common;
using Diz.Resources;
using EFT;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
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
    private static bool _loggedVanillaFailure;
    private static float _nextForcedLocalFix;
    private static Player _verifiedLocalPlayer;
    private static Player _attemptedLocalPlayer;
    private static int _failedStateRebuilds;

    public static void SetEnabled(bool enabled, bool live)
    {
        Enabled = enabled && AnimationBundles.Loaded;

        // In co-op a remote player can use the old set while the local player does not,
        // and the old controller needs the classic animator path.
        if (Enabled || AnimationSync.FikaPresent)
        {
            ForceClassicBodyAnimator();
        }
        else
        {
            RestoreAnimatorSettings();
        }

        if (live)
        {
            ApplyToAll(force: true, refreshState: true);

            if (!Enabled)
            {
                try
                {
                    if (Singleton<GameWorld>.Instantiated)
                    {
                        var player = Singleton<GameWorld>.Instance.MainPlayer;

                        // The old set leaves the hands animator in the patrol pose. Nothing
                        // in the vanilla sprint path clears it, so the gun keeps the lowered
                        // pose until the state is reset here.
                        try
                        {
                            player?.MovementContext?.SetPatrol(false);
                        }
                        catch
                        {
                            // SetPatrol is optional on stubs.
                        }

                        // 4.1 re-created the local hands controller when switching back to
                        // vanilla, because the weapon/arms graph keeps the old state otherwise.
                        HandsReequip.Request(player);
                        ClearStaleAimingLimit(player);
                    }
                }
                catch
                {
                    // No local player in the menu.
                }
            }

            // The sprint cache belongs to the set that was just replaced; the next tick has
            // to push the current sprint/aim state into whichever graph is active now.
            WeaponPoseSync.ResetState();
        }

        if (ModLog.Enabled)
        {
            ModLog.Info($"[NostalgiaMode] {(Enabled ? "ENABLED" : "DISABLED")}{(live ? ", swapped live player controllers." : string.Empty)}");
        }
    }

    public static void CaptureVanillaController(RuntimeAnimatorController controller)
    {
        if (controller == null
            || !string.Equals(controller.name, "Player_anim_controller", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // Both controllers are called Player_anim_controller; never mistake the old one
        // for the vanilla one, or turning NostalgiaMode off would keep the old set.
        if (AnimationBundles.OldController != null
            && IL2CPP.Il2CppObjectBaseToPtr(controller) == IL2CPP.Il2CppObjectBaseToPtr(AnimationBundles.OldController))
        {
            return;
        }

        VanillaController = controller;
    }

    /// <summary>
    /// Returns the game's own player controller. Captured from the animator when possible,
    /// otherwise fetched from the game's asset system so a NostalgiaMode toggle can always
    /// switch the players back to vanilla animations.
    /// </summary>
    public static RuntimeAnimatorController GetVanillaController()
    {
        if (VanillaController != null)
        {
            return VanillaController;
        }

        try
        {
            if (!Singleton<IEasyAssets>.Instantiated)
            {
                return null;
            }

            var key = new ResourceKey
            {
                path = "assets/content/characters/controllers/player_anim_controller.bundle",
                rcid = "Player_anim_controller",
            };

            var controller = EasyAssetsExtensions.GetAsset<RuntimeAnimatorController>(Singleton<IEasyAssets>.Instance, key);

            if (controller != null)
            {
                VanillaController = controller;
                ModLog.Info("Captured the vanilla player animator controller from the game assets.");
            }

            return controller;
        }
        catch (Exception ex)
        {
            if (!_loggedVanillaFailure)
            {
                _loggedVanillaFailure = true;
                ModLog.Warning($"Could not read the vanilla animator controller from the game assets: {ex.Message}");
            }

            return null;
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

    /// <summary>
    /// Swaps the controller and makes the animator rebuild its state machine behaviours.
    /// <paramref name="refreshState"/> also rebuilds the movement-state table, which is
    /// required whenever the player already has a live MovementContext.
    /// <paramref name="fullRebind"/> runs the Unity Animator rebind; at creation the
    /// animator is built from scratch anyway and rebinding it there is harmful.
    /// </summary>
    public static void Apply(Player player, bool force = false, bool refreshState = false, bool fullRebind = true)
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

            if (useOld)
            {
                ForceClassicBodyAnimator();
            }

            var desired = useOld ? AnimationBundles.OldController : GetVanillaController();

            if (desired == null)
            {
                return;
            }

            var changed = animator.runtimeAnimatorController != desired;

            if (!changed && !force)
            {
                return;
            }

            animator.runtimeAnimatorController = desired;

            RebindAnimator(animator, fullRebind);

            if (fullRebind)
            {
                ResetPlayerAnimatorCaches(player);
                EnsureBaseLayerWeight(animator);
            }

            if (refreshState && IsLocalPlayer(player))
            {
                RebuildMovementStates(player);
                WeaponGraphRefresh.Refresh(player);
                ClearStaleAimingLimit(player);
            }

            if (ModLog.Enabled)
            {
                ModLog.Info(
                    $"[NostalgiaMode] {PlayerLabel(player)} now uses the {(useOld ? "old" : "vanilla")} controller ({animator.layerCount} layers).");
            }
        }
        catch (Exception ex)
        {
            ModLog.Warning($"Could not apply the animation controller: {ex.Message}");
        }
    }

    public static void ApplyToAll(bool force, bool refreshState = false, bool fullRebind = true)
    {
        foreach (var player in GetPlayers())
        {
            Apply(player, force, refreshState && IsLocalPlayer(player), fullRebind);
        }
    }

    /// <summary>
    /// Keeps the local player on the old controller and makes sure its movement states were
    /// built from that controller. A controller the states were not built from leaves the
    /// player unable to move, which is why this is checked once per spawn and after any
    /// detected controller change.
    /// </summary>
    public static void EnsureLocalPlayerController()
    {
        if (!Enabled || Time.realtimeSinceStartup < _nextForcedLocalFix)
        {
            return;
        }

        try
        {
            if (!Singleton<GameWorld>.Instantiated)
            {
                _verifiedLocalPlayer = null;
                return;
            }

            var player = Singleton<GameWorld>.Instance.MainPlayer;

            if (player == null || !ShouldUseOld(player))
            {
                return;
            }

            var animator = player.BodyAnimatorCommon;

            if (animator == null)
            {
                return;
            }

            if (!ReferenceEquals(player, _attemptedLocalPlayer))
            {
                _attemptedLocalPlayer = player;
                _failedStateRebuilds = 0;
            }

            var needsController = animator.runtimeAnimatorController != AnimationBundles.OldController;

            if (!needsController && ReferenceEquals(player, _verifiedLocalPlayer))
            {
                return;
            }

            if (needsController)
            {
                _nextForcedLocalFix = Time.realtimeSinceStartup + 5f;

                ModLog.Warning(
                    "[NostalgiaMode] The local player is not using the old animation controller; re-applying it.");

                Apply(player, force: true);
            }

            // The controller can be right while the movement states still point at the
            // vanilla controller's behaviours, which is the case that used to leave the
            // player stuck in place. Rebuild once the MovementContext is initialized.
            if (RebuildMovementStates(player))
            {
                _verifiedLocalPlayer = player;
                _failedStateRebuilds = 0;
                WeaponGraphRefresh.Refresh(player);
            }
            else if (++_failedStateRebuilds >= 5)
            {
                _verifiedLocalPlayer = player;

                ModLog.Error(
                    "[NostalgiaMode] Could not rebuild the movement states from the old animator. The animation bundle may not "
                    + "load correctly on this Unity version; rebuild it with Unity 6000.5.7f1. Reverting to vanilla animations "
                    + "so the player can move.");

                RevertLocalPlayerToVanilla(player);
            }
            else
            {
                _nextForcedLocalFix = Time.realtimeSinceStartup + 2f;
            }
        }
        catch (Exception ex)
        {
            ModLog.Warning($"Could not verify the local player's animation controller: {ex.Message}");
        }
    }

    private static void RevertLocalPlayerToVanilla(Player player)
    {
        try
        {
            var animator = player.BodyAnimatorCommon;
            var vanilla = GetVanillaController();

            if (animator == null || vanilla == null)
            {
                return;
            }

            animator.runtimeAnimatorController = vanilla;
            RebindAnimator(animator, fullRebind: true);
            ResetPlayerAnimatorCaches(player);
            EnsureBaseLayerWeight(animator);
            RebuildMovementStates(player);
            WeaponGraphRefresh.Refresh(player);
        }
        catch (Exception ex)
        {
            ModLog.Warning($"Could not revert to the vanilla animator: {ex.Message}");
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
                ModLog.Info("Disabled UseBodyFastAnimator so the body controller can be swapped at runtime.");
            }

            if (config.UseSpiritPlayer)
            {
                config.UseSpiritPlayer = false;
                ModLog.Info("Disabled UseSpiritPlayer because the old animation set does not support the spirit player.");
            }
        }
        catch (Exception ex)
        {
            ModLog.Warning($"Could not adjust the animator settings: {ex.Message}");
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
            ModLog.Warning($"Could not restore the animator settings: {ex.Message}");
        }
    }

    /// <summary>
    /// A runtime controller swap does not re-bind the Unity Animator or refresh the wrapper's
    /// cached state machine behaviours, so the movement state table would keep pointing at the
    /// old controller's PlayerStateContainers. This does the 4.1 addon's rebind sequence and
    /// then re-reads the caches from the animator.
    /// </summary>
    private static void RebindAnimator(IAnimator animator, bool fullRebind)
    {
        try
        {
            if (animator is not AnimationSystem.UnityAnimatorWrapper wrapper)
            {
                if (fullRebind)
                {
                    animator.RebindBones();
                    animator.Reset();
                    animator.speed = 1f;
                }

                return;
            }

            var unityAnimator = wrapper.Animator;

            if (unityAnimator == null)
            {
                return;
            }

            if (fullRebind)
            {
                var wasEnabled = unityAnimator.enabled;
                var controller = unityAnimator.runtimeAnimatorController;
                var keepStateOnDisable = unityAnimator.keepAnimatorControllerStateOnDisable;

                unityAnimator.enabled = false;
                unityAnimator.keepAnimatorControllerStateOnDisable = false;

                try
                {
                    unityAnimator.runtimeAnimatorController = null;
                    unityAnimator.Rebind();
                }
                catch
                {
                    // Some animator states cannot be detached; the second rebind below still runs.
                }

                unityAnimator.runtimeAnimatorController = controller;
                unityAnimator.Rebind();

                unityAnimator.keepAnimatorControllerStateOnDisable = keepStateOnDisable;
                unityAnimator.enabled = wasEnabled;
            }

            // Re-read the parameters and state machine behaviours from the new controller.
            wrapper.SetAnimator(unityAnimator);

            // SetAnimator refreshes the wrapper's caches, but assigning the behaviours
            // explicitly keeps the movement state table tied to the controller that is
            // actually on the animator.
            var behaviours = unityAnimator.GetBehaviours<StateMachineBehaviour>();
            var behaviourArray = behaviours?.TryCast<Il2CppReferenceArray<StateMachineBehaviour>>();

            if (behaviourArray != null)
            {
                wrapper._allStateMachineBehaviours = behaviourArray;
            }

            if (fullRebind)
            {
                animator.Reset();
                animator.speed = 1f;
            }
            else
            {
                animator.speed = 1f;
            }
        }
        catch (Exception ex)
        {
            ModLog.Warning($"Could not rebind the body animator: {ex.Message}");
        }
    }

    private static void ResetPlayerAnimatorCaches(Player player)
    {
        try
        {
            var playerAnimator = player.MovementContext?.PlayerAnimator;

            if (playerAnimator == null)
            {
                return;
            }

            playerAnimator._cachedSidebackSpeed = float.MinValue;
            playerAnimator._cachedSidestepFloat = float.MinValue;
            playerAnimator._cachedPoseLevel = float.MinValue;
            playerAnimator._cachedHandsToBodyAngle = float.MinValue;
            playerAnimator._cachedaimAngle = float.MinValue;
            playerAnimator._cachedMovemenDirection = Vector2.zero;
            playerAnimator._cachedDirection = default;
            playerAnimator._cachedCharaterMovementSpeed = float.MinValue;
            playerAnimator._cachedCharacterSprintSpeed = float.MinValue;
            playerAnimator._cachedTilt = float.MinValue;
            playerAnimator._cachedBlindFireFloat = float.MinValue;
            playerAnimator._cachedStep = int.MinValue;
        }
        catch (Exception ex)
        {
            ModLog.Warning($"Could not reset the PlayerAnimator caches: {ex.Message}");
        }
    }

    /// <summary>
    /// The 4.1 addon's RefreshLocalMovementState: drop the movement states that were built
    /// from the previous controller and build them again from the current animator.
    /// </summary>
    private static bool RebuildMovementStates(Player player)
    {
        try
        {
            var movementContext = player.MovementContext;

            if (movementContext == null
                || movementContext.OverridenState != null
                || movementContext.InMountState
                || movementContext.IsStationaryWeaponInHands)
            {
                return false;
            }

            // Not initialized yet: the game will build the states from the current
            // animator itself, which is now the old controller.
            if (movementContext.States == null || movementContext.States.Count == 0)
            {
                return false;
            }

            var animator = player.BodyAnimatorCommon;

            if (animator == null)
            {
                return false;
            }

            var behaviours = animator.GetBehaviours<IPlayerStateContainerBehaviour>();

            if (behaviours == null || behaviours.Length == 0)
            {
                return false;
            }

            var stateBehaviours = behaviours.TryCast<Il2CppReferenceArray<IPlayerStateContainerBehaviour>>();

            if (stateBehaviours == null)
            {
                return false;
            }

            movementContext.EnableSprint(false);

            try
            {
                movementContext.CurrentState?.Exit(false);
            }
            catch (Exception ex)
            {
                ModLog.Warning($"Could not exit the previous movement state: {ex.Message}");
            }

            movementContext.PreviousState = null;
            movementContext.States.Clear();
            movementContext.InitMovementStates(stateBehaviours);
            movementContext.CreateStatesHashTable(stateBehaviours);

            BaseMovementState state = null;

            if (movementContext.IsInPronePose)
            {
                movementContext.States.TryGetValue(EPlayerState.ProneIdle, out state);
            }

            if (state == null)
            {
                movementContext.States.TryGetValue(EPlayerState.Idle, out state);
            }

            if (state != null)
            {
                movementContext.CurrentState = state;
                state.Enter(false);

                try
                {
                    movementContext.CanUseProp.Value = state.CanInteract;
                }
                catch
                {
                    // Cosmetic: only drives the interaction prompt.
                }
            }

            movementContext.SetPoseLevel(movementContext.PoseLevel, true);
            movementContext.SetTilt(0f, true);
            movementContext.PlayerAnimatorEnableProne(movementContext.IsInPronePose);
            movementContext.UpdateCharacterControllerSpeedLimit();

            if (ModLog.Enabled)
            {
                ModLog.Info($"Rebuilt the movement states for the old animation controller ({behaviours.Length} behaviours).");
            }

            return true;
        }
        catch (Exception ex)
        {
            ModLog.Warning($"Could not rebuild the movement states: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// The Base Layer is layer 0 in both controllers and its serialized default weight is 0;
    /// the game raises it to 1 while it initializes the player. Never write the controller
    /// defaults back: doing that mutes the base layer and freezes the character in place.
    /// After a runtime swap Unity has already reset the weights, so raise the base layer
    /// again and leave every other layer to the game.
    /// </summary>
    private static void EnsureBaseLayerWeight(IAnimator animator)
    {
        try
        {
            if (animator.layerCount > 0)
            {
                animator.SetLayerWeight(0, 1f);
            }
        }
        catch (Exception ex)
        {
            ModLog.Warning($"Could not restore the base layer weight: {ex.Message}");
        }
    }

    /// <summary>
    /// The 4.1 addon's ClearStaleAimingSlowdown: the aiming speed limit can survive the
    /// swap and keeps the character slow while the weapon is down. It only gets cleared
    /// when the player is really not aiming.
    /// </summary>
    internal static void ClearStaleAimingLimit(Player player)
    {
        try
        {
            var movementContext = player?.MovementContext;
            var limits = movementContext?._speedLimits;

            if (limits == null || !limits.ContainsKey(Player.ESpeedLimit.Aiming) || IsAiming(player))
            {
                return;
            }

            movementContext.RemoveStateSpeedLimit(Player.ESpeedLimit.Aiming);
            ModLog.Info("[Aim] Cleared the stale aiming speed limit.");
        }
        catch (Exception ex)
        {
            ModLog.Warning($"Could not clear the aiming speed limit: {ex.Message}");
        }
    }

    private static bool IsAiming(Player player)
    {
        try
        {
            var hands = player.HandsController;

            if (hands != null && hands.IsAiming)
            {
                return true;
            }

            var weaponAnimation = player.ProceduralWeaponAnimation;

            return weaponAnimation != null && weaponAnimation.IsAiming;
        }
        catch
        {
            return false;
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
            ModLog.Warning($"Could not list the players in the scene: {ex.Message}");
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
