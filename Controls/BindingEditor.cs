using System;
using System.Linq;
using System.Reflection;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader.Config;

namespace test.Controls;

internal sealed partial class BindingEditor
{
    public bool Visible { get; private set; }
    private int index;
    private uint previous, captureBits;
    private PadButton first;
    private bool capturing, armed, overlap;
    private string notice = "";

    // Use the same serializer and path as the built-in config screen.
    private static readonly Action<ModConfig> SaveConfig = typeof(ConfigManager)
        .GetMethod("Save", BindingFlags.Static | BindingFlags.NonPublic, [typeof(ModConfig)])!
        .CreateDelegate<Action<ModConfig>>();

    private static string Text(string ja, string en) => FontAssets.MouseText.Value.IsCharacterSupported('あ') ? ja : en;

    public void Open(uint down)
    {
        Visible = true;
        previous = down;
        capturing = false;
        notice = "";
    }

    public void Close() => Visible = false;

    public bool Update(uint down, SwitchSettings config)
    {
        uint pressed = down & ~previous;
        previous = down;
        bool Key(PadButton button) => (pressed & ChordReader.Bit(button)) != 0;
        var rule = Profile.Rules[index];

        if (capturing)
        {
            if (!armed) armed = down == 0;
            else if (down != 0)
            {
                if (captureBits == 0) first = First(down);
                overlap |= System.Numerics.BitOperations.PopCount(down) == 2;
                captureBits |= down;
            }
            else if (captureBits != 0)
            {
                capturing = false;
                uint rest = captureBits & ~ChordReader.Bit(first);
                if ((rest & (rest - 1)) != 0) notice = Text("登録できるのは2ボタンまでです", "Use one or two buttons.");
                else if (rest != 0 && !overlap) notice = Text("2つのボタンを同時に保持してください", "Hold both buttons together.");
                else
                {
                    var binding = new Assignment { Button = rest == 0 ? first : First(rest), Modifier = rest == 0 ? PadButton.None : first };
                    config.Overrides[rule.Name] = binding;
                    if (Save(config) && Profile.Rules.Any(r => r != rule && r.Layer == rule.Layer &&
                        Value(r, config).Button == binding.Button && Value(r, config).Modifier == binding.Modifier))
                        notice = Text("同じ場面で割り当てが重複しています", "Another action in this context uses that binding.");
                }
            }
        }
        else if (Key(PadButton.B)) return false;
        else if (Key(PadButton.Up)) Move(-1);
        else if (Key(PadButton.Down)) Move(1);
        else if (Key(PadButton.L) || Key(PadButton.R))
        {
            int direction = Key(PadButton.R) ? 1 : -1;
            do { Move(direction); } while (Profile.Rules[index].Layer == rule.Layer);
        }
        else if (Key(PadButton.A))
        {
            capturing = true;
            armed = false;
            captureBits = 0;
            overlap = false;
            notice = "";
        }
        else if (Key(PadButton.X) && (down & ChordReader.Bit(PadButton.Minus)) != 0)
        {
            foreach (var r in Profile.Rules.Where(r => r.Layer == rule.Layer)) config.Overrides.Remove(r.Name);
            Save(config);
        }
        else if (Key(PadButton.Y))
        {
            config.Overrides[rule.Name] = new();
            Save(config);
        }
        else if (Key(PadButton.X))
        {
            config.Overrides.Remove(rule.Name);
            Save(config);
        }
        return true;
    }

    private void Move(int delta)
    {
        index = (index + Profile.Rules.Count + delta) % Profile.Rules.Count;
        notice = "";
    }

    private static PadButton First(uint bits) => (PadButton)(System.Numerics.BitOperations.TrailingZeroCount(bits) + 1);

    private static Assignment Value(Rule rule, SwitchSettings config) =>
        config.Overrides.TryGetValue(rule.Name, out var binding) && binding != null ? binding : rule.Default;

    private bool Save(SwitchSettings config)
    {
        try
        {
            SaveConfig(config);
            notice = Text("保存しました", "Saved");
            return true;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            notice = Text("設定を書き込めません", "Could not write the config file.");
            return false;
        }
    }
}
