using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Motion;
using ExpandedLib.Registries;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Crafting.CastAnvil;

/// <summary>
/// The cast anvil's entity: vanilla's anvil with its face at <see cref="BlockCastAnvil.FaceHeight"/>, a block
/// state that is swapped in place when a face is fitted or knocked out, and, on a bare anvil, the seated plate
/// and the loose key.
/// </summary>
[BlockEntityRegister]
public class BlockEntityCastAnvil
  : BlockEntityAnvil,
    ICraftStation,
    IControlStates {
  private static readonly AccessTools.FieldRef<
    BlockEntityAnvil,
    float
  > VoxYOff = AccessTools.FieldRefAccess<BlockEntityAnvil, float>("voxYOff");

  private static readonly AccessTools.FieldRef<
    BlockEntityAnvil,
    MeshData
  > CurrentMesh = AccessTools.FieldRefAccess<BlockEntityAnvil, MeshData>(
    "currentMesh"
  );

  /// <summary>The verb a held hammer is carrying out.</summary>
  public enum HoldVerb {
    None,
    Drive,
    KnockOut,
  }

  /// <summary>The face plate seated on a bare anvil, or null.</summary>
  public ItemStack? Plate { get; private set; }

  /// <summary>The loose key of a bare anvil, or null. Only a seated plate takes a key.</summary>
  public ItemStack? Key { get; private set; }

  /// <summary>Whether a bare anvil holds a loose key, which a hammer then drives.</summary>
  public bool KeyLoose => Key != null;

  /// <summary>Hides the key of a bare anvil that holds none.</summary>
  public ControlState? StateOf(string controlId) =>
    controlId != BlockCastAnvil.KeyControl ? null
    : Block is BlockCastAnvil { IsFaced: false } && !KeyLoose
      ? ControlState.Hidden
    : ControlState.Shown;

  /// <summary>The verb a held hammer is carrying out; not saved.</summary>
  public HoldVerb Holding { get; private set; }

  /// <summary>The blows dealt in the current hold; not saved.</summary>
  public int Blows { get; set; }

  /// <summary>The piece on the horn, on every state of the anvil; not part of an inventory, so nothing but this
  /// entity reaches it.</summary>
  public ItemSlot HornSlot { get; } = new DummySlot();

  /// <summary>Horn midpoint along x, in voxels.</summary>
  private const float HornX = 21f;

  /// <summary>Height of the horn's top, which the piece's lowest point rests at, in voxels.</summary>
  private const float RestY = 10.75f;

  private readonly BEBehaviorMotion _motion;

  private readonly MotionHeat _hornHeat = new();

  // What the horn's attachment was made from, and the attachment.
  private (Item?, float) _hornFrom;
  private IReadOnlyList<MotionAttachment> _hornCarried = [];

  private GuiDialogBlockEntityRecipeSelector? _picker;

  /// <summary>The slot index of <see cref="HornSlot"/> in a <see cref="CraftOrder"/>.</summary>
  public const int HornOrderSlot = 0;

  /// <summary>Every horn route: the blank laid in <see cref="HornSlot"/>, no button (the anvil has no window; the
  /// blows are the work), the part coming out of the same slot.</summary>
  /// <param name="world">The world the horn's jobs resolve in.</param>
  /// <returns>One order per loaded horn route whose part resolves, named by its job id, in load order.</returns>
  public IReadOnlyList<CraftOrder> Orders(IWorldAccessor world) =>
    [
      .. JobRegistry
        .Shared.JobsOf(HornRoutes.Machine)
        .Select(j => JobRegistry.Shared.Resolved(j, world))
        .Where(r => r.Output.ResolvedItemStack != null)
        .Select(r => new CraftOrder(
          r.Job.Id,
          [new CraftInput(HornOrderSlot, "blank", r.Piece)],
          null,
          null,
          [HornOrderSlot],
          r.Output.ResolvedItemStack!.Clone()
        )),
    ];

  public BlockEntityCastAnvil() {
    VoxYOff(this) = BlockCastAnvil.FaceHeight / 16f;
    _motion = new BEBehaviorMotion(this);
    Behaviors.Add(_motion);
  }

  /// <summary>Lays the route's blank count from <paramref name="from"/> on the horn.</summary>
  /// <param name="from">A slot holding a blank the route takes.</param>
  /// <param name="route">The route the blank is seated for.</param>
  /// <returns>False, changing nothing, when the horn holds a piece or the slot holds fewer blanks than the route's.</returns>
  public bool SeatHorn(ItemSlot from, HornRoute route) {
    if (!HornSlot.Empty || from.StackSize < route.Blank)
      return false;
    HornSlot.Itemstack = from.TakeOut(route.Blank);
    from.MarkDirty();
    MarkDirty(true);
    return true;
  }

  /// <summary>Seats the blank in the player's active hand for the route they picked and writes the pick on the piece,
  /// unless the blank already carries a route's progress, which stays.</summary>
  /// <param name="player">The picking player; they must look at this anvil's horn.</param>
  /// <param name="recipe">The picked route's job id, or an older key it answers to.</param>
  /// <returns>False, changing nothing, when the player does not look at the horn, the hand holds no horn blank, no
  /// route offered for it answers to that key, or <see cref="SeatHorn"/> refuses.</returns>
  public bool SeatPicked(IPlayer player, string recipe) {
    ItemSlot hand = player.InventoryManager.ActiveHotbarSlot;
    if (!LooksAtHorn(player) || !CastAnvilHorn.Takes(Api.World, hand.Itemstack))
      return false;
    bool carried = HornWork.Of(hand.Itemstack) != null;
    HornRoute? route = CastAnvilHorn
      .Offered(Api.World, hand.Itemstack!)
      .FirstOrDefault(r => r.Names(recipe));
    if (route == null || !SeatHorn(hand, route))
      return false;
    if (!carried)
      new HornWork(route.Sequence.Recipe, 1, 0).WriteTo(HornSlot.Itemstack!);
    return true;
  }

  /// <summary>Opens vanilla's smithing picker on the client for the routes of the blank in hand; a pick sends
  /// <see cref="CastAnvilHorn.SeatPacket"/>, closing it with none sends nothing and the blank stays in the hand.</summary>
  /// <param name="blank">The stack in hand.</param>
  /// <param name="routes">The routes it takes, more than one.</param>
  public void OpenPicker(ItemStack blank, IReadOnlyList<HornRoute> routes) {
    if (Api is not ICoreClientAPI capi)
      return;
    _picker?.Dispose();
    _picker = new GuiDialogBlockEntityRecipeSelector(
      Lang.Get("Select smithing recipe"),
      [.. routes.Select(r => r.Output)],
      index =>
        capi.Network.SendBlockEntityPacket(
          Pos,
          CastAnvilHorn.SeatPacket,
          Encoding.UTF8.GetBytes(routes[index].Sequence.Recipe)
        ),
      () => { },
      Pos,
      capi
    );
    for (int i = 0; i < routes.Count; i++) {
      ItemStack count = blank.GetEmptyClone();
      count.StackSize = routes[i].Blank;
      _picker.SetIngredientCounts(i, [count]);
    }
    _picker.TryOpen();
  }

  /// <summary>Gives the player the piece on the horn, progress and temperature kept.</summary>
  /// <returns>False, changing nothing, when the horn is empty.</returns>
  public bool TakeHorn(IPlayer byPlayer) {
    if (HornSlot.Itemstack is not { } stack)
      return false;
    HornSlot.Itemstack = null;
    Give(byPlayer, stack);
    MarkDirty(true);
    return true;
  }

  /// <summary>What one blow on the horn did.</summary>
  public enum HornBlowResult {
    /// <summary>The blow was not the player's to strike: nothing on the horn, the selection off the horn, no hammer in hand.</summary>
    Refused,

    /// <summary>The blow rang and counted nothing: the piece is too cold, or no route takes it.</summary>
    Rang,

    /// <summary>A hit counted and the step goes on.</summary>
    Counted,

    /// <summary>A hit finished a step and another follows.</summary>
    StepDone,

    /// <summary>The last hit made the route's part.</summary>
    Crafted,
  }

  /// <summary>Whether the selection box at <paramref name="selectionBoxIndex"/> of this anvil's boxes is one of the
  /// horn's.</summary>
  /// <param name="selectionBoxIndex">An index into the block's selection boxes, 0 the body.</param>
  public bool IsHornBox(int selectionBoxIndex) {
    Cuboidf[] boxes = Block.GetSelectionBoxes(Api.World.BlockAccessor, Pos);
    return selectionBoxIndex > 0
      && selectionBoxIndex < boxes.Length
      && boxes[selectionBoxIndex]
        is CuboidfWithId { Id: BlockCastAnvil.HornControl };
  }

  /// <summary>Sends the server one blow on the horn; does nothing on the server.</summary>
  public void SendBlow() {
    if (Api is ICoreClientAPI capi)
      capi.Network.SendBlockEntityPacket(Pos, CastAnvilHorn.BlowPacket);
  }

  public override void OnReceivedClientPacket(
    IPlayer player,
    int packetid,
    byte[] data
  ) {
    if (packetid == CastAnvilHorn.BlowPacket) {
      if (MayUse(player))
        Blow(player);
    } else if (packetid == CastAnvilHorn.SeatPacket) {
      if (data is { Length: > 0 } && MayUse(player))
        SeatPicked(player, Encoding.UTF8.GetString(data));
    } else
      base.OnReceivedClientPacket(player, packetid, data);
  }

  private bool LooksAtHorn(IPlayer player) =>
    player.CurrentBlockSelection is { } sel
    && sel.Position?.Equals(Pos) == true
    && sel.SelectionBoxId == BlockCastAnvil.HornControl;

  private bool MayUse(IPlayer player) {
#pragma warning disable CS0618 // The ctor is obsolete ahead of a 1.23 signature change; there is no other entry point yet.
    var perms = new CachedAccessPerms(Api.World, Pos, player);
#pragma warning restore CS0618
    return perms.IsInteractingPlayerAllowedTo(
      EnumBlockAccessFlags.Use,
      true,
      "anvil"
    );
  }

  /// <summary>Gives the piece on the horn one blow of the player's hammer: below its workable heat the blow counts
  /// nothing and wears nothing; otherwise one hit counts on the route's current step, the hammer wears 1, and the
  /// progress is written on the piece. The last hit of the last step turns the piece into the route's part, its
  /// temperature kept.</summary>
  /// <param name="player">The striking player; their selection must be a horn box of this anvil and their active hand
  /// a hammer.</param>
  public HornBlowResult Blow(IPlayer player) {
    ItemSlot hand = player.InventoryManager.ActiveHotbarSlot;
    if (
      HornSlot.Itemstack is not { } piece
      || !LooksAtHorn(player)
      || hand.Itemstack?.Collectible.GetTool(hand) != EnumTool.Hammer
    )
      return HornBlowResult.Refused;
    if (!CastAnvilHorn.CanWork(Api.World, piece))
      return HornBlowResult.Rang;

    HornWork? work = HornWork.Of(piece);
    IReadOnlyList<HornRoute> routes = CastAnvilHorn.Routes(Api.World, piece);
    HornRoute? route =
      work is { } w ? routes.FirstOrDefault(r => r.Names(w.Recipe))
      : routes.Count == 1 ? routes[0]
      : null;
    if (route == null)
      return HornBlowResult.Rang;

    CraftStep[] steps = route.Sequence.Steps;
    int step = work?.StepIn(steps) ?? 1;
    int hits = (work?.Hits ?? 0) + 1;
    hand.Itemstack.Collectible.DamageItem(Api.World, player.Entity, hand, 1);

    HornBlowResult result;
    if (hits < steps[step - 1].Hits) {
      new HornWork(route.Sequence.Recipe, step, hits).WriteTo(piece);
      result = HornBlowResult.Counted;
    } else if (step < steps.Length) {
      new HornWork(route.Sequence.Recipe, step + 1, 0).WriteTo(piece);
      result = HornBlowResult.StepDone;
    } else {
      ItemStack part = route.Output.Clone();
      part.Collectible.SetTemperature(
        Api.World,
        part,
        piece.Collectible.GetTemperature(Api.World, piece)
      );
      HornSlot.Itemstack = part;
      result = HornBlowResult.Crafted;
    }
    MarkDirty(true);
    return result;
  }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    HornSlot.Itemstack?.ResolveBlockOrItem(api.World);
    _motion.Drive(
      new MotionSetup { OwnBody = true, Attachments = HornAttachments }
    );
  }

  // The piece's item mesh, its footprint centred on the horn and its lowest point (y 0 of the mesh) on the horn's
  // top, turned with the anvil. The same list while the item and the turn stand.
  private IReadOnlyList<MotionAttachment> HornAttachments() {
    if (Api is not ICoreClientAPI capi)
      return [];
    (Item?, float) from = (HornSlot.Itemstack?.Item, MeshAngle);
    if (from == _hornFrom)
      return _hornCarried;
    _hornFrom = from;
    _hornCarried = [];
    if (
      from.Item1 is not { } item
      || ExMeshCache.GetOrCreate(
        capi,
        "castanvilhorn|" + item.Code,
        () => ExChunkMesh.OfItem(capi, capi.Tesselator, item)
      )
        is not { } mesh
    )
      return _hornCarried;
    Matrix4x4 place =
      Matrix4x4.CreateTranslation(HornX - 8f, RestY, 0f)
      * Matrix4x4.CreateTranslation(-8f, 0f, -8f)
      * Matrix4x4.CreateRotationY(MeshAngle)
      * Matrix4x4.CreateTranslation(8f, 0f, 8f);
    return _hornCarried = [
      new MotionAttachment(mesh)
      {
        Place = () => place,
        Glow = () => _hornHeat.Of(Api.World, HornSlot.Itemstack),
      },
    ];
  }

  /// <inheritdoc/>
  public override void MarkDirty(
    bool redrawOnClient = false,
    IPlayer? skipPlayer = null
  ) {
    base.MarkDirty(redrawOnClient, skipPlayer);
    _motion.Refresh();
  }

  public override void OnBlockRemoved() {
    base.OnBlockRemoved();
    _picker?.Dispose();
    _picker = null;
  }

  public override void OnBlockUnloaded() {
    base.OnBlockUnloaded();
    _picker?.Dispose();
    _picker = null;
  }

  /// <summary>Begins a hold of <paramref name="verb"/> with no blows dealt.</summary>
  public void BeginHold(HoldVerb verb) {
    Holding = verb;
    Blows = 0;
  }

  /// <summary>Ends the current hold and forgets its blows.</summary>
  public void EndHold() {
    Holding = HoldVerb.None;
    Blows = 0;
  }

  /// <summary>The metal of the seated plate, or null when none is seated.</summary>
  public string? PlateMetal => Plate?.Collectible.LastCodePart();

  /// <summary>Seats one plate from <paramref name="from"/>. Does nothing when a plate is already seated.</summary>
  /// <param name="from">A slot holding a face plate.</param>
  public bool SeatPlate(ItemSlot from) {
    if (Plate != null)
      return false;
    Plate = from.TakeOut(1);
    from.MarkDirty();
    MarkDirty(true);
    return true;
  }

  /// <summary>Slides one key from <paramref name="from"/> into the slot, loose. Does nothing with no plate seated or
  /// a key already in.</summary>
  /// <param name="from">A slot holding a key.</param>
  public bool InsertKey(ItemSlot from) {
    if (Plate == null || Key != null)
      return false;
    Key = from.TakeOut(1);
    from.MarkDirty();
    MarkDirty(true);
    return true;
  }

  /// <summary>Gives the player the loose key, or the plate when there is no key.</summary>
  /// <returns>False, changing nothing, when the anvil holds neither.</returns>
  public bool TakeBack(IPlayer byPlayer) {
    ItemStack? stack = Key ?? Plate;
    if (stack == null)
      return false;
    if (Key != null)
      Key = null;
    else
      Plate = null;
    Give(byPlayer, stack);
    MarkDirty(true);
    return true;
  }

  /// <summary>Drives the loose key: the block becomes the state of the plate's metal and plate and key are used up.</summary>
  /// <returns>False, changing nothing, unless a plate and a key are in.</returns>
  public bool Drive() {
    if (Plate == null || Key == null || PlateMetal is not { } metal)
      return false;
    if (!ExchangeFace(metal))
      return false;
    Plate = null;
    Key = null;
    MarkDirty(true);
    return true;
  }

  /// <summary>Knocks the key out: the block becomes bare, holding its plate and a loose key.</summary>
  /// <returns>False, changing nothing, on a bare anvil or when a face's plate or the key has no item.</returns>
  public bool KnockOut() {
    string metal = Block.LastCodePart();
    Item? plate = Api.World.GetItem(
      new AssetLocation(Block.Code.Domain, $"{AnvilFace.FaceCode}-{metal}")
    );
    Item? key = Api.World.GetItem(
      new AssetLocation(Block.Code.Domain, AnvilFace.KeyCode)
    );
    if (plate == null || key == null || !ExchangeFace(BlockCastAnvil.Bare))
      return false;
    Plate = new ItemStack(plate);
    Key = new ItemStack(key);
    MarkDirty(true);
    return true;
  }

  private void Give(IPlayer byPlayer, ItemStack stack) =>
    Api.World.GiveOrDrop(byPlayer, stack, Pos.ToVec3d().Add(0.5, 0.6, 0.5));

  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    base.OnBlockBroken(byPlayer);
    foreach (ItemStack? stack in new[] { Plate, Key, HornPiece })
      if (stack != null)
        Api.World.SpawnItemEntity(stack, Pos.ToVec3d().Add(0.5, 0.5, 0.5));
    Plate = null;
    Key = null;
    HornSlot.Itemstack = null;
  }

  private ItemStack? HornPiece => HornSlot.Itemstack;

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    tree.SetItemstack("plate", Plate);
    tree.SetItemstack("key", Key);
    tree.SetItemstack("horn", HornSlot.Itemstack);
  }

  public override void OnStoreCollectibleMappings(
    Dictionary<int, AssetLocation> blockIdMapping,
    Dictionary<int, AssetLocation> itemIdMapping
  ) {
    base.OnStoreCollectibleMappings(blockIdMapping, itemIdMapping);
    foreach (ItemStack? stack in new[] { Plate, Key, HornPiece })
      stack?.Collectible?.OnStoreCollectibleMappings(
        Api.World,
        new DummySlot(stack),
        blockIdMapping,
        itemIdMapping
      );
  }

  public override void OnLoadCollectibleMappings(
    IWorldAccessor worldForResolve,
    Dictionary<int, AssetLocation> oldBlockIdMapping,
    Dictionary<int, AssetLocation> oldItemIdMapping,
    int schematicSeed,
    bool resolveImports
  ) {
    base.OnLoadCollectibleMappings(
      worldForResolve,
      oldBlockIdMapping,
      oldItemIdMapping,
      schematicSeed,
      resolveImports
    );
    ItemStack? Mapped(ItemStack? stack) {
      if (
        stack?.FixMapping(oldBlockIdMapping, oldItemIdMapping, worldForResolve)
        != true
      )
        return null;
      stack.Collectible?.OnLoadCollectibleMappings(
        worldForResolve,
        new DummySlot(stack),
        oldBlockIdMapping,
        oldItemIdMapping,
        resolveImports
      );
      return stack;
    }
    Plate = Mapped(Plate);
    Key = Mapped(Key);
    HornSlot.Itemstack = Mapped(HornPiece);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    Plate = Resolved(tree.GetItemstack("plate"), worldForResolving);
    Key = Resolved(tree.GetItemstack("key"), worldForResolving);
    HornSlot.Itemstack = Resolved(tree.GetItemstack("horn"), worldForResolving);
    _motion.Refresh();
  }

  private static ItemStack? Resolved(ItemStack? stack, IWorldAccessor world) {
    if (stack != null && !stack.ResolveBlockOrItem(world))
      return null;
    return stack;
  }

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    BareInfo(forPlayer, dsc);
    HornInfo(dsc);
  }

  private void HornInfo(StringBuilder dsc) {
    if (HornSlot.Itemstack is not { } piece)
      return;
    dsc.AppendLine(Lang.Get("iiex:castanvil-info-horn", piece.GetName()));
    if (!CastAnvilHorn.Takes(Api.World, piece)) {
      dsc.AppendLine(Lang.Get("iiex:castanvil-info-hornbent"));
      return;
    }
    if (!CastAnvilHorn.CanWork(Api.World, piece))
      dsc.AppendLine(Lang.Get("Too cold to work"));
    if (
      HornWork.Of(piece) is { } work
      && CastAnvilHorn
        .Routes(Api.World, piece)
        .FirstOrDefault(r => r.Names(work.Recipe))
        is { } route
    )
      dsc.AppendLine(
        Lang.Get(
          "iiex:castanvil-info-hornwork",
          route.Sequence.Steps[work.StepIn(route.Sequence.Steps) - 1].Help
            is { } help
            ? Lang.Get(help)
            : route.Output.GetName(),
          work.Hits
        )
      );
  }

  private void BareInfo(IPlayer forPlayer, StringBuilder dsc) {
    if (Block.LastCodePart() != BlockCastAnvil.Bare) {
      base.GetBlockInfo(forPlayer, dsc);
      dsc.AppendLine(
        Lang.Get(
          "iiex:castanvil-info-face",
          Lang.Get($"iiex:item-{AnvilFace.FaceCode}-{Block.LastCodePart()}")
        )
      );
      return;
    }
    if (KeyLoose)
      dsc.AppendLine(Lang.Get("iiex:castanvil-info-keyloose"));
    else if (Plate != null)
      dsc.AppendLine(Lang.Get("iiex:castanvil-info-seated", Plate.GetName()));
    else
      dsc.AppendLine(Lang.Get("iiex:castanvil-info-bare"));
  }

  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    base.OnTesselation(mesher, tesselator);
    if (Api is not ICoreClientAPI capi)
      return true;
    if (
      Plate?.Item is { } plate
      && Fitted(capi, tesselator, plate, 0) is { } plateMesh
    )
      mesher.AddMeshData(plateMesh);
    if (
      Key?.Item is { } key
      && Fitted(capi, tesselator, key, LooseKeyOffset) is { } keyMesh
    )
      mesher.AddMeshData(keyMesh);
    return true;
  }

  private const float LooseKeyOffset = -3 / 16f;

  private MeshData? Fitted(
    ICoreClientAPI capi,
    ITesselatorAPI tesselator,
    Item item,
    float dx
  ) {
    if (ExChunkMesh.OfItem(capi, tesselator, item) is not { } mesh)
      return null;
    if (dx != 0)
      mesh.Translate(dx, 0, 0);
    return mesh.Rotate(new Vec3f(0.5f, 0.5f, 0.5f), 0, MeshAngle, 0);
  }

  /// <summary>Swaps the block to the state of <paramref name="face"/> in place; the entity, its work item and its
  /// turn stay, and <see cref="BlockEntityAnvil.OwnMetalTier"/> follows at once.</summary>
  /// <param name="face">A state of <see cref="BlockCastAnvil.FaceGroup"/>.</param>
  /// <returns>False, changing nothing, when the block has no such state or is already in it.</returns>
  public bool ExchangeFace(string face) {
    Block? target = Api.World.GetBlock(
      Block.CodeWithVariant(BlockCastAnvil.FaceGroup, face)
    );
    if (target == null || target.Id == Block.Id)
      return false;
    Api.World.BlockAccessor.ExchangeBlock(target.Id, Pos);
    MarkDirty(true);
    return true;
  }

  /// <summary>Rebuilds the mesh vanilla caches from the block on the client, which the swap would otherwise leave
  /// drawing the old state.</summary>
  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    if (Api is not ICoreClientAPI capi)
      return;
    capi.Tesselator.TesselateBlock(block, out MeshData mesh);
    CurrentMesh(this) = mesh;
    _motion.Refresh();
  }
}
