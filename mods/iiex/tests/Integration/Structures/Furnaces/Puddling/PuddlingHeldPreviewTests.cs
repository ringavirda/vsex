using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The held puddling roof and damper preview in the cell and as the block the click puts down, aimed at a
/// furnace part and at open ground. The player sneaks: the plain click turns the held part.</summary>
public class PuddlingHeldPreviewTests {
  private static readonly BlockPos Origin = new(64, 64, 64);

  private static TestWorld Stand() {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    IndustryModule.RegisterNetworkTypes(world.Networks);
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    foreach (
      ExBlockDef def in (ExBlockDef[])
        [
          ExDefinitions
            .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
            .Single(),
          BlockPuddlingRoof.Definitions("iiex").Single(),
          BlockPuddlingTop.Definitions("iiex").Single(),
          BlockPuddlingFirebox.Definitions("iiex").Single(),
          BlockPuddlingHearth.Definitions("iiex").Single(),
          .. PuddlingMirrorDefinitions.Definitions("iiex"),
        ]
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    foreach (
      string code in new[]
      {
        "game:mortar",
        "game:refractorybrick-fired-tier1",
        "iiex:castsoleplate-full",
        "iiex:castplate-casing",
      }
    )
      world.RegisterItem(code);
    return world;
  }

  private static (TestWorld World, TestPlayer Player) Furnace(
    string part,
    string side,
    string held
  ) {
    TestWorld world = Stand();
    TestPlayer player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Controls.ShiftKey = true;
    Block block = world.World.GetBlock(
      new AssetLocation($"iiex:furnace-{part}-{side}")
    );
    block.DoPlaceBlock(
      world.World,
      player.Player,
      new BlockSelection {
        Position = Origin.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      },
      new ItemStack(block)
    );
    player.Hold(
      new ItemStack(
        world.World.GetBlock(new AssetLocation($"iiex:furnace-{held}-n"))
      )
    );
    return (world, player);
  }

  private static void Look(
    TestPlayer player,
    BlockPos cell,
    BlockFacing look
  ) =>
    player.Entity.Pos.SetPos(
      cell.X + 0.5 - (look.Normali.X * 5),
      cell.Y + 0.5,
      cell.Z + 0.5 - (look.Normali.Z * 5)
    );

  // Cells of the part and one open cell beside it, each with every face.
  private static IEnumerable<BlockSelection> Aims() {
    BlockPos[] cells =
    [
      Origin.AddCopy(0, 1, 0),
      Origin.AddCopy(1, 1, 0),
      Origin.AddCopy(2, 0, 0),
      Origin.AddCopy(4, 0, 4),
    ];
    foreach (BlockPos cell in cells)
      foreach (BlockFacing face in BlockFacing.ALLFACES)
        yield return new BlockSelection {
          Position = cell.Copy(),
          Face = face,
          HitPosition = new Vec3d(0.5, 0.5, 0.5),
        };
  }

  // The selection the click is made with: the aimed cell, or the cell across the face when the aimed block is not replaceable.
  private static BlockSelection Placing(
    TestWorld world,
    Block held,
    BlockSelection aimed
  ) {
    BlockSelection placing = aimed.Clone();
    if (!world.GetBlock(placing.Position).IsReplacableBy(held)) {
      placing.Position = placing.Position.AddCopy(placing.Face);
      placing.DidOffset = true;
    }
    return placing;
  }

  // Runs the click on the aimed cell as the game does and returns the principal that stands after it, or null when
  // the aimed block takes the click or the placement refuses.
  private static (Block Block, BlockPos Cell)? Click(
    TestWorld world,
    TestPlayer player,
    Block held,
    BlockSelection aimed
  ) {
    if (
      world
        .World.BlockAccessor.GetBlock(aimed.Position)
        .OnBlockInteractStart(world.World, player.Player, aimed.Clone())
    )
      return null;
    BlockSelection placing = Placing(world, held, aimed);
    string failure = "";
    if (
      !held.TryPlaceBlock(
        world.World,
        player.Player,
        new ItemStack(held),
        placing,
        ref failure
      )
    )
      return null;
    for (int y = 0; y <= 6; y++) {
      BlockPos cell = placing.Position.UpCopy(y);
      Block b = world.GetBlock(cell);
      if (
        b is not BlockStructureFiller
        && b.Id != 0
        && b.Code.Path.StartsWith(held.Code.Path[..^2])
      )
        return (b, cell);
    }
    return null;
  }

  [Theory]
  [InlineData("puddlinghearth", "e", "puddlingroof")]
  [InlineData("puddlingfirebox", "n", "puddlingtop")]
  // Fails when the preview draws a block or a cell other than the click's, or draws one where the click places nothing.
  public void The_held_block_previews_in_the_cell_the_click_places_it(
    string part,
    string side,
    string heldCode
  ) {
    var findings = new List<string>();
    foreach (BlockFacing look in new[] { BlockFacing.NORTH }) {
      var (world, player) = Furnace(part, side, heldCode);
      Block held = world.World.GetBlock(
        new AssetLocation($"iiex:furnace-{heldCode}-n")
      );
      foreach (BlockSelection aimed in Aims()) {
        Look(player, aimed.Position, look);
        ShapeAim? ghost = CollectibleBehaviorMegablockPreview.Aim(
          world.World,
          held,
          player.Player,
          aimed
        );
        var (w2, p2) = Furnace(part, side, heldCode);
        Look(p2, aimed.Position, look);
        Block held2 = w2.World.GetBlock(
          new AssetLocation($"iiex:furnace-{heldCode}-n")
        );
        var placed = Click(w2, p2, held2, aimed);
        string at =
          $"{part}-{side} look {look.Code} aimed {aimed.Position} {aimed.Face.Code}";
        if (placed is not { } stood) {
          if (ghost is { Refused: false } g)
            findings.Add(
              $"{at}: nothing is placed, the preview shows {g.Placed.Code} at {g.Cell}"
            );
          continue;
        }
        if (
          ghost is not { } shown
          || !shown.Cell.Equals(stood.Cell)
          || shown.Placed.Code != stood.Block.Code
        )
          findings.Add(
            $"{at}: placed {stood.Block.Code} at {stood.Cell}, the preview shows "
              + (ghost is { } s ? $"{s.Placed.Code} at {s.Cell}" : "nothing")
          );
      }
    }
    Assert.True(
      findings.Count == 0,
      $"{findings.Count} findings:\n" + string.Join("\n", findings.Take(60))
    );
  }

  [Theory]
  [InlineData("puddlinghearth", "e", "puddlingroof")]
  [InlineData("puddlingfirebox", "n", "puddlingroof")]
  // Fails when the held block claims a face where the sneak click places it: standing, the player sees no ghost there.
  public void The_ghost_shows_without_sneak_wherever_a_sneak_click_places(
    string part,
    string side,
    string heldCode
  ) {
    var (world, player) = Furnace(part, side, heldCode);
    Block held = world.World.GetBlock(
      new AssetLocation($"iiex:furnace-{heldCode}-n")
    );
    ShapeAim? Ghost(BlockSelection aimed, bool sneak) {
      player.Entity.Controls.ShiftKey = sneak;
      return CollectibleBehaviorMegablockPreview.Aim(
        world.World,
        held,
        player.Player,
        aimed
      );
    }

    var placing = new List<string>();
    var hidden = new List<string>();
    foreach (BlockSelection aimed in Aims()) {
      Look(player, aimed.Position, BlockFacing.NORTH);
      if (Ghost(aimed, sneak: true) is not { Refused: false })
        continue;
      string at = $"{aimed.Position} {aimed.Face.Code}";
      if (world.GetBlock(aimed.Position) is BlockStructureFiller)
        placing.Add(at);
      if (Ghost(aimed, sneak: false) is not { Refused: false })
        hidden.Add(at);
    }

    Assert.NotEmpty(placing);
    Assert.Empty(hidden);
  }
}
