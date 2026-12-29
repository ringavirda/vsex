using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using HarmonyLib;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.Compat;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace IronIndustryExpanded;

/// <summary>
/// Main mod system for Iron Industry Expanded: registers this assembly's blocks, items and
/// behaviors, the pipe network's chimney-vent strategy, and the Harmony patches for blast-mix.
/// </summary>
public class IronIndustryExpandedModSystem : ModSystem {
  private Harmony? _harmony;
  private EnumAppSide? _side;

  // In singleplayer the other side's instance holds the same patches; only this one's hold goes.
  public override void Dispose() {
    ReleaseHarmony();
    if (_side is { } side) {
      BlockStructures.Furnaces.LeaningWall.Clear(side);
      BlockStructures.Furnaces.LiningCourse.ClearCorners(side);
    }
    base.Dispose();
  }

  // Also run by a side start that throws: the game drops that system and never disposes it.
  private void ReleaseHarmony() {
    if (_harmony != null) {
      ExHarmony.UnpatchAll(Mod);
      _harmony = null;
    }
  }

  // Set tap cinder comes back by the heat: PuddlingCinderPerHeat for every HeatCinderUnits, a remainder lost.
  internal static void RegisterCinderRecovery() =>
    MetalRegistry.SetRecoveryCount(
      FettleItemDefinitions.MoltenCinderCode,
      units =>
        units
        * IiexValues.PuddlingCinderPerHeat
        / BlockStructures.Furnaces.PuddlingHearthLayout.HeatCinderUnits
    );

