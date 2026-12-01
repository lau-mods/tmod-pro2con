using System;
using System.Collections.Generic;
using System.ComponentModel;
using Microsoft.Xna.Framework;
using Terraria.ModLoader.Config;

namespace test.Controls;

// Values 1..21 follow the USB report bit order (value minus one).
public enum PadButton { None, B, A, Y, X, R, ZR, Plus, RightStick, Down, Right, Left, Up, L, ZL, Minus, LeftStick, Home, Capture, GR, GL, C }
public enum InputStick { Left, Right, Disabled }

public sealed class Assignment
{
    public PadButton Modifier;
    public PadButton Button;
    public override string ToString() => Button == PadButton.None ? "—" : Modifier == PadButton.None ? Button.ToString() : $"{Modifier} + {Button}";
}

public sealed class SwitchSettings : ModConfig
{
    public override ConfigScope Mode => ConfigScope.ClientSide;
    [Header("Controller")]
    [DefaultValue(true)] public bool Enabled = true;
    [DefaultValue(false)] public bool SwapShouldersAndTriggers;
    [DefaultValue(true)] public bool AutoStow = true;

    [Header("Sticks")]
    [DefaultValue(InputStick.Left)] public InputStick MovementStick = InputStick.Left;
    [DefaultValue(InputStick.Disabled)] public InputStick SecondaryMovementStick = InputStick.Disabled;
    [DefaultValue(InputStick.Right)] public InputStick AimStick = InputStick.Right;
    [DefaultValue(InputStick.Disabled)] public InputStick SecondaryAimStick = InputStick.Disabled;
    [DefaultValue(InputStick.Left)] public InputStick NavigationStick = InputStick.Left;
    [DefaultValue(InputStick.Disabled)] public InputStick SecondaryNavigationStick = InputStick.Disabled;
    [DefaultValue(true)] public bool InvertUsbVerticalAxis = true;
    [SliderColor(255, 217, 119), Range(0, 60), DefaultValue(12)] public int StickDeadZonePercent = 12;
    public Color CursorTint = Color.White;

    [Header("Bindings")]
    public Dictionary<string, Assignment> Overrides = new();

    public override void OnChanged() => Overrides ??= new();
}

internal enum Area { World, Map, Menu, Inventory, Chest, Shop, Craft, Equipment, Carrying, Housing, Reforge, Info }
internal enum Layer { World, WorldOrMap, Menu, Interface, Inventory, Chest, Shop, Craft, Equipment, Carrying, Housing, Reforge, Info, All }
internal sealed record Rule(string Name, string Label, Layer Layer, string Output, PadButton Key, PadButton Mod, bool Continuous)
{
    public readonly Assignment Default = new() { Button = Key, Modifier = Mod };
    public readonly string EnglishLabel = System.Text.RegularExpressions.Regex.Replace(Name, @"(?<=[a-z])(?=[A-Z0-9])", " ");

    public int Priority(Area area) => Layer switch
    {
        Layer.All => 1,
        Layer.WorldOrMap when area is Area.World or Area.Map => 2,
        Layer.Interface when area is not (Area.World or Area.Map or Area.Menu) => 2,
        Layer.Menu when area == Area.Menu => 3,
        Layer.World when area == Area.World => 3,
        Layer.Inventory when area == Area.Inventory => 3,
        Layer.Chest when area == Area.Chest => 3,
        Layer.Shop when area == Area.Shop => 3,
        Layer.Craft when area == Area.Craft => 3,
        Layer.Equipment when area == Area.Equipment => 3,
        Layer.Info when area == Area.Info => 3,
        Layer.Reforge when area == Area.Reforge => 3,
        Layer.Housing when area == Area.Housing => 4,
        Layer.Carrying when area == Area.Carrying => 4,
        _ => 0
    };
}

