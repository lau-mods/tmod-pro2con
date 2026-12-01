using Terraria.UI.Gamepad;
using System;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace test.Controls;

// Store the sharing flag on the selected item. The ordinary player save owns the item itself.
public sealed class SharedEquipment : GlobalItem
{
    public override bool InstancePerEntity => true;
    public override bool AppliesToEntity(Item entity, bool lateInstantiation) =>
        lateInstantiation && (entity.accessory || entity.headSlot >= 0 || entity.bodySlot >= 0 || entity.legSlot >= 0 || entity.dye > 0);

    internal bool Shared;
    public override void SaveData(Item item, TagCompound tag)
    {
        if (Shared) tag["shared"] = true;
    }
    public override void LoadData(Item item, TagCompound tag) => Shared = tag.GetBool("shared");

    internal static void Toggle(Player player, int point)
    {
        if (Main.netMode != NetmodeID.SinglePlayer)
        {
            Main.NewText("Loadout sharing is available in single player.");
            return;
        }
        bool dye = point is >= GamepadPointID.DyeArmor0 and <= GamepadPointID.DyeArmor9;
        int slot = dye ? point - GamepadPointID.DyeArmor0 : point - GamepadPointID.Armor0;
        var equipped = dye ? player.dye : player.armor;
        if ((uint)slot >= equipped.Length || equipped[slot].IsAir || !equipped[slot].TryGetGlobalItem<SharedEquipment>(out var mark)) return;
        if (!mark.Shared)
        {
            foreach (var loadout in player.Loadouts)
            {
                var items = dye ? loadout.Dye : loadout.Armor;
                if (items[slot].TryGetGlobalItem<SharedEquipment>(out var previous)) previous.Shared = false;
            }
        }
        mark.Shared = !mark.Shared;
        Main.NewText($"{equipped[slot].Name}  /  {(mark.Shared ? "Shared across loadouts" : "Current loadout only")}");
    }
}

public sealed class SwitchLoadoutPlayer : ModPlayer
{
    public override void OnEquipmentLoadoutSwitched(int oldLoadoutIndex, int loadoutIndex)
    {
        if (!OperatingSystem.IsMacOS() || Main.netMode != NetmodeID.SinglePlayer || Player.whoAmI != Main.myPlayer ||
            !ModContent.GetInstance<SwitchSettings>().Enabled) return;

        // Vanilla has finished both swaps. An occupied destination always keeps its own equipment.
        foreach (var stored in Player.Loadouts)
        {
            FillEmptySlots(Player.armor, stored.Armor);
            FillEmptySlots(Player.dye, stored.Dye);
        }
    }

    private static void FillEmptySlots(Item[] equipped, Item[] stored)
    {
        for (int i = 0; i < equipped.Length; i++)
        {
            if (equipped[i].IsAir && !stored[i].IsAir && stored[i].TryGetGlobalItem<SharedEquipment>(out var mark) && mark.Shared)
                (equipped[i], stored[i]) = (stored[i], equipped[i]);
        }
    }
}
