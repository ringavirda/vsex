using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A block of another network that answers every connector query, standing in for the pipe or
/// canal a network-oriented block is placed against.</summary>
internal sealed class FacingPartner : Block, INetworkConnector {
  public string NetworkType { get; set; } = "pipe";

  public bool HasConnectorAt(BlockFacing face) => true;
}

/// <summary>A world holding the shipped definitions of the blocks under test, and the placement of one
/// by a player standing on a chosen side.</summary>
internal sealed class FacingWorld {
  private static readonly BlockPos Origin = new(64, 64, 64);

  public TestWorld World { get; }

  private readonly List<Block> blocks = [];

  public FacingWorld(params ExBlockDef[] defs) {
    World = new TestWorld();
    World.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    World.RegisterClass("Animatable", typeof(BEBehaviorAnimatable));
    World.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    World.RegisterClass("Lockable", typeof(BlockBehaviorLockable));
    var power = new MechanicalPowerMod();
    World.Mods.Register(power);
    power.Start(World.Api);
    IndustryModule.RegisterNetworkTypes(World.Networks);
    foreach (
      ExBlockDef def in defs.Prepend(
        ExDefinitions
          .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
          .Single()
      )
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        blocks.Add(World.DefineBlock(def, variant));
  }

  public static BlockPos Pos => Origin.Copy();

  /// <summary>Every block the definitions expanded to, the filler first.</summary>
  public IReadOnlyList<Block> Defined => blocks;

  /// <summary>The defined block of class <typeparamref name="T"/> whose <paramref name="key"/> variant is <paramref name="value"/>.</summary>
  public T Held<T>(string key, string value)
    where T : Block => blocks.OfType<T>().First(b => b.Variant[key] == value);

  /// <summary>Places <paramref name="held"/> at <see cref="Pos"/> through its <c>TryPlaceBlock</c>, the player
  /// standing 5 cells out on <paramref name="stand"/>'s side, and returns what stands there. A creative player
  /// places a block that hand assembly refuses to a survival one. <paramref name="aim"/> rewrites the selection, else
  /// the middle of the floor under the cell.</summary>
  public Block Place(
    Block held,
    BlockFacing stand,
    bool creative = false,
    System.Action<BlockSelection>? aim = null
  ) {
    BlockPos pos = Pos;
    (IPlayer player, BlockSelection selection) = Aim(stand, creative);
    aim?.Invoke(selection);
    if (held is BlockSandCastingBed)
      SandBedPit.Dig(
        World,
        SandBedPit.SideOf(stand.Normali.X * 3, stand.Normali.Z * 3),
        pos
      );
    string failure = "";
    Assert.True(
      held.TryPlaceBlock(
        World.World,
        player,
        new ItemStack(held),
        selection,
        ref failure
      ),
      failure
    );
    int lift = MegablockFootprint.Of(held) is { } mega
      ? mega.PlacingLift(World.World, pos)
      : 0;
    return World.GetBlock(pos.UpCopy(lift));
  }

  /// <summary>Puts <paramref name="block"/> <paramref name="depth"/> cells under <see cref="Pos"/>.</summary>
  public void PlaceBelow(Block block, int depth = 1) =>
    World.Place(Pos.DownCopy(depth), block);

  /// <summary>Puts a full solid block under <see cref="Pos"/>, the ground a click on a floor aims at.</summary>
  public void PlaceGroundBelow() =>
    PlaceBelow(TestBlocks.Configure(new Block(), "test:facingground", 9003));

  /// <summary>The variant <paramref name="held"/> would put down at <see cref="Pos"/> for a player standing on
  /// <paramref name="stand"/>'s side, without placing it.</summary>
  public Block? PlacedBlockOf(
    Block held,
    BlockFacing stand,
    System.Action<BlockSelection>? aim = null
  ) {
    (IPlayer player, BlockSelection selection) = Aim(stand, false);
    aim?.Invoke(selection);
    return MegablockFootprint
      .Of(held)!
      .PlacedBlock(World.World, player, selection);
  }

  private (IPlayer Player, BlockSelection Selection) Aim(
    BlockFacing stand,
    bool creative
  ) {
    BlockPos pos = Pos;
    TestPlayer player = World.Player();
    if (creative)
      player.GameMode = EnumGameMode.Creative;
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(
      pos.X + 0.5 + stand.Normali.X * 5,
      pos.Y + 0.5,
      pos.Z + 0.5 + stand.Normali.Z * 5
    );
    return (
      player.Player,
      new BlockSelection {
        Position = pos.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      }
    );
  }

  /// <summary>Stands a <see cref="FacingPartner"/> of <paramref name="network"/> one cell out from
  /// <see cref="Pos"/> on <paramref name="side"/>.</summary>
  public void PlacePartner(BlockFacing side, string network) {
    var partner = TestBlocks.Configure(
      new FacingPartner { NetworkType = network },
      "test:facingpartner",
      9000
    );
    World.Place(Pos.AddCopy(side), partner);
  }

  /// <summary>Puts water in the fluid layer under <see cref="Pos"/>.</summary>
  public void PlaceWaterBelow() {
    var water = TestBlocks.Configure(
      new BlockForFluidsLayer(),
      "game:water-still-7",
      9001
    );
    water.LiquidCode = "water";
    World.Place(Pos.DownCopy(), water);
  }

  /// <summary>The horizontal side a mesh authored toward <paramref name="authored"/> ends up facing
  /// once the shape is spun by <paramref name="block"/>'s <c>rotateY</c>.</summary>
  public static BlockFacing MeshFacing(BlockFacing authored, Block block) =>
    ExOrientation.RotateFacing(
      authored,
      (((int)System.Math.Round(block.Shape.rotateY) % 360) + 360) % 360
    );

  /// <summary>The world positions of <paramref name="block"/>'s footprint at <see cref="Pos"/>.</summary>
  public static List<BlockPos> Footprint(IFillerHost block, int angle) =>
    StructureFillers
      .FootprintCells(block, Pos, angle)
      .Select(c => c.Pos)
      .ToList();

  /// <summary>Asserts every footprint cell lies at or beyond the principal along <paramref name="away"/>
  /// and some cell lies beyond it, so the structure runs from the principal away from that side.</summary>
  public static void AssertRunsToward(
    IEnumerable<BlockPos> cells,
    BlockFacing away
  ) {
    int[] along =
    [
      .. cells.Select(c =>
        (c.X - Origin.X) * away.Normali.X + (c.Z - Origin.Z) * away.Normali.Z
      ),
    ];
    Assert.True(
      along.Min() >= 0,
      $"a cell lies behind the principal: {string.Join(",", along)}"
    );
    Assert.True(
      along.Max() > 0,
      $"no cell lies toward {away.Code}: {string.Join(",", along)}"
    );
  }
}
