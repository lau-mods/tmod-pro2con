using System;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework;
using Terraria.GameContent.UI.Chat;
using Terraria;
using Terraria.GameInput;
using Terraria.ModLoader;
using Terraria.ID;
using MonoMod.Cil;
using Mono.Cecil.Cil;
using Terraria.UI.Gamepad;

namespace test.Controls;

[Autoload(Side = ModSide.Client)]
public sealed class ControllerSystem : ModSystem
{
    private UsbPad pad;
    private bool failed, routing, owned;
    private readonly ChordReader reader = new();
    private readonly BindingEditor editor = new();
    private uint lastButtons;
    private static bool TextEntry => Main.drawingPlayerChat || Main.editSign || Main.editChest ||
        PlayerInput.WritingText || Main.CurrentInputTextTakerOverride != null;

    public override void Load()
    {
        if (!OperatingSystem.IsMacOS()) return;
        IL_Main.DrawCursor += TintCursor;
        IL_Main.DrawPlayerChat += DrawControllerChat;
        On_PlayerInput.GamePadInput += Poll;
        On_KeyConfiguration.Processkey += Route;
    }

    private void TintCursor(ILContext il)
    {
        var cursor = new ILCursor(il);
        while (cursor.TryGotoNext(MoveType.After, i => i.MatchCall<Color>("get_White")))
        {
            cursor.EmitDelegate((Color original) => owned && PlayerInput.UsingGamepad
                ? ModContent.GetInstance<SwitchSettings>().CursorTint : original);
        }
    }

    private void DrawControllerChat(ILContext il)
    {
        var cursor = new ILCursor(il);
        if (!cursor.TryGotoNext(i => i.MatchCallvirt<IChatMonitor>("DrawChat"))) return;
        cursor.Remove();
        cursor.EmitDelegate((IChatMonitor chat, bool typing) =>
        {
            if (!owned || typing || Actions.ShowChatHistory || !Actions.HideMiniChat)
                chat.DrawChat(typing || owned && Actions.ShowChatHistory);
        });
    }

    public override void PostSetupContent()
    {
        // The adjacent MoreControl mod also translates the primary gamepad after UpdateInput.
        // Let it keep observing inputs, but skip its second copy of gameplay actions for our pad.
        if (!OperatingSystem.IsMacOS() || !ModLoader.TryGetMod("morecontrol", out var other)) return;
        var emit = other.Code.GetType("morecontrol.Common.Systems.TerrariaTriggerOutputBridge")?.GetMethod("Emit");
        if (emit == null) return;
        MonoModHooks.Modify(emit, il =>
        {
            var cursor = new ILCursor(il);
            var start = cursor.Next;
            cursor.EmitDelegate(() => owned);
            cursor.Emit(OpCodes.Brfalse, start);
            cursor.Emit(OpCodes.Ret);
        });
    }

    public override void Unload()
    {
        if (!OperatingSystem.IsMacOS()) return;
        IL_Main.DrawCursor -= TintCursor;
        IL_Main.DrawPlayerChat -= DrawControllerChat;
        On_PlayerInput.GamePadInput -= Poll;
        On_KeyConfiguration.Processkey -= Route;
        if (pad != null) Main.RunOnMainThread(pad.Dispose).GetAwaiter().GetResult();
    }

    private static Area Context()
    {
        if (Main.gameMenu || Main.ingameOptionsWindow || Main.inFancyUI) return Area.Menu;
        if (Main.mapFullscreen) return Area.Map;
        if (!Main.playerInventory && UILinkPointNavigator.Available) return Area.Menu;
        if (PlayerInput.InBuildingMode || !Main.playerInventory) return Area.World;
        if (!Main.mouseItem.IsAir) return Area.Carrying;
        return UILinkPointNavigator.CurrentPage switch
        {
            GamepadPageID.Chest when Main.LocalPlayer.chest != -1 => Area.Chest,
            GamepadPageID.NPCShop when Main.npcShop != 0 => Area.Shop,
            GamepadPageID.NPCHousing => Area.Housing,
            GamepadPageID.Armor or GamepadPageID.Equipment => Area.Equipment,
            GamepadPageID.InfoAccs => Area.Info,
            GamepadPageID.CraftSmall or GamepadPageID.CraftsBig => Area.Craft,
            GamepadPageID.Reforge => Area.Reforge,
            _ => Area.Inventory
        };
    }