  public override void Start(ICoreAPI api) {
    _side = api.Side;
    BlockStructures.Crafting.DiagramTypes.Logger = api.Logger;
    ExpandedLib.Catalogues.JobRegistry.Shared.DefineSchema(
      new BlockStructures.Forming.PadworkSchema()
    );
    // Gameplay tunables from ex_values.json. Must run before any block entity is constructed.
    IiexValues.Load(api);
    BlockStructures.Furnaces.FuelBedText.SetBedDefaults();
    // The family's metal recovery-item default, read once at load.
    MetalRegistry.DefaultRecoveryFallback = new AssetLocation(
      IiexValues.MetalRecoveryFallback
    );
    RegisterCinderRecovery();
    // Drives the exlib RCC salvage ratio for the engines and boilers from the live config.
    ExpandedLib.Blocks.ExRccSettings.RegisterBrokenDropsRatio(
      Mod.Info.ModID,
      () => IiexValues.RccBrokenDropsRatio
    );
    ExpandedLib.Blocks.ExRccSettings.RegisterBrokenDropsLost(
      Mod.Info.ModID,
      BlockStructures.IiexBreakReturns.Lost
    );

    // Recipe-cost catalogue and profile, applied through ExRecipeProfiles.
    IiexRecipeValues.Load(api);
    ExRecipeProfiles.Register(
      new RecipeProfile {
        Code = Mod.Info.ModID,
        Catalogue = () => IiexRecipeValues.Recipes,
        Defaults = IiexRecipeConfig.DefaultCatalogue,
        GetLevel = () => IiexValues.RecipeLevel,
        SetLevel = level => IiexValues.Edit(c => c.RecipeLevel = level),
        SaveCatalogue = IiexRecipeValues.Save,
        Scales = IiexRecipeConfig.ScalesAtDerivedLevel,
      }
    );

    // Other mods' iron ore types are configured in assets/iiex/config/materialroles.json.

    // Harmony patches: blast-mix burn-to-slag on the vanilla coal pile, and the vanilla
    // chimney's look-at info for a chimney venting a pipe.
    _harmony = ExHarmony.PatchOnce(Mod, GetType().Assembly);

    // Pipe tier ratings, read live from config, keyed by BlockPipe's `tier` variant.
    RegisterPipeTiers();

    // Registers every attributed block/item/entity class and discovers code-first block definitions.
    EntityRegistry.RegisterAll(api, Mod, GetType().Assembly);

    // What iiex's machines make, and the findings of exlib's checks it ships knowingly.
    IiexChecks.Declare(
      Mod.Info.ModID,
      IronOreCompat.NamedOre(api.ModLoader.IsModEnabled)
    );

    // The Foundry's edges from the loaded patterns and the cupola's melt of their cast iron.
    ExpandedLib.Bills.BillSources.Register(
      "iiex:casting",
      new BlockStructures.Casting.CastingBillSource()
    );
    ExpandedLib.Bills.BillSources.Register(
      "iiex:screwplate",
      new Items.ScrewPlateBillSource()
    );
    ExpandedLib.Bills.BillSources.Register(
      "iiex:millfeed",
      new BlockStructures.Forming.MillFeedBillSource()
    );
    ExpandedLib.Bills.BillSources.Register(
      "iiex:coredrying",
      new BlockStructures.Forming.CoreDryBillSource()
    );
    ExpandedLib.Bills.BillSources.RegisterStation(
      "workbench",
      "iiex:crafting-workbench-*"
    );
    foreach (string table in new[] { "designtable", "ledger" })
      ExpandedLib.Bills.BillSources.RegisterFrame(
        $"iiex:crafting-{table}-*",
        "iiex:crafting-officetable-n"
      );
    foreach (string brick in BlockStructures.Furnaces.BandedBrick.Bricks)
      ExpandedLib.Bills.BillSources.RegisterWorkedBlock(
        BlockStructures.Furnaces.BandedBrick.PlacedCode(brick)
      );
    foreach (string brick in BlockStructures.Furnaces.BandedBrick.CommonBricks)
      foreach (
        string kind in new[]
        {
        BlockStructures.Furnaces.BandedBrick.Lined,
        BlockStructures.Furnaces.BandedBrick.LinedCorner,
        BlockStructures.Furnaces.BandedBrick.LinedFace,
        }
      )
        ExpandedLib.Bills.BillSources.RegisterFinishedBlock(
          $"iiex:bandedbrick-{kind}-{brick}-*",
          BlockStructures.Furnaces.BandedBrick.PlacedCode(brick)
        );
    ExpandedLib.Bills.BillSources.RegisterFittings(
      "iiex:furnace-coldblasthearth-*",
      [
        .. BlockStructures.Furnaces.LiningBill.Inputs(
          BlockStructures.Furnaces.LiningFurnace.Blast,
          BlockStructures.Furnaces.LiningFurnace.BlastHearths[0]
        ),
        .. BlockStructures.Furnaces.ColdBlastTopLayout.Irons(),
      ]
    );
    ExpandedLib.Bills.BillSources.RegisterFittings(
      "iiex:furnace-cupolahearth-*",
      [
        .. BlockStructures.Furnaces.LiningBill.Inputs(
          BlockStructures.Furnaces.LiningFurnace.Cupola,
          BlockStructures.Furnaces.LiningFurnace.CupolaHearths[0],
          BlockStructures.Furnaces.LiningFurnace.CupolaTops[0]
        ),
        .. BlockStructures.Furnaces.CupolaBill.Irons(),
      ]
    );
    ExpandedLib.Bills.BillSources.RegisterFittings(
      "iiex:furnace-puddlinghearth-*",
      [
        .. BlockStructures.Furnaces.PuddlingCasingBill.Inputs(),
        .. BlockStructures.Furnaces.LiningBill.Inputs(
          BlockStructures.Furnaces.LiningFurnace.PuddlingFeet[0],
          BlockStructures.Furnaces.LiningFurnace.PuddlingHearths[0],
          BlockStructures.Furnaces.LiningFurnace.PuddlingFireboxes[0]
        ),
        .. BlockStructures.Furnaces.PuddlingChimneyBill.Inputs(),
      ]
    );
    ExpandedLib.Bills.BillSources.RegisterMelt(
      BlockStructures.Furnaces.CupolaBill.CastIron,
      BlockStructures.Furnaces.CupolaBill.Shared
    );
    ExpandedLib.Bills.BillSources.RegisterName(
      BlockStructures.Furnaces.CupolaBill.CastIron,
      "iiex:metal-castiron"
    );
    ExpandedLib.Bills.BillSources.RegisterName(
      "game:stone-*",
      "iiex:bill-stone"
    );

    // The route, casting and die job sources and the progress readers behind the item lines and the handbook list.
    Text.IiexProcessText.Register(ProcessText.Shared, api.World);

    // Replaces the "pipe" network type only; Industry registers molten and mpenergy in its own Start.
    var netManager = api.ModLoader.GetModSystem<BlockNetworkModSystem>();
    netManager.ReplaceNetworkType(
      "pipe",
      () =>
        new PipeNetwork(
          netManager,
          new ChimneyVent(() => IiexValues.ChimneyGasDrawRate)
        )
    );
  }

