using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Items.Stock;
using IronIndustryExpanded.Shared;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Crafting.CastAnvil;

/// <summary>
/// The cast-iron anvil body and its faced states: <c>bare</c> works nothing (tier 0), and <c>iron</c>,
/// <c>meteoriciron</c> and <c>steel</c> read their tier from the last code part. The group is not <c>metal</c>, so
/// the handbook's anvil-welding lookup finds no part for it.
/// </summary>
[BlockRegister]
public partial class BlockCastAnvil
  : BlockAnvil,
    IExBlockDefProvider,
    IClickPipelineHost {
  /// <summary>The variant group holding the fitted face.</summary>
  public const string FaceGroup = "face";

  /// <summary>Units of cast iron in one rough casting, 739.6 vx3 of the drawing at 2.5 u a vx3, for the pattern's capacity.</summary>
  public const int CastingUnits = 1849;

  /// <summary>The state with no face fitted.</summary>
  public const string Bare = "bare";

  /// <summary>Height of the face in voxels; the work grid's lowest layer lies on it. Vanilla's anvil is
  /// <see cref="VanillaFaceHeight"/>.</summary>
  public const int FaceHeight = 12;

  /// <summary>The control id of the key's box.</summary>
  public const string KeyControl = "key";

  /// <summary>The control id of the horn's box.</summary>
  public const string HornControl = "horn";

  /// <summary>Height of vanilla's anvil face in voxels, hard-coded in its entity and renderer.</summary>
  public const int VanillaFaceHeight = 10;

  /// <summary>How far the cast anvil's work and its outline stand above where vanilla draws them, in blocks.</summary>
  public const double Raise = (FaceHeight - VanillaFaceHeight) / 16.0;

  /// <summary>Radians a helve hammer's head is lifted when its anvil is a cast anvil: the face's rise over the head's
  /// pivot, which stands about 2.44 blocks from the anvil's centre.</summary>
  public static readonly float HelveLift = (float)Math.Atan(Raise / 2.44);

  /// <summary>Seconds between the blows of a drive or a knock-out.</summary>
  public const float BlowSeconds = 0.5f;

  /// <summary>Blows a drive or a knock-out takes.</summary>
  public const int BlowsToFinish = 3;

  /// <summary>Error: work put on a bare anvil.</summary>
  public const string NoFaceError = "iiex-castanvil-noface";

  /// <summary>Error: work put on a bare anvil whose plate is seated and key loose.</summary>
  public const string KeyLooseError = "iiex-castanvil-keyloose";

  /// <summary>Error: the key knocked out while work lies on the anvil.</summary>
  public const string WorkOnError = "iiex-castanvil-workon";

  /// <summary>Error: a plate fitted to a seated anvil.</summary>
  public const string SeatedError = "iiex-castanvil-seated";

  /// <summary>Error: the key fitted with no plate seated.</summary>
  public const string NoPlateError = "iiex-castanvil-noplate";

  /// <summary>Error: work put on a bare anvil whose plate is seated with no key.</summary>
  public const string NoKeyError = "iiex-castanvil-nokey";

  /// <summary>Error: a plate or key held against a faced anvil.</summary>
  public const string KeyedError = "iiex-castanvil-keyed";

  /// <summary>Error: a blank laid on a horn that already holds a piece.</summary>
  public const string HornTakenError = "iiex-castanvil-horntaken";

  #region Code-first definition

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [CastAnvil(domain)];

  private static ExBlockDef CastAnvil(string domain) {
    ExBlockDef def = ExBlockDef
      .Create(domain, "castanvil", "casting/castanvil")
      .Class<BlockCastAnvil>()
      .EntityClass<BlockEntityCastAnvil>()
      .Behavior("Lockable")
      .Behavior("UnstableFalling", new { impactDamageMul = 20.0 })
      .EntityBehavior("TemperatureSensitive")
      .Attribute("reinforcable", true)
      .Handbook("castanvil-*")
      .Material(EnumBlockMaterial.Metal)
      .Resistance(2f)
      .Replaceable(100)
      .MaxStackSize(1)
      .HeldTpIdleAnimation("holdbothhandslarge")
      .HeldRightReadyAnimation("heldblockready")
      .HeldTpUseAnimation("twohandplaceblock")
      .Views(ItemViewKind.Multicell)
      .VariantGroup(FaceGroup, Bare, "iron", "meteoriciron", "steel")
      .ShapeByType($"*-{Bare}", $"{domain}:block/castanvil/body")
      .ShapeByType("*", $"{domain}:block/castanvil/faced")
      .LayoutByType($"*-{Bare}", $"{domain}:casting/castanvil-bare")
      .LayoutByType("*", $"{domain}:casting/castanvil")
      .Texture("cast-iron1", $"{domain}:block/metal/castiron")
      .Texture("key", "game:block/metal/anvil/iron")
      .CreativeCommon("*")
      .SideSolid(false)
      .LightAbsorption(0)
      .SideOpaque(false)
      .Sound("place", "game:block/anvil")
      .Sound("break", "game:block/anvil")
      .Sound("hit", "game:block/anvil")
      .Sound("walk", "game:walk/stone*");
    foreach (string face in new[] { "iron", "meteoriciron", "steel" })
      def.TextureByType($"*-{face}", "face", $"game:block/metal/anvil/{face}");
    return def;
  }

  #endregion

  public BlockCastAnvil() {
    Clicks = new ClickPipeline()
      .IgnoresLock()
      .Rule("horn", HornClick)
      .Rule("face", FaceClick);
  }

  /// <inheritdoc />
  public ClickPipeline Clicks { get; }

  /// <summary>Whether a face is fitted, so the anvil works metal and carries its key.</summary>
  public bool IsFaced => LastCodePart() != Bare;

  /// <summary>Loads as vanilla's anvil does. A world without <see cref="SurvivalCoreSystem"/> (the test harness) leaves the tier at 0.</summary>
  public override void OnLoaded(ICoreAPI api) {
    try {
      base.OnLoaded(api);
    } catch (NullReferenceException)
        when (api.ModLoader.GetModSystem<SurvivalCoreSystem>() is null) { }
    BodyBoxes();
  }

  /// <summary>Sets the two boxes vanilla's anvil reads at any turn: the body unturned and turned a quarter.
  /// Two default cubes when the layout failed to load.</summary>
  private void BodyBoxes() {
    Cuboidf? body = BlockLayouts.PrincipalCell(this)?.Collision?[0];
    if (body is null) {
      SelectionBoxes = CollisionBoxes = [Cuboidf.Default(), Cuboidf.Default()];
      return;
    }
    var turned = new Cuboidf(
      body.Z1,
      body.Y1,
      1 - body.X2,
      body.Z2,
      body.Y2,
      1 - body.X1
    );
    SelectionBoxes = CollisionBoxes = [body, turned];
  }

  public override Cuboidf[] GetSelectionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) => Boxes(blockAccessor, pos, collision: false);

  public override Cuboidf[] GetCollisionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) => Boxes(blockAccessor, pos, collision: true);

  /// <summary>Vanilla's list on a faced anvil, with the knock-out; a bare anvil works nothing, so it lists only the
  /// fitting verbs.</summary>
  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    WorldInteraction[] list = IsFaced
      ?
      [
        .. base.GetPlacedBlockInteractionHelp(world, selection, forPlayer)
          ?? [],
        Verb("iiex:blockhelp-castanvil-knockout", true, Hammers(), _ => true),
      ]
      : BareHelp();
    return [.. list, .. HornHelp(world, selection)];
  }

  private WorldInteraction[] HornHelp(
    IWorldAccessor world,
    BlockSelection selection
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(selection.Position)
      is not BlockEntityCastAnvil anvil
    )
      return [];
    if (ControlHit.Of(this, anvil, selection).Id != HornControl)
      return IsFaced
        ?
        [
          new WorldInteraction
          {
            ActionLangCode = "iiex:blockhelp-castanvil-rodface",
            MouseButton = EnumMouseButton.Right,
            HotKeyCode = "shift",
            Itemstacks = RodStacks(),
          },
        ]
        : [];
    if (anvil.HornSlot.Empty)
      return
      [
        new WorldInteraction
        {
          ActionLangCode = "iiex:blockhelp-castanvil-hornseat",
          MouseButton = EnumMouseButton.Right,
          HotKeyCode = "shift",
          Itemstacks = HornBlanks(),
        },
      ];
    return
    [
      new WorldInteraction
      {
        ActionLangCode = "iiex:blockhelp-castanvil-hornbend",
        MouseButton = EnumMouseButton.Left,
        Itemstacks = Hammers(),
      },
      new WorldInteraction
      {
        ActionLangCode = "iiex:blockhelp-castanvil-horntake",
        MouseButton = EnumMouseButton.Right,
      },
    ];
  }

  private ItemStack[] RodStacks() =>
    [
      .. AnvilRods
        .Codes.Select(code => api.World.GetItem(new AssetLocation(code)))
        .OfType<Item>()
        .Select(item => new ItemStack(item)),
    ];

  private ItemStack[] HornBlanks() =>
    [
      .. JobRegistry
        .Shared.JobsOf(HornRoutes.Machine)
        .SelectMany(j => JobTextSource.Pieces(j.Piece))
        .Distinct()
        .Select(code => new AssetLocation(code))
        .Select(code =>
          (CollectibleObject?)api.World.GetItem(code)
          ?? api.World.GetBlock(code)
        )
        .OfType<CollectibleObject>()
        .Select(c => new ItemStack(c)),
    ];

  private WorldInteraction[] BareHelp() {
    return
    [
      Verb(
        "iiex:blockhelp-castanvil-fitface",
        true,
        Stacks(
          AnvilFace.TierMetal.Keys.Select(m => $"{AnvilFace.FaceCode}-{m}")
        ),
        anvil => anvil.Plate == null
      ),
      Verb(
        "iiex:blockhelp-castanvil-fitkey",
        true,
        Stacks([AnvilFace.KeyCode]),
        anvil => anvil.Plate != null && anvil.Key == null
      ),
      Verb(
        "iiex:blockhelp-castanvil-drive",
        false,
        Hammers(),
        anvil => anvil.KeyLoose
      ),
      TakeVerb(),
    ];
  }

  private WorldInteraction TakeVerb() {
    WorldInteraction take = Verb(
      "iiex:blockhelp-castanvil-take",
      false,
      null,
      anvil => anvil.Plate != null
    );
    InteractionMatcherDelegate plate = take.ShouldApply;
    take.ShouldApply = (wi, bs, es) =>
      plate(wi, bs, es)
      && !(
        api.World.BlockAccessor.GetBlockEntity(bs.Position)
          is BlockEntityCastAnvil { HornSlot.Empty: false } anvil
        && ControlHit.Of(this, anvil, bs).Id == HornControl
      );
    return take;
  }

  private WorldInteraction Verb(
    string code,
    bool sneak,
    ItemStack[]? stacks,
    System.Func<BlockEntityCastAnvil, bool> shown
  ) {
    BlockEntityCastAnvil? At(BlockSelection sel) =>
      api.World.BlockAccessor.GetBlockEntity(sel.Position)
      as BlockEntityCastAnvil;
    return new WorldInteraction {
      ActionLangCode = code,
      MouseButton = EnumMouseButton.Right,
      HotKeyCode = sneak ? "shift" : null,
      Itemstacks = stacks,
      GetMatchingStacks =
        stacks == null
          ? null
          : (wi, bs, es) =>
            At(bs) is { } anvil && shown(anvil) ? wi.Itemstacks : null,
      ShouldApply =
        stacks == null
          ? (wi, bs, es) => At(bs) is { } anvil && shown(anvil)
          : null,
    };
  }

  private ItemStack[] Hammers() =>
    [.. api.World.Items.OfType<ItemHammer>().Select(h => new ItemStack(h))];

  private ItemStack[] Stacks(IEnumerable<string> paths) =>
    [
      .. paths
        .Select(path => api.World.GetItem(new AssetLocation(Code.Domain, path)))
        .OfType<Item>()
        .Select(item => new ItemStack(item)),
    ];

  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(blockSel.Position)
      is not BlockEntityCastAnvil anvil
    )
      return base.OnBlockInteractStart(world, byPlayer, blockSel);
    anvil.EndHold();
    return Clicks.Run(world, byPlayer, blockSel, null);
  }

  private static BlockEntityCastAnvil? AnvilAt(StructureClick click) =>
    click.World.BlockAccessor.GetBlockEntity(click.PrincipalSelection.Position)
    as BlockEntityCastAnvil;

  private string? ControlAt(StructureClick click, BlockEntityCastAnvil anvil) =>
    ControlHit.Of(this, anvil, click.PrincipalSelection).Id;

  /// <summary>Horn work: a blank one route takes seats on an empty horn, a blank several routes take opens the picker
  /// there, a taken horn refuses either, and an empty hand takes the piece off.</summary>
  /// <returns><see cref="ClickAnswer.Pass"/> when the click is not horn work, which the face or the bare anvil then
  /// reads.</returns>
  private ClickAnswer HornClick(StructureClick click) {
    if (
      AnvilAt(click) is not { } anvil
      || ControlAt(click, anvil) != HornControl
    )
      return ClickAnswer.Pass;
    IWorldAccessor world = click.World;
    IPlayer byPlayer = click.Player;
    ItemSlot slot = byPlayer.InventoryManager.ActiveHotbarSlot;
    if (slot.Empty)
      return anvil.HornSlot.Empty ? ClickAnswer.Pass
        : world.Side == EnumAppSide.Server ? Taken(anvil.TakeHorn(byPlayer))
        : ClickAnswer.Taken;
    if (!click.Shift || !CastAnvilHorn.Takes(world, slot.Itemstack))
      return ClickAnswer.Pass;
    if (!anvil.HornSlot.Empty)
      return ClickAnswer.Refused(HornTakenError);
    var routes = CastAnvilHorn.Offered(world, slot.Itemstack!);
    if (routes.Count > 1) {
      if (world.Side == EnumAppSide.Client)
        anvil.OpenPicker(slot.Itemstack!, routes);
      return ClickAnswer.Taken;
    }
    if (routes.Count != 1)
      return ClickAnswer.Pass;
    LastItem.Take(byPlayer, anvil.Pos);
    return Server(world, () => anvil.SeatHorn(slot, routes[0]));
  }

  private ClickAnswer FaceClick(StructureClick click) {
    if (AnvilAt(click) is not { } anvil)
      return ClickAnswer.Pass;
    ItemSlot slot = click.Player.InventoryManager.ActiveHotbarSlot;
    bool onKey = ControlAt(click, anvil) == KeyControl;
    return IsFaced
      ? FacedClick(click, anvil, slot, onKey)
      : BareClick(click, anvil, slot, onKey);
  }

  private ClickAnswer FacedClick(
    StructureClick click,
    BlockEntityCastAnvil anvil,
    ItemSlot slot,
    bool onKey
  ) {
    if (IsKey(slot) || (IsPlate(slot) && !IsHotPlate(slot)))
      return ClickAnswer.Refused(KeyedError);
    if (!onKey || !click.Shift || !IsHammer(slot))
      return Taken(
        base.OnBlockInteractStart(
          click.World,
          click.Player,
          click.PrincipalSelection
        )
      );
    if (anvil.WorkItemStack != null)
      return ClickAnswer.Refused(WorkOnError);
    if (KeepsParts(click))
      return ClickAnswer.Taken;
    anvil.BeginHold(BlockEntityCastAnvil.HoldVerb.KnockOut);
    return ClickAnswer.Taken;
  }

  private ClickAnswer BareClick(
    StructureClick click,
    BlockEntityCastAnvil anvil,
    ItemSlot slot,
    bool onKey
  ) {
    IWorldAccessor world = click.World;
    IPlayer byPlayer = click.Player;
    if (slot.Empty) {
      if (anvil.Plate == null && anvil.Key == null)
        return ClickAnswer.Pass;
      if (!KeepsParts(click) && world.Side == EnumAppSide.Server)
        anvil.TakeBack(byPlayer);
      return ClickAnswer.Taken;
    }
    if (IsHammer(slot)) {
      if (!anvil.KeyLoose || !onKey || click.Shift)
        return ClickAnswer.Pass;
      anvil.BeginHold(BlockEntityCastAnvil.HoldVerb.Drive);
      return ClickAnswer.Taken;
    }
    if (!click.Shift)
      return ClickAnswer.Pass;
    if (IsPlate(slot)) {
      if (anvil.Plate != null)
        return ClickAnswer.Refused(SeatedError);
      LastItem.Take(byPlayer, anvil.Pos);
      return Server(world, () => anvil.SeatPlate(slot));
    }
    if (IsKey(slot)) {
      if (anvil.Plate == null)
        return ClickAnswer.Refused(NoPlateError);
      if (anvil.Key != null)
        return ClickAnswer.Refused(KeyLooseError);
      LastItem.Take(byPlayer, anvil.Pos);
      return Server(world, () => anvil.InsertKey(slot));
    }
    if (
      slot.Itemstack.Collectible.GetCollectibleInterface<IAnvilWorkable>()
      != null
    )
      return ClickAnswer.Refused(
        anvil.KeyLoose ? KeyLooseError
        : anvil.Plate != null ? NoKeyError
        : NoFaceError
      );
    return ClickAnswer.Pass;
  }

  // Another's claim, padlock or reinforcement keeps the plate and the key in; the server tells the player.
  private static bool KeepsParts(StructureClick click) {
    if (
      Protection.Refusal(
        click.World,
        click.Player,
        EnumBlockAccessFlags.BuildOrBreak,
        click.PrincipalSelection.Position
      )
      is not { } refusal
    )
      return false;
    if (click.World.Side == EnumAppSide.Server)
      refusal.Tell(click.World, click.Player);
    return true;
  }

  private static ClickAnswer Taken(bool taken) =>
    taken ? ClickAnswer.Taken : ClickAnswer.Pass;

  private static ClickAnswer Server(IWorldAccessor world, System.Func<bool> act) {
    if (world.Side == EnumAppSide.Server)
      act();
    return ClickAnswer.Taken;
  }

  private bool IsPlate(ItemSlot slot) =>
    slot.Itemstack?.Collectible is { Code: { } code }
    && code.Domain == Code.Domain
    && code.Path.StartsWith(AnvilFace.FaceCode + "-");

  private static bool IsHotPlate(ItemSlot slot) =>
    slot.Itemstack?.Collectible is ItemAnvilFace face
    && face.CanWork(slot.Itemstack);

  private bool IsKey(ItemSlot slot) =>
    slot.Itemstack?.Collectible.Code
    == new AssetLocation(Code.Domain, AnvilFace.KeyCode);

  private static bool IsHammer(ItemSlot slot) =>
    slot.Itemstack?.Collectible.GetTool(slot) == EnumTool.Hammer;

  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (ControlPress.Holds(byPlayer, blockSel.Position))
      return true;
    if (
      world.BlockAccessor.GetBlockEntity(blockSel.Position)
      is not BlockEntityCastAnvil {
        Holding: not BlockEntityCastAnvil.HoldVerb.None
      } anvil
    )
      return base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel);
    ItemSlot slot = byPlayer.InventoryManager.ActiveHotbarSlot;
    int due = Math.Min(BlowsToFinish, (int)(secondsUsed / BlowSeconds));
    while (anvil.Blows < due && IsHammer(slot)) {
      anvil.Blows++;
      if (world.Side != EnumAppSide.Server)
        continue;
      ExSounds.Play(world.Api, blockSel.Position, ExSounds.AnvilHit);
      if (byPlayer.WorldData.CurrentGameMode != EnumGameMode.Creative)
        slot.Itemstack.Collectible.DamageItem(world, byPlayer.Entity, slot, 1);
    }
    if (anvil.Blows >= BlowsToFinish) {
      if (world.Side == EnumAppSide.Server) {
        if (anvil.Holding == BlockEntityCastAnvil.HoldVerb.Drive)
          anvil.Drive();
        else
          anvil.KnockOut();
      }
      anvil.EndHold();
      return false;
    }
    if (!IsHammer(slot)) {
      anvil.EndHold();
      return false;
    }
    return true;
  }

  public override void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    ControlPress.End(byPlayer);
    (
      world.BlockAccessor.GetBlockEntity(blockSel.Position)
      as BlockEntityCastAnvil
    )?.EndHold();
    base.OnBlockInteractStop(secondsUsed, world, byPlayer, blockSel);
  }

  private Cuboidf[] Boxes(
    IBlockAccessor blockAccessor,
    BlockPos pos,
    bool collision
  ) {
    if (
      blockAccessor.GetBlockEntity(pos) is not BlockEntityCastAnvil anvil
      || BlockLayouts.PrincipalCell(this) is not { } principal
    )
      return base.GetSelectionBoxes(blockAccessor, pos);
    return Compose(
      principal,
      base.GetSelectionBoxes(blockAccessor, pos),
      anvil.MeshAngle,
      collision,
      ControlBoxes.StateOf(anvil, KeyControl) == ControlState.Hidden
    );
  }

  /// <summary>The selection or collision boxes of a cast anvil: the principal cell's body, the work's voxel boxes,
  /// then the rest of the cell. The body, the base and the table, which the cell's collision lists, turn by
  /// <paramref name="meshAngle"/> rounded to the nearest quarter turn (halves away from zero), every other box by
  /// <paramref name="meshAngle"/> itself about the cell's centre. The work's voxel boxes never turn.</summary>
  /// <param name="principal">The principal cell in cell units, unturned; its first collision and selection box is the
  /// body.</param>
  /// <param name="voxelBoxes">The entity's boxes: index 0 is not read, the rest are its voxel boxes.</param>
  /// <param name="meshAngle">The anvil's turn about y, radians.</param>
  /// <param name="collision">True for collision boxes, which leave out the boxes the player walks into.</param>
  /// <param name="keyHidden">Whether the key's box is left out.</param>
  /// <returns>A new array; the boxes of <paramref name="voxelBoxes"/> are shared, not copied.</returns>
  public static Cuboidf[] Compose(
    CellBoxes principal,
    Cuboidf[] voxelBoxes,
    float meshAngle,
    bool collision,
    bool keyHidden
  ) {
    float quarter =
      MathF.Round(meshAngle / GameMath.PIHALF, MidpointRounding.AwayFromZero)
      * GameMath.PIHALF;
    Cuboidf[] solid = principal.Collision ?? [];
    CellBoxes cell = principal.Turned(box =>
      Turned(box, solid.Any(c => Same(c, box)) ? quarter : meshAngle)
    );
    Cuboidf? key = cell.Controls?.FirstOrDefault(c => c.Id == KeyControl)?.Box;
    IEnumerable<Cuboidf> own = collision
      ? cell.Collision ?? []
      : (cell.Selection ?? []).Where(b =>
        !(keyHidden && ReferenceEquals(b, key))
      );
    Cuboidf[] ordered = [.. own];
    return [.. ordered.Take(1), .. voxelBoxes.Skip(1), .. ordered.Skip(1)];
  }

  private static Cuboidf Turned(Cuboidf box, float angle) =>
    box.RotatedCopy(0, angle * GameMath.RAD2DEG, 0, new Vec3d(0.5, 0.5, 0.5));

  private static bool Same(Cuboidf a, Cuboidf b) =>
    Math.Abs(a.X1 - b.X1) < 1e-4f
    && Math.Abs(a.Y1 - b.Y1) < 1e-4f
    && Math.Abs(a.Z1 - b.Z1) < 1e-4f
    && Math.Abs(a.X2 - b.X2) < 1e-4f
    && Math.Abs(a.Y2 - b.Y2) < 1e-4f
    && Math.Abs(a.Z2 - b.Z2) < 1e-4f;
}