    private bool Poll(On_PlayerInput.orig_GamePadInput orig)
    {
        var config = ModContent.GetInstance<SwitchSettings>();
        if (config == null) return orig();
        if (!config.Enabled) { failed = false; pad?.Dispose(); pad = null; LosePad(); return orig(); }
        if (failed) return orig();
        PadSample sample;
        bool connected;
        try
        {
            pad ??= new UsbPad(Mod);
            connected = pad.Poll(out sample, config, Main.gameMenu || Main.playerInventory && !PlayerInput.InBuildingMode || Main.ingameOptionsWindow || Main.inFancyUI);
        }
        catch (Exception e)
        {
            failed = true;
            pad?.Dispose(); pad = null;
            Mod.Logger.Error("Switch 2 USB input could not start.", e);
            LosePad();
            return orig();
        }
        if (!connected) { LosePad(); return orig(); }
        if (config.SwapShouldersAndTriggers)
        {
            sample.Buttons = Swap(sample.Buttons, 4, 5);
            sample.Buttons = Swap(sample.Buttons, 12, 13);
        }
        if (!owned) { Mod.Logger.Info("Switch 2 USB input active"); reader.Reset(sample.Buttons); owned = true; }
        lastButtons = sample.Buttons;
        bool focused = Main.instance.IsActive && !Main.SettingBlockGamepadsEntirely;
        if (!focused)
        {
            editor.Close(); reader.Reset(sample.Buttons); return false;
        }
        if (TextEntry || PlayerInput.CurrentlyRebinding)
        {
            editor.Close(); reader.Reset(sample.Buttons); return orig();
        }
        var area = Context();
        routing = true;
        try
        {
            if (editor.Visible)
            {
                if (Main.gameMenu || !editor.Update(sample.Buttons, config)) { editor.Close(); reader.Reset(sample.Buttons); }
                return false;
            }
            bool vanilla = orig();
            var actions = reader.Step(sample.Buttons, area, config, Main.LocalPlayer.chest != -1, Main.npcShop != 0,
                Main.HasSmartInteractTarget || Main.LocalPlayer.cursorItemIconEnabled, Main.netMode == NetmodeID.MultiplayerClient);
            var mode = area == Area.World ? InputMode.XBoxGamepad : InputMode.XBoxGamepadUI;
            if (actions.Count != 0) PlayerInput.CurrentInputMode = mode;
            foreach (string action in actions)
            {
                if (action == "@editor") editor.Open(sample.Buttons);
                else if (action.StartsWith('@')) Actions.Run(action, area);
                else
                {
                    if (action == "Inventory" && area == Area.Carrying && config.AutoStow) Actions.Run("@putaway", area);
                    var triggers = PlayerInput.Triggers.Current;
                    triggers.KeyStatus[action] = true;
                    triggers.LatestInputMode[action] = mode;
                    if (action is "HotbarPlus" or "HotbarMinus" or "MenuUp" or "MenuDown" or "MenuLeft" or "MenuRight")
                        triggers.UsedMovementKey = true;
                }
            }
            return vanilla || actions.Count != 0;
        }
        finally { routing = false; }
    }

    private void LosePad()
    {
        if (!owned) return;
        owned = false; lastButtons = 0; editor.Close(); reader.Reset(0);
    }

    private static uint Swap(uint bits, int a, int b)
    {
        uint difference = ((bits >> a) ^ (bits >> b)) & 1;
        return bits ^ (difference << a) ^ (difference << b);
    }

    private void Route(On_KeyConfiguration.orig_Processkey orig, KeyConfiguration self, TriggersSet set, string key, InputMode mode)
    {
        if (routing && mode is InputMode.XBoxGamepad or InputMode.XBoxGamepadUI &&
            !key.Contains("Thumbstick", StringComparison.OrdinalIgnoreCase)) return;
        orig(self, set, key, mode);
    }

    internal bool OpenEditor()
    {
        if (!owned) return false;
        editor.Open(lastButtons);
        return true;
    }

    public override void PostDrawInterface(SpriteBatch spriteBatch)
    {
        editor.Draw(spriteBatch, ModContent.GetInstance<SwitchSettings>());
    }

    public override void OnWorldUnload() { Actions.HideMiniChat = Actions.ShowChatHistory = false; editor.Close(); reader.Reset(lastButtons); }
}

public sealed class SwitchControlsCommand : ModCommand
{
    public override CommandType Type => CommandType.Chat;
    public override string Command => "switchpad";
    public override string Description => BindingEditor.Text("コントローラーの操作設定を開く", "Open the Switch controller binding editor");
    public override void Action(CommandCaller caller, string input, string[] args)
    {
        if (!ModContent.GetInstance<ControllerSystem>().OpenEditor())
            caller.Reply(BindingEditor.Text("Switch 2 Pro Controller を USB で接続し、初期化が終わってから再度お試しください。",
                "Connect the Switch 2 Pro Controller via USB and try again once it finishes initializing."));
    }
}
