using Comfort.Common;
using EFT;
using System;
using UnityEngine;

namespace ClassicMovement.OldAnimations;

/// <summary>
/// The 4.1 addon's ReequipHandsControllerRoutine: when the local player is switched back
/// to the vanilla body controller, the hands/weapon graph keeps the old state until the
/// hands controller is re-created. This re-creates empty hands and re-equips the weapon.
/// </summary>
internal static class HandsReequip
{
    private static Player _pendingPlayer;
    private static float _dueTime;
    private static float _nextLog;

    public static void Request(Player player)
    {
        if (player == null)
        {
            return;
        }

        _pendingPlayer = player;
        _dueTime = Time.realtimeSinceStartup + 0.25f;
    }

    public static void Tick()
    {
        if (_pendingPlayer == null || Time.realtimeSinceStartup < _dueTime)
        {
            return;
        }

        var player = _pendingPlayer;
        _pendingPlayer = null;

        try
        {
            if (!Singleton<GameWorld>.Instantiated || player.IsYourPlayer == false)
            {
                return;
            }

            var previous = player.HandsController;
            var empty = EFT.Player.EmptyHandsController.CreateController<EFT.Player.EmptyHandsController>(player);

            if (empty == null)
            {
                return;
            }

            player.SpawnController(empty, null);

            try
            {
                previous?.Destroy();
            }
            catch
            {
                // The game may already have released it.
            }

            if (previous != null)
            {
                UnityEngine.Object.Destroy(previous);
            }

            try
            {
                player.TrySetLastEquippedWeapon(true, null);
            }
            catch
            {
                // Nothing equipped to restore.
            }

            try
            {
                player.SetInventoryOpened(false);
            }
            catch
            {
                // Inventory is optional here.
            }

            WeaponGraphRefresh.Refresh(player);

            if (ModLog.Enabled && Time.realtimeSinceStartup >= _nextLog)
            {
                _nextLog = Time.realtimeSinceStartup + 1f;
                ModLog.Info("[NostalgiaMode] Re-created the hands controller after the toggle.");
            }
        }
        catch (Exception ex)
        {
            ModLog.Warning($"Could not re-create the hands controller after the toggle: {ex.Message}");
        }
    }
}
