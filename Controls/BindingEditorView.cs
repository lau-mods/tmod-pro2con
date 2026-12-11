using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;

namespace test.Controls;

internal sealed partial class BindingEditor
{
    // Profile order is also the order reached with the shoulder buttons.
    private static readonly (Layer Layer, int Start, int Count)[] Categories = Profile.Rules
        .GroupBy(r => r.Layer).Select(g => (g.Key, Profile.Rules.IndexOf(g.First()), g.Count())).ToArray();

    private static (int Icon, string Title) Tab(Layer layer) => layer switch
    {
        Layer.World => (ItemID.IronBroadsword, Text("ワールド", "World")),
        Layer.WorldOrMap => (ItemID.Compass, Text("マップ", "Map")),
        Layer.Interface => (ItemID.Book, Text("メニュー共通", "Inventory controls")),
        Layer.Inventory => (ItemID.PiggyBank, Text("持ち物", "Inventory")),
        Layer.Chest => (ItemID.Chest, Text("宝箱", "Chests")),
        Layer.Equipment => (ItemID.GoldHelmet, Text("装備", "Equipment")),
        Layer.Housing => (ItemID.WoodenDoor, Text("ハウジング", "Housing")),
        Layer.Info => (ItemID.DepthMeter, Text("情報アクセサリー", "Info accessories")),
        Layer.Shop => (ItemID.GoldCoin, Text("ショップ", "Shops")),
        Layer.Craft => (ItemID.WorkBench, Text("製作", "Crafting")),
        Layer.Reforge => (ItemID.IronAnvil, Text("鍛え直し", "Reforging")),
        Layer.Carrying => (ItemID.HandOfCreation, Text("手に持ったアイテム", "Held items")),
        Layer.Menu => (ItemID.Sign, Text("メニュー", "Menus")),
        _ => (ItemID.Wrench, Text("共通操作", "General"))
    };

    private static readonly Color Ink = new(21, 23, 47), Rim = new(91, 103, 158),
        Panel = new(34, 46, 80, 244), Row = new(48, 63, 113), Focus = new(63, 80, 139),
        Gold = new(255, 217, 119), Muted = new(192, 205, 235);

