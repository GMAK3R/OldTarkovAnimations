using Comfort.Common;
using EFT;
using System;
using UnityEngine;

namespace ClassicMovement.OldAnimations;

/// <summary>
/// The 4.1 addon's ReequipHandsControllerRoutine: when the local player is switched back
/// to the vanilla body controller, the hands/weapon graph keeps the old state until the
/// hands controller is re-created. This re-creates empty hands, re-equips the weapon, and
/// then — like the 4.1 routine did — waits for the new firearm controller before pushing
/// the weapon parameters again. Refreshing before the weapon is back leaves the graph on
/// the "no weapon" state, which is what made the gun animate oddly in vanilla mode.
/// </summary>
internal static class HandsReequip
{
    private const float ReequipDelay = 0.25f;
    private const float FirearmTimeout = 3f;

    private static Player _pendingPlayer;
    private static float _dueTime;

    private static Player _awaitingFirearm;
    private static float _firearmDeadline;

    private static float _nextLog;

    public static void Request(Player player)
    {
        if (player == null)
        {
            return;
        }

        _pendingPlayer = player;
        _dueTime = Time.realtimeSinceStartup + ReequipDelay;
    }

    public static void Tick()
    {
        var now = Time.realtimeSinceStartup;

        if (_awaitingFirearm != null)
        {
            TickAwaitingFirearm(now);
        }

        if (_pendingPlayer == null || now < _dueTime)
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

            AnimationModes.ClearStaleAimingLimit(player);

            // The weapon comes back through an equip operation, so the firearm controller
            // does not exist yet. Wait for it before touching the weapon graph.
            _awaitingFirearm = player;
            _firearmDeadline = now + FirearmTimeout;

            if (ModLog.Enabled && now >= _nextLog)
            {
                _nextLog = now + 1f;
                ModLog.Info("[NostalgiaMode] Re-created the hands controller after the toggle.");
            }
        }
        catch (Exception ex)
        {
            ModLog.Warning($"Could not re-create the hands controller after the toggle: {ex.Message}");
        }
    }

    private static void TickAwaitingFirearm(float now)
    {
        var player = _awaitingFirearm;

        if (player == null || player.IsYourPlayer == false)
        {
            _awaitingFirearm = null;
            return;
        }

        EFT.Player.FirearmController firearm;

        try
        {
            firearm = player.HandsController as EFT.Player.FirearmController;
        }
        catch
        {
            _awaitingFirearm = null;
            return;
        }

        if (firearm == null)
        {
            if (now >= _firearmDeadline)
            {
                _awaitingFirearm = null;
                ModLog.Warning("[NostalgiaMode] The weapon was not re-equipped within the timeout; skipped the weapon graph refresh.");
            }

            return;
        }

        _awaitingFirearm = null;

        try
        {
            AttachFirearmAnimationData(player, firearm);
            WeaponGraphRefresh.Refresh(player);
            AnimationModes.ClearStaleAimingLimit(player);

            if (ModLog.Enabled)
            {
                ModLog.Info("[NostalgiaMode] Re-attached the firearm animation data and refreshed the weapon graph.");
            }
        }
        catch (Exception ex)
        {
            ModLog.Warning($"Could not refresh the weapon graph after re-equipping: {ex.Message}");
        }
    }

    /// <summary>
    /// The 4.1 AttachFirearmAnimationData: the procedural weapon animation keeps a
    /// representer for the weapon it was built from. After the hands controller is
    /// re-created it still points at the destroyed one, which makes the hold/sprint poses
    /// behave oddly until it is repointed at the new firearm controller.
    /// </summary>
    private static void AttachFirearmAnimationData(Player player, EFT.Player.FirearmController firearm)
    {
        var weaponAnimation = player.ProceduralWeaponAnimation;

        if (weaponAnimation == null || firearm == null)
        {
            return;
        }

        var representer = firearm.TryCast<IFirearmAnimationDataRepresenter>();

        if (representer != null)
        {
            weaponAnimation._firearmAnimationData = representer;
        }
    }
}
