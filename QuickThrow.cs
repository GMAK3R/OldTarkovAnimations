using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using Il2CppInterop.Runtime;
using System;
using UnityEngine;

namespace ClassicMovement.OldAnimations;

/// <summary>
/// The 4.1 addon's quick throw. The addon itself bound it to KeyCode 103 (G), on top of the
/// backpack-aware grenade list, so the whole feature is: press G, the top priority grenade
/// (backpack included) is thrown without switching weapons.
///
/// The list patch alone does nothing unless something calls the quick throw, so the input
/// handler is what makes the feature exist at all.
/// </summary>
internal static class QuickThrow
{
    private const KeyCode ThrowKey = KeyCode.G;

    private const float WatchdogSeconds = 5f;

    private static bool _throwInProgress;
    private static bool _sawQuickThrowController;
    private static bool _usedCallbackAttached;
    private static float _watchdog;

    private static float _nextNoGrenadeLog;

    public static void Tick()
    {
        try
        {
            if (!AnimationModes.Enabled)
            {
                return;
            }

            TickThrowState();

            if (Input.GetKeyDown(ThrowKey))
            {
                TryQuickThrow();
            }
        }
        catch (Exception ex)
        {
            ModLog.Warning($"[Grenade] Quick throw input failed: {ex.Message}");
        }
    }

    /// <summary>
    /// The 4.1 routine re-equipped the last weapon when the throw finished. The throw runs
    /// through the quick grenade hands controller, so its disappearance is the end signal.
    /// </summary>
    private static void TickThrowState()
    {
        if (!_throwInProgress)
        {
            return;
        }

        if (!Singleton<GameWorld>.Instantiated)
        {
            _throwInProgress = false;
            return;
        }

        var player = Singleton<GameWorld>.Instance.MainPlayer;

        if (player == null)
        {
            _throwInProgress = false;
            return;
        }

        // The 4.1 addon restored the weapon from the throw's own used callback, at the
        // moment the grenade leaves the hand. Re-equipping after the controller is gone is
        // too late: the game is already back in empty hands and the equip gets cancelled.
        if (_usedCallbackAttached)
        {
            if (Time.realtimeSinceStartup >= _watchdog)
            {
                _throwInProgress = false;
            }

            return;
        }

        // Fallback for the case where the used callback could not be attached.
        if (player.HandsController is EFT.Player.QuickGrenadeThrowHandsController)
        {
            _sawQuickThrowController = true;
            return;
        }

        if (!_sawQuickThrowController)
        {
            if (Time.realtimeSinceStartup >= _watchdog)
            {
                _throwInProgress = false;
            }

            return;
        }

        _throwInProgress = false;
        _sawQuickThrowController = false;

        try
        {
            player.TrySetLastEquippedWeapon(true, null);
        }
        catch (Exception ex)
        {
            ModLog.Warning($"[Grenade] Could not re-equip the last weapon after the throw: {ex.Message}");
        }
    }

    private static void TryQuickThrow()
    {
        if (_throwInProgress || !Singleton<GameWorld>.Instantiated)
        {
            return;
        }

        var player = Singleton<GameWorld>.Instance.MainPlayer;

        if (player == null || !player.IsYourPlayer || player.HealthController == null || !player.HealthController.IsAlive)
        {
            return;
        }

        try
        {
            // Same guard as 4.1: do not throw while spectating another player.
            var controlled = GamePlayerOwner.MyPlayer;

            if (controlled != null && controlled != player)
            {
                return;
            }
        }
        catch
        {
            // No player owner yet.
        }

        var movementContext = player.MovementContext;

        if ((movementContext != null && movementContext.IsSprintEnabled) || (player.Physical != null && player.Physical.Sprinting))
        {
            return;
        }

        if (player.HandsController is EFT.Player.QuickGrenadeThrowHandsController)
        {
            return;
        }

        var grenade = FindGrenade(player);

        if (grenade == null)
        {
            if (ModLog.Enabled && Time.realtimeSinceStartup >= _nextNoGrenadeLog)
            {
                _nextNoGrenadeLog = Time.realtimeSinceStartup + 5f;
                ModLog.Warning("[Grenade] No grenade found in the pockets, rig, secure container or backpack.");
            }

            return;
        }

        if (IsSameItem(player.HandsController?.Item, grenade))
        {
            return;
        }

        _throwInProgress = true;
        _sawQuickThrowController = false;
        _usedCallbackAttached = false;
        _watchdog = Time.realtimeSinceStartup + WatchdogSeconds;

        try
        {
            Action<Result<IQuickGrenadeThrowController>> callback = result =>
            {
                if (!result.Succeed)
                {
                    _throwInProgress = false;
                    ModLog.Warning($"[Grenade] Quick throw failed: {result.Error}");

                    try
                    {
                        player.TrySetLastEquippedWeapon(true, null);
                    }
                    catch
                    {
                        // Nothing equipped to restore.
                    }

                    return;
                }

                AttachUsedCallback(result.Value, player);
            };

            player.Proceed(grenade, callback, true);
        }
        catch (Exception ex)
        {
            _throwInProgress = false;
            ModLog.Warning($"[Grenade] Could not quick throw: {ex.Message}");
        }
    }

    /// <summary>
    /// The 4.1 addon's SetOnUsedCallback: fires when the grenade leaves the hand, and that is
    /// where the last weapon is restored. Without it the player is left in empty hands after
    /// the throw.
    /// </summary>
    private static void AttachUsedCallback(IQuickGrenadeThrowController controller, Player player)
    {
        try
        {
            var quickThrow = controller.TryCast<EFT.Player.QuickGrenadeThrowHandsController>();

            if (quickThrow == null)
            {
                return;
            }

            Callback<IQuickUseHandsController<ThrowWeap>> used = (Action<Result<IQuickUseHandsController<ThrowWeap>>>)(_ => usedCallback());

            void usedCallback()
            {
                _throwInProgress = false;
                _usedCallbackAttached = false;

                try
                {
                    player.TrySetLastEquippedWeapon(true, null);
                }
                catch (Exception ex)
                {
                    ModLog.Warning($"[Grenade] Could not re-equip the last weapon after the throw: {ex.Message}");
                }
            }

            quickThrow.SetOnUsedCallback(used);
            _usedCallbackAttached = true;
        }
        catch (Exception ex)
        {
            ModLog.Warning($"[Grenade] Could not attach the quick throw used callback: {ex.Message}");
        }
    }

    /// <summary>
    /// The 4.1 FindGrenade: the first entry of the priority list. That list is patched by
    /// GrenadeBackpackPatch, so this includes the backpack, vest, pockets and secure container.
    /// </summary>
    private static ThrowWeap FindGrenade(Player player)
    {
        try
        {
            var grenades = InventoryExtension.GetThrowablePriorityGrenadesList(player.InventoryController);

            return grenades != null && grenades.Count > 0 ? grenades[0] : null;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsSameItem(Item left, Item right)
    {
        if (left == null || right == null)
        {
            return false;
        }

        try
        {
            return IL2CPP.Il2CppObjectBaseToPtr(left) == IL2CPP.Il2CppObjectBaseToPtr(right);
        }
        catch
        {
            return false;
        }
    }
}