    public void Draw(SpriteBatch batch, SwitchSettings config)
    {
        if (!Visible) return;
        var view = new EditorCanvas(batch);
        int categoryIndex = Array.FindIndex(Categories, c => c.Layer == Profile.Rules[index].Layer);
        var category = Categories[categoryIndex];
        int rowCount = view.Rows;
        int footer = 86 + rowCount * 33;
        view.Box(0, 16, 440, footer + 82 - 16, Ink, Rim, Panel);
        view.Box(58, 0, 324, 33, Ink, Rim, Focus);
        view.Label(Text("コントローラー設定", "Controller Settings"), 220, 16, 300, .94f, Color.White, .5f);

        const int tabCount = 9;
        int tabStart = Math.Clamp(categoryIndex - tabCount / 2, 0, Categories.Length - tabCount);
        view.Key(PadButton.L, 22, 55);
        view.Key(PadButton.R, 418, 55);
        for (int i = 0; i < tabCount; i++)
        {
            int x = 41 + i * 40;
            bool active = tabStart + i == categoryIndex;
            view.Box(x, 38, 38, 33, Ink, active ? Gold : Rim, active ? Focus : Row);
            int item = Tab(Categories[tabStart + i].Layer).Icon;
            Main.instance.LoadItem(item);
            var texture = TextureAssets.Item[item].Value;
            var frame = Main.itemAnimations[item]?.GetFrame(texture) ?? texture.Bounds;
            view.Icon(texture, frame, x + 19, 54);
        }

        int local = index - category.Start;
        int start = Math.Clamp(local - rowCount / 2, 0, Math.Max(0, category.Count - rowCount));
        view.Label(Tab(category.Layer).Title, 14, 85, 328, .76f, Color.White);
        view.Label($"{local + 1} / {category.Count}", 423, 85, 76, .67f, Muted, 1);
        for (int i = 0; i < Math.Min(rowCount, category.Count); i++)
        {
            int y = 99 + i * 33;
            var rule = Profile.Rules[category.Start + start + i];
            bool active = start + i == local;
            view.Box(10, y, 411, 31, Ink, active ? Gold : Rim, active ? Focus : Row);
            view.Label(Text(rule.Label, rule.EnglishLabel), 22, y + 15, 262, .82f, Color.White);
            if (active && capturing)
                view.Label(Text("入力待ち…", "Listening..."), 409, y + 15, 110, .76f, Gold, 1);
            else
                view.Binding(Value(rule, config), 409, y + 15);
        }

        if (category.Count > rowCount)
        {
            int track = rowCount * 33 - 2;
            int thumb = Math.Max(12, track * rowCount / category.Count);
            view.Fill(426, 99, 4, track, Ink);
            view.Fill(426, 99 + (track - thumb) * start / (category.Count - rowCount), 4, thumb, Rim);
        }
        view.Fill(9, footer + 20, 422, 1, Rim);
        if (capturing || notice != Notice.None)
        {
            string message = capturing ? Text("ボタンを押して離してください（修飾ボタンが先）", "Press and release the binding. Hold the modifier first.") : NoticeText();
            view.Label(message, 220, footer + 32, 412, .71f, Gold, .5f);
        }
        else
        {
            view.Hint(PadButton.X, Text("初期値", "Default"), 30, footer + 32, 82);
            view.Hint(PadButton.Y, Text("解除", "Clear"), 151, footer + 32, 65);
            view.Key(PadButton.Minus, 263, footer + 32);
            view.Label("+", 279, footer + 32, 12, .65f, Muted, .5f);
            view.Hint(PadButton.X, Text("カテゴリを復元", "Reset category"), 295, footer + 32, 117);
        }
        if (!capturing)
        {
            view.Box(10, footer + 45, 132, 30, Ink, Rim, Row);
            view.Hint(PadButton.B, Text("閉じる", "Back"), 39, footer + 60, 82);
        }
        view.Box(267, footer + 45, 163, 30, Ink, capturing ? Gold : Rim, Focus);
        if (capturing) view.Label(Text("ボタンを登録中", "Recording"), 348, footer + 60, 149, .8f, Gold, .5f);
        else view.Hint(PadButton.A, Text("割り当て", "Set binding"), 293, footer + 60, 111);
    }

    private readonly struct EditorCanvas
    {
        private readonly SpriteBatch batch;
        private readonly float scale;
        private readonly Vector2 origin;
        public readonly int Rows;

        public EditorCanvas(SpriteBatch batch)
        {
            this.batch = batch;
            float width = Main.screenWidth / Main.UIScale, height = Main.screenHeight / Main.UIScale;
            scale = Math.Clamp(Math.Min((width - 12) / 440, (height - 12) / 300), .01f, 1f);
            Rows = Math.Clamp((int)(((height - 12) / scale - 168) / 33), 4, 10);
            origin = new Vector2(MathF.Round((width - 440 * scale) / 2), MathF.Round((height - (168 + Rows * 33) * scale) / 2));
        }

        private Vector2 Point(int x, int y) => origin + new Vector2(x, y) * scale;

        public void Fill(int x, int y, int w, int h, Color color)
        {
            var a = Point(x, y).ToPoint();
            var b = Point(x + w, y + h).ToPoint();
            batch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(a.X, a.Y, Math.Max(1, b.X - a.X), Math.Max(1, b.Y - a.Y)), color);
        }

        private void Tile(int x, int y, int w, int h, int corner, Color color)
        {
            Fill(x + corner, y, w - 2 * corner, h, color);
            Fill(x, y + corner, corner, h - 2 * corner, color);
            Fill(x + w - corner, y + corner, corner, h - 2 * corner, color);
        }

        public void Box(int x, int y, int w, int h, Color edge, Color rim, Color fill)
        {
            Tile(x, y, w, h, 3, edge);
            Tile(x + 1, y + 1, w - 2, h - 2, 2, rim);
            Tile(x + 3, y + 3, w - 6, h - 6, 1, fill);
        }

