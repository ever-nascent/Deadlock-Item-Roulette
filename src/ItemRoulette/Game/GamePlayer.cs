using System.Numerics;
using DeadworksManaged.Api;

namespace ItemRoulette;

/// <summary>A real player. Looks the hero up again on every call, because the entity changes on respawn and hero swap.</summary>
public sealed class GamePlayer(int slot, Func<RouletteConfig> config) : IPlayer
{
    private static readonly SchemaAccessor<bool> InShopZone = new("CCitadelPlayerPawn"u8, "m_bInItemShopZone"u8);
    private static readonly SchemaAccessor<bool> ShopOpen = new("CCitadelPlayerPawn"u8, "m_bHasShopOpen"u8);
    private static readonly SchemaAccessor<ushort> FlexSlots = new("CCitadelTeam"u8, "m_nFlexSlotsUnlocked"u8);

    // Finding a team entity walks every entity on the map, so it is done once per map.
    private static readonly Dictionary<int, CBaseEntity?> Teams = [];
    public static void OnNewMap() => Teams.Clear();

    public int Slot => slot;
    public CCitadelPlayerController? Controller => Players.FromSlot(slot);
    public CCitadelPlayerPawn? Pawn => Controller?.GetHeroPawn();

    public bool HasHero => Pawn is { } p && p.HeroID != 0;
    public string Hero => Pawn is { } p && Enum.IsDefined(p.HeroID) ? p.HeroID.ToHeroName() : "";
    public int Souls => Pawn?.GetCurrency(ECurrencyType.EGold) ?? 0;
    public bool AtShop => Pawn is { } p && (InShopZone.Get(p.Handle) || p.InRegenerationZone || !p.IsAlive);
    public bool HasShopOpen => Pawn is { } p && ShopOpen.Get(p.Handle);

    public IReadOnlyCollection<string> Items =>
        Pawn?.AbilityComponent.Abilities.Where(a => a.IsItem).Select(a => a.AbilityName).ToHashSet() ?? [];

    public int ItemSlots => config().BaseItemSlots + (Pawn is { } p ? FlexSlotsOf(p.TeamNum) : 0);

    internal static int FlexSlotsOf(int team)
    {
        if (!Teams.TryGetValue(team, out var entity))
        {
            entity = Entities.ByDesignerName("citadel_team_manager").FirstOrDefault(e => e.TeamNum == team);
            if (entity == null) return 0; // not spawned yet: look again next time
            Teams[team] = entity;
        }
        return BitOperations.PopCount((uint)FlexSlots.Get(entity!.Handle));
    }

    public IReadOnlyList<int> AbilitiesFor(string item) =>
        Pawn is { } p ? Enumerable.Range(0, 4).Where(i => p.CanImbue(item, (EAbilitySlot)i)).ToList() : [];

    public string? AbilityName(int index) => Pawn?.AbilityComponent.GetAbilityBySlot((EAbilitySlot)index)?.AbilityName;

    public bool TrySpend(int souls)
    {
        if (Pawn is not { } p) return false;
        int before = p.GetCurrency(ECurrencyType.EGold);
        if (before < souls) return false;

        // The same path a normal purchase takes, so net worth is the game's business and not ours.
        p.ModifyCurrency(ECurrencyType.EGold, -souls, ECurrencySource.EItemPurchase, silent: true);
        if (p.GetCurrency(ECurrencyType.EGold) == before) p.SetCurrency(ECurrencyType.EGold, before - souls);
        if (p.GetCurrency(ECurrencyType.EGold) == before - souls) return true;

        Console.WriteLine($"[Roulette] slot {slot}: charging {souls} left {p.GetCurrency(ECurrencyType.EGold)} of {before} souls; put back, spin refused");
        p.SetCurrency(ECurrencyType.EGold, before);
        return false;
    }

    // Written straight back rather than earned, so a refund can't count as income.
    public void Refund(int souls)
    {
        if (Pawn is { } p) p.SetCurrency(ECurrencyType.EGold, p.GetCurrency(ECurrencyType.EGold) + souls);
    }

    public bool Give(string item, bool corrupted, int? ability)
    {
        if (Pawn is not { } p) return false;
        var given = ability is { } a
            ? p.AddItem(item, (EAbilitySlot)a, false, corrupted)
            : p.AddItem(item, false, corrupted);
        if (given != null && corrupted && (given.UpgradeBits & (int)UpgradeFlags.Corrupted) == 0)
            Console.WriteLine($"[Roulette] slot {slot}: {item} should have come out Corrupted, but the game made it normal");
        return given != null;
    }

    public bool Remove(string item) => Pawn?.RemoveItem(item) ?? false;
}