internal static class Profile
{
    public static readonly List<Rule> Rules = new();
    static Profile()
    {
        Layer layer = Layer.World;
        void Add(string id, string label, string output, PadButton key = PadButton.None, PadButton mod = PadButton.None, bool hold = false)
            => Rules.Add(new(id, label, layer, output, key, mod, hold));
        Add("Jump", "ジャンプ", "Jump", PadButton.A, hold: true);
        Add("Interact", "使う", "MouseRight", PadButton.Y, hold: true);
        Add("Attack", "アイテムを使う", "MouseLeft", PadButton.ZR, hold: true);
        Add("AltAttack", "アイテムを使用する（サブ）", "MouseLeft", PadButton.Y, hold: true);
        Add("Previous", "前のホットバー", "HotbarMinus", PadButton.L);
        Add("Next", "次のホットバー", "HotbarPlus", PadButton.R);
        Add("Hook", "フック", "Grapple", PadButton.ZL, hold: true);
        Add("Mount", "クイックマウント", "QuickMount", PadButton.Left);
        Add("Lock", "ロックオン", "LockOn", PadButton.B);
        Add("Heal", "クイック回復", "QuickHeal", PadButton.A, PadButton.R);
        Add("Mana", "クイックマナ", "QuickMana", PadButton.Y, PadButton.R);
        Add("Buff", "クイックバフ", "QuickBuff", PadButton.B, PadButton.R);
        Add("Cursor", "スマートカーソル", "SmartCursor", PadButton.Right);
        Add("Select", "自動選択", "SmartSelect", PadButton.Up, hold: true);
        Add("InventoryOpen", "持ち物を開く", "Inventory", PadButton.X);
        Add("Load1", "ロードアウト1", "Loadout1");
        Add("Load2", "ロードアウト2", "Loadout2");
        Add("Load3", "ロードアウト3", "Loadout3");
        Add("CycleLoad", "ロードアウト切替", "@loadout");
        Add("Armor", "防具セット能力", "@armor");
        Add("Pause", "設定を開く", "@pause", PadButton.Plus);
        Add("Dash", "ダッシュ", "@dash");
        Add("PreviousBuff", "前のバフ", "@previousbuff");
        Add("NextBuff", "次のバフ", "@nextbuff");
        Add("RemoveBuff", "バフをはずす", "@removebuff");
        Add("Team", "パーティー切替", "@team");
        Add("PvP", "PvPを切り替える", "@pvp");
        Add("Invite", "招待", "@invite");
        Add("Chat", "チャットを開く", "@chat", PadButton.Left, PadButton.L);
        Add("MiniChat", "ミニチャット切替", "@minichat");
        Add("History", "チャット履歴", "@history", PadButton.Left, PadButton.L);
        Add("Emote", "エモート", "@emote");
        for (int i = 1; i <= 4; i++) Add($"DynamicSlot{i}", $"ダイナミックホットバー {i}", $"DpadRadial{i}", hold: true);
        for (int i = 1; i <= 10; i++) Add($"Slot{i}", $"ホットバー {i}", $"Hotbar{i}");
        layer = Layer.WorldOrMap;
        Add("MapToggle", "マップ切替", "MapFull", PadButton.Minus);
        Add("ZoomIn", "拡大", "ViewZoomIn", PadButton.Up, PadButton.R, hold: true);
        Add("ZoomOut", "縮小", "ViewZoomOut", PadButton.Down, PadButton.R, hold: true);
        Add("MapIn", "マップ拡大", "MapZoomIn", PadButton.Up, PadButton.L, hold: true);
        Add("MapOut", "マップ縮小", "MapZoomOut", PadButton.Down, PadButton.L, hold: true);
        Add("MapStyle", "ミニマップ切替", "MapStyle", PadButton.Left, PadButton.R);
        Add("MapReset", "ミニマップ倍率リセット", "@mapreset");
        layer = Layer.Interface;
        Add("Close", "持ち物を閉じる", "Inventory", PadButton.B);
        Add("Build", "ワールド操作に切替", "@building", PadButton.X);
        Add("PageLeft", "左ページ", "HotbarMinus", PadButton.L);
        Add("PageRight", "右ページ", "HotbarPlus", PadButton.R);
        Add("Pick", "拾う・置く", "MouseLeft", PadButton.A, hold: true);
        Add("Deposit", "宝箱へ預ける", "@deposit", PadButton.Down);
        Add("DepositAll", "全預け", "@depositall");
        Add("Stack", "まとめる", "@stack");
        Add("Restock", "補充", "@restock");
        Add("Rename", "宝箱の名前", "@rename");
        Add("Sell", "売却", "@sell", PadButton.Down);
        layer = Layer.Inventory;
        Add("Favorite", "お気に入り", "SmartCursor", PadButton.Y);
        Add("Split", "分ける", "MouseRight", PadButton.ZL, hold: true);
        Add("EquipUse", "使用・装備", "@equipuse", PadButton.ZR);
        Add("Research", "アイテムを研究する", "@research", PadButton.Up);
        Add("Duplicate", "複製を切り替える", "OpenCreativePowersMenu");
        Add("Sort", "持ち物の整頓", "@sort");
        layer = Layer.Chest;
        Add("SplitChest", "宝箱のスタックを分ける", "MouseRight", PadButton.ZL, hold: true);
        Add("Withdraw", "宝箱から回収", "@transfer", PadButton.Y);
        Add("TakeAll", "全回収", "@takeall");
        Add("ChestSort", "宝箱の整頓", "@chestsort");
        layer = Layer.Equipment;
        Add("CycleEquipLoadout", "ロードアウト切替", "@loadout");
        Add("EquipLoad1", "ロードアウト1", "Loadout1");
        Add("EquipLoad2", "ロードアウト2", "Loadout2");
        Add("EquipLoad3", "ロードアウト3", "Loadout3");
        Add("Remove", "装備を外す", "MouseLeft", PadButton.Y);
        Add("ShareEquipment", "装備の共有", "@share", PadButton.ZL);
        Add("Visibility", "装備の表示", "Grapple", PadButton.ZR);
        layer = Layer.Housing;
        Add("HousingQuery", "ハウジングの確認", "@housing", PadButton.ZR);
        layer = Layer.Info;
        Add("InformationAccessory", "情報アクセサリー", "MouseLeft");
        layer = Layer.Shop;
        Add("Buy", "買う", "MouseLeft", PadButton.A, hold: true);
        layer = Layer.Craft;
        Add("Make", "アイテム製作", "MouseLeft", PadButton.A, hold: true);
        layer = Layer.Reforge;
        Add("Reforge", "アイテムを鍛え直す", "MouseLeft", PadButton.A);
        layer = Layer.Carrying;
        Add("Place", "アイテムを置く", "MouseLeft", PadButton.A);
        Add("PutAway", "持っているアイテムをしまう", "@putaway", PadButton.ZR);
        Add("Discard", "持っているアイテムをすてる", "@trash", PadButton.Y);
        Add("Drop", "持っているアイテムを投げる", "@drop", PadButton.ZL);
        layer = Layer.Menu;
        Add("Confirm", "決定", "MouseLeft", PadButton.A);
        Add("Cancel", "戻る", "Inventory", PadButton.B);
        Add("MenuUp", "メニュー上", "MenuUp", PadButton.Up, hold: true);
        Add("MenuDown", "メニュー下", "MenuDown", PadButton.Down, hold: true);
        Add("MenuLeft", "メニュー左", "MenuLeft", PadButton.Left, hold: true);
        Add("MenuRight", "メニュー右", "MenuRight", PadButton.Right, hold: true);
        Add("MenuPrev", "前ページ", "HotbarMinus", PadButton.L);
        Add("MenuNext", "次ページ", "HotbarPlus", PadButton.R);
        layer = Layer.All;
        Add("Editor", "操作設定を開く", "@editor", PadButton.Plus, PadButton.Minus);

    }
}
