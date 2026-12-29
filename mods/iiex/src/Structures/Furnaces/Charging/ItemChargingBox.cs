using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Materials;
using ExpandedLib.Registries;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Furnaces.Charging;

/// <summary>
/// The hand-carried measure that tips one load of one material into a charging door: 12 items of coke or burden, or
/// a quarter of the cupola's metal block in units. The load rides on the stack as an attribute.
/// </summary>
[ItemRegister]
public class ItemChargingBox : Item, IExItemDefProvider {
  /// <summary>The item code, without a domain.</summary>
  public const string Code = "chargingbox";

  /// <summary>Items in a full box of coke, burden or anything that declares no <c>materialUnits</c>.</summary>
  public const int ItemMeasure = 12;

  private const string LoadKey = "load";
  private const string MixKey = "mix";
  private const string UnitsKey = "materialUnits";

  /// <summary>Metal units in a full box of metal: a quarter of the cupola's metal block. Live config.</summary>
  public static int MetalMeasure =>
    IiexValues.CupolaChargeMetalUnitsPerBlock / 4;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ExItemDef
        .Create(domain, Code, $"charging/{Code}")
        .Class<ItemChargingBox>()
        .Shape($"iiex:item/{Code}")
        .Texture("iron5", "game:block/metal/sheet-plain/iron5")
        .Texture("iron3", "game:block/metal/riveted/iron3")
        .Texture("load", "game:block/coal/orecoalmix")
        .MaxStackSize(1)
        .MaterialDensity(900)
        .Views(
          ItemViewKind.Bulk,
          grips: (new Vec3d(12.7, 4.85, 8), new Vec3d(3.3, 4.85, 8))
        )
        .HeldTpIdleAnimation("iiex-boxcarry")
        .HeldRightReadyAnimation("iiex-boxcarry")
        .TpHandTransform(
          -0.4235,
          -0.2959,
          -0.1056,
          -76.14,
          -159.13,
          83.42,
          0.5,
          0.3031,
          0.5,
          1.2754
        )
        .CreativeCommon("*"),
    ];

  /// <summary>Whether <paramref name="stack"/> is the iiex charging box.</summary>
  public static bool IsBox(ItemStack? stack) =>
    stack?.Collectible?.Code is { Domain: "iiex", Path: Code };

  /// <summary>Whether <paramref name="item"/> is the iiex charging box item.</summary>
  public static bool IsBoxItem(Item? item) =>
    item?.Code is { Domain: "iiex", Path: Code };

  /// <summary>Whether the box takes <paramref name="stack"/> as stock: burden, a fuel, or furnace scrap.</summary>
  public static bool IsStock(ItemStack? stack) =>
    Burden.Is(stack)
    || BlockEntityFurnaceCore.IsFuelStack(stack)
    || MaterialRoleRegistry.IsRole(Roles.Scrap, stack);

  /// <summary>The load <paramref name="box"/> holds, or null when it is empty; a copy.</summary>
  public static ItemStack? LoadOf(IWorldAccessor world, ItemStack? box) {
    ItemStack? load = box
      ?.Attributes?.GetItemstack(LoadKey)
      ?.Clone()
      .ResolvedOrDropped(world, LoadKey);
    return load == null || load.StackSize <= 0 ? null : load;
  }

  /// <summary>Every load <paramref name="box"/> holds, the first filled first; copies. A box of metal holds
  /// one load a form of scrap; any other box holds one.</summary>
  public static List<ItemStack> LoadsOf(IWorldAccessor world, ItemStack? box) {
    var loads = new List<ItemStack>();
    if (LoadOf(world, box) is not { } first)
      return loads;
    loads.Add(first);
    if (box?.Attributes?.GetTreeAttribute(MixKey) is { } mix)
      foreach (var (_, attribute) in mix) {
        ItemStack? more = (attribute as ItemstackAttribute)
          ?.value?.Clone()
          .ResolvedOrDropped(world, MixKey);
        if (more != null && more.StackSize > 0)
          loads.Add(more);
      }
    return loads;
  }

  /// <summary>What every load of <paramref name="box"/> counts against its measure, in items or metal units.</summary>
  public static int MeasuredIn(IWorldAccessor world, ItemStack? box) =>
    LoadsOf(world, box).Sum(Measured);

  /// <summary>Metal units one item of <paramref name="stack"/> counts against the measure: a cast iron part's
  /// units in <see cref="CastIronParts"/>, else its <c>materialUnits</c>, or for scrap that declares none, its smelted share of an ingot; 0 for an item the box
  /// counts whole.</summary>
  public static int UnitsPerItem(ItemStack stack) {
    if (stack.Collectible is not { } item)
      return 0;
    if (CastIronParts.UnitsOf(stack) is > 0 and var cast)
      return cast;
    if (item.Attributes?[UnitsKey].AsInt(0) is > 0 and var declared)
      return declared;
    int ratio = item.CombustibleProps?.SmeltedRatio ?? 0;
    return ratio > 0 && MaterialRoleRegistry.IsRole(Roles.Scrap, stack)
      ? System.Math.Max(1, BlisterBreaking.IngotUnits / ratio)
      : 0;
  }

  /// <summary>What <paramref name="load"/> counts against its measure: its items, or its metal units.</summary>
  public static int Measured(ItemStack load) =>
    load.StackSize * (UnitsPerItem(load) is > 0 and var units ? units : 1);

  /// <summary>The measure a box of <paramref name="load"/>'s material fills to.</summary>
  public static int MeasureOf(ItemStack load) =>
    UnitsPerItem(load) > 0 ? MetalMeasure : ItemMeasure;

  /// <summary>The first load of <paramref name="box"/> when the box holds its measure, else null; a copy.</summary>
  public static ItemStack? FullLoad(IWorldAccessor world, ItemStack? box) =>
    FullLoads(world, box) is [var first, ..] ? first : null;

  /// <summary>Every load of <paramref name="box"/> when the box holds its measure, else null; copies.</summary>
  public static List<ItemStack>? FullLoads(
    IWorldAccessor world,
    ItemStack? box
  ) =>
    LoadsOf(world, box) is { Count: > 0 } loads
    && loads.Sum(Measured) >= MeasureOf(loads[0])
      ? loads
      : null;

  /// <summary>The sound of putting <paramref name="load"/> down in a box: vanilla's ingot pile for metal, its coal
  /// pile for coke, burden and other fuel.</summary>
  public static AssetLocation FillSound(ItemStack load) =>
    UnitsPerItem(load) > 0 ? ExSounds.Ingot : IiexSounds.CharcoalPile;

  /// <summary>Empties <paramref name="box"/>.</summary>
  public static void Empty(ItemStack box) {
    box.Attributes.RemoveAttribute(LoadKey);
    box.Attributes.RemoveAttribute(MixKey);
  }

  /// <summary>How many items of <paramref name="incoming"/> <paramref name="box"/> takes now: up to its measure,
  /// when it is empty or holds the same material (for burden, the same grade band).</summary>
  /// <param name="failure">The in-game error code, under <c>game:ingameerror-{code}</c>, when the room is 0: the
  /// stack is not stock, is not what the box holds, or the box is full. Null otherwise.</param>
  public static int RoomFor(
    IWorldAccessor world,
    ItemStack box,
    ItemStack? incoming,
    out string? failure
  ) {
    failure = null;
    if (!IsStock(incoming)) {
      failure =
        CastIronParts.UnitsOf(incoming) > 0
          ? "iiex-chargingbox-castpart"
          : "iiex-chargingbox-notstock";
      return 0;
    }

    List<ItemStack> loads = LoadsOf(world, box);
    bool metal = UnitsPerItem(incoming!) > 0;
    if (
      loads.Count > 0
      && (
        metal
          ? loads.Any(l => UnitsPerItem(l) <= 0)
          : loads[0].Collectible != incoming!.Collectible
            || !Burden.SameGrade(loads[0], incoming)
      )
    ) {
      failure = "iiex-chargingbox-othermaterial";
      return 0;
    }

    int per = UnitsPerItem(incoming!) is > 0 and var units ? units : 1;
    int room = (MeasureOf(incoming!) - loads.Sum(Measured)) / per;
    if (room <= 0)
      failure = "iiex-chargingbox-full";
    return System.Math.Max(0, room);
  }

  /// <summary>Sends the player the refusal <paramref name="failure"/> of <see cref="RoomFor"/> or
  /// <see cref="Fill"/>; the other-material line names what <paramref name="box"/> holds.</summary>
  public static void Refuse(
    IWorldAccessor world,
    ItemStack box,
    IPlayer? player,
    string failure
  ) {
    if (player is not IServerPlayer server)
      return;
    server.SendIngameError(
      failure,
      // exlib's taking refusals have their lines under game:placefailure-, not game:ingameerror-.
      failure.StartsWith("exlib-")
        ? Lang.GetL(server.LanguageCode, "game:placefailure-" + failure)
        : null,
      LoadOf(world, box)?.GetName() ?? ""
    );
  }

  /// <summary>Moves whole items from <paramref name="from"/> into <paramref name="box"/> until it holds its measure
  /// or the stack runs out; server side. A box holds one material: the same item and burden grade band; burden
  /// of another stamp in the band joins at the weighted grade. A box of metal takes any mix of scrap by units, an
  /// item at a time, and stops at the item that would pass its measure.</summary>
  /// <param name="failure">The in-game error code, under <c>game:ingameerror-{code}</c>, when nothing moved:
  /// the stack is not stock, is not what the box holds, or the box is full. Null when something moved.</param>
  /// <returns>Items moved.</returns>
  public static int Fill(
    IWorldAccessor world,
    ItemStack box,
    ItemSlot from,
    out string? failure
  ) {
    ItemStack? incoming = from.Itemstack;
    int room = RoomFor(world, box, incoming, out failure);
    int take = System.Math.Min(from.StackSize, room);
    if (take <= 0)
      return 0;

    List<ItemStack> loads = LoadsOf(world, box);
    int at = loads.FindIndex(l =>
      l.Collectible == incoming!.Collectible && Burden.SameGrade(l, incoming)
    );
    ItemStack stored = at >= 0 ? loads[at] : incoming!.Clone();
    if (at >= 0 && Burden.Is(stored))
      Burden.Blend(stored, stored.StackSize, incoming!, take);
    stored.StackSize = (at >= 0 ? stored.StackSize : 0) + take;
    if (at < 0)
      loads.Add(stored);
    Store(box, loads);
    from.TakeOut(take);
    from.MarkDirty();
    return take;
  }

  private static void Store(ItemStack box, List<ItemStack> loads) {
    Empty(box);
    box.Attributes.SetItemstack(LoadKey, loads[0]);
    if (loads.Count == 1)
      return;
    var mix = new TreeAttribute();
    for (int i = 1; i < loads.Count; i++)
      mix.SetItemstack(i.ToString(), loads[i]);
    box.Attributes[MixKey] = mix;
  }

  /// <summary>Whether <paramref name="be"/> is a ground storage holding whole pigs.</summary>
  internal static bool IsPigPile(BlockEntity? be) =>
    be is BlockEntityGroundStorage ground
    && ground.Inventory[0].Itemstack?.Collectible.Code
      is { Domain: "iiex", Path: ItemPig.Code };

  // Null when the box takes from no such pile.
  private static ItemSlot? PileSlot(BlockEntity? be) =>
    be switch {
      BlockEntityCoalPile coal => coal.inventory[0],
      BlockEntityGroundStorage ground when IsPigPile(ground) =>
        ground.Inventory[0],
      _ => null,
    };

  private static bool SamePile(BlockEntity? be, BlockEntity? clicked) =>
    PileSlot(be) != null && be!.GetType() == clicked?.GetType();

  private static BlockPos TopOfPiles(
    IBlockAccessor blocks,
    BlockPos pos,
    BlockEntity? clicked
  ) {
    BlockPos at = pos.Copy();
    while (SamePile(blocks.GetBlockEntity(at.UpCopy()), clicked))
      at.Up();
    return at;
  }

  /// <summary>Takes from the column of vanilla coal piles, or of ground piles of pigs, at <paramref name="pos"/>
  /// into <paramref name="box"/> up to its measure, top pile first; a pile taken empty becomes air as when taken by
  /// hand. The walk ends at a ground pile locked or reinforced against the player. Server side.</summary>
  /// <param name="failure">The in-game error code when nothing moved, as <see cref="Fill"/>, or that of
  /// <see cref="BlockLock.TakingRefusal"/>, whose line is <c>game:placefailure-{code}</c>.</param>
  /// <param name="player">The player taking, who swings the hand and is left out of the sound the server
  /// plays; null plays it to everyone and asks no lock or reinforcement.</param>
  /// <returns>Items moved; 0 when the pile does not hold stock the box takes or gives it to no such
  /// player.</returns>
  public static int TakeFromPile(
    IWorldAccessor world,
    ItemStack box,
    BlockPos pos,
    out string? failure,
    IPlayer? player = null
  ) {
    failure = null;
    IBlockAccessor blocks = world.BlockAccessor;
    BlockEntity? clicked = blocks.GetBlockEntity(pos);
    BlockPos at = TopOfPiles(blocks, pos, clicked);

    int moved = 0;
    AssetLocation? sound = null;
    for (; SamePile(blocks.GetBlockEntity(at), clicked); at.Down()) {
      BlockEntity pile = blocks.GetBlockEntity(at)!;
      if (pile is BlockEntityCoalPile { IsBurning: true }) {
        failure = "iiex-chargingbox-burning";
        break;
      }
      if (Barred(world, pile, at, player) is { } barred) {
        failure = barred;
        break;
      }
      ItemSlot slot = PileSlot(pile)!;
      ItemStack? stock = slot.Itemstack?.Clone();
      int got = Fill(world, box, slot, out failure);
      moved += got;
      if (got > 0)
        sound = FillSound(stock!);
      if (slot.Empty)
        blocks.SetBlock(0, at);
      else if (got > 0 && pile is BlockEntityGroundStorage ground) {
        // Rebuilds the pile's collision box for its new height.
        ground.DetermineStorageProperties(null);
        blocks.TriggerNeighbourBlockUpdate(at);
      }
      pile.MarkDirty();
      if (got == 0)
        break;
    }
    if (sound != null) {
      failure = null;
      HandFeedback.Play(world, player, sound, pos);
    }
    return moved;
  }

  /// <summary>Whether the pile column at <paramref name="pos"/> holds stock <paramref name="box"/> takes now, as
  /// <see cref="TakeFromPile"/> would find it for <paramref name="player"/>; reads only, for the client.</summary>
  public static bool PileHasStock(
    IWorldAccessor world,
    ItemStack box,
    BlockPos pos,
    IPlayer? player = null
  ) => PileStock(world, box, pos, player) != null;

  private static string? Barred(
    IWorldAccessor world,
    BlockEntity pile,
    BlockPos at,
    IPlayer? player
  ) =>
    pile is BlockEntityGroundStorage && player != null
      ? BlockLock.TakingRefusal(world, player, at)
      : null;

  private static ItemStack? PileStock(
    IWorldAccessor world,
    ItemStack box,
    BlockPos pos,
    IPlayer? player
  ) {
    IBlockAccessor blocks = world.BlockAccessor;
    BlockEntity? clicked = blocks.GetBlockEntity(pos);
    BlockPos at = TopOfPiles(blocks, pos, clicked);
    for (; SamePile(blocks.GetBlockEntity(at), clicked); at.Down()) {
      BlockEntity pile = blocks.GetBlockEntity(at)!;
      if (Barred(world, pile, at, player) != null)
        break;
      ItemStack? stock = PileSlot(pile)!.Itemstack;
      if (
        pile is not BlockEntityCoalPile { IsBurning: true }
        && RoomFor(world, box, stock, out _) > 0
      )
        return stock;
    }
    return null;
  }

  public override void OnHeldInteractStart(
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection blockSel,
    EntitySelection entitySel,
    bool firstEvent,
    ref EnumHandHandling handling
  ) {
    // Ahead of base: the box's GroundStorable behaviour would lay it in a ground pile instead.
    IWorldAccessor world = byEntity.World;
    if (
      slot.Itemstack is { } held
      && byEntity.Controls.ShiftKey
      && BlockChargingBoxPlaced.Target(world, blockSel) is { } ground
    ) {
      handling = EnumHandHandling.PreventDefault;
      IPlayer? placer = (byEntity as EntityPlayer)?.Player;
      if (
        placer != null
        && !(
          world.Claims.TryAccess(
            placer,
            blockSel.Position,
            EnumBlockAccessFlags.BuildOrBreak
          )
          && world.Claims.TryAccess(
            placer,
            ground,
            EnumBlockAccessFlags.BuildOrBreak
          )
        )
      )
        return;
      if (world.Side == EnumAppSide.Server) {
        BlockChargingBoxPlaced.Place(world, ground, held, placer, blockSel);
        slot.TakeOut(1);
        slot.MarkDirty();
      }
      return;
    }
    base.OnHeldInteractStart(
      slot,
      byEntity,
      blockSel,
      entitySel,
      firstEvent,
      ref handling
    );
    if (
      slot.Itemstack is { } carried
      && blockSel != null
      && !byEntity.Controls.ShiftKey
      && (
        world.BlockAccessor.GetBlock(blockSel.Position) is BlockCoalPile
        || IsPigPile(world.BlockAccessor.GetBlockEntity(blockSel.Position))
      )
    ) {
      handling = EnumHandHandling.PreventDefault;
      var player = (byEntity as EntityPlayer)?.Player;
      if (
        !world.Claims.TryAccess(
          player,
          blockSel.Position,
          EnumBlockAccessFlags.Use
        )
      )
        return;
      if (world.Side != EnumAppSide.Server) {
        if (PileStock(world, carried, blockSel.Position, player) is { } stock)
          HandFeedback.Play(world, player, FillSound(stock), blockSel.Position);
        return;
      }
      if (
        TakeFromPile(
          world,
          carried,
          blockSel.Position,
          out string? refusal,
          player
        ) > 0
      )
        slot.MarkDirty();
      else if (refusal != null)
        Refuse(world, carried, player, refusal);
      return;
    }
    if (
      slot.Itemstack is not { } box
      || byEntity.LeftHandItemSlot is not { Empty: false } off
      || FullLoad(world, box) != null
    )
      return;

    handling = EnumHandHandling.PreventDefault;
    IPlayer? filling = (byEntity as EntityPlayer)?.Player;
    AssetLocation sound = FillSound(off.Itemstack);
    if (world.Side != EnumAppSide.Server) {
      if (RoomFor(world, box, off.Itemstack, out _) > 0)
        HandFeedback.Play(world, filling, sound, byEntity.Pos.AsBlockPos);
      return;
    }
    if (Fill(world, box, off, out string? failure) > 0) {
      slot.MarkDirty();
      HandFeedback.Play(world, filling, sound, byEntity.Pos.AsBlockPos);
    } else if (failure != null)
      Refuse(world, box, filling, failure);
  }

  public override void GetHeldItemInfo(
    ItemSlot inSlot,
    StringBuilder dsc,
    IWorldAccessor world,
    bool withDebugInfo
  ) {
    base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
    if (LoadOf(world, inSlot.Itemstack) is not { } load) {
      dsc.AppendLine(Lang.Get("iiex:chargingbox-empty", ItemMeasure));
      return;
    }
    dsc.AppendLine(HoldsLine(world, inSlot.Itemstack, load));
  }

  /// <summary>The line naming what <paramref name="box"/> holds against its measure; <paramref name="load"/> is its first load.</summary>
  public static string HoldsLine(
    IWorldAccessor world,
    ItemStack? box,
    ItemStack load
  ) =>
    LoadsOf(world, box).Count > 1
      ? Lang.Get(
        "iiex:chargingbox-holds-mix",
        MeasuredIn(world, box),
        MeasureOf(load)
      )
      : Lang.Get(
        UnitsPerItem(load) > 0
          ? "iiex:chargingbox-holds-units"
          : "iiex:chargingbox-holds-items",
        Measured(load),
        MeasureOf(load),
        load.GetName()
      );

  public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot) =>
    [
      .. base.GetHeldInteractionHelp(inSlot) ?? [],
      new WorldInteraction
      {
        ActionLangCode = "iiex:chargingbox-help-place",
        MouseButton = EnumMouseButton.Right,
        HotKeyCode = "shift",
      },
      new WorldInteraction
      {
        ActionLangCode = "iiex:chargingbox-help-fill",
        MouseButton = EnumMouseButton.Right,
      },
      new WorldInteraction
      {
        ActionLangCode = "iiex:chargingbox-help-pile",
        MouseButton = EnumMouseButton.Right,
      },
    ];

  private readonly Dictionary<string, MultiTextureMeshRef> _heaped = [];

  public override void OnModifiedInInventorySlot(
    IWorldAccessor world,
    ItemSlot slot,
    ItemStack extractedStack = null!
  ) {
    base.OnModifiedInInventorySlot(world, slot, extractedStack);
    if (world.Api is ICoreClientAPI capi && slot.Itemstack != null)
      ChargingBoxHeap.Prepare(
        capi.ItemTextureAtlas,
        LoadOf(world, slot.Itemstack)
      );
  }

  public override void OnBeforeRender(
    ICoreClientAPI capi,
    ItemStack itemstack,
    EnumItemRenderTarget target,
    ref ItemRenderInfo renderinfo
  ) {
    base.OnBeforeRender(capi, itemstack, target, ref renderinfo);
    if (LoadOf(capi.World, itemstack) is not { } load)
      return;
    string key = ChargingBoxHeap.KeyOf(load);
    if (!_heaped.TryGetValue(key, out MultiTextureMeshRef? heaped)) {
      MeshData? mesh = ChargingBoxHeap.Mesh(
        capi,
        capi.ItemTextureAtlas,
        capi.Tesselator.GetTextureSource(this),
        load
      );
      if (mesh == null)
        return;
      heaped = _heaped[key] = capi.Render.UploadMultiTextureMesh(mesh);
    }
    renderinfo.ModelRef = heaped;
  }

  public override void OnUnloaded(ICoreAPI api) {
    foreach (MultiTextureMeshRef heaped in _heaped.Values)
      heaped.Dispose();
    _heaped.Clear();
    base.OnUnloaded(api);
  }
}
