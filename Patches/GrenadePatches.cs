using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace ClassicMovement.OldAnimations.Patches;

/// <summary>
/// The 4.1 addon's grenade changes: the quick-throw list also reads grenades from the
/// backpack, and the flashbang throw position is shifted. Off = vanilla handlers.
/// </summary>
public class GrenadeBackpackPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(
            typeof(InventoryExtension),
            nameof(InventoryExtension.GetThrowablePriorityGrenadesList),
            [typeof(InventoryController)]);
    }

    [PatchPrefix]
    private static bool Prefix(InventoryController inventoryController, ref Il2CppSystem.Collections.Generic.List<ThrowWeap> __result)
    {
        if (!AnimationModes.Enabled)
        {
            return true;
        }

        try
        {
            var equipment = inventoryController.Inventory.Equipment;
            var containers = new List<CompoundItem>();

            AddSlot(containers, equipment, EquipmentSlot.Backpack);
            AddSlot(containers, equipment, EquipmentSlot.SecuredContainer);
            AddSlot(containers, equipment, EquipmentSlot.TacticalVest);
            AddSlot(containers, equipment, EquipmentSlot.Pockets);

            var grenades = new List<ThrowWeap>();

            foreach (var container in containers)
            {
                foreach (var item in ItemExtensions.GetAllItems(container))
                {
                    if (item is ThrowWeap grenade && inventoryController.Examined(grenade))
                    {
                        grenades.Add(grenade);
                    }
                }
            }

            grenades.Sort((a, b) => ((int)a.ThrowType).CompareTo((int)b.ThrowType));

            var result = new Il2CppSystem.Collections.Generic.List<ThrowWeap>();

            foreach (var grenade in grenades)
            {
                result.Add(grenade);
            }

            __result = result;

            return false;
        }
        catch (Exception ex)
        {
            ModLog.Warning($"Grenade backpack patch failed: {ex.Message}");
            return true;
        }
    }

    private static void AddSlot(List<CompoundItem> containers, InventoryEquipment equipment, EquipmentSlot slotName)
    {
        var slot = equipment.GetSlot(slotName);

        if (slot?.ContainedItem is CompoundItem compound)
        {
            containers.Add(compound);
        }
    }
}

/// <summary>
/// The 4.1 flashbang throw offset for the quick throw controller.
/// </summary>
public class GrenadeFlashbangPositionPatch : ModulePatch
{
    private const string FlashbangId = "619256e5f8af2c1a4e1f5d92";

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(
            typeof(EFT.Player.BaseGrenadeHandsController),
            nameof(EFT.Player.BaseGrenadeHandsController.FindThrowPosition));
    }

    [PatchPostfix]
    private static void Postfix(EFT.Player.BaseGrenadeHandsController __instance, ref Vector3 __result)
    {
        if (!AnimationModes.Enabled || __instance is not EFT.Player.QuickGrenadeThrowHandsController)
        {
            return;
        }

        try
        {
            var player = __instance._player;
            var item = __instance.Item;

            if (player == null || !player.IsYourPlayer || item == null || item.StringTemplateId != FlashbangId)
            {
                return;
            }

            __result += player.Transform.up * 1.2f;
            __result += player.Transform.forward * 0.2f;
        }
        catch (Exception ex)
        {
            ModLog.Warning($"Grenade flashbang patch failed: {ex.Message}");
        }
    }
}
