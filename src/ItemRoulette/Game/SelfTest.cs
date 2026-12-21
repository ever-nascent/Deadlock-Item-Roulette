using DeadworksManaged.Api;

namespace ItemRoulette;

/// <summary>
/// Answers, on a real server, the questions that can't be answered from the outside: does paying change net worth, do
/// Corrupted items really come out Corrupted, how many items fit. Puts souls and items back when it is done.
/// </summary>
internal static class SelfTest
{
    public static void Run(GamePlayer player, Pool pool, Action<string> say)
    {
        var pawn = player.Pawn!;
        int souls = player.Souls, failed = 0;
        var had = player.Items.ToHashSet();
        void Check(string what, bool ok, string detail = "") { if (!ok) failed++; say($"{(ok ? "PASS" : "FAIL")} {what}{(detail == "" ? "" : ": " + detail)}"); }
        (int Worth, int Level) Worth() => (player.Controller!.PlayerDataGlobal.GoldNetWorth, pawn.Level);

        say("Roulette self-test. Your souls and items change for a moment.");
        try
        {
            var missing = pool.Items.Where(i => !ItemInfo.Exists(i.Id)).Select(i => i.Name).ToList();
            Check($"all {pool.Items.Count} items exist in this version of Deadlock", missing.Count == 0, string.Join(", ", missing));
            var imbue = pool.Items.Where(i => i.Imbue != ItemInfo.CanBeImbued(i.Id)).Select(i => i.Name).ToList();
            Check("the list knows which items are imbued", imbue.Count == 0, string.Join(", ", imbue));

            pawn.SetCurrency(ECurrencyType.EGold, 10000);
            var before = Worth();
            Check("a spin takes exactly its price", player.TrySpend(3200) && player.Souls == 6800, $"10000 -> {player.Souls}");
            var after = Worth();
            Check("paying does not lower net worth or level", after.Worth >= before.Worth && after.Level >= before.Level, $"net worth {before.Worth} -> {after.Worth}, level {before.Level} -> {after.Level}");
            player.Refund(3200);
            Check("a refund returns exactly the price", player.Souls == 10000, $"{player.Souls}");
            Check("a player can't spend more than they have", !player.TrySpend(99999) && player.Souls == 10000);

            var plain = pool.Items.First(i => i is { Tier: 3, Active: false, Imbue: false, Corruptible: true } && !player.Items.Contains(i.Id) && !i.DisabledOn.Contains(player.Hero));
            bool Corrupted() => (player.Pawn!.AbilityComponent.FindAbilityByName(plain.Id)?.UpgradeBits & (int)UpgradeFlags.Corrupted) is > 0;
            Check($"{plain.Name} can be given", player.Give(plain.Id, false, null) && player.Items.Contains(plain.Id) && !Corrupted());
            Check("the same item can't be given twice", !player.Give(plain.Id, false, null));
            Check("scrapping removes it and pays nothing", player.Remove(plain.Id) && !player.Items.Contains(plain.Id) && player.Souls == 10000, $"{player.Souls} souls");
            Check("the Corrupted version comes out Corrupted", player.Give(plain.Id, true, null) && Corrupted());
            player.Remove(plain.Id);

            var echo = pool.Items.FirstOrDefault(i => i.Imbue && !player.Items.Contains(i.Id) && player.AbilitiesFor(i.Id).Count > 0);
            if (echo == null) say("SKIP no imbue item fits this hero");
            else
            {
                Check($"{echo.Name} can be imbued into ability {player.AbilitiesFor(echo.Id)[0] + 1}", player.Give(echo.Id, false, player.AbilitiesFor(echo.Id)[0]));
                player.Remove(echo.Id);
            }

            foreach (string item in player.Items.ToList()) player.Remove(item);
            int fits = 0;
            foreach (var i in pool.Items.Where(i => i is { Active: false, Imbue: false } && !i.DisabledOn.Contains(player.Hero)).Take(20))
                if (player.Give(i.Id, false, null)) fits++; else break;
            Check("the item limit matches the game's", fits == player.ItemSlots, $"the game took {fits}, the machine stops at {player.ItemSlots}" + (fits < player.ItemSlots ? $"; lower BaseItemSlots by {player.ItemSlots - fits}" : ""));

            foreach (string item in player.Items.ToList()) player.Remove(item);
            int actives = 0;
            foreach (var i in pool.Items.Where(i => i is { Active: true, Imbue: false } && !i.DisabledOn.Contains(player.Hero)).Take(8))
                if (player.Give(i.Id, false, null)) actives++; else break;
            say($"INFO the game took {actives} active items; MaxActiveItems should be no higher than that");
        }
        finally
        {
            foreach (string item in player.Items.ToList()) player.Remove(item);
            foreach (string item in had) if (!player.Give(item, false, null)) say($"WARN could not give back {item}");
            pawn.SetCurrency(ECurrencyType.EGold, souls);
        }
        say(failed == 0 ? "Everything the mod relies on works here." : $"{failed} check(s) failed. Send these lines to whoever maintains the mod.");
        say("Now check by hand: open the shop (the machine should replace it), then try to buy and sell in the normal shop.");
    }
}
