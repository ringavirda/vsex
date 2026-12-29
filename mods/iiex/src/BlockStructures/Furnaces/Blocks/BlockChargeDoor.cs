using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Furnaces.Blocks;

/// <summary>The work door of a reverberatory furnace, shared by the plain door, the coke oven's door, the kiln eye
/// and the flat charge lid.</summary>
[BlockRegister]
public partial class BlockChargeDoor
  : BlockFilledMegastructure,
    IFillerHost,
    IFillerInteractionTarget,
    IExBlockDefProvider,
    IIgnitable,
    IClickPipelineHost {
  #region Code-first definition

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      Door(domain, "chargedoor", "furnace/chargedoor")
        .FillerOffsets(LeveredFrame),
      // The coke oven's drawing door: a 2 x 2 x 1 megablock, the door's column and the lever post's beside it.
      Door(domain, "cokechargedoor", "furnace/cokechargedoor")
        .Layout("iiex:furnace/cokechargedoor"),
      // The charge lid: the same chassis laid flat, sealing the crown of a beehive coke oven or a
      // draft crucible furnace's pot chamber.
      Lid(domain, "chargelid", "furnace/chargelid"),
      Eye(domain),
    ];

  /// <summary>The calcining kiln's draw eye: one cell, the door by hand, and a register on the shut door
  /// that has its own clips and its own selection box.</summary>
  private static ExBlockDef Eye(string domain) {
    string[] hands = ["left", "right"];
    ExBlockDef eye = Door(domain, "kilneye", "furnace/kilneye", hands: hands)
      .Material(EnumBlockMaterial.Metal)
      .Resistance(IronResistance)
      .EntityClass<BlockEntityKilnEye>()
      .ClipAction(
        new ClipAction("registeropen") {
          Pose = ClipPose.Play,
          State = BlockEntityKilnEye.RegisterKey,
          When = 1,
        }
      )
      .ClipAction(
        new ClipAction("registerclosed") {
          Pose = ClipPose.Play,
          State = BlockEntityKilnEye.RegisterKey,
          When = 0,
        }
      );
    foreach (string hand in hands)
      eye.LayoutByType($"*-{hand}-*", $"iiex:furnace/kilneye-{hand}");
    return eye;
  }

  /// <summary>The heating furnace door's frame above the leaf, and its lever and post two cells up, the post
  /// one cell along the wall.</summary>
  private static IEnumerable<FillerCellSpec> LeveredFrame =>
    StructureFootprint.Layout(f =>
      f.Origin(0, 2)
        .Slice(
          0,
          """
          #
          #
          0
          """
        )
        .Slice(
          1,
          """
          #
          .
          .
          """
        )
    );

  /// <summary>Resistance of an iron door: the ceramic door's 3.5 scaled by the pickaxe's metal to ceramic mining speed,
  /// about 2.7.</summary>
  private const float IronResistance = 9.5f;

  /// <summary>The lid: the door chassis laid flat over a charging hole; its facing is load-bearing,
  /// since the frame is asymmetric in z.</summary>
  private static ExBlockDef Lid(string domain, string type, string shape) =>
    Door(domain, type, shape)
      .Material(EnumBlockMaterial.Metal)
      .Resistance(IronResistance)
      .Layout("iiex:furnace/chargelid");

  /// <summary>The door chassis, its <c>open</c> and <c>closed</c> clips declared as play actions of the
  /// synced <paramref name="stateKey"/> bit.</summary>
  internal static ExBlockDef Door(
    string domain,
    string type,
    string shape,
    string stateKey = BlockEntityChargeDoor.OpenKey,
    string[]? hands = null
  ) {
    ExBlockDef door = ExBlockDef
      .Create(domain, BlockFurnaceCoreBase.FurnaceCode, "furnace/" + type)
      .HiddenInHand()
      .Class<BlockChargeDoor>()
      .EntityClass<BlockEntityChargeDoor>()
      .EntityBehavior("ClipActions")
      .ClipAction(
        new ClipAction("open") {
          Pose = ClipPose.Play,
          State = stateKey,
          When = 1,
        }
      )
      .ClipAction(
        new ClipAction("closed") {
          Pose = ClipPose.Play,
          State = stateKey,
          When = 0,
        }
      )
      .Material(EnumBlockMaterial.Ceramic)
      .MaxStackSize(1)
      .Behavior("MultiblockStructure")
      .Behavior("ExOrientable")
      .VariantGroup("type", type);
    if (hands is null)
      door.SideVariant().ShapeByTypePerOrientation("iiex:" + shape, 0);
    else {
      door.VariantGroup("hand", hands).SideVariant();
      foreach (string hand in hands)
        foreach (string side in new[] { "n", "e", "s", "w" })
          door.ShapeByType(
            $"*-{hand}-{side}",
            $"iiex:{shape}-{hand}",
            rotateY: ExpandedLib.Helpers.ExOrientation.AngleFromSide(side)
          );
    }
    return door.CreativeCommon(hands is null ? "*-n" : $"*-{hands[0]}-n")
      .Replaceable(400)
      .Resistance(3.5f)
      .LightAbsorption(3)
      .SoundByTool(
        EnumTool.Pickaxe,
        "game:block/rock-hit-pickaxe",
        "game:block/rock-break-pickaxe"
      )
      .SolidNonOpaque();
  }

  #endregion

  #region Placement

  /// <summary>A kiln eye goes down facing the player, its door hung by <see cref="KilnEyeHand"/>; any
  /// other door takes the default turn.</summary>
  public override Block? PlacedBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (Variant["type"] != "kilneye")
      return base.PlacedBlock(world, byPlayer, blockSel);
    BlockFacing outward = SuggestedHVOrientation(byPlayer, blockSel)[
      0
    ].Opposite;
    return world.BlockAccessor.GetBlock(
      CodeWithVariants(
        new Dictionary<string, string> {
          ["side"] = ExpandedLib.Helpers.ExOrientation.TokenOf(
            outward,
            asLetter: true
          ),
          ["hand"] = KilnEyeHand.Pick(
            world.BlockAccessor,
            blockSel.Position,
            outward,
            KilnEyeHand.HitInCell(blockSel)
          ),
        }
      )
    );
  }

  #endregion

  #region Ignition

  /// <summary>Seconds a flame is held to the coke oven's door or a kiln eye before the charge catches, as at a vanilla
  /// pit kiln.</summary>
  internal const float IgniteHoldSeconds = 4f;

  private static BlockEntityRetortFurnace? OvenAt(
    IWorldAccessor world,
    BlockPos pos
  ) =>
    (
      world.BlockAccessor.GetBlockEntity(pos) as BlockEntityChargeDoor
    )?.ResolveOwningAnchor() as BlockEntityRetortFurnace;

  private static (
    BlockEntityCalciningKiln Kiln,
    BlockEntityKilnEye Eye
  )? KilnAt(IWorldAccessor world, BlockPos pos) =>
    world.BlockAccessor.GetBlockEntity(pos) is BlockEntityKilnEye eye
    && eye.ResolveOwningAnchor() is BlockEntityCalciningKiln kiln
      ? (kiln, eye)
      : null;

  /// <summary>A held flame lights the coke oven's charge, or the column of an open kiln eye, when the game ends a torch's hold at vanilla's 3.2 s, or a firestarter's at <see cref="IgniteHoldSeconds"/>. Any other door is not ignitable; an oven or column that cannot light suppresses the default hold, as a coal pile does.</summary>
  public EnumIgniteState OnTryIgniteBlock(
    EntityAgent byEntity,
    BlockPos pos,
    float secondsIgniting
  ) {
    if (Variant["type"] == "kilneye") {
      if (
        KilnAt(byEntity.World, pos) is not { } at
        || at.Eye.Column is not { } column
        || !at.Kiln.CanLightColumn(column)
      )
        return EnumIgniteState.NotIgnitablePreventDefault;
      return secondsIgniting >= IgniteHoldSeconds
        ? EnumIgniteState.IgniteNow
        : EnumIgniteState.Ignitable;
    }
    if (Variant["type"] != "cokechargedoor")
      return EnumIgniteState.NotIgnitable;
    BlockEntityRetortFurnace? oven = OvenAt(byEntity.World, pos);
    if (oven is not { CanIgnite: true }) {
      FlameRefusal.Say(byEntity, oven?.IgniteRefusal);
      return EnumIgniteState.NotIgnitablePreventDefault;
    }
    return secondsIgniting >= IgniteHoldSeconds
      ? EnumIgniteState.IgniteNow
      : EnumIgniteState.Ignitable;
  }

  /// <summary>Lights the oven or the kiln's column on the server when the game ends the hold.</summary>
  public void OnTryIgniteBlockOver(
    EntityAgent byEntity,
    BlockPos pos,
    float secondsIgniting,
    ref EnumHandling handling
  ) {
    if (Variant["type"] is not ("cokechargedoor" or "kilneye"))
      return;
    handling = EnumHandling.PreventDefault;
    if (byEntity.World.Side != EnumAppSide.Server)
      return;
    if (Variant["type"] == "kilneye")
      KilnAt(byEntity.World, pos)?.Kiln.TryLightFromTap(pos);
    else
      OvenAt(byEntity.World, pos)?.TryIgnite();
  }

  /// <summary>A door lights no torch.</summary>
  public EnumIgniteState OnTryIgniteStack(
    EntityAgent byEntity,
    BlockPos pos,
    ItemSlot slot,
    float secondsIgniting
  ) => EnumIgniteState.NotIgnitable;

  #endregion

  #region Interaction

  private readonly ClickPipeline _clicks;

  public BlockChargeDoor() =>
    _clicks = new ClickPipeline()
      .LeavesToPlacement(click => HoldsFlameToOven(click.Player))
      .Rule("hopper", FeedHopper)
      .Rule("door", WorkDoor);

  /// <inheritdoc/>
  public ClickPipeline Clicks => _clicks;

  // A lid over a top hopper hands a held stack to it when open and refuses it when shut.
  private ClickAnswer FeedHopper(StructureClick click) {
    BlockPos pos = click.PrincipalSelection.Position;
    IBlockAccessor blocks = click.World.BlockAccessor;
    if (
      Variant["type"] != "chargelid"
      || click.Held is null
      || blocks.GetBlockEntity(pos) is not BlockEntityChargeDoor lid
      || blocks.GetBlockEntity(pos.DownCopy())
        is not BlockEntityHopperTop hopper
    )
      return ClickAnswer.Pass;
    if (!lid.IsVenting)
      return ClickAnswer.Refused("iiex-hoppertop-lidshut");
    hopper.Use(click.Player, click.Ctrl);
    return ClickAnswer.Taken;
  }

  private ClickAnswer WorkDoor(StructureClick click) {
    BlockPos pos = click.PrincipalSelection.Position;
    if (
      !WorksDoor(pos, click.ClickedCell)
      || click.World.BlockAccessor.GetBlockEntity(pos)
        is not BlockEntityChargeDoor be
    )
      return ClickAnswer.Pass;
    ControlPress.Take(click.Player, pos);
    if (click.World.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;
    if (
      be is BlockEntityKilnEye eye
      && ControlHit.Of(this, eye, click.PrincipalSelection).Id
        == BlockEntityKilnEye.RegisterControl
    )
      eye.ToggleRegister();
    else
      be.ToggleMain();
    return ClickAnswer.Taken;
  }

  /// <summary>Whether a flame is in hand at a coke oven door or a kiln eye; the click is left to the flame, which lights through <see cref="OnTryIgniteBlock"/>.</summary>
  private bool HoldsFlameToOven(IPlayer byPlayer) =>
    Variant["type"] is "cokechargedoor" or "kilneye"
    && BEBehaviorFuelBed.IsIgniter(
      byPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack
    );

  // The coke oven door's cell above the door is plain brick: a click on it works nothing.
  private bool WorksDoor(BlockPos principal, BlockPos clicked) =>
    Variant["type"] switch {
      "cokechargedoor" => !clicked.Equals(principal.UpCopy()),
      _ => true,
    };

  bool IFillerInteractionTarget.OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => false;

  void IFillerInteractionTarget.OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) { }

  WorldInteraction[] IFillerInteractionTarget.GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) => DoorHelp(world, principalSel.Position);

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) => DoorHelp(world, selection.Position);

  private WorldInteraction[] DoorHelp(IWorldAccessor world, BlockPos pos) {
    var help = new List<WorldInteraction>
    {
      new()
      {
        ActionLangCode = world.BlockAccessor.GetBlockEntity(pos)
          is BlockEntityChargeDoor { MainOpen: true }
          ? IiexLang.ChargedoorHelpShut
          : IiexLang.ChargedoorHelpOpen,
        MouseButton = EnumMouseButton.Right,
      },
    };
    if (Variant["type"] == "cokechargedoor")
      help.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:firebox-help-ignite",
          MouseButton = EnumMouseButton.Right,
          HotKeyCode = "shift",
          Itemstacks = BlockBehaviorCanIgnite
            .CanIgniteStacks(world.Api, true)
            .ToArray(),
          GetMatchingStacks = (wi, bs, es) =>
            OvenAt(world, bs.Position) is { CanIgnite: true }
              ? wi.Itemstacks
              : null,
        }
      );
    if (
      world.BlockAccessor.GetBlockEntity(pos) is BlockEntityChargeDoor be
      && be.ResolveOwningAnchor() is { StructureComplete: false }
    )
      help.AddRange(BlockBehaviorMultiblockStructure.ProjectionHelp(this));
    return [.. help];
  }

  #endregion
}
