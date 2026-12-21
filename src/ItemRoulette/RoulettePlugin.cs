using DeadworksManaged.Api;
using DeadworksManaged.Api.Sounds;
using DeadworksManaged.Api.UI;

namespace ItemRoulette;

/// <summary>Replaces the Curiosity Shop with a roulette machine. The rules are in Core/, the page is in Ui/.</summary>
public sealed class RoulettePlugin : DeadworksPluginBase, IStage
{
    private const double TickSeconds = 0.25;
    private const string Admin = "itemroulette.admin";

    /// <summary>Everything the client can send that gets or removes an item without the machine.</summary>
    private static readonly HashSet<string> BuyCommands = new(StringComparer.OrdinalIgnoreCase)
        { "buyitem", "buyactiveitem", "buydependentitem", "quickbuy", "enhanceitem", "corruptitem" };
    private static readonly HashSet<string> SellCommands = new(StringComparer.OrdinalIgnoreCase) { "sellitem" };

    private readonly Desk?[] _desks = new Desk?[Players.MaxSlot];
    private readonly GamePlayer?[] _players = new GamePlayer?[Players.MaxSlot];
    private readonly bool[] _shopWasOpen = new bool[Players.MaxSlot];
    private readonly double[] _toldAt = new double[Players.MaxSlot];
    private Machine _machine = null!;
    private SpinLog _log = new(null);
    private int _spins, _refunds, _corrupted, _blockedBuys, _blockedSells;

    public override string Name => "Item Roulette";

    [PluginConfig]
    public RouletteConfig Config { get; set; } = new();

    public override void OnLoad(bool isReload)
    {
        var pool = Pool.Load();
        _machine = new Machine(pool, () => Config.Rules);
        string? config = this.GetConfigPath();
        _log = new SpinLog(Config.LogSpins && config != null ? Path.Combine(Path.GetDirectoryName(config)!, "logs") : null);

        for (int slot = 0; slot < Players.MaxSlot; slot++)
        {
            int s = slot;
            foreach (string click in new[] { "close", "spin", "dept", "price", "fast", "scrapmode", "scrap", "ability" })
                UI.Panel(Desk.PanelId(s)).On(click, e =>
                {
                    // Each player has their own panel; a click sent for someone else's is ignored.
                    if (e.Caller.Slot == s && Config.Enabled) _desks[s]?.Click(click, e.ArgAt(0), e.ArgAt(1));
                });
        }
        Desk.Pace();
        Desk.WarmUp(pool, Config);
        UI.ClientResync += OnClientResync;
        Timer.Every(TickSeconds.Seconds(), Tick);

        Console.WriteLine($"[Roulette] loaded: {pool.Items.Count} items; selling {(Config.BlockSelling ? "off" : "ON")}, normal buying {(Config.BlockNormalBuying ? "off" : "ON")}"
            + (Config.ForceCorrupted ? "; TESTING: every item that can be Corrupted is" : ""));
        if (isReload) Chat.PrintToChatAll("Roulette updated. Open the shop to spin.");
    }

    public override void OnUnload()
    {
        UI.ClientResync -= OnClientResync;
        // Hand over paid spins before the code that knows about them goes away.
        for (int slot = 0; slot < Players.MaxSlot; slot++)
        {
            if (_desks[slot] is { IsOpen: true } desk)
            {
                desk.Leave();
                UI.Panel(Desk.PanelId(slot)).DestroyLayout(RecipientFilter.Single(slot));
            }
            Forget(slot);
        }
    }

    public override void OnStartupServer()
    {
        // New map: every panel and entity from the last one is gone.
        for (int slot = 0; slot < Players.MaxSlot; slot++) Forget(slot);
        GamePlayer.OnNewMap();
    }

    public override void OnConfigReloaded() => Console.WriteLine("[Roulette] config reloaded");

    public override void OnClientDisconnecting(ClientDisconnectedEvent args)
    {
        if (args.Slot is >= 0 and < Players.MaxSlot) _desks[args.Slot]?.Leave();
    }

    public override void OnClientDisconnect(ClientDisconnectedEvent args)
    {
        if (args.Slot is >= 0 and < Players.MaxSlot) Forget(args.Slot);
    }

    private void Forget(int slot)
    {
        if (_desks[slot]?.Session.Pending is { } spin)
            Console.WriteLine($"[Roulette] slot {slot} left without a hero while {spin.Item.Name} ({spin.Price} souls) was waiting; it could not be given");
        _desks[slot] = null;
        _players[slot] = null;
        _shopWasOpen[slot] = false;
    }