  /// <summary>Registers the riveted and cast pipe tiers' burst pressure, throughput (air separately), flanged joint and flow bores
  /// in <see cref="BlockPipe"/> and <see cref="FlowBores"/>. Start and the test seeds call it, so a registration made from this
  /// assembly replaces an earlier one without a warning.</summary>
  internal static void RegisterPipeTiers() {
    BlockPipe.RegisterBurst(
      BlockPipe.RivetedTier,
      () => 1f + IiexValues.RivetedPipeBurstPressure
    );
    BlockPipe.RegisterThroughput(
      BlockPipe.RivetedTier,
      () => IiexValues.RivetedPipeThroughput
    );
    BlockPipe.RegisterThroughput(
      BlockPipe.RivetedTier,
      "Air",
      () => IiexValues.RivetedPipeAirThroughput
    );
    BlockPipe.RegisterJoint(BlockPipe.RivetedTier, BlockPipe.FlangedJoint);
    BlockPipe.RegisterBurst(
      BlockPipe.CastTier,
      () => 1f + IiexValues.CastPipeBurstPressure
    );
    BlockPipe.RegisterThroughput(
      BlockPipe.CastTier,
      () => IiexValues.CastPipeThroughput
    );
    BlockPipe.RegisterThroughput(
      BlockPipe.CastTier,
      "Air",
      () => IiexValues.CastPipeAirThroughput
    );
    BlockPipe.RegisterJoint(BlockPipe.CastTier, BlockPipe.FlangedJoint);
    RegisterFlowBores();
  }

  // Working pressures are absolute atm; the burst pressure follows the 1.25 rule on the gauge value.
  private static void RegisterFlowBores() {
    RegisterFlowBore(
      BlockPipe.RivetedTier,
      "main",
      0.25,
      2.5,
      6,
      0.025,
      25,
      0.004
    );
    RegisterFlowBore(BlockPipe.CastTier, "main", 0.25, 5, 4, 0.03, 90, 0.015);
    RegisterFlowBore(
      BlockPipe.CastTier,
      "small",
      0.076,
      8,
      3,
      0.03,
      19.5,
      0.010
    );
  }

  private static void RegisterFlowBore(
    string tier,
    string boreClass,
    double boreMetres,
    double workingAtm,
    int span,
    double friction,
    double wallKgPerMetre,
    double wallMetres
  ) =>
    FlowBores.Register(
      tier,
      boreClass,
      boreMetres,
      workingAtm,
      FlowBore.BurstFor(workingAtm),
      span,
      friction,
      BlockPipe.FlangedJoint,
      wallKgPerMetre,
      wallMetres
    );

  public override void AssetsFinalize(ICoreAPI api) {
    base.AssetsFinalize(api);
    IiexChecks.DeclareCasts(Mod.Info.ModID);
    CasingIrons.Attach(api);
    BlockStructures.Furnaces.CastIronParts.Attach(api);
    AnvilRods.Attach(api);
    BlockStructures.Casting.CollectibleBehaviorPatternPourInfo.Attach(api);
    BlockStructures.Crafting.WorkedStepShapes.Attach(api);
    // Server-side only; validates roll sets at load.
    if (api.Side != EnumAppSide.Server)
      return;

    // Validates the mill's roll-gap sequences at load.
    foreach (
      string error in BlockStructures.Forming.RollSetValidation.Validate(
        api.World.Collectibles
      )
    )
      api.Logger.Error("[iiex] invalid roll set - " + error);

    // Warns of two blocks that name one pit of a diagram.
    BlockStructures.Casting.FlaskPits.Of(api.World);
  }

  public override void StartClientSide(ICoreClientAPI api) {
    try {
      ExCreativeTabs.EnsureTab(Mod.Info.ModID);
      ExCreativeTabs.EnsureTab(IiexCreativeTabs.PartsTab);
      ExCreativeTabs.EnsureTab(IiexCreativeTabs.PatternsTab);

      // Registers iiex's display preferences and their sub-commands; exlib owns load/persist/apply.
      Text.MetalNamesPreference.Api = api;
      PreferenceRegistry.RegisterAll(api, Mod, GetType().Assembly);
      CommandRegistry.RegisterAll(api, Mod, GetType().Assembly);

      BlockStructures.OreProcessing.BedStockTextures.Register(api);
      api.Event.LevelFinalize += () =>
        BlockStructures.Crafting.WorkedStepShapes.Attach(api);
    } catch {
      ReleaseHarmony();
      throw;
    }
  }

