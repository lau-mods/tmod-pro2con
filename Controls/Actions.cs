using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent.UI.States;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.UI;
using Terraria.ModLoader;
using Terraria.GameContent.Creative;
using Terraria.Social;
using System;
using Terraria.UI.Gamepad;

namespace test.Controls;

internal static class Actions
{
    internal static bool ShowChatHistory, HideMiniChat;

    private static int selectedBuff;

    public static void Run(string command, Area area)
    {
        var player = Main.LocalPlayer;
        int slot = UILinkPointNavigator.Pages.TryGetValue(UILinkPointNavigator.CurrentPage, out var page) ? page.CurrentPoint : -1;
        bool inBag = area == Area.Inventory && slot is >= 0 and < 58;
        bool chest = player.chest != -1;
        switch (command)
        {
            case "@building":
                if (PlayerInput.InBuildingMode) PlayerInput.ExitBuildingMode();
                else if (!Main.mouseItem.IsAir || inBag && !player.inventory[slot].IsAir) PlayerInput.EnterBuildingMode();
                else player.ToggleInv();
                break;
            case "@share": SharedEquipment.Toggle(player, slot); break;
            case "@dash" when player.dashType > 0 && player.dashDelay == 0:
                bool left = player.direction < 0;
                player.dashTime = left ? -15 : 15;
                if (left) player.releaseLeft = true;
                else player.releaseRight = true;
                PlayerInput.Triggers.Current.KeyStatus[left ? "Left" : "Right"] = true;
                break;
            case "@pause": IngameOptions.Open(); break;
            case "@housing":
                // The gamepad navigator places its cursor on the housing slot. Query the room occupied by the player.
                if (WorldGen.MoveTownNPC((int)(player.Center.X / 16), (int)(player.Center.Y / 16), -1))
                    Main.NewText(Lang.inter[39].Value, 255, 240, 20);
                break;
            case "@research" when inBag && player.difficulty == PlayerDifficultyID.Creative && !player.inventory[slot].favorited && !player.inventory[slot].IsAir:
                CreativeUI.SacrificeItem(ref player.inventory[slot], out _, false);
                break;
            case "@team" when Main.netMode == NetmodeID.MultiplayerClient && Main.teamCooldown == 0 && player.TeamChangeAllowed():
                Main.teamCooldown = Main.teamCooldownLen;
                player.team = (player.team + 1) % 6;
                NetMessage.SendData(MessageID.PlayerTeam, number: Main.myPlayer);
                break;
            case "@pvp" when Main.netMode == NetmodeID.MultiplayerClient && Main.teamCooldown == 0:
                Main.teamCooldown = Main.teamCooldownLen;
                player.hostile = !player.hostile;
                NetMessage.SendData(MessageID.TogglePVP, number: Main.myPlayer);
                break;
            case "@invite" when SocialAPI.Network?.CanInvite() == true:
                SocialAPI.Network.OpenInviteInterface();
                break;
            case "@previousbuff":
            case "@nextbuff":
            case "@removebuff":
                int count = Array.FindIndex(player.buffType, type => type == 0);
                if (count < 0) count = player.buffType.Length;
                if (count == 0) break;
                if (command == "@removebuff")
                {
                    int buffIndex = Math.Clamp(selectedBuff, 0, count - 1), type = player.buffType[buffIndex];
                    if (BuffLoader.RightClick(type, buffIndex)) Main.TryRemovingBuff(buffIndex, type);
                }
                else
                {
                    selectedBuff = (Math.Clamp(selectedBuff, 0, count - 1) + (command == "@nextbuff" ? 1 : count - 1)) % count;
                    Main.NewText(Lang.GetBuffName(player.buffType[selectedBuff]));
                }
                break;
            case "@loadout": player.TrySwitchingLoadout((player.CurrentLoadoutIndex + 1) % 3); break;
            case "@armor": player.KeyDoubleTap(Main.ReversedUpDownArmorSetBonuses ? 1 : 0); break;
            case "@chat": if (Main.netMode == NetmodeID.MultiplayerClient) Main.OpenPlayerChat(); break;
            case "@history": ShowChatHistory = !ShowChatHistory; break;
            case "@minichat": HideMiniChat = !HideMiniChat; break;
            case "@equipuse" when inBag && !player.inventory[slot].IsAir:
                var ui = PlayerInput.Triggers.Current;
                string trigger = player.inventory[slot].CanBeQuickUsed ? "QuickMount" : "Grapple";
                ui.KeyStatus[trigger] = true;
                ui.LatestInputMode[trigger] = InputMode.XBoxGamepadUI;
                break;
            case "@emote": IngameFancyUI.OpenUIState(new UIEmotesMenu()); break;
            case "@mapreset": Main.mapMinimapScale = Main.mapMinimapDefaultScale; break;
            case "@sort": ItemSorting.SortInventory(); break;
            case "@chestsort" when chest: ItemSorting.SortChest(); break;
            case "@takeall" when chest: ChestUI.LootAll(); break;
            case "@depositall" when chest: ChestUI.DepositAll(ContainerTransferContext.FromUnknown(player)); break;
            case "@restock" when chest: ChestUI.Restock(); break;
            case "@stack" when chest: ChestUI.QuickStack(ContainerTransferContext.FromUnknown(player), false); break;
            case "@rename" when player.chest >= 0: ChestUI.RenameChest(); break;
            case "@deposit" when chest && inBag && !player.inventory[slot].favorited:
                if (ChestUI.TryPlacingInChest(player.inventory[slot], false, ItemSlot.Context.InventoryItem)) Recipe.FindRecipes();
                break;
            case "@transfer" when chest && slot is >= 400 and < 440:
                ChestUI.GetContainerUsageInfo(out bool sync, out Item[] items);
                int index = slot - 400;
                if (items == null || index >= items.Length || items[index].IsAir) break;
                items[index] = player.GetItem(Main.myPlayer, items[index], GetItemSettings.LootAllSettings);
                if (sync && Main.netMode == NetmodeID.MultiplayerClient)
                    NetMessage.SendData(MessageID.SyncChestItem, number: player.chest, number2: index);
                Recipe.FindRecipes();
                break;
            case "@sell" when inBag && Main.npcShop != 0 && !player.inventory[slot].favorited:
                ItemSlot.SellOrTrash(player.inventory, ItemSlot.Context.InventoryItem, slot);
                break;
            case "@putaway": Main.mouseItem = player.GetItem(Main.myPlayer, Main.mouseItem, GetItemSettings.InventoryUIToInventorySettings); break;
            case "@trash" when !Main.mouseItem.favorited:
                (player.trashItem, Main.mouseItem) = (Main.mouseItem, player.trashItem);
                break;
            case "@drop" when !Main.mouseItem.favorited:
                player.TryDroppingSingleItem(player.GetSource_DropAsItem(), Main.mouseItem);
                break;
        }
    }
}