    private Desk DeskOf(int slot)
    {
        var player = _players[slot] ??= new GamePlayer(slot, () => Config);
        return _desks[slot] ??= new Desk(player, RecipientFilter.Single(slot), _machine, this);
    }

    private void OnClientResync(int slot)
    {
        if (slot is >= 0 and < Players.MaxSlot) _desks[slot]?.Redraw();
    }

    // ---- opening ----

    private void Tick()
    {
        foreach (var controller in Players.GetAll())
        {
            int slot = controller.Slot;
            if (slot is < 0 or >= Players.MaxSlot || controller.IsBot) continue;
            var desk = DeskOf(slot);

            bool open = Config is { Enabled: true, ReplaceShop: true } && _players[slot]!.HasShopOpen;
            if (open && !_shopWasOpen[slot])
            {
                NetMessages.Send(new CCitadelUserMsg_ForceShopClosed(), RecipientFilter.Single(slot));
                Toggle(slot);
            }
            _shopWasOpen[slot] = open;

            if (!Config.Enabled) desk.Close();
            else desk.Refresh(TickSeconds);
        }
    }

    private void Toggle(int slot)
    {
        var desk = DeskOf(slot);
        if (desk.IsOpen) desk.Close();
        else if (UI.HasClientBootstrap(slot)) desk.Open();
        else Tell(slot, "Roulette: join through the Deadworks launcher to see the machine, or type /roulette weapon 800");
    }

    // ---- no buying, no selling ----

    public override HookResult OnClientConCommand(ClientConCommandEvent args)
    {
        if (!Config.Enabled) return HookResult.Continue;
        bool buy = Config.BlockNormalBuying && BuyCommands.Contains(args.Command);
        bool sell = Config.BlockSelling && SellCommands.Contains(args.Command);
        if (!buy && !sell) return HookResult.Continue;

        if (buy) _blockedBuys++; else _blockedSells++;
        if (args.Controller?.Slot is { } slot and >= 0 and < Players.MaxSlot && GlobalVars.CurTime - _toldAt[slot] is < 0 or > 3)
        {
            _toldAt[slot] = GlobalVars.CurTime;
            Tell(slot, buy ? "Roulette: items only come from the machine. Type /roulette to open it." : "Roulette: all sales are final. You can scrap an item at the machine to free its slot.");
        }
        return HookResult.Stop;
    }

    /// <summary>Second lock on selling: even if the game finds another way to sell, it pays nothing.</summary>
    public override HookResult OnModifyCurrency(ModifyCurrencyEvent args)
    {
        if (!Config.Enabled || !Config.BlockSelling || args.Source != ECurrencySource.EItemSale || args.CurrencyType != ECurrencyType.EGold || args.Amount <= 0)
            return HookResult.Continue;
        _blockedSells++;
        Console.WriteLine($"[Roulette] refused {args.Amount} souls from an item sale");
        return HookResult.Stop;
    }

    // ---- commands ----

    [Command("roulette", "spin", Description = "Open the roulette, or spin from chat: /roulette weapon 800")]
    public void CmdRoulette(CCitadelPlayerController player, string department = "", int price = 0)
    {
        if (!Config.Enabled) throw new CommandException("The roulette is switched off.");
        int slot = player.Slot;
        if (department == "")
        {
            var gamePlayer = _players[slot] ??= new GamePlayer(slot, () => Config);
            if (Config.RequireShop && !gamePlayer.AtShop && _desks[slot] is not { IsOpen: true }) throw new CommandException("Go to a shop first.");
            Toggle(slot);
            return;
        }
        ChatSpin(DeskOf(slot), _players[slot]!, department, price);
    }

    private void ChatSpin(Desk desk, IPlayer player, string department, int price)
    {
        int tier = Array.IndexOf(Pool.Prices, price) + 1;
        if (!Enum.TryParse<Category>(department, true, out var category) || !Enum.IsDefined(category) || tier == 0)
            throw new CommandException("Usage: /roulette weapon|vitality|spirit 800|1600|3200|6400");
        if (desk.IsOpen) throw new CommandException("The machine is already open.");

        _machine.Select(desk.Session, category, tier);
        var block = _machine.Start(player, desk.Session);
        if (block != Block.None)
            throw new CommandException(block switch
            {
                Block.NotEnoughSouls => $"That costs {Theme.Souls(price)} souls and you have {Theme.Souls(player.Souls)}.",
                Block.SlotsFull => "Your item slots are full. /scrap an item to make room.",
                Block.SoldOut => "There is nothing left for you to win in that draw.",
                Block.NotAtShop => "Go to a shop first.",
                Block.Busy => "Your last spin isn't finished.",
                _ => "You have no hero right now.",
            });
        var spin = desk.Session.Pending!;
        var outcome = _machine.Finish(player, desk.Session);
        Settled(player, spin, outcome);
        Tell(player.Slot, desk.Describe(spin, outcome));
    }