  public override void StartServerSide(ICoreServerAPI api) {
    try {
      // Server-side sub-commands; the recipe-cost level is applied centrally through ExRecipeProfiles.
      CommandRegistry.RegisterAll(api, Mod, GetType().Assembly);

      // In-hand mold safety: spills a filled mold moved from the active hand, burns a bare hand on a hot one.
      // Covers iiex cast molds always; vanilla clay molds only when EnhanceVanillaMolds is on.
      RegisterSlotSpill(api);
      api.Event.RegisterGameTickListener(_ => OnMoldServerTick(api), 1000);
    } catch {
      ReleaseHarmony();
      throw;
    }
  }

  #region Mold safety (spill / burn)

  /// <summary>Subscribes the spill of a filled mold left in the hotbar slot a player changes away from.</summary>
  internal static void RegisterSlotSpill(ICoreServerAPI api) =>
    api.Event.AfterActiveSlotChanged += (player, ev) =>
      OnAfterActiveSlotChanged(api, player, ev);

  private static void OnMoldServerTick(ICoreServerAPI api) {
    foreach (var p in api.World.AllOnlinePlayers) {
      if (p is not IServerPlayer player || player.Entity?.Alive != true)
        continue;

      var invManager = player.InventoryManager;
      if (invManager == null)
        continue;

      ItemSlot? activeSlot = invManager.ActiveHotbarSlot;

      BurnIfHoldingHotMold(api, player, activeSlot);

      foreach (var inv in invManager.InventoriesOrdered)
        SpillMoltenMolds(inv, activeSlot, api, player);

      foreach (var inv in invManager.OpenedInventories)
        SpillMoltenMolds(inv, activeSlot, api, player);
    }
  }

  private static void SpillMoltenMolds(
    IInventory inv,
    ItemSlot? activeSlot,
    ICoreServerAPI api,
    IServerPlayer player
  ) {
    if (inv == null || inv.ClassName == GlobalConstants.creativeInvClassName)
      return;

    foreach (var slot in inv)
      if (slot != activeSlot)
        MoltenMoldSpill.SpillIfMolten(
          slot,
          api.World,
          player,
          MoltenSpill.FeetCell(api.World, player.Entity.Pos)
        );
  }

  private static void BurnIfHoldingHotMold(
    ICoreServerAPI api,
    IServerPlayer player,
    ItemSlot? activeSlot
  ) {
    var stack = activeSlot?.Itemstack;
    if (stack == null || !MoltenMoldSpill.IsHandledMold(stack.Block))
      return;

    var (contents, fill) = MoltenContents.Read(
      stack,
      MoltenContents.MoldUnitsKey,
      api.World
    );
    if (contents?.Collectible == null || fill <= 0)
      return;

    float temp = contents.Collectible.GetTemperature(api.World, contents);
    if (temp < IiexValues.MoldBurnMinTemperature || HasHandProtection(player))
      return;

    player.Entity.ReceiveDamage(
      new DamageSource {
        Source = EnumDamageSource.Block,
        Type = EnumDamageType.Fire,
      },
      1f
    );
  }

  private static bool HasHandProtection(IServerPlayer player) {
    var charInv = player.InventoryManager?.GetOwnInventory(
      GlobalConstants.characterInvClassName
    );
    int handSlot = (int)EnumCharacterDressType.Hand;
    if (charInv == null || handSlot >= charInv.Count)
      return false;

    string? path = charInv[handSlot]?.Itemstack?.Collectible?.Code?.Path;
    return path
      is "clothes-hand-heavy-leather-gloves"
        or "clothes-nadiya-hand-blacksmith";
  }

  private static void OnAfterActiveSlotChanged(
    ICoreServerAPI api,
    IServerPlayer player,
    ActiveSlotChangeEventArgs ev
  ) {
    var hotbar = player.InventoryManager?.GetHotbarInventory();
    if (hotbar == null || ev.FromSlot < 0 || ev.FromSlot >= hotbar.Count)
      return;

    MoltenMoldSpill.SpillIfMolten(
      hotbar[ev.FromSlot],
      api.World,
      player,
      MoltenSpill.FeetCell(api.World, player.Entity.Pos)
    );
  }

  #endregion
}
