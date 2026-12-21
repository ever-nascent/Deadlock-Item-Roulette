using DeadworksManaged.Api;

namespace ItemRoulette;

/// <summary>Written to configs/RoulettePlugin/RoulettePlugin.jsonc on first run. dw_reloadconfig applies changes live.</summary>
public sealed class RouletteConfig : IConfig
{
    /// <summary>Turns the whole mod off without removing it.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Opening the Curiosity Shop opens the roulette instead. /roulette works either way.</summary>
    public bool ReplaceShop { get; set; } = true;

    /// <summary>Items can only come from the machine: the shop's own buy, quickbuy and Broker commands are refused.</summary>
    public bool BlockNormalBuying { get; set; } = true;

    /// <summary>Items can't be sold. Leave this on: with it off, spins can be sold back.</summary>
    public bool BlockSelling { get; set; } = true;

    /// <summary>Spinning needs the player to be at a shop, in their base or dead, like normal shopping.</summary>
    public bool RequireShop { get; set; } = true;

    /// <summary>Share of 3,200 and 6,400 spins that come back Corrupted. Cheaper items have no Corrupted version in Deadlock.</summary>
    public double CorruptedChance { get; set; } = 0.01;

    /// <summary>Testing only: every item that can be Corrupted is.</summary>
    public bool ForceCorrupted { get; set; } = false;

    /// <summary>Players may throw an item away, for no souls, to free its slot.</summary>
    public bool AllowScrap { get; set; } = true;

    /// <summary>How long the reel spins, in seconds. Players can switch to the fast reel for themselves.</summary>
    public double SpinSeconds { get; set; } = 4.0;
    public double FastSpinSeconds { get; set; } = 0.9;

    /// <summary>How long a player has to pick the ability for an imbue item before the first one that fits is used.</summary>
    public int ChooseSeconds { get; set; } = 20;

    /// <summary>Item slots every player starts with, and the most active items they can hold. Flex slots are added on top.</summary>
    public int BaseItemSlots { get; set; } = 9;
    public int MaxActiveItems { get; set; } = 4;

    /// <summary>Tell everyone in chat when a spin comes back Corrupted.</summary>
    public bool AnnounceCorrupted { get; set; } = true;

    public bool Sounds { get; set; } = true;

    /// <summary>Record every spin in logs/roulette-DATE.jsonl next to this plugin's config, for settling disputes.</summary>
    public bool LogSpins { get; set; } = true;

    public void Validate()
    {
        CorruptedChance = Math.Clamp(CorruptedChance, 0, 1);
        SpinSeconds = Math.Clamp(SpinSeconds, 0.5, 15);
        FastSpinSeconds = Math.Clamp(FastSpinSeconds, 0.3, SpinSeconds);
        ChooseSeconds = Math.Clamp(ChooseSeconds, 5, 120);
        BaseItemSlots = Math.Clamp(BaseItemSlots, 1, 32);
        MaxActiveItems = Math.Clamp(MaxActiveItems, 0, 16);
    }

    internal Rules Rules => new(CorruptedChance, ForceCorrupted, RequireShop, MaxActiveItems);
}