    [Command("scrap", Description = "Throw away one of your items, for no souls, to free its slot: /scrap extended magazine")]
    public void CmdScrap(CCitadelPlayerController player, params string[] item)
    {
        if (!Config.Enabled || !Config.AllowScrap) throw new CommandException("Scrapping is switched off.");
        var desk = DeskOf(player.Slot);
        var owned = _players[player.Slot]!.Items.Select(_machine.Pool.Find).OfType<PoolItem>().ToList();
        string wanted = string.Join(' ', item);
        var exact = owned.Where(i => i.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        var match = exact.Count == 1 ? exact : owned.Where(i => wanted != "" && i.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        if (match.Count != 1)
            throw new CommandException(owned.Count == 0 ? "You have nothing to scrap." : $"Which one? {string.Join(", ", (match.Count > 1 ? match : owned).Select(i => i.Name))}");
        if (!_machine.Scrap(_players[player.Slot]!, desk.Session, match[0].Id)) throw new CommandException("You can't scrap that right now.");
        Tell(player.Slot, $"Roulette: {match[0].Name} scrapped.");
    }

    [Command("roulette_status", Description = "What the roulette has done this session", Permission = Admin)]
    public void CmdStatus(Caller caller)
    {
        caller.Reply($"Roulette {(Config.Enabled ? "on" : "OFF")}: {_spins} spins, {_corrupted} Corrupted, {_refunds} refunded, {_blockedBuys} buys and {_blockedSells} sales refused.");
        foreach (var player in Players.GetAll().Where(p => !p.IsBot))
            caller.Reply($"  {player.PlayerName}: {_desks[player.Slot]?.Session.Spins ?? 0} spins, launcher {(UI.HasClientBootstrap(player.Slot) ? "yes" : "NO (chat only)")}");
    }

    [Command("roulette_selftest", Description = "Check on this server everything the mod relies on. Changes your hero: use an empty server.", Permission = Admin)]
    public void CmdSelfTest(CCitadelPlayerController player)
    {
        var target = _players[player.Slot] ??= new GamePlayer(player.Slot, () => Config);
        if (!target.HasHero) throw new CommandException("Pick a hero first.");
        SelfTest.Run(target, _machine.Pool, line => { Console.WriteLine($"[Roulette] {line}"); Chat.PrintToChat(player.Slot, line); });
    }

    // ---- what a desk needs ----

    void IStage.After(double seconds, Action action) => Timer.Once(seconds.Seconds(), action);

    void IStage.Sound(int slot, string name, float volume)
    {
        if (Config.Sounds) Sounds.Play(name, RecipientFilter.Single(slot), volume);
    }

    string? IStage.AbilityName(int slot, int ability) => _players[slot]?.AbilityName(ability);
    void IStage.Tell(int slot, string message) => Tell(slot, message);
    private static void Tell(int slot, string message) => Chat.PrintToChat(slot, message);

    void IStage.Settled(IPlayer player, Spin spin, Outcome outcome) => Settled(player, spin, outcome);

    private void Settled(IPlayer player, Spin spin, Outcome outcome)
    {
        _spins++;
        if (outcome == Outcome.Refunded) _refunds++;
        else if (spin.Corrupted) _corrupted++;

        string name = Players.FromSlot(player.Slot)?.PlayerName ?? "";
        _log.Write(new
        {
            time = DateTime.UtcNow, map = Server.MapName, player = name, steam = Permissions.GetSteamId64(player.Slot).ToString(), hero = player.Hero,
            draw = $"{spin.Item.Category} {spin.Price}".ToLowerInvariant(), item = spin.Item.Name, id = spin.Item.Id, corrupted = spin.Corrupted,
            result = outcome.ToString().ToLowerInvariant(), soulsLeft = player.Souls,
        });
        if (outcome == Outcome.Granted && spin.Corrupted && Config.AnnounceCorrupted)
            Chat.PrintToChatAll($"{name} rolled a CORRUPTED {spin.Item.Name}!");
    }
}