        public void Label(string text, int x, int y, int maxWidth, float size, Color color, float align = 0, int maxHeight = 22)
        {
            var font = FontAssets.MouseText.Value;
            // Measure the glyphs instead of the full line, which includes space below the baseline.
            int top = int.MaxValue, bottom = int.MinValue;
            foreach (char ch in text)
            {
                if (char.IsWhiteSpace(ch)) continue;
                var glyph = font.SpriteCharacters.TryGetValue(ch, out var data) ? data : font.DefaultCharacterData;
                top = Math.Min(top, glyph.Padding.Y);
                bottom = Math.Max(bottom, glyph.Padding.Y + glyph.Glyph.Height);
            }
            if (bottom <= top) return;

            var measured = font.MeasureString(text);
            float fit = Math.Min(size, Math.Min((maxWidth - 2) / Math.Max(1f, measured.X),
                (maxHeight - 2) / (float)(bottom - top))) * scale;
            var center = Point(x, y);
            var position = new Vector2(center.X - measured.X * fit * align, center.Y - (top + bottom) * .5f * fit);
            Utils.DrawBorderString(batch, text, position, color, fit);
        }

        public void Icon(Texture2D texture, Rectangle frame, int x, int y)
        {
            float fit = Math.Min(1f, 23f / Math.Max(frame.Width, frame.Height)) * scale;
            batch.Draw(texture, Point(x, y), frame, Color.White, 0, frame.Size() / 2, fit, SpriteEffects.None, 0);
        }

        private static int KeyWidth(PadButton key) => key switch
        {
            PadButton.Home or PadButton.Capture => 54,
            PadButton.ZL or PadButton.ZR or PadButton.GL or PadButton.GR or PadButton.LeftStick or PadButton.RightStick => 32,
            _ => 22
        };

        public void Key(PadButton key, int x, int y)
        {
            if (key is PadButton.Up or PadButton.Down or PadButton.Left or PadButton.Right)
            {
                Fill(x - 4, y - 10, 9, 21, Ink);
                Fill(x - 10, y - 4, 21, 9, Ink);
                Fill(x - 2, y - 8, 5, 5, key == PadButton.Up ? Color.White : Rim);
                Fill(x - 2, y + 4, 5, 5, key == PadButton.Down ? Color.White : Rim);
                Fill(x - 8, y - 2, 5, 5, key == PadButton.Left ? Color.White : Rim);
                Fill(x + 4, y - 2, 5, 5, key == PadButton.Right ? Color.White : Rim);
                return;
            }

            int w = KeyWidth(key);
            bool face = key is PadButton.A or PadButton.B or PadButton.X or PadButton.Y;
            Color ring = key switch
            {
                PadButton.L or PadButton.R => new Color(159, 150, 226),
                PadButton.ZL or PadButton.ZR => new Color(229, 136, 132),
                _ => new Color(170, 183, 214)
            };
            if (face)
            {
                Tile(x - w / 2, y - 10, w, 20, 4, ring);
                Tile(x - w / 2 + 1, y - 9, w - 2, 18, 2, ring);
            }
            else Tile(x - w / 2, y - 10, w, 20, 3, ring);
            Tile(x - w / 2 + 2, y - 8, w - 4, 16, 2, Ink);
            string legend = key switch
            {
                PadButton.Plus => "+", PadButton.Minus => "-", PadButton.LeftStick => "LS",
                PadButton.RightStick => "RS", _ => key.ToString()
            };
            Label(legend, x, y, w - 4, .71f, Color.White, .5f, maxHeight: 14);
        }

        public void Binding(Assignment binding, int right, int y)
        {
            if (binding.Button == PadButton.None)
            {
                Label(Text("未設定", "Unbound"), right, y, 110, .72f, Muted, 1);
                return;
            }
            int w = KeyWidth(binding.Button);
            Key(binding.Button, right - w / 2, y);
            if (binding.Modifier == PadButton.None) return;
            Label("+", right - w - 8, y, 14, .76f, Color.White, .5f);
            Key(binding.Modifier, right - w - 16 - KeyWidth(binding.Modifier) / 2, y);
        }

        public void Hint(PadButton key, string action, int x, int y, int width)
        {
            Key(key, x, y);
            Label(action, x + 16, y, width, .75f, Color.White);
        }
    }
}
