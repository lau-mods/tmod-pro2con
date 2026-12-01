using System.Collections.Generic;

namespace test.Controls;

internal sealed class ChordReader
{
    private uint previous, consumed, blocked;
    private Area? lastArea;
    private readonly List<(Rule Rule, PadButton Key, PadButton Modifier, int Rank)> active = new();
    private readonly Dictionary<PadButton, (Rule Rule, uint Mask, int Rank)> winners = new();
    private readonly Dictionary<PadButton, Rule> heldChords = new();
    private readonly HashSet<string> output = new();

    internal static uint Bit(PadButton button) => button is >= PadButton.B and <= PadButton.C ? 1u << ((int)button - 1) : 0;

    public void Reset(uint down)
    {
        previous = blocked = down;
        consumed = 0;
        heldChords.Clear();
        lastArea = null;
    }

    public HashSet<string> Step(uint down, Area area, SwitchSettings config, bool hasChest, bool hasShop,
        bool interactTarget = true, bool multiplayer = true)
    {
        if (lastArea.HasValue && lastArea != area) Reset(previous);
        lastArea = area;
        uint released = previous & ~down & ~blocked;
        blocked &= down;
        uint held = down & ~blocked;
        uint pressed = held & ~previous;
        uint modifiers = 0;
        active.Clear();
        winners.Clear();
        output.Clear();

        foreach (var rule in Profile.Rules)
        {
            int rank = rule.Priority(area) * 2;
            if (rank == 0 || rule.Output == "@editor" && area == Area.Menu) continue;
            if (rule.Output is "@deposit" or "@depositall" or "@stack" or "@restock" or "@rename" && !hasChest) continue;
            if (rule.Output == "@sell" && !hasShop || rule.Output == "@chat" && !multiplayer) continue;
            // Y prioritizes interacting with objects, and uses the selected item in empty space.
            if (rule.Name == "Interact" && interactTarget || rule.Name == "AltAttack" && !interactTarget) rank++;
            var binding = config.Overrides?.GetValueOrDefault(rule.Name);
            var key = binding?.Button ?? rule.Key;
            var modifier = binding?.Modifier ?? rule.Mod;
            if (Bit(key) == 0 || key == modifier) continue;
            active.Add((rule, key, modifier, rank));
            modifiers |= Bit(modifier);
        }

        foreach (var (rule, key, modifier, rank) in active)
        {
            uint k = Bit(key), m = Bit(modifier);
            if (m == 0 || (held & (m | k)) != (m | k)) continue;
            if ((pressed & k) != 0 || rule.Continuous && heldChords.GetValueOrDefault(key) == rule)
                Choose(key, rule, m | k, rank + 16);
        }
        heldChords.Clear();
        foreach (var (key, winner) in winners)
        {
            consumed |= winner.Mask;
            if (winner.Rule.Continuous) heldChords[key] = winner.Rule;
        }

        foreach (var (rule, key, modifier, rank) in active)
        {
            uint k = Bit(key);
            if (modifier != PadButton.None || (consumed & k) != 0) continue;
            uint signal = (modifiers & k) != 0 ? released : rule.Continuous ? held : pressed;
            if ((signal & k) != 0) Choose(key, rule, k, rank);
        }
        foreach (var winner in winners.Values) output.Add(winner.Rule.Output);
        previous = down;
        consumed &= down;
        return output;
    }

    private void Choose(PadButton key, Rule rule, uint mask, int rank)
    {
        if (!winners.TryGetValue(key, out var old) || rank > old.Rank) winners[key] = (rule, mask, rank);
    }
}
